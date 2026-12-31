This is a beta. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.97:**
- Engine live data and the fuel trim test now work on a real early E60, a 2004 520i with the MS45 engine computer, without BMW files. The engine speed and coolant temperature behaved as they should, and the test read both banks through to a result. Clearing faults on these cars is still to be tried.
- A live value your engine computer doesn't have now leaves the list once the car has said so. Before, one such as "Control module voltage" stayed there empty.
- More of BMW's German fault texts show in English, such as the battery sensor, side lights, extra turn signals and window faults on an early E60.
- Thanks to Denver ([daodevinc](https://github.com/daodevinc)) for the recordings and screenshots ([#53](https://github.com/Expos-AI/Klemme15/issues/53)).

**First start:** unzip and run Klemme15 (Klemme15.exe on Windows). Windows and macOS ask once whether you trust it ([what to click](https://github.com/Expos-AI/Klemme15#the-first-time-you-open-it)). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
