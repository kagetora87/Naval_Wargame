# Same-angle check renders of the jet ski (Cycles CPU, small). python3 ../bpy_cli.py -b out/jetski.blend --python render_check.py -- <prefix>
import bpy, math, sys, os
from mathutils import Vector
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
pre = args[0] if args else os.path.join(os.path.dirname(os.path.abspath(__file__)), "out", "chk")
sc = bpy.context.scene
sc.render.engine = 'CYCLES'; sc.cycles.samples = 24; sc.cycles.use_denoising = False
sc.render.resolution_x, sc.render.resolution_y = 900, 560
w = sc.world or bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.65, 0.8, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 0.8
sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN')); sc.collection.objects.link(sun)
sun.data.energy = 4; sun.rotation_euler = (math.radians(40), math.radians(15), math.radians(-35))
bpy.ops.mesh.primitive_plane_add(size=30, location=(0, 0, 0))
sea = bpy.context.active_object; m = bpy.data.materials.new("sea"); m.use_nodes = True
b = m.node_tree.nodes["Principled BSDF"]; b.inputs["Base Color"].default_value = (0.02, 0.06, 0.08, 1); b.inputs["Roughness"].default_value = 0.15
b.inputs["Alpha"].default_value = 0.75
sea.data.materials.append(m)
# 1.75 m scale post next to it
bpy.ops.mesh.primitive_cylinder_add(radius=0.03, depth=1.75, location=(1.2, 0, 0.875))
far = bpy.data.objects.get("JetSki_Far")
if far: far.hide_render = True
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.lens = 50
for tag, pos in (("side", (7.5, 0.0, 0.6)), ("bowq", (4.5, 5.0, 2.2)), ("sternq", (-4.0, -5.0, 2.0)), ("top", (0.01, 0.0, 9.0)),
                 ("low_bow", (2.0, 4.5, 0.3)), ("rider", (-1.2, -3.0, 2.4))):
    cam.location = Vector(pos)
    d = Vector((0, 0, 0.35)) - cam.location
    cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = f"{pre}_{tag}.png"
    bpy.ops.render.render(write_still=True)
print("RENDERED")
