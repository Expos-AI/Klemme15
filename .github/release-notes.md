Beta candidate. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.56:**
- On K-line cars like the E46, when only the engine and gearbox answer, the quick test now says why: those two use OBD pin 7 and the rest of the car pin 8, so the cable's switch needs to be in the K-line position (or, on some early cars, the round 20-pin plug under the bonnet is needed). Before, the other modules just showed as not answering.
- Check cable now says when it ran and whether it found anything. Pressing it again used to look like nothing happened, because the same results were already on screen. Thanks to the E46 owner who reported both (#40).

**Downloads:** unzip and run Klemme15 (Klemme15.exe on Windows). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
