"""BM maintenance trash piles' loot table as data for StationSim.LootPiles.

Usage: python -E Tools/import_loot.py <BlueMoon root> <Unity Resources dir>

Writes Resources/Data/lootpile.json: the /obj/structure/loot_pile/maint loot (structures/loot_pile.dm): the special
outcomes (nothing 50, a mouse 10, mice 5, Tom 1, tentacles 1), yellow gloves 0.5 and the trash cannon notes 0.1 (with
their unique_loot limits), plus every item of GLOB.maintenance_loot with its weight — only items in items.json, 18+
left out (import_randoms clean()).
"""
import json, os, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes
import import_randoms

ROOT, RES = sys.argv[1], sys.argv[2]


def main():
    db = DMTypes.load(ROOT)
    rnd = import_randoms.Randoms(db, ROOT)
    items = {i["type"] for i in json.load(open(os.path.join(RES, "Data", "items.json"), encoding="utf-8"))["items"]}
    out = [{"id": "nothing", "weight": 50.0, "unique": 0}, {"id": "mouse", "weight": 10.0, "unique": 0}, {"id": "mice", "weight": 5.0, "unique": 0},
           {"id": "tom", "weight": 1.0, "unique": 1}, {"id": "tentacles", "weight": 1.0, "unique": 0},
           {"id": "/obj/item/clothing/gloves/color/yellow", "weight": 0.5, "unique": 5},
           {"id": "/obj/item/book/granter/crafting_recipe/trash_cannon", "weight": 0.1, "unique": 1}]
    seen = {o["id"] for o in out}
    for t, w in rnd.maint:
        if t is None or t in seen or not t.startswith("/obj/item") or t not in items or not rnd.clean(t):
            continue
        out.append({"id": t, "weight": w, "unique": 0})
        seen.add(t)
    with open(os.path.join(RES, "Data", "lootpile.json"), "w", encoding="utf-8") as f:
        json.dump({"loot": out}, f, ensure_ascii=False, indent=0)
    print("loot pile table: %d entries" % len(out))


main()
