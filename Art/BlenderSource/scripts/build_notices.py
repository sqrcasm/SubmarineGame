"""Storytelling props for the station and the sub: pinned paper notices, an expedition chalkboard, a memorial plaque
and a torn log page. One 2048x1024 atlas (4x2 cells of 512 px) holds every face. The lettering is rendered by
Blender's built-in text font (as for the signs) and finished in numpy: paper foxing and folds, chalk dust, engraved
brass.

Playtest PT-008 adds the pre-dive checklist at the gangway: an enamelled steel board on a post (two cells wide, Barlow
Condensed) with a NEXT triangle and a DONE dot per step. The lamp jewels are separate child objects (Lamp_Next_i,
Lamp_Done_i) so LaunchChecklist can light them.

Run: blender -b --factory-startup -P build_notices.py
Outputs: Assets/Art/Textures/Props/T_Prop_Notices_{BC,N,MAS}.png, Assets/Art/Props/SM_Notice_*.fbx
Pivot: back-centre of each plate (mount on a wall face; it faces +Z), bottom edge at y = 0. The checklist board stands
on the floor: pivot at the foot of its post, face toward +Z.
"""
import math
import os
import sys

import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blib  # noqa: E402
import texlib  # noqa: E402
from blib import MB  # noqa: E402

TEX_DIR = os.path.join(blib.ROOT, "Assets", "Art", "Textures", "Props")
OUT = os.path.join(blib.ROOT, "Assets", "Art", "Props")
COLS, ROWS, CELL = 4, 2, 512
W, H = COLS * CELL, ROWS * CELL
WORLD_CELL = 2.0 / COLS
FONT_DIR = os.path.join(blib.ROOT, "Art", "FontSource")
FONTS = {"bold": "barlowcondensed_BarlowCondensed-Bold.ttf", "semibold": "barlowcondensed_BarlowCondensed-SemiBold.ttf"}
SPAN = {"Checklist": 2}       # atlas cells across (the rest take one)

# Pre-dive checklist board (metres, Unity space, face toward +Z): plate size, its bottom edge, the lamp columns as
# fractions across the plate (left to right as read) and the step rows as fractions down it.
# Milestone 3 adds step 3 (the air banks): seven rows on a plate grown to 0.88 x 0.44 m, still 2:1 like its two atlas
# cells, so the jewels' bezels keep 3.7 cm between rows.
CHECK_W, CHECK_H, CHECK_Y0 = 0.88, 0.44, 1.22
CHECK_COLS = (0.855, 0.93)
CHECK_ROWS = (0.31, 0.395, 0.48, 0.565, 0.65, 0.735, 0.82)

# key, style, plate size (w, h) in metres, lines [(text, size relative to the plate height, y from the top 0..1, align,
# optional {"x": left edge 0..1, "maxw": width 0..1, "font": FONTS key})]
NOTICES = [
    ("Crews", "paper", (0.30, 0.42), [
        ("NOTICE TO ALL CREWS", 0.060, 0.11, "C"),
        ("If your lamps fail below", 0.036, 0.27, "C"),
        ("three hundred metres,", 0.036, 0.34, "C"),
        ("TURN BACK.", 0.050, 0.43, "C"),
        ("No salvage is worth a hull.", 0.036, 0.54, "C"),
        ("Report every knock, scrape or", 0.032, 0.66, "C"),
        ("light you cannot account for", 0.032, 0.72, "C"),
        ("to the office before you sell.", 0.032, 0.78, "C"),
        ("- Harbourmaster E. Oyelaran", 0.030, 0.90, "C"),
    ]),
    ("Missing", "paper", (0.30, 0.42), [
        ("MISSING", 0.120, 0.13, "C"),
        ("SUBMERSIBLE", 0.042, 0.29, "C"),
        ("PERSEVERANCE", 0.064, 0.37, "C"),
        ("Crew of three.", 0.036, 0.50, "C"),
        ("Last heard 14th November,", 0.034, 0.58, "C"),
        ("bearing 012, 340 metres.", 0.034, 0.64, "C"),
        ("Any word to the station office.", 0.032, 0.76, "C"),
        ("REWARD", 0.060, 0.88, "C"),
    ]),
    ("Rates", "paper", (0.42, 0.30), [
        ("THE EXCHANGE BUYS", 0.085, 0.16, "C"),
        ("brass  -  copper  -  instruments", 0.052, 0.38, "C"),
        ("lanterns  -  curiosities", 0.052, 0.52, "C"),
        ("NO BONES. NO EXCEPTIONS.", 0.066, 0.74, "C"),
        ("- M.", 0.050, 0.89, "C"),
    ]),
    ("LogPage", "torn", (0.22, 0.30), [
        ("Day 9 -", 0.060, 0.12, "L"),
        ("The knocking again, under", 0.044, 0.27, "L"),
        ("the keel, keeping pace with", 0.044, 0.35, "L"),
        ("us. Arnaud says it is only", 0.044, 0.43, "L"),
        ("the cold working the plates.", 0.044, 0.51, "L"),
        ("Arnaud did not hear", 0.044, 0.65, "L"),
        ("the second set.", 0.044, 0.73, "L"),
    ]),
    ("Chalkboard", "slate", (1.20, 0.80), [
        ("EXPEDITIONS", 0.110, 0.14, "C"),
        ("SUNKEN CHAPEL      420 m out   140 m down   OPEN", 0.052, 0.36, "C"),
        ("DROWNED FOUNDRY    950 m out   260 m down   OPEN", 0.052, 0.50, "C"),
        ("TRENCH CATHEDRAL   closed by order", 0.052, 0.64, "C"),
        ("Fuel before you sign out. Back before the lamps.", 0.040, 0.84, "C"),
    ]),
    ("Memorial", "brass", (0.60, 0.40), [
        ("IN MEMORY OF THE CREWS", 0.072, 0.13, "C"),
        ("WHO WENT DOWN FROM THIS STATION", 0.050, 0.25, "C"),
        ("AURELIA  1932   -   CORMORANT  1933", 0.044, 0.43, "C"),
        ("ST. BRENDAN  1935   -   MERIDIAN  1936", 0.044, 0.53, "C"),
        ("PERSEVERANCE  1938", 0.044, 0.63, "C"),
        ("THE DEEP KEEPS WHAT IT TAKES", 0.056, 0.84, "C"),
    ]),
    # Cells 6-7. The steps follow the real launch order; the dash CRT names the release key for the device in hand.
    ("Checklist", "enamel", (CHECK_W, CHECK_H), [
        ("PRE-DIVE CHECKLIST", 0.125, 0.10, "L", {"x": 0.035, "maxw": 0.6, "font": "bold"}),
        ("NEXT", 0.05, 0.225, "C", {"x": CHECK_COLS[0], "font": "semibold"}),
        ("DONE", 0.05, 0.225, "C", {"x": CHECK_COLS[1], "font": "semibold"}),
        ("1   PLOT A COURSE AT THE EXPEDITION BOARD", 0.068, CHECK_ROWS[0], "L", {"x": 0.035, "maxw": 0.76, "font": "semibold"}),
        ("2   FUEL FOR THE ROUND TRIP AT PUMP No. 2", 0.068, CHECK_ROWS[1], "L", {"x": 0.035, "maxw": 0.76, "font": "semibold"}),
        ("3   CHARGE THE AIR BANKS AT PUMP No. 2", 0.068, CHECK_ROWS[2], "L", {"x": 0.035, "maxw": 0.76, "font": "semibold"}),
        ("4   BOARD THE SUB BY THIS GANGWAY", 0.068, CHECK_ROWS[3], "L", {"x": 0.035, "maxw": 0.76, "font": "semibold"}),
        ("5   TAKE THE HELM", 0.068, CHECK_ROWS[4], "L", {"x": 0.035, "maxw": 0.76, "font": "semibold"}),
        ("6   RELEASE THE CLAMPS FROM THE HELM", 0.068, CHECK_ROWS[5], "L", {"x": 0.035, "maxw": 0.76, "font": "semibold"}),
        ("7   DIVE CLEAR OF THE POOL, FOLLOW THE COURSE", 0.068, CHECK_ROWS[6], "L", {"x": 0.035, "maxw": 0.76, "font": "semibold"}),
        ("HARBOURMASTER'S ORDERS.  EVERY CREW, EVERY DIVE.", 0.045, 0.935, "L", {"x": 0.035, "maxw": 0.76, "font": "semibold"}),
    ]),
]

STYLE = {
    # background, ink
    # Aged paper, not white: under the cage lamps the first version read as glowing white cards.
    "paper": ((0.64, 0.6, 0.5), (0.08, 0.07, 0.065)),
    "torn": ((0.6, 0.55, 0.45), (0.09, 0.11, 0.19)),        # blue-black ink
    "slate": ((0.075, 0.085, 0.085), (0.86, 0.86, 0.80)),   # chalk
    "brass": ((0.58, 0.44, 0.20), (0.10, 0.075, 0.04)),     # engraved and filled
    # Vitreous enamel on steel (BONE, aged like the paper so it doesn't glow under the cages); INK lettering.
    "enamel": ((0.55, 0.52, 0.44), (0.1, 0.09, 0.085)),
}
ENAMEL_BAND = 0.2                                     # dark title band, fraction of the plate height
ENAMEL_IRON = np.array([0.1, 0.086, 0.078], np.float32)
ENAMEL_BONE = np.array([0.8, 0.77, 0.69], np.float32)
ENAMEL_RUST = np.array([0.5, 0.15, 0.09], np.float32)


def span(i):
    return SPAN.get(NOTICES[i][0], 1)


def cell_of(i):
    """First atlas cell of item i (items fill the cells in order; a wide item takes `span` cells of one row)."""
    return sum(span(k) for k in range(i))


def cell_px(i):
    """Pixel rectangle (x0, y0, x1, y1) of item i's whole cell run."""
    c = cell_of(i)
    x0, y0 = (c % COLS) * CELL, (c // COLS) * CELL
    return x0, y0, x0 + CELL * span(i), y0 + CELL


def region_px(i):
    """Pixel rectangle (x0, y0, x1, y1), y down, of item i's face inside its cells (aspect = plate aspect)."""
    w, h = NOTICES[i][2]
    cx0, cy0, cx1, cy1 = cell_px(i)
    cw, ch = cx1 - cx0, cy1 - cy0
    if w * ch >= h * cw:
        rw, rh = cw, int(round(cw * h / w))
    else:
        rw, rh = int(round(ch * w / h)), ch
    cx, cy = cx0 + cw // 2, cy0 + ch // 2
    return cx - rw // 2, cy - rh // 2, cx - rw // 2 + rw, cy - rh // 2 + rh


# ----------------------------------------------------------------------------------------------------------------------
# lettering
# ----------------------------------------------------------------------------------------------------------------------

def render_lettering():
    blib.reset_scene()
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = W, H
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = False
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    world = bpy.data.worlds.new("Black")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0, 0, 0, 1)
    scene.world = world
    white = bpy.data.materials.new("TextWhite")
    white.use_nodes = True
    nt = white.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    em = nt.nodes.new("ShaderNodeEmission")
    em.inputs["Color"].default_value = (1, 1, 1, 1)
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    nt.links.new(em.outputs[0], out.inputs[0])
    cam_data = bpy.data.cameras.new("Cam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = 2.0
    cam = bpy.data.objects.new("Cam", cam_data)
    cam.location = (0, 0, 5)
    scene.collection.objects.link(cam)
    scene.camera = cam

    px_to_world = 2.0 / W
    fonts = {}
    for i, (_, _, _, lines) in enumerate(NOTICES):
        x0, y0, x1, y1 = region_px(i)
        rw, rh = (x1 - x0) * px_to_world, (y1 - y0) * px_to_world
        left = -1.0 + x0 * px_to_world
        top = 0.5 - y0 * px_to_world
        margin = 0.08 * rw
        for line in lines:
            text, size, y, align = line[:4]
            opts = line[4] if len(line) > 4 else {}
            curve = bpy.data.curves.new("Text", type="FONT")
            curve.body = text
            curve.size = size * rh
            curve.align_x = "CENTER" if align == "C" else "LEFT"
            curve.align_y = "CENTER"
            if "font" in opts:
                key = opts["font"]
                if key not in fonts:
                    fonts[key] = bpy.data.fonts.load(os.path.join(FONT_DIR, FONTS[key]))
                curve.font = fonts[key]
            obj = bpy.data.objects.new("Text", curve)
            scene.collection.objects.link(obj)
            obj.data.materials.append(white)
            if "x" in opts:
                x = left + opts["x"] * rw
            else:
                x = left + rw / 2 if align == "C" else left + margin
            obj.location = (x, top - y * rh, 0)
            bpy.context.view_layer.update()
            maxw = opts["maxw"] * rw if "maxw" in opts else rw - 2 * margin
            fit = min(1.0, maxw / max(obj.dimensions.x, 1e-5))
            obj.scale = (fit, fit, 1)

    path = os.path.join(blib.PREVIEW_DIR, "notices_mask.png")
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(path)
    return np.array(img.pixels[:], dtype=np.float32).reshape(H, W, 4)[::-1, :, 0]


# ----------------------------------------------------------------------------------------------------------------------
# finishing
# ----------------------------------------------------------------------------------------------------------------------

def finish(mask):
    bc = np.zeros((H, W, 3), np.float32)
    height = np.zeros((H, W), np.float32)
    metal = np.zeros((H, W), np.float32)
    smooth = np.full((H, W), 0.2, np.float32)
    grime = texlib.normalize(texlib.fbm((H, W), beta=2.2, seed=71))
    fibre = texlib.normalize(texlib.fbm((H, W), beta=0.9, seed=72))
    fox = texlib.normalize(texlib.fbm((H, W), beta=1.3, seed=73))
    smear = texlib.normalize(texlib.directional_blur(texlib.fbm((H, W), beta=1.6, seed=74), 30, axis=1))
    erode = texlib.normalize(texlib.fbm((H, W), beta=1.0, seed=75))
    chips = texlib.normalize(texlib.fbm((H, W), beta=2.4, seed=77))    # broad blobs: a few chips, not speckle
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)

    for i, (key, style, _, _) in enumerate(NOTICES):
        x0, y0, x1, y1 = region_px(i)
        # Fill the whole cell with the background so mip levels do not bleed black into the edges.
        cx0, cy0, cx1, cy1 = cell_px(i)
        cell = (slice(cy0, cy1), slice(cx0, cx1))
        shape = (cy1 - cy0, cx1 - cx0)
        bg, ink = (np.array(c, np.float32) for c in STYLE[style])
        m = mask[cell].copy()
        lx, ly = xx[cell] - x0, yy[cell] - y0
        rw, rh = x1 - x0, y1 - y0
        edge = np.minimum(np.minimum(lx, rw - 1 - lx), np.minimum(ly, rh - 1 - ly))
        col = np.broadcast_to(bg, shape + (3,)).copy()
        h = np.zeros(shape, np.float32)
        if style in ("paper", "torn"):
            col *= (0.9 + 0.1 * fibre[cell])[:, :, None]
            spots = np.clip((fox[cell] - 0.74) * 3.5, 0, 1) * 0.35
            col *= (1 - spots[:, :, None] * np.array([0.25, 0.45, 0.8], np.float32))
            water = np.clip((grime[cell] - 0.6) * 2.5, 0, 1)
            col *= (1 - 0.18 * water)[:, :, None]
            # Fold lines: one across, one down the middle (the notices came folded in the post).
            fold = np.exp(-((ly - rh * 0.5) / 2.0) ** 2) + np.exp(-((lx - rw * 0.5) / 2.0) ** 2) * (0.6 if style == "paper" else 0.0)
            col *= (1 - 0.08 * np.clip(fold, 0, 1))[:, :, None]
            col *= (0.85 + 0.15 * np.clip(edge / 25.0, 0, 1))[:, :, None]      # edges darkened by handling
            ink_amt = m * (0.8 + 0.2 * erode[cell])
            col = col * (1 - ink_amt[:, :, None]) + ink * ink_amt[:, :, None]
            h = fibre[cell] * 0.2 - fold * 0.4
            smooth[cell] = 0.12 + 0.05 * m
        elif style == "slate":
            col *= (0.85 + 0.25 * grime[cell])[:, :, None]
            dust = np.clip(smear[cell] - 0.45, 0, 1) * 0.5
            col = col + dust[:, :, None] * 0.12                                # wiped chalk haze
            chalk = m * np.clip(0.55 + 0.6 * erode[cell], 0, 1)
            col = col * (1 - chalk[:, :, None]) + ink * chalk[:, :, None]
            h = grime[cell] * 0.15 + chalk * 0.1
            smooth[cell] = 0.18 - 0.08 * chalk
        elif style == "enamel":
            # A dark title band with BONE lettering, INK steps, the footer in RUST, a ruled border; chipped where boots
            # and trolleys caught it (edges first), black iron in the chips and a rust halo round them.
            band = (ly < rh * ENAMEL_BAND).astype(np.float32)[:, :, None]
            foot = (ly > rh * 0.885).astype(np.float32)[:, :, None]
            col *= (0.95 + 0.07 * fibre[cell])[:, :, None]
            col = col * (1 - band) + ENAMEL_IRON * band
            ink_col = ENAMEL_BONE * band + (ENAMEL_RUST * foot + ink * (1 - foot)) * (1 - band)
            ink_amt = (m * (0.92 + 0.08 * erode[cell]))[:, :, None]
            col = col * (1 - ink_amt) + ink_col * ink_amt
            rule = ((edge > 11) & (edge < 14)).astype(np.float32) * (1 - band[:, :, 0])
            col = col * (1 - rule[:, :, None]) + ink * rule[:, :, None]
            # Chips only along the edges (where trolleys and boots catch it), never through the lettering.
            near_text = (texlib.blur(m, 5.0) > 0.01).astype(np.float32)
            edge_w = np.clip(1 - edge / 40.0, 0, 1) ** 2
            wear = 0.55 * chips[cell] + 0.5 * edge_w + 0.06 * (erode[cell] - 0.5)
            chip = np.clip((wear - 0.9) * 20, 0, 1) * (1 - near_text)
            halo = np.clip(np.clip((wear - 0.84) * 8, 0, 1) - chip, 0, 1) * 0.5 * (1 - 0.7 * near_text)
            col = col * (1 - halo[:, :, None]) + np.array([0.3, 0.13, 0.06], np.float32) * halo[:, :, None]
            col = col * (1 - chip[:, :, None]) + np.array([0.08, 0.075, 0.07], np.float32) * chip[:, :, None]
            col *= (1 - 0.14 * np.clip(ly / rh, 0, 1) * grime[cell])[:, :, None]     # grime settles low
            h = -0.6 * chip + 0.05 * fibre[cell]
            smooth[cell] = 0.6 - 0.38 * chip - 0.12 * grime[cell]
        else:   # brass
            patina = np.clip((grime[cell] - 0.4) * 1.5, 0, 1)
            col *= (0.95 + 0.1 * fibre[cell])[:, :, None]
            col = col * (1 - 0.35 * patina[:, :, None]) + np.array([0.18, 0.24, 0.16], np.float32) * 0.35 * patina[:, :, None]
            border = ((edge > 10) & (edge < 15)).astype(np.float32)
            engraved = np.clip(m + border, 0, 1)
            col = col * (1 - engraved[:, :, None]) + ink * engraved[:, :, None]
            h = -engraved * 0.8 + np.clip(edge / 8.0, 0, 1) * 0.3
            metal[cell] = 0.85 * (1 - engraved)
            smooth[cell] = 0.55 - 0.25 * patina - 0.3 * engraved
        if style == "torn":
            # A ragged torn top edge, painted as frayed, darkened paper (the plate itself stays a simple quad).
            ragged = 6 + 12 * texlib.normalize(texlib.fbm(CELL, beta=1.4, seed=76))[0:1, :]
            fray = np.clip(1 - (ly - ragged) / 6.0, 0, 1)
            col = col * (1 - 0.55 * fray[:, :, None]) + np.array([0.30, 0.25, 0.18], np.float32) * 0.55 * fray[:, :, None]
        bc[cell] = col
        height[cell] = h

    normal = texlib.normal_from_height(texlib.blur(height, 0.8), strength=5.0)
    mas = texlib.mas(metal, np.ones((H, W), np.float32), np.clip(smooth, 0.03, 0.9))
    return bc, normal, mas


# ----------------------------------------------------------------------------------------------------------------------
# meshes
# ----------------------------------------------------------------------------------------------------------------------

MAT = "M_Prop_Notices"
BRASS, WOOD, IRON = "M_Kit_Brass", "M_Kit_Wood", "M_Kit_IronPlate"
blib.MAT_TEX[MAT] = ("Props/T_Prop_Notices_BC", "Props/T_Prop_Notices_N", "Props/T_Prop_Notices_MAS")
blib.TILE[MAT] = (1.0, 1.0)


def face_uvs(i, inset=2):
    x0, y0, x1, y1 = region_px(i)
    u0, u1 = (x0 + inset) / W, (x1 - inset) / W
    v0, v1 = 1 - (y1 - inset) / H, 1 - (y0 + inset) / H
    return u0, u1, v0, v1


JEWEL_AMBER, JEWEL_GREEN = "M_Lamp_JewelAmber", "M_Lamp_JewelGreen"
PAINT_BLACK, OCHRE, HAZARD = "M_Kit_PaintBlack", "M_Kit_PaintOchre", "M_Kit_Hazard"
blib.FLAT[JEWEL_AMBER] = ((0.55, 0.28, 0.04), 0.0, 0.12, 0.0)
blib.FLAT[JEWEL_GREEN] = ((0.12, 0.32, 0.16), 0.0, 0.12, 0.0)


def check_lamp_xy(col, row):
    """Checklist lamp centre (Unity space): x as built (+X is the reader's left), y up from the floor."""
    return CHECK_W / 2 - CHECK_COLS[col] * CHECK_W, CHECK_Y0 + CHECK_H * (1.0 - CHECK_ROWS[row])


def tri_jewel(mb):
    """The NEXT lamp: an upward triangle (the caution shape) with a faceted top, face toward +Z."""
    r, t, apex = 0.0135, 0.002, 0.0068
    pts = [(0.0, r), (-r * 0.866, -r / 2), (r * 0.866, -r / 2)]
    for k in range(3):
        a, b = pts[k], pts[(k + 1) % 3]
        mx, my = (a[0] + b[0]) / 2, (a[1] + b[1]) / 2
        mb.poly([(a[0], a[1], 0), (b[0], b[1], 0), (b[0], b[1], t), (a[0], a[1], t)], JEWEL_AMBER, normal_u=(mx, my, 0))
        mb.poly([(a[0], a[1], t), (b[0], b[1], t), (0, 0, apex)], JEWEL_AMBER, normal_u=(mx, my, 0.6 * r))


def dot_jewel(mb):
    """The DONE lamp: a domed round jewel (the OK shape), face toward +Z."""
    prof = [(0.0, 0.0), (0.012, 0.0), (0.0118, 0.0018), (0.0102, 0.0042), (0.0068, 0.0062), (0.0, 0.0072)]
    mb.lathe(prof, JEWEL_GREEN, segments=20, m=blib._frame((0, 0, 0), (0, 0, 1)))


def build_checklist(i):
    """The pre-dive checklist board (PT-008): enamel plate in a black steel frame on a post with a hazard sleeve, a
    NEXT triangle and a DONE dot per step in brass bezels. The jewels are child objects for LaunchChecklist."""
    key, _, (w, h), _ = NOTICES[i]
    u0, u1, v0, v1 = face_uvs(i)
    mb = MB(f"SM_Notice_{key}")
    y0, y1 = CHECK_Y0, CHECK_Y0 + h
    zb, zf = 0.035, 0.06                       # the frame's back and front faces
    mb.box((0, 0.012, 0), (0.34, 0.024, 0.34), IRON, bevel=0.004)
    for sx in (-1, 1):
        for sz in (-1, 1):
            mb.cylinder((sx * 0.13, 0.024, sz * 0.13), (sx * 0.13, 0.034, sz * 0.13), 0.011, IRON, segments=6)
    mb.cylinder((0, 0.024, 0), (0, 0.32, 0), 0.036, HAZARD, segments=16)          # shin-height hazard sleeve
    mb.cylinder((0, 0.32, 0), (0, y1 + 0.03, 0), 0.03, OCHRE, segments=16)
    mb.cylinder((0, y1 + 0.03, 0), (0, y1 + 0.045, 0), 0.034, OCHRE, segments=16)
    for by in (y0 + 0.08, y1 - 0.08):
        mb.cylinder((0, by - 0.025, 0), (0, by + 0.025, 0), 0.037, IRON, segments=16)
        mb.box((0, by, 0.02), (0.12, 0.05, 0.03), IRON, bevel=0.003)
    mb.box((0, (y0 + y1) / 2, (zb + zf) / 2), (w + 0.04, h + 0.04, zf - zb), PAINT_BLACK, bevel=0.004)
    lip = 0.012
    for (cx, cy, sw, sh) in ((0, y1 + lip / 2, w + 2 * lip, lip), (0, y0 - lip / 2, w + 2 * lip, lip),
                             (-w / 2 - lip / 2, (y0 + y1) / 2, lip, h), (w / 2 + lip / 2, (y0 + y1) / 2, lip, h)):
        mb.box((cx, cy, zf + 0.003), (sw, sh, 0.006), PAINT_BLACK, bevel=0.002)
    zl = zf + 0.0008
    # The face looks along +Z, so a reader has +X on their left: U runs from +X to -X.
    mb.poly([(-w / 2, y0, zl), (w / 2, y0, zl), (w / 2, y1, zl), (-w / 2, y1, zl)], MAT, normal_u=(0, 0, 1),
            uvs=[(u1, v0), (u0, v0), (u0, v1), (u1, v1)])
    for (sx, sy) in ((-1, -1), (1, -1), (-1, 1), (1, 1)):
        px, py = sx * (w / 2 - 0.018), (y0 + y1) / 2 + sy * (h / 2 - 0.018)
        mb.cylinder((px, py, zl), (px, py, zl + 0.004), 0.0062, BRASS, segments=8)
    for row in range(len(CHECK_ROWS)):
        for col in range(2):
            x, y = check_lamp_xy(col, row)
            mb.cylinder((x, y, zl), (x, y, zl + 0.0012), 0.0128, PAINT_BLACK, segments=20)
            mb.ring((x, y, zl + 0.003), (0, 0, 1), 0.0175, 0.0128, 0.006, BRASS, segments=20)
    root = mb.build()
    for row in range(len(CHECK_ROWS)):
        for col, (name, fn) in enumerate((("Lamp_Next", tri_jewel), ("Lamp_Done", dot_jewel))):
            x, y = check_lamp_xy(col, row)
            blib.mesh_at(f"{name}_{row}", blib.trs((x, y, zl + 0.0012)), fn, parent=root, weighted=False)
    return root


def build_notice(i):
    key, style, (w, h), _ = NOTICES[i]
    if style == "enamel":
        return build_checklist(i)
    mb = MB(f"SM_Notice_{key}")
    u0, u1, v0, v1 = face_uvs(i)
    if style in ("paper", "torn"):
        d = 0.004
        # The face looks along +Z, so a viewer in front has +X on their left: U runs from +X to -X.
        mb.poly([(-w / 2, 0, d), (w / 2, 0, d), (w / 2, h, d), (-w / 2, h, d)], MAT, normal_u=(0, 0, 1),
                uvs=[(u1, v0), (u0, v0), (u0, v1), (u1, v1)])
        for px in ((-w / 2 + 0.025, w / 2 - 0.025) if style == "paper" else (0.0,)):
            mb.cylinder((px, h - 0.022, d), (px, h - 0.022, d + 0.006), 0.006, BRASS, segments=8)
    elif style == "slate":
        d = 0.03
        mb.box((0, h / 2, d / 2), (w, h, d), IRON, faces=("+x", "-x", "+y", "-y", "-z"))
        mb.poly([(-w / 2, 0, d), (w / 2, 0, d), (w / 2, h, d), (-w / 2, h, d)], MAT, normal_u=(0, 0, 1),
                uvs=[(u1, v0), (u0, v0), (u0, v1), (u1, v1)])
        f = 0.05
        for (cx, cy, sw, sh) in ((0, h + f / 2, w + 2 * f, f), (0, -f / 2, w + 2 * f, f), (-w / 2 - f / 2, h / 2, f, h), (w / 2 + f / 2, h / 2, f, h)):
            mb.box((cx, cy, d / 2 + 0.01), (sw, sh, d + 0.02), WOOD, bevel=0.008)
        mb.box((0, -f - 0.015, 0.06), (w * 0.8, 0.03, 0.08), WOOD, bevel=0.006)          # chalk ledge
        for cx in (-0.2, 0.05):
            mb.cylinder((cx - 0.04, -f + 0.008, 0.07), (cx + 0.04, -f + 0.008, 0.07), 0.007, "M_Kit_PaintCream", segments=6)
    else:   # brass plaque
        d = 0.012
        mb.box((0, h / 2, d / 2), (w, h, d), BRASS, bevel=0.004, faces=("+x", "-x", "+y", "-y", "-z"))
        mb.poly([(-w / 2, 0, d), (w / 2, 0, d), (w / 2, h, d), (-w / 2, h, d)], MAT, normal_u=(0, 0, 1),
                uvs=[(u1, v0), (u0, v0), (u0, v1), (u1, v1)])
        for (sx, sy) in ((-1, -1), (1, -1), (-1, 1), (1, 1)):
            mb.cylinder((sx * (w / 2 - 0.025), h / 2 + sy * (h / 2 - 0.025), d), (sx * (w / 2 - 0.025), h / 2 + sy * (h / 2 - 0.025), d + 0.004),
                        0.009, BRASS, segments=8)
    return mb.build()


def main():
    os.makedirs(blib.PREVIEW_DIR, exist_ok=True)
    mask = render_lettering()
    bc, normal, mas = finish(mask)
    texlib.save_png(os.path.join(TEX_DIR, "T_Prop_Notices_BC.png"), bc)
    texlib.save_png(os.path.join(TEX_DIR, "T_Prop_Notices_N.png"), normal)
    texlib.save_png(os.path.join(TEX_DIR, "T_Prop_Notices_MAS.png"), mas)
    texlib.save_png(os.path.join(blib.PREVIEW_DIR, "notices_preview.png"), bc)
    blib.reset_scene()
    for i in range(len(NOTICES)):
        o = build_notice(i)
        blib.export_fbx(os.path.join(OUT, o.name + ".fbx"), [o])
        print(f"NOTICE {o.name} tris={blib.tri_count([o, *o.children_recursive])}")


main()
