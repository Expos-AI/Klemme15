This is a beta. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.86:**
- The first reading map from a real car: coolant temperature and engine speed from the engine computer of an E91 318i (MEV9N46L), without BMW files. Thanks to [idearis](https://github.com/idearis), who recorded two cold starts and worked out the values ([#41](https://github.com/Expos-AI/Klemme15/issues/41), [what they found](https://github.com/Expos-AI/Klemme15/blob/main/docs/READING-MAPS.md#found-so-far)). Oil temperature and oil level haven't been found yet.
- Fixed: `klemme15 mapped` never used a map written for one version of a module. It does now when the module itself settles which version it is; otherwise it refuses the map rather than show wrong values.
- Confirmed on that car: `klemme15 explore` now gets every answer. Before 0.99.75 about a quarter went missing.

**First start:** unzip and run Klemme15 (Klemme15.exe on Windows). Windows and macOS ask once whether you trust it ([what to click](https://github.com/Expos-AI/Klemme15#the-first-time-you-open-it)). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
