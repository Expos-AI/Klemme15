Beta candidate. Quick test, faults, readings, live data, guided tests and experimental service functions.

**New in 0.99.66:**
- Safer writes. On the Expert page, a job that does more than read now needs experimental functions switched on, asks you to confirm it, runs the same battery check as the service functions and is journaled like them; plain reading jobs still run on one click. Restoring a coding backup asks first, naming the module and the backup's date. The water pump test asks first too, on a real car, with the test's own conditions, and checks the battery before the pump runs.
- Closing the window while a service function, coding write or pump test is running now asks first, instead of cutting the job off.
- Only one thing uses the cable at a time. Re-reading or clearing one module, looking for extra modules, the Service page's check, the Readings page and the Ghost Hunter's first check now wait until nothing else is talking to the car, and the Garage greys out switching cars while a job runs. The "cable in use" note now points to the right page.
- Clear all no longer reports faults as "came straight back" on a module it left alone or couldn't clear, and stopping the check that follows no longer says nothing came back. A scan cut off by a pulled cable or a car switch is no longer saved to the car's history. A module with only info entries counts as OK, as it does in the quick test.
- Live data: two ticked values with the same name no longer stop live data after one frame. A recording keeps one set of columns when you stop and start again, and counts seconds from the start, so a drive past midnight analyses correctly. Formulas that use the wideband or another formula now get their values even when those aren't ticked. Pulling the cable no longer leaves a false "car hasn't answered" warning behind.
- The Garage now says why a connection ended (cable lost, ignition reminder), shows an open snapshot as a snapshot with "Close snapshot", and refreshes Your cars when you switch between km and miles. A settings file with an empty list no longer stops connecting.
- More of the German interface is translated: the busy notes name the job in German, scan progress, the engine-off advice when clearing, the snapshot and recording titles on the Analyse page, and numbers on the Analyse page use a decimal comma.

**Downloads:** unzip and run Klemme15 (Klemme15.exe on Windows). The command-line tool is in the cli folder. EDIABAS mode (your own BMW files) is included in every build.

Earlier versions: [CHANGELOG.md](https://github.com/Expos-AI/Klemme15/blob/main/CHANGELOG.md).
