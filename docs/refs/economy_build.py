#!/usr/bin/env python3
"""
Writes the shop's economy into the game's assets, and can be run again safely:

  * Cosmetics.asset   -- the new items on sale (and the starter pack's own banner);
  * ShopOffers.asset  -- crates, sets and the day's deals;
  * CrystalOffers.asset -- the one-time starter pack;
  * TrophyRoad.asset  -- crates in place of some gold tiers, and where crates are defined.

    python3 economy_build.py && python3 economy_check.py
"""
import os
import re

HERE = os.path.dirname(os.path.abspath(__file__))
SHOP = os.path.join(HERE, "..", "..", "Gulag runners", "Assets", "_Game", "Shop")
META = os.path.join(HERE, "..", "..", "Gulag runners", "Assets", "_Game", "Meta")

SHOP_OFFERS_SCRIPT = "9e4b2c7d1a3f4b6e8c0d2f4a6b8c0e13"   # Meta/ShopOffers.cs
SHOP_OFFERS_ASSET = "b1d3f5a7c9e2468ab0c2d4e6f8a1b3c5"    # Shop/ShopOffers.asset

SLOT = dict(Runner=0, Weapon=1, Knockout=2, Plate=3, Lock=4, Pose=5)
TIER = dict(C=0, R=1, L=2)
PART = dict(Banner=0, Frame=1, Title=2, Ink=3, Badge=4)

# id, shown, slot, tier, plate part, tint, earned (road- or pack-only)
NEW_ITEMS = [
    ("runner.orange", "JUMPSUIT ORANGE", "Runner", "C", 0, (0.92, 0.45, 0.20), 0),
    ("runner.wool", "WOOL GREY", "Runner", "C", 0, (0.55, 0.56, 0.58), 0),
    ("runner.tar", "TAR", "Runner", "R", 0, (0.14, 0.14, 0.16), 0),
    ("runner.nightshift", "NIGHT SHIFT", "Runner", "R", 0, (0.20, 0.26, 0.42), 0),
    ("runner.bone", "BONE WHITE", "Runner", "R", 0, (0.86, 0.83, 0.74), 0),
    ("runner.bloodstone", "BLOODSTONE", "Runner", "L", 0, (0.55, 0.10, 0.12), 0),
    ("weapon.rusted", "RUSTED", "Weapon", "C", 0, (0.62, 0.36, 0.20), 0),
    ("weapon.copper", "COPPERED", "Weapon", "C", 0, (0.80, 0.50, 0.30), 0),
    ("weapon.blued", "BLUED STEEL", "Weapon", "R", 0, (0.32, 0.42, 0.62), 0),
    ("weapon.bloodsteel", "BLOOD STEEL", "Weapon", "L", 0, (0.62, 0.12, 0.14), 0),
    ("plate.banner.stripes", "PRISON STRIPES", "Plate", "C", "Banner", None, 0),
    ("plate.banner.brick", "RED BRICK", "Plate", "R", "Banner", None, 0),
    ("plate.banner.hazard", "HAZARD", "Plate", "R", "Banner", None, 0),
    ("plate.banner.wanted", "MOST WANTED", "Plate", "L", "Banner", None, 0),
    ("plate.banner.firstnight", "FIRST NIGHT", "Plate", "R", "Banner", None, 1),
    ("plate.frame.chain", "CHAIN LINK", "Plate", "C", "Frame", None, 0),
    ("plate.frame.barbed", "BARBED WIRE", "Plate", "R", "Frame", None, 0),
    ("plate.frame.brass", "BRASS PLATE", "Plate", "R", "Frame", None, 0),
    ("plate.title.lifer", "LIFER", "Plate", "C", "Title", None, 0),
    ("plate.title.shank", "SHANK", "Plate", "C", "Title", None, 0),
    ("plate.title.cell7", "CELL 7", "Plate", "C", "Title", None, 0),
    ("plate.title.tunnelrat", "TUNNEL RAT", "Plate", "R", "Title", None, 0),
    ("plate.title.nightowl", "NIGHT OWL", "Plate", "R", "Title", None, 0),
    ("plate.title.shotcaller", "SHOT CALLER", "Plate", "R", "Title", None, 0),
    ("plate.title.ghost", "THE GHOST", "Plate", "L", "Title", None, 0),
    ("plate.title.kingpin", "KINGPIN", "Plate", "L", "Title", None, 0),
    ("plate.ink.sodium", "SODIUM", "Plate", "C", "Ink", (1.00, 0.62, 0.25), 0),
    ("plate.ink.ivory", "IVORY", "Plate", "C", "Ink", (0.95, 0.92, 0.84), 0),
    ("plate.ink.teal", "TEAL", "Plate", "R", "Ink", (0.30, 0.80, 0.78), 0),
    ("plate.ink.neon", "NEON", "Plate", "R", "Ink", (1.00, 0.36, 0.62), 0),
    ("plate.badge.handcuffs", "HANDCUFFS", "Plate", "C", "Badge", None, 0),
    ("plate.badge.sprint", "ON THE RUN", "Plate", "C", "Badge", None, 0),
    ("plate.badge.padlock", "PADLOCK", "Plate", "C", "Badge", None, 0),
    ("plate.badge.prisoner", "BEHIND BARS", "Plate", "R", "Badge", None, 0),
    ("plate.badge.knockout", "SEEING STARS", "Plate", "R", "Badge", None, 0),
    ("runner.khaki", "GUARD KHAKI", "Runner", "C", 0, (0.62, 0.58, 0.40), 0),
    ("runner.hivis", "HI-VIS", "Runner", "C", 0, (0.95, 0.84, 0.16), 0),
    ("runner.teal", "DEEP WATER", "Runner", "R", 0, (0.15, 0.55, 0.56), 0),
    ("runner.violet", "BRUISE", "Runner", "R", 0, (0.45, 0.28, 0.62), 0),
    ("runner.jade", "JADE", "Runner", "L", 0, (0.22, 0.70, 0.45), 0),
    ("weapon.verdigris", "VERDIGRIS", "Weapon", "C", 0, (0.45, 0.75, 0.68), 0),
    ("weapon.charred", "CHARRED", "Weapon", "R", 0, (0.30, 0.28, 0.27), 0),
    ("weapon.jade", "JADE EDGE", "Weapon", "R", 0, (0.55, 0.85, 0.65), 0),
    ("weapon.moonsilver", "MOONSILVER", "Weapon", "L", 0, (0.92, 0.95, 1.00), 0),
    ("knockout.stars", "SEEING STARS", "Knockout", "C", 0, None, 0),
    ("knockout.feathers", "PILLOW FIGHT", "Knockout", "C", 0, None, 0),
    ("knockout.snow", "WHITEOUT", "Knockout", "R", 0, None, 0),
    ("knockout.papers", "WANTED POSTERS", "Knockout", "R", 0, None, 0),
    ("knockout.lightsout", "LIGHTS OUT", "Knockout", "L", 0, None, 0),
    ("knockout.coins", "JACKPOT", "Knockout", "L", 0, None, 0),
    ("pose.armed", "BLADE READY", "Pose", "C", 0, None, 0, dict(applies="Idle Armed")),
    ("pose.warcry", "WAR CRY", "Pose", "R", 0, None, 0, dict(applies="War Cry")),
    ("pose.crouch", "LOW STANCE", "Pose", "R", 0, None, 0, dict(applies="Crouch Idle Armed")),
    ("lock.body.obsidian", "OBSIDIAN", "Lock", "L", 0, None, 0, dict(part=0)),
    ("lock.rim.chain", "CHAIN WRAP", "Lock", "R", 0, None, 0, dict(part=1)),
    ("lock.keys.jade", "JADE KEYS", "Lock", "R", 0, None, 0, dict(part=2)),
    ("lock.bolts.gem", "RUBY STUDS", "Lock", "L", 0, None, 0, dict(part=3)),
    ("lock.glow.gold", "GOLD", "Lock", "L", 0, None, 0, dict(part=4)),
]

# Finishes that shipped as names only. In the arena a finish IS a colour on the blade, so a
# finish with no colour would be bought and never seen.
TINTS = {
    "weapon.bone": (0.93, 0.89, 0.78),
    "weapon.riverstone": (0.55, 0.60, 0.64),
    "weapon.goldleaf": (0.97, 0.78, 0.35),
}

CRATES = [
    # id, shown, art, gold, common, rare, legendary, pity
    ("crate.cell", "CELL CRATE", "icon.crate.cell", 750, 85, 13, 2, 10),
    ("crate.contraband", "CONTRABAND CRATE", "icon.crate.contraband", 1500, 0, 85, 15, 0),
    ("crate.strongbox", "WARDEN'S STRONGBOX", "icon.crate.strongbox", 0, 0, 0, 100, 0),
]

BUNDLES = [
    # id, shown, art, crystals, items
    ("set.yarddog", "YARD DOG", "plate.banner.stripes", 220,
     ["plate.banner.stripes", "plate.frame.chain", "plate.title.lifer", "plate.ink.sodium"]),
    ("set.nightshift", "NIGHT SHIFT", "plate.banner.brick", 450,
     ["runner.nightshift", "weapon.blued", "plate.banner.brick", "plate.badge.prisoner"]),
    ("set.wanted", "MOST WANTED", "plate.banner.wanted", 640,
     ["plate.banner.wanted", "plate.frame.barbed", "plate.title.ghost", "plate.ink.ivory", "plate.badge.handcuffs"]),
    ("set.vault", "THE VAULT", "item.knockout.coins", 840,
     ["knockout.coins", "weapon.goldleaf", "lock.keys.gold", "lock.glow.gold"]),
]

STARTER = dict(productId="gr.starter", crystals=300, gold=3000, price="$2.99", shown="STARTER PACK",
               cosmetics=["plate.banner.firstnight"])

# (trophies, lane, crate id, how many). Each replaces a GOLD reward on that row.
ROAD_CRATES = [
    (300, "free", "crate.cell", 1), (1500, "free", "crate.cell", 1), (1900, "free", "crate.cell", 1),
    (2600, "free", "crate.cell", 1), (3200, "free", "crate.contraband", 1), (4300, "free", "crate.contraband", 1),
    (4400, "free", "crate.contraband", 1), (4700, "free", "crate.strongbox", 1),
    (1200, "premium", "crate.cell", 1), (2200, "premium", "crate.contraband", 1), (3300, "premium", "crate.contraband", 1),
    (3900, "premium", "crate.strongbox", 1), (4600, "premium", "crate.contraband", 2), (4700, "premium", "crate.strongbox", 1),
]

HEADER = """%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!114 &11400000
MonoBehaviour:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_GameObject: {{fileID: 0}}
  m_Enabled: 1
  m_EditorHideFlags: 0
  m_Script: {{fileID: 11500000, guid: {guid}, type: 3}}
  m_Name: {name}
  m_EditorClassIdentifier: Assembly-CSharp::GulagRunners.Meta.{cls}
"""


def write(path, text):
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def meta(path, guid, importer):
    if not os.path.exists(path + ".meta"):
        body = ("fileFormatVersion: 2\nguid: %s\n" % guid) + importer
        write(path + ".meta", body)


def catalogue():
    path = os.path.join(SHOP, "Cosmetics.asset")
    text = open(path, encoding="utf-8").read()
    have = set(re.findall(r"\n  - id: (\S+)", text))
    added = []
    for row in NEW_ITEMS:
        i, shown, slot, tier, part, tint, earned = row[:7]
        extra = row[7] if len(row) > 7 else {}
        if i in have:
            continue
        p = PART[part] if isinstance(part, str) else part
        t = "{r: %g, g: %g, b: %g, a: 1}" % tint if tint else "{r: 1, g: 1, b: 1, a: 0}"
        added.append(f"""  - id: {i}
    shown: {shown}
    slot: {SLOT[slot]}
    tier: {TIER[tier]}
    price: 0
    isDefault: 0
    applies: {extra.get('applies', '')}
    part: {extra.get('part', 0)}
    tint: {t}
    platePart: {p}
    earned: {earned}
""")
    if added:
        text = text.rstrip("\n") + "\n" + "".join(added)
    for i, tint in TINTS.items():
        block = re.search(r"\n  - id: %s\n(?:    .*\n)*" % re.escape(i), text + "\n")
        if not block or "a: 1}" in block.group(0):
            continue
        body = block.group(0)
        t = "    tint: {r: %g, g: %g, b: %g, a: 1}\n" % tint
        new = re.sub(r"    tint: .*\n", t, body) if "    tint:" in body else body.replace("    part: 0\n", "    part: 0\n" + t, 1)
        text = text.replace(body, new, 1)
    write(path, text)
    return len(added)


def shop_offers():
    path = os.path.join(SHOP, "ShopOffers.asset")
    out = HEADER.format(guid=SHOP_OFFERS_SCRIPT, name="ShopOffers", cls="ShopOffers")
    out += "  crates:\n"
    for cid, shown, art, gold, c, r, l, pity in CRATES:
        out += f"""  - id: {cid}
    shown: {shown}
    art: {art}
    gold: {gold}
    common: {c}
    rare: {r}
    legendary: {l}
    pity: {pity}
"""
    out += "  bundles:\n"
    for bid, shown, art, crystals, items in BUNDLES:
        out += f"  - id: {bid}\n    shown: {shown}\n    art: {art}\n    items:\n"
        out += "".join(f"    - {x}\n" for x in items)
        out += f"    crystals: {crystals}\n"
    out += "  dealsPerDay: 6\n  dealDiscount: 20\n  featuredDiscount: 40\n"
    write(path, out)
    meta(path, SHOP_OFFERS_ASSET, "NativeFormatImporter:\n  externalObjects: {}\n  mainObjectFileID: 11400000\n"
                                  "  userData: \n  assetBundleName: \n  assetBundleVariant: \n")
    meta(os.path.join(META, "ShopOffers.cs"), SHOP_OFFERS_SCRIPT,
         "MonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n"
         "  icon: {instanceID: 0}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n")


def crystal_offers():
    path = os.path.join(SHOP, "CrystalOffers.asset")
    text = open(path, encoding="utf-8").read()
    if "productId: " + STARTER["productId"] in text:
        return False
    pack = f"""  - productId: {STARTER['productId']}
    crystals: {STARTER['crystals']}
    bonus: 0
    fallbackPrice: {STARTER['price']}
    ribbon: ONCE ONLY
    art: icon.present
    once: 1
    gold: {STARTER['gold']}
    cosmetics:
""" + "".join(f"    - {c}\n" for c in STARTER["cosmetics"]) + f"    shown: {STARTER['shown']}\n"
    text = text.replace("  gold:\n", pack + "  gold:\n", 1)
    write(path, text)
    return True


def road():
    path = os.path.join(SHOP, "TrophyRoad.asset")
    text = open(path, encoding="utf-8").read()
    blocks = re.split(r"(\n  - trophies: )", text)
    out, changed = [blocks[0]], 0
    for k in range(1, len(blocks), 2):
        sep, body = blocks[k], blocks[k + 1]
        trophies = int(body.split("\n")[0])
        for at, lane, crate, n in ROAD_CRATES:
            if at != trophies:
                continue
            pat = re.compile(r"(    %s:\n      kind: )(\d)(\n      amount: )(\d+)(\n      cosmetic: ?)(\S*)" % lane)
            m = pat.search(body)
            if m and m.group(2) == "0":
                body = body[:m.start()] + f"{m.group(1)}3{m.group(3)}{n}{m.group(5)}{crate}" + body[m.end():]
                changed += 1
            elif not (m and m.group(2) == "3" and m.group(6) == crate):
                raise SystemExit(f"road {trophies} {lane}: expected gold to replace, found kind {m.group(2) if m else '?'}")
        out += [sep, body]
    text = "".join(out)
    ref = "  offers: {fileID: 11400000, guid: %s, type: 2}\n" % SHOP_OFFERS_ASSET
    if "\n  offers:" not in text:
        text = text.rstrip("\n") + "\n" + ref
    write(path, text)
    return changed


def main():
    n = catalogue()
    shop_offers()
    s = crystal_offers()
    r = road()
    print(f"economy_build: {n} new item(s), ShopOffers written, starter pack {'added' if s else 'kept'}, "
          f"{r} road tier(s) turned into crates")


if __name__ == "__main__":
    main()
