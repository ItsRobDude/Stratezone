"""Bake the RTS Rifleman actions into a review copy. Run with tools/blender.ps1.

The original ready action supplies the two grip transforms and the heel/toe
geometry. All distances are metres, -Y is forward, +X is anatomical left.
The exported loops stay in place. Gameplay owns travel and shot timing.
Pass an output folder and, to retarget the two actions, a Shooter Pack ZIP.
"""
from math import cos, pi, sin, tau
from pathlib import Path
import sys
from zipfile import ZipFile

import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
from infantry_action_rig import (
    Pose as EquippedPose, args, bake, bones, export_actions, idle, ready, rest, rig, role,
    rot, sample_mixamo, scene, sides, step,
)

assert role == "rifleman"

# Measurements from the bullpup model. Both gloves follow the same rigid frame.
stock = Vector((-.213675, -.27489, 1.65858))
shouldered_stock = Vector((-.248, -.2826, 1.646))
# Point on the pad's lower edge that seats on the right shoulder strap.
pad_contact = Vector((-.01155, .0055, -.06468))
carry = rot("Z", -22) @ rot("Y", 17)
muzzle = stock + carry @ Vector((.778 * 1.155, 0, 0))
socket = ready["weapon"].inverted() @ muzzle
print("Muzzle in weapon space (Godot)", tuple(socket))


class Pose(EquippedPose):
    def hold(self, origin, basis, brace=0, elbows=None):
        # Reach the support shoulder forward while keeping the firing elbow bent.
        yaw = (-57*brace, 32*brace)
        self.grips(origin, basis @ carry.transposed(), stock, yaw, 1.18 - .56*brace, elbows)


def run(i):
    phase = tau*i/len(step)
    swing = cos(phase - .27)
    load = cos(phase*2 - 1.62)
    p = Pose()
    offset = Vector((.027*sin(phase+.55), .006, -.099 - .043*load))
    p.torso(offset, -8*swing, 16 + 1.9*load, -16 + 9*swing, 3*sin(phase),
            rot("X", 7 + 1.4*sin(2*phase)) @ rot("Z", 2*swing))
    for side, sign in sides:
        index = (i + (10 if sign < 0 else 0)) % len(step)
        p.leg(side, sign, .108 + .018*sin(index*tau/20), *step[index], -5, .06)
    pivot = rest["Spine2"].translation
    grip = p.mats["Spine2"].translation + p.chest @ (stock - pivot)
    grip += Vector((.018*sin(phase), .022, .047 + .015*cos(2*phase)))
    p.hold(grip, p.chest @ rot("Z", -8 + 3*sin(phase)) @ rot("Y", 2.6*sin(phase*2)) @ carry)
    return p


def plant_feet(p, weight):
    for side, sign in sides:
        y = -.218 if sign > 0 else .231
        p.leg(side, sign, .1675+.020*weight, .0162+(y-.0162)*weight, 0, 0,
              (-6 if sign > 0 else 25)*weight, .12+.24*weight)


def aim(weight, cant=0):
    p = Pose()
    # Stagger left foot forward, turn the pelvis with the shoulders and bring
    # the right eye to the sight without burying the stock under the chin.
    p.torso(Vector((-.012, -.035, -.098))*weight,
            -20*weight, 15*weight, -30*weight, -7*weight,
            rot("Y", -31*weight) @ rot("X", -weight))
    p.orient("Head", rot("Z", -17*weight) @ rot("Y", -17*weight) @ rot("X", 11*weight))
    plant_feet(p, weight)
    origin = stock.lerp(shouldered_stock, weight)
    origin.y -= .075*sin(weight*pi)
    basis = rot("Z", -22 - 68*weight) @ rot("Y", 17*(1-weight)) @ rot("X", cant)
    p.hold(origin, basis, weight)
    return p


def retarget(frames):
    # The raised endpoint is the reference for both clips. Preserve world-space motion
    # relative to the source's first sample so neither T-pose nor hand spacing leaks in.
    stance = aim(1)
    chest = ("Hips", "Spine", "Spine1", "Spine2", "Neck", "Head")
    start = frames[0]
    scale = stance.mats["Head"].translation.z / start["Head"].translation.z
    basis = rot("Z", -90)
    # Store the pad contact in the plate bone's frame so recoil cannot slide it.
    contact = stance.mats["Spine2"].inverted() @ (shouldered_stock + basis @ pad_contact)

    def line(sample):
        return sample["LeftHand"].translation - sample["RightHand"].translation

    yield stance
    for sample in frames[1:-1]:
        def travel(n):
            return (sample[n].translation - start[n].translation) * scale

        p = Pose()
        for n in chest:
            delta = sample[n].to_3x3() @ start[n].to_3x3().transposed()
            orientation = delta @ stance.mats[n].to_3x3() @ rest[n].to_3x3().transposed()
            position = stance.mats[n].translation + travel(n) if n == "Hips" else None
            p.orient(n, orientation, position)
            if n == "Spine2":
                p.chest = orientation

        # Feet stay on the authored marks as the pelvis absorbs the impulse.
        plant_feet(p, 1)

        # Transfer wrist direction about the seated pad. Both grips follow it.
        swing = line(start).rotation_difference(line(sample)).to_matrix()
        orientation = swing @ basis
        point = p.mats["Spine2"] @ contact - orientation @ pad_contact
        elbows = {side: travel(side + "ForeArm") - travel(side + "Arm") for side, _ in sides}
        p.hold(point, orientation, 1, elbows)
        yield p
    yield stance


def bake_shooter(pack):
    # Preserve the short impulse, then fit recovery inside the Rifleman's 0.8 s cadence.
    # Offsets in 60 Hz frames. The front wrist rises relative to the rear wrist around sample 8.
    fire_times = [0, 6.5] + [8 + 62*i/13 for i in range(14)]
    aim_times = [186*i/74 for i in range(75)]
    with ZipFile(pack) as archive:
        shot = sample_mixamo(archive, "firing rifle.fbx", fire_times)
        breathing = sample_mixamo(archive, "rifle aiming idle.fbx", aim_times)
    bake("Fire_rifleman", retarget(shot))
    bake("Aim_rifleman_loop", retarget(breathing))


idle.use_fake_user = True
bake("Run_rifleman_loop", (run(i) for i in range(21)))
# Cant the receiver past the right sleeve, then level it at the shoulder.
bake("Raise_rifleman", [aim(0), aim(.31, 25), aim(.81, 18), aim(1)])
if len(args) > 1:
    bake_shooter(Path(args[1]))
else:
    # The animated Blender source can be exported again without the download.
    assert {"Aim_rifleman_loop", "Fire_rifleman"} <= set(bpy.data.actions.keys()), "Supply the Shooter Pack ZIP"

# A source baked against an older stance needs the ZIP once to refit the clips.
for clip, frame in [("Raise_rifleman", 3), ("Fire_rifleman", 0), ("Aim_rifleman_loop", 0)]:
    rig.animation_data.action = bpy.data.actions[clip]
    scene.frame_set(frame)
    tip = bones["weapon"].matrix @ socket
    if clip == "Raise_rifleman":
        raised_tip = tip
    elif (tip - raised_tip).length > .001:
        raise ValueError(f"{clip} no longer matches the raise. Supply the Shooter Pack ZIP to retarget.")
export_actions()
