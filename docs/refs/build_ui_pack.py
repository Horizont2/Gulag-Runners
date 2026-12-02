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
    "arrow-left": ([[(12, 19), (5, 12), (12, 5)], [(19, 12), (5, 12)]], ()),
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
}


def noise(w, h, amount, seed):
    rnd = random.Random(seed)
    n = Image.new("L", (w // 4, h // 4))
    n.putdata([128 + int(rnd.gauss(0, 40)) for _ in range(n.width * n.height)])
    n = n.resize((w, h), Image.BICUBIC).filter(ImageFilter.GaussianBlur(2))
    return n.point(lambda v: int(abs(v - 128) * amount))


def banner(key, top, bottom, sheen, motif):
    W, H, R = PLATE_W * SS, PLATE_H * SS, PLATE_R * SS
    m = mask_rrect(W, H, R)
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
    inner = mask_rrect(W, H, R, inset=6 * SS).filter(ImageFilter.GaussianBlur(6 * SS))
    edge = ImageChops.subtract(m, inner)
    sh = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    sh.putalpha(edge.point(lambda v: int(v * 0.55)))
    img = Image.alpha_composite(img, sh)
    img.putalpha(m)
    return img.resize((PLATE_W, PLATE_H), Image.LANCZOS)


def frame(key, style, light, dark):
    W, H, R = PLATE_W * SS, PLATE_H * SS, PLATE_R * SS
    thick = {"line": 3, "rivets": 10, "rope": 10, "metal": 9, "gems": 11, "spikes": 10, "laurel": 9}[style]
    outer = mask_rrect(W, H, R)
    inner = mask_rrect(W, H, R, inset=thick * SS)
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


# ------------------------------------------------------------------ the trophy road pack

def build_trophy_road():
    out = os.path.join(ROOT, "TrophyRoad")
    if os.path.isdir(out):
        shutil.rmtree(out)
    os.makedirs(os.path.join(out, "sprites"))
    os.makedirs(os.path.join(out, "fonts"))
    sprites = []

    def put(key, img, border=(0, 0, 0, 0)):
        path = f"sprites/{key}.png"
        img.save(os.path.join(out, path), optimize=True)
        sprites.append({"key": key, "file": path, "border": list(border)})

    slate, slate_lo = hexc("#30384A"), hexc("#222836")
    put("panel", plate(128, 128, 32, hexc("#2A3142", 245), hexc("#171B25", 245), hexc("#3A4256"), 2), (40, 40, 40, 40))
    put("card.free", plate(96, 96, 24, slate, slate_lo, hexc("#3A4256"), 2), (32, 32, 32, 32))
    put("card.premium", plate(96, 96, 24, hexc("#4A3420"), hexc("#2A1C11"), hexc("#C98B3C", 230), 2), (32, 32, 32, 32))
    put("card.claimable", plate(96, 96, 24, (0, 0, 0, 0), (0, 0, 0, 0), hexc("#FFD07A"), 3, light=0), (32, 32, 32, 32))
    put("card.glow", glow(160, 160, 24, hexc("#F2AD42", 200), 32, 10), (64, 64, 64, 64))
    put("tile.free", plate(64, 64, 16, hexc("#1B202B"), hexc("#12151C"), None, 0, light=0,
                           shade=(0, 0, 0, 0), shade_h=0), (22, 22, 22, 22))
    put("tile.premium", plate(64, 64, 16, hexc("#2C1E12"), hexc("#1A120B"), None, 0, light=0), (22, 22, 22, 22))
    put("btn.primary", plate(96, 96, 22, hexc("#FFC867"), hexc("#E0782C"), hexc("#FFE2A8", 140), 2, light=0.35,
                             shade=hexc("#7A3A0E", 90), shade_h=6), (34, 34, 34, 34))
    put("btn.secondary", plate(96, 96, 22, hexc("#3A4256"), hexc("#2A3040"), hexc("#525C75"), 2, light=0.10,
                               shade=hexc("#000000", 90), shade_h=6), (34, 34, 34, 34))
    put("btn.green", plate(64, 64, 14, hexc("#5FD49A"), hexc("#2E9E67"), None, 0, light=0.25,
                           shade=hexc("#000000", 70), shade_h=4), (22, 22, 22, 22))
    put("pill", plate(64, 64, 32, hexc("#10131A", 225), hexc("#10131A", 225), hexc("#3A4256"), 2, light=0.06), (31, 31, 31, 31))
    put("track", plate(32, 20, 9, hexc("#0D1016"), hexc("#141821"), hexc("#3A4256"), 2, light=0), (9, 9, 9, 9))
    put("fill", plate(32, 20, 9, hexc("#FFC867"), hexc("#E0782C"), None, 0, light=0.35), (9, 9, 9, 9))
    put("rarity", plate(32, 24, 8, (255, 255, 255, 255), (230, 230, 230, 255), None, 0, light=0), (8, 8, 8, 8))
    put("dot.reached", disc(56, hexc("#FFD27A"), hexc("#E0782C"), halo=hexc("#F2AD42", 150)))
    put("dot.next", disc(56, hexc("#10131A"), hexc("#10131A"), hexc("#F2AD42"), 4, halo=hexc("#F2AD42", 110)))
    put("dot.locked", disc(56, hexc("#10131A"), hexc("#10131A"), hexc("#3A4256"), 3, halo=None))
    put("badge.check", Image.alpha_composite(disc(64, hexc("#6BE0A6"), hexc("#2E9E67"), hexc("#0E2A1D"), 3),
                                             strokes(64, *GLYPHS["check"][:1], 3.4, (236, 239, 245, 255))
                                             .resize((64, 64))))
    for name, (paths, circles) in GLYPHS.items():
        put("glyph." + name, strokes(96, paths, 2.6, circles=circles))
    put("edgefade", vgrad(4, 256, (13, 16, 22, 0), (13, 16, 22, 235)).rotate(90, expand=True))
    put("shade", vgrad(4, 256, (11, 14, 20, 140), (11, 14, 20, 225)))
    vig = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
    for y in range(256):
        for x in range(256):
            r = math.hypot((x - 127.5) / 127.5, (y - 127.5) / 127.5)
            vig.putpixel((x, y), (0, 0, 0, int(140 * min(1, max(0, (r - 0.55) / 0.6)) ** 1.5)))
    put("vignette", vig)
    put("bg.hall", Image.open(os.path.join(SRC, "hall.webp")).convert("RGBA"))

    names_a = ["chest", "chest.royal", "coins", "crystals", "helm", "swords", "axe", "shield",
               "key", "pouch", "cup", "banner"]
    for name, img in zip(names_a, cells(Image.open(os.path.join(SRC, "icons_a.webp")).convert("RGBA"), 4, 3)):
        put("icon." + name, trimmed(img, 256))
    for name, img in zip(["runner", "knockout", "padlock", "scroll"],
                         runs(Image.open(os.path.join(SRC, "icons_b.webp")).convert("RGBA"))):
        put("icon." + name, trimmed(img, 256))
    for name, img in zip(["bronze", "silver", "gold", "diamond", "champion"],
                         runs(Image.open(os.path.join(SRC, "emblems_a.webp")).convert("RGBA"))):
        put("rank." + name, trimmed(img, 256, 0.02))
    for name, img in zip(["platinum", "master", "grandmaster"],
                         runs(Image.open(os.path.join(SRC, "emblems_b.webp")).convert("RGBA"))):
        put("rank." + name, trimmed(img, 256, 0.02))

    for key, (top, bottom, sheen, motif) in BANNERS.items():
        put(key, banner(key, top, bottom, sheen, motif))
    for key, (style, light, dark) in FRAMES.items():
        put(key, frame(key, style, light, dark))

    for f in ("Rubik-Black.ttf", "Rubik-Bold.ttf", "Rubik-Medium.ttf", "OFL.txt"):
        shutil.copy(os.path.join(SRC, f), os.path.join(out, "fonts", f))

    pack = {
        "name": "TrophyRoad",
        "kind": "trophy-road",
        "version": 1,
        "scene": "Assets/Scenes/Menu.unity",
        "fonts": [{"key": "display", "file": "fonts/Rubik-Black.ttf"},
                  {"key": "bold", "file": "fonts/Rubik-Bold.ttf"},
                  {"key": "body", "file": "fonts/Rubik-Medium.ttf"}],
        "colors": [{"key": k, "hex": v} for k, v in [
            ("text", "#ECEFF5"), ("muted", "#9AA3B5"), ("faint", "#6A7387"), ("amber", "#F2AD42"),
            ("amberInk", "#2A1606"), ("claimed", "#4CC38A"), ("common", "#BCC6CC"),
            ("rare", "#4DC6FA"), ("legendary", "#FF8A3D"), ("premiumStroke", "#C98B3C")]],
        "sprites": sprites,
    }
    with open(os.path.join(out, "pack.json"), "w") as f:
        json.dump(pack, f, indent=2)
    return out, len(sprites)


def main():
    out, n = build_trophy_road()
    print(f"build_ui_pack: TrophyRoad -> {os.path.relpath(out, os.path.join(HERE, '..', '..'))} ({n} sprites)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
