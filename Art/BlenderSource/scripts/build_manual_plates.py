"""Plates for the in-game manual: sepia pen-and-ink vignettes drawn from the game's own models.

Each spread of the manual pairs a page of text with a full-page illustration. Every plate is a small scene built from
the real assets (the FBX exports in Assets/Art, and the rigged diver in DiverHD.blend posed from his own clips),
rendered once by Cycles into a multilayer EXR and then inked in numpy:

  Render: clay materials lit by a key (a sun, or the chapel's lamp), a soft ambient and a flare's glow, each its own
    light group; depth, normals, object index (the kind of surface), two shader AOVs - each material's local tone (the
    diver's from his own base-colour atlas) and the printed ink of notices, charts and dials (their own textures,
    high-passed) - and the Freestyle pass.
  Contours: Freestyle line sets with a hand-drawn line style: thickness tapering along each stroke, a broad-nib swell,
    noise, a few pixels of Backbone Stretcher overshoot, Perlin wobble, long lines split into pen-length strokes.
    Silhouettes are heavier than creases, creases heavier than material edges; distance thins and pales them.
  Tone: 1 - lighting x local tone, remapped per plate (a plate may re-tone materials, pale a kind of surface or shape
    the tone further, as the chapel clears its lamp's beam).
  Hatching: pen strokes, not a screen: parallel lines broken into dashes of hand length with tapered ends, each dash
    jittered (offset, tilt, length, the shade it starts at) and gently wavy. One direction in light shade, a cross-hatch
    in half shade, a set between the first and a third direction in deep shade, and the strokes swell in the darkest
    places. The direction follows the surface (the screen-space normal, smoothed and quantised into patches, as a hand
    turns the pen); ground takes horizontal strokes; distance makes strokes sparser, thinner and paler. Drawn at twice
    the plate's size and box-filtered down.
  Extras drawn in 2D: lamp-beam edges, a flare's radiating strokes, marine snow, water strokes.
  Page furniture: a hand-ruled double frame, a soft irregular vignette that thins and fades the ink toward it, and the
    "S3" cartouche set in the book's EB Garamond (a Blender text object).

The PNG is ink on transparent: RGB the sepia ink, alpha its coverage, so the book's parchment shows through every
un-inked pixel. Nothing in Assets or Art/BlenderSource is written except the plates (the sources are only read).

Run: blender -b --factory-startup -P build_manual_plates.py [-- plate ...] [--paper DIR] [--layout] [--debug]
     plate = a number or a name (08, diver); none renders all nine. --paper also copies the parchment previews to DIR;
     --layout renders a quick Workbench look at each composition instead; --debug also saves each plate's light, tone,
     local-tone and kind maps.
Outputs: Assets/UI/Manual/Plates/T_Manual_Plate_<NN>_<name>.png
         Art/BlenderSource/previews/manual/: the EXR passes, the parchment previews and a contact sheet of the nine.
"""
import math
import os
import struct
import sys
import time
import zlib

import bpy
import numpy as np
import OpenImageIO as oiio
from bpy_extras.object_utils import world_to_camera_view
from mathutils import Matrix, Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
ART = os.path.join(ROOT, "Assets", "Art")
TEX = os.path.join(ART, "Textures")
DIVER_BLEND = os.path.join(ROOT, "Art", "BlenderSource", "DiverHD.blend")
DIVER_BC = os.path.join(ART, "Characters", "DiverHD", "T_DiverHD_BC.png")
FONT = os.path.join(ROOT, "Art", "FontSource", "ebgaramond_EBGaramond-Bold.ttf")
PREVIEW = os.path.join(ROOT, "Art", "BlenderSource", "previews", "manual")
OUT = os.path.join(ROOT, "Assets", "UI", "Manual", "Plates")

W, H = 1080, 1600                 # the plate (portrait page)
SS = 2                            # hatching is drawn at twice the size and box-filtered down
INK = np.array((88, 54, 28), np.float32) / 255.0          # sepia line ink (sRGB)
GOLD = np.array((140, 100, 52), np.float32) / 255.0       # the frame and the cartouche
PAPER = np.array((233, 220, 192), np.float32) / 255.0     # parchment, for previews only

RULE_OUTER = 18.0                 # the outer rule's outer edge, from the page edge
RULE_W, RULE_GAP, RULE_IN_W = 4.0, 10.0, 1.5
INNER = RULE_OUTER + RULE_W + RULE_GAP + RULE_IN_W        # the inner rule's inner edge: the illustration's border
CARTOUCHE = 70                    # the monogram's square

# Object kinds (the pass index): how a surface is hatched.
SOLID, GROUND, STONE, FIGURE, BRIGHT, WATER = 1, 2, 3, 4, 5, 6
# How strongly the hatch direction follows the surface for each kind (0 = the plate's base direction), and a fixed
# direction for the kinds that have one (degrees on the page, counter-clockwise from horizontal).
FORM = {SOLID: 0.85, GROUND: 0.0, STONE: 0.55, FIGURE: 0.45, BRIGHT: 0.0, WATER: 0.0}
FIXED = {GROUND: 0.0, WATER: 0.0}

C = Matrix(((-1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))   # Unity -> Blender (blib.u2b; a reflection)


def log(*a):
    print("[MANUAL]", *a, flush=True)


# ----------------------------------------------------------------------------------------------------------------------
# Scene assembly (Unity coordinates throughout: X right, Y up, Z forward, yaw in degrees as in the scene builders)
# ----------------------------------------------------------------------------------------------------------------------

def u2b(p):
    return Vector((-p[0], -p[2], p[1]))


def unity_matrix(pos=(0, 0, 0), rot=(0, 0, 0), scale=1.0):
    """Blender world matrix of a Unity placement (rot = Unity Euler degrees, applied Z, X, Y like Quaternion.Euler)."""
    rx, ry, rz = (math.radians(a) for a in rot)
    r = Matrix.Rotation(ry, 4, "Y") @ Matrix.Rotation(rx, 4, "X") @ Matrix.Rotation(rz, 4, "Z")
    s = Matrix.Diagonal((*scale, 1.0)) if isinstance(scale, (tuple, list)) else Matrix.Scale(scale, 4)
    return Matrix.Translation(u2b(pos)) @ C @ r @ C.inverted() @ s


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    _PROTO.clear()
    return bpy.context.scene


_FBX = {}


def fbx_path(name):
    if not _FBX:
        for d, _, files in os.walk(ART):
            for f in files:
                if f.lower().endswith(".fbx"):
                    _FBX[f[:-4]] = os.path.join(d, f)
    return _FBX[name]


_PROTO = {}


def _prototype(name, drop, only):
    """Import an FBX once into an excluded collection; place() copies it from there (the copies share the meshes)."""
    key = (name, tuple(drop), tuple(only or ()))
    if key not in _PROTO:
        before = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=fbx_path(name))
        new = [o for o in bpy.data.objects if o not in before]
        for o in list(new):
            base = o.name.split(".")[0]
            if (base.endswith("_COL") or "_LOD1" in base or "_LOD2" in base or any(base.startswith(p) for p in drop)
                    or (only and o.type == "MESH" and base not in only)):
                new.remove(o)
                bpy.data.objects.remove(o, do_unlink=True)
        bpy.context.view_layer.update()
        coll = bpy.data.collections.get("Prototypes")
        if coll is None:
            coll = bpy.data.collections.new("Prototypes")
            bpy.context.scene.collection.children.link(coll)
            bpy.context.view_layer.layer_collection.children["Prototypes"].exclude = True
        roots = {o: o.matrix_world.copy() for o in new if o.parent is None}
        for o in new:
            for c in list(o.users_collection):
                c.objects.unlink(o)
            coll.objects.link(o)
        _PROTO[key] = (new, roots)
    return _PROTO[key]


def place(name, pos=(0, 0, 0), rot=(0, 0, 0), scale=1.0, kind=SOLID, drop=("Int_",), only=None):
    """One of the game's FBX exports (they round-trip to Blender space) at a Unity placement (rot: a yaw or Unity Euler
    degrees). Collision meshes, the lower LODs, objects whose names start with one of `drop` and, if `only` is given,
    every mesh not named in it are left out. Returns {base name: object}."""
    if isinstance(rot, (int, float)):
        rot = (0, rot, 0)
    protos, roots = _prototype(name, drop, only)
    m = unity_matrix(pos, rot, scale)
    sc = bpy.context.scene
    copies = {}
    for o in protos:
        c = o.copy()
        sc.collection.objects.link(c)
        copies[o] = c
    for o, c in copies.items():
        if o.parent in copies:
            c.parent = copies[o.parent]
        elif o.parent is None:
            c.matrix_world = m @ roots[o]
        if c.type == "MESH":
            c.pass_index = kind
    return {o.name.split(".")[0]: c for o, c in copies.items()}


def root_of(objs):
    return next(o for o in objs.values() if o.parent is None)


def unity_turn(obj, pivot, axis, angle):
    """Turn an object (and its children) about a Unity-space axis through a Unity-space point, as Unity would."""
    bpy.context.view_layer.update()
    t = Matrix.Translation(Vector(pivot)) @ Matrix.Rotation(math.radians(angle), 4, Vector(axis)) @ Matrix.Translation(-Vector(pivot))
    obj.matrix_world = C @ t @ C.inverted() @ obj.matrix_world


def unity_pos(obj):
    p = obj.matrix_world.translation
    return (-p.x, p.z, -p.y)


def drop_onto(objs, sink=0.0):
    """Lower a placed prop straight down until it rests on whatever is under it (rays from under its footprint)."""
    bpy.context.view_layer.update()
    meshes = [o for o in objs.values() if o.type == "MESH"]
    pts = [o.matrix_world @ Vector(c) for o in meshes for c in o.bound_box]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    sc, dg = bpy.context.scene, bpy.context.evaluated_depsgraph_get()
    top = None
    for fx in (0.25, 0.5, 0.75):
        for fy in (0.25, 0.5, 0.75):
            o = Vector((lo.x + (hi.x - lo.x) * fx, lo.y + (hi.y - lo.y) * fy, lo.z - 1e-3))
            hit, loc = sc.ray_cast(dg, o, Vector((0, 0, -1)))[:2]
            if hit and (top is None or loc.z > top):
                top = loc.z
    if top is not None:
        root = root_of(objs)
        root.matrix_world = Matrix.Translation((0, 0, top - lo.z - sink)) @ root.matrix_world
        bpy.context.view_layer.update()
    return objs


def ground_plane(y=0.0, size=60.0, kind=GROUND, center=(0, 0), mat="M_Ground"):
    """A shadow-catching floor for the vignettes that stand on open ground, or a water surface (not game assets: only
    their shading is drawn)."""
    sx, sz = size if isinstance(size, (tuple, list)) else (size, size)
    bpy.ops.mesh.primitive_plane_add(size=1.0, location=u2b((center[0], y, center[1])))
    o = bpy.context.active_object
    o.scale = (sx, sz, 1.0)
    o.name = mat
    o.pass_index = kind
    o.data.materials.append(bpy.data.materials.get(mat) or bpy.data.materials.new(mat))
    no_lines(o)
    return o


def no_lines(*objs):
    """Keep objects (or place() results) out of the contour line sets (their shading is still hatched)."""
    coll = bpy.data.collections.get("NoLines")
    if coll is None:
        coll = bpy.data.collections.new("NoLines")
        bpy.context.scene.collection.children.link(coll)
    flat = []
    for o in objs:
        flat.extend(o.values() if isinstance(o, dict) else [o])
    for o in flat:
        for c in list(o.users_collection):
            c.objects.unlink(o)
        coll.objects.link(o)


# ---- the diver ---------------------------------------------------------------------------------------------------------

_DIVER_UPPER = None


def diver(pos=(0, 0, 0), yaw=0.0, layers=(("Idle", 40),), gauge=True, lamp=True, kind=FIGURE):
    """Append the HD diver (armature + LOD0 skin) from DiverHD.blend and pose him from his own clips: `layers` is a list of
    (action, frame[, "upper" | "lower"]); a later layer overrides the bones it names (the upper body from the spine's
    second bone up, as the animator's upper-body mask). The pose is frozen, so several divers can hold different clips.
    The wrist gauge goes on the left gauntlet and the hand lamp on the belt, as DiverWristGauge / DiverBeltLamp place them."""
    global _DIVER_UPPER
    sc = bpy.context.scene
    names = sorted({l[0] for l in layers})
    with bpy.data.libraries.load(DIVER_BLEND, link=False) as (src, dst):
        dst.objects = ["Diver_Armature", "SK_DiverHD_LOD0"]
        dst.actions = [n for n in names if n not in bpy.data.actions]
    arm, skin = dst.objects
    for o in (arm, skin):
        sc.collection.objects.link(o)
    skin.pass_index = kind
    arm.matrix_world = unity_matrix(pos, (0, yaw, 0))
    if _DIVER_UPPER is None:
        top = arm.data.bones["spine_02"]
        _DIVER_UPPER = {top.name} | {b.name for b in top.children_recursive}
    ad = arm.animation_data or arm.animation_data_create()
    basis = {}
    for layer in layers:
        act = bpy.data.actions[layer[0]]
        part = layer[2] if len(layer) > 2 else None
        ad.action = act
        if getattr(act, "slots", None):
            ad.action_slot = act.slots[0]
        f = float(layer[1])
        sc.frame_set(int(f), subframe=f - int(f))
        for pb in arm.pose.bones:
            upper = pb.name in _DIVER_UPPER
            if part is None or (part == "upper") == upper:
                basis[pb.name] = pb.matrix_basis.copy()
    ad.action = None
    for pb in arm.pose.bones:
        if pb.name in basis:
            pb.matrix_basis = basis[pb.name]
    bpy.context.view_layer.update()
    out = {"arm": arm, "skin": skin}
    if gauge:
        out["gauge"] = _wrist_gauge(arm, kind)
    if lamp:
        out["lamp"] = _belt_lamp(arm, kind)
    return out


def _bone(arm, name):
    return arm.matrix_world @ arm.pose.bones[name].head


def _wrist_gauge(arm, kind):
    """SM_WristGauge round the left gauntlet: 50 mm back from the wrist on the forearm's axis, its dial out of the back of
    the wrist, 12 o'clock to the little finger's side, drawn at 1.25x (DiverWristGauge)."""
    elbow, wrist = _bone(arm, "lowerarm_l"), _bone(arm, "hand_l")
    axis = (wrist - elbow).normalized()
    fingers = (_bone(arm, "middle_01_l") - wrist).normalized()
    across = _bone(arm, "index_01_l") - _bone(arm, "pinky_01_l")             # toward the thumb's side
    back = across.cross(fingers)                                            # out of the back of a left hand
    back = (back - axis * back.dot(axis)).normalized()
    thumb = (across - axis * across.dot(axis) - back * across.dot(back)).normalized()
    up = -thumb
    r = Matrix((up.cross(back), -back, up)).transposed().to_4x4()
    centre = wrist - axis * 0.05 + back * (0.0448 * 1.25)
    objs = place("SM_WristGauge", kind=kind)
    root = next(o for o in objs.values() if o.parent is None)
    root.matrix_world = Matrix.Translation(centre) @ r @ Matrix.Scale(1.25, 4) @ unity_matrix().inverted() @ root.matrix_world
    return root


def _belt_lamp(arm, kind):
    """The hand lamp on its lanyard, hanging 14 cm under its clip on the left of the belt (DiverBeltLamp)."""
    body = arm.matrix_world.to_3x3().normalized()
    anchor = _bone(arm, "pelvis") + body @ u2b((-0.235, 0.02, 0.05))
    objs = place("SM_Diver_BeltLamp", kind=kind)
    root = next(o for o in objs.values() if o.parent is None)
    bpy.context.view_layer.update()
    top = max((root.matrix_world @ Vector(c)).z for c in root.bound_box)
    yaw = body.to_euler().z
    root.matrix_world = (Matrix.Translation(anchor - Vector((0, 0, 0.14 * 0.25))) @ Matrix.Rotation(yaw, 4, "Z")
                         @ Matrix.Translation((0, 0, -top)) @ root.matrix_world)
    return root


# ---- camera and lights -----------------------------------------------------------------------------------------------

def camera(eye, target, lens=50.0, shift=(0.0, 0.0)):
    sc = bpy.context.scene
    sc.render.resolution_x, sc.render.resolution_y, sc.render.resolution_percentage = W, H, 100
    cd = bpy.data.cameras.new("PlateCam")
    cd.lens, cd.clip_start, cd.clip_end = lens, 0.05, 6000.0
    cd.shift_x, cd.shift_y = shift
    cam = bpy.data.objects.new("PlateCam", cd)
    sc.collection.objects.link(cam)
    e, t = u2b(eye), u2b(target)
    cam.location = e
    cam.rotation_euler = (t - e).to_track_quat("-Z", "Y").to_euler()
    sc.camera = cam
    bpy.context.view_layer.update()
    return cam


def cam_dir(right, up, toward):
    """A direction in Unity space given in the camera's frame (right, up, toward the viewer)."""
    cam = bpy.context.scene.camera
    m = cam.matrix_world.to_3x3()
    d = m @ Vector((right, up, toward))
    return (-d.x, d.z, -d.y)


def key_light(direction, strength=3.2, angle=4.0):
    """A sun from `direction` (Unity space, from the scene toward the light)."""
    sc = bpy.context.scene
    ld = bpy.data.lights.new("Key", "SUN")
    ld.energy, ld.angle = strength, math.radians(angle)
    lo = bpy.data.objects.new("Key", ld)
    sc.collection.objects.link(lo)
    lo.rotation_euler = (-u2b(direction).normalized()).to_track_quat("-Z", "Y").to_euler()
    lo["key"] = True
    return lo


def spot_light(pos, target, power=800.0, cone=24.0, blend=0.25):
    sc = bpy.context.scene
    ld = bpy.data.lights.new("Spot", "SPOT")
    ld.energy, ld.spot_size, ld.spot_blend = power, math.radians(cone * 2), blend
    ld.shadow_soft_size = 0.05
    lo = bpy.data.objects.new("Spot", ld)
    sc.collection.objects.link(lo)
    lo.location = u2b(pos)
    lo.rotation_euler = (u2b(target) - u2b(pos)).to_track_quat("-Z", "Y").to_euler()
    lo["key"] = True
    return lo


def point_light(pos, power=60.0, radius=0.05, glow=False):
    """A point light; a glow (a burning flare) is rendered as its own light group and whitens its pool of light
    without setting the white point of the plate's key."""
    sc = bpy.context.scene
    ld = bpy.data.lights.new("Point", "POINT")
    ld.energy, ld.shadow_soft_size = power, radius
    lo = bpy.data.objects.new("Point", ld)
    sc.collection.objects.link(lo)
    lo.location = u2b(pos)
    lo["glow" if glow else "key"] = True
    return lo


def project(p):
    """Unity point -> plate pixel (x right, y down) and its distance from the camera."""
    sc = bpy.context.scene
    v = world_to_camera_view(sc, sc.camera, u2b(p))
    return np.array((v.x * W, (1.0 - v.y) * H)), v.z


def unproject(px, depth):
    """Plate pixel (x right, y down; may lie off the plate) at `depth` metres in front of the camera -> Unity point."""
    sc = bpy.context.scene
    cam = sc.camera
    tr, br, bl, tl = cam.data.view_frame(scene=sc)
    u, v = px[0] / W, 1.0 - px[1] / H
    q = bl + (br - bl) * u + (tl - bl) * v
    w = cam.matrix_world @ (q * (depth / -q.z))
    return (-w.x, w.z, -w.y)


# ----------------------------------------------------------------------------------------------------------------------
# Materials: clay for the light, the local tone and the printed ink as AOVs
# ----------------------------------------------------------------------------------------------------------------------

# Local tone (1 = paper white): what an illustrator would hatch as "dark stuff" even in light.
TONE = {
    "M_Sub_Hull": 0.66, "M_Sub_PaintOrange": 0.9, "M_Sub_AntiFouling": 0.68, "M_Sub_NavRed": 0.8, "M_Sub_NavGreen": 0.8,
    "M_Sub_HeadlightLens": 0.95, "M_Sub_HeadlightLens_Off": 0.85, "M_Sub_GaugeGlass": 0.95, "M_Sub_Placards": 0.9,
    "M_Kit_IronPlate": 0.74, "M_Kit_PaintBlack": 0.5, "M_Kit_PaintRed": 0.68, "M_Kit_PaintGreen": 0.66,
    "M_Kit_PaintOchre": 0.86, "M_Kit_PaintCream": 0.96, "M_Kit_Brass": 0.8, "M_Kit_Verdigris": 0.74, "M_Kit_Wood": 0.76,
    "M_Kit_Rubber": 0.5, "M_Kit_Leather": 0.6, "M_Kit_Grate": 0.7, "M_Kit_TreadPlate": 0.78, "M_Kit_TreadRusty": 0.72,
    "M_Kit_Canvas": 0.86, "M_Kit_Rust": 0.66, "M_Kit_Glass": 0.92, "M_Black": 0.42,
    "M_Gauge_Face": 0.97, "M_Gauge_Air": 0.97, "M_Gauge_Scale": 0.97, "M_Helm_Annunciator": 0.9,
    "M_Lamp_JewelRed": 0.8, "M_Lamp_JewelGreen": 0.8, "M_Lamp_JewelAmber": 0.85,
    "M_Prop_Notices": 0.97, "M_Prop_Chart": 0.95, "M_Prop_Signs": 0.9,
    "M_Chapel_Slate": 0.74, "M_Chapel_Ashlar": 0.86, "M_Chapel_Flagstone": 0.82, "M_Chapel_Paving": 0.84,
    "M_Env_Silt": 0.92, "M_Env_Rock": 0.78, "M_Env_RockGrowth": 0.74, "M_Env_MarineGrowth": 0.72,
    "M_DiverHD_Glass": 0.93, "M_Ground": 0.95, "M_Water": 0.9,
}
for _n in ("Tungsten", "Teal", "Red", "Amber", "Marker", "StrobeLens", "WindowGlow"):
    TONE["M_Emit_" + _n] = 1.0
# Materials whose local tone comes from their own base-colour texture (luminance -> tone: lo + gain * sqrt(lum)).
TEX_TONE = {"M_DiverHD": (DIVER_BC, 0.5, 1.9), "M_Kit_Hazard": (os.path.join(TEX, "Kit", "T_Kit_Hazard_BC.png"), 0.5, 0.75)}
# Materials whose printing (lettering, scales, contour lines) is inked from their own texture. Fine print takes a small
# neighbourhood and a low threshold; the bold lettering of signs and notices a wide one and a high threshold, so whole
# letters are inked without a halo around them.
FINE, BOLD = (10, 0.05, 0.16), (40, 0.16, 0.3)
INK_TEX = {
    "M_Prop_Notices": ("Props/T_Prop_Notices_BC", BOLD), "M_Prop_Signs": ("Props/T_Prop_Signs_BC", BOLD),
    "M_Prop_Chart": ("Props/T_Prop_Chart_BC", FINE), "M_Gauge_Face": ("Props/T_Gauge_Dials_BC", FINE),
    "M_Gauge_Scale": ("Props/T_Gauge_Scale_BC", FINE), "M_Gauge_Air": ("Props/T_Gauge_Air_BC", FINE),
    "M_Sub_Placards": ("Props/T_Sub_Placards_BC", FINE),
}


def ink_texture(rel, how):
    """The printing of a texture as ink: |lum - local mean| (dark lettering on paper and light lettering on a painted
    sign alike), cached."""
    sigma, lo, hi = how
    src = os.path.join(TEX, rel + ".png")
    dst = os.path.join(PREVIEW, f"ink_{os.path.basename(rel)}_{sigma}_{lo}_{hi}.png")
    if os.path.exists(dst) and os.path.getmtime(dst) >= os.path.getmtime(src):
        return dst
    px = read_image(src)
    lum = px[..., :3] @ np.array((0.2126, 0.7152, 0.0722), np.float32)
    ink = smoothstep(lo, hi, np.abs(lum - blur(lum, sigma)))
    save_png(dst, ink)
    return dst


def clay(mat):
    """Rebuild a material as white clay that writes its local tone and printed ink to the AOVs."""
    base = mat.name.split(".")[0]
    if not mat.use_nodes:
        mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfDiffuse")
    bsdf.inputs["Color"].default_value = (0.8, 0.8, 0.8, 1.0)
    nt.links.new(bsdf.outputs[0], out.inputs["Surface"])
    tone = nt.nodes.new("ShaderNodeOutputAOV")
    tone.aov_name = "tone"
    if base in TEX_TONE:
        path, lo, gain = TEX_TONE[base]
        tx = nt.nodes.new("ShaderNodeTexImage")
        tx.image = bpy.data.images.load(path, check_existing=True)
        bw = nt.nodes.new("ShaderNodeRGBToBW")
        sq = nt.nodes.new("ShaderNodeMath")
        sq.operation = "SQRT"
        ma = nt.nodes.new("ShaderNodeMath")
        ma.operation, ma.use_clamp = "MULTIPLY_ADD", True
        ma.inputs[1].default_value, ma.inputs[2].default_value = gain, lo
        nt.links.new(tx.outputs["Color"], bw.inputs[0])
        nt.links.new(bw.outputs[0], sq.inputs[0])
        nt.links.new(sq.outputs[0], ma.inputs[0])
        nt.links.new(ma.outputs[0], tone.inputs["Value"])
    else:
        tone.inputs["Value"].default_value = TONE.get(base, 0.82)
    if base in INK_TEX:
        tx = nt.nodes.new("ShaderNodeTexImage")
        tx.image = bpy.data.images.load(ink_texture(*INK_TEX[base]), check_existing=True)
        tx.image.colorspace_settings.name = "Non-Color"
        ink = nt.nodes.new("ShaderNodeOutputAOV")
        ink.aov_name = "ink"
        nt.links.new(tx.outputs["Color"], ink.inputs["Value"])


# ----------------------------------------------------------------------------------------------------------------------
# Render: one Cycles pass into a multilayer EXR
# ----------------------------------------------------------------------------------------------------------------------

def line_style(name, thickness, split, stretch, wobble, fade):
    ls = bpy.data.linestyles.new(name)
    ls.color, ls.alpha, ls.thickness = (0, 0, 0), 1.0, thickness
    ls.thickness_position, ls.caps = "CENTER", "ROUND"
    ls.use_chaining, ls.chaining, ls.use_same_object = True, "PLAIN", True
    ls.use_split_length, ls.split_length = True, split
    ls.use_length_min, ls.length_min = True, 4.0
    g = ls.geometry_modifiers
    g.new("Sample", "SAMPLING").sampling = 2.0
    g.new("Stretch", "BACKBONE_STRETCHER").backbone_length = stretch
    p = g.new("Wobble", "PERLIN_NOISE_1D")
    p.frequency, p.amplitude, p.octaves, p.seed = 0.035, wobble, 2, 7
    n = g.new("Waver", "SPATIAL_NOISE")
    n.amplitude, n.scale, n.octaves, n.smooth = wobble * 0.6, 55.0, 2, True
    t = ls.thickness_modifiers
    along = t.new("Taper", "ALONG_STROKE")
    along.blend, along.mapping, along.value_min, along.value_max = "MULTIPLY", "CURVE", 0.0, 1.0
    cm = along.curve.curves[0]
    cm.points[0].location, cm.points[1].location = (0.0, 0.25), (1.0, 0.2)
    for x, y in ((0.12, 0.9), (0.5, 1.0), (0.85, 0.85)):
        cm.points.new(x, y)
    along.curve.update()
    nib = t.new("Nib", "CALLIGRAPHY")
    nib.blend, nib.orientation, nib.thickness_min, nib.thickness_max = "MULTIPLY", math.radians(55), 0.72, 1.22
    tn = t.new("Pressure", "NOISE")
    tn.blend, tn.amplitude, tn.period, tn.seed = "ADD", thickness * 0.22, 38.0, 3
    dist = t.new("Far", "DISTANCE_FROM_CAMERA")
    dist.blend, dist.mapping, dist.range_min, dist.range_max = "MULTIPLY", "LINEAR", fade[0], fade[1]
    dist.value_min, dist.value_max = 1.0, 0.45
    am = ls.alpha_modifiers.new("Pale", "DISTANCE_FROM_CAMERA")
    am.blend, am.mapping, am.invert, am.influence = "MULTIPLY", "LINEAR", True, 0.55
    am.range_min, am.range_max = fade[0], fade[1]
    return ls


def setup_freestyle(sc, P):
    sc.render.use_freestyle = True
    sc.render.line_thickness_mode = "ABSOLUTE"
    vl = sc.view_layers[0]
    fs = vl.freestyle_settings
    fs.mode, fs.as_render_pass = "EDITOR", True
    fs.use_smoothness, fs.use_culling = True, True
    fs.crease_angle = math.radians(P.get("crease", 128.0))
    k = P.get("line", 1.0)
    fade = P["fade"]
    sets = [
        ("Outline", dict(select_silhouette=True, select_border=True, select_contour=True, select_external_contour=True),
         line_style("Outline", 3.1 * k, 150, 4.0, 1.1, fade)),
        ("Crease", dict(select_crease=True), line_style("Crease", 2.0 * k, 110, 3.0, 0.8, fade)),
        ("Detail", dict(select_material_boundary=True, select_edge_mark=True), line_style("Detail", 1.35 * k, 90, 2.0, 0.6, fade)),
    ]
    for i, (name, flags, ls) in enumerate(sets):
        s = fs.linesets[0] if i == 0 else fs.linesets.new(name)
        s.name, s.linestyle = name, ls
        s.select_by_visibility, s.visibility, s.select_by_edge_types = True, "VISIBLE", True
        s.edge_type_combination, s.edge_type_negation = "OR", "INCLUSIVE"
        coll = bpy.data.collections.get("NoLines")
        if coll is not None:
            s.select_by_collection, s.collection, s.collection_negation = True, coll, "EXCLUSIVE"
        for attr in ("select_silhouette", "select_border", "select_contour", "select_external_contour", "select_crease",
                     "select_material_boundary", "select_edge_mark", "select_suggestive_contour", "select_ridge_valley"):
            setattr(s, attr, flags.get(attr, False))


def render(P, tag):
    sc = bpy.context.scene
    saved = dict(TONE)
    TONE.update(P.get("tones", {}))
    for m in bpy.data.materials:
        clay(m)
    for o in sc.objects:
        if o.type == "MESH" and not o.data.materials:
            o.data.materials.append(bpy.data.materials.get("M_Clay") or bpy.data.materials.new("M_Clay"))
            clay(o.data.materials[0])
    TONE.clear()
    TONE.update(saved)
    sc.render.engine = "CYCLES"
    cy = sc.cycles
    cy.device, cy.samples, cy.use_adaptive_sampling = "CPU", P.get("samples", 14), True
    cy.use_denoising, cy.denoiser = True, "OPENIMAGEDENOISE"
    cy.max_bounces, cy.diffuse_bounces, cy.glossy_bounces, cy.transmission_bounces = 2, 1, 0, 0
    cy.volume_bounces, cy.transparent_max_bounces = 0, 2
    sc.render.resolution_x, sc.render.resolution_y, sc.render.resolution_percentage = W, H, 100
    sc.render.film_transparent = True
    sc.view_settings.view_transform = "Standard"
    if sc.world is None:
        sc.world = bpy.data.worlds.new("Ambient")
    if not sc.world.use_nodes:
        sc.world.use_nodes = True
    nt = sc.world.node_tree
    bg = nt.nodes.get("Background")
    if bg is None:
        bg = nt.nodes.new("ShaderNodeBackground")
        out = nt.nodes.get("World Output") or nt.nodes.new("ShaderNodeOutputWorld")
        nt.links.new(bg.outputs[0], out.inputs["Surface"])
    bg.inputs[0].default_value = (1, 1, 1, 1)
    bg.inputs[1].default_value = P.get("ambient", 0.35)
    vl = sc.view_layers[0]
    vl.use_pass_z = vl.use_pass_normal = vl.use_pass_object_index = True
    for name in ("key", "amb", "glow"):
        if name not in vl.lightgroups:
            vl.lightgroups.add(name=name)
    sc.world.lightgroup = "amb"
    for o in sc.objects:
        if o.type == "LIGHT":
            o.lightgroup = "glow" if o.get("glow") else "key"
    for name in ("tone", "ink"):
        if name not in vl.aovs:
            a = vl.aovs.add()
            a.name, a.type = name, "VALUE"
    setup_freestyle(sc, P)
    sc.render.image_settings.media_type = "MULTI_LAYER_IMAGE"
    sc.render.image_settings.file_format = "OPEN_EXR_MULTILAYER"
    sc.render.image_settings.color_depth = "32"
    path = os.path.join(PREVIEW, tag + ".exr")
    sc.render.filepath = path
    t = time.time()
    bpy.ops.render.render(write_still=True)
    log(f"{tag}: rendered in {time.time() - t:.1f} s")
    return read_exr(path)


def read_exr(path):
    """{pass name: HxWxC float32} from a multi-part EXR (Blender 5 writes each pass as its own part)."""
    inp = oiio.ImageInput.open(path)
    out, i = {}, 0
    while inp.seek_subimage(i, 0):
        s = inp.spec()
        px = np.asarray(inp.read_image(i, 0, 0, s.nchannels, oiio.FLOAT)).reshape(s.height, s.width, s.nchannels)
        out[(s.getattribute("name") or str(i)).split(".", 1)[-1]] = px
        i += 1
    inp.close()
    return out


def read_image(path):
    buf = oiio.ImageBuf(path)
    s = buf.spec()
    return np.asarray(buf.get_pixels(oiio.FLOAT)).reshape(s.height, s.width, s.nchannels)


def save_png(path, img):
    """8-bit PNG of a float image in 0..1 (gray, RGB or RGBA; RGBA is written straight, not premultiplied)."""
    a = np.clip(np.asarray(img, np.float32), 0.0, 1.0)
    if a.ndim == 2:
        a = a[:, :, None]
    h, w, c = a.shape
    data = (a * 255.0 + 0.5).astype(np.uint8)
    raw = b"".join(b"\x00" + data[y].tobytes() for y in range(h))

    def chunk(tag, payload):
        return struct.pack(">I", len(payload)) + tag + payload + struct.pack(">I", zlib.crc32(tag + payload) & 0xFFFFFFFF)

    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, {1: 0, 2: 4, 3: 2, 4: 6}[c], 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(raw, 7)) + chunk(b"IEND", b""))


# ----------------------------------------------------------------------------------------------------------------------
# numpy toolkit
# ----------------------------------------------------------------------------------------------------------------------

def smoothstep(e0, e1, x):
    t = np.clip((np.asarray(x, np.float32) - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def hash2(a, b, seed):
    """Deterministic 0..1 per integer pair (the GLSL sine hash, in float64)."""
    v = np.sin(np.asarray(a, np.float64) * 127.1 + np.asarray(b, np.float64) * 311.7 + seed * 74.7) * 43758.5453
    return (v - np.floor(v)).astype(np.float32)


def _box(a, r, axis):
    p = np.pad(a, [(r + 1, r) if i == axis else (0, 0) for i in range(a.ndim)], mode="edge")
    c = np.cumsum(p, axis=axis, dtype=np.float64)
    n = a.shape[axis]
    hi = np.take(c, np.arange(2 * r + 1, 2 * r + 1 + n), axis=axis)
    lo = np.take(c, np.arange(0, n), axis=axis)
    return ((hi - lo) / (2 * r + 1)).astype(np.float32)


def blur(a, sigma):
    """Gaussian-ish blur: three box passes per axis."""
    r = int(round(max(sigma, 0.0) * 0.95))
    if r < 1:
        return a.astype(np.float32)
    for _ in range(3):
        a = _box(_box(a, r, 0), r, 1)
    return a


def noise(h, w, cell, seed):
    """Smooth value noise in -1..1 with features about `cell` px across."""
    rng = np.random.default_rng(seed)
    g = rng.uniform(-1.0, 1.0, (int(h / cell) + 3, int(w / cell) + 3)).astype(np.float32)
    y, x = np.arange(h, dtype=np.float32) / cell, np.arange(w, dtype=np.float32) / cell
    y0, x0 = y.astype(int), x.astype(int)
    fy, fx = y - y0, x - x0
    sy, sx = (fy * fy * (3 - 2 * fy))[:, None], (fx * fx * (3 - 2 * fx))[None, :]
    a, b = g[y0][:, x0], g[y0][:, x0 + 1]
    c, d = g[y0 + 1][:, x0], g[y0 + 1][:, x0 + 1]
    top, bot = a + (b - a) * sx, c + (d - c) * sx
    return top + (bot - top) * sy


def fbm(h, w, cell, seed, octaves=3):
    out, amp, tot = np.zeros((h, w), np.float32), 1.0, 0.0
    for o in range(octaves):
        out += amp * noise(h, w, max(cell / 2 ** o, 2.0), seed + 17 * o)
        tot += amp
        amp *= 0.5
    return out / tot


def up(a, k=SS):
    """Nearest-neighbour enlargement (fields that are smooth anyway)."""
    return np.repeat(np.repeat(a, k, axis=0), k, axis=1)


def up_smooth(a, k=SS):
    return blur(up(a, k), k * 0.6)


def down(a, k=SS):
    h, w = a.shape[0] // k, a.shape[1] // k
    return a[:h * k, :w * k].reshape(h, k, w, k, *a.shape[2:]).mean(axis=(1, 3))


def over(*layers):
    """Ink coverages combined as overlapping strokes of one ink."""
    out = np.zeros_like(layers[0])
    for l in layers:
        out = out + l - out * l
    return out


def strokes_on(canvas, pts, width, alpha=1.0):
    """Rasterise a polyline of round-capped segments (px) into `canvas` (max coverage); width per point or scalar."""
    pts = np.asarray(pts, np.float32)
    wid = np.broadcast_to(np.asarray(width, np.float32), (len(pts),))
    al = np.broadcast_to(np.asarray(alpha, np.float32), (len(pts),))
    h, w = canvas.shape
    for i in range(len(pts) - 1):
        a, b = pts[i], pts[i + 1]
        r0, r1 = wid[i] * 0.5, wid[i + 1] * 0.5
        rm = max(r0, r1) + 1.5
        x0, x1 = int(max(min(a[0], b[0]) - rm, 0)), int(min(max(a[0], b[0]) + rm + 1, w))
        y0, y1 = int(max(min(a[1], b[1]) - rm, 0)), int(min(max(a[1], b[1]) + rm + 1, h))
        if x1 <= x0 or y1 <= y0:
            continue
        yy, xx = np.mgrid[y0:y1, x0:x1].astype(np.float32)
        d = b - a
        L2 = float(d @ d) + 1e-6
        t = np.clip(((xx - a[0]) * d[0] + (yy - a[1]) * d[1]) / L2, 0.0, 1.0)
        dist = np.hypot(xx - (a[0] + t * d[0]), yy - (a[1] + t * d[1]))
        r = r0 + (r1 - r0) * t
        cov = np.clip(r - dist + 0.5, 0.0, 1.0) * (al[i] + (al[i + 1] - al[i]) * t)
        np.maximum(canvas[y0:y1, x0:x1], cov, out=canvas[y0:y1, x0:x1])


def hand_line(p0, p1, seed, wobble=0.8, step=3.0):
    """Points of a hand-drawn straight line: a slow wobble across it."""
    p0, p1 = np.asarray(p0, np.float32), np.asarray(p1, np.float32)
    L = float(np.hypot(*(p1 - p0)))
    n = max(int(L / step), 2)
    t = np.linspace(0.0, 1.0, n, dtype=np.float32)
    nrm = np.array((-(p1 - p0)[1], (p1 - p0)[0]), np.float32) / max(L, 1e-6)
    rng = np.random.default_rng(seed)
    k = np.arange(1, 5)
    ph, amp = rng.uniform(0, 6.283, 4), rng.uniform(0.3, 1.0, 4) / k
    off = (amp[None, :] * np.sin(np.pi * t[:, None] * k[None, :] * (L / 260.0 + 1.0) + ph[None, :])).sum(1)
    off = off / max(np.abs(off).max(), 1e-6) * wobble
    return p0[None, :] + (p1 - p0)[None, :] * t[:, None] + nrm[None, :] * off[:, None]


# ----------------------------------------------------------------------------------------------------------------------
# Hatching
# ----------------------------------------------------------------------------------------------------------------------

class Strokes:
    """One family of parallel pen strokes at a given angle over the pixels listed (supersampled coordinates)."""

    def __init__(self, xs, ys, angle, spacing, seed, phase=0.0, dash=(55.0, 150.0), gap=(2.5, 9.0), warp=None):
        s = spacing * SS
        a = math.radians(angle)
        ca, sa = math.cos(a), math.sin(a)
        u = xs * ca - ys * sa                      # along the stroke (page angle counter-clockwise; image y is down)
        v = xs * sa + ys * ca                      # across
        if warp is not None:
            v = v + warp
        v = v + phase * s
        k = np.floor(v / s + 0.5)
        r1, r2 = hash2(k, 0.0, seed), hash2(k, 1.0, seed)
        period = (dash[0] + (dash[1] - dash[0]) * r2) * SS
        q = u / period + r1 * 13.0
        j = np.floor(q)
        t = (q - j) * period
        g = (gap[0] + (gap[1] - gap[0]) * hash2(k, j, seed + 2)) * SS
        seg = period - g
        tt = t - g
        ramp = np.clip(np.minimum(tt, seg - tt) / (9.0 * SS), 0.0, 1.0)
        self.taper = np.where(tt > 0, np.sqrt(ramp), 0.0).astype(np.float32)
        off = (hash2(k, j, seed + 3) - 0.5) * 1.1 * SS
        tilt = (hash2(k, j, seed + 4) - 0.5) * math.radians(2.4)
        wave = 0.45 * SS * np.sin(u / (31.0 * SS) + r1 * 6.283)
        centre = k * s + off + (tt - seg * 0.5) * tilt + wave
        self.d = np.abs(v - centre).astype(np.float32)
        self.jit = (hash2(k, j, seed + 5) - 0.5) * 0.14
        self.wmul = (0.82 + 0.36 * hash2(k, j, seed + 6)).astype(np.float32)

    def ink(self, tone, thr, width, wmap, full=0.16):
        g = np.clip((tone - thr - self.jit) / full, 0.0, 1.0)
        swell = 1.0 + 0.5 * smoothstep(0.8, 1.0, tone)
        hw = 0.5 * width * SS * self.wmul * self.taper * wmap * swell * np.sqrt(g)
        return np.clip((hw - self.d) / (0.8) + 0.5, 0.0, 1.0) * (hw > 0.35 * SS)


# (spacing px, width px, threshold, angle offset from the patch direction, phase[, dash lengths, gaps]) per layer
LAYERS = {
    "default": [(9.0, 2.3, 0.14, 0.0, 0.0), (10.0, 2.1, 0.5, -68.0, 0.25), (9.0, 2.0, 0.7, 0.0, 0.5), (11.0, 2.1, 0.84, 38.0, 0.1)],
    "ground": [(8.0, 2.1, 0.2, 0.0, 0.0, (70.0, 190.0), (3.0, 14.0)), (8.0, 2.0, 0.48, 0.0, 0.5, (70.0, 190.0), (3.0, 14.0)),
               (12.0, 2.0, 0.75, 9.0, 0.2)],
    "water": [(13.0, 2.0, 0.1, 0.0, 0.0, (80.0, 300.0), (14.0, 70.0)), (13.0, 2.0, 0.42, 0.0, 0.5, (60.0, 220.0), (10.0, 50.0)),
              (13.0, 2.0, 0.72, 0.0, 0.25, (60.0, 200.0), (6.0, 30.0))],
}
LAYER_OF = {GROUND: "ground", WATER: "water"}


def hatch(tone, kinds, normals_cam, base_angle, wmap, seed=1):
    """Hatching (supersampled coverage) for a tone map in 0..1 at plate resolution. Each pixel's stroke direction is
    picked per kind: fixed, or the surface's (perpendicular to the screen-space normal) blended with the plate's base
    direction, smoothed and quantised to 30-degree patches with dithered borders."""
    h, w = tone.shape
    nx, ny = normals_cam[..., 0], normals_cam[..., 1]
    m = np.hypot(nx, ny)
    form = np.zeros((h, w), np.float32)
    for k, f in FORM.items():
        form[kinds == k] = f
    wgt = smoothstep(0.25, 0.75, m) * form
    surf = np.arctan2(ny, nx) + np.pi / 2                       # along the surface's contour (page angle)
    base = math.radians(base_angle)
    zx = wgt * np.cos(2 * surf) + (1 - wgt) * math.cos(2 * base)
    zy = wgt * np.sin(2 * surf) + (1 - wgt) * math.sin(2 * base)
    zx, zy = blur(zx, 6.0), blur(zy, 6.0)
    ang = 0.5 * np.arctan2(zy, zx) + np.radians(9.0) * fbm(h, w, 60.0, seed + 40, 2)
    step = math.radians(30.0)
    bins = np.mod(np.round((ang - base) / step), 6).astype(np.int8)
    for k, a in FIXED.items():
        bins[kinds == k] = -1 - k                               # a bin of their own
    T2 = up_smooth(tone)
    B2 = up(bins)
    K2 = up(kinds)
    W2 = up_smooth(wmap)
    ys, xs = np.mgrid[0:h * SS, 0:w * SS].astype(np.float32)
    warp = up_smooth(fbm(h, w, 110.0, seed + 7, 2)) * 2.2 * SS
    out = np.zeros((h * SS, w * SS), np.float32)
    live = T2 > 0.08
    for b in np.unique(B2[live]):
        sel = live & (B2 == b)
        if not sel.any():
            continue
        iy, ix = np.nonzero(sel)
        X, Y, T, Wm = xs[iy, ix], ys[iy, ix], T2[iy, ix], W2[iy, ix]
        if b < 0:
            kind = -1 - int(b)
            angle0, layers = FIXED[kind], LAYERS[LAYER_OF.get(kind, "default")]
        else:
            angle0, layers = base_angle + 30.0 * int(b), LAYERS["default"]
        acc = np.zeros(len(iy), np.float32)
        for li, layer in enumerate(layers):
            sp, wd, thr, dang, ph = layer[:5]
            extra = dict(dash=layer[5], gap=layer[6]) if len(layer) > 5 else {}
            st = Strokes(X, Y, angle0 + dang, sp, seed * 31 + li * 7 + (int(b) + 9) * 101, ph, warp=warp[iy, ix], **extra)
            acc = acc + st.ink(T, thr, wd, Wm) * (1.0 - acc)
        out[iy, ix] = acc
    return out


# ----------------------------------------------------------------------------------------------------------------------
# Page furniture
# ----------------------------------------------------------------------------------------------------------------------

_MONOGRAM = None


def monogram():
    """'S3' in EB Garamond Bold as coverage, CARTOUCHE px square (a Blender text object rendered flat by Workbench)."""
    global _MONOGRAM
    if _MONOGRAM is not None:
        return _MONOGRAM
    sc = reset()
    cu = bpy.data.curves.new("S3", "FONT")
    cu.body, cu.font = "S3", bpy.data.fonts.load(FONT)
    cu.align_x, cu.align_y = "CENTER", "CENTER"
    cu.space_character = 0.92
    ob = bpy.data.objects.new("S3", cu)
    sc.collection.objects.link(ob)
    cd = bpy.data.cameras.new("M")
    cd.type, cd.ortho_scale = "ORTHO", 1.0
    cam = bpy.data.objects.new("M", cd)
    cam.location = (0, 0, 5)
    sc.collection.objects.link(cam)
    sc.camera = cam
    bpy.context.view_layer.update()
    bb = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
    cx, cy = (min(v.x for v in bb) + max(v.x for v in bb)) / 2, (min(v.y for v in bb) + max(v.y for v in bb)) / 2
    gh = max(v.y for v in bb) - min(v.y for v in bb)
    cam.location = (cx, cy - gh * 0.02, 5)
    cd.ortho_scale = gh / 0.5                    # the glyphs take half the cartouche's height
    n = CARTOUCHE * 4
    sc.render.engine = "BLENDER_WORKBENCH"
    sc.display.shading.light, sc.display.shading.color_type = "FLAT", "SINGLE"
    sc.display.shading.single_color = (1, 1, 1)
    sc.render.film_transparent = True
    sc.render.resolution_x = sc.render.resolution_y = n
    sc.display.render_aa = "16"
    path = os.path.join(PREVIEW, "monogram.png")
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    _MONOGRAM = down(read_image(path)[..., 3], 4)
    return _MONOGRAM


def frame_layer(seed=5):
    """The hand-ruled double frame and the cartouche (gold), and the cartouche's knock-out (where the plate stays bare)."""
    g = np.zeros((H, W), np.float32)
    rng = np.random.default_rng(seed)

    def rect(inset, width, overshoot, s):
        x0, y0, x1, y1 = inset, inset, W - inset, H - inset
        sides = [((x0 - overshoot, y0), (x1 + overshoot, y0)), ((x1, y0 - overshoot), (x1, y1 + overshoot)),
                 ((x1 + overshoot, y1), (x0 - overshoot, y1)), ((x0, y1 + overshoot), (x0, y0 - overshoot))]
        for i, (a, b) in enumerate(sides):
            pts = hand_line(a, b, s + i, wobble=0.55)
            n = len(pts)
            t = np.linspace(0, 1, n)
            wv = width * (1.0 + 0.09 * np.sin(t * rng.uniform(5, 11) + rng.uniform(0, 6)) + 0.04 * rng.standard_normal(n).cumsum() / np.sqrt(n))
            al = 0.9 + 0.1 * np.sin(t * rng.uniform(3, 7) + rng.uniform(0, 6))
            strokes_on(g, pts, wv, al)

    rect(RULE_OUTER + RULE_W / 2, RULE_W, 0.0, seed)
    rect(RULE_OUTER + RULE_W + RULE_GAP + RULE_IN_W / 2, RULE_IN_W, 1.6, seed + 10)
    # the cartouche: a double square inside the bottom-right corner, the monogram in it
    m = 6.0
    x1, y1 = W - INNER - m, H - INNER - m
    x0, y0 = x1 - CARTOUCHE, y1 - CARTOUCHE
    for inset, wd, s in ((1.0, 2.2, seed + 20), (5.5, 1.1, seed + 30)):
        a, b = (x0 + inset, y0 + inset), (x1 - inset, y1 - inset)
        for i, (p, q) in enumerate((((a[0], a[1]), (b[0], a[1])), ((b[0], a[1]), (b[0], b[1])), ((b[0], b[1]), (a[0], b[1])), ((a[0], b[1]), (a[0], a[1])))):
            strokes_on(g, hand_line(p, q, s + i, wobble=0.3, step=2.0), wd)
    mono = monogram()
    iy, ix = int(round(y0)), int(round(x0))
    region = g[iy:iy + CARTOUCHE, ix:ix + CARTOUCHE]
    np.maximum(region, mono[:region.shape[0], :region.shape[1]], out=region)
    knock = np.ones((H, W), np.float32)
    km = 7
    knock[int(y0) - km:int(y1) + km, int(x0) - km:int(x1) + km] = 0.0
    knock = np.minimum(knock, 1.0)
    return g, blur(knock, 2.0)


def vignette(seed=3, band=120.0):
    """1 inside, fading to 0 toward the frame's inner rule along an irregular, rounded border."""
    y, x = np.mgrid[0:H, 0:W].astype(np.float32)
    lo = INNER + 10.0
    dx = np.minimum(x - lo, (W - lo) - x)
    dy = np.minimum(y - lo, (H - lo) - y)
    corner = band - np.hypot(np.maximum(band - dx, 0), np.maximum(band - dy, 0))
    e = np.minimum(np.minimum(dx, dy), corner) + fbm(H, W, 140.0, seed, 3) * band * 0.45
    return smoothstep(0.0, band, e)


# ----------------------------------------------------------------------------------------------------------------------
# Extras drawn in 2D
# ----------------------------------------------------------------------------------------------------------------------

def marine_snow(count, seed, avoid=None):
    """Sparse specks of drifting silt: dots of 1.5-3 px."""
    out = np.zeros((H, W), np.float32)
    rng = np.random.default_rng(seed)
    for _ in range(count):
        x, y = rng.uniform(INNER, W - INNER), rng.uniform(INNER, H - INNER)
        if avoid is not None and avoid[int(y), int(x)] > 0.5:
            continue
        r = rng.uniform(0.8, 1.6) * (1.6 if rng.random() < 0.08 else 1.0)
        a = rng.uniform(0.5, 0.9)
        strokes_on(out, [(x, y), (x + rng.uniform(-0.6, 0.6), y + rng.uniform(-0.6, 0.6))], 2 * r, a)
    return out


def water_lines(region, seed, spacing=15.0, width=2.0, density=1.0):
    """A few long horizontal strokes where `region` (plate-size 0..1) says there is open water."""
    h, w = region.shape
    ys, xs = np.mgrid[0:h * SS, 0:w * SS].astype(np.float32)
    R = up_smooth(region)
    st = Strokes(xs.ravel(), ys.ravel(), 0.0, spacing, seed, dash=(90.0, 260.0), gap=(12.0, 50.0))
    tone = (R.ravel() * density).astype(np.float32)
    ink = st.ink(tone, 0.15, width, np.ones_like(tone), full=0.35)
    return down(ink.reshape(h * SS, w * SS))


def open_water(seed, spacing=18.0, amount=0.5, ground=None):
    """An extra for seabed plates: a few long horizontal strokes in the open water (the empty background, and the
    seabed where distance has faded it out), in drifts, more of them low in the picture, kept clear of silhouettes."""
    def fn(ps):
        cov = ps["Combined"][..., 3]
        region = 1.0 - np.clip(blur(cov, 3.0) * 1.6, 0.0, 1.0)
        if ground:
            kinds = np.round(ps["Object Index"][..., 0])
            far = smoothstep(ground[0], ground[1], ps["Depth"][..., 0])
            region = np.maximum(region, cov * (kinds == GROUND) * far)
        y = np.linspace(0.0, 1.0, H, dtype=np.float32)[:, None]
        drift = smoothstep(-0.1, 0.45, fbm(H, W, 230.0, seed, 3))
        return water_lines(region * drift * (0.3 + 0.7 * y) * amount, seed, spacing)
    return fn


def radiating(centre, r0, r1, count, seed, width=2.0, squash=1.0):
    """Short strokes radiating from a point (a burning flare); squash < 1 flattens the burst onto a floor."""
    out = np.zeros((H, W), np.float32)
    rng = np.random.default_rng(seed)
    centre = np.asarray(centre, np.float32)
    for i in range(count):
        a = (i + rng.uniform(-0.3, 0.3)) / count * 2 * math.pi
        ra, rb = r0 * rng.uniform(0.85, 1.15), r1 * rng.uniform(0.6, 1.2)
        d = np.array((math.cos(a), math.sin(a) * squash))
        p = [centre + d * ra, centre + d * (ra + rb) * 0.5, centre + d * rb]
        strokes_on(out, p, [width * 0.9, width, 0.6], 1.0)
    return out


def beam_wedge(apex, target, half_angle):
    """A lamp's cone on the plate: its apex (px), the central direction and the two edge directions (radians)."""
    A, _ = project(apex)
    a, t = Vector(apex), Vector(target)
    d = (t - a).normalized()
    L = (t - a).length
    u = d.orthogonal().normalized()
    v = d.cross(u)
    r = L * math.tan(math.radians(half_angle))
    c, _ = project(target)
    a0 = math.atan2(c[1] - A[1], c[0] - A[0])
    rel = []
    for k in range(64):
        phi = k / 64 * 2 * math.pi
        q, _ = project(tuple(a + d * L + (u * math.cos(phi) + v * math.sin(phi)) * r))
        rel.append((math.atan2(q[1] - A[1], q[0] - A[0]) - a0 + math.pi) % (2 * math.pi) - math.pi)
    return dict(apex=A, centre=a0, lo=a0 + min(rel), hi=a0 + max(rel), reach=float(np.hypot(*(c - A))))


def wedge_mask(w, halo=9.0, soft=3.0, over=1.35):
    """1 inside a beam's wedge on the plate and `halo` px beyond its edges (soft over `soft` px), fading out a little
    past its target."""
    y, x = np.mgrid[0:H, 0:W].astype(np.float32)
    ang = np.arctan2(y - w["apex"][1], x - w["apex"][0])
    rel = (ang - w["centre"] + np.pi) % (2 * np.pi) - np.pi
    lo, hi = w["lo"] - w["centre"], w["hi"] - w["centre"]
    dist = np.hypot(x - w["apex"][0], y - w["apex"][1])
    inside = np.minimum(rel - lo, hi - rel) * dist             # px inside the nearer edge (negative outside)
    m = smoothstep(-halo - soft, -halo + soft, inside)
    return m * smoothstep(w["reach"] * over, w["reach"] * (over - 0.3), dist)


def beam_lines(w, seed, width=1.8, start=0.0, end=1.08):
    """The beam's two edges as light pen lines, thinning and fading out over the last third toward the lit end."""
    out = np.zeros((H, W), np.float32)
    for i, ang in enumerate((w["lo"], w["hi"])):
        d = np.array((math.cos(ang), math.sin(ang)), np.float32)
        p0, p1 = w["apex"] + d * w["reach"] * start, w["apex"] + d * w["reach"] * end
        pts = hand_line(p0, p1, seed + i, wobble=1.2)
        t = np.linspace(0.0, 1.0, len(pts))
        strokes_on(out, pts, width * (1.0 - 0.4 * t), 0.95 * smoothstep(1.0, 0.65, t))
    return out


# ----------------------------------------------------------------------------------------------------------------------
# Inking a plate
# ----------------------------------------------------------------------------------------------------------------------

def ink_plate(P, ps):
    t0 = time.time()
    comb = ps["Combined"]
    cov = comb[..., 3]
    inv = 1.0 / np.maximum(cov, 1e-3)
    solid = cov > 0.5

    def lit(name, pct, sigma):
        v = blur((ps[name][..., :3].mean(axis=2) * inv).astype(np.float32), sigma)
        ref = float(np.percentile(v[solid], pct)) if solid.any() else 1.0
        return np.clip(v / max(ref, 1e-5), 0.0, 1.0)

    key, amb = lit("Combined_key", P.get("white", 97.0), 1.0), lit("Combined_amb", 92.0, 2.5)
    aw = P.get("amb_w", 0.38)
    bright = np.clip(key * (1.0 - aw) + amb * aw, 0.0, 1.0)
    if any(o.get("glow") for o in bpy.context.scene.objects):
        bright = np.maximum(bright, lit("Combined_glow", P.get("glow_white", 98.5), 1.0))
    tone_aov = np.clip(ps["tone"][..., 0] * inv, 0.0, 1.0)
    printed = np.clip(ps["ink"][..., 0] * inv, 0.0, 1.0) * cov
    depth = ps["Depth"][..., 0]
    kinds = np.round(ps["Object Index"][..., 0]).astype(np.int8)
    kinds[~solid] = 0

    # tone: 1 - light x local tone, remapped; distance pales it
    raw = 1.0 - bright ** P.get("gamma", 1.0) * tone_aov
    lo, hi = P.get("tone", (0.12, 0.85))
    tone = np.clip((raw - lo) / (hi - lo), 0.0, 1.0) * cov
    near, far = P["fade"]
    dist = smoothstep(near, far, np.where(solid, depth, far))
    tone = tone * (1.0 - P.get("far_pale", 0.45) * dist)
    for k, (floor, gain) in P.get("kind_tone", {}).items():
        tone = np.where(kinds == k, np.maximum(tone * gain, floor * cov), tone)
    if "ground" in P:
        g0, g1 = P["ground"]
        is_ground = (kinds == GROUND) | (kinds == WATER)
        tone = np.where(is_ground, tone * smoothstep(g1, g0, depth), tone)
    for fn in P.get("tone_fx", ()):
        tone = fn(tone, ps)
    tone = blur(tone, 1.2)

    # stroke direction from the camera-space normal
    cam = bpy.context.scene.camera
    rinv = np.array(cam.matrix_world.to_3x3().inverted(), np.float32)
    n_cam = ps["Normal"][..., :3] @ rinv.T
    n_cam[..., 1] *= 1.0                                         # camera y up = page y up

    vig = vignette(P.get("seed", 1) + 3)
    if "mask" in P:
        vig = vig * P["mask"]()
    wmap = vig * (1.0 - 0.45 * dist)
    hatch2 = hatch(tone, kinds, n_cam, P.get("angle", 52.0), wmap, P.get("seed", 1))
    hatched = down(hatch2)

    lines = ps["Freestyle"][..., 3]
    lines = lines * (0.55 + 0.45 * vig) * smoothstep(0.0, 0.5, vig)
    printed = printed * (1.0 - 0.6 * dist) * vig
    extras = np.zeros((H, W), np.float32)
    for fn in P.get("extras", ()):
        extras = over(extras, fn(ps) * smoothstep(0.0, 0.6, vig))
    ink = over(hatched * smoothstep(0.0, 0.25, vig), lines, printed * 0.9, extras)

    gold, knock = frame_layer(P.get("seed", 1) + 11)
    ink *= knock
    a = gold + ink * (1.0 - gold)
    rgb = (GOLD[None, None, :] * gold[..., None] + INK[None, None, :] * (ink * (1.0 - gold))[..., None]) / np.maximum(a, 1e-6)[..., None]
    rgb = np.where(a[..., None] > 1e-6, rgb, INK[None, None, :])
    log(f"inked in {time.time() - t0:.1f} s")
    if DEBUG:
        save_png(os.path.join(PREVIEW, f"{P['tag']}_maps.png"),
                 np.concatenate([bright, tone, tone_aov * cov, kinds / 6.0], axis=1)[::2, ::2])
    return np.concatenate([rgb, a[..., None]], axis=2)


# ----------------------------------------------------------------------------------------------------------------------
# Sets: the station's hangar and the chapel's quay, laid out as their scene builders lay them
# ----------------------------------------------------------------------------------------------------------------------

def at(pos, yaw, off):
    """A point given in a placed object's frame (Unity yaw), in world space."""
    s, c = math.sin(math.radians(yaw)), math.cos(math.radians(yaw))
    return (pos[0] + off[0] * c + off[2] * s, pos[1] + off[1], pos[2] - off[0] * s + off[2] * c)


def shadowless(*placed):
    """Let the key light through these (the hangar's shell: the key stands in for its lamps, which light it from inside)."""
    for objs in placed:
        for o in objs.values():
            o.visible_shadow = False


def wall_piece(pos, yaw, row, along, wall):
    """SceneBuilder.WallPiece: portholes on the upper row and the port wall's stern end, a sealed door per long wall."""
    piece = "SM_Kit_Wall_4x4"
    if row == 1 or (row == 0 and wall == "port" and along <= -14):
        piece = "SM_Kit_WallPorthole_4x4"
    door = row == 0 and ((wall == "port" and along == 14) or (wall == "stern" and along == 2))
    if door:
        piece = "SM_Kit_WallDoor_4x4"
    shadowless(place(piece, pos, yaw))
    if door:
        shadowless(place("SM_Kit_BulkheadDoor", at(pos, yaw, (-0.9, 0.0, 0.15)), yaw))


def station_hall(x0=-12.0, x1=8.0, z0=-20.0, z1=16.0, upper=True, water=True, ceiling=False):
    """SceneBuilder.BuildHangar within x0..x1, z0..z1: the deck plates (drawn without contours, as a floor is), the pool's
    rims, two rows of wall modules, the pillars, pipe bundles and cable runs, the caged wall lamps and the pool's water."""
    def inside(x, z, pad=2.1):
        return x0 - pad <= x <= x1 + pad and z0 - pad <= z <= z1 + pad

    floors = []
    for z in range(-14, 11, 4):
        for x in (-10, -6, 6):
            if inside(x, z):
                grate = x == -10 and -15 < z < -5
                floors.append(place("SM_Kit_FloorGrate_4x4" if grate else "SM_Kit_Floor_4x4", (x, 0, z), kind=GROUND))
    for x in range(-10, 7, 4):
        for z in (14, -18):
            if inside(x, z):
                floors.append(place("SM_Kit_Floor_4x4", (x, 0, z), kind=GROUND))
    no_lines(*floors)
    for z in range(-14, 11, 4):
        port = "SM_Kit_PoolEdge_4_GapStart" if z == -2 else "SM_Kit_PoolEdge_4_GapEnd" if z == 2 else "SM_Kit_PoolEdge_4"
        if inside(-5, z):
            place(port, (-5, -0.01, z), 90)
        if inside(5, z):
            place("SM_Kit_PoolEdge_4", (5, -0.01, z), -90)
    for x in (-2, 2):
        if inside(x, 13):
            place("SM_Kit_PoolEdge_4", (x, -0.01, 13), 180)
        if inside(x, -17):
            place("SM_Kit_PoolEdge_4", (x, -0.01, -17), 0)
    for row in ((0, 1) if upper else (0,)):
        for z in range(-18, 15, 4):
            if inside(-12, z):
                wall_piece((-12, row * 4, z), 90, row, z, "port")
            if inside(8, z):
                wall_piece((8, row * 4, z), -90, row, z, "starboard")
        for x in range(-10, 7, 4):
            if inside(x, 16):
                wall_piece((x, row * 4, 16), 180, row, x, "bow")
            if inside(x, -20):
                wall_piece((x, row * 4, -20), 0, row, x, "stern")
    for z in (-16, -8, 0, 8):
        for x in (-11.65, 7.65):
            if inside(x, z):
                for y in ((0, 4) if upper else (0,)):
                    shadowless(place("SM_Kit_Pillar", (x, y, z)))
    for z in range(-20, 16, 4):
        if inside(-11.7, z + 2):
            shadowless(place("SM_Kit_PipeBundle_4", (-11.7, 3.4, z), -90))
        if upper and inside(7.86, z + 2):
            shadowless(place("SM_Kit_CableRun_4", (7.86, 6.2, z + 4), 90))
    for z in (-12, -4, 4, 12):
        if inside(-12, z):
            shadowless(place("SM_Kit_Lamp_Cage", (-12.0, 2.7, z), 90))
        if inside(8, z - 2):
            shadowless(place("SM_Kit_Lamp_Cage", (8.0, 2.7, z - 2), -90))
    if ceiling:
        # the ceiling, its beams and the pendant lamps (they let the key light through: it stands in for the lamps)
        roof = []
        for x in range(-10, 7, 4):
            for z in range(-18, 15, 4):
                if inside(x, z):
                    roof.append(place("SM_Kit_Ceiling_4x4", (x, 8, z)))
        for z in (-16, -8, 0, 8):
            for x in range(-12, 8, 4):
                if inside(x + 2, z):
                    roof.append(place("SM_Kit_Beam_4", (x, 7.55, z)))
        for p in ((-8, 8, -14), (-8, 8, -6), (-8, 8, 2), (-8, 8, 10), (6, 8, -12), (6, 8, -2), (6, 8, 8), (-4, 8, 14), (2, 8, 14),
                  (-4, 8, -18), (2, 8, -18)):
            if inside(p[0], p[2]):
                roof.append(place("SM_Kit_Lamp_Dome", p))
        shadowless(*roof)
    if water:
        ground_plane(-0.4, (8.0, 28.0), WATER, (0.0, -2.0), "M_Water")


def station_railings():
    for x in (-4.0, 0.0):
        place("SM_Kit_Railing_4", (x, 0, 12.15))
        place("SM_Kit_Railing_4", (x, 0, -16.15))
    place("SM_Kit_RailPost", (4.0, 0, 12.15))
    place("SM_Kit_RailPost", (4.0, 0, -16.15))


def explorer(pos, yaw=0.0, hatch=0.0, interior=False):
    """The Explorer; hatch = how far the outer hatch is open (1 = SubDoor's full -100 degrees about the boat's forward
    axis, through its hinge)."""
    objs = place("SM_Sub_Explorer", pos, yaw, drop=() if interior else ("Int_",))
    if hatch:
        bpy.context.view_layer.update()
        h = objs["Hatch_Outer"]
        fwd = (math.sin(math.radians(yaw)), 0.0, math.cos(math.radians(yaw)))
        unity_turn(h, unity_pos(h), fwd, -100.0 * hatch)
    return objs


QUAY = (62.0, -60.75, 416.0)          # ChapelBuilder.Site.Quay: the deck's top at the berth's edge
MOORED = (65.05, -59.95, 416.0)       # Site.Moored: the boat's root, its port hatch on the landing stage


def quay_site(tiles=("Seabed_5_6",)):
    place("SM_Chapel_Quay", QUAY, kind=STONE)
    place("SM_Chapel_Collar", (QUAY[0], QUAY[1], QUAY[2] + 10.0), kind=STONE)
    no_lines(place("SM_Env_Seabed", only=tiles, kind=GROUND))


def scrap(name, pos, rot=0.0, kind=SOLID, sink=0.0):
    """A piece of salvage set down on whatever is under `pos` (placed high, then dropped)."""
    return drop_onto(place(name, (pos[0], pos[1] + 1.5, pos[2]), rot, kind=kind), sink)


def ground_y(x, z, top):
    """The height (Unity y) of the first surface under (x, z), cast down from `top`."""
    bpy.context.view_layer.update()
    sc, dg = bpy.context.scene, bpy.context.evaluated_depsgraph_get()
    hit, loc = sc.ray_cast(dg, u2b((x, top, z)), Vector((0, 0, -1)))[:2]
    return loc.z if hit else top


def snow_avoid(ps):
    """Where marine snow is not sprinkled: over the divers."""
    return np.round(ps["Object Index"][..., 0]) == FIGURE


# ----------------------------------------------------------------------------------------------------------------------
# The plates
# ----------------------------------------------------------------------------------------------------------------------

def plate_frontispiece():
    """00: the Explorer in her cradle at the rest station, the dock clamps' arms on her hull, a diver on the starboard
    deck raising a hand; seen from high in the hangar's bow corner (SceneBuilder's layout)."""
    station_hall(ceiling=True)
    station_railings()
    for z in (-8.0, 7.0):
        place("SM_Prop_DockClamp", (-4.65, 0, z), 90)
        place("SM_Prop_DockClamp", (4.65, 0, z), -90)
    explorer((0, 0.8, 0))
    place("SM_Kit_Gangway", (-5.15, 0.015, 0.3), 90)
    place("SM_Notice_Checklist", (-5.0, 0, 2.2), -95)
    place("SM_Prop_Crane", (-6.0, 0, -12.0))
    place("SM_Prop_FuelPump", (-4.75, 0, -4.2), -90)
    place("SM_Prop_Terminal", (-4.75, 0, -3.1), -90)
    for z in (-9.6, 3.2, 11.4):
        place("SM_Prop_Bollard", (-4.55, 0, z))
    for z in (-9.6, 0.4, 11.4):
        place("SM_Prop_Bollard", (4.55, 0, z))
    place("SM_Prop_Barrel", (7.2, 0, 3.5))
    place("SM_Prop_Barrel", (6.5, 0, 4.25), 70)
    place("SM_Prop_Crate_Metal", (6.6, 0, -14.2), 12)
    place("SM_Prop_Crate_Metal", (6.4, 0, -12.7), -6)
    place("SM_Prop_Crate_Wood", (6.8, 0, -11.6), 3)
    place("SM_Prop_Bunk", (7.4, 0, 10.5), -90)
    diver((5.9, 0, 9.6), yaw=-35.0, layers=(("Interact", 60),))
    camera((7.4, 6.6, 15.4), (-1.0, -1.4, -2.6), lens=24)
    key_light(cam_dir(-0.45, 0.95, 0.3), 3.0, 4.0)
    return dict(fade=(8.0, 40.0), ambient=0.7, amb_w=0.4, tone=(0.36, 1.02), angle=58.0, line=0.85,
                kind_tone={WATER: (0.28, 1.0)})


def plate_station():
    """01: the port deck from the stern end: the fuel pump and its kiosk, a diver at the supply terminal seen from behind,
    the lockers, and the salvage counter with the day's scrap down the deck under its sign."""
    station_hall(-12.0, 8.0, -12.0, 16.0, ceiling=True)
    station_railings()
    place("SM_Prop_FuelPump", (-4.75, 0, -4.2), -90)
    place("SM_Prop_Terminal", (-4.75, 0, -3.1), -90)
    place("SM_Prop_Terminal", (-10.8, 0, -1.5), 90)
    place("SM_Prop_SalvageCounter", (-9.6, 0, 6.0), 90)
    place("SM_Prop_Terminal", (-9.6, 0, 8.1), 90)
    place("SM_Prop_UpgradeBench", (-11.3, 0, -9.5), 90)
    place("SM_Prop_Locker", (-11.6, 0, -5.6), 90)
    place("SM_Prop_Locker", (-11.6, 0, -4.9), 90)
    place("SM_Prop_Locker_Forced", (-11.6, 0, -4.2), 90)
    place("SM_Prop_Shelf", (-11.55, 0, 2.2), 90)
    place("SM_Kit_Gangway", (-5.15, 0.015, 0.3), 90)
    place("SM_Notice_Checklist", (-5.0, 0, 2.2), -95)
    place("SM_Prop_DockClamp", (-4.65, 0, 7.0), 90)
    for z in (-9.6, 3.2, 11.4):
        place("SM_Prop_Bollard", (-4.55, 0, z))
    for key, pos in (("Salvage", (-11.9, 2.45, 6.0)), ("Supplies", (-11.995, 2.55, -2.0)), ("Fuel", (-11.995, 2.6, -6.0)),
                     ("Dock", (-11.9, 4.6, 2.0))):
        place("SM_Sign_" + key, pos, 90)
    for key, pos in (("Memorial", (-11.9, 1.3, 1.0)), ("Crews", (-11.995, 1.25, 3.4)), ("Missing", (-11.995, 1.22, 3.85)),
                     ("Rates", (-11.995, 1.3, 4.45))):
        place("SM_Notice_" + key, pos, 90)
    place("SM_Prop_Table", (-8.2, 0, 11.2), 10)
    # stores waiting to go aboard (the stern deck's barrels, crates and gas bottles brought forward for the picture)
    place("SM_Prop_Barrel", (-7.0, 0, -5.0))
    place("SM_Prop_Barrel", (-6.35, 0, -5.45), 40)
    place("SM_Prop_Crate_Wood", (-7.9, 0, -5.7), -12)
    place("SM_Prop_Crate_Metal", (-6.0, 0, -1.2), 8)
    place("SM_Prop_GasTank", (-11.45, 0, -0.45), 80)
    place("SM_Prop_GasTank", (-11.45, 0, 0.1), 95)
    for name, x, z, rot in (("SM_Scrap_Lantern", -9.75, 5.2, 0), ("SM_Scrap_Chalice", -9.6, 5.75, 0),
                            ("SM_Scrap_BrassGear", -9.55, 6.5, (90, 20, 0)), ("SM_Scrap_Idol", -9.7, 7.05, 30)):
        scrap(name, (x, 0.0, z), rot)
    diver((-10.1, 0, -1.45), yaw=-90.0, layers=(("Interact", 60),))
    camera((-4.4, 2.6, -9.6), (-9.2, 0.75, 2.2), lens=27)
    key_light(cam_dir(0.55, 0.85, 0.25), 3.0, 4.0)
    return dict(fade=(5.0, 26.0), ambient=0.7, amb_w=0.4, tone=(0.3, 0.95), angle=58.0, line=0.9,
                kind_tone={WATER: (0.3, 1.0), GROUND: (0.27, 1.0)})


def plate_boat():
    """02: boarding: the pre-dive checklist board at the head of the gangway, and the Explorer in the cradle with her
    outer hatch swung open, from the port deck."""
    station_hall(-12.0, 8.0, -14.0, 14.0, ceiling=True)
    for z in (-8.0, 7.0):
        place("SM_Prop_DockClamp", (-4.65, 0, z), 90)
        place("SM_Prop_DockClamp", (4.65, 0, z), -90)
    explorer((0, 0.8, 0), hatch=1.0, interior=True)
    place("SM_Kit_Gangway", (-5.15, 0.015, 0.3), 90)
    place("SM_Notice_Checklist", (-5.0, 0, 2.2), -95)
    place("SM_Prop_FuelPump", (-4.75, 0, -4.2), -90)
    place("SM_Prop_Terminal", (-4.75, 0, -3.1), -90)
    for z in (-9.6, 3.2):
        place("SM_Prop_Bollard", (-4.55, 0, z))
    camera((-8.4, 1.62, 4.9), (-3.4, 1.55, 0.2), lens=30)
    key_light(cam_dir(-0.5, 0.85, 0.35), 3.0, 4.0)
    return dict(fade=(4.0, 24.0), ambient=0.7, amb_w=0.4, tone=(0.3, 0.95), angle=55.0,
                kind_tone={WATER: (0.3, 1.0), GROUND: (0.27, 1.0)})


def plate_diving():
    """03: on the seabed: a diver walking in his lead boots along the chapel's quay, left forearm raised to read the wrist
    gauge, the moored Explorer looming over him; marine snow."""
    quay_site()
    explorer(MOORED)
    diver((60.6, -60.75, 413.1), yaw=-160.0, layers=(("Walk_F", 20), ("Idle_Gauge", 100, "upper")))
    camera((59.3, -60.3, 409.3), (62.2, -57.7, 415.8), lens=24)
    key_light((0.25, 1.0, -0.2), 3.0, 8.0)
    return dict(fade=(5.0, 30.0), ambient=0.6, amb_w=0.42, tone=(0.28, 0.95), angle=60.0, ground=(14.0, 26.0),
                kind_tone={GROUND: (0.27, 1.0), STONE: (0.24, 1.0)},
                extras=(open_water(23, ground=(14.0, 26.0)), lambda ps: marine_snow(170, 21, snow_avoid(ps))))


def plate_salvage():
    """04: a still life of salvage on Marta's counter: brass gear, compass, chalice, lantern, pressure gauge, idol,
    thurible and the lectern's eagle."""
    shadowless(place("SM_Prop_SalvageCounter", (0, 0, 0)))
    for name, x, z, rot in (("SM_Scrap_LecternEagle", 0.62, -0.19, -10), ("SM_Scrap_Compass", 0.68, 0.18, -20),
                            ("SM_Scrap_BrassGear", 0.3, 0.2, (90, 35, 0)), ("SM_Scrap_Chalice", 0.25, -0.1, 0),
                            ("SM_Scrap_Idol", 0.0, 0.18, 25), ("SM_Scrap_Lantern", -0.2, -0.15, 20),
                            ("SM_Scrap_PressureGauge", -0.5, -0.06, 50), ("SM_Scrap_Thurible", -0.3, 0.25, (0, -15, 90))):
        scrap(name, (x, 0.0, z), rot)
    camera((1.45, 1.95, 1.2), (0.12, 1.15, -0.05), lens=32)
    key_light(cam_dir(-0.4, 0.85, 0.45), 3.0, 3.0)
    return dict(fade=(1.5, 6.0), ambient=0.75, amb_w=0.38, tone=(0.32, 1.0), angle=50.0, line=0.9,
                tones={"M_Kit_PaintBlack": 0.8, "M_Kit_PaintGreen": 0.88, "M_Kit_IronPlate": 0.88, "M_Kit_TreadPlate": 0.92,
                       "M_Kit_Grate": 0.88, "M_Kit_Wood": 0.86})


def plate_quota():
    """05: the quota: the expedition board under its sign at the bow wall, the chalkboard beside it, and the rates, the
    crews' notice, the memorial and the missing-boat poster (moved here from the port wall for the picture)."""
    station_hall(-12.0, -1.0, 9.0, 16.0)
    station_railings()
    place("SM_Prop_ExpeditionBoard", (-6.5, 0, 15.6), 180)
    place("SM_Notice_Chalkboard", (-9.95, 1.15, 15.995), 180)
    place("SM_Sign_Expeditions", (-6.5, 2.88, 15.9), 180)
    for key, pos in (("Rates", (-8.95, 1.35, 15.9)), ("Crews", (-8.3, 1.3, 15.9)), ("Memorial", (-4.55, 1.3, 15.9)),
                     ("Missing", (-3.95, 1.25, 15.9))):
        place("SM_Notice_" + key, pos, 180)
    place("SM_Prop_Table", (-8.2, 0, 11.2), 10)
    place("SM_Prop_Chair", (-9.65, 0, 12.0), 110)
    place("SM_Prop_Chair", (-6.95, 0, 10.45), -70)
    for x, z, yaw in ((-8.0, 11.3, 0), (-8.5, 11.0, 200)):
        scrap("SM_Prop_Mug", (x, 0.0, z), yaw)
    camera((-5.6, 1.7, 11.6), (-7.6, 1.6, 15.9), lens=24)
    key_light(cam_dir(-0.45, 0.85, 0.35), 3.0, 4.0)
    return dict(fade=(4.0, 18.0), ambient=0.7, amb_w=0.4, tone=(0.3, 0.95), angle=55.0, line=0.9,
                kind_tone={GROUND: (0.27, 1.0)})


def plate_chapel():
    """06: the Congregation: three hooded figures in the nave among the pews, the standing one caught in the beam of the
    onlooker's lamp (from just below the plate), a flare burning on the flags, the fallen bell among them (the chapel's
    own frame; for the picture arcade piers flank the aisle and the bell is brought up from the crypt)."""
    for room in ("SM_Chapel_Floors", "SM_Chapel_NaveWalls", "SM_Chapel_ChancelWalls", "SM_Chapel_ChancelArch", "SM_Chapel_Apse"):
        place(room, kind=STONE)
    place("SM_Chapel_Altar", (0, 0.4, 30.4), 180, kind=STONE)
    place("SM_Chapel_RoodScreen", (0, 0, 20.55), 180)
    place("SM_Chapel_TrussFallen", (0.803, 3.444, 10.9), (0, 0, 45.6))
    place("SM_Chapel_Truss", (0, 8, 16.9))
    for i, z in enumerate((5.0, 6.2, 7.4, 8.6, 13.6, 14.8, 16.0)):
        if i != 3:
            place("SM_Chapel_Pew", (-2.45 if i == 5 else -2.3, 0, z + (0.15 if i == 5 else 0.0)), 14 if i == 5 else 0)
        place("SM_Chapel_PewBroken" if i in (2, 6) else "SM_Chapel_Pew", (2.3, 0, z), -8 if i == 6 else 0)
    place("SM_Chapel_Rubble_1", (-2.9, 0, 11.4), kind=STONE)
    for x in (-1.85, 1.95):
        place("SM_Chapel_ArcadePier", (x, 0, 12.3), kind=STONE)
    scrap("SM_Chapel_Bell", (-1.0, 0.0, 14.6), 60, sink=0.12)
    figure = (0.12, 0.0, 9.7)
    place("SM_Chapel_Figure", figure, 182, kind=FIGURE)
    place("SM_Chapel_FigureKneel", (-1.2, 0.0, 11.5), 140, kind=FIGURE)
    place("SM_Chapel_FigureReach", (0.95, 0.0, 10.9), 205, kind=FIGURE)
    flare = (0.55, 0.0, 6.6)
    place("SM_Flare", flare, 70)
    tip = at(flare, 70, (0, 0.02, 0.11))
    point_light((tip[0], tip[1] + 0.06, tip[2]), 5.0, 0.03, glow=True)
    camera((0.3, 1.6, 3.0), (0.0, 1.35, 14.0), lens=34)
    lamp = unproject((200.0, 1710.0), 1.4)                 # the onlooker's lamp, just below the plate's bottom edge
    aim = (figure[0] + 0.04, 0.95, figure[2])
    spot_light(lamp, aim, power=1400.0, cone=9.0, blend=0.1)
    wedge = beam_wedge(lamp, aim, 9.0)
    beam = wedge_mask(wedge, halo=10.0, soft=3.0, over=1.2)
    tip_px, _ = project(tip)

    def murk(tone, ps):
        """The beam is clear water (only the figure in it is shaded); outside it the dark is hatched lightly and the
        open bays read as murk."""
        cov = ps["Combined"][..., 3]
        depth = ps["Depth"][..., 0]
        kinds = np.round(ps["Object Index"][..., 0])
        far = smoothstep(9.0, 22.0, np.where(cov > 0.5, depth, 30.0))
        dark = np.maximum(0.64 * tone ** 0.85, 0.42 * np.maximum(1.0 - cov, far * 0.8))
        lit = np.where(kinds == FIGURE, 0.8 * smoothstep(0.3, 1.0, tone), 0.1 * tone)
        return dark * (1.0 - beam) + lit * beam

    return dict(fade=(4.0, 24.0), ambient=0.3, amb_w=0.5, white=99.5, tone=(0.2, 0.8), angle=62.0, line=0.95,
                samples=32, tone_fx=(murk,),
                extras=(lambda ps: beam_lines(wedge, 61, 2.6, 0.0, 1.0),
                        lambda ps: radiating(tip_px, 12.0, 78.0, 18, 62, 2.2, 0.6)))


def plate_coop():
    """07: co-op: at the moored Explorer's open outer hatch on the quay's landing stage, one diver hands a lantern from
    the boat to his crewmate on the stones; marine snow."""
    quay_site()
    explorer(MOORED, hatch=1.0, interior=True)
    # the Interact clip reaches with the left hand: stand B so that his left hand comes to A's, a lantern's width apart
    a = diver((62.45, -60.75, 416.15), yaw=-90.0, layers=(("Interact", 60),))
    b = diver((61.2, -60.75, 415.5), yaw=90.0, layers=(("Interact", 60),))
    ha, hb = _bone(a["arm"], "hand_l"), _bone(b["arm"], "hand_l")
    gap = Vector((0.13, 0.0, 0.0))                       # Blender +x = Unity -x: toward B
    shift = ha + gap - hb
    shift.z = 0.0
    for o in (b["arm"], b["gauge"], b["lamp"]):
        o.matrix_world = Matrix.Translation(shift) @ o.matrix_world
    bpy.context.view_layer.update()
    ha, hb = _bone(a["arm"], "hand_l"), _bone(b["arm"], "hand_l")
    grip = (ha + hb) * 0.5
    place("SM_Scrap_Lantern", (-grip.x, grip.z - 0.36, -grip.y), 15)
    camera((61.3, -59.3, 412.6), (61.85, -59.6, 416.4), lens=34)
    key_light(cam_dir(-0.5, 0.88, 0.3), 3.0, 6.0)
    return dict(fade=(5.0, 30.0), ambient=0.6, amb_w=0.42, tone=(0.28, 0.95), angle=58.0, ground=(14.0, 26.0),
                kind_tone={GROUND: (0.27, 1.0)},
                extras=(open_water(29, ground=(14.0, 26.0)), lambda ps: marine_snow(170, 27, snow_avoid(ps))))


def plate_diver():
    """08: a field-guide portrait of the hard-hat diver, standing, front three-quarter, with his shadow on the ground.
    (The idle stance turns his body about 30 degrees to his right of the root, hence the yaw.)"""
    diver((0, 0, 0), yaw=-14.0, layers=(("Idle", 40),))
    ground_plane()
    camera((-2.3, 1.15, 3.2), (0.0, 0.93, 0.0), lens=58)
    key_light(cam_dir(-0.7, 0.75, 0.55), 3.0, 3.0)
    return dict(fade=(3.0, 12.0), ambient=0.8, amb_w=0.4, tone=(0.25, 0.9), angle=55.0, ground=(3.6, 5.2))


PLATES = [
    ("00", "frontispiece", plate_frontispiece),
    ("01", "station", plate_station),
    ("02", "boat", plate_boat),
    ("03", "diving", plate_diving),
    ("04", "salvage", plate_salvage),
    ("05", "quota", plate_quota),
    ("06", "chapel", plate_chapel),
    ("07", "coop", plate_coop),
    ("08", "diver", plate_diver),
]


def layout(tag, paper_dir):
    """A quick Workbench look at a plate's composition (--layout)."""
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_WORKBENCH"
    sc.display.shading.light, sc.display.shading.color_type = "STUDIO", "SINGLE"
    sc.display.shading.show_cavity = True
    sc.render.resolution_x, sc.render.resolution_y, sc.render.resolution_percentage = W, H, 50
    sc.render.film_transparent = False
    sc.render.image_settings.file_format = "PNG"
    sc.render.filepath = os.path.join(paper_dir or PREVIEW, f"{tag}_layout.png")
    bpy.ops.render.render(write_still=True)
    log(f"{tag}: layout {sc.render.filepath}")


def build(num, name, fn, paper_dir):
    t = time.time()
    reset()
    P = fn()
    tag = f"{num}_{name}"
    P["tag"] = tag
    if LAYOUT:
        layout(tag, paper_dir)
        return None
    ps = render(P, tag)
    img = ink_plate(P, ps)
    os.makedirs(OUT, exist_ok=True)
    out = os.path.join(OUT, f"T_Manual_Plate_{num}_{name}.png")
    save_png(out, img)
    a = img[..., 3:4]
    paper = PAPER[None, None, :] * (1.0 - a) + img[..., :3] * a
    prev = os.path.join(PREVIEW, f"{tag}_paper.png")
    save_png(prev, paper)
    if paper_dir:
        os.makedirs(paper_dir, exist_ok=True)
        save_png(os.path.join(paper_dir, f"{tag}.png"), paper)
    log(f"{tag}: {out} ({time.time() - t:.1f} s)")
    return paper


def contact_sheet(papers, paper_dir):
    cols, cw = 5, W // 3
    ch = H // 3
    rows = (len(papers) + cols - 1) // cols
    sheet = np.ones((rows * ch, cols * cw, 3), np.float32) * 0.2
    for i, p in enumerate(papers):
        r, c = divmod(i, cols)
        sheet[r * ch:(r + 1) * ch, c * cw:(c + 1) * cw] = down(p[:ch * 3, :cw * 3], 3)
    save_png(os.path.join(PREVIEW, "contact_sheet.png"), sheet)
    if paper_dir:
        save_png(os.path.join(paper_dir, "contact_sheet.png"), sheet)


DEBUG = False
LAYOUT = False


def main():
    global DEBUG, LAYOUT
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if "--debug" in argv:
        DEBUG = True
        argv.remove("--debug")
    if "--layout" in argv:
        LAYOUT = True
        argv.remove("--layout")
    paper_dir = None
    if "--paper" in argv:
        i = argv.index("--paper")
        paper_dir = argv[i + 1]
        argv = argv[:i] + argv[i + 2:]
    os.makedirs(PREVIEW, exist_ok=True)
    wanted = [p for p in PLATES if not argv or p[0] in argv or p[1] in argv]
    monogram()
    papers = [build(num, name, fn, paper_dir) for num, name, fn in wanted]
    if len(wanted) == len(PLATES) and not LAYOUT:
        contact_sheet(papers, paper_dir)


main()
