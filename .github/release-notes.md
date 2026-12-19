Beta candidate. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.64:**
- Active or stored on every module: after you clear faults, Klemme15 reads the fault memory again straight away, and each fault that comes right back is marked "Active now: it came straight back after clearing". Its cause is still there. A fault that doesn't come back may still return while driving, because some are only checked with the engine running or the car moving. This works on any car, including E46-era modules whose fault memory doesn't say on its own whether a fault is active. Asked for in #40.
- Normal values next to live data, where a published source gives one. Coolant temperature on the M52TU (E46 and E39 six-cylinders from 1998 to 2000) shows the 103 to 113 °C a warm engine holds, from BMW's MS42 training document, and battery voltage on every car shows what a rested, charged battery reads, from BMW's battery training document. Hover the line for the source. Idle speed, ignition timing and oil temperature get no range, because BMW hasn't published one for that engine and Klemme15 doesn't guess. Asked for in #40.

**Downloads:** unzip and run Klemme15 (Klemme15.exe on Windows). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
