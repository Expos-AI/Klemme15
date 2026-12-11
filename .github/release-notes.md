Beta candidate. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.53:**
- Security fixes from a full review of the project. The headless dashboard (`klemme15 serve`) no longer lets web pages from other sites read your car's values and faults; start it with `--cors` if you really want that. It asks the car for faults at most every 10 seconds however often it's asked, sends headers that stop it being framed or misread by a browser, and escapes value names properly. The MQTT password can come from the `KLEMME15_MQTT_PASS` environment variable, so it doesn't show in the process list.
- Snapshots now remove a VIN that appears as raw bytes in the traffic log even when the car's own VIN wasn't read (an E46 module's answer, for example).
- A check on every push now fails if a personal email address appears in any file.

**Downloads:** unzip and run Klemme15 (Klemme15.exe on Windows). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
