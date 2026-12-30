# Privacy policy

Klemme15 runs on your computer. It has no account, no server and no analytics, and it never sends anything about your car anywhere on its own.

## What stays on your computer

Everything Klemme15 reads from your car stays on your computer. Reports, live data recordings, traffic logs and snapshots are only written when you save them, to a place you choose. The exceptions are a safety copy of a live data recording, kept in Klemme15's own folder while you record so a crash can't lose it (deleted when you save or delete the recording), the same for a recording of your engine computer, session recordings, only if you tick **Record my sessions**, and a crash report if Klemme15 closes because of an error. All of them are listed below.

Klemme15 also keeps these files by itself, in a `Klemme15` folder in your user's application data (`%APPDATA%\Klemme15` on Windows, `~/.config/Klemme15` on macOS and Linux). None of them is ever uploaded, and you can delete any of them at any time.

| File or folder | What's in it | When |
|---|---|---|
| `settings.json` | Your last car and port, folder paths you chose, the experimental switch, the values you added to live data, your live data presets and formulas, your wideband's port and settings, which version of the "Before you start" notice you confirmed, whether you accepted the notice for the third-party fault database, your units (km and °C, or miles and °F), the language you picked (if you didn't follow the computer's), whether you hid the "Start here" steps, and your update-check choice (on or off, when it last checked, a version you skipped) | When you change a setting |
| `settings.json.bak`, `ghost-hunter-rules.json.bak` | The version of that file from the save before, used for your settings if the newest one is damaged | Each time the file is saved |
| `history/` | A small summary of each quick test of a real car: date, model, approximate mileage, battery voltage, engine speed, coolant temperature, fuel trims, fault codes, which modules' fault memories were read, dash message numbers, module part numbers, and your guided test results. **No VIN**: cars are told apart by a one-way hash of the VIN, or, for older cars that don't report it, of their engine module's and cluster's part numbers. **Forget** under *Your cars* removes a car | After each quick test and guided test |
| `coding-backups/` | A copy of a module's coding, taken before every coding change and restore. Some modules keep the VIN in their coding, so a backup can contain it | Before every write, in the app or on the command line |
| `captures/` | Ghost Hunter captures, saved as snapshots with the VIN removed | While the Ghost Hunter watches |
| `ghost-hunter-rules.json` | Rules you made on the Ghost Hunter page | When you save a rule |
| `baselines/` | Baselines you made or added: curves of values across engine speed, no VIN | When you make or add one |
| `recordings/` | A safety copy of the live data recording you are making (values only, no VIN). Deleted when you save or delete the recording; one left behind by a crash is offered back on the Live data page | While you record live data |
| `recordings/maps/` | A safety copy of the engine recording you are making with **Record for a new map**: the engine computer's answers, coolant and intake air temperature, engine speed, your car's model, and the engine computer's version and part number. No VIN: an answer that spells it out is left out. Deleted when you save the recording; one you never saved is offered back on the Readings page, where you can also delete it | While you record for a map |
| `recordings/sessions/` | Session recordings (`.k15log`): everything Klemme15 asked and the car answered. **They contain the VIN** and module serial numbers, because the car sends them. The newest 20 are kept. Never sent anywhere | Only while **Record my sessions** is ticked in the Garage (off by default) |
| `crash-*.txt` | Only when Klemme15 closes because of an error it couldn't catch: the error, where in Klemme15 it happened, the version and the operating system. No car data: a VIN or your user folder's name is taken out if the error mentions one. The next start tells you where it is, so you can attach it to a bug report; the newest five are kept. Never sent anywhere | Only after such an error |
| `running-job.json` | The job that's changing the car right now (job, module, model, time; no VIN), so Klemme15 can tell you what to do if it's cut off. Deleted when the job ends | While a job runs |
| `.klemme15-update/`, in the folder Klemme15 runs from, not in your user folder | The new version while it's being installed, and a copy of the files it replaces. Deleted after the update, or when you close Klemme15 without restarting into it. Nothing about you or your car | After you press **Update now** |
| `db/` | Community coding maps you downloaded | When you press **Get the latest community maps** |
| `bmw-unified-db/` | The optional BMW fault texts and engine readings you downloaded | When you download them |

Versions from before the project was renamed used an `OpenHood` folder; Klemme15 copies its files across once.

## When Klemme15 goes online

Only when you ask, and only to these:

| What you do | Where it goes | What it sends |
|---|---|---|
| Download BMW fault texts or engine readings | github.com (the [bmw-unified-db](https://github.com/gediz/bmw-unified-db) project's release, found through api.github.com) | Nothing about your car |
| **Get the latest community maps** (Coding page) | api.github.com and github.com (this project's releases) | Nothing about your car |
| **Translate** a BMW fault text | Google Translate, in your browser | That fault's German text |
| **Find this part** on a fault | DuckDuckGo, in your browser | The search words: your car's model and engine, and the part's name |
| Open a link (About, help, the video tutorials, privacy, the PayPal tip page) | That page, in your browser | Nothing about your car |
| Open a snapshot on the website (viewer.html) | Nowhere: the file is read in your browser, on your own device. The page itself loads from expos-ai.github.io and its fonts from Google Fonts, like the rest of the website | Nothing from the file |
| Look up a fault code on the website | Nowhere: the search runs in your browser. The page itself loads from expos-ai.github.io and its fonts from Google Fonts | Nothing: the code you type isn't sent |
| **Check for updates** (the arrow button), or start Klemme15 after you said yes to checking on start (at most once a day) | expos-ai.github.io (this project's website), for one small file, `latest.json` | Nothing: not your version, not anything about you or your car. Klemme15 compares the version itself and never downloads or installs an update on its own |
| **Update now** (Windows and Linux, when a newer version is offered) | github.com (this project's releases), for the new version and its list of checksums | Nothing about you or your car |
| Connect a Wi-Fi cable, or run `klemme15 serve` | Only the devices and the MQTT broker you set up, on your own network | Your car's live data, to them |

## Things you choose to share

- Snapshots (`.k15`) hold your car's modules, faults, dash messages, health trends, your note and, if you tick them, live data, test results, coding and the traffic log. The VIN is removed before the file is written; a VIN split across two messages in the traffic log can slip through, so skim it if that matters to you ([how snapshots work](docs/SNAPSHOTS.md)). Sharing the file is up to you.
- A traffic log saved with **Save log...** on the Log page, or with `klemme15 ... --log`, has the VIN removed the same way as in a snapshot, so the same advice applies: skim it before posting it in public.
- A forum post (**Copy for a forum post**) leaves the VIN out.
- A buyer's report (**Save buyer's report**) holds the pre-purchase check, including every mileage figure the modules remember and the odometer you typed. It leaves the VIN out. The mileage figures are only read when you press **Read the mileage from every module**, and aren't kept after you close Klemme15.
- A healthy baseline (**Share as a healthy baseline**) saves a `.csv` with only engine values (engine speed, load, coolant, air mass, fuel trims, intake air, throttle), the engine code, the model and the Klemme15 version, and opens a GitHub form. Nothing is uploaded unless you attach it there yourself; then it's public, with your GitHub username as the contributor.
- A service capture (**Save what it sent**, after a service function in EDIABAS mode) holds the function, the module and its version, the BMW jobs that ran, and the requests sent to that module with its answers, as hex. Anything shaped like a VIN is blanked before the file is written. It's saved where you choose and only shared if you attach it to a GitHub issue yourself; then it's public ([how](docs/CAPTURES.md)).
- A recording for a reading map (**Record for a new map** on the Readings page, or `klemme15 explore`) is a `.csv` on your computer with the replies of the module you recorded, the engine's coolant temperature, engine speed and intake air temperature over time, and one line with your car's model and the module's version and part number. An answer that spells out the VIN is left out. It goes nowhere unless you share it. **Save and share on GitHub** saves the file, then opens a form on github.com in your browser with that one line filled in; you attach the file and send the form yourself, and then it's public.
- A test report (**Tell us how it went**, after a quick test) opens a form on github.com in your browser with your model, the Klemme15 version, your operating system, which modules answered, how many entries each has stored, the engine computer's version and part number, and the results of guided tests filled in. No VIN, fault codes or mileage. Opening it passes that text to GitHub in the page's address; it's only published if you send the form.
- Coding maps (**Share this map**) hold a module's part number, coding index and option positions, no VIN. They're shared through a GitHub issue you submit.

## Your BMW files

If you point Klemme15 at your own ISTA, INPA, EDIABAS or NCS Expert folders, it reads them on your computer to run BMW's jobs and name faults and coding settings. Nothing from those folders is copied into Klemme15 or uploaded.

## The cable check

**Check cable** reads what your operating system knows about the cable (chip maker, serial number, latency setting) and tries opening the port. Nothing is sent anywhere.

## Contact

Questions about this policy: [open an issue](https://github.com/Expos-AI/Klemme15/issues/new/choose).

*Klemme15 is an independent, open-source project, not affiliated with or endorsed by BMW AG.*
