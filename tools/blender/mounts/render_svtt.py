# Full training sweep plus four Cycles verification renders for the Mark 32 SVTT.
# blender -b out/stage/svtt/svtt_final.blend --python render_svtt.py
import math
import os

import bpy
import bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree

OUT = r"D:\Naval Wargame\captures\mounts\svtt"
os.makedirs(OUT, exist_ok=True)
root = bpy.data.objects["MOUNT"]
train = bpy.data.objects["MOUNT_Train"]


def descendants(node):
    result = []
    for child in node.children:
        if child.type == 'MESH' and not child.name.endswith("_Far"):
            result.append(child)
        result.extend(descendants(child))
    return result


moving = descendants(train)
moving_set = set(moving)
fixed = [obj for obj in descendants(root) if obj not in moving_set]


def world_bvh(obj):
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.transform(obj.matrix_world)
    tree = BVHTree.FromBMesh(bm)
    bm.free()
    return tree


def contacts():
    bpy.context.view_layer.update()
    fixed_trees = [(obj, world_bvh(obj)) for obj in fixed]
    hits = set()
    for obj in moving:
        tree = world_bvh(obj)
        for other, other_tree in fixed_trees:
            if tree.overlap(other_tree):
                hits.add(f"{obj.name} x {other.name}")
    return hits


train.rotation_euler = (0, 0, 0)
seated = contacts()
problems = {}
for angle in range(0, 360, 15):
    train.rotation_euler = (0, 0, -math.radians(angle))
    for hit in contacts() - seated:
        problems.setdefault(hit, []).append(angle)
train.rotation_euler = (0, 0, 0)
bpy.context.view_layer.update()
reach = max(math.hypot((obj.matrix_world @ v.co).x, (obj.matrix_world @ v.co).y)
            for obj in moving for v in obj.data.vertices)
lowest = min((obj.matrix_world @ v.co).z for obj in moving for v in obj.data.vertices)
print(f"SVTT SWING RADIUS {reach:.3f} m; moving-group lowest Z {lowest:.3f} m")
for hit, angles in problems.items():
    print("SVTT SWEEP HIT", hit, angles)
if problems:
    raise RuntimeError("SVTT training sweep produced new contacts")
print("SVTT SWEEP OK: full revolution, no new fixed-base contacts")

lod0 = [obj for obj in descendants(root) if not obj.name.endswith("_Far")]
far = [obj for obj in root.children_recursive if obj.type == 'MESH' and obj.name.endswith("_Far")]
def tris(objects):
    return sum(sum(max(1, len(poly.vertices) - 2) for poly in obj.data.polygons) for obj in objects)
points = [obj.matrix_world @ Vector(corner) for obj in lod0 for corner in obj.bound_box]
mins = [min(point[i] for point in points) for i in range(3)]
maxs = [max(point[i] for point in points) for i in range(3)]
print(f"SVTT LOD0 triangles: {tris(lod0)}; far triangles: {tris(far)}")
print(f"SVTT dimensions: {tuple(round(maxs[i] - mins[i], 3) for i in range(3))}")
for index in range(1, 4):
    assert bpy.data.objects.get(f"MOUNT_Muzzle_{index}") is not None
assert train == bpy.data.objects["MOUNT_Train"]
assert bpy.data.objects.get("MOUNT_Base") is not None

for obj in far:
    obj.hide_render = True
    obj.hide_viewport = True

scene = bpy.context.scene
scene.render.engine = 'CYCLES'
scene.cycles.samples = 48
scene.cycles.use_denoising = True
try:
    prefs = bpy.context.preferences.addons['cycles'].preferences
    for device_type in ('OPTIX', 'CUDA', 'HIP'):
        prefs.compute_device_type = device_type
        prefs.get_devices()
        if any(device.type == device_type for device in prefs.devices):
            for device in prefs.devices:
                device.use = device.type == device_type
            scene.cycles.device = 'GPU'
            break
except Exception as exc:
    print("SVTT GPU fallback", exc)

scene.render.resolution_x = 1440
scene.render.resolution_y = 1080
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = 'PNG'
scene.view_settings.view_transform = 'AgX'
scene.view_settings.look = 'AgX - Medium High Contrast'
scene.view_settings.exposure = -0.45
scene.world = bpy.data.worlds.new("SVTT_StudioWorld")
scene.world.use_nodes = True
background = scene.world.node_tree.nodes.get("Background")
background.inputs["Color"].default_value = (0.20, 0.24, 0.30, 1.0)
background.inputs["Strength"].default_value = 0.55

floor_mat = bpy.data.materials.new("SVTT_StudioDeck")
floor_mat.use_nodes = True
floor_bsdf = floor_mat.node_tree.nodes.get("Principled BSDF")
floor_bsdf.inputs["Base Color"].default_value = (0.065, 0.080, 0.095, 1.0)
floor_bsdf.inputs["Roughness"].default_value = 0.80
bm = bmesh.new()
bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=200.0)
mesh = bpy.data.meshes.new("SVTT_StudioDeck")
bm.to_mesh(mesh)
bm.free()
floor = bpy.data.objects.new("SVTT_StudioDeck", mesh)
scene.collection.objects.link(floor)
floor.location.z = -0.012
floor.data.materials.append(floor_mat)


def area(name, loc, target, energy, size, color):
    data = bpy.data.lights.new(name, 'AREA')
    data.energy = energy
    data.shape = 'DISK'
    data.size = size
    data.color = color
    obj = bpy.data.objects.new(name, data)
    scene.collection.objects.link(obj)
    obj.location = Vector(loc)
    obj.rotation_euler = (Vector(target) - obj.location).to_track_quat('-Z', 'Y').to_euler()


area("Key", (2.0, 3.5, 5.0), (0, 0, 0.9), 1000, 3.5, (1.0, 0.95, 0.88))
area("Fill", (-3.5, 1.0, 3.0), (0, 0, 0.9), 600, 3.0, (0.82, 0.90, 1.0))
area("Rim", (0.5, -4.0, 4.0), (0, 0, 1.0), 900, 3.0, (0.92, 0.96, 1.0))
area("LowFill", (0, 3.0, 1.2), (0, 0.5, 1.0), 75, 2.0, (0.88, 0.93, 1.0))
camera_data = bpy.data.cameras.new("SVTT_PreviewCam")
camera = bpy.data.objects.new("SVTT_PreviewCam", camera_data)
scene.collection.objects.link(camera)
scene.camera = camera


def shoot(name, eye, target=(0, 0, 0.95), ortho_scale=None, lens=55):
    camera.location = Vector(eye)
    camera.rotation_euler = (Vector(target) - camera.location).to_track_quat('-Z', 'Y').to_euler()
    if ortho_scale is None:
        camera_data.type = 'PERSP'
        camera_data.lens = lens
    else:
        camera_data.type = 'ORTHO'
        camera_data.ortho_scale = ortho_scale
    scene.render.filepath = os.path.join(OUT, name)
    bpy.ops.render.render(write_still=True)


shoot("svtt_1_front34.png", (4.2, 5.4, 3.0))
shoot("svtt_2_rear34.png", (-4.2, -5.4, 3.0))
train.rotation_euler = (0, 0, -math.radians(45))
bpy.context.view_layer.update()
shoot("svtt_3_ortho_side_train45.png", (6, 0, 1.05), target=(0, 0, 0.95), ortho_scale=4.9)
train.rotation_euler = (0, 0, 0)
bpy.context.view_layer.update()
shoot("svtt_4_ortho_front.png", (0, 6, 0.96), target=(0, 0, 0.94), ortho_scale=3.4)
print("SVTT RENDER COMPLETE", OUT)
