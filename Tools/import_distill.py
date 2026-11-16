"""What BM grown produce ferments into (distill_reagent) as "distill" in Resources/Data/items.json.

Usage: python -E Tools/import_distill.py <BlueMoon root> <Unity Resources dir>
The plumbing fermenter turns produce lying on it into potency x 0.25 units of this reagent (fermenter.dm ferment).
"""
import json, os, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

ROOT, RES = sys.argv[1], sys.argv[2]


def main():
    db = DMTypes.load(ROOT)
    path = os.path.join(RES, "Data", "items.json")
    data = json.load(open(path, encoding="utf-8"))
    n = 0
    for it in data["items"]:
        raw = (db.var(it["type"], "distill_reagent") or "").strip() if it["type"].startswith("/obj/item/reagent_containers/food/snacks/grown") else ""
        it["distill"] = raw if raw.startswith("/datum/reagent") else ""
        if it["distill"]:
            n += 1
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, separators=(",", ":"))
    print("distill reagents:", n, "produce")


main()
