"""Generates every procedural texture used by the station kit, submarine, environment and FX.

Run:  "<blender>/5.2/python/bin/python.exe" make_textures.py [only_name ...]
Output: Assets/Art/Textures/{Kit,Environment,FX,UI}/T_*.png  (+ Art/BlenderSource/previews/textures_contact.png)

Conventions (see Docs/StyleGuide.md): BC = sRGB albedo, N = tangent normal (+Y), MAS = Metallic(R) AO(G) Smoothness(A).
Every texture is seamless; values are tuned against the palette sampled from the SCAPH diver and Orthoceras references.
"""
import os
import sys
import time

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from texlib import (blur, cavity, color_field, directional_blur, fbm, hex_rgb, lerp, mas, normal_from_height,  # noqa: E402
                    normalize, save_png, smoothstep, worley)

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
OUT = os.path.join(ROOT, "Assets", "Art", "Textures")
PREVIEW_DIR = os.path.join(ROOT, "Art", "BlenderSource", "previews")
previews = []


def out(sub, name, img):
    d = os.path.join(OUT, sub)
    os.makedirs(d, exist_ok=True)
    path = os.path.join(d, name + ".png")
    save_png(path, img)
    if name.endswith("_BC") or name.endswith("_E") or sub == "FX":
        previews.append((name, img))
    return path


def stamp(impulses, kernel):
    """Wrapped FFT convolution of an impulse image with a small kernel centered at the origin."""
    h, w = impulses.shape
    k = np.zeros((h, w), np.float32)
    kh, kw = kernel.shape
    k[:kh, :kw] = kernel
    k = np.roll(k, (-(kh // 2), -(kw // 2)), axis=(0, 1))
    return np.real(np.fft.ifft2(np.fft.fft2(impulses) * np.fft.fft2(k))).astype(np.float32)


def dome(radius, height=1.0):
    r = int(np.ceil(radius)) + 1
    yy, xx = np.mgrid[-r:r + 1, -r:r + 1].astype(np.float32)
    d = np.sqrt(xx * xx + yy * yy) / radius
    return (np.sqrt(np.clip(1 - d * d, 0, 1)) * height).astype(np.float32)


# ======================================================================================================================
# Riveted iron/bronze hull plate (walls, hull, bulkheads). 1024 px = 2 m.
# ======================================================================================================================
def iron_plate():
    S = 1024
    row_h, plate_w = 256, 512
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    row = (yy // row_h).astype(np.int32)
    offset = (row % 2) * (plate_w // 2)
    xs = (xx + offset) % S
    col = (xs // plate_w).astype(np.int32)
    plate_id = row * 8 + col
    ly = yy - row * row_h            # local y inside plate
    lx = xs - col * plate_w          # local x inside plate
    edge = np.minimum(np.minimum(ly, row_h - 1 - ly), np.minimum(lx, plate_w - 1 - lx))

    rng = np.random.default_rng(7)
    plate_val = rng.random(64).astype(np.float32)
    pv = plate_val[plate_id % 64]

    # Height: pillowed plates, seam grooves, rivet rows, hammer marks, a couple of dents.
    pillow = np.sin(np.pi * ly / row_h) * np.sin(np.pi * lx / plate_w)
    seam = 1.0 - smoothstep(0.0, 3.0, edge)
    height = pillow * 1.2 - seam * 2.5
    hammer = fbm(S, 2.6, 11, highcut=0.12) - 0.5
    height += hammer * 1.4
    dents = fbm(S, 3.4, 12)
    height += (smoothstep(0.75, 0.95, dents)) * -2.0

    impulses = np.zeros((S, S), np.float32)
    spacing = 32
    for r in range(S // row_h):
        y0 = r * row_h
        for x in range(0, S, spacing):
            impulses[(y0 + 11) % S, x] = 1
            impulses[(y0 - 11) % S, (x + spacing // 2) % S] = 1
        off = (r % 2) * (plate_w // 2)
        for c in range(S // plate_w):
            xseam = (c * plate_w - off) % S
            for y in range(y0 + 24, y0 + row_h - 16, spacing):
                impulses[y % S, (xseam + 11) % S] = 1
    rivets = np.clip(stamp(impulses, dome(5.5, 1.0)), 0, 1)
    height += rivets * 3.0

    # Albedo layers.
    base_field = np.clip(fbm(S, 2.2, 21) * 0.6 + pv * 0.4, 0, 1)
    albedo = color_field(S, [(0.0, "#2E241D"), (0.45, "#47372B"), (0.8, "#5B4636"), (1.0, "#6A523E")], base_field)
    replaced = (plate_val[plate_id % 64] > 0.9)[:, :, None]
    albedo = np.where(replaced, albedo * np.array([0.82, 0.86, 0.9]), albedo)  # one or two newer, greyer plates

    cav = cavity(height, 4.0)
    grime = np.clip(smoothstep(0.0, 1.5, cav) * 0.8 + seam * 0.5, 0, 1) * (0.6 + 0.4 * fbm(S, 2.0, 31))
    albedo = lerp(albedo, hex_rgb("#17110E"), grime * 0.75)

    rust_src = np.clip(rivets * (fbm(S, 1.5, 41) > 0.55), 0, 1) + smoothstep(0.7, 0.95, fbm(S, 2.4, 42)) * 0.4
    streaks = directional_blur(blur(rust_src, 1.5), 120, axis=0)
    streak_noise = fbm((S, S), 2.0, 43, aspect=(10, 1))
    rust = np.clip(streaks * 2.2 * streak_noise + smoothstep(0.82, 0.98, fbm(S, 2.8, 44)) * 0.6, 0, 1)
    albedo = lerp(albedo, color_field(S, [(0, "#4E2A16"), (1, "#7C4422")], fbm(S, 2.0, 45)), rust * 0.65)

    wear = np.clip(smoothstep(0.4, 1.6, -cav) * 0.8 + rivets * 0.35, 0, 1)
    albedo = lerp(albedo, hex_rgb("#7C6551"), wear * 0.45)

    ao = np.clip(1.0 - smoothstep(0.0, 2.5, cav) * 0.55 - seam * 0.25, 0.25, 1)
    metallic = np.clip(0.72 - rust * 0.5 - grime * 0.2, 0, 1)
    smooth = np.clip(0.36 - rust * 0.2 - grime * 0.12 + wear * 0.18 + (hammer * 0.05), 0.05, 0.8)

    out("Kit", "T_Kit_IronPlate_BC", albedo)
    out("Kit", "T_Kit_IronPlate_N", normal_from_height(height, 0.9))
    out("Kit", "T_Kit_IronPlate_MAS", mas(metallic, ao, smooth))


# ======================================================================================================================
# Brass (rings, fittings, gauges, rails). 512 px = 0.5 m.
# ======================================================================================================================
def brass():
    S = 512
    brushed = fbm((S, S), 2.0, 101, aspect=(1, 14))
    broad = fbm(S, 2.6, 102)
    tarnish = smoothstep(0.62, 0.9, fbm(S, 1.6, 103)) * 0.6
    dings = smoothstep(0.86, 0.97, fbm(S, 1.6, 104))
    height = brushed * 0.6 + dings * -1.5 + broad * 0.8
    cav = cavity(height, 3.0)
    albedo = color_field(S, [(0.0, "#9A7535"), (0.5, "#C69A4E"), (1.0, "#DDB466")], np.clip(broad * 0.6 + brushed * 0.4, 0, 1))
    albedo = lerp(albedo, hex_rgb("#5C4626"), np.clip(tarnish + smoothstep(0.3, 1.5, cav) * 0.5, 0, 1) * 0.7)
    verd = np.clip(smoothstep(0.2, 1.2, cav) * (fbm(S, 2.0, 105) > 0.45), 0, 1)
    albedo = lerp(albedo, hex_rgb("#3F6A5C"), verd * 0.6)
    metallic = np.clip(1.0 - verd * 0.7 - tarnish * 0.15, 0, 1)
    smooth = np.clip(0.72 - tarnish * 0.32 - verd * 0.4 + (brushed - 0.5) * 0.12, 0.1, 0.9)
    ao = np.clip(1.0 - smoothstep(0.0, 1.5, cav) * 0.4, 0.4, 1)
    out("Kit", "T_Kit_Brass_BC", albedo)
    out("Kit", "T_Kit_Brass_N", normal_from_height(height, 1.2))
    out("Kit", "T_Kit_Brass_MAS", mas(metallic, ao, smooth))


# ======================================================================================================================
# Verdigris copper (domes, pipes, accents). 512 px = 1 m.
# ======================================================================================================================
def verdigris():
    S = 512
    f1, f2, _ = worley(S, 90, 201, f2=True)
    crust = normalize(f2 - f1)
    rough = fbm(S, 2.2, 202)
    height = crust * 1.4 + rough * 1.6
    copper_show = smoothstep(0.62, 0.8, fbm(S, 2.8, 203)) * smoothstep(0.3, 0.6, height / height.max())
    field = np.clip(rough * 0.7 + crust * 0.3, 0, 1)
    albedo = color_field(S, [(0.0, "#2C4A44"), (0.45, "#3F6A60"), (0.8, "#5A8C7C"), (1.0, "#7FAF9A")], field)
    albedo = lerp(albedo, hex_rgb("#8A5636"), copper_show)
    cav = cavity(height, 3.0)
    albedo = lerp(albedo, hex_rgb("#1C2A27"), np.clip(smoothstep(0.2, 1.5, cav), 0, 1) * 0.5)
    metallic = np.clip(0.08 + copper_show * 0.85, 0, 1)
    smooth = np.clip(0.22 + copper_show * 0.35 + (rough - 0.5) * 0.08, 0.05, 0.8)
    ao = np.clip(1 - smoothstep(0, 1.5, cav) * 0.5, 0.35, 1)
    out("Kit", "T_Kit_Verdigris_BC", albedo)
    out("Kit", "T_Kit_Verdigris_N", normal_from_height(height, 1.4))
    out("Kit", "T_Kit_Verdigris_MAS", mas(metallic, ao, smooth))


# ======================================================================================================================
# Bar grating (walkways). 512 px = 0.5 m. Gaps are painted dark instead of alpha-clipped (cheaper, no overdraw).
# ======================================================================================================================
def grate():
    S = 512
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    bearing = np.abs(((xx + 16) % 32) - 16)          # vertical bars every 32 px
    cross = np.abs(((yy + 64) % 128) - 64)            # cross rods every 128 px
    bar = 1.0 - smoothstep(3.0, 5.0, bearing)
    rod = 1.0 - smoothstep(2.0, 3.5, cross)
    solid = np.clip(np.maximum(bar, rod * 0.85), 0, 1)
    noise = fbm(S, 2.4, 301)
    height = solid * 4.0 + (noise - 0.5) * 0.6
    wear = np.clip(bar * smoothstep(0.35, 0.7, fbm((S, S), 2.0, 302, aspect=(6, 1))), 0, 1)
    metal = color_field(S, [(0, "#2F2A26"), (0.6, "#47403A"), (1, "#5E554C")], noise)
    metal = lerp(metal, hex_rgb("#6B4026"), smoothstep(0.7, 0.9, fbm(S, 2.6, 303)) * 0.5)
    metal = lerp(metal, hex_rgb("#7E766C"), wear * 0.55)
    hole = hex_rgb("#0B0A09")
    albedo = lerp(hole, metal, solid)
    metallic = np.clip(solid * (0.7 - 0.2 * noise), 0, 1)
    smooth = np.clip(solid * (0.3 + wear * 0.3), 0.02, 0.8)
    ao = np.clip(0.18 + solid * 0.82, 0, 1)
    out("Kit", "T_Kit_Grate_BC", albedo)
    out("Kit", "T_Kit_Grate_N", normal_from_height(height, 1.2))
    out("Kit", "T_Kit_Grate_MAS", mas(metallic, ao, smooth))


# ======================================================================================================================
# Diamond tread plate (sub deck, station floors). 512 px = 0.5 m.
# ======================================================================================================================
def tread_plate():
    S = 512
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    cell = 64
    impulses_a = np.zeros((S, S), np.float32)
    impulses_b = np.zeros((S, S), np.float32)
    for y in range(0, S, cell):
        for x in range(0, S, cell):
            impulses_a[y, x] = 1
            impulses_b[(y + cell // 2) % S, (x + cell // 2) % S] = 1
    ky, kx = np.mgrid[-14:15, -14:15].astype(np.float32)

    def lug(angle):
        c, s = np.cos(angle), np.sin(angle)
        u = kx * c + ky * s
        v = -kx * s + ky * c
        return np.clip(1 - (np.abs(u) / 13.0) ** 2 - (np.abs(v) / 3.2) ** 2, 0, 1) ** 0.5

    lugs = stamp(impulses_a, lug(np.pi / 4)) + stamp(impulses_b, lug(-np.pi / 4))
    noise = fbm(S, 2.4, 401)
    height = lugs * 2.5 + (noise - 0.5) * 0.5
    base = color_field(S, [(0, "#2D2925"), (0.6, "#3F3833"), (1, "#4D453E")], noise)
    grime = smoothstep(0.0, 1.0, cavity(height, 5.0)) * 0.6
    albedo = lerp(base, hex_rgb("#15110E"), grime)
    albedo = lerp(albedo, hex_rgb("#80786D"), np.clip(lugs * 1.2, 0, 1) * 0.55)
    rust = smoothstep(0.72, 0.92, fbm(S, 2.2, 402)) * 0.5
    albedo = lerp(albedo, hex_rgb("#5E3420"), rust)
    metallic = np.clip(0.75 - rust * 0.5, 0, 1)
    smooth = np.clip(0.3 + lugs * 0.3 - grime * 0.15 - rust * 0.15, 0.05, 0.85)
    ao = np.clip(1 - grime * 0.6, 0.3, 1)
    out("Kit", "T_Kit_TreadPlate_BC", albedo)
    out("Kit", "T_Kit_TreadPlate_N", normal_from_height(height, 1.0))
    out("Kit", "T_Kit_TreadPlate_MAS", mas(metallic, ao, smooth))


# ======================================================================================================================
# Chipped paint over metal. One normal/mask, several paint colors. 512 px = 1 m.
# ======================================================================================================================
def painted_metal():
    S = 512
    chips_field = fbm(S, 1.4, 501)
    edge_noise = fbm(S, 1.2, 502)
    chip = smoothstep(0.78, 0.81, chips_field * 0.8 + edge_noise * 0.3) * smoothstep(0.35, 0.6, fbm(S, 2.6, 508))
    brush = fbm((S, S), 2.0, 503, aspect=(10, 1))
    height = (1 - chip) * 0.8 + (brush - 0.5) * 0.25
    grime = smoothstep(0.55, 0.9, fbm(S, 2.6, 504)) * 0.45
    bare = color_field(S, [(0, "#2A2420"), (1, "#4C3E33")], fbm(S, 2.0, 505))
    bare = lerp(bare, hex_rgb("#6A3A1E"), smoothstep(0.5, 0.8, fbm(S, 2.4, 506)) * 0.6)
    paints = {
        "Green": "#26352E",
        "Ochre": "#8E6A2B",
        "Red": "#5E2219",
        "Cream": "#A69C82",
        "Black": "#1E1C1A",
    }
    variation = (fbm(S, 2.8, 507) - 0.5) * 0.18
    for name, hx in paints.items():
        paint = np.clip(hex_rgb(hx)[None, None, :] * (1 + variation[:, :, None]), 0, 1)
        albedo = lerp(paint, bare, chip)
        albedo = lerp(albedo, hex_rgb("#15110E"), grime)
        out("Kit", f"T_Kit_Paint{name}_BC", albedo)
    metallic = np.clip(chip * 0.7, 0, 1)
    smooth = np.clip(0.42 - grime * 0.25 + chip * -0.1 + (brush - 0.5) * 0.06, 0.05, 0.8)
    ao = np.clip(1 - grime * 0.4 - smoothstep(0, 1, cavity(height, 3)) * 0.3, 0.4, 1)
    out("Kit", "T_Kit_Paint_N", normal_from_height(height, 1.5))
    out("Kit", "T_Kit_Paint_MAS", mas(metallic, ao, smooth))


# ======================================================================================================================
# Hazard stripe trim (walkway edges, door frames). 512 x 128 px = 1 m x 0.25 m.
# ======================================================================================================================
def hazard_stripes():
    W, H = 512, 128
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    stripe = ((xx + yy) % 128) < 64
    noise = fbm((H, W), 2.2, 601)
    chips = smoothstep(0.68, 0.74, fbm((H, W), 2.0, 602) * 0.8 + fbm((H, W), 1.2, 603) * 0.3)
    yellow = hex_rgb("#A57C27")
    black = hex_rgb("#1D1A17")
    albedo = np.where(stripe[:, :, None], yellow, black) * (0.9 + 0.2 * noise[:, :, None])
    bare = color_field((H, W), [(0, "#3A2E25"), (1, "#5C4030")], noise)
    albedo = lerp(albedo, bare, chips)
    grime = smoothstep(0.5, 0.95, fbm((H, W), 2.4, 604)) * 0.5
    albedo = lerp(albedo, hex_rgb("#120F0D"), grime)
    height = (1 - chips) * 0.8 + noise * 0.2
    smooth = np.clip(0.38 - grime * 0.2, 0.05, 0.8)
    out("Kit", "T_Kit_Hazard_BC", albedo)
    out("Kit", "T_Kit_Hazard_N", normal_from_height(height, 1.2))
    out("Kit", "T_Kit_Hazard_MAS", mas(np.clip(chips * 0.7, 0, 1), np.clip(1 - grime * 0.4, 0.4, 1), smooth))


# ======================================================================================================================
# Old oak planks (crates, benches, Victorian fittings). 512 px = 1 m.
# ======================================================================================================================
def wood():
    S = 512
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    plank_w = 128
    plank = (xx // plank_w).astype(np.int32)
    lx = xx % plank_w
    rng = np.random.default_rng(701)
    tone = rng.random(8).astype(np.float32)[plank % 8]
    grain = fbm((S, S), 2.0, 702, aspect=(24, 1))
    rings = np.sin((xx * 0.35 + grain * 22.0 + plank * 7.0)) * 0.5 + 0.5
    gap = 1 - smoothstep(0.0, 2.5, np.minimum(lx, plank_w - 1 - lx))
    field = np.clip(grain * 0.5 + rings * 0.25 + tone * 0.35, 0, 1)
    albedo = color_field(S, [(0, "#2E1F16"), (0.5, "#4A3424"), (1, "#6A4B33")], field)
    albedo = lerp(albedo, hex_rgb("#0E0A08"), gap * 0.9)
    grime = smoothstep(0.6, 0.95, fbm(S, 2.6, 703)) * 0.4
    albedo = lerp(albedo, hex_rgb("#1A140F"), grime)
    height = rings * 0.4 + grain * 0.5 - gap * 2.0
    out("Kit", "T_Kit_Wood_BC", albedo)
    out("Kit", "T_Kit_Wood_N", normal_from_height(height, 1.2))
    out("Kit", "T_Kit_Wood_MAS", mas(np.zeros((S, S), np.float32), np.clip(1 - gap * 0.6, 0.3, 1), np.clip(0.28 - grime * 0.15 + rings * 0.05, 0.05, 0.6)))


# ======================================================================================================================
# Rubber (hoses, seals, cables) and leather (seat, straps, bunks).
# ======================================================================================================================
def rubber_and_leather():
    S = 256
    n = fbm(S, 1.8, 801)
    albedo = color_field(S, [(0, "#121110"), (1, "#24211E")], n)
    out("Kit", "T_Kit_Rubber_BC", albedo)
    out("Kit", "T_Kit_Rubber_N", normal_from_height(n * 0.6, 1.0))
    out("Kit", "T_Kit_Rubber_MAS", mas(np.zeros((S, S), np.float32), np.ones((S, S), np.float32), np.clip(0.38 + (n - 0.5) * 0.1, 0, 1)))

    # Leather, 512 px = 0.5 m. The first version used ~3 cm Worley cells with dark creases, which read as cracked stone.
    # Real hide is a fine pebble grain (about 5 mm) with soft, elongated folds and polished wear on the high spots.
    S = 512
    T = 64                                                     # grain tile (periodic, so it repeats seamlessly)
    g1, g2, _ = worley(T, 150, 802, f2=True)
    pebble = np.tile(smoothstep(0.0, 2.2, g2 - g1), (S // T, S // T))   # 0 in the grain's grooves
    folds = fbm(S, 2.6, 804, aspect=(1.0, 3.5))
    fold = smoothstep(0.78, 1.0, 1 - np.abs(folds * 2 - 1))  # soft ridged creases running mostly one way
    broad = fbm(S, 2.6, 803)
    wear = smoothstep(0.58, 0.9, broad) * (1 - fold)
    height = pebble * 0.18 + broad * 0.5 - fold * 0.45
    albedo = color_field(S, [(0, "#2A140D"), (0.5, "#3C1D12"), (1, "#53301E")], np.clip(broad, 0, 1))
    albedo = lerp(albedo, hex_rgb("#6B4330"), wear * 0.4)
    albedo = albedo * (0.86 + 0.14 * pebble)[:, :, None]
    albedo = lerp(albedo, hex_rgb("#150906"), fold * 0.35)
    out("Kit", "T_Kit_Leather_BC", albedo)
    out("Kit", "T_Kit_Leather_N", normal_from_height(height, 1.6))
    out("Kit", "T_Kit_Leather_MAS", mas(np.zeros((S, S), np.float32), np.clip(1 - fold * 0.35, 0.5, 1),
                                        np.clip(0.36 + wear * 0.22 + pebble * 0.05 - fold * 0.12, 0.05, 0.75)))


# ======================================================================================================================
# Seabed rock and silt. 1024 px = 6 m (rock) / 8 m (silt).
# ======================================================================================================================
def rock_and_silt():
    S = 1024
    f1, f2, _ = worley(S, 70, 901, f2=True)
    cracks = 1 - smoothstep(0.0, 6.0, f2 - f1)
    big = fbm(S, 2.4, 902)
    small = fbm(S, 1.7, 903)
    height = big * 6.0 + small * 1.5 - cracks * 3.0
    cav = cavity(height, 8.0)
    albedo = color_field(S, [(0, "#1E1C1A"), (0.4, "#33302C"), (0.8, "#4A4540"), (1, "#5A544C")], np.clip(big * 0.7 + small * 0.3, 0, 1))
    algae = np.clip(smoothstep(0.0, 2.0, cav) + cracks * 0.5, 0, 1) * smoothstep(0.4, 0.7, fbm(S, 2.2, 904))
    albedo = lerp(albedo, hex_rgb("#26372F"), algae * 0.7)
    silt_top = smoothstep(0.6, 0.85, big) * 0.35
    albedo = lerp(albedo, hex_rgb("#5C5347"), silt_top)
    ao = np.clip(1 - smoothstep(0, 3, cav) * 0.6 - cracks * 0.3, 0.2, 1)
    out("Environment", "T_Env_Rock_BC", albedo)
    out("Environment", "T_Env_Rock_N", normal_from_height(height, 0.8))
    out("Environment", "T_Env_Rock_MAS", mas(np.zeros((S, S), np.float32), ao, np.clip(0.3 + algae * 0.15 - silt_top * 0.2, 0.05, 0.7)))

    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    warp = fbm(S, 3.0, 911) * 40.0
    ripples = np.sin((yy + warp) * (2 * np.pi / 64.0)) * 0.5 + 0.5
    ripples = ripples ** 1.5
    grains = fbm(S, 1.0, 912)
    broad = fbm(S, 2.8, 913)
    height = ripples * 1.2 + broad * 3.0 + grains * 0.2
    albedo = color_field(S, [(0, "#2C2722"), (0.5, "#433B33"), (1, "#5E544A")], np.clip(broad * 0.6 + ripples * 0.2 + grains * 0.2, 0, 1))
    debris = smoothstep(0.9, 0.97, fbm(S, 1.3, 914))
    albedo = lerp(albedo, hex_rgb("#7A7266"), debris * 0.6)  # shell fragments / marine snow settling
    out("Environment", "T_Env_Silt_BC", albedo)
    out("Environment", "T_Env_Silt_N", normal_from_height(height, 0.7))
    out("Environment", "T_Env_Silt_MAS", mas(np.zeros((S, S), np.float32), np.clip(0.75 + ripples * 0.25, 0, 1), np.full((S, S), 0.22, np.float32)))


# ======================================================================================================================
# FX: water normals, caustics loop, headlight cookie, light-shaft streaks, particle sprites.
# ======================================================================================================================
def fx():
    S = 512
    for i, (beta, seed, aspect) in enumerate([(3.2, 1001, (1.0, 1.0)), (2.6, 1002, (1.0, 2.5))]):
        h = fbm((S, S), beta, seed, aspect=aspect)
        out("FX", f"T_FX_WaterRipple{'AB'[i]}_N", normal_from_height(h * (18.0 if i == 0 else 10.0), 1.0))

    # Caustics: worley edge network whose feature points orbit small circles -> a seamless 32-frame loop.
    S, frames, n = 256, 32, 26
    rng = np.random.default_rng(1101)
    base_pts = rng.random((n, 2)) * S
    radii = rng.uniform(6, 18, n)
    phases = rng.uniform(0, 2 * np.pi, n)
    yy0, xx0 = np.mgrid[0:S, 0:S].astype(np.float32)
    # Static tileable domain warp bends the Voronoi edges into the curvy network real caustics show.
    yy = (yy0 + (fbm(S, 3.0, 1102) - 0.5) * 22.0) % S
    xx = (xx0 + (fbm(S, 3.0, 1103) - 0.5) * 22.0) % S
    vary = fbm(S, 2.5, 1104)
    for fidx in range(frames):
        t = 2 * np.pi * fidx / frames
        d1 = np.full((S, S), 1e9, np.float32)
        d2 = np.full((S, S), 1e9, np.float32)
        for (py, px), r, ph in zip(base_pts, radii, phases):
            cy = (py + np.sin(t + ph) * r) % S
            cx = (px + np.cos(t * (1 if ph > np.pi else -1) + ph) * r) % S
            dy = np.abs(yy - cy)
            dy = np.minimum(dy, S - dy)
            dx = np.abs(xx - cx)
            dx = np.minimum(dx, S - dx)
            d = np.sqrt(dx * dx + dy * dy)
            closer = d < d1
            d2 = np.where(closer, d1, np.minimum(d2, d))
            d1 = np.where(closer, d, d1)
        edge = np.exp(-((d2 - d1) / 1.9) ** 2) * (0.55 + 0.45 * vary)
        edge = blur(edge, 0.9)
        img = np.clip(edge * 1.6, 0, 1) ** 1.2
        save_dir = os.path.join(OUT, "FX", "Caustics")
        os.makedirs(save_dir, exist_ok=True)
        save_png(os.path.join(save_dir, f"T_FX_Caustics_{fidx:02d}.png"), np.stack([img] * 3, -1))
        if fidx == 0:
            previews.append(("T_FX_Caustics_00", img))

    # Headlight cookie: hot core, lens ring, soft dirty falloff to a hard black border (cookie edges must be black).
    S = 256
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    r = np.sqrt((xx - S / 2 + 0.5) ** 2 + (yy - S / 2 + 0.5) ** 2) / (S / 2)
    core = np.exp(-(r / 0.38) ** 2)
    ring = np.exp(-((r - 0.62) / 0.06) ** 2) * 0.22
    falloff = 1 - smoothstep(0.7, 0.97, r)
    smudge = 0.85 + 0.15 * fbm(S, 2.2, 1201)
    cookie = np.clip((0.35 + core * 0.7 + ring) * falloff * smudge, 0, 1)
    out("FX", "T_FX_HeadlightCookie", np.stack([cookie] * 3, -1))

    # Light-shaft streaks (horizontal tiling, vertical fade baked in shader).
    W, H = 256, 512
    streak = fbm((H, W), 2.0, 1301, aspect=(12.0, 1.0))
    streak = smoothstep(0.35, 0.95, streak)
    out("FX", "T_FX_LightShaft", np.stack([streak] * 3, -1))

    # Soft particle sprites (premultiplied-looking white with alpha falloff).
    S = 64
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    r = np.sqrt((xx - S / 2 + 0.5) ** 2 + (yy - S / 2 + 0.5) ** 2) / (S / 2)
    soft = np.clip(1 - r, 0, 1) ** 2.2
    out("FX", "T_FX_SoftDot", np.stack([np.ones_like(soft)] * 3 + [soft], -1))
    glow = np.clip(np.exp(-(r / 0.18) ** 2) + np.exp(-(r / 0.55) ** 2) * 0.35, 0, 1) * (1 - smoothstep(0.85, 1.0, r))
    out("FX", "T_FX_Glow", np.stack([np.ones_like(glow)] * 3 + [glow], -1))


# ======================================================================================================================
# Lit porthole seen from the sea (pass D4): a glimpse of the lamp-lit hangar through the glass, used as the emission map
# of the window glow discs behind the station's portholes. Warm light from a lamp above, a pillar and a beam in
# silhouette, darkening into the bore. Emission (sRGB), 256 px across the porthole.
# ======================================================================================================================
def window_glow():
    S = 256
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    u = (xx + 0.5) / S - 0.5            # -0.5 .. 0.5, +u right
    v = 0.5 - (yy + 0.5) / S            # +v up
    r = np.sqrt(u * u + v * v) / 0.5
    lamp = np.exp(-(((u + 0.08) / 0.32) ** 2 + ((v - 0.34) / 0.22) ** 2))          # pendant lamp above, off-centre
    wash = 0.42 + 0.58 * smoothstep(-0.5, 0.45, v)                                     # walls lit from above
    light = 0.35 * wash + 0.85 * lamp
    pillar = 1.0 - 0.72 * smoothstep(0.035, 0.0, np.abs(u - 0.21) - 0.05)             # a column in silhouette
    beam = 1.0 - 0.6 * smoothstep(0.03, 0.0, np.abs(v - 0.27) - 0.025) * smoothstep(-0.5, -0.2, u)
    floor = 1.0 - 0.45 * smoothstep(-0.18, -0.3, v)                                     # darker deck clutter low down
    grain = 0.9 + 0.1 * fbm(S, 2.4, 1401)
    bore = 1.0 - smoothstep(0.62, 0.98, r)                                               # the bore's shadow at the rim
    val = np.clip(light * pillar * beam * floor * grain * bore, 0, 1)
    tint = np.stack([np.ones_like(val), 0.72 + 0.1 * lamp, 0.46 + 0.12 * lamp], -1)
    out("FX", "T_FX_WindowGlow_E", np.clip(val[:, :, None] * tint, 0, 1))


# ======================================================================================================================
# Nautical chart (expedition board / chart table). 1024 x 768, aged paper with depth contours, grid, a trench and marks.
# ======================================================================================================================
def chart():
    H, Wd = 768, 1024
    yy, xx = np.mgrid[0:H, 0:Wd].astype(np.float32)
    paper_noise = fbm((H, Wd), 2.2, 1401)
    paper = color_field((H, Wd), [(0, "#9C8C6A"), (0.5, "#B7A67F"), (1, "#C9B993")], paper_noise)
    stains = smoothstep(0.7, 0.95, fbm((H, Wd), 2.6, 1402))
    paper = lerp(paper, hex_rgb("#6E5A3C"), stains * 0.45)
    edge = np.minimum(np.minimum(xx, Wd - 1 - xx), np.minimum(yy, H - 1 - yy))
    paper = lerp(paper, hex_rgb("#5A4630"), (1 - smoothstep(0, 40, edge)) * 0.6)
    # bathymetry: smooth seabed + a trench along the course line; uniform-width contour lines via |grad|
    depth = blur(fbm((H, Wd), 3.4, 1403), 18.0) * 2.2
    t_line = ((xx - Wd * 0.62) * (Wd * 0.3 - Wd * 0.62) + (yy - H * 0.18) * (H * 0.78 - H * 0.18)) / ((Wd * 0.32) ** 2 + (H * 0.6) ** 2)
    px = Wd * 0.62 + np.clip(t_line, -0.2, 1.3) * (Wd * 0.3 - Wd * 0.62)
    py = H * 0.18 + np.clip(t_line, -0.2, 1.3) * (H * 0.78 - H * 0.18)
    off = np.sqrt((xx - px) ** 2 + (yy - py) ** 2)
    depth = depth + np.exp(-(off / 90.0) ** 2) * np.clip(t_line + 0.2, 0, 1.2) * 1.2
    depth = (depth - depth.min()) / (depth.max() - depth.min())
    step = 0.06
    f = depth / step
    gy, gx = np.gradient(f)
    gmag = np.sqrt(gx * gx + gy * gy) + 1e-4
    dline = np.abs(f - np.round(f)) / gmag
    lines = 1 - smoothstep(0.6, 1.6, dline)
    major = (np.round(f).astype(np.int32) % 4 == 0)
    ink = hex_rgb("#2B3A44")
    paper = lerp(paper, ink, lines * np.where(major, 0.7, 0.35))
    paper = lerp(paper, hex_rgb("#4F6575"), smoothstep(0.45, 0.95, depth) * 0.4)
    grid = ((xx % 128) < 1.6) | ((yy % 128) < 1.6)
    paper = np.where(grid[:, :, None], lerp(paper, ink, 0.35), paper)
    # course line and destination mark
    ax, ay, bx, by = Wd * 0.62, H * 0.18, Wd * 0.3, H * 0.78
    t = np.clip(((xx - ax) * (bx - ax) + (yy - ay) * (by - ay)) / ((bx - ax) ** 2 + (by - ay) ** 2), 0, 1)
    dist = np.sqrt((xx - (ax + t * (bx - ax))) ** 2 + (yy - (ay + t * (by - ay))) ** 2)
    dashes = ((t * 40.0) % 1.0) < 0.6
    red = hex_rgb("#8E2B1E")
    paper = np.where(((dist < 2.2) & dashes)[:, :, None], red, paper)
    for (mx, my, size) in ((bx, by, 18.0),):
        d1 = np.abs((xx - mx) - (yy - my))
        d2 = np.abs((xx - mx) + (yy - my))
        within = (np.abs(xx - mx) < size) & (np.abs(yy - my) < size)
        paper = np.where(((d1 < 3.0) | (d2 < 3.0))[:, :, None] & within[:, :, None], red, paper)
    station = np.sqrt((xx - ax) ** 2 + (yy - ay) ** 2)
    paper = np.where(((np.abs(station - 14) < 2.5) | (station < 4))[:, :, None], ink, paper)
    out("Props", "T_Prop_Chart_BC", paper)


def contact_sheet():
    if not previews:
        return
    os.makedirs(PREVIEW_DIR, exist_ok=True)
    cell = 192
    cols = 6
    rows = (len(previews) + cols - 1) // cols
    sheet = np.zeros((rows * cell, cols * cell, 3), np.float32)
    for i, (name, img) in enumerate(previews):
        a = np.asarray(img, np.float32)
        if a.ndim == 2:
            a = np.stack([a] * 3, -1)
        a = a[:, :, :3]
        ys = np.linspace(0, a.shape[0] - 1, cell).astype(int)
        xs = np.linspace(0, a.shape[1] - 1, cell).astype(int)
        r, c = divmod(i, cols)
        sheet[r * cell:(r + 1) * cell, c * cell:(c + 1) * cell] = a[ys][:, xs]
    save_png(os.path.join(PREVIEW_DIR, "textures_contact.png"), sheet)


GENERATORS = {
    "iron": iron_plate, "brass": brass, "verdigris": verdigris, "grate": grate, "tread": tread_plate,
    "paint": painted_metal, "hazard": hazard_stripes, "wood": wood, "soft": rubber_and_leather,
    "rock": rock_and_silt, "fx": fx, "chart": chart, "window": window_glow,
}

if __name__ == "__main__":
    wanted = sys.argv[1:] or list(GENERATORS)
    for key in wanted:
        t0 = time.time()
        GENERATORS[key]()
        print(f"{key}: {time.time() - t0:.1f}s")
    contact_sheet()
    print("done ->", OUT)
