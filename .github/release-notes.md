Beta candidate. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.61:**
- E46 airbag modules come in two versions that number their faults differently: the MRS3 on early cars and the MRS4 on later ones. Klemme15 now tells them apart by the module's part number. On an MRS3, codes 11, 12 and 1A now say what they are: the module's supply voltage, the airbag warning light, and seat occupancy detection (sensor 1). DS2PlusPlus's MRS3 list and a shop's report for the car in #40 agree on all three. With the bmw-unified-db fault texts, an MRS3 no longer gets the MRS4's texts, which had called 11 and 12 the rear belt tensioners.
- Most E46-era modules now show their BMW part number in the quick test. They give it as packed digits rather than text, which Klemme15 now reads.
- Before you clear an engine computer's faults, Klemme15 now asks you to switch the engine off and leave the ignition on. The owner in #40 had the engine stop when the faults were cleared with it running.
- The quick test now says how many of the modules that didn't answer are extras not every car has, such as navigation, the phone or park distance control. Park distance control and the steering wheel buttons now count as extras.
- The MS42's live values over DS2 behave as they should in a log from a running engine (#40): about 1,030 rpm just after a cold start, settling to 760 rpm, the coolant warming steadily from 21 to 53 °C, and about 14.2 V with the engine running. They keep the "(DS2)" mark until someone compares them with the rev counter and temperature gauge.

**Downloads:** unzip and run Klemme15 (Klemme15.exe on Windows). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
