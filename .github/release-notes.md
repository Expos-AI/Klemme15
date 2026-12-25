This is a beta. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.82:**
- Fixed: small fuel trims could be read far too big. On MSV70, MSV80, MSD80, MSD85, MEV17 and ME17 engine computers, a harmless +1.2 % could show as +20 %, but only when the car didn't answer with the standard OBD-II fuel trims. If a test or your health history showed an odd fuel trim, run it again before you act on it.
- Every guided test now checks whether its readings can be real. If they can't, it says so, asks you to report it, and doesn't name a part.
- Every guided test says whether it has been confirmed on a real car with your engine computer. So far that's the fuel trim test on a 2006 325i. For the others, check another way before you buy a part.
- On the MSD85 engine computer, BMW's own table contradicts itself about which cylinder is 4 and which is 7. The roughness and idle tests now name both and tell you to check both, instead of picking one.
- The roughness test ignores cylinders your engine doesn't have, and covers all ten on a V10.
- On MEVD17 engine computers, the VANOS test compares the actual camshaft angles with the matching targets. Nobody has confirmed it on a car yet, so a report helps.

**First start:** unzip and run Klemme15 (Klemme15.exe on Windows). Windows and macOS ask once whether you trust it ([what to click](https://github.com/Expos-AI/Klemme15#the-first-time-you-open-it)). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
