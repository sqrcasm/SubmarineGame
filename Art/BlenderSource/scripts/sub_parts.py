"""Shape helpers for the submarine's exterior (playtest pass D2, StyleGuide.md "Hadal Industrial"): lofted airfoil
planes, a faired sail, a skewed propeller, caged lamps, deck rails and a stowed salvage manipulator. Everything is built
in Unity space through blib.MB, like the rest of build_submarine.py.
"""
import math

from mathutils import Vector

import blib


def naca_half(x, t):
    """Half thickness of a symmetric NACA 00xx section at chord fraction x (thickness t as a fraction of chord)."""
    x = min(max(x, 0.0), 1.0)
    return 5.0 * t * (0.2969 * math.sqrt(x) - 0.1260 * x - 0.3516 * x * x + 0.2843 * x ** 3 - 0.1036 * x ** 4)


def _chord_samples(n):
    # Cosine spacing: dense at the leading edge, where the curvature is.
    return [0.5 * (1.0 - math.cos(math.pi * i / n)) for i in range(n + 1)]


def foil_section(le, te, side, t, n):
    """Closed loop of points around a symmetric airfoil from le to te (3D), thickness along the unit vector side."""
    le, te, side = Vector(le), Vector(te), Vector(side).normalized()
    chord = (te - le).length
    xs = _chord_samples(n)
    upper = [le.lerp(te, x) + side * naca_half(x, t) * chord for x in xs]
    lower = [le.lerp(te, x) - side * naca_half(x, t) * chord for x in reversed(xs[1:-1])]
    return upper + lower


def loft(mb, rings, mat, m=blib.IDENTITY, cap_first=False, cap_last=True, inward=False):
    """Quads between consecutive closed rings (same point count), with optional flat caps. inward=True faces the
    surface toward the rings' axis (a well, a duct's inside) and the caps the other way."""
    rings = [[m @ Vector(p) for p in r] for r in rings]
    n = len(rings[0])
    for a, b in zip(rings, rings[1:]):
        for i in range(n):
            j = (i + 1) % n
            quad = [a[i], a[j], b[j], b[i]]
            nrm = (quad[1] - quad[0]).cross(quad[3] - quad[0])
            if nrm.length < 1e-9:
                continue
            centre = sum(a, Vector()) / n
            out = ((quad[0] + quad[1] + quad[2] + quad[3]) / 4.0) - centre
            if (nrm.dot(out) < 0) != inward:
                nrm = -nrm
            mb.poly([tuple(p) for p in quad], mat, normal_u=tuple(nrm.normalized()))
    for ring, flag, other in ((rings[0], cap_first, rings[1]), (rings[-1], cap_last, rings[-2])):
        if not flag:
            continue
        c = sum(ring, Vector()) / n
        away = c - sum(other, Vector()) / n
        for i in range(n):
            j = (i + 1) % n
            tri = [ring[i], ring[j], c]
            nrm = (tri[1] - tri[0]).cross(tri[2] - tri[0])
            if nrm.length < 1e-9:
                continue
            if (nrm.dot(away) < 0) != inward:
                nrm = -nrm
            mb.poly([tuple(p) for p in tri], mat, normal_u=tuple(nrm.normalized()))


def foil(mb, root_le, root_te, tip_le, tip_te, side, mat, t_root=0.12, t_tip=0.1, n=8, tip_round=0.0, m=blib.IDENTITY):
    """A tapered plane, fin or rudder: NACA sections lofted from root to tip, the tip closed (rounded if tip_round > 0)."""
    rings = [foil_section(root_le, root_te, side, t_root, n), foil_section(tip_le, tip_te, side, t_tip, n)]
    if tip_round > 0.0:
        # Two shrinking sections past the tip: a rounded tip cap instead of a sawn-off plate.
        span = (Vector(tip_le) + Vector(tip_te)) / 2 - (Vector(root_le) + Vector(root_te)) / 2
        out = span.normalized() * tip_round
        for k, (shrink, push) in enumerate(((0.55, 0.7), (0.2, 1.0))):
            le = Vector(tip_le) + out * push + (Vector(tip_te) - Vector(tip_le)) * 0.12 * (k + 1)
            te = Vector(tip_te) + out * push - (Vector(tip_te) - Vector(tip_le)) * 0.05 * (k + 1)
            rings.append(foil_section(le, te, side, t_tip * shrink, n))
    loft(mb, rings, mat, m=m, cap_first=False, cap_last=True)


def offset_outline(pts, d):
    """Inward offset of a convex closed 2D outline (x, z) by d (mitred, clamped)."""
    n = len(pts)
    out = []
    area = sum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n))
    sgn = 1.0 if area > 0 else -1.0
    for i in range(n):
        p0, p1, p2 = Vector((*pts[i - 1], 0)), Vector((*pts[i], 0)), Vector((*pts[(i + 1) % n], 0))
        e0 = (p1 - p0).normalized()
        e1 = (p2 - p1).normalized()
        n0 = Vector((-e0.y, e0.x, 0)) * sgn
        n1 = Vector((-e1.y, e1.x, 0)) * sgn
        bis = (n0 + n1)
        if bis.length < 1e-6:
            bis = n0
        bis.normalize()
        k = d / max(0.35, bis.dot(n0))
        q = p1 + bis * k
        out.append((q.x, q.y))
    return out


def faired_tower(mb, outline, base_y, top_y, mat, taper=0.9, fillet=0.09, levels=6, well=None, coaming_mat=None):
    """A sail: the plan outline (x, z) lofted from base_y to top_y, narrowing to `taper` at the top (scaled about the
    outline's centre), a rounded top edge, then a flat deck with an open bridge well (a smaller outline sunk 0.55 m)."""
    cx = sum(p[0] for p in outline) / len(outline)
    cz = sum(p[1] for p in outline) / len(outline)

    def scaled(s):
        return [(cx + (x - cx) * s, cz + (z - cz) * s) for x, z in outline]

    rings = []
    for i in range(levels + 1):
        f = i / levels
        y = base_y + (top_y - fillet - base_y) * f
        s = 1.0 + (taper - 1.0) * f
        rings.append([(x, y, z) for x, z in scaled(s)])
    top = scaled(taper)
    for k in range(1, 4):
        a = math.pi / 2 * k / 3
        inset = fillet * (1.0 - math.cos(a))
        y = top_y - fillet + fillet * math.sin(a)
        rings.append([(x, y, z) for x, z in offset_outline(top, inset)])
    loft(mb, rings, mat, cap_first=False, cap_last=well is None)
    if well is None:
        return
    # Deck between the rounded edge and the well, then the well's walls and floor.
    deck = rings[-1]
    inner = [(x, top_y, z) for x, z in offset_outline(top, well)]
    n = len(deck)
    for i in range(n):
        j = (i + 1) % n
        mb.poly([deck[i], deck[j], inner[j], inner[i]], mat, normal_u=(0, 1, 0))
    floor = [(x, top_y - 0.55, z) for x, y, z in inner]
    loft(mb, [floor, inner], coaming_mat or mat, cap_first=True, cap_last=False, inward=True)


def ring_path(center, axis_u, axis_v, r, n=16):
    c = Vector(center)
    return [tuple(c + Vector(axis_u) * r * math.cos(2 * math.pi * i / n) + Vector(axis_v) * r * math.sin(2 * math.pi * i / n)) for i in range(n)]


def caged_lamp(mb, front, back, radius, housing_mat, lens_mat, cage_mat, segs=16, cage=True):
    """A lamp can from back to front with a bezel, lens and a four-bar cage."""
    f, b = Vector(front), Vector(back)
    ax = (f - b).normalized()
    mb.cylinder(tuple(b), tuple(f), radius, housing_mat, segments=segs)
    mb.ring(tuple(f), tuple(ax), radius * 1.12, radius * 0.82, 0.06, housing_mat, segments=segs)
    mb.cylinder(tuple(f - ax * 0.03), tuple(f - ax * 0.01), radius * 0.84, lens_mat, segments=segs)
    # cooling fins on the can
    for k in range(3):
        p = b + (f - b) * (0.2 + 0.25 * k)
        mb.ring(tuple(p), tuple(ax), radius * 1.08, radius * 0.98, 0.025, housing_mat, segments=segs)
    if not cage:
        return
    up = Vector((0, 1, 0)) if abs(ax.y) < 0.9 else Vector((1, 0, 0))
    u = ax.cross(up).normalized()
    v = ax.cross(u).normalized()
    tip = f + ax * radius * 0.9
    for k in range(4):
        a = math.pi / 4 + math.pi / 2 * k
        d = u * math.cos(a) + v * math.sin(a)
        p0 = f + d * radius * 1.05
        p1 = tip + d * radius * 0.35
        mb.tube([tuple(p0 - ax * 0.05), tuple(p0 + ax * radius * 0.45), tuple(p1)], 0.012, cage_mat, segments=5, bend=0.2)
    mb.torus(tuple(tip), tuple(ax), radius * 0.36, 0.012, cage_mat, seg_major=12, seg_minor=4)


def rail_run(mb, pts, height, mat, post_every=1.2, radius=0.02):
    """Stanchions along a deck line and two rails through their tops."""
    P = [Vector(p) for p in pts]
    total = sum((P[i + 1] - P[i]).length for i in range(len(P) - 1))
    count = max(2, int(total / post_every) + 1)
    posts = []
    for k in range(count):
        target = total * k / (count - 1)
        acc = 0.0
        for i in range(len(P) - 1):
            seg = (P[i + 1] - P[i]).length
            if acc + seg >= target - 1e-6:
                q = P[i].lerp(P[i + 1], (target - acc) / max(seg, 1e-6))
                break
            acc += seg
        posts.append(q)
    for q in posts:
        mb.cylinder(tuple(q), tuple(q + Vector((0, height, 0))), radius, mat, segments=6)
        mb.cylinder(tuple(q - Vector((0, 0.01, 0))), tuple(q + Vector((0, 0.02, 0))), radius * 2.4, mat, segments=6)
    for h in (height, height * 0.5):
        mb.tube([tuple(q + Vector((0, h, 0))) for q in posts], radius * 0.8, mat, segments=6, caps=True)


def manipulator(mb, base, mat_arm, mat_joint, mat_hose, mat_claw):
    """A stowed three-joint salvage arm: shoulder turret, upper arm folded back along the keel, forearm folded forward,
    wrist and a three-finger claw. Base is the turret's mounting point (under the bow)."""
    b = Vector(base)
    mb.cylinder(tuple(b), tuple(b + Vector((0, -0.18, 0))), 0.2, mat_joint, segments=14)
    shoulder = b + Vector((0, -0.3, 0))
    mb.cylinder(tuple(shoulder + Vector((-0.16, 0, 0))), tuple(shoulder + Vector((0.16, 0, 0))), 0.14, mat_joint, segments=12)
    elbow = shoulder + Vector((0, -0.28, -0.9))
    wrist = elbow + Vector((0, -0.12, 0.8))
    mb.tube([tuple(shoulder), tuple(elbow)], 0.085, mat_arm, segments=10)
    mb.cylinder(tuple(elbow + Vector((-0.12, 0, 0))), tuple(elbow + Vector((0.12, 0, 0))), 0.11, mat_joint, segments=12)
    mb.tube([tuple(elbow), tuple(wrist)], 0.07, mat_arm, segments=10)
    mb.cylinder(tuple(wrist), tuple(wrist + Vector((0, 0, 0.16))), 0.09, mat_joint, segments=12)
    palm = wrist + Vector((0, 0, 0.16))
    for k in range(3):
        a = math.radians(90 + 120 * k)
        d = Vector((math.cos(a), math.sin(a), 0))
        k1 = palm + d * 0.07 + Vector((0, 0, 0.12))
        k2 = palm + d * 0.03 + Vector((0, 0, 0.26))
        mb.tube([tuple(palm + d * 0.05), tuple(k1), tuple(k2)], 0.022, mat_claw, segments=6, bend=0.3)
    # hydraulic hoses along the arm
    for off in (0.07, -0.07):
        o = Vector((off, 0.06, 0))
        mb.tube([tuple(shoulder + o), tuple(elbow + o + Vector((0, 0.03, 0))), tuple(wrist + o)], 0.016, mat_hose, segments=5, bend=0.25)


def basket(mb, center, size, frame_mat, mesh_mat):
    """A sample basket: tube frame with mesh sides and floor."""
    c, s = Vector(center), Vector(size) / 2
    corners = [c + Vector((x * s.x, y * s.y, z * s.z)) for x in (-1, 1) for y in (-1, 1) for z in (-1, 1)]
    edges = [(0, 1), (2, 3), (4, 5), (6, 7), (0, 2), (1, 3), (4, 6), (5, 7), (0, 4), (1, 5), (2, 6), (3, 7)]
    for i, j in edges:
        mb.tube([tuple(corners[i]), tuple(corners[j])], 0.018, frame_mat, segments=6)
    lo = c.y - s.y
    mb.poly([(c.x - s.x, lo + 0.01, c.z - s.z), (c.x + s.x, lo + 0.01, c.z - s.z), (c.x + s.x, lo + 0.01, c.z + s.z), (c.x - s.x, lo + 0.01, c.z + s.z)], mesh_mat, normal_u=(0, 1, 0))
    for sx in (-1, 1):
        x = c.x + sx * s.x
        mb.poly([(x, c.y - s.y, c.z - s.z), (x, c.y - s.y, c.z + s.z), (x, c.y + s.y, c.z + s.z), (x, c.y + s.y, c.z - s.z)], mesh_mat, normal_u=(sx, 0, 0))
    for sz in (-1, 1):
        z = c.z + sz * s.z
        mb.poly([(c.x - s.x, c.y - s.y, z), (c.x + s.x, c.y - s.y, z), (c.x + s.x, c.y + s.y, z), (c.x - s.x, c.y + s.y, z)], mesh_mat, normal_u=(0, 0, sz))
