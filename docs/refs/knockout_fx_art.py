#!/usr/bin/env python3
"""
The particles the knockout effects are made of, in the UI's poster style: flat white shapes with
an ink outline, so a particle's start colour tints the shape and leaves the outline dark.

    python3 knockout_fx_art.py
"""
import hashlib
import math
import os
import sys

from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from item_art import Pen, hexc, INK  # noqa: E402

OUT = os.path.join(HERE, "..", "..", "Gulag runners", "Assets", "_Game", "Effects", "Knockouts", "Textures")
WHITE = (255, 255, 255, 255)
SIZE = 128


def guid(name):
    return hashlib.md5(("gulag-runners/knockout-fx/" + name).encode()).hexdigest()


def puff():
    pen = Pen(SIZE)
    for x, y, r in ((8.0, 14.0, 5.0), (16.0, 14.0, 5.0), (12.0, 9.0, 6.0)):
        pen.circle(x, y, r, WHITE)
    return pen.done(shadow=None, pad=0.04)


def spark():
    pen = Pen(SIZE)
    pen.star(12, 12, 10, WHITE, points=4, inner=0.22)
    return pen.done(shadow=None, pad=0.04)


def star():
    pen = Pen(SIZE)
    pen.star(12, 12.6, 10, WHITE, points=5, inner=0.45)
    return pen.done(shadow=None, pad=0.04)


def coin():
    pen = Pen(SIZE)
    pen.circle(12, 12, 9.5, hexc("#F2C14E"))
    pen.ring(12, 12, 6.6, 1.0, hexc("#B9852A"))
    pen.dot(9.2, 8.8, 1.6, hexc("#FFF0B0"))
    return pen.done(shadow=None, pad=0.04)


def paper():
    pen = Pen(SIZE)
    pen.poly([(5, 3), (19, 3), (19, 21), (5, 21)], hexc("#F1E9D6"))
    pen.line([(8, 6.5), (16, 6.5)], 1.4, INK)
    pen.dot(12, 13.5, 3.4, hexc("#D2461F"))
    pen.line([(8, 18.4), (16, 18.4)], 0.8, hexc("#8A8170"))
    return pen.done(shadow=None, pad=0.04)


def feather():
    pen = Pen(SIZE)
    pts = []
    for t in range(13):
        u = t / 12
        pts.append((12 + math.sin(u * math.pi) * 4.6, 2 + u * 20))
    for t in range(12, -1, -1):
        u = t / 12
        pts.append((12 - math.sin(u * math.pi) * 4.0, 2 + u * 20))
    pen.poly(pts, WHITE)
    pen.line([(12, 4), (12, 23)], 0.6, hexc("#B9B2A2"))
    return pen.done(shadow=None, pad=0.04)


def flake():
    pen = Pen(SIZE)
    pen.star(12, 12, 10.5, WHITE, points=6, inner=0.32, turn=0)
    pen.dot(12, 12, 2.0, hexc("#CFE8F2"))
    return pen.done(shadow=None, pad=0.04)


def drop():
    pen = Pen(SIZE)
    pts = [(12, 2)]
    for t in range(0, 181, 15):
        a = math.radians(t)
        pts.append((12 + math.cos(a) * 6.5, 15 + math.sin(a) * 6.5))
    pen.poly(pts + [(5.5, 15)], WHITE)
    pen.dot(9.6, 14.2, 1.6, hexc("#E8F6FF"))
    return pen.done(shadow=None, pad=0.04)


def flame():
    pen = Pen(SIZE)
    pen.poly([(12, 1.5), (16.5, 9), (18.5, 15), (16.5, 20.5), (12, 22.5), (7.5, 20.5), (5.5, 15), (7.5, 9)], WHITE)
    pen.poly([(12, 9), (14.6, 14), (14, 19), (12, 20.4), (10, 19), (9.4, 14)], hexc("#FFF4C8"), outline=False)
    return pen.done(shadow=None, pad=0.04)


SHAPES = dict(puff=puff, spark=spark, star=star, coin=coin, paper=paper, feather=feather, flake=flake,
              drop=drop, flame=flame)

META = """fileFormatVersion: 2
guid: {guid}
TextureImporter:
  internalIDToNameTable: []
  externalObjects: {{}}
  serializedVersion: 13
  mipmaps:
    mipMapMode: 0
    enableMipMap: 1
    sRGBTexture: 1
    linearTexture: 0
    fadeOut: 0
    borderMipMap: 0
    mipMapsPreserveCoverage: 0
    alphaTestReferenceValue: 0.5
    mipMapFadeDistanceStart: 1
    mipMapFadeDistanceEnd: 3
  bumpmap:
    convertToNormalMap: 0
    externalNormalMap: 0
    heightScale: 0.25
    normalMapFilter: 0
    flipGreenChannel: 0
  isReadable: 0
  streamingMipmaps: 0
  streamingMipmapsPriority: 0
  vTOnly: 0
  ignoreMipmapLimit: 0
  grayScaleToAlpha: 0
  generateCubemap: 6
  cubemapConvolution: 0
  seamlessCubemap: 0
  textureFormat: 1
  maxTextureSize: 256
  textureSettings:
    serializedVersion: 2
    filterMode: 1
    aniso: 1
    mipBias: 0
    wrapU: 1
    wrapV: 1
    wrapW: 1
  nPOTScale: 1
  lightmap: 0
  compressionQuality: 50
  spriteMode: 0
  spriteExtrude: 1
  spriteMeshType: 1
  alignment: 0
  spritePivot: {{x: 0.5, y: 0.5}}
  spritePixelsToUnits: 100
  spriteBorder: {{x: 0, y: 0, z: 0, w: 0}}
  spriteGenerateFallbackPhysicsShape: 1
  alphaUsage: 1
  alphaIsTransparency: 1
  spriteTessellationDetail: -1
  textureType: 0
  textureShape: 1
  singleChannelComponent: 0
  flipbookRows: 1
  flipbookColumns: 1
  maxTextureSizeSet: 0
  compressionQualitySet: 0
  textureFormatSet: 0
  ignorePngGamma: 0
  applyGammaDecoding: 0
  swizzle: 50462976
  cookieLightType: 0
  platformSettings:
  - serializedVersion: 4
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 256
    resizeAlgorithm: 0
    textureFormat: -1
    textureCompression: 1
    compressionQuality: 50
    crunchedCompression: 0
    allowsAlphaSplitting: 0
    overridden: 0
    ignorePlatformSupport: 0
    androidETC2FallbackOverride: 0
    forceMaximumCompressionQuality_BC6H_BC7: 0
  spriteSheet:
    serializedVersion: 2
    sprites: []
    outline: []
    customData:
    physicsShape: []
    bones: []
    spriteID:
    internalID: 0
    vertices: []
    indices:
    edges: []
    weights: []
    secondaryTextures: []
    spriteCustomDataEntries: []
    nameFileIdTable: {{}}
  mipmapLimitGroupName:
  pSDRemoveMatte: 0
  userData:
  assetBundleName:
  assetBundleVariant:
"""

FOLDER = """fileFormatVersion: 2
guid: {guid}
folderAsset: yes
DefaultImporter:
  externalObjects: {{}}
  userData:
  assetBundleName:
  assetBundleVariant:
"""


def folder(path, key):
    os.makedirs(path, exist_ok=True)
    if not os.path.exists(path + ".meta"):
        with open(path + ".meta", "w", newline="\n") as f:
            f.write(FOLDER.format(guid=guid(key)))


MAT_TEMPLATE = os.path.join(HERE, "..", "..", "Gulag runners", "Assets", "ThirdParty", "Rain Particles", "Materials",
                            "Rain Sprite.mat")


def material(name, tex_guid):
    """URP Particles/Unlit, alpha-blended, no soft particles (they need the depth texture)."""
    mat = open(MAT_TEMPLATE, encoding="utf-8").read()
    mat = mat.replace("  m_Name: Rain Sprite\n", f"  m_Name: fx_{name}\n")
    mat = mat.replace("155f67fd8750f8e4e83c8efb1731f3a0", tex_guid)
    mat = mat.replace("  - _FADING_ON\n", "").replace("  - _SOFTPARTICLES_ON\n", "")
    mat = mat.replace("    - _SoftParticlesEnabled: 1\n", "    - _SoftParticlesEnabled: 0\n")
    return mat


def main():
    effects = os.path.dirname(os.path.dirname(OUT))
    folder(effects, "folder:Effects")
    folder(os.path.dirname(OUT), "folder:Knockouts")
    folder(OUT, "folder:Textures")
    for name, draw in SHAPES.items():
        path = os.path.join(OUT, f"fx_{name}.png")
        draw().save(path, optimize=True)
        if not os.path.exists(path + ".meta"):
            with open(path + ".meta", "w", newline="\n") as f:
                f.write(META.format(guid=guid(name)))
        mat_path = os.path.join(os.path.dirname(OUT), f"fx_{name}.mat")
        with open(mat_path, "w", newline="\n") as f:
            f.write(material(name, guid(name)))
        if not os.path.exists(mat_path + ".meta"):
            with open(mat_path + ".meta", "w", newline="\n") as f:
                f.write(f"fileFormatVersion: 2\nguid: {guid('mat:' + name)}\nNativeFormatImporter:\n"
                        "  externalObjects: {}\n  mainObjectFileID: 2100000\n  userData: \n"
                        "  assetBundleName: \n  assetBundleVariant: \n")
    print(f"knockout_fx_art: {len(SHAPES)} particle textures and materials in {os.path.relpath(OUT, os.path.join(HERE, '..', '..'))}")


if __name__ == "__main__":
    main()
