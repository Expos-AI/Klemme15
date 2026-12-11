Beta candidate. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.51:**
- Live data presets. Save the ticked values under a name and tick them all again with one click.
- Formula values. Work out your own value from others, like `{Wideband lambda} * 14.7` or `{Intake manifold pressure} - {Barometric pressure}`. It's graphed and recorded like any other value, and a formula can only do arithmetic.
- Wideband on the same timeline. An AEM X-Series or 14Point7 Spartan 3 controller on its own USB or serial port is logged next to the car's values as lambda and AFR. New and not yet tried with a controller, so please report how it goes ([how](https://github.com/Expos-AI/Klemme15/blob/main/docs/LIVE-DATA.md#wideband)).
- Over time, on the Analyse page. Up to four values on their own scales, scroll to zoom, drag to move along, click to move the cursor, and a second recording laid over the first to compare runs.

**Downloads:** unzip and run Klemme15 (Klemme15.exe on Windows). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
