This is a beta. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.83:**
- The command-line tool speaks German, Bulgarian and Russian too: its help, messages, questions and results. It follows your computer's language. `--language en` (or `de`, `bg`, `ru`) chooses another one, and so does the `KLEMME15_LANGUAGE` environment variable. Bulgarian and Russian are in beta, as in the app.
- Commands, options, exit codes and the names inside CSV and JSON files are the same in every language, so scripts keep working. A script that reads the tool's messages should pass `--language en`.
- You can answer questions with j, ja, д or да as well as y or yes. Clearing faults still asks you to type YES in every language.
- Fixed: on the Service page, a passed "Ignition on" or "Engine off" check was in English whatever language you use.

**First start:** unzip and run Klemme15 (Klemme15.exe on Windows). Windows and macOS ask once whether you trust it ([what to click](https://github.com/Expos-AI/Klemme15#the-first-time-you-open-it)). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
