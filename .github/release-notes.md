This is a beta. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.91:**
- 5 and 6 Series cars built before March 2007 (E60, E61, E63, E64) can be read without BMW files. Choose "E60 (2003–2/2007)" in the Garage, with the cable's switch on K-line. Klemme15 only reads these cars for now: no coding or service functions. It hasn't been tried on one with Klemme15 yet; the connection follows what other open-source projects recorded on a 2005 and a 2007 E61. Thanks to Denver ([daodevinc](https://github.com/daodevinc)) for asking and offering to test ([#53](https://github.com/Expos-AI/Klemme15/issues/53)).
- E46 and other K-line cars: when everything but the engine answers, the quick test now says why that can be. The engine uses pin 7 of the plug and most other modules pin 8, so the cable's other switch position may reach it.
- On the same cars the quick test asks the engine before the slow OBD-II wake-up instead of right after it, and asks again at the end if it stayed silent. An engine computer that only answers OBD-II is now listed too.
- Thanks to [Tommyf](https://github.com/Tommyf), whose 2005 330i was the first car to confirm that the MK60 brake computer is read ([#52](https://github.com/Expos-AI/Klemme15/issues/52)).

**First start:** unzip and run Klemme15 (Klemme15.exe on Windows). Windows and macOS ask once whether you trust it ([what to click](https://github.com/Expos-AI/Klemme15#the-first-time-you-open-it)). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
