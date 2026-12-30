#!/usr/bin/env python3
"""Writes the website's "Confirmed on real cars" page (docs/confirmed/index.html) from docs/confirmed/cars.json.
Run it after changing that file; DocsTests fails when the two differ.

    python scripts/build-confirmed-page.py
"""
import html
import json
import pathlib
import re

DOCS = pathlib.Path(__file__).resolve().parent.parent / "docs"
SITE = "https://expos-ai.github.io/Klemme15/"
REPO = "https://github.com/Expos-AI/Klemme15"
REPORT = f"{REPO}/issues/new?template=beta-report.yml"
data = json.loads((DOCS / "confirmed" / "cars.json").read_text(encoding="utf-8"))
e = html.escape
# The look is the tutorials page's, so the two can't drift apart.
style = re.search(r"  <style>\n(.*?)\n  </style>", (DOCS / "learn" / "index.html").read_text(encoding="utf-8"), re.S).group(1)


def items(texts):
    return "".join(f"<li>{e(t)}</li>" for t in texts)


cars = []
for c in data["cars"]:
    about = ", ".join(x for x in [c["engine"] and f'{c["engine"]} engine', c["engineComputer"] and f'{c["engineComputer"]} engine computer', c["system"]] if x)
    waiting = f'\n        <p class="label">Still to be tried</p>\n        <ul>{items(c["waiting"])}</ul>' if c["waiting"] else ""
    report = f', <a href="{e(c["link"])}">read the report</a>' if c["link"] else ", who makes Klemme15"
    cars.append(f'''      <article class="car">
        <h2>{e(c["car"])}</h2>
        <p class="small">{e(about)}</p>
        <p class="label">Works</p>
        <ul>{items(c["confirmed"])}</ul>{waiting}
        <p class="small">Tested by {e(c["by"])}{report}.</p>
      </article>''')
wanted = "\n".join(f'          <tr><th scope="row">{e(w["family"])}</th><td>{e(w["system"])}</td></tr>' for w in data["wanted"])
title = "BMWs Klemme15 is confirmed on | Klemme15"
text = f'What owners have confirmed Klemme15 does on their own BMWs, car by car: {len(data["cars"])} cars so far, with the reports behind them.'

(DOCS / "confirmed" / "index.html").write_text(f'''<!doctype html>
<html lang="en">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <title>{title}</title>
  <meta name="description" content="{e(text)}">
  <link rel="canonical" href="{SITE}confirmed/">
  <meta property="og:type" content="website">
  <meta property="og:url" content="{SITE}confirmed/">
  <meta property="og:title" content="{title}">
  <meta property="og:description" content="{e(text)}">
  <meta property="og:image" content="{SITE}brand/klemme15-social.png">
  <meta name="twitter:card" content="summary_large_image">
  <meta name="theme-color" content="#EDEFEA">
  <link rel="icon" href="../brand/klemme15-icon.svg" type="image/svg+xml">
  <link rel="preconnect" href="https://fonts.googleapis.com">
  <link rel="preconnect" href="https://fonts.gstatic.com" crossorigin>
  <link href="https://fonts.googleapis.com/css2?family=Archivo:wdth,wght@75..125,400..800&display=swap" rel="stylesheet">
  <!-- Written by scripts/build-confirmed-page.py from cars.json. Change those, not this file. -->
  <style>
{style}
    .cars {{ display: grid; grid-template-columns: repeat(auto-fill, minmax(min(100%, 440px), 1fr)); gap: 0 48px; margin-top: 36px; border-top: 2px solid var(--ink); }}
    .car {{ padding: 24px 0 26px; border-bottom: 1px solid var(--rule); }}
    .car h2 {{ margin: 0; }}
    .car ul {{ margin: 4px 0 0; padding-left: 22px; font-size: 16px; line-height: 1.45; }}
    .car li {{ margin-bottom: 4px; }}
    .label {{ margin: 14px 0 0; font-weight: 700; font-size: 16px; }}
    table {{ border-collapse: collapse; width: 100%; max-width: 640px; margin-top: 18px; font-size: 16px; }}
    th, td {{ text-align: left; padding: 9px 16px 9px 0; border-bottom: 1px solid var(--rule); }}
  </style>
</head>
<body>
  <header>
    <div class="wrap">
      <a class="brand" href="../"><img src="../brand/klemme15-icon.svg" alt="" width="28" height="28">Klemme15</a>
      <nav aria-label="Main">
        <a href="../#cars">Will it work on my car?</a>
        <a href="../learn/">Tutorials</a>
        <a class="get" href="../#download">Download</a>
      </nav>
    </div>
  </header>
  <main class="wrap top">
    <h1>Confirmed on real cars</h1>
    <p class="lede">{len(data["cars"])} BMWs so far. Each one is a car somebody plugged Klemme15 into and reported on, and only what the report shows is listed.</p>
    <p>Everything else is built from published research and tested on simulated cars, so it may well work on yours. It just hasn't been proven there yet.</p>
    <div class="cars">
{chr(10).join(cars)}
    </div>
    <h2 id="wanted">Nothing confirmed yet</h2>
    <p>If you own one of these, your quick test would be the first. It only reads, and it takes a few minutes.</p>
    <table>
      <thead><tr><th scope="col">Car</th><th scope="col">Cable switch</th></tr></thead>
      <tbody>
{wanted}
      </tbody>
    </table>
    <h2 id="add">Add your car</h2>
    <p>Run a quick test, then press <b>Tell us how it went</b> under its result. Klemme15 opens a form on GitHub with your model, version and which modules answered already filled in. You see all of it before you send it, and the VIN is never included. You need a free GitHub account.</p>
    <p>You can also <a href="{REPORT}">fill in the form by hand</a>. The <a href="{REPO}/blob/main/docs/BETA.md">tester guide</a> says what's worth trying.</p>
  </main>
  <footer>
    <div class="wrap">Copyright © 2026 Kindric Castro. GPL-3.0. Klemme15 is an independent open-source project, not affiliated with or endorsed by BMW AG.</div>
  </footer>
</body>
</html>
''', encoding="utf-8", newline="\n")
print(f'{len(data["cars"])} cars, {len(data["wanted"])} families wanted')
