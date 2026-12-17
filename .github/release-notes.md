Beta candidate. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.58:**
- A module that answers but whose fault memory Klemme15 can't read is no longer shown as having no faults. On K-line cars like the E46, every module except the engine needs BMW files (EDIABAS mode) for its faults; those modules used to turn green with "Answered, no faults stored", even an airbag module with its warning light on. They're now grey on the car drawing, the quick test and the Faults page say how many weren't read, and reports mark them "Answered, faults not read". Thanks to the E46 owner who spotted it (#40).
- On a Mac, K-line cars (E46 and older) couldn't read the engine's faults or live data: macOS's serial support in .NET refuses the 10,400 baud that generic OBD-II uses, and Klemme15 showed it as "couldn't read the module's answer". Klemme15 now sets that speed with macOS's own call, the way other Mac serial tools do, and if a Mac still refuses it, says so in plain words. This still needs confirming with a cable on a Mac.
- A module that answers but whose faults can't be read is shown grey with the reason. It used to be drawn yellow, the colour of stored faults, which made the E46's engine look like it had a fault.

**Downloads:** unzip and run Klemme15 (Klemme15.exe on Windows). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
