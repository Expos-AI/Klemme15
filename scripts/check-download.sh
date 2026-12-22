#!/usr/bin/env bash
# Klemme15: open-source BMW diagnostics
# Copyright (C) 2026 Kindric Castro
# SPDX-License-Identifier: GPL-3.0-or-later
#
# Unpacks a finished download the way an owner does and starts what's in it. The tests run on the code before it is
# packaged, so this is what notices a download that doesn't start.
#
#   scripts/check-download.sh <zip> [--window]
#
# Runs a quick test on the demo car with the command-line tool. With --window it also opens the app and fails if it
# stops on its own within 20 seconds (not for a Linux computer without a display).
set -euo pipefail

zip="$1"
window="${2:-}"
dir="$(mktemp -d)"
trap 'rm -rf "$dir" || true' EXIT
case "$(uname -s)" in
  Darwin) ditto -x -k "$zip" "$dir" ;;      # what Finder uses, so the app's signature is unpacked the same way
  *) if command -v unzip > /dev/null; then unzip -q "$zip" -d "$dir"; else 7z x -y -o"$dir" "$zip" > /dev/null; fi ;;
esac
top="$dir/$(basename "$zip" .zip)"

cli="$top/cli/klemme15"
[ -f "$cli" ] || cli="$cli.exe"
"$cli" scan --demo --vehicle E46 --report "$dir/report.html" > "$dir/scan.txt" 2>&1 || {
  code=$?
  # 3 means the demo car has faults, which it does; anything else is a real failure.
  if [ "$code" != "3" ]; then cat "$dir/scan.txt"; echo "::error::$(basename "$zip"): the command-line tool failed (exit $code)"; exit 1; fi
}
[ -s "$dir/report.html" ] || { cat "$dir/scan.txt"; echo "::error::$(basename "$zip"): the quick test wrote no report"; exit 1; }
echo "$(basename "$zip"): the command-line tool ran a quick test on the demo car"

[ "$window" = "--window" ] || exit 0
app="$top/Klemme15"
[ -f "$app" ] || app="$top/Klemme15.exe"
if [ -d "$top/Klemme15.app" ]; then
  codesign --verify --deep "$top/Klemme15.app" || { echo "::error::$(basename "$zip"): the app's signature is broken"; exit 1; }
  app="$top/Klemme15.app/Contents/MacOS/Klemme15"
fi
"$app" > "$dir/app.txt" 2>&1 &
pid=$!
sleep 20
alive=0; kill -0 "$pid" 2>/dev/null && alive=1
kill "$pid" 2>/dev/null || true; sleep 2; kill -9 "$pid" 2>/dev/null || true
if [ "$alive" != "1" ] || grep -qE "Unhandled exception|TypeLoadException" "$dir/app.txt"; then
  tail -40 "$dir/app.txt"; echo "::error::$(basename "$zip"): the app didn't stay open"; exit 1
fi
echo "$(basename "$zip"): the app opened and stayed open"
