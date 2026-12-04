"""Crew figure texture atlas (docs/specs/crew_mg_design_spec.md 1.2-1.3): 512 x 512 albedo, normal, ORM.
Run: python3 tools/blender/crew/texgen.py   -> assets/crew/textures/crew_{albedo,normal,orm}.png
Regions (px, x0,y0 to x1,y1, y down):
  coverall 0,0-256,256 | lifejacket 256,0-512,192 | helmet 256,192-384,320 | boots 384,192-512,256
  face tiles 0,384-512,448: 8 x 64 px, face in the top 48 rows, skin strip (hands) in the bottom 16
The face row sits below the helmet/boot regions so no region overlaps (the spec put it at 256..384, which
collides with the helmet tile)."""
import os, numpy as np
from PIL import Image

N = 512
rng = np.random.default_rng(7)
OUT = os.path.join(os.path.dirname(__file__), "../../../assets/crew/textures")
os.makedirs(OUT, exist_ok=True)

alb = np.zeros((N, N, 3), np.float32)
hgt = np.zeros((N, N), np.float32)          # height field -> normal map
rough = np.full((N, N), 0.8, np.float32)
ao = np.ones((N, N), np.float32)

def srgb(c): return np.array(c, np.float32) / 255.0

def noise(h, w, scale, oct=4, seed=0):
    r = np.random.default_rng(seed)
    out = np.zeros((h, w), np.float32); amp = 1.0; tot = 0
    for o in range(oct):
        s = max(1, int(scale * 2 ** o))
        g = r.random((s + 2, s + 2)).astype(np.float32)
        ys = np.linspace(0, s, h); xs = np.linspace(0, s, w)
        y0 = ys.astype(int); x0 = xs.astype(int); fy = ys - y0; fx = xs - x0
        fy = fy * fy * (3 - 2 * fy); fx = fx * fx * (3 - 2 * fx)
        a = g[y0][:, x0]; b = g[y0][:, x0 + 1]; c = g[y0 + 1][:, x0]; d = g[y0 + 1][:, x0 + 1]
        v = (a * (1 - fx) + b * fx) * (1 - fy[:, None]) + (c * (1 - fx) + d * fx) * fy[:, None]
        out += v * amp; tot += amp; amp *= 0.5
    return out / tot

Y, X = np.mgrid[0:N, 0:N].astype(np.float32)

def region(x0, y0, x1, y1):
    return (slice(y0, y1), slice(x0, x1))

# ---------------------------------------------------------------- coverall: navy-blue twill, seams, pocket, folds
r = region(0, 0, 256, 256)
yy, xx = Y[r], X[r]
twill = (np.sin((xx + yy) * 2.2) * 0.5 + 0.5)                       # diagonal twill ribs
n = noise(256, 256, 6, 4, 1)
base = srgb((38, 78, 158))
c = base[None, None, :] * (0.88 + 0.12 * twill[..., None]) * (0.9 + 0.2 * n[..., None])
# seams: vertical side seams and a waist seam (the arms/legs/torso UVs wrap around x, so seams at x=0/128)
seam = np.zeros((256, 256), np.float32)
for sx in (2, 128, 254):
    seam = np.maximum(seam, np.exp(-((xx - sx) ** 2) / 3.0))
seam = np.maximum(seam, np.exp(-((yy - 150) ** 2) / 3.0))             # waist seam (torso band)
c *= (1 - 0.35 * seam[..., None])
# chest pocket and zip fly on the torso front (torso band occupies v 96..200, front centred at u 64)
pocket = ((np.abs(xx - 84) < 13) & (np.abs(yy - 118) < 11)).astype(np.float32)
pk_edge = pocket - ((np.abs(xx - 84) < 11) & (np.abs(yy - 118) < 9))
zip_ = np.exp(-((xx - 64) ** 2) / 1.5) * ((yy > 100) & (yy < 196))
c *= (1 - 0.3 * np.clip(pk_edge, 0, 1)[..., None]) * (1 - 0.4 * zip_[..., None])
# worn paler knees (legs band v 200..256, front at u 64)
knee = np.exp(-(((xx % 128) - 64) ** 2) / 300 - ((yy - 228) ** 2) / 120)
c = c * (1 - 0.25 * knee[..., None]) + srgb((90, 120, 175))[None, None, :] * 0.25 * knee[..., None]
alb[r] = c
folds = noise(256, 256, 3, 3, 2)
hgt[r] = twill * 0.15 + folds * 1.2 - seam * 0.6 + np.clip(pk_edge, 0, 1) * 0.5
rough[r] = 0.85

# ---------------------------------------------------------------- lifejacket: orange coated nylon, panel stitching, straps, tape
r = region(256, 0, 512, 192)
yy, xx = Y[r] - 0, X[r] - 256
n = noise(192, 256, 5, 4, 3)
c = srgb((240, 98, 20))[None, None, :] * (0.92 + 0.1 * n[..., None])
# quilted panels: horizontal stitch lines every 24 px, puffed between
ph = (yy % 24) / 24.0
puff = np.sin(ph * np.pi)
stitch = np.exp(-((yy % 24) ** 2) / 1.2) + np.exp(-(((yy % 24) - 24) ** 2) / 1.2)
c *= (0.85 + 0.15 * puff[..., None]) * (1 - 0.25 * stitch[..., None])
# webbing straps: two horizontal black bands (chest), buckles at the front (u 64 of the 128-px wrap)
strap = ((np.abs(yy - 70) < 5) | (np.abs(yy - 110) < 5)).astype(np.float32)
buckle = strap * (np.abs((xx % 128) - 64) < 7)
c = c * (1 - strap[..., None]) + srgb((30, 30, 32))[None, None, :] * strap[..., None]
c = c * (1 - buckle[..., None]) + srgb((120, 122, 125))[None, None, :] * buckle[..., None]
# reflective tape: two short bars on the chest front, one across the collar (collar band v 150..192)
tape = (((np.abs(yy - 40) < 4) & (np.abs((xx % 128) - 64) > 12) & (np.abs((xx % 128) - 64) < 40))
        | (np.abs(yy - 170) < 4)).astype(np.float32)
c = c * (1 - tape[..., None]) + srgb((215, 220, 215))[None, None, :] * tape[..., None]
alb[r] = c
hgt[r] = puff * 1.0 - stitch * 0.6 + strap * 0.4 + buckle * 0.6
rough[r] = 0.7 - 0.4 * tape + (0.45 - 0.7) * buckle + 0.15 * strap

# ---------------------------------------------------------------- helmet: dark green paint, chips to primer, rim shadow
r = region(256, 192, 384, 320)
yy, xx = Y[r] - 192, X[r] - 256
n = noise(128, 128, 8, 4, 4)
chips = (noise(128, 128, 40, 1, 5) > 0.8).astype(np.float32) * (yy > 112)     # chips near the rim (bottom of the tile)
c = srgb((40, 62, 42))[None, None, :] * (0.9 + 0.15 * n[..., None])
c = c * (1 - chips[..., None]) + srgb((28, 36, 28))[None, None, :] * chips[..., None]
rim = np.clip((yy - 108) / 20, 0, 1)                                 # rim band at the bottom: darker underside
c *= (1 - 0.35 * rim[..., None])
strapc = (np.abs(xx - 32) < 3) | (np.abs(xx - 96) < 3)                # chinstrap anchors over the ears
c[strapc & (yy > 100)] = srgb((30, 30, 28))
alb[r] = c
hgt[r] = n * 0.4 - chips * 0.5
rough[r] = 0.55 + 0.1 * chips
ao[r] *= 1 - 0.3 * rim

# ---------------------------------------------------------------- boots: black leather, scuffed toe, rubber sole
r = region(384, 192, 512, 256)
yy, xx = Y[r] - 192, X[r] - 384
n = noise(64, 128, 10, 3, 6)
c = srgb((28, 28, 30))[None, None, :] * (0.9 + 0.25 * n[..., None])
scuff = np.exp(-((xx - 64) ** 2) / 200 - ((yy - 20) ** 2) / 80) * n
c += 0.08 * scuff[..., None]
sole = (yy > 50).astype(np.float32)
c = c * (1 - sole[..., None]) + srgb((22, 22, 22))[None, None, :] * sole[..., None]
alb[r] = c
hgt[r] = n * 0.3 + sole * 0.3
rough[r] = 0.6 + 0.3 * sole

# ---------------------------------------------------------------- face tiles (8 x 64 px) at v 384..448
SKIN = [(241, 208, 182), (226, 183, 150), (214, 170, 124), (190, 140, 98), (160, 108, 72), (124, 80, 52), (92, 58, 40), (62, 40, 30)]
HAIR = [(120, 85, 50), (150, 80, 40), (25, 22, 20), (50, 35, 25), (25, 22, 20), (25, 22, 20), (25, 22, 20), (25, 22, 20)]
BROW_W = [1.0, 0.8, 1.2, 1.0, 1.3, 1.1, 1.2, 1.0]
STUBBLE = [False, False, False, True, False, False, True, False]
for i in range(8):
    x0, y0 = i * 64, 384
    r = region(x0, y0, x0 + 64, y0 + 64)
    yy, xx = Y[r] - y0, X[r] - x0
    skin = srgb(SKIN[i]); hair = srgb(HAIR[i])
    n = noise(64, 64, 6, 3, 10 + i)
    c = skin[None, None, :] * (0.95 + 0.08 * n[..., None])
    # face lives in rows 0..47; the head's front maps u 16..48 (centre 32), eyes at row 20, mouth at row 34
    dark = i >= 5
    # cheeks and nose: warm tint (lighter highlight on dark skin so the face still reads under the helmet)
    cheek = np.exp(-(((xx - 22) ** 2) + ((yy - 27) ** 2)) / 14) + np.exp(-(((xx - 42) ** 2) + ((yy - 27) ** 2)) / 14)
    tint = srgb((200, 90, 80)) if not dark else skin * 1.35
    c = c * (1 - 0.25 * cheek[..., None]) + tint[None, None, :] * 0.25 * cheek[..., None]
    nose = np.exp(-(((xx - 32) ** 2) / 4 + ((yy - 27) ** 2) / 10))
    c = c * (1 - 0.18 * nose[..., None]) + (skin * (0.7 if not dark else 1.4))[None, None, :] * 0.18 * nose[..., None]
    # eyes: two dark dots 4 px wide with a faint white
    for ex in (25, 39):
        e = (((xx - ex) / 2.4) ** 2 + ((yy - 21) / 2.0) ** 2) < 1
        w = (((xx - ex) / 3.2) ** 2 + ((yy - 21) / 1.9) ** 2) < 1
        c[w] = c[w] * 0.3 + 0.7 * srgb((225, 222, 215))
        c[e] = srgb((22, 18, 16))
    # brows
    for bx in (25, 39):
        b = (np.abs(yy - 16.5) < 0.9 * BROW_W[i]) & (np.abs(xx - bx) < 4)
        c[b] = hair
    # mouth line
    m = (np.abs(yy - 34) < 0.8) & (np.abs(xx - 32) < 4)
    c[m] = skin * 0.5
    # hair at the temples (sides of the head, under the helmet rim)
    temple = ((xx < 10) | (xx > 54)) & (yy < 14)
    c[temple] = hair
    if STUBBLE[i]:
        # soft jaw shadow: a stubble / moustache shade, smooth so it reads as tone, not blotches
        st = np.exp(-(((xx - 32) / 11) ** 4 + ((yy - 37) / 7) ** 4)) * np.clip(1 - np.abs(yy - 30.5) / 1.5, 0, 1).clip(0.6, 1)
        c = c * (1 - 0.3 * st[..., None]) + hair[None, None, :] * 0.3 * st[..., None]
    # hand strip: rows 48..63 plain skin
    c[yy >= 48] = skin * (0.95 + 0.05 * n[yy >= 48][:, None])
    alb[r] = c
    hgt[r] = nose * 0.6 + n * 0.1
    rough[r] = 0.6

# ---------------------------------------------------------------- write
def save(a, name):
    Image.fromarray(np.clip(a * 255 + 0.5, 0, 255).astype(np.uint8)).save(os.path.join(OUT, name))

save(np.clip(alb, 0, 1), "crew_albedo.png")
gy, gx = np.gradient(hgt)
nm = np.dstack([-gx * 1.5, gy * 1.5, np.ones_like(hgt)])     # OpenGL-style (Godot): +Y up in texture space
nm /= np.linalg.norm(nm, axis=2, keepdims=True)
save(nm * 0.5 + 0.5, "crew_normal.png")
save(np.dstack([ao, np.clip(rough, 0, 1), np.zeros_like(ao)]), "crew_orm.png")
print("crew textures ->", os.path.abspath(OUT))
