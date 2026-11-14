"""BlueMoon paperwork for STARFORGE: the photocopier's blank forms, stamp marks, what pre-written papers say.

Usage: python -E Tools/import_paperwork.py <BlueMoon root> <Unity Resources dir>
Writes Resources/Data/blanks.json — config/blanks.json (BM's Russian NanoTrasen forms: code, category, name, the text with
its [____] blanks; HTML turned into plain lines) — and Resources/Sprites/stamp_<mark>.png, the marks a rubber stamp leaves
(icons/obj/bureaucracy.dmi paper_stamp-*).
Also used by import_content.py: paper_text(db, t) (default_raw_text of a pre-written paper), ink(db, t) (a pen's colour),
stamp_mark(db, t) (a stamp's on_paper_icon_state) and EXTRA_ITEMS(db) (stamps, toner, papers, pens, folders).
"""
import html, json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes
import dmi as dmi_reader


def plain(raw):
    """BM paper HTML to plain lines: <br>, <p>, headers and rules become line breaks, the rest of the tags go."""
    s = raw.replace("\\n", "\n").replace("\\t", "    ")
    s = re.sub(r"(?i)<\s*br\s*/?>", "\n", s)
    s = re.sub(r"(?i)<\s*hr\s*/?>", "\n————————————————\n", s)
    s = re.sub(r"(?i)</\s*(p|h\d|div|li|tr)\s*>", "\n", s)
    s = re.sub(r"<[^>]+>", "", s)
    s = html.unescape(s)
    s = re.sub(r"\n{3,}", "\n\n", s)
    return s.strip()


def book_text(db, t):
    """A book's pages (dat without its <head>/<style>), its author on top; a wiki manual names its wiki page."""
    author = db.string(db.var(t, "author")) or ""
    raw = db.var(t, "dat") or ""
    m = re.match(r'^\s*\{?"(.*)"\}?\s*$', raw, re.S)
    body = m.group(1) if m else (db.string(raw) or "")
    body = re.sub(r"(?is)<head>.*?</head>|<style>.*?</style>|<script.*?</script>", "", body)
    text = plain(body)
    if not text and t.startswith("/obj/item/book/manual/wiki"):
        page = db.string(db.var(t, "page_link")) or ""
        text = ("Руководство отсылает к странице вики: " + page.replace("_", " ") + ".") if page else ""
    if not text:
        return ""
    return ((("Автор: " + author) + "\n\n") if author else "") + text[:8000]


def paper_text(db, t):
    if t.startswith("/obj/item/book/manual") or t == "/obj/item/book":
        return book_text(db, t)
    if not t.startswith("/obj/item/paper") or t.startswith("/obj/item/paper_bin") or t.startswith("/obj/item/paperplane"):
        return ""
    raw = db.var(t, "default_raw_text") or ""
    m = re.match(r'^\s*\{?"(.*)"\}?\s*$', raw, re.S)
    return plain(m.group(1) if m else (db.string(raw) or ""))[:5000]


def ink(db, t):
    return (db.string(db.var(t, "colour")) or "black") if t.startswith("/obj/item/pen") else ""


def stamp_mark(db, t):
    return (db.string(db.var(t, "on_paper_icon_state")) or "") if t.startswith("/obj/item/stamp") else ""


def EXTRA_ITEMS(db):
    need = {"/obj/item/paper", "/obj/item/paper_bin", "/obj/item/pen", "/obj/item/pen/red", "/obj/item/pen/blue", "/obj/item/pen/fourcolor",
            "/obj/item/folder", "/obj/item/clipboard", "/obj/item/toner"}
    need.update(t for t in db.types if t.startswith("/obj/item/stamp") and "syndicate" not in t and "horny" not in t)   # no 18+ stamps
    return {t for t in need if t in db.types}


if __name__ == "__main__":
    ROOT, RES = sys.argv[1], sys.argv[2]
    blanks = json.load(open(os.path.join(ROOT, "config/blanks.json"), encoding="utf-8"))
    out = [{"code": b.get("code", ""), "category": b.get("category", ""), "name": b.get("name", ""),
            "text": plain("".join(b.get("info", [])) if isinstance(b.get("info"), list) else b.get("info", ""))} for b in blanks]
    with open(os.path.join(RES, "Data", "blanks.json"), "w", encoding="utf-8") as f:
        json.dump({"blanks": out}, f, ensure_ascii=False, indent=1)
    im, W, H, st = dmi_reader.read_meta(os.path.join(ROOT, "icons/obj/bureaucracy.dmi"))
    entries = []
    for s in st:
        if not s["name"].startswith("paper_stamp-") or "horny" in s["name"]:
            continue
        name = "stamp_" + s["name"][len("paper_stamp-"):]
        dmi_reader.frame(im, W, H, s["index"]).convert("RGBA").save(os.path.join(RES, "Sprites", name + ".png"))
        entries.append({"name": name, "frameWidth": W, "frameHeight": H, "frames": 1, "fps": 0.0, "source": "BlueMoon icons/obj/bureaucracy.dmi"})
    path = os.path.join(RES, "Data", "sprites.json")
    man = json.load(open(path, encoding="utf-8"))
    names = {e["name"] for e in entries}
    man["sprites"] = [e for e in man["sprites"] if e["name"] not in names] + entries
    with open(path, "w", encoding="utf-8") as f:
        json.dump(man, f, ensure_ascii=False, indent=1)
    print("blanks", len(out), "categories", sorted({b["category"] for b in out}), "stamp marks", len(entries))
