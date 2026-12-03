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
# Every screen reads one shared UiArt that all the packs fill, so what a screen asks for has to
# be in SOME pack -- Core, mostly. The screens and the code that looks art up at runtime:
SOURCES = [os.path.join(GAME, *p) for p in [
    ("Editor", "UiPackInstaller.cs"), ("Editor", "TrophyRoadBuilder.cs"), ("Editor", "SettingsBuilder.cs"),
    ("Editor", "LoadingBuilder.cs"), ("Editor", "ShopScreenBuilder.cs"), ("Editor", "MainMenuBuilder.cs"),
    ("Editor", "HudSkin.cs"),
    ("Menu", "Road", "TrophyRoadScreen.cs"), ("Menu", "Road", "RewardArt.cs"), ("Menu", "Road", "NameplateView.cs"),
    ("Menu", "Road", "RewardCardView.cs"), ("Menu", "SettingsScreen.cs"), ("Menu", "LoadingScreen.cs"),
    ("Menu", "ShopScreen.cs"), ("Menu", "ShopCardView.cs"), ("Menu", "MainMenuScreen.cs"),
    ("Presentation", "ResultScreen.cs"), ("Menu", "CrateReveal.cs"),
]]
PACK_NAMES = ["Core", "Hud", "Items", "Loading", "Settings", "TrophyRoad", "Shop", "MainMenu"]
ARENAS = ["Arena_Egypt", "Arena_Forest", "Arena_Mine", "Arena_Nordic fortress", "Arena_Pirates", "Arena_Sawmill"]
HUD_KEYS = ["hud/slot/frame", "hud/slot/frame-dashed", "hud/slot/glow", "hud/slot/swap-arrow", "hud/bar/frame",
            "hud/bar/fill", "hud/pip", "hud/button/ring-154", "hud/button/ring-130", "hud/button/ring-101",
            "hud/button/glyph-block", "hud/button/glyph-action", "hud/button/glyph-jump", "hud/joystick/ring",
            "hud/joystick/knob"]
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


def calls(src, name):
    """The string literals anywhere inside the arguments of every call to `name`, so that
    S(on ? "seg.on" : "seg.off") asks for both."""
    out = set()
    for m in re.finditer(r"\b%s\(" % name, src):
        depth, i = 1, m.end()
        while i < len(src) and depth:
            depth += {"(": 1, ")": -1}.get(src[i], 0)
            i += 1
        out |= set(re.findall(r'"([\w.\-/]+)"', src[m.end():i - 1]))
    return out


def asked(sources):
    keys, colours = set(), set()
    for path in sources:
        src = open(path, encoding="utf-8").read()
        src = re.sub(r"^\s*//.*$", "", src, flags=re.M)      # a key named in a comment is not asked for
        keys |= calls(src, "S") | calls(src, "Get")
        keys |= set(re.findall(r'"((?:dot|icon|rank|plate|glyph|btn|card|tile|seg|switch|tag|shade|bg)\.[\w.\-]+)"', src))
        colours |= calls(src, "C") | calls(src, "Colour")
    keys = {k for k in keys if re.match(r"^[a-z]", k) and k not in ("loading.",)}
    colours = {c for c in colours if re.match(r"^[a-z]\w*$", c)}
    return keys, colours


def main():
    print("ui_pack_check: the packs together have everything the screens ask for")
    items = catalogue()
    have, tones, fonts = {}, set(), []
    for name in PACK_NAMES:
        folder = os.path.join(ROOT, "UI Packs", name)
        manifest = os.path.join(folder, "pack.json")
        if not os.path.exists(manifest):
            problems.append(f"{name}: no pack.json -- run docs/refs/build_ui_pack.py")
            continue
        pack = json.load(open(manifest))
        if pack.get("name") != name:
            problems.append(f"{name}: pack.json calls itself '{pack.get('name')}'")
        for s in pack["sprites"]:
            if s["key"] in have:
                problems.append(f"{name}: '{s['key']}' is also in {have[s['key']][0]} -- one would overwrite the other")
            have[s["key"]] = (name, folder, s)
        tones |= {c["key"] for c in pack.get("colors", [])}
        for f in pack.get("fonts", []):
            fonts.append(f["key"])
            if not os.path.exists(os.path.join(folder, f["file"])):
                problems.append(f"{name}: font {f['file']} is listed and missing")
        print(f"  note: {name}: {len(pack['sprites'])} sprites, {len(pack.get('fonts', []))} fonts")

    for f in ("display", "bold", "body"):
        if f not in fonts:
            problems.append(f"no pack carries the '{f}' font")

    keys, colours = asked(SOURCES)
    keys |= {"rank." + r for r in RANKS}
    keys |= {"loading." + a for a in ARENAS}
    keys |= set(HUD_KEYS)
    # Every card shows the thing it sells: a picture of its own for everything that is not a
    # banner, a frame or a badge (those ARE pictures), and the lock's pieces for the arena.
    for it in items:
        slot, part, default = it.get("slot"), it.get("platePart", "0"), it.get("isDefault") == "1"
        if slot in ("0", "1", "2", "4", "5") or (slot == "3" and part in ("2", "3") and not default):
            keys.add("item." + it["id"])
        if slot == "4" and not it["id"].endswith(".none"):
            keys.add(it["id"])
    for it in items:
        if it.get("slot") != "3":
            continue
        part = it.get("platePart", "0")
        if part in ("0", "1"):
            keys.add(it.get("applies") or it["id"])
        if part == "4" and it.get("isDefault") != "1":
            keys.add("icon." + it["id"].rsplit(".", 1)[-1])
    keys = {k for k in keys if not k.endswith(".") and not k.startswith("icon.\"")}

    for k in sorted(keys - set(have)):
        problems.append(f"asks for sprite '{k}' and no pack has it -- a white square")
    for c in sorted(colours - tones):
        problems.append(f"asks for colour '{c}' and no pack has it")

    for key, (name, folder, s) in have.items():
        path = os.path.join(folder, s["file"])
        if not os.path.exists(path):
            problems.append(f"{name}: {s['file']} is listed and missing")
            continue
        w, h = Image.open(path).size
        b = s.get("border") or [0, 0, 0, 0]
        if len(b) != 4 or b[0] + b[2] >= w or b[1] + b[3] >= h:
            problems.append(f"{name}: '{key}' is {w}x{h} with a 9-slice border {b} that does not fit")
    print(f"  note: {len(have)} sprites in all, {len(keys)} asked for, {len(tones)} colours")

    for p in problems:
        print("  " + p)
    print(f"ui_pack_check: {len(problems)} problem(s)")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
