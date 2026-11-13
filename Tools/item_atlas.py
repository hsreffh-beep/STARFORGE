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

    def save(self):
        if self.sheet in self.dirty:
            self.img.save(self.path(self.sheet))
