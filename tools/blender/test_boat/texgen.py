# Test boat generated textures (shared ship kit texlib): orange gelcoat, orange non-skid, black ribbed rubbing band,
# white outboard cowling and grey leg, black marine vinyl, dash panel, "800" numerals, generic badge and cowl graphic.
#   blender -b --factory-startup --python texgen.py -- <outdir>
import os, sys, math
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
import numpy as np
from shipkit import texlib as T
from shipkit.texlib import fbm, blur, normal_from_height, line_mask, save, srgb, orm, text_mask, stamp

T.setup()
rng = np.random.default_rng(11)
T.paint_set("paintfit", (138, 144, 148), N=512, tile=2.4, seams=False)      # base for the plain tints
T.small_sets()                                                               # glass

ORANGE = (230, 122, 28)                # safety orange gelcoat (sRGB); tb1 critic + ref photos: hue ~27 deg, more yellow than (226, 98, 22)

# ------------------------------------------------------------------ gelcoat (tile 2.4 m): gloss, mould waviness, scuffs
N = 1024; ppu = N / 2.4
blot = fbm((N, N), (3, 3), 5)
wave = fbm((N, N), (5, 5), 4)
alb = np.ones((N, N, 3)) * srgb(ORANGE) * (1 + (blot - 0.5) * 0.07)[..., None]
fade = np.clip(fbm((N, N), (2, 2), 4) - 0.45, 0, 1) * 0.6                   # chalky sun fade patches
alb = alb * (1 - fade[..., None] * 0.08) + fade[..., None] * 0.08 * srgb((240, 160, 110))
sc = np.clip(fbm((N, N), (8, 40), 4) - 0.66, 0, 1) * 3.0                    # long scuff streaks
sc *= blur(rng.random((N, N)) ** 8, 2, axis=1) * 30
sc = np.clip(sc, 0, 0.6)
alb *= (1 - sc[..., None] * 0.07)                                          # gelcoat stays clean: faint scuffs only
h = (wave - 0.5) * 0.25 + fbm((N, N), (96, 96), 2) * 0.04 - sc * 0.05
save("gel_albedo", alb); save("gel_normal", normal_from_height(h, 1.6), srgb=False)
save("gel_orm", orm(np.clip(0.28 + (blot - 0.5) * 0.08 + fade * 0.15 + sc * 0.3, 0, 1)), srgb=False)
# painted tube frames: same orange, satin, chipped to grey metal in spots
chip = np.clip(fbm((N, N), (48, 48), 3) - 0.74, 0, 1) * 6
chip = np.clip(chip, 0, 1)
fa = np.ones((N, N, 3)) * srgb((224, 116, 28)) * (1 + (blot - 0.5) * 0.06)[..., None]
fa = fa * (1 - chip[..., None]) + chip[..., None] * srgb((120, 120, 118))
save("frame_albedo", fa); save("frame_orm", orm(0.40 + chip * 0.1, chip * 0.8), srgb=False)

# ------------------------------------------------------------------ non-skid (tile 1.2 m): raised diamonds, 8 mm pitch
N = 1024; ppu = N / 1.2
yy, xx = np.mgrid[0:N, 0:N] / ppu
p = 0.008
d = np.abs(((xx + yy) % p) / p - 0.5) + np.abs(((xx - yy) % p) / p - 0.5)
dia = np.clip((0.55 - d) * 6, 0, 1)
grit = fbm((N, N), (128, 128), 2)
wear = np.clip(fbm((N, N), (3, 3), 5) - 0.55, 0, 1) * 2.0
alb = np.ones((N, N, 3)) * srgb((176, 82, 20))   # tb2 K5: floor ~0.6x the tube value, redder * (1 - dia * 0.06 + (grit - 0.5) * 0.05)[..., None]
alb = alb * (1 - wear[..., None] * 0.2) + wear[..., None] * 0.2 * srgb((150, 100, 80))
save("nonskid_albedo", alb); save("nonskid_normal", normal_from_height(dia * 0.9 + grit * 0.2, 2.5), srgb=False)
save("nonskid_orm", orm(np.clip(0.72 - dia * 0.08 + wear * 0.1, 0, 1)), srgb=False)

# ------------------------------------------------------------------ rubbing band: v across the 0.2 m band (5 ribs), u along
N = 512
vv, uu = np.mgrid[0:N, 0:N] / N
rib = np.abs(np.sin(math.pi * 5 * vv)) ** 0.6
joint = line_mask(uu * 1.2, 2.0, 2.0, N / 1.2)
scr = np.clip(fbm((N, N), (4, 24), 4) - 0.62, 0, 1) * 2.5
alb = np.ones((N, N, 3)) * srgb((40, 40, 42)) * (0.85 + 0.15 * rib)[..., None]
alb = alb * (1 - scr[..., None] * 0.4) + scr[..., None] * 0.4 * srgb((95, 95, 92))
alb *= (1 - joint * 0.5)[..., None]
save("band_albedo", alb); save("band_normal", normal_from_height(rib * 1.2 - joint * 0.8, 2.0), srgb=False)
save("band_orm", orm(np.clip(0.78 + scr * 0.1, 0, 1)), srgb=False)

# ------------------------------------------------------------------ outboard cowling (gloss white) and leg (grey paint)
N = 512
blot = fbm((N, N), (4, 4), 4)
save("cowl_albedo", np.ones((N, N, 3)) * srgb((226, 226, 219)) * (1 + (blot - 0.5) * 0.04)[..., None])
save("cowl_normal", normal_from_height(fbm((N, N), (64, 64), 2) * 0.05, 1.0), srgb=False)
save("cowl_orm", orm(0.22 + (blot - 0.5) * 0.05), srgb=False)
sp = np.clip(fbm((N, N), (32, 32), 3) - 0.7, 0, 1) * 3
save("leg_albedo", np.ones((N, N, 3)) * srgb((160, 162, 162)) * (1 + (blot - 0.5) * 0.06 - sp * 0.2)[..., None])
save("leg_orm", orm(0.40 + sp * 0.2), srgb=False)
save("cowllow_albedo", np.ones((N, N, 3)) * srgb((58, 60, 63)) * (1 + (blot - 0.5) * 0.05)[..., None])   # graphite lower cowl (tb1 K7)
save("cowllow_orm", orm(0.35 + (blot - 0.5) * 0.05), srgb=False)

# ------------------------------------------------------------------ marine vinyl (black, stitched panels)
N = 512; ppu = N / 0.6
yy, xx = np.mgrid[0:N, 0:N] / ppu
stitch = np.maximum(line_mask(xx, 0.15, 1.5, ppu), line_mask(yy, 0.30, 1.5, ppu))
grain = fbm((N, N), (128, 128), 2)
pleat = np.sin(np.pi * ((xx % 0.15) / 0.15)) * 0.4
save("vinyl_albedo", np.ones((N, N, 3)) * srgb((30, 30, 32)) * (0.9 + 0.2 * grain - stitch * 0.2)[..., None])
save("vinyl_normal", normal_from_height(pleat + grain * 0.15 - stitch * 0.5, 2.0), srgb=False)
save("vinyl_orm", orm(0.55 + (grain - 0.5) * 0.1), srgb=False)

# ------------------------------------------------------------------ dash panel (0.72 x 0.24 m): gauges, screen, switches
H, W = 256, 768
yy, xx = np.mgrid[0:H, 0:W]
alb = np.ones((H, W, 3)) * srgb((44, 46, 48))
for cx in (110, 250):                                   # two round gauges with bezels and a needle
    r = np.hypot(xx - cx, yy - 128)
    alb[r < 52] = srgb((15, 15, 16))
    alb[(r > 48) & (r < 54)] = srgb((180, 182, 184))
    tick = (r > 36) & (r < 46) & (np.abs(np.sin(np.arctan2(yy - 128, xx - cx) * 6)) < 0.12)
    alb[tick] = srgb((230, 230, 225))
    nd = (np.abs((xx - cx) * 0.6 + (yy - 128) * 0.8) < 2.5) & (r < 40) & (xx > cx)
    alb[nd] = srgb((220, 60, 30))
scr = (xx > 340) & (xx < 600) & (yy > 50) & (yy < 206)
alb[scr] = srgb((20, 34, 52)) + (fbm((H, W), (6, 6), 3)[scr][..., None] - 0.5) * 0.1
alb[(xx > 336) & (xx < 604) & ((np.abs(yy - 48) < 3) | (np.abs(yy - 208) < 3))] = srgb((10, 10, 10))
for k in range(6):                                      # rocker switches
    x0 = 625 + (k % 3) * 44; y0 = 70 + (k // 3) * 80
    alb[(xx > x0) & (xx < x0 + 28) & (yy > y0) & (yy < y0 + 46)] = srgb((18, 18, 18))
    alb[(xx > x0 + 4) & (xx < x0 + 24) & (yy > y0 + 4) & (yy < y0 + 12)] = srgb((90, 140, 60) if k < 3 else (60, 60, 60))
save("dash_albedo", alb)
save("dash_orm", orm(np.where(scr, 0.1, 0.6)), srgb=False)

# ------------------------------------------------------------------ "800" numerals: black condensed block figures
H, W = 256, 1024
alb = np.zeros((H, W, 3))
m = text_mask("800", 512, 0.42)
ys, xs = np.nonzero(m > 0.3)
m = m[ys.min():ys.max() + 1, xs.min():xs.max() + 1]
cov = stamp(np.zeros((H, W)), m, W * 0.5, H * 0.5, int(W * 0.62), int(H * 0.82))      # condensed (squashed width)
alb[:] = srgb((14, 14, 15))
save("num800_albedo", alb, alpha=np.clip(cov, 0, 1))

# ------------------------------------------------------------------ generic badge: two swept chevrons (no maker's mark)
H, W = 256, 768
yy, xx = (np.mgrid[0:H, 0:W] / H).astype(float)
cov = np.zeros((H, W))
for k, x0 in enumerate((0.9, 1.35)):
    d = np.abs(xx - x0 - 0.55 * np.abs(yy - 0.5))
    cov = np.maximum(cov, np.clip((0.09 - d) * 40, 0, 1) * ((yy > 0.12) & (yy < 0.88)))
cov = np.maximum(cov, np.clip((0.035 - np.abs(yy - 0.5)) * 60, 0, 1) * ((xx > 0.1) & (xx < 0.8)))
cov = np.maximum(cov, np.clip((0.035 - np.abs(yy - 0.5)) * 60, 0, 1) * ((xx > 1.95) & (xx < 2.9)))
save("badge_albedo", np.ones((H, W, 3)) * srgb((40, 44, 52)), alpha=cov)

# ------------------------------------------------------------------ cowl graphic: "250" and two stripes (generic)
H, W = 480, 1024                       # strip 0.48 x 0.23 m on the cowl side (tb1 K7: larger mark)
yy, xx = np.mgrid[0:H, 0:W]
cov = np.zeros((H, W))
m = text_mask("250", 512, 0.42)
ys, xs = np.nonzero(m > 0.3)
m = m[ys.min():ys.max() + 1, xs.min():xs.max() + 1]
cov = np.maximum(cov, stamp(np.zeros((H, W)), m, 700, 190, 440, 240))
for y0, th in ((350, 26), (396, 12)):
    cov[(yy > y0) & (yy < y0 + th) & (xx > 50) & (xx < 990)] = 1.0
save("cowlmark_albedo", np.ones((H, W, 3)) * srgb((60, 62, 66)), alpha=np.clip(cov, 0, 1))
# ------------------------------------------------------------------ windscreen: pale smoked acrylic, mostly see-through
N = 256
streak = fbm((N, N), (2, 12), 3)
save("screen_albedo", np.ones((N, N, 3)) * srgb((196, 212, 222)) * (0.95 + 0.1 * streak)[..., None],
     alpha=np.clip(0.32 + (streak - 0.5) * 0.1 + np.linspace(0.06, 0, N)[:, None], 0, 1))
print("TEXGEN DONE")
