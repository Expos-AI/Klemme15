Beta candidate. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.50:**
- Bluetooth and USB ELM327 adapters in EDIABAS mode, on D-CAN cars. Tick **The port is an ELM327 adapter** in the Garage (or `--elm327` on the command line). It's slower than a K+DCAN cable and new, so please report how it goes with your adapter ([how](https://github.com/Expos-AI/Klemme15/blob/main/docs/CABLE.md#elm327-adapters)). K-line cars still need a cable.
- When the car stops answering during live data (a loose plug, the ignition off, a failing cable), Klemme15 now says so after about four seconds instead of looking frozen, and clears the note as soon as values come back. A lost connection to the cable says what to check.
- Thanks to BigKuma on Bimmerforums, whose write-up of a failing cable led to both.

**Downloads:** unzip and run Klemme15 (Klemme15.exe on Windows). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
