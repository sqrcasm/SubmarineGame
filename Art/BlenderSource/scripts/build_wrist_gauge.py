"""The bail-out bottle's wrist gauge (milestone 3, GameplayLoop §10): a small brass pressure gauge strapped over the
back of the diver's left cuff, read by raising the forearm. Its dial is BAIL-OUT on the air dials' texture
(build_gauges.py -- air, cell 1). The needle is its own object (Needle_Bottle) on the dial's spindle, pointing along +Y
at mid-scale, so DiverWristGauge turns it over the -135..+135 degree sweep like the dash's needles.

Run: blender -b --factory-startup -P build_wrist_gauge.py
Output: Assets/Art/Props/SM_WristGauge.fbx
Pivot: the centre of the strap's inner face, where it sits on the cuff; the dial looks along +Z (away from the wrist), its
12 o'clock toward +Y (the little finger's side when worn, as a watch reads), the strap runs round the cuff along X.
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blib  # noqa: E402
from blib import MB, mesh_at, trs  # noqa: E402

OUT = os.path.join(blib.ROOT, "Assets", "Art", "Props")
BRASS, BLACK, LEATHER, FACE, GLASS, RED = "M_Kit_Brass", "M_Black", "M_Kit_Leather", "M_Gauge_Air", "M_Sub_GaugeGlass", "M_Emit_Red"
blib.FLAT[FACE] = blib.FLAT["M_Gauge_Face"]
# The strap wraps the glove's rubber gauntlet (milestone 3 follow-up, P2-1). Since the sleeve is tucked inside it
# (build_diver_hd.tuck_into_gauntlets) the forearm under the band is the gauntlet's cone, round about the forearm's axis:
# 50 mm at its narrow end by the wrist, 64 mm 125 mm up. DiverWristGauge centres the strap on that axis, 50 mm back from
# the wrist joint, where the cone is 55.0 mm; the strap's inner face is 1 mm outside it. In model units (the gauge is drawn
# at 1.25x): 56.0 / 1.25. The band tapers with the cone (TAPER, wider toward the elbow, +X), so it sits on it across its
# width, and the case tilts with it to sit flush. (Pass 1 fitted a 55.5 mm circle round the oval sleeve, and its ends
# stood proud at the forearm's flanks.)
CUFF_R = 0.0448
TAPER = (0.064 - 0.05) / 0.125
CASE_TILT = trs((0, 0, 0), (0, -math.degrees(math.atan(TAPER)), 0))   # the case's +X edge up the cone's slope
CASE_R = 0.027
CASE_D = 0.014          # case depth above the strap
STRAP_W = 0.022
COLS, ROWS, CELL = 2, 1, 1   # the air dials' texture: AIR BANKS, BAIL-OUT


def strap(mb):
    """A leather band round the top of the cuff from under the case down each flank. The cuff's axis (the forearm) is X;
    the band is quads with explicit normals: inside against the cuff, outside, and its two edges. Its radius follows the
    gauntlet's taper along X (CUFF_R at the middle, where the pivot is)."""
    seg, t = 14, 0.0028
    for side in (-1, 1):
        prev = None
        for k in range(seg + 1):
            a = side * (0.30 + (math.pi * 0.58 - 0.30) * k / seg)
            n = (0.0, math.sin(a), math.cos(a))                                   # outward from the cuff's axis

            def on_cuff(dx, dr):
                r = CUFF_R + TAPER * dx                                            # the cone's radius at dx, the pivot at the middle's top
                return (dx, math.sin(a) * r + n[1] * dr, math.cos(a) * r - CUFF_R + n[2] * dr)

            ring = [on_cuff(dx, dr) for dx, dr in ((-STRAP_W / 2, 0.0), (STRAP_W / 2, 0.0), (STRAP_W / 2, t), (-STRAP_W / 2, t))]
            if prev is not None:
                nm = (0.0, (prev_n[1] + n[1]) / 2, (prev_n[2] + n[2]) / 2)
                normals = [tuple(-v for v in nm), (1.0, 0.0, 0.0), nm, (-1.0, 0.0, 0.0)]
                for i in range(4):
                    j = (i + 1) % 4
                    mb.poly([prev[i], prev[j], ring[j], ring[i]], LEATHER, normal_u=normals[i])
            prev, prev_n = ring, n


def case(mb):
    """The turned brass case and bezel, the printed face, the glass, tilted with the band's slope."""
    m = CASE_TILT @ trs((0, 0, 0.002))
    lathe_m = m @ trs((0, 0, 0), (90, 0, 0))
    ri, ro = CASE_R * 0.84, CASE_R
    mb.lathe([(ro * 0.8, 0.0), (ro, 0.002), (ro, CASE_D * 0.7), (ro * 0.97, CASE_D * 0.92), (ro * 0.9, CASE_D), (ri * 1.04, CASE_D * 0.98),
              (ri, CASE_D * 0.86), (ri, CASE_D * 0.35)], BRASS, segments=32, m=lathe_m)
    mb.lathe([(0.0, 0.0), (ro * 0.8, 0.0)], BLACK, segments=32, m=lathe_m)
    rf = CASE_R * 0.86
    seg = 32
    pts, uvs = [], []
    col, row = 1, 0
    for k in range(seg):
        a = 2 * math.pi * k / seg
        x, y = rf * math.cos(a), rf * math.sin(a)
        pts.append((x, y, CASE_D * 0.35))
        # The face looks along +Z: a viewer in front has +X on their left, so U runs from +X to -X.
        uvs.append(((col + 0.5 - 0.5 * x / rf) / COLS, 1.0 - (row + 0.5 - 0.5 * y / rf) / ROWS))
    mb.poly(pts, FACE, normal_u=(0, 0, 1), m=m, uvs=uvs)
    mb.lathe([(ri * 1.01, CASE_D * 0.93), (ri * 0.6, CASE_D * 0.97), (0.0, CASE_D * 0.99)], GLASS, segments=seg, m=lathe_m)
    # The bottle's valve stem at 12 o'clock, where a watch has its crown at 3: on the far side of the wrist, where a gloved
    # hand finds it.
    mb.cylinder((0.0, ro * 0.95, CASE_D * 0.5), (0.0, ro * 1.25, CASE_D * 0.5), 0.0028, BRASS, segments=8, m=m)
    mb.cylinder((0.0, ro * 1.25, CASE_D * 0.5), (0.0, ro * 1.38, CASE_D * 0.5), 0.0045, BRASS, segments=10, m=m)


def needle(mb):
    length = CASE_R * 0.7
    w = 0.0011
    outline = [(0.0, length), (-0.4 * w, 0.8 * length), (-w, 0.05 * length), (-1.8 * w, -0.15 * length), (0.0, -0.22 * length),
               (1.8 * w, -0.15 * length), (w, 0.05 * length), (0.4 * w, 0.8 * length)]
    mb.prism(outline, 0.0008, RED, m=trs((0, 0, 0.0004)))
    hub = 0.0022
    mb.lathe([(0.0, 0.0), (hub, 0.0), (hub, 0.0012), (0.0, 0.0018)], BRASS, segments=10, m=trs((0, 0, 0), (90, 0, 0)))


def main():
    blib.reset_scene()
    root = blib.empty("SM_WristGauge")
    body = MB("WristGauge_Body")
    strap(body)
    case(body)
    body.build(parent=root, weighted=False)
    mesh_at("Needle_Bottle", CASE_TILT @ trs((0, 0, 0.002 + CASE_D * 0.35 + 0.0004)), needle, parent=root, weighted=False)
    blib.export_fbx(os.path.join(OUT, "SM_WristGauge.fbx"), [root])
    print(f"WRIST GAUGE tris={blib.tri_count([root, *root.children_recursive])}")
    blib.render_preview(os.path.join(blib.PREVIEW_DIR, "wrist_gauge.png"), [root, *root.children_recursive], size=(800, 600),
                        view=(0.4, 0.5, 1.0), lens=60, margin=1.3)


main()
