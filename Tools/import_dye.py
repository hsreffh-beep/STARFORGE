"""BM washing-machine dyeing as data for StationSim.Washing.

Usage: python -E Tools/import_dye.py <BlueMoon root> <Unity Resources dir>

Writes Resources/Data/dye.json: the dye registry (game/machinery/washing_machine.dm GLOB.dye_registry: registry key →
dye colour → the type whose look a dyed item takes), every item's dying_key (clothes, gloves, sneakers, bedsheets) and
every dye source's dye_color (crayons, stamps...), for the item types in items.json.
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

ROOT, RES = sys.argv[1], sys.argv[2]


def main():
    db = DMTypes.load(ROOT)
    defines = {}
    for line in open(os.path.join(ROOT, "code/__DEFINES/dye_keys.dm"), encoding="utf-8", errors="replace"):
        m = re.match(r'\s*#define\s+(\w+)\s+"([^"]*)"', line)
        if m:
            defines[m.group(1)] = m.group(2)
    src = open(os.path.join(ROOT, "code/game/machinery/washing_machine.dm"), encoding="utf-8", errors="replace").read()
    body = src[src.index("GLOBAL_LIST_INIT(dye_registry"):]
    body = body[:body.index("\n))")]
    registry = []
    for key, inner in re.findall(r"(DYE_REGISTRY_\w+)\s*=\s*list\((.*?)\n\t\)", body, re.S):
        for col, path in re.findall(r"(DYE_\w+)\s*=\s*(/obj/[\w/]+)", inner):
            registry.append({"key": defines.get(key, key), "color": defines.get(col, col), "type": path})
    items = {i["type"] for i in json.load(open(os.path.join(RES, "Data", "items.json"), encoding="utf-8"))["items"]}
    keys, colors = [], []
    for t in sorted(items):
        k = (db.var(t, "dying_key") or "").strip()
        if k in defines:
            keys.append({"type": t, "key": defines[k]})
        c = (db.var(t, "dye_color") or "").strip()
        if c in defines:
            colors.append({"type": t, "color": defines[c]})
    with open(os.path.join(RES, "Data", "dye.json"), "w", encoding="utf-8") as f:
        json.dump({"registry": registry, "keys": keys, "colors": colors}, f, ensure_ascii=False, indent=1)
    print("dye: %d registry entries, %d dyeable, %d dye sources" % (len(registry), len(keys), len(colors)))


main()
