"""Chaff cloud textures (numpy). Writes into assets/effects/:
  chaff_haze.png   2x2 frames of 512 px thin, torn wisps (cirrus-like, with holes). Same channel layout as
                   smoke_atlas.png so fx_smoke.gdshader can draw it: RG = normal xy, B = cavity shade, A = density.
  chaff_glint.png  2x2 frames of 128 px fibre glints: a sharp needle core with a short streak and a small soft
                   halo, some slightly bent (greyscale intensity in RGB, A = intensity).
Usage: python3 tools/fx/chaffgen.py [outdir]
"""
import os
import sys

import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter, zoom

OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), "../../assets/effects")
os.makedirs(OUT, exist_ok=True)


def noise(n, rng, octaves, base, gain=0.55, warp=None):
    acc = np.zeros((n, n), np.float32)
    amp, tot, cells = 1.0, 0.0, base
    for _ in range(octaves):
        g = rng.random((cells + 1, cells + 1)).astype(np.float32)
        up = zoom(g, n / (cells + 1), order=3)[:n, :n]
        if up.shape != (n, n):
            up = np.pad(up, ((0, n - up.shape[0]), (0, n - up.shape[1])), mode="edge")
        acc += amp * up
        tot += amp
        amp *= gain
        cells *= 2
    return acc / tot


def wisp(n, seed):
    rng = np.random.default_rng(seed)
    y, x = np.mgrid[0:n, 0:n].astype(np.float32) / n * 2 - 1
    # domain-warped streaky noise stretched along a random direction: torn veils, not cotton balls
    a = rng.uniform(0, np.pi)
    u = x * np.cos(a) + y * np.sin(a)
    v = -x * np.sin(a) + y * np.cos(a)
    w1 = noise(n, rng, 5, 3) - 0.5
    w2 = noise(n, rng, 5, 3) - 0.5
    uu = u + w1 * 0.9
    vv = v * 2.2 + w2 * 0.9
    # sample a base noise at warped coords
    base = noise(n * 2, rng, 6, 4)
    ix = np.clip(((uu * 0.5 + 0.5) * (2 * n - 1)), 0, 2 * n - 1).astype(int)
    iy = np.clip(((vv * 0.25 + 0.5) * (2 * n - 1)), 0, 2 * n - 1).astype(int)
    d = base[iy, ix]
    d = np.clip((d - 0.30) * 2.0, 0, 1)
    holes = noise(n, rng, 4, 6)
    d *= np.clip((holes - 0.2) * 2.5, 0, 1)                    # internal holes
    fine = noise(n, rng, 6, 16)
    d *= 0.65 + 0.7 * fine                                      # fibrous fine detail
    r = np.sqrt(x * x * 0.8 + y * y * 1.1)
    edge = noise(n, rng, 5, 5) * 0.45
    body = gaussian_filter(noise(n, rng, 3, 3), 6)
    d = np.maximum(d, 0.45 * np.clip((body - 0.3) * 3, 0, 1))  # a soft veil joins the streaks
    d *= np.clip((1.05 - r - edge + 0.25) * 2.0, 0, 1)         # ragged, torn outline
    d = gaussian_filter(d, 1.2)
    d = np.clip(d / max(d.max(), 1e-4), 0, 1) ** 1.25
    # hard guarantee: zero well inside the card edge (any alpha left at the border shows as a square once
    # dozens of cards overlap)
    rr = np.sqrt(x * x + y * y)
    win = np.clip((0.95 - rr) / 0.4, 0, 1)
    d *= win * win * (3 - 2 * win)
    # normal from the density "height", cavity shade from local thickness
    h = gaussian_filter(d, 4.0)
    gy, gx = np.gradient(h)
    k = 9.0
    nx, ny = -gx * k * n / 64, -gy * k * n / 64
    nz = np.ones_like(nx)
    ln = np.sqrt(nx * nx + ny * ny + nz * nz)
    nx, ny = nx / ln, ny / ln
    shade = np.clip(0.75 + 0.25 * (h - gaussian_filter(h, 12.0)) * 8.0, 0, 1)
    return np.stack([nx * 0.5 + 0.5, ny * 0.5 + 0.5, shade, d], -1)


def glint(n, seed):
    rng = np.random.default_rng(seed)
    y, x = np.mgrid[0:n, 0:n].astype(np.float32) / n * 2 - 1
    bend = rng.uniform(-0.25, 0.25)
    xx = x - bend * (y * y)                                     # slightly bent fibre
    length = rng.uniform(0.55, 0.85)
    core = np.exp(-(xx / 0.035) ** 2) * np.clip(1 - (np.abs(y) / length) ** 2, 0, 1)
    streak = np.exp(-(xx / 0.09) ** 2) * np.exp(-(y / (length * 0.6)) ** 2) * 0.35
    star = np.exp(-(x * x + y * y) / 0.004) * 1.0               # the hot specular point
    halo = np.exp(-(x * x + y * y) / 0.05) * 0.18
    i = core + streak + star + halo
    r = np.sqrt(x * x + y * y)
    i *= np.clip((1 - r) * 4, 0, 1)                             # zero at the edge: no square
    i = np.clip(i / i.max(), 0, 1)
    return np.stack([i, i, i, i], -1)


def atlas(frames, grid):
    n = frames[0].shape[0]
    out = np.zeros((n * grid, n * grid, 4), np.float32)
    for k, f in enumerate(frames):
        r, c = divmod(k, grid)
        out[r * n:(r + 1) * n, c * n:(c + 1) * n] = f
    return out


haze = atlas([wisp(512, 100 + k) for k in range(4)], 2)
Image.fromarray((np.clip(haze, 0, 1) * 255).astype(np.uint8), "RGBA").save(os.path.join(OUT, "chaff_haze.png"))
gl = atlas([glint(128, 200 + k) for k in range(4)], 2)
Image.fromarray((np.clip(gl, 0, 1) * 255).astype(np.uint8), "RGBA").save(os.path.join(OUT, "chaff_glint.png"))
print("chaff textures ok")
