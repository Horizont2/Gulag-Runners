#!/usr/bin/env python3
"""A spawn point a little inside the floor is nudged out. A bad bake is NOT a trampoline.

PlayerMotor.TryLiftClear exists for a spawn marker placed a few centimetres inside its own
slab: the body is lifted onto it and the round starts. It used to pick the HIGHEST box the
body overlapped, and in Arena_Nordic that was a MeshCollider on a piece of scenery whose
bounds crossed the arena -- so both fighters began 21 m up, the cameras went with them, and
the whole thing read as the netcode dropping the match rather than the bake being wrong.

The box is gone. The lift is still the part that has to be safe, so this mirrors it and asks
the two questions that matter: does it still rescue the small case, and does it refuse the
large one.

    python3 spawn_lift_check.py
"""
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

from sim_motor_mirror import C, ONE                             # noqa: E402

MOTOR = os.path.join(HERE, "..", "..", "Gulag runners", "Assets", "_Game", "Sim", "Core",
                     "PlayerMotor.cs")

ok = True


def check(name, passed, detail=""):
    global ok
    ok &= bool(passed)
    print("  %s  %s%s" % ("PASS" if passed else "FAIL", name, ("  " + detail) if detail else ""))


def lift(y, boxes):
    """TryLiftClear, mirrored. `boxes` are (x0, y0, x1, y1) in metres; the body is at x 0.

    Returns the y the body ends up at. Lowest top that frees the body, within a step of
    standing height, and the body left where it is when nothing qualifies.
    """
    half, h, step = C["W"] / 2 / ONE, C["H"] / ONE, C["STEP"] / ONE

    def overlaps(b, lo, hi):
        return b[0] < half and b[2] > -half and b[1] < hi and b[3] > lo

    here = [b for b in boxes if overlaps(b, y, y + h)]
    if not here:
        return y

    reach = y + h + step
    for top in sorted({b[3] for b in here}):
        if top > reach:
            break
        if not any(overlaps(b, top, top + h) for b in boxes):
            return top
    return y


def main():
    print("spawn_lift_check: a nudge out of the floor, never a launch")

    floor = (-20.0, -1.0, 20.0, 0.0)

    # The case it is for: the marker sits 6 cm inside its own slab.
    out = lift(-0.06, [floor])
    check("a spawn 6 cm inside the floor is lifted onto it", abs(out - 0.0) < 0.01,
          "it ended at y %+.2f" % out)

    # The case that broke the game: one box across the whole arena, 21 m of it.
    runaway = (-27.33, -1.65, 25.91, 21.72)
    out = lift(0.0, [runaway])
    check("a spawn inside a 23 m box is NOT lifted out of the top of it", out < 1.0,
          "it ended at y %+.2f" % out)

    # A floor and a wall at once: the floor is the way out, not the taller thing.
    wall = (0.4, -1.0, 1.4, 6.0)
    out = lift(-0.06, [floor, wall])
    check("a body in a floor beside a wall climbs out onto the floor", abs(out) < 0.01,
          "it ended at y %+.2f" % out)

    # A thin lid just above the floor IS a way out: standing on it is 46 cm up, which is
    # inside the cap and a sane answer. A thick one is not, and then the body stays put.
    out = lift(-0.06, [floor, (-20.0, 0.2, 20.0, 0.4)])
    check("a body under a thin slab climbs onto the slab", abs(out - 0.4) < 0.01,
          "it ended at y %+.2f" % out)

    out = lift(-0.06, [floor, (-20.0, 0.2, 20.0, 3.0)])
    check("a body under a slab too thick to climb is left where it is", out < -0.05,
          "it ended at y %+.2f, so it was pushed somewhere nobody chose" % out)

    # And the C# still has the cap this mirrors.
    src = open(MOTOR, encoding="utf-8").read()
    start = src.find("public static bool TryLiftClear")
    body = src[start:src.find("\n        public ", start + 1)] if start >= 0 else ""
    check("PlayerMotor.TryLiftClear caps the lift", "StepUpHeight" in body and "reach" in body,
          "" if "reach" in body else "no cap left in the C#: a bad box can launch a fighter again")
    check("PlayerMotor.TryLiftClear takes the LOWEST top",
          re.search(r"solid\.MaxY < lowest", body) is not None,
          "" if "lowest" in body else "it is back to the highest overlapping box")

    print("spawn_lift_check: the body is %.2f m tall and may be lifted %.2f m at most"
          % (C["H"] / ONE, (C["H"] + C["STEP"]) / ONE))
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
