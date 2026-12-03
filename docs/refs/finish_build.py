#!/usr/bin/env python3
"""
Weapon finishes as the arena draws them.

Every weapon in the pack is coloured from one atlas: a column of wood, three of steel, white,
and red. A finish is that atlas with the STEEL columns repainted -- the blade goes gold, bone or
frosted, the grip stays wood -- and a material that wears it. The catalogue's weapon items point
at their material, and the arena swaps it onto the weapon in the hand.

    python3 finish_build.py
"""
import hashlib
import os
import re
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import item_art  # noqa: E402

ASSETS = os.path.join(HERE, "..", "..", "Gulag runners", "Assets")
PACK = os.path.join(ASSETS, "ThirdParty", "FlexUnit", "MedievalWeaponPack")
ATLAS = os.path.join(PACK, "Textures", "Color_Atlas1.png")
ATLAS_MAT = os.path.join(PACK, "Materials", "Atlas.mat")
ATLAS_GUID = "9e21f6b2368074fa08acb998932cd77f"
OUT = os.path.join(ASSETS, "_Game", "Materials", "Finishes")
CATALOGUE = os.path.join(ASSETS, "_Game", "Shop", "Cosmetics.asset")

# metallic, smoothness: what the surface does with light
SURFACE = {
    "weapon.bone": (0.0, 0.25), "weapon.riverstone": (0.0, 0.1), "weapon.goldleaf": (0.8, 0.6),
    "weapon.obsidian": (0.1, 0.9), "weapon.frost": (0.4, 0.75), "weapon.champion": (0.85, 0.7),
    "weapon.rusted": (0.2, 0.08), "weapon.copper": (0.8, 0.5), "weapon.blued": (0.7, 0.6),
    "weapon.bloodsteel": (0.7, 0.55), "weapon.jade": (0.0, 0.7), "weapon.verdigris": (0.3, 0.2),
    "weapon.charred": (0.0, 0.05), "weapon.moonsilver": (0.9, 0.8),
}


def guid(name):
    return hashlib.md5(("gulag-runners/finish/" + name).encode()).hexdigest()


def write(path, text):
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def lerp(a, b, t):
    return tuple(int(round(a[i] + (b[i] - a[i]) * t)) for i in range(3))


def atlas_for(fid):
    light, dark = (item_art.hexc(c)[:3] for c in item_art.FINISHES[fid][:2])
    deep = tuple(int(c * 0.5) for c in dark)
    shine = lerp(light, (255, 255, 255), 0.45)
    src = Image.open(ATLAS).convert("RGBA")
    out = src.copy()
    px, po = src.load(), out.load()
    for y in range(src.height):
        for x in range(16, 64):                       # the three steel columns
            r, g, b, a = px[x, y]
            lum = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0
            if lum < 0.45:
                c = lerp(deep, dark, lum / 0.45)
            elif lum < 0.8:
                c = lerp(dark, light, (lum - 0.45) / 0.35)
            else:
                c = lerp(light, shine, (lum - 0.8) / 0.2)
            po[x, y] = c + (a,)
    return out


def main():
    os.makedirs(OUT, exist_ok=True)
    if not os.path.exists(OUT + ".meta"):
        write(OUT + ".meta", f"fileFormatVersion: 2\nguid: {guid('folder')}\nfolderAsset: yes\nDefaultImporter:\n"
                             "  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n")
    tex_meta = open(ATLAS + ".meta", encoding="utf-8").read()
    mat_src = open(ATLAS_MAT, encoding="utf-8").read()
    cat = open(CATALOGUE, encoding="utf-8").read()
    made = 0
    for fid, (metal, smooth) in SURFACE.items():
        name = fid.replace("weapon.", "Finish_")
        png = os.path.join(OUT, name + ".png")
        atlas_for(fid).save(png, optimize=True)
        tg, mg = guid(name + ".png"), guid(name + ".mat")
        write(png + ".meta", re.sub(r"guid: \w+", "guid: " + tg, tex_meta, count=1))
        mat = mat_src.replace(ATLAS_GUID, tg).replace("  m_Name: Atlas\n", f"  m_Name: {name}\n")
        mat = re.sub(r"(\n    - _Metallic: )[\d.]+", r"\g<1>%g" % metal, mat)
        mat = re.sub(r"(\n    - _Smoothness: )[\d.]+", r"\g<1>%g" % smooth, mat)
        mat = re.sub(r"(\n    - _Glossiness: )[\d.]+", r"\g<1>%g" % smooth, mat)
        write(os.path.join(OUT, name + ".mat"), mat)
        write(os.path.join(OUT, name + ".mat.meta"),
              f"fileFormatVersion: 2\nguid: {mg}\nNativeFormatImporter:\n  externalObjects: {{}}\n"
              "  mainObjectFileID: 2100000\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n")
        # the catalogue's item points at it
        ref = "{fileID: 2100000, guid: %s, type: 2}" % mg
        block = re.search(r"\n  - id: %s\n(?:    .*\n)*" % re.escape(fid), cat + "\n")
        if block:
            body = block.group(0)
            new = re.sub(r"    material: .*\n", f"    material: {ref}\n", body) if "    material:" in body \
                else body.rstrip("\n") + f"\n    material: {ref}\n"
            cat = cat.replace(body, new, 1)
        made += 1
    write(CATALOGUE, cat.rstrip("\n") + "\n")
    print(f"finish_build: {made} finishes, atlas and material each, in {os.path.relpath(OUT, ASSETS)}")


if __name__ == "__main__":
    main()
