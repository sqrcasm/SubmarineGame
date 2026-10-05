"""Seabed around Hadal Rest Station: a chunked silt terrain (100 m chunks, 4 m grid) that holds the station's legs on a
shallow plateau at -24 m and falls away north toward the chapel ruin (-60 m at z 420) and west toward the foundry, with
sand ripples, low ridges and scattered boulders. Plus five displaced rock meshes for scattering in Unity.

Run: blender -b --factory-startup -P build_seabed.py
Outputs: Assets/Art/Environment/SM_Env_Seabed.fbx (one object per chunk), SM_Env_Rock_0..4.fbx, Art/BlenderSource/Seabed.blend
"""
import math
import os
import random
import sys

import bpy
import numpy as np
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blib  # noqa: E402
import texlib  # noqa: E402
from blib import MB  # noqa: E402

OUT = os.path.join(blib.ROOT, "Assets", "Art", "Environment")
X0, X1, Z0, Z1 = -480.0, 320.0, -260.0, 740.0
CHUNK = 100.0
STEP = 4.0
SILT, ROCK = "M_Env_Silt", "M_Env_Rock"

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


def height(x, z):
    # Plateau under the station, then slopes: north toward the chapel, west toward the foundry.
    station = math.hypot(x + 2.0, z + 2.0)
    flat = 1.0 - smoothstep(40.0, 110.0, station)
    y = -24.4
    y -= max(0.0, z - 60.0) * (36.0 / 360.0)
    y -= max(0.0, -x - 90.0) * 0.16
    y -= max(0.0, x - 120.0) * 0.06
    # chapel bowl at (30, 420)
    d = math.hypot(x - 30.0, z - 420.0)
    y -= 6.0 * (1.0 - smoothstep(0.0, 70.0, d))
    rough = 0.25 + 0.75 * (1.0 - flat)
    y += sample(_large, x, z, 520.0) * 9.0 * rough
    y += sample(_mid, x, z, 160.0) * 2.5 * rough
    y += (sample(_ridge, x, z, 230.0) ** 3) * 7.0 * (1.0 - flat)
    y += sample(_ripple, x, z, 40.0) * 0.25
    # Pin the plateau to the station's leg footings (-24.2) so the legs stand in the silt, not above it.
    pin = 1.0 - smoothstep(26.0, 60.0, station)
    return y + (-24.05 - y) * 0.9 * pin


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


def build_rock(index):
    rnd = random.Random(100 + index)
    mb = MB(f"SM_Env_Rock_{index}")
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=3, radius=1.0)
    ico = bpy.context.active_object
    pts = [v.co.copy() for v in ico.data.vertices]
    tris = [tuple(p.vertices) for p in ico.data.polygons]
    bpy.data.objects.remove(ico, do_unlink=True)
    stretch = Vector((rnd.uniform(0.9, 1.6), rnd.uniform(0.55, 0.9), rnd.uniform(0.8, 1.3)))
    seed = rnd.uniform(0, 100)
    unity_pts = []
    for p in pts:
        n = p.normalized()
        bump = 0.22 * math.sin(n.x * 3.1 + seed) * math.cos(n.z * 2.7 + seed * 0.5) + 0.12 * math.sin(n.y * 7.3 + seed * 1.7)
        q = n * (1.0 + bump)
        q = Vector((q.x * stretch.x, q.z * stretch.y, q.y * stretch.z))   # Blender (x, y, z) -> Unity-ish ordering
        if q.y < -0.25:
            q.y = -0.25 + (q.y + 0.25) * 0.15                                 # flat-ish base that sits in the silt
        unity_pts.append((q.x, q.y + 0.25, q.z))
    for t in tris:
        tri = [unity_pts[i] for i in t]
        a, b, c = (Vector(p) for p in tri)
        normal = (b - a).cross(c - a)
        center = (a + b + c) / 3.0
        if normal.dot(center - Vector((0, 0.4, 0))) < 0:
            normal = -normal
        mb.poly(tri, ROCK, normal_u=tuple(normal.normalized()))
    return mb.build(smooth_angle=55.0)


def main():
    blib.reset_scene()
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
    print(f"SEABED chunks={len(chunks)} tris={blib.tri_count(chunks)} height@station={height(0, 0):.2f} @chapel={height(30, 420):.2f}")
    blib.export_fbx(os.path.join(OUT, "SM_Env_Seabed.fbx"), [root])
    rocks = []
    for i in range(5):
        r = build_rock(i)
        blib.export_fbx(os.path.join(OUT, f"SM_Env_Rock_{i}.fbx"), [r])
        rocks.append(r)
        print(f"ROCK {r.name} tris={blib.tri_count([r])}")
    blib.save_blend("Seabed")


main()
