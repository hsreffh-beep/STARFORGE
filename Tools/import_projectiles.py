"""Projectile sprites of BlueMoon for the shots in STARFORGE.

Usage: python -E Tools/import_projectiles.py <BlueMoon root> <Unity Resources dir>
Writes Resources/FX/proj/<state>_<frame>.png:
  icons/obj/projectiles.dmi         bullet (/obj/item/projectile/bullet), laser, omnilaser (disabler), heavylaser,
                                    kinetic_blast (proto-kinetic accelerator), spark, chronobolt (the colossus death bolt)
  icons/obj/projectiles_muzzle.dmi  muzzle_bullet, muzzle_laser, muzzle_stun (the flash at the barrel)
  icons/effects/effects.dmi         impact_bullet, impact_laser, impact_energy (temp_visual/impact_effect)
DM projectile sprites point north and are turned by the projectile's Angle; the renderer does the same.
"""
import os, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import dmi as dmi_reader

ROOT, RES = sys.argv[1], sys.argv[2]
WANT = {
    "icons/obj/projectiles.dmi": ["bullet", "laser", "omnilaser", "heavylaser", "kinetic_blast", "spark", "chronobolt"],
    "icons/obj/projectiles_muzzle.dmi": ["muzzle_bullet", "muzzle_laser", "muzzle_stun"],
    "icons/effects/effects.dmi": ["impact_bullet", "impact_laser", "impact_energy"],
}
out = os.path.join(RES, "FX", "proj")
os.makedirs(out, exist_ok=True)
n = 0
for icon, states in WANT.items():
    im, w, h, sts = dmi_reader.read_meta(os.path.join(ROOT, icon))
    im = im.convert("RGBA")
    by = {s["name"]: s for s in sts}
    for st in states:
        s = by.get(st)
        if s is None:
            print("missing", icon, st)
            continue
        for f in range(max(1, s.get("frames", 1))):
            # frames follow the directions in a DMI: frame f of the first direction is index + f * dirs
            dmi_reader.frame(im, w, h, s["index"] + f * max(1, s.get("dirs", 1))).save(os.path.join(out, "%s_%d.png" % (st, f)))
            n += 1
print("projectile frames", n)
