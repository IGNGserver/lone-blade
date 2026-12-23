"""Read-only checks for the native Watch project. Requires Python 3.10+ and PyYAML."""
import json
from pathlib import Path
import re
import runpy
import struct

import yaml


PROJECT = Path(__file__).resolve().parents[2] / "Unity"
ASSETS = PROJECT / "Assets"
GUID = re.compile(r"[0-9a-f]{32}")
HEADER = re.compile(r"^--- !u!(\d+) &(-?\d+)(?: stripped)?$", re.M)
IMPORT_IDS = {".cs": 11500000, ".png": 2800000, ".ogg": 8300000, ".txt": 4900000}
BUILTINS = {"0000000000000000f000000000000000", "0000000000000000e000000000000000"}


def require(ok, message):
    if not ok:
        raise ValueError(message)


def objects(path):
    data = path.read_text(encoding="utf-8-sig")
    headers = HEADER.findall(data)
    docs = list(yaml.safe_load_all(HEADER.sub("---", data)))
    require(headers and len(headers) == len(docs), f"Invalid Unity documents in {path}")
    result = {}
    for (_, file_id), doc in zip(headers, docs):
        key = int(file_id)
        require(key and key not in result and len(doc) == 1, f"Bad document {path} #{key}")
        result[key] = doc
    return result


def mappings(value):
    if isinstance(value, dict):
        yield value
        for child in value.values():
            yield from mappings(child)
    elif isinstance(value, list):
        for child in value:
            yield from mappings(child)


def check_assets():
    assets = {}
    docs = {}
    for path in ASSETS.rglob("*"):
        if path.name.startswith("."):
            continue
        if path.suffix == ".meta":
            require(path.with_suffix("").exists(), f"Orphan {path}")
            continue
        meta = yaml.safe_load(Path(str(path) + ".meta").read_text(encoding="utf-8-sig"))
        guid = str(meta["guid"])
        require(GUID.fullmatch(guid) and guid not in assets and guid not in BUILTINS,
                f"Bad or duplicate GUID {guid} for {path}")
        assets[guid] = path
        if path.suffix in (".unity", ".asset", ".prefab"):
            docs[path] = objects(path)
    for name in ("ProjectSettings", "EditorBuildSettings"):
        path = PROJECT / f"ProjectSettings/{name}.asset"
        docs[path] = objects(path)

    count = 0
    scripts = set()
    for path, file in docs.items():
        for item in mappings(file):
            if "guid" in item:
                guid = str(item["guid"])
                if guid in BUILTINS:
                    require(item.get("type") == 0, f"Invalid built-in {item}")
                    continue
                require(guid in assets, f"Unresolved GUID in {path}: {guid}")
                target = assets[guid]
                if "path" in item:
                    require(PROJECT / item["path"] == target, f"Scene path mismatch: {item}")
                if "fileID" in item:
                    key = item["fileID"]
                    valid = (target in docs and key in docs[target]) or (
                        target.suffix == ".prefab" and key == 100100000) or (
                        key == IMPORT_IDS.get(target.suffix))
                    require(valid, f"Missing external object {item} in {path}")
                    require(item.get("type") == (2 if target.suffix == ".asset" else 3),
                            f"Wrong reference type {item} in {path}")
                count += 1
            elif "fileID" in item and item["fileID"]:
                require(item["fileID"] in file, f"Missing local object {item} in {path}")
                count += 1
            if "m_Script" in item:
                script = assets[item["m_Script"]["guid"]]
                require(script.suffix == ".cs" and re.search(
                    rf"class\s+{script.stem}\s*:\s*(MonoBehaviour|ScriptableObject)\b",
                    script.read_text(encoding="utf-8")), f"Invalid script {script}")
                scripts.add(script.stem)
            if "m_Component" in item:
                for component in item["m_Component"]:
                    target = file[component["component"]["fileID"]]
                    owner = next(iter(target.values()))["m_GameObject"]["fileID"]
                    require(file[owner]["GameObject"] is item, f"Wrong owner {component} in {path}")

    expected = {"WatchPlayer", "WatchInput", "WatchViewport", "BattlefieldView",
                "WatchHud", "WatchAudio", "SpriteCatalog", "SoundBank",
                "GameRulesAsset", "EnemyBookAsset", "RoomBookAsset", "RewardBookAsset"}
    require(expected <= scripts, f"Missing bindings {expected - scripts}")
    config = ASSETS / "Config"
    controller, = (obj for obj in mappings(docs[ASSETS / "Watch.unity"]) if "campaign" in obj)
    require(not controller["useLegacy"] and assets[controller["campaign"]["guid"]] == config / "GameRules.asset",
            "Watch must use the campaign")
    rules = docs[config / "GameRules.asset"][11400000]["MonoBehaviour"]
    for key, book in (("Enemies", "EnemyBook"), ("Rooms", "RoomBook"), ("Rewards", "RewardBook")):
        require(assets[rules[key]["guid"]] == config / (book + ".asset"), f"Wrong {key} binding")
    rooms = docs[config / "RoomBook.asset"][11400000]["MonoBehaviour"]["Rooms"]
    require([row["Id"] for row in rooms] == list(range(1, 13)), "Expected ordered campaign rooms")
    catalog = docs[config / "SpriteCatalog.asset"][11400000]["MonoBehaviour"]
    sheets = [assets[item["guid"]] for item in catalog["sheets"]]
    require(len(sheets) == 9 and set(sheets) == set((ASSETS / "Resources").glob("*.png")) and
            assets[catalog["frames"]["guid"]] == ASSETS / "Resources/frames.txt", "Wrong P1 bindings")
    settings = docs[PROJECT / "ProjectSettings/ProjectSettings.asset"][1]["PlayerSettings"]
    require(settings.get("activeInputHandler") == 1, "Enable the Input System backend")
    packages = json.loads((PROJECT / "Packages/manifest.json").read_text())["dependencies"]
    require(packages.get("com.unity.inputsystem") == "6.7.0", "Check the bundled input version")
    print(f"PASS: {len(assets)} GUIDs, {len(docs)} YAML files, {count} references")


def check_frames():
    root = ASSETS / "Resources"
    sizes = {p.stem: struct.unpack(">II", p.read_bytes()[16:24]) for p in root.glob("*.png")}
    names = set()
    for line in (root / "frames.txt").read_text(encoding="ascii").splitlines():
        sheet, name, *region = line.split()
        x, y, w, h = map(int, region)
        width, height = sizes[sheet]
        require(name not in names and 0 <= x < x + w <= width and 0 <= y < y + h <= height,
                f"Invalid frame {line}")
        names.add(name)
    require(len(names) == 78, "Incomplete P1 manifest")
    print(f"PASS: {len(names)} frames across {len(sizes)} sheets")


def check_web_font():
    root = PROJECT.parent
    cmap = runpy.run_path(str(root / "tools/audit-assets.py"))["read_ttf_cmap"](
        root / "assets/font/lxgw-neo-zhisong.ttf")
    chars = {c for path in (root / "Web").iterdir() if path.suffix in (".html", ".css", ".js")
             for c in path.read_text(encoding="utf-8") if ord(c) > 127}
    missing = sorted(c for c in chars if ord(c) not in cmap)
    require(chars and not missing, f"Check Web font coverage: {missing}")
    print(f"PASS: bundled font covers {len(chars)} non-ASCII Web characters")


if __name__ == "__main__":
    check_assets()
    check_frames()
    check_web_font()
