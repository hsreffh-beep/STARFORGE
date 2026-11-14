"""BM item materials (custom_materials) as data for the recycler (StationSim.Recycler).

Usage: python -E Tools/import_materials.py <BlueMoon root> <Unity Resources dir>

Writes Resources/Data/materials.json: for every item type in items.json that has custom_materials, its material
amounts (cm³: 2000 is one sheet, MINERAL_MATERIAL_AMOUNT), per material id (iron, glass, silver, gold, diamond,
plasma, uranium, bananium, titanium, plastic, bluespace). Defines like MINERAL_MATERIAL_AMOUNT are resolved.
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

ROOT, RES = sys.argv[1], sys.argv[2]
MATS = ("iron", "glass", "silver", "gold", "diamond", "plasma", "uranium", "bananium", "titanium", "plastic", "bluespace")


def amount(db, expr):
    expr = expr.strip()
    v = db.number(expr)
    if v is not None:
        return float(v)
    m = re.match(r"^\(?\s*([\w.]+)\s*([*/])\s*([\w.]+)\s*\)?$", expr)
    if m:
        a, b = db.number(m.group(1)), db.number(m.group(3))
        if a is not None and b is not None:
            return float(a) * float(b) if m.group(2) == "*" else float(a) / float(b)
    return 0.0


def main():
    db = DMTypes.load(ROOT)
    items = [i["type"] for i in json.load(open(os.path.join(RES, "Data", "items.json"), encoding="utf-8"))["items"]]
    out = []
    for t in items:
        raw = db.var(t, "custom_materials") or ""
        mats = {}
        for mat, expr in re.findall(r"/datum/material/(\w+)\s*=\s*([\w.]+(?:\s*[*/]\s*[\w.]+)?)", raw):
            if mat in MATS:
                v = amount(db, expr)
                if v > 0:
                    mats[mat] = mats.get(mat, 0) + v
        if mats:
            out.append({"type": t, "mats": [{"id": k, "amount": int(round(v))} for k, v in sorted(mats.items())]})
    with open(os.path.join(RES, "Data", "materials.json"), "w", encoding="utf-8") as f:
        json.dump({"items": out}, f, ensure_ascii=False, indent=0)
    print("materials: %d items" % len(out))


main()
