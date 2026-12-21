"""Targeted finish for the revised, editable Hub and field studies. Run in background Blender."""
import json
import math
from pathlib import Path
import sys

import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import building_study_common as kit
import build_colony_hub_study as hub
import building_trim as trim

LAYOUT = {'barracks': (-7, 1), 'power_plant': (0, 1), 'defense_tower': (4.5, 1),
          'gun_tower': (8.2, 1), 'rocket_tower': (11.9, 1)}


def parts(key):
    return [o for o in kit.COLLECTION.objects if o.name.split('.')[0] == kit.COLLECTION.name + '_' + key]


def tint(obj, value):
    obj.color = kit.color(value)
    for c in obj.data.color_attributes['Tint'].data:
        c.color = obj.color


def move_plane(obj, axis, low, high):
    """Resize in world coordinates, leaving the other dimensions and the object's origin alone."""
    inv = obj.matrix_world.inverted()
    xyz = [obj.matrix_world @ v.co for v in obj.data.vertices]
    start, end = min(p[axis] for p in xyz), max(p[axis] for p in xyz)
    for v, p in zip(obj.data.vertices, xyz):
        p[axis] = low + (high-low) * (p[axis]-start) / (end-start)
        v.co = inv @ p
    obj.data.update()


def fit_hub():
    objects = bpy.data.collections['Hub_Editable'].objects
    # The height pass left a small air gap beneath the solid foundation and the ramp.
    move_plane(objects['Foundation_octagonal'], 2, 0, .38)
    ramp = objects['Entry_ramp_walkable']
    for v in ramp.data.vertices:
        if v.co.z < .10:
            v.co.z = 0
        elif v.co.y < -5:
            v.co.z = .045
    ramp.data.update()
    rise = (.52-.045)/2.13
    for obj in list(objects):
        n = obj.name
        if n.startswith('Ramp_tread'):
            obj.rotation_euler.x = math.atan(rise)
            obj.location.z = .045 + (obj.location.y+5.58)*rise + .012
        elif n.startswith('Ramp_edge'):
            obj.rotation_euler.x = math.atan(rise)
            obj.location.z = .316
            obj.scale.y = 2.13*math.sqrt(1+rise*rise)/2.21
            obj.location.y = -4.515
        elif n.startswith('Ramp_hazard'):
            obj.rotation_euler.x = math.atan(rise)
            obj.location.z = .316+(obj.location.y+4.515)*rise+.081
        elif n.startswith('Front_fastener'):
            # The two displaced door studs were hanging over the ramp after the entrance refit.
            if abs(obj.location.x) < 1.4:
                obj.location.x = math.copysign(1.46, obj.location.x)
                move_plane(obj, 1, -3.954, -3.900)
            else:
                move_plane(obj, 1, -3.687, -3.617)
        elif n.startswith('Front_lower_panel'):
            move_plane(obj, 1, -3.74, -3.399)
        elif n == 'Mast_upper':
            move_plane(obj, 2, 7.528, 8.751)
        elif n.startswith('Rear_status'):
            obj.location.y -= .026
        elif n.startswith('Front_cheek_seam'):
            obj.location.y += .012
        elif n.startswith('Shoulder_seam'):
            obj.location.z -= .013
        elif n.startswith('Side_indicator'):
            obj.location.x -= math.copysign(.038, obj.location.x)
        elif n.startswith('Mast_aux'):
            move_plane(obj, 2, 6.772, 7.96 if n.endswith('0.25') else 7.74)
        elif n.startswith('Shoulder_pipe_lower'):
            move_plane(obj, 2, 4.095, 4.42)
        elif n.startswith('Insignia_'):
            obj.location.y -= .045
            tint(obj, 'F1E5B2')
        elif n == 'Entry_lintel_light':
            obj.location.y += .009
            obj.location.z += .042
        elif n.startswith('Command_glass'):
            # Close the reveal at the four chamfered corners.
            if int(n.split('_')[2]) % 2:
                obj.scale.y *= 1.5
        elif n.startswith('Corner_') and n.endswith('_shoulder'):
            tint(obj, '424B43')
    hub.box('Rear_status_bezel', (0,3.585,.969), (2.06,.147,.234),'dark','Frame',.026)
    hub.box('Insignia_inlay', (0,-4.027,3.559), (1.87,.073,.425),'dark','Frame',.023)
    hub.box('Door_threshold', (0,-3.65,.470), (2.62,.52,.10),'steel','Frame',.015)
    # Reinstate the missing physical connection from the azimuth yoke to the reflector.
    hub.rod('Dish_elevation_neck', (.573,.549,7.02), (.573,.54,7.38), .165, 'dark', sides=12)
    hub.rod('Dish_trunnion', (.123,.55,7.112), (1.023,.55,7.112), .14, 'steel', sides=10)
    hub.rod('Dish_foot', (.573,.54,6.42), (.573,.54,6.56), .415, 'dark', sides=12)
    hub.box('Dish_bed', (.573,.54,6.448), (1.32,1.27,.054),'frame','Frame',.05)
    for side in (-1,1):
        # Recessed shoulder service trays and a darker armor rail around the entrance.
        hub.box('Shoulder_intake', (side*3.278,-.974,4.144),(.79,1.40,.055),'steel','Frame',.02)
        hub.box('Shoulder_service', (side*3.53,.994,4.139),(.48,1.35,.066),'armor','Paint',.021)
        hub.box('Front_lock', (side*2.18,-3.535,2.286),(1.03,.26,1.07),'armor','Paint',.045)
        for sign in (-1,1):
            hub.box('Corner_cuff', (side*3.43,sign*3.02,3.52),(1.25,1.38,.26),'frame','Frame',.055)
            hub.box('Deck_pedestal', (side*2.97,sign*2.60,4.156),(.71,.72,.093),'armor','Paint',.028)
        hub.box('Door_lock', (side*.245,-3.752,1.63),(.31,.098,.36),'steel','Frame',.034)
        hub.box('Door_eye', (side*.245,-3.806,1.65),(.19,.032,.094),'light','Team',0)
    tint(objects['Dish_concave_reflector'], '92947A')


def fit_barracks():
    # Both wing insignia were single-sided. Their mirrored feathers need the same outward normal.
    for obj in parts('Wing') + parts('Badge'):
        roof = obj.location.z > 3
        normal = obj.matrix_world.to_3x3() @ obj.data.polygons[0].normal
        if (normal.z if roof else -normal.y) < 0:
            obj.data.flip_normals()
        if roof:
            obj.location.y += .075
            obj.location.z = 3.649
            obj.scale.x *= 1.16
        else:
            obj.location.y -= .012
        tint(obj,'F3EACE')
    kit.box('Badge_inlay', (0,-2.809,2.983),(1.37,.038,.321),'frame',.015)
    kit.box('Roof_insignia_bed', (0,-.33,3.625),(1.81,.52,.038),'frame',.012)
    for o in parts('Door_guide'):
        o.location.x += math.copysign(.046,o.location.x)
        o.location.y += .014
    for o in parts('Panel_seam'):
        o.location.x -= math.copysign(.009,o.location.x)
    for o in parts('Apron_mark'):
        o.location.z -= .004
    for o in parts('Ramp_tread'):
        o.rotation_euler.x = math.atan(.2)
        o.location.z -= .007
    for o in parts('Structural_rib_0') + parts('Structural_rib_1') + parts('Structural_rib_2') + parts('Structural_rib_3'):
        # Expose the arch over the outer armor. Its original crown was buried under the roof plates.
        for v in o.data.vertices:
            if v.co.z > 2.6:
                v.co.x *= 1.041
                v.co.z += .124
        o.data.update()
    for s in (-1,1):
        for y in (-2.42,-.83,.83,2.42):
            kit.box('Rib_clamp',(s*1.34,y,3.493),(.37,.262,.185),'edge',.019).rotation_euler.y=s*.61
            kit.box('Post_foot',(s*1.878,y,.485),(.24,.396,.41),'frame',.019)
        kit.box('Entry_beacon',(s*1.42,-2.668,2.304),(.29,.16,.47),'dark',.032)
        kit.box('Entry_signal',(s*1.42,-2.758,2.35),(.155,.044,.16),'cyan',0,True)
        rail=kit.box('Ramp_rail',(s*1.021,-3.395,.188),(.082,1.392,.103),'dark',.008)
        rail.rotation_euler.x = math.atan(.2)
        kit.box('Rear_pier',(s*1.341,2.634,1.49),(.42,.191,2.42),'frame',.041)
    # Ground the outer stop blocks in individual mounting plates.
    for y in (-1.7,-.6,.5,1.6):
        kit.box('Apron_stop_sole',(2.988,y,.09),(.425,.458,.085),'frame',.01)
        kit.box('Apron_stop_cap',(3.04,y,.328),(.196,.236,.037),'yellow',0)
    kit.box('Apron_spline',(2.007,.06,.056),(.158,4.956,.105),'frame',0)
    kit.box('Aerial_gland',(-.8,-1.9,3.797),(.149,.146,.149),'steel',0)
    kit.box('Rear_lintel',(0,2.655,2.776),(2.45,.242,.19),'frame',.021)


def fit_plant():
    for o in parts('Flange_bolt') + parts('Anchor_bolt'):
        o.location.z -= .012
    for o in parts('Hatch_fastener'):
        o.location.y += .017
    for o in parts('Switch'):
        o.location.y += .037
    for o in parts('Status_screen') + parts('Screen_trace'):
        o.location.y += .004
    for o in parts('Warning_mark') + parts('Warning_dot'):
        o.location.y += .016
    for o in parts('Warning') + parts('Hazard_stripe'):
        o.location.y += .006
    for o in parts('Pressure_jacket'):
        tint(o, '3CAAB8')
    for o in parts('Steam_throat'):
        o.location.z -= .162
        tint(o, '152327')
    from power_plant_study import ring
    for side in (-1,1):
        x=side*.78
        glow=ring('Throat_light',(x,.22),.329,.269,4.498,4.563,'cyan',12)
        glow.data.materials[0]=kit.MATS['Light']
        kit.rod('Throat_cap',(x,.22,4.445),(x,.22,4.49),.324,'cyan',12,True)
        kit.box('Service_valve',(x,-.952,2.052),(.333,.406,.096),'frame',.015)
        kit.box('Conduit_brace',(side*1.30,-.958,1.802),(.196,.55,.09),'edge',0)
    for s in (-1,1):
        kit.box('Rear_tab',(s*1.125,1.459,1.051),(.16,.226,.82),'frame',0)


def bore(x, y, z, outer, inner, length):
    # A continuous lip with an inner wall and dark recessed end, open toward local -Y.
    count=12
    points=[(x+r*math.cos(i*math.tau/count),d,z+r*math.sin(i*math.tau/count))
            for r,d in ((outer,y+length),(outer,y),(inner,y),(inner,y+length))
            for i in range(count)]
    quads=[]
    for j in range(4):
        for i in range(count):
            a,b=j*count,((j+1)%4)*count
            ii=(i+1)%count
            quads.append((a+i,a+ii,b+ii,b+i))
    lip=kit.mesh('Recessed_lip', points, quads, 'steel')
    for vertex, shade in zip(lip.data.vertices, lip.data.color_attributes['Tint'].data):
        if math.hypot(vertex.co.x-x,vertex.co.z-z)<(outer+inner)*.5:
            shade.color=kit.color('151A1A')
    kit.rod('Breech_shadow',(x,y+length-.026,z),(x,y+length+.025,z),inner*1.09,'090E12',12)


def fit_tower(name):
    for o in parts('Concrete_wear'):
        bpy.data.objects.remove(o,do_unlink=True)
    for o in parts('Upper_cyan_slit'):
        o.location.x *= .993
        o.location.y *= .993
    for o in parts('Concrete_core') + parts('Concrete_panel'):
        tint(o,'A9ADA3')
    for i in range(4):
        a=math.pi*i/2
        def panel(n,x,y,z,w,d,h,c,bevel=0):
            p=kit.box(n,(x*math.cos(a)-y*math.sin(a),x*math.sin(a)+y*math.cos(a),z),(w,d,h),c,bevel)
            p.rotation_euler.z=a
        panel('Crown_socket',0,-1.015,4.28,1.318,.032,.22,'dark')
        panel('Sill',0,-.926,2.426,1.76,.086,.142,'frame',.012)
        panel('Access_threshold',0,-1.117,.571,1.065,.165,.083,'steel')
        panel('Cap_latch',.936,-.936,4.64,.308,.308,.073,'frame',.017)
        panel('Corner_rail',.891,-.891,3.229,.146,.146,1.65,'frame',.016)
        panel('Foot_collar',.973,-.973,.721,.356,.357,.115,'steel',.012)
    if name=='defense_tower':
        kit.rod('Field_ring',(0,0,4.548),(0,0,4.675),.676,'frame',16)
        kit.rod('Field_collar',(0,0,4.67),(0,0,4.723),.547,'cyan',16,True)
        kit.rod('Emitter_insulator',(0,0,4.711),(0,0,4.739),.45,'dark',16)
        kit.box('Emitter',(0,0,4.788),(.49,.49,.08),'dark',.026)
        kit.box('Emitter_lamp',(0,0,4.83),(.31,.31,.037),'cyan',.014,True)
        return
    # Both moving assemblies share the original 4.58 m yaw bearing.
    kit.rod('Bearing_race',(0,0,4.555),(0,0,4.64),.68,'steel',16)
    kit.PART='Turret'
    for o in parts('Muzzle')+parts('Tube_lip')+parts('Bore')+parts('Tube_bore'):
        bpy.data.objects.remove(o,do_unlink=True)
    if name=='gun_tower':
        bore(0,-1.989,5.10,.196,.119,.379)
        kit.rod('Barrel_sleeve',(0,-.798,5.10),(0,-1.269,5.10),.182,'frame',12)
        kit.rod('Sleeve_band',(0,-1.234,5.10),(0,-1.312,5.10),.191,'steel',12)
        kit.box('Mantlet_shroud',(0,-.593,5.261),(.895,.338,.424),'dark',.049)
        for s in (-1,1):
            kit.box('Turret_cheek',(s*.57,0,5.203),(.137,.895,.55),'frame',.028)
            kit.box('Turret_side_plate',(s*.643,0,5.223),(.063,.735,.384),'roof',.013)
            kit.box('Sight_lens',(s*.334,-.775,5.301),(.129,.047,.086),'cyan',0)
            kit.box('Counterweight',(s*.355,.613,5.13),(.268,.321,.523),'frame',.032)
        kit.box('Hatch_insert',(0,.12,5.663),(.439,.489,.045),'roof',.015)
    else:
        kit.rod('Traverse_flange',(0,0,4.752),(0,0,4.89),.721,'frame',16)
        for s in (-1,1):
            x=s*.31
            bore(x,-1.823,5.19,.249,.172,.199)
            kit.rod('Tube_root',(x,-.815,5.19),(x,-1.163,5.19),.258,'frame',12)
            kit.rod('Tube_warning',(x,-1.415,5.19),(x,-1.491,5.19),.219,'yellow',12)
            kit.box('Pod_side',(s*.913,0,5.255),(.099,1.071,.652),'frame',.024)
            kit.box('Pod_shoulder',(s*.635,.024,5.641),(.231,1.339,.145),'frame',.016)
            kit.box('Pod_latch',(s*.638,-.541,5.711),(.237,.177,.061),'yellow',0)
        for o in parts('Launcher_status'):
            o.location.x=math.copysign(.967,o.location.x)
        kit.box('Rear_vent',(0,.853,5.466),(1.155,.119,.258),'dark',.012)
    kit.PART='Body'


def load_source(path, group, key, target):
    bpy.ops.wm.open_mainfile(filepath=str(path))
    bpy.context.preferences.filepaths.save_version = 0
    scene=bpy.context.scene
    assert scene.name == group and scene.get(key)==target, 'Unexpected building revision'
    return scene


def material_slots(label, names):
    mats = {name:bpy.data.materials['SZ_'+label+'_'+name] for name in names}
    # GLBs supply their Tint and UV. Keep texture data shared outside the six files.
    for mat in mats.values():
        nodes=mat.node_tree.nodes
        shader=next(n for n in nodes if n.type=='BSDF_PRINCIPLED')
        rgb=next(n for n in nodes if n.type=='VERTEX_COLOR')
        mat.node_tree.links.new(rgb.outputs['Color'],shader.inputs['Base Color'])
        for node in list(nodes):
            if node.get('study_trim'):
                nodes.remove(node)
    return mats


def pack_references(names):
    # These are comparison images rather than shader inputs. Keep them on save.
    for name in names:
        for path in sorted((kit.ROOT/'game/assets/buildings'/name/'directional').glob('*.png')):
            image=bpy.data.images.load(str(path),check_existing=True)
            image.use_fake_user=True
            if not image.packed_file: image.pack()
            image.filepath=bpy.path.relpath(str(path))


def polish(source):
    trim.build_maps()
    scene=load_source(source/'colony_hub/colony_hub_study.blend',hub.SCENE_NAME,'entry_revision',2)
    assert scene['height_revision']==1
    hub.MATERIALS=material_slots('Hub',('Paint','Frame','Team','Glass'))
    if not scene.get('finish_revision'):
        fit_hub()
    bpy.context.view_layer.update()
    for obj in bpy.data.collections['Hub_Editable'].objects:
        trim.unwrap(obj)
    metrics=hub.stats()
    print(metrics)
    assert metrics['triangles']<=12000 and abs(metrics['bounds_min'][2])<.001
    hub.export_glb()
    trim.pack_materials(hub.MATERIALS.values())
    pack_references(['colony_hub'])
    scene['finish_revision']=1
    hub.save()

    scene=load_source(source/'field_buildings/field_buildings.blend',kit.SCENE,'industrial_revision',1)
    kit.MATS=material_slots('Field',('Paint','Light'))
    footprints=json.loads((kit.ROOT/'game/data/buildings/buildings.json').read_text())['records']
    sizes={r['id'].removeprefix('building_'):r['footprint'][0]['size'] for r in footprints
           if r['footprint'][0]['shape']=='rect'}
    records=[]
    for name,(x,y) in LAYOUT.items():
        kit.COLLECTION=bpy.data.collections[name]
        kit.PART='Body'
        offset=Vector((x,y,0))
        for o in kit.COLLECTION.objects:
            o.location-=offset
        bpy.context.view_layer.update()
        foundation=parts('Foundation')[0]
        fp=[sizes[name]['x'],sizes[name]['y']]
        assert foundation.location.xy.length<.001
        assert all(abs(foundation.dimensions[j]-fp[j])<.001 for j in (0,1))
        if not scene.get('finish_revision'):
            if name=='barracks': fit_barracks()
            elif name=='power_plant': fit_plant()
            else: fit_tower(name)
        bpy.context.view_layer.update()
        for obj in kit.COLLECTION.objects: trim.unwrap(obj)
        pivot=4.58 if name in ('gun_tower','rocket_tower') else None
        records.append(kit.export_asset(name,kit.COLLECTION,fp,pivot))
        print(name,records[-1]['triangles'])
        for obj in kit.COLLECTION.objects: obj.location+=offset
    trim.pack_materials(kit.MATS.values())
    pack_references(LAYOUT)
    (kit.SOURCE/'study_metrics.json').write_text(json.dumps(records,indent=2)+'\n')
    scene['finish_revision']=1
    scene['status']='Industrial finish 1, editable lineup, provisional dimensions'
    bpy.ops.wm.save_as_mainfile(filepath=str(kit.SOURCE/'field_buildings.blend'))


if __name__=='__main__':
    if not bpy.app.background:
        raise RuntimeError('Use a separate Blender background process')
    args=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
    polish(Path(args[0]).resolve() if args else kit.SOURCE.parent)
