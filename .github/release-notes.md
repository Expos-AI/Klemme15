This is a beta. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.94:**
- Fault texts for the right module version: Klemme15 now reads the whole version number a module sends, not half of it, and matches it to the downloaded BMW fault texts. A head unit (CCC) could get the text of a plain radio, which uses the same address and numbers its faults differently. On the 2004 E60 520i's logs the number matched the version BMW's own files named for all 14 modules.
- EDIABAS mode no longer skips modules that are fitted. It only asked the modules that answered one call to the whole car, and on a 2006 E90 the head unit, junction box and driver's seat module don't answer that call. Now each silent module is also asked by itself. Connecting takes up to about ten seconds longer. This still needs confirming on a car.
- Thanks to [jcallinan](https://github.com/jcallinan), who wrote down both problems in a [public E90 repair project](https://github.com/jcallinan/bmw-e90-ccc-research).

**First start:** unzip and run Klemme15 (Klemme15.exe on Windows). Windows and macOS ask once whether you trust it ([what to click](https://github.com/Expos-AI/Klemme15#the-first-time-you-open-it)). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
