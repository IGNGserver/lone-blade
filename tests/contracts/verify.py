"""Run the v0 checks with the .NET 10 SDK, outside the Unity project."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
scratch = Path(os.getenv("BUILD_SCRATCH_ROOT") or Path.home() / ".build").resolve()
if scratch == ROOT or ROOT in scratch.parents:
    raise SystemExit("Choose a scratch directory outside the workspace")
scratch.mkdir(parents=True, exist_ok=True)
if shutil.disk_usage(scratch).free < 20 * 1024**3:
    raise SystemExit("Contract checks require 20 GiB free on the scratch volume")

with tempfile.TemporaryDirectory(dir=scratch, prefix="contracts-") as folder:
    project = Path(folder) / "ContractTests.csproj"
    project.write_text("""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <LangVersion>9.0</LangVersion>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
</Project>
""", encoding="utf-8")
    for source in (ROOT / "Unity/Assets/Core/Contracts").glob("*.cs"):
        shutil.copy(source, folder)
    shutil.copy(HERE / "ContractTests.cs", folder)
    subprocess.run(["dotnet", "run", "--project", project, "--", HERE / "fixtures"],
                   cwd=folder, check=True, env=dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1"))
