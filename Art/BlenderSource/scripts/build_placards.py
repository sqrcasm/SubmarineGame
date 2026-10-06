"""Lettered enamel placards for the submarine interior (pass E: the interior pass suggested their lettering with black
bars, which read as redacted text at arm's length). One 1024 x 512 atlas of 4 x 4 cells (256 x 128 px); each plate's
face maps to a region of its cell with the plate's own aspect. Lettering in Barlow Condensed (OFL, Art/FontSource),
rendered by Blender's text objects as for the notices, then finished in numpy: enamel with a darker rim, edge chips and
grime, the ink a little worn.

Run: blender -b --factory-startup -P build_placards.py
Output: Assets/Art/Textures/Props/T_Sub_Placards_BC.png (+ Art/BlenderSource/previews/placards.png)
build_submarine.py imports PLACARDS and uv_rect() from here (the lookup needs no Blender run).
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

COLS, ROWS, CELL_W, CELL_H = 4, 4, 256, 128
W, H = COLS * CELL_W, ROWS * CELL_H
MATERIAL = "M_Sub_Placards"

# key: (plate width m, plate height m, style, lines). Width and height must match the placard() call that uses the key.
PLACARDS = {
    "switch_main": (0.2, 0.04, "cream", ["MAIN SWITCHBOARD"]),
    "switch_battery": (0.2, 0.04, "cream", ["BATTERY BOARD"]),
    "switch_engine": (0.2, 0.04, "cream", ["ENGINE ROOM BOARD"]),
    "phone": (0.11, 0.05, "cream", ["TELEPHONE", "CRANK TO CALL"]),
    "gear_hazard": (0.22, 0.12, "hazard", ["KEEP CLEAR"]),
    "gear": (0.2, 0.07, "cream", ["DIVING GEAR", "RINSE BEFORE STOWING"]),
    "locker_1": (0.16, 0.06, "cream", ["LOCKER 1", "MASTER"]),
    "locker_2": (0.16, 0.06, "cream", ["LOCKER 2", "MATE"]),
    "locker_3": (0.16, 0.06, "cream", ["LOCKER 3", "DIVER"]),
    "airlock": (0.36, 0.08, "red", ["AIRLOCK"]),
    "cargo": (0.32, 0.16, "cream", ["CARGO HOLD", "MAX LOAD 800 KG", "SECURE ALL LOADS BEFORE DIVING"]),
    "tools": (0.2, 0.05, "cream", ["ENGINE TOOLS"]),
}
ORDER = list(PLACARDS)

# sRGB plate and ink colours per style.
STYLES = {
    "cream": ((0.84, 0.80, 0.68), (0.07, 0.07, 0.07)),
    "red": ((0.52, 0.09, 0.06), (0.90, 0.86, 0.74)),
    "hazard": ((0.86, 0.68, 0.10), (0.06, 0.06, 0.06)),
}


def region_px(key):
    """Pixel rectangle (x0, y0, x1, y1), y down, of a plate's face inside its cell (2 px inset, plate aspect)."""
    i = ORDER.index(key)
    w, h = PLACARDS[key][:2]
    cx0, cy0 = (i % COLS) * CELL_W, (i // COLS) * CELL_H
    cw, ch = CELL_W - 4, CELL_H - 4
    if w * ch >= h * cw:
        rw, rh = cw, int(round(cw * h / w))
    else:
        rw, rh = int(round(ch * w / h)), ch
    x0 = cx0 + 2 + (cw - rw) // 2
    y0 = cy0 + 2 + (ch - rh) // 2
    return x0, y0, x0 + rw, y0 + rh


def uv_rect(key):
    """(u0, v0, u1, v1) of a plate's face in the atlas (Unity UVs, v up)."""
    x0, y0, x1, y1 = region_px(key)
    return x0 / W, 1.0 - y1 / H, x1 / W, 1.0 - y0 / H


def line_layout(n):
    """Text size (fraction of plate height) and centre (fraction from the top) per line."""
    if n == 1:
        return [(0.56, 0.52)]
    if n == 2:
        return [(0.40, 0.33), (0.28, 0.72)]
    return [(0.26, 0.24), (0.21, 0.52), (0.17, 0.78)]


def render_mask():
    import bpy
    import numpy as np
    import blib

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
    cam_data.ortho_scale = 2.0
    cam = bpy.data.objects.new("Cam", cam_data)
    cam.location = (0, 0, 5)
    scene.collection.objects.link(cam)
    scene.camera = cam
    font = bpy.data.fonts.load(os.path.join(blib.ROOT, "Art", "FontSource", "barlowcondensed_BarlowCondensed-Bold.ttf"))

    px = 2.0 / W
    for key in ORDER:
        x0, y0, x1, y1 = region_px(key)
        rw, rh = (x1 - x0) * px, (y1 - y0) * px
        left, top = -1.0 + x0 * px, 0.5 - y0 * px
        lines = PLACARDS[key][3]
        style = PLACARDS[key][2]
        for text, (size, y) in zip(lines, line_layout(len(lines))):
            curve = bpy.data.curves.new("Text", type="FONT")
            curve.body = text
            curve.size = size * rh
            curve.align_x = "CENTER"
            curve.align_y = "CENTER"
            curve.font = font
            obj = bpy.data.objects.new("Text", curve)
            scene.collection.objects.link(obj)
            obj.data.materials.append(white)
            obj.location = (left + rw / 2, top - (0.5 if style == "hazard" else y) * rh, 0)
            bpy.context.view_layer.update()
            maxw = rw * (0.62 if style == "hazard" else 0.86)
            fit = min(1.0, maxw / max(obj.dimensions.x, 1e-5))
            obj.scale = (fit, fit, 1)

    path = os.path.join(blib.PREVIEW_DIR, "placards_mask.png")
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(path)
    return np.array(img.pixels[:], dtype=np.float32).reshape(H, W, 4)[::-1, :, 0]


def finish(mask):
    import numpy as np
    import texlib

    rng = np.random.default_rng(2207)
    bc = np.full((H, W, 3), 0.12, np.float32)
    grime = texlib.fbm((H, W), 2.2, 2201)
    chips_n = texlib.fbm((H, W), 1.6, 2202)
    for key in ORDER:
        x0, y0, x1, y1 = region_px(key)
        rw, rh = x1 - x0, y1 - y0
        style = PLACARDS[key][2]
        plate, ink = (np.array(c, np.float32) for c in STYLES[style])
        yy, xx = np.mgrid[0:rh, 0:rw].astype(np.float32)
        edge = np.minimum(np.minimum(xx, rw - 1 - xx), np.minimum(yy, rh - 1 - yy))     # px to the nearest edge
        face = np.broadcast_to(plate, (rh, rw, 3)).copy()
        if style == "hazard":
            stripe = ((xx + yy) // 14) % 2 == 0
            band = (yy > rh * 0.3) & (yy < rh * 0.7) & (xx > rw * 0.16) & (xx < rw * 0.84)
            face[stripe & ~band] = ink
        # enamel: a slightly darker pressed rim, grime toward the bottom, chips along the edges
        face *= (0.86 + 0.14 * np.clip(edge / 4.0, 0, 1))[:, :, None]
        g = grime[y0:y1, x0:x1]
        face *= (1.0 - 0.18 * np.clip(g - 0.35, 0, 1) - 0.08 * (yy / rh))[:, :, None]
        chip = (chips_n[y0:y1, x0:x1] > 0.72) & (edge < 3 + 4 * rng.random())
        face[chip] = np.array((0.16, 0.14, 0.12), np.float32)
        m = mask[y0:y1, x0:x1]
        wear = np.clip(1.0 - 0.25 * np.clip(g - 0.5, 0, 1) * 2.0, 0, 1)
        a = np.clip(m * wear, 0, 1)[:, :, None]
        face = face * (1 - a) + ink * a
        bc[y0:y1, x0:x1] = face
    return np.clip(bc, 0, 1)


def main():
    import blib
    import texlib

    mask = render_mask()
    bc = finish(mask)
    out_dir = os.path.join(blib.ROOT, "Assets", "Art", "Textures", "Props")
    texlib.save_png(os.path.join(out_dir, "T_Sub_Placards_BC.png"), bc)
    texlib.save_png(os.path.join(blib.PREVIEW_DIR, "placards.png"), bc)
    print("placards:", len(ORDER), "plates ->", out_dir)


if __name__ == "__main__":
    main()
