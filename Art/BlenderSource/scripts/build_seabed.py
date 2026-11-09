"""Seabed around Hadal Rest Station: a chunked silt terrain (100 m chunks, 4 m grid) that holds the station's legs on a
shallow plateau at -24 m and falls away north toward the chapel ruin (-60 m at z 420) and west toward the foundry, with
sand ripples, low ridges and scattered boulders. Plus rock meshes for scattering in Unity (pass D3): five rocks about
2 m across and three boulders about 10 m across, built at true size so the scanned texture keeps its scale. Each is
noise-displaced, cut by fracture planes, banded with strata, with marine growth on the faces that look up, and has
three LODs (children named *_LOD0..2, which Unity turns into an LODGroup).

Run: blender -b --factory-startup -P build_seabed.py [-- rocks]   ("rocks" rebuilds only the rocks)
Outputs: Assets/Art/Environment/SM_Env_Seabed.fbx (one object per chunk), SM_Env_Rock_0..4.fbx, SM_Env_RockBig_0..2.fbx,
Art/BlenderSource/Seabed.blend
"""
import math
import os
import random
import sys

import bpy
import numpy as np
from mathutils import Vector, noise

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blib  # noqa: E402
import texlib  # noqa: E402
from blib import MB  # noqa: E402

OUT = os.path.join(blib.ROOT, "Assets", "Art", "Environment")
X0, X1, Z0, Z1 = -480.0, 320.0, -260.0, 740.0
CHUNK = 100.0
STEP = 4.0
# Far seabed (playtest LV-004): coarse 200 m chunks at a 16 m grid round the detailed area, out to the foundry and the
# trench cathedral (20 m grid), with skirts that hide the cracks where they meet the 4 m chunks.
FX0, FX1, FZ0, FZ1 = X0 - 400.0, X1 + 800.0, Z0 - 200.0, Z1 + 1400.0
FAR_CHUNK = 200.0
FAR_STEP = 20.0   # divides FAR_CHUNK: no gaps between far chunks
FOUNDRY, CATHEDRAL = (-520.0, 780.0), (900.0, 1850.0)
SILT, ROCK, GROWTH = "M_Env_Silt", "M_Env_Rock", "M_Env_RockGrowth"
ROCK_LODS = (1.0, 0.3, 0.1)       # triangle ratio per LOD

# Noise fields sampled bilinearly (periodic, so no seams anywhere).
_N = 512
_large = texlib.fbm(_N, beta=3.2, seed=21) * 2 - 1
_mid = texlib.fbm(_N, beta=2.4, seed=22) * 2 - 1
_ridge = 1 - np.abs(texlib.fbm(_N, beta=2.8, seed=23) * 2 - 1)
_ripple = texlib.fbm(_N, beta=1.6, seed=24, aspect=(1.0, 6.0)) * 2 - 1


def sample(field, x, z, scale):
    u = (x / scale) % 1.0 * (_N - 1)
    v = (z / scale) % 1.0 * (_N - 1)
    i, j = int(u), int(v)
    fu, fv = u - i, v - j
    i1, j1 = (i + 1) % _N, (j + 1) % _N
    a = field[j, i] * (1 - fu) + field[j, i1] * fu
    b = field[j1, i] * (1 - fu) + field[j1, i1] * fu
    return a * (1 - fv) + b * fv


def smoothstep(e0, e1, x):
    t = min(1.0, max(0.0, (x - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)


# The Sunken Chapel's site (milestone 2). A level terrace on the lip of the shelf for the drowned seminary, its quay wall
# on the east side with the berth below it, and the shelf edge falling away north and east to 140 m (the map's maximum
# depth). The terrain has a hole under the chancel for the crypt: the chancel's floor covers it and its walls' outer faces
# stand on the hole's edges. ChapelBuilder.cs places the chapel on these same numbers (its Site constants); change both
# together.
CHAPEL_TERRACE = (-4.0, 60.0, 398.0, 448.0)     # x0, x1, z0, z1: the level ground, quay deck included
CHAPEL_Y = -61.0                                # its height (about 101 m down)
CHAPEL_DEEP = -100.0                            # the foot of the shelf edge (140 m down)
CHAPEL_HOLES = [(8.0, 16.0, 412.0, 420.0)]       # x0, x1, z0, z1 of grid cells left out (the crypt under the chancel)
CHAPEL_BERTH = (398.0, 434.0)                    # z0, z1: the berth at full depth, the quay's length (z 400-432) and 2 m beyond
BERTH_RAMP = 16.0                                # past each end the berth's floor rises over this (about 19 deg, 28 at most)


def _outside(x, z, rect):
    """Signed distance from a point to a rectangle's edge (negative inside), and the offsets past its east and north
    edges (0 inside or on the other sides)."""
    x0, x1, z0, z1 = rect
    dx, dz = max(x0 - x, 0.0, x - x1), max(z0 - z, 0.0, z - z1)
    inside = -min(x - x0, x1 - x, z - z0, z1 - z)
    return (math.hypot(dx, dz) if dx > 0 or dz > 0 else inside), max(0.0, x - x1), max(0.0, z - z1)


def chapel_site(x, z, natural):
    """The site's height at (x, z) blended into the natural seabed: the terrace level, the drop past its east and north
    edges (steep under the quay wall, then about 32 degrees down to the deep), and the plain seabed again beyond. Weight 1
    on the site, 0 far from it."""
    d, east, north = _outside(x, z, CHAPEL_TERRACE)
    if d > 230.0:
        return natural
    # Under the quay wall (the last metres of the terrace and just past it) the ground falls 7 m at once: the berth. It
    # runs the quay's length, and past each end its floor rises in a ramp onto the shelf's east slope, 1-2.5 m below the
    # terrace, which a diver walks up (about 32 degrees). Improvement pass 1: it used to run 86 m with a cliff at each
    # end, so a diver who stepped off the quay had no way back up.
    open_drop = 0.62 * max(east, north)
    ramp = min(1.0, max(0.0, 1.0 - max(CHAPEL_BERTH[0] - z, z - CHAPEL_BERTH[1], 0.0) / BERTH_RAMP))
    quay = max(0.0, x - (CHAPEL_TERRACE[1] - 0.5))
    drop = open_drop
    if quay > 0.0 and ramp > 0.0:
        berth = min(7.0, quay * 3.2) + 0.62 * max(0.0, east - 2.2) + 0.62 * north
        drop = open_drop + (berth - open_drop) * smoothstep(0.0, 1.0, ramp)
    site = max(CHAPEL_DEEP, CHAPEL_Y - drop)
    # Rubble and talus on the slopes, silt ripples on the level ground.
    site += sample(_mid, x, z, 37.0) * (0.12 + 1.4 * smoothstep(1.0, 12.0, drop))
    # Weight: level ground blends back into the natural slope within about 40 m; the drop side holds out to the deep
    # and blends further out.
    flat_w = 1.0 - smoothstep(6.0, 45.0, d)
    drop_w = 1.0 - smoothstep(90.0, 220.0, d)
    w = flat_w + (drop_w - flat_w) * smoothstep(0.0, 6.0, drop)
    return natural + (site - natural) * w


def height(x, z):
    # Plateau under the station, then slopes: north toward the chapel, west toward the foundry.
    station = math.hypot(x + 2.0, z + 2.0)
    flat = 1.0 - smoothstep(40.0, 110.0, station)
    y = -24.4
    y -= max(0.0, z - 60.0) * (36.0 / 360.0)
    y -= max(0.0, -x - 90.0) * 0.16
    y -= max(0.0, x - 120.0) * 0.06
    # the foundry's basin (about 260 m down) and the cathedral's trench (about 640 m down)
    y -= 55.0 * (1.0 - smoothstep(0.0, 160.0, math.hypot(x - FOUNDRY[0], z - FOUNDRY[1])))
    y -= 350.0 * (1.0 - smoothstep(0.0, 260.0, math.hypot(x - CATHEDRAL[0], z - CATHEDRAL[1])))
    rough = 0.25 + 0.75 * (1.0 - flat)
    y += sample(_large, x, z, 520.0) * 9.0 * rough
    y += sample(_mid, x, z, 160.0) * 2.5 * rough
    y += (sample(_ridge, x, z, 230.0) ** 3) * 7.0 * (1.0 - flat)
    y += sample(_ripple, x, z, 40.0) * 0.25
    # Pin the plateau to the station's leg footings (-24.2) so the legs stand in the silt, not above it.
    pin = 1.0 - smoothstep(26.0, 60.0, station)
    return chapel_site(x, z, y + (-24.05 - y) * 0.9 * pin)


def build_chunk(cx, cz):
    """Chunk (cx, cz) covering [cx, cx+CHUNK) x [cz, cz+CHUNK), with vertex normals from the height field."""
    n = int(CHUNK / STEP)
    verts, uvs, faces = [], [], []
    for j in range(n + 1):
        for i in range(n + 1):
            x, z = cx + i * STEP, cz + j * STEP
            verts.append((x, height(x, z), z))
            uvs.append((x / 8.0, z / 8.0))
    for j in range(n):
        for i in range(n):
            x, z = cx + (i + 0.5) * STEP, cz + (j + 0.5) * STEP
            if any(h[0] < x < h[1] and h[2] < z < h[3] for h in CHAPEL_HOLES):
                continue
            a = j * (n + 1) + i
            # Unity-space CCW seen from above (+Y) is (a, a+row, a+1) given x right / z forward in a left-handed frame.
            faces.append((a, a + n + 1, a + n + 2, a + 1))
    name = f"Seabed_{int((cx - X0) // CHUNK)}_{int((cz - Z0) // CHUNK)}"
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([blib.u2b(v) for v in verts], [], faces)
    mesh.validate()
    uv = mesh.uv_layers.new(name="UVMap")
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            uv.data[li].uv = uvs[mesh.loops[li].vertex_index]
    for poly in mesh.polygons:
        poly.use_smooth = True
    mesh.update()
    # Ensure the surface faces up (Blender +Z == Unity +Y).
    if sum(p.normal.z for p in mesh.polygons) < 0:
        for poly in mesh.polygons:
            poly.flip()
        mesh.update()
    mesh.materials.append(blib.material(SILT))
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def build_far_chunk(cx, cz):
    """Coarse chunk (cx, cz) covering [cx, cx+FAR_CHUNK) x [cz, cz+FAR_CHUNK), plus 4 m skirts on its edges."""
    n = int(FAR_CHUNK / FAR_STEP)
    verts, uvs, faces = [], [], []
    for j in range(n + 1):
        for i in range(n + 1):
            x, z = cx + i * FAR_STEP, cz + j * FAR_STEP
            verts.append((x, height(x, z), z))
            uvs.append((x / 8.0, z / 8.0))
    for j in range(n):
        for i in range(n):
            a = j * (n + 1) + i
            faces.append((a, a + n + 1, a + n + 2, a + 1))
    # skirts: each border edge drops a 4 m curtain
    border = ([(i, 0) for i in range(n + 1)], [(n, j) for j in range(n + 1)], [(i, n) for i in range(n, -1, -1)], [(0, j) for j in range(n, -1, -1)])
    for edge in border:
        base = len(verts)
        for (i, j) in edge:
            x, y, z = verts[j * (n + 1) + i]
            verts.append((x, y - 4.0, z))
            uvs.append((x / 8.0, (z - 4.0) / 8.0))
        for k in range(len(edge) - 1):
            (i0, j0), (i1, j1) = edge[k], edge[k + 1]
            a, b = j0 * (n + 1) + i0, j1 * (n + 1) + i1
            faces.append((a, b, base + k + 1, base + k))
    name = f"SeabedFar_{int((cx - FX0) // FAR_CHUNK)}_{int((cz - FZ0) // FAR_CHUNK)}"
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([blib.u2b(v) for v in verts], [], faces)
    mesh.validate()
    uv = mesh.uv_layers.new(name="UVMap")
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            uv.data[li].uv = uvs[mesh.loops[li].vertex_index]
    for poly in mesh.polygons:
        poly.use_smooth = True
    mesh.update()
    top = [p for p in mesh.polygons if abs(p.normal.z) > 0.2]
    if sum(p.normal.z for p in top) < 0:
        for poly in mesh.polygons:
            poly.flip()
        mesh.update()
    mesh.materials.append(blib.material(SILT))
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def rock_points(index, radius):
    """Unity-space vertices and triangles of rock `index` (radius in metres): lumpy noise, 4-7 fracture planes that cut
    flat faces, strata banding along a tilted bedding axis, and a flattened base that sits in the silt (pivot at the
    base centre)."""
    rnd = random.Random(100 + index)
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=5, radius=1.0)
    ico = bpy.context.active_object
    pts = [v.co.copy() for v in ico.data.vertices]
    tris = [tuple(p.vertices) for p in ico.data.polygons]
    bpy.data.objects.remove(ico, do_unlink=True)
    stretch = Vector((rnd.uniform(0.9, 1.5), rnd.uniform(0.55, 1.1), rnd.uniform(0.75, 1.25)))
    off = Vector((rnd.uniform(0, 50), rnd.uniform(0, 50), rnd.uniform(0, 50)))
    planes = []
    for _ in range(rnd.choice((2, 4, 6, 8))):           # rounded river stones to blocky talus
        n = Vector((rnd.uniform(-1, 1), rnd.uniform(-0.4, 1.0), rnd.uniform(-1, 1))).normalized()
        planes.append((n, rnd.uniform(0.66, 0.86)))
    bedding = Vector((rnd.uniform(-0.35, 0.35), 1.0, rnd.uniform(-0.35, 0.35))).normalized()
    out = []
    for p in pts:
        n = p.normalized()
        d = 1.0 + 0.22 * noise.fractal(n * 1.1 + off, 1.0, 2.0, 4) + 0.05 * noise.noise(n * 5.0 + off)
        q = n * d
        for pn, dist in planes:
            over = q.dot(pn) - dist
            if over > 0:
                q -= pn * (over * 0.93)                     # pulled almost flat onto the fracture
        band = q.dot(bedding)
        q += n * (0.018 * math.sin(band * 26.0 + off.x) + 0.008 * math.sin(band * 61.0 + off.y))
        q = Vector((q.x * stretch.x, q.z * stretch.y, q.y * stretch.z))   # Blender (x, y, z) -> Unity-ish ordering
        if q.y < -0.25:
            q.y = -0.25 + (q.y + 0.25) * 0.15                                 # flat-ish base that sits in the silt
        out.append(((q.x) * radius, (q.y + 0.25) * radius, q.z * radius))
    return out, tris, off


def build_rock(name, index, radius):
    """Rock root (empty at the base centre) with LOD0..2 children. Faces looking up get the growth material."""
    pts, tris, off = rock_points(index, radius)
    mb = MB(name + "_LOD0")
    centre = Vector((0, 0.4 * radius, 0))
    P = [Vector(p) for p in pts]
    face_n = []
    vert_n = [Vector((0, 0, 0)) for _ in P]
    for t in tris:
        a, b, c = (P[i] for i in t)
        normal = (b - a).cross(c - a)
        if normal.dot((a + b + c) / 3.0 - centre) < 0:
            normal = -normal
        face_n.append(normal)
        for i in t:
            vert_n[i] += normal
    # Growth weight per vertex: faces that look up, broken into patches by low-frequency noise; a triangle grows only
    # when all three corners do, so the patches have clean (if angular) edges instead of speckle.
    grow_v = [vn.normalized().y + 0.45 * noise.fractal(p * (0.8 / radius) + off, 1.0, 2.0, 2) > 0.78 for vn, p in zip(vert_n, P)]
    for t, normal in zip(tris, face_n):
        grow = all(grow_v[i] for i in t)
        mb.poly([tuple(P[i]) for i in t], GROWTH if grow else ROCK, normal_u=tuple(normal.normalized()))
    root = blib.empty(name)
    lod0 = mb.build(smooth_angle=48.0, parent=root)
    lods = [lod0]
    for i, ratio in enumerate(ROCK_LODS[1:], start=1):
        o = lod0.copy()
        o.data = lod0.data.copy()
        o.name = f"{name}_LOD{i}"
        o.data.name = o.name
        bpy.context.scene.collection.objects.link(o)
        for mod in list(o.modifiers):
            o.modifiers.remove(mod)
        dec = o.modifiers.new("Decimate", "DECIMATE")
        dec.ratio = ratio
        dec.use_collapse_triangulate = True
        wn = o.modifiers.new("WeightedNormal", "WEIGHTED_NORMAL")
        wn.keep_sharp = True
        wn.weight = 50
        o.parent = root
        lods.append(o)
    return root, lods


def build_rocks(preview=False):
    built = []
    for i in range(5):
        root, lods = build_rock(f"SM_Env_Rock_{i}", i, 1.0)
        blib.export_fbx(os.path.join(OUT, f"SM_Env_Rock_{i}.fbx"), [root])
        print(f"ROCK {root.name} tris={[blib.tri_count([o]) for o in lods]}")
        built.append(lods)
    for i in range(3):
        root, lods = build_rock(f"SM_Env_RockBig_{i}", 10 + i, 5.0)
        blib.export_fbx(os.path.join(OUT, f"SM_Env_RockBig_{i}.fbx"), [root])
        print(f"ROCK {root.name} tris={[blib.tri_count([o]) for o in lods]}")
        built.append(lods)
    if preview:
        # One still per rock and LOD (LOD0 and LOD2) with everything else hidden.
        meshes = [o for lods in built for o in lods]
        for lods in built:
            for o in (lods[0], lods[2]):
                for m in meshes:
                    m.hide_render = m is not o
                blib.render_preview(os.path.join(blib.PREVIEW_DIR, f"rock_{o.name}.png"), [o], size=(480, 360), view=(1.0, 0.55, 1.1), lens=50, margin=1.05)
        for m in meshes:
            m.hide_render = False


def main():
    blib.reset_scene()
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if "rocks" in args:
        build_rocks(preview="preview" in args)
        return
    root = blib.empty("SM_Env_Seabed")
    chunks = []
    cz = Z0
    while cz < Z1 - 1e-3:
        cx = X0
        while cx < X1 - 1e-3:
            o = build_chunk(cx, cz)
            o.parent = root
            chunks.append(o)
            cx += CHUNK
        cz += CHUNK
    far = []
    cz = FZ0
    while cz < FZ1 - 1e-3:
        cx = FX0
        while cx < FX1 - 1e-3:
            inside = X0 <= cx and cx + FAR_CHUNK <= X1 and Z0 <= cz and cz + FAR_CHUNK <= Z1
            if not inside:
                o = build_far_chunk(cx, cz)
                o.parent = root
                far.append(o)
            cx += FAR_CHUNK
        cz += FAR_CHUNK
    chunks += far
    print(f"SEABED chunks={len(chunks)} (far {len(far)}) tris={blib.tri_count(chunks)} height@station={height(0, 0):.2f} @chapel={height(30, 420):.2f} "
          f"@foundry={height(*FOUNDRY):.2f} @cathedral={height(*CATHEDRAL):.2f}")
    blib.export_fbx(os.path.join(OUT, "SM_Env_Seabed.fbx"), [root])
    build_rocks()
    blib.save_blend("Seabed")


main()
