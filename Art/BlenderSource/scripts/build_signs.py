"""Station signage: a 2048x1024 sign atlas (lettering rendered by Blender from its built-in text font, finished in numpy
with enamel, grime, chips and embossed letters) plus wall-mounted sign plates whose faces map to the atlas cells.

Run: blender -b --factory-startup -P build_signs.py
Outputs: Assets/Art/Textures/Props/T_Prop_Signs_{BC,N,MAS}.png, Assets/Art/Props/SM_Sign_*.fbx, Art/BlenderSource/Signs.blend
Pivot: back-center of the plate (mount on a wall's interior face; the sign faces +Z), bottom edge at y=0.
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
W, H = 2048, 1024
COLS, ROWS = 2, 4

# (key, title, subtitle, style) in atlas order (row-major)
SIGNS = [
    ("Fuel", "FUEL", "DIESEL  ·  ELECTRIC  ·  PAY FIRST", "enamel_red"),
    ("Salvage", "SALVAGE EXCHANGE", "BRASS  ·  COPPER  ·  CURIOSITIES", "enamel_green"),
    ("Supplies", "SUPPLIES", "REQUISITIONS  ·  STORES", "enamel_green"),
    ("Workshop", "WORKSHOP", "REFITS  ·  REPAIRS", "enamel_green"),
    ("Expeditions", "EXPEDITIONS", "CHARTS  ·  CONTRACTS", "enamel_navy"),
    ("Dock", "DOCK 1", "MOON POOL ACCESS", "enamel_navy"),
    ("Hazard", "MOON POOL\nKEEP CLEAR", "", "hazard"),
    ("Station", "HADAL REST STATION", "DEPTH 40 M  ·  EST. 1931", "brass"),
]

STYLES = {
    # background, lettering, rule
    "enamel_red": ((0.42, 0.07, 0.05), (0.93, 0.88, 0.76), (0.93, 0.88, 0.76)),
    "enamel_green": ((0.07, 0.17, 0.12), (0.92, 0.87, 0.74), (0.80, 0.62, 0.30)),
    "enamel_navy": ((0.05, 0.09, 0.16), (0.90, 0.86, 0.74), (0.80, 0.62, 0.30)),
    "hazard": ((0.92, 0.66, 0.08), (0.05, 0.04, 0.03), (0.05, 0.04, 0.03)),
    "brass": ((0.55, 0.40, 0.16), (0.10, 0.07, 0.04), (0.18, 0.12, 0.06)),
}


def cell_rect(i):
    """Pixel rectangle (x0, y0, x1, y1) of atlas cell i, y down."""
    c, r = i % COLS, i // COLS
    cw, ch = W // COLS, H // ROWS
    return c * cw, r * ch, (c + 1) * cw, (r + 1) * ch


# ----------------------------------------------------------------------------------------------------------------------
# lettering masks, rendered by Blender (white text on black, orthographic, exact)
# ----------------------------------------------------------------------------------------------------------------------

def render_masks():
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

    # World units: the camera sees x in [-1, 1], y in [-0.5, 0.5]; each cell is 1.0 x 0.25.
    cam_data = bpy.data.cameras.new("Cam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = 2.0
    cam = bpy.data.objects.new("Cam", cam_data)
    cam.location = (0, 0, 5)
    scene.collection.objects.link(cam)
    scene.camera = cam

    font_name = None
    for i, (key, title, subtitle, style) in enumerate(SIGNS):
        cx = -1.0 + 0.5 + (i % COLS) * 1.0
        cy = 0.5 - 0.125 - (i // COLS) * 0.25
        two_line = "\n" in title
        has_sub = bool(subtitle)
        title_y = cy + (0.025 if has_sub else 0.0)
        t = add_text(title, (cx, title_y), 0.085 if not two_line else 0.07, white, max_width=0.86, max_height=0.15 if has_sub else 0.19)
        font_name = t.data.font.name if t.data.font else font_name
        if has_sub:
            add_text(subtitle, (cx, cy - 0.072), 0.03, white, max_width=0.8, max_height=0.04)

    path = os.path.join(blib.PREVIEW_DIR, "signs_mask.png")
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(path)
    px = np.array(img.pixels[:], dtype=np.float32).reshape(H, W, 4)[::-1, :, 0]   # flip to y-down
    print("font used:", font_name)
    return px


def add_text(body, center, size, mat, max_width, max_height):
    curve = bpy.data.curves.new("Text", type="FONT")
    curve.body = body
    curve.size = size
    curve.align_x = "CENTER"
    curve.align_y = "CENTER"
    curve.space_line = 1.05
    curve.space_character = 1.08
    obj = bpy.data.objects.new("Text", curve)
    bpy.context.scene.collection.objects.link(obj)
    obj.data.materials.append(mat)
    obj.location = (center[0], center[1], 0)
    bpy.context.view_layer.update()
    w, h = obj.dimensions.x, obj.dimensions.y
    scale = min(1.0, max_width / max(w, 1e-4), max_height / max(h, 1e-4))
    obj.scale = (scale, scale, 1)
    return obj


# ----------------------------------------------------------------------------------------------------------------------
# finishing in numpy: enamel, rules, wear, emboss
# ----------------------------------------------------------------------------------------------------------------------

def finish(mask):
    bc = np.zeros((H, W, 3), np.float32)
    height = np.zeros((H, W), np.float32)
    rough = np.zeros((H, W), np.float32)
    grime = texlib.normalize(texlib.fbm((H, W), beta=2.2, seed=11))
    speckle = texlib.normalize(texlib.fbm((H, W), beta=1.2, seed=12))
    chips = (texlib.normalize(texlib.fbm((H, W), beta=1.6, seed=13)) > 0.83).astype(np.float32)
    streaks = texlib.normalize(texlib.directional_blur(texlib.fbm((H, W), beta=1.4, seed=14), 40, axis=0))
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)

    for i, (_, _, subtitle, style) in enumerate(SIGNS):
        x0, y0, x1, y1 = cell_rect(i)
        bg, ink, rule = (np.array(c, np.float32) for c in STYLES[style])
        cell = (slice(y0, y1), slice(x0, x1))
        m = mask[cell]
        local_x, local_y = xx[cell] - x0, yy[cell] - y0
        cw, ch = x1 - x0, y1 - y0
        # enamel background, darker toward the edges, then the lettering
        edge = np.minimum(np.minimum(local_x, cw - 1 - local_x), np.minimum(local_y, ch - 1 - local_y))
        vignette = 0.85 + 0.15 * np.clip(edge / 60.0, 0, 1)
        col = bg[None, None, :] * vignette[:, :, None]
        if style == "hazard":
            stripe = ((local_x + local_y) // 34 % 2 == 0) & ((edge < 22))
            col = np.where(stripe[:, :, None], np.array([0.05, 0.04, 0.03], np.float32), col)
        # inset rule line around the field
        rule_mask = ((edge > 12) & (edge < 17)).astype(np.float32)
        col = col * (1 - rule_mask[:, :, None]) + rule[None, None, :] * rule_mask[:, :, None]
        col = col * (1 - m[:, :, None]) + ink[None, None, :] * m[:, :, None]
        bc[cell] = col
        height[cell] = m * 0.6 + rule_mask * 0.3 + np.clip(edge / 10.0, 0, 1) * 0.4
        rough[cell] = 0.45 - 0.1 * m

    # wear: grime in the low areas, rust streaks from the top, chipped enamel showing dark iron
    dirt = np.clip((grime - 0.45) * 1.6, 0, 1) * 0.35 + np.clip(streaks - 0.55, 0, 1) * 0.6
    bc *= (1 - dirt[:, :, None] * np.array([0.55, 0.62, 0.7], np.float32))
    iron = np.array([0.12, 0.09, 0.07], np.float32)
    chip = chips * np.clip(speckle * 1.5 - 0.3, 0, 1)
    bc = bc * (1 - chip[:, :, None]) + iron * chip[:, :, None]
    height -= chip * 0.25
    smooth = np.clip(1 - rough - dirt * 0.3 - chip * 0.3, 0.05, 0.9)
    normal = texlib.normal_from_height(texlib.blur(height, 1.0), strength=6.0)
    ao = np.clip(1 - dirt * 0.5, 0, 1)
    mas = texlib.mas(chip * 0.6, ao, smooth)
    return bc, normal, mas


# ----------------------------------------------------------------------------------------------------------------------
# sign plates
# ----------------------------------------------------------------------------------------------------------------------

SIZES = {"Fuel": (1.6, 0.4), "Salvage": (2.6, 0.65), "Supplies": (1.8, 0.45), "Workshop": (1.8, 0.45), "Expeditions": (2.0, 0.5),
         "Dock": (2.4, 0.6), "Hazard": (1.4, 0.35), "Station": (3.6, 0.9)}

BRASS, IRON = "M_Kit_Brass", "M_Kit_IronPlate"
SIGN_MAT = "M_Prop_Signs"
blib.MAT_TEX[SIGN_MAT] = ("Props/T_Prop_Signs_BC", "Props/T_Prop_Signs_N", "Props/T_Prop_Signs_MAS")
blib.TILE[SIGN_MAT] = (1.0, 1.0)


def build_plate(i, key):
    w, h = SIZES[key]
    x0, y0, x1, y1 = cell_rect(i)
    inset = 3
    u0, u1 = (x0 + inset) / W, (x1 - inset) / W
    v0, v1 = 1 - (y1 - inset) / H, 1 - (y0 + inset) / H
    mb = MB(f"SM_Sign_{key}")
    d = 0.04
    mb.box((0, h / 2, d / 2), (w, h, d), IRON, faces=("+x", "-x", "+y", "-y", "-z"))
    # The face looks along +Z, so a viewer in front has +X on their left: U runs from +X to -X.
    mb.poly([(-w / 2, 0, d), (w / 2, 0, d), (w / 2, h, d), (-w / 2, h, d)], SIGN_MAT, normal_u=(0, 0, 1),
            uvs=[(u1, v0), (u0, v0), (u0, v1), (u1, v1)])
    f = 0.035
    for (cx, cy, sw, sh) in ((0, h + f / 2, w + 2 * f, f), (0, -f / 2, w + 2 * f, f), (-w / 2 - f / 2, h / 2, f, h), (w / 2 + f / 2, h / 2, f, h)):
        mb.box((cx, cy, d / 2 + 0.006), (sw, sh, d + 0.012), BRASS, bevel=0.006)
    for (bx, by) in ((-w / 2 - f / 2, -f / 2), (w / 2 + f / 2, -f / 2), (-w / 2 - f / 2, h + f / 2), (w / 2 + f / 2, h + f / 2)):
        mb.cylinder((bx, by, d + 0.012), (bx, by, d + 0.03), 0.022, BRASS, segments=8)
    # standoff brackets to the wall
    for bx in (-w * 0.35, w * 0.35):
        mb.box((bx, h / 2, 0.0), (0.06, h * 0.6, 0.02), IRON)
    return mb.build()


def main():
    os.makedirs(blib.PREVIEW_DIR, exist_ok=True)
    mask = render_masks()
    bc, normal, mas = finish(mask)
    texlib.save_png(os.path.join(TEX_DIR, "T_Prop_Signs_BC.png"), bc)
    texlib.save_png(os.path.join(TEX_DIR, "T_Prop_Signs_N.png"), normal)
    texlib.save_png(os.path.join(TEX_DIR, "T_Prop_Signs_MAS.png"), mas)

    blib.reset_scene()
    objs = [build_plate(i, key) for i, (key, _, _, _) in enumerate(SIGNS)]
    for o in objs:
        blib.export_fbx(os.path.join(OUT, o.name + ".fbx"), [o])
        print(f"SIGN {o.name} tris={blib.tri_count([o])}")
    blib.save_blend("Signs")
    for o in objs[:-1]:
        o.hide_render = True
    blib.render_preview(os.path.join(blib.PREVIEW_DIR, "signs_station.png"), [objs[-1]], size=(1200, 400), view=(0.0, 0.2, 1.0), lens=50, margin=1.1)


main()
