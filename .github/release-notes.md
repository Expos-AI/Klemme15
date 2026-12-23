This is a beta. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.76:**
- E46-era cars on a Mac or Linux computer: the pulse that wakes the engine computer for standard OBD-II was sent wrong there, so engine codes and live data probably never worked over it. It's now sent the way it is on Windows. If your older car gave no engine data on a Mac or Linux, please try again and tell us ([#40](https://github.com/Expos-AI/Klemme15/issues/40)).
- 1,010 BMW fault codes are now explained without any download, up from 418. New are the M54's MS43 engine computer, the E46 M3, diesels, the N43 and N46 four-cylinders, the N62 V8, automatic gearboxes, the transfer case, tyre pressure, airbags and more. Where the same number means different things, the meaning only shows, or carries a warning, according to your module's version or engine.
- Older engine computers whose part number Klemme15 knows, such as the MS43, now give BMW's own fault codes next to the standard ones.
- With several faults stored in an older module, some codes could be read from the wrong place. That's fixed.
- Four new guided checks: misfires, low boost on the N54 and N55, what to rule out before buying a catalytic converter, and the crankcase vent valve. Checks are only offered for engines they fit.
- Coding is refused while the engine runs or the car moves, and Klemme15 checks right before writing that it's still talking to the same module. A part it switched on is only called off once the car confirms it.
- More ways to type a forbidden job (flashing, keys, immobiliser, mileage) are refused, and the command-line tool now asks for the same confirmation and battery check as the app before a job that writes or drives a part.
- A log saved with **Save log...** no longer contains the VIN. Older saved logs can, so check them before posting.
- The Mac app's signature no longer breaks when the download is zipped. Every download is now unpacked and checked before it's published.
- Fewer modules shown as not fitted because one answer got lost, and Wi-Fi cables use the right setting for E46-era modules.
- Steadier app: a damaged settings file no longer resets everything, switching units converts what's on screen, recordings carry on after a reconnect, and screen readers read out every page's buttons and fields.
- In German, the rest of the app is German too: the buying check, the battery drain finder, reports, the snapshot comparison, the cable check, coding results and error messages. Only the command-line tool is still English.
- The new connection fixes, fault meanings and checks were tested on simulated cars and against published sources, not yet on real cars.

**First start:** unzip and run Klemme15 (Klemme15.exe on Windows). Windows and macOS ask once whether you trust it ([what to click](https://github.com/Expos-AI/Klemme15#the-first-time-you-open-it)). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
