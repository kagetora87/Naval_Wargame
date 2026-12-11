# Cloud check renders of the test boat beside the reference views (Cycles CPU, small, flat material colours; the real
# look check is the in-game ship review on the PC). Geometry .blend only:
#   python3 ../bpy_cli.py -b test_boat.blend --python render_check.py -- <prefix>     -> <prefix>_sheet.jpg
import bpy, math, sys, os
from mathutils import Vector
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
HERE = os.path.dirname(os.path.abspath(__file__))
pre = args[0] if args else os.path.join(HERE, "out", "chk")
os.makedirs(os.path.dirname(pre), exist_ok=True)
REF = os.path.join(HERE, "..", "..", "..", "docs", "reference", "test_boat")
COL = {"M_Gel": (0.80, 0.16, 0.012), "M_NonSkid": (0.62, 0.12, 0.01), "M_Band": (0.03, 0.03, 0.035), "M_Cowl": (0.8, 0.8, 0.78),
       "M_Leg": (0.45, 0.46, 0.46), "M_CowlLow": (0.04, 0.045, 0.05), "M_Black": (0.02, 0.02, 0.02), "M_Vinyl": (0.02, 0.02, 0.022), "M_Steel": (0.6, 0.6, 0.62),
       "M_Glass": (0.05, 0.08, 0.1), "M_Dash": (0.05, 0.05, 0.05), "M_Frame": (0.78, 0.15, 0.012), "M_Num": (0.0, 0.0, 0.0)}
for m in bpy.data.materials:
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    if b:
        c = next((v for k, v in COL.items() if m.name.startswith(k)), (0.5, 0.5, 0.5))
        b.inputs["Base Color"].default_value = (*c, 1); b.inputs["Roughness"].default_value = 0.4
sc = bpy.context.scene
sc.render.engine = 'CYCLES'; sc.cycles.samples = 16; sc.cycles.use_denoising = False
sc.render.resolution_x, sc.render.resolution_y = 760, 420
w = sc.world or bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (0.75, 0.78, 0.82, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 0.9
sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN')); sc.collection.objects.link(sun)
sun.data.energy = 3.5; sun.rotation_euler = (math.radians(35), math.radians(10), math.radians(60))
for o in bpy.data.objects:
    if o.name.endswith("_Far"):
        o.hide_render = True
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam); sc.camera = cam
VIEWS = (("ref1", (5.2, -6.8, 4.6), 35, (0, -0.3, 0.7), "ref1_stbd_quarter_high.jpg"),
         ("ref2", (11.0, -2.0, 2.4), 45, (0, 0.2, 0.55), "ref2_stbd_side_high.jpg"),
         ("ref3", (11.5, -1.6, 1.0), 45, (0, 0.2, 0.55), "ref3_stbd_side.jpg"),
         ("bowq", (5.0, 7.5, 2.6), 35, (0, 0.5, 0.6), None), ("top", (0.01, 0.0, 14.0), 35, (0, 0.0, 0), None),
         ("stern", (2.2, -7.5, 1.3), 35, (0, -1.0, 0.5), None))
from PIL import Image
tiles = []
for tag, pos, lens, look, ref in VIEWS:
    cam.data.lens = lens
    cam.location = Vector(pos)
    cam.rotation_euler = (Vector(look) - cam.location).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = f"{pre}_{tag}.png"
    bpy.ops.render.render(write_still=True)
    im = Image.open(sc.render.filepath).convert("RGB")
    if ref:
        r = Image.open(os.path.join(REF, ref)).convert("RGB")
        r = r.resize((int(r.width * 420 / r.height), 420))
        t = Image.new("RGB", (r.width + im.width, 420), "white"); t.paste(r, (0, 0)); t.paste(im, (r.width, 0))
        tiles.append(t)
    else:
        tiles.append(im)
W = max(t.width for t in tiles)
sheet = Image.new("RGB", (W, sum(t.height for t in tiles)), "white")
y = 0
for t in tiles:
    sheet.paste(t, (0, y)); y += t.height
sheet.save(f"{pre}_sheet.jpg", quality=85)
print("RENDERED", f"{pre}_sheet.jpg")
