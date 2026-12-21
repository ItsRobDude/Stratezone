"""Check infantry actions on the equipped mesh in Blender."""
import bpy
from mathutils.bvhtree import BVHTree

scene = bpy.context.scene
rig = bpy.data.objects["Infantry"]
mesh, = (obj for obj in rig.children if obj.type == 'MESH')
role = mesh.name.lower()
assert role in ("cadet", "guardian", "commander", "grunt") and len(rig.pose.bones) == 25
assert mesh.matrix_world == rig.matrix_world


def label(vertex):
    strongest = max(vertex.groups, key=lambda group: group.weight)
    return mesh.vertex_groups[strongest.group].name.removeprefix("mixamorig:")


def parts():
    # The feed hose shares the weapon group at one end and the pack at the
    # other. Use connected components so the hose is checked separately.
    labels = [label(v) for v in mesh.data.vertices]
    neighbors = [set() for _ in labels]
    for edge in mesh.data.edges:
        a, b = edge.vertices
        neighbors[a].add(b)
        neighbors[b].add(a)
    pending = set(range(len(labels)))
    while pending:
        first = pending.pop()
        todo = [first]
        component = {first}
        while todo:
            unseen = neighbors[todo.pop()] - component
            component.update(unseen)
            todo.extend(unseen)
        pending.difference_update(component)
        names = {labels[i] for i in component}
        if "weapon" in names and "Spine2" in names:
            for i in component:
                labels[i] = "feed"
    faces = {}
    for face in mesh.data.polygons:
        faces.setdefault(labels[face.vertices[0]], []).append(tuple(face.vertices))
    return faces


faces = parts()
body = [f for name, group in faces.items()
        if name not in {"weapon", "feed", "RightHand", "LeftHand"} for f in group]
assert ("feed" in faces) == (role in ("guardian", "grunt"))
bones = rig.pose.bones
grip_sides = ("Left", "Right") if role in ("cadet", "guardian") else ("Right",)
hands = [bones["mixamorig:" + side + "Hand"] for side in grip_sides]


def grips():
    inverse = bones["weapon"].matrix.inverted()
    return [inverse @ hand.matrix for hand in hands]


def difference(a, b):
    return max(abs(m[i][j] - n[i][j]) for m, n in zip(a, b, strict=True)
               for i in range(4) for j in range(4))


def check_geometry(sample):
    current = mesh.evaluated_get(bpy.context.evaluated_depsgraph_get())
    points = [v.co.copy() for v in current.data.vertices]
    assert min(p.z for p in points) > -.007, (sample, "below ground")

    def tree(name):
        return BVHTree.FromPolygons(points, faces[name])

    assert not tree("weapon").overlap(BVHTree.FromPolygons(points, body)), (sample, "weapon clipping")
    if sample[0] == "Run_commander_loop":
        # The free arm swings past the belt and side plates on the backstroke.
        torso = BVHTree.FromPolygons(points, [face for part in ("Hips", "Spine", "Spine1", "Spine2")
                                              for face in faces.get(part, [])])
        for part in ("LeftHand", "LeftForeArm"):
            assert not tree(part).overlap(torso), (sample, part, "free arm clipping")
    if "feed" in faces:
        # Only the backpack socket is an intentional contact with the body.
        hits = tree("feed").overlap(BVHTree.FromPolygons(points, body))
        assert hits and all(body[j] in faces["Spine2"] for _, j in hits), (sample, "feed routing")
    for side in ("Left", "Right"):
        hand = tree(side+"Hand")
        # A sewn cuff can meet the glove at a shared edge with no triangle intersection.
        cuff = side+"ForeArm"
        connected = hand.overlap(tree(cuff)) or any(
            hand.find_nearest(points[i])[3] < .0001 for face in faces[cuff] for i in face)
        assert connected, (sample, side, "detached glove")
        if side in grip_sides:
            assert hand.overlap(tree("weapon")), (sample, side, "lost grip")
        elif role == "grunt":
            assert hand.overlap(tree("feed")), (sample, "lost cable")


rig.animation_data.action = bpy.data.actions[f"Ready_{role}_loop"]
scene.frame_set(1)
reference = grips()
actions = ("Ready", "Run", "Work") if role == "grunt" else ("Ready", "Run", "Raise", "Fire", "Aim")
for action in actions:
    loop = action in {"Ready", "Run", "Aim", "Work"}
    name = f"{action}_{role}" + ("_loop" if loop else "")
    clip = bpy.data.actions[name]
    rig.animation_data.action = clip
    first, last = map(int, clip.frame_range)
    for tick in range(first*4, last*4 + 1):
        frame, quarter = divmod(tick, 4)
        scene.frame_set(frame, subframe=quarter / 4)
        sample = (name, tick / 4)
        check_geometry(sample)
        if not quarter:
            assert difference(grips(), reference) < .0001, (sample, "grip alignment")
            if frame == first:
                start = [bone.matrix.copy() for bone in bones]
    if loop:
        assert difference(start, [bone.matrix for bone in bones]) < .0001, (name, "loop seam")
    print(name, (last-first)*4 + 1, "samples")
print("EQUIPPED_ACTIONS_PASS")
