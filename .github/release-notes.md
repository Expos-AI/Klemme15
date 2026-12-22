Beta candidate. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.72:**
- Klemme15 can now help find where a D-CAN module keeps a value, without anyone's BMW files. `klemme15 explore --module DME --port COM3` reads every local identifier the module answers while you let the engine warm up, then lists the bytes that rose with the coolant temperature or followed the engine speed, with a likely scale for each. It only sends read requests. What it finds are candidates to confirm on the car and then share as a community reading map; it's how the oil temperature and oil level on the MEV9.2 in #41 can be found. Pending field validation: it hasn't been run on a real car yet, and some engine computers may not answer this kind of read at all, which it tells you.

**Downloads:** unzip and run Klemme15 (Klemme15.exe on Windows). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
