"""Check render of the MG mount (Cycles CPU). Run: python3 tools/blender/mg/render_check.py <out_dir>"""
import bpy, math, os, sys
from mathutils import Vector
HERE = os.path.dirname(os.path.abspath(__file__)); out = sys.argv[-1]
bpy.ops.wm.open_mainfile(filepath=os.path.join(HERE, "mg.blend"))
sc = bpy.context.scene
bpy.ops.mesh.primitive_plane_add(size=20); pl = bpy.context.object; m = bpy.data.materials.new("deck"); m.use_nodes = True
m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.3, 0.31, 0.32, 1); pl.data.materials.append(m)
sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN")); sc.collection.objects.link(sun)
sun.rotation_euler = (math.radians(40), 0, math.radians(-30)); sun.data.energy = 4
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs["Color"].default_value = (0.55, 0.65, 0.8, 1)
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
sc.render.engine = "CYCLES"; sc.cycles.samples = 24; sc.render.resolution_x, sc.render.resolution_y = 1000, 700
sc.view_settings.view_transform = "AgX"
def shot(name, loc, target):
    cam.location = loc; d = Vector(target) - Vector(loc); cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
    sc.render.filepath = os.path.join(out, name); bpy.ops.render.render(write_still=True)
shot("mg_34front.png", (-2.2, 2.6, 1.9), (0, 0.5, 1.0))
shot("mg_rear.png", (1.4, -2.4, 1.8), (0, 0.3, 1.1))
