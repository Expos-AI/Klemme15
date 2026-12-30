This is a beta. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.92:**
- Privacy fix: the traffic log in a snapshot, or saved on the Log page, could still hold the VIN on E46-era cars, because the engine computer sends it in several short messages. All of it is now removed. If you shared a traffic log from one of these cars before, check it and take it down if you mind.
- E46 and other K-line cars: live data no longer warns that the car isn't answering while the engine computer is still waking up, which takes about six seconds. An engine computer that misses one wake-up is tried again.
- On the same cars the quick test starts about five seconds sooner. The battery is now read at the end, when the engine computer is already awake; before, that check was cut off halfway.
- Your own BMW files: you can choose the main ISTA, INPA or EDIABAS folder, and Klemme15 finds the Ecu folder inside it. Before, it said nothing and used none of the files.
- The traffic log now shows when the slow wake-up was sent and whether the engine answered.
- Thanks to [Tommyf](https://github.com/Tommyf), whose 2005 330i is the first car to confirm that the MS45 engine computer is found ([#52](https://github.com/Expos-AI/Klemme15/issues/52)), and to Denver ([daodevinc](https://github.com/daodevinc)), whose 2004 520i was read in EDIABAS mode and who found the folder problem ([#53](https://github.com/Expos-AI/Klemme15/issues/53)).

**First start:** unzip and run Klemme15 (Klemme15.exe on Windows). Windows and macOS ask once whether you trust it ([what to click](https://github.com/Expos-AI/Klemme15#the-first-time-you-open-it)). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
