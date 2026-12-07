# Generates the LHA (America class) texture sets (albedo / normal / ORM) with numpy inside Blender; helpers from tools/blender/type054b/texgen.py.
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


def nonskid(H, W, ppu, base=(62, 64, 66), lanes=True):
    yy, xx = np.mgrid[0:H, 0:W] / ppu
    grit = fbm((H, W), (max(8, int(H / 4)), max(8, int(W / 4))), 2)
    blot = fbm((H, W), (4 * max(1, H // W), 4 * max(1, W // H)), 5)       # isotropic cells on long maps
    alb = np.ones((H, W, 3)) * srgb(base)
    alb *= (1 + (blot - 0.5) * 0.12 + (grit - 0.5) * 0.14)[..., None]
    if lanes:   # roller lanes about 0.9 m wide running fore-aft (ref3), very faint
        lane = (np.floor(xx / 0.9) % 2) * 0.03 + (fbm((H, W), (2, 24), 3) - 0.5) * 0.04
        alb *= (1 + lane)[..., None]
    h = grit * 1.0
    rough = 0.9 - np.clip((blot - 0.6) * 0.8, 0, 0.2)
    return alb, h, rough, xx, yy

def paint_marks(alb, rough, mk, rgb):
    chip = fbm(mk.shape, (96, 96), 3)
    v = mk * np.clip(0.85 + (chip - 0.5) * 0.8, 0, 1)
    alb[:] = alb * (1 - v[..., None]) + v[..., None] * srgb(rgb)
    rough[:] = rough * (1 - v) + v * 0.8



import sys as _s
_s.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lhalib import (ISL_Y0, ISL_Y1, ELEV_S_Y, ELEV_P_Y, ELEV_HL, ELEV_X0, ELEV_X1, FD_HW, Y_FD0, Y_FD1, Y_FD_AFT, OPEN_HW, HANGAR_Z, OPEN_TOP)

# ------------------------------------------------------------------ paint sets (spec 5): mid neutral haze grey
HULL = (128, 131, 133)                      # mid haze grey, neutral (critic r1: was too pale and blue)
paint_set("paint", (130, 133, 135))
paint_set("paintfit", (128, 131, 133), N=512, tile=2.4, seams=False)
paint_set("radome", (196, 196, 190), N=512, tile=4.0, seams=False, rough0=0.5)
paint_set("array", (140, 146, 150), N=512, tile=1.6, seams=False, rough0=0.45)
N = 512; ppu = N / 1.6
yy, xx = np.mgrid[0:N, 0:N] / ppu
lat = np.maximum(line_mask(yy, 0.1, 1.2, ppu), line_mask(xx, 0.8, 1.0, ppu) * 0.5)
save("array_normal", normal_from_height(lat * 0.5 + fbm((N, N), (32, 32), 2) * 0.15, 2.0), srgb=False)
paint_set("hangarwhite", (186, 186, 180), N=512, tile=4.0, seams=True, rough0=0.7)
paint_set("hangarover", (120, 125, 128), N=512, tile=4.0, seams=True, rough0=0.75)

# island and gallery roofs: grey non-skid
N = 1024; ppu = N / 4.8
alb, h, rough, _, _ = nonskid(N, N, ppu, base=(84, 88, 94))
save("deck_albedo", alb); save("deck_normal", normal_from_height(h, 3.0), srgb=False); save("deck_orm", orm(rough), srgb=False)

# hangar deck: dark grey non-skid with a tie-down cup grid (2 m), tile 8 m
N = 1024; ppu = N / 8.0
alb, h, rough, xx, yy = nonskid(N, N, ppu, base=(92, 94, 95), lanes=False)   # grey non-skid (critic r1: was navy)
td = np.hypot(((xx + 1.0) % 2.0) - 1.0, ((yy + 1.0) % 2.0) - 1.0)
cup = np.clip((0.09 - td) * ppu, 0, 1)
alb = alb * (1 - cup[..., None] * 0.5) + cup[..., None] * 0.5 * srgb((60, 62, 64)); h -= cup * 1.5
scuff = np.clip(blur((rng.random((N, N)) > 0.9993).astype(float), 18, axis=0) * 25, 0, 1) * 0.2
alb *= (1 - scuff[..., None])
save("hangardeck_albedo", alb); save("hangardeck_normal", normal_from_height(h, 3.0), srgb=False); save("hangardeck_orm", orm(rough), srgb=False)

# hangar walls: u along the wall (tile 8 m), v = height above the hangar deck (0..8.2 m): grey dado to 1.5 m, white above
W, H = 1024, 1024
ppu_u = W / 8.0; ppu_v = H / 8.2
vv, uu = np.mgrid[0:H, 0:W]
zz = (H - 1 - vv) / ppu_v; ux = uu / ppu_u
blot = fbm((H, W), (3, 3), 4)
alb = np.ones((H, W, 3)) * srgb((186, 186, 180))
dado = (zz < 1.5).astype(float)
alb = alb * (1 - dado[..., None]) + dado[..., None] * srgb((120, 125, 128))
alb *= (1 + (blot - 0.5) * 0.05)[..., None]
stripe = (np.abs(zz - 1.5) < 0.05).astype(float)
alb = alb * (1 - stripe[..., None]) + stripe[..., None] * srgb((40, 42, 46))
hh = line_mask(ux, 2.0, 2.0, ppu_u) * 0.3 + (np.abs(zz - 1.5) < 0.04) * 0.2
for z0 in (5.2, 5.6):                                   # cable and pipe runs high on the wall
    run = (np.abs(zz - z0) < 0.08).astype(float)
    hh += run * 0.6; alb *= (1 - run * 0.25)[..., None]
grime = np.clip((0.5 - zz) / 0.5, 0, 1) * fbm((H, W), (4, 16), 3) * 0.2
alb *= (1 - grime[..., None])
save("hangarwall_albedo", alb); save("hangarwall_normal", normal_from_height(hh, 2.5), srgb=False)
save("hangarwall_orm", orm(0.7 + (blot - 0.5) * 0.1), srgb=False)

# ------------------------------------------------------------------ elevator platform (unique per platform):
# u = across (inboard 0 -> outboard 1, 15.2 m), v = fore-aft (aft 0 -> fwd 1, 13.7 m): non-skid, red/yellow striped border
W, H = 1024, 1024
LX, LY = ELEV_X1 - ELEV_X0, 2 * ELEV_HL
ppx = W / LX; ppy = H / LY
alb, h, rough, _, _ = nonskid(H, W, ppx, base=(66, 70, 76), lanes=False)
vv, uu = np.mgrid[0:H, 0:W]
x = uu / ppx; y = (H - 1 - vv) / ppy
d_edge = np.minimum.reduce([x, LX - x, y, LY - y])
band = (d_edge < 0.3)                        # thin, worn hazard border (critic r1: too thick and saturated)
diag = (((x + y) / 0.6) % 2.0) < 1.0
fade = (0.55 + 0.25 * fbm((H, W), (16, 16), 3))[..., None]
alb[band & diag] = (alb * (1 - fade) + fade * srgb((150, 60, 52)))[band & diag]
alb[band & ~diag] = (alb * (1 - fade) + fade * srgb((180, 150, 70)))[band & ~diag]
td = np.hypot(((x + 1.0) % 2.0) - 1.0, ((y + 1.0) % 2.0) - 1.0)
cup = np.clip((0.08 - td) * ppx, 0, 1) * (~band)
alb = alb * (1 - cup[..., None] * 0.6) + cup[..., None] * 0.6 * srgb((38, 40, 44)); h -= cup * 1.5
rough[band] = 0.8
save("liftdeck_albedo", alb); save("liftdeck_normal", normal_from_height(h, 3.0), srgb=False); save("liftdeck_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ flight deck unique map (spec 4.6):
# u = x (-18..+18), v = y (stern -128.5 at the bottom .. bow +128.5 at the top), 1024 x 8192 (28 x 32 px/m)
W, H = 1024, 8192
ppx = W / (2 * FD_HW); ppy = H / (Y_FD1 - Y_FD0)
alb, h, rough, _, _ = nonskid(H, W, ppx, base=(70, 73, 76), lanes=False)   # critic r2: lengthwise streaks
vv, uu = np.mgrid[0:H, 0:W]
X = uu / ppx - FD_HW
Y = Y_FD1 - vv / ppy


def rect(x0, x1, y0, y1):
    return ((X >= x0) & (X <= x1) & (Y >= y0) & (Y <= y1)).astype(float)


def seg_mask(p0, p1, w):
    """Soft line segment of width w (m)."""
    ax, ay = p0; bx, by = p1
    dx, dy = bx - ax, by - ay
    L2 = dx * dx + dy * dy
    t = np.clip(((X - ax) * dx + (Y - ay) * dy) / L2, 0, 1)
    d = np.hypot(X - (ax + t * dx), Y - (ay + t * dy))
    return np.clip((w / 2 - d) * ppx + 0.5, 0, 1)


# heat-resistant pads (darker, smoother) under the aft port spots (ref2)
pad = np.maximum.reduce([rect(-17.0, -1.0, -115.0, -81.0), rect(-17.0, -1.0, -81.0, -47.0) * 0.0, rect(-15.5, -1.0, 16.0, 32.0)])
pad = np.maximum(pad, rect(-17.0, -1.0, -81.0, -70.0))
pad = blur(blur(pad, 24, axis=0), 24, axis=1) * (0.7 + 0.3 * fbm((H, W), (64, 8), 3))   # soft-edged
alb = alb * (1 - pad[..., None]) + pad[..., None] * srgb((56, 59, 63)) * (1 + (fbm((H, W), (8, 64), 3) - 0.5) * 0.06)[..., None]
rough = rough * (1 - pad) + pad * 0.75
# jet-blast streaks and tyre scuffs along the tram line, faint
streak = np.clip(blur((rng.random((H, W)) > 0.9994).astype(float), 30, axis=0) * 30, 0, 1) * np.exp(-((X + 9.5) / 6.0) ** 2) * 0.25
alb *= (1 - streak[..., None])
# mottled repaint zones and exhaust/tyre staining (critic r1: deck too clean)
mott = fbm((H, W), (48, 6), 5)
alb *= (1 + (mott - 0.5) * 0.16)[..., None]
stain = np.clip((fbm((H, W), (96, 12), 4) - 0.6) * 4, 0, 1) * 0.22
alb *= (1 - stain[..., None])
# darker re-coated non-skid squares at every landing spot and along the tram line (ref1, ref2, ref7)
SP = [(7.0, 96.0), (-7.5, 92.0), (7.0, 58.0), (-7.5, 58.0), (-7.5, 24.0), (-7.5, -10.0), (-7.5, -64.0), (6.0, -62.0), (-7.5, -98.0)]
pt = np.zeros((H, W))
for sx, sy in SP:
    pt = np.maximum(pt, rect(sx - 8.0, sx + 8.0, sy - 8.0, sy + 8.0))
pt = np.maximum(pt, rect(-12.5, -6.5, -117.0, 120.0) * 0.6)
pt = blur(blur(pt, 10, axis=0), 10, axis=1) * (0.75 + 0.25 * fbm((H, W), (64, 8), 3))
alb *= (1 - pt[..., None] * 0.2)
# tie-down cups (2 m grid)
td = np.hypot(((X + 1.0) % 2.0) - 1.0, ((Y + 1.0) % 2.0) - 1.0)
cup = np.clip((0.08 - td) * ppx, 0, 1)
alb = alb * (1 - cup[..., None] * 0.5) + cup[..., None] * 0.5 * srgb((36, 38, 42)); h -= cup * 1.5

white = np.zeros((H, W)); yellow = np.zeros((H, W)); red = np.zeros((H, W))
yellow = np.maximum(yellow, rect(-9.95, -9.05, -121.5, 127.0))                       # tram line (deck ends at Y_FD_AFT)
yellow = np.maximum(yellow, rect(-17.5, -1.0, 126.2, 127.4))                         # bow bar
white = np.maximum(white, rect(-1.15, -0.85, -121.5, 127.0) * (((Y + 121.5) % 6.0) < 3.0))   # foul line, dashed
# deck edge line
de = 1 - rect(-FD_HW + 0.5, FD_HW - 0.5, Y_FD_AFT + 0.5, Y_FD1 - 0.5)
white = np.maximum(white, (1 - rect(-FD_HW + 0.7, FD_HW - 0.7, Y_FD_AFT + 0.7, Y_FD1 - 0.7)) * (1 - de) * 0.9)
# island foul box (2 m off the island's port face) and elevator cut-out outlines
yellow = np.maximum(yellow, rect(6.35, 6.65, ISL_Y0, ISL_Y1))
yellow = np.maximum(yellow, rect(6.35, 8.5, -47.15, -46.85)); yellow = np.maximum(yellow, rect(6.35, 9.5, ISL_Y1 - 0.15, ISL_Y1 + 0.15))
for s, yc in ((1, ELEV_S_Y), (-1, ELEV_P_Y)):
    xe = s * (ELEV_X0 - 0.5)
    yellow = np.maximum(yellow, rect(min(xe, xe - s * 0.3), max(xe, xe - s * 0.3), yc - ELEV_HL - 0.5, yc + ELEV_HL + 0.5))
    for yy_ in (yc - ELEV_HL - 0.5, yc + ELEV_HL + 0.5):
        yellow = np.maximum(yellow, rect(min(xe, s * FD_HW), max(xe, s * FD_HW), yy_ - 0.15, yy_ + 0.15))
# landing spots: athwartships line, diagonal line-up line, two wheel bars, numeral (spec 4.6)
SPOTS = [(7.0, 96.0), (-7.5, 92.0), (7.0, 58.0), (-7.5, 58.0), (-7.5, 24.0), (-7.5, -10.0), (-7.5, -64.0), (6.0, -62.0), (-7.5, -98.0)]
for n, (sx, sy) in enumerate(SPOTS):
    out = -1 if sx < 0 else 1
    half = 8.0 if out < 0 else 6.0
    white = np.maximum(white, seg_mask((sx - half, sy), (sx + half, sy), 0.3) * ((X > -FD_HW + 1.0) & (X < 6.0 if out < 0 else X < FD_HW - 1.0)))
    a = math.radians(30)
    dx, dy = 7.0 * math.cos(a), 7.0 * math.sin(a)
    white = np.maximum(white, seg_mask((sx + out * dx, sy - dy), (sx - out * dx, sy + dy), 0.25))
    for k in (-1, 1):
        white = np.maximum(white, rect(sx + out * 3.0 + k * 1.2 - 0.15, sx + out * 3.0 + k * 1.2 + 0.15, sy - 2.0, sy + 2.0))
    # spot numeral 2 m high beside the outboard end, top toward the bow
    m = text_mask(str(n + 1), 256)
    cy_px = (Y_FD1 - (sy + 3.2)) * ppy; cx_px = (sx + out * (half - 1.2) + FD_HW) * ppx
    cov = stamp(np.zeros((H, W)), m, cx_px, cy_px, int(2.4 * ppx), int(2.4 * ppy))
    white = np.maximum(white, cov)
# ordnance / fuel station marks along the deck edges
for y in np.arange(-110.0, 120.0, 25.0):
    red = np.maximum(red, rect(-17.6, -16.9, y, y + 0.7))
    red = np.maximum(red, rect(16.9, 17.6, y + 8, y + 8.7))
wear = fbm((H, W), (128, 16), 3)
for mk, rgb in ((yellow, (214, 170, 48)), (white, (226, 226, 222)), (red, (170, 40, 36))):
    mk = mk * np.clip(0.7 + (wear - 0.5) * 1.0, 0, 1)                     # worn, fainter
    paint_marks(alb, rough, mk, rgb)
save("flightdeck_albedo", alb); save("flightdeck_normal", normal_from_height(h, 1.4), srgb=False); save("flightdeck_orm", orm(rough), srgb=False)
del alb, h, rough, X, Y, white, yellow, red, wear, streak, td, cup

# ------------------------------------------------------------------ hull sides: two rows (top = port, bow at left;
# bottom = starboard, bow at right); v covers Z -8..+20. No numbers (runtime decals).
ZB, ZT = -8.0, 20.0
L = Y_FD1 - Y_FD0
W, H = 8192, 2048
Hh = H // 2
ppu_u = W / L; ppu_v = Hh / (ZT - ZB)


def side(starboard):
    vv, uu = np.mgrid[0:Hh, 0:W]
    z = ZT - vv / ppu_v
    y = (Y_FD0 + uu / ppu_u) if starboard else (Y_FD1 - uu / ppu_u)
    blot = fbm((Hh, W), (2, 32), 5)
    alb = np.ones((Hh, W, 3)) * srgb(HULL) * (1 + (blot - 0.5) * 0.05)[..., None]
    h = (blot - 0.5) * 0.1
    # plate seams: strakes every 2.4 m, butts every 6 m; faint oil-canning between frames
    # long horizontal strake seams every 2.4 m, butts only every 12 m and faint (critic r1: square tile grid)
    sm = np.maximum(line_mask(z, 2.4, 2.0, ppu_v), line_mask(y, 12.0, 1.5, ppu_u) * 0.4)
    h += sm * 0.3 + (np.cos(y / 0.6 * math.pi) * 0.5 + 0.5) * 0.03
    alb *= (1 - sm * 0.02)[..., None]
    prng = np.random.default_rng(11 if starboard else 12)
    # shadow and run-off band under the flight-deck overhang and gallery (Z 15.5..18.8), soft-edged
    sh = np.clip((z - 15.5) / 3.3, 0, 1) ** 1.5 * (0.75 + 0.25 * fbm((Hh, W), (2, 48), 3))
    alb *= (1 - sh * 0.35)[..., None]
    # door outlines
    for _ in range(14):
        yc = prng.uniform(-110, 100); zc = prng.uniform(4, 9)
        m = ((np.abs(np.abs(y - yc) - 0.6) < 0.04) & (np.abs(z - zc) < 1.0)) | ((np.abs(np.abs(z - zc) - 1.0) < 0.04) & (np.abs(y - yc) < 0.6))
        h[m] += 0.5
    # rust streaks below scuppers (faint), salt bloom at the waterline
    st = blur((prng.random((Hh, W)) > 0.9997).astype(float), 1, axis=1)
    st = blur(st, 60, axis=0) * (z < 17)
    alb = alb * (1 - np.clip(st * 40, 0, 0.15)[..., None]) + np.clip(st * 40, 0, 0.15)[..., None] * srgb((120, 95, 75))
    # draft marks near bow and stern
    for yd in (110.0, -122.0):
        for zz_ in np.arange(0.5, 8.0, 0.6):
            m = (np.abs(y - yd) < 0.2) & (np.abs(z - zz_) < 0.12)
            alb[m] = srgb((230, 230, 225))
    boot = ((z > -1.4) & (z <= 0.5)).astype(float)                    # deep dark boot top, red only well below (critic r2)
    alb = alb * (1 - boot[..., None]) + boot[..., None] * srgb((34, 35, 37))
    under = (z <= -1.4).astype(float)
    alb = alb * (1 - under[..., None]) + under[..., None] * srgb((92, 44, 40)) * (1 + (blot - 0.5) * 0.1)[..., None]
    rough = 0.55 + (blot - 0.5) * 0.1 - boot * 0.1 + under * 0.15
    return alb, h, rough


P = side(False); S_ = side(True)
alb = np.concatenate([P[0], S_[0]], 0); h = np.concatenate([P[1], S_[1]], 0); rough = np.concatenate([P[2], S_[2]], 0)
save("hull_albedo", alb); save("hull_normal", normal_from_height(h, 2.0), srgb=False); save("hull_orm", orm(rough), srgb=False)
del P, S_, alb, h, rough

# ------------------------------------------------------------------ transom: u = x (viewer's left = starboard), v = z (-2..12)
W, H = 1024, 512
ppu = W / 32.0
vv, uu = np.mgrid[0:H, 0:W]
X = 16.0 - uu / ppu; Z = 12.0 - vv * 14.0 / H
blot = fbm((H, W), (4, 16), 4)
alb = np.ones((H, W, 3)) * srgb(HULL) * (1 + (blot - 0.5) * 0.04)[..., None]
h = np.zeros((H, W))
for xs in (-12.5, 12.5):
    g = (np.abs(X - xs) < 0.25).astype(float)
    alb *= (1 - g * 0.25)[..., None]; h -= g * 0.8
for xs in (-13.0, 13.0):                                  # draft-mark symbols low on the transom
    m = (np.abs(X - xs) < 0.6) & (np.abs(Z - 1.6) < 0.08) | (np.abs(X - xs) < 0.08) & (np.abs(Z - 1.9) < 0.35)
    alb[m] = srgb((230, 230, 225))
boot = ((Z > -1.4) & (Z <= 0.5)).astype(float)
alb = alb * (1 - boot[..., None]) + boot[..., None] * srgb((34, 35, 37))
under = (Z <= -1.4).astype(float)
alb = alb * (1 - under[..., None]) + under[..., None] * srgb((92, 44, 40))
save("transom_albedo", alb); save("transom_normal", normal_from_height(h, 3.0), srgb=False); save("transom_orm", orm(0.55 + (blot - 0.5) * 0.1), srgb=False)

# ------------------------------------------------------------------ glass, louvres, nets, antenna mesh
N = 256
vv, uu = np.mgrid[0:N, 0:N] / N
alb = np.ones((N, N, 3)) * srgb((28, 44, 48)) * (1 + (1 - vv)[..., None] * 0.35)
save("glass_albedo", alb); save("glass_normal", normal_from_height(np.zeros((N, N)), 1.0), srgb=False); save("glass_orm", orm(np.full((N, N), 0.08)), srgb=False)
N = 256
vv, uu = np.mgrid[0:N, 0:N] / N
sl = (vv * 6) % 1.0
h = np.where(sl < 0.75, sl / 0.75, (1 - sl) / 0.25)
frame = np.maximum.reduce([uu < 0.06, uu > 0.94, vv < 0.06, vv > 0.94]).astype(float)
alb = np.ones((N, N, 3)) * srgb((96, 99, 101)) * (0.75 + 0.35 * h)[..., None]
alb = alb * (1 - frame[..., None]) + frame[..., None] * srgb((128, 131, 133))
h = h * (1 - frame) + frame * 1.2
save("louvre_albedo", alb); save("louvre_normal", normal_from_height(h, 6.0), srgb=False); save("louvre_orm", orm(np.full((N, N), 0.6), 0.2), srgb=False)
N = 256
vv, uu = np.mgrid[0:N, 0:N] / N
grid = np.clip(np.maximum(line_mask(uu, 0.125, 2.5, N), line_mask(vv, 0.125, 2.5, N)), 0, 1)
save("net_albedo", np.ones((N, N, 3)) * srgb((120, 122, 120)), alpha=grid)
grid = np.clip(np.maximum(line_mask(uu, 0.0625, 3.0, N), line_mask(vv, 0.0625, 3.0, N)), 0, 1)
save("mesh_albedo", np.ones((N, N, 3)) * srgb((120, 124, 126)), alpha=np.maximum(grid, 0.0))
# island emblem (ref10): keyed from Takeru's photo into emblem_src.png (RGBA), copied as the albedo with alpha
import shutil
shutil.copyfile(os.path.join(os.path.dirname(os.path.abspath(__file__)), "emblem_panel.png"), os.path.join(OUT, "emblem_albedo.png"))   # make_emblem.py
print("TEXGEN DONE")
