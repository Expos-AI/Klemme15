Beta candidate. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.75:**
- Fewer lost answers on D-CAN cars. On an E91 318i about a quarter of the answers went missing, because a request sent right after an answer was lost. Klemme15 now notices this and leaves a short pause on cars that need it; other cars stay as fast as before. Tested on the simulated car so far, so it still needs confirming on a real one ([#41](https://github.com/Expos-AI/Klemme15/issues/41)).
- `klemme15 explore` asks a second time when an answer is missing, so it no longer skips data blocks the module does have, and tells you if many answers are still missing.
- The command-line tool no longer takes every E9x for a 325i. Without `--model` it names just the car family and doesn't assume an engine, so a fault on another engine isn't explained with the 325i's meaning. `--model 318i` now finds the entry that covers the 316i, 318i and 320i.

**Downloads:** unzip and run Klemme15 (Klemme15.exe on Windows). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
