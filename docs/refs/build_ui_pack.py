#!/usr/bin/env python3
"""
Builds the UI packs from UI Packs/_source: the art, the fonts and pack.json that
Tools > Gulag Runners > UI > Install UI pack reads.

Chrome (panels, cards, buttons, pills, dots, glyphs) is drawn here at four times its size and
boxed down, so it is the Figma design with exact 9-slice borders rather than a screenshot of
it. Icons and emblems are cut from the painted sheets. Nameplate banners and frames are drawn
from materials.

    python3 build_ui_pack.py
"""
import json
import math
import os
import random
import shutil
import sys

from PIL import Image, ImageChops, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.join(HERE, "..", "..", "UI Packs")
SRC = os.path.join(ROOT, "_source")
SS = 4


def hexc(h, a=255):
    h = h.lstrip("#")
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), a)


# ------------------------------------------------------------------ drawing primitives

def mask_rrect(w, h, r, inset=0):
    m = Image.new("L", (w, h), 0)
    ImageDraw.Draw(m).rounded_rectangle((inset, inset, w - 1 - inset, h - 1 - inset),
                                        radius=max(0, r - inset), fill=255)
    return m


def vgrad(w, h, top, bottom):
    g = Image.new("RGBA", (1, h))
    for y in range(h):
        t = y / max(1, h - 1)
        g.putpixel((0, y), tuple(int(top[i] + (bottom[i] - top[i]) * t) for i in range(4)))
    return g.resize((w, h))


def plate(w, h, r, top, bottom, stroke=None, stroke_w=2, light=0.08, shade=None, shade_h=0):
    """A rounded panel: gradient, inner top light, optional inner bottom shade, inner stroke."""
    W, H, R = w * SS, h * SS, r * SS
    m = mask_rrect(W, H, R)
    img = vgrad(W, H, top, bottom)
    img.putalpha(ImageChops.multiply(img.getchannel("A"), m))
    if shade and shade_h:
        band = Image.new("L", (W, H), 0)
        ImageDraw.Draw(band).rectangle((0, H - shade_h * SS, W, H), fill=255)
        band = ImageChops.multiply(band, m)
        sh = Image.new("RGBA", (W, H), shade[:3] + (0,))
        sh.putalpha(band.point(lambda v: int(v * shade[3] / 255)))
        img = Image.alpha_composite(img, sh)
    if light:
        inner = mask_rrect(W, H, R, inset=stroke_w * SS if stroke else 0)
        lower = ImageChops.offset(inner, 0, 2 * SS)
        rim = ImageChops.subtract(inner, lower)
        hl = Image.new("RGBA", (W, H), (255, 255, 255, 0))
        hl.putalpha(rim.point(lambda v: int(v * light)))
        img = Image.alpha_composite(img, hl)
    if stroke:
        ring = ImageChops.subtract(m, mask_rrect(W, H, R, inset=stroke_w * SS))
        st = Image.new("RGBA", (W, H), stroke[:3] + (0,))
        st.putalpha(ring.point(lambda v: int(v * stroke[3] / 255)))
        img = Image.alpha_composite(img, st)
    return img.resize((w, h), Image.LANCZOS)


def glow(w, h, r, colour, spread, blur):
    """A soft halo round a rounded rectangle that sits `spread` px inside the sprite edge."""
    W, H = w * SS, h * SS
    m = mask_rrect(W, H, r * SS, inset=spread * SS)
    halo = m.filter(ImageFilter.GaussianBlur(blur * SS))
    halo = ImageChops.subtract(halo, m)
    img = Image.new("RGBA", (W, H), colour[:3] + (0,))
    img.putalpha(halo.point(lambda v: min(255, int(v * 1.6 * colour[3] / 255))))
    return img.resize((w, h), Image.LANCZOS)


def disc(size, top, bottom, ring=None, ring_w=0, halo=None):
    W = size * SS
    pad = int(W * 0.18) if halo else 0
    img = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    m = Image.new("L", (W, W), 0)
    ImageDraw.Draw(m).ellipse((pad, pad, W - 1 - pad, W - 1 - pad), fill=255)
    if halo:
        h = m.filter(ImageFilter.GaussianBlur(W * 0.08))
        hl = Image.new("RGBA", (W, W), halo[:3] + (0,))
        hl.putalpha(h.point(lambda v: int(v * halo[3] / 255)))
        img = Image.alpha_composite(img, hl)
    body = vgrad(W, W, top, bottom)
    body.putalpha(m)
    img = Image.alpha_composite(img, body)
    if ring:
        inner = Image.new("L", (W, W), 0)
        k = pad + ring_w * SS
        ImageDraw.Draw(inner).ellipse((k, k, W - 1 - k, W - 1 - k), fill=255)
        rr = ImageChops.subtract(m, inner)
        st = Image.new("RGBA", (W, W), ring[:3] + (0,))
        st.putalpha(rr)
        img = Image.alpha_composite(img, st)
    return img.resize((size, size), Image.LANCZOS)


def strokes(size, paths, width, colour=(255, 255, 255, 255), circles=()):
    """Lucide-style glyph on a 24-unit grid: polylines with round caps and joins."""
    W = size * SS
    k = W / 24.0
    img = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    lw = int(width * k)
    for pts in paths:
        P = [(x * k, y * k) for x, y in pts]
        d.line(P, fill=colour, width=lw, joint="curve")
        for x, y in (P[0], P[-1]):
            d.ellipse((x - lw / 2, y - lw / 2, x + lw / 2, y + lw / 2), fill=colour)
    for cx, cy, r in circles:
        d.ellipse(((cx - r) * k, (cy - r) * k, (cx + r) * k, (cy + r) * k), outline=colour, width=lw)
    return img.resize((size, size), Image.LANCZOS)


def arc(cx, cy, r, a0, a1, n=24):
    return [(cx + r * math.cos(math.radians(a0 + (a1 - a0) * i / n)),
             cy + r * math.sin(math.radians(a0 + (a1 - a0) * i / n))) for i in range(n + 1)]


GLYPHS = {
    "check": ([[(20, 6), (9, 17), (4, 12)]], ()),
    "arrow-left": ([[(12, 19), (5, 12), (12, 5)], [(19, 12), (7, 12)]], ()),
    "arrow-right": ([[(12, 19), (19, 12), (12, 5)], [(5, 12), (17, 12)]], ()),
    "chevron-right": ([[(9, 18), (15, 12), (9, 6)]], ()),
    "plus": ([[(5, 12), (19, 12)], [(12, 5), (12, 19)]], ()),
    "clock": ([[(12, 6), (12, 12), (16, 14)]], ((12, 12, 10),)),
    "lock": ([[(3, 13), (3, 21), (21, 21), (21, 13), (3, 13)],
              [(7, 11)] + arc(12, 7, 5, 180, 360) + [(17, 11)]], ()),
    "crown": ([[(2.5, 6), (6, 17), (18, 17), (21.5, 6), (16, 10), (12, 3.5), (8, 10), (2.5, 6)],
               [(5, 21), (19, 21)]], ()),
}


# ------------------------------------------------------------------ cutting the painted art

def cells(sheet, cols, rows):
    w, h = sheet.size
    out = []
    for r in range(rows):
        for c in range(cols):
            out.append(sheet.crop((c * w // cols, r * h // rows, (c + 1) * w // cols, (r + 1) * h // rows)))
    return out


def runs(sheet):
    """Horizontal islands of art, for sheets whose cells are not even."""
    a = sheet.getchannel("A").point(lambda v: 255 if v > 60 else 0)
    w, h = a.size
    cols = [a.crop((x, 0, x + 1, h)).getbbox() is not None for x in range(w)]
    out, s = [], None
    for x, on in enumerate(cols + [False]):
        if on and s is None:
            s = x
        if not on and s is not None:
            if x - s > 20:
                out.append(sheet.crop((s, 0, x, h)))
            s = None
    return out


def trimmed(img, size, pad=0.06):
    a = img.getchannel("A").point(lambda v: 255 if v > 24 else 0)
    box = a.getbbox()
    img = img.crop(box)
    w, h = img.size
    side = int(max(w, h) * (1 + 2 * pad))
    canvas = Image.new("RGBA", (side, side), (0, 0, 0, 0))
    canvas.paste(img, ((side - w) // 2, (side - h) // 2))
    return canvas.resize((size, size), Image.LANCZOS)


# ------------------------------------------------------------------ nameplate materials

PLATE_W, PLATE_H, PLATE_R = 512, 128, 18

BANNERS = {
    "plate.default":          ("#2B313E", "#1A1E27", 0.05, None),
    "plate.tally":            ("#2D3340", "#1B1F28", 0.05, "tally"),
    "plate.crown":            ("#64202A", "#2A0B0E", 0.10, "crown"),
    "plate.sector":           ("#55585E", "#2E3136", 0.06, "sector"),
    "plate.banner.silver":    ("#A7B3C4", "#4E5868", 0.30, "sheen"),
    "plate.banner.gold":      ("#F0C062", "#8A5A1C", 0.30, "sheen"),
    "plate.banner.platinum":  ("#B5E0DC", "#4D7C7A", 0.30, "sheen"),
    "plate.banner.diamond":   ("#6CCBE8", "#1E5578", 0.10, "facets"),
    "plate.banner.master":    ("#43306A", "#140E22", 0.12, "runes"),
    "plate.banner.grandmaster": ("#66141C", "#1A0507", 0.12, "filigree"),
    "plate.banner.champion":  ("#F5C86A", "#9A5A12", 0.30, "sunburst"),
    "plate.banner.stripes":   ("#3B3F46", "#202328", 0.06, "stripes"),
    "plate.banner.brick":     ("#6A3424", "#2E140C", 0.06, "brick"),
    "plate.banner.hazard":    ("#4A4030", "#211C12", 0.06, "hazard"),
    "plate.banner.wanted":    ("#5A4630", "#261C12", 0.08, "wanted"),
    "plate.banner.firstnight": ("#24324F", "#0B101C", 0.10, "moon"),
}

FRAMES = {
    "plate.frame.plain":       ("line", "#3A4256", "#3A4256"),
    "plate.frame.rivets":      ("rivets", "#6B717C", "#2E3238"),
    "plate.frame.rope":        ("rope", "#B8915A", "#6B4A24"),
    "plate.frame.silver":      ("metal", "#D7DEE8", "#5E6878"),
    "plate.frame.gold":        ("metal", "#FFE08A", "#9A6418"),
    "plate.frame.platinum":    ("metal", "#D6F2EE", "#5A8C88"),
    "plate.frame.diamond":     ("gems", "#A8ECFF", "#2A6A8E"),
    "plate.frame.master":      ("spikes", "#9C7BE0", "#2E2050"),
    "plate.frame.grandmaster": ("spikes", "#F0C062", "#7A1018"),
    "plate.frame.laurel":      ("laurel", "#FFE08A", "#9A6418"),
    "plate.frame.chain":       ("chain", "#9AA0A8", "#3A3F46"),
    "plate.frame.barbed":      ("barbed", "#8C9096", "#2C2F33"),
    "plate.frame.brass":       ("rivets", "#E2B45A", "#7A5418"),
}


def noise(w, h, amount, seed):
    rnd = random.Random(seed)
    n = Image.new("L", (w // 4, h // 4))
    n.putdata([128 + int(rnd.gauss(0, 40)) for _ in range(n.width * n.height)])
    n = n.resize((w, h), Image.BICUBIC).filter(ImageFilter.GaussianBlur(2))
    return n.point(lambda v: int(abs(v - 128) * amount))


def banner(key, top, bottom, sheen, motif):
    W, H, R = PLATE_W * SS, PLATE_H * SS, PLATE_R * SS
    m = mask_chamfer(W, H, R)
    img = vgrad(W, H, hexc(top), hexc(bottom))
    # Motifs go on their own layer and are COMPOSITED. ImageDraw on an RGBA image writes the
    # colour, alpha and all, instead of blending it -- a 10% white facet became a white hole
    # that the plate's mask then made solid.
    ov = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(ov)
    rnd = random.Random(key)
    if motif == "tally":
        for g in range(7):
            x0 = 40 * SS + g * 66 * SS + rnd.randint(-8, 8) * SS
            y0 = rnd.randint(18, 40) * SS
            for i in range(4):
                d.line((x0 + i * 9 * SS, y0, x0 + i * 9 * SS - 4 * SS, y0 + 52 * SS), fill=(230, 230, 220, 38), width=3 * SS)
            d.line((x0 - 10 * SS, y0 + 40 * SS, x0 + 36 * SS, y0 + 10 * SS), fill=(230, 230, 220, 38), width=3 * SS)
    elif motif == "crown":
        cx, cy, s = W - 110 * SS, H // 2, 40 * SS
        pts = [(cx - s, cy + s * .6), (cx - s, cy - s * .5), (cx - s * .5, cy), (cx, cy - s * .8),
               (cx + s * .5, cy), (cx + s, cy - s * .5), (cx + s, cy + s * .6)]
        d.polygon(pts, fill=(240, 190, 90, 46))
    elif motif == "sector":
        for i in range(6):
            x = i * 26 * SS
            d.polygon([(x, H), (x + 13 * SS, H), (x + 13 * SS + H * .5, 0), (x + H * .5, 0)], fill=(240, 190, 60, 40))
        d.rectangle((W - 150 * SS, 22 * SS, W - 100 * SS, 30 * SS), fill=(255, 255, 255, 30))
        d.rectangle((W - 112 * SS, 22 * SS, W - 100 * SS, 106 * SS), fill=(255, 255, 255, 30))
    elif motif == "sheen":
        for i in range(40):
            y = rnd.randint(0, H)
            d.line((0, y, W, y + rnd.randint(-4, 4) * SS), fill=(255, 255, 255, rnd.randint(4, 14)), width=SS)
    elif motif == "facets":
        for i in range(14):
            x = rnd.randint(0, W)
            d.polygon([(x, 0), (x + rnd.randint(40, 120) * SS, H), (x - rnd.randint(40, 120) * SS, H)],
                      fill=(255, 255, 255, rnd.randint(5, 16)))
    elif motif == "runes":
        for i in range(9):
            x, y = 60 * SS + i * 52 * SS, H // 2
            d.line((x, y - 18 * SS, x + 10 * SS, y + 18 * SS), fill=(190, 140, 255, 50), width=3 * SS)
            d.line((x + 10 * SS, y - 18 * SS, x, y + 4 * SS), fill=(190, 140, 255, 50), width=3 * SS)
    elif motif == "filigree":
        for cx in (34 * SS, W - 34 * SS):
            for r in (18, 28, 38):
                d.arc((cx - r * SS, H // 2 - r * SS, cx + r * SS, H // 2 + r * SS), 0, 360, fill=(240, 190, 90, 40), width=2 * SS)
    elif motif == "stripes":
        for y in range(0, H, 22 * SS):
            d.rectangle((0, y, W, y + 11 * SS), fill=(0, 0, 0, 60))
    elif motif == "brick":
        for row, y in enumerate(range(0, H, 26 * SS)):
            d.line((0, y, W, y), fill=(0, 0, 0, 70), width=2 * SS)
            for x in range(-(row % 2) * 30 * SS, W, 60 * SS):
                d.line((x, y, x, y + 26 * SS), fill=(0, 0, 0, 70), width=2 * SS)
    elif motif == "hazard":
        for x in range(-H, W, 44 * SS):
            d.polygon([(x, H), (x + 22 * SS, H), (x + 22 * SS + H, 0), (x + H, 0)], fill=(232, 190, 58, 70))
    elif motif == "wanted":
        from PIL import ImageFont
        f = ImageFont.truetype(os.path.join(SRC, "Oswald-Bold.ttf"), int(H * 0.62))
        d.text((W - 300 * SS, H * 0.12), "WANTED", font=f, fill=(255, 235, 200, 34))
        for x, y in [(14 * SS, 14 * SS), (W - 14 * SS, 14 * SS), (14 * SS, H - 14 * SS), (W - 14 * SS, H - 14 * SS)]:
            d.ellipse((x - 4 * SS, y - 4 * SS, x + 4 * SS, y + 4 * SS), fill=(20, 12, 6, 160))
    elif motif == "moon":
        cx, cy, r = W - 90 * SS, H // 2 - 6 * SS, 34 * SS
        d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=(240, 232, 200, 70))
        d.ellipse((cx - r + 14 * SS, cy - r - 6 * SS, cx + r + 14 * SS, cy + r - 6 * SS), fill=(0, 0, 0, 0))
        for x in range(W - 170 * SS, W - 10 * SS, 22 * SS):
            d.rectangle((x, 0, x + 5 * SS, H), fill=(0, 0, 0, 90))
    elif motif == "sunburst":
        cx, cy = W // 2, H + 40 * SS
        for i in range(24):
            a = math.radians(180 + i * 7.5)
            d.polygon([(cx, cy), (cx + math.cos(a - .05) * W, cy + math.sin(a - .05) * W),
                       (cx + math.cos(a + .05) * W, cy + math.sin(a + .05) * W)], fill=(255, 255, 255, 22))
        d.rectangle((0, H - 22 * SS, W, H - 12 * SS), fill=(150, 20, 30, 120))
    img = Image.alpha_composite(img, ov)
    # sheen band, grain, and the inner shadow that makes it a plate rather than a sticker
    band = vgrad(W, H // 2, (255, 255, 255, int(255 * sheen * 0.6)), (255, 255, 255, 0))
    img.alpha_composite(band, (0, 0))
    grain = noise(W, H, 0.22, key)
    gr = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    gr.putalpha(grain)
    img = Image.alpha_composite(img, gr)
    inner = mask_chamfer(W, H, R, inset=6 * SS).filter(ImageFilter.GaussianBlur(6 * SS))
    edge = ImageChops.subtract(m, inner)
    sh = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    sh.putalpha(edge.point(lambda v: int(v * 0.55)))
    img = Image.alpha_composite(img, sh)
    img.putalpha(m)
    return img.resize((PLATE_W, PLATE_H), Image.LANCZOS)


def frame(key, style, light, dark):
    W, H, R = PLATE_W * SS, PLATE_H * SS, PLATE_R * SS
    thick = {"line": 3, "rivets": 10, "rope": 10, "metal": 9, "gems": 11, "spikes": 10, "laurel": 9,
             "chain": 10, "barbed": 4}[style]
    outer = mask_chamfer(W, H, R)
    inner = mask_chamfer(W, H, R, inset=thick * SS)
    ring = ImageChops.subtract(outer, inner)
    img = vgrad(W, H, hexc(light), hexc(dark))
    if style in ("metal", "gems", "spikes", "laurel", "rivets"):
        # bevel: light on the upper edge, dark on the lower
        hi = ImageChops.subtract(outer, ImageChops.offset(outer, 0, 3 * SS))
        hl = Image.new("RGBA", (W, H), (255, 255, 255, 0))
        hl.putalpha(hi.point(lambda v: int(v * .7)))
        img = Image.alpha_composite(img, hl)
    if style == "rope":
        ov = Image.new("RGBA", (W, H), (0, 0, 0, 0))
        dr = ImageDraw.Draw(ov)
        for x in range(-H, W, 14 * SS):
            dr.line((x, 0, x + H, H), fill=(60, 40, 20, 110), width=4 * SS)
        img = Image.alpha_composite(img, ov)
    out = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    out.paste(img, (0, 0), ring)
    d = ImageDraw.Draw(out, "RGBA")
    if style == "rivets":
        for x in range(24 * SS, W - 20 * SS, 46 * SS):
            for y in (thick * SS // 2, H - thick * SS // 2):
                d.ellipse((x - 4 * SS, y - 4 * SS, x + 4 * SS, y + 4 * SS), fill=hexc("#A9AFB8"))
    if style == "chain":
        out = Image.new("RGBA", (W, H), (0, 0, 0, 0))
        d = ImageDraw.Draw(out, "RGBA")
        e = thick * SS // 2
        def link(x, y, horiz):
            a, b = (16 * SS, 7 * SS) if horiz else (7 * SS, 16 * SS)
            d.ellipse((x - a, y - b, x + a, y + b), outline=hexc(dark), width=6 * SS)
            d.ellipse((x - a, y - b, x + a, y + b), outline=hexc(light), width=3 * SS)
        for i, x in enumerate(range(R, W - R, 26 * SS)):
            link(x, e, i % 2 == 0); link(x, H - e, i % 2 == 0)
        for i, y in enumerate(range(R, H - R, 26 * SS)):
            link(e, y, i % 2 == 1); link(W - e, y, i % 2 == 1)
    if style == "barbed":
        d.line([(R, 3 * SS), (W - R, 3 * SS)], fill=hexc(light), width=2 * SS)
        d.line([(R, H - 3 * SS), (W - R, H - 3 * SS)], fill=hexc(light), width=2 * SS)
        for x in range(R + 10 * SS, W - R, 40 * SS):
            for y in (3 * SS, H - 3 * SS):
                d.line((x - 6 * SS, y - 6 * SS, x + 6 * SS, y + 6 * SS), fill=hexc(light), width=2 * SS)
                d.line((x - 6 * SS, y + 6 * SS, x + 6 * SS, y - 6 * SS), fill=hexc(light), width=2 * SS)
    if style == "gems":
        for x, y in [(W // 2, 0), (W // 2, H), (0, H // 2), (W, H // 2)]:
            s = 12 * SS
            d.polygon([(x, y - s), (x + s, y), (x, y + s), (x - s, y)], fill=hexc("#E8FBFF"), outline=hexc("#2A6A8E"))
    if style == "spikes":
        for cx, cy, sx, sy in [(0, 0, 1, 1), (W, 0, -1, 1), (0, H, 1, -1), (W, H, -1, -1)]:
            s = 26 * SS
            d.polygon([(cx, cy), (cx + sx * s, cy + sy * s * .35), (cx + sx * s * .35, cy + sy * s)], fill=hexc(light))
    if style == "laurel":
        def leaf(x, y, ang, size):
            # a pointed leaf: two arcs meeting at both ends, along `ang`
            ca, sa = math.cos(ang), math.sin(ang)
            pts = []
            for i in range(13):
                u = i / 12
                w = math.sin(u * math.pi) * size * 0.32
                pts.append((u * size, w))
            pts += [(u, -w) for u, w in reversed(pts)]
            return [(x + px * ca - py * sa, y + px * sa + py * ca) for px, py in pts]
        for side in (-1, 1):
            cx = W // 2 + side * (W // 2 - 30 * SS)
            stem = [(cx + side * math.sin(t * math.pi) * 10 * SS, H * (0.12 + 0.76 * t))
                    for t in [i / 20 for i in range(21)]]
            d.line(stem, fill=hexc(dark), width=3 * SS)
            for i in range(1, 8):
                x, y = stem[i * 20 // 8]
                for lean in (-1, 1):
                    ang = math.radians(-90 + lean * 50 + side * 10)
                    d.polygon(leaf(x, y, ang, 20 * SS), fill=hexc(light), outline=hexc(dark))
    return out.resize((PLATE_W, PLATE_H), Image.LANCZOS)


# ------------------------------------------------------------------ packs

GLYPHS.update({
    "x": ([[(6, 6), (18, 18)], [(18, 6), (6, 18)]], ()),
    "play": ([[(7, 4), (19, 12), (7, 20), (7, 4)]], ()),
    "gear": ([[(12, 1.5), (12, 4.5)], [(12, 19.5), (12, 22.5)], [(1.5, 12), (4.5, 12)], [(19.5, 12), (22.5, 12)],
              [(4.6, 4.6), (6.7, 6.7)], [(17.3, 17.3), (19.4, 19.4)], [(4.6, 19.4), (6.7, 17.3)], [(17.3, 6.7), (19.4, 4.6)]],
             ((12, 12, 6.5), (12, 12, 2.5))),
    "shield": ([[(12, 22), (4, 18), (4, 5), (12, 2), (20, 5), (20, 18), (12, 22)]], ()),
    "key": ([[(10.5, 13.5), (21, 3)], [(16, 8), (19, 11)], [(18.5, 5.5), (21, 8)]], ((7.5, 16.5, 4.5),)),
    "jump": ([[(6, 13), (12, 7), (18, 13)], [(6, 19), (12, 13), (18, 19)]], ()),
    "bag": ([[(5, 8), (19, 8), (20, 21), (4, 21), (5, 8)], [(9, 8)] + arc(12, 8, 3, 180, 360) + [(15, 8)]], ()),
    "user": ([], ((12, 8, 4.5),)),
    "trophy": ([[(7, 3), (17, 3), (17, 9)] + arc(12, 9, 5, 0, 180) + [(7, 9), (7, 3)], [(12, 14), (12, 18)],
                [(8, 21), (16, 21)], [(7, 5), (3, 5), (3, 7)] + arc(5.5, 7, 2.5, 180, 90), [(17, 5), (21, 5), (21, 7)]], ()),
})


class Pack:
    def __init__(self, name, kind, scene="", version=1):
        self.name, self.kind, self.scene, self.version = name, kind, scene, version
        self.out = os.path.join(ROOT, name)
        if os.path.isdir(self.out):
            shutil.rmtree(self.out)
        os.makedirs(os.path.join(self.out, "sprites"))
        self.sprites, self.fonts, self.colors = [], [], []

    def put(self, key, img, border=(0, 0, 0, 0)):
        path = "sprites/" + key.replace("/", "~") + ".png"
        img.save(os.path.join(self.out, path), optimize=True)
        self.sprites.append({"key": key, "file": path, "border": list(border)})

    def save(self):
        with open(os.path.join(self.out, "pack.json"), "w") as f:
            json.dump({"name": self.name, "kind": self.kind, "version": self.version, "scene": self.scene,
                       "fonts": self.fonts, "colors": self.colors, "sprites": self.sprites}, f, indent=2)
        return self.name, len(self.sprites)


# ------------------------------------------------------------------ the Yard style
#
# Why it looks the way it does: the first pass was a stock "mobile game" skin -- rounded dark
# cards, gold, glows, painted glossy icons -- and read as generated. This one is built out of
# the game's own world: a prison yard and a breakout. Chamfered steel and rivets, prison-orange
# paint, paper tags, a rubber stamp, hex nuts on the track, stencil type. One accent colour.

INK = (14, 15, 16)
PAPER = "#E9E2CF"

COLOURS = [("text", "#ECE7DA"), ("muted", "#A7A395"), ("faint", "#6F6C63"), ("amber", "#EB6A2B"),
           ("amberInk", "#1E0D04"), ("claimed", "#7FB069"), ("common", "#B9B5A8"), ("rare", "#6FB7D6"),
           ("legendary", "#E2A23B"), ("premiumStroke", "#E2A23B"), ("danger", "#D2461F"),
           ("scrim", "#07090D"), ("paper", PAPER), ("ink", "#16181A"), ("brass", "#D9A441"),
           ("crystal", "#63C7D3")]


def chamfer_poly(w, h, c, i=0):
    c = max(0.0, c - i * 0.4)
    return [(i + c, i), (w - 1 - i - c, i), (w - 1 - i, i + c), (w - 1 - i, h - 1 - i - c),
            (w - 1 - i - c, h - 1 - i), (i + c, h - 1 - i), (i, h - 1 - i - c), (i, i + c)]


def mask_chamfer(W, H, C, inset=0):
    m = Image.new("L", (W, H), 0)
    ImageDraw.Draw(m).polygon(chamfer_poly(W, H, C, inset), fill=255)
    return m


def streaks(W, H, seed, amount):
    rnd = random.Random(seed)
    n = Image.new("L", (max(2, W // 96), max(2, H // 3)))
    n.putdata([128 + int(rnd.gauss(0, 34)) for _ in range(n.width * n.height)])
    return n.resize((W, H), Image.BICUBIC).point(lambda v: int(abs(v - 128) * amount))


def specks(W, H, seed, amount, size=3):
    rnd = random.Random(seed)
    n = Image.new("L", (max(2, W // size), max(2, H // size)))
    n.putdata([max(0, int(rnd.gauss(0, 60))) for _ in range(n.width * n.height)])
    return n.resize((W, H), Image.NEAREST).filter(ImageFilter.GaussianBlur(1)).point(lambda v: int(v * amount))


def layer(img, colour, alpha_mask):
    lay = Image.new("RGBA", img.size, colour[:3] + (0,))
    lay.putalpha(alpha_mask)
    return Image.alpha_composite(img, lay)


def metal(w, h, c, top, bottom, outline=INK + (255,), edge=46, lip=0, lip_col=(0, 0, 0, 110),
          rivets=0, grain=0.32, wear=0.0, seed="m"):
    W, H, C = w * SS, h * SS, c * SS
    m = mask_chamfer(W, H, C)
    img = vgrad(W, H, top, bottom)
    img = layer(img, (255, 255, 255), streaks(W, H, seed, grain))
    if wear:
        img = layer(img, (0, 0, 0), specks(W, H, seed + "w", wear))
    if lip:
        band = Image.new("L", (W, H), 0)
        ImageDraw.Draw(band).rectangle((0, H - lip * SS, W, H), fill=255)
        img = layer(img, lip_col, ImageChops.multiply(band, m).point(lambda v: v * lip_col[3] // 255))
    inner = mask_chamfer(W, H, C, inset=2 * SS)
    rim = ImageChops.subtract(inner, ImageChops.offset(inner, 0, 2 * SS))
    img = layer(img, (255, 255, 255), rim.point(lambda v: v * edge // 255))
    ring = ImageChops.subtract(m, mask_chamfer(W, H, C, inset=2 * SS))
    img = layer(img, outline, ring.point(lambda v: v * outline[3] // 255))
    if rivets:
        ov = Image.new("RGBA", (W, H), (0, 0, 0, 0))
        d = ImageDraw.Draw(ov)
        r, k = rivets * SS, C * 0.5 + 7 * SS
        for x, y in [(k, k), (W - k, k), (k, H - k), (W - k, H - k)]:
            d.ellipse((x - r, y - r + SS, x + r, y + r + SS), fill=(0, 0, 0, 120))
            d.ellipse((x - r, y - r, x + r, y + r), fill=(150, 152, 150, 255))
            d.ellipse((x - r * .5, y - r * .6, x + r * .2, y - r * .1), fill=(225, 225, 220, 255))
        img = Image.alpha_composite(img, ov)
    img.putalpha(ImageChops.multiply(img.getchannel("A"), m))
    return img.resize((w, h), Image.LANCZOS)


def paper_tag(w, h, c=5):
    W, H, C = w * SS, h * SS, c * SS
    m = mask_chamfer(W, H, C)
    img = vgrad(W, H, hexc("#EFE9D8"), hexc("#DCD2BB"))
    img = layer(img, (120, 100, 60), specks(W, H, "paper", 0.18, 2))
    ring = ImageChops.subtract(m, mask_chamfer(W, H, C, inset=SS))
    img = layer(img, (120, 104, 74), ring.point(lambda v: v * 160 // 255))
    img.putalpha(m)
    return img.resize((w, h), Image.LANCZOS)


def stamp(text, w=200, h=110, colour=(208, 70, 31), tilt=None):
    """A rubber stamp: double box, grit, a tilt. Rotated with room to spare, so nothing is cut."""
    tilt = tilt if tilt is not None else (-11 if w < 300 else -5)
    W, H = w * SS, h * SS
    ov = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(ov)
    d.rectangle((6 * SS, 6 * SS, W - 6 * SS, H - 6 * SS), outline=255, width=5 * SS)
    d.rectangle((14 * SS, 14 * SS, W - 14 * SS, H - 14 * SS), outline=255, width=2 * SS)
    from PIL import ImageFont
    f = ImageFont.truetype(os.path.join(SRC, "Oswald-Bold.ttf"), int(H * 0.52))
    tw = d.textlength(text, font=f)
    bb = f.getbbox(text)
    d.text(((W - tw) / 2, (H - (bb[3] - bb[1])) / 2 - bb[1]), text, font=f, fill=255)
    grit = specks(W, H, "stamp", 1.6, 4).point(lambda v: 255 if v < 90 else 0)
    ov = ImageChops.multiply(ov, grit)
    img = Image.new("RGBA", (W, H), colour + (0,))
    img.putalpha(ov.point(lambda v: v * 225 // 255))
    img = img.rotate(tilt, resample=Image.BICUBIC, expand=True)
    return img.resize((img.width // SS, img.height // SS), Image.LANCZOS)


def nut(size, face_top, face_bottom, hole=True, ring=None, ring_w=0):
    W = size * SS
    img = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    cx = cy = W / 2
    R = W * 0.47
    hexp = [(cx + R * math.cos(math.radians(30 + 60 * i)), cy + R * math.sin(math.radians(30 + 60 * i))) for i in range(6)]
    m = Image.new("L", (W, W), 0)
    ImageDraw.Draw(m).polygon(hexp, fill=255)
    body = vgrad(W, W, face_top, face_bottom)
    body.putalpha(m)
    img = Image.alpha_composite(img, body)
    d = ImageDraw.Draw(img)
    d.polygon(hexp, outline=INK + (255,), width=2 * SS)
    if ring:
        rr = R * 0.62
        d.ellipse((cx - rr, cy - rr, cx + rr, cy + rr), outline=ring, width=ring_w * SS)
    if hole:
        rh = R * 0.30
        d.ellipse((cx - rh, cy - rh, cx + rh, cy + rh), fill=INK + (255,))
    return img.resize((size, size), Image.LANCZOS)


def svg_icon(name, colour, size=256, shadow=True):
    import cairosvg, io
    src = open(os.path.join(SRC, "icons", name + ".svg")).read()
    src = src.replace('<path d="M0 0h512v512H0z"/>', "")
    src = src.replace('fill="#fff"', 'fill="%s"' % colour)
    png = cairosvg.svg2png(bytestring=src.encode(), output_width=size * 2, output_height=size * 2)
    icon = Image.open(io.BytesIO(png)).convert("RGBA").resize((size, size), Image.LANCZOS)
    if not shadow:
        return icon
    sh = Image.new("RGBA", icon.size, INK + (0,))
    sh.putalpha(icon.getchannel("A").point(lambda v: v * 170 // 255))
    out = Image.new("RGBA", icon.size, (0, 0, 0, 0))
    out.alpha_composite(sh, (5, 6))
    out.alpha_composite(icon)
    return trimmed(out, size, 0.04)


def outline(P, hw):
    """The outline of a thick polyline: mitred corners, square ends."""
    def unit(a, b):
        L = math.hypot(b[0] - a[0], b[1] - a[1]) or 1
        return (b[0] - a[0]) / L, (b[1] - a[1]) / L
    left, right = [], []
    for i, (x, y) in enumerate(P):
        if i == 0:
            ux, uy = unit(P[0], P[1]); x, y = x - ux * hw, y - uy * hw; nx, ny = -uy, ux
        elif i == len(P) - 1:
            ux, uy = unit(P[-2], P[-1]); x, y = x + ux * hw, y + uy * hw; nx, ny = -uy, ux
        else:
            ax, ay = unit(P[i - 1], P[i]); bx, by = unit(P[i], P[i + 1])
            mx, my = -(ay + by), ax + bx
            L = math.hypot(mx, my) or 1
            mx, my = mx / L, my / L
            cos = mx * -ay + my * ax
            s = min(1 / max(cos, 0.25), 3.0)
            nx, ny = mx * s, my * s
        left.append((x + nx * hw, y + ny * hw))
        right.append((x - nx * hw, y - ny * hw))
    return left + right[::-1]


def block_strokes(size, paths, width, colour=(255, 255, 255, 255), circles=()):
    """Glyphs cut like a stencil: heavy strokes, square ends, hard corners -- not the rounded
    hairline icon-font look."""
    W = size * SS
    k = W / 24.0
    img = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    hw = width * k / 2
    # Rings first: the punched centre must not cut the strokes inside them.
    for cx, cy, r in circles:
        d.ellipse(((cx - r - width / 2) * k, (cy - r - width / 2) * k, (cx + r + width / 2) * k, (cy + r + width / 2) * k), fill=colour)
        d.ellipse(((cx - r + width / 2) * k, (cy - r + width / 2) * k, (cx + r - width / 2) * k, (cy + r - width / 2) * k), fill=(0, 0, 0, 0))
    for pts in paths:
        P = [(x * k, y * k) for x, y in pts]
        closed = len(P) > 2 and P[0] == P[-1]
        if closed:
            d.polygon(P[:-1], fill=colour)
            continue
        d.polygon(outline(P, hw), fill=colour)
    return trimmed(img, W, 0.1).resize((size, size), Image.LANCZOS)


# Object glyphs are drawn silhouettes, the same family as the icons.
GLYPH_ICONS = {"lock": "lorc_padlock", "crown": "lorc_crown", "gear": "lorc_cog", "shield": "willdabeast_round-shield",
               "key": "lorc_skeleton-key", "bag": "lorc_knapsack", "user": "lorc_hood", "trophy": "delapouite_trophy-cup"}


RANK_METALS = {
    "bronze": ("#C08A5A", "#7A4A26"), "silver": ("#D3D7DA", "#8A9095"), "gold": ("#F0C45C", "#A9761E"),
    "platinum": ("#CFE7E2", "#7FA7A0"), "diamond": ("#9BE3F2", "#3C8FB0"), "master": ("#B79BE8", "#5B3E9A"),
    "grandmaster": ("#E8695C", "#8E2620"), "champion": ("#FFD36B", "#C0661A"),
}


def insignia(rank, size=256):
    """A sewn-on rank patch: a shield of the rank's metal, cut with chevrons and stars."""
    W = size * SS
    img = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    top, bottom = RANK_METALS[rank]
    if rank == "champion":
        lau = svg_icon("lorc_laurels", "#E2A23B", size, shadow=False)
        img.alpha_composite(lau.resize((W, W), Image.LANCZOS))
    s = W / 256.0
    shield = [(62 * s, 46 * s), (194 * s, 46 * s), (206 * s, 58 * s), (206 * s, 150 * s), (128 * s, 228 * s),
              (50 * s, 150 * s), (50 * s, 58 * s)]
    m = Image.new("L", (W, W), 0)
    ImageDraw.Draw(m).polygon(shield, fill=255)
    sh = Image.new("RGBA", (W, W), INK + (0,))
    sh.putalpha(ImageChops.offset(m, int(5 * s), int(7 * s)).point(lambda v: v * 150 // 255))
    img = Image.alpha_composite(img, sh)
    body = vgrad(W, W, hexc(top), hexc(bottom))
    body = layer(body, (255, 255, 255), streaks(W, W, rank, 0.25))
    body.putalpha(m)
    img = Image.alpha_composite(img, body)
    d = ImageDraw.Draw(img)
    inner = [(x + (128 * s - x) * 0.1, y + (130 * s - y) * 0.1) for x, y in shield]
    d.polygon(shield, outline=INK + (255,), width=int(5 * s))
    d.line(inner + [inner[0]], fill=(255, 255, 255, 90), width=int(3 * s))
    cut = (24, 22, 20, 230)
    chev = {"bronze": 1, "silver": 2, "gold": 3, "platinum": 3}.get(rank, 0)
    for i in range(chev):
        y = (150 - i * 30) * s
        d.polygon([(80 * s, y - 14 * s), (128 * s, y + 18 * s), (176 * s, y - 14 * s), (176 * s, y + 2 * s),
                   (128 * s, y + 34 * s), (80 * s, y + 2 * s)], fill=cut)
    if rank == "platinum":
        d.rectangle((84 * s, 66 * s, 172 * s, 78 * s), fill=cut)
    stars = {"diamond": 1, "master": 2, "grandmaster": 3}.get(rank, 0)

    def star(cx, cy, r):
        pts = []
        for k in range(10):
            a = math.radians(-90 + k * 36)
            rr = r if k % 2 == 0 else r * 0.42
            pts.append((cx + rr * math.cos(a), cy + rr * math.sin(a)))
        d.polygon(pts, fill=cut)
    if stars == 1:
        star(128 * s, 126 * s, 46 * s)
    elif stars == 2:
        star(100 * s, 120 * s, 30 * s); star(156 * s, 120 * s, 30 * s)
    elif stars == 3:
        star(128 * s, 98 * s, 26 * s); star(94 * s, 140 * s, 26 * s); star(162 * s, 140 * s, 26 * s)
    if rank == "champion":
        crown = svg_icon("lorc_crown", "#2A1606", int(120), shadow=False)
        img.alpha_composite(crown.resize((int(120 * s), int(120 * s)), Image.LANCZOS), (int(68 * s), int(66 * s)))
    return img.resize((size, size), Image.LANCZOS)


ICONS = {   # key -> (game-icons file, colour)
    "chest": ("delapouite_chest", PAPER), "chest.royal": ("lorc_locked-chest", "#E2A23B"),
    "coins": ("delapouite_two-coins", "#D9A441"), "crystals": ("lorc_crystal-growth", "#63C7D3"),
    "helm": ("lorc_visored-helm", PAPER), "swords": ("lorc_crossed-swords", PAPER),
    "axe": ("lorc_battle-axe", PAPER), "shield": ("willdabeast_round-shield", PAPER),
    "key": ("lorc_skeleton-key", PAPER), "pouch": ("lorc_swap-bag", "#D9A441"),
    "cup": ("delapouite_trophy-cup", "#D9A441"), "banner": ("delapouite_knight-banner", PAPER),
    "runner": ("lorc_hood", PAPER), "knockout": ("skoll_knockout", PAPER),
    "padlock": ("lorc_padlock", PAPER), "scroll": ("lorc_scroll-unfurled", PAPER),
    "shop": ("delapouite_shop", PAPER), "bag": ("lorc_knapsack", PAPER), "cog": ("lorc_cog", PAPER),
    "handcuffs": ("lorc_handcuffs", PAPER), "prisoner": ("delapouite_prisoner", PAPER),
    "sprint": ("lorc_sprint", PAPER), "open-chest": ("skoll_open-treasure-chest", PAPER),
    "crate.cell": ("delapouite_wooden-crate", "#C8975A"), "crate.contraband": ("delapouite_cargo-crate", "#6FB7D6"),
    "crate.strongbox": ("delapouite_strongbox", "#E2A23B"), "present": ("delapouite_present", "#E2A23B"),
    "price-tag": ("delapouite_price-tag", PAPER), "money-stack": ("delapouite_money-stack", "#D9A441"),
    "person": ("delapouite_person", PAPER), "histogram": ("delapouite_histogram", PAPER),
    "medal": ("lorc_medal", "#D9A441"), "calendar": ("delapouite_calendar", PAPER),
    "stopwatch": ("lorc_stopwatch", PAPER), "contract": ("delapouite_scroll-quill", PAPER),
}


def yard_background(w=1536, h=864):
    from PIL import ImageFont
    img = vgrad(w, h, hexc("#2A2D31"), hexc("#16181B"))
    img = layer(img, (0, 0, 0), specks(w, h, "concrete", 0.55, 24).filter(ImageFilter.GaussianBlur(18)))
    img = layer(img, (255, 255, 255), specks(w, h, "grain", 0.12, 2))
    ov = Image.new("L", (w, h), 0)
    d = ImageDraw.Draw(ov)
    f = ImageFont.truetype(os.path.join(SRC, "Oswald-Bold.ttf"), 300)
    d.text((w * 0.52, h * 0.18), "SECTOR 7", font=f, fill=255)
    img = layer(img, (255, 255, 255), ov.point(lambda v: v * 14 // 255))
    band = Image.new("RGBA", (w, 22), (0, 0, 0, 0))
    bd = ImageDraw.Draw(band)
    for x in range(-22, w + 22, 44):
        bd.polygon([(x, 22), (x + 22, 22), (x + 44, 0), (x + 22, 0)], fill=(232, 195, 58, 70))
    img.alpha_composite(band, (0, h - 22))
    return img


def core():
    p = Pack("Core", "core")
    steel_t, steel_b = hexc("#3A3E43"), hexc("#26292D")
    p.put("panel", metal(160, 160, 22, hexc("#2E3236", 250), hexc("#1C1F22", 250), rivets=5, seed="panel"), (52, 52, 52, 52))
    p.put("card.free", metal(96, 96, 14, steel_t, steel_b, seed="free"), (28, 28, 28, 28))
    p.put("card.premium", metal(96, 96, 14, hexc("#3A352C"), hexc("#221E18"), outline=hexc("#8A6A2E"), edge=60, seed="prem"), (28, 28, 28, 28))
    W = 96 * SS
    ring = ImageChops.subtract(mask_chamfer(W, W, 14 * SS), mask_chamfer(W, W, 14 * SS, inset=4 * SS))
    cl = Image.new("RGBA", (W, W), hexc("#EB6A2B")[:3] + (0,)); cl.putalpha(ring)
    p.put("card.claimable", cl.resize((96, 96), Image.LANCZOS), (28, 28, 28, 28))
    sel = Image.new("RGBA", (W, W), hexc(PAPER)[:3] + (0,)); sel.putalpha(ring)
    p.put("card.selected", sel.resize((96, 96), Image.LANCZOS), (28, 28, 28, 28))
    p.put("card.glow", glow(160, 160, 14, hexc("#EB6A2B", 170), 32, 9), (64, 64, 64, 64))
    p.put("tile.free", metal(64, 64, 10, hexc("#1B1D20"), hexc("#141618"), outline=(0, 0, 0, 200), edge=18, grain=0.15, seed="tile"), (18, 18, 18, 18))
    p.put("tile.premium", metal(64, 64, 10, hexc("#211C15"), hexc("#16120D"), outline=hexc("#5E4A22"), edge=22, grain=0.15, seed="tilep"), (18, 18, 18, 18))
    p.put("btn.primary", metal(96, 96, 16, hexc("#F07A3C"), hexc("#D2551F"), outline=hexc("#2A1206"), edge=80,
                               lip=6, lip_col=(110, 38, 10, 200), grain=0.18, wear=0.20, seed="orange"), (30, 30, 30, 30))
    p.put("btn.secondary", metal(96, 96, 16, hexc("#454A50"), hexc("#2C3034"), edge=50, lip=6, lip_col=(0, 0, 0, 120), seed="sec"), (30, 30, 30, 30))
    p.put("btn.green", metal(64, 64, 10, hexc("#8DBB6A"), hexc("#5E8A43"), outline=hexc("#162210"), edge=70, lip=4,
                             lip_col=(30, 50, 20, 180), grain=0.15, seed="green"), (20, 20, 20, 20))
    p.put("btn.blue", metal(96, 96, 16, hexc("#6FB7D6"), hexc("#3E7E9C"), outline=hexc("#0B1F2A"), edge=70, lip=6,
                            lip_col=(10, 40, 60, 200), grain=0.15, seed="blue"), (30, 30, 30, 30))
    p.put("pill", metal(64, 64, 12, hexc("#17191C", 235), hexc("#111315", 235), edge=20, grain=0.1, seed="pill"), (22, 22, 22, 22))
    p.put("tag.paper", paper_tag(96, 48), (16, 16, 16, 16))
    p.put("track", metal(32, 20, 6, hexc("#0D0E10"), hexc("#17191C"), edge=0, grain=0.05, seed="track"), (8, 8, 8, 8))
    p.put("fill", metal(32, 20, 6, hexc("#F07A3C"), hexc("#C9521F"), outline=hexc("#2A1206"), edge=70, grain=0.1, seed="fill"), (8, 8, 8, 8))
    p.put("fill.blue", metal(32, 20, 6, hexc("#7FC6E2"), hexc("#3E7E9C"), outline=hexc("#0B1F2A"), edge=70, grain=0.1, seed="fillb"), (8, 8, 8, 8))
    p.put("rarity", metal(32, 24, 5, (255, 255, 255, 255), (225, 225, 225, 255), outline=(0, 0, 0, 160), edge=0, grain=0.05, seed="rar"), (8, 8, 8, 8))
    p.put("dot.reached", nut(56, hexc("#F07A3C"), hexc("#C9521F")))
    p.put("dot.next", nut(56, hexc("#3A3E43"), hexc("#26292D"), ring=hexc("#EB6A2B"), ring_w=4))
    p.put("dot.locked", nut(56, hexc("#202326"), hexc("#16181A")))
    p.put("dot.white", disc(56, hexc("#FFFFFF"), hexc("#E6E6E6"), None, 0))
    p.put("badge.check", stamp("TAKEN"))
    p.put("badge.new", stamp("NEW", 190, 104, (235, 106, 43)))
    p.put("stamp.victory", stamp("VICTORY", 620, 190, (235, 106, 43)))
    p.put("stamp.defeat", stamp("DEFEAT", 620, 190, (178, 44, 30)))
    p.put("stamp.draw", stamp("DRAW", 520, 190, (214, 205, 182)))
    p.put("stamp.rankup", stamp("RANK UP", 360, 120, (226, 162, 59)))
    p.put("stamp.rankdown", stamp("RANK DOWN", 400, 120, (178, 44, 30)))
    p.put("stamp.done", stamp("DONE", 200, 104, (127, 176, 105)))
    for name, (paths, circles) in GLYPHS.items():
        if name in GLYPH_ICONS:
            p.put("glyph." + name, svg_icon(GLYPH_ICONS[name], "#FFFFFF", 96, shadow=False))
        else:
            p.put("glyph." + name, block_strokes(96, paths, 3.6, circles=circles))
    p.put("switch.on", metal(96, 52, 12, hexc("#F07A3C"), hexc("#C9521F"), outline=hexc("#2A1206"), edge=60, grain=0.12, seed="swon"), (22, 22, 22, 22))
    p.put("switch.off", metal(96, 52, 12, hexc("#141618"), hexc("#1C1F22"), edge=10, grain=0.1, seed="swoff"), (22, 22, 22, 22))
    p.put("knob", nut(64, hexc("#D9DCDC"), hexc("#8E9296"), hole=False))
    p.put("seg.on", metal(64, 64, 10, hexc("#F07A3C"), hexc("#C9521F"), outline=hexc("#2A1206"), edge=70, grain=0.12, seed="segon"), (18, 18, 18, 18))
    p.put("seg.off", metal(64, 64, 10, hexc("#1F2225"), hexc("#17191C"), edge=20, grain=0.1, seed="segoff"), (18, 18, 18, 18))
    p.put("edgefade", vgrad(4, 256, (16, 18, 20, 0), (16, 18, 20, 235)).rotate(90, expand=True))
    p.put("shade", vgrad(4, 256, (10, 11, 12, 90), (10, 11, 12, 200)))
    p.put("shade.bottom", vgrad(4, 256, (8, 9, 10, 0), (8, 9, 10, 240)))
    vig = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
    for y in range(256):
        for x in range(256):
            r = math.hypot((x - 127.5) / 127.5, (y - 127.5) / 127.5)
            vig.putpixel((x, y), (0, 0, 0, int(150 * min(1, max(0, (r - 0.5) / 0.65)) ** 1.4)))
    p.put("vignette", vig)
    p.put("bg.hall", yard_background())

    for key, (name, colour) in ICONS.items():
        p.put("icon." + key, svg_icon(name, colour))
    for rank in RANK_METALS:
        p.put("rank." + rank, insignia(rank))
    for key, (top, bottom, sheen, motif) in BANNERS.items():
        p.put(key, banner(key, top, bottom, sheen, motif))
    for key, (style, light, dark) in FRAMES.items():
        p.put(key, frame(key, style, light, dark))

    os.makedirs(os.path.join(p.out, "fonts"))
    for f in ("Oswald-Bold.ttf", "Oswald-SemiBold.ttf", "Rubik-Medium.ttf", "OFL.txt", "OFL-Oswald.txt"):
        shutil.copy(os.path.join(SRC, f), os.path.join(p.out, "fonts", f))
    p.fonts = [{"key": "display", "file": "fonts/Oswald-Bold.ttf"},
               {"key": "bold", "file": "fonts/Oswald-SemiBold.ttf"},
               {"key": "body", "file": "fonts/Rubik-Medium.ttf"}]
    p.colors = [{"key": k, "hex": v} for k, v in COLOURS]
    return p.save()


# The HUD is tinted at runtime -- bars by side, buttons and stick by the palette -- so it is
# drawn in VALUES: dark glass stays dark under any tint, white rims and fills take the colour.

def glass_disc(size, rim=5, fill_a=150):
    W = size * SS
    img = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    m = Image.new("L", (W, W), 0)
    ImageDraw.Draw(m).ellipse((0, 0, W - 1, W - 1), fill=255)
    body = vgrad(W, W, (40, 44, 52, fill_a), (14, 16, 22, fill_a + 40))
    body.putalpha(ImageChops.multiply(body.getchannel("A"), m))
    img = Image.alpha_composite(img, body)
    inner = Image.new("L", (W, W), 0)
    k = rim * SS
    ImageDraw.Draw(inner).ellipse((k, k, W - 1 - k, W - 1 - k), fill=255)
    ring = ImageChops.subtract(m, inner)
    rr = Image.new("RGBA", (W, W), (255, 255, 255, 0))
    rr.putalpha(ring.point(lambda v: int(v * 0.95)))
    img = Image.alpha_composite(img, rr)
    hl = Image.new("L", (W, W), 0)
    ImageDraw.Draw(hl).ellipse((W * .18, W * .08, W * .82, W * .46), fill=60)
    hl = ImageChops.multiply(hl.filter(ImageFilter.GaussianBlur(W * .05)), inner)
    hi = Image.new("RGBA", (W, W), (255, 255, 255, 0))
    hi.putalpha(hl)
    img = Image.alpha_composite(img, hi)
    return img.resize((size, size), Image.LANCZOS)


def dashed(w, h, r, dash=10, gap=7, width=3, alpha=220):
    W, H = w * SS, h * SS
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    fill = Image.new("RGBA", (W, H), (20, 23, 30, 90))
    fill.putalpha(ImageChops.multiply(fill.getchannel("A"), mask_rrect(W, H, r * SS)))
    img = Image.alpha_composite(img, fill)
    ring = ImageChops.subtract(mask_rrect(W, H, r * SS, inset=SS), mask_rrect(W, H, r * SS, inset=(1 + width) * SS))
    period = (dash + gap) * SS
    stripes = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(stripes)
    for i in range(-H, W + H, period):
        d.polygon([(i, 0), (i + dash * SS, 0), (i + dash * SS - H, H), (i - H, H)], fill=255)
    ring = ImageChops.multiply(ring, stripes)
    st = Image.new("RGBA", (W, H), (255, 255, 255, 0))
    st.putalpha(ring.point(lambda v: int(v * alpha / 255)))
    img = Image.alpha_composite(img, st)
    return img.resize((w, h), Image.LANCZOS)


def octagon(size, rim, fill_top, fill_bottom, rim_col=(255, 255, 255, 235), cut=0.29):
    """A touch button cut as an octagon -- a nut seen face on, not a glass bubble."""
    W = size * SS
    c = W * cut
    m = mask_chamfer(W, W, c)
    img = vgrad(W, W, fill_top, fill_bottom)
    img.putalpha(ImageChops.multiply(img.getchannel("A"), m))
    ring = ImageChops.subtract(m, mask_chamfer(W, W, c, inset=rim * SS))
    img = layer(img, rim_col, ring.point(lambda v: v * rim_col[3] // 255))
    bevel = ImageChops.subtract(mask_chamfer(W, W, c, inset=rim * SS), mask_chamfer(W, W, c, inset=(rim + 2) * SS))
    img = layer(img, (255, 255, 255), ImageChops.subtract(bevel, ImageChops.offset(bevel, 0, 2 * SS)).point(lambda v: v * 50 // 255))
    return img.resize((size, size), Image.LANCZOS)


def hazard(w, h, c, top, bottom, stripe=(0, 0, 0, 38), period=14):
    """A fill with faint diagonal stripes: tinted at runtime, it still reads as painted steel."""
    W, H = w * SS, h * SS
    m = mask_chamfer(W, H, c * SS)
    img = vgrad(W, H, top, bottom)
    st = Image.new("L", (W, H), 0)
    d = ImageDraw.Draw(st)
    P = period * SS
    for x in range(-H, W + H, P):
        d.polygon([(x, H), (x + P // 2, H), (x + P // 2 + H, 0), (x + H, 0)], fill=255)
    img = layer(img, stripe, st.point(lambda v: v * stripe[3] // 255))
    hi = Image.new("L", (W, H), 0)
    ImageDraw.Draw(hi).rectangle((0, 0, W, H * 0.35), fill=60)
    img = layer(img, (255, 255, 255), hi)
    img.putalpha(ImageChops.multiply(img.getchannel("A"), m))
    return img.resize((w, h), Image.LANCZOS)


def hud():
    """Drawn at twice the HUD's design size, in light values: HudView tints every piece."""
    p = Pack("Hud", "hud")
    X = 2
    p.put("hud/slot/frame", metal(64 * X, 64 * X, 12 * X, (40, 43, 47, 205), (20, 22, 25, 220),
                                  outline=(235, 235, 230, 235), edge=40, grain=0.18, seed="slot"), (24, 24, 24, 24))
    W = 64 * X * SS
    ring = ImageChops.subtract(mask_chamfer(W, W, 12 * X * SS, inset=SS), mask_chamfer(W, W, 12 * X * SS, inset=4 * SS))
    stripes = Image.new("L", (W, W), 0)
    d = ImageDraw.Draw(stripes)
    per = 18 * SS
    for i in range(-W, 2 * W, per):
        d.polygon([(i, 0), (i + per * 0.55, 0), (i + per * 0.55 - W, W), (i - W, W)], fill=255)
    dash = Image.new("RGBA", (W, W), (18, 20, 23, 0))
    dash.putalpha(mask_chamfer(W, W, 12 * X * SS).point(lambda v: v * 95 // 255))
    dash = layer(dash, (235, 235, 230), ImageChops.multiply(ring, stripes).point(lambda v: v * 210 // 255))
    p.put("hud/slot/frame-dashed", dash.resize((64 * X, 64 * X), Image.LANCZOS), (24, 24, 24, 24))
    g = mask_chamfer(88 * X * SS, 88 * X * SS, 26 * X * SS, inset=14 * X * SS).filter(ImageFilter.GaussianBlur(9 * X * SS))
    gl = Image.new("RGBA", g.size, (255, 255, 255, 0))
    gl.putalpha(g)
    p.put("hud/slot/glow", gl.resize((88 * X, 88 * X), Image.LANCZOS))
    sw = nut(44 * X, (255, 255, 255, 255), (214, 214, 210, 255), hole=False)
    sw = Image.alpha_composite(sw, block_strokes(44 * X, [[(6, 9), (17, 9)], [(14, 6), (17, 9), (14, 12)],
                                                           [(18, 15), (7, 15)], [(10, 12), (7, 15), (10, 18)]], 2.4, (28, 30, 33, 255)).resize((44 * X, 44 * X)))
    p.put("hud/slot/swap-arrow", sw)
    p.put("hud/bar/frame", metal(440 * X, 32 * X, 9 * X, (48, 51, 56, 235), (22, 24, 27, 240),
                                 outline=(235, 235, 230, 225), edge=50, grain=0.15, seed="barf"), (20, 20, 20, 20))
    p.put("hud/bar/fill", hazard(424 * X, 16 * X, 5 * X, (255, 255, 255, 255), (196, 196, 192, 255)), (12, 12, 12, 12))
    p.put("hud/pip", nut(36 * X, (255, 255, 255, 255), (205, 205, 200, 255), hole=False))
    p.put("hud/button/ring-154", octagon(154 * X, 5 * X, (30, 33, 37, 150), (12, 13, 15, 190)))
    p.put("hud/button/ring-130", octagon(130 * X, 5 * X, (30, 33, 37, 150), (12, 13, 15, 190)))
    p.put("hud/button/ring-101", octagon(116 * X, 4 * X, (30, 33, 37, 150), (12, 13, 15, 190)))
    p.put("hud/button/glyph-block", svg_icon("willdabeast_round-shield", "#FFFFFF", 48 * X, shadow=False))
    p.put("hud/button/glyph-action", svg_icon("lorc_skeleton-key", "#FFFFFF", 44 * X, shadow=False))
    p.put("hud/button/glyph-jump", block_strokes(46 * X, GLYPHS["jump"][0], 3.4))
    p.put("hud/joystick/ring", octagon(200 * X, 3 * X, (26, 28, 31, 70), (10, 11, 13, 110), (255, 255, 255, 200), cut=0.3))
    p.put("hud/joystick/knob", nut(68 * X, (255, 255, 255, 255), (208, 208, 204, 255), hole=False))
    # The kit in the five slots, as silhouettes from the same family as every other icon.
    for key, name in [("coif", "lorc_hood"), ("great-helm", "delapouite_closed-barbute"),
                      ("chainmail", "lorc_mail-shirt"), ("plate", "lorc_breastplate"),
                      ("club", "delapouite_wood-club"), ("sword", "lorc_broadsword"),
                      ("belt", "lorc_belt-buckles"), ("bandage", "lorc_bandage-roll")]:
        p.put("hud/icon/" + key, svg_icon(name, "#FFFFFF", 44 * X, shadow=False))
    return p.save()


ARENA_THEMES = {"Arena_Egypt": "temple", "Arena_Forest": "forest", "Arena_Mine": "mine",
                "Arena_Nordic fortress": "nordic", "Arena_Pirates": "pirates", "Arena_Sawmill": "sawmill"}


def loading():
    import paint_backdrops as PB
    p = Pack("Loading", "loading", "Assets/Scenes/Menu.unity")
    table = json.load(open(os.path.join(PB.OUT, "layers.json")))
    layers = sorted(table["layers"], key=lambda l: l["depth"])
    for scene, theme in ARENA_THEMES.items():
        PB.PHONE = 16 / 9
        img = PB.frame(theme, layers, H=720).convert("RGBA").resize((1280, 720), Image.LANCZOS)
        p.put("loading." + scene, img)
    return p.save()


def screen_pack(name, kind, scene="Assets/Scenes/Menu.unity"):
    return Pack(name, kind, scene).save()


def main():
    made = [core(), hud(), loading(),
            screen_pack("Settings", "settings"),
            screen_pack("TrophyRoad", "trophy-road"),
            screen_pack("Shop", "shop"),
            screen_pack("MainMenu", "main-menu")]
    for name, n in made:
        print(f"build_ui_pack: {name:10s} {n:3d} sprites")
    return 0


if __name__ == "__main__":
    sys.exit(main())
