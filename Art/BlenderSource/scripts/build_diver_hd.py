"""Build the HD diver (playtest pass D2 + B2): a Mark V hard-hat diver on the Quaternius UAL skeleton (CC0), with
baked 2K PBR maps, three LODs, a first-person arms mesh and the processed animation set.

Sources (CC0, see Art/AnimSource/Quaternius/README.md):
  - UAL1/UAL2 Standard GLBs: skeleton, mannequin body (base for the suit) and the animation clips.
  - Scanned material sets in Assets/Art/Textures/PBR (canvas, rubber, leather, brass, verdigris), baked down.

Blender space (glTF import): Z up, the character faces -Y, its left is +X. The FBX export maps this to Unity
(forward +Z, up +Y), like the original rig_diver.py.

Run: blender -b --factory-startup -P build_diver_hd.py -- [stage]
  stage = preview  (geometry only, renders review stills)
          all      (geometry, bake, animations, export)  [default]
"""
import json
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blib  # noqa: E402

ROOT = blib.ROOT
RAW = os.path.join(ROOT, "Art", "AnimSource", "Quaternius", "raw")
UAL1 = os.path.join(RAW, "UAL1_Standard.glb")
UAL2 = os.path.join(RAW, "UAL2_Standard.glb")
UAL1_RM = os.path.join(RAW, "UAL1_Standard_RM.glb")
UAL2_RM = os.path.join(RAW, "UAL2_Standard_RM.glb")
PBR = os.path.join(ROOT, "Assets", "Art", "Textures", "PBR")
OUT_DIR = os.path.join(ROOT, "Assets", "Art", "Characters", "DiverHD")
PREVIEW = os.path.join(blib.PREVIEW_DIR, "diver_hd")
FPS = 60          # 60 Hz keys: between 30 Hz keys the interpolated joint rotations let planted feet drift (B2 loop 4)

STAGE = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv and len(sys.argv) > sys.argv.index("--") + 1 else "all"


def log(*a):
    print("[DIVER]", *a, flush=True)


# ----------------------------------------------------------------------------------------------------------------------
# Import
# ----------------------------------------------------------------------------------------------------------------------

def import_ual():
    """UAL1 armature + mannequin, plus UAL2's actions retargeted by name (same skeleton)."""
    blib.reset_scene()
    sc = bpy.context.scene
    sc.render.fps = FPS
    bpy.ops.import_scene.gltf(filepath=UAL1)
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    arm.name = "Diver_Armature"
    body = bpy.data.objects["Mannequin"]
    for o in list(bpy.data.objects):
        if o not in (arm, body):
            bpy.data.objects.remove(o, do_unlink=True)
    for a in bpy.data.actions:
        a["src"] = "UAL1"
    before = set(bpy.data.actions)
    bpy.ops.import_scene.gltf(filepath=UAL2)
    for o in list(bpy.data.objects):
        if o not in (arm, body):
            bpy.data.objects.remove(o, do_unlink=True)
    for a in set(bpy.data.actions) - before:
        if a.name.startswith("A_TPose"):
            bpy.data.actions.remove(a)
            continue
        a["src"] = "UAL2"
    for a in list(bpy.data.actions):    # (a snapshot: renaming re-sorts bpy.data.actions)
        a.use_fake_user = True          # UAL2's actions lose their armature above; keep them in the saved .blend
        a.name = "UAL_" + a.name        # never collide with the runtime clip names
    arm.animation_data_create()
    arm.animation_data.action = None
    for pb in arm.pose.bones:
        pb.matrix_basis.identity()
    log("actions", len(bpy.data.actions))
    return arm, body


def bone_head(arm, name):
    return arm.matrix_world @ arm.data.bones[name].head_local


def bone_tail(arm, name):
    return arm.matrix_world @ arm.data.bones[name].tail_local


# ----------------------------------------------------------------------------------------------------------------------
# Suit body: a watertight canvas suit grown from the mannequin
# ----------------------------------------------------------------------------------------------------------------------

def vgroup_weights(obj):
    """(n_verts, n_groups) dense weight matrix and the group names."""
    names = [g.name for g in obj.vertex_groups]
    w = np.zeros((len(obj.data.vertices), len(names)), np.float32)
    for v in obj.data.vertices:
        for g in v.groups:
            w[v.index, g.group] = g.weight
    return w, names


def region_weight(w, names, prefixes):
    idx = [i for i, n in enumerate(names) if any(n.startswith(p) for p in prefixes)]
    return w[:, idx].sum(1) if idx else np.zeros(len(w), np.float32)


def b2u(p):
    """Blender -> Unity space (inverse of blib.u2b)."""
    return Vector((-p[0], p[2], -p[1]))


def nearest_segment_params(co, segs):
    """For points co (N,3) and bone segments [(a, b)], the index of the nearest segment, t along it and the distance."""
    best_d = np.full(len(co), np.inf)
    best_i = np.zeros(len(co), np.int32)
    best_t = np.zeros(len(co))
    for i, (a, b) in enumerate(segs):
        a = np.array(a)
        b = np.array(b)
        ab = b - a
        t = np.clip(((co - a) @ ab) / max(1e-9, ab @ ab), 0.0, 1.0)
        d = np.linalg.norm(co - (a + t[:, None] * ab), axis=1)
        m = d < best_d
        best_d[m], best_i[m], best_t[m] = d[m], i, t[m]
    return best_i, best_t, best_d


LIMBS = ["thigh_l", "calf_l", "thigh_r", "calf_r", "upperarm_l", "lowerarm_l", "upperarm_r", "lowerarm_r",
         "pelvis", "spine_01", "spine_02", "spine_03"]


def build_suit(arm, body):
    """Duplicate the mannequin, voxel-remesh it into one smooth shell, cut away the head, hands and feet (helmet,
    gloves and boots replace them), wash out the anatomy, inflate it into a baggy suit and add drape folds."""
    me = body.data.copy()
    suit = bpy.data.objects.new("Suit", me)
    bpy.context.scene.collection.objects.link(suit)
    suit.matrix_world = body.matrix_world.copy()
    suit.vertex_groups.clear()
    suit.data.materials.clear()

    # Merge the doll's closed segments and joint rings into one shell: voxel-remesh the whole (watertight) mannequin.
    bpy.context.view_layer.objects.active = suit
    for o in bpy.context.selected_objects:
        o.select_set(False)
    suit.select_set(True)
    me.remesh_voxel_size = 0.011
    me.remesh_voxel_adaptivity = 0.0
    bpy.ops.object.voxel_remesh()
    log("suit remesh verts", len(me.vertices))

    # Cut away the head, hands and feet (helmet, gloves and boots replace them), using the nearest mannequin weights.
    w, names = vgroup_weights(body)
    head = region_weight(w, names, ("Head", "neck_01"))
    hands = region_weight(w, names, ("hand_", "index_", "middle_", "ring_", "pinky_", "thumb_"))
    feet = region_weight(w, names, ("foot_", "ball_"))
    from mathutils.kdtree import KDTree
    src = body.data.vertices
    kd = KDTree(len(src))
    for v in src:
        kd.insert(v.co, v.index)
    kd.balance()
    bm = bmesh.new()
    bm.from_mesh(me)
    kill = []
    for v in bm.verts:
        _, i, _ = kd.find(v.co)
        if head[i] > 0.5 or hands[i] > 0.5 or feet[i] > 0.5:
            kill.append(v)
    bmesh.ops.delete(bm, geom=kill, context="VERTS")
    bm.to_mesh(me)
    bm.free()
    me.update()

    # Wash out the mannequin's anatomy (pecs, abs, segment rims): fabric hangs over the body, it doesn't cling.
    lap = suit.modifiers.new("wash", "LAPLACIANSMOOTH")
    lap.iterations = 12
    lap.lambda_factor = 1.2
    lap.use_volume_preserve = True
    bpy.ops.object.modifier_apply(modifier=lap.name)

    # Inflate per body part (torso and thighs bag out, forearms and calves are laced tighter) and add fabric folds
    # measured along each limb's bone: soft drape waves, bunching above the boots, at the knees and elbows, and
    # under the belt.
    segs = [(bone_head(arm, n)[:], bone_tail(arm, n)[:]) for n in LIMBS]
    co = np.array([v.co[:] for v in me.vertices])
    nrm = np.array([v.normal[:] for v in me.vertices])
    seg_i, t, _ = nearest_segment_params(co, segs)
    name = np.array(LIMBS)[seg_i]
    base = {"thigh": 0.030, "calf": 0.018, "upperarm": 0.024, "lowerarm": 0.014, "pelvis": 0.032, "spine_01": 0.036,
            "spine_02": 0.034, "spine_03": 0.022}
    infl = np.array([base[next(k for k in base if n.startswith(k))] for n in name])
    # Angle around the limb (stable reference: world forward), for fold phase variation.
    ang = np.zeros(len(co))
    for i, (a, b) in enumerate(segs):
        m = seg_i == i
        if not m.any():
            continue
        ax = np.array(b) - np.array(a)
        ax /= np.linalg.norm(ax)
        ref = np.array((0.0, -1.0, 0.0)) if abs(ax[1]) < 0.9 else np.array((0.0, 0.0, 1.0))
        r1 = ref - ax * (ref @ ax)
        r1 /= np.linalg.norm(r1)
        r2 = np.cross(ax, r1)
        d = co[m] - np.array(a)
        ang[m] = np.arctan2(d @ r2, d @ r1)
    rng = np.random.default_rng(7)
    phase = rng.uniform(0, 2 * np.pi, len(LIMBS))[seg_i]
    limb = np.array([n.startswith(("thigh", "calf", "upperarm", "lowerarm")) for n in name])
    folds = limb * 0.0045 * np.sin(2 * np.pi * t * 4.5 + 1.4 * np.sin(ang * 2.0 + phase) + phase)
    folds += limb * 0.0025 * np.sin(ang * 5.0 + t * 7.0 + phase)
    lower = np.array([n.startswith(("calf", "lowerarm")) for n in name])
    upper = np.array([n.startswith(("thigh", "upperarm")) for n in name])
    bunch = lower * np.exp(-((t - 0.92) / 0.12) ** 2) + lower * np.exp(-(t / 0.12) ** 2) + upper * np.exp(-((t - 1.0) / 0.15) ** 2)
    folds += bunch * 0.008 * np.sin(2 * np.pi * t * 11.0 + 0.9 * np.sin(ang * 1.5 + phase))
    infl += bunch * 0.006
    z = co[:, 2]
    waist = np.exp(-((z - 1.0) / 0.07) ** 2) * ~limb
    folds += waist * 0.006 * np.sin(z * 140.0 + 1.2 * np.sin(ang * 3.0))
    co = co + nrm * (infl + folds)[:, None]
    for v, c in zip(me.vertices, co):
        v.co = Vector(c)
    smooth = suit.modifiers.new("relax", "SMOOTH")
    smooth.factor = 0.4
    smooth.iterations = 2
    bpy.ops.object.modifier_apply(modifier=smooth.name)
    dec = suit.modifiers.new("decimate", "DECIMATE")
    dec.ratio = min(1.0, 22000 / max(1, 2 * len(me.polygons)))
    bpy.ops.object.modifier_apply(modifier=dec.name)
    for p in me.polygons:
        p.use_smooth = True
    log("suit polys", len(me.polygons))
    return suit


# ----------------------------------------------------------------------------------------------------------------------
# Gloves: the mannequin's hands at a finer remesh, thickened into vulcanised rubber with flared gauntlet cuffs
# ----------------------------------------------------------------------------------------------------------------------

def build_gloves(arm, body):
    me = body.data.copy()
    g = bpy.data.objects.new("Gloves", me)
    bpy.context.scene.collection.objects.link(g)
    g.matrix_world = body.matrix_world.copy()
    g.vertex_groups.clear()
    g.data.materials.clear()
    for o in bpy.context.selected_objects:
        o.select_set(False)
    bpy.context.view_layer.objects.active = g
    g.select_set(True)
    me.remesh_voxel_size = 0.004
    me.remesh_voxel_adaptivity = 0.0
    bpy.ops.object.voxel_remesh()
    w, names = vgroup_weights(body)
    hands = region_weight(w, names, ("hand_", "index_", "middle_", "ring_", "pinky_", "thumb_"))
    from mathutils.kdtree import KDTree
    kd = KDTree(len(body.data.vertices))
    for v in body.data.vertices:
        kd.insert(v.co, v.index)
    kd.balance()
    wrist_l = bone_head(arm, "hand_l")
    wrist_r = bone_head(arm, "hand_r")
    bm = bmesh.new()
    bm.from_mesh(me)
    kill = []
    for v in bm.verts:
        _, i, _ = kd.find(v.co)
        # Keep the hands and 4 cm of wrist (the gauntlet covers the join with the sleeve).
        near_wrist = min(abs(v.co.x) - abs(wrist_l.x), 1.0) > -0.04 and abs(v.co.z - wrist_l.z) < 0.09
        if hands[i] < 0.5 and not near_wrist:
            kill.append(v)
    bmesh.ops.delete(bm, geom=kill, context="VERTS")
    bm.to_mesh(me)
    bm.free()
    disp = g.modifiers.new("thick", "DISPLACE")
    disp.strength = 0.0075
    disp.mid_level = 0.0
    bpy.ops.object.modifier_apply(modifier=disp.name)
    sm = g.modifiers.new("relax", "SMOOTH")
    sm.factor = 0.6
    sm.iterations = 6
    bpy.ops.object.modifier_apply(modifier=sm.name)
    dec = g.modifiers.new("decimate", "DECIMATE")
    dec.ratio = min(1.0, 5000 / max(1, 2 * len(me.polygons)))
    bpy.ops.object.modifier_apply(modifier=dec.name)
    for p in me.polygons:
        p.use_smooth = True
    me.materials.append(mat("DV_Rubber"))

    # Gauntlet cuffs: flared rubber over the sleeve end (arms are along X in the T-pose rest).
    mb = blib.MB("Cuffs")
    for wr in (wrist_l, wrist_r):
        side = 1.0 if wr.x > 0 else -1.0     # Blender +X = character's left
        a = b2u(wr + Vector((-side * 0.13, 0, 0)))
        b = b2u(wr + Vector((-side * 0.005, 0, 0)))
        mb.cylinder(a[:], b[:], 0.064, "DV_Rubber", segments=20, caps=False, radius1=0.05)
        mb.torus(a[:], (b - a).normalized()[:], 0.064, 0.008, "DV_Rubber", seg_major=20, seg_minor=6)
    cuffs = mb.build(weighted=False)
    return g, cuffs


# ----------------------------------------------------------------------------------------------------------------------
# Boots: Mark V lead-soled boots with brass toe caps and leather straps
# ----------------------------------------------------------------------------------------------------------------------

def foot_frame(arm, side):
    """Unity-space ground point under the ankle and the foot's forward / right vectors in the rest pose."""
    ankle = b2u(bone_head(arm, f"foot_{side}"))
    ball = b2u(bone_head(arm, f"ball_{side}"))
    fwd = Vector((ball.x - ankle.x, 0.0, ball.z - ankle.z)).normalized()
    right = Vector((fwd.z, 0.0, -fwd.x))      # Unity is left-handed: right = (fz, 0, -fx) for a forward on the floor
    m = Matrix.Identity(4)
    m.col[0][:3] = right
    m.col[1][:3] = Vector((0, 1, 0))
    m.col[2][:3] = fwd
    m.col[3][:3] = Vector((ankle.x, 0.0, ankle.z))
    return m, fwd, right


BOOT_L0, BOOT_L1, BOOT_W = -0.115, 0.215, 0.135      # sole extent behind / ahead of the ankle, width
BOOT_SOLE = 0.035


def boot_outline(n=28):
    """Sole outline (x, z) in the foot frame: a rounded rectangle, wider at the ball than at the heel."""
    L0, L1, W = BOOT_L0, BOOT_L1, BOOT_W
    pts = []
    for k in range(n):
        a = 2 * math.pi * k / n
        z = (L0 + L1) / 2 + (L1 - L0) / 2 * math.sin(a)
        half = W / 2 * (0.86 + 0.14 * math.sin(a))
        c = math.cos(a)
        pts.append((half * math.copysign(abs(c) ** 0.6, c), z))
    return pts


def build_boots(arm):
    mb = blib.MB("Boots")
    outline = boot_outline()
    mid = (BOOT_L0 + BOOT_L1) / 2
    for side in ("l", "r"):
        m, fwd, right = foot_frame(arm, side)
        # Lead sole: a 3.5 cm slab standing on the ground.
        # (+90 deg about X maps the outline's second coordinate to +Z/forward; the extrusion then runs down from the top.)
        mb.prism(outline, BOOT_SOLE, "DV_Lead", m=m @ blib.trs((0, BOOT_SOLE, 0)) @ Matrix.Rotation(math.radians(90), 4, "X"))
        # Upper: lofted rings from the sole rim to the ankle collar (the rings pull in and back toward the shin).
        spec = ((BOOT_SOLE, 0.98, 0.0, 1.0), (0.075, 0.96, 0.0, 0.97), (0.11, 0.85, -0.018, 0.80),
                (0.15, 0.64, -0.052, 0.50), (0.19, 0.55, -0.066, 0.37), (0.235, 0.53, -0.066, 0.35))
        rings = []
        for y, scale, zoff, zs in spec:
            rings.append([(Vector((x * scale, y, (z - mid) * zs + mid + zoff)), Vector((0, y, mid + zoff))) for x, z in outline])
        n = len(outline)
        for k in range(len(rings) - 1):
            for i in range(n):
                j = (i + 1) % n
                q = [rings[k][i][0], rings[k][j][0], rings[k + 1][j][0], rings[k + 1][i][0]]
                c = sum(q, Vector()) / 4
                axis_c = (rings[k][i][1] + rings[k + 1][i][1]) / 2
                out = (c - axis_c)
                out.y = 0.0
                qw = [m @ p for p in q]
                mb.poly([p[:] for p in qw], "DV_Canvas", normal_u=(m.to_3x3() @ out.normalized())[:])
        # Brass toe cap: a half dome over the toes.
        cap = m @ blib.trs((0, BOOT_SOLE - 0.002, BOOT_L1 - 0.072)) @ Matrix.Diagonal((BOOT_W * 0.5, 0.062, 0.074, 1.0))
        prof = [(math.cos(math.pi / 2 * k / 8), math.sin(math.pi / 2 * k / 8)) for k in range(9)]
        mb.lathe(prof, "DV_Brass", segments=14, m=cap, a0=0.0, a1=math.pi)
        # Two leather straps: across the instep and around the ankle collar.
        for y, sc_, zs, zoff in ((0.10, 0.90, 0.86, -0.012), (0.205, 0.565, 0.37, -0.066)):
            pts = [m @ Vector((x * sc_, y, (z - mid) * zs + mid + zoff)) for x, z in outline]
            pts.append(pts[0])
            mb.sweep([(-0.003, -0.013), (0.005, -0.013), (0.005, 0.013), (-0.003, 0.013)], [p[:] for p in pts], "DV_Leather", closed=False, caps=False)
    return mb.build(weighted=False)


# ----------------------------------------------------------------------------------------------------------------------
# Helmet: Mark V copper bonnet, corselet (breastplate), brails, wing nuts, ports, valves and the lamp
# ----------------------------------------------------------------------------------------------------------------------

def build_helmet(arm):
    neck = b2u(bone_head(arm, "neck_01"))
    head = b2u(bone_head(arm, "Head"))
    sh_l = b2u(bone_head(arm, "upperarm_l"))
    cx, cz = 0.0, (neck.z + head.z) / 2 + 0.005
    ring_y = neck.y + 0.035                      # bonnet/corselet joint, just above the base of the neck
    mb = blib.MB("Helmet")
    # Bonnet: lathe profile (radius, height) around +Y, bottom ring -> crown.
    R = 0.192
    prof = [(0.150, 0.0), (0.158, 0.012), (0.176, 0.045), (0.188, 0.09), (R, 0.15), (0.188, 0.21), (0.176, 0.26),
            (0.152, 0.305), (0.118, 0.340), (0.076, 0.364), (0.0, 0.374)]
    bon = blib.trs((cx, ring_y, cz))
    mb.lathe(prof, "DV_Copper", segments=40, m=bon)
    # Neck ring (bonnet/corselet joint) and its locking lug.
    mb.torus((cx, ring_y + 0.004, cz), (0, 1, 0), 0.157, 0.012, "DV_Brass", seg_major=40, seg_minor=8)
    mb.box((cx, ring_y + 0.01, cz - 0.165), (0.05, 0.03, 0.03), "DV_Brass", bevel=0.006)
    # Ports: front (hinged faceplate), left and right (barred), top (small, barred).
    centre = Vector((cx, ring_y + 0.15, cz))

    def port(direction, r_glass, bars, rim=0.018, wingnut=False):
        d = Vector(direction).normalized()
        c = centre + d * (R - 0.006)
        mb.ring(c[:], d[:], r_glass + rim, r_glass - 0.004, 0.03, "DV_Brass", segments=32)
        mb.ring((c + d * 0.012)[:], d[:], r_glass + rim * 0.55, r_glass, 0.012, "DV_Brass", segments=32)
        g = c + d * 0.006
        mb.cylinder((g - d * 0.004)[:], (g + d * 0.002)[:], r_glass, "DV_Glass", segments=32, caps=True)
        up = Vector((0, 1, 0)) if abs(d.y) < 0.9 else Vector((0, 0, 1))
        side = up.cross(d).normalized()
        upv = d.cross(side).normalized()
        for k in range(bars):
            off = (k - (bars - 1) / 2) * (2 * r_glass / (bars + 1))
            span = math.sqrt(max(0.0, r_glass ** 2 - off ** 2)) + rim * 0.4
            p0 = c + d * 0.02 + side * off - upv * span
            p1 = c + d * 0.02 + side * off + upv * span
            mb.cylinder(p0[:], p1[:], 0.0055, "DV_Brass", segments=8)
        if wingnut:
            hinge = c + d * 0.02 - upv * (r_glass + rim * 0.9)
            mb.cylinder((hinge - side * 0.03)[:], (hinge + side * 0.03)[:], 0.008, "DV_Brass", segments=10)
            nut = c + d * 0.02 + upv * (r_glass + rim)
            mb.box(nut[:], (0.05, 0.018, 0.012), "DV_Brass", bevel=0.004)
        # Bolt heads around the rim.
        for k in range(8):
            a = 2 * math.pi * (k + 0.5) / 8
            p = c + d * 0.016 + (side * math.cos(a) + upv * math.sin(a)) * (r_glass + rim * 0.55)
            mb.cylinder(p[:], (p + d * 0.008)[:], 0.0055, "DV_Brass", segments=6)

    port((0, 0, 1), 0.083, 0, wingnut=True)
    port((-1, 0.05, 0.25), 0.062, 3)
    port((1, 0.05, 0.25), 0.062, 3)
    port((0, 1, 0.35), 0.042, 2)
    # Air inlet gooseneck (back), exhaust valve (right front), spitcock (left front).
    back = centre + Vector((0, 0.06, -R))
    mb.tube([(back + Vector((0.02, 0, 0.0)))[:], (back + Vector((0.02, 0.05, -0.05)))[:], (back + Vector((0.02, 0.11, -0.06)))[:]], 0.018, "DV_Brass", segments=12, bend=0.03)
    ex = centre + Vector((0.155, -0.07, 0.11))
    mb.cylinder(ex[:], (ex + Vector((0.035, -0.01, 0.02)))[:], 0.026, "DV_Brass", segments=16)
    mb.cylinder((ex + Vector((0.035, -0.01, 0.02)))[:], (ex + Vector((0.045, -0.012, 0.025)))[:], 0.03, "DV_Brass", segments=16)
    sp = centre + Vector((-0.17, -0.05, 0.10))
    mb.cylinder(sp[:], (sp + Vector((-0.03, 0, 0.012)))[:], 0.009, "DV_Brass", segments=10)
    # Helmet lamp on the right side, forward-facing (the HelmetLamp light sits on the camera pivot).
    lamp = centre + Vector((0.19, 0.08, 0.02))
    mb.box((lamp + Vector((-0.01, 0, -0.02)))[:], (0.03, 0.035, 0.05), "DV_Brass", bevel=0.006)
    mb.cylinder((lamp + Vector((0.03, 0.03, -0.04)))[:], (lamp + Vector((0.03, 0.03, 0.06)))[:], 0.034, "DV_Brass", segments=20, caps=False)
    mb.cylinder((lamp + Vector((0.03, 0.03, 0.055)))[:], (lamp + Vector((0.03, 0.03, 0.062)))[:], 0.030, "DV_LampLens", segments=20)
    mb.torus((lamp + Vector((0.03, 0.03, 0.06)))[:], (0, 0, 1), 0.034, 0.005, "DV_Brass", seg_major=20, seg_minor=6)

    # Corselet: a dome from the neck ring flaring over the shoulders, rim lower at the chest and back.
    sw = abs(sh_l.x) + 0.085                     # half width over the shoulders
    depth = 0.205
    n_a, n_s = 48, 9
    grid = []
    for i in range(n_a):
        a = 2 * math.pi * i / n_a
        ca, sa = math.cos(a), math.sin(a)        # a = 0 -> +X (right), pi/2 -> +Z (front)
        rim_y = ring_y - 0.095 - 0.12 * abs(sa) ** 1.6 - 0.02 * (sa < 0)
        row = []
        for k in range(n_s):
            s = k / (n_s - 1)
            rx = 0.152 + (sw - 0.152) * math.sin(s * math.pi / 2) ** 0.85
            rz = 0.152 + (depth - 0.152) * math.sin(s * math.pi / 2) ** 0.85
            y = ring_y - (ring_y - rim_y) * s ** 1.5 + 0.008 * math.sin(s * math.pi)
            row.append(Vector((cx + rx * ca, y, cz + rz * sa)))
        grid.append(row)
    for i in range(n_a):
        j = (i + 1) % n_a
        for k in range(n_s - 1):
            q = [grid[i][k], grid[j][k], grid[j][k + 1], grid[i][k + 1]]
            c = sum(q, Vector()) / 4
            out = Vector((c.x - cx, 0.25, c.z - cz)).normalized()
            mb.poly([p[:] for p in q], "DV_Copper", normal_u=out[:])
    # Rubber collar showing under the rim, then the brails (brass strips) clamped over it with studs and wing nuts.
    rim = [grid[i][-1] for i in range(n_a)] + [grid[0][-1]]
    mb.sweep([(-0.004, -0.022), (0.012, -0.022), (0.012, 0.002), (-0.004, 0.002)], [(p + Vector((0, -0.006, 0)))[:] for p in rim], "DV_Rubber", closed=False, caps=False, up=(0, 1, 0))
    mb.sweep([(-0.002, -0.004), (0.016, -0.004), (0.016, 0.014), (-0.002, 0.014)], [(p + Vector((0, -0.012, 0)))[:] for p in rim], "DV_Brass", closed=False, caps=False, up=(0, 1, 0))
    for i in range(0, n_a, 4):
        p = grid[i][-1] + Vector((0, -0.006, 0))
        out = Vector((p.x - cx, 0, p.z - cz)).normalized()
        mb.cylinder(p[:], (p + out * 0.022)[:], 0.006, "DV_Brass", segments=8)
        nut = p + out * 0.02
        tang = Vector((0, 1, 0)).cross(out).normalized()
        mb.box(nut[:], (0.008, 0.012, 0.012), "DV_Brass", m=Matrix.Identity(4))
        mb.cylinder((nut - tang * 0.022)[:], (nut + tang * 0.022)[:], 0.0045, "DV_Brass", segments=6)
    # Dark lining inside the bonnet, so the faceplate shows depth rather than the back faces of the shell.
    mb.lathe([(0.0, 0.02), (0.14, 0.03), (0.17, 0.15), (0.14, 0.30), (0.0, 0.34)], "DV_Lining", segments=20, m=bon)
    return mb.build(weighted=False)


# ----------------------------------------------------------------------------------------------------------------------
# Belt, lead weights, knife, backpack cylinders and air hose
# ----------------------------------------------------------------------------------------------------------------------

def section_ellipse(obj, y_unity, band=0.02):
    """Half extents (x, z) and centre of a mesh's horizontal section at a Unity height."""
    pts = [b2u(obj.matrix_world @ v.co) for v in obj.data.vertices]
    sel = [p for p in pts if abs(p.y - y_unity) < band]
    xs = [p.x for p in sel]
    zs = [p.z for p in sel]
    cxx, czz = (max(xs) + min(xs)) / 2, (max(zs) + min(zs)) / 2
    return (max(xs) - min(xs)) / 2, (max(zs) - min(zs)) / 2, cxx, czz


def build_gear(arm, suit):
    mb = blib.MB("Gear")
    y = 1.0
    hx, hz, cxx, czz = section_ellipse(suit, y)
    path = []
    for k in range(49):
        a = 2 * math.pi * k / 48
        path.append((cxx + (hx + 0.006) * math.cos(a), y, czz + (hz + 0.006) * math.sin(a)))
    mb.sweep([(-0.002, -0.032), (0.009, -0.032), (0.009, 0.032), (-0.002, 0.032)], path, "DV_Leather", closed=False, caps=False)
    # Buckle (front) and four lead weights (front and back pairs).
    mb.box((cxx, y, czz + hz + 0.016), (0.07, 0.06, 0.012), "DV_Brass", bevel=0.004)
    for a_deg in (55, 125, 235, 305):
        a = math.radians(a_deg)
        p = Vector((cxx + (hx + 0.02) * math.cos(a), y - 0.01, czz + (hz + 0.02) * math.sin(a)))
        out = Vector((math.cos(a) * hz, 0, math.sin(a) * hx)).normalized()
        m = Matrix.Identity(4)
        m.col[2][:3] = out
        m.col[1][:3] = Vector((0, 1, 0))
        m.col[0][:3] = Vector((0, 1, 0)).cross(out)
        m.col[3][:3] = p
        mb.box((0, 0, 0), (0.105, 0.085, 0.032), "DV_Lead", m=m, bevel=0.008)
        mb.box((0, 0.047, 0.0), (0.05, 0.012, 0.018), "DV_Brass", m=m, bevel=0.003)
    # Knife in a brass scabbard on the right hip.
    a = math.radians(-20)
    hip = Vector((cxx + (hx + 0.025) * math.cos(a), y - 0.06, czz + (hz + 0.025) * math.sin(a)))
    mb.cylinder(hip[:], (hip + Vector((0.005, -0.22, 0.01)))[:], 0.022, "DV_Brass", segments=12, radius1=0.014)
    mb.cylinder((hip + Vector((0, 0.0, 0)))[:], (hip + Vector((0, 0.1, 0)))[:], 0.016, "DV_Leather", segments=10)
    mb.torus((hip + Vector((0, 0.1, 0)))[:], (0, 1, 0), 0.018, 0.005, "DV_Brass", seg_major=12, seg_minor=5)
    # Backpack: twin air cylinders on a harness plate, a manifold and the hose to the gooseneck.
    hx2, hz2, cx2, cz2 = section_ellipse(suit, 1.22)
    back_z = cz2 - hz2 - 0.01
    plate_c = Vector((cx2, 1.21, back_z - 0.012))
    mb.box(plate_c[:], (0.26, 0.42, 0.018), "DV_Leather", bevel=0.006)
    for sx in (-0.072, 0.072):
        c0 = Vector((cx2 + sx, 0.99, back_z - 0.095))
        c1 = c0 + Vector((0, 0.46, 0))
        mb.cylinder(c0[:], c1[:], 0.072, "DV_Brass", segments=24, caps=False)
        mb.lathe([(0.0, 0.0), (0.04, 0.004), (0.065, 0.02), (0.072, 0.045)], "DV_Brass", segments=24, m=blib.trs(c1[:], (180, 0, 0)))
        mb.lathe([(0.072, 0.0), (0.065, 0.025), (0.04, 0.041), (0.0, 0.045)], "DV_Brass", segments=24, m=blib.trs(c1[:]))
        mb.cylinder((c1 + Vector((0, 0.04, 0)))[:], (c1 + Vector((0, 0.075, 0)))[:], 0.016, "DV_Brass", segments=10)
        for hy in (1.06, 1.36):
            mb.torus((cx2 + sx, hy, back_z - 0.095), (0, 1, 0), 0.075, 0.006, "DV_Leather", seg_major=24, seg_minor=5)
    man = Vector((cx2, 1.53, back_z - 0.095))
    mb.cylinder((man - Vector((0.1, 0, 0)))[:], (man + Vector((0.1, 0, 0)))[:], 0.02, "DV_Brass", segments=12)
    mb.cylinder((man + Vector((0.0, 0.0, 0.0)))[:], (man + Vector((0, 0.035, 0)))[:], 0.026, "DV_Brass", segments=14)
    ring_y = b2u(bone_head(arm, "neck_01")).y + 0.035
    goose = Vector((0.02, ring_y + 0.15 + 0.11, (b2u(bone_head(arm, "neck_01")).z + b2u(bone_head(arm, "Head")).z) / 2 - 0.192 - 0.06))
    mb.tube([(man + Vector((0, 0.035, 0)))[:], (man + Vector((0.02, 0.12, -0.02)))[:], (goose + Vector((0, 0.06, -0.05)))[:], goose[:]], 0.019, "DV_Rubber", segments=12, bend=0.06, bend_steps=6)
    return mb.build(weighted=False)


# ----------------------------------------------------------------------------------------------------------------------
# Preview
# ----------------------------------------------------------------------------------------------------------------------

def flat_material(name, rgb, metal=0.0, rough=0.6):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*rgb, 1)
    b.inputs["Metallic"].default_value = metal
    b.inputs["Roughness"].default_value = rough
    return m


def previews(arm, objs, tag):
    sc = bpy.context.scene
    shots = [(None, 0, (0, 0.25, 1), "front"), (None, 0, (1, 0.25, 0.2), "side"), (None, 0, (-0.4, 0.3, -1), "back"),
             ("UAL_Walk_Loop", 10, (0.8, 0.3, 0.7), "walk"), ("UAL_Idle_Loop", 20, (0.5, 0.2, 1), "idle")]
    files = []
    for act, fr, view, nm in shots:
        if act and act in bpy.data.actions:
            arm.animation_data.action = bpy.data.actions[act]
        else:
            arm.animation_data.action = None
            for pb in arm.pose.bones:
                pb.matrix_basis.identity()
        sc.frame_set(fr)
        p = os.path.join(PREVIEW, f"{tag}_{nm}.png")
        blib.render_preview(p, objects=objs, size=(520, 760), view=view, lens=55, margin=1.02)
        files.append(p)
    arm.animation_data.action = None
    return files


PREVIEW_COLORS = {
    "DV_Canvas": ((0.30, 0.25, 0.17), 0.0, 0.85), "DV_Rubber": ((0.035, 0.03, 0.028), 0.0, 0.55),
    "DV_Copper": ((0.62, 0.30, 0.16), 1.0, 0.38), "DV_Brass": ((0.72, 0.52, 0.22), 1.0, 0.32),
    "DV_Leather": ((0.18, 0.10, 0.05), 0.0, 0.6), "DV_Lead": ((0.25, 0.25, 0.27), 1.0, 0.65),
    "DV_Glass": ((0.02, 0.04, 0.045), 0.0, 0.05), "DV_Lining": ((0.01, 0.01, 0.01), 0.0, 0.9),
    "DV_LampLens": ((0.9, 0.85, 0.7), 0.0, 0.1),
}


def mat(name):
    rgb, metal, rough = PREVIEW_COLORS[name]
    return flat_material(name, rgb, metal, rough)


def rigid_bind(obj, arm, weights):
    """Bind a mesh to the armature with fixed weights for every vertex: weights = {bone: w}."""
    for b, w in weights.items():
        g = obj.vertex_groups.new(name=b)
        g.add(list(range(len(obj.data.vertices))), w, "REPLACE")
    obj.parent = arm
    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = arm


def bind_by_height(obj, arm, table):
    """Weights blended by Unity height: table = [(y, {bone: w}), ...] sorted by y."""
    ys = [t[0] for t in table]
    bones = sorted({b for _, d in table for b in d})
    groups = {b: obj.vertex_groups.new(name=b) for b in bones}
    for v in obj.data.vertices:
        y = b2u(obj.matrix_world @ v.co).y
        for b in bones:
            w = float(np.interp(y, ys, [d.get(b, 0.0) for _, d in table]))
            if w > 1e-4:
                groups[b].add([v.index], w, "REPLACE")
    obj.parent = arm
    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = arm


def bind_boots(obj, arm):
    """Each boot follows its foot; the part ahead of the ball joint bends with the toes (lead soles flex a little)."""
    gl = {b: obj.vertex_groups.new(name=b) for b in ("foot_l", "ball_l", "foot_r", "ball_r")}
    for v in obj.data.vertices:
        p = b2u(obj.matrix_world @ v.co)
        side = "l" if p.x < 0 else "r"
        ball = b2u(bone_head(arm, f"ball_{side}"))
        t = float(np.clip((p.z - (ball.z - 0.02)) / 0.06, 0.0, 1.0))
        gl[f"foot_{side}"].add([v.index], 1.0 - t, "REPLACE")
        if t > 0:
            gl[f"ball_{side}"].add([v.index], t, "REPLACE")
    obj.parent = arm
    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = arm


def auto_bind(objs, arm):
    for o in bpy.context.selected_objects:
        o.select_set(False)
    for o in objs:
        o.select_set(True)
    arm.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.parent_set(type="ARMATURE_AUTO")


def apply_materials(obj):
    for i, m in enumerate(obj.data.materials):
        if m and m.name in PREVIEW_COLORS:
            obj.data.materials[i] = mat(m.name)


def build_all():
    arm, body = import_ual()
    suit = build_suit(arm, body)
    suit.data.materials.append(mat("DV_Canvas"))
    gloves, cuffs = build_gloves(arm, body)
    boots = build_boots(arm)
    helmet = build_helmet(arm)
    gear = build_gear(arm, suit)
    for o in (cuffs, boots, helmet, gear):
        apply_materials(o)
    auto_bind([suit, gloves], arm)
    rigid_bind(helmet, arm, {"spine_03": 1.0})
    bind_boots(boots, arm)
    # Cuffs ride the forearm; belt and weights the pelvis, the pack and hose the upper back.
    for o, table in ((cuffs, None), (gear, [(0.80, {"pelvis": 1.0}), (1.06, {"pelvis": 1.0}), (1.12, {"spine_02": 1.0}), (2.0, {"spine_03": 1.0})])):
        if table:
            bind_by_height(o, arm, table)
    cl = cuffs.vertex_groups.new(name="lowerarm_l")
    cr = cuffs.vertex_groups.new(name="lowerarm_r")
    for v in cuffs.data.vertices:
        (cl if (cuffs.matrix_world @ v.co).x > 0 else cr).add([v.index], 1.0, "REPLACE")
    cuffs.parent = arm
    cuffs.modifiers.new("Armature", "ARMATURE").object = arm
    body.hide_render = True
    body.hide_set(True)
    parts = [suit, gloves, cuffs, boots, helmet, gear]
    log("tris", {o.name: blib.tri_count([o]) for o in parts})
    return arm, body, parts


# ----------------------------------------------------------------------------------------------------------------------
# Join, UV atlas, bake
# ----------------------------------------------------------------------------------------------------------------------

TEX_SIZE = 4096
ATLAS = "Atlas"
METALS = ("DV_Copper", "DV_Brass", "DV_Lead")


def use_gpu():
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    try:
        cp = bpy.context.preferences.addons["cycles"].preferences
        for t in ("OPTIX", "CUDA"):
            cp.compute_device_type = t
            cp.get_devices()
            devs = [d for d in cp.devices if d.type == t]
            if devs:
                for d in cp.devices:
                    d.use = d.type == t
                sc.cycles.device = "GPU"
                log("cycles on", t, devs[0].name)
                return
    except Exception as e:  # noqa: BLE001
        log("gpu unavailable:", e)
    sc.cycles.device = "CPU"


def join_parts(arm, parts):
    for o in bpy.context.selected_objects:
        o.select_set(False)
    for o in parts:
        o.select_set(True)
        for m in list(o.modifiers):
            if m.type != "ARMATURE":
                bpy.context.view_layer.objects.active = o
                bpy.ops.object.modifier_apply(modifier=m.name)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    diver = parts[0]
    diver.name = "SK_DiverHD_LOD0"
    diver.data.name = "SK_DiverHD_LOD0"
    # One armature modifier only.
    mods = [m for m in diver.modifiers if m.type == "ARMATURE"]
    for m in mods[1:]:
        diver.modifiers.remove(m)
    mods[0].object = arm
    return diver


def unwrap_atlas(diver):
    me = diver.data
    for uv in list(me.uv_layers):
        me.uv_layers.remove(uv)
    me.uv_layers.new(name=ATLAS)
    glass = {i for i, m in enumerate(me.materials) if m and m.name == "DV_Glass"}
    bpy.context.view_layer.objects.active = diver
    bpy.ops.object.mode_set(mode="EDIT")
    bm = bmesh.from_edit_mesh(me)
    for f in bm.faces:
        f.select = f.material_index not in glass
    bmesh.update_edit_mesh(me)
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.0, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
    bpy.ops.uv.average_islands_scale()
    # More texels for the helmet and fittings (seen closest, highest frequency detail).
    bm = bmesh.from_edit_mesh(me)
    uvl = bm.loops.layers.uv.active
    boost = {i for i, m in enumerate(me.materials) if m and m.name in ("DV_Copper", "DV_Brass", "DV_Rubber", "DV_Leather", "DV_Lead", "DV_LampLens")}
    for f in bm.faces:
        if f.material_index in boost:
            for lp in f.loops:
                lp[uvl].uv *= 1.3
        if f.material_index in glass:
            for lp in f.loops:
                lp[uvl].uv = (0.999, 0.999)
    bmesh.update_edit_mesh(me)
    for f in bm.faces:
        f.select = f.material_index not in glass
    bmesh.update_edit_mesh(me)
    bpy.ops.uv.pack_islands(rotate=True, margin=0.0015, scale=True)
    bpy.ops.object.mode_set(mode="OBJECT")


def tex(path, non_color=False):
    img = bpy.data.images.load(path, check_existing=True)
    if non_color:
        img.colorspace_settings.name = "Non-Color"
    return img


def pbr_path(set_name, kind):
    for ext in ("png", "jpg"):
        p = os.path.join(PBR, set_name, f"T_PBR_{set_name}_{kind}.{ext}")
        if os.path.exists(p):
            return p
    raise FileNotFoundError(set_name + kind)


class NodeKit:
    """Small helper for building bake materials."""

    def __init__(self, mat_):
        mat_.use_nodes = True
        self.nt = mat_.node_tree
        self.nt.nodes.clear()
        self.out = self.node("ShaderNodeOutputMaterial")
        self.bsdf = self.node("ShaderNodeBsdfPrincipled")
        self.link(self.bsdf.outputs["BSDF"], self.out.inputs["Surface"])
        self.coord = self.node("ShaderNodeTexCoord")
        self.geo = self.node("ShaderNodeNewGeometry")
        self.uvmap = self.node("ShaderNodeUVMap")
        self.uvmap.uv_map = ATLAS

    def node(self, t, **kw):
        n = self.nt.nodes.new(t)
        for k, v in kw.items():
            setattr(n, k, v)
        return n

    def link(self, a, b):
        self.nt.links.new(a, b)

    def box_tex(self, path, tile, non_color=False):
        mp = self.node("ShaderNodeMapping")
        mp.inputs["Scale"].default_value = (1 / tile, 1 / tile, 1 / tile)
        self.link(self.coord.outputs["Object"], mp.inputs["Vector"])
        t = self.node("ShaderNodeTexImage", projection="BOX", projection_blend=0.3)
        t.image = tex(path, non_color)
        self.link(mp.outputs["Vector"], t.inputs["Vector"])
        return t

    def uv_tex(self, img):
        t = self.node("ShaderNodeTexImage")
        t.image = img
        self.link(self.uvmap.outputs["UV"], t.inputs["Vector"])
        return t

    def math(self, op, a, b=None, clamp=False):
        n = self.node("ShaderNodeMath", operation=op, use_clamp=clamp)
        for i, v in enumerate((a, b)):
            if v is None:
                continue
            if isinstance(v, (int, float)):
                n.inputs[i].default_value = v
            else:
                self.link(v, n.inputs[i])
        return n.outputs[0]

    def mix(self, fac, a, b, blend="MIX"):
        n = self.node("ShaderNodeMix", data_type="RGBA", blend_type=blend, clamp_result=True)
        for sock, v in ((n.inputs[0], fac), (n.inputs[6], a), (n.inputs[7], b)):
            if isinstance(v, (int, float)):
                sock.default_value = v
            elif isinstance(v, tuple):
                sock.default_value = (*v, 1.0) if len(v) == 3 else v
            else:
                self.link(v, sock)
        return n.outputs[2]

    def mixf(self, fac, a, b):
        n = self.node("ShaderNodeMix", data_type="FLOAT", clamp_result=True)
        for sock, v in ((n.inputs[0], fac), (n.inputs[2], a), (n.inputs[3], b)):
            if isinstance(v, (int, float)):
                sock.default_value = v
            else:
                self.link(v, sock)
        return n.outputs[0]

    def noise(self, scale, detail=4.0, roughness=0.6):
        n = self.node("ShaderNodeTexNoise")
        n.inputs["Scale"].default_value = scale
        n.inputs["Detail"].default_value = detail
        n.inputs["Roughness"].default_value = roughness
        self.link(self.coord.outputs["Object"], n.inputs["Vector"])
        return n.outputs["Fac"]

    def ramp(self, value, a, b):
        """Smooth 0..1 between thresholds a and b."""
        n = self.node("ShaderNodeMapRange", interpolation_type="SMOOTHSTEP")
        n.inputs["From Min"].default_value = a
        n.inputs["From Max"].default_value = b
        self.link(value, n.inputs["Value"])
        return n.outputs["Result"]

    def sep(self, color):
        n = self.node("ShaderNodeSeparateColor")
        self.link(color, n.inputs["Color"])
        return n

    def height(self):
        """Object-space Z (Blender up) of the rest pose."""
        s = self.node("ShaderNodeSeparateXYZ")
        self.link(self.coord.outputs["Object"], s.inputs["Vector"])
        return s

    def normal_from(self, ntex, strength=1.0):
        nm = self.node("ShaderNodeNormalMap")
        nm.inputs["Strength"].default_value = strength
        self.link(ntex.outputs["Color"], nm.inputs["Color"])
        return nm.outputs["Normal"]

    def finish(self, color, rough, metal, normal=None):
        for sock, v in ((self.bsdf.inputs["Base Color"], color), (self.bsdf.inputs["Roughness"], rough), (self.bsdf.inputs["Metallic"], metal)):
            if isinstance(v, (int, float)):
                sock.default_value = v
            elif isinstance(v, tuple):
                sock.default_value = (*v, 1.0)
            else:
                self.link(v, sock)
        if normal is not None:
            self.link(normal, self.bsdf.inputs["Normal"])


def patch_mask(k, centres, radius, soft=0.012):
    """1 inside rounded patches (object-space spheres flattened onto the surface), 0 outside."""
    acc = None
    for c in centres:
        d = k.node("ShaderNodeVectorMath", operation="DISTANCE")
        k.link(k.coord.outputs["Object"], d.inputs[0])
        d.inputs[1].default_value = c
        m = k.ramp(d.outputs["Value"], radius + soft, radius - soft)
        acc = m if acc is None else k.math("MAXIMUM", acc, m)
    return acc


def build_bake_materials(arm, ao_img):
    """Bake-time node trees for every DV_* material (Cycles), driven by the scanned PBR sets plus masks."""
    knee = [bone_head(arm, f"calf_{s}")[:] for s in ("l", "r")]
    knee = [(x, y - 0.075, z + 0.01) for x, y, z in knee]            # front of the knee (character faces -Y)
    elbow = [bone_head(arm, f"lowerarm_{s}")[:] for s in ("l", "r")]
    elbow = [(x, y + 0.05, z) for x, y, z in elbow]                  # back of the elbow
    for m in bpy.data.materials:
        if not m.name.startswith("DV_") or m.name == "DV_Glass":
            continue
        k = NodeKit(m)
        ao = k.uv_tex(ao_img).outputs["Color"] if ao_img else None
        aof = k.sep(ao).outputs["Red"] if ao is not None else 1.0
        cav = k.math("POWER", k.math("SUBTRACT", 1.0, aof), 1.5, clamp=True) if ao is not None else 0.0
        edge = k.ramp(k.geo.outputs["Pointiness"], 0.52, 0.6)
        if m.name == "DV_Canvas":
            bc = k.box_tex(pbr_path("Canvas", "BC"), 0.16)
            mas = k.box_tex(pbr_path("Canvas", "MAS"), 0.16, True)
            nt = k.box_tex(pbr_path("Canvas", "N"), 0.16, True)
            lum = k.node("ShaderNodeRGBToBW")
            k.link(bc.outputs["Color"], lum.inputs["Color"])
            # Worn, grimy canvas: darker than a clean khaki (the station's exposure is set for a dark, lamp-lit hall,
            # where a mid-grey suit read as cream; playtest B2 loop 6).
            base = k.mix(lum.outputs["Val"], (0.065, 0.055, 0.038), (0.205, 0.17, 0.115))
            z = k.height().outputs["Z"]
            n1 = k.noise(6.0, 6.0, 0.65)
            dirt = k.math("MULTIPLY", k.ramp(k.math("ADD", z, k.math("MULTIPLY", n1, 0.25)), 0.85, 0.30), 0.9, clamp=True)
            base = k.mix(dirt, base, (0.06, 0.05, 0.035))
            wet = k.ramp(k.math("ADD", z, k.math("MULTIPLY", k.noise(3.0), 0.12)), 0.42, 0.25)
            base = k.mix(k.math("MULTIPLY", wet, 0.45), base, (0.05, 0.04, 0.03), "MULTIPLY")
            stains = k.ramp(k.noise(2.2, 3.0, 0.5), 0.55, 0.7)
            base = k.mix(k.math("MULTIPLY", stains, 0.4), base, (0.07, 0.06, 0.042))
            pm = k.math("MAXIMUM", patch_mask(k, knee, 0.075), patch_mask(k, elbow, 0.06))
            leather = k.box_tex(pbr_path("Leather", "BC"), 0.25)
            lcol = k.mix(0.55, leather.outputs["Color"], (0.10, 0.065, 0.04), "MULTIPLY")
            base = k.mix(pm, base, lcol)
            base = k.mix(k.math("MULTIPLY", cav, 0.7), base, (0.03, 0.025, 0.02), "MULTIPLY")
            rough = k.math("SUBTRACT", 1.0, k.math("MULTIPLY", mas.outputs["Alpha"], 0.5))
            rough = k.mixf(wet, rough, 0.62)
            rough = k.mixf(pm, rough, 0.58)
            k.finish(base, rough, 0.0, k.normal_from(nt, 0.9))
        elif m.name in ("DV_Copper", "DV_Brass"):
            copper = m.name == "DV_Copper"
            bc = k.box_tex(pbr_path("Brass", "BC"), 0.35)
            nt = k.box_tex(pbr_path("Brass", "N"), 0.35, True)
            vbc = k.box_tex(pbr_path("Verdigris", "BC"), 0.3)
            lum = k.node("ShaderNodeRGBToBW")
            k.link(bc.outputs["Color"], lum.inputs["Color"])
            tone = (0.78, 0.36, 0.20) if copper else (0.80, 0.58, 0.26)
            dark = (0.30, 0.12, 0.06) if copper else (0.33, 0.22, 0.09)
            base = k.mix(k.math("POWER", lum.outputs["Val"], 0.7), dark, tone)
            tarnish = k.ramp(k.noise(4.0, 5.0, 0.6), 0.45, 0.75)
            base = k.mix(k.math("MULTIPLY", tarnish, 0.5), base, (0.20, 0.10, 0.06) if copper else (0.22, 0.16, 0.08))
            base = k.mix(k.math("MULTIPLY", edge, 0.6), base, (0.95, 0.55, 0.36) if copper else (0.95, 0.78, 0.42))
            verd = k.math("MULTIPLY", k.math("ADD", cav, k.math("MULTIPLY", k.ramp(k.noise(9.0), 0.62, 0.72), 0.5)), 0.9 if copper else 0.55, clamp=True)
            base = k.mix(verd, base, vbc.outputs["Color"])
            metal = k.math("SUBTRACT", 1.0, verd, clamp=True)
            rough = k.mixf(edge, k.mixf(tarnish, 0.36, 0.5), 0.22)
            rough = k.mixf(verd, rough, 0.75)
            k.finish(base, rough, metal, k.normal_from(nt, 0.6))
        elif m.name == "DV_Rubber":
            bc = k.box_tex(pbr_path("Rubber", "BC"), 0.3)
            nt = k.box_tex(pbr_path("Rubber", "N"), 0.3, True)
            base = k.mix(0.5, bc.outputs["Color"], (0.05, 0.045, 0.04), "MULTIPLY")
            base = k.mix(k.math("MULTIPLY", k.ramp(k.noise(5.0), 0.55, 0.7), 0.4), base, (0.10, 0.09, 0.075))
            k.finish(base, k.mixf(edge, 0.62, 0.45), 0.0, k.normal_from(nt, 0.7))
        elif m.name == "DV_Leather":
            bc = k.box_tex(pbr_path("Leather", "BC"), 0.3)
            nt = k.box_tex(pbr_path("Leather", "N"), 0.3, True)
            base = k.mix(0.6, bc.outputs["Color"], (0.12, 0.075, 0.045), "MULTIPLY")
            base = k.mix(k.math("MULTIPLY", edge, 0.5), base, (0.24, 0.16, 0.10))
            k.finish(base, k.mixf(edge, 0.55, 0.4), 0.0, k.normal_from(nt, 0.8))
        elif m.name == "DV_Lead":
            n1 = k.noise(14.0, 8.0, 0.7)
            base = k.mix(n1, (0.19, 0.19, 0.20), (0.33, 0.33, 0.35))
            base = k.mix(k.math("MULTIPLY", edge, 0.7), base, (0.55, 0.55, 0.57))
            base = k.mix(k.math("MULTIPLY", cav, 0.8), base, (0.08, 0.075, 0.07))
            k.finish(base, k.mixf(edge, 0.62, 0.38), 0.9)
        elif m.name == "DV_Lining":
            k.finish((0.012, 0.011, 0.01), 0.9, 0.0)
        elif m.name == "DV_LampLens":
            k.finish((0.92, 0.86, 0.70), 0.12, 0.0)


def bake_target(name, size, non_color):
    img = bpy.data.images.get(name) or bpy.data.images.new(name, size, size, alpha=False, float_buffer=False)
    if non_color:
        img.colorspace_settings.name = "Non-Color"
    return img


def set_bake_image(img):
    for m in bpy.data.materials:
        if not m.use_nodes or not m.name.startswith("DV_"):
            continue
        nt = m.node_tree
        n = nt.nodes.get("BAKE_TARGET") or nt.nodes.new("ShaderNodeTexImage")
        n.name = "BAKE_TARGET"
        n.image = img
        n.select = True
        nt.nodes.active = n


def bake(diver, kind, img, samples=1, **kw):
    sc = bpy.context.scene
    sc.cycles.samples = samples
    set_bake_image(img)
    for o in bpy.context.selected_objects:
        o.select_set(False)
    diver.select_set(True)
    bpy.context.view_layer.objects.active = diver
    sc.render.bake.margin = 24
    sc.render.bake.margin_type = "EXTEND"
    sc.render.bake.use_clear = True
    bpy.ops.object.bake(type=kind, uv_layer=ATLAS, **kw)
    log("baked", kind, img.name)


def img_array(img):
    a = np.empty(img.size[0] * img.size[1] * 4, np.float32)
    img.pixels.foreach_get(a)
    return a.reshape(img.size[1], img.size[0], 4)


def save_png(arr, path, non_color):
    h, w = arr.shape[:2]
    img = bpy.data.images.new(os.path.basename(path), w, h, alpha=True)
    if non_color:
        img.colorspace_settings.name = "Non-Color"
    img.pixels.foreach_set(arr.astype(np.float32).ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def route_to_emission(socket):
    """Show one Principled input as emission (exact values, no lighting) for an EMIT bake."""
    for m in bpy.data.materials:
        if not m.name.startswith("DV_") or m.name == "DV_Glass":
            continue
        nt = m.node_tree
        bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
        out = next(n for n in nt.nodes if n.type == "OUTPUT_MATERIAL")
        em = nt.nodes.get("BAKE_EMIT") or nt.nodes.new("ShaderNodeEmission")
        em.name = "BAKE_EMIT"
        for l in list(em.inputs["Color"].links):
            nt.links.remove(l)
        src = bsdf.inputs[socket]
        if src.is_linked:
            nt.links.new(src.links[0].from_socket, em.inputs["Color"])
        else:
            v = src.default_value
            em.inputs["Color"].default_value = tuple(v) if hasattr(v, "__len__") else (v, v, v, 1)
        nt.links.new(em.outputs["Emission"], out.inputs["Surface"])


def bake_all(arm, diver):
    use_gpu()
    sc = bpy.context.scene
    sc.cycles.use_denoising = False
    os.makedirs(OUT_DIR, exist_ok=True)
    # Pose: rest (bind) pose for the bake.
    arm.animation_data.action = None
    for pb in arm.pose.bones:
        pb.matrix_basis.identity()
    # 1. Ambient occlusion first: it drives cavity masks in the materials (verdigris, grime).
    build_bake_materials(arm, None)
    ao = bake_target("T_DiverHD_AO", TEX_SIZE, True)
    if sc.world is None:
        sc.world = bpy.data.worlds.new("BakeWorld")
    sc.world.light_settings.distance = 0.25          # AO reach: folds and joints, not whole limbs
    bake(diver, "AO", ao, samples=96)
    build_bake_materials(arm, ao)
    rough = bake_target("T_DiverHD_ROUGH", TEX_SIZE, True)
    bake(diver, "ROUGHNESS", rough, samples=4)
    nrm = bake_target("T_DiverHD_NRM", TEX_SIZE, True)
    bake(diver, "NORMAL", nrm, samples=4, normal_space="TANGENT")
    # Base colour and metallic go through an emission shader: Cycles' DIFFUSE colour pass is black on metals.
    col = bake_target("T_DiverHD_COL", TEX_SIZE, False)
    route_to_emission("Base Color")
    bake(diver, "EMIT", col, samples=4)
    metal = bake_target("T_DiverHD_METAL", TEX_SIZE, True)
    route_to_emission("Metallic")
    bake(diver, "EMIT", metal, samples=4)

    # Pack: base colour (AO folded in softly), OpenGL normal, MAS (metallic, AO, height 0.5, smoothness).
    a_col, a_ao, a_r, a_m, a_n = (img_array(i) for i in (col, ao, rough, metal, nrm))
    aoc = np.clip(a_ao[..., 0], 0, 1)
    base = a_col.copy()
    base[..., :3] *= (0.55 + 0.45 * aoc)[..., None]
    base[..., 3] = 1.0
    mas = np.zeros_like(a_col)
    mas[..., 0] = np.clip(a_m[..., 0], 0, 1)
    mas[..., 1] = 0.35 + 0.65 * aoc
    mas[..., 2] = 0.5
    mas[..., 3] = 1.0 - np.clip(a_r[..., 0], 0, 1)
    a_n[..., 3] = 1.0
    save_png(base, os.path.join(OUT_DIR, "T_DiverHD_BC.png"), False)
    save_png(a_n, os.path.join(OUT_DIR, "T_DiverHD_N.png"), True)
    save_png(mas, os.path.join(OUT_DIR, "T_DiverHD_MAS.png"), True)
    log("textures written", OUT_DIR)


def final_materials(diver):
    """Collapse to the two runtime materials: the baked atlas and the glass."""
    me = diver.data
    atlas = bpy.data.materials.get("M_DiverHD") or bpy.data.materials.new("M_DiverHD")
    glass = bpy.data.materials.get("M_DiverHD_Glass") or bpy.data.materials.new("M_DiverHD_Glass")
    gi = {i for i, m in enumerate(me.materials) if m and m.name.split(".")[0] == "DV_Glass"}
    log("final materials", [m.name if m else None for m in me.materials], "glass slots", sorted(gi),
        "glass faces", sum(1 for p in me.polygons if p.material_index in gi))
    # (materials.clear() would reset every face to slot 0: reuse slots 0 and 1, then drop the rest from the end.)
    glass_faces = [p.index for p in me.polygons if p.material_index in gi]
    while len(me.materials) < 2:
        me.materials.append(None)
    me.materials[0] = atlas
    me.materials[1] = glass
    for p in me.polygons:
        p.material_index = 0
    for i in glass_faces:
        me.polygons[i].material_index = 1
    while len(me.materials) > 2:
        me.materials.pop(index=len(me.materials) - 1)
    # Preview shading for the saved .blend.
    k = NodeKit(atlas)
    bc = k.uv_tex(tex(os.path.join(OUT_DIR, "T_DiverHD_BC.png")))
    nt = k.uv_tex(tex(os.path.join(OUT_DIR, "T_DiverHD_N.png"), True))
    mas = k.uv_tex(tex(os.path.join(OUT_DIR, "T_DiverHD_MAS.png"), True))
    s = k.sep(mas.outputs["Color"])
    k.finish(bc.outputs["Color"], k.math("SUBTRACT", 1.0, mas.outputs["Alpha"]), s.outputs["Red"], k.normal_from(nt, 1.0))
    g = NodeKit(glass)
    g.finish((0.02, 0.035, 0.04), 0.04, 0.0)


def make_lods(diver, arm):
    lods = [diver]
    for i, ratio in ((1, 0.42), (2, 0.14)):
        o = diver.copy()
        o.data = diver.data.copy()
        o.name = f"SK_DiverHD_LOD{i}"
        o.data.name = o.name
        bpy.context.scene.collection.objects.link(o)
        d = o.modifiers.new("lod", "DECIMATE")
        d.ratio = ratio
        d.use_collapse_triangulate = True
        # Decimate must run before the armature deform.
        o.modifiers.move(len(o.modifiers) - 1, 0)
        for x in bpy.context.selected_objects:
            x.select_set(False)
        bpy.context.view_layer.objects.active = o
        o.select_set(True)
        bpy.ops.object.modifier_apply(modifier="lod")
        lods.append(o)
    return lods


ARM_BONES = ("upperarm_", "lowerarm_", "hand_", "index_", "middle_", "ring_", "pinky_", "thumb_")


def make_fp_arms(diver):
    """First-person arms: the LOD0 sleeves, cuffs and gloves (vertices mostly weighted to arm bones)."""
    o = diver.copy()
    o.data = diver.data.copy()
    o.name = "SK_DiverHD_ArmsFP"
    o.data.name = o.name
    bpy.context.scene.collection.objects.link(o)
    names = {g.index: g.name for g in o.vertex_groups}
    bm = bmesh.new()
    bm.from_mesh(o.data)
    deform = bm.verts.layers.deform.active
    kill = []
    for v in bm.verts:
        w = sum(wt for gi, wt in v[deform].items() if names[gi].startswith(ARM_BONES))
        if w < 0.6:
            kill.append(v)
    bmesh.ops.delete(bm, geom=kill, context="VERTS")
    bm.to_mesh(o.data)
    bm.free()
    log("fp arms tris", blib.tri_count([o]))
    return o


# ----------------------------------------------------------------------------------------------------------------------
# Animation set and export
# ----------------------------------------------------------------------------------------------------------------------

def rm_speeds():
    """Root-motion speed (m/s) and duration (s) of every clip in the _RM packs (glTF stores seconds, so durations
    don't depend on the scene frame rate)."""
    out = {}
    for path in (UAL1_RM, UAL2_RM):
        for o in list(bpy.data.objects):
            if o.name.startswith("RM_"):
                bpy.data.objects.remove(o, do_unlink=True)
        before_acts = set(bpy.data.actions)
        before_objs = set(bpy.data.objects)
        bpy.ops.import_scene.gltf(filepath=path)
        new_objs = set(bpy.data.objects) - before_objs
        rm_arm = next(o for o in new_objs if o.type == "ARMATURE")
        sc = bpy.context.scene
        for a in set(bpy.data.actions) - before_acts:
            rm_arm.animation_data.action = a
            f0, f1 = a.frame_range
            sc.frame_set(int(f0))
            p0 = (rm_arm.matrix_world @ rm_arm.pose.bones["root"].matrix).translation.copy()
            sc.frame_set(int(f1))
            p1 = (rm_arm.matrix_world @ rm_arm.pose.bones["root"].matrix).translation.copy()
            dur = (f1 - f0) / sc.render.fps
            name = a.name.split(".")[0]
            out[name] = ((p1 - p0).length / dur if dur > 0 else 0.0, dur)
            bpy.data.actions.remove(a)
        for o in new_objs:
            bpy.data.objects.remove(o, do_unlink=True)
    return out


def build_clips(arm):
    import diver_anim as da
    rig = da.Rig(arm)
    A = bpy.data.actions
    speeds = rm_speeds()
    walk_style = da.Style(abduct=9.0, stance=2.2, lean=3.0, swing=0.72)
    stand_style = da.Style(abduct=8.0, stance=2.0, lean=2.0, swing=1.0)
    arms_only = da.Style(abduct=7.0, stance=0.0, lean=0.0, swing=1.0)
    clips = {}

    def add(name, frames, loop, speed=(0.0, 0.0), **extra):
        act = da.write_action(arm, rig, name, frames, loop)
        act["runtime"] = True
        clips[name] = dict(frames=frames, loop=loop, speed=speed, duration=(len(frames) - 1) / da.FPS, **extra)
        log("clip", name, len(frames), "frames", "loop" if loop else "")

    def ual(src, **kw):
        return da.take(arm, rig, A["UAL_" + src], **kw)

    # Idle and locomotion.
    idle = da.apply_style(rig, da.smooth_seam(rig, ual("Idle_Loop", loop=True)), stand_style)
    add("Idle", idle, True)
    v_walk, d_walk = speeds["Walk_Loop"]
    walk_dur = 1.2                                         # 100 steps/min: heavy but not sluggish
    v_f = (0.0, v_walk * d_walk / walk_dur)
    walk = da.apply_style(rig, da.smooth_seam(rig, ual("Walk_Loop", duration=walk_dur, loop=True)), walk_style)
    add("Walk_F", da.cleanup_feet(rig, da.cleanup_feet(rig, walk, v_f, True), v_f, True), True, v_f)
    back_dur = 1.4
    v_b = (0.0, -v_walk * d_walk / back_dur)
    back = da.apply_style(rig, da.smooth_seam(rig, ual("Walk_Loop", duration=back_dur, loop=True, reverse=True)), walk_style)
    # Reversed contacts land toe-first; a second pass settles the pivots the first pass moved.
    for _ in range(2):
        back = da.cleanup_feet(rig, back, v_b, True, threshold=0.02, ease=0)
    add("Walk_B", back, True, v_b)
    # Diagonals (B2 loop 8): the walks turned 45 degrees at the hips, chest kept forward. Without them W+A blended the
    # forward walk with the side step (different speed, period and direction) and the planted boot swivelled.
    for name, src, sign_z, yaw in (("Walk_FL", walk, 1.0, 45.0), ("Walk_FR", walk, 1.0, -45.0), ("Walk_BL", back, -1.0, -45.0), ("Walk_BR", back, -1.0, 45.0)):
        sp = abs(v_f[1] if sign_z > 0 else v_b[1])
        # Blender yaw +45 turns the facing (-Y) toward +X, the character's left; Unity x is the character's right.
        ang = math.radians(yaw)
        vx = -math.sin(ang) * sp * sign_z
        vz = math.cos(ang) * sp * sign_z
        diag = da.turn_gait(rig, src, yaw)
        for _ in range(2):
            diag = da.cleanup_feet(rig, diag, (vx, vz), True, threshold=0.02 if sign_z < 0 else 0.025, ease=0 if sign_z < 0 else 1)
        add(name, diag, True, (vx, vz))
    if os.environ.get("DIVER_DEBUG_CLIPS"):
        # Diagnostics (B2 loop 2): the same walk without the style pass / without the cleanup, to separate clip
        # error from the Humanoid round trip in Unity.
        add("Dbg_WalkRaw", ual("Walk_Loop", duration=walk_dur, loop=True), True, v_f)
        add("Dbg_WalkClean", da.cleanup_feet(rig, da.cleanup_feet(rig, ual("Walk_Loop", duration=walk_dur, loop=True), v_f, True), v_f, True), True, v_f)
    g = da.Gen(arm, rig, idle[0])
    # The generated gaits put each foot's swing where the walk swings it (mid-swing of the left foot).
    wl = da.stance_windows(rig, clips["Walk_F"]["frames"], True).get("l", [])
    st_l = max(wl, key=lambda w: w[1] - w[0]) if wl else None
    swing_l = ((st_l[1] + (st_l[0] + 1.0)) / 2.0) % 1.0 if st_l else 0.17
    log("walk left mid-swing at phase %.3f" % swing_l)
    fr, m = da.gen_side(g, +1, swing_center_l=swing_l)
    add("Walk_L", fr, True, m["speed"])
    fr, m = da.gen_side(g, -1, swing_center_l=swing_l)
    add("Walk_R", fr, True, m["speed"])
    fr, m = da.gen_trot(g, swing_center_l=swing_l)
    add("Trot_F", fr, True, m["speed"])
    log("ik max error after trot/side (m)", round(getattr(g, "max_err", 0.0), 4))
    # Turns start and end in the idle's own stance (they blend in from and out to the idle).
    fr, m = da.gen_turn_idle(rig, idle[0], +1)
    add("Turn_L90", fr, False, (0.0, 0.0), turn=90.0)
    fr, m = da.gen_turn_idle(rig, idle[0], -1)
    add("Turn_R90", fr, False, (0.0, 0.0), turn=-90.0)
    still = (0.0, 0.0)

    def planted(frames, loop=False):
        """Standing clips: no foot drift while a foot is down."""
        return da.cleanup_feet(rig, frames, still, loop, threshold=0.02, ease=1)

    # Air.
    # The source starts in a two-frame crouch; the game launches on the key press, so start at the push-off.
    add("Jump_Start", da.smooth_clip(rig, da.apply_style(rig, ual("Jump_Start", start=0.05, end=0.5, loop=False), arms_only), passes=3), False)
    add("Fall", da.apply_style(rig, ual("Jump_Loop", loop=True), arms_only), True)
    add("Land", planted(da.smooth_clip(rig, da.apply_style(rig, ual("Jump_Land", end=0.6, loop=False), arms_only), passes=3)), False)
    # Hands (upper-body layer uses these too).
    add("Interact", da.apply_style(rig, ual("Interact", loop=False), arms_only), False)
    add("Interact_Heavy", da.apply_style(rig, ual("Chest_Open", loop=False), arms_only), False)
    add("PickUp", da.apply_style(rig, ual("PickUp_Table", loop=False), arms_only), False)
    v_c, d_c = speeds["Walk_Carry_Loop"]
    # Carry is an upper-body overlay (the legs come from the base layer): no ground speed.
    add("Carry", da.smooth_seam(rig, ual("Walk_Carry_Loop", loop=True)), True, layer="upper")
    # Hits and death.
    add("Flinch", ual("Hit_Chest", loop=False), False)
    add("Knockback", da.smooth_clip(rig, ual("Hit_Knockback", loop=False), passes=5), False)
    death = ual("Death01", loop=False)
    death = planted(da.smooth_clip(rig, death))
    add("Death", death, False)
    add("Downed", da.hold(death[-1], 2.0), True)
    add("Revive", planted(ual("LayToIdle", loop=False)), False)
    # Seat.
    add("Sit_Enter", planted(ual("Sitting_Enter", loop=False)), False)
    add("Sit_Idle", ual("Sitting_Idle_Loop", loop=True), True)
    add("Sit_Exit", planted(ual("Sitting_Exit", loop=False)), False)
    # Water.
    add("Swim_Idle", da.recenter_pelvis(rig, ual("Swim_Idle_Loop", loop=True), 0.9), True, swim=True)
    v_s, d_s = speeds["Swim_Fwd_Loop"]
    swim_dur = 1.9
    add("Swim_F", da.smooth_clip(rig, da.smooth_seam(rig, da.recenter_pelvis(rig, ual("Swim_Fwd_Loop", duration=swim_dur, loop=True), 0.9)), passes=4, loop=True), True, (0.0, v_s * d_s / swim_dur), swim=True)
    add("Climb", da.smooth_clip(rig, ual("ClimbUp_1m", loop=False), passes=4), False)
    # Finger-only overlay: hands closed round a control (the Grip layers mask everything but the fingers).
    grip = da.grip_pose(rig, idle[0])
    add("Grip", [grip] * (da.frame_count(0.5) + 1), True, layer="fingers")
    # Idle variations: upper-body one-shots (the Actions layer plays them over the base Idle). Each starts and ends on
    # the Idle's first-frame upper body, so the layer blends in and out cleanly; the hips and legs follow the Idle.
    add("Idle_Look", da.gen_idle_look(rig, idle), False, layer="upper")
    add("Idle_Gauge", da.gen_idle_gauge(rig, idle), False, layer="upper")

    # Measured speeds, contacts (gate statistics) and stance windows (runtime foot-lock curves and footsteps).
    meta = []
    for name, c in clips.items():
        ivs, stats = da.contacts(rig, c["frames"], c["speed"], c["loop"])
        stance = da.stance_windows(rig, c["frames"], c["loop"])
        steps = sorted(round(a % 1.0, 4) for side in ("l", "r") for a, b in stance.get(side, []) if b - a < 0.99)
        entry = {"name": name, "duration": round(c["duration"], 4), "loop": c["loop"],
                 "firstFrame": da.LOOP_PAD if c["loop"] else 0, "lastFrame": (da.LOOP_PAD if c["loop"] else 0) + len(c["frames"]) - 1,
                 "speedX": round(c["speed"][0], 4),
                 "speedZ": round(c["speed"][1], 4), "turn": c.get("turn", 0.0), "swim": bool(c.get("swim", False)),
                 "layer": c.get("layer", "base"),
                 "stanceL": [v for ab in stance.get("l", []) for v in ab], "stanceR": [v for ab in stance.get("r", []) for v in ab],
                 "stepsL": [round(a % 1.0, 4) for a, b in stance.get("l", []) if b - a < 0.99],
                 "stepsR": [round(a % 1.0, 4) for a, b in stance.get("r", []) if b - a < 0.99]}
        meta.append(entry)
        if stats:
            log("slide", name, "L mean/p95 %.1f/%.1f cm/s" % (stats["l"][0] * 100, stats["l"][1] * 100),
                "R %.1f/%.1f" % (stats["r"][0] * 100, stats["r"][1] * 100), "stance", stance)
    return meta


def export_fbx(arm, objs):
    for o in bpy.context.selected_objects:
        o.select_set(False)
    for o in [arm] + objs:
        o.hide_set(False)
        o.select_set(True)
    bpy.context.view_layer.objects.active = arm
    path = os.path.join(OUT_DIR, "SK_DiverHD.fbx")
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
        bake_space_transform=False, object_types={"ARMATURE", "MESH"}, use_mesh_modifiers=False, mesh_smooth_type="OFF",
        add_leaf_bones=False, use_armature_deform_only=True, bake_anim=True, bake_anim_use_all_bones=True,
        bake_anim_use_nla_strips=False, bake_anim_use_all_actions=True, bake_anim_force_startend_keying=True,
        bake_anim_simplify_factor=0.0, path_mode="STRIP", axis_forward="-Z", axis_up="Y", primary_bone_axis="Y",
        secondary_bone_axis="X")
    log("exported", path)


def anim_stage():
    bpy.ops.wm.open_mainfile(filepath=os.path.join(blib.BLEND_DIR, "DiverHD.blend"))
    bpy.context.scene.render.fps = FPS
    arm = bpy.data.objects["Diver_Armature"]
    for a in list(bpy.data.actions):
        if a.get("runtime"):
            bpy.data.actions.remove(a)
    meta = build_clips(arm)
    with open(os.path.join(OUT_DIR, "SK_DiverHD_clips.json"), "w") as fh:
        json.dump({"clips": meta}, fh, indent=1)
    # Keep the sources in the .blend for re-runs, but only the runtime clips go into the FBX.
    blib.save_blend("DiverHD")
    for a in list(bpy.data.actions):
        if not a.get("runtime"):
            bpy.data.actions.remove(a)
    arm.animation_data.action = None
    for pb in arm.pose.bones:
        pb.matrix_basis.identity()
    objs = [o for o in bpy.data.objects if o.type == "MESH" and o.name.startswith("SK_DiverHD_")]
    export_fbx(arm, objs)


def main():
    os.makedirs(PREVIEW, exist_ok=True)
    if STAGE == "anim":
        anim_stage()
        return
    arm, body, parts = build_all()
    if STAGE == "preview":
        files = previews(arm, parts, "diver")
        log("previews", json.dumps(files))
        blib.save_blend("DiverHD_preview")
        return
    diver = join_parts(arm, parts)
    unwrap_atlas(diver)
    bake_all(arm, diver)
    final_materials(diver)
    lods = make_lods(diver, arm)
    arms = make_fp_arms(diver)
    bpy.data.objects.remove(body, do_unlink=True)
    log("lod tris", [blib.tri_count([o]) for o in lods])
    blib.save_blend("DiverHD")
    files = previews(arm, lods[:1], "baked")
    log("previews", json.dumps(files))
    if STAGE == "all":
        anim_stage()


main()
