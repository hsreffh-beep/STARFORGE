"""Shared plumbing of the BlueMoon -> STARFORGE migration: paths, the operation log, the resumable state, checksums,
safe writes (never over a file the migration did not write itself unless asked)."""
import hashlib, json, os, re, time

HERE = os.path.dirname(os.path.abspath(__file__))
TOOLS = os.path.dirname(HERE)
STARFORGE = os.path.dirname(TOOLS)
RESOURCES = os.path.join(STARFORGE, "Assets", "STARFORGE", "Resources")
REPORTS = os.path.join(STARFORGE, "docs", "migration")

SKIP_DIRS = {".git", ".svn", "__pycache__", "node_modules"}

# the categories of the user's scanner.py (bluemoon_manifest.json), kept as they are, plus what it calls Unknown
FORMATS = {
    ".dmi": "BYOND Sprite", ".dmm": "BYOND Map", ".dm": "BYOND Source", ".dme": "BYOND Project", ".dmf": "BYOND Interface",
    ".png": "Image", ".jpg": "Image", ".jpeg": "Image", ".tga": "Image", ".bmp": "Image", ".gif": "Image", ".svg": "Vector Image", ".psd": "Photoshop",
    ".ogg": "Audio", ".wav": "Audio", ".mp3": "Audio", ".mid": "Audio", ".midi": "Audio",
    ".ttf": "Font", ".otf": "Font", ".woff": "Font", ".woff2": "Font",
    ".json": "JSON Data", ".xml": "XML Data", ".txt": "Text", ".yml": "YAML", ".yaml": "YAML", ".toml": "TOML", ".csv": "CSV", ".sql": "SQL",
    ".rsc": "BYOND Resource", ".rsi": "RSI Sprite", ".obj": "3D Model", ".fbx": "3D Model", ".mtl": "3D Material", ".blend": "Blender Model",
    ".zip": "Archive", ".rar": "Archive", ".7z": "Archive", ".gz": "Archive", ".tar": "Archive",
    ".dll": "Library", ".exe": "Executable", ".pdb": "Debug Symbols",
    ".py": "Python Source", ".cs": "C# Source", ".md": "Documentation", ".html": "HTML", ".htm": "HTML", ".css": "CSS", ".scss": "CSS",
    ".js": "JavaScript", ".cjs": "JavaScript", ".ts": "TypeScript", ".tsx": "TypeScript", ".bat": "Script", ".sh": "Script", ".ps1": "Script",
}


def category(path):
    return FORMATS.get(os.path.splitext(path)[1].lower(), "Unknown")


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def rel(path, root):
    return os.path.relpath(path, root).replace("\\", "/")


class Work:
    """The migration's own folder (outside both projects): state.json (resume), log.txt, the extracted outputs."""

    def __init__(self, root):
        self.root = os.path.abspath(root)
        os.makedirs(self.root, exist_ok=True)
        self.state_path = os.path.join(self.root, "state.json")
        self.state = json.load(open(self.state_path, encoding="utf-8")) if os.path.exists(self.state_path) else {"stages": {}, "written": {}}
        self.log_file = open(os.path.join(self.root, "log.txt"), "a", encoding="utf-8")

    def log(self, msg):
        line = time.strftime("%Y-%m-%d %H:%M:%S ") + msg
        self.log_file.write(line + "\n")
        self.log_file.flush()

    def stage(self, name):
        return self.state["stages"].setdefault(name, {"done": {}, "failed": {}, "started": time.time()})

    def save(self):
        tmp = self.state_path + ".tmp"
        with open(tmp, "w", encoding="utf-8") as f:
            json.dump(self.state, f, ensure_ascii=False)
        os.replace(tmp, self.state_path)

    def path(self, *parts):
        p = os.path.join(self.root, *parts)
        os.makedirs(os.path.dirname(p), exist_ok=True)
        return p

    def write_json(self, rel_path, data, compact=False):
        """Writes an output of the migration (and records its checksum: VALIDATE re-reads them)."""
        p = self.path(rel_path)
        with open(p, "w", encoding="utf-8") as f:
            json.dump(data, f, ensure_ascii=False, separators=(",", ":") if compact else None, indent=None if compact else 1)
        self.state["written"][rel_path.replace("\\", "/")] = sha256(p)
        return p

    def record(self, rel_path):
        p = os.path.join(self.root, rel_path)
        self.state["written"][rel_path.replace("\\", "/")] = sha256(p)


def safe_target(path, work, force=False):
    """Protection from overwriting: a file outside the work folder is replaced only if the migration wrote it before
    (its checksum is in the state) or force is given."""
    if not os.path.exists(path) or force:
        return True
    key = "target:" + os.path.abspath(path)
    return work.state["written"].get(key) == sha256(path)


TYPE_PATH = re.compile(r"^/(obj|mob|turf|area|datum)(/[\w\-]+)+$")


def ported_types(work_root=None):
    """Every BM type path that STARFORGE's own data names (Data/*.json, Stations/*/station.json): items, map objects,
    doors, machines, areas, turfs, mobs, jobs, designs, recipes, reagents... Files that keep BM content by name instead
    of by type (appearance, accessories, languages, quirks) are not counted, so the share is a lower bound."""
    out = set()

    def walk(o):
        if isinstance(o, dict):
            for k, v in o.items():
                if TYPE_PATH.match(k):
                    out.add(k)
                walk(v)
        elif isinstance(o, list):
            for v in o:
                walk(v)
        elif isinstance(o, str) and TYPE_PATH.match(o):
            out.add(o)
    for d in ("Data", "Stations"):
        for r, _, fs in os.walk(os.path.join(RESOURCES, d)):
            for f in fs:
                if f.endswith(".json"):
                    try:
                        data = json.load(open(os.path.join(r, f), encoding="utf-8-sig"))
                    except ValueError:
                        continue
                    walk(data)
                    if f == "jobs.json":            # jobs are kept by id: assistant = /datum/job/assistant
                        out.update("/datum/job/" + j["id"] for j in data["jobs"])
                    if f == "station.json" and work_root:
                        # turfs are converted cell by cell into a kind and a sprite: every turf type of the source map
                        jp = os.path.join(work_root, "dmm", data["source"] + ".json")
                        if os.path.exists(jp):
                            out.update(t for t in json.load(open(jp, encoding="utf-8"))["types"] if t.startswith("/turf"))
                    if f == "research.json" and work_root:
                        # designs and techweb nodes are kept by their BM id: back to their /datum types through the DM database
                        pp = os.path.join(work_root, "dm", "production.json")
                        if os.path.exists(pp):
                            prod = json.load(open(pp, encoding="utf-8"))
                            ids = {d["id"] for d in data.get("designs", [])}
                            nodes = {n["id"] for n in data.get("nodes", [])}
                            out.update(d["type"] for d in prod["designs"] if d["id"] in ids)
                            out.update(n["type"] for n in prod["techweb"] if n["id"] in nodes)
    return out
