#!/usr/bin/env python3
# Klemme15: open-source BMW diagnostics
# Copyright (C) 2026 Kindric Castro
# SPDX-License-Identifier: GPL-3.0-or-later
"""
Films the real tutorials page the way a person would use it: look, type a problem, open the video, click a step.
One picture per frame, so nothing stutters. page.py <docs folder> <out folder>
"""
import functools
import http.server
import json
import os
import sys
import threading

from playwright.sync_api import sync_playwright

from plan import FPS, MISFIRE

docs, out = sys.argv[1], sys.argv[2]
os.makedirs(out, exist_ok=True)


class Quiet(http.server.SimpleHTTPRequestHandler):
    def log_message(self, *a):
        pass

    def do_GET(self):  # Chrome only seeks in a video whose server answers ranges
        wanted = self.headers.get("Range")
        path = self.translate_path(self.path)
        if not wanted or not os.path.isfile(path):
            return super().do_GET()
        size = os.path.getsize(path)
        first, last = wanted.split("=")[1].split("-")
        first, last = int(first), min(int(last or size - 1), size - 1)
        self.send_response(206)
        self.send_header("Content-Type", self.guess_type(path))
        self.send_header("Accept-Ranges", "bytes")
        self.send_header("Content-Range", f"bytes {first}-{last}/{size}")
        self.send_header("Content-Length", str(last - first + 1))
        self.end_headers()
        with open(path, "rb") as fh:
            fh.seek(first)
            self.wfile.write(fh.read(last - first + 1))


server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), functools.partial(Quiet, directory=docs))
threading.Thread(target=server.serve_forever, daemon=True).start()
site = f"http://127.0.0.1:{server.server_port}/learn/"
VW, VH, DSF = 432, 526, 960 / 432
frames, events = 0, []


def smooth(t):
    t = max(0.0, min(1.0, t))
    return t * t * (3 - 2 * t)


with sync_playwright() as p:
    browser = p.chromium.launch(channel="chrome")   # Google Chrome: Playwright's own build can't play the videos
    page = browser.new_page(viewport={"width": VW, "height": VH}, device_scale_factor=DSF, color_scheme="light")
    page.goto(site, wait_until="networkidle")
    page.add_style_tag(content="::-webkit-scrollbar{display:none} video::-webkit-media-controls{display:none!important} .find input{caret-color:#14233A}")

    def shoot(n=1):
        global frames
        for _ in range(n):
            page.screenshot(path=os.path.join(out, f"{frames:04d}.jpg"), type="jpeg", quality=95)
            frames += 1

    def scroll(to, n):
        start = page.evaluate("scrollY")
        for k in range(1, n + 1):
            page.evaluate("y => scrollTo(0, y)", start + (to - start) * smooth(k / n))
            shoot()

    def point(kind, locator):
        b = locator.bounding_box()
        events.append({"t": kind, "f": frames, "x": (b["x"] + min(b["width"] / 2, 170)) * DSF, "y": (b["y"] + b["height"] / 2) * DSF})

    def top(locator, margin):
        return locator.evaluate("e => e.getBoundingClientRect().top + scrollY") - margin

    box = page.locator(".find input")
    lesson = page.locator(f"#{MISFIRE}")
    shoot(8)
    scroll(top(page.locator(".find"), 24), 22)
    point("click", box)
    box.focus()
    shoot(5)
    for letter in "misfire":
        events.append({"t": "key", "f": frames})
        page.keyboard.type(letter)
        shoot(4)
    shoot(12)
    goal = top(lesson, 170)
    if abs(goal - page.evaluate("scrollY")) > 20:
        scroll(goal, 14)
    point("move", lesson.locator("summary"))
    shoot(18)
    point("click", lesson.locator("summary"))
    lesson.locator("summary").click()
    page.wait_for_timeout(300)
    page.evaluate("document.querySelectorAll('video').forEach(v => v.controls = false)")
    shoot(3)
    scroll(top(lesson, 14), 14)
    video = lesson.locator("video")
    video.evaluate("v => { v.muted = true; v.pause(); v.preload = 'auto'; v.load(); return new Promise(r => v.oncanplaythrough = r); }")
    seek = "(v, t) => new Promise(r => { v.onseeked = () => requestAnimationFrame(() => r()); v.currentTime = t; })"

    def play(at, n, speed):
        for k in range(n):
            video.evaluate(seek, at + k * speed / FPS)
            shoot()

    steps = lesson.locator("li button")
    first = float(steps.nth(1).get_attribute("data-at"))
    play(first, 40, 2.0)
    # Move down until the step to click is in the picture, with the video still showing.
    start, goal = page.evaluate("scrollY"), last.evaluate("e => e.getBoundingClientRect().bottom + scrollY") - VH + 22
    for k in range(1, 23):
        page.evaluate("y => scrollTo(0, y)", start + max(0, goal - start) * smooth(k / 16))
        video.evaluate(seek, first + (40 + k) * 2.0 / FPS)
        shoot()
    last = steps.nth(3)
    point("move", last)
    play(first + 62 * 2.0 / FPS, 20, 2.0)
    point("click", last)
    play(float(last.get_attribute("data-at")) + 0.05, max(30, 300 - frames), 1.0)
    browser.close()
with open(os.path.join(out, "page.json"), "w", encoding="utf-8") as fh:
    json.dump({"frames": frames, "events": events}, fh)
print(f"{frames} frames of the page")
