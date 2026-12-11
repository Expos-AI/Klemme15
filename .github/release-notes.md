Beta candidate. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.52:**
- ELM327 adapters without BMW files. On D-CAN cars, a Bluetooth or USB ELM327 now works with Klemme15's own connection too: tick **It's an ELM327 adapter** in the Garage (or `--elm327`). Faults, live data and tests, no BMW files needed. It's slower than a K+DCAN cable (the quick test asks modules one by one) and new, so please report how it goes with your adapter ([how](https://github.com/Expos-AI/Klemme15/blob/main/docs/CABLE.md#elm327-adapters)).
- E46, E39 and E53 body modules: the quick test now reads each module's fault memory even though Klemme15 can't decode it yet, and says so plainly. The answer lands in the traffic log, so an owner who shares a snapshot (with the traffic log ticked) and says which faults the car has gives what's needed to decode that module. EDIABAS mode still reads them in full.
- Three more researched BMW fault codes, with sources: N54 boost too low (30FC), N52 oil pressure control (30C1) and a DSC module internal fault (5DF5). 206 in all.

**Downloads:** unzip and run Klemme15 (Klemme15.exe on Windows). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
