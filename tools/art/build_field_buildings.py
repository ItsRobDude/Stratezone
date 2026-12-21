"""Author five sprite-led buildings, export at meters, then stage a scale lineup.

Run build() via runpy in an empty Blender session. Existing scenes are preserved.
The model bases use current content footprints; scenery aprons stay decorative.
"""
import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent))
import building_study_common as k
import bpy
import json
import math
from mathutils import Vector


def barracks():
    k.asset('barracks')
    k.box('Foundation', (0,0,.14),(4,5.5,.28),'dark',0)
    # Extruded clipped arch preserves the long rounded armored-hall silhouette.
    profile=[(-1.86,.28),(1.86,.28),(1.86,2.62),(1.65,3.13),
             (1.15,3.52),(-1.15,3.52),(-1.65,3.13),(-1.86,2.62)]
    def arch(name, y0,y1,expand,tint):
        points=[(x*(1+expand),y,z+expand) for y in (y0,y1) for x,z in profile]
        k.mesh(name,points,[tuple(reversed(range(8))),tuple(range(8,16))]+
               [(i,(i+1)%8,(i+1)%8+8,i+8) for i in range(8)],tint,.035)
    arch('Hall',-2.65,2.65,0,'olive')
    for i,y in enumerate((-2.42,-.83,.83,2.42)):
        arch('Structural_rib_'+str(i),y-.10,y+.10,.027,'dark')
        for side in (-1,1):
            k.box('Rib_armor',(side*1.9,y,1.18),(.18,.33,1.60),'roof')
            k.box('Rib_shoulder',(side*1.74,y,2.86),(.25,.39,.40),'roof',.055)
    for side in (-1,1):
        for j,y in enumerate((-1.6,0,1.6)):
            k.box('Window_recess',(side*1.88,y,2.22),(.07,1.18,.43),'dark')
            k.box('Cyan_window',(side*1.925,y,2.23),(.025,.90,.17),'cyan',.007,True)
            k.box('Window_sill',(side*1.94,y,2.02),(.10,1.10,.08),'edge',.012)
            k.box('Lower_wall_panel',(side*1.9,y,1.02),(.08,1.18,.68),'roof')
            for dz in (-.12,.12):
                k.box('Panel_seam',(side*1.95,y,1.02+dz),(.015,.9,.025),'dark',0)
        k.box('Service_crate',(side*1.65,-2.52,.63),(.45,.42,.63),'roof',.04)
    for y in (-1.65,0,1.65):
        k.box('Roof_plate',(0,y,3.56),(2.18,1.43,.12),'roof',.05)
        k.box('Roof_vent',(0,y+.23,3.655),(.88,.55,.12),'dark',.025)
        for x in (-.28,0,.28):
            k.box('Vent_slat',(x,y+.23,3.73),(.09,.43,.045),'steel',.007)
    # Door plane is 2.50 m high above a 0.28 m threshold.
    k.box('Door_recess',(0,-2.682,1.55),(2.05,.10,2.58),'dark',.035)
    for side in (-1,1):
        k.box('Door_leaf',(side*.46,-2.75,1.53),(.89,.08,2.5),'frame',.025)
        k.box('Door_inset',(side*.46,-2.798,1.58),(.63,.025,1.96),'dark',.04)
        k.box('Door_light',(side*.46,-2.818,2.20),(.15,.02,.20),'cyan',.012,True)
        k.box('Door_jamb',(side*1.12,-2.72,1.58),(.20,.12,2.62),'roof',.035)
        k.box('Door_guide',(side*.98,-2.8,1.5),(.045,.035,1.83),'cyan',0,True)
    k.box('Lintel',(0,-2.71,2.96),(2.47,.20,.35),'roof',.05)
    k.badge(-2.822,3.0,.5)
    before=set(k.COLLECTION.objects)
    k.badge(0,0,.75)
    from mathutils import Matrix
    for obj in set(k.COLLECTION.objects)-before:
        obj.matrix_world=Matrix.Translation((0,-.4,3.635))@Matrix.Rotation(-math.pi/2,4,'X')
    k.mesh('Walkable_ramp',[(-1.05,-4.1,0),(1.05,-4.1,0),(1.05,-2.7,.28),(-1.05,-2.7,.28)],[(0,1,2,3)],'frame')
    for j in range(7):
        y=-3.94+j*.18
        k.box('Ramp_tread',(0,y,(y+4.1)*.2+.018),(1.98,.055,.027),'steel',0)
    k.box('Walkable_apron',(2.64,.05,.035),(1.28,5.1,.07),'roof',.06)
    for y in (-1.7,-.6,.5,1.6):
        k.box('Apron_mark',(2.63,y,.078),(.65,.07,.012),'yellow',0)
        k.box('Low_bollard',(3.04,y,.19),(.20,.24,.28),'dark',.025)
    k.box('Aerial_mount',(-1,-1.9,3.64),(.50,.60,.26),'frame')
    k.box('Aerial_boot',(-1,-1.9,3.83),(.22,.28,.31),'dark',.035)
    k.rod('Aerial',(-1,-1.9,3.65),(-1,-1.9,5.02),.045,'dark',8,top=.018)
    k.rod('Short_aerial',(-.80,-1.9,3.7),(-.80,-1.9,4.38),.026,'steel',8)
    k.box('Rear_utility_hatch',(0,2.68,1.46),(1.4,.08,1.66),'dark')
    for z in (.9,1.15,1.4,1.65,1.9):
        k.box('Rear_louver',(0,2.735,z),(1.22,.06,.08),'steel',.006)


def power_plant():
    from power_plant_study import build
    build()


def tower(name):
    k.asset(name)
    k.box('Foundation',(0,0,.13),(2.5,2.5,.26),'dark',0)
    k.shell('Foot_armor',(2.40,2.40,.18),(2.18,2.18,.16),.26,.53,'roof')
    k.shell('Concrete_core',(1.99,1.99,.12),(1.66,1.66,.10),.49,4.25,'concrete',bevel=.02)
    k.shell('Lower_armor',(2.20,2.20,.15),(1.88,1.88,.13),.52,1.7,'olive')
    k.shell('Waist_seam',(1.86,1.86,.12),(1.85,1.85,.12),2.39,2.51,'dark',bevel=0)
    for sx in (-1,1):
        for sy in (-1,1):
            k.shell('Corner_buttress',(.44,.44,.04),(.28,.28,.03),.36,1.92,
                    'frame',(sx*.91,sy*.91))
            k.box('Corner_toe',(sx*1.02,sy*1.02,.47),(.39,.39,.49),'dark',.04)
            k.box('Top_corner',(sx*.94,sy*.94,4.25),(.45,.45,.61),'dark',.06)
            k.box('Corner_cap',(sx*.94,sy*.94,4.585),(.43,.43,.07),'steel',.015)
    for side in range(4):
        # Build each face locally, then rotate around the center.
        before=set(k.COLLECTION.objects)
        k.box('Base_hatch',(0,-1.077,.99),(.87,.09,.81),'dark')
        for x in (-.68,.68):
            k.box('Lower_face_armor',(x,-1.077,1.28),(.25,.12,.63),'roof',.03)
        for x in (-.79,.79):
            k.box('Concrete_edge_strip',(x,-.91,3.07),(.09,.06,1.33),'frame',.009)
        for z in (.76,1.0,1.24): k.box('Base_louver',(0,-1.132,z),(.65,.04,.09),'steel',.006)
        k.box('Concrete_panel',(0,-.939,2.03),(1.39,.035,.52),'concrete',.02)
        k.box('Upper_vent',(0,-.867,3.62),(.89,.08,.29),'dark',.016)
        k.box('Upper_cyan_slit',(0,-.919,3.64),(.64,.022,.055),'cyan',0,True)
        # Sparse chips at RTS-visible size, no texture or extra material surface.
        for x,z,w in ((-.53,2.08,.11),(.38,2.23,.14),(.59,3.02,.09),(-.38,3.25,.10)):
            depth=.995-(z-.49)*(.165/3.76)+.014
            k.mesh('Concrete_wear',[(x,-depth,z),(x+w,-depth,z+.018),
                                  (x+w*.65,-depth,z+.10),(x-.02,-depth,z+.07)],[(0,1,2,3)],'chip')
        bpy.context.view_layer.update()
        for obj in set(k.COLLECTION.objects)-before:
            from mathutils import Matrix
            obj.matrix_world=Matrix.Rotation(side*math.pi/2,4,'Z')@obj.matrix_world
    k.shell('Crown_lower',(1.99,1.99,.19),(2.02,2.02,.19),3.97,4.12,'dark')
    k.shell('Crown',(2.04,2.04,.20),(2.04,2.04,.20),4.12,4.47,'olive')
    for side in (-1,1):
        k.box('Wall_socket_x',(side*1.027,0,4.28),(.025,1.02,.10),'cyan',0,True)
        k.box('Wall_socket_y',(0,side*1.027,4.28),(1.02,.025,.10),'cyan',0,True)
    k.shell('Roof_plate',(1.83,1.83,.17),(1.79,1.79,.16),4.47,4.57,'roof')
    if name == 'defense_tower':
        k.box('Emitter_cap',(0,0,4.69),(.72,.72,.24),'olive',.07)
    else:
        k.PART='Turret'
        k.rod('Traverse_ring',(0,0,4.58),(0,0,4.78),.64,'dark',16)
        if name == 'gun_tower':
            k.shell('Gun_housing',(1.16,1.42,.22),(.97,1.12,.20),4.78,5.57,'olive',bevel=.045)
            k.box('Top_hatch',(0,.12,5.61),(.59,.63,.10),'dark',.035)
            k.box('Mantlet',(0,-.70,5.08),(.70,.30,.49),'frame',.05)
            k.rod('Barrel',(0,-.81,5.10),(0,-1.65,5.10),.135,'dark',12)
            k.rod('Muzzle',(0,-1.56,5.10),(0,-1.80,5.10),.185,'steel',12)
            k.rod('Bore',(0,-1.806,5.10),(0,-1.813,5.10),.126,'dark',12)
            k.box('Sight',(.38,-.77,5.10),(.16,.03,.08),'cyan',0)
        else:
            # Sprite shows twin armored launch tubes, not a generic six-hole pod.
            k.shell('Twin_launcher',(1.89,1.78,.25),(1.74,1.61,.23),4.83,5.65,'olive',bevel=.035)
            k.box('Launcher_hatch',(0,.15,5.71),(.94,.89,.12),'frame',.035)
            for x in (-.83,.83):
                k.box('Launcher_cheek',(x,-.74,5.22),(.30,.43,.86),'dark',.05)
            for x in (-.31,.31):
                k.rod('Launch_tube',(x,-.8,5.19),(x,-1.67,5.19),.205,'dark',12)
                k.rod('Tube_lip',(x,-1.62,5.19),(x,-1.78,5.19),.245,'steel',12)
                k.rod('Tube_bore',(x,-1.789,5.19),(x,-1.799,5.19),.174,'dark',12)
                k.pipe('Exhaust',[(x,.73,5.19),(x,1.13,5.19),(x,1.29,5.02)],.18)
            for side in (-1,1): k.box('Launcher_status',(side*.947,0,5.31),(.018,.61,.065),'cyan',0)


def stage():
    scene=bpy.context.scene
    # Assets have been exported at origin. Move only the editable review lineup.
    positions={'barracks':(-7,1),'power_plant':(0,1),'defense_tower':(4.5,1),
               'gun_tower':(8.2,1),'rocket_tower':(11.9,1)}
    for name,xy in positions.items():
        for obj in bpy.data.collections[name].objects:
            obj.location.x+=xy[0]; obj.location.y+=xy[1]
    k.asset('Review_stage')
    k.box('Ground',(2,0,-.065),(80,70,.12),'414C3E',0)
    # Exact-scale rest-pose reference; the Godot viewer plays the shared idle clip.
    before=set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=str(k.ROOT/'game/assets/models/studies/rifleman/rifleman_study.glb'))
    new=set(bpy.data.objects)-before
    for obj in new:
        # Blender's glTF importer creates a bone display helper; it is not art.
        if obj.type == 'MESH' and not obj.data.color_attributes:
            bpy.data.objects.remove(obj,do_unlink=True)
            continue
        if obj.parent is None: obj.location=(0,-3.3,0)
        for coll in list(obj.users_collection): coll.objects.unlink(obj)
        k.COLLECTION.objects.link(obj)
        if obj.type == 'MESH':
            mat=k.MATS['Paint'].copy(); mat.name='Field_Rifleman_Reference'
            next(n for n in mat.node_tree.nodes if n.type=='VERTEX_COLOR').layer_name='Color'
            obj.data.materials.clear(); obj.data.materials.append(mat)
    scene.world=bpy.data.worlds.new('Field_daylight')
    node=next(n for n in scene.world.node_tree.nodes if n.type=='BACKGROUND')
    k.socket(node.inputs,'Color').default_value=(.36,.43,.52,1)
    k.socket(node.inputs,'Strength').default_value=.65
    light=bpy.data.lights.new('Field_sun','SUN'); light.energy=2.5; light.angle=.18
    obj=bpy.data.objects.new('Field_sun',light); k.COLLECTION.objects.link(obj)
    obj.rotation_euler=(math.radians(24),math.radians(-28),math.radians(-25))
    data=bpy.data.cameras.new('Field_camera'); k.enum(data,'type','ORTHO')
    cam=bpy.data.objects.new('Field_camera',data); k.COLLECTION.objects.link(cam); scene.camera=cam
    target=Vector((2,0,2)); cam.location=target+Vector((8,-25,26.25))
    cam.rotation_euler=(target-cam.location).to_track_quat('-Z','Y').to_euler(); data.ortho_scale=25
    scene.render.resolution_x=1600; scene.render.resolution_y=900; scene.render.resolution_percentage=100
    k.enum(scene.render.image_settings,'file_format','PNG')
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type!='VIEW_3D': continue
            space=area.spaces.active; k.enum(space.shading,'type','MATERIAL')
            space.shading.use_scene_world=True; space.shading.use_scene_lights=True
            space.overlay.show_overlays=False
            k.enum(space.region_3d,'view_perspective','CAMERA')
            space.region_3d.view_camera_zoom=0


def build():
    k.setup(); records=[]
    data=json.loads((k.ROOT/'game/data/buildings/buildings.json').read_text())['records']
    footprints={r['id'].removeprefix('building_'):r['footprint'][0]['size'] for r in data if r['footprint'][0]['shape']=='rect'}
    for name,fn in [('barracks',barracks),('power_plant',power_plant),
                    ('defense_tower',lambda:tower('defense_tower')),
                    ('gun_tower',lambda:tower('gun_tower')),('rocket_tower',lambda:tower('rocket_tower'))]:
        fn(); fp=footprints[name]
        # Guard source geometry dimensions against unnoticed content drift.
        foundation=next(o for o in k.COLLECTION.objects if o.name.endswith('_Foundation'))
        bpy.context.view_layer.update()
        assert abs(foundation.dimensions.x-fp['x'])<.001 and abs(foundation.dimensions.y-fp['y'])<.001
        records.append(k.export_asset(name,k.COLLECTION,[fp['x'],fp['y']],4.58 if name in ('gun_tower','rocket_tower') else None))
        for path in (k.ROOT/f'game/assets/buildings/{name}/directional').glob('*.png'):
            image=bpy.data.images.load(str(path),check_existing=True)
            if not image.packed_file: image.pack()
    k.SOURCE.mkdir(parents=True,exist_ok=True)
    (k.SOURCE/'study_metrics.json').write_text(json.dumps(records,indent=2)+'\n')
    stage()
    bpy.ops.wm.save_as_mainfile(filepath=str(k.SOURCE/'field_buildings.blend'))
    print(json.dumps(records,indent=2))


if __name__=='__main__': build()
