#!/usr/bin/env python3
"""
Trophies are balanced: 5000 is Champion and earned, and one match is never worth much.

Mirrors Meta/Trophies.cs -- the numbers are READ from the C#, so retuning there is tested
here -- and plays a seeded 3000-player, 90-day season through it, matched by the hidden
Glicko-2 rating exactly as the game matches them.

    python3 trophy_test.py
"""
import os
import re
import math, random, statistics, sys

HERE = os.path.dirname(os.path.abspath(__file__))
CS = open(os.path.join(HERE, "..", "..", "Gulag runners", "Assets", "_Game", "Meta",
                       "Trophies.cs"), encoding="utf-8").read()


def array(name):
    m = re.search(r"\b%s = \{([^}]*)\}" % name, CS)
    return [float(v) for v in m.group(1).replace("Champion", "5000").split(",")]


def const(name):
    return float(re.search(r"\b%s = ([\d.]+)" % name, CS).group(1))


FROM, WIN, LOSS = array("From"), array("Win"), array("Loss")
MMR, WORTH = array("Mmr"), array("Worth")
FLOORS = array("Floors")
PULL, PMIN, PMAX = const("Pull"), const("PullMin"), const("PullMax")
NAMES = ["Bronze", "Silver", "Gold", "Platinum", "Diamond", "Master", "Grandmaster", "Champion"]
LEAGUES = list(zip(FLOORS, NAMES))


def away(x):
    return int(math.floor(abs(x) + 0.5)) * (1 if x >= 0 else -1)


def target(mmr):
    if mmr <= MMR[0]:
        return int(WORTH[0])
    for i in range(1, len(MMR)):
        if mmr <= MMR[i]:
            t = (mmr - MMR[i - 1]) / (MMR[i] - MMR[i - 1])
            return away(WORTH[i - 1] + (WORTH[i] - WORTH[i - 1]) * t)
    return int(WORTH[-1])


def change(t, won, tgt, games=0):
    b = max(i for i in range(len(FROM)) if t >= FROM[i])
    m = min(PMAX, max(PMIN, 1 + (tgt - t) / PULL))
    d = away(WIN[b] * m) if won else -away(LOSS[b] / m)
    return -t if t + d < 0 else d


# ---------------- Glicko-2 (mirror of Meta/Glicko2.cs) ----------------
S = 173.7178; TAU = 0.5
def g2(self, opp, score):
    v0, d0, s0 = self; v1, d1, _ = opp
    mu, phi = (v0-1500)/S, d0/S; muj, phij = (v1-1500)/S, d1/S
    g = 1/math.sqrt(1+3*phij*phij/math.pi**2)
    e = 1/(1+math.exp(-g*(mu-muj)))
    v = 1/(g*g*e*(1-e)); delta = v*g*(score-e)
    a = math.log(s0*s0)
    def F(x):
        ex = math.exp(x); return ex*(delta*delta-phi*phi-v-ex)/(2*(phi*phi+v+ex)**2)-(x-a)/TAU**2
    A = a
    if delta*delta > phi*phi+v: B = math.log(delta*delta-phi*phi-v)
    else:
        k = 1
        while F(a-k*TAU) < 0 and k < 100: k += 1
        B = a-k*TAU
    fa, fb = F(A), F(B)
    for _ in range(60):
        if abs(B-A) < 1e-6: break
        C = A+(A-B)*fa/(fb-fa); fc = F(C)
        if fc*fb <= 0: A, fa = B, fb
        else: fa /= 2
        B, fb = C, fc
    sig = math.exp(A/2)
    phis = math.sqrt(phi*phi+sig*sig)
    phin = 1/math.sqrt(1/phis**2+1/v)
    mun = mu+phin*phin*g*(score-e)
    return (1500+S*mun, max(S*phin, 30.0), sig)

# ---------------- the trophy rule under test ----------------

def league(t):
    name = LEAGUES[0][1]
    for lo, n in LEAGUES:
        if t >= lo: name = n
    return name

def run(days=90, n=3000, seed=1):
    rnd = random.Random(seed)
    P = []
    for i in range(n):
        skill = 1500 + 220*rnd.gauss(0, 1)           # true strength
        activity = rnd.choice([1, 2, 3, 5, 8, 12, 20])  # matches a day
        P.append(dict(skill=skill, act=activity, r=(1500.0, 350.0, 0.06), t=0, games=0, wins=0,
                      deltas=[], champ_at=None))
    for day in range(days):
        for round_ in range(20):
            q = [p for p in P if p['act'] > round_]
            q.sort(key=lambda p: p['r'][0] + rnd.gauss(0, 40))
            for a, b in zip(q[0::2], q[1::2]):
                pa = 1/(1+10**((b['skill']-a['skill'])/400))
                aw = rnd.random() < pa
                for me, them, won in ((a, b, aw), (b, a, not aw)):
                    d = change(me['t'], won, target(me['r'][0]), me['games'])
                    me['t'] = max(0, me['t'] + d); me['deltas'].append(d)
                    me['games'] += 1; me['wins'] += won
                    if me['t'] >= 5000 and me['champ_at'] is None: me['champ_at'] = me['games']
                ra, rb = a['r'], b['r']
                a['r'] = g2(ra, rb, 1.0 if aw else 0.0); b['r'] = g2(rb, ra, 0.0 if aw else 1.0)
    return P


ok = True


def check(name, passed, detail=""):
    global ok
    ok &= bool(passed)
    print("  %s  %s%s" % ("PASS" if passed else "FAIL", name, ("  " + detail) if detail else ""))


def main():
    print("trophy_test: 5000 is Champion, and earned")
    P = run(days=90)
    T = sorted(p["t"] for p in P)
    share = sum(1 for t in T if t >= 5000) / len(T)
    firsts = sorted(p["champ_at"] for p in P if p["champ_at"])
    wins = [d for p in P for d in p["deltas"] if d > 0]
    losses = [d for p in P for d in p["deltas"] if d < 0]
    median = T[len(T) // 2]
    grinders = [p["t"] for p in P if p["act"] >= 12 and abs(p["skill"] - 1500) < 60]
    top = sorted(P, key=lambda p: -p["skill"])[:len(P) // 100]
    active_top = [p["t"] for p in top if p["act"] >= 8]

    check("Champion is about one in a hundred", 0.005 <= share <= 0.025, "%.2f%%" % (share * 100))
    check("nobody gets there in under 400 matches", not firsts or firsts[0] >= 400,
          "first after %s" % (firsts[0] if firsts else "-"))
    check("the median player sits mid-ladder", 1200 <= median <= 2200, str(median))
    check("a win is never worth more than 40", max(wins) <= 40, "+%d" % max(wins))
    check("a loss never costs more than 30", min(losses) >= -30, str(min(losses)))
    check("a typical win is under +20", statistics.median(wins) <= 20,
          "+%d" % statistics.median(wins))
    check("playing more is not a way to the top",
          max(grinders) < FLOORS[5], "average skill, 12+ a day: best %d" % max(grinders))
    check("the best who play reach Champion", statistics.median(active_top) >= 5000,
          "median %d" % statistics.median(active_top))
    check("nothing is lost below 300", change(250, False, 0) == 0)
    check("the season reset halves what is above 2000",
          "ResetAbove + (trophies - ResetAbove) / 2" in CS)
    print("trophy_test: median %d, champion %.2f%%, win +%d typical, loss %d typical"
          % (median, share * 100, statistics.median(wins), statistics.median(losses)))
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
