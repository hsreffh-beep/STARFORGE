"""More of BlueMoon's character setup: facial hair, underwear, undershirts, socks, hair gradients, body markings.

Usage: python -E Tools/import_appearance.py <BlueMoon root> <Unity Resources dir>
Reads the /datum/sprite_accessory subtypes (code/modules/mob/dead/new_player/sprite_accessories) and writes
Resources/Characters/app/*.png (4-direction strips, S,N,E,W) and Resources/Data/appearance.json.
Body markings are composed from their per-limb states (BM mam_body_markings, colour-matrixed).
Only everyday clothing: nothing lewd or 18+ is exported.
"""
import json, os, re, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes
import dmi as dmi_reader

ROOT, RES = sys.argv[1], sys.argv[2]
OUT = os.path.join(RES, "Characters", "app")
os.makedirs(OUT, exist_ok=True)
db = DMTypes.load(ROOT)
_dmi = {}
SKIP = re.compile(r"thong|lewd|lace|fishnet|string|garter|latex|bikini|lingerie|stocking|thigh|pantyhose|bra\b|strap|leotard|swimsuit|binder|panties|tight|fishnet|harness|chastity|crotch|mankini|slutty|sexy|shibari|rope|baby-doll|groin|gloss|tube top|midriff|weight|hyper|nipple|breast|butt", re.I)


def frame(icon, state, d):
    if icon not in _dmi:
        path = os.path.join(ROOT, icon)
        try:
            im, w, h, states = dmi_reader.read_meta(path) if os.path.isfile(path) else (None, 0, 0, [])
            _dmi[icon] = (im.convert("RGBA") if im else None, w, h, {s["name"]: s for s in states})
        except Exception:
            _dmi[icon] = (None, 0, 0, {})
    im, w, h, states = _dmi[icon]
    s = states.get(state)
    if im is None or s is None or w != 32 or h != 32:
        return None
    return dmi_reader.frame(im, w, h, s["index"] + min(d, s["dirs"] - 1))


def strip(icon, state):
    fr = [frame(icon, state, d) for d in range(4)]
    if any(f is None for f in fr):
        return None
    img = Image.new("RGBA", (128, 32))
    for d, f in enumerate(fr):
        img.paste(f, (d * 32, 0))
    return img if img.getbbox() else None


def S(v):
    return db.string(v) if v else None


def subtypes(base):
    return [t for t in sorted(db.types) if t.startswith(base + "/")]


saved = {}


def save(group, img):
    name = "app/%s_%d" % (group, len([k for k in saved if k.startswith("app/" + group + "_")]))
    img.save(os.path.join(RES, "Characters", name + ".png"))
    saved[name] = 1
    return name


def simple(group, base, default_icon=None):
    out, seen = [], set()
    for t in subtypes(base):
        name = S(db.var(t, "name"))
        st = S(db.var(t, "icon_state"))
        if not name or not st or name in seen or SKIP.search(name) or SKIP.search(st):
            continue
        if db.var(t, "ckeys_allowed"):
            continue
        icon = S(db.var(t, "icon")) or default_icon
        img = strip(icon, st)
        if img is None:
            continue
        seen.add(name)
        has_color = (db.var(t, "has_color") or "").strip() in ("TRUE", "1")
        out.append({"id": t.split("/")[-1], "name": name, "sprite": save(group, img), "color": has_color,
                    "gender": (db.var(t, "gender") or "").strip()})
    print(group, len(out))
    return out


facial = simple("facial", "/datum/sprite_accessory/facial_hair", "icons/mob/hair.dmi")
underwear = simple("underwear", "/datum/sprite_accessory/underwear/bottom", "icons/mob/clothing/underwear.dmi")
undershirt = simple("undershirt", "/datum/sprite_accessory/underwear/top", "icons/mob/clothing/underwear.dmi")
socks = simple("socks", "/datum/sprite_accessory/underwear/socks", "icons/mob/clothing/underwear.dmi")

gradients = []
for t in subtypes("/datum/sprite_accessory/hair_gradient"):
    name, st = S(db.var(t, "name")), S(db.var(t, "icon_state"))
    if not name or not st or st == "none":
        continue
    f = frame("icons/mob/hair_gradients.dmi", st, 0)
    if f is None:
        continue
    img = Image.new("RGBA", (128, 32))
    for d in range(4):
        img.paste(frame("icons/mob/hair_gradients.dmi", st, d), (d * 32, 0))
    gradients.append({"id": st, "name": name, "sprite": save("gradient", img), "color": True, "gender": ""})
print("gradients", len(gradients))

# body markings: per-limb states composed in body order (legs, chest, arms, hands, head)
LIMBS = ["r_leg", "l_leg", "chest", "r_arm", "l_arm", "r_hand", "l_hand", "head"]
markings = []
seen = set()
for t in subtypes("/datum/sprite_accessory/mam_body_markings"):
    name, st = S(db.var(t, "name")), S(db.var(t, "icon_state"))
    if not name or not st or st == "none" or name in seen or SKIP.search(name) or db.var(t, "ckeys_allowed"):
        continue
    icon = S(db.var(t, "icon")) or "modular_citadel/icons/mob/mam_markings.dmi"
    sprites = []
    for g in ("m", "f"):
        img = Image.new("RGBA", (128, 32))
        any_part = False
        for limb in LIMBS:
            states = [st + "_" + limb + "_" + g, st + "_" + limb] if limb == "chest" else [st + "_" + limb]
            for s_ in states:
                part = strip(icon, s_)
                if part is not None:
                    img.alpha_composite(part)
                    any_part = True
                    break
        sprites.append(save("marking", img) if any_part and img.getbbox() else None)
    if sprites[0] is None:
        continue
    seen.add(name)
    markings.append({"id": st, "name": name, "sprite": sprites[0], "spriteF": sprites[1] or sprites[0], "color": True, "gender": ""})
print("markings", len(markings))

with open(os.path.join(RES, "Data", "appearance.json"), "w", encoding="utf-8") as f:
    json.dump({"facial": facial, "underwear": underwear, "undershirt": undershirt, "socks": socks,
               "gradients": gradients, "markings": markings}, f, ensure_ascii=False, indent=1)
