"""How much of what BM items DO is in STARFORGE: a strict measure, by BM's own code.

Usage: python -E Tools/item_coverage.py [<migration work dir>]      (default D:/BM_migration; writes docs/ITEM_COVERAGE.md)

For every item type in Data/items.json the BM ancestors (the type itself up to, not including, /obj/item) that define
a behaviour proc (attack_self, afterattack, attack, pre_attack, ui_interact, AltClick, process, activate...) are found
in the DM database of the migration (dm/types.json). The item's behaviour is covered when STARFORGE runs that family:
an item kind the simulation handles (food, gun, ammo, organ, medical, sheet, ID, cell, cuffs, baton...), a tool, an
attack_self from uses.json, or a type path the C# code names. Plain clothing (wear, armour) and plain weapons (hit with
force) count as covered by the generic code. Textures: the item's picture, its in-hand look (BM strip or the icon in
the hand), its worn look for clothing with a slot.
"""
import json, os, re, sys
from collections import Counter, defaultdict

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
RES = os.path.join(ROOT, "Assets", "STARFORGE", "Resources")
WORK = sys.argv[1] if len(sys.argv) > 1 else "D:/BM_migration"
BEH = {"attack_self", "afterattack", "attack", "pre_attack", "ui_interact", "ui_act", "attack_obj", "interact", "AltClick", "CtrlClick",
       "process", "activate", "attack_hand", "toggle_mode", "use"}
GENERIC = {"/obj/item/clothing", "/obj/item/melee", "/obj/item/twohanded", "/obj/item/weapon"}   # wear / hit: the generic item code
KIND_OK = {"food", "drink", "gun", "ammo", "organ", "medical", "sheet", "id", "cell", "cuffs", "baton", "spraycan", "mail", "xenoarch", "bodypart", "part", "robotics"}


def main():
    types = json.load(open(os.path.join(WORK, "dm", "types.json"), encoding="utf-8"))
    data = json.load(open(os.path.join(RES, "Data", "items.json"), encoding="utf-8-sig"))
    items = data["items"]
    uses = {u["type"] for u in json.load(open(os.path.join(RES, "Data", "uses.json"), encoding="utf-8"))["uses"]} if os.path.exists(os.path.join(RES, "Data", "uses.json")) else set()
    ih = json.load(open(os.path.join(RES, "Data", "inhands.json"), encoding="utf-8-sig"))
    inhand = {e["type"] for e in ih["items"]}
    pref = set()
    for r, _, fs in os.walk(os.path.join(ROOT, "Assets", "STARFORGE", "Scripts")):
        for f in fs:
            if f.endswith(".cs"):
                pref.update(re.findall(r'"(/obj/item/[\w/]+)', open(os.path.join(r, f), encoding="utf-8-sig", errors="ignore").read()))
    pref = sorted((p for p in pref if p.count("/") >= 3), key=len, reverse=True)

    def chain(t):
        out = []
        while t and t in types and t != "/obj/item":
            out.append(t)
            t = types[t]["parent"]
        return out

    own = covered = 0
    fam = Counter()
    fam_procs = {}
    for i in items:
        t = i["type"]
        beh = [a for a in chain(t) if a not in GENERIC and BEH & set(types[a]["procs"])]
        if not beh:
            continue
        own += 1
        ok = (i["kind"] in KIND_OK or i["tool"] not in ("none", "") or t in uses or (i["kind"] == "clothing" and i.get("wornAlt")) or i.get("storage", 0) > 0
              or any(any(a.startswith(p) for p in pref) for a in beh))
        if ok:
            covered += 1
        else:
            fam[beh[-1]] += 1
            fam_procs[beh[-1]] = sorted(BEH & set(types[beh[-1]]["procs"]))
    worn_need = [i for i in items if i["kind"] == "clothing" and i.get("slot")]
    worn_have = sum(1 for i in worn_need if i.get("worn"))
    pic = sum(1 for i in items if i["s"] >= 0)
    L = ["# Покрытие предметов BM", "",
         "_Создано Tools/item_coverage.py. Строгий замер по коду BM: процедуры поведения каждого предмета и его предков._", "",
         "| | есть | всего | доля |", "|---|---|---|---|",
         "| картинка предмета | %d | %d | %d %% |" % (pic, len(items), 100 * pic // max(1, len(items))),
         "| вид в руке (полоска BM; иначе иконка в руке) | %d свои + %d иконкой | %d | 100 %% |" % (len(inhand & {i['type'] for i in items}), len(items) - len(inhand & {i['type'] for i in items}), len(items)),
         "| вид на теле (одежда со слотом) | %d | %d | %d %% |" % (worn_have, len(worn_need), 100 * worn_have // max(1, len(worn_need))),
         "| своё поведение BM перенесено | %d | %d | %d %% |" % (covered, own, 100 * covered // max(1, own)), "",
         "Предметы без своего поведения в BM (только взять, надеть, ударить) в последнюю строку не входят: у них всё уже есть.", "",
         "## Семейства, чьё поведение ещё не перенесено (по числу предметов)", "",
         "| семейство BM | предметов | процедуры BM |", "|---|---|---|"]
    for f, n in fam.most_common(120):
        L.append("| `%s` | %d | %s |" % (f, n, ", ".join(fam_procs[f])))
    open(os.path.join(ROOT, "docs", "ITEM_COVERAGE.md"), "w", encoding="utf-8", newline="\n").write("\n".join(L) + "\n")
    print("items %d, picture %d, worn %d/%d, own behaviour %d covered of %d (%d%%), families left %d"
          % (len(items), pic, worn_have, len(worn_need), covered, own, 100 * covered // max(1, own), len(fam)))


if __name__ == "__main__":
    main()
