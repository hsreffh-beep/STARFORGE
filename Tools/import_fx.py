"""Blood and vomit decals from BlueMoon icons/effects/blood.dmi into Resources/Sprites (+ manifest entries).

Usage: python -E Tools/import_fx.py <BlueMoon root> <Unity Resources dir>
Writes fx_bm_floorN (fresh) and fx_bm_floorN_old (dried, coagulated), drips, drag trails per direction,
hit splatters (11-frame animations per direction) and vomit. Directions: s, n, e, w (DM order 2, 1, 4, 8).
"""
import json, os, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import dmi as dmi_reader

ROOT, RES = sys.argv[1], sys.argv[2]
OUT = os.path.join(RES, "Sprites")
im, W, H, states = dmi_reader.read_meta(os.path.join(ROOT, "icons/effects/blood.dmi"))
im = im.convert("RGBA")
by = {s["name"]: s for s in states}
entries = []


def frame(state, d=0, f=0):
    s = by[state]
    return dmi_reader.frame(im, W, H, s["index"] + f * s["dirs"] + min(d, s["dirs"] - 1)).convert("RGBA")


def save(name, frames, fps=0.0):
    strip = Image.new("RGBA", (W * len(frames), H))
    for i, f in enumerate(frames):
        strip.paste(f, (i * W, 0))
    strip.save(os.path.join(OUT, name + ".png"))
    entries.append({"name": name, "frameWidth": W, "frameHeight": H, "frames": len(frames), "fps": fps, "source": "BlueMoon icons/effects/blood.dmi"})


for n in range(1, 8):
    save("fx_bm_floor%d" % n, [frame("floor%d" % n)])
    save("fx_bm_floor%d_old" % n, [frame("floor%d-old" % n)])
for n in range(1, 6):
    save("fx_bm_drip%d" % n, [frame("drip%d" % n)])
for n in range(1, 5):
    save("fx_bm_vomit%d" % n, [frame("vomit_%d" % n)])
for di, d in enumerate("snew"):
    for t in ("trails_1", "trails_2"):
        save("fx_bm_%s_%s" % (t, d), [frame(t, di)])
    for n in range(1, 4):
        s = by["hitsplatter%d" % n]
        save("fx_bm_hit%d_%s" % (n, d), [frame("hitsplatter%d" % n, di, f) for f in range(s["frames"])], 20.0)
    save("fx_bm_splatter_%s" % d, [frame("splatter3", di)])

# Airlock overlays (icons/obj/doors/airlocks/station/overlays.dmi): status lights and the maintenance panel.
im, W, H, states = dmi_reader.read_meta(os.path.join(ROOT, "icons/obj/doors/airlocks/station/overlays.dmi"))
im = im.convert("RGBA")
by = {s["name"]: s for s in states}
for st in ("lights_poweron", "lights_bolts", "lights_denied", "panel_open", "sparks"):
    s = by[st]
    save("fx_airlock_" + st, [frame(st, 0, f) for f in range(s["frames"])], 10.0 if s["frames"] > 1 else 0.0)

# Cables (greyscale, tinted by cable colour at runtime) and the power terminal.
im, W, H, states = dmi_reader.read_meta(os.path.join(ROOT, "icons/obj/power_cond/cables.dmi"))
im = im.convert("RGBA")
by = {s["name"]: s for s in states}
for st in by:
    save("fx_cable_" + st, [frame(st)])
im, W, H, states = dmi_reader.read_meta(os.path.join(ROOT, "icons/obj/power.dmi"))
im = im.convert("RGBA")
by = {s["name"]: s for s in states}
save("fx_power_term", [frame("term")])

# Vent and scrubber animations (icons/obj/atmospherics/components/unary_devices.dmi), per direction.
im, W, H, states = dmi_reader.read_meta(os.path.join(ROOT, "icons/obj/atmospherics/components/unary_devices.dmi"))
im = im.convert("RGBA")
by = {s["name"]: s for s in states}
for st in ("vent_out", "vent_in", "scrub_on", "scrub_wide", "vent_off", "scrub_off", "vent_welded"):
    s = by[st]
    for di, dd in enumerate("snew"):
        save("fx_%s_%s" % (st, dd), [frame(st, di, f) for f in range(s["frames"])], 8.0 if s["frames"] > 1 else 0.0)

# Gas overlays, decompression wind and fire (icons/effects/atmospherics.dmi, fire.dmi).
im, W, H, states = dmi_reader.read_meta(os.path.join(ROOT, "icons/effects/atmospherics.dmi"))
im = im.convert("RGBA")
by = {s["name"]: s for s in states}
for st, name in (("plasma", "fx_gas_plasma"), ("nitrous_oxide", "fx_gas_n2o"), ("generic", "fx_gas_generic"), ("miasma", "fx_gas_miasma")):
    s = by[st]
    save(name, [frame(st, 0, f) for f in range(s["frames"])], 12.0)
s = by["space_wind"]
for di, dd in enumerate("snew"):
    save("fx_space_wind_" + dd, [frame("space_wind", di, f) for f in range(s["frames"])], 16.0)
im, W, H, states = dmi_reader.read_meta(os.path.join(ROOT, "icons/effects/fire.dmi"))
im = im.convert("RGBA")
by = {s["name"]: s for s in states}
for st in ("1", "2", "3"):
    s = by[st]
    save("fx_fire_" + st, [frame(st, 0, f) for f in range(s["frames"])], 10.0)

# Blood on worn clothes (blood.dmi overlays), as 4-direction strips for the body.
im, W, H, states = dmi_reader.read_meta(os.path.join(ROOT, "icons/effects/blood.dmi"))
im = im.convert("RGBA")
by = {s["name"]: s for s in states}
for st in ("uniformblood", "suitblood", "shoeblood", "bloodyhands", "maskblood", "helmetblood"):
    strip = Image.new("RGBA", (128, 32))
    for di in range(4):
        strip.paste(frame(st, di), (di * 32, 0))
    strip.save(os.path.join(RES, "Characters", "fx_" + st + ".png"))

# Conveyor belts running (recycling.dmi conveyor1 / conveyor-1, 8 directions) and the lever.
im, W, H, states = dmi_reader.read_meta(os.path.join(ROOT, "icons/obj/recycling.dmi"))
im = im.convert("RGBA")
by = {s["name"]: s for s in states}
DIR8 = [2, 1, 4, 8, 6, 10, 5, 9]
for st, name in (("conveyor1", "fwd"), ("conveyor-1", "rev"), ("conveyor0", "off")):
    s = by[st]
    for di, dm in enumerate(DIR8):
        save("fx_conveyor_%s_%d" % (name, dm), [frame(st, di, f) for f in range(s["frames"])], 8.0)
for st in ("switch-off", "switch-fwd", "switch-rev"):
    save("fx_lever_" + st.split("-")[1], [frame(st)])

# Anomalies (BM effects.dmi flux / pyroclastic / vortex / shield2, projectiles.dmi bluespace)
for path, pairs in (("icons/effects/effects.dmi", (("flux", "flux"), ("pyroclastic", "pyro"), ("vortex", "vortex"), ("shield2", "grav"))),
                    ("icons/obj/projectiles.dmi", (("bluespace", "bluespace"),))):
    im, W, H, states = dmi_reader.read_meta(os.path.join(ROOT, path))
    im = im.convert("RGBA")
    by = {s["name"]: s for s in states}
    for st, name in pairs:
        if st in by:
            save("fx_anomaly_" + name, [frame(st, 0, f) for f in range(by[st]["frames"])], 6.0)

# Fire alarms (monitors.dmi): the security level light (overlay_green / blue / red) and fire_detected while the area is on alert
im, W, H, states = dmi_reader.read_meta(os.path.join(ROOT, "icons/obj/monitors.dmi"))
im = im.convert("RGBA")
by = {s["name"]: s for s in states}
for st in ("fire_detected", "overlay_green", "overlay_blue", "overlay_red", "alarm_green", "alarm_amber", "alarm_red"):
    if st not in by:
        continue
    for di, dm in enumerate([2, 1, 4, 8]):
        save("fx_firealarm_%s_%d" % (st, dm), [frame(st, di, f) for f in range(by[st]["frames"])], 2.0)

# The space heater (atmos.dmi sheater-heat / -cool / -standby while on, sheater-open for the hatch)
im, W, H, states = dmi_reader.read_meta(os.path.join(ROOT, "icons/obj/atmos.dmi"))
im = im.convert("RGBA")
by = {s["name"]: s for s in states}
for st in ("sheater-heat", "sheater-cool", "sheater-standby", "sheater-open"):
    if st in by:
        save("fx_" + st.replace("-", "_"), [frame(st)])

im, W, H, states = dmi_reader.read_meta(os.path.join(ROOT, "icons/mob/screen_alert.dmi"))
im = im.convert("RGBA")
by = {s["name"]: s for s in states}
save("fx_alert_buckled", [frame("buckled")])

im, W, H, states = dmi_reader.read_meta(os.path.join(ROOT, "icons/mob/screen_gen.dmi"))
im = im.convert("RGBA")
by = {s["name"]: s for s in states}
save("fx_point", [frame("arrow", 0, f) for f in range(by["arrow"]["frames"])], 10.0 if by["arrow"]["frames"] > 1 else 0.0)

# Meteors (icons/obj/meteor.dmi): dust, small, large, flaming, glowing (gamemodes/meteor/meteors.dm icon_state)
im, W, H, states = dmi_reader.read_meta(os.path.join(ROOT, "icons/obj/meteor.dmi"))
im = im.convert("RGBA")
by = {s["name"]: s for s in states}
for st in ("dust", "small", "large", "flaming", "glowing"):
    save("fx_meteor_" + st, [frame(st)])

path = os.path.join(RES, "Data", "sprites.json")
man = json.load(open(path, encoding="utf-8"))
# Wet floors (datums/components/wet_floor.dm): water_overlay "wet_floor_static", the lube one "wet_static"
im, W, H, states = dmi_reader.read_meta(os.path.join(ROOT, "icons/effects/water.dmi"))
im = im.convert("RGBA")
by = {s["name"]: s for s in states}
for st, name in (("wet_floor_static", "fx_wet_floor"), ("wet_static", "fx_wet_lube")):
    if st in by:
        save(name, [frame(st)])

names = {e["name"] for e in entries}
man["sprites"] = [e for e in man["sprites"] if e["name"] not in names] + entries
with open(path, "w", encoding="utf-8") as f:
    json.dump(man, f, ensure_ascii=False, indent=1)
print("fx sprites:", len(entries))
