#!/usr/bin/env bash
# Klemme15: open-source BMW diagnostics
# Copyright (C) 2026 Kindric Castro
# SPDX-License-Identifier: GPL-3.0-or-later
#
# Turns a published Mac build into Klemme15.app, so Mac users get a normal app they can drag to Applications and
# open with a double-click, with the Klemme15 icon. Runs on the macOS release runner.
#
#   scripts/mac-bundle.sh <publish folder> <version>
#
# The folder must hold the published Klemme15 executable and EdiabasLib.config; they move into the bundle.
#
# Signing: with MAC_SIGN_IDENTITY set (a "Developer ID Application" identity in the keychain, see docs/RELEASING.md)
# the bundle is signed with it and the hardened runtime, and with APPLE_ID, APPLE_APP_PASSWORD and APPLE_TEAM_ID also
# set it is notarised and stapled, so it opens without a warning. Without them it is signed ad hoc (Apple Silicon
# refuses unsigned code) and the first launch needs "Open Anyway" in System Settings, which the README explains.
set -euo pipefail

out="$1"
version="${2#v}"
here="$(cd "$(dirname "$0")/.." && pwd)"
app="$out/Klemme15.app"

mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
mv "$out/Klemme15" "$app/Contents/MacOS/Klemme15"
# Not next to the program: there macOS signs every file by itself and keeps a text file's signature in extended
# attributes, which the zip leaves out, so the app's signature was broken once unpacked. (EdiabasLib doesn't read this
# file in a single-file build; Klemme15 sets what it needs in code.)
mv "$out/EdiabasLib.config" "$app/Contents/Resources/EdiabasLib.config"

# The icon, from the brand PNG (1024 x 1024), at every size macOS asks for.
iconset="$(mktemp -d)/Klemme15.iconset"
mkdir -p "$iconset"
src="$here/docs/brand/klemme15-icon.png"
for size in 16 32 128 256 512; do
  sips -z "$size" "$size" "$src" --out "$iconset/icon_${size}x${size}.png" > /dev/null
  double=$((size * 2))
  sips -z "$double" "$double" "$src" --out "$iconset/icon_${size}x${size}@2x.png" > /dev/null
done
iconutil -c icns "$iconset" -o "$app/Contents/Resources/Klemme15.icns"

cat > "$app/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key><string>Klemme15</string>
  <key>CFBundleDisplayName</key><string>Klemme15</string>
  <key>CFBundleIdentifier</key><string>io.github.expos-ai.klemme15</string>
  <key>CFBundleExecutable</key><string>Klemme15</string>
  <key>CFBundleIconFile</key><string>Klemme15</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>${version}</string>
  <key>CFBundleVersion</key><string>${version}</string>
  <key>LSMinimumSystemVersion</key><string>12.0</string>
  <key>LSApplicationCategoryType</key><string>public.app-category.utilities</string>
  <key>NSHighResolutionCapable</key><true/>
  <key>NSHumanReadableCopyright</key><string>Copyright (C) 2026 Kindric Castro. GPL-3.0-or-later.</string>
</dict>
</plist>
PLIST

# No extended attributes (quarantine, provenance) in the bundle: zipped, they'd come out as stray "._" files that
# break the signature when the zip is opened with anything but Archive Utility.
xattr -cr "$app"
if [ -n "${MAC_SIGN_IDENTITY:-}" ]; then
  # .NET compiles code at run time and the single-file build unpacks its native libraries, so the hardened runtime
  # needs these three exceptions.
  entitlements="$(mktemp -d)/Klemme15.entitlements"
  cat > "$entitlements" <<ENT
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>com.apple.security.cs.allow-jit</key><true/>
  <key>com.apple.security.cs.allow-unsigned-executable-memory</key><true/>
  <key>com.apple.security.cs.disable-library-validation</key><true/>
</dict>
</plist>
ENT
  codesign --force --deep --options runtime --timestamp --entitlements "$entitlements" --sign "$MAC_SIGN_IDENTITY" "$app"
  codesign --verify --deep --strict "$app"
  if [ -n "${APPLE_ID:-}" ] && [ -n "${APPLE_APP_PASSWORD:-}" ] && [ -n "${APPLE_TEAM_ID:-}" ]; then
    submission="$(mktemp -d)/Klemme15-notarise.zip"
    ditto -c -k --keepParent "$app" "$submission"
    xcrun notarytool submit "$submission" --apple-id "$APPLE_ID" --password "$APPLE_APP_PASSWORD" --team-id "$APPLE_TEAM_ID" --wait
    xcrun stapler staple "$app"
    xcrun stapler validate "$app"
  fi
else
  codesign --force --deep --sign - "$app"
  codesign --verify --deep "$app"
fi
echo "Built $app ($version)"
