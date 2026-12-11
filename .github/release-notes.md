Beta candidate. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.47:**
- The vacuum leak hunter now checks both banks. A six-cylinder with a leak on bank 2 (cylinders 4 to 6) used to get "No vacuum leak found right now", because the verdicts only looked at bank 1. Each verdict now has a bank 2 version, and the all-clear needs every bank that was read to be healthy. Thanks to siriusdiekatze for finding this ([#33](https://github.com/Expos-AI/Klemme15/issues/33)).
- The fuel trim test calls a big vacuum leak a leak. Lean at idle and much better at 2,500 rpm, but still a little lean there (+20 % and +11 %, say), came out as "slightly off". It now points to unmetered air, as it should.

**Downloads:** unzip and run Klemme15 (Klemme15.exe on Windows). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
