# Generates the China Coast Guard Shucha II cutter texture sets (albedo / normal / ORM) with numpy inside Blender; helpers from tools/blender/ddg51/texgen.py.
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
        dn = dents(xx, yy, 1.2, 0.8, fbm((N, N), (6, 6), 3), amp=0.12 * ppu / 70, seed=7)   # sh1 critic: refs show flat plating (pillowing read as crumpled foil)
        h += dn
        alb *= (1 + dn * 0.012 / (0.12 * ppu / 70))[..., None]
        alb *= (1 - sm * 0.035)[..., None]
    # orange-peel fine grain
    h += fbm((N, N), (64, 64), 2) * 0.06
    nrm = normal_from_height(h, 2.5)
    rough = rough0 + (blot - 0.5) * 0.12 + np.clip(st * 3, 0, 0.12)
    save(name + "_albedo", alb)
    save(name + "_normal", nrm, srgb=False)
    save(name + "_orm", orm(rough), srgb=False)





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
    rough = 0.93 - np.clip((blot - 0.6) * 0.5, 0, 0.1)
    return alb, h, rough, xx, yy



def paint_marks(alb, rough, mk, rgb):
    chip = fbm(mk.shape, (96, 96), 3)
    v = mk * np.clip(0.85 + (chip - 0.5) * 0.8, 0, 1)
    alb[:] = alb * (1 - v[..., None]) + v[..., None] * srgb(rgb)
    rough[:] = rough * (1 - v) + v * 0.8



import sys as _s
_s.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from shlib import side_x, z01, kx, Y_STERN, WELL_Y1, MAIN
SRC = os.path.join(os.path.dirname(os.path.abspath(__file__)), "tex_src")


def load_mask(name):
    """Coverage mask (rows top-down) from tex_src/<name>.png (rendered once by make_lettering.py)."""
    im = bpy.data.images.load(os.path.join(SRC, name + ".png"))
    W, H = im.size
    a = np.array(im.pixels[:], dtype=np.float32).reshape(H, W, im.channels)[::-1]
    bpy.data.images.remove(im)
    return a[..., :3].mean(-1).astype(np.float64)


def place(dst_shape, mask, x0, y0, w, h):
    """Resample mask (bilinear-ish via nearest on a 2x grid) into a w x h px box at (x0, y0) of an H x W canvas."""
    H, W = dst_shape
    cov = np.zeros((H, W))
    w, h = max(1, int(w)), max(1, int(h))
    ys = np.clip((np.arange(h) + 0.5) * mask.shape[0] / h, 0, mask.shape[0] - 1).astype(int)
    xs = np.clip((np.arange(w) + 0.5) * mask.shape[1] / w, 0, mask.shape[1] - 1).astype(int)
    m = mask[ys][:, xs]
    x0, y0 = int(x0), int(y0)
    sx0, sy0 = max(0, -x0), max(0, -y0)
    x1, y1 = min(W, x0 + w), min(H, y0 + h)
    if x1 > max(0, x0) and y1 > max(0, y0):
        cov[max(0, y0):y1, max(0, x0):x1] = m[sy0:sy0 + y1 - max(0, y0), sx0:sx0 + x1 - max(0, x0)]
    return cov


def dilate(m, r):
    out = m.copy()
    for dy in range(-r, r + 1):
        for dx in range(-r, r + 1):
            if dx * dx + dy * dy <= r * r:
                out = np.maximum(out, np.roll(np.roll(m, dy, 0), dx, 1))
    return out


# CCG colours (spec 6), kept a little under pure white so sunlit faces keep shading in game
WHITE = (230, 234, 235)          # sh1 critic: shaded sides read grey; refs are clearly white
paint_set("paint", WHITE)
paint_set("soffit", (176, 180, 182), N=512, seams=False)
paint_set("paintfit", (232, 236, 236), N=512, tile=2.4, seams=False)
paint_set("radome", (222, 224, 222), N=512, tile=4.0, seams=False, rough0=0.4)
paint_set("shell", (150, 154, 156), N=512, tile=2.4, seams=False)

# roll-up shutter: light grey, 0.12 m slats in the normal map, dirt in the grooves
N = 512; ppu = N / 2.4
yy, xx = np.mgrid[0:N, 0:N] / ppu
_s2 = np.sin(((yy / 0.12) % 1.0) * math.pi) ** 0.6
groove = line_mask(yy, 0.12, 1.3, ppu)
_a = np.ones((N, N, 3)) * srgb((178, 184, 188)) * (1 + (fbm((N, N), (4, 4), 4) - 0.5) * 0.05)[..., None]
_a *= (1 - groove * 0.2 * (0.6 + 0.8 * fbm((N, N), (2, 16), 3)))[..., None]
save("shutter_albedo", _a); save("shutter_normal", normal_from_height(_s2, 1.8), srgb=False)
save("shutter_orm", orm(0.45 + groove * 0.2), srgb=False)

# green non-skid decks (spec 6: (38, 92, 70)); dark scuff lanes
DECK = (34, 76, 58)              # sh1 critic: sunlit decks washed out to mint; refs ~40,80,63
N = 1024; ppu = N / 4.8
alb, h, rough, _, _ = nonskid(N, N, ppu, base=DECK)
save("deck_albedo", alb); save("deck_normal", normal_from_height(h, 3.0), srgb=False); save("deck_orm", orm(rough), srgb=False)
alb, h, rough, _, _ = nonskid(512, 512, 512 / 4.8, base=(120, 124, 122), lanes=False)
save("decklight_albedo", alb); save("decklight_normal", normal_from_height(h, 3.0), srgb=False); save("decklight_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ flight deck unique map: u = x (-7.6 .. 7.6), v = y (-49.0 .. -17.2)
FX = kx(6.7)
FD0, FD1 = WELL_Y1, Y_STERN
W, H = 1024, int(1024 * (FD0 - FD1) / (2 * FX))
ppu = W / (2 * FX)
alb, h, rough, xx, yy = nonskid(H, W, ppu, base=DECK, lanes=False, pj_k=0.4)
X = xx - FX; Y = FD0 - yy
SPY = -40.8
r = np.hypot(X, Y - SPY)
soot = np.clip(1 - np.abs(r - 2.5) / 2.5, 0, 1) * fbm(X.shape, (6, 40), 4)
alb *= (1 - soot * 0.12)[..., None]
YEL = (224, 200, 50)
HS = 1.15                        # sh1 critic: circles span ~80% of the beam in ref2/ref3
rings = ((np.abs(r - (11.2 * HS / 2 - 0.15)) < 0.15) | (np.abs(r - (8.4 * HS / 2 - 0.15)) < 0.15)).astype(float)
paint_marks(alb, rough, blur(rings, 1), YEL)
disc = (r < 3.65 * HS / 2).astype(float)
rim = ((r < 3.65 * HS / 2 + 0.1) & (r >= 3.65 * HS / 2)).astype(float)
paint_marks(alb, rough, blur(rim, 1), YEL)
paint_marks(alb, rough, blur(disc, 1), (26, 26, 28))
# "H" and "1301", tops toward the stern (spec 6): letters drawn upright in a box then rotated so up = -Y (down the image)
hm = load_mask("helo_h")[::-1, ::-1]
nm = load_mask("num_deck")[::-1, ::-1]
def deck_text(mask, cx, cy, char_h):
    # in the image, +v (down) = -Y = toward the stern; a 180 deg turn of the upright mask puts the tops sternwards
    hpx = char_h * ppu; wpx = hpx * mask.shape[1] / mask.shape[0]
    return place((H, W), mask, (cx + FX) * ppu - wpx / 2, (FD0 - cy) * ppu - hpx / 2, wpx, hpx)
paint_marks(alb, rough, blur(deck_text(hm, 0.0, SPY, 2.0 * HS), 1), (232, 232, 228))
paint_marks(alb, rough, blur(deck_text(nm, 0.0, -44.2, 1.4 * HS), 1), (232, 232, 228))
td = np.hypot(((X + 0.75) % 1.5) - 0.75, ((Y + 0.75) % 1.5) - 0.75)                   # tie-down grid, 1.5 m
cup = np.clip((0.05 - td) * ppu, 0, 1) * (r > 3.65 * HS / 2 + 0.2)
alb = alb * (1 - cup[..., None] * 0.6) + cup[..., None] * 0.6 * srgb((24, 30, 28)); h -= cup * 1.5
oil = np.clip(fbm((H, W), (10, 10), 4) - 0.68, 0, 1) * 3 * np.clip(1 - r / 6, 0, 1)
alb *= (1 - oil[..., None] * 0.3)
save("flightdeck_albedo", alb); save("flightdeck_normal", normal_from_height(h, 3.0), srgb=False); save("flightdeck_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ hull sides: two rows (top = port, bow at left; bottom = starboard, bow at right)
YS, YB = -49.2, 49.2
L = YB - YS
ZT, ZB = 7.6, -5.2
W, H = 6144, 800
ppu_u = W / L; ppu_v = H / (ZT - ZB)
BOOT = 0.2
RED = (196, 30, 34); BLUE = (28, 44, 120); LBLUE = (46, 80, 146); BLK = (25, 25, 28)
T33 = math.tan(math.radians(33))
STRIPES = [(BLUE, 0.75), (None, 0.3), (RED, 1.5), (None, 0.5), (BLUE, 0.5), (None, 0.5), (BLUE, 0.5), (None, 0.45), (BLUE, 0.5)]
ZH_M = dilate(load_mask("ccg_zh"), 3)
EN_M = load_mask("ccg_en")
NUM_M = load_mask("num_bow")


def side(starboard):
    vv, uu = np.mgrid[0:H, 0:W]
    z = ZT - vv / ppu_v
    y = (YS + uu / ppu_u) if starboard else (YB - uu / ppu_u)
    blot = fbm((H, W), (4, 40), 5)
    alb = np.ones((H, W, 3)) * srgb(WHITE) * (1 + (blot - 0.5) * 0.05)[..., None]
    # plate grid: strakes 2.2 m, butts 6.5 m, shallow weld grooves; low dishing between 0.6 m frames
    sm = np.maximum(line_mask(y, 6.5, 1.2, ppu_u), line_mask(z - 0.4, 2.2, 1.2, ppu_v) * (z > BOOT + 0.2))
    dn = dents(y, z - 0.4, 0.6, 0.8, fbm((H, W), (6, 60), 3), amp=0.1, seed=11 + int(starboard)) * (z > BOOT + 0.2)
    h = -sm * 0.1 + dn + (fbm((H, W), (6, 60), 3) - 0.5) * 0.08
    alb *= (1 + dn * 0.01 / 0.1)[..., None]
    alb *= (1 - sm * 0.03)[..., None]
    pid = (np.floor(y / 6.5) * 13 + np.floor((z - 0.4) / 2.2)).astype(int)
    alb *= (1 + np.clip(rng.normal(0, 0.012, 4096), -0.025, 0.025)[pid % 4096])[..., None]
    # bow stripes, parallel to the stem (top forward, 33 deg from vertical), deck edge to the waterline
    yd = y + (6.3 - z) * T33                                             # stripe coordinate at deck level
    y0 = 25.6
    for col, wdt in STRIPES:
        if col is not None:
            m = ((yd <= y0) & (yd > y0 - wdt) & (z > BOOT)).astype(float)
            m = blur(m, 1)
            alb = alb * (1 - m[..., None]) + m[..., None] * srgb(col)
        y0 -= wdt
    # lettering: Chinese toward the bow on both sides (spec 6)
    def text(mask, ya, yb, za, zb):                                      # ya > yb (bow end first)
        if starboard:
            x0 = (yb - YS) * ppu_u; w = (ya - yb) * ppu_u
        else:
            x0 = (YB - ya) * ppu_u; w = (ya - yb) * ppu_u
        return place((H, W), mask, x0, (ZT - zb) * ppu_v, w, (zb - za) * ppu_v)
    zh = text(ZH_M, 13.8, 4.7, 2.4, 4.5)          # sh1 critic: ~10% larger
    en = text(EN_M, 4.2, -17.0, 2.4, 4.5)
    num = text(NUM_M, 31.0, 25.4, 2.6, 5.0)       # sh1 critic: ~40% of the freeboard
    for m, col in ((zh, LBLUE), (en, LBLUE), (num, BLK)):
        m = blur(m, 1)
        alb = alb * (1 - m[..., None]) + m[..., None] * srgb(col) * (1 + (blot[..., None] - 0.5) * 0.06)
    # portholes 0.4 m at Z 5.0 from Y +8 to -13, mostly in pairs 0.9 apart (spec 3, ref4); rims in the normal map
    rec = np.zeros((H, W)); rimh = np.zeros((H, W))
    yc = 7.6
    k = 0
    while yc > -13.0:
        for yy_ in ((yc, yc - 0.9) if k % 3 != 2 else (yc,)):
            d = np.hypot(y - yy_, z - 5.0)
            rec = np.maximum(rec, np.clip((0.2 - d) * ppu_u, 0, 1))
            rimh = np.maximum(rimh, np.clip(1 - np.abs(d - 0.24) / 0.04, 0, 1))
        yc -= 2.3 if k % 3 != 2 else 1.6
        k += 1
    # anchor pockets: black square recess 1.3 x 1.4 at Y 32.7, Z 2.7
    pocket = ((np.abs(y - 32.7) < 0.65) & (np.abs(z - 2.7) < 0.7)).astype(float)
    rec = np.maximum(rec, blur(pocket, 1))
    rimh = np.maximum(rimh, ((np.abs(np.abs(y - 32.7) - 0.7) < 0.06) & (np.abs(z - 2.7) < 0.75)) |
                      ((np.abs(np.abs(z - 2.7) - 0.75) < 0.06) & (np.abs(y - 32.7) < 0.75)))
    wet = np.zeros((H, W))
    drip = fbm((H, W), (8, 400), 3)
    for yc_, zt_ in ((32.7, 2.0), (-20.0, 3.5), (-30.0, 3.5), (-6.0, 4.75), (2.0, 4.75), (-12.0, 4.75), (40.0, 6.0), (20.0, 6.1)):
        core = np.clip(1 - np.abs(y - yc_) / 0.2, 0, 1) * (z < zt_) * (z > BOOT + 0.3) * np.clip(1 - (zt_ - z) / 2.8, 0, 1)
        wet = np.maximum(wet, core * (0.6 + 0.4 * drip))                 # rust weeps under pockets, scuppers, portholes
    alb = alb * (1 - wet[..., None] * 0.28) + wet[..., None] * 0.28 * srgb((150, 104, 70))
    low = np.clip((2.0 - z) / 1.5, 0, 1) * (z > BOOT) * (0.85 + 0.3 * fbm((H, W), (3, 60), 4))   # spray grime low down
    alb *= (1 - low * 0.08)[..., None]
    stk = blur(rng.random((H, W)) ** 8, 1, axis=1)
    stk = blur(stk, 24, axis=0) * fbm((H, W), (2, 80), 3) * (z > BOOT + 0.3)
    alb *= (1 - np.clip(stk * 14, 0, 0.1))[..., None]
    alb = alb * (1 - rec[..., None]) + rec[..., None] * srgb((22, 24, 26))
    h = h - rec * 1.5 + rimh * 0.8
    red = (z <= BOOT).astype(float)
    alb = alb * (1 - red[..., None]) + red[..., None] * srgb((108, 26, 24)) * (1 + (blot - 0.5) * 0.12)[..., None]
    scum = np.clip(1 - np.abs(z - BOOT + 0.12) / 0.12, 0, 1) * (0.5 + 0.5 * fbm((H, W), (3, 90), 4))
    alb = alb * (1 - scum[..., None] * 0.25) + scum[..., None] * 0.25 * srgb((170, 150, 120))
    haze = np.clip((-1.5 - z) / 2.0, 0, 1) * fbm((H, W), (3, 30), 4)
    alb = alb * (1 - haze[..., None] * 0.25) + haze[..., None] * 0.25 * srgb((96, 70, 56))
    rough = 0.45 + (blot - 0.5) * 0.08 + wet * 0.1
    rough = rough * (1 - red) + red * 0.75
    for yc_ in (44.0, -1.0, -47.5):                                     # draught marks (white on red, black on white)
        for k in range(10):
            zz = 0.8 - k * 0.5
            tick = ((np.abs(y - yc_) < 0.12) & (np.abs(z - zz) < 0.06)).astype(float)
            col = (230, 230, 226) if zz <= BOOT else BLK
            alb = alb * (1 - tick[..., None]) + tick[..., None] * srgb(col)
    return alb, h, rough


P = side(False); S_ = side(True)
alb = np.concatenate([P[0], S_[0]], 0); h = np.concatenate([P[1], S_[1]], 0); rough = np.concatenate([P[2], S_[2]], 0)
save("hull_albedo", alb); save("hull_normal", normal_from_height(h, 2.0), srgb=False); save("hull_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ transom: u = x (viewer's left = starboard), v = z (-1.2 .. 3.8); 0.9 m panel grid
TW = kx(6.6)
W, H = 1024, int(1024 * 5.0 / (2 * TW))
ppu = W / (2 * TW)
vv, uu = np.mgrid[0:H, 0:W]
X = TW - uu / ppu; Z = 3.8 - vv / ppu
blot = fbm((H, W), (4, 16), 4)
alb = np.ones((H, W, 3)) * srgb(WHITE) * (1 + (blot - 0.5) * 0.04)[..., None]
sm = np.maximum(line_mask(X, 0.9, 1.4, ppu), line_mask(Z, 0.9, 1.4, ppu))
h = -sm * 0.35; alb *= (1 - sm * 0.06)[..., None]
for k in range(9):
    tick = (np.abs(X - 0.6) < 0.1) & (np.abs(Z - (0.8 - k * 0.2)) < 0.04)
    alb = alb * (1 - tick[..., None]) + tick[..., None] * srgb(BLK if Z.mean() > 0 else (230, 230, 226))
for cx in (-4.0, 4.0):
    wet = np.clip(1 - np.abs(X - cx) / 0.22, 0, 1) * (Z < 3.6) * (Z > 1.0)
    alb = alb * (1 - wet[..., None] * 0.25) + wet[..., None] * 0.25 * srgb((150, 104, 70))
red = (Z <= BOOT).astype(float)
alb = alb * (1 - red[..., None]) + red[..., None] * srgb((108, 26, 24))
rough = 0.45 + (blot - 0.5) * 0.1
save("transom_albedo", alb); save("transom_normal", normal_from_height(h, 3.0), srgb=False); save("transom_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ store walls
N = 512
vv, uu = np.mgrid[0:N, 0:N] / N
alb = np.ones((N, N, 3)) * srgb((150, 153, 150)) * (1 + (fbm((N, N), (8, 8), 4) - 0.5) * 0.06)[..., None]
pj = np.maximum(line_mask(uu * 2.4, 1.2, 1.0, N / 2.4), line_mask(vv * 2.4, 2.4, 1.0, N / 2.4))
alb *= (1 - pj * 0.1)[..., None]
save("hangarwall_albedo", alb); save("hangarwall_normal", normal_from_height(pj * 0.5, 2.0), srgb=False); save("hangarwall_orm", orm(np.full((N, N), 0.6)), srgb=False)

# ------------------------------------------------------------------ glass, louvres, grating, funnel black
N = 128
vv, uu = np.mgrid[0:N, 0:N] / N
alb = np.ones((N, N, 3)) * srgb((22, 46, 42)) * (1 + (1 - vv)[..., None] * 0.3)   # sh1 critic: green-tinted panes (ref12)
save("glass_albedo", alb); save("glass_normal", normal_from_height(np.zeros((N, N)), 1.0), srgb=False); save("glass_orm", orm(np.full((N, N), 0.08)), srgb=False)
N = 256
vv, uu = np.mgrid[0:N, 0:N] / N
sl = (vv * 6) % 1.0
h = np.where(sl < 0.75, sl / 0.75, (1 - sl) / 0.25)
save("louvredark_albedo", np.ones((N, N, 3)) * srgb((26, 26, 28)) * (0.55 + 0.6 * h)[..., None])
save("louvre_normal", normal_from_height(h, 6.0), srgb=False); save("louvre_orm", orm(np.full((N, N), 0.6), 0.3), srgb=False)
N = 512; ppu = N / 0.6
yy, xx = np.mgrid[0:N, 0:N] / ppu
bars = np.maximum(line_mask(xx, 0.04, 5.0, ppu), line_mask(yy, 0.12, 4.0, ppu))
_a = np.ones((N, N, 3)) * srgb((40, 42, 44)) * (1 - bars[..., None]) + bars[..., None] * srgb((200, 204, 204))
save("grating_albedo", _a); save("grating_normal", normal_from_height(bars, 2.0), srgb=False); save("grating_orm", orm(0.6 - bars * 0.1), srgb=False)
N = 512; ppu = N / 3.0
yy, xx = np.mgrid[0:N, 0:N] / ppu
blot = fbm((N, N), (4, 4), 5)
_a = np.ones((N, N, 3)) * srgb((26, 26, 28)) * (0.85 + 0.3 * blot)[..., None]
save("funnelblack_albedo", _a); save("funnelblack_normal", normal_from_height(blot * 0.15, 2.0), srgb=False)
save("funnelblack_orm", orm(0.85 + 0.1 * blot), srgb=False)

# ------------------------------------------------------------------ decals: PRC flag, crest, LED name board, wheelhouse fascia
W, H = 512, 341
vv, uu = np.mgrid[0:H, 0:W]
fx, fy = uu / W * 30, vv / H * 20                                        # flag grid 30 x 20
alb = np.ones((H, W, 3)) * srgb((222, 41, 16))
def star(cx, cy, R, rot=0.0):
    """Five-pointed star (outer radius R, one point toward angle rot + 90 deg) by even-odd point-in-polygon."""
    pts = []
    for k in range(10):
        r_ = R if k % 2 == 0 else R * 0.382
        a = rot + math.pi / 2 + k * math.pi / 5
        pts.append((cx + r_ * math.cos(a), cy - r_ * math.sin(a)))
    inside = np.zeros(fx.shape, bool)
    for (x0, y0), (x1, y1) in zip(pts, pts[1:] + pts[:1]):
        c = ((y0 > fy) != (y1 > fy)) & (fx < (x1 - x0) * (fy - y0) / (y1 - y0 + 1e-12) + x0)
        inside ^= c
    return inside.astype(float)


m = star(5, 5, 3)
for cx, cy in ((10, 2), (12, 4), (12, 7), (10, 9)):
    m = np.maximum(m, star(cx, cy, 1, -math.atan2(5 - cy, 5 - cx) - math.pi / 2))
alb = alb * (1 - m[..., None]) + m[..., None] * srgb((255, 222, 0))
alb *= (1 + (fbm((H, W), (4, 4), 3) - 0.5) * 0.1)[..., None]
save("flag_albedo", alb); save("flag_orm", orm(np.full((H, W), 0.8)), srgb=False)
# crest: red shield with gold stars and anchor inside a silver wreath (spec 6)
N = 512
vv, uu = np.mgrid[0:N, 0:N] / N
X, Y = uu - 0.5, 0.55 - vv
alb = np.ones((N, N, 3)) * srgb(WHITE)
wr = (np.abs(np.hypot(X, Y + 0.02) - 0.40) < 0.06) & (Y < 0.25)
alb = alb * (1 - wr[..., None]) + wr[..., None] * srgb((168, 172, 176))
sh = (np.abs(X) < 0.26 - np.clip(-Y - 0.05, 0, 1) * 0.8) & (Y < 0.3) & (Y > -0.38)
alb = alb * (1 - sh[..., None]) + sh[..., None] * srgb((196, 30, 34))
gold = (np.abs(np.abs(X) - 0.0) < 0.025) & (Y > -0.25) & (Y < 0.12) | (np.abs(Y + 0.17) < 0.025) & (np.abs(X) < 0.12)
for cx, cy in ((0.0, 0.2), (-0.13, 0.16), (0.13, 0.16)):
    gold = gold | (np.hypot(X - cx, Y - cy) < 0.035)
alb = alb * (1 - gold[..., None]) + gold[..., None] * srgb((232, 190, 60))
CREST_ALB = alb.copy()
save("crest_albedo", alb); save("crest_orm", orm(np.full((N, N), 0.45)), srgb=False)
# LED board: black panel, red dot-matrix characters
W, H = 1024, 100
led = load_mask("led")
cov = place((H, W), led, 40, 12, 944, 76)
vv, uu = np.mgrid[0:H, 0:W]
dots = (np.hypot((uu % 6) - 3, (vv % 6) - 3) < 2.2).astype(float)
alb = np.ones((H, W, 3)) * srgb((18, 18, 20))
lit = (cov > 0.4) * dots
alb = alb * (1 - lit[..., None]) + lit[..., None] * srgb((240, 30, 24))
save("ledboard_albedo", alb); save("ledboard_orm", orm(np.full((H, W), 0.3)), srgb=False)
# fascia: white plate with black characters "中国 · 海警" and a small crest in the gap
W, H = 2048, 128
fa = dilate(load_mask("fascia")[::2, ::2], 3)              # sh2 critic: strokes read thin and pale -> heavier, near-black
cov = np.clip(place((H, W), fa, 480, 34, 1088, 88) * 1.4, 0, 1)   # sh3: sit low, clear of the roof lip
alb = np.ones((H, W, 3)) * srgb(WHITE)
alb = alb * (1 - cov[..., None]) + cov[..., None] * srgb((14, 14, 16))
# the funnel crest (round badge) in the gap between the characters
_vv, _uu = np.mgrid[0:H, 0:W]
_r = 46
_in = np.hypot(_uu - 1024, _vv - 78) < _r * 0.96
_cy = np.clip(((_vv - 78 + _r) / (2 * _r) * CREST_ALB.shape[0]).astype(int), 0, CREST_ALB.shape[0] - 1)
_cx = np.clip(((_uu - 1024 + _r) / (2 * _r) * CREST_ALB.shape[1]).astype(int), 0, CREST_ALB.shape[1] - 1)
alb = np.where(_in[..., None], CREST_ALB[_cy, _cx], alb)
save("fascia_albedo", alb); save("fascia_orm", orm(np.full((H, W), 0.45)), srgb=False)
print("TEXGEN DONE")
