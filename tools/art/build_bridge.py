"""Build the road bridge, whole and collapsed, for the map's bridge objects.

    & ./tools/blender.ps1 -Script tools/art/build_bridge.py

It overwrites art/props/bridge/bridge.blend and the two GLBs. The road runs along X and ground level is Z = 0, so most of
the bridge is below it. LENGTH and WIDTH are the size of the map object: troops can walk on all of it.
"""
import json
import math
from pathlib import Path
import random
import sys

import bpy
from mathutils import Euler, Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import building_study_common as k
import building_trim as trim

SOURCE = k.ROOT / 'art/props/bridge'
LENGTH, WIDTH = 262 / 24, 176 / 24
END, SIDE = LENGTH / 2, WIDTH / 2
SEAT = 4.45      # Where the span leaves the concrete on the bank.
LANE = 3.22      # Half the road between the curbs.
TOP = .06
PIER = 1.95
UNDER = -.32
ASPHALT, WORN, DUST = '4d4e4b', '6d6b63', '8a7350'
CONCRETE, PALE, RUST = '87958C', 'aeb3a2', '6b4a33'


def noise(x, y):
    """Smooth value noise, so the paint does not depend on the order things are built in."""
    def at(i, j):
        return random.Random(i * 7919 + j * 104729).random()
    i, j = math.floor(x), math.floor(y)
    u, v = x - i, y - j
    u, v = u * u * (3 - 2 * u), v * v * (3 - 2 * v)
    return (at(i, j) * (1 - u) + at(i + 1, j) * u) * (1 - v) + (at(i, j + 1) * (1 - u) + at(i + 1, j + 1) * u) * v


def blend(a, b, t):
    t = max(0, min(1, t))
    return tuple(p + (q - p) * t for p, q in zip(a, b))


def road_color(x, y):
    """Asphalt, lighter where the wheels run and dusty where the dirt road starts."""
    wheels = math.exp(-((abs(y) - 1.05) / .42) ** 2)
    tone = blend(k.color(ASPHALT), k.color(WORN), .7 * wheels + 1.3 * (noise(x * 1.3, y * 2.1) - .42))
    patch = noise(x * .8 + 17, y * .9 + 5)
    tone = blend(tone, (.035, .035, .033, 1), .8 * (patch - .62) / .2 if patch > .62 else 0)
    dust = (abs(x) - 3.1) / 2.6 * (1.15 - .28 * abs(y)) + .8 * (noise(x * 1.7 + 40, y * 1.7) - .5)
    return blend(tone, k.color(DUST), min(.85, dust))


def scorched(x, y, edge):
    return blend((.012, .011, .010, 1), road_color(x, y), (abs(x) - edge) / .9 + .6 * (noise(x * 3, y * 3) - .5))


def slab(name, starts, ends, ys, z0, z1, columns, paint, tint='concrete'):
    """A deck with a straight or a broken line at both ends. The top is a grid, so it can carry paint."""
    rows = len(ys)
    points = [(a + (b - a) * i / columns, y, z1) for i in range(columns + 1) for a, b, y in zip(starts, ends, ys)]
    faces = [(i * rows + j, (i + 1) * rows + j, (i + 1) * rows + j + 1, i * rows + j + 1)
             for i in range(columns) for j in range(rows - 1)]
    rim = [i * rows for i in range(columns)] + [columns * rows + j for j in range(rows - 1)]
    rim += [i * rows + rows - 1 for i in range(columns, 0, -1)] + list(range(rows - 1, 0, -1))
    top = len(points)
    # The sides get their own corners, or the paint would run down them.
    points += [points[i] for i in rim] + [(points[i][0], points[i][1], z0) for i in rim]
    n = len(rim)
    faces += [(top + i, top + n + i, top + n + (i + 1) % n, top + (i + 1) % n) for i in range(n)]
    faces.append(tuple(top + n + i for i in reversed(range(n))))
    obj = k.mesh(name, points, faces, tint)
    for i, item in enumerate(obj.data.color_attributes['Tint'].data):
        if i < top: item.color = paint(points[i][0], points[i][1])
    return obj


def tilt(objects, at, turn):
    """Move finished pieces together, as one broken lump."""
    spin = Euler(turn).to_matrix()
    for obj in objects:
        obj.location = Vector(at) + spin @ obj.location
        obj.rotation_euler = (spin @ obj.rotation_euler.to_matrix()).to_euler()


def bank(side):
    """The concrete on the bank, with a pillar at each corner. It survives a collapse."""
    middle = side * (END + SEAT) / 2
    depth = END - SEAT
    k.box('Concrete_seat', (middle, 0, -.62), (depth, WIDTH + .34, 1.22), CONCRETE, 0)
    ys = [-LANE + LANE * 2 * i / 8 for i in range(9)]
    slab('Asphalt', [middle - depth / 2 + .1] * 9, [middle + depth / 2 - .1] * 9, ys, -.1, TOP, 2, road_color, ASPHALT)
    for x in (middle - depth / 2 + .05, middle + depth / 2 - .05):
        k.box('Concrete_sill', (x, 0, -.012), (.1, LANE * 2, .16), PALE, 0)
    for y in (-1, 1):
        k.box('Concrete_curb', (middle, y * (LANE + .13), .05), (depth, .26, .3), PALE, .025)
        at = side * (SEAT + .36), y * (SIDE + .03)
        k.box('Concrete_pillar', (*at, .14), (.52, .5, 1.0), CONCRETE, .04)
        k.box('Hazard_lintel', (*at, .5), (.535, .515, .13), 'yellow', 0)
        k.box('Concrete_cap', (*at, .69), (.6, .58, .11), PALE, .03)


def piers():
    for x in (-PIER, PIER):
        k.box('Concrete_pier', (x, 0, -1.55), (.62, WIDTH + .1, 2.44), CONCRETE, 0)
        for y in (-1, 1):
            k.rod('Concrete_nose', (x, y * (SIDE + .1), -2.77), (x, y * (SIDE + .1), -.24), .36, CONCRETE, 10, top=.33)
            k.rod('Nose_cap', (x, y * (SIDE + .1), -.24), (x, y * (SIDE + .1), -.17), .39, PALE, 10)
        k.box('Concrete_edge', (x, 0, -.36), (.8, WIDTH + .2, .16), PALE, 0)


def side_steel(x0, x1, y, posts=True):
    """The girder, the curb and the rail on one side of the road."""
    middle, length = (x0 + x1) / 2, x1 - x0
    parts = [
        k.box('Girder', (middle, y * (SIDE - .05), -.14), (length, .12, .36), 'dark', 0),
        k.box('Girder_top', (middle, y * (SIDE - .04), .055), (length, .2, .05), 'steel', 0),
        k.box('Girder_foot', (middle, y * (SIDE - .02), UNDER), (length, .2, .05), 'frame', 0),
        k.box('Concrete_curb', (middle, y * (LANE + .13), .05), (length, .26, .3), PALE, .025)]
    count = max(1, round(length / .74))
    for i in range(count):
        x = x0 + (i + .5) * length / count
        parts.append(k.box('Girder_rib', (x, y * (SIDE + .04), -.14), (.07, .08, .34), 'frame', 0))
        if posts and i % 2 == 0:
            parts.append(k.box('Rail_post', (x, y * (SIDE - .04), .26), (.09, .1, .4), 'dark', 0))
    if posts:
        parts.append(k.box('Rail_plate', (middle, y * (SIDE - .05), .41), (length, .07, .15), 'steel', 0))
    return parts


def dash(x, length):
    mark = k.mesh('Road_mark', [(x + a, b, TOP + .009) for a, b in
                                ((0, -.055), (length, -.055), (length, .055), (0, .055))], [(0, 1, 2, 3)], 'ivory')
    for item, point in zip(mark.data.color_attributes['Tint'].data, mark.data.vertices):
        item.color = blend(k.color('ivory'), road_color(point.co.x, 0), .25 + .5 * noise(point.co.x * 2.3, 9))
    return mark


def whole():
    k.asset('bridge_whole')
    for side in (-1, 1): bank(side)
    piers()
    ys = [-LANE + LANE * 2 * i / 12 for i in range(13)]
    panels = 5
    for i in range(panels):
        x0, x1 = -SEAT + SEAT * 2 * i / panels + .03, -SEAT + SEAT * 2 * (i + 1) / panels - .03
        slab('Asphalt', [x0] * 13, [x1] * 13, ys, -.16, TOP, 4, road_color, 'dark')
        if i: k.box('Joint', (x0 - .03, 0, -.03), (.07, LANE * 2, .14), 'dark', 0)
    for y in (-1, 1): side_steel(-SEAT, SEAT, y)
    for i in range(7): dash(-4.0 + i * 1.2, .72)
    # A cable duct along the outside.
    for y in (-1, 1):
        k.rod('Duct', (-SEAT, y * (SIDE + .13), -.2), (SEAT, y * (SIDE + .13), -.2), .05, 'dark', 6)


def torn(rng, at, ys, reach):
    return [at + rng.uniform(-reach, reach) for _ in ys]


def broken():
    """The middle is gone. What is left has to say from far away that nobody drives across."""
    rng = random.Random(44)
    k.asset('bridge_broken')
    for side in (-1, 1): bank(side)
    piers()
    ys = [-LANE + LANE * 2 * i / 12 for i in range(13)]
    for side, edge in ((-1, 3.35), (1, 3.55)):
        line = [side * v for v in torn(rng, edge, ys, .34)]
        near = [side * SEAT] * 13
        starts, ends = (near, line) if side < 0 else (line, near)
        slab('Asphalt', starts, ends, ys, -.16, TOP, 3, lambda x, y, e=edge: scorched(x, y, e), 'dark')
        for y, x in zip(ys, line):
            if rng.random() < .8:
                k.rod('Rebar', (x + side * .1, y, -.05), (x - side * rng.uniform(.18, .55), y + rng.uniform(-.1, .1),
                      -.05 - rng.uniform(.02, .3)), .022, RUST, 4)
        for y in (-1, 1):
            a, b = sorted((side * SEAT, side * (edge + rng.uniform(-.35, .1))))
            side_steel(a, b, y, posts=False)
            k.box('Rail_post', (side * (SEAT - .3), y * (SIDE - .04), .26), (.09, .1, .4), 'dark', 0)
            # The rail is bent out over the water.
            k.pipe('Rail_bent', [(side * SEAT, y * (SIDE - .05), .42), (side * 3.5, y * (SIDE - .02), .4),
                                 (side * 2.75, y * (SIDE + .22), .2), (side * 2.3, y * (SIDE + .62), -.42)], .055)

    def lump(at, turn, length, rows, seed):
        pick = random.Random(seed)
        across = [rows[0] + (rows[1] - rows[0]) * i / 6 for i in range(7)]
        middle = sum(rows) / 2
        across = [y - middle for y in across]
        piece = slab('Asphalt', torn(pick, -length / 2, across, .2), torn(pick, length / 2, across, .22), across, -.24, 0, 3,
                     lambda x, y: blend((.03, .03, .028, 1), k.color(WORN), .35 + .7 * noise(x * 2 + seed, y * 2)), CONCRETE)
        tilt([piece], at, turn)

    # Two slabs lean on the piers and slide into the water. Others lie in it.
    lump((-.62, -1.2, -.6), (.06, .3, .07), 2.7, (-LANE, .9), 3)
    lump((.72, 1.35, -.62), (-.08, -.31, -.1), 2.6, (-1.1, LANE), 8)
    lump((-2.75, 1.9, -.5), (.12, .2, .3), 1.3, (0, 1.9), 5)
    lump((2.85, -1.6, -.52), (-.1, -.2, -.25), 1.2, (0, 1.7), 11)
    for y, turn, at in ((-1, (.1, .3, .12), (-.7, -SIDE + .1, -.42)), (1, (-.2, -.24, -.16), (.6, SIDE - .2, -.45))):
        tilt([k.box('Girder', (0, 0, 0), (2.9, .12, .36), 'dark', 0), k.box('Girder_top', (0, 0, .19), (2.9, .2, .05), RUST, 0),
              k.box('Girder_foot', (0, 0, -.19), (2.9, .2, .05), 'frame', 0)], at, turn)
    for _ in range(16):
        size = rng.uniform(.16, .42)
        lumps = k.box('Rubble', (rng.uniform(-3, 3), rng.uniform(-3.4, 3.4), rng.uniform(-.55, -.3)),
                      (size, size * rng.uniform(.6, 1.2), size * .6), rng.choice((CONCRETE, PALE, '5d635b')), 0)
        lumps.rotation_euler = [rng.uniform(-.7, .7) for _ in range(3)]


def main():
    if not bpy.app.background: raise RuntimeError('Run in background Blender with factory startup')
    k.SCENE = 'SZ_Bridge'
    k.EXPORT = k.ROOT / 'game/assets/models/props/bridge'
    scene = k.setup()
    scene['status'] = 'Road bridge for map objects, one meter per unit. Ground level is Z = 0.'
    SOURCE.mkdir(parents=True, exist_ok=True)
    bpy.context.preferences.filepaths.save_version = 0
    metrics = []
    for build, shift in ((whole, -6), (broken, 6)):
        build()
        bpy.context.view_layer.update()
        for obj in k.COLLECTION.objects: trim.unwrap(obj)
        metrics.append(k.export_asset(k.COLLECTION.name, k.COLLECTION, [LENGTH, WIDTH], sunk=True))
        print('BRIDGE', metrics[-1])
        for obj in k.COLLECTION.objects: obj.location.y += shift
    trim.pack_materials(k.MATS.values())
    (SOURCE / 'metrics.json').write_text(json.dumps(metrics, indent=2) + '\n')
    bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE / 'bridge.blend'), compress=True)


if __name__ == '__main__':
    main()
