"""Audit both HUDs, fixture strings, CSS content, loader, profile and credits."""
import json
from pathlib import Path
import re
from runpy import run_path
import sys

root = Path(__file__).resolve().parents[2]
shared = Path.home() / ".build/westward-watch/unity-native-refactor/lib"
if shared.is_dir():
    sys.path.append(str(shared))  # PyYAML used by the shared native verifier.
audit = run_path(str(root / "tools/unity-web/check-native.py"))
font = root / "assets/font/lxgw-neo-zhisong.ttf"
if font.read_bytes() != (root / "Unity/Assets/Config" / font.name).read_bytes():
    sys.exit("Web and native font sources differ")
cmap = audit["mapped_characters"](font)  # Excludes glyph 0 and gaps within cmap ranges.
files = [p for folder in ("Web", "Unity/Assets/Runtime/UI")
         for p in (root / folder).rglob("*") if p.suffix in (".html", ".css", ".js", ".cs", ".json", ".txt")]
files.append(root / "tests/contracts/fixtures/v3/hud-zh.json")
used = set()
for path in files:
    text = path.read_text(encoding="utf-8-sig")
    if path.suffix == ".cs":
        text = "".join(re.findall(r'"(?:[^"\\]|\\.)*"', text))
    if path.suffix == ".json":
        text = json.dumps(json.loads(text), ensure_ascii=False)
    text = re.sub(r"\\u([0-9a-fA-F]{4})", lambda m: chr(int(m[1], 16)), text)
    used.update(c for c in text if ord(c) >= 32)
    if set(text).intersection("燧阱"):
        sys.exit(f"Use 烽火台 and 机关区 in {path.relative_to(root)}")
chars = sorted(used)
missing = [c for c in chars if ord(c) not in cmap]
print(f"{font.name}: {len(files)} files, {len(chars)} characters, {len(missing)} missing")
if missing or not chars:
    sys.exit("Font coverage failed: " + "".join(missing))
if "--chars" in sys.argv:
    print("".join(c for c in chars if ord(c) > 127))
