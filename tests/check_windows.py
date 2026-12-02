"""Run the portable authentication engine fixtures against a local .NET SDK."""
import argparse
import json
import os
from pathlib import Path
import subprocess

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("dotnet_dir", type=Path)
args = parser.parse_args()
root = Path(__file__).resolve().parents[1]
sdk = args.dotnet_dir.resolve()
compiler = sorted((sdk / "sdk").glob("*/Roslyn/bincore/csc.dll"))[-1]
framework = sorted((sdk / "packs" / "Microsoft.NETCore.App.Ref").glob("8.*/ref/net8.0"))[-1]
app = root / "build/tests/WindowsChecks.dll"
app.parent.mkdir(parents=True, exist_ok=True)
env = dict(os.environ, DOTNET_CLI_HOME=str(app.parent), DOTNET_CLI_TELEMETRY_OPTOUT="1")
sources = [root / "Windows" / name for name in ["CampusEngine.cs", "Portal.cs", "Profiles.cs"]]
command = [sdk / ("dotnet.exe" if os.name == "nt" else "dotnet"), compiler, "/nologo", "/nostdlib+", "/target:exe", "/warnaserror+",
           "/out:" + str(app), *("/r:" + str(p) for p in framework.glob("*.dll")),
           *sources, root / "tests/WindowsChecks.cs"]
subprocess.run(list(map(str, command)), check=True, env=env)
app.with_suffix(".runtimeconfig.json").write_text(json.dumps(
    {"runtimeOptions": {"tfm": "net8.0", "framework": {"name": "Microsoft.NETCore.App", "version": "8.0.0"}}}))
subprocess.run([str(command[0]), str(app)], check=True, env=env)
