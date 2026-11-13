"""LIBRARY: the whole of BlueMoon inside the STARFORGE project (Assets/BM by default), from the verified EXTRACT.

  Sprites/<Category>/<dmi path>/<state>.png   every state of every .dmi (frames across, directions down) with its
                                               .meta (point filter, no compression), and _dmi.json beside the states
                                               (SFSprite v1: dirs, frames, delays, loop, rewind, movement, hotspots)
  Sounds/<path>                                every sound, with the extension of its real format (BM has MP3 and
                                               WAV files named .ogg; Unity would refuse them)
  Maps/<path>.json                             every map: keys with their vars, every cell of every z
  Code/                                        the DM database: types (parent, vars, procs, system), references,
                                               designs / techweb / crafting, dependencies, type -> icon
  Files/<path>                                 images, fonts, PSD/SVG, JSON/XML/YAML/CSV/text, documentation
  Source~/<path>                               the DM code and the tgui/tool sources as text. A folder ending in "~"
                                               is ignored by Unity, so BM's .js/.cs files are never compiled
  index.json                                   what is where, every path that had to be shortened, what was left out

Left out, with the reason in index.json: programs and libraries (.exe .dll .so), BYOND's compiled .dmb and .rsc (the
.rsc is a packed copy of the same icons and sounds), archives (the yarn package cache), debug symbols, system scripts
(.reg .vbs), 18+ content (never ships with STARFORGE), and BM's own empty files.

Paths: Unity 5.6 cannot open a path longer than 259 characters. A file whose path would not fit (the project may live
deep in a user folder) goes to <top>/~<hash of its folder>/<name>; index.json "moved" maps it back. At a short project
path (e.g. D:\\STARFORGE) every file keeps its BM path.
"""
import hashlib, json, os, re, shutil, time
from common import RESOURCES, STARFORGE

ADULT = re.compile(r"(lewd|arous|aphro|crocin|camphor|genital|breast|penis|vagina|testic|womb|nipple|semen|\bcum|femcum|lactat|"
                   r"dildo|buttplug|vibrator|fleshlight|chastity|condom|kink|bdsm|fetish|bondage|nympho|succubus|incubus|horny|sexual|\bsex|"
                   r"_lust|lust_|/interactions?/|(?<![a-z])erp(?![a-z])|pregnan)", re.I)
EXCLUDE_CATS = {"Executable": "program", "Library": "native library", "Debug Symbols": "debug symbols",
                "Archive": "archive (package cache), never unpacked", "BYOND Resource": "compiled BYOND resource cache: a packed copy of the icons and sounds"}
EXCLUDE_EXT = {".dmb": "compiled BYOND game", ".so": "native library", ".reg": "registry script", ".vbs": "system script"}
FILES_CATS = {"Image", "Vector Image", "Photoshop", "Font", "JSON Data", "XML Data", "Text", "YAML", "TOML", "CSV", "Documentation"}
MARKER = "BlueMoonLibrary"


class Placer:
    """Logical path (as in BM) -> a path that fits in 259 characters with its .meta."""

    def __init__(self, target):
        self.target = os.path.abspath(target)
        self.limit = 259 - len(self.target) - 1 - len(".meta")
        if self.limit < 40:
            raise SystemExit("The project path is too long for Unity (%d characters left): move the project to a shorter folder." % self.limit)
        self.moved = {}

    def place(self, logical):
        if len(logical) <= self.limit:
            return logical
        top, rest = logical.split("/", 1)
        folder, base = os.path.split(rest)
        h = hashlib.sha1(folder.encode("utf-8")).hexdigest()[:8]
        room = self.limit - len(top) - len("/~") - 8 - 1
        if len(base) > room:
            stem, ext = os.path.splitext(base)
            base = stem[:max(1, room - len(ext) - 5)] + "_" + hashlib.sha1(base.encode("utf-8")).hexdigest()[:4] + ext
        out = "%s/~%s/%s" % (top, h, base)
        self.moved[logical] = out
        return out


def sniff_audio(path):
    with open(path, "rb") as f:
        h = f.read(12)
    if h.startswith(b"OggS"):
        return ".ogg"
    if h.startswith(b"RIFF") and h[8:12] == b"WAVE":
        return ".wav"
    if h.startswith(b"ID3") or (len(h) > 2 and h[0] == 0xFF and (h[1] & 0xE0) == 0xE0 and (h[1] >> 1) & 3 and (h[1] >> 3) & 3 != 1
                                and (h[2] >> 4) not in (0, 15) and (h[2] >> 2) & 3 != 3):
        # a real MPEG frame header (version, layer, bitrate and rate not reserved): a UTF-16 text starts FF FE too
        return ".mp3"
    if h.startswith(b"MThd"):
        return ".mid"
    return None


def is_theora(path):
    """An Ogg file whose first stream is Theora is a video (BM keeps two of them as .ogg)."""
    with open(path, "rb") as f:
        return b"\x80theora" in f.read(4096)


def build(work, bm, target=None, force=False):
    target = os.path.abspath(target or os.path.join(STARFORGE, "Assets", "BM"))
    if not target.startswith(os.path.join(STARFORGE, "Assets") + os.sep) and not force:
        raise SystemExit("The library goes inside STARFORGE/Assets (or pass --force).")
    idx_path = os.path.join(target, "index.json")
    if os.path.isdir(target) and os.listdir(target):
        try:
            mine = json.load(open(idx_path, encoding="utf-8")).get("format") == MARKER
        except Exception:
            mine = False
        if not mine and not force:
            raise SystemExit("%s exists and was not made by this tool: refusing to write into it (or --force)." % target)
    root = work.root
    man = json.load(open(os.path.join(root, "manifest.json"), encoding="utf-8"))
    st = work.state["stages"]
    for need in ("dmi", "dmm", "dm"):
        if not st.get(need, {}).get("done"):
            raise SystemExit("Run EXTRACT first (stage %s is missing)." % need)
    pl = Placer(target)
    tpl = open(os.path.join(RESOURCES, "Sprites", "monkey.png.meta"), encoding="utf-8").read()
    jobs = []          # (source, logical, kind)
    left_out = {}
    adult = 0

    def out(rel, why):
        left_out[rel] = why

    # sprites: every state the DMI parser wrote, plus the state list beside them
    sprite_meta = []
    for r in sorted(st["dmi"]["done"]):
        if ADULT.search(r):
            adult += 1
            continue
        rec = json.load(open(os.path.join(root, "dmi", r + ".json"), encoding="utf-8"))
        keep = []
        for s in rec["states"]:
            if ADULT.search(s["name"]):
                adult += 1
                continue
            jobs.append((os.path.join(root, "extract", s["file"]), s["file"], "sprite"))
            keep.append(s)
        if keep:
            rec["states"] = keep
            folder = os.path.dirname(keep[0]["file"])
            sprite_meta.append((folder + "/_dmi.json", rec))
    # sounds, maps, files, sources
    skipped_defects = 0
    for f in man["files"]:
        r, cat = f["path"], f["category"]
        ext = os.path.splitext(r)[1].lower()
        if cat in EXCLUDE_CATS:
            out(r, EXCLUDE_CATS[cat])
            continue
        if ext in EXCLUDE_EXT:
            out(r, EXCLUDE_EXT[ext])
            continue
        if cat in ("BYOND Sprite", "BYOND Map"):
            continue           # their converted forms go in (Sprites/, Maps/)
        if ADULT.search(r):
            adult += 1
            continue
        src = os.path.join(bm, r)
        if f["size"] == 0:
            out(r, "empty file in BlueMoon")
            skipped_defects += 1
            continue
        real = sniff_audio(src) if cat in ("Audio", "Unknown") else None
        if real == ".ogg" and is_theora(src):
            jobs.append((src, "Files/" + (r[:-len(ext)] if ext else r) + ".ogv", "video"))   # Unity imports .ogv as a movie
        elif cat == "Audio" or real:
            if real is None:
                out(r, "not a readable sound")
                continue
            logical = "Sounds/" + (r[:-len(ext)] if ext else r) + real
            jobs.append((src, logical, "sound"))
        elif cat in FILES_CATS:
            jobs.append((src, "Files/" + r, "file"))
        else:
            jobs.append((src, "Source~/" + r, "source"))
    need = sum(os.path.getsize(s) for s, _, _ in jobs if os.path.exists(s))
    free = shutil.disk_usage(os.path.dirname(target) if not os.path.exists(target) else target).free
    if free < need + (1 << 30):
        raise SystemExit("Not enough space: the library needs %.1f GB, %.1f GB free (keep 1 GB spare)." % (need / 1e9, free / 1e9))
    os.makedirs(target, exist_ok=True)
    if not os.path.exists(idx_path):      # the marker first: an interrupted run can be resumed
        with open(idx_path, "w", encoding="utf-8") as fh:
            json.dump({"format": MARKER, "version": 1, "status": "incomplete"}, fh)
    t0 = time.time()
    copied = same = metas = 0
    counts = {}
    for i, (src, logical, kind) in enumerate(jobs):
        dst = os.path.join(target, pl.place(logical))
        os.makedirs(os.path.dirname(dst), exist_ok=True)
        if os.path.exists(dst) and os.path.getsize(dst) == os.path.getsize(src):
            same += 1
        else:
            shutil.copyfile(src, dst)
            copied += 1
        if kind == "sprite" and not os.path.exists(dst + ".meta"):
            guid = hashlib.md5(("BM:" + logical).encode("utf-8")).hexdigest()   # stable: the same file keeps its id
            with open(dst + ".meta", "w", encoding="utf-8", newline="") as m:
                m.write(re.sub(r"guid: [0-9a-f]{32}", "guid: " + guid, tpl, count=1))
            metas += 1
        counts[kind] = counts.get(kind, 0) + 1
        if i % 5000 == 0 and i:
            print("  %d / %d files" % (i, len(jobs)))
    # the state lists, the maps (18+ objects taken out of their keys), the DM database
    for logical, rec in sprite_meta:
        p = os.path.join(target, pl.place(logical))
        for s in rec["states"]:
            s["file"] = pl.place(s["file"])          # relative to the library root (Assets/BM)
        os.makedirs(os.path.dirname(p), exist_ok=True)
        with open(p, "w", encoding="utf-8") as fh:
            json.dump(rec, fh, ensure_ascii=False, separators=(",", ":"))
    counts["sprite sheets"] = len(sprite_meta)
    maps = 0
    for r in sorted(st["dmm"]["done"]):
        if ADULT.search(r):
            adult += 1
            continue
        m = json.load(open(os.path.join(root, "dmm", r + ".json"), encoding="utf-8"))
        for k, objs in m["keys"].items():
            m["keys"][k] = [o for o in objs if not ADULT.search(o[0])]
        m["types"] = {t: n for t, n in m["types"].items() if not ADULT.search(t)}
        p = os.path.join(target, pl.place("Maps/" + r[:-4] + ".json"))
        os.makedirs(os.path.dirname(p), exist_ok=True)
        with open(p, "w", encoding="utf-8") as fh:
            json.dump(m, fh, ensure_ascii=False, separators=(",", ":"))
        maps += 1
    counts["maps"] = maps
    os.makedirs(os.path.join(target, "Code"), exist_ok=True)
    types = json.load(open(os.path.join(root, "dm", "types.json"), encoding="utf-8"))
    types = {t: v for t, v in types.items() if not ADULT.search(t)}
    with open(os.path.join(target, "Code", "types.json"), "w", encoding="utf-8") as fh:
        json.dump(types, fh, ensure_ascii=False, separators=(",", ":"))
    for src, name in (("dm/references.json", "references.json"), ("dm/production.json", "production.json"),
                      ("deps/dependencies.json", "dependencies.json"), ("deps/icon_of.json", "icon_of.json")):
        if os.path.exists(os.path.join(root, src)):
            shutil.copyfile(os.path.join(root, src), os.path.join(target, "Code", name))
    counts["types"] = len(types)
    index = {"format": MARKER, "version": 1, "source": bm, "made": time.strftime("%Y-%m-%d %H:%M"), "counts": counts,
             "adult_left_out": adult, "left_out": left_out, "moved": pl.moved,
             "layout": {"Sprites": "every .dmi state (frames across, dirs down) + _dmi.json", "Sounds": "every sound, real format",
                        "Maps": "every map as JSON", "Code": "DM type database", "Files": "images, fonts, data files",
                        "Source~": "BM code as text (ignored by Unity)"}}
    with open(idx_path, "w", encoding="utf-8") as fh:
        json.dump(index, fh, ensure_ascii=False, indent=1)
    # what an earlier run put here and no longer belongs (a file now sorted differently, a type now filtered):
    # removed with its .meta, only inside this library folder (it carries our marker)
    expected = {os.path.normcase(os.path.join(target, pl.place(lg))) for _, lg, _ in jobs}
    expected |= {os.path.normcase(os.path.join(target, pl.place(lg))) for lg, _ in sprite_meta}
    expected |= {os.path.normcase(os.path.join(target, pl.place("Maps/" + r[:-4] + ".json"))) for r in st["dmm"]["done"]}
    expected |= {os.path.normcase(os.path.join(target, "Code", n)) for n in os.listdir(os.path.join(target, "Code"))}
    expected.add(os.path.normcase(idx_path))
    stale = 0
    for d, dirs, files in os.walk(target, topdown=False):
        for f in files:
            p = os.path.join(d, f)
            if f.endswith(".meta"):
                continue
            if os.path.normcase(p) not in expected:
                os.remove(p)
                if os.path.exists(p + ".meta"):
                    os.remove(p + ".meta")
                stale += 1
        for f in files:                       # a .meta whose file or folder is gone
            p = os.path.join(d, f)
            if f.endswith(".meta") and os.path.exists(p) and not os.path.exists(p[:-5]):
                os.remove(p)
        if d != target and not os.listdir(d):
            os.rmdir(d)
            if os.path.exists(d + ".meta"):
                os.remove(d + ".meta")
    if stale:
        print("  removed %d files an earlier run left that no longer belong" % stale)
    s = work.stage("library")
    s["done"]["library"] = {"target": target, "counts": counts, "copied": copied, "same": same, "metas": metas, "moved": len(pl.moved),
                            "adult": adult, "left_out": len(left_out), "seconds": round(time.time() - t0)}
    work.save()
    print("library -> %s" % target)
    print("  %s" % ", ".join("%s %d" % kv for kv in sorted(counts.items())))
    print("  copied %d, already there %d, new .meta %d, shortened paths %d, 18+ left out %d, other left out %d (%.1f GB of files)"
          % (copied, same, metas, len(pl.moved), adult, len(left_out), need / 1e9))
    return index
