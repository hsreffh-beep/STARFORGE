"""SCAN: every file of the BlueMoon checkout — path, category, size, sha256 — compared with a preliminary manifest
(bluemoon_manifest.json from the user's scanner.py): files added, gone or changed since, duplicates by content."""
import json, os
from collections import Counter, defaultdict
from common import SKIP_DIRS, category, sha256, rel


def scan(bm, work, prior=None, hashes=True):
    st = work.stage("scan")
    files = []
    for cur, dirs, names in os.walk(bm):
        dirs[:] = sorted(d for d in dirs if d not in SKIP_DIRS)
        for n in names:
            p = os.path.join(cur, n)
            r = rel(p, bm)
            try:
                size = os.path.getsize(p)
                mtime = os.path.getmtime(p)
                old = st["done"].get(r)
                # resume: an unchanged file (same size and time) keeps its checksum
                h = old["sha256"] if old and old.get("size") == size and old.get("mtime") == mtime else (sha256(p) if hashes else "")
                e = {"path": r, "category": category(n), "extension": os.path.splitext(n)[1].lower(), "size": size, "mtime": mtime, "sha256": h}
                st["done"][r] = e
                files.append(e)
            except OSError as ex:
                st["failed"][r] = str(ex)
    files.sort(key=lambda x: x["path"].lower())
    by_hash = defaultdict(list)
    for f in files:
        if f["sha256"]:
            by_hash[f["sha256"]].append(f["path"])
    dups = {h: ps for h, ps in by_hash.items() if len(ps) > 1}
    cmp = None
    if prior and os.path.exists(prior):
        pm = json.load(open(prior, encoding="utf-8"))
        old = {f["path"]: f for f in pm.get("files", [])}
        now = {f["path"]: f for f in files}
        cmp = {"prior": prior, "prior_count": len(old), "added": sorted(set(now) - set(old)), "gone": sorted(set(old) - set(now)),
               "changed": sorted(p for p in set(now) & set(old) if old[p].get("sha256") and now[p]["sha256"] and old[p]["sha256"] != now[p]["sha256"]),
               "prior_summary": pm.get("summary", {})}
    manifest = {"source": os.path.abspath(bm), "file_count": len(files), "total_size": sum(f["size"] for f in files),
                "formats": dict(Counter(f["category"] for f in files)), "files": files,
                "duplicates": {h: ps for h, ps in sorted(dups.items(), key=lambda kv: -len(kv[1]))}, "errors": st["failed"], "compare": cmp}
    work.write_json("manifest.json", manifest, compact=True)
    work.save()
    work.log("SCAN %d files, %.2f GB, %d duplicate groups, %d errors" % (len(files), manifest["total_size"] / 1024 ** 3, len(dups), len(st["failed"])))
    return manifest
