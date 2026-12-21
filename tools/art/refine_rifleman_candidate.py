"""Make a separate visual candidate from the fitted source; never overwrite the master.

Use tools/blender.ps1 -Script tools/art/refine_rifleman_candidate.py
with -Blend art/units/rifleman/rifleman_study.blend.
Preserves the shared skeleton, body connectivity and fitted grip relationships.
Pose corrections are isolated in a candidate-only library; original files stay intact.
Revision 3 reshapes only the candidate uniform and adds economical human cues.
"""
from pathlib import Path
import json
import hashlib
import math
import sys
import bpy
import numpy as np
from mathutils import Vector

sys.path.insert(0,str(Path(__file__).resolve().parent))
import infantry_study_common as C
import rig_infantry_study as R

ROOT=Path(__file__).resolve().parents[2]
SOURCE=ROOT/'art/units/rifleman_industrial'
EXPORT=ROOT/'game/assets/models/studies/rifleman_industrial'


def socket(sockets,name):
    return next(s for s in sockets if s.identifier==name)


def world_edit(obj,fn):
    inverse=obj.matrix_world.inverted()
    for v in obj.data.vertices: v.co=inverse@fn(obj.matrix_world@v.co)
    obj.data.update()


def remove(name):
    obj=bpy.data.objects.get(name)
    if obj:bpy.data.objects.remove(obj,do_unlink=True)


def scale_world(obj,scale,offset=(0,0,0)):
    points=[obj.matrix_world@v.co for v in obj.data.vertices]
    center=Vector(tuple((min(p[i] for p in points)+max(p[i] for p in points))/2 for i in range(3)))
    world_edit(obj,lambda p:center+Vector(tuple((p[i]-center[i])*scale[i] for i in range(3)))+Vector(offset))


def fitted_strap(sign):
    old=bpy.data.objects[f'Shoulder_webbing_{sign}'];bone=old.vertex_groups[0].name
    # Narrow pack straps follow the trapezius and terminate under the plate lip.
    path=[Vector((sign*.188,y,z)) for y,z in [(-.215,1.67),(-.185,1.75),(-.09,1.79),(.03,1.785),(.13,1.73),(.205,1.68)]]
    verts=[]
    for i,p in enumerate(path):
        t=(path[min(i+1,len(path)-1)]-path[max(i-1,0)]).normalized()
        n=Vector((0,-t.z,t.y))*.008
        verts.extend(tuple(p+Vector((x,0,0))+n*a) for x,a in [(-.024,-1),(.024,-1),(.024,1),(-.024,1)])
    faces=[(3,2,1,0),(20,21,22,23)]
    for i in range(5):faces.extend((i*4+j,i*4+(j+1)%4,(i+1)*4+(j+1)%4,(i+1)*4+j) for j in range(4))
    name=old.name;remove(name);C.mesh(name,verts,faces,'webbing',bone)


def shoulder_shell(side,sign):
    remove('Pauldron_'+side)
    upper='mixamorig:'+('LeftArm' if side=='L' else 'RightArm')
    shoulder='mixamorig:'+('LeftShoulder' if side=='L' else 'RightShoulder')
    sections=[(.292,.125),(.322,.159),(.377,.166),(.460,.158),(.503,.130)]
    angles=[-12,0,30,60,90,120,150,180,192]
    verts=[];weights=[];colors=[]
    for inner in (False,True):
        for row,(x,r) in enumerate(sections):
            for j,angle in enumerate(angles):
                a=math.radians(angle);radius=r-(.019 if inner else 0)
                crown=min(radius*math.sin(a),.138-(.019 if inner else 0))
                verts.append((sign*x,-radius*math.cos(a),1.645+crown))
                # Only the inner attachment edge follows the clavicle slightly.
                weights.append({upper:.82,shoulder:.18} if row==0 else {upper:1})
                colors.append('3B393E' if not inner and (row in (0,4) or j in (0,8)) else '29282B')
    faces=[];n=len(angles);layer=len(sections)*n
    for base in (0,layer):
        for i in range(4):
            for j in range(n-1):faces.append((base+i*n+j,base+i*n+j+1,base+(i+1)*n+j+1,base+(i+1)*n+j))
    for i in (0,4):
        for j in range(n-1):faces.append((i*n+j,i*n+j+1,layer+i*n+j+1,layer+i*n+j))
    for j in (0,n-1):
        for i in range(4):faces.append((i*n+j,(i+1)*n+j,layer+(i+1)*n+j,layer+i*n+j))
    obj=C.mesh('Pauldron_'+side,verts,faces,colors,weights=weights,smooth=True)
    for poly in obj.data.polygons:
        if poly.index>=64:poly.use_smooth=False
    obj['attachment']='Upper arm; inner edge 18 percent clavicle; existing helpers retained unused'


def carrier():
    old=bpy.data.objects['Carrier_front'];bone=old.vertex_groups[0].name
    outline=[(-.19,1.24),(.19,1.24),(.245,1.40),(.242,1.58),(.19,1.72),(.135,1.785),(-.135,1.785),(-.19,1.72),(-.242,1.58),(-.245,1.40)]
    verts=[(x,y+.025*(abs(x)/.245),z) for y in (-.213,-.155) for x,z in outline]
    n=len(outline);faces=[tuple(reversed(range(n))),tuple(range(n,n*2))]
    faces.extend((i,(i+1)%n,(i+1)%n+n,i+n) for i in range(n))
    remove('Carrier_front');C.mesh('Carrier_front',verts,faces,'armor',bone,bevel=.006)
    remove('Upper_plate_inset')


def refine_shapes():
    body=bpy.data.objects['Shared_Infantry_Base_TPose']
    # Preserve connected topology and its fitted skinning; remove anatomical bulges.
    arm_radii={.30:(.112,.116),.42:(.109,.113),.565:(.105,.109),
        .61:(.113,.104),.65:(.103,.108),.79:(.094,.098),.91:(.077,.079)}
    leg_radii={1.02:(.139,.149),.91:(.135,.144),.74:(.124,.131),
        .68:(.125,.120),.635:(.120,.121),.57:(.115,.119),
        .40:(.111,.116),.25:(.100,.099),.19:(.073,.074)}
    original_arm={.30:(.102,.117),.42:(.10,.113),.565:(.081,.086),
        .61:(.081,.08),.65:(.082,.083),.79:(.077,.082),.91:(.059,.062)}
    original_leg={1.02:(.127,.138),.91:(.12,.13),.74:(.097,.11),
        .68:(.094,.101),.635:(.092,.095),.57:(.09,.09),
        .40:(.087,.094),.25:(.073,.072),.19:(.07,.07)}
    def uniform(p):
        p=p.copy();x=abs(p.x)
        key=next((k for k in arm_radii if abs(x-k)<.0001),None)
        if key and 1.49<p.z<1.80:
            a,b=arm_radii[key];oa,ob=original_arm[key]
            p.y*=a/oa;p.z=1.645+(p.z-1.645)*b/ob
        elif .18<p.z<1.055:
            key=next((k for k in leg_radii if abs(p.z-k)<.0001),None)
            if key:
                center=.145 if p.x>0 else -.145
                a,b=leg_radii[key];oa,ob=original_leg[key]
                p.x=center+(p.x-center)*a/oa;p.y*=b/ob
        elif x>.944 and 1.54<p.z<1.75:
            # Broad closed fists, without moving the fitted grip/palm centers.
            p.x=math.copysign(1.02+(x-1.02)*1.08,p.x)
            p.y*=1.36;p.z=1.645+(p.z-1.645)*1.42
        return p
    world_edit(body,uniform);carrier()
    scale_world(bpy.data.objects['Utility_belt'],(1.035,1.06,2))
    scale_world(bpy.data.objects['Uniform_collar'],(1.0,1.0,.63),(0,0,-.039))
    for sign,side in [(-1,'R'),(1,'L')]:
        fitted_strap(sign);shoulder_shell(side,sign)
        scale_world(bpy.data.objects[f'Webbing_buckle_{sign}'],(.8,1,.8),(0,0,.07))
        remove('Elbow_guard_'+side);remove('Boot_toe_'+side);remove('Knee_ridge_'+side)
        remove('Upper_arm_patch_'+side) # now covered by the larger shell
        remove(f'Chin_strap_{sign}')
        scale_world(bpy.data.objects['Kneecap_'+side],(1.16,1,1.10),(0,-.013,0))
        scale_world(bpy.data.objects['Knee_backing_'+side],(1.10,1,1.08))
        scale_world(bpy.data.objects[f'Helmet_ear_{sign}'],(1.12,1.15,1.20))
        for prefix in ('Cargo_thigh_pouch_','Cargo_flap_'):
            world_edit(bpy.data.objects[prefix+side],lambda p:p+Vector((-sign*.025,0,0)))
    for obj in list(bpy.data.collections[C.PARTS].objects):
        name=obj.name
        if name.startswith(('Pack_','Radio_pack','Radio_unit','Radio_indicator','Radio_antenna','Antenna_base')):
            world_edit(obj,lambda p:Vector((p.x,.18+(p.y-.18)*.67,p.z)))
        if name.startswith(('Front_mag_pouch','Pouch_flap','Pouch_strap')):
            world_edit(obj,lambda p:p+Vector((0,.008,.035)))
        if name.startswith('Belt_pouch'):
            world_edit(obj,lambda p:Vector((p.x*.93,p.y,p.z)))
        if name in ('Rifle_receiver','Rifle_stock','Rifle_foreguard'):
            points=[v.co.copy() for v in obj.data.vertices];center=sum(points,Vector())/len(points)
            for v in obj.data.vertices:
                v.co.x=center.x+(v.co.x-center.x)*1.15;v.co.z=center.z+(v.co.z-center.z)*1.08
        if name=='Helmet_shell':
            def helmet(p):
                p=p.copy();p.x=max(-.152,min(.152,p.x))
                p.z-=.018
                if abs(p.x)>.12 and p.z<2.075:p.z+=.025
                return p
            world_edit(obj,helmet)
        if name=='Helmet_rim':
            world_edit(obj,lambda p:Vector((p.x*.98,p.y,p.z-.014+(.027 if abs(p.x)>.12 else 0))))
    # A broad dark lens with a restrained upper glint, separate from team lights.
    for name in ('Goggle_frame','Goggle_lens'):
        obj=bpy.data.objects[name];scale_world(obj,(1.06,1,1.5))
        world_edit(obj,lambda p:Vector((p.x,p.y+max(0,abs(p.x)-.075)*.48,p.z)))
    for sign in (-1,1):
        scale_world(bpy.data.objects[f'Goggle_glint_{sign}'],(.8,1,.65),(0,0,.014))
    scale_world(bpy.data.objects['Carrier_team_tab'],(3.0,1,1.8),(.003,-.006,.085))
    scale_world(bpy.data.objects['Radio_indicator'],(2.6,1,2.3))
    for obj in bpy.data.collections[C.PARTS].objects:
        name=obj.name;tint=obj.data.color_attributes['Tint']
        cloth=obj.data.color_attributes.new(name='ClothMask',type='FLOAT_COLOR',domain='POINT')
        for v in obj.data.vertices:
            p=obj.matrix_world@v.co;old=tint.data[v.index].color[:];mask=old[3]
            fabric=obj==body and .20<p.z<1.75 and abs(p.x)<.93
            fabric=fabric and not (p.z>1.69 and abs(p.x)<.19)
            cloth.data[v.index].color=(float(fabric),)*3+(1,)
            color=None
            if fabric:color='453B2A'
            elif obj==body:
                if abs(p.x)>.93:color='161717'
                elif p.z>1.69 and p.z<1.90:color='202123'
                elif p.z<.20:color='2A211B'
            elif name.startswith('Carrier_team') or name=='Radio_indicator':color='46C2CC';mask=1
            elif name.startswith('Carrier'):color='2D2B2D'
            elif name.startswith('Pauldron'):pass # retain the raised rim's tonal distinction
            elif name.startswith(('Kneecap','Knee_backing','Helmet_front_mount','Helmet_ear','Helmet_rail','Helmet_nape','Helmet_rim')):color='28272A'
            elif name.startswith(('Glove_knuckle','Thumb')):color='161717'
            elif name.startswith('Glove_cuff'):color='453B2A'
            elif name.startswith('Boot_'):color='1C1B19' if 'sole' in name or 'lace' in name else '2C231C'
            elif name.startswith(('Uniform_collar','Utility_belt','Belt_clasp')):color='202021'
            elif name=='Helmet_shell':color='474331'
            elif name=='Goggle_lens':color='19262C';mask=0
            elif name.startswith('Goggle_glint'):color='34717A';mask=0
            elif name in ('Goggle_frame','Chin_guard'):color='202123'
            elif name.startswith(('Pack_webbing','Pouch_strap','Webbing_buckle')):color='2B2B23'
            elif name.startswith(('Pack','Radio_pack','Radio_unit','Shoulder_webbing','Front_mag','Pouch_flap','Cargo_','Belt_pouch')):color='3D3A2B'
            elif name in ('Rifle_receiver','Rifle_stock','Rifle_foreguard'):color='5A5238'
            elif name.startswith(('Rifle_rail','Rifle_top_rail','Rifle_port','Rifle_side','Rifle_magazine','Rifle_pistol','Rifle_trigger','Rifle_butt','Rifle_muzzle')):color='202123'
            if color:tint.data[v.index].color=C.rgba(color,mask)


def human_uniform_revision():
    """Candidate-local construction, over the unchanged fitted body and rig."""
    head='mixamorig:Head'
    for name in ('Goggle_frame','Goggle_lens','Goggle_glint_-1','Goggle_glint_1','Nose','Chin_guard'):
        remove(name)
    # A curved, level band rather than two pointed eye shapes. Five spans suffice.
    for name,width,bottom,top,depth,color in [
        ('Goggle_frame',.140,1.987,2.058,-.148,'202123'),
        ('Goggle_lens',.129,1.996,2.048,-.153,'19262C')]:
        verts=[]
        for z in (bottom,top):
            for t in (-1,-.6,-.2,.2,.6,1):
                verts.append((t*width,depth+.046*t*t,z+.004*t*t))
        C.mesh(name,verts,[(i,i+1,i+7,i+6) for i in range(5)],color,head)
    # Cheeks taper into a square chin; mouth and nose sit within this lower face.
    rows=[(1.887,.047,-.091),(1.910,.079,-.119),(1.944,.102,-.129),
          (1.975,.118,-.124),(2.005,.120,-.113)]
    verts=[];colors=[]
    for z,width,y in rows:
        for t in (-1,-.52,0,.52,1):
            verts.append((t*width,y+abs(t)**2*.040,z))
            colors.append('986C59' if abs(t)<.7 else '805752')
    C.mesh('Face_lower',verts,[(j*5+i,j*5+i+1,(j+1)*5+i+1,(j+1)*5+i)
           for j in range(4) for i in range(4)],colors,head)
    C.mesh('Face_nose',[(-.023,-.127,1.981),(.023,-.127,1.981),
        (-.018,-.145,1.965),(.018,-.145,1.965),(0,-.152,1.977),(0,-.134,1.998)],
        [(0,5,4,2),(5,1,3,4),(2,4,3),(0,2,3,1)],'A47763',head)
    body=bpy.data.objects['Shared_Infantry_Base_TPose']
    for v in body.data.vertices:
        p=body.matrix_world@v.co
        if abs(p.x)<.15 and p.z>=1.88:
            body.data.color_attributes['Tint'].data[v.index].color=C.rgba('946856')
    # Upper-body pose pass: give the collar a neck-sized opening instead of a
    # broad cone continuing the chest. Preserve the approved fabric colors.
    world_edit(body,lambda p:Vector((p.x*.82,p.y*.90,p.z))
        if abs(p.z-1.79)<.0001 and abs(p.x)<.20 else p)
    scale_world(bpy.data.objects['Uniform_collar'],(.85,.85,1))
    world_edit(bpy.data.objects['Carrier_front'],lambda p:Vector((p.x,p.y,p.z-.040))
        if p.z>1.74 else p)
    for sign in (-1,1):
        world_edit(bpy.data.objects[f'Shoulder_webbing_{sign}'],
            lambda p:Vector((p.x,p.y,p.z-.030)) if p.z>1.74 else p)
    # Small, rounded pads centered over the ears; preserve the high-cut helmet.
    for sign in (-1,1):
        name=f'Helmet_ear_{sign}';remove(name)
        C.rings(name,[((sign*.139,.013,2.007),.047,.045),
                     ((sign*.161,.013,2.007),.043,.040)],'28272A',head,8,'X')
    scale_world(bpy.data.objects['Helmet_front_mount'],(.64,.67,.60),(0,0,.005))
    scale_world(bpy.data.objects['Helmet_nape'],(.94,.8,.65),(0,.006,.022))
    # Cloth construction is visible geometry; fine seams/creases are atlas paint.
    C.rings('Uniform_hem',[((0,0,1.105),.243,.156),((0,0,1.139),.247,.157)],
            '453B2A','mixamorig:Hips',12,smooth=False)
    for side,sign in [('L',1),('R',-1)]:
        limb='Left' if side=='L' else 'Right'
        hand='mixamorig:'+limb+'Hand';arm='mixamorig:'+limb+'Arm'
        leg='mixamorig:'+limb+'Leg';foot='mixamorig:'+limb+'Foot'
        name='Glove_cuff_'+side;remove(name)
        C.rings(name,[((sign*.891,0,1.645),.080,.081),
            ((sign*.935,0,1.645),.080,.080)],'453B2A',hand,8,'X',smooth=False)
        scale_world(bpy.data.objects['Glove_knuckle_'+side],(1.20,1.38,1.5),(0,0,.013))
        scale_world(bpy.data.objects['Thumb_'+side],(1.20,1.3,1.5),(0,-.016,-.008))
        C.rings('Trouser_cuff_'+side,[((sign*.145,0,.215),.095,.096),
            ((sign*.145,0,.252),.108,.108)],'453B2A',leg,8,smooth=False)
        # Sleeve patch below the shoulder plate; a simple stitched chevron.
        C.box('Sleeve_patch_'+side,(sign*.550,-.098,1.678),(.072,.018,.064),'38382C',arm,0)
        C.mesh('Sleeve_chevron_'+side,[(sign*x,-.109,z) for x,z in
            [(.520,1.690),(.550,1.675),(.580,1.690),(.580,1.680),(.550,1.665),(.520,1.680)]],
            [(0,1,4,5),(1,2,3,4)],'82775B',arm)
        # Existing cargo flap had sunk into the enlarged leg; seat it on its pouch.
        flap=bpy.data.objects['Cargo_flap_'+side]
        scale_world(flap,(1.15,1.03,1.15),(sign*.030,-.004,0))
        pouch=bpy.data.objects['Cargo_thigh_pouch_'+side]
        scale_world(pouch,(1.0,1.02,1.02),(sign*.025,0,0))
        # Replace the round puck with a chamfered toe, heel and upright ankle.
        for obj in list(bpy.data.collections[C.PARTS].objects):
            if obj.name.startswith('Boot_') and (obj.name.endswith(side) or obj.name.startswith('Boot_lace_'+side)):
                remove(obj.name)
        outline=[(-.063,-.218),(.063,-.218),(.090,-.188),(.090,-.080),
                 (.072,.078),(.050,.098),(-.050,.098),(-.072,.078),(-.090,-.080),(-.090,-.188)]
        def boot_layer(name,levels,color):
            verts=[(sign*.145+x*sx,y*sy+dy,z) for z,sx,sy,dy in levels for x,y in outline]
            n=len(outline);faces=[tuple(reversed(range(n))),tuple(range((len(levels)-1)*n,len(levels)*n))]
            faces.extend((j*n+i,j*n+(i+1)%n,(j+1)*n+(i+1)%n,(j+1)*n+i)
                for j in range(len(levels)-1) for i in range(n))
            return C.mesh(name,verts,faces,color,foot)
        boot_layer('Boot_sole_'+side,[(.018,1,1,0),(.041,1,1,0)],'1C1B19')
        boot_layer('Boot_upper_'+side,[(.041,.99,.98,0),(.098,.96,.93,0),
            (.119,.92,.92,.002),(.150,.82,.52,.025),(.227,.78,.47,.025)],'3B2D25')
        C.box('Boot_heel_'+side,(sign*.145,.052,.057),(.133,.084,.068),'29201C',foot,0)
        C.mesh('Boot_laced_front_'+side,[(sign*.145+x,y,z) for x,y,z in
            [(-.047,-.092,.151),(.047,-.092,.151),(.044,-.083,.217),(-.044,-.083,.217)]],
            [(0,1,2,3)],'514033',foot)
        for j in range(3):
            z=.160+j*.018;y=-.094+j*.0025
            C.mesh('Boot_lace_'+side+str(j),[(sign*.145+x,y+dy,z+dz) for x,dy,dz in
                [(-.040,-.002,0),(.040,-.002,.004),(.040,-.005,.009),(-.040,-.005,.005)]],
                [(0,1,2,3)],'29251F',foot)
    for obj in bpy.data.collections[C.PARTS].objects:
        if not obj.data.color_attributes.get('ClothMask'):
            attr=obj.data.color_attributes.new(name='ClothMask',type='FLOAT_COLOR',domain='POINT')
            is_cloth=obj.name.startswith(('Uniform_hem','Trouser_cuff','Glove_cuff'))
            for item in attr.data:item.color=(float(is_cloth),)*3+(1,)


# Keep the original finalizer's 4k policy intact. This isolated candidate has an
# explicitly authorized 4.5k ceiling; there are no edits to the master helper.
EDGE_SEGMENTS={}
def merge_candidate():
    rig=bpy.data.objects[R.RIG];copies=[]
    for source in bpy.data.collections[C.PARTS].objects:
        obj=source.copy();obj.data=source.data.copy();bpy.context.scene.collection.objects.link(obj)
        obj.hide_render=False;obj.hide_set(False)
        for mod in list(obj.modifiers):
            if mod.type=='ARMATURE':obj.modifiers.remove(mod)
        if source.name=='Shared_Infantry_Base_TPose':R.prune_body(obj)
        bpy.context.view_layer.objects.active=obj
        for mod in list(obj.modifiers):bpy.ops.object.modifier_apply(modifier=mod.name)
        code=0
        if source.name=='Shared_Infantry_Base_TPose':code=1
        elif source.name=='Goggle_lens':code=2
        elif source.name=='Face_lower':code=3
        elif source.name.startswith(('Pauldron','Carrier_front','Carrier_back','Kneecap')):
            code=10+len(EDGE_SEGMENTS)
            # Paint highlights at structural edges; no extra runtime geometry.
            adjacency={}
            for face in obj.data.polygons:
                for edge in face.edge_keys:adjacency.setdefault(tuple(sorted(edge)),[]).append(face.normal.copy())
            segments=[]
            for (a,b),normals in adjacency.items():
                if len(normals)==1 or (len(normals)==2 and normals[0].dot(normals[1])<.92):
                    segments.append((list(obj.matrix_world@obj.data.vertices[a].co),list(obj.matrix_world@obj.data.vertices[b].co)))
            EDGE_SEGMENTS[code]=segments
        attr=obj.data.attributes.new('SurfaceDetail','INT','FACE')
        for item in attr.data:item.value=code
        copies.append(obj)
    bpy.ops.object.select_all(action='DESELECT')
    for obj in copies:obj.select_set(True)
    bpy.context.view_layer.objects.active=copies[0];bpy.ops.object.join()
    merged=bpy.context.object;merged.name='Rifleman'
    mod=merged.modifiers.new('Shared infantry skin','ARMATURE');mod.object=rig
    merged.data.calc_loop_triangles()
    count=len(merged.data.loop_triangles)
    assert count<4500,f'Candidate exceeds authorized triangle budget: {count}'
    return merged


def paint_atlas_details(merged,image):
    """Rasterize a few rest-space tailoring lines and armor edges into the atlas.

    No extra texture or shader work at runtime. The revision 2 fabric ramp remains
    untouched; only narrow seam/fold pixels receive paint over the baked color.
    """
    size=1024;pixels=np.empty(size*size*4,dtype=np.float32);image.pixels.foreach_get(pixels)
    # This byte-backed sRGB bake exposes encoded pixels, unlike linear Tint colors.
    # Do not use C.rgba here: that double-darkens painted highlights on PNG save.
    def paint_color(h):return np.array([int(h[i:i+2],16)/255 for i in (0,2,4)])
    pixels=pixels.reshape(size,size,4);uv=merged.data.uv_layers['SurfaceAtlas']
    details=merged.data.attributes['SurfaceDetail']
    for tri in merged.data.loop_triangles:
        code=details.data[tri.polygon_index].value
        if not code:continue
        coords=np.array([uv.data[i].uv[:] for i in tri.loops])*size
        lo=np.maximum(np.floor(coords.min(axis=0)).astype(int),0)
        hi=np.minimum(np.ceil(coords.max(axis=0)).astype(int),size-1)
        xx,yy=np.meshgrid(np.arange(lo[0],hi[0]+1),np.arange(lo[1],hi[1]+1))
        sample=np.stack((xx.ravel()+.5,yy.ravel()+.5),axis=1)
        matrix=np.stack((coords[1]-coords[0],coords[2]-coords[0]),axis=1)
        if abs(np.linalg.det(matrix))<1e-8:continue
        bc=(sample-coords[0])@np.linalg.inv(matrix).T
        inside=(bc[:,0]>=0)&(bc[:,1]>=0)&(bc.sum(axis=1)<=1)
        if not inside.any():continue
        bc=bc[inside];ix=xx.ravel()[inside];iy=yy.ravel()[inside]
        pts=np.array([list(merged.matrix_world@merged.data.vertices[i].co) for i in tri.vertices])
        p=pts[0]+bc[:,0,None]*(pts[1]-pts[0])+bc[:,1,None]*(pts[2]-pts[0])
        rgb=pixels[iy,ix,:3].copy()
        if code==1:
            x,y,z=np.abs(p[:,0]),p[:,1],p[:,2]
            cloth=(z>.205)&(z<1.75)&(x<.931)
            sleeve=(x>.49)&(z>1.48)&(z<1.81)
            trouser=(z<1.055)&(z>.22)
            # Outer seam, under-plate hem, two elbow creases, knee, crotch, blouse.
            seam=(sleeve&(np.abs(z-1.674)<.0035)&(y<-.045))
            seam|=trouser&(np.abs(y+.016)<.004)&(x>.215)
            fold=sleeve&((np.abs(x-(.595+.18*(z-1.645)))<.006)|
                         (np.abs(x-(.665-.25*(z-1.645)))<.005))&(y<.05)
            fold|=sleeve&(np.abs(x-.513)<.005)&(y<0)
            fold|=trouser&(np.abs(z-(.59+.24*y))<.006)&(y>.025)
            fold|=trouser&(np.abs(z-(.274+.27*y))<.005)
            fold|=trouser&(np.abs(z-(1.032-.25*x))<.005)&(y<-.045)
            rgb[cloth&seam]*=.62;rgb[cloth&fold]*=.60
        elif code==2:
            glint=(p[:,0]>-.106)&(p[:,0]<-.040)&(p[:,2]>2.040)&(p[:,2]<2.045)
            rgb[glint]=paint_color('34474B')
        elif code==3:
            mouth=(np.abs(p[:,0])<.041)&(np.abs(p[:,2]-(1.932+.07*np.abs(p[:,0])))<.0025)
            rgb[mouth]=paint_color('6F4945')
        else:
            distance=np.full(len(p),10.)
            for a,b in EDGE_SEGMENTS[code]:
                a=np.array(a);v=np.array(b)-a
                t=np.clip((p-a)@v/max(v@v,1e-12),0,1)
                distance=np.minimum(distance,np.linalg.norm(p-a-t[:,None]*v,axis=1))
            strength=np.clip(1-distance/.006,0,1)*.50
            color=paint_color('706B68')
            rgb=rgb*(1-strength[:,None])+color*strength[:,None]
        pixels[iy,ix,:3]=rgb
    image.pixels.foreach_set(pixels.ravel());image.update()


def bake_surface(merged):
    # One 1k atlas replaces flat fabric color without adding runtime surfaces.
    scene=bpy.context.scene
    visibility={obj:obj.hide_render for obj in scene.objects}
    for obj in scene.objects:obj.hide_render=obj!=merged
    merged.hide_set(False);merged.hide_render=False
    for obj in bpy.context.selected_objects:obj.select_set(False)
    merged.select_set(True);bpy.context.view_layer.objects.active=merged
    mask=merged.data.uv_layers.new(name='TeamMask')
    tint=merged.data.color_attributes['Tint']
    for loop in merged.data.loops:mask.data[loop.index].uv=(tint.data[loop.vertex_index].color[3],0)
    atlas=merged.data.uv_layers.new(name='SurfaceAtlas');merged.data.uv_layers.active=atlas
    bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(65),island_margin=.008)
    bpy.ops.object.mode_set(mode='OBJECT')
    mat=merged.data.materials[0].copy();mat.name='SZ_Infantry_Industrial'
    merged.data.materials.clear();merged.data.materials.append(mat)
    nodes=mat.node_tree.nodes;links=mat.node_tree.links
    nodes.clear()
    output=nodes.new('ShaderNodeOutputMaterial');emit=nodes.new('ShaderNodeEmission')
    links.new(socket(emit.outputs,'Emission'),socket(output.inputs,'Surface'))
    tintnode=nodes.new('ShaderNodeVertexColor');tintnode.layer_name='Tint'
    fabric=nodes.new('ShaderNodeVertexColor');fabric.layer_name='ClothMask'
    geometry=nodes.new('ShaderNodeNewGeometry')
    noise=nodes.new('ShaderNodeTexNoise');socket(noise.inputs,'Scale').default_value=14
    socket(noise.inputs,'Detail').default_value=1
    socket(noise.inputs,'Roughness').default_value=.65
    links.new(socket(geometry.outputs,'Position'),socket(noise.inputs,'Vector'))
    ramp=nodes.new('ShaderNodeValToRGB');C.enum_set(ramp.color_ramp,'interpolation','LINEAR')
    colors=[(.0,'383122'),(.38,'453B29'),(.62,'4E422E'),(1.0,'534631')]
    for i,(pos,h) in enumerate(colors):
        e=ramp.color_ramp.elements[i] if i<2 else ramp.color_ramp.elements.new(pos)
        e.position=pos;e.color=C.rgba(h,1)
    links.new(socket(noise.outputs,'Fac'),socket(ramp.inputs,'Fac'))
    blend=nodes.new('ShaderNodeMixRGB');C.enum_set(blend,'blend_type','MIX')
    links.new(socket(fabric.outputs,'Color'),blend.inputs[0])
    links.new(socket(tintnode.outputs,'Color'),blend.inputs[1]);links.new(socket(ramp.outputs,'Color'),blend.inputs[2])
    ao=nodes.new('ShaderNodeAmbientOcclusion');ao.samples=16;ao.only_local=True
    socket(ao.inputs,'Distance').default_value=.12
    shade=nodes.new('ShaderNodeMixRGB');C.enum_set(shade,'blend_type','MULTIPLY');shade.inputs[0].default_value=.55
    links.new(blend.outputs[0],shade.inputs[1]);links.new(socket(ao.outputs,'AO'),shade.inputs[2])
    links.new(shade.outputs[0],socket(emit.inputs,'Color'))
    image=bpy.data.images.new('Rifleman_surface_1k',width=1024,height=1024,alpha=False)
    C.enum_set(image.colorspace_settings,'name','sRGB')
    target=nodes.new('ShaderNodeTexImage');target.image=image;nodes.active=target
    try:scene.render.engine='CYCLES'
    except TypeError as error:raise RuntimeError('Cycles required for static atlas baking') from error
    scene.cycles.samples=16;scene.render.bake.margin=4
    assert 'EMIT' in [i.identifier for i in bpy.ops.object.bake.get_rna_type().properties['type'].enum_items]
    bpy.ops.object.bake(type='EMIT')
    paint_atlas_details(merged,image)
    image.filepath_raw=str(EXPORT/'rifleman_surface.png');C.enum_set(image,'file_format','PNG');image.save()
    # Store an ordinary PBR material in Blender; Godot uses the equivalent external shader.
    nodes.clear();output=nodes.new('ShaderNodeOutputMaterial');shader=nodes.new('ShaderNodeBsdfPrincipled')
    texture=nodes.new('ShaderNodeTexImage');texture.image=image
    uv=nodes.new('ShaderNodeUVMap');uv.uv_map='SurfaceAtlas'
    links.new(socket(uv.outputs,'UV'),socket(texture.inputs,'Vector'))
    links.new(socket(texture.outputs,'Color'),socket(shader.inputs,'Base Color'))
    socket(shader.inputs,'Roughness').default_value=.78
    links.new(socket(shader.outputs,'BSDF'),socket(output.inputs,'Surface'))
    # glTF TEXCOORD_0 is the mask, TEXCOORD_1 the atlas. Godot's texture-map import
    # promotes the base-color atlas to UV and moves the mask to UV2.
    merged.data.uv_layers.active_index=0
    for layer in merged.data.uv_layers:layer.active_render=layer.name=='TeamMask'
    image.pack()
    for obj,hidden in visibility.items():obj.hide_render=hidden


def main():
    assert bpy.app.background,'Use a disposable background Blender process'
    assert 'SZ_Infantry' in bpy.data.objects
    SOURCE.mkdir(parents=True,exist_ok=True);EXPORT.mkdir(parents=True,exist_ok=True)
    scene=bpy.data.scenes[C.SCENE];bpy.context.window.scene=scene
    rig=bpy.data.objects[R.RIG];C.enum_set(rig.data,'pose_position','REST')
    bpy.context.view_layer.update()
    skeleton=[(b.name,b.parent.name if b.parent else None,[list(r) for r in b.matrix_local]) for b in rig.data.bones]
    refine_shapes()
    human_uniform_revision()
    old=bpy.data.objects.get('Rifleman')
    if old:bpy.data.objects.remove(old,do_unlink=True)
    merged=merge_candidate();triangles=len(merged.data.loop_triangles)
    bake_surface(merged)
    # Model and candidate animation library remain separate runtime resources.
    for obj in bpy.context.selected_objects:obj.select_set(False)
    rig.select_set(True);merged.select_set(True)
    bpy.ops.export_scene.gltf(filepath=str(EXPORT/'rifleman_study.glb'),export_format='GLB',
        use_selection=True,use_active_scene=True,export_cameras=False,export_lights=False,
        export_extras=True,export_skins=True,export_influence_nb=4,
        export_rest_position_armature=True,export_animations=False)
    C.enum_set(rig.data,'pose_position','POSE')
    from refine_rifleman_poses import build_candidate_library
    build_candidate_library(ROOT)
    assert skeleton==[(b.name,b.parent.name if b.parent else None,[list(r) for r in b.matrix_local]) for b in rig.data.bones]
    rig.animation_data.action=bpy.data.actions['rifle_ready_idle_loop']
    rig.animation_data.action_slot=rig.animation_data.action.slots[0]
    scene.frame_set(1)
    # Show the textured runtime copy in this candidate file; keep editable pieces hidden.
    for o in bpy.data.collections[C.PARTS].objects:o.hide_render=True;o.hide_set(True)
    merged.hide_render=False;merged.hide_set(False)
    scene['status']='Industrial visual candidate; source master unchanged; not approved'
    scene['original_source']='art/units/rifleman/rifleman_study.blend'
    influences=max(len(v.groups) for v in merged.data.vertices)
    assert influences<=4
    points=[merged.matrix_world@v.co for v in merged.data.vertices]
    metrics=dict(blender_version=bpy.app.version_string,triangles=triangles,
        mesh_count=1,material_surfaces=1,bones=len(rig.data.bones),maximum_influences=influences,
        rest_bounds_min=[min(p[i] for p in points) for i in range(3)],
        rest_bounds_max=[max(p[i] for p in points) for i in range(3)],
        texture_size=[1024,1024],candidate=True,shared_master_modified=False,
        shared_skeleton_rest_unchanged=True,
        original_source_sha256=hashlib.sha256((ROOT/'art/units/rifleman/rifleman_study.blend').read_bytes()).hexdigest(),
        shared_animation_library_sha256=hashlib.sha256((ROOT/'game/assets/models/studies/rifleman/infantry_anims.glb').read_bytes()).hexdigest(),
        revision=3,pose_revision=1,refinement='Revision 3 human uniform; pose pass 1 narrows collar/yoke and lowers the carrier neckline; revision 2 fabric ramp unchanged')
    (SOURCE/'study_metrics.json').write_text(json.dumps(metrics,indent=2)+'\n')
    bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE/'rifleman_industrial.blend'),compress=True)
    print('RIFLEMAN_CANDIDATE_PASS '+json.dumps({'triangles':triangles,'bones':len(rig.data.bones),'surfaces':len(merged.data.materials)}))


if __name__=='__main__':main()
