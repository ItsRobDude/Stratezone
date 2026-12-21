"""Bake the commander's one-handed pistol or the Grunt's cable-fed tool on a review copy."""
from math import cos, pi, sin, tau
from pathlib import Path
import sys

from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
from infantry_action_rig import Pose, bake, export_actions, idle, ready, rest, role, rot, sides, step

assert role in {"commander", "grunt"}
commander = role == "commander"
# The ready mesh supplies the bore axis and forward cap. The tool is angled
# across the body and the pistol points down and out to the right.
carry = rot("Z", -113 if commander else -70) @ rot("Y", 47 if commander else 46.6)
cap = Vector((-.48257, -.49673, .99054) if commander else (-.09524, -.68195, .90225))
print("Tip in weapon space", role, tuple(ready["weapon"].inverted() @ cap))


def arm(p, side, target, pole, yaw, delta=None):
    p.orient(side+"Shoulder", p.chest @ rot("Z", yaw))
    hand, lower, upper = side+"Hand", side+"ForeArm", side+"Arm"
    p.ik(upper, lower, hand, target, Vector(pole))
    # The free hand follows the forearm. The welder's other hand guides the cable.
    if delta is None:
        delta = p.mats[lower].to_3x3() @ ready[lower].to_3x3().transposed()
    p.orient(hand, delta @ ready[hand].to_3x3() @ rest[hand].to_3x3().transposed())
    sleeve = p.mats[upper].to_3x3() @ rest[upper].to_3x3().transposed()
    plate = p.chest.to_quaternion().slerp(sleeve.to_quaternion(), .46)
    p.orient("pauldron."+side[0], plate.to_matrix())


def right(p, point, yaw, pitch, shoulder, spread):
    delta = rot("Z", yaw) @ rot("Y", pitch) @ carry.transposed()
    arm(p, "Right", point, (-spread, -.1, -1.4), shoulder, delta)


def cable(p, point, lift):
    arm(p, "Left", point, (1.25, -.1, -1.3), -12*lift, rot("X", -15*lift))


def run(i):
    p = Pose()
    phase = tau*i/len(step)
    swing = cos(phase - .27)
    bounce = cos(phase*2 - 1.62)
    offset = Vector((.027*sin(phase+.55), .003, -.113 - .041*bounce))
    if commander:
        p.torso(offset, -8*swing, 13 + 2*bounce, 12*swing, 3*sin(phase),
                rot("X", 6 + 2*bounce) @ rot("Z", 2*swing))
        # The right arm leads as the left boot lands. Swing the free arm further.
        chest = p.mats["Spine2"].translation
        right(p, chest + Vector((-.312, -.242-.113*swing, -.143+.082*swing)),
              -95+5*swing, 39-16*swing, 8, .82)
        # Keep the elbow behind the wrist (+Y). A forward pole crosses the
        # shoulder-to-wrist axis during this swing and flips the forearm.
        arm(p, "Left", chest + Vector((.35, -.13+.225*swing, -.127-.079*swing)),
            (.52, 1.35, -1.4), -7)
    else:
        p.torso(offset, -7*swing, 18 + 2*bounce, -8 + 6*swing, 3*sin(phase),
                rot("X", 10 + 2*bounce))
        chest = p.mats["Spine2"].translation
        right(p, chest + Vector((-.249, -.259-.04*swing, -.207+.014*bounce)),
              -69+5*swing, 28+4*bounce, 8, 1.14)
        cable(p, chest + Vector((.232, -.264+.041*swing, -.218-.013*bounce)), .45)
    for side, sign in sides:
        j = (i + (10 if sign < 0 else 0)) % len(step)
        y, lift, pitch = step[j]
        width = .128 if commander else .146
        p.leg(side, sign, width+.012*sin(j*tau/20), y*(.94 if commander else .91),
              lift*(.94 if commander else .85), pitch, -6, .17)
    return p


def brace(p, t):
    for side, sign in sides:
        foot = ready[side+"Foot"].translation
        x = .19 if commander else .216
        y = sign*(.18 if commander else -.157)
        yaw = (21 if sign > 0 else -4) if commander else (0 if sign > 0 else 14)
        p.leg(side, sign, abs(foot.x)*(1-t)+x*t, foot.y*(1-t)+y*t,
              0, 0, yaw*t, .15+.12*t)


def pistol(t=1, kick=0, absorb=0, breath=0):
    p = Pose()
    if t == 0:
        p.mats = ready.copy()
        return p
    # Right shoulder forward. Keep the elbow soft and let the wrist break first.
    offset = Vector((.005, -.028+.024*absorb, -.074-.01*absorb+.004*breath))
    p.torso((ready["Hips"].translation-rest["Hips"].translation).lerp(offset, t),
            16*t, (10-2.5*absorb)*t, (26-3*absorb)*t, -3*t,
            rot("Y", -9*t) @ rot("X", 8*t))
    brace(p, t)
    point = ready["RightHand"].translation.lerp(
        Vector((-.113, -.776+.039*kick+.05*absorb, 1.712+.018*kick+.008*breath)), t)
    point.y -= .069*sin(t*pi)
    right(p, point, -113+23*t, 47*(1-t)-13*kick+.65*breath, 16*t, .82-.31*t)
    free = ready["LeftHand"].translation.lerp(Vector((.259, -.23, 1.29)), t)
    arm(p, "Left", free, (1, .55, -1.25), -9*t)
    return p


def work(i):
    # One second per pass. The torso leads by a frame, the right hand sweeps
    # the tip across the seam, and the other hand feeds slack into the cable.
    p = Pose()
    phase = tau*i/24
    reach = sin(phase)
    lead = sin(phase + tau/24)
    lift = cos(phase)
    p.torso(Vector((-.017+.03*lead, -.068-.016*lead, -.13+.031*lift)),
            7+4*lead, 22+3*lead, 15+7*lead, -5+3*lift, rot("X", 21-7*lift))
    brace(p, 1)
    point = Vector((-.117+.147*reach, -.662-.032*reach, 1.282+.159*lift))
    right(p, point, -83+6*reach, 13-11*lift, 14, .71)
    cable(p, Vector((.263+.037*reach, -.398-.032*reach, 1.246+.062*lift)), 1)
    return p


idle.use_fake_user = True
bake(f"Run_{role}_loop", (run(i) for i in range(21)))
if commander:
    bake("Raise_commander", (pistol(t) for t in (0, .26, .78, 1)))
    bake("Aim_commander_loop", (pistol(breath=sin(tau*i/60)) for i in range(61)))
    recoil = [(0, 0), (.85, .04), (1, .23), (.67, .62), (.26, .93), (-.03, 1),
              (-.12, .87), (-.11, .62), (-.04, .43), (.03, .25), (.04, .1), (.02, .05), (0, 0)]
    bake("Fire_commander", (pistol(kick=k, absorb=a) for k, a in recoil))
else:
    bake("Work_grunt_loop", (work(i) for i in range(25)))
export_actions()
