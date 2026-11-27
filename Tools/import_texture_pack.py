"""Prepare an external STARFORGE texture pack from a manifest and a ZIP of PNGs.

Usage: python Tools/import_texture_pack.py source.zip bindings.json output/TexturePack
Requires Pillow. See HANDOFF.md for the binding formats.
"""
import argparse
from collections import Counter
from io import BytesIO
import json
from pathlib import Path
from tempfile import TemporaryDirectory
from zipfile import ZipFile

from PIL import Image

ITEM_KINDS = {"icon", "worn", "left", "right", "left_on", "right_on"}
KINDS = ITEM_KINDS | {"part", "preview"}
MAX_ENTRY_BYTES = 1024 * 1024


def read_png(archive, counts, name, size):
    if not isinstance(name, str) or not name.lower().endswith(".png") or counts[name] != 1:
        raise ValueError(f"source must identify exactly one PNG member: {name!r}")
    member = archive.getinfo(name)
    if member.file_size > MAX_ENTRY_BYTES:
        raise ValueError(f"PNG exceeds 1 MiB: {name}")
    with Image.open(BytesIO(archive.read(member)), formats=["PNG"]) as image:
        if image.size != size or getattr(image, "n_frames", 1) != 1:
            raise ValueError(f"{name}: expected one {size[0]}×{size[1]} image, got {image.size}")
        return image.convert("RGBA")


def import_pack(source, bindings, output):
    if output.exists():
        raise FileExistsError(f"output already exists: {output}")
    if bindings.stat().st_size > MAX_ENTRY_BYTES:
        raise ValueError("binding file exceeds 1 MiB")
    data = json.loads(bindings.read_text(encoding="utf-8-sig"))
    if not isinstance(data, dict) or data.get("version") != 1:
        raise ValueError("expected a version 1 binding manifest")
    entries = data.get("entries")
    if not isinstance(entries, list) or not 0 < len(entries) <= 4096:
        raise ValueError("expected between 1 and 4096 binding entries")

    output.parent.mkdir(parents=True, exist_ok=True)
    with ZipFile(source) as archive, TemporaryDirectory(dir=output.parent, prefix=".texture-pack-") as temporary:
        counts = Counter(archive.namelist())
        staged = Path(temporary) / "pack"
        staged.mkdir()
        manifest = {"version": 1, "entries": []}
        seen = set()
        for index, entry in enumerate(entries, 1):
            if not isinstance(entry, dict):
                raise ValueError(f"entry {index}: expected an object")
            kind, key, files = entry.get("kind"), entry.get("id"), entry.get("files")
            if not isinstance(kind, str) or kind not in KINDS or not isinstance(key, str) or not key or len(key) > 256:
                raise ValueError(f"entry {index}: invalid kind or id")
            if kind in ITEM_KINDS and not key.startswith("/obj/item/"):
                raise ValueError(f"entry {index}: expected a STARFORGE item type ID")
            if (kind, key) in seen:
                raise ValueError(f"entry {index}: duplicate binding for {kind}/{key}")
            seen.add((kind, key))
            if not isinstance(files, list) or len(files) not in ((1,) if kind == "icon" else (1, 4)):
                raise ValueError(f"entry {index}: expected one PNG, or four for a directional strip")

            if len(files) == 1:
                image = read_png(archive, counts, files[0], (32 if kind == "icon" else 128, 32))
            else:
                image = Image.new("RGBA", (128, 32))
                for direction, name in enumerate(files):
                    image.paste(read_png(archive, counts, name, (32, 32)), (direction * 32, 0))
            filename = f"{index:04d}.png"
            image.save(staged / filename)
            manifest["entries"].append({"kind": kind, "id": key, "file": filename})

        (staged / "texture-pack.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + chr(10), encoding="utf-8")
        staged.rename(output)
    return len(entries)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("bindings", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    try:
        print(f"Prepared {import_pack(args.source, args.bindings, args.output)} texture bindings.")
    except (OSError, TypeError, ValueError) as error:
        parser.exit(1, f"{error}" + chr(10))


if __name__ == "__main__":
    main()
