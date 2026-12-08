# Generates the Type 052D Luyang III texture sets (albedo / normal / ORM) with numpy inside Blender; helpers from tools/blender/ddg51/texgen.py.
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
    tint = np.clip(rng.normal(0, 0.016, 64), -0.028, 0.028)[pid % 64]      # critic 1: plates read as tiles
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
        h += (np.cos(xx / 0.6 * math.pi) * 0.5 + 0.5) * 0.05
        alb *= (1 - sm * 0.035)[..., None]
    # orange-peel fine grain
    h += fbm((N, N), (64, 64), 2) * 0.06
    nrm = normal_from_height(h, 2.5)
    rough = rough0 + (blot - 0.5) * 0.12 + np.clip(st * 3, 0, 0.12)
    save(name + "_albedo", alb)
    save(name + "_normal", nrm, srgb=False)
    save(name + "_orm", orm(rough), srgb=False)




# Type 052D colours (spec 5): light blue-grey, kept under the in-game clip point (~160-165 sRGB sunlit)
HULL = (160, 164, 164)            # critic 1: paler, a touch warmer (ref17), still under the clip point
paint_set("paint", HULL)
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


DECK = (60, 64, 70)            # critic 2: decks read too light against the pale sides (ref11, ref17)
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
from lylib import hb_de, HANGAR_FACE

ORA = (214, 108, 40)
WHT = (215, 215, 210)
# ------------------------------------------------------------------ foredeck unique map: u = x (-9..9), v = y (33..79)
FY0, FY1, FX = 33.0, 79.0, 9.0
W, H = 1024, 2616
ppu = W / (2 * FX)
alb, h, rough, xx, yy = nonskid(H, W, ppu, base=DECK)
X = xx - FX; Y = FY1 - yy
mk = np.abs(np.hypot(X, Y - 49.5) - 4.0) < 0.1                                     # gun ring (spec 1.3)
paint_marks(alb, rough, blur(mk.astype(float), 1), WHT)
# rust weeps from the chain pipes and fairleads
for xc, yc in ((-0.43, 69.5), (0.43, 69.5)):
    r = np.clip(1 - np.hypot(X - xc, (Y - yc) * 0.5) / 0.9, 0, 1) * fbm(X.shape, (40, 40), 3)
    alb = alb * (1 - r[..., None] * 0.35) + r[..., None] * 0.35 * srgb((110, 70, 45))
save("foredeck_albedo", alb); save("foredeck_normal", normal_from_height(h, 3.0), srgb=False); save("foredeck_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ flight deck unique map: u = x (-9..9), v = y (FD0 .. -78.6)
FD0, FD1 = HANGAR_FACE + 0.3, -78.6
W, H = 1024, int(1024 * (FD0 - FD1) / 18.0)
ppu = W / 18.0
alb, h, rough, xx, yy = nonskid(H, W, ppu, base=(66, 70, 76), lanes=False, pj_k=0.4)
X = xx - 9.0; Y = FD0 - yy
hb = np.array([hb_de(y) for y in np.linspace(FD0, FD1, H)])[:, None]
SPY = -68.3
r = np.hypot(X, Y - SPY)
soot = np.clip(1 - np.abs(r - 3.2) / 2.6, 0, 1) * fbm(X.shape, (6, 40), 4)         # tyre and exhaust soot round the spot
alb *= (1 - soot * 0.12)[..., None]
mk = (np.abs(r - 4.55) < 0.2) | (np.abs(r - 2.55) < 0.2)                         # landing circle, two rings (spec 3)
inset = hb - 0.9
mk |= (np.abs(np.abs(X) - inset) < 0.15) & (Y < FD0 - 3.5) & (Y > -77.4)          # perimeter line, open toward the hangar
mk |= (np.abs(Y + 77.4) < 0.15) & (np.abs(X) < inset)
cl = (np.abs(X) < 0.15) & (Y < FD0 - 0.5) & (Y > -77.4) & ~((r < 5.3) & (r > 1.9))  # line-up line broken through the rings
mk |= cl
for yt in np.arange(SPY - 6.0, -77.0, -2.0):                                      # T ticks aft of the circle
    mk |= (np.abs(Y - yt) < 0.12) & (np.abs(X) < 0.7)
for s_ in (-1, 1):
    mk |= (np.abs(Y - SPY) < 0.15) & (np.abs(X - s_ * 6.0) < 0.9)                 # athwartships ticks either side of the circle
mk |= (np.abs(Y + 62.0) < 0.15) & (np.abs(X) < inset)                             # athwartships line forward of the circle
mk &= np.abs(X) < hb - 0.4
mk &= ~((X < -2.0) & (X > -7.0) & (Y < -74.0) & (Y > -77.2))                      # deck number area stays clear (decal)
paint_marks(alb, rough, blur(mk.astype(float), 1), WHT)
td = np.hypot(((X + 1.0) % 2.0) - 1.0, ((Y + 1.0) % 2.0) - 1.0)                    # tie-down grid, 2 m (ref12)
cup = np.clip((0.07 - td) * ppu, 0, 1)
alb = alb * (1 - cup[..., None] * 0.6) + cup[..., None] * 0.6 * srgb((34, 36, 40)); h -= cup * 1.5
scuff = np.clip(blur(blur((rng.random((H, W)) > 0.9996).astype(float), 25, axis=0), 2, axis=1) * 30, 0, 1) * 0.25
alb *= (1 - scuff[..., None] * 0.5)
oil = np.clip(fbm((H, W), (10, 10), 4) - 0.68, 0, 1) * 3 * np.clip(1 - r / 6, 0, 1)
alb *= (1 - oil[..., None] * 0.3)
save("flightdeck_albedo", alb); save("flightdeck_normal", normal_from_height(h, 3.0), srgb=False); save("flightdeck_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ hull sides: two rows (top = port, bow at left; bottom = starboard, bow at right)
YS, YB = -78.6, 78.6
L = YB - YS
ZT, ZB = 9.0, -6.2
W, H = 8192, 1024
ppu_u = W / L; ppu_v = H / (ZT - ZB)


def side(starboard):
    vv, uu = np.mgrid[0:H, 0:W]
    z = ZT - vv / ppu_v
    y = (YS + uu / ppu_u) if starboard else (YB - uu / ppu_u)
    blot = fbm((H, W), (4, 40), 5)
    alb = np.ones((H, W, 3)) * srgb(HULL) * (1 + (blot - 0.5) * 0.07)[..., None]     # critic 1: was a flat single tone
    sm = np.maximum(line_mask(y, 2.4 * 2, 1.2, ppu_u), line_mask(z - 0.9, 2.0, 1.2, ppu_v) * (z > 1.0))
    h = -sm * 0.1 + (np.cos(y / 1.2 * math.pi) * 0.5 + 0.5) * 0.04 * (z > 1.0)
    alb *= (1 - sm * 0.035)[..., None]
    pid = (np.floor(y / 4.8) * 13 + np.floor((z - 0.9) / 2.0)).astype(int)
    alb *= (1 + np.clip(rng.normal(0, 0.016, 4096), -0.03, 0.03)[pid % 4096])[..., None]
    rec = np.zeros((H, W)); wet = np.zeros((H, W))
    drip = fbm((H, W), (8, 400), 3)
    for yc in (-74.0, -62.0, -30.0, -20.0, -10.0, 0.0, 10.0, 20.0, 44.0, 58.0):     # scuppers with faint weeps
        zc = 8.4 if -36 < yc < 32 else 6.4
        rec = np.maximum(rec, (((y - yc) / 0.2) ** 2 + ((z - zc) / 0.12) ** 2 < 1).astype(float))
        core = np.clip(1 - np.abs(y - yc) / 0.18, 0, 1) * (z < zc) * (z > zc - 3.0) * np.clip(1 - (zc - z) / 3.0, 0, 1)
        wet = np.maximum(wet, core * (0.5 + 0.5 * drip))
    for yc in (69.3, 64.8, 51.4, -10.8, -75.8):                                     # rust streaks under the hawses and fairleads
        zt_ = 3.3 if yc == 69.3 else (7.2 if yc > 0 else (7.8 if yc > -20 else 2.6))
        core = np.clip(1 - np.abs(y - yc) / 0.3, 0, 1) * (z < zt_) * (z > 0.6) * np.clip(1 - (zt_ - z) / 3.6, 0, 1)
        wet = np.maximum(wet, core * (0.7 + 0.3 * drip))
    alb = alb * (1 - wet[..., None] * 0.2) + wet[..., None] * 0.2 * srgb((120, 92, 70))
    # the hull just above the boot reads a shade darker (spray, grime) reads a shade darker (spray, grime) than the near-white upper side
    low = np.clip((3.8 - z) / 1.2, 0, 1) * (z > 0.5) * (0.85 + 0.3 * fbm((H, W), (3, 60), 4))
    alb *= (1 - low * 0.14)[..., None]
    stk = blur(rng.random((H, W)) ** 8, 1, axis=1)                       # thin vertical weather streaks
    stk = blur(stk, 30, axis=0) * fbm((H, W), (2, 80), 3) * (z > 0.6)
    alb *= (1 - np.clip(stk * 16, 0, 0.16))[..., None]       # critic 2: weathering invisible at RTS
    alb = alb * (1 - rec[..., None]) + rec[..., None] * srgb((30, 32, 34))
    h = h - rec * 2.0
    band = np.clip(1 - np.abs(z - 0.55) / 0.3, 0, 1) * (0.5 + 0.5 * fbm((H, W), (3, 90), 4))  # rusty speckled band at the line
    red = (z <= 0.5).astype(float)
    alb = alb * (1 - red[..., None]) + red[..., None] * srgb((118, 32, 30)) * (1 + (blot - 0.5) * 0.1)[..., None]
    alb = alb * (1 - band[..., None] * 0.35) + band[..., None] * 0.35 * srgb((112, 70, 52))
    rough = 0.55 + (blot - 0.5) * 0.08 + wet * 0.08
    rough = rough * (1 - red) + red * 0.75
    for yc in (59.0, -5.0, -56.0):                                                  # draught marks
        for k in range(7):
            tick = ((np.abs(y - yc) < 0.15) & (np.abs(z - (-0.5 - k * 0.8)) < 0.08)).astype(float)
            alb = alb * (1 - tick[..., None]) + tick[..., None] * srgb((215, 215, 210))
    # hull numbers come from the ship registry as runtime decals (ships/markings/)
    return alb, h, rough


P = side(False); S_ = side(True)
alb = np.concatenate([P[0], S_[0]], 0); h = np.concatenate([P[1], S_[1]], 0); rough = np.concatenate([P[2], S_[2]], 0)
save("hull_albedo", alb); save("hull_normal", normal_from_height(h, 2.0), srgb=False); save("hull_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ transom: u = x (viewer's left = starboard), v = z (-0.9 .. 5.6)
W, H = 1024, 416
ppu = W / 16.0
vv, uu = np.mgrid[0:H, 0:W]
X = 8.0 - uu / ppu; Z = 5.6 - vv / ppu
blot = fbm((H, W), (4, 16), 4)
alb = np.ones((H, W, 3)) * srgb(HULL) * (1 + (blot - 0.5) * 0.03)[..., None]
h = np.zeros((H, W))
sm = line_mask(X, 2.4, 1.2, ppu)
h -= sm * 0.1
# towed array door (X +1.5, Z 2.0 .. 4.9, 2.6 wide), two small doors, fairlead plates (spec 1.4, ref8)
for cx, cz, w, hh in ((1.5, 3.45, 2.6, 2.9), (-3.5, 3.95, 1.1, 1.3), (3.6, 3.9, 0.8, 1.2)):
    fr = ((np.abs(np.abs(X - cx) - w / 2) < 0.04) & (np.abs(Z - cz) < hh / 2)) | ((np.abs(np.abs(Z - cz) - hh / 2) < 0.04) & (np.abs(X - cx) < w / 2))
    h -= fr * 1.5; alb *= (1 - fr * 0.4)[..., None]
for cx in (0.9, 2.1):
    hg = (np.abs(X - cx) < 0.15) & (np.abs(Z - 4.95) < 0.08)
    alb = alb * (1 - hg[..., None]) + hg[..., None] * srgb((90, 94, 98)); h += hg * 1.0
for cx, cz in ((-3.6, 2.6), (3.3, 2.6)):
    rr = np.hypot(X - cx, Z - cz)
    ring = (rr < 0.35).astype(float)
    alb = alb * (1 - ring[..., None]) + ring[..., None] * srgb((28, 28, 30))
    wet = np.clip(1 - np.abs(X - cx) / 0.25, 0, 1) * (Z < cz) * (Z > cz - 2.0)
    alb = alb * (1 - wet[..., None] * 0.25) + wet[..., None] * 0.25 * srgb((110, 72, 50))
red = (Z <= 0.0).astype(float)
alb = alb * (1 - red[..., None]) + red[..., None] * srgb((118, 32, 30))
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
save("louvre_albedo", alb); save("louvre_normal", normal_from_height(h, 6.0), srgb=False); save("louvre_orm", orm(np.full((N, N), 0.6), 0.3), srgb=False)
N = 256
grid = np.maximum(line_mask(np.mgrid[0:N, 0:N][1] / N, 1 / 8, 3.0, N), line_mask(np.mgrid[0:N, 0:N][0] / N, 1 / 8, 3.0, N))
save("net_albedo", np.ones((N, N, 3)) * srgb((140, 144, 146)), alpha=grid)
save("net_orm", orm(np.full((N, N), 0.6), 0.3), srgb=False)
print("TEXGEN DONE")
