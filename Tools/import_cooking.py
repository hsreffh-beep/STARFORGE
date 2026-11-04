"""BlueMoon cooking for STARFORGE: microwave, slicing, rolling pin, food processor, table recipes, food mixtures.

Usage: python -E Tools/import_cooking.py <BlueMoon root> <Unity Resources dir>
Writes Resources/Data/cooking.json:
  microwave: snack -> cooked_type (BM microwave_act; a snack without one turns into a burned mess)
  slice:     snack -> slice_path x slices_num (a sharp item on a table or tray)
  roll:      dough-like snack -> what a rolling pin makes of it (the attackby procs in food/snacks/dough.dm, snacks_pizza.dm)
  processor: /datum/food_processor_process input -> output, time (deciseconds)
  recipes:   /datum/crafting_recipe/food: name, Russian category, result, items and reagents consumed (reqs), tools,
             reagent catalysts, time (deciseconds)
  mixtures:  /datum/chemical_reaction whose on_reaction makes food (tofu, dough, chocolate bar...): reagents used,
             catalysts, the item made per unit of reaction
  bonus:     bonus_reagents a dish gets when it is cooked or crafted
Only what STARFORGE imported (items.json) is kept. EXTRA_ITEMS(db) lists every item path these need, so
import_content exports them. 18+ recipes are left out.
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

ADULT = re.compile(r"(lewd|arous|aphro|cum|semen|breast|penis|genital|crocin|kink|dildo)", re.I)
CAT_RU = {"CAT_BREAD": "Хлеб", "CAT_BURGER": "Бургеры", "CAT_CAKE": "Торты", "CAT_DONUT": "Пончики", "CAT_EGG": "Из яиц",
          "CAT_MEAT": "Мясо", "CAT_MEXICAN": "Мексиканская", "CAT_MISCFOOD": "Разное", "CAT_PASTRY": "Выпечка",
          "CAT_PIE": "Пироги и сладости", "CAT_PIZZA": "Пицца", "CAT_SALAD": "Салаты", "CAT_SEAFOOD": "Морепродукты",
          "CAT_SANDWICH": "Сэндвичи", "CAT_SOUP": "Супы", "CAT_SPAGHETTI": "Паста", "CAT_ICE": "Холодное",
          "CAT_EAST": "Восточная кухня"}
PAIR = re.compile(r"(/(?:obj|datum)/[\w/]+)\s*=\s*([\d.]+)")
SNACKS = "/obj/item/reagent_containers/food/snacks"


def pairs(raw):
    return [(p, float(a)) for p, a in PAIR.findall(raw or "")]


def obj(raw):
    raw = (raw or "").strip()
    return raw if raw.startswith("/obj/item") else ""


def dm_files(root, sub):
    for base in ("code", "modular_bluemoon", "modular_citadel", "modular_sand"):
        d = os.path.join(root, base)
        for dirpath, _, files in os.walk(d):
            if sub in dirpath.replace("\\", "/"):
                for f in files:
                    if f.endswith(".dm"):
                        yield os.path.join(dirpath, f)


def proc_blocks(root, sub, suffix):
    """Bodies of procs named <type>/<suffix>(...) in the files under sub."""
    out = {}
    for f in dm_files(root, sub):
        src = open(f, encoding="utf-8", errors="ignore").read().replace(chr(13) + chr(10), chr(10))
        for m in re.finditer(r"^(/[\w/]+)/%s\([^\n]*\)\n((?:[ \t]+[^\n]*\n|\n)+)" % suffix, src, re.M):
            out[m.group(1)] = m.group(2)
    return out


def collect(db, root):
    S = db.string
    out = {"microwave": [], "slice": [], "roll": [], "processor": [], "recipes": [], "mixtures": [], "bonus": []}
    snacks = sorted(t for t in db.types if t == SNACKS or t.startswith(SNACKS + "/"))
    for t in snacks:
        ct = obj(db.var(t, "cooked_type"))
        if ct:
            out["microwave"].append({"item": t, "cooked": ct})
        sp, n = obj(db.var(t, "slice_path")), int(db.number(db.var(t, "slices_num"), 0) or 0)
        if sp and n > 0:
            out["slice"].append({"item": t, "slice": sp, "count": n})
        br = pairs(db.var(t, "bonus_reagents"))
        if br:
            out["bonus"].append({"item": t, "reagents": [{"id": p, "amount": a} for p, a in br]})
    # rolling pin: "if(istype(I, /obj/item/kitchen/rollingpin)) ... new /obj/item/.../X(loc)"
    for t, body in proc_blocks(root, "food_and_drinks", "attackby").items():
        m = re.search(r"istype\(I, /obj/item/kitchen/rollingpin\)\)(.*?)(?:\n\telse|\Z)", body, re.S)
        made = re.search(r"new\s+(/obj/item/[\w/]+)", m.group(1)) if m else None
        if made:
            out["roll"].append({"item": t, "result": made.group(1)})
    # newer BM: make_processable() { AddElement(/datum/element/processable, TOOL_ROLLINGPIN | TOOL_KNIFE, result, amount, ...) }
    for t, body in proc_blocks(root, "food_and_drinks", "make_processable").items():
        for tool, res, amount in re.findall(r"AddElement\(/datum/element/processable,\s*(TOOL_\w+),\s*(/obj/item/[\w/]+),\s*(\d+)", body):
            if tool == "TOOL_ROLLINGPIN" and not any(r["item"] == t for r in out["roll"]):
                out["roll"].append({"item": t, "result": res})
            elif tool == "TOOL_KNIFE" and not any(s["item"] == t for s in out["slice"]):
                out["slice"].append({"item": t, "slice": res, "count": int(amount)})
    for t in sorted(db.types):
        if t.startswith("/datum/food_processor_process/") and t != "/datum/food_processor_process/mob":
            i, o = obj(db.var(t, "input")), obj(db.var(t, "output"))
            machine = (db.var(t, "required_machine") or "/obj/machinery/processor").strip()
            if i and o and machine == "/obj/machinery/processor":
                out["processor"].append({"input": i, "output": o, "time": int(db.number(db.var(t, "time"), 40) or 40)})
        elif t.startswith("/datum/crafting_recipe/food/"):
            name, res = S(db.var(t, "name")) or "", obj(db.var(t, "result"))
            if not name or not res or ADULT.search(t + " " + name + " " + res):
                continue
            reqs = pairs(db.var(t, "reqs"))
            items = [{"type": p, "amount": int(a)} for p, a in reqs if p.startswith("/obj/")]
            reagents = [{"id": p, "amount": a} for p, a in reqs if p.startswith("/datum/reagent")]
            if not items and not reagents:
                continue
            tools = re.findall(r"(/obj/item/[\w/]+|TOOL_\w+)", db.var(t, "tools") or "")
            cat = (db.var(t, "subcategory") or "").strip()
            out["recipes"].append({"id": t.rsplit("/", 1)[-1], "name": name, "category": CAT_RU.get(cat, "Разное"), "result": res,
                                   "items": items, "reagents": reagents, "tools": [x.replace("TOOL_", "").lower() for x in tools],
                                   "catalysts": [{"id": p, "amount": a} for p, a in pairs(db.var(t, "chem_catalysts"))],
                                   "time": int(db.number(db.var(t, "time"), 30) or 30)})
    reactions = {t: "new " + obj(db.var(t, "resulting_food_path")) for t in db.types
                 if t.startswith("/datum/chemical_reaction/food/") and obj(db.var(t, "resulting_food_path"))}   # newer BM: resulting_food_path
    reactions.update(proc_blocks(root, "food_and_drinks", "on_reaction"))
    for t, body in sorted(reactions.items()):
        made = re.search(r"new\s+(/obj/item/reagent_containers/food/[\w/]+)", body)
        if not t.startswith("/datum/chemical_reaction/") or not made or t not in db.types:
            continue
        req = pairs(db.var(t, "required_reagents"))
        if not req:
            continue
        out["mixtures"].append({"id": t.rsplit("/", 1)[-1], "name": S(db.var(t, "name")) or "", "item": made.group(1),
                                "required": [{"id": p, "amount": a} for p, a in req],
                                "catalysts": [{"id": p, "amount": a} for p, a in pairs(db.var(t, "required_catalysts"))]})
    return out


def EXTRA_ITEMS(db, root):
    """Everything the kitchen can take in or make: recipe ingredients and dishes, what cooking, slicing, rolling and
    processing produce, the food mixtures' items, and the tools (rolling pin, kitchen knife)."""
    c = collect(db, root)
    need = {"/obj/item/kitchen/rollingpin", "/obj/item/kitchen/knife", "/obj/item/reagent_containers/food/snacks/badrecipe",
            "/obj/item/reagent_containers/food/snacks/meat/slab/monkey"}   # the gibber's monkey meat
    for r in c["recipes"]:
        need.add(r["result"])
        need.update(i["type"] for i in r["items"])
        need.update(x for x in r["tools"] if x.startswith("/obj/"))
    for p in c["processor"]:
        need.update((p["input"], p["output"]))
    for r in c["roll"]:
        need.update((r["item"], r["result"]))
    for m in c["mixtures"]:
        need.add(m["item"])
    # one step of cooking or slicing from anything above (raw cutlet -> cutlet, pizza -> slices)
    for _ in range(2):
        for m in c["microwave"]:
            if m["item"] in need:
                need.add(m["cooked"])
        for s in c["slice"]:
            if s["item"] in need:
                need.add(s["slice"])
    for t in list(need):   # plates, wrappers and sticks left after eating (snacks trash)
        trash = obj(db.var(t, "trash"))
        if trash:
            need.add(trash)
    return {t for t in need if t in db.types}


if __name__ == "__main__":
    ROOT, RES = sys.argv[1], sys.argv[2]
    db = DMTypes.load(ROOT)
    c = collect(db, ROOT)
    have = {i["type"] for i in json.load(open(os.path.join(RES, "Data", "items.json"), encoding="utf-8"))["items"]}
    c["microwave"] = [m for m in c["microwave"] if m["item"] in have and m["cooked"] in have]
    c["slice"] = [s for s in c["slice"] if s["item"] in have and s["slice"] in have]
    c["roll"] = [r for r in c["roll"] if r["item"] in have and r["result"] in have]
    c["processor"] = [p for p in c["processor"] if p["input"] in have and p["output"] in have]
    c["mixtures"] = [m for m in c["mixtures"] if m["item"] in have]
    c["bonus"] = [b for b in c["bonus"] if b["item"] in have]
    c["recipes"] = [r for r in c["recipes"] if r["result"] in have and all(i["type"] in have for i in r["items"])]
    with open(os.path.join(RES, "Data", "cooking.json"), "w", encoding="utf-8") as f:
        json.dump(c, f, ensure_ascii=False, indent=1)
    print(" ".join("%s %d" % (k, len(v)) for k, v in c.items()))
