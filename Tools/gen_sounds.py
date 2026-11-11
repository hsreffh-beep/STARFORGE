"""Sounds BlueMoon has no file for, synthesised (our own, free to use): brass casings tinkling on a deck plate.

Usage: python -E Tools/gen_sounds.py <Unity Resources dir>
A casing: three or four quick metallic pings (inharmonic partials of a thin brass tube), each bounce quieter and
closer to the last, with a short noise click at every touch. Three variants, 44.1 kHz mono WAV.
"""
import math, os, random, struct, sys, wave

RES = sys.argv[1]
OUT = os.path.join(RES, "Sounds")
RATE = 44100


def casing(seed):
    rnd = random.Random(seed)
    n = int(RATE * 0.75)
    buf = [0.0] * n
    base = rnd.uniform(3600.0, 4400.0)
    partials = [(1.0, 1.0), (2.76, 0.55), (5.40, 0.30), (8.93, 0.18)]   # a free-free bar's overtones
    t0, amp, gap = 0.0, 1.0, rnd.uniform(0.11, 0.15)
    for bounce in range(4):
        start = int(t0 * RATE)
        for i in range(start, min(n, start + int(RATE * 0.25))):
            t = (i - start) / RATE
            v = 0.0
            for k, a in partials:
                v += a * math.sin(2 * math.pi * base * k * t + k) * math.exp(-t * (28.0 + 9.0 * k))
            click = (rnd.random() * 2 - 1) * math.exp(-t * 900.0) * 0.6
            buf[i] += amp * (v * 0.5 + click)
        t0 += gap
        gap *= 0.62
        amp *= 0.55
    peak = max(abs(x) for x in buf) or 1.0
    return [x / peak * 0.7 for x in buf]


os.makedirs(OUT, exist_ok=True)
for v in range(1, 4):
    data = casing(v * 7919)
    with wave.open(os.path.join(OUT, "casing%d.wav" % v), "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(RATE)
        w.writeframes(b"".join(struct.pack("<h", int(max(-1, min(1, x)) * 32767)) for x in data))
print("casing sounds written")
