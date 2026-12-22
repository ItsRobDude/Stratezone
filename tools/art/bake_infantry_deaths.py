"""Bake the deaths for any equipped RTS soldier. See art/units/infantry_rts/README.md.

Run with tools/blender.ps1. Pass an output folder and the Shooter Pack ZIP.
The falls are absolute poses, unlike the aim and fire clips that add motion to a fitted
stance. The body rests on its lowest point in every frame. The weapon leaves the hand and
settles flat on the ground. -Y is forward, +X is anatomical left.
"""
from pathlib import Path
import sys
from zipfile import ZipFile

from mathutils import Matrix, Vector
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from infantry_action_rig import (
    Pose as EquippedPose, args, bake, bones, export_actions, idle, mesh, ready, rest, role, rot,
    sample_mixamo, scene, sides,
)

# Source clip, its last 60 Hz frame, and (clip seconds, source seconds) keys. The sway before
# each fall is cut and the drop tightened.
BUCKLE = "death from front headshot.fbx", 170, [(0, .50), (.12, .85), (.70, 1.75), (28/24, 2.55)]
PITCH = "death from the back.fbx", 177, [(0, .75), (.12, 1.0), (.72, 1.80), (30/24, 2.70)]
KNEEL = "death from back headshot.fbx", 222, [(0, .15), (.12, .55), (.50, 1.48), (.62, 2.05), (.98, 2.62), (32/24, 3.0)]
TOPPLE = "death from right.fbx", 197, [(0, .30), (.12, .66), (.66, 1.64), (27/24, 2.3)]
CRUMPLE = "death from the front.fbx", 205, [(0, .10), (.18, .60), (.36, 1.05), (.95, 2.35), (30/24, 2.8)]
# Named for the side the shot came from, with the weapon's resting place as metres and heading.
# BUCKLE lands on the back. That would bury the Guardian's and Grunt's deep packs. The Guardian
# has one fall for both sides because the others overstretch his hose or throw the cannon behind him.
DEATHS = {
    "rifleman": {"front": (BUCKLE, (-.98, -.42, -128)), "back": (PITCH, (-.78, -.95, -75))},
    "cadet": {"front": (TOPPLE, (.15, -.80, -60)), "back": (KNEEL, (-.88, -.95, -110))},
    "guardian": {"": (KNEEL, (-.99, -1.28, -60))},
    "commander": {"front": (CRUMPLE, (-.62, -1.30, -130)), "back": (PITCH, (-.72, -1.05, -80))},
    "grunt": {"front": (TOPPLE, (.73, -.77, 150)), "back": (CRUMPLE, (.37, -.90, -90))},
}
# Straight bones follow the source direction. The rest keep their offset from the bind pose,
# so the vest, helmet and soles stay square to the body.
LIMBS = {side + part for side, _ in sides for part in ("Arm", "ForeArm", "Hand", "UpLeg", "Leg")}
DROP = 11  # Frames at 24 fps for the weapon to reach the ground.

def seat_cable():
    """Give the Grunt's whole cable plug to the tool. Two of its vertices followed his left hand."""
    index = {name: mesh.vertex_groups[bones[name].name].index for name in ("LeftHand", "weapon")}
    owner = {v.index: v.groups[0].group for v in mesh.data.vertices
             if len([g for g in v.groups if g.weight > 0]) == 1}
    strays = set()
    for edge in mesh.data.edges:
        for a, b in (edge.vertices, reversed(edge.vertices)):
            if owner.get(a) == index["LeftHand"] and owner.get(b) == index["weapon"]:
                strays.add(a)
    # Keep the plug where it already sits in the ready pose.
    move = rest["weapon"] @ ready["weapon"].inverted() @ ready["LeftHand"] @ rest["LeftHand"].inverted()
    for i in strays:
        mesh.data.vertices[i].co = move @ mesh.data.vertices[i].co
        mesh.vertex_groups[index["LeftHand"]].remove([i])
        mesh.vertex_groups[index["weapon"]].add([i], 1, 'REPLACE')
    mesh.data.update()
    print("Cable plug vertices moved to the tool", sorted(strays))


if role == "grunt":
    seat_cable()

gun, body = [], []
for vertex in mesh.data.vertices:
    parts = [(mesh.vertex_groups[g.group].name.removeprefix("mixamorig:"), g.weight)
             for g in vertex.groups if g.weight > 0]
    total = sum(w for _, w in parts)
    parts = [(n, w / total, rest[n].inverted() @ vertex.co) for n, w in parts]
    main = max(parts, key=lambda part: part[1])[0]
    if any(n == "weapon" for n, _, _ in parts):
        # A feed hose shares the weapon and follows both ends.
        if len(parts) == 1:
            gun.append(parts[0][2])
    elif main != "Spine2" or vertex.co.y <= .2:
        # The pack and its antenna give way under a soldier on his back.
        body.append(parts)


class Fallen(EquippedPose):
    moving = ("Hips", "weapon")

    def settle(self):
        lowest = min(sum(w * (self.mats[n] @ v).z for n, w, v in parts) for parts in body)
        for m in self.mats.values():
            m.translation.z -= lowest


def fall(sample, bind):
    p = Fallen()
    scale = rest["Hips"].translation.z / bind["Hips"].translation.z
    for n in bones:  # Parents come first.
        if n == "weapon":
            continue
        if n.startswith("pauldron"):
            side = "Left" if n.endswith("L") else "Right"
            chest = p.mats["Spine2"].to_3x3() @ rest["Spine2"].to_3x3().transposed()
            upper = p.mats[side + "Arm"].to_3x3() @ rest[side + "Arm"].to_3x3().transposed()
            p.orient(n, chest.to_quaternion().slerp(upper.to_quaternion(), .48).to_matrix())
            continue
        theirs = bind[n].to_3x3()
        if n in LIMBS:
            # Cancel the T-pose to A-pose swing and keep only the difference in roll.
            theirs = theirs.col[1].rotation_difference(rest[n].to_3x3().col[1]).to_matrix() @ theirs
        p.orient(n, sample[n].to_3x3() @ theirs.transposed(),
                 sample[n].translation * scale if n == "Hips" else None)
    p.settle()
    return p


def lay_flat(x, y, heading):
    """Rest the weapon on its broad side with the muzzle toward heading."""
    points = np.array(gun)
    centre = points.mean(0)
    _, axes = np.linalg.eigh((points - centre).T @ (points - centre))
    bore, up = Vector(axes[:, 2]), Vector(axes[:, 0])
    # Every weapon points forward in the ready pose.
    if (ready["weapon"].to_3x3() @ bore).y > 0:
        bore.negate()
    level = Matrix((bore, up.cross(bore), up))
    turn = rot("Z", heading) @ level
    flat = turn.to_4x4()
    middle = turn @ Vector(centre)
    flat.translation = Vector((x - middle.x, y - middle.y, -min((turn @ v).z for v in gun)))
    return flat


def death(archive, source, place):
    filename, end, timing = source
    count = round(timing[-1][0] * scene.render.fps / scene.render.fps_base)
    times = np.interp(np.linspace(0, timing[-1][0], count + 1), *zip(*timing)) * 60
    bind = {}
    samples = sample_mixamo(archive, filename, [*map(float, times), end], bind)[:-1]
    poses = [fall(sample, bind) for sample in samples]

    # The hands open on the hit. Start from the carry, which clears the vest.
    flat = lay_flat(*place)
    held = poses[0].mats["Spine2"] @ ready["Spine2"].inverted() @ ready["weapon"]
    for i, p in enumerate(poses):
        t = min(1, i / DROP)
        weapon = held.to_quaternion().slerp(flat.to_quaternion(), t).to_matrix().to_4x4()
        weapon.translation = held.translation.lerp(flat.translation, 1 - (1 - t)**2)
        weapon.translation.z = held.translation.z + (flat.translation.z - held.translation.z) * t * t
        # A long weapon can touch down before it is level.
        weapon.translation.z -= min(0, min((weapon @ v).z for v in gun))
        p.mats["weapon"] = weapon
    return poses


idle.use_fake_user = True
with ZipFile(args[1]) as pack:
    for side, (source, place) in DEATHS[role].items():
        bake(f"Death_{role}" + (f"_{side}" if side else ""), death(pack, source, place))
export_actions()
