Beta candidate. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.49:**
- Service captures. After a service function works on your car in EDIABAS mode, **Save what it sent** under the result keeps the requests BMW's job sent to the module and the module's answers, with anything shaped like a VIN blanked. Shared in a Service capture issue on GitHub, one capture can let that function work without BMW files for owners of the same module version, the way battery registration already does. Only routines, output control and reads can become such a function; anything that writes data or restarts a module stays EDIABAS-only. New and not yet tried on a car ([how it works](https://github.com/Expos-AI/Klemme15/blob/main/docs/CAPTURES.md)).
- `klemme15 capture <file.json>` checks a shared capture against those rules and prints the recipe for the service catalog.

**Downloads:** unzip and run Klemme15 (Klemme15.exe on Windows). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
