"""Makes the fish that can be caught in the Forest's world (Forest/Src/Fishing), with their skins, in headless Blender.

    blender -b --factory-startup --python Examples/Forest/Tools/fish/build_fish.py

A fish is one metre long, its head towards -Z in the game and its back up. The game scales it by its weight.
"""

import math
import pathlib

import bmesh
import bpy
import numpy as np

OUT = pathlib.Path(__file__).resolve().parents[2] / "Assets/Art/Fish"
W, H = 1024, 512  # of a skin: along the body, and from the belly over the side to the back; the right side has the same

# The body from nose to tail: (along, half height above the middle, half height below, half width).
BODIES = {
    "trout": [(0, .004, .004, .004), (.02, .024, .022, .016), (.08, .052, .048, .034), (.18, .082, .080, .052), (.32, .102, .104, .060), (.48, .100, .104, .057), (.62, .078, .082, .044), (.75, .052, .054, .027), (.84, .038, .038, .015), (.88, .038, .038, .009)],
    "perch": [(0, .004, .004, .004), (.02, .024, .026, .018), (.08, .060, .062, .040), (.18, .116, .100, .062), (.30, .152, .122, .070), (.45, .146, .120, .065), (.60, .104, .092, .047), (.73, .060, .056, .027), (.82, .040, .040, .014), (.87, .040, .040, .008)],
    "pike": [(0, .010, .010, .022), (.03, .016, .018, .028), (.10, .024, .030, .033), (.18, .044, .046, .040), (.30, .062, .062, .048), (.50, .068, .070, .050), (.68, .066, .066, .044), (.78, .046, .046, .027), (.86, .030, .030, .013), (.90, .030, .030, .008)],
    "bass": [(0, .005, .005, .005), (.02, .026, .026, .018), (.08, .056, .058, .037), (.18, .092, .090, .054), (.32, .116, .112, .061), (.48, .108, .108, .056), (.62, .080, .082, .042), (.75, .050, .052, .025), (.84, .036, .036, .013), (.88, .036, .036, .008)],
}

# Fins: outline points (along, up) in the middle plane, and for the tail.
FINS = {
    "trout": [[(.40, .095), (.42, .175), (.47, .180), (.54, .115), (.55, .088)], [(.72, .055), (.75, .085), (.78, .080), (.78, .045)], [(.64, -.075), (.68, -.145), (.72, -.135), (.74, -.055)], [(.46, -.10), (.50, -.155), (.54, -.145), (.53, -.095)]],
    "perch": [[(.24, .135), (.28, .235), (.36, .262), (.44, .240), (.52, .170), (.53, .125)], [(.55, .118), (.58, .200), (.66, .170), (.72, .070)], [(.60, -.088), (.63, -.165), (.68, -.150), (.72, -.062)], [(.30, -.118), (.35, -.200), (.41, -.185), (.40, -.118)]],
    "pike": [[(.70, .062), (.73, .135), (.79, .130), (.83, .040)], [(.71, -.062), (.74, -.130), (.79, -.125), (.83, -.040)], [(.46, -.068), (.50, -.115), (.54, -.108), (.53, -.068)]],
    "bass": [[(.28, .108), (.32, .190), (.40, .190), (.49, .125), (.49, .104)], [(.52, .100), (.55, .165), (.62, .135), (.69, .068)], [(.60, -.082), (.63, -.140), (.68, -.128), (.72, -.060)], [(.30, -.108), (.35, -.170), (.40, -.158), (.39, -.108)]],
}
TAILS = {"trout": (.12, .135, .025), "perch": (.13, .120, .045), "pike": (.10, .115, .045), "bass": (.12, .135, .055)}


def smooth(a, b, v):
    t = np.clip((v - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def noise(cells_x, cells_y, seed):
    grid = np.random.default_rng(seed).uniform(-1, 1, (cells_y + 2, cells_x + 2))
    x, y = np.linspace(0, cells_x, W, endpoint=False), np.linspace(0, cells_y, H, endpoint=False)
    ix, iy = x.astype(int), y.astype(int)
    fx, fy = smooth(0, 1, x - ix), smooth(0, 1, y - iy)[:, None]
    top = grid[iy][:, ix] * (1 - fx) + grid[iy][:, ix + 1] * fx
    low = grid[iy + 1][:, ix] * (1 - fx) + grid[iy + 1][:, ix + 1] * fx
    return top * (1 - fy) + low * fy


def spots(paint, seed, count, low, high, radius, color, halo=None):
    r = np.random.default_rng(seed)
    y, x = np.mgrid[0:H, 0:W]
    for _ in range(count):
        cx, cy, size = r.uniform(.12, .84) * W, r.uniform(low, high) * H, r.uniform(*radius) * H
        x0, x1, y0, y1 = [int(max(v, 0)) for v in (cx - size * 3, cx + size * 3, cy - size * 3, cy + size * 3)]
        far = np.hypot(x[y0:y1, x0:x1] - cx, (y[y0:y1, x0:x1] - cy) * 1.2) / size
        part = paint[y0:y1, x0:x1]
        if halo:
            part += (np.array(halo) - part) * (1 - smooth(1.2, 1.8, far))[..., None] * .8
        part += (np.array(color) - part) * (1 - smooth(.7, 1.15, far))[..., None]


def skin(name):
    """Row 0 is the belly, the last row the back."""
    v = np.linspace(0, 1, H)[:, None] * np.ones(W) + noise(24, 6, 3) * .025
    u = np.linspace(0, 1, W)[None, :] * np.ones((H, 1))
    colors = {
        "trout": ((226, 214, 176), (176, 142, 74), (82, 70, 38)), "perch": ((228, 222, 196), (150, 150, 70), (58, 66, 34)),
        "pike": ((226, 222, 190), (118, 126, 66), (52, 62, 36)), "bass": ((236, 238, 238), (176, 186, 190), (62, 76, 86)),
    }[name]
    paint = np.stack([np.interp(v, (.12, .34, .5, .78, 1), (c[0], c[0] * .55 + c[1] * .45, c[1], c[2], c[2] * .8)) for c in zip(*colors)], -1)
    if name == "trout":
        spots(paint, 1, 120, .5, .98, (.012, .026), (34, 28, 20))
        spots(paint, 2, 26, .42, .68, (.014, .022), (168, 44, 28), (214, 196, 160))
    elif name == "perch":
        for i, at in enumerate((.22, .33, .44, .55, .66, .77)):
            wide = .022 + .006 * math.sin(i * 2.1)
            band = np.exp(-((u + noise(8, 5, 20 + i) * .010 - at) / wide) ** 2) * smooth(.30, .62, v)
            paint += (np.array((30, 38, 24)) - paint) * band[..., None] * .82
    elif name == "pike":
        spots(paint, 5, 230, .34, .92, (.014, .030), (196, 190, 120))
    else:
        paint *= (1 + .10 * np.exp(-((v - .52) / .02) ** 2))[..., None]
    # Scales: rows of small arcs that catch the light, and the plate over the gills.
    rows, turns = 34, 120
    row = np.floor(v * rows)
    sx, sy = (u * turns + row * .5) % 1 - .5, (v * rows) % 1 - .5
    scale = 1 + .16 * (smooth(.2, .5, np.hypot(sx, sy)) * -1 + .4)
    paint *= np.where(u > .2, scale, 1)[..., None]
    gill = np.exp(-((u - .195 - .05 * np.sin(np.clip((v - .1) / .8, 0, 1) * math.pi) + .035) / .006) ** 2) * smooth(.08, .2, v) * smooth(.9, .75, v)
    paint *= (1 - .55 * gill)[..., None]
    paint *= (1 + .05 * noise(180, 90, 9))[..., None]
    eye = np.hypot((u - .085) * W, (v - (.62 if name != "pike" else .74)) * H * .62)
    size = {"trout": 17, "perch": 20, "pike": 15, "bass": 19}[name]
    paint += (np.array((198, 170, 92)) - paint) * (1 - smooth(size * .85, size, eye))[..., None]
    paint += (np.array((8, 8, 10)) - paint) * (1 - smooth(size * .5, size * .62, eye))[..., None]
    fin = {"trout": (128, 96, 52), "perch": (196, 74, 36), "pike": (158, 92, 48), "bass": (120, 130, 136)}[name]
    paint[:, int(.95 * W):] = np.array(fin) * (1 + .22 * np.sin(np.arange(H) / H * 2 * math.pi * 26))[:, None, None]
    image = bpy.data.images.new(name, W, H)
    rgba = np.ones((H, W, 4), np.float32)
    rgba[..., :3] = np.clip(paint, 0, 255) / 255
    image.pixels.foreach_set(rgba.ravel())
    image.file_format = "JPEG"
    image.filepath_raw = str(OUT / f"{name}_Color.jpg")
    image.save(quality=92)


def fish(name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    rings, sides = 40, 24
    profile = np.array(BODIES[name])
    at = np.concatenate([np.linspace(0, .1, 10, endpoint=False), np.linspace(.1, profile[-1, 0], rings - 10)])
    up, down, wide = (np.interp(at, profile[:, 0], profile[:, k]) for k in (1, 2, 3))
    for values in (up, down, wide):
        values[2:-1] = (values[1:-2] + 2 * values[2:-1] + values[3:]) / 4
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    where = {}

    def vertex(x, y, z, u, v):  # x across, y along (Blender's +Y is the game's -Z), z up
        it = bm.verts.new((x, -y + .45, z))
        where[it] = (u, v)
        return it

    grid = []
    for i in range(rings):
        ring = []
        for s in range(sides):
            a = s / sides * math.tau  # 0 at the belly
            high = -math.cos(a)
            ring.append(vertex(math.sin(a) * wide[i], at[i], high * (up[i] if high > 0 else down[i]), at[i] / .95, .5 + .5 * high))
        grid.append(ring)
    for i in range(rings - 1):
        for s in range(sides):
            t = (s + 1) % sides
            bm.faces.new((grid[i][s], grid[i + 1][s], grid[i + 1][t], grid[i][t]))
    bm.faces.new(grid[0][::-1])
    bm.faces.new(grid[-1])

    def fin(points, x=0.0, lean=0.0):
        root = min(abs(p[1]) for p in points)
        verts = [vertex(x + lean * (abs(z) - root), y, z, .975, y * 2 % 1) for y, z in points]
        bm.faces.new(verts)

    for outline in FINS[name]:
        fin(outline)
    end, (long, tall, fork) = profile[-1, 0], TAILS[name]
    fin([(end - .01, up[-1] * .9), (end + long * .6, tall * .8), (end + long, tall), (end + long * .93, tall * .45), (end + long - fork, 0),
         (end + long * .93, -tall * .45), (end + long, -tall), (end + long * .6, -tall * .8), (end - .01, -down[-1] * .9)])
    for side in (-1, 1):  # the pectoral fins stand off
        base = float(np.interp(.24, at, wide))
        verts = [vertex(side * (base * .93 + off), y, z, .975, y * 3 % 1) for y, z, off in ((.215, -.03, 0), (.24, -.055, .002), (.33, -.085, .045), (.345, -.055, .05), (.30, -.028, .03))]
        bm.faces.new(verts)
    mesh = bpy.data.meshes.new(name)
    for face in bm.faces:
        face.smooth = len(face.verts) == 4
        for loop in face.loops:
            loop[uv].uv = where[loop.vert]
    bmesh.ops.recalc_face_normals(bm, faces=[f for f in bm.faces if len(f.verts) == 4])
    bm.to_mesh(mesh)
    bm.free()
    material = bpy.data.materials.new(name)
    mesh.materials.append(material)
    thing = bpy.data.objects.new("Fish", mesh)
    bpy.context.collection.objects.link(thing)
    bpy.ops.export_scene.gltf(filepath=str(OUT / f"{name}.gltf"), export_format="GLTF_SEPARATE", export_yup=True)


if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    for kind in BODIES:
        skin(kind)
        fish(kind)
