"""BlueMoon MODsuits for STARFORGE (code/modules/mod): themes, modules and the hand assembly of a suit.

Usage: python -E Tools/import_mod.py <BlueMoon root> <Unity Resources dir>
Writes Resources/Data/mod.json:
  themes:  /datum/mod_theme/* — id, name, desc, skin (default_skin), armor (melee, bullet, laser), complexityMax, cellDrain,
           slowdownInactive / slowdownActive, inbuilt modules, blacklisted modules, plating (the external plating item)
  modules: /obj/item/mod/module/* — type, name, desc, complexity, kind (passive / usable / toggle / active), idle, active and
           use power costs, cooldown (s), removable, incompatible module types
  steps:   the shell's construction steps in order (mod_construction.dm) with what each one waits for
  rules:   activation step time (MOD_ACTIVATION_STEP_TIME), default complexity and drain
Also, for import_content.py: EXTRA_ITEMS (real types: cores, parts, platings, modules) and SYNTHETIC_ITEMS — the items BM
makes at runtime: the shell at every step (mod-construction_<step>), the control unit of each theme and its four pieces,
unsealed and sealed, with their sprites and worn sprites.
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

MOD = "/obj/item/mod"
STEPS = [("start", "core", "MOD core"), ("core", "screwdriver", "отвёртка: закрутить ядро"), ("screwed_core", "helmet", "шлем"),
         ("helmet", "chestplate", "нагрудник"), ("chestplate", "gauntlets", "перчатки"), ("gauntlets", "boots", "ботинки"),
         ("boots", "wrench", "гаечный ключ: закрепить сборку"), ("wrenched_assembly", "screwdriver", "отвёртка: закрутить сборку"),
         ("screwed_assembly", "armor", "внешняя броня (пластины)")]
PIECES = [("helmet", "head", "шлем"), ("chestplate", "suit", "нагрудник"), ("gauntlets", "gloves", "перчатки"), ("boots", "feet", "ботинки")]
KINDS = {"MODULE_PASSIVE": "passive", "MODULE_USABLE": "usable", "MODULE_TOGGLE": "toggle", "MODULE_ACTIVE": "active"}
OBJ_ICONS = ["modular_bluemoon/icons/obj/clothing/modsuit/mod_clothing.dmi", "icons/obj/clothing/modsuit/mod_clothing.dmi"]
MOB_ICONS = ["modular_bluemoon/icons/mob/clothing/modsuit/mod_clothing.dmi", "icons/mob/clothing/modsuit/mod_clothing.dmi"]
CONSTRUCTION = "modular_bluemoon/icons/obj/clothing/modsuit/mod_construction.dmi"


def expr(db, raw, default=0.0):
    """'DEFAULT_CHARGE_DRAIN * 0.3', '1.5 SECONDS', '3' -> number."""
    s = (raw or "").strip()
    if not s:
        return default
    s = s.replace("SECONDS", "* 10").replace("DEFAULT_CHARGE_DRAIN", str(db.defines.get("DEFAULT_CHARGE_DRAIN", "5")))
    s = s.replace("DEFAULT_MAX_COMPLEXITY", str(db.defines.get("DEFAULT_MAX_COMPLEXITY", "18")))
    if not re.fullmatch(r"[\d.\s*/+()-]+", s):
        n = db.number(raw, None)
        return n if n is not None else default
    try:
        return float(eval(s, {"__builtins__": {}}))
    except Exception:
        return default


def types_in(raw):
    return re.findall(r"(/obj/item/mod/module/[\w/]+)", raw or "")


def themes(db):
    out = []
    for t in sorted(db.types):
        if not (t == "/datum/mod_theme" or t.startswith("/datum/mod_theme/")) or t.count("/") > 3:
            continue
        tid = t.rsplit("/", 1)[-1] if t != "/datum/mod_theme" else "standard"
        arm = db.var(t, "armor") or ""
        a = {k: int(m.group(1)) if (m := re.search(k + r"\s*=\s*(\d+)", arm)) else 0 for k in ("MELEE", "BULLET", "LASER")}
        out.append({"id": tid, "type": t, "name": db.string(db.var(t, "name")) or tid, "desc": (db.string(db.var(t, "desc")) or "")[:300],
                    "skin": db.string(db.var(t, "default_skin")) or tid, "armor": [a["MELEE"], a["BULLET"], a["LASER"]],
                    "complexityMax": int(expr(db, db.var(t, "complexity_max"), 18)), "cellDrain": expr(db, db.var(t, "cell_drain"), 5),
                    "slowdownInactive": expr(db, db.var(t, "slowdown_inactive"), 1.1), "slowdownActive": expr(db, db.var(t, "slowdown_active"), 0),
                    "inbuilt": types_in(db.var(t, "inbuilt_modules")), "blacklist": types_in(db.var(t, "module_blacklist")),
                    "plating": MOD + "/construction/armor" + ("" if tid == "standard" else "/" + tid)})
    return out


def modules(db, sfw):
    out = []
    for t in sorted(db.types):
        if not t.startswith(MOD + "/module/"):
            continue
        name = db.string(db.var(t, "name"))
        if not name or not sfw(name, t, db.string(db.var(t, "desc"))):
            continue
        out.append({"type": t, "name": name, "desc": re.sub(r"\s+", " ", db.string(db.var(t, "desc")) or "")[:300],
                    "complexity": int(expr(db, db.var(t, "complexity"), 0)),
                    "kind": KINDS.get((db.var(t, "module_type") or "MODULE_PASSIVE").strip(), "passive"),
                    "idle": expr(db, db.var(t, "idle_power_cost"), 0), "active": expr(db, db.var(t, "active_power_cost"), 0),
                    "use": expr(db, db.var(t, "use_power_cost"), 0), "cooldown": expr(db, db.var(t, "cooldown_time"), 0) / 10.0,
                    "removable": (db.var(t, "removable") or "TRUE").strip() not in ("FALSE", "0"),
                    "incompatible": types_in(db.var(t, "incompatible_modules"))})
    return out


def EXTRA_ITEMS(db):
    return {t for t in db.types if t.startswith((MOD + "/construction", MOD + "/module/", MOD + "/core"))}


def SYNTHETIC_ITEMS(db, root):
    """Items BM builds at runtime, as dicts import_content.py turns into items: type, name, desc, icon/state (inventory and
    floor sprite), slot, wornIcon/wornState, pressureProof, kind."""
    out = []
    prev = MOD + "/construction/shell"
    for step, wants, label in STEPS:
        out.append({"type": MOD + "/construction/shell/" + step, "name": "MOD shell", "desc": "Оболочка MOD. Дальше: " + label + ".",
                    "icon": CONSTRUCTION, "state": "mod-construction_" + step, "slot": "", "kind": "robotics"})
    for th in themes(db):
        skin = th["skin"]
        for sealed in (False, True):
            suf = "-sealed" if sealed else ""
            out.append({"type": MOD + "/control/" + th["id"] + ("/sealed" if sealed else ""), "name": "MOD control unit (" + th["name"] + ")",
                        "desc": th["desc"], "icons": OBJ_ICONS, "state": skin + "-control" + suf, "slot": "back",
                        "wornIcons": MOB_ICONS, "wornState": skin + "-control" + suf, "kind": "robotics"})
            for piece, slot, ru in PIECES:
                out.append({"type": "/obj/item/clothing/" + {"helmet": "head", "chestplate": "suit", "gauntlets": "gloves", "boots": "shoes"}[piece] + "/mod/" + th["id"] + ("/sealed" if sealed else ""),
                            "name": "MOD " + piece + " (" + th["name"] + ")", "desc": "Часть MODsuit: " + ru + ".", "icons": OBJ_ICONS,
                            "state": skin + "-" + piece + suf, "slot": slot, "wornIcons": MOB_ICONS, "wornState": skin + "-" + piece + suf,
                            "pressureProof": sealed, "kind": "clothing"})
    return out


def write(db, res, sfw):
    data = {"themes": themes(db), "modules": modules(db, sfw),
            "steps": [{"step": s, "wants": w, "label": l} for s, w, l in STEPS],
            "rules": {"stepTime": expr(db, db.defines.get("MOD_ACTIVATION_STEP_TIME", "(0.9 SECONDS)").strip("()"), 9) / 10.0,
                      "complexityMax": int(expr(db, "DEFAULT_MAX_COMPLEXITY", 18)), "cellDrain": expr(db, "DEFAULT_CHARGE_DRAIN", 5)}}
    with open(os.path.join(res, "Data", "mod.json"), "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, indent=1)
    return data


if __name__ == "__main__":
    from dm_types import DMTypes
    ROOT, RES = sys.argv[1], sys.argv[2]
    db = DMTypes.load(ROOT)
    d = write(db, RES, lambda *a: True)
    sys.stdout.reconfigure(encoding="utf-8")
    print("themes", [(t["id"], t["skin"], t["complexityMax"], t["slowdownInactive"]) for t in d["themes"]])
    print("modules", len(d["modules"]), [(m["type"].split("/")[-1], m["kind"], m["complexity"], m["idle"], m["active"], m["use"]) for m in d["modules"]][:20])
    print("rules", d["rules"])
