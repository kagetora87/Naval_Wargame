# Generates the Type 055 Renhai texture sets (albedo / normal / ORM) with numpy inside Blender; helpers from tools/blender/ddg51/texgen.py.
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
    alb *= (1 + (blot - 0.5) * 0.05 + tint)[..., None]
    # faint vertical streaks (weather), mostly downward
    st = blur(rng.random((N, N)) ** 6, 1, axis=1)
    st = blur(st, 40, axis=0) * fbm((N, N), (2, 6), 3)
    alb *= (1 - np.clip(st * 8, 0, 0.12))[..., None]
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



# Type 055 colours (spec 9): light neutral grey, a touch cool, kept under the in-game clip point (~165 sRGB sunlit)
HULL = (160, 165, 169)
paint_set("paint", HULL)
paint_set("paintfit", (154, 159, 162), N=512, tile=2.4, seams=False)
paint_set("radome", (205, 207, 204), N=512, tile=4.0, seams=False, rough0=0.35)
paint_set("array", (178, 182, 184), N=512, tile=1.6, seams=False, rough0=0.3)   # lighter, smoother than the wall
paint_set("interiorwall", (196, 199, 194), N=512, tile=2.4, seams=False, rough0=0.6)
# Dragon Eye faces: smooth square panels, only a fine border line and a faint tile grid in the normal map (no frame)
N = 512; ppu = N / 1.6
yy, xx = np.mgrid[0:N, 0:N] / ppu
lat = np.maximum(line_mask(xx, 0.4, 0.8, ppu), line_mask(yy, 0.4, 0.8, ppu))
save("array_normal", normal_from_height(lat * 0.25 + fbm((N, N), (32, 32), 2) * 0.08, 1.5), srgb=False)

# roll-up curtains: paint over steel, slat profile is real geometry; light wear at the edges
paint_set("slat", (112, 117, 122), N=512, tile=2.4, seams=False, rough0=0.45)    # doors darker than the wall (ref6/7)
N = 512; ppu = N / 2.4
yy, xx = np.mgrid[0:N, 0:N] / ppu
_s = np.sin(((yy / 0.1) % 1.0) * math.pi) ** 0.6
save("slat_normal", normal_from_height(_s * 0.9 + fbm((N, N), (32, 32), 2) * 0.05, 1.6), srgb=False)
_a = np.ones((N, N, 3)) * srgb((112, 117, 122)) * (1 + (fbm((N, N), (4, 4), 4) - 0.5) * 0.04)[..., None]
_a *= (1 - line_mask(yy, 0.1, 1.2, ppu) * 0.15)[..., None]
save("slat_albedo", _a)
# boat bay curtain flush with the hull: slats only in the normal map (0.1 m pitch, rounded), faint joint shadow
paint_set("slathull", HULL, N=512, tile=2.4, seams=False, rough0=0.5)
N = 512; ppu = N / 2.4
yy, xx = np.mgrid[0:N, 0:N] / ppu
ph_ = (yy / 0.1) % 1.0
slat = np.sin(ph_ * math.pi) ** 0.6
save("slathull_normal", normal_from_height(slat * 0.9 + fbm((N, N), (32, 32), 2) * 0.05, 1.6), srgb=False)
_a = np.ones((N, N, 3)) * srgb(HULL) * (1 + (fbm((N, N), (4, 4), 4) - 0.5) * 0.04)[..., None]
_a *= (1 - line_mask(yy, 0.1, 1.2, ppu) * 0.12)[..., None]
save("slathull_albedo", _a)


def nonskid(H, W, ppu, base=(62, 64, 66), lanes=True):
    yy, xx = np.mgrid[0:H, 0:W] / ppu
    grit = fbm((H, W), (max(8, int(H / 4)), max(8, int(W / 4))), 2)
    blot = fbm((H, W), (4, 4), 5)
    alb = np.ones((H, W, 3)) * srgb(base)
    alb *= (1 + (blot - 0.5) * 0.05 + (grit - 0.5) * 0.08)[..., None]        # critic 1: was coarse, asphalt-like
    if lanes:
        lane = (np.floor(xx / 0.9) % 2) * 0.03 + (fbm((H, W), (2, 24), 3) - 0.5) * 0.04
        alb *= (1 + lane)[..., None]
    pj = np.maximum(line_mask(xx, 2.4, 1.0, ppu), line_mask(yy, 6.0, 1.0, ppu))      # panel joints
    alb *= (1 - pj * 0.08)[..., None]
    h = grit * 0.35 - pj * 0.6
    rough = 0.88 - np.clip((blot - 0.6) * 0.8, 0, 0.2)
    return alb, h, rough, xx, yy


DECK = (70, 74, 78)                       # critic 1: darker than the paint, like ref3-5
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
from rhlib import HB_DE

YEL = (217, 162, 30)
WHT = (232, 232, 228)
# ------------------------------------------------------------------ foredeck unique map: u = x (-10..10), v = y (22..90)
FY0, FY1 = 22.0, 90.0
W, H = 1024, 3482
ppu = W / 20.0
alb, h, rough, xx, yy = nonskid(H, W, ppu, base=DECK)
X = xx - 10.0; Y = FY1 - yy
lw = 0.15
hb = np.array([float(HB_DE(y)) for y in np.linspace(FY1, FY0, H)])[:, None]
ring = (np.abs(np.hypot(X, Y - 59.5) - 8.0) < lw / 2) & (np.abs(X) < hb - 0.3)     # gun ring, clipped at the deck edges
vm = np.zeros_like(X, dtype=bool)
for s in (-1, 1):                                                                   # yellow V aft of the gun, 1 m flats
    t = np.clip(((X * s) * 3.4 + (Y - 56.4) * (54.6 - 56.4)) / (3.4 ** 2 + 1.8 ** 2), 0, 1)
    px = s * 3.4 * t; py = 56.4 + (54.6 - 56.4) * t
    vm |= (np.hypot(X - px, Y - py) < lw / 2)
    vm |= (np.abs(Y - 54.6) < lw / 2) & (X * s > 3.4) & (X * s < 4.4)
paint_marks(alb, rough, blur((ring | vm).astype(float), 1), YEL)
for cx, cy, w_, l_ in ((0.0, 66.0, 1.0, 1.2), (0.0, 56.0, 1.0, 1.2), (-3.0, 72.0, 1.2, 0.9)):
    m = ((np.abs(X - cx) < w_ / 2) & (np.abs(Y - cy) < l_ / 2)).astype(float)
    e_ = blur(m, 2) - m * 0.98
    h += m * 0.6; alb *= (1 - np.clip(e_, 0, 1) * 0.5)[..., None]
save("foredeck_albedo", alb); save("foredeck_normal", normal_from_height(h, 3.0), srgb=False); save("foredeck_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ flight deck unique map: u = x (-10..10), v = y (-63.6..-90.1)
W, H = 1024, 1357
ppu = W / 20.0
alb, h, rough, xx, yy = nonskid(H, W, ppu, base=(70, 75, 80), lanes=False)
X = xx - 10.0; Y = -63.6 - yy
hb = np.array([float(HB_DE(y)) for y in np.linspace(-63.6, -90.1, H)])[:, None]
r = np.hypot(X, Y + 78.0)
mk = (np.abs(r - 4.2) < 0.175) | (np.abs(r - 1.8) < 0.175)
mk |= (np.abs(X) < 0.15) & (Y > -73.8) & (Y < -63.9)                                  # centreline from the hangar to the circle
mk |= (np.abs(Y + 71.2) < 0.15) & (np.abs(X) < 8.2)
mk |= (np.abs(Y + 72.4) < 0.15) & (np.abs(X) < 5.1)
mk |= (np.abs(Y + 73.6) < 0.15) & (np.abs(X) > 5.4) & (np.abs(X) < 8.0)
for dy in (-0.6, 0.0, 0.6):                                                            # stepped marks each side on Y -78
    mk |= (np.abs(Y + 78.0 + dy) < 0.12) & (np.abs(X) > 5.5 + abs(dy) * 1.5) & (np.abs(X) < 8.0)
mk |= (np.abs(Y + 83.4) < 0.15) & (np.abs(X) < 1.8)
for s in (-1, 1):                                                                      # curved track lines from the doors
    for off in (-0.35, 0.35):
        t = np.clip((Y + 63.9) / (-78.0 + 63.9 + 4.2), 0, 1)
        xc = s * (4.5 + off) * (1 - t) + s * (0.9 + off * 0.4) * t
        mk |= (np.abs(X - xc) < 0.06) & (Y < -63.9) & (Y > -73.8)
# letter H at (-7.3, -86.5), 1.2 m
hx, hy = X + 7.3, Y + 86.5
mk |= ((np.abs(np.abs(hx) - 0.4) < 0.1) & (np.abs(hy) < 0.6)) | ((np.abs(hy) < 0.08) & (np.abs(hx) < 0.4))
edge = (np.abs(np.abs(X) - (hb - 0.6)) < 0.125) & (Y < -64.2) & (Y > -89.4)
edge |= (np.abs(Y + 89.4) < 0.125) & (np.abs(X) < hb - 0.6)
mk = (mk | edge) & (np.abs(X) < hb - 0.5)
mk &= ~((np.abs(X) < 4.5) & (Y < -84.0) & (Y > -88.3))                               # deck number area stays clear (decal)
paint_marks(alb, rough, blur(mk.astype(float), 1), WHT)
plate_ = (np.abs(X) < 0.45) & (Y < -65.5) & (Y > -70.0)
h += (blur(plate_.astype(float), 1) - plate_ * 0.98) * 1.5
td = np.hypot(((X + 0.75) % 1.5) - 0.75, ((Y + 0.75) % 1.5) - 0.75)
cup = np.clip((0.07 - td) * ppu, 0, 1)
alb = alb * (1 - cup[..., None] * 0.6) + cup[..., None] * 0.6 * srgb((38, 40, 44)); h -= cup * 1.5
scuff = np.clip(blur(blur((rng.random((H, W)) > 0.9996).astype(float), 25, axis=0), 2, axis=1) * 30, 0, 1) * 0.25
alb *= (1 - scuff[..., None] * 0.5)
save("flightdeck_albedo", alb); save("flightdeck_normal", normal_from_height(h, 3.0), srgb=False); save("flightdeck_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ hull sides: two rows (top = port, bow at left; bottom = starboard, bow at right)
YS, YB, L = -90.1, 90.1, 180.2
ZT, ZB = 9.0, -6.8
W, H = 8192, 720
ppu_u = W / L; ppu_v = H / (ZT - ZB)


def side(starboard):
    vv, uu = np.mgrid[0:H, 0:W]
    z = ZT - vv / ppu_v
    y = (YS + uu / ppu_u) if starboard else (YB - uu / ppu_u)
    blot = fbm((H, W), (4, 40), 5)
    alb = np.ones((H, W, 3)) * srgb(HULL) * (1 + (blot - 0.5) * 0.025)[..., None]
    sm = np.maximum(line_mask(y, 2.4 * 2, 1.2, ppu_u), line_mask(z - 0.9, 2.0, 1.2, ppu_v) * (z > 1.0))
    h = -sm * 0.1 + (np.cos(y / 1.2 * math.pi) * 0.5 + 0.5) * 0.04 * (z > 1.0)     # seams as faint grooves
    alb *= (1 - sm * 0.035)[..., None]
    pid = (np.floor(y / 4.8) * 13 + np.floor((z - 0.9) / 2.0)).astype(int)
    alb *= (1 + np.clip(rng.normal(0, 0.008, 4096), -0.016, 0.016)[pid % 4096])[..., None]
    # rectangular ports over the bow mooring ports, scuppers with faint weeps
    rec = np.zeros((H, W)); wet = np.zeros((H, W))
    drip = fbm((H, W), (8, 400), 3)
    for yc in (54.3, 66.5, 78.1):
        zk = 2.2 + 0.079 * (yc - 18.3)
        zc = zk + 0.9 - 0.65
        rec = np.maximum(rec, ((np.abs(y - yc) < 0.3) & (np.abs(z - zc) < 0.17)).astype(float))
    for yc in (-56.0, -38.0, -24.0, -8.0, 12.0, 30.0, 44.0):
        zc = 1.6
        rec = np.maximum(rec, (((y - yc) / 0.15) ** 2 + ((z - zc) / 0.1) ** 2 < 1).astype(float))
        core = np.clip(1 - np.abs(y - yc) / 0.15, 0, 1) * (z < zc) * (z > zc - 1.2) * np.clip(1 - (zc - z) / 1.2, 0, 1)
        wet = np.maximum(wet, core * (0.5 + 0.5 * drip))
    alb = alb * (1 - wet[..., None] * 0.12) + wet[..., None] * 0.12 * srgb((120, 95, 75))
    alb = alb * (1 - rec[..., None]) + rec[..., None] * srgb((30, 32, 34))
    h = h - rec * 2.0
    salt = np.clip(1 - (z - 0.6) / 1.0, 0, 1) * (z > 0.6) * (0.5 + 0.5 * fbm((H, W), (3, 60), 3)) * np.clip((y + 10) / 60, 0.0, 1)
    alb = alb * (1 - salt[..., None] * 0.1) + salt[..., None] * srgb((195, 196, 192)) * 0.1
    boot = ((z > -0.3) & (z <= 0.6)).astype(float)
    under = (z <= -0.3).astype(float)
    alb = alb * (1 - boot[..., None]) + boot[..., None] * srgb((110, 43, 48)) * (1 + (blot - 0.5) * 0.08)[..., None]
    alb = alb * (1 - under[..., None]) + under[..., None] * srgb((138, 53, 48)) * (1 + (blot - 0.5) * 0.08)[..., None]
    scum = (np.abs(z - 0.58) < 0.03).astype(float) * 0.5
    alb = alb * (1 - scum[..., None] * 0.3)
    rough = 0.52 + (blot - 0.5) * 0.08 + salt * 0.12 + wet * 0.08
    rough = rough * (1 - boot) + boot * 0.55
    rough = rough * (1 - under) + under * 0.7
    for yc in (74.0, -86.5):                                               # draft marks
        for k in range(6):
            tick = ((np.abs(y - yc) < 0.15) & (np.abs(z - (-0.5 - k * 0.6)) < 0.08)).astype(float)
            alb = alb * (1 - tick[..., None]) + tick[..., None] * srgb((215, 215, 210))
    # hull numbers come from the ship registry as runtime decals (ships/markings/)
    return alb, h, rough


P = side(False); S_ = side(True)
alb = np.concatenate([P[0], S_[0]], 0); h = np.concatenate([P[1], S_[1]], 0); rough = np.concatenate([P[2], S_[2]], 0)
save("hull_albedo", alb); save("hull_normal", normal_from_height(h, 2.0), srgb=False); save("hull_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ transom: u = x (viewer's left = starboard), v = z (-0.6..5.0)
W, H = 1024, 300
ppu = W / 19.2
vv, uu = np.mgrid[0:H, 0:W]
X = 9.6 - uu / ppu; Z = 5.0 - vv / ppu
blot = fbm((H, W), (4, 16), 4)
alb = np.ones((H, W, 3)) * srgb(HULL) * (1 + (blot - 0.5) * 0.03)[..., None]
h = np.zeros((H, W))
for s in (-1, 1):
    r = np.hypot(X - s * 5.2, Z - 2.6)
    rim = ((r > 0.3) & (r < 0.38)).astype(float)
    h += rim * 0.8; alb *= (1 - rim * 0.1)[..., None]
boot = ((Z > -0.3) & (Z <= 0.6)).astype(float)
alb = alb * (1 - boot[..., None]) + boot[..., None] * srgb((110, 43, 48))
under = (Z <= -0.3).astype(float)
alb = alb * (1 - under[..., None]) + under[..., None] * srgb((138, 53, 48))
rough = 0.55 + (blot - 0.5) * 0.1
save("transom_albedo", alb); save("transom_normal", normal_from_height(h, 3.0), srgb=False); save("transom_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ hangar and bay walls: off-white, frame shadows, stencil-free
N = 512
vv, uu = np.mgrid[0:N, 0:N] / N
alb = np.ones((N, N, 3)) * srgb((196, 199, 194)) * (1 + (fbm((N, N), (8, 8), 4) - 0.5) * 0.06)[..., None]
pj = np.maximum(line_mask(uu * 2.4, 1.2, 1.0, N / 2.4), line_mask(vv * 2.4, 2.4, 1.0, N / 2.4))
alb *= (1 - pj * 0.1)[..., None]
save("hangarwall_albedo", alb); save("hangarwall_normal", normal_from_height(pj * 0.5, 2.0), srgb=False); save("hangarwall_orm", orm(np.full((N, N), 0.6)), srgb=False)

# ------------------------------------------------------------------ glass, louvres, net
N = 128
vv, uu = np.mgrid[0:N, 0:N] / N
alb = np.ones((N, N, 3)) * srgb((20, 26, 32)) * (1 + (1 - vv)[..., None] * 0.35)
save("glass_albedo", alb); save("glass_normal", normal_from_height(np.zeros((N, N)), 1.0), srgb=False); save("glass_orm", orm(np.full((N, N), 0.08)), srgb=False)
N = 256
vv, uu = np.mgrid[0:N, 0:N] / N
sl = (vv * 6) % 1.0
h = np.where(sl < 0.75, sl / 0.75, (1 - sl) / 0.25)
alb = np.ones((N, N, 3)) * srgb((58, 62, 66)) * (0.6 + 0.6 * h)[..., None]
save("louvre_albedo", alb); save("louvre_normal", normal_from_height(h, 6.0), srgb=False); save("louvre_orm", orm(np.full((N, N), 0.6), 0.3), srgb=False)
N = 256
vv, uu = np.mgrid[0:N, 0:N] / N
grid = np.clip(np.maximum(line_mask(uu, 0.125, 2.5, N), line_mask(vv, 0.125, 2.5, N)), 0, 1)
save("net_albedo", np.ones((N, N, 3)) * srgb((150, 150, 145)), alpha=grid)
print("TEXGEN DONE")
