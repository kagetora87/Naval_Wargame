# Type 072-III generated textures (fallbacks until hand-made ones are in the library): the kit's standard sets in PLAN
# colours (spec 9, kept under the in-game sunlit clip), plus the vehicle deck strip (lanes, edge lines, tie-down
# cloverleafs, track scuffs), dock floor, hold walls (two-tone with frames, stringer, stencils), door inner stiffener
# grid, timber, helideck with markings, dark gallery wall, awning canvas, boat hull.
#   blender -b --factory-startup --python texgen.py -- <outdir>
import os, sys, math
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
import numpy as np
from shipkit import texlib as T

T.setup()
T.standard_sets(paint=(190, 195, 198), paintfit=(194, 199, 202), soffit=(156, 161, 164), hull=(194, 199, 202),   # r1 critic: light grey as photo 01
                deck=(72, 80, 88), decktop=(80, 88, 96), antifoul=(126, 42, 38))
fbm, blur, srgb, save, orm, nrm, line_mask = T.fbm, T.blur, T.srgb, T.save, T.orm, T.normal_from_height, T.line_mask
rng = np.random.default_rng(5)


def line(d, w, ppu):
    return np.clip((w / 2 - np.abs(d)) * ppu + 0.5, 0, 1)


def clover(xx, yy, per):
    """Raised cloverleaf tie-down sockets on a per x per grid (distance field of 4 small lobes)."""
    dx = ((xx + per / 2) % per) - per / 2; dy = ((yy + per / 2) % per) - per / 2
    r = np.hypot(dx, dy)
    lobes = np.zeros_like(r)
    for a in (0, 90, 180, 270):
        t = math.radians(a)
        lobes = np.maximum(lobes, np.clip(1 - np.hypot(dx - 0.06 * math.cos(t), dy - 0.06 * math.sin(t)) / 0.045, 0, 1))
    ring = np.clip(1 - np.abs(r - 0.13) / 0.02, 0, 1)
    return np.maximum(lobes, ring), r


# ------------------------------------------------------------------ vehicle deck: X -4.8..4.8 (u) x 4.8 m (v)
W, Hh = 2048, 1024
ppu = W / 9.6
alb, h, rough, _, _ = T.nonskid(Hh, W, ppu, base=(63, 68, 71), lanes=False, pj_k=0.4)
vv, uu = np.mgrid[0:Hh, 0:W]
X = -4.8 + uu / ppu; Y = 4.8 - vv / ppu
cl, r = clover(X, Y, 1.6)
h += cl * 1.2
alb *= (1 - cl * 0.25)[..., None]
track = np.zeros_like(X)
for x0 in (-2.4, 2.4):                                         # worn track lanes under the two vehicle rows
    for o in (-1.05, 1.05):
        track = np.maximum(track, np.exp(-((X - x0 - o) / 0.32) ** 2) * (0.6 + 0.4 * fbm((Hh, W), (2, 16), 3)))
bare = np.clip(track * (fbm((Hh, W), (16, 64), 4) - 0.35) * 2.5, 0, 1)
alb = alb * (1 - bare[..., None] * 0.6) + bare[..., None] * 0.6 * srgb((122, 125, 127))
alb *= (1 - track * 0.12)[..., None]
mk = np.maximum(line(X - 4.5, 0.12, ppu), line(X + 4.5, 0.12, ppu))
T.paint_marks(alb, rough, mk, (226, 226, 222))
oil = np.clip(fbm((Hh, W), (6, 3), 5) - 0.62, 0, 1) * 3
alb *= (1 - oil * 0.35)[..., None]
save("tankdeck_albedo", alb); save("tankdeck_normal", nrm(h, 3.0), srgb=False); save("tankdeck_orm", orm(rough, 0.1), srgb=False)

# dock floor: same steel, skid wear and wet stains, tie-downs, no lanes (box 4.8)
N = 1024; ppu = N / 4.8
alb, h, rough, xx, yy = T.nonskid(N, N, ppu, base=(58, 62, 64), lanes=False, pj_k=0.4)
cl, _ = clover(xx, yy, 1.6)
h += cl; alb *= (1 - cl * 0.25)[..., None]
wet = np.clip(fbm((N, N), (4, 4), 5) - 0.45, 0, 1) * 2
alb *= (1 - wet * 0.3)[..., None]; rough = rough - wet * 0.35
save("dockfloor_albedo", alb); save("dockfloor_normal", nrm(h, 3.0), srgb=False); save("dockfloor_orm", orm(rough, 0.1), srgb=False)

# ------------------------------------------------------------------ hold walls: 9.6 m along x 5.2 m high
W, Hh = 2048, 1024
ppu_u, ppu_v = W / 9.6, Hh / 5.2
vv, uu = np.mgrid[0:Hh, 0:W]
U = uu / ppu_u; Z = 5.2 - vv / ppu_v
blot = fbm((Hh, W), (4, 2), 5)
white, grey = srgb((206, 208, 202)), srgb((128, 134, 138))
band = np.clip((Z - 1.6) / 0.03 + 0.5, 0, 1)[..., None]
alb = grey * (1 - band) + white * band
alb = alb * (1 + (blot - 0.5) * 0.1)[..., None]
frame = line(((U + 1.2) % 2.4) - 1.2, 0.15, ppu_u)               # web frames every 2.4 m (normal + shade)
string = line(Z - 2.6, 0.12, ppu_v)
h = frame * 1.0 + string * 0.6
alb *= (1 - frame * 0.08 - string * 0.06)[..., None]
dirt = np.clip(1 - Z / 1.2, 0, 1) * (0.5 + 0.5 * fbm((Hh, W), (8, 2), 4))
alb *= (1 - dirt * 0.35)[..., None]
streak = blur(rng.random((Hh, W)) ** 8, 30, axis=0) * fbm((Hh, W), (3, 8), 3)
alb *= (1 - np.clip(streak * 10, 0, 0.15))[..., None]
yl = line(Z - 0.25, 0.3, ppu_v) * (np.floor(U / 0.3) % 2)        # yellow/black kick band at the deck
alb = alb * (1 - yl[..., None]) + yl[..., None] * srgb((200, 170, 50))
for k in range(4):                                               # frame numbers (stencil marks)
    m = (np.abs(U - (0.6 + 2.4 * k)) < 0.18) & (np.abs(Z - 2.0) < 0.12)
    alb[m] = alb[m] * 0.35
save("holdwall_albedo", alb); save("holdwall_normal", nrm(h, 2.5), srgb=False)
save("holdwall_orm", orm(0.6 + (blot - 0.5) * 0.1 + dirt * 0.2), srgb=False)

# ------------------------------------------------------------------ door / frame inner faces: 0.9 m stiffener grid
N = 512; ppu = N / 2.4
yy, xx = np.mgrid[0:N, 0:N] / ppu
grid = np.maximum(line(((xx + 0.45) % 0.9) - 0.45, 0.1, ppu), line(((yy + 0.45) % 0.9) - 0.45, 0.1, ppu))
blot = fbm((N, N), (3, 3), 5)
# r1 critic: the grid read as a stretched diamond quilt on the curved door shells (box uv) -> plain plating, faint grid
alb = np.ones((N, N, 3)) * srgb((184, 189, 192)) * (1 + (blot - 0.5) * 0.12)[..., None]   # r2: hull grey, no grid
grease = np.clip(fbm((N, N), (5, 5), 5) - 0.6, 0, 1) * 2
alb *= (1 - grease * 0.4)[..., None]
save("doorin_albedo", alb); save("doorin_normal", nrm(blot * 0.2, 3.0), srgb=False); save("doorin_orm", orm(0.6 - grease * 0.2), srgb=False)

# ------------------------------------------------------------------ timber (fender battens, plank stack)
N = 512; ppu = N / 2.4
yy, xx = np.mgrid[0:N, 0:N] / ppu
grain = fbm((N, N), (2, 40), 5)
alb = np.ones((N, N, 3)) * srgb((122, 90, 58)) * (0.8 + 0.4 * grain)[..., None]
chafe = np.clip(fbm((N, N), (6, 6), 4) - 0.6, 0, 1) * 2
alb = alb * (1 - chafe[..., None] * 0.4) + chafe[..., None] * 0.4 * srgb((90, 86, 80))
save("timber_albedo", alb); save("timber_normal", nrm(grain * 0.8, 2.0), srgb=False); save("timber_orm", orm(0.8 + chafe * 0.1), srgb=False)

# ------------------------------------------------------------------ dark gallery wall (inside the colonnade)
N = 512; ppu = N / 2.4
yy, xx = np.mgrid[0:N, 0:N] / ppu
blot = fbm((N, N), (3, 3), 5)
pipe = np.exp(-((yy - 2.1) / 0.04) ** 2)
port = np.clip(1 - np.hypot(xx - 1.2, yy - 1.5) / 0.2, 0, 1)
alb = np.ones((N, N, 3)) * srgb((96, 101, 105)) * (1 + (blot - 0.5) * 0.12)[..., None]   # r1/r2 critic: mid grey, darker than the hull
alb *= (1 + pipe * 0.25 - port * 0.5)[..., None]
save("gallery_albedo", alb); save("gallery_normal", nrm(pipe * 0.8 - port * 0.4, 3.0), srgb=False); save("gallery_orm", orm(0.8 - port * 0.6), srgb=False)

# ------------------------------------------------------------------ awning canvas
N = 512; ppu = N / 3.0
yy, xx = np.mgrid[0:N, 0:N] / ppu
weave = (np.sin(xx * 2 * math.pi / 0.02) * np.sin(yy * 2 * math.pi / 0.02)) * 0.5
sag = np.sin(((xx % 1.5) / 1.5) * math.pi) * 0.5
blot = fbm((N, N), (3, 3), 5)
alb = np.ones((N, N, 3)) * srgb((222, 222, 216)) * (0.95 + 0.08 * blot)[..., None] * (1 - sag * 0.05)[..., None]
save("awning_albedo", alb); save("awning_normal", nrm(weave * 0.05 - sag * 0.6, 2.0), srgb=False); save("awning_orm", orm(0.8 + 0 * xx), srgb=False)

# ------------------------------------------------------------------ boat hull grey
T.paint_set("boathull", (150, 156, 160), N=512, tile=2.4, seams=False)

# ------------------------------------------------------------------ mooring rope (laid strands, tan)
N = 256; ppu = N / 0.6
yy, xx = np.mgrid[0:N, 0:N] / ppu
lay = 0.5 + 0.5 * np.sin((xx * 0.7 + yy) * 2 * math.pi / 0.06)
alb = np.ones((N, N, 3)) * srgb((172, 150, 112)) * (0.8 + 0.25 * lay)[..., None] * (0.92 + 0.1 * fbm((N, N), (4, 4), 4))[..., None]
save("rope_albedo", alb); save("rope_normal", nrm(lay * 0.8, 2.0), srgb=False); save("rope_orm", orm(0.85 + 0 * xx), srgb=False)

# ------------------------------------------------------------------ helideck (spec 4.3): one map over X -11.5..11.5, Y -60.5..-37.5
FW = 2048; ppu = FW / 23.0
vv, uu = np.mgrid[0:FW, 0:FW]
X = -11.5 + uu / ppu; Y = -60.5 + 23.0 - vv / ppu
alb, h, rough, _, _ = T.nonskid(FW, FW, ppu, base=(70, 78, 86), lanes=False, pj_k=0.5)   # r2: same as the other decks
scuff = np.clip(fbm((FW, FW), (8, 8), 5) - 0.55, 0, 1) * 2
ringd = np.exp(-((np.hypot(X, Y + 50.0) - 3.0) / 2.5) ** 2)
dirt = np.clip(scuff * (0.4 + ringd), 0, 1)
alb = alb * (1 - dirt[..., None] * 0.3) + dirt[..., None] * 0.3 * srgb((30, 30, 30))
hb = 7.3
mk = np.zeros((FW, FW))
mk = np.maximum(mk, line(np.hypot(X, Y + 50.0) - 4.0, 0.3, ppu))                      # 8 m touchdown circle
mk = np.maximum(mk, line(X, 0.3, ppu) * (Y > -55.6) * (Y < -37.2))                      # centreline, stops short of the number
mk = np.maximum(mk, line(Y + 50.0, 0.3, ppu) * (np.abs(X) < hb))                        # athwartships line
mk = np.maximum(mk, line(np.abs(Y + 59.4) - 0.0, 0.2, ppu) * (np.abs(X) < hb))          # aft edge line
mk = np.maximum(mk, line(np.abs(X) - hb, 0.2, ppu) * (Y < -37.4))                       # deck edge lines
T.paint_marks(alb, rough, mk, (230, 230, 225))
arc = line(np.hypot(X, Y + 50.0) - 5.25, 0.35, ppu) * (Y > -50.0)                       # red arc, forward half
T.paint_marks(alb, rough, arc, (197, 54, 43))
txt = T.text_mask("939", 220)                                                           # 939 at the aft edge, read from astern
                                                                                        # plain text: measured r2-r4, the game shows the map as drawn (row 0 forward, col 0 port)
                                                                                        # (r1: the flip read upside down)
S = int(3.2 * ppu)
mk = T.stamp(np.zeros((FW, FW)), txt, int(11.5 * ppu), int((23.0 - (-57.8 + 60.5)) * ppu), S, S)
T.paint_marks(alb, rough, mk, (230, 230, 225))
save("helodeck_albedo", alb); save("helodeck_normal", nrm(h, 3.0), srgb=False); save("helodeck_orm", orm(rough), srgb=False)
print("TEXGEN DONE")
