<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/brand/klemme15-lockup-dark.svg">
    <img alt="Klemme15" src="docs/brand/klemme15-lockup-light.svg" width="360">
  </picture>
</p>

<p align="center">Free, open-source diagnostics for older BMWs.<br>Every module's faults, explained in plain words and what to check first, on your own laptop. In English, German, Bulgarian or Russian.</p>

<p align="center">
  <a href="https://github.com/Expos-AI/Klemme15/releases"><img alt="Latest release" src="https://img.shields.io/github/v/release/Expos-AI/Klemme15?include_prereleases&style=flat-square&label=release&labelColor=121A23&color=8CCBEA"></a>
  <a href="https://github.com/Expos-AI/Klemme15/actions/workflows/build.yml"><img alt="Tests on Windows, macOS and Linux" src="https://img.shields.io/github/actions/workflow/status/Expos-AI/Klemme15/build.yml?branch=main&style=flat-square&label=tests&labelColor=121A23"></a>
  <a href="LICENSE"><img alt="License: GPL-3.0-or-later" src="https://img.shields.io/badge/license-GPL--3.0--or--later-8CCBEA?style=flat-square&labelColor=121A23"></a>
  <a href="https://github.com/Expos-AI/Klemme15/releases"><img alt="Downloads" src="https://img.shields.io/github/downloads/Expos-AI/Klemme15/total?style=flat-square&label=downloads&labelColor=121A23&color=8CCBEA"></a>
  <a href="https://github.com/sponsors/Expos-AI"><img alt="Sponsor Klemme15" src="https://img.shields.io/badge/sponsor-Klemme15-DB61A2?style=flat-square&logo=githubsponsors&logoColor=white&labelColor=121A23"></a>
</p>

<p align="center"><a href="https://expos-ai.github.io/Klemme15/#download"><b>Download for Windows, macOS or Linux</b></a><br>
<a href="https://expos-ai.github.io/Klemme15/">Website</a> &nbsp; <a href="https://expos-ai.github.io/Klemme15/de/">Auf Deutsch</a> &nbsp; <a href="https://expos-ai.github.io/Klemme15/bg/">На български</a> &nbsp; <a href="https://expos-ai.github.io/Klemme15/ru/">На русском</a> &nbsp; <a href="#will-it-work-on-my-car">Supported cars</a> &nbsp; <a href="https://expos-ai.github.io/Klemme15/fault-codes/">Fault code lookup</a> &nbsp; <a href="#quick-start">Quick start</a> &nbsp; <a href="docs/BETA.md">Tester guide</a></p>

<p align="center">No ads, kept going by owners and shops like <a href="#supporters">RPM Motorsport</a>.<br><a href="https://github.com/sponsors/Expos-AI"><b>Sponsor Klemme15</b></a> or <a href="https://paypal.me/KindricC"><b>leave a tip with PayPal</b></a></p>

![Klemme15 after a quick test of an E90 325i demo car: every module on a top view of the car, its faults and the dash message history](https://github.com/Expos-AI/Klemme15/raw/screenshots/11-e90-325i-vehicle.png)

Klemme15 is free BMW diagnostic software for the E-series: the E46, E90, E60, E70 and more. You plug a K+DCAN cable into the car, run it on your own Windows, Mac or Linux laptop, and it reads the faults and dash warnings from every module and tells you what they mean. It also runs graphed tests, does service jobs like battery registration, and backs up and codes comfort modules. There's no account and no subscription, and nothing you read from the car leaves your computer.

The name comes from terminal 15 (Klemme 15 in BMW's wiring diagrams), the wire that goes live when you turn the key. That's when the car can be asked what's wrong.

## What it looks like

[![Video: Klemme15 on the maintainer's own E90, 3 and a half minutes](docs/media/video.jpg)](https://www.youtube.com/watch?v=C7myIZwjTcg)

Klemme15 on my own E90, next to a cheap scanner ([3:34 on YouTube](https://www.youtube.com/watch?v=C7myIZwjTcg)).

<table>
  <tr>
    <td width="50%"><img src="https://github.com/Expos-AI/Klemme15/raw/screenshots/17-faults-guide.png" alt="A fault explained in plain words, with troubleshooting steps"><br>Each fault in plain words, with what to check, in order.</td>
    <td width="50%"><img src="https://github.com/Expos-AI/Klemme15/raw/screenshots/19-tests.png" alt="The fuel trim test with its graph and verdict"><br>Guided tests that graph the engine and end with a verdict.</td>
  </tr>
  <tr>
    <td><img src="https://github.com/Expos-AI/Klemme15/raw/screenshots/26-chain-verdict.png" alt="The vacuum leak hunter's verdict"><br>Step-by-step checks that reason like a mechanic.</td>
    <td><img src="https://github.com/Expos-AI/Klemme15/raw/screenshots/29-ghost-hunter.png" alt="The Ghost Hunter watching for a fault while driving"><br>The Ghost Hunter catches faults that only happen sometimes.</td>
  </tr>
  <tr>
    <td><img src="https://github.com/Expos-AI/Klemme15/raw/screenshots/08-live.png" alt="Live data with a search box to add any value"><br>Live data, with any value the engine computer reports.</td>
    <td><img src="https://github.com/Expos-AI/Klemme15/raw/screenshots/39-mileage-check.png" alt="The pre-purchase check comparing the mileage each module remembers"><br>A pre-purchase check that compares every module's mileage.</td>
  </tr>
</table>

**[Video tutorials](https://expos-ai.github.io/Klemme15/learn/)**: 101 short videos, one per task, from the first start to coding, with one for every guided test. Each step is written next to the picture. The [full list](docs/TUTORIALS.md) links every video.

Every screenshot is from the demo cars, rendered on each change. More are on the [screenshots branch](https://github.com/Expos-AI/Klemme15/tree/screenshots).

## At a glance

<table>
  <tr><td width="120">Price</td><td>Free and open source (GPL-3.0). No account, no subscription, no ads, nothing locked.</td></tr>
  <tr><td width="120">Runs on</td><td>Windows 10 and 11, macOS (Apple chip or Intel) and Linux. Nothing else to install.</td></tr>
  <tr><td width="120">Cars</td><td>E-series BMWs from 1996 on: E46, the E90 family, E60, E70, X1, Z4 and more (<a href="#will-it-work-on-my-car">the full list</a>).</td></tr>
  <tr><td width="120">You need</td><td>A K+DCAN USB cable with a switch (<a href="#what-you-need">which one</a>). BMW's own software is optional.</td></tr>
  <tr><td width="120">Language</td><td>English, German, Bulgarian or Russian, including every fault meaning, guide, guided test, Check Control message and service description. It follows your computer, and you can switch in the Garage without restarting (<a href="docs/TRANSLATING.md">details</a>). The <a href="docs/COMMAND-LINE.md">command-line tool</a> and the <a href="docs/HEADLESS.md">phone dashboard</a> speak them too. Bulgarian and Russian are new and in beta: no mechanic who speaks them has read them yet.</td></tr>
  <tr><td width="120">Your data</td><td>Stays on your computer. No telemetry, no server, and it only goes online when you ask.</td></tr>
  <tr><td width="120">Status</td><td>Beta. The core is confirmed on a real E90; anything that writes to the car stays experimental until it's confirmed too (<a href="#status">details</a>).</td></tr>
</table>

## Supporters

These people and businesses have left a tip to help keep Klemme15 going. Thank you.

- **[RPM Motorsport](https://rpmmotorsport.net)**, Victoria, BC, the first business to support Klemme15

Want to be on it? [Sponsor on GitHub](https://github.com/sponsors/Expos-AI) or [tip with PayPal](https://paypal.me/KindricC), then say how you'd like to be listed.

Names are only added with permission, so the list grows as people say yes. If you've left a tip and would like to be listed, with your name or business and a link if you want one, or taken off the list, send a message or [open an issue](https://github.com/Expos-AI/Klemme15/issues/new/choose). Being listed is a thank-you, not an endorsement: supporters haven't reviewed or vouched for the software.

## Why you can trust it

- Every line of code is public, and anyone can read what Klemme15 sends to a car. The full test suite runs on Windows, macOS and Linux on every change, and the screenshots on this page are rendered from the demo cars by that same run.
- Releases are built by GitHub from the public code, never on someone's laptop. Each one comes with checksums and a signed record of the exact commit it was built from, so you can [check your download](SECURITY.md#verifying-your-download).
- It reads by default. Clearing faults asks first, then reads again and marks any fault that came straight back as active now, and anything that switches a part on or writes to a module checks the car, asks you to confirm each requirement and is backed up or handed back afterwards ([safety](#safety)).
- Some things it will never do: flash software, touch keys or the immobiliser, code the key module or change mileage. Those lines are written into the project's rules and checked by its tests.
- No BMW software, files or texts are inside it. Fault meanings are written from public sources, with the sources listed ([legal](#legal)).
- This page says plainly what has and hasn't been confirmed on a real car.

## Status

It's a beta. It has been tested on a 2006 E90 325i over D-CAN: the quick test, reading and clearing faults (Shadow and Info memory included), the dash message history, live data, the fuel trim test and battery registration. In EDIABAS mode (with your own BMW files) the quick test with BMW's fault texts and the brake fluid, spark plug and vehicle check resets have been tested too, and an owner's 2004 E60 520i has been read both that way and without BMW files, with the same faults. The rest is built from published research on each module and checked against simulated cars until someone tries it on a real one. Anything that drives a part or writes to a module, battery registration included, stays behind the experimental switch until it's been confirmed on a car.

[Confirmed on real cars](https://expos-ai.github.io/Klemme15/confirmed/) lists seven BMWs owners have tested, what works on each and what's still to be tried. Nobody has reported on an E39, E53, E85, E83, E38 or E36 yet. If you own one and a K+DCAN cable, one quick test and its log tell more than weeks of research: press **Tell us how it went** after it, and the [tester guide](docs/BETA.md) says what else to try.

## Will it work on my car?

| Family | Cable switch | Without BMW files | With your BMW files (EDIABAS mode) |
|---|---|---|---|
| E90/E91/E92/E93 3 Series (2006-2013) | D-CAN | Every module's faults and dash messages, engine readings, live data, tests, coding backups, battery registration (most engine computers), Valvetronic learning (N52 engines only) | Every module's readings and service functions, BMW fault texts |
| E81/E82/E87/E88 1 Series, E60/E61 5 Series, E63/E64 6 Series (2007 on), E70 X5 / E71 X6, E84 X1, E89 Z4 | D-CAN | Like the E90 family | Like the E90 family |
| E60/E61 5 Series, E63/E64 6 Series (2003 to February 2007) | K-line | Every module's faults and engine live data, read only for now (both confirmed on a 2004 520i) | Every module's faults, readings and service functions |
| E46 3 Series (1999-2006), E39 5 Series, E53 X5, E38 7 Series, E85/E86 Z4 | K-line | Module identification, engine faults and live data (OBD-II, plus BMW's own fault codes on the MS42, MS43 and MS45), every module's fault memory (layouts confirmed on six modules so far), the airbag module's own fault meanings (early and late E46 modules told apart), meanings for the E46 body module and the MS42 engine computer, fix guides for common E46 faults, health history, the fuel trim test | Every module's faults, readings and service functions |
| E36 3 Series (1996-1999), E83 X3 (2004-2006), both in beta | K-line | Engine faults, live data and the fuel trim test (OBD-II), and the other modules' fault memory read as on the E46 (not tried on these cars yet) | Not tried yet |

Your chassis code is on the sticker in the door jamb. All-wheel-drive models, the E46 coupes and convertibles, the M cars and the diesels sold outside North America are listed under their own names in the app. Tips and tests written for one engine aren't offered on another, so a diesel doesn't get the fuel trim test and only engines with an electric water pump (N51 to N55) get the pump tests.

The E90 family has been tested on a car the furthest. On the E46, owners' logs have confirmed the fault memory layouts of six modules and the airbag module's meanings against a shop's report ([#40](https://github.com/Expos-AI/Klemme15/issues/40)). The rest is built from BMW's module data and checked against simulated cars, and each [test report](docs/BETA.md) moves one closer to confirmed. The E36 and E83 are still being mapped from owner reports ([E36 tester guide](docs/E36-BETA.md)).

Not supported: cars built before 1996 (E30, E32, E34, E31 and early E36), the 7 Series E65/E66, X3s built from late 2006 on, the Mini, and F- and G-series cars, which use an Ethernet cable. 1 Series cars (E87 family) built before March 2007 have no D-CAN and need EDIABAS mode.

## What you need

A K+DCAN USB cable with a K-line / D-CAN switch and an FTDI chip, the kind sold for INPA and NCS Expert. Every real-car test so far used the [AntiBreak K+DCAN cable with switch](https://www.amazon.com/dp/B079KC43WG). Klemme15 checks the cable before it connects, and the [cable guide](docs/CABLE.md) covers the usual problems.

Have a Bluetooth or USB ELM327 adapter instead? On D-CAN cars it works too, with or without BMW files, slower than a cable and new ([how](docs/CABLE.md#elm327-adapters)).

A 64-bit computer with Windows 10 or 11, macOS (Apple chip or Intel) or Linux. Nothing else needs installing.

BMW's own files are optional. If you have an ISTA, INPA or EDIABAS install, Klemme15 can use its files for every module's readings, the service functions and BMW's fault texts. On Windows it finds them by itself; on a Mac or Linux, copy the Ecu folder over from the Windows PC and choose it in the Garage (confirmed on a car on Windows so far). Klemme15 never includes them.

## Install

On Windows you can use [Scoop](https://scoop.sh):

```powershell
scoop bucket add klemme15 https://github.com/Expos-AI/Klemme15
scoop install klemme15
```

On any system you can download the zip for your computer from [Releases](https://github.com/Expos-AI/Klemme15/releases) and unzip it. There's no installer. On Windows and Linux, run `Klemme15`; on a Mac, drag `Klemme15.app` to Applications and open it ([an E46 on a Mac, step by step](https://expos-ai.github.io/Klemme15/e46-mac.html)). The command-line tool is in the `cli` folder.

| Your computer | Download |
|---|---|
| Windows 10 or 11 | `Klemme15-v<version>-win-x64.zip` |
| Mac with an Apple chip (M1 or later) | `Klemme15-v<version>-osx-arm64.zip` |
| Mac with an Intel chip | `Klemme15-v<version>-osx-x64.zip` |
| Linux (64-bit Intel or AMD) | `Klemme15-v<version>-linux-x64.zip` |
| Raspberry Pi and other 64-bit ARM Linux ([which Pi](docs/HEADLESS.md#which-raspberry-pi)) | `Klemme15-v<version>-linux-arm64.zip` |

### The first time you open it

Klemme15 isn't signed with a paid Microsoft or Apple certificate yet, so both systems ask once whether you trust it. On Windows, if a blue "Windows protected your PC" box appears, click More info, then Run anyway (installing with Scoop skips this). On a Mac, double-click Klemme15; when macOS says it can't check the app, click Done, open System Settings, then Privacy & Security, scroll down and click Open Anyway next to Klemme15. On macOS 14 or older you can right-click Klemme15 and choose Open instead. On Linux, if it doesn't start, make it executable with `chmod +x Klemme15`.

Every release comes with `SHA256SUMS.txt` and a signed record of the code it was built from, so you can [check your download](SECURITY.md#verifying-your-download) before you run it.

### Updating

The arrow button at the bottom of the sidebar checks for a newer version. On Windows and Linux, press **Update now** and Klemme15 downloads it, checks it against the release's checksum and takes the old version's place when it restarts. The folder keeps its name. This works from 0.99.80 on.

On a Mac, or if you'd rather do it yourself, **Download** opens the file for your computer in your browser: unzip it and use it in place of the old folder. Either way your settings, cars and history live in your user folder and are kept. With Scoop, run `scoop update klemme15`.

## Quick start

1. Plug the cable into the OBD port under the dashboard and set its switch: K-line for the E46, E39, E53, E38, Z4 E85/E86, X3 E83 (to 2006), E36 and the E60 family built before March 2007, D-CAN for the E90 family and newer.
2. Switch the ignition on (key position 2, engine off).
3. In Klemme15, pick your car in the Garage (type the model and year, like "2011 328i", if you don't know the chassis code) and press Connect to my car. Choose the cable's port and press Check cable, and fix anything it flags.
4. Press Connect, then Run quick test on the Vehicle page.

No car nearby? Pick any model and press Open demo car. Rather watch it first? Start with [Connect to your car](https://expos-ai.github.io/Klemme15/learn/#connect) in the video tutorials.

## What it does

### Finding out what's wrong

The quick test finds every fitted module with one broadcast and reads its part number and fault memory. Klemme15 knows 45 E90-family modules and 23 E46 modules. Faults are sorted into fix now, worth checking and background, so ten codes don't turn into ten parts, and faults that share one cause (a low-voltage event, several modules that lost contact with the same one, faults stored at the same mileage) are grouped together.

Each fault gets a meaning in plain words. You can [look up a BMW code on the website](https://expos-ai.github.io/Klemme15/fault-codes/) without installing anything, and there are [step-by-step pages](https://expos-ai.github.io/Klemme15/help/) for misfires, the airbag light, battery registration, the steering lock warning and cables that won't connect. Clear the faults and Klemme15 reads them again straight away: any fault that comes right back is marked active now, so you know which ones still have a cause, on every module, old ones included. 1,010 BMW codes are researched with sources: 484 for the E90 family (and shown on other families wherever the module version is the same), 403 for the E46 and the rest for the E60, E70 and E39, all 2,066 standard OBD-II codes are included, and any other code gets a meaning from its number range. BMW's own text for your exact module comes from the free [bmw-unified-db](https://github.com/gediz/bmw-unified-db) download or your own files ([how](docs/FAULT-DATA.md)).

The dash messages explain why the warning triangle is lit when no module has a code: 396 messages are covered, with how serious each one is and what to do ([details](docs/CHECK-CONTROL.md)). The cluster also remembers its last few dozen warnings with the mileage, and Klemme15 tells them as a timeline. Five systems complaining at the same moment is usually one voltage dip, not five faults.

### Testing before you buy parts

Guided tests tell you what to do (idle, hold 2,500 rpm, blip the throttle), graph what the engine does and end with a verdict. There are tests for fuel trims, VANOS, cylinder roughness, a rough idle with the air conditioning on, a car that won't start, the electric water pump and bleeding the cooling system. Each one says whether it has been confirmed on a real car with your engine computer, and when the readings can't be real it says that instead of blaming a part. If you don't have a code to start from, pick what the car does and Klemme15 shows what the car already reports about it and what to check, in order.

Diagnostic chains walk through a mechanic's reasoning step by step. There are seven: vacuum leaks, misfires, low boost on the N54 and N55, the catalytic converter, the crankcase vent valve, charging, and the warm-up (thermostat). They are offered under matching faults on engines they fit, and anyone can write a new one ([how](docs/CHAINS.md)). Under many faults there are multimeter and swap checks for the connector, ground, coil or solenoid involved.

Live data starts with the standard engine values, and you can add anything else the engine computer reports: type knock, VANOS or oil temperature and press Add ([how](docs/LIVE-DATA.md)). Save a set of values as a preset, work out your own values with a formula (AFR from lambda, boost from two pressures), and log a wideband controller (AEM X-Series, 14Point7 Spartan 3) on the same timeline. Where a published source gives one, a line under the value says what a healthy car reads, like the coolant temperature of a warm M52TU or a rested battery. Recordings save as CSV and replay on the Analyse page: values over time with zoom, a second recording laid over the first to compare runs, scatter plots and a tuning-style map, with the healthy range for your engine drawn behind it ([baselines](docs/BASELINES.md)).

### Catching what only happens sometimes

The Ghost Hunter watches for what you're chasing (a misfire, a voltage dip, a lean idle, a chug at idle, overheating, a stall) while you drive and saves the minute before and after each time it happens. The battery drain finder shows what the car recorded about its battery running down, works out how many days your parked current leaves you, and walks you through the fuse-pull hunt. Each quick test also leaves a small record on your computer, so a battery that rests lower each week or fuel trims creeping lean show up before they become faults.

### Doing the job yourself

There are 78 functions, all experimental: service reminder resets, battery registration, the steering lock counter reset for early E90s with a key slot, adaptation resets, Valvetronic and DISA learning, cylinder cut-out, DSC and gearbox functions and more. Battery registration (on most engine computers) and Valvetronic learning (N52 engines only) work over the cable alone; the rest run BMW's own procedures from your files in EDIABAS mode. Each one checks the car first and asks you to confirm every requirement, and if a module refuses, Klemme15 says why and lists the faults it has stored ([the list](docs/SERVICE-FUNCTIONS.md), [how they're kept safe](docs/SERVICE.md)).

### Coding comfort options

On D-CAN cars Klemme15 backs up, compares and restores a comfort module's coding without BMW files. Quick codes (LED bulb warnings off, digital speed, mirror folding and others) only unlock when Klemme15 knows exactly where the option lives on your module, from your NCS Expert reading, from watching another coding tool, or from a map shared by an owner of the identical module ([walkthrough](docs/QUICK-CODES.md)). Every write is backed up, read back and undone if anything is off. Nothing is written below 10.5 V, coding needs 12.5 V, and the FRM3 footwell module, which can corrupt itself on a voltage dip, is only written to at 13.0 V or more.

### Sharing and automating

A snapshot (.k15) puts your whole car in one file that someone helping you can open read-only, with the VIN removed ([how](docs/SNAPSHOTS.md)). Each one has a short fingerprint that shows it wasn't changed, and two snapshots can be compared before and after a repair. A session recording (.k15log) keeps everything Klemme15 asked and the car answered, so it can be played back later without the car; it contains the VIN, so send it privately ([how](docs/RECORDINGS.md), pending field validation). After a service function works in EDIABAS mode, **Save what it sent** keeps the requests it sent and the car's answers (VIN removed); shared on GitHub, one of these can make that function work without BMW files for owners of the same module ([how](docs/CAPTURES.md)). Reading maps are small files, worked out on owners' cars, that let Klemme15 show a module's values without BMW files. The ones that come with it are used by themselves on the Readings page when your car has that engine computer (one so far, the MEV9N46L; pending field validation). **Record for a new map** on the same page records your engine computer during a cold start, so its values can be found too ([how](docs/READING-MAPS.md)).

If you're buying a used BMW, the pre-purchase check compares the mileage every module remembers with each other and with the odometer, so a wound-back or swapped cluster stands out, and it flags safety faults and freshly cleared memories. Reports save as HTML, Markdown or JSON, and there's a short summary for forum posts. There's also a [command line](docs/COMMAND-LINE.md) and a [headless mode](docs/HEADLESS.md) with a phone dashboard and MQTT.

## Safety

Reading is the default and clearing faults asks first. Service functions, tests that switch a part on, and Expert page jobs that do more than read check the car, ask you to confirm each requirement, and hand the part back to the module when they finish, fail or you press Stop. Coding is limited to comfort modules and backed up first. Klemme15 never flashes software, never touches keys or the immobiliser, never codes the key module (CAS) and never changes mileage. Its one job in the key module is clearing the steering lock's event counters ([why](docs/ROADMAP.md#not-planned-on-purpose)).

Only one job uses the cable at a time, and closing Klemme15 while a job runs asks first. If a job is cut off because the cable comes out, the laptop sleeps or Windows restarts, Klemme15 remembers it and says what to do next. While a job runs it keeps the computer awake. Don't use it while driving: set up the Ghost Hunter or a recording before you set off, or have a passenger watch.

## Privacy

What Klemme15 reads from your car stays on your computer. There's no account, no telemetry and no server, and it only goes online when you ask it to. The [privacy policy](PRIVACY.md) lists every file it saves.

[Safety, legal and transparency](docs/LEGAL.md) covers working on the car safely, what experimental means, copyright and BMW's software, trademarks, how good the fault meanings are, and how Klemme15 is made (AI coding tools help write parts of it). Klemme15 comes with no warranty; you use it at your own risk.

## Getting help

To see how something is done, look through the [video tutorials](docs/TUTORIALS.md). For cable or connection problems, start with the [cable guide](docs/CABLE.md). Ask anything else in [Discussions](https://github.com/Expos-AI/Klemme15/discussions), in English or German. For a bug, [open an issue](https://github.com/Expos-AI/Klemme15/issues/new/choose); a snapshot of your car (Faults page, Share snapshot) usually shows what happened. Security problems should be reported privately, as described in [SECURITY.md](SECURITY.md).

## Contributing

Klemme15 is open source, but for now code changes only come from me, so it doesn't take pull requests. Ideas are welcome: [describe yours](https://github.com/Expos-AI/Klemme15/issues/new?template=idea.yml), and if I build it you're thanked by name in the release notes and in [THANKS.md](THANKS.md).

Testing on your car helps most, and the [tester guide](docs/BETA.md) says what to try. You can also share a coding map, a check for a part you've tested, a healthy baseline from your car's log, or a fault meaning with sources ([how](CONTRIBUTING.md)). Everyone who takes part follows the [code of conduct](CODE_OF_CONDUCT.md). Building from source is covered in [CONTRIBUTING.md](CONTRIBUTING.md) and the code's layout in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Legal

Klemme15 contains no BMW software, SGBD files, fault texts, documents or wiring diagrams, and contributions must not add any. Its fault meanings are written from public sources, and its own connection to the car is written from public standards (ISO 14230, ISO 9141-2, SAE J1979) and community knowledge. EDIABAS mode runs files you already have from your own installation; they're never bundled or uploaded, and Klemme15 never unlocks BMW's protected ISTA databases ([fault data](docs/FAULT-DATA.md)).

Klemme15 is an independent project, not affiliated with or endorsed by BMW AG. BMW, ISTA, INPA, NCS Expert, EDIABAS, TIS and WDS are trademarks of BMW AG.

## Credits

[EdiabasLib](https://github.com/uholeschak/ediabaslib) by Ulrich Holeschak (GPLv3) powers EDIABAS mode. [bmw-unified-db](https://github.com/gediz/bmw-unified-db) provides the optional BMW fault texts, downloaded by you and not bundled. The interface is built with [Avalonia UI](https://avaloniaui.net). The standard OBD-II code titles come from [python-OBD](https://github.com/brendan-w/python-OBD) (GPL-2.0-or-later), and the app uses the [Barlow](https://github.com/jpt/barlow) typeface by Jeremy Tribby, with [Sofia Sans](https://github.com/lettersoup/Sofia-Sans) by Lettersoup for Cyrillic letters (both SIL Open Font License 1.1).

## License

Copyright (C) 2026 Kindric Castro. Created and led by Kindric Castro.

GPL-3.0-or-later; see [LICENSE](LICENSE) and [COPYRIGHT](COPYRIGHT). You can change and share the code, but a changed version needs its own name and logo ([the name and the logo](docs/NAME-AND-LOGO.md)). What owners share for the project, such as coding maps and baselines, goes out under the same license ([details](CONTRIBUTING.md#licensing)).

## Support Klemme15

Klemme15 is free and will stay free, with nothing locked, no ads and no account. I build it in my own time because I think every owner should be able to find out what's wrong with their own car. Every report, star and kind word since the first release has kept it going, so thank you. If you'd like to help, here's what makes the biggest difference:

- Tell me how it went on your car. After a quick test, **Tell us how it went** opens a [test drive report](https://github.com/Expos-AI/Klemme15/issues/new?template=beta-report.yml) with your model and results filled in. It moves features from experimental to confirmed for every owner with the same car. Good news is just as useful as bad.
- Report what's wrong. A [bug report](https://github.com/Expos-AI/Klemme15/issues/new/choose) with a snapshot of your car is usually enough to fix it. One E46 owner's logs and shop report are how Klemme15 learned to read every module on that car and name its airbag faults correctly ([#40](https://github.com/Expos-AI/Klemme15/issues/40)).
- Tell another owner about it, in a forum, a group or the comments, or star the repository so others can find it.
- If it saved you a trip to the shop and you'd like to say thanks, you can leave a tip with [PayPal](https://paypal.me/KindricC) or through [GitHub Sponsors](https://github.com/sponsors/Expos-AI). Tips go toward test cables and hardware, and toward signing the app so Windows and macOS stop warning about the download (Apple's membership alone is 99 US dollars a year). It's never expected, and it means a lot when it happens. A tip doesn't buy support or features, Klemme15 isn't a charity so it isn't tax-deductible, and it doesn't change that Klemme15 comes with no warranty ([license](LICENSE)).

Thank you to everyone who has tested it on their car, sent a report, shared it with a friend or left a tip. You're the reason it keeps getting better.
