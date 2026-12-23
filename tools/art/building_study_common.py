"""Small original hard-surface kit for the building scale study (Blender Python)."""
import json
import math
from pathlib import Path

import bpy
import bmesh
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / 'art/buildings/field_buildings'
EXPORT = ROOT / 'game/assets/models/studies/field_buildings'
SCENE = 'SZ_FieldBuildings_Study'
PALETTE = {
    'olive': '555741', 'roof': '66664B', 'edge': '838870',
    'dark': '252D2A', 'frame': '414A41', 'steel': '69766E',
    'concrete': '87958C', 'chip': 'BAC0AD', 'glass': '236773',
    'cyan': '46C2CC', 'yellow': 'C9A227', 'ivory': 'C5C3A0',
}
MATS = {}
COLLECTION = None
PART = 'Body'


def enum(owner, key, value):
    choices = [i.identifier for i in owner.bl_rna.properties[key].enum_items]
    if value not in choices:
        raise ValueError((key, value, choices))
    setattr(owner, key, value)


def color(name):
    value = PALETTE.get(name, name)
    channels = [int(value[i:i+2], 16) / 255 for i in (0, 2, 4)]
    return tuple(v / 12.92 if v <= .04045 else ((v+.055)/1.055)**2.4 for v in channels) + (1,)


def socket(sockets, identifier):
    return next(s for s in sockets if s.identifier == identifier)


def setup():
    if SCENE in bpy.data.scenes:
        raise RuntimeError('Study already exists; use an empty session to rebuild.')
    old = bpy.context.scene
    scene = bpy.data.scenes.new(SCENE)
    scene.render.engine = old.render.engine
    scene.view_settings.view_transform = old.view_settings.view_transform
    bpy.context.window.scene = scene
    enum(scene.unit_settings, 'system', 'METRIC')
    scene.unit_settings.scale_length = 1
    for name in ('Paint', 'Light'):
        mat = bpy.data.materials.new('SZ_Field_' + name)
        shader = next(n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        tint = mat.node_tree.nodes.new('ShaderNodeVertexColor'); tint.layer_name = 'Tint'
        mat.node_tree.links.new(socket(tint.outputs, 'Color'), socket(shader.inputs, 'Base Color'))
        socket(shader.inputs, 'Roughness').default_value = .72 if name == 'Paint' else .35
        socket(shader.inputs, 'Metallic').default_value = .15
        if name == 'Light':
            socket(shader.inputs, 'Emission Color').default_value = color('cyan')
            socket(shader.inputs, 'Emission Strength').default_value = .7
        MATS[name] = mat
    scene['status'] = 'Original sprite-led scale studies; not production approved or mission integrated'
    return scene


def asset(name):
    global COLLECTION, PART
    COLLECTION = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(COLLECTION)
    PART = 'Body'
    return COLLECTION


def mesh(name, vertices, faces, tint='olive', bevel=0, light=False):
    data = bpy.data.meshes.new(name)
    data.from_pydata(vertices, [], faces); data.update()
    bm = bmesh.new(); bm.from_mesh(data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.to_mesh(data); bm.free()
    obj = bpy.data.objects.new(COLLECTION.name + '_' + name, data)
    COLLECTION.objects.link(obj); obj['export_part'] = PART
    data.materials.append(MATS['Light' if light else 'Paint'])
    enum_type = bpy.types.Attribute.bl_rna.properties['data_type'].enum_items
    assert 'FLOAT_COLOR' in [i.identifier for i in enum_type]
    attr = data.color_attributes.new(name='Tint', type='FLOAT_COLOR', domain='POINT')
    for item in attr.data: item.color = color(tint)
    obj.color = color(tint)
    if bevel:
        mod = obj.modifiers.new('One segment machined edge', 'BEVEL')
        mod.width = bevel; mod.segments = 1; enum(mod, 'limit_method', 'ANGLE')
    return obj


def box(name, xyz, size, tint='olive', bevel=.025, light=False):
    x,y,z = [v/2 for v in size]
    obj = mesh(name, [(-x,-y,-z),(x,-y,-z),(x,y,-z),(-x,y,-z),
                     (-x,-y,z),(x,-y,z),(x,y,z),(-x,y,z)],
               [(3,2,1,0),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7),(4,5,6,7)], tint, bevel, light)
    obj.location = xyz
    return obj


def outline(w, d, cut):
    x,y = w/2,d/2
    return [(-x+cut,-y),(x-cut,-y),(x,-y+cut),(x,y-cut),
            (x-cut,y),(-x+cut,y),(-x,y-cut),(-x,-y+cut)]


def shell(name, low, high, z0, z1, tint='olive', xy=(0,0), bevel=.015):
    a,b = outline(*low),outline(*high)
    obj = mesh(name, [(x,y,z0) for x,y in a]+[(x,y,z1) for x,y in b],
               [tuple(reversed(range(8))),tuple(range(8,16))]+
               [(i,(i+1)%8,(i+1)%8+8,i+8) for i in range(8)], tint, bevel)
    obj.location.x,obj.location.y = xy
    return obj


def rod(name, a, b, radius, tint='dark', sides=12, light=False, top=None):
    a,b = Vector(a),Vector(b)
    top = radius if top is None else top
    verts = [(r*math.cos(i*math.tau/sides),r*math.sin(i*math.tau/sides),z)
             for r,z in ((radius,0),(top,(b-a).length)) for i in range(sides)]
    faces = [tuple(reversed(range(sides))),tuple(range(sides,2*sides))]
    faces += [(i,(i+1)%sides,(i+1)%sides+sides,i+sides) for i in range(sides)]
    obj = mesh(name, verts, faces, tint, light=light)
    obj.location = a; obj.rotation_euler = (b-a).to_track_quat('Z','Y').to_euler()
    return obj


def pipe(name, points, radius=.10):
    for i,(a,b) in enumerate(zip(points,points[1:])):
        rod(name+str(i), a,b,radius,'dark',10)


def badge(y,z,scale=.45):
    # Original simplified wing insignia, flat geometry rather than many tiny extrusions.
    for side in (-1,1):
        for j in range(3):
            x0=side*.13*scale; x1=side*(.85-j*.16)*scale
            mesh('Wing',[(x0,y,z-j*.12*scale),(x1,y,z+(.25-j*.12)*scale),
                         (x1,y,z+(.15-j*.12)*scale),(x0,y,z-(j*.12+.09)*scale)],[(0,1,2,3)],'ivory')
    mesh('Badge',[(0,y,z+.12*scale),(.11*scale,y,z), (0,y,z-.2*scale),(-.11*scale,y,z)],[(0,1,2,3)],'ivory')


def export_asset(name, collection, footprint, turret_z=None, sunk=False):
    """Bake modifiers and merge by motion role; exported stage never enters the GLB."""
    import io_scene_gltf2
    bpy.context.view_layer.update()
    dg = bpy.context.evaluated_depsgraph_get()
    objects = list(collection.objects)
    parts = sorted(set(o['export_part'] for o in objects))
    temp=[]; total=0; surfaces=0; bounds=[]
    for part in parts:
        verts=[]; faces=[]; colors=[]; indices=[]; mats=[]; smooth=[]
        trim_uv = []
        pivot = Vector((0,0,turret_z if part == 'Turret' else 0))
        for obj in objects:
            if obj['export_part'] != part: continue
            evaluated=obj.evaluated_get(dg)
            data=evaluated.to_mesh(preserve_all_data_layers=True,depsgraph=dg)
            offset=len(verts)
            if 'Trim' in data.uv_layers:
                trim_uv.extend(tuple(loop.uv) for loop in data.uv_layers['Trim'].data)
            points=[obj.matrix_world@v.co for v in data.vertices]; bounds.extend(points)
            verts.extend(tuple(p-pivot) for p in points)
            colors.extend(tuple(c.color) for c in data.color_attributes['Tint'].data)
            mat=data.materials[0]
            if mat not in mats: mats.append(mat)
            faces.extend(tuple(offset+i for i in p.vertices) for p in data.polygons)
            smooth.extend(p.use_smooth for p in data.polygons)
            indices.extend(mats.index(mat) for p in data.polygons)
            evaluated.to_mesh_clear()
        data=bpy.data.meshes.new(name+'_'+part)
        data.from_pydata(verts,[],faces); data.update(); data.calc_loop_triangles()
        total+=len(data.loop_triangles); surfaces+=len(mats)
        for mat in mats: data.materials.append(mat)
        for p,i,s in zip(data.polygons,indices,smooth):
            p.material_index=i; p.use_smooth=s
        attr=data.color_attributes.new(name='Tint',type='FLOAT_COLOR',domain='POINT')
        for item,rgba in zip(attr.data,colors): item.color=rgba
        if trim_uv:
            from building_trim import finish_export
            finish_export(data, trim_uv)
        obj=bpy.data.objects.new(part,data); bpy.context.scene.collection.objects.link(obj)
        obj.location=pivot; temp.append(obj)
    minimum=[min(p[i] for p in bounds) for i in range(3)]
    maximum=[max(p[i] for p in bounds) for i in range(3)]
    record={'id':name,'triangles':total,'surfaces':surfaces,'mesh_parts':len(parts),
            'bounds_min':minimum,'bounds_max':maximum,
            'dimensions':[maximum[i]-minimum[i] for i in range(3)],
            'footprint_m':footprint,'turret_pivot_z_m':turret_z,'editable_objects':len(objects)}
    assert total <= 6000 and surfaces <= 3, record
    assert sunk or abs(minimum[2]) < .001, record
    for obj in bpy.context.selected_objects: obj.select_set(False)
    for obj in temp: obj.select_set(True)
    bpy.context.view_layer.objects.active=temp[0]
    EXPORT.mkdir(parents=True,exist_ok=True)
    assert 'GLB' in [v[0] for v in io_scene_gltf2.get_format_items(None,bpy.context)]
    try:
        bpy.ops.export_scene.gltf(filepath=str(EXPORT/(name+'.glb')),export_format='GLB',
            use_selection=True,use_active_scene=True,export_animations=False,
            export_cameras=False,export_lights=False,export_extras=True,export_yup=True)
    finally:
        for obj in temp:
            data=obj.data; bpy.data.objects.remove(obj,do_unlink=True); bpy.data.meshes.remove(data)
    return record
