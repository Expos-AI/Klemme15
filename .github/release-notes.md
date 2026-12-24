This is a beta. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.80:**
- Update Klemme15 with one click on Windows and Linux. When a newer version is out, press **Update now**: Klemme15 downloads it from GitHub, checks it against the checksum published with the release, and asks you to restart. The new version then takes the old one's place in the same folder. Your settings, cars and history are kept, and so is anything else you put in that folder.
- Nothing is downloaded until you press it. If a car is connected, Klemme15 asks before it restarts, and it won't restart while a job is running. If a file can't be replaced, you keep the version you had.
- Download still opens your browser, for those who like to check and unzip it themselves. That's also how updates work for now on a Mac and in a folder Klemme15 can't write to. With Scoop, run `scoop update klemme15`.
- This version still has to be downloaded the old way. The button works from the next one on. Thanks to [danihristov06](https://github.com/danihristov06) for the idea ([#49](https://github.com/Expos-AI/Klemme15/issues/49)).

**First start:** unzip and run Klemme15 (Klemme15.exe on Windows). Windows and macOS ask once whether you trust it ([what to click](https://github.com/Expos-AI/Klemme15#the-first-time-you-open-it)). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
