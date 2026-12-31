#!/usr/bin/env python3
"""Cross-compile a portable Windows executable using Roslyn and .NET Framework reference assemblies."""
import argparse
import os
from pathlib import Path
import subprocess

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--toolchain", required=True, type=Path, help="folder with dotnet/ and net48/")
parser.add_argument("--makensis", type=Path, help="optional NSIS compiler for the installer")
parser.add_argument("--output", type=Path, help="output directory (default: release/)")
args = parser.parse_args()
root = Path(__file__).resolve().parents[1]
windows = root / "Windows"
art = root / "Shared" / "Art"
output = args.output.resolve() if args.output else root / "release"
output.mkdir(parents=True, exist_ok=True)
toolchain = args.toolchain.resolve()
refs = toolchain / "net48" / "build" / ".NETFramework" / "v4.8"
csc = sorted((toolchain / "dotnet" / "sdk").glob("*/Roslyn/bincore/csc.dll"))[-1]
assemblies = ["mscorlib", "System", "System.Core", "System.Windows.Forms", "System.Drawing",
              "System.Security", "System.Runtime.Serialization", "System.Xml"]
cache = root / "build" / "windows"
cache.mkdir(parents=True, exist_ok=True)
env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_CLI_HOME=str(cache),
           TMPDIR=str(cache) + "/", DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1")
command = [
    toolchain / "dotnet" / ("dotnet.exe" if os.name == "nt" else "dotnet"), csc, "/nologo", "/noconfig", "/nostdlib+", "/target:winexe",
    "/platform:anycpu", "/optimize+", "/deterministic+", "/warnaserror+", "/langversion:7.3",
    "/win32icon:" + str(art / "LightLink.ico"), "/win32manifest:" + str(windows / "app.manifest"),
    "/out:" + str(output / "CampusRelink.exe"),
    *("/reference:" + str(refs / (name + ".dll")) for name in assemblies),
    *("/resource:" + str(path) + ",LightLink." + path.name for path in sorted(art.iterdir()) if path.suffix in (".ico", ".png") and path.name != "LightLink.ico"),
    *sorted(windows.glob("*.cs")),
]
subprocess.run(list(map(str, command)), check=True, env=env)

if args.makensis:
    nsis = args.makensis.resolve()
    resources = nsis.parent.parent / "share" / "nsis"
    if resources.is_dir():
        env["NSISDIR"] = str(resources)
    subprocess.run([str(nsis), "-V2", "-WX", "-INPUTCHARSET", "UTF8",
                    "-DOUT_DIR=" + str(output), str(windows / "Installer.nsi")],
                   check=True, env=env)
