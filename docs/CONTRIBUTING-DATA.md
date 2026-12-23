# Contributing to the open database

Klemme15 doesn't take pull requests for now. Try your change on your own copy as described here, then [open an issue](https://github.com/Expos-AI/Klemme15/issues/new/choose) with what you found and your sources. The maintainer adds it and thanks you by name ([how it works](../CONTRIBUTING.md)).

The database lives in `src/Klemme15.Data/db/` as plain JSON. You can also drop files with the same names into your user folder (`%APPDATA%\Klemme15\db` on Windows, `~/.config/Klemme15/db` on Linux and macOS) to try changes without rebuilding. Entries there override the built-in ones.

## Ground rules

1. Write everything in your own words. Never copy text from BMW software, SGBD files, ISTA, TIS/WDS or repair manuals.
2. Confirm on a real car where you can, and say which car (chassis, engine, year). Researched meanings need sources instead (below).
3. Include evidence. A snapshot with the traffic log from the session where you confirmed it, or the sources you used.
4. Write in English. The German for every text an owner sees goes in `db/de/<file>` (keyed by the English text); the maintainer adds it, and the tests list any text without one. [TRANSLATING.md](TRANSLATING.md#the-module-database) explains the files.

## Verifying a module (`modules.json`)

Run a quick test on your car. For every module that answers, set `"verified": true` and tell us which car in the issue. If a module answers at a different address, or a module you have is missing, add or fix the entry.

```json
{ "id": "E9x.CAS", "name": "Car access system (CAS)", "address": "40", "protocol": "BmwFast",
  "category": "Body", "sgbd": ["D_0040"], "verified": true }
```

## Placing things on the car drawing (`components.json`, `pos`)

The Vehicle page draws the car from above in a 1000 x 460 grid: **front at the left, driver's side (left-hand drive) at the bottom**. Every module in `modules.json` has a `"pos": [x, y]` for where it sits. `components.json` lists parts faults can come from (cylinders, thermostat, O2 sensors...) with their positions, plus `rules` that map OBD-II codes to a part with a regular expression:

```json
{ "match": "^P030([1-6])$", "component": "cyl$1" }
```

If you know where a module or part really sits on your car and the marker is off, move it and say which car you checked.

## Models and demo cars (`vehicles.json`)

Each family lists its models with engine, years, drive, the modules its demo car has fitted, and the demo faults. Demo faults with OBD-II codes use real meanings. BMW-format demo codes are invented for the demo and their text must start with "Demo fault:" so nobody mistakes them for real BMW definitions.

## Researching BMW fault codes (`tools/research`)

`bmw-codes.json` is generated. Researched codes live in `tools/research/*.json`, written to the rules in `tools/research/RESEARCH-BRIEF.md`:

- the meaning in your own words (never pasted from ISTA, INPA, TIS or a website),
- at least one source URL that discusses that exact code on that chassis,
- `confidence`: `high` when two or more independent sources agree, `medium` for one specific source,
- `engines` when the meaning is engine-specific (engine computers reuse numbers),
- `variants` when it only fits certain module versions (`["ms420ds0"]`). It then shows only when the module's part
  number or its own answer proves the version, which older engine computers need: the same number can
  mean one thing on an MS42 and another on an MS43. The part numbers go in `variantParts` in `modules.json`,
- optional `hint` and `component`.

Add or fix entries in those files (or a new one listed in `merge_codes.py`), then run `python3 tools/research/merge_codes.py` to see the result. If you read a code on your own car, mention it in your issue (no VINs or other personal details, please).

## Describing a BMW fault code (`bmw-codes.json`)

Key by module id, then the hex code as Klemme15 displays it (4 digits, or 2 on the E46's older modules):

```json
{
  "modules": {
    "E9x.DME": {
      "XXXX": { "text": "Short description of the fault in your own words" }
    }
  }
}
```

Good descriptions say what the module detected and, where known, a common cause. Keep guesses out or label them "common cause".

## Multimeter checks and pin notes (`checks.json`)

Each check shows on faults whose text matches its `keywords` (or whose OBD-II code is in `obd`), under **How to check it**,
and in the guide list on the Tests page. It has the same shape as a guide in `guides.json`: `id`, `title`, `summary`,
`safety`, `steps`, `keywords`, `modules`, `sources`.

- Write it in your own words and give at least one source. Never copy BMW documents or paid service manuals.
- Prefer methods that don't need a pin-out: compare a part with its identical twin, swap two identical parts and see
  whether the fault moves, check supply and ground with a voltage drop test.
- A pin number or a resistance value goes in only if you measured it on your own car or a linked source states it; say which.
- Not comfortable editing JSON? Open a **Share a check or pin note** issue and a maintainer will add it.

A guide can also name exact faults in `faults`: `"E46.GM5/3D"` (module id and code), or `"E46.MRS/MRS3/1A"` when the module's variants number their faults differently. An exact fault wins over keywords, so a guide for one fault on one module isn't pushed aside by a general one.

A step in a guide or a check can carry shortcuts: `module` with `readings` (opens that module's readings filtered to the text), `live: true` (opens Live data) and `service` with a function's `id` from `service.json` (opens it in Service functions). A test fails if a `service` id doesn't exist. Say in the step's text when the function is still experimental.

## OBD-II codes (`obd-codes.json`)

Generic codes are standardised; improve the wording or add a `hint` with practical E-series advice:

```json
"P0171": { "text": "System too lean, bank 1", "hint": "Common causes on M54/N52: ..." }
```

## Reading maps

A reading map says where values sit in a module's reply, so Klemme15 can show them without BMW files. Maps may only use read requests, every value needs a note on how you worked it out on a car, and nothing may be copied from BMW software or files. The format, the tools and the rules are in [READING-MAPS.md](READING-MAPS.md).

## DS2 fault decoders

For E46-era modules the native backend identifies each module and reads its fault memory, page by page (`src/Klemme15.Protocols/Ds2FaultMemory.cs`, with its sources). The number of stored faults is certain on every module that answers; the record layout, and so the fault code, is confirmed only on the modules listed in `ConfirmedLayouts`, because each module family uses its own layout. Some modules come in versions that number their faults differently (the E46 airbag module is an MRS3 or an MRS4); `variantParts` in `modules.json` ties part numbers to a version, with a source, so a code only gets the meaning of the version the car has. On the MRS3, whether a circuit fault is active now comes from its circuit status request; a traffic log from a car with a known fault is what confirms it. A module that refuses the paged request is asked the plain way, and its answer is kept in the traffic log. The quick test puts every module's answer in the traffic log. Share a snapshot with **the traffic log** ticked, and say what the fault actually is (a warning light, what another tool showed, or a fault you caused on purpose and cleared afterwards), in a test report: that is enough to confirm that module's layout, or to write a decoder for a module that refuses the paged request.
