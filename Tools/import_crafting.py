"""BlueMoon crafting menu for STARFORGE: every /datum/crafting_recipe outside the kitchen (food has its own table recipes).

Usage: python -E Tools/import_crafting.py <BlueMoon root> <Unity Resources dir>   (after import_content.py: items.json)
Writes Resources/Data/crafting.json — recipes: id, name, result, amount (result_amount), category / subcategory (the CAT_*
strings, already Russian in BM), reqs (item types with amounts; stacks count sheets), tools (TOOL_* behaviours or item types),
time (seconds), reagents (needed from containers nearby, skipped by STARFORGE for now). Recipes that need things the game has
no item for, adult ones, and the ones BM hides until learned (always_available = FALSE) are left out.
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

NSFW = re.compile(r"genital|lewd|arous|dildo|buttplug|bdsm|vibrator|fleshlight|condom|bondage|\bsex|fetish|chastity|nsfw|эрот|секс|оргазм|интим", re.I)


def pairs(db, raw):
    out = []
    for path, amount in re.findall(r"(/[\w/]+)\s*=\s*([\d.]+)", raw or ""):
        out.append((path, float(amount)))
    return out


if __name__ == "__main__":
    ROOT, RES = sys.argv[1], sys.argv[2]
    db = DMTypes.load(ROOT)
    items = {i["type"] for i in json.load(open(os.path.join(RES, "Data", "items.json"), encoding="utf-8"))["items"]}

    def have(t):
        return t in items or any(i.startswith(t + "/") for i in items)

    out, skipped = [], 0
    for t in sorted(db.types):
        if not t.startswith("/datum/crafting_recipe/") or t.startswith("/datum/crafting_recipe/food"):
            continue
        name, res = db.string(db.var(t, "name")), (db.var(t, "result") or "").strip()
        if not name or not res.startswith("/obj") or NSFW.search(name + " " + res + " " + t):
            continue
        if (db.var(t, "always_available") or "TRUE").strip() in ("FALSE", "0"):
            continue
        cat = db.string(db.defines.get((db.var(t, "category") or "").strip(), '"' + (db.var(t, "category") or "") + '"')) or "Разное"
        sub = db.string(db.defines.get((db.var(t, "subcategory") or "").strip(), '""')) or ""
        reqs = pairs(db, db.var(t, "reqs"))
        item_reqs = [{"type": p, "amount": int(a)} for p, a in reqs if p.startswith("/obj")]
        reagents = [{"id": p, "amount": a} for p, a in reqs if p.startswith("/datum/reagent")]
        tools = re.findall(r"(TOOL_\w+|/obj/item/[\w/]+)", db.var(t, "tools") or "")
        if not have(res) or not item_reqs or any(not have(r["type"]) for r in item_reqs) or any(x.startswith("/obj") and not have(x) for x in tools):
            skipped += 1
            continue
        time = db.number((db.var(t, "time") or "30").replace("SECONDS", "* 10").strip(), None)
        m = re.match(r"^\s*([\d.]+)\s*SECONDS", db.var(t, "time") or "")
        seconds = float(m.group(1)) if m else (time / 10.0 if time else 3.0)
        out.append({"id": t.rsplit("/", 1)[-1], "name": name, "result": res, "amount": int(db.number(db.var(t, "result_amount"), 1) or 1),
                    "category": cat, "subcategory": sub, "reqs": item_reqs, "reagents": reagents,
                    "tools": [x.replace("TOOL_", "").lower() if x.startswith("TOOL_") else x for x in tools], "time": seconds})
    with open(os.path.join(RES, "Data", "crafting.json"), "w", encoding="utf-8") as f:
        json.dump({"recipes": out}, f, ensure_ascii=False, indent=1)
    sys.stdout.reconfigure(encoding="utf-8")
    cats = {}
    for r in out:
        cats[r["category"]] = cats.get(r["category"], 0) + 1
    print("recipes", len(out), "skipped", skipped, cats)
    print([r for r in out if r["id"] == "mod_core"])
