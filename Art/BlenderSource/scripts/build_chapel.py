"""The Sunken Chapel kit (milestone 2): a drowned seminary on the shelf edge, 101 m down. Ashlar walls with lancet
windows and pointed doors, quoined corners and buttresses, the chancel arch and the apse, the cloister's arcades and
lean-to roofs, the nave's surviving trusses, floors (the chancel's broken through by the bell), the crypt under the
chancel, the quay with its mooring collar, and the furniture: pews, the altar, the font, the lectern's stump, the rood
screen, hooded stone figures, the fallen bell, tombs, presses, rubble. Authored in Unity coordinates, 1 unit = 1 m.

Run: blender -b --factory-startup -P build_chapel.py [-- SM_Chapel_Name ...]
Outputs: Assets/Art/Chapel/SM_Chapel_*.fbx, Art/BlenderSource/Chapel.blend

Frames.
- Room pieces (the walls of each room, the floors, the chancel arch, the apse, the crypt, the porch, the cloister's
  roofs, the path and the guideline) are authored in the chapel's frame and placed at its origin: x to the right facing
  the altar, y up from the floors' top, z from the entrance threshold toward the altar.
- Modular pieces have their own pivots: the arcade at the middle of its bay on the walk floor (the walk at +Z), the
  buttress at the bottom centre of its back face (standing out to -Z), the truss on the nave's centre line at the wall
  tops' level, furniture at its base centre facing +Z.
- The quay pieces use the quay's frame: the origin on the deck's top at the edge of the berth, x out over the berth,
  z along the quay.
ChapelBuilder.cs lays the pieces out; its Layout constants match the numbers here.

Every piece that can be touched has a _COL child (boxes, or the walkable faces) that the import postprocessor turns into
a MeshCollider, and most have an _LOD1 (small parts stripped, then decimated to 40 %).
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blib  # noqa: E402
from blib import MB, trs  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402

OUT = os.path.join(blib.ROOT, "Assets", "Art", "Chapel")
ASHLAR, SLATE, FLAG, PAVE = "M_Chapel_Ashlar", "M_Chapel_Slate", "M_Chapel_Flagstone", "M_Chapel_Paving"
GROWTH, SILT = "M_Env_MarineGrowth", "M_Env_Silt"
WOOD, BRASS, VERD, RUST, GRATE = "M_Kit_Wood", "M_Kit_Brass", "M_Kit_Verdigris", "M_Kit_Rust", "M_Kit_Grate"
BLACK, LENS = "M_Kit_PaintBlack", "M_Emit_StrobeLens"
blib.TILE.update({ASHLAR: (2.0, 2.0), SLATE: (2.0, 2.0), FLAG: (3.0, 3.0), PAVE: (1.8, 1.8)})

# ----------------------------------------------------------------------------------------------------------------------
# The layout (chapel frame). ChapelBuilder.Layout mirrors these.
# ----------------------------------------------------------------------------------------------------------------------
T = 0.9                          # wall thickness
CH_T = 1.0                       # the chancel's and the apse's walls (their outer faces sit on the seabed hole's edges)
NAVE_HALF, NAVE_Z0, NAVE_Z1, NAVE_H = 4.0, 0.9, 20.9, 8.0
ARCH_Z0, ARCH_Z1 = 20.9, 21.8    # the chancel arch's wall
CH_HALF, CH_Z1, CH_FLOOR = 3.0, 29.8, 0.4
APSE_R = 3.0
CRYPT_FLOOR, CRYPT_TOP = -3.1, -0.5
STAIR = (-3.0, -1.6, 22.2, 26.7)                 # x0, x1, z0, z1 of the crypt stair's well (along the south wall)
BELL_HOLE = (1.6, 27.6, 1.0)                     # x, z, half size of the hole the bell broke through
VESTRY = (CH_HALF + CH_T, 7.9, 21.8, 29.8)
PASSAGE = (4.9, 7.9, 18.9, 20.9)
CLOISTER = (4.9, 22.9, 0.9, 18.9)                # inside the walks' outer walls
GARTH = (7.9, 19.9, 3.9, 15.9)
PORCH = (-2.2, 2.2, -3.2, 0.0)                   # outside faces
NORTH_DOOR_Z = 13.4                              # the nave's door into the cloister
VESTRY_DOOR_Z = 23.8                             # the chancel's door into the vestry
GROUND = -0.25                                   # the terrace outside, below the floors
COURSE_Y = 2.45                                  # the sill course

BUILT = {}


def asset(fn):
    BUILT[fn.__name__] = fn
    return fn


def rng_for(name):
    return random.Random(sum(ord(c) * (i + 1) for i, c in enumerate(name)))


def spans_without(x0, x1, cuts):
    """[x0, x1] minus the (a, b) intervals in cuts."""
    spans = [(x0, x1)]
    for g0, g1 in cuts:
        nxt = []
        for a, b in spans:
            if g1 <= a or g0 >= b:
                nxt.append((a, b))
                continue
            if g0 > a:
                nxt.append((a, g0))
            if g1 < b:
                nxt.append((g1, b))
        spans = nxt
    return spans


# ----------------------------------------------------------------------------------------------------------------------
# openings and wall tops
# ----------------------------------------------------------------------------------------------------------------------

class Opening:
    """A pointed (gothic) opening through a wall: centre cx along the wall, width w, sill height (0 for a door),
    springing height, and the arcs' radius as a multiple of the width (0.5 = round, 1 = equilateral, more = a sharper
    lancet). grow(g) is the same opening widened by g each side (a window's splay on the inside)."""

    def __init__(self, cx, w, sill, spring, k=1.0, seg=8):
        self.cx, self.w, self.sill, self.spring, self.k, self.seg = cx, w, sill, spring, k, seg

    def grow(self, g):
        return Opening(self.cx, self.w + 2 * g, max(0.0, self.sill - g) if self.sill > 0 else 0.0, self.spring, self.k, self.seg)

    def moved(self, cx):
        return Opening(cx, self.w, self.sill, self.spring, self.k, self.seg)

    @property
    def xl(self):
        return self.cx - self.w / 2

    @property
    def xr(self):
        return self.cx + self.w / 2

    @property
    def is_door(self):
        return self.sill == 0.0

    def apex(self):
        r, hw = self.k * self.w, self.w / 2
        return self.spring + math.sqrt(max(0.0, r * r - (r - hw) ** 2))

    def top(self, x):
        """The opening's upper edge above x: the jambs' springing at the ends, the arch between."""
        hw, r = self.w / 2, self.k * self.w
        u = abs(x - self.cx)
        if u >= hw:
            return self.spring
        return self.spring + math.sqrt(max(0.0, r * r - (u + r - hw) ** 2))

    def outline(self):
        """CCW, bottom-left first: the sill, up the right jamb, over the arch, down the left jamb."""
        pts = [(self.xl, self.sill), (self.xr, self.sill), (self.xr, self.spring)]
        n = self.seg
        for i in range(1, n):
            x = self.xr - self.w * i / (2 * n)
            pts.append((x, self.top(x)))
        pts.append((self.cx, self.apex()))
        for i in range(n - 1, 0, -1):
            x = self.xl + self.w * i / (2 * n)
            pts.append((x, self.top(x)))
        pts.append((self.xl, self.spring))
        return pts

    def samples(self):
        n = self.seg
        return [self.xl + self.w * i / (2 * n) for i in range(2 * n + 1)]


def lancet(cx=0.0):
    return Opening(cx, 1.15, 2.6, 5.3, 1.25, seg=8)


def high_lancet(cx=0.0):
    """A window high in a wall with a roof or a lower room against its outside (the nave over the cloister's walk, the
    chancel over the vestry)."""
    return Opening(cx, 1.0, 4.7, 6.4, 1.2, seg=8)


def doorway(cx=0.0, w=2.0, spring=2.9, k=1.0):
    return Opening(cx, w, 0.0, spring, k, seg=10)


def flat_top(h):
    return lambda x: h


def ragged_top(lo, hi, x0, x1, seed, step=0.45, base=None):
    """A broken wall's top: a jagged line between lo and hi, courses fallen away unevenly. With base, the wall stands
    whole at that height outside the broken stretch [x0, x1]."""
    r = random.Random(seed)
    xs, ys = [], []
    x = x0
    y = r.uniform(lo, hi) if base is None else base
    while x < x1 - 1e-6:
        xs.append(x)
        ys.append(y)
        x += step * r.uniform(0.6, 1.4)
        y = min(hi, max(lo, y + r.uniform(-0.9, 0.9)))
    xs.append(x1)
    ys.append(y if base is None else base)

    def f(px):
        if px <= xs[0]:
            return ys[0] if base is None else base
        if px >= xs[-1]:
            return ys[-1] if base is None else base
        for i in range(len(xs) - 1):
            if px <= xs[i + 1]:
                t = (px - xs[i]) / max(1e-6, xs[i + 1] - xs[i])
                return ys[i] + (ys[i + 1] - ys[i]) * t
        return ys[-1]

    f.knots = xs
    return f


def gable_top(eave, ridge, half, broken=None):
    """A gable end: the eaves at the corners rising to the ridge over the middle, x measured from the corner at 0 to the
    other at 2 * half. broken (lo, hi, x0, x1, seed, step): a stretch where the gable's top has come down."""
    rag = ragged_top(*broken) if broken else None

    def f(x):
        y = eave + (ridge - eave) * max(0.0, 1.0 - abs(x - half) / half)
        if rag is not None and broken[2] <= x <= broken[3]:
            y = min(y, rag(x))
        return y

    f.knots = [0.0, half, 2 * half] + (list(rag.knots) if rag else [])
    return f


def clear_of(top, holes, margin=0.45, side=0.35):
    """top, raised where it would cut into an opening: at least margin above each opening's apex across its span and a
    little beyond (a broken wall keeps the stones over its windows and their hood moulds)."""
    spans = [(h.xl - side, h.xr + side, h.apex() + margin) for h in holes]

    def f(x):
        y = top(x)
        for x0, x1, lo in spans:
            if x0 <= x <= x1:
                y = max(y, lo)
        return y

    f.knots = list(getattr(top, "knots", [])) + [v for s in spans for v in (s[0], s[1])]
    return f


def _mirrored(top, length):
    def f(x):
        return top(length - x)
    if hasattr(top, "knots"):
        f.knots = [length - k for k in top.knots]
    return f


# ----------------------------------------------------------------------------------------------------------------------
# walls
# ----------------------------------------------------------------------------------------------------------------------

def wall(mb, x0, x1, top, holes=(), splay=0.0, z_in=0.0, z_out=-T, base=-0.6, mat=ASHLAR, cap_mat=GROWTH, ends=True, m=blib.IDENTITY,
         interior_base=0.0):
    """A straight wall from x0 to x1 in its own frame: the interior face at z_in facing +Z (from interior_base up), the
    exterior at z_out facing -Z (from a footing at base), the top following top(x), cut by pointed openings with their
    reveals (splayed on the inside by `splay`). m places it."""
    xs = {x0, x1}
    x = x0
    while x < x1:
        xs.add(x)
        x += 0.6
    for k in getattr(top, "knots", []):
        if x0 <= k <= x1:
            xs.add(k)
    for h in holes:
        for s in h.samples() + h.grow(splay).samples():
            if x0 <= s <= x1:
                xs.add(s)
    xs = sorted(xs)
    xs = [v for i, v in enumerate(xs) if i == 0 or v - xs[i - 1] > 1e-4]

    def face(z, nz, grow, ybase):
        for a, b in zip(xs[:-1], xs[1:]):
            mid = (a + b) / 2
            hole = None
            for h in holes:
                g = h.grow(grow) if grow > 0 else h
                if g.xl - 1e-6 <= mid <= g.xr + 1e-6:
                    hole = g
                    break
            ta, tb = top(a), top(b)
            if hole is None:
                mb.poly([(a, ybase, z), (b, ybase, z), (b, tb, z), (a, ta, z)], mat, normal_u=(0, 0, nz), m=m)
                continue
            if hole.sill > ybase + 1e-4:
                mb.poly([(a, ybase, z), (b, ybase, z), (b, hole.sill, z), (a, hole.sill, z)], mat, normal_u=(0, 0, nz), m=m)
            ha, hb = hole.top(a), hole.top(b)
            mb.poly([(a, ha, z), (b, hb, z), (b, tb, z), (a, ta, z)], mat, normal_u=(0, 0, nz), m=m)

    face(z_in, 1, splay, interior_base)
    face(z_out, -1, 0.0, base)
    for a, b in zip(xs[:-1], xs[1:]):
        ta, tb = top(a), top(b)
        n = Vector((-(tb - ta), b - a, 0.0)).normalized()
        mb.poly([(a, ta, z_in), (b, tb, z_in), (b, tb, z_out), (a, ta, z_out)], cap_mat, normal_u=tuple(n), m=m)
    if ends:
        for xe, nx in ((x0, -1), (x1, 1)):
            mb.poly([(xe, base, z_out), (xe, interior_base, z_in), (xe, top(xe), z_in), (xe, top(xe), z_out)], mat, normal_u=(nx, 0, 0), m=m)
    # reveals: each opening's interior outline (splayed) joined to its exterior one; a window's sill holds growth
    for h in holes:
        inner, outer = h.grow(splay).outline(), h.outline()
        for i in range(len(outer)):
            j = (i + 1) % len(outer)
            a0, a1, b0, b1 = inner[i], inner[j], outer[i], outer[j]
            if h.is_door and abs(b0[1]) < 1e-6 and abs(b1[1]) < 1e-6:
                continue                                     # a door's threshold is the floor
            nrm = (-(b1[1] - b0[1]), b1[0] - b0[0], 0.0)     # into the opening for a CCW outline
            surface = cap_mat if (i == 0 and not h.is_door) else mat
            mb.poly([(a0[0], a0[1], z_in), (a1[0], a1[1], z_in), (b1[0], b1[1], z_out), (b0[0], b0[1], z_out)], surface, normal_u=nrm, m=m)


def wall_col(col, x0, x1, top, holes=(), z_in=0.0, z_out=-T, base=-0.6, m=blib.IDENTITY, merge=0.35):
    """Collision for a wall: boxes round its openings (no reveals or mouldings for a boot to catch on), stepped to
    follow a broken top within `merge` metres."""
    zc, d = (z_in + z_out) / 2, z_in - z_out
    cuts = {x0, x1} | {v for h in holes for v in (h.xl, h.xr) if x0 < v < x1}
    cuts |= {k for k in getattr(top, "knots", []) if x0 < k < x1}
    cuts = sorted(cuts)
    runs = []
    for a, b in zip(cuts[:-1], cuts[1:]):
        if b - a < 1e-4:
            continue
        mid = (a + b) / 2
        gaps = tuple(sorted((h.sill, h.apex() if h.is_door else h.spring) for h in holes if h.xl - 1e-6 <= mid <= h.xr + 1e-6))
        t = min(top(a), top(b))
        if runs and runs[-1][3] == gaps and abs(runs[-1][2] - t) < merge:
            runs[-1][1] = b
            runs[-1][2] = min(runs[-1][2], t)
        else:
            runs.append([a, b, t, gaps])
    for a, b, t, gaps in runs:
        y = base
        for g0, g1 in list(gaps) + [(t, t)]:
            g0 = min(g0, t)
            if g0 - y > 1e-3:
                col.box(((a + b) / 2, (y + g0) / 2, zc), (b - a, g0 - y, d), ASHLAR, m=m)
            y = max(y, g1)
            if y >= t:
                break


def plinth(mb, x0, x1, z_out, gaps=(), h=0.55, out=0.14, base=-0.6, m=blib.IDENTITY):
    """The base course outside: a projecting band of darker stone with a sloped top that holds the silt and the growth,
    broken at doorways."""
    for a, b in spans_without(x0, x1, gaps):
        if b - a < 0.05:
            continue
        mb.box(((a + b) / 2, (h - 0.1 + base) / 2, z_out - out / 2), (b - a, h - 0.1 - base, out), SLATE, m=m, faces=("-z", "-x", "+x"))
        mb.poly([(a, h, z_out), (b, h, z_out), (b, h - 0.1, z_out - out), (a, h - 0.1, z_out - out)], GROWTH, normal_u=(0, 1, -0.6), m=m)
        for xe, nx in ((a, -1), (b, 1)):
            mb.poly([(xe, h - 0.1, z_out), (xe, h, z_out), (xe, h - 0.1, z_out - out)], SLATE, normal_u=(nx, 0, 0), m=m)


def string_course(mb, x0, x1, y, z, outward, gaps=(), m=blib.IDENTITY):
    """A moulded band along a wall face (the sill course under the windows), broken at openings. outward is +1 for the
    interior face (standing out to +Z), -1 for the exterior."""
    for a, b in spans_without(x0, x1, gaps):
        if b - a > 0.05:
            mb.box(((a + b) / 2, y, z + outward * 0.045), (b - a, 0.15, 0.09), ASHLAR, m=m,
                   faces=("+y", "-y", "+z" if outward > 0 else "-z", "+x", "-x"))


def hood_mould(mb, h, z, facing, out=0.07, w=0.12, ret=0.18, m=blib.IDENTITY):
    """A drip moulding round an opening's arch on a wall face, with short returns at the springing. facing is +1 for
    the interior face (standing out to +Z), -1 for the exterior."""
    g = h.grow(0.14)
    arch = g.outline()[2:]
    path = [(g.xr + ret, g.spring - 0.02, z)] + [(px, py, z) for px, py in arch] + [(g.xl - ret, g.spring - 0.02, z)]
    mb.sweep([(-w / 2, 0.0), (w / 2, 0.0), (w / 2, out), (-w / 2, out * 0.5)], path, ASHLAR, up=(0, 0, facing), m=m)


def saddle_bars(mb, h, splay, thick, m=blib.IDENTITY, frac=0.62):
    """The iron bars that held a window's glazing, left when the glass went: set across the reveal, frac of the way out."""
    g = h.grow(splay * (1.0 - frac))
    z = -thick * frac
    y = g.sill + 0.45
    while y < g.spring + 0.3:
        mb.box((g.cx, y, z), (g.w + 0.04, 0.03, 0.03), RUST, m=m)
        y += 0.55
    mb.box((g.cx, (g.sill + g.apex()) / 2, z), (0.035, g.apex() - g.sill + 0.04, 0.035), RUST, m=m)


def quoins(mb, x, z, sx, sz, height, base=-0.6):
    """Dressed corner stones on a building's outside corner at (x, z): slabs of slate set proud of the two faces, long
    and short in alternate courses. (sx, sz) point outward from the corner along x and z."""
    against_z = "-z" if sz > 0 else "+z"
    against_x = "-x" if sx > 0 else "+x"
    every = ("+x", "-x", "+y", "-y", "+z", "-z")
    y, k = base, 0
    while y + 0.55 <= height + 1e-6:
        lx, lz = (0.75, 0.42) if k % 2 == 0 else (0.42, 0.75)
        mb.box((x - sx * lx / 2 + sx * 0.03, y + 0.27, z + sz * 0.03), (lx, 0.5, 0.06), SLATE, faces=tuple(f for f in every if f != against_z))
        mb.box((x + sx * 0.03, y + 0.27, z - sz * lz / 2 + sz * 0.03), (0.06, 0.5, lz), SLATE, faces=tuple(f for f in every if f != against_x))
        y += 0.55
        k += 1


def wall_frame(a, b, inside):
    """The matrix that puts a wall built from x=0 to x=L (interior face at z=0) on the line from a to b in the chapel's
    plan, its interior facing `inside`. Returns (matrix, L, flipped): the frame is always right-handed, so when it has to
    run from b back to a, flipped is True and distances along the wall are measured from b."""
    a3, b3 = Vector((a[0], 0.0, a[1])), Vector((b[0], 0.0, b[1]))
    n = Vector((inside[0], 0.0, inside[1])).normalized()
    up = Vector((0.0, 1.0, 0.0))
    u = up.cross(n).normalized()
    length = (b3 - a3).length
    flipped = u.dot(b3 - a3) < 0
    origin = b3 if flipped else a3
    m = Matrix(((u.x, up.x, n.x, origin.x), (u.y, up.y, n.y, origin.y), (u.z, up.z, n.z, origin.z), (0, 0, 0, 1)))
    return m, length, flipped


def wall_run(mb, col, a, b, inside, top, holes=(), splay=0.0, thick=T, sill_course=True, base=-0.6, interior_base=0.0, ends=True,
             outside_details=True):
    """A room's wall in the chapel's plan: its interior face along a -> b, the room on the `inside` side. Opening
    centres and the top's x are distances from a. Plinth, sill courses, hood moulds and saddle bars come with it (the
    outside ones only with outside_details); its collision boxes go into col."""
    m, length, flipped = wall_frame(a, b, inside)
    hs = [h.moved(length - h.cx if flipped else h.cx) for h in holes]
    tf = clear_of(_mirrored(top, length) if flipped else top, hs)
    wall(mb, 0.0, length, tf, hs, splay, z_in=0.0, z_out=-thick, base=base, interior_base=interior_base, ends=ends, m=m)
    doors = [(h.xl, h.xr) for h in hs if h.is_door]
    if outside_details:
        plinth(mb, 0.0, length, -thick, doors, base=base, m=m)
    if sill_course:
        inner = [(g.xl - 0.12, g.xr + 0.12) for g in (h.grow(splay) for h in hs) if g.sill < COURSE_Y + 0.1]
        outer = [(h.xl - 0.12, h.xr + 0.12) for h in hs if h.sill < COURSE_Y + 0.1]
        string_course(mb, 0.0, length, COURSE_Y, 0.0, 1, inner, m=m)
        if outside_details:
            string_course(mb, 0.0, length, COURSE_Y, -thick, -1, outer, m=m)
    for h in hs:
        if outside_details:
            hood_mould(mb, h, -thick, -1, m=m)
        if h.is_door:
            hood_mould(mb, h.grow(splay), 0.0, 1, out=0.06, m=m)
        else:
            saddle_bars(mb, h, splay, thick, m=m)
    if col is not None:
        wall_col(col, 0.0, length, tf, hs, z_out=-thick, base=base, m=m)


# ----------------------------------------------------------------------------------------------------------------------
# LODs and export
# ----------------------------------------------------------------------------------------------------------------------

SMALL_PART = 0.08
LOD1_RATIO = 0.4


def strip_small_parts(obj, min_size):
    """Delete every connected piece of the mesh whose bounding box diagonal is under min_size (metres)."""
    import bmesh
    me = obj.data
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.verts.ensure_lookup_table()
    seen, doomed = set(), []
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
        xs, ys, zs = [c.co.x for c in comp], [c.co.y for c in comp], [c.co.z for c in comp]
        if ((max(xs) - min(xs)) ** 2 + (max(ys) - min(ys)) ** 2 + (max(zs) - min(zs)) ** 2) ** 0.5 < min_size:
            doomed.extend(comp)
    bmesh.ops.delete(bm, geom=doomed, context="VERTS")
    bm.to_mesh(me)
    bm.free()
    me.update()


def with_lods(name, objs, ratio=LOD1_RATIO, lod=True):
    """[render, collider, extras...] -> a root empty holding name_LOD0 (and name_LOD1: small parts stripped, then
    decimated), the _COL and any extra objects (lenses), so Unity builds the LODGroup and the colliders from the names."""
    import bpy
    root = blib.empty(name)
    render = [o for o in objs if o.name == name]
    if len(render) != 1:
        raise RuntimeError(name + ": one render object named like the asset expected")
    lod0 = render[0]
    lod0.name = name + ("_LOD0" if lod else "")
    out = [lod0]
    if lod:
        lod1 = lod0.copy()
        lod1.data = lod0.data.copy()
        bpy.context.scene.collection.objects.link(lod1)
        lod1.name = name + "_LOD1"
        strip_small_parts(lod1, SMALL_PART)
        for mod in list(lod1.modifiers):
            lod1.modifiers.remove(mod)
        dec = lod1.modifiers.new("Decimate", "DECIMATE")
        dec.ratio = ratio
        dec.use_collapse_triangulate = True
        wn = lod1.modifiers.new("WeightedNormal", "WEIGHTED_NORMAL")
        wn.keep_sharp = True
        wn.weight = 50
        out.append(lod1)
    for o in objs:
        if o is not lod0:
            o.parent = root
    for o in out:
        o.parent = root
    return root, out


# ----------------------------------------------------------------------------------------------------------------------
# the rooms' walls (chapel frame)
# ----------------------------------------------------------------------------------------------------------------------

@asset
def SM_Chapel_NaveWalls():
    """The nave: the west front with the door and a window over it under a gable whose top has come down; the south
    wall's five bays of lancets, the middle bays broken low between their windows; the north wall with high windows over
    the cloister's roof and the door into the cloister; quoined corners."""
    mb, col = MB("SM_Chapel_NaveWalls"), MB("SM_Chapel_NaveWalls_COL")
    half = NAVE_HALF + T
    west_top = gable_top(NAVE_H, NAVE_H + 2.9, half, broken=(NAVE_H + 0.9, NAVE_H + 2.4, half - 1.4, half + 3.4, 61, 0.4))
    wall_run(mb, col, (-half, NAVE_Z0), (half, NAVE_Z0), (0, 1), west_top,
             [doorway(half), Opening(half, 1.4, 5.1, 7.0, 1.0, seg=8)], splay=0.22)
    south_top = ragged_top(4.2, 6.8, 7.4, 14.6, 71, 0.45, base=NAVE_H)
    wall_run(mb, col, (-NAVE_HALF, NAVE_Z0), (-NAVE_HALF, NAVE_Z1), (1, 0), south_top, [lancet(2.0 + 4.0 * i) for i in range(5)], splay=0.28)
    north = [high_lancet(2.0), high_lancet(6.0), high_lancet(18.0), doorway(NORTH_DOOR_Z - NAVE_Z0, w=1.8, spring=2.2, k=0.8)]
    wall_run(mb, col, (NAVE_HALF, NAVE_Z0), (NAVE_HALF, NAVE_Z1), (-1, 0), flat_top(NAVE_H), north, splay=0.2, sill_course=False)
    for x in (-1, 1):
        quoins(mb, x * half, 0.0, x, -1, NAVE_H)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_ChancelWalls():
    """The chancel's side walls, broken high where the tower came down on them: two lancets on the south, the vestry's
    door and a high window on the north. Their faces start at the chancel floor; the crypt below has its own walls."""
    mb, col = MB("SM_Chapel_ChancelWalls"), MB("SM_Chapel_ChancelWalls_COL")
    length = CH_Z1 - ARCH_Z1
    wall_run(mb, col, (-CH_HALF, ARCH_Z1), (-CH_HALF, CH_Z1), (1, 0), ragged_top(5.4, 8.0, 0.0, length, 81, 0.5), [lancet(2.0), lancet(6.0)],
             splay=0.26, thick=CH_T, interior_base=CH_FLOOR)
    wall_run(mb, col, (CH_HALF, ARCH_Z1), (CH_HALF, CH_Z1), (-1, 0), ragged_top(6.2, 9.6, 0.0, length, 83, 0.5),
             [doorway(VESTRY_DOOR_Z - ARCH_Z1, w=1.6, spring=2.4), high_lancet(6.0)], splay=0.15, thick=CH_T, interior_base=CH_FLOOR,
             sill_course=False)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_VestryWalls():
    """The vestry beside the chancel and the passage that reaches it from the cloister: 4.5 m walls with small windows,
    the door from the passage; the roof is gone."""
    mb, col = MB("SM_Chapel_VestryWalls"), MB("SM_Chapel_VestryWalls_COL")
    vx0, vx1, vz0, vz1 = VESTRY
    h = 4.5

    def small(c):
        return Opening(c, 0.7, 2.2, 3.3, 1.2, seg=6)

    # the west wall, from the chancel arch's wall to the north wall, with the door from the passage
    wall_run(mb, col, (NAVE_HALF + T, vz0), (vx1, vz0), (0, 1), flat_top(h), [doorway(1.5, w=1.4, spring=2.3)], splay=0.06, sill_course=False)
    # the north wall: the passage's east side and the vestry's, one run
    wall_run(mb, col, (vx1, PASSAGE[2]), (vx1, vz1 + T), (-1, 0), ragged_top(2.6, 4.5, 4.0, 11.8, 91, 0.45, base=h), [small(6.6)], splay=0.12,
             sill_course=False)
    # the east wall, its south end run into the apse
    wall_run(mb, col, (CH_HALF + 0.5, vz1), (vx1, vz1), (0, -1), flat_top(h), [small(2.4)], splay=0.12, sill_course=False)
    quoins(mb, vx1 + T, vz1 + T, 1, 1, h)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_CloisterWalls():
    """The cloister's outer walls, 4 m high: north and east plain with a few slit windows, the west wall come down in
    one stretch (a way in from outside); the corners quoined."""
    mb, col = MB("SM_Chapel_CloisterWalls"), MB("SM_Chapel_CloisterWalls_COL")
    cx0, cx1, cz0, cz1 = CLOISTER
    h = 4.0

    def slit(c):
        return Opening(c, 0.36, 1.6, 2.8, 1.4, seg=4)

    wall_run(mb, col, (cx0, cz0), (cx1 + T, cz0), (0, 1), ragged_top(0.15, 3.6, 8.6, 11.6, 101, 0.3, base=h), [slit(4.0), slit(15.5)],
             splay=0.1, sill_course=False)
    wall_run(mb, col, (cx1, cz0), (cx1, cz1 + T), (-1, 0), ragged_top(2.8, 4.0, 6.0, 9.5, 103, 0.4, base=h), [slit(3.0), slit(12.0)],
             splay=0.1, sill_course=False)
    wall_run(mb, col, (VESTRY[1] + T, cz1), (cx1, cz1), (0, -1), flat_top(h), [slit(6.0)], splay=0.1, sill_course=False)
    quoins(mb, cx1 + T, cz0 - T, 1, -1, h)
    quoins(mb, cx1 + T, cz1 + T, 1, 1, h)
    return [mb.build(), col.build(weighted=False)]


def _beam(mb, p0, p1, w, h, mat=WOOD, bevel=0.015):
    """A squared timber from p0 to p1, w wide and h deep (h toward the world's up, as near as the beam allows)."""
    a, b = Vector(p0), Vector(p1)
    d = b - a
    zax = d.normalized()
    up = Vector((0.0, 1.0, 0.0))
    xax = up.cross(zax)
    if xax.length < 1e-6:
        xax = Vector((1.0, 0.0, 0.0))
    xax.normalize()
    yax = zax.cross(xax).normalized()
    mid = (a + b) / 2
    m = Matrix(((xax.x, yax.x, zax.x, mid.x), (xax.y, yax.y, zax.y, mid.y), (xax.z, yax.z, zax.z, mid.z), (0, 0, 0, 1)))
    mb.box((0.0, 0.0, 0.0), (w, h, d.length), mat, bevel=bevel, m=m)


def lean_to_run(mb, a, b, toward, outer_y, inner_y, width, broken, r):
    """One walk's lean-to roof in the chapel's plan: from the outer wall along the line a -> b (x, z), sloping down
    `width` metres in the `toward` direction to the arcade: wall plates, rafters every 0.8 m and stone slates. `broken`
    lists (start, end) stretches (metres from a) where the slates are gone and every other rafter with them."""
    a3, b3 = Vector((a[0], 0.0, a[1])), Vector((b[0], 0.0, b[1]))
    along = b3 - a3
    length = along.length
    along.normalize()
    across = Vector((toward[0], 0.0, toward[1])).normalized()
    w = width

    def at(s, t, lift=0.0):
        p = a3 + along * s + across * t
        p.y = outer_y + (inner_y - outer_y) * (t / w) + lift
        return p

    def is_broken(s):
        return any(s0 <= s <= s1 for s0, s1 in broken)

    for t, y in ((0.12, outer_y - 0.05), (w - 0.1, inner_y - 0.05)):
        p0, p1 = at(0.0, t), at(length, t)
        p0.y = p1.y = y
        _beam(mb, p0, p1, 0.2, 0.16)
    s, i = 0.4, 0
    while s < length - 0.2:
        if not (is_broken(s) and i % 2 == 1):
            p0, p1 = at(s, 0.0, 0.08), at(s, w + 0.15, 0.08)
            if is_broken(s) and r.random() < 0.4:
                p1 = p0.lerp(p1, 0.55) + Vector((0.0, -0.9, 0.0))          # snapped, hanging
            _beam(mb, p0, p1, 0.12, 0.14)
        s += 0.8
        i += 1
    rows = 6
    for j in range(rows):
        t0, t1 = w * j / rows, min(w + 0.15, w * (j + 1) / rows + 0.05)
        s = 0.0
        while s < length - 1e-3:
            s1 = min(length, s + r.uniform(0.32, 0.5))
            if not (is_broken((s + s1) / 2) or r.random() < 0.04):
                lift = 0.2 + 0.025 * (j % 2)
                q = [at(s, t0, lift), at(s1, t0, lift), at(s1, t1, lift), at(s, t1, lift)]
                n = (q[1] - q[0]).cross(q[3] - q[0]).normalized()
                if n.y < 0:
                    n = -n
                mb.poly([tuple(p) for p in q], SLATE, normal_u=tuple(n))
                mb.poly([tuple(p - Vector((0.0, 0.03, 0.0))) for p in q], SLATE, normal_u=tuple(-n))
            s = s1


@asset
def SM_Chapel_CloisterRoofs():
    """The lean-to roofs over the four walks, from the outer walls (4 m) down to the arcades (3.1 m), slates on rafters.
    The south and north walks' roofs run the full length; the west and east ones fit between them. Whole stretches have
    fallen in, the north walk's worst; the walks are dark under what is left."""
    mb = MB("SM_Chapel_CloisterRoofs")
    r = rng_for("roofs")
    cx0, cx1, cz0, cz1 = CLOISTER
    gx0, gx1, gz0, gz1 = GARTH
    lean_to_run(mb, (cx0, cz0), (cx0, cz1), (1, 0), 4.0, 3.1, gx0 - cx0, [(5.0, 7.5)], r)                 # south walk, on the nave
    lean_to_run(mb, (cx1, cz1), (cx1, cz0), (-1, 0), 4.0, 3.1, cx1 - gx1, [(2.0, 9.0), (12.5, 15.0)], r)   # north walk
    lean_to_run(mb, (gx0, cz0), (gx1, cz0), (0, 1), 4.0, 3.1, gz0 - cz0, [(0.0, 1.0), (4.5, 6.5), (11.0, 12.0)], r)    # west walk
    lean_to_run(mb, (gx0, cz1), (gx1, cz1), (0, -1), 4.0, 3.1, cz1 - gz1, [(0.0, 1.0), (7.0, 10.0), (11.0, 12.0)], r)  # east walk
    return [mb.build()]


# ----------------------------------------------------------------------------------------------------------------------
# modular pieces: arcades, buttresses, trusses
# ----------------------------------------------------------------------------------------------------------------------

@asset
def SM_Chapel_Arcade_4():
    """A 4 m bay of the cloister's arcade (its walk side at +Z, the garth at -Z): a low parapet under two pointed arches
    on a square pier and half piers, the spandrel wall above carrying the lean-to roof's plate."""
    mb, col = MB("SM_Chapel_Arcade_4"), MB("SM_Chapel_Arcade_4_COL")
    t, par, spring, top = 0.55, 0.72, 1.6, 3.1
    zi, zo = t / 2, -t / 2
    arches = [Opening(-1.0, 1.6, par, spring, 0.8, seg=8), Opening(1.0, 1.6, par, spring, 0.8, seg=8)]
    wall(mb, -2.0, 2.0, flat_top(top), arches, 0.0, z_in=zi, z_out=zo, base=GROUND - 0.3, cap_mat=SLATE, ends=False)
    for a in arches:
        mb.box((a.cx, par + 0.04, 0.0), (a.w + 0.02, 0.08, t + 0.08), SLATE, faces=("+y", "+z", "-z", "+x", "-x"))
        mb.poly([(a.xl, par + 0.09, zi + 0.04), (a.xr, par + 0.09, zi + 0.04), (a.xr, par + 0.09, zo - 0.04), (a.xl, par + 0.09, zo - 0.04)],
                GROWTH, normal_u=(0, 1, 0))
        hood_mould(mb, a, zo, -1, out=0.05, w=0.09, ret=0.04)
        hood_mould(mb, a, zi, 1, out=0.05, w=0.09, ret=0.04)
    col.box((0.0, (GROUND - 0.3 + par) / 2, 0.0), (4.0, par - GROUND + 0.3, t), ASHLAR)
    col.box((0.0, (2.5 + top) / 2, 0.0), (4.0, top - 2.5, t), ASHLAR)
    for x in (-1.9, 0.0, 1.9):
        col.box((x, (par + 2.5) / 2, 0.0), (0.4 if x == 0.0 else 0.2, 2.5 - par, t), ASHLAR)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_ArcadePier():
    """The square pier where two arcades meet at a corner of the garth."""
    mb, col = MB("SM_Chapel_ArcadePier"), MB("SM_Chapel_ArcadePier_COL")
    mb.box((0.0, (3.1 + GROUND - 0.3) / 2, 0.0), (0.75, 3.1 - GROUND + 0.3, 0.75), ASHLAR, faces=("+x", "-x", "+z", "-z"))
    mb.box((0.0, 3.11, 0.0), (0.75, 0.0, 0.75), GROWTH, faces=("+y",))
    mb.box((0.0, 0.36, 0.0), (0.86, 0.72, 0.86), SLATE, bevel=0.03)
    col.box((0.0, 1.4, 0.0), (0.75, 3.4, 0.75), ASHLAR)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_Buttress():
    """A stepped buttress against the outside of a wall (its back on z=0, standing out to -Z), with two set-offs whose
    weatherings hold growth."""
    mb, col = MB("SM_Chapel_Buttress"), MB("SM_Chapel_Buttress_COL")
    w = 0.85
    tiers = [(-0.6, 3.0, 1.45), (3.0, 5.6, 1.05), (5.6, 7.4, 0.7)]
    for i, (y0, y1, d) in enumerate(tiers):
        mb.box((0.0, (y0 + y1) / 2, -d / 2), (w, y1 - y0, d), ASHLAR, faces=("-z", "-x", "+x"))
        nd = tiers[i + 1][2] if i + 1 < len(tiers) else 0.0
        top = y1 + (0.45 if nd > 0 else 0.6)
        mb.poly([(-w / 2, y1, -d), (w / 2, y1, -d), (w / 2, top, -nd), (-w / 2, top, -nd)], GROWTH, normal_u=(0, 1, -1))
        mb.poly([(-w / 2, y1, -d), (-w / 2, top, -nd), (-w / 2, y1, -nd)], ASHLAR, normal_u=(-1, 0, 0))
        mb.poly([(w / 2, y1, -d), (w / 2, y1, -nd), (w / 2, top, -nd)], ASHLAR, normal_u=(1, 0, 0))
    mb.box((0.0, -0.1, -0.85), (w + 0.2, 1.0, 1.75), SLATE, faces=("-z", "-x", "+x", "+y"))
    col.box((0.0, 2.4, -0.7), (w, 6.0, 1.4), ASHLAR)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_Truss():
    """An arch-braced truss across the nave (x from -4.9 to 4.9, its pivot on the wall tops 8 m up): principal rafters to
    the ridge 4.6 m above them, a collar, curved braces from wall posts on stone corbels, purlin stubs. The roof it
    carried is gone. Its collider follows the timbers, so a fallen one lies right."""
    mb, col = MB("SM_Chapel_Truss"), MB("SM_Chapel_Truss_COL")
    H, ridge = 0.0, 12.6 - NAVE_H
    foot, post = 4.55, NAVE_HALF - 0.13

    def rafter_y(x):
        return H + 0.15 + (ridge - H - 0.15) * (1 - abs(x) / foot)

    for s in (-1, 1):
        _beam(mb, Vector((s * foot, H + 0.15, 0.0)), Vector((0.0, ridge, 0.0)), 0.24, 0.3)
        _beam(col, Vector((s * foot, H + 0.15, 0.0)), Vector((0.0, ridge, 0.0)), 0.24, 0.3, bevel=0.0)
        _beam(mb, Vector((s * post, H - 2.2, 0.0)), Vector((s * post, rafter_y(post) + 0.05, 0.0)), 0.24, 0.26)     # wall post
        mb.box((s * (NAVE_HALF - 0.15), H - 2.45, 0.0), (0.42, 0.3, 0.4), ASHLAR, bevel=0.03)                     # its corbel
        brace = [Vector((s * (post - 0.12 - 1.85 * (1 - math.cos(math.radians(90 * k / 8)))), H - 1.8 + 4.4 * math.sin(math.radians(90 * k / 8)), 0.0))
                 for k in range(9)]
        for p, q in zip(brace[:-1], brace[1:]):
            _beam(mb, p, q, 0.2, 0.22)
        for zz in (-0.65, 0.65):                                                                                 # purlin stubs
            mb.box((s * 2.6, rafter_y(2.6) + 0.2, zz), (0.2, 0.22, 0.7), WOOD, bevel=0.02)
    _beam(mb, Vector((-1.95, ridge - 1.85, 0.0)), Vector((1.95, ridge - 1.85, 0.0)), 0.24, 0.28)                    # collar
    _beam(col, Vector((-1.95, ridge - 1.85, 0.0)), Vector((1.95, ridge - 1.85, 0.0)), 0.24, 0.28, bevel=0.0)
    mb.box((0.0, ridge + 0.05, 0.0), (0.26, 0.3, 0.3), WOOD, bevel=0.02)                                        # ridge stub
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_TrussFallen():
    """A truss that has come down: the principal rafters and the collar still pinned together, the posts, braces and
    corbels torn away, in the standing truss's frame (so it is placed by turning a standing one about a foot)."""
    mb, col = MB("SM_Chapel_TrussFallen"), MB("SM_Chapel_TrussFallen_COL")
    ridge, foot = 12.6 - NAVE_H, 4.55
    for s in (-1, 1):
        _beam(mb, Vector((s * foot, 0.15, 0.0)), Vector((0.0, ridge, 0.0)), 0.24, 0.3)
        _beam(col, Vector((s * foot, 0.15, 0.0)), Vector((0.0, ridge, 0.0)), 0.24, 0.3, bevel=0.0)
        y = 0.15 + (ridge - 0.15) * (1 - 2.6 / foot) + 0.2
        mb.box((s * 2.6, y, 0.4), (0.2, 0.22, 0.5), WOOD, bevel=0.02)                                          # purlin stubs
    _beam(mb, Vector((-1.95, ridge - 1.85, 0.0)), Vector((1.95, ridge - 1.85, 0.0)), 0.24, 0.28)
    _beam(col, Vector((-1.95, ridge - 1.85, 0.0)), Vector((1.95, ridge - 1.85, 0.0)), 0.24, 0.28, bevel=0.0)
    _beam(mb, Vector((1.95, ridge - 1.85, 0.0)), Vector((2.6, ridge - 2.6, 0.25)), 0.2, 0.22)                 # a snapped brace
    return [mb.build(), col.build(weighted=False)]


# ----------------------------------------------------------------------------------------------------------------------
# floors and rooms built in place (chapel frame)
# ----------------------------------------------------------------------------------------------------------------------

def slab(mb, x0, x1, z0, z1, y, mat, thick=0.35, col=None, holes=(), edges=(), bottom=False):
    """A floor slab whose top is at y, minus rectangular holes (x0, x1, z0, z1): cells round them. Only the named outer
    edges ("-x", "+x", "-z", "+z") get faces (the rest run under walls or meet other floors); the holes' edges always
    do. bottom: its underside too (the crypt draws its own ceiling)."""
    xs = sorted({x0, x1} | {v for h in holes for v in (h[0], h[1]) if x0 < v < x1})
    zs = sorted({z0, z1} | {v for h in holes for v in (h[2], h[3]) if z0 < v < z1})
    for a, b in zip(xs[:-1], xs[1:]):
        for c, d in zip(zs[:-1], zs[1:]):
            mx, mz = (a + b) / 2, (c + d) / 2
            if any(h[0] <= mx <= h[1] and h[2] <= mz <= h[3] for h in holes):
                continue
            mb.poly([(a, y, c), (b, y, c), (b, y, d), (a, y, d)], mat, normal_u=(0, 1, 0))
            if bottom:
                mb.poly([(a, y - thick, c), (a, y - thick, d), (b, y - thick, d), (b, y - thick, c)], SLATE, normal_u=(0, -1, 0))
            if col is not None:
                col.box((mx, y - 0.15, mz), (b - a, 0.3, d - c), mat)

    def side(p, q, n):
        mb.poly([(p[0], y, p[1]), (q[0], y, q[1]), (q[0], y - thick, q[1]), (p[0], y - thick, p[1])], SLATE, normal_u=n)

    outer = {"-z": ((x0, z0), (x1, z0), (0, 0, -1)), "+x": ((x1, z0), (x1, z1), (1, 0, 0)),
             "+z": ((x1, z1), (x0, z1), (0, 0, 1)), "-x": ((x0, z1), (x0, z0), (-1, 0, 0))}
    for e in edges:
        side(*outer[e])
    for hx0, hx1, hz0, hz1 in holes:
        side((hx0, hz0), (hx1, hz0), (0, 0, 1))
        side((hx1, hz0), (hx1, hz1), (-1, 0, 0))
        side((hx1, hz1), (hx0, hz1), (0, 0, -1))
        side((hx0, hz1), (hx0, hz0), (1, 0, 0))


def half_disc(mb, cz, r, y, mat, up, seg=14, col=None):
    """The half disc closing an apse (z >= cz), facing up or down."""
    for i in range(seg):
        a0, a1 = math.pi * i / seg, math.pi * (i + 1) / seg
        p = [(0.0, y, cz), (math.cos(a0) * r, y, cz + math.sin(a0) * r), (math.cos(a1) * r, y, cz + math.sin(a1) * r)]
        mb.poly(p, mat, normal_u=(0, 1 if up else -1, 0))
    if col is not None:
        col.box((0.0, y - 0.15, cz + r / 2), (2 * r, 0.3, r), mat)


def loose_flags(mb, r, x0, x1, z0, z1, y, count, mat=FLAG):
    """Loose and tilted flagstones on a floor, broken up by whatever fell on it."""
    for _ in range(count):
        cx, cz = r.uniform(x0 + 0.6, x1 - 0.6), r.uniform(z0 + 0.6, z1 - 0.6)
        tilt = (r.uniform(-9, 9), r.uniform(0, 180), r.uniform(-9, 9))
        mb.box((0.0, 0.0, 0.0), (r.uniform(0.5, 1.0), 0.1, r.uniform(0.5, 1.0)), mat, bevel=0.015, m=trs((cx, y + 0.03 + abs(tilt[0]) * 0.004, cz), tilt))


def stair_blocks(mb, col, x0, x1, z0, y0, rise, run, n, direction, mat):
    """n solid steps rising `rise` each from (z0, y0) toward `direction` (+1 for +z, -1 for -z); each block reaches to
    the flight's far end so the flight is solid."""
    z_end = z0 + direction * run * n
    for i in range(n):
        za = z0 + direction * run * i
        y = y0 + rise * (i + 1)
        zc, depth = (za + z_end) / 2, abs(z_end - za)
        mb.box(((x0 + x1) / 2, (y0 + y) / 2, zc), (x1 - x0, y - y0, depth), mat, faces=("+y", "-z" if direction > 0 else "+z", "+x", "-x"))
        if col is not None:
            col.box(((x0 + x1) / 2, (y0 + y) / 2, zc), (x1 - x0, y - y0, depth), mat)


def balustrade(mb, col, p0, p1, y):
    """A slate balustrade on a floor at height y from p0 to p1 (x, z): a plinth rail, turned balusters, a handrail."""
    a, b = Vector((p0[0], y, p0[1])), Vector((p1[0], y, p1[1]))
    _beam(mb, a + Vector((0.0, 0.05, 0.0)), b + Vector((0.0, 0.05, 0.0)), 0.16, 0.1, SLATE, 0.02)
    _beam(mb, a + Vector((0.0, 0.5, 0.0)), b + Vector((0.0, 0.5, 0.0)), 0.14, 0.08, SLATE, 0.02)
    length = (b - a).length
    k = 0.22
    while k < length - 0.1:
        p = a.lerp(b, k / length)
        mb.lathe([(0.05, y + 0.1), (0.07, y + 0.16), (0.045, y + 0.27), (0.06, y + 0.37), (0.045, y + 0.46)], SLATE, segments=8, m=trs((p.x, 0, p.z)))
        k += 0.32
    # Its collider stands 1.1 m (above the rail): a diver who hops at a 0.56 m rail should not end up walking along it.
    _beam(col, a + Vector((0.0, 0.55, 0.0)), b + Vector((0.0, 0.55, 0.0)), 0.16, 1.1, SLATE, 0.0)


@asset
def SM_Chapel_Floors():
    """Every floor in the chapel's frame: the nave's flagstones; the chancel two steps up, broken through where the bell
    went down and open over the crypt stair, with balustrades; a step down through the vestry door; the vestry, the
    passage, the porch and its step, the cloister's walks round the garth (paving)."""
    mb, col = MB("SM_Chapel_Floors"), MB("SM_Chapel_Floors_COL")
    r = rng_for("floors")
    slab(mb, -NAVE_HALF - T, NAVE_HALF + T, 0.0, ARCH_Z1, 0.0, FLAG, 0.35, col)
    bx, bz, br = BELL_HOLE
    bell = (bx - br, bx + br, bz - br, bz + br)
    slab(mb, -CH_HALF - CH_T, CH_HALF + CH_T, ARCH_Z1, CH_Z1, CH_FLOOR, FLAG, CH_FLOOR - CRYPT_TOP, col, holes=(STAIR, bell))
    half_disc(mb, CH_Z1, APSE_R + 0.45, CH_FLOOR, FLAG, True, col=col)
    stair_blocks(mb, col, -2.65, 2.65, ARCH_Z1 - 0.62, 0.0, CH_FLOOR / 2, 0.31, 2, 1, FLAG)
    # broken flagstones along the bell's hole, pitched down into it
    for k in range(16):
        e, t = k // 4, (k % 4 + 0.5) / 4 + r.uniform(-0.08, 0.08)
        edge = [((bell[0] + (bell[1] - bell[0]) * t, bell[2]), (0, 1)), ((bell[1], bell[2] + (bell[3] - bell[2]) * t), (-1, 0)),
                ((bell[1] - (bell[1] - bell[0]) * t, bell[3]), (0, -1)), ((bell[0], bell[3] - (bell[3] - bell[2]) * t), (1, 0))][e]
        (px, pz), (ix, iz) = edge
        pitch = r.uniform(10, 28)
        yaw = math.degrees(math.atan2(ix, iz))
        mb.box((0.0, 0.0, 0.0), (r.uniform(0.4, 0.62), 0.12, r.uniform(0.35, 0.5)), FLAG, bevel=0.015,
               m=trs((px + ix * 0.12, CH_FLOOR - 0.06, pz + iz * 0.12), (pitch, yaw, r.uniform(-6, 6))))
    # balustrades along the stair well's open side and its far end
    sx0, sx1, sz0, sz1 = STAIR
    balustrade(mb, col, (sx1 + 0.08, sz0 + 0.1), (sx1 + 0.08, sz1 + 0.08), CH_FLOOR)
    balustrade(mb, col, (sx0 + 0.05, sz1 + 0.08), (sx1 + 0.08, sz1 + 0.08), CH_FLOOR)
    # the vestry door's step: the chancel floor runs through the doorway, then one step down into the vestry
    mb.box((CH_HALF + CH_T + 0.18, CH_FLOOR / 4, VESTRY_DOOR_Z), (0.36, CH_FLOOR / 2, 1.6), FLAG, faces=("+y", "+x", "+z", "-z"))
    col.box((CH_HALF + CH_T + 0.18, CH_FLOOR / 4, VESTRY_DOOR_Z), (0.36, CH_FLOOR / 2, 1.6), FLAG)
    vx0, vx1, vz0, vz1 = VESTRY
    slab(mb, vx0, vx1 + T, vz0 - T, vz1 + T, 0.0, FLAG, 0.35, col)
    px0, px1, pz0, pz1 = PASSAGE
    slab(mb, px0, px1 + T, pz0, pz1, 0.0, PAVE, 0.35, col)
    slab(mb, PORCH[0], PORCH[1], PORCH[2], 0.0, 0.0, PAVE, 0.35, col, edges=("-z",))
    mb.box((0.0, -0.21, PORCH[2] - 0.2), (PORCH[1] - PORCH[0] - 0.4, 0.18, 0.4), PAVE, bevel=0.02)
    col.box((0.0, -0.21, PORCH[2] - 0.2), (PORCH[1] - PORCH[0] - 0.4, 0.18, 0.4), PAVE)
    cx0, cx1, cz0, cz1 = CLOISTER
    gx0, gx1, gz0, gz1 = GARTH
    for (a, b, c, d, e) in ((cx0, gx0, cz0 - T, cz1, "+x"), (gx1, cx1 + T, cz0 - T, cz1 + T, "-x"), (gx0, gx1, cz0 - T, gz0, "+z"),
                            (gx0, gx1, gz1, cz1 + T, "-z")):
        slab(mb, a, b, c, d, 0.0, PAVE, 0.35, col, edges=(e,))
    loose_flags(mb, r, -NAVE_HALF, NAVE_HALF, NAVE_Z0 + 1.0, NAVE_Z1 - 1.0, 0.0, 9)
    loose_flags(mb, r, cx0, gx0, cz0 + 1, cz1 - 1, 0.0, 4, PAVE)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_ChancelArch():
    """The wall between the nave and the chancel (z 20.9 to 21.8) with the chancel arch, 5.2 m wide and about 7 m to the
    apex, two orders of moulding on each face; the wall stands over it to 8-9.6 m, broken where the tower came down. Its
    chancel face goes down to the crypt's ceiling."""
    mb, col = MB("SM_Chapel_ChancelArch"), MB("SM_Chapel_ChancelArch_COL")
    arch = Opening(0.0, 5.2, 0.0, 4.0, 0.62, seg=12)
    half = NAVE_HALF + T
    top = clear_of(ragged_top(7.9, 9.6, -half, half, 23, 0.6), [arch])
    m = trs((0.0, 0.0, ARCH_Z0), (0, 180, 0))      # interior face toward the nave (-z), the exterior on the chancel's side
    d = ARCH_Z1 - ARCH_Z0
    wall(mb, -half, half, top, [arch], 0.0, z_in=0.0, z_out=-d, base=CRYPT_TOP, m=m)
    for g, out in ((0.18, 0.12), (0.36, 0.08)):
        h = arch.grow(g)
        hood_mould(mb, h, 0.0, 1, out=out, w=0.16, m=m)
        hood_mould(mb, h, -d, -1, out=out, w=0.16, m=m)
    wall_col(col, -half, half, top, [arch], z_in=0.0, z_out=-d, base=CRYPT_TOP, m=m)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_Apse():
    """The apse closing the chancel: a half round of wall (inside radius 3 m, 1 m thick) with three narrow lights, ragged
    at the top, whose inside carries on down to close the crypt's east end."""
    mb, col = MB("SM_Chapel_Apse"), MB("SM_Chapel_Apse_COL")
    seg = 21
    r_in, r_out = APSE_R, APSE_R + CH_T
    top = ragged_top(5.0, 7.4, 0.0, seg, 31, 1.0)
    lo, hi = 3.0, 4.7
    foot = GROUND - 0.6

    def at(a, r, y):
        return (math.cos(a) * r, y, CH_Z1 + math.sin(a) * r)

    for i in range(seg):
        a0, a1 = math.pi * i / seg, math.pi * (i + 1) / seg
        am = (a0 + a1) / 2
        n_in = (-math.cos(am), 0.0, -math.sin(am))
        n_out = (math.cos(am), 0.0, math.sin(am))
        t0, t1 = top(i), top(i + 1)
        window = i in (4, 10, 16)
        spans = [(CRYPT_FLOOR, lo, lo), (hi, t0, t1)] if window else [(CRYPT_FLOOR, t0, t1)]
        for (yb, ya, yc) in spans:
            mb.poly([at(a0, r_in, yb), at(a1, r_in, yb), at(a1, r_in, yc), at(a0, r_in, ya)], ASHLAR, normal_u=n_in)
            ob = max(yb, foot)
            mb.poly([at(a0, r_out, ob), at(a0, r_out, ya), at(a1, r_out, yc), at(a1, r_out, ob)], ASHLAR, normal_u=n_out)
        mb.poly([at(a0, r_in, t0), at(a0, r_out, t0), at(a1, r_out, t1), at(a1, r_in, t1)], GROWTH, normal_u=(0, 1, 0))
        if window:
            tangent = Vector(at(a1, r_in, 0)) - Vector(at(a0, r_in, 0))
            tangent.normalize()
            mb.poly([at(a0, r_in, lo), at(a0, r_out, lo), at(a1, r_out, lo), at(a1, r_in, lo)], GROWTH, normal_u=(0, 1, 0))
            mb.poly([at(a0, r_in, hi), at(a1, r_in, hi), at(a1, r_out, hi), at(a0, r_out, hi)], ASHLAR, normal_u=(0, -1, 0))
            mb.poly([at(a0, r_in, lo), at(a0, r_in, hi), at(a0, r_out, hi), at(a0, r_out, lo)], ASHLAR, normal_u=tuple(tangent))
            mb.poly([at(a1, r_in, lo), at(a1, r_out, lo), at(a1, r_out, hi), at(a1, r_in, hi)], ASHLAR, normal_u=tuple(-tangent))
        # the plinth band outside
        rp = r_out + 0.14
        mb.poly([at(a0, rp, foot), at(a1, rp, foot), at(a1, rp, 0.45), at(a0, rp, 0.45)], SLATE, normal_u=n_out)
        mb.poly([at(a0, r_out, 0.55), at(a0, rp, 0.45), at(a1, rp, 0.45), at(a1, r_out, 0.55)], GROWTH, normal_u=(n_out[0] * 0.6, 1.0, n_out[2] * 0.6))
        h = top(i + 0.5)
        c = Vector(at(am, (r_in + r_out) / 2, (h + CRYPT_FLOOR) / 2))
        chord = (Vector(at(a1, r_out, 0)) - Vector(at(a0, r_out, 0))).length
        col.box((0.0, 0.0, 0.0), (chord + 0.12, h - CRYPT_FLOOR, CH_T), ASHLAR, m=trs(tuple(c), (0, -(math.degrees(am) + 90), 0)))
    for a in (0.0, math.pi):
        t = top(0 if a == 0.0 else seg)
        mb.poly([at(a, r_in, CRYPT_FLOOR), at(a, r_out, foot), at(a, r_out, t), at(a, r_in, t)], ASHLAR, normal_u=(0, 0, -1))
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_Crypt():
    """The crypt under the chancel: slate floor and walls, the stair coming down along the south wall, transverse ribs on
    two squat round piers carrying the stone ceiling (the chancel floor's underside, broken open over the stair and where
    the bell came through), niches in the walls; the apse's inside closes the east end."""
    mb, col = MB("SM_Chapel_Crypt"), MB("SM_Chapel_Crypt_COL")
    x0, x1, z0, z1 = -CH_HALF, CH_HALF, ARCH_Z1, CH_Z1
    y0, y1 = CRYPT_FLOOR, CRYPT_TOP
    sx0, sx1, sz0, sz1 = STAIR
    bx, bz, br = BELL_HOLE
    holes = (STAIR, (bx - br, bx + br, bz - br, bz + br))
    # floor and walls
    mb.poly([(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)], SLATE, normal_u=(0, 1, 0))
    half_disc(mb, CH_Z1, APSE_R + 0.05, y0, SLATE, True)
    col.box((0.0, y0 - 0.15, (z0 + CH_Z1 + APSE_R) / 2), (x1 - x0 + 0.2, 0.3, CH_Z1 + APSE_R - z0), SLATE)
    for (p, q, n) in (((x0, z0), (x1, z0), (0, 0, 1)), ((x1, z0), (x1, z1), (-1, 0, 0)), ((x0, z1), (x0, z0), (1, 0, 0))):
        mb.poly([(p[0], y0, p[1]), (q[0], y0, q[1]), (q[0], y1, q[1]), (p[0], y1, p[1])], SLATE, normal_u=n)
    col.box((x0 - 0.3, (y0 + y1) / 2, (z0 + z1) / 2), (0.6, y1 - y0, z1 - z0), SLATE)
    col.box((x1 + 0.3, (y0 + y1) / 2, (z0 + z1) / 2), (0.6, y1 - y0, z1 - z0), SLATE)
    col.box((0.0, (y0 + y1) / 2, z0 - 0.3), (x1 - x0, y1 - y0, 0.6), SLATE)
    # the ceiling round the holes (their edges belong to the chancel floor)
    xs = sorted({x0, x1} | {v for h in holes for v in (h[0], h[1])})
    zs = sorted({z0, z1} | {v for h in holes for v in (h[2], h[3])})
    for a, b in zip(xs[:-1], xs[1:]):
        for c, d in zip(zs[:-1], zs[1:]):
            mx, mz = (a + b) / 2, (c + d) / 2
            if b - a < 1e-4 or d - c < 1e-4 or any(h[0] <= mx <= h[1] and h[2] <= mz <= h[3] for h in holes):
                continue
            mb.poly([(a, y1, c), (a, y1, d), (b, y1, d), (b, y1, c)], SLATE, normal_u=(0, -1, 0))
    half_disc(mb, CH_Z1, APSE_R + 0.05, y1, SLATE, False)
    # the stair: 14 risers down from the chancel floor along +z, its first block back against the crypt's west wall
    n = 14
    rise, run = (CH_FLOOR - y0) / n, (sz1 - sz0) / n
    for i in range(n - 1):
        ytop = CH_FLOOR - rise * (i + 1)
        za, zb = (z0 if i == 0 else sz0 + run * i), sz0 + run * (i + 1)
        mb.box(((sx0 + sx1) / 2, (ytop + y0) / 2, (za + zb) / 2), (sx1 - sx0, ytop - y0, zb - za), SLATE, faces=("+y", "+z", "+x"))
        col.box(((sx0 + sx1) / 2, (ytop + y0) / 2, (za + zb) / 2), (sx1 - sx0, ytop - y0, zb - za), SLATE)
    # squat piers down the middle carrying transverse ribs (broken off at the holes) and a spine rib
    for zc in (z0 + 2.4, z0 + 5.4):
        mb.lathe([(0.32, y0), (0.38, y0 + 0.12), (0.3, y0 + 0.22), (0.27, y1 - 0.75), (0.34, y1 - 0.55), (0.46, y1 - 0.42), (0.46, y1 - 0.36)],
                 SLATE, segments=16, m=trs((0.0, 0, zc)))
        mb.box((0.0, y1 - 0.3, zc), (1.0, 0.12, 1.0), SLATE, bevel=0.02)
        col.box((0.0, (y0 + y1) / 2, zc), (0.62, y1 - y0, 0.62), SLATE)
        cuts = [(h[0], h[1]) for h in holes if h[2] - 0.21 < zc < h[3] + 0.21] + [(-0.5, 0.5)]
        for a, b in spans_without(x0, x1, cuts):
            if b - a > 0.25:
                mb.box(((a + b) / 2, y1 - 0.18, zc), (b - a, 0.36, 0.42), SLATE, bevel=0.02)
    mb.box((0.0, y1 - 0.18, (z0 + z1) / 2), (0.42, 0.36, z1 - z0 - 0.1), SLATE, bevel=0.02)
    # niches in the side walls: dark recesses with a shelf, the bones long gone to silt
    for zc in (z0 + 1.2, z0 + 4.0, z0 + 6.8):
        for s in (-1, 1):
            if s < 0 and sz0 - 0.6 < zc < sz1 + 0.6:
                continue
            xw = s * CH_HALF
            mb.box((xw - s * 0.015, y0 + 1.1, zc), (0.03, 1.3, 0.9), BLACK, faces=("-x" if s > 0 else "+x",))
            mb.box((xw - s * 0.1, y0 + 0.44, zc), (0.2, 0.06, 1.0), SLATE, bevel=0.01)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_Porch():
    """The porch before the west door: two side walls with stone benches along them and an outer pointed arch, the roof
    fallen in."""
    mb, col = MB("SM_Chapel_Porch"), MB("SM_Chapel_Porch_COL")
    x0, x1, z0, z1 = PORCH
    t = 0.5
    zi = z0 + t
    wall_run(mb, col, (x0 + t, zi), (x0 + t, z1), (1, 0), ragged_top(2.6, 3.8, 0.0, z1 - zi, 49, 0.4), thick=t, sill_course=False,
             base=GROUND - 0.3, outside_details=False)
    wall_run(mb, col, (x1 - t, zi), (x1 - t, z1), (-1, 0), ragged_top(2.6, 3.8, 0.0, z1 - zi, 51, 0.4), thick=t, sill_course=False,
             base=GROUND - 0.3, outside_details=False)
    wall_run(mb, col, (x0, zi), (x1, zi), (0, 1), ragged_top(3.4, 4.6, 0.0, x1 - x0, 57, 0.5), [doorway((x1 - x0) / 2, w=3.0, spring=2.2, k=0.8)],
             thick=t, sill_course=False, base=GROUND - 0.3, outside_details=False)
    for s, x in ((-1, x0 + t), (1, x1 - t)):
        bench = (x - s * 0.22, 0.22, (zi + z1) / 2)
        mb.box(bench, (0.44, 0.44, z1 - zi - 0.1), SLATE, bevel=0.03)
        col.box(bench, (0.44, 0.44, z1 - zi - 0.1), SLATE)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_Path():
    """The way up from the quay to the porch (chapel frame, z from -18 to -3.8): big paving stones, some tilted, some gone,
    half under silt."""
    mb = MB("SM_Chapel_Path")
    r = rng_for("path")
    z = -18.0
    while z < PORCH[2] - 0.6:
        x = -1.6
        dz = r.uniform(0.7, 1.1)
        while x < 1.6:
            dx = r.uniform(0.6, 1.05)
            if r.random() > 0.12:
                tilt = (r.uniform(-4, 4), r.uniform(-6, 6), r.uniform(-4, 4))
                mb.box((0.0, 0.0, 0.0), (dx - 0.06, 0.2, dz - 0.06), PAVE, bevel=0.025,
                       m=trs((x + dx / 2 + r.uniform(-0.04, 0.04), GROUND - 0.06 + r.uniform(-0.03, 0.03), z + dz / 2), tilt))
            x += dx
        z += dz
    return [mb.build()]


@asset
def SM_Chapel_Guideline():
    """The guideline the Perseverance's divers rigged (chapel frame): iron stakes with a brass tag from the quay up the
    path, through the porch and up the nave's aisle to the chancel step, a rope sagging between them, cut at the end. It
    catches a lamp, and it leads back out."""
    mb = MB("SM_Chapel_Guideline")
    stakes = [(-0.9, -22.6), (-0.8, -18.8), (-0.9, -14.6), (-1.0, -10.4), (-0.9, -6.4), (-0.6, -2.6), (-0.35, 1.6), (-0.4, 5.6),
              (-0.35, 9.6), (-0.4, 13.6), (-0.35, 17.4), (-0.3, 20.1)]
    tops = []
    for i, (x, z) in enumerate(stakes):
        ground = 0.0 if z > PORCH[2] or z < -18.0 else GROUND
        h = 0.95 if i > 0 else 0.7
        mb.cylinder((x, ground - 0.3, z), (x, ground + h, z), 0.012, RUST, segments=6)
        mb.torus((x, ground + h, z), (0, 0, 1), 0.025, 0.006, RUST, seg_major=8, seg_minor=4)
        mb.box((x + 0.04, ground + h - 0.12, z), (0.06, 0.09, 0.004), BRASS)
        tops.append(Vector((x, ground + h, z)))
    for a, b in zip(tops[:-1], tops[1:]):
        pts = []
        for k in range(9):
            t = k / 8
            p = a.lerp(b, t)
            p.y -= 0.22 * math.sin(math.pi * t) * ((b - a).length / 4.0)
            pts.append(tuple(p))
        mb.tube(pts, 0.009, BLACK, segments=5)
    end = tops[-1]
    mb.tube([tuple(end), tuple(end + Vector((0.2, -0.6, 0.35))), tuple(end + Vector((0.35, -0.9, 0.7)))], 0.009, BLACK, segments=5)
    return [mb.build()]


# ----------------------------------------------------------------------------------------------------------------------
# furniture and props (base centre, facing +Z)
# ----------------------------------------------------------------------------------------------------------------------

def pew(mb, length, broken=False):
    """A pew: a seat on standards with carved poppyhead ends, a panelled back, a kneeler rail. Broken, it has snapped in
    two and the halves have sagged together at the break."""
    seat_y, depth, back = 0.45, 0.42, 0.95
    if broken:
        parts = [((-length / 2, -0.25), trs((-length / 2, 0.0, 0.0), (0.0, 8.0, -14.0)) @ trs((length / 2, 0.0, 0.0))),
                 ((0.15, length / 2), trs((length / 2, 0.0, 0.0), (6.0, -4.0, 9.0)) @ trs((-length / 2, 0.0, 0.0)))]
    else:
        parts = [((-length / 2, length / 2), blib.IDENTITY)]
    for (a, b), m in parts:
        mb.box(((a + b) / 2, seat_y, 0.0), (b - a, 0.05, depth), WOOD, bevel=0.01, m=m)
        mb.box(((a + b) / 2, seat_y + back / 2, -depth / 2 + 0.03), (b - a, back - 0.05, 0.04), WOOD, bevel=0.008, m=m)
        mb.box(((a + b) / 2, seat_y + back - 0.04, -depth / 2 + 0.03), (b - a, 0.07, 0.07), WOOD, bevel=0.012, m=m)
        mb.box(((a + b) / 2, 0.12, depth / 2 - 0.05), (b - a, 0.05, 0.12), WOOD, bevel=0.01, m=m)
    outline = [(-depth / 2 - 0.02, 0.0), (depth / 2, 0.0), (depth / 2, 0.62), (depth / 2 - 0.12, 0.7), (-depth / 2 + 0.06, seat_y + back - 0.2),
               (-depth / 2 + 0.02, seat_y + back + 0.1), (-depth / 2 - 0.06, seat_y + back + 0.18), (-depth / 2 - 0.1, seat_y + back)]
    for i, x in enumerate((-length / 2, length / 2)):
        m = parts[min(i, len(parts) - 1)][1]
        mb.prism(outline, 0.06, WOOD, m=m @ trs((x + 0.03, 0.0, 0.0), (0, -90, 0)))
        mb.lathe([(0.04, seat_y + back + 0.12), (0.07, seat_y + back + 0.17), (0.05, seat_y + back + 0.25), (0.0, seat_y + back + 0.29)], WOOD, segments=8,
                 m=m @ trs((x, 0.0, -depth / 2 - 0.02)))
    if not broken:
        mb.box((0.0, seat_y / 2, -0.05), (0.07, seat_y, 0.3), WOOD)


@asset
def SM_Chapel_Pew():
    mb, col = MB("SM_Chapel_Pew"), MB("SM_Chapel_Pew_COL")
    pew(mb, 3.2)
    col.box((0.0, 0.5, -0.05), (3.3, 1.0, 0.5), WOOD)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_PewBroken():
    mb, col = MB("SM_Chapel_PewBroken"), MB("SM_Chapel_PewBroken_COL")
    pew(mb, 3.2, broken=True)
    col.box((-0.9, 0.4, 0.0), (1.4, 0.8, 0.5), WOOD)
    col.box((0.9, 0.4, 0.0), (1.4, 0.8, 0.5), WOOD)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_Altar():
    """The high altar: a block of slate with blind arcading on its front, the mensa slab overhanging with five
    consecration crosses cut in it, a step under it; a brass cross fallen across the top."""
    mb, col = MB("SM_Chapel_Altar"), MB("SM_Chapel_Altar_COL")
    w, d, h = 2.2, 0.95, 1.0
    top = 0.16 + h
    mb.box((0.0, 0.08, 0.0), (w + 0.9, 0.16, d + 0.9), SLATE, bevel=0.02)
    mb.box((0.0, 0.16 + (h - 0.12) / 2, 0.0), (w, h - 0.12, d), SLATE, faces=("+x", "-x", "+z", "-z"))
    mb.box((0.0, top - 0.06, 0.0), (w + 0.16, 0.12, d + 0.12), SLATE, faces=("-y", "+z", "-z", "+x", "-x"))
    mb.poly([(-(w + 0.16) / 2, top, -(d + 0.12) / 2), (-(w + 0.16) / 2, top, (d + 0.12) / 2), ((w + 0.16) / 2, top, (d + 0.12) / 2),
             ((w + 0.16) / 2, top, -(d + 0.12) / 2)], SLATE, normal_u=(0, 1, 0))
    for i in range(5):
        a = Opening(-w / 2 + 0.24 + i * (w - 0.48) / 4, 0.32, 0.28, 0.66, 1.0, seg=4)
        path = [(a.xr, 0.24, d / 2)] + [(px, py, d / 2) for px, py in a.outline()[2:]] + [(a.xl, 0.24, d / 2)]
        mb.sweep([(-0.02, 0.0), (0.02, 0.0), (0.02, 0.025), (-0.02, 0.025)], path, SLATE, up=(0, 0, 1))
    for (x, z) in ((0.0, 0.0), (-w / 2 + 0.2, -d / 2 + 0.18), (w / 2 - 0.2, -d / 2 + 0.18), (-w / 2 + 0.2, d / 2 - 0.18), (w / 2 - 0.2, d / 2 - 0.18)):
        mb.box((x, top + 0.003, z), (0.12, 0.006, 0.02), BLACK, faces=("+y",))
        mb.box((x, top + 0.003, z), (0.02, 0.006, 0.12), BLACK, faces=("+y",))
    m = trs((0.15, top + 0.03, 0.05), (90, 0, 28))
    mb.box((0.0, 0.0, 0.0), (0.05, 0.9, 0.05), BRASS, bevel=0.008, m=m)
    mb.box((0.0, 0.22, 0.0), (0.42, 0.05, 0.05), BRASS, bevel=0.008, m=m)
    col.box((0.0, top / 2, 0.0), (w + 0.2, top, d + 0.2), SLATE)
    col.box((0.0, 0.08, 0.0), (w + 0.9, 0.16, d + 0.9), SLATE)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_Font():
    """The font inside the door: an octagonal bowl on a clustered stem and a stepped octagonal base, its cover gone."""
    mb, col = MB("SM_Chapel_Font"), MB("SM_Chapel_Font_COL")
    mb.lathe([(0.0, 0.0), (0.82, 0.0), (0.82, 0.16), (0.64, 0.16), (0.64, 0.3), (0.0, 0.3)], SLATE, segments=8, a0=math.pi / 8)
    mb.lathe([(0.0, 0.3), (0.26, 0.3), (0.22, 0.4), (0.2, 0.75), (0.28, 0.82), (0.52, 0.88), (0.55, 1.2), (0.47, 1.22), (0.44, 1.0), (0.0, 0.98)],
             SLATE, segments=8, a0=math.pi / 8, mats=[SLATE] * 6 + [GROWTH, SLATE, SLATE])
    for i in range(4):
        a = math.pi / 4 + i * math.pi / 2
        mb.cylinder((0.24 * math.cos(a), 0.32, 0.24 * math.sin(a)), (0.24 * math.cos(a), 0.86, 0.24 * math.sin(a)), 0.05, SLATE, segments=8)
    col.box((0.0, 0.62, 0.0), (1.1, 1.24, 1.1), SLATE)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_Lectern():
    """The lectern's brass column on its tripod of lion's feet, snapped off at the top where the eagle stood (the eagle
    is the chapel's heavy salvage)."""
    mb, col = MB("SM_Chapel_Lectern"), MB("SM_Chapel_Lectern_COL")
    mb.lathe([(0.0, 0.22), (0.16, 0.22), (0.18, 0.27), (0.1, 0.32), (0.07, 0.36), (0.06, 0.62), (0.085, 0.66), (0.06, 0.7), (0.05, 1.18),
              (0.07, 1.22), (0.052, 1.26), (0.04, 1.3), (0.0, 1.31)], BRASS, segments=16, mats=[VERD, VERD] + [BRASS] * 10)
    for i in range(3):
        a = 2 * math.pi * i / 3
        d = Vector((math.cos(a), 0, math.sin(a)))
        pts = [d * 0.12 + Vector((0, 0.27, 0)), d * 0.3 + Vector((0, 0.15, 0)), d * 0.42 + Vector((0, 0.06, 0))]
        mb.tube([tuple(p) for p in pts], 0.035, BRASS, segments=8)
        foot = d * 0.45
        mb.lathe([(0.0, 0.0), (0.07, 0.0), (0.08, 0.04), (0.05, 0.09), (0.0, 0.1)], VERD, segments=10, m=trs((foot.x, 0, foot.z)))
    for i in range(6):                                  # the snapped stem's jagged teeth, leaning out
        a = 2 * math.pi * i / 6
        mb.box((0.0, 0.03, 0.0), (0.03, 0.06, 0.02), BRASS, m=trs((0.034 * math.cos(a), 1.3, 0.034 * math.sin(a)), (0, -math.degrees(a), 18)))
    col.box((0.0, 0.66, 0.0), (0.3, 1.32, 0.3), BRASS)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_RoodScreen():
    """The rood screen across the chancel arch (x from -2.6 to 2.6, its face toward the nave at +Z): a solid dado of
    panels, open tracery bays above under a beam, and the doorway in the middle. One end bay has fallen."""
    mb, col = MB("SM_Chapel_RoodScreen"), MB("SM_Chapel_RoodScreen_COL")
    H, dado = 3.1, 1.15
    standing = [(-2.6, -1.65), (-1.65, -0.75), (0.75, 1.65)]
    for (a, b) in standing:
        mb.box(((a + b) / 2, dado / 2, 0.0), (b - a, dado, 0.07), WOOD, bevel=0.01)
        for k in range(3):
            x = a + (b - a) * (k + 0.5) / 3
            mb.box((x, dado * 0.55, 0.045), ((b - a) / 3 - 0.08, dado * 0.7, 0.02), WOOD, bevel=0.005)
        mb.box(((a + b) / 2, dado + 0.04, 0.0), (b - a, 0.08, 0.12), WOOD, bevel=0.01)
        for x in (a, b):
            mb.box((x, H / 2, 0.0), (0.12, H, 0.14), WOOD, bevel=0.015)
        for k in range(1, 3):
            x = a + (b - a) * k / 3
            mb.box((x, (dado + H - 0.5) / 2, 0.0), (0.05, H - 0.5 - dado, 0.06), WOOD)
        for k in range(3):
            xa, xb = a + (b - a) * k / 3, a + (b - a) * (k + 1) / 3
            arc = Opening((xa + xb) / 2, xb - xa - 0.04, 0.0, H - 0.95, 1.0, seg=5)
            mb.sweep([(-0.02, -0.03), (0.02, -0.03), (0.02, 0.03), (-0.02, 0.03)], [(px, py, 0.0) for px, py in arc.outline()[2:]], WOOD, up=(0, 0, 1))
    mb.box((-0.6, H - 0.12, 0.0), (4.0, 0.24, 0.22), WOOD, bevel=0.02)
    door = Opening(0.0, 1.5, 0.0, 2.1, 1.0, seg=6)
    mb.sweep([(-0.04, -0.05), (0.04, -0.05), (0.04, 0.05), (-0.04, 0.05)], [(px, py, 0.0) for px, py in door.outline()[2:]], WOOD, up=(0, 0, 1))
    # Collides as it is drawn (milestone 4, pass 1, R1-1): the solid dado, which stops a diver and the figures' walking
    # mesh, the posts and the beam. The tracery above the dado is open, so the Congregation's light test sees through it
    # as the eye does (each bay used to collide as a solid box 3.1 m high).
    for (a, b) in standing:
        col.box(((a + b) / 2, (dado + 0.08) / 2, 0.0), (b - a, dado + 0.08, 0.15), WOOD)
        for x in (a, b):
            col.box((x, H / 2, 0.0), (0.12, H, 0.15), WOOD)
    col.box((-0.6, H - 0.12, 0.0), (4.0, 0.24, 0.22), WOOD)
    return [mb.build(), col.build(weighted=False)]


def cowl(mb, base, tip, radius=0.12):
    """A habit's cowl: a flattened cone from the back of the hood down the back, from `base` to `tip` (both on the
    figure's centre line, in its +y/+z plane)."""
    dy, dz = tip[1] - base[1], tip[2] - base[2]
    length = math.hypot(dy, dz)
    tilt = math.degrees(math.atan2(dz, dy))
    prof = [(0.0, 0.0), (radius, 0.02), (radius * 0.9, 0.4), (radius * 0.5, 0.78), (0.0, 1.0)]
    mb.lathe([(r, h * length) for r, h in prof], SLATE, segments=10, m=trs(base, (tilt, 0, 0), (1.3, 1.0, 0.75)))


def figure(mb, kneel, hood_tilt=12.0, reach=False):
    """A hooded figure in a heavy habit, carved in the chapel's dark stone: the robe, the hood with a black hollow for a
    face and its cowl down the back, the sleeves meeting over joined hands; silt at the hem. Kneeling, the
    robe pools forward over the knees, the back bows a little from the hips and the soles show behind the hem (pass 2:
    one turned robe under a round hood, both capped with growth, read from behind as a cairn of two stones; a growth
    patch on the crown alone read as a skullcap)."""
    if kneel:
        # The robe over the folded legs: longer than it is wide, the knees forward, silt where the hem meets the floor.
        mb.lathe([(0.0, 0.0), (0.32, 0.0), (0.34, 0.035), (0.31, 0.12), (0.27, 0.26), (0.22, 0.4), (0.0, 0.44)], SLATE, segments=16,
                 mats=[SLATE, SILT, SLATE, SLATE, SLATE, SLATE], m=trs((0, 0, 0.03), (0, 0, 0), (1.0, 1.0, 1.15)))
        # The upper body, bowed 8 degrees from the hips.
        mb.lathe([(0.0, 0.0), (0.23, 0.0), (0.25, 0.14), (0.25, 0.3), (0.23, 0.42), (0.19, 0.5), (0.11, 0.56), (0.0, 0.58)], SLATE,
                 segments=16, m=trs((0.0, 0.36, -0.05), (8.0, 0, 0), (1.0, 1.0, 0.74)))
        head = (0.0, 1.02, 0.11)
        for s in (-1, 1):
            mb.tube([(s * 0.22, 0.8, 0.01), (s * 0.24, 0.64, 0.1), (s * 0.09, 0.7, 0.24)], 0.075, SLATE, segments=8)
            # The soles behind the hem, heels up.
            mb.box((0, 0, 0), (0.085, 0.07, 0.2), SLATE, m=trs((s * 0.09, 0.04, -0.38), (12.0, 0, 0)), bevel=0.015)
        mb.box((0, 0, 0), (0.1, 0.16, 0.08), SLATE, m=trs((0.0, 0.74, 0.23), (15.0, 0, 0)), bevel=0.02)
        cowl(mb, (0.0, 0.99, -0.12), (0.0, 0.7, -0.19))
    elif reach:
        # Milestone 4: a live figure caught close to its quarry. The same habit leaning in from the hips, the head thrust
        # forward under the hood, both sleeves out at chest height with the hands bared, fingers spread and hooked.
        chest, shoulders = 1.2, 1.4
        lean = 7.0
        prof = [(0.0, 0.0), (0.36, 0.0), (0.4, 0.05), (0.33, 0.3), (0.27, 0.7), (0.24, 0.95), (0.22, chest), (0.24, shoulders - 0.08), (0.21, shoulders),
                (0.0, shoulders + 0.03)]
        mb.lathe(prof, SLATE, segments=16, mats=[SLATE, SILT] + [SLATE] * (len(prof) - 3), m=trs((0, 0, 0), (lean, 0, 0), (1.0, 1.0, 0.82)))
        fwd = math.sin(math.radians(lean))
        head = (0.0, 1.57, 0.03 + 1.57 * fwd + 0.05)
        for s in (-1, 1):
            sh = (s * 0.21, shoulders - 0.06, shoulders * fwd)
            elbow = (s * 0.23, chest - 0.04, 0.24 + chest * fwd)
            wrist = (s * 0.17, chest + 0.02, 0.5 + chest * fwd)
            mb.tube([sh, elbow, wrist], 0.08, SLATE, segments=8)
            # The cuff's wide mouth, then the bare hand: a palm turned down and in, four hooked fingers and a thumb.
            mb.tube([wrist, (wrist[0] - s * 0.005, wrist[1] + 0.002, wrist[2] + 0.04)], 0.095, SLATE, segments=8)
            palm = (wrist[0] - s * 0.01, wrist[1] - 0.005, wrist[2] + 0.11)
            mb.box((0, 0, 0), (0.085, 0.03, 0.1), SLATE, m=trs(palm, (8.0, 0, s * -12.0)), bevel=0.01)
            for k in range(4):
                fx = palm[0] + (k - 1.5) * 0.021 - s * 0.006
                knuckle = (fx, palm[1] - 0.005, palm[2] + 0.055)
                mid = (fx + (k - 1.5) * 0.004, palm[1] - 0.03, palm[2] + 0.1)
                tipp = (fx + (k - 1.5) * 0.006, palm[1] - 0.075, palm[2] + 0.11)
                mb.tube([knuckle, mid, tipp], 0.0105 - 0.0008 * abs(k - 1.5), SLATE, segments=6)
            th0 = (palm[0] + s * 0.045, palm[1] - 0.01, palm[2] + 0.0)
            mb.tube([th0, (th0[0] + s * 0.02, th0[1] - 0.03, th0[2] + 0.05), (th0[0] + s * 0.005, th0[1] - 0.06, th0[2] + 0.075)], 0.012, SLATE, segments=6)
        cowl(mb, (0.0, 1.53, -0.14 + 1.53 * fwd), (0.0, 1.24, -0.2 + 1.24 * fwd))
    else:
        chest, shoulders = 1.22, 1.42
        prof = [(0.0, 0.0), (0.36, 0.0), (0.4, 0.05), (0.33, 0.3), (0.27, 0.7), (0.24, 0.95), (0.22, chest), (0.24, shoulders - 0.08), (0.21, shoulders),
                (0.0, shoulders + 0.03)]
        mb.lathe(prof, SLATE, segments=16, mats=[SLATE, SILT] + [SLATE] * (len(prof) - 3), m=trs((0, 0, 0), (0, 0, 0), (1.0, 1.0, 0.82)))
        head = (0.0, 1.6, 0.03)
        for s in (-1, 1):
            mb.tube([(s * 0.21, shoulders - 0.06, 0.0), (s * 0.22, chest - 0.08, 0.08), (s * 0.08, chest - 0.02, 0.2)], 0.075, SLATE, segments=8)
        mb.box((0.0, chest + 0.02, 0.22), (0.1, 0.14, 0.08), SLATE, bevel=0.02)
        cowl(mb, (0.0, 1.56, -0.14), (0.0, 1.26, -0.2))
    hm = trs(head, (hood_tilt, 0, 0))
    mb.lathe([(0.0, -0.14), (0.17, -0.12), (0.2, 0.0), (0.17, 0.12), (0.1, 0.2), (0.0, 0.23)], SLATE, segments=14, m=hm)
    # The face: a dark oval set back inside the hood's raised rim (milestone 4, pass 1, P1-4: a black box standing proud of
    # the hood read as a screen close up). The dark oval's front is just proud of the hood (inside it, the hood would hide
    # it); the thick oval rim stands 4-5 cm further out, so the face reads as a hollow in the cowl.
    face = hm @ trs((0.0, -0.02, 0.17), (0, 0, 0), (0.9, 1.5, 1.0))
    mb.cylinder((0, 0, 0), (0, 0, 0.035), 0.084, BLACK, segments=18, m=face)
    mb.ring((0, 0, 0.045), (0, 0, 1), 0.104, 0.08, 0.05, SLATE, segments=18, m=face)


@asset
def SM_Chapel_Figure():
    mb, col = MB("SM_Chapel_Figure"), MB("SM_Chapel_Figure_COL")
    figure(mb, False)
    col.box((0.0, 0.85, 0.0), (0.7, 1.7, 0.6), SLATE)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_FigureReach():
    """Milestone 4: a live figure of the Congregation as the lamp finds it within reach, leaning in, hands out."""
    mb, col = MB("SM_Chapel_FigureReach"), MB("SM_Chapel_FigureReach_COL")
    figure(mb, False, hood_tilt=22.0, reach=True)
    col.box((0.0, 0.85, 0.1), (0.7, 1.7, 0.8), SLATE)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_FigureKneel():
    mb, col = MB("SM_Chapel_FigureKneel"), MB("SM_Chapel_FigureKneel_COL")
    figure(mb, True, hood_tilt=24.0)
    col.box((0.0, 0.6, -0.05), (0.8, 1.2, 0.86), SLATE)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_Bell():
    """The great bell, fallen through the chancel floor into the crypt: bronze, 1.5 m across at the lip, lying on its
    shoulder, its crown and canons, inscription bands, a crack up from the lip; the snapped headstock beside it. The
    ruin's heart, later (the bell's mechanics are a later milestone's)."""
    mb, col = MB("SM_Chapel_Bell"), MB("SM_Chapel_Bell_COL")
    # Traversed from the inside of the crown, down the inside to the lip and up the outside, so the lathe's normals face
    # out (pass 1: the other way round the bell was inside out, its black inside showing through).
    prof = [(0.0, 1.24), (0.33, 1.2), (0.39, 1.05), (0.41, 0.8), (0.45, 0.55), (0.54, 0.3), (0.62, 0.1), (0.66, 0.02), (0.74, 0.0),
            (0.76, 0.03), (0.74, 0.1), (0.66, 0.26), (0.56, 0.5), (0.5, 0.75), (0.47, 1.0), (0.44, 1.18), (0.36, 1.28), (0.2, 1.32), (0.0, 1.32)]
    bell_m = trs((0.0, 0.62, 0.0), (0, 0, 72)) @ trs((0.0, -0.66, 0.0))
    mb.lathe(prof, VERD, segments=28, m=bell_m, mats=[BLACK] * 7 + [BRASS, BRASS] + [VERD] * 9)
    for y, rr in ((0.95, 0.49), (1.08, 0.47), (0.33, 0.64)):
        mb.torus((0.0, y, 0.0), (0, 1, 0), rr, 0.012, VERD, seg_major=28, seg_minor=4, m=bell_m)
    for i in range(4):
        a = 2 * math.pi * i / 4
        mb.torus((0.12 * math.cos(a), 1.42, 0.12 * math.sin(a)), (math.sin(a), 0, -math.cos(a)), 0.09, 0.03, VERD, seg_major=10, seg_minor=5, m=bell_m)
    mb.cylinder((0.0, 1.3, 0.0), (0.0, 1.52, 0.0), 0.06, VERD, segments=10, m=bell_m)
    mb.box((0.66, 0.25, 0.0), (0.02, 0.5, 0.05), BLACK, m=bell_m @ trs((0, 0, 0), (0, 0, -14)))
    hm = trs((-0.9, 0.18, 0.55), (0, 32, 6))
    mb.box((0.0, 0.0, 0.0), (1.8, 0.3, 0.32), WOOD, bevel=0.03, m=hm)
    for x in (-0.4, 0.4):
        mb.box((x, 0.0, 0.0), (0.08, 0.34, 0.36), RUST, m=hm)
    col.box((0.0, 0.62, 0.0), (1.4, 1.25, 1.5), VERD)
    col.box((0.0, 0.0, 0.0), (1.8, 0.3, 0.32), WOOD, m=hm)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_Tomb():
    """A table tomb: a slate chest with quatrefoil panels, its lid carved with a recumbent effigy, hands joined, feet on a
    hound."""
    mb, col = MB("SM_Chapel_Tomb"), MB("SM_Chapel_Tomb_COL")
    w, d, h = 0.95, 2.2, 0.85
    mb.box((0.0, h / 2, 0.0), (w, h, d), SLATE, bevel=0.015)
    mb.box((0.0, h + 0.06, 0.0), (w + 0.1, 0.12, d + 0.1), SLATE, bevel=0.02)
    for s in (-1, 1):
        for k in range(3):
            z = -d / 2 + d * (k + 0.5) / 3
            for a in range(4):
                ang = math.pi / 2 * a
                mb.cylinder((s * (w / 2 + 0.005), h * 0.5 + 0.09 * math.sin(ang), z + 0.09 * math.cos(ang)),
                            (s * (w / 2 - 0.01), h * 0.5 + 0.09 * math.sin(ang), z + 0.09 * math.cos(ang)), 0.075, BLACK, segments=8)
    em = trs((0.0, h + 0.12, 0.0))
    mb.lathe([(0.0, -0.9), (0.14, -0.86), (0.2, -0.5), (0.22, 0.1), (0.24, 0.45), (0.18, 0.62), (0.11, 0.66), (0.12, 0.8), (0.0, 0.84)], SLATE, segments=12,
             m=em @ trs((0, 0, 0), (90, 0, 0), (1.0, 1.0, 0.55)), mats=[SLATE] * 6 + [GROWTH, GROWTH])
    mb.box((0.0, 0.14, -0.15), (0.09, 0.12, 0.08), SLATE, bevel=0.02, m=em)
    mb.box((0.0, 0.06, 0.95), (0.3, 0.14, 0.24), SLATE, bevel=0.04, m=em)
    col.box((0.0, (h + 0.25) / 2, 0.0), (w + 0.1, h + 0.25, d + 0.1), SLATE)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_Press():
    """A vestment press: a tall oak cupboard with two doors, one hanging open on a broken hinge, shelves inside."""
    mb, col = MB("SM_Chapel_Press"), MB("SM_Chapel_Press_COL")
    w, d, h = 1.9, 0.6, 2.2
    mb.box((0.0, h / 2, -d / 2 + 0.03), (w, h, 0.05), WOOD, bevel=0.008)
    for s in (-1, 1):
        mb.box((s * (w / 2 - 0.03), h / 2, 0.0), (0.06, h, d), WOOD, bevel=0.01)
    mb.box((0.0, h - 0.04, 0.0), (w + 0.08, 0.08, d + 0.06), WOOD, bevel=0.015)
    mb.box((0.0, 0.06, 0.0), (w, 0.12, d), WOOD, bevel=0.01)
    for y in (0.75, 1.35, 1.85):
        mb.box((0.0, y, 0.0), (w - 0.1, 0.04, d - 0.06), WOOD)
    mb.box((-w / 4, h / 2, d / 2 - 0.02), (w / 2 - 0.04, h - 0.2, 0.04), WOOD, bevel=0.008)
    m = trs((w / 2, 0.0, d / 2), (0, 72, 4)) @ trs((-w / 4, 0, 0))
    mb.box((0.0, h / 2 - 0.05, 0.0), (w / 2 - 0.04, h - 0.3, 0.04), WOOD, bevel=0.008, m=m)
    col.box((0.0, h / 2, 0.0), (w, h, d), WOOD)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_Chest():
    """An iron-bound chest, its lid prised up."""
    mb, col = MB("SM_Chapel_Chest"), MB("SM_Chapel_Chest_COL")
    w, d, h = 1.2, 0.6, 0.55
    mb.box((0.0, h / 2, 0.0), (w, h, d), WOOD, bevel=0.012)
    for x in (-0.4, 0.0, 0.4):
        mb.box((x, h / 2, 0.0), (0.06, h + 0.01, d + 0.01), RUST)
    mb.box((0.0, 0.05, d / 2), (w, 0.1, d), WOOD, bevel=0.012, m=trs((0.0, h, -d / 2), (-32, 0, 0)))
    col.box((0.0, h / 2, 0.0), (w, h, d), WOOD)
    return [mb.build(), col.build(weighted=False)]


def rubble(name, seed, count, spread, height):
    """A heap of fallen ashlar: dressed blocks at all angles, sunk in a mound of silt."""
    r = random.Random(seed)
    mb, col = MB(name), MB(name + "_COL")
    for _ in range(count):
        rr = spread * math.sqrt(r.random())
        a = r.uniform(0, 2 * math.pi)
        y = height * (1 - rr / spread) * r.uniform(0.4, 1.0)
        mat = ASHLAR if r.random() < 0.8 else SLATE
        mb.box((0.0, 0.0, 0.0), (r.uniform(0.3, 0.7), r.uniform(0.22, 0.4), r.uniform(0.25, 0.55)), mat, bevel=0.03,
               m=trs((rr * math.cos(a), y, rr * math.sin(a)), (r.uniform(-35, 35), r.uniform(0, 360), r.uniform(-35, 35))))
    mb.lathe([(0.0, -0.1), (spread * 0.95, -0.1), (spread * 0.7, height * 0.25), (spread * 0.3, height * 0.55), (0.0, height * 0.6)], SILT, segments=12)
    col.lathe([(0.0, -0.1), (spread * 0.9, -0.1), (spread * 0.5, height * 0.4), (0.0, height * 0.65)], SILT, segments=8)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_Rubble_0():
    return rubble("SM_Chapel_Rubble_0", 3, 26, 1.6, 0.9)


@asset
def SM_Chapel_Rubble_1():
    return rubble("SM_Chapel_Rubble_1", 5, 40, 2.4, 1.4)


@asset
def SM_Chapel_Rubble_2():
    return rubble("SM_Chapel_Rubble_2", 8, 16, 1.1, 0.6)


@asset
def SM_Chapel_SiltDrift():
    """A drift of silt banked against a wall (the wall on z=0 behind it, the drift running out to +Z), its far edge just
    under the ground it is set on."""
    mb = MB("SM_Chapel_SiltDrift")
    n, m = 12, 6

    def hgt(x, z):
        return 0.6 * (1 - z / 1.4) ** 1.6 * (0.75 + 0.25 * math.sin(x * 2.1 + 0.6)) - 0.05

    for i in range(n):
        for j in range(m):
            x0, x1 = -2.0 + 4.0 * i / n, -2.0 + 4.0 * (i + 1) / n
            z0, z1 = 1.4 * j / m, 1.4 * (j + 1) / m
            mb.poly([(x0, hgt(x0, z0), z0), (x1, hgt(x1, z0), z0), (x1, hgt(x1, z1), z1), (x0, hgt(x0, z1), z1)], SILT, normal_u=(0, 1, 0.3))
    return [mb.build()]


@asset
def SM_Chapel_Well():
    """The cloister well in the middle of the garth: a round stone curb and the stumps of its winding frame."""
    mb, col = MB("SM_Chapel_Well"), MB("SM_Chapel_Well_COL")
    mb.lathe([(0.62, -0.2), (0.78, -0.2), (0.78, 0.7), (0.74, 0.76), (0.66, 0.76), (0.62, 0.7), (0.62, -0.2)], ASHLAR, segments=24,
             mats=[ASHLAR, ASHLAR, GROWTH, GROWTH, ASHLAR, ASHLAR])
    mb.lathe([(0.0, -0.1), (0.62, -0.1)], BLACK, segments=24)
    for s in (-1, 1):
        mb.box((s * 0.7, 1.0, 0.0), (0.14, 1.6 if s < 0 else 0.9, 0.14), WOOD, bevel=0.015, m=trs((0, 0, 0), (0, 0, 4 * s)))
    col.lathe([(0.0, -0.2), (0.8, -0.2), (0.8, 0.76), (0.0, 0.76)], ASHLAR, segments=12)
    return [mb.build(), col.build(weighted=False)]


# ----------------------------------------------------------------------------------------------------------------------
# the quay (quay frame: origin on the deck's top at the berth's edge, x out over the berth, z along the quay)
# ----------------------------------------------------------------------------------------------------------------------
QUAY_W, QUAY_L, QUAY_DROP = 6.0, 32.0, 7.6


@asset
def SM_Chapel_Quay():
    """The old quay: a mass of dark slate ashlar 6 m wide and 32 m long whose face drops 7.6 m into the berth, buttressed,
    a coping of big stones along the edge, a paved deck, iron bollards. At z 0.3, where the moored boat's outer hatch
    lies, an iron landing stage reaches out to the hull, its grating flush with the deck."""
    mb, col = MB("SM_Chapel_Quay"), MB("SM_Chapel_Quay_COL")
    r = rng_for("quay")
    z0, z1 = -QUAY_L / 2, QUAY_L / 2
    mb.poly([(0.0, -QUAY_DROP, z0), (0.0, -QUAY_DROP, z1), (0.0, 0.0, z1), (0.0, 0.0, z0)], SLATE, normal_u=(1, 0, 0))
    for z in (-12.0, -4.5, 5.5, 12.0):
        mb.box((0.35, -QUAY_DROP / 2 - 0.25, z), (0.7, QUAY_DROP - 0.5, 1.2), SLATE, bevel=0.04)
    for z, nz in ((z0, -1), (z1, 1)):
        mb.poly([(-QUAY_W, -QUAY_DROP, z), (0.0, -QUAY_DROP, z), (0.0, 0.0, z), (-QUAY_W, 0.0, z)], SLATE, normal_u=(0, 0, nz))
    mb.poly([(-QUAY_W, -0.6, z0), (-QUAY_W, -0.6, z1), (-QUAY_W, -0.02, z1), (-QUAY_W, -0.02, z0)], SLATE, normal_u=(-1, 0, 0))
    mb.poly([(-QUAY_W, -0.02, z0), (-0.7, -0.02, z0), (-0.7, -0.02, z1), (-QUAY_W, -0.02, z1)], PAVE, normal_u=(0, 1, 0))
    z = z0
    while z < z1 - 0.2:
        dz = min(r.uniform(0.9, 1.6), z1 - z)
        mb.box((-0.36, -0.04, z + dz / 2), (0.72, 0.12, dz - 0.04), SLATE, bevel=0.03)
        z += dz
    for z in (z0 + 0.36, z1 - 0.36):
        mb.box((-QUAY_W / 2, -0.04, z), (QUAY_W, 0.12, 0.72), SLATE, bevel=0.03)
    for z in (-13.0, -6.0, 7.0):
        mb.lathe([(0.0, 0.0), (0.2, 0.0), (0.16, 0.08), (0.13, 0.42), (0.19, 0.5), (0.2, 0.58), (0.0, 0.6)], RUST, segments=14, m=trs((-0.55, 0.0, z)))
        col.box((-0.55, 0.3, z), (0.4, 0.6, 0.4), RUST)
    col.box((-QUAY_W / 2, -QUAY_DROP / 2, 0.0), (QUAY_W, QUAY_DROP, QUAY_L), SLATE)
    # the landing stage at the hatch: iron grating on brackets, flush with the deck
    lz0, lz1, lx1 = -0.65, 1.25, 0.66
    mb.box((lx1 / 2, -0.025, (lz0 + lz1) / 2), (lx1 + 0.02, 0.05, lz1 - lz0), GRATE, faces=("+y", "-y"))
    for zz in (lz0, lz1):
        mb.box((lx1 / 2, -0.06, zz), (lx1 + 0.04, 0.1, 0.06), RUST)
        mb.box((0.16, -0.5, zz), (0.08, 0.8, 0.06), RUST)
    col.box((lx1 / 2, -0.05, (lz0 + lz1) / 2), (lx1, 0.1, lz1 - lz0), GRATE)
    return [mb.build(), col.build(weighted=False)]


@asset
def SM_Chapel_Collar():
    """The mooring collar: an iron ring the height of a man on a squat stone block at the quay's north end, the old
    anchor chain running from it down into the berth; and the guide lamp's mast 6.5 m south of it, an iron pole with a
    lamp housing leaning out over the berth (its lens is a separate object, GuideLens, that the collar lights)."""
    mb, col = MB("SM_Chapel_Collar"), MB("SM_Chapel_Collar_COL")
    mb.box((-0.6, 0.45, 0.0), (1.1, 0.9, 1.1), SLATE, bevel=0.05)
    mb.box((-0.6, 0.91, 0.0), (0.9, 0.0, 0.9), GROWTH, faces=("+y",))
    mb.box((-0.1, 0.55, 0.0), (0.14, 0.34, 0.34), RUST, bevel=0.02)
    mb.torus((0.22, 0.55, 0.0), (0, 0, 1), 0.42, 0.075, RUST, seg_major=28, seg_minor=8)
    links = [Vector((0.6, 0.3, 0.0)), Vector((1.0, -1.4, 0.4)), Vector((1.3, -3.6, 0.9)), Vector((1.5, -6.0, 1.2))]
    for a, b in zip(links[:-1], links[1:]):
        steps_n = int((b - a).length / 0.18)
        d = (b - a).normalized()
        for k in range(steps_n):
            p = a.lerp(b, k / steps_n)
            m = Matrix.Translation(p) @ Matrix.Rotation(math.atan2(d.x, -d.y), 4, "Z") @ Matrix.Rotation(math.pi / 2 * (k % 2), 4, "Y")
            mb.torus((0.0, 0.0, 0.0), (1, 0, 0), 0.07, 0.022, RUST, seg_major=10, seg_minor=5, m=m @ trs((0, 0, 0), (0, 0, 0), (1.0, 1.6, 1.0)))
    mz = -6.5
    mb.cylinder((-0.6, 0.0, mz), (-0.45, 5.2, mz), 0.08, RUST, segments=10)
    mb.box((-0.6, 0.1, mz), (0.5, 0.2, 0.5), SLATE, bevel=0.03)
    mb.box((-0.2, 5.25, mz), (0.7, 0.08, 0.12), RUST)
    mb.lathe([(0.0, 0.0), (0.2, 0.0), (0.22, 0.05), (0.2, 0.3), (0.12, 0.38), (0.0, 0.4)], RUST, segments=14, m=trs((0.15, 5.0, mz)))
    col.box((-0.6, 0.45, 0.0), (1.1, 0.9, 1.1), SLATE)
    col.box((-0.55, 2.6, mz), (0.3, 5.2, 0.3), RUST)
    lens = MB("GuideLens")
    lens.lathe([(0.0, -0.02), (0.17, -0.02), (0.15, 0.04), (0.0, 0.06)], LENS, segments=14)
    lens_obj = lens.build(weighted=False)
    blib.set_unity_transform(lens_obj, trs((0.15, 4.98, mz)))
    return [mb.build(), col.build(weighted=False), lens_obj]


# ----------------------------------------------------------------------------------------------------------------------

NO_LOD = {"SM_Chapel_Guideline", "SM_Chapel_Lectern", "SM_Chapel_Chest", "SM_Chapel_SiltDrift", "SM_Chapel_Path"}


def main():
    blib.reset_scene()
    wanted = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    for name, fn in BUILT.items():
        if wanted and name not in wanted:
            continue
        root, render = with_lods(name, fn(), lod=name not in NO_LOD)
        blib.export_fbx(os.path.join(OUT, name + ".fbx"), [root])
        print(f"ASSET {name} tris={[blib.tri_count([o]) for o in render]}")
    if not wanted:
        blib.save_blend("Chapel")


main()
