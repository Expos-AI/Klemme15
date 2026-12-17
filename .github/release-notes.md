Beta candidate. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.59:**
- Klemme15 now reads the airbag module's faults on the E46 and the other K-line cars (E36, E39, E53, X3 E83) without BMW files. The airbag module refuses the fault request the other K-line modules accept and only answers when its fault memory is asked for page by page, so until now it showed as "Answered, faults not read". If the module says it has faults Klemme15 can't decode, it stays marked as not read rather than looking clean.
- The page layout comes from the airbag module of a 2002 E46, recorded by the open-source bmw-scanner-1.4-webusb project, and matches how DS2PlusPlus reads the earlier version of the module. Each fault shows its code and raw bytes. Code 06 (front right side airbag) has a meaning, because both sources agree on it; any other code gets the general text until it's confirmed. This still needs confirming with a cable on a car. Thanks to the E46 owner whose log showed the refusal (#40).

**Downloads:** unzip and run Klemme15 (Klemme15.exe on Windows). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
