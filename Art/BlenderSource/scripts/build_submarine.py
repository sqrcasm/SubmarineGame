"""Explorer-class salvage submarine: original design. Pass D2 (StyleGuide.md "Hadal Industrial"): dark steel-grey hull
over oxide anti-fouling, faded international-orange sail and planes, welded seams, a faired sail with an open bridge,
foil-section planes, a ducted five-blade bronze propeller, caged lamps, deck rails and a stowed salvage manipulator.

Run: blender -b --factory-startup -P build_submarine.py
Output: Assets/Art/Submarine/Explorer/SM_Sub_Explorer.fbx, Art/BlenderSource/Submarine.blend, previews in previews/

Sub-local Unity space: origin on the hull axis, +Z forward (bow), +Y up, +X starboard. Interior deck top at y = -0.8,
so docking the sub with its origin 0.8 m above a walkway puts the deck flush with the walkway.

Hierarchy (Unity names):
  SM_Sub_Explorer
    Exterior (Exterior_LOD0/1/2)       -> LODGroup created by the importer
    Hatch_Outer, Propeller, BowPlanes, Rudder, Spotlight           (animated parts, pivots on their hinge/axle)
    Interior
      Int_Cockpit, Int_Crew, Int_Mid, Int_Cargo, Int_Engine       (culling zones)
      Door_AirlockInner, Door_Engine, Needle_*, Lever_*, Switch_Lights, Screen_Sonar, Lamp_* (annunciator lenses)
    InteriorCollision/Col_*_COL                                   (static proxy collision, imported as MeshColliders)
    Anchors (empties): Light_*, Anchor_*, Seat_*
"""
import math
import os
import random
import sys

from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blib  # noqa: E402
import sub_parts as parts  # noqa: E402
from blib import (MB, anchor, bridge, circle, mesh_at, opening_jambs, rounded_top_outline, set_unity_transform,  # noqa: E402
                  trs)

OUT = os.path.join(blib.ROOT, "Assets", "Art", "Submarine", "Explorer")
IRON, BRASS, VERD, GRATE, TREAD = "M_Kit_IronPlate", "M_Kit_Brass", "M_Kit_Verdigris", "M_Kit_Grate", "M_Kit_TreadPlate"
BLACK, GREEN, OCHRE, RED, CREAM = "M_Kit_PaintBlack", "M_Kit_PaintGreen", "M_Kit_PaintOchre", "M_Kit_PaintRed", "M_Kit_PaintCream"
HAZ, RUB, GLASS, WOOD, LEATHER = "M_Kit_Hazard", "M_Kit_Rubber", "M_Kit_Glass", "M_Kit_Wood", "M_Kit_Leather"
BULB, TEAL, AMBER, REDBULB, FACE, CHART, LENS = ("M_Emit_Tungsten", "M_Emit_Teal", "M_Emit_Amber", "M_Emit_Red", "M_Gauge_Face",
                                                  "M_Prop_Chart", "M_Sub_HeadlightLens")
blib.MAT_TEX["M_Prop_Chart"] = ("Props/T_Prop_Chart_BC", "Kit/T_Kit_Paint_N", "Kit/T_Kit_Paint_MAS")
blib.FLAT["M_Sub_HeadlightLens"] = ((1.0, 0.95, 0.85), 0.0, 0.1, 10.0)
blib.MAT_TEX["M_Sub_Hull"] = "Kit/T_Kit_IronPlate"
blib.FLAT["M_Gauge_Air"] = blib.FLAT["M_Gauge_Face"]   # milestone 3: the air dials' own texture (build_gauges.py -- air)
RESERVE_JEWEL = "M_Lamp_JewelRed"                         # milestone 3: the air gauge's reserve jewel, dark red glass
blib.FLAT[RESERVE_JEWEL] = ((0.3, 0.04, 0.03), 0.0, 0.12, 0.0)
blib.TILE["M_Sub_Hull"] = (4.0, 4.0)
HULL = "M_Sub_Hull"
ORANGE, ANTIF, DECAL = "M_Sub_PaintOrange", "M_Sub_AntiFouling", "M_Decal_Grime"
blib.FLAT["M_Decal_Grime"] = ((0.3, 0.16, 0.08), 0.0, 0.7, 0.0)
blib.TILE["M_Sub_AntiFouling"] = (4.0, 4.0)
blib.FLAT["M_Sub_PaintOrange"] = ((0.56, 0.29, 0.17), 0.0, 0.55, 0.0)
blib.FLAT["M_Sub_AntiFouling"] = ((0.25, 0.1, 0.08), 0.0, 0.6, 0.0)
blib.FLAT["M_Sub_NavRed"] = ((1.0, 0.1, 0.05), 0.0, 0.3, 6.0)
blib.FLAT["M_Sub_NavGreen"] = ((0.1, 1.0, 0.3), 0.0, 0.3, 6.0)

# ----------------------------------------------------------------------------------------------------------------------
# Dimensions
# ----------------------------------------------------------------------------------------------------------------------
R_OUT, R_IN = 2.5, 2.35
FLOOR = -0.8
Z_CYL_A, Z_CYL_B = -8.0, 7.5          # cylindrical pressure hull
Z_DOME = 9.6                          # dome frame plane
R_DOME = 1.3
STERN = [(0.5, -11.6), (0.85, -11.35), (1.4, -10.9), (1.9, -10.3), (2.25, -9.6), (2.44, -8.8), (2.5, -8.0)]
DOOR = dict(z0=-0.4, z1=1.0, y0=FLOOR, y1=1.4)  # outer airlock hatch, port side
PORTHOLES = [(-1, 4.2), (-1, 5.9), (1, 4.0), (1, 0.3), (-1, -3.2), (1, -3.2), (-1, -5.0), (1, -5.0)]  # (side, z)
PORT_Y, PORT_HALF = 0.55, 0.27
# B1 moved aft from 7.5 (playtest PT-001): the seat started 0.15 m in front of the bulkhead, so the cockpit could not be
# walked into and a pilot who stood up was trapped beside the seat. The walkway behind the seat is now 1.1 m deep.
B1, B2, B3, B4, B5 = 6.55, 2.6, -1.4, -6.5, -9.4
B1_DOOR = (1.6, 2.25, 0.5)    # cockpit doorway (width, height, corner radius), widened from 1.3 m
ZONES = {"Cockpit": (B1, 10.95), "Crew": (B2, B1), "Mid": (B3, B2), "Cargo": (B4, B3), "Engine": (B5, B4)}
# (the ring frames are FRAMES, with the interior detail below)
CARGO_RAIL_T, CARGO_RAIL_R = 56.0, 2.168     # hand rails over the cargo racks: theta, radius (clear of the frames)
CARGO_WINCH_Z = (B4 + B3) / 2 - 0.35         # over the aft half of the cargo hatch, clear of the lamps and frames


def theta_for_y(y, r, side):
    return side * math.degrees(math.acos(max(-1.0, min(1.0, y / r))))


DOOR_T0 = theta_for_y(DOOR["y0"], R_OUT, -1)   # ~ -108.7 (bottom edge)
DOOR_T1 = theta_for_y(DOOR["y1"], R_OUT, -1)   # ~ -55.9 (top edge, hinge side)
if DOOR_T0 > DOOR_T1:
    DOOR_T0, DOOR_T1 = DOOR_T1, DOOR_T0


def port_rect(side, z):
    tc = theta_for_y(PORT_Y, R_OUT, side)
    dt = math.degrees(PORT_HALF / R_OUT)
    return (z - PORT_HALF, z + PORT_HALF, tc - dt, tc + dt)


CUTOUTS = [(DOOR["z0"], DOOR["z1"], DOOR_T0, DOOR_T1)] + [port_rect(s, z) for s, z in PORTHOLES]


def r_out_at(z):
    if Z_CYL_A <= z <= Z_CYL_B:
        return R_OUT
    if z > Z_CYL_B:
        s = min(1.0, (z - Z_CYL_B) / (Z_DOME - Z_CYL_B))
        return R_OUT - 1.0 * s ** 1.35
    for (r0, z0), (r1, z1) in zip(STERN, STERN[1:]):
        if z0 <= z <= z1:
            return r0 + (r1 - r0) * (z - z0) / (z1 - z0)
    return STERN[0][0]


def r_in_at(z):
    return r_out_at(z) - 0.15


def hp(r, t, z):
    """Hull point: theta in degrees from +Y toward +X (port is negative)."""
    a = math.radians(t)
    return (r * math.sin(a), r * math.cos(a), z)


def radial(t):
    a = math.radians(t)
    return (math.sin(a), math.cos(a), 0.0)


def tangential(t):
    a = math.radians(t)
    return (math.cos(a), -math.sin(a), 0.0)


def in_cutout(zc, tc, cuts):
    for z0, z1, t0, t1 in cuts:
        if z0 <= zc <= z1 and t0 <= tc <= t1:
            return True
    return False


def norm_t(t):
    while t >= 180.0:
        t -= 360.0
    while t < -180.0:
        t += 360.0
    return t


def theta_list(seg, cuts, extra=()):
    ts = {round(-180.0 + 360.0 * i / seg, 4) for i in range(seg)}
    for z0, z1, t0, t1 in cuts:
        ts.add(round(t0, 4))
        ts.add(round(t1, 4))
    for t in extra:
        ts.add(round(t, 4))
    return sorted(ts)


def z_list(za, zb, step, cuts, extra=()):
    zs = {round(za, 4), round(zb, 4)}
    n = max(1, int(math.ceil((zb - za) / step)))
    for i in range(1, n):
        zs.add(round(za + (zb - za) * i / n, 4))
    for z0, z1, t0, t1 in cuts:
        for z in (z0, z1):
            if za < z < zb:
                zs.add(round(z, 4))
    for z in extra:
        if za < z < zb:
            zs.add(round(z, 4))
    return sorted(zs)


def hull_grid(mb, mat, r, zs, ts, cuts=(), inward=False, t_range=None, mat_fn=None):
    """Cylindrical surface over (z, theta). t_range=(t0, t1) builds an open patch instead of a closed ring.
    mat_fn(theta, z) picks a material per face (the two-tone exterior)."""
    tu, tv = mb.tile(mat)
    closed = t_range is None
    if not closed:
        ts = [t for t in ts if t_range[0] - 1e-6 <= t <= t_range[1] + 1e-6]
    vert = {}

    def V(i, j):
        if (i, j) not in vert:
            vert[(i, j)] = mb.bm.verts.new(blib.u2b(hp(r, ts[j], zs[i])))
        return vert[(i, j)]

    nt = len(ts)
    for i in range(len(zs) - 1):
        for j in range(nt if closed else nt - 1):
            j2 = (j + 1) % nt
            t0 = ts[j]
            t1 = ts[j2] if j2 > j else ts[j2] + 360.0
            tc = norm_t((t0 + t1) / 2)
            zc = (zs[i] + zs[i + 1]) / 2
            if in_cutout(zc, tc, cuts):
                continue
            n = radial(tc)
            if inward:
                n = tuple(-c for c in n)
            u0 = math.radians(t0) * r / tu
            u1 = math.radians(t1) * r / tu
            uvs = [(u0, zs[i] / tv), (u1, zs[i] / tv), (u1, zs[i + 1] / tv), (u0, zs[i + 1] / tv)]
            mb.face([V(i, j), V(i, j2), V(i + 1, j2), V(i + 1, j)], mat_fn(tc, zc) if mat_fn else mat, n, uvs)


def cut_jambs(mb, mat, cut, ts, r_a, r_b, outward=False, m=None):
    """Surfaces lining a cutout between radii r_a (outer) and r_b (inner). outward=True for the edges of a solid patch."""
    flip = -1 if outward else 1
    mm = m if m is not None else blib.IDENTITY
    z0, z1, t0, t1 = cut
    inside = [t for t in ts if t0 - 1e-6 <= t <= t1 + 1e-6]
    for t, sgn in ((t0, 1), (t1, -1)):
        n = tuple(c * sgn * flip for c in tangential(t))
        mb.poly([hp(r_a, t, z0), hp(r_a, t, z1), hp(r_b, t, z1), hp(r_b, t, z0)], mat, normal_u=n, m=mm)
    for z, nz in ((z0, 1), (z1, -1)):
        for k in range(len(inside) - 1):
            ta, tb = inside[k], inside[k + 1]
            mb.poly([hp(r_a, ta, z), hp(r_a, tb, z), hp(r_b, tb, z), hp(r_b, ta, z)], mat, normal_u=(0, 0, nz * flip), m=mm)


def zframe():
    return trs((0, 0, 0), (90, 0, 0))   # lathe frame: local Y -> +Z, angle a == theta - 90


def arc_lathe(mb, profile, mat, t0, t1, segments, m=None):
    mb.lathe(profile, mat, segments=segments, m=m or zframe(), a0=math.radians(t0 - 90.0), a1=math.radians(t1 - 90.0))


def porthole_ring(mb, side, z, r_surface, outer=True, segments=20):
    t = theta_for_y(PORT_Y, R_OUT, side)
    n = radial(t)
    c = hp(r_surface + (0.03 if outer else -0.02), t, z)
    if outer:
        mb.ring(c, n, 0.42, 0.24, 0.1, HULL, segments=segments)
        mb.ring(tuple(c[i] + n[i] * 0.055 for i in range(3)), n, 0.3, 0.255, 0.02, RUB, segments=segments)
    else:
        mb.ring(c, n, 0.37, 0.25, 0.06, BRASS, segments=segments)


def porthole_glass(mb, side, z, segments=20):
    t = theta_for_y(PORT_Y, R_OUT, side)
    n = radial(t)
    a = hp(R_IN + 0.06, t, z)
    b = hp(R_IN + 0.075, t, z)
    mb.cylinder(a, b, 0.27, GLASS, segments=segments)


# ----------------------------------------------------------------------------------------------------------------------
# Exterior
# ----------------------------------------------------------------------------------------------------------------------



# ----------------------------------------------------------------------------------------------------------------------
# Decals (pass D2): build_decals.py atlas, 2x2 cells: 0 rust streak, 1 grime wash, 2 rust bloom, 3 hull number
# ----------------------------------------------------------------------------------------------------------------------

def _cell_uv(cell, u, v):
    col, row = cell % 2, cell // 2
    return ((col + u) / 2.0, 1.0 - (row + 1.0 - v) / 2.0)


def hull_decal(mb, side, t_top, z_c, width, length_deg, cell, r=R_OUT + 0.005, nt=4, nz=3):
    """A patch on the cylinder hull: across z (width m), down the hull from theta t_top by length_deg (the texture's top
    is at t_top). side = +1 starboard, -1 port (viewed from outside the u axis runs toward the viewer's right)."""
    ts = [t_top + side * length_deg * j / nt for j in range(nt + 1)]
    zs = [z_c - width / 2 + width * i / nz for i in range(nz + 1)]
    for j in range(nt):
        for i in range(nz):
            pts, uvs = [], []
            for (jj, ii) in ((j, i), (j, i + 1), (j + 1, i + 1), (j + 1, i)):
                pts.append(hp(r, ts[jj], zs[ii]))
                u = ii / nz if side > 0 else 1.0 - ii / nz
                v = 1.0 - jj / nt
                uvs.append(_cell_uv(cell, u, v))
            mb.poly(pts, DECAL, normal_u=radial(ts[j] + side * length_deg / nt / 2), uvs=uvs)


def sail_side_point(sx, y, z):
    """A point on the sail's flat flank (outline segment (0.62, 2.4)-(0.72, 3.2)), with the loft's taper."""
    f = (y - 2.15) / (4.65 - 0.09 - 2.15)
    sc = 1.0 - 0.1 * max(0.0, min(1.0, f))
    front = [4.45 + 0.75 * math.sin(math.pi * i / 10) for i in range(11)]
    cz = (sum(front) + 3.2 + 2.4 + 1.55 + 1.55 + 2.4 + 3.2) / 17.0     # the loft scales about the outline's vertex mean
    zz = cz + (z - cz) * sc
    base_x = 0.62 + (z - 2.4) / 0.8 * 0.1 if z <= 3.2 else 0.72 + (z - 3.2) / 1.25 * 0.03
    return (sx * (base_x * sc + 0.006), y, zz)


def sail_decal(mb, sx, y0, y1, z0, z1, cell):
    pts = [sail_side_point(sx, y0, z0), sail_side_point(sx, y0, z1), sail_side_point(sx, y1, z1), sail_side_point(sx, y1, z0)]
    if sx > 0:
        uvs = [_cell_uv(cell, 0, 0), _cell_uv(cell, 1, 0), _cell_uv(cell, 1, 1), _cell_uv(cell, 0, 1)]
    else:
        uvs = [_cell_uv(cell, 1, 0), _cell_uv(cell, 0, 0), _cell_uv(cell, 0, 1), _cell_uv(cell, 1, 1)]
    mb.poly(pts, DECAL, normal_u=(sx, 0, 0), uvs=uvs)


def decals(mb):
    deg = 180.0 / math.pi
    for side, z in PORTHOLES:
        t = theta_for_y(PORT_Y, R_OUT, side)
        hull_decal(mb, side, t + side * 0.34 / R_OUT * deg, z, 0.55, 26.0, 0)
    for sx in (-1, 1):
        ta = theta_for_y(-1.6, R_OUT, sx)
        for z in (-6.2, -1.0, 3.0):
            hull_decal(mb, sx, ta - sx * 6.0, z, 0.55, 12.0, 2)
        for z in (-6.0, -2.0, 2.4, 5.6):
            hull_decal(mb, sx, sx * (WATERLINE_T - 8.0), z, 2.6, 14.0, 1)
        # rust runs from the deck rail feet down the flanks
        for z in (-5.2, -0.4, 6.0):
            hull_decal(mb, sx, sx * 18.0, z, 0.5, 30.0, 0)
        # the sail: hull number, and streaks from the bridge rim and the windows
        sail_decal(mb, sx, 3.0, 3.75, 2.5, 3.15, 3)
        sail_decal(mb, sx, 3.85, 4.5, 3.2, 3.6, 0)
        sail_decal(mb, sx, 2.6, 3.45, 3.3, 3.62, 0)
    # under the boarding hatch's hinge
    hull_decal(mb, -1, DOOR_T1 + 3.0, (DOOR["z0"] + DOOR["z1"]) / 2, 0.45, 20.0, 0)


WATERLINE_T = 118.0   # anti-fouling below theta +-118 (y < -1.17 on the hull)


def hull_mat(tc, zc):
    return ANTIF if abs(norm_t(tc)) > WATERLINE_T else HULL


def two_tone_lathe(mb, profile, segments):
    """A full revolution in two paints: hull grey above the anti-fouling line, oxide below."""
    arc_lathe(mb, profile, HULL, -WATERLINE_T, WATERLINE_T, max(4, int(segments * 236 / 360)))
    arc_lathe(mb, profile, ANTIF, WATERLINE_T, 360 - WATERLINE_T, max(3, int(segments * 124 / 360)))


def build_exterior(lod, parent):
    seg = {0: 64, 1: 32, 2: 14}[lod]
    lseg = {0: 64, 1: 32, 2: 16}[lod]
    mb = MB(f"Exterior_LOD{lod}")
    cuts = CUTOUTS if lod < 2 else []
    ts = theta_list(seg, cuts, extra=(-WATERLINE_T, WATERLINE_T))
    zs = z_list(Z_CYL_A, Z_CYL_B, {0: 0.5, 1: 1.0, 2: 15.5}[lod], cuts)
    hull_grid(mb, HULL, R_OUT, zs, ts, cuts, mat_fn=hull_mat)
    if lod < 2:
        for c in cuts:
            cut_jambs(mb, HULL, c, ts, R_OUT, R_IN)
    # bow taper and stern cone, two-tone
    nb = 8 if lod < 2 else 3
    bow = [(r_out_at(z), z) for z in [Z_CYL_B + (Z_DOME - Z_CYL_B) * i / nb for i in range(nb + 1)]]
    two_tone_lathe(mb, bow, lseg)
    two_tone_lathe(mb, STERN, lseg)
    mb.lathe([(0, -11.6), (0.5, -11.6)], ANTIF, segments=lseg // 2, m=zframe())
    mb.cylinder((0, 0, -11.6), (0, 0, -12.0), 0.16, IRON, segments=max(8, lseg // 4))
    # Dome: steel clamp ring over a rubber gasket, bolted; the acrylic dome; four steel guard ribs.
    mb.lathe([(1.25, Z_DOME - 0.08), (1.6, Z_DOME - 0.08), (1.6, Z_DOME + 0.06), (1.25, Z_DOME + 0.06), (1.25, Z_DOME - 0.08)], HULL, segments=lseg, m=zframe())
    mb.lathe([(1.3, Z_DOME + 0.06), (1.42, Z_DOME + 0.06), (1.42, Z_DOME + 0.11), (1.3, Z_DOME + 0.11), (1.3, Z_DOME + 0.06)], RUB, segments=lseg, m=zframe())
    dsteps = {0: 14, 1: 8, 2: 4}[lod]
    dome = [(R_DOME * math.cos(math.pi / 2 * i / dsteps), Z_DOME + 0.1 + R_DOME * math.sin(math.pi / 2 * i / dsteps)) for i in range(dsteps + 1)]
    dome[-1] = (0.0, dome[-1][1])
    mb.lathe(dome, GLASS, segments=lseg, m=zframe())
    if lod == 0:
        for k in range(24):   # clamp ring bolts
            a = 2 * math.pi * k / 24
            c = (1.51 * math.cos(a), 1.51 * math.sin(a), Z_DOME + 0.06)
            mb.cylinder(c, (c[0], c[1], c[2] + 0.035), 0.028, IRON, segments=6)
        for k in range(4):   # guard ribs over the dome
            a = math.radians(45 + 90 * k)
            pts = [((R_DOME + 0.03) * math.cos(math.pi / 2 * i / 10) * math.cos(a), (R_DOME + 0.03) * math.cos(math.pi / 2 * i / 10) * math.sin(a),
                    Z_DOME + 0.1 + (R_DOME + 0.03) * math.sin(math.pi / 2 * i / 10)) for i in range(11)]
            mb.tube(pts[:-1], 0.03, IRON, segments=6, caps=False)
        mb.lathe([(0, Z_DOME + 1.38), (0.1, Z_DOME + 1.39), (0.12, Z_DOME + 1.43), (0.07, Z_DOME + 1.48), (0, Z_DOME + 1.49)], IRON, segments=12, m=zframe())
    # Welded circumferential seams (the old brass bands), slightly proud of the plate.
    for zb in ((-7.2, -5.8, -4.4, -3.0, -1.6, 0.2, 2.2, 3.6, 5.0, 6.3, 7.45) if lod == 0 else (-4.4, -1.6, 2.2, 5.0) if lod == 1 else ()):
        two_tone_lathe(mb, [(R_OUT, zb - 0.035), (R_OUT + 0.012, zb - 0.02), (R_OUT + 0.012, zb + 0.02), (R_OUT, zb + 0.035)], lseg)
    if lod == 0:
        # Longitudinal plate seams between the circumferential welds (skipping the openings).
        for t in (-150.0, -98.0, -40.0, 40.0, 98.0, 150.0):
            mat = ANTIF if abs(t) > WATERLINE_T else HULL
            for za, zb in ((-7.95, -3.6), (-3.0, 7.45)):
                pts = [hp(R_OUT + 0.008, t, za + (zb - za) * i / 8) for i in range(9)]
                if any(in_cutout(p[2], t, CUTOUTS) for p in pts):
                    continue
                mb.sweep([(-0.025, -0.008), (0.025, -0.008), (0.025, 0.006), (-0.025, 0.006)], pts, mat, up=radial(t))
    tower(mb, lod)
    # Ballast tanks: anti-fouled cylinders with steel straps and end valves.
    for sx in (-1, 1):
        tank = [(0, -6.6), (0.3, -6.5), (0.52, -6.25), (0.6, -5.8), (0.6, 4.3), (0.52, 4.75), (0.3, 5.0), (0, 5.1)]
        mb.lathe(tank, ANTIF, segments=max(12, lseg // 2), m=trs((sx * 2.35, -1.55, 0), (90, 0, 0)))
        if lod < 2:
            for zz in (-5.0, -2.0, 1.0, 3.8):
                mb.lathe([(0.6, zz - 0.07), (0.625, zz - 0.06), (0.625, zz + 0.06), (0.6, zz + 0.07)], IRON, segments=max(12, lseg // 2), m=trs((sx * 2.35, -1.55, 0), (90, 0, 0)))
                mb.box((sx * 1.95, -1.15, zz), (0.5, 0.18, 0.16), IRON, bevel=0.02 if lod == 0 else 0)
            for zz in (-6.62, 5.12):
                mb.cylinder((sx * 2.35, -1.55, zz), (sx * 2.35, -1.55, zz + (0.12 if zz > 0 else -0.12)), 0.08, IRON, segments=8)
    # Cruciform stern fins: NACA sections, swept, the roots buried in the stern cone; they carry the duct.
    for k in range(4):
        a = math.radians(-90.0 * k)
        rd = (math.sin(a), math.cos(a), 0.0)
        side = (math.cos(a), -math.sin(a), 0.0)

        def P(sr, z, rd=rd):
            return (rd[0] * sr, rd[1] * sr, z)
        parts.foil(mb, P(1.55, -9.85), P(0.25, -11.9), P(2.82, -10.7), P(2.82, -11.95), side, ORANGE,
                   t_root=0.1, t_tip=0.09, n=7 if lod == 0 else 4, tip_round=0.06 if lod == 0 else 0.0)
    # Kort nozzle around the propeller: a foil-section ring.
    duct = [(1.47, -11.55), (1.6, -11.52), (1.68, -11.62), (1.71, -11.85), (1.67, -12.2), (1.56, -12.55), (1.5, -12.56),
            (1.455, -12.2), (1.445, -11.85), (1.452, -11.62), (1.47, -11.55)]
    mb.lathe(duct, ORANGE, segments=lseg, m=zframe())
    if lod < 2:
        # Headlights: caged cans on brackets either side of the dome.
        for sx in (-1, 1):
            c = (sx * 1.92, -0.98, 8.3)
            parts.caged_lamp(mb, (c[0], c[1], c[2] + 0.3), (c[0], c[1], c[2] - 0.35), 0.3, HULL, LENS, IRON,
                             segs=20 if lod == 0 else 12, cage=lod == 0)
            mb.box((c[0] * 0.92, c[1] + 0.25, c[2] - 0.05), (0.18, 0.28, 0.4), IRON, bevel=0.02 if lod == 0 else 0)
        # spotlight base on the bow top (the lamp itself is the separate 'Spotlight' object)
        mb.cylinder((0, r_out_at(7.9) - 0.05, 7.9), (0, r_out_at(7.9) + 0.25, 7.9), 0.16, IRON, segments=12)
        openings_dressing(mb, 24 if lod == 0 else 12)
    if lod == 0:
        hull_details(mb)
        decals(mb)
    obj = mb.build()
    obj.parent = parent
    return obj



def tower(mb, lod):
    base_y, top_y = 2.15, 4.65
    pts = []
    n = 10 if lod < 2 else 5
    for i in range(n + 1):        # rounded front (semicircle around z = 4.45)
        a = math.pi * i / n
        pts.append((0.75 * math.cos(a), 4.45 + 0.75 * math.sin(a)))
    pts.append((-0.72, 3.2))
    pts.append((-0.62, 2.4))
    pts.append((-0.3, 1.55))
    pts.append((0.3, 1.55))
    pts.append((0.62, 2.4))
    pts.append((0.72, 3.2))
    parts.faired_tower(mb, pts, base_y, top_y, ORANGE, taper=0.9, fillet=0.09 if lod < 2 else 0.0001,
                       levels=6 if lod < 2 else 2, well=0.16 if lod < 2 else None, coaming_mat=BLACK)
    if lod < 2:
        mb.lathe([(0, top_y - 0.55), (0.34, top_y - 0.55), (0.34, top_y - 0.45), (0.3, top_y - 0.4), (0, top_y - 0.4)], HULL, segments=16, m=trs((0, 0, 4.0)))
        # masts: sensor mast with a strobe, whip antenna
        mb.cylinder((0.0, top_y, 3.0), (0.0, top_y + 1.15, 3.0), 0.07, IRON, segments=10)
        mb.box((0.0, top_y + 1.2, 3.05), (0.16, 0.16, 0.32), HULL, bevel=0.02)
        mb.cylinder((0.0, top_y + 1.28, 3.05), (0.0, top_y + 1.36, 3.05), 0.04, BULB, segments=8)
        mb.cylinder((0.0, top_y, 2.25), (0.0, top_y + 1.8, 2.25), 0.018, IRON, segments=6)
        for sx in (-1, 1):
            for zz in (3.35, 4.2):
                mb.ring((sx * 0.72, 3.65, zz), (sx, 0, 0), 0.15, 0.09, 0.05, HULL, segments=14)
                mb.cylinder((sx * 0.7, 3.65, zz), (sx * 0.735, 3.65, zz), 0.1, GLASS, segments=14)
            mb.lathe([(0, 0), (0.07, 0.0), (0.08, 0.06), (0, 0.12)], "M_Sub_NavGreen" if sx > 0 else "M_Sub_NavRed", segments=10,
                     m=trs((sx * 0.74, 4.25, 4.55), (0, 0, -90 * sx)))
        if lod == 0:
            # ladder rungs up the trailing edge and a grab rail round the bridge (same taper as the faired loft)
            cx = sum(p[0] for p in pts) / len(pts)
            cz = sum(p[1] for p in pts) / len(pts)
            for k in range(6):
                y = base_y + 0.45 + 0.33 * k
                f = (y - base_y) / (top_y - base_y)
                sc = 1.0 - 0.1 * f
                zt = cz + (1.55 - cz) * sc
                mb.tube([(-0.16, y, zt + 0.03), (-0.16, y, zt - 0.09), (0.16, y, zt - 0.09), (0.16, y, zt + 0.03)], 0.014, IRON, segments=5)
            top = [(cx + (x - cx) * 0.9, cz + (z - cz) * 0.9) for x, z in pts]
            rim = [(x, top_y + 0.32, z) for x, z in parts.offset_outline(top, 0.07)]
            for q in rim[::3]:
                mb.cylinder((q[0], top_y, q[2]), (q[0], top_y + 0.32, q[2]), 0.014, IRON, segments=5)
            mb.tube(rim + [rim[0]], 0.016, IRON, segments=5, caps=False)



def hull_details(mb):
    # deck walkway with rails either side
    for (za, zb) in ((-6.4, 1.3), (5.3, 7.2)):
        mb.box((0, R_OUT - 0.02, (za + zb) / 2), (0.9, 0.08, zb - za), IRON, bevel=0.02, mats={"+y": TREAD})
        for sx in (-1, 1):
            parts.rail_run(mb, [(sx * 0.47, R_OUT + 0.02, za + 0.15), (sx * 0.47, R_OUT + 0.02, zb - 0.15)], 0.55, IRON, post_every=1.2, radius=0.016)
    # mooring cleats, the cradle's lifting padeye, an aft deck hatch
    for z in (-5.8, 6.6):
        mb.box((0, R_OUT + 0.07, z), (0.36, 0.06, 0.08), IRON, bevel=0.015)
        mb.box((0, R_OUT + 0.035, z), (0.12, 0.07, 0.07), IRON, bevel=0.01)
    mb.box((0, R_OUT + 0.12, 1.75), (0.06, 0.22, 0.34), IRON, bevel=0.015)
    mb.torus((0, R_OUT + 0.2, 1.75), (1, 0, 0), 0.07, 0.02, IRON, seg_major=12, seg_minor=5)
    mb.lathe([(0, 0), (0.42, 0), (0.42, 0.12), (0.36, 0.18), (0, 0.18)], HULL, segments=24, m=trs((0, R_OUT - 0.02, -3.6)))
    mb.torus((0, R_OUT + 0.175, -3.6), (0, 1, 0), 0.18, 0.025, RED, seg_major=16, seg_minor=5)   # rests on the lid (LV-008)
    # external pipe runs along the flanks with clamps
    for sx in (-1, 1):
        t = theta_for_y(0.25, R_OUT, sx)
        mb.tube([hp(R_OUT + 0.07, t, -6.8), hp(R_OUT + 0.07, t, -0.9)], 0.055, IRON, segments=8)
        mb.tube([hp(R_OUT + 0.07, t, 1.5), hp(R_OUT + 0.07, t, 6.8)], 0.055, IRON, segments=8)
        for z in (-6.0, -4.5, -3.0, 2.5, 4.0, 5.5):
            mb.box((0, 0, 0), (0.06, 0.16, 0.08), IRON, m=trs(hp(R_OUT + 0.04, t, z), (0, 0, -t)))
        # sacrificial zinc anodes on the lower hull
        for z in (-6.2, -1.0, 3.0):
            ta = theta_for_y(-1.6, R_OUT, sx)
            mb.box((0, 0, 0), (0.2, 0.06, 0.32), "M_Kit_PaintCream", bevel=0.01, m=trs(hp(R_OUT + 0.03, ta, z), (0, 0, -ta)))
        # bow tunnel thruster grille
        tt = theta_for_y(-0.65, R_OUT, sx)
        c = hp(R_OUT + 0.005, tt, 6.9)
        n = radial(tt)
        mb.ring(c, n, 0.3, 0.22, 0.04, IRON, segments=16)
        mb.cylinder(c, tuple(c[i] - n[i] * 0.05 for i in range(3)), 0.22, BLACK, segments=16)
        for k in range(-2, 3):
            mb.box((0, 0, 0), (0.02, 0.42, 0.025), IRON, m=trs((c[0], c[1], c[2] + k * 0.08), (0, 0, -tt)))
    # boarding grab-rails beside the hatch (they follow the hull curve)
    z0, z1, t0, t1 = DOOR["z0"], DOOR["z1"], DOOR_T0, DOOR_T1
    for z in (z0 - 0.22, z1 + 0.22):
        mb.tube([hp(R_OUT + 0.12, t0 + 6 + (t1 - t0 - 12) * i / 6, z) for i in range(7)], 0.025, IRON, segments=6)
    # salvage manipulator stowed under the bow, and the sample basket behind it
    parts.manipulator(mb, (0.0, -2.05, 8.45), HULL, IRON, BLACK, IRON)
    parts.basket(mb, (0.0, -2.62, 6.85), (1.1, 0.36, 0.7), IRON, GRATE)


def openings_dressing(mb, seg):
    for side, z in PORTHOLES:
        porthole_ring(mb, side, z, R_OUT, outer=True, segments=seg)
        porthole_glass(mb, side, z, segments=seg)
    z0, z1, t0, t1 = DOOR["z0"], DOOR["z1"], DOOR_T0, DOOR_T1
    for t, off in ((t0, -1.4), (t1, 1.4)):
        mb.box((0, 0, 0), (0.12, 0.1, z1 - z0 + 0.24), HULL, m=trs(hp(R_OUT + 0.05, t + off, (z0 + z1) / 2), (0, 0, -(t + off))))
    for z in (z0 - 0.06, z1 + 0.06):
        arc = [hp(R_OUT + 0.05, t0 - 2.5 + (t1 - t0 + 5.0) * i / 10, z) for i in range(11)]
        mb.sweep([(-0.05, -0.06), (0.05, -0.06), (0.05, 0.06), (-0.05, 0.06)], arc, HULL, up=(0, 0, 1))
    th = t1 + 2.6
    mb.cylinder(hp(R_OUT + 0.11, th, z0 - 0.02), hp(R_OUT + 0.11, th, z1 + 0.02), 0.065, IRON, segments=10)


# ----------------------------------------------------------------------------------------------------------------------
# Moving exterior parts
# ----------------------------------------------------------------------------------------------------------------------

def build_hatch(parent):
    z0, z1 = DOOR["z0"] + 0.03, DOOR["z1"] - 0.03
    t0, t1 = DOOR_T0 + 0.5, DOOR_T1 - 0.5
    th = DOOR_T1 + 2.6
    hinge = hp(R_OUT + 0.11, th, (z0 + z1) / 2)
    pivot = trs(hinge)

    def body(mb):
        off = trs((-hinge[0], -hinge[1], -hinge[2]))
        ts = [t0 + (t1 - t0) * i / 10 for i in range(11)]
        zs = [z0, (z0 + z1) / 2, z1]
        # outer and inner skins
        for r, inward in ((R_OUT + 0.012, False), (R_IN + 0.03, True)):
            for i in range(2):
                for j in range(10):
                    pts = [hp(r, ts[j], zs[i]), hp(r, ts[j + 1], zs[i]), hp(r, ts[j + 1], zs[i + 1]), hp(r, ts[j], zs[i + 1])]
                    n = radial((ts[j] + ts[j + 1]) / 2)
                    if inward:
                        n = tuple(-c for c in n)
                    mb.poly(pts, IRON, normal_u=n, m=off)
        cut_jambs(mb, IRON, (z0, z1, t0, t1), ts, R_OUT + 0.012, R_IN + 0.03, outward=True, m=off)
        tc = (t0 + t1) / 2
        zc = (z0 + z1) / 2
        n = radial(tc)
        wheel_c = hp(R_OUT + 0.12, tc, zc)
        mb.torus(wheel_c, n, 0.22, 0.026, RED, seg_major=20, seg_minor=6, m=off)
        mb.cylinder(hp(R_OUT, tc, zc), hp(R_OUT + 0.14, tc, zc), 0.05, BRASS, segments=10, m=off)
        for k in range(4):
            a = math.radians(45 + 90 * k)
            tang = tangential(tc)
            d = tuple(math.cos(a) * tang[i] + math.sin(a) * (0, 0, 1)[i] for i in range(3))
            p1 = tuple(wheel_c[i] + d[i] * 0.21 for i in range(3))
            mb.tube([wheel_c, p1], 0.014, RED, segments=5, caps=False, m=off)
        inner_c = hp(R_IN - 0.02, tc, zc)
        mb.box((0, 0, 0), (0.06, 0.08, 0.5), BRASS, bevel=0.01, m=off @ trs(inner_c, (0, 0, -tc)))
        for zz in (z0 + 0.15, z1 - 0.15):
            mb.cylinder(hp(R_OUT + 0.11, th, zz - 0.12), hp(R_OUT + 0.11, th, zz + 0.12), 0.075, BRASS, segments=10, m=off)
            mb.box((0, 0, 0), (0.08, 0.04, 0.2), BRASS, m=off @ trs(hp(R_OUT + 0.04, (th + DOOR_T1) / 2 - 1.5, zz), (0, 0, -th)))

    return mesh_at("Hatch_Outer", pivot, body, parent=parent)



def build_propeller(parent):
    """Five-blade bronze propeller: blades lofted from hub to tip with pitch falling off with radius and skew."""
    def body(mb):
        mb.lathe([(0, -0.33), (0.08, -0.3), (0.2, -0.18), (0.24, 0.0), (0.2, 0.1), (0, 0.12)], BRASS, segments=20, m=zframe())
        pitch = 1.7
        sections = [(0.2, 0.34), (0.5, 0.48), (0.85, 0.5), (1.15, 0.38), (1.32, 0.16)]
        for k in range(5):
            base = 2 * math.pi * k / 5
            rings = []
            for r, chord in sections:
                phi = math.atan(pitch / (2 * math.pi * r))
                skew = 0.22 * (r / 1.32) ** 2
                a = base + skew
                radial_v = (math.cos(a), math.sin(a), 0.0)
                tang = (-math.sin(a), math.cos(a), 0.0)
                cdir = tuple(tang[i] * math.cos(phi) + (0, 0, 1)[i] * math.sin(phi) for i in range(3))
                centre = tuple(radial_v[i] * r for i in range(3))
                le = tuple(centre[i] + cdir[i] * chord * 0.45 for i in range(3))
                te = tuple(centre[i] - cdir[i] * chord * 0.55 for i in range(3))
                side = tuple(tang[i] * -math.sin(phi) + (0, 0, 1)[i] * math.cos(phi) for i in range(3))
                rings.append(parts.foil_section(le, te, side, 0.09 if r < 0.4 else 0.06, 6))
            parts.loft(mb, rings, BRASS, cap_first=False, cap_last=True)
    return mesh_at("Propeller", trs((0, 0, -12.15)), body, parent=parent)



def build_bow_planes(parent):
    """Both bow planes on one object pivoting about local X (pitch) on the hull axis line: foil sections, rounded tips."""
    def body(mb):
        for sx in (-1, 1):
            parts.foil(mb, (sx * 2.2, 0.0, 0.48), (sx * 2.2, 0.0, -0.5), (sx * 3.5, 0.0, 0.26), (sx * 3.5, 0.0, -0.36), (0, 1, 0), ORANGE,
                       t_root=0.12, t_tip=0.1, n=7, tip_round=0.06)
            mb.cylinder((sx * 2.15, 0, 0), (sx * 2.5, 0, 0), 0.07, IRON, segments=10)
    return mesh_at("BowPlanes", trs((0, -0.35, 6.35)), body, parent=parent)



def build_rudder(parent):
    def body(mb):
        for sy in (-1, 1):
            parts.foil(mb, (0.0, 0.0, -0.02), (0.0, 0.0, -0.78), (0.0, sy * 1.5, -0.04), (0.0, sy * 1.5, -0.62), (1, 0, 0), ORANGE,
                       t_root=0.13, t_tip=0.11, n=7, tip_round=0.05)
        mb.cylinder((0, -1.62, 0), (0, 1.62, 0), 0.05, IRON, segments=8)
    return mesh_at("Rudder", trs((0, 0, -12.62)), body, parent=parent)



def build_spotlight(parent):
    def body(mb):
        mb.box((0, 0.05, 0), (0.42, 0.1, 0.3), IRON, bevel=0.02)
        for sx in (-1, 1):
            mb.box((sx * 0.22, 0.22, 0), (0.05, 0.36, 0.14), IRON, bevel=0.01)
        parts.caged_lamp(mb, (0, 0.32, 0.18), (0, 0.32, -0.25), 0.17, HULL, LENS, IRON, segs=16, cage=True)
    return mesh_at("Spotlight", trs((0, r_out_at(7.9) + 0.25, 7.9)), body, parent=parent)


# ----------------------------------------------------------------------------------------------------------------------
# Interior
# ----------------------------------------------------------------------------------------------------------------------

def floor_strip(mb, za, zb, mat=TREAD, step=0.5):
    zs = [za + (zb - za) * i / max(1, int(math.ceil((zb - za) / step))) for i in range(int(math.ceil((zb - za) / step)) + 1)]
    for i in range(len(zs) - 1):
        w0 = math.sqrt(max(0.0, r_in_at(zs[i]) ** 2 - FLOOR ** 2)) - 0.02
        w1 = math.sqrt(max(0.0, r_in_at(zs[i + 1]) ** 2 - FLOOR ** 2)) - 0.02
        mb.poly([(-w0, FLOOR, zs[i]), (w0, FLOOR, zs[i]), (w1, FLOOR, zs[i + 1]), (-w1, FLOOR, zs[i + 1])], mat, normal_u=(0, 1, 0))
        for sx in (-1, 1):   # dark gutter strip where the deck meets the hull
            mb.poly([(sx * (w0 - 0.12), FLOOR + 0.004, zs[i]), (sx * w0, FLOOR + 0.004, zs[i]), (sx * w1, FLOOR + 0.004, zs[i + 1]),
                     (sx * (w1 - 0.12), FLOOR + 0.004, zs[i + 1])], BLACK, normal_u=(0, 1, 0))


def inner_hull(mb, za, zb, seg=40, step=0.75):
    za_c, zb_c = max(za, Z_CYL_A), min(zb, Z_CYL_B)
    cuts = [c for c in CUTOUTS if c[1] > za_c and c[0] < zb_c]
    if zb_c > za_c:
        ts = theta_list(seg, cuts)
        zs = z_list(za_c, zb_c, step, cuts)
        hull_grid(mb, IRON, R_IN, zs, ts, cuts, inward=True)
        for side, z in PORTHOLES:
            if za_c < z < zb_c:
                porthole_ring(mb, side, z, R_IN, outer=False)
    if zb > Z_CYL_B:     # bow taper (cockpit)
        zs = [Z_CYL_B + (Z_DOME - Z_CYL_B) * i / 6 for i in range(7)]
        mb.lathe([(r_in_at(z), z) for z in zs][::-1], IRON, segments=seg, m=zframe())
    if za < Z_CYL_A:     # stern taper (engine room)
        zs = [Z_CYL_A - (Z_CYL_A - za) * i / 4 for i in range(5)]
        mb.lathe([(r_in_at(z), z) for z in zs], IRON, segments=seg, m=zframe())


def bulkhead(mb, z, opening=None, x_center=0.0, thickness=0.14, mat=IRON, frame=True, fit=None):
    """fit: {+1 / -1 (the face on that side of z): door_coaming options} (dogs, hinge, lip depth)."""
    r = r_in_at(z) + 0.01
    disc = circle(r, 40)
    if opening is None:
        for zz, nz in ((z + thickness / 2, 1), (z - thickness / 2, -1)):
            mb.poly([(x, y, zz) for x, y in disc], mat, normal_u=(0, 0, nz))
        return
    w, h, rr = opening
    outline = [(x + x_center, y + FLOOR) for x, y in rounded_top_outline(w, h, rr, 6)]
    center = (x_center, FLOOR + h * 0.5)
    for zz, nz in ((z + thickness / 2, 1), (z - thickness / 2, -1)):
        bridge(mb, center, disc, outline, zz, nz, mat, samples=40)
    opening_jambs(mb, outline, z + thickness / 2, z - thickness / 2, mat)
    if frame:
        # pass E: a steel coaming (lip, bolted doubler, dogs, hinges) instead of the flat brass arch
        fit = fit or {}
        for s in (1, -1):
            door_coaming(mb, outline, z + s * thickness / 2, s, **fit.get(s, {}))
    # sill
    mb.box((x_center, FLOOR + 0.02, z), (w, 0.04, thickness + 0.1), BRASS, bevel=0.01)


def cage_lamp_ceiling(mb, pos):
    x, y, z = pos
    mb.box((x, y + 0.03, z), (0.22, 0.06, 0.22), IRON, bevel=0.01)
    # bottom-up profile so the bulb's faces point outward (pass E: it was wound inside out)
    mb.lathe([(0, -0.15), (0.06, -0.13), (0.075, -0.06), (0.06, 0.0), (0, 0.0)], BULB, segments=10, m=trs((x, y, z), (180, 0, 0)) @ trs((0, 0, 0), (180, 0, 0)))
    for k in range(5):
        a = 2 * math.pi * k / 5
        mb.tube([(x + 0.05 * math.cos(a), y, z + 0.05 * math.sin(a)), (x + 0.1 * math.cos(a), y - 0.1, z + 0.1 * math.sin(a)),
                 (x, y - 0.21, z)], 0.006, IRON, segments=4, caps=False)
    mb.torus((x, y - 0.1, z), (0, 1, 0), 0.1, 0.008, IRON, seg_major=12, seg_minor=4)


def emergency_light(mb, pos, facing):
    mb.box(pos, (0.16, 0.08, 0.1), IRON, bevel=0.01)
    p = (pos[0] + facing[0] * 0.05, pos[1] + facing[1] * 0.05, pos[2] + facing[2] * 0.05)
    mb.box(p, (0.12, 0.05, 0.06), REDBULB, bevel=0.01)


# ----------------------------------------------------------------------------------------------------------------------
# Interior detail (pass E: a dense working interior)
# ----------------------------------------------------------------------------------------------------------------------
# The asset audit found the interior textured but geometrically flat. This pass adds what a working boat shows on its
# walls: T-section ring frames and flat-bar stringers on the pressure hull; the ship's services along the upper hull
# (fire main, fresh water, hydraulics, LP and HP air) with flanged joints, band clamps hung from the frames, valves and
# gauges teed off, and two ladder cable trays with conduit to the lamps and panels; raised door coamings with bolts,
# dogs and hinges; bilge gratings and kick plates along the deck edges; and wall equipment (switchboards, extinguishers,
# telephones, first aid, air bottles, placards).
# Rules: nothing new in the walkway (|x| < 0.55 m from the deck to HEAD, the mid-deck room and the airlock path, the
# cockpit walkway and seat), the doorways (0.1 m margin), the airlock door's slide or the engine door's swing; below
# head height it stays within 0.3 m of a wall, since the proxy collision (COL) is unchanged. It is all built into the
# zone meshes, so the interior still culls by zone.

HEAD = FLOOR + 2.05
FRAME_D, FRAME_FW, FRAME_WT, FRAME_FT = 0.13, 0.10, 0.026, 0.022   # frame depth, flange width, web and flange thickness
FRAMES = {"Cockpit": (7.0, 7.47), "Crew": (3.45, 4.15, 4.9, 5.55, 6.2), "Mid": (-0.7, -0.05, 0.6, 1.15, 2.1),
          "Cargo": (-6.05, -5.45, -4.75, -3.9, -3.2, -2.4, -1.8), "Engine": (-6.95, -7.85, -8.45, -9.05)}
STRINGERS = (60.0, -60.0)
HATCH_RIM = 0.09                                                    # rim round the boarding hatch on the inner hull
HATCH_RIM_DEG = math.degrees(HATCH_RIM / R_IN)
PIPE_GAP = 0.16                                                     # hull surface to a service pipe's outer surface
# The services run along the upper hull at fixed angles in every zone, so they line up through the bulkheads:
# name -> (theta, pipe radius, paint). Fire main red, fresh water green, hydraulics ochre, LP air copper, HP air cream.
SERVICES = {"S1": (31.0, 0.05, RED), "S2": (38.0, 0.06, GREEN), "S3": (44.5, 0.035, OCHRE),
            "P1": (-24.0, 0.045, VERD), "P2": (-31.0, 0.03, CREAM)}
TRAYS = {"T1": 50.0, "T2": -46.0}                                   # ladder cable trays (theta)
TRAY_W, TRAY_D = 0.24, 0.06
TRAY_RB = R_IN - FRAME_D - 0.02                                     # rung plane, just inside the frame flanges


def split_spans(a, b, gaps, min_len=0.0):
    spans = [(a, b)]
    for g0, g1 in gaps:
        nxt = []
        for s0, s1 in spans:
            if g1 <= s0 or g0 >= s1:
                nxt.append((s0, s1))
                continue
            if g0 > s0:
                nxt.append((s0, g0))
            if g1 < s1:
                nxt.append((g1, s1))
        spans = nxt
    return [(s0, s1) for s0, s1 in spans if s1 - s0 > min_len]


def face_rot(d):
    """Unity Euler angles that turn a +Z-facing part (a gauge face) to look along d."""
    d = Vector(d).normalized()
    return (math.degrees(-math.asin(max(-1.0, min(1.0, d.y)))), math.degrees(math.atan2(d.x, d.z)), 0.0)


def hull_y(x, z):
    r = r_in_at(z)
    return math.sqrt(max(0.0, r * r - x * x))


def wall_x(y, z):
    r = r_in_at(z)
    return math.sqrt(max(0.0, r * r - y * y))


def hull_m(side, t, z, inset=0.0):
    """Placement on the hull at theta t: local Z into the room, local Y up the wall, local X along the boat."""
    up = tuple(-c for c in tangential(t)) if t > 0 else tangential(t)
    return parts.frame_matrix(hp(r_in_at(z) - inset, t, z), (0.0, 0.0, side), up)


def front_m(x_front, y, z, side):
    """Front face of an upright box on the side wall: local Z into the room, local Y up, local X along the boat."""
    return parts.frame_matrix((x_front, y, z), (0.0, 0.0, side), (0.0, 1.0, 0.0))


# --- hull structure -------------------------------------------------------------------------------------------------

def frame_profile(r, z):
    """T section (web and face flange) in (radius, z), counter-clockwise so the lathe faces point outward."""
    d, fw, wt, ft = FRAME_D, FRAME_FW, FRAME_WT, FRAME_FT
    return [(r + 0.012, z + wt / 2), (r - d + ft, z + wt / 2), (r - d + ft, z + fw / 2), (r - d, z + fw / 2),
            (r - d, z - fw / 2), (r - d + ft, z - fw / 2), (r - d + ft, z - wt / 2), (r + 0.012, z - wt / 2)]


def frame_cuts(z):
    """Angular gaps in a frame at z: it stops at the rim of a porthole it crosses, and over the boarding hatch."""
    cuts = []
    for side, zc in PORTHOLES:
        dz = max(0.0, abs(z - zc) - FRAME_FW / 2)
        if dz < 0.365:
            half = math.degrees(math.sqrt(0.365 ** 2 - dz ** 2) / R_IN)
            tc = theta_for_y(PORT_Y, R_OUT, side)
            cuts.append((tc - half, tc + half))
    if DOOR["z0"] - HATCH_RIM < z < DOOR["z1"] + HATCH_RIM:
        cuts.append((DOOR_T0 - 8.0, DOOR_T1 + HATCH_RIM_DEG))
    return cuts


def frame_cap(mb, r, z, t, sgn):
    d, fw, wt, ft = FRAME_D, FRAME_FW, FRAME_WT, FRAME_FT
    n = tuple(c * sgn for c in tangential(t))
    mb.poly([hp(r + 0.012, t, z - wt / 2), hp(r - d + ft, t, z - wt / 2), hp(r - d + ft, t, z + wt / 2), hp(r + 0.012, t, z + wt / 2)],
            IRON, normal_u=n)
    mb.poly([hp(r - d + ft, t, z - fw / 2), hp(r - d, t, z - fw / 2), hp(r - d, t, z + fw / 2), hp(r - d + ft, t, z + fw / 2)],
            IRON, normal_u=n)


def hull_frames(mb, zone):
    """Ring frames from under the deck on one side, over the top, to the other side (replacing the old inside-out ribs)."""
    for z in FRAMES[zone]:
        r = r_in_at(z)
        prof = frame_profile(r, z)
        for a, b in split_spans(-112.0, 112.0, frame_cuts(z), 2.0):
            arc_lathe(mb, prof, IRON, a, b, max(2, int(math.ceil((b - a) / 10.5))))
            if a > -111.9:
                frame_cap(mb, r, z, a, -1)
            if b < 111.9:
                frame_cap(mb, r, z, b, 1)


def stringers(mb, z0, z1, gaps=None):
    """Flat-bar longitudinals at STRINGERS, following the hull radius (tapers included)."""
    gaps = gaps or {}
    for t in STRINGERS:
        for a, b in split_spans(z0, z1, gaps.get(t, ()), 0.05):
            n = 1 if Z_CYL_A <= a and b <= Z_CYL_B else max(2, int(math.ceil((b - a) / 0.3)))
            zs = [a + (b - a) * i / n for i in range(n + 1)]
            mb.sweep([(-0.007, -0.045), (0.007, -0.045), (0.007, 0.045), (-0.007, 0.045)],
                     [hp(r_in_at(z) - 0.035, t, z) for z in zs], IRON, up=radial(t))


# --- services -------------------------------------------------------------------------------------------------------

def svc_point(name, z):
    t, pr, _ = SERVICES[name]
    return hp(r_in_at(z) - PIPE_GAP - pr, t, z)


def frame_support(t, z):
    return hp(r_in_at(z) - FRAME_D + 0.003, t, z)


def wall_gland(mb, p, nz, pr, mat):
    """Bulkhead penetration: a collar round the pipe on a round doubler, on the face whose normal is (0, 0, nz)."""
    p = Vector(p)
    a = Vector((0.0, 0.0, nz))
    mb.cylinder(tuple(p - a * 0.004), tuple(p + a * 0.045), pr * 1.3 + 0.01, mat, segments=10)
    mb.cylinder(tuple(p - a * 0.004), tuple(p + a * 0.01), pr * 1.3 + 0.04, IRON, segments=10)


def blind_end(mb, p, axis, pr, mat):
    """A pipe stopped with a bolted blank flange."""
    a, u, v = parts.axes(axis)
    c = Vector(p)
    fr, t = pr * 1.6 + 0.024, 0.014 + pr * 0.12
    mb.cylinder(tuple(c - a * (t + 0.03)), tuple(c - a * t), pr * 0.98, mat, segments=10, radius1=pr * 1.22, caps=False)
    mb.cylinder(tuple(c - a * t), tuple(c), fr, mat, segments=10)
    mb.cylinder(tuple(c), tuple(c + a * (t * 0.8)), fr, IRON, segments=10)
    bc = (fr + pr * 1.25) / 2
    for k in range(6):
        ang = math.pi / 6 + 2 * math.pi * k / 6
        q = c + (u * math.cos(ang) + v * math.sin(ang)) * bc
        mb.cylinder(tuple(q - a * (t + 0.011)), tuple(q + a * (t * 0.8 + 0.011)), 0.0075, IRON, segments=6)


def service_run(mb, name, z0, z1, frames=(), joints=(), glands=(True, True), clamp_every=2):
    """Pipe along the hull from z0 to z1 (following the hull through a taper), clamped to the frames it passes,
    with flanged joints (screwed unions on the small lines) and bulkhead glands at the ends."""
    t, pr, mat = SERVICES[name]
    zl, zh = min(z0, z1), max(z0, z1)
    zs = [zl] + [z for z in (Z_CYL_A, Z_CYL_B) if zl + 0.05 < z < zh - 0.05] + [zh]
    if len(zs) == 2:
        mb.cylinder(svc_point(name, zl), svc_point(name, zh), pr, mat, segments=10, caps=False)
    else:
        mb.tube([svc_point(name, z) for z in zs], pr, mat, segments=10, caps=False)
    for k, zf in enumerate([f for f in sorted(frames) if zl + 0.06 < f < zh - 0.06]):
        if k % clamp_every == 0:
            parts.band_clamp(mb, svc_point(name, zf), (0, 0, 1), pr, frame_support(t, zf), IRON, segs=6)
    for zj in joints:
        if pr >= 0.04:
            parts.flange_pair(mb, svc_point(name, zj), (0, 0, 1), pr, mat, IRON, BLACK, n_bolts=6)
        else:
            parts.coupling(mb, svc_point(name, zj), (0, 0, 1), pr, BRASS)
    if glands[0]:
        wall_gland(mb, svc_point(name, zl), 1, pr, mat)
    if glands[1]:
        wall_gland(mb, svc_point(name, zh), -1, pr, mat)


def svc_valve(mb, name, z, wheel=RED, wheel_r=None):
    """Gate valve on a service main, its stem pointing into the boat (the handwheel hangs above head height)."""
    t, pr, mat = SERVICES[name]
    parts.gate_valve(mb, svc_point(name, z), (0, 0, 1), pr, tuple(-c for c in radial(t)), mat, wheel, BRASS, wheel_r=wheel_r)


def tee_gauge(mb, p, pr, out_dir, face_dir, cell, value, radius=0.055, stub=0.06):
    """Pressure gauge teed off a pipe at p: a brass stub along out_dir into the bottom of a gauge facing face_dir."""
    c, o = Vector(p), Vector(out_dir).normalized()
    mb.cylinder(tuple(c + o * (pr * 0.5)), tuple(c + o * (pr + stub + radius * 0.25)), 0.01, BRASS, segments=6)
    mb.cylinder(tuple(c + o * (pr + 0.012)), tuple(c + o * (pr + 0.04)), 0.019, BRASS, segments=6)
    gc = c + o * (pr + stub + radius)
    rot = face_rot(face_dir)
    m = trs(tuple(gc), rot)
    mb.cylinder(tuple(m @ Vector((0, 0, -0.04))), tuple(m @ Vector((0, 0, -0.005))), radius * 0.93, BLACK, segments=12)
    gauge(mb, tuple(gc), rot, radius, DIAL_CELLS[cell], value, segs=(14, 14))


def tray_run(mb, name, z0, z1, frames=(), rng=None, transits=(True, True), cables=4):
    """Ladder cable tray on the cylindrical hull: rails with lips, rungs, cables, brackets to the frames, and a
    multi-cable transit block where it meets a bulkhead (or an end plate)."""
    t = TRAYS[name]
    rad, tan = Vector(radial(t)), Vector(tangential(t))
    rb = TRAY_RB
    zl, zh = min(z0, z1), max(z0, z1)
    zc, L = (zl + zh) / 2, zh - zl

    def at(r, s, z):
        return Vector(hp(r, t, z)) + tan * s

    def place(p):
        return parts.frame_matrix(p, tan, rad)

    for s in (-1, 1):
        mb.box((0, 0, 0), (0.006, TRAY_D, L), IRON, m=place(at(rb - TRAY_D / 2, s * TRAY_W / 2, zc)))
        mb.box((0, 0, 0), (0.026, 0.005, L), IRON, m=place(at(rb - TRAY_D + 0.0025, s * (TRAY_W / 2 - 0.013), zc)))
    n = max(2, int(L / 0.3))
    for i in range(n):
        mb.box((0, 0, 0), (TRAY_W, 0.012, 0.025), IRON, m=place(at(rb - 0.006, 0.0, zl + (i + 0.5) * L / n)))
    rng = rng or random.Random(7)
    for k in range(cables):
        cr = 0.009 + 0.0035 * ((k * 7 + int(rng.random() * 3)) % 3)
        off = -TRAY_W / 2 + 0.035 + (TRAY_W - 0.07) * (k + 0.5) / cables
        mb.cylinder(tuple(at(rb - 0.012 - cr, off, zl)), tuple(at(rb - 0.012 - cr, off, zh)), cr, RUB if k % 2 == 0 else BLACK,
                    segments=6, caps=False)
    for zf in frames:
        if zl + 0.05 < zf < zh - 0.05:
            for s in (-1, 1):
                ln = (R_IN - FRAME_D) - rb + 0.008
                mb.box((0, 0, 0), (0.03, ln, 0.04), IRON, m=place(at(rb + ln / 2 - 0.004, s * (TRAY_W / 2 - 0.025), zf)))
    for zz, on, nz in ((zl, transits[0], 1), (zh, transits[1], -1)):
        if on == "end":
            mb.box((0, 0, 0), (TRAY_W + 0.012, TRAY_D, 0.008), IRON, m=place(at(rb - TRAY_D / 2, 0.0, zz)))
        elif on:
            p = at(rb - TRAY_D / 2, 0.0, zz + nz * 0.035)
            mb.box((0, 0, 0), (TRAY_W + 0.08, TRAY_D + 0.07, 0.078), IRON, m=place(p - Vector((0, 0, nz * 0.004))), bevel=0.008)
            mb.box((0, 0, 0), (TRAY_W + 0.02, TRAY_D + 0.02, 0.012), BLACK, m=place(p + Vector((0, 0, nz * 0.036))))


def conduit(mb, pts, r=0.012, mat=IRON):
    mb.tube([tuple(p) for p in pts], r, mat, segments=6, bend=0.05, bend_steps=2)


def lamp_feed(mb, x, y_top, z, tray):
    """A ceiling lamp's stem up to the hull with a junction box there, and conduit over the hull into a cable tray."""
    r = r_in_at(z)
    yh = hull_y(x, z)
    tl = math.degrees(math.atan2(x, yh))
    if yh - y_top > 0.08:
        mb.cylinder((x, y_top - 0.01, z), (x, yh - 0.05, z), 0.014, IRON, segments=8)
        parts.junction_box(mb, parts.frame_matrix(hp(r, tl, z), (0.0, 0.0, -1.0), tangential(tl)), 0.1, 0.1, 0.05, IRON, IRON, BRASS)
    else:
        mb.box((x, (y_top + yh) / 2, z), (0.13, yh - y_top + 0.02, 0.13), IRON, bevel=0.006)
    tt = TRAYS[tray]
    n = max(2, int(abs(tt - tl) / 12.0))
    pts = [hp(r - 0.016, tl + (tt - tl) * i / n, z) for i in range(n + 1)]
    pts.append(hp(TRAY_RB - 0.02, tt, z))
    conduit(mb, pts, 0.011)


# --- doors, floors ----------------------------------------------------------------------------------------------------

def outline_walk(path2d, spacing, start=0.1, end=0.1):
    """Points along a 2D polyline every `spacing` m (from `start` to `end` before the ends): (x, y, nx, ny), where n is the
    in-plane normal to the right of travel (outward for the counter-clockwise door outlines)."""
    segs = []
    for (x0, y0), (x1, y1) in zip(path2d, path2d[1:]):
        ln = math.hypot(x1 - x0, y1 - y0)
        if ln > 1e-9:
            segs.append((x0, y0, (x1 - x0) / ln, (y1 - y0) / ln, ln))
    total = sum(s[4] for s in segs)
    out = []
    d = start
    while d <= total - end + 1e-9:
        acc = 0.0
        for x0, y0, tx, ty, ln in segs:
            if acc + ln >= d:
                u = d - acc
                out.append((x0 + tx * u, y0 + ty * u, ty, -tx))
                break
            acc += ln
        d += spacing
    return out


def door_coaming(mb, edge, zf, s, m=blib.IDENTITY, lip=0.05, band=0.11, bolt_step=0.32, dogs=(), hinge=None, bolt_skip=()):
    """Raised coaming round a door opening on one face of its wall: a flat-bar lip lining the opening edge (so the
    clear opening is unchanged) standing `lip` proud, and a bolted doubler band round it, plus dog wedges and the hinge
    brackets of a door long since taken off. edge: the opening outline (local x, y; counter-clockwise from the bottom
    left, as rounded_top_outline); zf: the face plane (local z); s: +1/-1, the side of the face (local z direction);
    m: local -> sub space. dogs: 'L'/'R' + height above the sill (on the jambs) or 'T' + offset from the centre (head).
    bolt_skip: local (x0, x1, y0, y1) boxes left without bolts (clear of a lever's sweep)."""
    lw, tb = 0.024, 0.012
    path2d = [edge[1]] + edge[2:] + [edge[0]]
    path = [(x, y, zf) for x, y in path2d]
    if s > 0:
        prof = [(0.0, 0.0), (lw + band, 0.0), (lw + band, tb), (lw, tb), (lw, lip), (0.0, lip)]
    else:
        prof = [(0.0, 0.0), (0.0, -lip), (lw, -lip), (lw, -tb), (lw + band, -tb), (lw + band, 0.0)]
    mb.sweep(prof, path, BLACK, up=(0, 0, 1), m=m)   # dark enamel frame; bolts, dogs and hinges stay bare iron
    R = m.to_3x3()
    nz = (R @ Vector((0, 0, s))).normalized()
    for x, y, nx, ny in outline_walk(path2d, bolt_step, 0.12, 0.12):
        o = lw + band * 0.55
        bx, by = x + nx * o, y + ny * o
        if any(x0 <= bx <= x1 and y0 <= by <= y1 for x0, x1, y0, y1 in bolt_skip):
            continue
        parts.stud(mb, tuple(m @ Vector((bx, by, zf + s * tb))), tuple(nz), 0.009, 0.008, IRON)
    xs = [p[0] for p in edge]
    xl, xr = min(xs), max(xs)
    ytop = max(p[1] for p in edge)
    for d in dogs:
        if d[0] == "T":
            c = ((xl + xr) / 2 + float(d[1:]), ytop + lw + 0.035, zf + s * (tb + 0.016))
            size = (0.07, 0.032, 0.032)
        else:
            x = xr + lw + 0.035 if d[0] == "R" else xl - lw - 0.035
            c = (x, edge[0][1] + float(d[1:]), zf + s * (tb + 0.016))
            size = (0.032, 0.07, 0.032)
        mb.box(c, size, IRON, m=m, bevel=0.008)
    if hinge:
        hx = xr + lw + 0.13 if hinge == "R" else xl - lw - 0.13
        for yy in (0.42, ytop - edge[0][1] - 0.5):
            y = edge[0][1] + yy
            mb.box((hx, y, zf + s * (tb + 0.014) / 2), (0.1, 0.17, tb + 0.018), IRON, m=m, bevel=0.004)
            k0 = m @ Vector((hx, y - 0.075, zf + s * (tb + 0.04)))
            k1 = m @ Vector((hx, y + 0.075, zf + s * (tb + 0.04)))
            mb.cylinder(tuple(k0), tuple(k1), 0.026, IRON, segments=10)
            mb.box((hx, y, zf + s * (tb + 0.024)), (0.03, 0.15, 0.03), IRON, m=m)
            up = (R @ Vector((0, 1, 0))).normalized()
            mb.cylinder(tuple(k1), tuple(k1 + up * 0.014), 0.017, BRASS, segments=8)


def floor_edges(mb, za, zb, skip=None):
    """Along both deck edges: a bilge grating over the dark gutter with a curb angle along its inboard edge, and a
    tread-plate kick plate on the hull above it. skip: {side: [(z0, z1)]} stretches left plain."""
    skip = skip or {}
    for side in (-1, 1):
        for a, b in split_spans(za, zb, skip.get(side, ()), 0.1):
            cyl = Z_CYL_A <= a and b <= Z_CYL_B
            n = max(1, int(math.ceil((b - a) / (5.0 if cyl else 0.5))))
            zs = [a + (b - a) * i / n for i in range(n + 1)]
            for z0, z1 in zip(zs, zs[1:]):
                w0 = wall_x(FLOOR, z0) - 0.02
                w1 = wall_x(FLOOR, z1) - 0.02
                g = [(side * (w0 - 0.26), z0), (side * (w0 - 0.004), z0), (side * (w1 - 0.004), z1), (side * (w1 - 0.26), z1)]
                mb.poly([(x, FLOOR + 0.014, z) for x, z in g], GRATE, normal_u=(0, 1, 0))
                mb.poly([(side * (w0 - 0.26), FLOOR + 0.006, z0), (side * (w0 - 0.12), FLOOR + 0.006, z0),
                         (side * (w1 - 0.12), FLOOR + 0.006, z1), (side * (w1 - 0.26), FLOOR + 0.006, z1)], BLACK, normal_u=(0, 1, 0))
                ci0, ci1, co0, co1 = side * (w0 - 0.285), side * (w1 - 0.285), side * (w0 - 0.26), side * (w1 - 0.26)
                yc = FLOOR + 0.024
                mb.poly([(ci0, yc, z0), (co0, yc, z0), (co1, yc, z1), (ci1, yc, z1)], IRON, normal_u=(0, 1, 0))
                mb.poly([(ci0, FLOOR, z0), (ci0, yc, z0), (ci1, yc, z1), (ci1, FLOOR, z1)], IRON, normal_u=(-side, 0, 0))
                mb.poly([(co0, FLOOR + 0.012, z0), (co0, yc, z0), (co1, yc, z1), (co1, FLOOR + 0.012, z1)], IRON, normal_u=(side, 0, 0))
                ks = []
                for z in (z0, z1):
                    r = r_in_at(z)
                    ks.append((side * math.degrees(math.acos(FLOOR / r)), side * math.degrees(math.acos((FLOOR + 0.17) / r)), r))
                (tf0, tk0, r0), (tf1, tk1, r1) = ks
                tm = (tk0 + tf0) / 2
                mb.poly([hp(r0 - 0.006, tf0, z0), hp(r0 - 0.006, tk0, z0), hp(r1 - 0.006, tk1, z1), hp(r1 - 0.006, tf1, z1)], TREAD,
                        normal_u=tuple(-c for c in radial(tm)))
                mb.poly([hp(r0 - 0.006, tk0, z0), hp(r0 + 0.002, tk0, z0), hp(r1 + 0.002, tk1, z1), hp(r1 - 0.006, tk1, z1)], IRON,
                        normal_u=tuple(-side * c for c in tangential(tk0)))
            for z, nz in ((a, -1), (b, 1)):
                w = wall_x(FLOOR, z) - 0.02
                mb.poly([(side * (w - 0.285), FLOOR, z), (side * (w - 0.26), FLOOR, z), (side * (w - 0.26), FLOOR + 0.024, z),
                         (side * (w - 0.285), FLOOR + 0.024, z)], IRON, normal_u=(0, 0, nz))


# --- wall equipment ---------------------------------------------------------------------------------------------------

def wall_cabinet(mb, side, z0, z1, y0, y1, depth, mat, gap=0.012, bevel=0.008):
    """Upright box (y0..y1, z0..z1) off the side wall on angle brackets; returns the x of its front face."""
    ym = max(abs(y0), abs(y1))
    xb = min(math.sqrt(max(0.0, r_in_at(z) ** 2 - ym * ym)) for z in (z0, z1)) - gap
    xf = xb - depth
    mb.box((side * (xb + xf) / 2, (y0 + y1) / 2, (z0 + z1) / 2), (depth, y1 - y0, z1 - z0), mat, bevel=bevel)
    for y in (y0 + 0.06, y1 - 0.06):
        for zz in (z0 + 0.04, z1 - 0.04):
            ln = wall_x(y, zz) - xb
            if ln > 0.012:
                mb.box((side * (xb + ln / 2), y, zz), (ln + 0.02, 0.03, 0.03), IRON)
    return side * xf


def breaker_board(mb, side, z0, z1, y0, y1, depth, rng, meter="Amperes", rows=3, label=None):
    """Switchboard: green cabinet, black panel with rows of breakers (most on, a couple tripped red), label strips, a
    meter and a brass isolator handle, cable glands on top."""
    xf = wall_cabinet(mb, side, z0, z1, y0, y1, depth, GREEN)
    w, h = z1 - z0, y1 - y0
    zc, yc = (z0 + z1) / 2, (y0 + y1) / 2
    m = front_m(xf, yc, zc, side)
    mb.box((0, -h * 0.12, 0.003), (w - 0.06, h * 0.6, 0.006), BLACK, m=m)
    cols = max(3, int((w - 0.1) / 0.065))
    for i in range(rows):
        yy = -h * 0.12 + h * 0.6 * ((i + 0.5) / rows - 0.5)
        mb.box((0, yy + h * 0.6 / rows * 0.36, 0.0075), (w - 0.1, 0.012, 0.003), CREAM, m=m)
        for j in range(cols):
            xx = (w - 0.12) * ((j + 0.5) / cols - 0.5)
            mb.box((xx, yy - 0.004, 0.013), (0.032, 0.05, 0.02), BLACK, m=m)
            on = rng.random() < 0.82
            mb.box((xx, yy + (0.01 if on else -0.018), 0.026), (0.011, 0.022, 0.012), CREAM if on else RED, m=m)
    gauge(mb, tuple(m @ Vector((w * 0.22, h * 0.34, 0.0))), face_rot(m.to_3x3() @ Vector((0, 0, 1))), 0.05, DIAL_CELLS[meter],
          rng.uniform(0.35, 0.7), segs=(14, 14))
    mb.box((-w * 0.22, h * 0.34, 0.01), (0.07, 0.07, 0.02), BLACK, m=m, bevel=0.004)
    mb.box((-w * 0.22, h * 0.34 - 0.01, 0.035), (0.016, 0.07, 0.03), BRASS, m=m, bevel=0.004)
    for k in (-1, 0, 1):
        g = m @ Vector((k * w * 0.25, h / 2, -depth / 2))
        mb.cylinder(tuple(g - Vector((0, 0.01, 0))), tuple(g + Vector((0, 0.03, 0))), 0.016, BRASS, segments=6)
    parts.placard(mb, m @ trs((0, h / 2 - 0.035, 0.0)), min(0.2, w * 0.5), 0.04, CREAM, BLACK, rng, lines=1, screw_mat=BRASS,
                  label=label)
    return xf, m


def phone_box(mb, side, z, y, rng):
    """Sound-powered telephone: black box, bell on top, handset on a hook, crank, label."""
    w, h, d = 0.16, 0.26, 0.09
    xf = wall_cabinet(mb, side, z - w / 2, z + w / 2, y - h / 2, y + h / 2, d, BLACK, bevel=0.01)
    m = front_m(xf, y, z, side)
    mb.lathe([(0.0, 0.0), (0.05, 0.0), (0.046, 0.024), (0.028, 0.042), (0.0, 0.048)], BRASS, segments=10,
             m=m @ trs((0, h / 2 - 0.004, -d / 2)))
    mb.box((w / 2 + 0.006, 0.075, -d * 0.45), (0.016, 0.02, 0.026), BRASS, m=m)
    hx = w / 2 + 0.03
    mb.box((hx, 0.0, -d * 0.45), (0.03, 0.19, 0.03), BLACK, m=m, bevel=0.008)
    for yy in (0.095, -0.095):
        mb.cylinder(tuple(m @ Vector((hx, yy, -d * 0.45 - 0.012))), tuple(m @ Vector((hx, yy, -d * 0.45 + 0.03))), 0.028, BLACK, segments=8)
    mb.cylinder(tuple(m @ Vector((-w / 2 + 0.004, 0.02, -d / 2))), tuple(m @ Vector((-w / 2 - 0.03, 0.02, -d / 2))), 0.009, BRASS, segments=6)
    mb.box((-w / 2 - 0.034, -0.015, -d / 2), (0.01, 0.08, 0.016), BLACK, m=m)
    mb.cylinder(tuple(m @ Vector((-w / 2 - 0.038, -0.05, -d / 2))), tuple(m @ Vector((-w / 2 - 0.068, -0.05, -d / 2))), 0.011, WOOD, segments=6)
    parts.placard(mb, m @ trs((0, -0.07, 0.0)), 0.11, 0.05, CREAM, BLACK, rng, lines=2, screw_mat=BRASS, label="phone")


def first_aid(mb, side, z, y):
    w, h, d = 0.3, 0.22, 0.1
    xf = wall_cabinet(mb, side, z - w / 2, z + w / 2, y - h / 2, y + h / 2, d, CREAM, bevel=0.012)
    m = front_m(xf, y, z, side)
    mb.box((0, 0, 0.002), (0.12, 0.036, 0.004), RED, m=m)
    mb.box((0, 0, 0.003), (0.036, 0.12, 0.006), RED, m=m)
    mb.box((0, h / 2 - 0.022, 0.008), (0.07, 0.014, 0.016), BRASS, m=m, bevel=0.003)
    for yy in (-h / 2 + 0.04, h / 2 - 0.04):
        mb.cylinder(tuple(m @ Vector((-w / 2 + 0.006, yy - 0.025, 0.0))), tuple(m @ Vector((-w / 2 + 0.006, yy + 0.025, 0.0))), 0.008, BRASS, segments=6)


def clipboard(mb, side, z, y, rng):
    """Clipboard of log sheets hanging from a hook on the hull."""
    t = side * math.degrees(math.acos(max(-1.0, min(1.0, y / r_in_at(z)))))
    m = hull_m(side, t, z, 0.0)
    w, h = 0.23, 0.32
    mb.box((0, 0, 0.006), (w, h, 0.008), WOOD, m=m, bevel=0.002)
    mb.poly([(w / 2 - 0.015, -h / 2 + 0.015, 0.0125), (-w / 2 + 0.015, -h / 2 + 0.015, 0.0125), (-w / 2 + 0.015, h / 2 - 0.05, 0.0125),
             (w / 2 - 0.015, h / 2 - 0.05, 0.0125)], CHART, normal_u=(0, 0, 1), m=m,
            uvs=[(0.62, 0.08), (0.92, 0.08), (0.92, 0.5), (0.62, 0.5)])
    for i in range(6):
        lw = (w - 0.06) * rng.uniform(0.5, 0.95)
        yy = h / 2 - 0.08 - i * 0.035
        mb.poly([(w / 2 - 0.03, yy, 0.014), (w / 2 - 0.03 - lw, yy, 0.014), (w / 2 - 0.03 - lw, yy + 0.008, 0.014),
                 (w / 2 - 0.03, yy + 0.008, 0.014)], BLACK, normal_u=(0, 0, 1), m=m)
    mb.box((0, h / 2 - 0.025, 0.016), (0.09, 0.03, 0.014), BRASS, m=m, bevel=0.004)
    parts.stud(mb, tuple(m @ Vector((0, h / 2 + 0.01, 0.0))), tuple(m.to_3x3() @ Vector((0, 0, 1))), 0.007, 0.02, BRASS)


def wall_extinguisher(mb, side, z, y_base, radius=0.075, height=0.55):
    """Extinguisher in a wall bracket: back plate on standoffs, a shelf under it and a strap round it."""
    ym = max(abs(y_base), abs(y_base + height))
    xb = wall_x(ym, z) - 0.02
    cx = side * (xb - 0.014 - radius)
    yc = y_base + height * 0.5
    mb.box((side * (xb - 0.004), yc, z), (0.008, height * 0.75, 0.13), IRON)
    for y in (y_base + height * 0.18, y_base + height * 0.82):
        ln = wall_x(y, z) - xb
        mb.box((side * (xb + ln / 2 - 0.004), y, z), (ln + 0.02, 0.03, 0.04), IRON)
    mb.box((side * (xb - 0.012 - radius), y_base - 0.006, z), (2 * radius + 0.026, 0.012, 2 * radius * 0.9), IRON)
    mb.ring((cx, y_base + height * 0.62, z), (0, 1, 0), radius + 0.007, radius - 0.002, 0.03, IRON, segments=12)
    parts.extinguisher(mb, (cx, y_base, z), (0, 1, 0), (-side, 0, 0), radius, height, RED, BRASS, BLACK)
    m = front_m(cx - side * radius, y_base + height * 0.4, z, side)
    mb.box((0, 0, -0.004), (0.06, 0.09, 0.008), CREAM, m=m)


def wall_lamp(mb, side, z, y):
    """Small bunk lamp: a brass box on the hull with an amber lens."""
    t = side * math.degrees(math.acos(max(-1.0, min(1.0, y / r_in_at(z)))))
    m = hull_m(side, t, z, 0.0)
    mb.box((0, 0, 0.02), (0.12, 0.08, 0.05), BRASS, m=m, bevel=0.01)
    mb.box((0, -0.008, 0.047), (0.08, 0.035, 0.012), AMBER, m=m, bevel=0.004)
    mb.box((0.045, 0.028, 0.047), (0.012, 0.012, 0.016), BLACK, m=m)


def tray_drop(mb, tray, z, target, r=0.012):
    """Conduit from a cable tray down the wall (behind the tray, clipped to the stringer) into the top of a box."""
    tt = TRAYS[tray]
    side = 1 if tt > 0 else -1
    tx, ty, tz = target
    rr = r_in_at(z)
    t_end = side * math.degrees(math.acos(max(-1.0, min(1.0, (ty + 0.12) / rr))))
    rc = rr - 0.088
    n = max(2, int(abs(t_end - tt) / 12.0))
    pts = [hp(TRAY_RB - 0.02, tt, z)] + [hp(rc, tt + (t_end - tt) * i / n, z) for i in range(1, n + 1)]
    conduit(mb, pts + [(tx, ty + 0.05, tz), (tx, ty - 0.012, tz)], r)


def sail_hatch(mb, x, z):
    """Trunk to the sail over the crew ladder: coaming tube into the hull, bolted flange, and the shut hatch with its
    handwheel and dogs."""
    rt, yb = 0.25, 2.03
    top = hull_y(max(0.0, abs(x) - rt - 0.03), z) + 0.02
    mb.ring((x, (yb + top) / 2, z), (0, 1, 0), rt + 0.022, rt, top - yb, IRON, segments=20)
    mb.ring((x, yb + 0.01, z), (0, 1, 0), rt + 0.07, rt, 0.02, IRON, segments=20)
    parts.bolt_ring(mb, (x, yb, z), (0, -1, 0), rt + 0.047, 10, 0.008, 0.008, IRON)
    mb.cylinder((x, 2.2, z), (x, 2.218, z), rt - 0.002, IRON, segments=20)
    mb.cylinder((x, 2.2, z), (x, 2.12, z), 0.016, IRON, segments=6)
    parts.handwheel(mb, (x, 2.12, z), (0, -1, 0), 0.1, RED, BRASS)
    for k in range(4):
        a = math.radians(45 + 90 * k)
        mb.box((0, 0, 0), (0.1, 0.018, 0.026), IRON, m=trs((x + 0.17 * math.cos(a), 2.19, z + 0.17 * math.sin(a)), (0, -math.degrees(a), 0)))


def hatch_rim(mb):
    """Raised rim round the boarding hatch on the inner hull (the frames it interrupts end on it), with bolts."""
    z0, z1, t0, t1 = DOOR["z0"], DOOR["z1"], DOOR_T0, DOOR_T1
    w, ht = HATCH_RIM, 0.035
    tt = t1 + HATCH_RIM_DEG
    for zc in (z0 - w / 2, z1 + w / 2):
        mb.sweep([(-0.012, -w / 2), (ht, -w / 2), (ht, w / 2), (-0.012, w / 2)], [hp(R_IN, t0 + (tt - t0) * i / 10, zc) for i in range(11)],
                 IRON, up=(0, 0, 1))
        for i in range(1, 9):
            t = t0 + (tt - t0) * i / 9
            parts.stud(mb, hp(R_IN - ht, t, zc), tuple(-c for c in radial(t)), 0.009, 0.008, IRON)
    tm = t1 + HATCH_RIM_DEG / 2
    mb.sweep([(-w / 2, -ht), (w / 2, -ht), (w / 2, 0.012), (-w / 2, 0.012)], [hp(R_IN, tm, z0), hp(R_IN, tm, z1)], IRON, up=radial(tm))
    for i in range(1, 9):
        parts.stud(mb, hp(R_IN - ht, tm, z0 + (z1 - z0) * i / 9), tuple(-c for c in radial(tm)), 0.009, 0.008, IRON)


def grab_handle_mounts(mb):
    """Standoffs from the airlock's grab handles (they stood clear of the hull) to the hull, with foot plates."""
    for z in (-0.9, 1.6):
        for y in (0.2, 1.0):
            xh = wall_x(y, z)
            mb.cylinder((-2.04, y, z), (-(xh + 0.01), y, z), 0.014, BRASS, segments=8)
            mb.cylinder((-(xh - 0.008), y, z), (-(xh + 0.006), y, z), 0.035, BRASS, segments=8)


def bottle_rack(mb, zf, xs):
    """Air bottles standing against a bulkhead face (z = zf, room toward -z) in a strapped rack."""
    r, h = 0.09, 0.92
    zc = zf - 0.03 - r
    for x in xs:
        parts.bottle(mb, (x, FLOOR - 0.002, zc), (0, 1, 0), r, h, OCHRE, CREAM, BRASS, BLACK)
    x0, x1 = min(xs) - 0.14, max(xs) + 0.14
    for y in (FLOOR + 0.32, FLOOR + 0.72):
        mb.box(((x0 + x1) / 2, y, zf - 0.013), (x1 - x0, 0.045, 0.034), IRON)
        for x in xs:
            mb.ring((x, y, zc), (0, 1, 0), r + 0.007, r - 0.002, 0.035, BLACK, segments=12)
        for x in (x0 + 0.03, x1 - 0.03):
            parts.stud(mb, (x, y, zf - 0.03), (0, 0, -1), 0.009, 0.008, IRON)


def airlock_gear(mb, zf, rng):
    """Aft end of the airlock (B3's face at z = zf, room toward +z): a gear locker and a hook board with hoses."""
    x0, x1 = -1.95, -1.42
    d = 0.28
    mb.box(((x0 + x1) / 2, FLOOR + 0.65, zf + d / 2 - 0.004), (x1 - x0, 1.3, d + 0.008), GREEN, bevel=0.015)
    for i in range(4):
        mb.box(((x0 + x1) / 2, FLOOR + 1.12 - i * 0.045, zf + d + 0.002), (0.3, 0.012, 0.01), BLACK)
    mb.box((x1 - 0.06, FLOOR + 0.75, zf + d + 0.008), (0.02, 0.16, 0.02), BRASS, bevel=0.004)
    m = parts.frame_matrix(((x0 + x1) / 2, FLOOR + 0.42, zf + d), (-1.0, 0.0, 0.0), (0.0, 1.0, 0.0))
    parts.placard(mb, m, 0.22, 0.12, HAZ, BLACK, rng, lines=0, label="gear_hazard")
    parts.placard(mb, m @ trs((0, 0.16, 0)), 0.2, 0.07, CREAM, BLACK, rng, lines=2, screw_mat=BRASS, label="gear")
    mb.box((-1.02, FLOOR + 1.85, zf + 0.012), (0.62, 0.09, 0.03), WOOD, bevel=0.005)
    for k, x in enumerate((-1.25, -1.02, -0.79)):
        mb.cylinder((x, FLOOR + 1.85, zf + 0.025), (x, FLOOR + 1.85, zf + 0.085), 0.008, BRASS, segments=6)
        mb.cylinder((x, FLOOR + 1.84, zf + 0.085), (x, FLOOR + 1.9, zf + 0.085), 0.008, BRASS, segments=6)
        parts.stud(mb, (x + 0.09, FLOOR + 1.85, zf + 0.027), (0, 0, 1), 0.008, 0.005, BRASS)
    for x, rr in ((-1.25, 0.13), (-0.79, 0.11)):
        for j in range(3):
            mb.torus((x, FLOOR + 1.85 - rr + 0.012, zf + 0.06 + j * 0.016), (0, 0, 1), rr - j * 0.008, 0.012, RUB if j % 2 == 0 else BLACK,
                     seg_major=14, seg_minor=4)


# --- zone layouts -----------------------------------------------------------------------------------------------------

def detail_cockpit(mb):
    rng = random.Random(11)
    f0 = B1 + 0.07
    fr = FRAMES["Cockpit"]
    hull_frames(mb, "Cockpit")
    stringers(mb, f0, 8.5)
    # The red fire main and the copper LP air come through B1 and join the two dash feed pipes over the seat (the
    # joint flanges hide the change of bore); the feed pipes now end in a brass manifold strapped over the dome rim.
    for name, sx in (("S1", 1), ("P1", -1)):
        t, pr, mat = SERVICES[name]
        end = Vector((sx * 0.5, 2.05, 7.55))
        d = Vector((-sx * 0.1, -0.15, 1.05)).normalized()
        pts = [svc_point(name, f0), svc_point(name, 7.12), tuple(end - d * 0.14), tuple(end)]
        mb.tube(pts, pr, mat, segments=10, bend=0.12, caps=False)
        wall_gland(mb, pts[0], 1, pr, mat)
        parts.flange_pair(mb, tuple(end), tuple(d), pr, mat, IRON, BLACK, n_bolts=6)
        parts.band_clamp(mb, svc_point(name, fr[0]), (0, 0, 1), pr, frame_support(t, fr[0]), IRON, segs=6)
    mb.box((0, 1.43, 9.27), (0.62, 0.12, 0.12), BRASS, bevel=0.012)
    for x in (-0.24, 0.24):
        yh = hull_y(abs(x), 9.27)
        mb.box((x, (1.49 + yh) / 2 + 0.005, 9.27), (0.035, yh - 1.49 + 0.03, 0.06), IRON)
    for x in (-0.12, 0.12):
        parts.stud(mb, (x, 1.43, 9.21), (0, 0, -1), 0.012, 0.01, BRASS)
    # fresh water: an isolating valve and a blank just inside the cockpit
    t, pr, mat = SERVICES["S2"]
    mb.cylinder(svc_point("S2", f0), svc_point("S2", 6.93), pr, mat, segments=10, caps=False)
    wall_gland(mb, svc_point("S2", f0), 1, pr, mat)
    svc_valve(mb, "S2", 6.76)
    blind_end(mb, svc_point("S2", 6.93), (0, 0, 1), pr, mat)
    # hydraulics down the starboard wall into the ballast panel, HP air down the port wall into the gauge panel
    for name, side in (("S3", 1), ("P2", -1)):
        t, pr, mat = SERVICES[name]
        rc = R_IN - PIPE_GAP - pr
        pts = [svc_point(name, f0), svc_point(name, 7.17), hp(rc, side * 52.0, 7.25), hp(rc, side * 62.0, 7.27),
               hp(rc, side * 70.0, 7.3), (side * 2.0, 0.68, 7.62), (side * 2.0, 0.58, 7.7)]
        mb.tube(pts, pr, mat, segments=8, bend=0.07, caps=False)
        wall_gland(mb, pts[0], 1, pr, mat)
        parts.coupling(mb, svc_point(name, 6.85), (0, 0, 1), pr, BRASS)
        mb.cylinder((side * 2.0, 0.6, 7.7), (side * 2.0, 0.63, 7.7), pr * 1.5 + 0.008, BRASS, segments=8)
    # cable trays end over the walkway; conduit drops into the side panels
    for name, side in (("T1", 1), ("T2", -1)):
        tray_run(mb, name, f0, 7.3, fr, rng, transits=(True, "end"))
        tt = TRAYS[name]
        pts = [hp(TRAY_RB - 0.03, tt, 7.27), hp(TRAY_RB - 0.03, tt, 7.36), hp(2.21, side * 58.0, 7.42), hp(2.21, side * 66.0, 7.47),
               hp(r_in_at(7.62) - 0.06, side * 72.0, 7.62), (side * 2.03, 0.68, 7.76), (side * 2.03, 0.585, 7.8)]
        conduit(mb, pts)
        mb.cylinder((side * 2.03, 0.6, 7.8), (side * 2.03, 0.625, 7.8), 0.02, BRASS, segments=6)
    # the side panels stood clear of the hull at their aft end: angle brackets
    for side in (-1, 1):
        for y in (0.0, 0.5):
            ln = wall_x(y, 7.62) - 2.06
            mb.box((side * (2.06 + ln / 2 - 0.004), y, 7.62), (ln + 0.02, 0.03, 0.04), IRON)
    # bolt heads round the dome clamp ring's inner face
    for k in range(20):
        a = 2 * math.pi * (k + 0.5) / 20
        parts.stud(mb, (1.33 * math.cos(a), 1.33 * math.sin(a), Z_DOME - 0.08), (0, 0, -1), 0.013, 0.012, IRON)
    # walkway walls: extinguisher (port), telephone (starboard), the boat's log on a clipboard by the door
    wall_extinguisher(mb, -1, 7.23, -0.45)
    phone_box(mb, 1, 7.23, 0.45, rng)
    clipboard(mb, 1, 6.83, 0.6, rng)
    floor_edges(mb, f0, 8.7)


def detail_crew(mb):
    rng = random.Random(23)
    f0, f1 = B2 + 0.07, B1 - 0.07
    fr = FRAMES["Crew"]
    hull_frames(mb, "Crew")
    stringers(mb, f0, f1)
    joints = {"S1": (3.8, 5.25), "S2": (4.52, 5.9), "S3": (3.8, 5.9), "P1": (3.8, 5.25), "P2": (4.52,)}
    for name in SERVICES:
        service_run(mb, name, f0, f1, fr, joints[name])
    tray_run(mb, "T1", f0, f1, fr, rng)
    tray_run(mb, "T2", f0, f1, fr, rng)
    svc_valve(mb, "S1", 4.52)
    svc_valve(mb, "P1", 5.9, wheel=BLACK, wheel_r=0.07)
    tee_gauge(mb, svc_point("S2", 3.8), SERVICES["S2"][1], (0, -1, 0), (-1, 0, 0), "Pressure", 0.58)
    lamp_feed(mb, 0.05, 2.21, 3.9, "T1")
    lamp_feed(mb, 0.05, 2.21, 5.9, "T2")
    sail_hatch(mb, -0.45, 2.95)
    # port: chart lamp over the table, the log on a clipboard, first aid over the lockers
    tb = -math.degrees(math.acos(0.98 / R_IN))
    mb.cylinder(hp(R_IN + 0.005, tb, 5.6), hp(R_IN - 0.015, tb, 5.6), 0.045, BRASS, segments=10)
    mb.tube([hp(R_IN - 0.01, tb, 5.6), (-2.02, 1.02, 5.6), (-1.82, 0.95, 5.6), (-1.64, 0.72, 5.6)], 0.011, BRASS, segments=6, bend=0.08)
    mb.lathe([(0.0, 0.0), (0.08, 0.0), (0.035, 0.09), (0.0, 0.1)], GREEN, segments=12, m=trs((-1.64, 0.62, 5.6)),
             mats=[AMBER, GREEN, GREEN])
    clipboard(mb, -1, 4.75, 0.62, rng)
    first_aid(mb, -1, 3.3, 1.4)
    # starboard: bunk lamps, a curtain rail between the bunk posts, locker labels
    wall_lamp(mb, 1, 5.88, 0.02)
    wall_lamp(mb, 1, 5.88, 1.04)
    mb.cylinder((1.1, 1.355, 4.47), (1.1, 1.355, 6.33), 0.01, BRASS, segments=6)
    for k in range(5):
        mb.torus((1.1, 1.355, 4.7 + k * 0.17), (0, 0, 1), 0.013, 0.004, BRASS, seg_major=8, seg_minor=3)
    parts.placard(mb, parts.frame_matrix((1.47, 0.72, 3.25), (0.0, 0.0, 1.0), (0.0, 1.0, 0.0)), 0.16, 0.06, CREAM, BLACK, rng, 2, BRASS,
                  label="locker_1")
    for z, label in ((2.95, "locker_2"), (3.6, "locker_3")):
        parts.placard(mb, parts.frame_matrix((-1.555, 0.72, z), (0.0, 0.0, -1.0), (0.0, 1.0, 0.0)), 0.16, 0.06, CREAM, BLACK, rng, 2, BRASS,
                      label=label)
    floor_edges(mb, f0, f1)


def detail_mid(mb):
    rng = random.Random(37)
    f0, f1 = B3 + 0.07, B2 - 0.07
    fr = FRAMES["Mid"]
    hull_frames(mb, "Mid")
    stringers(mb, f0, f1, gaps={-60.0: ((DOOR["z0"] - HATCH_RIM - 0.02, DOOR["z1"] + HATCH_RIM + 0.02),)})
    # the services over the corridor; on the port side the LP air runs above the airlock ceiling (the HP air too, out
    # of sight, so it is left out) and the port cable tray runs inside the airlock
    joints = {"S1": (-0.4, 1.6), "S2": (-0.4, 1.6), "S3": (0.85,), "P1": (0.3,)}
    for name in ("S1", "S2", "S3", "P1"):
        service_run(mb, name, f0, f1, fr, joints[name])
    tray_run(mb, "T1", f0, f1, fr, rng)
    tray_run(mb, "T2", f0, f1, fr, rng)
    svc_valve(mb, "S2", 0.9)
    tee_gauge(mb, svc_point("S1", 0.3), SERVICES["S1"][1], (0, -1, 0), (-1, 0, 0), "Pressure", 0.66)
    lamp_feed(mb, 0.8, 2.18, 1.4, "T1")
    lamp_feed(mb, 0.8, 2.19, 0.3, "T1")
    hatch_rim(mb)
    grab_handle_mounts(mb)
    # airlock: air bottles against B2, gear locker and hoses against B3, ceiling beams, first aid on the inner wall
    bottle_rack(mb, f1, (-1.06, -1.28, -1.5, -1.72))
    airlock_gear(mb, f0, rng)
    for z in (-0.95, 1.55):
        mb.box((-1.11, AIR_TOP - 0.028, z), (0.98, 0.06, 0.05), IRON)
    mf = parts.frame_matrix((AIR_X - 0.04, 1.05, 2.28), (0.0, 0.0, 1.0), (0.0, 1.0, 0.0))
    mb.box((0, 0, 0.05), (0.3, 0.22, 0.1), CREAM, m=mf, bevel=0.012)
    mb.box((0, 0, 0.102), (0.12, 0.036, 0.004), RED, m=mf)
    mb.box((0, 0, 0.103), (0.036, 0.12, 0.006), RED, m=mf)
    mb.box((0, 0.088, 0.108), (0.07, 0.014, 0.016), BRASS, m=mf, bevel=0.003)
    # the airlock door's coaming on the airlock side of the wall
    zc = (ZONES["Mid"][0] + ZONES["Mid"][1]) / 2          # the wall's frame, as build_mid builds it
    wm = trs((AIR_X + 0.04, FLOOR, zc), (0, -90, 0))
    edge = [(x + (0.3 - zc), y) for x, y in rounded_top_outline(1.5, 2.25, 0.3, 4)]
    door_coaming(mb, edge, 0.08, 1, m=wm, lip=0.045, band=0.09, dogs=("L0.6", "L1.6", "R0.6", "R1.6"),
                 bolt_skip=((0.45, 1.0, 0.65, 1.3),))   # keeps clear of Lever_Hatch's sweep
    # sign over the door on the corridor side, above the door track
    parts.placard(mb, parts.frame_matrix((AIR_X + 0.04, 1.69, 0.75), (0.0, 0.0, -1.0), (0.0, 1.0, 0.0)), 0.36, 0.08, RED, CREAM, rng, 1, BRASS,
                  label="airlock")
    # corridor, starboard wall: main switchboard and a battery board between the frames, extinguisher, telephone,
    # standoffs under the old fuse box
    xf, _ = breaker_board(mb, 1, -0.62, -0.13, -0.3, 0.8, 0.115, rng, "Amperes", rows=3, label="switch_main")
    tray_drop(mb, "T1", -0.375, ((xf + wall_x(0.8, -0.375)) / 2, 0.8, -0.375))
    xf, _ = breaker_board(mb, 1, -1.22, -0.8, -0.15, 0.55, 0.12, rng, "Hull", rows=2, label="switch_battery")
    tray_drop(mb, "T1", -1.01, ((xf + wall_x(0.55, -1.01)) / 2, 0.55, -1.01))
    wall_extinguisher(mb, 1, 0.9, -0.5)
    phone_box(mb, 1, 2.33, 0.55, rng)
    for y in (0.36, 0.84):
        for z in (1.62, 1.98):
            ln = wall_x(y, z) - 2.08
            mb.box((2.08 + ln / 2 - 0.004, y, z), (ln + 0.02, 0.03, 0.03), IRON)
    tray_drop(mb, "T1", 1.8, (2.0, 0.9, 1.8))
    floor_edges(mb, f0, f1, skip={-1: ((DOOR["z0"] - 0.15, DOOR["z1"] + 0.15),)})


def detail_cargo(mb):
    rng = random.Random(41)
    f0, f1 = B4 + 0.07, B3 - 0.07
    fr = FRAMES["Cargo"]
    hull_frames(mb, "Cargo")
    stringers(mb, f0, f1)
    joints = {"S1": (-5.75, -3.55, -2.1), "S2": (-4.3, -2.1), "S3": (-5.1, -2.8), "P1": (-5.75, -3.55), "P2": (-4.3,)}
    for name in SERVICES:
        service_run(mb, name, f0, f1, fr, joints[name])
    tray_run(mb, "T1", f0, f1, fr, rng)
    tray_run(mb, "T2", f0, f1, fr, rng)
    svc_valve(mb, "S2", -2.8)
    tee_gauge(mb, svc_point("P1", -4.3), SERVICES["P1"][1], (0, -1, 0), (1, 0, 0), "Pressure", 0.47)
    lamp_feed(mb, 0.0, 2.24, ZONES["Cargo"][0] + 1.4, "T2")
    lamp_feed(mb, 0.0, 2.24, ZONES["Cargo"][1] - 1.4, "T1")
    # the hand rails over the racks: clamp blocks on the frames
    for sx in (-1, 1):
        for zf in fr:
            if ZONES["Cargo"][0] + 0.4 < zf < ZONES["Cargo"][1] - 0.4:
                t = sx * CARGO_RAIL_T
                mb.box((0, 0, 0), (0.03, R_IN - FRAME_D - CARGO_RAIL_R + 0.012, 0.04), IRON,
                       m=parts.frame_matrix(hp((R_IN - FRAME_D + CARGO_RAIL_R) / 2 + 0.003, t, zf), tangential(t), radial(t)))
    # winch: end frames hung from the hull, motor and junction box, a pendant on its cable, the hook
    wz = CARGO_WINCH_Z
    for sx in (-1, 1):
        mb.cylinder((sx * 0.4, 2.05, wz), (sx * 0.435, 2.05, wz), 0.2, IRON, segments=14)
        yh = hull_y(0.42, wz)
        mb.box((sx * 0.418, (2.05 + yh) / 2, wz), (0.03, yh - 2.05 + 0.02, 0.14), IRON)
        mb.box((sx * 0.418, yh - 0.012, wz), (0.08, 0.016, 0.2), IRON)
    mb.cylinder((0.435, 2.05, wz), (0.7, 2.05, wz), 0.11, GREEN, segments=12)
    for k in range(4):
        mb.ring((0.48 + k * 0.06, 2.05, wz), (1, 0, 0), 0.122, 0.105, 0.012, GREEN, segments=12)
    mb.box((0.58, 2.2, wz), (0.12, 0.08, 0.1), IRON, bevel=0.008)
    conduit(mb, [(0.58, 2.22, wz), hp(r_in_at(wz) - 0.016, 16.0, wz), hp(r_in_at(wz) - 0.016, 30.0, wz),
                 hp(r_in_at(wz) - 0.016, TRAYS["T1"], wz), hp(TRAY_RB - 0.02, TRAYS["T1"], wz)], 0.011)
    mb.tube([(0.66, 1.95, wz), (0.68, 1.6, wz + 0.02), (0.66, 1.42, wz)], 0.008, RUB, segments=5, bend=0.05)
    mb.box((0.66, 1.35, wz), (0.07, 0.15, 0.06), OCHRE, bevel=0.012)
    for yy, mat in ((1.38, GREEN), (1.33, RED)):
        mb.cylinder((0.66, yy, wz + 0.028), (0.66, yy, wz + 0.04), 0.012, mat, segments=8)
    mb.torus((0.0, 1.36, wz), (0, 0, 1), 0.045, 0.012, IRON, seg_major=12, seg_minor=5)
    # ratchet straps over the crates, a placard on B3, an extinguisher by the door
    za, zb = ZONES["Cargo"]
    for sx in (-1, 1):
        x = sx * 1.75
        for k, z in enumerate((za + 1.0, za + 2.3, zb - 1.3)):
            yt = FLOOR + 0.47
            for dz in (-0.12, 0.12):
                mb.box((x, yt + 0.003, z + dz), (0.51, 0.006, 0.045), OCHRE)
                for s2 in (-1, 1):
                    mb.box((x + s2 * 0.253, yt - 0.2, z + dz), (0.006, 0.4, 0.045), OCHRE)
            mb.box((x - sx * 0.258, yt - 0.12, z + 0.12), (0.014, 0.05, 0.055), BRASS, bevel=0.003)
    parts.placard(mb, parts.frame_matrix((-0.62, 0.8, f1), (-1.0, 0.0, 0.0), (0.0, 1.0, 0.0)), 0.32, 0.16, CREAM, BLACK, rng, 3, BRASS,
                  label="cargo")
    wall_extinguisher(mb, 1, -1.585, 0.25, radius=0.065, height=0.5)
    floor_edges(mb, f0, f1)


def detail_engine(mb):
    rng = random.Random(53)
    f0, f1 = B5 + 0.07, B4 - 0.07
    fr = FRAMES["Engine"]
    ez = -8.6
    hull_frames(mb, "Engine")
    stringers(mb, f0, f1)
    # The hydraulics run on aft through B5 to the steering gear. The other mains turn down the walls before the
    # dripping ceiling pipe; the LP air ends at B4 (the emergency lamp hangs under its line).
    service_run(mb, "S3", f0, f1, fr, joints=(-8.15,))
    t, pr, mat = SERVICES["P1"]
    mb.cylinder(svc_point("P1", f1), svc_point("P1", f1 - 0.03), pr, mat, segments=10, caps=False)
    wall_gland(mb, svc_point("P1", f1), -1, pr, mat)
    blind_end(mb, svc_point("P1", f1 - 0.03), (0, 0, -1), pr, mat)
    # fire main (starboard) and HP air (port): down the wall behind the cable tray to a valve and a capped hose outlet
    for name, side, zd, t_end, wheel in (("S1", 1, -7.12, 52.0, RED), ("P2", -1, -7.28, -52.0, BLACK)):
        t, pr, mat = SERVICES[name]
        rc0 = R_IN - PIPE_GAP - pr
        rc1 = R_IN - 0.085
        pts = [svc_point(name, f1), svc_point(name, zd + 0.07), hp(rc0, t + side * 4.0, zd), hp((rc0 + rc1) / 2, t + side * 9.0, zd),
               hp(rc1, t + side * 14.0, zd), hp(rc1, t_end, zd)]
        mb.tube(pts, pr, mat, segments=10 if pr > 0.04 else 8, bend=0.07, caps=False)
        wall_gland(mb, pts[0], -1, pr, mat)
        down = Vector(tangential(t_end)) * side
        vc = Vector(hp(rc1, t_end, zd)) + down * (pr * 1.1 + 0.025)
        parts.gate_valve(mb, tuple(vc), tuple(down), pr, tuple(-c for c in radial(t_end)), mat, wheel, BRASS, wheel_r=0.07)
        o0 = vc + down * (pr * 1.1 + 0.03)
        mb.cylinder(tuple(o0), tuple(o0 + down * 0.07), pr * 0.9, BRASS, segments=8)
        mb.cylinder(tuple(o0 + down * 0.07), tuple(o0 + down * 0.1), pr * 1.3 + 0.006, BRASS, segments=8)
    # fresh water / cooling: down the starboard wall into the bilge, and up out of the engine bed into the crankcase
    t, pr, mat = SERVICES["S2"]
    zd = -6.8
    rc = R_IN - PIPE_GAP - pr
    pts = [svc_point("S2", f1), svc_point("S2", zd + 0.05)] + [hp(rc, t + (104.0 - t) * i / 7, zd) for i in range(1, 8)]
    pts.append((wall_x(FLOOR, zd) - 0.09, FLOOR - 0.12, zd))
    mb.tube(pts, pr, mat, segments=10, bend=0.08, caps=False)
    wall_gland(mb, pts[0], -1, pr, mat)
    parts.flange_pair(mb, hp(rc, 80.0, zd), tangential(80.0), pr, mat, IRON, BLACK, n_bolts=6)
    mb.tube([(0.7, -0.62, -7.84), (0.7, -0.32, -7.84), (0.58, -0.32, -8.07)], 0.05, GREEN, segments=10, bend=0.1)
    parts.flange_pair(mb, (0.7, -0.47, -7.84), (0, 1, 0), 0.05, GREEN, IRON, BLACK, n_bolts=6)
    # cable trays end aft of the engine-room frame; conduit to the generator board and a lighting box
    tray_run(mb, "T1", -7.95, f1, fr, rng, transits=("end", True))
    tray_run(mb, "T2", -7.95, f1, fr, rng, transits=("end", True))
    xf, _ = breaker_board(mb, 1, -8.38, -7.92, -0.25, 0.75, 0.10, rng, "Amperes", rows=3, label="switch_engine")
    xm = (xf + wall_x(0.75, -8.38)) / 2
    rcd = r_in_at(-8.15) - 0.088
    conduit(mb, [hp(TRAY_RB - 0.03, TRAYS["T1"], -7.92), hp(TRAY_RB - 0.03, TRAYS["T1"], -8.02), hp(rcd, 54.0, -8.12),
                 hp(rcd, 62.0, -8.15), (xm, 0.87, -8.15), (xm, 0.738, -8.15)])
    jm = hull_m(-1, -64.0, -8.75, 0.0)
    parts.junction_box(mb, jm, 0.16, 0.12, 0.07, GREEN, GREEN, BRASS)
    rcf = r_in_at(-8.45) - FRAME_D - 0.008
    conduit(mb, [hp(TRAY_RB - 0.03, TRAYS["T2"], -7.92), hp(TRAY_RB - 0.03, TRAYS["T2"], -8.02), hp(rcf, -50.0, -8.3),
                 hp(rcf, -52.0, -8.62), tuple(jm @ Vector((0.0, 0.08, 0.035))), tuple(jm @ Vector((0.0, 0.05, 0.035)))])
    lamp_feed(mb, 0.0, 2.11, -7.4, "T1")
    lamp_feed(mb, -0.9, 1.94, -6.7, "T2")
    # port wall: tool board between the aft frames, extinguisher
    xf = wall_cabinet(mb, -1, -8.98, -8.52, 0.05, 0.8, 0.025, WOOD, gap=0.03, bevel=0.004)
    m = front_m(xf, 0.425, -8.75, -1)
    for k, (xx, ln) in enumerate(((-0.16, 0.24), (-0.1, 0.2), (-0.045, 0.17))):
        parts.stud(mb, tuple(m @ Vector((xx, 0.2, 0.0))), (1, 0, 0), 0.006, 0.03, BRASS)
        mb.box((xx, 0.2 - ln / 2, 0.012), (0.022, ln, 0.007), IRON, m=m)
        for yy in (0.2, 0.2 - ln):
            mb.cylinder(tuple(m @ Vector((xx, yy, 0.008))), tuple(m @ Vector((xx, yy, 0.017))), 0.022, IRON, segments=6)
    parts.stud(mb, tuple(m @ Vector((0.06, 0.24, 0.0))), (1, 0, 0), 0.006, 0.03, BRASS)
    mb.cylinder(tuple(m @ Vector((0.06, 0.23, 0.02))), tuple(m @ Vector((0.06, -0.05, 0.02))), 0.012, WOOD, segments=6)
    mb.box((0.06, 0.25, 0.02), (0.11, 0.03, 0.03), IRON, m=m, bevel=0.004)
    parts.stud(mb, tuple(m @ Vector((0.16, 0.2, 0.0))), (1, 0, 0), 0.006, 0.03, BRASS)
    mb.torus(tuple(m @ Vector((0.16, 0.11, 0.02))), (1, 0, 0), 0.08, 0.01, VERD, seg_major=14, seg_minor=4)
    mb.torus(tuple(m @ Vector((0.16, 0.11, 0.032))), (1, 0, 0), 0.07, 0.01, VERD, seg_major=14, seg_minor=4)
    parts.placard(mb, m @ trs((0, 0.3, 0.0)), 0.2, 0.05, CREAM, BLACK, rng, 1, BRASS, label="tools")
    wall_extinguisher(mb, -1, -8.15, -0.5)
    # exhaust: collector over the three cylinder pipes, lagging bands, riser through the hull with a bolted flange
    cz = ez + 0.45
    mb.cylinder((-0.52, 2.0, cz), (0.52, 2.0, cz), 0.075, IRON, segments=12)
    for x in (-0.42, -0.1, 0.1, 0.42):
        mb.ring((x, 2.0, cz), (1, 0, 0), 0.086, 0.07, 0.05, CREAM, segments=12)
    yh = hull_y(0.0, cz)
    mb.cylinder((0, 2.0, cz), (0, yh + 0.02, cz), 0.075, IRON, segments=12, caps=False)
    parts.flange_pair(mb, (0, 2.19, cz), (0, 1, 0), 0.075, IRON, IRON, BLACK, n_bolts=8)
    mb.cylinder((0, yh - 0.012, cz), (0, yh + 0.012, cz), 0.17, IRON, segments=12)
    # the dripping ceiling pipe now goes into the hull at both ends
    for sx in (-1, 1):
        t = sx * math.degrees(math.atan2(1.4, 1.72))
        mb.cylinder(hp(2.19, t, -7.6), hp(r_in_at(-7.6) + 0.01, t, -7.6), 0.06, VERD, segments=8, caps=False)
        parts.flange_pair(mb, hp(2.285, t, -7.6), radial(t), 0.06, VERD, IRON, BLACK, n_bolts=6)
    # fuel lines: a valve near each tank top
    for sx in (-1, 1):
        p0 = Vector((sx * 1.45, FLOOR + 1.62, -7.15))
        p1 = Vector((sx * 1.45 * 0.6, 2.0, -7.55))
        ax = (p1 - p0).normalized()
        parts.gate_valve(mb, tuple(p0 + (p1 - p0) * 0.22), tuple(ax), 0.035, (-sx, 0.3, 0.0), BRASS, RED, BRASS, wheel_r=0.055)
    # cylinder head studs
    for x in (-0.4, 0.0, 0.4):
        parts.bolt_ring(mb, (x, FLOOR + 1.67, ez), (0, 1, 0), 0.15, 6, 0.014, 0.022, IRON, phase=0.5)
    # B5: stiffeners, the shaft passing aft through a bolted gland, a manhole
    zf = f0
    for x in (-1.15, 1.15):
        y1 = hull_y(abs(x), zf) + 0.01
        mb.box((x, (FLOOR + y1) / 2, zf + 0.05), (0.014, y1 - FLOOR, 0.108), IRON)
        mb.box((x, (FLOOR + y1) / 2, zf + 0.104), (0.075, y1 - FLOOR, 0.016), IRON)
    xw = wall_x(1.2, zf) + 0.01
    mb.box((0, 1.2, zf + 0.05), (2 * xw, 0.014, 0.108), IRON)
    mb.box((0, 1.2, zf + 0.104), (2 * xw, 0.075, 0.016), IRON)
    mb.cylinder((0, -0.18, -9.17), (0, -0.18, zf + 0.004), 0.06, IRON, segments=10, caps=False)
    parts.flange_pair(mb, (0, -0.18, -9.25), (0, 0, 1), 0.06, IRON, IRON, BLACK, n_bolts=8)
    mb.cylinder((0, -0.18, zf - 0.004), (0, -0.18, zf + 0.03), 0.15, BRASS, segments=12)
    parts.bolt_ring(mb, (0, -0.18, zf + 0.03), (0, 0, 1), 0.12, 8, 0.009, 0.01, IRON, phase=0.4)
    oval = [(0.22 * math.cos(2 * math.pi * i / 16), 0.3 * math.sin(2 * math.pi * i / 16)) for i in range(16)]
    mb.prism(oval, 0.022, IRON, m=trs((-1.45, 0.3, zf - 0.004)))
    for i in range(12):
        a = 2 * math.pi * (i + 0.5) / 12
        parts.stud(mb, (-1.45 + 0.19 * math.cos(a), 0.3 + 0.27 * math.sin(a), zf + 0.018), (0, 0, 1), 0.009, 0.009, IRON)
    for yy in (0.15, 0.45):
        mb.tube([(-1.53, yy, zf + 0.016), (-1.53, yy, zf + 0.06), (-1.37, yy, zf + 0.06), (-1.37, yy, zf + 0.016)], 0.011, BRASS,
                segments=6, bend=0.02)
    floor_edges(mb, f0, f1)


# Cells of the printed dial atlas T_Gauge_Dials_BC (build_gauges.py): 4x2, row-major from the top.
DIAL_CELLS = {"Depth": 0, "Fuel": 1, "Hull": 2, "Speed": 3, "Pressure": 4, "Amperes": 5, "Oil": 6, "Ballast": 7}
DIAL_COLS, DIAL_ROWS = 4, 2


GAUGE_GLASS = "M_Sub_GaugeGlass"


def needle_body(mb, length, m=blib.IDENTITY, z0=0.009):
    """Pass E (ART-006): a thin tapered pointer with a counterweight tail and a domed boss, instead of a 7 % wide bar.
    Points along local +Y; the boss sits on the spindle at the origin."""
    w = max(0.0018, length * 0.022)
    outline = [(0.0, length), (-0.35 * w, 0.85 * length), (-w, 0.06 * length), (-2.2 * w, -0.12 * length),
               (-1.2 * w, -0.22 * length), (0.0, -0.24 * length), (1.2 * w, -0.22 * length), (2.2 * w, -0.12 * length),
               (w, 0.06 * length), (0.35 * w, 0.85 * length)]
    mb.prism(outline, 0.003, RED, m=m @ trs((0, 0, z0)))
    hub = max(0.005, length * 0.075)
    mb.lathe([(0.0, 0.0), (hub, 0.0), (hub, z0 + 0.004), (hub * 0.7, z0 + 0.008), (0.0, z0 + 0.01)], BRASS, segments=12,
             m=m @ trs((0, 0, 0), (90, 0, 0)))


def gauge(mb, center, rot, radius, cell, static_value=None, segs=(20, 24), face=None, cols=None, rows=None):
    """Turned brass bezel, printed face, dark seat ring and a domed glass. Decorative gauges (static_value 0..1) get a
    fixed needle. The helm gauges' needles are separate objects that SubInstruments animates over the same
    -135..+135 degree sweep, between the face and the glass.
    Pass E (ART-006): the bezel was a flat 14-20 sided washer and the needles thick bars; segment counts now follow the
    gauge's size (28 below 10 cm, 40 above)."""
    m = trs(center, rot)
    seg = max(segs[0], 40 if radius >= 0.1 else 28)
    lathe_m = m @ trs((0, 0, 0), (90, 0, 0))     # lathe axis (local +Y) -> the dial's +Z
    ri, ro = radius * 0.86, radius
    # bottom, outer wall, rounded lip over the top, then down the inner wall to the face
    mb.lathe([(ri, -0.005), (ro, -0.005), (ro, 0.045), (ro * 0.985, 0.058), (ro * 0.95, 0.065), (ri * 1.04, 0.063),
              (ri, 0.056), (ri, 0.012)], BRASS, segments=seg, m=lathe_m)
    rf = radius * 0.88
    # Milestone 3: a dial on another atlas (the air dials' own texture) passes its material and layout.
    face, cols, rows = face or FACE, cols or DIAL_COLS, rows or DIAL_ROWS
    mb.cylinder((0, 0, -0.02), (0, 0, 0.01), rf, FACE, segments=seg, caps=False, m=m)
    # Printed face mapped onto its atlas cell. The face looks along +Z, so a viewer in front has +X on their left:
    # U runs from +X to -X.
    col, row = cell % cols, cell // cols
    pts, uvs = [], []
    for k in range(seg):
        a = 2 * math.pi * k / seg
        x, y = rf * math.cos(a), rf * math.sin(a)
        pts.append((x, y, 0.01))
        uvs.append(((col + 0.5 - 0.5 * x / rf) / cols, 1.0 - (row + 0.5 - 0.5 * y / rf) / rows))
    mb.poly(pts, face, normal_u=(0, 0, 1), m=m, uvs=uvs)
    # dark seat ring round the face's edge, then the glass seated under the lip, above the needle
    mb.lathe([(rf, 0.0105), (ri * 0.995, 0.0105), (ri * 0.995, 0.016), (rf * 0.955, 0.0112)], BLACK, segments=seg,
             m=lathe_m)
    mb.lathe([(ri * 1.01, 0.058), (ri * 0.6, 0.0605), (0.0, 0.0615)], GAUGE_GLASS, segments=seg, m=lathe_m)
    if static_value is not None:
        # A positive Z rotation reads clockwise to someone facing the dial (same as the animated needles).
        needle_body(mb, radius * 0.78, m=m @ trs((0, 0, 0.012), (0, 0, -135.0 + 270.0 * static_value)), z0=0.004)


def needle_obj(name, center, rot, length, parent):
    def body(mb):
        needle_body(mb, length)
    return mesh_at(name, trs(center, rot), body, parent=parent, weighted=False)


def lever_obj(name, base, rot, length, knob_mat, parent):
    """Lever handle rotating around its local X axis (pivot at the base)."""
    def body(mb):
        mb.cylinder((0, 0, 0), (0, length, 0), 0.016, BRASS, segments=8)
        mb.lathe([(0, 0), (0.035, 0.0), (0.04, 0.05), (0.025, 0.09), (0, 0.1)], knob_mat, segments=10, m=trs((0, length - 0.02, 0)))
        mb.cylinder((-0.04, 0, 0), (0.04, 0, 0), 0.03, BRASS, segments=10)
    return mesh_at(name, trs(base, rot), body, parent=parent, weighted=False)


# Annunciator lamps on the dash (playtest pass C, UI-002): lens name -> (atlas cell in T_Helm_Annunciator_BC,
# panel-local centre). Panel +X is the pilot's left. Milestone 3 moves them into one row over the CRT (CLAMPED, HULL |
# FUEL, CLEAR: each warning on the side of its gauge), which gives the dials three slots a side; the CRT drops 6 cm to
# make room. Under the CRT (the first try) the row fell below a seated pilot's view. HelmDisplay drives each lens.
ANNUNCIATOR_CELLS = {"Lamp_Clamped": (0, (0.165, 0.205)), "Lamp_Clear": (1, (-0.165, 0.205)),
                     "Lamp_Hull": (2, (0.055, 0.205)), "Lamp_Fuel": (3, (-0.055, 0.205))}
CRT_Y = -0.03          # the dash CRT's centre on the panel (0.03 before milestone 3)
# The dash's dials, panel-local x (milestone 3): AIR BANKS beside the CRT on the pilot's left, where it is read without
# turning the head (GameplayLoop pillar 3, "one clock you can see"), then HULL and SPEED; FUEL and DEPTH on the right,
# and the right's outer slot left for the hydrophone's noise needle (milestone 5).
DASH_GAUGES = {"Air": 0.385, "Hull": 0.665, "Speed": 0.945, "Fuel": -0.385, "Depth": -0.665}
DASH_W = 2.24
AIR_FACE, AIR_COLS, AIR_ROWS = "M_Gauge_Air", 2, 1     # build_gauges.py -- air: T_Gauge_Air_BC (AIR BANKS, BAIL-OUT)
LENS_W, LENS_H = 0.09, 0.045


def annunciators(mb, panel, parent):
    for name, (cell, (x, y)) in ANNUNCIATOR_CELLS.items():
        m = panel @ trs((x, y, 0.0))
        fw, fh, bar = LENS_W + 0.014, LENS_H + 0.014, 0.007
        mb.box((0, 0, 0.004), (LENS_W, LENS_H, 0.008), BLACK, m=m)
        mb.box((0, (fh - bar) / 2, 0.011), (fw, bar, 0.014), BRASS, bevel=0.002, m=m)
        mb.box((0, -(fh - bar) / 2, 0.011), (fw, bar, 0.014), BRASS, bevel=0.002, m=m)
        mb.box(((fw - bar) / 2, 0, 0.011), (bar, fh - 2 * bar, 0.014), BRASS, bevel=0.002, m=m)
        mb.box((-(fw - bar) / 2, 0, 0.011), (bar, fh - 2 * bar, 0.014), BRASS, bevel=0.002, m=m)
        col, row = cell % 2, cell // 2

        def lens(lb, col=col, row=row):
            hw, hh = LENS_W / 2, LENS_H / 2
            pts = [(hw, -hh, 0.0), (-hw, -hh, 0.0), (-hw, hh, 0.0), (hw, hh, 0.0)]
            # Face along +Z: a viewer in front has +X on their left, so U runs from +X to -X.
            uvs = [((col + 0.5 - px / LENS_W) / 2, 1.0 - (row + 0.5 - py / LENS_H) / 2) for px, py, _ in pts]
            lb.poly(pts, "M_Helm_Annunciator", normal_u=(0, 0, 1), uvs=uvs)
        mesh_at(name, m @ trs((0, 0, 0.0095)), lens, parent=parent, weighted=False)


COL = {k: [] for k in ZONES}   # collision boxes per zone: (center, size, rotation)


def col_box(zone, center, size, rot=(0, 0, 0)):
    COL[zone].append((center, size, rot))


def build_cockpit(parent):
    mb = MB("Int_Cockpit")
    za, zb = ZONES["Cockpit"]
    inner_hull(mb, B1, Z_DOME)
    floor_strip(mb, B1, Z_DOME - 0.05)
    # pilot seat
    sz = 8.1
    mb.cylinder((0, FLOOR, sz), (0, FLOOR + 0.38, sz), 0.1, IRON, segments=12)
    mb.cylinder((0, FLOOR, sz), (0, FLOOR + 0.04, sz), 0.3, IRON, segments=16)
    mb.box((0, FLOOR + 0.43, sz), (0.62, 0.1, 0.56), BRASS, bevel=0.02)
    mb.box((0, FLOOR + 0.52, sz + 0.02), (0.56, 0.1, 0.52), LEATHER, bevel=0.04)
    back = trs((0, FLOOR + 0.5, sz - 0.27), (-12, 0, 0))
    mb.box((0, 0.42, 0), (0.56, 0.84, 0.1), LEATHER, bevel=0.04, m=back)
    mb.box((0, 0.42, -0.07), (0.6, 0.88, 0.05), BRASS, bevel=0.015, m=back)
    mb.box((0, 0.98, -0.02), (0.3, 0.16, 0.1), LEATHER, bevel=0.04, m=back)
    for sx in (-1, 1):
        mb.box((sx * 0.34, FLOOR + 0.72, sz + 0.05), (0.07, 0.05, 0.45), WOOD, bevel=0.015)
        mb.box((sx * 0.34, FLOOR + 0.6, sz - 0.12), (0.04, 0.22, 0.04), BRASS)
    col_box("Cockpit", (0, FLOOR + 0.5, sz - 0.05), (0.64, 1.0, 0.64))
    # console
    cz = 8.95
    mb.box((0, FLOOR + 0.36, cz + 0.12), (2.9, 0.72, 0.42), WOOD, bevel=0.02)
    mb.box((0, FLOOR + 0.74, cz + 0.12), (2.96, 0.05, 0.48), BRASS, bevel=0.01)
    panel = trs((0, FLOOR + 0.92, cz), (-35, 180, 0))
    mb.box((0, 0, -0.03), (DASH_W, 0.5, 0.06), BLACK, bevel=0.015, m=panel)
    mb.box((0, -0.27, -0.03), (DASH_W + 0.02, 0.04, 0.08), BRASS, m=panel)
    mb.box((0, 0.27, -0.03), (DASH_W + 0.02, 0.04, 0.08), BRASS, m=panel)
    # Fitted to the desk (playtest PT-002): the old box was 23.5 cm taller than the desk and enclosed the clamp lever,
    # so the interaction ray hit the console instead of the lever.
    col_box("Cockpit", (0, FLOOR + 0.385, cz + 0.12), (2.96, 0.77, 0.5))
    # Three dials a side of the CRT since milestone 3 (DASH_GAUGES); the annunciators sit in a row over the CRT.
    from mathutils import Vector
    rot_panel = (-35, 180, 0)
    for name, x in DASH_GAUGES.items():
        c = panel @ Vector((x, 0.02, 0.0))
        if name == "Air":
            gauge(mb, tuple(c), rot_panel, 0.13, 0, face=AIR_FACE, cols=AIR_COLS, rows=AIR_ROWS)
        else:
            gauge(mb, tuple(c), rot_panel, 0.13, DIAL_CELLS[name])
        needle_obj(f"Needle_{name}", tuple(panel @ Vector((x, 0.02, 0.035))), rot_panel, 0.105, parent)
    # The air gauge's reserve lamp (milestone 3): a red jewel in a brass bezel over the dial, which HelmDisplay lights
    # below the reserve line and blinks at empty.
    jm = panel @ trs((DASH_GAUGES["Air"], 0.205, 0.0))
    mb.ring((0, 0, 0.004), (0, 0, 1), 0.021, 0.0135, 0.008, BRASS, segments=20, m=jm)
    mb.cylinder((0, 0, 0.0), (0, 0, 0.003), 0.0135, BLACK, segments=20, m=jm)

    def reserve_jewel(jb):
        prof = [(0.0, 0.0), (0.013, 0.0), (0.0126, 0.002), (0.0108, 0.0048), (0.0072, 0.0068), (0.0, 0.0078)]
        jb.lathe(prof, RESERVE_JEWEL, segments=20, m=blib._frame((0, 0, 0), (0, 0, 1)))
    mesh_at("Lamp_AirReserve", jm @ trs((0, 0, 0.003)), reserve_jewel, parent=parent, weighted=False)
    # sonar CRT in the middle, 6 cm lower since milestone 3: the annunciators' row sits over it, at the pilot's sight line
    # (under it, they fell below a seated pilot's view)
    cy = CRT_Y
    mb.box((0, cy, 0.0), (0.46, 0.38, 0.04), GREEN, bevel=0.02, m=panel)
    for (bx, by, bw, bh) in ((0, cy + 0.16, 0.42, 0.03), (0, cy - 0.16, 0.42, 0.03), (-0.2, cy, 0.03, 0.32), (0.2, cy, 0.03, 0.32)):
        mb.box((bx, by, 0.03), (bw, bh, 0.02), BRASS, m=panel)

    def screen(sb):
        # The dash CRT shows text since playtest pass C: U runs from +X to -X (the pilot has +X on their left).
        sb.poly([(-0.185, -0.145, 0.0), (0.185, -0.145, 0.0), (0.185, 0.145, 0.0), (-0.185, 0.145, 0.0)], TEAL, normal_u=(0, 0, 1),
                uvs=[(1, 0), (0, 0), (0, 1), (1, 1)])
    mesh_at("Screen_Sonar", panel @ trs((0, cy, 0.026)), screen, parent=parent, weighted=False)
    annunciators(mb, panel, parent)
    # levers on the console flanks (rotate around local X)
    # levers on the console wings beside the instrument panel (they rotate around local X)
    levers = {"Lever_Clamps": (-1.2, RED, 0.26), "Switch_Lights": (1.2, "M_Emit_Amber", 0.14)}
    for name, (x, knob, length) in levers.items():
        base = (x, FLOOR + 0.78, cz + 0.05)
        mb.box((x, FLOOR + 0.77, cz + 0.05), (0.1, 0.04, 0.24), BRASS, bevel=0.01)
        lever_obj(name, base, (0, 0, 0), length, knob, parent)
    # throttle (right) and ballast (left) on pedestals beside the seat, where the seated pilot's hands rest
    for name, x, knob in (("Lever_Throttle", 0.5, BLACK), ("Lever_Ballast", -0.5, BLACK)):
        mb.cylinder((x, FLOOR, 8.2), (x, FLOOR + 0.6, 8.2), 0.06, IRON, segments=10)
        mb.cylinder((x, FLOOR, 8.2), (x, FLOOR + 0.04, 8.2), 0.14, IRON, segments=12)
        mb.box((x, FLOOR + 0.63, 8.2), (0.12, 0.06, 0.3), BRASS, bevel=0.012)
        lever_obj(name, (x, FLOOR + 0.66, 8.2), (0, 0, 0), 0.3, knob, parent)
        col_box("Cockpit", (x, FLOOR + 0.33, 8.2), (0.16, 0.66, 0.3))
    # side panels: speaking tube, clock, valves, cockpit lamp
    for sx in (-1, 1):
        x = sx * 2.02
        mb.box((x, 0.25, 8.0), (0.08, 0.7, 0.9), GREEN, bevel=0.02)
        gauge(mb, (x - sx * 0.05, 0.4, 7.85), (0, -90 * sx, 0), 0.1, DIAL_CELLS["Pressure" if sx < 0 else "Ballast"], 0.62 if sx < 0 else 0.4)
        mb.torus((x - sx * 0.12, 0.05, 8.25), (sx, 0, 0), 0.09, 0.012, RED, seg_major=14, seg_minor=4)
        mb.cylinder((x, 0.05, 8.25), (x - sx * 0.12, 0.05, 8.25), 0.025, BRASS, segments=8)
    mb.tube([(-1.95, 1.4, 7.6), (-1.8, 0.95, 7.9), (-1.65, 0.8, 8.15)], 0.03, BRASS, segments=8, bend=0.2)
    mb.lathe([(0.03, 0), (0.07, 0.08), (0.08, 0.1)], BRASS, segments=10, m=trs((-1.65, 0.8, 8.15), (60, 0, 0)))
    # Over the seat, out of the pilot's view. Its glare on the console was fixed at the source instead (aged brass,
    # a lower bloom clamp and a higher interior bloom threshold); moving it forward put the bulb itself in view.
    cage_lamp_ceiling(mb, (0, 2.12, 8.05))
    mb.tube([(-0.5, 2.05, 7.55), (-0.4, 1.9, 8.6), (-0.2, 1.4, 9.25)], 0.04, VERD, segments=8, bend=0.3)
    mb.tube([(0.5, 2.05, 7.55), (0.4, 1.9, 8.6), (0.2, 1.4, 9.25)], 0.04, RED, segments=8, bend=0.3)
    detail_cockpit(mb)
    obj = mb.build()
    obj.parent = parent
    return obj


def build_crew(parent):
    mb = MB("Int_Crew")
    za, zb = ZONES["Crew"]
    inner_hull(mb, za, zb)
    floor_strip(mb, za, zb)
    bulkhead(mb, B1, opening=B1_DOOR, x_center=0.0,
             fit={-1: dict(dogs=("R0.5", "R1.4", "T-0.25", "T0.25"), hinge="L"), 1: dict()})
    # starboard double bunk (z 4.45 .. 6.35)
    bx, bz0, bz1 = 1.48, 4.45, 6.35
    for y in (FLOOR + 0.4, FLOOR + 1.6):
        mb.box((bx, y, (bz0 + bz1) / 2), (0.76, 0.06, bz1 - bz0), IRON, bevel=0.01)
        mb.box((bx, y + 0.09, (bz0 + bz1) / 2), (0.7, 0.12, bz1 - bz0 - 0.08), LEATHER, bevel=0.035)
        mb.box((bx, y + 0.19, bz1 - 0.3), (0.5, 0.1, 0.4), CREAM, bevel=0.04)
    for z in (bz0, bz1):
        mb.box((bx - 0.37, FLOOR + 1.1, z), (0.05, 2.2, 0.05), IRON)
    mb.tube([(bx - 0.38, FLOOR + 1.0, bz0 + 0.1), (bx - 0.38, FLOOR + 1.0, bz1 - 0.1)], 0.018, BRASS, segments=6)
    col_box("Crew", (bx, FLOOR + 1.1, (bz0 + bz1) / 2), (0.8, 2.2, bz1 - bz0))
    # starboard locker
    mb.box((1.72, FLOOR + 0.95, 3.25), (0.5, 1.9, 0.62), GREEN, bevel=0.02)
    mb.box((1.46, FLOOR + 1.1, 3.25), (0.02, 0.18, 0.04), BRASS)
    col_box("Crew", (1.72, FLOOR + 0.95, 3.25), (0.52, 1.9, 0.64))
    # port chart table (z 4.9 .. 6.3) and lockers
    mb.box((-1.5, FLOOR + 0.84, 5.6), (0.85, 0.05, 1.4), WOOD, bevel=0.012)
    mb.poly([(-1.85, FLOOR + 0.868, 5.0), (-1.15, FLOOR + 0.868, 5.0), (-1.15, FLOOR + 0.868, 6.2), (-1.85, FLOOR + 0.868, 6.2)], CHART,
            normal_u=(0, 1, 0), uvs=[(0.05, 0.05), (0.95, 0.05), (0.95, 0.95), (0.05, 0.95)])
    for z in (5.0, 6.2):
        mb.box((-1.25, FLOOR + 0.42, z), (0.06, 0.84, 0.06), IRON)
    mb.box((-1.5, FLOOR + 0.25, 5.6), (0.8, 0.04, 1.3), IRON)
    col_box("Crew", (-1.5, FLOOR + 0.45, 5.6), (0.9, 0.9, 1.45))
    for z in (2.95, 3.6):
        mb.box((-1.78, FLOOR + 0.95, z), (0.45, 1.9, 0.6), GREEN, bevel=0.02)
        mb.box((-1.545, FLOOR + 1.1, z + 0.2), (0.02, 0.18, 0.04), BRASS)
        for i in range(4):
            mb.box((-1.545, FLOOR + 1.6 - i * 0.05, z), (0.01, 0.012, 0.3), BLACK)
    col_box("Crew", (-1.78, FLOOR + 0.95, 3.27), (0.48, 1.9, 1.26))
    # ladder to the sail (decorative; hatch above stays shut)
    lx, lz = -0.45, 2.95
    for sx in (-0.22, 0.22):   # the rails end at the shut hatch in the trunk (pass E); they used to run into the hull
        mb.box((lx + sx, (FLOOR + 2.21) / 2, lz), (0.05, 2.21 - FLOOR, 0.05), BRASS)
    for i in range(9):
        y = FLOOR + 0.3 + i * 0.32
        mb.cylinder((lx - 0.22, y, lz), (lx + 0.22, y, lz), 0.016, IRON, segments=6)
    col_box("Crew", (lx, 0.8, lz), (0.5, 3.2, 0.12))
    # periscope
    px, pz = 0.45, 4.4
    mb.cylinder((px, 2.3, pz), (px, FLOOR + 2.3, pz), 0.09, BRASS, segments=12)
    mb.box((px, FLOOR + 2.22, pz + 0.05), (0.2, 0.2, 0.25), BRASS, bevel=0.03)
    for sx in (-1, 1):
        mb.cylinder((px, FLOOR + 2.18, pz + 0.05), (px + sx * 0.25, FLOOR + 2.18, pz + 0.05), 0.02, BRASS, segments=6)
        mb.cylinder((px + sx * 0.25, FLOOR + 2.18, pz + 0.05), (px + sx * 0.25, FLOOR + 2.05, pz + 0.05), 0.025, WOOD, segments=8)
    # lamps (the plain ceiling pipes became the service runs of pass E: detail_crew)
    for z in (3.9, 5.9):
        cage_lamp_ceiling(mb, (0.05, 2.15, z))
    detail_crew(mb)
    obj = mb.build()
    obj.parent = parent
    return obj


AIR_X = -0.6        # airlock inner wall plane
AIR_TOP = 1.75


def build_mid(parent):
    mb = MB("Int_Mid")
    za, zb = ZONES["Mid"]
    inner_hull(mb, za, zb)
    floor_strip(mb, za, zb)
    bulkhead(mb, B2, opening=(1.3, 2.25, 0.45), x_center=0.8,
             fit={1: dict(dogs=("L0.5", "L1.4", "R0.5", "R1.4")), -1: dict(hinge="R")})
    bulkhead(mb, B3, opening=(1.3, 2.25, 0.45), x_center=0.8,
             fit={1: dict(hinge="R"), -1: dict(dogs=("L0.5", "L1.4", "R0.5", "R1.4"))})
    # airlock inner wall (plane x = AIR_X), door opening z -0.45..1.05
    wall_len = zb - za
    zc = (za + zb) / 2
    outline = [(x + (0.3 - zc), y) for x, y in rounded_top_outline(1.5, 2.25, 0.3, 4)]
    m = trs((AIR_X + 0.04, FLOOR, zc), (0, -90, 0))
    blib.face_around_opening(mb, wall_len, AIR_TOP - FLOOR, outline, 0.0, -1, IRON, m=m)
    blib.face_around_opening(mb, wall_len, AIR_TOP - FLOOR, outline, 0.08, 1, IRON, m=m)
    opening_jambs(mb, outline, 0.0, 0.08, IRON, m=m)
    mb.box((AIR_X, AIR_TOP + 0.02, zc), (0.12, 0.05, wall_len), BRASS)
    # airlock ceiling plate
    xh = -math.sqrt(R_IN ** 2 - AIR_TOP ** 2)
    mb.poly([(xh, AIR_TOP, za), (AIR_X, AIR_TOP, za), (AIR_X, AIR_TOP, zb), (xh, AIR_TOP, zb)], IRON, normal_u=(0, -1, 0))
    col_box("Mid", ((xh + AIR_X) / 2, AIR_TOP + 0.1, zc), (AIR_X - xh, 0.2, wall_len))
    # collision for the wall pieces beside the opening
    col_box("Mid", (AIR_X, (FLOOR + AIR_TOP) / 2, (za + (-0.45)) / 2), (0.1, AIR_TOP - FLOOR, -0.45 - za))
    col_box("Mid", (AIR_X, (FLOOR + AIR_TOP) / 2, (1.05 + zb) / 2), (0.1, AIR_TOP - FLOOR, zb - 1.05))
    col_box("Mid", (AIR_X, (1.45 + AIR_TOP) / 2 + 0.02, 0.3), (0.1, AIR_TOP - 1.45, 1.5))
    # airlock dressing: hazard floor, status lamps, flood valve, gauge. Milestone 2: the lamps' lenses and the valve's
    # wheel are their own objects (Lamp_AirlockIn/Out, Valve_Flood), which SubAirlock lights and turns.
    mb.box((-1.45, FLOOR + 0.005, 0.3), (1.4, 0.01, 1.45), HAZ)
    for x in (AIR_X - 0.06, AIR_X + 0.06):
        mb.box((x, 1.62, 0.3), (0.05, 0.08, 0.16), IRON)
    for name, x in (("Lamp_AirlockIn", AIR_X - 0.07), ("Lamp_AirlockOut", AIR_X + 0.07)):
        mesh_at(name, trs((x, 1.62, 0.3)), lambda m: m.box((0, 0, 0), (0.03, 0.06, 0.12), BULB), parent=parent, weighted=False)
    gauge(mb, (AIR_X - 0.05, 0.85, 1.6), (0, -90, 0), 0.11, DIAL_CELLS["Pressure"], 0.9)   # airlock still near sea pressure
    mb.cylinder((AIR_X - 0.04, 0.25, 1.9), (AIR_X - 0.11, 0.25, 1.9), 0.03, BRASS, segments=8)

    def valve_wheel(m):
        m.torus((0, 0, 0), (1, 0, 0), 0.13, 0.016, RED, seg_major=20, seg_minor=6)
        m.cylinder((0.015, 0, 0), (-0.03, 0, 0), 0.032, BRASS, segments=10)
        for k in range(4):                                  # spokes, so the turning reads
            a = math.pi / 4 + k * math.pi / 2
            m.cylinder((0, 0, 0), (0, 0.12 * math.cos(a), 0.12 * math.sin(a)), 0.009, RED, segments=6)
    mesh_at("Valve_Flood", trs((AIR_X - 0.13, 0.25, 1.9)), valve_wheel, parent=parent, weighted=False)
    # inner hatch lever (playtest: an open gull-wing hatch is outside the hull, so it could not be closed from inside)
    mb.box((AIR_X - 0.05, 0.12, 1.32), (0.06, 0.34, 0.16), BRASS, bevel=0.01)
    mb.box((AIR_X - 0.085, 0.3, 1.32), (0.01, 0.06, 0.12), HAZ)
    lever_obj("Lever_Hatch", (AIR_X - 0.1, 0.0, 1.32), (0, 0, 0), 0.24, RED, parent)
    for z in (-0.9, 1.6):    # grab handles inside the airlock
        mb.tube([(-2.05, 0.2, z), (-1.95, 0.2, z + 0.05), (-1.95, 1.0, z + 0.05), (-2.05, 1.0, z)], 0.02, BRASS, segments=6)
    # corridor dressing: fuse box, emergency light (the plain pipes became the service runs of pass E: detail_mid)
    mb.box((2.0, 0.6, 1.8), (0.16, 0.6, 0.45), GREEN, bevel=0.02)
    mb.box((1.915, 0.6, 1.8), (0.01, 0.12, 0.2), HAZ)
    emergency_light(mb, (0.8, 2.15, 0.3), (0, -1, 0))
    cage_lamp_ceiling(mb, (0.8, 2.12, 1.4))
    cage_lamp_ceiling(mb, (-1.2, AIR_TOP - 0.02, 0.3))
    detail_mid(mb)
    obj = mb.build()
    obj.parent = parent
    return obj


def build_cargo(parent):
    mb = MB("Int_Cargo")
    za, zb = ZONES["Cargo"]
    inner_hull(mb, za, zb)
    floor_strip(mb, za, zb)
    # low racks along both walls (below the portholes)
    for sx in (-1, 1):
        x = sx * 1.75
        for y in (FLOOR + 0.05, FLOOR + 0.5, FLOOR + 0.98):
            mb.box((x, y, (za + zb) / 2), (0.6, 0.04, zb - za - 0.6), IRON, bevel=0.005)
        for z in [za + 0.35 + i * (zb - za - 0.7) / 4 for i in range(5)]:
            mb.box((x - sx * 0.28, FLOOR + 0.5, z), (0.04, 1.0, 0.04), OCHRE)
        # hand rail; pass E moved it 7 cm inboard so it clears the new frames (detail_cargo clamps it to them)
        mb.tube([hp(CARGO_RAIL_R, sx * CARGO_RAIL_T, za + 0.4), hp(CARGO_RAIL_R, sx * CARGO_RAIL_T, zb - 0.4)], 0.022, BRASS, segments=6)
        col_box("Cargo", (x, FLOOR + 0.52, (za + zb) / 2), (0.62, 1.04, zb - za - 0.6))
        # a few crates on the racks
        for k, z in enumerate((za + 1.0, za + 2.3, zb - 1.3)):
            mb.box((x, FLOOR + 0.07 + 0.2, z), (0.5, 0.4, 0.55), WOOD if k % 2 else GREEN, bevel=0.02)
    # cargo hold hatch in the floor (the store/withdraw interactable sits on it)
    hz = (za + zb) / 2
    mb.box((0, FLOOR + 0.06, hz), (1.5, 0.12, 1.5), IRON, bevel=0.02)
    mb.box((0, FLOOR + 0.125, hz), (1.3, 0.01, 1.3), GRATE)
    for sx in (-1, 1):
        mb.box((sx * 0.7, FLOOR + 0.13, hz), (0.08, 0.02, 1.5), HAZ)
    mb.tube([(-0.2, FLOOR + 0.13, hz + 0.5), (-0.2, FLOOR + 0.22, hz + 0.55), (0.2, FLOOR + 0.22, hz + 0.55), (0.2, FLOOR + 0.13, hz + 0.5)], 0.018, BRASS, segments=6)
    col_box("Cargo", (0, FLOOR + 0.06, hz), (1.5, 0.12, 1.5))
    # winch on the ceiling (pass E: moved over the hatch; at hz - 1.2 its drum swallowed the aft lamp)
    wz = CARGO_WINCH_Z
    mb.cylinder((-0.4, 2.05, wz), (0.4, 2.05, wz), 0.16, OCHRE, segments=14)
    mb.cylinder((0.0, 1.9, wz), (0.0, 1.5, wz), 0.012, IRON, segments=5, caps=False)
    mb.box((0.0, 1.45, wz), (0.1, 0.12, 0.06), IRON, bevel=0.01)
    for z in (za + 1.4, zb - 1.4):
        cage_lamp_ceiling(mb, (0.0, 2.18, z))
    detail_cargo(mb)
    obj = mb.build()
    obj.parent = parent
    return obj


def build_engine(parent):
    mb = MB("Int_Engine")
    za, zb = ZONES["Engine"]
    inner_hull(mb, za, zb)
    floor_strip(mb, za, zb)
    # the engine door's leaf closes against the cargo-side coaming: a deeper lip, nothing on that face to foul it
    bulkhead(mb, B4, opening=(1.2, 2.2, 0.35), x_center=0.0,
             fit={1: dict(lip=0.062, band=0.1), -1: dict(dogs=("L0.6", "L1.5", "R0.6", "R1.5"))})
    bulkhead(mb, B5)
    # engine: base, crankcase, cylinders, heads, flywheel, exhaust
    ez = -8.6
    mb.box((0, FLOOR + 0.12, ez), (1.8, 0.24, 1.5), IRON, bevel=0.03)
    mb.box((0, FLOOR + 0.62, ez), (1.3, 0.76, 1.15), GREEN, bevel=0.06)
    for k, x in enumerate((-0.4, 0.0, 0.4)):
        mb.cylinder((x, FLOOR + 1.0, ez), (x, FLOOR + 1.55, ez), 0.17, IRON, segments=14)
        mb.cylinder((x, FLOOR + 1.55, ez), (x, FLOOR + 1.67, ez), 0.2, BRASS, segments=14)
        mb.tube([(x, FLOOR + 1.67, ez), (x, FLOOR + 1.95, ez + 0.1), (x * 0.5, 2.0, ez + 0.45)], 0.05, IRON, segments=8, bend=0.15)
    mb.cylinder((0.72, FLOOR + 0.62, ez), (0.86, FLOOR + 0.62, ez), 0.55, IRON, segments=24)
    mb.cylinder((0.86, FLOOR + 0.62, ez), (0.9, FLOOR + 0.62, ez), 0.2, BRASS, segments=12)
    col_box("Engine", (0, FLOOR + 0.8, ez), (1.9, 1.6, 1.55))
    # fuel tanks with gauges
    for sx in (-1, 1):
        tx, tz = sx * 1.45, -7.15
        mb.lathe([(0, 0), (0.36, 0), (0.38, 0.05), (0.38, 1.5), (0.3, 1.62), (0, 1.66)], OCHRE, segments=18, m=trs((tx, FLOOR, tz)))
        for y in (0.3, 1.2):
            mb.lathe([(0.38, y - 0.03), (0.4, y - 0.02), (0.4, y + 0.02), (0.38, y + 0.03)], BRASS, segments=18, m=trs((tx, FLOOR, tz)))
        gauge(mb, (tx - sx * 0.39, FLOOR + 1.0, tz), (0, -90 * sx, 0), 0.09, DIAL_CELLS["Oil" if sx < 0 else "Amperes"], 0.55 if sx < 0 else 0.7)
        mb.tube([(tx, FLOOR + 1.62, tz), (tx * 0.6, 2.0, tz - 0.4), (sx * 0.4, FLOOR + 1.2, ez + 0.5)], 0.035, BRASS, segments=8, bend=0.25)
        col_box("Engine", (tx, FLOOR + 0.83, tz), (0.8, 1.66, 0.8))
    # engine telegraph by the door
    mb.lathe([(0, 0), (0.12, 0), (0.08, 0.9), (0.12, 0.95), (0, 0.95)], BRASS, segments=12, m=trs((0.95, FLOOR, -6.95)))
    gauge(mb, (0.95, FLOOR + 1.12, -6.95), (0, 180, 0), 0.16, DIAL_CELLS["Speed"], 0.0)   # engine telegraph: STOP
    col_box("Engine", (0.95, FLOOR + 0.6, -6.95), (0.35, 1.2, 0.35))
    # dripping ceiling pipe
    mb.tube([(-1.4, 1.72, -7.6), (0.0, 1.95, -7.6), (1.4, 1.72, -7.6)], 0.06, VERD, segments=8, bend=0.4)
    mb.cylinder((0.5, 1.88, -7.6), (0.5, 1.8, -7.6), 0.075, RUB, segments=8)
    emergency_light(mb, (-0.9, 1.9, -6.7), (0, -1, 0))
    cage_lamp_ceiling(mb, (0.0, 2.05, -7.4))
    detail_engine(mb)
    obj = mb.build()
    obj.parent = parent
    return obj


def build_inner_doors(parent):
    def airlock_door(mb):
        # 1.54 x 2.33: covers the 1.5 x 2.25 opening by 2 cm each side (it was 1.46 wide with 2 cm light gaps: LV-011),
        # narrow enough to slide clear of the opening without running 18 cm into bulkhead B2 (pass D3 validator).
        mb.box((0, 1.165, 0.0), (0.06, 2.33, 1.54), IRON, bevel=0.015)
        mb.box((0.04, 1.12, 0.0), (0.02, 2.0, 1.25), GREEN, bevel=0.01)
        mb.box((0.06, 1.05, -0.55), (0.04, 0.5, 0.05), BRASS, bevel=0.01)
        mb.box((0.04, 0.12, 0.0), (0.02, 0.12, 1.3), HAZ)
        mb.ring((0.04, 1.75, 0.0), (1, 0, 0), 0.13, 0.08, 0.04, BRASS, segments=14)
        mb.cylinder((0.03, 1.75, 0.0), (0.05, 1.75, 0.0), 0.085, GLASS, segments=14)
    mesh_at("Door_AirlockInner", trs((AIR_X + 0.09, FLOOR, 0.3)), airlock_door, parent=parent)

    # the sliding door's top track and floor guide on the mid-deck side of the airlock wall
    def track(mb):
        mb.box((0.0, 2.38, 1.05), (0.07, 0.06, 3.3), IRON, bevel=0.008)
        mb.box((-0.03, 2.38, 1.05), (0.02, 0.09, 3.3), BRASS)
        mb.box((0.02, 0.012, 1.05), (0.05, 0.024, 3.3), IRON)
    mesh_at("Track_AirlockDoor", trs((AIR_X + 0.09, FLOOR, 0.0)), track, parent=parent)

    def engine_door(mb):
        # Leaf = opening (1.2 x 2.2, r 0.35) + 4 cm overlap each side (playtest LV-010: it was 1.16 wide in a 1.2 m
        # opening, 4.3 cm off-centre with a 4 cm light gap on the latch side and 3 cm at the top).
        w, h = 1.28, 2.24
        outline = [(x + w / 2, y) for x, y in rounded_top_outline(w, h, 0.39, 5)]
        mb.prism(outline, 0.08, IRON, m=trs((0, 0, -0.04)))
        mb.torus((w / 2, 1.1, 0.1), (0, 0, 1), 0.2, 0.022, RED, seg_major=18, seg_minor=5)
        mb.torus((w / 2, 1.1, -0.1), (0, 0, 1), 0.2, 0.022, BRASS, seg_major=18, seg_minor=5)
        for zz in (0.04, -0.04):
            mb.cylinder((w / 2, 1.1, zz), (w / 2, 1.1, zz * 2.5), 0.04, BRASS, segments=8)
        for y in (0.3, 1.7):
            mb.cylinder((0.0, y, 0), (0.0, y + 0.25, 0), 0.045, BRASS, segments=8)
    # Hinge on the frame line, leaf proud of the brass frame (bulkhead face B4 + 0.07, frame +0.075).
    mesh_at("Door_Engine", trs((-0.64, FLOOR - 0.03, B4 + 0.19)), engine_door, parent=parent)


# ----------------------------------------------------------------------------------------------------------------------
# Collision (proxy space)
# ----------------------------------------------------------------------------------------------------------------------

def build_collision(parent):
    objs = []
    for zone, (za, zb) in ZONES.items():
        mb = MB(f"Col_{zone}_COL")
        zt = min(zb, Z_DOME)
        # floor slab
        mb.box((0, FLOOR - 0.15, (za + zt) / 2), (6.0, 0.3, zt - za), IRON)
        # low-res hull walls facing the walkable space (with the hatch opening)
        za_c, zb_c = max(za, Z_CYL_A), min(zt, Z_CYL_B)
        if zb_c > za_c:
            cuts = [CUTOUTS[0]] if zone == "Mid" else []
            ts = theta_list(18, cuts)
            zs = z_list(za_c, zb_c, 10.0, cuts)
            hull_grid(mb, IRON, R_IN - 0.02, zs, ts, cuts, inward=True)
        if zt > Z_CYL_B:
            zs = [Z_CYL_B + (Z_DOME - Z_CYL_B) * i / 3 for i in range(4)]
            mb.lathe([(r_in_at(z) - 0.02, z) for z in zs][::-1], IRON, segments=18, m=zframe())
            mb.lathe([(0, Z_DOME + 0.05), (1.35, Z_DOME + 0.05)], IRON, segments=18, m=zframe())   # cap behind the dome
        if za < Z_CYL_A:
            zs = [Z_CYL_A - (Z_CYL_A - za) * i / 3 for i in range(4)]
            mb.lathe([(r_in_at(z) - 0.02, z) for z in zs], IRON, segments=18, m=zframe())
        for (c, s, rot) in COL[zone]:
            mb.box(c, s, IRON, m=trs((0, 0, 0), rot) if rot != (0, 0, 0) else blib.IDENTITY)
        objs.append(mb)
    # bulkheads with openings: boxes either side + lintel
    def bulk_boxes(mb, z, x_center, w, h, t=0.16):
        r = 2.35
        mb.box(((-r + x_center - w / 2) / 2, 0.75, z), ((x_center - w / 2) + r, 3.2, t), IRON)
        mb.box(((r + x_center + w / 2) / 2, 0.75, z), (r - (x_center + w / 2), 3.2, t), IRON)
        mb.box((x_center, (FLOOR + h + 2.4) / 2, z), (w, 2.4 - (FLOOR + h), t), IRON)
    zone_mb = {mb.name: mb for mb in objs}
    bulk_boxes(zone_mb["Col_Crew_COL"], B1, 0.0, B1_DOOR[0], B1_DOOR[1])
    bulk_boxes(zone_mb["Col_Mid_COL"], B2, 0.8, 1.3, 2.25)
    bulk_boxes(zone_mb["Col_Mid_COL"], B3, 0.8, 1.3, 2.25)
    bulk_boxes(zone_mb["Col_Engine_COL"], B4, 0.0, 1.2, 2.2)
    zone_mb["Col_Engine_COL"].box((0, 0.5, B5), (5.0, 3.0, 0.2), IRON)
    # doorstep outside the hatch so the proxy capsule can leave the hull before handing back to world physics
    zone_mb["Col_Mid_COL"].box((-3.0, FLOOR - 0.1, 0.3), (1.4, 0.2, 1.6), IRON)
    group = blib.empty("InteriorCollision", parent=parent)
    out = []
    for mb in objs:
        o = mb.build(weighted=False)
        o.parent = group
        out.append(o)
    return group, out


# ----------------------------------------------------------------------------------------------------------------------
# Anchors (lights, interaction points)
# ----------------------------------------------------------------------------------------------------------------------

def build_anchors(root):
    group = blib.empty("Anchors", parent=root)
    A = {
        "Light_Head_L": trs((-1.92, -0.98, 8.65), (8, -6, 0)),
        "Light_Head_R": trs((1.92, -0.98, 8.65), (8, 6, 0)),
        "Light_Spot": trs((0, r_out_at(7.9) + 0.57, 8.1), (12, 0, 0)),
        "Light_Cockpit": trs((0, 1.7, 8.05), (90, 0, 0)),
        "Light_Crew_A": trs((0.05, 1.9, 3.9), (90, 0, 0)),
        "Light_Crew_B": trs((0.05, 1.9, 5.9), (90, 0, 0)),
        "Light_Mid": trs((0.8, 1.88, 1.4), (90, 0, 0)),
        "Light_Airlock": trs((-1.2, AIR_TOP - 0.25, 0.3), (90, 0, 0)),
        "Light_AirlockStatus": trs((AIR_X - 0.22, 1.45, 0.3), (90, 0, 0)),     # the status lamp's glow (milestone 2)
        "Light_Cargo_A": trs((0.0, 1.93, ZONES["Cargo"][0] + 1.4), (90, 0, 0)),
        "Light_Cargo_B": trs((0.0, 1.93, ZONES["Cargo"][1] - 1.4), (90, 0, 0)),
        "Light_Engine": trs((0.0, 1.8, -7.4), (90, 0, 0)),
        "Light_Emergency_Mid": trs((0.8, 2.05, 0.3), (90, 0, 0)),
        "Light_Emergency_Engine": trs((-0.9, 1.8, -6.7), (90, 0, 0)),
        "Light_Instruments": trs((0, FLOOR + 1.35, 8.75), (35, 0, 0)),
        "Seat_Pilot": trs((0, FLOOR + 0.57, 8.1)),
        "Seat_PilotEye": trs((0, FLOOR + 1.18, 8.2)),
        "Anchor_HelmStand": trs((0.0, FLOOR, 7.15)),
        "Anchor_CargoHold": trs((0, FLOOR + 0.15, (ZONES["Cargo"][0] + ZONES["Cargo"][1]) / 2)),
        "Anchor_HatchOutside": trs((-3.0, FLOOR, 0.3), (0, 90, 0)),
        "Anchor_HatchInside": trs((-1.5, FLOOR, 0.3), (0, -90, 0)),
        "Anchor_Drip": trs((0.5, 1.76, -7.6)),
        "Anchor_EngineAudio": trs((0, 0.2, -8.6)),
        "Anchor_PropAudio": trs((0, 0, -12.0)),
        "Spawn_Interior": trs((0.8, FLOOR, 1.6), (0, 180, 0)),
    }
    for name, m in A.items():
        anchor(name, m, parent=group)
    return group


# ----------------------------------------------------------------------------------------------------------------------

def main():
    blib.reset_scene()
    root = blib.empty("SM_Sub_Explorer")
    ext = blib.empty("Exterior", parent=root)
    lods = [build_exterior(l, ext) for l in (0, 1, 2)]
    hatch = build_hatch(root)
    prop = build_propeller(root)
    planes = build_bow_planes(root)
    rudder = build_rudder(root)
    spot = build_spotlight(root)
    interior = blib.empty("Interior", parent=root)
    zones = [build_cockpit(interior), build_crew(interior), build_mid(interior), build_cargo(interior), build_engine(interior)]
    build_inner_doors(interior)
    col_group, cols = build_collision(root)
    build_anchors(root)
    for o in lods + zones:
        print(f"PART {o.name} tris={blib.tri_count([o])}")
    for o in (hatch, prop, planes, rudder, spot):
        print(f"PART {o.name} tris={blib.tri_count([o])}")
    for o in cols:
        o.hide_render = True
        o.display_type = "WIRE"
    blib.export_fbx(os.path.join(OUT, "SM_Sub_Explorer.fbx"), [root])
    blib.save_blend("Submarine")
    # previews: exterior 3/4, side, cutaway interior views
    lod_others = lods[1:]
    for o in lod_others:
        o.hide_render = True
    vis = [lods[0], hatch, prop, planes, rudder, spot]
    blib.render_preview(os.path.join(blib.PREVIEW_DIR, "sub_ext_34.png"), vis, size=(1400, 800), view=(1.0, 0.45, 0.8), lens=45, margin=0.85)
    blib.render_preview(os.path.join(blib.PREVIEW_DIR, "sub_ext_port.png"), vis, size=(1400, 600), view=(-1.0, 0.12, 0.0), lens=45, margin=0.8)
    blib.render_preview(os.path.join(blib.PREVIEW_DIR, "sub_ext_rear.png"), vis, size=(1000, 800), view=(0.5, 0.35, -1.0), lens=45, margin=0.9)


main()
