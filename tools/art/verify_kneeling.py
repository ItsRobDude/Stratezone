"""Check the kneeling clips on an equipped soldier in Blender without writing the source.

Use tools/blender.ps1 -Blend <role_rts.blend> -Script tools/art/verify_kneeling.py
The standing clips have their own checks. Here the upper body has to match them, except for the
hands that make room for the raised knee. So only those, the legs, the ground and the way down
are new.
"""
import bpy
from mathutils.bvhtree import BVHTree

scene = bpy.context.scene
rig = bpy.data.objects["Infantry"]
mesh, = (obj for obj in rig.children if obj.type == 'MESH')
role = mesh.name.lower()
bones = {b.name.removeprefix("mixamorig:"): b for b in rig.pose.bones}
names = {g.index: g.name.removeprefix("mixamorig:") for g in mesh.vertex_groups}
labels = [names[max(v.groups, key=lambda g: g.weight).group] for v in mesh.data.vertices]
LEGS = {side + part for side in ("Left", "Right") for part in ("UpLeg", "Leg", "Foot", "ToeBase")}
faces = [tuple(p.vertices) for p in mesh.data.polygons]


def region(wanted):
    return [f for f in faces if all(labels[i] in wanted for i in f)]


legs = region(LEGS)
ARMS = {"weapon", *(side + part for side in ("Left", "Right") for part in ("Hand", "ForeArm", "Arm"))}
above = region(ARMS)
weapon = region({"weapon"})
torso = region(set(labels) - LEGS - {"weapon", "LeftHand", "RightHand"})
FREE = {"LeftShoulder", "LeftArm", "LeftForeArm", "LeftHand", "pauldron.L"} if role == "commander" else set()
grip = ["RightHand"] if role == "commander" else ["RightHand", "LeftHand"]
knee = [i for i, n in enumerate(labels) if n in ("RightUpLeg", "RightLeg")]
sole = {side: [i for i, n in enumerate(labels) if n in (side + "Foot", side + "ToeBase")] for side in ("Left", "Right")}
assert legs and above and knee


def pose(clip, frame, part=0.0):
    rig.animation_data.action = bpy.data.actions[clip]
    scene.frame_set(frame, subframe=part)
    return {n: b.matrix.copy() for n, b in bones.items()}


def points():
    return [v.co.copy() for v in mesh.evaluated_get(bpy.context.evaluated_depsgraph_get()).data.vertices]


def difference(a, b):
    return max(abs(a[i][j] - b[i][j]) for i in range(4) for j in range(4))


for clip in (f"Ready_{role}_loop", f"Aim_{role}_loop", f"Fire_{role}"):
    first, last = map(int, bpy.data.actions[clip].frame_range)
    low = "Kneel" + clip
    start, end = map(int, bpy.data.actions[low].frame_range)
    assert end - start == last - first, (low, "has another length")
    lifted = FREE | (ARMS if clip.startswith("Ready") else set())
    marks = None
    lift = 0
    for tick in range((last - first) * 4 + 1):
        frame, quarter = divmod(tick, 4)
        sample = low, tick / 4
        standing = pose(clip, first + frame, quarter / 4)
        before = points()
        kneeling = pose(low, start + frame, quarter / 4)
        for n in bones:
            if n in LEGS or n in lifted: continue
            a, b = (m["Hips"].inverted() @ m[n] for m in (standing, kneeling))
            assert difference(a, b) < .002, (sample, n, "differs from the standing pose", difference(a, b))
        for n in grip:
            a, b = (m["weapon"].inverted() @ m[n] for m in (standing, kneeling))
            assert difference(a, b) < .002, (sample, n, "lost its grip", difference(a, b))
        now = points()
        touching = [len(BVHTree.FromPolygons(p, weapon).overlap(BVHTree.FromPolygons(p, torso))) for p in (before, now)]
        assert touching[1] <= touching[0], (sample, "weapon in the body", touching)
        assert min(p.z for p in now) > -.008, (sample, "below ground", min(p.z for p in now))
        gap = min(now[i].z for i in knee)
        assert gap < .008, (sample, "knee off the ground", gap)
        for side in sole:
            lift = max(lift, min(now[i].z for i in sole[side]))
        feet = [kneeling[side + "Foot"].translation for side in sole]
        marks = marks or feet
        assert max((a - b).length for a, b in zip(marks, feet)) < .006, (sample, "a boot slides")
        hits = BVHTree.FromPolygons(now, above).overlap(BVHTree.FromPolygons(now, legs))
        assert not hits, (sample, "weapon or arm in a leg", len(hits))
    assert lift < .008, (low, "a boot hangs in the air", lift)
    if clip.endswith("_loop"):
        a, b = pose(low, start), pose(low, end)
        assert max(difference(a[n], b[n]) for n in bones) < .001, (low, "loop seam")
    head = pose(low, start)["Head"].translation.z / pose(clip, first)["Head"].translation.z
    print(low, end - start, "frames, head at", f"{head:.0%}", "of standing height")

for down, clip in ((f"KneelDown_{role}", f"Ready_{role}_loop"), (f"KneelDownAim_{role}", f"Aim_{role}_loop")):
    first, last = map(int, bpy.data.actions[down].frame_range)
    for frame, other in ((first, clip), (last, "Kneel" + clip)):
        a, b = pose(down, frame), pose(other, int(bpy.data.actions[other].frame_range[0]))
        assert max(difference(a[n], b[n]) for n in bones) < .003, (down, frame, "does not meet", other)
    lowest = 0
    previous = None
    for tick in range((last - first) * 4 + 1):
        pose(down, first + tick // 4, tick % 4 / 4)
        now = points()
        lowest = min(lowest, min(p.z for p in now))
        assert min(now[i].z for side in sole for i in sole[side]) < .02, (down, tick / 4, "both boots in the air")
        if previous:
            jump = max((a - b).length for a, b in zip(now, previous))
            assert jump < .06, (down, tick / 4, "jumps", jump)
        previous = now
    assert lowest > -.03, (down, "sinks into the ground", lowest)
    print(down, last - first, "frames, lowest point (m)", round(lowest, 3))
print("KNEELING_PASS")
