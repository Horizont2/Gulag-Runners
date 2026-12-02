#!/usr/bin/env python3
"""
The economy holds together: what a day pays, what the shop asks, what crates and sets are
worth, and how long the whole wardrobe takes -- with a simulated player opening crates by
the same rules as Commerce.Draw (no duplicates, pity, refund when nothing is left).

    python3 economy_check.py
"""
import os
import random
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
SHOP = os.path.join(HERE, "..", "..", "Gulag runners", "Assets", "_Game", "Shop")
PRICES = {0: 800, 1: 1600, 2: 3000}
DAY = 10 * 10 + 5 * 15 + 25 + 3 * 40          # Purse: 10 matches, half won, first win, three dailies
problems, notes = [], []


def items():
    text = open(os.path.join(SHOP, "Cosmetics.asset"), encoding="utf-8").read()
    out = {}
    for block in re.split(r"\n  - id: ", text)[1:]:
        lines = block.split("\n")
        it = {"id": lines[0].strip()}
        for ln in lines[1:]:
            m = re.match(r"    (\w+): ?(.*)$", ln)
            if m:
                it[m.group(1)] = m.group(2).strip()
        out[it["id"]] = it
    return out


def offers():
    text = open(os.path.join(SHOP, "ShopOffers.asset"), encoding="utf-8").read()
    crate_part, bundle_part = text.split("  bundles:")
    crates = []
    for b in re.split(r"\n  - id: ", crate_part)[1:]:
        g = lambda k: int(re.search(r"    %s: (-?\d+)" % k, b).group(1))
        crates.append(dict(id=b.split("\n")[0].strip(), gold=g("gold"), odds=[g("common"), g("rare"), g("legendary")],
                           pity=g("pity")))
    bundles = []
    for b in re.split(r"\n  - id: ", bundle_part.split("  dealsPerDay")[0])[1:]:
        bundles.append(dict(id=b.split("\n")[0].strip(), items=re.findall(r"    - (\S+)", b),
                            crystals=int(re.search(r"    crystals: (\d+)", b).group(1))))
    deal = int(re.search(r"dealDiscount: (\d+)", text).group(1))
    featured = int(re.search(r"featuredDiscount: (\d+)", text).group(1))
    return crates, bundles, deal, featured


def sellable(it):
    return it.get("isDefault") != "1" and it.get("earned") != "1"


def main_tier(crate):
    c, r, l = crate["odds"]
    return 2 if l >= r and l >= c else 1 if r >= c else 0


def draw(pool, owned, crate, since, rnd):
    """Commerce.Draw: sold only while the main tier has something left; steps down, never up."""
    if not [i for i in pool if pool[i] == main_tier(crate) and i not in owned]:
        return None
    roll = rnd.randrange(max(1, sum(crate["odds"])))
    c, r, l = crate["odds"]
    tier = 2 if roll < l else 1 if roll < l + r else 0
    if tier == 0 and crate["pity"] and since + 1 >= crate["pity"]:
        tier = 1
    for t in range(tier, -1, -1):
        left = [i for i in pool if pool[i] == t and i not in owned]
        if left:
            return rnd.choice(left)
    return None


def main():
    print("economy_check: gold in, gold out, and nothing for power")
    cat = items()
    crates, bundles, deal, featured = offers()
    pool = {i: int(it["tier"]) for i, it in cat.items() if sellable(it)}
    full = sum(PRICES[t] for t in pool.values())
    tiers = [sum(1 for t in pool.values() if t == k) for k in range(3)]
    notes.append(f"a day pays about {DAY} gold; the shop sells {len(pool)} items "
                 f"({tiers[0]} common, {tiers[1]} rare, {tiers[2]} legendary) for {full:,} gold -- "
                 f"{full / DAY:.0f} days to own it all by gold alone")
    if not 250 <= DAY <= 350:
        problems.append(f"a day pays {DAY}, outside docs/09's 250-350")

    for c in crates:
        if c["gold"] <= 0:
            continue
        ev = sum(o * PRICES[i] for i, o in enumerate(c["odds"])) / max(1, sum(c["odds"]))
        ratio = ev / c["gold"]
        notes.append(f"{c['id']}: {c['gold']} gold for {ev:.0f} of value on average ({ratio:.2f}x)")
        if not 1.0 <= ratio <= 1.5:
            problems.append(f"{c['id']}: worth {ratio:.2f}x its price -- a crate should beat its price a little, "
                            "never lose to it, and never make buying by hand pointless")
        if sum(c["odds"]) != 100:
            problems.append(f"{c['id']}: odds add up to {sum(c['odds'])}, and they are shown as per cent")

    for b in bundles:
        missing = [i for i in b["items"] if i not in cat]
        if missing:
            problems.append(f"{b['id']}: {missing} are not in the catalogue")
            continue
        gold = sum(PRICES[int(cat[i]["tier"])] for i in b["items"])
        saving = 100 - b["crystals"] * 1000 / gold
        if any(not sellable(cat[i]) for i in b["items"]):
            problems.append(f"{b['id']}: holds something that is not on sale")
        if not 20 <= saving <= 40:
            problems.append(f"{b['id']}: saves {saving:.0f}% -- a set should save 20-40%")
        notes.append(f"{b['id']}: {b['crystals']} crystals for {gold:,} gold of items, saves {saving:.0f}%")

    if not (0 < deal <= featured <= 50):
        problems.append(f"deals at -{deal}% and featured at -{featured}%: keep them between 0 and 50, featured deeper")

    # A player who buys crates first and the rest by hand: never better than 1.5x by hand.
    sold = [c for c in crates if c["gold"] > 0]
    if sold:
        rnd, owned, since, gold, days, opened = random.Random(7), set(), 0, 0, 0, 0
        while len(owned) < len(pool) and days < 5000:
            days += 1
            gold += DAY
            bought = True
            while bought:
                bought = False
                for c in sold:
                    if gold < c["gold"]:
                        continue
                    got = draw(pool, owned, c, since, rnd)
                    if got is None:
                        continue
                    gold -= c["gold"]
                    owned.add(got)
                    opened += 1
                    since = since + 1 if pool[got] == 0 else 0
                    bought = True
                    break
                if not bought:
                    left = sorted((PRICES[pool[i]], i) for i in pool if i not in owned)
                    if left and gold >= left[0][0]:
                        gold -= left[0][0]
                        owned.add(left[0][1])
                        bought = True
        notes.append(f"crates first, then by hand: {opened} crates, the whole shop in {days} days "
                     f"(by hand alone {full / DAY:.0f})")
        if days < full / DAY / 1.5:
            problems.append("crates make the shop more than 1.5x cheaper than buying by hand: they are the "
                            "only sensible way to buy, and that is a slot machine, not a shop")
        if days > full / DAY:
            problems.append("crates are slower than buying by hand: nobody should be punished for the gamble")

    for p in notes:
        print("  note: " + p)
    for p in problems:
        print("  " + p)
    print(f"economy_check: {len(problems)} problem(s)")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
