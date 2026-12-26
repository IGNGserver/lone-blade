"""Generate or check the inlined DOM copy of the native encounter vocabulary."""
import json
from pathlib import Path
import re
import sys

root = Path(__file__).resolve().parents[2]
source = (root / "Unity/Assets/Runtime/UI/Round2Text.cs").read_text()
fields = re.findall(r"static readonly string\[\] (\w+) = \{([^{}]+)\};", source)
table = {name: json.loads("[" + values + "]") for name, values in fields}
counts = dict(Districts=3, Rooms=12, Causes=14, Actions=7, Pressure=4, Boss=3, Objectives=7, Special=15,
              Title=4, Pause=5, Options=6, Weapons=3, Effects=8, Guide=6)
for key, count in counts.items():
    for name in (key, key + 'En'):
        if len(table[name]) != count or any(not value and (i != 0 or key not in ('Actions', 'Pressure', 'Objectives'))
                                            for i, value in enumerate(table[name])):
            sys.exit("Incomplete vocabulary: " + name)
if not {'机关区', '毁掉烽火台'} <= set(table['Special'] + table['Objectives']):
    sys.exit('Missing approved labels')
target = root / 'Web/hud.js'
text = target.read_text()
block = "const watchWords = {\n" + ''.join(
    f'  {name}: {json.dumps(values, ensure_ascii=False)},\n' for name, values in table.items()) + "};"
result, changed = re.subn(r'const watchWords = \{\n.*?^\};', lambda _: block, text, flags=re.M | re.S)
if changed != 1:
    sys.exit("Expected a single projection in hud.js")
if result != text:
    if sys.argv[1:] != ['--write']:
        sys.exit("Stale Web vocabulary. Run python3 tests/ui/words.py --write")
    target.write_text(result)
print("PASS", sum(map(len, table.values())), "native and Web entries, zh/en")
