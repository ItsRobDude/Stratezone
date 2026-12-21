"""Bounded, static reference-form experiment; never reads prior infantry meshes.

Run in a disposable factory-startup background Blender. This is a separately
authored outer-surface blockout, not a rigged or production-ready character.
All contours below are explicit design controls. No naked body is retained
under the clothing and armor. Each completed source is preserved as an attempt.
"""
from pathlib import Path
import argparse
import hashlib
import json
import math
import sys

import bpy
import bmesh
from mathutils import Matrix, Vector

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "art/units/rifleman_control"
EVIDENCE = ROOT / "artifacts/rifleman-control-20261026"
MATERIALS = {}
OBJECTS = []


def material(name, rgb):
    m = bpy.data.materials.new("Control_" + name)
    m.diffuse_color = (*rgb, 1)
    p = next(node for node in m.node_tree.nodes if node.type == "BSDF_PRINCIPLED")
    p.inputs["Base Color"].default_value = (*rgb, 1)
    p.inputs["Roughness"].default_value = .82
    MATERIALS[name] = m
    return m


def mesh(name, vertices, faces, mat):
    data = bpy.data.meshes.new(name)
    data.from_pydata(vertices, [], faces)
    data.update()
    bm = bmesh.new()
    bm.from_mesh(data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(data)
    bm.free()
    obj = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(obj)
    data.materials.append(MATERIALS[mat])
    OBJECTS.append(obj)
    return obj


def contour(hx, hy, cx=0, cy=0, bevel=.28):
    # Eight chamfered silhouette corners; deliberately planar rather than round.
    return [(cx+x*hx, cy+y*hy) for x, y in
            [(-1+bevel,-1),(1-bevel,-1),(1,-1+bevel),(1,1-bevel),
             (1-bevel,1),(-1+bevel,1),(-1,1-bevel),(-1,-1+bevel)]]


def profile_volume(name, sections, mat):
    # Explicit outer garment/armor sections: z, half-width/depth, x/y center.
    vertices = [(x, y, z) for z, hx, hy, cx, cy in sections
                for x, y in contour(hx, hy, cx, cy)]
    faces = [tuple(reversed(range(8)))]
    for row in range(len(sections)-1):
        faces += [(row*8+i, row*8+(i+1)%8, (row+1)*8+(i+1)%8,
                   (row+1)*8+i) for i in range(8)]
    faces.append(tuple(range((len(sections)-1)*8, len(sections)*8)))
    return mesh(name, vertices, faces, mat)


def plate(name, outline, depth, mat):
    # Arbitrary authored front contour extruded along a supplied thickness vector.
    front = [Vector(p) for p in outline]
    n = len(front)
    vertices = [tuple(p) for p in front] + [tuple(p+Vector(depth)) for p in front]
    faces = [tuple(reversed(range(n))), tuple(range(n, n*2))]
    faces += [(i, (i+1)%n, (i+1)%n+n, i+n) for i in range(n)]
    return mesh(name, vertices, faces, mat)


def panel(name, center, size, mat, bevel=.22, rotation=None):
    x, y, z = center
    w, d, h = size
    outline = [(px, y-d/2, z+pz) for px,pz in contour(w/2,h/2,x,0,bevel)]
    obj = plate(name, outline, (0,d,0), mat)
    if rotation:
        pivot = Vector(center)
        for v in obj.data.vertices:
            v.co = pivot + rotation @ (v.co-pivot)
    return obj


def clothed_segment(name, points, widths, depths, mat="cloth"):
    # Hand-placed shoulder/elbow/cuff or hip/knee/cuff landmarks, no old skeleton.
    points = [Vector(p) for p in points]
    vertices = []
    for i, p in enumerate(points):
        axis = (points[min(i+1,len(points)-1)]-points[max(i-1,0)]).normalized()
        facing = Vector((0,-1,0))
        facing = (facing-axis*axis.dot(facing)).normalized()
        across = axis.cross(facing).normalized()
        for u,v in contour(widths[i],depths[i]):
            vertices.append(tuple(p+across*u+facing*v))
    faces = [tuple(reversed(range(8)))]
    for r in range(len(points)-1):
        faces += [(r*8+i,r*8+(i+1)%8,(r+1)*8+(i+1)%8,(r+1)*8+i) for i in range(8)]
    faces.append(tuple(range((len(points)-1)*8,len(points)*8)))
    return mesh(name,vertices,faces,mat)


def build_body():
    profile_volume("Outer_uniform_torso",[
        (1.02,.190,.125,0,.015),(1.15,.205,.140,0,.015),
        (1.37,.235,.160,0,.015),(1.63,.263,.165,0,.015),
        (1.76,.225,.135,0,.012)],"cloth")
    profile_volume("Raised_uniform_collar",[
        (1.75,.130,.100,0,.005),(1.83,.125,.110,0,.005),
        (1.87,.100,.085,0,.005)],"cloth")
    profile_volume("Visible_neck",[(1.81,.071,.067,0,0),(1.94,.075,.070,0,0)],"skin")
    # Only exposed face volume is present beneath the helmet.
    profile_volume("Face_jaw",[(1.852,.076,.060,0,-.058),
        (1.887,.110,.075,0,-.055),(1.971,.127,.092,0,-.043),
        (2.052,.130,.090,0,-.025)],"skin")
    plate("Nose_cheek_plane",[(-.030,-.145,1.987),(.030,-.145,1.987),
        (.042,-.158,1.935),(0,-.184,1.930),(-.042,-.158,1.935)],(0,.030,0),"skin")
    # Compact helmet with a broad low brow and squared temporal/occipital planes.
    profile_volume("Helmet_shell",[(2.010,.171,.154,0,.012),
        (2.100,.173,.157,0,.010),(2.166,.137,.129,0,.012),
        (2.200,.080,.080,0,.015)],"helmet")
    profile_volume("Helmet_low_rim",[(2.005,.178,.162,0,.010),
        (2.035,.180,.165,0,.010)],"armor")
    plate("Goggle_frame",[(-.136,-.155,2.035),(.136,-.155,2.035),
        (.125,-.185,1.965),(.057,-.195,1.942),(0,-.194,1.958),
        (-.057,-.195,1.942),(-.125,-.185,1.965)],(0,.022,0),"armor")
    plate("Goggle_lens",[(-.115,-.181,2.023),(.115,-.181,2.023),
        (.103,-.199,1.978),(.052,-.206,1.962),(0,-.205,1.976),
        (-.052,-.206,1.962),(-.103,-.199,1.978)],(0,.008,0),"lens")
    for s in (-1,1):
        panel("Helmet_ear_"+str(s),(s*.157,.010,1.993),(.063,.120,.118),"armor")
    panel("Helmet_brow_mount",(0,-.150,2.093),(.085,.040,.065),"armor")


def build_gear():
    # This front/side armor mass is visibly proud of the uniform, not a skin tile.
    plate("Chest_carrier",[(-.16,-.195,1.767),(.16,-.195,1.767),
        (.251,-.224,1.647),(.220,-.257,1.366),(.145,-.243,1.284),
        (-.145,-.243,1.284),(-.220,-.257,1.366),(-.251,-.224,1.647)],
        (0,.094,0),"armor")
    panel("Carrier_chest_plane",(0,-.265,1.635),(.350,.045,.180),"armor_lit")
    for s in (-1,1):
        plate("Carrier_strap_"+str(s),[(s*.130,-.180,1.790),(s*.213,-.150,1.810),
            (s*.240,-.235,1.625),(s*.156,-.265,1.620)],(0,.036,0),"webbing")
        profile_volume("Shoulder_armor_"+str(s),[
            (1.570,.060,.081,s*.357,-.006),
            (1.620,.091,.122,s*.345,-.005),
            (1.770,.105,.131,s*.290,.005),
            (1.824,.071,.102,s*.275,.010)],"armor")
    profile_volume("Utility_belt",[(1.100,.219,.153,0,.010),(1.201,.219,.153,0,.010)],"webbing")
    for i,x in enumerate([-.156,0,.156]):
        panel("Belt_front_pouch_"+str(i),(x,-.198,1.210),(.123,.090,.180),"webbing")
    for s in (-1,1):
        panel("Belt_side_pouch_"+str(s),(s*.215,.005,1.165),(.105,.158,.174),"webbing")
    panel("Radio_pack",(0,.303,1.501),(.436,.220,.537),"webbing")
    panel("Radio_top",(0,.302,1.784),(.383,.200,.077),"helmet")
    for x in [-.145,0,.145]:
        panel("Pack_rear_column_"+str(x),(x,.444,1.474),(.112,.066,.387),"webbing")
    for s in (-1,1):
        panel("Radio_side_case_"+str(s),(s*.257,.297,1.510),(.095,.190,.350),"webbing")
    panel("Radio_antenna",(.174,.290,1.986),(.016,.017,.409),"armor",bevel=.12)


def build_legs():
    for s in (-1,1):
        shift = .040 if s<0 else -.035
        clothed_segment("Trouser_thigh_"+str(s),[
            (s*.128,shift,1.108),(s*.160,shift+.007,.965),
            (s*.194,shift-.005,.786),(s*.193,shift-.025,.680)],
            [.124,.135,.118,.096],[.130,.135,.118,.105])
        clothed_segment("Trouser_shin_"+str(s),[
            (s*.193,shift-.025,.690),(s*.205,shift+.022,.491),
            (s*.223,shift+.014,.325),(s*.226,shift,.268)],
            [.096,.098,.082,.073],[.103,.110,.095,.075])
        panel("Cargo_pocket_"+str(s),(s*.264,shift+.005,.900),(.098,.202,.222),"webbing")
        panel("Kneepad_"+str(s),(s*.194,shift-.124,.683),(.184,.072,.228),"armor",bevel=.30)
        x=s*.226; y=shift
        # Explicit sole and toe/instep contours, low boot cuff rather than a greave.
        sole=[(x+px,y+py,.035) for px,py in
              [(-.081,-.225),(.063,-.236),(.102,-.180),(.090,.105),
               (.053,.137),(-.066,.128),(-.095,.075),(-.105,-.159)]]
        obj=plate("Boot_sole_"+str(s),sole,(0,0,.047),"sole")
        top=[]
        for px,py in [(-.078,-.213),(.061,-.224),(.096,-.173),(.080,.098),
                      (.048,.121),(-.060,.112),(-.083,.067),(-.098,-.151)]:
            z=.120 if py<-.12 else .235
            top.append((x+px,y+py,z))
        verts=[(p[0],p[1],.075) for p in top]+top
        faces=[tuple(reversed(range(8))),tuple(range(8,16))]
        faces += [(i,(i+1)%8,(i+1)%8+8,i+8) for i in range(8)]
        mesh("Boot_upper_"+str(s),verts,faces,"boot")
        profile_volume("Boot_cuff_"+str(s),[(.190,.074,.073,x,y+.023),(.285,.071,.071,x,y+.023)],"boot")


def build_arms_weapon():
    wrists=[(-.070,-.418,1.326),(.285,-.477,1.300)]
    for i,s in enumerate([-1,1]):
        shoulder=(s*.277,.008,1.739)
        elbow=(s*.388,-.122,1.386)
        wrist=wrists[i]
        clothed_segment("Uniform_upper_arm_"+str(s),[shoulder,
            (s*.344,-.041,1.575),elbow],[.110,.112,.096],[.117,.114,.102])
        clothed_segment("Uniform_forearm_"+str(s),[elbow,
            tuple(Vector(elbow).lerp(Vector(wrist),.50)),wrist],
            [.096,.105,.071],[.102,.108,.074])
        hand_end=Vector(wrist)+Vector((.018,-.050,.024))
        clothed_segment("Glove_"+str(s),[wrist,tuple(hand_end),tuple(hand_end+Vector((.009,-.032,.015)))],
            [.074,.078,.062],[.062,.066,.040],"armor")
    direction=Vector((.940,-.342,-.080)).normalized()
    across=Vector((.342,.940,0)).normalized()
    origin=Vector((-.285,-.270,1.480))
    def weapon_part(name,coords,thickness,mat):
        return plate(name,[tuple(origin+direction*d+Vector((0,0,z))-across*thickness/2)
                           for d,z in coords],tuple(across*thickness),mat)
    weapon_part("Bullpup_chassis",[(-.035,.075),(.115,.100),(.165,.058),
        (.580,.045),(.650,.010),(.650,-.057),(.407,-.078),
        (.337,-.119),(.115,-.111),(.115,-.153),(-.035,-.128)],.091,"helmet")
    weapon_part("Bullpup_lower",[(.075,-.065),(.407,-.065),(.407,-.116),
        (.310,-.139),(.285,-.120),(.078,-.120)],.077,"armor")
    weapon_part("Bullpup_rear_magazine",[(.140,-.104),(.245,-.104),(.224,-.298),
        (.141,-.286)],.068,"armor")
    weapon_part("Bullpup_pistol_grip",[(.320,-.105),(.380,-.111),(.351,-.238),
        (.299,-.226)],.061,"armor")
    weapon_part("Bullpup_short_barrel",[(.630,-.012),(.781,-.012),(.781,-.048),(.630,-.048)],.040,"armor")
    weapon_part("Bullpup_top_rail",[(.266,.055),(.604,.055),(.604,.079),(.266,.079)],.041,"armor")
    weapon_part("Bullpup_optic",[(.274,.080),(.395,.080),(.390,.143),(.285,.143)],.075,"armor")


def area(name, location, energy, size):
    data=bpy.data.lights.new(name,"AREA");data.energy=energy;data.shape="DISK";data.size=size
    obj=bpy.data.objects.new(name,data);bpy.context.scene.collection.objects.link(obj)
    obj.location=location;obj.rotation_euler=(Vector((0,0,1.2))-obj.location).to_track_quat('-Z','Y').to_euler()


def render(scene,out):
    scene.render.engine="CYCLES";scene.cycles.device="CPU";scene.cycles.samples=12
    scene.cycles.use_denoising=True
    scene.render.resolution_x=680;scene.render.resolution_y=920;scene.render.resolution_percentage=100
    scene.render.film_transparent=True
    scene.render.image_settings.file_format="PNG";scene.render.image_settings.color_mode="RGBA"
    scene.view_settings.view_transform="Standard"
    scene.world.color=(.15,.15,.15)
    area("Key",(-3,-5,7),550,5);area("Fill",(4,-2,4),260,4);area("Rim",(-1,3,5),400,4)
    cam_data=bpy.data.cameras.new("Review_Ortho");cam=bpy.data.objects.new("Review_Ortho",cam_data)
    scene.collection.objects.link(cam);scene.camera=cam;cam_data.type="ORTHO";cam_data.ortho_scale=2.55
    target=Vector((0,-.035,1.10));records=[]
    clay=material("review_clay",(.55,.55,.55))
    black=material("review_black",(0,0,0))
    for mode in ["flat","clay","silhouette"]:
        scene.view_layers[0].material_override=clay if mode=="clay" else black if mode=="silhouette" else None
        for angle in range(0,360,45):
            yaw=math.radians(155-angle);pitch=math.radians(20)
            cam.location=target+Vector((7*math.sin(yaw),-7*math.cos(yaw),7*math.tan(pitch)))
            cam.rotation_euler=(target-cam.location).to_track_quat('-Z','Y').to_euler()
            path=out/f"{mode}_{angle:03}.png";scene.render.filepath=str(path)
            bpy.ops.render.render(write_still=True)
            records.append({"file":path.name,"yaw":155-angle,"pitch":20,"mode":mode})
    scene.view_layers[0].material_override=None
    return records


def main():
    args=argparse.ArgumentParser();args.add_argument("--attempt",type=int,choices=[1,2],required=True)
    args.add_argument("--render-existing",action="store_true")
    options=args.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])
    assert bpy.app.background,"Use a disposable background Blender process"
    path=SOURCE/f"attempt_{options.attempt:02}.blend"
    out=EVIDENCE/f"attempt_{options.attempt:02}";out.mkdir(parents=True,exist_ok=True)
    if options.render_existing:
        bpy.ops.wm.open_mainfile(filepath=str(path))
        scene=bpy.context.scene
        OBJECTS.extend(obj for obj in scene.objects if obj.type=="MESH")
    else:
        assert not path.exists(),"Completed attempts are immutable; do not overwrite them"
        assert options.attempt==1,"Attempt 2 requires an explicit reviewed whole-form revision"
        bpy.ops.object.select_all(action="SELECT");bpy.ops.object.delete(use_global=False)
        for name,rgb in {"cloth":(.30,.285,.175),"helmet":(.34,.335,.225),
            "armor":(.105,.117,.111),"armor_lit":(.16,.18,.17),
            "webbing":(.265,.265,.160),"boot":(.235,.187,.140),
            "sole":(.066,.070,.060),"skin":(.53,.33,.20),"lens":(.025,.18,.21)}.items():
            material(name,rgb)
        build_body();build_gear();build_legs();build_arms_weapon()
        scene=bpy.context.scene;scene.name="Rifleman_Control_Static_01"
        for obj in OBJECTS:obj.data.calc_loop_triangles()
        triangles=sum(len(o.data.loop_triangles) for o in OBJECTS)
        assert triangles<=2000,f"Static blockout exceeds the declared 2000-triangle cap: {triangles}"
        bpy.ops.wm.save_as_mainfile(filepath=str(path))
    records=render(scene,out)
    metrics={"blender":bpy.app.version_string,"source":str(path.relative_to(ROOT)),
        "source_sha256":hashlib.sha256(path.read_bytes()).hexdigest(),"attempt":options.attempt,
        "triangles":sum(len(o.data.loop_triangles) for o in OBJECTS),"mesh_objects":len(OBJECTS),
        "source_method":"new explicit reference-form outer surfaces; background bpy authoring; no prior mesh/factory inputs",
        "rigged":False,"textures":False,"runtime_export":False,"accepted":False,
        "render_method":{"engine":"Cycles CPU","samples":12,"orthographic_height":2.55,
                         "resolution":[680,920],"light":"fixed world key/fill/rim","view_transform":"Standard"},
        "captures":records,"scope":"static whole-form test only; not production or animation acceptance"}
    (SOURCE/f"attempt_{options.attempt:02}_metrics.json").write_text(json.dumps(metrics,indent=2),encoding="utf-8")
    (out/"receipt.json").write_text(json.dumps(metrics,indent=2),encoding="utf-8")
    print("RIFLEMAN_CONTROL_RENDERED",json.dumps({"attempt":options.attempt,"triangles":metrics['triangles'],"captures":len(records)}))


if __name__=="__main__":main()
