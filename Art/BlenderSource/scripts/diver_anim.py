"""Animation set for the HD diver (playtest pass B2), on the Quaternius UAL skeleton.

Every runtime clip is written as a fresh action, sampled at 30 fps from one of three sources:
  1. UAL clips (CC0), restyled for a man in a canvas suit and lead boots: arms abducted to clear the corselet and belt
     weights, a wider stance with flat soles, a slight forward lean and damped arm swing; retimed to the game speeds.
  2. Derived clips: the backward walk is the restyled walk reversed (planted feet stay planted under time reversal).
  3. Generated clips (analytic two-bone leg IK with exact foot locks): the side steps, the heavy trot and the stepping
     turns, which the free UAL tier doesn't have. Stance feet move at exactly the clip speed, so authored slide is zero.

Space: Blender armature space (Z up, the character faces -Y, its left is +X). Clip speeds are reported in Unity space
(x right, z forward).
"""
import math

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

FPS = 60          # 60 Hz keys: between 30 Hz keys the interpolated joint rotations let planted feet drift (B2 loop 4)
FWD = Vector((0.0, -1.0, 0.0))      # character forward (Blender)
LEFT = Vector((1.0, 0.0, 0.0))       # character left (Blender)
UP = Vector((0.0, 0.0, 1.0))


def log(*a):
    print("[ANIM]", *a, flush=True)


# ----------------------------------------------------------------------------------------------------------------------
# Rig: forward kinematics in armature space, matching Blender's pose evaluation
# ----------------------------------------------------------------------------------------------------------------------

class Rig:
    def __init__(self, arm):
        self.arm = arm
        bones = list(arm.data.bones)
        depth = {}

        def d(b):
            if b.name not in depth:
                depth[b.name] = 0 if b.parent is None else d(b.parent) + 1
            return depth[b.name]

        self.order = [b.name for b in sorted(bones, key=d)]
        self.parent = {b.name: (b.parent.name if b.parent else None) for b in bones}
        self.rest = {b.name: b.matrix_local.copy() for b in bones}
        self.rest_rel = {}
        for b in bones:
            p = self.parent[b.name]
            self.rest_rel[b.name] = (self.rest[p].inverted() @ self.rest[b.name]) if p else self.rest[b.name].copy()
        self.children = {n: [c for c in self.order if self.parent[c] == n] for n in self.order}

    def fk(self, basis):
        pose = {}
        for n in self.order:
            p = self.parent[n]
            pose[n] = (pose[p] if p else Matrix.Identity(4)) @ self.rest_rel[n] @ basis[n]
        return pose

    def basis_of(self, name, pose_mat, pose):
        p = self.parent[name]
        parent_pose = pose[p] if p else Matrix.Identity(4)
        return (parent_pose @ self.rest_rel[name]).inverted() @ pose_mat

    def neutral(self, name, pose):
        """Pose matrix of a bone with identity basis under its (posed) parent."""
        p = self.parent[name]
        return (pose[p] if p else Matrix.Identity(4)) @ self.rest_rel[name]

    def length(self, a, b):
        return (self.rest[b].translation - self.rest[a].translation).length


def mat_from(loc, quat):
    return Matrix.Translation(loc) @ quat.to_matrix().to_4x4()


def sample(arm, rig, act, frames):
    """Local bases {bone: [Matrix]} of an action at (fractional) frames."""
    sc = bpy.context.scene
    arm.animation_data.action = act
    out = {n: [] for n in rig.order}
    for f in frames:
        fi = int(math.floor(f))
        sc.frame_set(fi, subframe=f - fi)
        for pb in arm.pose.bones:
            out[pb.name].append(pb.matrix_basis.copy())
    return out


def frame_count(duration):
    return max(1, int(round(duration * FPS)))


# ----------------------------------------------------------------------------------------------------------------------
# Writing actions
# ----------------------------------------------------------------------------------------------------------------------

LOOP_PAD = 2


def write_action(arm, rig, name, bases, loop):
    """bases: list (per frame) of {bone: Matrix}. For loops the last frame must equal the first; they are written
    with LOOP_PAD wrapped frames before and after (Unity imports only the inner range, so the curve tangents at the
    seam see real neighbours instead of one-sided ends)."""
    if loop and len(bases) > 2 * LOOP_PAD + 1:
        n = len(bases) - 1
        bases = [bases[n - LOOP_PAD + k] for k in range(LOOP_PAD)] + list(bases) + [bases[1 + k] for k in range(LOOP_PAD)]
    old = bpy.data.actions.get(name)
    if old:
        bpy.data.actions.remove(old)
    act = bpy.data.actions.new(name)
    act.use_fake_user = True
    arm.animation_data.action = act
    n = len(bases)
    animated_loc = {b for b in rig.order if any(bases[i][b].translation.length > 1e-5 for i in range(n))}
    prev = {}
    for i, fr in enumerate(bases):
        for b in rig.order:
            pb = arm.pose.bones[b]
            loc, rot, _ = fr[b].decompose()
            q = rot.normalized()
            if b in prev and prev[b].dot(q) < 0:
                q = -q
            prev[b] = q
            pb.rotation_mode = "QUATERNION"
            pb.rotation_quaternion = q
            pb.keyframe_insert("rotation_quaternion", frame=i)
            if b in animated_loc:
                pb.location = loc
                pb.keyframe_insert("location", frame=i)
    act["loop"] = bool(loop)
    act.frame_range = (0, n - 1)
    return act


# ----------------------------------------------------------------------------------------------------------------------
# Edits in armature space
# ----------------------------------------------------------------------------------------------------------------------

def rotate_about(pose_mat, pivot, axis, deg):
    r = Matrix.Rotation(math.radians(deg), 4, axis)
    return Matrix.Translation(pivot) @ r @ Matrix.Translation(-pivot) @ pose_mat


def edit_bone(rig, basis, name, fn):
    """Apply fn(pose_mat, pose) -> new pose_mat to one bone, keep its children's bases (they follow)."""
    pose = rig.fk(basis)
    new = fn(pose[name], pose)
    basis[name] = rig.basis_of(name, new, pose)


def keep_world_rotation(rig, basis, name, world_rot):
    """Re-orient a bone to a given armature-space rotation (position follows its parent)."""
    pose = rig.fk(basis)
    cur = pose[name]
    new = Matrix.Translation(cur.translation) @ world_rot.to_4x4()
    basis[name] = rig.basis_of(name, new, pose)


class Style:
    """The diver's posture on top of any clip: arm abduction (suit bulk), stance width, lean, arm-swing damping."""

    def __init__(self, abduct=9.0, stance=2.2, lean=3.0, swing=0.72, flat_feet=True, toe_clamp=True):
        self.abduct, self.stance, self.lean, self.swing, self.flat_feet = abduct, stance, lean, swing, flat_feet
        self.toe_clamp = toe_clamp


def apply_style(rig, frames, style, legs=True):
    """frames: list of basis dicts (edited in place)."""
    if style is None:
        return frames
    # Arm swing damping: pull upper and lower arm rotations toward the clip mean.
    if style.swing < 0.999:
        for b in ("upperarm_l", "upperarm_r", "lowerarm_l", "lowerarm_r"):
            qs = [f[b].to_quaternion() for f in frames]
            ref = qs[0]
            acc = np.zeros(4)
            for q in qs:
                v = np.array(q[:]) * (1 if q.dot(ref) >= 0 else -1)
                acc += v
            mean = Quaternion(acc / np.linalg.norm(acc))
            for f, q in zip(frames, qs):
                loc = f[b].translation.copy()
                if q.dot(mean) < 0:
                    q = -q
                f[b] = Matrix.Translation(loc) @ mean.slerp(q, style.swing).to_matrix().to_4x4()
    for f in frames:
        pose0 = rig.fk(f)
        feet0 = {s: pose0[f"foot_{s}"].to_quaternion() for s in ("l", "r")}
        if style.lean:
            edit_bone(rig, f, "spine_01", lambda m, p: rotate_about(m, p["spine_01"].translation.copy(), "X", style.lean))
            # Keep the gaze roughly level: the head takes back most of the lean (the helmet rides the chest anyway).
            edit_bone(rig, f, "neck_01", lambda m, p: rotate_about(m, p["neck_01"].translation.copy(), "X", -style.lean * 0.7))
        if style.abduct:
            for s, sgn in (("l", -1.0), ("r", 1.0)):
                edit_bone(rig, f, f"upperarm_{s}", lambda m, p, s=s, sgn=sgn: rotate_about(m, p[f"upperarm_{s}"].translation.copy(), "Y", sgn * style.abduct))
        if legs and style.stance:
            for s, sgn in (("l", -1.0), ("r", 1.0)):
                edit_bone(rig, f, f"thigh_{s}", lambda m, p, s=s, sgn=sgn: rotate_about(m, p[f"thigh_{s}"].translation.copy(), "Y", sgn * style.stance))
                if style.flat_feet:
                    keep_world_rotation(rig, f, f"foot_{s}", feet0[s].to_matrix())
        if legs and style.toe_clamp:
            for s in ("l", "r"):
                clamp_toe(rig, f, s)
    return frames


def clamp_toe(rig, basis, side, floor=0.0):
    """At toe-off the source clips push the toe tip through the floor: bend the toes up at the ball until the tip
    rests on the floor (the boot's front flexes with the ball weights)."""
    pose = rig.fk(basis)
    ball = pose[f"ball_{side}"]
    rest_ball = rig.rest[f"ball_{side}"]
    tip_rest = rig.rest[f"ball_leaf_{side}"].translation
    local_tip = rest_ball.inverted() @ tip_rest
    tip = ball @ local_tip
    if tip.z >= floor - 1e-4:
        return
    lat = (ball.to_3x3() @ (rest_ball.to_3x3().inverted() @ LEFT)).normalized()
    pivot = ball.translation.copy()
    lo, hi = 0.0, 80.0
    for _ in range(24):
        mid = (lo + hi) / 2
        r = Matrix.Rotation(math.radians(-mid), 4, lat)
        t = (Matrix.Translation(pivot) @ r @ Matrix.Translation(-pivot) @ ball) @ local_tip
        if t.z < floor:
            lo = mid
        else:
            hi = mid
    r = Matrix.Rotation(math.radians(-hi), 4, lat)
    new = Matrix.Translation(pivot) @ r @ Matrix.Translation(-pivot) @ ball
    basis[f"ball_{side}"] = rig.basis_of(f"ball_{side}", new, pose)


# ----------------------------------------------------------------------------------------------------------------------
# Two-bone leg IK with a consistent knee plane and flat-foot targets
# ----------------------------------------------------------------------------------------------------------------------

def swing_to(mat, target_dir):
    """Rotate a bone pose matrix (Y = bone axis) so its axis points along target_dir, minimal rotation."""
    cur = (mat.to_3x3() @ Vector((0, 1, 0))).normalized()
    q = cur.rotation_difference(target_dir.normalized())
    return q.to_matrix() @ mat.to_3x3()


def twist_to(rot3, local_axis, want):
    """Twist rot3 about its own Y so that rot3 @ local_axis aligns (perpendicular part) with want."""
    y = (rot3 @ Vector((0, 1, 0))).normalized()
    cur = rot3 @ local_axis
    cur_p = (cur - y * cur.dot(y)).normalized()
    want_p = (want - y * want.dot(y)).normalized()
    ang = math.atan2(y.dot(cur_p.cross(want_p)), cur_p.dot(want_p))
    return Matrix.Rotation(ang, 3, y) @ rot3


def leg_ik(rig, basis, side, ankle, foot_rot, knee_dir, hinge=None, soft=0.0):
    """Place the leg so the ankle (foot head) is at `ankle` with the foot oriented foot_rot (3x3, armature space).
    knee_dir: the direction the knee points (forward of the leg). hinge: optional knee hinge axis (world); when
    omitted it is knee_dir x leg axis. Either way the hinge never comes from the hip-knee-ankle triangle, which is
    undefined for a straight leg and made the knee twist jitter through every stance (B2 loop 3).
    soft: width of the soft-reach zone as a fraction of the leg length. Inside it the reach eases toward full
    extension exponentially (soft IK), so a target moving past the leg's reach bends the knee out smoothly instead of
    snapping it straight in one frame (B2 loop 8: a 20-degree knee pop at heel strike)."""
    th, ca, fo = f"thigh_{side}", f"calf_{side}", f"foot_{side}"
    L1 = rig.length(th, ca)
    L2 = rig.length(ca, fo)
    pose = rig.fk(basis)
    hip = pose[th].translation.copy()
    to = ankle - hip
    d_max = (L1 + L2) * 0.9995
    d = min(to.length, d_max)
    if soft > 0.0:
        sw = soft * (L1 + L2)
        d_soft = d_max - sw
        if to.length > d_soft:
            d = d_soft + sw * (1.0 - math.exp(-(to.length - d_soft) / sw))
    dirv = to.normalized()
    a = (L1 * L1 - L2 * L2 + d * d) / (2 * d)
    h = math.sqrt(max(0.0, L1 * L1 - a * a))
    if hinge is None or hinge.length < 1e-6:
        hinge = knee_dir.cross(dirv)
        if hinge.length < 1e-6:
            hinge = LEFT.copy()
    hinge = hinge - dirv * hinge.dot(dirv)
    if hinge.length < 1e-6:
        hinge = LEFT - dirv * LEFT.dot(dirv)
    hinge.normalize()
    pole = dirv.cross(hinge).normalized()          # in the leg plane, toward the front of the knee
    knee = hip + dirv * a + pole * h
    ankle_c = hip + dirv * d
    lat_rest_th = rig.rest[th].to_3x3().inverted() @ LEFT
    lat_rest_ca = rig.rest[ca].to_3x3().inverted() @ LEFT
    neutral_th = rig.neutral(th, pose)
    r_th = twist_to(swing_to(neutral_th, knee - hip), lat_rest_th, hinge)
    m_th = Matrix.Translation(hip) @ r_th.to_4x4()
    basis[th] = rig.basis_of(th, m_th, pose)
    pose = rig.fk(basis)
    neutral_ca = rig.neutral(ca, pose)
    r_ca = twist_to(swing_to(neutral_ca, ankle_c - knee), lat_rest_ca, hinge)
    m_ca = Matrix.Translation(pose[ca].translation) @ r_ca.to_4x4()
    basis[ca] = rig.basis_of(ca, m_ca, pose)
    pose = rig.fk(basis)
    m_fo = Matrix.Translation(pose[fo].translation) @ foot_rot.to_4x4()
    basis[fo] = rig.basis_of(fo, m_fo, pose)


# ----------------------------------------------------------------------------------------------------------------------
# Gait helpers
# ----------------------------------------------------------------------------------------------------------------------

def smooth01(x):
    x = min(1.0, max(0.0, x))
    return x * x * x * (x * (x * 6 - 15) + 10)       # minimum-jerk (quintic) ease


def foot_cycle(phase, swing_start, swing_len, lo, hi, lift):
    """Foot position relative to the hips along the travel axis for a cyclic gait.
    Stance: moves linearly from hi to lo (planted: it moves at exactly minus the body speed).
    Swing: eased in the *ground* frame (minimum jerk, zero ground velocity at lift-off and touch-down), so there is no
    velocity step at either contact edge. Returns (pos, height, swing fraction or None)."""
    p = (phase - swing_start) % 1.0
    duty = 1.0 - swing_len
    excursion = hi - lo
    if p < swing_len:
        s = p / swing_len
        ground = excursion / duty                     # the foot covers one full stride over the ground during swing
        # Rise and set down vertically: the travel over the ground happens between 12% and 85% of the swing.
        e = smooth01((s - 0.12) / 0.73)
        return lo + ground * e - ground * swing_len * s, lift * math.sin(math.pi * s) ** 1.2, s
    s = (p - swing_len) / duty
    return hi - excursion * s, 0.0, None


class Gen:
    """Generated-clip framework: a symmetric neutral stance under the hips, the idle's upper body (chest squared to
    the front), feet placed by exact IK, and an automatic, smoothed pelvis drop that keeps every target in reach."""

    def __init__(self, arm, rig, idle_basis, stance_half=0.115, toe_out=6.0):
        self.arm, self.rig = arm, rig
        self.idle = {k: v.copy() for k, v in idle_basis.items()}
        pose = rig.fk(self.idle)
        # Pelvis: the T-pose rest orientation at the idle's height (UAL's idle stands staggered and yawed).
        rest_p = rig.rest["pelvis"]
        self.pelvis_rest = Matrix.Translation(Vector((rest_p.translation.x, rest_p.translation.y, pose["pelvis"].translation.z))) @ rest_p.to_3x3().to_4x4()
        self.L = rig.length("thigh_l", "calf_l") + rig.length("calf_l", "foot_l")
        hips = {s: (self.pelvis_rest @ rig.rest_rel[f"thigh_{s}"]).translation for s in ("l", "r")}
        ank_h = rig.rest["foot_l"].translation.z
        self.ankle0 = {s: Vector((math.copysign(stance_half, hips[s].x), hips[s].y - 0.02, ank_h)) for s in ("l", "r")}
        # Flat feet facing forward with a little toe-out (the rest orientation is flat).
        self.footrot0 = {s: yaw3(toe_out if s == "l" else -toe_out) @ rig.rest[f"foot_{s}"].to_3x3() for s in ("l", "r")}
        self.ball_off = {s: rig.rest[f"ball_{s}"].translation - rig.rest[f"foot_{s}"].translation for s in ("l", "r")}
        self.ballrot0 = {s: yaw3(toe_out if s == "l" else -toe_out) @ rig.rest[f"ball_{s}"].to_3x3() for s in ("l", "r")}
        self.max_err = 0.0

    def hip(self, pelvis_off, pelvis_rot, side):
        m = Matrix.Translation(self.pelvis_rest.translation + pelvis_off) @ (pelvis_rot @ self.pelvis_rest.to_3x3()).to_4x4()
        return (m @ self.rig.rest_rel[f"thigh_{side}"]).translation

    def heel_off(self, side, ankle_flat, rot_flat, deg):
        """Lift the heel by pivoting the foot about its ball (the planted point stays put)."""
        if deg <= 0.0:
            return ankle_flat, rot_flat
        rel = rot_flat @ self.footrot0[side].inverted()
        ball = ankle_flat + rel @ self.ball_off[side]
        lat = (rel @ LEFT).normalized()
        r = Matrix.Rotation(math.radians(deg), 3, lat)
        return ball + r @ (ankle_flat - ball), r @ rot_flat

    def build(self, specs, loop):
        """specs: list of dict(off, rot, feet, twist, arms). Adds the reach drop, then poses every frame."""
        need = []
        for sp in specs:
            extra = 0.0
            for s, (ankle, rot) in sp["feet"].items():
                h = self.hip(sp["off"], sp["rot"], s)
                horiz = Vector((ankle.x - h.x, ankle.y - h.y, 0.0)).length
                reach = 0.985 * self.L
                vert = math.sqrt(max(0.0, reach * reach - horiz * horiz))
                extra = max(extra, (h.z - ankle.z) - vert)
            need.append(max(0.0, extra))
        n = len(specs) - (1 if loop else 0)

        def at(arr, q):
            return arr[q % n] if loop else arr[min(max(q, 0), len(arr) - 1)]

        # Max-filter over +-3 frames, then a 7-tap smoothing (cyclic for loops): no pops from the reach correction.
        mx = [max(at(need, i + j) for j in range(-3, 4)) for i in range(len(need))]
        w = [1, 3, 6, 7, 6, 3, 1]
        sm = [sum(wj * at(mx, i + j - 3) for j, wj in enumerate(w)) / sum(w) for i in range(len(mx))]
        if loop:
            sm[-1] = sm[0]
        frames = []
        for sp, d in zip(specs, sm):
            off = sp["off"] - Vector((0.0, 0.0, d))
            frames.append(self.frame(off, sp["rot"], sp["feet"], sp.get("twist", 0.0), sp.get("arms")))
        return frames

    def frame(self, pelvis_off, pelvis_rot, feet, spine_twist=0.0, arms=None):
        rig = self.rig
        b = {k: v.copy() for k, v in self.idle.items()}
        pose = rig.fk(b)
        new_p = Matrix.Translation(self.pelvis_rest.translation + pelvis_off) @ (pelvis_rot @ self.pelvis_rest.to_3x3()).to_4x4()
        b["pelvis"] = rig.basis_of("pelvis", new_p, pose)
        # Square the chest to the pelvis's facing (the idle's spine carries its staggered stance).
        pose = rig.fk(b)
        want = pelvis_rot @ FWD
        have = pose["spine_03"].to_3x3() @ (rig.rest["spine_03"].to_3x3().inverted() @ FWD)
        yaw = math.degrees(math.atan2(have.x * want.y - have.y * want.x, have.x * want.x + have.y * want.y))
        if abs(yaw) > 0.1:
            edit_bone(rig, b, "spine_01", lambda m, p: rotate_about(m, p["spine_01"].translation.copy(), "Z", yaw))
        if spine_twist:
            edit_bone(rig, b, "spine_01", lambda m, p: rotate_about(m, p["spine_01"].translation.copy(), "Z", spine_twist * 0.5))
            edit_bone(rig, b, "spine_03", lambda m, p: rotate_about(m, p["spine_03"].translation.copy(), "Z", spine_twist * 0.5))
        if arms:
            arms(b)
        for s, (ankle, rot) in feet.items():
            knee = (rot @ (self.footrot0[s].inverted() @ FWD)).normalized()
            leg_ik(rig, b, s, ankle, rot, knee)
            # Toes stay flat on the floor: they bend at the ball when the heel lifts.
            keep_world_rotation(rig, b, f"ball_{s}", self.flat_toes(s, rot))
        pose = rig.fk(b)
        for s, (ankle, rot) in feet.items():
            self.max_err = max(self.max_err, (pose[f"foot_{s}"].translation - ankle).length)
        return b

    def flat_toes(self, side, foot_rot):
        """Toe orientation with the foot's current yaw and no pitch."""
        f = (foot_rot @ self.footrot0[side].inverted()) @ FWD
        yaw = math.atan2(f.x, -f.y)
        return Matrix.Rotation(yaw, 3, "Z") @ self.ballrot0[side]


def yaw3(deg):
    return Matrix.Rotation(math.radians(deg), 3, "Z")


def pitch3(deg, axis=LEFT):
    return Matrix.Rotation(math.radians(deg), 3, axis)


# ----------------------------------------------------------------------------------------------------------------------
# Generated clips
# ----------------------------------------------------------------------------------------------------------------------

def gen_trot(g, speed=2.0, period=0.75, duty=0.45, lift=0.10, bob=0.016, drop=0.03, lean=8.0, heel=24.0, swing_center_l=0.275):
    """Heavy trot: short flight, flat-footed landing, heel-off at toe-off, pumping arms. Travel = -Y (forward).
    swing_center_l: where in the cycle the left foot is mid-swing (matched to the walk so walk/trot blends agree)."""
    shift = swing_center_l - (1.0 - duty) / 2.0
    n = frame_count(period)
    period = n / FPS                           # whole frames: the reported speed must match the sampled motion
    stride = speed * duty * period             # stance excursion relative to the hips
    specs = []
    for i in range(n + 1):
        ph = (i % n) / n
        feet = {}
        for s, off in (("l", shift), ("r", shift + 0.5)):
            pos, hgt, sw = foot_cycle(ph - off, 0.0, 1.0 - duty, -stride / 2, stride / 2, lift)
            a0 = g.ankle0[s]
            ankle = Vector((a0.x * 0.8, a0.y - pos, a0.z + hgt))
            rot = g.footrot0[s]
            if sw is not None:
                # The swing starts toe-down where the heel-off left it (still pivoting about the ball, so the ankle
                # doesn't drop at lift-off), levels by mid-swing, and lifts the toe a little before the flat landing.
                if sw < 0.5:
                    ankle, rot = g.heel_off(s, ankle, rot, heel * (1.0 - smooth01(sw / 0.5)))
                else:
                    rot = pitch3(-7.0 * math.sin(math.pi * (sw - 0.5) / 0.5) ** 2) @ rot
            else:
                st = ((ph - off) % 1.0 - (1.0 - duty)) / duty      # 0 at touch-down .. 1 at lift-off
                ankle, rot = g.heel_off(s, ankle, rot, heel * smooth01((st - 0.6) / 0.4))
            feet[s] = (ankle, rot)
        mid = ((1.0 - duty) + duty / 2 + shift) % 0.5
        v = -bob * math.cos(4 * math.pi * (ph - mid))
        php = ph - shift
        sway = 0.012 * math.sin(2 * math.pi * php)
        rot = pitch3(lean) @ yaw3(5.0 * math.sin(2 * math.pi * php)) @ Matrix.Rotation(math.radians(2.5 * math.sin(2 * math.pi * php + math.pi / 2)), 3, FWD)

        def arms(b, ph=php):
            # Pure flexion and abduction about each arm bone's own axes (no twist about the bone): world-axis swings
            # carried twist that Unity's Humanoid redistributes along the arm, which doubled the upper-arm speed and
            # put a kink at the loop seam (B2 loop 5).
            for s, sgn, off_ in (("l", -1.0, 0.5), ("r", 1.0, 0.0)):
                sw_ = math.sin(2 * math.pi * (ph + off_))
                edit_bone(g.rig, b, f"upperarm_{s}", lambda m, p, s=s, sw_=sw_, sgn=sgn: bone_swing(g.rig, m, f"upperarm_{s}", 16.0 * sw_, sgn * 12.0))
                edit_bone(g.rig, b, f"lowerarm_{s}", lambda m, p, s=s, sw_=sw_: bone_swing(g.rig, m, f"lowerarm_{s}", 42.0 + 6.0 * sw_, 0.0))
        specs.append(dict(off=Vector((sway, -0.03, -drop + v)), rot=rot, feet=feet, twist=-6.0 * math.sin(2 * math.pi * php), arms=arms))
    return g.build(specs, True), {"speed": (0.0, speed), "period": period}


def gen_side(g, direction, speed=0.45, period=0.9, duty=0.66, lift=0.07, min_width=0.20, drop=0.02, swing_center_l=0.17):
    """Side step without crossing: the lead foot opens, the trail foot closes. direction +1 = left, -1 = right.
    swing_center_l: where the left foot is mid-swing (matched to the forward walk, so diagonal blends move the same
    foot at the same time)."""
    n = frame_count(period)
    period = n / FPS
    excursion = speed * duty * period
    swing_len = 1.0 - duty
    # Swing windows centred where the forward walk swings each foot, so diagonal blends keep each foot's timing.
    start = {"l": (swing_center_l - swing_len / 2) % 1.0, "r": (swing_center_l + 0.5 - swing_len / 2) % 1.0}
    # Separation so the narrowest instant still leaves min_width between the ankles.
    gap = min(direction * (foot_cycle(i / 200, start["l"], swing_len, -excursion / 2, excursion / 2, 0)[0] -
                           foot_cycle(i / 200, start["r"], swing_len, -excursion / 2, excursion / 2, 0)[0]) for i in range(200))
    half = max(abs(g.ankle0["l"].x), (min_width - gap) / 2)
    specs = []
    for i in range(n + 1):
        ph = (i % n) / n
        feet = {}
        for s in ("l", "r"):
            pos, hgt, sw = foot_cycle(ph, start[s], swing_len, -excursion / 2, excursion / 2, lift)
            x = (half if s == "l" else -half) + direction * pos
            ankle = Vector((x, g.ankle0[s].y, g.ankle0[s].z + hgt))
            roll = 0.0
            if sw is not None:
                lead = (s == "l") == (direction > 0)
                roll = direction * (6.0 if lead else -4.0) * math.sin(math.pi * sw) ** 2
            rot = Matrix.Rotation(math.radians(roll), 3, FWD) @ g.footrot0[s]
            feet[s] = (ankle, rot)
        php = ph - (swing_center_l - 0.17)
        shift = 0.025 * math.cos(2 * math.pi * php)
        dip = -0.012 * (1 - math.cos(4 * math.pi * php)) / 2

        def arms(b, ph=php):
            for s, sgn in (("l", -1.0), ("r", 1.0)):
                edit_bone(g.rig, b, f"upperarm_{s}", lambda m, p, s=s, sgn=sgn: rotate_about(m, p[f"upperarm_{s}"].translation.copy(), "Y", sgn * (4.0 + 3.0 * math.sin(2 * math.pi * ph))))
        specs.append(dict(off=Vector((shift * 0.6, 0.0, -drop + dip)), rot=Matrix.Rotation(math.radians(2.0 * math.cos(2 * math.pi * php)), 3, FWD), feet=feet, arms=arms))
    return g.build(specs, True), {"speed": (-direction * speed, 0.0), "period": period}


def gen_turn(g, direction, angle=90.0, duration=1.0):
    """Stepping turn in place: pelvis yaws `angle` (direction +1 = left/counter-clockwise from above), the inner foot
    pivots first, the outer foot steps round. The yaw stays in the body for root-motion extraction."""
    n = frame_count(duration)
    inner, outer = ("l", "r") if direction > 0 else ("r", "l")
    specs = []
    for i in range(n + 1):
        t = i / n
        yaw = direction * angle * smooth01((t - 0.05) / 0.85)
        feet = {}
        for s, (t0, t1) in ((inner, (0.08, 0.45)), (outer, (0.42, 0.85))):
            a0 = g.ankle0[s]
            s_t = min(1.0, max(0.0, (t - t0) / (t1 - t0)))
            fy = direction * angle * smooth01(s_t)
            p = Matrix.Rotation(math.radians(fy), 3, "Z") @ Vector((a0.x, a0.y, 0.0))
            hgt = 0.06 * math.sin(math.pi * s_t) if 0.0 < s_t < 1.0 else 0.0
            feet[s] = (Vector((p.x, p.y, a0.z + hgt)), yaw3(fy) @ g.footrot0[s])
        dip = -0.015 * math.sin(math.pi * min(1.0, t / 0.9))
        lead = direction * 12.0 * math.sin(math.pi * min(1.0, t / 0.7))
        specs.append(dict(off=Vector((0.0, 0.0, dip)), rot=yaw3(yaw), feet=feet, twist=lead))
    return g.build(specs, False), {"speed": (0.0, 0.0), "turn": direction * angle, "period": duration}


def gen_turn_idle(rig, idle_basis, direction, angle=90.0, duration=1.0):
    """Stepping turn in place that starts and ends in the Idle clip's own stance (B2 loop 8: the generated neutral
    stance stood up to 30 cm off the staggered idle's feet, and the blends into and out of the turn dragged the planted
    boots). The whole idle pose turns about the root (the armature origin, where Unity pivots the extracted root yaw):
    the pelvis and upper body follow the turn curve, the inner foot pivots round first and the outer foot steps
    round; each foot ends on its idle spot rotated by `angle`. Legs by soft IK, with a smoothed pelvis drop wherever a
    foot would be out of reach. direction +1 = left (counter-clockwise from above)."""
    n = frame_count(duration)
    base = {k: v.copy() for k, v in idle_basis.items()}
    pose0 = rig.fk(base)
    inner, outer = ("l", "r") if direction > 0 else ("r", "l")
    ank0 = {s: pose0[f"foot_{s}"].translation.copy() for s in ("l", "r")}
    rot0 = {s: pose0[f"foot_{s}"].to_3x3() for s in ("l", "r")}
    toe0 = {s: pose0[f"ball_{s}"].to_3x3() for s in ("l", "r")}
    knee0 = {}
    for s in ("l", "r"):
        hip, knee = pose0[f"thigh_{s}"].translation, pose0[f"calf_{s}"].translation
        axis = (ank0[s] - hip).normalized()
        k = (knee - hip) - axis * (knee - hip).dot(axis)
        knee0[s] = k.normalized() if k.length > 1e-6 else FWD.copy()
    L = {s: rig.length(f"thigh_{s}", f"calf_{s}") + rig.length(f"calf_{s}", f"foot_{s}") for s in ("l", "r")}

    def posed(yaw, dz, lead):
        b = {k: v.copy() for k, v in base.items()}
        edit_bone(rig, b, "pelvis", lambda m, p: Matrix.Translation(Vector((0.0, 0.0, dz))) @ rotate_about(m, Vector((0.0, 0.0, 0.0)), "Z", yaw))
        if lead:
            edit_bone(rig, b, "spine_01", lambda m, p: rotate_about(m, p["spine_01"].translation.copy(), "Z", lead * 0.5))
            edit_bone(rig, b, "spine_03", lambda m, p: rotate_about(m, p["spine_03"].translation.copy(), "Z", lead * 0.5))
        return b

    specs = []
    for i in range(n + 1):
        t = i / n
        yaw = direction * angle * smooth01((t - 0.05) / 0.85)
        feet = {}
        for s, (t0, t1) in ((inner, (0.08, 0.45)), (outer, (0.42, 0.85))):
            s_t = min(1.0, max(0.0, (t - t0) / (t1 - t0)))
            r = yaw3(direction * angle * smooth01(s_t))
            lift = 0.06 * math.sin(math.pi * s_t) if 0.0 < s_t < 1.0 else 0.0
            feet[s] = (r @ ank0[s] + Vector((0.0, 0.0, lift)), r @ rot0[s], r @ toe0[s], r @ knee0[s])
        dip = -0.015 * math.sin(math.pi * min(1.0, t / 0.9))
        lead = direction * 12.0 * math.sin(math.pi * min(1.0, t / 0.7))
        specs.append((yaw, dip, lead, feet))
    need = []
    for yaw, dip, lead, feet in specs:
        pose = rig.fk(posed(yaw, dip, 0.0))
        extra = 0.0
        for s, (p, _, _, _) in feet.items():
            dv = p - pose[f"thigh_{s}"].translation
            reach = L[s] * REACH_LIMIT
            if dv.length > reach:
                disc = dv.z * dv.z - (dv.length_squared - reach * reach)
                extra = max(extra, -dv.z - math.sqrt(max(0.0, disc)))
        need.append(extra)
    drop = smooth_curve(need, False, dilate=4, sigma=2.0) if max(need) > 1e-4 else [0.0] * len(need)
    frames = []
    for (yaw, dip, lead, feet), d in zip(specs, drop):
        b = posed(yaw, dip - d, lead)
        for s, (p, rot, toe, kd) in feet.items():
            leg_ik(rig, b, s, p, rot, kd, soft=SOFT_REACH)
            keep_world_rotation(rig, b, f"ball_{s}", toe)
        frames.append(b)
    print("[DIVER] idle turn %+d: pelvis drop up to %.1f cm" % (direction, max(drop) * 100.0))
    return frames, {"speed": (0.0, 0.0), "turn": direction * angle, "period": duration}


GRIP_CURL = {"01": 52.0, "02": 72.0, "03": 48.0}            # proximal / intermediate / distal flexion (deg)
GRIP_THUMB = {"01": 22.0, "02": 28.0, "03": 34.0}


def grip_pose(rig, basis):
    """Both hands closed round a lever knob (~4 cm): each finger flexes toward the palm at its three joints and the
    thumb wraps over. Flexion axis = bone direction x palm normal, so it works for either hand and any rest roll. Used
    for the finger-only Grip layer that DiverIK fades in when a hand holds a control (B2 loop 8: open palms hovered
    over the helm knobs)."""
    b = {k: v.copy() for k, v in basis.items()}
    for side in ("l", "r"):
        pose = rig.fk(b)
        hand = pose[f"hand_{side}"].translation
        fdir = (pose[f"middle_01_{side}"].translation - hand).normalized()
        across = (pose[f"pinky_01_{side}"].translation - pose[f"index_01_{side}"].translation).normalized()
        palm = fdir.cross(across).normalized() * (-1.0 if side == "l" else 1.0)
        for finger in ("index", "middle", "ring", "pinky", "thumb"):
            curl = GRIP_THUMB if finger == "thumb" else GRIP_CURL
            for seg in ("01", "02", "03"):
                name = f"{finger}_{seg}_{side}"
                if name not in rig.rest:
                    continue
                pose = rig.fk(b)
                head = pose[name].translation.copy()
                bdir = (pose[name].to_3x3() @ Vector((0.0, 1.0, 0.0))).normalized()
                axis = bdir.cross(palm)
                if axis.length < 1e-6:
                    continue
                axis.normalize()
                ang = math.radians(curl[seg])
                b[name] = rig.basis_of(name, Matrix.Translation(head) @ Matrix.Rotation(ang, 4, axis) @ Matrix.Translation(-head) @ pose[name], pose)
    return b


# ----------------------------------------------------------------------------------------------------------------------
# Source-clip processing
# ----------------------------------------------------------------------------------------------------------------------

def take(arm, rig, src, duration=None, start=0.0, end=None, reverse=False, loop=True):
    """Sample a source action: optional trim [start, end] (seconds) and retime to `duration` seconds."""
    f0, f1 = src.frame_range
    s0 = f0 + start * FPS
    s1 = f0 + (end * FPS if end is not None else (f1 - f0))
    d = duration if duration is not None else (s1 - s0) / FPS
    n = frame_count(d)
    if loop:
        frames = [s0 + (s1 - s0) * (i / n) for i in range(n + 1)]
    else:
        frames = [s0 + (s1 - s0) * (i / n) for i in range(n + 1)]
    if reverse:
        frames = frames[::-1]
    raw = sample(arm, rig, src, frames)
    out = [{b: raw[b][i] for b in rig.order} for i in range(len(frames))]
    if loop:
        out[-1] = {b: m.copy() for b, m in out[0].items()}
    return out


def hold(frames_or_basis, duration):
    """A loop holding one pose."""
    n = frame_count(duration)
    b = frames_or_basis if isinstance(frames_or_basis, dict) else frames_or_basis[-1]
    return [{k: v.copy() for k, v in b.items()} for _ in range(n + 1)]


# ----------------------------------------------------------------------------------------------------------------------
# Contacts and measured speeds
# ----------------------------------------------------------------------------------------------------------------------

def sole_points(rig, pose, side):
    """Heel, ball and toe tip on the sole (heights normalised so each is 0 when that part of a flat foot touches)."""
    foot = pose[f"foot_{side}"]
    rest_foot = rig.rest[f"foot_{side}"]
    # Heel: under the ankle, 3 cm back, at sole level (rest: z = 0), carried by the foot bone.
    heel_rest = Vector((rest_foot.translation.x, rest_foot.translation.y + 0.03, 0.0))
    heel = foot @ (rest_foot.inverted() @ heel_rest)
    ball_m = pose[f"ball_{side}"]
    rest_ball = rig.rest[f"ball_{side}"]
    ball = ball_m.translation - Vector((0, 0, 0)) 
    ball_h = rest_ball.translation.z
    tip_rest = rig.rest[f"ball_leaf_{side}"].translation if f"ball_leaf_{side}" in rig.rest else rest_ball.translation + Vector((0, -0.079, 0))
    tip = ball_m @ (rest_ball.inverted() @ tip_rest)
    return [(heel, heel.z), (ball, ball.z - ball_h), (tip, tip.z - tip_rest.z)]


def contacts(rig, frames, speed_xz, loop):
    """Per-foot contact intervals (normalised), slide statistics (mean, p95 in m/s) and drift per plant.
    Contact model (same as AnimationValidator.cs): the lowest of heel / ball / toe tip is the contact point; it is in
    contact when within 2 cm of the floor, moving vertically < 0.25 m/s and over the ground < 0.6 m/s.
    speed_xz: authored (Unity x, z) velocity of the in-place clip."""
    n = len(frames) - (1 if loop else 0)
    if n < 2:
        return {}, {}
    vel_b = Vector((-speed_xz[0], -speed_xz[1], 0.0))   # Unity (x, z) -> Blender (-x, -z) on the floor plane
    poses = [rig.fk(f) for f in frames]
    res, stats = {}, {}
    for s in ("l", "r"):
        pts = [sole_points(rig, p, s) for p in poses]
        floor = 0.0          # the clips stand on z = 0 (penetration is clamped by the style pass, not hidden here)
        flags, slides = [], []
        for i in range(n):
            j = (i + 1) % n if loop else min(i + 1, len(frames) - 1)
            k = (i - 1) % n if loop else max(i - 1, 0)
            c = min(range(3), key=lambda q: pts[i][q][1])
            dt = (2 if (loop or 0 < i < len(frames) - 1) else 1) / FPS
            v = (pts[j][c][0] - pts[k][c][0]) / dt
            ground = Vector((v.x + vel_b.x, v.y + vel_b.y, 0.0))
            planted = (pts[i][c][1] - floor) < 0.02 and abs(v.z) < 0.25 and ground.length < 0.6
            flags.append(planted)
            if planted:
                slides.append(ground.length)
        ivs = []
        i = 0
        while i < n:
            if flags[i]:
                j = i
                while j < n and flags[j]:
                    j += 1
                ivs.append([i / n, j / n])
                i = j
            else:
                i += 1
        if loop and len(ivs) > 1 and ivs[0][0] == 0.0 and ivs[-1][1] == 1.0:
            ivs[0][0] = ivs[-1][0] - 1.0
            ivs.pop()
        res[s] = ivs
        stats[s] = (float(np.mean(slides)) if slides else 0.0, float(np.percentile(slides, 95)) if slides else 0.0)
    return res, stats


# ----------------------------------------------------------------------------------------------------------------------
# Foot-skate cleanup (Kovar et al. 2002, simplified): pin the stance pivot, keep the roll, re-solve the leg
# ----------------------------------------------------------------------------------------------------------------------

CLEANUP_DEBUG = False   # print stance runs and corrections (debug scripts set it)
SOFT_REACH = 0.007      # leg_ik soft zone (fraction of leg length) for re-solved legs
REACH_LIMIT = 0.9995 - SOFT_REACH   # cleanup lowers the pelvis so corrected ankles stay inside the hard reach


def cleanup_feet(rig, frames, speed_xz, loop, threshold=0.025, ease=1, max_ground_speed=1.5):
    """Remove planted-foot drift from a locomotion clip. frames: list of basis dicts (edited in place).
    speed_xz: the clip's Unity (x, z) ground speed; in-place clips move planted feet at minus the body velocity.
    A sole point (heel, ball, toe tip, each on its own bone) is planted when it is within `threshold` of the floor
    and moving over the ground slower than `max_ground_speed` (the source walk skids at up to 0.9 m/s before toe-off;
    a swinging toe, at 2-3 m/s, that skims the floor is not a stance:
    pinning one wrecked the diagonal walks' swing, B2 loop 8). In each stance the planted points are pinned to their
    spots, keeping the foot and toe rotations; a point is only lifted out of the floor, never pulled down to it (the
    pull-down slammed heel strikes early and dropped the swing foot into a toe scuff). The resulting ankle
    corrections are carried smoothly through the swing between stances (Kovar et al. 2002). Where a corrected ankle
    is beyond the leg's reach the pelvis is lowered (smoothly) so the knee does not snap straight, and the legs are
    re-solved with soft IK. `ease` is unused (kept for call compatibility)."""
    n = len(frames) - (1 if loop else 0)
    body = Vector((-speed_xz[0], -speed_xz[1], 0.0))       # body velocity, Blender floor plane
    poses = [rig.fk(f) for f in frames]
    targets = {}
    for side in ("l", "r"):
        pts = [sole_points(rig, p, side) for p in poses]

        def ground_speed(i, c):
            if loop:
                p0, p1, span = pts[(i - 1) % n][c][0], pts[(i + 1) % n][c][0], 2
            else:
                lo, hi = max(0, i - 1), min(n - 1, i + 1)
                p0, p1, span = pts[lo][c][0], pts[hi][c][0], max(1, hi - lo)
            v = (p1 - p0) * (FPS / span) + body
            return math.hypot(v.x, v.y)

        low = [any(pts[i][c][1] < threshold and ground_speed(i, c) < max_ground_speed for c in range(3)) for i in range(n)]
        if all(low) or not any(low):
            continue
        start = next(i for i in range(n) if low[i] and not low[i - 1]) if loop else 0
        runs, i = [], 0
        while i < n:
            k = (start + i) % n if loop else i
            if low[k]:
                run = []
                while i < n and low[(start + i) % n if loop else i]:
                    run.append((start + i) % n if loop else i)
                    i += 1
                runs.append(run)
            else:
                i += 1
        runs = [r for r in runs if len(r) >= 3]
        if not runs:
            continue
        # Stance corrections (ankle offsets) on the planted frames.
        off = [None] * n
        for run in runs:
            mref = min(run, key=lambda q: abs(pts[q][0][1]) + abs(pts[q][1][1]))
            iref = run.index(mref)
            for idx, q in enumerate(run):
                m = poses[q][f"foot_{side}"]
                # Soft pivot: each sole point pins the ankle where it would keep that point on its spot; the solutions
                # are blended by how close each point is to the floor (a hard lowest-point choice flipped between heel
                # and ball at heel strike and made the knee judder).
                acc = Vector((0.0, 0.0, 0.0))
                wsum = 0.0
                for c in range(3):
                    pc, hc = pts[q][c]
                    target = pts[mref][c][0] - body * ((idx - iref) / FPS)
                    target.z = pc.z - min(hc, 0.0)                       # out of the floor, never down to it
                    ankle_c = target - (pc - m.translation)              # ankle -> point, with the toes as posed
                    w = math.exp(-max(0.0, hc) / 0.004)
                    acc += ankle_c * w
                    wsum += w
                off[q] = acc / max(wsum, 1e-9) - m.translation
        # Swing frames: ease from the last stance correction to the next one (cyclic for loops).
        known = [i for i in range(n) if off[i] is not None]
        for i in range(n):
            if off[i] is not None:
                continue
            if loop:
                prev_i = max((k for k in known if k < i), default=max(known))
                next_i = min((k for k in known if k > i), default=min(known))
                span = (next_i - prev_i) % n or n
                tpos = ((i - prev_i) % n) / span
            else:
                prev_i = max((k for k in known if k < i), default=None)
                next_i = min((k for k in known if k > i), default=None)
                if prev_i is None:
                    prev_i, tpos = next_i, 1.0
                elif next_i is None:
                    next_i, tpos = prev_i, 0.0
                else:
                    tpos = (i - prev_i) / (next_i - prev_i)
            off[i] = off[prev_i].lerp(off[next_i], smooth01(tpos))
        targets[side] = [poses[q][f"foot_{side}"].translation + off[q] for q in range(n)]
        if CLEANUP_DEBUG:
            for run in runs:
                print("[CLEANUP] %s run %d..%d (%d frames)  off start %s  mid %s  end %s" % (
                    side, run[0], run[-1], len(run), tuple(round(x * 100, 1) for x in off[run[0]]),
                    tuple(round(x * 100, 1) for x in off[run[len(run) // 2]]), tuple(round(x * 100, 1) for x in off[run[-1]])))
    if not targets:
        return frames

    # Over-reach: how far the pelvis must drop for every corrected ankle to sit inside the leg's reach.
    drop = [0.0] * n
    for side, tg in targets.items():
        reach = (rig.length(f"thigh_{side}", f"calf_{side}") + rig.length(f"calf_{side}", f"foot_{side}")) * REACH_LIMIT
        for q in range(n):
            dv = tg[q] - poses[q][f"thigh_{side}"].translation
            if dv.length > reach:
                disc = dv.z * dv.z - (dv.length_squared - reach * reach)
                drop[q] = max(drop[q], -dv.z - math.sqrt(max(0.0, disc)))
    if max(drop) > 1e-4:
        drop = smooth_curve(drop, loop, dilate=6, sigma=3.0)
        log_drop = max(drop)
        for q in range(n):
            if drop[q] > 1e-6:
                edit_bone(rig, frames[q], "pelvis", lambda m, p, dz=drop[q]: Matrix.Translation(Vector((0.0, 0.0, -dz))) @ m)
        print("[DIVER] cleanup: pelvis lowered up to %.1f cm for leg reach" % (log_drop * 100.0))

    for side, tg in targets.items():
        lat_th = rig.rest[f"thigh_{side}"].to_3x3().inverted() @ LEFT
        for q in range(n):
            m = poses[q][f"foot_{side}"]
            hinge = poses[q][f"thigh_{side}"].to_3x3() @ lat_th
            toes = poses[q][f"ball_{side}"].to_3x3()
            leg_ik(rig, frames[q], side, tg[q], m.to_3x3(), FWD, hinge=hinge, soft=SOFT_REACH)
            keep_world_rotation(rig, frames[q], f"ball_{side}", toes)
    if loop:
        frames[-1] = {b_: mm.copy() for b_, mm in frames[0].items()}
    return frames


def smooth_curve(values, loop, dilate=0, sigma=2.0):
    """Max-filter (+/- dilate samples) then Gaussian smoothing of a per-frame curve (cyclic for loops): a smooth
    envelope that still covers the peaks."""
    n = len(values)
    idx = (lambda i: i % n) if loop else (lambda i: min(n - 1, max(0, i)))
    dil = [max(values[idx(i + k)] for k in range(-dilate, dilate + 1)) for i in range(n)]
    r = int(math.ceil(3 * sigma))
    ker = [math.exp(-0.5 * (k / sigma) ** 2) for k in range(-r, r + 1)]
    tot = sum(ker)
    return [sum(dil[idx(i + k)] * ker[k + r] for k in range(-r, r + 1)) / tot for i in range(n)]


def smooth_clip(rig, frames, passes=1, loop=False, keep_ends=True):
    """A 1-2-1 temporal filter on every bone (rotation slerp, translation lerp): takes the 30 fps keyframe jitter
    out of impulsive one-shots (jump, land, hits) without dulling their timing."""
    for _ in range(passes):
        src = [{b: m.copy() for b, m in f.items()} for f in frames]
        n = len(frames) - 1 if loop else len(frames)      # a loop's last frame repeats the first
        for i in range(n):
            if not loop and keep_ends and (i == 0 or i == n - 1):
                continue
            a_, c_ = src[(i - 1) % n], src[(i + 1) % n]
            for b in rig.order:
                la, ra, _ = a_[b].decompose()
                lb, rb, _ = src[i][b].decompose()
                lc, rc, _ = c_[b].decompose()
                if ra.dot(rb) < 0:
                    ra = -ra
                if rc.dot(rb) < 0:
                    rc = -rc
                mid = ra.slerp(rc, 0.5)
                q = rb.slerp(mid, 0.5)
                loc = lb * 0.5 + (la + lc) * 0.25
                frames[i][b] = Matrix.Translation(loc) @ q.to_matrix().to_4x4()
        if loop:
            frames[-1] = {b: m.copy() for b, m in frames[0].items()}
    return frames


def recenter_pelvis(rig, frames, target_z):
    """Shift a clip vertically so the pelvis averages target_z (UAL's swim clips float the body at the water line)."""
    zs = [rig.fk(f)["pelvis"].translation.z for f in frames]
    dz = target_z - sum(zs) / len(zs)
    for f in frames:
        pose = rig.fk(f)
        m = Matrix.Translation(Vector((0.0, 0.0, dz))) @ pose["pelvis"]
        f["pelvis"] = rig.basis_of("pelvis", m, pose)
    return frames


def stance_windows(rig, frames, loop, threshold=0.015, min_frames=None, gap=None):
    """Runtime foot-lock windows: heel or ball within `threshold` of the floor (the toe tip alone doesn't count: it
    lingers near the floor through toe-off and a low swing, which made the windows run into the swing), short gaps
    merged, blips dropped. Returns {side: [(start, end), ...]} in normalised time (ends may exceed 1 across a loop)."""
    n = len(frames) - (1 if loop else 0)
    min_frames = min_frames or max(3, int(round(0.1 * FPS)))      # a real stance lasts longer than 0.1 s
    gap = gap or max(2, int(round(0.05 * FPS)))
    poses = [rig.fk(f) for f in frames[:n]]
    out = {}
    for s in ("l", "r"):
        low = [min(h for _, h in sole_points(rig, p, s)[:2]) < threshold for p in poses]
        if all(low):
            out[s] = [(0.0, 1.0)]
            continue
        if not any(low):
            out[s] = []
            continue
        # Fill short gaps (cyclic for loops).
        filled = low[:]
        for i in range(n):
            if not low[i]:
                left = next((k for k in range(1, gap + 1) if low[(i - k) % n if loop else max(i - k, 0)]), None)
                right = next((k for k in range(1, gap + 1) if low[(i + k) % n if loop else min(i + k, n - 1)]), None)
                if left and right and left + right <= gap + 1:
                    filled[i] = True
        start = next((i for i in range(n) if filled[i] and not filled[i - 1]), 0) if loop else 0
        runs, i = [], 0
        while i < n:
            k = (start + i) % n if loop else i
            if filled[k]:
                j = i
                while j < n and filled[(start + j) % n if loop else j]:
                    j += 1
                if j - i >= min_frames:
                    a = ((start + i) % n) / n if loop else i / n
                    runs.append((round(a, 4), round(a + (j - i) / n, 4)))
                i = j
            else:
                i += 1
        out[s] = runs
    return out


def smooth_seam(rig, frames, radius=4, passes=3):
    """Loops from the source packs often hitch at the seam (the last frame interval moves a fraction of its
    neighbours): cyclic 1-2-1 smoothing of every bone, applied only within `radius` frames of the seam, tapered."""
    n = len(frames) - 1
    if n < 2 * radius + 2:
        return frames
    for _ in range(passes):
        src = [{b: m.copy() for b, m in f.items()} for f in frames[:n]]
        for d in range(-radius, radius + 1):
            i = d % n
            w = 0.5 * (1.0 - abs(d) / (radius + 1))
            a_, c_ = src[(i - 1) % n], src[(i + 1) % n]
            for b in rig.order:
                la, ra, _ = a_[b].decompose()
                lb, rb, _ = src[i][b].decompose()
                lc, rc, _ = c_[b].decompose()
                if ra.dot(rb) < 0:
                    ra = -ra
                if rc.dot(rb) < 0:
                    rc = -rc
                q = rb.slerp(ra.slerp(rc, 0.5), w)
                loc = lb.lerp((la + lc) * 0.5, w)
                frames[i][b] = Matrix.Translation(loc) @ q.to_matrix().to_4x4()
        frames[n] = {b: m.copy() for b, m in frames[0].items()}
    return frames


def bone_swing(rig, mat, name, flex_deg, abduct_deg):
    """Rotate a bone about its own lateral axis (flexion) and its own forward axis (abduction), at its head; both
    axes are perpendicular to the bone, so the rotation carries no twist."""
    rest = rig.rest[name].to_3x3()
    rot = mat.to_3x3()
    y = (rot @ Vector((0, 1, 0))).normalized()
    lat = rot @ (rest.inverted() @ LEFT)
    lat = (lat - y * lat.dot(y)).normalized()
    fwd = y.cross(lat).normalized()
    pivot = mat.translation.copy()
    r = Matrix.Rotation(math.radians(abduct_deg), 4, fwd) @ Matrix.Rotation(math.radians(flex_deg), 4, lat)
    return Matrix.Translation(pivot) @ r @ Matrix.Translation(-pivot) @ mat


def turn_gait(rig, frames, yaw_deg, spine=(0.45, 0.35, 0.2)):
    """A diagonal from a straight gait: the pelvis (and the legs with it) turn yaw_deg about the vertical, so the feet
    step along the diagonal, and the spine turns back so the chest still faces forward. Planted feet stay planted
    relative to the rotated travel direction; run cleanup_feet with the rotated speed afterwards."""
    out = []
    for f in frames:
        b = {k: v.copy() for k, v in f.items()}
        edit_bone(rig, b, "pelvis", lambda m, p: rotate_about(m, p["pelvis"].translation.copy(), "Z", yaw_deg))
        for bone, share in zip(("spine_01", "spine_02", "spine_03"), spine):
            edit_bone(rig, b, bone, lambda m, p, bone=bone, share=share: rotate_about(m, p[bone].translation.copy(), "Z", -yaw_deg * share))
        out.append(b)
    return out


# ----------------------------------------------------------------------------------------------------------------------
# Idle variations (one-shots on the upper-body layer)
# ----------------------------------------------------------------------------------------------------------------------
# The Actions layer masks the spine, chest, neck, head, arms and fingers; the pelvis and legs come from the base
# layer's Idle. Each variation starts and ends on the Idle clip's first-frame upper body (every upper-body local
# rotation equal), so the layer blends in and out without a pop. The helmet is bolted to the corselet (rigid on
# spine_03), so a head turn would not show: every look is carried by the spine and chest.

SPINE = ("spine_01", "spine_02", "spine_03")
ARM_FLEX = Vector((1.0, 0.0, 0.0))     # elbow flexion axis in both arm bones' local frames (palms-down T-pose rest)


def upper_body(rig):
    """spine_01 and every bone below it: what the upper-body layer plays."""
    out, todo = set(), ["spine_01"]
    while todo:
        n = todo.pop()
        out.add(n)
        todo.extend(rig.children[n])
    return out


def overlay_base(rig, idle, duration):
    """Bases for an upper-body overlay of the Idle loop: the pelvis and legs play the Idle loop from its first frame
    (masked out at runtime; they keep previews standing), the upper body holds the Idle's first frame."""
    up = upper_body(rig)
    m = len(idle) - 1                  # the loop's last frame repeats the first
    return [{b: (idle[0][b] if b in up else idle[i % m][b]).copy() for b in rig.order} for i in range(frame_count(duration) + 1)]


def key_track(keys, t):
    """A track of (time, value) keys, minimum-jerk eased between consecutive keys (zero velocity and acceleration at
    every key, so overshoots and settles read as weight), held outside the keys."""
    if t <= keys[0][0]:
        return keys[0][1]
    for (t0, v0), (t1, v1) in zip(keys, keys[1:]):
        if t <= t1:
            return v0 + (v1 - v0) * smooth01((t - t0) / (t1 - t0))
    return keys[-1][1]


def end_window(t, duration, fade=0.3):
    """1 until `fade` seconds before the end, then eased to exactly 0 at the end."""
    return smooth01((duration - t) / fade)


def pendulum(drive, dt, freq, zeta, substeps=8):
    """Swing angle (rad) of a damped pendulum, at rest at the first sample, whose support accelerates: drive =
    tangential support acceleration over the pendulum length (rad/s^2) per sample, zero-order hold."""
    w = 2.0 * math.pi * freq
    h = dt / substeps
    phi, vel, out = 0.0, 0.0, []
    for a_drive in drive:
        out.append(phi)
        for _ in range(substeps):
            vel += (a_drive - w * w * phi - 2.0 * zeta * w * vel) * h
            phi += vel * h
    return out


def bone_axis(rig, pose, name, rest_dir):
    """An armature-space direction of the rest pose (FWD, LEFT, UP), carried by a bone into its current pose."""
    return (pose[name].to_3x3() @ (rig.rest[name].to_3x3().inverted() @ rest_dir)).normalized()


def horizontal(v):
    return Vector((v.x, v.y, 0.0)).normalized()


def turn_spine(rig, basis, yaw=(0.0, 0.0, 0.0), lean=(0.0, 0.0, 0.0), pitch=(0.0, 0.0, 0.0)):
    """Per spine bone (spine_01..03, degrees): yaw about the vertical (+ = toward the character's left), then pitch
    about the bone's own horizontal left axis (+ = top forward) and lean about its horizontal forward axis (+ = top
    toward the character's left). Each bone turns at its head; the bones above follow."""
    for k, bone in enumerate(SPINE):
        if not (yaw[k] or lean[k] or pitch[k]):
            continue

        def fn(m, p, bone=bone, k=k):
            ry = Matrix.Rotation(math.radians(yaw[k]), 3, UP)
            fwd = ry @ horizontal(bone_axis(rig, p, bone, FWD))
            lat = ry @ horizontal(bone_axis(rig, p, bone, LEFT))
            r = Matrix.Rotation(math.radians(-lean[k]), 3, fwd) @ Matrix.Rotation(math.radians(pitch[k]), 3, lat) @ ry
            pivot = p[bone].translation.copy()
            return Matrix.Translation(pivot) @ r.to_4x4() @ Matrix.Translation(-pivot) @ m
        edit_bone(rig, basis, bone, fn)


def helmet_frame(rig, pose):
    """Centre of the helmet (about where the diver's eyes are) and its front-port axis, armature space. The helmet is
    rigidly bound to spine_03; the centre is laid out from the neck and head bones as build_helmet does."""
    neck, head = rig.rest["neck_01"].translation, rig.rest["Head"].translation
    centre = Vector((0.0, (neck.y + head.y) / 2.0 - 0.005, neck.z + 0.035 + 0.15))
    m = pose["spine_03"] @ rig.rest["spine_03"].inverted()
    return m @ centre, (m.to_3x3() @ FWD).normalized()


def arm_ik(rig, basis, side, wrist, pole, dorsal_to=None, face=1.0, roll=0.0):
    """Two-bone arm IK: the wrist (hand head) at `wrist`, the elbow on the `pole` side of the shoulder-wrist line. The
    upper arm turns so its hinge (local X, the elbow's flexion axis in the palms-down T-pose) is normal to the arm's
    plane and the forearm flexes about that hinge only. Then the forearm rolls about its own axis (pronation /
    supination) by `face` of the way to turning the back of the wrist toward the point `dorsal_to`, plus `roll`
    degrees. The hand keeps its local rotation. Returns the forearm roll (degrees) from the hinge-aligned forearm."""
    ua, la, ha = f"upperarm_{side}", f"lowerarm_{side}", f"hand_{side}"
    l1, l2 = rig.length(ua, la), rig.length(la, ha)
    pose = rig.fk(basis)
    s = pose[ua].translation.copy()
    to = wrist - s
    d = min(to.length, (l1 + l2) * 0.999)
    dirv = to.normalized()
    a = (l1 * l1 - l2 * l2 + d * d) / (2.0 * d)
    h = math.sqrt(max(0.0, l1 * l1 - a * a))
    p = (pole - dirv * pole.dot(dirv)).normalized()
    e = s + dirv * a + p * h
    w = s + dirv * d
    hinge = (e - s).cross(w - e).normalized()
    r_ua = twist_to(swing_to(rig.neutral(ua, pose), e - s), ARM_FLEX, hinge)
    basis[ua] = rig.basis_of(ua, Matrix.Translation(s) @ r_ua.to_4x4(), pose)
    pose = rig.fk(basis)
    r0 = twist_to(swing_to(rig.neutral(la, pose), w - e), ARM_FLEX, hinge)
    y = (r0 @ Vector((0.0, 1.0, 0.0))).normalized()
    if dorsal_to is not None:
        dorsal = Vector((-1.0, 0.0, 0.0)) if side == "l" else Vector((1.0, 0.0, 0.0))
        full = twist_to(r0, dorsal, dorsal_to - w)
        x0, x1 = r0 @ ARM_FLEX, full @ ARM_FLEX
        roll += face * math.degrees(math.atan2(y.dot(x0.cross(x1)), x0.dot(x1)))
    r_la = Matrix.Rotation(math.radians(roll), 3, y) @ r0
    basis[la] = rig.basis_of(la, Matrix.Translation(pose[la].translation) @ r_la.to_4x4(), pose)
    return roll


def blend_local(a, b, w):
    """Local basis between a (w = 0) and b (w = 1) along the shortest rotation, extrapolated a little past either end
    for overshoots (mathutils' slerp refuses factors outside 0..1); translation lerp."""
    la, ra, _ = a.decompose()
    lb, rb, _ = b.decompose()
    d = ra.rotation_difference(rb)                 # ra @ d == rb
    if d.w < 0.0:
        d = -d
    q = ra @ Quaternion(d.axis, d.angle * w) if d.angle > 1e-9 else ra
    return Matrix.Translation(la.lerp(lb, w)) @ q.to_matrix().to_4x4()


# Chest yaw keys (s, degrees; + = the character's left): a small wind-up, ~35 degrees left with a settle and a moving
# hold, a slow sweep to ~30 degrees right, a hold, back to centre. Heavy and slow: a man in a 90 kg suit.
LOOK_KEYS = ((0.0, 0.0), (0.20, -1.2), (1.20, 36.0), (1.48, 34.5), (1.75, 35.3), (3.05, -30.8), (3.30, -29.4),
             (3.52, -29.9), (4.35, 0.0))


def gen_idle_look(rig, idle, duration=4.5, keys=LOOK_KEYS, shares=(0.35, 0.35, 0.30), lags=(0.0, 0.05, 0.10),
                  lean=0.09, lean_lag=0.12, swing=1.2, swing_freq=0.8, swing_zeta=0.45, elbow=0.6, elbow_lag=0.1,
                  shoulder=0.19, clear=(10.0, 8.0, 8.0), clear_lead=3.0, clear_ref=30.0):
    """Idle_Look: the diver looks round. The turn runs up the spine (spine_01 leads, spine_03 trails: overlapping
    action) with a slight lean toward the side looked at; the hanging arms are carried round with the chest and trail
    it as damped pendulums driven by the shoulders' acceleration (follow-through), the forearms a beat behind.
    The arm whose shoulder turns back would swing into the hip, the belt weights and the bottom of the backpack (the
    hips don't turn): it rides out over them, eased in with the turn: clear = (abduction, forward swing, elbow flexion)
    in degrees at clear_ref degrees of chest yaw; the arm coming forward opens clear_lead degrees past the front
    weights and the knife."""
    frames = overlay_base(rig, idle, duration)
    n = len(frames) - 1
    dt = 1.0 / FPS

    def yaw(k, t):
        return shares[k] * key_track(keys, t - lags[k])

    chest = [math.radians(sum(yaw(k, i * dt) for k in range(3))) for i in range(n + 1)]
    acc = [(chest[min(i + 1, n)] - 2.0 * chest[i] + chest[max(i - 1, 0)]) / (dt * dt) for i in range(n + 1)]
    g_over_l = (2.0 * math.pi * swing_freq) ** 2 / 9.81        # 1 / pendulum length (w^2 = g / l)
    drive = [swing * shoulder * a * g_over_l for a in acc]
    # A left turn (+yaw) swings the left shoulder back and the right one forward: each hand trails its shoulder.
    phi = {"l": pendulum(drive, dt, swing_freq, swing_zeta), "r": pendulum([-x for x in drive], dt, swing_freq, swing_zeta)}
    lag = int(round(elbow_lag * FPS))
    for i, b in enumerate(frames):
        t = i * dt
        win = end_window(t, duration)
        tilt = lean * key_track(keys, t - lean_lag)
        turn_spine(rig, b, yaw=[yaw(k, t) for k in range(3)], lean=[tilt * s for s in shares])
        pose = rig.fk(b)
        lat = horizontal(bone_axis(rig, pose, "spine_03", LEFT))
        fwd = horizontal(bone_axis(rig, pose, "spine_03", FWD))
        cy = math.degrees(chest[i])
        for side, sgn in (("l", 1.0), ("r", -1.0)):
            trail = smooth01(sgn * cy / clear_ref)          # this side's shoulder has turned back
            lead = smooth01(-sgn * cy / clear_ref)
            sw = math.degrees(phi[side][i]) * win + clear[1] * trail                # + = hand forward
            ab = sgn * (clear[0] * trail + clear_lead * lead)                       # + = hand toward the left

            def arm_fn(m, p, s=side, sw=sw, ab=ab):
                pivot = p[f"upperarm_{s}"].translation.copy()
                r = Matrix.Rotation(math.radians(ab), 4, fwd) @ Matrix.Rotation(math.radians(-sw), 4, lat)
                return Matrix.Translation(pivot) @ r @ Matrix.Translation(-pivot) @ m
            if abs(sw) > 1e-9 or abs(ab) > 1e-9:
                edit_bone(rig, b, f"upperarm_{side}", arm_fn)
            # + = elbow flexes: the forearm trails the upper arm's swing; the clearing arm bends a little more.
            fo = elbow * math.degrees(phi[side][max(0, i - lag)] - phi[side][i]) * win + clear[2] * trail
            if abs(fo) > 1e-9:
                edit_bone(rig, b, f"lowerarm_{side}", lambda m, p, s=side, a=fo: rotate_about(
                    m, p[f"lowerarm_{s}"].translation.copy(), (p[f"lowerarm_{s}"].to_3x3() @ ARM_FLEX).normalized(), a))
    return frames


# Left-arm weights (0 = idle, 1 = gauge pose) per bone, in joint space: going up the elbow folds first and the upper
# arm follows (the hand rises close to the body instead of reaching out), with a slight overshoot; going down the upper
# arm leads and the forearm drops last, swinging a little past the hang before it settles.
GAUGE_ARM = {
    "lowerarm_l": ((0.15, 0.0), (1.05, 1.02), (1.32, 1.0), (2.62, 1.0), (3.48, -0.05), (3.76, 0.012), (3.96, 0.0)),
    "upperarm_l": ((0.27, 0.0), (1.17, 1.03), (1.42, 1.0), (2.48, 1.0), (3.34, -0.05), (3.66, 0.012), (3.93, 0.0)),
}
GAUGE_PITCH = ((0.40, 0.0), (1.30, 1.0), (2.45, 1.08), (3.55, 0.0))      # fraction of `pitch`: leans in while reading
GAUGE_READ = ((1.40, 0.0), (2.30, 1.0), (2.95, 0.0))     # moving hold: the wrist turns the gauge a little more to the eyes


def gauge_pose(rig, i0, wrist=(-0.09, 0.33, -0.02), pole=(1.0, -0.3, 0.0), face=0.6):
    """The left arm checking the wrist gauge, on the Idle's first-frame body: the wrist (hand head) at `wrist` =
    (lateral, forward, up) metres from the left shoulder in the chest's level frame (lateral + = out to the left), the
    elbow on the pole = (out, up, forward) side, the back of the wrist rolled `face` of the way toward the helmet
    centre (the faceplate). Returns the bases and the forearm roll (degrees)."""
    pose0 = rig.fk(i0)
    lat = horizontal(bone_axis(rig, pose0, "spine_03", LEFT))
    fwd = horizontal(bone_axis(rig, pose0, "spine_03", FWD))
    centre, _ = helmet_frame(rig, pose0)
    target = pose0["upperarm_l"].translation + lat * wrist[0] + fwd * wrist[1] + UP * wrist[2]
    out = {k: v.copy() for k, v in i0.items()}
    roll = arm_ik(rig, out, "l", target, (lat * pole[0] + UP * pole[1] + fwd * pole[2]).normalized(), dorsal_to=centre, face=face)
    return out, roll


def gen_idle_gauge(rig, idle, duration=4.0, wrist=(-0.09, 0.33, -0.02), pole=(1.0, -0.3, 0.0), face=0.6, read=0.12,
                   pitch=10.0, shares=(0.30, 0.35, 0.35), plumb=0.8, arm_keys=GAUGE_ARM, pitch_keys=GAUGE_PITCH,
                   read_keys=GAUGE_READ):
    """Idle_Gauge: the diver checks the depth gauge on his left wrist. The forearm comes up across the chest, elbow out
    (joint-space blend toward an IK pose: natural arcs), the back of the wrist rolled toward the faceplate; the torso
    tips forward to read it (spine pitch: the helmet can't nod) and leans in a little while the wrist turns the gauge
    `read` further to the eyes, then the arm lowers back. A hanging arm stays `plumb` of the way vertical while the
    torso tips, so relative to the chest it swings forward. See gauge_pose for the arm parameters; the corselet keeps
    the forearm at least ~0.31 m in front of the shoulder.
    (A knock on the glass with the right hand was tried and dropped: the idle carries the right shoulder ~12 cm back,
    and in front of the chest the corselet leaves no room, so the right forearm crossed the corselet and the left fist.)"""
    frames = overlay_base(rig, idle, duration)
    i0 = idle[0]
    tgt, roll = gauge_pose(rig, {k: v.copy() for k, v in i0.items()}, wrist, pole, face)
    reading, roll_read = gauge_pose(rig, {k: v.copy() for k, v in i0.items()}, wrist, pole, face + read)
    log("idle gauge: forearm roll %.1f deg (%.1f reading)" % (roll, roll_read))
    for i, b in enumerate(frames):
        t = i / FPS
        p = pitch * key_track(pitch_keys, t)
        if abs(p) > 1e-9:
            turn_spine(rig, b, pitch=[p * s for s in shares])
        r = key_track(read_keys, t)
        w = {bone: key_track(keys, t) for bone, keys in arm_keys.items()}
        for bone, wb in w.items():
            if abs(wb) > 1e-9:
                b[bone] = blend_local(i0[bone], blend_local(tgt[bone], reading[bone], r), wb)
        if plumb and abs(p) > 1e-9:
            lat = horizontal(bone_axis(rig, rig.fk(b), "spine_03", LEFT))
            for side, hang in (("r", 1.0), ("l", 1.0 - smooth01(w["upperarm_l"]))):    # the raised arm is held
                a = -plumb * p * hang
                if abs(a) > 1e-9:
                    edit_bone(rig, b, f"upperarm_{side}", lambda m, q, s=side, a=a: rotate_about(m, q[f"upperarm_{s}"].translation.copy(), lat, a))
    return frames
