Beta candidate. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.58:**
- A module that answers but whose fault memory Klemme15 can't read is no longer shown as having no faults. On K-line cars like the E46, every module except the engine needs BMW files (EDIABAS mode) for its faults; those modules used to turn green with "Answered, no faults stored", even an airbag module with its warning light on. They're now grey on the car drawing, the quick test and the Faults page say how many weren't read, and reports mark them "Answered, faults not read". Thanks to the E46 owner who spotted it (#40).

**Downloads:** unzip and run Klemme15 (Klemme15.exe on Windows). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
