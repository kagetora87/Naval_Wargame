"""Render check shots of Harpoon missile and Mk 141 launcher matching the reference angles."""
import math
import os
import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
ASSETS = os.path.join(ROOT, "assets/weapons/harpoon")
OUT = os.path.join(ROOT, "captures/harpoon_blender")
os.makedirs(OUT, exist_ok=True)


def setup_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.device = "CPU"
    sc.cycles.samples = 24
    sc.render.resolution_x = 960
    sc.render.resolution_y = 640
    sc.render.image_settings.file_format = "PNG"

    # Bright overcast sky (like the reference photos)
    world = bpy.data.worlds.new("Sky")
    sc.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (0.36, 0.44, 0.54, 1.0)
    bg.inputs["Strength"].default_value = 1.1

    sun = bpy.data.lights.new("Sun", type="SUN")
    sun.energy = 3.2
    so = bpy.data.objects.new("Sun", sun)
    so.rotation_euler = (math.radians(48), math.radians(15), math.radians(-35))
    sc.collection.objects.link(so)

    cam_d = bpy.data.cameras.new("Cam")
    cam_d.lens = 55
    cam = bpy.data.objects.new("Cam", cam_d)
    sc.collection.objects.link(cam)
    sc.camera = cam
    return sc, cam


def aim(cam, pos, target):
    cam.location = pos
    d = Vector(target) - Vector(pos)
    cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()


if __name__ == "__main__":
    # 1. Harpoon missile check (3/4 flight view matching harpmd.jpg)
    sc, cam = setup_scene()
    bpy.ops.import_scene.gltf(filepath=os.path.join(ASSETS, "harpoon.gltf"))
    for o in bpy.data.objects:
        if o.name.endswith("Far"):
            o.hide_render = True
    aim(cam, (3.6, -2.4, 1.4), (0.0, 1.6, 0.0))
    sc.render.filepath = os.path.join(OUT, "harpoon_missile_check.png")
    bpy.ops.render.render(write_still=True)

    # 2. Mk 141 launcher check (two opposing banks, matching launcher_harpoon.jpg!)
    sc, cam = setup_scene()
    bpy.ops.import_scene.gltf(filepath=os.path.join(ASSETS, "mk141_launcher.gltf"))
    aim(cam, (4.8, -4.2, 2.2), (0.0, 0.1, 1.6))
    sc.render.filepath = os.path.join(OUT, "mk141_launcher_check.png")
    bpy.ops.render.render(write_still=True)
    print("RENDERS DONE ->", OUT)
