"""Grime and marking decals for hard-surface assets (playtest pass D2): a 1024x1024 RGBA atlas of 2x2 cells, mapped onto
mesh decal patches that hug the surface (build_submarine.py). Cells, row-major from the top:
  0  rust streak running down from a fitting or seam (narrow, fading, broken by noise)
  1  grime wash: a wide dark stain (waterline, under rails and fittings)
  2  rust bloom: a blotch round a bolt, anode or weld
  3  hull number "07", painted white with chipped edges
Colour is sRGB albedo, alpha is coverage. The material (M_Decal_Grime) blends it over the hull in the opaque queue, so
the underwater pass still absorbs it.

Run: blender -b --factory-startup -P build_decals.py
Output: Assets/Art/Textures/Props/T_Decal_Grime_BC.png
"""
import os
import sys

import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blib  # noqa: E402
import texlib  # noqa: E402

TEX_DIR = os.path.join(blib.ROOT, "Assets", "Art", "Textures", "Props")
FONT = os.path.join(blib.ROOT, "Art", "FontSource", "barlowcondensed_BarlowCondensed-Bold.ttf")
CELL = 512
W = H = 2 * CELL
RUST = np.array([0.36, 0.17, 0.08], np.float32)
RUST_DARK = np.array([0.18, 0.09, 0.05], np.float32)
GRIME = np.array([0.07, 0.06, 0.05], np.float32)
PAINT = np.array([0.82, 0.8, 0.74], np.float32)


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def noise(seed, beta=1.8):
    return texlib.normalize(texlib.fbm(CELL, beta=beta, seed=seed))


def streak():
    yy, xx = np.mgrid[0:CELL, 0:CELL].astype(np.float32) / CELL
    n = noise(11)
    n2 = noise(12, 1.2)
    # several thin runs from the top, of different lengths and widths
    a = np.zeros((CELL, CELL), np.float32)
    rng = np.random.default_rng(3)
    for k in range(9):
        x0 = 0.25 + 0.5 * rng.random()
        w = 0.01 + 0.035 * rng.random()
        length = 0.45 + 0.5 * rng.random()
        wobble = (n2[:, int(x0 * (CELL - 1))] - 0.5) * 0.04
        d = np.abs(xx - x0 - wobble[:, None] * yy)
        run = smooth(w, w * 0.3, d) * smooth(length, length * 0.4, yy) * (0.4 + 0.6 * rng.random())
        a = np.maximum(a, run)
    top = smooth(0.0, 0.06, yy) * smooth(0.0, 0.08, xx) * smooth(1.0, 0.92, xx)
    a = np.clip(a * (0.55 + 0.6 * n) * top, 0, 1)
    col = RUST * (0.8 + 0.4 * n[..., None]) * (1 - yy[..., None] * 0.35) + RUST_DARK * (yy[..., None] * 0.35)
    return col, a


def wash():
    yy, xx = np.mgrid[0:CELL, 0:CELL].astype(np.float32) / CELL
    n = noise(21, 1.5)
    edge = smooth(0.0, 0.25, xx) * smooth(1.0, 0.75, xx) * smooth(0.0, 0.2, yy) * smooth(1.0, 0.6, yy)
    a = np.clip(edge * (0.25 + 0.75 * smooth(0.35, 0.75, n)) * 0.8, 0, 1)
    col = GRIME * (0.8 + 0.5 * n[..., None]) + RUST_DARK * 0.25
    return col, a


def bloom():
    yy, xx = np.mgrid[0:CELL, 0:CELL].astype(np.float32) / CELL
    n = noise(31, 1.4)
    r = np.sqrt((xx - 0.5) ** 2 + (yy - 0.45) ** 2) * 2.0
    a = smooth(0.95, 0.35, r + (n - 0.5) * 0.5)
    run = smooth(0.06, 0.02, np.abs(xx - 0.5 - (n - 0.5) * 0.08)) * smooth(0.98, 0.5, yy) * smooth(0.4, 0.55, yy)
    a = np.clip(np.maximum(a, run * 0.8) * (0.6 + 0.5 * n), 0, 1)
    col = RUST * (0.75 + 0.5 * n[..., None]) * (1.0 - 0.4 * smooth(0.5, 0.0, r)[..., None]) + RUST_DARK * 0.3 * smooth(0.5, 0.0, r)[..., None]
    return col, a


def number_mask():
    blib.reset_scene()
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = CELL, CELL
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = "Standard"
    scene.render.image_settings.file_format = "PNG"
    world = bpy.data.worlds.new("Black")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0, 0, 0, 1)
    scene.world = world
    mat = bpy.data.materials.new("W")
    mat.use_nodes = True
    nt = mat.node_tree
    for nd in list(nt.nodes):
        nt.nodes.remove(nd)
    em = nt.nodes.new("ShaderNodeEmission")
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    nt.links.new(em.outputs[0], out.inputs[0])
    cam_data = bpy.data.cameras.new("Cam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = 2.0
    cam = bpy.data.objects.new("Cam", cam_data)
    cam.location = (0, 0, 5)
    scene.collection.objects.link(cam)
    scene.camera = cam
    curve = bpy.data.curves.new("T", type="FONT")
    curve.body = "07"
    curve.font = bpy.data.fonts.load(FONT)
    curve.align_x = "CENTER"
    curve.align_y = "CENTER"
    curve.size = 1.7
    obj = bpy.data.objects.new("T", curve)
    scene.collection.objects.link(obj)
    obj.data.materials.append(mat)
    path = os.path.join(blib.PREVIEW_DIR, "decal_number.png")
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(path)
    return np.array(img.pixels[:], dtype=np.float32).reshape(CELL, CELL, 4)[::-1, :, 0]


def number():
    m = number_mask()
    n = noise(41, 1.3)
    chips = smooth(0.28, 0.2, n)        # paint chipped off in patches
    a = np.clip(m * (1.0 - chips) * 0.92, 0, 1)
    col = np.broadcast_to(PAINT, (CELL, CELL, 3)) * (0.85 + 0.2 * n[..., None])
    return col, a


def main():
    os.makedirs(blib.PREVIEW_DIR, exist_ok=True)
    atlas = np.zeros((H, W, 4), np.float32)
    for i, fn in enumerate((streak, wash, bloom, number)):
        col, a = fn()
        r, c = divmod(i, 2)
        atlas[r * CELL:(r + 1) * CELL, c * CELL:(c + 1) * CELL, :3] = col
        atlas[r * CELL:(r + 1) * CELL, c * CELL:(c + 1) * CELL, 3] = a
    path = os.path.join(TEX_DIR, "T_Decal_Grime_BC.png")
    texlib.save_png(path, atlas)
    prev = atlas[..., :3] * atlas[..., 3:4] + 0.5 * (1 - atlas[..., 3:4])
    texlib.save_png(os.path.join(blib.PREVIEW_DIR, "decal_preview.png"), prev)
    print("DECALS", path)


main()
