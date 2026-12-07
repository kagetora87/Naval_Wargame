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
ys, xs = np.nonzero(src[:, :, 3] > 20)
art = Image.fromarray(src[ys.min():ys.max() + 1, xs.min():xs.max() + 1])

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
# art: right-aligned over the stencil end like the photo, as tall as the room above the letters allows
room = stencil_top - int(H * 0.015)
s = min(room / art.height, W * 0.97 / art.width)
art = art.resize((int(art.width * s), int(art.height * s)), Image.LANCZOS)
panel.alpha_composite(art, (W - art.width - int(W * 0.01), 0))
panel.alpha_composite(Image.fromarray(white))
panel.save(os.path.join(HERE, "emblem_panel.png"))
print("emblem panel", W, H, "art", art.size, "letters px", cap_px)
