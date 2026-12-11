# Generates the T-AOE-6 supply ship texture sets (albedo / normal / ORM) with numpy inside Blender; helpers from tools/blender/ddg51/texgen.py.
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

# ------------------------------------------------------------------ colours (spec 9). Haze grey kept under the in-game clip
# (~165 sRGB sunlit greys clip to white; DDG lesson): the spec's #9AA1A6 is used as the sunlit look target.
HAZE = (138, 144, 148)
DECK = (70, 68, 64)                  # dark warm non-skid: decks must separate from the haze grey from above (critic 1)
FDECK = (66, 69, 71)

paint_set("paint", (128, 133, 136))                 # house walls a step darker than the hull (critic 2)
paint_set("soffit", (112, 116, 118), N=512, seams=False)
paint_set("paintfit", (138, 144, 148), N=512, tile=2.4, seams=False)
paint_set("radome", (228, 228, 222), N=512, tile=4.0, seams=False, rough0=0.45)
paint_set("rooflight", (186, 190, 190), N=512, tile=4.8, seams=False, rough0=0.85)
paint_set("hangarint", (142, 146, 147), N=512, tile=4.8, seams=True, rough0=0.8)

# hull shell: strakes 2.4 m, butts 9.6 m, frame dishing; scupper/discharge ports and draught marks come from the
# weathering atlas (positions) - the paint itself tiles (box mode, tile 9.6 m)
N = 2048; tile = 9.6; ppu = N / tile
yy, xx = np.mgrid[0:N, 0:N] / ppu
blot = fbm((N, N), (3, 3), 5)
pid = (np.floor(xx / 9.6) + np.floor(yy / 2.4) * 3).astype(int)
tint = np.clip(rng.normal(0, 0.012, 64), -0.025, 0.025)[pid % 64]
alb = np.ones((N, N, 3)) * srgb((150, 155, 158)) * (1 + (blot - 0.5) * 0.1 + tint)[..., None]   # paler hull (refs, critic 2)
sm = np.maximum(line_mask(xx, 9.6, 2.0, ppu), line_mask(yy, 2.4, 2.0, ppu))
dn = dents(xx, yy, 0.8, 2.4, fbm((N, N), (6, 6), 3), amp=0.35 * ppu / 70, seed=3)
h = -sm * 0.12 + dn + (blot - 0.5) * 0.1 + fbm((N, N), (96, 96), 2) * 0.05
st = blur(rng.random((N, N)) ** 6, 1, axis=1)
st = blur(st, 60, axis=0) * fbm((N, N), (2, 6), 3)
alb *= (1 - np.clip(st * 12, 0, 0.14))[..., None]
alb *= (1 + dn[..., None] * 0.012 / (0.35 * ppu / 70)) * (1 - sm * 0.04)[..., None]
save("hull_albedo", alb); save("hull_normal", normal_from_height(h, 2.0), srgb=False)
save("hull_orm", orm(0.55 + (blot - 0.5) * 0.1 + np.clip(st * 3, 0, 0.1)), srgb=False)

# boot-top black, antifouling red (spec 9)
N = 1024; ppu = N / 9.6
yy, xx = np.mgrid[0:N, 0:N] / ppu
blot = fbm((N, N), (4, 4), 5)
sm = np.maximum(line_mask(xx, 9.6, 1.5, ppu), line_mask(yy, 2.4, 1.5, ppu))
for nm, rgb, r0 in (("boottop", (30, 31, 33), 0.55), ("antifoul", (128, 52, 40), 0.72)):
    a = np.ones((N, N, 3)) * srgb(rgb) * (1 + (blot - 0.5) * 0.16)[..., None] * (1 - sm * 0.05)[..., None]
    scuff = np.clip(fbm((N, N), (6, 30), 4) - 0.62, 0, 1) * 2.0
    a = a * (1 - scuff[..., None] * 0.3) + scuff[..., None] * 0.3 * srgb((150, 90, 70) if nm == "antifoul" else (70, 70, 72))
    save(nm + "_albedo", a); save(nm + "_normal", normal_from_height(-sm * 0.12 + (blot - 0.5) * 0.1, 2.0), srgb=False)
    save(nm + "_orm", orm(r0 + (blot - 0.5) * 0.1), srgb=False)

# ------------------------------------------------------------------ decks: non-skid grey, wear lanes, rust at fittings
N = 1024; ppu = N / 4.8
alb, h, rough, xx, yy = nonskid(N, N, ppu, base=DECK, lanes=False)
wear = np.clip(fbm((N, N), (3, 3), 5) - 0.55, 0, 1) * 2.5
alb = alb * (1 - wear[..., None] * 0.3) + wear[..., None] * 0.3 * srgb((120, 122, 122))
tie = np.clip(1 - np.hypot(((xx + 1.2) % 2.4) - 1.2, ((yy + 1.2) % 2.4) - 1.2) / 0.06, 0, 1)
h += tie * 1.5; alb *= (1 - tie * 0.25)[..., None]
save("deck_albedo", alb); save("deck_normal", normal_from_height(h, 3.0), srgb=False); save("deck_orm", orm(rough), srgb=False)
alb, h, rough, _, _ = nonskid(N, N, ppu, base=(78, 77, 74))
save("decktop_albedo", alb); save("decktop_normal", normal_from_height(h, 3.0), srgb=False); save("decktop_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ flight deck (spec 6): own map over X -16..16, Y -115..-85
# u = (x + 16) / 32, v = (y + 115) / 32; markings: 7.3 m touchdown circle, centre line, athwart line, oblique approach
# lines, dashed VERTREP lines at Y -94 / -107, perimeter line 0.6 m inside the edge, hazard strip at the door sills
FW = 2048; ppu = FW / 32.0
vv, uu = np.mgrid[0:FW, 0:FW]
X = -16.0 + uu / ppu; Y = -115.0 + 32.0 - vv / ppu
alb, h, rough, _, _ = nonskid(FW, FW, ppu, base=FDECK, lanes=False, pj_k=0.5)
scuff = np.clip(fbm((FW, FW), (8, 8), 5) - 0.55, 0, 1) * 2
ring = np.exp(-((np.hypot(X, Y + 100.0) - 3.0) / 2.5) ** 2)
lanes_ = np.exp(-((np.abs(X) - 4.7) / 1.2) ** 2) * (Y > -92)
dirt = np.clip(scuff * (0.4 + ring + lanes_), 0, 1)
alb = alb * (1 - dirt[..., None] * 0.35) + dirt[..., None] * 0.35 * srgb((30, 30, 30))
oil = (fbm((FW, FW), (12, 12), 4) > 0.68).astype(float) * (ring + lanes_ > 0.3)
alb *= (1 - blur(oil, 3) * 0.3)[..., None]
W_ = (232, 232, 224)
def line(d, w):
    return np.clip((w / 2 - np.abs(d)) * ppu + 0.5, 0, 1)
hb = np.interp(Y, [-115.0, -100.0, -86.0], [12.6, 14.8, 15.9])
mk = np.zeros((FW, FW))
mk = np.maximum(mk, line(np.hypot(X, Y + 100.0) - 3.5, 0.3))
mk = np.maximum(mk, line(X, 0.3) * (Y > -114.3) * (Y < -86.2))
mk = np.maximum(mk, line(Y + 100.0, 0.3) * (np.abs(X) < hb - 1.0))
for sg in (-1, 1):                                                   # oblique lines from the circle to the aft corners
    d = (X - 0.0) * math.cos(math.radians(50)) * sg + (Y + 100.0) * math.sin(math.radians(50))
    mk = np.maximum(mk, line(d, 0.3) * (Y < -100.0) * (Y > -114.3) * (sg * X > 0) * (np.abs(X) < hb - 0.6))
dash = ((X % 2.0) < 1.0).astype(float)
for yl in (-94.0, -107.0):
    mk = np.maximum(mk, line(Y - yl, 0.3) * dash * (np.abs(X) < hb - 1.0))
mk = np.maximum(mk, line(np.abs(X) - (hb - 0.6), 0.2) * (Y > -114.5) * (Y < -85.5))
mk = np.maximum(mk, line(Y + 114.4, 0.2) * (np.abs(X) < hb - 0.6))
paint_marks(alb, rough, mk, W_)
hz = ((Y > -85.75) & (Y < -85.15) & (np.abs(X) > 1.4) & (np.abs(X) < 8.0)).astype(float)
stripe = (((X + Y) % 0.8) < 0.4).astype(float)
paint_marks(alb, rough, hz * stripe, (226, 180, 22)); paint_marks(alb, rough, hz * (1 - stripe), (21, 21, 21))
save("flightdeck_albedo", alb); save("flightdeck_normal", normal_from_height(h - mk * 0.15, 3.0), srgb=False)
save("flightdeck_orm", orm(rough), srgb=False)

# hangar floor: dark non-skid with a tie-down grid; hazard stripes (door sills)
N = 1024; ppu = N / 4.8
alb, h, rough, xx, yy = nonskid(N, N, ppu, base=(72, 74, 76), lanes=False)
tie = np.clip(1 - np.hypot(((xx + 0.6) % 1.2) - 0.6, ((yy + 0.6) % 1.2) - 0.6) / 0.07, 0, 1)
alb *= (1 - tie * 0.4)[..., None]; h += tie
save("hangarfloor_albedo", alb); save("hangarfloor_normal", normal_from_height(h, 3.0), srgb=False); save("hangarfloor_orm", orm(rough), srgb=False)
N = 512; ppu = N / 2.4
yy, xx = np.mgrid[0:N, 0:N] / ppu
stripe = (((xx + yy) % 0.8) < 0.4).astype(float)
a = srgb((226, 180, 22)) * stripe[..., None] + srgb((21, 21, 21)) * (1 - stripe[..., None])
a *= (1 + (fbm((N, N), (8, 8), 4) - 0.5) * 0.2)[..., None]
save("hazard_albedo", a); save("hazard_normal", normal_from_height(fbm((N, N), (32, 32), 2) * 0.3, 2.0), srgb=False)
save("hazard_orm", orm(np.full((N, N), 0.7)), srgb=False)

# roll-door slats (spec 5: horizontal slats in the normal map, box tile 2.4)
sl = (yy % 0.12) / 0.12
h = np.where(sl < 0.85, np.sin(sl / 0.85 * math.pi) * 0.6, -0.3)
a = np.ones((N, N, 3)) * srgb((128, 134, 138)) * (1 + (fbm((N, N), (4, 4), 4) - 0.5) * 0.08 - (sl > 0.85) * 0.25)[..., None]
save("shutter_albedo", a); save("shutter_normal", normal_from_height(h, 3.0), srgb=False); save("shutter_orm", orm(np.full((N, N), 0.5), 0.2), srgb=False)

# ------------------------------------------------------------------ funnel: haze grey with the MSC bands (spec 3.1),
# v = (z - 19.9) / 6.6 (UV mode "zband"), u wraps every 9.6 m round the casing
FH_ = 1024; FWd = 512
vv, uu = np.mgrid[0:FH_, 0:FWd]
Z = 26.5 - vv / FH_ * 6.6
a = np.ones((FH_, FWd, 3)) * srgb(HAZE) * (1 + (fbm((FH_, FWd), (4, 8), 4) - 0.5) * 0.08)[..., None]
for z0, z1, rgb in ((24.65, 25.1, (224, 174, 42)), (25.1, 25.55, (45, 98, 168)), (25.55, 26.0, (224, 174, 42)),
                    (26.0, 26.6, (26, 26, 27))):
    m = np.clip((np.minimum(Z - z0, z1 - Z)) * FH_ / 6.6 + 0.5, 0, 1)
    a = a * (1 - m[..., None]) + m[..., None] * srgb(rgb)
soot = np.clip((Z - 23.0) / 3.5, 0, 1) ** 2 * fbm((FH_, FWd), (6, 3), 4)
a *= (1 - soot * 0.35)[..., None]
save("funnel_albedo", a); save("funnel_normal", normal_from_height(fbm((FH_, FWd), (16, 32), 2) * 0.2, 2.0), srgb=False)
save("funnel_orm", orm(np.full((FH_, FWd), 0.6)), srgb=False)

# ------------------------------------------------------------------ louvres, grating, glass, net, hose, cargo, wood, interior
N = 256
vv, uu = np.mgrid[0:N, 0:N] / N
sl = (vv * 6) % 1.0
h = np.where(sl < 0.75, sl / 0.75, (1 - sl) / 0.25)
save("louvre_albedo", np.ones((N, N, 3)) * srgb((96, 100, 102)) * (0.5 + 0.6 * h)[..., None])
save("louvre_normal", normal_from_height(h, 6.0), srgb=False); save("louvre_orm", orm(np.full((N, N), 0.6), 0.3), srgb=False)
N = 512; ppu = N / 0.6
yy, xx = np.mgrid[0:N, 0:N] / ppu
bars = np.maximum(line_mask(xx, 0.04, 5.0, ppu), line_mask(yy, 0.12, 4.0, ppu))
_a = np.ones((N, N, 3)) * srgb((40, 42, 44)) * (1 - bars[..., None]) + bars[..., None] * srgb((150, 154, 156))
save("grating_albedo", _a); save("grating_normal", normal_from_height(bars, 2.0), srgb=False); save("grating_orm", orm(0.6 - bars * 0.1), srgb=False)
N = 128
vv, uu = np.mgrid[0:N, 0:N] / N
alb = np.ones((N, N, 3)) * srgb((26, 38, 46)) * (1 + (1 - vv)[..., None] * 0.3)
save("glass_albedo", alb); save("glass_normal", normal_from_height(np.zeros((N, N)), 1.0), srgb=False)
save("glass_orm", orm(np.full((N, N), 0.18)), srgb=False)
N = 256; ppu = N / 1.5                                                    # safety net: ~25% cover (DDG lesson: mips stay open)
yy, xx = np.mgrid[0:N, 0:N] / ppu
net = np.maximum(line_mask(xx, 0.15, 2.2, ppu), line_mask(yy, 0.15, 2.2, ppu))
save("net_albedo", np.ones((N, N, 3)) * srgb((60, 62, 58)), alpha=net)
save("net_orm", orm(np.full((N, N), 0.9)), srgb=False)
N = 512; ppu = N / 2.4
yy, xx = np.mgrid[0:N, 0:N] / ppu
rib = (np.sin((xx + yy * 0.3) * 2 * math.pi / 0.05) * 0.5 + 0.5)
save("hose_albedo", np.ones((N, N, 3)) * srgb((20, 20, 21)) * (0.85 + 0.25 * rib)[..., None])
save("hose_normal", normal_from_height(rib, 2.0), srgb=False); save("hose_orm", orm(0.72 + rib * 0.06), srgb=False)
mesh_ = np.maximum(line_mask(xx, 0.25, 4.0, ppu), line_mask(yy, 0.25, 4.0, ppu))
box_ = (fbm((N, N), (3, 3), 3) > 0.5).astype(float)
a = (srgb((150, 126, 90)) * box_[..., None] + srgb((124, 116, 100)) * (1 - box_[..., None])) * (0.85 + 0.25 * fbm((N, N), (8, 8), 3))[..., None]   # plain stores, not camo (tr2)
a = a * (1 - mesh_[..., None]) + mesh_[..., None] * srgb((40, 40, 36))
save("cargo_albedo", a); save("cargo_normal", normal_from_height(mesh_ * 0.8 + box_ * 0.4, 2.0), srgb=False); save("cargo_orm", orm(np.full((N, N), 0.85)), srgb=False)
grain = fbm((N, N), (2, 40), 4)
save("wood_albedo", np.ones((N, N, 3)) * srgb((120, 92, 60)) * (0.75 + 0.4 * grain)[..., None])
save("wood_normal", normal_from_height(grain, 2.0), srgb=False); save("wood_orm", orm(np.full((N, N), 0.85)), srgb=False)
crate = np.maximum(line_mask(xx, 0.6, 3.0, ppu), line_mask(yy, 0.4, 3.0, ppu))
_a = np.ones((N, N, 3)) * srgb((22, 23, 24)) * (0.8 + 0.3 * fbm((N, N), (6, 6), 4))[..., None] * (1 - crate * 0.4)[..., None]
save("interior_albedo", _a); save("interior_normal", normal_from_height(crate, 2.0), srgb=False); save("interior_orm", orm(np.full((N, N), 0.85)), srgb=False)

# ------------------------------------------------------------------ US ensign (50 stars, 13 stripes), 19:10
W, H = 570, 300
vv, uu = np.mgrid[0:H, 0:W]
stripe = (np.floor(vv / (H / 13)) % 2 == 0)
alb = np.where(stripe[..., None], srgb((178, 34, 52)), srgb((240, 240, 236)))
cw, ch = W * 0.76 / 1.9, H * 7 / 13
canton = (uu < cw) & (vv < ch)
alb[canton] = srgb((40, 50, 110))
st_ = np.zeros((H, W))
for r in range(9):
    for c in range(11 if r % 2 == 0 else 10):
        if (r % 2 == 0 and c > 5) or (r % 2 == 1 and c > 4):
            continue
        cx = cw / 12 * (2 * c + 1 + (r % 2)); cy = ch / 10 * (r + 1)
        st_ = np.maximum(st_, np.clip(1.5 - np.hypot(uu - cx, vv - cy), 0, 1))
alb = alb * (1 - st_[..., None]) + st_[..., None] * srgb((240, 240, 236))
alb *= (1 + (fbm((H, W), (4, 4), 3) - 0.5) * 0.1)[..., None]
save("flag_albedo", alb); save("flag_orm", orm(np.full((H, W), 0.8)), srgb=False)
print("TEXGEN DONE")
