"""BlueMoon traitors for STARFORGE: steal targets (/datum/objective_item/steal) and the InteQ uplink (/datum/uplink_item).

Usage: python -E Tools/import_antag.py <BlueMoon root> <Unity Resources dir>
Writes Resources/Data/antag.json:
  steal:  name (BM's own Russian text), item, alt items, difficulty, excluded jobs
  uplink: name, desc, item, cost (telecrystals), category, restricted roles (BM job titles), limited stock (-1 unlimited);
          only what a traitor uplink sells (purchasable_from has UPLINK_TRAITORS)
Only items that STARFORGE imported (items.json) are kept, so everything bought can be spawned.
Also importable as a module: ANTAG_ITEMS() lists every item path these need (import_content adds them to its export).
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

ADULT = re.compile(r"(lewd|arous|aphro|dildo|buttplug|vibrator|fleshlight|chastity|condom|genital|breast|penis|kink|bdsm|crocin)", re.I)
CATEGORY_RU = {"dangerous": "Оружие", "stealthy_weapons": "Скрытное оружие", "ammo": "Боеприпасы", "explosives": "Взрывчатка",
               "support": "Поддержка", "stealth": "Скрытность", "stealthy_tools": "Скрытность", "device_tools": "Устройства",
               "implants": "Импланты", "role_restricted": "Для профессий", "badass": "Особое", "bundles_TC": "Наборы", "suits": "Костюмы",
               "clothing": "Одежда", "cybernetics": "Кибернетика", "bundles_tc": "Наборы", "inteq": "InteQ", "mod": "MOD-модули"}


UPLINK_FLAGS = {"UPLINK_TRAITORS": 1, "UPLINK_NUKE_OPS": 2, "UPLINK_CLOWN_OPS": 4, "UPLINK_SYNDICATE": 8, "ALL": 0xFFFFFF}


def purchasable(raw):
    """BM purchasable_from (code/__DEFINES/uplink.dm): a bit mask of uplinks; unset is ALL."""
    e = (raw or "ALL").split("//")[0].strip()
    for k, v in UPLINK_FLAGS.items():
        e = re.sub(r"\b%s\b" % k, str(v), e)
    if not re.fullmatch(r"[\d\s|&~()]+", e):
        return UPLINK_FLAGS["ALL"]
    return eval(e, {"__builtins__": {}}) & 0xFFFFFF


def collect(db):
    S = db.string
    steal, uplink = [], []
    for t in sorted(db.types):
        if t.startswith("/datum/objective_item/steal/"):
            item = (db.var(t, "targetitem") or "").strip()
            if not item.startswith("/obj"):
                continue
            alts = re.findall(r"(/obj/[\w/]+)", db.var(t, "altitems") or "")
            excl = re.findall(r'"([^"]+)"', db.var(t, "excludefromjob") or "")
            steal.append({"id": t.rsplit("/", 1)[-1], "name": (S(db.var(t, "name")) or "").rstrip("."), "item": item, "alt": alts,
                          "difficulty": db.number(db.var(t, "difficulty"), 5), "exclude": excl})
        elif t.startswith("/datum/uplink_item/") and t.count("/") >= 4:
            item = (db.var(t, "item") or "").strip()
            name = S(db.var(t, "name")) or ""
            if not item.startswith("/obj") or not name or ADULT.search(t + " " + name + " " + item):
                continue
            if not purchasable(db.var(t, "purchasable_from")) & UPLINK_FLAGS["UPLINK_TRAITORS"]:
                continue   # a traitor's uplink is UPLINK_TRAITORS (uplink_devices.dm); nuke-op and clown-op gear stays out
            cat = t.split("/")[3]
            roles = re.findall(r'"([^"]+)"', db.var(t, "restricted_roles") or "")
            uplink.append({"id": t.rsplit("/", 1)[-1], "name": name, "desc": re.sub(r"\s+", " ", S(db.var(t, "desc")) or "")[:220],
                           "item": item, "cost": int(db.number(db.var(t, "cost"), 1)), "category": CATEGORY_RU.get(cat, cat),
                           "roles": roles, "stock": int(db.number(db.var(t, "limited_stock"), -1))})
    return steal, uplink


def ANTAG_ITEMS(db):
    steal, uplink = collect(db)
    out = set()
    for s in steal:
        out.add(s["item"])
        out.update(s["alt"])
    for u in uplink:
        out.add(u["item"])
    return out


if __name__ == "__main__":
    ROOT, RES = sys.argv[1], sys.argv[2]
    db = DMTypes.load(ROOT)
    steal, uplink = collect(db)
    have = {i["type"] for i in json.load(open(os.path.join(RES, "Data", "items.json"), encoding="utf-8"))["items"]}
    steal = [s for s in steal if s["item"] in have]
    for s in steal:
        s["alt"] = [a for a in s["alt"] if a in have]
    uplink = [u for u in uplink if u["item"] in have and u["cost"] > 0]
    with open(os.path.join(RES, "Data", "antag.json"), "w", encoding="utf-8") as f:
        json.dump({"steal": steal, "uplink": uplink}, f, ensure_ascii=False, indent=1)
    print("steal targets", len(steal), "uplink items", len(uplink), sorted({u["category"] for u in uplink}))
