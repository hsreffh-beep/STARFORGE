"""BlueMoon -> STARFORGE migration manager.

  python -E Tools/migration/migrate.py <MODE> --bm <BlueMoon root> [--work D:/BM_migration] [--prior bluemoon_manifest.json]
                                       [--only dmi,dmm,dm,audio,other] [--retry-failed] [--force] [--confirm]

Modes
  SCAN      every file: category, size, sha256; compared with the preliminary manifest (added / gone / changed),
            duplicates by content                                             -> <work>/manifest.json
  DRYRUN    what EXTRACT would do (files to process per stage, already done, failed) — writes nothing but plan.json
  EXTRACT   DMI (every state as a PNG strip + SFSprite JSON, by category), DMM (every map, every cell, types linked to
            DM), DM (type database, systems, references, designs / techweb / crafting), audio (format, rate, channels,
            length), other files (images, fonts, JSON/XML, text, ZIP listings — nothing unpacked)   -> <work>/...
  RESUME    EXTRACT again: what is done (same checksum) is skipped; with --retry-failed the failures are tried again
  VALIDATE  every output re-read against its checksum, every PNG decoded, every DMI state has its strip, manifest files
            still there, references between resources resolved                 -> <work>/validation.json
  IMPORT    the compatible content into STARFORGE through its own converters (Tools/import_all.py): only with
            --confirm, and only when Assets/STARFORGE/Resources has no uncommitted changes (or --force)
  DEPS      links between the outputs: map type -> DM type -> icon -> icon_state, sounds, designs, techweb  -> <work>/deps/
  LIBRARY   the whole of BlueMoon into the project (Assets/BM): every sprite state, sound, map, the DM database,
            data files, the code as text (see library.py)  [--target <folder inside Assets>]
  REPORT    the eight reports into STARFORGE/docs/migration/
Everything is logged to <work>/log.txt; the state (<work>/state.json) makes every stage resumable.
"""
import json, os, subprocess, sys, time, traceback
from collections import Counter, defaultdict

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import Work, STARFORGE, RESOURCES, REPORTS, TOOLS, sha256, category, ported_types
import scanner, dmi_parser, dmm_parser, resources

STAGES = ["dmi", "dmm", "dm", "audio", "other"]


def load_manifest(work):
    p = os.path.join(work.root, "manifest.json")
    if not os.path.exists(p):
        raise SystemExit("No manifest: run SCAN first.")
    return json.load(open(p, encoding="utf-8"))


def files_for(manifest, stage):
    cats = {"dmi": ("BYOND Sprite",), "dmm": ("BYOND Map",), "audio": ("Audio",)}
    if stage in cats:
        return [f for f in manifest["files"] if f["category"] in cats[stage]]
    if stage == "other":
        skip = ("BYOND Sprite", "BYOND Map", "Audio", "BYOND Source")
        return [f for f in manifest["files"] if f["category"] not in skip]
    return []


def run_files(work, bm, stage, files, fn, retry):
    st = work.stage(stage)
    n_new = n_skip = n_fail = 0
    for f in files:
        r = f["path"]
        if r in st["done"] and st["done"][r].get("sha256") == f["sha256"]:
            n_skip += 1
            continue
        if r in st["failed"] and not retry:
            n_fail += 1
            continue
        try:
            st["done"][r] = dict(fn(os.path.join(bm, r), r, f), sha256=f["sha256"])
            st["failed"].pop(r, None)
            n_new += 1
        except Exception as ex:
            st["failed"][r] = "%s: %s" % (type(ex).__name__, ex)
            n_fail += 1
            work.log("FAIL %s %s %s" % (stage, r, st["failed"][r]))
        if (n_new + n_fail) % 200 == 0:
            work.save()
    work.save()
    work.log("%s: %d processed, %d already done, %d failed" % (stage, n_new, n_skip, n_fail))
    print("%-6s %d processed, %d already done, %d failed" % (stage, n_new, n_skip, n_fail))


def extract(work, bm, only, retry):
    manifest = load_manifest(work)
    out_root = os.path.join(work.root, "extract")
    if "dmi" in only:
        def do_dmi(path, r, f):
            rec = dmi_parser.extract(path, r, out_root, f["sha256"])
            work.write_json(os.path.join("dmi", r + ".json"), rec, compact=True)
            return {"states": len(rec["states"]), "category": rec["category"], "problems": rec["problems"],
                    "animated": sum(1 for s in rec["states"] if s["frames"] > 1), "size": [rec["width"], rec["height"]]}
        run_files(work, bm, "dmi", files_for(manifest, "dmi"), do_dmi, retry)
    if "dm" in only:
        st = work.stage("dm")
        dme_sha = sha256(os.path.join(bm, "tgstation.dme"))
        if st["done"].get("tgstation.dme", {}).get("sha256") != dme_sha or retry:
            import dm_analyzer
            t = time.time()
            res, db = dm_analyzer.analyze(bm, ported_types(work.root))
            work.write_json("dm/types.json", res["types"], compact=True)
            work.write_json("dm/references.json", res["references"])
            work.write_json("dm/production.json", res["production"])
            work.write_json("dm/summary.json", {k: v for k, v in res.items() if k not in ("types", "references", "production")})
            st["done"]["tgstation.dme"] = {"sha256": dme_sha, "types": res["type_count"], "seconds": round(time.time() - t)}
            work.save()
            print("dm     %d types from %d files" % (res["type_count"], res["dm_files"]))
    known = None
    if "dmm" in only:
        tp = os.path.join(work.root, "dm", "types.json")
        known = set(json.load(open(tp, encoding="utf-8"))) if os.path.exists(tp) else set()
        ported = ported_types(work.root)

        def do_dmm(path, r, f):
            m = dmm_parser.parse(path)
            tc = dmm_parser.type_counts(m)
            unknown = sorted(t for t in tc if known and t not in known)
            unsupported = sorted(t for t in tc if t not in ported and not t.startswith(("/area", "/turf")))
            work.write_json(os.path.join("dmm", r + ".json"), {"source": r, "format": m["format"], "size": m["size"], "keylen": m["keylen"],
                                                               "keys": m["keys"], "grid": m["grid"], "types": tc}, compact=True)
            return {"size": m["size"], "keys": len(m["keys"]), "types": len(tc), "objects": sum(n for t, n in tc.items() if not t.startswith(("/area", "/turf"))),
                    "unknown_types": unknown[:50], "unknown_count": len(unknown), "unsupported_count": len(unsupported), "missing_keys": m["missing_keys"]}
        run_files(work, bm, "dmm", files_for(manifest, "dmm"), do_dmm, retry)
    if "audio" in only:
        def do_audio(path, r, f):
            return dict(resources.audio(path), size=f["size"], format=f["extension"])
        run_files(work, bm, "audio", files_for(manifest, "audio"), do_audio, retry)
    if "other" in only:
        def do_other(path, r, f):
            return dict(resources.other(path, f["category"]), category=f["category"], size=f["size"])
        run_files(work, bm, "other", files_for(manifest, "other"), do_other, retry)


def dry_run(work, bm):
    manifest = load_manifest(work)
    plan = {}
    for stage in STAGES:
        st = work.state["stages"].get(stage, {"done": {}, "failed": {}})
        fs = files_for(manifest, stage) if stage != "dm" else [{"path": "tgstation.dme", "sha256": sha256(os.path.join(bm, "tgstation.dme"))}]
        todo = [f["path"] for f in fs if st["done"].get(f["path"], {}).get("sha256") != f["sha256"]]
        plan[stage] = {"files": len(fs), "to_process": len(todo), "done": len(fs) - len(todo), "failed": len(st["failed"]),
                       "bytes": sum(f.get("size", 0) for f in fs if f["path"] in set(todo))}
    work.write_json("plan.json", plan)
    for k, v in plan.items():
        print("%-6s %6d files, %6d to process (%.1f MB), %d done, %d failed" % (k, v["files"], v["to_process"], v["bytes"] / 1e6, v["done"], v["failed"]))
    return plan


def validate(work, bm):
    out = {"checked": 0, "bad_checksum": [], "missing_outputs": [], "bad_png": [], "missing_state_png": [], "lost_sources": [], "time": time.time()}
    for relp, h in work.state["written"].items():
        if relp.startswith("target:"):
            continue
        p = os.path.join(work.root, relp)
        out["checked"] += 1
        if not os.path.exists(p):
            out["missing_outputs"].append(relp)
        elif sha256(p) != h:
            out["bad_checksum"].append(relp)
    from PIL import Image
    pngs = 0
    for relp, rec in work.state["stages"].get("dmi", {}).get("done", {}).items():
        jp = os.path.join(work.root, "dmi", relp + ".json")
        if not os.path.exists(jp):
            out["missing_outputs"].append("dmi/" + relp + ".json")
            continue
        for s in json.load(open(jp, encoding="utf-8"))["states"]:
            pp = os.path.join(work.root, "extract", s["file"])
            if not os.path.exists(pp):
                out["missing_state_png"].append(s["file"])
                continue
            try:
                Image.open(pp).verify()
                pngs += 1
            except Exception as ex:
                out["bad_png"].append("%s: %s" % (s["file"], ex))
    out["png_verified"] = pngs
    manifest = load_manifest(work)
    for f in manifest["files"]:
        if not os.path.exists(os.path.join(bm, f["path"])):
            out["lost_sources"].append(f["path"])
    refs = os.path.join(work.root, "dm", "summary.json")
    if os.path.exists(refs):
        out["unresolved"] = json.load(open(refs, encoding="utf-8"))["unresolved"]
    out["ok"] = not (out["bad_checksum"] or out["missing_outputs"] or out["bad_png"] or out["missing_state_png"])
    work.write_json("validation.json", out)
    print("validate: %d outputs, %d PNG verified, bad checksums %d, missing %d, bad PNG %d, missing strips %d, lost sources %d -> %s"
          % (out["checked"], pngs, len(out["bad_checksum"]), len(out["missing_outputs"]), len(out["bad_png"]), len(out["missing_state_png"]), len(out["lost_sources"]), "OK" if out["ok"] else "PROBLEMS"))
    return out


def do_import(work, bm, confirm, force):
    if not confirm:
        raise SystemExit("IMPORT changes STARFORGE: run it with --confirm.")
    st = subprocess.run(["git", "-C", STARFORGE, "status", "--porcelain", "--", "Assets/STARFORGE/Resources"], capture_output=True, text=True)
    if st.stdout.strip() and not force:
        raise SystemExit("Assets/STARFORGE/Resources has uncommitted changes: commit them first (or --force).")
    work.log("IMPORT through Tools/import_all.py")
    p = subprocess.run([sys.executable, "-E", os.path.join(TOOLS, "import_all.py"), bm], cwd=STARFORGE, capture_output=True, text=True, encoding="utf-8", errors="replace")
    print(p.stdout[-3000:])
    work.stage("import")["done"]["import_all"] = {"returncode": p.returncode, "time": time.time(), "tail": p.stdout[-2000:]}
    work.save()
    chk = subprocess.run([sys.executable, "-E", os.path.join(TOOLS, "asset_check.py"), bm], cwd=STARFORGE, capture_output=True, text=True, encoding="utf-8", errors="replace")
    print(chk.stdout[-800:])
    return p.returncode


def main():
    a = sys.argv[1:]
    if not a:
        print(__doc__)
        return 1
    mode = a[0].upper().replace(" ", "").replace("_", "")
    opt = lambda k, d=None: a[a.index(k) + 1] if k in a and a.index(k) + 1 < len(a) else d
    bm = opt("--bm", "C:/Users/andre/Documents/GitHub/BlueMoon-Station")
    work = Work(opt("--work", "D:/BM_migration"))
    only = set((opt("--only") or ",".join(STAGES)).split(","))
    work.log("=== %s (bm %s)" % (mode, bm))
    try:
        if mode == "SCAN":
            m = scanner.scan(bm, work, opt("--prior"))
            print("SCAN %d files, %.2f GB, duplicate groups %d, errors %d" % (m["file_count"], m["total_size"] / 1024 ** 3, len(m["duplicates"]), len(m["errors"])))
            if m["compare"]:
                c = m["compare"]
                print("vs prior manifest (%d files): added %d, gone %d, changed %d" % (c["prior_count"], len(c["added"]), len(c["gone"]), len(c["changed"])))
        elif mode == "DRYRUN":
            dry_run(work, bm)
        elif mode in ("EXTRACT", "RESUME"):
            extract(work, bm, only, "--retry-failed" in a)
        elif mode == "VALIDATE":
            validate(work, bm)
        elif mode == "IMPORT":
            return do_import(work, bm, "--confirm" in a, "--force" in a)
        elif mode == "LIBRARY":
            import library
            library.build(work, bm, opt("--target"), "--force" in a)
        elif mode == "DEPS":
            import deps
            deps.analyze(work)
        elif mode == "REPORT":
            import reports
            reports.write(work, bm)
        else:
            print(__doc__)
            return 1
    except SystemExit:
        raise
    except Exception:
        work.log("ERROR " + traceback.format_exc())
        raise
    return 0


if __name__ == "__main__":
    try:
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    except Exception:
        pass
    sys.exit(main())
