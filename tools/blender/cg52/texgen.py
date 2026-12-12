# USS Bunker Hill (CG-52) generated textures (fallbacks until hand-made ones are in the library): the kit's standard sets in
# USN haze grey (spec 8), plus the flight deck and forecastle maps with their markings, SPY-1 array faces, pale VLS
# hatches, hangar roller-door slats and hangar floor.
#   blender -b --factory-startup --python texgen.py -- <outdir>
import os, sys, math
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
import numpy as np
from shipkit import texlib as T

T.setup()
T.standard_sets(paint=(128, 133, 136), paintfit=(136, 141, 144), soffit=(110, 114, 116), hull=(132, 137, 140),
                deck=(52, 54, 55), decktop=(58, 60, 61), antifoul=(118, 44, 36), radome=(200, 202, 200))
T.paint_set("radome", (192, 194, 192), N=512, tile=4.0, seams=False, rough0=0.82)   # r8: glossy domes read as primitives
fbm, blur, srgb, save, orm, nrm, line_mask = T.fbm, T.blur, T.srgb, T.save, T.orm, T.normal_from_height, T.line_mask

# ------------------------------------------------------------------ SPY-1 face: paler warm grey, element lattice in the normal
T.paint_set("spy", (176, 173, 162), N=512, tile=3.7, seams=False, rough0=0.8)   # matte: r1 K4 (sea reflected in it)
N = 512; ppu = N / 3.7
yy, xx = np.mgrid[0:N, 0:N] / ppu
lat = np.maximum(line_mask(xx, 0.115, 1.0, ppu), line_mask(yy, 0.115, 1.0, ppu))
save("spy_normal", nrm(lat * 0.5 + fbm((N, N), (32, 32), 2) * 0.15, 2.0), srgb=False)
T.paint_set("vls", (158, 162, 162), N=512, tile=2.4, seams=False, rough0=0.5)


def line(d, w, ppu):
    return np.clip((w / 2 - np.abs(d)) * ppu + 0.5, 0, 1)


# ------------------------------------------------------------------ flight deck (spec 4): one map over X -12..12, Y -54..-30
FW = 2048; ppu = FW / 24.0
vv, uu = np.mgrid[0:FW, 0:FW]
X = -12.0 + uu / ppu; Y = -54.0 + 24.0 - vv / ppu
alb, h, rough, _, _ = T.nonskid(FW, FW, ppu, base=(56, 58, 58), lanes=False, pj_k=0.5)
scuff = np.clip(fbm((FW, FW), (8, 8), 5) - 0.55, 0, 1) * 2
ring = np.exp(-((np.hypot(X, Y + 43.0) - 2.5) / 2.5) ** 2)
dirt = np.clip(scuff * (0.4 + ring), 0, 1)
alb = alb * (1 - dirt[..., None] * 0.35) + dirt[..., None] * 0.35 * srgb((30, 30, 30))
# RAST tracks: two recessed steel tracks from the circle into each hangar bay, rust along them
mk = np.zeros((FW, FW)); trk = np.zeros((FW, FW))
for sg in (-1, 1):
    x0, y0, x1, y1 = 0.0, -43.0, sg * 4.3, -31.0
    t = np.clip((Y - y0) / (y1 - y0), 0, 1)
    d = X - (x0 + (x1 - x0) * t)
    trk = np.maximum(trk, line(d, 0.35, ppu) * (Y > y0) * (Y < y1 + 0.1))
rust = blur(trk, 14, axis=1) * (0.6 + fbm((FW, FW), (6, 24), 4))
alb = alb * (1 - np.clip(rust, 0, 1)[..., None] * 0.45) + np.clip(rust, 0, 1)[..., None] * 0.45 * srgb((96, 58, 36))
alb = alb * (1 - trk[..., None]) + trk[..., None] * srgb((88, 88, 86)); h = h - trk * 0.6
hb = np.where(Y < -50.0, 4.7 + (Y + 52.5), 7.2)                       # deck half-width (aft corners cut 2.5 m)
mk = np.maximum(mk, line(np.abs(X) - (np.minimum(hb, 7.2) - 0.75), 0.3, ppu) * (Y > -51.9) * (Y < -31.3))
mk = np.maximum(mk, line(Y + 51.9, 0.3, ppu) * (np.abs(X) < 4.4))
for sg in (-1, 1):                                                   # cut-corner perimeter
    d = (sg * X - 4.4) - (Y + 51.9)
    mk = np.maximum(mk, line(d / 1.414, 0.3, ppu) * (sg * X > 4.3) * (Y < -49.3) * (Y > -52.0))
mk = np.maximum(mk, line(np.hypot(X, Y + 43.0) - 3.65, 0.4, ppu))   # landing circle 7.3 m
mk = np.maximum(mk, np.clip((0.35 - np.hypot(X, Y + 43.0)) * ppu, 0, 1))
mk = np.maximum(mk, line(X, 0.3, ppu) * (Y > -51.6) * (Y < -31.2))  # line-up line
mk = np.maximum(mk, line(Y + 43.0, 0.3, ppu) * (np.abs(X) < 6.0))
for yt in (-47.0, -39.0):
    mk = np.maximum(mk, line(Y - yt, 0.25, ppu) * (np.abs(np.abs(X) - 5.3) < 0.6))
T.paint_marks(alb, rough, mk, (226, 228, 222))
dash = (((np.arctan2(Y + 43.0, X) * 6 / math.pi) % 1.0) < 0.35).astype(float)
yel = line(np.hypot(X, Y + 43.0) - 2.6, 0.2, ppu) * dash
T.paint_marks(alb, rough, yel, (214, 176, 40))
tie = np.clip(1 - np.hypot(((X + 0.75) % 1.5) - 0.75, ((Y + 0.75) % 1.5) - 0.75) / 0.07, 0, 1)
h = h + tie * 1.5; alb *= (1 - tie * 0.25)[..., None]
save("flightdeck_albedo", alb); save("flightdeck_normal", nrm(h - mk * 0.15, 3.0), srgb=False)
save("flightdeck_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ forecastle (spec 7, photos): white VERTREP box with
# dashed cross lines ahead of the gun, red safety arc round the gun; one map over X -12..12, Y 46..70
FW = 2048; ppu = FW / 24.0
vv, uu = np.mgrid[0:FW, 0:FW]
X = -12.0 + uu / ppu; Y = 46.0 + 24.0 - vv / ppu
alb, h, rough, _, _ = T.nonskid(FW, FW, ppu, base=(54, 56, 56), lanes=False)
wear = np.clip(fbm((FW, FW), (4, 6), 5) - 0.52, 0, 1) * 2.0 * np.exp(-((np.abs(X) - 1.6) / 2.0) ** 2) * (Y > 62)
alb = alb * (1 - wear[..., None] * 0.35) + wear[..., None] * 0.35 * srgb((120, 108, 92))
mk = np.zeros((FW, FW))
bx0, bx1, by0, by1 = -3.0, 3.0, 57.0, 63.0
inside = (X > bx0) & (X < bx1) & (Y > by0) & (Y < by1)
for d in (X - bx0, X - bx1):
    mk = np.maximum(mk, line(d, 0.3, ppu) * (Y > by0) * (Y < by1))
for d in (Y - by0, Y - by1):
    mk = np.maximum(mk, line(d, 0.3, ppu) * (X > bx0 - 0.15) * (X < bx1 + 0.15))
dash = ((X % 1.0) < 0.55).astype(float); dashy = ((Y % 1.0) < 0.55).astype(float)
mk = np.maximum(mk, line(Y - 60.0, 0.2, ppu) * inside * dash)
mk = np.maximum(mk, line(X, 0.2, ppu) * inside * dashy)
T.paint_marks(alb, rough, mk, (222, 224, 218))
arc = line(np.hypot(X, Y - 53.3) - 6.0, 0.3, ppu) * (((np.arctan2(Y - 53.3, X) * 12 / math.pi) % 1.0) < 0.6)
T.paint_marks(alb, rough, arc, (168, 40, 32))
save("fcsle_albedo", alb); save("fcsle_normal", nrm(h - mk * 0.15, 3.0), srgb=False); save("fcsle_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ hangar floor and roller-door slats
N = 1024; ppu = N / 4.8
alb, h, rough, xx, yy = T.nonskid(N, N, ppu, base=(72, 74, 76), lanes=False)
tie = np.clip(1 - np.hypot(((xx + 0.6) % 1.2) - 0.6, ((yy + 0.6) % 1.2) - 0.6) / 0.07, 0, 1)
alb *= (1 - tie * 0.4)[..., None]; h += tie
save("hangarfloor_albedo", alb); save("hangarfloor_normal", nrm(h, 3.0), srgb=False); save("hangarfloor_orm", orm(rough), srgb=False)
N = 512; ppu = N / 2.4
yy, xx = np.mgrid[0:N, 0:N] / ppu
sl = (yy % 0.12) / 0.12
h = np.where(sl < 0.85, np.sin(sl / 0.85 * math.pi) * 0.6, -0.3)
a = np.ones((N, N, 3)) * srgb((124, 129, 132)) * (1 + (fbm((N, N), (4, 4), 4) - 0.5) * 0.08 - (sl > 0.85) * 0.25)[..., None]
save("shutter_albedo", a); save("shutter_normal", nrm(h, 3.0), srgb=False); save("shutter_orm", orm(np.full((N, N), 0.5), 0.2), srgb=False)
print("TEXGEN DONE")
