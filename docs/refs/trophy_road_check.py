#!/usr/bin/env python3
"""
The trophy road holds together: every reward exists, every road-only item is on it exactly
once, every rank has its tier, and the premium row is worth what it costs.

    python3 trophy_road_check.py
"""
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
GAME = os.path.join(HERE, "..", "..", "Gulag runners", "Assets", "_Game")
ROAD = os.path.join(GAME, "Shop", "TrophyRoad.asset")
CAT = os.path.join(GAME, "Shop", "Cosmetics.asset")
TROPHIES = os.path.join(GAME, "Meta", "Trophies.cs")
ROAD_CS = os.path.join(GAME, "Meta", "TrophyRoad.cs")
OFFERS = os.path.join(GAME, "Shop", "ShopOffers.asset")
PACKS = os.path.join(GAME, "Shop", "CrystalOffers.asset")

PRICES = {0: 800, 1: 1600, 2: 3000}       # Prices.Common / Rare / Legendary
GOLD_PER_CRYSTAL = 10                     # the treasury's 1000 gold for 100 crystals
PLATE = 3

problems, notes = [], []


def catalogue():
    text = open(CAT, encoding="utf-8").read()
    items = {}
    for block in re.split(r"\n  - id: ", text)[1:]:
        lines = block.split("\n")
        item = {"id": lines[0].strip()}
        for ln in lines[1:]:
            m = re.match(r"    (\w+): ?(.*)$", ln)
            if m:
                item[m.group(1)] = m.group(2).strip()
        if item["id"] in items:
            problems.append(f"catalogue: '{item['id']}' is listed twice")
        items[item["id"]] = item
    return items


def crates():
    """Crate id -> what one is worth in gold: its odds against the price of each tier."""
    if not os.path.exists(OFFERS):
        return {}
    text = open(OFFERS, encoding="utf-8").read()
    out = {}
    for block in re.split(r"\n  - id: ", text.split("  bundles:")[0])[1:]:
        cid = block.split("\n")[0].strip()
        odds = [int(re.search(r"    %s: (\d+)" % k, block).group(1)) for k in ("common", "rare", "legendary")]
        total = max(1, sum(odds))
        out[cid] = sum(o * PRICES[i] for i, o in enumerate(odds)) / total
    return out


def pack_items():
    """Cosmetics a paid pack hands over: allowed to be found nowhere on the road."""
    if not os.path.exists(PACKS):
        return set()
    lists = re.findall(r"    cosmetics:\n((?:    - \S+\n)+)", open(PACKS, encoding="utf-8").read())
    return set(re.findall(r"    - (\S+)", "".join(lists)))


def road():
    text = open(ROAD, encoding="utf-8").read()
    price = int(re.search(r"premiumCrystals: (\d+)", text).group(1))
    tiers = []
    for block in re.split(r"\n  - trophies: ", text)[1:]:
        trophies = int(block.split("\n")[0])
        lanes = {}
        for lane in ("free", "premium"):
            m = re.search(r"    %s:\n      kind: (\d)\n      amount: (\d+)\n      cosmetic: ?(\S*)\n"
                          r"      more:( \[\]|\n(?:      - \S+\n?)+)" % lane, block)
            if not m:
                problems.append(f"tier {trophies}: the {lane} reward cannot be read")
                continue
            more = re.findall(r"      - (\S+)", m.group(4))
            lanes[lane] = (int(m.group(1)), int(m.group(2)), m.group(3), more)
        tiers.append((trophies, lanes))
    return price, tiers


def main():
    print("trophy_road_check: the road to Champion holds together")
    items = catalogue()
    price, tiers = road()
    cs = open(TROPHIES, encoding="utf-8").read()
    floors = [int(v.strip().replace("Champion", "5000"))
              for v in re.search(r"Floors = \{([^}]*)\}", cs).group(1).split(",")]
    max_tiers = int(re.search(r"MaxTiers = (\d+)", open(ROAD_CS, encoding="utf-8").read()).group(1))

    marks = [t for t, _ in tiers]
    if marks != sorted(set(marks)):
        problems.append("tiers are not strictly ascending")
    if len(tiers) > max_tiers:
        problems.append(f"{len(tiers)} tiers, and claims are a {max_tiers}-bit mask")
    if marks and marks[-1] != floors[-1]:
        problems.append(f"the road ends at {marks[-1]}, not at Champion ({floors[-1]})")
    for f in floors[1:]:
        if f not in marks:
            problems.append(f"no tier at {f}, where a rank begins -- reaching a rank pays nothing")

    given, gold, value = {}, {"free": 0, "premium": 0}, {"free": 0, "premium": 0}
    crystals = {"free": 0, "premium": 0}
    boxes, boxed = crates(), {"free": 0, "premium": 0}
    for t, lanes in tiers:
        for lane, (kind, amount, cosmetic, more) in lanes.items():
            if kind == 3:
                if cosmetic not in boxes:
                    problems.append(f"tier {t} {lane}: crate '{cosmetic}' is not in ShopOffers")
                    continue
                boxed[lane] += max(1, amount)
                value[lane] += boxes[cosmetic] * max(1, amount)
                continue
            if kind == 2:
                if amount <= 0:
                    problems.append(f"tier {t} {lane}: a crystal reward of {amount}")
                crystals[lane] += amount
                value[lane] += amount * GOLD_PER_CRYSTAL
                continue
            if kind == 0:
                if amount <= 0:
                    problems.append(f"tier {t} {lane}: a gold reward of {amount}")
                gold[lane] += amount
                value[lane] += amount
                continue
            for cid in [cosmetic] + more:
                if cid not in items:
                    problems.append(f"tier {t} {lane}: '{cid}' is not in the catalogue")
                    continue
                if cid in given:
                    problems.append(f"'{cid}' is on the road twice ({given[cid]} and {t} {lane})")
                given[cid] = f"{t} {lane}"
                if items[cid].get("isDefault") == "1":
                    problems.append(f"tier {t} {lane}: '{cid}' is a default everybody owns")
                value[lane] += PRICES[int(items[cid]["tier"])]

    earned = [i for i, it in items.items() if it.get("earned") == "1"]
    packed = pack_items()
    for cid in earned:
        if cid not in given and cid not in packed:
            problems.append(f"'{cid}' is road-only and nowhere on the road -- nobody can get it")
        if items[cid].get("isDefault") == "1":
            problems.append(f"'{cid}' is both road-only and a default")

    for part, name in enumerate(["Banner", "Frame", "Title", "Ink", "Badge"]):
        defaults = [i for i, it in items.items() if it.get("slot") == str(PLATE)
                    and it.get("platePart", "0") == str(part) and it.get("isDefault") == "1"]
        if len(defaults) != 1:
            problems.append(f"the nameplate's {name} has {len(defaults)} default(s), not one")

    if value["premium"] < 2 * price * GOLD_PER_CRYSTAL:
        problems.append(f"the premium row is worth {value['premium']} gold and costs {price} crystals "
                        f"({price * GOLD_PER_CRYSTAL} gold): less than twice that is not worth buying")
    if crystals["premium"] >= price:
        problems.append(f"the premium row pays back {crystals['premium']} crystals of the {price} it "
                        "costs -- it would pay for itself")
    if crystals["free"] > price:
        problems.append(f"the free row gives {crystals['free']} crystals, more than the pass costs -- "
                        "crystals are meant to be rare")

    notes.append(f"{len(tiers)} tiers to {marks[-1] if marks else '-'}, {len(given)} cosmetics "
                 f"({len(earned)} road-only), gold {gold['free']}/{gold['premium']}, crystals "
                 f"{crystals['free']}/{crystals['premium']} (free/premium), crates {boxed['free']}/{boxed['premium']}, "
                 f"pass {price} crystals, "
                 f"premium worth {value['premium']:.0f} gold, free worth {value['free']:.0f}")
    for n in notes:
        print("  note: " + n)
    for p in problems:
        print("  " + p)
    print(f"trophy_road_check: {len(problems)} problem(s)")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
