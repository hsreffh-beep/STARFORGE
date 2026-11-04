"""Minimal DM (BYOND) type database for the STARFORGE converters.

Reads the .dme include order, then every included .dm file, and records
  type path -> {var: raw value}
for variables assigned directly in type blocks. Proc bodies are skipped.
Later definitions override earlier ones, like the DM compiler does.
Also collects #define constants.

Usage as a module:
    db = DMTypes.load(r"D:\\BM\\BlueMoon-Station")
    db.var("/obj/machinery/door/airlock/engineering", "icon")   # inherited lookup
"""
import os, re, json, sys

TYPE_LINE = re.compile(r'^(/[\w/]+?)\s*(\{.*)?$')
VAR_LINE = re.compile(r'^(?:var/)?(?:[\w]+/)*?(\w+)\s*=\s*(.*)$')
DEFINE = re.compile(r'^\s*#define\s+(\w+)\s+(.+?)\s*$')
INCLUDE = re.compile(r'^#include\s+"(.+?)"')
FUNC_DEFINE = re.compile(r'^\s*#define\s+(\w+)\(([^)]*)\)\s*(.*)$')
MACRO_CALL = re.compile(r'^(\w+)\((.*)\)\s*$')

BUILTIN_PARENTS = {"/obj": "/atom/movable", "/mob": "/atom/movable", "/atom/movable": "/atom",
                   "/turf": "/atom", "/area": "/atom", "/atom": None, "/datum": None}


def strip_comments(text):
    """Removes // and /* */ comments outside of string literals."""
    out = []
    i, n = 0, len(text)
    in_str = None
    depth_block = 0
    while i < n:
        c = text[i]
        if depth_block:
            if text.startswith("*/", i):
                depth_block -= 1
                i += 2
                continue
            if text.startswith("/*", i):
                depth_block += 1
                i += 2
                continue
            if c == "\n":
                out.append(c)
            i += 1
            continue
        if in_str:
            out.append(c)
            if c == "\\" and i + 1 < n:
                out.append(text[i + 1])
                i += 2
                continue
            if c == in_str or (c == "\n" and in_str == '"'):
                in_str = None
            i += 1
            continue
        if c in "\"'":
            in_str = c
            out.append(c)
            i += 1
            continue
        if text.startswith("//", i):
            j = text.find("\n", i)
            i = n if j < 0 else j
            continue
        if text.startswith("/*", i):
            depth_block = 1
            i += 2
            continue
        out.append(c)
        i += 1
    return "".join(out)


def split_args(s):
    parts, depth, cur, q = [], 0, [], None
    for ch in s:
        if q:
            cur.append(ch)
            if ch == q:
                q = None
            continue
        if ch in "\"'":
            q = ch
        elif ch == "(":
            depth += 1
        elif ch == ")":
            depth -= 1
        if ch == "," and depth == 0:
            parts.append("".join(cur))
            cur = []
        else:
            cur.append(ch)
    parts.append("".join(cur))
    return parts


def indent_of(line):
    tabs = 0
    for ch in line:
        if ch == "\t":
            tabs += 1
        elif ch == " ":
            tabs += 0.25
        else:
            break
    return int(tabs)


def balanced(s):
    depth = 0
    in_str = None
    for ch in s:
        if in_str:
            if ch == in_str:
                in_str = None
            continue
        if ch in "\"'":
            in_str = ch
        elif ch in "([{":
            depth += 1
        elif ch in ")]}":
            depth -= 1
    return depth <= 0


BUILTIN_DIRS = {"NORTH": 1, "SOUTH": 2, "EAST": 4, "WEST": 8, "NORTHEAST": 5, "NORTHWEST": 9, "SOUTHEAST": 6, "SOUTHWEST": 10,
                "UP": 16, "DOWN": 32}


class DMTypes:
    def __init__(self):
        self.types = {}
        self.defines = {}
        self.macros = {}
        self.files = 0

    @staticmethod
    def load(root, dme="tgstation.dme"):
        db = DMTypes()
        with open(os.path.join(root, dme), encoding="utf-8", errors="replace") as f:
            includes = [m.group(1).replace("\\", "/") for m in map(INCLUDE.match, f) if m]
        for rel in includes:
            path = os.path.join(root, rel)
            if rel.endswith(".dm") and os.path.isfile(path):
                db.parse_file(path)
        return db

    def parse_file(self, path):
        self.files += 1
        with open(path, encoding="utf-8", errors="replace") as f:
            text = strip_comments(f.read())
        lines = text.split("\n")
        current = None
        i = 0
        while i < len(lines):
            raw = lines[i].rstrip("\r")
            i += 1
            if not raw.strip():
                continue
            fm = FUNC_DEFINE.match(raw)
            if fm:
                body = fm.group(3)
                while body.endswith("\\") and i < len(lines):
                    body = body[:-1] + "\n" + lines[i].rstrip("\r")
                    i += 1
                body = body.rstrip("\\")
                self.macros[fm.group(1)] = ([p.strip() for p in fm.group(2).split(",") if p.strip()], body)
                continue
            if raw.startswith("#undef"):
                continue
            mc = MACRO_CALL.match(raw)
            if mc and mc.group(1) in self.macros:
                params, body = self.macros[mc.group(1)]
                args = [a.strip() for a in split_args(mc.group(2))]
                for p, a in zip(params, args):
                    body = body.replace("##" + p, a)
                    body = re.sub(r'\b%s\b' % re.escape(p), lambda _m, a=a: a, body)
                for line in body.split("\n"):
                    line = line.strip().rstrip("\\").strip()
                    tm = TYPE_LINE.match(line)
                    if tm and line.startswith("/"):
                        tp = tm.group(1).rstrip("/")
                        self.types.setdefault(tp, {})
                        if tm.group(2):
                            for part in tm.group(2).strip("{} ").split(";"):
                                vm = VAR_LINE.match(part.strip())
                                if vm:
                                    self.types[tp][vm.group(1)] = vm.group(2).strip()
                current = None
                continue
            m = DEFINE.match(raw)
            if m:
                self.defines[m.group(1)] = m.group(2)
                continue
            if raw.startswith("#"):
                continue
            if indent_of(raw) == 0:
                current = None
                m = TYPE_LINE.match(raw.strip())
                if m and "/proc/" not in raw and "/verb/" not in raw and "(" not in raw:
                    current = m.group(1).rstrip("/")
                    self.types.setdefault(current, {})
                    if m.group(2):  # /type{var = x; var2 = y}
                        body = m.group(2).strip("{} ")
                        for part in body.split(";"):
                            vm = VAR_LINE.match(part.strip())
                            if vm:
                                self.types[current][vm.group(1)] = vm.group(2).strip()
                continue
            if current is None or indent_of(raw) != 1:
                continue
            s = raw.strip()
            if "(" in s.split("=")[0]:
                continue  # proc definition inside the type block
            vm = VAR_LINE.match(s)
            if not vm:
                continue
            value = vm.group(2).strip()
            while not balanced(value) and i < len(lines):
                value += " " + lines[i].strip()
                i += 1
            self.types[current][vm.group(1)] = value

    def parent(self, t):
        if t in BUILTIN_PARENTS:
            return BUILTIN_PARENTS[t]
        p = self.types.get(t, {}).get("parent_type")
        if p and p.startswith("/"):
            return p
        k = t.rfind("/")
        return t[:k] if k > 0 else None

    def var(self, t, name, default=None):
        seen = 0
        while t and seen < 64:
            v = self.types.get(t, {}).get(name)
            if v is not None:
                return v
            t = self.parent(t)
            seen += 1
        return default

    def exists(self, t):
        return t in self.types

    # ---- value helpers ----
    def string(self, raw):
        if raw is None:
            return None
        raw = raw.strip()
        if len(raw) >= 2 and raw[0] == raw[-1] and raw[0] in "\"'":
            return re.sub(r"\\(improper|proper|the|The|a|an|A|An) ", "", raw[1:-1])
        return None

    def number(self, raw, default=None, depth=0):
        if raw is None or depth > 8:
            return default
        raw = raw.strip()
        if raw in ("TRUE",):
            return 1
        if raw in ("FALSE", "null"):
            return 0
        if raw in BUILTIN_DIRS:   # DM built-ins, not #defines: dir = EAST in a type
            return BUILTIN_DIRS[raw]
        try:
            return float(raw)
        except ValueError:
            pass
        if raw in self.defines:
            return self.number(self.defines[raw], default, depth + 1)
        m = re.match(r'^\(?\s*([\w.]+)\s*([+-])\s*([\w.]+)\s*\)?$', raw)
        if m:
            a = self.number(m.group(1), None, depth + 1)
            b = self.number(m.group(3), None, depth + 1)
            if a is not None and b is not None:
                return a + b if m.group(2) == "+" else a - b
        return default


if __name__ == "__main__":
    db = DMTypes.load(sys.argv[1])
    print("files", db.files, "types", len(db.types), "defines", len(db.defines))
    for t in sys.argv[2:]:
        print(t, {k: db.var(t, k) for k in ("name", "icon", "icon_state", "density", "layer", "req_access_txt", "req_one_access_txt")})
