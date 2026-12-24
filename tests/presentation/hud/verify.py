"""M8 model, presentation and V3 dispatch tests. No Unity installation or workspace output."""
from pathlib import Path
import json
import os
import shutil
import struct
import subprocess
import tempfile

here = Path(__file__).resolve().parent
root = here.parents[2]
scratch = Path(os.getenv("BUILD_SCRATCH_ROOT") or Path.home() / ".build/lone-blade/gf-round2-m7m8").resolve()
if scratch == root or root in scratch.parents:
    raise SystemExit("Choose scratch outside the workspace")
scratch.mkdir(parents=True, exist_ok=True)
if shutil.disk_usage(scratch).free < 20 * 1024**3:
    raise SystemExit("M8 needs at least 20 GiB free in scratch")
env = dict(os.environ, DOTNET_NOLOGO="1", DOTNET_CLI_TELEMETRY_OPTOUT="1",
           DOTNET_CLI_HOME=str(scratch), NUGET_PACKAGES=str(scratch / "packages"))
sdk = Path.home() / ".build/westward-watch/unity-native-refactor/dotnet"
if not shutil.which("dotnet") and (sdk / "dotnet").is_file():
    env.update(DOTNET_ROOT=str(sdk), PATH=str(sdk) + os.pathsep + env["PATH"])
if env.get("HUD_TRACE"):
    trace = Path(env["HUD_TRACE"]).resolve()
    if scratch not in trace.parents:
        raise SystemExit("Place HUD_TRACE in BUILD_SCRATCH_ROOT")
    trace.parent.mkdir(parents=True, exist_ok=True)
    env["HUD_TRACE"] = str(trace)


def measure(labels):
    """Check the recorded label text against the shipped TrueType advances, before rasterization."""
    font = (root / "Unity/Assets/Config/lxgw-neo-zhisong.ttf").read_bytes()
    def u16(pos):
        return struct.unpack_from(">H", font, pos)[0]

    tables = {tag: off for tag, _, off, _ in
              (struct.unpack_from(">4sIII", font, 12 + i * 16) for i in range(u16(4)))}
    em = u16(tables[b"head"] + 18)
    metrics = u16(tables[b"hhea"] + 34)
    cmap = tables[b"cmap"]
    # LXGW ships a Windows Unicode BMP format 4 cmap.
    offset, = (off for p, enc, off in (struct.unpack_from(">HHI", font, cmap + 4 + 8*i)
                                       for i in range(u16(cmap + 2))) if (p, enc) == (3, 1))
    base = cmap + offset
    if u16(base) != 4:
        raise ValueError("Expected LXGW Unicode BMP cmap format 4")
    stride = u16(base + 6)
    widths = {}
    for end in range(base + 14, base + 14 + stride, 2):
        begin = end + stride + 2
        pointer = begin + 2 * stride
        first, delta, shift = u16(begin), u16(begin + stride), u16(pointer)
        for cp in range(first, min(65535, u16(end) + 1)):
            raw = u16(pointer + shift + 2 * (cp-first)) if shift else cp
            glyph = (raw + delta) & 65535
            if (not shift or raw) and glyph:
                widths[chr(cp)] = u16(tables[b"hmtx"] + 4 * min(metrics - 1, glyph))
    for label in labels:
        lines = label["text"].split("\n")
        size = label["size"]
        width = max(sum(widths[c] for c in line) * size / em for line in lines)
        if width > label["width"] or len(lines) * size > label["height"]:
            raise ValueError(f"Native text exceeds its box, width {width:.1f}, {label}")
    print(f"PASS M8 {len(labels)} label samples fit at nominal LXGW advances, no missing glyph")


with tempfile.TemporaryDirectory(dir=scratch, prefix="native-hud-") as directory:
    work = Path(directory)
    project = work / "HudChecks.csproj"
    project.write_text("""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <LangVersion>9.0</LangVersion>
    <DefineConstants>$(DefineConstants);M4M5_INTEGRATION;$(Flavor)</DefineConstants>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
</Project>
""", encoding="utf-8")
    core = root / "Unity/Assets/Core"
    ui = root / "Unity/Assets/Runtime/UI"
    for folder in ("Contracts", "Spatial", "Sim", "Content", "Input"):
        for source in (core / folder).rglob("*.cs"):
            target = work / source.relative_to(core)
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy(source, target)
    for source in [core / "GateRun.cs", *ui.glob("*.cs"), *here.glob("*.cs"),
                   *(root / "tests/core-sim").glob("Round2*.cs")]:
        shutil.copy(source, work / source.name)

    fixture = root / "tests/contracts/fixtures/v3/hud-zh.json"
    for flavor in ("UNITY_EDITOR", "UNITY_WEBGL"):
        subprocess.run(["dotnet", "run", "-c", "Release", "--project", project,
                        f"-p:Flavor={flavor}", "--", fixture], env=env, cwd=work, check=True)
    measure(json.loads((work / "labels.json").read_text(encoding="utf-8")))
