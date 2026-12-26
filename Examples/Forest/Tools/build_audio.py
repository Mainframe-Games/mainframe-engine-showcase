#!/usr/bin/env python3
"""Fetches the Forest's CC0 recordings and cuts them into Examples/Forest/Assets/Audio (docs/design/forest.md#audio).

Sources (nothing else), both on the Internet Archive with the CC0 1.0 licence in the item's metadata, which is checked
on every run:
- the USC sound effects archive (Red Library, Gold Tapes, Sunset Editorial): film effects digitised by Craig Smith;
- The Designer's Choice UCS Collection, recorded by Nicholas A. Judy.

    python3 Examples/Forest/Tools/build_audio.py [--cache DIR]

Needs ffmpeg and numpy. Downloads are cached and checked against the archive's SHA-1. Every sound is a cut of a
recording: equalised, levelled, faded, sometimes slowed down or layered with other cuts. Nothing is synthesised.
The recordings used are printed at the end: NOTICE.md lists them.
"""

import argparse
import hashlib
import json
import os
import secrets
import subprocess
import tempfile
import urllib.parse
import urllib.request

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(HERE, "..", "Assets", "Audio"))
RATE = 48000

TDC = "Designers-Choice-Collection-"
# key: (archive.org item, the end of the file's name without .wav)
SOURCES = {
    "wind_trees": (TDC + "Wind", "Thru Trees, Rustling, Faint Crickets_Nicholas Judy_TDC"),
    "wind_dull": ("Red_Library_Nature_Wind", "R22-15-Noisy Dull Wind"),
    "brook": ("SSE_Library_WATER", "Mountain stream gurgling and splashing_CS_USC"),
    "falls": ("SSE_Library_WATER", "large water flowing movement_CS_USC"),
    "lap": ("SSE_Library_WATER", "Slow river; small water movement_CS_USC"),
    "surf": ("SSE_Library_WATER", "Close up surf_CS_USC"),
    "drip": ("GOLD_TAPE_53_54_Water", "G53-16-Water Drip"),
    "splash_small": ("Red_Library_Water_1", "R23-10-Water Splashes"),
    "splash_wave": ("Red_Library_Water_1", "R18-22-Small Waves or Splashes"),
    "splash_tub": ("Red_Library_Water_2", "R27-11-Water Splash Into and Out of Tub."),
    "timer": (TDC + "Clocks", "MCU_Timer, Winding, Bell Ringing_Nicholas Judy_TDC"),
    "fire": ("Red_Library_Fire", "R09-65-Kindling Fire"),
    "step_grass": ("Red_Library_Footsteps_2", "R10-39-Outdoor Footsteps"),
    "step_leaves": ("Red_Library_Footsteps_2", "R10-44-Footsteps in Leaves"),
    "step_gravel": ("Red_Library_Footsteps_3", "R11-01-Footsteps on Gravel"),
    "step_dirt": ("Red_Library_Footsteps_4", "R19-19-Slow Footsteps Deep Dirt"),
    "step_mud": ("Red_Library_Footsteps_4", "R25-21-Muddy Footsteps with Bridle Rattles"),
    "step_water": ("Red_Library_Footsteps_2", "R10-31-Walking in Water"),
    "step_wood": ("Red_Library_Footsteps_1", "R10-09-Heavy Boots on Wooden Floor"),
    "step_rock": ("Red_Library_Footsteps_2", "R10-50-Footsteps On Hard Stone"),
    "step_soft": ("Red_Library_Footsteps_2", "R10-45-Footsteps in Snow or Outdoor Terrain"),
    "step_quiet": ("Red_Library_Footsteps_3", "R11-06-Walking Slowly Outside"),
    "step_plain": ("Red_Library_Footsteps_3", "R11-07-Walking at a Medium Pace"),
    "chop_tree": ("SSE_Library_WOOD", "Two people chopping a tree with axes_CS_USC"),
    "chop_wood": ("Red_Library_Tools", "R15-10-Chopping Wood"),
    "axe_hits": ("Red_Library_Tools", "R15-09-Axe Hits"),
    "axe_thuds": ("Red_Library_Tools", "R15-11-Axe Thuds"),
    "swish": (TDC + "Swooshes", "Swishes, Big, Low_Nicholas Judy_TDC"),
    "creak": ("GOLD_TAPE_27_Creaks", "G27-10-General Wooden Creak"),
    "snap_branch": (TDC + "Wood", "Branch, Snaps, Crackles_Nicholas Judy_TDC"),
    "snap_twig": (TDC + "Wood", "Twig, Medium, Snaps_Nicholas Judy_TDC"),
    "collapse": ("Red_Library_Crashes", "R29-04-Crashing Collapse of Wood Building"),
    "collapse_quick": ("SSE_Library_DESTRUCTION", "Wooden building collapses quickly_CS_USC"),
    "wall_falls": ("SSE_Library_DESTRUCTION", "Wall falls down from fire damage_CS_USC"),
    "tree_drag": (TDC + "Vegetation", "Drag, Also For Body_Nicholas Judy_TDC"),
    "wren": (TDC + "Birds", "Carolina Wren, Chirping_The Designer's Choice_GNRL1"),
    "canyon_wren": ("Red_Library_Animals_Birds", "R30-39-Canyon Wren Sings"),
    "meadowlark": ("Red_Library_Animals_Birds", "R30-40-Western Meadow Lark Calls"),
    "songbirds": ("Red_Library_Animals_Birds", "R04-34-Bird Songs"),
    "echo_bird": ("Red_Library_Animals_Birds", "R01-32-Small Bird Echoes in Forest"),
    "small_bird": ("Red_Library_Animals_Birds", "R30-38-Small Bird Calling"),
    "singing_bird": ("Red_Library_Animals_Birds", "R30-35-Small Bird Singing"),
    "stream_bird": ("Red_Library_Animals_Birds", "R30-33-Bird Chirps near Stream"),
    "jay": (TDC + "Birds", "Blue Jay, Calling, Crying, Some Birds_The Designer's Choice_GNRL1"),
}

# Footsteps: surface: (source, where the steps start (s), length (s), peak, equaliser).
# The two surfaces without a recording of their own: moss is quiet steps outdoors with the top taken off, sand is steps
# on soft ground (the tape's label says snow or outdoor terrain) with the top taken off.
STEPS = {
    "grass": ("step_grass", [2.44, 22.03, 21.18, 10.34, 19.66, 14.17], 0.50, 0.32, [(90, -18), (160, 0), (4000, 0), (8000, 3)]),
    "leaves": ("step_leaves", [44.64, 25.92, 46.6, 37.41, 39.38, 13.02], 0.50, 0.38, [(90, -18), (160, 0)]),
    "gravel": ("step_gravel", [74.36, 76.67, 65.46, 84.89, 14.12, 7.12], 0.50, 0.42, [(60, -18), (110, 0), (3000, 0), (7000, 4)]),
    "dirt": ("step_dirt", [0.85, 6.96, 1.5, 2.6, 13.2, 4.84], 0.48, 0.38, [(45, -18), (80, 0), (3000, 0), (7000, 3)]),
    "mud": ("step_mud", [29.55, 23.71, 23.0, 17.65, 30.15, 28.98], 0.45, 0.38, [(50, -18), (90, 2), (300, 2), (3200, 0), (5200, -20)]),
    "water": ("step_water", [21.14, 15.58, 5.07, 21.88, 10.64, 8.8], 0.62, 0.46, [(80, -18), (140, 0), (3000, 0), (7000, 3)]),
    "wood": ("step_wood", [3.7, 8.62, 4.46, 11.71, 7.3, 12.58], 0.42, 0.46, [(45, -18), (75, 0), (3000, 0), (7000, 4)]),
    "rock": ("step_rock", [0.1, 4.28, 13.8, 5.02, 30.96, 7.52], 0.38, 0.42, [(60, -18), (100, 0), (3000, 0), (7000, 3)]),
    "sand": ("step_soft", [12.54, 4.62, 23.32, 6.62, 8.16, 29.04], 0.50, 0.32, [(60, -18), (110, 0), (2500, 0), (6000, -10)]),
    "moss": ("step_quiet", [14.68, 19.4, 17.68, 16.04, 18.54, 20.42], 0.38, 0.26, [(50, -18), (90, 3), (900, 0), (3500, -14)]),
    "default": ("step_plain", [15.34, 22.77, 30.01, 1.56, 18.51, 20.12], 0.40, 0.38, [(60, -18), (100, 0), (3000, 0), (7000, 3)]),
}

# Birds: name: [(source, from, to)]; the low end, where there is no bird, is cut.
BIRDS = {
    "wren": [("wren", 0.0, 3.6), ("wren", 4.4, 7.0), ("wren", 9.5, 13.0), ("wren", 20.8, 24.8), ("wren", 28.2, 30.0)],
    "canyon-wren": [("canyon_wren", 1.95, 6.6), ("canyon_wren", 3.33, 6.6)],
    "meadowlark": [("meadowlark", 2.6, 4.8), ("meadowlark", 6.7, 8.3), ("meadowlark", 10.8, 12.6), ("meadowlark", 14.0, 14.5)],
    "songbird": [("songbirds", 2.5, 4.3), ("songbirds", 6.5, 7.6), ("songbirds", 19.0, 22.3), ("echo_bird", 0.3, 1.9)],
    "trill": [("small_bird", 2.7, 4.6), ("small_bird", 5.4, 6.5), ("singing_bird", 7.85, 10.3), ("stream_bird", 2.5, 5.4)],
    "jay": [("jay", 0.0, 0.7), ("jay", 1.3, 3.2), ("jay", 6.4, 8.8), ("jay", 9.9, 12.8), ("jay", 25.2, 26.6)],
}


def fetch(cache):
    """Downloads every source; returns {key: (samples, item, file name)}."""
    items, result = {}, {}
    for key, (item, ending) in SOURCES.items():
        if item not in items:
            with urllib.request.urlopen("https://archive.org/metadata/" + item, timeout=60) as r:
                items[item] = json.load(r)
            licence = items[item]["metadata"].get("licenseurl", "")
            if "publicdomain/zero" not in licence:
                raise SystemExit(f"{item} is not CC0: {licence!r}")
        meta = items[item]
        found = [f for f in meta["files"] if f["name"].endswith(ending + ".wav")]
        if len(found) != 1:
            raise SystemExit(f"{len(found)} files end in {ending!r} in {item}")
        path = os.path.join(cache, found[0]["sha1"] + ".wav")
        if not os.path.exists(path):
            url = "https://" + meta["d2"] + urllib.parse.quote(meta["dir"] + "/" + found[0]["name"])
            with urllib.request.urlopen(url, timeout=120) as r:
                data = r.read()
            if hashlib.sha1(data).hexdigest() != found[0]["sha1"]:
                raise SystemExit("bad download: " + url)
            with open(path, "wb") as f:
                f.write(data)
        raw = subprocess.run(["ffmpeg", "-v", "error", "-i", path, "-ac", "1", "-ar", str(RATE), "-f", "f32le", "-"],
                             check=True, stdout=subprocess.PIPE).stdout
        result[key] = (np.frombuffer(raw, np.float32).astype(np.float64), item, found[0]["name"])
    return result


def eq(x, points):
    """A zero-phase equaliser: gains in dB at frequencies, straight lines between them in dB over log frequency."""
    f = np.maximum(np.fft.rfftfreq(len(x), 1 / RATE), 1)
    gain = np.interp(np.log(f), np.log([p[0] for p in points]), [p[1] for p in points])
    return np.fft.irfft(np.fft.rfft(x) * 10 ** (gain / 20), len(x))


def cut(x, start, end):
    return x[int(start * RATE):int(end * RATE)].copy()


def fade(x, head, tail):
    """Raised-cosine fades of head and tail seconds."""
    h, t = int(head * RATE), int(tail * RATE)
    if h:
        x[:h] *= 0.5 - 0.5 * np.cos(np.linspace(0, np.pi, h))
    if t:
        x[-t:] *= 0.5 + 0.5 * np.cos(np.linspace(0, np.pi, t))
    return x


def slow(x, speed):
    """Plays x at speed (below 1: slower and deeper), as a tape does."""
    return np.interp(np.arange(0, len(x) - 1, speed), np.arange(len(x)), x)


def peak(x, level):
    return x * (level / np.abs(x).max())


def hit(x, near, length, points, speed=1.0, lead=0.012):
    """The blow that starts near a time: its attack at lead seconds, faded in before it and out over its second half."""
    at = int((near - 0.03) * RATE)
    window = np.abs(x[max(at, 0):at + int(0.16 * RATE)])
    attack = max(at, 0) + int(np.argmax(window > 0.35 * window.max()))
    start = max(attack - int(lead * speed * RATE), 0)
    y = eq(x[start:start + int(length * speed * RATE)], points)
    y = slow(y, speed) if speed != 1.0 else y
    return peak(fade(y, min(lead, 0.008), length * 0.5), 1.0)


def mix(length, *parts):
    """Sums (samples, at seconds, gain) into length seconds."""
    y = np.zeros(int(length * RATE))
    for x, at, gain in parts:
        s = int(at * RATE)
        n = min(len(x), len(y) - s)
        y[s:s + n] += x[:n] * gain
    return y


def loop(x, seconds, seam=1.5):
    """A seamless loop: what follows the end is faded, at equal power, into the start."""
    n, k = int(seconds * RATE), int(seam * RATE)
    if len(x) < n + k:
        raise SystemExit(f"a loop of {seconds} s needs {seconds + seam} s of recording, not {len(x) / RATE:.1f}")
    y = x[:n].copy()
    t = np.linspace(0, np.pi / 2, k)
    y[:k] = y[:k] * np.sin(t) + x[n:n + k] * np.cos(t)
    return y


def level(x, rms, ceiling=0.8):
    """Sets the RMS; peaks above half the ceiling are rounded off below it."""
    x = x * (rms / np.sqrt(np.mean(x ** 2)))
    knee = ceiling / 2
    over = np.abs(x) > knee
    x[over] = np.sign(x[over]) * (knee + knee * np.tanh((np.abs(x[over]) - knee) / knee))
    return x


def even(x, seconds=4.0, amount=0.6):
    """Evens out slow changes of level, so that a loop does not swell each time round."""
    n = int(seconds * RATE)
    sums = np.cumsum(np.pad(x ** 2, (n // 2 + 1, n // 2), mode="reflect"))
    power = (sums[n:] - sums[:-n])[:len(x)] / n
    return x * (np.mean(power) / np.maximum(power, 1e-12)) ** (amount / 2)


def gusts(x, parts, depth):
    """Lets a bed swell and sink by depth dB at most, as wind does: slow waves that fit the loop, so it stays seamless."""
    t = np.arange(len(x)) / len(x) * 2 * np.pi
    swell = sum(np.sin(k * t + phase) / np.sqrt(k) for k, phase in parts)
    return x * 10 ** (depth * swell / np.abs(swell).max() / 20)


def write(name, x, quality=5, rate=RATE):
    path = os.path.join(OUT, name + ".ogg")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    data = np.asarray(x, np.float32)
    channels = 1 if data.ndim == 1 else data.shape[1]
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-f", "f32le", "-ar", str(RATE), "-ac", str(channels), "-i", "-", "-ar", str(rate),
                    "-map_metadata", "-1", "-fflags", "+bitexact", "-flags:a", "+bitexact",
                    "-c:a", "libvorbis", "-q:a", str(quality), path], check=True, input=data.tobytes())
    if not os.path.exists(path + ".mfmeta"):
        with open(path + ".mfmeta", "w", newline="\n") as f:
            f.write('{\n  "format": 2,\n  "uid": "aud_' + secrets.token_hex(6) + '",\n  "importer": "audio"\n}')


def beds(s):
    # Both sides of a bed are the same recording at different times: as unlike as two trees. The rumble of the wind on
    # the microphone goes.
    trees = even(eq(cut(s["wind_trees"], 1.0, 34.0), [(150, -40), (320, -6), (700, 0), (3000, 0), (8000, -3), (14000, -9)]))
    dull = even(eq(cut(s["wind_dull"], 1.0, 43.0), [(35, -30), (80, -5), (200, 0), (1500, 0), (5000, -12)]))
    waves = [(2, 0.4), (3, 2.1), (5, 4.0), (7, 1.2)]
    late = [(k, phase - 0.12 * k) for k, phase in waves]  # a gust reaches the right side a little later
    sides = [gusts(loop(x, 31), w, 5) for x, w in ((dull, waves), (np.roll(dull, 17 * RATE), late))]
    write("ambience/wind", level(np.stack(sides, 1), 0.1), 5, 24000)  # nothing in it above 8 kHz
    waves = [(1, 5.2), (2, 1.0), (3, 3.3), (5, 0.2)]
    late = [(k, phase - 0.12 * k) for k, phase in waves]
    sides = [gusts(loop(x, 23), w, 6) for x, w in ((trees, waves), (np.roll(trees, 14 * RATE), late))]
    write("ambience/leaves", level(np.stack(sides, 1), 0.06), 4)


def water(s):
    write("water/brook", level(loop(even(eq(cut(s["brook"], 0.8, 29.8), [(60, -24), (130, 0), (4000, 0), (9000, 4)])), 27), 0.1))
    write("water/falls", level(loop(even(eq(cut(s["falls"], 0.6, 20.0), [(40, -18), (80, 0), (5000, 0), (12000, 3)])), 17), 0.16))
    write("water/lapping", level(loop(eq(cut(s["lap"], 1.2, 28.0), [(120, -18), (250, 0), (3000, 0), (7000, 2)]), 25), 0.07))
    # From one lull between the waves to another.
    write("water/surf", level(loop(eq(cut(s["surf"], 4.0, 42.0), [(40, -18), (80, 0), (4000, 0), (9000, 4)]), 35.5, 2.0), 0.14))
    write("fire/hearth", level(loop(even(eq(cut(s["fire"], 15.2, 43.0), [(50, -18), (110, 2), (400, 2), (1200, 0), (8000, 0)])), 26), 0.08))


def footsteps(s):
    for surface, (source, starts, seconds, top, points) in STEPS.items():
        for i, start in enumerate(starts):
            write(f"footsteps/{surface}-{i + 1}", peak(hit(s[source], start, seconds, points, lead=0.03), top))


def birds(s):
    for name, songs in BIRDS.items():
        for i, (source, start, end) in enumerate(songs):
            song = eq(cut(s[source], start, end), [(700, -50), (1500, 0), (12000, 0)])
            write(f"birds/{name}-{i + 1}", peak(fade(song, 0.03, 0.12), 0.5))


def fishing(s):
    wet = [(90, -18), (180, 0), (3000, 0), (8000, 3)]
    # A float that lands: a drop, slowed down until it is as big as a float, and a little splash.
    drops = [(15.0, 0.5, "splash_small", 16.66), (18.75, 0.42, "splash_wave", 5.36), (19.87, 0.6, "splash_small", 7.4)]
    for i, (at, speed, source, splash) in enumerate(drops):
        plop = mix(0.6, (hit(s["drip"], at, 0.45, [(200, -18), (350, 0)], speed), 0, 1.0), (hit(s[source], splash, 0.35, wet), 0.01, 0.6))
        write(f"fishing/plop-{i + 1}", peak(plop, 0.35))
    for i, (start, end) in enumerate([(4.12, 5.12), (17.96, 19.2), (21.17, 22.6)]):
        write(f"fishing/splash-{i + 1}", peak(fade(eq(cut(s["splash_tub"], start, end), wet), 0.01, 0.5), 0.5))
    # Single clicks of a clockwork that is wound up, one after the other at an even pace that fits the loop.
    clicks = [3.095, 3.19, 3.245, 3.5, 3.545, 3.61, 3.69, 3.725, 3.89, 3.935, 3.975, 4.015]
    clicks = [hit(s["timer"], at, 0.034, [(250, -24), (600, 0), (7000, 0), (14000, -8)], lead=0.003) for at in clicks]
    count, seconds, rng = 81, 3.0, np.random.default_rng(3)
    reel = mix(seconds + 0.1, *((clicks[(i * 5) % 12], i * seconds / count, rng.uniform(0.75, 1.0)) for i in range(count)))
    n = int(seconds * RATE)
    reel[:len(reel) - n] += reel[n:]
    write("fishing/reel", peak(reel[:n], 0.25))
    write("fishing/snap-1", peak(hit(s["snap_twig"], 1.87, 0.22, [(300, -24), (700, 0)], 1.35, 0.003), 0.4))


SNAPS = [("snap_branch", 1.11), ("snap_twig", 1.87), ("snap_branch", 4.79), ("snap_twig", 4.40), ("snap_branch", 11.38),
         ("snap_twig", 6.62), ("snap_branch", 4.17), ("snap_twig", 9.0)]


def snap(s, i, speed, length=0.3):
    """A branch or a twig that breaks; slowed down it is a thick one."""
    source, at = SNAPS[i % len(SNAPS)]
    return hit(s[source], at, length, [(60, -12), (150, 0), (5000, 0), (9000, -6), (16000, -14)], speed, 0.004)


def woodcutting(s):
    body = [(40, -18), (70, 2), (250, 2), (900, 0), (3000, 0), (7000, 4)]
    chops = [(5.60, "chop_wood", 16.16), (13.94, "chop_wood", 5.34), (6.90, "axe_hits", 16.31),
             (6.30, "chop_wood", 15.23), (14.63, "axe_hits", 24.62), (10.48, "chop_wood", 13.64)]
    for i, (tree, other, at) in enumerate(chops):
        # The tree is the blow, a second axe gives it weight and a small branch the splinters.
        chop = mix(0.62, (hit(s["chop_tree"], tree, 0.33, body), 0, 1.0), (hit(s[other], at, 0.55, body), 0, 0.65),
                   (snap(s, i, 0.7, 0.16), 0.006, 0.22))
        write(f"wood/chop-{i + 1}", peak(chop, 0.72))
    for i, at in enumerate([1.32, 3.77, 9.86]):
        write(f"wood/swish-{i + 1}", peak(fade(eq(cut(s["swish"], at, at + 0.3), [(90, -24), (260, 0), (6000, 0)]), 0.05, 0.12), 0.16))
    for i, at in enumerate([1.52, 4.76, 9.24]):
        write(f"wood/thud-{i + 1}", peak(hit(s["axe_thuds"], at, 0.5, body), 0.5))
    creaks = [(5.4, 7.3), (7.2, 9.4), (12.2, 14.3)]
    timber = [(50, -24), (110, 3), (400, 3), (1200, 0), (6000, 0), (9000, -12)]
    for i, (a, b) in enumerate(creaks):
        write(f"wood/creak-{i + 1}", peak(fade(eq(cut(s["creak"], a, b), timber), 0.08, 0.35), 0.4))
    rng = np.random.default_rng(7)
    for v in range(2):
        # It starts with single fibres and ends in a roar of them.
        a, b = creaks[v]
        parts = [(peak(fade(slow(eq(cut(s["creak"], a, b), timber), 0.75), 0.05, 0.4), 1), 0, 0.5),
                 (snap(s, v, 0.45, 0.6), 0.0, 1.0),
                 (peak(fade(cut(s["collapse"], 0.3 + v * 0.8, 2.6 + v * 0.8), 1.2, 0.7), 1), 0.95, 0.5)]
        at, i = 0.35, 1
        while at < 2.8:
            rush = at / 2.8
            parts.append((snap(s, v * 3 + i, rng.uniform(0.4, 0.8), 0.35), at, rng.uniform(0.25, 0.5) + 0.35 * rush))
            at, i = at + rng.uniform(0.6, 1.3) * (0.42 - 0.33 * rush), i + 1
        write(f"wood/break-{v + 1}", peak(fade(mix(3.4, *parts), 0.002, 0.4), 0.85))
        # The crown on its way down: leaves that rush by, louder and louder, and twigs that break on other crowns.
        rush = cut(s["tree_drag"], 0.5 + v * 3.9, 4.8 + v * 3.9)
        rush = eq(rush, [(150, -24), (400, 0), (3000, 0), (9000, -4), (15000, -10)]) * np.linspace(0.12, 1, len(rush)) ** 1.6
        parts = [(peak(rush, 1), 0, 0.8)]
        parts += [(snap(s, v * 2 + k, rng.uniform(0.55, 0.9), 0.25), t, 0.12 + 0.07 * t) for k, t in enumerate([1.6, 2.3, 2.75, 3.2, 3.5, 3.8])]
        write(f"wood/fall-{v + 1}", peak(fade(mix(4.3, *parts), 0.3, 0.25), 0.45))
        # The trunk, then the crown: a deep blow, wood that breaks, branches and leaves that settle.
        deep = [(28, -18), (45, 6), (120, 4), (400, 0), (3000, -6)]
        wood = [("collapse_quick", 0.1, 3.2), ("collapse", 0.5, 4.4)][v]
        leaves = eq(cut(s["tree_drag"], 4.6 - v * 3.8, 8.2 - v * 3.8), [(200, -24), (500, 0), (9000, -3), (15000, -8)])
        leaves = peak(leaves * np.exp(-np.arange(len(leaves)) / RATE / 0.9), 1)
        parts = [(hit(s["wall_falls"], 0.17, 1.0, deep, 0.7), 0, 1.0), (hit(s["axe_thuds"], [4.76, 1.52][v], 0.9, deep, 0.5), 0.02, 0.8),
                 (hit(s["wall_falls"], 3.52, 0.9, deep, 0.8), 0.14, 0.6),
                 (peak(fade(cut(s[wood[0]], wood[1], wood[2]), 0.01, 1.6), 1), 0.03, 0.7), (leaves, 0.05, 0.45)]
        parts += [(snap(s, v * 4 + k, rng.uniform(0.4, 0.7), 0.4), t, 0.7 * np.exp(-t)) for k, t in enumerate([0.05, 0.16, 0.3, 0.52, 0.85, 1.3])]
        write(f"wood/crash-{v + 1}", peak(fade(mix(3.7, *parts), 0.002, 1.0), 0.95))


def main():
    args = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    args.add_argument("--cache", default=os.path.join(tempfile.gettempdir(), "forest-audio-cache"))
    cache = args.parse_args().cache
    os.makedirs(cache, exist_ok=True)
    fetched = fetch(cache)
    sounds = {key: samples for key, (samples, _, _) in fetched.items()}
    for part in (beds, water, footsteps, birds, fishing, woodcutting):
        part(sounds)
    for key, (_, item, name) in fetched.items():
        print(f"{key}: {os.path.basename(name)} (https://archive.org/details/{item})")


if __name__ == "__main__":
    main()
