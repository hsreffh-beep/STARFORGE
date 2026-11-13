"""Canister overlays of BlueMoon (code/modules/atmospherics/machinery/portable/canister.dm update_overlays).

Usage: python -E Tools/import_canister.py <BlueMoon root> <Unity Resources dir>
Writes Resources/FX/canister/<state>.png for the "can-*" states of icons/obj/atmos.dmi: can-connector (wrenched onto a
port), can-open (a tank in the holder), can-o0..can-o3 (the pressure lights).
"""
import os, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import dmi as dmi_reader

ROOT, RES = sys.argv[1], sys.argv[2]
out = os.path.join(RES, "FX", "canister")
os.makedirs(out, exist_ok=True)
im, w, h, states = dmi_reader.read_meta(os.path.join(ROOT, "icons/obj/atmos.dmi"))
im = im.convert("RGBA")
n = 0
for s in states:
    if s["name"].startswith("can-"):
        dmi_reader.frame(im, w, h, s["index"]).save(os.path.join(out, s["name"] + ".png"))
        n += 1
print("canister overlays", n)
