# Generates the LCS 2 texture sets (albedo / normal / ORM) with numpy inside Blender.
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

paint_set("paint", (128, 126, 120))
paint_set("paintfit", (128, 126, 120), N=512, tile=2.4, seams=False)
paint_set("radome", (168, 170, 170), N=512, tile=4.0, seams=False, rough0=0.4)

# ------------------------------------------------------------------ 2. non-skid deck (tile 4.8 m)
def deck_base(N, ppu, xx, yy, walk=True):
    grit = fbm((N, N), (int(N / 4), int(N / 4)), 2)
    blot = fbm((N, N), (4, 4), 5)
    alb = np.ones((N, N, 3)) * srgb((86, 87, 88))
    alb *= (1 + (blot - 0.5) * 0.14 + (grit - 0.5) * 0.12)[..., None]
    h = grit * 1.0
    rough = 0.85 - np.clip((blot - 0.6) * 0.8, 0, 0.2)
    if walk:
        wl = np.maximum(line_mask(xx, 1.2, max(1.2, 0.06 * ppu), ppu), line_mask(yy, 2.4, max(1.2, 0.06 * ppu), ppu))
        alb = alb * (1 - wl[..., None] * 0.0)          # no painted walkway lines: the panel gaps show the deck paint
    # tie-down cups on a 1.2 m grid
    td = np.hypot(((xx + 0.6) % 1.2) - 0.6, ((yy + 0.6) % 1.2) - 0.6)
    cup = np.clip(1 - td * ppu / (0.12 * ppu), 0, 1)
    cupm = (td < 0.12).astype(float) * 0.0          # tie-downs sit in the tile gaps, not in the tiles
    alb = alb * (1 - cupm[..., None]) + cupm[..., None] * srgb((48, 49, 50))
    h -= cup * 0.0
    return alb, h, rough

N = 1024; T = 4.8; ppu = N / T
yy, xx = np.mgrid[0:N, 0:N] / ppu
alb, h, rough = deck_base(N, ppu, xx, yy)
save("deck_albedo", alb); save("deck_normal", normal_from_height(h, 3.0), srgb=False); save("deck_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ 3. flight deck (29 x 31.7 m unique, u = x, v = z from 32 to 63.7)
W = 2048
ppu = W / 31.6
H = int(31.7 * ppu)
yy, xx = np.mgrid[0:H, 0:W] / ppu       # yy: metres aft from z=32 (row 0 = forward edge), xx: metres from port edge
grit = fbm((H, W), (256, 256), 2); blot = fbm((H, W), (6, 6), 5)
alb = np.ones((H, W, 3)) * srgb((66, 68, 70)) * (1 + (blot - 0.5) * 0.16 + (grit - 0.5) * 0.12)[..., None]
h = grit.copy()
rough = 0.85 - np.clip((blot - 0.6) * 0.6, 0, 0.15)
X = xx - 15.8            # metres from centreline (+ starboard)
Zm = yy + 32.0           # spec z
lw = 0.25
mk = np.zeros((H, W))
def band(cond):
    return cond.astype(float)
inset = 2.5
mk = np.maximum(mk, band((np.abs(np.abs(X) - (15.8 - inset)) < lw / 2) & (Zm > 32 + inset) & (Zm < 63.7 - inset)))
mk = np.maximum(mk, band((np.abs(Zm - (32 + inset)) < lw / 2) & (np.abs(X) < 15.8 - inset)))
mk = np.maximum(mk, band((np.abs(Zm - (63.7 - inset)) < lw / 2) & (np.abs(X) < 15.8 - inset)))
mk = np.maximum(mk, band((np.abs(X) < lw / 2) & (Zm > 32 + inset) & (Zm < 63.7 - inset)))
mk = np.maximum(mk, band((np.abs(Zm - 47) < lw / 2) & (np.abs(X) < 6.0)))
r = np.hypot(X, Zm - 47)
mk = np.maximum(mk, band(np.abs(r - 3.5) < lw / 2))
mk = np.maximum(mk, band(np.abs(r - 0.5) < lw / 2))
bx = np.abs(X + 6); bz = np.abs(Zm - 38)
for xo in (-4.0, 4.0):
    mk = np.maximum(mk, band((np.abs(Zm - 35.0) < 0.5) & (np.abs(X - xo) < 1.5)))
two = text_mask("2", 256)
num = stamp(np.zeros((H, W)), two, (15.8 + 6.0) * ppu, (59.0 - 32) * ppu, int(4.4 * ppu), int(5.0 * ppu))
mk = np.maximum(mk, num)
mk = blur(mk, 1)
chip = fbm((H, W), (128, 128), 3)
mkv = mk * np.clip(0.85 + (chip - 0.5) * 0.8, 0, 1)
scuff = blur((rng.random((H, W)) > 0.9997).astype(float), 30, axis=0)
scuff = np.clip(blur(scuff, 2, axis=1) * 30, 0, 1) * 0.35
alb = alb * (1 - mkv[..., None]) + mkv[..., None] * srgb((215, 215, 210))
alb *= (1 - scuff[..., None] * 0.5)
td = np.hypot(((X + 0.75) % 1.5) - 0.75, ((Zm + 0.75) % 1.5) - 0.75)
cupm = np.clip((0.08 - td) * ppu, 0, 1)
alb = alb * (1 - cupm[..., None] * 0.6) + cupm[..., None] * 0.6 * srgb((45, 45, 47))
h -= np.clip(1 - td / 0.08, 0, 1) * 1.5
rough = rough * (1 - mkv) + mkv * 0.7
save("flightdeck_albedo", alb); save("flightdeck_normal", normal_from_height(h, 3.0), srgb=False); save("flightdeck_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ 4. hull side unique map, two rows:
# top half = port side (bow at left), bottom half = starboard (bow at right), so text reads correctly on both.
# Each half: u 127.4 m, v y 9.5 (top row) .. -4.5.
W, H = 4096, 512
ppu_u = W / 127.4; ppu_v = H / 14.0
two = text_mask("2", 256)
def side(starboard):
    vv, uu = np.mgrid[0:H, 0:W]
    y = 9.5 - vv / ppu_v
    zz = (63.7 - uu / ppu_u) if starboard else (-63.7 + uu / ppu_u)
    blot = fbm((H, W), (4, 40), 5)
    alb = np.ones((H, W, 3)) * srgb((126, 124, 118)) * (1 + (blot - 0.5) * 0.03)[..., None]
    sm = np.maximum(line_mask(zz, 6.0, 1.2, ppu_u), line_mask(y - 0.6, 2.4, 1.2, ppu_v) * (y > 0.8))
    h = sm * 0.35 + (np.cos(zz / 0.6 * math.pi) * 0.5 + 0.5) * 0.06 * (y > 0.8)
    alb *= (1 - sm * 0.04)[..., None]
    # per-plate value variation and broad vertical weathering bands, readable from the RTS camera
    pid = (np.floor(zz / 6.0) * 13 + np.floor((y - 0.6) / 2.4)).astype(int)   # real plate grid, gentle jitter (no patchwork)
    alb *= (1 + np.clip(rng.normal(0, 0.015, 4096), -0.025, 0.025)[pid % 4096] + (fbm((H, W), (3, 60), 3) - 0.5) * 0.03)[..., None]
    alb *= (1 - 0.05 * np.clip(1 - (y - 0.6) / 1.5, 0, 1) * (y > 0.6))[..., None]      # a little darker toward the waterline
    src = blur((rng.random(W) > 0.985).astype(float)[None, :], 1, axis=1)[0]
    length = 0.5 + rng.random(W) * 2.5
    st = np.zeros((H, W))
    for i in np.nonzero(src > 0.05)[0]:
        st[:, i] += np.clip(1 - (9.0 - y[:, i]) / length[i], 0, 1) * (y[:, i] < 9.0) * src[i]
    # soot fans aft of the diesel / generator louvres
    for zc in (30.0, 44.0):
        d = np.clip(1 - np.abs(y - 5.6) / 1.2, 0, 1) * np.clip((zz - zc) / 1.0 + 1, 0, 1) * np.clip(1 - (zz - zc) / 7.0, 0, 1)
        st += d * 0.8
    st = blur(st, 2, axis=1)
    grime = fbm((H, W), (2, 30), 3)
    alb *= (1 - np.clip(st * 0.25 * (0.6 + grime), 0, 0.22))[..., None]
    # ---- weathering: overboard discharges, rust weeps, rub wear
    disch = [(-40.0, 3.6), (-27.0, 3.2), (-14.0, 2.9), (-3.0, 2.4), (9.0, 2.2), (17.5, 2.6), (26.0, 2.3), (35.0, 2.5), (47.0, 2.2), (56.0, 2.6)]
    if starboard:
        disch = [(z + 2.5, yy - 0.2) for z, yy in disch]
    wet = np.zeros((H, W)); rust = np.zeros((H, W)); ports = np.zeros((H, W))
    drip = fbm((H, W), (8, 400), 3)
    for zc, yc in disch:
        dz = zz - zc
        ports = np.maximum(ports, ((dz / 0.17) ** 2 + ((y - yc) / 0.11) ** 2 < 1).astype(float))
        below = np.clip((yc - y) / max(yc - 0.1, 0.1), 0, 1) * (y < yc) * (y > -0.3)
        width = 0.18 + 0.5 * below                                   # streak widens and trails aft as it runs down
        trail = dz - 0.9 * (yc - y) * (y < yc)
        core = np.clip(1 - np.abs(trail) / width, 0, 1) * (y < yc + 0.05) * (y > -0.3)
        fade = np.clip(1.15 - below, 0, 1)
        wet = np.maximum(wet, core * fade * (0.55 + 0.45 * drip))
        if int(zc) % 3 == 0:
            rust = np.maximum(rust, core * fade * np.clip(1.4 - below * 2.2, 0, 1) * (0.5 + 0.5 * drip))
    # rust weeps from the anchor pocket and hawse at the stem head
    for zc, yc, L, wd in ((-62.8, 6.1, 2.2, 0.05), (-62.4, 6.0, 1.4, 0.035)):
        below = np.clip((yc - y) / L, 0, 1) * (y < yc)
        core = np.clip(1 - np.abs(zz - zc) / (wd * (1 - 0.6 * below)), 0, 1) * (y < yc) * (y > yc - L)   # narrow, vertical, tapering
        rust = np.maximum(rust, core * np.clip(1.1 - below, 0, 1) * (0.6 + 0.4 * drip))
    # fender and pier rub wear along the side hulls and the knuckle line
    rub = np.clip(1 - np.abs(y - 2.6) / 1.1, 0, 1) * (zz > 18) * (zz < 60) * fbm((H, W), (3, 70), 4)
    knuckle = np.exp(-((y - 4.5) / 0.15) ** 2) * np.clip((fbm((H, W), (2, 120), 3) - 0.55) * 4, 0, 1)   # wear in patches only
    alb = alb * (1 - wet[..., None] * 0.55) + wet[..., None] * 0.55 * srgb((62, 62, 58))
    alb = alb * (1 - rust[..., None] * 0.55) + rust[..., None] * 0.55 * srgb((120, 72, 40))
    alb = alb * (1 - np.clip(rub * 0.9 - 0.25, 0, 0.35)[..., None]) + np.clip(rub * 0.9 - 0.25, 0, 0.35)[..., None] * srgb((95, 92, 86))
    alb = alb * (1 + knuckle[..., None] * 0.12)                          # edge wear lightens the paint on the knuckle
    alb = alb * (1 - ports[..., None]) + ports[..., None] * srgb((22, 22, 22))
    h = h - ports * 2.0
    salt = np.clip(1 - (y - 0.6) / 1.2, 0, 1) * (y > 0.6) * (0.6 + 0.4 * fbm((H, W), (3, 60), 3))
    alb = alb * (1 - salt[..., None] * 0.18) + salt[..., None] * srgb((185, 186, 182)) * 0.18
    boot = ((y > -0.3) & (y <= 0.6)).astype(float)
    under = (y <= -0.3).astype(float)
    alb = alb * (1 - boot[..., None]) + boot[..., None] * srgb((24, 24, 26)) * (1 + (blot - 0.5) * 0.1)[..., None]
    slime = np.exp(-((y - 0.05) / 0.12) ** 2) * boot * fbm((H, W), (2, 80), 3)
    alb = alb * (1 - slime[..., None] * 0.4) + slime[..., None] * srgb((70, 72, 50)) * 0.4
    alb = alb * (1 - under[..., None]) + under[..., None] * srgb((28, 38, 62)) * (1 + (blot - 0.5) * 0.15)[..., None]
    rough = 0.55 + (blot - 0.5) * 0.1 + salt * 0.15 + st * 0.05 + wet * 0.1 + rust * 0.15 - rub * 0.1
    rough = rough * (1 - boot) + boot * 0.5
    rough = rough * (1 - under) + under * 0.65
    cx = ((63.7 + 53.0) if starboard else (63.7 - 53.0)) * ppu_u
    m = stamp(np.zeros((H, W)), two, cx, (9.5 - 5.9) * ppu_v, int(3.6 * ppu_u), int(4.2 * ppu_v))
    shadow = np.roll(np.roll(m, 2, 0), 2, 1)
    alb = alb * (1 - shadow[..., None] * 0.6) + shadow[..., None] * srgb((15, 15, 15)) * 0.6
    alb = alb * (1 - m[..., None]) + m[..., None] * srgb((88, 90, 92))
    for zc in (-60.5, 62.5):
        for k in range(5):
            tick = ((np.abs(zz - zc) < 0.15) & (np.abs(y - (-0.2 - k * 0.6)) < 0.08)).astype(float)
            alb = alb * (1 - tick[..., None]) + tick[..., None] * srgb((210, 210, 205))
    return alb, h, rough
P = side(False); S_ = side(True)
alb = np.concatenate([P[0], S_[0]], 0); h = np.concatenate([P[1], S_[1]], 0); rough = np.concatenate([P[2], S_[2]], 0)
save("hull_albedo", alb); save("hull_normal", normal_from_height(h, 2.0), srgb=False); save("hull_orm", orm(rough), srgb=False)

# ------------------------------------------------------------------ 5. window band (u period 1.5 m, v 1.3 m) 256 x 256
N = 256
vv, uu = np.mgrid[0:N, 0:N] / N
u = uu * 1.5; v = (1 - vv) * 1.3
frame = (u > 1.25) | (v < 0.06) | (v > 1.24)
gasket = ((np.abs(u - 1.25) < 0.03) | (np.abs(u) < 0.03) | (np.abs(v - 0.06) < 0.02) | (np.abs(v - 1.24) < 0.02)) & ~frame
sky = np.clip(v / 1.3, 0, 1)
alb = np.ones((N, N, 3)) * srgb((10, 18, 22))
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
grid = np.clip(np.maximum(line_mask(uu, 0.0625, 4, N), line_mask(vv, 0.0625, 4, N)) * 1.0 + 0.12, 0, 1)
save("net_albedo", np.ones((N, N, 3)) * srgb((45, 46, 46)), alpha=grid)
print("TEXGEN DONE")
