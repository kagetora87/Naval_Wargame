# Renders the coast guard lettering masks once (cloud, PIL) into tex_src/*.png; texgen.py stamps them into the
# hull, flight deck and LED board textures. Run: python3 make_lettering.py (needs the WenQuanYi Zen Hei font for the
# Chinese characters, which the PC's Blender cannot render itself).
import os
from PIL import Image, ImageDraw, ImageFont
D = os.path.join(os.path.dirname(os.path.abspath(__file__)), "tex_src")
os.makedirs(D, exist_ok=True)
ZH = "/usr/share/fonts/truetype/wqy/wqy-zenhei.ttc"
SAIRA = os.path.join(os.path.dirname(os.path.abspath(__file__)), "../../../assets/fonts/markings/Saira-Variable.ttf")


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


def saira(px, wdth, wght):
    f = ImageFont.truetype(SAIRA, px)
    try:
        f.set_variation_by_axes([wght, wdth])
    except Exception as e:
        print("variation", e)
    return f


zh = ImageFont.truetype(ZH, 400)
render("中国海警", zh, 400).save(os.path.join(D, "ccg_zh.png"))
render("CHINA COAST GUARD", saira(400, 62, 700), 400).save(os.path.join(D, "ccg_en.png"))
render("1301", saira(400, 85, 800), 400, shear=0.22).save(os.path.join(D, "num_bow.png"))
render("1301", saira(400, 85, 700), 400).save(os.path.join(D, "num_deck.png"))
render("H", saira(400, 100, 800), 400).save(os.path.join(D, "helo_h.png"))
render("中国海警 1301", ImageFont.truetype(ZH, 200), 200).save(os.path.join(D, "led.png"))
render("中国      海警", ImageFont.truetype(ZH, 200), 200).save(os.path.join(D, "fascia.png"))
print("lettering written", sorted(os.listdir(D)))
