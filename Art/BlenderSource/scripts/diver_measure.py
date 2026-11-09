"""Measure the SCAPH diver mesh (normalized to 2.0 m, feet at z=0, facing -Y) to locate joints.
blender -b --factory-startup -P diver_measure.py"""
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Vector

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
SRC = os.path.join(ROOT, "Assets", "Art", "Submarine", "SCAPH.glb")

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=SRC)
obj = [o for o in bpy.context.scene.objects if o.type == "MESH"][0]
mw = obj.matrix_world
co = np.array([tuple(mw @ v.co) for v in obj.data.vertices])
h = co[:, 2].max() - co[:, 2].min()
co = (co - np.array([0, 0, co[:, 2].min()])) * (2.0 / h)
co[:, 0] -= (co[:, 0].max() + co[:, 0].min()) / 2
co[:, 1] -= np.median(co[:, 1])
print("VERTS", len(co), "height", co[:, 2].max(), "x", co[:, 0].min(), co[:, 0].max(), "y", co[:, 1].min(), co[:, 1].max())

# horizontal slices: x extent, number of x-clusters (gap > 4 cm), y extent
for z in np.arange(0.02, 2.0, 0.04):
    s = co[np.abs(co[:, 2] - z) < 0.02]
    if len(s) == 0:
        continue
    xs = np.sort(s[:, 0])
    gaps = [(xs[i], xs[i + 1]) for i in range(len(xs) - 1) if xs[i + 1] - xs[i] > 0.04]
    print(f"SLICE z={z:.2f} n={len(s):4d} x=[{xs[0]:+.3f},{xs[-1]:+.3f}] y=[{s[:,1].min():+.3f},{s[:,1].max():+.3f}] gaps={[(round(a,3), round(b,3)) for a,b in gaps][:4]}")

# arms: vertices beyond the torso edge; PCA per side
for side in (1, -1):
    arm = co[(co[:, 0] * side > 0.30) & (co[:, 2] > 0.9)]
    c = arm.mean(0)
    u, s, vt = np.linalg.svd(arm - c, full_matrices=False)
    d = vt[0] * (1 if vt[0][0] * side > 0 else -1)
    proj = (arm - c) @ d
    tip = arm[proj.argmax()]
    print(f"ARM side={side} n={len(arm)} centroid={np.round(c,3)} dir={np.round(d,3)} angle_below_horizontal={math.degrees(math.atan2(-d[2], abs(d[0]))):.1f} tip={np.round(tip,3)} len_range={proj.min():.3f}..{proj.max():.3f}")
    # arm cross-section radius along the arm axis
    for t in np.arange(proj.min(), proj.max(), 0.06):
        band = arm[np.abs(proj - t) < 0.03]
        if len(band) < 5:
            continue
        p = c + d * t
        r = np.linalg.norm((band - p) - np.outer((band - p) @ d, d), axis=1)
        print(f"   t={t:+.2f} p={np.round(p,3)} r_mean={r.mean():.3f} r_max={r.max():.3f} n={len(band)}")
