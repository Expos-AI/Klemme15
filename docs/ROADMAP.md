# Roadmap

What's done, what's next, and what Klemme15 will never do. The [release notes](https://github.com/Expos-AI/Klemme15/releases) list every change.

## Done

- Foundation: native DS2, KWP2000 on D-CAN and OBD-II stacks; optional EDIABAS mode with your own BMW files; desktop app for Windows, macOS and Linux; command line; demo cars.
- Diagnose: one-broadcast quick test of every module; faults sorted by priority; researched meanings with sources; BMW's own texts from your files or bmw-unified-db; Shadow / Info memory read and cleared; dash messages (Check Control) and their history; the car's story; readings for every module; live data (with any value the engine computer reports added by search, presets, formula values and a wideband on the same timeline), recording and analysis (values over time with zoom, two runs compared).
- Validated on an E90 325i: module identification, faults, clearing, dash messages, live data, fuel trim test, battery registration.
- Over time: health history with drift trends, Your cars, test results as trends.
- Test and fix: guided tests with live graphs (fuel trims, VANOS, roughness, rough idle and air conditioning, no-start, cooling bleed, water pump) that refuse readings that can't be real and say where they've been confirmed, multimeter checks, troubleshooting and how-to guides, 78 service functions (experimental).
- Coding: backup, compare, restore; quick codes verified against NCS Expert, learned from another tool, or from shared coding maps; FRM3 protection.
- Share: reports, forum posts without the VIN, snapshots (.k15) others open read-only, headless mode with a phone dashboard and MQTT, network cables.
- Reasoning: community diagnostic chains (vacuum leaks, misfires, low boost on the N54 and N55, the catalytic converter, the crankcase vent valve, charging, warm-up), retrofit checker, pre-purchase check.
- Proof: a page of the cars owners have confirmed ([docs/confirmed](confirmed/cars.json)), and a test report the app fills in after a quick test.
- Trust: CodeQL on every change, Dependabot, release checksums and signed build provenance, a protected main branch.
- Safety, legal and transparency: the whole page in the app and in docs/LEGAL.md, and a short "Before you start" notice confirmed once.
- Polish for testers: a real Mac app with its icon, first-launch steps for Windows and Mac, the fault database offered on the Faults page when codes only have a general meaning.
- Ready for testers: cable check before connecting (FTDI or clone, latency, port in use), recovery when a job is cut off (a note on disk, the water pump test's pump switched off on reconnect, the computer kept awake), and the community baseline pipeline (share from the app, checked and built on GitHub).
- Battery: the battery drain finder (the car's own clues, days until it won't start, the fuse-pull hunt).
- EDIABAS mode on a real car: named group files, a broadcast before the quick test, service items read and reset in the module that keeps them; validated on a 2006 E90 325i for the quick test and three cluster resets.
- One timeline, and fingerprints: faults placed on the car's story by the mileage stored with them (EDIABAS mode); a short fingerprint on every snapshot to show the file wasn't changed.
- Video tutorials: 101 short videos, one per task, recorded from the real app on its demo cars, on the website and linked from the app.
- Compare two snapshots: faults gone, new, changed and unchanged, modules lost or replaced, coding differences; in the Garage and as `klemme15 diff`.
- Checkable promises: tests for the privacy policy's host list, no analytics, no BMW files in the repository; an SBOM with every release; a guard against mislabelled releases.
- Garage mode: a high-contrast theme for daylight, next to dark and light.
- Plain answers when a module says no: refused service functions explained with the module's stored faults; EDIABAS mode says when a BMW file is missing or only part of the car answered; a crash report if the app ever closes on an error.
- Reading maps in the app: the ones that come with Klemme15 show their values on the Readings page when the car has that engine computer, and **Record for a new map** records an engine computer during a cold start so the next one can be made. Pending field validation.
- Session recordings, reading maps, drift: record a whole session and play it back without the car (`.k15log`); community reading maps that decode a module's replies, read requests only; sustained drift from a baseline on the Analyse page. Recordings and maps are pending field validation.
- Speed and recordings: pooled buffers and incremental parsing in the cable code, no fixed pause in live data, and recordings kept on disk while they run.
- Hardening: a dead-battery floor and plausibility check for every write, a voltage re-check before coding writes, one clean teardown when the cable is pulled, and randomized tests against damaged answers.
- Service due and a browser viewer: the cluster's service list read on the Service page (EDIABAS mode, pending field validation); snapshots open in a browser on the website.
- Symptom-first help: 15 symptoms, each with what the car already reports and what to do in order; a warm-up (thermostat) chain.
- Reasoning across modules: faults that share one cause are grouped (a voltage event, one module the others lost, the same mileage); faults gone since the last test; a web search for the part a fault points at.
- Meanings on more cars: researched fault meanings shared with other families wherever the module version is the same.
- Easier to start: find your car by model and year, three start-here steps, and a checklist when the car doesn't answer.
- Easier to read: miles and °F, a plain-word description of every module, and module names that no longer overlap on large cars.
- Updates: a check-for-updates button and an optional check on start, from the website's version file; one click installs the new version on Windows and Linux, or opens the right download in the browser.
- Mileage check: the engine computer's and cluster's own counts, every module's mileage at programming, and every record, compared with each other and the odometer; typed-in jobs that could change mileage, flash or touch the immobiliser are refused.
- More cars: M cars and the missing diesel and later models as their own models; the X1 E84, Z4 E85/E86 and (beta) X3 E83; tests and meanings limited to the engines they fit.
- Support: optional tips (PayPal or GitHub Sponsors) in the app, the website and the README, and a Supporters list with names only by permission; Klemme15 stays free with nothing locked.
- E36 beta (1996-1999): in the Garage with five models, the engine over OBD-II, and a [tester guide](E36-BETA.md) to map its other modules.
- Catch and compare: the Ghost Hunter (trigger-based captures with a minute before and after), known good baselines on the Analyse page, live values on the car drawing.
- E46-era engine computers' own faults over DS2, and the MS42's live values, which behave as they should in a log from a running engine (still to be compared with the gauges); a reminder to switch the engine off before clearing its faults; baselines from your own DS2 logs (ignition timing and voltage).
- K-line modules' faults without BMW files: every E46-era module's fault memory read page by page, the airbag included; layouts checked on six modules, the rest marked unconfirmed (pending confirmation on a car); the airbag module's two versions (MRS3 and MRS4) told apart by part number, with the MRS3's codes checked against a shop report, and whether its circuit faults are active now (unconfirmed).
- Fewer dead ends: on K-line cars the quick test says when only the engine and gearbox answered (the cable's pins 7 and 8); Check cable says when it ran; troubleshooting guides open the service function they mention; every build opens the app on Linux, Windows and macOS to catch a crash at startup.
- The website in Bulgarian and Russian, next to English and German: the main page, the fault code lookup and the page about reading an E46 on a Mac.
- The app in German: every page, button and message, following the computer's language with a switch in the Garage that works without a restart, and every text kept in string tables ([how](TRANSLATING.md)). Asked for in #40.
- The module database in German: every fault meaning and tip, module name, Check Control message, guide, check, symptom, guided test text and service description, kept next to the sourced English, with BMW's own German wording first where your files have it.
- The guided tests, their results, the quick test's explanations, the health history, the safety notice, the buying check, the battery drain finder and the reports in German.
- All of that in Bulgarian and Russian too, as a beta.

## Next

- Code-signed downloads: Windows builds signed (free for open source via SignPath Foundation) and a notarised Mac app (needs a paid Apple developer account; the release workflow already signs and notarises as soon as its details are added), so neither system warns before the first launch.
- E60 family cars built before March 2007: the quick test, live data and the fuel trim test have worked on a 2004 520i ([#53](https://github.com/Expos-AI/Klemme15/issues/53)). Next is clearing faults on one, then the 1 Series of the same years.
- The beta: testers with E46, E60 and E90-family cars and different cables, running the [tester guide](BETA.md), before 1.0.
- Next cars: the 7 Series E65/E66, X3s from late 2006 on (D-CAN), and the Mini R5x, once their module addresses can be validated on vehicles.
- E36, round two: add each module an E36 tester's car answers at its real address, then confirm them on a second test. Pre-1996 E36s (older protocols, the round 20-pin plug) after that.
- More service functions without BMW files, from owners' service captures: one successful capture per module version, confirmed by a second car ([how](CAPTURES.md)). The xDrive transfer case relearn is the first one wanted.
- Confirm ELM327 adapters on a car (D-CAN), with and without BMW files.
- Validate the VANOS, roughness, idle and water pump tests on each engine computer, and more service functions, from field reports. Each test shows where it stands, and a recording an owner agrees to share becomes a permanent check.
- Deeper E46, E39 and E53 support without BMW files: each module's confirmed fault layout and meanings, module readings, and BMW's own engine values (VANOS, cylinder roughness), once they can be validated on vehicles. Health history, the OBD-based tests, meanings for the E46 body module, the MS42 and MS43 engine computers, the M3, the MRS3 airbag module and one gearbox, and 14 E46 fix guides already work, and the MS45 engine computer and MK60 brake computer give their fault codes. Next: owners confirming those on their cars, then meanings for the MS45 and the four-cylinder engine computers.
- The first community coding maps, checks and chains in the library, and the first real baselines (three or more healthy cars per engine, starting with the N52).
- More reading maps, from engine recordings owners share. The first one gives the MEV9N46L's coolant temperature and engine speed (#41); its oil temperature and oil level haven't been found yet.
- Drift on live data while you drive, and the electric water pump's requested and actual speed against your own car's baseline, once the value names are validated on vehicles. A failure forecast needs logs from parts that later failed; until those exist Klemme15 reports drift, not a prediction.
- Wheel speeds on the car drawing, from the stability control module, once the value names are validated on vehicles.
- The new checks (misfires, low boost, catalytic converter, crankcase vent valve) confirmed on real cars.
- More normal values next to live data, each from a published source: idle speed, ignition timing and oil temperature where BMW gives them, and other engines.
- Mechanics who speak German, Bulgarian and Russian reading through the texts.
- Bulgarian and Russian out of beta, once someone who speaks them and knows cars has read them through.

## Later

- F- and G-series over Ethernet (ENET), once someone can test on a car.
- BLE adapters; an Android build.
- Avalonia 12 (the UI framework's next major version), as a planned upgrade.

## Not planned, on purpose

- AI assistants built into Klemme15 or connected to the car. It has to work anywhere, without internet or an account, and what it reads (your VIN included) stays on your computer. Clearing a fault or running a job is always a person's decision.
- Immobiliser work of any kind (DME/CAS alignment, key programming, ISN): it is what makes a stolen car start.
- Flashing module software, and coding the vehicle order or VIN (for example a battery type change): the riskiest writes there are. Comfort coding stays limited to comfort modules, with an automatic backup, a map known for the exact module and read-back.
- Coding the key module (CAS): comfort closing with the remote, auto-lock and key settings live there, next to the immobiliser data. Its only service job in Klemme15 is the steering lock counter reset, which clears event counters and never touches keys or immobiliser data.
- Bundling BMW's wiring diagrams (WDS): they are BMW's documents. Guides can name connectors and pins in our own words.
- Closed wireless adapters (MHD, Thor): their protocols aren't public. Open bridges (RFC 2217/TCP) work today; BLE adapters are planned.
