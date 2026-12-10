r"""
Build an unmarked standard navigation radar with a continuously rotating open-channel array.

Blender 5.2:
  blender -b --python tools/blender/radars/build_navradar.py -- --only navradar
"""

import argparse
import math
import os
import sys

import bpy
import bmesh
import numpy as np
from mathutils import Euler, Vector
from mathutils.bvhtree import BVHTree

OUT_DIR = r"D:\Naval Wargame\assets\radars\navradar"
RENDER_DIR = r"D:\Naval Wargame\captures\radars\navradar"
ASSET = "navradar"
ROTOR_Z = 0.68


def srgb_to_lin(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.unit_settings.system = 'METRIC'
    bpy.context.scene.unit_settings.scale_length = 1.0


def save_np_png(arr, filepath, is_srgb=True):
    h, w, c = arr.shape
    arr = np.clip(arr, 0.0, 1.0).astype(np.float32)
    rgba = np.ones((h, w, 4), dtype=np.float32)
    rgba[:, :, :c] = arr
    rgba = np.flipud(rgba)
    image = bpy.data.images.new(os.path.basename(filepath), width=w, height=h, alpha=(c == 4), float_buffer=False)
    image.colorspace_settings.name = 'sRGB' if is_srgb else 'Non-Color'
    image.pixels.foreach_set(rgba.ravel())
    image.filepath_raw = filepath
    image.file_format = 'PNG'
    image.save()
    return image


def value_noise(h, w, cell, seed):
    rng = np.random.default_rng(seed)
    gh, gw = max(2, h // cell + 2), max(2, w // cell + 2)
    grid = rng.random((gh, gw), dtype=np.float32)
    ys = np.linspace(0, gh - 2, h, endpoint=False)
    xs = np.linspace(0, gw - 2, w, endpoint=False)
    yi, xi = ys.astype(np.int32), xs.astype(np.int32)
    yf, xf = (ys - yi)[:, None], (xs - xi)[None, :]
    yf = yf * yf * (3 - 2 * yf)
    xf = xf * xf * (3 - 2 * xf)
    return ((grid[yi[:, None], xi[None, :]] * (1 - xf) + grid[yi[:, None], xi[None, :] + 1] * xf) * (1 - yf) +
            (grid[yi[:, None] + 1, xi[None, :]] * (1 - xf) + grid[yi[:, None] + 1, xi[None, :] + 1] * xf) * yf)


def height_to_normal(height, strength=0.8):
    gx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    gy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    normal = np.stack([-gx, gy, np.ones_like(height)], axis=-1)
    normal /= np.linalg.norm(normal, axis=-1)[:, :, None] + 1e-8
    return normal * 0.5 + 0.5


def generate_surface_maps(tex_dir, prefix, base_srgb, seed, composite=False):
    os.makedirs(tex_dir, exist_ok=True)
    size = 1024
    coarse = value_noise(size, size, 160, seed)
    medium = value_noise(size, size, 48, seed + 1)
    fine = value_noise(size, size, 9, seed + 2)
    albedo = np.ones((size, size, 3), dtype=np.float32) * np.array(base_srgb, dtype=np.float32)
    albedo += (coarse[:, :, None] - 0.5) * (0.015 if composite else 0.026)
    albedo += (medium[:, :, None] - 0.5) * 0.010 + (fine[:, :, None] - 0.5) * 0.004
    height = np.ones((size, size), dtype=np.float32) * 0.5 + (medium - 0.5) * 0.006 + (fine - 0.5) * 0.004
    roughness = np.ones((size, size), dtype=np.float32) * (0.56 if composite else 0.50)
    roughness += (coarse - 0.5) * 0.07
    metallic = np.zeros((size, size), dtype=np.float32) if composite else np.full((size, size), 0.08, dtype=np.float32)
    orm = np.stack([np.ones_like(roughness), np.clip(roughness, 0.2, 0.9), metallic], axis=-1)
    paths = [os.path.join(tex_dir, f"{prefix}_{suffix}.png") for suffix in ("albedo", "normal", "orm")]
    save_np_png(albedo, paths[0], True)
    save_np_png(height_to_normal(height), paths[1], False)
    save_np_png(orm, paths[2], False)
    return paths


def make_tex_mat(name, paths, normal_strength=0.4):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    mat.use_backface_culling = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    uv = nt.nodes.new("ShaderNodeUVMap")
    uv.uv_map = "UVMap"
    for kind, path in zip(("albedo", "normal", "orm"), paths):
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = bpy.data.images.load(path, check_existing=True)
        tex.image.colorspace_settings.name = 'sRGB' if kind == "albedo" else 'Non-Color'
        nt.links.new(uv.outputs["UV"], tex.inputs["Vector"])
        if kind == "albedo":
            nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
        elif kind == "normal":
            normal = nt.nodes.new("ShaderNodeNormalMap")
            normal.uv_map = "UVMap"
            normal.inputs["Strength"].default_value = normal_strength
            nt.links.new(tex.outputs["Color"], normal.inputs["Color"])
            nt.links.new(normal.outputs["Normal"], bsdf.inputs["Normal"])
        else:
            separate = nt.nodes.new("ShaderNodeSeparateColor")
            nt.links.new(tex.outputs["Color"], separate.inputs["Color"])
            nt.links.new(separate.outputs["Green"], bsdf.inputs["Roughness"])
            nt.links.new(separate.outputs["Blue"], bsdf.inputs["Metallic"])
    return mat


def make_solid_mat(name, srgb, metallic=0.0, roughness=0.5):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    mat.use_backface_culling = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*[srgb_to_lin(v) for v in srgb], 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    return mat


def make_empty(name, loc=(0, 0, 0), parent=None, size=0.15):
    obj = bpy.data.objects.new(name, None)
    obj.empty_display_type = 'PLAIN_AXES'
    obj.empty_display_size = size
    obj.location = Vector(loc)
    bpy.context.scene.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


def add_cylinder(bm, p0, p1, radius, segs=24, mat_idx=0, r1=None, cap_ends=True):
    p0, p1 = Vector(p0), Vector(p1)
    axis = p1 - p0
    if axis.length < 1e-7:
        return
    z_axis = axis.normalized()
    up = Vector((0, 0, 1)) if abs(z_axis.z) < 0.95 else Vector((1, 0, 0))
    x_axis = up.cross(z_axis).normalized()
    y_axis = z_axis.cross(x_axis).normalized()
    r1 = radius if r1 is None else r1
    rings = []
    for point, r in ((p0, radius), (p1, r1)):
        rings.append([bm.verts.new(point + r * (x_axis * math.cos(2 * math.pi * i / segs) +
                                               y_axis * math.sin(2 * math.pi * i / segs))) for i in range(segs)])
    for i in range(segs):
        j = (i + 1) % segs
        face = bm.faces.new((rings[0][i], rings[0][j], rings[1][j], rings[1][i]))
        face.material_index = mat_idx
        face.smooth = True
    if cap_ends:
        f0 = bm.faces.new(list(reversed(rings[0])))
        f1 = bm.faces.new(rings[1])
        f0.material_index = f1.material_index = mat_idx


def add_box(bm, center, size, bevel=0.004, mat_idx=0, rot_euler=None, segs=2):
    result = bmesh.ops.create_cube(bm, size=1.0)
    verts = result["verts"]
    rotation = Euler(rot_euler, 'XYZ').to_matrix() if rot_euler is not None else None
    center = Vector(center)
    for vert in verts:
        local = Vector((vert.co.x * size[0], vert.co.y * size[1], vert.co.z * size[2]))
        vert.co = (rotation @ local if rotation is not None else local) + center
    for face in {face for vert in verts for face in vert.link_faces}:
        face.material_index = mat_idx
        face.smooth = True
    if bevel > 0:
        edges = list({edge for vert in verts for edge in vert.link_edges})
        result = bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=segs, affect='EDGES', clamp_overlap=True)
        for face in result.get("faces", []):
            face.material_index = mat_idx
            face.smooth = True


def chamfered_rect(width, height, chamfer):
    hw, hh = width * 0.5, height * 0.5
    c = min(chamfer, hw * 0.8, hh * 0.8)
    if c <= 0:
        return [(-hw, -hh), (hw, -hh), (hw, hh), (-hw, hh)]
    return [(-hw + c, -hh), (hw - c, -hh), (hw, -hh + c), (hw, hh - c),
            (hw - c, hh), (-hw + c, hh), (-hw, hh - c), (-hw, -hh + c)]


def add_loft_z(bm, profiles, mat_idx=0):
    rings = []
    for z, width, depth, chamfer in profiles:
        rings.append([bm.verts.new(Vector((x, y, z))) for x, y in chamfered_rect(width, depth, chamfer)])
    count = len(rings[0])
    for i in range(len(rings) - 1):
        for k in range(count):
            j = (k + 1) % count
            face = bm.faces.new((rings[i][k], rings[i][j], rings[i + 1][j], rings[i + 1][k]))
            face.material_index = mat_idx
            face.smooth = True
    bm.faces.new(list(reversed(rings[0]))).material_index = mat_idx
    bm.faces.new(rings[-1]).material_index = mat_idx


def add_oriented_panel(bm, center, u_axis, v_axis, width, height, depth, chamfer, mat_idx=0):
    center = Vector(center)
    u_axis, v_axis = Vector(u_axis).normalized(), Vector(v_axis).normalized()
    normal = u_axis.cross(v_axis).normalized()
    rings = []
    for side in (-1, 1):
        rings.append([bm.verts.new(center + u_axis * x + v_axis * z + normal * depth * 0.5 * side)
                      for x, z in chamfered_rect(width, height, chamfer)])
    for i in range(8):
        j = (i + 1) % 8
        face = bm.faces.new((rings[0][i], rings[0][j], rings[1][j], rings[1][i]))
        face.material_index = mat_idx
    bm.faces.new(list(reversed(rings[0]))).material_index = mat_idx
    bm.faces.new(rings[1]).material_index = mat_idx
    return normal


def apply_box_uv(bm, scale=0.55):
    uv_layer = bm.loops.layers.uv.verify()
    for face in bm.faces:
        normal = face.normal
        ax, ay, az = abs(normal.x), abs(normal.y), abs(normal.z)
        for loop in face.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                u, v = co.x + 1.37, co.y + 0.83
            elif ax >= ay and ax >= az:
                u, v = co.y + (0.41 if normal.x >= 0 else 1.73), co.z + 0.19
            else:
                u, v = co.x + (0.67 if normal.y >= 0 else 1.91), co.z + 0.29
            loop[uv_layer].uv = (u * scale, v * scale)


def finalize_obj(name, bm, mats, parent=None, split_angle=38.0):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_box_uv(bm)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    mesh.polygons.foreach_set("use_smooth", [True] * len(mesh.polygons))
    for mat in mats:
        mesh.materials.append(mat)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    if split_angle is not None:
        modifier = obj.modifiers.new("AutoSmooth", 'EDGE_SPLIT')
        modifier.split_angle = math.radians(split_angle)
        modifier.use_edge_angle = True
        modifier.use_edge_sharp = False
    return obj


def wire_uv2_ao(mat, image):
    nt = mat.node_tree
    uv1 = None
    for node in list(nt.nodes):
        if node.type == 'TEX_IMAGE' and node.name != "AO_BAKE":
            if uv1 is None:
                uv1 = nt.nodes.new("ShaderNodeUVMap")
                uv1.uv_map = "UVMap"
            if not node.inputs["Vector"].is_linked:
                nt.links.new(uv1.outputs["UV"], node.inputs["Vector"])
        elif node.type == 'NORMAL_MAP':
            node.uv_map = "UVMap"
        elif node.type == 'GROUP' and node.node_tree and node.node_tree.name == "glTF Material Output":
            nt.nodes.remove(node)
    uv2 = nt.nodes.new("ShaderNodeUVMap")
    uv2.uv_map = "UV2"
    ao = nt.nodes.new("ShaderNodeTexImage")
    ao.name = "AO_BAKE"
    ao.image = image
    ao.image.colorspace_settings.name = 'Non-Color'
    nt.links.new(uv2.outputs["UV"], ao.inputs["Vector"])
    separate = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(ao.outputs["Color"], separate.inputs["Color"])
    group = bpy.data.node_groups.get("glTF Material Output")
    if group is None:
        group = bpy.data.node_groups.new("glTF Material Output", "ShaderNodeTree")
        group.interface.new_socket(name="Occlusion", in_out='INPUT', socket_type='NodeSocketFloat')
    output = nt.nodes.new("ShaderNodeGroup")
    output.node_tree = group
    nt.links.new(separate.outputs["Red"], output.inputs["Occlusion"])
    nt.nodes.active = ao


def configure_cycles(scene, samples):
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = samples
    scene.cycles.use_denoising = False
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
        print(f"[NavRadar] GPU fallback: {exc}")


def bake_and_export(mats):
    tex_dir = os.path.join(OUT_DIR, "textures")
    meshes = [obj for obj in bpy.data.objects if obj.type == 'MESH' and not obj.name.endswith("_Far")]
    image = bpy.data.images.new("navradar_ao", width=1024, height=1024)
    image.colorspace_settings.name = 'Non-Color'
    image.generated_color = (1, 1, 1, 1)
    wired = set()
    for obj in meshes:
        for mat in obj.data.materials:
            if mat is not None and mat not in wired:
                wire_uv2_ao(mat, image)
                wired.add(mat)
        layers = obj.data.uv_layers
        source = layers.get("UVMap") or layers[0]
        source.name = "UVMap"
        for layer in list(layers):
            if layer != source:
                layers.remove(layer)
        layers.new(name="UV2")
        layers.active = layers["UV2"]

    far = [obj for obj in bpy.data.objects if obj.type == 'MESH' and obj.name.endswith("_Far")]
    for obj in far:
        obj.hide_render = True
        obj.hide_viewport = True
    bpy.ops.object.select_all(action='DESELECT')
    for obj in meshes:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(52), island_margin=0.002, area_weight=0.0, scale_to_bounds=False)
    bpy.ops.uv.pack_islands(margin=0.002, rotate=True)
    bpy.ops.object.mode_set(mode='OBJECT')
    for obj in meshes:
        obj.data.uv_layers.active = obj.data.uv_layers["UVMap"]
        obj.data.uv_layers["UVMap"].active_render = True

    scene = bpy.context.scene
    configure_cycles(scene, 32)
    scene.world = bpy.data.worlds.new("NavRadar_AO_World")
    scene.world.use_nodes = True
    scene.world.node_tree.nodes.get("Background").inputs["Color"].default_value = (1, 1, 1, 1)
    if hasattr(scene.world, "light_settings"):
        scene.world.light_settings.distance = 1.6
    scene.render.bake.margin = 4
    bpy.ops.object.select_all(action='DESELECT')
    for obj in meshes:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    bpy.ops.object.bake(type='AO', uv_layer="UV2", use_clear=True, margin=4)
    pixels = np.array(image.pixels[:], dtype=np.float32).reshape(-1, 4)
    pixels[:, :3] = 0.32 + 0.68 * pixels[:, :3]
    image.pixels.foreach_set(pixels.ravel())
    image.update()
    image.filepath_raw = os.path.join(tex_dir, "navradar_ao.png")
    image.file_format = 'PNG'
    image.save()
    print(f"[NavRadar] AO range {float(pixels[:, :3].min()):.3f}..{float(pixels[:, :3].max()):.3f}")
    for obj in far:
        obj.hide_render = False
        obj.hide_viewport = False

    bpy.ops.object.select_all(action='DESELECT')
    for obj in bpy.data.objects:
        obj.select_set(True)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT_DIR, "navradar.gltf"), export_format='GLTF_SEPARATE',
                              export_texcoords=True, export_normals=True, export_materials='EXPORT',
                              export_apply=True, export_yup=True, export_extras=True,
                              export_texture_dir='textures', export_cameras=False, export_lights=False,
                              export_animations=False)


def descendants(node):
    result = []
    for child in node.children:
        if child.type == 'MESH' and not child.name.endswith("_Far"):
            result.append(child)
        result.extend(descendants(child))
    return result


def world_bvh(obj):
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.transform(obj.matrix_world)
    tree = BVHTree.FromBMesh(bm)
    bm.free()
    return tree


def sweep_check(root, rotor):
    moving = descendants(rotor)
    fixed = [obj for obj in descendants(root) if obj not in set(moving)]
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
    rotor.rotation_euler = (0, 0, 0)
    seated = contacts()
    problems = {}
    for angle in range(0, 360, 15):
        rotor.rotation_euler = (0, 0, -math.radians(angle))
        for hit in contacts() - seated:
            problems.setdefault(hit, []).append(angle)
    rotor.rotation_euler = (0, 0, 0)
    if problems:
        raise RuntimeError(f"NavRadar rotation contacts: {problems}")
    print("[NavRadar] Full-revolution sweep: no new fixed-base contacts")


def triangle_count(objects):
    return sum(sum(max(1, len(poly.vertices) - 2) for poly in obj.data.polygons) for obj in objects)


def render_views(root, rotor):
    os.makedirs(RENDER_DIR, exist_ok=True)
    for obj in bpy.data.objects:
        if obj.name.endswith("_Far"):
            obj.hide_render = True
            obj.hide_viewport = True
    scene = bpy.context.scene
    configure_cycles(scene, 48)
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 1440
    scene.render.resolution_y = 1080
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.look = 'AgX - Medium High Contrast'
    scene.view_settings.exposure = -0.50
    scene.world = bpy.data.worlds.new("NavRadar_StudioWorld")
    scene.world.use_nodes = True
    background = scene.world.node_tree.nodes.get("Background")
    background.inputs["Color"].default_value = (0.20, 0.24, 0.30, 1.0)
    background.inputs["Strength"].default_value = 0.55

    floor_mat = make_solid_mat("NavRadar_StudioDeck", (0.26, 0.29, 0.33), roughness=0.80)
    bm = bmesh.new()
    add_box(bm, (0, 0, -0.055), (200, 200, 0.10), bevel=0.0)
    finalize_obj("Studio_Deck", bm, [floor_mat], split_angle=None)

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

    area("Key", (2.5, 3.0, 4.0), (0, 0, 0.65), 560, 3.0, (1.0, 0.95, 0.88))
    area("Fill", (-3.0, 1.5, 2.2), (0, 0, 0.65), 340, 2.5, (0.82, 0.90, 1.0))
    area("Rim", (0, -3.0, 3.0), (0, 0, 0.7), 600, 2.5, (0.92, 0.96, 1.0))
    camera_data = bpy.data.cameras.new("NavRadar_PreviewCam")
    camera = bpy.data.objects.new("NavRadar_PreviewCam", camera_data)
    scene.collection.objects.link(camera)
    scene.camera = camera

    def shoot(name, eye, target=(0, 0, 0.65), ortho_scale=None, lens=55):
        camera.location = Vector(eye)
        camera.rotation_euler = (Vector(target) - camera.location).to_track_quat('-Z', 'Y').to_euler()
        if ortho_scale is None:
            camera_data.type = 'PERSP'
            camera_data.lens = lens
        else:
            camera_data.type = 'ORTHO'
            camera_data.ortho_scale = ortho_scale
        scene.render.filepath = os.path.join(RENDER_DIR, name)
        bpy.ops.render.render(write_still=True)

    shoot("navradar_1_front34.png", (3.1, 3.8, 2.15))
    shoot("navradar_2_rear34.png", (-3.1, -3.8, 2.15))
    rotor.rotation_euler = (0, 0, -math.radians(45))
    bpy.context.view_layer.update()
    shoot("navradar_3_ortho_side_rot45.png", (4.5, 0, 0.72), ortho_scale=3.1)
    rotor.rotation_euler = (0, 0, 0)
    bpy.context.view_layer.update()
    shoot("navradar_4_ortho_front.png", (0, 4.5, 0.66), ortho_scale=2.9)


def build_navradar():
    reset_scene()
    tex_dir = os.path.join(OUT_DIR, "textures")
    os.makedirs(OUT_DIR, exist_ok=True)
    paint_paths = generate_surface_maps(tex_dir, "navradar_paint", (0.58, 0.61, 0.61), seed=2401)
    array_paths = generate_surface_maps(tex_dir, "navradar_array", (0.72, 0.74, 0.72), seed=2402, composite=True)
    mats = [
        make_tex_mat("M_NavRadarPaint", paint_paths, normal_strength=0.40),
        make_tex_mat("M_NavRadar_Array", array_paths, normal_strength=0.22),
        make_solid_mat("M_NavRadar_Machined", (0.60, 0.63, 0.65), metallic=0.86, roughness=0.27),
        make_solid_mat("M_NavRadar_Gasket", (0.24, 0.26, 0.25), metallic=0.05, roughness=0.70),
        make_solid_mat("M_NavRadar_Gunmetal", (0.32, 0.34, 0.35), metallic=0.80, roughness=0.34),
    ]

    root = make_empty("NavRadar", size=0.22)
    rotor = make_empty("NavRadar_Rot", loc=(0, 0, ROTOR_Z), parent=root, size=0.18)

    base = bmesh.new()
    add_box(base, (0, 0, 0.035), (0.60, 0.54, 0.07), bevel=0.022, mat_idx=0)
    add_loft_z(base, [(0.06, 0.56, 0.50, 0.035), (0.62, 0.34, 0.32, 0.026)], mat_idx=0)
    add_cylinder(base, (0, 0, 0.62), (0, 0, 0.655), 0.21, segs=48, mat_idx=0)
    add_cylinder(base, (0, 0, 0.650), (0, 0, 0.680), 0.198, segs=48, mat_idx=3)
    slope = math.atan(0.11 / 0.56)
    u = Vector((0, 1, 0))
    v = Vector((-math.sin(slope), 0, math.cos(slope)))
    normal = u.cross(v).normalized()
    panel_center = Vector((0.232, 0, 0.34))
    add_oriented_panel(base, panel_center - normal * 0.002, u, v, 0.334, 0.364, 0.010, 0.035, mat_idx=3)
    add_oriented_panel(base, panel_center + normal * 0.007, u, v, 0.312, 0.342, 0.014, 0.030, mat_idx=0)
    add_box(base, (0, 0.234, 0.19), (0.13, 0.016, 0.038), bevel=0.012, mat_idx=3)
    finalize_obj("NavRadar_Base", base, mats, parent=root)

    base_fine = bmesh.new()
    for side_u in (-1, 1):
        for t in (-0.135, -0.045, 0.045, 0.135):
            point = panel_center + u * (side_u * 0.143) + v * t + normal * 0.017
            add_cylinder(base_fine, point, point + normal * 0.008, 0.0065, segs=6, mat_idx=2)
    for side_v in (-1, 1):
        for t in (-0.115, 0.0, 0.115):
            point = panel_center + u * t + v * (side_v * 0.157) + normal * 0.017
            add_cylinder(base_fine, point, point + normal * 0.008, 0.0065, segs=6, mat_idx=2)
    for x in (-0.245, 0.245):
        for y in (-0.215, 0.215):
            add_cylinder(base_fine, (x, y, 0.066), (x, y, 0.080), 0.010, segs=6, mat_idx=2)
    finalize_obj("Fine_NavRadar_Base", base_fine, mats, parent=root)

    rotating = bmesh.new()
    add_cylinder(rotating, (0, 0, 0.0), (0, 0, 0.052), 0.201, segs=48, mat_idx=2)
    add_cylinder(rotating, (0, 0, 0.048), (0, 0, 0.093), 0.180, segs=48, mat_idx=0)
    add_loft_z(rotating, [(0.085, 0.26, 0.22, 0.020), (0.400, 0.42, 0.25, 0.025)], mat_idx=0)
    add_box(rotating, (0, 0, 0.415), (2.40, 0.24, 0.030), bevel=0.005, mat_idx=1)
    for side in (-1, 1):
        add_box(rotating, (0, side * 0.116, 0.495), (2.40, 0.018, 0.170), bevel=0.004, mat_idx=1)
        add_box(rotating, (side * 1.195, 0, 0.495), (0.025, 0.250, 0.200), bevel=0.005, mat_idx=0)
        add_box(rotating, (side * 1.208, 0, 0.590), (0.038, 0.270, 0.062), bevel=0.008, mat_idx=1)
    for x in (-0.50, 0.50):
        add_box(rotating, (x, 0, 0.581), (0.030, 0.245, 0.025), bevel=0.004, mat_idx=0)
    finalize_obj("NavRadar_Rotator", rotating, mats, parent=rotor)

    rotating_fine = bmesh.new()
    for index in range(12):
        angle = 2 * math.pi * index / 12
        x, y = 0.168 * math.cos(angle), 0.168 * math.sin(angle)
        add_cylinder(rotating_fine, (x, y, 0.092), (x, y, 0.103), 0.0065, segs=6, mat_idx=2)
    for x in (-1.02, -0.76, 0.76, 1.02):
        for side in (-1, 1):
            add_cylinder(rotating_fine, (x, side * 0.126, 0.56), (x, side * 0.131, 0.56),
                         0.0055, segs=6, mat_idx=2)
    finalize_obj("Fine_NavRadar_Rotator", rotating_fine, mats, parent=rotor)
    make_empty("NavRadar_Muzzle_01", loc=(0, 0.145, 0.50), parent=rotor, size=0.08)

    far_base = bmesh.new()
    add_box(far_base, (0, 0, 0.035), (0.60, 0.54, 0.07), bevel=0.0, mat_idx=0)
    add_loft_z(far_base, [(0.06, 0.56, 0.50, 0.0), (0.68, 0.34, 0.32, 0.0)], mat_idx=0)
    finalize_obj("NavRadar_BaseLod_Far", far_base, mats, parent=root)

    far_rot = bmesh.new()
    add_cylinder(far_rot, (0, 0, 0), (0, 0, 0.09), 0.20, segs=8, mat_idx=0)
    add_box(far_rot, (0, 0, 0.25), (0.30, 0.24, 0.32), bevel=0.0, mat_idx=0)
    add_box(far_rot, (0, 0, 0.415), (2.40, 0.24, 0.03), bevel=0.0, mat_idx=1)
    for side in (-1, 1):
        add_box(far_rot, (0, side * 0.116, 0.495), (2.40, 0.018, 0.17), bevel=0.0, mat_idx=1)
        add_box(far_rot, (side * 1.195, 0, 0.51), (0.025, 0.25, 0.22), bevel=0.0, mat_idx=1)
    finalize_obj("NavRadar_RotLod_Far", far_rot, mats, parent=rotor)

    bpy.context.view_layer.update()
    sweep_check(root, rotor)
    lod0 = [obj for obj in descendants(root) if not obj.name.endswith("_Far")]
    far = [obj for obj in root.children_recursive if obj.type == 'MESH' and obj.name.endswith("_Far")]
    points = [obj.matrix_world @ vert.co for obj in lod0 for vert in obj.data.vertices]
    mins = [min(point[i] for point in points) for i in range(3)]
    maxs = [max(point[i] for point in points) for i in range(3)]
    print(f"[NavRadar] LOD0 triangles: {triangle_count(lod0)}; far triangles: {triangle_count(far)}")
    print(f"[NavRadar] Dimensions: {tuple(round(maxs[i] - mins[i], 3) for i in range(3))}")
    bake_and_export(mats)
    render_views(root, rotor)
    print(f"[NavRadar] COMPLETE: {os.path.join(OUT_DIR, 'navradar.gltf')}")


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--only", default=ASSET)
    args = parser.parse_args(argv)
    selected = {item.strip().lower() for item in args.only.split(',') if item.strip()}
    if ASSET in selected:
        build_navradar()
    else:
        print(f"No navigation radar selected by --only {args.only}")


if __name__ == "__main__":
    main()
