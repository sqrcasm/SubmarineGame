"""Storytelling props for the station and the sub: pinned paper notices, an expedition chalkboard, a memorial plaque
and a torn log page. One 2048x1024 atlas (4x2 cells of 512 px) holds every face. The lettering is rendered by
Blender's built-in text font (as for the signs) and finished in numpy: paper foxing and folds, chalk dust, engraved
brass.

Run: blender -b --factory-startup -P build_notices.py
Outputs: Assets/Art/Textures/Props/T_Prop_Notices_{BC,N,MAS}.png, Assets/Art/Props/SM_Notice_*.fbx
Pivot: back-centre of each plate (mount on a wall face; it faces +Z), bottom edge at y = 0.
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

# key, style, plate size (w, h) in metres, lines [(text, size relative to the plate height, y from the top 0..1, align)]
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
]

STYLE = {
    # background, ink
    # Aged paper, not white: under the cage lamps the first version read as glowing white cards.
    "paper": ((0.64, 0.6, 0.5), (0.08, 0.07, 0.065)),
    "torn": ((0.6, 0.55, 0.45), (0.09, 0.11, 0.19)),        # blue-black ink
    "slate": ((0.075, 0.085, 0.085), (0.86, 0.86, 0.80)),   # chalk
    "brass": ((0.58, 0.44, 0.20), (0.10, 0.075, 0.04)),     # engraved and filled
}


def cell_center_world(i):
    return -1.0 + WORLD_CELL * (i % COLS + 0.5), 0.5 - WORLD_CELL * (i // COLS + 0.5)


def region_px(i):
    """Pixel rectangle (x0, y0, x1, y1), y down, of item i's face inside its cell (aspect = plate aspect)."""
    w, h = NOTICES[i][2]
    if w >= h:
        rw, rh = CELL, int(round(CELL * h / w))
    else:
        rw, rh = int(round(CELL * w / h)), CELL
    cx, cy = (i % COLS) * CELL + CELL // 2, (i // COLS) * CELL + CELL // 2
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
    for i, (_, _, _, lines) in enumerate(NOTICES):
        x0, y0, x1, y1 = region_px(i)
        rw, rh = (x1 - x0) * px_to_world, (y1 - y0) * px_to_world
        left = -1.0 + x0 * px_to_world
        top = 0.5 - y0 * px_to_world
        margin = 0.08 * rw
        for text, size, y, align in lines:
            curve = bpy.data.curves.new("Text", type="FONT")
            curve.body = text
            curve.size = size * rh
            curve.align_x = "CENTER" if align == "C" else "LEFT"
            curve.align_y = "CENTER"
            obj = bpy.data.objects.new("Text", curve)
            scene.collection.objects.link(obj)
            obj.data.materials.append(white)
            obj.location = (left + rw / 2 if align == "C" else left + margin, top - y * rh, 0)
            bpy.context.view_layer.update()
            fit = min(1.0, (rw - 2 * margin) / max(obj.dimensions.x, 1e-5))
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
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)

    for i, (key, style, _, _) in enumerate(NOTICES):
        x0, y0, x1, y1 = region_px(i)
        # Fill the whole cell with the background so mip levels do not bleed black into the edges.
        cx0, cy0 = (i % COLS) * CELL, (i // COLS) * CELL
        cell = (slice(cy0, cy0 + CELL), slice(cx0, cx0 + CELL))
        bg, ink = (np.array(c, np.float32) for c in STYLE[style])
        m = mask[cell].copy()
        lx, ly = xx[cell] - x0, yy[cell] - y0
        rw, rh = x1 - x0, y1 - y0
        edge = np.minimum(np.minimum(lx, rw - 1 - lx), np.minimum(ly, rh - 1 - ly))
        col = np.broadcast_to(bg, (CELL, CELL, 3)).copy()
        h = np.zeros((CELL, CELL), np.float32)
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


def build_notice(i):
    key, style, (w, h), _ = NOTICES[i]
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
        print(f"NOTICE {o.name} tris={blib.tri_count([o])}")


main()
