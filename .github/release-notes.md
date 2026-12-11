Beta candidate. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.48:**
- Add any value to live data. Type what you're after under the list of values, like knock, VANOS, oil temperature or boost, and press Add. Klemme15 searches everything the engine computer reports, and the value is graphed and recorded with the rest. It needs the free engine readings download (Add engine readings in the Garage) or EDIABAS mode. Pending field validation ([how it works](https://github.com/Expos-AI/Klemme15/blob/main/docs/LIVE-DATA.md)).
- Add to Live data on the Readings page now works without BMW files too, and a value added there or on the Expert page shows up on the Live data page straight away, without reconnecting.
- A value added from the Readings page kept the unit it was shown in, so with US units a temperature could be labelled °F but show °C. It now keeps the car's unit and is converted like the rest.
- The value buttons on the Live data page have square corners like the rest of the app.

**Downloads:** unzip and run Klemme15 (Klemme15.exe on Windows). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
