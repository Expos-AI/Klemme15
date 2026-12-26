This is a beta. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.85:**
- The phone dashboard (`klemme15 serve`) speaks German, Bulgarian and Russian: its pages, warnings, value names and fault descriptions. It uses the language `serve` runs in, so on a Raspberry Pi add `--language de` (or `bg`, `ru`). Bulgarian and Russian are in beta, as in the app.
- The dashboard's coolant warning uses °F if you chose that.
- The names in its JSON are unchanged, so Grafana and Home Assistant setups keep working. Translated labels are extra fields.

**First start:** unzip and run Klemme15 (Klemme15.exe on Windows). Windows and macOS ask once whether you trust it ([what to click](https://github.com/Expos-AI/Klemme15#the-first-time-you-open-it)). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
