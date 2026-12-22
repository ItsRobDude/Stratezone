"""Shared Blender helpers for equipped infantry. One source rig per background bake."""
from math import radians, sqrt
from pathlib import Path
import sys
from tempfile import TemporaryDirectory

import bpy
from mathutils import Matrix, Vector

args = sys.argv[sys.argv.index("--") + 1:]
out = Path(args[0]).resolve()
out.mkdir(parents=True, exist_ok=True)
scene = bpy.context.scene
rig = bpy.data.objects["Infantry"]
mesh, = (obj for obj in rig.children if obj.type == 'MESH')
role = mesh.name.lower()
assert role in {"cadet", "guardian", "rifleman", "commander", "grunt"}
assert Path(bpy.data.filepath).resolve() != out / f"{role}_rts.blend"
idle = bpy.data.actions[f"Ready_{role}_loop"]
rig.animation_data.action = idle
scene.frame_start = 0
scene.frame_set(1)
assert scene.render.fps == 24


def rot(axis, angle):
    return Matrix.Rotation(radians(angle), 3, axis)


def short(name):
    return name.removeprefix("mixamorig:")


bones = {short(b.name): b for b in rig.pose.bones}
idle_hips = bones["Hips"].location.copy()
idle_weapon = bones["weapon"].location.copy()
parent = {n: short(b.parent.name) if b.parent else None for n, b in bones.items()}
rest = {n: b.bone.matrix_local.copy() for n, b in bones.items()}
ready = {n: b.matrix.copy() for n, b in bones.items()}
local = {n: rest[parent[n]].inverted() @ m if parent[n] else m for n, m in rest.items()}
sides = [("Left", 1), ("Right", -1)]
boots = {}
evaluated = mesh.evaluated_get(bpy.context.evaluated_depsgraph_get())
for side, sign in sides:
    groups = {mesh.vertex_groups[bones[side + part].name].index for part in ["Foot", "ToeBase"]}
    boots[side] = [v.co - ready[side + "Foot"].translation for v in evaluated.data.vertices
                   if any(g.group in groups and g.weight >= .5 for g in v.groups)]

class Pose:
    # Every other bone only rotates, so segment lengths stay fixed.
    moving = ("Hips",)

    def __init__(self):
        self.mats = {}

    def joint(self, n):
        return self.mats[parent[n]] @ local[n].translation

    def orient(self, n, rotation, position=None):
        m = (rotation @ rest[n].to_3x3()).to_4x4()
        m.translation = self.joint(n) if position is None else position
        self.mats[n] = m

    def ik(self, upper, lower, tip, goal, pole):
        # Solve the limb in armature space, keeping both segment lengths fixed.
        start = self.joint(upper)
        u = rest[lower].translation - rest[upper].translation
        v = rest[tip].translation - rest[lower].translation
        axis = goal - start
        d = axis.length
        assert abs(u.length - v.length) < d < u.length + v.length, (tip, d, u.length + v.length)
        axis.normalize()
        reach = (u.length_squared - v.length_squared + d*d) / (2*d)
        bend = (pole - axis*pole.dot(axis)).normalized()
        joint = start + axis*reach + bend*sqrt(max(0, u.length_squared - reach*reach))
        self.orient(upper, u.rotation_difference(joint - start).to_matrix())
        self.orient(lower, v.rotation_difference(goal - joint).to_matrix())

    def leg(self, side, sign, x, y, lift, pitch, yaw, spread):
        boot = rot("Z", sign*yaw) @ rot("X", pitch)
        floor = min((boot @ v).z for v in boots[side])
        target = Vector((sign*x, y, lift - floor))
        self.ik(side+"UpLeg", side+"Leg", side+"Foot", target, Vector((sign*spread, -1, 0)))
        self.orient(side+"Foot", boot)

    def grips(self, origin, delta, reference, shoulder_yaw, arm_spread, elbows=None):
        """Move both grips rigidly with the weapon and solve the elbows against them."""
        for side, sign in sides:
            arm, hand = side+"Arm", side+"Hand"
            yaw = shoulder_yaw[0 if sign > 0 else 1]
            clavicle = self.chest @ rot("Z", yaw) if yaw else self.chest
            self.orient(side+"Shoulder", clavicle)
            target = origin + delta @ (ready[hand].translation - reference)
            pole = Vector((sign*arm_spread, -.26, -1.3))
            if elbows is not None:
                pole += elbows[side] * (pole.length / bones[arm].length)
            self.ik(arm, side+"ForeArm", hand, target, pole)
            self.orient(hand, delta @ ready[hand].to_3x3() @ rest[hand].to_3x3().transposed())
            upper = self.mats[arm].to_3x3() @ rest[arm].to_3x3().transposed()
            plate = self.chest.to_quaternion().slerp(upper.to_quaternion(), .48)
            self.orient("pauldron."+side[0], plate.to_matrix())

    def torso(self, offset, yaw, lean, twist, roll, head):
        self.orient("Hips", rot("Z", yaw), rest["Hips"].translation + offset)
        for n, t in [("Spine", .56), ("Spine1", .86), ("Spine2", 1)]:
            self.chest = rot("Y", roll*t) @ rot("X", lean*t) @ rot("Z", yaw + (twist-yaw)*t)
            self.orient(n, self.chest)
        self.orient("Neck", head)
        self.orient("Head", head)

    def key(self, frame, previous):
        for n, b in bones.items():
            basis = Matrix.Identity(4)
            if n in self.mats:
                m = self.mats[n]
                relative = self.mats[parent[n]].inverted() @ m if parent[n] else m
                basis = local[n].inverted() @ relative
            q = basis.to_quaternion()
            if n in previous:
                q.make_compatible(previous[n])
            previous[n] = q
            b.rotation_mode = "QUATERNION"
            b.rotation_quaternion = q
            b.keyframe_insert("rotation_quaternion", frame=frame, group=b.name)
            if n in self.moving:
                b.location = basis.translation
                b.keyframe_insert("location", frame=frame, group=b.name)


# Two steps per cycle, 2.64 m. During stance the foot moves back by exactly
# the travel distance. The trailing heel lifts as the boot rolls onto its toe.
# Keys are (fore/aft, sole clearance, toe-down pitch) at 1/20-cycle intervals.
step = [
    (-.32, 0, -8), (-.188, 0, 0), (-.056, 0, 0), (.076, 0, 0),
    (.208, 0, 0), (.340, 0, 5), (.463, 0, 17), (.565, .018, 34),
    (.616, .079, 50), (.617, .158, 62), (.563, .229, 67),
    (.455, .264, 64), (.314, .265, 55), (.142, .249, 43),
    (-.047, .218, 27), (-.223, .174, 11), (-.352, .133, -3),
    (-.421, .099, -11), (-.436, .070, -15), (-.404, .038, -14)
]


def bake(name, poses):
    rig.animation_data.action = None
    old = bpy.data.actions.get(name)
    if old:
        bpy.data.actions.remove(old)
    previous = {}
    for i, pose in enumerate(poses):
        pose.key(i, previous)
    action = rig.animation_data.action
    action.name = name
    action.use_fake_user = True
    scene.frame_set(1)
    print(name, action.frame_range[:])


def sample_mixamo(archive, filename, times, bind=None):
    """Read only transforms. Source skeleton, scale, helpers and rest pose differ from our soldier.

    Pass a dict as bind to also receive the source's rest pose.
    """
    timing = scene.render.fps, scene.render.fps_base, scene.frame_start, scene.frame_end
    before = set(bpy.data.objects)
    with TemporaryDirectory() as scratch:
        path = Path(scratch) / filename
        path.write_bytes(archive.read(filename))
        bpy.ops.wm.fbx_import(filepath=str(path), use_anim=True, ignore_leaf_bones=False)
    added = set(bpy.data.objects) - before
    source = next(o for o in added if o.type == 'ARMATURE')
    armature = source.data
    action = source.animation_data.action
    start, end = action.frame_range
    # The selected clips are 60 Hz. Keep only the motion on shared bones.
    assert scene.render.fps / scene.render.fps_base == 60 and abs(end - start - times[-1]) < .001
    print(filename, start, end, len(source.pose.bones), "bones")
    if bind is not None:
        bind.update({short(b.name): (source.matrix_world @ b.matrix_local).normalized()
                     for b in armature.bones if short(b.name) in bones})
    frames = []
    for t in times:
        scene.frame_set(int(start + t), subframe=t % 1)
        world = source.matrix_world
        frames.append({short(b.name): (world @ b.matrix).normalized()
                       for b in source.pose.bones if short(b.name) in bones})
    for obj in added:
        bpy.data.objects.remove(obj, do_unlink=True)
    bpy.data.armatures.remove(armature)
    bpy.data.actions.remove(action)
    scene.render.fps, scene.render.fps_base, scene.frame_start, scene.frame_end = timing
    scene.frame_set(1)
    return frames


def export_actions():
    scene.frame_end = max(scene.frame_end, 74)
    rig.animation_data.action = idle
    # Restore the original idle height even when switching directly from a bent-knee action in Blender.
    bones["Hips"].location = idle_hips
    bones["Hips"].keyframe_insert("location", frame=1, group=bones["Hips"].name)
    # A death leaves the weapon on the ground. Every other clip carries it in the hand.
    bones["weapon"].location = idle_weapon
    scene.frame_set(1)
    bpy.ops.object.select_all(action="DESELECT")
    rig.select_set(True)
    mesh.select_set(True)
    bpy.context.view_layer.objects.active = mesh
    bpy.ops.wm.save_as_mainfile(filepath=str(out / f"{role}_rts.blend"), copy=True)
    bpy.ops.export_scene.gltf(
        filepath=str(out / f"{role}_rts.glb"), export_format="GLB", use_selection=True,
        export_yup=True, export_skins=True, export_influence_nb=4, export_animations=True,
        export_animation_mode="ACTIONS", export_force_sampling=True, export_frame_range=True,
        export_optimize_animation_size=False, export_image_format="AUTO")
