# Type 815G generated textures (fallbacks until hand-made ones are in the library): the kit's standard sets in PLAN
# colours (spec 5, kept under the in-game sunlit clip), plus helideck with markings, gallery inner wall, hangar
# shutter slats and GRP radome panels with geodesic seams.
#   blender -b --factory-startup --python texgen.py -- <outdir>
import os, sys, math
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
import numpy as np
from shipkit import texlib as T

T.setup()
T.standard_sets(paint=(150, 158, 164), paintfit=(156, 163, 168), soffit=(128, 134, 138), hull=(146, 154, 160),
                deck=(60, 64, 66), decktop=(70, 74, 76), antifoul=(138, 58, 48), radome=(192, 195, 193))   # t1 K3: decks darker than walls
fbm, blur, srgb, save, orm, nrm, line_mask = T.fbm, T.blur, T.srgb, T.save, T.orm, T.normal_from_height, T.line_mask

# ------------------------------------------------------------------ radome GRP: hexagon/pentagon panels ~1.6 m, raised glossy seams
N = 1024; tile = 3.2; ppu = N / tile
yy, xx = np.mgrid[0:N, 0:N] / ppu
# triangular geodesic panels: three line families 60 deg apart, 1.6 m apart; each panel its own faint tone and wide
# dark seams so the pattern survives mips at 100-200 m (t2 K2)
d = np.ones((N, N)); pid = np.zeros((N, N), dtype=np.int64)
for k, a in enumerate((0, 60, 120)):
    t = math.radians(a)
    u = xx * math.cos(t) + yy * math.sin(t)
    per = 1.6
    d = np.minimum(d, (0.5 - np.abs(((u / per) % 1.0) - 0.5)) * per)      # distance to the nearest seam line
    pid = pid * 7 + np.floor(u / per).astype(np.int64)
seam = np.clip((0.05 - d) / 0.05, 0, 1)
tone = np.random.default_rng(11).normal(0, 0.035, 4096)[pid % 4096]
blot = fbm((N, N), (3, 3), 5)
streak = blur(np.random.default_rng(3).random((N, N)) ** 8, 30, axis=0) * fbm((N, N), (2, 8), 3)
alb = np.ones((N, N, 3)) * srgb((192, 195, 193)) * (1 + (blot - 0.5) * 0.08 + tone)[..., None]
alb *= (1 - np.clip(streak * 14, 0, 0.12))[..., None]
alb *= (1 - seam * 0.3)[..., None]
save("radome_albedo", alb); save("radome_normal", nrm(seam * 2.0 + tone * 2 + (blot - 0.5) * 0.04, 2.0), srgb=False)
save("radome_orm", orm(0.42 - seam * 0.12 + (blot - 0.5) * 0.06), srgb=False)

# ------------------------------------------------------------------ gallery inner wall: dark paint, doors, pipes, cable tray
N = 512; tile = 2.4; ppu = N / tile
yy, xx = np.mgrid[0:N, 0:N] / ppu
blot = fbm((N, N), (3, 3), 5)
pipe = np.exp(-((yy - 1.95) / 0.04) ** 2) + np.exp(-((yy - 2.1) / 0.03) ** 2)
door = ((np.abs(xx - 1.2) < 0.36) & (yy > 0.05) & (yy < 1.95)).astype(float)
door_e = np.clip(1 - np.abs(np.abs(xx - 1.2) - 0.36) / 0.02, 0, 1) * (yy < 1.95) + np.clip(1 - np.abs(yy - 1.95) / 0.02, 0, 1) * (np.abs(xx - 1.2) < 0.36)
alb = np.ones((N, N, 3)) * srgb((58, 62, 66)) * (1 + (blot - 0.5) * 0.12)[..., None]
alb *= (1 + pipe * 0.25 - door_e * 0.4)[..., None]
save("gallery_albedo", alb); save("gallery_normal", nrm(pipe * 0.8 - door_e * 0.5 + door * 0.1, 3.0), srgb=False)
save("gallery_orm", orm(0.8 - pipe * 0.2), srgb=False)

# ------------------------------------------------------------------ hangar roller door: 0.15 m horizontal slats
N = 512; tile = 2.4; ppu = N / tile
yy, xx = np.mgrid[0:N, 0:N] / ppu
sl = (yy / 0.15) % 1.0
h = np.where(sl < 0.8, np.sin(sl / 0.8 * math.pi) * 0.6, -0.3)
blot = fbm((N, N), (4, 4), 5)
alb = np.ones((N, N, 3)) * srgb((140, 147, 152)) * (0.88 + 0.12 * (h + 0.3))[..., None] * (1 + (blot - 0.5) * 0.1)[..., None]
save("shutter_albedo", alb); save("shutter_normal", nrm(h, 3.0), srgb=False); save("shutter_orm", orm(0.55 + (blot - 0.5) * 0.1), srgb=False)

# ------------------------------------------------------------------ helideck (spec 4): one map over X -9..9, Y -65.5..-47.5
FW = 2048; ppu = FW / 18.0
vv, uu = np.mgrid[0:FW, 0:FW]
X = -9.0 + uu / ppu; Y = -65.5 + 18.0 - vv / ppu
alb, h, rough, _, _ = T.nonskid(FW, FW, ppu, base=(66, 70, 72), lanes=False, pj_k=0.5)
scuff = np.clip(fbm((FW, FW), (8, 8), 5) - 0.55, 0, 1) * 2
ring = np.exp(-((np.hypot(X, Y + 56.5) - 3.0) / 2.5) ** 2)
dirt = np.clip(scuff * (0.4 + ring), 0, 1)
alb = alb * (1 - dirt[..., None] * 0.35) + dirt[..., None] * 0.35 * srgb((30, 30, 30))


def line(dd, w):
    return np.clip((w / 2 - np.abs(dd)) * ppu + 0.5, 0, 1)


hb = np.interp(Y, [-65.0, -58.5, -52.0, -47.5], [7.6, 7.8, 8.0, 8.1]) - 0.2
mk = np.zeros((FW, FW))
mk = np.maximum(mk, line(np.hypot(X, Y + 56.5) - 4.5, 0.3))                              # 9 m touchdown circle
mk = np.maximum(mk, line(X, 0.3) * (Y > -64.6) * (Y < -47.1))                           # centreline
mk = np.maximum(mk, line(Y + 56.5, 0.3) * (np.abs(X) < hb - 0.6))                       # transverse line
for sg in (-1, 1):                                                                       # diagonals to the forward corners
    x1, y1 = sg * 7.1, -47.6
    ang = math.atan2(y1 + 56.5, x1)
    dd = -(X) * math.sin(ang) + (Y + 56.5) * math.cos(ang)
    mk = np.maximum(mk, line(dd, 0.3) * (Y > -56.5 + 4.5 * abs(math.sin(ang))) * (Y < -47.6) * (sg * X > 0))
mk = np.maximum(mk, line(np.abs(X) - (hb - 0.6), 0.2) * (Y > -64.4) * (Y < -47.4))      # perimeter
mk = np.maximum(mk, line(Y + 64.4, 0.2) * (np.abs(X) < hb - 0.6))
T.paint_marks(alb, rough, mk, (228, 228, 224))
tie = np.clip(1 - np.hypot(((X + 1.2) % 2.4) - 1.2, ((Y + 1.2) % 2.4) - 1.2) / 0.07, 0, 1)
h = h + tie * 1.5; alb *= (1 - tie * 0.25)[..., None]
save("helodeck_albedo", alb); save("helodeck_normal", nrm(h, 3.0), srgb=False); save("helodeck_orm", orm(rough), srgb=False)
# window glass: darker, a little rougher so panes read dark against the walls (t1 K5)
N = 128
vv, uu = np.mgrid[0:N, 0:N] / N
save("glass_albedo", np.ones((N, N, 3)) * srgb((14, 20, 26)) * (1 + (1 - vv)[..., None] * 0.25))
save("glass_normal", nrm(np.zeros((N, N)), 1.0), srgb=False)
save("glass_orm", orm(np.full((N, N), 0.3)), srgb=False)
print("TEXGEN DONE")
