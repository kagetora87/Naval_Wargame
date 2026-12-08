# Generates the Type 071 Yuzhao texture sets (albedo / normal / ORM) with numpy inside Blender; helpers from tools/blender/ddg51/texgen.py.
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
    tint = np.clip(rng.normal(0, 0.01, 64), -0.018, 0.018)[pid % 64]      # critic 1: plates read as tiles
    alb = np.ones((N, N, 3)) * srgb(base_rgb)
    alb *= (1 + (blot - 0.5) * 0.08 + tint)[..., None]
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




# Type 071 colours (spec 10): pale neutral grey, kept under the in-game clip point (~165 sRGB sunlit)
HULL = (170, 173, 171)                 # critic 2: lighter and warmer (ref14), still under the clip point
paint_set("paint", HULL)
paint_set("paintfit", (152, 156, 159), N=512, tile=2.4, seams=False)
paint_set("radome", (205, 205, 200), N=512, tile=4.0, seams=False, rough0=0.45)
paint_set("gateout", HULL, N=512, tile=4.8, seams=True)
paint_set("gatein", (176, 179, 176), N=512, tile=2.4, seams=False, rough0=0.6)
paint_set("boathull", (176, 178, 172), N=256, tile=2.4, seams=False, rough0=0.45)

# roll-up curtains: flat panels, slats (0.1 m) only in the normal map (moire at range otherwise), a little darker
N = 512; ppu = N / 2.4
yy, xx = np.mgrid[0:N, 0:N] / ppu
_s = np.sin(((yy / 0.1) % 1.0) * math.pi) ** 0.6
save("slat_normal", normal_from_height(_s * 0.9 + fbm((N, N), (32, 32), 2) * 0.05, 1.6), srgb=False)
_a = np.ones((N, N, 3)) * srgb((140, 145, 148)) * (1 + (fbm((N, N), (4, 4), 4) - 0.5) * 0.04)[..., None]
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


DECK = (78, 80, 82)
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
from yzlib import HB_DE, HANGAR_FACE

ORA = (214, 108, 40)
WHT = (215, 215, 210)
# ------------------------------------------------------------------ foredeck unique map: u = x (-13.5..13.5), v = y (54..105)
FY0, FY1, FX = 54.0, 105.0, 13.5
W, H = 1024, 1934
ppu = W / (2 * FX)
alb, h, rough, xx, yy = nonskid(H, W, ppu, base=DECK)
X = xx - FX; Y = FY1 - yy
mk = np.zeros_like(X, dtype=bool)
for s in (-1, 1):                                                                 # decoy training rings (ref13 orange rings)
    mk |= np.abs(np.hypot(X - s * 10.6, Y - 67.0) - 1.9) < 0.08
paint_marks(alb, rough, blur(mk.astype(float), 1), ORA)
save("foredeck_albedo", alb); save("foredeck_normal", normal_from_height(h, 3.0), srgb=False); save("foredeck_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ flight deck unique map: u = x (-13.5..13.5), v = y (FD0 .. -105)
FD0, FD1 = HANGAR_FACE, -105.0
W, H = 1024, int(1024 * (FD0 - FD1) / 27.0)
ppu = W / 27.0
alb, h, rough, xx, yy = nonskid(H, W, ppu, base=(70, 72, 74), lanes=False, pj_k=0.4)   # critic 1: grid read as tiles
X = xx - 13.5; Y = FD0 - yy
hb = np.array([float(HB_DE(y)) for y in np.linspace(FD0, FD1, H)])[:, None]
mk = np.zeros_like(X, dtype=bool)
for sx, sy in ((-4.0, -53.7), (4.0, -89.0)):                                      # tyre and exhaust soot round the spots
    r = np.hypot(X - sx, Y - sy)
    soot = np.clip(1 - np.abs(r - 3.2) / 2.6, 0, 1) * fbm(X.shape, (6, 40), 4)
    alb *= (1 - soot * 0.12)[..., None]
for sx, sy in ((-4.0, -53.7), (4.0, -89.0)):                                      # spots (ref13): circle, diameter line, V
    r = np.hypot(X - sx, Y - sy)
    mk |= np.abs(r - 3.9) < 0.225
    mk |= (np.abs(X - sx) < 0.15) & (np.abs(Y - sy) < 3.9)
    for s in (-1, 1):
        t = np.clip(((X - sx) * s * 1.9 + (Y - sy) * 3.3) / (1.9 ** 2 + 3.3 ** 2), 0, 1)
        mk |= np.hypot(X - sx - s * 1.9 * t, Y - sy - 3.3 * t) < 0.15
neck = np.where(Y > -60.0, 0.7, 0.0)
edge = (np.abs(np.abs(X) - (hb - 1.0 - neck)) < 0.175) & (Y < FD0 - 9.0) & (Y > -103.8)
edge |= (np.abs(Y + 103.8) < 0.175) & (np.abs(X) < hb - 1.0)
edge |= (np.abs(Y - (FD0 - 9.0)) < 0.175) & (np.abs(X) < hb - 1.7)
mk |= edge
mk |= (np.abs(Y + 84.0) < 0.175) & (np.abs(X) < hb - 1.0)                          # solid athwartships line
dash = (np.abs(Y + 67.0) < 0.175) & (((X + 13.5) % 1.6) < 0.8) & (np.abs(X) < hb - 1.0)
mk |= dash
for s in (-1, 1):                                                                   # parking boxes against the hangar
    bx0, bx1 = (6.0, 12.0)
    inb = (np.abs(X * s - (bx0 + bx1) / 2) < (bx1 - bx0) / 2) & (Y < FD0 - 0.5) & (Y > FD0 - 8.5)
    mk |= inb & ((np.abs(X * s - bx0) < 0.12) | (np.abs(Y - (FD0 - 8.5)) < 0.12))
hx, hy = X + 11.0, Y + 87.5                                                         # letter H, port side aft
mk |= ((np.abs(np.abs(hx) - 0.6) < 0.15) & (np.abs(hy) < 1.0)) | ((np.abs(hy) < 0.12) & (np.abs(hx) < 0.6))
mk &= np.abs(X) < hb - 0.5
mk &= ~((np.abs(X) < 5.0) & (Y < -95.5) & (Y > -102.0))                            # deck number area stays clear (decal)
paint_marks(alb, rough, blur(mk.astype(float), 1), WHT)
td = np.hypot(((X + 0.75) % 1.5) - 0.75, ((Y + 0.75) % 1.5) - 0.75)                 # tie-down cups
cup = np.clip((0.07 - td) * ppu, 0, 1)
alb = alb * (1 - cup[..., None] * 0.6) + cup[..., None] * 0.6 * srgb((38, 40, 44)); h -= cup * 1.5
scuff = np.clip(blur(blur((rng.random((H, W)) > 0.9996).astype(float), 25, axis=0), 2, axis=1) * 30, 0, 1) * 0.25
alb *= (1 - scuff[..., None] * 0.5)
save("flightdeck_albedo", alb); save("flightdeck_normal", normal_from_height(h, 3.0), srgb=False); save("flightdeck_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ hull sides: two rows (top = port, bow at left; bottom = starboard, bow at right)
YS, YB = -105.1, 104.7
L = YB - YS
ZT, ZB = 11.0, -7.2
W, H = 8192, 720
ppu_u = W / L; ppu_v = H / (ZT - ZB)


def side(starboard):
    vv, uu = np.mgrid[0:H, 0:W]
    z = ZT - vv / ppu_v
    y = (YS + uu / ppu_u) if starboard else (YB - uu / ppu_u)
    blot = fbm((H, W), (4, 40), 5)
    alb = np.ones((H, W, 3)) * srgb(HULL) * (1 + (blot - 0.5) * 0.025)[..., None]
    sm = np.maximum(line_mask(y, 2.4 * 2, 1.2, ppu_u), line_mask(z - 0.9, 2.0, 1.2, ppu_v) * (z > 1.0))
    h = -sm * 0.1 + (np.cos(y / 1.2 * math.pi) * 0.5 + 0.5) * 0.04 * (z > 1.0)
    alb *= (1 - sm * 0.035)[..., None]
    pid = (np.floor(y / 4.8) * 13 + np.floor((z - 0.9) / 2.0)).astype(int)
    alb *= (1 + np.clip(rng.normal(0, 0.008, 4096), -0.016, 0.016)[pid % 4096])[..., None]
    rec = np.zeros((H, W)); wet = np.zeros((H, W))
    drip = fbm((H, W), (8, 400), 3)
    for yc in (-90.0, -70.0, -40.0, -20.0, 0.0, 20.0, 50.0, 70.0):                 # scuppers with faint weeps
        zc = 9.4
        rec = np.maximum(rec, (((y - yc) / 0.2) ** 2 + ((z - zc) / 0.12) ** 2 < 1).astype(float))
        core = np.clip(1 - np.abs(y - yc) / 0.18, 0, 1) * (z < zc) * (z > zc - 3.0) * np.clip(1 - (zc - z) / 3.0, 0, 1)
        wet = np.maximum(wet, core * (0.5 + 0.5 * drip))
    for yc in (94.5,):                                                              # rust streaks under the hawses
        core = np.clip(1 - np.abs(y - yc) / 0.35, 0, 1) * (z < 4.2) * (z > 0.6) * np.clip(1 - (4.2 - z) / 3.6, 0, 1)
        wet = np.maximum(wet, core * (0.7 + 0.3 * drip))
    alb = alb * (1 - wet[..., None] * 0.2) + wet[..., None] * 0.2 * srgb((120, 92, 70))
    # ref14: the hull below ~3.5 m reads a shade darker (spray, grime) than the near-white upper side
    low = np.clip((3.8 - z) / 1.2, 0, 1) * (z > 0.5) * (0.85 + 0.3 * fbm((H, W), (3, 60), 4))
    alb *= (1 - low * 0.14)[..., None]
    stk = blur(rng.random((H, W)) ** 8, 1, axis=1)                       # thin vertical weather streaks
    stk = blur(stk, 30, axis=0) * fbm((H, W), (2, 80), 3) * (z > 0.6)
    alb *= (1 - np.clip(stk * 16, 0, 0.16))[..., None]       # critic 2: weathering invisible at RTS
    alb = alb * (1 - rec[..., None]) + rec[..., None] * srgb((30, 32, 34))
    h = h - rec * 2.0
    # shell door frame groove (Y 40 .. 46, Z 0.3 .. 5.0), hinge lugs
    fr = ((np.abs(np.abs(y - 43.0) - 3.0) < 0.05) & (z > 0.3) & (z < 5.0)) | ((np.abs(z - 5.0) < 0.05) & (np.abs(y - 43.0) < 3.0))
    h -= fr * 1.5; alb *= (1 - fr * 0.25)[..., None]
    band = np.clip(1 - np.abs(z - 0.55) / 0.3, 0, 1) * (0.5 + 0.5 * fbm((H, W), (3, 90), 4))  # rusty speckled band at the line
    red = (z <= 0.5).astype(float)
    alb = alb * (1 - red[..., None]) + red[..., None] * srgb((122, 40, 34)) * (1 + (blot - 0.5) * 0.1)[..., None]
    alb = alb * (1 - band[..., None] * 0.35) + band[..., None] * 0.35 * srgb((112, 70, 52))
    rough = 0.55 + (blot - 0.5) * 0.08 + wet * 0.08
    rough = rough * (1 - red) + red * 0.75
    for yc in (88.0, -95.0):                                                        # draught marks
        for k in range(7):
            tick = ((np.abs(y - yc) < 0.15) & (np.abs(z - (-0.5 - k * 0.8)) < 0.08)).astype(float)
            alb = alb * (1 - tick[..., None]) + tick[..., None] * srgb((215, 215, 210))
    # hull numbers come from the ship registry as runtime decals (ships/markings/)
    return alb, h, rough


P = side(False); S_ = side(True)
alb = np.concatenate([P[0], S_[0]], 0); h = np.concatenate([P[1], S_[1]], 0); rough = np.concatenate([P[2], S_[2]], 0)
save("hull_albedo", alb); save("hull_normal", normal_from_height(h, 2.0), srgb=False); save("hull_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ transom: u = x (viewer's left = starboard), v = z (-1.4 .. 10.4)
W, H = 1024, 448
ppu = W / 27.0
vv, uu = np.mgrid[0:H, 0:W]
X = 13.5 - uu / ppu; Z = 10.4 - vv / ppu
blot = fbm((H, W), (4, 16), 4)
alb = np.ones((H, W, 3)) * srgb(HULL) * (1 + (blot - 0.5) * 0.03)[..., None]
h = np.zeros((H, W))
sm = line_mask(X, 4.8, 1.2, ppu)
h -= sm * 0.1
stripe = ((np.abs(Z - 8.9) < 0.18) & (np.abs(X) < 9.6)).astype(float) * (((X * 2 + Z) % 1.6) < 0.8)   # hazard stripe over the gate
alb = alb * (1 - stripe[..., None]) + stripe[..., None] * srgb((200, 160, 30))
red = (Z <= 0.5).astype(float)
alb = alb * (1 - red[..., None]) + red[..., None] * srgb((122, 40, 34))
rough = 0.55 + (blot - 0.5) * 0.1
save("transom_albedo", alb); save("transom_normal", normal_from_height(h, 3.0), srgb=False); save("transom_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ hangar walls: off-white, frame shadows
N = 512
vv, uu = np.mgrid[0:N, 0:N] / N
alb = np.ones((N, N, 3)) * srgb((150, 153, 150)) * (1 + (fbm((N, N), (8, 8), 4) - 0.5) * 0.06)[..., None]   # critic 1: read as outside
pj = np.maximum(line_mask(uu * 2.4, 1.2, 1.0, N / 2.4), line_mask(vv * 2.4, 2.4, 1.0, N / 2.4))
alb *= (1 - pj * 0.1)[..., None]
save("hangarwall_albedo", alb); save("hangarwall_normal", normal_from_height(pj * 0.5, 2.0), srgb=False); save("hangarwall_orm", orm(np.full((N, N), 0.6)), srgb=False)

# ------------------------------------------------------------------ well deck: walls (tile 8.4 m: v = z / 8.4, water stain to Z 2.5), floor
N = 1024; T = 8.4
vv, uu = np.mgrid[0:N, 0:N] / N
z = (1 - vv) * T; yv = uu * T
alb = np.ones((N, N, 3)) * srgb((184, 186, 182)) * (1 + (fbm((N, N), (8, 8), 4) - 0.5) * 0.06)[..., None]
pj = np.maximum(line_mask(yv, 2.4, 1.2, N / T), line_mask(z, 2.1, 1.2, N / T))
stain = np.clip((2.6 - z) / 1.2, 0, 1) * (0.6 + 0.4 * fbm((N, N), (4, 24), 4))
tide = np.clip(1 - np.abs(z - 2.5) / 0.08, 0, 1) * 0.6
streak = blur(rng.random((N, N)) ** 8, 1, axis=1); streak = blur(streak, 30, axis=0)
alb = alb * (1 - stain[..., None] * 0.35) + stain[..., None] * 0.35 * srgb((96, 92, 78))
alb *= (1 - pj * 0.1 - tide * 0.2 - np.clip(streak * 6, 0, 0.1))[..., None]
rough = 0.6 - stain * 0.25
save("wellwall_albedo", alb); save("wellwall_normal", normal_from_height(pj * 0.5 + fbm((N, N), (64, 64), 2) * 0.05, 2.0), srgb=False)
save("wellwall_orm", orm(rough), srgb=False)
N = 1024; T = 4.8; ppu = N / T
yy, xx = np.mgrid[0:N, 0:N] / ppu
blot = fbm((N, N), (4, 4), 5)
alb = np.ones((N, N, 3)) * srgb((72, 76, 74)) * (1 + (blot - 0.5) * 0.08)[..., None]
weld = np.maximum(line_mask(xx, 2.4, 2.0, ppu), line_mask(yy, 1.2, 2.0, ppu))
cleat = (((xx % 0.6) < 0.08) & (((yy + 0.3 * np.floor(xx / 0.6)) % 0.9) < 0.3)).astype(float)
wetp = np.clip((fbm((N, N), (3, 3), 5) - 0.55) * 4, 0, 1)
h = weld * 0.6 + cleat * 0.8 + fbm((N, N), (64, 64), 2) * 0.1
alb *= (1 - weld * 0.05 - wetp * 0.12)[..., None]          # mostly dry: glossy puddles read as sea from astern
alb = alb * (1 - cleat[..., None] * 0.3) + cleat[..., None] * 0.3 * srgb((110, 112, 110))
rough = 0.8 - wetp * 0.2
save("wellfloor_albedo", alb); save("wellfloor_normal", normal_from_height(h, 3.0), srgb=False); save("wellfloor_orm", orm(rough), srgb=False)
# timber fender battens, catwalk grating, hazard stripes
N = 256; ppu = N / 2.4
yy, xx = np.mgrid[0:N, 0:N] / ppu
grain = fbm((N, N), (2, 32), 5)
alb = np.ones((N, N, 3)) * srgb((120, 92, 60)) * (0.85 + 0.3 * grain)[..., None]
save("timber_albedo", alb); save("timber_normal", normal_from_height(grain * 0.5, 2.0), srgb=False); save("timber_orm", orm(np.full((N, N), 0.8)), srgb=False)
N = 256; ppu = N / 1.2
yy, xx = np.mgrid[0:N, 0:N] / ppu
bars = np.maximum(line_mask(xx, 0.04, 2.0, ppu), line_mask(yy, 0.12, 1.5, ppu))
alb = np.ones((N, N, 3)) * srgb((40, 42, 44)) + bars[..., None] * (srgb((120, 122, 124)) - srgb((40, 42, 44)))
save("grating_albedo", alb); save("grating_normal", normal_from_height(bars, 4.0), srgb=False); save("grating_orm", orm(np.full((N, N), 0.6), 0.5), srgb=False)
N = 256; ppu = N / 1.6
yy, xx = np.mgrid[0:N, 0:N] / ppu
hz = (((xx + yy) % 0.8) < 0.4).astype(float)
alb = np.ones((N, N, 3)) * srgb((25, 25, 25)) + hz[..., None] * (srgb((205, 160, 30)) - srgb((25, 25, 25)))
save("hazard_albedo", alb); save("hazard_normal", normal_from_height(np.zeros((N, N)), 1.0), srgb=False); save("hazard_orm", orm(np.full((N, N), 0.7)), srgb=False)
N = 128; ppu = N / 1.2
yy, xx = np.mgrid[0:N, 0:N] / ppu
tk = (((yy % 0.2) < 0.03) & (xx % 1.2 < 0.6)).astype(float)
alb = np.ones((N, N, 3)) * srgb((220, 220, 214)) * (1 - tk[..., None] * 0.9)
save("depthboard_albedo", alb); save("depthboard_normal", normal_from_height(np.zeros((N, N)), 1.0), srgb=False); save("depthboard_orm", orm(np.full((N, N), 0.5)), srgb=False)

# ------------------------------------------------------------------ glass, louvres, canvas
N = 128
vv, uu = np.mgrid[0:N, 0:N] / N
alb = np.ones((N, N, 3)) * srgb((20, 30, 36)) * (1 + (1 - vv)[..., None] * 0.35)
save("glass_albedo", alb); save("glass_normal", normal_from_height(np.zeros((N, N)), 1.0), srgb=False); save("glass_orm", orm(np.full((N, N), 0.1)), srgb=False)
N = 256
vv, uu = np.mgrid[0:N, 0:N] / N
sl = (vv * 6) % 1.0
h = np.where(sl < 0.75, sl / 0.75, (1 - sl) / 0.25)
alb = np.ones((N, N, 3)) * srgb((58, 62, 66)) * (0.6 + 0.6 * h)[..., None]
save("louvre_albedo", alb); save("louvre_normal", normal_from_height(h, 6.0), srgb=False); save("louvre_orm", orm(np.full((N, N), 0.6), 0.3), srgb=False)
N = 256
wr = fbm((N, N), (6, 6), 4)
alb = np.ones((N, N, 3)) * srgb((150, 140, 110)) * (0.85 + 0.3 * wr)[..., None]
save("canvas_albedo", alb); save("canvas_normal", normal_from_height(wr * 0.6, 3.0), srgb=False); save("canvas_orm", orm(np.full((N, N), 0.85)), srgb=False)
print("TEXGEN DONE")
