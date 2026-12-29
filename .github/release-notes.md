This is a beta. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.88:**
- Fixed: teaching Klemme15 a coding option from another tool didn't work in the app. The first reading was thrown away as soon as it finished, so **Read after** never became available. The first reading is now also kept while you disconnect, change the option with the other tool and connect again.
- Fixed: **Find other modules** stayed on "Asking other addresses: 194 of 194" and never showed what it found. The same fix covers other pages where the last progress message could replace a result.
- After you save a live data recording, **Analyse** still opens it. Before, you had to find the file again.
- The first two bugs turned up while recording video tutorials with the demo cars, where every button is really pressed. Teaching an option hasn't been tried on a real car with this fix yet. If you do, [tell us how it went](https://github.com/Expos-AI/Klemme15/issues).

**First start:** unzip and run Klemme15 (Klemme15.exe on Windows). Windows and macOS ask once whether you trust it ([what to click](https://github.com/Expos-AI/Klemme15#the-first-time-you-open-it)). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
