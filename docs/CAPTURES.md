# Service captures

Most service functions run BMW's own procedure from your BMW files, so they need EDIABAS mode. A service capture is how one of them can come to work without BMW files: one owner who has the files runs the function once, Klemme15 records what was sent to the car and what the car answered, and that recording becomes the evidence for a version that works over the cable alone.

Battery registration and Valvetronic learning already work this way, from requests documented for those exact engine computers. A capture provides the same kind of evidence for other functions, recorded on a real car instead of copied from BMW's software.

## Making one

1. Connect in EDIABAS mode with your own BMW files.
2. Run the function on the Service page as usual (experimental functions need the switch at the bottom left).
3. When it finishes successfully, press **Save what it sent** under the result. Klemme15 saves a small JSON file.
4. Open a new issue on GitHub and choose **Service capture**. Attach the file, say which car it's from, and say what the car did afterwards.

A capture is only offered after a successful run. A refused or failed run says nothing about what works.

## What's in the file

- The function, the module (as Klemme15 names it) and its version, such as VGSG90.
- The BMW jobs that ran, and any choices you made.
- Each request sent to that module and the module's answer, as hex, with the time since the first one.
- The Klemme15 version and the date.

Telegrams to other modules are left out and only counted. Anything in the bytes that reads like a VIN (17 VIN characters, or BMW's short VIN) is blanked before the file is saved, and the file says how many were. Nothing is saved unless you press the button, and nothing is sent anywhere: sharing it is up to you.

## How a capture becomes a function

`klemme15 capture <file.json>` lists the requests and checks them against the rules every request Klemme15 sends itself must follow:

- Only routines (start, stop, results: 31, 32, 33), output control (30) and value reads (21) may become steps. Diagnostic sessions and keep-alives (10, 3E) are handled by Klemme15's own connection and left out.
- A function that writes data (2E, 3B, 3D), restarts the module (11), uses security access (27) or downloads anything stays EDIABAS-only. That's a rule, not a gap: Klemme15 never sends those itself.
- The module must have accepted every request (a "busy, wait" answer followed by a real one is fine), and the run must have finished.

When a capture passes, the command prints the steps to add to that function's recipe in `tools/service-catalog/build_service.py`, limited to that one module version. Then:

1. Add the steps, rerun the generator, and run the tests (ServiceTests checks every native request against the same rules).
2. The function stays experimental and says it works without BMW files for that version.
3. It's marked verified only after a second car with the same module version runs it without BMW files and the owner reports it worked.

A capture from one module version says nothing about another, even in the same car family, so each version needs its own.

## Status

Capturing is new in 0.99.49. It has been tested with simulated EDIABAS jobs, not yet on a car; the first real capture will show whether anything needs adjusting. Since 0.99.59, DS2 modules on E46-era K-line cars are captured too. Those captures are kept as evidence: turning one into a function that works without BMW files needs a DS2 runner, which comes once the first DS2 captures arrive.
