"""Lily pads, a fallen log and a tree stump for the lake forest, added to art/props/meadow/meadow.blend.

    & ./tools/blender.ps1 -Blend art/props/meadow/meadow.blend -Script tools/art/build_forest_floor.py

Meters, Z up, origin at ground level (the water's surface for the pads). Colors are stored in the vertices. It replaces
only its own three models and leaves every other object in the file alone.
"""
from pathlib import Path
import math
import random

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / 'art/props/meadow/meadow.blend'
EXPORT = ROOT / 'game/assets/models/props/meadow'

PADS = ('2f5230', '386036', '42693a', '54703b')
PETALS = ('f3ead9', 'f0d6dc')
POLLEN = 'e2b23c'
BARK = ('5a4331', '4a382b', '654c37')
WOOD = ('8d7355', '6f5a43')
MOSS = ('3d4a29', '4a5730')


def linear(tag):
    rgb = [int(tag[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(c / 12.92 if c <= .04045 else ((c + .055) / 1.055) ** 2.4 for c in rgb)


class Shape:
    """Triangles with one color for each corner."""

    def __init__(self):
        self.points, self.faces, self.colors = [], [], []

    def add(self, corners, color, light=(1, 1, 1)):
        first = len(self.points)
        self.points.extend(tuple(c) for c in corners)
        self.faces.append((first, first + 1, first + 2))
        self.colors.extend(tuple(c * shade for c in linear(color)) + (1,) for shade in light)


def lily_pads(rng):
    shape, laid = Shape(), []
    while len(laid) < 11:
        turn, away = rng.uniform(0, math.tau), .95 * math.sqrt(rng.random())
        at, size = Vector((math.cos(turn) * away, math.sin(turn) * away, 0)), rng.uniform(.13, .27)
        if any((at - b).length < (size + s) * .92 for b, s in laid):
            continue
        laid.append((at, size))
        color, notch = rng.choice(PADS), rng.uniform(0, math.tau)
        middle = at + Vector((0, 0, .012))
        # A round leaf with a slit to the middle and a slightly raised rim.
        rim = [at + Vector((math.cos(a) * size, math.sin(a) * size, .03 + rng.uniform(-.008, .012)))
               for a in (notch + .28 + k * (math.tau - .56) / 8 for k in range(9))]
        for a, b in zip(rim, rim[1:]):
            shape.add((middle, a, b), color, (.72, 1.08, 1))
    for at, size in laid[:1]:
        color, at = rng.choice(PETALS), at + Vector((0, 0, .03))
        for ring, (count, out, up) in enumerate(((6, .12, .05), (5, .07, .1))):
            for k in range(count):
                a = (k + ring * .5) * math.tau / count
                tip = at + Vector((math.cos(a) * out, math.sin(a) * out, up))
                side = Vector((-math.sin(a), math.cos(a), 0)) * .035
                shape.add((at + (tip - at) * .35 - side, at + (tip - at) * .35 + side, tip), color, (.8, .8, 1.05))
        for k in range(3):
            a, b = (at + Vector((math.cos(t) * .03, math.sin(t) * .03, .06)) for t in (k * math.tau / 3, (k + 1) * math.tau / 3))
            shape.add((at + Vector((0, 0, .1)), a, b), POLLEN)
    return shape


def ring(middle, axis, radius, sides, rng, rough=.12):
    side = axis.orthogonal().normalized()
    other = axis.cross(side)
    return [middle + (side * math.cos(k * math.tau / sides) + other * math.sin(k * math.tau / sides)) * radius
            * rng.uniform(1 - rough, 1 + rough) for k in range(sides)]


def bark(shape, a, b, rng, moss):
    for k in range(len(a)):
        n = (k + 1) % len(a)
        up = (a[k] + a[n] + b[k] + b[n]).z / 4
        color = rng.choice(MOSS) if up > moss and rng.random() < .5 else rng.choice(BARK)
        shape.add((a[k], a[n], b[n]), color, (.9, .9, 1))
        shape.add((a[k], b[n], b[k]), color, (.9, 1, 1))


def cut(shape, rim, rng):
    middle = sum(rim, Vector()) / len(rim)
    inner = [middle + (p - middle) * .55 for p in rim]
    for k in range(len(rim)):
        n = (k + 1) % len(rim)
        shape.add((middle, inner[k], inner[n]), WOOD[0], (1.1, .95, .95))
        shape.add((inner[k], rim[k], rim[n]), WOOD[1], (1.05, .8, .8))
        shape.add((inner[k], rim[n], inner[n]), WOOD[1], (1.05, .8, 1.05))


def log(rng):
    shape = Shape()
    along = Vector((1, .06, 0)).normalized()
    rings = [ring(Vector((x, x * .06 + rng.uniform(-.03, .03), r * .82)), along, r, 8, rng)
             for x, r in ((-1.7, .27), (-.7, .25), (.4, .22), (1.6, .18))]
    for a, b in zip(rings, rings[1:]):
        bark(shape, a, b, rng, .3)
    cut(shape, rings[0], rng)
    cut(shape, rings[-1], rng)
    # Stubs of branches.
    for x, lean, length in ((-.35, .75, .42), (.85, -.85, .34)):
        foot, axis = Vector((x, 0, .24)), Vector((.35, lean, .75)).normalized()
        low, high = ring(foot, axis, .065, 5, rng), ring(foot + axis * length, axis, .035, 5, rng)
        bark(shape, low, high, rng, 9)
        cut(shape, high, rng)
    return shape


def stump(rng):
    shape, up, sides = Shape(), Vector((0, 0, 1)), 9
    foot = ring(Vector((0, 0, -.05)), up, .5, sides, rng, .22)
    knee, top = ring(Vector((0, 0, .2)), up, .33, sides, rng, .05), ring(Vector((.02, 0, .5)), up, .29, sides, rng, .05)
    bark(shape, foot, knee, rng, .06)
    bark(shape, knee, top, rng, 9)
    cut(shape, top, rng)
    return shape


# Name, how to build it and where it lies in the Blender file.
MODELS = {'lily_pads': (lily_pads, (21, 18, 0)), 'fallen_log': (log, (28, 18, 0)), 'tree_stump': (stump, (34, 18, 0))}

for name, (build, place) in MODELS.items():
    shape = build(random.Random(4127))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(shape.points, [], shape.faces)
    colors = mesh.color_attributes.new(name='Color', type='FLOAT_COLOR', domain='CORNER')
    for corner, color in zip(colors.data, shape.colors):
        corner.color = color
    mesh.color_attributes.active_color = colors
    old = bpy.data.objects.get(name)
    if old:
        bpy.data.objects.remove(old, do_unlink=True)
    model = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(model)
    for item in bpy.context.scene.objects:
        item.select_set(item == model)
    bpy.context.view_layer.objects.active = model
    bpy.ops.export_scene.gltf(
        filepath=str(EXPORT / f'{name}.glb'), export_format='GLB', use_selection=True, export_materials='NONE',
        export_texcoords=False, export_vertex_color='ACTIVE', export_active_vertex_color_when_no_material=True)
    model.location = place
    print('BUILT', name, len(shape.faces), 'triangles', [round(d, 2) for d in model.dimensions])
for mesh in [m for m in bpy.data.meshes if not m.users]:
    bpy.data.meshes.remove(mesh)
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE), compress=True)
