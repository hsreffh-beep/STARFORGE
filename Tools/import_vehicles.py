"""BlueMoon ridden vehicles for STARFORGE: secways, wheelchairs, the janicart, ATVs, scooters, bicycles...

Usage: python -E Tools/import_vehicles.py <BlueMoon root> <Unity Resources dir>
Writes Resources/Data/vehicles.json:
  type, name, desc, key (key_type, exact type in a hand), delay (riding vehicle_move_delay set in Initialize, 2 by default,
  deciseconds a tile; a human runs at RUN_DELAY 2.5), legs (legs_required), arms (arms_required), armDelay (wheelchairs:
  run_delay × 4 / arms), sprite
and Resources/Sprites/veh_<icon_state>.png: the 4 directions (south, north, east, west) of icons/obj/vehicles.dmi, plus
veh_wheelchair_overlay (the backrest drawn over the rider). Secways keep BM's sprint numbers (charge 150, 0.35 a decisecond,
1 ds a tile while sprinting).
"""
import json, os, re, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes
import dmi as dmi_reader

RUN_DELAY = 2.5   # config/entries/movespeed.txt


def init_delays(root):
    """vehicle_move_delay set in each ridden type's Initialize (D.vehicle_move_delay = X)."""
    out = {}
    d = os.path.join(root, "code/modules/vehicles")
    for dirpath, _, files in os.walk(d):
        for f in files:
            if not f.endswith(".dm"):
                continue
            src = open(os.path.join(dirpath, f), encoding="utf-8", errors="ignore").read()
            for m in re.finditer(r"^(/obj/vehicle/ridden[\w/]*)/Initialize\([^\n]*\)\n((?:[ \t]+[^\n]*\n|\n)+)", src, re.M):
                v = re.search(r"vehicle_move_delay\s*=\s*([\d.]+)\s*$", m.group(2), re.M)
                if v:
                    out[m.group(1)] = float(v.group(1))
    return out


def collect(db, root):
    S = db.string
    delays = init_delays(root)
    out = []
    for t in sorted(db.types):
        if not t.startswith("/obj/vehicle/ridden/") or "lavaboat" in t or "/admin" in t:
            continue
        # the delay set by the type itself, else by the nearest parent's Initialize, else the riding component's 2
        p, delay = t, None
        while p and p.startswith("/obj/vehicle/ridden"):
            if p in delays:
                delay = delays[p]
                break
            p = p.rsplit("/", 1)[0]
        if db.var(t, "normalspeed"):
            delay = float(db.number(db.var(t, "normalspeed"), 2))
        key = (db.var(t, "key_type") or "").strip()
        wheel = t.startswith("/obj/vehicle/ridden/wheelchair")
        out.append({"type": t, "name": S(db.var(t, "name")) or t.rsplit("/", 1)[-1], "desc": (S(db.var(t, "desc")) or "")[:200],
                    "key": key if key.startswith("/obj/item/key") else "",
                    "delay": 2.0 if delay is None else delay, "legs": int(db.number(db.var(t, "legs_required"), 1) or 0),
                    "arms": int(db.number(db.var(t, "arms_required"), 0) or 0),
                    "armDelay": RUN_DELAY * 4 if wheel else 0.0,
                    # secway/relaymove: normalspeed every step, chargespeed while sprinting on its charge
                    "sprintDelay": float(db.number(db.var(t, "chargespeed"), 0) or 0), "charge": float(db.number(db.var(t, "chargemax"), 0) or 0),
                    "regen": float(db.number(db.var(t, "chargerate"), 0) or 0),
                    "sprite": "veh_" + (S(db.var(t, "icon_state")) or "").replace(" ", "_")})
    return out


if __name__ == "__main__":
    ROOT, RES = sys.argv[1], sys.argv[2]
    db = DMTypes.load(ROOT)
    vehicles = collect(db, ROOT)
    im, W, H, st = dmi_reader.read_meta(os.path.join(ROOT, "icons/obj/vehicles.dmi"))
    entries, done = [], set()
    for v in vehicles:
        state = v["sprite"][4:]
        for name in (state, state + "_overlay") if state == "wheelchair" else (state,):
            s = next((x for x in st if x["name"] == name and x["dirs"] >= 4), None)
            if not s or name in done:
                continue
            img = Image.new("RGBA", (W * 4, H))
            for d in range(4):   # BYOND dir order in a .dmi: south, north, east, west
                img.paste(dmi_reader.frame(im, W, H, s["index"] + d).convert("RGBA"), (d * W, 0))
            img.save(os.path.join(RES, "Sprites", "veh_" + name + ".png"))
            entries.append({"name": "veh_" + name, "frameWidth": W, "frameHeight": H, "frames": 4, "fps": 0.0, "source": "BlueMoon icons/obj/vehicles.dmi"})
            done.add(name)
    vehicles = [v for v in vehicles if v["sprite"][4:] in done]
    path = os.path.join(RES, "Data", "sprites.json")
    man = json.load(open(path, encoding="utf-8"))
    names = {e["name"] for e in entries}
    man["sprites"] = [e for e in man["sprites"] if e["name"] not in names] + entries
    with open(path, "w", encoding="utf-8") as f:
        json.dump(man, f, ensure_ascii=False, indent=1)
    with open(os.path.join(RES, "Data", "vehicles.json"), "w", encoding="utf-8") as f:
        json.dump({"vehicles": vehicles}, f, ensure_ascii=False, indent=1)
    print("vehicles", len(vehicles), [(v["type"].rsplit("/", 1)[-1], v["delay"], v["key"].rsplit("/", 1)[-1], v["legs"], v["arms"]) for v in vehicles])
