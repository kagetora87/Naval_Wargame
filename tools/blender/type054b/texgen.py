# Generates the Type 054B texture sets (albedo / normal / ORM) with numpy inside Blender; helpers from tools/blender/ddg51/texgen.py.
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
    tint = np.clip(rng.normal(0, 0.03, 64), -0.05, 0.05)[pid % 64]
    alb = np.ones((N, N, 3)) * srgb(base_rgb)
    alb *= (1 + (blot - 0.5) * 0.05 + tint)[..., None]
    # faint vertical streaks (weather), mostly downward
    st = blur(rng.random((N, N)) ** 6, 1, axis=1)
    st = blur(st, 40, axis=0) * fbm((N, N), (2, 6), 3)
    alb *= (1 - np.clip(st * 8, 0, 0.12))[..., None]
    h = (blot - 0.5) * 0.12
    if seams:
        sm = np.maximum(line_mask(xx, 3.6, 2.0, ppu), line_mask(yy, 2.4, 2.0, ppu))
        h += sm * 0.35
        # dishing between frames ("hungry horse"), very low amplitude
        h += (np.cos(xx / 0.6 * math.pi) * 0.5 + 0.5) * 0.08
        alb *= (1 - sm * 0.02)[..., None]
    # orange-peel fine grain
    h += fbm((N, N), (64, 64), 2) * 0.06
    nrm = normal_from_height(h, 2.5)
    rough = rough0 + (blot - 0.5) * 0.12 + np.clip(st * 3, 0, 0.12)
    save(name + "_albedo", alb)
    save(name + "_normal", nrm, srgb=False)
    save(name + "_orm", orm(rough), srgb=False)


# Type 054B colours (spec 5): pale blue-grey, kept under the in-game clip point (sunlit greys above ~150 sRGB go white)
paint_set("paint", (158, 162, 164))
paint_set("paintfit", (154, 158, 160), N=512, tile=2.4, seams=False)
paint_set("radome", (205, 206, 200), N=512, tile=4.0, seams=False, rough0=0.35)
paint_set("array", (166, 165, 158), N=512, tile=1.6, seams=False, rough0=0.4)
# array element lattice (normal)
N = 512; ppu = N / 1.6
yy, xx = np.mgrid[0:N, 0:N] / ppu
lat = np.maximum(line_mask(xx, 0.08, 1.0, ppu), line_mask(yy, 0.08, 1.0, ppu))
save("array_normal", normal_from_height(lat * 0.5 + fbm((N, N), (32, 32), 2) * 0.15, 2.0), srgb=False)

def nonskid(H, W, ppu, base=(62, 64, 66), lanes=True):
    yy, xx = np.mgrid[0:H, 0:W] / ppu
    grit = fbm((H, W), (max(8, int(H / 4)), max(8, int(W / 4))), 2)
    blot = fbm((H, W), (4, 4), 5)
    alb = np.ones((H, W, 3)) * srgb(base)
    alb *= (1 + (blot - 0.5) * 0.12 + (grit - 0.5) * 0.14)[..., None]
    if lanes:   # roller lanes about 0.9 m wide running fore-aft (ref3), very faint
        lane = (np.floor(xx / 0.9) % 2) * 0.03 + (fbm((H, W), (2, 24), 3) - 0.5) * 0.04
        alb *= (1 + lane)[..., None]
    h = grit * 1.0
    rough = 0.9 - np.clip((blot - 0.6) * 0.8, 0, 0.2)
    return alb, h, rough, xx, yy

DECK = (70, 78, 90)
N = 1024; ppu = N / 4.8
alb, h, rough, _, _ = nonskid(N, N, ppu, base=DECK)
save("deck_albedo", alb); save("deck_normal", normal_from_height(h, 3.0), srgb=False); save("deck_orm", orm(rough), srgb=False)

def paint_marks(alb, rough, mk, rgb):
    chip = fbm(mk.shape, (96, 96), 3)
    v = mk * np.clip(0.85 + (chip - 0.5) * 0.8, 0, 1)
    alb[:] = alb * (1 - v[..., None]) + v[..., None] * srgb(rgb)
    rough[:] = rough * (1 - v) + v * 0.8


import sys as _s
_s.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from jklib import HB_KN

# ------------------------------------------------------------------ foredeck unique map: u = x (-10..10), v = y (24..74)
FY0, FY1 = 24.0, 74.0
W, H = 1024, 2560
ppu = W / 20.0
alb, h, rough, xx, yy = nonskid(H, W, ppu, base=DECK)
X = xx - 10.0; Y = FY1 - yy
# thin pale-yellow gun ring, 6 m radius, complete, clipped at the deck edge (ref1)
ring = (np.abs(np.hypot(X, Y - 49.0) - 6.0) < 0.06).astype(float)
paint_marks(alb, rough, blur(ring, 1), (205, 190, 120))
for cx, cy, w_, l_ in ((0.0, 66.8, 1.0, 1.2), (-3.0, 57.0, 1.2, 0.9), (3.5, 31.0, 1.0, 1.0)):
    m = ((np.abs(X - cx) < w_ / 2) & (np.abs(Y - cy) < l_ / 2)).astype(float)
    e_ = blur(m, 2) - m * 0.98
    h += m * 0.6; alb *= (1 - np.clip(e_, 0, 1) * 0.5)[..., None]
save("foredeck_albedo", alb); save("foredeck_normal", normal_from_height(h, 3.0), srgb=False); save("foredeck_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ flight deck unique map: u = x (-10..10), v = y (-74..-48)
W, H = 1024, 1332
ppu = W / 20.0
alb, h, rough, xx, yy = nonskid(H, W, ppu, base=(66, 72, 82), lanes=False)
X = xx - 10.0; Y = -48.0 - yy
lw = 0.15
r = np.hypot(X, Y + 61.0)
mk = (np.abs(r - 4.5) < lw / 2) | (np.abs(r - 2.25) < lw / 2)                     # double circle (ref2)
mk |= (np.abs(Y + 61.0) < lw / 2)                                                    # athwartships line, edge to edge
mk |= (np.abs(np.abs(X) - 1.3) < lw / 2) & (Y > -68.0) & (Y < -48.0)                 # fore-aft lines from the hangar
hb = np.array([float(HB_KN(y)) for y in np.linspace(-48.0, -74.0, H)])[:, None]
border = (np.abs(np.abs(X) - (hb - 0.8)) < lw / 2) & (Y < -48.8) & (Y > -72.7)
border |= (np.abs(Y + 72.7) < lw / 2) & (np.abs(X) < hb - 0.8)
mk = blur((mk | border).astype(float) * (np.abs(X) < hb - 0.75), 1)
paint_marks(alb, rough, mk, (228, 228, 224))
td = np.hypot(((X + 0.75) % 1.5) - 0.75, ((Y + 0.75) % 1.5) - 0.75)
cup = np.clip((0.07 - td) * ppu, 0, 1)
alb = alb * (1 - cup[..., None] * 0.6) + cup[..., None] * 0.6 * srgb((38, 40, 44)); h -= cup * 1.5
scuff = np.clip(blur(blur((rng.random((H, W)) > 0.9996).astype(float), 25, axis=0), 2, axis=1) * 30, 0, 1) * 0.25
alb *= (1 - scuff[..., None] * 0.5)
save("flightdeck_albedo", alb); save("flightdeck_normal", normal_from_height(h, 3.0), srgb=False); save("flightdeck_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ hull sides: two rows (top = port, bow at left; bottom = starboard, bow at right)
YS, YB, L = -73.6, 73.6, 147.2
ZT, ZB = 8.4, -6.6
W, H = 6144, 640
ppu_u = W / L; ppu_v = H / (ZT - ZB)
num = text_mask("545", 512, font_scale=0.5)
_r = np.nonzero(num.max(1) > 0.1)[0]; _c = np.nonzero(num.max(0) > 0.1)[0]
num = num[_r[0]:_r[-1] + 1, _c[0]:_c[-1] + 1]
HULL = (158, 162, 164)


def side(starboard):
    vv, uu = np.mgrid[0:H, 0:W]
    z = ZT - vv / ppu_v
    y = (YS + uu / ppu_u) if starboard else (YB - uu / ppu_u)
    blot = fbm((H, W), (4, 40), 5)
    alb = np.ones((H, W, 3)) * srgb(HULL) * (1 + (blot - 0.5) * 0.025)[..., None]
    sm = np.maximum(line_mask(y, 2.4 * 2, 1.2, ppu_u), line_mask(z - 0.9, 2.0, 1.2, ppu_v) * (z > 1.0))
    h = sm * 0.3 + (np.cos(y / 1.2 * math.pi) * 0.5 + 0.5) * 0.05 * (z > 1.0)
    alb *= (1 - sm * 0.03)[..., None]
    pid = (np.floor(y / 4.8) * 13 + np.floor((z - 0.9) / 2.0)).astype(int)
    alb *= (1 + np.clip(rng.normal(0, 0.01, 4096), -0.02, 0.02)[pid % 4096])[..., None]
    # bow recesses (ref1: five small dark rectangles on each bow) and scuppers with faint grey-brown weeps
    rec = np.zeros((H, W)); wet = np.zeros((H, W))
    drip = fbm((H, W), (8, 400), 3)
    for yc, dz in ((51.0, 0.6), (55.0, 1.2), (59.5, 0.7), (63.5, 1.5), (67.0, 0.9)):
        zc = 7.5 - dz if yc > 55 else 7.1 - dz
        rec = np.maximum(rec, ((np.abs(y - yc) < 0.3) & (np.abs(z - zc) < 0.15)).astype(float))
        core = np.clip(1 - np.abs(y - yc) / 0.2, 0, 1) * (z < zc) * (z > zc - 1.8) * np.clip(1 - (zc - z) / 1.8, 0, 1)
        wet = np.maximum(wet, core * (0.5 + 0.5 * drip))
    for yc in (-62.0, -44.0, -28.0, -12.0, 4.0, 20.0, 34.0):
        zc = 4.6
        rec = np.maximum(rec, (((y - yc) / 0.15) ** 2 + ((z - zc) / 0.1) ** 2 < 1).astype(float))
        core = np.clip(1 - np.abs(y - yc) / 0.15, 0, 1) * (z < zc) * (z > zc - 1.6) * np.clip(1 - (zc - z) / 1.6, 0, 1)
        wet = np.maximum(wet, core * (0.5 + 0.5 * drip))
    # stem anchor pocket weep
    core = np.clip(1 - np.abs(y - 72.0) / 0.15, 0, 1) * (z < 4.2) * (z > 2.4)
    wet = np.maximum(wet, core * 0.7)
    alb = alb * (1 - wet[..., None] * 0.15) + wet[..., None] * 0.15 * srgb((120, 95, 75))
    alb = alb * (1 - rec[..., None]) + rec[..., None] * srgb((30, 32, 34))
    h = h - rec * 2.0
    # flush tilted panel outline below the number (normal only)
    pan = (np.abs(np.abs(y - 60.0) - 1.25) < 0.03) & (np.abs(z - 2.5) < 0.75) | (np.abs(np.abs(z - 2.5) - 0.75) < 0.03) & (np.abs(y - 60.0) < 1.25)
    h += pan * 0.6
    salt = np.clip(1 - (z - 0.4) / 1.2, 0, 1) * (z > 0.4) * (0.5 + 0.5 * fbm((H, W), (3, 60), 3)) * np.clip((y + 10) / 60, 0.0, 1)
    alb = alb * (1 - salt[..., None] * 0.12) + salt[..., None] * srgb((195, 196, 192)) * 0.12
    boot = ((z > -0.2) & (z <= 0.4)).astype(float)
    under = (z <= -0.2).astype(float)
    alb = alb * (1 - boot[..., None]) + boot[..., None] * srgb((22, 22, 24)) * (1 + (blot - 0.5) * 0.08)[..., None]
    alb = alb * (1 - under[..., None]) + under[..., None] * srgb((140, 42, 38)) * (1 + (blot - 0.5) * 0.08)[..., None]
    rough = 0.55 + (blot - 0.5) * 0.08 + salt * 0.12 + wet * 0.08
    rough = rough * (1 - boot) + boot * 0.45
    rough = rough * (1 - under) + under * 0.7
    # "545": white block numerals 2.6 m high, 5.4 m wide, tops 1.0 m below the deck edge at Y 58,
    # black drop shadow to the reader's lower right on both sides (+u and down in this map on both rows)
    cu = ((58.0 - YS) if starboard else (YB - 58.0)) * ppu_u
    zc = 7.42 - 1.0 - 1.3
    m = stamp(np.zeros((H, W)), num, cu, (ZT - zc) * ppu_v, int(5.4 * ppu_u), int(2.6 * ppu_v))
    shadow = np.clip(np.roll(np.roll(m, 5, 0), 5, 1) - m, 0, 1)
    alb = alb * (1 - shadow[..., None] * 0.9) + shadow[..., None] * srgb((25, 25, 28)) * 0.9
    alb = alb * (1 - m[..., None]) + m[..., None] * srgb((228, 228, 224))
    for yc in (67.0, -71.5):                                               # draft marks
        for k in range(6):
            tick = ((np.abs(y - yc) < 0.15) & (np.abs(z - (-0.1 - k * 0.6)) < 0.08)).astype(float)
            alb = alb * (1 - tick[..., None]) + tick[..., None] * srgb((215, 215, 210))
    return alb, h, rough


P = side(False); S_ = side(True)
alb = np.concatenate([P[0], S_[0]], 0); h = np.concatenate([P[1], S_[1]], 0); rough = np.concatenate([P[2], S_[2]], 0)
save("hull_albedo", alb); save("hull_normal", normal_from_height(h, 2.0), srgb=False); save("hull_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ transom: u = x (viewer's left = starboard), v = z (-1..5.5)
W, H = 1024, 416
ppu = W / 16.0
vv, uu = np.mgrid[0:H, 0:W]
X = 8.0 - uu / ppu; Z = 5.5 - vv / ppu
blot = fbm((H, W), (4, 16), 4)
alb = np.ones((H, W, 3)) * srgb(HULL) * (1 + (blot - 0.5) * 0.03)[..., None]
h = np.zeros((H, W))
for xc, zc, rr in ((-0.4, 2.3, 0.5), (-3.8, 3.0, 0.25), (3.2, 3.0, 0.25), (5.0, 3.0, 0.25)):    # port rims
    r = np.hypot(X - xc, Z - zc)
    rim = ((r > rr) & (r < rr + 0.08)).astype(float)
    h += rim * 0.8; alb *= (1 - rim * 0.1)[..., None]
door = (((np.abs(X - 1.6) - 1.0) < 0.03) & (np.abs(np.abs(X - 1.6) - 1.0) < 0.03) & (np.abs(Z - 1.8) < 0.9)) | ((np.abs(np.abs(Z - 1.8) - 0.9) < 0.03) & (np.abs(X - 1.6) < 1.0))
h += door * 0.6
boot = ((Z > -0.2) & (Z <= 0.4)).astype(float)
alb = alb * (1 - boot[..., None]) + boot[..., None] * srgb((22, 22, 24))
under = (Z <= -0.2).astype(float)
alb = alb * (1 - under[..., None]) + under[..., None] * srgb((140, 42, 38))
rough = 0.55 + (blot - 0.5) * 0.1
save("transom_albedo", alb); save("transom_normal", normal_from_height(h, 3.0), srgb=False); save("transom_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ bridge glass panes (each pane is its own plate): dark green-blue, reflective
N = 128
vv, uu = np.mgrid[0:N, 0:N] / N
alb = np.ones((N, N, 3)) * srgb((30, 48, 50)) * (1 + (1 - vv)[..., None] * 0.35)
save("glass_albedo", alb); save("glass_normal", normal_from_height(np.zeros((N, N)), 1.0), srgb=False); save("glass_orm", orm(np.full((N, N), 0.08)), srgb=False)

# ------------------------------------------------------------------ louvres (horizontal slats, 0.6 m tile)
N = 256
vv, uu = np.mgrid[0:N, 0:N] / N
sl = (vv * 6) % 1.0
h = np.where(sl < 0.75, sl / 0.75, (1 - sl) / 0.25)
alb = np.ones((N, N, 3)) * srgb((38, 40, 44)) * (0.6 + 0.6 * h)[..., None]
save("louvre_albedo", alb); save("louvre_normal", normal_from_height(h, 6.0), srgb=False); save("louvre_orm", orm(np.full((N, N), 0.6), 0.2), srgb=False)

# ------------------------------------------------------------------ net
N = 256
vv, uu = np.mgrid[0:N, 0:N] / N
grid = np.clip(np.maximum(line_mask(uu, 0.125, 2.5, N), line_mask(vv, 0.125, 2.5, N)), 0, 1)
save("net_albedo", np.ones((N, N, 3)) * srgb((150, 150, 145)), alpha=grid)
print("TEXGEN DONE")
