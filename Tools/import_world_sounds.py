"""The worlds' ambience (SoundFx.SetWorld): the open ground's own sound and the weather's, from BlueMoon and Celadon /
Shiptest, copied from the user's checkouts into Resources/Sounds (each gets a .meta like the other sounds).

Usage: python -E Tools/import_world_sounds.py <BlueMoon root> <Shiptest root>

  world_shore            BM sound/ambience/shore.ogg (the sea)        world_gull1..3  BM seag1-3 (gulls, now and then)
  world_lava             BM ambilava.ogg (lava's rumble)             world_desert1..6 Shiptest ambience/wind/desert*
  world_tundra1..3       Shiptest ambience/wind/tundra*              world_wind1..6  Shiptest weather/wind/wind*
  world_rain1..6         Shiptest weather/rain/rain_mid_0*           world_drizzle1..5 Shiptest weather/rain/rain_weak_mid_0*
  world_storm1..2        Shiptest weather/rain/storm_outdoors_*      world_ash       Shiptest weather/fallout/falloutwind.ogg
The sounds are the two projects' own (BlueMoon CC BY-SA 3.0, Shiptest's sounds under their licence.txt).
"""
import os, re, shutil, sys, uuid

HERE = os.path.dirname(os.path.abspath(__file__))
BM, SHIP = sys.argv[1], sys.argv[2]
OUT = os.path.join(os.path.dirname(HERE), "Assets", "STARFORGE", "Resources", "Sounds")
TPL = open(os.path.join(OUT, "step_floor1.ogg.meta"), encoding="utf-8").read()
MAP = {"world_shore": (BM, "sound/ambience/shore.ogg"), "world_lava": (BM, "sound/ambience/ambilava.ogg"),
       "world_ash": (SHIP, "sound/weather/fallout/falloutwind.ogg")}
for k in range(1, 4):
    MAP["world_gull%d" % k] = (BM, "sound/ambience/seag%d.ogg" % k)
    MAP["world_tundra%d" % k] = (SHIP, "sound/ambience/wind/tundra%d.ogg" % (k - 1))
for k in range(1, 7):
    MAP["world_desert%d" % k] = (SHIP, "sound/ambience/wind/desert%d.ogg" % (k - 1))
    MAP["world_wind%d" % k] = (SHIP, "sound/weather/wind/wind%d.ogg" % k)
    MAP["world_rain%d" % k] = (SHIP, "sound/weather/rain/rain_mid_0%d.ogg" % k)
for k in range(1, 6):
    MAP["world_drizzle%d" % k] = (SHIP, "sound/weather/rain/rain_weak_mid_0%d.ogg" % k)
for k in range(1, 3):
    MAP["world_storm%d" % k] = (SHIP, "sound/weather/rain/storm_outdoors_%d.ogg" % k)
n = 0
for name, (root, rel) in sorted(MAP.items()):
    src = os.path.join(root, rel)
    if not os.path.isfile(src):
        print("missing", rel)
        continue
    dst = os.path.join(OUT, name + ".ogg")
    shutil.copyfile(src, dst)
    if not os.path.exists(dst + ".meta"):
        open(dst + ".meta", "w", encoding="utf-8", newline="").write(re.sub(r"guid: [0-9a-f]+", "guid: " + uuid.uuid4().hex, TPL))
    n += 1
print("world sounds", n)
