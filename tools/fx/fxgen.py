"""Effect texture generator for missiles, explosions and smoke (numpy, no Blender needed).

Writes into assets/effects/:
  smoke_atlas.png   4x4 frames of 512 px cauliflower smoke puffs.  RG = normal xy (0.5 = flat), B = cavity
                    shade (1 = open, lower = crease between lobes), A = density.  Linear data, not colour.
  fire_flipbook.png 8x8 frames of 256 px, an explosion growing from a white-hot ball into lobed black smoke.
                    R = temperature (1 = white hot), G/B = normal xy, A = density.  Linear data.
  soot_ring.png     512 px soot ring with radial streaks for a fired cell mouth (albedo + alpha, sRGB).
  soot_fan.png      512 px backblast soot fan, long axis = +V (albedo + alpha, sRGB).
  hit_scorch.png    1024 px burn mark around a missile entry hole: torn dark hole, heat-tinted rim,
                    soot halo with blast streaks (albedo + alpha, sRGB).
Usage: python3 tools/fx/fxgen.py [outdir]
"""
import os
import sys

import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter, zoom

OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), "../../assets/effects")
os.makedirs(OUT, exist_ok=True)


def fbm(n, rng, octaves=6, base=4, gain=0.55):
    """Smooth value-noise fbm on an n x n grid, roughly 0..1."""
    acc = np.zeros((n, n), np.float32)
    amp, tot = 1.0, 0.0
    cells = base
    for _ in range(octaves):
        g = rng.random((cells + 3, cells + 3)).astype(np.float32)
        up = zoom(g, (n + 2 * n / cells) / (cells + 3), order=3)
        off = int(n / cells)
        up = up[off:off + n, off:off + n]
        if up.shape != (n, n):
            up = np.pad(up, ((0, n - up.shape[0]), (0, n - up.shape[1])), mode="edge")
        acc += amp * up
        tot += amp
        amp *= gain
        cells *= 2
    acc /= tot
    lo, hi = np.percentile(acc, 1), np.percentile(acc, 99)
    return np.clip((acc - lo) / (hi - lo + 1e-6), 0, 1)


def lobes_height(n, lobes):
    """Union of spheres seen from the front: height of the nearest surface (pixels), 0 where empty."""
    yy, xx = np.mgrid[0:n, 0:n].astype(np.float32)
    h = np.zeros((n, n), np.float32)
    for (cx, cy, r, z0) in lobes:
        d2 = (xx - cx) ** 2 + (yy - cy) ** 2
        s = np.sqrt(np.maximum(r * r - d2, 0.0))
        h = np.maximum(h, np.where(s > 0, z0 + s, 0.0))
    return h


def shade_maps(h, n, rng, bump=0.03, soft=0.07, wisp=0.35):
    """From a lobe height field: displaced height, normal xy, cavity shade and alpha."""
    noise = fbm(n, rng, 6, 6)
    fine = fbm(n, rng, 4, 24)
    inside = (h > 0).astype(np.float32)
    mid = fbm(n, rng, 4, 12)
    hn = h + (noise - 0.5) * bump * n * inside + (mid - 0.5) * bump * 0.7 * n * inside + (fine - 0.5) * bump * 0.25 * n * inside
    hs = gaussian_filter(hn, 1.2)
    gy, gx = np.gradient(hs)
    nz = np.ones_like(hs)
    nrm = np.stack([-gx, gy, nz], -1)          # +y up in texture space (rows go down)
    nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True)
    # Outside the lobes: a soft outward normal from the blurred silhouette, so wisps shade like the rim.
    hb = gaussian_filter(h, n * 0.04)
    by, bx = np.gradient(hb)
    on = np.stack([-bx, by, np.full_like(hb, 0.02 * hb.max() / n + 1e-3)], -1)
    on /= np.linalg.norm(on, axis=-1, keepdims=True) + 1e-9
    w = np.clip(h / (0.02 * n), 0, 1)[..., None]
    nrm = nrm * w + on * (1 - w)
    nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True)
    # Cavity: creases between lobes sit below the blurred surface.
    cav = np.clip((gaussian_filter(hn, n * 0.035) - hn) / (0.05 * n), 0, 1)
    ao = 1.0 - 0.75 * cav
    # Density: solid inside, eroded ragged edge, faint wisps outside.
    edge = np.clip(h / (soft * n) + (noise - 0.5) * 0.9 + (fine - 0.5) * 0.5, 0, 1)
    halo = gaussian_filter(inside, n * 0.03) * np.clip(fbm(n, rng, 5, 10) * 1.6 - 0.55, 0, 1) * wisp
    a = np.maximum(edge * inside, halo)
    a = np.maximum(a, gaussian_filter(a, 1.0) * 0.9)
    yy, xx = np.mgrid[0:n, 0:n].astype(np.float32)
    rr = np.sqrt((xx - n / 2) ** 2 + (yy - n / 2) ** 2) / (n / 2)
    a *= np.clip((1.0 - rr) / 0.12, 0, 1)        # never touch the frame border
    return hn, nrm, ao, np.clip(a, 0, 1), cav


def cluster(n, rng, big=5, rim=14, small=22, spread=0.22, flat=1.0):
    """Cauliflower: big lobes, then children budding out of each lobe's surface (three generations),
    so the outline and face have bumps on bumps like real billowing smoke instead of balls on a ball."""
    c = n / 2
    L = []
    for _ in range(big + 3):
        a, d = rng.random() * 6.283, rng.random() ** 0.6 * spread * n
        L.append((c + np.cos(a) * d, c + np.sin(a) * d * flat, n * (0.08 + 0.06 * rng.random()), n * 0.02 * rng.random()))
    gen = list(L)
    for count, scale in ((max(3, rim // big + 2), 0.55), (max(3, small // big), 0.5)):
        nxt = []
        for (px, py, pr, pz) in gen:
            for _ in range(count):
                a = rng.random() * 6.283
                d = pr * (0.55 + 0.45 * rng.random())
                r = pr * scale * (0.6 + 0.6 * rng.random())
                cx, cy = px + np.cos(a) * d, py + np.sin(a) * d * flat
                if (cx - c) ** 2 + (cy - c) ** 2 > (0.42 * n - r) ** 2:
                    continue
                surf = np.sqrt(max(pr * pr - d * d, 0.0))
                nxt.append((cx, cy, r, pz + surf - r * (0.55 + 0.35 * rng.random())))
        L += nxt
        gen = nxt
    return L


def save_rgba(arr, name, srgb=False):
    img = Image.fromarray((np.clip(arr, 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA")
    p = os.path.join(OUT, name)
    img.save(p, optimize=True)
    print("wrote", p, img.size)


# ---------------------------------------------------------------- smoke puffs (4 x 4)
def smoke_atlas():
    n, g = 512, 4
    out = np.zeros((n * g, n * g, 4), np.float32)
    for k in range(g * g):
        rng = np.random.default_rng(1000 + k)
        kind = k % 4
        if kind == 0:     # dense cauliflower
            L = cluster(n, rng, big=6, rim=16, small=26, spread=0.2)
        elif kind == 1:   # tall rolling stack
            L = cluster(n, rng, big=5, rim=12, small=18, spread=0.18, flat=1.35)
        elif kind == 2:   # loose broken puff
            L = cluster(n, rng, big=3, rim=10, small=30, spread=0.24)
        else:             # soft round billow
            L = cluster(n, rng, big=4, rim=18, small=12, spread=0.17)
        h = lobes_height(n, L)
        _, nrm, ao, a, _ = shade_maps(h, n, rng, wisp=0.45 if kind == 2 else 0.3, soft=0.09 if kind == 3 else 0.06)
        if kind == 2:
            a *= 0.85
        fy, fx = divmod(k, g)
        o = out[fy * n:(fy + 1) * n, fx * n:(fx + 1) * n]
        o[..., 0] = nrm[..., 0] * 0.5 + 0.5
        o[..., 1] = nrm[..., 1] * 0.5 + 0.5
        o[..., 2] = ao
        o[..., 3] = a
    save_rgba(out, "smoke_atlas.png")


# ---------------------------------------------------------------- explosion flipbook (8 x 8)
def fire_flipbook():
    n, g = 256, 8
    frames = g * g
    rng = np.random.default_rng(77)
    # One fixed set of lobes that expands, rises and rolls over the 64 frames.
    lobes = []
    for i in range(34):
        a = rng.random() * 6.283
        d = rng.random() ** 0.6
        lobes.append((np.cos(a) * d, np.sin(a) * d, 0.16 + 0.14 * rng.random() * (1.2 - d), rng.random()))
    out = np.zeros((n * g, n * g, 4), np.float32)
    crack = fbm(n, np.random.default_rng(5), 5, 8)
    sootn = fbm(n, np.random.default_rng(6), 4, 6)
    for k in range(frames):
        t = k / (frames - 1)
        frng = np.random.default_rng(300 + k // 3)   # fine noise changes slowly, not per frame
        expand = 0.25 + 0.75 * (1 - np.exp(-t * 9.0)) + 0.12 * t
        rise = 0.10 * t * t
        L = []
        for (lx, ly, lr, ph) in lobes:
            r = lr * (0.55 + 0.45 * (1 - np.exp(-t * 7))) * (1 + 0.25 * t)
            cx = 0.5 + lx * 0.27 * expand
            cy = 0.53 + ly * 0.25 * expand - rise * (1.2 - ly)    # upper lobes rise faster: mushrooming
            L.append((cx * n, cy * n, r * 0.5 * n * (0.6 + 0.4 * expand), 0.02 * n * ph))
        h = lobes_height(n, L)
        _, nrm, ao, a, cav = shade_maps(h, n, frng, bump=0.035, soft=0.05 + 0.08 * t, wisp=0.15 + 0.3 * t)
        hnorm = h / (h.max() + 1e-6)
        # Temperature: white-hot ball early; then hot only deep inside (cavities, thick centre) as soot wins.
        base = np.clip(1.15 - 1.55 * t ** 0.55, 0, 1)
        temp = base * (0.45 + 0.55 * hnorm) + base * 0.5 * cav
        temp += (crack - 0.5) * 0.9 * base
        soot = np.clip((sootn - 0.62 + 0.9 * t) * 3.0, 0, 1) * (1 - cav)   # soot skin spreading over the lobes
        temp *= 1 - soot * np.clip(t * 4, 0, 1)
        late = np.clip((t - 0.25) / 0.5, 0, 1)
        temp = np.where(crack * cav > 0.18 + 0.2 * late, np.maximum(temp, 0.55 * (1 - late) + 0.2), temp)
        temp = np.clip(temp * (a > 0.02), 0, 1)
        alpha = a * (1.0 if t < 0.75 else 1.0 - (t - 0.75) / 0.25 * 0.85)
        fy, fx = divmod(k, g)
        o = out[fy * n:(fy + 1) * n, fx * n:(fx + 1) * n]
        o[..., 0] = temp
        o[..., 1] = nrm[..., 0] * 0.5 + 0.5
        o[..., 2] = nrm[..., 1] * 0.5 + 0.5
        o[..., 3] = alpha
    save_rgba(out, "fire_flipbook.png")


# ---------------------------------------------------------------- decals
def polar(n):
    yy, xx = np.mgrid[0:n, 0:n].astype(np.float32)
    x, y = (xx - n / 2) / (n / 2), (yy - n / 2) / (n / 2)
    return x, y, np.sqrt(x * x + y * y), np.arctan2(y, x)


def soot_ring():
    n = 512
    rng = np.random.default_rng(11)
    x, y, r, th = polar(n)
    noise = fbm(n, rng, 6, 8)
    streak = fbm(n, rng, 3, 4)
    # radial streaks: noise sampled by angle only
    ang = ((th + np.pi) / (2 * np.pi) * 96).astype(int) % 96
    rays = rng.random(96)[ang]
    rays = gaussian_filter(rays, 2)
    ring = np.exp(-((r - 0.42) / 0.16) ** 2)
    a = ring * (0.55 + 0.45 * noise) + np.clip(rays - 0.55, 0, 1) * 1.6 * np.clip(1 - (r - 0.4) / 0.55, 0, 1) * (r > 0.35)
    a *= np.clip((1 - r) / 0.15, 0, 1) * (0.7 + 0.3 * streak)
    col = np.stack([0.06 + 0.05 * noise, 0.05 + 0.04 * noise, 0.045 + 0.03 * noise], -1)
    save_rgba(np.dstack([col, np.clip(a, 0, 1) * 0.85]), "soot_ring.png")


def soot_fan():
    n = 512
    rng = np.random.default_rng(12)
    yy, xx = np.mgrid[0:n, 0:n].astype(np.float32)
    u, v = (xx - n / 2) / (n / 2), yy / n          # v 0 at the source edge, 1 far end
    width = 0.15 + 0.75 * v
    noise = fbm(n, rng, 6, 6)
    ang = np.clip(u / width, -1.5, 1.5)
    rays = gaussian_filter(rng.random(64)[((ang + 1.5) / 3 * 63).astype(int)], 1.5)
    a = np.exp(-(u / width) ** 2 * 2.2) * np.clip(1.15 - v, 0, 1) ** 1.3
    a *= 0.5 + 0.5 * noise
    a += np.clip(rays - 0.5, 0, 1) * np.exp(-(u / width) ** 2) * (1 - v) * 0.8
    a *= np.clip(v / 0.04, 0, 1) * np.clip((1 - np.abs(u)) / 0.1, 0, 1)
    col = np.stack([0.07 + 0.06 * noise, 0.06 + 0.045 * noise, 0.05 + 0.035 * noise], -1)
    save_rgba(np.dstack([col, np.clip(a, 0, 1) * 0.8]), "soot_fan.png")


def hit_scorch():
    n = 1024
    rng = np.random.default_rng(13)
    x, y, r, th = polar(n)
    noise = fbm(n, rng, 7, 6)
    jag = fbm(n, rng, 5, 24)
    ang = ((th + np.pi) / (2 * np.pi) * 140).astype(int) % 140
    rays = gaussian_filter(rng.random(140)[ang], 1.0)
    # Torn hole about 12% of the decal (1.2 m on a 10 m decal), ragged.
    hole_r = 0.11 + 0.05 * (jag - 0.5) + 0.03 * (rays - 0.5)
    hole = r < hole_r
    rim = np.clip(1 - (r - hole_r) / 0.06, 0, 1) * (~hole)
    soot = np.clip(1.15 - r * 1.25 + (noise - 0.5) * 0.7, 0, 1) ** 1.4
    soot = np.maximum(soot, np.clip(rays - 0.45, 0, 1) * 2.0 * np.clip(1 - r, 0, 1))
    soot *= np.clip((1 - r) / 0.2, 0, 1)
    # Colours: black hole interior, glowing-tinted torn rim (bare steel, heat oxide), sooty black-brown halo.
    col = np.zeros((n, n, 3), np.float32)
    sootc = np.stack([0.05 + 0.05 * noise, 0.043 + 0.04 * noise, 0.04 + 0.03 * noise], -1)
    rimc = np.stack([0.30 + 0.15 * jag, 0.22 + 0.08 * jag, 0.16 + 0.05 * jag], -1)
    col[:] = sootc
    col = col * (1 - rim[..., None] * 0.8) + rimc * rim[..., None] * 0.8
    col[hole] = 0.012
    a = np.where(hole, 1.0, np.maximum(soot * 0.92, rim))
    save_rgba(np.dstack([col, np.clip(a, 0, 1)]), "hit_scorch.png")


if __name__ == "__main__":
    which = sys.argv[2:] or ["smoke", "fire", "decals"]
    if "smoke" in which:
        smoke_atlas()
    if "fire" in which:
        fire_flipbook()
    if "decals" in which:
        soot_ring()
        soot_fan()
        hit_scorch()
