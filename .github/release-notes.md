Beta candidate. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.59:**
- On the E46 and the other K-line cars (E36, E39, E53, X3 E83), Klemme15 now reads the fault memory of the modules beyond the engine without BMW files. It asks for each module's faults page by page, the way these modules expect, so the cluster, body module, light module, climate control, immobiliser and the rest now say how many faults they have stored, and which, instead of showing "Answered, faults not read". A module that refuses is still marked as not read, never as clean.
- The airbag module is read too. It refuses the plain fault request the other modules accept, which is what Jakob's log on #40 showed, and only answers page by page.
- How the pages are laid out comes from two open-source projects: real replies from a 2002 E46's modules, checked against a shop tool's decoded output (bmw-scanner-1.4-webusb), and DS2PlusPlus. On the steering angle sensor, climate control, cluster and airbag module the layout was checked that way; on the other modules the number of faults is certain but the code is marked as unconfirmed, with the raw bytes kept. Code 06 on the airbag module (front right side airbag) has a meaning, because both sources agree on it; other codes get the general text until they're confirmed. All of this still needs confirming with a cable on a car. Thanks to the E46 owner who reported it (#40).

**Downloads:** unzip and run Klemme15 (Klemme15.exe on Windows). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
