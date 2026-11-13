"""BlueMoon fauna for STARFORGE: the simple animals of the station and of Lavaland, and the space carp.

Usage: python -E Tools/import_fauna.py <BlueMoon root> <Unity Resources dir>
Writes Resources/Data/fauna.json and Resources/Sprites/fauna_* strips (+ sprites.json):
  defs: type, name (Russian where we have one), role (how it behaves), health (maxHealth), damage (melee_damage_lower /
        upper), speed (tiles a second, from move_to_delay), vision (vision_range / aggro_vision_range), ranged kind,
        sprite strips (living by facing: S N E W, dead), loot (butcher results / loot list, first item)
  spawns: what lives where at round start besides the animals mapped in (station.json "mobs").
The behaviour per role is the simulation's (StationSim.Fauna); the numbers are BM's.
"""
import json, os, re, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import dmi as dmi_reader
from dm_types import DMTypes

SA = "/mob/living/simple_animal/"
# role: hostile (attacks on sight), retaliate (attacks when hurt), pet (follows people, flees when hurt),
#       critter (wanders, runs from people), grazer (wanders, does not run); special: tentacles (goliath), beam (watcher)
FAUNA = {
    "hostile/asteroid/goliath/beast": ("голиаф", "hostile", "tentacles"),
    "hostile/asteroid/goliath/beast/ancient": ("древний голиаф", "hostile", "tentacles"),
    "hostile/asteroid/basilisk/watcher": ("наблюдатель", "hostile", "beam"),
    "hostile/asteroid/basilisk/watcher/magmawing": ("магмовый наблюдатель", "hostile", "beam"),
    "hostile/asteroid/hivelord/legion": ("легион", "hostile", ""),
    "hostile/asteroid/gutlunch/gubbuck": ("габбак", "grazer", ""),
    "hostile/asteroid/gutlunch/guthen": ("гатхен", "grazer", ""),
    "hostile/asteroid/goldgrub": ("золотая личинка", "critter", ""),
    "hostile/carp": ("космический карп", "hostile", ""),
    "mouse": ("мышь", "critter", ""),
    "mouse/brown/Tom": ("Том", "critter", ""),
    "pet/dog/corgi/Ian": ("Иан", "pet", ""),
    "pet/dog/corgi/Lisa/ada": ("Ада", "pet", ""),
    "pet/dog/cheems": ("Чимс", "pet", ""),
    "pet/cat/Runtime": ("Рантайм", "pet", ""),
    "pet/cat/floppa": ("Шлёпа", "pet", ""),
    "pet/fox/Renault": ("Рено", "pet", ""),
    "pet/fox/fennec": ("фенек", "pet", ""),
    "hostile/retaliate/goat": ("козёл Пит", "retaliate", ""),
    "hostile/retaliate/goose": ("гусь", "retaliate", ""),
    "opossum": ("опоссум", "critter", ""),
    "opossum/poppy": ("Поппи", "pet", ""),
    "cockroach": ("таракан", "critter", ""),
    "parrot/Polly": ("Полли", "pet", ""),
    "sloth/paperwork": ("Бумажник", "grazer", ""),
    "hostile/lizard": ("ящерица", "critter", ""),
}
# what else lives where at round start (BM: carp migration around the station, mice in maintenance)
SPAWNS = {
    "space": [{"type": SA + "hostile/carp", "count": 3}],
    "maint": [{"type": SA + "mouse", "count": 6}, {"type": SA + "cockroach", "count": 4}],
    "lavaland": [{"type": SA + "hostile/asteroid/goliath/beast", "count": 5}, {"type": SA + "hostile/asteroid/basilisk/watcher", "count": 3},
                 {"type": SA + "hostile/asteroid/hivelord/legion", "count": 4}, {"type": SA + "hostile/asteroid/goldgrub", "count": 2},
                 {"type": SA + "hostile/asteroid/gutlunch/gubbuck", "count": 2}],
}


from collections import Counter

# simple_animal subtypes that are not animals of the world: machines driven by their own code (bots), player shells
# (drones, constructs' and antagonists' bodies, the ghostly ones), and slimes (their own system, StationSim.Xenobio)
NOT_FAUNA = ("bot", "drone", "revenant", "slaughter", "slime", "astral", "holodeck_monkey", "hostile/construct", "shade",
             "hostile/guardian", "hostile/blob", "hostile/swarmer", "hostile/morph", "hostile/headcrab", "hostile/imp",
             "hostile/jungle/leaper", "hostile/space_dragon", "hostile/alien", "hostile/abductor", "hostile/illusion",
             "hostile/mimic/copy", "hostile/eldritch", "hostile/zombie/nodamage", "pet/plushie")
ADULT = re.compile(r"(lewd|arous|aphro|genital|breast|penis|vagina|succubus|incubus|fetish|kink|horny|sexual)", re.I)
GRAZERS = ("cow", "chicken", "chick", "sheep", "goat", "deer", "pig", "sloth", "kiwi", "turtle", "gutlunch", "rabbit", "pony", "horse", "llama")


def role_of(rel):
    """BM's own tree says how an animal behaves: hostile/retaliate hits back, hostile attacks, pets follow people,
    farm animals graze, the rest (mice, crabs, butterflies...) wander and run from people."""
    if rel.startswith("hostile/retaliate") or "/retaliate" in rel:
        return "retaliate"
    if rel.startswith("hostile"):
        return "grazer" if any(g in rel for g in GRAZERS) else "hostile"
    if rel.startswith("pet"):
        return "pet"
    if any(g in rel.split("/")[0] for g in GRAZERS):
        return "grazer"
    return "critter"


def ranged_of(db, t, N):
    """BM ranged mobs: projectiletype (or casingtype -> its projectile_type), ranged_cooldown_time (deciseconds),
    minimum_distance / retreat_distance (tiles they keep). Damage and its kind come from the projectile."""
    pt = re.findall(r"(/obj/item/projectile[\w/]*)", db.var(t, "projectiletype") or "")
    if not pt:
        casing = re.findall(r"(/obj/item/ammo_casing[\w/]*)", db.var(t, "casingtype") or "")
        if casing:
            pt = re.findall(r"(/obj/item/projectile[\w/]*)", db.var(casing[0], "projectile_type") or "")
    dmg, kind = 10.0, "BRUTE"
    if pt and db.exists(pt[0]):
        dmg = N(pt[0], "damage", 10.0)
        kind = (db.var(pt[0], "damage_type") or "BRUTE").strip()
    if "STAMINA" in kind:
        dmg *= 0.3          # a disabler shot tires more than it hurts
    return {"rangedDamage": round(dmg, 1), "rangedBurn": "BURN" in kind, "rangedCooldown": round(max(N(t, "ranged_cooldown_time", 30.0), 5.0) / 10.0, 2),
            "keepDistance": max(N(t, "minimum_distance", 0.0), N(t, "retreat_distance", 0.0))}


def main():
    root, res = sys.argv[1], sys.argv[2]
    db = DMTypes.load(root)
    out_dir = os.path.join(res, "Sprites")
    entries, defs = [], []

    def S(raw):
        return db.string(raw) if raw else None

    def N(t, name, default=0.0):
        v = db.number(db.var(t, name), None)
        return float(v) if v is not None else default

    cache = {}

    def icon(path):
        if path not in cache:
            cache[path] = dmi_reader.read_meta(os.path.join(root, path))
        return cache[path]

    def delays(path, state):
        im = icon(path)[0]
        desc = im.info.get("Description", "")
        m = re.search(r'state = "%s"\n((?:\t.*\n)*)' % re.escape(state), desc)
        d = re.search(r"delay = ([\d.,]+)", m.group(1)) if m else None
        return [float(v) for v in d.group(1).split(",")] if d else []

    def anim(name, path, state):
        """Each facing's animation frames (BM: frame-major, every dir of frame 0, then of frame 1...)."""
        im, w, h, states = icon(path)
        s = next((q for q in states if q["name"] == state), None)
        if s is None or s["frames"] < 2:
            return 0, 0.0
        dirs = 4 if s["dirs"] >= 4 else 1
        for d in range(dirs):
            img = Image.new("RGBA", (w * s["frames"], h))
            for f in range(s["frames"]):
                img.paste(dmi_reader.frame(im, w, h, s["index"] + f * s["dirs"] + d), (f * w, 0))
            img.save(os.path.join(out_dir, "%s_%d.png" % (name, d)))
            dl = delays(path, state)
            fps = round(10.0 / (sum(dl) / len(dl)), 2) if dl else 4.0
            entries.append({"name": "%s_%d" % (name, d), "frameWidth": w, "frameHeight": h, "frames": s["frames"], "fps": fps, "source": "BlueMoon " + path})
        return s["frames"], fps

    def strip(name, path, state, dirs_wanted):
        im, w, h, states = icon(path)
        s = next((q for q in states if q["name"] == state), None)
        if s is None:
            return None
        # facings in BM order S N E W (dirs 4) or the single picture; the first animation frame of each
        n = min(dirs_wanted, s["dirs"]) if s["dirs"] >= 4 else 1
        frames = [dmi_reader.frame(im, w, h, s["index"] + d) for d in range(n)]
        img = Image.new("RGBA", (w * len(frames), h))
        for i, f in enumerate(frames):
            img.paste(f, (i * w, 0))
        img.save(os.path.join(out_dir, name + ".png"))
        entries.append({"name": name, "frameWidth": w, "frameHeight": h, "frames": len(frames), "fps": 0.0, "source": "BlueMoon " + path})
        return {"sprite": name, "dirs": len(frames), "w": w, "h": h}

    # the hand-tuned ones first (Russian names, goliath tentacles, watcher beam), then every other simple animal of BM:
    # its role from where BM puts it, its numbers from its vars, a ranged attack from its projectile
    todo = [(rel, ru, role, special) for rel, (ru, role, special) in FAUNA.items()]
    known = {SA + rel for rel in FAUNA}
    for t in sorted(db.types):
        if t.startswith(SA) and t not in known and not t.startswith(tuple(SA + x for x in NOT_FAUNA)) and not ADULT.search(t):
            rel = t[len(SA):]
            todo.append((rel, None, role_of(rel), ""))
    skipped = 0
    for rel, ru, role, special in todo:
        t = SA + rel
        if not db.exists(t):
            print("missing", t)
            continue
        path = (db.var(t, "icon") or "").strip().strip("'")
        if not path or not os.path.exists(os.path.join(root, path)):
            skipped += 1
            continue
        try:
            states = [q["name"] for q in icon(path)[3]]
        except Exception:
            skipped += 1
            continue
        live = next((st for st in (S(db.var(t, "icon_living")), S(db.var(t, "icon_state"))) if st and st in states), None)
        if live is None:
            skipped += 1
            continue
        bm_name = S(db.var(t, "name")) or rel
        if ru is None:
            if not bm_name or ADULT.search(bm_name):
                skipped += 1
                continue
            ru = bm_name
        ranged = {}
        if not special and N(t, "ranged", 0.0) >= 1:
            special = "ranged"
            ranged = ranged_of(db, t, N)
        dead = S(db.var(t, "icon_dead"))
        if dead not in states or dead == live:
            dead = live + "_dead" if live + "_dead" in states else None
        key = "fauna_" + re.sub(r"[^a-z0-9]+", "_", rel.lower()).strip("_")
        a = strip(key, path, live, 4)
        d = strip(key + "_dead", path, dead, 1) if dead else None
        frames, fps = anim(key, path, live)
        mtd = N(t, "move_to_delay", 0.0)
        speed = 10.0 / mtd if mtd > 0 else 2.5
        loot = None
        for var in ("butcher_results", "loot"):
            raw = db.var(t, var) or ""
            m = re.search(r"(/obj/item/[\w/]+)", raw)
            if m:
                loot = m.group(1)
                break
        defs.append(dict(ranged, **{"type": t, "name": ru, "bmName": bm_name, "role": role, "special": special,
                     "health": N(t, "maxHealth", 20.0), "damageLow": N(t, "melee_damage_lower", 0.0), "damageHigh": N(t, "melee_damage_upper", 0.0),
                     "speed": round(min(speed, 4.0), 2), "vision": N(t, "aggro_vision_range", N(t, "vision_range", 9.0)),
                     "sprite": a["sprite"], "dirs": a["dirs"], "frames": frames, "fps": fps, "pixelW": a["w"], "pixelH": a["h"], "deadSprite": d["sprite"] if d else "",
                     "loot": loot or "", "space": rel.startswith("hostile/carp") or N(t, "minbodytemp", 1.0) == 0.0}))
    # the goliath's tentacles (BM temp_visual/goliath_tentacle): spawn, wiggle, retract
    for st, nm in (("Goliath_tentacle_spawn", "fauna_tentacle_spawn"), ("Goliath_tentacle_wiggle", "fauna_tentacle_wiggle"), ("Goliath_tentacle_retract", "fauna_tentacle_retract")):
        anim(nm, "icons/mob/lavaland/lavaland_monsters.dmi", st)
    path = os.path.join(res, "Data", "sprites.json")
    man = json.load(open(path, encoding="utf-8"))
    names = {e["name"] for e in entries}
    man["sprites"] = [e for e in man["sprites"] if e["name"] not in names] + entries
    with open(path, "w", encoding="utf-8") as f:
        json.dump(man, f, ensure_ascii=False, indent=1)
    with open(os.path.join(res, "Data", "fauna.json"), "w", encoding="utf-8") as f:
        json.dump({"defs": defs, "spawns": [dict(where=k, **s) for k, l in SPAWNS.items() for s in l]}, f, ensure_ascii=False, indent=1)
    print("fauna", len(defs), "sprites", len(entries), "without a picture", skipped,
          "roles", dict(sorted(Counter(d["role"] for d in defs).items())), "ranged", sum(1 for d in defs if d["special"] == "ranged"))


if __name__ == "__main__":
    main()
