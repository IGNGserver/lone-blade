"""Compile only Contract v0, M1 and the tests, with all output in scratch."""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
import tempfile

here = Path(__file__).resolve().parent
root = here.parents[1]
base = Path.home() / ".build" / "westward-watch"
sdk = base / "unity-native-refactor" / "dotnet"
scratch = Path(os.getenv("BUILD_SCRATCH_ROOT") or base / "gf-w2-sim").resolve()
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
    project.write_text("""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <LangVersion>9.0</LangVersion>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
</Project>
""", encoding="utf-8")
    core = root / "Unity/Assets/Core"
    for source_dir in (core / "Contracts", core / "Sim", here):
        for source in source_dir.glob("*.cs"):
            shutil.copy(source, directory)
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
