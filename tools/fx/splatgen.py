"""Stylised paint-like red splat decals (docs/specs/crew_mg_design_spec.md section 4): 2 wall variants with drips,
2 deck variants with radial streaks. 512 x 512 RGBA, dark red, slightly darker rim, nothing inside the shape.
Run: python3 tools/fx/splatgen.py -> assets/crew/textures/splat_{wall,deck}_{1,2}.png"""
import os, numpy as np
from PIL import Image
OUT = os.path.join(os.path.dirname(__file__), "../../assets/crew/textures")
N = 512
Y, X = np.mgrid[0:N, 0:N].astype(np.float32)

def smooth_noise(n, seed):
    r = np.random.default_rng(seed); k = r.normal(size=n)
    f = np.fft.rfft(k); f[n // 10:] = 0; return np.fft.irfft(f, n)

def splat(seed, wall):
    r = np.random.default_rng(seed)
    cx, cy = N / 2, N * (0.36 if wall else 0.5)
    dx, dy = X - cx, Y - cy
    ang = np.arctan2(dy, dx); rad = np.hypot(dx, dy)
    # blot radius per angle: base + 5-8 pointed lobes + low-frequency wobble
    nl = r.integers(5, 9); R = np.full(720, 0.0)
    a = np.linspace(-np.pi, np.pi, 720, endpoint=False)
    R += 95 + 18 * smooth_noise(720, seed)
    for _ in range(nl):
        c = r.uniform(-np.pi, np.pi); w = r.uniform(0.08, 0.18); L = r.uniform(30, 90 if wall else 130)
        d = np.angle(np.exp(1j * (a - c)))
        R += L * np.exp(-(d / w) ** 2) ** 1.5
    idx = ((ang + np.pi) / (2 * np.pi) * 720).astype(int) % 720
    m = (rad < R[idx]).astype(np.float32)
    # satellite dots
    for _ in range(r.integers(6, 12)):
        c = r.uniform(-np.pi, np.pi); dist = r.uniform(120, 220 if not wall else 180); s = r.uniform(4, 12)
        px, py = cx + np.cos(c) * dist, cy + np.sin(c) * dist
        m = np.maximum(m, ((X - px) ** 2 + (Y - py) ** 2 < s * s).astype(np.float32))
    if wall:
        # 3-6 drips running down from the lower edge of the blot, rounded ends
        for _ in range(r.integers(3, 7)):
            x0 = cx + r.uniform(-70, 70); L = r.uniform(60, 190); w = r.uniform(5, 9)
            col = np.where(m[:, int(x0)] > 0)[0]
            if len(col) == 0: continue
            y0 = col.max() - 4
            body = (np.abs(X - x0) < w * (1 - 0.3 * np.clip((Y - y0) / L, 0, 1))) & (Y > y0) & (Y < y0 + L)
            end = (X - x0) ** 2 + (Y - y0 - L) ** 2 < (w * 1.1) ** 2
            m = np.maximum(m, (body | end).astype(np.float32))
    # soften the edge by one pixel, darker rim
    from PIL import ImageFilter
    im = Image.fromarray((m * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(1.2))
    a = np.asarray(im).astype(np.float32) / 255
    inner = np.asarray(Image.fromarray((m * 255).astype(np.uint8)).filter(ImageFilter.MinFilter(9))).astype(np.float32) / 255
    rim = np.clip(a - inner, 0, 1)
    col = np.array([120, 14, 14], np.float32) / 255
    rgb = col[None, None, :] * (1 - 0.35 * rim[..., None])
    rgba = np.dstack([rgb, a * 0.92])
    Image.fromarray(np.clip(rgba * 255 + 0.5, 0, 255).astype(np.uint8), "RGBA").save(os.path.join(OUT, f"splat_{'wall' if wall else 'deck'}_{seed % 10}.png"))

for s in (1, 2): splat(s, True)
for s in (11, 12): splat(s, False)
print("splats ->", os.path.abspath(OUT))
