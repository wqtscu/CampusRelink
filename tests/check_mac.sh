#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."

build=build/mac-checks
native=macOS/NativeHTTP
mkdir -p "$build/tmp"
export TMPDIR="$PWD/$build/tmp/"
sdk="$(xcrun --sdk macosx --show-sdk-path)"
target="$(uname -m)-apple-macos13"
xcrun clang -isysroot "$sdk" -target "$target" -Os -Wall -Wextra -Werror \
    -c "$native/CampusHTTP.c" -o "$build/NativeHTTP.o"
xcrun swiftc -sdk "$sdk" -target "$target" -module-cache-path "$build/modules" \
    -Osize -I "$native" "$build/NativeHTTP.o" -lcurl \
    macOS/{CampusEngine,CampusModel,CampusPortal,InternetHealth,PortalProfiles,PortalSupport,Storage,Transport}.swift \
    tests/CampusChecks.swift -o "$build/CampusChecks"
"$build/CampusChecks" "$PWD/$build/fixtures" "$@"
