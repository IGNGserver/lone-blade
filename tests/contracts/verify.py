"""Build the frozen and Round 2 contracts and optional independent consumers in scratch."""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
import tempfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
CORE = ROOT / "Unity/Assets/Core"


def copy_cs(source, dest):
    files = sorted(source.rglob("*.cs"))
    for path in files:
        target = dest / path.relative_to(source)
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy(path, target)
    return len(files)


def run(work, suite, tests, args, consumer=None):
    folder = work / suite
    folder.mkdir()
    copy_cs(CORE / "Contracts", folder / "Contracts")
    spatial = copy_cs(CORE / "Spatial", folder / "Spatial")
    if consumer:
        copy_cs(CORE / consumer, folder / consumer)
    if not copy_cs(tests, folder / "Tests"):
        raise SystemExit(f"No C# tests in {tests}")

    # A real nested source, compiled by the exact same glob even before M1 lands.
    # The reference outside Spatial makes a missing or top-level-only glob fail.
    probe = folder / "Spatial/GateA/Probe.cs"
    probe.parent.mkdir(parents=True, exist_ok=True)
    probe.write_text("internal static class SpatialProbe { public const int Pixel = "
                     "Westward.Contracts.WorldUnits.Pixel; }\n", encoding="ascii")
    (folder / "RequireSpatial.cs").write_text(
        "internal static class RequireSpatial { public const int Pixel = SpatialProbe.Pixel; }\n",
        encoding="ascii")
    project = folder / f"{suite}.csproj"
    project.write_text("""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <LangVersion>9.0</LangVersion>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="Contracts/**/*.cs;Spatial/**/*.cs;Tests/**/*.cs;RequireSpatial.cs" />
    <Compile Include="Content/**/*.cs;Sim/**/*.cs" />
  </ItemGroup>
</Project>
""", encoding="utf-8")
    subprocess.run(["dotnet", "run", "-c", "Release", "--project", project, "--", *args],
                   cwd=folder, check=True, env=dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1"))
    print(f"PASS {suite}: Contracts + Spatial ({spatial} M1 files + nested compile probe)", flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--with-consumers", action="store_true",
                        help="Also run Content and Sim separately with the same recursive Spatial sources")
    parser.add_argument("--spatial-tests", type=Path,
                        help="M1 console test directory with one Main, compiled only with Contracts + Spatial")
    options = parser.parse_args()
    scratch = Path(os.getenv("BUILD_SCRATCH_ROOT") or Path.home() / ".build").resolve()
    if scratch == ROOT or ROOT in scratch.parents:
        raise SystemExit("Choose a scratch directory outside the workspace")
    scratch.mkdir(parents=True, exist_ok=True)
    if shutil.disk_usage(scratch).free < 20 * 1024**3:
        raise SystemExit("Contract checks require 20 GiB free on the scratch volume")
    with tempfile.TemporaryDirectory(dir=scratch, prefix="contracts-") as folder:
        work = Path(folder)
        fixtures = HERE / "fixtures"
        run(work, "ContractTests", HERE, [fixtures])
        if options.spatial_tests:
            run(work, "SpatialTests", options.spatial_tests.resolve(), [fixtures / "v3"])
        if options.with_consumers:
            run(work, "ContentTests", HERE.parent / "content", [fixtures / "rules-min.json"], "Content")
            run(work, "CoreSimTests", HERE.parent / "core-sim", [fixtures], "Sim")


if __name__ == "__main__":
    main()
