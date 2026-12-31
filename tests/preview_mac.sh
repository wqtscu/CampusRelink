#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
root="$PWD/build/ui-preview"
bundle="$root/Preview.app/Contents"
mkdir -p "$bundle/MacOS" "$bundle/Resources" "$root/modules" "$root/tmp" "$root/screenshots"
export TMPDIR="$root/tmp/"
sdk="$(xcrun --sdk macosx --show-sdk-path)"
target="$(uname -m)-apple-macos13"
cp Shared/Art/*.png "$bundle/Resources"
cat > "$bundle/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<plist version="1.0"><dict>
    <key>CFBundleIdentifier</key><string>test.campusrelink.ui</string>
    <key>CFBundleExecutable</key><string>Preview</string>
    <key>CFBundlePackageType</key><string>APPL</string>
    <key>NSHighResolutionCapable</key><true/>
</dict></plist>
PLIST

xcrun clang -isysroot "$sdk" -target "$target" -Os -Wall -Wextra -Werror \
    -c macOS/NativeHTTP/CampusHTTP.c -o "$root/CampusHTTP.o"
xcrun swiftc -sdk "$sdk" -target "$target" -module-cache-path "$root/modules" \
    -warnings-as-errors -D LIGHTLINK_PREVIEW -I macOS/NativeHTTP "$root/CampusHTTP.o" -lcurl \
    macOS/{CampusEngine,CampusModel,CampusPortal,InternetHealth,PortalProfiles,PortalSupport,Storage,Transport,MenuBarIcon,Views}.swift \
    tests/Preview.swift -o "$bundle/MacOS/Preview"
"$bundle/MacOS/Preview" "$root/screenshots"
echo "Preview checks passed. Screenshots in $root/screenshots"
