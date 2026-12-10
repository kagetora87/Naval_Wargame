# Shared textures for every mount module (albedo / normal / ORM), numpy inside Blender. Noise, text and save helpers are
# the DDG-51 ones (tools/blender/ddg51/texgen.py, run up to its first texture set).
#   blender -b --factory-startup --python texgen.py -- <outdir>
import bpy, sys, os, math
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else os.path.join(HERE, "tex")
os.makedirs(OUT, exist_ok=True)
_src = open(os.path.join(HERE, "..", "ddg51", "texgen.py")).read()
_src = _src[:_src.index("# ------------------------------------------------------------------ 1. painted aluminium")]
_g = {"__name__": "ddgtex", "__file__": "texgen.py", "sys": sys}
_saved = sys.argv; sys.argv = ["x", "--", OUT]
exec(compile(_src, "ddg51/texgen.py", "exec"), _g)
sys.argv = _saved
for k in ("up", "fbm", "blur", "normal_from_height", "line_mask", "save", "srgb", "orm", "text_mask", "stamp", "rng"):
    globals()[k] = _g[k]

HAZE = (128, 129, 128)            # neutral haze grey between the DDG (warm) and LHA (cool) paints; sunlit greys clip above ~150


def weather(N, tile, streak=1.0):
    """Paint mottling, faint downward salt streaks and a fine orange-peel height (all tileable)."""
    blot = fbm((N, N), (3, 3), 5)
    st = blur(rng.random((N, N)) ** 6, 1, axis=1)
    st = blur(st, max(4, int(N / tile * 0.4)), axis=0) * fbm((N, N), (2, 6), 3)
    h = (blot - 0.5) * 0.05 + fbm((N, N), (min(160, N // 2), min(160, N // 2)), 2) * 0.08            # fine orange peel (critic 2: coarse lumps read as rubber)
    return blot, np.clip(st * 8 * streak, 0, 0.14), h


def touchups(N, tile, k=0.05):
    """Navy touch-up paint: soft-edged rectangles of a slightly different grey (ref photos of the Mk 38 and RAM)."""
    m = np.zeros((N, N))
    ppm = N / tile
    for _ in range(int(9 * tile)):
        w, h = rng.uniform(0.08, 0.45) * ppm, rng.uniform(0.06, 0.35) * ppm
        x0, y0 = rng.uniform(0, N), rng.uniform(0, N)
        v = rng.choice([-1.0, 1.0]) * rng.uniform(0.5, 1.0)
        yy, xx = np.mgrid[0:N, 0:N]
        dx = np.minimum(np.abs(xx - x0), N - np.abs(xx - x0)); dy = np.minimum(np.abs(yy - y0), N - np.abs(yy - y0))
        m += v * ((dx < w / 2) & (dy < h / 2))
    return blur(blur(m, 1, axis=0), 1, axis=1) * k


def paint_set(name, rgb, N=1024, tile=2.4, rough0=0.55, metal=0.0, streak=1.0, nstr=2.0, wear=1.0):
    blot, st, h = weather(N, tile, streak)
    fine_ = fbm((N, N), (24, 24), 3)
    grime = np.clip(fbm((N, N), (5, 5), 4) - 0.55, 0, 1) * 1.6          # soot / salt grime patches
    alb = np.ones((N, N, 3)) * srgb(rgb)
    runs = blur(rng.random((N, N)) ** 14, 1, axis=1)                    # thin vertical weather runs (image y = down)
    runs = np.clip(blur(runs, max(6, int(N / tile * 0.25)), axis=0) * 30, 0, 1) * fbm((N, N), (3, 8), 3)
    lum = (1 + (blot - 0.5) * 0.36 * wear + (fine_ - 0.5) * 0.08 * wear + touchups(N, tile, 0.09 * wear)
           - grime * 0.10 * wear - runs * 0.16 * wear)
    alb *= lum[..., None]
    alb *= (1 - st * 1.6)[..., None]
    rust = np.clip(st * 1.6 - 0.10 + runs * 0.08, 0, 0.3) * wear                         # pinkish-brown run-down under the salt streaks
    alb = alb * (1 - rust[..., None]) + np.array(srgb((128, 96, 84)))[None, None, :] * rust[..., None]
    rough = rough0 + (blot - 0.5) * 0.16 + st * 0.8 + grime * 0.15
    alb *= (np.array(srgb(rgb)) / alb.reshape(-1, 3).mean(0))[None, None, :] * 0.80    # mean ~102 for HAZE (critic 2: pcm2 paint read pale in sun)
    save(name + "_albedo", np.clip(alb, 0, 1))
    save(name + "_normal", normal_from_height(h + (fine_ - 0.5) * 0.03, nstr), srgb=False)
    save(name + "_orm", orm(np.clip(rough, 0.05, 1), metal), srgb=False)


paint_set("mpaint", HAZE)
paint_set("mpaintdark", (88, 89, 88), N=512)
paint_set("mpainteo", (104, 109, 116), N=512, rough0=0.45)
paint_set("mcover", (128, 129, 128), N=512, rough0=0.40, streak=0.6)
paint_set("mfrangible", (172, 184, 190), N=256, tile=0.6, rough0=0.88, streak=0.2, nstr=1.0, wear=0.4)   # matte frosted cell covers (critic 1: read as headlights)
paint_set("mrim", (128, 134, 140), N=256, tile=0.6, rough0=0.78, streak=0.3, nstr=0.6)
paint_set("mbarrel", (44, 45, 47), N=256, tile=0.8, rough0=0.45, metal=0.6, streak=0.3)
paint_set("mbrake", (30, 29, 28), N=256, tile=0.8, rough0=0.6, metal=0.4, streak=0.0)
paint_set("mrod", (196, 196, 194), N=128, tile=0.5, rough0=0.18, metal=1.0, streak=0.0, wear=0.2)
paint_set("mrubber", (30, 30, 32), N=128, tile=0.5, rough0=0.85, streak=0.0)
paint_set("mglass", (18, 24, 26), N=128, tile=0.5, rough0=0.08, metal=0.3, streak=0.0, wear=0.1)
paint_set("mradome", (166, 174, 177), N=512, rough0=0.45, streak=0.5, wear=0.5, nstr=0.5)   # satin fibreglass dome (ref2 grey)
paint_set("mflir", (196, 196, 190), N=256, tile=1.0, rough0=0.5, streak=0.3, wear=0.5)
paint_set("mstrap", (92, 96, 58), N=128, tile=0.5, rough0=0.8, streak=0.2)


def bolts(h, alb, pts, r_px, rust=0.0):
    H, W = h.shape
    yy, xx = np.mgrid[0:H, 0:W]
    for (x, y) in pts:
        d = np.hypot(xx - x, yy - y)
        cap = np.clip(1 - d / r_px, 0, 1)
        h += np.sqrt(cap) * 1.2
        if rust > 0:     # rust weep running down from the bolt (image y grows downward)
            wx = np.clip(1 - np.abs(xx - x) / (r_px * 0.8), 0, 1)
            wy = np.where((yy > y) & (yy < y + r_px * 14), 1 - (yy - y) / (r_px * 14), 0)
            k = wx * wy * rust * (0.6 + 0.4 * rng.random())
            alb[:] = alb * (1 - k[..., None]) + np.array(srgb((120, 82, 56)))[None, None, :] * k[..., None]


# ------------------------------------------------------------------ door / access panel: bolt border, gasket, lip (0..1 UV)
N = 256
blot, st, h = weather(N, 0.5, 0.5)
alb = np.ones((N, N, 3)) * srgb(HAZE) * (1 + (blot - 0.5) * 0.05)[..., None] * (1 - st * 0.5)[..., None]
yy, xx = np.mgrid[0:N, 0:N]
edge = np.minimum(np.minimum(xx, N - 1 - xx), np.minimum(yy, N - 1 - yy))
h += np.clip(1 - np.abs(edge - 4) / 3, 0, 1) * -1.2            # gasket groove
h += np.where(edge < 3, -0.6, 0)                                # rolled lip
pts = []
for k in range(9):
    t = 18 + k * (N - 36) / 8
    pts += [(t, 14), (t, N - 14), (14, t), (N - 14, t)]
bolts(h, alb, pts, 4.5, rust=0.35)
save("mdoor_albedo", alb * 0.86)          # matches the mpaint average (critic 2); save("mdoor_normal", normal_from_height(h, 1.5), srgb=False)      # softer outline (critic 2)
save("mdoor_orm", orm(np.clip(0.55 + (blot - 0.5) * 0.1, 0, 1)), srgb=False)

# ------------------------------------------------------------------ riveted launcher box skin (ESSM): u = along the box (4 m), v = up (1.36 m)
W, H = 2048, 704
ppu = W / 4.0
blot = up(rng.random((6, 16)), (H, W)) * 0.5 + fbm((H, W), (2, 6), 4) * 0.5
yy, xx = np.mgrid[0:H, 0:W]
u = xx / ppu; v = (H - 1 - yy) / ppu
alb = np.ones((H, W, 3)) * srgb((134, 135, 134)) * (1 + (blot - 0.5) * 0.06)[..., None]
hgt = fbm((H, W), (24, 64), 2) * 0.2
st = blur(rng.random((H, W)) ** 6, 1, axis=1); st = np.clip(blur(st, 30, axis=0) * 8, 0, 0.12)
alb *= (1 - st)[..., None]
seam = np.maximum.reduce([line_mask(u, 1.0, 2.0, ppu), np.clip(1 - np.abs(v - 0.68) * ppu / 1.5, 0, 1)])
hgt -= seam * 0.8
rp = []
for vv in (0.035, 0.07, 1.29, 1.325):                 # double rivet rows along both long edges
    for uu in np.arange(0.03, 4.0, 0.05):
        rp.append((uu * ppu, H - 1 - vv * ppu))
for uu0 in (0.98, 2.0, 3.02):                         # three frame stations
    for du in (-0.02, 0.02):
        for vv in np.arange(0.1, 1.27, 0.05):
            rp.append(((uu0 + du) * ppu, H - 1 - vv * ppu))
bolts(hgt, alb, rp, 3.2, rust=0.0)
for uu in (0.98, 2.0, 3.02):                          # rust weeps at the station feet
    k = np.clip(1 - np.abs(u - uu) * ppu / 6, 0, 1) * np.clip(1 - v / 0.5, 0, 1) * 0.25
    alb = alb * (1 - k[..., None]) + np.array(srgb((118, 84, 60)))[None, None, :] * k[..., None]
save("mriveted_albedo", alb * 0.865); save("mriveted_normal", normal_from_height(hgt, 2.0), srgb=False)
save("mriveted_orm", orm(np.clip(0.6 + (blot - 0.5) * 0.1 + st, 0, 1)), srgb=False)


# ------------------------------------------------------------------ placards (0..1 UV): caution, warning, instruction
def text_lines(alb, x0, y0, x1, y1, n, rgb, gap=0.55, seed=0):
    r = np.random.default_rng(seed)
    lh = (y1 - y0) / n
    for i in range(n):
        y = int(y0 + i * lh)
        w = int((x1 - x0) * (0.55 + 0.45 * r.random()))
        alb[y:y + max(1, int(lh * gap)), int(x0):int(x0) + w] = srgb(rgb)


def placard(name, W, H, bg, header_rgb, header_txt, txt_rgb, lines, seed):
    alb = np.ones((H, W, 3)) * srgb(bg)
    hh = int(H * 0.22)
    alb[:hh] = srgb(header_rgb)
    if header_txt:
        m = text_mask(header_txt, 512, 0.16)
        ys, xs = np.nonzero(m > 0.2)
        m = m[ys.min():ys.max() + 1, xs.min():xs.max() + 1]          # tight box around the text
        tw = int(W * 0.84); th = int(min(hh * 0.62, tw * m.shape[0] / m.shape[1]))
        cov = stamp(alb[..., 0], m, W / 2, hh / 2, tw, th)
        txt = np.array(srgb((20, 20, 20) if header_rgb != (190, 30, 30) else (240, 240, 240)))
        alb = alb * (1 - cov[..., None]) + txt[None, None, :] * cov[..., None]
    text_lines(alb, W * 0.08, hh + H * 0.08, W * 0.92, H * 0.92, lines, txt_rgb, seed=seed)
    alb[:3] = alb[-3:] = srgb((70, 70, 70)); alb[:, :3] = alb[:, -3:] = srgb((70, 70, 70))
    hgt = np.zeros((H, W)); hgt[:4] = hgt[-4:] = -1; hgt[:, :4] = hgt[:, -4:] = -1
    save(name + "_albedo", alb); save(name + "_normal", normal_from_height(hgt, 1.0), srgb=False)
    save(name + "_orm", orm(np.full((H, W), 0.45)), srgb=False)


placard("mcaution", 256, 320, (226, 190, 40), (226, 190, 40), "CAUTION", (25, 25, 25), 7, 1)
placard("mwarning", 320, 224, (236, 236, 232), (190, 30, 30), "WARNING", (25, 25, 25), 4, 2)
placard("minstr", 224, 320, (236, 236, 230), (236, 236, 230), "", (40, 40, 40), 12, 3)

# ------------------------------------------------------------------ perforated catch basket (diamond holes, alpha), tile 0.3 m
N = 256
yy, xx = np.mgrid[0:N, 0:N] / N
d = np.abs(((xx * 6) % 1) - 0.5) + np.abs(((yy * 4) % 1) - 0.5)
holes = d < 0.27
alpha = np.where(holes, 0.0, 1.0)
alb = np.ones((N, N, 3)) * srgb((112, 113, 112)) * (0.9 + 0.1 * fbm((N, N), (4, 4), 3))[..., None]   # paint grey (critic 2: read near-white)
save("mnet_albedo", alb, alpha=alpha)
save("mnet_orm", orm(np.full((N, N), 0.5), 0.4), srgb=False)
# ------------------------------------------------------------------ riveted CIWS radome barrel: u = half the circumference (1.65 m), v = height (1.25 m)
W, H = 1024, 768
ppu = W / 1.65
blot = fbm((H, W), (3, 4), 4)
yy, xx = np.mgrid[0:H, 0:W]
u = xx / ppu; v = (H - 1 - yy) / ppu
alb = np.ones((H, W, 3)) * srgb((166, 174, 177)) * 0.80 * (1 + (blot - 0.5) * 0.10)[..., None]   # critic 2: same tone as the dome
hgt = fbm((H, W), (24, 32), 2) * 0.08
st = blur(rng.random((H, W)) ** 6, 1, axis=1); st = np.clip(blur(st, 24, axis=0) * 8, 0, 0.12)
alb *= (1 - st)[..., None]
rp = []
for uu in np.arange(0.0, 1.65, 0.275):                 # vertical seams with rivet rows
    hgt -= np.clip(1 - np.abs(u - uu) * ppu / 1.5, 0, 1) * 0.5
    for vv in np.arange(0.04, 1.22, 0.045):
        rp.append(((uu + 0.018) * ppu, H - 1 - vv * ppu))
for vv in (0.03, 0.62, 1.22):                          # ring rows
    for uu in np.arange(0.01, 1.65, 0.045):
        rp.append((uu * ppu, H - 1 - vv * ppu))
bolts(hgt, alb, rp, 2.8, rust=0.12)
save("mrivetcyl_albedo", alb); save("mrivetcyl_normal", normal_from_height(hgt, 1.6), srgb=False)
save("mrivetcyl_orm", orm(np.clip(0.55 + (blot - 0.5) * 0.1 + st * 0.8, 0, 1)), srgb=False)
paint_set("mbrass", (124, 96, 52), N=128, tile=0.5, rough0=0.48, metal=1.0, streak=0.0, wear=0.15)   # CIWS belt rounds
paint_set("msafety", (150, 35, 28), N=128, tile=0.5, rough0=0.50, streak=0.1, wear=0.25)   # SVTT safety handles (last: keeps prior rng order)
print("DONE textures", OUT)
