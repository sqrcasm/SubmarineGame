"""Shape helpers for the submarine (playtest pass D2, StyleGuide.md "Hadal Industrial"): lofted airfoil planes, a faired
sail, a skewed propeller, caged lamps, deck rails and a stowed salvage manipulator; and (pass E) the interior fittings:
bolts, pipe flanges, clamps, valves, handwheels, boxes, bottles and placards. Everything is built in Unity space through
blib.MB, like the rest of build_submarine.py, with the materials passed in.
"""
import math

from mathutils import Matrix, Vector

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


# ----------------------------------------------------------------------------------------------------------------------
# Interior fittings (pass E). Small parts are low-poly (5-12 sides) and sink a few millimetres into whatever carries
# them, so nothing floats and nothing z-fights.
# ----------------------------------------------------------------------------------------------------------------------

def axes(axis):
    """Unit axis plus two unit vectors perpendicular to it (the same ring orientation MB.cylinder uses)."""
    a = Vector(axis).normalized()
    u = blib._perp(a)
    v = a.cross(u).normalized()
    return a, u, v


def frame_matrix(origin, x_axis, y_axis):
    """Placement matrix: origin, local X along x_axis, local Y along y_axis (made orthogonal), local Z = X x Y."""
    x = Vector(x_axis).normalized()
    y = Vector(y_axis)
    y = (y - x * y.dot(x)).normalized()
    z = x.cross(y)
    o = Vector(origin)
    return Matrix(((x.x, y.x, z.x, o.x), (x.y, y.y, z.y, o.y), (x.z, y.z, z.z, o.z), (0.0, 0.0, 0.0, 1.0)))


def stud(mb, p, axis, r, length, mat, segments=6, sink=0.004):
    """Bolt head, nut or rivet: a short prism from `sink` below p to `length` above it, open at the buried end."""
    a, u, v = axes(axis)
    p = Vector(p)
    top = p + a * length
    mb.cylinder(tuple(p - a * sink), tuple(top), r, mat, segments=segments, caps=False)
    mb.poly([tuple(top + (u * math.cos(2 * math.pi * i / segments) + v * math.sin(2 * math.pi * i / segments)) * r)
             for i in range(segments)], mat, normal_u=tuple(a))


def bolt_ring(mb, center, axis, radius, n, r, length, mat, phase=0.0, segments=6):
    a, u, v = axes(axis)
    c = Vector(center)
    for k in range(n):
        ang = phase + 2 * math.pi * k / n
        stud(mb, tuple(c + (u * math.cos(ang) + v * math.sin(ang)) * radius), tuple(a), r, length, mat, segments)


def flange_pair(mb, center, axis, pipe_r, mat, bolt_mat, gasket_mat=None, n_bolts=6, segs=10):
    """Bolted pipe joint: two flanges face to face with a gasket line, weld necks, and through-bolts with nuts."""
    a, u, v = axes(axis)
    c = Vector(center)
    fr = pipe_r * 1.6 + 0.024
    t = 0.014 + pipe_r * 0.12
    g = 0.005
    for s in (-1, 1):
        f0 = c + a * (s * g / 2)
        f1 = c + a * (s * (g / 2 + t))
        mb.cylinder(tuple(f0), tuple(f1), fr, mat, segments=segs)
        mb.cylinder(tuple(f1), tuple(f1 + a * (s * (0.02 + pipe_r * 0.3))), pipe_r * 1.22, mat, segments=segs,
                    radius1=pipe_r * 0.98, caps=False)
    if gasket_mat:
        mb.cylinder(tuple(c - a * g / 2), tuple(c + a * g / 2), fr - 0.005, gasket_mat, segments=segs, caps=False)
    bc = (fr + pipe_r * 1.25) / 2
    br = max(0.0065, min(0.012, (fr - pipe_r * 1.25) * 0.3))
    half = g / 2 + t + 0.011
    for k in range(n_bolts):
        ang = math.pi / n_bolts + 2 * math.pi * k / n_bolts
        p = c + (u * math.cos(ang) + v * math.sin(ang)) * bc
        mb.cylinder(tuple(p - a * half), tuple(p + a * half), br, bolt_mat, segments=6)


def coupling(mb, center, axis, pipe_r, mat, length=0.07):
    """Screwed union on a small line: a hex nut between two collars."""
    a, _, _ = axes(axis)
    c = Vector(center)
    mb.cylinder(tuple(c - a * (length * 0.3)), tuple(c + a * (length * 0.3)), pipe_r * 1.5 + 0.006, mat, segments=6)
    for s in (-1, 1):
        mb.cylinder(tuple(c + a * (s * length * 0.25)), tuple(c + a * (s * length / 2)), pipe_r * 1.25 + 0.003, mat,
                    segments=8, radius1=pipe_r * 1.12, caps=False)


def band_clamp(mb, center, axis, pipe_r, support, mat, width=0.035, segs=8):
    """Pipe clamp: a band round the pipe with lugs, and a flat-bar hanger to `support` (a point on the surface that
    carries it: a frame flange, the hull, a bulkhead) ending in a foot plate half sunk into that surface."""
    a, _, _ = axes(axis)
    c = Vector(center)
    d = Vector(support) - c
    d = d - a * d.dot(a)
    reach = d.length
    d.normalize()
    mb.ring(tuple(c), tuple(a), pipe_r + 0.007, pipe_r - 0.002, width, mat, segments=segs)
    m = frame_matrix(c, a.cross(d), d)
    y0 = pipe_r + 0.004
    mb.box((0, y0 + 0.006, 0), (0.05, 0.014, width * 0.9), mat, m=m)
    if reach - y0 > 0.01:
        mb.box((0, (y0 + reach) / 2, 0), (0.024, reach - y0, width * 0.8), mat, m=m)
        mb.box((0, reach - 0.002, 0), (0.06, 0.009, width * 1.15), mat, m=m)


def handwheel(mb, center, axis, radius, rim_mat, hub_mat, spokes=4, seg=14):
    a, u, v = axes(axis)
    c = Vector(center)
    rr = max(0.007, radius * 0.1)
    mb.torus(tuple(c), tuple(a), radius, rr, rim_mat, seg_major=seg, seg_minor=5)
    for k in range(spokes):
        ang = math.pi / spokes + 2 * math.pi * k / spokes
        d = u * math.cos(ang) + v * math.sin(ang)
        mb.cylinder(tuple(c + d * radius * 0.12), tuple(c + d * (radius - rr * 0.4)), rr * 0.6, rim_mat, segments=5, caps=False)
    mb.cylinder(tuple(c - a * rr * 1.4), tuple(c + a * rr * 1.4), max(0.012, radius * 0.17), hub_mat, segments=8)


def gate_valve(mb, center, axis, pipe_r, stem_dir, body_mat, wheel_mat, stem_mat, wheel_r=None, segs=10):
    """Inline gate valve: flanged body on the pipe, bonnet and rising stem along stem_dir, handwheel on top."""
    a, _, _ = axes(axis)
    s = Vector(stem_dir)
    s = (s - a * s.dot(a)).normalized()
    c = Vector(center)
    br = pipe_r * 1.45 + 0.012
    half = pipe_r * 1.1 + 0.025
    mb.cylinder(tuple(c - a * half), tuple(c + a * half), br, body_mat, segments=segs)
    for k in (-1, 1):
        e = c + a * (k * half)
        mb.cylinder(tuple(e - a * (k * 0.014)), tuple(e + a * (k * 0.006)), br + 0.02, body_mat, segments=segs)
    h = br + pipe_r * 1.1 + 0.03
    mb.cylinder(tuple(c + s * (br * 0.5)), tuple(c + s * h), br * 0.55, body_mat, segments=segs, radius1=br * 0.8)
    mb.cylinder(tuple(c + s * h), tuple(c + s * (h + 0.014)), br * 0.85, body_mat, segments=segs)
    wr = wheel_r or max(0.06, pipe_r * 1.9)
    top = c + s * (h + 0.075)
    mb.cylinder(tuple(c + s * h), tuple(top + s * 0.014), 0.008, stem_mat, segments=6)
    handwheel(mb, tuple(top), tuple(s), wr, wheel_mat, stem_mat)


def junction_box(mb, m, w, h, d, body_mat, lid_mat, bolt_mat):
    """Box whose back is local z = 0 (the surface it is fixed to, sunk 4 mm), lid on the front with corner screws."""
    mb.box((0, 0, d / 2 - 0.004), (w, h, d + 0.008), body_mat, m=m)
    mb.box((0, 0, d + 0.003), (w + 0.01, h + 0.01, 0.008), lid_mat, m=m, bevel=0.002)
    n = (m.to_3x3() @ Vector((0, 0, 1))).normalized()
    for sx in (-1, 1):
        for sy in (-1, 1):
            stud(mb, tuple(m @ Vector((sx * (w / 2 - 0.012), sy * (h / 2 - 0.012), d + 0.007))), tuple(n), 0.0055, 0.004,
                 bolt_mat)


def placard(mb, m, w, h, plate_mat, ink_mat, rng, lines=3, screw_mat=None, label=None):
    """Enamel plate (back on local z = 0). With a label (a build_placards.PLACARDS key) the face carries that plate's
    lettered cell of the placard atlas; without one the lettering is suggested by bars. Text runs from local +X (a
    viewer in front sees +X on their left)."""
    margin = min(0.012, w * 0.1)
    if label is not None:
        import build_placards
        pw, ph = build_placards.PLACARDS[label][:2]
        assert abs(pw - w) < 1e-6 and abs(ph - h) < 1e-6, (label, w, h)
        u0, v0, u1, v1 = build_placards.uv_rect(label)
        mb.box((0, 0, 0.0025), (w, h, 0.005), plate_mat, m=m, faces=("+x", "-x", "+y", "-y", "-z"))
        mb.poly([(w / 2, -h / 2, 0.005), (w / 2, h / 2, 0.005), (-w / 2, h / 2, 0.005), (-w / 2, -h / 2, 0.005)],
                build_placards.MATERIAL, normal_u=(0, 0, 1), m=m, uvs=[(u0, v0), (u0, v1), (u1, v1), (u1, v0)])
    else:
        mb.box((0, 0, 0.0025), (w, h, 0.005), plate_mat, m=m)
    lh = h * 0.62 / max(1, lines)
    for i in range(lines):
        y = h / 2 - h * 0.2 - (i + 0.5) * lh
        # The bar widths draw from rng either way, so a label leaves every later random choice in the build unchanged.
        lw = (w - 2 * margin) * (0.95 if i == 0 else rng.uniform(0.45, 0.85))
        if label is not None:
            continue
        x0 = w / 2 - margin
        mb.poly([(x0, y - lh * 0.28, 0.0065), (x0 - lw, y - lh * 0.28, 0.0065), (x0 - lw, y + lh * 0.28, 0.0065),
                 (x0, y + lh * 0.28, 0.0065)], ink_mat, normal_u=(0, 0, 1), m=m)
    if screw_mat:
        n = (m.to_3x3() @ Vector((0, 0, 1))).normalized()
        for sx in (-1, 1):
            stud(mb, tuple(m @ Vector((sx * (w / 2 - margin * 0.6), h / 2 - h * 0.12, 0.005))), tuple(n), 0.004, 0.002, screw_mat)


def bottle(mb, base, up, radius, height, body_mat, shoulder_mat, valve_mat, handle_mat, segs=12):
    """Gas bottle standing at `base` along `up`: domed shoulder in a second paint, neck and valve with a T handle."""
    a, u, v = axes(up)
    m = frame_matrix(base, u, a)
    prof = [(0.0, 0.0), (radius * 0.88, 0.0), (radius, radius * 0.14), (radius, height - radius * 1.0),
            (radius * 0.82, height - radius * 0.45), (radius * 0.42, height - radius * 0.08), (0.0, height - radius * 0.02)]
    mb.lathe(prof, body_mat, segments=segs, m=m, mats=[body_mat, body_mat, body_mat, shoulder_mat, shoulder_mat, shoulder_mat])
    top = Vector(base) + a * (height - radius * 0.05)
    mb.cylinder(tuple(top), tuple(top + a * 0.07), radius * 0.26, valve_mat, segments=8)
    mb.cylinder(tuple(top + a * 0.03), tuple(top + a * 0.03 + v * (radius * 0.55)), 0.012, valve_mat, segments=6)
    mb.box((0, 0, 0), (radius * 0.9, 0.012, 0.014), handle_mat, m=frame_matrix(top + a * 0.082, u, a))
    mb.cylinder(tuple(top + a * 0.07), tuple(top + a * 0.085), 0.007, valve_mat, segments=6)


def extinguisher(mb, base, up, facing, radius, height, body_mat, head_mat, hose_mat, segs=12):
    """Stored-pressure extinguisher standing at `base`: body, brass head with a black lever, hose down the front to a
    nozzle clipped to the body. `facing` is the side the hose faces."""
    a, _, _ = axes(up)
    f = Vector(facing)
    f = (f - a * f.dot(a)).normalized()
    side = a.cross(f)
    b = Vector(base)
    m = frame_matrix(b, side, a)
    prof = [(0.0, 0.0), (radius * 0.9, 0.0), (radius, radius * 0.16), (radius, height * 0.8), (radius * 0.62, height * 0.94),
            (radius * 0.3, height), (0.0, height)]
    mb.lathe(prof, body_mat, segments=segs, m=m)
    top = b + a * height
    mb.cylinder(tuple(top - a * 0.01), tuple(top + a * 0.06), radius * 0.32, head_mat, segments=8)
    mb.box((0, 0, 0), (0.014, 0.012, radius * 1.5), hose_mat, m=frame_matrix(top + a * 0.054 + f * (radius * 0.45), side, a))
    mb.cylinder(tuple(top + a * 0.035), tuple(top + a * 0.035 + f * (radius * 0.5)), 0.011, head_mat, segments=6)
    p0 = top + a * 0.035 + f * (radius * 0.5)
    hose = [p0, p0 + f * 0.035 - a * 0.03, b + f * (radius + 0.03) + a * (height * 0.62),
            b + f * (radius + 0.025) + a * (height * 0.3)]
    mb.tube([tuple(p) for p in hose], 0.011, hose_mat, segments=6, bend=0.04)
    tip = b + f * (radius + 0.025) + a * (height * 0.3)
    mb.cylinder(tuple(tip), tuple(tip - a * 0.08), 0.016, hose_mat, segments=6, radius1=0.011)
    mb.box((0, 0, 0), (0.04, 0.02, 0.03), head_mat, m=frame_matrix(b + f * (radius + 0.004) + a * (height * 0.28), side, a))
