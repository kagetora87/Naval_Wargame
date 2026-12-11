# Cloud check renders of the Type 815 beside the reference views (Cycles CPU, small, flat material colours; the real
# look check is the in-game ship review on the PC). Geometry .blend only:
#   python3 ../bpy_cli.py -b type815.blend --python render_check.py -- <prefix>     -> <prefix>_sheet.jpg
import bpy, math, sys, os
from mathutils import Vector
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
HERE = os.path.dirname(os.path.abspath(__file__))
pre = args[0] if args else os.path.join(HERE, "out", "chk")
os.makedirs(os.path.dirname(pre), exist_ok=True)
REF = os.path.join(HERE, "..", "..", "..", "docs", "reference", "type815", "turbosquid")
COL = {"M_Hull": (0.55, 0.58, 0.6), "M_Antifoul": (0.35, 0.07, 0.05), "M_BootTop": (0.02, 0.02, 0.02), "M_Deck": (0.18, 0.2, 0.2),
       "M_HeloDeck": (0.12, 0.13, 0.13), "M_Radome": (0.85, 0.86, 0.85), "M_Glass": (0.02, 0.03, 0.04), "M_GalleryWall": (0.08, 0.09, 0.1),
       "M_FunnelBlack": (0.02, 0.02, 0.02), "M_Black": (0.02, 0.02, 0.02), "M_Bronze": (0.5, 0.35, 0.1), "M_Red": (0.6, 0.15, 0.05),
       "M_Super": (0.5, 0.53, 0.55), "M_Fit": (0.5, 0.53, 0.55), "M_White": (0.8, 0.8, 0.78)}
for m in bpy.data.materials:
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    if b:
        c = next((v for k, v in COL.items() if m.name.startswith(k)), (0.5, 0.5, 0.5))
        b.inputs["Base Color"].default_value = (*c, 1); b.inputs["Roughness"].default_value = 0.4
sc = bpy.context.scene
sc.render.engine = 'CYCLES'; sc.cycles.samples = 16; sc.cycles.use_denoising = False
sc.render.resolution_x, sc.render.resolution_y = 960, 540
w = sc.world or bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (0.75, 0.78, 0.82, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 0.9
sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN')); sc.collection.objects.link(sun)
sun.data.energy = 3.5; sun.rotation_euler = (math.radians(35), math.radians(10), math.radians(60))
for o in bpy.data.objects:
    if o.name.endswith("_Far"):
        o.hide_render = True
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam); sc.camera = cam
VIEWS = (("q_stbd_aft", (120, -170, 75), 50, (0, -6, 8), "dongdiao_white_0020.jpg"),
         ("q_port_bow", (-115, 160, 70), 50, (0, 4, 8), "dongdiao_white_0090.jpg"),
         ("bow_low", (55, 125, 24), 40, (0, 10, 9), "dongdiao_white_0110.jpg"),
         ("side", (260, 0, 10), 50, (0, 0, 8), None), ("top", (0.01, 0.0, 330.0), 50, (0, 0.0, 0), "dongdiao_white_0050.jpg"),
         ("stern", (55, -140, 35), 45, (0, -50, 5), "dongdiao_white_0080.jpg"))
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
        r = r.resize((int(r.width * 540 / r.height), 540))
        t = Image.new("RGB", (r.width + im.width, 540), "white"); t.paste(r, (0, 0)); t.paste(im, (r.width, 0))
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
