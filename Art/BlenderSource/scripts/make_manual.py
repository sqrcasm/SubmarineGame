"""The manual's book art: the open instruction book the player reads in game (BookView). numpy only, run with Blender's
bundled Python:
    "C:/Program Files/Blender Foundation/Blender 5.2/5.2/python/bin/python.exe" make_manual.py [--half]

The open book is drawn from straight above as a 2.5D relief. Every part writes height, albedo and a material into shared
buffers: the tooled leather boards (a rope frieze between fillets, the headcaps and headbands), the pewter corner guards
(an arm along each edge, a compass-rose boss, a beaded rim, an incised vine and rivets), the strap hinge on the left edge,
the strap and clasp on the right, the stacked page edges, the two parchment pages (their curve into the gutter, mottling,
darker aged edges, foxing, a cup ring and a tide mark), a dog-eared corner, a torn notch, two fore-edge tabs and the
maroon ribbon. One lighting pass shades them together: a key light from the top left, shadows marched through the height
field, ambient occlusion from blurred height and an environment term for the metal. Text and plates are not baked in:
the game sets them on the blank pages.

Writes to Assets/UI/Manual:
  T_Manual_Book.png            the open book (RGBA; the drop shadow is in alpha)
  T_Manual_Book.layout.json    canvas size, cover, pages and gutter in pixels (ManualBuilder copies it into ManualAssets)
  T_Manual_LeafLeft.png, T_Manual_LeafRight.png   clean page surfaces for the turning leaf (no ribbon, stains or tears)
  T_Manual_Vignette.png        the dark surround
  T_Manual_Divider.png         the red-brown rule with a centre flourish set between a page's text and its list
--half renders everything at half size into Art/BlenderSource/previews/manual for quick looks.
"""
import json
import math
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import texlib as T  # noqa: E402

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", ".."))
HALF = "--half" in sys.argv
S = 0.5 if HALF else 1.0
OUT = os.path.join(ROOT, "Art", "BlenderSource", "previews", "manual") if HALF else os.path.join(ROOT, "Assets", "UI", "Manual")
F = np.float32

# ------------------------------------------------------------------------------------------------- layout (full size)
PW, PH = 1220, 1700                            # one page
STACK_OUT, STACK_TOP, STACK_BOT = 16, 10, 60   # the page block showing past the top page
OVER = 100                                     # leather showing past the page block
HINGE = 96                                     # how far the hinge and the clasp stand out past the boards
MARGIN_X, MARGIN_TOP, MARGIN_BOT = 50, 48, 194 # room for the drop shadow and the ribbon's tail (keeps the canvas a multiple of 4)
COVER_W = 2 * (PW + STACK_OUT + OVER)
COVER_H = PH + STACK_TOP + STACK_BOT + 2 * OVER
CANVAS_W = COVER_W + 2 * (HINGE + MARGIN_X)
CANVAS_H = COVER_H + MARGIN_TOP + MARGIN_BOT

W, H = int(round(CANVAS_W * S)), int(round(CANVAS_H * S))
CX = W / 2.0
COVER = (CX - COVER_W * S / 2, MARGIN_TOP * S, CX + COVER_W * S / 2, (MARGIN_TOP + COVER_H) * S)
PT = COVER[1] + (OVER + STACK_TOP) * S
PB = PT + PH * S
YC = (COVER[1] + COVER[3]) / 2

# Light: key from the top left (image y points down), viewer straight above.
LIGHT = np.array([-0.46, -0.58, 0.67], F)
LIGHT /= np.linalg.norm(LIGHT)
HALFV = LIGHT + np.array([0, 0, 1], F)
HALFV /= np.linalg.norm(HALFV)


def lin(hexstr):
    return T.srgb_to_linear(T.hex_rgb(hexstr)).astype(F)


def to_srgb(c):
    c = np.clip(c, 0, None)
    c = c / (1 + 0.12 * c)                      # a gentle shoulder for the metal highlights
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(c, 1 / 2.4) - 0.055).astype(F)


# ------------------------------------------------------------------------------------------------- shape helpers
def sd_box(x, y, x0, y0, x1, y1, r=0.0):
    cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    qx = np.abs(x - cx) - ((x1 - x0) / 2 - r)
    qy = np.abs(y - cy) - ((y1 - y0) / 2 - r)
    return np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0) - r


def sd_circle(x, y, cx, cy, r):
    return np.hypot(x - cx, y - cy) - r


def cover_of(sd, aa=1.0):
    return np.clip(0.5 - sd / (aa * S if S < 1 else aa), 0, 1).astype(F)


def bump(t):
    """Half-round profile: 1 at t=0, 0 at |t|>=1."""
    return np.sqrt(np.clip(1 - t * t, 0, 1)).astype(F)


def dist_polyline(x, y, pts):
    """Distance from each pixel to a polyline (pts: Nx2), vectorised over segments in chunks."""
    best = np.full(x.shape, 1e9, F)
    a = pts[:-1]
    b = pts[1:]
    for i in range(len(a)):
        ax, ay = a[i]
        bx, by = b[i]
        dx, dy = bx - ax, by - ay
        ll = dx * dx + dy * dy
        if ll < 1e-9:
            continue
        t = np.clip(((x - ax) * dx + (y - ay) * dy) / ll, 0, 1)
        d = np.hypot(x - (ax + t * dx), y - (ay + t * dy))
        np.minimum(best, d, out=best)
    return best


def shifted(a, dx, dy):
    """a sampled at (x+dx, y+dy), nearest pixel (the canvas border is empty, so wrapping is harmless)."""
    return np.roll(np.roll(a, -int(round(dy)), axis=0), -int(round(dx)), axis=1)


class Canvas:
    """Shared buffers for the relief. mat: 0 table, 1 leather, 2 metal, 3 paper, 4 page edges, 5 ribbon/fabric."""

    def __init__(self):
        self.h = np.zeros((H, W), F)
        self.alb = np.zeros((H, W, 3), F)
        self.mat = np.zeros((H, W), np.int8)
        self.cov = np.zeros((H, W), F)

    def paint(self, mask, height, albedo, mat, region=None):
        """Lays a part over what is there: mask is its coverage (0..1), height/albedo its own values."""
        sl = region if region is not None else (slice(None), slice(None))
        m = mask
        h = self.h[sl]
        h[...] = h + (height - h) * m
        a = self.alb[sl]
        a[...] = a + (albedo - a) * m[..., None]
        self.mat[sl] = np.where(m > 0.5, mat, self.mat[sl])
        c = self.cov[sl]
        c[...] = np.maximum(c, m)

    def copy(self):
        c = Canvas.__new__(Canvas)
        c.h, c.alb, c.mat, c.cov = self.h.copy(), self.alb.copy(), self.mat.copy(), self.cov.copy()
        return c


def local(x0, y0, x1, y1):
    """Pixel window and its coordinate grids (pixel centres) for a part, clipped to the canvas."""
    ix0, iy0 = max(int(math.floor(x0)), 0), max(int(math.floor(y0)), 0)
    ix1, iy1 = min(int(math.ceil(x1)), W), min(int(math.ceil(y1)), H)
    yy, xx = np.mgrid[iy0:iy1, ix0:ix1].astype(F)
    return (slice(iy0, iy1), slice(ix0, ix1)), xx + 0.5, yy + 0.5


# ------------------------------------------------------------------------------------------------- noise fields
print("noise...")
NZ = {
    "broad": T.fbm((H, W), beta=3.0, seed=11),
    "mid": T.fbm((H, W), beta=2.2, seed=12),
    "fine": T.fbm((H, W), beta=1.2, seed=13),
    "grain": T.fbm((H, W), beta=0.6, seed=14),
    "stain": T.fbm((H, W), beta=2.6, seed=15),
    "under": T.fbm((H, W), beta=2.4, seed=16),
    "fibre": T.fbm((H, W), beta=1.4, seed=17, aspect=(1.0, 6.0)),
}


# ------------------------------------------------------------------------------------------------- boards
def leather_albedo(sl, tone=0.0):
    b, m, f = NZ["broad"][sl], NZ["mid"][sl], NZ["grain"][sl]
    dark, base, light = lin("#24130e"), lin("#40221a"), lin("#5e3423")
    a = T.lerp(dark, base, np.clip(b * 1.3, 0, 1))
    a = T.lerp(a, light, np.clip((m - 0.62) * 2.2, 0, 1) * 0.55)
    a *= (0.86 + 0.28 * f)[..., None]
    return a * (1 + tone)


def draw_boards(cv):
    sl, x, y = local(COVER[0] - 4, COVER[1] - 4, COVER[2] + 4, COVER[3] + 4)
    sd = sd_box(x, y, *COVER, 26 * S)
    inside = np.clip(-sd / (14 * S), 0, 1)
    h = 16 * S * np.sqrt(inside * (2 - inside))
    h += 0.45 * S * (NZ["grain"][sl] - 0.5)                     # leather grain
    joint = np.exp(-((x - CX) / (9 * S)) ** 2)
    h -= 4 * S * joint                                           # the boards meet at the spine
    alb = leather_albedo(sl)
    # Wear: the board edges are rubbed lighter and smoother.
    wear = np.clip(1 - (-sd) / (10 * S), 0, 1) * (0.6 + 0.8 * NZ["mid"][sl])
    alb = T.lerp(alb, lin("#6b4630"), np.clip(wear, 0, 1) * 0.5)

    # Blind tooling in the band of leather around the page block: fillets, a twisted rope, and a bead row each side.
    e = -sd                                                       # distance in from the board's edge
    near_h = np.minimum(np.abs(y - COVER[1]), np.abs(y - COVER[3]))
    near_v = np.minimum(np.abs(x - COVER[0]), np.abs(x - COVER[2]))
    horiz = near_h < near_v
    u = np.where(horiz, x, y) / S
    spine_gap = np.clip((np.abs(x - CX) - 74 * S) / (14 * S), 0, 1)  # the headcaps interrupt the frieze
    band = ((e > 0) & (e < (OVER + 2) * S)).astype(F)
    groove = sum(np.exp(-((e - k * S) / (1.6 * S)) ** 2) for k in (12, 17, 83, 88))
    v = (e - 50 * S) / (19 * S)
    phase = u / 22.0 + 0.6 * v * np.where(horiz, 1.0, -1.0)
    strand = 0.5 + 0.5 * np.cos(2 * np.pi * phase)
    rope = bump(v) * np.power(strand, 0.7) * spine_gap
    beads = 0.0
    for c in (25.5, 74.5):
        du = (np.mod(u, 11.0) - 5.5)
        dd = np.hypot(du, (e / S - c))
        beads = beads + bump(dd / 3.4)
    beads = beads * spine_gap
    h += band * (3.2 * S * rope + 1.6 * S * beads - 2.2 * S * groove - 1.0 * S * bump(v / 1.25) * (1 - rope) * spine_gap)
    rope_edge = np.exp(-((np.abs(v) - 1.0) / 0.10) ** 2) * spine_gap
    alb *= (1 - 0.45 * np.clip((groove + rope_edge + (1 - strand) * bump(v) * 0.6 * spine_gap) * band, 0, 1))[..., None]
    alb *= (1 + 0.16 * (rope + beads * 0.7) * band)[..., None]

    # Headcaps: the spine's leather rolled over at the head and the tail.
    for top in (True, False):
        yy0 = COVER[1] if top else COVER[3]
        dy = (y - yy0) * (1 if top else -1)
        cap = np.exp(-((x - CX) / (62 * S)) ** 4) * np.clip(dy / (6 * S), 0, 1) * np.clip(1 - (dy - 76 * S) / (18 * S), 0, 1)
        h += 4.0 * S * cap
        alb = T.lerp(alb, lin("#4e2a1d"), (0.25 * cap)[..., None])  # rubbed a little lighter
    cv.paint(cover_of(sd), h, alb, 1, sl)


def draw_headbands(cv):
    """Small woven bands at the head and tail of the spine, mostly hidden between the boards."""
    for top in (True, False):
        y_edge = PT - STACK_TOP * S if top else PB + STACK_BOT * S - 20 * S
        y0, y1 = (y_edge - 12 * S, y_edge + 4 * S) if top else (y_edge - 4 * S, y_edge + 12 * S)
        sl, x, y = local(CX - 40 * S, y0 - 2, CX + 40 * S, y1 + 2)
        sd = sd_box(x, y, CX - 34 * S, y0, CX + 34 * S, y1, 6 * S)
        t = (y - (y0 + y1) / 2) / ((y1 - y0) / 2)
        stripes = 0.5 + 0.5 * np.sin(2 * np.pi * (x - y * 0.7) / (3.4 * S))
        alb = T.lerp(lin("#4a1218"), lin("#7d6236"), (stripes * 0.8)[..., None])
        alb *= (0.7 + 0.3 * bump(t))[..., None]
        h = 30 * S + 3 * S * bump(t)
        cv.paint(cover_of(sd), h, alb, 5, sl)


# ------------------------------------------------------------------------------------------------- metal fittings
def metal_albedo(sl, cav, polish):
    base, patina, bright = lin("#5b5544"), lin("#1c1a15"), lin("#b3a684")
    a = T.lerp(base, patina, np.clip(cav, 0, 1))
    a = T.lerp(a, bright, np.clip(polish, 0, 1) * 0.6)
    a *= (0.82 + 0.3 * NZ["fine"][sl])[..., None]
    verd = np.clip((NZ["stain"][sl] - 0.62) * 3, 0, 1) * np.clip(cav * 2 + 0.2, 0, 1)
    return T.lerp(a, lin("#34402f"), verd[..., None] * 0.55)


def star_height(x, y, cx, cy, r_main, r_diag, r_in, rot=0.0):
    ang = np.arctan2(y - cy, x - cx) - rot
    r = np.hypot(x - cx, y - cy)
    k = np.mod(ang, np.pi / 4)
    idx = np.mod(np.floor(ang / (np.pi / 4)), 8).astype(np.int32)
    t = np.abs(k - np.pi / 8) / (np.pi / 8)                   # 1 at a point, 0 at a valley
    rp = np.where(idx % 2 == 0, r_main, r_diag)
    rp_next = np.where(idx % 2 == 0, r_diag, r_main)
    tip = np.where(k < np.pi / 8, rp, rp_next)
    radius = r_in + (tip - r_in) * t
    inside = np.clip((radius - r) / (1.2 * S), 0, 1)
    ridge = 0.55 + 0.45 * t
    return inside * np.clip(1 - r / np.maximum(radius, 1e-3), 0, 1) * ridge, inside


def corner_guard(cv, cx, cy, sx, sy):
    arm = 300 * S
    size = arm + 40 * S
    x0, x1 = (cx - 6 * S, cx + size) if sx > 0 else (cx - size, cx + 6 * S)
    y0, y1 = (cy - 6 * S, cy + size) if sy > 0 else (cy - size, cy + 6 * S)
    sl, x, y = local(x0, y0, x1, y1)
    u = (x - cx) * sx
    v = (y - cy) * sy
    wa = 70 * S
    # The plate: an arm along each edge ending in a waisted paddle, joined by a round boss over the corner.
    def arm_sd(a, b):
        body = sd_box(a, b, -3 * S, -3 * S, arm - 46 * S, wa, 4 * S)
        paddle = sd_circle(a, b, arm - 36 * S, wa / 2, 34 * S)
        waist = np.minimum(sd_circle(a, b, arm - 70 * S, -10 * S, 16 * S), sd_circle(a, b, arm - 70 * S, wa + 10 * S, 16 * S))
        return np.maximum(np.minimum(body, paddle), -waist)
    sd = np.minimum(np.minimum(arm_sd(u, v), arm_sd(v, u)), sd_circle(u, v, 46 * S, 46 * S, 52 * S))
    inside = -sd
    h0 = 16 * S + 5 * S * np.sqrt(np.clip(inside / (4 * S), 0, 1))
    rim = bump((inside - 8 * S) / (2.4 * S)) * (inside > 0)
    # An incised vine along each arm: a wave with small curls at its crests.
    vine = []
    for a_axis in (0, 1):
        pts = []
        for i in range(0, int((arm - 120 * S) / (2 * S))):
            s = 96 * S + i * 2 * S
            w = wa / 2 + 13 * S * math.sin(2 * math.pi * (s - 96 * S) / (66 * S))
            pts.append((s, w) if a_axis == 0 else (w, s))
        vine.append(np.array(pts, F))
        for k in range(4):
            s_c = 96 * S + (k + 0.25) * 66 * S / 2 * 2
            sign = 1 if k % 2 == 0 else -1
            base_w = wa / 2 + sign * 13 * S
            curl = []
            for j in range(24):
                tt = j / 23
                rr = 8 * S * (1 - 0.8 * tt)
                th = 2 * math.pi * 1.1 * tt
                cs, cw = s_c + 9 * S + rr * math.cos(th) * 1.0, base_w + sign * rr * math.sin(th)
                curl.append((cs, cw) if a_axis == 0 else (cw, cs))
            vine.append(np.array(curl, F))
    dv = np.full(u.shape, 1e9, F)
    for p in vine:
        dv = np.minimum(dv, dist_polyline(u, v, p))
    inc = np.exp(-(dv / (1.5 * S)) ** 2) * (inside > 10 * S)
    star, star_in = star_height(u, v, 46 * S, 46 * S, 40 * S, 27 * S, 9 * S, rot=math.pi / 4)
    h = h0 + 1.8 * S * rim - 1.3 * S * inc + 5.5 * S * star
    rivets = [(46 * S, 46 * S, 8 * S), (arm - 36 * S, wa / 2, 9 * S), (wa / 2, arm - 36 * S, 9 * S),
              (150 * S, 12 * S, 4.5 * S), (12 * S, 150 * S, 4.5 * S)]
    for (ru, rv, rr) in rivets:
        d = np.hypot(u - ru, v - rv)
        h = np.maximum(h, h0 + 6.5 * S * bump(d / rr) + (5.5 * S if rr > 7.5 * S and ru < 60 * S else 0) * (d < rr))
    cav = np.clip(inc * 1.4 + (1 - np.clip(inside / (3 * S), 0, 1)) * 0.6 + star_in * (1 - star) * 0.5, 0, 1)
    polish = np.clip(rim + star * 1.2, 0, 1)
    alb = metal_albedo(sl, cav, polish)
    cv.paint(cover_of(sd), h, alb, 2, sl)


def draw_hinge(cv):
    left = COVER[0]
    sl, x, y = local(left - HINGE * S - 4, YC - 96 * S, left + 300 * S, YC + 96 * S)
    outer = np.minimum(sd_box(x, y, left - 66 * S, YC - 66 * S, left - 6 * S, YC + 66 * S, 8 * S), sd_circle(x, y, left - 60 * S, YC, 40 * S))
    tip = sd_circle(x, y, left - HINGE * S + 22 * S, YC, 20 * S)
    lobes = np.minimum(sd_circle(x, y, left - 70 * S, YC - 52 * S, 18 * S), sd_circle(x, y, left - 70 * S, YC + 52 * S, 18 * S))
    outer = np.minimum(np.minimum(outer, tip), lobes)
    inner = sd_box(x, y, left - 4 * S, YC - 68 * S, left + 290 * S, YC + 68 * S, 8 * S)
    sd = np.minimum(outer, inner)
    inside = -sd
    h = 17 * S + 5 * S * np.sqrt(np.clip(inside / (4 * S), 0, 1))
    rim = bump((inside - 8 * S) / (2.4 * S)) * (inside > 0)
    h += 2.0 * S * rim
    bx = left - 8 * S
    for (ya, yb) in ((-74, -26), (-24, 24), (26, 74)):
        kn = sd_box(x, y, bx - 15 * S, YC + ya * S, bx + 15 * S, YC + yb * S, 3 * S)
        cyl = 15 * S * bump((x - bx) / (15 * S))
        knm = cover_of(kn)
        h = np.where(knm > 0, np.maximum(h, 19 * S + cyl * knm), h)
        sd = np.minimum(sd, kn)
    for (rx, ry, rr) in ((left - 60 * S, YC, 11 * S), (left - HINGE * S + 22 * S, YC, 7 * S),
                         (left - 70 * S, YC - 52 * S, 6 * S), (left - 70 * S, YC + 52 * S, 6 * S),
                         (left + 44 * S, YC - 38 * S, 7.5 * S), (left + 44 * S, YC + 38 * S, 7.5 * S)):
        d = np.hypot(x - rx, y - ry)
        h = np.maximum(h, 22 * S + 6 * S * bump(d / rr))
    cav = np.clip(1 - np.clip(inside / (3 * S), 0, 1), 0, 1) * 0.8
    alb = metal_albedo(sl, cav, rim)
    cv.paint(cover_of(sd), h, alb, 2, sl)


def draw_clasp(cv):
    right = COVER[2]
    sl, x, y = local(right - 90 * S, YC - 70 * S, right + HINGE * S + 6, YC + 70 * S)
    # The catch plate on the board.
    catch = sd_box(x, y, right - 76 * S, YC - 56 * S, right - 10 * S, YC + 56 * S, 10 * S)
    inside = -catch
    hc = 17 * S + 3.5 * S * np.sqrt(np.clip(inside / (3 * S), 0, 1)) + 1.4 * S * bump((inside - 6 * S) / (2 * S))
    for (rx, ry) in ((-64, -44), (-22, -44), (-64, 44), (-22, 44)):
        d = np.hypot(x - (right + rx * S), y - (YC + ry * S))
        hc = np.maximum(hc, 20 * S + 3.5 * S * bump(d / (4.5 * S)))
    cav = np.clip(1 - np.clip(inside / (3 * S), 0, 1), 0, 1) * 0.7
    cv.paint(cover_of(catch), hc, metal_albedo(sl, cav, bump((inside - 6 * S) / (2 * S))), 2, sl)
    # The leather strap from under the back board, across the catch.
    strap = sd_box(x, y, right - 46 * S, YC - 34 * S, right + 50 * S, YC + 34 * S, 5 * S)
    sin_ = -strap
    hs = 24 * S + 3 * S * np.sqrt(np.clip(sin_ / (5 * S), 0, 1)) + 0.3 * S * (NZ["grain"][sl] - 0.5)
    stitch = (np.abs(sin_ - 6 * S) < 1.3 * S) & (np.mod(x / S, 9) < 5.5)
    hs -= 0.8 * S * stitch
    alb = leather_albedo(sl, tone=0.25)
    alb = T.lerp(alb, lin("#a08a66"), stitch.astype(F) * 0.55)
    cv.paint(cover_of(strap), hs, alb, 1, sl)
    # The clasp's metal tongue with a stud.
    tongue = np.minimum(sd_box(x, y, right + 30 * S, YC - 44 * S, right + 70 * S, YC + 44 * S, 6 * S),
                        sd_circle(x, y, right + 62 * S, YC, 30 * S))
    pt = sd_circle(x, y, right + HINGE * S - 14 * S, YC, 10 * S)
    tongue = np.minimum(tongue, pt)
    tin = -tongue
    ht = 27 * S + 4 * S * np.sqrt(np.clip(tin / (4 * S), 0, 1)) + 1.6 * S * bump((tin - 6 * S) / (2.2 * S))
    d = np.hypot(x - (right + 58 * S), y - YC)
    ht = np.maximum(ht, 31 * S + 7 * S * bump(d / (13 * S)))
    cav = np.clip(1 - np.clip(tin / (3 * S), 0, 1), 0, 1) * 0.7
    cv.paint(cover_of(tongue), ht, metal_albedo(sl, cav, bump((tin - 6 * S) / (2.2 * S)) + bump(d / (13 * S)) * 0.6), 2, sl)


# ------------------------------------------------------------------------------------------------- page block and pages
def page_edges_y(g, top):
    """The top page's top or bottom edge, pulled in toward the gutter where the leaves bend into the spine."""
    pull = 16 * S * np.exp(-g / (170 * S))
    return PT + 0.6 * pull if top else PB - pull


def stack_bottom(g):
    """The page block's tail edge: deepest at the outer corners, rising toward the spine."""
    return PB + STACK_BOT * S - 20 * S * np.exp(-g / (300 * S))


def draw_stack(cv):
    for side in (-1, 1):
        xo = CX + side * (PW + STACK_OUT) * S
        x0, x1 = (xo, CX) if side < 0 else (CX, xo)
        y_top, y_bot = PT - STACK_TOP * S, PB + STACK_BOT * S
        sl, x, y = local(x0 - 2, y_top - 2, x1 + 2, y_bot + 2)
        g = np.abs(x - CX)
        yb = stack_bottom(g)
        sd = sd_box(x, y, x0, y_top, x1, y_bot + 40 * S, 10 * S)    # rounded at the head only; the tail follows yb
        sd = np.maximum(np.maximum(sd, y - yb), side * (CX - x))
        e_out = np.abs(xo - x)
        e_bot = yb - y
        e_top = y - y_top
        e = np.minimum(np.minimum(e_out, e_bot), e_top)
        rel = np.clip(e / (40 * S), 0, 1)
        h = 24 * S + 18 * S * np.power(rel, 0.6)
        wob = 4 * (NZ["fine"][sl] - 0.5) + 2 * (NZ["mid"][sl] - 0.5)
        lines_x = 0.5 + 0.5 * np.sin(2 * np.pi * (x / S) / 2.6 + wob)
        lines_y = 0.5 + 0.5 * np.sin(2 * np.pi * ((y - yb) / S) / 2.6 + wob)
        use_x = e_out < np.minimum(e_bot, e_top)
        lines = np.where(use_x, lines_x, lines_y)
        gilt, dark = lin("#b8934f"), lin("#4e3519")
        alb = T.lerp(dark, gilt, (0.2 + 0.8 * lines * (0.4 + 0.6 * rel))[..., None])
        alb *= (0.72 + 0.32 * NZ["mid"][sl])[..., None]
        # The gilt is rubbed off at the corners and darkens into the spine.
        alb *= (1 - 0.4 * np.clip(1 - rel * 1.6, 0, 1))[..., None]
        alb *= (0.55 + 0.45 * (1 - np.exp(-g / (60 * S))))[..., None]
        h += 0.6 * S * lines
        cv.paint(cover_of(sd), h, alb, 4, sl)


def page_height(x, y):
    g = np.abs(x - CX) / S
    prof = 64 * (1 - np.exp(-g / 150)) - 18 * (g / PW) ** 1.6 - 8 * T.smoothstep(PW - 90, PW, g)
    return (40 + prof) * S


def parchment(sl, x, y, g, under=False):
    b = NZ["under" if under else "broad"][sl]
    m, f, st, fib = NZ["mid"][sl], NZ["fine"][sl], NZ["stain"][sl], NZ["fibre"][sl]
    light, mid, warm = lin("#eedcb2"), lin("#dcc08c"), lin("#bf955b")
    a = T.lerp(light, mid, np.clip(b * 1.25 - 0.15, 0, 1) * 0.85)
    a = T.lerp(a, warm, (T.smoothstep(0.58, 0.9, m) * 0.34)[..., None])
    a *= (0.965 + 0.045 * f + 0.04 * (fib - 0.5))[..., None]
    # Tide marks: a few soft blotches with a darker rim.
    blot = T.smoothstep(0.73, 0.80, st)
    rim = np.exp(-((st - 0.765) / 0.010) ** 2) * 0.75
    a = T.lerp(a, lin("#c19d68"), (blot * 0.24 + rim * 0.34)[..., None])
    if under:
        a *= 0.92
    return a


def draw_pages(cv, extras):
    for side in (-1, 1):
        xo = CX + side * PW * S
        x0, x1 = (xo, CX) if side < 0 else (CX, xo)
        sl, x, y = local(x0 - 3, PT - 3, x1 + 3, PB + 3)
        g = np.abs(x - CX)
        deck = 1.8 * S * (NZ["fine"][sl] - 0.5)
        top_e, bot_e = page_edges_y(g, True), page_edges_y(g, False)
        sd = np.maximum(np.maximum(top_e - y, y - bot_e), side * (x - xo))
        for cy in (PT + 12 * S, PB - 12 * S):
            corner = sd_circle(x, y, xo - side * 12 * S, cy, 12 * S)
            in_corner = ((x - (xo - side * 12 * S)) * side > 0) & ((y < PT + 12 * S) if cy < YC else (y > PB - 12 * S))
            sd = np.where(in_corner, np.maximum(sd, corner), sd)
        sd = np.maximum(sd, side * (CX - x)) + deck
        h = page_height(x, y) + 0.25 * S * (NZ["fibre"][sl] - 0.5)
        alb = parchment(sl, x, y, g)
        # Aged edges: darker and browner toward every free edge, unevenly, with a thin dark lip.
        e = np.minimum(np.minimum(y - top_e, bot_e - y), np.abs(xo - x))
        burn = np.exp(-e / (110 * S)) * (0.35 + 0.9 * NZ["mid"][sl]) * 0.85 + np.exp(-e / (18 * S)) * 0.65
        alb = T.lerp(alb, lin("#835428"), np.clip(burn, 0, 1)[..., None] * 0.78)
        alb *= (1 - 0.4 * np.exp(-e / (2.4 * S)))[..., None]
        # The gutter: browner and darker where the leaves curve down into the spine.
        alb = T.lerp(alb, lin("#7a5430"), (0.4 * np.exp(-g / (80 * S)))[..., None])
        alb *= (1 - 0.42 * np.exp(-g / (110 * S)) - 0.25 * np.exp(-g / (24 * S)))[..., None]
        if extras:
            rng = np.random.default_rng(31 + side)
            n = 190
            for _ in range(n):
                px = rng.uniform(x0, x1)
                py = rng.uniform(PT, PB)
                ee = min(abs(px - xo), py - PT, PB - py)
                if rng.random() > 0.2 + 0.8 * math.exp(-ee / (150 * S)):
                    continue
                r = rng.uniform(1.2, 4.8) * S
                d = np.hypot(x - px, y - py)
                spot = np.exp(-(d / r) ** 2) * rng.uniform(0.25, 0.6)
                alb = T.lerp(alb, lin("#94643a"), spot[..., None])
            ring_c = (CX - 0.30 * PW * S, PB - 0.17 * PH * S, 106 * S) if side < 0 else (CX + 0.22 * PW * S, PB - 0.10 * PH * S, 92 * S)
            ang = np.arctan2(y - ring_c[1], x - ring_c[0])
            rr = ring_c[2] * (1 + 0.035 * np.sin(2 * ang + 1.3) + 0.02 * np.sin(3 * ang + 0.4))
            rad = np.hypot(x - ring_c[0], y - ring_c[1])
            d = np.abs(rad - rr)
            gap = np.clip(0.5 + 0.7 * np.sin(ang + 0.7) + 0.3 * np.sin(3 * ang), 0, 1)
            ring = np.exp(-(d / (3.6 * S)) ** 2) * (0.15 + 0.5 * gap) + np.exp(-((rad - rr * 0.97) / (14 * S)) ** 2) * 0.06 * gap
            alb = T.lerp(alb, lin("#a07646"), np.clip(ring, 0, 1)[..., None] * 0.45)
        cv.paint(cover_of(sd, 1.0), h, alb, 3, sl)
        if side > 0:
            sl2, x2, y2 = local(CX - 4, PT - 2, CX + 4, PB + 2)
            seam = np.exp(-((x2 - CX) / (1.4 * S)) ** 2)
            cv.h[sl2] -= 3 * S * seam
            cv.alb[sl2] *= (1 - 0.45 * seam)[..., None]


def draw_dog_ear(cv):
    """The right page's lower outer corner folded over onto itself."""
    xo = CX + PW * S
    ax, ay = xo - 175 * S, PB
    bx, by = xo, PB - 128 * S
    sl, x, y = local(xo - 260 * S, PB - 230 * S, xo + 4, PB + 4)
    nx, ny = by - ay, -(bx - ax)
    ln = math.hypot(nx, ny)
    nx, ny = nx / ln, ny / ln
    if nx * (xo - ax) + ny * (PB - ay) < 0:
        nx, ny = -nx, -ny
    s = (x - ax) * nx + (y - ay) * ny                           # >0 beyond the fold, toward the corner
    page = (x <= xo) & (y <= PB)
    beyond = (s > 0) & page
    # Where the corner was, the next leaf shows (a touch darker, lower).
    under = parchment(sl, x, y, np.abs(x - CX), under=True) * 0.9
    cv.paint(beyond.astype(F), page_height(x, y) - 1.2 * S, under, 3, sl)
    # The flap: the corner reflected across the fold, lying on the page with its back side up.
    rx, ry = x - 2 * s * nx, y - 2 * s * ny
    flap = (s < 0) & (rx <= xo) & (ry <= PB) & (rx >= xo - 300 * S)
    dist = -s
    hf = page_height(x, y) + 3 * S + 7 * S * np.exp(-dist / (15 * S))
    back = parchment(sl, x, y, np.abs(x - CX)) * np.array([0.93, 0.88, 0.78], F)
    back = T.lerp(back, lin("#a8834f"), (np.exp(-dist / (10 * S)) * 0.35)[..., None])
    soft = flap.astype(F)
    soft = np.minimum(soft, np.clip((xo - rx) / (1.0 * S) + 0.5, 0, 1))
    soft = np.minimum(soft, np.clip((PB - ry) / (1.0 * S) + 0.5, 0, 1))
    cv.paint(soft, hf, back, 3, sl)


def draw_notch(cv):
    """A torn bite out of the left page's fore-edge, with a short tear running in."""
    xo = CX - PW * S
    yn = PT + 0.63 * PH * S
    sl, x, y = local(xo - 4, yn - 70 * S, xo + 120 * S, yn + 70 * S)
    ang = np.arctan2(y - yn, x - xo)
    jag = 1 + 0.18 * (NZ["fine"][sl] - 0.5) * 2 + 0.06 * np.sin(ang * 9)
    d = np.hypot((x - xo) / (30 * S), (y - yn) / (44 * S))
    bite = (d < jag) & (x >= xo)
    under = T.lerp(parchment(sl, x, y, np.abs(x - CX), under=True), lin("#8a5c2e"), 0.55) * 0.8
    cv.paint(bite.astype(F), page_height(x, y) - 1.5 * S, under, 3, sl)
    tear = np.array([(xo + 26 * S, yn - 6 * S), (xo + 44 * S, yn - 2 * S), (xo + 57 * S, yn + 5 * S), (xo + 72 * S, yn + 3 * S)], F)
    dt = dist_polyline(x, y, tear)
    t_m = np.exp(-(dt / (0.9 * S)) ** 2)
    cv.h[sl] -= 0.8 * S * t_m
    cv.alb[sl] *= (1 - 0.35 * t_m)[..., None]


def draw_tabs(cv):
    """Two cloth tabs glued to leaves deep in the block, standing out of the fore-edges like chapter markers.
    Drawn before the page block, which hides their glued ends."""
    for side, frac, col, rot in ((-1, 0.24, "#2d5257", -0.07), (1, 0.55, "#5c2448", 0.06)):
        xo = CX + side * (PW + STACK_OUT) * S
        yt = PT + frac * PH * S
        sl, x, y = local(xo - 80 * S, yt - 60 * S, xo + 80 * S, yt + 60 * S)
        u = side * (x - xo)                                     # outward from the fore-edge
        v = y - yt
        c, s_ = math.cos(rot), math.sin(rot)
        uu, vv = u * c + v * s_, -u * s_ + v * c
        half, reach = 31 * S, 60 * S
        sd = sd_box(uu, vv, -40 * S, -half, reach, half, 9 * S)
        sd += 1.2 * S * (NZ["fine"][sl] - 0.5)                  # a little fray
        t = vv / half
        out = np.clip(uu / reach, 0, 1)
        h = 34 * S - 10 * S * out ** 1.5 + 2.2 * S * bump(t)    # it droops off the block onto the board
        weave = 0.9 + 0.1 * np.sin(2 * np.pi * (vv / S) / 3.0) * np.sin(2 * np.pi * (uu / S) / 3.0)
        alb = lin(col) * (0.82 + 0.32 * NZ["fine"][sl])[..., None] * weave[..., None]
        crease = np.exp(-((uu - 6 * S) / (2.5 * S)) ** 2)        # where it folds over the block's edge
        alb *= (1 - 0.3 * crease - 0.25 * np.clip(np.abs(t) - 0.8, 0, 1) * 5)[..., None]
        cv.paint(cover_of(sd), h, alb, 5, sl)


def ribbon_tail_path():
    """The ribbon comes out between the leaves at the tail of the book and hangs past the bottom board."""
    pts = []
    y0 = PB - 60 * S
    y_end = COVER[3] + 150 * S
    n = 90
    for i in range(n + 1):
        t = i / n
        yy = y0 + t * (y_end - y0)
        past = max(0.0, (yy - PB) / (y_end - PB))
        xx = CX + 8 * S + 34 * S * past ** 1.5 - 5 * S * math.sin(past * 3.0)
        pts.append((xx, yy))
    return np.array(pts, F)


def ribbon_albedo(sl, across, y):
    weave = 0.93 + 0.07 * np.sin(2 * np.pi * (y / S) / 2.6)
    alb = lin("#641421") * (0.82 + 0.3 * NZ["fine"][sl])[..., None] * weave[..., None]
    return T.lerp(alb, lin("#30070e"), np.clip(np.abs(across) - 0.7, 0, 1)[..., None] * 1.6)


def draw_ribbon_tail(cv):
    """Drawn before the pages, so it slips out from under the top leaf's edge."""
    pts = ribbon_tail_path()
    width = 15 * S
    y_end = pts[-1][1]
    sl, x, y = local(CX - 40 * S, pts[0][1] - 4, CX + 100 * S, y_end + 4)
    d = dist_polyline(x, y, pts)
    yy = np.clip(((y - pts[0][1]) / (pts[-1][1] - pts[0][1]) * (len(pts) - 1)).astype(np.int32), 0, len(pts) - 1)
    across = (x - pts[yy, 0]) / width
    sd = d - width
    v_cut = (y - (y_end - 22 * S)) - 22 * S * (1 - np.abs(across))
    sd = np.maximum(sd, v_cut)
    under = T.blur(cv.h, 6 * S)[sl]
    lift = np.where(y > COVER[3], np.clip(1 - (y - COVER[3]) / (110 * S), 0.04, 1), 1.0)
    h = (under + 2.4 * S) * lift + 1.6 * S * bump(across)
    cv.paint(cover_of(sd), h, ribbon_albedo(sl, across, y), 5, sl)


def draw_ribbon_head(cv):
    """At the head the ribbon hangs from under the headband and turns down into the fold between the leaves."""
    y0, y1 = PT - 8 * S, PT + 230 * S
    sl, x, y = local(CX - 40 * S, y0 - 2, CX + 40 * S, y1 + 2)
    t = np.clip((y - y0) / (y1 - y0), 0, 1)
    xc = CX + 4 * S + 6 * S * np.sin(t * 2.6 + 0.3)
    width = 14 * S * np.clip(1 - t ** 2.2, 0, 1)                # twists edge-on as it dives into the fold
    across = (x - xc) / np.maximum(width, 1e-3)
    sd = np.maximum(np.abs(x - xc) - width, y0 - y)
    sd = np.maximum(sd, y - y1)
    h = T.blur(cv.h, 5 * S)[sl] + 1.8 * S * (1 - t) + 1.4 * S * bump(across)
    alb = ribbon_albedo(sl, across, y) * (1 - 0.55 * t ** 1.5)[..., None]
    cv.paint(cover_of(sd), h, alb, 5, sl)


# ------------------------------------------------------------------------------------------------- lighting
def shade(cv):
    h = cv.h
    gy, gx = np.gradient(h)
    n = np.stack([-gx, -gy, np.ones_like(h)], -1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    ndl = np.clip(n @ LIGHT, 0, 1)
    ndh = np.clip(n @ HALFV, 0, 1)
    # Shadows marched toward the light through the height field, softened.
    l2 = LIGHT[:2] / np.linalg.norm(LIGHT[:2])
    slope = LIGHT[2] / np.linalg.norm(LIGHT[:2])
    occ = np.zeros_like(h)
    step = 1.5 * S if S < 1 else 1.5
    for i in range(1, 30):
        t = i * step
        occ = np.maximum(occ, shifted(h, l2[0] * t, l2[1] * t) - (h + t * slope))
    shadow = np.clip(occ / (1.5 * S), 0, 1)
    shadow = T.blur(shadow, 1.6 * S)
    ao = np.ones_like(h)
    for sig, w in ((3 * S, 0.45), (10 * S, 0.35), (30 * S, 0.3)):
        ao -= w * np.clip((T.blur(h, sig) - h) / (sig * 1.1), 0, 1)
    ao = np.clip(ao, 0.2, 1)
    mat = cv.mat
    lit = (0.36 * ao + 0.86 * ndl * (1 - 0.85 * shadow))[..., None]
    col = cv.alb * lit
    # Specular per material: leather sheen, satin ribbon, faint paper, page-edge gilt.
    ks = np.select([mat == 1, mat == 3, mat == 4, mat == 5], [0.10, 0.025, 0.10, 0.16], 0.0).astype(F)
    pw = np.select([mat == 1, mat == 3, mat == 4, mat == 5], [14.0, 8.0, 20.0, 10.0], 10.0).astype(F)
    spec = ks * np.power(ndh, pw) * (1 - shadow)
    col += spec[..., None] * np.array([1.0, 0.92, 0.82], F)
    # Metal: a broad environment lobe from the room above plus a sharp key highlight, both tinted by the albedo.
    env_dir = np.array([-0.35, -0.55, 0.76], F)
    env_dir /= np.linalg.norm(env_dir)
    env = np.clip(0.12 + 1.15 * np.clip(n @ env_dir, 0, 1) ** 4, 0, 1.5)
    metal_col = cv.alb * (0.18 * ao + 0.9 * env * (1 - 0.6 * shadow))[..., None]
    metal_col += (np.power(ndh, 70) * 1.3 * (1 - shadow))[..., None] * (0.25 + cv.alb * 1.4)
    col = np.where((mat == 2)[..., None], metal_col, col)
    return col, shadow


def compose(cv, with_drop=True):
    col, _ = shade(cv)
    rgb = to_srgb(col)
    a = cv.cov
    if not with_drop:
        return np.dstack([rgb, a])
    drop = T.blur(shifted(a, -12 * S, -22 * S), 24 * S) * 0.78 + T.blur(a, 6 * S) * 0.25
    drop = np.clip(drop, 0, 1)
    alpha = a + (1 - a) * drop
    rgb = rgb * (a / np.maximum(alpha, 1e-4))[..., None]
    return np.dstack([rgb, alpha])


# ------------------------------------------------------------------------------------------------- vignette, divider
def vignette():
    n = 512
    yy, xx = np.mgrid[0:n, 0:n].astype(F) / (n - 1) * 2 - 1
    r = np.sqrt(xx * xx * 0.9 + yy * yy)
    t = T.smoothstep(0.15, 1.25, r)
    c0, c1 = T.hex_rgb("#2a1f17"), T.hex_rgb("#060504")
    rgb = T.lerp(c0, c1, t)
    alpha = 0.82 + 0.17 * t
    return np.dstack([rgb, alpha])


def divider():
    w, h = int(1200 * S), int(80 * S)
    yy, xx = np.mgrid[0:h, 0:w].astype(F) + 0.5
    cx, cy = w / 2, h / 2
    ink = np.zeros((h, w), F)

    def stroke(pts, width):
        d = dist_polyline(xx, yy, np.array(pts, F))
        return np.clip(width / 2 + 0.5 - d, 0, 1)

    # The rules taper from the flourish to the ends.
    for side in (-1, 1):
        n = 60
        for i in range(n):
            t0, t1 = i / n, (i + 1) / n
            xa = cx + side * (70 + t0 * 470) * S
            xb = cx + side * (70 + t1 * 470) * S
            wdt = (3.2 * (1 - t0) + 0.8) * S
            ink = np.maximum(ink, stroke([(xa, cy), (xb, cy)], wdt))
        ink = np.maximum(ink, np.clip(3.2 * S - np.hypot(xx - (cx + side * 552 * S), yy - cy), 0, 1))
        # A small scroll each side of the flourish.
        curl = []
        for j in range(40):
            t = j / 39
            r = (16 - 11 * t) * S
            th = math.pi * 1.6 * t
            curl.append((cx + side * (40 * S + r * math.cos(th) * 1.0) , cy - 12 * S + r * math.sin(th) * -1 + 12 * S - 16 * S * (1 - t) + 4 * S))
        ink = np.maximum(ink, stroke(curl, 2.4 * S))
    # The centre lozenge.
    d = np.abs(xx - cx) / (16 * S) + np.abs(yy - cy) / (11 * S)
    ink = np.maximum(ink, np.clip((1 - d) * 8, 0, 1))
    ink = np.maximum(ink, np.clip(2.0 - np.abs((np.abs(xx - cx) / (24 * S) + np.abs(yy - cy) / (16 * S) - 1) * 14 * S), 0, 1) * 0.9)
    rgb = np.broadcast_to(T.hex_rgb("#7c2f1f"), (h, w, 3))
    return np.dstack([rgb, ink])


# ------------------------------------------------------------------------------------------------- main
def main():
    os.makedirs(OUT, exist_ok=True)
    cv = Canvas()
    print("boards...")
    draw_boards(cv)
    print("fittings...")
    for (cx, cy, sx, sy) in ((COVER[0], COVER[1], 1, 1), (COVER[2], COVER[1], -1, 1), (COVER[0], COVER[3], 1, -1), (COVER[2], COVER[3], -1, -1)):
        corner_guard(cv, cx, cy, sx, sy)
    draw_hinge(cv)
    draw_clasp(cv)
    print("pages...")
    draw_tabs(cv)
    draw_stack(cv)
    draw_headbands(cv)
    draw_ribbon_tail(cv)
    draw_pages(cv, extras=True)
    draw_dog_ear(cv)
    draw_notch(cv)
    draw_ribbon_head(cv)
    # The turning leaf: the bare pages alone, so its alpha is the page and nothing under it.
    clean = Canvas()
    draw_pages(clean, extras=False)

    print("lighting...")
    book = compose(cv)
    T.save_png(os.path.join(OUT, "T_Manual_Book.png"), book)
    leaf = compose(clean, with_drop=False)
    for side, name in ((-1, "T_Manual_LeafLeft.png"), (1, "T_Manual_LeafRight.png")):
        x0 = int(round(CX - PW * S)) if side < 0 else int(round(CX))
        x1 = int(round(CX)) if side < 0 else int(round(CX + PW * S))
        y0, y1 = int(round(PT)), int(round(PB))
        T.save_png(os.path.join(OUT, name), leaf[y0:y1, x0:x1].copy())
    T.save_png(os.path.join(OUT, "T_Manual_Vignette.png"), vignette())
    T.save_png(os.path.join(OUT, "T_Manual_Divider.png"), divider())

    layout = {
        "canvas": [W, H],
        "cover": [round(v, 1) for v in COVER],
        "pageLeft": [round(CX - PW * S, 1), round(PT, 1), round(CX, 1), round(PB, 1)],
        "pageRight": [round(CX, 1), round(PT, 1), round(CX + PW * S, 1), round(PB, 1)],
        "gutter": round(CX, 1),
        "outer": [round(COVER[0] - HINGE * S, 1), round(COVER[1], 1), round(COVER[2] + HINGE * S, 1), round(COVER[3], 1)],
    }
    with open(os.path.join(OUT, "T_Manual_Book.layout.json"), "w", encoding="utf-8") as fh:
        json.dump(layout, fh, indent=2)
    print("wrote", OUT, layout)



if __name__ == "__main__":
    main()
