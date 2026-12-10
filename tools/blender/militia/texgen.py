# Generates the maritime militia vessel texture sets (albedo / normal / ORM) with numpy inside Blender; helpers from tools/blender/ddg51/texgen.py.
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
from mmlib import Y_STERN, Y_BOW


# ------------------------------------------------------------------ colours (spec 4; sunlit whites kept below the clip that
# greys hit, the Shucha white 230 read correctly in game, so white stays a little under it)
WHITE = (240, 241, 238)          # mm1: superstructure read light grey in game; ref1 is clearly white (Shucha lesson)
BLUE = (34, 98, 168)              # ref1 sunlit 76,157,228 / shaded 6,50,122 -> estimated albedo
DECK_RED = (88, 52, 42)
DECK_GREEN = (46, 77, 62)          # mm1 critic: roofs read mint green from RTS height

paint_set("paint", WHITE)
paint_set("soffit", (168, 172, 170), N=512, seams=False)
paint_set("paintfit", (216, 220, 216), N=512, tile=2.4, seams=False)
paint_set("bluepaint", BLUE, N=512, tile=2.4, seams=False, rough0=0.5)
paint_set("boom", (200, 214, 226), N=512, tile=2.4, seams=False, rough0=0.45)
paint_set("radome", (222, 224, 222), N=512, tile=4.0, seams=False, rough0=0.4)

# white steel doors: frame, six dogs and a handle in the normal map (the door plate is 0.7 x 1.8, UV box tile 2.4)
N = 512; ppu = N / 2.4
yy, xx = np.mgrid[0:N, 0:N] / ppu
u = (xx % 2.4); v = (yy % 2.4)
_a = np.ones((N, N, 3)) * srgb((206, 210, 206)) * (1 + (fbm((N, N), (4, 4), 4) - 0.5) * 0.06)[..., None]
edge = np.maximum(line_mask(xx, 0.7, 4.0, ppu), line_mask(yy, 1.8, 4.0, ppu))
dogs = np.zeros((N, N))
for k in range(12):
    cx, cy = (0.06 + (k % 2) * 0.58), 0.3 + (k // 2) * 0.3
    dogs = np.maximum(dogs, np.clip(1 - np.hypot(((u % 0.7) - cx), ((v % 1.8) - cy)) / 0.035, 0, 1))
h = edge * 0.6 + dogs * 1.2
_a *= (1 - dogs * 0.3)[..., None]
save("door_albedo", _a); save("door_normal", normal_from_height(h, 2.0), srgb=False); save("door_orm", orm(0.45 + edge * 0.1), srgb=False)

# ------------------------------------------------------------------ decks: red-oxide steel (worn walk lines) and green upper decks
N = 1024; ppu = N / 4.8
alb, h, rough, xx, yy = nonskid(N, N, ppu, base=DECK_RED, lanes=False)
wear = np.clip(fbm((N, N), (3, 3), 5) - 0.55, 0, 1) * 2.5
alb = alb * (1 - wear[..., None] * 0.5) + wear[..., None] * 0.5 * srgb((92, 90, 86))      # walked to grey steel
rust = np.clip(fbm((N, N), (8, 8), 4) - 0.62, 0, 1) * 3
alb = alb * (1 - rust[..., None] * 0.4) + rust[..., None] * 0.4 * srgb((120, 62, 36))
save("deck_albedo", alb); save("deck_normal", normal_from_height(h, 3.0), srgb=False); save("deck_orm", orm(rough), srgb=False)
alb, h, rough, _, _ = nonskid(N, N, ppu, base=DECK_GREEN)
fade = fbm((N, N), (3, 3), 4)
alb *= (1 + (fade - 0.5) * 0.12)[..., None]
save("deckgreen_albedo", alb); save("deckgreen_normal", normal_from_height(h, 3.0), srgb=False); save("deckgreen_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ canvas covers, tyres, rope, galvanised grey, soot
N = 512; ppu = N / 2.4
yy, xx = np.mgrid[0:N, 0:N] / ppu
weave = (np.sin(xx * 2 * math.pi / 0.006) * np.sin(yy * 2 * math.pi / 0.006)) * 0.1
lash = line_mask(yy, 0.45, 3.0, ppu)
fold = fbm((N, N), (5, 5), 4)
_a = np.ones((N, N, 3)) * srgb((104, 108, 100)) * (0.85 + 0.3 * fold)[..., None] * (1 - lash * 0.25)[..., None]
save("canvas_albedo", _a); save("canvas_normal", normal_from_height(fold * 2.0 + lash * 0.8 + weave, 2.0), srgb=False)
save("canvas_orm", orm(0.9 + 0.0 * fold), srgb=False)
tread = (np.sin(xx * 2 * math.pi / 0.08) > 0.3).astype(float) * 0.6 + fbm((N, N), (32, 32), 2) * 0.3
_a = np.ones((N, N, 3)) * srgb((26, 26, 28)) * (0.8 + 0.4 * fbm((N, N), (4, 4), 4))[..., None]
salt = np.clip(fbm((N, N), (6, 6), 4) - 0.6, 0, 1) * 1.5
_a = _a * (1 - salt[..., None] * 0.4) + salt[..., None] * 0.4 * srgb((120, 120, 116))
save("tyre_albedo", _a); save("tyre_normal", normal_from_height(tread, 2.0), srgb=False); save("tyre_orm", orm(0.88 - tread * 0.05), srgb=False)
strand = (np.sin((xx + yy) * 2 * math.pi / 0.03) * 0.5 + 0.5)
_a = np.ones((N, N, 3)) * srgb((158, 144, 108)) * (0.8 + 0.25 * strand)[..., None]
save("rope_albedo", _a); save("rope_normal", normal_from_height(strand, 2.0), srgb=False); save("rope_orm", orm(np.full((N, N), 0.95)), srgb=False)
paint_set("grey", (122, 126, 128), N=512, tile=2.4, seams=False, rough0=0.6)
paint_set("cranebase", (150, 158, 160), N=512, tile=2.4, seams=False, rough0=0.55)

# ------------------------------------------------------------------ hull sides: two rows (top = port, bow at left; bottom = starboard, bow at right)
YS, YB = Y_STERN - 0.4, Y_BOW + 0.4
L = YB - YS
ZT, ZB = 5.4, -4.0
W, H = 4096, 680
ppu_u = W / L; ppu_v = H / (ZT - ZB)
BOOT = 0.0          # mm2 critic: ref1 shows blue down to the water (0.25 showed a red band in a seaway)
BLK = (25, 25, 28)


SRC = os.path.join(os.path.dirname(os.path.abspath(__file__)), "tex_src")


def load_mask(name):
    """Coverage mask (rows top-down) from tex_src/<name>.png (rendered once by make_lettering.py)."""
    im = bpy.data.images.load(os.path.join(SRC, name + ".png"))
    W_, H_ = im.size
    a = np.array(im.pixels[:], dtype=np.float32).reshape(H_, W_, im.channels)[::-1]
    bpy.data.images.remove(im)
    return a[..., :3].mean(-1).astype(np.float64)


def place(dst_shape, mask, x0, y0, w, h):
    H_, W_ = dst_shape
    cov = np.zeros((H_, W_))
    w, h = max(1, int(w)), max(1, int(h))
    ys = np.clip((np.arange(h) + 0.5) * mask.shape[0] / h, 0, mask.shape[0] - 1).astype(int)
    xs = np.clip((np.arange(w) + 0.5) * mask.shape[1] / w, 0, mask.shape[1] - 1).astype(int)
    m = mask[ys][:, xs]
    x0, y0 = int(x0), int(y0)
    cov[y0:y0 + h, x0:x0 + w] = m[: max(0, min(h, H_ - y0)), : max(0, min(w, W_ - x0))]
    return cov


PREFIX = load_mask("prefix_zh")
_q = PREFIX.shape[1] // 4                       # four equal glyph cells: reverse their order for the starboard side
PREFIX_R = np.concatenate([PREFIX[:, k * _q:(k + 1) * _q] for k in (3, 2, 1, 0)], 1)


def side(starboard):
    vv, uu = np.mgrid[0:H, 0:W]
    z = ZT - vv / ppu_v
    y = (YS + uu / ppu_u) if starboard else (YB - uu / ppu_u)
    blot = fbm((H, W), (4, 40), 5)
    alb = np.ones((H, W, 3)) * srgb(BLUE) * (1 + (blot - 0.5) * 0.07)[..., None]
    # roller-painted patches in a slightly different blue
    patch = (fbm((H, W), (6, 60), 3) > 0.7).astype(float)
    patch = blur(patch, 2)
    alb *= (1 + patch * 0.025)[..., None]
    # plate grid: strakes 1.6 m, butts 2.4 m (fishing-vessel plating), welds; wavy plating between 0.5 m frames
    sm = np.maximum(line_mask(y, 2.4, 1.2, ppu_u), line_mask(z - 0.3, 1.6, 1.2, ppu_v) * (z > BOOT + 0.2))
    dn = dents(y, z - 0.3, 0.5, 0.8, fbm((H, W), (6, 60), 3), amp=0.35, seed=11 + int(starboard)) * (z > BOOT + 0.2)
    h = -sm * 0.12 + dn + (fbm((H, W), (6, 60), 3) - 0.5) * 0.08
    alb *= (1 + dn * 0.02)[..., None]
    alb *= (1 - sm * 0.04)[..., None]
    # scuffs and black rub marks along the fender frames and the tyre lines; rust weeps
    rub = np.zeros((H, W))
    for yc in (15.0, 7.5, -4.6, -12.4, -19.8):
        rub = np.maximum(rub, np.clip(1 - np.hypot((y - yc) / 0.9, (z - 0.8) / 0.9), 0, 1))
    rub = np.maximum(rub, ((y > 8.0) & (y < 20.8) & (z > 0.0) & (z < 2.5)).astype(float) * 0.5 * fbm((H, W), (6, 60), 4))
    rub *= fbm((H, W), (12, 200), 3) > 0.45
    alb = alb * (1 - rub[..., None] * 0.55) + rub[..., None] * 0.55 * srgb((48, 50, 56))
    wet = np.zeros((H, W))
    drip = fbm((H, W), (8, 400), 3)
    for yc_, zt_ in ((22.7, 1.8), (13.0, 1.3), (9.0, 1.3), (5.0, 1.3), (1.0, 1.3), (-3.0, 1.3), (17.0, 2.1), (-26.0, 1.7), (-10.0, 1.15)):
        core = np.clip(1 - np.abs(y - yc_) / 0.18, 0, 1) * (z < zt_) * (z > BOOT + 0.3) * np.clip(1 - (zt_ - z) / 2.0, 0, 1)
        wet = np.maximum(wet, core * (0.6 + 0.4 * drip))
    alb = alb * (1 - wet[..., None] * 0.45) + wet[..., None] * 0.45 * srgb((120, 62, 36))
    stk = blur(rng.random((H, W)) ** 8, 1, axis=1)
    stk = blur(stk, 20, axis=0) * fbm((H, W), (2, 80), 3) * (z > BOOT + 0.3)
    alb *= (1 - np.clip(stk * 14, 0, 0.12))[..., None]
    # freeing ports in the well-deck bulwark: dark slots at deck level, Y -3 .. +13 (9 per side)
    fp = np.zeros((H, W))
    for yc in np.linspace(-3.0, 13.0, 9):
        fp = np.maximum(fp, ((np.abs(y - yc) < 0.225) & (z > 1.3) & (z < 1.55)).astype(float))
    fp = blur(fp, 1)
    alb = alb * (1 - fp[..., None]) + fp[..., None] * srgb((16, 18, 22))
    h -= fp * 1.2
    # bow thruster mark: white circled cross 0.6 m at Y 17.5, Z 1.1
    d = np.hypot(y - 17.5, z - 1.1)
    mk = ((np.abs(d - 0.27) < 0.04) | ((d < 0.27) & ((np.abs((y - 17.5) - (z - 1.1)) < 0.04) | (np.abs((y - 17.5) + (z - 1.1)) < 0.04)))).astype(float)
    mk = blur(mk, 1)
    alb = alb * (1 - mk[..., None]) + mk[..., None] * srgb((222, 224, 220))
    # fleet prefix "琼三沙渔" ahead of the runtime hull number (ShipMarkings bow mark at Y 19.1), reading from the bow on
    # both sides as in ref1 (port); white, Y 22.5 .. 20.3, Z 2.62 .. 3.42
    ya, yb, za, zb = 22.5, 20.3, 2.62, 3.42
    x0 = ((yb - YS) if starboard else (YB - ya)) * ppu_u
    pm = place((H, W), PREFIX if not starboard else PREFIX, x0, (ZT - zb) * ppu_v, (ya - yb) * ppu_u, (zb - za) * ppu_v)
    if starboard:      # starboard: the text still starts at the bow, so the mask is laid right-to-left by character order,
        pm = place((H, W), PREFIX_R, x0, (ZT - zb) * ppu_v, (ya - yb) * ppu_u, (zb - za) * ppu_v)   # glyphs stay upright
    pm = blur(pm, 1)
    alb = alb * (1 - pm[..., None]) + pm[..., None] * srgb((226, 228, 224))
    # anti-fouling red below the boot line, slime and salt line, draught marks
    red = (z <= BOOT).astype(float)
    alb = alb * (1 - red[..., None]) + red[..., None] * srgb((96, 38, 32)) * (1 + (blot - 0.5) * 0.14)[..., None]
    scum = np.clip(1 - np.abs(z - BOOT + 0.12) / 0.15, 0, 1) * (0.5 + 0.5 * fbm((H, W), (3, 90), 4))
    alb = alb * (1 - scum[..., None] * 0.3) + scum[..., None] * 0.3 * srgb((96, 100, 70))
    rough = 0.5 + (blot - 0.5) * 0.1 + wet * 0.12 + rub * 0.15
    rough = rough * (1 - red) + red * 0.78
    for yc_ in (22.0, -27.0):
        for k in range(8):
            zz = 1.0 - k * 0.5
            tick = ((np.abs(y - yc_) < 0.1) & (np.abs(z - zz) < 0.05)).astype(float)
            alb = alb * (1 - tick[..., None]) + tick[..., None] * srgb((222, 224, 220))
    return alb, h, rough


P = side(False); S_ = side(True)
alb = np.concatenate([P[0], S_[0]], 0); h = np.concatenate([P[1], S_[1]], 0); rough = np.concatenate([P[2], S_[2]], 0)
save("hull_albedo", alb); save("hull_normal", normal_from_height(h, 2.0), srgb=False); save("hull_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ transom: u = x (viewer's left = starboard), v = z (0 .. 3.0)
TW = 3.8
W, H = 1024, int(1024 * 3.0 / (2 * TW))
ppu = W / (2 * TW)
vv, uu = np.mgrid[0:H, 0:W]
X = TW - uu / ppu; Z = 3.0 - vv / ppu
blot = fbm((H, W), (4, 16), 4)
alb = np.ones((H, W, 3)) * srgb(BLUE) * (1 + (blot - 0.5) * 0.06)[..., None]
sm = np.maximum(line_mask(X, 1.2, 1.4, ppu), line_mask(Z, 1.6, 1.4, ppu))
h = -sm * 0.3; alb *= (1 - sm * 0.05)[..., None]
for cx in (-2.6, 2.6):
    wet = np.clip(1 - np.abs(X - cx) / 0.2, 0, 1) * (Z < 2.4) * (Z > 0.6)
    alb = alb * (1 - wet[..., None] * 0.4) + wet[..., None] * 0.4 * srgb((120, 62, 36))
rough = 0.5 + (blot - 0.5) * 0.1
save("transom_albedo", alb); save("transom_normal", normal_from_height(h, 3.0), srgb=False); save("transom_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ glass, louvres, grating, hold interior
N = 128
vv, uu = np.mgrid[0:N, 0:N] / N
alb = np.ones((N, N, 3)) * srgb((28, 40, 55)) * (1 + (1 - vv)[..., None] * 0.3)   # mm2: (18,26,30) read as black holes
save("glass_albedo", alb); save("glass_normal", normal_from_height(np.zeros((N, N)), 1.0), srgb=False); save("glass_orm", orm(np.full((N, N), 0.18)), srgb=False)   # mm1: 0.08 mirrored the bright sky, side windows read as grey panels
N = 256
vv, uu = np.mgrid[0:N, 0:N] / N
sl = (vv * 6) % 1.0
h = np.where(sl < 0.75, sl / 0.75, (1 - sl) / 0.25)
save("louvre_albedo", np.ones((N, N, 3)) * srgb((96, 100, 102)) * (0.5 + 0.6 * h)[..., None])
save("louvre_normal", normal_from_height(h, 6.0), srgb=False); save("louvre_orm", orm(np.full((N, N), 0.6), 0.3), srgb=False)
N = 512; ppu = N / 0.6
yy, xx = np.mgrid[0:N, 0:N] / ppu
bars = np.maximum(line_mask(xx, 0.04, 5.0, ppu), line_mask(yy, 0.12, 4.0, ppu))
_a = np.ones((N, N, 3)) * srgb((40, 42, 44)) * (1 - bars[..., None]) + bars[..., None] * srgb((170, 174, 174))
save("grating_albedo", _a); save("grating_normal", normal_from_height(bars, 2.0), srgb=False); save("grating_orm", orm(0.6 - bars * 0.1), srgb=False)
N = 512
vv, uu = np.mgrid[0:N, 0:N] / N
crate = np.maximum(line_mask(uu * 2.4, 0.6, 3.0, N / 2.4), line_mask(vv * 2.4, 0.4, 3.0, N / 2.4))
_a = np.ones((N, N, 3)) * srgb((60, 64, 66)) * (0.8 + 0.3 * fbm((N, N), (6, 6), 4))[..., None] * (1 - crate * 0.4)[..., None]
save("interior_albedo", _a); save("interior_normal", normal_from_height(crate, 2.0), srgb=False); save("interior_orm", orm(np.full((N, N), 0.85)), srgb=False)

# ------------------------------------------------------------------ PRC flag
W, H = 512, 341
vv, uu = np.mgrid[0:H, 0:W]
fx, fy = uu / W * 30, vv / H * 20
alb = np.ones((H, W, 3)) * srgb((222, 41, 16))


def star(cx, cy, R, rot=0.0):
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
print("TEXGEN DONE")
