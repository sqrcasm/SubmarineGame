"""Procedural animation set for the rigged diver (Diver_Rig.blend). Every clip is a function of time that builds a pose
with a small FK/IK solver, keyed every frame at 30 fps, then exported with the mesh as one FBX (one take per action).

Blender armature space: Z up, the diver faces -Y, the diver's left is +X. Rest pose = T-pose.
rot(bone, axis, deg) rotates a bone about an armature-space axis as seen in its rest frame (FK semantics: the axis moves
with the parent), so motions read like "lower the left arm about Y", "bend the spine forward about X".

Run: blender -b Art/BlenderSource/Diver_Rig.blend -P anim_diver.py
Output: Assets/Art/Characters/Diver/SK_Diver.fbx (+ stride speeds in SK_Diver_clips.json), Art/BlenderSource/Diver.blend
"""
import json
import math
import os
import sys

import bpy
from mathutils import Matrix, Quaternion, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blib  # noqa: E402

FPS = 30
ARM = bpy.data.objects["Diver"]
MESH = bpy.data.objects["SK_Diver"]
OUT_DIR = os.path.join(blib.ROOT, "Assets", "Art", "Characters", "Diver")

REST = {}
ORDER = []
for b in ARM.data.bones:
    REST[b.name] = (b.head_local.copy(), b.matrix_local.to_3x3().normalized(), b.length, b.parent.name if b.parent else None)
    ORDER.append(b.name)

X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))


def clamp(v, a, b):
    return a if v < a else (b if v > b else v)


def smooth(t):
    t = clamp(t, 0.0, 1.0)
    return t * t * (3 - 2 * t)


def rot(bone, axis, deg):
    R = REST[bone][1].to_quaternion()
    return R.inverted() @ Quaternion(Vector(axis), math.radians(deg)) @ R


def Q(axis, deg):
    return Quaternion(Vector(axis), math.radians(deg))


class Pose:
    def __init__(self):
        self.local = {n: Quaternion() for n in ORDER}
        self.hips = Vector((0, 0, 0))   # armature-space offset of the hips

    def add(self, bone, q):
        self.local[bone] = q @ self.local[bone]   # q expressed in local space, applied after existing local rotation

    def fk(self):
        W, P = {}, {}
        for n in ORDER:
            head, R, L, par = REST[n]
            lm = self.local[n].to_matrix()
            if par is None:
                W[n] = R @ lm
                P[n] = head + self.hips
            else:
                hp, Rp, _, _ = REST[par]
                W[n] = W[par] @ (Rp.transposed() @ R) @ lm
                P[n] = P[par] + W[par] @ (Rp.transposed() @ (head - hp))
        return W, P

    def set_world(self, bone, W_target, W):
        """Set the local rotation so the bone's armature-space orientation becomes W_target (3x3), given parent pose W."""
        head, R, L, par = REST[bone]
        parent_w = W[par] @ (REST[par][1].transposed() @ R) if par else R
        self.local[bone] = (parent_w.transposed() @ W_target).to_quaternion()


def aim_frame(y_dir, z_hint):
    y = y_dir.normalized()
    z = (z_hint - y * z_hint.dot(y))
    if z.length < 1e-6:
        z = Vector((0, -1, 0)) - y * (-y.y)
    z.normalize()
    x = y.cross(z)
    return Matrix((x, y, z)).transposed()


def two_bone(root, target, l1, l2, pole):
    d = target - root
    dist = clamp(d.length, 1e-4, (l1 + l2) * 0.998)
    dn = d.normalized()
    cos_a = clamp((l1 * l1 + dist * dist - l2 * l2) / (2 * l1 * dist), -1.0, 1.0)
    a = math.acos(cos_a)
    pd = pole - dn * pole.dot(dn)
    pd = pd.normalized() if pd.length > 1e-6 else Vector((0, -1, 0))
    mid = root + dn * (l1 * math.cos(a)) + pd * (l1 * math.sin(a))
    end = root + dn * dist
    return mid, end, pd


# rest foot geometry (armature space) per side
def foot_points(pre):
    ankle = REST[pre + "Foot"][0].copy()
    ball = REST[pre + "ToeBase"][0].copy()
    heel = Vector((ankle.x, ankle.y + 0.11, 0.0))
    ball_g = Vector((ball.x, ball.y, 0.0))
    return ankle, heel, ball_g


FOOT = {pre: foot_points(pre) for pre in ("Left", "Right")}
LEG = {pre: (REST[pre + "UpLeg"][2], REST[pre + "Leg"][2]) for pre in ("Left", "Right")}
ARMLEN = {pre: (REST[pre + "Arm"][2], REST[pre + "ForeArm"][2]) for pre in ("Left", "Right")}


def solve_leg(pose, pre, ground_offset, pitch, lift=0.0, yaw=0.0, toe_flat=True, pole_bias=Vector((0, 0, 0))):
    """Place a foot: ground_offset = armature-space displacement of the foot from its rest spot, pitch > 0 lifts the heel
    (pivot at the ball), pitch < 0 lifts the toes (pivot at the heel)."""
    ankle0, heel0, ball0 = FOOT[pre]
    pivot0 = ball0 if pitch > 0 else heel0
    Rp = Matrix.Rotation(math.radians(pitch), 3, "X")
    Ry = Matrix.Rotation(math.radians(yaw), 3, "Z")
    ankle = pivot0 + Rp @ (ankle0 - pivot0)
    ankle = Ry @ ankle
    ankle = ankle + ground_offset + Vector((0, 0, lift))
    W, P = pose.fk()
    hip = P[pre + "UpLeg"]
    l1, l2 = LEG[pre]
    pole = (Ry @ Vector((0, -1, 0.15))) + pole_bias
    knee, end, pd = two_bone(hip, ankle, l1, l2, pole)
    pose.set_world(pre + "UpLeg", aim_frame(knee - hip, pd), W)
    W, P = pose.fk()
    pose.set_world(pre + "Leg", aim_frame(end - knee, pd), W)
    W, P = pose.fk()
    pose.set_world(pre + "Foot", (Ry @ Rp) @ REST[pre + "Foot"][1], W)
    if toe_flat and pitch > 0:
        pose.local[pre + "ToeBase"] = rot(pre + "ToeBase", X, -pitch)
    return ankle


def solve_arm(pose, pre, wrist_target, pole, hand_q=None):
    W, P = pose.fk()
    sh = P[pre + "Arm"]
    l1, l2 = ARMLEN[pre]
    elbow, end, pd = two_bone(sh, wrist_target, l1, l2, pole)
    pose.set_world(pre + "Arm", aim_frame(elbow - sh, -pd), W)
    W, P = pose.fk()
    pose.set_world(pre + "ForeArm", aim_frame(end - elbow, -pd), W)
    if hand_q is not None:
        pose.local[pre + "Hand"] = hand_q


def arms_down(pose, lower=72.0, forward=6.0, elbow=12.0, swing_l=0.0, swing_r=0.0, spread=0.0):
    """Hanging arms: lower from T-pose, a touch forward, slight elbow bend; swing_* > 0 swings forward (degrees)."""
    pose.local["LeftArm"] = rot("LeftArm", X, -(forward + swing_l)) @ rot("LeftArm", Y, lower - spread)
    pose.local["RightArm"] = rot("RightArm", X, -(forward + swing_r)) @ rot("RightArm", Y, -(lower - spread))
    pose.local["LeftForeArm"] = rot("LeftForeArm", Z, -elbow)
    pose.local["RightForeArm"] = rot("RightForeArm", Z, elbow)


# ----------------------------------------------------------------------------------------------------------------------
# Locomotion: heavy-boot gait with planted feet
# ----------------------------------------------------------------------------------------------------------------------

def gait(t, T, step, stance, lift, bob, sway, lean, arm_swing, elbow, direction=(0.0, -1.0), run=False):
    """direction is the travel direction in armature XY (forward = (0,-1)). The feet travel opposite during stance."""
    pose = Pose()
    dx, dy = direction
    dvec = Vector((dx, dy, 0)).normalized()
    side = abs(dx) > 0.5
    phase = (t / T) % 1.0
    # pelvis
    hips_down = 0.06 if not run else 0.11
    b = -bob * math.cos(4 * math.pi * (phase - 0.12)) if not run else -bob * math.cos(4 * math.pi * (phase - 0.2))
    swayx = sway * math.sin(2 * math.pi * phase) * (0.4 if side else 1.0)
    pose.hips = Vector((swayx, 0, -hips_down + b))
    yaw = (0 if side else 7.0 if not run else 10.0) * math.cos(2 * math.pi * phase)   # pelvis leads with the contact leg
    roll = 3.0 * math.sin(2 * math.pi * phase + math.pi / 2)
    pose.local["Hips"] = rot("Hips", Z, yaw * (1 if dy <= 0 else -1)) @ rot("Hips", Y, roll) @ rot("Hips", X, lean * 0.3)
    pose.local["Spine"] = rot("Spine", X, lean * 0.4) @ rot("Spine", Z, -yaw * 0.5)
    pose.local["Spine1"] = rot("Spine1", X, lean * 0.3) @ rot("Spine1", Z, -yaw * 0.4)
    pose.local["Spine2"] = rot("Spine2", Z, -yaw * 0.3) @ rot("Spine2", Y, -roll * 0.5)
    pose.local["Neck"] = rot("Neck", X, -lean * 0.6)
    pose.local["Head"] = rot("Head", X, -lean * 0.3) @ rot("Head", Z, yaw * 0.2)
    # feet
    for pre, off in (("Left", 0.0), ("Right", 0.5)):
        ph = (phase + off) % 1.0
        if ph < stance:                              # planted, sliding back relative to the body
            u = ph / stance
            along = step * (0.5 - u)
            h = 0.0
            if u < 0.12:
                pitch = -14.0 * (1 - u / 0.12) * (0.5 if run else 1.0)    # heel strike, toes coming down
            elif u > 0.62:
                pitch = 38.0 * smooth((u - 0.62) / 0.38) * (1.15 if run else 1.0)   # heel rises, toe-off
            else:
                pitch = 0.0
        else:                                        # swing forward
            u = (ph - stance) / (1 - stance)
            e = 0.5 - 0.5 * math.cos(math.pi * u)
            along = step * (-0.5 + e)
            h = lift * math.sin(math.pi * u) ** 1.2
            pitch = 30.0 * (1 - smooth(u / 0.35)) - 12.0 * smooth((u - 0.6) / 0.4)
        lateral = 0.0
        if side:     # side-steps never cross: each foot works its own outside lane
            lateral = (0.06 if pre == "Left" else -0.06) * (1 if dx > 0 else -1) * 0
        offset = dvec * along + Vector((lateral, 0, 0))
        if side:
            pitch *= 0.35
        solve_leg(pose, pre, offset, pitch, lift=h)
    # arms swing opposite the legs (forward when the opposite foot is forward)
    swing = -arm_swing * math.cos(2 * math.pi * phase) * (0.35 if side else 1.0) * (1 if dy <= 0 else -1)   # left arm back when left foot leads
    arms_down(pose, lower=70.0 if not run else 66.0, forward=8.0 if not run else 14.0, elbow=elbow,
              swing_l=swing, swing_r=-swing)
    if run:
        pose.add("LeftForeArm", rot("LeftForeArm", Z, -abs(swing) * 0.4))
        pose.add("RightForeArm", rot("RightForeArm", Z, abs(swing) * 0.4))
    return pose


WALK = dict(T=1.1, step=0.66, stance=0.62, lift=0.11, bob=0.022, sway=0.03, lean=4.0, arm_swing=20.0, elbow=16.0)
RUN = dict(T=0.72, step=1.05, stance=0.4, lift=0.2, bob=0.04, sway=0.015, lean=12.0, arm_swing=34.0, elbow=70.0, run=True)
SIDE = dict(T=1.0, step=0.42, stance=0.6, lift=0.09, bob=0.015, sway=0.0, lean=2.0, arm_swing=8.0, elbow=14.0)


def clip_walk(direction, params):
    T = params["T"]
    return T, lambda t: gait(t, direction=direction, **params)


# ----------------------------------------------------------------------------------------------------------------------
# Other clips
# ----------------------------------------------------------------------------------------------------------------------

def standing(pose, hips=Vector((0, 0, -0.02))):
    pose.hips = hips
    for pre in ("Left", "Right"):
        solve_leg(pose, pre, Vector((0, 0, 0)), 0.0)


def idle(t):
    T = 4.0
    w = 2 * math.pi * t / T
    p = Pose()
    p.local["Spine1"] = rot("Spine1", X, 1.2 * math.sin(w))
    p.local["Spine2"] = rot("Spine2", X, -0.8 * math.sin(w)) @ rot("Spine2", Z, 1.5 * math.sin(w * 0.5 * 2))
    p.local["Head"] = rot("Head", Z, 4.0 * math.sin(w + 1.0)) @ rot("Head", X, 1.5 * math.sin(2 * w))
    standing(p, Vector((0.01 * math.sin(w), 0, -0.025 + 0.006 * math.sin(2 * w))))
    arms_down(p, lower=71 + 1.5 * math.sin(w), forward=6, elbow=14 + 2 * math.sin(w + 0.5))
    return p


def jump_start(t):
    T = 0.3
    u = t / T
    crouch = math.sin(math.pi * min(1.0, u * 1.4)) * 0.13 if u < 0.7 else 0.0
    p = Pose()
    p.local["Spine"] = rot("Spine", X, 14 * (1 - u))
    standing(p, Vector((0, 0, -0.03 - crouch + 0.05 * smooth((u - 0.6) / 0.4))))
    if u > 0.6:   # toes push off
        for pre in ("Left", "Right"):
            solve_leg(p, pre, Vector((0, 0, 0)), 30 * smooth((u - 0.6) / 0.4))
    arms_down(p, lower=70 - 25 * smooth(u), forward=10 + 25 * smooth(u), elbow=30)
    return p


def fall(t):
    T = 0.8
    w = 2 * math.pi * t / T
    p = Pose()
    p.hips = Vector((0, 0, 0.0))
    p.local["Spine"] = rot("Spine", X, 6)
    for pre, k in (("Left", 0.0), ("Right", 1.0)):
        knee = 25 + 10 * k + 4 * math.sin(w + k)
        p.local[pre + "UpLeg"] = rot(pre + "UpLeg", X, -(18 + 12 * k) - 3 * math.sin(w + k))
        p.local[pre + "Leg"] = rot(pre + "Leg", X, knee)
        p.local[pre + "Foot"] = rot(pre + "Foot", X, -10)
    arms_down(p, lower=45 + 4 * math.sin(w), forward=18, elbow=35, spread=0, swing_l=4 * math.sin(w), swing_r=-4 * math.sin(w))
    return p


def land(t):
    T = 0.45
    u = t / T
    k = math.sin(math.pi * min(1.0, u * 1.2)) * (1 - 0.3 * u)
    p = Pose()
    p.local["Spine"] = rot("Spine", X, 18 * k)
    p.local["Neck"] = rot("Neck", X, -8 * k)
    standing(p, Vector((0, 0, -0.03 - 0.17 * k)))
    arms_down(p, lower=70 - 20 * k, forward=10 + 25 * k, elbow=20 + 30 * k)
    return p


def interact(t):
    T = 1.0
    u = t / T
    reach = smooth(u / 0.35) * (1 - smooth((u - 0.7) / 0.3))
    press = math.sin(math.pi * clamp((u - 0.38) / 0.24, 0, 1)) * reach
    p = Pose()
    p.local["Spine"] = rot("Spine", X, 5 * reach)
    p.local["Spine1"] = rot("Spine1", Z, -6 * reach)
    p.local["Head"] = rot("Head", X, 6 * reach)
    standing(p)
    arms_down(p, lower=71, forward=6, elbow=14)
    if reach > 0.001:
        W, P = p.fk()
        rest_wrist = P["RightHand"]
        target = Vector((-0.12, -0.55 - 0.06 * press, 1.32))
        wrist = rest_wrist.lerp(target, reach)
        solve_arm(p, "Right", wrist, Vector((-0.4, 0.6, -1.0)))
    return p


def pickup(t):
    T = 1.4
    u = t / T
    down = smooth(u / 0.45) * (1 - smooth((u - 0.65) / 0.35))
    p = Pose()
    p.hips = Vector((0, 0.08 * down, -0.02 - 0.42 * down))
    p.local["Spine"] = rot("Spine", X, 28 * down)
    p.local["Spine1"] = rot("Spine1", X, 16 * down)
    p.local["Neck"] = rot("Neck", X, -12 * down)
    for pre in ("Left", "Right"):
        solve_leg(p, pre, Vector((0, 0, 0)), 0.0, pole_bias=Vector((0, -0.4, 0)))
    arms_down(p, lower=71, forward=6, elbow=14)
    if down > 0.001:
        W, P = p.fk()
        for pre, sx in (("Left", 1), ("Right", -1)):
            target = Vector((sx * 0.18, -0.5, 0.22))
            wrist = P[pre + "Hand"].lerp(target, down)
            solve_arm(p, pre, wrist, Vector((sx * 0.6, 0.4, -0.2)))
    return p


def flinch(t):
    T = 0.9
    u = t / T
    k = smooth(u / 0.15) * (1 - smooth((u - 0.45) / 0.55))
    p = Pose()
    p.local["Spine"] = rot("Spine", X, -7 * k)
    p.local["Spine1"] = rot("Spine1", X, -5 * k) @ rot("Spine1", Z, 8 * k)
    p.local["Head"] = rot("Head", Z, 22 * k) @ rot("Head", X, 10 * k)
    standing(p, Vector((0, 0.05 * k, -0.03 - 0.05 * k)))
    arms_down(p, lower=71, forward=6, elbow=14)
    if k > 0.001:
        W, P = p.fk()
        for pre, sx in (("Left", 1), ("Right", -1)):
            target = Vector((sx * 0.14, -0.38, 1.62))
            wrist = P[pre + "Hand"].lerp(target, k)
            solve_arm(p, pre, wrist, Vector((sx * 1.0, 0.3, -0.6)))
    return p


def death(t):
    T = 2.4
    u = t / T
    p = Pose()
    buckle = smooth(u / 0.35)
    fall_ = smooth((u - 0.25) / 0.55)
    # knees give, then the body tips backward onto the ground (CharacterController stays upright; this is visual)
    p.hips = Vector((0, 0.35 * fall_, -0.25 * buckle - 0.5 * fall_))
    p.local["Hips"] = rot("Hips", X, -82 * fall_)
    p.local["Spine"] = rot("Spine", X, 12 * buckle - 10 * fall_)
    p.local["Head"] = rot("Head", Z, 25 * fall_) @ rot("Head", X, -10 * fall_)
    for pre, k in (("Left", 1.0), ("Right", 0.8)):
        p.local[pre + "UpLeg"] = rot(pre + "UpLeg", X, -(40 * buckle * (1 - fall_) + 25 * fall_ * k))
        p.local[pre + "Leg"] = rot(pre + "Leg", X, 70 * buckle * (1 - fall_) + 35 * fall_ * k)
    arms_down(p, lower=71 - 50 * fall_, forward=6 + 20 * buckle * (1 - fall_), elbow=20 + 15 * fall_, spread=0)
    return p


def downed(t):
    T = 3.0
    w = 2 * math.pi * t / T
    p = death(2.4)
    p.local["Spine1"] = rot("Spine1", X, 2.5 * math.sin(w))
    p.local["Spine2"] = rot("Spine2", X, -1.5 * math.sin(w))
    p.add("LeftForeArm", rot("LeftForeArm", Z, -4 * max(0.0, math.sin(w * 2))))
    return p


def swim_idle(t):
    T = 3.0
    w = 2 * math.pi * t / T
    p = Pose()
    p.hips = Vector((0, 0, 0.03 * math.sin(w)))
    p.local["Spine"] = rot("Spine", X, 6 + 2 * math.sin(w))
    for pre, ph in (("Left", 0.0), ("Right", math.pi)):
        p.local[pre + "UpLeg"] = rot(pre + "UpLeg", X, -22 - 14 * math.sin(w + ph))
        p.local[pre + "Leg"] = rot(pre + "Leg", X, 30 + 18 * math.sin(w + ph + 0.8))
        p.local[pre + "Foot"] = rot(pre + "Foot", X, 25)
    scull = math.sin(2 * w)
    arms_down(p, lower=50, forward=20, elbow=40, spread=0)
    p.add("LeftArm", rot("LeftArm", Z, 18 * scull))
    p.add("RightArm", rot("RightArm", Z, -18 * scull))
    return p


def swim_forward(t):
    T = 1.6
    w = 2 * math.pi * t / T
    p = Pose()
    p.hips = Vector((0, 0, 0.04 * math.sin(2 * w)))
    p.local["Hips"] = rot("Hips", X, 35)
    p.local["Spine"] = rot("Spine", X, 8)
    p.local["Neck"] = rot("Neck", X, -22)
    p.local["Head"] = rot("Head", X, -14)
    for pre, ph in (("Left", 0.0), ("Right", math.pi)):
        kick = math.sin(w + ph)
        p.local[pre + "UpLeg"] = rot(pre + "UpLeg", X, -10 + 22 * kick)
        p.local[pre + "Leg"] = rot(pre + "Leg", X, 25 + 25 * max(0.0, -kick))
        p.local[pre + "Foot"] = rot(pre + "Foot", X, 35)
    stroke = 0.5 - 0.5 * math.cos(w)            # 0 = reaching forward, 1 = pulled back
    arms_down(p, lower=30 + 45 * stroke, forward=60 - 80 * stroke, elbow=15 + 50 * math.sin(math.pi * stroke), spread=0)
    return p


def sit_pilot(t):
    T = 4.0
    w = 2 * math.pi * t / T
    p = Pose()
    p.hips = Vector((0, 0.05, -0.29))
    p.local["Spine"] = rot("Spine", X, 4 + 1.0 * math.sin(w))
    p.local["Spine1"] = rot("Spine1", X, 3 + 1.0 * math.sin(w))
    p.local["Head"] = rot("Head", X, -3) @ rot("Head", Z, 3 * math.sin(w * 0.5 + 1))
    for pre, sx in (("Left", 1), ("Right", -1)):
        solve_leg(p, pre, Vector((sx * 0.03, -0.42, 0.0)), 0.0, pole_bias=Vector((0, -1.5, 1.0)))
    W, P = p.fk()
    for pre, sx in (("Left", 1), ("Right", -1)):
        knob = Vector((sx * 0.5, -0.12, 0.92))          # lever knobs beside the seat (diver-local)
        wrist = knob + Vector((-sx * 0.02, 0.05, -0.02))
        solve_arm(p, pre, wrist, Vector((sx * 0.8, 0.7, -0.6)))
    return p


CLIPS = {
    "Idle": (4.0, idle, True),
    "Walk_F": (WALK["T"], lambda t: gait(t, direction=(0.0, -1.0), **WALK), True),
    "Walk_B": (WALK["T"], lambda t: gait(t, direction=(0.0, 1.0), **WALK), True),
    "Walk_L": (SIDE["T"], lambda t: gait(t, direction=(1.0, 0.0), **SIDE), True),
    "Walk_R": (SIDE["T"], lambda t: gait(t, direction=(-1.0, 0.0), **SIDE), True),
    "Run_F": (RUN["T"], lambda t: gait(t, direction=(0.0, -1.0), **RUN), True),
    "Jump_Start": (0.3, jump_start, False),
    "Fall": (0.8, fall, True),
    "Land": (0.45, land, False),
    "Interact": (1.0, interact, False),
    "PickUp": (1.4, pickup, False),
    "Flinch": (0.9, flinch, False),
    "Death": (2.4, death, False),
    "Downed": (3.0, downed, True),
    "Swim_Idle": (3.0, swim_idle, True),
    "Swim_Forward": (1.6, swim_forward, True),
    "Sit_Pilot": (4.0, sit_pilot, True),
}


def bake(name, duration, fn):
    act = bpy.data.actions.new(name)
    act.use_fake_user = True
    ARM.animation_data_create()
    ARM.animation_data.action = act
    frames = int(round(duration * FPS))
    for pb in ARM.pose.bones:
        pb.rotation_mode = "QUATERNION"
    for f in range(frames + 1):
        t = min(f / FPS, duration - 1e-6) if f < frames else 0.0 if CLIPS[name][2] else duration
        pose = fn(t)
        for pb in ARM.pose.bones:
            q = pose.local[pb.name]
            pb.rotation_quaternion = q
            pb.keyframe_insert("rotation_quaternion", frame=f, group=pb.name)
        hips = ARM.pose.bones["Hips"]
        hips.location = REST["Hips"][1].transposed() @ pose.hips
        hips.keyframe_insert("location", frame=f, group="Hips")
    act.use_frame_range = True
    act.frame_start, act.frame_end = 0, frames
    return act


def main():
    meta = {}
    for name, (duration, fn, loop) in CLIPS.items():
        bake(name, duration, fn)
        meta[name] = {"duration": duration, "loop": loop}
    stride = lambda p: 2 * p["step"] / p["T"]
    meta["Walk_F"]["speed"] = meta["Walk_B"]["speed"] = round(stride(WALK), 3)
    meta["Walk_L"]["speed"] = meta["Walk_R"]["speed"] = round(stride(SIDE), 3)
    meta["Run_F"]["speed"] = round(stride(RUN), 3)
    ARM.animation_data.action = bpy.data.actions["Idle"]
    bpy.context.scene.render.fps = FPS
    os.makedirs(OUT_DIR, exist_ok=True)
    with open(os.path.join(OUT_DIR, "SK_Diver_clips.json"), "w") as f:
        json.dump(meta, f, indent=2)
    # export: armature + mesh, every action as its own take
    bpy.ops.object.select_all(action="DESELECT")
    ARM.select_set(True)
    MESH.select_set(True)
    bpy.context.view_layer.objects.active = ARM
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(OUT_DIR, "SK_Diver.fbx"), use_selection=True, apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
        bake_space_transform=False, object_types={"ARMATURE", "MESH"}, use_mesh_modifiers=False, mesh_smooth_type="OFF",
        add_leaf_bones=False, use_armature_deform_only=True, bake_anim=True, bake_anim_use_all_bones=True,
        bake_anim_use_nla_strips=False, bake_anim_use_all_actions=True, bake_anim_force_startend_keying=True,
        bake_anim_simplify_factor=0.0, path_mode="STRIP", axis_forward="-Z", axis_up="Y", primary_bone_axis="Y", secondary_bone_axis="X")
    blib.save_blend("Diver")
    print("ANIM_DONE", json.dumps(meta))


main()
