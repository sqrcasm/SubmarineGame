"""Annunciator lamp lenses for the helm (playtest pass C, UI-002): a 1024x512 atlas of 2x2 legend tiles beside the dash
CRT. Each tile is a coloured glass lens behind an opaque legend mask: unlit it reads as dark tinted glass with black
lettering, lit (emission driven per lamp by HelmDisplay) the whole lens glows its colour around the black legend.
The lamps differ in shape as well as colour (UIResearch principle 5): caution is an amber triangle, OK a green circle,
danger a red square.

Lettering is Barlow Condensed SemiBold (OFL, Art/FontSource), rendered by Blender like the gauge dials; the icons,
glass and wear are drawn in numpy.

Run: blender -b --factory-startup -P build_annunciators.py
Output: Assets/Art/Textures/Props/T_Helm_Annunciator_BC.png (lens colour) and _E.png (emission mask).
"""
import os
import sys

import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blib  # noqa: E402
import texlib  # noqa: E402

TEX_DIR = os.path.join(blib.ROOT, "Assets", "Art", "Textures", "Props")
FONT = os.path.join(blib.ROOT, "Art", "FontSource", "barlowcondensed_BarlowCondensed-SemiBold.ttf")
COLS, ROWS = 2, 2
CW, CH = 512, 256
W, H = COLS * CW, ROWS * CH

# Row-major from the top; build_submarine.py maps each lens onto its cell (ANNUNCIATOR_CELLS).
LAMPS = [
    ("CLAMPED", "triangle", "#E0A030"),
    ("CLEAR", "circle", "#7FA88A"),
    ("HULL", "square", "#E5533D"),
    ("FUEL", "triangle", "#E0A030"),
]
LEGEND = np.float32(0.02)
ICON_X, ICON_R = 0.19, 0.27        # icon centre (fraction of the cell width) and half-size (fraction of the height)
TEXT_X0, TEXT_X1 = 0.36, 0.93      # legend box, fractions of the cell width
CAP = 0.30                         # legend cap height, fraction of the cell height


def render_legends():
    """White legends on black, one per cell, fitted to the legend box. Returns HxW coverage (y down)."""
    blib.reset_scene()
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = W, H
    scene.render.resolution_percentage = 100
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
    cam_data.ortho_scale = 2.0          # x spans [-1, 1]: 512 px per unit, one cell is 1 x 0.5 units
    cam = bpy.data.objects.new("Cam", cam_data)
    cam.location = (0, 0, 5)
    scene.collection.objects.link(cam)
    scene.camera = cam

    font = bpy.data.fonts.load(FONT)
    unit = W / 2.0
    for i, (legend, _, _) in enumerate(LAMPS):
        col, row = i % COLS, i // COLS
        x0 = -1.0 + col * 1.0
        y_top = 0.5 - row * 0.5
        curve = bpy.data.curves.new("Legend", type="FONT")
        curve.body = legend
        curve.font = font
        curve.align_x = "LEFT"
        curve.align_y = "CENTER"
        curve.space_character = 1.08
        curve.size = 1.0
        obj = bpy.data.objects.new("Legend", curve)
        scene.collection.objects.link(obj)
        obj.data.materials.append(white)
        bpy.context.view_layer.update()
        # Barlow's cap height is about 0.7 em; fit the cap height, then shrink to the box width if needed.
        size = CAP * CH / unit / 0.7
        width = obj.dimensions.x * size
        box = (TEXT_X1 - TEXT_X0) * 1.0
        if width > box:
            size *= box / width
            width = box
        curve.size = size
        obj.location = (x0 + TEXT_X0 + (box - width) * 0.5, y_top - 0.25, 0)

    path = os.path.join(blib.PREVIEW_DIR, "annunciator_mask.png")
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(path)
    return np.array(img.pixels[:], dtype=np.float32).reshape(H, W, 4)[::-1, :, 0]


def aa(d, px):
    """Coverage of the inside of a signed distance field (d < 0 inside), anti-aliased over one pixel."""
    return np.clip(0.5 - d / px, 0.0, 1.0)


def icon_mask(shape):
    yy, xx = np.mgrid[0:CH, 0:CW].astype(np.float32)
    px = 1.0 / CH
    u = ((xx + 0.5) - ICON_X * CW) / CH       # height units, origin at the icon centre, y up
    v = (CH * 0.5 - (yy + 0.5)) / CH
    r = ICON_R
    if shape == "circle":
        d = np.sqrt(u * u + v * v) - r * 0.92
    elif shape == "square":
        d = np.maximum(np.abs(u), np.abs(v)) - r * 0.8
    else:   # triangle, point up, centred on its centroid
        k = np.sqrt(3.0)
        s = r * 1.05
        vv = v + s * 0.12
        d = np.maximum(np.abs(u) * k * 0.5 + vv * 0.5, -vv) - s * 0.5
    return aa(d, px)


def main():
    os.makedirs(blib.PREVIEW_DIR, exist_ok=True)
    legends = render_legends()
    bc = np.zeros((H, W, 3), np.float32)
    em = np.zeros((H, W), np.float32)
    yy, xx = np.mgrid[0:CH, 0:CW].astype(np.float32)
    fx = (xx + 0.5) / CW
    fy = (yy + 0.5) / CH
    # Distance to the lens edge in pixels: a 9 px black mask border, then a soft falloff of the backlight.
    edge = np.minimum(np.minimum(xx, CW - 1 - xx), np.minimum(yy, CH - 1 - yy))
    border = np.clip((edge - 9.0) / 1.5, 0.0, 1.0)
    hot = 1.0 - 0.32 * ((fx - 0.5) ** 2 * 2.2 + (fy - 0.5) ** 2 * 2.8)
    for i, (_, shape, hexcol) in enumerate(LAMPS):
        col, row = i % COLS, i // COLS
        cell = (slice(row * CH, row * CH + CH), slice(col * CW, col * CW + CW))
        glass = texlib.srgb_to_linear(texlib.hex_rgb(hexcol)) * 0.035
        glass = (glass ** (1 / 2.2)).astype(np.float32)     # stored sRGB: a dark tint of the lamp colour
        ink = np.maximum(legends[cell], icon_mask(shape))
        grime = texlib.normalize(texlib.fbm(CW, beta=1.6, seed=70 + i))[:CH, :]
        tint = np.broadcast_to(glass, (CH, CW, 3)) * (0.86 + 0.14 * grime)[:, :, None]
        c = tint * (1.0 - ink[:, :, None]) + LEGEND * ink[:, :, None]
        c *= border[:, :, None]
        bc[cell] = c
        # Emission: the backlight through the glass; the legend and the mask border stay dark.
        em[cell] = np.clip(hot * (0.92 + 0.08 * grime), 0.0, 1.0) * (1.0 - ink) * border
    texlib.save_png(os.path.join(TEX_DIR, "T_Helm_Annunciator_BC.png"), bc)
    texlib.save_png(os.path.join(TEX_DIR, "T_Helm_Annunciator_E.png"), np.repeat(em[:, :, None], 3, axis=2))
    preview = np.concatenate([bc, np.repeat(em[:, :, None], 3, axis=2)], axis=0)
    texlib.save_png(os.path.join(blib.PREVIEW_DIR, "annunciator_preview.png"), preview)
    print("ANNUNCIATOR", os.path.join(TEX_DIR, "T_Helm_Annunciator_BC.png"))


main()
