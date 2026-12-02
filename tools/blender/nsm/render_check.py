"""Check renders of the NSM model and debris (Cycles, CPU). Usage: python3 render_check.py out_prefix"""
import sys, math
import bpy
from mathutils import Vector
pre = sys.argv[1]
def setup():
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"; sc.cycles.samples = 24; sc.cycles.device = "CPU"
    sc.render.resolution_x, sc.render.resolution_y = 960, 540
    w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = (0.5, 0.62, 0.8, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 0.6
    s = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN")); sc.collection.objects.link(s)
    s.data.energy = 4; s.rotation_euler = (math.radians(40), 0, math.radians(30))
def cam(loc, target, lens=50):
    c = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); bpy.context.scene.collection.objects.link(c)
    c.location = loc; d = Vector(target) - Vector(loc); c.rotation_euler = d.to_track_quat("-Z", "Y").to_euler(); c.data.lens = lens
    bpy.context.scene.camera = c
def shot(name):
    bpy.context.scene.render.filepath = f"{pre}_{name}.png"; bpy.ops.render.render(write_still=True)
bpy.ops.wm.read_factory_settings(use_empty=True); setup()
bpy.ops.import_scene.gltf(filepath="assets/weapons/nsm/nsm.gltf")
for o in bpy.data.objects:
    if o.name.endswith("Far"): o.hide_render = True
cam((3.2, 3.6, 1.4), (0, 1.2, 0), 35); shot("nsm_q")
cam((1.8, 0.8, -1.6), (0, 1.3, 0), 35); shot("nsm_below")
bpy.ops.wm.read_factory_settings(use_empty=True); setup()
bpy.ops.import_scene.gltf(filepath="assets/effects/debris/debris.gltf")
cam((6, -9, 7), (6, 0, 0), 35); shot("debris")
