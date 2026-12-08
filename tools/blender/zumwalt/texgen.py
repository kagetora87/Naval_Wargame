# Generates the USS Zumwalt (DDG-1000) texture sets (albedo / normal / ORM) with numpy inside Blender; helpers from tools/blender/ddg51/texgen.py.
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
def paint_set(name, base_rgb, N=1024, tile=7.2, seams=True, rough0=0.55, streak_k=1.0, blot_k=1.0):
    ppu = N / tile
    yy, xx = np.mgrid[0:N, 0:N] / ppu
    blot = fbm((N, N), (3, 3), 5)
    # per-plate tint
    pid = (np.floor(xx / 3.6) + np.floor(yy / 2.4) * 2).astype(int)
    tint = np.clip(rng.normal(0, 0.024, 64), -0.04, 0.04)[pid % 64]      # critic 1: plates read as tiles
    alb = np.ones((N, N, 3)) * srgb(base_rgb)
    alb *= (1 + ((blot - 0.5) * 0.13 + tint) * blot_k)[..., None]        # critic 1: mid-scale tone that survives RTS range
    # faint vertical streaks (weather), mostly downward
    st = blur(rng.random((N, N)) ** 6, 1, axis=1)
    st = blur(st, 40, axis=0) * fbm((N, N), (2, 6), 3)
    alb *= (1 - np.clip(st * 14, 0, 0.2) * streak_k)[..., None]          # critic 1: paint read as flat plastic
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


import sys as _s
_s.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from zwlib import side_x, hb_chine, Y_STERN, Y_BOW, STEP_Y, APEX, HANGAR_FACE, FWD_DECK, FLT_DECK, BOOT_Z, CHINE_Z

# ------------------------------------------------------------------ colours (spec 6)
HAZE = (164, 166, 172)                                             # zw2 critic: was (186,189,201), too white/blue at RTS range
COMP = (166, 167, 173)
DECKC = (96, 95, 101)
RED = (150, 12, 10)
WHITE = (235, 235, 235)
MRED = (200, 30, 30)

paint_set("paint", HAZE, streak_k=0.35, blot_k=0.4)                  # base tier, shelf: zw1 critic, same haze grey as the hull
paint_set("soffit", (150, 152, 160), N=512, seams=False)
paint_set("paintfit", (176, 178, 188), N=512, tile=2.4, seams=False)
paint_set("radome", (240, 240, 240), N=512, tile=4.0, seams=False, rough0=0.4)
paint_set("array", (196, 196, 206), N=512, tile=4.0, seams=False, rough0=0.4)
paint_set("roof", (172, 173, 180), N=1024, tile=7.2, seams=False, rough0=0.7)
paint_set("roofdisc", (105, 104, 110), N=512, tile=4.0, seams=False, rough0=0.6)
paint_set("pvls", (58, 59, 63), N=512, tile=2.4, seams=False, rough0=0.8)

# composite deckhouse: staggered tiles 1.6 x 0.7, joints mostly in the normal map (spec 6: low contrast, not brickwork)
N = 1024; T = 6.4; ppu = N / T
yy, xx = np.mgrid[0:N, 0:N] / ppu
row = np.floor(yy / 0.7)
xs = xx + (row % 2) * 0.8
joint = np.maximum(line_mask(yy, 0.7, 1.6, ppu), line_mask(xs, 1.6, 1.6, ppu))
tid = (np.floor(xs / 1.6) * 7 + row * 13).astype(int)
tint = np.clip(rng.normal(0, 0.022, 4096), -0.045, 0.045)[tid % 4096]    # zw1 critic: tiles read from RTS height
blot = fbm((N, N), (3, 3), 5)
alb = np.ones((N, N, 3)) * srgb(COMP) * (1 + (blot - 0.5) * 0.08 + tint)[..., None]
alb *= (1 - joint * 0.10)[..., None]
st = blur(blur(rng.random((N, N)) ** 6, 1, axis=1), 40, axis=0) * fbm((N, N), (2, 6), 3)
alb *= (1 - np.clip(st * 12, 0, 0.12))[..., None]
h = -joint * 0.8 + (blot - 0.5) * 0.1 + fbm((N, N), (64, 64), 2) * 0.05
save("composite_albedo", alb); save("composite_normal", normal_from_height(h, 3.0), srgb=False)
save("composite_orm", orm(0.55 + (blot - 0.5) * 0.1 + joint * 0.05), srgb=False)

# PVLS hatch: frame lines, hinge bars
N = 256; ppu = N / 0.95
yy, xx = np.mgrid[0:N, 0:N] / ppu
fr = np.maximum(line_mask(xx, 0.95, 3, ppu), line_mask(yy, 0.95, 3, ppu))
hin = ((np.abs(yy - 0.15) < 0.04) & ((np.abs(xx - 0.2) < 0.08) | (np.abs(xx - 0.75) < 0.08))).astype(float)
alb = np.ones((N, N, 3)) * srgb((70, 71, 76)) * (1 + (fbm((N, N), (4, 4), 4) - 0.5) * 0.1)[..., None]
alb *= (1 - fr * 0.4)[..., None]
save("pvlshatch_albedo", alb); save("pvlshatch_normal", normal_from_height(-fr * 0.8 + hin * 0.6, 2.0), srgb=False)
save("pvlshatch_orm", orm(0.75 + fr * 0.1), srgb=False)

# PVLS strip panels (fillers between modules): hatch-sized panel seams, bolted edges (zw1 critic: featureless slabs)
N = 512; ppu = N / 2.1
yy, xx = np.mgrid[0:N, 0:N] / ppu
fr = np.maximum(line_mask(xx, 1.05, 2, ppu), line_mask(yy, 1.05, 2, ppu))
alb = np.ones((N, N, 3)) * srgb((60, 61, 66)) * (1 + (fbm((N, N), (4, 4), 4) - 0.5) * 0.12)[..., None]
alb *= (1 - fr * 0.35)[..., None]
save("pvlspanel_albedo", alb); save("pvlspanel_normal", normal_from_height(-fr * 0.8, 2.0), srgb=False)
save("pvlspanel_orm", orm(0.78 + fr * 0.08), srgb=False)

# hazard strip: yellow/black diagonal bands
N = 256
yy, xx = np.mgrid[0:N, 0:N] / N
band = (((xx + yy) * 6) % 1.0) < 0.5
alb = np.where(band[..., None], srgb((232, 130, 20)), srgb((20, 20, 20))) * (1 + (fbm((N, N), (6, 6), 3) - 0.5) * 0.15)[..., None]
save("hazard_albedo", alb); save("hazard_orm", orm(np.full((N, N), 0.8)), srgb=False)

# decks: dark non-skid, light hangar floor
alb, h, rough, _, _ = nonskid(512, 512, 512 / 4.8, base=(104, 106, 110), lanes=False)   # zw2 critic: hangar over-lit
save("hangarfloor_albedo", alb); save("hangarfloor_normal", normal_from_height(h, 3.0), srgb=False); save("hangarfloor_orm", orm(rough), srgb=False)


def arc_dash(X, Y, cx, cy, R, w, dash=1.2, gap=0.8):
    r = np.hypot(X - cx, Y - cy)
    a = np.arctan2(Y - cy, X - cx) * R
    on = (a % (dash + gap)) < dash
    return ((np.abs(r - R) < w / 2) & on).astype(float)


# ------------------------------------------------------------------ foredeck unique map: u = x (-12.5 .. 12.5), v = y (STEP_Y .. APEX)
FWX = 12.5
W = 1024; ppu = W / (2 * FWX); H = int((APEX - STEP_Y) * ppu)
alb, h, rough, xx, yy = nonskid(H, W, ppu, base=(84, 83, 89), lanes=False, pj_k=0.5)
X = xx - FWX; Y = APEX - yy
blot = fbm((H, W), (6, 24), 5)
wear = np.clip((blot - 0.55) * 3, 0, 1)
alb *= (1 + wear * 0.08 - np.clip((fbm((H, W), (5, 20), 5) - 0.45) * 2.5, 0, 1) * 0.15)[..., None]
for cy in (50.0, 27.0):                                            # AGS training arcs (red dashed, radius 7.2)
    paint_marks(alb, rough, blur(arc_dash(X, Y, 0.0, cy, 7.2, 0.25), 1), MRED)
td = np.hypot(((X + 1.1) % 2.2) - 1.1, ((Y + 1.1) % 2.2) - 1.1)
cup = np.clip((0.09 - td) * ppu, 0, 1)
alb *= (1 - cup * 0.5)[..., None]; h -= cup * 1.2
save("foredeck_albedo", alb); save("foredeck_normal", normal_from_height(h, 3.0), srgb=False); save("foredeck_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ flight deck unique map: u = x (-11.5 .. 11.5), v = y (HANGAR_FACE .. Y_STERN)
FX = 11.5
W = 1024; ppu = W / (2 * FX); H = int((HANGAR_FACE - Y_STERN) * ppu)
alb, h, rough, xx, yy = nonskid(H, W, ppu, base=(80, 80, 86), lanes=False, pj_k=0.4)
X = xx - FX; Y = HANGAR_FACE - yy
blot = fbm((H, W), (8, 16), 5)
wear = np.clip((blot - 0.5) * 3, 0, 1) * (0.6 + 0.4 * fbm((H, W), (30, 60), 3))
alb = alb * (1 - wear[..., None] * 0.3) + wear[..., None] * 0.3 * srgb((118, 118, 124))    # ref9: mottled wear (zw1: darker overall)
grime = np.clip((fbm((H, W), (5, 10), 5) - 0.45) * 2.5, 0, 1)
alb *= (1 - grime * 0.18)[..., None]
LW = 0.45                                                          # zw2 critic: lines about half the ref9 weight
mk = np.zeros((H, W))
box_ = ((np.abs(np.abs(X) - 7.2) < LW / 2) & (Y < -53.0) & (Y > -89.0)) | ((np.abs(Y + 53.0) < LW / 2) | (np.abs(Y + 89.0) < LW / 2)) & (np.abs(X) < 7.2 + LW / 2)
mk = np.maximum(mk, box_)
mk = np.maximum(mk, (np.abs(X) < LW / 2) & (Y < HANGAR_FACE) & (Y > -89.0))
r = np.hypot(X, Y + 62.0)
mk = np.maximum(mk, np.abs(r - 4.25 + LW / 2) < LW / 2)
mk = np.maximum(mk, r < 0.3)
for yl in (-62.0, -78.0):                                          # athwartships lines with T ticks every 1.1
    line = (np.abs(Y - yl) < LW / 2) & (np.abs(X) < 7.2)
    tick = (np.abs(((X + 0.55) % 1.1) - 0.55) < 0.1) & (Y < yl) & (Y > yl - 0.7) & (np.abs(X) < 7.0)
    mk = np.maximum(mk, line | tick)
for yl in (-58.0, -66.0, -74.0):                                   # stubs from each deck edge
    mk = np.maximum(mk, (np.abs(Y - yl) < LW / 2) & (np.abs(X) > 7.2) & (np.abs(X) < 8.6))   # stubs out to the PVLS strips
mk = blur(mk.astype(float), 1)
paint_marks(alb, rough, mk, WHITE)
td = np.hypot(((X + 1.1) % 2.2) - 1.1, ((Y + 1.1) % 2.2) - 1.1)
cup = np.clip((0.1 - td) * ppu, 0, 1) * (mk < 0.3)
alb = alb * (1 - cup[..., None] * 0.6) + cup[..., None] * 0.6 * srgb((30, 30, 34)); h -= cup * 1.5
for s in (-1, 1):                                                  # Mk 46 arcs are on the hangar roof; red markers here
    pass
save("flightdeck_albedo", alb); save("flightdeck_normal", normal_from_height(h, 3.0), srgb=False); save("flightdeck_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ hull sides: two rows (top = port, bow at left; bottom = starboard, bow at right)
YS, YB = -93.2, 93.2
L = YB - YS
ZT, ZB = 11.0, -8.6
W, H = 8192, 896
ppu_u = W / L; ppu_v = H / (ZT - ZB)
HATCHES = [(69.0, 1.2, 1.0, 9.3), (58.0, 1.6, 1.0, 9.4), (12.0, 1.6, 1.4, 6.5), (-33.0, 2.4, 1.4, 8.0), (-62.0, 1.0, 1.6, 5.3), (-72.0, 1.8, 1.2, 5.0)]


def side(starboard):
    vv, uu = np.mgrid[0:H, 0:W]
    z = ZT - vv / ppu_v
    y = (YS + uu / ppu_u) if starboard else (YB - uu / ppu_u)
    blot = fbm((H, W), (4, 40), 5)
    alb = np.ones((H, W, 3)) * srgb(HAZE) * (1 + (blot - 0.5) * 0.11)[..., None]       # zw2 critic: faint mottling
    above = z > CHINE_Z + 0.05
    # plating: strakes 2.0 high from the chine, butts every 9 m (staggered by strake), shallow weld grooves
    strake = np.floor((z - CHINE_Z) / 2.0)
    sm = np.maximum(line_mask(y + (strake % 2) * 4.5, 9.0, 1.2, ppu_u), line_mask(z - CHINE_Z, 2.0, 1.2, ppu_v)) * above
    dn = np.zeros((H, W))                                            # zw1 critic: dishing read as a grid of light squares
    h = -sm * 0.12 + dn + (fbm((H, W), (6, 60), 3) - 0.5) * 0.08
    alb *= (1 - sm * 0.035)[..., None]
    pid = (np.floor((y + (strake % 2) * 4.5) / 9.0) * 13 + strake).astype(int)
    alb *= (1 + np.clip(rng.normal(0, 0.014, 4096), -0.03, 0.03)[pid % 4096] * above)[..., None]
    # flush hatch outlines (rounded rectangles) with a drain hole 0.8 below, rust-free light streak under it
    rim = np.zeros((H, W)); rec = np.zeros((H, W)); wet = np.zeros((H, W))
    drip = fbm((H, W), (8, 400), 3)
    for (yc, w_, h_, zc) in HATCHES:
        dx = np.abs(y - yc) - w_ / 2; dz = np.abs(z - zc) - h_ / 2
        d = np.hypot(np.maximum(dx, 0), np.maximum(dz, 0)) + np.minimum(np.maximum(dx, dz), 0) - 0.0
        rim = np.maximum(rim, np.clip(1 - np.abs(d) / 0.035, 0, 1))
        dd = np.hypot(y - yc, z - (zc - h_ / 2 - 0.8))
        rec = np.maximum(rec, np.clip((0.07 - dd) * ppu_u, 0, 1))
        core = np.clip(1 - np.abs(y - yc) / 0.25, 0, 1) * (z < zc - h_ / 2 - 0.8) * (z > CHINE_Z + 0.3) * np.clip(1 - (zc - h_ / 2 - 0.8 - z) / 3.5, 0, 1)
        wet = np.maximum(wet, core * (0.5 + 0.5 * drip))
    for (yc, zc, r_) in ((76.0, 9.0, 0.15),):
        rec = np.maximum(rec, np.clip((r_ - np.hypot(y - yc, z - zc)) * ppu_u, 0, 1))
    for yc in (-30.6, -31.4):
        sqm = ((np.abs(y - yc) < 0.35) & (np.abs(z - 13.6) < 0.35)).astype(float)   # above the hull map: on the base tier
        rec = np.maximum(rec, sqm)
    alb = alb * (1 - wet[..., None] * 0.18) + wet[..., None] * 0.18 * srgb((120, 112, 104))
    alb *= (1 - rim * 0.25)[..., None]
    h = h - rim * 0.6 - rec * 1.5
    stk = blur(rng.random((H, W)) ** 8, 1, axis=1)
    stk = blur(stk, 24, axis=0) * fbm((H, W), (2, 80), 3) * above
    alb *= (1 - np.clip(stk * 14, 0, 0.12))[..., None]
    low = np.clip((2.5 - z) / 2.0, 0, 1) * above * (0.85 + 0.3 * fbm((H, W), (3, 60), 4))
    alb *= (1 - low * 0.07)[..., None]
    alb = alb * (1 - rec[..., None]) + rec[..., None] * srgb((18, 18, 20))
    # black boot-top Z -0.3 .. 0.6, red below; pale scum line above the boot-top
    boot = ((z <= CHINE_Z + 0.02) & (z > BOOT_Z)).astype(float)
    red = (z <= BOOT_Z).astype(float)
    alb = alb * (1 - boot[..., None]) + boot[..., None] * srgb((14, 14, 14)) * (1 + (blot - 0.5) * 0.1)[..., None]
    alb = alb * (1 - red[..., None]) + red[..., None] * srgb(RED) * (1 + (blot - 0.5) * 0.2 + (fbm((H, W), (6, 90), 4) - 0.5) * 0.15)[..., None]
    scum = np.clip(1 - np.abs(z - CHINE_Z - 0.15) / 0.15, 0, 1) * (0.5 + 0.5 * fbm((H, W), (3, 90), 4))
    alb = alb * (1 - scum[..., None] * 0.2) + scum[..., None] * 0.2 * srgb((200, 196, 184))
    haze = np.clip((-2.0 - z) / 3.0, 0, 1) * fbm((H, W), (3, 30), 4)
    alb = alb * (1 - haze[..., None] * 0.25) + haze[..., None] * 0.25 * srgb((70, 40, 32))
    rough = 0.5 + (blot - 0.5) * 0.08 + wet * 0.05
    rough = rough * (1 - red) + red * 0.75
    rough = rough * (1 - boot) + boot * 0.6
    for yc_ in (85.0, 0.0, -80.0):                                   # draught marks: white on red
        for k in range(16):
            zz = -0.6 - k * 0.5
            tick = ((np.abs(y - yc_) < 0.15) & (np.abs(z - zz) < 0.07)).astype(float)
            alb = alb * (1 - tick[..., None]) + tick[..., None] * srgb((230, 230, 226))
    return alb, h, rough


P = side(False); S_ = side(True)
alb = np.concatenate([P[0], S_[0]], 0); h = np.concatenate([P[1], S_[1]], 0); rough = np.concatenate([P[2], S_[2]], 0)
save("hull_albedo", alb); save("hull_normal", normal_from_height(h, 2.0), srgb=False); save("hull_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ transom: u = x (viewer's left = starboard), v = z (-0.3 .. 7.5)
TW = 11.0
W, H = 1024, int(1024 * 7.8 / (2 * TW))
ppu = W / (2 * TW)
vv, uu = np.mgrid[0:H, 0:W]
X = TW - uu / ppu; Z = 7.5 - vv / ppu
blot = fbm((H, W), (4, 16), 4)
alb = np.ones((H, W, 3)) * srgb(HAZE) * (1 + (blot - 0.5) * 0.05)[..., None]
sm = np.maximum(line_mask(X + 4.5 * (np.floor((Z - CHINE_Z) / 2.0) % 2), 9.0, 1.2, ppu), line_mask(Z - CHINE_Z, 2.0, 1.2, ppu)) * (Z > CHINE_Z)
h = -sm * 0.15; alb *= (1 - sm * 0.03)[..., None]                    # zw1 critic: strakes + butts, not tiles
st = blur(blur(rng.random((H, W)) ** 8, 1, axis=1), 20, axis=0) * fbm((H, W), (2, 40), 3)
alb *= (1 - np.clip(st * 12, 0, 0.08))[..., None]
rim = np.zeros((H, W)); rec = np.zeros((H, W))
for (xc, zc, w_, h_) in ((-4.5, 4.8, 1.8, 1.1), (5.5, 6.0, 1.8, 1.1)):
    dx = np.abs(X - xc) - w_ / 2; dz = np.abs(Z - zc) - h_ / 2
    d = np.hypot(np.maximum(dx, 0), np.maximum(dz, 0)) + np.minimum(np.maximum(dx, dz), 0)
    rim = np.maximum(rim, np.clip(1 - np.abs(d) / 0.035, 0, 1))
for (xc, zc) in ((-6.4, 3.0), (-5.4, 3.0)):                         # white ring ports
    d = np.hypot(X - xc, Z - zc)
    ring = (np.abs(d - 0.22) < 0.05).astype(float)
    alb = alb * (1 - ring[..., None]) + ring[..., None] * srgb((236, 236, 236))
    rec = np.maximum(rec, (d < 0.17).astype(float))
for (xc, zc) in ((-3.6, 3.2), (6.2, 5.2)):
    rec = np.maximum(rec, ((np.abs(X - xc) < 0.2) & (np.abs(Z - zc) < 0.1)).astype(float))
alb *= (1 - rim * 0.25)[..., None]
alb = alb * (1 - rec[..., None]) + rec[..., None] * srgb((18, 18, 20))
h = h - rim * 0.6 - rec * 1.2
boot = ((Z <= CHINE_Z) & (Z > BOOT_Z)).astype(float)
alb = alb * (1 - boot[..., None]) + boot[..., None] * srgb((14, 14, 14))
rough = 0.5 + (blot - 0.5) * 0.1
save("transom_albedo", alb); save("transom_normal", normal_from_height(h, 3.0), srgb=False); save("transom_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ hangar walls / ceiling
N = 512
vv, uu = np.mgrid[0:N, 0:N] / N
alb = np.ones((N, N, 3)) * srgb((112, 114, 118)) * (1 + (fbm((N, N), (8, 8), 4) - 0.5) * 0.06)[..., None]
pj = np.maximum(line_mask(uu * 2.4, 1.2, 1.0, N / 2.4), line_mask(vv * 2.4, 2.4, 1.0, N / 2.4))
alb *= (1 - pj * 0.1)[..., None]
save("hangarwall_albedo", alb); save("hangarwall_normal", normal_from_height(pj * 0.5, 2.0), srgb=False); save("hangarwall_orm", orm(np.full((N, N), 0.6)), srgb=False)

# ------------------------------------------------------------------ roll-up door: light grey, slats in the normal map
N = 512; ppu = N / 2.4
yy, xx = np.mgrid[0:N, 0:N] / ppu
_s2 = np.sin(((yy / 0.15) % 1.0) * math.pi) ** 0.6
groove = line_mask(yy, 0.15, 1.3, ppu)
_a = np.ones((N, N, 3)) * srgb((128, 130, 134)) * (1 + (fbm((N, N), (4, 4), 4) - 0.5) * 0.05)[..., None]
_a *= (1 - groove * 0.12)[..., None]
save("shutter_albedo", _a); save("shutter_normal", normal_from_height(_s2 * 0.6, 1.8), srgb=False)
save("shutter_orm", orm(0.45 + groove * 0.15), srgb=False)

# ------------------------------------------------------------------ glass (green bridge, blue windows), louvres
N = 128
vv, uu = np.mgrid[0:N, 0:N] / N
alb = np.ones((N, N, 3)) * srgb((4, 58, 44)) * (1 + (1 - vv)[..., None] * 0.3)   # zw2 critic: darker glassy green
save("glass_albedo", alb); save("glass_normal", normal_from_height(np.zeros((N, N)), 1.0), srgb=False); save("glass_orm", orm(np.full((N, N), 0.08)), srgb=False)
alb = np.ones((N, N, 3)) * srgb((104, 126, 157)) * (1 + (1 - vv)[..., None] * 0.25)
save("glassblue_albedo", alb); save("glassblue_orm", orm(np.full((N, N), 0.3)), srgb=False)
N = 256
vv, uu = np.mgrid[0:N, 0:N] / N
sl = (vv * 6) % 1.0
h = np.where(sl < 0.75, sl / 0.75, (1 - sl) / 0.25)
save("louvredark_albedo", np.ones((N, N, 3)) * srgb((20, 20, 22)) * (0.55 + 0.6 * h)[..., None])
save("louvre_normal", normal_from_height(h, 6.0), srgb=False); save("louvre_orm", orm(np.full((N, N), 0.6), 0.3), srgb=False)
print("TEXGEN DONE")
