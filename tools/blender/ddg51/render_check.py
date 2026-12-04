"""Render 4 multi-angle check shots of the Flight II Arleigh Burke DDG-51 (with real Mk 141 Harpoon quads mounted)."""
import math
import os
import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
ASSETS = os.path.join(ROOT, "assets/ships/ddg51")
OUT = os.path.join(ROOT, "captures/ddg51_blender")
os.makedirs(OUT, exist_ok=True)


def setup_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.device = "CPU"
    sc.cycles.samples = 24
    sc.render.resolution_x = 1200
    sc.render.resolution_y = 700
    sc.render.image_settings.file_format = "PNG"

    world = bpy.data.worlds.new("Sky")
    sc.world = world
    bg = world.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (0.42, 0.52, 0.66, 1.0)
    bg.inputs["Strength"].default_value = 1.25

    sun = bpy.data.lights.new("Sun", type="SUN")
    sun.energy = 3.8
    so = bpy.data.objects.new("Sun", sun)
    so.rotation_euler = (math.radians(38), math.radians(15), math.radians(-35))
    sc.collection.objects.link(so)

    fill = bpy.data.lights.new("Fill", type="SUN")
    fill.energy = 1.1
    fo = bpy.data.objects.new("Fill", fill)
    fo.rotation_euler = (math.radians(130), math.radians(-20), math.radians(145))
    sc.collection.objects.link(fo)

    # Dark ocean water plane at z = 0 for realistic waterline framing
    bpy.ops.mesh.primitive_plane_add(size=1200, location=(0, 0, 0.0))
    water = bpy.context.active_object
    wm = bpy.data.materials.new("Sea")
    bsdf = wm.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = (0.04, 0.09, 0.14, 1.0)
    bsdf.inputs["Roughness"].default_value = 0.25
    water.data.materials.append(wm)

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
    bpy.ops.import_scene.gltf(filepath=os.path.join(ASSETS, "ddg51.gltf"))

    # Mount the REAL in-game Mk 141 Quad Harpoon launchers onto Mk141_P and Mk141_S!
    mk141_gltf = os.path.join(ROOT, "assets/weapons/harpoon/mk141_launcher.gltf")
    for py in [o for o in bpy.data.objects if o.name in ("Mk141_P", "Mk141_S")]:
        before = set(bpy.data.objects)
        bpy.ops.import_scene.gltf(filepath=mk141_gltf)
        added = [o for o in bpy.data.objects if o not in before]
        for r in [o for o in added if o.parent is None]:
            r.parent = py
            r.location = (0, 0, 0)
            r.rotation_euler = (0, 0, 0)

    for o in bpy.data.objects:
        if o.name.endswith("_Far"):
            o.hide_render = True

    # 1. Bow starboard quarter aerial (full 153.9 m ship framed from bow stem to stern!)
    aim(cam, (116.0, 138.0, 48.0), (0.0, 2.0, 10.0))
    sc.render.filepath = os.path.join(OUT, "ddg51_bow_quarter.png")
    bpy.ops.render.render(write_still=True)

    # 2. Stern port quarter (Flight II fantail: helo deck, Mk 141 Harpoons, 64-cell VLS, aft CIWS & SPG-62s!)
    aim(cam, (-92.0, -118.0, 42.0), (0.0, -32.0, 9.0))
    sc.render.filepath = os.path.join(OUT, "ddg51_stern_quarter.png")
    bpy.ops.render.render(write_still=True)

    # 3. Broadside starboard profile (full LOA framed: bow flare, sheer line, raked mast, twin funnels, flight deck)
    aim(cam, (205.0, 0.0, 24.0), (0.0, 0.0, 12.0))
    sc.render.filepath = os.path.join(OUT, "ddg51_broadside.png")
    bpy.ops.render.render(write_still=True)

    # 4. Close-up of Aegis bridge, SPY-1D octagonal arrays, bridge windows, Mk 45 5-inch gun, fwd VLS & CIWS
    aim(cam, (48.0, 66.0, 24.0), (0.0, 32.0, 13.5))
    sc.render.filepath = os.path.join(OUT, "ddg51_bridge_closeup.png")
    bpy.ops.render.render(write_still=True)

    print("DDG-51 RENDERS DONE ->", OUT)
