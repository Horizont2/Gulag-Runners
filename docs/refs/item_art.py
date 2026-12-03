#!/usr/bin/env python3
"""
Item art: one picture per cosmetic, and the pieces the lock is built from in the arena.

Every card in the shop, on the road and in a crate draws the THING it sells: a runner is the
fighter in that colour, a finish is a blade in it, a knockout is the effect over a fallen man,
a lock piece is a lock with that piece fitted. Flat poster style, like the rest of the UI:
flat fills, a thick ink outline, a hard ink shadow.

    python3 item_art.py            # writes a contact sheet to preview
"""
import math
import os
import random

from PIL import Image, ImageDraw, ImageFilter

SS = 4
INK = (20, 18, 18, 255)
CREAM = (241, 233, 214, 255)


def hexc(h, a=255):
    h = h.lstrip("#")
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), a)


def shade(c, k):
    return (int(c[0] * k), int(c[1] * k), int(c[2] * k), c[3] if len(c) > 3 else 255)


def mix(a, b, t):
    return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(3)) + (255,)


def rgb(t):
    """A 0..1 tint as an RGBA tuple."""
    return (int(t[0] * 255), int(t[1] * 255), int(t[2] * 255), 255)


# ------------------------------------------------------------------ the pen

class Pen:
    """Draws on a 24-unit grid at SS times the final size. Every shape is laid as an ink
    outline first and its fill on top, so overlapping parts are separated by ink."""

    def __init__(self, size=256, grid=24.0, ow=1.0):
        self.size, self.W = size, size * SS
        self.k = self.W / grid
        self.ow = ow * self.k * 0.42
        self.img = Image.new("RGBA", (self.W, self.W), (0, 0, 0, 0))
        self.d = ImageDraw.Draw(self.img)

    def P(self, pts):
        return [(x * self.k, y * self.k) for x, y in pts]

    def poly(self, pts, fill, outline=True):
        P = self.P(pts)
        if outline:
            o = self.ow
            self.d.polygon(P, fill=INK)
            self.d.line(P + [P[0]], fill=INK, width=int(o * 2), joint="curve")
            for x, y in P:
                self.d.ellipse((x - o, y - o, x + o, y + o), fill=INK)
        self.d.polygon(P, fill=fill)

    def circle(self, cx, cy, r, fill, outline=True):
        x, y, R = cx * self.k, cy * self.k, r * self.k
        if outline:
            o = self.ow
            self.d.ellipse((x - R - o, y - R - o, x + R + o, y + R + o), fill=INK)
        self.d.ellipse((x - R, y - R, x + R, y + R), fill=fill)

    def ring(self, cx, cy, r, w, fill):
        x, y, R, Wd = cx * self.k, cy * self.k, r * self.k, w * self.k
        self.d.ellipse((x - R, y - R, x + R, y + R), outline=fill, width=int(Wd))

    def limb(self, pts, w, fill, outline=True):
        """A thick round-capped stroke: an arm, a leg, a grip."""
        P = self.P(pts)
        hw = w * self.k / 2
        if outline:
            o = self.ow
            self.d.line(P, fill=INK, width=int((hw + o) * 2), joint="curve")
            for x, y in P:
                self.d.ellipse((x - hw - o, y - hw - o, x + hw + o, y + hw + o), fill=INK)
        self.d.line(P, fill=fill, width=int(hw * 2), joint="curve")
        for x, y in P:
            self.d.ellipse((x - hw, y - hw, x + hw, y + hw), fill=fill)

    def line(self, pts, w, fill):
        """A plain stroke with no outline: detail drawn on top of a fill."""
        P = self.P(pts)
        self.d.line(P, fill=fill, width=max(1, int(w * self.k)), joint="curve")

    def dot(self, cx, cy, r, fill):
        self.circle(cx, cy, r, fill, outline=False)

    def star(self, cx, cy, r, fill, points=5, inner=0.45, turn=-90, outline=True):
        pts = []
        for i in range(points * 2):
            a = math.radians(turn + i * 180 / points)
            rr = r if i % 2 == 0 else r * inner
            pts.append((cx + math.cos(a) * rr, cy + math.sin(a) * rr))
        self.poly(pts, fill, outline)

    def done(self, shadow=(1.1, 1.3), pad=0.05):
        """Hard ink shadow, then down to size."""
        out = Image.new("RGBA", self.img.size, (0, 0, 0, 0))
        if shadow:
            a = self.img.getchannel("A").point(lambda v: 235 if v > 40 else 0)
            sh = Image.new("RGBA", self.img.size, INK[:3] + (0,))
            sh.putalpha(a)
            out.alpha_composite(sh, (int(shadow[0] * self.k * 0.42), int(shadow[1] * self.k * 0.42)))
        out.alpha_composite(self.img)
        return fit(out, self.size, pad)


def fit(img, size, pad=0.05):
    """Trimmed to its content and centred in a square, with a little air."""
    box = img.getchannel("A").point(lambda v: 255 if v > 8 else 0).getbbox()
    if not box:
        return img.resize((size, size), Image.LANCZOS)
    crop = img.crop(box)
    room = int(size * SS * (1 - 2 * pad))
    s = min(room / crop.width, room / crop.height)
    crop = crop.resize((max(1, int(crop.width * s)), max(1, int(crop.height * s))), Image.LANCZOS)
    big = Image.new("RGBA", (size * SS, size * SS), (0, 0, 0, 0))
    big.alpha_composite(crop, ((big.width - crop.width) // 2, (big.height - crop.height) // 2))
    return big.resize((size, size), Image.LANCZOS)


def clip(base, layer, mask):
    """Paints `layer` onto `base` only where `mask` is set."""
    m = mask if mask.mode == "L" else mask.getchannel("A")
    a = Image.composite(layer.getchannel("A"), Image.new("L", layer.size, 0), m)
    layer = layer.copy()
    layer.putalpha(a)
    base.alpha_composite(layer)


# ------------------------------------------------------------------ the fighter

# The fighter is a stick man, so the runner skins are drawn as one: the colourway on the
# body, the prisoner's collar at the neck, the far limbs a shade darker.
POSES = {
    "run": dict(head=(13.4, 4.4), neck=(12.8, 7.4), hip=(11.2, 13.8),
                near_arm=[(12.6, 8.6), (15.6, 10.4), (18.0, 8.0)], far_arm=[(12.6, 8.6), (9.4, 11.2), (6.8, 9.2)],
                near_leg=[(11.2, 13.8), (14.8, 16.8), (14.2, 21.4)], far_leg=[(11.2, 13.8), (8.6, 16.8), (5.6, 19.0)]),
    "stand": dict(head=(12.0, 4.2), neck=(12.0, 7.3), hip=(12.0, 13.9),
                  near_arm=[(12.0, 8.4), (13.6, 11.4), (14.2, 14.6)], far_arm=[(12.0, 8.4), (10.4, 11.4), (9.8, 14.6)],
                  near_leg=[(12.0, 13.9), (13.4, 17.6), (13.9, 21.6)], far_leg=[(12.0, 13.9), (10.6, 17.6), (10.1, 21.6)]),
    "guard": dict(head=(11.6, 5.0), neck=(11.8, 8.0), hip=(12.0, 14.4),
                  near_arm=[(11.9, 9.0), (15.6, 10.4), (15.4, 6.6)], far_arm=[(11.9, 9.0), (13.6, 12.0), (13.8, 8.4)],
                  near_leg=[(12.0, 14.4), (15.6, 17.0), (16.6, 21.6)], far_leg=[(12.0, 14.4), (8.8, 17.4), (7.6, 21.6)]),
    "sit": dict(head=(10.6, 6.2), neck=(10.8, 9.2), hip=(11.2, 15.0),
                near_arm=[(10.9, 10.2), (13.4, 12.6), (15.6, 14.6)], far_arm=[(10.9, 10.2), (9.6, 13.0), (12.0, 14.8)],
                near_leg=[(11.2, 15.0), (16.4, 15.4), (16.6, 21.4)], far_leg=[(11.2, 15.0), (15.6, 16.0), (14.6, 21.4)]),
    "armed": dict(head=(11.6, 4.2), neck=(11.6, 7.3), hip=(11.6, 13.9),
                  near_arm=[(11.6, 8.4), (13.8, 11.0), (15.6, 12.6)], far_arm=[(11.6, 8.4), (10.0, 11.4), (9.6, 14.6)],
                  near_leg=[(11.6, 13.9), (13.6, 17.6), (14.4, 21.6)], far_leg=[(11.6, 13.9), (10.2, 17.6), (9.4, 21.6)]),
    "cry": dict(head=(12.0, 5.6), neck=(12.0, 8.6), hip=(12.0, 14.8),
                near_arm=[(12.0, 9.4), (15.4, 7.0), (17.4, 3.4)], far_arm=[(12.0, 9.4), (8.6, 7.0), (6.6, 3.4)],
                near_leg=[(12.0, 14.8), (14.4, 18.0), (15.6, 21.8)], far_leg=[(12.0, 14.8), (9.6, 18.0), (8.4, 21.8)]),
    "crouch": dict(head=(10.4, 8.4), neck=(10.8, 11.2), hip=(11.6, 16.4),
                   near_arm=[(10.9, 12.2), (13.6, 14.4), (15.8, 13.0)], far_arm=[(10.9, 12.2), (9.0, 14.8), (10.4, 17.0)],
                   near_leg=[(11.6, 16.4), (15.4, 17.4), (15.0, 21.6)], far_leg=[(11.6, 16.4), (8.6, 19.0), (6.4, 21.6)]),
    "down": dict(head=(4.6, 19.4), neck=(7.4, 19.8), hip=(13.6, 20.4),
                 near_arm=[(8.4, 19.8), (10.6, 17.6), (12.8, 18.0)], far_arm=[(8.4, 19.8), (7.8, 22.0), (10.2, 22.4)],
                 near_leg=[(13.6, 20.4), (17.0, 18.6), (20.4, 19.8)], far_leg=[(13.6, 20.4), (17.2, 21.4), (20.8, 22.0)]),
}

COLLAR = hexc("#1F2023")


def fighter(pen, pose, body, far=None, collar=True, w=2.3):
    """Lays a stick fighter on the pen: far limbs, body, near limbs, head, collar."""
    p = POSES[pose]
    far = far or shade(body, 0.72)
    pen.limb(p["far_leg"], w, far)
    pen.limb(p["far_arm"], w * 0.92, far)
    pen.limb([p["neck"], p["hip"]], w * 1.18, body)
    pen.limb(p["near_leg"], w, body)
    pen.limb(p["near_arm"], w * 0.92, body)
    hx, hy = p["head"]
    pen.circle(hx, hy, 2.6, body)
    # a single flat highlight on the head, top-left: the only light in the picture
    pen.dot(hx - 0.8, hy - 0.9, 0.7, mix(body, (255, 255, 255), 0.35))
    if collar:
        nx, ny = p["neck"]
        ux, uy = p["hip"][0] - nx, p["hip"][1] - ny
        L = math.hypot(ux, uy) or 1
        ux, uy = ux / L, uy / L
        a = (nx - uy * 1.7 + ux * 0.4, ny + ux * 1.7 + uy * 0.4)
        b = (nx + uy * 1.7 + ux * 0.4, ny - ux * 1.7 + uy * 0.4)
        pen.limb([a, b], 1.2, COLLAR)
        pen.dot((a[0] + b[0]) / 2 + ux * 0.6, (a[1] + b[1]) / 2 + uy * 0.6, 0.45, hexc("#E25A3A"))


def runner_icon(tint, default=False):
    pen = Pen()
    if default:
        # No colourway: the fighter wears his side's colour -- blue on one side, red on the other.
        ghost = Pen()
        fighter(ghost, "run", hexc("#D6453D"))
        back = ghost.img.transform(ghost.img.size, Image.AFFINE, (1, 0, 3.2 * ghost.k, 0, 1, 0.6 * ghost.k))
        pen.img.alpha_composite(back)
        fighter(pen, "run", hexc("#3569D9"))
    else:
        fighter(pen, "run", rgb(tint))
    return pen.done()


def pose_icon(kind):
    pen = Pen()
    body = CREAM
    if kind == "sit":
        pen.poly([(13.0, 15.6), (20.6, 15.6), (20.6, 22.0), (13.0, 22.0)], hexc("#9A6B3F"))
        pen.line([(13.4, 18.6), (20.2, 18.6)], 0.35, hexc("#6E4A2A"))
        fighter(pen, "sit", body)
    elif kind == "armed":
        # the sword first, so the hand closes over its grip
        pen.limb([(15.6, 12.6), (14.6, 14.2)], 1.2, hexc("#6B4A2F"))
        pen.limb([(13.4, 13.4), (16.6, 15.2)], 1.0, hexc("#8A939B"))
        pen.poly([(14.6, 14.6), (15.6, 15.2), (21.4, 21.6), (20.8, 22.2)], hexc("#C9D0D6"))
        fighter(pen, "armed", body)
    elif kind == "crouch":
        pen.limb([(15.8, 13.0), (17.0, 11.6)], 1.2, hexc("#6B4A2F"))
        pen.limb([(15.6, 10.6), (18.0, 12.6)], 1.0, hexc("#8A939B"))
        pen.poly([(16.6, 11.0), (17.4, 11.8), (22.4, 5.0), (22.6, 4.2)], hexc("#C9D0D6"))
        fighter(pen, "crouch", body)
    else:
        fighter(pen, {"ease": "stand", "guard": "guard", "cry": "cry"}[kind], body)
    if kind == "cry":
        for a in (-60, -90, -120):
            r = math.radians(a)
            pen.limb([(12.0 + math.cos(r) * 4.0, 5.6 + math.sin(r) * 4.0),
                      (12.0 + math.cos(r) * 5.6, 5.6 + math.sin(r) * 5.6)], 0.8, hexc("#EB6A2B"))
    return pen.done()


# ------------------------------------------------------------------ weapon finishes

# light facet, dark facet, guard, grip, pattern
FINISHES = {
    "weapon.default":    ("#C3CAD0", "#8A939B", "#6E6257", "#6B4A2F", None),
    "weapon.bone":       ("#EFE5CA", "#CDBE98", "#D9CCAA", "#5A3E28", "cracks"),
    "weapon.riverstone": ("#9AA7B0", "#6A7882", "#56626B", "#4A3A2C", "speckle"),
    "weapon.goldleaf":   ("#F7D774", "#D4A13A", "#E2B24A", "#5B2A1E", "flakes"),
    "weapon.obsidian":   ("#4A4258", "#1C1922", "#2C2733", "#24202A", "glass"),
    "weapon.frost":      ("#E4F5FB", "#9CCBE0", "#BFE3F0", "#3E5B6E", "frost"),
    "weapon.champion":   ("#FFEDB2", "#E2B24A", "#F2C14E", "#8E1F22", "gem"),
    "weapon.rusted":     ("#B9774A", "#7E4A2A", "#6B4A35", "#4A3324", "rust"),
    "weapon.copper":     ("#EFA06A", "#B5683C", "#C47A48", "#4A3324", "patina"),
    "weapon.blued":      ("#7890C2", "#45588A", "#3A4A72", "#2B2B33", "heat"),
    "weapon.bloodsteel": ("#C2414A", "#6E1A20", "#4A1418", "#1E1416", "drips"),
    "weapon.jade":       ("#93DDB2", "#3F8F66", "#E2B24A", "#2B4A3A", "veins"),
    "weapon.verdigris":  ("#7FCBB8", "#3D8577", "#C47A48", "#3A2B22", "patina2"),
    "weapon.charred":    ("#57524E", "#2A2726", "#3A3532", "#1E1A18", "embers"),
    "weapon.moonsilver": ("#F5F8FC", "#C2CBDA", "#DDE3EC", "#3A4A6A", "sparkle"),
}


def sword_icon(fid):
    light, dark, guard, grip, pattern = (hexc(c) if isinstance(c, str) and c.startswith("#") else c
                                         for c in FINISHES[fid])
    pen = Pen()
    base, tip = (8.4, 15.6), (20.8, 3.2)
    ux, uy = tip[0] - base[0], tip[1] - base[1]
    L = math.hypot(ux, uy)
    ux, uy = ux / L, uy / L
    nx, ny = -uy, ux
    hw = 1.75
    shoulder = (base[0] + ux * L * 0.80, base[1] + uy * L * 0.80)
    left = [(base[0] - nx * hw, base[1] - ny * hw), (shoulder[0] - nx * hw * 0.92, shoulder[1] - ny * hw * 0.92), tip]
    right = [tip, (shoulder[0] + nx * hw * 0.92, shoulder[1] + ny * hw * 0.92), (base[0] + nx * hw, base[1] + ny * hw)]

    # grip and pommel under the guard
    pen.limb([(base[0] - ux * 0.4, base[1] - uy * 0.4), (base[0] - ux * 4.2, base[1] - uy * 4.2)], 1.6, grip)
    for t in (1.4, 2.4, 3.4):
        pen.line([(base[0] - ux * t - nx * 0.8, base[1] - uy * t - ny * 0.8),
                  (base[0] - ux * (t + 0.5) + nx * 0.8, base[1] - uy * (t + 0.5) + ny * 0.8)], 0.3, shade(grip, 0.6))
    pen.circle(base[0] - ux * 5.0, base[1] - uy * 5.0, 1.25, guard)

    # the blade: outline, then the two facets either side of the ridge
    pen.poly(left + right[1:-1], light)
    mid = [(base[0], base[1]), tip, (shoulder[0] + nx * hw * 0.92, shoulder[1] + ny * hw * 0.92),
           (base[0] + nx * hw, base[1] + ny * hw)]
    pen.d.polygon(pen.P(mid), fill=dark)

    # what the finish is made of, painted inside the blade only
    mask = Image.new("L", pen.img.size, 0)
    ImageDraw.Draw(mask).polygon(pen.P(left + right[1:-1]), fill=255)
    pat = Pen()
    rnd = random.Random(fid)
    along = lambda t, s: (base[0] + ux * L * t + nx * s, base[1] + uy * L * t + ny * s)
    if pattern == "cracks":
        for _ in range(5):
            t, s = rnd.uniform(0.1, 0.8), rnd.uniform(-1.4, 1.4)
            pts = [along(t, s)]
            for _ in range(3):
                t += rnd.uniform(0.02, 0.07); s += rnd.uniform(-0.6, 0.6)
                pts.append(along(t, s))
            pat.line(pts, 0.22, hexc("#8C7A57"))
    elif pattern == "speckle":
        for _ in range(70):
            x, y = along(rnd.uniform(0, 1), rnd.uniform(-1.8, 1.8))
            pat.dot(x, y, rnd.uniform(0.12, 0.3), hexc("#C8D2D8") if rnd.random() < 0.5 else hexc("#4E5A63"))
    elif pattern == "flakes":
        for _ in range(9):
            x, y = along(rnd.uniform(0.05, 0.85), rnd.uniform(-1.4, 1.4))
            r = rnd.uniform(0.5, 1.1)
            pat.d.polygon(pat.P([(x - r, y), (x, y - r * 0.6), (x + r * 0.8, y + 0.1), (x - 0.1, y + r * 0.7)]),
                          fill=hexc("#FFF2B8"))
    elif pattern == "glass":
        pat.line([along(0.12, -0.9), along(0.7, -0.6)], 0.45, hexc("#B9A8FF"))
        pat.line([along(0.78, -0.4), along(0.88, -0.25)], 0.45, hexc("#B9A8FF"))
    elif pattern == "frost":
        for _ in range(10):
            t = rnd.uniform(0.05, 0.9)
            side = rnd.choice((-1, 1))
            x, y = along(t, side * 1.4)
            for a in range(3):
                r = math.radians(a * 60 + rnd.uniform(0, 30))
                pat.line([(x - math.cos(r) * 0.7, y - math.sin(r) * 0.7), (x + math.cos(r) * 0.7, y + math.sin(r) * 0.7)],
                         0.18, (255, 255, 255, 255))
    elif pattern == "rust":
        for _ in range(14):
            x, y = along(rnd.uniform(0.05, 0.95), rnd.uniform(-1.6, 1.6))
            pat.dot(x, y, rnd.uniform(0.25, 0.7), hexc("#5E3218") if rnd.random() < 0.6 else hexc("#D98A4E"))
    elif pattern in ("patina", "patina2"):
        col = hexc("#58B9A2") if pattern == "patina" else hexc("#D88A55")
        for _ in range(10):
            x, y = along(rnd.uniform(0.05, 0.9), rnd.choice((-1, 1)) * rnd.uniform(0.8, 1.7))
            pat.dot(x, y, rnd.uniform(0.25, 0.6), col)
    elif pattern == "heat":
        for i, c in enumerate(("#C9A0E8", "#E8C27A", "#8FB3E8")):
            pat.line([along(0.02 + i * 0.05, -2), along(0.02 + i * 0.05, 2)], 0.55, hexc(c))
    elif pattern == "drips":
        for t in (0.25, 0.45, 0.62):
            x, y = along(t, -1.6)
            pat.limb([(x, y), (x + 0.3, y + 1.4)], 0.45, hexc("#3E0A0E"), outline=False)
    elif pattern == "veins":
        for _ in range(4):
            t, s = rnd.uniform(0.05, 0.7), rnd.uniform(-1.2, 1.2)
            pts = [along(t, s)]
            for _ in range(4):
                t += 0.05; s += rnd.uniform(-0.5, 0.5)
                pts.append(along(t, s))
            pat.line(pts, 0.3, hexc("#D6F2E0"))
    elif pattern == "embers":
        for _ in range(5):
            t, s = rnd.uniform(0.1, 0.8), rnd.uniform(-1.0, 1.0)
            pts = [along(t, s), along(t + 0.06, s + rnd.uniform(-0.7, 0.7)), along(t + 0.1, s + rnd.uniform(-0.7, 0.7))]
            pat.line(pts, 0.28, hexc("#FF8A3A"))
    elif pattern == "sparkle":
        x, y = along(0.6, -0.5)
        pat.star(x, y, 1.2, (255, 255, 255, 255), points=4, inner=0.25, outline=False)
        pat.line([along(0.15, -1.0), along(0.5, -0.8)], 0.35, hexc("#BFD3FF"))
    clip(pen.img, pat.img, mask)
    pen.line([base, tip], 0.18, shade(dark, 0.8))           # the ridge

    # the guard across it all
    g0 = (base[0] - nx * 3.6, base[1] - ny * 3.6)
    g1 = (base[0] + nx * 3.6, base[1] + ny * 3.6)
    pen.limb([g0, g1], 1.5, guard)
    if pattern == "gem":
        pen.circle(base[0], base[1], 0.75, hexc("#D2242E"))
    return pen.done()


# ------------------------------------------------------------------ knockouts

def downed(pen):
    fighter(pen, "down", hexc("#B9B2A2"), collar=True, w=2.0)


def puff(pen, x, y, r, fill):
    for dx, dy, k in ((-0.7, 0.2, 0.75), (0.7, 0.25, 0.8), (0, -0.4, 1.0)):
        pen.circle(x + dx * r, y + dy * r, r * k, fill)


def knockout_icon(kid):
    pen = Pen()
    rnd = random.Random(kid)
    if kid == "knockout.flood":
        downed(pen)
        pen.poly([(1.0, 14.0), (5.0, 9.0), (10.0, 7.4), (15.0, 9.2), (19.0, 6.2), (22.8, 7.6), (23.0, 16.6),
                  (1.0, 16.6)], hexc("#2E86C8"))
        pen.poly([(1.6, 15.2), (6.0, 11.4), (10.4, 10.0), (14.6, 11.6), (18.6, 9.6), (22.4, 10.6), (22.4, 16.0),
                  (1.6, 16.0)], hexc("#4FB3E8"), outline=False)
        for x, y in ((5.0, 9.0), (10.0, 7.4), (19.0, 6.2)):
            pen.circle(x, y - 0.4, 1.0, CREAM)
        for x, y in ((3.0, 5.0), (13.0, 4.0), (21.0, 2.6)):
            pen.poly([(x, y - 1.0), (x + 0.7, y + 0.3), (x, y + 0.9), (x - 0.7, y + 0.3)], hexc("#8FD3F5"))
        return pen.done()
    downed(pen)
    if kid == "knockout.default":
        for a in (-150, -110, -70):
            r = math.radians(a)
            pen.limb([(4.6 + math.cos(r) * 4.2, 19.4 + math.sin(r) * 4.2),
                      (4.6 + math.cos(r) * 6.0, 19.4 + math.sin(r) * 6.0)], 0.8, CREAM)
    elif kid == "knockout.dust":
        for x, y, r in ((6.0, 13.6, 2.2), (12.6, 12.2, 2.8), (18.6, 13.8, 2.3), (9.6, 8.0, 1.6), (16.4, 7.4, 1.4)):
            puff(pen, x, y, r, hexc("#C9B79A"))
    elif kid == "knockout.embers":
        for x, h in ((6.0, 7.0), (11.0, 9.5), (16.0, 8.0), (20.4, 6.0)):
            pen.poly([(x - 1.6, 17.2), (x - 0.6, 17.2 - h * 0.55), (x, 17.2 - h), (x + 0.8, 17.2 - h * 0.6),
                      (x + 1.6, 17.2)], hexc("#EB6A2B"))
            pen.poly([(x - 0.8, 17.0), (x, 17.2 - h * 0.55), (x + 0.8, 17.0)], hexc("#F2C14E"), outline=False)
        for _ in range(7):
            x, y = rnd.uniform(3, 21), rnd.uniform(2, 8)
            pen.star(x, y, rnd.uniform(0.5, 0.8), hexc("#F2C14E"), points=4, inner=0.4)
    elif kid == "knockout.stars":
        for i, (x, y) in enumerate(((3.0, 11.6), (8.0, 8.6), (13.0, 10.6))):
            pen.star(x, y, 2.0 if i == 1 else 1.6, hexc("#F2C14E"), turn=-90 + i * 12)
        pen.line([(2.0, 14.6), (6.0, 12.4), (10.0, 12.4), (14.0, 14.0)], 0.35, CREAM)
    elif kid == "knockout.papers":
        for x, y, a in ((5.0, 9.0, -18), (11.4, 5.4, 12), (17.6, 9.6, -8), (14.0, 14.0, 24)):
            r = math.radians(a)
            c, s = math.cos(r), math.sin(r)
            pts = [(x + dx * c - dy * s, y + dx * s + dy * c) for dx, dy in ((-2.2, -2.8), (2.2, -2.8), (2.2, 2.8), (-2.2, 2.8))]
            pen.poly(pts, CREAM)
            pen.line([(x - 1.2 * c + 1.6 * s, y - 1.2 * s - 1.6 * c), (x + 1.2 * c + 1.6 * s, y + 1.2 * s - 1.6 * c)],
                     0.5, INK)
            pen.dot(x, y + 0.6, 0.9, hexc("#D2461F"))
    elif kid == "knockout.coins":
        for x, y in ((4.6, 12.0), (9.0, 7.4), (14.0, 5.2), (18.8, 9.0), (12.0, 12.6), (20.6, 14.2)):
            pen.circle(x, y, 1.7, hexc("#F2C14E"))
            pen.ring(x, y, 1.1, 0.25, hexc("#B9852A"))
    elif kid == "knockout.snow":
        for x, y, r in ((6.0, 14.6, 2.0), (13.0, 14.2, 2.4), (19.6, 15.0, 2.0)):
            puff(pen, x, y, r, hexc("#EAF4F8"))
        for x, y, r in ((4.6, 7.4, 1.6), (10.4, 4.2, 1.9), (16.6, 6.6, 1.5), (21.0, 3.2, 1.3), (13.6, 9.6, 1.1)):
            pen.star(x, y, r, hexc("#DDF1FA"), points=6, inner=0.34, turn=0)
    elif kid == "knockout.lightsout":
        for x, y, r in ((5.6, 13.0, 2.6), (12.4, 11.0, 3.4), (19.0, 12.8, 2.7), (9.0, 6.6, 2.0), (16.0, 6.0, 2.2)):
            puff(pen, x, y, r, hexc("#2E2B2F"))
        for x, y in ((6.0, 4.0), (20.4, 5.0), (13.6, 2.6)):
            pen.star(x, y, 1.3, hexc("#F2E6A0"), points=4, inner=0.22)
    elif kid == "knockout.feathers":
        for x, y, a in ((5.0, 9.0, 30), (10.6, 5.4, -20), (16.4, 8.2, 50), (20.0, 4.0, -40), (12.6, 12.6, 10)):
            r = math.radians(a)
            c, s = math.cos(r), math.sin(r)
            pts = []
            for t in range(9):
                u = t / 8
                w = math.sin(u * math.pi) * 1.0
                pts.append((u * 4.4 - 2.2, -w))
            for t in range(8, -1, -1):
                u = t / 8
                w = math.sin(u * math.pi) * 1.0
                pts.append((u * 4.4 - 2.2, w))
            P = [(x + px * c - py * s, y + px * s + py * c) for px, py in pts]
            pen.poly(P, (250, 248, 240, 255))
            pen.line([(x - 2.6 * c, y - 2.6 * s), (x + 2.2 * c, y + 2.2 * s)], 0.25, hexc("#B9B2A2"))
    return pen.done()


# ------------------------------------------------------------------ the lock

LOCK_BODIES = {
    "lock.body.iron":     ("#4E5359", "#3A3E44", "rust"),
    "lock.body.stone":    ("#A89A80", "#8E8068", "blocks"),
    "lock.body.bone":     ("#E6DCC0", "#C9BC98", "cracks"),
    "lock.body.brass":    ("#C9A24A", "#A9822F", "engraved"),
    "lock.body.obsidian": ("#2A2531", "#1A1720", "glints"),
}
LOCK_RIMS = {
    "lock.rim.none": None,
    "lock.rim.rope": ("rope", "#C9A46A", "#8E6B3A"),
    "lock.rim.band": ("band", "#5A5F66", "#3A3E44"),
    "lock.rim.carved": ("carved", "#D9B45A", "#9E7A2A"),
    "lock.rim.chain": ("chain", "#B9C0C6", "#6E767D"),
}
LOCK_KEYS = {
    "lock.keys.worn":  ("#5E636A", "#43474D"),
    "lock.keys.stone": ("#9C907A", "#7A6F5C"),
    "lock.keys.bone":  ("#E9DFC4", "#C4B691"),
    "lock.keys.gold":  ("#F2C14E", "#C08E2A"),
    "lock.keys.jade":  ("#7FCFA0", "#3F8F66"),
}
LOCK_BOLTS = {
    "lock.bolts.plain":  ("dome", "#9AA1A8"),
    "lock.bolts.square": ("square", "#9AA1A8"),
    "lock.bolts.star":   ("star", "#C9CFD4"),
    "lock.bolts.skull":  ("skull", "#E9DFC4"),
    "lock.bolts.gem":    ("gem", "#D2242E"),
}
LOCK_GLOWS = {
    "lock.glow.none": None,
    "lock.glow.ember": "#EB6A2B",
    "lock.glow.cold": "#4FD1E8",
    "lock.glow.violet": "#9B6BE8",
    "lock.glow.gold": "#F2C14E",
}
WELL = hexc("#16171A")


def body_sprite(bid, w=820, h=260):
    """The plate the puzzle sits on: a slab of the material, ink-outlined, notched corners."""
    top, bottom, pattern = LOCK_BODIES[bid]
    W, H = w * 2, h * 2
    n, o = 44, 12
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    outer = [(n, 0), (W - 1, 0), (W - 1, H - 1 - n), (W - 1 - n, H - 1), (0, H - 1), (0, n)]
    inner = [(n + o * 0.6, o), (W - 1 - o, o), (W - 1 - o, H - 1 - n - o * 0.6), (W - 1 - n - o * 0.6, H - 1 - o),
             (o, H - 1 - o), (o, n + o * 0.6)]
    d.polygon(outer, fill=INK)
    d.polygon(inner, fill=hexc(top))
    mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(mask).polygon(inner, fill=255)
    pat = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    pd = ImageDraw.Draw(pat)
    rnd = random.Random(bid)
    pd.rectangle((0, H * 0.62, W, H), fill=hexc(bottom))            # the lower half in shade: flat, two-tone
    if pattern == "rust":
        for _ in range(26):
            x, y, r = rnd.uniform(0, W), rnd.uniform(0, H), rnd.uniform(6, 22)
            pd.ellipse((x - r, y - r * 0.7, x + r, y + r * 0.7), fill=hexc("#7A4326"))
        for _ in range(10):
            x = rnd.uniform(0, W)
            pd.line((x, rnd.uniform(0, H * 0.4), x + rnd.uniform(-6, 6), rnd.uniform(H * 0.5, H)), fill=hexc("#6A3A22", 160), width=5)
    elif pattern == "blocks":
        for y in range(0, H, 104):
            pd.line((0, y, W, y), fill=hexc("#6E624E"), width=6)
            off = 0 if (y // 104) % 2 == 0 else 150
            for x in range(-off, W, 300):
                pd.line((x, y, x, y + 104), fill=hexc("#6E624E"), width=6)
    elif pattern == "cracks":
        for _ in range(9):
            x, y = rnd.uniform(0, W), rnd.uniform(0, H)
            pts = [(x, y)]
            for _ in range(4):
                x += rnd.uniform(-60, 60); y += rnd.uniform(-30, 30)
                pts.append((x, y))
            pd.line(pts, fill=hexc("#8C7A57"), width=5, joint="curve")
    elif pattern == "engraved":
        m = 46
        pd.rectangle((m, m, W - m, H - m), outline=hexc("#7E5E1E"), width=6)
        pd.rectangle((m + 16, m + 16, W - m - 16, H - m - 16), outline=hexc("#E8C878"), width=3)
    elif pattern == "glints":
        for _ in range(7):
            x, y = rnd.uniform(60, W - 60), rnd.uniform(40, H - 40)
            pd.line((x - 40, y + 14, x + 40, y - 14), fill=hexc("#8C76C8"), width=4)
    clip(img, pat, mask)
    return img.resize((w, h), Image.LANCZOS), (40, 40, 40, 40)


def key_sprite(kid, s=116):
    """A touch target: a frame of the material round a dark well, so the glyph on it always
    reads the same whatever the keys are made of."""
    top, bottom = (hexc(c) for c in LOCK_KEYS[kid])
    S = s * 4
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    n, o = 36, 14
    d.polygon([(n, 0), (S - 1, 0), (S - 1, S - 1 - n), (S - 1 - n, S - 1), (0, S - 1), (0, n)], fill=INK)
    d.polygon([(n + 8, o), (S - 1 - o, o), (S - 1 - o, S - 1 - n - 8), (S - 1 - n - 8, S - 1 - o), (o, S - 1 - o),
               (o, n + 8)], fill=top)
    d.polygon([(o, S * 0.6), (S - 1 - o, S * 0.6), (S - 1 - o, S - 1 - n - 8), (S - 1 - n - 8, S - 1 - o),
               (o, S - 1 - o)], fill=bottom)
    m = 60
    d.rectangle((m - 10, m - 10, S - m + 10, S - m + 10), fill=INK)
    d.rectangle((m, m, S - m, S - m), fill=WELL)
    if kid == "lock.keys.worn":
        rnd = random.Random(kid)
        for _ in range(8):
            x, y = rnd.uniform(20, S - 20), rnd.choice((rnd.uniform(18, 46), rnd.uniform(S - 46, S - 18)))
            d.ellipse((x - 6, y - 6, x + 6, y + 6), fill=hexc("#7A4326"))
    return img.resize((s, s), Image.LANCZOS), (30, 30, 30, 30)


def rim_sprite(rid, s=96):
    """A border drawn round the plate, tiled along its edges."""
    spec = LOCK_RIMS[rid]
    style, top, bottom = spec
    S, b = s * 4, 24 * 4
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    d.rectangle((0, 0, S - 1, S - 1), fill=INK)
    d.rectangle((b, b, S - 1 - b, S - 1 - b), fill=(0, 0, 0, 0))
    d.rectangle((10, 10, S - 11, S - 11), outline=hexc(top), width=b - 20)
    if style == "rope":
        for i in range(-S, 2 * S, 36):
            for edge in ((0, b), (S - b, S)):
                d.line((i, edge[0], i + b, edge[1]), fill=hexc(bottom), width=10)
                d.line((edge[0], i, edge[1], i + b), fill=hexc(bottom), width=10)
    elif style == "band":
        for c in (b // 2, S - b // 2):
            for t in range(b // 2, S, S // 2):
                d.ellipse((t - 12, c - 12, t + 12, c + 12), fill=hexc("#9AA1A8"))
                d.ellipse((c - 12, t - 12, c + 12, t + 12), fill=hexc("#9AA1A8"))
    elif style == "carved":
        for t in range(0, S, 32):
            d.polygon([(t, 10), (t + 16, b - 10), (t + 32, 10)], fill=hexc(bottom))
            d.polygon([(t, S - 10), (t + 16, S - b + 10), (t + 32, S - 10)], fill=hexc(bottom))
            d.polygon([(10, t), (b - 10, t + 16), (10, t + 32)], fill=hexc(bottom))
            d.polygon([(S - 10, t), (S - b + 10, t + 16), (S - 10, t + 32)], fill=hexc(bottom))
    elif style == "chain":
        d.rectangle((0, 0, S - 1, S - 1), fill=(0, 0, 0, 0))
        for t in range(0, S, 64):
            for edge in (b // 2, S - b // 2):
                for horiz in (True, False):
                    x, y = (t + 32, edge) if horiz else (edge, t + 32)
                    rw, rh = (34, 26) if horiz else (26, 34)
                    d.ellipse((x - rw - 8, y - rh - 8, x + rw + 8, y + rh + 8), fill=INK)
                    d.ellipse((x - rw, y - rh, x + rw, y + rh), fill=hexc(top))
                    d.ellipse((x - rw + 14, y - rh + 14, x + rw - 14, y + rh - 14), fill=INK)
    d.rectangle((b, b, S - 1 - b, S - 1 - b), fill=(0, 0, 0, 0))
    return img.resize((s, s), Image.LANCZOS), (24, 24, 24, 24)


def bolt_sprite(bid, s=48):
    style, colour = LOCK_BOLTS[bid]
    pen = Pen(s, grid=24)
    c = hexc(colour)
    if style == "dome":
        pen.circle(12, 12, 8, c)
        pen.dot(9.6, 9.4, 2.4, mix(c, (255, 255, 255), 0.45))
    elif style == "square":
        pen.poly([(4.5, 4.5), (19.5, 4.5), (19.5, 19.5), (4.5, 19.5)], c)
        pen.line([(8, 12), (16, 12)], 1.6, INK)
    elif style == "star":
        pen.circle(12, 12, 8.4, c)
        pen.star(12, 12, 5.2, INK, points=6, inner=0.55, outline=False)
    elif style == "skull":
        pen.circle(12, 10.6, 7.6, c)
        pen.poly([(8.2, 15.0), (15.8, 15.0), (15.0, 20.0), (9.0, 20.0)], c)
        pen.dot(9.2, 10.8, 1.9, INK)
        pen.dot(14.8, 10.8, 1.9, INK)
        pen.line([(11.0, 17.2), (11.0, 20.0)], 0.7, INK)
        pen.line([(13.0, 17.2), (13.0, 20.0)], 0.7, INK)
    elif style == "gem":
        pen.circle(12, 12, 8.6, hexc("#C9A24A"))
        pen.poly([(12, 6.0), (17.6, 11.0), (12, 18.0), (6.4, 11.0)], c)
        pen.poly([(12, 6.0), (14.6, 11.0), (12, 18.0), (9.4, 11.0)], mix(c, (255, 255, 255), 0.3), outline=False)
    return pen.done(shadow=(0.7, 0.9), pad=0.04)


def glow_sprite(gid, w=256, h=128):
    """A hard-edged halo in three flat steps -- a poster's idea of light."""
    colour = hexc(LOCK_GLOWS[gid])
    img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    for i, a in enumerate((60, 110, 170)):
        m = i * 14
        d.rounded_rectangle((m, m, w - 1 - m, h - 1 - m), radius=40 - i * 10, fill=colour[:3] + (a,))
    return img, (56, 56, 56, 56)


def nine(img, border, w, h):
    """Draws a 9-sliced sprite at w x h, as Unity would."""
    l, b, r, t = border
    W, H = img.size
    out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    xs, ys = [0, l, W - r, W], [0, t, H - b, H]
    Xs, Ys = [0, l, w - r, w], [0, t, h - b, h]
    for i in range(3):
        for j in range(3):
            if xs[i + 1] <= xs[i] or ys[j + 1] <= ys[j] or Xs[i + 1] <= Xs[i] or Ys[j + 1] <= Ys[j]:
                continue
            part = img.crop((xs[i], ys[j], xs[i + 1], ys[j + 1])).resize((Xs[i + 1] - Xs[i], Ys[j + 1] - Ys[j]), Image.LANCZOS)
            out.alpha_composite(part, (Xs[i], Ys[j]))
    return out


DEFAULT_LOCK = dict(body="lock.body.iron", rim="lock.rim.none", keys="lock.keys.worn",
                    bolts="lock.bolts.plain", glow="lock.glow.none")


def lock_picture(fitted):
    """A small lock with these pieces fitted, for the item's card."""
    look = dict(DEFAULT_LOCK, **fitted)
    W, H = 460, 300
    img = Image.new("RGBA", (W + 120, H + 120), (0, 0, 0, 0))
    ox, oy = 60, 60
    if LOCK_GLOWS[look["glow"]]:
        g, gb = glow_sprite(look["glow"])
        img.alpha_composite(nine(g, gb, W + 110, H + 110), (ox - 55, oy - 55))
    if LOCK_RIMS[look["rim"]]:
        r, rb = rim_sprite(look["rim"])
        r = r.resize((r.width * 3 // 2, r.height * 3 // 2), Image.LANCZOS)
        img.alpha_composite(nine(r, tuple(v * 3 // 2 for v in rb), W + 60, H + 60), (ox - 30, oy - 30))
    b, bb = body_sprite(look["body"], 410, 130)
    img.alpha_composite(nine(b, (20, 20, 20, 20), W, H), (ox, oy))
    k, kb = key_sprite(look["keys"])
    for i in range(3):
        img.alpha_composite(k, (ox + 52 + i * 128, oy + 120))
    pip = Image.new("RGBA", (34, 34), (0, 0, 0, 0))
    ImageDraw.Draw(pip).polygon([(17, 0), (34, 17), (17, 34), (0, 17)], fill=hexc("#EB6A2B"))
    for i in range(3):
        img.alpha_composite(pip, (ox + 40 + i * 46, oy + 40))
    bolt = bolt_sprite(look["bolts"], 56)
    for x, y in ((ox + 8, oy + 8), (ox + W - 64, oy + 8), (ox + 8, oy + H - 64), (ox + W - 64, oy + H - 64)):
        img.alpha_composite(bolt, (x, y))
    return fit(img, 256, 0.03)


def lock_icon(item_id):
    part = item_id.split(".")[1]
    key = {"body": "body", "rim": "rim", "keys": "keys", "bolts": "bolts", "glow": "glow"}[part]
    return lock_picture({key: item_id})


# ------------------------------------------------------------------ titles and inks

def title_icon(text, colour=CREAM):
    """A title is words: drawn as a stencilled strip of paper tape with the words on it."""
    from PIL import ImageFont
    here = os.path.dirname(os.path.abspath(__file__))
    font = os.path.join(here, "..", "..", "UI Packs", "_source", "Oswald-Bold.ttf")
    S = 256 * SS
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    words = text.split(" ")
    lines = [text] if len(text) <= 9 or len(words) == 1 else [" ".join(words[:len(words) // 2 + len(words) % 2]),
                                                              " ".join(words[len(words) // 2 + len(words) % 2:])]
    size = int(S * (0.30 if len(lines) == 1 else 0.24))
    f = ImageFont.truetype(font, size)
    while max(d.textlength(l, font=f) for l in lines) > S * 0.84 and size > 40:
        size -= 8
        f = ImageFont.truetype(font, size)
    lh = size * 1.12
    total = lh * len(lines)
    y0 = S / 2 - total / 2
    pad = 0.07 * S
    d.polygon([(pad, y0 - pad * 0.6), (S - pad, y0 - pad * 0.9), (S - pad * 0.8, y0 + total + pad * 0.5),
               (pad * 1.2, y0 + total + pad * 0.7)], fill=INK)
    d.polygon([(pad + 14, y0 - pad * 0.6 + 14), (S - pad - 14, y0 - pad * 0.9 + 14), (S - pad * 0.8 - 14, y0 + total + pad * 0.5 - 14),
               (pad * 1.2 + 14, y0 + total + pad * 0.7 - 14)], fill=hexc("#2C3036"))
    for i, l in enumerate(lines):
        tw = d.textlength(l, font=f)
        bb = f.getbbox(l)
        d.text((S / 2 - tw / 2, y0 + i * lh + (lh - (bb[3] + bb[1])) / 2), l, font=f, fill=colour)
    img = img.rotate(-4, resample=Image.BICUBIC)
    return fit(img, 256, 0.03)


def ink_icon(tint):
    """An ink is a colour: a pot of it, with the name's first letters written in it."""
    pen = Pen()
    c = rgb(tint)
    pen.poly([(6.0, 9.0), (18.0, 9.0), (17.0, 21.0), (7.0, 21.0)], hexc("#3A3F46"))
    pen.poly([(6.6, 11.4), (17.4, 11.4), (16.9, 18.2), (7.1, 18.2)], c, outline=False)
    pen.limb([(5.4, 9.0), (18.6, 9.0)], 1.4, hexc("#5A5F66"))
    pen.poly([(14.6, 1.6), (17.0, 2.6), (12.0, 14.0), (10.8, 13.4)], hexc("#C9A46A"))
    pen.poly([(10.8, 13.4), (12.0, 14.0), (11.0, 15.8)], c)
    return pen.done()


def rank_badge_icon():
    """The default badge is 'your rank', so the card shows a rank shield with a question of which."""
    pen = Pen()
    pen.poly([(5.0, 3.0), (19.0, 3.0), (19.0, 12.0), (12.0, 21.0), (5.0, 12.0)], hexc("#C08A5A"))
    pen.poly([(5.0, 3.0), (19.0, 3.0), (19.0, 7.0), (5.0, 7.0)], hexc("#7A4A26"), outline=False)
    for y in (9.6, 12.6):
        pen.limb([(8.0, y), (12.0, y + 2.4), (16.0, y)], 1.1, CREAM)
    return pen.done()


# ------------------------------------------------------------------ the whole set

RUNNER_TINTS = {}      # filled from the catalogue by the pack builder
POSE_KINDS = {"pose.default": "ease", "pose.guard": "guard", "pose.sit": "sit", "pose.armed": "armed",
              "pose.warcry": "cry", "pose.crouch": "crouch"}


def item_pictures(items):
    """items: (id, slot, plate part, tint or None, shown). Yields (key, image)."""
    for iid, slot, part, tint, shown in items:
        if slot == "Runner":
            yield "item." + iid, runner_icon(tint, default=tint is None)
        elif slot == "Pose":
            yield "item." + iid, pose_icon(POSE_KINDS.get(iid, "ease"))
        elif slot == "Weapon" and iid in FINISHES:
            yield "item." + iid, sword_icon(iid)
        elif slot == "Knockout":
            yield "item." + iid, knockout_icon(iid)
        elif slot == "Lock":
            yield "item." + iid, lock_icon(iid)
        elif slot == "Plate" and part == "Title":
            if iid != "plate.title.none":
                yield "item." + iid, title_icon(shown)
        elif slot == "Plate" and part == "Ink" and tint is not None:
            yield "item." + iid, ink_icon(tint)
        elif slot == "Plate" and part == "Badge" and iid == "plate.badge.rank":
            yield "item." + iid, rank_badge_icon()


def lock_pieces():
    """The sprites PuzzleView builds the lock out of in the arena. Yields (key, image, border)."""
    for bid in LOCK_BODIES:
        img, b = body_sprite(bid)
        yield bid, img, b
    for rid, spec in LOCK_RIMS.items():
        if spec:
            img, b = rim_sprite(rid)
            yield rid, img, b
    for kid in LOCK_KEYS:
        img, b = key_sprite(kid)
        yield kid, img, b
    for bid in LOCK_BOLTS:
        yield bid, bolt_sprite(bid), (0, 0, 0, 0)
    for gid, colour in LOCK_GLOWS.items():
        if colour:
            img, b = glow_sprite(gid)
            yield gid, img, b


if __name__ == "__main__":
    import sys
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import catalogue_items
    pics = list(item_pictures(catalogue_items.all_items()))
    cols = 10
    rows = (len(pics) + cols - 1) // cols
    sheet = Image.new("RGBA", (cols * 140, rows * 160), hexc("#33383F"))
    from PIL import ImageFont
    d = ImageDraw.Draw(sheet)
    for i, (k, img) in enumerate(pics):
        x, y = (i % cols) * 140, (i // cols) * 160
        sheet.alpha_composite(img.resize((128, 128), Image.LANCZOS), (x + 6, y + 4))
        d.text((x + 4, y + 136), k[5:][:22], fill=(230, 230, 230, 255))
    out = sys.argv[1] if len(sys.argv) > 1 else "item_sheet.png"
    sheet.save(out)
    print(out, len(pics))
