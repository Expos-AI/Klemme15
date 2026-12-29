This is a beta. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.90:**
- E46s with the later engine computer (MS45, for example in a 2005 330i) or the later brake computer (Teves MK60, from about 9/2000): the quick test now asks them in the format they understand and lists their own fault codes. Before, both stayed silent and looked as if they weren't there.
- The same second try is made for the engine computer on the E39, E53, E83 and E85/E86, and for the brake computer on the E85/E86.
- This was checked against answers recorded from a real E46 with both modules, but nobody has run this version on a car yet. BMW's text for these codes comes from the fault database you can download on the Garage page. If you have one of these cars, [tell us how it went](https://github.com/Expos-AI/Klemme15/issues).
- Thanks to [Tommyf](https://github.com/Tommyf), whose report and snapshot showed which modules were missing ([#52](https://github.com/Expos-AI/Klemme15/issues/52)).

**First start:** unzip and run Klemme15 (Klemme15.exe on Windows). Windows and macOS ask once whether you trust it ([what to click](https://github.com/Expos-AI/Klemme15#the-first-time-you-open-it)). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
