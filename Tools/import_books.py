"""BM book texts into Data/items.json (the "text" a book opens with, like paper).

Usage: python -E Tools/import_books.py <BlueMoon root> <Unity Resources dir>

For every /obj/item/book and /obj/item/book/manual/* item already in items.json: the manual's pages (dat without its
<head>/<style>, the author on top) or, for a wiki manual, the wiki page it points to (import_paperwork.book_text).
Runs after the content step; nothing else in items.json changes.
"""
import json, os, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes
import import_paperwork

ROOT, RES = sys.argv[1], sys.argv[2]


def main():
    db = DMTypes.load(ROOT)
    path = os.path.join(RES, "Data", "items.json")
    raw = open(path, encoding="utf-8").read()
    data = json.loads(raw)
    n = 0
    for it in data["items"]:
        t = it.get("type", "")
        if t == "/obj/item/book" or t.startswith("/obj/item/book/manual"):
            txt = import_paperwork.book_text(db, t)
            if txt and it.get("text") != txt:
                it["text"] = txt
                n += 1
    with open(path, "w", encoding="utf-8", newline="") as f:
        f.write(json.dumps(data, ensure_ascii=False, separators=(",", ":")))
    print("books: %d texts" % n)


main()
