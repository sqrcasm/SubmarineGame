"""Printed dial faces for the submarine's gauges: a 2048x1024 atlas of 4x2 cells. The top row holds the helm gauges
(Depth, Fuel, Hull, Speed) and the bottom row the decorative ones (Pressure, Amperes, Oil, Ballast).
Lettering is rendered by Blender from its built-in text font (like the station signs), and scales and wear are drawn
in numpy.

The scales follow SubInstruments: value 0 at 7:30 sweeping clockwise to value 1 at 4:30 (-135 to +135 degrees from
12 o'clock, as seen by the pilot). build_submarine.py maps each gauge face onto its cell.

Run: blender -b --factory-startup -P build_gauges.py [-- scale|air]
Output: Assets/Art/Textures/Props/T_Gauge_Dials_BC.png; with "scale", the salvage exchange's weighing dial (pass D3) on its
own 512 px texture instead: Assets/Art/Textures/Props/T_Gauge_Scale_BC.png; with "air", milestone 3's two air dials (AIR BANKS,
BAIL-OUT) on their own 1024 x 512 texture: Assets/Art/Textures/Props/T_Gauge_Air_BC.png.
"""
import math
import os
import sys

import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import blib  # noqa: E402
import texlib  # noqa: E402

TEX_DIR = os.path.join(blib.ROOT, "Assets", "Art", "Textures", "Props")
COLS, ROWS = 4, 2
CELL = 512
W, H = COLS * CELL, ROWS * CELL
WORLD_CELL = 2.0 / COLS        # text camera: x spans [-1, 1], so one cell is 0.5 world units
SWEEP = 135.0

# key: (title, subtitle, majors [(value, label)], minor step, red zones [(v0, v1)])
DIALS = [
    # 0-300 m: the Drowned Foundry lies at 260 m, which pegged the old 200 m dial. Red from 250 m.
    ("Depth", "DEPTH", "METRES", [(0.0, "0"), (1 / 3, "100"), (2 / 3, "200"), (1.0, "300")], 1 / 15, [(250 / 300, 1.0)]),
    ("Fuel", "FUEL", "TANK", [(0.0, "E"), (0.25, "1/4"), (0.5, "1/2"), (0.75, "3/4"), (1.0, "F")], 0.125, [(0.0, 0.15)]),
    ("Hull", "HULL", "INTEGRITY  %", [(0.0, "0"), (0.25, "25"), (0.5, "50"), (0.75, "75"), (1.0, "100")], 0.05, [(0.0, 0.25)]),
    # SubInstruments maps |speed| / (max speed * 1.25), so full ahead sits at 0.8 and the red band is overspeed.
    ("Speed", "SPEED", "AHEAD", [(0.0, "STOP"), (0.2, ""), (0.4, "HALF"), (0.6, ""), (0.8, "FULL"), (1.0, "")], 0.1, [(0.8, 1.0)]),
    ("Pressure", "PRESSURE", "BAR", [(0.0, "0"), (0.2, "2"), (0.4, "4"), (0.6, "6"), (0.8, "8"), (1.0, "10")], 0.05, [(0.85, 1.0)]),
    ("Amperes", "AMPERES", "MAIN BUS", [(0.0, "0"), (0.25, "50"), (0.5, "100"), (0.75, "150"), (1.0, "200")], 0.05, [(0.9, 1.0)]),
    ("Oil", "OIL", "PSI", [(0.0, "0"), (0.2, "20"), (0.4, "40"), (0.6, "60"), (0.8, "80"), (1.0, "100")], 0.1, [(0.0, 0.12)]),
    ("Ballast", "BALLAST", "TRIM TANK", [(0.0, "EMPTY"), (0.5, "1/2"), (1.0, "FULL")], 0.125, []),
]
MAKER = "HADAL INSTRUMENT CO."

# Radii in cell units (the face disc spans the cell's inscribed circle, radius 0.5; the bezel hides r > 0.488).
R_TICK_OUT = 0.425
R_MAJOR_IN = 0.352
R_MINOR_IN = 0.392
R_LABEL = 0.292
R_RED_IN = 0.362

CREAM = np.array([0.89, 0.84, 0.71], np.float32)
INK = np.array([0.075, 0.062, 0.05], np.float32)
RED = np.array([0.64, 0.11, 0.07], np.float32)


def angle_of(value):
    """Clockwise degrees from 12 o'clock as seen by the pilot."""
    return -SWEEP + 2.0 * SWEEP * value


def cell_center_world(i):
    """Center of cell i in the text camera's world space (x right, y up; the image covers x [-1, 1] and y [-h, h] with
    h = H / W, so [-0.5, 0.5] for the 4 x 2 atlas)."""
    return -1.0 + WORLD_CELL * (i % COLS + 0.5), H / W - WORLD_CELL * (i // COLS + 0.5)


# ----------------------------------------------------------------------------------------------------------------------
# lettering (white on black, orthographic)
# ----------------------------------------------------------------------------------------------------------------------

def add_text(body, center, size, mat):
    curve = bpy.data.curves.new("Text", type="FONT")
    curve.body = body
    curve.size = size
    curve.align_x = "CENTER"
    curve.align_y = "CENTER"
    curve.space_character = 1.06
    obj = bpy.data.objects.new("Text", curve)
    bpy.context.scene.collection.objects.link(obj)
    obj.data.materials.append(mat)
    obj.location = (center[0], center[1], 0)
    return obj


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

    k = WORLD_CELL   # cell units -> world units
    for i, (_, title, subtitle, majors, _, _) in enumerate(DIALS):
        cx, cy = cell_center_world(i)
        for value, label in majors:
            if not label:
                continue
            a = math.radians(angle_of(value))
            size = 0.058 if len(label) <= 3 else 0.044
            r = R_LABEL if len(label) <= 3 else R_LABEL - 0.02
            add_text(label, (cx + math.sin(a) * r * k, cy + math.cos(a) * r * k), size * k, white)
        add_text(title, (cx, cy - 0.17 * k), (0.062 if len(title) <= 6 else 0.05) * k, white)
        add_text(subtitle, (cx, cy - 0.235 * k), 0.03 * k, white)
        add_text(MAKER, (cx, cy + 0.165 * k), 0.024 * k, white)

    path = os.path.join(blib.PREVIEW_DIR, "gauges_mask.png")
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(path)
    return np.array(img.pixels[:], dtype=np.float32).reshape(H, W, 4)[::-1, :, 0]   # y down


# ----------------------------------------------------------------------------------------------------------------------
# scales and finish
# ----------------------------------------------------------------------------------------------------------------------

def aa(d, half_width, px):
    """Anti-aliased coverage of a band |d| < half_width, d and widths in cell units, px = one pixel in cell units."""
    return np.clip((half_width - np.abs(d)) / px + 0.5, 0.0, 1.0)


def draw_dial(i, lettering, bc):
    _, _, _, majors, minor_step, reds = DIALS[i]
    x0, y0 = (i % COLS) * CELL, (i // COLS) * CELL
    yy, xx = np.mgrid[0:CELL, 0:CELL].astype(np.float32)
    px = 1.0 / CELL
    # cell units, origin at the dial center, u right, v up (as the pilot sees it)
    u = (xx + 0.5) / CELL - 0.5
    v = 0.5 - (yy + 0.5) / CELL
    r = np.sqrt(u * u + v * v)
    theta = np.degrees(np.arctan2(u, v))            # clockwise from 12 o'clock
    in_sweep = np.abs(theta) <= SWEEP + 0.4

    # Face: cream enamel, foxed and darker under the bezel lip.
    grime = texlib.normalize(texlib.fbm(CELL, beta=2.0, seed=40 + i))
    fox = texlib.normalize(texlib.fbm(CELL, beta=1.1, seed=50 + i))
    col = np.broadcast_to(CREAM, (CELL, CELL, 3)).copy()
    col *= (0.93 + 0.07 * grime)[:, :, None]
    spots = np.clip((fox - 0.78) * 4.0, 0, 1) * 0.22
    col *= (1 - spots[:, :, None] * np.array([0.35, 0.55, 0.85], np.float32))
    lip = np.clip((r - 0.43) / 0.06, 0, 1)
    col *= (1 - 0.45 * lip ** 1.5)[:, :, None]
    radial = np.clip(r / 0.5, 0, 1)
    col *= (1.02 - 0.08 * radial)[:, :, None]

    # Red warning bands, under the ticks.
    for v0, v1 in reds:
        a0, a1 = angle_of(v0), angle_of(v1)
        band = ((theta >= a0) & (theta <= a1)).astype(np.float32) * aa(r - (R_RED_IN + R_TICK_OUT) / 2, (R_TICK_OUT - R_RED_IN) / 2, px)
        col = col * (1 - band[:, :, None] * 0.9) + RED * band[:, :, None] * 0.9

    # Scale: thin arc, minor and major ticks.
    ink = aa(r - (R_TICK_OUT + 0.004), 0.0035, px) * in_sweep
    steps = int(round(1.0 / minor_step))
    for k in range(steps + 1):
        value = k * minor_step
        a = math.radians(angle_of(value))
        d_perp = u * math.cos(a) - v * math.sin(a)       # distance from the tick's ray
        along = u * math.sin(a) + v * math.cos(a)
        major = any(abs(value - mv) < 1e-4 for mv, _ in majors)
        r_in = R_MAJOR_IN if major else R_MINOR_IN
        width = 0.0062 if major else 0.0028
        tick = aa(d_perp, width, px) * np.clip((along - r_in) / px + 0.5, 0, 1) * np.clip((R_TICK_OUT + 0.006 - along) / px + 0.5, 0, 1)
        ink = np.maximum(ink, tick)
    # Hub ring around the needle pivot.
    ink = np.maximum(ink, aa(r - 0.042, 0.004, px))

    cell = (slice(y0, y0 + CELL), slice(x0, x0 + CELL))
    ink = np.maximum(ink, lettering[cell])
    # Print wear: the ink is a touch patchy.
    ink *= 0.82 + 0.18 * texlib.normalize(texlib.fbm(CELL, beta=1.3, seed=60 + i))
    col = col * (1 - ink[:, :, None]) + INK * ink[:, :, None]
    bc[cell] = col


SCALE_DIAL = ("Scale", "KILOGRAMS", "SALVAGE EXCHANGE", [(0.0, "0"), (0.2, "10"), (0.4, "20"), (0.6, "30"), (0.8, "40"), (1.0, "50")], 0.04, [(0.9, 1.0)])
# Milestone 3: the air banks on the dash (0-200 bar, red under the reserve line at 50) and the bail-out bottle on the
# diver's wrist (the same scale; its 60 s of air read as 200 bar down to empty). Their own 2 x 1 texture, so the shared
# atlas and every prop mapped onto it stay as they are.
AIR_DIALS = [
    ("Air", "AIR BANKS", "BAR", [(0.0, "0"), (0.25, "50"), (0.5, "100"), (0.75, "150"), (1.0, "200")], 0.05, [(0.0, 0.25)]),
    ("Bottle", "BAIL-OUT", "BAR", [(0.0, "0"), (0.5, "100"), (1.0, "200")], 0.125, [(0.0, 0.25)]),
]


def main():
    global DIALS, COLS, ROWS, W, H, WORLD_CELL
    os.makedirs(blib.PREVIEW_DIR, exist_ok=True)
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if "air" in args:
        DIALS = AIR_DIALS
        COLS, ROWS = 2, 1
        W, H = 2 * CELL, CELL
        WORLD_CELL = 2.0 / COLS
        lettering = render_lettering()
        bc = np.zeros((H, W, 3), np.float32)
        for i in range(len(DIALS)):
            draw_dial(i, lettering, bc)
        path = os.path.join(TEX_DIR, "T_Gauge_Air_BC.png")
        texlib.save_png(path, bc)
        texlib.save_png(os.path.join(blib.PREVIEW_DIR, "gauge_air_preview.png"), bc)
        print("GAUGES", path)
        return
    if "scale" in args:
        DIALS = [SCALE_DIAL]
        COLS, ROWS = 1, 1
        W, H = CELL, CELL
        WORLD_CELL = 2.0
        lettering = render_lettering()
        bc = np.zeros((H, W, 3), np.float32)
        draw_dial(0, lettering, bc)
        path = os.path.join(TEX_DIR, "T_Gauge_Scale_BC.png")
        texlib.save_png(path, bc)
        texlib.save_png(os.path.join(blib.PREVIEW_DIR, "gauge_scale_preview.png"), bc)
        print("GAUGES", path)
        return
    lettering = render_lettering()
    bc = np.zeros((H, W, 3), np.float32)
    for i in range(len(DIALS)):
        draw_dial(i, lettering, bc)
    path = os.path.join(TEX_DIR, "T_Gauge_Dials_BC.png")
    texlib.save_png(path, bc)
    texlib.save_png(os.path.join(blib.PREVIEW_DIR, "gauges_preview.png"), bc)
    print("GAUGES", path)


main()
