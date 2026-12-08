# Stack a render above its reference (same size), cropped to a band, with a 50 m grid tick row. python3 stack.py r.png ref.jpg out.jpg y0 y1
import sys
from PIL import Image, ImageDraw
r = Image.open(sys.argv[1]).convert("RGB"); f = Image.open(sys.argv[2]).convert("RGB").resize(r.size)
y0, y1 = int(sys.argv[4]), int(sys.argv[5])
a = r.crop((0, y0, r.width, y1)); b = f.crop((0, y0, r.width, y1))
out = Image.new("RGB", (r.width, 2 * (y1 - y0)))
out.paste(a, (0, 0)); out.paste(b, (0, y1 - y0))
d = ImageDraw.Draw(out)
for x in range(0, r.width, 50):
    d.line([(x, 0), (x, out.height)], fill=(255, 0, 0) if x % 250 == 0 else (90, 90, 90), width=1)
for y in range(0, out.height, 25):
    d.line([(0, y), (12, y)], fill=(255, 255, 0))
out.save(sys.argv[3], quality=88)
