"""Render 3 reference-angle check shots of the Boeing P-8A Poseidon."""
import math
import os
import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
ASSETS = os.path.join(ROOT, "assets/aircraft/p8")
OUT = os.path.join(ROOT, "captures/p8_blender")
os.makedirs(OUT, exist_ok=True)


def setup_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.device = "CPU"
    sc.cycles.samples = 28
    sc.render.resolution_x = 1080
    sc.render.resolution_y = 680
    sc.render.image_settings.file_format = "PNG"

    world = bpy.data.worlds.new("Sky")
    sc.world = world
    bg = world.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (0.38, 0.49, 0.64, 1.0)
    bg.inputs["Strength"].default_value = 1.15

    sun = bpy.data.lights.new("Sun", type="SUN")
    sun.energy = 3.5
    so = bpy.data.objects.new("Sun", sun)
    so.rotation_euler = (math.radians(42), math.radians(12), math.radians(-30))
    sc.collection.objects.link(so)

    fill = bpy.data.lights.new("Fill", type="SUN")
    fill.energy = 1.0
    fo = bpy.data.objects.new("Fill", fill)
    fo.rotation_euler = (math.radians(135), math.radians(-20), math.radians(150))
    sc.collection.objects.link(fo)

    cam_d = bpy.data.cameras.new("Cam")
    cam_d.lens = 50
    cam = bpy.data.objects.new("Cam", cam_d)
    sc.collection.objects.link(cam)
    sc.camera = cam
    return sc, cam


def aim(cam, pos, target):
    cam.location = pos
    d = Vector(target) - Vector(pos)
    cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()


if __name__ == "__main__":
    sc, cam = setup_scene()
    bpy.ops.import_scene.gltf(filepath=os.path.join(ASSETS, "p8.gltf"))

    # Mount the REAL in-game Harpoon asset (assets/weapons/harpoon/harpoon.gltf, booster hidden) onto Pylon_1..4!
    harpoon_gltf = os.path.join(ROOT, "assets/weapons/harpoon/harpoon.gltf")
    pylons = [o for o in bpy.data.objects if o.name.startswith("Pylon_")]
    for py in pylons:
        before = set(bpy.data.objects)
        bpy.ops.import_scene.gltf(filepath=harpoon_gltf)
        added = [o for o in bpy.data.objects if o not in before]
        roots = [o for o in added if o.parent is None]
        for r in roots:
            r.parent = py
            r.location = (0.0, 0.0, 0.0)
            r.rotation_euler = (0.0, 0.0, 0.0)
        for o in added:
            if "Booster" in o.name or o.name.endswith("Far"):
                o.hide_render = True

    for o in bpy.data.objects:
        if o.name.endswith("Far"):
            o.hide_render = True

    # 1. Forward port-quarter low angle (matching P-8 Plain.png, full nose + tail framed)
    aim(cam, (-42.0, 32.0, -7.0), (0.0, 0.0, 0.8))
    sc.render.filepath = os.path.join(OUT, "p8_quarter_low.png")
    bpy.ops.render.render(write_still=True)

    # 2. Banking underside view showing raked wingtips, engines & 4 underwing Harpoons (matching P-8 with Harpoon.png)
    aim(cam, (-20.0, 5.0, -40.0), (0.0, -0.5, -0.5))
    sc.render.filepath = os.path.join(OUT, "p8_belly_harpoons.png")
    bpy.ops.render.render(write_still=True)

    # 3. Elevated top-3/4 RTS view
    aim(cam, (35.0, 30.0, 26.0), (0.0, -1.0, 0.5))
    sc.render.filepath = os.path.join(OUT, "p8_top_quarter.png")
    bpy.ops.render.render(write_still=True)
    print("P-8 RENDERS DONE ->", OUT)
