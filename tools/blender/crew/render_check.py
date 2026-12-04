"""Check renders of the crew figure (Cycles CPU): front, 3/4, back, top, at 4 face variants via UV shift copies.
Run: python3 tools/blender/crew/render_check.py <out_dir>"""
import bpy, math, os, sys
from mathutils import Vector
HERE = os.path.dirname(os.path.abspath(__file__))
out = sys.argv[-1]
bpy.ops.wm.open_mainfile(filepath=os.path.join(HERE, "crew.blend"))
sc = bpy.context.scene
rig = bpy.data.objects["Crew"]; body = bpy.data.objects["CrewBody"]
# lineup: copies with the face tile shifted (variants 0, 2, 5, 7)
for k, var in enumerate((2, 5, 7)):
    r2 = rig.copy(); r2.data = rig.data; sc.collection.objects.link(r2)
    b2 = body.copy(); b2.data = body.data.copy(); sc.collection.objects.link(b2); b2.parent = r2
    b2.modifiers["Armature"].object = r2
    r2.location = (0.7 * (k + 1), 0, 0)
    uv = b2.data.uv_layers[0].data
    for d in uv:
        if 1 - 448 / 512 <= d.uv[1] <= 1 - 384 / 512 and d.uv[0] < 64 / 512:
            d.uv[0] += var * 64 / 512
# light grey deck plane
bpy.ops.mesh.primitive_plane_add(size=20, location=(1, 0, 0))
pl = bpy.context.object; m = bpy.data.materials.new("deck"); m.use_nodes = True
m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.35, 0.36, 0.37, 1); pl.data.materials.append(m)
sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN")); sc.collection.objects.link(sun)
sun.rotation_euler = (math.radians(40), 0, math.radians(30)); sun.data.energy = 4
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs["Color"].default_value = (0.55, 0.65, 0.8, 1); w.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.8
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
sc.render.engine = "CYCLES"; sc.cycles.samples = 24; sc.cycles.device = "CPU"
sc.render.resolution_x, sc.render.resolution_y = 1200, 700
sc.view_settings.view_transform = "AgX"
def shot(name, loc, target, lens=50):
    cam.location = loc; cam.data.lens = lens
    d = Vector(target) - Vector(loc); cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
    sc.render.filepath = os.path.join(out, name); bpy.ops.render.render(write_still=True)
shot("crew_front.png", (1.05, -4.2, 1.2), (1.05, 0, 0.95))
shot("crew_34.png", (3.6, -2.6, 2.0), (1.05, 0, 0.9))
shot("crew_back_top.png", (1.05, 3.0, 3.5), (1.05, 0, 0.8))
