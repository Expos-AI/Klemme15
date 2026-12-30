This is a beta. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.93:**
- 5 and 6 Series cars built before March 2007 (E60, E61, E63, E64): the quick test without BMW files is now confirmed on a real car, a 2004 E60 520i. It found the same 14 modules and the same faults as BMW's own files did in EDIABAS mode, and took 15 seconds instead of two and a half minutes. It also read the dash messages, which EDIABAS mode couldn't on that car. One background entry from the steering column module only shows in EDIABAS mode.
- Privacy fix: the traffic log in a snapshot, or saved on the Log page, could still hold the last seven characters of the VIN when they are one letter and six digits. They are now removed, in reports and forum posts too. If you shared a traffic log before, check it and take it down if you mind.
- Thanks to Denver ([daodevinc](https://github.com/daodevinc)) for running both tests ([#53](https://github.com/Expos-AI/Klemme15/issues/53)).

**First start:** unzip and run Klemme15 (Klemme15.exe on Windows). Windows and macOS ask once whether you trust it ([what to click](https://github.com/Expos-AI/Klemme15#the-first-time-you-open-it)). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
