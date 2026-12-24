"""Compile the real V3 painter and M1–5 simulation. Keep all output outside Plastic."""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
import tempfile


HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
ASSETS = ROOT / "Unity/Assets"
args = argparse.ArgumentParser(description=__doc__)
args.add_argument("--captures", action="store_true", help="keep representative draw calls in scratch")
options = args.parse_args()
scratch = Path(os.getenv("BUILD_SCRATCH_ROOT") or Path.home() / ".build/lone-blade/gf-round2-m7m8/view").resolve()
if scratch == ROOT or ROOT in scratch.parents:
    raise SystemExit("Set BUILD_SCRATCH_ROOT outside the workspace")
scratch.mkdir(parents=True, exist_ok=True)
if shutil.disk_usage(scratch).free < 20 * 1024**3:
    raise SystemExit("Need 20 GiB free on the local scratch volume")
sdk = Path(os.getenv("DOTNET_ROOT") or Path.home() / ".build/westward-watch/unity-native-refactor/dotnet")
env = dict(os.environ, DOTNET_CLI_HOME=str(scratch), NUGET_PACKAGES=str(scratch / "packages"),
           DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
if (sdk / "dotnet").is_file():
    env.update(DOTNET_ROOT=str(sdk), PATH=str(sdk) + os.pathsep + env["PATH"])

with tempfile.TemporaryDirectory(dir=scratch, prefix="painter-") as work:
    folder = Path(work)
    project = folder / "Painter.csproj"
    project.write_text("""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <LangVersion>9.0</LangVersion>
    <DefineConstants>$(DefineConstants);M4M5_INTEGRATION</DefineConstants>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
</Project>
""", encoding="utf-8")
    for group in ("Contracts", "Content", "Spatial", "Sim", "Input"):
        shutil.copytree(ASSETS / "Core" / group, folder / group, ignore=shutil.ignore_patterns("*.meta"))
    for source in [*(ASSETS / "Runtime/View").glob("PixelPainter*.cs"),
                   *(ASSETS / "Runtime/Audio").glob("CueRouter*.cs"),
                   ASSETS / "Runtime/UI/Round2Hud.cs",
                   *(ROOT / "tests/core-sim").glob("Round2*.cs"), *HERE.glob("*.cs")]:
        shutil.copy(source, folder)
    command = ["dotnet", "run", "--configuration", "Release", "--project", project, "--", ROOT]
    if options.captures:
        capture = scratch / "frames"
        capture.mkdir(exist_ok=True)
        command.append(capture)
    subprocess.run(command, cwd=folder, env=env, check=True)
