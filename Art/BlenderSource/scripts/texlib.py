"""Tileable procedural texture toolkit (numpy only, no Blender dependency).

Everything here wraps at the image borders (FFT-based noise, wrapped blurs and derivatives), so every generated texture
tiles seamlessly. Run with Blender's bundled Python, which ships numpy:
    "C:/Program Files/Blender Foundation/Blender 5.2/5.2/python/bin/python.exe" make_textures.py
"""
import struct
import zlib

import numpy as np

# ----------------------------------------------------------------------------------------------------------------------
# PNG output (8-bit, no external dependencies)
# ----------------------------------------------------------------------------------------------------------------------


def save_png(path, img):
    """img: float array HxW, HxWx3 or HxWx4 in 0..1 (already in the color space the texture should be stored in)."""
    a = np.clip(np.asarray(img, dtype=np.float32), 0.0, 1.0)
    if a.ndim == 2:
        a = a[:, :, None]
    h, w, c = a.shape
    color_type = {1: 0, 2: 4, 3: 2, 4: 6}[c]
    data = (a * 255.0 + 0.5).astype(np.uint8)
    raw = b"".join(b"\x00" + data[y].tobytes() for y in range(h))

    def chunk(tag, payload):
        return struct.pack(">I", len(payload)) + tag + payload + struct.pack(">I", zlib.crc32(tag + payload) & 0xFFFFFFFF)

    png = b"\x89PNG\r\n\x1a\n"
    png += chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, color_type, 0, 0, 0))
    png += chunk(b"IDAT", zlib.compress(raw, 6))
    png += chunk(b"IEND", b"")
    with open(path, "wb") as f:
        f.write(png)


def srgb_to_linear(c):
    c = np.asarray(c, dtype=np.float32)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def hex_rgb(h):
    h = h.lstrip("#")
    return np.array([int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4)], dtype=np.float32)


# ----------------------------------------------------------------------------------------------------------------------
# Noise (all periodic)
# ----------------------------------------------------------------------------------------------------------------------


def _freq_grid(h, w):
    fy = np.fft.fftfreq(h)[:, None]
    fx = np.fft.fftfreq(w)[None, :]
    return np.sqrt(fx * fx + fy * fy)


def fbm(size, beta=2.0, seed=0, lowcut=0.0, highcut=None, aspect=(1.0, 1.0)):
    """Spectral-synthesis fractal noise in 0..1. beta=2 ~ classic fBm look, higher = smoother.
    aspect stretches the spectrum (e.g. (1, 8) gives horizontal streaks)."""
    h, w = (size, size) if isinstance(size, int) else size
    rng = np.random.default_rng(seed)
    white = rng.standard_normal((h, w)).astype(np.float32)
    fy = np.fft.fftfreq(h)[:, None] * aspect[0]
    fx = np.fft.fftfreq(w)[None, :] * aspect[1]
    f = np.sqrt(fx * fx + fy * fy)
    f[0, 0] = 1.0
    amp = f ** (-beta / 2.0)
    if lowcut > 0:
        amp *= np.clip((f - lowcut) / lowcut, 0, 1)
    if highcut is not None:
        amp *= np.exp(-(f / highcut) ** 2)
    amp[0, 0] = 0.0
    spec = np.fft.fft2(white) * amp
    out = np.real(np.fft.ifft2(spec)).astype(np.float32)
    return normalize(out)


def normalize(a):
    lo, hi = np.percentile(a, 0.5), np.percentile(a, 99.5)
    return np.clip((a - lo) / max(hi - lo, 1e-6), 0, 1).astype(np.float32)


def blur(a, sigma):
    """Wrapped gaussian blur via FFT (works on 2D or HxWxC)."""
    if sigma <= 0:
        return a
    h, w = a.shape[:2]
    fy = np.fft.fftfreq(h)[:, None]
    fx = np.fft.fftfreq(w)[None, :]
    g = np.exp(-2.0 * (np.pi ** 2) * (sigma ** 2) * (fx * fx + fy * fy)).astype(np.float32)
    if a.ndim == 2:
        return np.real(np.fft.ifft2(np.fft.fft2(a) * g)).astype(np.float32)
    return np.stack([np.real(np.fft.ifft2(np.fft.fft2(a[:, :, i]) * g)) for i in range(a.shape[2])], -1).astype(np.float32)


def directional_blur(a, length, axis=0, steps=24):
    """Smear downward along +axis (wrapped), used for rust/grime streaks under rivets."""
    acc = np.zeros_like(a)
    wsum = 0.0
    for i in range(steps):
        t = i / max(steps - 1, 1)
        weight = (1.0 - t) ** 1.5
        acc += np.roll(a, int(t * length), axis=axis) * weight
        wsum += weight
    return acc / wsum


def worley(size, n_points, seed=0, f2=False):
    """Periodic Worley noise (distance to nearest feature point, in pixels). Returns (F1, F2 or None, cell id)."""
    h, w = (size, size) if isinstance(size, int) else size
    rng = np.random.default_rng(seed)
    pts = rng.random((n_points, 2)) * np.array([h, w])
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    d1 = np.full((h, w), 1e9, np.float32)
    d2 = np.full((h, w), 1e9, np.float32)
    cell = np.zeros((h, w), np.int32)
    for i, (py, px) in enumerate(pts):
        dy = np.abs(yy - py)
        dy = np.minimum(dy, h - dy)
        dx = np.abs(xx - px)
        dx = np.minimum(dx, w - dx)
        d = np.sqrt(dx * dx + dy * dy)
        closer = d < d1
        if f2:
            d2 = np.where(closer, d1, np.minimum(d2, d))
        cell = np.where(closer, i, cell)
        d1 = np.where(closer, d, d1)
    return d1, (d2 if f2 else None), cell


# ----------------------------------------------------------------------------------------------------------------------
# Derived maps
# ----------------------------------------------------------------------------------------------------------------------


def normal_from_height(height, strength=4.0):
    """Tangent-space normal map (OpenGL / Unity convention, +Y up) packed to 0..1."""
    dx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5
    dy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5
    # Image row 0 is the top of the texture (v=1) so +v is -row.
    nx = -dx * strength
    ny = dy * strength
    nz = np.ones_like(height)
    length = np.sqrt(nx * nx + ny * ny + nz * nz)
    n = np.stack([nx / length, ny / length, nz / length], -1)
    return n * 0.5 + 0.5


def cavity(height, sigma=3.0):
    """>0 in crevices (good for grime/AO), <0 on ridges (good for edge wear)."""
    return blur(height, sigma) - height


def mas(metallic, ao, smoothness):
    """Pack Metallic (R), Ambient Occlusion (G) and Smoothness (A) the way URP Lit reads them."""
    m = np.broadcast_to(metallic, ao.shape)
    zeros = np.zeros_like(ao)
    return np.stack([m, ao, zeros, smoothness], -1)


def lerp(a, b, t):
    t = np.asarray(t, dtype=np.float32)
    if np.ndim(a) and np.ndim(t) == 2 and np.ndim(a) == 1:
        t = t[:, :, None]
    elif np.ndim(t) == 2 and np.ndim(a) == 3:
        t = t[:, :, None]
    return a + (b - a) * t


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def color_field(size, colors, field):
    """Map a 0..1 field through a list of (position, hex) color stops."""
    out = np.zeros((field.shape[0], field.shape[1], 3), np.float32)
    stops = sorted(colors)
    for i in range(len(stops) - 1):
        p0, c0 = stops[i]
        p1, c1 = stops[i + 1]
        t = np.clip((field - p0) / max(p1 - p0, 1e-6), 0, 1)
        mask = (field >= p0) & (field <= p1) if i < len(stops) - 2 else (field >= p0)
        seg = lerp(hex_rgb(c0), hex_rgb(c1), t)
        out = np.where(mask[:, :, None], seg, out)
    first_p, first_c = stops[0]
    out = np.where((field < first_p)[:, :, None], hex_rgb(first_c), out)
    return out


def tile_preview(img, n=2):
    """Repeat a texture n x n (for eyeballing seams)."""
    return np.tile(img, (n, n, 1) if img.ndim == 3 else (n, n))
