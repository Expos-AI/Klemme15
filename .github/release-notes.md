Beta candidate. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.60:**
- Early E46 engine computers that don't answer OBD-II on the K-line, like the MS42 on the M52TU in #40, now give their faults over BMW's own DS2 protocol instead of "faults not read", and they're cleared the same way. The MS42 (part 7500255) also gives live data over DS2: engine speed, road speed, intake air, coolant, oil and radiator outlet temperatures, ignition timing and battery voltage, marked "(DS2)" in live data. Where those values sit comes from DS2PlusPlus, which lists this exact part; they still need confirming on a running car.
- A real E46's log (#40) fixed three fault memory readings. The immobiliser's three faults were shown as one, and the body module's two weren't read at all because it keeps them on a different page. The airbag module's four faults read correctly, and code 05 now says what it is: the front left side airbag, which matches the fault the owner already knew about.
- On E46-era modules, Klemme15 can't tell yet whether a fault is active now or stored, so it says "Stored or active (not known yet)" instead of "Stored".
- You can select and copy the quick test summary, error messages and status lines, to paste them into an issue or a forum post. Asked for in #40.
- The Mac fix from 0.99.58 works on a real Mac: Klemme15 now sets the K-line's 10,400 baud speed there (#40).

**Downloads:** unzip and run Klemme15 (Klemme15.exe on Windows). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
