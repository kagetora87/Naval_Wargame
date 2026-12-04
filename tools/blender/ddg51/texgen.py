# Generates the DDG-51 texture sets (helpers shared with tools/blender/lcs2/texgen.py) (albedo / normal / ORM) with numpy inside Blender.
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
    h = (blot - 0.5) * 0.4
    if seams:
        sm = np.maximum(line_mask(xx, 3.6, 2.0, ppu), line_mask(yy, 2.4, 2.0, ppu))
        h += sm * 1.0
        # dishing between frames ("hungry horse"), very low amplitude
        h += (np.cos(xx / 0.6 * math.pi) * 0.5 + 0.5) * 0.08
        alb *= (1 - sm * 0.05)[..., None]
    # orange-peel fine grain
    h += fbm((N, N), (64, 64), 2) * 0.25
    nrm = normal_from_height(h, 2.5)
    rough = rough0 + (blot - 0.5) * 0.12 + np.clip(st * 3, 0, 0.12)
    save(name + "_albedo", alb)
    save(name + "_normal", nrm, srgb=False)
    save(name + "_orm", orm(rough), srgb=False)

paint_set("paint", (132, 131, 126))
paint_set("paintfit", (128, 126, 120), N=512, tile=2.4, seams=False)
paint_set("radome", (196, 196, 190), N=512, tile=4.0, seams=False, rough0=0.38)
paint_set("spy", (176, 176, 170), N=512, tile=3.7, seams=False, rough0=0.42)

# ------------------------------------------------------------------ SPY face element lattice (normal only)
N = 512; ppu = N / 3.7
yy, xx = np.mgrid[0:N, 0:N] / ppu
lat = np.maximum(line_mask(xx, 0.115, 1.0, ppu), line_mask(yy + xx * 0.0, 0.115, 1.0, ppu))
h = lat * 0.5 + fbm((N, N), (32, 32), 2) * 0.15
save("spy_normal", normal_from_height(h, 2.0), srgb=False)

# ------------------------------------------------------------------ non-skid deck (tile 4.8 m), dark grey with fore-aft application lanes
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
N = 1024; ppu = N / 4.8
alb, h, rough, _, _ = nonskid(N, N, ppu)
save("deck_albedo", alb); save("deck_normal", normal_from_height(h, 3.0), srgb=False); save("deck_orm", orm(rough), srgb=False)

def paint_marks(alb, rough, mk, rgb):
    chip = fbm(mk.shape, (96, 96), 3)
    v = mk * np.clip(0.85 + (chip - 0.5) * 0.8, 0, 1)
    alb[:] = alb * (1 - v[..., None]) + v[..., None] * srgb(rgb)
    rough[:] = rough * (1 - v) + v * 0.8

# ------------------------------------------------------------------ foredeck unique map: u = x (-10..10), v = y (34..78)
W, H = 1024, 2048
ppu = W / 20.0
alb, h, rough, xx, yy = nonskid(H, W, ppu)
X = xx - 10.0; Y = 78.0 - yy          # row 0 = bow (top of the image = v 1)
lw = 0.12
red = (np.abs(np.hypot(X, Y - 56.0) - 7.5) < lw / 2).astype(float)
# white VERTREP box forward of the gun and the dashed athwartships line (ref3)
box = ((np.abs(np.abs(X) - 3.0) < 0.075) & (Y > 60.0) & (Y < 66.0)) | ((np.abs(Y - 60.0) < 0.075) & (np.abs(X) < 3.0)) | ((np.abs(Y - 66.0) < 0.075) & (np.abs(X) < 3.0))
dash = (np.abs(Y - 62.0) < 0.07) & (((X + 20) % 1.4) < 0.8) & (np.abs(X) < 7.5)
white = blur((box | dash).astype(float), 1)
paint_marks(alb, rough, blur(red, 1), (170, 35, 30)); paint_marks(alb, rough, white, (225, 225, 220))
# hatch plates and tie-down cups
for cx, cy, w_, l_ in ((-2.5, 47.0 - 6.0, 1.5, 1.2), (3.5, 52.0, 1.8, 1.2), (-4.0, 64.0, 1.4, 1.0)):
    m = ((np.abs(X - cx) < w_ / 2) & (np.abs(Y - cy) < l_ / 2)).astype(float)
    e = blur(m, 2) - m * 0.98
    h += m * 0.6; alb *= (1 - np.clip(e, 0, 1) * 0.5)[..., None]
save("foredeck_albedo", alb); save("foredeck_normal", normal_from_height(h, 3.0), srgb=False); save("foredeck_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ flight deck unique map: u = x (-10..10), v = y (-78..-53)
W, H = 1024, 1280
ppu = W / 20.0
alb, h, rough, xx, yy = nonskid(H, W, ppu, base=(70, 71, 72), lanes=False)
X = xx - 10.0; Y = -53.0 - yy
lw = 0.2
mk = np.zeros((H, W))
r = np.hypot(X, Y + 64.0)
mk = np.maximum(mk, (np.abs(r - 3.65) < lw / 2))
mk = np.maximum(mk, (np.abs(X) < lw / 2) & (Y < -53.3) & (Y > -76.5))                       # lineup line
mk = np.maximum(mk, (np.abs(Y + 64.0) < lw / 2) & (np.abs(X) < 5.5))                         # athwartships line
per = (np.abs(np.abs(X) - 8.0) < 0.1) & (Y < -54.0) & (Y > -76.5) & ((Y % 1.6) < 0.9)       # dashed peripheral
mk = np.maximum(mk, per)
for s in (-1, 1):                                                                             # lines into each hangar
    mk = np.maximum(mk, (np.abs(X - s * 6.6) < lw / 2) & (Y > -60.0) & (Y < -53.0))
mk = blur(mk.astype(float), 1)
paint_marks(alb, rough, mk, (225, 225, 220))
foul = ((Y > -54.0) & (Y < -53.4)).astype(float)
stripe = ((np.floor((X + 20) / 0.6) % 2) == 0).astype(float)
paint_marks(alb, rough, foul * stripe, (170, 35, 30)); paint_marks(alb, rough, foul * (1 - stripe), (225, 225, 220))
# RAST track grooves and tie-down cups
for s in (-1, 1):
    g = ((np.abs(X - s * 6.6) < 0.12) & (Y > -63.0) & (Y < -53.0)).astype(float)
    h -= g * 2.0; alb *= (1 - g * 0.5)[..., None]
td = np.hypot(((X + 0.75) % 1.5) - 0.75, ((Y + 0.75) % 1.5) - 0.75)
cup = np.clip((0.08 - td) * ppu, 0, 1)
alb = alb * (1 - cup[..., None] * 0.6) + cup[..., None] * 0.6 * srgb((40, 40, 42)); h -= cup * 1.5
scuff = np.clip(blur(blur((rng.random((H, W)) > 0.9996).astype(float), 25, axis=0), 2, axis=1) * 30, 0, 1) * 0.3
alb *= (1 - scuff[..., None] * 0.5)
save("flightdeck_albedo", alb); save("flightdeck_normal", normal_from_height(h, 3.0), srgb=False); save("flightdeck_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ hull sides: two rows (top = port, bow at left; bottom = starboard, bow at right)
YS, YB, L = -77.65, 77.65, 155.3
ZT, ZB = 10.2, -7.0
W, H = 4096, 512
ppu_u = W / L; ppu_v = H / (ZT - ZB)
num = text_mask("80", 256, font_scale=0.62)
_r = np.nonzero(num.max(1) > 0.1)[0]; _c = np.nonzero(num.max(0) > 0.1)[0]
num = num[_r[0]:_r[-1] + 1, _c[0]:_c[-1] + 1]
small = num
def side(starboard):
    vv, uu = np.mgrid[0:H, 0:W]
    z = ZT - vv / ppu_v
    y = (YS + uu / ppu_u) if starboard else (YB - uu / ppu_u)
    blot = fbm((H, W), (4, 40), 5)
    alb = np.ones((H, W, 3)) * srgb((128, 126, 120)) * (1 + (blot - 0.5) * 0.03)[..., None]
    # plate seams: frames every 2.4 m (y), strakes every 2.0 m (z); slight dishing between frames
    sm = np.maximum(line_mask(y, 2.4 * 2, 1.2, ppu_u), line_mask(z - 0.9, 2.0, 1.2, ppu_v) * (z > 1.0))
    h = sm * 0.35 + (np.cos(y / 1.2 * math.pi) * 0.5 + 0.5) * 0.06 * (z > 1.0)
    alb *= (1 - sm * 0.04)[..., None]
    pid = (np.floor(y / 4.8) * 13 + np.floor((z - 0.9) / 2.0)).astype(int)
    alb *= (1 + np.clip(rng.normal(0, 0.015, 4096), -0.025, 0.025)[pid % 4096] + (fbm((H, W), (3, 60), 3) - 0.5) * 0.03)[..., None]
    # touch-up paint rectangles (ref2)
    for k in range(10):
        cy = rng.uniform(-70, 60); cz = rng.uniform(2.0, 6.0)
        m = ((np.abs(y - cy) < rng.uniform(0.6, 2.0)) & (np.abs(z - cz) < rng.uniform(0.3, 0.8))).astype(float)
        alb *= (1 + m * rng.uniform(-0.05, 0.04))[..., None]
    # scuppers / overboard discharges with streaks running down and slightly aft (ref1 shows 6-8)
    disch = [(-60.0, 3.0), (-46.0, 5.6), (-30.0, 5.6), (-18.0, 5.7), (-6.0, 5.7), (6.0, 5.8), (18.0, 6.0), (30.0, 6.6), (44.0, 7.2)]
    if starboard:
        disch = [(yy + 2.0, zz - 0.2) for yy, zz in disch]
    wet = np.zeros((H, W)); rust = np.zeros((H, W)); ports = np.zeros((H, W))
    drip = fbm((H, W), (8, 400), 3)
    for yc, zc in disch:
        dy = y - yc
        ports = np.maximum(ports, ((dy / 0.17) ** 2 + ((z - zc) / 0.11) ** 2 < 1).astype(float))
        below = np.clip((zc - z) / max(zc + 0.3, 0.1), 0, 1) * (z < zc) * (z > -0.3)
        below = np.clip((zc - z) / 2.2, 0, 1) * (z < zc)          # short (2.2 m), nearly vertical weeps
        width = 0.12 + 0.2 * below
        trail = dy + 0.08 * (zc - z) * (z < zc)
        core = np.clip(1 - np.abs(trail) / width, 0, 1) * (z < zc + 0.05) * (z > zc - 2.2)
        fade = np.clip(1.15 - below, 0, 1)
        wet = np.maximum(wet, core * fade * (0.5 + 0.5 * drip))
        if int(abs(yc)) % 3 == 0:
            rust = np.maximum(rust, core * fade * np.clip(1.4 - below * 2.2, 0, 1) * (0.5 + 0.5 * drip))
    # rust weeps under the hawse / stem anchor pocket
    for yc, zc, Lr, wd in ((66.0, 6.2, 3.0, 0.12), (75.0, 7.3, 2.0, 0.08)):
        below = np.clip((zc - z) / Lr, 0, 1) * (z < zc)
        core = np.clip(1 - np.abs(y - yc) / (wd * (1 - 0.5 * below)), 0, 1) * (z < zc) * (z > zc - Lr)
        rust = np.maximum(rust, core * np.clip(1.1 - below, 0, 1) * (0.6 + 0.4 * drip))
    alb = alb * (1 - wet[..., None] * 0.22) + wet[..., None] * 0.22 * srgb((70, 70, 66))
    alb = alb * (1 - rust[..., None] * 0.6) + rust[..., None] * 0.6 * srgb((120, 70, 40))
    alb = alb * (1 - ports[..., None]) + ports[..., None] * srgb((22, 22, 22))
    h = h - ports * 2.0
    salt = np.clip(1 - (z - 0.9) / 1.6, 0, 1) * (z > 0.9) * (0.6 + 0.4 * fbm((H, W), (3, 60), 3)) * np.clip((y + 20) / 60, 0.3, 1)
    alb = alb * (1 - salt[..., None] * 0.16) + salt[..., None] * srgb((185, 186, 182)) * 0.16
    boot = ((z > -0.3) & (z <= 0.9)).astype(float)
    under = (z <= -0.3).astype(float)
    alb = alb * (1 - boot[..., None]) + boot[..., None] * srgb((22, 22, 24)) * (1 + (blot - 0.5) * 0.1)[..., None]
    algae = np.exp(-((z - 0.1) / 0.1) ** 2) * fbm((H, W), (2, 80), 3)
    alb = alb * (1 - algae[..., None] * 0.45) + algae[..., None] * srgb((95, 100, 55)) * 0.45
    alb = alb * (1 - under[..., None]) + under[..., None] * srgb((110, 32, 28)) * (1 + (blot - 0.5) * 0.15)[..., None]
    rough = 0.55 + (blot - 0.5) * 0.1 + salt * 0.15 + wet * 0.1 + rust * 0.15
    rough = rough * (1 - boot) + boot * 0.45
    rough = rough * (1 - under) + under * 0.7
    # bow number "80": white block numerals 2.4 m high with a black drop shadow toward lower aft
    cu = ((60.0 - YS) if starboard else (YB - 60.0)) * ppu_u
    m = stamp(np.zeros((H, W)), num, cu, (ZT - 6.4) * ppu_v, int(3.4 * ppu_u), int(2.4 * ppu_v))
    sh_dx = -3 if starboard else 3
    shadow = np.roll(np.roll(m, 3, 0), sh_dx, 1)
    alb = alb * (1 - shadow[..., None] * 0.85) + shadow[..., None] * srgb((18, 18, 18)) * 0.85
    alb = alb * (1 - m[..., None]) + m[..., None] * srgb((228, 228, 222))
    cu = ((-72.0 - YS) if starboard else (YB + 72.0)) * ppu_u
    m = stamp(np.zeros((H, W)), num, cu, (ZT - 2.6) * ppu_v, int(1.2 * ppu_u), int(0.9 * ppu_v))
    alb = alb * (1 - m[..., None]) + m[..., None] * srgb((30, 30, 30))
    # draft marks at bow and stern
    for yc in (70.5, -73.0):
        for k in range(6):
            tick = ((np.abs(y - yc) < 0.15) & (np.abs(z - (-0.1 - k * 0.6)) < 0.08)).astype(float)
            alb = alb * (1 - tick[..., None]) + tick[..., None] * srgb((215, 215, 210))
    return alb, h, rough
P = side(False); S_ = side(True)
alb = np.concatenate([P[0], S_[0]], 0); h = np.concatenate([P[1], S_[1]], 0); rough = np.concatenate([P[2], S_[2]], 0)
save("hull_albedo", alb); save("hull_normal", normal_from_height(h, 2.0), srgb=False); save("hull_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ transom: u = x (viewer's left = starboard), v = z (-1..4)
W, H = 1024, 256
ppu = W / 18.0
vv, uu = np.mgrid[0:H, 0:W]
X = -9.0 + uu / ppu; Z = 4.0 - vv / ppu
blot = fbm((H, W), (4, 16), 4)
alb = np.ones((H, W, 3)) * srgb((128, 126, 120)) * (1 + (blot - 0.5) * 0.04)[..., None]
nm_ = text_mask("ROOSEVELT", 512, font_scale=0.14)
rows = np.nonzero(nm_.max(1) > 0.1)[0]; cols = np.nonzero(nm_.max(0) > 0.1)[0]
nm_ = nm_[rows[0]:rows[-1] + 1, cols[0]:cols[-1] + 1]
m = stamp(np.zeros((H, W)), nm_, (9.0 - 4.5) * ppu, (4.0 - 2.4) * ppu, int(4.2 * ppu), int(0.5 * ppu))
alb = alb * (1 - m[..., None]) + m[..., None] * srgb((22, 22, 22))
boot = ((Z > -0.3) & (Z <= 0.9)).astype(float)
alb = alb * (1 - boot[..., None]) + boot[..., None] * srgb((22, 22, 24))
under = (Z <= -0.3).astype(float)
alb = alb * (1 - under[..., None]) + under[..., None] * srgb((110, 32, 28))
h = np.zeros((H, W))
for xc in (-0.6, -1.8):                         # Nixie towed-decoy ports, brass rings, port side
    r = np.hypot(X - xc, Z - 1.2)
    ring = ((r > 0.2) & (r < 0.27)).astype(float); hole = (r <= 0.2).astype(float)
    alb = alb * (1 - ring[..., None]) + ring[..., None] * srgb((150, 120, 60))
    alb = alb * (1 - hole[..., None]) + hole[..., None] * srgb((15, 15, 15))
    h += ring * 0.8 - hole * 1.0
rough = 0.55 + (blot - 0.5) * 0.1
save("transom_albedo", alb); save("transom_normal", normal_from_height(h, 3.0), srgb=False); save("transom_orm", orm(rough), srgb=False)
# ------------------------------------------------------------------ 5. window band (u period 1.5 m, v 1.3 m) 256 x 256
N = 256
vv, uu = np.mgrid[0:N, 0:N] / N
u = uu * 1.5; v = (1 - vv) * 1.3
frame = (u > 1.25) | (v < 0.06) | (v > 1.24)
gasket = ((np.abs(u - 1.25) < 0.03) | (np.abs(u) < 0.03) | (np.abs(v - 0.06) < 0.02) | (np.abs(v - 1.24) < 0.02)) & ~frame
sky = np.clip(v / 1.3, 0, 1)
alb = np.ones((N, N, 3)) * srgb((14, 26, 22))
alb = alb * (1 + sky[..., None] * 0.6)
alb[frame] = srgb((140, 143, 145))
alb[gasket] = srgb((25, 25, 25))
rough = np.where(frame, 0.55, 0.06)
h = np.where(frame, 1.0, 0.0) + np.where(gasket, 0.5, 0.0)
save("glass_albedo", alb); save("glass_normal", normal_from_height(blur(h, 1), 4.0), srgb=False); save("glass_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ 6. louvres (horizontal slats, 0.6 m tile) 256
N = 256
vv, uu = np.mgrid[0:N, 0:N] / N
sl = (vv * 6) % 1.0
h = np.where(sl < 0.75, sl / 0.75, (1 - sl) / 0.25)
alb = np.ones((N, N, 3)) * srgb((120, 122, 124)) * (0.55 + 0.45 * h)[..., None]
save("louvre_albedo", alb); save("louvre_normal", normal_from_height(h, 6.0), srgb=False); save("louvre_orm", orm(np.full((N, N), 0.6)), srgb=False)

# ------------------------------------------------------------------ 7. hazard stripe and net
N = 256
vv, uu = np.mgrid[0:N, 0:N] / N
st = (((uu + vv) * 4) % 1.0) < 0.5
alb = np.where(st[..., None], srgb((200, 160, 30)), srgb((25, 25, 25))) * (0.85 + 0.15 * fbm((N, N), (8, 8), 3))[..., None]
save("hazard_albedo", alb)
N = 256
vv, uu = np.mgrid[0:N, 0:N] / N
# open mesh (about 25% cover, so the mips stay under the alpha-scissor threshold and the net reads as mesh, not a wall)
grid = np.clip(np.maximum(line_mask(uu, 0.125, 2.5, N), line_mask(vv, 0.125, 2.5, N)), 0, 1)
save("net_albedo", np.ones((N, N, 3)) * srgb((150, 151, 147)), alpha=grid)
print("TEXGEN DONE")
