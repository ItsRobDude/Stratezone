"""Build the utility pair from the directional references in an isolated Blender session."""
import json
import math
from pathlib import Path
import sys

import bpy
from mathutils import Matrix

sys.path.insert(0, str(Path(__file__).resolve().parent))
import building_study_common as k
import building_trim as trim
from power_plant_study import curved_pipe
from polish_buildings import pack_references

SOURCE = k.ROOT / 'art/buildings/utility_buildings'
NAMES = ('pylon', 'extractor_refinery')


def post(name, x, y, z0, z1, radius, tint, top=None, count=12, light=False):
    return k.rod(name, (x, y, z0), (x, y, z1), radius, tint, count, light, top)


def pylon():
    k.asset('pylon')
    k.box('Foundation', (0, 0, .085), (1.25, 1.25, .17), 'steel', 0)
    k.shell('Foot_collar', (1.22, 1.22, .1), (1.13, 1.13, .1), .16, .34, 'dark')
    k.shell('Casing', (1.12, 1.12, .14), (.99, .99, .125), .32, 1.03, 'frame', bevel=.025)
    k.shell('Mast', (1.02, 1.02, .16), (.40, .40, .075), .95, 5.23, 'dark', bevel=0)

    # Long interrupted armor over a narrower tensile core. Each face follows the mast taper.
    def half(z):
        return .51 - (z - .95) * .31 / 4.28

    def plate(name, bottom, top, width0, width1, offset, tint, light=False):
        verts = [(x, -half(z) - d, z) for z, width in [(bottom, width0), (top, width1)]
                 for x, d in [(-width/2, offset), (width/2, offset), (width/2, offset-.055), (-width/2, offset-.055)]]
        faces = [(0, 3, 2, 1), (4, 5, 6, 7)] + [(i, (i+1)%4, (i+1)%4+4, i+4) for i in range(4)]
        k.mesh(name, verts, faces, tint, 0, light)

    for i in range(4):
        start = len(k.COLLECTION.objects)
        k.box('Foot_armor', (0, -.539, .615), (.49, .126, .68), 'olive', .035)
        k.box('Front_lock', (0, -.592, .455), (.31, .065, .45), 'dark', .012)
        k.box('Bolt_strip', (0, -.612, .416), (.126, .026, .337), 'steel', 0)
        k.box('Foot_signal', (0, -.604, .808), (.30, .034, .068), 'cyan', 0, True)
        for lo, hi, tint in [(1.05, 1.88, 'olive'), (1.925, 2.27, 'frame'),
                             (2.31, 3.43, 'roof'), (3.48, 4.39, 'olive'), (4.435, 5.09, 'roof')]:
            plate('Lower_wall_panel', lo, hi, 1.26*half(lo), 1.26*half(hi), .038, tint)
        plate('Recess', 1.21, 1.74, .29, .27, .055, 'dark')
        plate('Mast_signal', 1.28, 1.63, .107, .103, .063, 'cyan', True)
        plate('Recess', 2.55, 2.84, .416, .384, .06, 'dark')
        plate('Mast_signal', 2.634, 2.749, .304, .298, .07, 'cyan', True)
        plate('Recess', 4.56, 4.99, .173, .15, .055, 'dark')
        plate('Mast_signal', 4.62, 4.88, .094, .079, .07, 'cyan', True)
        # One continuous steel edge and one larger anchoring shoe on each diagonal.
        k.rod('Corner_rail', (.422, -.422, .81), (.175, -.175, 5.17), .121, 'a1ac9c', 6, top=.052)
        k.box('Corner_casting', (.435, -.435, .62), (.23, .23, .76), 'roof', .038)
        k.box('Anchor', (.434, -.435, .362), (.281, .28, .212), 'steel', .025)
        k.rod('Terminal', (.165, -.165, 5.197), (.165, -.165, 5.266), .066, 'dark', 6)
        k.rod('Feed', (.165, -.165, 5.08), (.165, -.165, 5.45), .051, 'steel', 6)
        rot = i * math.pi / 2
        rotation = Matrix.Rotation(rot, 3, 'Z')
        for obj in list(k.COLLECTION.objects)[start:]:
            obj.location = rotation @ obj.location
            obj.rotation_euler.z += rot
    k.shell('Cuff', (1.075, 1.075, .17), (1.051, 1.051, .17), .926, 1.078, 'dark', bevel=0)
    k.shell('Cuff', (.55, .55, .08), (.515, .515, .08), 5.07, 5.21, 'steel', bevel=0)
    post('Core_light', 0, 0, 5.20, 5.43, .118, 'cyan', count=8, light=True)
    k.shell('Crown', (.517, .517, .08), (.506, .506, .08), 5.395, 5.64, 'roof')
    post('Beacon_socket', 0, 0, 5.63, 5.71, .242, 'dark', .212, 8)
    post('Mast_beacon', 0, 0, 5.709, 6.055, .179, 'cyan', .157, 8, True)
    post('Beacon_lip', 0, 0, 6.053, 6.092, .167, 'steel', .143, 8)
    post('Beacon_light', 0, 0, 6.091, 6.14, .139, '91F7FF', .074, 8, True)


def sleeve(name, outside, inside, bottom, top, tint, light=False):
    """Join two annuli without a disk. The center stays clear through to the map."""
    def loop(radius, z):
        if isinstance(radius, list):
            return [(x, y, z) for x, y in radius]
        return [(radius*math.cos(angle), radius*math.sin(angle), z) for angle in angles]

    angles = [math.tau*i/24 for i in range(24)]
    verts = loop(outside, bottom) + loop(outside, top) + loop(inside, top) + loop(inside, bottom)
    faces = []
    for row in range(4):
        a, b = row*24, ((row+1)%4)*24
        for i in range(24):
            j = (i+1) % 24
            faces.append((a+i, a+j, b+j, b+i))
    return k.mesh(name, verts, faces, tint, light=light)


def deck(name, half, cut, z0, z1, tint):
    # Sample the exact clipped-square foundation along 24 spokes, retaining its eight corners.
    coords = [(half, 0), (half, (half-cut)/2), (half, half-cut), (half-cut/2, half-cut/2),
              (half-cut, half), ((half-cut)/2, half)]
    outline = []
    for i in range(4):
        outline += coords
        coords = [(-y, x) for x, y in coords]
    sleeve(name, outline, 1.09, z0, z1, tint)


def arc(name, angle, span, outer, inner, z0, z1, tint, light=False):
    # Split the collar into replaceable radial segments.
    verts = []
    for i in range(3):
        a = angle + (i-1)*span/2
        verts.extend((r*math.cos(a), r*math.sin(a), z)
                     for r, z in [(outer, z0), (outer, z1), (inner, z1), (inner, z0)])
    faces = [(0, 1, 2, 3), (11, 10, 9, 8)]
    for i in (0, 4):
        faces.extend((i+j, i+(j+1)%4, i+(j+1)%4+4, i+j+4) for j in range(4))
    k.mesh(name, verts, faces, tint, light=light)

def extractor():
    k.asset('extractor_refinery')
    deck('Foundation', 2.5, 1, 0, .235, 'dark')
    deck('Foot_armor', 2.413, .963, .221, .49, 'frame')
    deck('Shoulder_deck', 1.923, .847, .452, 1.38, 'olive')
    deck('Roof_plate', 1.82, .845, 1.353, 1.573, 'roof')

    # The powered annular pickup sits inside a segmented tool-steel retaining ring.
    sleeve('Jaw_flange', 1.59, 1.086, 1.53, 1.78, 'dark')
    sleeve('Collar', 1.447, 1.078, 1.76, 1.948, 'frame')
    sleeve('Milling_lip', 1.177, 1.055, 1.944, 2.003, 'steel')
    sleeve('Core_light', 1.085, .975, 1.536, 1.68, 'cyan', True)
    sleeve('Inner_shoe', 1.09, .964, 1.31, 1.539, 'dark')
    for i in range(12):
        a = math.tau * i/12
        arc('Jaw_armor', a, .485, 1.534, 1.204, 1.77, 1.984, 'steel' if i % 3 else 'roof')
        arc('Jaw_lamp', a, .223, 1.269, 1.208, 1.983, 2.004, 'cyan' if i % 3 == 0 else 'dark', i % 3 == 0)
        post('Jaw_bolt', 1.39*math.cos(a), 1.39*math.sin(a), 1.981, 2.021, .058, 'dark', count=6)
        if i % 3 == 0:
            arc('Throat_light', a, 1.07, 1.088, 1.021, .73, .875, 'cyan', True)

    # Front operator station and the short tread in the footprint.
    k.box('Front_cheek', (.18, -2.035, .914), (2.111, .49, .986), 'roof', .074)
    k.box('Door_recess', (.18, -2.276, .841), (1.16, .109, .77), 'dark', .035)
    k.box('Hatch_insert', (.18, -2.334, .829), (.91, .048, .618), 'frame', .015)
    k.box('Ramp_tread', (.18, -2.409, .308), (1.44, .178, .165), 'steel', .022)
    k.box('Warning_plate', (.18, -2.364, .838), (.758, .027, .478), 'dark', 0)
    k.mesh('Warning_triangle', [(-.09,-2.38,.646),(.45,-2.38,.646),(.18,-2.38,1.038)], [(0,1,2)], 'yellow')
    for z, h in [(.876,.155), (.733,.051)]:
        k.box('Warning_mark', (.18, -2.384, z), (.061, .01, h), 'dark', 0)
    for side in [-1, 1]:
        k.box('Entry_jamb', (.18+side*.851,-2.206,.923), (.334,.397,1.053), 'olive', .045)
        k.box('Bolt', (.18+side*.851,-2.406,.914), (.132,.023,.27), 'steel', 0)
    k.box('Recess', (0,-1.854,1.635), (1.65,.375,.473), 'dark', .044)
    k.box('Front_status', (0,-2.045,1.617), (1.103,.06,.128), 'cyan', 0, True)
    for side in [-1, 1]:
        k.box('Cap_latch', (side*.769,-1.866,1.606), (.24,.423,.564), 'steel', .035)
        k.box('Bolt', (side*.769,-2.083,1.65), (.106,.026,.162), 'dark', 0)

    # Right-side radiator enclosure and rear pump bank. Keep the diagonal shoulders clear.
    k.box('Casing', (1.965,0,.961), (.798,2.925,1.2), 'frame', .064)
    k.box('Radiator_recess', (2.356,0,1.023), (.069,2.485,.749), 'dark', 0)
    for j in range(3):
        y = (j-1)*.958
        k.box('Rib_armor', (2.009,y,1.60), (.725,.899,.30), 'roof', .045)
        k.box('Shoulder_intake', (2.018,y,1.746), (.48,.675,.033), 'dark', 0)
        k.box('Side_service', (2.396,y,.919), (.158,.223,1.094), 'olive', .017)
    k.box('Manifold', (.31,1.994,1.003), (2.49,.735,1.135), 'olive', .075)
    k.box('Rear_vent', (.31,2.355,.948), (1.41,.049,.645), 'dark', 0)
    for x in [-.642,1.268]:
        k.box('Rear_pier', (x,2.226,.961), (.333,.365,1.253), 'roof', .031)
    k.box('Rear_signal', (.31,2.388,1.307), (.823,.038,.081), 'cyan', 0, True)
    k.box('Manifold_cover', (-1.994,-.133,.914), (.802,1.113,1.018), 'frame', .055)
    k.box('Hatch_insert', (-2.412,-.133,.898), (.085,.735,.691), 'olive', .018)

    # A tall separator, a lower return canister and uninterrupted swept elbows.
    x, y = -1.763, 1.077
    for name, lo, hi, r0, r1, color in [
        ('Tank_boot', .325,.632,.573,.527,'dark'), ('Separator',.598,2.58,.453,.453,'olive'),
        ('Tank_collar',.667,.81,.492,.492,'steel'), ('Tank_collar',1.648,1.77,.481,.481,'dark'),
        ('Tank_collar',2.45,2.571,.496,.496,'dark'), ('Separator_dome',2.571,2.782,.461,.299,'steel'),
        ('Tank_cap',2.782,2.868,.29,.29,'dark'), ('Valve',2.868,3.112,.197,.197,'roof')]:
        post(name, x, y, lo, hi, r0, color, r1)
    k.box('Pressure_label', (x-.448,y,2.115), (.071,.476,.475), 'steel', .026)
    for j in [-1,1]:
        k.box('Warning_mark', (x-.494,y+.097*j,2.119), (.034,.079,.254), 'yellow', 0).rotation_euler.x=.34
    k.rod('Feed_collar', (x,.519,2.251),(x,.666,2.251),.189,'steel',10)
    k.rod('Valve_bar', (x-.26,y,3.091),(x+.26,y,3.091),.044,'dark',8)
    x, y = -1.765,-1.377
    post('Return_tank', x,y,.296,1.406,.411,'frame')
    post('Return_flange', x,y,1.28,1.469,.451,'dark')
    post('End_cone', x,y,1.469,1.631,.41,'steel',.239)
    post('Return_collar', x,y,1.62,1.784,.214,'dark')
    k.box('Sight_glass', (x,y-.397,.991), (.177,.045,.365), 'cyan', 0, True)
    curved_pipe('Feed', [(-1.765,-1.377,1.77),(-1.765,-1.377,2.058),(-1.765,-1.322,2.19),
        (-1.765,-1.18,2.251),(-1.765,.675,2.251)], .128, 10)
    for y in [-.96,.364]:
        k.rod('Feed_collar',(-1.765,y,2.251),(-1.765,y+.103,2.251),.162,'steel',10)
    curved_pipe('Rear_return', [(-1.763,1.414,2.167),(-1.763,1.784,2.167),
        (-1.69,1.951,2.167),(-1.523,2.021,2.167),(1.011,2.021,2.167),
        (1.171,2.021,2.101),(1.238,2.021,1.94),(1.238,2.021,1.527)], .146, 10)
    for x in [-.956,.562]:
        k.rod('Pipe_flange',(x,2.021,2.167),(x+.127,2.021,2.167),.187,'steel',10)
    post('Pipe_collar',1.238,2.021,1.518,1.697,.214,'steel')
    curved_pipe('Side_return',[(2.052,-1.172,1.02),(2.052,-1.794,1.02),(1.974,-1.969,1.02),
        (1.791,-2.034,1.02),(1.097,-2.034,1.02)],.109,8)
    k.rod('Pipe_flange',(1.461,-2.034,1.02),(1.56,-2.034,1.02),.149,'steel',8)

    # External cylinder guards and hold-down dogs around the circular head.
    for i in range(4):
        a = math.pi/4+i*math.pi/2
        for r, w, d, h, z, name, color, bevel in [
            (1.716,.398,.502,.346,1.724,'Cap_latch','olive',.033),
            (1.746,.216,.377,.098,1.909,'Jaw_plate','steel',.011),
            (1.758,.096,.214,.025,1.961,'Jaw_guide','dark',0),
            (2.562,.308,.758,.387,.425,'Foot_armor','frame',.043),
            (2.724,.047,.415,.125,.446,'Foot_signal','cyan',0)]:
            obj = k.box(name, (r*math.cos(a),r*math.sin(a),z), (w,d,h), color, bevel, name == 'Foot_signal')
            obj.rotation_euler.z = a
    for side in [-1,1]:
        x = side*.523
        k.box('Rear_access', (x,1.751,1.57), (.783,.371,.137), 'frame', .028)
        k.box('Deck_plate', (x,1.747,1.637), (.626,.242,.049), 'steel', 0)
        k.box('Cheek', (side*1.216,-1.541,1.325), (.301,.448,.5), 'roof', .045)
    k.box('Rear_utility', (-1.968,-.116,1.442), (.543,.686,.068), 'dark', 0)
    k.box('Panel_light', (-2.46,-.125,.896), (.027,.46,.089), 'cyan', 0, True)


def main():
    if not bpy.app.background:
        raise RuntimeError('Run in background Blender with factory startup')
    k.SCENE = 'SZ_UtilityBuildings'
    scene = k.setup()
    scene['status'] = 'Mission utility buildings, one meter per unit. Terrain owns the well.'
    SOURCE.mkdir(parents=True, exist_ok=True)
    bpy.context.preferences.filepaths.save_version = 0
    metrics = []
    for name, build, width, shift in zip(NAMES, (pylon, extractor), (1.25, 5.), (-3.35, 1.25)):
        build()
        bpy.context.view_layer.update()
        for obj in k.COLLECTION.objects:
            trim.unwrap(obj)
        record = k.export_asset(name, k.COLLECTION, [width, width])
        print('UTILITY', record)
        assert record['mesh_parts'] == 1 and record['surfaces'] == 2
        assert all(abs(dim-width)<.001 for dim in record['dimensions'][:2])
        metrics.append(record)
        for obj in k.COLLECTION.objects:
            obj.location.x += shift
    trim.pack_materials(k.MATS.values())
    pack_references(NAMES)
    (SOURCE/'study_metrics.json').write_text(json.dumps(metrics, indent=2)+'\n')
    bpy.context.view_layer.update()
    for area in bpy.context.screen.areas:
        if area.type == 'VIEW_3D':
            area.spaces.active.region_3d.view_distance = 12
            area.spaces.active.region_3d.view_location = (0,0,2.4)
            area.spaces.active.shading.color_type = 'VERTEX'
    bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE/'utility_buildings.blend'), compress=True)


if __name__ == '__main__':
    main()
