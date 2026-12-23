"""Audit the entire Web surface, including profile, loader, CSS content and credits."""
from pathlib import Path
from runpy import run_path
import sys

root = Path(__file__).resolve().parents[2]
audit = run_path(str(root / "tools/audit-assets.py"))
font = root / "assets/font/lxgw-neo-zhisong.ttf"
cmap = audit["read_ttf_cmap"](font)
files = sorted(p for p in (root / "Web").rglob("*") if p.suffix in (".html", ".css", ".js"))
chars = sorted({c for p in files for c in p.read_text(encoding="utf-8") if ord(c) > 127})
missing = [c for c in chars if ord(c) not in cmap]
print(f"{font.name}: {len(files)} files, {len(chars)} non-ASCII, {len(missing)} missing")
if missing or not chars:
    sys.exit("Font coverage failed: " + "".join(missing))
if "--chars" in sys.argv:
    print("".join(chars))
