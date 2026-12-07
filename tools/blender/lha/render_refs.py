# Same-angle check renders against Takeru's reference photos (Cycles CPU, quick).
#   blender -b ddg51.blend --python render_refs.py -- <outdir> [shots] [samples]
import bpy, sys, os, math
from mathutils import Vector
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = args[0] if args else "/tmp/lha_refs"
ONLY = args[1].split(",") if len(args) > 1 and args[1] != "all" else None
SAMPLES = int(args[2]) if len(args) > 2 else 12
os.makedirs(OUT, exist_ok=True)
sc = bpy.context.scene
sc.render.engine = "CYCLES"; sc.cycles.device = "CPU"; sc.cycles.samples = SAMPLES
sc.render.resolution_x, sc.render.resolution_y = 1400, 900
w = sc.world or bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
bg = w.node_tree.nodes["Background"]; bg.inputs[0].default_value = (0.55, 0.68, 0.85, 1); bg.inputs[1].default_value = 0.9
for o in [o for o in bpy.data.objects if o.type in ('LIGHT', 'CAMERA')]:
    bpy.data.objects.remove(o)
sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN')); sun.data.energy = 4.0
sun.rotation_euler = (math.radians(40), math.radians(10), math.radians(-30)); sc.collection.objects.link(sun)
if "Sea" not in bpy.data.objects:
    me = bpy.data.meshes.new("Sea"); me.from_pydata([(-3000, -3000, 0), (3000, -3000, 0), (3000, 3000, 0), (-3000, 3000, 0)], [], [(0, 1, 2, 3)])
    sea = bpy.data.objects.new("Sea", me); sc.collection.objects.link(sea)
    m = bpy.data.materials.new("SeaM"); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]; b.inputs["Base Color"].default_value = (0.02, 0.07, 0.16, 1); b.inputs["Roughness"].default_value = 0.15
    me.materials.append(m)
for o in bpy.data.objects:
    if o.name.endswith("_Far"):
        o.hide_render = True
COL = {"M_Antifoul": (0.26, 0.03, 0.025), "M_Deck": (0.06, 0.075, 0.10), "M_Foredeck": (0.06, 0.075, 0.10),
       "M_FlightDeck": (0.045, 0.05, 0.06), "M_HangarDeck": (0.06, 0.065, 0.07), "M_HangarWhite": (0.6, 0.61, 0.6), "M_Light": (1.0, 0.95, 0.8), "M_Yellow": (0.65, 0.4, 0.04), "M_LiftDeck": (0.05, 0.055, 0.065), "M_Glass": (0.012, 0.03, 0.035), "M_Interior": (0.1, 0.11, 0.12),
       "M_Black": (0.01, 0.01, 0.012), "M_Metal": (0.1, 0.1, 0.1), "M_Bronze": (0.3, 0.18, 0.05), "M_Radome": (0.75, 0.75, 0.72),
       "M_Red": (0.42, 0.02, 0.02), "M_Array": (0.5, 0.5, 0.46), "M_Louvre": (0.02, 0.022, 0.026), "M_VLS": (0.19, 0.21, 0.24)}
for m in bpy.data.materials:
    if m.name == "SeaM" or not m.use_nodes or any(n.type == 'TEX_IMAGE' for n in m.node_tree.nodes):
        continue
    b = m.node_tree.nodes.get("Principled BSDF")
    if b:
        c = COL.get(m.name, (0.40, 0.43, 0.45))
        b.inputs["Base Color"].default_value = (*c, 1); b.inputs["Roughness"].default_value = 0.6
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam); sc.camera = cam
SHOTS = {
    "ref1_bow_high": ((55.0, 300.0, 120.0), (-2.0, -10.0, 12.0), 38),
    "ref2_stern_high": ((-6.0, -340.0, 150.0), (0.0, -30.0, 14.0), 42),
    "ref3_stern_low": ((2.0, -300.0, 18.0), (0.0, -100.0, 22.0), 60),
    "ref4_port": ((-480.0, 10.0, 6.0), (0.0, 0.0, 14.0), 45),
    "ref8_stbd": ((420.0, -40.0, 14.0), (0.0, -5.0, 16.0), 42),
    "ref9_port_bow": ((-230.0, 260.0, 105.0), (0.0, 0.0, 14.0), 40),
    "ref7_bow_top": ((0.0, 260.0, 300.0), (0.0, -10.0, 15.0), 42),
    "top": ((0.0, 0.0, 700.0), (0.0, 0.0, 0.0), 50),
    "island_close": ((-70.0, 40.0, 50.0), (13.0, -5.0, 32.0), 35),
    "elev_s": ((90.0, -40.0, 25.0), (22.0, -80.0, 14.0), 35),
    "elev_p": ((-90.0, -10.0, 25.0), (-22.0, -45.0, 14.0), 35),
    "hangar_s": ((60.0, -80.0, 13.0), (0.0, -80.0, 13.0), 30),
    "stern_low": ((0.0, -185.0, 21.0), (0.0, -124.0, 15.5), 42),
    "stern_q_port": ((-62.0, -178.0, 42.0), (-4.0, -123.0, 15.5), 38),
    "stern_q_stbd": ((62.0, -178.0, 42.0), (4.0, -123.0, 15.5), 38),
    "stern_side_port": ((-90.0, -125.0, 18.0), (0.0, -122.0, 15.0), 50),
    "w_essm_aft": ((9.0, -142.0, 27.0), (0.0, -125.8, 18.8), 45),
    "w_ram_aft": ((-32.0, -142.0, 25.0), (-14.5, -126.0, 18.0), 45),
    "w_ciws_aft": ((30.0, -143.0, 21.0), (11.8, -127.2, 16.0), 45),
    "w_fwd_roof": ((-6.0, 58.0, 33.0), (12.5, 33.0, 25.5), 35),
    "wh_doors": ((-26.0, 46.0, 26.0), (10.0, 27.0, 22.0), 30),
    "half_decks": ((-6.0, 32.0, 35.0), (13.4, 10.0, 28.0), 35),
    "fwd_ref9": ((-95.0, 120.0, 75.0), (13.0, 12.0, 26.0), 42),
    "fwd_ref7": ((14.0, 150.0, 120.0), (13.0, 15.0, 24.0), 50),
    "w_ciws_fwd": ((-22.0, 26.0, 46.0), (10.6, 5.2, 35.0), 45),
}
# mounts at their stowed heading (StowYaw in ships/mounts/lha/*.tres), as the game shows them
import glob, re
for f in glob.glob(os.path.join(os.path.dirname(os.path.abspath(__file__)), "../../../ships/mounts/lha/*.tres")):
    t = open(f).read()
    mn = re.search(r'MountName = "([^"]+)"', t); sy = re.search(r"StowYaw = ([-0-9.]+)", t)
    o = bpy.data.objects.get(mn.group(1) + "_Train") if mn else None
    if o and sy:
        o.rotation_euler.z = -math.radians(float(sy.group(1)))
# POSE="Gun100_Elev=45,CIWS_Elev=30" sets elevations (degrees, local X) before rendering
for kv in filter(None, os.environ.get("POSE", "").split(",")):
    k, v = kv.split("="); bpy.data.objects[k].rotation_euler.x = math.radians(float(v))
# ROLL=1 rolls every roller door (X_Roll) up, as the rig does (shrinks local up toward the top edge)
if os.environ.get("ROLL") == "1":
    for o in bpy.data.objects:
        if o.name.endswith("_Roll"):
            o.scale.z = 0.04
for name, (p, t, lens) in SHOTS.items():
    if ONLY and name not in ONLY:
        continue
    cam.data.lens = lens
    cam.location = p
    cam.rotation_euler = (Vector(t) - Vector(p)).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = os.path.join(OUT, name + ".png")
    bpy.ops.render.render(write_still=True)
print("REFS DONE", OUT)
