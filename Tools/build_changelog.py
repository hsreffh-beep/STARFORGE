"""The in-game changelog (StationUI.Changelog) from MODLOG.md: every "## " section as an entry, newest first, its
bullet lists as items with their sub-items (indent by two spaces), markdown marks stripped.

Usage: python -E Tools/build_changelog.py   (writes Assets/STARFORGE/Resources/Data/changelog.json)
"""
import json, os, re

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
SRC = os.path.join(ROOT, "MODLOG.md")
OUT = os.path.join(ROOT, "Assets", "STARFORGE", "Resources", "Data", "changelog.json")


def clean(t):
    t = re.sub(r"\*\*(.+?)\*\*", r"\1", t)
    t = re.sub(r"`([^`]+)`", r"\1", t)
    t = re.sub(r"\[([^\]]+)\]\([^)]+\)", r"\1", t)
    return t.strip()


entries = []
cur = None
for raw in open(SRC, encoding="utf-8-sig").read().replace("\r\n", "\n").split("\n"):
    if raw.startswith("## "):
        title = clean(raw[3:])
        m = re.search(r"v(\d+\.\d+)", title)
        d = re.match(r"(\d{4}-\d{2}-\d{2})", title)
        cur = {"title": title, "version": m.group(1) if m else "", "date": d.group(1) if d else "", "lines": [], "depth": []}
        entries.append(cur)
        continue
    if cur is None or not raw.strip():
        continue
    m = re.match(r"^(\s*)[-*]\s+(.*)$", raw)
    if m:
        depth = min(3, len(m.group(1).replace("\t", "  ")) // 2)
        cur["lines"].append(clean(m.group(2)))
        cur["depth"].append(depth)
    elif cur["lines"] and raw.startswith("  "):
        cur["lines"][-1] += " " + clean(raw)   # a wrapped line of the item above
    else:
        cur["lines"].append(clean(raw))
        cur["depth"].append(0)
entries.reverse()
json.dump({"entries": entries}, open(OUT, "w", encoding="utf-8"), ensure_ascii=False, indent=0)
print("changelog entries", len(entries), "items", sum(len(e["lines"]) for e in entries))
