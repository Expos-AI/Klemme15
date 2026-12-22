Beta candidate. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.71:**
- Klemme15 now uses the variant index a module gives when it identifies itself, the number BMW's own tools use to pick which version of a module they're talking to. With the optional fault database, that settles the exact version where the part number alone can't: the E91 318i in #41 is now recognised as an MEV9N46L for certain, not just as "an MEV9". It also makes fault texts and readings more exact on other modules. Use Update fault database in the Garage once to pick up the change.
- Updates to the app's UI library (Avalonia 11.3.24) and the phone dashboard's build tools.

**Downloads:** unzip and run Klemme15 (Klemme15.exe on Windows). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
