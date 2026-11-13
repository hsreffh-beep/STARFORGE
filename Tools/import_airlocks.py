"""Airlock assemblies of BlueMoon (code/game/objects/structures/door_assembly.dm, door_assembly_types.dm).

Usage: python -E Tools/import_airlocks.py <BlueMoon root> <Unity Resources dir>
Writes Resources/Data/airlocks.json and Resources/Sprites/fx_doorasm_<key>_<1..3> (+ sprites.json):
  assemblies: assembly type -> airlock type, glass airlock type, material and amount, sprite key, name;
  airlocks: airlock type -> its assemblytype (what taking it apart leaves).
The sprite of a stage is BM's update_overlays: the icon's "construction" state, its "fill_construction" overlay and
the overlays file's "panel_c1..3" (wires, electronics).
"""
import json, os, re, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import dmi as dmi_reader
from dm_types import DMTypes


def main():
    root, res = sys.argv[1], sys.argv[2]
    db = DMTypes.load(root)
    out_dir = os.path.join(res, "Sprites")
    S = lambda raw: db.string(raw) if raw else None
    P = lambda raw: (re.search(r"(/obj/[\w/]+)", raw or "") or [None, None])[1] if raw else None
    cache = {}

    def state(icon, name):
        if icon not in cache:
            p = os.path.join(root, icon)
            cache[icon] = dmi_reader.read_meta(p) if os.path.exists(p) else None
        meta = cache[icon]
        if meta is None:
            return None
        im, w, h, states = meta
        s = next((q for q in states if q["name"] == name), None)
        return dmi_reader.frame(im, w, h, s["index"]) if s else None

    entries, assemblies, keys = [], {}, {}
    for t in sorted(db.types):
        if not t.startswith("/obj/structure/door_assembly"):
            continue
        icon = (db.var(t, "icon") or "").strip().strip("'")
        ov = (db.var(t, "overlays_file") or "").strip().strip("'")
        if not icon:
            continue
        key = re.sub(r"[^a-z0-9]+", "_", os.path.splitext(icon)[0].split("airlocks/")[-1].lower()).strip("_")
        if key not in keys:
            base = state(icon, "construction")
            if base is None:
                continue
            fill = state(icon, "fill_construction")
            ok = True
            for st in (1, 2, 3):
                img = base.copy()
                if fill is not None:
                    img.alpha_composite(fill)
                panel = state(ov, "panel_c%d" % st) if ov else None
                if panel is not None:
                    img.alpha_composite(panel)
                name = "fx_doorasm_%s_%d" % (key, st)
                img.save(os.path.join(out_dir, name + ".png"))
                entries.append({"name": name, "frameWidth": img.width, "frameHeight": img.height, "frames": 1, "fps": 0.0, "source": "BlueMoon " + icon})
            keys[key] = icon
        assemblies[t] = {"type": t, "airlock": P(db.var(t, "airlock_type")) or "/obj/machinery/door/airlock",
                         "glassAirlock": P(db.var(t, "glass_type")) or "", "material": P(db.var(t, "material_type")) or "/obj/item/stack/sheet/metal",
                         "amount": int(db.number(db.var(t, "material_amt"), 4) or 4), "sprite": "fx_doorasm_" + key, "name": S(db.var(t, "name")) or "airlock assembly"}
    # BM firelock_frame: icon_state "frame[constructionStep]" (1 panel open .. 4 no circuit)
    for st in (1, 2, 3, 4):
        img = state("icons/obj/doors/Doorfire.dmi", "frame%d" % st)
        if img is not None:
            name = "fx_firelock_frame_%d" % st
            img.save(os.path.join(out_dir, name + ".png"))
            entries.append({"name": name, "frameWidth": img.width, "frameHeight": img.height, "frames": 1, "fps": 0.0, "source": "BlueMoon icons/obj/doors/Doorfire.dmi"})
    airlocks = {}
    for t in sorted(db.types):
        if t.startswith("/obj/machinery/door/airlock"):
            a = P(db.var(t, "assemblytype"))
            if a:
                airlocks[t] = a
    path = os.path.join(res, "Data", "sprites.json")
    man = json.load(open(path, encoding="utf-8"))
    names = {e["name"] for e in entries}
    man["sprites"] = [e for e in man["sprites"] if e["name"] not in names] + entries
    with open(path, "w", encoding="utf-8") as f:
        json.dump(man, f, ensure_ascii=False, indent=1)
    with open(os.path.join(res, "Data", "airlocks.json"), "w", encoding="utf-8") as f:
        json.dump({"assemblies": list(assemblies.values()), "airlocks": [{"type": k, "assembly": v} for k, v in airlocks.items()]}, f, ensure_ascii=False, indent=0)
    print("assemblies %d, sprite sets %d, airlocks with an assembly %d" % (len(assemblies), len(keys), len(airlocks)))


if __name__ == "__main__":
    main()
