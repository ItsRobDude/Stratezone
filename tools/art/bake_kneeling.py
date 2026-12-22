"""Bake kneeling copies of a soldier's own clips. See art/units/infantry_rts/README.md.

Run with tools/blender.ps1 on an equipped Rifleman, Cadet or Commander. Pass an output folder.
The upper body keeps the poses it has while standing, so the weapon stays fitted to the hands
and the shoulder. It comes down until the right knee rests on the ground. The left foot stands
flat in front and both boots stay on their marks. Hands that would sink into the raised knee
are lifted over it. The game blends into the aim to raise the weapon, so there is no clip for
that. -Y is forward, +X is anatomical left.
"""
from pathlib import Path
import sys

import bpy
from math import pi, sin
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
from infantry_action_rig import (
    Pose, bake, bones, boots, export_actions, idle, mesh, parent, rest, rig, role, scene, sides,
)

assert role in {"rifleman", "cadet", "commander"}
# Boots as sideways distance, fore/aft, toe-down pitch, outward yaw and knee spread. Then the pelvis moves back.
FRONT = .155, -.36, 0, 8, .16
BACK = .135, .43, 62, 6, .10
BACKWARD = .05
DOWN = 8  # Frames at 24 fps to go down.
READY, AIM, FIRE = f"Ready_{role}_loop", f"Aim_{role}_loop", f"Fire_{role}"
# How far the hands move to clear the knee. The weapon follows the right hand.
LIFT = {
    "rifleman": {READY: {"Left": (0, -.03, .10), "Right": (0, -.03, .10)}},
    "cadet": {READY: {"Left": (0, -.08, .20), "Right": (0, -.08, .20)}},
    "commander": {clip: {"Left": (.02, -.04, .10)} for clip in (READY, AIM, FIRE)},
}[role]
LEGS = {side + part for side, _ in sides for part in ("UpLeg", "Leg", "Foot", "ToeBase")}

knee = []
for vertex in mesh.data.vertices:
    parts = [(mesh.vertex_groups[g.group].name.removeprefix("mixamorig:"), g.weight)
             for g in vertex.groups if g.weight > 0]
    total = sum(w for _, w in parts)
    if all(n in ("RightUpLeg", "RightLeg") for n, _ in parts):
        knee.append([(n, w / total, rest[n].inverted() @ vertex.co) for n, w in parts])
assert knee


def move_hand(mats, side, offset):
    """Turn the arm at the shoulder and elbow. The hand keeps its direction, and what it holds follows."""
    shoulder, elbow, wrist = (mats[side + n].translation.copy() for n in ("Arm", "ForeArm", "Hand"))
    goal = wrist + Vector(offset)
    upper, lower = (elbow - shoulder).length, (wrist - elbow).length
    axis = goal - shoulder
    reach = axis.length
    assert abs(upper - lower) < reach < upper + lower, (side, reach)
    axis.normalize()
    along = (upper**2 - lower**2 + reach**2) / (2 * reach)
    bend = (elbow - shoulder) - axis * (elbow - shoulder).dot(axis)
    joint = shoulder + axis * along + bend.normalized() * max(0, upper**2 - along**2)**.5

    def turn(n, old, new, position):
        m = (old.rotation_difference(new).to_matrix() @ mats[n].to_3x3()).to_4x4()
        m.translation = position
        mats[n] = m

    turn(side + "Arm", elbow - shoulder, joint - shoulder, shoulder)
    turn(side + "ForeArm", wrist - elbow, goal - joint, joint)
    mats[side + "Hand"].translation = goal
    if side == "Right":
        mats["weapon"].translation += Vector(offset)


def lowered(standing, drop):
    p = Pose()
    for n, m in standing.items():
        if n not in LEGS:
            p.mats[n] = m.copy()
            p.mats[n].translation.y += BACKWARD
            p.mats[n].translation.z -= drop
    for (side, sign), (x, y, pitch, yaw, spread) in zip(sides, (FRONT, BACK)):
        p.leg(side, sign, x, y, 0, pitch, yaw, spread)
    return p


def kneel(standing):
    # Lower him until the knee touches. A breath or a recoil moves this by millimetres.
    high, low = .30, .60
    for _ in range(24):
        drop = (high + low) / 2
        p = lowered(standing, drop)
        gap = min(sum(w * (p.mats[n] @ v).z for n, w, v in parts) for parts in knee)
        high, low = (drop, low) if gap > 0 else (high, drop)
    p.drop = drop
    return p


def go_down(high, low):
    """From standing to kneeling. The left boot steps forward and the right one slides back on its toes."""
    for i in range(DOWN + 1):
        t = i / DOWN
        t = t * t * (3 - 2 * t)
        p = Pose()
        for n in bones:  # Parents come first.
            if n in LEGS:
                continue
            a, b = (m[parent[n]].inverted() @ m[n] if parent[n] else m[n] for m in (high, low))
            local = a.to_quaternion().slerp(b.to_quaternion(), t).to_matrix().to_4x4()
            local.translation = a.translation.lerp(b.translation, t)
            p.mats[n] = p.mats[parent[n]] @ local if parent[n] else local
        for side, _ in sides:
            foot = side + "Foot"
            boot, end = ((m[foot].to_3x3() @ rest[foot].to_3x3().transposed()).to_quaternion() for m in (high, low))
            boot = boot.slerp(end, t).to_matrix()
            goal = high[foot].translation.lerp(low[foot].translation, t)
            goal.z = .05 * sin(pi * t) * (side == "Left") - min((boot @ v).z for v in boots[side])
            bend = [m[side + "Leg"].translation - (m[side + "UpLeg"].translation + m[foot].translation) / 2 for m in (high, low)]
            p.ik(side + "UpLeg", side + "Leg", foot, goal, bend[0].normalized().lerp(bend[1].normalized(), t))
            p.orient(foot, boot)
        yield p


def poses(clip):
    rig.animation_data.action = bpy.data.actions[clip]
    first, last = map(int, rig.animation_data.action.frame_range)
    standing = []
    for frame in range(first, last + 1):
        scene.frame_set(frame)
        mats = {n: b.matrix.copy() for n, b in bones.items()}
        if frame == first:
            upright[clip] = {n: m.copy() for n, m in mats.items()}
        if role == "commander" and clip == READY:
            # His free arm hangs beside the raised thigh. Rest it on the knee as in the aim.
            for n in ("LeftShoulder", "LeftArm", "LeftForeArm", "LeftHand", "pauldron.L"):
                mats[n] = mats["Spine2"] @ free_arm[n]
        for side, offset in LIFT.get(clip, {}).items():
            move_hand(mats, side, offset)
        standing.append(mats)
    result = [kneel(mats) for mats in standing]
    drops = [p.drop for p in result]
    print(clip, "comes down (m)", round(min(drops), 3), round(max(drops), 3))
    return result


rig.animation_data.action = bpy.data.actions[AIM]
scene.frame_set(0)
free_arm = {n: bones["Spine2"].matrix.inverted() @ b.matrix for n, b in bones.items()}
idle.use_fake_user = True
upright = {}
clips = {clip: poses(clip) for clip in (READY, AIM, FIRE)}
for clip, frames in clips.items():
    bake("Kneel" + clip, frames)
for name, clip in ((f"KneelDown_{role}", READY), (f"KneelDownAim_{role}", AIM)):
    bake(name, go_down(upright[clip], clips[clip][0].mats))
export_actions()
