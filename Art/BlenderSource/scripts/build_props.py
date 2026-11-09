"""Props: station service set pieces (fuel pump, salvage counter, terminal, upgrade bench, expedition board, dock clamp,
gantry crane), furniture/clutter, and scrap pickups. Authored in Unity coordinates; pivot at base center unless noted.

Run: blender -b --factory-startup -P build_props.py [-- name ...]
Outputs: Assets/Art/Props/SM_Prop_*.fbx and SM_Scrap_*.fbx, Art/BlenderSource/Props.blend
Child objects named Screen/Needle/Hook/etc. are animation or UI anchors used by the Unity prefabs.
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blib  # noqa: E402
from blib import MB, trs  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402

OUT = os.path.join(blib.ROOT, "Assets", "Art", "Props")
IRON, BRASS, VERD, GRATE, TREAD = "M_Kit_IronPlate", "M_Kit_Brass", "M_Kit_Verdigris", "M_Kit_Grate", "M_Kit_TreadPlate"
BLACK, GREEN, OCHRE, RED, CREAM = "M_Kit_PaintBlack", "M_Kit_PaintGreen", "M_Kit_PaintOchre", "M_Kit_PaintRed", "M_Kit_PaintCream"
HAZ, RUB, GLASS, WOOD, LEATHER = "M_Kit_Hazard", "M_Kit_Rubber", "M_Kit_Glass", "M_Kit_Wood", "M_Kit_Leather"
BULB, TEAL, AMBER, REDBULB, FACE, CHART = "M_Emit_Tungsten", "M_Emit_Teal", "M_Emit_Amber", "M_Emit_Red", "M_Gauge_Face", "M_Prop_Chart"

blib.MAT_TEX["M_Prop_Chart"] = ("Props/T_Prop_Chart_BC", "Kit/T_Kit_Paint_N", "Kit/T_Kit_Paint_MAS")
blib.TILE["M_Prop_Chart"] = (1.0, 1.0)

BUILT = {}


def asset(fn):
    BUILT[fn.__name__] = fn
    return fn


def gauge(mb, center, normal_axis_rot, radius, face_mat=FACE):
    """Brass-rimmed dial facing local +Z of the given rotation."""
    m = trs(center, normal_axis_rot)
    mb.ring((0, 0, 0.02), (0, 0, 1), radius, radius * 0.86, 0.05, BRASS, segments=20, m=m)
    mb.cylinder((0, 0, -0.02), (0, 0, 0.01), radius * 0.88, face_mat, segments=20, m=m)


def bolt(mb, c, axis, r=0.012, h=0.012, mat=IRON):
    """Hex bolt head standing on a surface: centre c, outward axis."""
    a = tuple(c[i] + axis[i] * h for i in range(3))
    mb.cylinder(c, a, r, mat, segments=6)


def ibeam_x(mb, x0, x1, y_bottom, h, w, tf, tw, mat, z=0.0):
    """I-beam running along X: bottom flange, web, top flange."""
    xc, L = (x0 + x1) / 2, x1 - x0
    mb.box((xc, y_bottom + tf / 2, z), (L, tf, w), mat, bevel=0.004)
    mb.box((xc, y_bottom + h / 2, z), (L, h - 2 * tf, tw), mat)
    mb.box((xc, y_bottom + h - tf / 2, z), (L, tf, w), mat, bevel=0.004)


def strut(mb, p0, p1, size, mat):
    """Square-section member between two points (a box oriented along the segment)."""
    from mathutils import Vector
    a, b = Vector(p0), Vector(p1)
    d = b - a
    length = d.length
    zaxis = d.normalized()
    up = Vector((0, 1, 0)) if abs(zaxis.y) < 0.95 else Vector((1, 0, 0))
    xaxis = up.cross(zaxis).normalized()
    yaxis = zaxis.cross(xaxis)
    m = blib.Matrix((
        (xaxis.x, yaxis.x, zaxis.x, (a.x + b.x) / 2),
        (xaxis.y, yaxis.y, zaxis.y, (a.y + b.y) / 2),
        (xaxis.z, yaxis.z, zaxis.z, (a.z + b.z) / 2),
        (0, 0, 0, 1)))
    mb.box((0, 0, 0), (size, size, length), mat, bevel=min(0.01, size * 0.1), m=m)


def needle(name, center, rot, length):
    """Separate needle object so Unity can rotate it (pivot at the dial center)."""
    mb = MB(name)
    mb.box((0, length * 0.4, 0.015), (length * 0.08, length, 0.006), RED)
    mb.cylinder((0, 0, 0.0), (0, 0, 0.03), length * 0.09, BRASS, segments=8)
    obj = mb.build(weighted=False)
    obj.location = blib.u2b(center)
    obj.rotation_mode = "XYZ"
    return obj


# ----------------------------------------------------------------------------------------------------------------------
# Detail helpers (pass E prop rebuild). Everything here touches or intersects the surface it is attached to.
# ----------------------------------------------------------------------------------------------------------------------

# Cells of the printed dial atlas T_Gauge_Dials_BC (build_gauges.py): 4x2, row-major from the top.
DIAL_CELLS = {"Depth": 0, "Fuel": 1, "Hull": 2, "Speed": 3, "Pressure": 4, "Amperes": 5, "Oil": 6, "Ballast": 7}
DIAL_COLS, DIAL_ROWS = 4, 2


def frame_z(p0, p1, up=(0, 1, 0)):
    """Matrix at p0 whose local +Z runs toward p1, local +Y as close to `up` as the direction allows."""
    a, b = Vector(p0), Vector(p1)
    z = (b - a).normalized()
    u = Vector(up).normalized()
    if abs(z.dot(u)) > 0.97:
        u = Vector((1, 0, 0)) if abs(z.x) < 0.9 else Vector((0, 0, 1))
    x = u.cross(z).normalized()
    y = z.cross(x).normalized()
    return Matrix(((x.x, y.x, z.x, a.x), (x.y, y.y, z.y, a.y), (x.z, y.z, z.z, a.z), (0, 0, 0, 1)))


def bar(mb, p0, p1, w, h, mat, up=(0, 1, 0), bevel=0.0, ends=True):
    """Rectangular bar (w across local x, h across local y) from p0 to p1. ends=False leaves the end faces off, for
    members whose ends are buried in other parts."""
    length = (Vector(p1) - Vector(p0)).length
    faces = ("+x", "-x", "+y", "-y", "+z", "-z") if ends else ("+x", "-x", "+y", "-y")
    mb.box((0, 0, length / 2), (w, h, length), mat, m=frame_z(p0, p1, up), bevel=bevel if ends else 0.0, faces=faces)


def prism_xz(mb, poly_xz, y0, y1, mat, side_mat=None):
    """Polygon in the floor plane, given as (x, z) points, extruded straight up from y0 to y1."""
    mb.prism([(x, -z) for x, z in poly_xz], y1 - y0, mat, m=trs((0, y0, 0), (-90, 0, 0)), side_mat=side_mat)


def prism_zy(mb, poly_zy, x0, x1, mat, side_mat=None, m=blib.IDENTITY):
    """Polygon in a side plane, given as (z, y) points, extruded along +X from x0 to x1 (in the frame m)."""
    mb.prism([(-z, y) for z, y in poly_zy], x1 - x0, mat, m=m @ trs((x0, 0, 0), (0, 90, 0)), side_mat=side_mat)


def rivet(mb, c, n, r=0.007, mat=IRON, seg=6):
    """Low domed rivet head seated on a surface at c (outward normal n)."""
    nv = Vector(n).normalized()
    mb.lathe([(r, 0.0), (r * 0.8, r * 0.45), (0.0, r * 0.62)], mat, segments=seg, m=blib._frame(Vector(c) - nv * 0.0008, nv))


def rivet_row(mb, p0, p1, n, count, r=0.007, mat=IRON):
    for k in range(count):
        t = k / (count - 1) if count > 1 else 0.5
        rivet(mb, tuple(p0[i] + (p1[i] - p0[i]) * t for i in range(3)), n, r, mat)


def nut(mb, c, axis, r=0.014, mat=IRON, washer=True, stud=True):
    """Washer, hex nut and stud end on a surface at c (outward axis)."""
    ax = Vector(axis).normalized()
    c = Vector(c) - ax * 0.001
    h0 = 0.0
    if washer:
        mb.cylinder(c, c + ax * 0.005, r * 1.5, mat, segments=10)
        h0 = 0.005
    mb.cylinder(c + ax * h0, c + ax * (h0 + r * 0.85), r, mat, segments=6)
    if stud:
        mb.cylinder(c + ax * (h0 + r * 0.85), c + ax * (h0 + r * 1.4), r * 0.55, mat, segments=6)


def handle_u(mb, a, b, normal, stand, r, mat, seg=8):
    """U-shaped pull handle between surface points a and b, standing `stand` off the surface along normal."""
    A, B, N = Vector(a), Vector(b), Vector(normal).normalized()
    A, B = A - N * 0.002, B - N * 0.002
    mb.tube([A, A + N * (stand + 0.002), B + N * (stand + 0.002), B], r, mat, segments=seg,
            bend=min(stand * 0.7, (B - A).length * 0.3), bend_steps=3)


SCALE_FACE = "M_Gauge_Scale"
blib.FLAT[SCALE_FACE] = ((0.85, 0.78, 0.62), 0.0, 0.4, 0.4)


def dial_face(mb, m, rf, cell, seg=24, mat=FACE, cols=None, rows=None):
    """Printed dial (a cell of the T_Gauge_Dials_BC atlas, or a whole single-dial texture with cell 0 and cols = rows
    = 1) as a disc in local XY facing +Z. U runs toward local -X: a viewer in front of a +Z face has +X on their left."""
    cols = cols or DIAL_COLS
    rows = rows or DIAL_ROWS
    col, row = cell % cols, cell // cols
    pts, uvs = [], []
    for k in range(seg):
        a = 2 * math.pi * k / seg
        x, y = rf * math.cos(a), rf * math.sin(a)
        pts.append((x, y, 0.0))
        uvs.append(((col + 0.5 - 0.5 * x / rf) / cols, 1.0 - (row + 0.5 - 0.5 * y / rf) / rows))
    mb.poly(pts, mat, normal_u=(0, 0, 1), m=m, uvs=uvs)


def sheet(mb, m, w, h, mat, uv=(0.0, 0.0, 1.0, 1.0), t=0.0015, edge=CREAM):
    """Paper or card lying on local z=0, face toward +Z. uv = (u0, v0, u1, v1) texture sub-rect, U toward local -X
    (left to right for someone facing the sheet)."""
    u0, v0, u1, v1 = uv
    hw, hh = w / 2, h / 2
    mb.poly([(hw, -hh, t), (-hw, -hh, t), (-hw, hh, t), (hw, hh, t)], mat, normal_u=(0, 0, 1), m=m,
            uvs=[(u0, v0), (u1, v0), (u1, v1), (u0, v1)])
    corners = [(hw, -hh), (-hw, -hh), (-hw, hh), (hw, hh)]
    for k in range(4):
        (ax, ay), (bx, by) = corners[k], corners[(k + 1) % 4]
        mb.poly([(ax, ay, 0), (bx, by, 0), (bx, by, t), (ax, ay, t)], edge, normal_u=((ax + bx) / 2, (ay + by) / 2, 0), m=m)


def push_pin(mb, c, n, mat=RED, r=0.0075):
    """Drawing pin pressed into a board or sheet at c (outward normal n)."""
    nv = Vector(n).normalized()
    mb.lathe([(r, 0.0), (r, 0.0025), (r * 0.55, 0.004), (r * 0.55, 0.011), (r * 0.85, 0.012), (r * 0.85, 0.015), (0.0, 0.0155)],
             mat, segments=6, m=blib._frame(Vector(c) - nv * 0.0005, nv))


def gear_outline(r_out, r_root, teeth):
    pts = []
    for k in range(teeth * 4):
        a = 2 * math.pi * k / (teeth * 4)
        rr = r_out if (k % 4) in (1, 2) else r_root
        pts.append((rr * math.cos(a), rr * math.sin(a)))
    return pts


def tin(mb, c, r, h, body, lid=IRON, seg=12, rot=(0, 0, 0)):
    """Tin can standing on its base at c: rolled seams top and bottom and a pressed lid."""
    prof = [(0.0, 0.0), (r - 0.004, 0.0), (r, 0.004), (r - 0.002, 0.009), (r - 0.002, h - 0.009), (r, h - 0.004),
            (r - 0.004, h), (r * 0.5, h - 0.002), (0.0, h - 0.002)]
    mb.lathe(prof, body, segments=seg, m=trs(c, rot), mats=[lid, lid, lid, body, lid, lid, lid, lid])


def chain(mb, pts, link=0.03, wire=0.0045, mat=IRON, res=(8, 4)):
    """Chain of alternating oval links along a polyline (each link centred on the path, long axis along it)."""
    P = [Vector(p) for p in pts]
    total = sum((P[k + 1] - P[k]).length for k in range(len(P) - 1))
    pitch = link * 0.78
    n = max(1, int(total / pitch))
    seg, acc = 0, 0.0
    for i in range(n + 1):
        d = min(i * pitch, total)
        while seg < len(P) - 2 and acc + (P[seg + 1] - P[seg]).length < d:
            acc += (P[seg + 1] - P[seg]).length
            seg += 1
        a, b = P[seg], P[seg + 1]
        t = (d - acc) / max((b - a).length, 1e-9)
        c = a + (b - a) * t
        direction = (b - a).normalized()
        f = frame_z(c, c + direction, (0, 1, 0)) @ trs((0, 0, 0), (0, 0, 90 * (i % 2)))
        mb.torus((0, 0, 0), (1, 0, 0), link * 0.32, wire, mat, seg_major=res[0], seg_minor=res[1], m=f @ trs((0, 0, 0), (0, 0, 0), (1.0, 1.0, 1.55)))


def _clip(p, q, x0, x1, y0, y1):
    """Liang-Barsky: the part of segment p-q inside the rectangle, or None."""
    dx, dy = q[0] - p[0], q[1] - p[1]
    t0, t1 = 0.0, 1.0
    for pp, qq in ((-dx, p[0] - x0), (dx, x1 - p[0]), (-dy, p[1] - y0), (dy, y1 - p[1])):
        if abs(pp) < 1e-12:
            if qq < 0:
                return None
            continue
        t = qq / pp
        if pp < 0:
            t0 = max(t0, t)
        else:
            t1 = min(t1, t)
        if t0 > t1:
            return None
    if t1 - t0 < 1e-9:
        return None
    return (p[0] + dx * t0, p[1] + dy * t0), (p[0] + dx * t1, p[1] + dy * t1)


def diamond_mesh(mb, x0, x1, y0, y1, z, pitch, wire, mat):
    """Welded diamond wire mesh filling a rectangle in the plane z. The two wire layers touch at every crossing; ends
    are clipped to the rectangle, which the caller makes reach into the surrounding frame. Globally phased so
    neighbouring panels line up."""
    for sgn, dz in ((1, -wire * 0.45), (-1, wire * 0.45)):
        if sgn > 0:   # x - y = k p
            ks = range(math.floor((x0 - y1) / pitch), math.ceil((x1 - y0) / pitch) + 1)
            lines = [((k * pitch + y0, y0), (k * pitch + y1, y1)) for k in ks]
        else:         # x + y = k p
            ks = range(math.floor((x0 + y0) / pitch), math.ceil((x1 + y1) / pitch) + 1)
            lines = [((k * pitch - y0, y0), (k * pitch - y1, y1)) for k in ks]
        for p, q in lines:
            s = _clip(p, q, x0, x1, y0, y1)
            if s is None:
                continue
            (ax, ay), (bx, by) = s
            if math.hypot(bx - ax, by - ay) > wire * 2:
                bar(mb, (ax, ay, z + dz), (bx, by, z + dz), wire, wire, mat, up=(0, 0, 1), ends=False)


def book(mb, x, y, z, t, h, d, cover, spine=-1, label=CREAM):
    """Book standing on y: thickness t along X, height h, depth d, spine toward `spine` (+1/-1) along Z."""
    mb.box((x, y + h / 2, z), (t, h, d), cover)
    mb.box((x, y + h * 0.74, z + spine * (d / 2 + 0.001)), (t * 0.68, 0.032, 0.002), label)
    mb.box((x, y + h * 0.2, z + spine * (d / 2 + 0.001)), (t * 0.68, 0.012, 0.002), label)


# ----------------------------------------------------------------------------------------------------------------------
# Station service set pieces
# ----------------------------------------------------------------------------------------------------------------------

@asset
def SM_Prop_FuelPump():
    """Pass D3: an industrial diesel dispenser. Plinth with anchor bolts and hazard band, red cabinet with a panelled
    door, side louvers, a cream mechanical register head (counter-wheel window), the amber globe, a pressure gauge
    (separate Needle), a hose reel on the left feeding a holstered nozzle, and the supply line with its valve wheel."""
    mb = MB("SM_Prop_FuelPump")
    # plinth
    mb.box((0, 0.06, 0), (0.95, 0.12, 0.75), IRON, bevel=0.025)
    mb.box((0, 0.06, 0.376), (0.95, 0.09, 0.004), HAZ)
    for sx in (-1, 1):
        for sz in (-1, 1):
            bolt(mb, (sx * 0.4, 0.12, sz * 0.3), (0, 1, 0), r=0.02, h=0.025)
    # cabinet
    mb.box((0, 0.12 + 0.62, 0), (0.78, 1.24, 0.56), RED, bevel=0.035)
    mb.box((0, 1.37, 0), (0.82, 0.04, 0.6), IRON, bevel=0.01)
    # panelled front door, hinges and latch
    zf = 0.28
    for (cx, cy, sx, sy) in ((0, 1.23, 0.64, 0.05), (0, 0.29, 0.64, 0.05), (-0.295, 0.76, 0.05, 0.89), (0.295, 0.76, 0.05, 0.89)):
        mb.box((cx, cy, zf + 0.008), (sx, sy, 0.016), RED, bevel=0.006)
    mb.box((0, 0.76, zf + 0.004), (0.54, 0.89, 0.008), RED)
    for y in (0.45, 1.07):
        mb.cylinder((-0.33, y - 0.05, zf + 0.012), (-0.33, y + 0.05, zf + 0.012), 0.014, IRON, segments=8)
    mb.box((0.25, 0.78, zf + 0.025), (0.04, 0.16, 0.02), IRON, bevel=0.005)
    mb.tube([(0.25, 0.72, zf + 0.035), (0.25, 0.72, zf + 0.07), (0.25, 0.84, zf + 0.07), (0.25, 0.84, zf + 0.035)], 0.009, IRON, segments=6)
    # side louvers
    for sx in (-1, 1):
        for k in range(8):
            y = 0.5 + 0.06 * k
            mb.box((0, 0, 0), (0.012, 0.035, 0.34), IRON, m=trs((sx * 0.396, y, 0), (0, 0, sx * 35)))
        mb.box((sx * 0.392, 0.71, 0), (0.008, 0.52, 0.4), BLACK)
    # register head: cream enamel box, dark window with counter wheels behind glass
    mb.box((0, 1.39 + 0.22, 0), (0.7, 0.44, 0.46), CREAM, bevel=0.03)
    mb.box((0, 1.62, 0.231), (0.52, 0.26, 0.01), BLACK, bevel=0.004)
    for row, y in enumerate((1.68, 1.56)):
        for k in range(5):
            x = -0.16 + 0.08 * k
            mb.cylinder((x - 0.03, y, 0.205), (x + 0.03, y, 0.205), 0.04, CREAM, segments=12)
            mb.box((x, y, 0.246), (0.006, 0.08, 0.002), BLACK)
    mb.box((0, 1.62, 0.238), (0.5, 0.24, 0.006), GLASS)
    # globe lamp on a neck
    mb.lathe([(0, 1.83), (0.12, 1.83), (0.13, 1.88), (0.08, 1.92), (0, 1.92)], IRON, segments=20)
    mb.lathe([(0, 1.9), (0.14, 1.92), (0.24, 2.05), (0.24, 2.18), (0.14, 2.3), (0, 2.32)], AMBER, segments=24)
    mb.lathe([(0, 2.3), (0.06, 2.31), (0.07, 2.36), (0, 2.4)], IRON, segments=10)
    # pressure gauge on the cabinet front, upper right
    gauge(mb, (0.19, 1.12, zf + 0.02), (0, 0, 0), 0.1)
    # hose reel on the left side, hose to the holstered nozzle
    rc = (-0.52, 0.82, 0.0)
    mb.lathe([(0, -0.12), (0.26, -0.12), (0.26, -0.1), (0.1, -0.1), (0.1, 0.1), (0.26, 0.1), (0.26, 0.12), (0, 0.12)], IRON, segments=24,
             m=trs(rc, (0, 0, 90)))
    for k in range(3):
        mb.torus((rc[0] - 0.06 + 0.06 * k, rc[1], rc[2]), (1, 0, 0), 0.14, 0.032, RUB, seg_major=20, seg_minor=8)
    for sz in (-1, 1):
        mb.box((-0.43, 0.52, sz * 0.16), (0.06, 0.6, 0.05), IRON, bevel=0.008)
    mb.cylinder((-0.39, rc[1], 0), (-0.45, rc[1], 0), 0.04, IRON, segments=10)
    hose = [(-0.52, 0.68, 0.06), (-0.5, 0.5, 0.2), (-0.42, 0.42, 0.33), (-0.3, 0.55, 0.36), (-0.3, 0.8, 0.34)]
    mb.tube(hose, 0.032, RUB, segments=10, bend=0.08, bend_steps=3)
    mb.box((-0.3, 0.9, 0.34), (0.09, 0.2, 0.08), BRASS, bevel=0.012)      # nozzle
    mb.cylinder((-0.3, 1.0, 0.34), (-0.3, 1.0, 0.48), 0.018, BRASS, segments=8)
    mb.box((-0.3, 0.88, zf + 0.03), (0.16, 0.3, 0.05), IRON, bevel=0.01)  # holster
    # supply line from the deck into the cabinet's back, with a valve
    mb.tube([(0.2, 0.0, -0.36), (0.2, 0.35, -0.36), (0.2, 0.42, -0.28)], 0.045, IRON, segments=10, bend=0.06)
    mb.cylinder((0.2, 0.18, -0.36), (0.2, 0.22, -0.36), 0.075, IRON, segments=12)
    mb.cylinder((0.2, 0.3, -0.36), (0.33, 0.3, -0.36), 0.02, IRON, segments=6)
    mb.torus((0.34, 0.3, -0.36), (1, 0, 0), 0.08, 0.012, RED, seg_major=16, seg_minor=5)
    pump = mb.build()
    n = needle("Needle", (0.19, 1.12, zf + 0.05), (0, 0, 0), 0.08)
    n.parent = pump
    col = MB("SM_Prop_FuelPump_COL")
    col.box((0, 1.0, 0), (0.8, 2.0, 0.7), IRON)
    return [pump, n, col.build(weighted=False)]


def scale_needle(name, center, length):
    """Scale pointer as its own object (pivot on the dial centre, face toward +Z) so Unity can turn it: tapered blade,
    counterweight tail, brass hub seated on the printed face and a cap nut."""
    mb = MB(name)
    mb.prism([(-0.0045, -0.042), (0.0045, -0.042), (0.003, 0.0), (0.0012, length), (-0.0012, length), (-0.003, 0.0)],
             0.0025, RED, m=trs((0, 0, 0.013)))
    mb.cylinder((0, -0.036, 0.0125), (0, -0.036, 0.0165), 0.011, RED, segments=10)
    mb.cylinder((0, 0, 0.0), (0, 0, 0.02), 0.012, BRASS, segments=10)
    mb.cylinder((0, 0, 0.02), (0, 0, 0.026), 0.007, BRASS, segments=6)
    obj = mb.build(weighted=False)
    obj.location = blib.u2b(center)
    return obj


@asset
def SM_Prop_SalvageCounter():
    """3 m service counter facing +Z (customer side). Clerk side at -Z. Scale on the left, drop chute on the right
    (as the clerk sees them). Pass E: riveted green-enamel counter on a recessed plinth with a tread-plate kick, brass
    foot rail and nosing; a teller cage (steel posts, diamond wire mesh, brass rail and finials) with a glazed service
    window, speaking grille and a brass-lined deal trough under the glass; a pendant lamp; a platform scale with a
    drum dial (printed face both sides, separate Needle), weights, a bell, an open ledger with pen and inkwell, the
    drop hopper feeding a bin below; the clerk's open bays hold ledgers, pigeonholes, a strongbox and sorting crates."""
    mb = MB("SM_Prop_SalvageCounter")
    L, Hc, D = 3.0, 1.05, 0.8
    top = Hc + 0.06          # counter top surface
    zf = D / 2               # customer face of the carcass
    zc = -0.25               # cage plane
    # --- carcass: recessed plinth, end panels, front wall, tread-plate kick
    mb.box((0, 0.05, 0), (L - 0.04, 0.1, D - 0.08), BLACK, bevel=0.01)
    for sx in (-1, 1):
        mb.box((sx * (L / 2 - 0.02), (0.1 + Hc) / 2, 0), (0.04, Hc - 0.1, D), IRON, bevel=0.008)
        for zz in (-0.34, 0.34):
            rivet_row(mb, (sx * L / 2, 0.18, zz), (sx * L / 2, Hc - 0.07, zz), (sx, 0, 0), 7)
    mb.box((0, (0.1 + Hc) / 2, zf - 0.02), (L - 0.08, Hc - 0.1, 0.04), IRON)
    mb.box((0, 0.17, zf + 0.003), (L - 0.08, 0.14, 0.006), TREAD, bevel=0.002)
    for x in (-0.5, 0.5):
        mb.box((x, (0.1 + Hc) / 2, zf + 0.0125), (0.08, Hc - 0.1, 0.025), IRON, bevel=0.006)
    for sx in (-1, 1):
        mb.box((sx * (L / 2 - 0.03), (0.1 + Hc) / 2, zf + 0.0125), (0.06, Hc - 0.1, 0.025), IRON, bevel=0.006)
    # enamel panels with riveted frames
    for bx in (-1.0, 0.0, 1.0):
        mb.box((bx, 0.63, zf + 0.006), (0.82, 0.62, 0.012), GREEN, bevel=0.004)
        for yy in (0.305, 0.955):
            mb.box((bx, yy, zf + 0.009), (0.86, 0.03, 0.018), IRON, bevel=0.005)
            rivet_row(mb, (bx - 0.39, yy, zf + 0.018), (bx + 0.39, yy, zf + 0.018), (0, 0, 1), 7, r=0.0065)
        for xx in (bx - 0.415, bx + 0.415):
            mb.box((xx, 0.63, zf + 0.009), (0.03, 0.62, 0.018), IRON, bevel=0.005)
            rivet_row(mb, (xx, 0.40, zf + 0.018), (xx, 0.86, zf + 0.018), (0, 0, 1), 4, r=0.0065)
    mb.box((0, 0.78, zf + 0.014), (0.32, 0.11, 0.004), BLACK)          # enamel plate on the centre panel
    mb.box((0, 0.78, zf + 0.0165), (0.30, 0.09, 0.002), CREAM)
    for dx in (-0.14, 0.14):
        rivet(mb, (dx, 0.78, zf + 0.0175), (0, 0, 1), r=0.005, mat=BRASS)
    # brass foot rail on three brackets
    zr = zf + 0.055
    mb.tube([(-1.40, 0.2, zf), (-1.40, 0.2, zr), (1.40, 0.2, zr), (1.40, 0.2, zf)], 0.02, BRASS, segments=10, bend=0.04, bend_steps=3)
    for x in (-0.95, 0.0, 0.95):
        bar(mb, (x, 0.2, zf), (x, 0.2, zr), 0.03, 0.05, IRON, bevel=0.006)
        mb.box((x, 0.2, zf + 0.009), (0.06, 0.08, 0.006), IRON, bevel=0.002)
    # --- counter top: wood with a brass nosing, cut around the brass-lined deal trough under the window
    tz0, tz1 = -0.44, 0.45
    tx, trz0, trz1 = 0.3, -0.33, 0.02
    for (x0, x1, z0, z1) in ((-L / 2 - 0.05, -tx, tz0, tz1), (tx, L / 2 + 0.05, tz0, tz1), (-tx, tx, trz1, tz1), (-tx, tx, tz0, trz0)):
        mb.box(((x0 + x1) / 2, Hc + 0.03, (z0 + z1) / 2), (x1 - x0, 0.06, z1 - z0), WOOD, bevel=0.008)
    mb.box((0, Hc + 0.03, 0.465), (L + 0.1, 0.06, 0.03), BRASS, bevel=0.01)
    mb.box((0, Hc + 0.0175, (trz0 + trz1) / 2), (2 * tx, 0.035, trz1 - trz0), BRASS)
    for sx in (-1, 1):
        mb.box((sx * (tx - 0.002), Hc + 0.0475, (trz0 + trz1) / 2), (0.004, 0.025, trz1 - trz0), BRASS)
    for zz in (trz0 + 0.002, trz1 - 0.002):
        mb.box((0, Hc + 0.0475, zz), (2 * tx, 0.025, 0.004), BRASS)
    # --- clerk side (-Z): deck, dividers and shelves
    mb.box((0, 0.11, -0.02), (L - 0.08, 0.02, 0.76), WOOD)
    for x in (-0.5, 0.5):
        mb.box((x, (0.12 + Hc) / 2, -0.02), (0.025, Hc - 0.12, 0.76), IRON, bevel=0.004)
    for (x0, x1) in ((-1.46, -0.5125), (-0.4875, 0.4875)):
        mb.box(((x0 + x1) / 2, 0.5325, -0.02), (x1 - x0, 0.025, 0.76), WOOD, bevel=0.003)
    # left bay: ledgers on the shelf, strongbox on the deck
    rng = random.Random(31)
    x = -1.44
    while x < -0.6:
        t = rng.uniform(0.035, 0.07)
        h = rng.uniform(0.26, 0.34)
        d = rng.uniform(0.22, 0.27)
        book(mb, x + t / 2, 0.545, -0.39 + d / 2, t, h, d, rng.choice([LEATHER, LEATHER, RED, GREEN, BLACK]))
        x += t + 0.002
    sbx, sbz = -1.0, -0.14
    mb.box((sbx, 0.26, sbz), (0.44, 0.28, 0.40), IRON, bevel=0.012)
    mb.box((sbx, 0.28, sbz - 0.204), (0.12, 0.10, 0.008), BRASS, bevel=0.003)
    mb.box((sbx, 0.28, sbz - 0.2085), (0.012, 0.03, 0.002), BLACK)
    handle_u(mb, (sbx - 0.1, 0.40, sbz), (sbx + 0.1, 0.40, sbz), (0, 1, 0), 0.035, 0.008, BLACK)
    for sx in (-1, 1):
        rivet_row(mb, (sbx + sx * 0.2, 0.15, sbz - 0.2), (sbx + sx * 0.2, 0.37, sbz - 0.2), (0, 0, -1), 4, r=0.006)
    # middle bay: pigeonholes with papers, crates of sorted scrap on the deck
    cx0, cx1, cy0, cy1, cz0, cz1 = -0.47, 0.47, 0.545, 1.03, -0.40, -0.12
    mb.box((0, cy1 - 0.0075, (cz0 + cz1) / 2), (cx1 - cx0, 0.015, cz1 - cz0), WOOD)
    mb.box((0, (cy0 + cy1) / 2, cz1 - 0.0075), (cx1 - cx0, cy1 - cy0, 0.015), WOOD)
    cw = (cx1 - cx0 - 0.015) / 5
    for k in range(6):
        mb.box((cx0 + 0.0075 + k * cw, (cy0 + cy1) / 2, (cz0 + cz1) / 2), (0.015, cy1 - cy0, cz1 - cz0), WOOD)
    ch = (cy1 - 0.015 - cy0) / 3
    for k in (1, 2):
        mb.box((0, cy0 + k * ch, (cz0 + cz1) / 2), (cx1 - cx0, 0.012, cz1 - cz0), WOOD)
    for (col_, row_, kind) in ((0, 0, 0), (1, 0, 1), (3, 0, 0), (0, 1, 1), (2, 1, 0), (4, 1, 0), (1, 2, 0), (3, 2, 1), (4, 2, 0)):
        xc = cx0 + 0.0075 + (col_ + 0.5) * cw
        yf = cy0 + row_ * ch + (0.006 if row_ else 0.0)
        if kind == 0:
            hh = rng.uniform(0.02, 0.06)
            mb.box((xc, yf + hh / 2, -0.27), (cw - 0.04, hh, 0.21), CREAM)
        else:
            for k in range(3):
                mb.cylinder((xc - 0.045 + k * 0.045, yf + 0.018, -0.38), (xc - 0.045 + k * 0.045, yf + 0.018, -0.14), 0.018, CREAM, segments=8)
    for (ox, mat_) in ((-0.22, BRASS), (0.2, VERD)):
        bxc, bzc = ox, -0.17
        for (dx, dz, w_, d_) in ((-0.17, 0, 0.012, 0.36), (0.17, 0, 0.012, 0.36), (0, -0.174, 0.34, 0.012), (0, 0.174, 0.34, 0.012)):
            mb.box((bxc + dx, 0.21, bzc + dz), (w_, 0.18, d_), WOOD)
        mb.box((bxc, 0.13, bzc), (0.34, 0.02, 0.36), WOOD)
        for k in range(9):
            px_, pz_ = bxc + rng.uniform(-0.12, 0.12), bzc + rng.uniform(-0.13, 0.13)
            if k % 3 == 0:
                mb.cylinder((px_ - 0.04, 0.27, pz_), (px_ + 0.04, 0.27, pz_ + rng.uniform(-0.03, 0.03)), 0.025, mat_, segments=8)
            elif k % 3 == 1:
                mb.box((0, 0, 0), (0.08, 0.05, 0.06), mat_, m=trs((px_, 0.265, pz_), (0, rng.uniform(0, 90), rng.uniform(-15, 15))), bevel=0.008)
            else:
                mb.torus((px_, 0.27, pz_), (rng.uniform(-0.3, 0.3), 1, rng.uniform(-0.3, 0.3)), 0.04, 0.012, mat_, seg_major=10, seg_minor=5)
        mb.box((bxc, 0.235, bzc), (0.32, 0.03, 0.34), IRON)   # level of loose scrap filling the crate
    # right bay: the collection bin under the hopper, fed by a duct through the counter top
    mb.box((1.06, 0.40, -0.01), (0.72, 0.56, 0.62), IRON, bevel=0.015)
    mb.box((1.06, 0.62, -0.01), (0.725, 0.015, 0.625), BLACK)
    mb.box((1.20, 0.855, 0.11), (0.26, 0.40, 0.26), IRON, bevel=0.008)
    mb.box((1.06, 0.45, -0.322), (0.16, 0.07, 0.004), CREAM)
    for dx in (-0.22, 0.22):
        handle_u(mb, (1.06 + dx - 0.06, 0.52, -0.32), (1.06 + dx + 0.06, 0.52, -0.32), (0, 0, -1), 0.03, 0.007, BLACK)
    # clerk's strip of counter behind the cage: receipt spike, stamp and ink pad
    spx, spz = -0.2, -0.37
    mb.cylinder((spx, top, spz), (spx, top + 0.012, spz), 0.035, BRASS, segments=12)
    mb.cylinder((spx, top + 0.012, spz), (spx, top + 0.13, spz), 0.0025, IRON, segments=5, radius1=0.0008)
    for k in range(6):
        mb.box((spx, top + 0.014 + k * 0.0045, spz), (0.075, 0.0025, 0.095), CREAM, m=trs((spx, 0, spz), (0, rng.uniform(-40, 40), 0)) @ trs((-spx, 0, -spz)))
    mb.box((0.72, top + 0.008, -0.37), (0.11, 0.016, 0.075), BLACK, bevel=0.003)
    mb.box((0.86, top + 0.003, -0.37), (0.06, 0.006, 0.04), RUB)
    mb.box((0.86, top + 0.016, -0.37), (0.06, 0.02, 0.04), WOOD, bevel=0.003)
    mb.lathe([(0, top + 0.026), (0.008, top + 0.026), (0.008, top + 0.06), (0.016, top + 0.07), (0.016, top + 0.085), (0, top + 0.09)], WOOD, segments=8, m=trs((0.86, 0, -0.37)))
    # --- teller cage: steel posts (brass at the window), bottom rail, brass top rail with finials, diamond mesh
    y1c = 2.26
    posts = (-1.5, -0.975, -0.45, 0.45, 0.975, 1.5)
    for x in posts:
        mb.box((x, (top + y1c) / 2, zc), (0.05, y1c - top, 0.05), BRASS if abs(x) < 0.5 else IRON, bevel=0.008)
        mb.lathe([(0, 2.34), (0.03, 2.34), (0.03, 2.35), (0.016, 2.36), (0.024, 2.38), (0.012, 2.40), (0, 2.405)], BRASS, segments=8, m=trs((x, 0, zc)))
    mb.box((0, 2.30, zc), (L + 0.06, 0.08, 0.06), BRASS, bevel=0.012)
    for (x0, x1) in ((-1.5, -0.45), (0.45, 1.5)):
        mb.box(((x0 + x1) / 2, top + 0.02, zc), (x1 - x0, 0.04, 0.04), IRON, bevel=0.006)
    mb.box((0, 1.89, zc), (0.9, 0.06, 0.05), BRASS, bevel=0.01)
    pitch, wire = 0.09, 0.007
    for (x0, x1) in ((-1.475, -1.0), (-0.95, -0.475), (0.475, 0.95), (1.0, 1.475)):
        diamond_mesh(mb, x0 - 0.004, x1 + 0.004, top + 0.036, y1c + 0.004, zc, pitch, wire, IRON)
    diamond_mesh(mb, -0.429, 0.429, 1.916, y1c + 0.004, zc, pitch, wire, IRON)
    # service window: brass sash rail, glazing with a speaking grille, open pass-through over the trough
    mb.box((0, 1.395, zc), (0.85, 0.03, 0.03), BRASS, bevel=0.006)
    mb.box((0, 1.64, zc), (0.85, 0.46, 0.006), GLASS)
    mb.ring((0, 1.64, zc), (0, 0, 1), 0.075, 0.057, 0.02, BRASS, segments=20)
    mb.cylinder((0, 1.64, zc - 0.006), (0, 1.64, zc + 0.006), 0.058, GRATE, segments=20)
    # pendant lamp on a bracket from the top rail, over the window
    bar(mb, (0, 2.31, zc + 0.028), (0, 2.31, 0.02), 0.025, 0.025, IRON, bevel=0.004)
    bar(mb, (0, 2.272, zc + 0.03), (0, 2.302, -0.09), 0.014, 0.014, IRON)
    mb.cylinder((0, 2.2975, 0.0), (0, 2.28, 0.0), 0.02, IRON, segments=10)
    mb.cylinder((0, 2.28, 0.0), (0, 2.16, 0.0), 0.006, BLACK, segments=6)
    shade = [(0.163, -0.11), (0.16, -0.105), (0.12, -0.07), (0.06, -0.02), (0.03, 0.0), (0.025, -0.012), (0.055, -0.03),
             (0.115, -0.075), (0.155, -0.11), (0.163, -0.11)]
    mb.lathe(shade, GREEN, segments=20, m=trs((0, 2.17, 0.0)), mats=[GREEN, GREEN, GREEN, GREEN, CREAM, CREAM, CREAM, CREAM, GREEN])
    mb.cylinder((0, 2.18, 0.0), (0, 2.135, 0.0), 0.028, IRON, segments=10)
    mb.lathe([(0, -0.08), (0.028, -0.07), (0.035, -0.05), (0.03, -0.03), (0.012, 0.0), (0, 0.0)], BULB, segments=12, m=trs((0, 2.14, 0.0)))
    # --- platform scale: cast base, brass pan on a spider, column, drum dial (printed both sides)
    sxs, szs = -0.95, -0.07
    mb.box((sxs, top + 0.0375, 0.07), (0.40, 0.075, 0.46), BLACK, bevel=0.02)
    mb.box((sxs, top + 0.03, 0.30 + 0.0015), (0.14, 0.035, 0.003), BRASS)
    for dx in (-0.13, 0.13):
        for dz in (-0.1, 0.1):
            mb.cylinder((sxs + dx, top + 0.074, 0.13 + dz), (sxs + dx, top + 0.088, 0.13 + dz), 0.009, IRON, segments=6)
    mb.box((sxs, top + 0.094, 0.13), (0.36, 0.014, 0.30), BRASS, bevel=0.004)
    for dz in (-0.146, 0.146):
        mb.box((sxs, top + 0.104, 0.13 + dz), (0.36, 0.008, 0.008), BRASS)
    for dx in (-0.176, 0.176):
        mb.box((sxs + dx, top + 0.104, 0.13), (0.008, 0.008, 0.30), BRASS)
    mb.lathe([(0, top + 0.074), (0.055, top + 0.074), (0.055, top + 0.09), (0.04, top + 0.11), (0.03, top + 0.14),
              (0.027, 1.60), (0.034, 1.63), (0.045, 1.66), (0.045, 1.70), (0, 1.70)], BLACK, segments=12, m=trs((sxs, 0, szs)),
             mats=[BLACK, BRASS, BRASS, BLACK, BLACK, BRASS, BRASS, BLACK, BLACK])
    mb.cylinder((sxs, 1.85, -0.125), (sxs, 1.85, -0.03), 0.17, BLACK, segments=28)
    mb.ring((sxs, 1.85, -0.005), (0, 0, 1), 0.182, 0.152, 0.05, BRASS, segments=28)
    dial_face(mb, trs((sxs, 1.85, -0.02)), 0.152, 0, seg=28, mat=SCALE_FACE, cols=1, rows=1)   # KILOGRAMS 0-50
    mb.cylinder((sxs, 1.85, 0.012), (sxs, 1.85, 0.015), 0.152, GLASS, segments=28)
    mb.ring((sxs, 1.85, -0.135), (0, 0, 1), 0.15, 0.125, 0.03, BRASS, segments=24)
    dial_face(mb, trs((sxs, 1.85, -0.13), (0, 180, 0)), 0.125, 0, mat=SCALE_FACE, cols=1, rows=1)
    mb.prism([(-0.004, -0.02), (0.004, -0.02), (0.0015, 0.1), (-0.0015, 0.1)], 0.003, RED, m=trs((sxs, 1.85, -0.133), (0, 180, -25)))
    mb.cylinder((sxs, 1.85, -0.13), (sxs, 1.85, -0.142), 0.009, BRASS, segments=8)
    # slotted weights beside the scale
    wx, wz, yy = -1.36, 0.27, top
    for (r, h) in ((0.045, 0.028), (0.038, 0.026), (0.031, 0.024)):
        mb.cylinder((wx, yy, wz), (wx, yy + h, wz), r, BRASS, segments=12)
        yy += h
    mb.cylinder((wx, yy, wz), (wx, yy + 0.02, wz), 0.009, BRASS, segments=8)
    mb.lathe([(0, 0), (0.016, 0.004), (0.016, 0.014), (0, 0.02)], BRASS, segments=8, m=trs((wx, yy + 0.018, wz)))
    # --- customer side of the top: bell, open ledger with pen, inkwell, drop hopper
    bx_, bz_ = 0.40, 0.30
    mb.lathe([(0, top), (0.052, top), (0.052, top + 0.01), (0.046, top + 0.016), (0, top + 0.016)], BLACK, segments=14, m=trs((bx_, 0, bz_)))
    mb.lathe([(0, top + 0.016), (0.047, top + 0.016), (0.047, top + 0.022), (0.041, top + 0.042), (0.03, top + 0.06), (0.014, top + 0.069),
              (0, top + 0.071)], BRASS, segments=14, m=trs((bx_, 0, bz_)))
    mb.cylinder((bx_, top + 0.069, bz_), (bx_, top + 0.086, bz_), 0.005, BRASS, segments=6)
    mb.cylinder((bx_, top + 0.086, bz_), (bx_, top + 0.093, bz_), 0.011, BRASS, segments=10)
    lm = trs((0.73, top, 0.21), (0, 10, 0))
    mb.box((0, 0.006, 0), (0.40, 0.012, 0.29), LEATHER, m=lm, bevel=0.004)
    for sxl in (-1, 1):
        mb.box((sxl * 0.098, 0.021, 0), (0.186, 0.018, 0.27), CREAM, m=lm @ trs((0, 0, 0), (0, 0, -sxl * 2.5)))
    mb.cylinder((0, 0.02, -0.14), (0, 0.02, 0.14), 0.01, LEATHER, segments=8, m=lm)
    mb.cylinder((0.04, 0.0335, -0.07), (0.15, 0.0285, 0.06), 0.005, BLACK, segments=6, m=lm)
    mb.cylinder((0.15, 0.0285, 0.06), (0.165, 0.028, 0.078), 0.005, BRASS, segments=6, radius1=0.001, m=lm)
    mb.lathe([(0, top), (0.032, top), (0.035, top + 0.008), (0.035, top + 0.04), (0.02, top + 0.05), (0.014, top + 0.052), (0, top + 0.052)],
             BLACK, segments=12, m=trs((0.53, 0, -0.04)))
    mb.cylinder((0.53, top + 0.05, -0.04), (0.53, top + 0.064, -0.04), 0.016, BRASS, segments=10)
    hx, hz = 1.20, 0.11
    mb.box((hx, top + 0.025, hz), (0.40, 0.05, 0.40), IRON, bevel=0.01)
    rb, rt = 0.17 * math.sqrt(2), 0.22 * math.sqrt(2)
    rm = rb + (rt - rb) * 0.5
    prof = [(0.0, 0.0), (rb, 0.0), (rb, 0.04), (rm, 0.14), (rt, 0.24), (rt + 0.02, 0.25), (rt + 0.02, 0.27), (rt - 0.01, 0.27),
            (rt - 0.02, 0.25), (rb - 0.02, 0.06), (rb - 0.03, 0.035), (0.0, 0.035)]
    mb.lathe(prof, IRON, segments=4, a0=math.pi / 4, a1=math.pi / 4 + 2 * math.pi, m=trs((hx, top + 0.05, hz)),
             mats=[IRON, IRON, IRON, HAZ, IRON, IRON, IRON, IRON, IRON, IRON, BLACK])
    counter = mb.build()
    n = scale_needle("Needle", (sxs, 1.85, -0.02), 0.13)
    n.parent = counter
    col = MB("SM_Prop_SalvageCounter_COL")
    col.box((0, 0.6, 0), (L + 0.1, 1.2, D + 0.12), IRON)
    col.box((0, Hc + 0.65, -0.25), (L, 1.25, 0.08), IRON)
    return [counter, n, col.build(weighted=False)]


@asset
def SM_Prop_Terminal():
    """Pedestal terminal facing +Z. Child 'Screen' (quad, local +Z) is where Unity draws the UI/CRT material."""
    mb = MB("SM_Prop_Terminal")
    mb.box((0, 0.06, 0), (0.7, 0.12, 0.6), IRON, bevel=0.02)
    mb.box((0, 0.55, -0.02), (0.5, 0.9, 0.45), GREEN, bevel=0.03)
    mb.box((0, 1.05, 0.12), (0.62, 0.12, 0.5), BRASS, bevel=0.02)    # keyboard tray
    for r in range(3):
        for c in range(9):
            mb.box((-0.24 + c * 0.06, 1.12 + r * 0.002, 0.25 - r * 0.07), (0.045, 0.02, 0.05), BLACK, bevel=0.005)
    mb.box((0, 1.47, -0.08), (0.66, 0.62, 0.44), GREEN, bevel=0.05)  # CRT housing
    mb.box((0, 1.47, 0.14), (0.56, 0.5, 0.02), BLACK)
    for (cx, cy, w, h) in ((0, 1.725, 0.6, 0.04), (0, 1.215, 0.6, 0.04), (-0.28, 1.47, 0.04, 0.55), (0.28, 1.47, 0.04, 0.55)):
        mb.box((cx, cy, 0.155), (w, h, 0.03), BRASS, bevel=0.008)   # screen bezel
    for x in (-0.25, 0.25):
        mb.cylinder((x, 1.25, 0.15), (x, 1.25, 0.17), 0.025, BRASS, segments=10)
    mb.box((0, 1.82, -0.05), (0.3, 0.06, 0.06), BRASS, bevel=0.01)   # nameplate
    mb.tube([(0.12, 1.3, -0.3), (0.2, 0.9, -0.4), (0.25, 0.1, -0.35), (0.4, 0.02, -0.3)], 0.025, RUB, segments=6, bend=0.15)
    # Thermal receipt printer bolted beside the CRT housing (playtest pass C; the face looks along +Z, so -X is on the
    # right of someone using the terminal), at screen height so the slip
    # is in view while the terminal has the camera. Slip slot on its front face.
    mb.box((-0.42, 1.45, 0.0), (0.16, 0.14, 0.26), IRON, bevel=0.012)
    mb.box((-0.42, 1.525, 0.0), (0.12, 0.012, 0.2), BRASS, bevel=0.004)   # tear bar on top
    mb.cylinder((-0.37, 1.405, 0.131), (-0.37, 1.405, 0.142), 0.008, BRASS, segments=8)   # feed lamp bezel
    term = mb.build()
    sc = MB("Screen")
    # U runs right-to-left here: the FBX axis conversion mirrors X, so in Unity it reads left-to-right from the front.
    sc.poly([(-0.25, 1.26, 0.152), (0.25, 1.26, 0.152), (0.25, 1.68, 0.152), (-0.25, 1.68, 0.152)], TEAL, normal_u=(0, 0, 1),
            uvs=[(1, 0), (0, 0), (0, 1), (1, 1)])
    screen = sc.build(weighted=False)
    screen.parent = term
    # Slip slot (dark opening); Unity hangs the printed receipt from this object's origin side.
    ps = MB("PrinterSlot")
    ps.poly([(-0.48, 1.464, 0.1315), (-0.36, 1.464, 0.1315), (-0.36, 1.476, 0.1315), (-0.48, 1.476, 0.1315)], BLACK, normal_u=(0, 0, 1))
    slot = ps.build(weighted=False)
    slot.parent = term
    col = MB("SM_Prop_Terminal_COL")
    col.box((0, 0.9, 0), (0.7, 1.8, 0.6), IRON)
    col.box((-0.42, 1.45, 0.0), (0.16, 0.14, 0.26), IRON)
    return [term, screen, slot, col.build(weighted=False)]


def c_shape(r_out, r_in, gap_deg, seg=10, open_deg=90.0):
    """Annular-sector outline (2D) with a gap of gap_deg centred on open_deg: spanner jaws, clamp frames."""
    a0 = math.radians(open_deg + gap_deg / 2)
    a1 = math.radians(open_deg + 360 - gap_deg / 2)
    outer = [(r_out * math.cos(a0 + (a1 - a0) * k / seg), r_out * math.sin(a0 + (a1 - a0) * k / seg)) for k in range(seg + 1)]
    inner = [(r_in * math.cos(a1 - (a1 - a0) * k / seg), r_in * math.sin(a1 - (a1 - a0) * k / seg)) for k in range(seg + 1)]
    return outer + inner


def _peg(mb, x, y, z0, reach=0.045):
    """Tool-board hook: wire out of the board face at z0 with an upturned tip."""
    mb.tube([(x, y, z0 - 0.004), (x, y, z0 + reach), (x, y + 0.014, z0 + reach + 0.008)], 0.003, IRON, segments=5, bend=0.008, bend_steps=2)


def _sil_rect(mb, cx, cy, w, h, z, ang=0.0):
    """Painted tool outline on a shadow board (flat card-thin poly facing +Z)."""
    ca, sa = math.cos(math.radians(ang)), math.sin(math.radians(ang))
    mb.poly([(cx + px * ca - py * sa, cy + px * sa + py * ca, z) for px, py in ((-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2))],
            CREAM, normal_u=(0, 0, 1))


def _sil_disc(mb, cx, cy, r, z, seg=12):
    mb.poly([(cx + r * math.cos(2 * math.pi * k / seg), cy + r * math.sin(2 * math.pi * k / seg), z) for k in range(seg)], CREAM, normal_u=(0, 0, 1))


def _spanner(mb, x, y_top, length, z0, tool=True):
    """Double open-ended spanner hanging flat on the board from a hook inside its upper jaw, over its outline."""
    w = 0.012 + length * 0.05
    rh = w * 1.25
    t = 0.006
    yc = y_top - length / 2
    _sil_rect(mb, x, yc, w + 0.014, length - rh, z0 + 0.001)
    for sgn in (1, -1):
        _sil_disc(mb, x, yc + sgn * (length / 2 - rh), rh + 0.007, z0 + 0.001)
    if not tool:
        return
    mb.box((x, yc, z0 + 0.0015 + t / 2), (w, length - 3 * rh, t), IRON)
    for sgn in (1, -1):
        mb.prism(c_shape(rh, rh * 0.5, 80, seg=8, open_deg=90 if sgn > 0 else -90), t, IRON, m=trs((x, yc + sgn * (length / 2 - rh), z0 + 0.0015)))
    _peg(mb, x, y_top - rh - rh * 0.5 + 0.003, z0)


def _hammer(mb, x, y_head, z0, length=0.30, tool=True):
    """Claw hammer hung head-up on two hooks, over its outline."""
    hh, hd = 0.03, 0.03
    _sil_rect(mb, x + 0.008, y_head, 0.142, hh + 0.016, z0 + 0.001)
    _sil_rect(mb, x, y_head - length / 2, 0.042, length, z0 + 0.001)
    if not tool:
        return
    mb.box((x, y_head - length / 2, z0 + 0.0015 + 0.011), (0.026, length - 0.02, 0.022), WOOD, bevel=0.006)
    mb.box((x - 0.012, y_head, z0 + 0.0015 + hd / 2), (0.08, hh, hd), IRON, bevel=0.006)
    mb.prism([(0.0, -hh / 2), (0.045, -hh * 0.25), (0.052, hh * 0.3), (0.0, hh / 2)], hd * 0.7, IRON, m=trs((x + 0.025, y_head, z0 + 0.0015)))
    for dx in (-0.03, 0.03):
        _peg(mb, x + dx, y_head - hh / 2 - 0.0035, z0)


def _rack_tool(mb, x, y_rack, z, handle_mat, blade=0.13, file_=False):
    """Screwdriver or file standing through a rack bar: blade below, handle resting on the rack."""
    if file_:
        mb.box((x, y_rack - blade / 2 + 0.006, z), (0.016, blade + 0.012, 0.005), IRON)
    else:
        mb.cylinder((x, y_rack - blade, z), (x, y_rack + 0.012, z), 0.003, IRON, segments=5)
        mb.box((x, y_rack - blade - 0.004, z), (0.007, 0.012, 0.0016), IRON)
    mb.lathe([(0.0, 0.0), (0.008, 0.0), (0.013, 0.012), (0.014, 0.075), (0.012, 0.09), (0.0, 0.096)], handle_mat, segments=8,
             m=trs((x, y_rack + 0.006, z)))


def _pliers(mb, x, y_pivot, z0, grip=RED):
    """Pliers hung by the pivot on a hook: handles with dipped grips, jaws meeting above the pivot."""
    t = 0.008
    zc = z0 + 0.0015 + t / 2
    _sil_rect(mb, x, y_pivot - 0.07, 0.07, 0.2, z0 + 0.001)
    _sil_rect(mb, x, y_pivot + 0.035, 0.03, 0.08, z0 + 0.001)
    for sgn in (1, -1):
        m = trs((x, y_pivot, zc), (0, 0, sgn * 8))
        mb.box((0, -0.085, 0), (0.013, 0.17, t), IRON, m=m)
        mb.box((0, -0.12, 0), (0.018, 0.1, t + 0.004), grip, m=m, bevel=0.003)
    mb.prism([(-0.009, 0.0), (0.0, 0.0), (0.0, 0.066), (-0.004, 0.06)], t, IRON, m=trs((x, y_pivot, z0 + 0.0015)))
    mb.prism([(0.0, 0.0), (0.009, 0.0), (0.004, 0.06), (0.0, 0.066)], t, IRON, m=trs((x, y_pivot, z0 + 0.0015)))
    mb.cylinder((x, y_pivot, z0 + 0.0015), (x, y_pivot, z0 + 0.0015 + t + 0.004), 0.011, IRON, segments=8)
    _peg(mb, x, y_pivot - 0.0145, z0)


def _saw(mb, x, y_top, z0):
    """Hand saw hung by its handle, blade down."""
    _sil_rect(mb, x, y_top - 0.06, 0.135, 0.125, z0 + 0.001)
    _sil_rect(mb, x + 0.012, y_top - 0.35, 0.125, 0.5, z0 + 0.001)
    mb.prism([(-0.055, 0.0), (0.055, 0.0), (0.03, -0.48), (-0.006, -0.48)], 0.0015, IRON, m=trs((x, y_top - 0.11, z0 + 0.0015)))
    mb.prism([(-0.06, 0.0), (0.06, 0.0), (0.06, 0.06), (0.03, 0.11), (-0.035, 0.11), (-0.06, 0.07)], 0.022, WOOD,
             m=trs((x, y_top - 0.12, z0 + 0.0015)))
    for (dx, dy) in ((-0.022, 0.03), (0.022, 0.03), (0.0, 0.075)):
        mb.cylinder((x + dx, y_top - 0.12 + dy, z0 + 0.0235), (x + dx, y_top - 0.12 + dy, z0 + 0.0265), 0.006, BRASS, segments=6)
    _peg(mb, x, y_top - 0.045, z0)


def _c_clamp(mb, x, y_top, z0, mat=RED):
    """G-clamp hung from its top jaw: C frame, screw through the bottom jaw with a T-bar and swivel pad."""
    t = 0.014
    _sil_rect(mb, x + 0.005, y_top - 0.08, 0.095, 0.175, z0 + 0.001)
    mb.prism([(-0.035, 0.0), (0.045, 0.0), (0.045, -0.02), (-0.015, -0.02), (-0.015, -0.11), (0.045, -0.11), (0.045, -0.13), (-0.035, -0.13)],
             t, mat, m=trs((x, y_top, z0 + 0.0015)))
    sx_, zc = x + 0.025, z0 + 0.0015 + t / 2
    mb.cylinder((sx_, y_top - 0.165, zc), (sx_, y_top - 0.045, zc), 0.005, IRON, segments=6)
    mb.cylinder((sx_, y_top - 0.045, zc), (sx_, y_top - 0.037, zc), 0.011, IRON, segments=8)
    mb.cylinder((sx_ - 0.03, y_top - 0.163, zc), (sx_ + 0.03, y_top - 0.163, zc), 0.0035, IRON, segments=5)
    _peg(mb, x + 0.012, y_top - 0.0235, z0)


def _enamel_lamp(mb, c, scale=1.0, outer=GREEN):
    """Enamel shade with its socket and a lit bulb; c is the top of the shade (cord attaches there)."""
    shade = [(0.163, -0.11), (0.16, -0.105), (0.12, -0.07), (0.06, -0.02), (0.03, 0.0), (0.025, -0.012), (0.055, -0.03),
             (0.115, -0.075), (0.155, -0.11), (0.163, -0.11)]
    m = trs(c, (0, 0, 0), scale)
    mb.lathe(shade, outer, segments=20, m=m, mats=[outer, outer, outer, outer, CREAM, CREAM, CREAM, CREAM, outer])
    mb.cylinder((0, 0.01, 0), (0, -0.035, 0), 0.028, IRON, segments=10, m=m)
    mb.lathe([(0, -0.08), (0.028, -0.07), (0.035, -0.05), (0.03, -0.03), (0.012, 0.0), (0, 0.0)], BULB, segments=12, m=m @ trs((0, -0.03, 0)))


@asset
def SM_Prop_UpgradeBench():
    """Workbench (2.4 m) against a wall at -Z. Pass E: square-tube frame on levelling feet with a tread-plate
    undershelf, a worn laminated wood top with an angle-iron nosing, a hanging three-drawer cabinet (one drawer ajar),
    a shadow board on posts (painted tool outlines, two tools missing) with spanners, hammers, screwdrivers and files in
    a rack, pliers, a saw, G-clamps and a coil of copper wire on hooks, a shelf of tins and an enamel work lamp; an
    engineer's vise on the front-right corner, a bench grinder (ribbed motor, two wheels, guards, tool rests, eye
    shields, switch and cable) and a single-cylinder engine on a trunnion stand. The top stays clear where the scene
    sets the toolbox prop (x -0.93..-0.37, z -0.23..0.42)."""
    mb = MB("SM_Prop_UpgradeBench")
    L, Hb, D = 2.4, 0.95, 0.85
    z0 = -D / 2                       # shadow board face (wall side)
    rng = random.Random(3)
    # --- frame: legs on levelling feet, aprons, stretchers, tread-plate undershelf
    lx, lz = L / 2 - 0.04, D / 2 - 0.04
    for sx in (-1, 1):
        for sz in (-1, 1):
            x, z = sx * lx, sz * lz
            mb.cylinder((x, 0.0, z), (x, 0.012, z), 0.035, RUB, segments=10)
            mb.cylinder((x, 0.012, z), (x, 0.05, z), 0.009, IRON, segments=6)
            mb.cylinder((x, 0.03, z), (x, 0.042, z), 0.016, IRON, segments=6)
            mb.box((x, (0.05 + Hb - 0.07) / 2, z), (0.06, Hb - 0.07 - 0.05, 0.06), IRON, bevel=0.008)
    for sz in (-1, 1):
        mb.box((0, 0.84, sz * lz), (2 * lx - 0.06, 0.08, 0.04), IRON, bevel=0.006)
        mb.box((0, 0.15, sz * lz), (2 * lx - 0.06, 0.04, 0.04), IRON, bevel=0.005)
    for sx in (-1, 1):
        mb.box((sx * lx, 0.84, 0), (0.04, 0.08, 2 * lz - 0.06), IRON, bevel=0.006)
        mb.box((sx * lx, 0.15, 0), (0.04, 0.04, 2 * lz - 0.06), IRON, bevel=0.005)
    mb.box((0, 0.175, 0), (2 * lx - 0.06, 0.01, 2 * lz - 0.02), TREAD)
    # --- top: laminated planks (surface exactly at Hb) with an angle-iron nosing screwed to the front edge
    nst = 6
    for k in range(nst):
        mb.box((0, Hb - 0.035, -D / 2 + D / nst * (k + 0.5)), (L, 0.07, D / nst), WOOD, bevel=0.006)
    mb.box((0, Hb - 0.0375, D / 2 + 0.003), (L, 0.075, 0.006), IRON, bevel=0.002)
    for k in range(8):
        rivet(mb, (-1.05 + k * 0.3, Hb - 0.035, D / 2 + 0.006), (0, 0, 1), r=0.006)
    # --- drawer cabinet hung under the top on the right, middle drawer ajar
    mb.box((0.715, 0.63, 0.015), (0.83, 0.34, 0.75), IRON, bevel=0.008)
    for k, y in enumerate((0.745, 0.635, 0.525)):
        dz = 0.06 if k == 1 else 0.0
        zf_ = 0.39 + dz
        mb.box((0.715, y, zf_ + 0.01), (0.79, 0.1, 0.02), GREEN, bevel=0.006)
        handle_u(mb, (0.635, y - 0.012, zf_ + 0.02), (0.795, y - 0.012, zf_ + 0.02), (0, 0, 1), 0.028, 0.007, IRON)
        mb.box((0.715, y + 0.03, zf_ + 0.0215), (0.075, 0.032, 0.003), BRASS)
        mb.box((0.715, y + 0.03, zf_ + 0.0235), (0.062, 0.022, 0.002), CREAM)
        if dz:
            for sx in (-1, 1):
                mb.box((0.715 + sx * 0.38, y - 0.005, zf_ - 0.06), (0.012, 0.08, 0.12), GREEN)
            mb.box((0.715, y - 0.042, zf_ - 0.06), (0.76, 0.006, 0.12), GREEN)
            for j in range(9):
                nut(mb, (0.715 + rng.uniform(-0.3, 0.3), y - 0.039, zf_ - 0.06 + rng.uniform(-0.04, 0.03)), (0, 1, 0), r=0.01, washer=False,
                    stud=bool(j % 2))
    # --- shadow board on two posts, with a shelf of tins and a lamp
    for sx in (-1, 1):
        mb.box((sx * 1.16, 0.006, z0 - 0.005), (0.09, 0.012, 0.05), IRON)
        mb.box((sx * 1.16, (0.012 + 2.3) / 2, z0 - 0.01), (0.04, 2.3 - 0.012, 0.04), IRON, bevel=0.006)
        mb.cylinder((sx * 1.16, 2.3, z0 - 0.01), (sx * 1.16, 2.31, z0 - 0.01), 0.02, IRON, segments=8)
    mb.box((0, (0.92 + 2.24) / 2, z0 - 0.015), (2.28, 2.24 - 0.92, 0.03), GREEN)
    for (cx_, cy_, w_, h_) in ((0, 2.225, 2.28, 0.03), (0, 0.95 + 0.015, 2.28, 0.03), (-1.125, 1.595, 0.03, 1.23), (1.125, 1.595, 0.03, 1.23)):
        mb.box((cx_, cy_, z0 + 0.003), (w_, h_, 0.006), IRON, bevel=0.002)
    mb.box((0, 2.25, z0 + 0.06), (2.28, 0.02, 0.15), WOOD, bevel=0.004)
    for x in (-0.8, 0.8):
        prism_zy(mb, [(z0, 2.24), (z0 + 0.12, 2.24), (z0, 2.12)], x - 0.006, x + 0.006, IRON)
    for (x, r, h, mat_) in ((-1.0, 0.06, 0.11, RED), (-0.86, 0.05, 0.08, GREEN), (-0.75, 0.05, 0.08, GREEN), (-0.2, 0.07, 0.13, CREAM),
                            (0.02, 0.045, 0.1, RED), (0.62, 0.06, 0.09, BLACK), (0.76, 0.06, 0.09, BLACK), (0.98, 0.07, 0.12, OCHRE)):
        tin(mb, (x, 2.26, z0 + 0.075), r, h, mat_)
    mb.box((0.42, 2.12, z0 + 0.004), (0.06, 0.08, 0.008), IRON, bevel=0.002)
    mb.tube([(0.42, 2.12, z0), (0.42, 2.12, z0 + 0.1), (0.42, 2.17, z0 + 0.2), (0.42, 2.17, -0.09), (0.42, 2.115, -0.09)], 0.01, IRON,
            segments=8, bend=0.04, bend_steps=3)
    _enamel_lamp(mb, (0.42, 2.115, -0.09), 0.8)
    # tools over their painted outlines
    for k, (x, ln) in enumerate(((0.98, 0.27), (0.915, 0.25), (0.85, 0.23), (0.785, 0.21), (0.72, 0.19), (0.655, 0.17))):
        _spanner(mb, x, 2.13, ln, z0)
    _sil_rect(mb, 0.53, 1.82, 0.05, 0.4, z0 + 0.001)                 # missing: the big adjustable spanner
    _sil_disc(mb, 0.53, 1.99, 0.045, z0 + 0.001)
    _hammer(mb, 0.29, 2.1, z0, 0.32)
    _hammer(mb, 0.12, 2.08, z0, 0.28)
    _hammer(mb, -0.06, 2.08, z0, 0.3, tool=False)                    # missing
    yr = 2.0
    mb.box((-0.285, yr, z0 + 0.025), (0.3, 0.012, 0.05), IRON, bevel=0.003)
    for x in (-0.42, -0.15):
        prism_zy(mb, [(z0, yr - 0.006), (z0 + 0.05, yr - 0.006), (z0, yr - 0.06)], x - 0.004, x + 0.004, IRON)
    for k, x in enumerate((-0.405, -0.365, -0.325, -0.285, -0.245)):
        _rack_tool(mb, x, yr, z0 + 0.028, (RED, BLACK, RED, OCHRE, BLACK)[k], blade=0.1 + 0.015 * (k % 3))
    for x in (-0.2, -0.165):
        _rack_tool(mb, x, yr, z0 + 0.028, WOOD, blade=0.2, file_=True)
    _pliers(mb, -0.52, 1.96, z0, RED)
    _pliers(mb, -0.62, 1.95, z0, BLACK)
    _saw(mb, -0.88, 2.17, z0)
    _c_clamp(mb, -1.0, 1.47, z0, RED)
    _c_clamp(mb, -0.86, 1.45, z0, BLACK)
    for k in range(3):
        mb.torus((-0.62 + 0.004 * k, 1.42 - 0.003 * k, z0 + 0.006 + k * 0.011), (0, 0, 1), 0.075, 0.0055, VERD, seg_major=20, seg_minor=5)
    _peg(mb, -0.62, 1.42 + 0.075 - 0.0055 - 0.0035, z0)
    # --- engineer's vise on the front-right corner
    vx, vz = 0.95, 0.33
    mb.box((vx, Hb + 0.01, vz), (0.17, 0.02, 0.15), GREEN, bevel=0.005)
    for dx in (-0.065, 0.065):
        for dz in (-0.055, 0.055):
            nut(mb, (vx + dx, Hb + 0.02, vz + dz), (0, 1, 0), r=0.008, washer=False)
    mb.cylinder((vx, Hb + 0.02, vz), (vx, Hb + 0.045, vz), 0.07, GREEN, segments=16)
    bar(mb, (vx + 0.07, Hb + 0.032, vz), (vx + 0.12, Hb + 0.032, vz + 0.02), 0.012, 0.012, IRON)
    # fixed jaw: narrow body, anvil step at the back, wide jaw head at the front edge
    mb.box((vx, Hb + 0.075, 0.345), (0.11, 0.06, 0.15), GREEN, bevel=0.01)
    mb.box((vx, Hb + 0.115, 0.31), (0.1, 0.022, 0.08), GREEN, bevel=0.006)
    mb.box((vx, Hb + 0.13, 0.39), (0.17, 0.05, 0.06), GREEN, bevel=0.01)
    mb.box((vx, Hb + 0.135, 0.425), (0.16, 0.04, 0.01), IRON, bevel=0.002)
    # moving jaw on the slide, 2 cm open
    mb.box((vx, Hb + 0.075, 0.497), (0.11, 0.06, 0.07), GREEN, bevel=0.01)
    mb.box((vx, Hb + 0.13, 0.49), (0.17, 0.05, 0.056), GREEN, bevel=0.01)
    mb.box((vx, Hb + 0.135, 0.457), (0.16, 0.04, 0.01), IRON, bevel=0.002)
    for k in range(3):
        for zz in (0.4305, 0.4515):
            mb.box((vx, Hb + 0.122 + k * 0.012, zz), (0.16, 0.003, 0.002), IRON)
    mb.box((vx, Hb + 0.075, 0.41), (0.06, 0.04, 0.26), IRON)
    mb.cylinder((vx, Hb + 0.075, 0.532), (vx, Hb + 0.075, 0.578), 0.013, IRON, segments=8)
    mb.cylinder((vx, Hb + 0.075, 0.546), (vx, Hb + 0.075, 0.578), 0.022, IRON, segments=10)
    mb.cylinder((vx, Hb + 0.075 + 0.036, 0.562), (vx, Hb + 0.075 - 0.2, 0.562), 0.0095, IRON, segments=6)
    for yb in (Hb + 0.075 + 0.036, Hb + 0.075 - 0.2):
        mb.lathe([(0, -0.015), (0.012, -0.009), (0.015, 0.0), (0.012, 0.009), (0, 0.015)], IRON, segments=8, m=trs((vx, yb, 0.562)))
    # --- bench grinder: base, ribbed motor, spindle, two wheels in guards, tool rests, eye shields, switch, cable
    gx, gy, gz = 0.40, Hb + 0.165, -0.12
    mb.box((gx, Hb + 0.0125, gz), (0.24, 0.025, 0.17), GREEN, bevel=0.008)
    mb.box((gx, Hb + 0.058, gz), (0.12, 0.068, 0.11), GREEN, bevel=0.01)
    for dx in (-0.1, 0.1):
        for dz in (-0.065, 0.065):
            nut(mb, (gx + dx, Hb + 0.025, gz + dz), (0, 1, 0), r=0.007, washer=False)
    prof = [(0, -0.13), (0.035, -0.13), (0.06, -0.12), (0.072, -0.1), (0.075, -0.088)]
    for h0 in (-0.07, -0.035, 0.0, 0.035):
        prof += [(0.075, h0), (0.082, h0 + 0.004), (0.082, h0 + 0.014), (0.075, h0 + 0.018)]
    prof += [(0.075, 0.088), (0.072, 0.1), (0.06, 0.12), (0.035, 0.13), (0, 0.13)]
    mb.lathe(prof, GREEN, segments=16, m=blib._frame((gx, gy, gz), (1, 0, 0)))
    mb.cylinder((gx - 0.255, gy, gz), (gx + 0.255, gy, gz), 0.011, IRON, segments=8)
    for sgn, wheel_mat in ((-1, IRON), (1, CREAM)):
        xw = gx + sgn * 0.2025                       # wheel centre plane
        mb.cylinder((gx + sgn * 0.13, gy, gz), (gx + sgn * 0.176, gy, gz), 0.03, GREEN, segments=10)
        mb.cylinder((xw - 0.0125, gy, gz), (xw + 0.0125, gy, gz), 0.075, wheel_mat, segments=20)
        for side in (-1, 1):
            mb.cylinder((xw + side * 0.0125, gy, gz), (xw + side * 0.0185, gy, gz), 0.035, IRON, segments=10)
        # guard: slatted band over the top and back, solid side plates; open at the front
        a_lo, a_hi = math.radians(28), math.radians(332)
        nsl = 10
        for k in range(nsl):
            a = a_lo + (a_hi - a_lo) * (k + 0.5) / nsl
            da = (a_hi - a_lo) / nsl
            rr = 0.09
            cyy, czz = gy + rr * math.sin(a), gz + rr * math.cos(a)
            chord = 2 * rr * math.sin(da / 2) + 0.003
            mb.box((0, 0, 0), (0.058, chord, 0.004), GREEN, m=trs((xw, cyy, czz), (-math.degrees(a), 0, 0)))
        sector = [(0.0, 0.0)] + [(0.092 * math.cos(a_lo + (a_hi - a_lo) * k / 12), 0.092 * math.sin(a_lo + (a_hi - a_lo) * k / 12)) for k in range(13)]
        for side in (-1, 1):
            xp = xw + side * 0.027
            prism_zy(mb, [(gz + pz, gy + py) for pz, py in sector], xp - 0.002, xp + 0.002, GREEN)
        mb.cylinder((xw + sgn * 0.029, gy, gz), (xw + sgn * 0.038, gy, gz), 0.014, IRON, segments=6)
        # tool rest on a bracket from the guard's lower edge
        ry = gy - 0.012
        mb.box((xw, ry - 0.003, gz + 0.095), (0.05, 0.006, 0.035), IRON)
        bar(mb, (xw, ry - 0.006, gz + 0.09), (xw, gy - 0.09 * math.sin(a_lo) - 0.004, gz + 0.09 * math.cos(a_lo)), 0.012, 0.006, IRON)
        # eye shield on a rod from the guard top
        mb.cylinder((xw, gy + 0.087, gz + 0.02), (xw, gy + 0.1147, gz + 0.1038), 0.004, IRON, segments=5)
        mb.box((0, 0, 0), (0.06, 0.045, 0.003), GLASS, m=trs((xw, gy + 0.095, gz + 0.09), (35, 0, 0)))
        mb.box((0, 0.024, 0), (0.064, 0.008, 0.008), IRON, m=trs((xw, gy + 0.095, gz + 0.09), (35, 0, 0)))
    mb.box((gx, Hb + 0.05, gz + 0.065), (0.05, 0.04, 0.02), BLACK, bevel=0.004)
    mb.cylinder((gx, Hb + 0.05, gz + 0.075), (gx, Hb + 0.05, gz + 0.083), 0.009, RED, segments=8)
    mb.box((gx, 1.08, z0 + 0.0175), (0.08, 0.08, 0.035), BLACK, bevel=0.006)
    mb.tube([(gx, gy - 0.03, gz - 0.07), (gx, Hb + 0.03, gz - 0.13), (gx, Hb + 0.008, -0.31), (gx, Hb + 0.008, z0 + 0.06),
             (gx, 1.05, z0 + 0.03)], 0.007, RUB, segments=6, bend=0.04, bend_steps=3)
    # --- single-cylinder engine on a trunnion stand
    ex, ez = -0.1, -0.17
    mb.box((ex, Hb + 0.0075, ez), (0.42, 0.015, 0.28), IRON, bevel=0.004)
    for dx in (-0.18, 0.18):
        for dz in (-0.11, 0.11):
            nut(mb, (ex + dx, Hb + 0.015, ez + dz), (0, 1, 0), r=0.009, washer=False)
    for x in (ex - 0.19, ex + 0.19):
        mb.box((x, (Hb + 0.015 + 1.2) / 2, ez), (0.04, 1.2 - Hb - 0.015, 0.04), IRON, bevel=0.005)
        for sz in (-1, 1):
            prism_zy(mb, [(ez + sz * 0.02, Hb + 0.015), (ez + sz * 0.09, Hb + 0.015), (ez + sz * 0.02, Hb + 0.1)], x - 0.004, x + 0.004, IRON)
        mb.box((x, 1.225, ez), (0.05, 0.05, 0.07), IRON, bevel=0.008)
    mb.cylinder((ex - 0.215, 1.225, ez), (ex + 0.215, 1.225, ez), 0.014, IRON, segments=8)
    mb.box((ex, 1.22, ez), (0.28, 0.22, 0.2), RED, bevel=0.02)
    prof = [(0, 1.33), (0.07, 1.33)]
    yb = 1.345
    for k in range(6):
        prof += [(0.06, yb), (0.06, yb + 0.004), (0.082, yb + 0.006), (0.082, yb + 0.014), (0.06, yb + 0.016)]
        yb += 0.028
    prof += [(0.06, 1.52), (0, 1.52)]
    mb.lathe(prof, IRON, segments=12, m=trs((ex, 0, ez)))
    mb.box((ex, 1.54, ez), (0.17, 0.04, 0.17), IRON, bevel=0.01)
    mb.box((ex, 1.575, ez), (0.12, 0.035, 0.1), RED, bevel=0.014)
    for dx in (-0.07, 0.07):
        for dz in (-0.07, 0.07):
            nut(mb, (ex + dx, 1.56, ez + dz), (0, 1, 0), r=0.008, washer=False)
    mb.cylinder((ex + 0.04, 1.59, ez + 0.02), (ex + 0.04, 1.63, ez + 0.02), 0.012, BRASS, segments=8)
    mb.tube([(ex + 0.04, 1.62, ez + 0.02), (ex + 0.1, 1.62, ez + 0.02), (ex + 0.15, 1.45, ez + 0.02), (ex + 0.14, 1.3, ez + 0.02)], 0.004, BRASS,
            segments=5, bend=0.03)
    mb.tube([(ex - 0.08, 1.54, ez), (ex - 0.16, 1.54, ez), (ex - 0.2, 1.48, ez)], 0.022, IRON, segments=10, bend=0.04, caps=True)
    mb.cylinder((ex - 0.1978, 1.4833, ez), (ex - 0.2044, 1.4733, ez), 0.04, IRON, segments=10)
    mb.lathe([(0, 1.33), (0.015, 1.33), (0.015, 1.35), (0.022, 1.36), (0.018, 1.375), (0, 1.38)], BRASS, segments=8, m=trs((ex + 0.1, 0, ez + 0.06)))
    fy, fz = 1.2, ez + 0.1          # flywheel on the crankshaft at the front face
    mb.cylinder((ex, fy, fz - 0.005), (ex, fy, fz + 0.05), 0.016, IRON, segments=8)
    mb.ring((ex, fy, fz + 0.03), (0, 0, 1), 0.11, 0.088, 0.03, IRON, segments=24)
    mb.cylinder((ex, fy, fz + 0.012), (ex, fy, fz + 0.048), 0.032, IRON, segments=10)
    for k in range(5):
        a = 2 * math.pi * k / 5 + 0.3
        bar(mb, (ex + 0.03 * math.cos(a), fy + 0.03 * math.sin(a), fz + 0.03), (ex + 0.092 * math.cos(a), fy + 0.092 * math.sin(a), fz + 0.03),
            0.014, 0.012, IRON, up=(0, 0, 1))
    # --- on the top: a hammer, an oil can, a tray of nuts
    hm = trs((0.16, Hb, 0.22), (0, 32, 0))
    mb.box((0, 0.012, 0), (0.026, 0.024, 0.3), WOOD, m=hm, bevel=0.006)
    mb.box((0, 0.015, 0.155), (0.1, 0.03, 0.03), IRON, m=hm, bevel=0.006)
    mb.lathe([(0, 0), (0.05, 0), (0.05, 0.006), (0.046, 0.05), (0.03, 0.07), (0.012, 0.08), (0, 0.08)], RED, segments=12, m=trs((-0.22, Hb, 0.28)))
    mb.cylinder((-0.22, Hb + 0.075, 0.28), (-0.22, Hb + 0.2, 0.36), 0.004, BRASS, segments=6, radius1=0.002)
    mb.tube([(-0.22, Hb + 0.032, 0.236), (-0.22, Hb + 0.04, 0.205), (-0.22, Hb + 0.1, 0.215), (-0.22, Hb + 0.083, 0.266)], 0.004, BRASS,
            segments=5, bend=0.015, bend_steps=3)
    tx_, tz_ = 0.56, 0.2
    mb.box((tx_, Hb + 0.003, tz_), (0.17, 0.006, 0.12), IRON)
    for (dx, dz, w_, d_) in ((0, -0.058, 0.17, 0.004), (0, 0.058, 0.17, 0.004), (-0.083, 0, 0.004, 0.12), (0.083, 0, 0.004, 0.12)):
        mb.box((tx_ + dx, Hb + 0.02, tz_ + dz), (w_, 0.04, d_), IRON)
    for j in range(8):
        nut(mb, (tx_ + rng.uniform(-0.06, 0.06), Hb + 0.006, tz_ + rng.uniform(-0.04, 0.04)), (0, 1, 0), r=0.009, washer=bool(j % 3 == 0), stud=False)
    # --- undershelf: crate of scrap, coiled hose, steel case
    cx_, cz_ = -0.65, 0.0
    for (dx, dz, w_, d_) in ((-0.24, 0, 0.02, 0.4), (0.24, 0, 0.02, 0.4), (0, -0.19, 0.5, 0.02), (0, 0.19, 0.5, 0.02)):
        mb.box((cx_ + dx, 0.30, cz_ + dz), (w_, 0.24, d_), WOOD)
    mb.box((cx_, 0.19, cz_), (0.48, 0.02, 0.38), WOOD)
    mb.box((cx_, 0.33, cz_), (0.46, 0.04, 0.36), IRON)
    mb.cylinder((cx_ - 0.1, 0.38, cz_ - 0.05), (cx_ + 0.12, 0.38, cz_ + 0.06), 0.03, IRON, segments=8)
    mb.prism(gear_outline(0.07, 0.058, 12), 0.02, BRASS, m=trs((cx_ + 0.08, 0.35, cz_ - 0.08), (-90, 0, 0)))
    for k in range(3):   # six-sided tube section: its flats sit 0.866 r from the centre line
        mb.torus((0.05, 0.18 + 0.021 * 0.866 - 0.001 + k * 0.035, 0.05), (0, 1, 0), 0.14 - 0.006 * k, 0.021, RUB, seg_major=18, seg_minor=6)
    mb.box((0.72, 0.29, -0.05), (0.36, 0.22, 0.24), GREEN, bevel=0.012)
    mb.box((0.72, 0.36, -0.05), (0.365, 0.012, 0.245), BLACK)
    handle_u(mb, (0.66, 0.40, -0.05), (0.78, 0.40, -0.05), (0, 1, 0), 0.03, 0.007, BLACK)
    col = MB("SM_Prop_UpgradeBench_COL")
    col.box((0, Hb / 2, 0), (L, Hb, D), IRON)
    return [mb.build(), col.build(weighted=False)]


def _on_sheet(s, px, py):
    """Board-plane (x, y) of a point given in a sheet's local coordinates. s = (cx, cy, w, h, rot_deg, ...)."""
    a = math.radians(s[4])
    return s[0] + px * math.cos(a) - py * math.sin(a), s[1] + px * math.sin(a) + py * math.cos(a)


@asset
def SM_Prop_ExpeditionBoard():
    """Chart board facing +Z (the wall is at -Z) with a slanted chart table in front. Pass E: the board stands on its
    own steel legs and footed braces (it used to hang in mid-air 0.4 m off the bow wall); a timber-framed plank panel
    with brass corner plates carries pinned charts (sub-rects of the chart texture, so no single big bright card), a
    depth-profile strip, a typed list, notes and photographs, red string between pins, a clipboard, and a hooded brass
    picture lamp over the top. The chart table is a plan chest with four drawers under a 12-degree top with a pencil
    ledge, a chart, parallel rule, dividers, a magnifier, a compass and chart weights (footprint and collider kept)."""
    mb = MB("SM_Prop_ExpeditionBoard")
    rng = random.Random(9)
    zp = 0.01                       # plank panel face
    # --- legs with footed braces, timber frame, plank panel, brass corner plates
    for sx in (-1, 1):
        x = sx * 1.14
        mb.box((x, 0.6, 0.0), (0.05, 1.2, 0.05), IRON, bevel=0.006)
        mb.box((x, 0.012, 0.16), (0.06, 0.024, 0.4), IRON, bevel=0.004)
        bar(mb, (x, 0.55, 0.02), (x, 0.022, 0.31), 0.03, 0.03, IRON, bevel=0.004)
        for zz in (0.07, 0.33):
            nut(mb, (x, 0.024, zz), (0, 1, 0), r=0.011)
        for y in (1.06, 1.16):
            mb.box((x, y, 0.005), (0.095, 0.035, 0.07), IRON, bevel=0.004)
            nut(mb, (x, y, 0.04), (0, 0, 1), r=0.009, washer=False)
        mb.box((x, 1.84, 0.005), (0.08, 1.68, 0.06), WOOD, bevel=0.008)
    for y in (1.03, 2.65):
        mb.box((0, y, 0.005), (2.2, 0.06, 0.06), WOOD, bevel=0.008)
    mb.box((0, 1.84, -0.005), (2.2, 1.56, 0.03), WOOD)
    for sx in (-1, 1):
        for sy in (-1, 1):
            cx_, cy_ = sx * 1.14, 1.84 + sy * 0.81
            mb.box((cx_ - sx * 0.02, cy_, 0.037), (0.12, 0.05, 0.004), BRASS, bevel=0.0015)
            mb.box((cx_, cy_ - sy * 0.02, 0.037), (0.05, 0.12, 0.004), BRASS, bevel=0.0015)
            for (dx, dy) in ((-sx * 0.05, 0.0), (0.0, -sy * 0.05), (0.0, 0.0)):
                rivet(mb, (cx_ + dx, cy_ + dy, 0.039), (0, 0, 1), r=0.006, mat=BRASS)
    # --- sheets: (cx, cy, w, h, rot, material, uv, layer)
    S = {
        "main": (0.18, 1.86, 1.06, 0.8, -1.2, CHART, (0.05, 0.05, 0.95, 0.92), 0),
        "b": (-0.73, 2.27, 0.5, 0.36, 2.5, CHART, (0.62, 0.55, 1.0, 0.95), 0),
        "c": (-0.78, 1.55, 0.46, 0.4, -3.0, CHART, (0.0, 0.05, 0.42, 0.5), 0),
        "strip": (0.25, 1.3, 0.9, 0.16, 0.8, CHART, (0.15, 0.4, 0.95, 0.52), 0),
        "list": (0.9, 1.95, 0.26, 0.36, 1.5, CREAM, None, 0),
        "n1": (0.86, 2.4, 0.13, 0.16, 4.0, CREAM, None, 0),
        "n2": (0.63, 2.22, 0.12, 0.15, -6.0, CREAM, None, 1),
        "n3": (-0.4, 2.42, 0.14, 0.17, -3.0, CREAM, None, 0),
        "n4": (-0.33, 1.5, 0.12, 0.14, 5.0, CREAM, None, 1),
        "n5": (-0.98, 1.2, 0.13, 0.16, -2.0, CREAM, None, 0),
        "p1": (-0.97, 2.0, 0.11, 0.085, 3.0, CREAM, None, 0),
        "p2": (0.42, 2.38, 0.11, 0.085, -4.0, CREAM, None, 0),
    }
    lay = 0.0016

    def zs(s):          # front surface of a sheet
        return zp + (s[7] + 1) * lay

    for key, s in S.items():
        cx_, cy_, w_, h_, rot_, mat_, uv_, layer = s
        m = trs((cx_, cy_, zp + layer * lay), (0, 0, rot_))
        sheet(mb, m, w_, h_, mat_, uv_ or (0.0, 0.0, 1.0, 1.0), t=lay)
        if key == "list" or key.startswith("n"):
            rows = 9 if key == "list" else 3
            for k in range(rows):
                ln = (w_ - 0.05) * (0.55 + 0.45 * rng.random())
                yy = h_ / 2 - 0.045 - k * (h_ - 0.08) / max(rows - 1, 1) * (1.0 if key == "list" else 0.6)
                mb.box((w_ / 2 - 0.025 - ln / 2, yy, lay + 0.0004), (ln, 0.005, 0.0008), BLACK, m=m)
        if key.startswith("p"):
            mb.box((0, 0.006, lay + 0.0004), (w_ - 0.016, h_ - 0.03, 0.0008), BLACK, m=m)
    # pins: two at the top of each chart and list, one per note and photograph
    pins = {}
    for key, s in S.items():
        cx_, cy_, w_, h_ = s[:4]
        if s[5] == CHART or key == "list":
            spots = [(w_ / 2 - 0.03, h_ / 2 - 0.03), (-(w_ / 2 - 0.03), h_ / 2 - 0.03)]
            if key in ("main", "c"):
                spots += [(w_ / 2 - 0.03, -(h_ / 2 - 0.03)), (-(w_ / 2 - 0.03), -(h_ / 2 - 0.03))]
        else:
            spots = [(0.0, h_ / 2 - 0.022)]
        for k, (px, py) in enumerate(spots):
            x, y = _on_sheet(s, px, py)
            push_pin(mb, (x, y, zs(s)), (0, 0, 1), RED if (k + len(key)) % 3 else BRASS)
            pins[(key, k)] = (x, y, zs(s))
    # route marks on the main chart (texture: the cross at uv (0.298, 0.219), the ringed start at (0.62, 0.82))
    sm = S["main"]

    def chart_pt(u, v):
        u0, v0, u1, v1 = sm[6]
        return _on_sheet(sm, sm[2] / 2 - (u - u0) / (u1 - u0) * sm[2], -sm[3] / 2 + (v - v0) / (v1 - v0) * sm[3])

    for k, (u, v) in enumerate(((0.298, 0.219), (0.62, 0.82), (0.45, 0.45), (0.85, 0.3))):
        x, y = chart_pt(u, v)
        push_pin(mb, (x, y, zs(sm)), (0, 0, 1), RED if k < 2 else BRASS, r=0.0065)
        pins[("route", k)] = (x, y, zs(sm))
    for a, b in ((("route", 0), ("n4", 0)), (("route", 0), ("c", 0)), (("route", 0), ("strip", 1)), (("route", 1), ("n3", 0)),
                 (("route", 1), ("n2", 0)), (("route", 1), ("b", 0)), (("route", 2), ("p2", 0))):
        pa, pb = pins[a], pins[b]
        mb.tube([(pa[0], pa[1], pa[2] + 0.009), (pb[0], pb[1], pb[2] + 0.009)], 0.0013, RED, segments=4, caps=False)
    # clipboard on a nail
    cbm = trs((0.88, 1.45, zp), (0, 0, 2.0))
    mb.box((0, 0, 0.003), (0.23, 0.32, 0.006), WOOD, m=cbm)
    for k in range(3):
        sheet(mb, cbm @ trs((0.003 * k, -0.012 - 0.002 * k, 0.006 + k * lay)), 0.21, 0.28, CREAM, t=lay)
    for k in range(6):
        mb.box((0.09 - 0.04 * (k % 2), 0.08 - k * 0.035, 0.006 + 3 * lay + 0.0004), (0.14 - 0.04 * (k % 2), 0.005, 0.0008), BLACK, m=cbm)
    mb.box((0, 0.145, 0.012), (0.1, 0.03, 0.012), BRASS, m=cbm, bevel=0.003)
    mb.cylinder((0, 0.152, 0.0), (0, 0.152, 0.022), 0.004, IRON, segments=5, m=cbm)
    # --- hooded brass picture lamp on two arms from the top rail
    ly, lz, lr = 2.715, 0.27, 0.07
    for x in (-0.55, 0.55):
        mb.tube([(x, 2.66, 0.03), (x, 2.745, 0.09), (x, 2.778, 0.235)], 0.01, BRASS, segments=8, bend=0.04, bend_steps=3)
        mb.box((x, 2.65, 0.037), (0.05, 0.03, 0.006), BRASS, bevel=0.002)
    a_lo, a_hi = math.radians(-40), math.radians(165)
    nsl = 9
    for k in range(nsl):
        a = a_lo + (a_hi - a_lo) * (k + 0.5) / nsl
        chord = 2 * lr * math.sin((a_hi - a_lo) / nsl / 2) + 0.003
        mb.box((0, 0, 0), (1.24, chord, 0.003), BRASS, m=trs((0, ly + lr * math.sin(a), lz + lr * math.cos(a)), (-math.degrees(a), 0, 0)))
    sector = [(0.0, 0.0)] + [((lr + 0.003) * math.cos(a_lo + (a_hi - a_lo) * k / 8), (lr + 0.003) * math.sin(a_lo + (a_hi - a_lo) * k / 8)) for k in range(9)]
    for sx in (-1, 1):
        prism_zy(mb, [(lz + pz, ly + py) for pz, py in sector], sx * 0.62 - 0.002, sx * 0.62 + 0.002, BRASS)
        mb.cylinder((sx * 0.618, ly, lz), (sx * 0.57, ly, lz), 0.02, IRON, segments=8)
    mb.cylinder((-0.57, ly, lz), (0.57, ly, lz), 0.013, BULB, segments=10)
    # --- chart table: plan chest with four drawers, wedge cheeks, a 12-degree top with a pencil ledge
    mb.box((0, 0.04, 0.75), (1.36, 0.08, 0.66), BLACK, bevel=0.006)
    mb.box((0, 0.42, 0.75), (1.4, 0.68, 0.7), WOOD, bevel=0.01)
    for k, y in enumerate((0.165, 0.325, 0.485, 0.645)):
        mb.box((0, y, 1.11), (1.32, 0.15, 0.02), WOOD, bevel=0.006)
        for x in (-0.42, 0.42):
            handle_u(mb, (x - 0.05, y - 0.02, 1.12), (x + 0.05, y - 0.02, 1.12), (0, 0, 1), 0.02, 0.0065, BRASS)
        mb.box((0, y + 0.03, 1.1215), (0.1, 0.04, 0.003), BRASS)
        mb.box((0, y + 0.03, 1.1235), (0.085, 0.028, 0.002), CREAM)
    for sx in (-1, 1):
        prism_zy(mb, [(0.4, 0.76), (1.1, 0.76), (1.1, 0.8001), (0.4, 0.9488)], sx * 0.7 - 0.02, sx * 0.7 + 0.02, WOOD)
    mb.box((0, 0.856, 0.39), (1.36, 0.192, 0.02), WOOD)
    top = trs((0, 0.9, 0.75), (12, 0, 0))   # far edge raised so the chart faces whoever stands at +Z
    mb.box((0, 0, 0), (1.5, 0.05, 0.8), WOOD, bevel=0.012, m=top)
    mb.box((0, 0.037, 0.385), (1.46, 0.024, 0.02), BRASS, bevel=0.004, m=top)
    sheet(mb, top @ trs((0.0, 0.025, -0.03), (-90, 0, 0)), 1.2, 0.62, CHART, (0.12, 0.15, 0.82, 0.88), t=lay)
    ts = 0.025 + lay                         # chart surface in the top's frame
    # parallel rule
    pr = top @ trs((-0.22, ts, 0.06), (0, 18, 0))
    for dz in (-0.045, 0.045):
        mb.box((0, 0.004, dz), (0.46, 0.008, 0.045), BLACK, m=pr, bevel=0.002)
    for dx in (-0.15, 0.15):
        mb.box((0, 0.009, 0), (0.012, 0.002, 0.1), BRASS, m=pr @ trs((dx, 0, 0), (0, 25, 0)))
        for dz in (-0.04, 0.04):
            mb.cylinder((0, 0.008, 0), (0, 0.012, 0), 0.006, BRASS, segments=6, m=pr @ trs((dx, 0, 0), (0, 25, 0)) @ trs((0, 0, dz)))
    # dividers lying open
    dv = top @ trs((0.3, ts, -0.12), (0, -30, 0))
    for ang in (-14, 14):
        mb.box((0, 0.003, 0.08), (0.008, 0.006, 0.16), BRASS, m=dv @ trs((0, 0, 0), (0, ang, 0)))
    mb.cylinder((0, 0.0, 0), (0, 0.012, 0), 0.012, BRASS, segments=8, m=dv)
    # magnifier, compass, chart weights, pencil against the ledge
    mg = top @ trs((0.48, ts, 0.16), (0, 40, 0))
    mb.ring((0, 0.006, 0), (0, 1, 0), 0.05, 0.04, 0.012, BRASS, segments=16, m=mg)
    mb.cylinder((0, 0.002, 0), (0, 0.009, 0), 0.041, GLASS, segments=16, m=mg)
    mb.cylinder((0, 0.008, 0.05), (0, 0.008, 0.16), 0.008, WOOD, segments=8, m=mg)
    mb.lathe([(0, 0.0), (0.075, 0.0), (0.078, 0.01), (0.072, 0.035), (0, 0.035)], BRASS, segments=16, m=top @ trs((0.52, ts, -0.2)))
    mb.cylinder((0, 0.035, 0), (0, 0.038, 0), 0.066, GLASS, segments=16, m=top @ trs((0.52, ts, -0.2)))
    for (wx, wz) in ((-0.58, -0.3), (0.06, -0.31)):
        mb.lathe([(0, 0.0), (0.03, 0.0), (0.03, 0.018), (0.012, 0.03), (0.012, 0.045), (0, 0.05)], BRASS, segments=10, m=top @ trs((wx, ts, wz)))
    mb.cylinder((-0.3, 0.029, 0.37), (0.05, 0.029, 0.37), 0.004, OCHRE, segments=6, m=top)
    # One box from leg to leg and from the wall (0.4 m behind the legs where the scene stands it) to the table's front:
    # separate boxes left pockets that snagged the player (LV-015), and a 0.35 m slot behind the legs let the capsule be
    # squeezed through the wall. Plus the panel above it.
    col = MB("SM_Prop_ExpeditionBoard_COL")
    col.box((0, 0.6, 0.375), (2.4, 1.2, 1.55), IRON)
    col.box((0, 1.84, 0.0), (2.36, 1.7, 0.1), IRON)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Prop_DockClamp():
    """Hydraulic docking clamp mounted at the pool edge (base at origin), arm reaching toward +Z. Child 'Arm' pivots
    about its local X at (0, 0.95, 0) (Unity swings it up when the sub is released). Pass E: base plate with eight
    anchor bolts, a tapered pedestal with a hazard skirt and a bolted access cover, a slewing ring, the turret with a
    hazard band, a hydraulic power pack with reservoir, gauge and hoses, clevis cheeks and the pivot pin. The arm is a
    box beam with straps and hazard panels, a hydraulic ram (barrel, gland, polished rod, eyes on lugs, hoses to a
    manifold) driving the clamp head, and a swivel-mounted backing plate with a ribbed rubber pad (contact face kept
    at z 1.99)."""
    mb = MB("SM_Prop_DockClamp")
    s2 = math.sqrt(2)
    mb.box((0, 0.025, 0), (0.9, 0.05, 0.9), IRON, bevel=0.012)
    for (x, z) in ((0.38, 0.2), (0.38, -0.2), (-0.38, 0.2), (-0.38, -0.2), (0.2, 0.38), (-0.2, 0.38), (0.2, -0.38), (-0.2, -0.38)):
        nut(mb, (x, 0.05, z), (0, 1, 0), r=0.017)
    mb.lathe([(0, 0.05), (0.3 * s2, 0.05), (0.3 * s2, 0.15), (0.22 * s2, 0.5), (0.22 * s2, 0.55), (0, 0.55)], OCHRE, segments=4,
             a0=math.pi / 4, a1=math.pi / 4 + 2 * math.pi, mats=[OCHRE, HAZ, OCHRE, IRON, IRON])
    tilt = math.degrees(math.atan(0.08 / 0.35))
    pm = trs((0, 0.33, 0.3 - 0.18 * 0.08 / 0.35), (-tilt, 0, 0))
    mb.box((0, 0, 0.004), (0.2, 0.17, 0.008), OCHRE, m=pm, bevel=0.003)
    for px in (-0.08, 0.08):
        for py in (-0.065, 0.065):
            nut(mb, pm @ Vector((px, py, 0.008)), pm.to_3x3() @ Vector((0, 0, 1)), r=0.009, washer=False)
    mb.cylinder((0, 0.55, 0), (0, 0.6, 0), 0.27, IRON, segments=24)
    for k in range(12):
        a = 2 * math.pi * (k + 0.5) / 12
        mb.cylinder((0.25 * math.cos(a), 0.6, 0.25 * math.sin(a)), (0.25 * math.cos(a), 0.614, 0.25 * math.sin(a)), 0.011, IRON, segments=6)
    mb.lathe([(0, 0.6), (0.23, 0.6), (0.23, 0.735), (0.23, 0.8), (0.235, 0.8), (0.235, 0.815), (0, 0.815)], OCHRE, segments=24,
             mats=[OCHRE, OCHRE, HAZ, IRON, IRON, IRON])
    # hydraulic power pack on the back of the turret: reservoir, gauge, hoses up to the pin swivels
    mb.box((0, 0.705, -0.25), (0.32, 0.19, 0.13), OCHRE, bevel=0.012)
    mb.cylinder((0.07, 0.8, -0.25), (0.07, 0.86, -0.25), 0.045, IRON, segments=12)
    mb.cylinder((0.07, 0.86, -0.25), (0.07, 0.875, -0.25), 0.02, BLACK, segments=8)
    gm = trs((0.16, 0.71, -0.25), (0, 90, 0))
    mb.ring((0, 0, 0.012), (0, 0, 1), 0.04, 0.032, 0.024, BRASS, segments=16, m=gm)
    dial_face(mb, gm @ trs((0, 0, 0.008)), 0.032, DIAL_CELLS["Pressure"], seg=16)
    mb.box((0, 0.011, 0.0095), (0.003, 0.024, 0.002), RED, m=gm @ trs((0, 0, 0), (0, 0, -30)))
    mb.cylinder((0, 0, 0.008), (0, 0, 0.012), 0.004, BRASS, segments=6, m=gm)
    for sx in (-1, 1):
        mb.cylinder((sx * 0.1, 0.8, -0.25), (sx * 0.1, 0.815, -0.25), 0.012, BRASS, segments=6)
        mb.tube([(sx * 0.1, 0.81, -0.25), (sx * 0.1, 0.88, -0.22), (sx * 0.2, 0.92, -0.08), (sx * 0.2, 0.93, -0.035)], 0.014, RUB,
                segments=8, bend=0.05, bend_steps=3)
        mb.cylinder((sx * 0.19, 0.93, -0.035), (sx * 0.215, 0.93, -0.035), 0.02, BRASS, segments=8)
    # clevis cheeks and pivot pin
    arc = [(0.11 * math.cos(math.pi * k / 10), 0.95 + 0.11 * math.sin(math.pi * k / 10)) for k in range(11)]
    cheek = [(-0.16, 0.81), (0.16, 0.81), (0.11, 0.9)] + arc + [(-0.11, 0.9)]
    for sx in (-1, 1):
        prism_zy(mb, cheek, sx * 0.17 - 0.02, sx * 0.17 + 0.02, OCHRE)
        mb.cylinder((sx * 0.19, 0.95, 0), (sx * 0.215, 0.95, 0), 0.05, IRON, segments=6)
    mb.cylinder((-0.235, 0.95, 0), (0.235, 0.95, 0), 0.032, IRON, segments=10)
    base = mb.build()

    arm = MB("Arm")             # authored in the pivot's frame: pivot at the origin, beam along +Z
    arm.cylinder((-0.148, 0, 0), (0.148, 0, 0), 0.095, OCHRE, segments=16)
    arm.box((0, 0, 0.81), (0.2, 0.19, 1.62), OCHRE, bevel=0.018)
    for z in (0.55, 1.05):
        arm.box((0, 0, z), (0.214, 0.204, 0.03), IRON, bevel=0.004)
    for sx in (-1, 1):
        arm.box((sx * 0.102, 0, 1.33), (0.004, 0.15, 0.5), HAZ)
        rivet_row(arm, (sx * 0.104, 0.06, 1.1), (sx * 0.104, 0.06, 1.56), (sx, 0, 0), 4, r=0.006)
        rivet_row(arm, (sx * 0.104, -0.06, 1.1), (sx * 0.104, -0.06, 1.56), (sx, 0, 0), 4, r=0.006)
    # ram: lugs, barrel with gland and end cap, polished rod, eyes, ports, hoses to a manifold
    yr = 0.16
    for (zl, y0) in ((0.24, 0.095), (1.6, 0.06)):
        for sx in (-1, 1):
            arm.box((sx * 0.035, (y0 + yr + 0.03) / 2, zl), (0.012, yr + 0.03 - y0, 0.08), IRON, bevel=0.003)
        arm.cylinder((-0.045, yr, zl), (0.045, yr, zl), 0.011, IRON, segments=6)
        arm.cylinder((-0.028, yr, zl), (0.028, yr, zl), 0.022, IRON, segments=10)
    arm.cylinder((0, yr, 0.26), (0, yr, 0.30), 0.056, IRON, segments=14)
    arm.cylinder((0, yr, 0.30), (0, yr, 0.98), 0.048, BLACK, segments=14)
    arm.cylinder((0, yr, 0.98), (0, yr, 1.02), 0.056, IRON, segments=14)
    arm.cylinder((0, yr, 1.02), (0, yr, 1.578), 0.024, BRASS, segments=10)
    arm.cylinder((0, yr, 0.24), (0, yr, 0.262), 0.02, IRON, segments=8)
    for zp_ in (0.33, 0.94):
        arm.cylinder((0, yr + 0.044, zp_), (0, yr + 0.064, zp_), 0.012, BRASS, segments=6)
    arm.box((0, 0.115, 0.1), (0.09, 0.04, 0.07), IRON, bevel=0.006)
    arm.tube([(0, yr + 0.06, 0.33), (0, yr + 0.085, 0.27), (0.03, 0.15, 0.14), (0.03, 0.13, 0.11)], 0.011, RUB, segments=6, bend=0.03)
    arm.tube([(0, yr + 0.06, 0.94), (0, yr + 0.08, 0.88), (-0.06, yr + 0.07, 0.6), (-0.06, 0.13, 0.15), (-0.03, 0.125, 0.11)], 0.011, RUB,
             segments=6, bend=0.05)
    # clamp head, swivel, backing plate with ribs, ribbed rubber pad
    arm.box((0, -0.1, 1.66), (0.26, 0.34, 0.12), OCHRE, bevel=0.015)
    for sx in (-1, 1):
        arm.box((sx * 0.132, -0.1, 1.66), (0.004, 0.28, 0.1), HAZ)
    arm.cylinder((0, -0.12, 1.715), (0, -0.12, 1.76), 0.075, IRON, segments=14)
    arm.lathe([(0, -0.06), (0.035, -0.05), (0.055, -0.025), (0.06, 0.0), (0.055, 0.025), (0.035, 0.05), (0, 0.06)], IRON, segments=12,
              m=trs((0, -0.12, 1.81), (90, 0, 0)))
    arm.box((0, -0.12, 1.90), (0.6, 0.5, 0.06), IRON, bevel=0.015)
    for sx in (-1, 1):
        arm.box((sx * 0.15, -0.12, 1.85), (0.03, 0.4, 0.04), IRON, bevel=0.005)
    arm.box((0, -0.12, 1.945), (0.56, 0.46, 0.03), RUB, bevel=0.008)
    for k in range(4):
        arm.box((0, -0.12 - 0.165 + k * 0.11, 1.975), (0.56, 0.085, 0.03), RUB, bevel=0.008)
    a = arm.build()
    a.location = blib.u2b((0, 0.95, 0))
    a.parent = base
    return [base, a]


@asset
def SM_Prop_Crane():
    """Gantry crane spanning 11 m along X, legs at x=0 and x=11, beam at 7 m. Child 'Trolley'/'Hook' animate.
    Pass D3: box-section A-frame legs with bracing, end trucks with wheels, an I-beam girder with stiffeners and hazard
    plates, an electric hoist trolley and a hook block on twin falls."""
    mb = MB("SM_Prop_Crane")
    span, top = 11.0, 7.0
    for x in (0.0, span):
        mb.box((x, 0.18, 0), (0.6, 0.36, 2.3), OCHRE, bevel=0.03)          # end truck
        for sz in (-1, 1):
            mb.cylinder((x - 0.22, 0.14, sz * 0.85), (x + 0.22, 0.14, sz * 0.85), 0.14, IRON, segments=14)
            strut(mb, (x, 0.36, sz * 0.9), (x, top - 0.05, sz * 0.22), 0.2, OCHRE)
            bolt(mb, (x + 0.12, 0.36, sz * 0.9 + 0.1), (0, 1, 0), r=0.018, h=0.02)
            bolt(mb, (x - 0.12, 0.36, sz * 0.9 - 0.1), (0, 1, 0), r=0.018, h=0.02)
        for y in (1.6, 3.4, 5.2):
            f = (y - 0.36) / (top - 0.41)
            zz = 0.9 + (0.22 - 0.9) * f
            mb.box((x, y, 0), (0.12, 0.12, 2 * zz), OCHRE, bevel=0.01)
        for (ya, yb) in ((1.6, 3.4), (3.4, 5.2)):
            fa, fb = (ya - 0.36) / (top - 0.41), (yb - 0.36) / (top - 0.41)
            za, zb = 0.9 + (0.22 - 0.9) * fa, 0.9 + (0.22 - 0.9) * fb
            strut(mb, (x, ya, -za), (x, yb, zb), 0.07, OCHRE)
        mb.box((x, top + 0.02, 0), (0.55, 0.14, 0.8), OCHRE, bevel=0.02)   # leg cap under the girder
    ibeam_x(mb, -0.35, span + 0.35, top + 0.09, 0.56, 0.36, 0.035, 0.022, OCHRE)
    for k in range(12):
        x = 0.0 + span * k / 11
        for sz in (-1, 1):
            mb.box((x, top + 0.37, sz * 0.09), (0.016, 0.48, 0.16), OCHRE)
    for sz in (-1, 1):
        mb.box((span / 2, top + 0.37, sz * 0.012), (span - 0.4, 0.32, 0.004), HAZ)
    crane = mb.build()
    tr = MB("Trolley")
    tr.box((0, -0.22, 0), (0.62, 0.3, 0.5), IRON, bevel=0.03)
    tr.cylinder((-0.29, -0.22, 0.0), (-0.6, -0.22, 0.0), 0.13, OCHRE, segments=14)     # hoist motor, bolted to the frame
    for sx in (-1, 1):
        for sz in (-1, 1):
            tr.cylinder((sx * 0.22, 0.03, sz * 0.2), (sx * 0.22, 0.03, sz * 0.12), 0.06, IRON, segments=10)
    tr.box((0, -0.4, 0), (0.3, 0.08, 0.3), IRON, bevel=0.01)
    t = tr.build()
    t.location = blib.u2b((span * 0.35, top + 0.09, 0))
    t.parent = crane
    hk = MB("Hook")
    for sx in (-1, 1):
        hk.cylinder((sx * 0.05, 0, 0), (sx * 0.05, -2.9, 0), 0.012, IRON, segments=5, caps=False)
    hk.box((0, -3.0, 0), (0.26, 0.28, 0.14), OCHRE, bevel=0.02)
    hk.cylinder((0, -3.0, -0.08), (0, -3.0, 0.08), 0.09, IRON, segments=12)
    hk.cylinder((0, -3.14, 0), (0, -3.22, 0), 0.035, IRON, segments=8)
    hk.torus((0, -3.36, 0.0), (0, 0, 1), 0.11, 0.032, IRON, seg_major=16, seg_minor=6)
    hk.box((0.1, -3.26, 0), (0.03, 0.06, 0.03), IRON)       # safety latch
    h = hk.build()
    h.location = blib.u2b((0, -0.44, 0))
    h.parent = t
    col = MB("SM_Prop_Crane_COL")
    for x in (0.0, span):
        col.box((x, top / 2, 0), (0.8, top, 2.0), IRON)
    return [crane, t, h, col.build(weighted=False)]


# ----------------------------------------------------------------------------------------------------------------------
# Furniture & clutter
# ----------------------------------------------------------------------------------------------------------------------

@asset
def SM_Prop_Crate_Wood():
    """Pass D3: a shipping crate built from planks with gaps, framed battens, diagonal braces, steel corners and a
    stencilled label plate."""
    mb = MB("SM_Prop_Crate_Wood")
    w, h, d = 1.0, 0.8, 0.8
    t = 0.022
    mb.box((0, h / 2, 0), (w - 2 * t - 0.01, h - 2 * t - 0.01, d - 2 * t - 0.01), BLACK)     # dark inside showing between planks
    planks = 5
    gap = 0.008
    for face, (axis, sign) in enumerate((("z", 1), ("z", -1), ("x", 1), ("x", -1))):
        span = w if axis == "z" else d
        ph = (h - (planks - 1) * gap) / planks
        for k in range(planks):
            y = ph / 2 + k * (ph + gap)
            if axis == "z":
                mb.box((0, y, sign * (d / 2 - t / 2)), (span - 0.02, ph, t), WOOD, bevel=0.004)
            else:
                mb.box((sign * (w / 2 - t / 2), y, 0), (t, ph, span - 0.02), WOOD, bevel=0.004)
        # battens round the face and a diagonal brace
        if axis == "z":
            zz = sign * (d / 2 + 0.008)
            for y in (0.04, h - 0.04):
                mb.box((0, y, zz), (w, 0.07, 0.018), WOOD, bevel=0.005)
            for x in (-w / 2 + 0.04, w / 2 - 0.04):
                mb.box((x, h / 2, zz), (0.07, h - 0.15, 0.018), WOOD, bevel=0.005)
            mb.box((0, h / 2, zz + sign * 0.01), (w * 1.05, 0.065, 0.018), WOOD, m=trs((0, h / 2, 0), (0, 0, sign * 36)) @ trs((0, -h / 2, 0)))
        else:
            xx = sign * (w / 2 + 0.008)
            for y in (0.04, h - 0.04):
                mb.box((xx, y, 0), (0.018, 0.07, d), WOOD, bevel=0.005)
            for z in (-d / 2 + 0.04, d / 2 - 0.04):
                mb.box((xx, h / 2, z), (0.018, h - 0.15, 0.07), WOOD, bevel=0.005)
    # lid planks
    for k in range(4):
        z = -d / 2 + 0.1 + k * (d - 0.2) / 3
        mb.box((0, h - t / 2, z), (w - 0.02, t, (d - 0.04) / 4 - gap), WOOD, bevel=0.004)
    # steel corner irons
    for sx in (-1, 1):
        for sz in (-1, 1):
            for y in (0.05, h - 0.05):
                mb.box((sx * (w / 2 + 0.012), y, sz * (d / 2 - 0.05)), (0.006, 0.1, 0.1), IRON)
                mb.box((sx * (w / 2 - 0.05), y, sz * (d / 2 + 0.012)), (0.1, 0.1, 0.006), IRON)
    mb.box((0.18, h * 0.58, d / 2 + 0.019), (0.3, 0.13, 0.004), CREAM)   # stencilled label plate
    return [mb.build()]


@asset
def SM_Prop_Crate_Metal():
    """Steel stores crate (1.2 x 0.7 x 0.8 m). Pass E: pressed body on two skids with reinforcing bands top and bottom,
    stamped ribs, corner caps, a lid with a raised panel, four over-centre latches, folding bail handles hanging from
    pivot brackets at the ends, a riveted stencil plate on the front and a hazard strip on the back."""
    mb = MB("SM_Prop_Crate_Metal")
    w, h, d = 1.2, 0.7, 0.8
    for x in (-0.42, 0.42):
        mb.box((x, 0.025, 0), (0.08, 0.05, d - 0.02), IRON, bevel=0.008)
    mb.box((0, 0.325, 0), (w, 0.55, d), GREEN, bevel=0.02)
    for y in (0.085, 0.565):
        mb.box((0, y, 0), (w + 0.012, 0.05, d + 0.012), IRON, bevel=0.006)
    for sz in (-1, 1):
        for x in (-0.36, -0.12, 0.12, 0.36):
            mb.box((x, 0.325, sz * (d / 2 + 0.004)), (0.05, 0.43, 0.012), GREEN, bevel=0.005)
    for sx in (-1, 1):
        for z in (-0.27, 0.27):
            mb.box((sx * (w / 2 + 0.004), 0.325, z), (0.012, 0.43, 0.05), GREEN, bevel=0.005)
        for sz in (-1, 1):
            for y in (0.085, 0.565):
                mb.box((sx * (w / 2 - 0.035), y, sz * (d / 2 - 0.035)), (0.1, 0.075, 0.1), IRON, bevel=0.012)
    # lid with a raised panel
    mb.box((0, 0.6325, 0), (w + 0.01, 0.065, d + 0.01), GREEN, bevel=0.012)
    mb.box((0, 0.675, 0), (0.9, 0.025, 0.54), GREEN, bevel=0.01)
    # over-centre latches front and back: base plate under the band, lever over it, wire loop to a keeper on the lid
    for sz in (-1, 1):
        zf = sz * (d / 2 + 0.006)
        for x in (-0.3, 0.3):
            mb.box((x, 0.49, sz * (d / 2 + 0.004)), (0.07, 0.07, 0.008), IRON, bevel=0.002)
            mb.box((0, 0, 0), (0.034, 0.1, 0.01), IRON, bevel=0.003, m=trs((x, 0.545, zf + sz * 0.005), (sz * -4, 0, 0)))
            mb.box((x, 0.63, sz * (d / 2 + 0.005 + 0.006)), (0.05, 0.03, 0.012), IRON, bevel=0.002)
            mb.tube([(x - 0.012, 0.585, sz * 0.419), (x - 0.012, 0.64, sz * 0.419), (x + 0.012, 0.64, sz * 0.419),
                     (x + 0.012, 0.585, sz * 0.419)], 0.003, IRON, segments=4, bend=0.008)
    # bail handles hanging from pivot brackets on the ends
    for sx in (-1, 1):
        xb = sx * (w / 2 + 0.015)
        for z in (-0.12, 0.12):
            mb.box((xb, 0.45, z), (0.03, 0.045, 0.035), IRON, bevel=0.004)
            mb.cylinder((xb, 0.45, z - 0.025), (xb, 0.45, z + 0.025), 0.006, IRON, segments=6)
        mb.tube([(sx * 0.613, 0.45, -0.12), (sx * 0.613, 0.34, -0.12), (sx * 0.613, 0.34, 0.12), (sx * 0.613, 0.45, 0.12)], 0.012, IRON,
                segments=8, bend=0.04, bend_steps=3)
    # stencil plate (front) and hazard strip (back), both riveted over the ribs
    zp = d / 2 + 0.01
    mb.box((0, 0.33, zp + 0.002), (0.42, 0.17, 0.004), CREAM)
    for (px, py) in ((-0.195, 0.4), (0.195, 0.4), (-0.195, 0.26), (0.195, 0.26)):
        rivet(mb, (px, py, zp + 0.004), (0, 0, 1), r=0.007)
    for row, yy in enumerate((0.36, 0.305)):
        x = -0.15
        for k in range(5 if row == 0 else 4):
            ln = 0.045 if (k + row) % 3 else 0.03
            mb.box((x + ln / 2, yy, zp + 0.0045), (ln, 0.035, 0.001), BLACK)
            x += ln + 0.015
    mb.box((0, 0.33, -(zp + 0.002)), (0.5, 0.09, 0.004), HAZ)
    for px in (-0.235, 0.235):
        rivet(mb, (px, 0.33, -(zp + 0.004)), (0, 0, -1), r=0.007)
    return [mb.build()]


@asset
def SM_Prop_Barrel():
    """Pass D3: a 55-gallon steel drum: rolled chimes top and bottom, two rolling hoops, a dished lid with two bungs."""
    mb = MB("SM_Prop_Barrel")
    r = 0.29
    prof = [(0, 0.012), (r - 0.012, 0.012), (r - 0.006, 0.0), (r + 0.004, 0.008), (r + 0.006, 0.03), (r, 0.045),
            (r, 0.29), (r + 0.016, 0.3), (r + 0.016, 0.31), (r, 0.32), (r, 0.58), (r + 0.016, 0.59), (r + 0.016, 0.6), (r, 0.61),
            (r, 0.835), (r + 0.006, 0.85), (r + 0.004, 0.872), (r - 0.006, 0.88), (r - 0.012, 0.868), (r - 0.04, 0.862), (0, 0.858)]
    mb.lathe(prof, OCHRE, segments=36)
    for (x, z, rr) in ((0.15, 0.05, 0.035), (-0.12, -0.08, 0.02)):
        mb.cylinder((x, 0.86, z), (x, 0.882, z), rr, IRON, segments=10)
        mb.cylinder((x, 0.882, z), (x, 0.892, z), rr * 0.6, IRON, segments=6)
    return [mb.build()]


@asset
def SM_Prop_GasTank():
    """Gas cylinder on a two-wheel bottle trolley (base centre at the origin, handle toward -Z). Pass E: footed cylinder
    with shoulder and neck ring, brass valve with a capped outlet, relief plug and red handwheel; trolley frame with a
    rubber grip, two cradle straps and a retaining chain hugging the cylinder, toe plate and rubber-tyred wheels standing
    on the floor."""
    mb = MB("SM_Prop_GasTank")
    r = 0.16
    mb.box((0, 0.006, 0.0), (0.36, 0.012, 0.38), IRON, bevel=0.003)
    mb.box((0, 0.02, 0.187), (0.36, 0.04, 0.006), IRON, bevel=0.002)
    mb.lathe([(0, 0.012), (0.13, 0.012), (0.155, 0.03), (r, 0.06), (r, 1.14), (0.152, 1.2), (0.125, 1.25), (0.085, 1.285), (0.055, 1.3),
              (0, 1.302)], GREEN, segments=20)
    mb.ring((0, 0.042, 0), (0, 1, 0), r + 0.007, r - 0.004, 0.06, IRON, segments=16)
    vy = 0.09                        # valve stack sits on the neck, 1.3 m up
    mb.lathe([(0, 1.205 + vy), (0.062, 1.205 + vy), (0.064, 1.215 + vy), (0.064, 1.235 + vy), (0.05, 1.245 + vy), (0, 1.245 + vy)], IRON, segments=12)
    mb.cylinder((0, 1.24 + vy, 0), (0, 1.33 + vy, 0), 0.026, BRASS, segments=10)
    mb.cylinder((0.02, 1.29 + vy, 0), (0.07, 1.29 + vy, 0), 0.012, BRASS, segments=8)
    mb.cylinder((0.068, 1.29 + vy, 0), (0.086, 1.29 + vy, 0), 0.018, BRASS, segments=6)
    mb.cylinder((-0.02, 1.275 + vy, 0), (-0.045, 1.275 + vy, 0), 0.012, BRASS, segments=6)
    mb.cylinder((0, 1.33 + vy, 0), (0, 1.365 + vy, 0), 0.008, BRASS, segments=6)
    mb.cylinder((0, 1.35 + vy, 0), (0, 1.372 + vy, 0), 0.016, BRASS, segments=8)
    for k in range(3):
        a = k * 2 * math.pi / 3
        mb.cylinder((0, 1.362 + vy, 0), (0.046 * math.cos(a), 1.362 + vy, 0.046 * math.sin(a)), 0.005, RED, segments=4)
    mb.torus((0, 1.362 + vy, 0), (0, 1, 0), 0.046, 0.008, RED, seg_major=16, seg_minor=5)
    # trolley frame: one bent tube from toe plate to toe plate with the handle across the top
    fz = -0.175
    mb.tube([(-0.17, 0.012, fz), (-0.17, 1.17, fz), (-0.17, 1.24, -0.225), (0.17, 1.24, -0.225), (0.17, 1.17, fz), (0.17, 0.012, fz)], 0.014, IRON,
            segments=6, bend=0.05, bend_steps=3)
    mb.cylinder((-0.11, 1.24, -0.225), (0.11, 1.24, -0.225), 0.021, RUB, segments=10)
    for y in (0.35, 0.85):
        mb.tube([(-0.17, y, fz), (-0.122, y, -0.124), (0.0, y, -0.172), (0.122, y, -0.124), (0.17, y, fz)], 0.01, IRON, segments=5, bend=0.05,
                bend_steps=2)
    ca = [(-0.17, 1.02, fz + 0.012)]
    for k in range(13):
        a = math.radians(205 - k * 230 / 12)
        ca.append((0.171 * math.cos(a), 1.02, 0.171 * math.sin(a)))
    ca.append((0.17, 1.02, fz + 0.012))
    chain(mb, ca, link=0.05, wire=0.0045, res=(6, 3))
    # axle brackets, axle and wheels on the floor
    wy, wz = 0.104, -0.15
    for sx in (-1, 1):
        mb.box((sx * 0.17, 0.11, -0.16), (0.012, 0.09, 0.07), IRON, bevel=0.003)
        xw = sx * 0.215
        fr = blib._frame((xw, wy, wz), (1, 0, 0))
        mb.lathe([(0.06, -0.022), (0.085, -0.025), (0.1, -0.02), (0.105, -0.008), (0.105, 0.008), (0.1, 0.02), (0.085, 0.025), (0.06, 0.022)], RUB,
                 segments=14, m=fr)
        mb.lathe([(0, -0.024), (0.062, -0.024), (0.062, 0.024), (0, 0.024)], IRON, segments=12, m=fr)
        mb.cylinder((xw + sx * 0.024, wy, wz), (xw + sx * 0.032, wy, wz), 0.016, IRON, segments=6)
    mb.cylinder((-0.24, wy, wz), (0.24, wy, wz), 0.011, IRON, segments=8)
    return [mb.build()]


LOCKER_W, LOCKER_H, LOCKER_D = 0.62, 1.95, 0.5
HINGE_X, HINGE_Z = -0.295, 0.245             # door hinge line (world) of both lockers


def _locker_shell(mb, open_front=False):
    """Plinth, carcass (a closed box, or five panels and a front frame when open_front), cornice and side rivets."""
    w = LOCKER_W
    mb.box((0, 0.04, -0.01), (w - 0.04, 0.08, LOCKER_D - 0.06), BLACK, bevel=0.006)
    if not open_front:
        mb.box((0, 1.0, -0.0075), (w, 1.84, LOCKER_D - 0.015), GREEN, bevel=0.01)
    else:
        t = 0.012
        mb.box((0, 1.0, -0.25 + t / 2), (w, 1.84, t), GREEN)
        for sx in (-1, 1):
            mb.box((sx * (w / 2 - t / 2), 1.0, -0.0075), (t, 1.84, LOCKER_D - 0.015), GREEN)
        mb.box((0, 1.92 - t / 2, -0.0075), (w - 2 * t, t, LOCKER_D - 0.015), GREEN)
        mb.box((0, 0.08 + t / 2, -0.0075), (w - 2 * t, t, LOCKER_D - 0.015), GREEN)
        for sx in (-1, 1):
            mb.box((sx * (w / 2 - 0.0125), 1.0, 0.229), (0.025, 1.84, 0.012), GREEN)
        for y in (0.095, 1.905):
            mb.box((0, y, 0.229), (w - 0.05, 0.03, 0.012), GREEN)
    mb.box((0, 1.935, 0.0), (w + 0.01, 0.03, LOCKER_D + 0.01), GREEN, bevel=0.006)
    for sx in (-1, 1):
        for z in (-0.2, 0.18):
            rivet_row(mb, (sx * w / 2, 0.16, z), (sx * w / 2, 1.86, z), (sx, 0, 0), 9, r=0.006)
    for y in (0.35, 1.0, 1.65):           # frame-side hinge leaves
        mb.box((-w / 2 + 0.012, y, 0.2365), (0.024, 0.07, 0.003), IRON)


def _locker_door(mb, m, forced=False):
    """Door leaf in its hinge frame (hinge line at the origin, leaf along +X, outer face toward +Z): pressed louvres,
    lift handle, barrel hinges, name card and number plate; forced=True adds the pry damage and claw gouges."""
    wd, zo = 0.57, 0.01
    if not forced:
        mb.box((0.01 + wd / 2, 1.0, 0.0), (wd, 1.78, 0.02), GREEN, bevel=0.006, m=m)
    else:
        for (y0, y1, x1) in ((0.11, 0.89, 0.58), (0.89, 1.11, 0.51), (1.11, 1.89, 0.58)):
            mb.box(((0.01 + x1) / 2, (y0 + y1) / 2, 0.0), (x1 - 0.01, y1 - y0, 0.02), GREEN, m=m)
    for y0 in (0.25, 1.58):
        for k in range(7):
            y = y0 + k * 0.026
            mb.poly([(0.16, y - 0.012, zo + 0.0006), (0.44, y - 0.012, zo + 0.0006), (0.44, y - 0.004, zo + 0.0006), (0.16, y - 0.004, zo + 0.0006)],
                    BLACK, normal_u=(0, 0, 1), m=m)
            prism_zy(mb, [(zo, y + 0.006), (zo, y - 0.004), (zo + 0.009, y - 0.004)], 0.15, 0.45, GREEN, m=m)
    for y in (0.35, 1.0, 1.65):
        mb.cylinder((0, y - 0.04, 0), (0, y + 0.04, 0), 0.008, IRON, segments=8, m=m)
        mb.box((0.02, y, zo + 0.0015), (0.04, 0.07, 0.003), IRON, m=m)
    mb.box((0.51, 1.02, zo + 0.002), (0.035, 0.13, 0.004), BRASS, m=m, bevel=0.0015)
    mb.cylinder((0.51, 1.04, zo), (0.51, 1.04, zo + 0.02), 0.009, IRON, segments=8, m=m)
    lever = trs((0, 0, 0), (0, 0, 25)) if forced else blib.IDENTITY
    mb.box((0, -0.04, 0), (0.022, 0.085, 0.012), IRON, m=m @ trs((0.51, 1.04, zo + 0.016)) @ lever, bevel=0.003)
    mb.box((0.295, 1.42, zo + 0.0015), (0.13, 0.065, 0.003), BRASS, m=m)
    mb.box((0.295, 1.42, zo + 0.0035), (0.112, 0.048, 0.002), CREAM, m=m)
    mb.box((0.295, 1.425, zo + 0.0048), (0.07, 0.006, 0.0006), BLACK, m=m)
    mb.box((0.295, 1.5, zo + 0.0015), (0.05, 0.026, 0.003), BRASS, m=m)
    for dx in (-0.008, 0.008):
        mb.box((0.295 + dx, 1.5, zo + 0.0033), (0.006, 0.014, 0.0006), BLACK, m=m)
    if not forced:
        mb.box((0.51, 1.13, zo + 0.007), (0.012, 0.03, 0.014), IRON, m=m)
        mb.torus((0.51, 1.112, zo + 0.016), (1, 0, 0), 0.013, 0.003, IRON, seg_major=10, seg_minor=4, m=m)
        mb.box((0.51, 1.085, zo + 0.016), (0.035, 0.04, 0.016), BRASS, bevel=0.004, m=m)
        return
    # pried lock edge: the corner torn and bent outward, gashes on the outer face, claw gouges on the inner face
    mb.box((0, 0, 0), (0.062, 0.22, 0.02), GREEN, bevel=0.003, m=m @ trs((0.51, 1.0, 0.0), (0, -20, 0)) @ trs((0.031, 0, 0)))
    for k, (y, ln) in enumerate(((1.08, 0.09), (0.93, 0.07))):
        mb.box((0.53, y, zo + 0.0006), (ln, 0.006, 0.0012), BLACK, m=m)
    for k in range(4):
        mb.box((0, 0, 0), (0.012, 0.42, 0.0012), BLACK, m=m @ trs((0.2 + k * 0.05, 1.25 - k * 0.03, -zo - 0.0006), (0, 0, 14)))
    mb.box((0.51, 1.13, zo + 0.007), (0.012, 0.03, 0.014), IRON, m=m @ trs((0.51, 1.13, zo), (35, 0, 0)) @ trs((-0.51, -1.13, -zo)))


@asset
def SM_Prop_Locker():
    """Steel crew locker (0.62 x 0.5 m, 1.95 m), door on +Z. Pass E: carcass on a recessed plinth with a cornice and
    riveted seams, inset door with pressed louvres top and bottom, three barrel hinges, a lift handle with a padlock on
    its hasp, a brass name-card holder and number plate."""
    mb = MB("SM_Prop_Locker")
    _locker_shell(mb)
    _locker_door(mb, trs((HINGE_X, 0, HINGE_Z)))
    return [mb.build()]


@asset
def SM_Prop_Locker_Forced():
    """Storytelling variant: forced open from the inside. Pass E: open carcass with a shelf, a hook rail with a satchel
    and a torn strap, boots on the floor; the door wrenched open and sagging on its hinges, its lock edge torn and
    bent out, claw gouges on its inner face, pry marks and a bent strike plate on the frame, the padlock lying cut on
    the deck."""
    mb = MB("SM_Prop_Locker_Forced")
    _locker_shell(mb, open_front=True)
    # hanging from the bottom hinge: the leaf sags about it, tearing the upper hinges from the frame
    _locker_door(mb, trs((HINGE_X, 0, HINGE_Z), (0, -120, 0)) @ trs((0, 0.35, 0), (0, 0, -0.8)) @ trs((0, -0.35, 0)), forced=True)
    # pry marks on the frame's lock stile and a bent strike plate
    for (y, ln) in ((1.06, 0.07), (0.96, 0.05), (1.12, 0.04)):
        mb.box((0.298, y, 0.2352), (0.01, ln, 0.0012), BLACK)
    mb.box((0, 0, 0), (0.014, 0.08, 0.004), IRON, m=trs((0.3, 1.02, 0.236), (0, -35, 0)) @ trs((0, 0, 0.002)))
    # interior: shelf, hook rail, satchel and torn strap, a tin, boots
    mb.box((0, 1.6, -0.009), (0.596, 0.012, 0.458), GREEN)
    tin(mb, (0.15, 1.606, -0.1), 0.06, 0.1, RED)
    mb.box((0, 1.5, -0.228), (0.5, 0.02, 0.02), IRON, bevel=0.003)
    for x in (-0.12, 0.12):
        mb.tube([(x, 1.5, -0.226), (x, 1.5, -0.17), (x, 1.53, -0.155)], 0.005, IRON, segments=5, bend=0.015)
    mb.tube([(-0.12, 1.497, -0.17), (-0.12, 1.43, -0.16), (-0.12, 1.42, -0.15)], 0.006, LEATHER, segments=5)
    mb.box((-0.12, 1.28, -0.15), (0.2, 0.3, 0.1), LEATHER, bevel=0.03)
    mb.box((0, 0, 0), (0.035, 0.4, 0.004), LEATHER, m=trs((0.12, 1.497, -0.17), (8, 0, -5)) @ trs((0, -0.2, 0)))
    for (bx, bz, lying) in ((-0.15, -0.05, False), (0.12, 0.02, True)):
        bm = trs((bx, 0.092, bz), (0, 15 if not lying else -60, 0)) @ (trs((0, 0.045, 0), (0, 0, 90)) if lying else blib.IDENTITY)
        mb.box((0, 0.006, 0.05), (0.095, 0.012, 0.27), BLACK, m=bm)
        mb.box((0, 0.045, 0.06), (0.09, 0.065, 0.24), LEATHER, m=bm, bevel=0.02)
        mb.box((0, 0.17, -0.03), (0.088, 0.2, 0.11), LEATHER, m=bm, bevel=0.015)
    # the padlock, its shackle cut, on the deck in front
    mb.box((0.1, 0.008, 0.45), (0.04, 0.016, 0.035), BRASS, bevel=0.004)
    mb.tube([(0.088, 0.004, 0.432), (0.08, 0.004, 0.405), (0.1, 0.004, 0.39), (0.115, 0.004, 0.4)], 0.003, IRON, segments=4, bend=0.01)
    return [mb.build()]


def _carton(mb, c, size, yaw=0.0, open_=False, mat=LEATHER):
    """Cardboard carton standing on c (base centre): taped seam and a label; open_=True leaves the top open with flaps
    folded out and packing inside."""
    w, h, d = size
    m = trs(c, (0, yaw, 0))
    t = 0.006
    if not open_:
        mb.box((0, h / 2, 0), (w, h, d), mat, m=m, bevel=0.004)
        mb.box((0, h + 0.001, 0), (0.05, 0.002, d + 0.002), CREAM, m=m)
        mb.box((0, h - 0.04, d / 2 + 0.001), (0.05, 0.08, 0.002), CREAM, m=m)
    else:
        mb.box((0, t / 2, 0), (w, t, d), mat, m=m)
        for sx in (-1, 1):
            mb.box((sx * (w / 2 - t / 2), h / 2, 0), (t, h, d), mat, m=m)
        for sz in (-1, 1):
            mb.box((0, h / 2, sz * (d / 2 - t / 2)), (w - 2 * t, h, t), mat, m=m)
            fm = m @ trs((0, h, sz * d / 2), (-sz * 70, 0, 0))
            mb.box((0, 0, sz * d * 0.2), (w - 0.01, 0.004, d * 0.4), mat, m=fm)
        mb.box((0, h * 0.7, 0), (w - 2 * t, 0.012, d - 2 * t), CREAM, m=m)
        for k in range(3):
            mb.cylinder((-w / 4 + k * w / 4, h * 0.7 + 0.006, -d / 4), (-w / 4 + k * w / 4, h * 0.7 + 0.006 + 0.09, -d / 4), 0.035, (RED, GREEN, CREAM)[k],
                        segments=10, m=m)
    mb.box((w * 0.18, h * 0.55, d / 2 + 0.0015), (w * 0.4, h * 0.25, 0.003), CREAM, m=m)


@asset
def SM_Prop_Shelf():
    """Steel stores rack (1.2 x 0.45 m, 1.8 m), the wall at -Z. Pass E: slotted-angle uprights on foot plates, folded
    trays bolted at four levels with label holders, X-braced back and sides; the stock sits exactly on the tray tops:
    a gas bottle, folded tarpaulin and a crate of fittings; cartons (one open), a coil of rope; paint tins, a brass gear,
    a flanged pipe elbow and a valve; a flat carton and a coil of cable on top."""
    mb = MB("SM_Prop_Shelf")
    w, h, d = 1.2, 1.8, 0.45
    X, Z = w / 2 + 0.02, d / 2 + 0.02          # outer corner of each upright
    levels = (0.115, 0.665, 1.215, 1.765)        # tray tops
    rng = random.Random(4)
    # --- slotted-angle uprights with slot rows, foot plates, X bracing
    for sx in (-1, 1):
        for sz in (-1, 1):
            cx_, cz_ = sx * X, sz * Z
            L_ = [(cx_, cz_), (cx_ - sx * 0.04, cz_), (cx_ - sx * 0.04, cz_ - sz * 0.004), (cx_ - sx * 0.004, cz_ - sz * 0.004),
                  (cx_ - sx * 0.004, cz_ - sz * 0.04), (cx_, cz_ - sz * 0.04)]
            prism_xz(mb, L_, 0.006, h, IRON)
            mb.box((sx * (X - 0.035), 0.003, sz * (Z - 0.035)), (0.07, 0.006, 0.07), IRON)
            for k in range(23):      # punched slots (flat dark quads 1 mm proud of the angle faces)
                y = 0.06 + k * 0.075
                xs, zs_ = cx_ - sx * 0.022, cz_ + sz * 0.001
                mb.poly([(xs - 0.004, y - 0.011, zs_), (xs + 0.004, y - 0.011, zs_), (xs + 0.004, y + 0.011, zs_), (xs - 0.004, y + 0.011, zs_)],
                        BLACK, normal_u=(0, 0, sz))
                xs, zs_ = cx_ + sx * 0.001, cz_ - sz * 0.022
                mb.poly([(xs, y + 0.0265, zs_ - 0.004), (xs, y + 0.0265, zs_ + 0.004), (xs, y + 0.0485, zs_ + 0.004), (xs, y + 0.0485, zs_ - 0.004)],
                        BLACK, normal_u=(sx, 0, 0))
    for (y0, y1) in ((levels[0], levels[1] - 0.03), (levels[1], levels[2] - 0.03)):
        for (a, b) in (((-X + 0.02, y0), (X - 0.02, y1)), ((X - 0.02, y0), (-X + 0.02, y1))):
            bar(mb, (a[0], a[1], -Z - 0.0015), (b[0], b[1], -Z - 0.0015), 0.025, 0.003, IRON, up=(0, 0, 1))
        for sx in (-1, 1):
            for (za, zb) in ((-Z + 0.02, Z - 0.02), (Z - 0.02, -Z + 0.02)):
                bar(mb, (sx * (X + 0.0015), y0, za), (sx * (X + 0.0015), y1, zb), 0.025, 0.003, IRON, up=(1, 0, 0))
    # --- trays with bolts and label holders
    for k, y in enumerate(levels):
        mb.box((0, y - 0.015, 0), (2 * X - 0.008, 0.03, 2 * Z - 0.008), IRON, bevel=0.004)
        for sx in (-1, 1):
            for sz in (-1, 1):
                mb.cylinder((sx * X, y - 0.015, sz * (Z - 0.022)), (sx * (X + 0.006), y - 0.015, sz * (Z - 0.022)), 0.007, IRON, segments=6)
                mb.cylinder((sx * (X - 0.022), y - 0.015, sz * Z), (sx * (X - 0.022), y - 0.015, sz * (Z + 0.006)), 0.007, IRON, segments=6)
        if k < 3:
            for x in (-0.3, 0.32):
                mb.box((x, y - 0.015, Z - 0.004 + 0.0015), (0.09, 0.024, 0.003), BRASS)
                mb.box((x, y - 0.015, Z - 0.004 + 0.0035), (0.078, 0.016, 0.002), CREAM)
    # --- level 0: gas bottle, folded tarpaulin, crate of fittings
    y = levels[0]
    mb.lathe([(0, 0.0), (0.08, 0.0), (0.09, 0.012), (0.09, 0.36), (0.07, 0.4), (0.035, 0.425), (0.025, 0.43), (0, 0.43)], RED, segments=16,
             m=trs((0.44, y, 0.0)))
    mb.cylinder((0.44, y + 0.425, 0.0), (0.44, y + 0.47, 0.0), 0.02, BRASS, segments=8)
    mb.cylinder((0.44, y + 0.455, 0.0), (0.475, y + 0.455, 0.0), 0.009, BRASS, segments=6)
    mb.cylinder((0.44, y + 0.47, 0.0), (0.44, y + 0.485, 0.0), 0.005, BRASS, segments=6)
    mb.torus((0.44, y + 0.485, 0.0), (0, 1, 0), 0.026, 0.004, BLACK, seg_major=12, seg_minor=4)
    for k in range(2):
        mb.cylinder((0.44, y + 0.485, 0.0), (0.44 + 0.026 * math.cos(k * math.pi), y + 0.485, 0.026 * math.sin(k * math.pi)), 0.003, BLACK, segments=4)
    yy = y
    for k in range(3):
        mb.box((0, 0.0225, 0), (0.42 - 0.02 * k, 0.045, 0.32 - 0.015 * k), GREEN, bevel=0.018,
               m=trs((-0.04 + 0.012 * k, yy, 0.01 * k), (0, (-3, 4, -2)[k], 0)))
        yy += 0.045
    cx_, cz_ = -0.43, 0.0
    for (dx, dz, w_, d_) in ((-0.14, 0, 0.012, 0.34), (0.14, 0, 0.012, 0.34), (0, -0.164, 0.268, 0.012), (0, 0.164, 0.268, 0.012)):
        mb.box((cx_ + dx, y + 0.09, cz_ + dz), (w_, 0.18, d_), WOOD)
    mb.box((cx_, y + 0.006, cz_), (0.29, 0.012, 0.34), WOOD)
    mb.box((cx_, y + 0.125, cz_), (0.268, 0.03, 0.316), IRON)
    for k in range(6):
        px_, pz_ = cx_ + rng.uniform(-0.08, 0.08), cz_ + rng.uniform(-0.1, 0.1)
        if k % 2:
            mb.tube([(px_ - 0.05, y + 0.155, pz_), (px_, y + 0.155, pz_), (px_, y + 0.155, pz_ + 0.05)], 0.018, IRON, segments=8, bend=0.02)
        else:
            nut(mb, (px_, y + 0.14, pz_), (0, 1, 0), r=0.022, washer=False)
    # --- level 1: cartons (one open), coil of rope
    y = levels[1]
    _carton(mb, (-0.41, y, -0.01), (0.3, 0.24, 0.34), yaw=2)
    _carton(mb, (-0.41, y + 0.24, -0.02), (0.26, 0.16, 0.28), yaw=-7)
    _carton(mb, (-0.07, y, 0.0), (0.26, 0.2, 0.3), yaw=4, open_=True)
    pts = []
    rr, rope = 0.15, 0.018
    for i in range(49):
        t = 2 * math.pi * i / 16
        pts.append((0.36 + rr * math.cos(t), y + rope * 0.92 + (i / 16) * rope * 1.8, rr * math.sin(t)))
    pts += [(0.36 + rr + 0.02, y + rope * 0.92 + 3 * rope * 1.8 - 0.01, 0.06), (0.36 + rr + 0.06, y + rope * 0.92, 0.14)]
    mb.tube(pts, rope, LEATHER, segments=6)
    # --- level 2: paint tins, brass gear, flanged elbow, valve
    y = levels[2]
    for (x, z, r, hh, mat_) in ((-0.5, -0.1, 0.075, 0.14, RED), (-0.33, -0.1, 0.075, 0.14, GREEN), (-0.16, -0.1, 0.07, 0.12, CREAM),
                                (-0.45, 0.1, 0.065, 0.1, OCHRE), (-0.28, 0.1, 0.065, 0.1, BLACK)):
        tin(mb, (x, y, z), r, hh, mat_)
    tin(mb, (-0.5, y + 0.14 - 0.002, -0.1), 0.06, 0.09, GREEN)
    mb.prism(gear_outline(0.1, 0.085, 16), 0.025, BRASS, m=trs((0.12, y, 0.07), (-90, 0, 0)))
    mb.cylinder((0.12, y + 0.025, 0.07), (0.12, y + 0.045, 0.07), 0.032, BRASS, segments=10)
    ey = y + 0.05
    mb.tube([(0.36, ey, -0.17), (0.36, ey, -0.02), (0.52, ey, -0.02)], 0.03, IRON, segments=10, bend=0.07, bend_steps=4)
    mb.cylinder((0.36, ey, -0.175), (0.36, ey, -0.161), 0.05, IRON, segments=10)
    mb.cylinder((0.525, ey, -0.02), (0.511, ey, -0.02), 0.05, IRON, segments=10)
    vx, vz = 0.45, 0.13
    mb.lathe([(0, 0.0), (0.05, 0.0), (0.05, 0.02), (0.035, 0.03), (0.035, 0.1), (0.015, 0.11), (0.015, 0.16), (0, 0.16)], IRON, segments=10,
             m=trs((vx, y, vz)))
    mb.torus((vx, y + 0.165, vz), (0, 1, 0), 0.05, 0.007, RED, seg_major=14, seg_minor=4)
    for k in range(3):
        a = 2 * math.pi * k / 3
        mb.cylinder((vx, y + 0.165, vz), (vx + 0.05 * math.cos(a), y + 0.165, vz + 0.05 * math.sin(a)), 0.004, RED, segments=4)
    # --- top: a flat carton and a coil of cable
    y = levels[3]
    _carton(mb, (-0.28, y, 0.0), (0.42, 0.07, 0.3), yaw=3)
    for k in range(2):
        mb.torus((0.3, y + 0.015 * 0.924 + k * 0.028, 0.0), (0, 1, 0), 0.12 - 0.01 * k, 0.015, RUB, seg_major=18, seg_minor=8)
    return [mb.build()]


@asset
def SM_Prop_Chair():
    """Mess chair (seat top at 0.49 m, back toward -Z). Pass E: enamelled bent-tube frame on rubber feet with stretchers,
    a worn wooden seat on the side rails, two back slats screwed to the raked back posts."""
    mb = MB("SM_Prop_Chair")
    tr = 0.013
    for sx in (-1, 1):
        x = sx * 0.2
        mb.tube([(x, 0.024, 0.2), (x, 0.455, 0.2), (x, 0.455, -0.2)], tr, GREEN, segments=8, bend=0.04, bend_steps=3)
        mb.tube([(x, 0.024, -0.214), (x, 0.455, -0.2), (x, 0.935, -0.245)], tr, GREEN, segments=8, bend=0.06, bend_steps=3)
        for z in (0.2, -0.214):
            mb.cylinder((x, 0.0, z), (x, 0.03, z), 0.0165, RUB, segments=8)
        mb.cylinder((x, 0.2, 0.2), (x, 0.2, -0.207), 0.008, GREEN, segments=6)
    for z in (0.2, -0.2095):
        mb.cylinder((-0.2, 0.15, z), (0.2, 0.15, z), 0.008, GREEN, segments=6)
    mb.box((0, 0.477, 0.014), (0.44, 0.03, 0.4), WOOD, bevel=0.01)
    rake = math.degrees(math.atan2(0.045, 0.48))
    for y in (0.72, 0.86):
        zc = -0.2 - (y - 0.455) * 0.045 / 0.48 + tr + 0.008
        sm = trs((0, y, zc), (-rake, 0, 0))
        mb.box((0, 0, 0), (0.43, 0.08, 0.016), WOOD, bevel=0.006, m=sm)
        for sx in (-1, 1):
            for dy in (-0.022, 0.022):
                mb.cylinder((sx * 0.2, dy, 0.008), (sx * 0.2, dy, 0.011), 0.005, BRASS, segments=6, m=sm)
    return [mb.build()]


@asset
def SM_Prop_Table():
    """Mess table (1.8 x 0.8 m). The top surface at 0.765 m stays its highest point: the scene drops mugs onto its
    bounds. Pass E: worn planks inside a flush steel edge band, angle-iron aprons, square-tube legs on bolted deck
    flanges, end and centre stretchers."""
    mb = MB("SM_Prop_Table")
    for k in range(4):
        mb.box((0, 0.745, -0.395 + 0.1975 * (k + 0.5)), (1.79, 0.04, 0.1975), WOOD, bevel=0.005)
    for sz in (-1, 1):
        mb.box((0, 0.7425, sz * 0.3975), (1.8, 0.045, 0.005), IRON)
    for sx in (-1, 1):
        mb.box((sx * 0.8975, 0.7425, 0), (0.005, 0.045, 0.79), IRON)
    for sz in (-1, 1):
        mb.box((0, 0.695, sz * 0.3475), (1.67, 0.06, 0.005), IRON)
        mb.box((0, 0.7225, sz * 0.33), (1.67, 0.005, 0.04), IRON)
    for sx in (-1, 1):
        mb.box((sx * 0.8375, 0.695, 0), (0.005, 0.06, 0.7), IRON)
        for sz in (-1, 1):
            x, z = sx * 0.81, sz * 0.32
            mb.box((x, 0.3685, z), (0.05, 0.713, 0.05), IRON, bevel=0.006)
            mb.cylinder((x, 0.0, z), (x, 0.012, z), 0.05, IRON, segments=12)
            for k in range(4):
                a = math.pi / 4 + k * math.pi / 2
                mb.cylinder((x + 0.036 * math.cos(a), 0.012, z + 0.036 * math.sin(a)), (x + 0.036 * math.cos(a), 0.02, z + 0.036 * math.sin(a)), 0.007,
                            IRON, segments=6)
        mb.box((sx * 0.81, 0.13, 0), (0.03, 0.03, 0.59), IRON, bevel=0.004)
    mb.box((0, 0.13, 0), (1.59, 0.03, 0.03), IRON, bevel=0.004)
    return [mb.build()]


@asset
def SM_Prop_Mug():
    """Enamel mug: cream body with a black rolled rim and base ring, coffee inside, a loop handle fused at both ends."""
    mb = MB("SM_Prop_Mug")
    prof = [(0, 0.0), (0.037, 0.0), (0.0395, 0.003), (0.0405, 0.01), (0.0415, 0.084), (0.0425, 0.087), (0.042, 0.0905), (0.039, 0.091),
            (0.038, 0.088), (0.0375, 0.06), (0, 0.06)]
    mb.lathe(prof, CREAM, segments=20, mats=[BLACK, BLACK, CREAM, CREAM, BLACK, BLACK, BLACK, BLACK, CREAM, BLACK])
    mb.tube([(0.037, 0.073, 0), (0.06, 0.075, 0), (0.07, 0.055, 0), (0.06, 0.029, 0), (0.037, 0.027, 0)], 0.0055, CREAM, segments=6,
            bend=0.012, bend_steps=3)
    return [mb.build()]


@asset
def SM_Prop_Bunk():
    """Two-tier steel bunk (2.0 x 0.8 m, 1.8 m), heads at +X. Pass E: tube posts with caps and rubber feet, angle-iron
    rails, strap springs, mattresses, wool blankets draped over the sides with a turned-down sheet, pillows, an end
    ladder at the foot, a brass guard rail on the top bunk and a footlocker underneath."""
    mb = MB("SM_Prop_Bunk")
    for sx in (-1, 1):
        for sz in (-1, 1):
            x, z = sx * 1.0, sz * 0.4
            mb.cylinder((x, 0, z), (x, 0.012, z), 0.03, RUB, segments=8)
            mb.box((x, 0.906, z), (0.05, 1.788, 0.05), IRON, bevel=0.006)
            mb.lathe([(0, 1.8), (0.03, 1.8), (0.03, 1.806), (0.022, 1.813), (0, 1.815)], IRON, segments=8, m=trs((x, 0, z)))
    for (yt, blanket) in ((0.35, GREEN), (1.30, RED)):
        for sz in (-1, 1):
            mb.box((0, yt - 0.03, sz * 0.3775), (2.0, 0.06, 0.005), IRON)
            mb.box((0, yt - 0.0025, sz * 0.356), (1.95, 0.005, 0.042), IRON)
        for sx in (-1, 1):
            mb.box((sx * 0.9775, yt - 0.03, 0), (0.005, 0.06, 0.8), IRON)
        for k in range(9):
            mb.box((-0.88 + k * 0.22, yt + 0.002, 0), (0.035, 0.004, 0.716), IRON)
        mb.box((0, yt + 0.064, 0), (1.9, 0.12, 0.72), LEATHER, bevel=0.035)
        bx0, bx1, top = -0.956, 0.35, yt + 0.124
        mb.box(((bx0 + bx1) / 2, top + 0.01, 0), (bx1 - bx0, 0.02, 0.752), blanket, bevel=0.008)
        for sz in (-1, 1):
            mb.box(((bx0 + bx1) / 2, top - 0.04, sz * 0.366), (bx1 - bx0, 0.1, 0.012), blanket, bevel=0.004)
        mb.box((bx0 + 0.006, top - 0.04, 0), (0.012, 0.1, 0.75), blanket, bevel=0.004)
        mb.box((bx1 - 0.07, top + 0.026, 0), (0.15, 0.012, 0.745), CREAM, bevel=0.004)
        mb.box((0.73, top + 0.055, 0), (0.34, 0.11, 0.55), CREAM, bevel=0.045)
    for y in (0.62, 0.86, 1.1):
        mb.cylinder((-1.0, y, -0.38), (-1.0, y, 0.38), 0.012, IRON, segments=8)
    mb.tube([(0.99, 1.56, 0.39), (-0.35, 1.56, 0.39), (-0.35, 1.29, 0.39)], 0.014, BRASS, segments=8, bend=0.05, bend_steps=3)
    mb.box((0.25, 0.125, -0.05), (0.62, 0.25, 0.38), GREEN, bevel=0.012)
    mb.box((0.25, 0.225, -0.05), (0.625, 0.012, 0.385), IRON)
    handle_u(mb, (0.56, 0.17, -0.09), (0.56, 0.17, -0.01), (1, 0, 0), 0.025, 0.006, IRON)
    mb.box((0.25, 0.2, 0.14 + 0.003), (0.05, 0.06, 0.006), BRASS)
    return [mb.build()]


@asset
def SM_Prop_Toolbox():
    """Steel tool box (0.5 x 0.25 m); its base is flat on y = 0 so the scene can drop it onto the workbench. Pass E:
    body on rubber strips with a rolled bead, hinged lid with a raised ridge, piano hinge, two draw latches and a hasp,
    a folding carry handle on pivot lugs with a rubber grip."""
    mb = MB("SM_Prop_Toolbox")
    for x in (-0.19, 0.19):
        mb.box((x, 0.003, 0), (0.03, 0.006, 0.22), RUB)
    mb.box((0, 0.086, 0), (0.48, 0.16, 0.23), RED, bevel=0.008)
    mb.box((0, 0.163, 0), (0.488, 0.012, 0.238), RED, bevel=0.004)
    mb.box((0, 0.191, 0), (0.49, 0.044, 0.24), RED, bevel=0.008)
    mb.box((0, 0.2255, 0), (0.4, 0.025, 0.15), RED, bevel=0.008)
    mb.cylinder((-0.22, 0.169, -0.121), (0.22, 0.169, -0.121), 0.005, IRON, segments=6)
    for x in (-0.16, 0.16):
        mb.box((x, 0.13, 0.1165), (0.04, 0.05, 0.003), IRON, bevel=0.001)
        mb.box((0, 0, 0), (0.028, 0.055, 0.006), IRON, bevel=0.002, m=trs((x, 0.162, 0.121), (-6, 0, 0)))
        mb.box((x, 0.196, 0.1215), (0.034, 0.018, 0.003), IRON)
    mb.box((0, 0.17, 0.117), (0.03, 0.06, 0.004), BRASS)
    mb.torus((0, 0.152, 0.121), (0, 0, 1), 0.008, 0.0025, BRASS, seg_major=8, seg_minor=4)
    for x in (-0.13, 0.13):
        mb.box((x, 0.248, 0), (0.02, 0.02, 0.03), BLACK, bevel=0.003)
    mb.tube([(-0.13, 0.248, 0), (-0.13, 0.3, 0), (0.13, 0.3, 0), (0.13, 0.248, 0)], 0.007, BLACK, segments=6, bend=0.03, bend_steps=3)
    mb.cylinder((-0.085, 0.3, 0), (0.085, 0.3, 0), 0.013, RUB, segments=8)
    return [mb.build()]


@asset
def SM_Prop_Bollard():
    """Cast mooring bollard. Pass E: chamfered base plate with four anchor nuts, a cast foot flange with fillet ribs, a
    waisted post with a worn hazard band and a mushroom head with a rolled lip."""
    mb = MB("SM_Prop_Bollard")
    mb.box((0, 0.03, 0), (0.5, 0.06, 0.5), IRON, bevel=0.02)
    for sx in (-1, 1):
        for sz in (-1, 1):
            nut(mb, (sx * 0.19, 0.06, sz * 0.19), (0, 1, 0), r=0.018)
    prof = [(0, 0.06), (0.17, 0.06), (0.17, 0.085), (0.15, 0.1), (0.125, 0.13), (0.115, 0.17), (0.11, 0.24), (0.11, 0.32), (0.115, 0.36),
            (0.13, 0.395), (0.175, 0.42), (0.195, 0.435), (0.198, 0.455), (0.19, 0.475), (0.165, 0.49), (0.08, 0.5), (0, 0.502)]
    mats = [BLACK] * (len(prof) - 1)
    mats[6] = HAZ
    mb.lathe(prof, BLACK, segments=24, mats=mats)
    for k in range(4):
        mb.prism([(0.105, 0.085), (0.165, 0.085), (0.108, 0.21)], 0.016, BLACK, m=trs((0, 0, 0), (0, -45 - 90 * k, 0)) @ trs((0, 0, -0.008)))
    return [mb.build()]


SCRAP_RX, SCRAP_RZ, SCRAP_H = 0.74, 0.54, 0.34


def _mound_y(x, z):
    """Analytic base of the scrap heap's core at (x, z): a lumpy elliptical dome meeting the deck at its rim. The core
    mesh is only ever displaced above it, so pieces sunk against it cannot float."""
    d = (x / SCRAP_RX) ** 2 + (z / SCRAP_RZ) ** 2
    if d >= 1.0:
        return 0.0
    bump = 0.05 * math.sin(5.0 * x + 1.3) * math.cos(4.5 * z - 0.4) + 0.025 * math.sin(9.0 * x * z + 2.0)
    return max(0.0, SCRAP_H * (1.0 - d) ** 1.2 + bump * (1.0 - d))


def _mound_frame(x, z, lift=0.0, yaw=0.0):
    """Frame on the heap at (x, z): local +Y along the surface normal, origin lifted (negative: sunk) by lift."""
    e = 0.01
    gx = (_mound_y(x + e, z) - _mound_y(x - e, z)) / (2 * e)
    gz = (_mound_y(x, z + e) - _mound_y(x, z - e)) / (2 * e)
    n = Vector((-gx, 1.0, -gz)).normalized()
    tilt = Vector((0, 1, 0)).rotation_difference(n).to_matrix().to_4x4()
    return Matrix.Translation(Vector((x, _mound_y(x, z), z)) + n * lift) @ tilt @ trs((0, 0, 0), (0, yaw, 0))


@asset
def SM_Prop_ScrapPile():
    """Heap of salvage on the deck. Pass E: a faceted core of crushed, part-painted scrap with plates and a pipe
    sticking out of it, a drum half buried, a crate, a bent plate, a red valve wheel, brass gears, fittings and a gauge,
    tins, a chain and a cable over the top, a flanged pipe run down to the deck and a ladder section leaning on the
    heap; a drum lid leans against the front and a tyre and an I-beam offcut lie on the deck. Every piece is sunk into
    the heap or rests on the deck."""
    mb = MB("SM_Prop_ScrapPile")
    rng = random.Random(21)
    rings = [0.0, 0.11, 0.23, 0.35, 0.47, 0.59, 0.71, 0.83, 0.93, 1.0]
    nsec = 18
    lift, patch = {}, {}
    palette = (IRON, IRON, IRON, IRON, OCHRE, BLACK, GREEN, IRON, RED, OCHRE)

    def pt(i, k):
        k %= nsec
        f = rings[i]
        t = 2 * math.pi * k / nsec
        x, z = SCRAP_RX * f * math.cos(t), SCRAP_RZ * f * math.sin(t)
        if (i, k) not in lift:
            lift[(i, k)] = rng.uniform(0.0, 0.05) * (1.0 - f) if 0 < f < 1 else 0.0
        return (x, (_mound_y(x, z) + lift[(i, k)]) if f < 1 else 0.0, z)

    def pmat(i, k):
        key = (i // 2, (k % nsec) // 3)
        if key not in patch:
            patch[key] = rng.choice(palette)
        return patch[key]

    for i in range(len(rings) - 1):
        for k in range(nsec):
            if i == 0:
                mb.poly([pt(0, 0), pt(1, k + 1), pt(1, k)], pmat(0, k), normal_u=(0, 1, 0))
                continue
            a, b, c, d = pt(i, k), pt(i, k + 1), pt(i + 1, k + 1), pt(i + 1, k)
            tris_ = ((a, b, c), (a, c, d)) if (i + k) % 2 else ((a, b, d), (b, c, d))
            for tri in tris_:
                mb.poly(list(tri), pmat(i, k), normal_u=(0, 1, 0))
    # plates and a pipe sticking out of the heap (silhouette), a half-buried drum and a crate
    for (x, z, yaw, tilt, mat_, size) in ((-0.25, 0.12, 20, 58, GREEN, (0.42, 0.01, 0.3)), (0.24, -0.04, 125, 62, OCHRE, (0.36, 0.01, 0.26)),
                                         (-0.05, -0.26, -70, 48, IRON, (0.46, 0.008, 0.2))):
        mb.box((0, 0, 0), size, mat_, bevel=0.003, m=_mound_frame(x, z, -0.035, yaw) @ trs((0, 0, 0), (tilt, 0, 0)))
    pm = _mound_frame(-0.45, -0.12, -0.004, 25)
    mb.box((0, 0.006, 0), (0.34, 0.012, 0.26), IRON, m=pm, bevel=0.003)
    mb.box((0.08, 0, 0), (0.16, 0.012, 0.26), IRON, m=pm @ trs((0.17, 0.006, 0), (0, 0, 35)), bevel=0.003)
    sp = _mound_frame(0.02, 0.06, -0.08, 40) @ trs((0, 0, 0), (48, 0, 0))
    mb.cylinder((0, 0, 0), (0, 0.4, 0), 0.04, BLACK, segments=10, m=sp)
    mb.cylinder((0, 0.38, 0), (0, 0.405, 0), 0.065, IRON, segments=10, m=sp)
    dr = _mound_frame(-0.3, -0.22, -0.04, 0) @ trs((0, 0.0, 0), (0, 25, 80))
    mb.cylinder((0, -0.18, 0), (0, 0.18, 0), 0.14, OCHRE, segments=14, m=dr)
    for yy in (-0.06, 0.06):
        mb.ring((0, yy, 0), (0, 1, 0), 0.148, 0.135, 0.016, OCHRE, segments=14, m=dr)
    cr = _mound_frame(0.34, -0.27, -0.045, -30) @ trs((0, 0.1, 0), (12, 0, -8))
    mb.box((0, 0, 0), (0.36, 0.22, 0.26), WOOD, bevel=0.01, m=cr)
    # flanged pipe from the heap down to the deck
    p0, p1 = Vector((-0.79, 0.085, -0.4)), Vector((0.1, 0.3, -0.12))
    mb.cylinder(p0, p1, 0.055, IRON, segments=12)
    dvec = (p1 - p0).normalized()
    mb.cylinder(p0 - dvec * 0.01, p0 + dvec * 0.012, 0.085, IRON, segments=12)
    # valve wheel, gears, gauge, fittings, tins on top
    vm = _mound_frame(0.16, 0.15, 0.008, 10)
    mb.torus((0, 0, 0), (0, 1, 0), 0.11, 0.013, RED, seg_major=16, seg_minor=4, m=vm)
    for k in range(4):
        a = k * math.pi / 2 + 0.4
        mb.cylinder((0, 0, 0), (0.11 * math.cos(a), 0, 0.11 * math.sin(a)), 0.008, RED, segments=4, m=vm)
    mb.cylinder((0, -0.03, 0), (0, 0.03, 0), 0.025, IRON, segments=8, m=vm)
    gm = _mound_frame(-0.12, -0.08, -0.04, 0) @ trs((0, 0.05, 0), (0, 30, 55))
    mb.prism(gear_outline(0.12, 0.1, 16), 0.03, BRASS, m=gm @ trs((0, 0, -0.015)))
    mb.cylinder((0, 0, -0.03), (0, 0, 0.03), 0.035, BRASS, segments=10, m=gm)
    gm2 = _mound_frame(0.4, 0.2, -0.006, 0) @ trs((0, 0, 0), (-90, 0, 0))
    mb.prism(gear_outline(0.07, 0.058, 12), 0.02, BRASS, m=gm2)
    dm = _mound_frame(0.44, -0.04, -0.004, -20)
    mb.ring((0, 0.012, 0), (0, 1, 0), 0.075, 0.062, 0.024, BRASS, segments=16, m=dm)
    dial_face(mb, dm @ trs((0, 0.008, 0), (-90, 0, 0)), 0.062, DIAL_CELLS["Oil"], seg=16)
    for (fx, fz, yaw) in ((-0.22, 0.3, 30), (0.3, 0.06, 110), (-0.52, 0.05, 200)):
        mb.tube([(-0.05, 0, 0), (0.0, 0, 0), (0.0, 0, 0.05)], 0.018, BRASS, segments=8, bend=0.025, bend_steps=3, m=_mound_frame(fx, fz, 0.008, yaw))
    for (tx, tz, yaw, mat_) in ((-0.05, 0.32, 70, RED), (0.5, 0.18, -20, GREEN)):
        tm_ = _mound_frame(tx, tz, 0.042, yaw) @ trs((0, 0, -0.055), (90, 0, 0))
        mb.lathe([(0.0, 0.0), (0.046, 0.0), (0.05, 0.004), (0.05, 0.106), (0.046, 0.11), (0.0, 0.11)], mat_, segments=10, m=tm_)
    # chain over the top, cable down to the deck
    cp = []
    for k in range(7):
        t = k / 6
        x, z = -0.45 + 0.7 * t, 0.3 - 0.45 * t
        cp.append((x, _mound_y(x, z) + 0.004, z))
    chain(mb, cp, link=0.065, wire=0.006, res=(6, 3))
    cb = []
    for k in range(10):
        t = k / 9
        x, z = 0.3 + 0.52 * t, -0.18 - 0.46 * t + 0.05 * math.sin(t * 5.0)
        cb.append((x, _mound_y(x, z) + 0.009, z))
    mb.tube(cb, 0.012, RUB, segments=6)
    # ladder section leaning on the heap from the deck
    lb, lt = Vector((0.8, 0.012, -0.3)), Vector((0.32, _mound_y(0.32, -0.12) - 0.01, -0.12))
    side = Vector(((lt - lb).z, 0, -(lt - lb).x)).normalized() * 0.16
    for sgn in (-1, 1):
        bar(mb, lb + side * sgn, lt + side * sgn, 0.02, 0.04, IRON, up=(0, 1, 0), bevel=0.003)
    for k in range(3):
        c_ = lb + (lt - lb) * (0.2 + 0.3 * k)
        mb.cylinder(c_ - side, c_ + side, 0.011, IRON, segments=6)
    # drum lid leaning against the front, a tyre and an I-beam offcut on the deck
    al = math.radians(52)
    c = Vector((0.05, 0.22 * math.cos(al), 0.64 - 0.22 * math.sin(al)))
    nrm = Vector((0, math.sin(al), math.cos(al)))
    mb.cylinder(c - nrm * 0.006, c + nrm * 0.006, 0.22, OCHRE, segments=18)
    mb.ring(tuple(c + nrm * 0.01), tuple(nrm), 0.22, 0.2, 0.008, OCHRE, segments=18)
    mb.torus((0.66, 0.066, 0.3), (0.1, 1.0, -0.06), 0.17, 0.055, RUB, seg_major=16, seg_minor=6)
    ibeam_x(mb, -0.74, -0.26, 0.0, 0.14, 0.1, 0.012, 0.008, OCHRE, z=0.46)
    return [mb.build()]


# ----------------------------------------------------------------------------------------------------------------------
# Scrap pickups (small, hand-held; pivot at the visual center so they sit nicely in hands and on shelves)
# Pass F (asset audit: "readable shapes but plain"): rebuilt for close inspection in the carry pose, 1.5-5k tris each,
# same footprint as before. CarryVisual holds a piece with its +Z away from the eye, so the faces meant to be read (the
# gauge's dial, the idol's eyes) look along -Z. The _scrap_* and _idol_* helpers are only used here.
# ----------------------------------------------------------------------------------------------------------------------

GAUGE_GLASS = "M_Sub_GaugeGlass"     # the nearly clear dial glass of the sub's gauges (MaterialLibraryBuilder)


def _scrap_circle(r, n):
    return [(r * math.cos(2 * math.pi * k / n), r * math.sin(2 * math.pi * k / n)) for k in range(n)]


def _scrap_offset(loop, d):
    """Offset a counter-clockwise loop to its left (into the solid it bounds) by d, mitred; d may be one value per
    vertex. A negative d offsets to the right (out of a hole, into the solid around it)."""
    n = len(loop)
    out = []
    for i in range(n):
        (ax, ay), (bx, by), (cx, cy) = loop[i - 1], loop[i], loop[(i + 1) % n]
        l1 = math.hypot(bx - ax, by - ay) or 1e-12
        l2 = math.hypot(cx - bx, cy - by) or 1e-12
        n1 = (-(by - ay) / l1, (bx - ax) / l1)
        n2 = (-(cy - by) / l2, (cx - bx) / l2)
        sx, sy = n1[0] + n2[0], n1[1] + n2[1]
        sl = math.hypot(sx, sy)
        dd = d[i] if isinstance(d, (list, tuple)) else d
        if sl < 1e-9:
            out.append((bx + n1[0] * dd, by + n1[1] * dd))
            continue
        sx, sy = sx / sl, sy / sl
        k = dd / max(0.35, sx * n1[0] + sy * n1[1])
        out.append((bx + sx * k, by + sy * k))
    return out


def _scrap_skin(mb, lo, z_lo, hi, z_hi, mats, side, m=blib.IDENTITY):
    """Quads between two loops with the same vertex count (local XY, at depths z_lo and z_hi). side=+1 faces the right
    of a counter-clockwise loop (outer walls), -1 its left (walls of holes). mats: one material or one per edge."""
    n = len(lo)
    for i in range(n):
        j = (i + 1) % n
        q = [Vector((lo[i][0], lo[i][1], z_lo)), Vector((lo[j][0], lo[j][1], z_lo)),
             Vector((hi[j][0], hi[j][1], z_hi)), Vector((hi[i][0], hi[i][1], z_hi))]
        nrm = (q[2] - q[0]).cross(q[3] - q[1])
        ex, ey = lo[j][0] - lo[i][0], lo[j][1] - lo[i][1]
        if (nrm.x * ey - nrm.y * ex) * side < 0:
            nrm = -nrm
        mat = mats[i] if isinstance(mats, (list, tuple)) else mats
        mb.poly([tuple(p) for p in q], mat, normal_u=tuple(nrm), m=m)


def _scrap_zip(mb, outer, inner, z, nz, mat, m=blib.IDENTITY, c=(0.0, 0.0)):
    """Planar region between two closed loops (local XY, at depth z, facing nz = +1/-1). Both loops run
    counter-clockwise and are star-shaped around c. They are zipped together by angle using only their own vertices,
    so the region shares every edge with the walls built on the same loops (no T-junctions); a step that would fold a
    triangle over is taken on the other loop instead."""
    a0 = math.atan2(outer[0][1] - c[1], outer[0][0] - c[0])

    def rel(p):
        return (math.atan2(p[1] - c[1], p[0] - c[0]) - a0) % (2 * math.pi)

    k = min(range(len(inner)), key=lambda i: rel(inner[i]))
    inner = list(inner[k:]) + list(inner[:k])
    ao = [0.0] + [rel(p) for p in outer[1:]] + [2 * math.pi]
    ai = [rel(p) for p in inner] + [rel(inner[0]) + 2 * math.pi]
    O, I = list(outer) + [outer[0]], inner + [inner[0]]

    def area(a, b, cc):
        return (b[0] - a[0]) * (cc[1] - a[1]) - (b[1] - a[1]) * (cc[0] - a[0])

    i = j = 0
    no, ni = len(O) - 1, len(I) - 1
    while i < no or j < ni:
        outer_step = j >= ni or (i < no and ao[i + 1] <= ai[j + 1])
        if outer_step and j < ni and area(O[i], O[i + 1], I[j]) <= 0 < area(O[i], I[j + 1], I[j]):
            outer_step = False
        elif not outer_step and i < no and area(O[i], I[j + 1], I[j]) <= 0 < area(O[i], O[i + 1], I[j]):
            outer_step = True
        if outer_step:
            tri = (O[i], O[i + 1], I[j])
            i += 1
        else:
            tri = (O[i], I[j + 1], I[j])
            j += 1
        mb.poly([(p[0], p[1], z) for p in tri], mat, normal_u=(0, 0, nz), m=m)


def _scrap_star_prism(mb, outline, z0, z1, mat, m=blib.IDENTITY, c=(0.0, 0.0), side_mat=None, top_mats=None,
                      bottom=True):
    """Prism over a polygon that is star-shaped around c (local XY), from z0 to z1. The caps are fans from c, so
    concave outlines (needles, roses, knurls) stay valid however the importer triangulates. top_mats: optional material
    per outline edge for the top fan."""
    n = len(outline)
    area = sum(outline[i][0] * outline[(i + 1) % n][1] - outline[(i + 1) % n][0] * outline[i][1] for i in range(n))
    s = 1.0 if area > 0 else -1.0
    for i in range(n):
        a, b = outline[i], outline[(i + 1) % n]
        ex, ey = b[0] - a[0], b[1] - a[1]
        mb.poly([(a[0], a[1], z0), (b[0], b[1], z0), (b[0], b[1], z1), (a[0], a[1], z1)], side_mat or mat,
                normal_u=(ey * s, -ex * s, 0), m=m)
        mb.poly([(c[0], c[1], z1), (a[0], a[1], z1), (b[0], b[1], z1)], top_mats[i] if top_mats else mat,
                normal_u=(0, 0, 1), m=m)
        if bottom:
            mb.poly([(c[0], c[1], z0), (a[0], a[1], z0), (b[0], b[1], z0)], mat, normal_u=(0, 0, -1), m=m)


def _scrap_newell(pts):
    n = Vector((0.0, 0.0, 0.0))
    for k in range(len(pts)):
        p, q = pts[k], pts[(k + 1) % len(pts)]
        n.x += (p.y - q.y) * (p.z + q.z)
        n.y += (p.z - q.z) * (p.x + q.x)
        n.z += (p.x - q.x) * (p.y + q.y)
    return n


def _scrap_grid(mb, G, mats, poles=(False, False)):
    """Closed quad grid of Unity-space points G[i][j]: rows run bottom to top, columns around in the sense of
    blib.lathe, so faces point out. poles: the first/last row is a single point. mats: a material, or a function
    (i, j) -> material of the quad between rows i and i+1 at column j."""
    rows, cols = len(G), len(G[0])
    G = [[Vector(p) for p in row] for row in G]
    V = []
    for i, row in enumerate(G):
        if (i == 0 and poles[0]) or (i == rows - 1 and poles[1]):
            V.append(mb.verts([row[0]]) * cols)
        else:
            V.append(mb.verts(row))
    vacc = [0.0]
    for i in range(1, rows):
        vacc.append(vacc[-1] + sum((G[i][j] - G[i - 1][j]).length for j in range(cols)) / cols)
    uacc = []
    for row in G:
        acc = [0.0]
        for j in range(cols):
            acc.append(acc[-1] + (row[(j + 1) % cols] - row[j]).length)
        uacc.append(acc)
    for i in range(rows - 1):
        for j in range(cols):
            j2 = (j + 1) % cols
            mat = mats(i, j) if callable(mats) else mats
            tu, tv = mb.tile(mat)
            pts = [G[i][j], G[i][j2], G[i + 1][j2], G[i + 1][j]]
            vs = [V[i][j], V[i][j2], V[i + 1][j2], V[i + 1][j]]
            uvs = [(uacc[i][j], vacc[i]), (uacc[i][j + 1], vacc[i]), (uacc[i + 1][j + 1], vacc[i + 1]),
                   (uacc[i + 1][j], vacc[i + 1])]
            uniq, uu = [], []
            for v, t in zip(vs, uvs):
                if v not in uniq:
                    uniq.append(v)
                    uu.append((t[0] / tu, t[1] / tv))
            if len(uniq) >= 3:
                mb.face(uniq, mat, tuple(-_scrap_newell(pts)), uu)


def _scrap_rings(mb, rings, centres, mat):
    """Quads between consecutive rings of points (same count); normals point away from the local centre line."""
    for k in range(len(rings) - 1):
        a, b = rings[k], rings[k + 1]
        axis = (centres[k] + centres[k + 1]) / 2
        n = len(a)
        for i in range(n):
            j = (i + 1) % n
            q = [a[i], a[j], b[j], b[i]]
            mid = (q[0] + q[1] + q[2] + q[3]) / 4
            if (q[0] - q[3]).length < 1e-9 and (q[1] - q[2]).length < 1e-9:
                continue
            uniq = []
            for v in q:
                if all((v - u).length > 1e-9 for u in uniq):
                    uniq.append(v)
            if len(uniq) >= 3:
                mb.poly([tuple(v) for v in uniq], mat, normal_u=tuple(mid - axis))


def _scrap_taper(mb, pts, radii, mat, seg=8, caps=("flat", "flat"), m=blib.IDENTITY, mats=None):
    """Tube of varying radius along a polyline (parallel-transport frames). caps: 'flat', 'dome' or None per end.
    mats: optional material per segment."""
    P = [m @ Vector(p) for p in pts]
    frames = blib._parallel_transport(P)
    def ring(c, nx, ny, r):
        return [c + (nx * math.cos(2 * math.pi * i / seg) + ny * math.sin(2 * math.pi * i / seg)) * r for i in range(seg)]

    rings = [ring(p, nx, ny, r) for p, (_t, nx, ny), r in zip(P, frames, radii)]
    for k in range(len(P) - 1):
        _scrap_rings(mb, rings[k:k + 2], P[k:k + 2], mats[k] if mats else mat)
    for end, cap in ((0, caps[0]), (len(P) - 1, caps[1])):
        if not cap:
            continue
        t, nx, ny = frames[end]
        t = -t if end == 0 else t
        r = radii[end]
        if cap == "flat":
            mb.poly([tuple(v) for v in rings[end]], mat, normal_u=tuple(t))
            continue
        ring_list = [rings[end]] + [ring(P[end] + t * r * f_ax, nx, ny, r * f_r)
                                    for f_ax, f_r in ((0.5, 0.86), (0.85, 0.5), (1.0, 0.0))]
        for k in range(3):
            a, b = ring_list[k], ring_list[k + 1]
            for i in range(seg):
                j = (i + 1) % seg
                q = [a[i], a[j], b[j], b[i]] if k < 2 else [a[i], a[j], b[0]]
                mid = sum(q, Vector()) / len(q)
                mb.poly([tuple(v) for v in q], mat, normal_u=tuple(mid - P[end]))


def _scrap_sphere(mb, c, r, mat, seg=10, rows=6, m=None):
    """Closed sphere (or ellipsoid through m: a 3x3 frame whose columns are the scaled local axes, local Y = poles)."""
    prof = [(r * math.sin(math.pi * k / rows), -r * math.cos(math.pi * k / rows)) for k in range(rows + 1)]
    prof[0] = (0.0, -r)
    prof[-1] = (0.0, r)
    frame = Matrix.Translation(Vector(c)) @ (m.to_4x4() if m is not None else Matrix.Identity(4))
    mb.lathe(prof, mat, segments=seg, m=frame)


def _scrap_needle(mb, length, m):
    """Gauge pointer like the sub's (tapered blade, counterweight tail, domed brass boss), pointing along local +Y on
    a spindle at the origin; local z=0 is the dial."""
    w = max(0.0018, length * 0.022)
    outline = [(0.0, length), (-0.35 * w, 0.85 * length), (-w, 0.06 * length), (-2.2 * w, -0.12 * length),
               (-1.2 * w, -0.22 * length), (0.0, -0.24 * length), (1.2 * w, -0.22 * length), (2.2 * w, -0.12 * length),
               (w, 0.06 * length), (0.35 * w, 0.85 * length)]
    _scrap_star_prism(mb, outline, 0.0015, 0.0027, RED, m=m)
    hub = max(0.0045, length * 0.07)
    mb.lathe([(0.0, -0.0002), (hub, -0.0002), (hub, 0.0034), (hub * 0.62, 0.0049), (0.0, 0.0053)], BRASS, segments=14,
             m=m @ trs((0, 0, 0), (90, 0, 0)))


# --- 1. brass gear ----------------------------------------------------------------------------------------------------

def _scrap_gear_outline(teeth, r_tip, broken, chipped):
    """Involute spur gear outline (counter-clockwise, star-shaped): root fillets, tapered flanks, a tooth snapped off
    at the root and another with a chipped corner. Returns the outline on the front face and on the back face (they
    differ only across the break, so its surface is slanted and torn), per-edge materials and per-vertex chamfers."""
    mod = 2 * r_tip / (teeth + 2)
    rp = mod * teeth / 2
    rr = rp - 1.25 * mod
    rb = rp * math.cos(math.radians(20))

    def inv(a):
        return math.tan(a) - a

    psi_p = math.pi / (2 * teeth) + inv(math.radians(20))

    def psi(r):
        return psi_p - inv(math.acos(min(1.0, rb / r)))

    psib = psi(rb + 0.0004)
    r_up = 0.5 * (rp + r_tip) + 0.0012
    pts, back, kind = [], [], []
    for k in range(teeth):
        th = 2 * math.pi * k / teeth + math.pi / 2
        lead = [(rr, -(psib + 0.03), "root"), (rr + 0.0016, -(psib + 0.011), "root"), (rb + 0.0004, -psib, "flank")]
        if k == broken:
            body = [(0.1421, -0.052, "break"), (0.1408, -0.021, "break"), (0.1427, 0.011, "break"),
                    (0.1414, 0.044, "break")]
        else:
            top = [(rp, -psi(rp), "flank"), (r_up, -psi(r_up), "flank"), (r_tip, -psi(r_tip), "tip"),
                   (r_tip, psi(r_tip), "tip"), (r_up, psi(r_up), "flank"), (rp, psi(rp), "flank")]
            if k == chipped:
                rc = r_tip - 0.0058
                top[3:5] = [(r_tip - 0.0009, 0.006, "break"), (rc, psi(rc) - 0.002, "break")]
            body = top
        trail = [(rb + 0.0004, psib, "flank"), (rr + 0.0016, psib + 0.011, "root"), (rr, psib + 0.03, "root")]
        tear = [-0.0019, 0.0006, -0.0024, 0.0004]
        for i, (r, a, kd) in enumerate(lead + body + trail):
            pts.append((r * math.cos(th + a), r * math.sin(th + a)))
            rb_ = r + (tear[i - 3] if k == broken and kd == "break" else 0.0)
            back.append((rb_ * math.cos(th + a), rb_ * math.sin(th + a)))
            kind.append(kd)
    n = len(pts)
    mats = [VERD if kind[i] == "root" and kind[(i + 1) % n] == "root" else BRASS for i in range(n)]
    chamfer = [0.0003 if kd == "break" else 0.0012 for kd in kind]
    return pts, back, mats, chamfer


def _scrap_window(r1, r2, w, beta, rho):
    """Rounded window between two gear arms, in a frame whose +X bisects the sector of half-angle beta: the region
    r1 <= |p| <= r2 at least w from both sector edges, corners filleted with radius rho. Counter-clockwise."""
    sb, cb = math.sin(beta), math.cos(beta)

    def fillet(R, outer, sgn):
        nx, ny = sb, -cb * sgn                      # inward normal of the sector edge at angle sgn*beta
        dx, dy = cb, sb * sgn                       # that edge's direction (radial)
        rc = R - rho if outer else R + rho
        t = math.sqrt(rc * rc - (w + rho) ** 2)
        cx, cy = nx * (w + rho) + dx * t, ny * (w + rho) + dy * t
        on_line = (cx - nx * rho, cy - ny * rho)
        L = math.hypot(cx, cy)
        on_circle = (cx / L * R, cy / L * R)
        return (cx, cy), on_line, on_circle

    def arc(c, p0, p1, n=4):
        a0 = math.atan2(p0[1] - c[1], p0[0] - c[0])
        a1 = math.atan2(p1[1] - c[1], p1[0] - c[0])
        da = (a1 - a0 + math.pi) % (2 * math.pi) - math.pi
        return [(c[0] + rho * math.cos(a0 + da * k / (n - 1)), c[1] + rho * math.sin(a0 + da * k / (n - 1)))
                for k in range(n)]

    co_p, lo_p, ci_p = fillet(r2, True, 1)
    co_m, lo_m, ci_m = fillet(r2, True, -1)
    ci_pc, li_p, cic_p = fillet(r1, False, 1)
    ci_mc, li_m, cic_m = fillet(r1, False, -1)
    phi_o = math.atan2(ci_p[1], ci_p[0])
    phi_i = math.atan2(cic_p[1], cic_p[0])
    pts = []
    pts += [(r2 * math.cos(phi_o * (k - 1) / 2), r2 * math.sin(phi_o * (k - 1) / 2)) for k in range(3)]
    pts += arc(co_p, ci_p, lo_p)
    pts += arc(ci_pc, li_p, cic_p)
    pts += [(r1 * math.cos(phi_i * (1 - 2 * (k + 1) / 3)), r1 * math.sin(phi_i * (1 - 2 * (k + 1) / 3))) for k in range(2)]
    pts += arc(ci_mc, cic_m, li_m)
    pts += arc(co_m, lo_m, ci_m)
    return pts


@asset
def SM_Scrap_BrassGear():
    """Pass F: a salvaged cast-bronze spur gear. 26 involute teeth with root fillets and chamfered faces (one snapped
    off near the root, one chipped), a rim over a thin web with five filleted windows (so five arms), a raised hub
    with a keyed bore and a set screw. Verdigris fills the recesses: tooth roots, web, windows, bore."""
    mb = MB("SM_Scrap_BrassGear")
    lz = trs((0, 0, 0), (90, 0, 0))                 # lathe axis (local +Y) -> the gear axis (+Z)
    zt, ch = 0.02, 0.0012                           # rim half thickness, tooth chamfer
    out, out_b, edge_mats, chamfer = _scrap_gear_outline(26, 0.16, broken=8, chipped=19)
    ins, ins_b = _scrap_offset(out, chamfer), _scrap_offset(out_b, chamfer)
    _scrap_skin(mb, out_b, -zt + ch, out, zt - ch, edge_mats, 1)
    _scrap_skin(mb, out, zt - ch, ins, zt, edge_mats, 1)
    _scrap_skin(mb, ins_b, -zt, out_b, -zt + ch, edge_mats, 1)
    s_rim, s_hub, r_rim, r_web_o, r_web_i = 40, 30, 0.1125, 0.104, 0.0475
    for sz, loop in ((1, ins), (-1, ins_b)):
        _scrap_zip(mb, loop, _scrap_circle(r_rim, s_rim), sz * zt, sz, BRASS)
    # rim inner edge and fillet into the web; hub fillet, wall and chamfer (front, then back)
    mb.lathe([(r_rim, zt), (0.111, zt - 0.0015), (0.111, 0.011), (r_web_o, 0.007)], BRASS, segments=s_rim, m=lz,
             mats=[BRASS, VERD, VERD])
    mb.lathe([(r_web_o, -0.007), (0.111, -0.011), (0.111, -zt + 0.0015), (r_rim, -zt)], BRASS, segments=s_rim, m=lz,
             mats=[VERD, VERD, BRASS])
    mb.lathe([(r_web_i, 0.007), (0.04, 0.0125), (0.04, 0.0325), (0.0375, 0.035)], BRASS, segments=s_hub, m=lz,
             mats=[VERD, BRASS, BRASS])
    mb.lathe([(0.0375, -0.035), (0.04, -0.0325), (0.04, -0.0125), (r_web_i, -0.007)], BRASS, segments=s_hub, m=lz,
             mats=[BRASS, BRASS, VERD])
    # web: five sectors, each with a filleted window (the material left between them makes five arms)
    beta, chw, zw = math.radians(36), 0.0012, 0.007
    win_local = _scrap_window(0.057, 0.094, 0.009, beta, 0.0065)
    for s in range(5):
        bc = math.radians(72 + 72 * s)
        rot = [(x * math.cos(bc) - y * math.sin(bc), x * math.sin(bc) + y * math.cos(bc)) for x, y in win_local]
        face = _scrap_offset(rot, -chw)
        a0 = bc - beta
        sector = [(r_web_o * math.cos(a0 + math.radians(9 * k)), r_web_o * math.sin(a0 + math.radians(9 * k))) for k in range(9)]
        sector += [(r_web_i * math.cos(a0 + math.radians(12 * k)), r_web_i * math.sin(a0 + math.radians(12 * k)))
                   for k in range(6, -1, -1)]
        c = (0.0755 * math.cos(bc), 0.0755 * math.sin(bc))
        for sz in (1, -1):
            _scrap_zip(mb, sector, face, sz * zw, sz, VERD, c=c)
        _scrap_skin(mb, rot, -zw + chw, rot, zw - chw, VERD, -1)
        _scrap_skin(mb, rot, zw - chw, face, zw, VERD, -1)
        _scrap_skin(mb, face, -zw, rot, -zw + chw, VERD, -1)
    # hub faces around the keyed bore, bore and keyway walls
    rb_, kw, kd = 0.017, 0.004, 0.0215
    kh = math.sqrt(rb_ * rb_ - kw * kw)
    ka = math.atan2(kh, kw)
    bore = [(kw, kh), (kw, kd), (-kw, kd), (-kw, kh)]          # keyway, then the bore round from its left corner
    for k in range(1, 20):
        a = (math.pi - ka) + (math.pi + 2 * ka) * k / 20
        bore.append((rb_ * math.cos(a), rb_ * math.sin(a)))
    for sz in (1, -1):
        _scrap_zip(mb, _scrap_circle(0.0375, s_hub), bore, sz * 0.035, sz, BRASS)
    _scrap_skin(mb, bore, -0.035, bore, 0.035, VERD, -1)
    # set screw over the keyway
    mb.cylinder((0, 0.0372, 0.0225), (0, 0.0406, 0.0225), 0.0042, IRON, segments=12, cap_mat=BLACK)
    return [mb.build()]


# --- 2. copper coil ---------------------------------------------------------------------------------------------------

@asset
def SM_Scrap_CopperCoil():
    """Pass F: heavy copper conductor wound on a turned wooden spool. Three layers of turns show, the outer two
    stopping short so the steps between layers read; verdigris creeps up the turns from the bottom, bare copper above.
    The free end springs off the top layer, rises and kinks outward. Brass tally plate tacked to the top flange, iron
    screws holding the flanges."""
    mb = MB("SM_Scrap_CopperCoil")
    y0, y1, tf, rf, rbore = -0.14, 0.14, 0.018, 0.1, 0.016
    yi0, yi1 = y0 + tf, y1 - tf
    prof = [(rbore + 0.0025, y0), (0.094, y0), (0.0985, y0 + 0.0013), (0.1, y0 + 0.005), (0.1, yi0 - 0.004),
            (0.0985, yi0 - 0.0012), (0.094, yi0), (0.05, yi0), (0.05, yi1), (0.094, yi1), (0.0985, yi1 + 0.0012),
            (0.1, yi1 + 0.004), (0.1, y1 - 0.005), (0.0985, y1 - 0.0013), (0.094, y1), (rbore + 0.0025, y1),
            (rbore, y1 - 0.0025), (rbore, y0 + 0.0025), (rbore + 0.0025, y0)]
    mb.lathe(prof, WOOD, segments=28)
    # winding: outer envelope of the wire sections of three nested layers, revolved
    rw = 0.0062
    pitch = 2 * rw * math.sin(math.radians(60))
    dl = 1.75 * rw
    yc0 = yi0 + rw
    rc1 = 0.0598
    layers = [(rc1, 0.0, 22), (rc1 + dl, pitch / 2, 18), (rc1 + 2 * dl, 0.0, 13)]
    wires = [(rc, yc0 + off + k * pitch, k == n - 1) for rc, off, n in layers for k in range(n)]

    def env(y):
        best = None
        for rc, yc, _last in wires:
            d = y - yc
            if abs(d) <= rw:
                v = rc + math.sqrt(rw * rw - d * d)
                best = v if best is None or v > best else best
        return best

    # verdigris creeps up from the bottom (where the spool sat in the silt), patchy through the middle; bare copper
    # (brass-toned) above
    rng = random.Random(5)
    wire_mat = [VERD if rng.random() < min(1.0, max(0.0, (0.03 - yc) / 0.12)) ** 0.7 else BRASS for _rc, yc, _l in wires]
    samples = []
    for w, (rc, yc, last) in enumerate(wires):
        for a in (-60, -20, 20, 60) + ((78, 90) if last else ()):
            y = yc + rw * math.sin(math.radians(a))
            own = rc + math.sqrt(max(0.0, rw * rw - (y - yc) ** 2))
            if yi0 < y < yi1 and env(y) - own < 1e-6:          # only where this wire is the outermost one
                samples.append((y, w))
    samples.sort()
    kept = []
    for y, w in samples:
        if not kept or y - kept[-1][0] > 0.0004:
            kept.append((y, w))
    wprof = [(rc1 + 2 * dl, yi0 - 0.0006)] + [(env(y), y) for y, _w in kept] + [(rc1 - 0.002, yi1 + 0.0006)]
    seg_w = [kept[0][1]] + [w for _y, w in kept]
    mb.lathe(wprof, VERD, segments=22, mats=[wire_mat[w] for w in seg_w])
    # free end: leaves the last turn of the top layer tangentially, rises and kinks outward
    rl, yl = rc1 + 2 * dl, wires[-1][1]
    a0, sgn = math.radians(-118), -1.0
    rad = Vector((math.cos(a0), 0.0, math.sin(a0)))
    tan = Vector((-math.sin(a0), 0.0, math.cos(a0))) * sgn
    up = Vector((0.0, 1.0, 0.0))

    def ring_pt(a, r):
        return Vector((r * math.cos(a), yl, r * math.sin(a)))

    p1 = ring_pt(a0, rl - 0.0012)
    path = [ring_pt(a0 - sgn * math.radians(14), rl - 0.0022), p1, p1 + tan * 0.028 + up * 0.003,
            p1 + tan * 0.04 + rad * 0.006 + up * 0.018, p1 + tan * 0.043 + rad * 0.011 + up * 0.04,
            p1 + tan * 0.047 + rad * 0.017 + up * 0.052, p1 + tan * 0.054 + rad * 0.021 + up * 0.056]
    mb.tube(path, rw * 0.96, BRASS, segments=8, bend=0.008, bend_steps=3)
    # brass tally plate tacked to the top flange, with two engraved lines
    mb.box((0, y1 + 0.00055, -0.052), (0.05, 0.0015, 0.028), BRASS, bevel=0.0005)
    for sx in (-1, 1):
        rivet(mb, (sx * 0.0205, y1 + 0.0013, -0.052), (0, 1, 0), r=0.0022, mat=IRON)
    for (x, z, w) in ((0.0, -0.0475, 0.03), (-0.004, -0.0555, 0.022)):
        mb.box((x, y1 + 0.00143, z), (w, 0.0003, 0.0022), BLACK)
    # iron screws through both flanges into the barrel
    for k in range(4):
        a = math.pi / 4 + k * math.pi / 2
        for yy, ny in ((y1, 1), (y0, -1)):
            rivet(mb, (0.034 * math.cos(a), yy, 0.034 * math.sin(a)), (0, ny, 0), r=0.0034, mat=IRON)
    return [mb.build()]


# --- 3. compass -------------------------------------------------------------------------------------------------------

def _scrap_letter(mb, ch, centre_b, r, y, mat, h=0.0072, w=0.005, stroke=0.0011):
    """Raised capital N/E/S/W on a compass card at bearing centre_b (radians, from +Z toward +X), radius r; the
    letter's top points outward."""
    strokes = {"N": [((0, 0), (0, 7)), ((5, 0), (5, 7)), ((0, 7), (5, 0))],
               "E": [((0, 0), (0, 7)), ((0, 7), (5, 7)), ((0, 3.5), (4, 3.5)), ((0, 0), (5, 0))],
               "S": [((5, 7), (0, 7)), ((0, 7), (0, 3.5)), ((0, 3.5), (5, 3.5)), ((5, 3.5), (5, 0)), ((5, 0), (0, 0))],
               "W": [((0, 7), (1.2, 0)), ((1.2, 0), (2.5, 4.5)), ((2.5, 4.5), (3.8, 0)), ((3.8, 0), (5, 7))]}[ch]
    u_ax = Vector((math.cos(centre_b), 0.0, -math.sin(centre_b)))
    v_ax = Vector((math.sin(centre_b), 0.0, math.cos(centre_b)))
    c = v_ax * r + Vector((0.0, y, 0.0))
    for (u0, v0), (u1, v1) in strokes:
        p0 = c + u_ax * ((u0 - 2.5) / 5 * w) + v_ax * ((v0 - 3.5) / 7 * h)
        p1 = c + u_ax * ((u1 - 2.5) / 5 * w) + v_ax * ((v1 - 3.5) / 7 * h)
        d = (p1 - p0).normalized() * (stroke / 2)
        bar(mb, p0 - d, p1 + d, stroke, 0.0009, mat, up=(0, 1, 0))


@asset
def SM_Scrap_Compass():
    """Pass F: a ship's binnacle compass bowl. Turned brass bowl with a weighted foot and a filler plug, rolled bezel
    holding a domed glass over a cream card (raised rose with a red north point, N/E/S/W, ticks), a lubber line inside
    the bowl at +Z (the ship's head), and the gimbal ring on steel pivots, with its outer trunnions and a carrying eye."""
    mb = MB("SM_Scrap_Compass")
    s = 40
    yc = 0.0035                                      # card level
    prof = [(0.0, -0.031), (0.026, -0.031), (0.0292, -0.0293), (0.0305, -0.0262), (0.042, -0.0236), (0.056, -0.0192),
            (0.067, -0.0128), (0.0752, -0.0048), (0.0798, 0.0028), (0.0815, 0.0078), (0.0848, 0.0086), (0.0865, 0.0106),
            (0.0865, 0.0134), (0.0848, 0.0163), (0.0806, 0.0181), (0.0756, 0.0178), (0.0738, 0.0162), (0.0727, 0.0142),
            (0.0716, 0.0048), (0.0705, yc), (0.0, yc)]
    mb.lathe(prof, BRASS, segments=s, mats=[BRASS] * 16 + [BLACK, BLACK, BLACK, CREAM])
    mb.lathe([(0.0742, 0.0158), (0.062, 0.0236), (0.041, 0.0312), (0.0, 0.0347)], GAUGE_GLASS, segments=s)
    # card: eight-point rose (north red, the others half black), ticks, letters, pivot cap
    star = []
    for k in range(8):
        b = math.radians(45 * k)
        r_tip = 0.043 if k % 2 == 0 else 0.028
        star.append((r_tip * math.sin(b), r_tip * math.cos(b)))
        bi = b + math.radians(22.5)
        star.append((0.0065 * math.sin(bi), 0.0065 * math.cos(bi)))
    # star lies in the card plane: local XY of the prism -> Unity (x, z) via a -90 degree turn about X (local +Z -> +Y)
    card = trs((0, 0, 0), (-90, 0, 0))
    star_xy = [(x, -z) for x, z in star]
    tops = []
    for i in range(16):
        k = i // 2 if i % 2 == 0 else ((i + 1) // 2) % 8
        tops.append(RED if k == 0 else (BLACK if i % 2 == 0 else CREAM))
    _scrap_star_prism(mb, star_xy, yc - 0.0003, yc + 0.0006, BLACK, m=card, top_mats=tops, bottom=False)
    for k in range(32):
        b = math.radians(11.25 * k)
        r0 = 0.0555 if k % 8 == 0 else (0.0585 if k % 4 == 0 else 0.0612)
        r1 = 0.0665
        wd = 0.0016 if k % 8 == 0 else 0.0011
        rm = (r0 + r1) / 2
        mb.box((0, 0, 0), (wd, 0.0009, r1 - r0), BLACK, m=trs((math.sin(b) * rm, yc + 0.00015, math.cos(b) * rm), (0, 11.25 * k, 0)),
               faces=("+x", "-x", "+y", "+z", "-z"))
    for ch_, b in (("N", 0.0), ("E", 90.0), ("S", 180.0), ("W", 270.0)):
        _scrap_letter(mb, ch_, math.radians(b), 0.0495, yc + 0.00015, RED if ch_ == "N" else BLACK)
    mb.lathe([(0.0042, yc + 0.0003), (0.004, yc + 0.0014), (0.0028, yc + 0.0026), (0.0, yc + 0.0031)], BRASS, segments=12)
    bar(mb, (0, yc + 0.0018, 0.0715), (0, yc + 0.0104, 0.0724), 0.0012, 0.0012, BLACK, up=(0, 0, -1))
    # gimbal ring, its pads, the bowl's pivots (X) and the outer trunnions (Z)
    yp = 0.003
    mb.lathe([(0.0885, -0.002), (0.0955, -0.002), (0.0965, -0.001), (0.0965, 0.007), (0.0955, 0.008), (0.0885, 0.008),
              (0.0885, -0.002)], BRASS, segments=s)
    for sx in (-1, 1):
        mb.cylinder((sx * 0.0755, yp, 0), (sx * 0.0838, yp, 0), 0.0048, BRASS, segments=12)
        mb.cylinder((sx * 0.0872, yp, 0), (sx * 0.0975, yp, 0), 0.0058, BRASS, segments=12)
        mb.cylinder((sx * 0.08, yp, 0), (sx * 0.0985, yp, 0), 0.0021, IRON, segments=8)
        mb.lathe([(0.0035, 0.0), (0.0031, 0.0016), (0.0018, 0.0028), (0.0, 0.0032)], IRON, segments=10,
                 m=blib._frame((sx * 0.0973, yp, 0), (sx, 0, 0)))
    for sz in (-1, 1):
        mb.cylinder((0, yp, sz * 0.0872), (0, yp, sz * 0.0975), 0.0058, BRASS, segments=12)
    mb.cylinder((0, yp, -0.095), (0, yp, -0.1035), 0.0032, IRON, segments=10)
    mb.cylinder((0, yp, -0.0972), (0, yp, -0.0992), 0.0046, IRON, segments=10)
    mb.cylinder((0, yp, 0.095), (0, yp, 0.1045), 0.0032, IRON, segments=10)
    mb.torus((0, yp, 0.1137), (1, 0, 0), 0.0092, 0.0029, BRASS, seg_major=16, seg_minor=8)
    # filler plug on the bowl's flank
    b = math.radians(225)
    pos = Vector((math.sin(b) * 0.0711, -0.0088, math.cos(b) * 0.0711))
    nrm = Vector((math.sin(b) * 0.698, -0.716, math.cos(b) * 0.698)).normalized()
    mb.cylinder(pos - nrm * 0.002, pos + nrm * 0.0032, 0.0042, BRASS, segments=6)
    return [mb.build()]


# --- 4. pressure gauge ------------------------------------------------------------------------------------------------

@asset
def SM_Scrap_PressureGauge():
    """Pass F: a pressure gauge torn off its panel. Black enamel case with a domed back, blow-out disc and filler plug;
    turned brass bezel with a rolled lip and six screws; printed PRESSURE dial (dial_face) under a dark seat ring and a
    domed glass; tapered red pointer with a counterweight, stuck in the red. Three flange lugs with sheared bolts.
    Bottom stem: socket, hex, a gauge cock with a red lever, then an iron elbow and a broken pipe stub. The dial looks
    along -Z (toward the carrier); the stub runs back along +Z."""
    mb = MB("SM_Scrap_PressureGauge")
    flip = trs((0, 0, 0), (0, 180, 0))
    lz = flip @ trs((0, 0, 0), (90, 0, 0))           # lathe axis (local +Y) -> the dial's normal
    s = 48
    ro, ri, rf = 0.11, 0.093, 0.096
    mb.lathe([(0.0, -0.056), (0.05, -0.0548), (0.088, -0.0525), (0.0995, -0.0505), (0.1035, -0.0465), (0.1035, -0.002),
              (0.0, -0.002)], BLACK, segments=s, m=lz)
    mb.lathe([(ri, -0.004), (ro - 0.002, -0.004), (ro, -0.002), (ro, 0.012), (ro - 0.0015, 0.0185), (ro - 0.005, 0.0225),
              (ri + 0.006, 0.024), (ri + 0.002, 0.0225), (ri, 0.0195), (ri, -0.004)], BRASS, segments=s, m=lz)
    dial_face(mb, flip @ trs((0, 0, 0.004)), rf, DIAL_CELLS["Pressure"], seg=s)
    mb.lathe([(rf, 0.0045), (ri * 0.995, 0.0045), (ri * 0.995, 0.0095), (0.0885, 0.0042)], BLACK, segments=s, m=lz)
    mb.lathe([(0.0955, 0.02), (0.06, 0.0295), (0.0, 0.034)], GAUGE_GLASS, segments=s, m=lz)
    _scrap_needle(mb, 0.074, flip @ trs((0, 0, 0.004), (0, 0, -135.0 + 270.0 * 0.86)))
    for k in range(6):
        a = math.radians(30 + 60 * k)
        rivet(mb, flip @ Vector((0.102 * math.cos(a), 0.102 * math.sin(a), 0.0232)), flip.to_3x3() @ Vector((0, 0, 1)),
              r=0.0028, mat=IRON)
    # flange lugs with sheared bolts
    for a in (90, 210, 330):
        rot = trs((0, 0, 0), (0, 0, a - 90))
        tab = [(-0.009, 0.088), (0.009, 0.088)] + [(0.009 * math.cos(math.pi * k / 6), 0.115 + 0.009 * math.sin(math.pi * k / 6))
                                                   for k in range(7)]
        mb.prism(tab, 0.005, BLACK, m=flip @ rot @ trs((0, 0, -0.0495)))
        mb.cylinder((0, 0.115, -0.0447), (0, 0.115, -0.0405), 0.0055, IRON, segments=6, m=flip @ rot)
        mb.cylinder((0, 0.115, -0.0492), (0, 0.115, -0.0585), 0.0032, IRON, segments=8, m=flip @ rot)
    # filler plug on top and the blow-out disc on the back
    mb.lathe([(0.0065, -0.0015), (0.0065, 0.002), (0.005, 0.0042), (0.0, 0.005)], RUB, segments=12,
             m=flip @ trs((0, 0.1035, -0.022)))
    mb.lathe([(0.0, -0.001), (0.02, -0.001), (0.02, 0.0015), (0.017, 0.0022), (0.0, 0.0025)], RUB, segments=24,
             m=flip @ trs((0, 0, -0.0555), (-90, 0, 0)))
    # stem: socket, hex, gauge cock with a red lever, nipple, iron elbow and the broken pipe stub
    zc = -0.026
    mb.cylinder((0, -0.098, zc), (0, -0.1185, zc), 0.0135, BRASS, segments=16, m=flip)
    mb.lathe([(0.0, -0.1335), (0.0168, -0.1335), (0.0186, -0.132), (0.0186, -0.12), (0.0168, -0.1185), (0.0, -0.1185)],
             BRASS, segments=6, m=flip @ trs((0, 0, zc)))
    mb.lathe([(0.0, -0.168), (0.011, -0.168), (0.015, -0.164), (0.0165, -0.155), (0.0165, -0.146), (0.0145, -0.137),
              (0.012, -0.1333), (0.0, -0.1333)], BRASS, segments=16, m=flip @ trs((0, 0, zc)))
    mb.cylinder((0.0, -0.1505, zc), (0.0215, -0.1505, zc), 0.0072, BRASS, segments=12, m=flip)
    lev0, lev1 = flip @ Vector((0.0235, -0.1505, zc + 0.004)), flip @ Vector((0.0235, -0.1505, zc - 0.036))
    bar(mb, lev0, lev1, 0.0045, 0.009, RED, up=(0, 1, 0), bevel=0.0012)
    mb.cylinder((0.0215, -0.1505, zc), (0.027, -0.1505, zc), 0.0045, IRON, segments=6, m=flip)
    mb.cylinder((0, -0.1675, zc), (0, -0.1775, zc), 0.0098, BRASS, segments=16, m=flip)
    mb.tube([(0, -0.175, zc), (0, -0.191, zc), (0, -0.191, zc - 0.022)], 0.0128, IRON, segments=16, bend=0.0125,
            bend_steps=4, m=flip)
    mb.torus((0, -0.1765, zc), (0, 1, 0), 0.0128, 0.0016, IRON, seg_major=16, seg_minor=6, m=flip)
    mb.torus((0, -0.191, zc - 0.0205), (0, 0, 1), 0.0128, 0.0016, IRON, seg_major=16, seg_minor=6, m=flip)
    # pipe stub: hollow, its end torn into a jagged lip, dark inside
    seg, ro_p, ri_p, yp = 14, 0.0105, 0.0078, -0.191
    rng = random.Random(7)
    z_end = [-0.152 - rng.uniform(0.0, 0.009) for _ in range(seg)]
    z_end[3] -= 0.004
    z_end[9] += 0.003
    outer, inner_ = [], []
    for k in range(seg):
        a = 2 * math.pi * k / seg
        cx, cy = math.cos(a), math.sin(a)
        outer.append((Vector((ro_p * cx, yp + ro_p * cy, zc - 0.018)), Vector((ro_p * cx, yp + ro_p * cy, z_end[k]))))
        inner_.append((Vector((ri_p * cx, yp + ri_p * cy, z_end[k] + 0.0006)), Vector((ri_p * cx, yp + ri_p * cy, -0.13))))
    for k in range(seg):
        j = (k + 1) % seg
        a_mid = 2 * math.pi * (k + 0.5) / seg
        radial = Vector((math.cos(a_mid), math.sin(a_mid), 0.0))
        o0, o1, i0, i1 = outer[k], outer[j], inner_[k], inner_[j]
        mb.poly([tuple(flip @ p) for p in (o0[0], o1[0], o1[1], o0[1])], IRON, normal_u=tuple(flip.to_3x3() @ radial))
        mb.poly([tuple(flip @ p) for p in (i0[0], i1[0], i1[1], i0[1])], BLACK, normal_u=tuple(flip.to_3x3() @ -radial))
        mb.poly([tuple(flip @ p) for p in (o0[1], o1[1], i1[0], i0[0])], IRON, normal_u=tuple(flip.to_3x3() @ Vector((0, 0, -1))))
    mb.poly([tuple(flip @ i[1]) for i in inner_], BLACK, normal_u=tuple(flip.to_3x3() @ Vector((0, 0, -1))))
    return [mb.build()]


# --- 5. idol ----------------------------------------------------------------------------------------------------------

# lower body profile (y, r) from inside the plinth up into the hump; two flat carved bands (rows 4-7 and 10-13)
_IDOL_TORSO = [(-0.112, 0.07), (-0.1, 0.082), (-0.086, 0.0875), (-0.072, 0.0875), (-0.064, 0.0866), (-0.0625, 0.0888),
               (-0.0515, 0.0883), (-0.05, 0.0859), (-0.036, 0.0828), (-0.022, 0.0796), (-0.018, 0.0789), (-0.0165, 0.0811),
               (-0.0055, 0.0793), (-0.004, 0.0769), (0.012, 0.0712), (0.026, 0.06), (0.036, 0.04), (0.042, 0.0)]
_IDOL_BAND_TOPS = (5, 6, 11, 12)
_IDOL_HUMP_C = Vector((0.0, 0.05, 0.02))
_IDOL_HEAD_C = Vector((0.0, 0.047, -0.05))
# a blank patch of the printed dial atlas (inside the BALLAST dial, left of its centre): ivory, faintly luminous like
# old radium paint - the idol's milky eyes
_IDOL_EYE_UV = (0.815, 0.245)


def _idol_torso(phi, y):
    """Lower body at azimuth phi (0 = the front, toward -Z; +pi/2 = +X) and height y: squat haunches, elliptical,
    leaning forward, lumpy; the carved bands tilt up toward the back."""
    P = _IDOL_TORSO
    r = 0.0
    for (ya, ra), (yb, rb) in zip(P, P[1:]):
        if ya <= y <= yb:
            r = ra + (rb - ra) * (y - ya) / (yb - ya)
            break
    else:
        r = P[0][1] if y < P[0][0] else 0.0
    rr = r * (1.0 + 0.022 * math.sin(3 * phi + 37 * y) * math.sin(2 * phi - 23 * y + 0.5))
    s = min(1.0, max(0.0, (y + 0.05) / 0.1))
    tilt = 0.009 * -math.cos(phi) * (math.sin(math.pi * (y + 0.08) / 0.085) if -0.08 < y < 0.005 else 0.0)
    return Vector((rr * math.sin(phi), y + tilt, -0.86 * rr * math.cos(phi) - 0.016 * s * s))


def _idol_blob(c, rad, lon, lat, k):
    d_ = (math.cos(lat) * math.sin(lon), math.sin(lat), -math.cos(lat) * math.cos(lon))
    return c + Vector((rad[0] * d_[0], rad[1] * d_[1], rad[2] * d_[2])) * k


def _idol_dir(lon, lat):
    return Vector((math.cos(lat) * math.sin(lon), math.sin(lat), -math.cos(lat) * math.cos(lon)))


def _idol_hump(lon, lat):
    """Hulking back and shoulders rising above the head; drawn in at the front so the head sits under it."""
    d = _idol_dir(lon, lat)
    k = 1.0 - 0.38 * max(0.0, -d.z) ** 2 * max(0.0, 0.3 + d.y)
    k *= 1.0 + 0.1 * abs(d.x) ** 3 * max(0.0, d.y + 0.3)
    lumps = 0.06 * math.sin(3 * lon + 2 * lat) * math.sin(2 * lat - 2 * lon + 0.9)
    k *= 1.0 + lumps + 0.028 * math.sin(4 * lon - 3 * lat + 1.1)
    return _idol_blob(_IDOL_HUMP_C, (0.086, 0.068, 0.06), lon, lat, k)


def _idol_head(lon, lat):
    """Head under the hump, tipped back to look up: heavy brow shelf over the eyes, a full lower face for the
    tentacles, lumpy, furrowed."""
    d = _idol_dir(lon, lat)
    front = max(0.0, -d.z)
    k = 1.0 + 0.2 * math.exp(-((lat - 0.32) / 0.15) ** 2) * front ** 1.5
    k *= 1.0 + 0.1 * max(0.0, -d.y) * front
    k *= 1.0 - 0.05 * max(0.0, d.y) * (0.5 + 0.5 * math.cos(6 * lon))
    k *= 1.0 + 0.03 * math.sin(5 * lon + 4 * lat) * math.sin(4 * lat - 3 * lon + 0.7)
    p = Vector((0.054 * d.x, 0.047 * d.y, 0.05 * d.z)) * k
    t = math.radians(-4)
    return _IDOL_HEAD_C + Vector((p.x, p.y * math.cos(t) + p.z * math.sin(t), -p.y * math.sin(t) + p.z * math.cos(t)))


def _idol_surf(fn, a, b):
    """Point, outward normal and surface 'up' of fn(around, up) at (a, b)."""
    e = 1e-4
    p = fn(a, b)
    n = (fn(a, b + e) - fn(a, b - e)).cross(fn(a + e, b) - fn(a - e, b)).normalized()
    return p, n, (Vector((0, 1, 0)) - n * n.y).normalized()


def _idol_axes(right, n, up, sr, sn, su):
    """3x3 frame: local X = right, local Y = n (a lathe's axis), local Z = up, scaled. Right-handed for right = n x up."""
    return Matrix(((right.x * sr, n.x * sn, up.x * su), (right.y * sr, n.y * sn, up.y * su),
                   (right.z * sr, n.z * sn, up.z * su)))


def _idol_eye(mb, fn, a, b, s, kind, look=None, droop=0.0):
    """Eye set in a dark socket under a hooded upper lid (droop lowers it). kind: 'black' (a dark orb), 'milky' (an
    ivory ball whose black pupil is turned toward `look`) or 'glow' (a burning ball with a slit pupil)."""
    p, n, up = _idol_surf(fn, a, b)
    right = n.cross(up)
    _scrap_sphere(mb, p - n * (0.3 * s), 1.0, BLACK, seg=8, rows=4,
                  m=_idol_axes(right, n, up, 1.34 * s, 0.56 * s, 1.22 * s))           # socket
    c = p - n * (0.15 * s)
    before = set(mb.bm.faces)
    _scrap_sphere(mb, c, s, {"black": BLACK, "milky": FACE, "glow": BULB}[kind], seg=8, rows=4,
                  m=_idol_axes(right, n, up, 1, 1, 1))
    if kind == "milky":
        for f in set(mb.bm.faces) - before:
            for loop in f.loops:
                q = loop.vert.co
                rel = Vector((-q.x, q.z, -q.y)) - c
                loop[mb.uv].uv = (_IDOL_EYE_UV[0] + 0.012 * rel.dot(right) / s, _IDOL_EYE_UV[1] + 0.012 * rel.dot(up) / s)
    if kind != "black":
        g = (look - c).normalized()
        gu = (Vector((0, 1, 0)) - g * g.y).normalized()
        sp = s + 0.0003
        a1 = 0.5 if kind == "glow" else 0.36
        frame = Matrix.Translation(c) @ _idol_axes(g.cross(gu), g, gu, 0.3 if kind == "glow" else 1.0, 1.0, 1.0).to_4x4()
        mb.lathe([(s * math.sin(a1 + 0.05), s * math.cos(a1 + 0.05) - 0.0006), (sp * math.sin(a1), sp * math.cos(a1)),
                  (0.0, sp)], BLACK, segments=8, m=frame)                                     # pupil
    _scrap_sphere(mb, p + up * ((0.55 - droop) * s) - n * (0.05 * s), 1.0, VERD, seg=8, rows=4,
                  m=_idol_axes(right, n, up, 1.42 * s, 0.92 * s, 0.56 * s))           # hooded upper lid


def _idol_on(fn, a, b, r, lift=0.0):
    """Centre of a tentacle of radius r lying on surface fn at (a, b), raised by lift."""
    p, n, _up = _idol_surf(fn, a, b)
    return p + n * (0.55 * r + lift)


def _idol_tentacle(mb, knots, r0, r1, samples, power=1.2):
    """Tapered tentacle through 3D knots (Catmull-Rom); power > 1 keeps it thick for longer."""
    K = [knots[0]] + list(knots) + [knots[-1]]
    nseg = len(knots) - 1
    pts, radii = [], []
    for k in range(samples):
        u = k / (samples - 1) * nseg
        i = min(int(u), nseg - 1)
        t = u - i
        p0, p1, p2, p3 = K[i], K[i + 1], K[i + 2], K[i + 3]
        pts.append(0.5 * (2 * p1 + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t
                          + (3 * p1 - p0 - 3 * p2 + p3) * t * t * t))
        radii.append(r1 + (r0 - r1) * (1.0 - (k / (samples - 1)) ** power))
    _scrap_taper(mb, pts, radii, VERD, seg=8, caps=("flat", "dome"))


def _idol_latlong(mb, fn, n_lat, n_lon, mats=VERD):
    lats = [-math.pi / 2 + math.pi * k / n_lat for k in range(n_lat + 1)]
    H = [[fn(2 * math.pi * j / n_lon, la) for j in range(n_lon)] for la in lats]
    H[0] = [H[0][0]] * n_lon
    H[-1] = [H[-1][0]] * n_lon
    _scrap_grid(mb, H, mats, poles=(True, True))


@asset
def SM_Scrap_Idol():
    """Something that should not be down here: a squat, many-eyed verdigris figure.
    Pass F: crouched on a worn, chipped octagonal plinth carved with glyphs; a hulking hunched back rising over the
    head, which peers up from under it; eight eyes in dark sockets under heavy hooded lids - milky ones (a blank patch
    of the dial atlas: ivory, faintly luminous) whose pupils turn toward the carrier, two black orbs, the largest
    burning (BULB) with a slit pupil; a fringe of tentacles hanging from the face down the chest; arms coiling down
    round the haunches to curled tips on the plinth; two carved bands notched with glyphs and a knuckled spine on the
    back. The face looks along -Z, at whoever carries it."""
    mb = MB("SM_Scrap_Idol")
    rng = random.Random(13)
    # plinth: worn octagon (z squashed), scored line, glyph marks, chipped top edge
    cols = 16
    foot, chip = [], [rng.uniform(0.0, 0.0022) for _ in range(cols)]
    for j in range(cols):
        local = (2 * math.pi * j / cols) % (math.pi / 4) - math.pi / 8
        foot.append(0.093 * math.cos(math.pi / 8) / math.cos(local))
    for j, dd in ((2, 0.007), (3, 0.009)):
        chip[j] = dd

    def plinth(j, inset, y):
        phi = 2 * math.pi * j / cols
        rho = foot[j % cols] - inset
        return Vector((rho * math.sin(phi), y, -0.9 * rho * math.cos(phi)))

    rows = [[Vector((0.0, -0.14, 0.0))] * cols]
    for y, inset in ((-0.14, 0.004), (-0.1365, 0.0), (-0.1282, 0.0), (-0.1272, 0.0017), (-0.1258, 0.0017), (-0.1248, 0.0),
                     (-0.1148, 0.0)):
        rows.append([plinth(j, inset, y) for j in range(cols)])
    rows.append([plinth(j, 0.0045 + chip[j], -0.1095 - 0.6 * chip[j]) for j in range(cols)])
    rows.append([Vector((0.0, -0.108, 0.0))] * cols)
    _scrap_grid(mb, rows, lambda i, j: BRASS if i == 7 and chip[j] > 0.004 else (BLACK if i == 4 else VERD),
                poles=(True, True))
    for k in range(8):                                   # two glyphs on each face of the plinth
        p0, p1 = plinth(2 * k, 0.0, -0.12), plinth(2 * k + 2, 0.0, -0.12)
        side = (p1 - p0).normalized()
        out = side.cross(Vector((0, 1, 0))).normalized()
        if out.dot(p0 + p1) < 0:
            out = -out
        for f in (0.3, 0.7):
            g = rng.randrange(4)
            c = p0 + (p1 - p0) * f + out * 0.0002
            m = Matrix(((side.x, 0.0, out.x, c.x), (side.y, 1.0, out.y, c.y), (side.z, 0.0, out.z, c.z), (0, 0, 0, 1)))
            mb.box((0, 0.0, 0), (0.0018, 0.0085, 0.0024), VERD, m=m, faces=("+x", "-x", "+y", "-y", "+z"))
            if g == 0:
                mb.box((0.0022, 0.0034, 0), (0.0045, 0.0016, 0.0024), VERD, m=m, faces=("+x", "+y", "-y", "+z"))
            elif g == 1:
                mb.box((-0.0022, -0.0034, 0), (0.0045, 0.0016, 0.0024), VERD, m=m, faces=("-x", "+y", "-y", "+z"))
    # lower body with two notched bands; hunched back and shoulders; the head under it
    cols = 20
    G = []
    for i, (y, _r) in enumerate(_IDOL_TORSO):
        row = []
        for j in range(cols):
            p = _idol_torso(2 * math.pi * j / cols, y)
            if i in _IDOL_BAND_TOPS and j % 3 == (1 if i < 9 else 2):
                p = Vector((p.x * 0.976, p.y, p.z * 0.976))       # glyph notch cut into the band
            row.append(p)
        G.append(row)
    G[-1] = [G[-1][0]] * cols
    _scrap_grid(mb, G, VERD, poles=(False, True))
    _idol_latlong(mb, _idol_hump, 9, 18)
    _idol_latlong(mb, _idol_head, 10, 20)
    # eyes (lon, lat, size, kind, lid droop, gaze offset from the carrier)
    look = Vector((0.0, 0.15, -0.45))
    eyes = [(-0.26, 0.05, 0.0136, "glow", 0.04, (0, 0, 0)), (0.3, 0.14, 0.0106, "milky", 0.06, (0.05, 0, 0)),
            (-0.72, -0.05, 0.0086, "milky", 0.26, (0, 0, 0)), (0.05, 0.34, 0.0076, "milky", 0.0, (0, 0.15, 0)),
            (0.64, -0.08, 0.0082, "milky", 0.1, (0.4, -0.1, 0)), (-0.56, 0.35, 0.0066, "milky", 0.04, (-0.25, 0.1, 0)),
            (0.13, -0.1, 0.0062, "black", 0.0, None), (0.9, 0.22, 0.0058, "black", 0.06, None)]
    for lon, lat, s, kind, droop, off in eyes:
        _idol_eye(mb, _idol_head, lon, lat, s, kind, look + Vector(off) if off else None, droop=droop)
    # knuckled spine over the hump
    for lat, s in ((0.95, 0.0062), (0.62, 0.0078), (0.3, 0.0086), (-0.02, 0.008), (-0.34, 0.0068)):
        p, n, _up = _idol_surf(_idol_hump, math.pi, lat)
        _scrap_sphere(mb, p - n * (0.45 * s), s, VERD, seg=8, rows=4)
    # fringe of tentacles hanging from the lower face down the chest, tips curling
    for lon, lat, y_end, r0, sway, curl in ((-0.5, -0.42, -0.052, 0.0064, -1, 1), (-0.24, -0.52, -0.074, 0.0076, 1, -1),
                                            (0.02, -0.58, -0.088, 0.008, -1, 1), (0.27, -0.52, -0.07, 0.0074, 1, 1),
                                            (0.52, -0.42, -0.046, 0.0062, 1, -1)):
        phi = lon * 0.85
        root = _idol_on(_idol_head, lon, lat, r0)
        y0 = root.y - 0.022
        knots = [_idol_on(_idol_head, lon, lat + 0.3, r0, -0.01), root, root + Vector((0.0, -0.011, 0.003))]
        for f in (0.0, 0.5, 1.0):
            knots.append(_idol_on(_idol_torso, phi + sway * 0.1 * math.sin(math.pi * f), y0 + (y_end - y0) * f,
                                  r0 * (1 - 0.55 * f)))
        knots.append(_idol_on(_idol_torso, phi + curl * 0.14, y_end - 0.002, r0 * 0.35, 0.01))
        knots.append(_idol_on(_idol_torso, phi + curl * 0.17, y_end + 0.008, r0 * 0.3, 0.016))
        knots.append(_idol_on(_idol_torso, phi + curl * 0.1, y_end + 0.011, r0 * 0.3, 0.013))
        _idol_tentacle(mb, knots, r0, 0.0015, 11, power=1.0)
    # arms: from under the shoulders, coiling down round the haunches to curled tips on the plinth
    for sx, tw in ((1, 0.0), (-1, 0.07)):
        knots = [_idol_on(_idol_hump, sx * 1.5, 0.12, 0.0135, -0.03), _idol_on(_idol_hump, sx * 1.46, -0.2, 0.0135, -0.002),
                 _idol_on(_idol_hump, sx * 1.42, -0.45, 0.0135, 0.006)]
        for a, y, lift in ((1.42, -0.03, 0.019), (1.2, -0.06, 0.013), (0.92 + tw, -0.084, 0.003),
                           (0.64 + tw, -0.098, 0.002), (0.44 + tw, -0.1, 0.006), (0.3 + tw, -0.093, 0.016),
                           (0.38 + tw, -0.083, 0.02), (0.5 + tw, -0.088, 0.017)):
            knots.append(_idol_on(_idol_torso, sx * a, y, 0.0135 * 0.7, lift))
        _idol_tentacle(mb, knots, 0.0135, 0.002, 13, power=1.15)
    return [mb.build()]


# --- 6. storm lantern -------------------------------------------------------------------------------------------------

@asset
def SM_Scrap_Lantern():
    """Pass F: a ship's storm lantern. Brass fuel font with a rolled foot, bead and domed shoulder, knurled filler cap
    and wick-raiser knob; burner and wick inside a bulged glass globe; six-bar wire guard with two hoops; top collar
    and bell (sooty underneath) with a chimney under a vent hood; wire bail with a turned wooden grip. Pivot at the
    base, as before."""
    mb = MB("SM_Scrap_Lantern")
    s = 28
    mb.lathe([(0.0, 0.0), (0.079, 0.0), (0.0838, 0.0016), (0.086, 0.0055), (0.086, 0.0092), (0.0835, 0.0124), (0.0798, 0.0145),
              (0.0798, 0.0372), (0.0818, 0.0388), (0.0818, 0.0425), (0.079, 0.0442), (0.071, 0.0492), (0.058, 0.0538),
              (0.0475, 0.0558), (0.0468, 0.0655), (0.0503, 0.0668), (0.0503, 0.0715), (0.0462, 0.073), (0.031, 0.0732),
              (0.024, 0.0785), (0.0175, 0.0845), (0.011, 0.0862), (0.0, 0.0866)], BRASS, segments=s)
    mb.box((0, 0.0878, 0), (0.014, 0.004, 0.0028), BLACK)                                   # wick
    mb.lathe([(0.0486, 0.0692), (0.0562, 0.08), (0.0655, 0.0985), (0.0708, 0.1215), (0.0702, 0.1455), (0.0638, 0.1675),
              (0.0536, 0.1845), (0.0452, 0.1955)], GLASS, segments=s)                      # globe
    top = [(0.0, 0.192), (0.0475, 0.192), (0.0535, 0.1948), (0.0552, 0.199), (0.0552, 0.2035), (0.0528, 0.2068), (0.0475, 0.2085),
           (0.0428, 0.2155), (0.0352, 0.2262), (0.0268, 0.2345), (0.0222, 0.2392), (0.0222, 0.2625), (0.0246, 0.2638),
           (0.0246, 0.2668), (0.0185, 0.2672), (0.0185, 0.2425), (0.0, 0.2425)]
    mb.lathe(top, BRASS, segments=24, mats=[BLACK] + [BRASS] * 13 + [BLACK, BLACK])
    mb.lathe([(0.0, 0.2712), (0.0305, 0.2712), (0.0335, 0.2728), (0.0322, 0.2758), (0.0225, 0.2832), (0.011, 0.2878), (0.0, 0.289)],
             BRASS, segments=20, mats=[BLACK] + [BRASS] * 5)
    for k in range(3):
        a = 2 * math.pi * k / 3 + 0.3
        mb.cylinder((0.0215 * math.cos(a), 0.2655, 0.0215 * math.sin(a)), (0.0215 * math.cos(a), 0.2718, 0.0215 * math.sin(a)),
                    0.0016, BRASS, segments=8)
    # wire guard
    guard = [(0.0795, 0.0395), (0.0838, 0.052), (0.0855, 0.085), (0.0866, 0.12), (0.0838, 0.153), (0.0752, 0.177),
             (0.0535, 0.2005)]
    for k in range(6):
        a = math.radians(30 + 60 * k)
        mb.tube([(r * math.cos(a), y, r * math.sin(a)) for r, y in guard], 0.0028, BRASS, segments=8)
    mb.torus((0, 0.098, 0), (0, 1, 0), 0.0861, 0.0026, BRASS, seg_major=32, seg_minor=5)
    mb.torus((0, 0.15, 0), (0, 1, 0), 0.0843, 0.0026, BRASS, seg_major=32, seg_minor=5)
    # filler cap (knurled) on the shoulder, wick-raiser knob under the globe
    a = math.radians(-60)
    knurl = [((0.0088 if k % 2 == 0 else 0.008) * math.cos(math.pi * k / 12),
              (0.0088 if k % 2 == 0 else 0.008) * math.sin(math.pi * k / 12)) for k in range(24)]
    capm = trs((0.064 * math.cos(a), 0.049, 0.064 * math.sin(a)), (-90, 0, 0))
    _scrap_star_prism(mb, knurl, 0.0, 0.0115, BRASS, m=capm)
    mb.lathe([(0.0075, 0.0605), (0.006, 0.0632), (0.0032, 0.0648), (0.0, 0.0652)], BRASS, segments=12,
             m=trs((0.064 * math.cos(a), 0.0, 0.064 * math.sin(a))))
    a = math.radians(200)
    d = Vector((math.cos(a), 0.0, math.sin(a)))
    mb.cylinder(d * 0.044 + Vector((0, 0.062, 0)), d * 0.0665 + Vector((0, 0.062, 0)), 0.0019, BRASS, segments=8)
    mb.cylinder(d * 0.0665 + Vector((0, 0.062, 0)), d * 0.0695 + Vector((0, 0.062, 0)), 0.0088, BRASS, segments=12)
    # bail: ears on the collar, wire arch, wooden grip on the crown of the arch
    for sx in (-1, 1):
        mb.cylinder((sx * 0.0535, 0.2015, 0), (sx * 0.0645, 0.2015, 0), 0.0032, BRASS, segments=10)
        mb.torus((sx * 0.062, 0.2015, 0), (1, 0, 0), 0.0045, 0.0018, BRASS, seg_major=8, seg_minor=6)

    def arch(t):
        return Vector((0.062 * math.cos(t), 0.206 + 0.128 * math.sin(t) ** 0.6, 0.0))

    mb.tube([arch(math.pi * k / 16) for k in range(17)], 0.0026, BRASS, segments=8)
    grip = [arch(math.radians(68 + 44 * k / 8)) for k in range(9)]
    _scrap_taper(mb, grip, [0.0046 + 0.0034 * math.sin(math.pi * k / 8) for k in range(9)], WOOD, seg=12,
                 caps=("dome", "dome"))
    return [mb.build()]


# ----------------------------------------------------------------------------------------------------------------------
# The Sunken Chapel's own pieces (milestone 2): a gilt chalice, a thurible on its chains and the lectern's brass eagle,
# the one heavy, two-handed piece. Pivot at the base, like the lantern; read in the carry pose with -Z toward the eye.
# ----------------------------------------------------------------------------------------------------------------------

def _feather(mb, root, tip, side, up, width, thick, mat):
    """One flat, pointed feather from root to tip: a thin slab, widest two thirds out, closing to a point."""
    root, tip, side, up = Vector(root), Vector(tip), Vector(side).normalized(), Vector(up).normalized()
    mid = root + (tip - root) * 0.68
    h, w0, w1 = up * (thick * 0.5), side * (width * 0.32), side * (width * 0.5)
    outline = [root - w0, mid - w1, tip, mid + w1, root + w0]
    top = [p + h for p in outline]
    bottom = [p - h for p in outline]
    mb.poly([tuple(p) for p in top], mat, normal_u=tuple(up))
    mb.poly([tuple(p) for p in reversed(bottom)], mat, normal_u=tuple(-up))
    centre = sum(outline, Vector()) / len(outline)
    for i in range(len(outline)):
        j = (i + 1) % len(outline)
        quad = [top[i], top[j], bottom[j], bottom[i]]
        mid_e = (outline[i] + outline[j]) * 0.5
        mb.poly([tuple(p) for p in quad], mat, normal_u=tuple((mid_e - centre).normalized()))


@asset
def SM_Scrap_Chalice():
    """A silver-gilt chalice: a stepped, domed foot with a verdigris crust underneath, a knop set with six glass stones on
    a slim stem, and a deep bell-shaped cup with an engraved band under the lip, gilt still bright inside."""
    mb = MB("SM_Scrap_Chalice")
    s = 32
    foot = [(0.0, 0.0), (0.066, 0.0), (0.07, 0.003), (0.07, 0.008), (0.064, 0.011), (0.06, 0.016), (0.05, 0.026), (0.036, 0.036),
            (0.022, 0.046), (0.013, 0.056)]
    mb.lathe(foot, BRASS, segments=s, mats=[VERD] + [BRASS] * (len(foot) - 2))
    stem = [(0.013, 0.056), (0.0115, 0.07), (0.016, 0.074), (0.026, 0.082), (0.028, 0.088), (0.026, 0.094), (0.016, 0.102),
            (0.011, 0.107), (0.011, 0.118), (0.016, 0.121)]
    mb.lathe(stem, BRASS, segments=24)
    for k in range(6):                                  # the knop's stones
        a = 2 * math.pi * k / 6
        _scrap_sphere(mb, (0.0275 * math.cos(a), 0.088, 0.0275 * math.sin(a)), 0.0048, GLASS, seg=8, rows=4)
    cup = [(0.016, 0.121), (0.03, 0.126), (0.042, 0.136), (0.05, 0.152), (0.054, 0.172), (0.056, 0.192), (0.058, 0.208),
           (0.06, 0.214), (0.0575, 0.215), (0.0535, 0.208), (0.0515, 0.19), (0.0485, 0.166), (0.042, 0.146), (0.03, 0.134),
           (0.0, 0.13)]
    mb.lathe(cup, BRASS, segments=s)
    mb.torus((0, 0.196, 0), (0, 1, 0), 0.0565, 0.0016, BRASS, seg_major=32, seg_minor=4)       # the engraved band
    mb.torus((0, 0.188, 0), (0, 1, 0), 0.0558, 0.0012, BRASS, seg_major=32, seg_minor=4)
    return [mb.build()]


@asset
def SM_Scrap_Thurible():
    """A censer on three chains: a footed bowl, a domed lid pierced in rows (the holes black) under a spire, three lugs
    and three chains up to a top plate and its ring. Pivot at the base."""
    mb = MB("SM_Scrap_Thurible")
    s = 28
    bowl = [(0.0, 0.0), (0.035, 0.0), (0.038, 0.004), (0.034, 0.012), (0.03, 0.02), (0.046, 0.03), (0.06, 0.046), (0.067, 0.062),
            (0.071, 0.071), (0.071, 0.077), (0.0, 0.077)]
    mb.lathe(bowl, BRASS, segments=s, mats=[VERD, VERD] + [BRASS] * (len(bowl) - 3))
    lid = [(0.0, 0.078), (0.068, 0.078), (0.066, 0.086), (0.06, 0.1), (0.05, 0.116), (0.036, 0.13), (0.022, 0.14), (0.016, 0.146),
           (0.019, 0.152), (0.012, 0.158), (0.009, 0.176), (0.004, 0.19), (0.0, 0.196)]
    mb.lathe(lid, BRASS, segments=s)
    # Piercings: rows of small dark lozenges standing just proud of the dome.
    for row, (y, r, n) in enumerate(((0.092, 0.0635, 14), (0.107, 0.055, 12), (0.122, 0.0435, 10))):
        for k in range(n):
            a = 2 * math.pi * (k + 0.5 * (row % 2)) / n
            nrm = Vector((math.cos(a), 0.55, math.sin(a))).normalized()
            c = Vector((r * math.cos(a), y, r * math.sin(a))) + nrm * 0.0012
            side = Vector((-math.sin(a), 0.0, math.cos(a)))
            up = side.cross(nrm).normalized()
            q = [c + side * 0.0035 + up * 0.005, c - side * 0.0035 + up * 0.005, c - side * 0.0035 - up * 0.005, c + side * 0.0035 - up * 0.005]
            mb.poly([tuple(p) for p in q], BLACK, normal_u=tuple(nrm))
    top_y = 0.42
    mb.lathe([(0.0, top_y), (0.03, top_y), (0.032, top_y + 0.006), (0.024, top_y + 0.012), (0.0, top_y + 0.014)], BRASS, segments=20)
    mb.torus((0, top_y + 0.04, 0), (1, 0, 0), 0.022, 0.004, BRASS, seg_major=16, seg_minor=5)        # the hanging ring
    mb.cylinder((0, top_y + 0.012, 0), (0, top_y + 0.02, 0), 0.006, BRASS, segments=8)
    for k in range(3):
        a = 2 * math.pi * k / 3 + 0.4
        lug = Vector((0.074 * math.cos(a), 0.072, 0.074 * math.sin(a)))
        mb.torus(tuple(lug), (math.sin(a), 0.0, -math.cos(a)), 0.006, 0.0022, BRASS, seg_major=10, seg_minor=4)
        anchor_top = Vector((0.026 * math.cos(a), top_y, 0.026 * math.sin(a)))
        sag = (lug + anchor_top) * 0.5 + Vector((0.006 * math.cos(a), 0.0, 0.006 * math.sin(a)))
        chain(mb, [tuple(lug + Vector((0, 0.008, 0))), tuple(sag), tuple(anchor_top)], link=0.022, wire=0.0026, mat=BRASS, res=(6, 4))
    return [mb.build()]


@asset
def SM_Scrap_LecternEagle():
    """The lectern's eagle, broken off its column: a brass eagle with its wings spread level to carry the Book, gripping
    a banded globe on the stub of the column. Feathered wings and tail, a hooked beak and black eyes; verdigris thick on
    the globe's underside and under the wings, the brass worn bright where hands have held it. About 0.76 m across and
    32 kg: the chapel's heavy, two-handed piece. Pivot at the base of the stub; the beak looks along -Z."""
    mb = MB("SM_Scrap_LecternEagle")
    fwd = -1.0                                           # the face looks along -Z, at whoever carries it
    # the column's stub with its flange, broken off below
    mb.lathe([(0.0, 0.0), (0.03, 0.0), (0.033, 0.004), (0.031, 0.012), (0.027, 0.02), (0.027, 0.05), (0.036, 0.056), (0.04, 0.064),
              (0.032, 0.07), (0.0, 0.072)], BRASS, segments=20, mats=[VERD, VERD] + [BRASS] * 7)
    for k in range(5):                                   # the break: torn lips of metal round the bottom
        a = 2 * math.pi * k / 5 + 0.3
        mb.box((0.029 * math.cos(a), 0.004, 0.029 * math.sin(a)), (0.012, 0.009, 0.008), VERD, m=trs((0, 0, 0), (0, -math.degrees(a), 0)))
    # the globe: verdigris below, brass above, an equator band and a meridian
    gy, gr = 0.165, 0.098
    rows = 8
    prof = [(gr * math.sin(math.pi * k / rows), gy - gr * math.cos(math.pi * k / rows)) for k in range(rows + 1)]
    prof[0], prof[-1] = (0.0, gy - gr), (0.0, gy + gr)
    mb.lathe(prof, BRASS, segments=24, mats=[VERD] * 3 + [BRASS] * 5)
    mb.torus((0, gy, 0), (0, 1, 0), gr + 0.002, 0.0045, BRASS, seg_major=32, seg_minor=5)
    mb.torus((0, gy, 0), (1, 0, 0), gr + 0.002, 0.0035, BRASS, seg_major=32, seg_minor=5)
    # body: an ellipsoid along the beak line, the breast lifted
    by = 0.322
    body = Matrix(((0.078, 0.0, 0.0), (0.0, 0.0, -0.068), (0.0, 0.19 * fwd, 0.0)))
    _scrap_sphere(mb, (0.0, by, 0.005), 1.0, BRASS, seg=16, rows=10, m=body)
    _scrap_taper(mb, [(0.0, by + 0.03, 0.11 * fwd), (0.0, by + 0.075, 0.165 * fwd), (0.0, by + 0.098, 0.19 * fwd)], [0.052, 0.042, 0.036],
                 BRASS, seg=14, caps=(None, None))
    # head, brow, eyes and the hooked beak
    head = Matrix(((0.04, 0.0, 0.0), (0.0, 0.0, -0.038), (0.0, 0.05 * fwd, 0.0)))
    hc = Vector((0.0, by + 0.108, 0.205 * fwd))
    _scrap_sphere(mb, tuple(hc), 1.0, BRASS, seg=14, rows=8, m=head)
    for sx in (-1, 1):
        mb.box(tuple(hc + Vector((sx * 0.022, 0.018, 0.022 * fwd))), (0.022, 0.008, 0.03), BRASS, bevel=0.002,
               m=trs((0, 0, 0), (0, sx * 18, sx * -12)))
        _scrap_sphere(mb, tuple(hc + Vector((sx * 0.031, 0.008, 0.024 * fwd))), 0.0075, BLACK, seg=8, rows=4)
    beak = [hc + Vector((0.0, -0.002, 0.042 * fwd)), hc + Vector((0.0, -0.004, 0.068 * fwd)), hc + Vector((0.0, -0.016, 0.087 * fwd)),
            hc + Vector((0.0, -0.033, 0.088 * fwd))]
    _scrap_taper(mb, [tuple(p) for p in beak], [0.018, 0.013, 0.0075, 0.002], BRASS, seg=10, caps=("flat", None))
    # wings, level and spread: a covert slab from the shoulder, then primaries fanning from the wrist and secondaries
    # along the trailing edge, each feather a pointed slab; verdigris under them
    up = Vector((0.0, 1.0, 0.0))
    for sx in (-1, 1):
        shoulder = Vector((sx * 0.062, by + 0.03, 0.02 * fwd))
        wrist = Vector((sx * 0.235, by + 0.055, 0.01 * fwd))
        side = Vector((0.0, 0.0, 1.0))
        _feather(mb, shoulder + Vector((0, 0, -0.035 * fwd)), wrist + Vector((sx * 0.025, 0.0, -0.01 * fwd)), side, up, 0.16, 0.022, BRASS)
        _feather(mb, shoulder + Vector((0, -0.012, -0.035 * fwd)), wrist + Vector((sx * 0.025, -0.012, -0.01 * fwd)), side, up, 0.15, 0.004, VERD)
        for k in range(7):                                  # primaries: spread from the wrist, sweeping back
            ang = math.radians(-34 + 12 * k)
            length = 0.2 - 0.014 * abs(k - 3)
            d = Vector((sx * math.cos(ang), 0.012 + 0.006 * k, -math.sin(ang) * fwd))
            root = wrist + Vector((0.0, 0.004 * k, 0.012 * k * -fwd))
            sd = Vector((0.0, 1.0, 0.0)).cross(d).normalized()
            _feather(mb, root, root + d * length, sd, up, 0.038, 0.008, BRASS)
        for k in range(6):                                  # secondaries along the trailing edge
            f = (k + 0.5) / 6
            root = shoulder.lerp(wrist, f) + Vector((0.0, -0.004, 0.035 * -fwd))
            d = Vector((sx * 0.25, -0.05, 1.0 * -fwd)).normalized()
            sd = Vector((0.0, 1.0, 0.0)).cross(d).normalized()
            _feather(mb, root, root + d * (0.085 - 0.004 * k), sd, up, 0.042, 0.007, BRASS)
        for k in range(5):                                  # coverts: a row of short scallops over the arm
            f = (k + 0.5) / 5
            root = shoulder.lerp(wrist, f) + Vector((0.0, 0.013, 0.02 * fwd))
            d = Vector((sx * 0.15, 0.0, 1.0 * -fwd)).normalized()
            sd = Vector((0.0, 1.0, 0.0)).cross(d).normalized()
            _feather(mb, root, root + d * 0.05, sd, up, 0.036, 0.006, BRASS)
    # tail fan, and the talons gripping the globe
    for k in range(7):
        ang = math.radians(-30 + 10 * k)
        root = Vector((0.0, by - 0.01, 0.15 * -fwd))
        d = Vector((math.sin(ang), -0.32, math.cos(ang) * -fwd)).normalized()
        sd = Vector((0.0, 1.0, 0.0)).cross(d).normalized()
        _feather(mb, root, root + d * 0.13, sd, Vector((0, 1, 0.3)), 0.04, 0.007, BRASS)
    for sx in (-1, 1):
        ankle = Vector((sx * 0.034, by - 0.055, 0.0))
        _scrap_taper(mb, [tuple(ankle + Vector((0, 0.03, 0))), tuple(ankle)], [0.016, 0.013], BRASS, seg=8, caps=(None, None))
        for k, ang in enumerate((-35.0, 0.0, 35.0, 180.0)):
            a = math.radians(ang)
            d = Vector((math.sin(a) * 0.6 + sx * 0.25, 0.0, math.cos(a) * fwd)).normalized()
            pts = [ankle + d * (0.012 * t) + Vector((0.0, -0.022 * t * t, 0.0)) for t in range(4)]
            _scrap_taper(mb, [tuple(p) for p in pts], [0.007, 0.006, 0.0045, 0.002], BRASS, seg=6, caps=(None, None))
    return [mb.build()]


@asset
def SM_Diver_BeltLamp():
    """The diver's hand lamp, clipped to the belt on a short lanyard (animation pass: secondary motion). Pivot at the
    clip; the lamp hangs along -Y, lens down. DiverBeltLamp swings it as a damped pendulum."""
    mb = MB("SM_Diver_BeltLamp")
    mb.torus((0, -0.004, 0), (0, 0, 1), 0.011, 0.0028, BRASS, seg_major=12, seg_minor=5)          # snap clip
    mb.box((0, -0.036, 0), (0.014, 0.052, 0.004), LEATHER, bevel=0.0015)                          # lanyard
    mb.torus((0, -0.066, 0), (0, 0, 1), 0.009, 0.0025, BRASS, seg_major=10, seg_minor=4)         # lanyard ring
    top, bottom = -0.074, -0.205
    mb.lathe([(0, top), (0.018, top), (0.026, top - 0.008), (0.03, top - 0.022), (0.03, bottom + 0.016), (0.034, bottom + 0.012),
              (0.034, bottom + 0.004), (0, bottom + 0.004)], BRASS, segments=16)
    mb.cylinder((0, bottom + 0.004, 0), (0, bottom - 0.002, 0), 0.03, GLASS, segments=16)          # lens, facing down
    mb.ring((0, bottom + 0.002, 0), (0, 1, 0), 0.036, 0.029, 0.008, RUB, segments=16)               # rubber bezel
    for k in range(4):                                                                              # guard bars
        a = math.pi / 4 + k * math.pi / 2
        x, z = 0.0335 * math.cos(a), 0.0335 * math.sin(a)
        mb.cylinder((x, top - 0.02, z), (x, bottom + 0.01, z), 0.0028, BRASS, segments=5)
    mb.box((0.0, top - 0.06, 0.033), (0.012, 0.018, 0.008), BLACK, bevel=0.002)                     # switch
    return [mb.build()]


@asset
def SM_Flare():
    """Milestone 4: a magnesium hand flare, struck and tossed. Lying on its side along +Z with the pivot under its middle:
    a red waxed-paper tube with a cream band, the black striker cap on the -Z end and, on the +Z end, the child 'Tip':
    the composition that burns (Unity drives its emission, and hangs the flare's light just off it)."""
    r, half = 0.0135, 0.12
    mb = MB("SM_Flare")
    mb.cylinder((0, r, -half + 0.02), (0, r, half - 0.016), r, RED, segments=12)
    mb.cylinder((0, r, -0.03), (0, r, 0.025), r * 1.03, CREAM, segments=12, caps=False)                  # the printed band
    mb.cylinder((0, r * 1.05, -half), (0, r * 1.05, -half + 0.024), r * 1.05, BLACK, segments=12)       # striker cap
    mb.ring((0, r * 1.05, -half + 0.024), (0, 0, 1), r * 1.08, r * 0.95, 0.004, BLACK, segments=12)     # the cap's lip
    flare = mb.build()
    tp = MB("Tip")
    tp.cylinder((0, r, half - 0.016), (0, r, half), r * 0.92, REDBULB, segments=12, radius1=r * 0.7)
    tip = tp.build(weighted=False)
    tip.parent = flare
    return [flare, tip]


def main():
    blib.reset_scene()
    wanted = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    x_cursor = 0.0
    for name, fn in BUILT.items():
        if wanted and name not in wanted:
            continue
        objs = fn()
        roots = [o for o in objs if o.parent is None]
        blib.export_fbx(os.path.join(OUT, name + ".fbx"), roots)
        render_objs = [o for o in objs if not o.name.endswith("_COL")]
        print(f"ASSET {name} tris={blib.tri_count(render_objs)}")
        for o in roots:
            o.location.x -= x_cursor
            if o.name.endswith("_COL"):
                o.hide_render = True
                o.display_type = "WIRE"
        x_cursor += 14.0 if "Crane" in name else 4.0
    if not wanted:
        blib.save_blend("Props")


main()
