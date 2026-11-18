"""BM dream vocabulary (code/modules/flufftext/Dreaming.dm) into Resources/Data/dreams.json.

Usage: python -E Tools/import_dreams.py <BlueMoon root> <Unity Resources dir>
strings/dreamstrings.txt and strings/names/{adjectives,verbs,ing_verbs,adverbs}.txt (BlueMoon's are Russian), the words a
sleeper's dream is put together from (StationSim.Dreams). Lines with adult words are left out.
"""
import json, os, re, sys

ROOT, RES = sys.argv[1], sys.argv[2]
ADULT = re.compile(r"(секс|эрот|порн|оргазм|похот|пенис|вагин|минет|трах|шлюх|фетиш|голая|голый|обнаж|интим|возбужд|кончи|сосок|соски|лобок)", re.I)


def lines(rel):
    p = os.path.join(ROOT, rel)
    out = []
    for raw in open(p, encoding="utf-8", errors="replace"):
        s = raw.strip()
        if s and not s.startswith("#") and not ADULT.search(s):
            out.append(s)
    return out


data = {"strings": lines("strings/dreamstrings.txt"), "adjectives": lines("strings/names/adjectives.txt"),
        "verbs": lines("strings/names/verbs.txt"), "ingVerbs": lines("strings/names/ing_verbs.txt"),
        "adverbs": lines("strings/names/adverbs.txt")}
os.makedirs(os.path.join(RES, "Data"), exist_ok=True)
with open(os.path.join(RES, "Data", "dreams.json"), "w", encoding="utf-8") as f:
    json.dump(data, f, ensure_ascii=False, separators=(",", ":"))
print("dreams:", {k: len(v) for k, v in data.items()})
