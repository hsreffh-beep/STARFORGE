"""Build STARFORGE anatomy sheets and ERP item icons from extracted WhiteMoon (Skyrat / S.P.L.U.R.T.) DMI strips.

Usage: python -I Tools/build_adult_wm.py <extracted_root> <out_dir>
<extracted_root> is made with Tools/wm_dmi_split.py:
  wm_dmi_split.py <WM>/modular_skyrat/modules/modular_items/lewd_items/icons <root>/skyrat_lewd_items
  wm_dmi_split.py <WM>/modular_skyrat/master_files/icons/mob <root>/skyrat_body
  wm_dmi_split.py <WM>/modular_zzplurt/icons <root>/zzplurt

Every sheet is 128 px wide (south, north, east, west) and 32 px per row, greyscale, tinted in game:
  penis_<type>.png      10 rows: neutral size 0..4, then aroused size 0..4
  vulva_<type>.png       2 rows: neutral, aroused
  breasts_<shape>.png    4 rows: size 1..4
  belly.png, butt.png    4 rows: size 1..4
  testicles.png          5 rows: size 0..4
  worn_*.png, tie_*.png  128x32 worn restraints and rope ties (tie_* greyscale, tinted with the rope colour)
  icon_*.png             32x32 item icons
Keep the type lists in step with AdultCatalog (PenisTypes, VulvaTypes, BreastShapes).
"""
import sys
from pathlib import Path

from PIL import Image

SRC, OUT = Path(sys.argv[1]), Path(sys.argv[2])
GEN = SRC / "skyrat_body/sprite_accessory/genitals"
PL = SRC / "zzplurt/mob/human/genitals"
OBJ = SRC / "skyrat_lewd_items/obj"

PENIS = ["human", "knotted", "barbknot", "flared", "tapered", "thick", "hemi", "hemiknot", "nondescript", "tentacle", "sheath", "slit"]
VULVA = ["human", "hairy", "furred", "spade", "cloaca", "gaping", "dentata", "tentacle"]
BREASTS = ["pair", "quad", "sextuple"]
LAYERS = ("", "_primary", "_secondary", "_tertiary")


def strip(folder, state):
    """Four-direction strip (frame 0) from the per-direction files the extractor wrote; None if the state is missing."""
    out, found = Image.new("RGBA", (128, 32)), False
    for i, d in enumerate("SNEW"):
        hits = sorted(folder.glob(f"{state}_{d}.png")) + sorted(folder.glob(f"{state}_{d}_strip*.png"))
        if hits:
            out.paste(Image.open(hits[0]).convert("RGBA").crop((0, 0, 32, 32)), (i * 32, 0))
            found = True
    return out if found else None


def layered(folder, state):
    """The state with all its colour layers (FRONT, FRONT_primary, _secondary, _tertiary) stacked."""
    out = None
    for suffix in LAYERS:
        s = strip(folder, state + suffix)
        if s is not None:
            out = s if out is None else Image.alpha_composite(out, s)
    return out


TONE = 232   # mean grey of every intimate layer: the game tints them all with one colour, so equal greys give one tone


def even_tone(img, target=TONE):
    """Scale the greys so their mean is target, keeping the shading: penis, testicles and vulva art come from
    different WhiteMoon files and are drawn darker or lighter, which shows as two colours under one tint."""
    px = [p for p in img.get_flattened_data() if p[3]]
    mean = sum(p[0] for p in px) / len(px) if px else target
    gain = target / max(1.0, mean)
    lut = [min(255, round(v * gain)) for v in range(256)]
    r, g, b, a = img.split()
    return Image.merge("RGBA", (r.point(lut), g.point(lut), b.point(lut), a))


def sheet(rows, name, tone=False):
    img = Image.new("RGBA", (128, 32 * len(rows)))
    for r, row in enumerate(rows):
        assert row is not None and row.getbbox() is not None, f"{name} row {r}"
        img.paste(even_tone(row) if tone else row, (0, 32 * r))
    img.save(OUT / f"{name}.png")
    print(name, len(rows), "rows")


def penis_row(kind, size, aroused):
    folder = GEN / "penis_onmob"
    if kind in ("sheath", "slit"):
        return layered(folder, f"m_penis_{kind}_{aroused}_FRONT") or layered(folder, f"m_penis_{kind}_1_FRONT")
    for n in range(size + 1, 0, -1):   # the largest size the type has, up to the asked one
        row = layered(folder, f"m_penis_{kind}_{n}_{aroused}_FRONT")
        if row is not None:
            return row
    return None


OUT.mkdir(parents=True, exist_ok=True)
def area(img):
    return sum(1 for a in img.getchannel("A").tobytes() if a)


for kind in PENIS:
    rows = []
    for a in (0, 1):
        for s in range(5):
            row = penis_row(kind, s, a)
            if s and (row is None or area(row) * 2 < area(rows[-1])):   # a broken or near-empty source state: keep the size below
                row = rows[-1]
            rows.append(row)
    sheet(rows, f"penis_{kind}", tone=True)
for kind in VULVA:
    sheet([layered(GEN / "vagina_onmob", f"m_vagina_{kind}_{a}_FRONT") for a in (0, 1)], f"vulva_{kind}", tone=True)
for shape in BREASTS:
    sheet([layered(GEN / "breasts_onmob", f"m_breasts_{shape}_{n}_FRONT") for n in (2, 4, 7, 10)], f"breasts_{shape}")
sheet([layered(PL / "belly", f"m_belly_pair_{n}_FRONT") for n in (1, 3, 5, 7)], "belly")
butt = []
for n in (2, 4, 6, 8):
    butt.append(Image.alpha_composite(layered(PL / "butt", f"m_butt_pair_{n}_ADJ"), layered(PL / "butt", f"m_butt_pair_{n}_FRONT")))
sheet(butt, "butt")
sheet([layered(GEN / "testicles_onmob", f"m_testicles_pair_{n}_ADJ") for n in (1, 2, 4, 6, 8)], "testicles", tone=True)

# worn strips (128x32, S N E W): restraint clothing and the rope ties drawn on a tied person (greyscale ropes are tinted)
MOB = SRC / "skyrat_lewd_items/mob/lewd_clothing"
worn = {"worn_ballgag": ("lewd_masks", "gag_worn"), "worn_blindfold": ("lewd_eyes", "kblindfold_pink"),
        "worn_collar": ("lewd_neck", "collar_red"), "worn_headphones": ("lewd_ears", "kinkphones_pink_off"),
        "worn_mittens": ("lewd_gloves", "ballmittens"), "worn_shackles": ("lewd_suit/lewd_suits", "shackles_pink"),
        "worn_straitjacket": ("lewd_suit/lewd_suits", "latex_straight_jacket"),
        "tie_body": ("lewd_uniform/lewd_uniform", "shibari_body_greyscale"), "tie_groin": ("lewd_uniform/lewd_uniform", "shibari_groin_greyscale"),
        "tie_arms": ("lewd_gloves", "shibari_arms_greyscale"), "tie_legs": ("lewd_shoes", "shibari_legs_greyscale")}
for name, (folder, state) in worn.items():
    row = strip(MOB / folder, state)
    assert row is not None and row.getbbox() is not None, name
    row.save(OUT / f"{name}.png")
    print(name)

icons = {"icon_wand": ("lewd_items/lewd_items", "magicwand_off"),
         "icon_rope": ("lewd_items/lewd_items", "shibari_rope"),
         "icon_barrier": ("lewd_items/lewd_items", "condom_pink_unused"),
         "icon_vendor": ("lewd_structures/lustwish", "lustwish_strip6"),
         "icon_vibrator": ("lewd_items/lewd_items", "vibrator_pink_off"),
         "icon_dildo": ("lewd_items/lewd_items", "dildo_human"),
         "icon_fleshlight": ("lewd_items/lewd_items", "fleshlight_pink"),
         "icon_feather": ("lewd_items/lewd_items", "feather"),
         "icon_paddle": ("lewd_items/lewd_items", "spankpad_pink"),
         "icon_ballgag": ("lewd_clothing/lewd_masks", "ball_gag"),
         "icon_blindfold": ("lewd_clothing/lewd_eyes", "kblindfold_pink"),
         "icon_collar": ("lewd_clothing/lewd_neck", "collar_red"),
         "icon_headphones": ("lewd_clothing/lewd_ears", "kinkphones_pink_off"),
         "icon_mittens": ("lewd_clothing/lewd_gloves", "ballmittens"),
         "icon_shackles": ("lewd_clothing/lewd_suits", "shackles_pink"),
         "icon_straitjacket": ("lewd_clothing/lewd_suits", "latex_straight_jacket")}
for name, (folder, state) in icons.items():
    Image.open(OBJ / folder / f"{state}.png").convert("RGBA").crop((0, 0, 32, 32)).save(OUT / f"{name}.png")
    print(name)
