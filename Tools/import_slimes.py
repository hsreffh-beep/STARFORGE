"""BlueMoon xenobiology for STARFORGE: slime colours, the mutation table, slime and monkey sprites, extract reactions.

Usage: python -E Tools/import_slimes.py <BlueMoon root> <Unity Resources dir>
Writes Resources/Data/slimes.json and Resources/Sprites/slime_* / monkey_* strips (+ sprites.json):
  colours: name, mutations (the 4 slots of mutation_table), extract item type
  reactions: extract colour, required reagents, results, items spawned by on_reaction ("new /obj/..." in its body),
             spawn_slime / spawn_monkey flags, BM name.
Also importable: EXTRA_ITEMS(root) — extract and monkey cube types import_content should export.
"""
import json, os, re, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import dmi as dmi_reader


def mutation_table(root):
    src = open(os.path.join(root, "code/modules/mob/living/simple_animal/slime/subtypes.dm"), encoding="utf-8", errors="ignore").read()
    table = {}
    for m in re.finditer(r'if\("([a-z ]+)"\)\s*((?:\s*slime_mutation\[\d\] = "[a-z ]+")+)', src):
        table[m.group(1)] = re.findall(r'= "([a-z ]+)"', m.group(2))
    return table


def reactions(root):
    src = open(os.path.join(root, "code/modules/reagents/chemistry/recipes/slime_extracts.dm"), encoding="utf-8", errors="ignore").read()
    blocks = re.split(r"\n(?=/datum/chemical_reaction/slime/)", src)
    defs, procs = {}, {}
    for b in blocks:
        head = b.split("\n", 1)[0].strip()
        m = re.match(r"(/datum/chemical_reaction/slime/[\w]+)(/on_reaction\(.*)?$", head)
        if not m:
            continue
        if m.group(2):
            procs[m.group(1)] = b
        else:
            defs[m.group(1)] = b
    out = []
    for path, b in defs.items():
        cont = re.search(r"required_container\s*=\s*/obj/item/slime_extract/([\w]+)", b)
        if not cont:
            continue
        req = re.findall(r"(/datum/reagent[\w/]*)\s*=\s*([\d.]+)", (re.search(r"required_reagents\s*=\s*list\(([^)]*)\)", b) or [None, ""])[1] if re.search(r"required_reagents\s*=\s*list\(([^)]*)\)", b) else "")
        res = re.findall(r"(/datum/reagent[\w/]*)\s*=\s*([\d.]+)", (re.search(r"results\s*=\s*list\(([^)]*)\)", b).group(1) if re.search(r"results\s*=\s*list\(([^)]*)\)", b) else ""))
        body = procs.get(path, "")
        items = re.findall(r"new\s+(/obj/item/[\w/]+)", body)
        loops = re.search(r"for\(var/i in 1 to (\d+)\)", body)
        name = re.search(r'name\s*=\s*"([^"]+)"', b)
        out.append({"id": path.rsplit("/", 1)[-1], "name": name.group(1) if name else "", "colour": cont.group(1).replace("_", " "),
                    "required": [{"id": r, "amount": float(a)} for r, a in req], "results": [{"id": r, "amount": float(a)} for r, a in res],
                    "items": items, "count": int(loops.group(1)) if loops and items else 1,
                    "slime": "/mob/living/simple_animal/slime" in body, "monkey": "/mob/living/carbon/monkey" in body or "monkey(" in body})
    return out


def EXTRA_ITEMS(root):
    items = {"/obj/item/reagent_containers/food/snacks/cube/monkey", "/obj/item/slime_scanner"}
    for r in reactions(root):
        items.add("/obj/item/slime_extract/" + r["colour"].replace(" ", ""))
        items.update(r["items"])
    for c in mutation_table(root):
        items.add("/obj/item/slime_extract/" + c.replace(" ", ""))
    return items


if __name__ == "__main__":
    ROOT, RES = sys.argv[1], sys.argv[2]
    OUT = os.path.join(RES, "Sprites")
    table = mutation_table(ROOT)
    entries = []
    im, W, H, states = dmi_reader.read_meta(os.path.join(ROOT, "icons/mob/slimes.dmi"))
    by = {s["name"]: s for s in states}

    def strip(name, state, fps):
        s = by.get(state)
        if not s:
            return False
        frames = [dmi_reader.frame(im, W, H, s["index"] + f * s["dirs"]).convert("RGBA") for f in range(s["frames"])]
        img = Image.new("RGBA", (W * len(frames), H))
        for i, f in enumerate(frames):
            img.paste(f, (i * W, 0))
        img.save(os.path.join(OUT, name + ".png"))
        entries.append({"name": name, "frameWidth": W, "frameHeight": H, "frames": len(frames), "fps": fps, "source": "BlueMoon icons/mob/slimes.dmi"})
        return True

    colours = []
    for c, muts in table.items():
        key = c.replace(" ", "_")
        ok = strip("slime_%s_baby" % key, "%s baby slime" % c, 6.0) and strip("slime_%s_adult" % key, "%s adult slime" % c, 6.0)
        strip("slime_%s_dead" % key, "%s baby slime dead" % c, 0.0)
        strip("slime_%s_eat" % key, "%s baby slime eat" % c, 8.0)
        if ok:
            colours.append({"name": c, "mutations": muts, "extract": "/obj/item/slime_extract/" + c.replace(" ", "")})
    mim, mw, mh, mst = dmi_reader.read_meta(os.path.join(ROOT, "icons/mob/monkey.dmi"))
    mby = {s["name"]: s for s in mst}
    for state, name in (("monkey1", "monkey"), ("monkey1_dead", "monkey_dead")):
        s = mby[state]
        frames = [dmi_reader.frame(mim, mw, mh, s["index"] + d).convert("RGBA") for d in range(min(4, s["dirs"]))]
        img = Image.new("RGBA", (mw * len(frames), mh))
        for i, f in enumerate(frames):
            img.paste(f, (i * mw, 0))
        img.save(os.path.join(OUT, name + ".png"))
        entries.append({"name": name, "frameWidth": mw, "frameHeight": mh, "frames": len(frames), "fps": 0.0, "source": "BlueMoon icons/mob/monkey.dmi"})
    path = os.path.join(RES, "Data", "sprites.json")
    man = json.load(open(path, encoding="utf-8"))
    names = {e["name"] for e in entries}
    man["sprites"] = [e for e in man["sprites"] if e["name"] not in names] + entries
    with open(path, "w", encoding="utf-8") as f:
        json.dump(man, f, ensure_ascii=False, indent=1)
    rx = reactions(ROOT)
    with open(os.path.join(RES, "Data", "slimes.json"), "w", encoding="utf-8") as f:
        json.dump({"colours": colours, "reactions": rx}, f, ensure_ascii=False, indent=1)
    print("colours", len(colours), "reactions", len(rx), "with results", sum(1 for r in rx if r["results"]), "with items", sum(1 for r in rx if r["items"]))
