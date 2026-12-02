#!/usr/bin/env python3
"""
Every weapon sits in the fist the right way round.

weapon_grip_check proves each weapon POINTS along the arm. This proves which way it is
TURNED about that line: the table in ItemModel.cs (WeaponGrips) says, per weapon, a blade
axis and a flat, and PlayerArm puts cross(blade, flat) underneath a forward arm. For a
weapon with a head on one side -- the axe, the scythe, the sabre's curve -- that side has
to be the head's, or the weapon is carried upside down. Measured off the model's own
vertices: how far the outer half of the weapon reaches on each side of the blade line.

    python3 weapon_roll_check.py
"""
import math
import re
import sys

import weapon_grip_check as g

ONE_SIDED = 1.3       # how much further the outer half reaches on one side than the other before it has a head


def dot(a, b):
    return sum(x * y for x, y in zip(a, b))


def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def norm(a):
    n = math.sqrt(dot(a, a)) or 1.0
    return tuple(x / n for x in a)


def table():
    """{item name: (blade, flat)} out of WeaponGrips."""
    src = (g.ASSETS / "_Game/Presentation/ItemModel.cs").read_text()
    named = {"Up": (0, 1, 0), "Front": (0, 0, 1), "Back": (0, 0, -1), "Vector3.zero": (0, 0, 0)}

    def vec(s):
        s = s.strip()
        if s in named:
            return named[s]
        m = re.match(r"new Vector3\(([-\d.]+)f, ([-\d.]+)f, ([-\d.]+)f\)", s)
        return tuple(float(m.group(i)) for i in (1, 2, 3))

    out = {}
    for m in re.finditer(r"ItemId\.(\w+) => new Grip\((.+?), (Up|Front|Back|Vector3\.zero)\),", src):
        out[m.group(1)] = (norm(vec(m.group(2))), vec(m.group(3)))
    return out


def main():
    print("weapon_roll_check: heads under a forward arm")
    grips = table()
    problems, notes = [], []
    paths = g.asset_paths()
    text = (g.ASSETS / g.FIGHTERS[0]).read_text()
    for _root, guid in g.socket_children(g.documents(text)):
        prefab = paths.get(guid)
        if prefab is None:
            continue
        name = g.AS_ITEM.get(prefab.stem, prefab.stem)
        if name not in grips:
            problems.append(f"{name}: no row in WeaponGrips -- its turn is left to a measurement with no sign")
            continue
        blade, flat = grips[name]
        pts = g.vertices(paths[g.mesh_of(prefab)])
        reach = max(dot(p, blade) for p in pts)
        outer = [p for p in pts if dot(p, blade) >= reach * 0.5]
        if dot(flat, flat) < 1e-9:
            notes.append(f"{name:12s} round: its roll is the clip's")
            continue
        down = norm(cross(blade, flat))
        under = max(dot(p, down) for p in outer)
        over = max(-dot(p, down) for p in outer)
        if max(under, over) < ONE_SIDED * min(under, over):
            notes.append(f"{name:12s} reaches {under * 1000:.0f} / {over * 1000:.0f} mm either side: "
                         "the same either way round")
        elif under > over:
            notes.append(f"{name:12s} head under a forward arm ({under * 1000:.0f} mm below, {over * 1000:.0f} above)")
        else:
            problems.append(f"{name}: its head reaches {over * 1000:.0f} mm ABOVE a forward arm and "
                            f"{under * 1000:.0f} below -- carried upside down; flip the flat in WeaponGrips")
    for n in notes:
        print("  note: " + n)
    for p in problems:
        print("  " + p)
    print(f"weapon_roll_check: {len(problems)} problem(s)")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
