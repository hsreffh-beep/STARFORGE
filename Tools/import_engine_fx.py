"""Emitter beams and reflectors from BlueMoon icons into Resources/Sprites (+ manifest entries).

Usage: python -E Tools/import_engine_fx.py <BlueMoon root> <Unity Resources dir>
Writes:
  fx_emitter_on_{s,n,e,w}   icons/obj/singularity.dmi "emitter_+a" (the lit emitter, per direction)
  fx_emitter_open_{s,n,e,w} "emitter_open" (panel open)
  fx_beam_emitter           icons/obj/projectiles_tracer.dmi "emitter" (one tile of the green beam, drawn rotated)
  fx_beam_emitter_muzzle    projectiles_muzzle.dmi "muzzle_emitter"
  fx_beam_emitter_impact    projectiles_impact.dmi "impact_emitter"
  fx_reflector_base, fx_reflector_single, fx_reflector_double, fx_reflector_box  icons/obj/structures.dmi
    (reflector.dm: the base plus the mirror overlay turned to rotation_angle)
  fx_devpipe_{intact,exposed}_{s,n,e,w}  components/binary_devices.dmi: an atmos device's pipe stub toward each node
"""
import json, os, sys
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import dmi as dmi_reader

ROOT, RES = sys.argv[1], sys.argv[2]
OUT = os.path.join(RES, "Sprites")
entries = []


def sheet(path):
    im, w, h, states = dmi_reader.read_meta(os.path.join(ROOT, path))
    return im.convert("RGBA"), w, h, {s["name"]: s for s in states}


def frame(src, state, d=0, f=0):
    im, w, h, by = src
    s = by[state]
    return dmi_reader.frame(im, w, h, s["index"] + f * s["dirs"] + min(d, s["dirs"] - 1)).convert("RGBA")


def save(name, frames, source, fps=0.0):
    w, h = frames[0].size
    strip = Image.new("RGBA", (w * len(frames), h))
    for i, f in enumerate(frames):
        strip.paste(f, (i * w, 0))
    strip.save(os.path.join(OUT, name + ".png"))
    entries.append({"name": name, "frameWidth": w, "frameHeight": h, "frames": len(frames), "fps": fps, "source": "BlueMoon " + source})


sing = sheet("icons/obj/singularity.dmi")
for di, d in enumerate("snew"):
    save("fx_emitter_on_" + d, [frame(sing, "emitter_+a", di)], "icons/obj/singularity.dmi")
    save("fx_emitter_open_" + d, [frame(sing, "emitter_open", di)], "icons/obj/singularity.dmi")
save("fx_beam_emitter", [frame(sheet("icons/obj/projectiles_tracer.dmi"), "emitter")], "icons/obj/projectiles_tracer.dmi")
save("fx_beam_emitter_muzzle", [frame(sheet("icons/obj/projectiles_muzzle.dmi"), "muzzle_emitter")], "icons/obj/projectiles_muzzle.dmi")
save("fx_beam_emitter_impact", [frame(sheet("icons/obj/projectiles_impact.dmi"), "impact_emitter")], "icons/obj/projectiles_impact.dmi")
st = sheet("icons/obj/structures.dmi")
for state, name in (("reflector_base", "base"), ("reflector", "single"), ("reflector_double", "double"), ("reflector_box", "box")):
    save("fx_reflector_" + name, [frame(st, state)], "icons/obj/structures.dmi")

# atmos device pipe underlays (components_base.dm get_pipe_underlay): a node joined to a pipe, an open node
bd = sheet("icons/obj/atmospherics/components/binary_devices.dmi")
for di, d in enumerate("snew"):
    save("fx_devpipe_intact_" + d, [frame(bd, "pipe_intact", di)], "icons/obj/atmospherics/components/binary_devices.dmi")
    save("fx_devpipe_exposed_" + d, [frame(bd, "pipe_exposed", di)], "icons/obj/atmospherics/components/binary_devices.dmi")

path = os.path.join(RES, "Data", "sprites.json")
man = json.load(open(path, encoding="utf-8"))
names = {e["name"] for e in entries}
man["sprites"] = [e for e in man["sprites"] if e["name"] not in names] + entries
with open(path, "w", encoding="utf-8") as f:
    json.dump(man, f, ensure_ascii=False, indent=1)
print("engine fx sprites:", len(entries))
