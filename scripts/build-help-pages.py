#!/usr/bin/env python3
# Klemme15: open-source BMW diagnostics
# Copyright (C) 2026 Kindric Castro
# SPDX-License-Identifier: GPL-3.0-or-later
"""Writes the website's help pages (docs/help, in English): one page for each problem owners search for.

The text is here. Fault meanings come from src/Klemme15.Data/db/bmw-codes.json, so the pages say what the app says.
Run it after changing either, then scripts/build-code-pages.py if a page was added (it writes the sitemap).
DocsTests fails when the pages and the data differ.

    python scripts/build-help-pages.py
"""
import html
import json
import pathlib
import re

ROOT = pathlib.Path(__file__).resolve().parent.parent
DOCS = ROOT / "docs"
SITE = "https://expos-ai.github.io/Klemme15/"
REPO = "https://github.com/Expos-AI/Klemme15"
REPORT = f"{REPO}/issues/new?template=beta-report.yml"
SHOTS = "https://raw.githubusercontent.com/Expos-AI/Klemme15/screenshots/"
CODES = json.loads((ROOT / "src/Klemme15.Data/db/bmw-codes.json").read_text(encoding="utf-8"))["modules"]
# The look is the "E46 on a Mac" page's, so the two can't drift apart.
STYLE = re.search(r"  <style>\n(.*?)\n  </style>", (DOCS / "e46-mac.html").read_text(encoding="utf-8"), re.S).group(1)
STYLE += """
    main h3 { margin: 26px 0 6px; font-size: 19px; }
    main video { max-width: 100%; height: auto; display: block; border: 2px solid var(--ink); border-radius: 3px; margin: 14px 0 8px; }
    .button + a { display: inline-block; margin-top: 12px; }
    main .note { border-left: 4px solid #B3261E; padding-left: 16px; }
    main table { border-collapse: collapse; width: 100%; max-width: 860px; margin: 14px 0 18px; }
    main th, main td { text-align: left; vertical-align: top; padding: 9px 14px 9px 0; border-bottom: 1px solid var(--rule); }
    main tbody th { font-family: var(--mono); font-weight: 500; white-space: nowrap; }"""
e = html.escape


def codes(module, wanted, version=None):
    rows = []
    for code in wanted:
        entry = CODES[module][code]
        for one in entry if isinstance(entry, list) else [entry]:
            if version is None or version in one.get("variants", []):
                rows.append(f'          <tr><th scope="row">{code}</th><td>{e(one["text"])}</td></tr>')
    return ("      <table>\n        <thead><tr><th>Code</th><th>What it means</th></tr></thead>\n        <tbody>\n"
            + "\n".join(rows) + "\n        </tbody>\n      </table>")


def clip(name, label, note):
    return (f'      <video controls muted playsinline preload="none" width="1600" height="900" poster="../media/learn/{name}.jpg" '
            f'src="../media/learn/{name}.mp4" aria-label="{e(label)}"></video>\n      <p class="small">{note}</p>')


def shot(name, alt):
    return f'      <img src="{SHOTS}{name}.png" alt="{e(alt)}" width="1440" height="900" loading="lazy">'


CONNECT = f"""      <h2>What you need</h2>
      <ul>
        <li>A laptop with Windows, macOS or Linux, and Klemme15, which is free.</li>
        <li>A K+DCAN USB cable with an FTDI chip and a K-line / D-CAN switch. Set it to D-CAN for the E90 family and newer, and to K-line for the E46 and an E60 built before March 2007. The <a href="{REPO}/blob/main/docs/CABLE.md">cable guide</a> lists the other models.</li>
      </ul>"""

PAGES = {
    "bmw-misfire-codes.html": dict(
        short="Misfire codes",
        title="BMW misfire codes 29CD to 29D2: find the cause",
        desc="What BMW misfire codes 29CC, 29CD, 29CE, 29CF, 29D0, 29D1 and 29D2 mean, which cylinder each one names, and how to find out if it's the coil, the spark plug or something else before you buy parts.",
        lede="The code tells you which cylinder is misfiring. It doesn't tell you why. Swapping one coil usually gets you most of the way, and it costs nothing.",
        body=f"""      <p class="note">If the engine light is flashing, stop driving. Unburnt fuel is reaching the catalytic converter and can ruin it.</p>
      <h2>Which cylinder each code names</h2>
      <p>These are BMW's own codes on E90-family petrol engines such as the N52, N54, N46 and N55. Cylinder 1 is the one at the front of the engine.</p>
{codes("E9x.DME", ["29CC", "29CD", "29CE", "29CF", "29D0", "29D1", "29D2", "29D9", "2E77"])}
      <p>A standard OBD reader shows misfires as P0300 to P0306 instead. P0300 means no single cylinder, and P0301 to P0306 name cylinders 1 to 6.</p>
      <h2>One cylinder misfires</h2>
      <ol>
        <li>Switch the engine off and let it cool. Swap that cylinder's ignition coil with the one next to it.</li>
        <li>Clear the faults, drive, and read them again.</li>
        <li>If the misfire moved with the coil, the coil is bad. Replace it.</li>
        <li>If it stayed, do the same with the spark plug. Look for worn electrodes, oil or cracked porcelain. Oil in the plug wells usually means the valve cover gasket is leaking.</li>
        <li>If it still stays, what's left is the injector, a vacuum leak near that cylinder or low compression. Have the compression measured before you buy an injector.</li>
      </ol>
      <p>On an N54 or N53, don't swap the injectors between cylinders. Each one is calibrated for its place and has to be coded to it.</p>
      <h2>Several cylinders misfire</h2>
      <p>Then it's rarely the coils. Look for something the cylinders share: a vacuum leak, weak fuel delivery, the power supply to the coils, or the valve timing. If VANOS or Valvetronic faults are stored too, follow those first, because they can cause misfires on several cylinders.</p>
      <h2>Let Klemme15 walk you through it</h2>
      <p>Klemme15 reads the codes and has a misfire check on its Tests page. It asks what you've already swapped, reads the fuel trims at idle and at 2,500 rpm, and tells you what to check next.</p>
{clip("misfire", "Track down a misfire", 'A demo car with made-up values. <a href="../learn/#misfire">The steps in writing</a>.')}
      <p>The misfire check hasn't been confirmed on a real car yet. If it points at a part, check another way before you buy it, and please <a href="{REPORT}">tell us how it went</a>.</p>
{CONNECT}"""),
    "bmw-airbag-light.html": dict(
        short="Airbag light",
        title="BMW airbag light on: read the code yourself",
        desc="How to read the airbag fault on a BMW E46 or E90 with your own laptop, free, what the common codes mean, what you can safely check yourself and what to leave to a workshop.",
        lede="Most cheap OBD readers only see the engine, so they find nothing when the airbag light is on. The fault is in the airbag module, and it names the circuit that has the problem.",
        body=f"""      <p class="note">While the light is on, an airbag or belt tensioner may not work in a crash. Reading the fault is safe. Before you unplug anything, switch the ignition off, disconnect the battery and wait a few minutes. Never measure an airbag circuit with a multimeter, because its current can set the airbag off.</p>
      <h2>Codes on the E90 family</h2>
{codes("E9x.ACSM", ["93A9", "93AB", "93AC", "93AD", "93B2", "93B3", "93BB", "93C1", "93C2"])}
      <p>The <a href="../fault-codes/">full list</a> has the rest.</p>
      <h2>Codes on an early E46</h2>
      <p>Early E46s have an airbag module called MRS3. Later ones have the MRS4, which numbers many faults differently, so a code list for the wrong one sends you to the wrong part. Klemme15 tells the two apart by part number. These are for the MRS3:</p>
{codes("E46.MRS", ["05", "06", "11", "12", "1A"], "mrs3")}
      <p>On one owner's 1999 E46, codes 05, 11, 12 and 1A matched a repair shop's report. Every code for both modules is on the <a href="../fault-codes/e46.html">E46 page</a>.</p>
      <h2>What you can check yourself</h2>
      <ul>
        <li>A seat circuit: with the battery disconnected, look for a loose or corroded plug under the seat, above all if the seat has been moved or taken out.</li>
        <li>Passenger seat occupancy: often the sensor mat in the seat, which is a known wear part. Check its plug first.</li>
        <li>A front door's side airbag on an E46: the airbag's plug inside the door, especially if the door panel has been off. Its locking tab has to click home.</li>
        <li>The supply voltage: a weak battery or an old jump start can leave this behind. Charge the battery, clear the fault and see if it comes back.</li>
      </ul>
      <p>Leave the rest to a workshop. An airbag can fire while someone works on its wiring.</p>
      <h2>Turning the light off</h2>
      <p>Clearing the fault only helps once the cause is fixed. Klemme15 reads the memory again straight after clearing and marks any fault that comes right back, so you know whether it's really gone.</p>
{CONNECT}
      <h2>Step by step</h2>
      <ol>
        <li>Plug in the cable and turn the ignition on with the engine off.</li>
        <li>Pick your car in the Garage, press Connect to my car and choose the cable's port.</li>
        <li>Press Run quick test, then open the airbag module's faults.</li>
      </ol>
{shot("49-faults-open", "The Faults page in Klemme15 with a fault opened, on a demo car")}"""),
    "bmw-battery-registration.html": dict(
        short="Battery registration",
        title="Register a new BMW battery yourself, free",
        desc="How to register a new battery on a BMW E90, E60, E87, E70 and other E-series cars with your own laptop and a USB cable, free, when you need coding as well, and what has been tested.",
        lede="After a battery change the engine computer still charges as if the old, worn battery were in the car. Registering tells it there's a new one.",
        body=f"""      <h2>Registering or coding?</h2>
      <p>If the new battery is the same type and the same capacity as the old one, you only need to register it. Compare the labels: the type is AGM or standard, and the capacity is the number in Ah.</p>
      <p>If the type or the capacity is different, the car's coding has to be changed as well. Klemme15 doesn't do that. The easy way out is to buy a battery that matches the old label.</p>
      <h2>Which cars</h2>
      <p>Klemme15 can register a battery on most engine computers of the E90 family, and of the 1 Series, E60, E70, E84 and E89 on D-CAN. On many of them, including the N52's and N54's, it works over the cable alone. Some others need BMW's own files from an ISTA or INPA install you already have. Klemme15 says which applies when it's connected to your car.</p>
{CONNECT}
      <h2>Step by step</h2>
      <ol>
        <li>Fit the battery, then turn the ignition on with the engine off. It has to read at least 12 V.</li>
        <li>Plug in the cable, pick your car in the Garage and press Connect to my car.</li>
        <li>Open the Service page and search for battery. Pick Register a new battery.</li>
        <li>Turn on experimental functions with the switch at the bottom left. Every function that writes to the car is behind it.</li>
        <li>Press Check the car, confirm that the battery matches the old one, then press Run.</li>
        <li>If the battery change left low-voltage faults behind, clear them on the Vehicle page and see that they stay away.</li>
      </ol>
{shot("18-service", "The Service page in Klemme15 on a demo car")}
      <h2>What has been tested</h2>
      <p>It has been done on one real car so far, a 2006 E90 325i with the N52 engine, and the engine computer accepted it. On every other car it's still to be confirmed. If you try it, please <a href="{REPORT}">tell us how it went</a>.</p>
      <h2>If a new battery goes flat again</h2>
      <p>Then something is probably keeping the car awake, or the alternator isn't charging it. Klemme15 has a step-by-step hunt for both: press Battery going flat? on the Faults page. <a href="../learn/#battery-drain">This video shows how it works</a>.</p>"""),
    "bmw-steering-lock-warning.html": dict(
        short="Steering lock warning",
        title="BMW red steering wheel warning: what to do",
        desc="What the red steering wheel warning means on a BMW E90, E91, E92 or E93, why the car may not start, what to check first, and how to clear the steering lock counters on early cars.",
        lede="A steering wheel symbol on the dash of an E90, or a car that won't switch on, often comes from the electric steering lock. Start with the battery before you think about parts.",
        body=f"""      <h2>Check these first</h2>
      <ol>
        <li>Charge the battery fully. A weak battery is the most common reason the lock doesn't open.</li>
        <li>Turn the steering wheel gently left and right while you start the car. If that helps, the lock's motor is struggling.</li>
        <li>Read the faults in the key module, which is called CAS. These two are about the lock:</li>
      </ol>
{codes("E9x.CAS", ["A114", "A119"])}
      <p>For those, check the fuse that feeds the lock and its plug at the steering column. An A0AA can also stop the lock from opening, and owners have linked it to low voltage while cranking.</p>
      <h2>Clearing the counters on an early E90</h2>
      <p>Early E90, E91, E92 and E93 cars with a key slot and without Comfort Access count how often the lock has had trouble. When the counters are full, the steering wheel turns red and the car may not start. Klemme15 can show the lock's values and clear those counters.</p>
      <p class="note">This buys time. It doesn't repair anything. The counters fill up because the lock is wearing out, so plan to have it replaced soon.</p>
      <p>Before you try it, you should know:</p>
      <ul>
        <li>It needs BMW's own files, from an ISTA or INPA install you already have. Klemme15 doesn't include them.</li>
        <li>It's experimental and marked high risk. Nobody has confirmed it on a real car yet.</li>
        <li>The battery has to read at least 12.5 V, and the car has to be parked with the key in the slot.</li>
        <li>It only clears counters. Klemme15 never touches keys or the immobiliser.</li>
      </ul>
{clip("steering-lock", "Clear the steering lock counters", 'A demo car. <a href="../learn/#steering-lock">The steps in writing</a>.')}
      <h2>If the warning comes back</h2>
      <p>Then the lock itself has failed. A new one has to be paired with the key module, which needs a dealer or a shop with the dealer software. Some specialists repair the old lock instead, so ask around before you buy one.</p>
{CONNECT}
      <p>If you've cleared the counters on your car, or tried to, please <a href="{REPORT}">tell us how it went</a>. It's one of the things owners ask about most.</p>"""),
    "kdcan-cable-not-connecting.html": dict(
        short="Cable won't connect",
        title="K+DCAN cable won't connect to your BMW: fixes",
        desc="A K+DCAN cable that finds no modules, or only the engine: which way the switch goes for the E46, E60 and E90, the 1 ms latency setting, clone FTDI chips and the other usual causes, in order.",
        lede="When no module answers, it's nearly always the cable or one of its settings. The same checks help whether you use INPA, ISTA or Klemme15.",
        body=f"""      <h2>Nothing answers</h2>
      <ol>
        <li>Turn the ignition on with the engine off. The dash lights should be on.</li>
        <li>Check the switch on the cable. Unplug the cable before you move it.</li>
        <li>Close every other program that uses the cable. Only one can have it open at a time.</li>
        <li>Pick the right port. On Windows it's a COM port, on a Mac it starts with <code>cu.usbserial</code>, and on Linux it's <code>/dev/ttyUSB0</code>. If it isn't there, unplug the cable and plug it in again.</li>
        <li>Put a charger on the battery. Below about 12 V many modules don't answer reliably.</li>
      </ol>
      <h2>Which way the switch goes</h2>
      <table>
        <thead><tr><th>Car</th><th>Switch</th></tr></thead>
        <tbody>
          <tr><td>E90, E91, E92, E93</td><td>D-CAN</td></tr>
          <tr><td>E60, E61, E63, E64 from March 2007, 1 Series from March 2007, E70, E71, E84, E89</td><td>D-CAN</td></tr>
          <tr><td>E60, E61, E63, E64 before March 2007</td><td>K-line</td></tr>
          <tr><td>E46, E39, E53, E38, E36, Z4 E85 and E86, X3 E83 to 2006</td><td>K-line</td></tr>
        </tbody>
      </table>
      <p>K-line connects pins 7 and 8 of the plug, and D-CAN separates them. A cheap cable without a switch often has them joined for good. It works on an E46 and not on an E90. A 2006 or early 2007 car can need the other position, so try it once if nothing answers.</p>
      <h2>Only the engine and gearbox answer</h2>
      <p>On an E46 and other K-line cars those two are on pin 7 and everything else is on pin 8. The cable isn't joining the two, so set the switch to K-line. If that changes nothing and your car has a round 20-pin plug under the bonnet, use that one with an adapter.</p>
      <h2>Everything but the engine answers</h2>
      <p>That's the reverse: the cable reaches pin 8 and not pin 7. Unplug it, move the switch, plug it back in and try again.</p>
      <h2>It connects, then drops out</h2>
      <ul>
        <li>On Windows, set the latency to 1 ms. Open Device Manager, Ports, USB Serial Port, Properties, Port Settings, Advanced, and choose 1 under Latency Timer. Then unplug the cable and plug it in again.</li>
        <li>Many cables have a copied FTDI chip. Plenty of them work, but they're a common cause of lost connections, so try another cable.</li>
        <li>Cables with a CH340, PL2303 or CP210x chip can work on K-line cars, but their timing is less dependable.</li>
      </ul>
      <h2>Let Klemme15 check it</h2>
      <p>Klemme15 is free and has a Check cable button. It tells you which chip the cable has, if the chip is probably a copy, if another program has the port, and what the latency is on Windows and Linux. It sends nothing to the car.</p>
{clip("cant-connect", "When it won't connect", 'A made-up connection problem. <a href="../learn/#cant-connect">The steps in writing</a>.')}
      <p>The <a href="{REPO}/blob/main/docs/CABLE.md">cable guide</a> has the details, with Linux permissions and Wi-Fi cables. If you're still stuck, save the traffic log on the Log page and <a href="{REPO}/issues/new/choose">open an issue</a>. Leave your VIN out of it.</p>"""),
}


def write(file, title, desc, lede, body, buttons):
    here = SITE + "help/" + ("" if file == "index.html" else file)
    others = ", ".join(f'<a href="{f}">{e(p["short"])}</a>' for f, p in PAGES.items() if f != file)
    more = f'\n      <h2>More help</h2>\n      <p>{others}, <a href="../e46-mac.html">E46 on a Mac</a>.</p>' if file != "index.html" else ""
    out = f"""<!doctype html>
<html lang="en">
<head>
  <!-- Written by scripts/build-help-pages.py. Change that, not this file. -->
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <title>{e(title, False)} | Klemme15</title>
  <meta name="description" content="{e(desc)}">
  <link rel="canonical" href="{here}">
  <meta property="og:type" content="article">
  <meta property="og:url" content="{here}">
  <meta property="og:title" content="{e(title)}">
  <meta property="og:description" content="{e(desc)}">
  <meta property="og:image" content="{SITE}brand/klemme15-social.png">
  <meta name="twitter:card" content="summary_large_image">
  <meta name="theme-color" content="#EDEFEA">
  <link rel="icon" href="../brand/klemme15-icon.svg" type="image/svg+xml">
  <link rel="preconnect" href="https://fonts.googleapis.com">
  <link rel="preconnect" href="https://fonts.gstatic.com" crossorigin>
  <link href="https://fonts.googleapis.com/css2?family=Archivo:wdth,wght@75..125,400..800&family=IBM+Plex+Mono:wght@400;500&display=swap" rel="stylesheet">
  <style>
{STYLE}
  </style>
</head>
<body>
  <header>
    <div class="wrap">
      <a class="brand" href="../"><img src="../brand/klemme15-icon.svg" alt="" width="30" height="30">Klemme15</a>
      <nav aria-label="Main"><a href="./">Help</a><a href="../fault-codes/">Fault codes</a><a href="../learn/">Tutorials</a><a class="get" href="../#download">Download</a></nav>
    </div>
  </header>
  <main>
    <div class="wrap top">
      <h1>{e(title, False)}</h1>
      <p class="lede">{lede}</p>
{buttons}{body}{more}
    </div>
  </main>
  <footer><div class="wrap"><p>Copyright © 2026 Kindric Castro. GPL-3.0. Klemme15 is a beta and comes with no warranty. It's an independent open-source project, not affiliated with or endorsed by BMW AG. BMW is a trademark of BMW AG.</p></div></footer>
</body>
</html>
"""
    (DOCS / "help").mkdir(exist_ok=True)
    (DOCS / "help" / file).write_text(out, encoding="utf-8", newline="\n")
    print(f"docs/help/{file}: {len(out) // 1024} KB")


if __name__ == "__main__":
    button = '      <p><a class="button" href="../#download">Download Klemme15, free</a> <a href="../fault-codes/">Look up a code</a></p>\n'
    for name, p in PAGES.items():
        write(name, p["title"], p["desc"], p["lede"], p["body"], button)
    links = "\n".join(f'      <h2><a href="{f}">{e(p["title"], False)}</a></h2>\n      <p>{p["lede"]}</p>' for f, p in PAGES.items())
    links += '\n      <h2><a href="../e46-mac.html">Read BMW E46 fault codes on a Mac</a></h2>\n      <p>What you need and how to do it, without Windows or a virtual machine.</p>'
    write("index.html", "Help with common BMW problems",
          "Step-by-step help for common BMW E-series problems: misfire codes, the airbag light, battery registration, the steering lock warning and cables that won't connect.",
          "What the warning means, what to check first, and where a free diagnostic app helps.", links, "")
