"""The diver's manual on its lectern (D-157): a cast-iron reading stand by the gangway with the manual lying open on a
slanted oak desk. The book's top is the open book make_manual.py draws (Assets/UI/Manual/T_Manual_Book.png, cropped
to its boards), with greeked type and the ornamental rule on the left page and one of the plates build_manual_plates.py
inks on the right, so the prop is the same book the player then reads. The pages bulge out of the gutter in the mesh
as they do in the drawing.

Run after make_manual.py (and build_manual_plates.py, for the plate): blender -b --factory-startup -P build_manual_lectern.py
Outputs: Assets/Art/Textures/Props/T_Prop_Manual_{BC,N,MAS}.png, Assets/Art/Props/SM_Prop_Manual.fbx
Pivot: centre of the foot on the floor; the reader stands on the +Z side.
"""
import json
import math
import os
import sys

import numpy as np
import OpenImageIO as oiio

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blib  # noqa: E402
import texlib  # noqa: E402
from blib import MB  # noqa: E402

MANUAL = os.path.join(blib.ROOT, "Assets", "UI", "Manual")
TEX_DIR = os.path.join(blib.ROOT, "Assets", "Art", "Textures", "Props")
OUT = os.path.join(blib.ROOT, "Assets", "Art", "Props")

# Atlas: the book's top across the full width, the page-edge strip below it, leather fill elsewhere.
W = H = 2048
EDGE_Y0, EDGE_Y1 = 1560, 1688
LEATHER = np.array([0.17, 0.10, 0.07], np.float32)
INK = np.array([0.23, 0.14, 0.085], np.float32)
RUBRIC = np.array([0.48, 0.17, 0.09], np.float32)
GREEN = np.array([0.18, 0.40, 0.20], np.float32)

LAYOUT = json.load(open(os.path.join(MANUAL, "T_Manual_Book.layout.json")))
CX0, CY0, CX1, CY1 = LAYOUT["cover"]
PL, PR = LAYOUT["pageLeft"], LAYOUT["pageRight"]
GUTTER = LAYOUT["gutter"]
BOOK_H = int(round(W * (CY1 - CY0) / (CX1 - CX0)))
SX = W / (CX1 - CX0)
STACK_Y = PL[3] + 22          # where the near wall of the page block stands (the drawn stack is just below the page)

# Lectern (metres, Unity space, reader on +Z).
YC = 1.06                     # desk surface at the column axis
TILT = 18.0                   # desk slope toward the reader, degrees
DESK_W, DESK_D, DESK_T = 0.60, 0.40, 0.028
BOOK_W = 0.50
BOOK_D = BOOK_W * (CY1 - CY0) / (CX1 - CX0)
BOOK_Z = DESK_D / 2 - 0.002 - BOOK_D / 2      # the book rests against the lip
BOARD = 0.006                 # board thickness under the page block
M_PER_PX = BOOK_W / (CX1 - CX0)
PAGE_W_M = (PL[2] - PL[0]) * M_PER_PX

MAT = "M_Prop_Manual"
WOOD, IRON, BRASS, PAINT, LEATHER_MAT = "M_Kit_Wood", "M_Kit_IronPlate", "M_Kit_Brass", "M_Kit_PaintBlack", "M_Kit_Leather"
blib.MAT_TEX[MAT] = ("Props/T_Prop_Manual_BC", "Props/T_Prop_Manual_N", "Props/T_Prop_Manual_MAS")
blib.TILE[MAT] = (1.0, 1.0)


# ----------------------------------------------------------------------------------------------------------------------
# texture
# ----------------------------------------------------------------------------------------------------------------------

def load(path, box=None, size=None):
    """RGBA float array (premultiplied, as OpenImageIO reads PNG), optionally cut to box and resized to size (w, h)."""
    buf = oiio.ImageBuf(path)
    if box is not None:
        x0, y0, x1, y1 = (int(round(v)) for v in box)
        buf = oiio.ImageBufAlgo.cut(buf, oiio.ROI(x0, x1, y0, y1))
    if size is not None:
        buf = oiio.ImageBufAlgo.resize(buf, roi=oiio.ROI(0, size[0], 0, size[1], 0, 1, 0, buf.spec().nchannels))
    s = buf.spec()
    a = np.asarray(buf.get_pixels(oiio.FLOAT), np.float32).reshape(s.height, s.width, s.nchannels)
    if s.nchannels == 3:
        a = np.concatenate([a, np.ones(a.shape[:2] + (1,), np.float32)], axis=2)
    return a


def atlas_box(box):
    x0, y0, x1, y1 = box
    return ((x0 - CX0) * SX, (y0 - CY0) * SX, (x1 - CX0) * SX, (y1 - CY0) * SX)


class Ink:
    """Greeked type: words as x-height bars with ascender and descender strokes and capitals, which reads as a printed
    page at the size the prop is seen at."""

    def __init__(self, shape, seed):
        self.cov = np.zeros(shape, np.float32)
        self.col = np.zeros(shape + (3,), np.float32)
        self.rng = np.random.default_rng(seed)

    def rect(self, x0, y0, x1, y1, color, amount=1.0):
        h, w = self.cov.shape
        xa, xb = int(max(0, math.floor(x0))), int(min(w, math.ceil(x1)))
        ya, yb = int(max(0, math.floor(y0))), int(min(h, math.ceil(y1)))
        if xa >= xb or ya >= yb:
            return
        self.cov[ya:yb, xa:xb] = np.maximum(self.cov[ya:yb, xa:xb], amount)
        self.col[ya:yb, xa:xb] = color

    def word(self, x, base, em, chars, color, cap=False, bold=False):
        cw = 0.48 * em * (1.08 if bold else 1.0)
        xh, asc, desc = 0.45 * em, 0.72 * em, 0.22 * em
        stem = max(1.0, (0.12 if bold else 0.085) * em)
        w = chars * cw
        if cap:
            self.rect(x, base - 0.68 * em, x + 1.4 * stem, base, color, 0.9)
            self.rect(x, base - 0.68 * em, x + 0.5 * em, base - 0.68 * em + stem, color, 0.85)
            self.rect(x, base - xh, x + 0.5 * em, base, color, 0.5)
            x0 = x + 0.58 * em
        else:
            x0 = x
        self.rect(x0, base - xh, x + w, base, color, 0.6 if not bold else 0.72)
        for k in range(chars):
            r = self.rng.random()
            px = x0 + (k + 0.3) * cw
            if px + stem > x + w:
                break
            if r < 0.22:
                self.rect(px, base - asc, px + stem, base, color, 0.9)
            elif r < 0.32:
                self.rect(px, base, px + stem, base + desc, color, 0.9)
        return w

    def line(self, x0, x1, base, em, justify=True, words=None, color=INK, indent=0.0, place=-1):
        """One line of words between x0 and x1; justified unless it ends a paragraph. Returns nothing."""
        rng = self.rng
        lens = words or []
        if not lens:
            room = x1 - x0 - indent
            used = 0.0
            while True:
                n = int(rng.choice([2, 3, 3, 4, 4, 5, 5, 6, 7, 8, 9, 10]))
                wlen = n * 0.48 * em
                if used + wlen > room:
                    break
                lens.append(n)
                used += wlen + 0.3 * em
        if not lens:
            return
        widths = [n * 0.48 * em for n in lens]
        gap = (x1 - x0 - indent - sum(widths)) / max(1, len(lens) - 1) if justify and len(lens) > 1 else 0.3 * em
        x = x0 + indent
        for i, n in enumerate(lens):
            c = GREEN if i == place else color
            self.word(x, base, em, n, c, cap=(i == 0 and indent > 0) or rng.random() < 0.06)
            x += widths[i] + gap

    def centered(self, cx, base, em, lens, color, bold=False, cap=True, spacing=0.35):
        widths = [n * 0.48 * em * (1.08 if bold else 1.0) for n in lens]
        total = sum(widths) + spacing * em * (len(lens) - 1)
        x = cx - total / 2
        for n, w in zip(lens, widths):
            self.word(x, base, em, n, color, cap=cap, bold=bold)
            x += w + spacing * em


def greek_left_page(ink, box, book_h_px, divider):
    """Lays out a chapter page the way BookView sets it: eyebrow, title, italic standfirst, justified paragraphs with
    indented first lines (one place name in green), the rule and a numbered list, and the folio."""
    x0, y0, x1, y1 = box
    pw, ph = x1 - x0, y1 - y0
    left, right = x0 + pw * 0.12, x1 - pw * 0.095
    cx = (left + right) / 2
    y = y0 + ph * 0.072
    em_p = book_h_px * 0.0200
    ink.centered(cx, y + book_h_px * 0.015, book_h_px * 0.015, [7, 2], RUBRIC, cap=False, spacing=0.6)
    y += book_h_px * 0.034
    y += book_h_px * 0.040
    ink.centered(cx, y, book_h_px * 0.040, [3, 7], INK, bold=True)
    y += book_h_px * 0.034
    ink.centered(cx, y, book_h_px * 0.021, [3, 6, 2, 4, 5], INK, cap=False, spacing=0.3)
    y += book_h_px * 0.022
    lh = em_p * 1.32
    place_line = 3
    line_no = 0
    for para, rows in enumerate((4, 5, 3)):
        for r in range(rows):
            y += lh
            last = r == rows - 1
            end = left + (right - left) * (0.35 + 0.4 * ink.rng.random()) if last else right
            ink.line(left, end, y, em_p, justify=not last, indent=(1.6 * em_p if r == 0 and para > 0 else 0.0),
                     place=(2 if line_no == place_line else -1))
            line_no += 1
    y += lh * 0.9
    # The ornamental rule, centred at 62 % of the text width.
    dw = (right - left) * 0.62
    dh = dw * divider.shape[0] / divider.shape[1]
    d = load(os.path.join(MANUAL, "T_Manual_Divider.png"), size=(int(round(dw)), max(2, int(round(dh)))))
    dx0, dy0 = int(round(cx - dw / 2)), int(round(y - dh / 2))
    hh, ww = d.shape[:2]
    a = d[:, :, 3]
    sl = (slice(dy0, dy0 + hh), slice(dx0, dx0 + ww))
    c = d[:, :, :3] / np.maximum(a[:, :, None], 1e-4)
    ink.col[sl] = np.where(a[:, :, None] > ink.cov[sl][:, :, None], c, ink.col[sl])
    ink.cov[sl] = np.maximum(ink.cov[sl], a)
    y += dh * 0.5
    em_l = book_h_px * 0.0192
    lh_l = em_l * 1.32
    for item in range(4):
        y += lh_l * 1.08
        ink.word(left + 0.2 * em_l, y, em_l, 1, RUBRIC, bold=True)
        rows = 2 if item == 1 else 1
        for r in range(rows):
            if r:
                y += lh_l
            last = r == rows - 1
            end = left + 1.6 * em_l + (right - left - 1.6 * em_l) * (0.45 + 0.5 * ink.rng.random()) if last else right
            ink.line(left + 1.6 * em_l, end, y, em_l, justify=not last)
    ink.centered(cx, y1 - ph * 0.045, book_h_px * 0.016, [1], INK, cap=False)


def plate_onto(base, cov_alpha, box, plate_path):
    """Composites a plate (ink on transparent) into box at the plate insets BookView uses, fitted to its aspect."""
    x0, y0, x1, y1 = box
    pw, ph = x1 - x0, y1 - y0
    bx0, bx1 = x0 + pw * 0.075, x1 - pw * 0.075
    by0, by1 = y0 + ph * 0.055, y1 - ph * 0.085
    probe = oiio.ImageBuf(plate_path).spec()
    aspect = probe.width / probe.height
    bw, bh = bx1 - bx0, by1 - by0
    if bw / bh > aspect:
        w, h = bh * aspect, bh
    else:
        w, h = bw, bw / aspect
    w, h = int(round(w)), int(round(h))
    px0, py0 = int(round((bx0 + bx1 - w) / 2)), int(round((by0 + by1 - h) / 2))
    p = load(plate_path, size=(w, h))
    a = p[:, :, 3:4]
    sl = (slice(py0, py0 + h), slice(px0, px0 + w))
    base[sl] = p[:, :, :3] + base[sl] * (1 - a)
    cov_alpha[sl] = np.maximum(cov_alpha[sl], a[:, :, 0])


def pick_plate():
    folder = os.path.join(MANUAL, "Plates")
    if not os.path.isdir(folder):
        return None
    files = sorted(f for f in os.listdir(folder) if f.startswith("T_Manual_Plate_") and f.endswith(".png"))
    # The diver standing alone reads from the walk up to the lectern; the busier plates turn to grey at that distance.
    for number in ("08", "00", "01", "02", "03", "04", "05", "06", "07"):
        for f in files:
            if f.startswith(f"T_Manual_Plate_{number}_"):
                return os.path.join(folder, f)
    return None


def page_edge_strip(w, h):
    """Stacked page edges seen side on: cream leaves with darker hairlines, grimy toward the boards."""
    rng = np.random.default_rng(91)
    yy = np.linspace(0, 1, h, dtype=np.float32)[:, None]
    base = np.ones((h, w, 3), np.float32) * np.array([0.82, 0.73, 0.55], np.float32)
    lines = np.zeros((h, 1), np.float32)
    for _ in range(int(h * 0.55)):
        y = rng.integers(0, h)
        lines[y] += rng.uniform(0.05, 0.22)
    wobble = texlib.normalize(texlib.fbm((h, w), beta=1.6, seed=92))
    base *= (1 - np.clip(lines, 0, 0.35))[:, :, None] * (0.94 + 0.06 * wobble[:, :, None])
    edge = np.exp(-yy / 0.12) + np.exp(-(1 - yy) / 0.12)
    base *= (1 - 0.35 * np.clip(edge, 0, 1))[:, :, None]
    return base


def build_texture():
    book = load(os.path.join(MANUAL, "T_Manual_Book.png"), box=(CX0, CY0, CX1, CY1), size=(W, BOOK_H))
    bc = np.ones((H, W, 3), np.float32) * LEATHER
    a = book[:, :, 3:4]
    bc[:BOOK_H] = book[:, :, :3] + LEATHER * (1 - a)

    book_h_px = LAYOUT["canvas"][1] * SX
    left_box = atlas_box(PL)
    right_box = atlas_box(PR)
    ink = Ink((H, W), seed=57)
    divider = load(os.path.join(MANUAL, "T_Manual_Divider.png"))
    greek_left_page(ink, left_box, book_h_px, divider)
    cov = texlib.blur(ink.cov, 0.55)
    bc = bc * (1 - cov[:, :, None]) + ink.col * cov[:, :, None]
    plate_cov = np.zeros((H, W), np.float32)
    plate = pick_plate()
    if plate:
        plate_onto(bc, plate_cov, right_box, plate)
    else:
        print("LECTERN no plate yet: right page left blank")
    bc[EDGE_Y0:EDGE_Y1] = page_edge_strip(W, EDGE_Y1 - EDGE_Y0)

    # Height for the normal map: the boards' tooling (high-passed luminance) off the pages, fibre on them, ink sunk.
    lum = bc @ np.array([0.3, 0.59, 0.11], np.float32)
    pages = np.zeros((H, W), np.float32)
    for bx0, by0, bx1, by1 in (left_box, right_box):
        pages[int(by0):int(by1), int(bx0):int(bx1)] = 1.0
    pages = texlib.blur(pages, 2.0)
    fibre = texlib.normalize(texlib.fbm((H, W), beta=1.0, seed=93))
    hp = lum - texlib.blur(lum, 6.0)
    height = hp * 2.0 * (1 - pages) + (0.12 * fibre - 0.25 * cov) * pages
    height[BOOK_H:] = 0.1 * fibre[BOOK_H:]
    normal = texlib.normal_from_height(texlib.blur(height, 0.8), strength=4.0)

    # Pewter corners, hinge and clasp are the grey, unsaturated parts of the boards.
    mx, mn = bc.max(axis=2), bc.min(axis=2)
    sat = (mx - mn) / np.maximum(mx, 1e-4)
    metal = np.clip((0.24 - sat) / 0.1, 0, 1) * np.clip((lum - 0.16) / 0.12, 0, 1) * (1 - pages)
    metal[BOOK_H:] = 0.0
    smooth = 0.14 * pages + (1 - pages) * (0.3 + 0.12 * lum) + 0.25 * metal
    smooth[EDGE_Y0:EDGE_Y1] = 0.12
    mas = texlib.mas(metal, np.ones((H, W), np.float32), np.clip(smooth, 0.03, 0.9))
    return bc, normal, mas


# ----------------------------------------------------------------------------------------------------------------------
# mesh
# ----------------------------------------------------------------------------------------------------------------------

def page_rise(g):
    """Height of a page above its board (metres) at distance g from the gutter: low in the fold, highest a quarter of
    the way out, settling toward the fore-edge."""
    return 0.004 + 0.011 * (1 - math.exp(-g / 0.026)) - 0.0035 * (g / PAGE_W_M) ** 1.6 - 0.0015 * max(0.0, (g - PAGE_W_M + 0.012) / 0.012)


def book_x(px):
    return BOOK_W / 2 - (px - CX0) * M_PER_PX           # the drawing's left is the reader's left (+X)


def book_z(py):
    return BOOK_Z - BOOK_D / 2 + (py - CY0) * M_PER_PX   # the drawing's top is away from the reader


def uv_of(px, py):
    return (px - CX0) / (CX1 - CX0), 1 - (py - CY0) * SX / H


def rise_px(px):
    return BOARD + page_rise(min(PAGE_W_M, abs(px - GUTTER) * M_PER_PX))


def page_columns():
    """Column positions (px) across both pages: dense in the fold where the curve is tight."""
    gs = [0.0, 0.0015, 0.004, 0.008, 0.013, 0.019, 0.027, 0.037, 0.05, 0.066, 0.085, 0.108, 0.135, 0.163, 0.19, 0.208]
    gs = [g for g in gs if g < PAGE_W_M - 0.006] + [PAGE_W_M - 0.006, PAGE_W_M]
    left = [GUTTER - g / M_PER_PX for g in reversed(gs)]
    right = [GUTTER + g / M_PER_PX for g in gs[1:]]
    return left + right


def build_book(mb, m):
    top = BOARD + 0.0004
    y_top, y_bot = PL[1], STACK_Y
    cols = page_columns()
    # The page block's top: strips across the bulge.
    for a, b in zip(cols, cols[1:]):
        ha, hb = rise_px(a), rise_px(b)
        pts = [(book_x(a), ha, book_z(y_top)), (book_x(b), hb, book_z(y_top)), (book_x(b), hb, book_z(y_bot)), (book_x(a), ha, book_z(y_bot))]
        uvs = [uv_of(a, y_top), uv_of(b, y_top), uv_of(b, y_bot), uv_of(a, y_bot)]
        mb.poly(pts, MAT, normal_u=(0, 1, 0), m=m, uvs=uvs)
    # The boards round the block.
    rects = [(CX0, CY0, PL[0], CY1), (PR[2], CY0, CX1, CY1), (PL[0], CY0, PR[2], y_top), (PL[0], y_bot, PR[2], CY1)]
    for x0, y0, x1, y1 in rects:
        pts = [(book_x(x0), top, book_z(y0)), (book_x(x1), top, book_z(y0)), (book_x(x1), top, book_z(y1)), (book_x(x0), top, book_z(y1))]
        uvs = [uv_of(x0, y0), uv_of(x1, y0), uv_of(x1, y1), uv_of(x0, y1)]
        mb.poly(pts, MAT, normal_u=(0, 1, 0), m=m, uvs=uvs)
    # Page edges: the near and far walls follow the bulge; the fore-edges are plain.
    v0, v1 = 1 - EDGE_Y1 / H, 1 - EDGE_Y0 / H
    span = BOOK_W

    def edge_uv(along, h):
        return along / span, v0 + (v1 - v0) * (h - top) / 0.02

    for py, n in ((y_top, (0, 0, -1)), (y_bot, (0, 0, 1))):
        z = book_z(py)
        for a, b in zip(cols, cols[1:]):
            ha, hb = rise_px(a), rise_px(b)
            xa, xb = book_x(a), book_x(b)
            pts = [(xa, top, z), (xb, top, z), (xb, hb, z), (xa, ha, z)]
            uvs = [edge_uv(BOOK_W / 2 - xa, top), edge_uv(BOOK_W / 2 - xb, top), edge_uv(BOOK_W / 2 - xb, hb), edge_uv(BOOK_W / 2 - xa, ha)]
            mb.poly(pts, MAT, normal_u=n, m=m, uvs=uvs)
    hf = BOARD + page_rise(PAGE_W_M)
    for px, n in ((PL[0], (1, 0, 0)), (PR[2], (-1, 0, 0))):
        x = book_x(px)
        za, zb = book_z(y_top), book_z(y_bot)
        pts = [(x, top, za), (x, top, zb), (x, hf, zb), (x, hf, za)]
        uvs = [edge_uv(za - book_z(CY0), top), edge_uv(zb - book_z(CY0), top), edge_uv(zb - book_z(CY0), hf), edge_uv(za - book_z(CY0), hf)]
        mb.poly(pts, MAT, normal_u=n, m=m, uvs=uvs)
    # The boards' edges, leather.
    x0, x1, z0, z1 = book_x(CX0), book_x(CX1), book_z(CY0), book_z(CY1)
    mb.box(((x0 + x1) / 2, top / 2, (z0 + z1) / 2), (abs(x1 - x0), top, abs(z1 - z0)), LEATHER_MAT, m=m, faces=("+x", "-x", "+z", "-z"))


def build_lectern():
    mb = MB("SM_Prop_Manual")
    # Cast-iron foot, bolted down, and the column.
    mb.cylinder((0, 0, 0), (0, 0.03, 0), 0.2, IRON, segments=28, radius1=0.185)
    mb.cylinder((0, 0.03, 0), (0, 0.09, 0), 0.075, IRON, segments=20, radius1=0.05)
    for k in range(4):
        ang = math.radians(45 + 90 * k)
        x, z = 0.15 * math.cos(ang), 0.15 * math.sin(ang)
        mb.cylinder((x, 0.03, z), (x, 0.042, z), 0.013, IRON, segments=6)
    top_of_column = YC - 0.07
    mb.cylinder((0, 0.09, 0), (0, top_of_column, 0), 0.032, PAINT, segments=16)
    mb.cylinder((0, 0.09, 0), (0, 0.115, 0), 0.045, BRASS, segments=20)
    mb.cylinder((0, top_of_column - 0.12, 0), (0, top_of_column - 0.095, 0), 0.043, BRASS, segments=20)
    # Desk on its bracket, tilted toward the reader, with a lip the book rests against.
    m = blib.trs((0, YC, 0), (TILT, 0, 0))
    mb.box((0, -DESK_T - 0.03, 0), (0.3, 0.06, 0.24), IRON, m=m, bevel=0.006)
    mb.box((0, -DESK_T / 2, 0), (DESK_W, DESK_T, DESK_D), WOOD, m=m, bevel=0.004)
    mb.box((0, 0.012, DESK_D / 2 + 0.011), (DESK_W, 0.05, 0.022), WOOD, m=m, bevel=0.003)
    mb.box((0, 0.0385, DESK_D / 2 + 0.011), (DESK_W - 0.02, 0.003, 0.024), BRASS, m=m)
    for sx in (-1, 1):
        mb.cylinder((sx * (DESK_W / 2 - 0.03), 0.0, DESK_D / 2 + 0.0225), (sx * (DESK_W / 2 - 0.03), 0.0, DESK_D / 2 + 0.026), 0.007, BRASS, segments=8, m=m)
    build_book(mb, m)
    return mb.build()


def main():
    os.makedirs(TEX_DIR, exist_ok=True)
    bc, normal, mas = build_texture()
    texlib.save_png(os.path.join(TEX_DIR, "T_Prop_Manual_BC.png"), bc)
    texlib.save_png(os.path.join(TEX_DIR, "T_Prop_Manual_N.png"), normal)
    texlib.save_png(os.path.join(TEX_DIR, "T_Prop_Manual_MAS.png"), mas)
    blib.reset_scene()
    o = build_lectern()
    blib.export_fbx(os.path.join(OUT, o.name + ".fbx"), [o])
    print(f"LECTERN {o.name} tris={blib.tri_count([o])} plate={pick_plate()}")


if __name__ == "__main__":
    main()
