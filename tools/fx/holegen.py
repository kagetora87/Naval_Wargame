"""Textures for impact holes (weapons/damage): tileable, numpy only (+ Pillow).

  char_albedo.png / char_normal.png / char_orm.png   burnt compartment: soot-black buckled plate with ash-grey
      deposits, burnt primer showing through, weld seams; ORM = ao, roughness, metal, glow mask (alpha)
  blister_normal.png   blistered, peeled paint (zone B) normals
  scorch_grain.png     R = soot grain, G = blister mask
  crumple_normal.png   crumpled torn plate (lip petals)

Spec: docs/specs/impact_hole_design_spec.md. Usage: python3 tools/fx/holegen.py  (~10 s)
"""
import os
import numpy as np
from PIL import Image

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "../.."))
OUT = os.path.join(ROOT, "assets/effects/holes")
os.makedirs(OUT, exist_ok=True)


def pnoise(n, seed, beta=2.0, lo=2):
    """Periodic (tileable) fractal noise from a power-law spectrum, 0..1."""
    r = np.random.default_rng(seed)
    fx = np.fft.fftfreq(n)[None, :]
    fy = np.fft.fftfreq(n)[:, None]
    f = np.sqrt(fx * fx + fy * fy) * n
    amp = np.where(f >= lo, 1.0 / np.maximum(f, 1e-6) ** (beta / 2 + 0.5), 0.0)
    ph = r.random((n, n)) * 2 * np.pi
    z = np.real(np.fft.ifft2(amp * np.exp(1j * ph)))
    return (z - z.min()) / (np.ptp(z) + 1e-9)


def cells(n, seed, count):
    """Periodic Worley distance (blisters, ash flakes), 0..1."""
    r = np.random.default_rng(seed)
    pts = r.random((count, 2)) * n
    yy, xx = np.mgrid[0:n, 0:n].astype(np.float32)
    d = np.full((n, n), 1e9, np.float32)
    for px, py in pts:
        dx = np.abs(xx - px); dx = np.minimum(dx, n - dx)
        dy = np.abs(yy - py); dy = np.minimum(dy, n - dy)
        d = np.minimum(d, np.sqrt(dx * dx + dy * dy))
    return d / d.max()


def normal_map(h, strength):
    gx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5
    gy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 0.5
    nrm = np.dstack([-gx * strength, gy * strength, np.ones_like(h)])
    nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True)
    return nrm * 0.5 + 0.5


def save(a, name, mode="RGB"):
    Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8), mode).save(os.path.join(OUT, name), optimize=True)


def srgb(c):
    return np.array(c, np.float32) / 255.0


# ---------------------------------------------------------------- burnt compartment (1024)
N = 1024
buckle = pnoise(N, 1, beta=3.2, lo=2)                      # large dishing of the plate between frames
dent = pnoise(N, 2, beta=2.4, lo=6)
fine = pnoise(N, 3, beta=1.6, lo=24)
flakes = cells(N, 4, 900)
ash = np.clip((pnoise(N, 5, beta=2.0, lo=4) - 0.55) * 4.0, 0, 1)
primer = np.clip((pnoise(N, 6, beta=2.2, lo=5) - 0.62) * 5.0, 0, 1)
# plate seams (weld lines) on a 4 x 4 grid per tile, slightly wavy
yy, xx = np.mgrid[0:N, 0:N] / N
wav = (pnoise(N, 7, 2.5, 3) - 0.5) * 0.01
seam = np.exp(-(((xx * 4 + wav * 40) % 1.0) - 0.5) ** 2 / 0.00012) * 0.0
seam = np.maximum(np.exp(-((((yy + wav) * 4) % 1.0) - 0.02) ** 2 / 0.00008), np.exp(-((((xx + wav) * 2) % 1.0) - 0.02) ** 2 / 0.00008))
h = buckle * 1.0 + dent * 0.35 + fine * 0.06 - seam * 0.08 + (1 - flakes) ** 8 * 0.04
soot = srgb([20, 18, 16])
soot2 = srgb([45, 38, 32])
ashc = srgb([110, 105, 100])
primc = srgb([92, 52, 34])
base = soot[None, None] * (1 - dent[..., None]) + soot2[None, None] * dent[..., None]
base = base * (0.75 + 0.5 * fine[..., None])
base = base * (1 - primer[..., None] * 0.6) + primc[None, None] * primer[..., None] * 0.6 * (0.6 + 0.4 * fine[..., None])
base = base * (1 - ash[..., None] * 0.7) + ashc[None, None] * ash[..., None] * 0.7 * (0.8 + 0.4 * flakes[..., None])
save(base, "char_albedo.png")
save(normal_map(h, 14.0), "char_normal.png")
ao = np.clip(0.55 + 0.5 * (h - 0.5) * 1.4 + 0.3 * (1 - seam), 0, 1)
rough = np.clip(0.88 + 0.08 * fine - 0.25 * primer * 0.3, 0, 1)
metal = np.clip(0.15 * (1 - ash) * fine, 0, 1)
glowm = np.clip((pnoise(N, 8, beta=2.6, lo=3) - 0.6) * 3.5, 0, 1) * (0.5 + 0.5 * flakes)
save(np.dstack([ao, rough, metal, glowm]), "char_orm.png", "RGBA")

# ---------------------------------------------------------------- scorch detail (512)
M = 512
bl = cells(M, 11, 260)
blist = np.clip(1 - bl * 7.0, 0, 1) ** 1.5                  # round raised blisters 2-8 cm
peel = np.clip((pnoise(M, 12, 2.0, 6) - 0.6) * 6, 0, 1)
bh = blist * 0.9 + pnoise(M, 13, 1.8, 16) * 0.15 - peel * 0.3
save(normal_map(bh, 10.0), "blister_normal.png")
grain = pnoise(M, 14, 1.4, 20) * 0.6 + pnoise(M, 15, 2.2, 4) * 0.4
save(np.dstack([grain, np.clip(blist + peel * 0.5, 0, 1), np.zeros_like(grain)]), "scorch_grain.png")

# ---------------------------------------------------------------- crumpled torn plate (512)
cr = pnoise(M, 21, 3.0, 2) * 0.8 + np.abs(pnoise(M, 22, 2.0, 5) - 0.5) * 0.6 + pnoise(M, 23, 1.5, 30) * 0.05
save(normal_map(cr, 9.0), "crumple_normal.png")
print("holegen: wrote", sorted(os.listdir(OUT)))

# ---------------------------------------------------------------- upward soot streak (decal), 256 x 512
# v = 0 at the hole (bottom of the image is the far end after the decal maps +V to +Z), tapering plume of soot
# (zone A core), burnt brown fringe (zone B) and a yellowed edge (zone C), fraying into fingers toward the far end.
W, H = 256, 512
yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
v = yy / (H - 1)                     # 0 near the hole -> 1 far end
u = (xx / (W - 1)) * 2 - 1           # -1..1 across
nz = pnoise(512, 31, 2.2, 3)[:H, :W]
nz2 = pnoise(512, 32, 1.6, 10)[:H, :W]
width = 0.55 + 0.4 * v               # widening
fing = 0.6 + 0.4 * np.sin(u * 9.0 + nz * 6.0)
edge = np.abs(u) / width * (1 + (nz - 0.5) * 0.6)
core = np.clip(1 - edge, 0, 1) ** 0.8 * (1 - v) ** 0.7
core = core * np.where(v > 0.35, fing ** ((v - 0.35) * 3), 1.0)
heat = np.clip(core * (0.9 + 0.3 * (nz2 - 0.5)), 0, 1)
soot = srgb([18, 16, 15]); brown = srgb([92, 62, 40]); yel = srgb([150, 142, 118])
hc = heat[..., None]                 # smooth soot -> brown -> yellowed blend (hard bands read as camouflage)
t1 = np.clip((hc - 0.12) / 0.2, 0, 1); t2 = np.clip((hc - 0.3) / 0.25, 0, 1)
col = yel * (1 - t1) + brown * t1
col = col * (1 - t2) + soot * t2
a = np.clip(heat * 1.8, 0, 0.95) ** 1.2 * np.clip(v * 20, 0, 1) ** 0.3
a = a * np.clip((1 - v) * 6, 0, 1)
save(np.dstack([col, a]), "soot_streak.png", "RGBA")
print("holegen: soot_streak.png")
