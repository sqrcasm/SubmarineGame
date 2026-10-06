"""Station modular kit: floors, walls (plain / porthole / door), bulkhead door, pillar, ceiling, beams, corridor tube,
railings, gangway, pipes, cables, lamps and exterior legs. 4 m grid, 1 unit = 1 m, authored in Unity coordinates.

Run: blender -b --factory-startup -P build_station_kit.py
Outputs: Assets/Art/Kit/SM_Kit_*.fbx, Art/BlenderSource/StationKit.blend, Art/BlenderSource/previews/kit_*.png

Pivot conventions (see Docs/StyleGuide.md):
  floors/ceilings: center of the walking/visible face; walls: bottom-center of the interior face (interior faces +Z,
  thickness goes to -Z); doors: hinge line at floor level; pipes/beams/railings: start at local origin along +X.
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blib  # noqa: E402
from blib import (MB, bridge, circle, face_around_opening, face_with_round_hole, opening_jambs,  # noqa: E402
                  rounded_top_outline, trs)

OUT = os.path.join(blib.ROOT, "Assets", "Art", "Kit")
W, H, T = 4.0, 4.0, 0.3          # module width, wall height, wall thickness
IRON, BRASS, VERD, GRATE, TREAD = "M_Kit_IronPlate", "M_Kit_Brass", "M_Kit_Verdigris", "M_Kit_Grate", "M_Kit_TreadPlate"
BLACK, GREEN, OCHRE, RED, CREAM = "M_Kit_PaintBlack", "M_Kit_PaintGreen", "M_Kit_PaintOchre", "M_Kit_PaintRed", "M_Kit_PaintCream"
HAZ, RUB, GLASS, BULB, REDBULB = "M_Kit_Hazard", "M_Kit_Rubber", "M_Kit_Glass", "M_Emit_Tungsten", "M_Emit_Red"

BUILT = {}


def asset(fn):
    BUILT[fn.__name__] = fn
    return fn


# ----------------------------------------------------------------------------------------------------------------------
# helpers
# ----------------------------------------------------------------------------------------------------------------------

def wall_bands(mb, x_ranges, front_z=0.0):
    """Skirting, rub rail and cornice on the interior face, for each (x0, x1) span."""
    for x0, x1 in x_ranges:
        wdt = x1 - x0
        cx = (x0 + x1) / 2
        mb.box((cx, 0.14, front_z + 0.03), (wdt, 0.28, 0.06), BLACK, bevel=0.012)
        mb.box((cx, 1.05, front_z + 0.035), (wdt, 0.12, 0.07), BRASS, bevel=0.015)
    mb.box((0, H - 0.14, front_z + 0.05), (W, 0.28, 0.1), IRON, bevel=0.02)


def ribs(mb, xs, front_z=0.0, y0=0.28, y1=None, depth=0.09):
    y1 = y1 if y1 is not None else H - 0.28
    for x in xs:
        mb.box((x, (y0 + y1) / 2, front_z + depth / 2), (0.18, y1 - y0, depth), IRON, bevel=0.02)


# ----------------------------------------------------------------------------------------------------------------------
# floors & structure
# ----------------------------------------------------------------------------------------------------------------------

@asset
def SM_Kit_Floor_4x4():
    mb = MB("SM_Kit_Floor_4x4")
    mb.box((0, -0.1, 0), (W, 0.2, W), IRON, faces=("+y", "-y"), mats={"+y": TREAD})
    # floor seams: thin recessed strips where plates meet (pure geometry detail, cheap)
    for x in (-1.0, 1.0):
        mb.box((x, 0.004, 0), (0.05, 0.008, W), BLACK)
    return [mb.build()]


@asset
def SM_Kit_FloorGrate_4x4():
    mb = MB("SM_Kit_FloorGrate_4x4")
    mb.box((0, -0.02, 0), (W - 0.2, 0.04, W - 0.2), GRATE, faces=("+y", "-y"))
    for z in (-1.95, 1.95):
        mb.box((0, -0.06, z), (W, 0.12, 0.1), IRON, bevel=0.01)
    for x in (-1.95, 1.95):
        mb.box((x, -0.06, 0), (0.1, 0.12, W - 0.2), IRON, bevel=0.01)
    for x in (-1.0, 0.0, 1.0):
        prism_I(mb, (x, -0.04, -1.9), (x, -0.04, 1.9), 0.22, 0.12, GREEN)
    return [mb.build()]


def prism_I(mb, a, b, height, width, mat, flange=0.025, web=0.02):
    """I-beam between points a and b (horizontal), top of beam at a.y."""
    from mathutils import Vector
    av, bv = Vector(a), Vector(b)
    length = (bv - av).length
    d = (bv - av).normalized()
    yaw = math.degrees(math.atan2(d.x, d.z))
    m = trs(a, (0, yaw, 0))
    hw, hh = width / 2, height
    profile = [(-hw, 0), (hw, 0), (hw, -flange), (web / 2, -flange), (web / 2, -hh + flange), (hw, -hh + flange),
               (hw, -hh), (-hw, -hh), (-hw, -hh + flange), (-web / 2, -hh + flange), (-web / 2, -flange), (-hw, -flange)]
    mb.prism(profile, length, mat, m=m)


@asset
def SM_Kit_PoolEdge_4():
    """Walkway edge facing the moon pool (pool lies toward local +Z). Top at y=0, 1 m deep strip."""
    mb = MB("SM_Kit_PoolEdge_4")
    mb.box((0, -0.1, 0.5), (W, 0.2, 1.0), IRON, faces=("+y", "-y"), mats={"+y": TREAD})
    mb.box((0, 0.06, 0.96), (W, 0.12, 0.08), HAZ, bevel=0.015)            # kick lip with hazard paint
    mb.box((0, -0.85, 1.02), (W, 1.7, 0.08), IRON, faces=("+z", "-y"))     # pool wall going into the water
    mb.box((0, -0.25, 1.07), (W, 0.1, 0.06), BRASS, bevel=0.01)            # fender rail
    for x in (-1.5, 0.5):
        mb.cylinder((x, -1.6, 1.15), (x, 0.0, 1.15), 0.09, RUB, segments=10)  # rubber fender posts
    return [mb.build()]


@asset
def SM_Kit_Wall_4x4():
    mb = MB("SM_Kit_Wall_4x4")
    mb.box((0, H / 2, -T / 2), (W, H, T), IRON, faces=("+z", "-z", "+y"))
    wall_bands(mb, [(-W / 2, W / 2)])
    ribs(mb, (-1.0, 1.0))
    ribs(mb, (0.0,), front_z=-T, depth=-0.09)   # exterior rib
    return [mb.build()]


@asset
def SM_Kit_WallPorthole_4x4():
    mb = MB("SM_Kit_WallPorthole_4x4")
    cy, r = 2.1, 0.5
    face_with_round_hole(mb, W, H, 0.0, cy, r, 0.0, 1, IRON)
    face_with_round_hole(mb, W, H, 0.0, cy, r, -T, -1, IRON)
    mb.box((0, H, -T / 2), (W, 0.0001, T), IRON, faces=("+y",))
    # tunnel through the wall
    mb.lathe([(r, 0.0), (r, -T)], IRON, segments=24, m=trs((0, cy, 0), (90, 0, 0)))
    # brass porthole ring with bolts, outer iron ring, glass
    mb.ring((0, cy, 0.05), (0, 0, 1), 0.72, r - 0.02, 0.1, BRASS, segments=28)
    for i in range(10):
        a = 2 * math.pi * i / 10
        mb.cylinder((0.62 * math.cos(a), cy + 0.62 * math.sin(a), 0.1), (0.62 * math.cos(a), cy + 0.62 * math.sin(a), 0.135), 0.03, BRASS, segments=6)
    mb.ring((0, cy, -T - 0.03), (0, 0, 1), 0.66, r - 0.02, 0.06, IRON, segments=24)
    mb.cylinder((0, cy, -0.12), (0, cy, -0.16), r - 0.01, GLASS, segments=24)
    wall_bands(mb, [(-W / 2, W / 2)])
    ribs(mb, (-1.25, 1.25), y0=0.28)
    return [mb.build()]


DOOR_W, DOOR_H, DOOR_R = 1.7, 2.5, 0.45


@asset
def SM_Kit_WallDoor_4x4():
    mb = MB("SM_Kit_WallDoor_4x4")
    outline = rounded_top_outline(DOOR_W, DOOR_H, DOOR_R, 6)
    face_around_opening(mb, W, H, outline, 0.0, 1, IRON)
    face_around_opening(mb, W, H, outline, -T, -1, IRON)
    mb.box((0, H, -T / 2), (W, 0.0001, T), IRON, faces=("+y",))
    opening_jambs(mb, outline, 0.0, -T, IRON)
    # coaming frame around the opening on both faces
    path_front = [(x, y, 0.05) for x, y in rounded_top_outline(DOOR_W + 0.16, DOOR_H + 0.08, DOOR_R + 0.08, 6)[1:]]
    path_front = [(DOOR_W / 2 + 0.08, 0.0, 0.05)] + path_front[1:] + [(-DOOR_W / 2 - 0.08, 0.0, 0.05)]
    mb.sweep([(-0.08, -0.05), (0.08, -0.05), (0.08, 0.05), (-0.08, 0.05)], path_front, BRASS, up=(0, 0, 1))
    path_back = [(x, y, -T - 0.04) for x, y, _ in path_front]
    mb.sweep([(-0.07, -0.04), (0.07, -0.04), (0.07, 0.04), (-0.07, 0.04)], path_back, IRON, up=(0, 0, 1))
    # threshold sill (low enough for a CharacterController step)
    mb.box((0, 0.025, -T / 2), (DOOR_W, 0.05, T + 0.1), BRASS, bevel=0.015)
    wall_bands(mb, [(-W / 2, -DOOR_W / 2 - 0.2), (DOOR_W / 2 + 0.2, W / 2)])
    ribs(mb, (-1.55, 1.55))
    # hazard chevrons above the door
    mb.box((0, DOOR_H + 0.35, 0.02), (1.4, 0.18, 0.04), HAZ)
    return [mb.build()]


@asset
def SM_Kit_BulkheadDoor():
    """Watertight door leaf; pivot on the hinge line at floor level, leaf extends toward +X. It overlaps the doorway
    by 5 cm all round and sits in front of the coaming: place it at local (-(DOOR_W / 2 + 0.05), 0, 0.15) of
    SM_Kit_WallDoor_4x4 (playtest LV-013: the inset leaf left a 4 cm light gap and was 3.5 cm off-centre)."""
    mb = MB("SM_Kit_BulkheadDoor")
    w, h, r, t = DOOR_W + 0.1, DOOR_H + 0.05, DOOR_R + 0.05, 0.1
    outline = rounded_top_outline(w, h, r, 6)
    outline = [(x + w / 2, y) for x, y in outline]
    mb.prism(outline, t, IRON, m=trs((0, 0, -t / 2)))
    # raised border on both faces
    border = [(x, y, t / 2 + 0.02) for x, y in rounded_top_outline(w - 0.1, h - 0.06, r - 0.05, 6)]
    border = [(x + w / 2, y + 0.03, z) for x, y, z in border]
    mb.sweep([(-0.04, -0.02), (0.04, -0.02), (0.04, 0.02), (-0.04, 0.02)], border, IRON, up=(0, 0, 1), closed=True)
    for side in (1, -1):
        z = side * (t / 2 + 0.08)
        cx, cy = w / 2, 1.25
        mb.torus((cx, cy, z), (0, 0, 1), 0.26, 0.028, BRASS if side > 0 else RED, seg_major=24, seg_minor=8)
        mb.cylinder((cx, cy, side * t / 2), (cx, cy, z + side * 0.03), 0.06, BRASS, segments=12)
        for k in range(4):
            a = math.pi / 4 + k * math.pi / 2
            mb.tube([(cx, cy, z), (cx + 0.24 * math.cos(a), cy + 0.24 * math.sin(a), z)], 0.018, BRASS, segments=6, caps=False)
        # porthole
        mb.ring((cx, 1.95, side * (t / 2 + 0.02)), (0, 0, 1), 0.17, 0.11, 0.05, BRASS, segments=18)
    mb.cylinder((w / 2, 1.95, -0.01), (w / 2, 1.95, 0.01), 0.115, GLASS, segments=18)
    for y in (0.35, h - 0.55):
        mb.cylinder((0.02, y, 0.0), (0.02, y + 0.28, 0.0), 0.055, BRASS, segments=10)
    door = mb.build()
    return [door]


@asset
def SM_Kit_Pillar():
    mb = MB("SM_Kit_Pillar")
    mb.box((0, 0.15, 0), (0.62, 0.3, 0.62), IRON, bevel=0.04)
    mb.box((0, H / 2, 0), (0.46, H - 0.6, 0.46), IRON, bevel=0.05)
    mb.box((0, H - 0.15, 0), (0.62, 0.3, 0.62), IRON, bevel=0.04)
    mb.box((0, 1.05, 0), (0.5, 0.12, 0.5), BRASS, bevel=0.02)
    for x in (-0.18, 0.18):
        for z in (-0.18, 0.18):
            mb.cylinder((x, 0.3, z), (x, 0.36, z), 0.03, BRASS, segments=6)
    return [mb.build()]


@asset
def SM_Kit_Ceiling_4x4():
    mb = MB("SM_Kit_Ceiling_4x4")
    mb.box((0, 0.1, 0), (W, 0.2, W), IRON, faces=("-y", "+y"))
    prism_I(mb, (-W / 2, 0.0, 0.0), (W / 2, 0.0, 0.0), 0.45, 0.24, GREEN)
    for z in (-1.0, 1.0):
        mb.box((0, -0.06, z), (W, 0.12, 0.14), IRON, bevel=0.015)
    return [mb.build()]


@asset
def SM_Kit_Beam_4():
    mb = MB("SM_Kit_Beam_4")
    prism_I(mb, (0, 0.0, 0), (W, 0.0, 0), 0.4, 0.22, GREEN)
    for x in (0.5, 2.0, 3.5):
        mb.box((x, -0.2, 0), (0.02, 0.36, 0.2), GREEN)   # web stiffeners
    return [mb.build()]


# ----------------------------------------------------------------------------------------------------------------------
# corridor
# ----------------------------------------------------------------------------------------------------------------------

@asset
def SM_Kit_Corridor_4():
    """Tube corridor along +Z from z=0 to z=4. Walking floor at y=0, tube axis at y=1.3."""
    mb = MB("SM_Kit_Corridor_4")
    ax_y, r_in, r_out, L = 1.3, 1.7, 1.86, 4.0
    m = trs((0, ax_y, 0), (90, 0, 0))   # local +Y of the lathe frame -> Unity +Z
    mb.lathe([(r_out, 0.0), (r_out, L), (r_in, L), (r_in, 0.0), (r_out, 0.0)], IRON, segments=28, m=m)
    for z0 in (0.0, L - 0.16):
        mb.lathe([(r_in, z0), (r_in, z0 + 0.16), (r_in - 0.13, z0 + 0.16), (r_in - 0.13, z0), (r_in, z0)], BRASS if z0 == 0 else IRON, segments=28, m=m)
        mb.lathe([(r_out + 0.08, z0), (r_out + 0.08, z0 + 0.16), (r_out, z0 + 0.16), (r_out, z0), (r_out + 0.08, z0)], IRON, segments=28, m=m)
    # walking floor + gutters
    mb.box((0, -0.04, L / 2), (2.2, 0.08, L), GRATE, faces=("+y",))
    for x in (-1.12, 1.12):
        mb.box((x, -0.05, L / 2), (0.06, 0.16, L), IRON, faces=("+y", "+x", "-x"))
    # side pipes and upper cable trays
    for (x, y, rad, mat) in ((-1.42, 0.75, 0.07, VERD), (-1.38, 1.0, 0.05, GREEN), (1.45, 0.65, 0.06, RED)):
        mb.cylinder((x, y, 0.0), (x, y, L), rad, mat, segments=10, caps=False)
    for x in (-1.05, 1.05):
        mb.box((x, 2.55, L / 2), (0.4, 0.04, L), IRON, faces=("+y", "-y"))
        for k, xo in enumerate((-0.12, 0.0, 0.12)):
            mb.cylinder((x + xo, 2.6, 0.0), (x + xo, 2.6, L), 0.035, RUB, segments=8, caps=False)
    # lamp bracket at the top
    mb.box((0, 2.88, 2.0), (0.3, 0.08, 0.3), IRON, bevel=0.01)
    return [mb.build()]


@asset
def SM_Kit_CorridorEnd_Door():
    """Bulkhead disc closing a corridor tube at z=0, with the standard door opening. Interior faces +Z."""
    mb = MB("SM_Kit_CorridorEnd_Door")
    ax_y, r = 1.3, 1.95
    outline = rounded_top_outline(DOOR_W, DOOR_H, DOOR_R, 6)
    disc = circle(r, 32, 0.0, ax_y)
    for zz, nz in ((0.0, 1), (-0.25, -1)):
        bridge(mb, (0.0, 1.25), disc, outline, zz, nz, IRON, samples=32)
    # outer rim of the disc (seals against the tube)
    mb.lathe([(r, -0.25), (r, 0.0)], IRON, segments=32, m=trs((0, ax_y, 0), (90, 0, 0)))
    opening_jambs(mb, outline, 0.0, -0.25, IRON)
    path = [(x, y, 0.05) for x, y in rounded_top_outline(DOOR_W + 0.16, DOOR_H + 0.08, DOOR_R + 0.08, 6)[2:]]
    path = [(DOOR_W / 2 + 0.08, 0.0, 0.05)] + path + [(-DOOR_W / 2 - 0.08, 0.0, 0.05)]
    mb.sweep([(-0.08, -0.05), (0.08, -0.05), (0.08, 0.05), (-0.08, 0.05)], path, BRASS, up=(0, 0, 1))
    mb.box((0, 0.025, -0.125), (DOOR_W, 0.05, 0.35), BRASS, bevel=0.015)
    return [mb.build()]


# ----------------------------------------------------------------------------------------------------------------------
# railings, gangway, pipes, cables
# ----------------------------------------------------------------------------------------------------------------------

@asset
def SM_Kit_Railing_4():
    mb = MB("SM_Kit_Railing_4")
    for x in (0.0, 2.0):
        mb.box((x, 0.53, 0), (0.07, 1.06, 0.07), OCHRE, bevel=0.01)
        mb.box((x, 0.02, 0), (0.16, 0.04, 0.16), OCHRE, bevel=0.01)
    mb.tube([(0, 1.08, 0), (W, 1.08, 0)], 0.032, BRASS, segments=10)
    mb.tube([(0, 0.6, 0), (W, 0.6, 0)], 0.022, OCHRE, segments=8)
    mb.box((W / 2, 0.07, 0), (W, 0.12, 0.02), HAZ)
    col = MB("SM_Kit_Railing_4_COL")
    col.box((W / 2, 0.6, 0), (W, 1.2, 0.12), IRON)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Kit_RailPost():
    mb = MB("SM_Kit_RailPost")
    mb.box((0, 0.53, 0), (0.07, 1.06, 0.07), OCHRE, bevel=0.01)
    mb.box((0, 0.02, 0), (0.16, 0.04, 0.16), OCHRE, bevel=0.01)
    mb.cylinder((0, 1.06, 0), (0, 1.12, 0), 0.05, BRASS, segments=10)
    return [mb.build()]


@asset
def SM_Kit_Gangway():
    """Boarding bridge, hinge at local origin on the walkway edge, deck extends toward +Z (2.6 m)."""
    mb = MB("SM_Kit_Gangway")
    L, Wd = 2.6, 1.3
    mb.box((0, -0.03, L / 2), (Wd, 0.06, L), GRATE, faces=("+y", "-y"))
    for x in (-Wd / 2, Wd / 2):
        mb.box((x, -0.08, L / 2), (0.08, 0.16, L), OCHRE, bevel=0.012)
        for z in (0.1, L / 2, L - 0.1):
            mb.box((x, 0.5, z), (0.05, 1.0, 0.05), OCHRE)
        mb.tube([(x, 1.02, 0.1), (x, 1.02, L - 0.1)], 0.028, BRASS, segments=8)
        mb.tube([(x, 0.55, 0.1), (x, 0.55, L - 0.1)], 0.02, OCHRE, segments=8)
    mb.cylinder((-Wd / 2 - 0.1, -0.08, 0.0), (Wd / 2 + 0.1, -0.08, 0.0), 0.07, BRASS, segments=10)
    col = MB("SM_Kit_Gangway_COL")
    col.box((0, -0.05, L / 2), (Wd, 0.1, L), IRON)
    col.box((-Wd / 2, 0.6, L / 2), (0.08, 1.1, L), IRON)
    col.box((Wd / 2, 0.6, L / 2), (0.08, 1.1, L), IRON)
    return [mb.build(), col.build(weighted=False)]


def flange(mb, x, rad, mat=BRASS):
    mb.cylinder((x - 0.03, 0, 0), (x + 0.03, 0, 0), rad * 1.45, mat, segments=12)
    for k in range(6):
        a = 2 * math.pi * k / 6
        mb.cylinder((x - 0.045, rad * 1.25 * math.cos(a), rad * 1.25 * math.sin(a)), (x + 0.045, rad * 1.25 * math.cos(a), rad * 1.25 * math.sin(a)), 0.012, mat, segments=5)


@asset
def SM_Kit_Pipe_4():
    mb = MB("SM_Kit_Pipe_4")
    rad = 0.12
    mb.cylinder((0, 0, 0), (W, 0, 0), rad, GREEN, segments=12, caps=False)
    flange(mb, 0.04, rad)
    flange(mb, W - 0.04, rad)
    flange(mb, W / 2, rad, IRON)
    return [mb.build()]


@asset
def SM_Kit_Pipe_Elbow():
    mb = MB("SM_Kit_Pipe_Elbow")
    rad, br = 0.12, 0.45
    pts = []
    for i in range(9):
        a = (math.pi / 2) * i / 8
        pts.append((br * math.sin(a), br - br * math.cos(a), 0.0))
    mb.tube([(-0.0001, 0, 0)] + pts[1:], rad, GREEN, segments=12, caps=False)
    flange(mb, 0.0, rad)
    return [mb.build()]


@asset
def SM_Kit_Pipe_Valve():
    mb = MB("SM_Kit_Pipe_Valve")
    rad = 0.12
    mb.cylinder((0, 0, 0), (1.2, 0, 0), rad, GREEN, segments=12, caps=False)
    mb.lathe([(0, -0.2), (0.17, -0.2), (0.21, -0.1), (0.21, 0.1), (0.17, 0.2), (0, 0.2)], BRASS, segments=14, m=trs((0.6, 0, 0), (0, 0, 90)))
    mb.cylinder((0.6, 0.0, 0.0), (0.6, 0.42, 0.0), 0.035, BRASS, segments=8)
    mb.torus((0.6, 0.44, 0), (0, 1, 0), 0.17, 0.02, RED, seg_major=20, seg_minor=6)
    for k in range(4):
        a = k * math.pi / 2
        mb.tube([(0.6, 0.44, 0), (0.6 + 0.16 * math.cos(a), 0.44, 0.16 * math.sin(a))], 0.012, RED, segments=5, caps=False)
    flange(mb, 0.04, rad)
    flange(mb, 1.16, rad)
    return [mb.build()]


@asset
def SM_Kit_PipeBundle_4():
    mb = MB("SM_Kit_PipeBundle_4")
    for (y, z, rad, mat) in ((0.0, 0.0, 0.1, VERD), (0.24, 0.02, 0.07, GREEN), (0.42, -0.01, 0.05, RED), (0.1, 0.22, 0.05, BRASS)):
        mb.cylinder((0, y, z), (W, y, z), rad, mat, segments=10, caps=False)
    for x in (0.5, 2.0, 3.5):
        mb.box((x, 0.2, -0.08), (0.08, 0.7, 0.06), IRON, bevel=0.01)
        mb.box((x, 0.2, 0.12), (0.06, 0.62, 0.36), IRON)
    return [mb.build()]


@asset
def SM_Kit_CableRun_4():
    mb = MB("SM_Kit_CableRun_4")
    for k, (dy, dz, sag) in enumerate(((0.0, 0.0, 0.18), (0.06, 0.07, 0.24), (-0.04, 0.12, 0.15), (0.03, -0.06, 0.3))):
        pts = [(x, dy - sag * math.sin(math.pi * x / W), dz) for x in [i * W / 12 for i in range(13)]]
        mb.tube(pts, 0.025 if k % 2 else 0.035, RUB, segments=7, caps=False)
    for x in (0.0, W):
        mb.box((x, 0.0, 0.03), (0.08, 0.18, 0.22), IRON, bevel=0.01)
    return [mb.build()]


# ----------------------------------------------------------------------------------------------------------------------
# lamps (Light components are added by the Unity prefab builder at the "LightAnchor" empty)
# ----------------------------------------------------------------------------------------------------------------------

@asset
def SM_Kit_Lamp_Cage():
    """Wall-mounted caged bulb; back plate on the wall (local z=0), lamp toward +Z."""
    mb = MB("SM_Kit_Lamp_Cage")
    mb.box((0, 0, 0.02), (0.2, 0.28, 0.04), IRON, bevel=0.01)
    mb.tube([(0, 0, 0.04), (0, 0, 0.16), (0, -0.04, 0.2)], 0.022, BRASS, segments=8, bend=0.05)
    mb.lathe([(0, 0.0), (0.055, 0.0), (0.06, 0.04), (0.04, 0.07), (0, 0.07)], BRASS, segments=12, m=trs((0, -0.06, 0.2), (180, 0, 0)))
    mb.lathe([(0, 0.0), (0.05, 0.02), (0.065, 0.08), (0.05, 0.14), (0, 0.16)], BULB, segments=12, m=trs((0, -0.13, 0.2), (180, 0, 0)))
    for k in range(6):
        a = 2 * math.pi * k / 6
        x, z = 0.095 * math.cos(a), 0.2 + 0.095 * math.sin(a)
        mb.tube([(x * 0.6, -0.08, 0.2 + (z - 0.2) * 0.6), (x, -0.14, z), (x * 0.7, -0.27, 0.2 + (z - 0.2) * 0.7), (0, -0.31, 0.2)], 0.007, IRON, segments=4, caps=False)
    mb.torus((0, -0.14, 0.2), (0, 1, 0), 0.095, 0.009, IRON, seg_major=16, seg_minor=4)
    return [mb.build()]


@asset
def SM_Kit_Lamp_Dome():
    """Ceiling pendant: hangs from local origin downward (cable 1 m)."""
    mb = MB("SM_Kit_Lamp_Dome")
    mb.cylinder((0, 0, 0), (0, -0.04, 0), 0.08, IRON, segments=10)
    mb.cylinder((0, -0.04, 0), (0, -1.0, 0), 0.012, RUB, segments=6, caps=False)
    shade = [(0.03, -1.0), (0.06, -1.03), (0.2, -1.15), (0.34, -1.3), (0.36, -1.33)]
    mb.lathe(shade[::-1] + [(0, -0.98)], GREEN, segments=20)
    mb.lathe([(0, -1.0)] + [(p[0] - 0.008, p[1] - 0.008) for p in shade], CREAM, segments=20)
    mb.lathe([(0, -1.29), (0.05, -1.27), (0.075, -1.2), (0.06, -1.14), (0, -1.12)], BULB, segments=12)
    return [mb.build()]


@asset
def SM_Kit_Floodlight():
    """Gantry floodlight on a yoke; beam points toward -Y by default, rotate the prefab to aim."""
    mb = MB("SM_Kit_Floodlight")
    mb.box((0, 0.05, 0), (0.7, 0.1, 0.18), IRON, bevel=0.01)   # mount plate spans the yoke arms (was 0.5: arms floated)
    for x in (-0.3, 0.3):
        mb.box((x, -0.18, 0), (0.05, 0.4, 0.12), IRON, bevel=0.01)
    mb.cylinder((-0.33, -0.3, 0), (0.33, -0.3, 0), 0.03, BRASS, segments=8)
    mb.lathe([(0.0, 0.0), (0.24, 0.0), (0.26, -0.05), (0.26, -0.3), (0.2, -0.36), (0.0, -0.36)][::-1], GREEN, segments=20, m=trs((0, -0.3 + 0.18, 0), (0, 0, 0)))
    mb.cylinder((0, -0.48, 0), (0, -0.5, 0), 0.22, BULB, segments=20)
    mb.torus((0, -0.49, 0), (0, 1, 0), 0.235, 0.025, BRASS, seg_major=20, seg_minor=6)
    return [mb.build()]


@asset
def SM_Kit_Beacon():
    mb = MB("SM_Kit_Beacon")
    mb.cylinder((0, 0, 0), (0, 0.06, 0), 0.1, IRON, segments=12)
    mb.lathe([(0, 0.06), (0.075, 0.06), (0.08, 0.14), (0.05, 0.2), (0, 0.21)], REDBULB, segments=12)
    for k in range(4):
        a = k * math.pi / 2
        mb.tube([(0.085 * math.cos(a), 0.06, 0.085 * math.sin(a)), (0.085 * math.cos(a), 0.17, 0.085 * math.sin(a)), (0, 0.23, 0)], 0.008, IRON, segments=4, caps=False)
    return [mb.build()]


# ----------------------------------------------------------------------------------------------------------------------
# exterior
# ----------------------------------------------------------------------------------------------------------------------

@asset
def SM_Kit_ExteriorLeg():
    """Support leg from the station underside (y=0) down 24 m to a footing."""
    mb = MB("SM_Kit_ExteriorLeg")
    mb.cylinder((0, 0, 0), (0, -24, 0), 0.7, IRON, segments=16, caps=False)
    for y in (-0.4, -8, -16):
        mb.cylinder((0, y, 0), (0, y - 0.4, 0), 0.82, BRASS if y == -0.4 else IRON, segments=16)
    mb.lathe([(0.0, -24.0), (2.0, -24.0), (2.0, -23.6), (0.8, -22.8), (0.0, -22.8)], IRON, segments=16)
    for k in range(4):
        a = k * math.pi / 2 + math.pi / 4
        mb.tube([(0.7 * math.cos(a), -6, 0.7 * math.sin(a)), (5.5 * math.cos(a), -23.6, 5.5 * math.sin(a))], 0.16, IRON, segments=8)
    return [mb.build()]


@asset
def SM_Kit_HullPanel_8x4():
    """Exterior skin panel with heavy frames for the outside of large rooms (faces +Z = outward)."""
    mb = MB("SM_Kit_HullPanel_8x4")
    mb.box((0, 2, -0.05), (8, 4, 0.1), IRON, faces=("+z",))
    for x in (-4, 0, 4):
        mb.box((x, 2, 0.12), (0.4, 4, 0.24), IRON, bevel=0.04)
    for y in (0.1, 3.9):
        mb.box((0, y, 0.1), (8, 0.2, 0.2), IRON, bevel=0.03)
    for x in (-2.0, 2.0):
        mb.box((x, 2.0, 0.04), (0.6, 0.12, 0.08), BRASS, bevel=0.01)
    return [mb.build()]


# ----------------------------------------------------------------------------------------------------------------------

def main():
    blib.reset_scene()
    wanted = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    report = []
    x_cursor = 0.0
    preview_objs = []
    for name, fn in BUILT.items():
        if wanted and name not in wanted:
            continue
        objs = fn()
        render_objs = [o for o in objs if not o.name.endswith("_COL")]
        tris = blib.tri_count(render_objs)
        blib.export_fbx(os.path.join(OUT, name + ".fbx"), objs)
        report.append((name, tris))
        # lay out for the .blend overview / preview
        for o in objs:
            o.location.x -= x_cursor  # Blender -X == Unity +X
            if o.name.endswith("_COL"):
                o.hide_render = True
                o.display_type = "WIRE"
        preview_objs += render_objs
        x_cursor += 6.0
    for name, tris in report:
        print(f"ASSET {name} tris={tris}")
    if not wanted:
        blib.save_blend("StationKit")
    if not wanted:
        blib.render_preview(os.path.join(blib.PREVIEW_DIR, "kit_overview.png"), preview_objs, size=(1600, 700), view=(0.35, 0.6, 1.0), lens=30, margin=0.62)


main()
