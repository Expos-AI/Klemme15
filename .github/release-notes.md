Beta candidate. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.67:**
- Fix guides for four common E46 faults, shown under the fault on the Faults page: the passenger seat occupancy mat (airbag module MRS3, fault 1A), the airbag module's supply voltage (MRS3, 11), the side airbag circuit in a front door (05 and 06), and the trunk release (body module GM5, 3D). Each says what usually causes the fault, what to check first and in what order, and how to stay safe around airbags, from BMW's own E46 training material and an E46 wiring reference, with the sources linked. They never ask you to measure an airbag circuit. Written for the car in #40.
- A guide can now be tied to one exact fault on one module, so these don't get pushed aside by the general airbag guide.

**Downloads:** unzip and run Klemme15 (Klemme15.exe on Windows). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
