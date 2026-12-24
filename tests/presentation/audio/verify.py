"""Verify the imported Wave 2 files and run the actual audio component against a recording sink."""
from pathlib import Path
import os
import shutil
import struct
import subprocess
import tempfile

import yaml


here = Path(__file__).resolve().parent
root = here.parents[2]
assets = root / "Unity/Assets"
audio = assets / "Runtime/Audio"
bank = audio / "Resources/Wave2"
tracks = {
    "combat/afterimage_whoosh": 16320,
    "combat/shot_enemy": 26880,
    "ui/talent_pick": 27839,
    "ui/menu_confirm": 17280,
    "bgm/street_alley_tension": 2304000,
    "bgm/layer_combat_pulse": 768000,
}


def require(ok, message):
    if not ok:
        raise SystemExit(message)


def inventory():
    credits = (root / "Web/credits.html").read_text(encoding="utf-8")
    for text in ("《向西守望》", "局外人（OUTSIDER）", "https://creativecommons.org/licenses/by/4.0/",
                 "hxsx1016/dora-game", "LICENSE-ASSETS.md"):
        require(text in credits, f"Missing audio attribution: {text}")
    expected = {bank / (Path(stem).name + ".ogg") for stem in tracks}
    require(set(audio.rglob("*.ogg")) == expected, "Expected exactly the six approved Wave 2 clips")
    total = 0
    for stem, samples in tracks.items():
        src = root / "assets/audio" / (stem + ".ogg")
        clip = bank / src.name
        data = clip.read_bytes()
        total += len(data)
        require(data == src.read_bytes(), f"Source mismatch: {stem}")
        require(stem + ".ogg" in credits, f"Missing credit: {stem}")
        header, end = data.find(b"\x01vorbis"), data.rfind(b"OggS")
        require(data.startswith(b"OggS") and 0 < header < end and data[end + 5] & 4 and
                struct.unpack_from("<BI", data, header + 11) == (2, 48000) and
                struct.unpack_from("<Q", data, end + 6)[0] == samples, f"Bad format or duration: {stem}")
        meta = yaml.safe_load(clip.with_suffix(".ogg.meta").read_text())["AudioImporter"]
        settings = meta["defaultSettings"]
        require(meta["forceToMono"] == 0 and meta["3D"] == 0 and settings["preloadAudioData"] == 1 and
                settings["sampleRateSetting"] == 0 and settings["compressionFormat"] == 1 and
                settings["loadType"] == int(stem.startswith("bgm/")), f"Importer mismatch: {stem}")
    print(f"PASS audio inventory: 6 exact originals, {total} bytes, stereo Vorbis 48 kHz, imports and credits",
          flush=True)


def exercise():
    scratch = Path(os.getenv("BUILD_SCRATCH_ROOT") or Path.home() / ".build/lone-blade/gf-round2-m7m8/audio").resolve()
    require(root not in (scratch, *scratch.parents), "Use scratch outside the workspace")
    scratch.mkdir(parents=True, exist_ok=True)
    require(shutil.disk_usage(scratch).free >= 20 * 1024**3, "Need 20 GiB free in scratch")
    env = dict(os.environ, DOTNET_CLI_HOME=str(scratch), DOTNET_CLI_TELEMETRY_OPTOUT="1",
               DOTNET_NOLOGO="1", NUGET_PACKAGES=str(scratch / "packages"))
    sdk = Path.home() / ".build/westward-watch/unity-native-refactor/dotnet"
    if not shutil.which("dotnet") and (sdk / "dotnet").is_file():
        env.update(DOTNET_ROOT=str(sdk), PATH=str(sdk) + os.pathsep + env["PATH"])
    with tempfile.TemporaryDirectory(dir=scratch, prefix="wave2-") as temp:
        folder = Path(temp)
        for src, label in ((assets / "Core", "Core"), (audio, "Runtime"), (here, "Tests")):
            for path in src.rglob("*.cs"):
                dest = folder / label / path.relative_to(src)
                dest.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy(path, dest)
        for src in (root / "tests/core-sim").glob("Round2*.cs"):
            shutil.copy(src, folder)
        project = folder / "AudioChecks.csproj"
        project.write_text("""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <LangVersion>9.0</LangVersion>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <DefineConstants>$(DefineConstants);M4M5_INTEGRATION;AUDIO_CHECKS</DefineConstants>
  </PropertyGroup>
</Project>
""", encoding="utf-8")
        subprocess.run(["dotnet", "run", "-c", "Release", "--project", project, "--", assets],
                       env=env, cwd=folder, check=True)


if __name__ == "__main__":
    inventory()
    exercise()
