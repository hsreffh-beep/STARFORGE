"""Shuttle hulls that join up: BM's corner-smoothing states of the titanium, plastitanium and survival pod walls and
their windows (icons/turf/walls/*.dmi, icons/obj/smooth_structures/*.dmi), as strips the game composes at run time
(TileArt.Hull): walls join walls, windows, airlocks and engine heaters (BM canSmoothWith), and an outer corner of a
diagonal-smoothing wall is cut on the slant (BM diagonal_smooth: "d-se" + "d-se-0"/"-1"), so a shuttle's nose and
tail come to a point.

Usage: python -I Tools/import_hull_smooth.py [BlueMoon root]
Writes Assets/STARFORGE/Resources/Art/Hull/<name>.png: 32 cells of 32x32 in STATES order (missing states transparent).
"""
import os, sys
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import dmi  # noqa: E402

BM = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.expanduser("~"), "Documents", "GitHub", "BlueMoon-Station")
OUT = os.path.join(os.path.dirname(HERE), "Assets", "STARFORGE", "Resources", "Art", "Hull")
STATES = ["1-i", "2-i", "3-i", "4-i", "1-n", "2-n", "3-s", "4-s", "1-w", "2-e", "3-w", "4-e",
          "1-nw", "2-ne", "3-sw", "4-se", "1-f", "2-f", "3-f", "4-f",
          "d-se", "d-sw", "d-ne", "d-nw", "d-se-0", "d-sw-0", "d-ne-0", "d-nw-0", "d-se-1", "d-sw-1", "d-ne-1", "d-nw-1"]
ICONS = {
    "shuttle_wall": "icons/turf/walls/shuttle_wall.dmi",
    "shuttle_window": "icons/obj/smooth_structures/shuttle_window.dmi",
    "plastitanium_wall": "icons/turf/walls/plastitanium_wall.dmi",
    "plastitanium_window": "icons/obj/smooth_structures/plastitanium_window.dmi",
    "survival_wall": "icons/turf/walls/survival_pod_walls.dmi",
    "survival_window": "icons/obj/smooth_structures/pod_window.dmi",
}

META = """fileFormatVersion: 2
guid: {guid}
TextureImporter:
  serializedVersion: 12
  mipmaps:
    enableMipMap: 0
  isReadable: 1
  textureFormat: 4
  maxTextureSize: 2048
  textureSettings:
    filterMode: 0
    wrapU: 1
    wrapV: 1
  nPOTScale: 0
  alphaIsTransparency: 1
  textureType: 0
  textureShape: 1
  platformSettings:
  - serializedVersion: 3
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 2048
    textureFormat: -1
    textureCompression: 0
"""


def main():
    os.makedirs(OUT, exist_ok=True)
    import uuid
    for name, rel in ICONS.items():
        path = os.path.join(BM, rel)
        if not os.path.isfile(path):
            print("missing", rel)
            continue
        im, w, h, states = dmi.read_meta(path)
        strip = Image.new("RGBA", (32 * len(STATES), 32), (0, 0, 0, 0))
        found = 0
        for k, st in enumerate(STATES):
            s = next((x for x in states if x["name"] == st), None)
            if s is None:
                continue
            fr = dmi.frame(im, w, h, s["index"])
            if fr.size != (32, 32):
                fr = fr.crop((0, 0, 32, 32))
            strip.paste(fr, (32 * k, 0))
            found += 1
        out = os.path.join(OUT, name + ".png")
        strip.save(out)
        if not os.path.isfile(out + ".meta"):
            # the station atlas's import settings: readable, point filtered, uncompressed
            import re
            m = open(os.path.join(os.path.dirname(HERE), "Assets", "STARFORGE", "Resources", "Stations", "BoxStation", "atlas_0.png.meta"), encoding="utf-8").read()
            open(out + ".meta", "w", encoding="utf-8", newline="").write(re.sub(r"guid: [0-9a-f]+", "guid: " + uuid.uuid4().hex, m, count=1))
        print(name, found, "states")
    if not os.path.isfile(OUT + ".meta"):
        open(OUT + ".meta", "w", newline="\n").write("fileFormatVersion: 2\nguid: %s\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n" % uuid.uuid4().hex)


if __name__ == "__main__":
    main()
