# Generates the Type 056A Jiangdao II texture sets (albedo / normal / ORM) with numpy inside Blender; helpers from tools/blender/ddg51/texgen.py.
#   blender -b --factory-startup --python texgen.py -- <outdir>
import bpy, sys, os, math
import numpy as np

OUT = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else os.path.join(os.path.dirname(os.path.abspath(__file__)), "tex")
os.makedirs(OUT, exist_ok=True)
rng = np.random.default_rng(7)

# ------------------------------------------------------------------ noise helpers (tileable)
def up(a, shape):
    """Bilinear, wrap-around upsample of a small grid to shape (tileable)."""
    h, w = a.shape
    H, W = shape
    y = np.arange(H) * h / H
    x = np.arange(W) * w / W
    y0 = np.floor(y).astype(int); x0 = np.floor(x).astype(int)
    fy = (y - y0)[:, None]; fx = (x - x0)[None, :]
    fy = fy * fy * (3 - 2 * fy); fx = fx * fx * (3 - 2 * fx)
    y1 = (y0 + 1) % h; x1 = (x0 + 1) % w
    a00 = a[y0][:, x0]; a01 = a[y0][:, x1]; a10 = a[y1][:, x0]; a11 = a[y1][:, x1]
    return (a00 * (1 - fx) + a01 * fx) * (1 - fy) + (a10 * (1 - fx) + a11 * fx) * fy

def fbm(shape, base=(4, 4), octaves=5, gain=0.5):
    out = np.zeros(shape); amp = 1.0; tot = 0
    by, bx = base
    for o in range(octaves):
        g = rng.random((by * 2 ** o, bx * 2 ** o))
        out += up(g, shape) * amp
        tot += amp; amp *= gain
    return out / tot

def blur(a, r, axis=None):
    """Box blur with wrap (repeat 2x for smoother)."""
    if r < 1:
        return a
    for _ in range(2):
        for ax in ((0, 1) if axis is None else (axis,)):
            c = np.cumsum(np.concatenate([a.take(range(-r, 0), axis=ax), a, a.take(range(0, r + 1), axis=ax)], axis=ax), axis=ax)
            n = a.shape[ax]
            hi = c.take(range(2 * r + 1, 2 * r + 1 + n), axis=ax)
            lo = c.take(range(0, n), axis=ax)
            a = (hi - lo) / (2 * r + 1)
    return a

def normal_from_height(h, strength):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 0.5 * strength
    dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 0.5 * strength
    n = np.stack([-dx, dy, np.ones_like(h)], -1)   # OpenGL convention (+Y up in image) for glTF
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return n * 0.5 + 0.5

def line_mask(coord, period, width_px, px_per_unit):
    """1 at lines every `period` units along coord (array in units), soft 1px edge."""
    d = np.abs(((coord + period / 2) % period) - period / 2) * px_per_unit
    return np.clip(width_px / 2 + 0.5 - d, 0, 1)

def save(name, rgb, alpha=None, srgb=True):
    H, W = rgb.shape[:2]
    img = bpy.data.images.new(name, W, H, alpha=alpha is not None, float_buffer=False)
    img.colorspace_settings.name = 'sRGB' if srgb else 'Non-Color'
    a = np.ones((H, W)) if alpha is None else alpha
    px = np.concatenate([np.clip(rgb, 0, 1), a[..., None]], -1)[::-1].astype(np.float32)  # Blender rows bottom-up
    img.pixels.foreach_set(px.ravel())
    img.update()
    img.filepath_raw = os.path.join(OUT, name + ".png")
    img.file_format = 'PNG'
    img.save()
    bpy.data.images.remove(img)
    print("wrote", name, W, H)

def srgb(c):
    return np.array(c, dtype=float) / 255.0

def orm(rough, metal=0.0, ao=None):
    H, W = rough.shape
    return np.stack([np.ones((H, W)) if ao is None else ao, rough, np.full((H, W), metal) if np.isscalar(metal) else metal], -1)


def dents(u, v, cw, ch, warp, amp=1.0, seed=0):
    """Oil-canning: one shallow bowl per plate cell between frames/longitudinals (cw x ch metres), random depth,
    domain-warped so the grid does not read. Returns height in normal_from_height units (~1 = 4-5 deg max slope at 70 px/m)."""
    r = np.random.default_rng(seed)
    uu = u / cw + (warp - 0.5) * 0.7; vv = v / ch + (warp - 0.5) * 0.5
    iu = np.floor(uu).astype(int); iv = np.floor(vv).astype(int)
    fu = uu - iu; fv = vv - iv
    depth = (r.uniform(0.0, 1.0, 8192) ** 1.5 * 1.4)[(iu * 131 + iv * 17) % 8192]   # many near-flat plates, a few deep ones (jd2: grid read as quilting)
    return -amp * depth * (np.sin(fu * math.pi) * np.sin(fv * math.pi)) ** 0.8

# ------------------------------------------------------------------ text masks rendered by Blender
def text_mask(txt, size_px, font_scale=1.0):
    sc = bpy.data.scenes.new("txt")
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.light = 'FLAT'
    sc.display.shading.color_type = 'SINGLE'
    sc.display.shading.single_color = (1, 1, 1)
    sc.display.shading.background_type = 'VIEWPORT' if False else sc.display.shading.background_type
    sc.world = bpy.data.worlds.new("w"); sc.world.color = (0, 0, 0)
    sc.render.resolution_x = sc.render.resolution_y = size_px
    sc.render.film_transparent = True
    cu = bpy.data.curves.new("t", 'FONT'); cu.body = txt; cu.align_x = 'CENTER'; cu.align_y = 'CENTER'
    cu.size = font_scale
    ob = bpy.data.objects.new("t", cu); sc.collection.objects.link(ob)
    cam = bpy.data.objects.new("c", bpy.data.cameras.new("c")); sc.collection.objects.link(cam)
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = 1.2; cam.location = (0, 0, 5); sc.camera = cam
    path = os.path.join(OUT, "_txt.png")
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True, scene=sc.name)
    im = bpy.data.images.load(path)
    a = np.array(im.pixels[:]).reshape(size_px, size_px, 4)[::-1, :, 3]
    bpy.data.images.remove(im); bpy.data.scenes.remove(sc)
    os.remove(path)
    return a

_text_mask_blender = text_mask

def text_mask(txt, size_px, font_scale=1.0):
    """Text coverage mask. Uses PIL with a bold sans font when available (cloud bpy has no GPU for the
    Workbench render); falls back to the Blender text render on a desktop Blender."""
    try:
        from PIL import Image, ImageDraw, ImageFont
        for f in ("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", "C:/Windows/Fonts/arialbd.ttf",
                  "/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf"):
            if os.path.exists(f):
                break
        else:
            raise ImportError
        im = Image.new("L", (size_px, size_px), 0)
        d = ImageDraw.Draw(im)
        pt = int(size_px * font_scale / 1.2 * 1.35)
        font = ImageFont.truetype(f, pt)
        bb = d.textbbox((0, 0), txt, font=font)
        d.text(((size_px - (bb[2] - bb[0])) / 2 - bb[0], (size_px - (bb[3] - bb[1])) / 2 - bb[1]), txt, fill=255, font=font)
        return np.array(im, dtype=np.float64) / 255.0
    except ImportError:
        return _text_mask_blender(txt, size_px, font_scale)

def stamp(dst, mask, cx, cy, w, h):
    """Paste mask (resampled nearest to w x h px) into dst at centre (cx, cy) px; returns coverage array."""
    H, W = dst.shape[:2]
    cov = np.zeros((H, W))
    ys = (np.arange(h) * mask.shape[0] / h).astype(int)
    xs = (np.arange(w) * mask.shape[1] / w).astype(int)
    m = mask[ys][:, xs]
    y0, x0 = int(cy - h / 2), int(cx - w / 2)
    cov[y0:y0 + h, x0:x0 + w] = m[: max(0, min(h, H - y0)), : max(0, min(w, W - x0))]
    return cov

# ------------------------------------------------------------------ 1. painted aluminium (tile 7.2 m)
def paint_set(name, base_rgb, N=1024, tile=7.2, seams=True, rough0=0.55):
    ppu = N / tile
    yy, xx = np.mgrid[0:N, 0:N] / ppu
    blot = fbm((N, N), (3, 3), 5)
    # per-plate tint
    pid = (np.floor(xx / 3.6) + np.floor(yy / 2.4) * 2).astype(int)
    tint = np.clip(rng.normal(0, 0.024, 64), -0.04, 0.04)[pid % 64]      # critic 1: plates read as tiles
    alb = np.ones((N, N, 3)) * srgb(base_rgb)
    alb *= (1 + (blot - 0.5) * 0.13 + tint)[..., None]        # critic 1: mid-scale tone that survives RTS range
    # faint vertical streaks (weather), mostly downward
    st = blur(rng.random((N, N)) ** 6, 1, axis=1)
    st = blur(st, 40, axis=0) * fbm((N, N), (2, 6), 3)
    alb *= (1 - np.clip(st * 14, 0, 0.2))[..., None]          # critic 1: paint read as flat plastic
    h = (blot - 0.5) * 0.12
    if seams:
        sm = np.maximum(line_mask(xx, 3.6, 2.0, ppu), line_mask(yy, 2.4, 2.0, ppu))
        h -= sm * 0.1                                      # shallow weld groove (raised seams caught the light)
        # dishing between frames ("hungry horse"), very low amplitude
        dn = dents(xx, yy, 1.2, 0.8, fbm((N, N), (6, 6), 3), amp=0.4 * ppu / 70, seed=7)   # critic 1 (jd1): read flat; refs show strong oil-canning
        h += dn
        alb *= (1 + dn * 0.03 / (0.4 * ppu / 70))[..., None]
        alb *= (1 - sm * 0.035)[..., None]
    # orange-peel fine grain
    h += fbm((N, N), (64, 64), 2) * 0.06
    nrm = normal_from_height(h, 2.5)
    rough = rough0 + (blot - 0.5) * 0.12 + np.clip(st * 3, 0, 0.12)
    save(name + "_albedo", alb)
    save(name + "_normal", nrm, srgb=False)
    save(name + "_orm", orm(rough), srgb=False)




# Type 056A colours (spec 7): cool light grey, kept under the in-game clip point (~160-165 sRGB sunlit)
HULL = (150, 154, 157)
paint_set("paint", HULL)
paint_set("bulkhead", (96, 100, 105), N=512, seams=False)   # aft bulkhead a shade darker (critic 1, ref3)
paint_set("paintfit", (144, 150, 154), N=512, tile=2.4, seams=False)
paint_set("radome", (188, 190, 188), N=512, tile=4.0, seams=False, rough0=0.4)
paint_set("array", (186, 189, 187), N=512, tile=1.6, seams=False, rough0=0.36)   # critic 2: distinctly lighter off-white panel   # a shade lighter, smoother than the wall
N = 512; ppu = N / 1.6
yy, xx = np.mgrid[0:N, 0:N] / ppu
lat = np.maximum(line_mask(xx, 0.5, 0.8, ppu), line_mask(yy, 0.5, 0.8, ppu))
save("array_normal", normal_from_height(lat * 0.25 + fbm((N, N), (32, 32), 2) * 0.08, 1.5), srgb=False)
# boat bay shutters flush with the plating: slats only in the normal map (0.1 m pitch), faint joint shadow
paint_set("slathull", HULL, N=512, tile=2.4, seams=False, rough0=0.5)
N = 512; ppu = N / 2.4
yy, xx = np.mgrid[0:N, 0:N] / ppu
slat = np.sin(((yy / 0.1) % 1.0) * math.pi) ** 0.6
save("slathull_normal", normal_from_height(slat * 0.9 + fbm((N, N), (32, 32), 2) * 0.05, 1.6), srgb=False)
_a = np.ones((N, N, 3)) * srgb(HULL) * (1 + (fbm((N, N), (4, 4), 4) - 0.5) * 0.04)[..., None]
_a *= (1 - line_mask(yy, 0.1, 1.2, ppu) * 0.12)[..., None]
save("slathull_albedo", _a)
# funnel tray: brown heat-stained plate with soot (spec 5)
N = 512; ppu = N / 2.4
blot = fbm((N, N), (4, 4), 5); soot = fbm((N, N), (8, 8), 4)
_a = np.ones((N, N, 3)) * srgb((96, 70, 48)) * (0.8 + 0.4 * blot)[..., None]
_a = _a * (1 - np.clip(soot - 0.45, 0, 1)[..., None] * 1.2)
save("funneltop_albedo", _a); save("funneltop_normal", normal_from_height(blot * 0.3, 2.0), srgb=False)
save("funneltop_orm", orm(0.8 + 0.1 * soot, 0.1), srgb=False)

# roll-up curtains: flat panels, slats (0.1 m) only in the normal map (moire at range otherwise), a little darker
N = 512; ppu = N / 2.4
yy, xx = np.mgrid[0:N, 0:N] / ppu
_s = np.sin(((yy / 0.1) % 1.0) * math.pi) ** 0.6
save("slat_normal", normal_from_height(_s * 0.9 + fbm((N, N), (32, 32), 2) * 0.05, 1.6), srgb=False)
_a = np.ones((N, N, 3)) * srgb((128, 134, 140)) * (1 + (fbm((N, N), (4, 4), 4) - 0.5) * 0.04)[..., None]
_a *= (1 - line_mask(yy, 0.1, 1.2, ppu) * 0.15)[..., None]
save("slat_albedo", _a)
save("slat_orm", orm(np.full((N, N), 0.5)), srgb=False)


# funnel black top third: matt soot, rust runs, heat-greyed patches (spec 7, ref4)
N = 512; ppu = N / 3.0
yy, xx = np.mgrid[0:N, 0:N] / ppu
blot = fbm((N, N), (4, 4), 5)
_a = np.ones((N, N, 3)) * srgb((34, 34, 36)) * (0.85 + 0.3 * blot)[..., None]
runs = blur(blur((rng.random((N, N)) > 0.9985).astype(float), 1, axis=1), 60, axis=0) * fbm((N, N), (2, 12), 3)
runs = np.clip(runs * 60, 0, 1)
_a = _a * (1 - runs[..., None] * 0.6) + runs[..., None] * 0.6 * srgb((112, 62, 36))
grey = np.clip(fbm((N, N), (3, 3), 4) - 0.62, 0, 1) * 2.5
_a = _a * (1 - grey[..., None] * 0.35) + grey[..., None] * 0.35 * srgb((80, 80, 80))
sm = np.maximum(line_mask(xx, 1.5, 1.5, ppu), line_mask(yy, 1.0, 1.5, ppu))
save("funnelblack_albedo", _a)
save("funnelblack_normal", normal_from_height(blot * 0.15 - sm * 0.2 + fbm((N, N), (48, 48), 2) * 0.05, 2.0), srgb=False)
save("funnelblack_orm", orm(0.8 + 0.1 * blot - runs * 0.1), srgb=False)
# white slatted roller shutter (boat bays): 95 mm slats in the normal map, dirt in the grooves
N = 512; ppu = N / 2.4
yy, xx = np.mgrid[0:N, 0:N] / ppu
_s = np.sin(((yy / 0.095) % 1.0) * math.pi) ** 0.6
groove = line_mask(yy, 0.095, 1.3, ppu)
_a = np.ones((N, N, 3)) * srgb((206, 208, 204)) * (1 + (fbm((N, N), (4, 4), 4) - 0.5) * 0.05)[..., None]
_a *= (1 - groove * 0.22 * (0.6 + 0.8 * fbm((N, N), (2, 16), 3)))[..., None]
save("shutterwhite_albedo", _a); save("shutterwhite_normal", normal_from_height(_s, 1.8), srgb=False)
save("shutterwhite_orm", orm(0.45 + groove * 0.2), srgb=False)
# perforated mesh grille: dark holes on a grey plate (tile 0.6 m, 25 mm holes at 40 mm pitch)
N = 512; ppu = N / 0.6
yy, xx = np.mgrid[0:N, 0:N] / ppu
d = np.hypot(((xx + 0.02) % 0.04) - 0.02, ((yy + 0.02) % 0.04) - 0.02)
hole = np.clip((0.0125 - d) * ppu * 0.8, 0, 1)
_a = np.ones((N, N, 3)) * srgb((128, 132, 135)) * (1 - hole[..., None] * 0.82)
save("grille_albedo", _a); save("grille_normal", normal_from_height(-hole * 1.0, 2.0), srgb=False)
save("grille_orm", orm(0.55 + hole * 0.4, 0.3), srgb=False)


def nonskid(H, W, ppu, base=(62, 64, 66), lanes=True, pj_k=1.0):
    yy, xx = np.mgrid[0:H, 0:W] / ppu
    grit = fbm((H, W), (max(8, int(H / 4)), max(8, int(W / 4))), 2)
    blot = fbm((H, W), (4, 4), 5)
    alb = np.ones((H, W, 3)) * srgb(base)
    alb *= (1 + (blot - 0.5) * 0.05 + (grit - 0.5) * 0.08)[..., None]
    if lanes:
        lane = (np.floor(xx / 0.9) % 2) * 0.03 + (fbm((H, W), (2, 24), 3) - 0.5) * 0.04
        alb *= (1 + lane)[..., None]
    pj = np.maximum(line_mask(xx, 2.4, 1.0, ppu), line_mask(yy, 6.0, 1.0, ppu))
    alb *= (1 - pj * 0.08 * pj_k)[..., None]
    h = grit * 0.35 - pj * 0.6 * pj_k
    rough = 0.88 - np.clip((blot - 0.6) * 0.8, 0, 0.2)
    return alb, h, rough, xx, yy


DECK = (62, 64, 74)            # dark blue-grey (spec 7); Luyang critic 2: decks ~0.4x the side brightness
N = 1024; ppu = N / 4.8
alb, h, rough, _, _ = nonskid(N, N, ppu, base=DECK)
save("deck_albedo", alb); save("deck_normal", normal_from_height(h, 3.0), srgb=False); save("deck_orm", orm(rough), srgb=False)
alb, h, rough, _, _ = nonskid(512, 512, 512 / 4.8, base=(120, 122, 124), lanes=False)
save("decklight_albedo", alb); save("decklight_normal", normal_from_height(h, 3.0), srgb=False); save("decklight_orm", orm(rough), srgb=False)


def paint_marks(alb, rough, mk, rgb):
    chip = fbm(mk.shape, (96, 96), 3)
    v = mk * np.clip(0.85 + (chip - 0.5) * 0.8, 0, 1)
    alb[:] = alb * (1 - v[..., None]) + v[..., None] * srgb(rgb)
    rough[:] = rough * (1 - v) + v * 0.8


import sys as _s
_s.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from jdlib import hb_de, BULKHEAD

ORA = (214, 108, 40)
WHT = (215, 215, 210)
# ------------------------------------------------------------------ foredeck unique map: u = x (-5..5), v = y (23..44.6)
FY0, FY1, FX = 23.0, 44.6, 5.0
W, H = 512, 1106
ppu = W / (2 * FX)
alb, h, rough, xx, yy = nonskid(H, W, ppu, base=DECK)
X = xx - FX; Y = FY1 - yy
for xc, yc, rr in ((-0.6, 34.5, 1.4), (-0.3, 37.6, 0.9), (0.0, 41.2, 1.0)):    # rust stains round capstan, stopper, deck pipe
    r = np.clip(1 - np.hypot(X - xc, (Y - yc) * 0.7) / rr, 0, 1) * fbm(X.shape, (40, 40), 3)
    alb = alb * (1 - r[..., None] * 0.4) + r[..., None] * 0.4 * srgb((110, 66, 40))
walk = np.clip(1 - np.abs(np.abs(X) - 2.0) / 0.6, 0, 1) * (Y < 30) * 0.5
paint_marks(alb, rough, blur((np.abs(np.hypot(X, Y - 28.0) - 3.1) < 0.15).astype(float), 1), (217, 162, 30))   # gun swing circle (ref10)                   # worn walk paths to the gun
alb *= (1 + walk[..., None] * 0.08); rough -= walk * 0.08
save("foredeck_albedo", alb); save("foredeck_normal", normal_from_height(h, 3.0), srgb=False); save("foredeck_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ flight deck unique map: u = x (-5.5..5.5), v = y (FD0 .. -44.6)
FD0, FD1 = BULKHEAD + 0.4, -44.6
W, H = 1024, int(1024 * (FD0 - FD1) / 11.0)
ppu = W / 11.0
alb, h, rough, xx, yy = nonskid(H, W, ppu, base=(64, 66, 76), lanes=False, pj_k=0.4)
X = xx - 5.5; Y = FD0 - yy
hb = np.array([hb_de(y) for y in np.linspace(FD0, FD1, H)])[:, None]
SPY = -36.0
r = np.hypot(X, Y - SPY)
soot = np.clip(1 - np.abs(r - 2.0) / 2.0, 0, 1) * fbm(X.shape, (6, 40), 4)          # tyre and exhaust soot round the spot
alb *= (1 - soot * 0.12)[..., None]
mk = np.abs(r - 2.85) < 0.15                                                         # landing circle, 6.0 m outside diameter
mk |= (np.abs(X) < 0.15) & (Y > SPY + 2.85) & (Y < -25.0)                            # centreline forward of the circle
mk |= (np.abs(Y + 28.5) < 0.15) & (np.abs(X) < hb - 0.5)                             # athwartships line (the cross, ref1)
for k in range(8):                                                                   # row of 8 cross ticks at Y -40.2
    xc = -3.5 + k * 1.0
    mk |= ((np.abs(Y + 40.2) < 0.06) & (np.abs(X - xc) < 0.25)) | ((np.abs(X - xc) < 0.06) & (np.abs(Y + 40.2) < 0.25))
mk &= np.abs(X) < hb - 0.3
paint_marks(alb, rough, blur(mk.astype(float), 1), WHT)
td = np.hypot(((X + 1.0) % 2.0) - 1.0, ((Y + 1.0) % 2.0) - 1.0)                    # tie-down grid, 2 m
cup = np.clip((0.06 - td) * ppu, 0, 1)
alb = alb * (1 - cup[..., None] * 0.6) + cup[..., None] * 0.6 * srgb((34, 36, 40)); h -= cup * 1.5
oil = np.clip(fbm((H, W), (10, 10), 4) - 0.68, 0, 1) * 3 * np.clip(1 - r / 5, 0, 1)
alb *= (1 - oil[..., None] * 0.3)
save("flightdeck_albedo", alb); save("flightdeck_normal", normal_from_height(h, 3.0), srgb=False); save("flightdeck_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ hull sides: two rows (top = port, bow at left; bottom = starboard, bow at right)
YS, YB = -44.6, 44.6
L = YB - YS
ZT, ZB = 8.6, -4.2
W, H = 6144, 768
ppu_u = W / L; ppu_v = H / (ZT - ZB)
BOOT = 0.3


def side(starboard):
    vv, uu = np.mgrid[0:H, 0:W]
    z = ZT - vv / ppu_v
    y = (YS + uu / ppu_u) if starboard else (YB - uu / ppu_u)
    blot = fbm((H, W), (4, 40), 5)
    alb = np.ones((H, W, 3)) * srgb(HULL) * (1 + (blot - 0.5) * 0.07)[..., None]
    # strakes 2.4 m high, plates 6 m long; shallow weld grooves; dishing between 0.6 m frames (spec 7, refs show it strongly)
    sm = np.maximum(line_mask(y, 6.0, 1.2, ppu_u), line_mask(z - 0.6, 2.4, 1.2, ppu_v) * (z > BOOT + 0.2))
    dish = (np.cos(y / 0.6 * math.pi) * 0.5 + 0.5) * (np.cos((z - 0.6) / 2.4 * math.pi * 2) * 0.5 + 0.5)
    dn = dents(y, z - 0.6, 1.2, 0.8, fbm((H, W), (6, 60), 3), amp=0.4, seed=11 + int(starboard)) * (z > BOOT + 0.2)
    h = -sm * 0.1 + dn + (fbm((H, W), (6, 60), 3) - 0.5) * 0.08       # critic 1 (jd1): oil-canning was invisible (slope < 1 deg)
    alb *= (1 + dn * 0.03 / 0.4)[..., None]
    alb *= (1 - sm * 0.035)[..., None]
    pid = (np.floor(y / 6.0) * 13 + np.floor((z - 0.6) / 2.4)).astype(int)
    alb *= (1 + np.clip(rng.normal(0, 0.022, 4096), -0.04, 0.04)[pid % 4096])[..., None]
    rec = np.zeros((H, W)); wet = np.zeros((H, W))
    drip = fbm((H, W), (8, 400), 3)
    for yc in (-40.0, -32.0, -25.0, -14.0, -6.0, 4.0, 11.0, 30.0, 36.0):                  # scuppers with faint weeps
        zc = deck_z(yc) - 0.15 if not (-22.5 < yc < -8.5) else 5.15
        rec = np.maximum(rec, (((y - yc) / 0.18) ** 2 + ((z - zc) / 0.1) ** 2 < 1).astype(float))
        core = np.clip(1 - np.abs(y - yc) / 0.16, 0, 1) * (z < zc) * (z > zc - 2.6) * np.clip(1 - (zc - z) / 2.6, 0, 1)
        wet = np.maximum(wet, core * (0.5 + 0.5 * drip))
    for yc, zt_ in ((39.0, 4.9), (33.5, 4.5), (29.5, 4.3), (-2.5, 6.5), (-38.5, 4.4), (-44.0, 3.3), (-20.5, 5.6)):
        core = np.clip(1 - np.abs(y - yc) / 0.25, 0, 1) * (z < zt_ - 0.2) * (z > BOOT + 0.3) * np.clip(1 - (zt_ - z) / 3.0, 0, 1)
        wet = np.maximum(wet, core * (0.7 + 0.3 * drip))                                    # rust weeps under chocks, flap
    alb = alb * (1 - wet[..., None] * 0.22) + wet[..., None] * 0.22 * srgb((120, 88, 64))
    low = np.clip((2.4 - z) / 1.2, 0, 1) * (z > BOOT) * (0.85 + 0.3 * fbm((H, W), (3, 60), 4))   # spray grime low down
    alb *= (1 - low * 0.12)[..., None]
    stk = blur(rng.random((H, W)) ** 8, 1, axis=1)                       # thin vertical salt / weather streaks
    stk = blur(stk, 24, axis=0) * fbm((H, W), (2, 80), 3) * (z > BOOT + 0.3)
    alb *= (1 - np.clip(stk * 16, 0, 0.14))[..., None]
    alb = alb * (1 - rec[..., None]) + rec[..., None] * srgb((30, 32, 34))
    h = h - rec * 2.0
    red = (z <= BOOT).astype(float)
    alb = alb * (1 - red[..., None]) + red[..., None] * srgb((140, 34, 32)) * (1 + (blot - 0.5) * 0.1)[..., None]
    scuff = np.clip(1 - (BOOT - z) / 0.3, 0, 1) * red * (0.5 + 0.5 * fbm((H, W), (3, 90), 4))   # darker scuffed band under the line
    alb *= (1 - scuff[..., None] * 0.25)
    haze = np.clip((-1.5 - z) / 2.0, 0, 1) * fbm((H, W), (3, 30), 4)                          # light fouling haze low down
    alb = alb * (1 - haze[..., None] * 0.25) + haze[..., None] * 0.25 * srgb((96, 84, 70))
    rough = 0.55 + (blot - 0.5) * 0.08 + wet * 0.08
    rough = rough * (1 - red) + red * 0.72
    for yc in (40.5, -1.0, -43.4):                                                  # draught marks (black on red/grey)
        for k in range(8):
            tick = ((np.abs(y - yc) < 0.12) & (np.abs(z - (0.0 - k * 0.5)) < 0.06)).astype(float)
            alb = alb * (1 - tick[..., None]) + tick[..., None] * srgb((215, 215, 210))
    # hull numbers come from the ship registry as runtime decals (ships/markings/)
    return alb, h, rough


from jdlib import deck_z
P = side(False); S_ = side(True)
alb = np.concatenate([P[0], S_[0]], 0); h = np.concatenate([P[1], S_[1]], 0); rough = np.concatenate([P[2], S_[2]], 0)
save("hull_albedo", alb); save("hull_normal", normal_from_height(h, 2.0), srgb=False); save("hull_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ transom: u = x (viewer's left = starboard), v = z (-1.2 .. 5.4)
W, H = 1024, 616
ppu = W / 11.0
vv, uu = np.mgrid[0:H, 0:W]
X = 5.5 - uu / ppu; Z = 5.4 - vv / ppu
blot = fbm((H, W), (4, 16), 4)
alb = np.ones((H, W, 3)) * srgb(HULL) * (1 + (blot - 0.5) * 0.03)[..., None]
h = np.zeros((H, W))
sm = np.maximum(line_mask(X, 2.4, 1.2, ppu), line_mask(Z - 0.6, 2.4, 1.2, ppu) * (Z > 0.5))
h -= sm * 0.1; alb *= (1 - sm * 0.03)[..., None]
_dn = dents(X, Z - 0.6, 1.2, 0.8, fbm((H, W), (6, 12), 3), amp=0.4 * ppu / 70, seed=23) * (Z > BOOT + 0.2)   # same plating as the sides (critic 2)
h += _dn; alb *= (1 + _dn * 0.03 / (0.4 * ppu / 70))[..., None]
for cx in (-1.75,):                                                                    # frame round the VDS opening
    fr = ((np.abs(np.abs(X - cx) - 0.9) < 0.05) & (np.abs(Z - 3.0) < 1.65)) | ((np.abs(np.abs(Z - 3.0) - 1.65) < 0.05) & (np.abs(X - cx) < 0.9))
    h += fr * 1.0; alb *= (1 - fr * 0.25)[..., None]
for k in range(9):                                                                     # draught marks on the centreline
    tick = (np.abs(X - 0.6) < 0.1) & (np.abs(Z - (0.3 - k * 0.2)) < 0.04)
    alb = alb * (1 - tick[..., None]) + tick[..., None] * srgb((25, 25, 25))
for cx, cz in ((-3.6, 3.0), (-0.3, 4.0)):
    wet = np.clip(1 - np.abs(X - cx) / 0.22, 0, 1) * (Z < cz - 0.2) * (Z > cz - 2.4)
    alb = alb * (1 - wet[..., None] * 0.25) + wet[..., None] * 0.25 * srgb((110, 72, 50))
red = (Z <= BOOT).astype(float)
alb = alb * (1 - red[..., None]) + red[..., None] * srgb((140, 34, 32))
rough = 0.55 + (blot - 0.5) * 0.1
save("transom_albedo", alb); save("transom_normal", normal_from_height(h, 3.0), srgb=False); save("transom_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ hangar walls: off-white, frame shadows
N = 512
vv, uu = np.mgrid[0:N, 0:N] / N
alb = np.ones((N, N, 3)) * srgb((150, 153, 150)) * (1 + (fbm((N, N), (8, 8), 4) - 0.5) * 0.06)[..., None]   # critic 1: read as outside
pj = np.maximum(line_mask(uu * 2.4, 1.2, 1.0, N / 2.4), line_mask(vv * 2.4, 2.4, 1.0, N / 2.4))
alb *= (1 - pj * 0.1)[..., None]
save("hangarwall_albedo", alb); save("hangarwall_normal", normal_from_height(pj * 0.5, 2.0), srgb=False); save("hangarwall_orm", orm(np.full((N, N), 0.6)), srgb=False)

# ------------------------------------------------------------------ glass, louvres, canvas
N = 128
vv, uu = np.mgrid[0:N, 0:N] / N
alb = np.ones((N, N, 3)) * srgb((20, 30, 36)) * (1 + (1 - vv)[..., None] * 0.35)
save("glass_albedo", alb); save("glass_normal", normal_from_height(np.zeros((N, N)), 1.0), srgb=False); save("glass_orm", orm(np.full((N, N), 0.1)), srgb=False)
N = 256
vv, uu = np.mgrid[0:N, 0:N] / N
sl = (vv * 6) % 1.0
h = np.where(sl < 0.75, sl / 0.75, (1 - sl) / 0.25)
alb = np.ones((N, N, 3)) * srgb((104, 110, 114)) * (0.62 + 0.5 * h)[..., None]   # grilles in the wall paint, shadowed slots
save("louvre_albedo", alb); save("louvredark_albedo", np.ones((N, N, 3)) * srgb((30, 30, 32)) * (0.55 + 0.6 * h)[..., None])   # critic 1: funnel-top louvres are black-on-black (ref4)
save("louvre_normal", normal_from_height(h, 6.0), srgb=False); save("louvre_orm", orm(np.full((N, N), 0.6), 0.3), srgb=False)
N = 256
grid = np.maximum(line_mask(np.mgrid[0:N, 0:N][1] / N, 1 / 8, 3.0, N), line_mask(np.mgrid[0:N, 0:N][0] / N, 1 / 8, 3.0, N))
save("net_albedo", np.ones((N, N, 3)) * srgb((140, 144, 146)), alpha=grid)
save("net_orm", orm(np.full((N, N), 0.6), 0.3), srgb=False)
print("TEXGEN DONE")
