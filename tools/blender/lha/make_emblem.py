"""Island port-face emblem panel (ref10): the keyed winged-anchors art from Takeru's photo (emblem_src.png) over a
full-width white "BEWARE OF JET BLAST AND ROTORS" stencil, laid out as on LHA-6. Writes emblem_panel.png, whose
aspect matches the EMB_* panel in lhalib. Run with plain python3 (Pillow, numpy)."""
import os, numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
from lhalib import EMB_Y0, EMB_Y1, EMB_Z0, EMB_Z1

HERE = os.path.dirname(os.path.abspath(__file__))
W = 2400
H = int(round(W * (EMB_Z1 - EMB_Z0) / (EMB_Y1 - EMB_Y0)))
src = np.array(Image.open(os.path.join(HERE, "emblem_src.png")).convert("RGBA"))
# the photo crop also caught the bottom of the real stencil (perspective-broken letters): drop it, it is redrawn
src[1000:, :, 3] = 0
src[880:1000, :1040, 3] = 0

# Straighten (Takeru r7: the emblem is level and symmetrical on the ship; the photo looks along the island).
# The real stencil line is a level rectangle on the same wall: its letter corners in ref10 (photo pixels) give
# the wall-plane homography. Word starts along it (B, J, A of AND, end of S) fit one projective map to 2 %.
def homography(pa, pb):
    A, b = [], []
    for (x, y), (u, v) in zip(pa, pb):
        A.append([x, y, 1, 0, 0, 0, -u * x, -u * y]); b.append(u)
        A.append([0, 0, 0, x, y, 1, -v * x, -v * y]); b.append(v)
    return np.append(np.linalg.solve(np.array(A, float), np.array(b, float)), 1.0).reshape(3, 3)
S = 2048 / 1394.0                         # emblem_src = ref10 crop (256..1650, 0..885) scaled by S
def photo_to_src(x, y): return ((x - 256) * S, y * S)
PITCH_OVER_HEIGHT = 0.5                   # stencil letter pitch / letter height (anchors come out as a true X)
Hc = 100.0; P = Hc * PITCH_OVER_HEIGHT
Hm = homography([photo_to_src(262, 611), photo_to_src(262, 708), photo_to_src(1645, 818), photo_to_src(1645, 880)],
                [(0, 0), (0, Hc), (30 * P, 0), (30 * P, Hc)])
ys, xs = np.nonzero(src[:, :, 3] > 20)
q = Hm @ np.stack([xs, ys, np.ones_like(xs)]).astype(float); q /= q[2]
u0, u1, v0, v1 = q[0].min(), q[0].max(), q[1].min(), q[1].max()
k = 2400 / (u1 - u0)
Hk = np.array([[k, 0, -u0 * k], [0, k, -v0 * k], [0, 0, 1]]) @ Hm
inv = np.linalg.inv(Hk); inv /= inv[2, 2]
art = Image.fromarray(src).transform((2400, int((v1 - v0) * k) + 1), Image.PERSPECTIVE, tuple(inv.flatten()[:8]), Image.BICUBIC)
art = art.crop(art.getbbox())

panel = Image.new("RGBA", (W, H), (0, 0, 0, 0))
# stencil: one line across the whole width at the bottom, letters ~0.8 m (photo: ~0.9 m on a 12 m line)
font_path = os.path.join(HERE, "fonts", "AllertaStencil-Regular.ttf")
text = "BEWARE OF JET BLAST AND ROTORS"
CAP_M = 0.60                              # letter height on the ship (photo: ~0.6-0.7 m, condensed stencil face)
cap_px = int(round(CAP_M / (EMB_Z1 - EMB_Z0) * H))
f = ImageFont.truetype(font_path, 400)
gap = int(400 * 0.10)
lw = int(sum(f.getlength(c) for c in text) + gap * (len(text) - 1)) + 20
cap = f.getbbox("H")
line = Image.new("L", (lw, cap[3] + 40), 0)
d = ImageDraw.Draw(line)
x = 10
for c in text:
    d.text((x, 0), c, font=f, fill=255)
    x += f.getlength(c) + gap
line = line.crop(line.getbbox())          # ink box of the whole line
line = line.resize((int(W * 0.985), cap_px), Image.LANCZOS)   # condense to the panel width (ship's narrow stencil)
line = line.filter(ImageFilter.MaxFilter(7))   # r6: strokes too thin once condensed and mip-mapped (read as grey)
txt = Image.new("L", (W, H), 0)
y = H - cap_px - int(H * 0.015)
txt.paste(line, ((W - line.width) // 2, y))
# paint wear: soft grain eats into the alpha a little
rng = np.random.default_rng(6)
g = Image.fromarray((rng.random((H // 8, W // 8)) * 255).astype(np.uint8)).resize((W, H), Image.BILINEAR)
ta = np.array(txt, dtype=np.float32) / 255.0 * (0.94 + 0.06 * np.array(g, dtype=np.float32) / 255.0)
white = np.zeros((H, W, 4), np.uint8); white[..., 0:3] = (238, 238, 232); white[..., 3] = (ta * 255).astype(np.uint8)
stencil_top = y
# art: centred, level, as tall as the room above the letters allows
room = stencil_top - int(H * 0.015)
s = min(room / art.height, W * 0.97 / art.width)
art = art.resize((int(art.width * s), int(art.height * s)), Image.LANCZOS)
panel.alpha_composite(art, ((W - art.width) // 2, 0))   # centred over the stencil
panel.alpha_composite(Image.fromarray(white))
panel.save(os.path.join(HERE, "emblem_panel.png"))
print("emblem panel", W, H, "art", art.size, "letters px", cap_px)
