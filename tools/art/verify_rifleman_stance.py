"""Check the deformed RTS Rifleman in Blender without writing the source.

Use tools/blender.ps1 -Blend <rifleman_rts.blend> -Script tools/art/verify_rifleman_stance.py
"""
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

scene = bpy.context.scene
rig = bpy.data.objects["Infantry"]
mesh = bpy.data.objects["Rifleman"]
assert mesh.matrix_world == rig.matrix_world
# Lower edge of the butt pad in weapon bone space, also used by the Godot check.
pad = Vector((-.100087, .052747, .220208))


def dominant(vertex):
    influence = max(vertex.groups, key=lambda group: group.weight)
    return mesh.vertex_groups[influence.group].name.removeprefix("mixamorig:")


def vertices():
    evaluated = mesh.evaluated_get(bpy.context.evaluated_depsgraph_get())
    return [v.co.copy() for v in evaluated.data.vertices]


groups = [dominant(v) for v in mesh.data.vertices]
faces = [tuple(p.vertices) for p in mesh.data.polygons]
gun, armor, body = [], [], []
for face in faces:
    labels = {groups[i] for i in face}
    if "weapon" in labels:
        assert labels == {"weapon"}
        gun.append(face)
    elif not labels <= {"RightHand", "LeftHand"}:  # Gloves grip the weapon.
        body.append(face)
        if "Spine2" in labels:
            armor.append(face)

assert gun and armor and body
for clip in ("Raise_rifleman", "Fire_rifleman", "Aim_rifleman_loop"):
    action = bpy.data.actions[clip]
    rig.animation_data.action = action
    first, last = map(int, action.frame_range)
    gaps = []
    for step in range(first*4, last*4 + 1):
        frame, quarter = divmod(step, 4)
        scene.frame_set(frame, subframe=quarter / 4)
        points = vertices()
        weapon = BVHTree.FromPolygons(points, gun)
        soldier = BVHTree.FromPolygons(points, body)
        hits = weapon.overlap(soldier)
        # The initial carry rests against the vest. Check the lift once it leaves that pose.
        if clip == "Raise_rifleman" and step == first*4:
            assert all(body[j] in armor for _, j in hits), (clip, frame, hits)
            continue
        assert not hits, (clip, step / 4, "rifle intersects body", len(hits))
        if clip == "Raise_rifleman" and frame < last:
            continue
        point = rig.pose.bones["weapon"].matrix @ pad
        assert weapon.find_nearest(point)[3] < .0001, "Pad marker no longer on stock"
        gap = BVHTree.FromPolygons(points, armor).find_nearest(point)[3]
        assert gap < .0025, (clip, step / 4, "unseated stock", gap)
        gaps.append(gap)
    print(clip, len(gaps), "shouldered samples, pad gap (mm)",
          round(min(gaps)*1000, 2), round(max(gaps)*1000, 2))
print("RIFLEMAN_STANCE_PASS")
