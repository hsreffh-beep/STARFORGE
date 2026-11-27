"""Inspect DMI sources and extract PNGs from artwork available for use in your project."""

import argparse
import json
from pathlib import Path
import re

from PIL import Image

import dmi


def render_state(source, width, height, state, frame, direction):
    if not 0 <= frame < state["frames"]:
        raise ValueError(f"frame must be in 0..{state['frames'] - 1}")
    first = state["index"] + frame * state["dirs"]
    if direction is not None:
        if not 0 <= direction < state["dirs"]:
            raise ValueError(f"direction must be in 0..{state['dirs'] - 1}")
        return dmi.frame(source, width, height, first + direction)

    # Unity character strips always use south, north, east, west in this order.
    strip = Image.new("RGBA", (width * 4, height))
    for facing in range(4):
        index = facing if facing < state["dirs"] else 0
        strip.paste(dmi.frame(source, width, height, first + index), (facing * width, 0))
    return strip


def scan(root, pattern):
    inventory = {"files": [], "unreadable": []}
    for path in sorted(root.rglob("*.dmi")):
        name = path.relative_to(root).as_posix()
        matches_path = pattern is None or pattern.search(name)
        try:
            icon, width, height, states = dmi.read_meta(str(path))
            icon.close()
        except (OSError, ValueError) as error:
            if matches_path:
                inventory["unreadable"].append({"file": name, "error": str(error)})
            continue

        if not matches_path:
            states = [state for state in states if pattern.search(state["name"])]
        if not states:
            continue
        inventory["files"].append({"file": name, "width": width, "height": height, "states": states})
    return inventory


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    catalog = commands.add_parser("scan", help="Write a metadata inventory as JSON without extracting graphics")
    catalog.add_argument("root", type=Path)
    catalog.add_argument("output", type=Path)
    catalog.add_argument("--match", help="Regular expression matched against file paths and state names")
    extract = commands.add_parser("extract", help="Write a four-direction strip or an individual direction as PNG")
    extract.add_argument("source", type=Path)
    extract.add_argument("state")
    extract.add_argument("output", type=Path)
    extract.add_argument("--frame", type=int, default=0)
    extract.add_argument("--direction", type=int, help="DMI direction index, zero-based. Omit for a south/north/east/west strip.")

    args = parser.parse_args()
    try:
        if args.command == "scan":
            pattern = re.compile(args.match, re.IGNORECASE) if args.match else None
            if not args.root.is_dir():
                raise ValueError(f"not a directory: {args.root}")
            with args.output.open("x", encoding="utf-8") as out:
                json.dump(scan(args.root, pattern), out, ensure_ascii=False, indent=2)
                out.write("\n")
        else:
            source, width, height, states = dmi.read_meta(str(args.source))
            with source:
                state = dmi.find_state(states, args.state)
                image = render_state(source, width, height, state, args.frame, args.direction)
            with args.output.open("xb") as out:
                image.save(out, "PNG")
    except (OSError, ValueError, KeyError, re.error) as error:
        parser.exit(1, f"{error}\n")


if __name__ == "__main__":
    main()
