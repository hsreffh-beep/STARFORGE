"""What BM items do when used in hand (attack_self), as data for StationSim.ItemUses.

Usage: python -E Tools/import_uses.py <BlueMoon root> <Unity Resources dir>      (after import_content.py)

Writes Resources/Data/uses.json, one entry per item type that has one of these BM behaviours:
  toggle  /obj/item/melee/transforming (energy swords, axes, toolsets...): force_on, throwforce_on, icon_state_on,
          transform_on_sound / transform_off_sound; /obj/item/lighter: lit, "[icon_state]-on"; telescopic batons
          (on_icon_state, force_on). The "on" picture goes into the item atlas as the item's sOn.
  squeak  /obj/item/toy/plush: the squeak component (squeak_override, else toysqueak1-3)
  say     /obj/item/toy/figure: toysay
  roll    /obj/item/dice: sides;  /obj/item/coin: sideslist (heads / tails)
  read    /obj/item/book: dat (the page, HTML stripped) and title
  fold    /obj/item/storage/box: foldable (an empty box folds into it, BM cardboard)
  deploy  /obj/item/chair: origin_type (the chair stands up as its structure); /obj/item/roller: rollertype;
          /obj/item/bodybag: unfoldedbag_path
Sounds a behaviour names are copied into Resources/Sounds.
"""
import html, json, os, re, shutil, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes
import dmi as dmi_reader
from item_atlas import ItemAtlas
import toggle_states

ROOT, RES = sys.argv[1], sys.argv[2]
db = DMTypes.load(ROOT)
S = lambda raw: db.string(raw) if raw else None
N = lambda t, k, d=0.0: db.number(db.var(t, k), d)
items_path = os.path.join(RES, "Data", "items.json")
data = json.load(open(items_path, encoding="utf-8-sig"))
items, sprites = data["items"], data["sprites"]
by_type = {i["type"]: i for i in items}
atlas = ItemAtlas(RES, sprites)
_dmi = {}
sounds = set()


def state_img(icon, state):
    if not icon or not state:
        return None
    if icon not in _dmi:
        p = os.path.join(ROOT, icon)
        try:
            im, w, h, sts = dmi_reader.read_meta(p)
            _dmi[icon] = (im.convert("RGBA"), w, h, {s["name"]: s for s in sts})
        except Exception:
            _dmi[icon] = (None, 0, 0, {})
    im, w, h, sts = _dmi[icon]
    s = sts.get(state)
    if im is None or s is None:
        return None
    img = dmi_reader.frame(im, w, h, s["index"])
    return img if img.getbbox() else None


def sound_id(raw):
    """'sound/weapons/saberon.ogg' -> 'saberon' (copied to Resources/Sounds)."""
    m = re.search(r"'([^']+\.ogg)'", raw or "")
    if not m or not os.path.exists(os.path.join(ROOT, m.group(1))):
        return ""
    sounds.add(m.group(1))
    return os.path.splitext(os.path.basename(m.group(1)))[0]


def tinted(img, color):
    """BM mutable_appearance color: the picture multiplied by the colour."""
    if not color or not color.startswith("#") or len(color) < 7:
        return img
    r, g, b = int(color[1:3], 16), int(color[3:5], 16), int(color[5:7], 16)
    ch = img.split()
    return Image.merge("RGBA", (ch[0].point(lambda v: v * r // 255), ch[1].point(lambda v: v * g // 255), ch[2].point(lambda v: v * b // 255), ch[3]))


def on_sprite(t, base):
    icon = S(db.var(t, "icon"))
    st = S(db.var(t, "icon_state")) or ""
    old = base.get("sOn", -1)
    if t.startswith("/obj/item/melee/transforming/energy/sword/cx"):
        # cx.dm update_overlays: the hilt, the gem and, when active, the blade, both tinted with light_color
        hilt, gem, blade = state_img(icon, st), state_img(icon, "cxsword_gem"), state_img(icon, "cxsword_blade")
        if hilt is not None and blade is not None:
            col = S(db.var(t, "light_color")) or "#37FFF7"
            img = hilt.copy()
            if gem is not None:
                img.alpha_composite(tinted(gem, col))
            img.alpha_composite(tinted(blade, col))
            return atlas.replace(old, img)
    for cand in toggle_states.on_state_candidates(db, t, st):
        img = state_img(icon, cand)
        if img is not None:
            return atlas.replace(old, img)
    return -1


uses = []
counts = {}


def add(t, action, **kw):
    uses.append(dict(type=t, action=action, **kw))
    counts[action] = counts.get(action, 0) + 1


for t in sorted(by_type):
    it = by_type[t]
    if t.startswith("/obj/item/melee/transforming") or t.startswith("/obj/item/melee/classic_baton/telescopic") or t.startswith("/obj/item/lighter"):
        s_on = on_sprite(t, it)
        if s_on >= 0:
            it["sOn"] = s_on
        else:
            it.pop("sOn", None)
        lighter = t.startswith("/obj/item/lighter")
        add(t, "toggle", forceOn=N(t, "force_on", it["force"]) if not lighter else it["force"], throwforceOn=N(t, "throwforce_on", it["throwforce"]),
            sharpOn=t.startswith("/obj/item/melee/transforming/energy"), light=2.0 if lighter else 0.0,
            sound=sound_id(db.var(t, "transform_on_sound") or ("'sound/weapons/saberon.ogg'" if t.startswith("/obj/item/melee/transforming/energy") else "")),
            soundOff=sound_id(db.var(t, "transform_off_sound") or ("'sound/weapons/saberoff.ogg'" if t.startswith("/obj/item/melee/transforming/energy") else "")),
            onText="зажигается" if lighter else "включается", offText="гаснет" if lighter else "выключается")
    elif t.startswith("/obj/item/toy/plush"):
        raw = db.var(t, "squeak_override") or ""
        snds = [sound_id("'%s'" % p) for p in re.findall(r"'([^']+\.ogg)'", raw)] or [sound_id("'sound/items/toysqueak%d.ogg'" % k) for k in (1, 2, 3)]
        add(t, "squeak", lines=[x for x in snds if x])
    elif t.startswith("/obj/item/toy/figure"):
        say = S(db.var(t, "toysay"))
        if say:
            add(t, "say", lines=[say])
    elif t.startswith("/obj/item/dice"):
        add(t, "roll", sides=int(N(t, "sides", 6)))
    elif t.startswith("/obj/item/coin"):
        sides = re.findall(r'"([^"]+)"', db.var(t, "sideslist") or '"heads","tails"')
        add(t, "roll", sides=0, lines=sides or ["heads", "tails"])
    elif t.startswith("/obj/item/book") and not t.startswith(("/obj/item/book/granter", "/obj/item/book/codex_gigas")):
        dat = S(db.var(t, "dat")) or ""
        text = html.unescape(re.sub(r"<br\s*/?>", "\n", dat, flags=re.I))
        text = re.sub(r"<[^>]+>", "", text).strip()
        if text:
            add(t, "read", text=text[:6000], title=S(db.var(t, "title")) or it["name"])
    elif t.startswith("/obj/item/storage/box"):
        fold = (db.var(t, "foldable") or "").strip()
        if fold.startswith("/obj/item") and fold in by_type:
            add(t, "fold", result=fold)
    elif t.startswith("/obj/item/roller") or t.startswith("/obj/item/bodybag"):
        # beds_chairs/bed.dm deploy_roller: new rollertype; bodybag.dm deploy_bodybag: new unfoldedbag_path
        o = (db.var(t, "rollertype" if t.startswith("/obj/item/roller") else "unfoldedbag_path") or "").strip()
        if o.startswith("/obj/structure"):
            add(t, "deploy", result=o)
    elif t.startswith("/obj/item/chair"):
        o = (db.var(t, "origin_type") or "/obj/structure/chair").strip()
        if o.startswith("/obj/structure"):
            add(t, "deploy", result=o)

os.makedirs(os.path.join(RES, "Sounds"), exist_ok=True)
for p in sorted(sounds):
    dst = os.path.join(RES, "Sounds", os.path.basename(p))
    if not os.path.exists(dst):
        shutil.copyfile(os.path.join(ROOT, p), dst)
atlas.save()
with open(items_path, "w", encoding="utf-8") as f:
    json.dump(data, f, ensure_ascii=False, separators=(",", ":"))
with open(os.path.join(RES, "Data", "uses.json"), "w", encoding="utf-8") as f:
    json.dump({"uses": uses}, f, ensure_ascii=False, separators=(",", ":"))
print("uses", len(uses), counts, "sounds", len(sounds))
