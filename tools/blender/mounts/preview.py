# Quick workbench previews of a module from several angles (look checks only; judgement is on in-game PC captures).
#   blender -b out/<kind>/<kind>.blend --python preview.py -- <outdir> [train_deg elev_deg]
import bpy, sys, os, math
from mathutils import Vector
args = sys.argv[sys.argv.index("--") + 1:]
OUT = args[0]; os.makedirs(OUT, exist_ok=True)
td = float(args[1]) if len(args) > 1 else 0.0; ed = float(args[2]) if len(args) > 2 else 0.0
tr = bpy.data.objects.get("MOUNT_Train"); el = bpy.data.objects.get("MOUNT_Elev")
if tr: tr.rotation_euler = (0, 0, -math.radians(td))
if el: el.rotation_euler = (math.radians(ed), 0, 0)
sc = bpy.context.scene
sc.render.engine = 'BLENDER_WORKBENCH'
sc.display.shading.light = 'STUDIO'; sc.display.shading.color_type = 'SINGLE'
sc.display.shading.single_color = (0.55, 0.57, 0.6)
sc.display.shading.show_cavity = True; sc.display.shading.cavity_type = 'BOTH'
sc.display.shading.show_shadows = True
sc.render.resolution_x = 900; sc.render.resolution_y = 900
for o in [o for o in bpy.data.objects if o.name.endswith("_Far")]:
    o.hide_render = True
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.lens = 50
H = float(bpy.data.objects["MOUNT"].get("preview_h", 1.2))
DIST = float(bpy.data.objects["MOUNT"].get("preview_d", 9.0))
for name, az, elv in (("fq", 35, 12), ("side", 90, 5), ("rq", 210, 20), ("top", 0, 80), ("front", 0, 3)):
    a = math.radians(az); b = math.radians(elv)
    p = Vector((DIST * math.sin(a) * math.cos(b), DIST * math.cos(a) * math.cos(b), H + DIST * math.sin(b)))
    cam.location = p
    d = Vector((0, 0, H)) - p
    cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = os.path.join(OUT, name + ".png")
    bpy.ops.render.render(write_still=True)
print("PREVIEWS", OUT)
