# Atmospheric Diving Suit character - procedural low-poly build for Unity
# Z-up, origin between the feet, facing -Y (=> +Z / forward in Unity after FBX export)
import bpy, bmesh, math
from mathutils import Vector, Matrix

TAU = math.tau
D2R = math.radians

MAT_SUIT, MAT_TRIM, MAT_GLASS, MAT_DARK = 0, 1, 2, 3

# ------------------------------------------------------------------ helpers
def _place(v, mat):
    return mat @ v if mat else v

def revolve(bm, profile, segs, mat=None, mi=MAT_SUIT, cap_start=False, cap_end=False,
            xscale=1.0, yscale=1.0, smooth=True):
    """Surface of revolution around local +Z. profile = [(radius, z), ...]; r==0 => pole."""
    rings = []
    for r, z in profile:
        if abs(r) < 1e-6:
            rings.append([bm.verts.new(_place(Vector((0.0, 0.0, z)), mat))])
        else:
            ring = []
            for i in range(segs):
                a = TAU * i / segs
                p = Vector((r * math.cos(a) * xscale, r * math.sin(a) * yscale, z))
                ring.append(bm.verts.new(_place(p, mat)))
            rings.append(ring)
    faces = []
    for k in range(len(rings) - 1):
        a, b = rings[k], rings[k + 1]
        if len(a) == 1 and len(b) == 1:
            continue
        if len(a) == 1:
            for i in range(segs):
                faces.append(bm.faces.new((a[0], b[i], b[(i + 1) % segs])))
        elif len(b) == 1:
            for i in range(segs):
                faces.append(bm.faces.new((a[i], a[(i + 1) % segs], b[0])))
        else:
            for i in range(segs):
                j = (i + 1) % segs
                faces.append(bm.faces.new((a[i], a[j], b[j], b[i])))
    if cap_start and len(rings[0]) > 1:
        faces.append(bm.faces.new(list(reversed(rings[0]))))
    if cap_end and len(rings[-1]) > 1:
        faces.append(bm.faces.new(rings[-1]))
    for f in faces:
        f.material_index = mi
        f.smooth = smooth
    return faces

def torus(bm, major_r, minor_r, majseg, minseg, mat=None, mi=MAT_TRIM, smooth=True):
    rings = []
    for i in range(majseg):
        a = TAU * i / majseg
        ring = []
        for j in range(minseg):
            b = TAU * j / minseg
            rr = major_r + minor_r * math.cos(b)
            p = Vector((rr * math.cos(a), rr * math.sin(a), minor_r * math.sin(b)))
            ring.append(bm.verts.new(_place(p, mat)))
        rings.append(ring)
    for i in range(majseg):
        i2 = (i + 1) % majseg
        for j in range(minseg):
            j2 = (j + 1) % minseg
            f = bm.faces.new((rings[i][j], rings[i2][j], rings[i2][j2], rings[i][j2]))
            f.material_index = mi
            f.smooth = smooth

def box(bm, center, size, mat=None, mi=MAT_SUIT, smooth=False):
    sx, sy, sz = (s * 0.5 for s in size)
    c = Vector(center)
    v = {}
    for k, dz in enumerate((-1, 1)):
        for j, dy in enumerate((-1, 1)):
            for i, dx in enumerate((-1, 1)):
                p = Vector((dx * sx, dy * sy, dz * sz))
                if mat:
                    p = mat.to_3x3() @ p
                v[k * 4 + j * 2 + i] = bm.verts.new(p + c)
    quads = ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3))
    for q in quads:
        f = bm.faces.new([v[i] for i in q])
        f.material_index = mi
        f.smooth = smooth

def tube(bm, pts, radius, sides, mi=MAT_DARK, smooth=True):
    pts = [Vector(p) for p in pts]
    up = Vector((0.0, 0.0, 1.0))
    rings = []
    for k, p in enumerate(pts):
        if k == 0:
            d = pts[1] - pts[0]
        elif k == len(pts) - 1:
            d = pts[-1] - pts[-2]
        else:
            d = pts[k + 1] - pts[k - 1]
        d.normalize()
        ref = up if abs(d.dot(up)) < 0.95 else Vector((1.0, 0.0, 0.0))
        x = d.cross(ref).normalized()
        y = d.cross(x).normalized()
        r = radius[k] if isinstance(radius, (list, tuple)) else radius
        rings.append([bm.verts.new(p + x * (r * math.cos(TAU * i / sides))
                                    + y * (r * math.sin(TAU * i / sides))) for i in range(sides)])
    for k in range(len(rings) - 1):
        a, b = rings[k], rings[k + 1]
        for i in range(sides):
            j = (i + 1) % sides
            f = bm.faces.new((a[i], a[j], b[j], b[i]))
            f.material_index = mi
            f.smooth = smooth

def limb_matrix(a, b):
    """Matrix mapping local +Z (length 0..|b-a|) onto the segment a->b."""
    a, b = Vector(a), Vector(b)
    d = b - a
    rot = Vector((0.0, 0.0, 1.0)).rotation_difference(d.normalized()).to_matrix().to_4x4()
    return Matrix.Translation(a) @ rot, d.length

def aim_matrix(origin, direction):
    """Matrix placing local +Z along `direction` at `origin`."""
    rot = Vector((0.0, 0.0, 1.0)).rotation_difference(Vector(direction).normalized()).to_matrix().to_4x4()
    return Matrix.Translation(Vector(origin)) @ rot

def scaled(profile, length, rscale=1.0):
    return [(r * rscale, t * length) for r, t in profile]

# ------------------------------------------------------------------ build
# clear any previous generated result so re-runs stay idempotent
if bpy.context.mode != 'OBJECT':
    bpy.ops.object.mode_set(mode='OBJECT')
for o in [o for o in bpy.data.objects if o.name.startswith("ADS_Diver")]:
    bpy.data.objects.remove(o, do_unlink=True)
for d in [d for d in bpy.data.meshes if d.name.startswith("ADS_Diver")]:
    bpy.data.meshes.remove(d)

bm = bmesh.new()

HELM_C   = Vector((0.0, 0.0, 1.90))
HELM_R   = 0.25
SEG_BODY = 16
SEG_HELM = 18
SEG_LIMB = 10

# ---- torso (bulky barrel, broader in X) --------------------------------
revolve(bm, [(0.00, 1.10), (0.28, 1.10), (0.33, 1.22), (0.34, 1.42),
             (0.30, 1.60), (0.20, 1.70), (0.00, 1.72)],
        SEG_BODY, mi=MAT_SUIT, xscale=1.15)

# chest hard-plate + gauges
box(bm, (0.0, -0.30, 1.42), (0.26, 0.11, 0.22), mi=MAT_SUIT)
for sx in (-1, 1):
    revolve(bm, [(0.036, 0.0), (0.036, 0.014), (0.0, 0.018)], 8,
            mat=aim_matrix((sx * 0.07, -0.355, 1.45), (0, -1, 0)), mi=MAT_TRIM)

# ---- neck / collar ring ------------------------------------------------
revolve(bm, [(0.19, 1.63), (0.225, 1.665), (0.23, 1.745), (0.20, 1.78)],
        SEG_BODY, mi=MAT_TRIM)

# ---- helmet dome (no face) ---------------------------------------------
helm_profile = []
for th in (-55, -30, 0, 25, 50, 70, 90):
    t = D2R(th)
    helm_profile.append((HELM_R * math.cos(t), HELM_C.z + HELM_R * math.sin(t)))
revolve(bm, helm_profile, SEG_HELM, mi=MAT_SUIT)

# ---- front porthole ----------------------------------------------------
FACE = Vector((0.0, -1.0, 0.0))
port_mat = aim_matrix(HELM_C + FACE * 0.228, FACE)
torus(bm, 0.115, 0.029, 18, 5, mat=port_mat, mi=MAT_TRIM)
revolve(bm, [(0.108, -0.020), (0.100, 0.010), (0.078, 0.030), (0.043, 0.042), (0.0, 0.046)],
        16, mat=port_mat, mi=MAT_GLASS)
# rim bolts, laid on the helmet sphere
for i in range(8):
    a = TAU * i / 8 + TAU / 16
    psi = D2R(39)
    d = Vector((math.sin(psi) * math.cos(a), -math.cos(psi), math.sin(psi) * math.sin(a)))
    revolve(bm, [(0.021, -0.01), (0.021, 0.013), (0.0, 0.019)], 6,
            mat=aim_matrix(HELM_C + d * (HELM_R - 0.01), d), mi=MAT_TRIM)

# ---- side view ports ---------------------------------------------------
for sx in (-1, 1):
    d = Vector((sx * 0.97, -0.24, 0.05)).normalized()
    revolve(bm, [(0.056, 0.0), (0.059, 0.013), (0.050, 0.024), (0.0, 0.028)], 10,
            mat=aim_matrix(HELM_C + d * (HELM_R - 0.015), d), mi=MAT_TRIM)

# ---- helmet lamp -------------------------------------------------------
d = Vector((0.0, -0.78, 0.63)).normalized()
lamp_m = aim_matrix(HELM_C + d * (HELM_R - 0.025), d)
revolve(bm, [(0.050, 0.0), (0.056, 0.045), (0.055, 0.088)], 10, mat=lamp_m, mi=MAT_TRIM)
revolve(bm, [(0.050, 0.088), (0.0, 0.104)], 10, mat=lamp_m, mi=MAT_GLASS)

# ---- arms --------------------------------------------------------------
# Each arm is ONE lathe running shoulder ball -> wrist. Rotary joints and the
# corrugated segments are bulges in the profile rather than separate spheres,
# so there are no interpenetration seams to show a sawtooth silhouette.
ARM_PROFILE = [
    (0.000, -0.172), (0.090, -0.148), (0.150, -0.086), (0.172, 0.000),   # shoulder ball
    (0.157, 0.075), (0.128, 0.128), (0.118, 0.192), (0.140, 0.252),      # upper arm ribs
    (0.122, 0.310), (0.148, 0.340), (0.155, 0.372), (0.144, 0.404),      # elbow joint
    (0.120, 0.434), (0.116, 0.508), (0.136, 0.576), (0.126, 0.665),      # forearm ribs
]
for sx in (-1, 1):
    shoulder = Vector((sx * 0.375, 0.0, 1.55))
    wrist    = Vector((sx * 0.455, -0.03, 0.890))
    m, L = limb_matrix(shoulder, wrist)
    revolve(bm, ARM_PROFILE, SEG_LIMB, mat=m, mi=MAT_SUIT)
    # wrist collar, rounded manipulator pod, and two pincers
    dirn = (wrist - shoulder).normalized()
    m2 = aim_matrix(wrist, dirn)
    revolve(bm, [(0.120, -0.035), (0.134, 0.005), (0.122, 0.055)], SEG_LIMB, mat=m2, mi=MAT_TRIM)
    revolve(bm, [(0.128, 0.050), (0.142, 0.105), (0.125, 0.165), (0.0, 0.192)],
            SEG_LIMB, mat=m2, mi=MAT_SUIT)
    tip = wrist + dirn * 0.185
    for sy in (-1, 1):
        box(bm, (tip.x, tip.y + sy * 0.056, tip.z - 0.050), (0.115, 0.080, 0.125), mi=MAT_TRIM)

# ---- hips --------------------------------------------------------------
revolve(bm, [(0.00, 0.90), (0.24, 0.94), (0.31, 1.02), (0.32, 1.12), (0.27, 1.19), (0.00, 1.22)],
        16, mi=MAT_SUIT, xscale=1.12)

# ---- legs (single lathe each, knee joint is a profile bulge) -----------
LEG_PROFILE = [
    (0.150, 0.000), (0.158, 0.075), (0.134, 0.160), (0.158, 0.250),   # thigh ribs
    (0.134, 0.350), (0.158, 0.410), (0.172, 0.455), (0.156, 0.500),   # knee joint
    (0.132, 0.550), (0.152, 0.635), (0.130, 0.715), (0.130, 0.806),   # shin ribs
]
for sx in (-1, 1):
    hip   = Vector((sx * 0.155, 0.0, 1.06))
    ankle = Vector((sx * 0.188, -0.015, 0.255))
    m, L = limb_matrix(hip, ankle)
    revolve(bm, LEG_PROFILE, SEG_LIMB, mat=m, mi=MAT_SUIT)
    revolve(bm, [(0.150, 0.238), (0.168, 0.268), (0.150, 0.300)], SEG_LIMB,
            mat=Matrix.Translation((sx * 0.188, -0.02, 0.0)), mi=MAT_TRIM)
    # weighted boot: rounded block, longer toward the toe (-Y)
    boot = Matrix.Translation((sx * 0.188, -0.055, 0.0))
    revolve(bm, [(0.00, 0.035), (0.130, 0.045), (0.165, 0.085), (0.172, 0.190),
                 (0.155, 0.250), (0.00, 0.272)],
            8, mat=boot, mi=MAT_SUIT, xscale=0.92, yscale=1.30)
    box(bm, (sx * 0.188, -0.058, 0.022), (0.30, 0.44, 0.044), mi=MAT_DARK)

# ---- back-mounted tank (seated against the torso, not floating) --------
TANK_Y, TANK_Z, TANK_R = 0.395, 1.39, 0.158
tank_o = Matrix.Translation((0.0, TANK_Y, TANK_Z))
revolve(bm, [(0.00, -0.270), (0.094, -0.262), (0.150, -0.228), (TANK_R, -0.188),
             (TANK_R, 0.188), (0.150, 0.228), (0.094, 0.262), (0.00, 0.270)],
        14, mat=tank_o, mi=MAT_SUIT)
box(bm, (0.0, 0.315, TANK_Z), (0.26, 0.12, 0.42), mi=MAT_SUIT)          # backpack fairing
for z in (-0.15, 0.15):                                                  # banded straps
    revolve(bm, [(TANK_R + 0.004, z - 0.032), (TANK_R + 0.016, z),
                 (TANK_R + 0.004, z + 0.032)], 14, mat=tank_o, mi=MAT_TRIM)
revolve(bm, [(0.050, 1.655), (0.050, 1.700), (0.034, 1.718), (0.0, 1.723)], 8,
        mat=Matrix.Translation((0.0, TANK_Y, 0.0)), mi=MAT_TRIM)
box(bm, (0.0, TANK_Y, 1.712), (0.19, 0.095, 0.052), mi=MAT_TRIM)        # manifold

# ---- hoses manifold -> collar ------------------------------------------
for sx in (-1, 1):
    tube(bm, [(sx * 0.082, TANK_Y + 0.005, 1.706),
              (sx * 0.118, 0.348, 1.738),
              (sx * 0.148, 0.280, 1.741),
              (sx * 0.158, 0.216, 1.718),
              (sx * 0.150, 0.172, 1.686)], 0.029, 6, mi=MAT_DARK)

# ------------------------------------------------------------------ finish
bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])

me = bpy.data.meshes.new("ADS_Diver")
bm.to_mesh(me)
bm.free()

def mk(name, base, metallic, rough, emit=None):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        def setv(k, val):
            if k in bsdf.inputs:
                bsdf.inputs[k].default_value = val
        setv("Base Color", base)
        setv("Metallic", metallic)
        setv("Roughness", rough)
        if emit:
            setv("Emission Color", emit)
            setv("Emission Strength", 1.5)
    m.diffuse_color = base
    return m

for m in (mk("ADS_Suit",   (0.075, 0.105, 0.115, 1.0), 0.85, 0.48),
          mk("ADS_Trim",   (0.52, 0.36, 0.13, 1.0),    1.00, 0.32),
          mk("ADS_Glass",  (0.03, 0.10, 0.11, 1.0),    0.10, 0.05, emit=(0.10, 0.45, 0.50, 1.0)),
          mk("ADS_Rubber", (0.020, 0.022, 0.026, 1.0), 0.00, 0.70)):
    me.materials.append(m)

obj = bpy.data.objects.new("ADS_Diver", me)
coll = bpy.data.collections.get("ADS_Diver") or bpy.data.collections.new("ADS_Diver")
if coll.name not in bpy.context.scene.collection.children:
    bpy.context.scene.collection.children.link(coll)
coll.objects.link(obj)

bpy.ops.object.select_all(action='DESELECT')
obj.select_set(True)
bpy.context.view_layer.objects.active = obj
bpy.ops.object.shade_smooth_by_angle(angle=D2R(38))

bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=D2R(66), island_margin=0.004)
bpy.ops.object.mode_set(mode='OBJECT')

tris = sum(len(p.vertices) - 2 for p in me.polygons)
zs = [v.co.z for v in me.vertices]
xs = [v.co.x for v in me.vertices]
ys = [v.co.y for v in me.vertices]
result = {"object": obj.name, "verts": len(me.vertices), "faces": len(me.polygons),
          "tris": tris, "materials": [m.name for m in me.materials],
          "height": round(max(zs) - min(zs), 3),
          "width_x": round(max(xs) - min(xs), 3),
          "depth_y": round(max(ys) - min(ys), 3),
          "uv_layers": [l.name for l in me.uv_layers]}
