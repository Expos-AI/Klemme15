# Where Klemme15's fault meanings come from

A BMW module reports a fault as a 4-digit hex code (`2A82`, `5E1A`), or two digits on the older DS2 modules of an E46 (`3D`). On its own the number means nothing: the
same code means different things on different modules, and even on different **versions** of the same module.
On an E90, `5E1A` is "CAN signal error from the engine computer" on the earlier DSC (`DSC_87`) but an internal
SPI fault on the later one (`DXC_90`). Getting the module version right is half the job.

Klemme15 combines four sources, and tells you on every fault which one it used.

| Source | What it gives | Ships with Klemme15? |
|---|---|---|
| **Your own BMW files** (ISTA, INPA or EDIABAS `Ecu` folder) | BMW's official text for every code, read from the `.prg` file of your exact module | No. Read on your computer only |
| **bmw-unified-db** (optional download, ~13 MB) | BMW's fault dictionaries for about 220 E46/E8x/E9x module versions, with BMW's English where it exists, part numbers and engine codes for identifying the module | No. Downloaded by you from its own project |
| **Klemme15 research** (`src/Klemme15.Data/db/bmw-codes.json`) | Plain-English meanings, common causes and fixes, with sources | Yes, our own work |
| **Generic OBD-II** (`obd-generic.json`, `obd-codes.json`) | Meanings for `P0xxx`-style codes | Yes |

**About bmw-unified-db:** it's an independent project, not Klemme15's and not BMW's, and it describes its BMW-derived layers as copyrighted by BMW, published for interoperability and right to repair. Before the first download, Klemme15 (and `klemme15 db download`) shows a short notice saying so, and downloads only after you confirm. Whether you may use the data where you live is your responsibility; Klemme15 works without it. See [Safety, legal and transparency](LEGAL.md).

## How a code is described

1. Find the module version. In order of trust:
   - EDIABAS mode: the module names its own variant (e.g. `MSV70`).
   - The module's BMW part number, matched against the part numbers bmw-unified-db lists for each variant.
   - Engine computers: the part number found in BMW's flash records for one family (MV946 lists every MEV9 for
     the N46, MV1746 every MEV17). Only that family's variants are used then, even if none has a measurement
     table, so an MEV9 is never read with the MEV17's values (issue #41). The download keeps these small records
     for that reason.
   - The variant index the module gives when it identifies itself (the byte after its diagnostic index), looked up
     in the database's ecu-index.json, the same table BMW's group files use to pick a variant. It narrows the list
     and never empties it: the MEV9 in issue #41 answers 0x11, which only MEV9N46L uses among petrol engines.
   - Engine computers: the engine code of the car you picked (N52 → `MSV70`; N54 → `MSD80`).
   - Otherwise the most common variant for that car, marked *"most likely"*, with the meanings on the other
     variants listed under the fault so nothing is hidden.
2. Pick the headline text. BMW's own English → Klemme15's researched meaning → BMW's German run through
   Klemme15's glossary (`db/glossary-de-en.txt`, marked *approximate*) → BMW's German as is (with a Translate button).
3. Always attach BMW's original wording, the module version, our tip on what to check, and source links.

### Older K-line cars: the part number decides

The computers in an E46, E39, E38, E53 or E85 number their faults from 00 to FF and reuse the numbers. `8E` is the tank
leak test module on an MS43 and a stuck contact in the leak test pump on an MS42. Klemme15 shows its own meaning
only when the module's part number is on its list for that version (`variantParts` in `modules.json`), or when the
module names its version in EDIABAS mode. Otherwise you get the bare code and a general tip. The same version counts in
every car it was fitted to.

| Module version | Cars | Part numbers known | Meanings | Confirmed by |
|---|---|---|---|---|
| MS42 engine computer (M52TU) | E46, E39, E36 | 1 | 128 | DS2PlusPlus |
| MS43 engine computer (M54) | E46, E39, E53, E85 | 33 | 142 | OpenMS41 and EndTuning lists; 7 also by an owner's readout |
| MSS54 engine computer (S54) | E46 M3 | 8 | 153 | Two lists that agree: NA M3 Forums and EndTuning |
| GS 8.60.2 gearbox computer (ZF 5HP24) | E39, E38, E53 | 1 | 40 | DS2PlusPlus |
| MRS3 airbag module | E46, E39, E53 | 3 | 46 | DS2PlusPlus; some also by the car in issue #40 |
| EWS 3.3 immobiliser | E46, E83, E85 | 1 | 48 | DS2PlusPlus |

The MS43 and MSS54 part numbers come from repair shops' lists, and a number is used only when at least two shops
name it for that version. A code whose sources disagree is left out, like `A8` on the MS43. Most engine
computers answer the K-line with standard P-codes, and then these meanings aren't needed; they're for the ones that don't,
and for EDIABAS mode.

[DS2PlusPlus](https://github.com/inferiorhumanorgans/DS2PlusPlus) is an open-source project under the LGPL 3. Klemme15
takes the facts from it (which number is which part, and the part numbers) and writes its own text.

Not covered yet (the codes of the MS45 and the MK60 brake computer are read, without a meaning of our own), because the sources for the meanings or the part numbers were missing or unclear: MS45, BMS46, ME9, the E46's gearbox
computers, DSC, instrument cluster, light module, climate control, PDC and the MRS4.

You can try this without a car:

```
klemme15 db download
klemme15 code E9x.DSC 5E1A --model 325i
klemme15 code E9x.DME 2A82 --model 335i
```

## The optional download: bmw-unified-db

- Project: <https://github.com/gediz/bmw-unified-db> (MIT for its code)
- What Klemme15 downloads: `json.tar.gz` from that project's **latest GitHub release**, pinned to the release tag,
  checked against the release's `SHA256SUMS`. Klemme15 keeps only the module variants for the cars it supports, in
  `%APPDATA%/Klemme15/bmw-unified-db` (`~/.config/Klemme15/...` on Linux and macOS).
- Licence of the data: the project states that its fault texts are **derived from BMW's diagnostic data and are BMW's
  copyright**, published for interoperability and right-to-repair, and removed on request. See its
  [CREDITS.md](https://github.com/gediz/bmw-unified-db/blob/main/CREDITS.md).
- That is why Klemme15 **links to it and never copies it into this repository**. If you redistribute the data,
  that project's terms apply, not Klemme15's GPL.
- Offline machine? Download `json.tar.gz` yourself and run `klemme15 db install json.tar.gz`.

What it covers (release v1.2.0, measured):

| Car | Modules with BMW fault dictionaries | Notes |
|---|---|---|
| E90/E91/E92/E93 | engine (petrol and diesel), DSC, airbag, CAS, KOMBI, FRM, JBE, IHKA, EGS, EPS, fuel pump, PDC, CCC/CIC and most others | About half of the texts have BMW's own English |
| E46 | engine (MS42, MS43, MS45, ME9, diesels), DSC, IKE, GM5, LCM, IHKA, EWS and others | Almost all German, so the glossary and Translate do the work |

## What Klemme15's own meanings cover on the D-CAN cars

These work without any download. An engine meaning is stored with the engines it was researched on. If the only
meaning on file is for another engine, Klemme15 says so next to the text, because engine computers reuse numbers.

| Area | What has meanings |
|---|---|
| Diesels (M47, M57, N47, N57) | Glow plugs, particulate filter, EGR, swirl flaps, boost, rail pressure, injectors, sensors, and AdBlue on the US 335d and X5 35d |
| Petrol fours and sixes | N46 (Valvetronic, VANOS, oil level sensor), N43 and N53 (NOx sensor and converter, mixture, high-pressure fuel), N51 and N52, N54, N55, a few for the N20 |
| V8 and V10 | S65 and S85 throttle actuators, N62 VANOS and throttle |
| Gearbox and drive | Automatic gearbox (slip, parking lock), xDrive transfer case, fuel pump module |
| Chassis | Stability control, tyre pressure control, active steering, the X5's electric parking brake, E61 air suspension |
| Body | Airbag, heating flaps, junction box, footwell module, roof console, cluster, alarm siren |

Diesels change numbers between generations: a glow plug on cylinder 1 is `4212` on an M57 and `4A6E` on an N47. The
sources are owners' published readouts, workshop articles and BMW's service bulletins on the US road safety agency's
public site. Where sources disagree the code is left out. Still thin: the N20, the N45, misfires by cylinder on the N62
and S85, the double-clutch gearbox, and air suspension.

## Your own BMW files

Klemme15 finds ISTA, INPA and EDIABAS installs on Windows automatically, and an Ecu folder copied into your home, Documents, Desktop or Downloads folder on a Mac or Linux (Garage → *Official BMW fault meanings*,
or `--ecu <folder>` on the command line). On macOS or Linux, copy the `Ecu` folder from a Windows install and point
Klemme15 at it. The reader (`SgbdFile.cs`) only reads the `FORTTEXTE`/`IORTTEXTE` tables of the variant your module
uses. It never writes to, uploads or decrypts anything. `klemme15 sgbd <file.prg>` lists what a file contains.

In EDIABAS mode, a module whose file isn't in your folder is reported as *"Your BMW files folder has no file for this module"*, not as a module that didn't answer. If the engine doesn't answer either, the quick test says so and suggests running it without EDIABAS mode: Klemme15's own connection doesn't need the files, and EDIABAS mode is only needed for the functions that are BMW's own procedures. Folders copied from somewhere else are often incomplete; use the complete `Ecu` folder from your own BMW software.

## What we deliberately do not do

- We do not commit BMW's text, tables or files to this repository.
- We do not decrypt ISTA's databases or work around any protection.
- We do not send your data anywhere. The only network calls are the download you start, and the Translate button,
  which opens BMW's German text in Google Translate in your browser.

## Help make it better

- Real-car reports: a quick test report plus the traffic log (Log page → **Save log...**) lets us confirm
  module versions and part numbers.
- Fixes that worked: add the code, symptoms and what fixed it to `bmw-codes.json` in your own words with a source
  (see [CONTRIBUTING-DATA.md](CONTRIBUTING-DATA.md)). Owners' tips show alongside BMW's text.
- Glossary: if a translated text reads badly, add the German word or compound to `db/glossary-de-en.txt`.
