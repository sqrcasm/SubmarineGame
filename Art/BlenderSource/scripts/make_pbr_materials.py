"""Processes CC0 scanned PBR sets into the project's packed texture format (playtest pass, Pass D).

Sources (CC0, see Docs/Credits.md): Poly Haven (polyhaven.com) and ambientCG (ambientcg.com), downloaded by the playtest pass
into Art/TextureSource/CC0/{polyhaven,ambientcg}/<asset>/ (git-ignored; re-download with the URLs in Credits.md).

Outputs, per material set, into Assets/Art/Textures/PBR/<Set>/:
  T_<Set>_BC.png   albedo (sRGB)
  T_<Set>_N.png    normal map, OpenGL convention (Unity)
  T_<Set>_MAS.png  packed mask for URP Lit: R metallic, G ambient occlusion, B height, A smoothness (1 - roughness)

Derived sets recolour a scanned source while keeping its wear (paint is recoloured, rust and chips are kept), so the paints,
brass and verdigris share the same physical detail as the scans.

Run: blender -b --factory-startup -P make_pbr_materials.py [-- set1 set2 ...]
"""
import json
import math
import os
import sys

import bpy
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
SRC = os.path.join(ROOT, "Art", "TextureSource", "CC0")
OUT = os.path.join(ROOT, "Assets", "Art", "Textures", "PBR")
MANIFEST = os.path.join(OUT, "pbr_sets.json")


# ----------------------------------------------------------------------------------------------------------------------
# image IO
# ----------------------------------------------------------------------------------------------------------------------

def load(path, linear):
    img = bpy.data.images.load(path, check_existing=False)
    img.colorspace_settings.name = "Non-Color" if linear else "sRGB"
    w, h = img.size
    px = np.empty(w * h * 4, np.float32)
    img.pixels.foreach_get(px)
    bpy.data.images.remove(img)
    return px.reshape(h, w, 4)


def resize(a, size):
    h, w = a.shape[:2]
    if (w, h) == (size, size):
        return a
    ys = (np.arange(size) * h / size).astype(int)
    xs = (np.arange(size) * w / size).astype(int)
    return a[ys][:, xs]


def save(path, rgba, linear):
    h, w = rgba.shape[:2]
    img = bpy.data.images.new(os.path.basename(path), w, h, alpha=True, float_buffer=False)
    img.colorspace_settings.name = "Non-Color" if linear else "sRGB"
    img.pixels.foreach_set(np.clip(rgba, 0.0, 1.0).astype(np.float32).ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    sc = bpy.context.scene
    sc.render.image_settings.file_format = "PNG"
    sc.render.image_settings.color_mode = "RGBA"
    sc.render.image_settings.compression = 90
    img.save()
    bpy.data.images.remove(img)


def save_jpg(path, rgb):
    h, w = rgb.shape[:2]
    img = bpy.data.images.new(os.path.basename(path), w, h, alpha=False, float_buffer=False)
    img.colorspace_settings.name = "sRGB"
    img.pixels.foreach_set(np.dstack([np.clip(rgb, 0.0, 1.0), np.ones((h, w), np.float32)]).astype(np.float32).ravel())
    sc = bpy.context.scene
    sc.render.image_settings.file_format = "JPEG"
    sc.render.image_settings.quality = 95
    sc.render.image_settings.color_mode = "RGB"
    sc.view_settings.view_transform = "Standard"
    img.save_render(path, scene=sc)
    bpy.data.images.remove(img)


def srgb_to_lin(c):
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def lin_to_srgb(c):
    c = np.clip(c, 0.0, 1.0)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(c, 1.0 / 2.4) - 0.055)


def saturation(rgb):
    mx = rgb.max(axis=2)
    mn = rgb.min(axis=2)
    return np.where(mx > 1e-4, (mx - mn) / np.maximum(mx, 1e-4), 0.0)


def luminance(rgb):
    return rgb[..., 0] * 0.2126 + rgb[..., 1] * 0.7152 + rgb[..., 2] * 0.0722


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3 - 2 * t)


# ----------------------------------------------------------------------------------------------------------------------
# sources
# ----------------------------------------------------------------------------------------------------------------------

def polyhaven(asset):
    d = os.path.join(SRC, "polyhaven", asset)
    files = os.listdir(d)

    def find(tag):
        for f in files:
            if f.startswith(asset + "_" + tag + "_") and f.endswith(".jpg"):
                return os.path.join(d, f)
        return None

    diff = find("diff") or find("albedo")
    info = json.load(open(os.path.join(d, "info.json"), encoding="utf-8"))
    size_m = info["dimensions"][0] / 1000.0 if info.get("dimensions") else 1.0
    authors = ", ".join(info.get("authors", {}).keys())
    albedo = load(diff, False)[..., :3]
    normal = load(find("nor_gl"), True)[..., :3]
    arm = load(find("arm"), True)
    disp_path = find("disp")
    height = load(disp_path, True)[..., 0] if disp_path else np.full(albedo.shape[:2], 0.5, np.float32)
    return dict(albedo=albedo, normal=normal, ao=arm[..., 0], rough=arm[..., 1], metal=arm[..., 2], height=height, size=size_m,
                source=f"Poly Haven '{asset}' by {authors}, CC0, https://polyhaven.com/a/{asset}")


def ambientcg(asset):
    d = os.path.join(SRC, "ambientcg", asset)
    files = os.listdir(d)

    def find(tag):
        for f in files:
            if f.endswith("_" + tag + ".jpg"):
                return os.path.join(d, f)
        return None

    albedo = load(find("Color"), False)[..., :3]
    h, w = albedo.shape[:2]
    normal = load(find("NormalGL"), True)[..., :3]
    rough = load(find("Roughness"), True)[..., 0]
    mpath = find("Metalness")
    metal = load(mpath, True)[..., 0] if mpath else np.zeros((h, w), np.float32)
    aopath = find("AmbientOcclusion")
    ao = load(aopath, True)[..., 0] if aopath else np.ones((h, w), np.float32)
    dpath = find("Displacement")
    height = load(dpath, True)[..., 0] if dpath else np.full((h, w), 0.5, np.float32)
    opath = find("Opacity")
    opacity = load(opath, True)[..., 0] if opath else None
    return dict(albedo=albedo, normal=normal, ao=ao, rough=rough, metal=metal, height=height, size=1.0, opacity=opacity,
                source=f"ambientCG '{asset}', CC0, https://ambientcg.com/view?id={asset}")


# ----------------------------------------------------------------------------------------------------------------------
# recolouring
# ----------------------------------------------------------------------------------------------------------------------

def repaint(s, color, paint_sat=(0.16, 0.34), value=1.0, keep_rust=True):
    """Recolour the low-saturation paint areas of a scan to `color` (sRGB tuple), keeping its rust and grime."""
    a = s["albedo"]
    lum = luminance(srgb_to_lin(a))
    sat = saturation(a)
    paint = 1.0 - smoothstep(paint_sat[0], paint_sat[1], sat) if keep_rust else np.ones_like(sat)
    ref = np.percentile(lum[paint > 0.5], 60) if (paint > 0.5).any() else max(1e-3, lum.mean())
    shade = np.clip((lum / max(ref, 1e-3)) ** 0.85, 0.0, 1.6) * value
    target = srgb_to_lin(np.array(color, np.float32))[None, None, :] * shade[..., None]
    out = srgb_to_lin(a) * (1.0 - paint[..., None]) + target * paint[..., None]
    t = dict(s)
    t["albedo"] = lin_to_srgb(out)
    return t


def hue(rgb):
    mx = rgb.max(axis=2)
    mn = rgb.min(axis=2)
    d = np.maximum(mx - mn, 1e-5)
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    h = np.where(mx == r, ((g - b) / d) % 6.0, np.where(mx == g, (b - r) / d + 2.0, (r - g) / d + 4.0)) / 6.0
    return np.where(mx - mn < 1e-4, 0.0, h)


def repaint_hue(s, color, tol=0.06, value=1.0, src_hue=None):
    """Recolour the dominant paint colour of a scan (found by hue), keeping rust, chips and grime of other hues."""
    a = s["albedo"]
    hh = hue(a)
    sat = saturation(a)
    if src_hue is None:
        sel = sat > 0.15
        src_hue = float(np.median(hh[sel])) if sel.any() else 0.0
    dist = np.abs((hh - src_hue + 0.5) % 1.0 - 0.5)
    paint = (1.0 - smoothstep(tol, tol * 1.8, dist)) * smoothstep(0.05, 0.14, sat)
    lum = luminance(srgb_to_lin(a))
    ref = np.percentile(lum[paint > 0.5], 55) if (paint > 0.5).any() else max(1e-3, lum.mean())
    shade = np.clip((lum / max(ref, 1e-3)) ** 0.9, 0.0, 1.6) * value
    target = srgb_to_lin(np.array(color, np.float32))[None, None, :] * shade[..., None]
    out = srgb_to_lin(a) * (1.0 - paint[..., None]) + target * paint[..., None]
    t = dict(s)
    t["albedo"] = lin_to_srgb(out)
    return t


def metalize(s, color, rough_scale=0.85, rough_bias=0.0):
    """Turn a scanned worn sheet into a coloured bare metal (brass, copper): metallic 1 except in dirt."""
    a = s["albedo"]
    lum = luminance(srgb_to_lin(a))
    var = np.clip(lum / max(np.percentile(lum, 70), 1e-3), 0.25, 1.4)
    dirt = smoothstep(0.55, 0.25, var)
    base = srgb_to_lin(np.array(color, np.float32))[None, None, :] * var[..., None] ** 0.6
    grime = srgb_to_lin(np.array((0.08, 0.06, 0.04), np.float32))[None, None, :]
    out = base * (1.0 - dirt[..., None] * 0.7) + grime * dirt[..., None] * 0.7
    t = dict(s)
    t["albedo"] = lin_to_srgb(out)
    t["metal"] = np.clip(1.0 - dirt * 0.8, 0.0, 1.0)
    t["rough"] = np.clip(s["rough"] * rough_scale + rough_bias + dirt * 0.25, 0.05, 1.0)
    return t


def patina(base, crust_source, color=(0.26, 0.44, 0.39), amount=0.55):
    """Verdigris: copper with a teal oxide crust where the crust source is rough/encrusted."""
    crust = smoothstep(0.35, 0.75, resize(crust_source["rough"][..., None], base["albedo"].shape[0])[..., 0])
    crust = np.clip(crust * amount * 1.6, 0.0, 1.0)
    pat = srgb_to_lin(np.array(color, np.float32))[None, None, :] * (0.75 + 0.5 * resize(luminance(crust_source["albedo"])[..., None], base["albedo"].shape[0]))
    out = srgb_to_lin(base["albedo"]) * (1 - crust[..., None]) + pat * crust[..., None]
    t = dict(base)
    t["albedo"] = lin_to_srgb(out)
    t["metal"] = base["metal"] * (1 - crust)
    t["rough"] = np.clip(base["rough"] * (1 - crust) + 0.85 * crust, 0.05, 1.0)
    return t


def weather_stone(s, tint, desat=0.8, value=1.0, rough_bias=0.0):
    """Stone long under the sea (milestone 2, the chapel): the scan's colour bleached toward a cold grey, its shading and
    its mortar kept, a little rougher."""
    a = srgb_to_lin(s["albedo"])
    lum = luminance(a)
    shade = np.clip(lum / max(float(np.percentile(lum, 50)), 1e-3), 0.0, 2.0) ** 0.9 * value
    target = srgb_to_lin(np.array(tint, np.float32))[None, None, :] * shade[..., None]
    t = dict(s)
    t["albedo"] = lin_to_srgb(a * (1.0 - desat) + target * desat)
    t["rough"] = np.clip(s["rough"] + rough_bias, 0.05, 1.0)
    return t


def hazard(s, stripe_color=(0.86, 0.6, 0.12), dark_color=(0.05, 0.045, 0.04), stripes=4):
    """Worn hazard chevrons: diagonal stripes painted over a scanned yellow-paint sheet, rust showing through."""
    a = s["albedo"]
    h, w = a.shape[:2]
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    u, v = xx / w, yy / h
    phase = (u + v * 0.25) * stripes            # tile is 1 m x 0.25 m in UV
    band = smoothstep(0.47, 0.53, np.abs(np.mod(phase, 1.0) - 0.5) * 2.0)
    dark = repaint_hue(s, dark_color, tol=0.05)["albedo"]
    yel = s["albedo"]
    t = dict(s)
    t["albedo"] = yel * band[..., None] + dark * (1 - band[..., None])
    return t


# ----------------------------------------------------------------------------------------------------------------------
# sets
# ----------------------------------------------------------------------------------------------------------------------

def SETS():
    ph, acg = polyhaven, ambientcg
    return {
        # name: (builder, resolution, notes)
        "IronPlate": (lambda: ph("metal_plate_02"), 2048, "station walls, bulkheads, interior plating"),
        "SubHull": (lambda: ph("rusty_metal_04"), 2048, "submarine exterior steel"),
        "TreadPlate": (lambda: ph("metal_plate"), 2048, "diamond tread decks"),
        "TreadRusty": (lambda: ph("metal_grate_rusty"), 2048, "wet rusty tread around the moon pool"),
        "Grate": (lambda: acg("MetalWalkway010"), 2048, "walkway grating (alpha-tested)"),
        "PaintGreen": (lambda: ph("green_metal_rust"), 2048, "painted machinery green"),
        "PaintOchre": (lambda: ph("rusty_metal_03"), 1024, "yellow-ochre safety paint"),
        "PaintCream": (lambda: ph("rusty_metal_02"), 1024, "off-white enamel"),
        "PaintRed": (lambda: repaint_hue(ph("green_metal_rust"), (0.40, 0.07, 0.05), tol=0.1), 1024, "oxide-red paint (valves, wheels)"),
        "PaintBlack": (lambda: repaint_hue(ph("green_metal_rust"), (0.055, 0.055, 0.05), tol=0.1), 1024, "black enamel"),
        "Hazard": (lambda: hazard(ph("rusty_metal_03")), 1024, "worn hazard chevrons"),
        # Pass D2 sub repaint (StyleGuide 2): dark steel-grey hull and faded international-orange sail and planes, the
        # scan's rust chips and streaks kept.
        "SubPaintGrey": (lambda: repaint_hue(ph("green_metal_rust"), (0.23, 0.24, 0.235), tol=0.1), 2048, "submarine hull paint, dark steel grey"),
        "SubPaintOrange": (lambda: repaint_hue(ph("green_metal_rust"), (0.5, 0.31, 0.21), tol=0.1), 1024, "submarine sail and planes, faded international orange"),
        "Brass": (lambda: metalize(ph("rusty_metal_sheet"), (0.66, 0.48, 0.22), 0.8, 0.05), 1024, "aged brass"),
        "Verdigris": (lambda: patina(metalize(acg("Metal047A"), (0.62, 0.36, 0.22), 0.9), ph("rust_coarse_01")), 1024, "copper with verdigris"),
        "Wood": (lambda: ph("worn_planks"), 1024, "worn planking"),
        "Rubber": (lambda: acg("Rubber004"), 1024, "black rubber"),
        "Leather": (lambda: ph("brown_leather"), 1024, "seat leather"),
        "Canvas": (lambda: ph("hessian_230"), 1024, "canvas (diving suit)"),
        "Rust": (lambda: ph("rust_coarse_01"), 1024, "heavy rust / encrustation"),
        "MarineGrowth": (lambda: ph("concrete_moss"), 1024, "marine growth on submerged surfaces"),
        "Silt": (lambda: ph("coral_mud_01"), 2048, "seabed silt"),
        "Rock": (lambda: ph("dark_rock"), 1024, "seabed rock"),
        "RockGrowth": (lambda: ph("lichen_rock"), 1024, "rock with growth"),
        # The Sunken Chapel (milestone 2): a drowned seminary's coursed ashlar, the dark slate of its quay and footings, the
        # nave's big flagstones and the cloister's paving, all bleached cold by a century under the sea.
        "ChapelAshlar": (lambda: weather_stone(ph("medieval_blocks_05"), (0.43, 0.44, 0.41), 0.82, 1.0, 0.04), 2048, "chapel walls, coursed ashlar"),
        "ChapelSlate": (lambda: weather_stone(ph("castle_wall_varriation"), (0.29, 0.3, 0.29), 0.7, 1.0, 0.03), 2048, "chapel quay, footings, crypt"),
        "ChapelFlagstone": (lambda: weather_stone(ph("large_grey_tiles"), (0.45, 0.45, 0.43), 0.6, 0.95), 2048, "nave and chancel floor flagstones"),
        "ChapelPaving": (lambda: weather_stone(ph("monastery_stone_floor"), (0.36, 0.36, 0.34), 0.7, 1.0, 0.02), 1024, "cloister walks and porch paving"),
    }


def build(name, builder, res):
    s = builder()
    folder = os.path.join(OUT, name)
    os.makedirs(folder, exist_ok=True)
    alb = resize(s["albedo"], res)
    nrm = resize(s["normal"], res)
    ao = resize(s["ao"][..., None], res)[..., 0]
    rough = resize(s["rough"][..., None], res)[..., 0]
    metal = resize(s["metal"][..., None], res)[..., 0]
    height = resize(s["height"][..., None], res)[..., 0]
    a = np.ones(alb.shape[:2], np.float32)
    if s.get("opacity") is not None:
        a = resize(s["opacity"][..., None], res)[..., 0]
    if s.get("opacity") is not None:
        save(os.path.join(folder, f"T_PBR_{name}_BC.png"), np.dstack([alb, a]), linear=False)
    else:
        save_jpg(os.path.join(folder, f"T_PBR_{name}_BC.jpg"), alb)
    save(os.path.join(folder, f"T_PBR_{name}_N.png"), np.dstack([nrm, np.ones_like(a)]), linear=True)
    mas = np.dstack([metal, ao, height, 1.0 - rough])
    save(os.path.join(folder, f"T_PBR_{name}_MAS.png"), mas, linear=True)
    return dict(size_m=round(float(s["size"]), 3), resolution=res, source=s["source"], alpha=s.get("opacity") is not None,
                albedo_mean=[round(float(x), 3) for x in alb.reshape(-1, 3).mean(axis=0)],
                rough_mean=round(float(rough.mean()), 3), metal_mean=round(float(metal.mean()), 3))


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    sets = SETS()
    manifest = json.load(open(MANIFEST, encoding="utf-8")) if os.path.exists(MANIFEST) else {}
    for name, (builder, res, notes) in sets.items():
        if argv and name not in argv:
            continue
        info = build(name, builder, res)
        info["notes"] = notes
        manifest[name] = info
        print("PBR", name, info)
    os.makedirs(OUT, exist_ok=True)
    json.dump(manifest, open(MANIFEST, "w", encoding="utf-8"), indent=2)


main()
