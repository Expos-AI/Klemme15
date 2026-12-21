Beta candidate. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.70:**
- An N46 engine (318i, 118i, 120i) with Bosch's earlier MEV9.2 engine computer no longer has its values read with the later MEV17's measurement table, which gave "No reply from the module" on most values (#41). The engine computer's part number is now checked against BMW's flash records in the optional fault database, which list every MEV9 and MEV17 by part number, so Klemme15 knows which one your car has. The fault database has no measurement table for the MEV9, so its own values need EDIABAS mode with your BMW files for now; the standard OBD-II values (engine speed, temperatures, fuel trims) work as before. Use Update fault database in the Garage once to pick up the change.
- The MEV9's fault texts now come from its own dictionary on E90-family, E8x and X1 cars.

**Downloads:** unzip and run Klemme15 (Klemme15.exe on Windows). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
