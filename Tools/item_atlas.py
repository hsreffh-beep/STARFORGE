"""Adding sprites to the item atlas (Resources/Items/atlas_N.png) after import_content.py packed it.

The converters that run after it (chargers, spray, xenoarch) used to write into a free row of atlas_1; with every
BM item imported the sheets are full. This one appends to the last sheet below what is packed there and opens a new
sheet when that one is full. Sprite records keep import_content's convention: {sheet, x, y (from the bottom), w, h}.

    app = ItemAtlas(RES, data["sprites"])
    index = app.add(image)      # the new sprite's index in data["sprites"]
    app.save()
"""
import os
from PIL import Image

SIZE = 2048
PAD = 4


class ItemAtlas:
    def __init__(self, res, sprites):
        self.res, self.sprites = res, sprites
        self.sheet = max((s["sheet"] for s in sprites), default=0)
        p = self.path(self.sheet)
        self.img = Image.open(p).convert("RGBA") if os.path.exists(p) else Image.new("RGBA", (SIZE, SIZE))
        used = max((SIZE - s["y"] for s in sprites if s["sheet"] == self.sheet), default=0)
        self.row_y, self.x, self.row_h = used + PAD, PAD, 0
        self.dirty = set()

    def path(self, n):
        return os.path.join(self.res, "Items", "atlas_%d.png" % n)

    def add(self, img):
        w, h = img.size
        if self.x + w > SIZE - PAD:
            self.x, self.row_y, self.row_h = PAD, self.row_y + self.row_h + PAD, 0
        if self.row_y + h > SIZE - PAD:
            self.save()
            self.sheet += 1
            self.img = Image.new("RGBA", (SIZE, SIZE))
            self.x, self.row_y, self.row_h = PAD, PAD, 0
        self.img.paste(img, (self.x, self.row_y))
        self.sprites.append({"sheet": self.sheet, "x": self.x, "y": SIZE - self.row_y - h, "w": w, "h": h})
        self.x += w + PAD
        self.row_h = max(self.row_h, h)
        self.dirty.add(self.sheet)
        return len(self.sprites) - 1

    def replace(self, index, img):
        """Draws over sprite `index` when the new picture has its size (re-running a converter keeps the atlas from
        growing); otherwise adds it as a new sprite. Returns the index to use."""
        if index is None or index < 0 or index >= len(self.sprites):
            return self.add(img)
        r = self.sprites[index]
        if (r["w"], r["h"]) != img.size:
            return self.add(img)
        sheet = self.img if r["sheet"] == self.sheet else self.other(r["sheet"])
        top = SIZE - r["y"] - r["h"]
        sheet.paste(Image.new("RGBA", img.size), (r["x"], top))
        sheet.paste(img, (r["x"], top))
        self.dirty.add(r["sheet"])
        return index

    def other(self, n):
        if not hasattr(self, "_others"):
            self._others = {}
        if n not in self._others:
            self._others[n] = Image.open(self.path(n)).convert("RGBA")
        return self._others[n]

    def save(self):
        for n, im in getattr(self, "_others", {}).items():
            if n in self.dirty:
                im.save(self.path(n))
        if self.sheet in self.dirty:
            self.img.save(self.path(self.sheet))
