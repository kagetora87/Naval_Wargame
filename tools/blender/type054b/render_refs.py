# Same-angle check renders against Takeru's reference photos (Cycles CPU, quick).
#   blender -b ddg51.blend --python render_refs.py -- <outdir> [shots] [samples]
import bpy, sys, os, math
from mathutils import Vector
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = args[0] if args else "/tmp/jk_refs"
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
       "M_FlightDeck": (0.055, 0.065, 0.085), "M_Glass": (0.012, 0.03, 0.035), "M_Interior": (0.1, 0.11, 0.12),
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
    # ref1: 545 at sea, starboard bow quarter, elevated (drone)
    "ref1_bow": ((105.0, 118.0, 42.0), (-4.0, 2.0, 7.0), 33),
    # ref2: port stern quarter, elevated
    "ref2_stern": ((-75.0, -150.0, 45.0), (0.0, -35.0, 8.0), 40),
    # ref3: model render, port bow, low
    "ref3_portbow": ((-120.0, 110.0, 4.0), (0.0, 5.0, 6.0), 40),
    # ref4: model render, high starboard bow overhead
    "ref4_over": ((95.0, 140.0, 120.0), (0.0, 0.0, 4.0), 40),
    "fore_close": ((22.0, 62.0, 22.0), (0.0, 33.0, 9.0), 30),
    "aft_close": ((-22.0, -70.0, 20.0), (0.0, -38.0, 10.0), 30),
    "mid_close": ((28.0, 6.0, 30.0), (0.0, -12.0, 12.0), 30),
    "profile": ((260.0, 0.0, 8.0), (0.0, 0.0, 10.0), 50),
    "top": ((0.0, 0.0, 420.0), (0.0, 0.0, 0.0), 50),
    "gun_q": ((7.5, 56.5, 11.0), (0.0, 50.0, 8.6), 35),       # 100 mm gun close-ups (cradle in its slot)
    "gun_side": ((14.0, 50.4, 9.0), (0.0, 50.4, 9.0), 40),
    "gun_front": ((1.6, 60.0, 10.5), (0.0, 50.0, 8.6), 40),
}
# POSE="Gun100_Elev=45,CIWS_Elev=30" sets elevations (degrees, local X) before rendering
for kv in filter(None, os.environ.get("POSE", "").split(",")):
    k, v = kv.split("="); bpy.data.objects[k].rotation_euler.x = math.radians(float(v))
for name, (p, t, lens) in SHOTS.items():
    if ONLY and name not in ONLY:
        continue
    cam.data.lens = lens
    cam.location = p
    cam.rotation_euler = (Vector(t) - Vector(p)).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = os.path.join(OUT, name + ".png")
    bpy.ops.render.render(write_still=True)
print("REFS DONE", OUT)
