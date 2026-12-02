#!/usr/bin/env python3
"""
Paint the parallax layers from painted sources, the way Worms does its backgrounds: present,
detailed, and sunk so far into the sky that the eye only just finds them.

The sources are painted strips with a transparent sky (backdrop_src/<theme>_<layer>.webp).
Each one is made to tile, set on the frame at the same height the old layers stood, then
graded toward the colour of THAT arena's sky at the horizon -- the far layer almost all the
way, the near one least. A cutout shader draws them at alpha 0.5.

    python3 paint_backdrops.py            every theme with sources
    python3 paint_backdrops.py nordic     one theme
    python3 paint_backdrops.py --preview  also write a framed preview per theme to /tmp
"""
import json
import os
import sys

from PIL import Image, ImageChops, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(HERE, "backdrop_src")
OUT = os.path.join(HERE, "..", "..", "Gulag runners", "Assets", "_Game", "Effects", "Backdrops")

# The sky behind each arena at 0-12 degrees above the horizon, sampled from its skybox
# texture (Fantasy Skybox FREE). The layers converge on this, so a layer is only ever a
# denser patch of the sky it stands in. The two night skies are lifted a little: graded all
# the way to a near-black sky, the layers would vanish rather than recede.
SKY = {
    "nordic":  (130, 190, 216),   # FS013 Day Sunless
    "forest":  (137, 212, 243),   # FS000 Day 03 Sunless
    "sawmill": (108, 166, 197),   # FS013 Day
    "pirates": (104, 130, 145),   # FS003 Rainy
    # The mine is a cavern: its far layer is the rock wall and covers the whole frame, so
    # what the layers recede into is the lamp-lit dust in the air, not the rain outside.
    "mine":    (70, 58, 48),
    "temple":  (28, 74, 128),     # FS000 Night 02 Moonless, lifted from (9, 58, 114)
}

# How much sky each layer takes, how much colour it keeps, how soft it is (px at 2048 wide),
# and where its median crest sits as a fraction down the frame (the old layers' measured
# crests were 0.36 / 0.48 / 0.62).
HAZE = {"far": 0.80, "mid": 0.64, "near": 0.48}
KEEP_SAT = {"far": 0.35, "mid": 0.50, "near": 0.65}
SOFT = {"far": 3.0, "mid": 2.0, "near": 1.2}
# Where the painting sits in the frame, as fractions down it: its highest point and the
# bottom edge of the source. The far range stays low and small, the near trees reach highest
# -- the same order the old layers stood in, a little lower, as Worms keeps its skyline low.
TOP = {"far": 0.27, "mid": 0.33, "near": 0.37}
BASE = {"far": 0.60, "mid": 0.74, "near": 0.92}
PHONE = 19.5 / 9   # the frame the previews are drawn at

# The cavern wall fills the frame and runs off its top, so nothing of the sky shows -- and
# being the whole back of the scene rather than a ridge in the distance, it keeps more of
# itself than a far layer would, or the cave is one flat brown.
PLACE = {("mine", "far"): (-0.60, 0.80)}
HAZE_FOR = {("mine", "far"): 0.58}
FOG = {"far": 0.55, "mid": 0.50, "near": 0.45}    # extra sky toward the bottom of the layer

BAND = 0.10        # crossfade band for the seam, as a share of the source width


def smoothstep(e0, e1, x):
    t = min(1.0, max(0.0, (x - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)


def profile(alpha, x0, x1):
    """The crest row of each column from x0 to x1: where the silhouette starts."""
    w, h = alpha.size
    px = alpha.load()
    out = []
    for x in range(x0, x1):
        y = 0
        while y < h and px[x, y] < 128:
            y += 1
        out.append(y)
    return out


def seamless(img):
    """A window of the strip whose right end crossfades into the pixels just left of its start.

    Picked where the two silhouettes already agree, so the band is a morph between two
    similar skylines rather than a ghost of one over the other.
    """
    w, h = img.size
    band = int(w * BAND)
    alpha = img.getchannel("A")
    crest = profile(alpha, 0, w)
    best = None
    for s in range(band, w // 3, 8):
        for length in range(int(w * 0.72), w - s + 1, 8):
            tail = crest[s + length - band:s + length]
            head = crest[s - band:s]
            cost = sum(abs(a - b) for a, b in zip(tail, head)) / band
            if best is None or cost < best[0]:
                best = (cost, s, length)
    _, s, length = best

    out = img.crop((s, 0, s + length, h)).convert("RGBA")
    lead = img.crop((s - band, 0, s, h)).convert("RGBA")
    o, l = out.load(), lead.load()
    for x in range(band):
        t = smoothstep(0.0, 1.0, x / (band - 1))
        ox = length - band + x
        for y in range(h):
            a = o[ox, y]
            b = l[x, y]
            pa, pb = a[3] / 255.0, b[3] / 255.0
            al = pa * (1 - t) + pb * t
            if al <= 0:
                o[ox, y] = (0, 0, 0, 0)
                continue
            rgb = tuple(int(round((a[i] * pa * (1 - t) + b[i] * pb * t) / al)) for i in range(3))
            o[ox, y] = rgb + (int(round(al * 255)),)
    return out, best[0]


def wrapped(img, op, w):
    """Apply op to a tiling image as the GPU will see it: with its own other edge beside
    each edge. Resampling and blurring both read past the border, and without this they
    read nothing there, so the two edges came out a few levels apart -- a seam twice a
    quad."""
    tri = Image.new(img.mode, (img.width * 3, img.height))
    for k in range(3):
        tri.paste(img, (k * img.width, 0))
    out = op(tri)
    third = out.width // 3
    return out.crop((third, 0, third + w, out.height))


def texel(layer, w, h):
    """Metres per texel across and down: the quad is not square in texels, and a painting
    has to be squashed by the difference or a round tower turns into an oval one."""
    mx = layer["metres_wide"] / (layer["tiles"] * w)
    my = layer["metres_high"] / h
    return mx, my


def place(strip, layer, w, h, theme=None):
    """Size the painting by how much of the FRAME it should cover, then repeat it across.

    Scaling the strip to the texture width instead made one tree half a screen tall: a
    tile is 1.6 screens wide, so the whole panorama was stretched over a screen and a half.
    """
    name = layer["name"]
    cover, top = layer["screens_high"], layer["screens_top"]
    row = lambda d: (d - top) / cover * h
    a = strip.getchannel("A").point(lambda v: 255 if v >= 128 else 0)
    high = a.getbbox()[1]
    top_d, base_d = PLACE.get((theme, name), (TOP[name], BASE[name]))
    s = (row(base_d) - row(top_d)) / (strip.height - high)
    mx, my = texel(layer, w, h)
    natural = strip.width * s * my / mx
    copies = max(1, round(w / natural))
    piece = strip.resize((w // copies, max(1, int(round(strip.height * s)))), Image.LANCZOS)
    dy = int(round(row(top_d) - high * s))

    # Laid side by side at whole-pixel widths, then the row stretched to exactly w: three
    # copies of 682 px leave two empty columns at the edge of a 2048 texture, and those two
    # columns are a seam every 1.6 screens.
    row_img = Image.new("RGBA", (piece.width * copies, piece.height), (0, 0, 0, 0))
    for k in range(copies):
        row_img.alpha_composite(piece, (k * piece.width, 0))
    if row_img.width != w:
        row_img = wrapped(row_img, lambda im: im.resize((im.width * w // row_img.width,
                                                       piece.height), Image.LANCZOS), w)
    canvas = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    if dy >= 0:
        canvas.alpha_composite(row_img, (0, dy))
    else:
        canvas.alpha_composite(row_img.crop((0, -dy, w, row_img.height)), (0, 0))
    # Ground all the way down: whatever is below the painted base repeats its last solid row.
    bottom = dy + piece.height
    if bottom < h:
        base = canvas.crop((0, bottom - 2, w, bottom - 1)).resize((w, h - bottom))
        canvas.alpha_composite(base, (0, bottom))
    crest = int(round(row((top_d + base_d) / 2)))
    return canvas, crest


def grade(img, theme, layer, crest_row):
    sky = SKY[theme]
    w, h = img.size
    name = layer["name"]
    haze, keep, fog = HAZE[name], KEEP_SAT[name], FOG[name]
    haze = HAZE_FOR.get((theme, name), haze)

    # Blurred PREMULTIPLIED, or the colour of the transparent pixels -- white, in these
    # sources -- bleeds into the edge and every silhouette gets a pale outline.
    a0 = img.getchannel("A")
    pm = ImageChops.multiply(img.convert("RGB"), Image.merge("RGB", (a0, a0, a0)))
    blur = ImageFilter.GaussianBlur(SOFT[name])
    pm = wrapped(pm, lambda im: im.filter(blur), w)
    alpha = wrapped(a0, lambda im: im.filter(blur), w)
    src, a_px = pm.load(), alpha.load()

    out = Image.new("RGBA", (w, h))
    o = out.load()
    for y in range(h):
        mist = haze + (1 - haze) * fog * smoothstep(crest_row, h, y)
        for x in range(w):
            a = a_px[x, y]
            if a == 0:
                o[x, y] = sky + (0,)
                continue
            r, g, b = (c * 255.0 / a for c in src[x, y])
            lum = 0.299 * r + 0.587 * g + 0.114 * b
            r, g, b = (lum + (c - lum) * keep for c in (r, g, b))
            # No rim toward the sky. It was tried: the skybox is darker above the horizon
            # than at it, so a rim graded to the horizon colour drew a pale outline round
            # every tall silhouette. At this much haze a crisp edge is already quiet, and
            # Worms keeps its distant skylines crisp too.
            k = mist
            o[x, y] = (int(r + (sky[0] - r) * k), int(g + (sky[1] - g) * k),
                       int(b + (sky[2] - b) * k), a)
    return out


def paint(theme, layers, preview=False):
    made = []
    for layer in layers:
        name = layer["name"]
        src = os.path.join(SRC, f"{theme}_{name}.webp")
        if not os.path.exists(src):
            return None
        w, h = layer["pixels"]
        raw = Image.open(src).convert("RGBA")
        # The painted sources carry a one-pixel pale fringe where their background was cut
        # away; graded toward the sky it became a light outline on every ridge. One pixel
        # of alpha off the rim takes it with it.
        raw.putalpha(raw.getchannel("A").filter(ImageFilter.MinFilter(3)))
        strip, cost = seamless(raw)
        placed, crest = place(strip, layer, w, h, theme)
        final = grade(placed, theme, layer, crest)
        final.save(os.path.join(OUT, f"bg_{theme}_{name}.png"), optimize=True)
        made.append(f"{name} (seam {cost:.1f} px)")
    if preview:
        frame(theme, layers).save(f"/tmp/backdrop_{theme}.png")
    return made


def frame(theme, layers, H=720):
    """What a phone sees: the sky, then far to near, at each layer's own scale."""
    W = int(H * PHONE)
    sky = SKY[theme]
    im = Image.new("RGBA", (W, H))
    px = im.load()
    for y in range(H):
        for x in range(W):
            px[x, y] = sky + (255,)
    for layer in sorted(layers, key=lambda l: -l["depth"]):
        art = Image.open(os.path.join(OUT, f"bg_{theme}_{layer['name']}.png")).convert("RGBA")
        w, h = art.size
        mx, my = texel(layer, w, h)
        frame_px_high = h / layer["screens_high"]
        across = int(PHONE * frame_px_high * my / mx)
        strip = Image.new("RGBA", (across, h))
        for x in range(0, across, w):
            strip.alpha_composite(art, (x, 0))
        strip.putalpha(strip.getchannel("A").point(lambda v: 255 if v >= 128 else 0))
        strip = strip.resize((W, int(layer["screens_high"] * H)), Image.BILINEAR)
        im.alpha_composite(strip, (0, int(layer["screens_top"] * H)))
    return im.convert("RGB")


def main(argv):
    preview = "--preview" in argv
    wanted = [a for a in argv if not a.startswith("--")] or list(SKY)
    table = json.load(open(os.path.join(OUT, "layers.json")))
    layers = sorted(table["layers"], key=lambda l: l["depth"])
    for theme in wanted:
        made = paint(theme, layers, preview)
        print(f"{theme:8s} " + (", ".join(made) if made else "no painted sources, left as it is"))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
