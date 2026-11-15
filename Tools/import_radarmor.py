"""Radiation armour of BM clothing (armor = list(... RAD = N ...)) as a fourth armour value in Resources/Data/items.json.

Usage: python -E Tools/import_radarmor.py <BlueMoon root> <Unity Resources dir>
The content importer writes melee, bullet and laser; this adds RAD (percent) for every clothing item, so radiation
waves are blocked by radiation suits and hoods as in BM rad_act (getarmor(null, RAD)).
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

ROOT, RES = sys.argv[1], sys.argv[2]


def main():
    db = DMTypes.load(ROOT)
    path = os.path.join(RES, "Data", "items.json")
    data = json.load(open(path, encoding="utf-8"))
    n = 0
    for it in data["items"]:
        if it.get("kind") != "clothing":
            continue
        raw = db.var(it["type"], "armor") or ""
        m = re.search(r'["]?RAD["]?\s*=\s*(-?\d+)', raw, re.I)
        rad = int(m.group(1)) if m else 0
        arm = list(it.get("armor") or [0, 0, 0])
        while len(arm) < 3:
            arm.append(0)
        it["armor"] = arm[:3] + [rad]
        if rad:
            n += 1
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, separators=(",", ":"))
    print("rad armour:", n, "clothing items")


main()
