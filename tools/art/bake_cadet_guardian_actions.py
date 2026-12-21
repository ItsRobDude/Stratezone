"""Bake the equipped RTS Cadet or Guardian. See art/units/infantry_rts/README.md."""
from math import cos, pi, sin, tau
from pathlib import Path
import sys
from zipfile import ZipFile

import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
from infantry_action_rig import (
    Pose, args, bake, bones, export_actions, idle, mesh, ready, rest, role, rot, sample_mixamo, sides, step,
)

assert role in {"cadet", "guardian"}
cadet = role == "cadet"
wrist = ready["RightHand"].translation
rest_drop = ready["Hips"].translation - rest["Hips"].translation
# Measured longitudinal axis and center of the forward cap in each fitted weapon.
carry = rot("Z", -51 if cadet else -18) @ rot("Y", 30 if cadet else 5)
cap = Vector((.38115, .07854, .077385) if cadet else (.899745, -.077385, .128205))


def fit_cannon():
    """Clear the armored bracers while keeping the palms on the grips and wrists in the cuffs."""
    shift = Vector((0, -.061, .033))
    if not mesh.data.get("cannon_grip_fit"):
        offsets = {}
        for name, toward_cuff in [("LeftHand", .041), ("RightHand", .021), ("weapon", 0)]:
            space = rest[name] @ ready[name].inverted()
            motion = carry @ (shift + Vector((0, toward_cuff, 0)))
            offsets[mesh.vertex_groups[bones[name].name].index] = space.to_3x3() @ motion
        # The existing weighted hose follows the cannon at the socket and stays on the pack.
        for vertex in mesh.data.vertices:
            for group in vertex.groups:
                if group.group in offsets:
                    vertex.co += offsets[group.group]*group.weight
        mesh.data["cannon_grip_fit"] = True
        mesh.data.update()
    return shift


if not cadet:
    cap += fit_cannon()
tip = ready["weapon"].inverted() @ (wrist + carry @ cap)
print("Barrel tip", role, tuple(tip))


def grip(p, point, basis, yaw, spread):
    p.grips(point, basis @ carry.transposed(), wrist, yaw, spread)


def travel(frame, key):
    return frame[key].translation


def cadet_run(frames):
    # Align the pack's left landing with step zero. Transfer sway, vertical
    # compression, torso counter-turn and the two-hand carry. Replace root
    # travel with in-place feet so steering and speed remain simulation driven.
    samples = frames[:-1]
    count = len(samples)

    def average(key):
        return sum((travel(f, key) for f in samples), Vector()) / count

    hips = average("Hips")
    scale = rest["Hips"].translation.z / hips.z
    center = (average("LeftHand") + average("RightHand")) / 2 - hips
    for i in range(count + 1):
        f = samples[(i + 6) % count]
        root = travel(f, "Hips")
        sway = (root - hips) * scale
        across = travel(f, "LeftArm") - travel(f, "RightArm")
        hands = (travel(f, "LeftHand") + travel(f, "RightHand")) / 2
        drift = (hands - root - center) * scale
        p = Pose()
        phase = tau*i/count
        p.torso(Vector((sway.x, .004, -.107 + sway.z)), -7*cos(phase),
                13 + drift.z*60, -11 + across.y*60, 2*sin(phase),
                rot("X", 7 - drift.z*35) @ rot("Z", across.y*22))
        running_feet(p, i)
        point = p.mats["Spine2"].translation + Vector((-.115, -.35, -.025)) + drift*.70
        basis = rot("Z", -67 + drift.x*68) @ rot("Y", 15 - drift.z*62)
        grip(p, point, basis, (-17, 6), 1.04)
        yield p


def running_feet(p, i):
    # Two alternating contacts per cycle. Scale fore/aft motion with the
    # distance used to sample this clip in the mission layer.
    for side, sign in sides:
        j = (i + (10 if sign < 0 else 0)) % len(step)
        y, lift, pitch = step[j]
        if cadet:
            p.leg(side, sign, .105 + .014*sin(j*tau/20), y*.95, lift, pitch, -6, .07)
        else:
            p.leg(side, sign, .162 + .012*sin(j*tau/20), y*.88, lift*.78, pitch*.86, -7, .26)


def guardian_run(i):
    phase = tau*i/len(step)
    swing = cos(phase - .27)
    load = cos(phase*2 - 1.62)
    p = Pose()
    p.torso(Vector((.037*sin(phase+.55), 0, -.137 - .034*load)),
            -8*swing, 14 + 2*load, -16 + 7*swing, 3*sin(phase),
            rot("X", 6 + 2*load) @ rot("Z", 2*swing))
    running_feet(p, i)
    # Keep the cannon clear of the advancing thigh and the feed on the pack side.
    point = p.mats["Spine2"].translation + Vector((-.196+.019*swing, -.336, -.287+.021*load))
    basis = rot("Z", -39 + 5*swing) @ rot("Y", 8 + 2.5*sin(2*phase))
    grip(p, point, basis, (-19, 12), .11)
    return p


def plant(p, t):
    for side, sign in sides:
        foot = ready[side+"Foot"].translation
        x = .185 if cadet else .275
        y = (-.185 if sign > 0 else .198) if cadet else (-.27 if sign > 0 else .25)
        yaw = (-5 if sign > 0 else 18) if cadet else (-8 if sign > 0 else 27)
        p.leg(side, sign, abs(foot.x)*(1-t) + x*t, foot.y*(1-t) + y*t,
              0, 0, yaw*t, .14 + (.11 if cadet else .29)*t)


def pose(t=1, kick=0, absorb=0, breath=0):
    # The Cadet extends both arms at eye level. The Guardian opens the
    # support shoulder and braces the cannon low against his right side.
    p = Pose()
    if cadet:
        offset = Vector((-.008, -.027 + .026*absorb, -.082 - .009*absorb + .004*breath))
        p.torso(rest_drop.lerp(offset, t), -12*t, (12 - 3*absorb)*t,
                (-18 + 2*absorb)*t, -3*t, rot("Y", -9*t) @ rot("X", 9*t))
        target = Vector((-.173, -.588 + .045*kick + .024*absorb,
                         1.693 + .015*kick + .006*breath))
        yaw, pitch = -51-39*t, 30*(1-t) - 9*kick + .6*breath
        clavicles, spread = (-42*t, 13*t), 1.18-.55*t
    else:
        offset = Vector((-.009, -.044 + .047*absorb, -.164 - .019*absorb + .005*breath))
        p.torso(rest_drop.lerp(offset, t), (-27 + 3*absorb)*t, (13 - 5*absorb)*t,
                (-43 + 4*absorb)*t, -3*t, rot("X", 7*t) @ rot("Z", -4*t))
        target = Vector((-.344, -.136 + .043*kick + .022*absorb,
                         1.09 + .012*kick + .007*breath))
        yaw, pitch = -18-72*t, 5*(1-t) - 3.4*kick + .38*breath
        clavicles, spread = (-53*t, -4*t), .33
    plant(p, t)
    point = wrist.lerp(target, t)
    point.y -= (.04 if cadet else .07)*sin(t*pi)
    grip(p, point, rot("Z", yaw) @ rot("Y", pitch), clavicles, spread)
    return p


def action(name, poses, loop=False):
    bake(f"{name}_{role}" + ("_loop" if loop else ""), poses)


idle.use_fake_user = True
if cadet and len(args) > 1:
    with ZipFile(args[1]) as pack:
        running = sample_mixamo(pack, "pistol run.fbx", [i*1.5 for i in range(21)])
        breathing = sample_mixamo(pack, "pistol idle.fbx", [i*2.5 for i in range(33)])
    action("Run", cadet_run(running), True)
    heights = [travel(f, "RightHand").z - travel(f, "Hips").z for f in breathing]
    amplitude = max(abs(h-heights[0]) for h in heights)
    wave = [(h-heights[0])/amplitude for h in heights[:-1]] + [0]
    action("Aim", (pose(breath=b) for b in wave), True)
elif cadet:
    assert {"Run_cadet_loop", "Aim_cadet_loop"} <= set(bpy.data.actions.keys()), "Supply pistol pack"
else:
    action("Run", (guardian_run(i) for i in range(21)), True)
    action("Aim", (pose(breath=sin(tau*i/66)) for i in range(67)), True)

# Direct the wrist impulse first, then let the torso catch the weight.
raise_keys = [0, .32, .8, 1] if cadet else [0, .17, .53, .86, 1]
recoil = ([(0, 0), (.77, .03), (1, .25), (.61, .66), (.18, .95), (-.08, 1),
           (-.15, .84), (-.09, .62), (0, .40), (.05, .24), (.04, .12), (.02, .04), (0, 0)]
          if cadet else
          [(0, 0), (.52, .04), (1, .19), (.92, .44), (.71, .73), (.42, .96),
           (.14, 1), (-.03, .91), (-.08, .78), (-.06, .63), (-.03, .47), (0, .31),
           (.02, .19), (.02, .10), (.01, .04), (0, .01), (0, 0)])
action("Raise", (pose(t) for t in raise_keys))
action("Fire", (pose(kick=k, absorb=a) for k, a in recoil))
export_actions()
