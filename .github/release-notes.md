This is a beta. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.87:**
- Values from reading maps show up on the Readings page by themselves. If your engine computer is one that has a map, connect and open Readings: no BMW files and no command line. The first one is the MEV9N46L (coolant temperature and engine speed). Klemme15 has to be sure which engine computer you have, so download the free fault database in the Garage first. Each value says which car it was worked out on and stays experimental until a second owner confirms it, and you can add it to Live data.
- **Record for a new map**, on the Readings page of D-CAN cars: Klemme15 records what your engine computer answers while a cold engine warms up for 15 minutes, so its values can be found and mapped for everyone who has the same one. It only sends read requests, keeps recording when you open another page, and writes a safety copy every minute. You save the file, or share it on GitHub yourself. An answer that spells out the VIN is left out.
- `klemme15 mapped` uses the maps that come with Klemme15 when you don't give it a file, and `klemme15 readings` lists their values too.
- `klemme15 explore` keeps what it recorded when the cable comes off, and the first line of its file now says which engine computer it's from.
- Nobody has tried the new page on a real car yet. If you do, [tell us how it went](https://github.com/Expos-AI/Klemme15/issues). Thanks to [idearis](https://github.com/idearis), whose recordings showed that this works ([#41](https://github.com/Expos-AI/Klemme15/issues/41)).

**First start:** unzip and run Klemme15 (Klemme15.exe on Windows). Windows and macOS ask once whether you trust it ([what to click](https://github.com/Expos-AI/Klemme15#the-first-time-you-open-it)). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
