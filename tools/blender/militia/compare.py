# Overlay a same-angle render on its reference (50/50 blend plus an edge overlay) for base-form checks.
#   python3 compare.py <render.png> <ref.jpg> <out.jpg> [dx] [dy]
import sys
from PIL import Image, ImageChops, ImageFilter, ImageOps
r = Image.open(sys.argv[1]).convert("RGB")
f = Image.open(sys.argv[2]).convert("RGB").resize(r.size)
dx = int(sys.argv[4]) if len(sys.argv) > 4 else 0
dy = int(sys.argv[5]) if len(sys.argv) > 5 else 0
r = ImageChops.offset(r, dx, dy)
edges = ImageOps.autocontrast(r.convert("L").filter(ImageFilter.FIND_EDGES))
out = Image.blend(f, r, 0.45)
red = Image.new("RGB", r.size, (255, 40, 40))
out.paste(red, mask=edges.point(lambda v: 255 if v > 60 else 0))
out.save(sys.argv[3], quality=88)
