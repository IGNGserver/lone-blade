"""Compile Contracts, Spatial, Sim and the M2 integration suite, with all output in scratch."""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
import tempfile

here = Path(__file__).resolve().parent
root = here.parents[1]
base = Path.home() / ".build" / "westward-watch"
sdk = Path(os.getenv("DOTNET_ROOT") or base / "unity-native-refactor" / "dotnet")
scratch = Path(os.getenv("BUILD_SCRATCH_ROOT") or base.parent / "lone-blade" / "m4m5").resolve()
if root == scratch or root in scratch.parents:
    raise SystemExit("Choose scratch outside the workspace")
scratch.mkdir(parents=True, exist_ok=True)
if shutil.disk_usage(scratch).free < 20 * 1024**3:
    raise SystemExit("Need 20 GiB free in scratch")
env = dict(os.environ, DOTNET_ROOT=str(sdk), DOTNET_CLI_HOME=str(scratch),
           DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1",
           NUGET_PACKAGES=str(scratch / "packages"), PATH=str(sdk) + os.pathsep + os.environ["PATH"])


def stage(directory):
    directory.mkdir(parents=True, exist_ok=True)
    project = directory / "CoreSimTests.csproj"
    core = root / "Unity/Assets/Core"
    # The independent Sim worker starts with frozen V4 contracts and V3 content.
    integration = "M4M5_INTEGRATION"
    if (core / "Content/SaveSystem.cs").is_file():
        integration += ";ROUND3_CONTENT"
    project.write_text("""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <LangVersion>9.0</LangVersion>
    <DefineConstants>$(DefineConstants);%s</DefineConstants>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
</Project>
""" % integration, encoding="utf-8")
    for source_dir in (core / "Contracts", core / "Spatial", core / "Sim", core / "Content", core / "Input", here):
        for source in sorted(source_dir.rglob("*.cs")):
            dest = directory / source_dir.name / source.relative_to(source_dir)
            dest.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy(source, dest)
    return project


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--stage", action="store_true", help="Print a retained scratch root for dotnet run")
if parser.parse_args().stage:
    folder = Path(tempfile.mkdtemp(dir=scratch, prefix="core-sim-"))
    stage(folder / "tests/core-sim")
    shutil.copytree(here.parent / "contracts/fixtures", folder / "tests/contracts/fixtures")
    print(folder)
else:
    with tempfile.TemporaryDirectory(dir=scratch, prefix="core-sim-") as tmp:
        project = stage(Path(tmp))
        subprocess.run([sdk / "dotnet", "run", "--configuration", "Release", "--project", project,
                        "--", here.parent / "contracts/fixtures"], check=True, cwd=tmp, env=env)
