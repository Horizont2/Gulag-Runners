#!/usr/bin/env python3
"""Reads the cosmetic catalogue (Shop/Cosmetics.asset) for the scripts that draw or check it."""
import os
import re

HERE = os.path.dirname(os.path.abspath(__file__))
ASSET = os.path.join(HERE, "..", "..", "Gulag runners", "Assets", "_Game", "Shop", "Cosmetics.asset")

SLOTS = ["Runner", "Weapon", "Knockout", "Plate", "Lock", "Pose"]
PLATE_PARTS = ["Banner", "Frame", "Title", "Ink", "Badge"]
LOCK_PARTS = ["Plate", "Bezel", "Keys", "Bolts", "Glow"]


def _field(block, key, default=""):
    m = re.search(r"\n    %s: ?(.*)" % key, block)
    return m.group(1).strip() if m and m.group(1).strip() != "" else default


def rows(path=ASSET):
    """Every item as a dict, in catalogue order."""
    text = open(path, encoding="utf-8").read()
    out = []
    for block in re.split(r"\n  - id: ", text)[1:]:
        iid = block.split("\n")[0].strip()
        tint = None
        m = re.search(r"\n    tint: \{r: ([\d.e-]+), g: ([\d.e-]+), b: ([\d.e-]+), a: ([\d.e-]+)\}", block)
        if m and float(m.group(4)) > 0.001:
            tint = (float(m.group(1)), float(m.group(2)), float(m.group(3)))
        slot = SLOTS[int(_field(block, "slot", "0"))]
        out.append(dict(
            id=iid, shown=_field(block, "shown"), slot=slot, tier=int(_field(block, "tier", "0")),
            default=_field(block, "isDefault", "0") == "1", earned=_field(block, "earned", "0") == "1",
            applies=_field(block, "applies"), tint=tint,
            plate=PLATE_PARTS[int(_field(block, "platePart", "0"))] if slot == "Plate" else "",
            lock=LOCK_PARTS[int(_field(block, "part", "0"))] if slot == "Lock" else ""))
    return out


def all_items(path=ASSET):
    """(id, slot, plate part, tint, shown) for the art."""
    return [(r["id"], r["slot"], r["plate"], r["tint"], r["shown"]) for r in rows(path)]
