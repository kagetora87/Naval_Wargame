# Renders the fleet prefix "琼三沙渔" (Hainan, Sansha, fishing) once in the cloud with PIL into tex_src/prefix_zh.png;
# texgen.py stamps it on both bows ahead of the runtime hull number (ships/markings, style pafmm). The PC's Blender
# cannot render CJK itself. Run: python3 make_lettering.py (needs the WenQuanYi Zen Hei font).
import os
from PIL import Image, ImageDraw, ImageFont, ImageFilter
D = os.path.join(os.path.dirname(os.path.abspath(__file__)), "tex_src")
os.makedirs(D, exist_ok=True)
ZH = "/usr/share/fonts/truetype/wqy/wqy-zenhei.ttc"


def render(txt, font, H, shear=0.0, pad=0.04):
    big = Image.new("L", (H * len(txt) * 2 + 200, int(H * 2)), 0)
    d = ImageDraw.Draw(big)
    bb = d.textbbox((0, 0), txt, font=font)
    d.text((100 - bb[0], int(H * 0.5) - bb[1]), txt, fill=255, font=font)
    if shear:
        big = big.transform(big.size, Image.AFFINE, (1, shear, -shear * big.size[1] / 2, 0, 1, 0), Image.BICUBIC)
    box = big.getbbox()
    im = big.crop(box)
    p = int(im.size[1] * pad)
    out = Image.new("L", (im.size[0] + 2 * p, im.size[1] + 2 * p), 0)
    out.paste(im, (p, p))
    return out


# ref1: heavy slanted characters; zenhei is a plain sans, so thicken the strokes and slant 12 deg
im = render("琼三沙渔", ImageFont.truetype(ZH, 400), 400, shear=0.21).filter(ImageFilter.MaxFilter(9))
im.save(os.path.join(D, "prefix_zh.png"))
print("lettering written", sorted(os.listdir(D)), im.size)
