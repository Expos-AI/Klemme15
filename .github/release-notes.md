This is a beta. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.81:**
- Fixed: on an N54 or N43 with the MSD80 engine computer, and on an N45, the VANOS test compared the exhaust camshaft with the intake camshaft's target. It could say the exhaust VANOS was far off when it wasn't, so if you got that result, run the test again before you buy parts. Engine readings you've already downloaded are corrected too, with nothing to download again. Thanks to [gitickle](https://github.com/gitickle) for tracking it down on a 135i ([#50](https://github.com/Expos-AI/Klemme15/issues/50)).
- If target and actual are further apart than any VANOS can move, the test now says the readings don't fit together instead of naming a part.
- Under readings and live data, the exhaust camshaft's target now shows the right value on those engine computers. The intake one is listed separately, as STAT_0x581B_WERT.

**First start:** unzip and run Klemme15 (Klemme15.exe on Windows). Windows and macOS ask once whether you trust it ([what to click](https://github.com/Expos-AI/Klemme15#the-first-time-you-open-it)). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
