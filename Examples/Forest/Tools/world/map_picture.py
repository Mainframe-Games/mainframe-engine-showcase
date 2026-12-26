#!/usr/bin/env python3
"""Draws the map that M shows (Forest/Src/Menu/WorldMap.cs) from the land's own map, and its icons.

Run it after `just forest-land` (that recipe does). Needs numpy, scipy and Pillow.

    python3 Examples/Forest/Tools/world/map_picture.py
"""

import json
import math
import pathlib

import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy import ndimage

ROOT = pathlib.Path(__file__).resolve().parents[2]
WORLD, OUT = ROOT / "Assets/Worlds", ROOT / "Assets/UI/map"
SIDE = 2048  # pixels of the picture

INK, PAPER = (24, 30, 26), (247, 243, 230)


def smooth(a, b, v):
    t = np.clip((v - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def land():
    file = json.loads((WORLD / "forest-land.mfres").read_text())
    props = file["props"]
    low, high = props["HeightMin"], props["HeightMax"]
    height = np.asarray(Image.open(WORLD / "forest-land.map/height.png")).astype(np.float32) / 65535 * (high - low) + low
    water = np.asarray(Image.open(WORLD / "forest-land.map/water.png")).astype(np.float32) / 65535 * (high - low) + low
    side = height.shape[0] - 1
    height, water = height[:side, :side], water[:side, :side]
    step = 8192 / side

    # Light from the north-west, as on every printed map, from the shapes of 60 m and those of 10 m.
    shade = np.zeros_like(height)
    for blur, share in ((8, 0.55), (1.2, 0.45)):
        dz, dx = np.gradient(ndimage.gaussian_filter(height, blur), step)
        dx, dz = dx * 1.5, dz * 1.5
        shade += share * (0.72 + 0.5 * dx + 0.5 * dz) / np.sqrt(1 + dx * dx + dz * dz)
    slope = np.hypot(*np.gradient(ndimage.gaussian_filter(height, 1.5), step))

    stops = [0, 3, 7, 60, 260, 420, 560, 660, 900]
    colors = np.array([(232, 219, 180), (226, 212, 170), (172, 184, 124), (138, 160, 100), (124, 146, 96), (158, 160, 122), (170, 164, 150), (226, 228, 228), (250, 250, 250)], np.float32)
    ground = np.stack([np.interp(height, stops, colors[:, c]) for c in range(3)], -1)
    rock = (smooth(0.75, 1.15, slope) * smooth(6, 14, height))[..., None]
    ground += (np.array((150, 144, 134), np.float32) - ground) * rock * 0.85
    ground *= np.clip(shade / 0.72, 0.35, 1.3)[..., None]

    for metres, dark in ((25, 0.06), (100, 0.16)):  # contour lines
        level = height / metres
        near = np.abs(level - np.round(level)) * metres / np.maximum(slope * step, 0.25)
        line = np.clip(1.0 - near, 0, 1) * (height > 8) * smooth(1.6, 0.6, slope if metres == 25 else slope * 0.7)
        ground *= (1 - dark * line)[..., None]

    # The sea goes darker with its depth, with a pale rim along the shore.
    sea = smooth(0.35, -0.35, height)[..., None]
    depth = np.stack([np.interp(-height, (0, 6, 25, 80), c) for c in ((138, 96, 66, 48), (190, 158, 122, 94), (192, 176, 150, 124))], -1)
    ground = ground * (1 - sea) + depth * sea
    lake = ndimage.gaussian_filter(((water > low) & (water > height)).astype(np.float32), 0.8)[..., None]
    ground = ground * (1 - lake) + np.array((84, 140, 164), np.float32) * lake

    picture = Image.fromarray(np.clip(ground, 0, 255).astype(np.uint8)).resize((SIDE, SIDE), Image.LANCZOS)
    rivers = Image.new("L", (SIDE * 2, SIDE * 2))
    draw, scale = ImageDraw.Draw(rivers), SIDE * 2 / 8192
    for reference in props["Rivers"]:
        points = file["resources"][reference["res"]]["props"]["Points"]
        points = [points[i:i + 12] for i in range(0, len(points), 12)]
        for a, b in zip(points, points[1:]):
            wide = max(min(b[10] * scale * 1.2, 22), 2.5)
            draw.line((a[0] * scale, a[2] * scale, b[0] * scale, b[2] * scale), 255, round(wide))
    river = rivers.resize((SIDE, SIDE), Image.LANCZOS)
    picture.paste((84, 140, 164), mask=river)
    return picture


def icon(draw):
    """A white sign on a round dark plate, drawn eight times as large. `draw(pen, fill, line)` has 0..64 on both axes."""
    k, side = 8, 64
    image = Image.new("RGBA", (side * k, side * k))
    pen = ImageDraw.Draw(image)
    pen.ellipse((2 * k, 2 * k, 62 * k, 62 * k), PAPER + (255,))
    pen.ellipse((5 * k, 5 * k, 59 * k, 59 * k), INK + (255,))

    def fill(*points, color=PAPER):
        pen.polygon([(x * k, y * k) for x, y in points], color + (255,))

    def line(*points, width=3.4, color=PAPER):
        pen.line([(x * k, y * k) for x, y in points], color + (255,), round(width * k), joint="curve")
        for x, y in points:
            r = width * k / 2 - 1
            pen.ellipse((x * k - r, y * k - r, x * k + r, y * k + r), color + (255,))

    def disc(x, y, r, color=PAPER):
        pen.ellipse(((x - r) * k, (y - r) * k, (x + r) * k, (y + r) * k), color + (255,))

    draw(fill, line, disc)
    return image.resize((side, side), Image.LANCZOS)


def wave(y, x0=16, x1=48, high=2.6, turns=2):
    return [(x0 + (x1 - x0) * i / 40, y - high * math.sin(i / 40 * turns * math.tau)) for i in range(41)]


def cabin(fill, line, disc):
    fill((32, 14), (51, 31), (46, 31), (46, 48), (18, 48), (18, 31), (13, 31))
    fill((28, 48), (28, 36), (36, 36), (36, 48), color=INK)


def beach(fill, line, disc):
    fill((14, 29), (18, 21), (26, 16), (35, 16), (43, 21), (47, 29))
    line((31, 24), (37, 44), width=2.6)
    line(*wave(47, 15, 49, 2.0), width=3)


def cave(fill, line, disc):
    fill((12, 47), (17, 29), (25, 19), (35, 16), (44, 24), (52, 47))
    fill((23, 47), (24, 37), (29, 31), (35, 31), (40, 37), (41, 47), color=INK)


def waterfall(fill, line, disc):
    line((14, 19), (27, 19), width=4)
    for x, low in ((26, 41), (33, 44), (40, 41)):
        line((x, 20), (x, low))
    line((26, 19), (40, 19))
    line(*wave(49, 18, 48, 1.8), width=3)


def lake(fill, line, disc):
    for y in (24, 33, 42):
        line(*wave(y))


def tower(fill, line, disc):
    fill((32, 12), (45, 21), (19, 21))
    fill((22, 21), (42, 21), (42, 31), (22, 31))
    fill((26, 23.5), (38, 23.5), (38, 28), (26, 28), color=INK)
    line((25, 31), (19, 50), width=3)
    line((39, 31), (45, 50), width=3)
    line((23, 39), (43, 49), width=2)
    line((41, 39), (21, 49), width=2)


def mine(fill, line, disc):
    line((19, 47), (41, 25), width=4)
    line((45, 47), (23, 25), width=4)
    line((29, 17), (38, 21), (44, 27), (48, 36), width=4)
    line((35, 17), (26, 21), (20, 27), (16, 36), width=4)


def fishing(fill, line, disc):
    pts = [(16 + 26 * t, 32 - 10 * math.sin(math.pi * t) ** 0.8) for t in [i / 20 for i in range(21)]]
    fill(*pts, *[(x, 64 - y) for x, y in reversed(pts)])
    fill((38, 32), (51, 22), (48, 32), (51, 42))
    disc(23, 29.5, 1.9, INK)


def camp(fill, line, disc):
    fill((32, 16), (51, 46), (13, 46))
    fill((32, 28), (40, 46), (24, 46), color=INK)
    line((32, 17), (35, 12), width=2.4)
    line((32, 17), (29, 12), width=2.4)


def shack(fill, line, disc):
    fill((14, 32), (31, 16), (33, 23), (38, 22), (50, 33), (45, 34), (45, 48), (37, 48), (36, 41), (31, 38), (28, 48), (19, 48), (19, 33))
    line((40, 17), (47, 24), width=2.6)


def stones(fill, line, disc):
    fill((14, 47), (15, 27), (21, 25), (24, 47))
    fill((40, 47), (43, 25), (49, 27), (50, 47))
    fill((27, 47), (28, 31), (35, 29), (37, 47))
    fill((13, 24), (31, 18), (51, 22), (50, 17), (31, 13), (14, 19))


def summit(fill, line, disc):
    fill((10, 47), (29, 18), (37, 30), (41, 25), (54, 47))
    fill((23.5, 27), (29, 18), (34.4, 26.5), (31, 30), (28.6, 27), (26, 30.5), color=INK)
    fill((26.5, 24.5), (29, 20.6), (31.6, 24.6), (29, 24))


def arrow():
    """The player: it points north."""
    k, side = 8, 64
    image = Image.new("RGBA", (side * k, side * k))
    pen = ImageDraw.Draw(image)
    shape = [(32, 5), (52, 55), (32, 44), (12, 55)]
    pen.polygon([(x * k, y * k) for x, y in shape], INK + (255,))
    pen.line([(x * k, y * k) for x, y in [*shape, shape[0], shape[1]]], INK + (255,), 5 * k, joint="curve")
    pen.polygon([(32 * k, 11 * k), (47 * k, 49 * k), (32 * k, 40 * k), (17 * k, 49 * k)], (255, 122, 48, 255))
    return image.resize((side, side), Image.LANCZOS)


if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    land().save(OUT / "land.jpg", quality=90, subsampling=0)
    for sign in (cabin, beach, cave, waterfall, lake, tower, mine, fishing, camp, shack, stones, summit):
        icon(sign).save(OUT / f"{sign.__name__}.png")
    arrow().save(OUT / "you.png")
