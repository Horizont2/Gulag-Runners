"""Do two devices actually agree on the arena they are about to fight in?

Lockstep agrees on INPUT and nothing else. Both phones step the same ticks from the same
seed, and everything either of them collides with comes from the world IT baked out of ITS
OWN scene. Nothing in the handshake compared the two, and nothing in the running checksum
does either: NetMatch.Hash folds the fighters' positions and health, not the ground under
them. So two devices in different arenas pair happily and agree tick by tick while one
fighter stands on a floor the other has not got.

From the outside that is "after connecting, players fall through the ground, or can just
fly" -- which is the report this check was written for. It does not prove that is what
happened; it closes the hole that would let it happen silently.

What it measures:

  the arenas are telling apart      -- FAILS when two produce the same fingerprint
      The whole mechanism is one number per arena. If two of the pool's maps fold to the
      same one, the handshake would wave a mismatched pair straight through, and this
      would be worse than no check at all because it would look like one.

  the welcome carries it            -- FAILS when the packet or the comparison is gone
      The host writes its fingerprint into the welcome and the guest refuses a host whose
      number differs. Both halves are read out of LanLink.cs, because a check that only
      measured the arenas would go on passing after somebody deleted the comparison.

The fingerprint here is a MIRROR of SimWorld.Fingerprint: same FNV fold, same order, same
raw fixed point. If the two drift apart this check is measuring something the game does
not do, so the fold is written out here in full rather than imported from anywhere.

Run: python3 net_agreement_check.py
"""

import os
import re
import sys

import arena_demo_geometry as G

HERE = os.path.dirname(os.path.abspath(__file__))
SCENES = os.path.join(HERE, "..", "..", "Gulag runners", "Assets", "Scenes")
LANLINK = os.path.join(HERE, "..", "..", "Gulag runners", "Assets",
                       "_Game", "Net", "LanLink.cs")
NETMATCH = os.path.join(HERE, "..", "..", "Gulag runners", "Assets",
                        "_Game", "Net", "NetMatch.cs")
RELAY = os.path.join(HERE, "..", "..", "Gulag runners", "Assets",
                     "_Game", "Net", "RelayTransport.cs")
SIMWORLD = os.path.join(HERE, "..", "..", "Gulag runners", "Assets",
                        "_Game", "Sim", "World", "SimWorld.cs")

# The arenas a match can be dealt into, from the MAP POOL rather than from a list kept
# here. A list kept here is a list that stops covering the game: this one was written when
# there were four arenas and went on passing with six, so neither the sawmill nor the
# pirate town was ever compared against the others -- and the whole point of the check is
# that no two maps in the pool may fold to the same number.
ARENAS = [name[:-6] if name.endswith(".unity") else name
          for name in G.arena_scenes()]

ONE = 65536          # Q16.16, the simulation's fixed point


def fold(h, value):
    value = int(value) & 0xFFFFFFFF
    h = ((h ^ (value & 0xFFFF)) * 16777619) & 0xFFFFFFFF
    return ((h ^ ((value >> 16) & 0xFFFF)) * 16777619) & 0xFFFFFFFF


def raw(x):
    return int(round(float(x) * ONE)) & 0xFFFFFFFF


def fingerprint(baked):
    """SimWorld.Fingerprint, mirrored."""
    h = 2166136261
    for key in ("solid", "oneway", "ladder"):
        boxes = baked[key]
        h = fold(h, len(boxes))
        for box in boxes:
            for edge in box:
                h = fold(h, raw(edge))
    for key in ("solidz", "onewayz", "ladderz"):
        spans = baked.get(key, ())
        h = fold(h, len(spans))
        for lo, hi in spans:
            h = fold(h, lo)
            h = fold(h, hi)
    for key in ("chest", "gate"):
        h = fold(h, len(baked.get(key, ())))
    return h


def snaps_only_when_behind(problems):
    """Two ticks in one frame is jitter, not a catch-up.

    NetMatch snapped the presentation -- camera look-ahead and smoothing reset, the opening
    held -- on every frame that ran two ticks. At sixty ticks a second that is any frame
    over 17 ms, so the camera was being yanked several times a second, worst in the editor.
    """
    body = re.sub(r"^\s*//.*$", "", open(NETMATCH, encoding="utf-8", errors="ignore").read(),
                  flags=re.M)
    for line in body.splitlines():
        if "SnapToNow()" in line and "ran ==" in line and "fellBehind" not in line:
            problems.append(
                "NetMatch.cs: `%s` snaps the camera on ordinary frame jitter. Snap only when "
                "the frame arrived a whole catch-up limit behind." % line.strip())


def nothing_waits_a_frame(problems):
    """An input leaves the machine the frame it is made, and is looked for twice.

    Unity Transport's EndSend only queues; the packet goes at the next ScheduleUpdate,
    which was the next frame's Pump -- a whole frame added to every input and every pong,
    both ways. And a tick whose remote input had arrived just after this frame's Pump froze
    the frame for it. Each fix is one line a tidy-up could take out.
    """
    relay = open(RELAY, encoding="utf-8", errors="ignore").read()
    link = open(LANLINK, encoding="utf-8", errors="ignore").read()
    net = re.sub(r"^\s*//.*$", "", open(NETMATCH, encoding="utf-8", errors="ignore").read(),
                 flags=re.M)
    if "ScheduleFlushSend" not in relay:
        problems.append("RelayTransport.cs: nothing calls ScheduleFlushSend, so every packet "
                        "waits for the next frame's Pump before it leaves the machine.")
    late = re.search(r"void LateUpdate\(\)\s*\{[^}]*Flush\(\)", link)
    if late is None:
        problems.append("LanLink.cs: no LateUpdate flush, so the inputs NetMatch queued this "
                        "frame go out a frame late.")
    if "link.PumpNow()" not in net:
        problems.append("NetMatch.cs: a missing remote input freezes the frame without "
                        "reading the wire again, though it may have arrived since the Pump.")


def never_started(problems, notes):
    """A match that never connected must not quietly become a solo match.

    THIS IS THE ONE THE PLAYERS WERE LIVING WITH. Two patiences meet here: a link that
    carried something and then stopped is an opponent who left, and going on without
    them is deliberate -- their connection is their business. A link that never carried
    anything is not that. It is a match that never started, and playing it out alone
    means a full round against a fighter that cannot move, scored as a win, with
    nothing on screen ever saying the connection failed. From inside, the connection
    does not break loudly; it quietly becomes a solo match.

    Two things have to hold, and each is one line somebody could delete as a tidy-up:

      the transport reports a REAL connection. `_open && _peer.IsCreated` is true on
      the guest the instant Connect() is called -- before the relay has linked it to
      anything -- so the two ends disagreed about the same question. The driver's
      Connect event is what makes it an answer.

      NetMatch tells the two silences apart, and gives up on the first.
    """
    for path, what in ((RELAY, "RelayTransport.cs"), (NETMATCH, "NetMatch.cs")):
        if not os.path.exists(path):
            problems.append(f"{what} is gone; the connection cannot be checked.")
            return

    relay = open(RELAY, encoding="utf-8", errors="ignore").read()
    body = re.sub(r"^\s*///.*$", "", relay, flags=re.M)
    ready = re.search(r"public bool Ready =>([^;]*);", body)
    if ready is None:
        problems.append("RelayTransport.cs: no Ready, so nothing says whether the relay "
                        "is carrying anything.")
    elif "_linked" not in ready.group(1):
        problems.append(
            "RelayTransport.cs: Ready is `%s`, which on the GUEST is true the instant "
            "Connect() is called -- before the relay has linked it to anything. LanLink "
            "takes it as the wire being up and NetMatch starts the clock on it, so the "
            "match begins on a relay carrying nothing: a countdown, an arena, and an "
            "opponent who never moves. Read the driver's Connect event instead."
            % ready.group(1).strip())
    elif "NetworkEvent.Type.Connect" not in body or "_linked = true" not in body:
        problems.append(
            "RelayTransport.cs: Ready reads _linked but nothing sets it from the driver's "
            "Connect event, so it can never become true.")

    net = re.sub(r"^\s*///.*$", "", open(NETMATCH, encoding="utf-8", errors="ignore").read(),
                 flags=re.M)
    net = re.sub(r"^\s*//.*$", "", net, flags=re.M)
    if "_everHeard" not in net:
        problems.append("NetMatch.cs: nothing remembers whether this link ever carried "
                        "an input, so a match that never started cannot be told from an "
                        "opponent who left.")
        return
    gave_up = re.search(r"if \(_silent >= patience\)([\s\S]{0,400}?)\n\s{20}\}", net)
    window = gave_up.group(1) if gave_up else net
    if "_everHeard" not in window:
        problems.append(
            "NetMatch.cs: the silence that ends a match does not ask whether the link "
            "ever carried anything, so a relay that never connected is played out as a "
            "solo match and scored as a win. Before first contact the ending is 'there "
            "was no match', not 'they left'.")
    else:
        notes.append("  note: a link that never carried an input ends the match rather "
                     "than playing it out alone")


def main():
    problems, notes = [], []

    # ---- one number per arena, and no two the same
    seen = {}
    for name in ARENAS:
        path = os.path.join(SCENES, name + ".unity")
        if not os.path.exists(path):
            problems.append(f"{name}: no such scene to fingerprint")
            continue
        try:
            baked = G.bake(scene=G.Scene(path))
        except SystemExit as stop:
            # arena_demo_geometry quits rather than returns on a scene it cannot read.
            problems.append(f"{name}: the baker refused it -- {stop}")
            continue

        mark = fingerprint(baked)
        notes.append(f"  note: {name}: {len(baked['solid'])} solid(s), "
                     f"{len(baked['ladder'])} ladder(s) -> {mark:08X}")

        if mark in seen:
            problems.append(
                f"{name} and {seen[mark]} fold to the same fingerprint {mark:08X}, so the "
                f"handshake cannot tell them apart and would let a mismatched pair "
                f"connect. That is worse than no check, because it looks like one.")
        seen[mark] = name

    never_started(problems, notes)
    snaps_only_when_behind(problems)
    nothing_waits_a_frame(problems)

    # ---- and the handshake actually uses it
    if not os.path.exists(LANLINK):
        problems.append("LanLink.cs is gone; there is no handshake to check.")
    else:
        source = open(LANLINK, encoding="utf-8").read()

        if "WorldFingerprint" not in source:
            problems.append(
                "LanLink has no WorldFingerprint, so the welcome carries only the seed "
                "and two devices in different arenas pair without a word.")
        else:
            welcome = re.search(r"void Welcome\(\)(?:.|\n)*?\n        \}", source)
            if welcome is None or "WorldFingerprint" not in welcome.group(0):
                problems.append(
                    "LanLink.Welcome no longer writes the arena fingerprint, so the guest "
                    "has nothing to compare and the check is dead while still present.")

            if "theirs != WorldFingerprint" not in source:
                problems.append(
                    "LanLink no longer compares the host's fingerprint with its own, so a "
                    "device in another arena is let in again.")

    if not os.path.exists(SIMWORLD):
        problems.append("SimWorld.cs is gone.")
    elif "public uint Fingerprint()" not in open(SIMWORLD, encoding="utf-8").read():
        problems.append(
            "SimWorld.Fingerprint is gone, so there is no number for the link to send.")

    for line in notes:
        print(line)
    for line in problems:
        print(f"  {line}")
    print(f"net_agreement_check: {len(problems)} problem(s) across "
          f"{len(seen)} arena(s)")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
