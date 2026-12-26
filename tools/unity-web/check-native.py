"""Read-only checks for the native Watch project. Requires Python 3.10+ and PyYAML."""
import json
from pathlib import Path
import re
import struct

import yaml



PROJECT = Path(__file__).resolve().parents[2] / "Unity"
ASSETS = PROJECT / "Assets"
GUID = re.compile(r"[0-9a-f]{32}")
HEADER = re.compile(r"^--- !u!(\d+) &(-?\d+)(?: stripped)?$", re.M)
IMPORT_IDS = {".cs": 11500000, ".png": 2800000, ".ogg": 8300000, ".txt": 4900000, ".ttf": 12800000}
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
    from web import SOUNDS, WAVE2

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
    font = config / "lxgw-neo-zhisong.ttf"
    require(assets[controller["hudFont"]["guid"]] == font, "Wrong native HUD font")
    importer = yaml.safe_load(font.with_suffix(".ttf.meta").read_text())["TrueTypeFontImporter"]
    require(importer["includeFontData"] == 1 and importer["forceTextureCase"] == -2 and
            importer["fontSize"] == 16 and "LXGW Neo ZhiSong" in importer["fontNames"],
            "Expected a dynamic 16px LXGW font with embedded font data")
    for name in (font.name, "OFL-LXGW-NeoZhiSong.txt"):
        require((config / name).read_bytes() == (PROJECT.parent / "assets/font" / name).read_bytes(),
                f"Native and Web font sources differ: {name}")
    rules = docs[config / "GameRules.asset"][11400000]["MonoBehaviour"]
    require(rules["Revision"] == 4, "Watch must use the Round 3 campaign")
    require([w["WeaponId"] for w in rules["Round3Weapons"]] == [1, 2, 3] and
            [w["Id"] for w in rules["Weapons"]] == [1, 2, 3], "Expected all three V4 weapons")
    web = PROJECT.parent / "Web"
    require((web / "index.html").read_text(encoding="utf-8").count('data-bridge="4"') == 1 and
            (web / "boot.js").read_text(encoding="utf-8").count("const requiredBridge = 4;") == 1,
            "Expected V4 page and loader")
    for key, book in (("Enemies", "EnemyBook"), ("Rooms", "RoomBook"), ("Rewards", "RewardBook")):
        require(assets[rules[key]["guid"]] == config / (book + ".asset"), f"Wrong {key} binding")
    rooms = docs[config / "RoomBook.asset"][11400000]["MonoBehaviour"]["Rooms"]
    require([row["Id"] for row in rooms] == list(range(1, 13)), "Expected ordered campaign rooms")
    layouts = docs[config / "RoomBook.asset"][11400000]["MonoBehaviour"]
    require([r["RoomId"] for r in layouts["Layouts"]] == list(range(1, 13)) and
            all(r["SafeRoute"] and r["Surfaces"] for r in layouts["Layouts"]) and
            sorted(c["ChunkId"] for c in layouts["MapChunks"]) == [1, 3, *range(101, 113)],
            "Missing Round 2 layouts, routes or chunks")
    enemies = docs[config / "EnemyBook.asset"][11400000]["MonoBehaviour"]
    require(sorted(e["EnemyId"] for e in enemies["Motions"]) == list(range(1, 7)) and
            sorted(a["AttackId"] for a in enemies["Volumes"]) == [*range(1, 9), 100, 101],
            "Missing Round 2 motion or attack rows")
    sound = docs[config / "SoundBank.asset"][11400000]["MonoBehaviour"]
    resources = ASSETS / "Resources"
    require(assets[sound["siege"]["guid"]] == resources / "gate_siege_45s.ogg" and
            sorted(assets[cue["guid"]] for cue in sound["cues"]) ==
            sorted(resources / "Combat" / (Path(key).name + ".ogg") for key in SOUNDS), "Wrong SoundBank")
    wave = ASSETS / "Runtime/Audio/Resources/Wave2"
    require(set(ASSETS.rglob("*.ogg")) == {assets[sound["siege"]["guid"]],
            *(assets[cue["guid"]] for cue in sound["cues"]),
            *(wave / (Path(key).name + ".ogg") for key in WAVE2)}, "Unexpected native audio inventory")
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


def mapped_characters(path):
    """Read Unicode cmap 4/12. A segment can contain gaps mapped to .notdef (glyph 0)."""
    data = path.read_bytes()

    def u16(offset):
        return struct.unpack_from(">H", data, offset)[0]

    tables = dict((tag, offset) for tag, _, offset, _ in
                  (struct.unpack_from(">4sIII", data, 12 + i * 16) for i in range(u16(4))))
    cmap = tables[b"cmap"]
    glyphs = u16(tables[b"maxp"] + 4)
    result = set()
    for i in range(u16(cmap + 2)):
        platform, encoding, start = struct.unpack_from(">HHI", data, cmap + 4 + 8 * i)
        if platform != 0 and (platform, encoding) not in ((3, 1), (3, 10)):
            continue
        base = cmap + start
        if u16(base) == 4:
            stride = u16(base + 6)
            for pos in range(base + 14, base + 14 + stride, 2):
                begin = pos + stride + 2
                delta = u16(begin + stride)
                pointer = begin + 2 * stride
                offset = u16(pointer)
                first, last = u16(begin), u16(pos)
                for code in range(first, min(last + 1, 0xffff)):
                    raw = u16(pointer + offset + 2 * (code - first)) if offset else code
                    if (not offset or raw) and 0 < ((raw + delta) & 0xffff) < glyphs:
                        result.add(code)
        elif u16(base) == 12:
            count, = struct.unpack_from(">I", data, base + 12)
            for j in range(count):
                first, last, glyph = struct.unpack_from(">III", data, base + 16 + 12 * j)
                result.update(range(first + (glyph == 0), min(last + 1, first + glyphs - glyph)))
    return result


def check_font():
    root = PROJECT.parent
    cmap = mapped_characters(ASSETS / "Config/lxgw-neo-zhisong.ttf")
    chars = {c for path in (root / "Web").rglob("*") if path.suffix in (".html", ".css", ".js")
             for c in path.read_text(encoding="utf-8-sig") if ord(c) > 127}
    web_count = len(chars)
    samples = json.loads((root / "tests/contracts/fixtures/v3/hud-zh.json").read_text(encoding="utf-8"))
    texts = list(samples["Labels"]) + [row[key] for row in samples["Samples"] for key in ("Text", "Hint")]
    for path in (ASSETS / "Runtime/UI").rglob("*"):
        if path.suffix in (".json", ".txt", ".csv", ".cs"):
            text = path.read_text(encoding="utf-8-sig")
            if path.suffix == ".json":
                text = json.dumps(json.loads(text), ensure_ascii=False)
            if path.suffix == ".cs":
                text = "".join(re.findall(r'"(?:[^"\\]|\\.)*"', text))
            texts.append(text)
    chars.update(c for text in texts for c in text if c.isprintable() and not c.isspace())
    require(not chars.intersection("燧阱"), "Use 烽火台 and 机关区 in visible copy")
    missing = sorted(c for c in chars if ord(c) not in cmap)
    require(web_count and not missing, f"Check HUD font coverage: {missing}")
    print(f"PASS: same native/Web TTF + OFL, {web_count} non-ASCII Web characters, "
          f"{len(chars)} distinct characters including UI and V3 samples, zero missing glyphs")


if __name__ == "__main__":
    check_assets()
    check_frames()
    check_font()
