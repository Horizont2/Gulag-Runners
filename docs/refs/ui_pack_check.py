#!/usr/bin/env python3
"""
A UI pack has everything its screen asks for.

The installer looks sprites and colours up by KEY, and a key the pack does not have is not an
error anywhere -- it is an Image with no sprite, a white square on a phone. So every key the
builder and the screen code ask for, including the ones made at runtime (a rank's emblem, a
badge's icon, every banner and frame in the catalogue), is checked against pack.json here, and
every sprite's 9-slice border has to fit inside the sprite.

    python3 ui_pack_check.py
"""
import json
import os
import re
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.join(HERE, "..", "..")
GAME = os.path.join(ROOT, "Gulag runners", "Assets", "_Game")
PACKS = {
    "TrophyRoad": [
        os.path.join(GAME, "Editor", "TrophyRoadBuilder.cs"),
        os.path.join(GAME, "Menu", "Road", "TrophyRoadScreen.cs"),
        os.path.join(GAME, "Menu", "Road", "RewardArt.cs"),
        os.path.join(GAME, "Menu", "Road", "NameplateView.cs"),
    ],
}
RANKS = ["bronze", "silver", "gold", "platinum", "diamond", "master", "grandmaster", "champion"]

problems = []


def catalogue():
    text = open(os.path.join(GAME, "Shop", "Cosmetics.asset"), encoding="utf-8").read()
    items = []
    for block in re.split(r"\n  - id: ", text)[1:]:
        lines = block.split("\n")
        item = {"id": lines[0].strip()}
        for ln in lines[1:]:
            m = re.match(r"    (\w+): ?(.*)$", ln)
            if m:
                item[m.group(1)] = m.group(2).strip()
        items.append(item)
    return items


def asked(sources):
    keys, colours = set(), set()
    for path in sources:
        src = open(path, encoding="utf-8").read()
        src = re.sub(r"^\s*//.*$", "", src, flags=re.M)      # a key named in a comment is not asked for
        keys |= set(re.findall(r'\bS\("([\w.\-]+)"\)', src))
        keys |= set(re.findall(r'\.Get\("([\w.\-]+)"\)', src))
        keys |= {k for k in re.findall(r'"((?:dot|icon|rank|plate|glyph|btn|card|tile)\.[\w.\-]+)"', src)}
        colours |= set(re.findall(r'\bC\("(\w+)"\)', src))
        colours |= set(re.findall(r'Colour\("(\w+)"', src))
    return keys, colours


def main():
    print("ui_pack_check: every pack has what its screen asks for")
    items = catalogue()
    for name, sources in PACKS.items():
        folder = os.path.join(ROOT, "UI Packs", name)
        manifest = os.path.join(folder, "pack.json")
        if not os.path.exists(manifest):
            problems.append(f"{name}: no pack.json -- run docs/refs/build_ui_pack.py")
            continue
        pack = json.load(open(manifest))
        have = {s["key"]: s for s in pack["sprites"]}
        tones = {c["key"] for c in pack.get("colors", [])}

        keys, colours = asked(sources)
        keys |= {"rank." + r for r in RANKS}
        for it in items:
            if it.get("slot") != "3":
                continue
            part = it.get("platePart", "0")
            if part in ("0", "1"):
                keys.add(it.get("applies") or it["id"])
            if part == "4" and it.get("isDefault") != "1":
                keys.add("icon." + it["id"].rsplit(".", 1)[-1])
        keys = {k for k in keys if not k.endswith(".")}

        for k in sorted(keys - set(have)):
            problems.append(f"{name}: asks for sprite '{k}' and the pack has none -- a white square")
        for c in sorted(colours - tones):
            problems.append(f"{name}: asks for colour '{c}' and the pack has none")

        for key, s in have.items():
            path = os.path.join(folder, s["file"])
            if not os.path.exists(path):
                problems.append(f"{name}: {s['file']} is listed and missing")
                continue
            w, h = Image.open(path).size
            b = s.get("border") or [0, 0, 0, 0]
            if len(b) != 4 or b[0] + b[2] >= w or b[1] + b[3] >= h:
                problems.append(f"{name}: '{key}' is {w}x{h} with a 9-slice border {b} that does not fit")
        for f in pack.get("fonts", []):
            if not os.path.exists(os.path.join(folder, f["file"])):
                problems.append(f"{name}: font {f['file']} is listed and missing")
        print(f"  note: {name}: {len(have)} sprites, {len(keys)} asked for, {len(pack.get('fonts', []))} fonts")

    for p in problems:
        print("  " + p)
    print(f"ui_pack_check: {len(problems)} problem(s)")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
