#!/usr/bin/env python3
# Klemme15: open-source BMW diagnostics
# Copyright (C) 2026 Kindric Castro
# SPDX-License-Identifier: GPL-3.0-or-later
"""
Turns a recording an owner agreed to share into a permanent test.

    python3 scripts/add-recording.py drive.csv e92-n54-msd80-idle

Reads a live data or Ghost Hunter CSV, or a .k15 snapshot, and writes tests/Klemme15.Tests/Fixtures/real/<name>.csv.
Only numbers in columns the guided tests know are copied, with time counted from zero, so a VIN, a date, a note or a file
name can't come along. Then add the car and what the tests should say about it to cars.json in the same folder.
"""
import csv
import io
import math
import pathlib
import re
import sys
import zipfile

FOLDER = pathlib.Path(__file__).resolve().parent.parent / "tests" / "Klemme15.Tests" / "Fixtures" / "real"
NAMES = {
    "engine speed": "rpm", "vehicle speed": "speed", "coolant temperature": "coolant", "battery voltage": "voltage",
    "control module voltage": "voltage", "engine load": "load", "air mass": "maf", "mass air flow": "maf",
    "intake air": "iat", "intake air temperature": "iat", "throttle": "throttle", "throttle position": "throttle",
    "short-term trim bank 1": "stft1", "short-term fuel trim bank 1": "stft1", "long-term trim bank 1": "ltft1", "long-term fuel trim bank 1": "ltft1",
    "short-term trim bank 2": "stft2", "short-term fuel trim bank 2": "stft2", "long-term trim bank 2": "ltft2", "long-term fuel trim bank 2": "ltft2",
    "oil temperature": "oiltemp", "engine oil temperature": "oiltemp", "idle target speed": "idle_target",
    "air conditioning on (1 = on)": "ac", "ac compressor engaged (1 = yes)": "ac_compressor",
}
UNITS = {"rpm": "rpm", "speed": "km/h", "coolant": "°C", "voltage": "V", "load": "%", "maf": "g/s", "iat": "°C", "throttle": "%", "stft1": "%", "ltft1": "%",
         "stft2": "%", "ltft2": "%", "oiltemp": "°C", "idle_target": "rpm"}


def signal(column):
    """The signal a column holds, or None. A column in another unit is left out rather than guessed at."""
    text = column.strip().strip('"')
    if text.lower() in NAMES:
        return NAMES[text.lower()]
    if m := re.fullmatch(r"Cylinder (\d+) roughness", text):
        return f"rough{int(m[1])}"
    m = re.fullmatch(r"(.+?) \(([^()]+)\)", text)
    found = NAMES.get(m[1].lower()) if m else None
    return found if found and UNITS.get(found) == m[2] else None


def read(path):
    data = path.read_bytes()
    if zipfile.is_zipfile(io.BytesIO(data)):
        with zipfile.ZipFile(io.BytesIO(data)) as z:
            live = [n for n in z.namelist() if n.lower().endswith(".csv")]
            if len(live) != 1:
                sys.exit("This snapshot has no live data in it.")
            data = z.read(live[0])
    return [r for r in csv.reader(io.StringIO(data.decode("utf-8-sig"))) if r]


def main():
    if len(sys.argv) != 3 or not re.fullmatch(r"[a-z0-9]+(-[a-z0-9]+)+", sys.argv[2]):
        sys.exit("Usage: add-recording.py <recording.csv or .k15> <name like e92-n54-msd80-idle>")
    rows = read(pathlib.Path(sys.argv[1]))
    header = rows[0]
    keep, dropped = {}, []
    for i, column in enumerate(header[1:], 1):
        s = signal(column)
        if s and s not in keep:
            keep[s] = i
        else:
            dropped.append(column)
    if "rpm" not in keep:
        sys.exit("The recording has no engine speed, so no guided test can run on it.")
    out = ["seconds," + ",".join(keep)]
    first = None
    for row in rows[1:]:
        try:
            t = float(row[0])
            cells = [float(row[i]) if i < len(row) and row[i] else None for i in keep.values()]
        except ValueError:
            sys.exit(f"Not a number in this row: {row[:3]}")
        if not all(v is None or math.isfinite(v) for v in cells) or all(v is None for v in cells):
            continue
        first = t if first is None else first
        out.append(f"{round(t - first, 3):g}," + ",".join("" if v is None else f"{round(v, 3):.10g}" for v in cells))
    target = FOLDER / f"{sys.argv[2]}.csv"
    if target.exists():
        sys.exit(f"{target.name} is there already.")
    target.write_text("\n".join(out) + "\n", encoding="utf-8", newline="\n")
    print(f"Wrote {target.name}: {len(out) - 1} rows of {', '.join(keep)}.")
    if dropped:
        print("Left out: " + ", ".join(dropped))
    print("Now add it to cars.json with the car, its engine computer and what the tests should say.")


if __name__ == "__main__":
    main()
