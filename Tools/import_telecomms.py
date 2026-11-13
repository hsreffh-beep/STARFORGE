"""BM telecommunications (code/game/machinery/telecomms) as data for StationSim.Telecomms.

Usage: python -E Tools/import_telecomms.py <BlueMoon root> <Unity Resources dir>

Writes Resources/Data/telecomms.json:
  machines: every /obj/machinery/telecomms type: kind (receiver, hub, bus, processor, server, broadcaster, relay,
            message_server, allinone), id, network, autolinkers (machines sharing one link up at round start, within 20
            tiles, or anywhere for hubs and relays: long_range_link), freq_listening (the FREQ_* defines resolved to
            their numbers; empty = every frequency), the server's channel name
  channels: STARFORGE's radio channels with their BM frequency (code/__DEFINES/radio.dm)
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dm_types import DMTypes

ROOT, RES = sys.argv[1], sys.argv[2]
db = DMTypes.load(ROOT)
KINDS = ("receiver", "hub", "bus", "processor", "server", "broadcaster", "relay", "message_server", "allinone")


def define(name, depth=0):
    v = db.defines.get(name)
    if v is None or depth > 4:
        return None
    v = v.strip()
    if re.fullmatch(r"\d+", v):
        return int(v)
    return define(v, depth + 1)


def freqs(raw):
    out = []
    for tok in re.findall(r"[A-Z_][A-Z0-9_]*|\d+", raw or ""):
        n = int(tok) if tok.isdigit() else define(tok)
        if n is not None:
            out.append(n)
    return out


# these add the whole public band (MIN_FREQ..MAX_FREQ, step 2) to their list in Initialize()
PUBLIC_BAND = ("/obj/machinery/telecomms/bus/preset_four", "/obj/machinery/telecomms/receiver/preset_right", "/obj/machinery/telecomms/server/presets/common")
machines = []
for t in sorted(db.types):
    if not t.startswith("/obj/machinery/telecomms/"):
        continue
    kind = t.split("/")[4]
    if kind not in KINDS:
        continue
    S = lambda k: db.string(db.var(t, k) or "") or ""
    fl = freqs(db.var(t, "freq_listening"))
    if t.startswith(PUBLIC_BAND):
        fl += [f for f in range(define("MIN_FREQ"), define("MAX_FREQ") + 1, 2) if f not in fl]   # their Initialize() loop
    machines.append({"type": t, "kind": kind, "id": S("id") or kind, "network": S("network") or "NULL",
                     "autolinkers": re.findall(r'"([^"]+)"', db.var(t, "autolinkers") or ""),
                     "freq": fl,
                     "longRange": kind in ("hub", "relay") or (db.var(t, "long_range_link") or "").strip() in ("1", "TRUE")})
# STARFORGE's channels (JobData departments) and the BM frequency each rides on
CHANNELS = {"Общий": "FREQ_COMMON", "Командование": "FREQ_COMMAND", "Инженерия": "FREQ_ENGINEERING", "Медицина": "FREQ_MEDICAL",
            "Наука": "FREQ_SCIENCE", "Безопасность": "FREQ_SECURITY", "Снабжение": "FREQ_SUPPLY", "Сервис": "FREQ_SERVICE",
            "command": "FREQ_COMMAND", "engineering": "FREQ_ENGINEERING", "medical": "FREQ_MEDICAL", "science": "FREQ_SCIENCE",
            "security": "FREQ_SECURITY", "supply": "FREQ_SUPPLY", "cargo": "FREQ_SUPPLY", "service": "FREQ_SERVICE", "common": "FREQ_COMMON"}
channels = [{"name": k, "freq": define(v)} for k, v in CHANNELS.items() if define(v)]
os.makedirs(os.path.join(RES, "Data"), exist_ok=True)
with open(os.path.join(RES, "Data", "telecomms.json"), "w", encoding="utf-8") as f:
    json.dump({"machines": machines, "channels": channels}, f, ensure_ascii=False, indent=1)
print("telecomms machine types", len(machines), "channels", len(channels), {k: sum(1 for m in machines if m["kind"] == k) for k in KINDS})
