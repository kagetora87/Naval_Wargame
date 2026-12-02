# Same-angle check renders against ref1..ref5. blender -b lcs2.blend --python render_refs.py -- <prefix> [engine]
import bpy, sys, math
from mathutils import Vector
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
prefix = args[0] if args else "C:/tmp/lcs2_"
engine = args[1] if len(args) > 1 else "WORKBENCH"
sc = bpy.context.scene
if engine == "WORKBENCH":
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.light = 'STUDIO'
    sc.display.shading.color_type = 'MATERIAL'
    sc.display.shading.show_cavity = True
    sc.display.shading.cavity_type = 'BOTH'
else:
    for eng in ('BLENDER_EEVEE_NEXT', 'BLENDER_EEVEE'):
        try:
            sc.render.engine = eng; break
        except TypeError:
            pass
    if not any(o.type == 'LIGHT' for o in bpy.data.objects):
        sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", 'SUN'))
        sun.data.energy = 4.0
        sun.rotation_euler = (math.radians(50), 0, math.radians(-140))
        sc.collection.objects.link(sun)
    w = sc.world or bpy.data.worlds.new("W"); sc.world = w
    w.use_nodes = True
    bg = next(n for n in w.node_tree.nodes if n.type == 'BACKGROUND')
    bg.inputs[0].default_value = (0.45, 0.55, 0.7, 1); bg.inputs[1].default_value = 0.8
    sc.view_settings.view_transform = 'Standard' if 'Standard' in [i.identifier for i in bpy.types.ColorManagedViewSettings.bl_rna.properties['view_transform'].enum_items] else sc.view_settings.view_transform
sc.render.resolution_x, sc.render.resolution_y = 1100, 700
cam = bpy.data.objects.get("refcam") or bpy.data.objects.new("refcam", bpy.data.cameras.new("refcam"))
if cam.name not in sc.collection.objects:
    sc.collection.objects.link(cam)
sc.camera = cam
# name: (cam pos, target, lens)   Blender coords: bow toward +Y, port -X, up +Z
V = {
    "ref1": ((6, 100, 62), (0, 5, 9), 70),
    "ref2": ((-260, 40, 140), (0, 0, 6), 85),
    "ref3": ((-150, 165, 115), (0, 0, 6), 60),
    "ref4": ((0, 0, 320), (0, 0, 0), 50),
    "ref5": ((8, -175, 20), (0, 0, 9), 70),
}
only = args[2].split(",") if len(args) > 2 else list(V)
for k in only:
    p, t, lens = V[k]
    cam.location = Vector(p)
    d = Vector(t) - Vector(p)
    cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    if k == "ref4":
        cam.rotation_euler = (0, 0, math.pi)   # bow at the bottom of frame like the photo
    cam.data.lens = lens
    sc.render.filepath = f"{prefix}{k}.png"
    bpy.ops.render.render(write_still=True)
