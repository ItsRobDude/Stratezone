"""Slim Crimson Moon plants down for the RTS camera and add them to art/props/meadow/meadow.blend.

The originals carry 800 to 7,300 triangles and three textures each. These keep the trunk, the frond and the blade
layout, rebuild the leaves as a few large shapes and store color in the vertices, like the first ten meadow props.

    & ./tools/blender.ps1 -Blend art/props/meadow/meadow.blend -Script tools/art/slim_flora.py `
        -ScriptArgs <folder with the original GLBs>

It replaces only the plants listed in PLANTS and leaves every other object in the file alone.
"""
from pathlib import Path
import math
import random
import sys

import bpy
import bmesh
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / 'art/props/meadow/meadow.blend'
EXPORT = ROOT / 'game/assets/models/props/meadow'

BARK = '533d2f'
NEEDLES = ('22402d', '2c4c33', '345638', '3b5f3c')
FERN = ('304f22', '3a5d28', '476d2f')
RUSH = ('5c7433', '71853c', '848f45')
DRY_RUSH = ('a08848', '8c7539')
SEED_HEAD = '4b3422'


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
        self.colors.extend(tuple(c * shade for c in color) + (1,) for shade in light)


def load(path):
    """The source mesh and its loose parts as (material name, points, middle)."""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=str(path), merge_vertices=False)
    added = set(bpy.data.objects) - before
    source = next(o for o in added if o.type == 'MESH')
    names = [slot.material.name.split('.')[0] for slot in source.material_slots]
    mesh = bmesh.new()
    mesh.from_mesh(source.data)
    bmesh.ops.remove_doubles(mesh, verts=list(mesh.verts), dist=.00001)
    seen, parts = set(), []
    for vert in mesh.verts:
        if vert in seen or not vert.link_faces:
            continue
        seen.add(vert)
        group = [vert]
        for a in group:
            for edge in a.link_edges:
                b = edge.other_vert(a)
                if b not in seen:
                    seen.add(b)
                    group.append(b)
        points = [v.co.copy() for v in group]
        parts.append((names[vert.link_faces[0].material_index], points, sum(points, Vector()) / len(points)))
    mesh.free()
    for item in added:
        bpy.data.objects.remove(item, do_unlink=True)
    return parts


def ends(points):
    """The two points of a long thin part that lie furthest apart, the lower or inner one first."""
    a = max(points, key=lambda p: (p - points[0]).length)
    b = max(points, key=lambda p: (p - a).length)
    return sorted((a, b), key=lambda p: p.z + p.xy.length)


def tube(shape, low, high, thick, thin, color, sides):
    axis = (high - low).normalized()
    side = axis.orthogonal().normalized()
    other = axis.cross(side)
    ring = [side * math.cos(k * math.tau / sides) + other * math.sin(k * math.tau / sides) for k in range(sides)]
    for k in range(sides):
        a, b = ring[k], ring[(k + 1) % sides]
        shape.add((low + a * thick, low + b * thick, high + b * thin), color, (.55, .55, .95))
        shape.add((low + a * thick, high + b * thin, high + a * thin), color, (.55, .95, .95))


def slender_conifer(parts, rng):
    shape = Shape()
    trunk = max((p for name, p, _ in parts if name == 'bark'), key=lambda p: max(v.z for v in p))
    top = max(v.z for v in trunk)
    tube(shape, Vector((0, 0, 0)), Vector((0, 0, top * .93)), .17, .03, linear(BARK), 6)
    sprays = sorted(((c, p) for name, p, c in parts if name == 'needles'), key=lambda s: s[0].z)
    for i, (middle, points) in enumerate(sprays):
        # Every other spray is enough, except near the tip where they are small and the trunk would show.
        tip = middle.z > top * .72
        if i % 2 and not tip:
            continue
        reach = max(max(v[k] for v in points) - min(v[k] for v in points) for k in (0, 1)) * (1.15 if tip else .92)
        out = math.atan2(middle.y, middle.x)
        color = linear(rng.choice(NEEDLES))
        glow = .5 + .5 * middle.z / top
        peak = middle + Vector((0, 0, reach * .52))
        rim = []
        for k in range(6):
            turn = out + k * math.tau / 6
            # The outer needles hang, so each layer reads as a skirt.
            drop = reach * (rng.uniform(.06, .4) + .3 * math.cos(turn - out))
            rim.append(middle + Vector((math.cos(turn), math.sin(turn), 0)) * reach * rng.uniform(.8, 1.18) - Vector((0, 0, drop)))
        for k in range(6):
            shape.add((peak, rim[k], rim[(k + 1) % 6]), color, (glow * 1.12, glow * .84, glow * .84))
    return shape


def fern(parts, rng):
    shape = Shape()
    for name, points, _ in parts:
        if name != 'flora_dark':
            continue
        root, tip = ends(points)
        length = (tip - root).length
        across = (tip - root).cross(Vector((0, 0, 1))).normalized()
        color = linear(rng.choice(FERN))
        spine = []
        for along, width in ((.12, .035), (.42, .16), (.75, .12), (1, 0)):
            at = root.lerp(tip, along)
            # The stem arches. Take the height it has here.
            near = min(points, key=lambda p: (p.xy - at.xy).length)
            spine.append((Vector((at.x, at.y, near.z)), width * length / .72, .5 + .55 * along))
        for (a, wide_a, dark), (b, wide_b, bright) in zip(spine, spine[1:]):
            for side in (-1, 1):
                fold = Vector((0, 0, -.35))
                edge_a, edge_b = a + (across * side + fold) * wide_a, b + (across * side + fold) * wide_b
                tint = 1 if side > 0 else .8
                shape.add((a, b, edge_a), color, (dark * tint, bright * tint, dark * tint))
                if wide_b:
                    shape.add((edge_a, b, edge_b), color, (dark * tint, bright * tint, bright * tint))
    return shape


def rushes(parts, rng):
    shape = Shape()
    for name, points, middle in parts:
        if name == 'bark':
            half = Vector((0, 0, .055))
            for k in range(3):
                a, b = (Vector((math.cos(t), math.sin(t), 0)) * .03 for t in (k * math.tau / 3, (k + 1) * math.tau / 3))
                shape.add((middle + half, middle + a, middle + b), linear(SEED_HEAD))
                shape.add((middle - half, middle + a, middle + b), linear(SEED_HEAD), (.7, .7, .7))
            continue
        root, tip = min(points, key=lambda p: p.z), max(points, key=lambda p: p.xy.length + p.z)
        bend = max(points, key=lambda p: p.z - .5 * abs((p - root).length - (tip - root).length * .6))
        across = (tip - root).cross(Vector((0, 0, 1)))
        across = (across.normalized() if across.length > .01 else Vector((1, 0, 0))) * .024
        color = linear(rng.choice(DRY_RUSH if 'russet' in name else RUSH))
        knee = root.lerp(bend, .7)
        shape.add((root - across, root + across, knee + across * .8), color, (.4, .4, .85))
        shape.add((root - across, knee + across * .8, knee - across * .8), color, (.4, .85, .85))
        shape.add((knee - across * .8, knee + across * .8, tip), color, (.85, .85, 1.15))
    return shape


# Name, how to build it and where it lies in the Blender file.
PLANTS = {
    'conifer_slender': (slender_conifer, (0, 18, 0)),
    'fern_clump': (fern, (7, 18, 0)),
    'tussock_rush_clump': (rushes, (14, 18, 0)),
}


def main(originals):
    for name, (build, place) in PLANTS.items():
        shape = build(load(originals / f'{name}.glb'), random.Random(818))
        low = min(p[2] for p in shape.points)
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata([(x, y, z - low) for x, y, z in shape.points], [], shape.faces)
        colors = mesh.color_attributes.new(name='Color', type='FLOAT_COLOR', domain='CORNER')
        for corner, color in zip(colors.data, shape.colors):
            corner.color = color
        mesh.color_attributes.active_color = colors
        old = bpy.data.objects.get(name)
        if old:
            bpy.data.objects.remove(old, do_unlink=True)
        plant = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(plant)
        for item in bpy.context.scene.objects:
            item.select_set(item == plant)
        bpy.context.view_layer.objects.active = plant
        bpy.ops.export_scene.gltf(
            filepath=str(EXPORT / f'{name}.glb'), export_format='GLB', use_selection=True, export_materials='NONE',
            export_texcoords=False, export_vertex_color='ACTIVE', export_active_vertex_color_when_no_material=True)
        plant.location = place
        print('SLIMMED', name, len(shape.faces), 'triangles', [round(d, 2) for d in plant.dimensions])
    for leftovers in (bpy.data.meshes, bpy.data.materials, bpy.data.images):
        for item in [i for i in leftovers if not i.users]:
            leftovers.remove(item)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE), compress=True)


main(Path(sys.argv[sys.argv.index('--') + 1]))
