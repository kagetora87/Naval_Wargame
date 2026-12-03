"""Check render of the chaff cartridge (Cycles, CPU). Usage: python3 tools/blender/chaff/render_check.py out.png"""
import sys, math
import bpy
from mathutils import Vector
out = sys.argv[1]
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.render.engine = "CYCLES"; sc.cycles.samples = 32; sc.cycles.device = "CPU"
sc.render.resolution_x, sc.render.resolution_y = 1280, 480
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (0.5, 0.62, 0.8, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 0.8
s = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN")); sc.collection.objects.link(s)
s.data.energy = 4; s.rotation_euler = (math.radians(40), 0, math.radians(30))
bpy.ops.import_scene.gltf(filepath="assets/weapons/chaff/chaff_round.gltf")
c = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(c)
c.location = (0.9, 0.45, 0.9); d = Vector((0, 0.6, 0)) - c.location; c.rotation_euler = d.to_track_quat("-Z", "Y").to_euler(); c.data.lens = 50
sc.camera = c
sc.render.filepath = out; bpy.ops.render.render(write_still=True)
