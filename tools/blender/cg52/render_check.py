# Cloud check renders of the CG-52 beside the reference views (Workbench, flat material colours; the real look check
# is the in-game ship review on the PC). Geometry .blend only:
#   python3 ../bpy_cli.py -b cg52.blend --python render_check.py -- <prefix> [views]   -> <prefix>_sheet.jpg
# "side" is an orthographic starboard profile laid 50/50 over the store render 59f4732512 (bow right = starboard).
import bpy, math, sys, os
from mathutils import Vector
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
HERE = os.path.dirname(os.path.abspath(__file__))
pre = args[0] if args else os.path.join(HERE, "out", "chk")
only = args[1].split(",") if len(args) > 1 else None
os.makedirs(os.path.dirname(pre), exist_ok=True)
REF = os.path.join(HERE, "..", "..", "..", "docs", "reference", "cg52")
COL = {"M_Hull": (0.55, 0.58, 0.6), "M_Antifoul": (0.35, 0.07, 0.05), "M_BootTop": (0.02, 0.02, 0.02), "M_Deck": (0.22, 0.23, 0.23),
       "M_FlightDeck": (0.15, 0.16, 0.16), "M_Radome": (0.85, 0.86, 0.85), "M_Glass": (0.02, 0.03, 0.04), "M_SPY": (0.62, 0.6, 0.55),
       "M_FunnelBlack": (0.02, 0.02, 0.02), "M_Black": (0.02, 0.02, 0.02), "M_Bronze": (0.5, 0.35, 0.1), "M_Red": (0.6, 0.15, 0.05),
       "M_VLS": (0.7, 0.72, 0.72), "M_Interior": (0.3, 0.3, 0.3), "M_FitDark": (0.12, 0.13, 0.14), "M_Rubber": (0.1, 0.1, 0.1),
       "M_Super": (0.5, 0.53, 0.55), "M_Fit": (0.5, 0.53, 0.55), "M_White": (0.8, 0.8, 0.78), "M_Shutter": (0.45, 0.48, 0.5),
       "M_Net": (0.25, 0.25, 0.25), "M_Soot": (0.1, 0.1, 0.1), "M_Bulwark": (0.5, 0.52, 0.54)}
for m in bpy.data.materials:
    c = next((v for k, v in COL.items() if m.name.startswith(k)), (0.5, 0.5, 0.5))
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    if b:
        b.inputs["Base Color"].default_value = (*c, 1); b.inputs["Roughness"].default_value = 0.5
sc = bpy.context.scene
sc.render.engine = 'CYCLES'; sc.cycles.samples = 12; sc.cycles.use_denoising = False
sc.render.resolution_x, sc.render.resolution_y = 960, 540
sc.render.film_transparent = False
w = sc.world or bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (0.75, 0.78, 0.82, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 0.9
sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN')); sc.collection.objects.link(sun)
sun.data.energy = 3.5; sun.rotation_euler = (math.radians(35), math.radians(10), math.radians(60))
for o in bpy.data.objects:
    if o.name.endswith("_Far") or o.get("module_preview") and False:
        o.hide_render = True
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam); sc.camera = cam
MPP = 172.8 / 1848.0                         # ref 59f4: stem..transom 1848 px
VIEWS = (("side", None, None, None, "59f4732512.jpg"),
         ("q_port_aft", (-95, -150, 70), 38, (0, -20, 8), "ef3245a1dd.jpg"),
         ("q_stbd_aft", (95, -150, 85), 38, (0, -20, 8), "b2a9bd656b.jpg"),
         ("q_stbd_bow", (110, 140, 75), 38, (0, 10, 8), "8ac1258cd4.jpg"),
         ("photo_pq", (-120, -170, 95), 55, (0, -12, 8), "photos/stbd_quarter_high_cg59.jpg"),
         ("photo_fwd", (-25, 150, 45), 45, (0, 25, 12), "photos/fwd_gun_superstructure_cg55.jpg"),
         ("stern", (0, -175, 32), 50, (0, -20, 12), "photos/stern_on_cg61.jpg"),
         ("top", (0.01, 0.0, 330.0), 50, (0, 0.0, 0), None),
         ("mid_s", (55, -5, 22), 30, (0, -5, 12), None), ("mid_p", (-50, 10, 30), 30, (0, 5, 13), None),
         ("aft_close", (30, -70, 25), 28, (0, -40, 10), None), ("fwd_close", (35, 75, 28), 30, (0, 35, 12), None),
         # close inspection (floating parts, open walls): bridge, CIWS/funnels, aft block, under the flight deck
         ("x_bridge_p", (-28, 48, 24), 35, (0, 26, 17), None), ("x_ciws_s", (30, 8, 18), 35, (3, 6, 15), None),
         ("x_aft_s", (32, -36, 24), 35, (0, -24, 15), None), ("x_fdeck_low_p", (-24, -58, 9), 30, (0, -40, 7), None),
         ("x_funnel_p", (-26, 0, 30), 35, (0, 6, 18), None), ("x_bow", (22, 98, 14), 35, (0, 72, 7), None),
         ("x_bridge_top_s", (16, 40, 30), 30, (0, 22, 20), None), ("x_bridge_top_p", (-16, 10, 28), 30, (0, 21, 19), None),
         ("x_fdeck_stairs", (14, -66, 12), 30, (0, -52, 8), None), ("x_rafts", (14, 5, 13), 30, (6, 5, 9), None),
         ("x_foremast", (12, 34, 30), 30, (0, 22, 25), None), ("x_close_a", (-22, -6, 34), 30, (0, 18, 19), None), ("x_mainmast_top", (8, 2, 37), 35, (0, -4.6, 33.5), None),
         ("x_hangar_aft", (0, -100, 22), 30, (0, -40, 8), None), ("x_stern_q", (-30, -100, 16), 30, (0, -66, 6), None))
from PIL import Image
tiles = []
for tag, pos, lens, look, ref in VIEWS:
    if only and tag not in only:
        continue
    if tag == "side":
        cam.data.type = 'ORTHO'; cam.data.ortho_scale = 1920 * MPP
        cy, cz = -(974 - 960) * MPP, 6.0 - (540 - 535) * MPP
        cam.location = (300, cy, cz); cam.rotation_euler = (math.radians(90), 0, math.radians(90))
    else:
        cam.data.type = 'PERSP'; cam.data.lens = lens
        cam.location = Vector(pos)
        cam.rotation_euler = (Vector(look) - cam.location).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = f"{pre}_{tag}.png"
    bpy.ops.render.render(write_still=True)
    im = Image.open(sc.render.filepath).convert("RGB").resize((960, 540))
    if ref:
        r = Image.open(os.path.join(REF, ref)).convert("RGB")
        r = r.resize((int(r.width * 540 / r.height), 540))
        if tag == "side":
            r = r.resize((960, 540))
            t = Image.new("RGB", (1920, 1080), "white"); t.paste(r, (0, 0)); t.paste(im, (960, 0))
            t.paste(Image.blend(r, im, 0.5).resize((1920, 540)), (0, 540))
        else:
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
