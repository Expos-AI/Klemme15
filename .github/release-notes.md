Beta candidate. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.62:**
- On an E46 with the early airbag module (MRS3), the Faults page now says whether each stored circuit fault is active right now or only stored. That covers codes 01 to 10: the airbags, the belt tensioners and the battery safety terminal. Klemme15 reads it from the module's circuit status, the way DS2PlusPlus describes it, and marks it "unconfirmed" until it's been checked on a car. Codes from 11 on, like the supply voltage and the warning light, still say "not known yet". Asked for in #40.
- Baselines now work on engines that give their values over DS2, like the MS42 in #40. "Make a baseline from this log" on the Analyse page recognises the (DS2) values and also uses ignition timing and battery voltage across engine speed. Record a drive when the car runs well, make a baseline from it, and later drives are drawn against that band. There's no shipped baseline for the M52TU yet: that needs logs from several healthy cars.

**Downloads:** unzip and run Klemme15 (Klemme15.exe on Windows). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
