"""Station modular kit: floors, walls (plain / porthole / door), bulkhead door, pillar, ceiling, beams, corridor tube,
railings, gangway, pipes, cables, lamps and exterior legs. 4 m grid, 1 unit = 1 m, authored in Unity coordinates.

Run: blender -b --factory-startup -P build_station_kit.py
Outputs: Assets/Art/Kit/SM_Kit_*.fbx, Art/BlenderSource/StationKit.blend, Art/BlenderSource/previews/kit_*.png

Pivot conventions (see Docs/StyleGuide.md):
  floors/ceilings: center of the walking/visible face; walls: bottom-center of the interior face (interior faces +Z,
  thickness goes to -Z); doors: hinge line at floor level; pipes/beams/railings: start at local origin along +X.

Wall relief (interior face, wall-local metres): signs and notices hang 5 mm off the plating, so between y = 0.9 and 3.0
nothing stands proud by more than 2 cm except the frames (ribs), the rub rail and the porthole; panels are recessed and
y = 1.08 .. 1.80 is flat plating for notices. The plinth (y < 0.3) and the header with its conduit run (y > 3.5) stand
out up to 0.12 m. Bands, frames and panel seams line up at the module edges, so any two wall types tile.
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blib  # noqa: E402
from blib import (MB, bridge, circle, face_around_opening, face_with_round_hole, opening_jambs,  # noqa: E402
                  rounded_top_outline, trs)
from mathutils import Vector  # noqa: E402

OUT = os.path.join(blib.ROOT, "Assets", "Art", "Kit")
W, H, T = 4.0, 4.0, 0.3          # module width, wall height, wall thickness
IRON, BRASS, VERD, GRATE, TREAD = "M_Kit_IronPlate", "M_Kit_Brass", "M_Kit_Verdigris", "M_Kit_Grate", "M_Kit_TreadPlate"
BLACK, GREEN, OCHRE, RED, CREAM = "M_Kit_PaintBlack", "M_Kit_PaintGreen", "M_Kit_PaintOchre", "M_Kit_PaintRed", "M_Kit_PaintCream"
HAZ, RUB, GLASS, BULB, REDBULB = "M_Kit_Hazard", "M_Kit_Rubber", "M_Kit_Glass", "M_Emit_Tungsten", "M_Emit_Red"
WOOD = "M_Kit_Wood"

BUILT = {}


def asset(fn):
    BUILT[fn.__name__] = fn
    return fn


# ----------------------------------------------------------------------------------------------------------------------
# geometry helpers (Unity space; MB.face orients every face by its normal hint, so hints only need the right side)
# ----------------------------------------------------------------------------------------------------------------------

def _orient(poly):
    """+1 for a counter-clockwise 2D polygon, -1 for clockwise."""
    a = 0.0
    for i in range(len(poly)):
        (x0, y0), (x1, y1) = poly[i], poly[(i + 1) % len(poly)]
        a += x0 * y1 - x1 * y0
    return 1.0 if a > 0 else -1.0


def _ax(axis, t, u, v):
    """Profile coordinates (u, v) at distance t along a Unity axis: x -> (u, v) = (z, y); y -> (x, z); z -> (x, y)."""
    if axis == "x":
        return (t, v, u)
    if axis == "y":
        return (u, t, v)
    return (u, v, t)


def extrude(mb, prof, axis, t0, t1, mat, skip=(), caps=True, edge_mats=None, cap_mat=None):
    """Straight sweep of a closed 2D profile along a Unity axis from t0 to t1 (bands, frames, beams, posts).
    skip: indices i of profile edges prof[i] -> prof[i + 1] that sit against another surface and need no face.
    caps: bool or (start, end). edge_mats: {edge index: material}."""
    n = len(prof)
    s = _orient(prof)
    for i in range(n):
        if i in skip:
            continue
        (u0, v0), (u1, v1) = prof[i], prof[(i + 1) % n]
        du, dv = u1 - u0, v1 - v0
        if abs(du) + abs(dv) < 1e-9:
            continue
        quad = [_ax(axis, t0, u0, v0), _ax(axis, t1, u0, v0), _ax(axis, t1, u1, v1), _ax(axis, t0, u1, v1)]
        mb.poly(quad, (edge_mats or {}).get(i, mat), normal_u=_ax(axis, 0.0, s * dv, -s * du))
    c0, c1 = (caps, caps) if isinstance(caps, bool) else caps
    d = 1.0 if t1 > t0 else -1.0
    for flag, t, sgn in ((c0, t0, -d), (c1, t1, d)):
        if flag:
            mb.poly([_ax(axis, t, u, v) for u, v in prof], cap_mat or mat, normal_u=_ax(axis, sgn, 0.0, 0.0))


def hexhead(mb, c, n, r, h, mat, seg=6, top=1.0):
    """Bolt head, nut, washer or rivet standing on a surface: base ring at c, height h along the outward normal n
    (no hidden underside). top: radius ratio of the flat top; 0 makes a cone that smooths into a domed rivet head."""
    f = blib._frame(Vector(c), Vector(n))
    up = (f.to_3x3() @ Vector((0.0, 1.0, 0.0))).normalized()
    ring = [(math.cos(2 * math.pi * k / seg), math.sin(2 * math.pi * k / seg)) for k in range(seg)]
    base = [f @ Vector((r * cx, 0.0, r * sz)) for cx, sz in ring]
    if top <= 0.0:
        tip = f @ Vector((0.0, h, 0.0))
        for k in range(seg):
            a, b = base[k], base[(k + 1) % seg]
            out = ((a + b) / 2 - f.translation).normalized()
            mb.poly([a, b, tip], mat, normal_u=out * h + up * r)
        return
    tops = [f @ Vector((r * top * cx, h, r * top * sz)) for cx, sz in ring]
    for k in range(seg):
        j = (k + 1) % seg
        out = ((base[k] + base[j]) / 2 - f.translation).normalized()
        mb.poly([base[k], base[j], tops[j], tops[k]], mat, normal_u=out + up * (1.0 - top))
    mb.poly(tops, mat, normal_u=up)


def bolt_ring(mb, center, axis, radius, count, r, h, mat, a0=0.0, top=1.0, seg=6):
    f = blib._frame(Vector(center), Vector(axis))
    for k in range(count):
        a = a0 + 2 * math.pi * k / count
        hexhead(mb, f @ Vector((radius * math.cos(a), 0.0, radius * math.sin(a))), axis, r, h, mat, seg=seg, top=top)


def disc(mb, center, axis, r_out, r_in, thick, mat, seg=16, ch=0.0):
    """Flange, band or washer with no bore face (the pipe or boss through it fills the hole); optional rim chamfer."""
    t = thick / 2
    if ch > 0.0:
        prof = [(r_in, -t), (r_out - ch, -t), (r_out, -t + ch), (r_out, t - ch), (r_out - ch, t), (r_in, t)]
    else:
        prof = [(r_in, -t), (r_out, -t), (r_out, t), (r_in, t)]
    mb.lathe(prof, mat, segments=seg, m=blib._frame(Vector(center), Vector(axis)))


def revolve(mb, prof, mat, seg, m=blib.IDENTITY, down_uv=False):
    """Lathe (same conventions as MB.lathe) with seam-free UVs: u runs round at the profile's largest radius and v along
    its arc length (MB.lathe scales u ring by ring, which shows as rings on a big shade). down_uv projects straight down
    instead, for a reflector seen from below."""
    tu, tv = blib.TILE.get(mat, (1.0, 1.0))
    big = max(r for r, _ in prof)
    acc = [0.0]
    for k in range(1, len(prof)):
        acc.append(acc[-1] + math.hypot(prof[k][0] - prof[k - 1][0], prof[k][1] - prof[k - 1][1]))
    R = m.to_3x3()

    def pt(r, h, a):
        return m @ Vector((r * math.cos(a), h, r * math.sin(a)))

    for k in range(len(prof) - 1):
        (r0, h0), (r1, h1) = prof[k], prof[k + 1]
        for i in range(seg):
            a0, a1 = 2 * math.pi * i / seg, 2 * math.pi * (i + 1) / seg
            am = 0.5 * (a0 + a1)
            pts = [pt(r0, h0, a0), pt(r0, h0, a1), pt(r1, h1, a1), pt(r1, h1, a0)]
            if down_uv:
                uvs = [(p.x / tu, p.z / tv) for p in pts]
            else:
                uvs = [(a0 * big / tu, acc[k] / tv), (a1 * big / tu, acc[k] / tv), (a1 * big / tu, acc[k + 1] / tv),
                       (a0 * big / tu, acc[k + 1] / tv)]
            keep = [j for j in range(4) if all((pts[j] - pts[q]).length > 1e-7 for q in range(j))]
            if len(keep) < 3:
                continue
            n = R @ Vector(((h1 - h0) * math.cos(am), -(r1 - r0), (h1 - h0) * math.sin(am)))
            mb.poly([pts[j] for j in keep], mat, normal_u=n, uvs=[uvs[j] for j in keep])


def face_cells(mb, x0, x1, y0, y1, z, nz, holes=(), mat=IRON, mat_at=None, cuts=()):
    """Planar face z = const (normal +-Z) over [x0, x1] x [y0, y1] minus rectangular holes (hx0, hy0, hx1, hy1), built
    as a full grid on every hole edge so cells and recess chamfers share vertices (no T-junction cracks);
    mat_at(x, y) picks the material per cell (cuts adds horizontal splits for it)."""
    xs = sorted({x0, x1, *[h[0] for h in holes], *[h[2] for h in holes]})
    ys = sorted({y0, y1, *cuts, *[h[1] for h in holes], *[h[3] for h in holes]})
    xs = [x for x in xs if x0 <= x <= x1]
    ys = [y for y in ys if y0 <= y <= y1]
    for j in range(len(ys) - 1):
        ya, yb = ys[j], ys[j + 1]
        for i in range(len(xs) - 1):
            xa, xb = xs[i], xs[i + 1]
            cx, cy = 0.5 * (xa + xb), 0.5 * (ya + yb)
            if any(h[0] < cx < h[2] and h[1] < cy < h[3] for h in holes):
                continue
            mb.poly([(xa, ya, z), (xb, ya, z), (xb, yb, z), (xa, yb, z)], mat_at(cx, cy) if mat_at else mat, normal_u=(0, 0, nz))


def recess(mb, x0, y0, x1, y1, depth, bev, mat, side_mat=None, z=0.0, nz=1.0):
    """Rectangular panel recessed into a face at z (normal nz) with chamfered sides."""
    zf = z - nz * depth
    a0, b0, a1, b1 = x0 + bev, y0 + bev, x1 - bev, y1 - bev
    sm = side_mat or mat
    mb.poly([(a0, b0, zf), (a1, b0, zf), (a1, b1, zf), (a0, b1, zf)], mat, normal_u=(0, 0, nz))
    mb.poly([(x0, y0, z), (x1, y0, z), (a1, b0, zf), (a0, b0, zf)], sm, normal_u=(0, depth, nz * bev))
    mb.poly([(x1, y1, z), (x0, y1, z), (a0, b1, zf), (a1, b1, zf)], sm, normal_u=(0, -depth, nz * bev))
    mb.poly([(x0, y1, z), (x0, y0, z), (a0, b0, zf), (a0, b1, zf)], sm, normal_u=(depth, 0, nz * bev))
    mb.poly([(x1, y0, z), (x1, y1, z), (a1, b1, zf), (a1, b0, zf)], sm, normal_u=(-depth, 0, nz * bev))


def ibeam_profile(h, b, tf, tw, fil=0.012, ch=0.004):
    """Rolled I/H section, counter-clockwise: u across the flanges (centred), v down from the top face at v = 0.
    Root fillets and chamfered flange tips smooth-shade like a real section (weighted normals)."""
    hb, hw = b / 2, tw / 2

    def arc(cu, cv, a0, a1):
        return [(cu + fil * math.cos(math.radians(a)), cv + fil * math.sin(math.radians(a))) for a in (a0, (a0 + a1) / 2, a1)]

    pts = [(-hb + ch, -h), (hb - ch, -h), (hb, -h + ch), (hb, -h + tf - ch), (hb - ch, -h + tf)]
    pts += arc(hw + fil, -h + tf + fil, -90, -180)
    pts += arc(hw + fil, -tf - fil, 180, 90)
    pts += [(hb - ch, -tf), (hb, -tf + ch), (hb, -ch), (hb - ch, 0.0), (-hb + ch, 0.0), (-hb, -ch), (-hb, -tf + ch),
            (-hb + ch, -tf)]
    pts += arc(-hw - fil, -tf - fil, 90, 0)
    pts += arc(-hw - fil, -h + tf + fil, 0, -90)
    pts += [(-hb + ch, -h + tf), (-hb, -h + tf - ch), (-hb, -h + ch)]
    return pts


def web_stiffener(mb, x, hb, bb, tf, tw, side, mat, t=0.012):
    """Sniped stiffener plate welded to one side of an I-beam web (beam along X, top at y = 0)."""
    s = side
    st = [(s * tw / 2, -tf - 0.03), (s * (tw / 2 + 0.03), -tf), (s * (bb / 2 - 0.012), -tf), (s * (bb / 2 - 0.012), -hb + tf),
          (s * (tw / 2 + 0.03), -hb + tf), (s * tw / 2, -hb + tf + 0.03)]
    extrude(mb, st, "x", x - t / 2, x + t / 2, mat, skip=(1, 3, 5))


# ----------------------------------------------------------------------------------------------------------------------
# walls: shared plating, bands and frames
# ----------------------------------------------------------------------------------------------------------------------

SKIRT_TOP = 0.30                 # plinth wash meets the plating
DADO = (0.36, 0.88)              # lower recessed panels (painted)
RAIL = (0.94, 1.08)              # rub-rail backing strip; the brass rail is 0.955 .. 1.065 and 6.8 cm proud
UPPER = (1.80, 3.45)             # upper recessed panels; 1.08 .. 1.80 stays flat plating for notices
HEAD_Y = 3.72                    # header (cornice) underside; the conduit run hangs just below it
REC_D, REC_B = 0.02, 0.01        # panel recess depth and chamfer (63 degrees: steep enough to keep a crisp line)
BOLT_X = (-1.7, -0.45, 0.45, 1.7)  # clips and bolts along the bands: clear of every frame position (1, 1.25, 1.55)
DADO_MAT = GREEN


def wall_mat(x, y):
    return DADO_MAT if y < RAIL[0] else IRON


def panel_columns(xr):
    """Recessed panel spans for frames at +-xr: an edge bay out to the module seam and the centre bay split at x = 0.
    The 6 cm lands at the seam and the centre carry the wall lamps."""
    hw = 0.09 + 0.04
    return [(-W / 2 + 0.06, -xr - hw), (-xr + hw, -0.06), (0.06, xr - hw), (xr + hw, W / 2 - 0.06)]


def wall_face(mb, xr, extra_holes=(), centre_panels=True):
    """Interior plating from the plinth to the header, recessed dado and upper panels between frames at +-xr.
    Returns the plating grid's heights, which the slab ends repeat so the module edge has no T-junctions."""
    cols = panel_columns(xr)
    panels = [(a, DADO[0], b, DADO[1]) for a, b in cols]
    panels += [(a, UPPER[0], b, UPPER[1]) for a, b in (cols if centre_panels else (cols[0], cols[3]))]
    holes = panels + list(extra_holes)
    y0, y1 = SKIRT_TOP - 0.02, HEAD_Y + 0.02
    face_cells(mb, -W / 2, W / 2, y0, y1, 0.0, 1.0, holes=holes, mat_at=wall_mat, cuts=(RAIL[0],))
    for x0, ya, x1, yb in panels:
        recess(mb, x0, ya, x1, yb, REC_D, REC_B, wall_mat(0.0, ya))
    return sorted({y for y in (y0, y1, RAIL[0], *[h[1] for h in holes], *[h[3] for h in holes]) if y0 <= y <= y1})


def wall_shell(mb, ycuts, porthole=None):
    """Exterior face, top, underside and module ends of the 0.3 m slab. ycuts: the plating grid's heights at the module
    edge (from wall_face). porthole: (cy, r) bridges the exterior round the bore inside a small cell."""
    if porthole:
        cy, r = porthole
        c = (-0.84, cy - 0.84, 0.84, cy + 0.84)
        face_cells(mb, -W / 2, W / 2, 0.0, H, -T, -1.0, holes=[c])
        bridge(mb, (0.0, cy), [(c[0], c[1]), (c[2], c[1]), (c[2], c[3]), (c[0], c[3])], circle(r, 32, 0.0, cy), -T, -1,
               IRON, samples=32)
        back_x, back_y = [-W / 2, c[0], c[2], W / 2], [0.0, c[1], c[3], H]
    else:
        mb.poly([(-W / 2, 0, -T), (W / 2, 0, -T), (W / 2, H, -T), (-W / 2, H, -T)], IRON, normal_u=(0, 0, -1))
        back_x, back_y = [-W / 2, W / 2], [0.0, H]
    front_y = [0.0] + [y for y in ycuts if 0.0 < y < H] + [H]
    mb.poly([(x, H, -T) for x in back_x] + [(W / 2, H, 0), (-W / 2, H, 0)], IRON, normal_u=(0, 1, 0))
    mb.poly([(x, 0, -T) for x in back_x] + [(W / 2, 0, 0), (-W / 2, 0, 0)], IRON, normal_u=(0, -1, 0))
    for sx in (-1, 1):
        x = sx * W / 2
        mb.poly([(x, y, -T) for y in back_y] + [(x, y, 0.0) for y in reversed(front_y)], IRON, normal_u=(sx, 0, 0))


def wall_bands(mb, x_ranges, front_z=0.0):
    """Plinth and rub rail along each (x0, x1) span (a door interrupts them); the header and its conduit run span the
    whole module so neighbouring walls continue them."""
    z0 = front_z
    for x0, x1 in x_ranges:
        # steel kick plinth with a sloped wash
        extrude(mb, [(z0, 0.0), (z0 + 0.105, 0.0), (z0 + 0.105, 0.215), (z0 + 0.095, 0.235), (z0, SKIRT_TOP)], "x", x0, x1,
                BLACK, skip=(0, 4))
        # rub rail: dark backing strip and a half-round brass rail with domed bolts
        extrude(mb, [(z0, RAIL[0]), (z0 + 0.012, RAIL[0]), (z0 + 0.012, RAIL[1]), (z0, RAIL[1])], "x", x0, x1, BLACK, skip=(3,))
        rail = [(z0 + 0.012, 0.955), (z0 + 0.04, 0.955), (z0 + 0.054, 0.961), (z0 + 0.064, 0.978), (z0 + 0.068, 1.01),
                (z0 + 0.064, 1.042), (z0 + 0.054, 1.059), (z0 + 0.04, 1.065), (z0 + 0.012, 1.065)]
        extrude(mb, rail, "x", x0, x1, BRASS, skip=(len(rail) - 1,))
        for bx in BOLT_X:
            if x0 + 0.06 < bx < x1 - 0.06:
                hexhead(mb, (bx, 1.01, z0 + 0.0675), (0, 0, 1), 0.011, 0.006, BRASS, top=0.0)
    # header girder with a drip lip, bolted to the plating
    head = [(z0, HEAD_Y), (z0 + 0.08, HEAD_Y), (z0 + 0.105, HEAD_Y + 0.025), (z0 + 0.105, 3.955), (z0 + 0.12, 3.97),
            (z0 + 0.12, H), (z0, H)]
    extrude(mb, head, "x", -W / 2, W / 2, IRON, skip=(6,))
    for bx in BOLT_X:
        hexhead(mb, (bx, 3.85, z0 + 0.105), (0, 0, 1), 0.014, 0.01, IRON)
    # conduit pair under the header, clipped to the plating (runs through the frame webs)
    for cy, cr in ((3.6, 0.022), (3.66, 0.016)):
        mb.cylinder((-W / 2, cy, z0 + cr), (W / 2, cy, z0 + cr), cr, BLACK, segments=8)
    for bx in BOLT_X:
        mb.box((bx, 3.63, z0 + 0.024), (0.03, 0.13, 0.048), IRON, bevel=0.006)


def ribs(mb, xs, front_z=0.0, y0=0.25, y1=None, depth=0.09, rivets=None):
    """Riveted T-frames: base flange riveted flat to the plating (staggered rows either side of the web), web and face
    bar. Ends run into the plinth and header. depth < 0 builds them on the exterior face."""
    y1 = y1 if y1 is not None else HEAD_Y + 0.03
    s = 1.0 if depth > 0 else -1.0
    d = abs(depth)
    rivets = depth > 0 if rivets is None else rivets
    half = [(0.09, 0.0), (0.09, 0.008), (0.085, 0.012), (0.011, 0.012), (0.011, d - 0.015), (0.045, d - 0.015),
            (0.045, d - 0.005), (0.04, d)]
    for x in xs:
        prof = [(x - u, v) for u, v in half] + [(x + u, v) for u, v in reversed(half)]
        prof = [(u, front_z + s * v) for u, v in prof]
        extrude(mb, prof, "y", y0, y1, IRON, skip=(len(prof) - 1,))
        if rivets:
            y, k = max(y0, SKIRT_TOP) + 0.1, 0
            while y < min(y1 - 0.2, 3.5):
                hexhead(mb, (x + (-0.052 if k % 2 == 0 else 0.052), y, front_z + s * 0.012), (0, 0, s), 0.011, 0.007, IRON,
                        top=0.0)
                y += 0.11
                k += 1


def conduit_drop(mb, x):
    """Conduit down the pocket beside a frame web (inside the frame's footprint) from the plinth up to a junction box
    on the header conduit run."""
    r = 0.017
    cx, zc = x - 0.05, 0.012 + r
    mb.tube([(cx, 0.2, zc), (cx, 3.36, zc), (x - 0.2, 3.52, zc)], r, BLACK, segments=8, bend=0.1, bend_steps=3)
    mb.box((x - 0.2, 3.56, 0.04), (0.14, 0.2, 0.08), GREEN, bevel=0.01)       # above the panel recesses
    for sx in (-1, 1):
        for sy in (-1, 1):
            hexhead(mb, (x - 0.2 + sx * 0.05, 3.56 + sy * 0.08, 0.08), (0, 0, 1), 0.007, 0.004, IRON)


# ----------------------------------------------------------------------------------------------------------------------
# floors & structure
# ----------------------------------------------------------------------------------------------------------------------

SEAM_G, SEAM_D = 0.006, 0.010    # deck-plate seam: half width at the surface and depth (59-degree walls: crisp lines)


def deck_plate(mb, x0, z0, x1, z1, k, hole=None):
    """Tread plate with its edges chamfered down into the seams. Alternate plates turn the tread pattern 90 degrees and
    every plate shifts it, so each reads as a separate plate. hole: (x0, z0, x1, z1) opening in the top face."""
    g, d = SEAM_G, SEAM_D
    a0, b0, a1, b1 = x0 + g, z0 + g, x1 - g, z1 - g
    tu, tv = blib.TILE[TREAD]
    ou, ov = (0.37 * k) % 1.0, (0.61 * k) % 1.0

    def uv(p):
        u, v = (p[2] / tu, -p[0] / tv) if k % 2 else (p[0] / tu, p[2] / tv)
        return (u + ou, v + ov)

    def top(xa, za, xb, zb):
        pts = [(xa, 0.0, za), (xb, 0.0, za), (xb, 0.0, zb), (xa, 0.0, zb)]
        mb.poly(pts, TREAD, normal_u=(0, 1, 0), uvs=[uv(p) for p in pts])

    if hole is None:
        top(a0, b0, a1, b1)
    else:                                   # 3 x 3 grid minus the opening: every edge shares the pit's corners
        hx0, hz0, hx1, hz1 = hole
        xs, zs = (a0, hx0, hx1, a1), (b0, hz0, hz1, b1)
        for i in range(3):
            for j in range(3):
                if i != 1 or j != 1:
                    top(xs[i], zs[j], xs[i + 1], zs[j + 1])
    # chamfers into the seams; their top edges carry the same splits as the top grid
    xt = [a0, a1] if hole is None else [a0, hole[0], hole[2], a1]
    zt = [b0, b1] if hole is None else [b0, hole[1], hole[3], b1]
    for pts, n in (([(x0, -d, z0), (x1, -d, z0)] + [(x, 0.0, b0) for x in reversed(xt)], (0, g, -d)),
                   ([(x1, -d, z1), (x0, -d, z1)] + [(x, 0.0, b1) for x in xt], (0, g, d)),
                   ([(x0, -d, z1), (x0, -d, z0)] + [(a0, 0.0, z) for z in zt], (-d, g, 0)),
                   ([(x1, -d, z0), (x1, -d, z1)] + [(a1, 0.0, z) for z in reversed(zt)], (d, g, 0))):
        mb.poly(pts, TREAD, normal_u=n, uvs=[uv(p) for p in pts])


def weld_bead(mb, axis, t0, t1, c, r=0.0042, crown=-0.0025):
    """Rounded weld bead lying in a deck seam along 'x' or 'z' (profile centre c across it), crown under the deck."""
    yc = crown - r
    prof = [(c + r * math.cos(a), yc + r * math.sin(a)) for a in (0.0, math.pi * 0.25, math.pi * 0.5, math.pi * 0.75, math.pi)]
    extrude(mb, prof, axis, t0, t1, IRON, skip=(len(prof) - 1,))


@asset
def SM_Kit_Floor_4x4():
    """Deck tile: eight 2 x 1 m tread plates on V seams (welded inside, open at the module edge so neighbours read as
    separate tiles), a floor drain, closed sides and underside. Walking surface exactly at y = 0."""
    mb = MB("SM_Kit_Floor_4x4")
    drain = (1.38, 1.38, 1.70, 1.70)
    k = 0
    for x0, x1 in ((-2.0, 0.0), (0.0, 2.0)):
        for z0, z1 in ((-2.0, -1.0), (-1.0, 0.0), (0.0, 1.0), (1.0, 2.0)):
            deck_plate(mb, x0, z0, x1, z1, k, hole=drain if (x0 == 0.0 and z0 == 1.0) else None)
            k += 1
    weld_bead(mb, "z", -W / 2, W / 2, 0.0)
    for z in (-1.0, 0.0, 1.0):
        weld_bead(mb, "x", -W / 2, W / 2, z)
    # drain: pit with a dark sump under a slotted grate on two bearers
    hx0, hz0, hx1, hz1 = drain
    pit = 0.06
    for quad, n in (([(hx0, 0, hz0), (hx1, 0, hz0), (hx1, -pit, hz0), (hx0, -pit, hz0)], (0, 0, 1)),
                    ([(hx1, 0, hz1), (hx0, 0, hz1), (hx0, -pit, hz1), (hx1, -pit, hz1)], (0, 0, -1)),
                    ([(hx0, 0, hz1), (hx0, 0, hz0), (hx0, -pit, hz0), (hx0, -pit, hz1)], (1, 0, 0)),
                    ([(hx1, 0, hz0), (hx1, 0, hz1), (hx1, -pit, hz1), (hx1, -pit, hz0)], (-1, 0, 0))):
        mb.poly(quad, IRON, normal_u=n)
    mb.poly([(hx0, -pit, hz0), (hx1, -pit, hz0), (hx1, -pit, hz1), (hx0, -pit, hz1)], BLACK, normal_u=(0, 1, 0))
    mb.poly([(hx0, -0.006, hz0), (hx1, -0.006, hz0), (hx1, -0.006, hz1), (hx0, -0.006, hz1)], GRATE, normal_u=(0, 1, 0))
    for z in (hz0 + 0.08, hz1 - 0.08):
        mb.box(((hx0 + hx1) / 2, -0.018, z), (hx1 - hx0, 0.024, 0.012), IRON, faces=("+y", "+z", "-z"))
    # slab sides (below the edge chamfers) and underside
    for s in (-1, 1):
        e = s * W / 2
        mb.poly([(e, -SEAM_D, -W / 2), (e, -SEAM_D, W / 2), (e, -0.2, W / 2), (e, -0.2, -W / 2)], IRON, normal_u=(s, 0, 0))
        mb.poly([(-W / 2, -SEAM_D, e), (W / 2, -SEAM_D, e), (W / 2, -0.2, e), (-W / 2, -0.2, e)], IRON, normal_u=(0, 0, s))
    mb.poly([(-W / 2, -0.2, -W / 2), (W / 2, -0.2, -W / 2), (W / 2, -0.2, W / 2), (-W / 2, -0.2, W / 2)], IRON,
            normal_u=(0, -1, 0))
    return [mb.build()]


def grating_panel(mb, x0, x1, z0, z1, h=0.04, t=0.006, tb=0.005, pitch=0.05, cross=0.12):
    """Welded bar grating: banding bars round the edge, bearing bars on edge along X, cross rods just under flush
    (no coplanar tops). Only the faces you can see from above are built."""
    for z in (z0 + t / 2, z1 - t / 2):
        mb.box(((x0 + x1) / 2, -h / 2, z), (x1 - x0, h, t), IRON, faces=("+y", "+z", "-z", "+x", "-x"))
    for x in (x0 + t / 2, x1 - t / 2):
        mb.box((x, -h / 2, (z0 + z1) / 2), (t, h, z1 - z0 - 2 * t), IRON, faces=("+y", "+x", "-x"))
    inner = z1 - z0 - 2 * t
    n = max(1, int(round(inner / pitch)) - 1)
    for i in range(1, n + 1):
        z = z0 + t + i * inner / (n + 1)
        mb.box(((x0 + x1) / 2, -h / 2, z), (x1 - x0 - 2 * t, h, tb), IRON, faces=("+y", "+z", "-z"))
    span = x1 - x0 - 2 * t
    m = max(1, int(round(span / cross)) - 1)
    for i in range(1, m + 1):
        x = x0 + t + i * span / (m + 1)
        mb.box((x, -0.0055, (z0 + z1) / 2), (tb, 0.008, inner), IRON, faces=("+y", "+x", "-x"))


@asset
def SM_Kit_FloorGrate_4x4():
    """Service-trench cover: four bar-grating panels (top flush at y = 0) in an angle frame, on three stringers over a
    0.25 m trench with pipes and cables that run on into the next grate tile."""
    mb = MB("SM_Kit_FloorGrate_4x4")
    hw, iw, td = W / 2, W / 2 - 0.06, 0.25
    for s in (-1, 1):
        for xa, xb in ((-hw, -iw), (-iw, iw), (iw, hw)):      # split at the corners: no T-junctions with the side strips
            mb.poly([(xa, 0, s * iw), (xb, 0, s * iw), (xb, 0, s * hw), (xa, 0, s * hw)], IRON, normal_u=(0, 1, 0))
        mb.poly([(s * iw, 0, -iw), (s * hw, 0, -iw), (s * hw, 0, iw), (s * iw, 0, iw)], IRON, normal_u=(0, 1, 0))
        mb.poly([(-iw, 0, s * iw), (iw, 0, s * iw), (iw, -td, s * iw), (-iw, -td, s * iw)], IRON, normal_u=(0, 0, -s))
        mb.poly([(s * iw, 0, -iw), (s * iw, 0, iw), (s * iw, -td, iw), (s * iw, -td, -iw)], IRON, normal_u=(-s, 0, 0))
        mb.poly([(-hw, 0, s * hw), (hw, 0, s * hw), (hw, -td - 0.01, s * hw), (-hw, -td - 0.01, s * hw)], IRON, normal_u=(0, 0, s))
        mb.poly([(s * hw, 0, -hw), (s * hw, 0, hw), (s * hw, -td - 0.01, hw), (s * hw, -td - 0.01, -hw)], IRON, normal_u=(s, 0, 0))
    mb.poly([(-iw, -td, -iw), (iw, -td, -iw), (iw, -td, iw), (-iw, -td, iw)], BLACK, normal_u=(0, 1, 0))
    mb.poly([(-hw, -td - 0.01, -hw), (hw, -td - 0.01, -hw), (hw, -td - 0.01, hw), (-hw, -td - 0.01, hw)], IRON,
            normal_u=(0, -1, 0))
    for px0, px1 in ((-iw + 0.004, -0.005), (0.005, iw - 0.004)):
        for pz0, pz1 in ((-iw + 0.004, -0.005), (0.005, iw - 0.004)):
            grating_panel(mb, px0, px1, pz0, pz1)
    sb = ibeam_profile(0.12, 0.08, 0.008, 0.006, fil=0.006, ch=0.002)
    for xc in (-0.97, 0.0, 0.97):
        extrude(mb, [(u + xc, v - 0.04) for u, v in sb], "z", -iw, iw, GREEN, caps=False)
    # trench services: two pipes on saddles and a cable run, continuous through the tile ends
    for x, rr, mat in ((-1.5, 0.065, GREEN), (-1.25, 0.045, VERD)):
        y = -td + 0.035 + rr
        mb.cylinder((x, y, -hw), (x, y, hw), rr, mat, segments=16, caps=False)
        for z in (-1.0, 1.0):
            mb.box((x, -td + 0.0175, z), (rr * 2 + 0.04, 0.035, 0.08), IRON, bevel=0.008)
    for x, rr in ((1.18, 0.022), (1.235, 0.018), (1.285, 0.02)):
        mb.cylinder((x, -td + rr, -hw), (x, -td + rr, hw), rr, RUB, segments=8, caps=False)
    return [mb.build()]


def prism_I(mb, a, b, height, width, mat, flange=0.025, web=0.02):
    """I-beam between points a and b (horizontal), top of beam at a.y."""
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
    """Walkway edge facing the moon pool (pool lies toward local +Z). Top at y=0, 1 m deep strip.
    The deck strip sits under the floor tiles; what shows is the hazard-painted coping kerb (12 cm), the pool wall down
    into the water (surface about y = -0.39 here), a timber rubbing strake at the waterline and rubber fenders on
    bolted bands. The whole mesh is the collider."""
    return pool_edge("SM_Kit_PoolEdge_4")


# The boarding gangway crosses the port edge across the joint of two modules (world z -0.45..1.05); these variants leave
# the kerb out under it, the deck running flush to the pool wall, so the kerb no longer pokes through the gangway's deck.
@asset
def SM_Kit_PoolEdge_4_GapStart():
    return pool_edge("SM_Kit_PoolEdge_4_GapStart", gap=(-W / 2, -1.5))


@asset
def SM_Kit_PoolEdge_4_GapEnd():
    return pool_edge("SM_Kit_PoolEdge_4_GapEnd", gap=(0.9, W / 2))


def pool_edge(name, gap=None):
    """The pool-edge module; gap = (x0, x1) leaves the kerb out over that span of local x."""
    mb = MB(name)
    mb.box((0, -0.1, 0.45), (W, 0.2, 0.9), IRON, faces=("+y", "-y", "-z"), mats={"+y": TREAD})
    kerb = [(0.90, -0.2), (0.90, 0.095), (0.925, 0.12), (1.035, 0.12), (1.06, 0.095), (1.06, -0.2)]
    spans = [(-W / 2, W / 2)] if gap is None else [(a, b) for a, b in ((-W / 2, gap[0]), (gap[1], W / 2)) if b - a > 1e-3]
    for a, b in spans:
        extrude(mb, kerb, "x", a, b, HAZ, edge_mats={5: IRON}, cap_mat=IRON)
    if gap is not None:
        # Flush deck plate over the gap, nosed with hazard paint where it meets the pool wall.
        g0, g1 = gap
        mb.box(((g0 + g1) / 2, -0.1, 0.98), (g1 - g0, 0.2, 0.16), IRON, faces=("+y", "-y", "+z"), mats={"+y": TREAD})
        mb.box(((g0 + g1) / 2, -0.012, 1.05), (g1 - g0, 0.024, 0.02), HAZ, bevel=0.003)
    mb.box((0, -0.95, 1.03), (W, 1.5, 0.06), IRON, faces=("+z", "-z", "-y"))
    fenders = (-1.5, 0.5)
    for sx0, sx1 in ((-W / 2, -1.62), (-1.38, 0.38), (0.62, W / 2)):
        mb.box(((sx0 + sx1) / 2, -0.28, 1.1), (sx1 - sx0, 0.16, 0.08), WOOD, bevel=0.012)
        n = max(1, int(round((sx1 - sx0) / 0.6)))
        for i in range(n):
            bx = sx0 + 0.12 + i * (sx1 - sx0 - 0.24) / max(1, n - 1) if n > 1 else (sx0 + sx1) / 2
            hexhead(mb, (bx, -0.28, 1.14), (0, 0, 1), 0.013, 0.007, IRON)
    fz = 1.06 + 0.085
    for fx in fenders:
        prof = [(0.0, -1.47), (0.05, -1.465), (0.075, -1.445), (0.085, -1.41), (0.085, -0.13), (0.075, -0.095),
                (0.05, -0.075), (0.0, -0.07)]
        mb.lathe(prof, RUB, segments=12, m=trs((fx, 0.0, fz)))
        for by in (-0.3, -1.2):
            disc(mb, (fx, by, fz), (0, 1, 0), 0.093, 0.085, 0.045, IRON, seg=12)
            mb.box((fx, by, 1.066), (0.18, 0.065, 0.012), IRON, bevel=0.003)
            for sx in (-1, 1):
                hexhead(mb, (fx + sx * 0.076, by, 1.072), (0, 0, 1), 0.011, 0.007, IRON)
    return [mb.build()]


@asset
def SM_Kit_Wall_4x4():
    mb = MB("SM_Kit_Wall_4x4")
    wall_shell(mb, wall_face(mb, 1.0))
    wall_bands(mb, [(-W / 2, W / 2)])
    ribs(mb, (-1.0, 1.0))
    ribs(mb, (0.0,), front_z=-T, y0=0.0, y1=H, depth=-0.09)   # exterior frame
    conduit_drop(mb, -1.0)
    return [mb.build()]


def porthole(mb, cy, r):
    """Pressure scuttle in a 0.52 m bore: painted doubler ring, bolted brass frame with a flared bore, glass held 0.2 m
    deep between a brass retaining ring and a steel seat, steel outer ring on the sea side. All rounds use the wall
    hole's 32 vertices so the parts share edges with the plating."""
    m = trs((0.0, cy, 0.0), (90, 0, 0))          # lathe axis (local +Y) -> Unity +Z
    prof = [(0.84, 0.0), (0.84, 0.01), (0.83, 0.02), (0.715, 0.02), (0.715, 0.07), (0.70, 0.092), (0.68, 0.105),
            (0.58, 0.105), (0.56, 0.098), (0.535, 0.06), (r, 0.0)]
    mb.lathe(prof, BRASS, segments=32, m=m, mats=[BLACK, BLACK, BLACK] + [BRASS] * 7)
    mb.lathe([(r, 0.0), (r, -T)], IRON, segments=32, m=m)
    mb.lathe([(r, -0.16), (0.47, -0.163), (0.452, -0.172), (0.45, -0.19), (r, -0.19)], BRASS, segments=32, m=m)
    mb.poly([(r * math.cos(2 * math.pi * k / 32), cy + r * math.sin(2 * math.pi * k / 32), -0.195) for k in range(32)],
            GLASS, normal_u=(0, 0, 1))
    mb.lathe([(r, -0.20), (0.475, -0.20), (0.465, -0.21), (0.465, -0.225), (r, -0.225)], IRON, segments=32, m=m)
    mb.lathe([(r, -T), (r, -0.35), (0.53, -0.36), (0.665, -0.36), (0.68, -0.345), (0.68, -T)], IRON, segments=32, m=m)
    bolt_ring(mb, (0.0, cy, 0.105), (0, 0, 1), 0.63, 16, 0.016, 0.013, BRASS, a0=math.pi / 16)
    bolt_ring(mb, (0.0, cy, 0.02), (0, 0, 1), 0.78, 12, 0.012, 0.007, BLACK, top=0.0)


@asset
def SM_Kit_WallPorthole_4x4():
    mb = MB("SM_Kit_WallPorthole_4x4")
    cy, r = 2.1, 0.52
    cell = (-1.16, RAIL[1], 1.16, HEAD_Y + 0.02)     # flat plating round the scuttle, between the frames
    ycuts = wall_face(mb, 1.25, extra_holes=(cell,), centre_panels=False)
    rect = [(cell[0], cell[1]), (cell[2], cell[1]), (cell[2], cell[3]), (cell[0], cell[3])]
    bridge(mb, (0.0, cy), rect, circle(r, 32, 0.0, cy), 0.0, 1, IRON, samples=32)
    wall_shell(mb, ycuts, porthole=(cy, r))
    wall_bands(mb, [(-W / 2, W / 2)])
    ribs(mb, (-1.25, 1.25))
    porthole(mb, cy, r)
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
    """Rolled H column against the wall: flanges face +-X (the hall and the wall), web in the plane z = 0 like the
    transverse beams it carries. Base and cap plates are bolted (stacked pillars make a bolted splice at 4 m), with
    sniped gussets on the web and wings carrying the flange tips out to the plate edge."""
    mb = MB("SM_Kit_Pillar")
    hp, bp, tf, tw, pl = 0.40, 0.40, 0.026, 0.016, 0.04
    prof = [(v + hp / 2, u) for u, v in ibeam_profile(hp, bp, tf, tw, fil=0.016, ch=0.005)]
    extrude(mb, prof, "y", pl, H - pl, GREEN, caps=False)
    for y in (pl / 2, H - pl / 2):
        mb.box((0, y, 0), (0.62, pl, 0.62), BLACK, bevel=0.008)
    for yb, sy in ((pl, 1.0), (H - pl, -1.0)):
        for sx in (-1.0, 1.0):
            g = [(sx * hp / 2, yb), (sx * 0.30, yb), (sx * 0.30, yb + sy * 0.03), (sx * 0.214, yb + sy * 0.26),
                 (sx * hp / 2, yb + sy * 0.26)]
            extrude(mb, g, "z", -0.008, 0.008, GREEN, skip=(0, 4))
            xm = sx * (hp / 2 - tf / 2)
            for sz in (-1.0, 1.0):
                wing = [(sz * bp / 2, yb), (sz * 0.30, yb), (sz * 0.30, yb + sy * 0.025), (sz * 0.212, yb + sy * 0.2),
                        (sz * bp / 2, yb + sy * 0.2)]
                extrude(mb, wing, "x", xm - 0.008, xm + 0.008, GREEN, skip=(0, 4))
    for y in (3.16, 3.54):             # continuity plates round the transverse beam's flanges (upper storey; 3 cm thick so
        for sz in (-1, 1):             # they enclose the flanges of the beam passing through instead of z-fighting them)
            mb.box((0, y, sz * (bp / 2 + tw / 2) / 2), (hp - 2 * tf, 0.03, bp / 2 - tw / 2 - 0.006), GREEN)
    for sx in (-1, 1):
        for sz in (-1, 1):
            x, z = sx * 0.255, sz * 0.255
            hexhead(mb, (x, pl, z), (0, 1, 0), 0.034, 0.006, BLACK, seg=12)             # washer
            hexhead(mb, (x, pl + 0.006, z), (0, 1, 0), 0.026, 0.022, IRON)               # anchor nut
            hexhead(mb, (x, pl + 0.028, z), (0, 1, 0), 0.013, 0.02, IRON, top=0.7)       # stud end
            hexhead(mb, (x, H - pl, z), (0, -1, 0), 0.026, 0.02, IRON)                   # splice nut under the cap
            hexhead(mb, (x, H - pl - 0.02, z), (0, -1, 0), 0.013, 0.016, IRON, top=0.7)
    return [mb.build()]


@asset
def SM_Kit_Ceiling_4x4():
    """Deck overhead (visible face y = 0): main girder along X with stiffeners and a bolted half-splice at each module
    end, two bulb-T stiffeners, a ladder cable tray on trapeze hangers and a red fire main on ring hangers with a
    flanged joint. Everything along X continues into the neighbouring tiles; nothing sits on the lamp lines (z = 0, +-2)
    except the girder the pendants hang from."""
    mb = MB("SM_Kit_Ceiling_4x4")
    mb.box((0, 0.1, 0), (W, 0.2, W), IRON, faces=("-y", "+y", "+x", "-x", "+z", "-z"))
    hb, bb, tf, tw = 0.45, 0.24, 0.022, 0.014
    extrude(mb, ibeam_profile(hb, bb, tf, tw, fil=0.014), "x", -W / 2, W / 2, GREEN)
    for x in (-1.5, -0.5, 0.5, 1.5):
        for s in (-1, 1):
            web_stiffener(mb, x, hb, bb, tf, tw, s, GREEN)
    for sx in (-1, 1):
        xc = sx * (W / 2 - 0.0625)
        bxp = sx * (W / 2 - 0.06)
        for s in (-1, 1):
            mb.box((xc, -hb / 2, s * (tw / 2 + 0.006)), (0.125, 0.3, 0.012), GREEN)
            for by in (-0.13, -0.225, -0.32):
                hexhead(mb, (bxp, by, s * (tw / 2 + 0.012)), (0, 0, s), 0.016, 0.012, IRON, top=1.0 if s > 0 else 0.8)
        mb.box((xc, -hb - 0.004, 0), (0.125, 0.008, bb - 0.02), GREEN)
        for bz in (-0.075, 0.075):
            hexhead(mb, (bxp, -hb - 0.008, bz), (0, -1, 0), 0.014, 0.006, IRON)
    for zc in (-1.0, 1.0):
        half = [(0.06, 0.0), (0.06, -0.01), (0.008, -0.01), (0.008, -0.125), (0.03, -0.125), (0.03, -0.14)]
        prof = [(zc + u, v) for u, v in half] + [(zc - u, v) for u, v in reversed(half)]
        extrude(mb, prof, "x", -W / 2, W / 2, IRON, skip=(len(prof) - 1,))
    # ladder cable tray on trapeze hangers
    tz0, tz1, ty0, ty1 = -0.78, -0.42, -0.38, -0.30
    for zc, s in ((tz0, 1.0), (tz1, -1.0)):
        c = [(zc, ty1), (zc, ty0), (zc + s * 0.03, ty0), (zc + s * 0.03, ty0 + 0.008), (zc + s * 0.007, ty0 + 0.008),
             (zc + s * 0.007, ty1 - 0.008), (zc + s * 0.03, ty1 - 0.008), (zc + s * 0.03, ty1)]
        extrude(mb, c, "x", -W / 2, W / 2, IRON)
    for k in range(16):
        mb.box((-W / 2 + 0.125 + k * 0.25, ty0 + 0.006, (tz0 + tz1) / 2), (0.03, 0.012, tz1 - tz0 - 0.014), IRON)
    for z, rr in ((-0.72, 0.022), (-0.665, 0.017), (-0.6, 0.025), (-0.535, 0.019), (-0.48, 0.015)):
        mb.cylinder((-W / 2, ty0 + 0.012 + rr, z), (W / 2, ty0 + 0.012 + rr, z), rr, RUB, segments=8)
    for x in (-1.0, 1.0):
        for z in (tz0 - 0.02, tz1 + 0.02):
            mb.cylinder((x, 0.0, z), (x, ty0 - 0.045, z), 0.008, IRON, segments=6)
            hexhead(mb, (x, ty0 - 0.036, z), (0, -1, 0), 0.014, 0.012, IRON)
        mb.box((x, ty0 - 0.018, (tz0 + tz1) / 2), (0.04, 0.036, tz1 - tz0 + 0.1), IRON, bevel=0.004)
    # fire main on ring hangers, flanged joint near the +X end
    pz, py, pr = 0.62, -0.25, 0.07
    mb.cylinder((-W / 2, py, pz), (W / 2, py, pz), pr, RED, segments=16, caps=False)
    for x in (1.915, 1.945):
        disc(mb, (x, py, pz), (1, 0, 0), pr * 1.6, pr, 0.03, RED, seg=16, ch=0.005)
    bolt_ring(mb, (1.9, py, pz), (-1, 0, 0), pr * 1.33, 6, 0.012, 0.01, IRON)
    bolt_ring(mb, (1.96, py, pz), (1, 0, 0), pr * 1.33, 6, 0.012, 0.012, IRON, top=0.8)
    for x in (-1.0, 0.7):
        mb.cylinder((x, 0.0, pz), (x, py + pr + 0.004, pz), 0.009, IRON, segments=6, caps=False)
        disc(mb, (x, py, pz), (1, 0, 0), pr + 0.008, pr, 0.035, IRON, seg=12)
        mb.box((x, py + pr + 0.01, pz), (0.035, 0.022, 0.03), IRON, bevel=0.004)
    return [mb.build()]


@asset
def SM_Kit_Beam_4():
    """Transverse I-beam along +X, top at y = 0: rolled section with fillets, stiffener pairs every metre, half web and
    flange splice plates bolted at each end (the next beam carries the other half)."""
    mb = MB("SM_Kit_Beam_4")
    hb, bb, tf, tw = 0.40, 0.22, 0.02, 0.012
    extrude(mb, ibeam_profile(hb, bb, tf, tw, fil=0.014), "x", 0.0, W, GREEN)
    for x in (1.0, 2.0, 3.0):
        for s in (-1, 1):
            web_stiffener(mb, x, hb, bb, tf, tw, s, GREEN)
    for x0 in (0.0, W - 0.125):
        xc, bx = x0 + 0.0625, (0.06 if x0 == 0.0 else W - 0.06)
        for s in (-1, 1):
            mb.box((xc, -hb / 2, s * (tw / 2 + 0.006)), (0.125, 0.26, 0.012), GREEN)
            for by in (-0.11, -0.2, -0.29):
                hexhead(mb, (bx, by, s * (tw / 2 + 0.012)), (0, 0, s), 0.015, 0.011, IRON, top=1.0 if s > 0 else 0.8)
        mb.box((xc, -hb - 0.004, 0), (0.125, 0.008, bb - 0.02), GREEN)
        for bz in (-0.07, 0.07):
            hexhead(mb, (bx, -hb - 0.008, bz), (0, -1, 0), 0.013, 0.006, IRON)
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
    """Pool-end railing along +X: tube stanchions at x = 0 and 2 in cast sockets on bolted base plates, top and knee
    rails through tee fittings, hazard toe board. The rails run to x = 4, where the next section's stanchion takes them.
    Symmetric about z = 0 (it is used facing both ways)."""
    mb = MB("SM_Kit_Railing_4")
    top_y, knee_y = 1.06, 0.55
    for x in (0.0, 2.0):
        mb.box((x, 0.006, 0), (0.15, 0.012, 0.15), OCHRE, bevel=0.004)
        for sx in (-1, 1):
            for sz in (-1, 1):
                hexhead(mb, (x + sx * 0.05, 0.012, sz * 0.05), (0, 1, 0), 0.011, 0.008, IRON)
        mb.lathe([(0.034, 0.012), (0.034, 0.03), (0.027, 0.07), (0.025, 0.1), (0.022, 0.1)], OCHRE, segments=12, m=trs((x, 0, 0)))
        mb.cylinder((x, 0.1, 0), (x, top_y, 0), 0.022, OCHRE, segments=12, caps=False)
        for y, r in ((top_y, 0.026), (knee_y, 0.02)):
            mb.cylinder((x - 0.045, y, 0), (x + 0.045, y, 0), r + 0.008, OCHRE, segments=12)
    mb.cylinder((0.0, top_y, 0), (W, top_y, 0), 0.026, OCHRE, segments=12)
    mb.cylinder((0.0, knee_y, 0), (W, knee_y, 0), 0.02, OCHRE, segments=12)
    mb.box((W / 2, 0.062, 0), (W, 0.1, 0.012), HAZ, bevel=0.003)
    col = MB("SM_Kit_Railing_4_COL")
    col.box((W / 2, 0.6, 0), (W, 1.2, 0.12), IRON)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Kit_RailPost():
    """End stanchion for SM_Kit_Railing_4 (the railing's rails run to x = 4 and need a post there): the railing's tube
    stanchion on a bolted base plate, with tee fittings for both rails and a domed end cap."""
    mb = MB("SM_Kit_RailPost")
    top_y, knee_y = 1.06, 0.55
    mb.box((0, 0.006, 0), (0.15, 0.012, 0.15), OCHRE, bevel=0.004)
    for sx in (-1, 1):
        for sz in (-1, 1):
            hexhead(mb, (sx * 0.05, 0.012, sz * 0.05), (0, 1, 0), 0.011, 0.008, IRON)
    mb.lathe([(0.034, 0.012), (0.034, 0.03), (0.027, 0.07), (0.025, 0.1), (0.022, 0.1)], OCHRE, segments=12)
    mb.cylinder((0, 0.1, 0), (0, top_y, 0), 0.022, OCHRE, segments=12, caps=False)
    for y, r in ((top_y, 0.026), (knee_y, 0.02)):
        mb.cylinder((-0.045, y, 0), (0.0, y, 0), r + 0.008, OCHRE, segments=12)
    mb.lathe([(0.0, top_y + 0.045), (0.02, top_y + 0.04), (0.03, top_y + 0.02), (0.03, top_y - 0.03), (0.0, top_y - 0.03)], OCHRE, segments=12)
    return [mb.build()]


@asset
def SM_Kit_Gangway():
    """Boarding bridge, hinge at local origin on the walkway edge, deck extends toward +Z (2.6 m).
    Tread-plate deck on cross bearers between channel stringers that rise 10 cm as kick plates; bent top rails and
    knee rails on socketed stanchions; outboard hinges on floor brackets; hazard toe plate at the root, hazard nosing
    and a rubber roller at the far end."""
    mb = MB("SM_Kit_Gangway")
    L, Wd = 2.6, 1.3
    xi = 0.644                                        # stringer web, inner face
    mb.box((0, -0.005, (0.03 + L - 0.04) / 2), (2 * xi, 0.01, L - 0.07), TREAD, mats={"-y": OCHRE, "+z": OCHRE, "-z": OCHRE})
    mb.box((0, -0.02, L - 0.02), (2 * xi, 0.04, 0.04), HAZ, bevel=0.004)
    extrude(mb, [(-0.065, -0.015), (0.03, -0.015), (0.03, 0.0), (-0.065, -0.013)], "x", -xi, xi, HAZ, skip=(0,))
    # Where the root rests on the walkway and the pool edge's deck plate (the first 1.25 m) the stringers stop at the
    # deck; over the water they are full 16 cm channels (the deep ones used to sink 14 cm into the floor).
    land = 1.25
    for s in (-1.0, 1.0):
        for z0, z1, bot in ((0.0, land, -0.012), (land, L, -0.16)):
            c = [(s * xi, bot), (s * 0.70, bot), (s * 0.70, bot + 0.012), (s * 0.656, bot + 0.012), (s * 0.656, 0.088),
                 (s * 0.70, 0.088), (s * 0.70, 0.10), (s * xi, 0.10)]
            extrude(mb, c, "z", z0, z1, OCHRE)
    for z in (1.3, 2.2):
        mb.box((0, -0.035, z), (2 * xi, 0.05, 0.05), OCHRE, faces=("-y", "+z", "-z"))
    xr = 0.672
    for s in (-1.0, 1.0):
        x = s * xr
        mb.tube([(x, 0.1, 0.09), (x, 1.02, 0.09), (x, 1.02, L - 0.09), (x, 0.1, L - 0.09)], 0.028, OCHRE, segments=12,
                bend=0.14, bend_steps=5, caps=False)
        mb.cylinder((x, 0.1, L / 2), (x, 1.02, L / 2), 0.028, OCHRE, segments=12, caps=False)
        mb.cylinder((x, 0.55, 0.09), (x, 0.55, L - 0.09), 0.02, OCHRE, segments=12, caps=False)
        for z in (0.09, L / 2, L - 0.09):
            mb.lathe([(0.04, 0.1), (0.04, 0.115), (0.033, 0.15), (0.03, 0.17), (0.026, 0.17)], OCHRE, segments=12, m=trs((x, 0, z)))
            for dz in (-0.055, 0.055):
                hexhead(mb, (x, 0.1, z + dz), (0, 1, 0), 0.01, 0.008, IRON)
        # outboard hinge: barrel on a floor bracket, pin cap
        mb.cylinder((s * 0.70, 0.02, 0.0), (s * 0.75, 0.02, 0.0), 0.035, IRON, segments=12)
        mb.box((s * 0.725, 0.0, -0.005), (0.05, 0.03, 0.09), IRON, bevel=0.004)          # floor bracket
        mb.box((s * 0.69, 0.02, 0.05), (0.068, 0.05, 0.1), IRON)                         # leaf welded to the web
        mb.cylinder((s * 0.75, 0.02, 0.0), (s * 0.756, 0.02, 0.0), 0.02, BRASS, segments=8)
    mb.cylinder((-xi, -0.12, L - 0.15), (xi, -0.12, L - 0.15), 0.04, RUB, segments=12)
    col = MB("SM_Kit_Gangway_COL")
    col.box((0, -0.01, L / 2), (Wd, 0.02, L), IRON)        # a thin deck on top of the walkway (it sat 9 cm in the floor)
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


def pipe_joint(mb, x, y, z, r, bolts, mat, half=0):
    """Bolted flange pair on a pipe along X at x. half = -1 / +1 builds only the flange on that side of x (a module
    end: the neighbouring module carries the other one)."""
    ro, t = r * 1.5, 0.022
    for s in ((-1, 1) if half == 0 else (half,)):
        disc(mb, (x + s * t / 2, y, z), (1, 0, 0), ro, r, t, mat, seg=16 if r > 0.07 else 12, ch=0.004)
        bolt_ring(mb, (x + s * t, y, z), (s, 0, 0), r * 1.33, bolts, 0.011, 0.01, IRON, a0=math.pi / bolts, top=1.0 if s < 0 else 0.8)


@asset
def SM_Kit_PipeBundle_4():
    """Wall pipe run along +X; the bracket backs sit on the wall at local z = +0.3 (the port wall, y = 3.4). Brackets
    stand at x = 0.6 / 2.0 / 3.4, clear of every wall-frame position, with a lower arm on the plating above the panels
    and an upper arm bolted to the header girder. Flanged joints at both module ends (half each) and mid-run, a gate
    valve on the green line."""
    mb = MB("SM_Kit_PipeBundle_4")
    wz = 0.30
    pipes = ((0.0, 0.01, 0.085, VERD, 16), (0.235, 0.015, 0.065, GREEN, 16), (0.415, 0.025, 0.045, RED, 12),
             (-0.13, 0.075, 0.022, BLACK, 8))
    for y, z, r, mat, seg in pipes:
        mb.cylinder((0, y, z), (W, y, z), r, mat, segments=seg, caps=False)
    pipe_joint(mb, 0.0, 0.0, 0.01, 0.085, 6, VERD, half=1)
    pipe_joint(mb, W, 0.0, 0.01, 0.085, 6, VERD, half=-1)
    pipe_joint(mb, 2.7, 0.0, 0.01, 0.085, 8, VERD)
    disc(mb, (1.3, 0.415, 0.025), (1, 0, 0), 0.058, 0.045, 0.07, RED, seg=12, ch=0.005)     # screwed coupling
    # gate valve on the green line, handwheel facing the hall
    vy, vz, vr = 0.235, 0.015, 0.065
    pipe_joint(mb, 2.9, vy, vz, vr, 4, GREEN)
    pipe_joint(mb, 3.2, vy, vz, vr, 4, GREEN)
    mb.lathe([(vr * 1.5, 2.911), (0.085, 2.95), (0.095, 3.0), (0.095, 3.1), (0.085, 3.15), (vr * 1.5, 3.189)], GREEN,
             segments=16, m=trs((0.0, vy, vz), (0, 0, -90)))
    mb.cylinder((3.05, vy, vz - 0.07), (3.05, vy, -0.095), 0.034, GREEN, segments=12)
    mb.cylinder((3.05, vy, -0.095), (3.05, vy, -0.118), 0.011, BRASS, segments=8)
    mb.torus((3.05, vy, -0.115), (0, 0, 1), 0.085, 0.009, RED, seg_major=16, seg_minor=5)
    hexhead(mb, (3.05, vy, -0.109), (0, 0, -1), 0.02, 0.012, RED, seg=8)
    for k in range(4):
        a = math.pi / 4 + k * math.pi / 2
        mb.tube([(3.05, vy, -0.115), (3.05 + 0.08 * math.cos(a), vy + 0.08 * math.sin(a), -0.115)], 0.006, RED,
                segments=5, caps=False)
    # brackets: strut post behind the pipes, ring clamps, two standoff arms (wall plate / header face)
    for bx in (0.6, 2.0, 3.4):
        mb.box((bx, 0.195, 0.115), (0.044, 0.69, 0.04), IRON, bevel=0.006)
        for ay, back in ((0.115, wz), (0.42, wz - 0.105)):
            mb.box((bx, ay, (0.135 + back) / 2), (0.04, 0.045, back - 0.135), IRON)
            mb.box((bx, ay, back - 0.006), (0.1, 0.09, 0.012), IRON)
            for sx in (-1, 1):
                hexhead(mb, (bx + sx * 0.032, ay, back - 0.012), (0, 0, -1), 0.009, 0.007, IRON)
        for y, z, r, mat, seg in pipes:
            disc(mb, (bx, y, z), (1, 0, 0), r + 0.008, r, 0.035, IRON, seg=8)
            mb.box((bx, y, (z + r + 0.095) / 2 + 0.002), (0.03, 0.03, max(0.008, 0.095 - z - r + 0.006)), IRON)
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
    """Wall-mounted caged bulkhead lamp; back plate on the wall (local z=0), lamp toward +Z.
    Cast wall plate with a terminal box and conduit entry, gooseneck arm, fitter, glass globe over the bulb and a wire
    guard (six bows, a belly ring and a finial)."""
    mb = MB("SM_Kit_Lamp_Cage")
    mb.box((0, 0, 0.0125), (0.18, 0.28, 0.025), IRON, bevel=0.008)
    for sx in (-1, 1):
        for sy in (-1, 1):
            hexhead(mb, (sx * 0.065, sy * 0.11, 0.025), (0, 0, 1), 0.01, 0.007, IRON)
    mb.box((0, 0.035, 0.05), (0.11, 0.12, 0.05), IRON, bevel=0.01)
    mb.cylinder((0, 0.09, 0.05), (0, 0.14, 0.05), 0.016, BLACK, segments=8)
    mb.tube([(0, 0.035, 0.07), (0, 0.035, 0.2), (0, -0.045, 0.2)], 0.018, BRASS, segments=10, bend=0.06, bend_steps=4)
    m = trs((0, -0.04, 0.2), (180, 0, 0))          # lamp axis: local +Y points down
    mb.lathe([(0.0, -0.004), (0.03, -0.004), (0.05, 0.012), (0.07, 0.035), (0.075, 0.05), (0.068, 0.058), (0.062, 0.058)],
             BRASS, segments=14, m=m)
    mb.lathe([(0.062, 0.058), (0.078, 0.08), (0.088, 0.12), (0.086, 0.165), (0.075, 0.205), (0.05, 0.235), (0.02, 0.248),
              (0.0, 0.25)], GLASS, segments=14, m=m)
    mb.lathe([(0.0, 0.075), (0.02, 0.08), (0.034, 0.11), (0.037, 0.14), (0.029, 0.17), (0.0, 0.185)], BULB, segments=10, m=m)
    bow = [(0.072, 0.045), (0.094, 0.085), (0.098, 0.13), (0.094, 0.18), (0.075, 0.225), (0.045, 0.258), (0.02, 0.272)]
    for k in range(6):
        a = 2 * math.pi * k / 6 + math.pi / 6
        mb.tube([m @ Vector((rr * math.cos(a), hh, rr * math.sin(a))) for rr, hh in bow], 0.0055, IRON, segments=4, caps=False)
    mb.torus((0, -0.04 - 0.13, 0.2), (0, 1, 0), 0.098, 0.0065, IRON, seg_major=20, seg_minor=4)
    mb.lathe([(0.0, 0.264), (0.026, 0.264), (0.03, 0.271), (0.024, 0.28), (0.012, 0.288), (0.0, 0.29)], IRON, segments=10, m=m)
    return [mb.build()]


@asset
def SM_Kit_Lamp_Dome():
    """Ceiling pendant: hangs from local origin downward (stem 1 m).
    Ceiling canopy, swivel ball, rigid conduit stem, cast fitter, enamel shade (green outside, cream reflector inside)
    with a rolled rim, socket and bulb."""
    mb = MB("SM_Kit_Lamp_Dome")
    mb.lathe([(0.0, -0.05), (0.04, -0.045), (0.075, -0.03), (0.085, -0.012), (0.085, 0.0)], BLACK, segments=16)
    mb.lathe([(0.0, -0.085), (0.016, -0.081), (0.022, -0.068), (0.016, -0.055), (0.0, -0.047)], BLACK, segments=8)
    mb.cylinder((0, -0.075, 0), (0, -0.975, 0), 0.013, BLACK, segments=8, caps=False)
    mb.lathe([(0.058, -1.055), (0.058, -1.045), (0.05, -1.03), (0.036, -1.02), (0.036, -0.99), (0.03, -0.975), (0.013, -0.97)],
             BLACK, segments=16)
    revolve(mb, [(0.355, -1.322), (0.346, -1.29), (0.318, -1.235), (0.27, -1.172), (0.2, -1.112), (0.12, -1.07),
                 (0.058, -1.05)], GREEN, 24)
    revolve(mb, [(0.0, -1.0585), (0.05, -1.058), (0.115, -1.077), (0.195, -1.119), (0.263, -1.178), (0.31, -1.24),
                 (0.338, -1.294), (0.347, -1.325)], CREAM, 24, down_uv=True)
    mb.torus((0, -1.326, 0), (0, 1, 0), 0.352, 0.008, GREEN, seg_major=24, seg_minor=5)
    mb.lathe([(0.0, -1.115), (0.028, -1.115), (0.03, -1.105), (0.03, -1.058)], BLACK, segments=12)
    mb.lathe([(0.0, -1.275), (0.03, -1.268), (0.05, -1.24), (0.055, -1.205), (0.046, -1.165), (0.026, -1.13), (0.02, -1.115),
              (0.0, -1.115)], BULB, segments=12)
    return [mb.build()]


@asset
def SM_Kit_Floodlight():
    """Gantry floodlight on a yoke; beam points toward -Y by default, rotate the prefab to aim.
    Deck plate with bolts, turntable, yoke on tilt pivots with lock knobs, finned housing, bolted bezel, lens with a wire
    guard and a cable loop to the mount."""
    mb = MB("SM_Kit_Floodlight")
    mb.box((0, 0.08, 0), (0.32, 0.04, 0.32), IRON, bevel=0.008)
    for sx in (-1, 1):
        for sz in (-1, 1):
            hexhead(mb, (sx * 0.12, 0.06, sz * 0.12), (0, -1, 0), 0.014, 0.01, IRON)
    mb.lathe([(0.0, 0.02), (0.1, 0.02), (0.11, 0.03), (0.11, 0.05), (0.09, 0.06)], IRON, segments=16)
    mb.box((0, 0.0, 0), (0.7, 0.04, 0.1), IRON, bevel=0.01)
    for sx in (-1, 1):
        mb.box((sx * 0.31, -0.14, 0), (0.036, 0.29, 0.09), IRON, bevel=0.008)
        mb.cylinder((sx * 0.205, -0.28, 0), (sx * 0.292, -0.28, 0), 0.035, IRON, segments=12)
        mb.cylinder((sx * 0.328, -0.28, 0), (sx * 0.35, -0.28, 0), 0.03, BRASS, segments=12)
    mb.lathe([(0.19, -0.47), (0.19, -0.476), (0.226, -0.476), (0.236, -0.468), (0.236, -0.44), (0.215, -0.432),
              (0.215, -0.2), (0.208, -0.165), (0.185, -0.13), (0.14, -0.105), (0.07, -0.095), (0.0, -0.093)], GREEN,
             segments=24, mats=[BRASS, BRASS, BRASS, BRASS, BRASS] + [GREEN] * 6)
    mb.lathe([(0.0, -0.47), (0.19, -0.47)], BULB, segments=24)
    for y in (-0.19, -0.213, -0.236, -0.326, -0.349, -0.372):     # cooling rings above and below the tilt pivots
        disc(mb, (0, y, 0), (0, 1, 0), 0.248, 0.212, 0.008, GREEN, seg=24)
    bolt_ring(mb, (0, -0.476, 0), (0, -1, 0), 0.212, 8, 0.008, 0.006, IRON)
    for ax in ((1, 0, 0), (0, 0, 1)):
        mb.box((0, -0.5, 0), (0.4 if ax[0] else 0.008, 0.008, 0.4 if ax[2] else 0.008), IRON)
        for s in (-1, 1):
            mb.box((s * 0.2 * ax[0], -0.488, s * 0.2 * ax[2]), (0.008, 0.024, 0.008), IRON)
    mb.cylinder((0, -0.499, 0), (0, -0.505, 0), 0.03, IRON, segments=10)
    mb.tube([(0.1, -0.096, 0.07), (0.17, -0.03, 0.11), (0.1, 0.03, 0.085), (0.05, 0.035, 0.04)], 0.012, RUB, segments=6,
            bend=0.04, bend_steps=3)
    mb.cylinder((0.1, -0.09, 0.07), (0.1, -0.11, 0.07), 0.02, BRASS, segments=8)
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


MARKER = "M_Emit_Marker"          # marker lamp lens (warm white, unswitched)
STROBE = "M_Emit_StrobeLens"      # strobe lens (clear; StationBeacon flashes it)


@asset
def SM_Kit_MarkerLamp():
    """Exterior marker lamp (pass D4, approach readability): bolted wall plate, short stem, a finned drum and a domed
    lens in a two-hoop wire guard. Pivot on the wall face; the lens looks along +Z (out of the wall)."""
    mb = MB("SM_Kit_MarkerLamp")
    mb.box((0, 0, 0.01), (0.15, 0.19, 0.02), BLACK, bevel=0.005)
    for sx in (-1, 1):
        for sy in (-1, 1):
            hexhead(mb, (sx * 0.05, sy * 0.07, 0.02), (0, 0, 1), 0.01, 0.008, IRON)
    m = trs((0, 0, 0.02), (90, 0, 0))                # lathe axis (local +Y) -> +Z
    mb.lathe([(0.0, 0.0), (0.028, 0.0), (0.028, 0.035), (0.075, 0.04), (0.08, 0.05), (0.08, 0.085), (0.072, 0.09)],
             GREEN, segments=16, m=m)
    for z in (0.065, 0.078):                        # cooling fins
        disc(mb, (0, 0, 0.02 + z), (0, 0, 1), 0.088, 0.08, 0.006, GREEN, seg=16)
    mb.lathe([(0.072, 0.09), (0.07, 0.11), (0.055, 0.135), (0.03, 0.15), (0.0, 0.155)], MARKER, segments=16, m=m)
    for k in range(2):                              # wire guard hoops over the lens
        a = k * math.pi / 2
        c, s = math.cos(a), math.sin(a)
        pts = [(0.078 * c, 0.078 * s, 0.11), (0.06 * c, 0.06 * s, 0.17), (0.0, 0.0, 0.185),
               (-0.06 * c, -0.06 * s, 0.17), (-0.078 * c, -0.078 * s, 0.11)]
        mb.tube(pts, 0.005, IRON, segments=4, bend=0.03, bend_steps=2, caps=False)
    return [mb.build()]


@asset
def SM_Kit_StrobeBeacon():
    """Roof homing strobe (pass D4): a taller clear-lens beacon on a bolted riser; StationBeacon flashes the lens.
    Pivot at the base, lens up (+Y)."""
    mb = MB("SM_Kit_StrobeBeacon")
    mb.cylinder((0, 0, 0), (0, 0.04, 0), 0.16, IRON, segments=16)
    bolt_ring(mb, (0, 0.04, 0), (0, 1, 0), 0.13, 6, 0.012, 0.01, IRON)
    mb.cylinder((0, 0.04, 0), (0, 0.22, 0), 0.05, BLACK, segments=12, caps=False)
    mb.lathe([(0.0, 0.22), (0.11, 0.22), (0.115, 0.26), (0.11, 0.27)], GREEN, segments=16)
    mb.lathe([(0.11, 0.27), (0.1, 0.4), (0.08, 0.46), (0.045, 0.49), (0.0, 0.5)], STROBE, segments=16)
    for k in range(4):
        a = k * math.pi / 2 + math.pi / 4
        c, s = math.cos(a), math.sin(a)
        mb.tube([(0.118 * c, 0.27, 0.118 * s), (0.112 * c, 0.42, 0.112 * s), (0, 0.53, 0)], 0.008, IRON, segments=4,
                caps=False)
    mb.cylinder((0, 0.52, 0), (0, 0.56, 0), 0.02, IRON, segments=8)
    return [mb.build()]


# ----------------------------------------------------------------------------------------------------------------------
# exterior
# ----------------------------------------------------------------------------------------------------------------------

@asset
def SM_Kit_ExteriorLeg():
    """Support leg from the station underside (y=0) down 24 m to a footing.
    Gusseted head plate bolted to the deck, three 8 m tube sections joined by bolted flanges, a brace collar at -6 m
    with four lugs, diagonal braces ending in short piles, strap-mounted sacrificial anodes and a gusseted mud mat."""
    mb = MB("SM_Kit_ExteriorLeg")
    R, seg = 0.7, 24
    m0 = trs((0, 0, 0))
    mb.cylinder((0, -0.06, 0), (0, -24.0 + 0.4, 0), R, IRON, segments=seg, caps=False)
    # head plate and gussets
    mb.lathe([(R, -0.06), (1.02, -0.06), (1.05, -0.04), (1.05, 0.0)], BLACK, segments=seg, m=m0)
    for k in range(8):
        a = 2 * math.pi * k / 8 + math.pi / 8
        g = [(R, -0.06), (1.0, -0.06), (1.0, -0.12), (R + 0.02, -0.75), (R, -0.75)]
        mb.prism(g, 0.04, IRON, m=trs((0, 0, 0), (0, -math.degrees(a), 0)) @ trs((0, 0, -0.02)))
    bolt_ring(mb, (0, -0.06, 0), (0, -1, 0), 0.94, 16, 0.024, 0.02, IRON, a0=math.pi / 16)
    # bolted flange joints
    for yj in (-8.0, -16.0):
        for s in (-1, 1):
            disc(mb, (0, yj + s * 0.03, 0), (0, 1, 0), 0.88, R, 0.06, IRON, seg=seg, ch=0.012)
        bolt_ring(mb, (0, yj + 0.06, 0), (0, 1, 0), 0.8, 16, 0.026, 0.024, IRON, a0=math.pi / 16)
        bolt_ring(mb, (0, yj - 0.06, 0), (0, -1, 0), 0.8, 16, 0.026, 0.03, IRON, a0=math.pi / 16, top=0.8)
    # brace collar with four lugs; diagonal braces to short piles
    mb.lathe([(R, -6.4), (0.78, -6.38), (0.79, -6.36), (0.79, -5.84), (0.78, -5.82), (R, -5.8)], IRON, segments=seg, m=m0)
    for k in range(4):
        a = k * math.pi / 2 + math.pi / 4
        c, s_ = math.cos(a), math.sin(a)
        mb.box((0.0, -6.1, 0.0), (0.06, 0.5, 0.36), IRON, bevel=0.01, m=trs((0.95 * c, 0, 0.95 * s_), (0, -math.degrees(a), 0)) @ trs((0, 0, 0), (0, 90, 0)))
        mb.cylinder((0.98 * c - 0.06 * s_, -6.15, 0.98 * s_ + 0.06 * c), (0.98 * c + 0.06 * s_, -6.15, 0.98 * s_ - 0.06 * c), 0.05, BRASS, segments=10)
        top = Vector((1.0 * c, -6.2, 1.0 * s_))
        foot = Vector((5.5 * c, -23.35, 5.5 * s_))
        d = (foot - top).normalized()
        mb.cylinder(top, foot, 0.14, IRON, segments=12, caps=False)
        for p, q in ((top, top + d * 0.45), (foot - d * 0.45, foot)):
            mb.cylinder(p, q, 0.17, IRON, segments=12)
        mb.cylinder((5.5 * c, -23.2, 5.5 * s_), (5.5 * c, -24.0, 5.5 * s_), 0.17, IRON, segments=12)
    # sacrificial anodes on welded standoff straps
    for y, a0 in ((-3.6, 0.0), (-11.6, math.pi / 2), (-19.6, math.pi / 4)):
        for a in (a0, a0 + math.pi):
            c, s_ = math.cos(a), math.sin(a)
            mm = trs((0, 0, 0), (0, -math.degrees(a), 0))
            mb.box((0.92, y, 0.0), (0.16, 0.9, 0.17), CREAM, bevel=0.025, m=mm)
            for dy in (-0.36, 0.36):
                mb.box((0.82, y + dy, 0.0), (0.25, 0.05, 0.05), IRON, m=mm)
    # mud mat with gussets and anchor bolts
    mb.lathe([(0.0, -24.0), (2.0, -24.0), (2.0, -23.66), (1.97, -23.6), (R, -23.6)], IRON, segments=32, m=m0)
    for k in range(8):
        a = 2 * math.pi * k / 8
        g = [(R, -23.6), (1.85, -23.6), (1.85, -23.5), (R + 0.03, -22.4), (R, -22.4)]
        mb.prism(g, 0.05, IRON, m=trs((0, 0, 0), (0, -math.degrees(a), 0)) @ trs((0, 0, -0.025)))
    bolt_ring(mb, (0, -23.6, 0), (0, 1, 0), 1.55, 8, 0.04, 0.035, IRON, a0=math.pi / 8)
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

# Pieces instanced many times get a second LOD (pass E4: the rebuilt kit tripled the hangar's triangles): the same mesh
# without its small loose parts (rivets, bolts, nuts, clips under 7 cm), so the silhouette and every panel stay put.
# Unity makes the LODGroup from the _LOD0/_LOD1 names; SceneBuilder sets the switch point.
KIT_LODS = {"SM_Kit_Wall_4x4", "SM_Kit_WallPorthole_4x4", "SM_Kit_WallDoor_4x4", "SM_Kit_Ceiling_4x4", "SM_Kit_Pillar",
            "SM_Kit_Beam_4", "SM_Kit_PipeBundle_4", "SM_Kit_Lamp_Cage", "SM_Kit_Lamp_Dome", "SM_Kit_ExteriorLeg",
            "SM_Kit_FloorGrate_4x4", "SM_Kit_PoolEdge_4", "SM_Kit_PoolEdge_4_GapStart", "SM_Kit_PoolEdge_4_GapEnd",
            "SM_Kit_Floodlight", "SM_Kit_MarkerLamp"}
SMALL_PART = 0.07


def strip_small_parts(obj, min_size):
    """Delete every connected piece of obj's mesh whose bounding box diagonal is under min_size (metres)."""
    import bmesh
    me = obj.data
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.verts.ensure_lookup_table()
    seen = set()
    doomed = []
    for v in bm.verts:
        if v.index in seen:
            continue
        stack, comp = [v], []
        seen.add(v.index)
        while stack:
            cur = stack.pop()
            comp.append(cur)
            for e in cur.link_edges:
                o = e.other_vert(cur)
                if o.index not in seen:
                    seen.add(o.index)
                    stack.append(o)
        xs = [c.co.x for c in comp]
        ys = [c.co.y for c in comp]
        zs = [c.co.z for c in comp]
        diag = ((max(xs) - min(xs)) ** 2 + (max(ys) - min(ys)) ** 2 + (max(zs) - min(zs)) ** 2) ** 0.5
        if diag < min_size:
            doomed.extend(comp)
    bmesh.ops.delete(bm, geom=doomed, context="VERTS")
    bm.to_mesh(me)
    bm.free()
    me.update()


def with_lods(name, objs):
    """objs from an asset builder -> [name_LOD0, name_LOD1, colliders...] (one render object per asset)."""
    import bpy
    render = [o for o in objs if not o.name.endswith("_COL")]
    if name not in KIT_LODS or len(render) != 1:
        return objs
    lod0 = render[0]
    lod1 = lod0.copy()
    lod1.data = lod0.data.copy()
    bpy.context.scene.collection.objects.link(lod1)
    lod0.name = name + "_LOD0"
    lod1.name = name + "_LOD1"
    strip_small_parts(lod1, SMALL_PART)
    # Then halve what is left (seen past about 17 m in a dim hall): decimate before the weighted normals.
    for mod in list(lod1.modifiers):
        lod1.modifiers.remove(mod)
    dec = lod1.modifiers.new("Decimate", "DECIMATE")
    dec.ratio = 0.5
    dec.use_collapse_triangulate = True
    wn = lod1.modifiers.new("WeightedNormal", "WEIGHTED_NORMAL")
    wn.keep_sharp = True
    wn.weight = 50
    return [lod0, lod1] + [o for o in objs if o.name.endswith("_COL")]


def main():
    blib.reset_scene()
    wanted = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    report = []
    x_cursor = 0.0
    preview_objs = []
    for name, fn in BUILT.items():
        if wanted and name not in wanted:
            continue
        objs = with_lods(name, fn())
        render_objs = [o for o in objs if not o.name.endswith("_COL") and not o.name.endswith("_LOD1")]
        tris = blib.tri_count(render_objs)
        lod1 = [o for o in objs if o.name.endswith("_LOD1")]
        if lod1:
            print(f"LOD {name} LOD0={tris} LOD1={blib.tri_count(lod1)}")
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
