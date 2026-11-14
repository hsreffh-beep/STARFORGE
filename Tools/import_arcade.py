"""BM arcade machines as data for StationSim.Arcade.

Usage: python -E Tools/import_arcade.py <BlueMoon root> <Unity Resources dir>

Writes Resources/Data/arcade.json:
  worlds    battle arcade worlds and their difficulty multipliers (arcade/battle.dm all_worlds, __DEFINES/arcades.dm)
  gear      shop gear per world: name, slot, bonus_modifier (arcade/battle_gear.dm)
  adjectives, enemies, actions   enemy names (strings/arcade.json rpg_*)
  prizes    arcade_prize_pool (arcade.dm): item type and pickweight; only items STARFORGE knows, no 18+
"""
import json, os, re, sys

ROOT, RES = sys.argv[1], sys.argv[2]
ADULT = re.compile(r"(lewd|arous|aphro|dildo|buttplug|bdsm|vibrator|fleshlight|chastity|condom|kink|bondage|fetish|semen|erp|genital)", re.I)


def read(rel):
    return open(os.path.join(ROOT, rel), encoding="utf-8", errors="replace").read()


def main():
    defs = dict(re.findall(r'#define (BATTLE_WORLD_\w+) "([^"]+)"', read("code/__DEFINES/arcades.dm")))
    battle = read("code/game/machinery/computer/arcade/battle.dm")
    block = re.search(r"all_worlds = list\((.*?)\)", battle, re.S).group(1)
    worlds = [{"id": defs[k], "mult": float(v)} for k, v in re.findall(r"(BATTLE_WORLD_\w+) = ([\d.]+)", block)]
    gear = []
    text = read("code/game/machinery/computer/arcade/battle_gear.dm")
    tiers = dict(re.findall(r"/datum/battle_arcade_gear/(tier_\d+)\n\tworld_available = (BATTLE_WORLD_\w+)", text))
    for tier, slot, name, slot_def, mod in re.findall(r"/datum/battle_arcade_gear/(tier_\d+)/(weapon|armor)\n\tname = \"([^\"]+)\"\n\tslot = (\w+)\n\tbonus_modifier = ([\d.]+)", text):
        gear.append({"name": name, "slot": slot, "world": defs[tiers[tier]], "bonus": float(mod)})
    strings = json.load(open(os.path.join(ROOT, "strings", "arcade.json"), encoding="utf-8"))
    clean = lambda xs: [x for x in xs if not ADULT.search(x)]
    arcade = read("code/game/machinery/computer/arcade.dm")
    weights = {k: int(v) for k, v in re.findall(r"#define (ARCADE_WEIGHT_\w+) (\d+)", arcade)}
    pool = re.search(r"GLOBAL_LIST_INIT\(arcade_prize_pool, list\((.*?)\n\t*\)\)", arcade, re.S).group(1)
    items = json.load(open(os.path.join(RES, "Data", "items.json"), encoding="utf-8-sig"))
    known = {it["type"] for it in items["items"]}
    prizes = []
    for t, w in re.findall(r"(/obj/[\w/]+)\s*=\s*(ARCADE_WEIGHT_\w+)", pool):
        if t in known and not ADULT.search(t):
            prizes.append({"type": t, "weight": weights[w]})
    out = {"worlds": worlds, "gear": gear, "adjectives": clean(strings["rpg_adjective"]), "enemies": clean(strings["rpg_enemy"]),
           "actions": clean(strings["rpg_action"]), "prizes": prizes}
    with open(os.path.join(RES, "Data", "arcade.json"), "w", encoding="utf-8") as f:
        json.dump(out, f, ensure_ascii=False, indent=1)
    print("arcade: %d worlds, %d gear, %d enemies, %d prizes" % (len(worlds), len(gear), len(out["enemies"]), len(prizes)))


main()
