"""Wave 2 integration checks. --unity-refs adds the three reference builds (no Unity player)."""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
from xml.sax.saxutils import quoteattr

here = Path(__file__).resolve().parent
root = here.parents[1]
shared = Path.home() / ".build/westward-watch/unity-native-refactor"
scratch = Path(os.getenv("BUILD_SCRATCH_ROOT") or Path.home() / ".build/lone-blade/gf-round2-m7m8").resolve()


def check(*args, **changes):
    env = dict(os.environ, BUILD_SCRATCH_ROOT=str(scratch), PYTHONDONTWRITEBYTECODE="1",
               DOTNET_CLI_HOME=str(scratch), NUGET_PACKAGES=str(scratch / "packages"),
               DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
    if not shutil.which("dotnet") and (shared / "dotnet/dotnet").is_file():
        env.update(DOTNET_ROOT=str(shared / "dotnet"), PATH=str(shared / "dotnet") + os.pathsep + env["PATH"])
    for key, name in (("NODE_PATH", "node_modules"), ("PYTHONPATH", "lib"),
                      ("PLAYWRIGHT_BROWSERS_PATH", "browsers")):
        if (shared / name).is_dir():
            env.setdefault(key, str(shared / name))
    env.update(changes)
    subprocess.run(args, cwd=root, env=env, check=True)


def reference_builds(work):
    refs = Path(os.getenv("UNITY_REFS") or shared / "refs").resolve()
    input_dll = Path(os.getenv("UNITY_INPUT_DLL") or shared / "bin/Debug/net10.0/Unity.InputSystem.dll").resolve()
    for path in (refs / "UnityEngine.CoreModule.dll", refs / "UnityEditor.CoreModule.dll",
                 refs / "Unity.Scripting.dll", input_dll):
        if not path.is_file():
            raise SystemExit(f"Missing reference {path.name}. Set UNITY_REFS and UNITY_INPUT_DLL.")
    # Keep the project, bin and obj outside Plastic. Never compile the audio
    # or HUD fixtures' Unity doubles into the actual application assemblies.
    src = root / "Unity/Assets"
    for flavor in ("UNITY_EDITOR", "UNITY_WEBGL", "UNITY_STANDALONE"):
        folder = work / flavor
        folder.mkdir()
        sources = [here.parent / "ui/ViewportChecks.cs"]
        sources.extend(p for p in sorted(src.rglob("*.cs"))
                       if flavor == "UNITY_EDITOR" or "Editor" not in p.relative_to(src).parts)
        libraries = [refs / "UnityEngine.*Module.dll", refs / "Unity.Scripting.dll", input_dll]
        if flavor == "UNITY_EDITOR":
            libraries.append(refs / "UnityEditor.*Module.dll")
        project = folder / "Game.csproj"
        items = [f'<Compile Include={quoteattr(str(p))}/>' for p in sources]
        items.extend(f'<Reference Include={quoteattr(str(p))}/>' for p in libraries)
        project.write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <LangVersion>9.0</LangVersion>
    <DefineConstants>ENABLE_INPUT_SYSTEM;{flavor}</DefineConstants>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>{''.join(items)}</ItemGroup>
</Project>""", encoding="utf-8")
        print(f"{flavor} with {len(sources)} sources", flush=True)
        check("dotnet", "build", project, "--nologo", "-v:q")
        check("dotnet", folder / "bin/Debug/net10.0/Game.dll")


def verify(work, captures):
    trace = work / "hud.jsonl"
    check("node", "--check", "Web/hud.js")
    check(sys.executable, "tests/ui/words.py")
    check(sys.executable, "tests/ui/font-coverage.py")
    check(sys.executable, here / "audio/verify.py")
    check(sys.executable, here / "view/verify.py", *(["--captures"] if captures else []))
    if captures:
        check("node", here / "view/contact-sheet.cjs")
    check(sys.executable, here / "hud/verify.py", HUD_TRACE=str(trace))
    check("node", "tests/ui/ui-fixture.cjs")
    check("node", "tests/ui/round3.cjs")
    check("node", "tests/ui/round2.cjs", HUD_TRACE=str(trace), WATCH_COMPOSITE="1" if captures else "")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity-refs", action="store_true")
    parser.add_argument("--refs-only", action="store_true")
    parser.add_argument("--captures", action="store_true", help="keep paired draw/HUD previews in scratch")
    args = parser.parse_args()
    if scratch == root or root in scratch.parents:
        sys.exit("Set BUILD_SCRATCH_ROOT outside the workspace")
    scratch.mkdir(parents=True, exist_ok=True)
    if shutil.disk_usage(scratch).free < 20 * 1024**3:
        sys.exit("Need 20 GiB free on the scratch volume")
    with tempfile.TemporaryDirectory(dir=scratch, prefix="presentation-") as workdir:
        if args.unity_refs or args.refs_only:
            reference_builds(Path(workdir))
        if not args.refs_only:
            verify(Path(workdir), args.captures)
