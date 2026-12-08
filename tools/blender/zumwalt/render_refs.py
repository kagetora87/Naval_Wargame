# Same-angle check renders against Takeru's reference photos (Cycles CPU, quick).
#   blender -b ddg51.blend --python render_refs.py -- <outdir> [shots] [samples]
import bpy, sys, os, math
from mathutils import Vector
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = args[0] if args else "/tmp/rh_refs"
ONLY = args[1].split(",") if len(args) > 1 and args[1] != "all" else None
SAMPLES = int(args[2]) if len(args) > 2 else 12
os.makedirs(OUT, exist_ok=True)
sc = bpy.context.scene
sc.render.engine = "CYCLES"; sc.cycles.device = "CPU"; sc.cycles.samples = SAMPLES
sc.render.resolution_x, sc.render.resolution_y = 1400, 900
w = sc.world or bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
bg = w.node_tree.nodes["Background"]; bg.inputs[0].default_value = (0.9, 0.9, 0.9, 1); bg.inputs[1].default_value = 0.9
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
bpy.data.objects["Sea"].hide_render = os.environ.get("SEA") != "1"   # Takeru's refs show the model out of the water
for o in bpy.data.objects:
    if o.name.endswith("_Far"):
        o.hide_render = True
G_ = (0.11, 0.11, 0.12)
GREY = (0.5, 0.51, 0.56)
COL = {"M_Antifoul": (0.3, 0.005, 0.004), "M_Hull": GREY, "M_Super": GREY, "M_Composite": GREY, "M_Soffit": (0.4, 0.4, 0.42),
       "M_Foredeck": G_, "M_FlightDeck": G_, "M_DeckTop": (0.42, 0.42, 0.45), "M_Glass": (0.0, 0.09, 0.045), "M_Interior": (0.1, 0.11, 0.12),
       "M_Black": (0.01, 0.01, 0.012), "M_Metal": (0.1, 0.1, 0.1), "M_Bronze": (0.3, 0.18, 0.05), "M_Radome": (0.85, 0.85, 0.85),
       "M_Red": (0.6, 0.02, 0.02), "M_Portal": (0.005, 0.005, 0.006), "M_FitDark": (0.13, 0.15, 0.16), "M_Pvls": (0.04, 0.045, 0.05),
       "M_Fit": GREY, "M_White": (0.85, 0.85, 0.85), "M_Rubber": (0.02, 0.02, 0.02), "M_Shutter": (0.42, 0.43, 0.45),
       "M_HangarWall": (0.4, 0.4, 0.4), "M_Transom": GREY, "M_GlassBlue": (0.13, 0.2, 0.34), "M_Array": (0.53, 0.54, 0.59)}
for m in bpy.data.materials:
    if m.name == "SeaM" or not m.use_nodes or any(n.type == 'TEX_IMAGE' for n in m.node_tree.nodes):
        continue
    b = m.node_tree.nodes.get("Principled BSDF")
    if b:
        c = COL.get(m.name, (0.40, 0.43, 0.45))
        b.inputs["Base Color"].default_value = (*c, 1); b.inputs["Roughness"].default_value = 0.6
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam); sc.camera = cam
SHOTS = {
    "ref1_port_bow_high": ((-190.0, 175.0, 160.0), (0.0, 5.0, 5.0), 50),
    "ref2_port_stern_high": ((-120.0, -215.0, 120.0), (0.0, -25.0, 8.0), 50),
    "ref3_stbd_stern_top": ((150.0, -150.0, 260.0), (0.0, -5.0, 5.0), 50),
    "ref4_stbd_bow_low": ((170.0, 150.0, -5.0), (0.0, 10.0, 8.0), 45),
    "ref5_ahead_high": ((0.0, 150.0, 120.0), (0.0, 0.0, 18.0), 50),
    "ref9_astern_deck": ((0.0, -120.0, 20.0), (0.0, -40.0, 14.0), 40),
    "ref12_port_low": ((-110.0, 30.0, 3.0), (0.0, -15.0, 14.0), 35),
    "near_deckhouse": ((-60.0, 45.0, 40.0), (0.0, -8.0, 20.0), 35),
    "near_bridge": ((-22.0, 40.0, 17.0), (0.0, 8.0, 15.0), 35),
    "near_bridge2": ((-12.0, 22.0, 15.5), (-4.0, 10.0, 15.0), 35),
    "near_door": ((0.0, -75.0, 12.0), (0.0, -46.0, 10.5), 35),
    "near_roof": ((-20.0, -70.0, 35.0), (0.0, -41.5, 14.5), 35),
    "near_stern": ((-8.0, -120.0, 6.0), (0.0, -90.0, 3.4), 35),
}
ORTHO = {
    "ortho_port": ((-400.0, 0.0, 9.0), None, 196.0, (2000, 700), (0, 0, 1)),
    "ortho_top": ((0.0, 0.0, 400.0), None, 196.0, (2000, 400), (-1, 0, 0)),
}
# POSE="Hangar=1" opens roll/cover groups (handled below); POSE="X_Elev=45" sets elevations
for name, (p, t, lens) in SHOTS.items():
    if ONLY and name not in ONLY:
        continue
    cam.data.type = 'PERSP'
    sc.render.resolution_x, sc.render.resolution_y = 1080, 1080
    cam.data.lens = lens
    cam.location = p
    cam.rotation_euler = (Vector(t) - Vector(p)).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = os.path.join(OUT, name + ".png")
    bpy.ops.render.render(write_still=True)
from mathutils import Matrix
for name, (p, _t, scale, res, up) in ORTHO.items():
    if ONLY and name not in ONLY:
        continue
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = scale
    sc.render.resolution_x, sc.render.resolution_y = res
    cam.location = p
    fwd = (Vector((0, p[1], p[2])) - Vector(p)) if name != "ortho_top" else Vector((0, 0, -1))
    fwd.normalize(); upv = Vector(up)
    right = fwd.cross(upv).normalized(); upv = right.cross(fwd).normalized()
    cam.matrix_world = Matrix((right, upv, -fwd)).transposed().to_4x4() @ Matrix.Identity(4)
    cam.location = p
    sc.render.filepath = os.path.join(OUT, name + ".png")
    bpy.ops.render.render(write_still=True)
print("REFS DONE", OUT)
