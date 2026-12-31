#!/usr/bin/env python3
# Klemme15: open-source BMW diagnostics
# Copyright (C) 2026 Kindric Castro
# SPDX-License-Identifier: GPL-3.0-or-later
"""
The tutorials video, 1080 x 1920, in the look of the earlier ones: dark canvas, app in a thin frame, nothing written in the
bottom fifth, where TikTok's captions go. video.py <docs folder> <page folder> <out.mp4>
"""
import glob
import json
import os
import subprocess
import sys

from PIL import Image, ImageDraw, ImageFont

from plan import APP, BAR, DEMO, END, FPS, HOOK, JOBS, JOBS_CLIPS, LENGTH, PAGE, POINTS, TESTS, TESTS_CLIPS

docs, pagedir, out = sys.argv[1:4]
learn = os.path.join(docs, "media", "learn")
root = os.path.dirname(os.path.abspath(docs))
FONTS = os.path.join(root, "src", "Klemme15.App", "Assets", "Fonts")
W, H, X = 1080, 1920, 60
BG, CARD, LINE = (18, 26, 35), (24, 36, 48), (45, 62, 78)
WHITE, INK, MUTED, BLUE = (255, 255, 255), (220, 227, 234), (135, 150, 165), (140, 203, 234)
TOP = 392                                     # where the framed picture starts
logo = Image.open(os.path.join(root, "src", "Klemme15.App", "Assets", "Logo", "klemme15-256.png")).convert("RGBA")


def font(size, bold=700, wide=False):
    return ImageFont.truetype(os.path.join(FONTS, {700: "BarlowSemiCondensed_700Bold.ttf", 600: "BarlowSemiCondensed_600SemiBold.ttf",
                                                   500: "Barlow_500Medium.ttf"}[bold]), size)


def ease(x):
    x = max(0.0, min(1.0, x))
    return 1 - (1 - x) ** 3


def text(canvas, xy, words, fnt, colour, k=1.0, rise=34):
    """Words that slide up into place as k goes from 0 to 1."""
    if k <= 0:
        return
    k = ease(k)
    box = fnt.getbbox(words)
    mask = Image.new("L", (int(box[2]) + 8, int(box[3]) + 12), 0)
    ImageDraw.Draw(mask).text((0, 0), words, font=fnt, fill=int(255 * k))
    canvas.paste(Image.new("RGB", mask.size, colour), (int(xy[0]), int(xy[1] + (1 - k) * rise)), mask)


def brand(canvas, k=1.0, y=176):
    small = logo.resize((58, 58), Image.LANCZOS)
    if k > 0:
        small.putalpha(small.getchannel("A").point(lambda a: int(a * ease(k))))
        canvas.paste(small, (X, y), small)
        text(canvas, (X + 76, y + 4), "Klemme15", font(42, 600), INK, k, 0)


def framed(canvas, picture, x, y, border=LINE):
    canvas.paste(picture, (int(x), int(y)))
    ImageDraw.Draw(canvas).rectangle((int(x) - 2, int(y) - 2, int(x) + picture.width + 1, int(y) + picture.height + 1), outline=border, width=2)


def cursor(canvas, x, y, ring=None):
    d = ImageDraw.Draw(canvas)
    if ring is not None and ring < 1:
        r = 16 + 52 * ring
        c = tuple(int(a + (b - a) * ring) for a, b in zip((60, 140, 180), BG))
        d.ellipse((x - r, y - r, x + r, y + r), outline=c, width=6)
    shape = [(0, 0), (0, 34), (9, 26), (15, 40), (21, 37), (15, 24), (27, 24)]
    s = 4
    img = Image.new("RGBA", (34 * s, 46 * s), (0, 0, 0, 0))
    ImageDraw.Draw(img).polygon([(a * s + 3 * s, b * s + 3 * s) for a, b in shape], fill=(255, 255, 255, 255), outline=(0, 0, 0, 255), width=2 * s)
    img = img.resize((61, 83), Image.LANCZOS)
    canvas.paste(img, (int(x - 5), int(y - 5)), img)


class Clip:
    """A stretch of one tutorial, cut to the part of the app that matters."""

    def __init__(self, lesson, step, after, speed, seconds, crop, size=(960, 1060), anchor=(0.0, 0.66), push=0.80):
        with open(os.path.join(learn, lesson + ".json"), encoding="utf-8") as fh:
            self.info = json.load(fh)
        at = self.info["steps"][step]["at"] + after
        self.anchor, self.push, self.count, self.shown = anchor, push, seconds * FPS, 0
        at = max(0, min(at, self.info["seconds"] - seconds * speed - 0.2))
        x, y, w, h = crop
        self.size = size
        self.pipe = subprocess.Popen(["ffmpeg", "-v", "error", "-ss", f"{at:.2f}", "-i", os.path.join(learn, lesson + ".mp4"), "-vf",
                                      f"crop=iw*{w}:ih*{h}:iw*{x}:ih*{y},setpts=PTS/{speed},fps={FPS},scale={size[0]}:{size[1]}:flags=lanczos",
                                      "-f", "rawvideo", "-pix_fmt", "rgb24", "-"], stdout=subprocess.PIPE)
        self.frame = None

    def next(self):
        raw = self.pipe.stdout.read(self.size[0] * self.size[1] * 3)
        if len(raw) == self.size[0] * self.size[1] * 3:
            self.frame = Image.frombytes("RGB", self.size, raw)
        # A slow push in, so the part that matters gets big enough for a phone.
        k = min(1, self.shown / self.count)
        z = 1 - (1 - self.push) * k * k * (3 - 2 * k)
        self.shown += 1
        w, h = self.size
        x, y = (w - w * z) * self.anchor[0], (h - h * z) * self.anchor[1]
        return self.frame.resize(self.size, Image.LANCZOS, box=(x, y, x + w * z, y + h * z))

    def close(self):
        self.pipe.stdout.close()
        self.pipe.wait()


# The right-hand side of the app, where a test's graphs and a function's card are; other crops for lessons that zoom in.
PANE = (0.505, 0.03, 0.4757, 0.9336)
CROPS = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "crops.json"), encoding="utf-8"))

posters = sorted(glob.glob(os.path.join(learn, "*.jpg")))
total = len(posters)
# The opening wall: a picture and a title each, the kind of thing people search for first.
FIRST = ["misfire", "no-start", "fuel-trims", "service-run", "vanos-test", "buying-check", "low-boost", "windows", "steering-angle", "battery-drain", "cooling-bleed",
         "quick-codes", "transfer-case", "live-on-car", "abs-bleed", "retrofit", "catalyst", "ghost-hunter"]
posters.sort(key=lambda p: FIRST.index(os.path.basename(p)[:-4]) if os.path.basename(p)[:-4] in FIRST else 99)
tw, th, gap = 470, 286, 20
wall = Image.new("RGB", (960, 15 * (th + gap)), BG)
for i, p in enumerate(posters[:30]):
    with open(p[:-4] + ".json", encoding="utf-8") as fh:
        name = json.load(fh)["title"]
    pic = Image.open(p).convert("RGB")
    pic = pic.crop((int(pic.width * 0.5), 0, int(pic.width * 0.97), int(pic.height * 0.4))).resize((tw - 4, 206), Image.LANCZOS)
    card = Image.new("RGB", (tw, th), CARD)
    card.paste(pic, (2, 2))
    d = ImageDraw.Draw(card)
    d.rectangle((0, 0, tw - 1, th - 1), outline=LINE, width=2)
    size = 40
    while font(size, 600).getlength(name) > tw - 36:
        size -= 1
    d.text((18, 247), name, font=font(size, 600), fill=INK, anchor="lm")
    wall.paste(card, (i % 2 * (tw + gap), i // 2 * (th + gap)))
with open(os.path.join(pagedir, "page.json"), encoding="utf-8") as fh:
    page = json.load(fh)


def hook(canvas, f, s):
    brand(canvas, s / 0.3)
    k = 1 - (1 - min(1, max(0, s - 0.35) / 1.7)) ** 3
    n = max(1, round(total * k))
    big = font(330)
    text(canvas, (X - 10, 220), str(n), big, WHITE, s / 0.35)
    after = X + big.getlength(str(total)) + 26
    text(canvas, (after, 352), "free BMW", font(92), BLUE, (s - 0.15) / 0.4)
    text(canvas, (after, 446), "tutorials", font(92), BLUE, (s - 0.3) / 0.4)
    text(canvas, (X, 570), "for Klemme15, the free BMW diagnostic app", font(48, 600), INK, (s - 0.5) / 0.4)
    y = int(s * 150 + 120 * ease(s / 1.5))
    h = 850
    k = ease((s - 0.1) / 0.6)
    canvas.paste(Image.blend(Image.new("RGB", (960, h), BG), wall.crop((0, y, 960, y + h)), k), (X, 640))


def heading(canvas, words, sub, s, sub_colour=MUTED):
    brand(canvas, 1, 150)
    text(canvas, (X, 222), words, font(74 if len(words) < 30 else 66), WHITE, s / 0.3)
    if sub:
        text(canvas, (X, 318), sub, font(40, 500), sub_colour, (s - 0.12) / 0.3)


def app(canvas, f, s):
    """What Klemme15 is, for someone who has never heard of it."""
    if state.get("clip") != "app":
        state["open"] = Clip("quick-test", 1, 0.6, 2.4, PAGE - APP, CROPS["demo-car"], (960, 720), (0.9, 0.4), 0.82)
        state["clip"] = "app"
    text(canvas, (X + 92, 150), "Klemme15", font(92), WHITE, (s + 0.1) / 0.3)
    small = logo.resize((78, 78), Image.LANCZOS)
    canvas.paste(small, (X, 166), small)
    text(canvas, (X, 262), "A free app that diagnoses your BMW", font(62, 600), BLUE, (s - 0.12) / 0.3)
    framed(canvas, state["open"].next(), X, TOP + (1 - ease(s / 0.35)) * 120)
    for i, line in enumerate(("Reads the faults in every module that answers", "Tests parts before you buy new ones", "Works offline, on Windows, Mac and Linux")):
        k = (s - POINTS[i]) / 0.3
        if k > 0:
            ImageDraw.Draw(canvas).rectangle((X, 1158 + i * 84, X + 6, 1158 + i * 84 + int(56 * ease(k))), fill=BLUE)
            text(canvas, (X + 28, 1156 + i * 84), line, font(48, 600), INK, k)
    text(canvas, (X, 1424), "Demo car shown, sped up", font(30, 500), MUTED, 1)


def search(canvas, f, s):
    if state.get("clip") == "app":
        state.pop("open").close()
        state["clip"] = None
    typed = next((e["f"] for e in page["events"] if e["t"] == "key"), 0)
    opened = [e["f"] for e in page["events"] if e["t"] == "click"]
    line = "Search your problem" if f < opened[1] else "Every step is written down" if f < opened[2] else "Click a step to jump to it"
    since = f - (0 if f < opened[1] else opened[1] if f < opened[2] else opened[2])
    heading(canvas, line, "expos-ai.github.io/Klemme15/learn", 9, BLUE)
    if since < 9:
        ImageDraw.Draw(canvas).rectangle((X, 222, W, 316), fill=BG)
        text(canvas, (X, 222), line, font(74), WHITE, since / 9)
    shot = Image.open(os.path.join(pagedir, f"{min(f, page['frames'] - 1):04d}.jpg")).convert("RGB")
    rise = int((1 - ease(s / 0.35)) * 120)
    framed(canvas, shot, X, TOP + rise)
    at, ring = None, None
    for e in page["events"]:
        if "x" not in e:
            continue
        travel = 14
        begin = e["f"] - (travel if e["t"] == "click" and (at is None or abs(at[0] - e["x"]) + abs(at[1] - e["y"]) > 4) else 0)
        if f >= begin:
            k = ease((f - begin) / travel)
            old = at or (e["x"] + 220, e["y"] + 260)
            at = (old[0] + (e["x"] - old[0]) * k, old[1] + (e["y"] - old[1]) * k)
            if e["t"] == "click" and 0 <= f - e["f"] < 16:
                ring = (f - e["f"]) / 16
    if at:
        cursor(canvas, X + at[0], TOP + rise + at[1], ring)


state = {}


def montage(clips, title, note):
    def play(canvas, f, s):
        i = min(len(clips) - 1, int(s / BAR))
        if state.get("clip") != (title, i):
            if "open" in state:
                state["open"].close()
            lesson, step, after, speed, _ = clips[i]
            state["old"] = state.get("last")
            state["open"] = Clip(lesson, step, after, speed, BAR, CROPS.get(lesson, PANE))
            state["clip"] = (title, i)
        here = s - i * BAR
        pic = state["open"].next()
        state["last"] = pic
        brand(canvas, 1, 150)
        text(canvas, (X, 222), title, font(74), WHITE, s / 0.3)
        k = ease(here / 0.32)
        if i and k < 1 and state.get("old"):
            canvas.paste(state["old"], (int(X - k * 1040), TOP + 76))
        framed(canvas, pic, X + (1 - k) * 1040, TOP + 76)
        text(canvas, (X + 24, TOP - 58), clips[i][4], font(56, 600), BLUE, (here + 0.02) / 0.25)
        ImageDraw.Draw(canvas).rectangle((X, TOP - 50, X + 6, TOP + 14), fill=BLUE)
        for n in range(len(clips)):           # which one of the four this is
            x0 = X + n * 243
            d = ImageDraw.Draw(canvas)
            d.rectangle((x0, TOP + 44, x0 + 231, TOP + 49), fill=LINE)
            if n <= i:
                d.rectangle((x0, TOP + 44, x0 + 231 * (1 if n < i else min(1, here / BAR)), TOP + 49), fill=BLUE)
        text(canvas, (X, TOP + 76 + 1060 + 14), note, font(30, 500), MUTED, 1)
    return play


def demo(canvas, f, s):
    if state.get("clip") != "demo":
        if "open" in state:
            state["open"].close()
        state["open"] = Clip("demo-car", 1, -0.4, 2.6, END - DEMO, CROPS["demo-car"], (960, 720), (0.9, 0.4), 0.82)
        state["clip"] = "demo"
    heading(canvas, "No car? Practice on the demo car", None, s)
    text(canvas, (X, 318), "Same buttons, nothing sent to a real car", font(40, 500), BLUE, (s - 0.12) / 0.3)
    framed(canvas, state["open"].next(), X, TOP + (1 - ease(s / 0.35)) * 120)


def end(canvas, f, s):
    brand(canvas, s / 0.3, 380)
    text(canvas, (X, 500), "Get Klemme15 free", font(118), WHITE, (s - 0.1) / 0.35)
    text(canvas, (X, 668), "expos-ai.github.io/Klemme15", font(62, 600), BLUE, (s - 0.35) / 0.35)
    text(canvas, (X, 772), f"The app and all {total} tutorials. Link in my bio.", font(42, 500), INK, (s - 0.6) / 0.35)
    text(canvas, (X, 836), "Windows, Mac and Linux, with a K+DCAN cable", font(38, 500), MUTED, (s - 0.8) / 0.35)
    for at, y, colour, lines in ((2.4, 960, WHITE, ("As Klemme15 grows,", "the tutorials grow with it.")), (5.5, 1180, BLUE, ("What should I make", "a video about next?"))):
        k = (s - at) / 0.35
        if k > 0:
            ImageDraw.Draw(canvas).rectangle((X, y + 6, X + 6, y + 6 + int(160 * ease(k))), fill=BLUE)
            text(canvas, (X + 32, y), lines[0], font(66), colour, k)
            text(canvas, (X + 32, y + 82), lines[1], font(66), colour, k - 0.2)


scenes = [(HOOK, hook), (APP, app), (PAGE, search), (TESTS, montage(TESTS_CLIPS, "Every guided test in Klemme15", "Demo car shown, sped up")),
          (JOBS, montage(JOBS_CLIPS, "And the jobs people need most", "Demo car shown. Some are experimental or need your own BMW files.")), (DEMO, demo), (END, end)]
encoder = subprocess.Popen(["ffmpeg", "-y", "-v", "error", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", f"{W}x{H}", "-r", str(FPS), "-i", "-",
                            "-c:v", "libx264", "-preset", "medium", "-crf", "17", "-pix_fmt", "yuv420p", out], stdin=subprocess.PIPE)
for frame in range(int(LENGTH * FPS)):
    now = frame / FPS
    begin, draw = [x for x in scenes if now >= x[0] - 1e-6][-1]
    canvas = Image.new("RGB", (W, H), BG)
    f = frame - round(begin * FPS)
    draw(canvas, f, f / FPS)
    encoder.stdin.write(canvas.tobytes())
encoder.stdin.close()
if encoder.wait():
    sys.exit("ffmpeg failed")
print(f"{int(LENGTH * FPS)} frames, {total} tutorials")
