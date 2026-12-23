"""Shared industrial trim for the six editable Blender studies and their rigid GLBs."""
import math
from pathlib import Path
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import numpy as np


TRIM = Path(__file__).resolve().parents[2] / 'game/assets/models/studies/building_trim'
SIZE = 256
PAD = 8
# UV cells, left to right from the bottom. Keep a gutter at each boundary for mip filtering.
BARE, PLATE, CASE, LOUVER, HATCH, RIBS, PANE, CORE = range(8)
BAND, CAST, MESH, TREAD, COLLAR, DECK, STRUT, RECESS = range(8, 16)


def paint_cell(tile, rng):
    """Paint one normalized trim cell. The second channel is a height field in texels."""
    n = SIZE - 2 * PAD
    y, x = (np.indices((n, n), dtype=float) + .5)/n
    grain = rng.normal(0, 1, x.shape)
    drift = np.zeros_like(x)
    for count in (6, 14, 30, 60):
        lattice = rng.normal(0, 1, (count + 1, count + 1))
        ix, iy = np.int32(x*count), np.int32(y*count)
        fx, fy = x*count-ix, y*count-iy
        drift += ((1-fx)*lattice[iy,ix]+fx*lattice[iy,ix+1])*(1-fy)
        drift += ((1-fx)*lattice[iy+1,ix]+fx*lattice[iy+1,ix+1])*fy
    age = drift*.013 + grain*.017
    value = .863 + age + .055*y
    height = .027*grain
    edge = np.minimum.reduce((x,y,1-x,1-y))
    def coat(mask, tone, depth):
        value[mask] = tone + age[mask]
        height[mask] = depth

    def edge_line(distance, scale=1):
        value[:] -= .23*np.exp(-np.abs(distance)*59)
        coat(abs(distance) < .009*scale, .27, -1.5)
        coat((distance < -.009*scale) & (distance > -.017*scale), .98, .42)

    def studs(dx, dy, radius):
        z = np.hypot(np.abs(x-.5)-(.5-dx), np.abs(y-.5)-(.5-dy))
        coat(z < radius*1.26, .65, -.35)
        coat(z < radius, .22, -.85)
        coat(z < radius*.63, .91, .8)
        coat(z < radius*.32, .36, .05)

    if tile in (PLATE, CASE, HATCH, DECK, RECESS, STRUT):
        chamfer = np.minimum(edge, (np.minimum(x,1-x)+np.minimum(y,1-y)-.071)*.707)
        edge_line(chamfer-.056)
        studs(.118,.117,.027 if tile != DECK else .019)
        if tile == CASE:
            edge_line(np.minimum(np.minimum(x,1-x)-.116,np.minimum(y,1-y)-.201))
            for u in (.235, .765):
                coat((abs(x-u)<.041)&(abs(y-.197)<.054), .4, -.5)
                coat((abs(x-u)<.025)&(abs(y-.197)<.038), .93, .8)
        if tile == HATCH:
            coat((abs(x-.5)<.35)&(abs(y-.5)<.32), .55, -1)
            coat((abs(x-.5)<.333)&(abs(y-.5)<.30), .81, -.6)
            coat((abs(x-.5)<.178)&(abs(y-.57)<.047), .24, -1.7)
            coat((abs(x-.5)<.13)&(abs(y-.57)<.016), .92, .37)
            for level in (.30,.36):
                coat((abs(x-.5)<.21)&(abs(y-level)<.012), .47, -1)
        if tile == STRUT:
            for yy in (.212,.788):
                edge_line(abs(y-yy)-.035,.77)
            coat((abs(x-.5)<.255)&(abs(y-.5)<.163),.55,-.5)
            coat((abs(x-.5)<.22)&(abs(y-.5)<.14),.825,-.2)
        if tile == RECESS:
            edge_line(chamfer-.196)
            coat(chamfer>.211,.58,-1.12)
            for u in (.29,.71):
                coat((abs(y-.5)<.227)&(abs(x-u)<.017),.85,.14)
        if tile == DECK:
            # Break large masses into a center plate with unequal joint lengths.
            edge_line(np.maximum(abs(x-.5)-.285,abs(y-.5)-.305))
            edge_line(np.maximum(abs(y-.5)-.12, .285-abs(x-.5)))
            coat((abs(y-.784)<.011)&(abs(x-.5)<.16),.46,-.5)
            studs(.253,.237,.021)
    elif tile in (LOUVER,RIBS,MESH,TREAD):
        f = edge > .075
        edge_line(edge - .061)
        if tile in (LOUVER, RIBS):
            slat = ((y if tile == LOUVER else x)*10) % 1
            value[f] = (.17+.66*np.clip((slat-.14)*1.4,0,1)+age)[f]
            height[f] = (slat*2.4-1.2)[f]
            coat(f & (slat<.13),.14,-1.6)
        if tile == MESH:
            holes = np.hypot((x*18+(np.floor(y*20)%2)*.5)%1-.5,(y*20)%1-.5)
            coat(f & (holes<.411), .98, .4)
            coat(f & (holes<.352), .23, -1.4)
        if tile == TREAD:
            ridges = np.minimum(abs((x+y)*9%1-.5), abs((x-y)*9%1-.5))
            coat(f & (ridges<.074),.99,.8)
            coat(f & (ridges>.21),.59,-.4)
    elif tile == PANE:
        value[:] = .39+.36*np.sin(y*math.pi)+.21*y+age*.3
        value[:] += .13*np.exp(-((x-.21-.36*y)/.145)**2)
        coat(y < .137,.18,-.35)
        coat((y>.132)&(y<.16),.96,.15)
        coat((y>.05)&(y<.08)&((x*11%1)>.55),.83,.06)
        coat(edge<.037,.23,-.33)
    elif tile == CORE:
        value[:] = .38+.52*np.sin(y*math.pi)**.57 + .085*np.cos(x*math.tau) + age*.45
        for center in (.14,.856):
            coat(abs(y-center)<.007,.96,0)
        coat((y>.10)&(y<.16)&(x<.068),.34,0)
    elif tile == CAST:
        value[:] = .805+age*1.74+.08*y
        value[:] -= .18*np.exp(-edge*12)
        studs(.11,.125,.024)
        edge_line(edge-.037,.61)
        streak = np.sin(x*151)*.51+np.sin(x*283)*.28+np.sin(x*74)*.33
        value[:] -= np.clip(streak,0,1)*.106*y**3
    elif tile == COLLAR:
        for c in (.158,.842):
            edge_line(y-c)
        coat((x>.39)&(x<.61)&(abs(y-.5)<.132),.41,-1)
        coat((x>.43)&(x<.57)&(abs(y-.5)<.087),.92,.3)
    elif tile == BAND:
        coat(((x*6.0-y*1.08)%1)<.46,.215,-.21)
        coat(np.minimum(y,1-y)<.09,.33,-.38)

    if tile not in (PANE,CORE,BAND):
        value[:] -= .145*np.exp(-edge*34)
        wear = (edge < .014 + np.maximum(0,drift)*.005) & (drift+grain*.43>.15)
        coat(wear,1,.37)
        # Sparse scratches. Use a seeded stream so a material rebuild stays stable.
        for _ in range(57):
            u,v = rng.random(2)
            angle = rng.normal(0,.75)
            trace = abs((x-u)*math.sin(angle)+(y-v)*math.cos(angle))
            mask = (trace<.0016)&(abs(x-u)<rng.uniform(.004,.046))
            value[mask] += rng.uniform(-.18,.16)
    return np.clip(value,.05,1), height


def build_maps():
    TRIM.mkdir(parents=True,exist_ok=True)
    rng=np.random.default_rng(903)
    albedo=np.ones((SIZE*4,SIZE*4,4),np.float32)
    normal=np.ones_like(albedo)
    for i in range(16):
        shade,height=paint_cell(i,rng)
        y,x=divmod(i,4)
        patch=np.s_[y*SIZE:(y+1)*SIZE,x*SIZE:(x+1)*SIZE,:3]
        albedo[patch]=np.pad(shade, PAD,mode='edge')[:,:,None]**2.2
        h=np.pad(height,PAD,mode='edge')
        dy,dx=np.gradient(h)
        n=np.stack((-dx,-dy,np.ones_like(h)*1.25),axis=-1)
        normal[patch]=.5+.5*n/np.linalg.norm(n,axis=-1,keepdims=True)
    for key,rgba in [('building_trim',albedo),('building_relief',normal)]:
        img=bpy.data.images.new(key,SIZE*4,SIZE*4,alpha=False)
        if key.endswith('relief'):
            img.colorspace_settings.name='Non-Color'
        img.pixels.foreach_set(rgba.ravel())
        img.filepath_raw=str(TRIM/(key+'.png'))
        img.file_format='PNG'
        img.save()
        bpy.data.images.remove(img)


def cell(name, normal, w, h):
    if 'Pressure_jacket' in name and abs(normal.z)<.7: return CORE
    if min(w,h)<.135 or 'Insignia' in name or 'Asphalt' in name: return BARE
    if 'Command_glass' in name: return PANE
    if 'Concrete' in name: return CAST
    if 'Ramp' in name or 'ramp' in name: return TREAD
    if 'Hazard_lintel' in name and normal.z>.7: return BAND
    if 'Insignia_inlay' in name or 'Badge_inlay' in name: return BARE
    if 'Shoulder_intake' in name or 'Rear_vent' in name: return LOUVER
    if 'Door_recess' in name or 'Door_inset' in name: return RECESS
    if any(k in name for k in ('access_plate','hatch','Front_lock','Manifold_cover','Turret_side_plate','Hatch_insert','Shoulder_service')): return HATCH
    if any(k in name for k in ('Vent_well','vent_well','Rear_service_panel','Rear_utility','Radiator_recess','Hatch_inset')): return MESH
    if any(k in name for k in ('Corner_casting','Rib_armor','Entry_jamb','buttress','Rear_pier','Corner_rail','Concrete_edge')) or h>2*w: return STRUT
    if any(k in name for k in ('Corner_cap','Roof_plate','Roof_center','Lower_wall_panel','Walkable_apron','Lower_armored','Shoulder_deck','Rear_service_surround','Crown','Hall')): return DECK
    if any(k in name for k in ('Recess','Cheek','Launcher_cheek','Foot_armor','Entry_header','Front_cheek','Cuff','Casing','Rear_access','Side_service','Rib_shoulder','Cap_latch','Roof_armored','Foot_collar','Manifold')): return CASE
    if 'flange' in name or 'lip' in name: return COLLAR
    if 'Deck_plate' in name or 'Emitter_cap' in name: return RIBS
    if any(k in name for k in ('Badge','Wing','Dish','Core_light','Lamp','_slit','_beacon','_signal','louver','_cyan','glass','_light','Steam','Warning','Jacket','jacket','Feed','Conduit','Mast','_mark','_status','_indicator','_bore','Barrel','_tube','Bolt','_bolt','Reactor_','_collar')): return BARE
    return PLATE if min(w,h)>.22 else BARE


def unwrap(obj):
    data=obj.data
    uv=data.uv_layers.get('Trim') or data.uv_layers.new(name='Trim')
    points=[obj.matrix_world @ v.co for v in data.vertices]
    up=Vector((0,0,1))
    for face in data.polygons:
        n=(obj.matrix_world.to_3x3().inverted().transposed()@face.normal).normalized()
        u=up.cross(n).normalized() if abs(n.z)<.9 else Vector((1,0,0))
        v=n.cross(u).normalized()
        p=[(points[j].dot(u),points[j].dot(v)) for j in face.vertices]
        x0,y0=map(min,zip(*p))
        x1,y1=map(max,zip(*p))
        w,h=max(.00001,x1-x0),max(.00001,y1-y0)
        tile=cell(obj.name,n,w,h)
        pad=(PAD+1)/SIZE if tile != BARE else .15
        y,x=divmod(tile,4)
        for i,(a,b) in zip(face.loop_indices,p):
            uv.data[i].uv=((x+pad+(1-2*pad)*(a-x0)/w)/4,(y+pad+(1-2*pad)*(b-y0)/h)/4)


def finish_export(data, uv):
    """Keep one shared texture set. Bake small-scale contact shading into the existing vertex tint."""
    assert len(uv)==len(data.loops)
    layer=data.uv_layers.new(name='Trim')
    for item,coord in zip(layer.data,uv): item.uv=coord
    data.update()
    bvh=BVHTree.FromPolygons([v.co for v in data.vertices],[tuple(p.vertices) for p in data.polygons])
    samples=[]
    for i in range(24):
        z=(i+.5)/12-1
        r=math.sqrt(1-z*z)
        samples.append(Vector((r*math.cos(i*2.4),r*math.sin(i*2.4),z)))
    attr=data.color_attributes['Tint']
    for v,c in zip(data.vertices,attr.data):
        start=v.co+v.normal*.01
        total=blocked=0.
        for ray in samples:
            weight=v.normal.dot(ray)
            if weight<=0: continue
            total+=weight
            hit=bvh.ray_cast(start,ray,.66)[3]
            if hit is not None:
                blocked+=weight*(1-hit/.66)
        gain=1.14-.73*blocked/max(.001,total)
        c.color=tuple(min(1.,a*gain) for a in c.color[:3])+(1.,)


def pack_materials(materials):
    """Authoring preview. Runtime materials bind the same two atlases externally."""
    color=bpy.data.images.load(str(TRIM/'building_trim.png'),check_existing=True)
    normal=bpy.data.images.load(str(TRIM/'building_relief.png'),check_existing=True)
    normal.colorspace_settings.name='Non-Color'
    for image in (color,normal):
        if not image.packed_file: image.pack()
        image.filepath=bpy.path.relpath(bpy.path.abspath(image.filepath))
    for mat in materials:
        nodes=mat.node_tree.nodes
        links=mat.node_tree.links
        bsdf=next(n for n in nodes if n.type=='BSDF_PRINCIPLED')
        rgb=next(n for n in nodes if n.type=='VERTEX_COLOR')
        tex=nodes.new('ShaderNodeTexImage')
        tex['study_trim']=True
        tex.image=color
        tex.location=(-770,420)
        mix=nodes.new('ShaderNodeMixRGB')
        mix['study_trim']=True
        mix.blend_type='MULTIPLY'
        mix.inputs[0].default_value=1
        mix.location=(-420,350)
        links.new(tex.outputs['Color'],mix.inputs[1])
        links.new(rgb.outputs['Color'],mix.inputs[2])
        links.new(mix.outputs[0],bsdf.inputs['Base Color'])
        if mat.name.endswith(('Paint','Frame')):
            tex=nodes.new('ShaderNodeTexImage')
            tex['study_trim']=True
            tex.image=normal
            tex.location=(-770,-200)
            bump=nodes.new('ShaderNodeNormalMap')
            bump['study_trim']=True
            bump.location=(-420,-200)
            bump.inputs['Strength'].default_value=.65
            links.new(tex.outputs['Color'],bump.inputs['Color'])
            links.new(bump.outputs['Normal'],bsdf.inputs['Normal'])
