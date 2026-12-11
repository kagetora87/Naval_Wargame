# Cloud check renders of the Type 072-III beside the reference views (Cycles CPU, small, flat material colours; the real
# look check is the in-game ship review on the PC). Geometry .blend only:
#   python3 ../bpy_cli.py -b type072iii.blend --python render_check.py -- <prefix>     -> <prefix>_sheet.jpg
import bpy, math, sys, os
from mathutils import Vector
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
HERE = os.path.dirname(os.path.abspath(__file__))
pre = args[0] if args else os.path.join(HERE, "out", "chk")
os.makedirs(os.path.dirname(pre), exist_ok=True)
REF = os.path.join(HERE, "..", "..", "..", "docs", "reference", "type072iii", "turbosquid")
COL = {"M_Hull": (0.55, 0.58, 0.6), "M_Antifoul": (0.35, 0.07, 0.05), "M_BootTop": (0.02, 0.02, 0.02), "M_Deck": (0.18, 0.2, 0.2),
       "M_HeloDeck": (0.12, 0.13, 0.13), "M_Radome": (0.85, 0.86, 0.85), "M_Glass": (0.02, 0.03, 0.04), "M_GalleryWall": (0.08, 0.09, 0.1),
       "M_FunnelBlack": (0.02, 0.02, 0.02), "M_Black": (0.02, 0.02, 0.02), "M_Bronze": (0.5, 0.35, 0.1), "M_Red": (0.6, 0.15, 0.05),
       "M_Super": (0.5, 0.53, 0.55), "M_TankDeck": (0.1, 0.11, 0.11), "M_DockFloor": (0.1, 0.11, 0.11), "M_HoldWall": (0.7, 0.71, 0.68), "M_DoorIn": (0.45, 0.48, 0.5), "M_Awning": (0.85, 0.85, 0.82), "M_Timber": (0.3, 0.18, 0.08), "M_Light": (1, 0.9, 0.7), "M_Fit": (0.5, 0.53, 0.55), "M_White": (0.8, 0.8, 0.78)}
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
VIEWS = (("side", (175, 0, 4), 50, (0, 0, 5), "005.jpg"),
         ("q_stbd_bow", (62, 98, 36), 50, (0, 8, 5), "003.jpg"),
         ("q_stern", (-38, -105, 40), 50, (0, -32, 7), "008.jpg"),
         ("top_q", (-75, -85, 100), 50, (0, 5, 3), "010.jpg"),
         ("bow_open", (26, 84, 9), 45, (0, 52, 2.5), "../photos/11_913_072A_bow_doors_open_ramp.jpg"),
         ("stern_open", (14, -88, 13), 45, (0, -56, 3), "../photos/03_aerial_stern_door_open.jpg"))
from mathutils import Matrix
COVERS = [(o, o.matrix_basis.copy()) for o in bpy.data.objects if "open_deg" in o.keys()]


def pose(t):
    for o, rest in COVERS:
        w0, w1 = o.get("win0", 0.0), o.get("win1", 1.0)
        v = min(1.0, max(0.0, (t - w0) / max(1e-3, w1 - w0)))
        o.matrix_basis = rest @ Matrix.Rotation(math.radians(o["open_deg"] * v), 4, 'X')
    bpy.context.view_layer.update()
from PIL import Image
tiles = []
for tag, pos, lens, look, ref in VIEWS:
    cam.data.lens = lens
    pose(1.0 if tag.endswith('_open') else 0.0)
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
