"""Broken pieces for the rubble of destroyed buildings. Writes art/props/rubble/rubble.blend and one GLB for each piece.

    & ./tools/blender.ps1 -Script tools/art/build_rubble.py

Meters, Z up, origin at ground level. Colors are stored in the vertices. Every piece stays below half a meter, so nobody
who walks over the rubble disappears in it.
"""
from pathlib import Path
import math
import random

import bpy
from mathutils import Matrix, Vector

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / 'art/props/rubble/rubble.blend'
EXPORT = ROOT / 'game/assets/models/props/rubble'

PAINT = ('5a5442', '4a4637', '3a382e')
STEEL = ('403f3b', '302f2d', '232322')
FLOOR = ('57534a', '49463e', '37352f')
RUST = '5b3c2a'


def linear(tag):
    rgb = [int(tag[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(c / 12.92 if c <= .04045 else ((c + .055) / 1.055) ** 2.4 for c in rgb)


class Shape:
    """Triangles with one color for each corner. Lower corners are darker, as if soot had settled there."""

    def __init__(self):
        self.points, self.faces, self.colors = [], [], []

    def add(self, corners, color, shade=1.0):
        first = len(self.points)
        self.points.extend(tuple(c) for c in corners)
        self.faces.append((first, first + 1, first + 2))
        for corner in corners:
            light = shade * (.55 + .45 * min(max(Vector(corner).z / .22, 0), 1))
            self.colors.append(tuple(c * light for c in linear(color)) + (1,))

    def quad(self, a, b, c, d, color, shade=1.0):
        self.add((a, b, c), color, shade)
        self.add((a, c, d), color, shade)

    def loft(self, rings, colors, shade=1.0):
        """A closed skin around rings with the same number of points, with both ends shut."""
        for low, high in zip(rings, rings[1:]):
            for k in range(len(low)):
                n = (k + 1) % len(low)
                self.quad(low[k], low[n], high[n], high[k], colors[k % len(colors)], shade)
        for ring, turn in ((rings[0], -1), (rings[-1], 1)):
            middle = sum(ring, Vector()) / len(ring)
            for k in range(len(ring)):
                a, b = ring[k], ring[(k + 1) % len(ring)]
                self.add((middle, a, b) if turn > 0 else (middle, b, a), colors[0], shade * .8)


def plate(shape, outline, low, high, tilt, rng, top, side):
    """A broken flat piece. The outline runs counterclockwise."""
    bottom = [tilt @ Vector((x, y, low)) for x, y in outline]
    upper = [tilt @ Vector((x * .95, y * .95, high + rng.uniform(-.015, .015))) for x, y in outline]
    middle = sum(upper, Vector()) / len(upper)
    for k in range(len(outline)):
        n = (k + 1) % len(outline)
        shape.add((middle, upper[k], upper[n]), top[0], .97 + .06 * (k % 2))
        shape.quad(bottom[k], bottom[n], upper[n], upper[k], side, .8)


def rod(shape, points, radius, sides, color):
    rings = []
    for k, point in enumerate(points):
        axis = (points[min(k + 1, len(points) - 1)] - points[max(k - 1, 0)]).normalized()
        side = axis.cross(Vector((0, 0, 1))).normalized()
        other = side.cross(axis)
        rings.append([point + (side * math.cos(t) + other * math.sin(t)) * radius
                      for t in (math.tau * i / sides for i in range(sides))])
    shape.loft(rings, (color,))


def slab(rng):
    shape = Shape()
    for (cx, cy), reach, lean in (((-.26, .05), .56, .1), ((.44, -.1), .4, -.17)):
        outline = [(cx + math.cos(a) * reach * rng.uniform(.75, 1.1), cy + math.sin(a) * reach * rng.uniform(.75, 1.1))
                   for a in (math.tau * (k + rng.uniform(-.2, .2)) / 7 for k in range(7))]
        tilt = Matrix.Translation((0, 0, .07)) @ Matrix.Rotation(lean, 4, 'Y') @ Matrix.Rotation(lean * .6, 4, 'X')
        plate(shape, outline, -.05, .13, tilt, rng, FLOOR[lean < 0:], FLOOR[2])
    for y in (-.28, -.05, .2):
        rod(shape, [Vector((.7, y, .12)), Vector((.92, y + .03, .15)), Vector((1.05, y + rng.uniform(-.1, .1), .27))], .016, 3, RUST)
    return shape


def panel(rng):
    """A piece of armored wall, folded where it hit the ground."""
    shape = Shape()
    spine = [Vector((-.68, 0, .03)), Vector((-.2, 0, .11)), Vector((.22, 0, .09)), Vector((.62, 0, .36))]
    half = (.36, .42, .43, .37)
    thick = Vector((0, 0, .045))
    rows = [(p + Vector((rng.uniform(-.05, .05), -w, rng.uniform(-.01, .03))), p + Vector((rng.uniform(-.05, .05), w, rng.uniform(-.01, .03))))
            for p, w in zip(spine, half)]
    for k, ((a, b), (c, d)) in enumerate(zip(rows, rows[1:])):
        shape.quad(a + thick, c + thick, d + thick, b + thick, PAINT[k % 2], 1.05)
        shape.quad(a, b, d, c, STEEL[2])
        shape.quad(a, c, c + thick, a + thick, STEEL[0])
        shape.quad(b, b + thick, d + thick, d, STEEL[0])
    for (a, b), out in ((rows[0], 1), (rows[-1], -1)):
        if out > 0:
            shape.quad(a, a + thick, b + thick, b, STEEL[0])
        else:
            shape.quad(a, b, b + thick, a + thick, STEEL[0])
    # Two ribs and a torn strip of the frame.
    for side in (-.5, .5):
        rod(shape, [p + thick + Vector((0, side * w, .015)) for p, w in zip(spine, half)], .028, 4, PAINT[2])
    rod(shape, [spine[0] + Vector((-.02, -.3, .02)), Vector((-.86, -.1, .06)), Vector((-.98, .16, .17))], .03, 4, STEEL[1])
    return shape


def girder(rng):
    """A bent steel beam with an H profile."""
    shape = Shape()
    path = [Vector((-.95, -.05, .1)), Vector((-.25, .02, .12)), Vector((.4, .1, .17)), Vector((.93, .3, .36))]
    wide, tall, web = .1, .1, .02
    profile = [(-wide, -tall), (wide, -tall), (wide, -tall + web), (web, -tall + web), (web, tall - web), (wide, tall - web),
               (wide, tall), (-wide, tall), (-wide, tall - web), (-web, tall - web), (-web, -tall + web), (-wide, -tall + web)]
    rings = []
    for k, point in enumerate(path):
        axis = (path[min(k + 1, 3)] - path[max(k - 1, 0)]).normalized()
        side = axis.cross(Vector((0, 0, 1))).normalized()
        roll = Matrix.Rotation(k * .16, 3, axis)
        side, up = roll @ side, roll @ side.cross(axis)
        rings.append([point + side * x + up * y for x, y in profile])
    shape.loft(rings, STEEL[:2])
    return shape


def chunk(rng):
    shape = Shape()
    for at, size in ((Vector((0, 0, .11)), .15), (Vector((.27, .1, .06)), .085), (Vector((-.17, .23, .05)), .07), (Vector((.08, -.27, .045)), .06)):
        turn = Matrix.Rotation(rng.uniform(0, 3), 3, Vector((rng.random(), rng.random(), 1)).normalized())
        corner = [at + turn @ Vector((x * size * rng.uniform(.7, 1.1), y * size * rng.uniform(.7, 1.1), z * size * rng.uniform(.6, .9)))
                  for x, y, z in ((-1, -1, -1), (1, -1, -1), (1, 1, -1), (-1, 1, -1), (-1, -1, 1), (1, -1, 1), (1, 1, 1), (-1, 1, 1))]
        color = rng.choice((FLOOR[0], FLOOR[1], PAINT[1]))
        for a, b, c, d in ((4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)):
            shape.quad(corner[a], corner[b], corner[c], corner[d], color, rng.uniform(.9, 1.1))
    return shape


def pipes(rng):
    shape = Shape()
    for y, color, radius in ((-.16, STEEL[0], .042), (0, RUST, .03), (.13, STEEL[1], .042)):
        lift = rng.uniform(.12, .34)
        rod(shape, [Vector((-.62 + rng.uniform(-.1, .1), y, .05)), Vector((-.05, y + rng.uniform(-.06, .06), .07)),
                    Vector((.36, y * 1.5, .1)), Vector((.6 + rng.uniform(-.08, .1), y * 2.2, lift))], radius, 5, color)
    return shape


bpy.ops.wm.read_factory_settings(use_empty=True)
EXPORT.mkdir(parents=True, exist_ok=True)
SOURCE.parent.mkdir(parents=True, exist_ok=True)
for spot, build in enumerate((slab, panel, girder, chunk, pipes)):
    name = f'rubble_{build.__name__}'
    shape = build(random.Random(77 + spot))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(shape.points, [], shape.faces)
    colors = mesh.color_attributes.new(name='Color', type='FLOAT_COLOR', domain='CORNER')
    for corner, color in zip(colors.data, shape.colors):
        corner.color = color
    mesh.color_attributes.active_color = colors
    model = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(model)
    for item in bpy.context.scene.objects:
        item.select_set(item == model)
    bpy.context.view_layer.objects.active = model
    bpy.ops.export_scene.gltf(
        filepath=str(EXPORT / f'{name}.glb'), export_format='GLB', use_selection=True, export_materials='NONE',
        export_texcoords=False, export_vertex_color='ACTIVE', export_active_vertex_color_when_no_material=True)
    top = max(p[2] for p in shape.points)
    assert top < .5, f'{name} is {top:.2f} m high'
    model.location = (spot * 2.6, 0, 0)
    print('BUILT', name, len(shape.faces), 'triangles', [round(d, 2) for d in model.dimensions], 'top', round(top, 2))
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE), compress=True)
