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


@asset
def SM_Prop_SalvageCounter():
    """3 m service counter facing +Z (customer side). Clerk side at -Z. Scale on the left, drop chute on the right."""
    mb = MB("SM_Prop_SalvageCounter")
    L, Hc, D = 3.0, 1.05, 0.8
    mb.box((0, Hc / 2, 0), (L, Hc, D), IRON, bevel=0.02, mats={"+z": GREEN})
    mb.box((0, Hc + 0.03, 0.02), (L + 0.1, 0.06, D + 0.12), WOOD, bevel=0.015)
    for x in (-1.0, 0.0, 1.0):
        mb.box((x, Hc / 2, D / 2 + 0.02), (0.08, Hc - 0.1, 0.04), BRASS, bevel=0.01)
    mb.box((0, 0.08, D / 2 + 0.02), (L, 0.16, 0.05), BLACK)
    # brass grille with service window
    gx0, gx1, gy0, gy1 = -L / 2, L / 2, Hc + 0.06, Hc + 1.25
    mb.box((0, gy1, -0.25), (L, 0.08, 0.06), BRASS, bevel=0.01)
    for i in range(31):
        x = gx0 + 0.05 + i * (L - 0.1) / 30
        if -0.45 < x < 0.45:
            mb.cylinder((x, gy0 + 0.75, -0.25), (x, gy1, -0.25), 0.008, BRASS, segments=5, caps=False)
        else:
            mb.cylinder((x, gy0, -0.25), (x, gy1, -0.25), 0.008, BRASS, segments=5, caps=False)
    mb.box((0, gy0 + 0.75, -0.25), (0.95, 0.05, 0.06), BRASS, bevel=0.01)
    for x in (gx0, gx1):
        mb.box((x, (gy0 + gy1) / 2, -0.25), (0.06, gy1 - gy0, 0.06), BRASS, bevel=0.01)
    # platform scale (left)
    sx = -0.95
    mb.box((sx, Hc + 0.1, 0.12), (0.5, 0.06, 0.4), BRASS, bevel=0.012)
    mb.cylinder((sx, Hc + 0.06, 0.12), (sx, Hc + 0.13, 0.12), 0.06, IRON, segments=10)
    mb.box((sx, Hc + 0.45, -0.08), (0.08, 0.7, 0.06), IRON, bevel=0.01)
    gauge(mb, (sx, Hc + 0.8, -0.05), (0, 0, 0), 0.16)
    # bell, ledger, lamp
    mb.lathe([(0, 0.0), (0.06, 0.0), (0.06, 0.012), (0.045, 0.03), (0.035, 0.07), (0.01, 0.08), (0, 0.09)], BRASS, segments=14, m=trs((0.25, Hc + 0.06, 0.2)))
    mb.box((0.65, Hc + 0.09, 0.05), (0.4, 0.06, 0.3), LEATHER, bevel=0.01)
    mb.box((0.65, Hc + 0.125, 0.05), (0.37, 0.012, 0.27), CREAM)
    # drop chute (right)
    mb.box((1.15, Hc + 0.15, 0.1), (0.5, 0.3, 0.4), IRON, bevel=0.02)
    mb.box((1.15, Hc + 0.31, 0.1), (0.36, 0.02, 0.28), BLACK)
    mb.box((1.15, Hc + 0.15, 0.31), (0.36, 0.08, 0.02), HAZ)
    counter = mb.build()
    n = needle("Needle", (sx, Hc + 0.8, -0.02), (0, 0, 0), 0.12)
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


@asset
def SM_Prop_UpgradeBench():
    """Workbench (2.4 m) against a wall at -Z, with tool board, vise and an engine assembly on a stand."""
    mb = MB("SM_Prop_UpgradeBench")
    L, Hb, D = 2.4, 0.95, 0.85
    mb.box((0, Hb - 0.04, 0), (L, 0.08, D), WOOD, bevel=0.015)
    for x in (-L / 2 + 0.08, L / 2 - 0.08):
        for z in (-D / 2 + 0.08, D / 2 - 0.08):
            mb.box((x, (Hb - 0.08) / 2, z), (0.08, Hb - 0.08, 0.08), IRON, bevel=0.01)
    mb.box((0, 0.25, 0), (L - 0.1, 0.04, D - 0.1), IRON)
    mb.box((0, 0.28, 0), (L - 0.3, 0.02, D - 0.3), GRATE)
    # tool board
    mb.box((0, Hb + 0.75, -D / 2 + 0.02), (L, 1.4, 0.04), WOOD)
    mb.box((0, Hb + 1.47, -D / 2 + 0.03), (L + 0.06, 0.06, 0.07), BRASS)
    rng = random.Random(3)
    for i in range(9):
        x = -1.0 + i * 0.25
        y = Hb + 0.55 + rng.random() * 0.6
        kind = i % 3
        if kind == 0:   # wrench
            mb.box((x, y, -D / 2 + 0.06), (0.03, 0.32, 0.015), IRON)
            mb.torus((x, y + 0.17, -D / 2 + 0.06), (0, 0, 1), 0.035, 0.012, IRON, seg_major=10, seg_minor=4)
        elif kind == 1:  # hammer
            mb.box((x, y, -D / 2 + 0.06), (0.03, 0.3, 0.02), WOOD)
            mb.box((x, y + 0.15, -D / 2 + 0.06), (0.12, 0.05, 0.04), IRON)
        else:            # screwdriver
            mb.cylinder((x, y - 0.1, -D / 2 + 0.06), (x, y + 0.02, -D / 2 + 0.06), 0.018, RED, segments=6)
            mb.cylinder((x, y + 0.02, -D / 2 + 0.06), (x, y + 0.18, -D / 2 + 0.06), 0.006, IRON, segments=5)
    # vise
    mb.box((L / 2 - 0.25, Hb + 0.08, D / 2 - 0.15), (0.18, 0.16, 0.22), GREEN, bevel=0.015)
    mb.box((L / 2 - 0.25, Hb + 0.12, D / 2 + 0.0), (0.18, 0.12, 0.06), GREEN, bevel=0.01)
    mb.cylinder((L / 2 - 0.25, Hb + 0.1, D / 2 + 0.03), (L / 2 - 0.25, Hb + 0.1, D / 2 + 0.18), 0.012, IRON, segments=6)
    # engine assembly on the bench: housing + gear + pipes
    ex = -0.35
    mb.lathe([(0, 0), (0.2, 0), (0.22, 0.04), (0.22, 0.32), (0.18, 0.36), (0, 0.36)], VERD, segments=18, m=trs((ex, Hb, 0.05), (0, 0, 90), 1.0))
    gear_poly = []
    for k in range(32):
        a = 2 * math.pi * k / 32
        rr = 0.17 if (k // 2) % 2 == 0 else 0.14
        gear_poly.append((rr * math.cos(a), rr * math.sin(a)))
    mb.prism(gear_poly, 0.04, BRASS, m=trs((ex - 0.02, Hb + 0.2, 0.05), (0, 90, 0)))
    # Feed pipe from the housing over to the bench top (it floated in the air beside the housing: static scan).
    mb.tube([(ex - 0.15, Hb + 0.2, 0.05), (ex + 0.05, Hb + 0.42, 0.08), (ex + 0.3, Hb + 0.03, 0.2)], 0.03, BRASS, segments=8, bend=0.08)
    col = MB("SM_Prop_UpgradeBench_COL")
    col.box((0, Hb / 2, 0), (L, Hb, D), IRON)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Prop_ExpeditionBoard():
    """Wall chart in a brass frame (wall at -Z) with a slanted chart table in front. Chart child is the map quad."""
    mb = MB("SM_Prop_ExpeditionBoard")
    Wb, Hb = 2.2, 1.5
    mb.box((0, 1.85, 0.0), (Wb + 0.16, Hb + 0.16, 0.05), WOOD, bevel=0.01)
    for (cx, cy, w, h) in ((0, 1.85 + Hb / 2 + 0.06, Wb + 0.2, 0.06), (0, 1.85 - Hb / 2 - 0.06, Wb + 0.2, 0.06),
                           (-Wb / 2 - 0.06, 1.85, 0.06, Hb + 0.2), (Wb / 2 + 0.06, 1.85, 0.06, Hb + 0.2)):
        mb.box((cx, cy, 0.04), (w, h, 0.05), BRASS, bevel=0.01)
    mb.poly([(-Wb / 2, 1.85 - Hb / 2, 0.03), (Wb / 2, 1.85 - Hb / 2, 0.03), (Wb / 2, 1.85 + Hb / 2, 0.03), (-Wb / 2, 1.85 + Hb / 2, 0.03)],
            CHART, normal_u=(0, 0, 1), uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
    rng = random.Random(9)
    for i in range(6):       # pinned notes
        x = -Wb / 2 + 0.15 + rng.random() * (Wb - 0.3)
        y = 1.85 - Hb / 2 + 0.15 + rng.random() * (Hb - 0.3)
        mb.box((x, y, 0.035), (0.16, 0.2, 0.004), CREAM)
        mb.cylinder((x, y + 0.08, 0.035), (x, y + 0.08, 0.05), 0.01, RED, segments=6)
    # chart table
    mb.box((0, 0.42, 0.75), (1.4, 0.84, 0.7), WOOD, bevel=0.02)
    top = trs((0, 0.9, 0.75), (12, 0, 0))   # far edge raised so the chart faces whoever stands at +Z
    mb.box((0, 0, 0), (1.5, 0.06, 0.8), WOOD, bevel=0.015, m=top)
    mb.poly([(-0.65, 0.032, 0.33), (0.65, 0.032, 0.33), (0.65, 0.032, -0.33), (-0.65, 0.032, -0.33)], CHART,
            normal_u=(0, 1, 0), uvs=[(0.1, 0.1), (0.9, 0.1), (0.9, 0.9), (0.1, 0.9)], m=top)
    mb.cylinder((0.45, 1.0, 0.85), (0.45, 1.03, 0.85), 0.07, BRASS, segments=14)   # compass
    mb.tube([(-0.3, 0.98, 0.7), (-0.2, 1.05, 0.72), (-0.1, 0.98, 0.74)], 0.006, BRASS, segments=4)  # dividers
    col = MB("SM_Prop_ExpeditionBoard_COL")
    col.box((0, 0.5, 0.75), (1.5, 1.0, 0.8), IRON)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Prop_DockClamp():
    """Hydraulic docking clamp mounted at the pool edge (base at origin), arm reaching toward +Z. Child 'Arm' pivots."""
    mb = MB("SM_Prop_DockClamp")
    mb.box((0, 0.15, 0), (0.9, 0.3, 0.9), IRON, bevel=0.04)
    mb.cylinder((0, 0.3, 0), (0, 0.9, 0), 0.22, OCHRE, segments=14)
    mb.box((0, 0.95, 0), (0.6, 0.18, 0.5), OCHRE, bevel=0.03)
    base = mb.build()
    arm = MB("Arm")
    arm.box((0, 0, 0.9), (0.28, 0.28, 1.9), OCHRE, bevel=0.03)
    arm.box((0, -0.12, 1.85), (0.6, 0.5, 0.18), IRON, bevel=0.03)
    arm.box((0, -0.12, 1.96), (0.5, 0.42, 0.06), RUB, bevel=0.02)
    arm.cylinder((-0.2, 0.18, 0.2), (-0.2, 0.18, 1.4), 0.07, BRASS, segments=10)
    arm.cylinder((0.2, 0.18, 0.2), (0.2, 0.18, 1.4), 0.07, BRASS, segments=10)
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
    mb = MB("SM_Prop_Crate_Metal")
    w, h, d = 1.2, 0.7, 0.8
    mb.box((0, h / 2, 0), (w, h, d), GREEN, bevel=0.03)
    for x in (-0.4, 0.0, 0.4):
        mb.box((x, h / 2, 0), (0.06, h + 0.02, d + 0.02), IRON, bevel=0.01)
    for sx in (-1, 1):
        # Side handle on two welded brackets (it used to float 1.5 cm off the face: playtest LV-002).
        for zz in (-0.13, 0.13):
            mb.box((sx * (w / 2 + 0.012), h * 0.6, zz), (0.03, 0.06, 0.04), IRON, bevel=0.004)
        mb.tube([(sx * (w / 2 + 0.02), h * 0.6, -0.13), (sx * (w / 2 + 0.09), h * 0.62, 0.0), (sx * (w / 2 + 0.02), h * 0.6, 0.13)], 0.015, BRASS, segments=8)
    mb.box((0, h * 0.5, d / 2 + 0.011), (0.5, 0.18, 0.004), HAZ)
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
    mb = MB("SM_Prop_GasTank")
    mb.lathe([(0, 0.0), (0.2, 0.0), (0.24, 0.05), (0.24, 1.2), (0.2, 1.32), (0.1, 1.38), (0, 1.39)], GREEN, segments=18)
    mb.lathe([(0.24, 1.0), (0.25, 1.0), (0.25, 1.06), (0.24, 1.06)], BRASS, segments=18)
    mb.cylinder((0, 1.38, 0), (0, 1.5, 0), 0.04, BRASS, segments=8)
    # Handwheel on a hub with three spokes (the ring used to float above the stem: LV-006).
    mb.cylinder((0, 1.49, 0), (0, 1.54, 0), 0.022, BRASS, segments=8)
    for k in range(3):
        a = k * 2 * math.pi / 3
        mb.cylinder((0, 1.52, 0), (0.058 * math.cos(a), 1.52, 0.058 * math.sin(a)), 0.007, RED, segments=4)
    mb.torus((0, 1.52, 0), (0, 1, 0), 0.06, 0.012, RED, seg_major=16, seg_minor=5)
    mb.cylinder((0, 1.45, 0), (0.12, 1.45, 0), 0.02, BRASS, segments=6)
    return [mb.build()]


@asset
def SM_Prop_Locker():
    mb = MB("SM_Prop_Locker")
    w, h, d = 0.62, 1.95, 0.5
    mb.box((0, h / 2, 0), (w, h, d), GREEN, bevel=0.02)
    mb.box((0, h / 2, d / 2 + 0.01), (w - 0.06, h - 0.08, 0.02), GREEN, bevel=0.008)
    for i in range(5):
        mb.box((0, h - 0.25 - i * 0.05, d / 2 + 0.025), (0.3, 0.012, 0.01), BLACK)
    mb.box((w / 2 - 0.08, h * 0.55, d / 2 + 0.035), (0.03, 0.18, 0.03), BRASS, bevel=0.005)
    mb.box((0, h * 0.8, d / 2 + 0.022), (0.16, 0.06, 0.004), CREAM)
    return [mb.build()]


@asset
def SM_Prop_Locker_Forced():
    """Storytelling variant: door wrenched open and buckled, claw-like dents."""
    mb = MB("SM_Prop_Locker_Forced")
    w, h, d = 0.62, 1.95, 0.5
    mb.box((0, h / 2, -0.02), (w, h, d - 0.04), GREEN, bevel=0.02, faces=("-z", "+x", "-x", "+y", "-y"))
    mb.box((0, h / 2, -d / 2 + 0.03), (w - 0.06, h - 0.06, 0.02), BLACK)
    for y in (0.5, 1.2):
        mb.box((0, y, -0.02), (w - 0.06, 0.02, d - 0.1), GREEN)
    m = trs((-w / 2, 0, d / 2), (0, -118, 4))
    mb.box((w / 2 - 0.02, h / 2, 0.0), (w - 0.06, h - 0.08, 0.02), GREEN, bevel=0.008, m=m)
    for k in range(3):   # gouges
        mb.box((0.2 + k * 0.06, 1.15 - k * 0.05, 0.015), (0.012, 0.5, 0.012), BLACK, m=m @ trs((0, 0, 0), (0, 0, 12)))
    return [mb.build()]


@asset
def SM_Prop_Shelf():
    mb = MB("SM_Prop_Shelf")
    w, h, d = 1.2, 1.8, 0.45
    for x in (-w / 2, w / 2):
        for z in (-d / 2, d / 2):
            mb.box((x, h / 2, z), (0.04, h, 0.04), IRON)
    for y in (0.1, 0.65, 1.2, 1.75):
        mb.box((0, y, 0), (w, 0.03, d), IRON, bevel=0.005)
        mb.box((0, y + 0.02, d / 2 - 0.01), (w, 0.04, 0.01), BRASS)
    rng = random.Random(4)
    # Stock stands on the plank tops (plank centre + half thickness); it hovered 2 cm above them (LV-007).
    for y in (0.1, 0.65, 1.2):
        x = -w / 2 + 0.1
        while x < w / 2 - 0.15:
            bw = 0.12 + rng.random() * 0.18
            bh = 0.1 + rng.random() * 0.3
            mat = rng.choice([CREAM, GREEN, WOOD, RED, BRASS])
            mb.box((x + bw / 2, y + 0.015 + bh / 2, -0.02), (bw, bh, 0.25 + rng.random() * 0.1), mat, bevel=0.01)
            x += bw + 0.03
    return [mb.build()]


@asset
def SM_Prop_Chair():
    mb = MB("SM_Prop_Chair")
    for x in (-0.2, 0.2):
        for z in (-0.2, 0.2):
            mb.cylinder((x, 0, z), (x, 0.45, z), 0.018, IRON, segments=6)
    mb.box((0, 0.47, 0), (0.46, 0.04, 0.46), WOOD, bevel=0.01)
    for x in (-0.2, 0.2):
        mb.cylinder((x, 0.47, -0.21), (x, 0.95, -0.24), 0.016, IRON, segments=6)
    mb.box((0, 0.82, -0.24), (0.44, 0.16, 0.03), WOOD, bevel=0.008)
    return [mb.build()]


@asset
def SM_Prop_Table():
    mb = MB("SM_Prop_Table")
    mb.box((0, 0.74, 0), (1.8, 0.05, 0.8), WOOD, bevel=0.012)
    for x in (-0.8, 0.8):
        mb.box((x, 0.37, 0), (0.06, 0.72, 0.6), IRON, bevel=0.01)
        mb.box((x, 0.03, 0), (0.1, 0.06, 0.75), IRON, bevel=0.01)
    mb.box((0, 0.2, 0), (1.55, 0.04, 0.06), IRON)
    return [mb.build()]


@asset
def SM_Prop_Mug():
    mb = MB("SM_Prop_Mug")
    mb.lathe([(0, 0.0), (0.04, 0.0), (0.042, 0.09), (0.036, 0.09), (0.034, 0.012), (0, 0.012)], CREAM, segments=14)
    mb.torus((0.045, 0.05, 0), (0, 0, 1), 0.022, 0.005, CREAM, seg_major=10, seg_minor=4)
    return [mb.build()]


@asset
def SM_Prop_Bunk():
    mb = MB("SM_Prop_Bunk")
    L, Wd = 2.0, 0.8
    for y in (0.35, 1.3):
        mb.box((0, y, 0), (L, 0.06, Wd), IRON, bevel=0.01)
        mb.box((0, y + 0.1, 0), (L - 0.1, 0.14, Wd - 0.08), LEATHER, bevel=0.04)
        mb.box((L / 2 - 0.3, y + 0.21, 0), (0.45, 0.1, Wd - 0.2), CREAM, bevel=0.04)
    for x in (-L / 2, L / 2):
        for z in (-Wd / 2, Wd / 2):
            mb.box((x, 0.9, z), (0.05, 1.8, 0.05), IRON)
    mb.tube([(-L / 2, 1.65, Wd / 2), (L / 2, 1.65, Wd / 2)], 0.018, BRASS, segments=6)
    return [mb.build()]


@asset
def SM_Prop_Toolbox():
    mb = MB("SM_Prop_Toolbox")
    mb.box((0, 0.11, 0), (0.5, 0.22, 0.24), RED, bevel=0.02)
    mb.box((0, 0.23, 0), (0.5, 0.03, 0.24), RED, bevel=0.01)
    mb.tube([(-0.12, 0.25, 0), (-0.1, 0.32, 0), (0.1, 0.32, 0), (0.12, 0.25, 0)], 0.012, BLACK, segments=5, bend=0.03)
    mb.box((0, 0.17, 0.125), (0.08, 0.04, 0.01), BRASS)
    return [mb.build()]


@asset
def SM_Prop_Bollard():
    mb = MB("SM_Prop_Bollard")
    mb.box((0, 0.04, 0), (0.5, 0.08, 0.5), IRON, bevel=0.02)
    mb.lathe([(0, 0.08), (0.14, 0.08), (0.12, 0.3), (0.13, 0.4), (0.2, 0.44), (0.2, 0.5), (0, 0.5)], BLACK, segments=16)
    return [mb.build()]


@asset
def SM_Prop_ScrapPile():
    mb = MB("SM_Prop_ScrapPile")
    rng = random.Random(21)
    mats = [IRON, GREEN, BRASS, RED, OCHRE, RUB]
    for i in range(16):
        x, z = rng.uniform(-0.7, 0.7), rng.uniform(-0.5, 0.5)
        y = rng.uniform(0.05, 0.35) * (1 - (x * x + z * z))
        rot = (rng.uniform(-40, 40), rng.uniform(0, 360), rng.uniform(-40, 40))
        k = rng.random()
        if k < 0.45:
            mb.box((0, 0, 0), (rng.uniform(0.15, 0.5), rng.uniform(0.05, 0.2), rng.uniform(0.1, 0.4)), rng.choice(mats), bevel=0.01, m=trs((x, y + 0.1, z), rot))
        elif k < 0.8:
            mb.cylinder((-0.3, 0, 0), (0.3, 0, 0), rng.uniform(0.03, 0.08), rng.choice(mats), segments=8, m=trs((x, y + 0.08, z), rot))
        else:
            mb.torus((0, 0, 0), (0, 1, 0), 0.15, 0.03, RUB, seg_major=12, seg_minor=5, m=trs((x, y + 0.05, z), rot))
    return [mb.build()]


# ----------------------------------------------------------------------------------------------------------------------
# Scrap pickups (small, hand-held; pivot at the visual center so they sit nicely in hands and on shelves)
# ----------------------------------------------------------------------------------------------------------------------

@asset
def SM_Scrap_BrassGear():
    mb = MB("SM_Scrap_BrassGear")
    pts = []
    for k in range(48):
        a = 2 * math.pi * k / 48
        rr = 0.16 if (k // 2) % 2 == 0 else 0.135
        pts.append((rr * math.cos(a), rr * math.sin(a)))
    mb.prism(pts, 0.04, BRASS, m=trs((0, 0, -0.02)))
    mb.cylinder((0, 0, -0.035), (0, 0, 0.035), 0.04, VERD, segments=12)
    return [mb.build()]


@asset
def SM_Scrap_CopperCoil():
    mb = MB("SM_Scrap_CopperCoil")
    pts = [(0.09 * math.cos(t), -0.12 + 0.24 * t / (10 * math.pi), 0.09 * math.sin(t)) for t in [i * 0.35 for i in range(int(10 * math.pi / 0.35))]]
    mb.tube(pts, 0.012, VERD, segments=6)
    mb.cylinder((0, -0.14, 0), (0, 0.14, 0), 0.06, WOOD, segments=10)
    return [mb.build()]


@asset
def SM_Scrap_Compass():
    mb = MB("SM_Scrap_Compass")
    mb.lathe([(0, -0.03), (0.09, -0.03), (0.1, -0.015), (0.1, 0.02), (0.085, 0.03), (0, 0.03)], BRASS, segments=20)
    mb.cylinder((0, 0.028, 0), (0, 0.031, 0), 0.082, FACE, segments=20)
    mb.box((0, 0.034, 0), (0.012, 0.004, 0.13), RED)
    mb.torus((0, 0.0, 0.105), (1, 0, 0), 0.018, 0.005, BRASS, seg_major=10, seg_minor=4)
    return [mb.build()]


@asset
def SM_Scrap_PressureGauge():
    mb = MB("SM_Scrap_PressureGauge")
    gauge(mb, (0, 0, 0), (0, 0, 0), 0.11)
    mb.lathe([(0.11, -0.06), (0.11, 0.0)], BRASS, segments=20)
    mb.cylinder((0, -0.11, -0.03), (0, -0.2, -0.03), 0.02, BRASS, segments=8)
    mb.box((0, -0.06, 0.03), (0.01, 0.07, 0.004), RED)
    return [mb.build()]


@asset
def SM_Scrap_Idol():
    """Something that should not be down here: a squat, many-eyed verdigris figure."""
    mb = MB("SM_Scrap_Idol")
    mb.lathe([(0, 0.0), (0.08, 0.0), (0.1, 0.05), (0.07, 0.12), (0.09, 0.18), (0.08, 0.24), (0.05, 0.28), (0, 0.29)], VERD, segments=14, m=trs((0, -0.14, 0)))
    rng = random.Random(13)
    for i in range(7):
        a = rng.uniform(-1.2, 1.2)
        y = rng.uniform(0.0, 0.12)
        mb.cylinder((0.0, 0, 0), (0, 0, 0.02), 0.012, BULB if i == 0 else BRASS, segments=6, m=trs((0.075 * math.sin(a), y, 0.075 * math.cos(a)), (0, math.degrees(a), 0)))
    for s in (-1, 1):
        mb.tube([(s * 0.06, 0.02, 0.02), (s * 0.12, -0.04, 0.05), (s * 0.1, -0.12, 0.06)], 0.015, VERD, segments=5, bend=0.03)
    return [mb.build()]


@asset
def SM_Scrap_Lantern():
    mb = MB("SM_Scrap_Lantern")
    mb.lathe([(0, 0.0), (0.09, 0.0), (0.09, 0.03), (0, 0.03)], BRASS, segments=12)
    mb.lathe([(0, 0.03), (0.07, 0.035), (0.08, 0.12), (0.06, 0.2), (0, 0.21)], GLASS, segments=12)
    for k in range(4):
        a = k * math.pi / 2 + math.pi / 4
        mb.cylinder((0.085 * math.cos(a), 0.03, 0.085 * math.sin(a)), (0.075 * math.cos(a), 0.21, 0.075 * math.sin(a)), 0.006, BRASS, segments=4)
    mb.lathe([(0, 0.2), (0.08, 0.2), (0.06, 0.25), (0.02, 0.27), (0, 0.28)], BRASS, segments=12)
    mb.torus((0, 0.31, 0), (0, 0, 1), 0.04, 0.006, BRASS, seg_major=10, seg_minor=4)
    return [mb.build()]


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
