# Same-angle check renders against Takeru's reference photos (Cycles CPU, quick).
#   blender -b ddg51.blend --python render_refs.py -- <outdir> [shots] [samples]
import bpy, sys, os, math
from mathutils import Vector
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = args[0] if args else "/tmp/ddg_refs"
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
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam); sc.camera = cam
SHOTS = {
    # ref1: DDG-80 starboard bow quarter, slightly elevated
    "ref1_side": ((175.0, 120.0, 45.0), (0.0, 2.0, 10.0), 50),
    # ref2: DDG-89 port stern quarter, low
    "ref2_stern": ((-40.0, -165.0, 8.0), (-2.0, -40.0, 18.0), 45),
    # ref3: from the starboard bridge wing looking forward and down at the gun and forward VLS
    "ref3_foredeck": ((8.6, 27.5, 19.0), (-1.0, 52.0, 8.0), 24),
    "profile": ((260.0, 0.0, 8.0), (0.0, 0.0, 12.0), 50),
    "top": ((0.0, 0.0, 420.0), (0.0, 0.0, 0.0), 50),
    "rts300": ((160.0, -120.0, 260.0), (0.0, 0.0, 5.0), 50),
    # Takeru's DDG-81 model renders: high starboard overhead (ref9) and starboard stern quarter (ref6)
    "spy_close": ((30.0, 50.0, 20.0), (0.0, 27.0, 14.5), 50),
    "ref9_over": ((150.0, -10.0, 150.0), (0.0, -8.0, 6.0), 40),
    "ref6_sq": ((95.0, -150.0, 70.0), (0.0, -15.0, 10.0), 45),
}
for name, (p, t, lens) in SHOTS.items():
    if ONLY and name not in ONLY:
        continue
    cam.data.lens = lens
    cam.location = p
    cam.rotation_euler = (Vector(t) - Vector(p)).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = os.path.join(OUT, name + ".png")
    bpy.ops.render.render(write_still=True)
print("REFS DONE", OUT)
