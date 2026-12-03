"""Check renders of the light missile (Cycles, CPU). Usage: python3 tools/blender/light_missile/render_check.py out_prefix"""
import sys, math
import bpy
from mathutils import Vector
pre = sys.argv[1]
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.render.engine = "CYCLES"; sc.cycles.samples = 32; sc.cycles.device = "CPU"
sc.render.resolution_x, sc.render.resolution_y = 1280, 640
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (0.5, 0.62, 0.8, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 0.8
s = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN")); sc.collection.objects.link(s)
s.data.energy = 4; s.rotation_euler = (math.radians(40), 0, math.radians(30))
bpy.ops.import_scene.gltf(filepath="assets/weapons/light_missile/light_missile.gltf")
def cam(loc, target, lens=50):
    c = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(c)
    c.location = loc; d = Vector(target) - Vector(loc); c.rotation_euler = d.to_track_quat("-Z", "Y").to_euler(); c.data.lens = lens
    sc.camera = c
def only(n):
    for o in bpy.data.objects:
        if o.type == "MESH": o.hide_render = o.name != n
def shot(name):
    sc.render.filepath = f"{pre}_{name}.png"; bpy.ops.render.render(write_still=True)
only("LM_Body")
cam((1.6, 0.9, 0.5), (0, 0.9, 0), 50); shot("side")
cam((0.9, 2.6, 0.5), (0, 1.1, 0), 50); shot("nose_q")
cam((0.6, -0.9, 0.35), (0, 0.2, 0), 50); shot("tail_q")
only("LM_Mid"); cam((1.6, 0.9, 0.5), (0, 0.9, 0), 50); shot("mid")
only("LM_Far"); shot("far")
