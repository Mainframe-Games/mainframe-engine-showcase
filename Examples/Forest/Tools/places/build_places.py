"""Makes the models of the Forest's places: the lookout tower, the mine, the jetty with its boat, the camp, the shack, the
standing stones and the caves (docs/design/forest-world.md). Headless Blender 4, from the repo's root:

    blender -b --factory-startup --python Examples/Forest/Tools/places/build_places.py -- [--only cave_deep,...] [--preview dir]

It writes Assets/Art/Places/<name>.gltf and .bin. The materials have names only; Forest/Src/World/Land/PlaceModels.cs gives
them the cabin's and the terrain's textures. Names of objects say what they are for the game:
    Col_*   a solid that is not drawn (ramps over steps, rails)        Vis_*   drawn, not solid
    At_*    an empty: a light, the end of the water, where to stand
A place faces +Z (glTF), which is -Y here; caves go into the hill, towards +Y.
"""

import argparse
import json
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector, noise
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(HERE, "../../Assets/Art/Places"))
REPEAT = {"wood": 1.6, "planks": 2.0, "stone": 2.4, "rock": 3.2, "canvas": 1.2, "metal": 1.0, "glow": 1.0, "ember": 1.0, "crystal": 1.0, "rope": 0.6, "end": 0.4}

objects = []


def material(name):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        color = {"wood": (0.25, 0.17, 0.1), "planks": (0.32, 0.27, 0.22), "rock": (0.25, 0.25, 0.23), "stone": (0.35, 0.34, 0.32), "moss": (0.12, 0.18, 0.05),
                 "canvas": (0.5, 0.45, 0.32), "metal": (0.12, 0.1, 0.09), "glow": (1, 0.7, 0.3), "crystal": (0.2, 0.6, 0.8)}.get(name, (0.3, 0.3, 0.3))
        m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (*color, 1)
    return m


def finish(name, bm, mat, smooth=False, uv=True):
    """A mesh object with texture coordinates laid on along the axis that each face looks along."""
    mesh = bpy.data.meshes.new(name)
    bm.normal_update()
    if uv:
        layer = bm.loops.layers.uv.verify()
        size = REPEAT.get(mat, 1.0)
        for f in bm.faces:
            n = f.normal
            axis = max(range(3), key=lambda a: abs(n[a]))
            for loop in f.loops:
                p = loop.vert.co
                loop[layer].uv = ((p.y, p.z) if axis == 0 else (p.x, p.z) if axis == 1 else (p.x, p.y))
                loop[layer].uv /= size
    for f in bm.faces:
        f.smooth = smooth
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(material(mat))
    o = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(o)
    objects.append(o)
    return o


class Parts:
    """Boxes, beams and boards of one material, joined into one object."""

    def __init__(self, name, mat, seed=1):
        self.name, self.mat, self.bm, self.random = name, mat, bmesh.new(), random.Random(seed)
        self.uv = self.bm.loops.layers.uv.verify()

    def box(self, center, size, turn=None, bevel=0.012):
        """A board or a beam: its texture runs along its longest side."""
        m = Matrix.Translation(center) @ (turn.to_4x4() if turn is not None else Matrix.Identity(4))
        part = bmesh.new()
        bmesh.ops.create_cube(part, size=1.0, matrix=Matrix.Diagonal((*size, 1)))
        if bevel and min(size) > bevel * 4:
            bmesh.ops.bevel(part, geom=part.edges[:], offset=bevel, segments=1, affect="EDGES")
        part.normal_update()
        layer = part.loops.layers.uv.verify()
        long = max(range(3), key=lambda a: size[a])
        repeat = REPEAT.get(self.mat, 1.0)
        shift = (self.random.random() * 7, self.random.random() * 7)
        for f in part.faces:
            axis = max(range(3), key=lambda a: abs(f.normal[a]))
            others = [a for a in range(3) if a != axis]
            u = long if long in others else others[0]
            v = others[0] if others[1] == u else others[1]
            for loop in f.loops:
                loop[layer].uv = (loop.vert.co[v] / repeat + shift[0], loop.vert.co[u] / repeat + shift[1])
        part.transform(m)
        mesh = bpy.data.meshes.new("part")
        part.to_mesh(mesh)
        part.free()
        self.bm.from_mesh(mesh)
        bpy.data.meshes.remove(mesh)

    def beam(self, a, b, width, height=None, roll=0.0):
        a, b = Vector(a), Vector(b)
        along = (b - a).normalized()
        side = along.cross(Vector((0, 0, 1)))
        side = side.normalized() if side.length > 1e-3 else Vector((1, 0, 0))
        up = side.cross(along)
        turn = Matrix((side, along, up)).transposed() @ Matrix.Rotation(roll, 3, "Y")
        self.box((a + b) / 2, (width, (b - a).length, height or width), turn)

    def log(self, a, b, r0, r1=None, sides=10):
        """A round trunk, a little uneven."""
        a, b, r1 = Vector(a), Vector(b), r1 or r0
        along = (b - a).normalized()
        side = along.cross(Vector((0, 0, 1)))
        side = side.normalized() if side.length > 1e-3 else Vector((1, 0, 0))
        up = side.cross(along)
        length = (b - a).length
        rings = max(int(length / 0.6), 1) + 1
        seed = self.random.random() * 100
        rows = []
        for k in range(rings):
            t = k / (rings - 1)
            ring = []
            for s in range(sides):
                w = s / sides * math.tau
                r = (r0 + (r1 - r0) * t) * (1 + 0.09 * noise.noise(Vector((math.cos(w), math.sin(w), t * length * 0.8 + seed))))
                ring.append(self.bm.verts.new(a + along * (t * length) + (side * math.cos(w) + up * math.sin(w)) * r))
            rows.append(ring)
        repeat = REPEAT.get(self.mat, 1.0)
        around = max(round(math.tau * r0 / repeat * 2) / 2, 0.5)
        for k in range(rings - 1):
            for s in range(sides):
                f = self.bm.faces.new((rows[k][s], rows[k][(s + 1) % sides], rows[k + 1][(s + 1) % sides], rows[k + 1][s]))
                f.smooth = True
                for loop, (u, v) in zip(f.loops, ((s, k), (s + 1, k), (s + 1, k + 1), (s, k + 1))):
                    loop[self.uv].uv = (u / sides * around + seed, v / (rings - 1) * length / repeat)
        for ring, turn in ((rows[0], True), (rows[-1], False)):
            f = self.bm.faces.new(ring[::-1] if turn else ring)
            for loop in f.loops:
                loop[self.uv].uv = (loop.vert.co @ side / repeat, loop.vert.co @ up / repeat)

    def done(self):
        smooth = [f.smooth for f in self.bm.faces]
        self.bm.normal_update()
        mesh = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        for f, s in zip(mesh.polygons, smooth):
            f.use_smooth = s
        mesh.materials.append(material(self.mat))
        o = bpy.data.objects.new(self.name, mesh)
        bpy.context.collection.objects.link(o)
        objects.append(o)
        return o


def mark(name, at):
    o = bpy.data.objects.new("At_" + name, None)
    o.location = at
    bpy.context.collection.objects.link(o)
    objects.append(o)


def ramp(name, a, b, width, thickness=0.12):
    """A plane to walk up on, from the middle of its lower edge to that of its upper one."""
    p = Parts("Col_" + name, "wood")
    a, b = Vector(a), Vector(b)
    down = Vector((0, 0, thickness / 2))
    p.beam(a - down, b - down, width, thickness)
    p.done()


def boulder(bm, at, size, seed, turn=0.0, flat=0.75):
    part = bmesh.new()
    bmesh.ops.create_icosphere(part, subdivisions=4, radius=1.0)
    shift = Vector((seed * 7.3, seed * 3.1, seed * 5.7))
    planes = random.Random(seed)
    cuts = [(Vector((planes.gauss(0, 1), planes.gauss(0, 1), planes.gauss(0, 1))).normalized(), planes.uniform(0.55, 0.85)) for _ in range(9)]
    for v in part.verts:
        n = v.co.normalized()
        for normal, away in cuts:  # broken faces
            over = v.co.dot(normal) - away
            if over > 0:
                v.co -= normal * over * 0.85
        v.co += n * (0.16 * noise.noise(n * 1.7 + shift) + 0.07 * noise.noise(n * 5 + shift) + 0.03 * noise.noise(n * 13 + shift))
    part.transform(Matrix.Translation(at) @ Matrix.Rotation(turn, 4, "Z") @ Matrix.Diagonal((size, size * (0.8 + 0.3 * planes.random()), size * flat, 1)))
    mesh = bpy.data.meshes.new("part")
    part.to_mesh(mesh)
    part.free()
    bm.from_mesh(mesh)
    bpy.data.meshes.remove(mesh)


# ── The places ───────────────────────────────────────────────────────────────


def tower():
    """A fire lookout: 9 m up, with a stair that goes round it."""
    top, half, foot = 9.0, 2.0, 2.7
    logs = Parts("Frame", "wood", 3)
    corners = [(-1, -1), (1, -1), (1, 1), (-1, 1)]

    def leg(c, z):
        r = foot + (half - 0.15 - foot) * z / top
        return (c[0] * r, c[1] * r, z)

    for c in corners:
        logs.log(leg(c, -1.2), leg(c, top), 0.19, 0.15)
        logs.log((c[0] * (half - 0.1), c[1] * (half - 0.1), top), (c[0] * (half - 0.1), c[1] * (half - 0.1), top + 2.6), 0.08)
    for i in range(4):
        a, b = corners[i], corners[(i + 1) % 4]
        for z0, z1 in ((0.4, 3.0), (3.0, 6.0), (6.0, 8.7)):
            logs.log(leg(a, z0), leg(b, z1), 0.075)
            logs.log(leg(b, z0), leg(a, z1), 0.075)
            logs.log(leg(a, z1), leg(b, z1), 0.1)
        rail0, rail1 = [(c[0] * (half - 0.1), c[1] * (half - 0.1)) for c in (a, b)]
        if i != 0:
            for z in (0.5, 1.0):
                logs.log((*rail0, top + z), (*rail1, top + z), 0.05)
        logs.log((*rail0, top + 2.6), (*rail1, top + 2.6), 0.09)
    logs.done()

    boards = Parts("Boards", "planks", 4)
    for i in range(20):
        x = -half + 0.1 + i * 0.2
        boards.box((x, 0, top + 0.03), (0.185, half * 2 + 0.16, 0.05))
    # The roof: a low pyramid of boards.
    for side in range(4):
        turn = Matrix.Rotation(side * math.pi / 2, 3, "Z")
        for row in range(9):
            out, z = 2.75 - row * 0.3, top + 2.55 + row * 0.155
            boards.box(turn @ Vector((0, -out, z)), (out * 2, 0.36, 0.035), turn @ Matrix.Rotation(math.radians(25), 3, "X"))
    for x, y in ((-1, -1), (1, -1), (1, 1), (-1, 1)): # a batten over each hip
        boards.beam(Vector((x * 2.86, y * 2.86, top + 2.55)), Vector((0, 0, top + 4.02)), 0.16, 0.07)
    # The stair: one flight on each side, with a landing at each corner. It ends at the south edge, where the rail is open.
    out, wide = half + 1.45, 0.95
    path = [(-out, -out, 0.0), (out, -out, 2.6), (out, out, 5.2), (-out, out, 7.1), (-out, -out + 0.4, 9.0)]
    stair = Parts("Stair", "planks", 5)
    for k in range(4):
        a, b = Vector(path[k]), Vector(path[k + 1])
        flat = Vector((b.x - a.x, b.y - a.y, 0)).normalized()
        start = a + flat * (0.5 if k else 0.0)
        end = b - flat * 0.5
        side = Vector((-flat.y, flat.x, 0))
        steps = max(int((end.z - start.z) / 0.19), 1)
        turn = Matrix.Rotation(math.atan2(flat.y, flat.x), 3, "Z")
        for i in range(steps):
            at = start.lerp(end, (i + 0.5) / steps)
            at.z = start.z + (end.z - start.z) * (i + 1) / steps - 0.03
            stair.box(at, (0.3, wide, 0.045), turn)
        for s in (-1, 1):
            stair.beam(start + side * s * wide / 2 - Vector((0, 0, 0.16)), end + side * s * wide / 2 - Vector((0, 0, 0.16)), 0.06, 0.24)
        ramp(f"Flight{k}", start, end + Vector((0, 0, 0.01)), wide)
        # The rail on the outside.
        outside = side * (-wide / 2)
        posts = 4
        for i in range(posts):
            at = start.lerp(end, i / (posts - 1)) + outside
            stair.beam(at - Vector((0, 0, 0.2)), at + Vector((0, 0, 1.0)), 0.07)
        stair.beam(start + outside + Vector((0, 0, 1.0)), end + outside + Vector((0, 0, 1.0)), 0.07)
        rail = Parts(f"Col_Rail{k}", "wood")
        rail.beam(start + outside + Vector((0, 0, 0.6)), end + outside + Vector((0, 0, 0.6)), 0.06, 1.2)
        rail.done()
        stair.box((b.x, b.y, b.z - 0.03), (1.0, 1.0, 0.05))
        landing = Parts(f"Col_Landing{k}", "wood")
        landing.box((b.x, b.y, b.z - 0.06), (1.06, 1.06, 0.12), bevel=0)
        landing.done()
    # From the last landing to the platform.
    stair.box((-half - 0.55, -out + 0.4, top - 0.03), (2.2, 1.0, 0.05))
    stair.box((-half + 0.3, -half - 0.45, top - 0.03), (1.6, 1.2, 0.05))
    walk = Parts("Col_Walk", "wood")
    walk.box((-half - 0.2, -out + 0.4, top - 0.06), (2.9, 1.0, 0.12), bevel=0)
    walk.box((-half + 0.4, -half - 0.45, top - 0.06), (1.8, 1.4, 0.12), bevel=0)
    walk.box((0, 0, top - 0.03), (half * 2, half * 2.1, 0.16), bevel=0)
    for x, y, w, d in ((half, 0, 0.1, half * 2), (0, half, half * 2, 0.1), (-half, 0.3, 0.1, half * 2 - 0.6), (0.9, -half, 2.2, 0.1)):
        walk.box((x, y, top + 0.6), (w, d, 1.2), bevel=0)
    walk.done()
    stair.beam((-half + 1.2, -half, top + 1.0), (half, -half, top + 1.0), 0.07)
    stair.beam((-half + 1.2, -half, top), (-half + 1.2, -half, top + 1.0), 0.07)
    stair.beam((-half + 1.2, -half - 1.0, top), (-half + 1.2, -half - 1.0, top + 1.0), 0.07)
    stair.beam((-half + 1.2, -half, top + 1.0), (-half + 1.2, -half - 1.0, top + 1.0), 0.07)
    for o in (stair, boards):
        o.done()
    mark("Lantern", (0, 0, top + 2.2))
    mark("Stand", (0, 0.8, top + 0.1))


def boat(at, turn):
    """A rowing boat, clinker built."""
    bm = bmesh.new()
    length, stations, strakes = 3.9, 18, 6
    rows = []
    for inside in (0.0, 0.03):
        grid = []
        for i in range(stations + 1):
            t = i / stations
            half = 0.72 * math.sin(math.pi * min(max(t * 0.86 + 0.08, 0), 1)) ** 0.62 * (1 if t < 0.92 else 1 - (t - 0.92) * 9)
            half = max(half, 0.02)
            sheer = 0.52 + 0.2 * (t - 0.45) ** 2 * 2.2
            line = []
            for j in range(-strakes, strakes + 1):
                w = j / strakes
                line.append(bm.verts.new(((half - inside) * math.copysign(abs(w) ** 0.72, w), (t - 0.5) * length, inside + sheer * abs(w) ** 2.1 + 0.18 * max(t - 0.75, 0) ** 2 * 4)))
            grid.append(line)
        rows.append(grid)
    for k, grid in enumerate(rows):
        for i in range(stations):
            for j in range(strakes * 2):
                q = (grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j])
                bm.faces.new(q if k else q[::-1])
    for i in range(stations):
        for j in (0, strakes * 2):
            q = (rows[0][i][j], rows[0][i + 1][j], rows[1][i + 1][j], rows[1][i][j])
            bm.faces.new(q if j == 0 else q[::-1])
    for i in (0, stations):
        for j in range(strakes * 2):
            q = (rows[0][i][j], rows[0][i][j + 1], rows[1][i][j + 1], rows[1][i][j])
            bm.faces.new(q[::-1] if i == 0 else q)
    m = Matrix.Translation(at) @ Matrix.Rotation(turn, 4, "Z")
    bm.transform(m)
    finish("Boat", bm, "planks", smooth=True)
    seats = Parts("Seats", "wood", 9)
    r = m.to_3x3()
    for y, w in ((-1.15, 1.15), (0.0, 1.36), (1.0, 1.05)):
        seats.box(m @ Vector((0, y, 0.4)), (w, 0.24, 0.035), r)
    for s in (-1, 1):
        seats.beam(m @ Vector((s * 0.35, -1.2, 0.46)), m @ Vector((s * 0.2, 1.1, 0.5)), 0.045)
        seats.box(m @ Vector((s * 0.17, 1.35, 0.5)), (0.14, 0.5, 0.02), r)
    seats.done()


def jetty():
    """16 m out over the water (+Z), 0.75 m above it: the origin is at the shore, at the level of the water."""
    deck = Parts("Deck", "planks", 11)
    r = random.Random(4)
    for i in range(74):
        y = 2.2 - i * 0.235
        deck.box((r.uniform(-0.03, 0.03), y, 0.72 + r.uniform(-0.008, 0.008)), (1.9 + r.uniform(-0.08, 0.08), 0.215, 0.05), Matrix.Rotation(r.uniform(-0.012, 0.012), 3, "Z"))
    for i in range(12):  # wider at the end
        deck.box((0, -13.3 - i * 0.235, 0.725), (3.6, 0.215, 0.05))
    deck.done()
    logs = Parts("Posts", "wood", 12)
    for y in (0.5, -2.6, -5.7, -8.8, -11.9):
        for s in (-1, 1):
            logs.log((s * 0.88, y, -3.4), (s * 0.86, y, 1.05 if y < -2 else 0.7), 0.11, 0.095)
        logs.log((-1.05, y, 0.55), (1.05, y, 0.55), 0.08)
    for x in (-1.7, 1.7):
        for y in (-13.5, -15.8):
            logs.log((x, y, -4.5), (x, y, 1.35), 0.12, 0.1)
    for s in (-1, 1):
        logs.log((s * 0.7, 2.2, 0.62), (s * 0.7, -15.9, 0.62), 0.07)
    logs.done()
    solid = Parts("Col_Deck", "wood")
    solid.box((0, -6.8, 0.645), (1.95, 18.2, 0.2), bevel=0)
    solid.box((0, -14.6, 0.645), (3.6, 2.8, 0.2), bevel=0)
    solid.done()
    ramp("Shore", (0, 4.6, 0.0), (0, 2.2, 0.74), 1.9)
    boat((2.9, -8.5, -0.12), 0.08)
    bench = Parts("Bench", "planks", 13)
    bench.box((-1.35, -14.6, 1.16), (0.36, 1.5, 0.05))
    for y in (-15.1, -14.1):
        bench.box((-1.35, y, 0.95), (0.3, 0.07, 0.4))
    bench.done()
    mark("Cast", (0.6, -15.4, 0.75))
    mark("Lantern", (1.7, -15.8, 1.55))


def camp():
    """A tent, a fire with logs around it."""
    bm = bmesh.new()
    length, half, high = 3.0, 1.35, 1.75
    rows = []
    steps, along = 14, 12
    for i in range(along + 1):
        t = i / along
        sag = 0.09 * math.sin(math.pi * t)
        line = []
        for j in range(-steps, steps + 1):
            w = j / steps
            a = abs(w)
            line.append(bm.verts.new((w * half * (1 + 0.05 * a), (t - 0.5) * length, high * (1 - a) - sag * (1 - a) - 0.12 * math.sin(math.pi * a) + 0.01 * noise.noise(Vector((w * 6, t * 9, 1))))))
        rows.append(line)
    for i in range(along):
        for j in range(steps * 2):
            bm.faces.new((rows[i][j], rows[i][j + 1], rows[i + 1][j + 1], rows[i + 1][j]))
    back = [rows[-1][j] for j in range(steps * 2 + 1)]
    bm.faces.new(back[::-1])
    spin = Matrix.Translation((-2.7, 2.2, 0)) @ Matrix.Rotation(math.radians(-32), 4, "Z")
    bm.transform(spin)
    finish("Vis_Tent", bm, "canvas", smooth=True)
    poles = Parts("Poles", "wood", 21)
    for y in (-1.5, 1.5):
        poles.log(spin @ Vector((0, y, -0.2)), spin @ Vector((0, y, 1.92)), 0.03, sides=7)
    poles.log(spin @ Vector((0, -1.75, 1.76)), spin @ Vector((0, 1.75, 1.76)), 0.03, sides=7)
    # Logs to sit on, and the wood in the fire.
    for angle, away in ((200, 2.0), (300, 2.1), (40, 2.2)):
        c = Vector((math.cos(math.radians(angle)) * away, math.sin(math.radians(angle)) * away, 0.2))
        d = Vector((-c.y, c.x, 0)).normalized() * 0.85
        poles.log(c - d, c + d, 0.22, 0.2, sides=14)
    for i in range(6):
        a = i / 6 * math.tau
        poles.log((math.cos(a) * 0.42, math.sin(a) * 0.42, 0.05), (math.cos(a) * 0.05, math.sin(a) * 0.05, 0.42), 0.045, 0.035, sides=7)
    poles.done()
    solid = Parts("Col_Tent", "wood")
    for s in (-1, 1):
        solid.box(spin @ Vector((s * half * 0.5, 0, high * 0.45)), (0.06, length, 2.1), spin.to_3x3() @ Matrix.Rotation(s * -math.atan2(half, high), 3, "Y"), bevel=0)
    solid.done()
    bm = bmesh.new()
    for i in range(11):
        a = i / 11 * math.tau
        boulder(bm, Vector((math.cos(a) * 0.72, math.sin(a) * 0.72, 0.05)), 0.19 + 0.05 * math.sin(i * 5), 60 + i, a)
    finish("Ring", bm, "stone", smooth=True)
    mark("Fire", (0, 0, 0.12))
    mark("Lantern", (-1.55, 0.75, 0.25))


def shack():
    """What is left of a hut: three walls with gaps, half a roof."""
    r = random.Random(8)
    frame = Parts("Frame", "wood", 31)
    w, d, high = 4.4, 3.4, 2.3
    posts = [(-w / 2, -d / 2), (w / 2, -d / 2), (w / 2, d / 2), (-w / 2, d / 2), (0, d / 2), (-0.5, -d / 2)]
    for i, (x, y) in enumerate(posts):
        lean = Vector((r.uniform(-0.1, 0.1), r.uniform(-0.1, 0.1), 0))
        frame.beam((x, y, -0.5), Vector((x, y, high if i != 1 else 1.3)) + lean, 0.13)
    frame.beam((-w / 2, d / 2, high), (w / 2, d / 2, high), 0.12)
    frame.beam((-w / 2, -d / 2, high), (0.2, -d / 2, high - 0.05), 0.12)
    frame.beam((-w / 2, -d / 2, high), (-w / 2, d / 2, high), 0.12)
    frame.beam((0.3, -d / 2 - 0.3, 0.1), (w / 2 - 0.1, -0.2, 0.75), 0.12)
    frame.beam((-w / 2 - 0.2, 0, high + 1.0), (w / 2 - 1.3, 0, high + 0.92), 0.11)
    for x in (-w / 2, -w / 2 + 1.3, -w / 2 + 2.6):
        for s in (-1, 1):
            frame.beam((x, s * (d / 2 + 0.25), high - 0.12), (x, 0, high + 0.97), 0.08, 0.11)
    frame.beam((w / 2 - 1.2, 0.1, high + 0.9), (w / 2 + 0.3, -0.5, 0.05), 0.11)
    frame.done()
    boards = Parts("Boards", "planks", 32)

    def wall(a, b, gaps, tall):
        a, b = Vector(a), Vector(b)
        n = int((b - a).length / 0.21)
        turn = Matrix.Rotation(math.atan2((b - a).y, (b - a).x), 3, "Z")
        for i in range(n):
            if i in gaps:
                continue
            at = a.lerp(b, (i + 0.5) / n)
            height = tall * r.uniform(0.9, 1.0) * (r.uniform(0.35, 0.75) if r.random() < 0.16 else 1)
            boards.box((at.x, at.y, height / 2 - 0.05), (0.195, 0.03, height), turn @ Matrix.Rotation(r.gauss(0, 0.018), 3, "Y"))

    wall((-w / 2, d / 2 + 0.08), (w / 2, d / 2 + 0.08), {4, 11, 12, 17}, high)
    wall((-w / 2 - 0.08, -d / 2), (-w / 2 - 0.08, d / 2), {2, 3, 7, 8, 9}, high)
    wall((w / 2 + 0.08, -d / 2), (w / 2 + 0.08, d / 2), {0, 1, 2, 3, 9, 13}, high * 0.8)
    wall((-w / 2, -d / 2 - 0.08), (-0.5, -d / 2 - 0.08), {5}, high)
    slope = math.atan2(1.1, d / 2 + 0.25)
    for s in (-1, 1):
        for row in range(9):
            for part in range(2):
                if r.random() < (0.12 if part == 0 else 0.45):
                    continue
                y = s * (d / 2 + 0.3 - row * 0.215)
                z = high - 0.02 + (d / 2 + 0.3 - abs(y)) / (d / 2 + 0.25) * 1.05
                boards.box((-w / 2 + 0.6 + part * 1.6 + r.uniform(-0.1, 0.1), y, z), (1.75, 0.235, 0.025), Matrix.Rotation(-s * slope, 3, "X") @ Matrix.Rotation(r.gauss(0, 0.02), 3, "Z"))
    for _ in range(16):  # on the floor, fallen
        boards.box((r.uniform(-1.8, 2.6), r.uniform(-2.2, 1.4), 0.03 + r.random() * 0.1), (0.2, r.uniform(0.7, 1.9), 0.028), Matrix.Rotation(r.uniform(0, 3.1), 3, "Z") @ Matrix.Rotation(r.gauss(0, 0.07), 3, "X"))
    boards.done()
    bm = bmesh.new()
    for i in range(26):
        t = i / 26 * 2 * (w + d)
        x, y = (t - w / 2, -d / 2) if t < w else (w / 2, t - w - d / 2) if t < w + d else (w * 1.5 + d - t, d / 2) if t < 2 * w + d else (-w / 2, 2 * w + 1.5 * d - t)
        boulder(bm, Vector((x, y, 0.0)), r.uniform(0.2, 0.32), 200 + i, r.random() * 6)
    for i in range(38):  # the chimney, fallen over at the top
        k = i // 6
        boulder(bm, Vector((w / 2 - 0.6 + 0.36 * math.cos(i * 1.047 + k), d / 2 + 0.55 + 0.3 * math.sin(i * 1.047 + k), 0.12 + k * 0.32)), 0.26, 240 + i, i)
    finish("Stones", bm, "stone", smooth=True)


def stones():
    """A ring of nine stones, and one that lies in the middle."""
    r = random.Random(17)
    bm = bmesh.new()

    def stone(at, wide, thick, high, turn, lean, seed):
        part = bmesh.new()
        boulder(part, Vector((0, 0, 0)), 1.0, seed + 700, 0, 1.0)
        for v in part.verts:
            p = v.co
            p.z = p.z * 0.5 + 0.35
            narrow = 1 - 0.22 * max(p.z, 0)
            v.co = Vector((p.x * wide * 0.72 * narrow, p.y * thick * 0.8 * narrow, p.z * high * 1.15))
            v.co += Vector((noise.noise(v.co * 1.4 + Vector((seed, 0, 0))), noise.noise(v.co * 1.4 + Vector((0, seed, 0))), 0)) * 0.1
        part.transform(Matrix.Translation(at) @ Matrix.Rotation(turn, 4, "Z") @ Matrix.Rotation(lean, 4, "X"))
        mesh = bpy.data.meshes.new("part")
        part.to_mesh(mesh)
        part.free()
        bm.from_mesh(mesh)
        bpy.data.meshes.remove(mesh)

    for i in range(9):
        a = i / 9 * math.tau + r.uniform(-0.06, 0.06)
        away = 8.5 + r.uniform(-0.3, 0.3)
        lean = 1.38 if i == 6 else r.gauss(0, 0.05)
        stone(Vector((math.cos(a) * away, math.sin(a) * away, 0.45 if i == 6 else 0)), r.uniform(1.0, 1.7), r.uniform(0.5, 0.75), r.uniform(3.2, 4.8), a + math.pi / 2, lean, i + 1)
    stone(Vector((0.3, 0, 0.35)), 1.5, 0.6, 3.4, 0.7, 1.5, 21)
    finish("Stones", bm, "rock", smooth=True)


# ── Caves ────────────────────────────────────────────────────────────────────


def hollow(name, tunnels, seed, cell=0.42, rough=0.55, mat="rock", mouth=0.0, floor=None):
    """Rock around hollows: `tunnels` are lines of (x, y, z of the floor, radius). It is grown together, made rough, cut open at the mouth and turned inside out."""
    bm = bmesh.new()
    for line in tunnels:
        for (a, ra), (b, rb) in zip([(Vector(p[:3]), p[3]) for p in line][:-1], [(Vector(p[:3]), p[3]) for p in line][1:]):
            count = max(int((b - a).length / (min(ra, rb) * 0.35)), 1)
            for k in range(count + 1):
                t = k / count
                r = ra + (rb - ra) * t
                at = a.lerp(b, t) + Vector((0, 0, r * 0.62))
                part = bmesh.new()
                bmesh.ops.create_icosphere(part, subdivisions=2, radius=r, matrix=Matrix.Translation(at) @ Matrix.Diagonal((1, 1, 0.92, 1)))
                mesh = bpy.data.meshes.new("part")
                part.to_mesh(mesh)
                part.free()
                bm.from_mesh(mesh)
                bpy.data.meshes.remove(mesh)
    mesh = bpy.data.meshes.new("hollow")
    bm.to_mesh(mesh)
    bm.free()
    o = bpy.data.objects.new("hollow", mesh)
    bpy.context.collection.objects.link(o)
    bpy.context.view_layer.objects.active = o
    o.select_set(True)
    remesh = o.modifiers.new("Remesh", "REMESH")
    remesh.mode, remesh.voxel_size = "VOXEL", cell
    bpy.ops.object.modifier_apply(modifier="Remesh")
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bpy.data.objects.remove(o)
    bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=1, use_grid_fill=True)
    bmesh.ops.smooth_vert(bm, verts=bm.verts[:], factor=0.6, use_axis_x=True, use_axis_y=True, use_axis_z=True)
    bm.normal_update()
    shift = Vector((seed * 11.3, seed * 4.1, seed * 7.9))
    for v in bm.verts:
        p, n = v.co.copy(), v.normal.copy()
        # Walls in ledges and hollows, the floor worn smooth.
        up = max(-n.z, 0)
        calm = 0.25 + 0.75 * (1 - min(up * 1.5, 1))
        big = noise.noise(p * 0.32 + shift)
        ledge = abs(noise.noise(Vector((p.x * 0.35, p.y * 0.35, p.z * 1.5)) + shift * 2))
        small = noise.noise(p * 1.5 + shift) + 0.5 * noise.noise(p * 3.4 + shift)
        v.co = p + n * rough * calm * (0.9 * big + 0.55 * ledge + 0.28 * small)
    segments = [(Vector(p[:3]), Vector(q[:3]), p[3], q[3]) for line in tunnels for p, q in zip(line[:-1], line[1:])]
    for v in bm.verts:  # a floor to walk on
        if floor:
            level = floor(v.co.x, v.co.y)
        else:
            best, level = 1e9, 0.0
            for a, b, ra, rb in segments:
                d = (b - a).xy
                t = min(max((v.co.xy - a.xy).dot(d) / max(d.dot(d), 1e-6), 0), 1)
                away = (v.co.xy - a.xy - d * t).length / (ra + (rb - ra) * t)
                if away < best:
                    best, level = away, a.z + (b.z - a.z) * t
            level += 0.5 * max(best - 0.55, 0) + 0.13 * noise.noise(Vector((v.co.x * 0.5, v.co.y * 0.5, seed)))
        if v.co.z < level:
            v.co.z = level + 0.07 * noise.noise(v.co * 1.3)
    bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, mouth, 0), plane_no=(0, -1, 0), clear_outer=True)
    bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    return finish(name, bm, mat, smooth=True)


def drips(name, places, seed, mat="rock"):
    """Stalactites and what grows below them. `places` are (x, y, z, length, up)."""
    r = random.Random(seed)
    bm = bmesh.new()
    rock = next(o for o in objects if o.name == "Rock")
    tree = BVHTree.FromObject(rock, bpy.context.evaluated_depsgraph_get())
    for x, y, z, length, up in places:
        # From the middle of the hollow to the roof or the floor.
        inside = tree.ray_cast(Vector((x, y, 60)), Vector((0, 0, -1)))[0]
        if inside is None:
            continue
        roof, ground = inside.z, tree.ray_cast(inside - Vector((0, 0, 0.3)), Vector((0, 0, -1)))[0]
        if ground is None or roof - ground.z < 2.2:
            continue
        length = min(length, (roof - ground.z) * 0.42)
        z = ground.z if up else roof
        sides, rings = 9, 9
        rows = []
        wide = length * r.uniform(0.13, 0.2)
        for k in range(rings):
            t = k / (rings - 1)
            radius = wide * (1 - t) ** 1.35 + 0.012
            ring = [bm.verts.new((x + math.cos(s / sides * math.tau) * radius * (1 + 0.2 * noise.noise(Vector((s, k * 0.7, x)))) + 0.05 * math.sin(t * 5 + x),
                                  y + math.sin(s / sides * math.tau) * radius * (1 + 0.2 * noise.noise(Vector((s, k * 0.7, y)))), z + (t * length - 0.25 * length * 0.4) * (1 if up else -1))) for s in range(sides)]
            rows.append(ring)
        for k in range(rings - 1):
            for s in range(sides):
                q = (rows[k][s], rows[k][(s + 1) % sides], rows[k + 1][(s + 1) % sides], rows[k + 1][s])
                bm.faces.new(q if up else q[::-1])
        bm.faces.new(rows[-1] if up else rows[-1][::-1])
    finish("Vis_" + name, bm, mat, smooth=True)


def mouth_rocks(wide, high, seed, mat="rock", rows=1):
    """Boulders all round the way in, which hide where the ground is cut open."""
    r = random.Random(seed)
    bm = bmesh.new()
    count = 17
    for i in range(count):
        a = math.pi * (i / (count - 1)) * 1.12 - 0.06 * math.pi
        x, z = math.cos(a) * (wide + 1.25), math.sin(a) * (high + 1.2)
        size = r.uniform(0.95, 1.55) * (1 + 0.25 * math.sin(a))
        boulder(bm, Vector((x * (1 + r.uniform(0, 0.1)), r.uniform(-0.5, 0.7), max(z, -0.2))), size, seed * 50 + i, r.uniform(0, 6), 0.85)
    for i in range(9):
        a = math.pi * (0.08 + 0.84 * i / 8)
        boulder(bm, Vector((math.cos(a) * (wide + 2.4), 1.0 + r.random(), math.sin(a) * (high + 2.2))), r.uniform(1.2, 1.9), seed * 50 + 30 + i, r.uniform(0, 6), 0.85)
    for row in range(rows):  # further into the hill and higher, over the far edge of the cut
        for i in range(5):
            x = (i / 2 - 1) * (wide + 0.6)
            boulder(bm, Vector((x, 2.7 + row * 0.8 + r.random(), high + 2.4 + row * 1.9 - 0.12 * x * x)), r.uniform(1.5, 2.0), seed * 50 + 70 + row * 9 + i, r.uniform(0, 6), 0.85)
    for i in range(5):
        s = -1 if i % 2 else 1
        boulder(bm, Vector((s * (wide + r.uniform(0.3, 1.8)), -r.uniform(1.0, 3.0), 0.05)), r.uniform(0.35, 0.75), seed * 50 + 45 + i, r.uniform(0, 6))
    boulder(bm, Vector((0, 1.6, -1.5)), 5.2, seed * 50 + 89, 0, 0.28)  # and under the floor
    for i in range(12):  # along the foot of the walls, where the cut is wider than the floor
        s = -1 if i % 2 else 1
        boulder(bm, Vector((s * (wide + 0.55), -0.9 + (i // 2) * 1.0, -0.25)), 1.05, seed * 50 + 90 + i, r.uniform(0, 6), 0.8)
    return finish("Mouth", bm, mat, smooth=True)


def crystals(places, seed):
    r = random.Random(seed)
    bm = bmesh.new()
    for x, y, z, size in places:
        for _ in range(7):
            axis = Vector((r.gauss(0, 0.45), r.gauss(0, 0.45), 1)).normalized()
            turn = axis.to_track_quat("Z", "Y").to_matrix().to_4x4()
            length, radius = size * r.uniform(0.45, 1.1), size * r.uniform(0.07, 0.15)
            m = Matrix.Translation(Vector((x, y, z)) + Vector((r.gauss(0, 0.16), r.gauss(0, 0.16), 0)) * size) @ turn
            low = [bm.verts.new(m @ Vector((math.cos(s / 6 * math.tau) * radius, math.sin(s / 6 * math.tau) * radius, -0.1))) for s in range(6)]
            high = [bm.verts.new(m @ Vector((math.cos(s / 6 * math.tau) * radius, math.sin(s / 6 * math.tau) * radius, length * 0.8))) for s in range(6)]
            tip = bm.verts.new(m @ Vector((0, 0, length)))
            for s in range(6):
                bm.faces.new((low[s], low[(s + 1) % 6], high[(s + 1) % 6], high[s]))
                bm.faces.new((high[s], high[(s + 1) % 6], tip))
    finish("Vis_Crystals", bm, "crystal")


def cave_sea():
    """At the foot of the north head: a wide hall that the light of the sea reaches, and a creep to a second one."""
    hollow("Rock", [[(0, -3, 0.0, 3.0), (0, 6, 0.1, 3.2), (1.5, 14, 0.2, 5.2), (0, 22, 0.5, 6.0), (-3, 29, 0.9, 4.0)], [(-3, 29, 0.9, 3.2), (-9, 33, 1.3, 1.9), (-14, 32, 1.4, 2.1), (-20, 28, 1.2, 4.2)]], 3)
    mouth_rocks(3.0, 3.8, 3)
    r = random.Random(31)
    drips("Drips", [(r.gauss(0.5, 2.0), r.uniform(11, 25), 9.2 - abs(r.gauss(0, 0.5)), r.uniform(0.7, 2.6), False) for _ in range(26)], 32)
    bm = bmesh.new()
    for i in range(12):
        boulder(bm, Vector((r.choice((-1, 1)) * r.uniform(2.6, 4.6), r.uniform(9, 26), 0.3)), r.uniform(0.4, 1.1), 330 + i, r.random() * 6)
    finish("Fallen", bm, "rock", smooth=True)
    mark("Light1", (-18.5, 28, 3.2))
    mark("Light2", (0, 21, 4.5))
    mark("End", (-19, 28, 2.5))
    crystals([(-22, 29, 1.3, 1.1), (-19, 31.3, 1.4, 0.8), (-22.4, 26.4, 1.4, 0.7)], 34)


def cave_fall():
    """Behind the waterfall: one round room with a bench of rock, open towards the water."""
    hollow("Rock", [[(0, -3, 0.0, 2.7), (0, 4, 0.0, 2.6), (0.5, 9.5, 0.1, 4.0), (3, 13, 0.2, 3.0)]], 5, cell=0.36, rough=0.45)
    mouth_rocks(2.7, 3.4, 5, rows=5)
    r = random.Random(51)
    drips("Drips", [(r.gauss(0.5, 1.6), r.uniform(6, 12), 6.3 - abs(r.gauss(0, 0.4)), r.uniform(0.4, 1.3), False) for _ in range(16)], 52)
    mark("End", (0.5, 9.5, 1.5))


def cave_deep():
    """In the mountains: down in bends, through a narrow place, into a high hall with crystals and a pool, and a way on that ends."""
    way = [(0, -3, 0.0, 2.3), (0, 7, -0.2, 2.2), (4, 16, -1.6, 2.5), (3, 26, -4.0, 2.1), (-5, 34, -7.4, 2.3), (-13, 37, -10.4, 1.9), (-22, 44, -12.8, 4.6), (-26, 55, -13.6, 7.2), (-25, 66, -13.4, 6.0)]
    side = [(4, 16, -1.6, 2.0), (11, 20, -1.0, 1.7), (18, 18, -0.6, 3.1)]
    on = [(-25, 66, -13.4, 4.0), (-16, 73, -12.4, 2.0), (-8, 74, -11.4, 2.4), (0, 70, -10.8, 1.7)]
    hollow("Rock", [way, side, on], 7, cell=0.45, rough=0.6)
    mouth_rocks(2.3, 3.0, 7)
    r = random.Random(71)
    places = [(-26 + r.gauss(0, 3.2), 56 + r.gauss(0, 4.0), 1.3 - abs(r.gauss(0, 0.8)), r.uniform(1.0, 4.2), False) for _ in range(44)]
    places += [(-26 + r.choice((-1, 1)) * r.uniform(3, 5.5), 56 + r.gauss(0, 4.5), -10.6, r.uniform(0.7, 2.4), True) for _ in range(16)]
    places += [(18 + r.gauss(0, 1.2), 18 + r.gauss(0, 1.2), 4.4, r.uniform(0.5, 1.4), False) for _ in range(9)]
    drips("Drips", places, 72)
    crystals([(-31.5, 54, -12.8, 1.9), (-30, 62.5, -12.8, 1.5), (-21, 61.5, -13.0, 1.2), (-28, 48.5, -13.1, 1.0), (20.3, 17.5, -0.2, 0.9), (1.2, 69.4, -10.5, 1.0)], 73)
    mark("Light1", (-30, 55, -10.2))
    mark("Light2", (-22, 62, -10.4))
    mark("Light3", (18.6, 17.6, 1.6))
    mark("Light4", (0, 70, -9.0))
    mark("Pool", (-26, 57, -13.25))
    mark("End", (-25, 50, -11.8))


def mine():
    """An old working: a timbered way in on rails, a bend, a room with a cart, and where the roof came down."""
    hollow("Rock", [[(0, -3, -0.25, 1.9), (0, 12, -0.25, 1.75), (2.5, 22, -0.25, 1.8), (9, 30, -0.25, 1.9), (17, 34, -0.25, 3.6), (26, 35, -0.25, 1.8), (33, 34, 0.2, 1.6)],
                    [(17, 34, -0.25, 2.2), (18, 43, -0.25, 1.7), (17, 50, -0.25, 2.3)]], 9, cell=0.36, rough=0.34, floor=lambda x, y: 0.0)
    way = [Vector(p) for p in ((0, -4.5, 0), (0, 12, 0), (2.5, 22, 0), (9, 30, 0), (17, 34, 0), (24, 35, 0))]
    points = []
    for a, b, c, d in zip([way[0]] + way[:-2], way[:-1], way[1:], way[2:] + [way[-1]]):
        for k in range(12):
            t = k / 12
            points.append(0.5 * ((2 * b) + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t**3))
    timber = Parts("Timbers", "wood", 41)
    rails = Parts("Vis_Rails", "metal", 42)
    ties = Parts("Vis_Ties", "planks", 43)
    walked, next_tie, next_set = 0.0, 0.0, 3.4
    for a, b in zip(points[:-1], points[1:]):
        flat = (b - a).normalized()
        side = Vector((flat.y, -flat.x, 0))
        turn = Matrix.Rotation(math.atan2(flat.y, flat.x) - math.pi / 2, 3, "Z")
        for s in (-1, 1):
            rails.beam(a + side * s * 0.33 + Vector((0, 0, 0.11)), b + side * s * 0.33 + Vector((0, 0, 0.11)), 0.05, 0.08)
        while next_tie < walked + (b - a).length:
            ties.box(a + flat * (next_tie - walked) + Vector((0, 0, 0.03)), (1.05, 0.17, 0.09), turn @ Matrix.Rotation(timber.random.gauss(0, 0.03), 3, "Z"))
            next_tie += 0.62
        while next_set < walked + (b - a).length and walked < 40:
            at = a + flat * (next_set - walked)
            tilt = timber.random.gauss(0, 0.04)
            for s in (-1, 1):
                timber.log(at + side * s * 1.38 + Vector((0, 0, -0.2)), at + side * (s * 1.2 + tilt) + Vector((0, 0, 2.35)), 0.12, 0.11)
            timber.log(at - side * 1.5 + Vector((0, 0, 2.45)), at + side * 1.5 + Vector((0, 0, 2.45 + tilt)), 0.13)
            next_set += 2.9
        walked += (b - a).length
    # The way in.
    for s in (-1, 1):
        timber.log((s * 1.5, -0.9, -0.6), (s * 1.38, -0.9, 2.6), 0.19, 0.17)
        timber.log((s * 1.5, 0.6, -0.6), (s * 1.38, 0.6, 2.6), 0.17, 0.15)
    timber.log((-2.1, -0.95, 2.72), (2.1, -0.95, 2.78), 0.2)
    timber.log((-1.9, 0.6, 2.72), (1.9, 0.6, 2.72), 0.17)
    for i in range(10):
        timber.log((-1.7 + i * 0.38, -1.3, 2.98), (-1.7 + i * 0.38, 1.2, 3.02), 0.12, sides=8)
    timber.done()
    rails.done()
    ties.done()
    # The cart, tipped a little, with ore.
    at = Matrix.Translation((15.2, 33.2, 0.15)) @ Matrix.Rotation(math.radians(-63), 4, "Z")
    cart = Parts("Cart", "planks", 44)
    r = at.to_3x3()
    for s in (-1, 1):
        for k in range(3):
            cart.box(at @ Vector((s * (0.42 + k * 0.03), 0, 0.5 + k * 0.2)), (0.035, 1.35, 0.19), r @ Matrix.Rotation(s * 0.15, 3, "Y"))
            cart.box(at @ Vector((0, s * 0.66, 0.5 + k * 0.2)), (0.88 + k * 0.05, 0.035, 0.19), r)
    cart.box(at @ Vector((0, 0, 0.38)), (0.86, 1.35, 0.05), r)
    cart.done()
    iron = Parts("Iron", "metal", 45)
    for y in (-0.4, 0.4):
        iron.log(at @ Vector((-0.45, y, 0.18)), at @ Vector((0.45, y, 0.18)), 0.03, sides=8)
        for s in (-1, 1):
            iron.log(at @ Vector((s * 0.30, y, 0.18)), at @ Vector((s * 0.37, y, 0.18)), 0.17, sides=16)
    iron.done()
    rubble = random.Random(91)
    bm = bmesh.new()
    for i in range(14):
        boulder(bm, at @ Vector((rubble.uniform(-0.3, 0.3), rubble.uniform(-0.5, 0.5), 0.9)), rubble.uniform(0.13, 0.22), 400 + i, i)
    for i in range(24):  # where the roof came down
        boulder(bm, Vector((rubble.uniform(27, 33), 34.4 + rubble.uniform(-1.5, 1.5), rubble.uniform(0, 1.6))), rubble.uniform(0.4, 1.0), 430 + i, i)
    for i in range(14):
        s = rubble.choice((-1, 1))
        boulder(bm, Vector((s * rubble.uniform(1.9, 3.4), -rubble.uniform(0.3, 4.0), 0.1)), rubble.uniform(0.25, 0.7), 460 + i, i)
    finish("Fallen", bm, "rock", smooth=True)
    mouth_rocks(1.95, 3.0, 9)
    crystals([(16.5, 51.3, 0.1, 0.8), (18.2, 50.6, 0.1, 0.6)], 92)
    mark("Lantern1", (1.15, 6.2, 2.0))
    mark("Lantern2", (18.5, 36.4, 2.0))
    mark("Light1", (17, 50, 1.6))
    mark("End", (15, 32, 1.6))


PLACES = {f.__name__: f for f in (tower, jetty, camp, shack, stones, cave_sea, cave_fall, cave_deep, mine)}


def export(name):
    os.makedirs(OUT, exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objects:
        o.select_set(True)
    path = os.path.join(OUT, name + ".gltf")
    bpy.ops.export_scene.gltf(filepath=path, export_format="GLTF_SEPARATE", use_selection=True, export_yup=True, export_apply=True, export_texcoords=True, export_normals=True,
                              export_tangents=False, export_materials="EXPORT", export_cameras=False, export_lights=False, export_animations=False, export_skins=False, export_morph=False)
    with open(path) as f:
        gltf = json.load(f)
    gltf["asset"]["generator"] = "Examples/Forest/Tools/places/build_places.py (Blender glTF exporter)"
    with open(path, "w", newline="\n") as f:
        json.dump(gltf, f, indent=1)
        f.write("\n")
    triangles = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objects if o.type == "MESH")
    print(f"PLACE {name}: {triangles} triangles, {os.path.getsize(path[:-5] + '.bin') // 1024} KB")


def preview(name, folder):
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light = "STUDIO"
    scene.display.shading.color_type = "MATERIAL"
    scene.display.shading.show_cavity = True
    scene.display.shading.show_backface_culling = True
    scene.render.resolution_x, scene.render.resolution_y = 900, 600
    low, high = Vector((1e9,) * 3), Vector((-1e9,) * 3)
    for o in objects:
        o.hide_render = o.name.startswith("Col_")
        if o.type == "MESH" and not o.hide_render:
            for c in o.bound_box:
                low, high = Vector(map(min, low, c)), Vector(map(max, high, c))
    camera = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
    camera.data.clip_end = 1000
    bpy.context.collection.objects.link(camera)
    scene.camera = camera
    middle, size = (low + high) / 2, (high - low).length
    if name.startswith(("cave", "mine")):  # from the way in
        middle, size = Vector((0, 0, 2)), 14
        camera.location = Vector((2, -13, 3))
    else:
        camera.location = middle + Vector((0.55, -0.75, 0.42)).normalized() * size * 1.15
    camera.rotation_euler = (middle - camera.location).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = os.path.join(folder, name + ".png")
    bpy.ops.render.render(write_still=True)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--only")
    parser.add_argument("--preview")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    for name, build in PLACES.items():
        if args.only and name not in args.only.split(","):
            continue
        bpy.ops.wm.read_factory_settings(use_empty=True)
        objects.clear()
        build()
        export(name)
        if args.preview:
            preview(name, args.preview)


main()
