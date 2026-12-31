#!/usr/bin/env python3
"""Build the campus-only macOS app. No installer changes are made."""
import argparse
import os
from pathlib import Path
import plistlib
import shutil
import subprocess
from zipfile import ZIP_DEFLATED, ZipFile

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--sign", default="-", help="codesign identity, or - for local ad hoc use")
parser.add_argument("--preview", action="store_true")
parser.add_argument("--app-parent", type=Path, help="optionally stage the app in a local non-iCloud directory")
args = parser.parse_args()

root = Path(__file__).resolve().parents[1]
mac = root / "macOS"
art = root / "Shared" / "Art"
build = root / "build" / ("mac-preview" if args.preview else "mac")
app = (args.app_parent or build).resolve() / ("校园续连预览.app" if args.preview else "校园续连.app")
contents = app / "Contents"
bin_dir = contents / "MacOS"
resources = contents / "Resources"
for directory in [bin_dir, resources, build / "module-cache", build / "tmp"]:
    directory.mkdir(parents=True, exist_ok=True)
env = dict(os.environ, TMPDIR=str(build / "tmp") + "/")

def run(*command):
    subprocess.run([str(item) for item in command], check=True, env=env)

plist = {
    "CFBundleIdentifier": "app.campusguard.desktop" + (".preview" if args.preview else ""),
    "CFBundleName": "校园续连",
    "CFBundleDisplayName": "校园续连",
    "CFBundleExecutable": "LightLink",
    "CFBundlePackageType": "APPL",
    "CFBundleShortVersionString": "1.0.13",
    "CFBundleVersion": "63",
    "CFBundleIconFile": "CampusRelink.icns",
    "LSMinimumSystemVersion": "13.0",
    "NSLocationUsageDescription": "识别当前 Wi-Fi，用于匹配已保存的校园网。",
    "NSLocationWhenInUseUsageDescription": "识别当前 Wi-Fi，用于匹配已保存的校园网。",
    "NSLocalNetworkUsageDescription": "与当前校园网认证服务器通信。",
    "NSHighResolutionCapable": True,
}
(contents / "Info.plist").write_bytes(plistlib.dumps(plist))

for name in ("mark", "offline", "weak", "good", "tray-offline", "tray-weak", "tray-good"):
    shutil.copyfile(art / (name + ".png"), resources / (name + ".png"))
(resources / "LightLink.icns").unlink(missing_ok=True)
shutil.copyfile(art / "CampusRelink.icns", resources / "CampusRelink.icns")

sdk = subprocess.check_output(["xcrun", "--sdk", "macosx", "--show-sdk-path"], text=True).strip()
files = sorted(mac.glob("*.swift"))
native_http = mac / "NativeHTTP"
parts = []
for architecture in ("arm64", "x86_64"):
    part = build / ("LightLink-" + architecture)
    target = architecture + "-apple-macos13"
    http_object = build / ("CampusHTTP-" + architecture + ".o")
    run("xcrun", "clang", "-isysroot", sdk, "-target", target, "-Os", "-Wall", "-Wextra", "-Werror",
        "-c", native_http / "CampusHTTP.c", "-o", http_object)
    run("xcrun", "swiftc", "-sdk", sdk, "-target", target,
        "-Osize", "-whole-module-optimization", "-module-cache-path", build / "module-cache",
        "-warnings-as-errors", *(["-D", "LIGHTLINK_PREVIEW"] if args.preview else []),
        "-I", native_http, *files, http_object, "-lcurl", "-o", part)
    run("strip", "-x", part)
    parts.append(part)
run("lipo", "-create", *parts, "-output", bin_dir / "LightLink")
for attribute in ("com.apple.FinderInfo", "com.apple.ResourceFork"):
    subprocess.run(["xattr", "-r", "-d", attribute, str(app)], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, env=env)
run("codesign", "--force", "--sign", args.sign, "--timestamp=none", app)
run("codesign", "--verify", "--deep", "--strict", app)
if not args.preview:
    (root / "release").mkdir(exist_ok=True)
    with ZipFile(root / "release" / "CampusRelink-macOS.zip", "w", ZIP_DEFLATED, compresslevel=9) as archive:
        for file in sorted(app.rglob("*")):
            if file.is_file():
                archive.write(file, file.relative_to(app.parent))
print(app)
