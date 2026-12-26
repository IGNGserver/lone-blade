"""Stage a clean Unity snapshot, build locally or serve only a completed static site."""
import argparse
import functools
import http.server
import os
from pathlib import Path
import re
import shutil
import struct
import subprocess
import tempfile
import threading
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
SCRATCH = Path(os.environ.get("BUILD_SCRATCH_ROOT") or Path.home() / ".build").resolve() / "lone-blade/unity-web"
VERSION = (ROOT / "Unity/ProjectSettings/ProjectVersion.txt").read_text().split()[1]
SHEETS = {
    "actors-hd": "soldier_idle soldier_fire soldier_hit soldier_run soldier_step soldier_roll child_idle child_run child_step",
    "actors_enemies_anim": "en_gun_ en_brk_ en_shd_ en_ldr_",
    "scene_dark_pixel": "dp_shadow_contact dp_brazier dp_scorch_zone",
    "props_ming": "pickup_ammo pickup_bell pickup_shield pickup_wedge pickup_quickbelt",
    "sprites": "cover_wood winch",
    "vfx_ming_fx": "muzzle_0 hit_spark_0 flame_ debris_0 flag_red_",
}
SOUNDS = (
    "combat/shot", "combat/actor_hit", "combat/gate_winch_start", "combat/reload_solved",
    "combat/enemy_warn", "combat/prop_break", "combat/campaign_failed", "gate/gate_slam", "ui/segment_clear"
)
WAVE2 = (
    "combat/afterimage_whoosh", "combat/shot_enemy", "ui/talent_pick", "ui/menu_confirm",
    "bgm/street_alley_tension", "bgm/layer_combat_pulse"
)
FILES = {"LOADER": "*.loader.js", "FRAMEWORK": "*.framework.js", "DATA": "*.data", "WASM": "*.wasm"}


def workspace(label):
    if ROOT == SCRATCH or ROOT in SCRATCH.parents:
        raise SystemExit("Set BUILD_SCRATCH_ROOT outside the repository")
    SCRATCH.mkdir(parents=True, exist_ok=True)
    if shutil.disk_usage(SCRATCH).free < 20 * 1024**3:
        raise SystemExit(f"Less than 20 GiB free on {SCRATCH}")
    return Path(tempfile.mkdtemp(prefix=label + "-", dir=SCRATCH))


def stage(folder):
    project = folder / "Unity"
    for name in ("Packages", "ProjectSettings", "Assets"):
        shutil.copytree(ROOT / "Unity" / name, project / name)
    resources = project / "Assets/Resources"
    # Keep authored assets and their importer GUIDs intact in the build copy.
    def verify(source, folder):
        if source.read_bytes() != (folder / source.name).read_bytes():
            raise ValueError(f"Unity resource differs from {source.name}")

    for name in ("lxgw-neo-zhisong.ttf", "OFL-LXGW-NeoZhiSong.txt"):
        verify(ROOT / "assets/font" / name, project / "Assets/Config")

    frames = []
    for sheet in ["street", "gate", "tower", *SHEETS]:
        png = ROOT / f"assets/art/{sheet}.png"
        verify(png, resources)
        width, height = struct.unpack(">II", png.read_bytes()[16:24])
        if max(width, height) > 2048:
            raise ValueError(f"{sheet} would be resized by Unity")
        if sheet not in SHEETS:
            frames.append(f"{sheet} {sheet} 0 0 {width} {height}")
            continue
        for clip in ET.parse(png.with_suffix(".clip")).getroot():
            key = clip.attrib["A"]
            if not any(key == item or (item.endswith("_") and key.startswith(item))
                       for item in SHEETS[sheet].split()):
                continue
            x, y, w, h = map(int, clip.attrib["B"].split(","))
            if x + w > width or y + h > height:
                raise ValueError(f"Outside texture: {key}")
            frames.append(f"{sheet} {key} {x} {y} {w} {h}")
    if (resources / "frames.txt").read_text(encoding="ascii").splitlines() != frames:
        raise ValueError("Unity frames.txt differs from the source atlases")
    for sound in SOUNDS:
        verify(ROOT / f"assets/audio/{sound}.ogg", resources / "Combat")
    verify(ROOT / "assets/audio/bgm/gate_siege_45s.ogg", resources)
    wave = project / "Assets/Runtime/Audio/Resources/Wave2"
    for sound in WAVE2:
        verify(ROOT / f"assets/audio/{sound}.ogg", wave)
    if {p.stem for p in wave.glob("*.ogg")} != {Path(s).name for s in WAVE2}:
        raise ValueError("Unexpected Wave 2 audio inventory")
    return project


def read_campaign(project, output):
    """Decode the staged Unity fields, including little-endian packed int arrays."""
    import json
    import yaml

    config = project / "Assets/Config"

    def fields(name):
        raw = (config / (name + ".asset")).read_text(encoding="utf-8").split("MonoBehaviour:\n", 1)[1]
        # A numeric-looking blob with leading zeros must not become an octal integer.
        data = yaml.load(raw, Loader=yaml.BaseLoader)
        return {k: v for k, v in data.items() if not k.startswith("m_")}

    def decode(value, key=None):
        if isinstance(value, dict):
            return {k: decode(v, k) for k, v in value.items()}
        if isinstance(value, list):
            return [decode(v) for v in value]
        if key in ("AboveHalf", "BelowHalf", "ChunkIds", "Packets", "HazardIds", "PropIds", "SpawnSlotIds",
                   "FallbackRoomIds", "RelicIds", "SupplyIds", "TierRecoveryPct", "ElevatedRoomIds"):
            return [x for x, in struct.iter_unpack("<i", bytes.fromhex(value))]
        if key in ("CanJump", "CanRide", "Counterable", "Fixed", "BlocksShots", "Enabled", "CriticalFallback",
                   "Duel", "Point", "FireHeld", "UsePressed", "UseHeld", "RollPressed", "PausePressed",
                   "Interrupt", "RollExitBuffered", "SlidePressed", "JumpPressed", "JumpHeld", "UseReleased"):
            return {"0": False, "1": True}[value]
        return json.loads(value)

    rules = fields("GameRules")
    for key, book in (("Enemies", "EnemyBook"), ("Rooms", "RoomBook"), ("Rewards", "RewardBook")):
        guid = yaml.safe_load((config / (book + ".asset.meta")).read_text())["guid"]
        if rules[key]["guid"] != guid:
            raise ValueError(f"Wrong {key} reference")
        rules[key] = fields(book)
    output.write_text(json.dumps(decode(rules)), encoding="utf-8")


def overlay(site):
    shutil.copytree(ROOT / "Web", site, dirs_exist_ok=True)
    shutil.copy(ROOT / "assets/art/gate.png", site)
    for name in ("OFL-LXGW-NeoZhiSong.txt", "OFL-LongCang.txt", "lxgw-neo-zhisong.ttf"):
        shutil.copy(ROOT / "assets/font" / name, site)
    shutil.copy(ROOT / "LICENSE", site / "LICENSE.txt")
    shutil.copy(ROOT / "LICENSE-ASSETS.md", site)


def payload(site):
    names = {}
    for key, pattern in FILES.items():
        matches = list((site / "Build").glob(pattern))
        if len(matches) != 1 or not matches[0].stat().st_size:
            raise SystemExit(f"Expected one uncompressed Build/{pattern} in {site}")
        names[key] = matches[0].name
    return names


def build():
    hub = Path("/Applications/Unity/Hub/Editor") / VERSION / "Unity.app/Contents/MacOS/Unity"
    editor = os.environ.get("UNITY_EDITOR") or shutil.which("Unity") or str(
        hub if hub.is_file() else Path.home() / "Unity/Hub/Editor" / VERSION / "Editor/Unity")
    if not Path(editor).is_file() or not os.access(editor, os.X_OK):
        raise SystemExit(f"Set UNITY_EDITOR to licensed Unity {VERSION} with Web Build Support")
    folder = workspace("build")
    project = stage(folder)
    site = folder / "site"
    log = folder / "editor.log"
    print(f"Unity log: {log}", flush=True)
    result = subprocess.run([editor, "-batchmode", "-nographics", "-quit", "-projectPath", str(project),
                    "-buildTarget", "WebGL", "-executeMethod", "Westward.WebBuild.Build",
                    "-logFile", str(log)], env=dict(os.environ, WATCH_OUTPUT=str(site)))
    if result.returncode:
        detail = log.read_text(encoding="utf-8", errors="replace") if log.is_file() else ""
        reason = "No valid Unity Editor license found" if "No valid Unity Editor license" in detail else "Unity build failed"
        raise SystemExit(f"{reason} (exit {result.returncode}). See {log}")
    names = payload(site)
    prepare_site(site, names, project)
    (SCRATCH / "last-build.txt").write_text(str(site))
    print(f"Web root: {site}")


def bridge_version(project):
    def field(path, key):
        values = re.findall(rf"^  {key}: (\d+)\s*$", (project / "Assets" / path).read_text(), re.M)
        if len(values) != 1:
            raise ValueError(f"Expected one {key} in {path}")
        return int(values[0])

    legacy = field("Watch.unity", "useLegacy")
    if legacy == 1:
        return 1
    revision = field("Config/GameRules.asset", "Revision")
    # Keep the mapping explicit, separate from the profile and metadata revisions.
    by_revision = {2: 2, 3: 3, 4: 4}
    if legacy != 0 or revision not in by_revision:
        raise ValueError(f"Unsupported Watch scene: useLegacy={legacy}, Revision={revision}")
    return by_revision[revision]


def prepare_site(site, names, project):
    stamp_site(site, names, bridge_version(project))


def stamp_site(site, names, version):
    overlay(site)
    # V1 uses the V2 page's explicit readLegacy + positional HUD adapter.
    page = site / "index.html"
    html = page.read_text(encoding="utf-8")
    marker = 'data-bridge="4"'
    if html.count(marker) != 1:
        raise ValueError("Missing or ambiguous HTML bridge marker")
    page.write_text(html.replace(marker, f'data-bridge="{max(2, version)}"'), encoding="utf-8")
    boot = site / "boot.js"
    script = boot.read_text(encoding="utf-8")
    marker = "const requiredBridge = 4;"
    if script.count(marker) != 1:
        raise ValueError("Missing or ambiguous boot.js bridge marker")
    script = script.replace(marker, f"const requiredBridge = {version};")
    for token, name in names.items():
        script = script.replace("{{" + token + "}}", name)
    boot.write_text(script, encoding="utf-8")


class Handler(http.server.SimpleHTTPRequestHandler):
    extensions_map = {**http.server.SimpleHTTPRequestHandler.extensions_map,
                      ".wasm": "application/wasm", ".js": "text/javascript", ".data": "application/octet-stream"}

    def end_headers(self):
        self.send_header("Cache-Control", "no-store")
        super().end_headers()


def serve(port, smoke=False):
    record = SCRATCH / "last-build.txt"
    if not record.is_file():
        raise SystemExit("No completed build. Run web.py build first.")
    site = Path(record.read_text()).resolve()
    if SCRATCH not in site.parents or site.name != "site":
        raise SystemExit("Invalid Web root")
    payload(site)
    with http.server.ThreadingHTTPServer(("127.0.0.1", port), functools.partial(Handler, directory=site)) as server:
        print(f"http://127.0.0.1:{server.server_port}/  ({site})", flush=True)
        if smoke:
            threading.Thread(target=server.serve_forever, daemon=True).start()
            try:
                subprocess.run(["node", str(Path(__file__).with_name("smoke.cjs")),
                                f"http://127.0.0.1:{server.server_port}/"], check=True)
            finally:
                server.shutdown()
        else:
            server.serve_forever()


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("command", choices=["stage", "build", "serve", "test", "browser", "smoke"])
    parser.add_argument("--port", type=int, default=8080)
    args = parser.parse_args()
    if args.command == "stage":
        print(stage(workspace("stage")))
    elif args.command == "build":
        build()
    elif args.command == "smoke":
        serve(0, smoke=True)
    elif args.command == "serve":
        serve(args.port)
    else:
        folder = workspace("test")
        project = stage(folder)
        test = folder / "checks"
        shutil.copytree(project / "Assets/Core", test)
        shutil.copy(Path(__file__).with_name("RunChecks.cs"), test)
        for pattern in ("SliceRules.cs", "SliceSession.cs", "CampaignRun.cs", "Runtime/View/PixelPainter*.cs",
                        "Runtime/Audio/CueRouter*.cs", "Runtime/UI/Round2Hud.cs", "Runtime/UI/Round3Menu.cs", "Runtime/Data/*.cs",
                        "Runtime/Input/BrowserHost.cs"):
            for source in (project / "Assets").glob(pattern):
                shutil.copy(source, test)
        shutil.copy(ROOT / "tests/core-sim/Round2Pilot.cs", test)
        shutil.copy(ROOT / "tests/input/TestBridge.cs", test)
        read_campaign(project, folder / "campaign.json")
        integration = ROOT / "tests/integration"
        for source in integration.rglob("*.cs"):
            target = test / "Integration" / source.relative_to(integration)
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy(source, target)
        shutil.copy(ROOT / "tests/contracts/fixtures/rules-min.json", folder)
        (test / "Checks.csproj").write_text(
            '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework>'
            '<DefineConstants>UNITY_WEBGL</DefineConstants>'
            '<OutputType>Exe</OutputType><LangVersion>9.0</LangVersion><TreatWarningsAsErrors>true</TreatWarningsAsErrors></PropertyGroup></Project>')
        subprocess.run(["dotnet", "run", "--project", str(test), "--", str(project / "Assets/Resources")],
                       cwd=folder, check=True, env=dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1"))
        print(f"Test files: {folder}", flush=True)
        if args.command == "browser":
            site = folder / "fixture"
            names = {key: "test" + pattern[1:] for key, pattern in FILES.items()}
            prepare_site(site, names, project)
            for version in (1, 2, 3):
                stamp_site(site / f"v{version}", names, version)
            with http.server.ThreadingHTTPServer(("127.0.0.1", 0), functools.partial(Handler, directory=site)) as http:
                threading.Thread(target=http.serve_forever, daemon=True).start()
                try:
                    subprocess.run(["node", str(Path(__file__).with_name("browser.cjs")),
                                    f"http://127.0.0.1:{http.server_port}/", str(folder)], check=True)
                finally:
                    http.shutdown()
