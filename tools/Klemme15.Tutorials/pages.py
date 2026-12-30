#!/usr/bin/env python3
"""Writes the tutorials page of the website (docs/learn/index.html) and the list on GitHub (docs/TUTORIALS.md) from the
steps in docs/media/learn: one <id>.json, <id>.mp4 and <id>.jpg per lesson, in the order of Lessons.cs."""
import datetime, html, json, pathlib, re, sys

root = pathlib.Path(__file__).resolve().parents[2]
media = pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 else root / "docs/media/learn"
site = "https://expos-ai.github.io/Klemme15/"
order = re.findall(r'^\s+new\("([a-z0-9-]+)", \w+, "', (root / "tools/Klemme15.Tutorials/Lessons.cs").read_text(encoding="utf-8"), re.M)
lessons = [json.loads((media / f"{i}.json").read_text(encoding="utf-8")) for i in order]
dates_file = media / "dates.json"
dates = json.loads(dates_file.read_text(encoding="utf-8")) if dates_file.exists() else {}
for l in lessons:
    dates.setdefault(l["id"], datetime.date.today().isoformat())
dates_file.write_text(json.dumps(dates, indent=1) + "\n", encoding="utf-8", newline="\n")

chapters = {}
for l in lessons:
    chapters.setdefault(l["chapter"], []).append(l)
slug = lambda t: "part-" + re.sub(r"[^a-z0-9]+", "-", t.lower().replace("'", "")).strip("-")
clock = lambda s: f"{int(s) // 60}:{int(s) % 60:02}"
e = html.escape
minutes = round(sum(l["seconds"] for l in lessons) / 60)

rows = []
for chapter, items in chapters.items():
    rows.append(f'      <section class="part" id="{slug(chapter)}">\n        <h2>{e(chapter)}</h2>')
    for l in items:
        steps = "\n".join(f'              <li><button type="button" data-at="{s["at"]:.1f}">{e(s["text"])}</button></li>' for s in l["steps"])
        rows.append(f'''        <details class="lesson" id="{l["id"]}">
          <summary><span class="name">{e(l["title"])}</span> <span class="about">{e(l["summary"])}</span> <span class="time">{clock(l["seconds"])}</span></summary>
          <div class="open">
            <div>
              <video controls muted playsinline preload="none" width="1600" height="900" data-poster="../media/learn/{l["id"]}.jpg" src="../media/learn/{l["id"]}.mp4" aria-label="{e(l["title"])}"></video>
              <p class="small">{e(l["note"])}. <a href="#{l["id"]}">Link to this video</a></p>
            </div>
            <ol>
{steps}
            </ol>
          </div>
        </details>''')
    rows.append("      </section>")

data = json.dumps({"@context": "https://schema.org", "@type": "ItemList", "itemListElement": [
    {"@type": "ListItem", "position": n + 1, "item": {
        "@type": "VideoObject", "name": f'{l["title"]} (Klemme15)', "description": l["summary"], "url": f'{site}learn/#{l["id"]}',
        "thumbnailUrl": f'{site}media/learn/{l["id"]}.jpg', "contentUrl": f'{site}media/learn/{l["id"]}.mp4',
        "uploadDate": dates[l["id"]], "duration": f'PT{round(l["seconds"])}S'}}
    for n, l in enumerate(lessons)]}, ensure_ascii=False, separators=(",", ":"))

text = f"How to use Klemme15 on your BMW, one short video per task: {len(lessons)} videos from the first start to live data, tests, service functions and coding."
page = f'''<!doctype html>
<html lang="en">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <title>BMW diagnostics video tutorials | Klemme15</title>
  <meta name="description" content="{e(text)}">
  <link rel="canonical" href="{site}learn/">
  <meta property="og:type" content="website">
  <meta property="og:url" content="{site}learn/">
  <meta property="og:title" content="BMW diagnostics video tutorials | Klemme15">
  <meta property="og:description" content="{e(text)}">
  <meta property="og:image" content="{site}brand/klemme15-social.png">
  <meta name="twitter:card" content="summary_large_image">
  <meta name="theme-color" content="#EDEFEA">
  <link rel="icon" href="../brand/klemme15-icon.svg" type="image/svg+xml">
  <link rel="preconnect" href="https://fonts.googleapis.com">
  <link rel="preconnect" href="https://fonts.gstatic.com" crossorigin>
  <link href="https://fonts.googleapis.com/css2?family=Archivo:wdth,wght@75..125,400..800&display=swap" rel="stylesheet">
  <!-- Written by tools/Klemme15.Tutorials/pages.py. Change that, not this file. -->
  <style>
    :root {{ --paper: #EDEFEA; --paper-deep: #E1E5DD; --ink: #14233A; --ink-soft: #4B576A; --rule: #B9C0BC; --wire15: #1D7546; --wide: "Archivo", system-ui, sans-serif; }}
    * {{ box-sizing: border-box; }}
    html {{ -webkit-text-size-adjust: 100%; scroll-padding-top: 16px; }}
    body {{ margin: 0; background: var(--paper); color: var(--ink); font-family: var(--wide); font-size: 18px; line-height: 1.55; }}
    a {{ color: var(--wire15); text-decoration-thickness: 1px; text-underline-offset: 3px; }}
    a:hover {{ text-decoration-thickness: 2px; }}
    :focus-visible {{ outline: 3px solid var(--wire15); outline-offset: 2px; }}
    .wrap {{ max-width: 1180px; margin: 0 auto; padding: 0 24px; }}
    h1, h2 {{ font-stretch: 125%; font-weight: 800; letter-spacing: -0.01em; line-height: 1.08; margin: 0; overflow-wrap: anywhere; }}
    h1 {{ font-size: clamp(34px, 5vw, 60px); }}
    h2 {{ font-size: clamp(23px, 2.6vw, 30px); margin: 52px 0 14px; }}
    p {{ margin: 0 0 1em; max-width: 70ch; }}
    .lede {{ font-size: 20px; color: var(--ink-soft); margin-top: 18px; }}
    .small {{ font-size: 15px; color: var(--ink-soft); margin: 10px 0 0; }}
    header {{ border-bottom: 2px solid var(--ink); }}
    header .wrap {{ display: flex; align-items: center; gap: 10px 24px; min-height: 58px; flex-wrap: wrap; }}
    .brand {{ display: flex; align-items: center; gap: 10px; color: var(--ink); text-decoration: none; font-stretch: 125%; font-weight: 800; font-size: 20px; }}
    header nav {{ margin-left: auto; display: flex; flex-wrap: wrap; gap: 4px 20px; font-size: 16px; }}
    header nav a {{ color: var(--ink); text-decoration: none; padding: 6px 0; }}
    header nav a.get {{ color: var(--wire15); font-weight: 700; }}
    .top {{ padding-top: 48px; }}
    .parts {{ columns: 2 300px; column-gap: 32px; list-style: none; margin: 26px 0 0; padding: 16px 0; border-top: 2px solid var(--ink); border-bottom: 2px solid var(--ink); max-width: 860px; }}
    .parts li {{ break-inside: avoid; padding: 3px 0; }}
    .find {{ display: block; margin-top: 28px; font-weight: 700; }}
    .find input {{ display: block; width: 100%; max-width: 460px; margin-top: 6px; font: inherit; font-weight: 400; color: var(--ink); background: #fff; border: 2px solid var(--ink); border-radius: 3px; padding: 9px 12px; }}
    .lesson {{ border-top: 1px solid var(--rule); }}
    .part .lesson:last-child {{ border-bottom: 1px solid var(--rule); }}
    summary {{ display: grid; grid-template-columns: minmax(0, 5fr) minmax(0, 7fr) 48px; gap: 4px 20px; padding: 13px 0; cursor: pointer; list-style: none; align-items: baseline; }}
    summary::-webkit-details-marker {{ display: none; }}
    summary:hover .name, .lesson[open] .name {{ color: var(--wire15); }}
    .name {{ font-weight: 700; }}
    .about {{ color: var(--ink-soft); font-size: 16px; }}
    .time {{ color: var(--ink-soft); font-size: 15px; text-align: right; font-variant-numeric: tabular-nums; }}
    .open {{ display: grid; grid-template-columns: minmax(0, 7fr) minmax(0, 4fr); gap: 24px; padding: 4px 0 30px; }}
    video {{ display: block; width: 100%; height: auto; aspect-ratio: 16 / 9; background: #0E141B; border: 2px solid var(--ink); border-radius: 3px; }}
    .open ol {{ margin: 0; padding-left: 24px; font-size: 16px; line-height: 1.45; }}
    .open li {{ margin-bottom: 5px; }}
    .open button {{ font: inherit; color: inherit; text-align: left; background: none; border: 0; padding: 0; cursor: pointer; vertical-align: top; }}
    .open button:hover {{ color: var(--wire15); }}
    .open li.now {{ color: var(--wire15); font-weight: 600; }}
    .none {{ margin-top: 28px; }}
    footer {{ border-top: 2px solid var(--ink); margin-top: 64px; padding: 28px 0 44px; font-size: 15px; color: var(--ink-soft); }}
    [hidden] {{ display: none !important; }}
    @media (max-width: 820px) {{
      .open {{ grid-template-columns: minmax(0, 1fr); }}
      summary {{ grid-template-columns: minmax(0, 1fr) 48px; }}
      .about {{ grid-row: 2; }}
    }}
  </style>
  <script type="application/ld+json">{data}</script>
</head>
<body>
  <header>
    <div class="wrap">
      <a class="brand" href="../"><img src="../brand/klemme15-icon.svg" alt="" width="30" height="30">Klemme15</a>
      <nav aria-label="Main">
        <a href="../#find">What it does</a>
        <a href="../fault-codes/">Fault codes</a>
        <a href="../#download" class="get">Download</a>
      </nav>
    </div>
  </header>

  <main>
    <div class="wrap top">
      <h1>Video tutorials</h1>
      <p class="lede">{len(lessons)} short videos, one per task. Every step is written next to the picture, so there's no sound to miss. Click a step to jump to it.</p>
      <p>They show the real app on its demo cars, in English. You can press the same buttons yourself without a car: open Klemme15 and choose Open demo car.</p>
      <ul class="parts">
{chr(10).join(f'        <li><a href="#{slug(c)}">{e(c)}</a> ({len(i)})</li>' for c, i in chapters.items())}
      </ul>
      <label class="find" hidden>Find a video <input type="search" placeholder="battery, coding, live data..." autocomplete="off"></label>
      <p class="none" hidden>No video about that yet. <a href="https://github.com/Expos-AI/Klemme15/discussions">Ask in the discussions</a> and it may become one.</p>
{chr(10).join(rows)}
      <h2>What the videos don't cover</h2>
      <p>Every guided test has a video, and so do the service functions people need most. The other service functions, mostly restarting a module or testing a single part, run the same way as one of these, and the app shows what each one needs. Videos can't show your own car: follow the safety notes in the app, and use a battery charger for anything that writes to a module.</p>
    </div>
  </main>

  <footer>
    <div class="wrap">
      <p><a href="https://github.com/Expos-AI/Klemme15/blob/main/docs/TUTORIALS.md">This list on GitHub</a>. <a href="https://github.com/Expos-AI/Klemme15">Source code</a>. <a href="https://github.com/Expos-AI/Klemme15/blob/main/docs/LEGAL.md">Safety and legal</a>.</p>
      <p>Copyright © 2026 Kindric Castro. GPL-3.0. Klemme15 is an independent open-source project, not affiliated with or endorsed by BMW AG. BMW is a trademark of BMW AG.</p>
    </div>
  </footer>

  <script>
    (function () {{
      var lessons = [].slice.call(document.querySelectorAll(".lesson"));
      lessons.forEach(function (lesson) {{
        var video = lesson.querySelector("video"), steps = [].slice.call(lesson.querySelectorAll("li"));
        lesson.addEventListener("toggle", function () {{
          if (!lesson.open) {{ video.pause(); return; }}
          video.poster = video.dataset.poster;
          lessons.forEach(function (other) {{ if (other !== lesson) other.open = false; }});
        }});
        steps.forEach(function (step) {{
          var button = step.firstElementChild;
          button.addEventListener("click", function () {{
            var go = function () {{ video.currentTime = +button.dataset.at + 0.05; video.play(); }};
            if (video.readyState > 0) go(); else {{ video.addEventListener("loadedmetadata", go, {{ once: true }}); video.load(); }}
          }});
        }});
        video.addEventListener("timeupdate", function () {{
          var now = -1;
          steps.forEach(function (step, i) {{ if (video.currentTime >= +step.firstElementChild.dataset.at) now = i; }});
          steps.forEach(function (step, i) {{ step.className = i === now ? "now" : ""; }});
        }});
      }});
      function openLinked() {{
        var lesson = location.hash.length > 1 && document.getElementById(decodeURIComponent(location.hash.slice(1)));
        if (!lesson || !lesson.classList.contains("lesson")) return;
        lesson.open = true;
        setTimeout(function () {{ lesson.scrollIntoView(); }}, 60);
      }}
      addEventListener("hashchange", openLinked);
      openLinked();
      var find = document.querySelector(".find"), none = document.querySelector(".none");
      find.hidden = false;
      find.querySelector("input").addEventListener("input", function (ev) {{
        var words = ev.target.value.toLowerCase().split(/\\s+/).filter(Boolean), any = false;
        lessons.forEach(function (lesson) {{
          var text = lesson.textContent.toLowerCase(), fits = words.every(function (w) {{ return text.indexOf(w) >= 0; }});
          lesson.hidden = !fits; any = any || fits;
        }});
        document.querySelectorAll(".part").forEach(function (part) {{ part.hidden = !part.querySelector(".lesson:not([hidden])"); }});
        none.hidden = any;
      }});
    }})();
  </script>
</body>
</html>
'''
(root / "docs/learn").mkdir(exist_ok=True)
(root / "docs/learn/index.html").write_text(page, encoding="utf-8", newline="\n")

out = [f"# Video tutorials\n\n{len(lessons)} short videos, one per task, about {minutes} minutes in all. Each one shows the real app on a demo car, with the steps written next to the picture (no sound, in English). They play on the website, where you can also [search them and jump to a step]({site}learn/).\n\nYou can follow along without a car: open Klemme15 and choose **Open demo car**.\n"]
for chapter, items in chapters.items():
    out.append(f"## {chapter}\n\n| Video | What it shows | Length |\n|---|---|---|")
    out += [f'| [{l["title"]}]({site}learn/#{l["id"]}) | {l["summary"]} | {clock(l["seconds"])} |' for l in items]
    out.append("")
out.append(f"## Something missing?\n\nEvery guided test has a video, and so do the service functions people need most. The others, mostly restarting a module or testing a single part, run the same way as one of these. If you got stuck somewhere no video covers, [say so in the discussions](https://github.com/Expos-AI/Klemme15/discussions). How the videos are made: [tools/Klemme15.Tutorials](../tools/Klemme15.Tutorials/README.md).\n")
(root / "docs/TUTORIALS.md").write_text("\n".join(out), encoding="utf-8", newline="\n")
print(f"{len(lessons)} lessons, {len(chapters)} chapters, {minutes} minutes")
