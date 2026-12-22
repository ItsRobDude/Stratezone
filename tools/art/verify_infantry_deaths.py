"""Check the deaths on any equipped soldier in Blender without writing the source.

Use tools/blender.ps1 -Blend <role_rts.blend> -Script tools/art/verify_infantry_deaths.py
"""
import bpy
from mathutils.bvhtree import BVHTree

scene = bpy.context.scene
rig = bpy.data.objects["Infantry"]
mesh, = (obj for obj in rig.children if obj.type == 'MESH')
role = mesh.name.lower()
names = {g.index: g.name.removeprefix("mixamorig:") for g in mesh.vertex_groups}
weights = [{names[g.group]: g.weight for g in v.groups if g.weight > 0} for v in mesh.data.vertices]
gun = {i for i, w in enumerate(weights) if set(w) == {"weapon"}}
# A hose or cable joins the weapon to the soldier, so it may touch both.
feed = {i for i, w in enumerate(weights) if "weapon" in w} - gun
# The pack and its antenna give way under a soldier on his back.
pack = {i for i, w in enumerate(weights) if max(w, key=w.get) == "Spine2" and mesh.data.vertices[i].co.y > .2}
solid = set(range(len(weights))) - gun - feed
faces = [tuple(p.vertices) for p in mesh.data.polygons]
weapon_faces = [f for f in faces if gun.issuperset(f)]
body_faces = [f for f in faces if solid.issuperset(f)]
assert weapon_faces and body_faces
hose = [(a, b) for a, b in (e.vertices for e in mesh.data.edges) if a in feed or b in feed]

clips = sorted(a.name for a in bpy.data.actions if a.name.startswith(f"Death_{role}"))
# One clip serves both sides, or each side has its own.
assert clips in ([f"Death_{role}"], [f"Death_{role}_back", f"Death_{role}_front"]), clips
for clip in clips:
    rig.animation_data.action = bpy.data.actions[clip]
    first, last = map(int, rig.animation_data.action.frame_range)
    brushed = stretch = buried = 0
    previous = None
    for frame in range(first, last + 1):
        scene.frame_set(frame)
        points = [v.co.copy() for v in mesh.evaluated_get(bpy.context.evaluated_depsgraph_get()).data.vertices]
        floor = min(points[i].z for i in solid - pack)
        assert abs(floor) < .003, (clip, frame, "body off the ground", floor)
        assert min(points[i].z for i in gun) > -.003, (clip, frame, "weapon underground")
        # The ground only catches shadows in the game, so a buried pack or hose shows through it.
        buried = min(buried, min((points[i].z for i in pack | feed), default=0))
        stretch = max(stretch, max(((points[a] - points[b]).length for a, b in hose), default=0))
        hits = BVHTree.FromPolygons(points, weapon_faces).overlap(BVHTree.FromPolygons(points, body_faces))
        brushed += bool(hits)
        if previous:
            jump = max((a - b).length for i, (a, b) in enumerate(zip(points, previous)) if i in solid)
            # A kicked boot reaches about 0.5 m per frame. A flipped joint moves further.
            assert jump < .62, (clip, frame, "body jumped", jump)
        previous = points
    assert not hits, (clip, "weapon ends inside the body", len(hits))
    top = max(points[i].z for i in solid - pack)
    weapon = max(points[i].z for i in gun)
    assert top < .95 and weapon < .35, (clip, "not lying down", top, weapon)
    assert buried > -.2, (clip, "pack or hose buried", buried)
    assert stretch < .3, (clip, "hose stretched", stretch)
    print(clip, last - first, "frames, resting height (m)", round(top, 2), "weapon", round(weapon, 2),
          "frames touching the weapon", brushed, "longest hose segment", round(stretch, 2), "buried", round(buried, 2))
print("INFANTRY_DEATHS_PASS")
