"""Water sprite atlas for explosion columns, underwater eruptions and shell splashes (numpy).

Writes assets/effects/water_atlas.png: 4x4 frames of 256 px (1024 px).  Linear data, not colour:
  R, G = normal xy of the water mass (0.5 = flat), B = thickness (1 = dense core), A = coverage.
Rows (frame groups, picked by Fx.Spec.WaterFrames):
  0  jets    (frames 0-3)   2-4 thin tapering fingers of uneven height on a shared root; streaked along
                            the long axis, torn edges, droplets shed at the tips.  Long axis = card +Y
                            (UV v = 0 is the leading tip), so a velocity-aligned sprite points its tip
                            the way it flies.
  1  body    (frames 4-7)   wide column chunk: dense streaked core, ragged spiky top, frayed sides.
  2  drops   (frames 8-11)  clusters of separate droplets, slightly elongated along +Y, no core.
  3  mist    (frames 12-15) grainy spray mist: low-frequency mass times fine droplet grain, peak ~0.6,
                            never a smooth airbrushed puff.
The draw shader (weapons/fx/fx_water.gdshader) erodes coverage with age: the threshold rises over a
particle's life, so water breaks into strings and droplets as it falls instead of fading like smoke.
Coverage therefore stores a ramp, not just a mask: the core holds high values, edges low ones.
Usage: python3 tools/fx/watergen.py [outdir]
"""
import os
import sys

import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter, zoom

OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), "../../assets/effects")
N = 256


def noise(rng, cy, cx, n=N, order=3):
    """Value noise with cy x cx cells: few cells in y and many in x give vertical streaks."""
    g = rng.random((cy + 3, cx + 3)).astype(np.float32)
    up = zoom(g, ((n * (cy + 3) / cy) / (cy + 3), (n * (cx + 3) / cx) / (cx + 3)), order=order)
    oy, ox = int(n / cy), int(n / cx)
    up = up[oy:oy + n, ox:ox + n]
    if up.shape != (n, n):
        up = np.pad(up, ((0, n - up.shape[0]), (0, n - up.shape[1])), mode="edge")
    lo, hi = np.percentile(up, 1), np.percentile(up, 99)
    return np.clip((up - lo) / (hi - lo + 1e-6), 0, 1)


def fbm(rng, cy, cx, octaves=4, gain=0.55):
    acc, amp, tot = np.zeros((N, N), np.float32), 1.0, 0.0
    for _ in range(octaves):
        acc += amp * noise(rng, cy, cx)
        tot += amp
        amp *= gain
        cy, cx = cy * 2, cx * 2
    return acc / tot


def droplets(rng, count, region, rmin=0.6, rmax=2.2, elong=1.6):
    """Soft elongated dots placed where region (0..1) is high."""
    yy, xx = np.mgrid[0:N, 0:N].astype(np.float32)
    out = np.zeros((N, N), np.float32)
    flat = region.ravel() / max(region.sum(), 1e-6)
    idx = rng.choice(N * N, size=count, p=flat)
    for i in idx:
        cy, cx = divmod(int(i), N)
        r = rmin + (rmax - rmin) * rng.random() ** 2
        d = ((xx - cx) / r) ** 2 + ((yy - cy) / (r * elong)) ** 2
        out = np.maximum(out, np.clip(1.4 - d, 0, 1) * (0.6 + 0.4 * rng.random()))
    return out


def edge_fade(a, m=6):
    w = np.ones(N, np.float32)
    w[:m] = np.linspace(0, 1, m)
    w[-m:] = np.linspace(1, 0, m)
    return a * w[None, :] * w[:, None]


def to_rgba(thick, cov):
    """Normal from a thickness field treated as a rounded mass (bulges toward the camera where thick)."""
    h = gaussian_filter(thick, 2.0) * 18.0
    gy, gx = np.gradient(h)
    nx, ny = -gx, -gy
    nz = np.ones_like(h)
    ln = np.sqrt(nx * nx + ny * ny + nz * nz)
    r = nx / ln * 0.5 + 0.5
    g = ny / ln * 0.5 + 0.5
    return np.dstack([r, g, np.clip(thick, 0, 1), np.clip(edge_fade(cov), 0, 1)])


def jet(rng):
    v, u = np.mgrid[0:N, 0:N].astype(np.float32) / (N - 1)   # v = 0 at the tip end (top)
    streak = fbm(rng, 3, 40, 3)          # long streaks along v
    tear = fbm(rng, 10, 10, 4)
    k = rng.integers(2, 5)
    cov = np.zeros((N, N), np.float32)
    thick = np.zeros((N, N), np.float32)
    xs = np.sort(0.5 + (rng.random(k) - 0.5) * 0.42)
    for j, x0 in enumerate(xs):
        top = 0.04 + 0.45 * rng.random() ** 1.5 if j else 0.04 + 0.12 * rng.random()   # uneven heights
        lean = (x0 - 0.5) * 0.35                       # fan outward toward the tip
        cx = x0 + lean * (1 - v)
        t = np.clip((v - top) / (1 - top), 0, 1)       # 0 at this finger's tip, 1 at the root
        w = (0.025 + 0.11 * t ** 0.7) * (0.8 + 0.4 * rng.random())
        d = np.abs(u - cx - (tear - 0.5) * 0.06 * (1 - t)) / np.maximum(w, 1e-3)
        f = np.clip(1 - d, 0, 1) ** 0.8 * (v > top)
        f *= np.clip((v - top) * 14, 0, 1)             # sharp tip
        cov = np.maximum(cov, f)
        thick = np.maximum(thick, f * (0.5 + 0.5 * t))
    cov *= 0.55 + 0.6 * streak                         # streaky density along the jet
    cov *= 1 - np.clip((v - 0.62) / 0.36, 0, 1) ** 1.5   # root thins out into the column below
    # torn edges: a coverage ramp, so the shader's rising erosion threshold eats edges first
    cov = np.clip(cov * (0.75 + 0.5 * tear), 0, 1)
    tips = np.clip(1 - np.abs(v - 0.22) / 0.16, 0, 1) * np.clip(1 - np.abs(u - 0.5) / 0.4, 0, 1)
    dr = droplets(rng, 70, tips + 0.05 * (cov > 0.1), 0.6, 1.8, 2.2)
    cov = np.maximum(cov, dr * 0.85)
    return to_rgba(thick * (0.6 + 0.4 * streak), cov)


def body(rng):
    v, u = np.mgrid[0:N, 0:N].astype(np.float32) / (N - 1)
    streak = fbm(rng, 2, 28, 4)
    fine = fbm(rng, 4, 70, 2)
    tear = fbm(rng, 8, 8, 4)
    # spiky crown: top edge height varies along x with a few sharp peaks
    crown = 0.08 + 0.3 * fbm(rng, 1, 7, 3)[0]
    top = crown[None, :] - 0.06 * (streak - 0.5)
    half = 0.32 + 0.1 * (tear - 0.5)
    side = np.clip(1 - np.abs(u - 0.5) / half, 0, 1) ** 0.6
    above = np.clip((v - top) * 9, 0, 1)
    bottom = 1 - np.clip((v - 0.55) / 0.42, 0, 1) ** 1.3
    core = side * above * bottom
    cov = core * (0.45 + 0.45 * streak + 0.25 * fine)
    cov = np.clip(cov * (0.8 + 0.4 * tear), 0, 1)
    rim = np.clip(1 - np.abs(v - top - 0.03) / 0.08, 0, 1) * (side > 0.05)
    dr = droplets(rng, 90, rim + 0.02, 0.6, 1.8, 2.0)
    cov = np.maximum(cov, dr * 0.8)
    return to_rgba(core * (0.5 + 0.5 * streak), cov)


def drops(rng):
    v, u = np.mgrid[0:N, 0:N].astype(np.float32) / (N - 1)
    r = np.sqrt((u - 0.5) ** 2 * 1.3 + (v - 0.5) ** 2 * 0.8)
    region = np.clip(1 - r / 0.48, 0, 1) ** 1.5
    dr = droplets(rng, 160, region, 0.8, 2.4, 3.0)
    cov = dr * (0.7 + 0.3 * region)
    return to_rgba(dr * 0.6, cov)


def mist(rng):
    v, u = np.mgrid[0:N, 0:N].astype(np.float32) / (N - 1)
    mass = fbm(rng, 4, 4, 5)
    grain = fbm(rng, 48, 48, 2)
    r = np.sqrt((u - 0.5) ** 2 + (v - 0.5) ** 2) * 2
    fall = np.clip(1 - r, 0, 1) ** 1.2
    cov = 0.65 * fall * np.clip(mass * 1.6 - 0.35, 0, 1) * (0.55 + 0.45 * grain)
    return to_rgba(cov * 0.6, cov)


def main():
    rng = np.random.default_rng(1207)
    atlas = np.zeros((N * 4, N * 4, 4), np.float32)
    makers = [jet, body, drops, mist]
    for row, mk in enumerate(makers):
        for col in range(4):
            atlas[row * N:(row + 1) * N, col * N:(col + 1) * N] = mk(rng)
    img = Image.fromarray((np.clip(atlas, 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA")
    os.makedirs(OUT, exist_ok=True)
    p = os.path.join(OUT, "water_atlas.png")
    img.save(p, optimize=True)
    print("wrote", p, img.size)


if __name__ == "__main__":
    main()
