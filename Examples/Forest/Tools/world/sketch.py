#!/usr/bin/env python3
"""Draws the sketch of the Forest's world: the large shapes only, a height every 8 m, as a 16-bit PNG.

The recipe (Forest/Src/World/Land/ForestLand.cs) starts from it, and the engine's erosion, rivers and small shapes do
the rest. Run it after a change to a place below, then `just forest-land`. Needs numpy, scipy and Pillow.

    python3 Examples/Forest/Tools/world/sketch.py [--preview out.jpg]

Places are in metres of the world: x east, z south, (0, 0) in the middle, the sea at height 0.
"""

import argparse
import pathlib

import numpy as np
from PIL import Image
from scipy import ndimage

SIZE, STEP = 8192, 8
SIDE = SIZE // STEP + 1
CORNER = -4224.0  # of the land, along x and z (TerrainWorld.Corner)
LOW, HIGH = -80.0, 1000.0  # black and white (ForestLand.SketchLow, SketchHigh)
OUT = pathlib.Path(__file__).resolve().parents[2] / "Assets/Worlds/forest-sketch.png"

axis = CORNER + np.arange(SIDE) * STEP
X, Z = np.meshgrid(axis, axis)


def smooth(a, b, v):
    t = np.clip((v - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def noise(width, seed, octaves=4, rough=0.5):
    """Soft noise about -1..1 whose largest shapes are `width` metres wide."""
    total, all_, share = np.zeros((SIDE, SIDE)), 0.0, 1.0
    for octave in range(octaves):
        cells = max(int(SIZE / width * 2**octave) + 4, 5)
        grid = np.random.default_rng(seed * 101 + octave).uniform(-1, 1, (cells, cells))
        at = np.linspace(1, 1 + SIZE / width * 2**octave, SIDE)
        total += share * ndimage.map_coordinates(grid, np.meshgrid(at, at, indexing="ij"), order=3, mode="nearest")
        all_ += share
        share *= rough
    return total / all_ * 1.6


def ridges(width, seed, octaves=5):
    """Ranges with sharp crests that bend and branch, 0..1."""
    total, all_, share, above = np.zeros((SIDE, SIDE)), 0.0, 1.0, 1.0
    for octave in range(octaves):
        n = noise(width / 2**octave, seed + octave * 7, 1) / 1.6
        crest = 1 - np.minimum(np.sqrt(n * n + 0.0008 * (1 + octave**2)) * 1.45, 1)
        crest = crest**2
        total += share * crest * above
        all_ += share
        above = above * smooth(-0.1, 0.55, crest)
        share *= 0.5
    height = np.clip(total / all_ * 1.35, 0, 1.2) - 0.1
    height = 0.5 * (height + np.sqrt(height * height + 0.004)) / 0.9  # the floors go over into the slopes
    return height * (0.45 + 0.7 * height)


def near(x, z, radius, soft):
    """1 within `radius` of a place, 0 beyond `radius + soft`."""
    return 1 - smooth(radius, radius + soft, np.hypot(X - x, Z - z))


def towards(land, height, weight):
    return land + (height - land) * weight


def draw():
    # The coast runs from north to south, with a wide bay in the middle: the main beach.
    coast = -2350 + 330 * noise(2600, 1, 3) + 90 * noise(700, 2, 3)
    coast = coast + 420 * np.exp(-(((Z - 150) / 780) ** 2))  # the bay
    coast = coast - 520 * np.exp(-(((Z + 1350) / 420) ** 2))  # the north head, with the sea cave
    coast = coast - 420 * np.exp(-(((Z - 1900) / 480) ** 2))  # the south head
    inland = X - coast
    bay = np.exp(-(((Z - 150) / 700) ** 2))

    # Land: a plain behind the beach, hills, then the mountains in the east and north.
    hills = 0.5 + 0.5 * noise(900, 3, 4)
    land = 4 + 0.028 * np.maximum(inland, 0) + (70 * hills + 80 * ridges(1300, 40, 4)) * smooth(150, 1500, inland)
    heads = np.exp(-(((Z + 1350) / 380) ** 2)) + np.exp(-(((Z - 1900) / 420) ** 2))
    land += 62 * np.clip(heads, 0, 1) * smooth(25, 120, inland) * (0.75 + 0.25 * noise(300, 4, 3))
    high = smooth(900, 3300, X + 0.45 * np.maximum(-Z - 400, 0) * smooth(-1200, 200, X) + 380 * noise(1800, 5, 3))
    land += high * (90 + 440 * ridges(1900, 6))

    # The lake lies in a wide hollow before the mountains, and its river runs west to the bay.
    # It is a bowl here: the erosion fills it with soil up to where it runs over, and the lake is dug into that.
    from_lake = np.hypot((X - 420) / 1.25, Z - 380) + 70 * noise(500, 13, 3)
    land = towards(land, 34 + 27 * np.clip(from_lake / 330, 0, 1.6) ** 2, (1 - smooth(300, 760, from_lake)) * 0.97)
    way = np.array([(3300, -300), (2500, 60), (1800, 40), (1330, 170), (1000, 260), (420, 380), (-120, 470), (-620, 330), (-1080, 420), (-1500, 560), (-1980, 640), (-2300, 660)], float)
    beds = np.array([420, 270, 190, 152, 92, 58, 53, 41, 27, 13, 1.5, -4], float)
    distance, bed = along(way, beds)
    valley = 1 - smooth(30, 380, distance + 60 * noise(400, 8, 3))
    land = np.where(land > bed, towards(land, bed + 0.1 * distance, valley * 0.93), land)

    # The ledge that the river falls over, east of the lake: 45 m within a few steps.
    ledge = near(1330, 170, 190, 160)
    line = X - 1205 + 26 * noise(160, 9, 3)
    land = towards(land, np.where(line > 0, np.maximum(land, bed + 20), land), ledge)
    land = land + ledge * 26 * smooth(-4, 4, line) - ledge * 14 * smooth(4, -30, line)

    # Hills to walk over, a few minutes each, but not on the beach.
    land += 13 * noise(280, 14, 4) * (0.35 + 0.65 * smooth(-0.3, 0.4, noise(1500, 15, 2))) * smooth(130, 420, inland)

    # Meadow round the cabin, on a low rise between the bay and the lake.
    land = towards(land, 33 + 2 * noise(180, 10, 2), near(-1130, -60, 75, 190) * 0.93)
    # A lone peak for the lookout tower.
    land += 210 * np.exp(-((np.hypot(X + 330, Z + 1050) / 330) ** 2)) * (0.9 + 0.1 * noise(200, 11, 3))
    # The stones stand on a bare round hill in the south.
    land = towards(land, 118 - 0.00055 * np.hypot(X + 520, Z - 1720) ** 2, near(-520, 1720, 90, 330) * 0.9)

    # Under the sea: a shelf, then deep. The bay is a flat beach, the heads are cliffs.
    slope = 0.035 + 0.05 * (1 - bay)
    shore = np.where(inland > 0, inland * slope, inland * slope * 0.9)
    land = np.where(inland > 0, np.minimum(land, shore + np.maximum(inland - (40 + 70 * bay), 0) * (0.25 + 2.2 * np.clip(heads, 0, 1))), np.maximum(-64, shore - 6 * smooth(0, 900, -inland)))
    # No land's end at the edge of the map in the west; the mountains go on in the east.
    return ndimage.gaussian_filter(land, 0.7)


def along(points, values):
    """Metres to a bent line, and the value of the nearest place on it."""
    best, value = np.full((SIDE, SIDE), 1e9), np.zeros((SIDE, SIDE))
    bend = 45 * noise(420, 12, 3)
    for (a, b), (from_, to) in zip(zip(points[:-1], points[1:]), zip(values[:-1], values[1:])):
        d = b - a
        t = np.clip(((X - a[0]) * d[0] + (Z + bend - a[1]) * d[1]) / (d @ d), 0, 1)
        away = np.hypot(X - a[0] - t * d[0], Z + bend - a[1] - t * d[1])
        value = np.where(away < best, from_ + (to - from_) * t, value)
        best = np.minimum(best, away)
    return best, value


def shade(land):
    dz, dx = np.gradient(land, STEP)
    light = np.clip((0.75 + 0.55 * dx - 0.55 * dz) / np.sqrt(1 + dx * dx + dz * dz), 0, 1.3)
    color = np.stack([np.interp(land, [-60, -4, 0, 4, 60, 250, 520, 800], c) for c in ([20, 60, 120, 205, 95, 110, 150, 245], [50, 120, 170, 190, 125, 115, 145, 245], [90, 160, 180, 145, 70, 80, 140, 250])], -1)
    return Image.fromarray(np.clip(color * np.where(land < 0, 1, light)[..., None], 0, 255).astype(np.uint8))


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--preview")
    args = parser.parse_args()
    land = draw()
    print(f"heights {land.min():.0f} to {land.max():.0f} m")
    code = np.clip((land - LOW) / (HIGH - LOW) * 65535 + 0.5, 0, 65535).astype(np.uint16)
    OUT.parent.mkdir(parents=True, exist_ok=True)
    Image.fromarray(code).save(OUT)
    if args.preview:
        shade(land).save(args.preview)
