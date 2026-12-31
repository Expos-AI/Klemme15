# Changelog

Every Klemme15 release, newest first. The downloads are on the [Releases page](https://github.com/Expos-AI/Klemme15/releases).

## 0.99.97

- Engine live data and the fuel trim test now work on a real early E60, a 2004 520i with the MS45 engine computer, without BMW files. The engine speed and coolant temperature behaved as they should, and the test read both banks through to a result. Clearing faults on these cars is still to be tried.
- A live value your engine computer doesn't have now leaves the list once the car has said so. Before, one such as "Control module voltage" stayed there empty.
- More of BMW's German fault texts show in English, such as the battery sensor, side lights, extra turn signals and window faults on an early E60.
- Thanks to Denver ([daodevinc](https://github.com/daodevinc)) for the recordings and screenshots ([#53](https://github.com/Expos-AI/Klemme15/issues/53)).

## 0.99.96

- [Confirmed on real cars](https://expos-ai.github.io/Klemme15/confirmed/) is a new page that lists the BMWs owners have tested Klemme15 on, what works on each, what's still to be tried, and the report behind it. Seven cars so far. It also lists the families nobody has reported on yet.
- **Tell us how it went**, under the result of a quick test, opens a test report on GitHub with your model, version and which modules answered already filled in. The form is shorter too. You see everything before you send it, and it never includes your VIN, fault codes or mileage.
- Klemme15's name and logo now have [their own page](https://github.com/Expos-AI/Klemme15/blob/main/docs/NAME-AND-LOGO.md). You can still use, change and share the code under the GPL, but a changed version needs its own name and logo, so owners always know which download is the real one.

## 0.99.95

- Video tutorials for nearly everything: 34 new ones make 101. Every guided test now has its own video, and so do the service functions people need most, such as the flat tyre monitor, the steering angle sensor, one-touch windows, the sunroof, bleeding the ABS unit and relearning the transfer case. There are also videos for a Bluetooth adapter, a cable over Wi-Fi, the E46, E39 and X5 E53, and the E36 beta. They're on the [tutorials page](https://expos-ai.github.io/Klemme15/learn/).
- The demo car now does what a guided check asks, so you can try every one of them without a car. Before, the charging, warm-up, low boost and catalytic converter checks and the cooling bleed ended without a result there. Real cars were never affected.

## 0.99.94

- Fault texts for the right module version: Klemme15 now reads the whole version number a module sends, not half of it, and matches it to the downloaded BMW fault texts. A head unit (CCC) could get the text of a plain radio, which uses the same address and numbers its faults differently. On the 2004 E60 520i's logs the number matched the version BMW's own files named for all 14 modules.
- EDIABAS mode no longer skips modules that are fitted. It only asked the modules that answered one call to the whole car, and on a 2006 E90 the head unit, junction box and driver's seat module don't answer that call. Now each silent module is also asked by itself. Connecting takes up to about ten seconds longer. This still needs confirming on a car.
- Thanks to [jcallinan](https://github.com/jcallinan), who wrote down both problems in a [public E90 repair project](https://github.com/jcallinan/bmw-e90-ccc-research).

## 0.99.93

- 5 and 6 Series cars built before March 2007 (E60, E61, E63, E64): the quick test without BMW files is now confirmed on a real car, a 2004 E60 520i. It found the same 14 modules and the same faults as BMW's own files did in EDIABAS mode, and took 15 seconds instead of two and a half minutes. It also read the dash messages, which EDIABAS mode couldn't on that car. One background entry from the steering column module only shows in EDIABAS mode.
- Privacy fix: the traffic log in a snapshot, or saved on the Log page, could still hold the last seven characters of the VIN when they are one letter and six digits. They are now removed, in reports and forum posts too. If you shared a traffic log before, check it and take it down if you mind.
- Thanks to Denver ([daodevinc](https://github.com/daodevinc)) for running both tests ([#53](https://github.com/Expos-AI/Klemme15/issues/53)).

## 0.99.92

- Privacy fix: the traffic log in a snapshot, or saved on the Log page, could still hold the VIN on E46-era cars, because the engine computer sends it in several short messages. All of it is now removed. If you shared a traffic log from one of these cars before, check it and take it down if you mind.
- E46 and other K-line cars: live data no longer warns that the car isn't answering while the engine computer is still waking up, which takes about six seconds. An engine computer that misses one wake-up is tried again.
- On the same cars the quick test starts about five seconds sooner. The battery is now read at the end, when the engine computer is already awake; before, that check was cut off halfway.
- Your own BMW files: you can choose the main ISTA, INPA or EDIABAS folder, and Klemme15 finds the Ecu folder inside it. Before, it said nothing and used none of the files.
- The traffic log now shows when the slow wake-up was sent and whether the engine answered.
- Thanks to [Tommyf](https://github.com/Tommyf), whose 2005 330i is the first car to confirm that the MS45 engine computer is found ([#52](https://github.com/Expos-AI/Klemme15/issues/52)), and to Denver ([daodevinc](https://github.com/daodevinc)), whose 2004 520i was read in EDIABAS mode and who found the folder problem ([#53](https://github.com/Expos-AI/Klemme15/issues/53)).

## 0.99.91

- 5 and 6 Series cars built before March 2007 (E60, E61, E63, E64) can be read without BMW files. Choose "E60 (2003–2/2007)" in the Garage, with the cable's switch on K-line. Klemme15 only reads these cars for now: no coding or service functions. It hasn't been tried on one with Klemme15 yet; the connection follows what other open-source projects recorded on a 2005 and a 2007 E61. Thanks to Denver ([daodevinc](https://github.com/daodevinc)) for asking and offering to test ([#53](https://github.com/Expos-AI/Klemme15/issues/53)).
- E46 and other K-line cars: when everything but the engine answers, the quick test now says why that can be. The engine uses pin 7 of the plug and most other modules pin 8, so the cable's other switch position may reach it.
- On the same cars the quick test asks the engine before the slow OBD-II wake-up instead of right after it, and asks again at the end if it stayed silent. An engine computer that only answers OBD-II is now listed too.
- Thanks to [Tommyf](https://github.com/Tommyf), whose 2005 330i was the first car to confirm that the MK60 brake computer is read ([#52](https://github.com/Expos-AI/Klemme15/issues/52)).

## 0.99.90

- E46s with the later engine computer (MS45, for example in a 2005 330i) or the later brake computer (Teves MK60, from about 9/2000): the quick test now asks them in the format they understand and lists their own fault codes. Before, both stayed silent and looked as if they weren't there.
- The same second try is made for the engine computer on the E39, E53, E83 and E85/E86, and for the brake computer on the E85/E86.
- This was checked against answers recorded from a real E46 with both modules, but nobody has run this version on a car yet. BMW's text for these codes comes from the fault database you can download on the Garage page. If you have one of these cars, [tell us how it went](https://github.com/Expos-AI/Klemme15/issues).
- Thanks to [Tommyf](https://github.com/Tommyf), whose report and snapshot showed which modules were missing ([#52](https://github.com/Expos-AI/Klemme15/issues/52)).

## 0.99.89

- Video tutorials: 67 short videos, one per task, from installing Klemme15 to reading faults, testing parts, service functions and coding. They show the real app on its demo cars, in English, with each step written next to the picture ([watch them](https://expos-ai.github.io/Klemme15/learn/), or see [the list](https://github.com/Expos-AI/Klemme15/blob/main/docs/TUTORIALS.md)).
- **Watch the video tutorials** on the Garage's Start here card and **Video tutorials** in the About window open them in your browser.

## 0.99.88

- Fixed: teaching Klemme15 a coding option from another tool didn't work in the app. The first reading was thrown away as soon as it finished, so **Read after** never became available. The first reading is now also kept while you disconnect, change the option with the other tool and connect again.
- Fixed: **Find other modules** stayed on "Asking other addresses: 194 of 194" and never showed what it found. The same fix covers other pages where the last progress message could replace a result.
- After you save a live data recording, **Analyse** still opens it. Before, you had to find the file again.
- The first two bugs turned up while recording video tutorials with the demo cars, where every button is really pressed. Teaching an option hasn't been tried on a real car with this fix yet. If you do, [tell us how it went](https://github.com/Expos-AI/Klemme15/issues).

## 0.99.87

- Values from reading maps show up on the Readings page by themselves. If your engine computer is one that has a map, connect and open Readings: no BMW files and no command line. The first one is the MEV9N46L (coolant temperature and engine speed). Klemme15 has to be sure which engine computer you have, so download the free fault database in the Garage first. Each value says which car it was worked out on and stays experimental until a second owner confirms it, and you can add it to Live data.
- **Record for a new map**, on the Readings page of D-CAN cars: Klemme15 records what your engine computer answers while a cold engine warms up for 15 minutes, so its values can be found and mapped for everyone who has the same one. It only sends read requests, keeps recording when you open another page, and writes a safety copy every minute. You save the file, or share it on GitHub yourself. An answer that spells out the VIN is left out.
- `klemme15 mapped` uses the maps that come with Klemme15 when you don't give it a file, and `klemme15 readings` lists their values too.
- `klemme15 explore` keeps what it recorded when the cable comes off, and the first line of its file now says which engine computer it's from.
- Nobody has tried the new page on a real car yet. If you do, [tell us how it went](https://github.com/Expos-AI/Klemme15/issues). Thanks to [idearis](https://github.com/idearis), whose recordings showed that this works ([#41](https://github.com/Expos-AI/Klemme15/issues/41)).

## 0.99.86

- The first reading map from a real car: coolant temperature and engine speed from the engine computer of an E91 318i (MEV9N46L), without BMW files. Thanks to [idearis](https://github.com/idearis), who recorded two cold starts and worked out the values ([#41](https://github.com/Expos-AI/Klemme15/issues/41), [what they found](https://github.com/Expos-AI/Klemme15/blob/main/docs/READING-MAPS.md#found-so-far)). Oil temperature and oil level haven't been found yet.
- Fixed: `klemme15 mapped` never used a map written for one version of a module. It does now when the module itself settles which version it is; otherwise it refuses the map rather than show wrong values.
- Confirmed on that car: `klemme15 explore` now gets every answer. Before 0.99.75 about a quarter went missing.

## 0.99.85

- The phone dashboard (`klemme15 serve`) speaks German, Bulgarian and Russian: its pages, warnings, value names and fault descriptions. It uses the language `serve` runs in, so on a Raspberry Pi add `--language de` (or `bg`, `ru`). Bulgarian and Russian are in beta, as in the app.
- The dashboard's coolant warning uses °F if you chose that.
- The names in its JSON are unchanged, so Grafana and Home Assistant setups keep working. Translated labels are extra fields.

## 0.99.84

- New download for the Raspberry Pi and other 64-bit ARM Linux computers (`linux-arm64`), so a Pi left in the car can show live data on your phone without building Klemme15 yourself. It needs a Pi 3, 4, 5 or Zero 2 W with the 64-bit system; the original Pi Zero is too old. Nobody has tried it on a Pi with a car yet, so a report helps ([how to set it up](https://github.com/Expos-AI/Klemme15/blob/main/docs/HEADLESS.md)). Thanks to [gitickle](https://github.com/gitickle) for the idea.
- **Update now** picks the right version on ARM Linux computers.

## 0.99.83

- The command-line tool speaks German, Bulgarian and Russian too: its help, messages, questions and results. It follows your computer's language. `--language en` (or `de`, `bg`, `ru`) chooses another one, and so does the `KLEMME15_LANGUAGE` environment variable. Bulgarian and Russian are in beta, as in the app.
- Commands, options, exit codes and the names inside CSV and JSON files are the same in every language, so scripts keep working. A script that reads the tool's messages should pass `--language en`.
- You can answer questions with j, ja, д or да as well as y or yes. Clearing faults still asks you to type YES in every language.
- Fixed: on the Service page, a passed "Ignition on" or "Engine off" check was in English whatever language you use.

## 0.99.82

- Fixed: small fuel trims could be read far too big. On MSV70, MSV80, MSD80, MSD85, MEV17 and ME17 engine computers, a harmless +1.2 % could show as +20 %, but only when the car didn't answer with the standard OBD-II fuel trims. If a test or your health history showed an odd fuel trim, run it again before you act on it.
- Every guided test now checks whether its readings can be real. If they can't, it says so, asks you to report it, and doesn't name a part.
- Every guided test says whether it has been confirmed on a real car with your engine computer. So far that's the fuel trim test on a 2006 325i. For the others, check another way before you buy a part.
- On the MSD85 engine computer, BMW's own table contradicts itself about which cylinder is 4 and which is 7. The roughness and idle tests now name both and tell you to check both, instead of picking one.
- The roughness test ignores cylinders your engine doesn't have, and covers all ten on a V10.
- On MEVD17 engine computers, the VANOS test compares the actual camshaft angles with the matching targets. Nobody has confirmed it on a car yet, so a report helps.

## 0.99.81

- Fixed: on an N54 or N43 with the MSD80 engine computer, and on an N45, the VANOS test compared the exhaust camshaft with the intake camshaft's target. It could say the exhaust VANOS was far off when it wasn't, so if you got that result, run the test again before you buy parts. Engine readings you've already downloaded are corrected too, with nothing to download again. Thanks to [gitickle](https://github.com/gitickle) for tracking it down on a 135i ([#50](https://github.com/Expos-AI/Klemme15/issues/50)).
- If target and actual are further apart than any VANOS can move, the test now says the readings don't fit together instead of naming a part.
- Under readings and live data, the exhaust camshaft's target now shows the right value on those engine computers. The intake one is listed separately, as STAT_0x581B_WERT.

## 0.99.80

- Update Klemme15 with one click on Windows and Linux. When a newer version is out, press **Update now**: Klemme15 downloads it from GitHub, checks it against the checksum published with the release, and asks you to restart. The new version then takes the old one's place in the same folder. Your settings, cars and history are kept, and so is anything else you put in that folder.
- Nothing is downloaded until you press it. If a car is connected, Klemme15 asks before it restarts, and it won't restart while a job is running. If a file can't be replaced, you keep the version you had.
- Download still opens your browser, for those who like to check and unzip it themselves. That's also how updates work for now on a Mac and in a folder Klemme15 can't write to. With Scoop, run `scoop update klemme15`.
- This version still has to be downloaded the old way. The button works from the next one on. Thanks to [danihristov06](https://github.com/danihristov06) for the idea ([#49](https://github.com/Expos-AI/Klemme15/issues/49)).

## 0.99.79

- Klemme15 speaks Russian: every page, fault meaning, guide, guided test, dash message, service description and safety warning. On a computer set to Russian it starts in Russian; otherwise pick it in the Garage. It's marked as a beta because no Russian-speaking mechanic has read it yet. If a wording sounds wrong, please [open an issue](https://github.com/Expos-AI/Klemme15/issues/new/choose) with the text and a better one.
- Russian and Bulgarian each get their own letter shapes, whatever language the computer is in. Numbers, dates and km or miles still follow your computer's settings.
- On the Vehicle page, a long module name in the fault list no longer runs into the label next to it.
- Comparing two snapshots: the number of faults was still in English in the other languages.

## 0.99.78

- Klemme15 speaks Bulgarian: every page, fault meaning, guide, guided test, dash message, service description and safety warning. On a computer set to Bulgarian it starts in Bulgarian; otherwise pick it in the Garage. It's marked as a beta because no Bulgarian-speaking mechanic has read it yet. If a wording sounds wrong, please [open an issue](https://github.com/Expos-AI/Klemme15/issues/new/choose) with the text and a better one.
- Bulgarian letters have their own typeface, Sofia Sans, chosen to sit well next to the rest of the app. The download is about 1.4 MB bigger for it.
- After saving a coding export, the app now asks you to attach it to an issue on GitHub. It used to ask for a pull request, which the project doesn't take at the moment.
- Russian is next.

## 0.99.77

- Change the language without restarting. Pick English or Deutsch in the Garage and Klemme15 switches straight away, with the window where it was. If a car is connected or you have an unsaved recording or an open log, it asks first. While a test or another job is using the cable, it waits until the next start instead. Thanks to danihristov06 for the idea ([#47](https://github.com/Expos-AI/Klemme15/pull/47)).
- More languages are planned, Bulgarian and Russian first. A text that isn't translated yet will show in English.

## 0.99.76

- E46-era cars on a Mac or Linux computer: the pulse that wakes the engine computer for standard OBD-II was sent wrong there, so engine codes and live data probably never worked over it. It's now sent the way it is on Windows. If your older car gave no engine data on a Mac or Linux, please try again and tell us ([#40](https://github.com/Expos-AI/Klemme15/issues/40)).
- 1,010 BMW fault codes are now explained without any download, up from 418. New are the M54's MS43 engine computer, the E46 M3, diesels, the N43 and N46 four-cylinders, the N62 V8, automatic gearboxes, the transfer case, tyre pressure, airbags and more. Where the same number means different things, the meaning only shows, or carries a warning, according to your module's version or engine.
- Older engine computers whose part number Klemme15 knows, such as the MS43, now give BMW's own fault codes next to the standard ones.
- With several faults stored in an older module, some codes could be read from the wrong place. That's fixed.
- Four new guided checks: misfires, low boost on the N54 and N55, what to rule out before buying a catalytic converter, and the crankcase vent valve. Checks are only offered for engines they fit.
- Coding is refused while the engine runs or the car moves, and Klemme15 checks right before writing that it's still talking to the same module. A part it switched on is only called off once the car confirms it.
- More ways to type a forbidden job (flashing, keys, immobiliser, mileage) are refused, and the command-line tool now asks for the same confirmation and battery check as the app before a job that writes or drives a part.
- A log saved with **Save log...** no longer contains the VIN. Older saved logs can, so check them before posting.
- The Mac app's signature no longer breaks when the download is zipped. Every download is now unpacked and checked before it's published.
- Fewer modules shown as not fitted because one answer got lost, and Wi-Fi cables use the right setting for E46-era modules.
- Steadier app: a damaged settings file no longer resets everything, switching units converts what's on screen, recordings carry on after a reconnect, and screen readers read out every page's buttons and fields.
- In German, the rest of the app is German too: the buying check, the battery drain finder, reports, the snapshot comparison, the cable check, coding results and error messages. Only the command-line tool is still English.
- The new connection fixes, fault meanings and checks were tested on simulated cars and against published sources, not yet on real cars.

## 0.99.75

- Fewer lost answers on D-CAN cars. On an E91 318i about a quarter of the answers went missing, because a request sent right after an answer was lost. Klemme15 now notices this and leaves a short pause on cars that need it; other cars stay as fast as before. Tested on the simulated car so far, so it still needs confirming on a real one ([#41](https://github.com/Expos-AI/Klemme15/issues/41)).
- `klemme15 explore` asks a second time when an answer is missing, so it no longer skips data blocks the module does have, and tells you if many answers are still missing.
- The command-line tool no longer takes every E9x for a 325i. Without `--model` it names just the car family and doesn't assume an engine, so a fault on another engine isn't explained with the 325i's meaning. `--model 318i` now finds the entry that covers the 316i, 318i and 320i.

## 0.99.74

- More E46 faults explained without any download: 212 fault meanings for the body module (windows, locks, wipers, lights, mirrors, alarm) and for the MS42 engine computer of the early M52TU cars, in English and German, each with its sources. The two public lists they come from agree on every shared code, but may have the same origin, and no car has confirmed them yet, so tell us if one doesn't fit.
- Ten new E46 fix guides: windows that don't move, one-touch closing that stopped working, central locking, wipers and washer, and for the MS42 the electric throttle and limp mode, idle control and vacuum leaks, the air mass meter, the coolant sensor, the heated thermostat, and the crankshaft and camshaft sensors. Where a published figure exists, they give it to measure against.
- The MS42's meanings and guides only appear when the engine computer's part number shows it is one, because the later MS43 uses the same numbers for other faults.
- In German, the E46 airbag module's fault meanings are German too, and the fault state next to the car drawing no longer runs over the module's name.

## 0.99.73

- The guided tests are in German: their names, what to do at each step, and the results. That covers fuel trims, VANOS, cylinder roughness, rough idle and air conditioning, no-start, the water pump and the cooling system bleed.
- The quick test's explanations are in German too: which faults belong together and why, the car's story, the health history, and why a module refused a request.
- The safety and legal notice has a German translation, in the app and [on GitHub](https://github.com/Expos-AI/Klemme15/blob/main/docs/de/LEGAL.md). It says at the top that the English original is the version that counts.
- Still in English: the buying check, the battery drain finder, report headings and the command-line tool. If you speak German and something reads oddly, please open an issue.

## 0.99.72

- Klemme15 can now help find where a D-CAN module keeps a value, without anyone's BMW files. `klemme15 explore --module DME --port COM3` reads every local identifier the module answers while you let the engine warm up, then lists the bytes that rose with the coolant temperature or followed the engine speed, with a likely scale for each. It only sends read requests. What it finds are candidates to confirm on the car and then share as a community reading map; it's how the oil temperature and oil level on the MEV9.2 in #41 can be found. Pending field validation: it hasn't been run on a real car yet, and some engine computers may not answer this kind of read at all, which it tells you.

## 0.99.71

- Klemme15 now uses the variant index a module gives when it identifies itself, the number BMW's own tools use to pick which version of a module they're talking to. With the optional fault database, that settles the exact version where the part number alone can't: the E91 318i in #41 is now recognised as an MEV9N46L for certain, not just as "an MEV9". It also makes fault texts and readings more exact on other modules. Use Update fault database in the Garage once to pick up the change.
- Updates to the app's UI library (Avalonia 11.3.24) and the phone dashboard's build tools.

## 0.99.70

- An N46 engine (318i, 118i, 120i) with Bosch's earlier MEV9.2 engine computer no longer has its values read with the later MEV17's measurement table, which gave "No reply from the module" on most values (#41). The engine computer's part number is now checked against BMW's flash records in the optional fault database, which list every MEV9 and MEV17 by part number, so Klemme15 knows which one your car has. The fault database has no measurement table for the MEV9, so its own values need EDIABAS mode with your BMW files for now; the standard OBD-II values (engine speed, temperatures, fuel trims) work as before. Use Update fault database in the Garage once to pick up the change.
- The MEV9's fault texts now come from its own dictionary on E90-family, E8x and X1 cars.

## 0.99.69

- The module database is in German. With the app in German, fault meanings and tips, module names, Check Control messages, troubleshooting guides and hands-on checks, symptoms, guided test texts, service-function descriptions and confirmations, and retrofit notes are all German now, about 4,000 texts.
- In German, a fault's meaning comes from BMW's own German wording when your BMW files or the optional fault database have it, then from Klemme15's researched meaning in German. Guides and triage still find the right advice, because the English meaning is kept alongside.
- The advice under each fault (what to do first, whether it can wait) and the Service page's checks and messages are in German too.
- In German, readings from the car show BMW's German names instead of the English glossary version.
- The English is unchanged and stays the source. A text whose English changes shows in English until its German is updated. Still English: the guided tests' names and results, the quick test's summaries and report headings.

## 0.99.68

- The Analyse page now shows the name of the file you opened, instead of always "datalog.csv".
- In German, the warning on the Live data page when the car stops answering is now in German too.

## 0.99.67

- Fix guides for four common E46 faults, shown under the fault on the Faults page: the passenger seat occupancy mat (airbag module MRS3, fault 1A), the airbag module's supply voltage (MRS3, 11), the side airbag circuit in a front door (05 and 06), and the trunk release (body module GM5, 3D). Each says what usually causes the fault, what to check first and in what order, and how to stay safe around airbags, from BMW's own E46 training material and an E46 wiring reference, with the sources linked. They never ask you to measure an airbag circuit. Written for the car in #40.
- A guide can now be tied to one exact fault on one module, so these don't get pushed aside by the general airbag guide.

## 0.99.66

- Safer writes. On the Expert page, a job that does more than read now needs experimental functions switched on, asks you to confirm it, runs the same battery check as the service functions and is journaled like them; plain reading jobs still run on one click. Restoring a coding backup asks first, naming the module and the backup's date. The water pump test asks first too, on a real car, with the test's own conditions, and checks the battery before the pump runs.
- Closing the window while a service function, coding write or pump test is running now asks first, instead of cutting the job off.
- Only one thing uses the cable at a time. Re-reading or clearing one module, looking for extra modules, the Service page's check, the Readings page and the Ghost Hunter's first check now wait until nothing else is talking to the car, and the Garage greys out switching cars while a job runs. The "cable in use" note now points to the right page.
- Clear all no longer reports faults as "came straight back" on a module it left alone or couldn't clear, and stopping the check that follows no longer says nothing came back. A scan cut off by a pulled cable or a car switch is no longer saved to the car's history. A module with only info entries counts as OK, as it does in the quick test.
- Live data: two ticked values with the same name no longer stop live data after one frame. A recording keeps one set of columns when you stop and start again, and counts seconds from the start, so a drive past midnight analyses correctly. Formulas that use the wideband or another formula now get their values even when those aren't ticked. Pulling the cable no longer leaves a false "car hasn't answered" warning behind.
- The Garage now says why a connection ended (cable lost, ignition reminder), shows an open snapshot as a snapshot with "Close snapshot", and refreshes Your cars when you switch between km and miles. A settings file with an empty list no longer stops connecting.
- More of the German interface is translated: the busy notes name the job in German, scan progress, the engine-off advice when clearing, the snapshot and recording titles on the Analyse page, and numbers on the Analyse page use a decimal comma.

## 0.99.65

- In German, the splash screen now says "Bereit" when it has finished loading, instead of "Ready".

## 0.99.64

- Active or stored on every module: after you clear faults, Klemme15 reads the fault memory again straight away, and each fault that comes right back is marked "Active now: it came straight back after clearing". Its cause is still there. A fault that doesn't come back may still return while driving, because some are only checked with the engine running or the car moving. This works on any car, including E46-era modules whose fault memory doesn't say on its own whether a fault is active. Asked for in #40.
- Normal values next to live data, where a published source gives one. Coolant temperature on the M52TU (E46 and E39 six-cylinders from 1998 to 2000) shows the 103 to 113 °C a warm engine holds, from BMW's MS42 training document, and battery voltage on every car shows what a rested, charged battery reads, from BMW's battery training document. Hover the line for the source. Idle speed, ignition timing and oil temperature get no range, because BMW hasn't published one for that engine and Klemme15 doesn't guess. Asked for in #40.

## 0.99.63

- Klemme15 now speaks German. On a computer set to German it starts in German; anywhere else it starts in English. "Language" in the Garage, next to Units, switches between English and Deutsch from the next start. Every page, button and tip is translated, and the messages Klemme15 writes itself, with the words German owners use: Fehlerspeicher, Steuergerät, Kurztest, Zündung an. Asked for in #40.
- Fault meanings, module notes, troubleshooting guides, service-function and test descriptions and other text from the module database are still in English, as are the safety notice, saved reports and the command-line tool. In German some lines mix the two, for example a German sentence around an English fault meaning. They're next on the roadmap.
- Anyone can correct a German wording or add a language. The app's own texts are in a small file per page, and docs/TRANSLATING.md explains how.

## 0.99.62

- On an E46 with the early airbag module (MRS3), the Faults page now says whether each stored circuit fault is active right now or only stored. That covers codes 01 to 10: the airbags, the belt tensioners and the battery safety terminal. Klemme15 reads it from the module's circuit status, the way DS2PlusPlus describes it, and marks it "unconfirmed" until it's been checked on a car. Codes from 11 on, like the supply voltage and the warning light, still say "not known yet". Asked for in #40.
- Baselines now work on engines that give their values over DS2, like the MS42 in #40. "Make a baseline from this log" on the Analyse page recognises the (DS2) values and also uses ignition timing and battery voltage across engine speed. Record a drive when the car runs well, make a baseline from it, and later drives are drawn against that band. There's no shipped baseline for the M52TU yet: that needs logs from several healthy cars.
- EDIABAS mode with a K+DCAN cable on a Mac can now use 10,400 baud, the speed K-line jobs need. EdiabasLib set the speed in a way macOS refuses, so those jobs failed on a Mac. Klemme15 now opens the cable for it and sets the speed with macOS's own call, the one native mode has used since 0.99.58. It still needs confirming with a cable on a Mac.
- Session recordings work in EDIABAS mode too. With "Record my sessions" ticked in the Garage, every telegram BMW's jobs send and every answer is saved, and the recording plays back later without the car, in EDIABAS mode with the same BMW files. It still needs confirming on a car.
- The E46 module list now explains two modules that often don't answer. The steering angle sensor is only fitted with DSC, so cars with ASC alone don't have one. From about 9/2000 the ABS/DSC module is a Teves MK60, which answers in a different format at another address; Klemme15 reads it only in EDIABAS mode so far. Earlier cars' ABS units answer the same way as the body modules, so on those cars a silent ABS module is worth checking. Sources: DS2PlusPlus and BMW's own training notes on E46 traction and stability control.

## 0.99.61

- E46 airbag modules come in two versions that number their faults differently: the MRS3 on early cars and the MRS4 on later ones. Klemme15 now tells them apart by the module's part number. On an MRS3, codes 11, 12 and 1A now say what they are: the module's supply voltage, the airbag warning light, and seat occupancy detection (sensor 1). DS2PlusPlus's MRS3 list and a shop's report for the car in #40 agree on all three. With the bmw-unified-db fault texts, an MRS3 no longer gets the MRS4's texts, which had called 11 and 12 the rear belt tensioners.
- Most E46-era modules now show their BMW part number in the quick test. They give it as packed digits rather than text, which Klemme15 now reads.
- Before you clear an engine computer's faults, Klemme15 now asks you to switch the engine off and leave the ignition on. The owner in #40 had the engine stop when the faults were cleared with it running.
- The quick test now says how many of the modules that didn't answer are extras not every car has, such as navigation, the phone or park distance control. Park distance control and the steering wheel buttons now count as extras.
- The MS42's live values over DS2 behave as they should in a log from a running engine (#40): about 1,030 rpm just after a cold start, settling to 760 rpm, the coolant warming steadily from 21 to 53 °C, and about 14.2 V with the engine running. They keep the "(DS2)" mark until someone compares them with the rev counter and temperature gauge.

## 0.99.60

- Early E46 engine computers that don't answer OBD-II on the K-line, like the MS42 on the M52TU in #40, now give their faults over BMW's own DS2 protocol instead of "faults not read", and they're cleared the same way. The MS42 (part 7500255) also gives live data over DS2: engine speed, road speed, intake air, coolant, oil and radiator outlet temperatures, ignition timing and battery voltage, marked "(DS2)" in live data. Where those values sit comes from DS2PlusPlus, which lists this exact part; they still need confirming on a running car.
- A real E46's log (#40) fixed three fault memory readings. The immobiliser's three faults were shown as one, and the body module's two weren't read at all because it keeps them on a different page. The airbag module's four faults read correctly, and code 05 now says what it is: the front left side airbag, which matches the fault the owner already knew about.
- On E46-era modules, Klemme15 can't tell yet whether a fault is active now or stored, so it says "Stored or active (not known yet)" instead of "Stored".
- You can select and copy the quick test summary, error messages and status lines, to paste them into an issue or a forum post. Asked for in #40.
- The Mac fix from 0.99.58 works on a real Mac: Klemme15 now sets the K-line's 10,400 baud speed there (#40).

## 0.99.59

- On the E46 and the other K-line cars (E36, E39, E53, X3 E83), Klemme15 now reads the fault memory of the modules beyond the engine without BMW files. It asks for each module's faults page by page, the way these modules expect, so the cluster, body module, light module, climate control, immobiliser and the rest now say how many faults they have stored, and which, instead of showing "Answered, faults not read". A module that refuses is still marked as not read, never as clean.
- The airbag module is read too. It refuses the plain fault request the other modules accept, which is what an E46 owner's log on #40 showed, and only answers page by page.
- How the pages are laid out comes from two open-source projects: real replies from a 2002 E46's modules, checked against a shop tool's decoded output (bmw-scanner-1.4-webusb), and DS2PlusPlus. On the steering angle sensor, climate control, cluster and airbag module the layout was checked that way; on the other modules the number of faults is certain but the code is marked as unconfirmed, with the raw bytes kept. Code 06 on the airbag module (front right side airbag) has a meaning, because both sources agree on it; other codes get the general text until they're confirmed. All of this still needs confirming with a cable on a car. Thanks to the E46 owner who reported it (#40).
- EDIABAS mode (your own BMW files) runs on a Mac and on Linux too: it has been in every download, but the app said Windows only. Copy the Ecu folder from your Windows PC into your home, Documents, Desktop or Downloads folder and Klemme15 finds it, or choose it with Browse. It's confirmed on a car on Windows only so far; on a Mac, jobs that need the K-line's 10,400 baud speed may still fail.
- Service captures now work on E46-era K-line modules too. Running a service function in EDIABAS mode with your own BMW files can save what it sent to the car and what the car answered; that used to work only on D-CAN cars. These captures are the evidence a function needs before it can work without BMW files.

## 0.99.58

- A module that answers but whose fault memory Klemme15 can't read is no longer shown as having no faults. On K-line cars like the E46, every module except the engine needs BMW files (EDIABAS mode) for its faults; those modules used to turn green with "Answered, no faults stored", even an airbag module with its warning light on. They're now grey on the car drawing, the quick test and the Faults page say how many weren't read, and reports mark them "Answered, faults not read". Thanks to the E46 owner who spotted it (#40).
- On a Mac, K-line cars (E46 and older) couldn't read the engine's faults or live data: macOS's serial support in .NET refuses the 10,400 baud that generic OBD-II uses, and Klemme15 showed it as "couldn't read the module's answer". Klemme15 now sets that speed with macOS's own call, the way other Mac serial tools do, and if a Mac still refuses it, says so in plain words. This still needs confirming with a cable on a Mac.
- A module that answers but whose faults can't be read is shown grey with the reason. It used to be drawn yellow, the colour of stored faults, which made the E46's engine look like it had a fault.

## 0.99.57

- Troubleshooting guides now open the service function they mention, with an "Open in Service functions" button on the step. The battery, steering angle, engine adaptation and Valvetronic guides used to call these "planned", though they were already in the app.
- The Valvetronic guides say what rough idle and a weak throttle after Valvetronic work can mean, and that the motor shouldn't be turned by hand to set it: the engine computer finds the end stops itself during the learn.

## 0.99.56

- On K-line cars like the E46, when only the engine and gearbox answer, the quick test now says why: those two use OBD pin 7 and the rest of the car pin 8, so the cable's switch needs to be in the K-line position (or, on some early cars, the round 20-pin plug under the bonnet is needed). Before, the other modules just showed as not answering.
- Check cable now says when it ran and whether it found anything. Pressing it again used to look like nothing happened, because the same results were already on screen. Thanks to the E46 owner who reported both (#40).

## 0.99.55

- Klemme15 starts on Linux again. Since 0.22.1 (early November) the app closed with an error the moment it opened on Linux, because an automatic library update brought in a version the window system can't use. Windows and Mac weren't affected. The library is back on the version it needs, and every build now opens the app on Linux to check, so this can't slip through again. Thanks to the owner who reported it (#39).

## 0.99.54

- Community coding maps now come from the newest published release instead of straight from the main branch, and must match the checksum published with it. Before using them, Klemme15 lists which maps are new, changed or gone and asks. Each release now includes the maps file, covered by its checksums and signed build record.

## 0.99.53

- Security fixes from a full review of the project. The headless dashboard (`klemme15 serve`) no longer lets web pages from other sites read your car's values and faults; start it with `--cors` if you really want that. It asks the car for faults at most every 10 seconds however often it's asked, sends headers that stop it being framed or misread by a browser, and escapes value names properly. The MQTT password can come from the `KLEMME15_MQTT_PASS` environment variable, so it doesn't show in the process list.
- Snapshots now remove a VIN that appears as raw bytes in the traffic log even when the car's own VIN wasn't read (an E46 module's answer, for example).
- A check on every push now fails if a personal email address appears in any file.

## 0.99.52

- ELM327 adapters without BMW files. On D-CAN cars, a Bluetooth or USB ELM327 now works with Klemme15's own connection too: tick **It's an ELM327 adapter** in the Garage (or `--elm327`). Faults, live data and tests, no BMW files needed. It's slower than a K+DCAN cable (the quick test asks modules one by one) and new, so please report how it goes with your adapter ([how](https://github.com/Expos-AI/Klemme15/blob/main/docs/CABLE.md#elm327-adapters)).
- E46, E39 and E53 body modules: the quick test now reads each module's fault memory even though Klemme15 can't decode it yet, and says so plainly. The answer lands in the traffic log, so an owner who shares a snapshot (with the traffic log ticked) and says which faults the car has gives what's needed to decode that module. EDIABAS mode still reads them in full.
- Three more researched BMW fault codes, with sources: N54 boost too low (30FC), N52 oil pressure control (30C1) and a DSC module internal fault (5DF5). 206 in all.

## 0.99.51

- Live data presets. Save the ticked values under a name and tick them all again with one click.
- Formula values. Work out your own value from others, like `{Wideband lambda} * 14.7` or `{Intake manifold pressure} - {Barometric pressure}`. It's graphed and recorded like any other value, and a formula can only do arithmetic.
- Wideband on the same timeline. An AEM X-Series or 14Point7 Spartan 3 controller on its own USB or serial port is logged next to the car's values as lambda and AFR. New and not yet tried with a controller, so please report how it goes ([how](https://github.com/Expos-AI/Klemme15/blob/main/docs/LIVE-DATA.md#wideband)).
- Over time, on the Analyse page. Up to four values on their own scales, scroll to zoom, drag to move along, click to move the cursor, and a second recording laid over the first to compare runs.

## 0.99.50

- Bluetooth and USB ELM327 adapters in EDIABAS mode, on D-CAN cars. Tick **The port is an ELM327 adapter** in the Garage (or `--elm327` on the command line). It's slower than a K+DCAN cable and new, so please report how it goes with your adapter ([how](https://github.com/Expos-AI/Klemme15/blob/main/docs/CABLE.md#elm327-adapters)). K-line cars still need a cable.
- When the car stops answering during live data (a loose plug, the ignition off, a failing cable), Klemme15 now says so after about four seconds instead of looking frozen, and clears the note as soon as values come back. A lost connection to the cable says what to check.
- Thanks to BigKuma on Bimmerforums, whose write-up of a failing cable led to both.

## 0.99.49

- Service captures. After a service function works on your car in EDIABAS mode, **Save what it sent** under the result keeps the requests BMW's job sent to the module and the module's answers, with anything shaped like a VIN blanked. Shared in a Service capture issue on GitHub, one capture can let that function work without BMW files for owners of the same module version, the way battery registration already does. Only routines, output control and reads can become such a function; anything that writes data or restarts a module stays EDIABAS-only. New and not yet tried on a car ([how it works](https://github.com/Expos-AI/Klemme15/blob/main/docs/CAPTURES.md)).
- `klemme15 capture <file.json>` checks a shared capture against those rules and prints the recipe for the service catalog.

## 0.99.48

- Add any value to live data. Type what you're after under the list of values, like knock, VANOS, oil temperature or boost, and press Add. Klemme15 searches everything the engine computer reports, and the value is graphed and recorded with the rest. It needs the free engine readings download (Add engine readings in the Garage) or EDIABAS mode. Pending field validation ([how it works](https://github.com/Expos-AI/Klemme15/blob/main/docs/LIVE-DATA.md)).
- Add to Live data on the Readings page now works without BMW files too, and a value added there or on the Expert page shows up on the Live data page straight away, without reconnecting.
- A value added from the Readings page kept the unit it was shown in, so with US units a temperature could be labelled °F but show °C. It now keeps the car's unit and is converted like the rest.
- The value buttons on the Live data page have square corners like the rest of the app.

## 0.99.47

- The vacuum leak hunter now checks both banks. A six-cylinder with a leak on bank 2 (cylinders 4 to 6) used to get "No vacuum leak found right now", because the verdicts only looked at bank 1. Each verdict now has a bank 2 version, and the all-clear needs every bank that was read to be healthy. Thanks to siriusdiekatze for finding this ([#33](https://github.com/Expos-AI/Klemme15/issues/33)).
- The fuel trim test calls a big vacuum leak a leak. Lean at idle and much better at 2,500 rpm, but still a little lean there (+20 % and +11 %, say), came out as "slightly off". It now points to unmetered air, as it should.

## 0.99.46

- The dark theme is back to dark blue with the light blue accent, by request. The squarer corners, the plain connection label, the Service page's thin note lines and the plain sentences from 0.99.45 stay. Light mode and Garage mode use the blue accent again too.

## 0.99.45

- The app has a new look to match the website. The dark theme is near-black with the terminal 15 green as its accent, the light theme uses the website's paper and blue-black ink, and Garage mode stays black on white. Corners are squarer, the connection label is a plain box, and the notes on the Service page are a thin coloured line instead of a coloured box. Everything is where it was.
- Text that used to be strung together with dots ("1 to fix now · 3 worth checking") now reads as ordinary sentences.
- The README and the documentation are rewritten in plain sentences.

## 0.99.44

- When a module says no, Klemme15 now says why. A service function that a module refuses used to end with a code such as `ERROR_ECU_GENERAL_REJECT`. Now the result says in plain words what the module meant and what to do, keeps the module's own answer underneath, and, when the car's state is the likely reason, reads that module's stored faults and lists them. **Check the car** also mentions faults the module had at the last quick test.
- xDrive transfer case relearn: the conditions are spelled out. The function now says, in its *Before you start* list, that the transfer case refuses while it's in its fallback mode (some faults put it there), that it needs to hear the rest of the car, and that BMW's job deletes the clutch calibration before it tests, so a refusal shouldn't be retried over and over. Still experimental, pending field validation. The X1 (E84) xDrive's transfer case now gets this function too: BMW's job for it does the same thing.
- EDIABAS mode: clearer when it can't reach the car. A module whose BMW file is missing from your folder now says so, instead of looking like a module that didn't answer. If the engine doesn't answer, Klemme15 asks again without its speed-up shortcuts, and when a quick test in EDIABAS mode reaches only part of the car, it says what to do (run it without EDIABAS mode, and send the log).
- A function that needs your BMW files says why: it's BMW's own procedure, which only exists in those files.
- If Klemme15 ever closes on an error, it now writes what happened to a small file and tells you where it is on the next start, so you can attach it to a bug report. No car data is in it.

## 0.99.43

- Recordings are private files, and the docs now say so everywhere. A session recording contains the VIN, so the README, the website and the recordings guide now say to send one privately and never attach it to a public issue or post. SECURITY.md and CONTRIBUTING.md cover recordings and reading maps, and the website lists reading maps and sustained drift.
- A limit on recordings from other people. A recording file that unpacks to more than 256 MB is cut off at that point and not loaded into memory.

## 0.99.42

- Record a session, play it back without the car. Tick **Record my sessions** in the Garage (or add `--record file.k15log` on the command line) and Klemme15 saves everything it asks and everything the car answers, with the timing. **Play back a recording...** then opens that file as if the car were connected: the quick test, faults, module details and readings show what the car said that day, and nothing is sent anywhere. It is the most useful thing to attach to a bug report. A recording contains the VIN, so share it only with people you trust. Validated with the demo cars; pending field validation on a real car, and not in EDIABAS mode yet. [How it works](docs/RECORDINGS.md).
- Community reading maps. A small JSON file can now describe where values sit in a module's reply, so Klemme15 can show them without BMW files. `klemme15 decode` applies a map to a recording, and `klemme15 mapped` reads a car with one. Maps can only use read requests: Klemme15 refuses any map that would write, drive a part or clear anything. No maps ship yet, and reading a car with one is pending field validation. [How to make one](docs/READING-MAPS.md).
- Sustained drift on the Analyse page. With a baseline chosen, Klemme15 now also says whether a value stayed outside the healthy range and from what point in the log, not only how often it left it. This measures distance from the baseline; it is not a forecast of when a part will fail.

## 0.99.41

- Dependency updates. The serial port library (System.IO.Ports) and the SQLite library used by the optional measurement import (Microsoft.Data.Sqlite, with its native SQLite bundle) move to their current major versions. Nothing changes in how the app works.
- Housekeeping. The update checker's settings no longer list the GitHub Actions check twice, and the video tool uses the same Avalonia version as the app.

## 0.99.40

- Calmer screens, nothing removed. Each fault on the Faults page is now one line (code, state, meaning, what to do) and opens with a click to show the tip, where to look, troubleshooting, what the module stored and the sources; **Open all** opens every one at once. Dash messages on the Vehicle page are one line each and open the same way. Long explanations on the Coding, Faults, Garage, Tests and Ghost Hunter pages sit behind small **How this works** links instead of always being on screen. Safety notes stay visible.
- Smaller fixes. Model names in the Garage no longer break across lines (the years now sit under the engine). The footwell module notice above the car is one line, with the full rules under **Details**. The Vehicle page's actions use one button style.

## 0.99.39

- 30 more models, so your badge is in the list. All-wheel-drive cars now have their own entries (E90 330xi, 328i xDrive; 5 Series 525xi, 530xi, 528xi, 535xi and the later xDrive names), and so do the E46 coupes and convertibles (323Ci, 328Ci, 325Ci, 330Ci), the 6 Series (630i, 650i, 635d, M6), the X6 M and the X6 diesels. Also new: E46 320i and Compact, 1 Series 125i and 130i, 5 Series 523i, 540i, 525d and 530d, X5 xDrive30d and 40d, X1 20i, E39 520i, 523i, 530i and 535i, Z4 2.2i and 2.5i, and the E38 740d. Grouped names now list every badge they cover (for example 316i / 318i / 320i). 114 models in all.
- Each new model uses the data of the model with the same engine. Its fault meanings, tests and module list come from the existing model it shares an engine with; all-wheel-drive cars also list the transfer case module.

## 0.99.38

- EDIABAS mode quick test in seconds, not minutes. Before BMW's files take over the cable, Klemme15 now asks the car with one broadcast which modules are fitted, and the quick test asks only those. On a 2006 E90 the quick test took two minutes, almost all of it waiting four seconds each on thirty modules the car doesn't have.
- What's due reads the whole car. The instrument cluster only keeps some service items (brake fluid, spark plugs, vehicle check, coolant). Engine oil is kept by the engine computer, the brake pads by the stability control and the microfilter by the climate control, so What's due now asks all four. It reads the distance left correctly (the modules store it in steps of 10 km), recognises items by number, and leaves out Germany's two statutory inspections. The cluster's part is checked against a real 2006 E90's answer.
- Service resets go to the module that keeps the item. "Reset a service reminder" failed for engine oil and brake pads on a 2006 E90, because the cluster doesn't keep them. There are now three separate functions: **Reset the engine oil service** (engine computer), **Reset the brake pad service** (stability control) and **Reset the cabin microfilter service** (climate control). They are experimental and pending field validation. The cluster's own function now offers only what the cluster keeps; its brake fluid, spark plug and vehicle check resets are validated on that E90. 78 functions in all.
- Steering column module in EDIABAS mode. It was skipped when the BMW files don't include the address-named file for it; its named file is now tried as well.
- Cleaner fault details. Figures a module doesn't keep (shown as -1) are left out, and a background entry a module lists many times over, identical each time, is shown once with a count.
- Service catalog brought up to date. Battery registration, adaptation resets and other engine functions now list the engine computer versions added with the newer car models.

## 0.99.37

- EDIABAS mode when a car doesn't answer the address-named files. On a 2006 E90, only the engine and one other module answered in EDIABAS mode: they answered through BMW's named group files (D_MOTOR, D_LDM), while the address-named ones Klemme15 asked first (D_0012, D_0040) stayed silent. Every module now lists its named group as well (247 modules across the E90, 1 Series, 5 Series, X5, X1 and Z4 families), Klemme15 tries both, and once a car shows which kind it answers through, the rest of the quick test asks only that kind.
- Connecting in EDIABAS mode no longer gets stuck. When the first module was slow to answer, the Garage stayed on "Connecting...", the header said "Not connected" and the app didn't move to the Vehicle page, although the connection worked. The connection is now marked as up as soon as the cable answers.
- No more repeated waits on a silent module. After a module doesn't answer, Klemme15 no longer asks the same file again for the next 45 seconds, and jobs sent to a group file go straight to the module version that answered. Reading the battery voltage before a service function no longer waits several seconds for nothing.
- A hint when few modules answer. In EDIABAS mode, a quick test with very few answers now points at the most common cause, the cable's latency timer.

## 0.99.36

- EDIABAS mode starts again. Connecting with your own BMW files failed straight away with "The type initializer for 'EdiabasLib.EdiabasNet' threw an exception". The library that runs BMW's module programs needs a Windows text encoding that Klemme15 didn't switch on. It does now, and every build is checked to make sure EDIABAS mode actually starts, not only that it compiles. If EDIABAS mode ever fails to start again, the message now says why.

## 0.99.35

- One timeline for warnings and faults. "Your car's story" on the Faults page now also places the faults modules stored, by the mileage each module recorded with them. A dash warning and the faults from the same few kilometres appear as one event, and faults that share a mileage across several modules are grouped and explained (for example, one flat battery instead of five separate defects). The mileage stored with a fault is read in EDIABAS mode with your own BMW files; without it the story shows the dash warnings as before.
- Snapshot fingerprints. Every snapshot now has a short fingerprint, like K15-41Y2-X1Q7-7N4N-KQ3E, shown when you save it, when someone opens it, and in the website's viewer. Post the fingerprint next to the file (in a listing or forum post): it matches only if the file is the same, unchanged one. It shows a file wasn't altered after it was saved; it can't prove how the car was scanned.

## 0.99.34

- Compare two snapshots. In the Garage, **Compare two snapshots...** takes two .k15 files (before and after a repair, last month and today, or your car and a healthy one) and shows which faults are gone, new, changed or still there, which modules stopped or started answering, whether a module was replaced, and whether coding differs. A module that went silent is never counted as a fixed fault. The result is saved as a page you can share. Command line: `klemme15 diff before.k15 after.k15`.

## 0.99.33

- Privacy promises checked on every change. New automatic checks fail the build if Klemme15's code ever names a website that isn't listed in the privacy policy, includes an analytics or crash-reporting library, or sends data to a server. Another check confirms the project ships no BMW software or data files.
- A parts list with every release. Each release now comes with a software bill of materials (an SPDX file listing every library Klemme15 is built from), next to the checksums and the signed build provenance. A release also can't be published under the wrong version number any more.
- Clearer naming. The part of Klemme15 behind `klemme15 serve` (the phone dashboard on your own network) was called "Telemetry" in the source. It's now "Dashboard", because nothing in Klemme15 reports usage to anyone.

## 0.99.32

- Garage mode. A third theme for working in daylight: black on white, heavy lines and larger small print, so the screen stays readable with the laptop on a fender or in the sun. The theme button at the bottom left now steps through dark, light and Garage mode.

## 0.99.31

- Stricter voltage rules for every write. Klemme15 now refuses to write anything to any module (clearing faults, service functions, coding) when the battery is below 10.5 V, not only to the footwell module. A voltage reading that can't be right (0 V, 25 V, a damaged answer) is treated as unreadable instead of trusted, and coding re-checks the voltage right before it writes, after the backup has been read.
- A pulled cable is handled in one place. When the cable is unplugged or its port disappears mid-job, Klemme15 releases the port, disconnects, and says what happened, instead of each page failing separately. Reconnecting then works without restarting the app.
- Tested against hostile data. New randomized tests feed the K-line and D-CAN code damaged, truncated, repeated and random answers (tens of thousands of cases, plus a simulated car that answers every request wrongly). A damaged answer now always ends in a clear message or "no answer".
- Recordings survive a crash. While you record live data, Klemme15 keeps a copy on disk. If the app closes, the laptop battery dies or it crashes before you save, the Live data page offers the recording back next time. The copy is removed once you save or delete it.
- Faster live data. The cable code no longer re-copies and re-reads everything it has received each time more bytes arrive, and the fixed pause after every update is gone, so live values refresh faster, most noticeably with several values ticked.

## 0.99.30

- Every model visible on smaller screens. In the Garage, the car families are now compact buttons instead of one full-width row each, with a heading over the model list. On a laptop-sized window the 13 families used to push the model list off the bottom of the screen, so some owners only saw the first model of their car (for example the E46 323i, not the M3). Long model names such as "335xi / 335i xDrive" now wrap instead of being cut off.

## 0.99.29

- What's due for service. On the Service page, **What's due for service?** reads the instrument cluster's own service list (engine oil, brake pads, brake fluid, microfilter, spark plugs, vehicle check and more) and shows how much of each interval is left, most urgent first. It only reads. For cars with Condition Based Service (3 Series E90 family, 1 Series, 5 Series E60, X5 E70, X1, Z4 E89), in EDIABAS mode with your own BMW files; pending field validation.
- Open a snapshot in a browser. Someone you sent a .k15 file to no longer needs Klemme15 installed: the [snapshot viewer](https://expos-ai.github.io/Klemme15/viewer.html) on the website shows the modules, faults, dash messages, the car's story, test results and live data. The file is read on their own device and never uploaded, and it's checked against its checksums like in the app.

## 0.99.28

- Start from a symptom. Don't have a code, or don't know where to begin? The Tests page now starts with what the car does: won't start, rough idle, check engine light, misfire, loss of power, overheating, a battery that goes flat, ABS or airbag lights, lights and windows that stopped working, a problem that comes and goes, and more. Each one shows what your car already reports about it, then what to do in order, with a button to the right test, guide or page.
- Warm-up check. A new diagnostic chain for an engine that runs cold or sets a thermostat code (P0128, P0125): it reads the coolant temperature at idle and at 2,000 rpm after a drive and says whether a thermostat stuck open is likely, and how to rule out the sensor.

## 0.99.27

- Find your car without knowing its chassis code. Type the model and year in the Garage's search box ("2011 328i", "08 535i", "X5 diesel") or the chassis code from the door jamb sticker ("E92"). Cars that aren't supported yet, such as F-series and Minis, get a straight answer instead of an empty list.
- Start here. New to Klemme15? The Garage shows three steps: pick your car, plug in the cable (with the right switch position for that car), run the quick test. It goes away once you've scanned a car or hide it.
- Can't connect? When the car doesn't answer, Klemme15 now lists what to check, in order: ignition, the cable's switch, the cable check, other programs holding the cable, and the USB port.
- Plain-English fault meanings on more cars. The 203 researched E90-family meanings now also appear on the 1 Series, X1 and Z4, and on 5 Series and X5 modules, wherever the car's module is the same version as the E90's (the key module, footwell module, junction box, engine computers and more). A meaning is only borrowed for the same module version and, for engine codes, the same engine; its tip says where it was researched.
- Likely one cause, not many. The Faults page now looks across every module and groups faults that belong together: several modules logging low voltage (one flat-battery event), several modules that lost contact with the same module (look at that one first), or faults recorded at the same mileage. Saved reports include it.
- Gone since the last quick test. Health over time now also lists the faults that were there last time and aren't now, so you can see that a repair held.
- Find this part. When a fault points at a part, a button searches the web for that part for your car (in your browser, with no shop or referral behind it). Test the part first: Klemme15 still tells you how.

## 0.99.26

- Miles and °F. Choose your units in the Garage: km and °C, or miles and °F (also mph and psi). Klemme15 starts with the units your computer's region uses. It applies to live data, readings, the car drawing, mileage records, tests and reports; recordings, snapshots and baselines stay metric so they can be shared.
- What each module does, in plain words. Hover a module on the car drawing, or select it, to see what it's for: "Footwell module: exterior and interior lights, front windows and mirrors."
- No more overlapping module names on cars with 40 to 50 modules: markers that shared a spot are nudged apart.

## 0.99.25

- 335xi / 335i xDrive is now its own model in the Garage (E90/E92, N54, with the xDrive transfer case module), so owners don't have to pick the rear-wheel-drive 335i.

## 0.99.24

- Check for updates from inside the app. Press the arrow button at the bottom of the sidebar: if there's a newer version, a banner offers **Download** (the right file for your computer), **What's new** and **Skip this version**. Klemme15 also asks once whether to check by itself when it starts, at most once a day. It only reads a small version file from the Klemme15 website and sends nothing about you or your car; it never downloads or installs anything on its own.

## 0.99.23

- A real mileage check for used cars. "Buying this car?" now reads the mileage the modules themselves remember: the engine computer's own count, the cluster's stored mileage, and the mileage each module was last programmed at. It compares them with each other and with the odometer, alongside the mileage on every fault and dash message. A cluster that was wound back or swapped stands out, because the engine computer keeps counting. Every figure is listed in a table and in the buyer's report, and `klemme15 mileage` does the same from the command line. It only ever reads; every module's figures need your BMW files (EDIABAS mode). This is a strong check, not proof: a professional rollback that also resets the engine computer can still pass. Pending field validation.
- Typed-in jobs follow the same rules. The Expert page and the command line's `job` command now refuse jobs that would flash a module, read or change keys or the immobiliser, change mileage, or write to the key module (apart from the steering lock counter reset).

## 0.99.22

- Downloads from the website no longer depend on GitHub's API. Visitors on a busy mobile network could see "too many requests", and the backup link went to a page that doesn't exist yet for pre-release versions. The download buttons now link straight to the file for your computer, from a version file on the website that each release updates. Macs get the Apple silicon download with a link to the Intel one, and phones are told to open the page on a laptop.
- Shorter release pages. Each release now lists only its own changes, so the downloads are right below them. Every earlier version's notes are in [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).

## 0.99.21

Smaller windows and clearer wording.

- Smaller windows. The About window's buttons wrap instead of running off the edge, the sidebar shows a scroll bar when not every page fits, and the Garage, Analyse and Readings pages no longer cut text off in a window that isn't maximised. Every page is now checked at 1024 x 640 on each change.
- Clearer status wording. Cars, modules and functions are described as *validated* (tested on a vehicle with Klemme15) or *pending field validation*, consistently in the app, the website and the documentation. The E36 and X3 are labelled *in development*.
- Fault verdicts read more precisely, for example "Stored, not active. Clear it and drive for a few days; repair it only if it returns."

## 0.99.20

More cars.

- M cars and missing models. The E9x M3, E46 M3, E60 M5 and M6, 1 Series M Coupe, X5 M and X6 M are now models of their own, along with the 335is, the 335d, the 2011-on X5 xDrive35i and xDrive50i, and the 3 Series diesels sold outside North America.
- New families: the X1 E84 (2009-2015, D-CAN, built on the E90's platform) and the Z4 E85/E86 (2003-2008, K-line). The **X3 E83** (2004-2006, K-line) joins as a beta. All of them are built from BMW's module data and not yet confirmed on a real car: please [report how it goes](https://github.com/Expos-AI/Klemme15/blob/main/docs/BETA.md).
- Tips and tests that fit your engine. A diesel no longer gets the fuel trim, VANOS or idle tests, and the water pump tests are only offered on engines with an electric pump (N51-N55). The E9x petrol engines' misfire and power management meanings are now limited to those engines, so on an S65 or a diesel they say they were recorded for other engines.

## 0.99.19

- Tips go through PayPal ([paypal.me/KindricC](https://paypal.me/KindricC)) instead of Ko-fi. Same buttons, same deal: Klemme15 stays free with nothing locked.

## 0.99.18

- Support Klemme15, if you like. Klemme15 stays free with nothing locked. If it helped, you can now leave a tip: from the cup button in the sidebar, the About window, and a quiet line under a finished test's verdict. No pop-ups, no reminders.

## 0.99.17

The Vehicle page on smaller screens.

- The car drawing fits the window, so its legend and the live values button no longer fall off the bottom when there are notices above it.
- The side panel scrolls as one. Dash messages and faults used to share it in two boxes with their own scroll bars, which could squeeze the fault list to a sliver. Now it's one list you scroll.
- No text under the scroll bar. Long dash message tips and labels like "Advisory" no longer run under it or get cut off, here and on the other pages.
- Report links sit under the scan summary, so the summary reads on one line instead of a narrow column.
- No stray colon after "high confidence · 5 sources" in the side panel, where the source links aren't shown.

## 0.99.16

- E36 beta (1996-1999). The 3 Series E36 is in the Garage as a beta: 328i/328is, 323is/323i, 318i/318is, 318ti and M3. The engine (fault codes, live data, the fuel trim test) uses standard OBD-II, so it's the part most likely to work. The other modules use addresses nobody has confirmed on an E36 yet, so the Garage says so plainly, and **Find other modules** plus a saved snapshot show where they really are. Cars from before 1996 aren't supported yet. Got an E36? The [E36 tester guide](https://github.com/Expos-AI/Klemme15/blob/main/docs/E36-BETA.md) takes about 30 minutes.

## 0.99.15

- Each release now carries its signed build provenance as a file (`Klemme15-v0.99.15.intoto.jsonl`), next to the checksums, so anyone can check a download was built by this project's workflow from this commit, even offline. See [SECURITY.md](https://github.com/Expos-AI/Klemme15/blob/main/SECURITY.md#verifying-your-download).

## 0.99.14

A security and legal pass.

- The BMW fault database is opt-in, with a clear notice. Before the first download (in the app and with `klemme15 db download`), Klemme15 says what it is: data from the independent bmw-unified-db project, derived from BMW's own and, as that project says, copyrighted by BMW. It downloads only after you confirm, and Klemme15 works without it.
- Safety, legal and transparency now has a short, sourced summary of the U.S. rules Klemme15 is built around (the DMCA repair exemption, emissions, mileage, trademarks).
- Saved reports only link web addresses, so a crafted snapshot can't put a `javascript:` or `file:` link into a report you save and open.
- Project security: OpenSSF Scorecard checks the project weekly (badge in the README), every workflow action is pinned to an exact commit (Dependabot moves the pins forward), and every change has a code owner.

## 0.99.13

- Safety, legal and transparency, in the app. The shield button in the sidebar opens the whole page: no warranty and your own risk, working on a car safely, what experimental means, what Klemme15 never does, copyright and BMW's software, trademarks, how good the fault meanings are, privacy, and how Klemme15 is made (AI coding tools help write parts of it). The same text is [docs/LEGAL.md](https://github.com/Expos-AI/Klemme15/blob/main/docs/LEGAL.md).
- Before you start: the first time Klemme15 opens, it shows the short version and asks you to tick that you understand you use it at your own risk. It asks again only if the notice changes. It doesn't add conditions to the GPL.

## 0.99.12

- Command line: in the quick test list, a module with only a background (Shadow / Info memory) entry says "1 info entry" instead of "1 fault(s)" next to OK.

## 0.99.11

- Mac: the zip no longer carries a hidden `._EdiabasLib.config` file inside `Klemme15.app`, which could make macOS call the app damaged when the zip was opened with something other than Archive Utility.

## 0.99.10

A polish pass before wider testing.

- Mac: a real app. The Mac download is now `Klemme15.app` with its icon: drag it to Applications and open it. The README and website explain the one-time "Open Anyway" step (and Windows' "More info → Run anyway") for apps without a paid certificate.
- The website's download button picks your file on Windows and Linux, and says which system it's for.
- BMW's own fault texts, offered where you need them. When codes on the Faults page only have a general meaning, the page offers the free fault database right there, and reads the faults again once it's installed so they come back with BMW's text.
- Cleaner fault cards. The common-cause tip no longer looks like a link, "Fix now:" and "Check it:" lost a stray space, and the sources line reads "Community meaning · high confidence · 3 sources:".
- The car drawing: a fault label that would print over a module's name moves to the other side of its dot, and the footwell module notice sits above the drawing. When the footwell module's type isn't confirmed, the notice is calm; only a confirmed FRM3 gets the amber warning (the strict voltage rules apply either way).
- Readings line up: values of one reading with the same unit share their decimals (0.48 and 5.00, not 5).
- Demo car: the Service page only offers what fits the demo car's engine and modules (no diesel particulate filter on a petrol 335i). Long service names and engine descriptions wrap instead of being cut off.
- Cable port problems say what to do. A port another program is using (INPA, ISTA, NCS Expert) says so; on Linux, a port you're not allowed to open says which group to join; an unplugged cable says to plug it back in and pick the port again. On a Mac only the `cu.` port is listed, since the matching `tty.` one would hang.
- For contributors: the reel tool records three more scenes (an E46 quick test, a diagnostic chain asking its question, a drive against a healthy baseline), writes `timelines.txt` with what each clip shows from which second, and makes `labeled/` clips with only the small print.

## 0.99.9

- Rough idle and air conditioning check: the dip when the compressor engages only counts idle readings, so touching the pedal during the test can't be mistaken for a chug.
- Demo car: during the idle check the demo driver stays off the pedal, switches the air conditioning on partway through, and the engine dips a little as the compressor engages, so the test shows what it's for.
- For contributors: `tools/Klemme15.Reel` records the app with the demo cars and composes vertical clips of every feature (run the **reel** workflow).

## 0.99.8

A full pass so no one is left stuck, checked against a real E90's traffic replayed through every function that talks to the car.

- No error closes the app any more. Saving to a folder you can't write to, a file open in another program, a damaged backup or capture: you get a plain message with what to do, in a banner you can dismiss.
- Greyed-out buttons say why. While the Ghost Hunter watches, live data records, a quick test or a service function runs, a strip at the top says what's using the cable, with a button to go there.
- Nothing can pull the connection out from under a job. Disconnect, switching cars and opening a snapshot or capture wait while a service function, coding write or part test is running.
- Clearing one module's faults updates every page (headline, car drawing, snapshot, buying check), and "Read again" carries on when one module doesn't answer.
- Error messages in plain words: "the module refused (it doesn't offer this)" and what to try, instead of protocol codes.
- Live data keeps a recording if you cancel the save dialog. Coding's Compare and Restore can't crash, and a file that isn't a backup says so. "Show on car" only appears for faults the drawing can show. The Readings, Service and Live data pages say the right thing in a snapshot and without BMW files.
- Install: winget was never published, so the README and website now show Scoop and the zip downloads only. Corrected claims on the website: all 75 service functions are experimental, Valvetronic learning without BMW files is N52 only, and the Raspberry Pi needs a build from source.

## 0.99.7

- New guided test: Rough idle and air conditioning check. For an idle that's rough, bounces or chugs when the air conditioning kicks in. It watches 20 seconds of idle with the air conditioning off, then catches the moment the compressor engages, then 20 seconds with it on. It compares engine speed with the idle speed the engine computer is aiming for, checks every cylinder and the mixture, and says what it points to: an air leak, a cylinder that only falters under load, or an engine that's fine (then worn engine mounts are the usual cause of the shake). Uses the engine computer's own idle target and air conditioning status where it reports them (MSV70 and others).
- New Ghost Hunter watch: Catch a chug at idle. Saves the moment engine speed dips below 600 rpm with the car stopped, with the air conditioning and compressor state in every capture.
- The Ghost Hunter's custom rules can use the idle target speed and the air conditioning and compressor state.

## 0.99.6

- The Ghost Hunter explains itself. The page starts with three steps, each watch says how to catch it ("let it idle warm, at lights or in the driveway"), and while watching a **Right now** list shows where each watch stands: "Waiting for coolant temperature above 70 °C (now 58 °C)", "Waiting for vehicle speed above 3 km/h", or "Ready. Battery voltage is 14.6 V, caught if it goes below 11.5 V".
- Every watch checked against a real car. 77 seconds of readings from a healthy E90 325i (N52) set off none of the eight watches, and each one fires when its fault is put into those same readings. These checks now run on every change.

## 0.99.5

- The quick test waits longer for modules behind a gateway. On a real E90 the steering column switches were reported as not answering, although other tools reach them on the same car. Modules that don't answer the car-wide wake-up call were given only 100 ms; they now get 300 ms. A quick test takes a few seconds longer, and "Find other modules" about a minute.

## 0.99.4

Fixes from the first test on a real E90 325i (N52, MSV70 engine computer, D-CAN cable).

- No more false misfires. On a smooth idle, single per-cylinder roughness readings swing widely, on a different cylinder each time. The Ghost Hunter's misfire watch now averages the last 3 seconds before it judges, and the **Cylinder roughness** test compares each cylinder with the average of the others. Before, both could call a healthy cylinder "much rougher". A cylinder that really is rough still stands out.
- "Clear all" says what happened. After clearing, Klemme15 reads the car again and tells you which faults came straight back (their cause is still there) and which modules kept their background entries (many modules don't allow those to be cleared, which is normal).
- Dash messages count as "keeps showing" only across different days. Several quick tests in one sitting all see the same dash, so they no longer fill the health history with "parking brake applied keeps showing".
- Reports count background entries separately from faults ("0 (+9 background)") and say "1 fault", not "1 faults".
- The car's story says "the car's battery" when the clock needed setting, so it can't be confused with the key's battery.

## 0.99.3

- Live data cards stay tidy. When the engine computer doesn't report a value, the card shows a dash with the reason in small print underneath, instead of the reason in large type running out of the card.
- Fault codes on the car drawing no longer print over each other. When two fault locations sit side by side (neighbouring cylinders), their codes are shown together next to the right-hand one. Clicking either dot still shows its own faults.
- Close snapshot button on the snapshot banner, which takes you back to the Garage.

## 0.99.2

- The steering lock counter reset is back (Service > Steering lock: clear the fault counters). On early E90-family cars with a key slot, full counters bring up the red steering wheel and can stop the car starting. Charge the battery, then clear the counters in the key module and the lock. It only clears event counters: it never reads or writes keys or immobiliser data. It was removed by mistake in 0.99.1. The no-start check points to it again. 75 service functions.

## 0.99.1

- Clearer everywhere. Every page, message, report and guide was reviewed for plain, precise wording and checked against what the app really does. The website and README no longer claim more than has been confirmed on a real car.
- Steering lock counter reset removed. It cleared counters inside the key module (CAS), which Klemme15 never writes. The no-start check now explains the steering lock problem and points to a workshop instead. 74 service functions.
- Cable check on Linux now identifies the cable (it couldn't read the USB details before), and picks the K+DCAN cable's port by itself. On macOS an FTDI chip is now reported as "probably", since the port name alone can't prove it. The check no longer blocks the window, and it lets go of the port properly before connecting.
- Interrupted jobs are never forgotten. Advice for a job that was cut off now survives starting another job and restarting Klemme15. A coding write or restore that fails partway is now treated as interrupted, so the advice to restore the backup always shows.
- One conversation on the cable at a time. While a service function, test, coding write or live data runs, the quick test, clearing faults, live values on the car drawing and other jobs wait, so a background read can't disturb a 13-minute bleed.
- Live data on K-line cars no longer loses values when one of the engine computer's "supported values" replies is dropped.
- Cars without a full VIN that give part of it are now told apart even when two cars share the same modules.
- The drain finder flags a low battery only when it's clearly low, since the quick test measures with the ignition on.
- New guides: [the cable](https://github.com/Expos-AI/Klemme15/blob/main/docs/CABLE.md) and [the command line](https://github.com/Expos-AI/Klemme15/blob/main/docs/COMMAND-LINE.md). A bug report form and a pull request template on GitHub.

## 0.99.0

- Cable check before connecting. Press **Check cable** in the Garage (it also runs by itself before every connection). Klemme15 looks at what your computer knows about the cable and tells you, in plain words: whether it's a genuine FTDI chip or shows the known signs of a clone, whether its latency timer is slowing things down ("Your cable latency is set to 16 ms: set it to 1 ms", with exactly where to change it), and whether INPA or another program still has the port. If no module answers, Klemme15 now explains the usual causes, including cheap cables with pins 7 and 8 bridged that can't work on D-CAN cars. Latency can be read on Windows and Linux; macOS doesn't allow it.
- Recovery when a job is cut off. If the cable comes out, the laptop sleeps or Windows restarts in the middle of a service function, a test that switches a part on or a coding write, Klemme15 remembers it, even after a restart, and shows exactly what to do next. Parts Klemme15 switched on (the water pump) are switched off again as soon as you reconnect, and an interrupted coding write points you to the backup taken just before it. While a job runs, and while the Ghost Hunter watches a drive, Klemme15 keeps the computer from going to sleep.
- Share your engine's baseline in one click. On the Analyse page, **Share as a healthy baseline** checks a log of a warm drive (idle and a range of engine speeds past 3,000 rpm), saves only the engine values (no VIN, no date, no location) and opens a form on GitHub. A check there builds your engine's community baseline with the same maths Klemme15 uses and prepares it for the next release. N54, M57, N47 and every other engine can now get one from their owners ([how](https://github.com/Expos-AI/Klemme15/blob/main/docs/BASELINES.md#share-yours)).
- Engine codes with size and fuel. Baselines tell a 2.5 L N52 (N52B25) from a 3.0 L one (N52B30), and diesels (M57D30) from petrol engines.
- Beta testers wanted. Got an E46, E60 or E90-family car and a cable? The [tester guide](https://github.com/Expos-AI/Klemme15/blob/main/docs/BETA.md) says what to try, and the new Beta report form collects what you find.

## 0.23.0

- Battery drain finder. Battery flat after the car sits? Open **Battery going flat?** on the Faults page. Klemme15 lists what the car itself recorded: the engine computer's record of too much current while parked, battery sensor faults, the footwell module switching lights off to save the battery, "Charge the battery" warnings from the dash history, a resting voltage that keeps falling. Type in the parked current your meter shows and it tells you whether that's normal (up to about 50 mA once asleep) and how many days until the car won't start. Then it walks you through the hunt: make the car think it's closed, put the meter in without waking it, wait for it to sleep, and pull fuses one at a time until the current drops. Read-only.
- E46, E39, E53 and E38: health history and saved test results. Many of these engine computers don't report the VIN, so the health history never started. Cars without a full VIN are now told apart by a one-way hash of their engine computer's and cluster's identification, so trends, *Your cars* and test results work on them too.
- Faster live data on K-line cars. Klemme15 now asks the engine computer which values it supports and only reads those, instead of waiting out a timeout for each one it doesn't have.
- On K-line cars connected without BMW files, tests that need BMW's own engine values (VANOS, cylinder roughness, the water pump) now say so up front.

## 0.22.1

- Up-to-date foundations. The app's UI framework moves to Avalonia 11.3 (bug fixes and smoother rendering on all three systems), the optional full-database import uses the latest patched SQLite library, and the serial-port and build tools are updated. No changes to what Klemme15 does.
- Every download again comes with `SHA256SUMS.txt` and a signed build provenance ([how to verify](https://github.com/Expos-AI/Klemme15/blob/main/SECURITY.md#verifying-your-download)).

## 0.22.0

- Verify your download. Every release now comes with `SHA256SUMS.txt` and a signed build provenance: proof, signed through Sigstore, that each zip was built by this repository's GitHub workflow from a specific commit. Check a download with `gh attestation verify <zip> -R Expos-AI/Klemme15`, or compare its SHA-256 with `SHA256SUMS.txt` ([how](https://github.com/Expos-AI/Klemme15/blob/main/SECURITY.md#verifying-your-download)).
- Security fix: the phone dashboard's build tool (esbuild) is updated past a moderate advisory, and the dashboard moves to React 19. The dashboard now needs iOS 14.5 or newer (phones from 2021 on).
- A safer project. CodeQL scans every change, Dependabot watches every dependency, workflows run with read-only permissions unless a job needs more, and `main` only changes through pull requests that pass every check. Contributions need a [Developer Certificate of Origin](https://github.com/Expos-AI/Klemme15/blob/main/CONTRIBUTING.md#sign-off-your-commits-dco) sign-off. A fuller [security policy](https://github.com/Expos-AI/Klemme15/blob/main/SECURITY.md) explains how to report a problem privately.
- The About window now credits Klemme15's creator and lead developer, Kindric Castro.

## 0.21.0

- Ghost Hunter templates: say what you're chasing, not how to measure it. Eight ready-made traps in plain words: *Catch an intermittent misfire*, *a voltage dip*, *a lean condition while driving*, *a lean idle* (vacuum leak hunting), *a rich condition*, *overheating*, *a charging dropout*, *a stall*. Each says when to use it and how to drive for it. Tick one and go, or pick it from **Start from a template** to fill the rule builder and adjust the numbers. The misfire trap watches every cylinder at once and names the rough one; the lean and rich traps watch both banks. Rules now read in words ("Engine speed below 1,000 rpm and Short-term trim, leaner bank above 12 % for 3 s").
- N52 physics model baseline. A first baseline for the N52, worked out from the engine's size and how full its cylinders get, with air mass split into idle / no load and full throttle and wide bands. It's labelled in the app as a model, not measured: it catches big problems, like a lean idle, and will be replaced by real logs from healthy cars ([how it's built](https://github.com/Expos-AI/Klemme15/blob/main/docs/BASELINES.md#the-n52-physics-model)).
- Logs from other tools. The Analyse page now recognises columns like `STFT_Bank1(%)`, `CoolantTemp(C)` and `MAF(kg/h)`, and shows air mass in kg/h as g/s.
- The "Running hot" trap now fires above 112 °C: N52-era engines run up to about 110 °C on purpose to save fuel.

## 0.20.0

- Ghost Hunter: catch the fault that only happens sometimes. Pick what to watch for (a battery voltage dip, running hot, a lean spike, cylinder 3 rough at high rpm, not charging while driving, or a rule you build yourself: any value above or below a number, held for a time, several at once), press Start and drive. Klemme15 reads the engine computer in the background and, the moment it happens, saves a snapshot with the minute before and the minute after. Nothing to tap while driving. Each capture opens like any snapshot, with the live data on the Analyse page, and can be shared. Read-only.
- Known good baselines. The Analyse page can draw a healthy range behind your scatter plot: a shaded band where 80 % of healthy readings fall and a dashed median, lined up by engine speed (never by time, so a drive and a baseline from different days compare fairly). A line says how much of your log sits inside it and where it leaves it ("Your total trim reads above the healthy range around 750 rpm"). Only warm-engine readings count. **Make a baseline from this log** when your car runs well, to compare later drives against or to share. Klemme15 ships only a labelled example for now: real baselines will come from owners' healthy logs, and each one says how many cars it's built from.
- Live values on the car drawing. On the Vehicle page, **Show live values** puts coolant, battery voltage, oil and intake temperature, engine speed and road speed on the top view of the car, each where it happens, turning amber or red when out of range. Values are read in the background and the tiles refresh four times a second, so fast polling doesn't make the app stutter; it stops by itself when you scan, leave the page or start the Ghost Hunter.
- Total fuel trim. Logs with short- and long-term trims get a "Total trim bank 1/2" channel on the Analyse page: what the engine is really correcting.

## 0.19.0

- Snapshots: share your whole car in one file. On the Faults page, **Share snapshot** saves a `.k15` file with every module and part number, every fault with its details, the dash messages and the car's story, health trends, the last minute of live data and your test graphs, plus a note saying what's wrong. Attach it to your E90Post, Reddit or GitHub post: anyone with Klemme15 opens it in the Garage and explores your car read-only, as if they were plugged in, with the live data replaying on the Analyse page. The VIN is removed everywhere, nothing can be written from a snapshot, and files from strangers are checked before anything is shown. `klemme15 scan --snapshot` and `klemme15 open` do the same from the command line. [How it works](https://github.com/Expos-AI/Klemme15/blob/main/docs/SNAPSHOTS.md).
- Diagnostic chains: a mechanic's reasoning, step by step. The new **Vacuum leak hunter** compares your fuel trims at idle and 2,500 rpm, checks the airflow against your engine's size, asks you to lift the oil filler cap, and points to the crankcase vent valve, a vacuum leak, or fuel delivery and the air mass meter. The **Charging system check** measures the battery at rest, then charging at idle and under load, and tells a tired battery from a weak or overcharging alternator. A **Run the chain** button appears under matching faults. Chains are written as data, read-only by design, and anyone can contribute one: [how](https://github.com/Expos-AI/Klemme15/blob/main/docs/CHAINS.md).
- Buying a used BMW? The pre-purchase check (Faults page) compares the mileage the car's modules recorded with the odometer you type in (km or miles), flags safety faults, freshly cleared memories, missing modules, the FRM3 and a weak battery, and saves a buyer's report. Mileage records come with your BMW files (EDIABAS mode).
- Retrofit checker (Coding page): notices a module that was replaced since your last scan, or one your model doesn't usually have, explains what that kind of job needs (LCI tail lights, LED bulbs, a used footwell module or cluster, a different battery, parking sensors) and checks the car afterwards. It never writes the vehicle order, flashes or touches mileage: it tells you which tool does those steps.
- More live values for tests and chains: air mass, load, intake temperature, manifold pressure, throttle and more.

## 0.18.0

- Component tests you can watch. Tests now draw live graphs as they run: requested against actual for VANOS, fuel trims and engine speed, battery voltage while cranking, the pump through the 12-minute bleed.
- Water pump health test. The electric water pump (N51-N55) is a known wear part that fails without warning. With a warm engine, Klemme15 graphs the speed the engine computer asks for against what the pump actually does and tells you whether it keeps up. Read-only, works with the plain cable.
- Water pump sweep (experimental). With your BMW files, Klemme15 runs the pump at 30, 60 and 90 % (engine off) and graphs each step. Marked "drives a part"; the pump is always switched off at the end or when you press Stop.
- Results become trends. Every test result is saved with the car's health history. When a part tests worse than it did before, the Faults page says so, and reports carry it too.
- Health in reports. The Markdown and HTML reports and the forum post now include "Health over time".
- How to check it. Faults now offer multimeter checks next to the troubleshooting steps: connectors, voltage-drop tests on grounds, the VANOS solenoid swap, the coil swap, the water pump's power, oxygen sensor heaters, wheel speed sensors, the sensors behind the mirror. In our own words with sources, using methods that don't need BMW pin-outs. Share your own with the new "Share a check or pin note" form.
- Security: patched SQLite. The optional full-database download now uses SQLite 3.53.3 (SQLitePCLRaw 2.1.12), fixing CVE-2025-6965 in the bundled SQLite.
- Coding map library. The Coding page lists every coding map Klemme15 knows, where it came from and whether it fits your car. One click fetches the latest community maps between releases; maps someone sends you can be imported. Maps for modules Klemme15 never codes (key, engine, brakes, airbag) are refused.

## 0.17.0

- Health over time. Every quick test of a real car now leaves a small snapshot on your computer (battery voltage, charging, fuel trims, faults, dash messages). The Faults page compares them and tells you what's drifting *before* it becomes a fault: a battery that rests a little lower each week, charging voltage out of range, long-term fuel trims creeping lean (the early sign of a vacuum leak), a fault that keeps coming back after you clear it, and what's new since last time. Open the demo car to see it with a made-up two-month history.
- Your cars. The Garage page lists every car you've scanned on this computer: last scan, mileage, battery, faults to fix and the most important trend. One click selects its model. Run a few cars? This is your fleet view, with no account and no cloud.
- Private by design. The history holds no VIN (cars are told apart by a one-way hash), never leaves your computer, and each car can be forgotten with one click. See the [privacy policy](https://github.com/Expos-AI/Klemme15/blob/main/PRIVACY.md).

## 0.16.0

- Your car's story. The instrument cluster quietly remembers the last few dozen dash warnings it showed, with the mileage of each. Klemme15 now reads that memory and tells it as a timeline on the Faults page (and in reports): *"221,616 – 221,648 km: Flat tyre. The cluster warned 12 times as the tyre lost pressure."* It groups warnings by moment and recognises the patterns: many unrelated systems complaining at the same instant is a battery voltage dip, not five faults; a tyre warning repeating over a few kilometres is one puncture; "set the clock" means the battery had been disconnected.
- Battery registration confirmed on a real car (MSV70 / N52, E90 325i). The Service page now shows which real cars a function has been confirmed on.
- Battery protection. The header shows the battery voltage once it's been measured. Below 12.4 V with the engine off, the Vehicle page warns that a connected tool keeps the car awake (10-20 A), and disconnecting reminds you to switch the ignition off.
- Modules that keep their Shadow / Info memory (some footwell modules, junction boxes, cruise control) are no longer reported as failing to clear; their fault memory is still cleared.
- Better English for a few BMW texts (cornering light, overvoltage fault).

## 0.15.0

- Quick codes set themselves up. The Coding page has a checklist that gets a module to one-click coding. Klemme15 finds your NCS Expert install and its latest reading of the module by itself, so verifying is one button.
- Teach Klemme15 from another coding tool. Using BimmerCode or similar? Read the module, change one option with your tool, read again: Klemme15 learns exactly which bits that option is on your module and can then do it itself, offline, with backup, read-back and auto-restore. It refuses unclear readings (nothing changed, too much changed, outside the coding).
- Share this map: one click opens a pre-filled GitHub issue so everyone with the same module gets quick codes with no setup. Maps hold only part number, coding index and option bits.
- A step-by-step [quick codes guide](https://github.com/Expos-AI/Klemme15/blob/main/docs/QUICK-CODES.md), and a link to BMW's official aftersales portal for workshops that want BMW's own software.

## 0.14.0

- Every dash message decoded. 396 Check Control IDs (1 to 999) in our own words, each with what it means, what to do, how serious it is and which module usually raises it. Meanings that BMW's own numbering confirms are marked high confidence; where public lists got it wrong (123 and 133 are the *left* rear light), BMW's numbering is used.
- No fault code left blank. A BMW code that no source describes still gets a meaning from its number range and module (codes 0xC000-0xEFFF are almost always communication faults), plus what to do next.
- Clear everything, like ISTA. Clearing a module now also empties its Shadow / Info memory. Info memory is read from every D-CAN module. New: `klemme15 clear --all`.
- One-click LED preset on the Coding page: every bulb warning off (indicators, brake, plate, parking/angel eyes, fog) in one write, with one backup, a full read-back and automatic restore. Also a cluster extras preset. Like single options, presets unlock only when Klemme15 knows exactly where the settings live in your module (your verified NCS data, or a community-verified map); it never guesses coding bits.
- Layout fixes: the navigation rail shows icons only on shorter windows so every page fits, and long text wraps instead of being cut off. Every release is now checked for clipped or overlapping text at 1440x900 and 1280x720.

## 0.13.2

- Dash messages confirmed on a real E90. The cluster's message list and history and the key module's info memory now decode as seen on a real car. Four more messages added: brake and stability control failed (42), right reversing light out (115), parking brake applied (308), hill start assist off (354).
- Vehicle page: dash message rows no longer overlap when the history shows mileage, and a long list scrolls instead of pushing the faults off screen.

## 0.13.1

- Faster-feeling startup. The splash screen now does real setup work while it shows: it loads the vehicle database, finds your EDIABAS/INPA/ISTA files, loads official fault texts and checks cable ports, with each step on the progress bar. The Garage page opens ready instead of showing "Looking for..." first.
- The splash lasts only as long as that work plus a short intro (about a second), with no added waiting, so the skip-on-click has been removed. It shows the version and "Not affiliated with BMW AG".

## 0.13.0

- Dash messages (Check Control). The quick test now asks the instrument cluster which warning messages it is showing (key battery low, bulb out, washer fluid, brake pads...) and its recent message history, so you can see **why the warning triangle is lit even when no module has a fault code**. Shown red or yellow like the dash, with what each means and what to do. 61 common messages written in our own words with sources; BMW's own wording is shown alongside when you have your BMW files. Unknown messages still appear by number.
- Shadow / Info memory, clearly labelled. Native mode now also reads the info memory of the key module (CAS) and the engine computer. These background entries are labelled "Shadow / Info memory" everywhere and never count as faults.
- Reports (HTML, Markdown, forum post) and `klemme15 scan` include both. Demo cars show a "key battery low" message.
- Note: the cluster's message-history format is not yet confirmed on a real car; a scan with the traffic log saved helps.

## 0.12.3

- A startup splash screen tied to the app's real loading progress.

## 0.12.2

- Install via winget or Scoop (`winget install Expos-AI.Klemme15`, or `scoop bucket add klemme15 https://github.com/Expos-AI/Klemme15; scoop install klemme15`), which skips the Windows SmartScreen prompt. Direct `.zip` downloads still work. The install recipes now update themselves on every release.

## 0.12.1

- An **About** dialog (version, what Klemme15 is, links, licence) and small footer buttons in the sidebar for About, support, the privacy policy and a donation link.
- A written **privacy policy** (PRIVACY.md): everything stays on your computer; nothing is sent anywhere unless you ask.

## 0.12.0

- No-start triage. "Why won't it start?" (Tests page) now reads the start-chain modules' fault memories (engine, key, steering lock) along with battery voltage and whether the engine cranked, and routes the result to a cause: battery, starter, steering lock, a crank/cam sensor, fuel, ignition, or a genuine immobiliser fault that belongs at a locksmith or dealer. It never touches keys or the immobiliser.
- Contribute and share coding maps. After verifying a module against NCS Expert, export its map (part number, coding index and each toggle's bit-operations, in our own numbers) and open a pull request. Once a map is shipped, an owner with the same module can use its comfort toggles with no NCS data — still with a backup, read-back and automatic restore. The shared database (db/coding-verified.json) starts empty and grows as real cars are verified.

## 0.11.1

- Analyse page (datalogging). Load a CSV datalog (recorded by Klemme15 or any tool) and scatter one channel against another, see a value averaged over a tuning-style RPM/load map, and play the log back with a scrubber while every channel reads out in step. The Live page's recording opens straight in it with the new "Analyse" button.

## 0.11.0

- Coding (experimental). Back up any comfort module's coding with no BMW data, compare it later to see exactly what any tool changed, and restore it in one click, with every block read back. With your own NCS Expert data you can see every setting by name and switch popular options: LED bulb-check off (indicators, brake, plate, parking, fog), digital speed, instant consumption, dial lighting, mirror fold, windows that keep closing when a door opens, wiper finish. Writing unlocks only after Klemme15 decodes your module exactly as NCS Expert does. It backs up first, changes only those bits, re-checks every setting and puts the original back if anything is off. The key module (CAS), engine and safety modules are never coded. See docs/CODING.md.
- FRM3 protection. The Vehicle page tells you which footwell module you have, from its part number: FRM1, FRM2, or the fragile FRM3. A fragile or unidentified FRM is only coded or put through service functions at 13.0 V (a charger), and its faults are only cleared at 12.5 V. A low battery now warns before you clear faults or code on cars with an FRM.
- Valvetronic end-stop learning without BMW files (N52, MSV70/MSV80).
- Cooling system bleed assistant (Tests page) for engines with an electric water pump. It walks you through BMW's 12-minute routine (engine off, pedal to the floor) and watches the pump run.
- Phone dashboard for headless mode. Open `klemme15 serve` on your phone for gauges, live tiles with sparklines, warnings and the engine's faults.
- How-to guides with sources (Tests page): where every module is on an E90, fuses and the B+ cable, a parasitic battery drain test, connector notes for common jobs, the trunk lid harness, and the FRM3 problem.
- The E60 family's 0x72 module is now correctly named the body module (KBM), not a footwell module.

## 0.10.3

Practical advice for codes that are usually harmless. The junction box relay code A731 (common after an aftermarket radio install or a flat battery), the odometer backup mismatch 9315 and the "power supply interrupted" A738 now say when to ignore them and when to look further (including how to do a parasitic draw test), and are no longer listed as "fix now". DSC 5E40 on E90-family cars explains the steering angle calibration that usually clears it.

## 0.10.2

*Second real-car test.*

Engine readings confirmed working without BMW files (372 values read on a 2006 325i). "Read all" now reads 20 values per request: seconds instead of over a minute. Units are readable (°C, ° crank, mg/stroke, rpm). Live data pauses when you leave its page (unless recording), so the quick test runs at full speed: the module broadcast now works on the E90, so absent modules are skipped in 0.1 s.

**Fixed after the first real-car test (2006 E90 325i):**
- Module identification is decoded: part number, hardware and coding index and production date for every D-CAN module (the engine computer's part number now pins down its exact version, e.g. MSV70).
- Engine readings without BMW files now work: the engine computer refused the request Klemme15 used, so values are read the way BMW's own tools do (a temporary measurement record). This also fixes the VANOS and cylinder roughness tests.
- Battery voltage is read from BMW's own measurement when the engine computer ignores the standard OBD request; live data no longer stalls on values the car never answers.
- Live data CSV: columns could shift when values were ticked after starting; every row now lines up with its header.
- The cruise control module (LDM, 0x1C) is in the E90 list; the junction box and footwell module try the E90 versions first; the quick test is faster.
- Model data checked against published sources: the North American 325i/325xi have the 3.0 L N52, plus corrections to years and body styles across families.

## 0.10.0

- More cars: 1 Series E8x, 5/6 Series E60/E61/E63/E64 (2007 on), X5 E70 / X6 E71, Z4 E89, 5 Series E39, X5 E53, 7 Series E38, each with demo cars. Built from BMW's module data, not yet confirmed on real cars: please report.
- Guided tests with a verdict (Tests page): fuel trims at idle and 2,500 rpm, VANOS target vs actual, cylinder roughness, and "Why won't it start?" (read-only).
- Faults sorted into fix now / worth checking / background (info and shadow memory).
- Restart a frozen module (iDrive, Bluetooth, amplifier and more) without disconnecting the battery.
- 12.5 V floor for every write, and a warning before writing to footwell modules known to corrupt.
- Copy for a forum post, with the VIN removed.
- Wi-Fi/network cables (RFC 2217 or raw TCP) and **headless mode** with HTTP/JSON and MQTT for a Raspberry Pi.
- Steering lock counter reset for early E90s with a key slot (counters only, never keys or immobiliser codes), and a **3-stage intake manifold check** for N52 retrofits. Confirmed on a real E90 over D-CAN; most other models are tested against the built-in demo cars. Please report results from your car: see CONTRIBUTING.md.

**Official BMW meanings for every code:** in the Garage, download the optional bmw-unified-db fault database (13 MB, third-party) or point Klemme15 at your own ISTA/INPA files. See docs/FAULT-DATA.md.

**Service functions (experimental): 75 of them.** Service reminder reset (oil, brakes, brake fluid, microfilter, spark plugs, vehicle check; E46 oil and inspection), battery registration, engine adaptation reset, Valvetronic and DISA learning, cylinder cut-out test, fuel tank leak test, secondary air, oxygen sensor and catalyst checks, VANOS flush, component tests (fan, fuel pump, thermostat, water pump, secondary air pump, throttle, DISA, purge valve), diesel service (particulate filter, glow plugs, EGR and swirl flaps, injector codes, cylinder balance, cooling bleed), DSC (steering angle and sensor calibration, ABS bleeding, flat tyre reset, wheel speed sensor test), gearbox (adaptation reset, SMG learning and bleeding, xDrive transfer case), body (windows, sunroof, climate flaps, rain sensor, parking sensors, gauge test). Klemme15 checks the car, asks you to confirm each requirement, runs BMW's own procedure for your module version and always switches tested parts off again. None has been confirmed on a real car yet, so they only run with experimental functions switched on. Battery registration also works without BMW files; the others need "Use my own BMW files". Full list: docs/SERVICE-FUNCTIONS.md. Please report how it went.

**Readings without ISTA:** in the Garage press "Add engine readings" (one-time ~130 MB download, keeps a few MB). The Readings page then shows hundreds of engine values for every E90-family petrol and diesel engine, read by Klemme15 itself: no ISTA, no BMW files, any Windows 10/11, Mac or Linux computer. Not yet confirmed on a real car: please test and send your traffic log.

**Readings with your BMW files:** with "Use my own BMW files" ticked, every module's status values come from BMW's own scripts (ISTA/INPA/EDIABAS).

**Troubleshooting guides:** press Troubleshoot under a fault for step-by-step checks (mixture, misfires, VANOS/Valvetronic, cooling, fuel pressure, boost, charging, bus faults, wheel speed, steering angle and lock, O2 heaters, secondary air, airbags), with shortcuts to the readings that confirm each step.


macOS: the app is unsigned, so right-click > Open the first time. Linux: chmod +x Klemme15, and add yourself to the dialout group for serial access.
