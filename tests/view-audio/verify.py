"""Verify the paired catalog and run the pure C# tests outside the Unity workspace."""
import os
from pathlib import Path
import re
import shutil
import struct
import subprocess
import tempfile
import xml.etree.ElementTree as ET

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
ASSETS = ROOT / "Unity/Assets"
RESOURCES = ASSETS / "Resources"
SHEETS = {
    "street": (), "gate": (), "tower": (),
    "actors-hd": ("soldier_idle", "soldier_fire", "soldier_hit", "soldier_run", "soldier_step",
                  "soldier_roll", "child_idle", "child_run", "child_step"),
    "actors_enemies_anim": ("en_gun_", "en_brk_", "en_shd_", "en_ldr_"),
    "scene_dark_pixel": ("dp_shadow_contact", "dp_brazier", "dp_scorch_zone"),
    "props_ming": ("pickup_ammo", "pickup_bell", "pickup_shield", "pickup_wedge", "pickup_quickbelt"),
    "sprites": ("cover_wood", "winch"),
    "vfx_ming_fx": ("muzzle_0", "hit_spark_0", "flame_", "debris_0", "flag_red_"),
}


def inventory(pattern, expected):
    actual = {p.relative_to(RESOURCES).as_posix() for p in RESOURCES.rglob(pattern)}
    if actual != expected:
        raise SystemExit(f"{pattern} missing {sorted(expected - actual)}, extra {sorted(actual - expected)}")


def check_manifest():
    art = ROOT / "assets/art"
    inventory("*.png", {name + ".png" for name in SHEETS})
    expected = []
    for sheet, selection in SHEETS.items():
        png = (art / (sheet + ".png")).read_bytes()
        if png != (RESOURCES / (sheet + ".png")).read_bytes():
            raise SystemExit("PNG source mismatch for " + sheet)
        width, height = struct.unpack_from(">II", png, 16)
        if not png.startswith(b"\x89PNG\r\n\x1a\n") or max(width, height) > 2048:
            raise SystemExit("Invalid PNG or import size for " + sheet)
        if not selection:
            if (width, height) != (640, 360):
                raise SystemExit("Wrong background size for " + sheet)
            expected.append(f"{sheet} {sheet} 0 0 640 360")
            continue
        for node in ET.parse(art / (sheet + ".clip")).getroot():
            key = node.attrib["A"]
            if not any(key == item or (item.endswith("_") and key.startswith(item)) for item in selection):
                continue
            x, y, w, h = map(int, node.attrib["B"].split(","))
            if not (0 <= x < x + w <= width and 0 <= y < y + h <= height):
                raise SystemExit("Invalid clip bounds for " + key)
            expected.append(f"{sheet} {key} {x} {y} {w} {h}")
    if len(expected) != 78 or len({row.split()[1] for row in expected}) != 78:
        raise SystemExit("Expected 78 unique P1 keys")
    data = ("\n".join(expected) + "\n").encode("ascii")
    for path in (HERE / "p1-manifest.txt", RESOURCES / "frames.txt"):
        if path.read_bytes() != data:
            rows = path.read_bytes().splitlines()
            for index, row in enumerate(expected):
                if index >= len(rows) or rows[index] != row.encode("ascii"):
                    raise SystemExit(f"{path} row {index + 1} expected {row}")
            raise SystemExit(f"{path} extra rows or line ending mismatch")
    print("PASS: P1 atlas, 78 unique rows, 9 exact PNG copies, XML order and rectangles", flush=True)


def check_audio():
    # Source stem and final PCM granule, in samples per channel.
    expected = set()
    bindings = {}
    for line in (HERE / "audio-manifest.txt").read_text(encoding="ascii").splitlines():
        stem, samples = line.split()
        source = ROOT / "assets/audio" / (stem + ".ogg")
        relative = source.name if stem.startswith("bgm/") else "Combat/" + source.name
        if relative in expected:
            raise SystemExit("Duplicate audio key " + relative)
        expected.add(relative)
        data = source.read_bytes()
        if data != (RESOURCES / relative).read_bytes():
            raise SystemExit("Audio source mismatch for " + relative)
        meta = (RESOURCES / (relative + ".meta")).read_text(encoding="utf-8-sig")
        guid = re.search(r"^guid: ([0-9a-f]{32})$", meta, re.M)
        if not guid or guid[1] in bindings:
            raise SystemExit("Missing or duplicate audio GUID for " + relative)
        bindings[guid[1]] = relative
        header = data.find(b"\x01vorbis")
        end = data.rfind(b"OggS")
        if (not data.startswith(b"OggS") or header < 0 or end <= header or not data[end + 5] & 4
                or struct.unpack_from("<BI", data, header + 11) != (2, 48000)
                or struct.unpack_from("<Q", data, end + 6)[0] != int(samples)):
            raise SystemExit("Invalid stereo 48 kHz Vorbis or duration for " + relative)
    inventory("*.ogg", expected)
    bank = (ASSETS / "Config/SoundBank.asset").read_text(encoding="utf-8-sig")
    music, effects = bank.split("  cues:", 1)
    ref = r"fileID: 8300000, guid: ([0-9a-f]{32})"
    for section, wanted in ((music, {"gate_siege_45s.ogg"}), (effects, expected - {"gate_siege_45s.ogg"})):
        names = [bindings.get(guid, guid) for guid in re.findall(ref, section)]
        if set(names) != wanted or len(names) != len(wanted):
            raise SystemExit(f"SoundBank missing {wanted - set(names)}, bound {names}")
    print(f"PASS: {len(expected)} exact OGG copies, stereo 48 kHz Vorbis and final granules", flush=True)


check_manifest()
check_audio()
scratch = Path(os.getenv("BUILD_SCRATCH_ROOT") or Path.home() / ".build/westward-watch/gf-w2-viewaudio").resolve()
if scratch == ROOT or ROOT in scratch.parents:
    raise SystemExit("Use an external BUILD_SCRATCH_ROOT")
scratch.mkdir(parents=True, exist_ok=True)
if shutil.disk_usage(scratch).free < 20 * 1024**3:
    raise SystemExit("Need at least 20 GiB free on the scratch volume")
with tempfile.TemporaryDirectory(dir=scratch, prefix="view-audio-") as work:
    project = Path(work) / "ViewAudioTests.csproj"
    project.write_text("""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <LangVersion>9.0</LangVersion>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
</Project>
""", encoding="ascii")
    for source in (ASSETS / "Core/Contracts/FrameContracts.cs", ASSETS / "Core/Contracts/EventContracts.cs",
                   ASSETS / "Runtime/View/PixelPainter.cs", ASSETS / "Runtime/Audio/CueRouter.cs",
                   HERE / "ViewAudioTests.cs"):
        shutil.copy(source, work)
    env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_CLI_HOME=str(scratch),
               NUGET_PACKAGES=str(scratch / "packages"))
    sdk = Path.home() / ".build/westward-watch/unity-native-refactor/dotnet"
    if not shutil.which("dotnet") and (sdk / "dotnet").is_file():
        env.update(DOTNET_ROOT=str(sdk), PATH=str(sdk) + os.pathsep + env["PATH"])
    subprocess.run(["dotnet", "run", "--project", project, "--", ROOT], cwd=work, check=True, env=env)
