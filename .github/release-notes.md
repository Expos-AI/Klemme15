Beta candidate. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.52:**
- ELM327 adapters without BMW files. On D-CAN cars, a Bluetooth or USB ELM327 now works with Klemme15's own connection too: tick **It's an ELM327 adapter** in the Garage (or `--elm327`). Faults, live data and tests, no BMW files needed. It's slower than a K+DCAN cable (the quick test asks modules one by one) and new, so please report how it goes with your adapter ([how](https://github.com/Expos-AI/Klemme15/blob/main/docs/CABLE.md#elm327-adapters)).

**Downloads:** unzip and run Klemme15 (Klemme15.exe on Windows). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
