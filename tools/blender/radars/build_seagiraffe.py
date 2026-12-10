r"""
Build the AAA modular Saab Sea Giraffe AMB exposed radar antenna.

Blender 5.2:
  blender -b --python tools/blender/radars/build_seagiraffe.py -- --only seagiraffe

Outputs rigged separate glTF, PBR textures, Cycles UV2 AO, and four studio views.
"""

import argparse
import math
import os
import sys

import bpy
import bmesh
import numpy as np
from mathutils import Euler, Matrix, Vector

BASE_OUT = r"D:\Naval Wargame\assets\radars"
RENDER_DIR = r"D:\Naval Wargame\captures\radars\seagiraffe"
ASSET = "seagiraffe"
WIDTH = 2.20
ARRAY_HEIGHT = 0.92
ARRAY_CENTER_Z = 1.38
ARRAY_RAKE_DEG = 15.0
ROTOR_Z = 0.24


def srgb_to_lin(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def srgb_rgba(rgb):
    return (*[srgb_to_lin(v) for v in rgb], 1.0)


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = 'METRIC'
    scene.unit_settings.scale_length = 1.0


def save_np_png(arr, filepath, is_srgb=True):
    h, w, c = arr.shape
    arr_c = np.clip(arr, 0.0, 1.0).astype(np.float32)
    rgba = np.ones((h, w, 4), dtype=np.float32)
    rgba[:, :, :c] = arr_c
    rgba = np.flipud(rgba)
    img = bpy.data.images.new(os.path.basename(filepath), width=w, height=h, alpha=(c == 4), float_buffer=False)
    img.colorspace_settings.name = 'sRGB' if is_srgb else 'Non-Color'
    img.pixels.foreach_set(rgba.ravel())
    img.filepath_raw = filepath
    img.file_format = 'PNG'
    img.save()
    return img


def value_noise_2d(h, w, cell, seed=0):
    rng = np.random.default_rng(seed)
    gh, gw = max(2, h // cell + 2), max(2, w // cell + 2)
    grid = rng.random((gh, gw), dtype=np.float32)
    ys = np.linspace(0, gh - 2, h, endpoint=False)
    xs = np.linspace(0, gw - 2, w, endpoint=False)
    yi, xi = ys.astype(np.int32), xs.astype(np.int32)
    yf, xf = (ys - yi)[:, None], (xs - xi)[None, :]
    yf = yf * yf * (3.0 - 2.0 * yf)
    xf = xf * xf * (3.0 - 2.0 * xf)
    return ((grid[yi[:, None], xi[None, :]] * (1 - xf) + grid[yi[:, None], xi[None, :] + 1] * xf) * (1 - yf) +
            (grid[yi[:, None] + 1, xi[None, :]] * (1 - xf) + grid[yi[:, None] + 1, xi[None, :] + 1] * xf) * yf)


def height_to_normal(height, strength=1.8):
    gx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    gy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    nz = np.ones_like(height)
    nrm = np.stack([-gx, gy, nz], axis=-1)
    nrm /= np.linalg.norm(nrm, axis=-1)[:, :, None] + 1e-8
    return nrm * 0.5 + 0.5


def generate_surface_maps(tex_dir, prefix, base_srgb, seed, composite=False):
    os.makedirs(tex_dir, exist_ok=True)
    size = 2048
    nc = value_noise_2d(size, size, 192, seed=seed)
    nm = value_noise_2d(size, size, 52, seed=seed + 1)
    nf = value_noise_2d(size, size, 9, seed=seed + 2)
    nr = value_noise_2d(size, size, 15, seed=seed + 3)
    streak = (0.32 * nr + 0.27 * np.roll(nr, 15, axis=0) +
              0.23 * np.roll(nr, 37, axis=0) + 0.18 * np.roll(nr, 71, axis=0))

    alb = np.ones((size, size, 3), dtype=np.float32) * np.array(base_srgb, dtype=np.float32)
    alb += (nc[:, :, None] - 0.5) * (0.020 if composite else 0.035)
    alb += (nm[:, :, None] - 0.5) * (0.009 if composite else 0.016)
    alb += (nf[:, :, None] - 0.5) * 0.005
    grime = np.clip(streak - (0.66 if composite else 0.59), 0.0, 1.0)[:, :, None]
    alb -= grime * (0.018 if composite else 0.060)

    rust = np.zeros((size, size), dtype=np.float32)
    if not composite:
        rust = (np.clip((streak - 0.75) * 3.0, 0.0, 1.0) * 0.10 *
                np.clip((nc - 0.60) * 3.0, 0.0, 1.0))
        alb = alb * (1.0 - rust[:, :, None]) + np.array([0.46, 0.29, 0.18], dtype=np.float32) * rust[:, :, None]

    height = (np.ones((size, size), dtype=np.float32) * 0.5 +
              (nm - 0.5) * (0.005 if composite else 0.012) + (nf - 0.5) * 0.005)
    rough = np.ones((size, size), dtype=np.float32) * (0.56 if composite else 0.47)
    rough += (nc - 0.5) * (0.055 if composite else 0.11) + grime[:, :, 0] * 0.09 + rust * 0.18
    metal = np.zeros((size, size), dtype=np.float32) if composite else 0.08 * (1.0 - rust)
    orm = np.stack([np.ones_like(rough), np.clip(rough, 0.20, 0.90), metal], axis=-1)

    paths = [os.path.join(tex_dir, f"{prefix}_{suffix}.png") for suffix in ("albedo", "normal", "orm")]
    save_np_png(alb, paths[0], True)
    save_np_png(height_to_normal(height, 0.65 if composite else 1.0), paths[1], False)
    save_np_png(orm, paths[2], False)
    return paths


def make_tex_mat(name, paths, normal_strength=0.55):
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

    tex_alb = nt.nodes.new("ShaderNodeTexImage")
    tex_alb.image = bpy.data.images.load(paths[0], check_existing=True)
    tex_alb.image.colorspace_settings.name = 'sRGB'
    nt.links.new(uv.outputs["UV"], tex_alb.inputs["Vector"])
    nt.links.new(tex_alb.outputs["Color"], bsdf.inputs["Base Color"])

    tex_orm = nt.nodes.new("ShaderNodeTexImage")
    tex_orm.image = bpy.data.images.load(paths[2], check_existing=True)
    tex_orm.image.colorspace_settings.name = 'Non-Color'
    nt.links.new(uv.outputs["UV"], tex_orm.inputs["Vector"])
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(tex_orm.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])

    tex_nrm = nt.nodes.new("ShaderNodeTexImage")
    tex_nrm.image = bpy.data.images.load(paths[1], check_existing=True)
    tex_nrm.image.colorspace_settings.name = 'Non-Color'
    nt.links.new(uv.outputs["UV"], tex_nrm.inputs["Vector"])
    nrm = nt.nodes.new("ShaderNodeNormalMap")
    nrm.uv_map = "UVMap"
    nrm.inputs["Strength"].default_value = normal_strength
    nt.links.new(tex_nrm.outputs["Color"], nrm.inputs["Color"])
    nt.links.new(nrm.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def make_solid_mat(name, srgb_col, metallic=0.0, roughness=0.5):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    mat.use_backface_culling = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = srgb_rgba(srgb_col)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    return mat


def make_empty(name, loc=(0, 0, 0), rot=(0, 0, 0), parent=None, size=0.18):
    obj = bpy.data.objects.new(name, None)
    obj.empty_display_type = 'PLAIN_AXES'
    obj.empty_display_size = size
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, 'XYZ')
    bpy.context.scene.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


def add_cylinder(bm, p0, p1, r0, r1=None, segs=24, mat_idx=0, cap_ends=True):
    p0, p1 = Vector(p0), Vector(p1)
    axis = p1 - p0
    if axis.length < 1e-7:
        return
    r1 = r0 if r1 is None else r1
    z_dir = axis.normalized()
    up = Vector((0, 0, 1)) if abs(z_dir.z) < 0.95 else Vector((1, 0, 0))
    x_dir = up.cross(z_dir).normalized()
    y_dir = z_dir.cross(x_dir).normalized()
    rings = []
    for p, radius in ((p0, r0), (p1, r1)):
        rings.append([bm.verts.new(p + radius * (x_dir * math.cos(2 * math.pi * i / segs) +
                                               y_dir * math.sin(2 * math.pi * i / segs))) for i in range(segs)])
    for i in range(segs):
        j = (i + 1) % segs
        face = bm.faces.new((rings[0][i], rings[0][j], rings[1][j], rings[1][i]))
        face.material_index = mat_idx
        face.smooth = True
    if cap_ends:
        f0 = bm.faces.new(list(reversed(rings[0])))
        f1 = bm.faces.new(rings[1])
        f0.material_index = f1.material_index = mat_idx
        f0.smooth = f1.smooth = False


def add_box(bm, center, size, bevel=0.006, mat_idx=0, rot_euler=None, segs=2):
    ret = bmesh.ops.create_cube(bm, size=1.0)
    verts = ret["verts"]
    rot = Euler(rot_euler, 'XYZ').to_matrix() if rot_euler is not None else Matrix.Identity(3)
    center = Vector(center)
    for vert in verts:
        vert.co = rot @ Vector((vert.co.x * size[0], vert.co.y * size[1], vert.co.z * size[2])) + center
    faces = {f for v in verts for f in v.link_faces}
    for face in faces:
        face.material_index = mat_idx
        face.smooth = True
    if bevel > 0.0:
        edges = list({e for v in verts for e in v.link_edges})
        result = bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=segs, affect='EDGES', clamp_overlap=True)
        for face in result.get("faces", []):
            face.material_index = mat_idx
            face.smooth = True


def add_beam(bm, p0, p1, width=0.04, mat_idx=0, depth=None):
    p0, p1 = Vector(p0), Vector(p1)
    axis = p1 - p0
    if axis.length < 1e-7:
        return
    z_dir = axis.normalized()
    up = Vector((0, 0, 1)) if abs(z_dir.z) < 0.95 else Vector((1, 0, 0))
    x_dir = up.cross(z_dir).normalized()
    y_dir = z_dir.cross(x_dir).normalized()
    hw = width * 0.5
    hd = width * 0.5 if depth is None else depth * 0.5
    offsets = [x_dir * hw + y_dir * hd, -x_dir * hw + y_dir * hd,
               -x_dir * hw - y_dir * hd, x_dir * hw - y_dir * hd]
    rings = [[bm.verts.new(p + off) for off in offsets] for p in (p0, p1)]
    for i in range(4):
        j = (i + 1) % 4
        face = bm.faces.new((rings[0][i], rings[0][j], rings[1][j], rings[1][i]))
        face.material_index = mat_idx
    bm.faces.new(list(reversed(rings[0]))).material_index = mat_idx
    bm.faces.new(rings[1]).material_index = mat_idx


def add_tube_path(bm, points, radius=0.015, segs=12, mat_idx=0, cap_ends=True):
    points = [Vector(p) for p in points]
    rings = []
    for i, point in enumerate(points):
        tangent = (points[min(len(points) - 1, i + 1)] - points[max(0, i - 1)]).normalized()
        up = Vector((0, 0, 1)) if abs(tangent.z) < 0.92 else Vector((1, 0, 0))
        x_dir = up.cross(tangent).normalized()
        y_dir = tangent.cross(x_dir).normalized()
        rings.append([bm.verts.new(point + radius * (x_dir * math.cos(2 * math.pi * k / segs) +
                                                   y_dir * math.sin(2 * math.pi * k / segs))) for k in range(segs)])
    for i in range(len(rings) - 1):
        for k in range(segs):
            j = (k + 1) % segs
            face = bm.faces.new((rings[i][k], rings[i][j], rings[i + 1][j], rings[i + 1][k]))
            face.material_index = mat_idx
            face.smooth = True
    if cap_ends:
        bm.faces.new(list(reversed(rings[0]))).material_index = mat_idx
        bm.faces.new(rings[-1]).material_index = mat_idx


def bezier_points(p0, p1, p2, p3, samples=24):
    p0, p1, p2, p3 = map(Vector, (p0, p1, p2, p3))
    result = []
    for i in range(samples + 1):
        t = i / samples
        result.append((1 - t) ** 3 * p0 + 3 * (1 - t) ** 2 * t * p1 +
                      3 * (1 - t) * t ** 2 * p2 + t ** 3 * p3)
    return result


def catmull_rom_points(points, steps=4):
    points = [Vector(p) for p in points]
    padded = [points[0]] + points + [points[-1]]
    result = []
    for i in range(1, len(padded) - 2):
        p0, p1, p2, p3 = padded[i - 1:i + 3]
        for j in range(steps):
            t = j / steps
            result.append(0.5 * ((2 * p1) + (-p0 + p2) * t +
                                 (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t +
                                 (-p0 + 3 * p1 - 3 * p2 + p3) * t * t * t))
    result.append(points[-1])
    return result


def add_handle(bm, center, normal, height=0.18, standout=0.045, radius=0.010, mat_idx=0):
    center, normal = Vector(center), Vector(normal).normalized()
    vertical = Vector((0, 0, 1))
    top = center + vertical * height * 0.5
    bottom = center - vertical * height * 0.5
    points = [top, top + normal * standout * 0.72,
              center + vertical * height * 0.32 + normal * standout,
              center - vertical * height * 0.32 + normal * standout,
              bottom + normal * standout * 0.72, bottom]
    add_tube_path(bm, catmull_rom_points(points, steps=4), radius=radius, segs=12, mat_idx=mat_idx)
    for endpoint in (top, bottom):
        add_cylinder(bm, endpoint - normal * 0.008, endpoint + normal * 0.017,
                     radius * 1.65, segs=16, mat_idx=mat_idx)


def chamfered_rect(width, height, chamfer):
    hw, hh = width * 0.5, height * 0.5
    c = min(chamfer, hw * 0.8, hh * 0.8)
    return [(-hw + c, -hh), (hw - c, -hh), (hw, -hh + c), (hw, hh - c),
            (hw - c, hh), (-hw + c, hh), (-hw, hh - c), (-hw, -hh + c)]


def add_loft(bm, profiles, mat_idx=0, front_mat=None, rear_mat=None):
    rings = []
    for y, width, height, chamfer in profiles:
        rings.append([bm.verts.new(Vector((x, y, z))) for x, z in chamfered_rect(width, height, chamfer)])
    for i in range(len(rings) - 1):
        for k in range(8):
            j = (k + 1) % 8
            face = bm.faces.new((rings[i][k], rings[i][j], rings[i + 1][j], rings[i + 1][k]))
            face.material_index = mat_idx
            face.smooth = True
    rear = bm.faces.new(list(reversed(rings[0])))
    front = bm.faces.new(rings[-1])
    rear.material_index = mat_idx if rear_mat is None else rear_mat
    front.material_index = mat_idx if front_mat is None else front_mat


def add_panel(bm, center_x, center_y, center_z, width, height, depth, chamfer, mat_idx=0):
    profiles = [(center_y - depth * 0.5, width, height, chamfer),
                (center_y + depth * 0.5, width, height, chamfer)]
    start = set(bm.verts)
    add_loft(bm, profiles, mat_idx=mat_idx)
    for vert in set(bm.verts) - start:
        vert.co.x += center_x
        vert.co.z += center_z


def add_radial_gusset(bm, angle, r_bottom, r_top, z0, z1, thickness=0.024, mat_idx=0):
    radial = Vector((math.cos(angle), math.sin(angle), 0))
    tangent = Vector((-math.sin(angle), math.cos(angle), 0))
    tri = [radial * r_bottom + Vector((0, 0, z0)),
           radial * r_top + Vector((0, 0, z1)),
           radial * (r_bottom - 0.060) + Vector((0, 0, z0))]
    rings = [[bm.verts.new(p + tangent * side * thickness * 0.5) for p in tri] for side in (-1, 1)]
    faces = [(0, 2, 1), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)]
    for indices in faces:
        bm.faces.new([rings[0][i] if i < 3 else rings[1][i - 3] for i in indices]).material_index = mat_idx


def apply_box_uv(bm, scale=0.48):
    uv_layer = bm.loops.layers.uv.verify()
    for face in bm.faces:
        normal = face.normal
        ax, ay, az = abs(normal.x), abs(normal.y), abs(normal.z)
        for loop in face.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                uv = (co.x + 1.37, co.y + 0.83)
            elif ax >= ay and ax >= az:
                uv = (co.y + (0.41 if normal.x >= 0 else 1.73), co.z + 0.19)
            else:
                uv = (co.x + (0.67 if normal.y >= 0 else 1.91), co.z + 0.29)
            loop[uv_layer].uv = (uv[0] * scale, uv[1] * scale)


def finalize_obj(name, bm, mats, parent=None, loc=(0, 0, 0), rot=(0, 0, 0), split_angle=38.0):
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
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, 'XYZ')
    if parent is not None:
        obj.parent = parent
    if split_angle is not None:
        mod = obj.modifiers.new("AutoSmooth", 'EDGE_SPLIT')
        mod.split_angle = math.radians(split_angle)
        mod.use_edge_angle = True
        mod.use_edge_sharp = False
    return obj


def wire_uv2_ao_to_material(mat, ao_img):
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
    ao_node = nt.nodes.new("ShaderNodeTexImage")
    ao_node.name = "AO_BAKE"
    ao_node.image = ao_img
    ao_node.image.colorspace_settings.name = 'Non-Color'
    nt.links.new(uv2.outputs["UV"], ao_node.inputs["Vector"])
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(ao_node.outputs["Color"], sep.inputs["Color"])

    group = bpy.data.node_groups.get("glTF Material Output")
    if group is None:
        group = bpy.data.node_groups.new("glTF Material Output", "ShaderNodeTree")
        group.interface.new_socket(name="Occlusion", in_out='INPUT', socket_type='NodeSocketFloat')
    occlusion = nt.nodes.new("ShaderNodeGroup")
    occlusion.node_tree = group
    nt.links.new(sep.outputs["Red"], occlusion.inputs["Occlusion"])
    nt.nodes.active = ao_node


def configure_cycles(scene, samples):
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = samples
    scene.cycles.use_denoising = False
    try:
        prefs = bpy.context.preferences.addons['cycles'].preferences
        for device_type in ('OPTIX', 'CUDA', 'HIP'):
            try:
                prefs.compute_device_type = device_type
                prefs.get_devices()
                if any(device.type == device_type for device in prefs.devices):
                    for device in prefs.devices:
                        device.use = device.type == device_type
                    scene.cycles.device = 'GPU'
                    print(f"[SeaGiraffe] Cycles device: {device_type}")
                    break
            except TypeError:
                pass
    except Exception as exc:
        print(f"[SeaGiraffe] GPU setup fallback: {exc}")


def bake_uv2_ao(tex_dir):
    meshes = [obj for obj in bpy.data.objects if obj.type == 'MESH' and obj.name != "SeaGiraffe_Far"]
    ao_path = os.path.join(tex_dir, "seagiraffe_ao.png")
    ao_img = bpy.data.images.new("seagiraffe_ao", width=1024, height=1024)
    ao_img.colorspace_settings.name = 'Non-Color'
    ao_img.generated_color = (1.0, 1.0, 1.0, 1.0)

    wired = set()
    for obj in meshes:
        for mat in obj.data.materials:
            if mat is not None and mat not in wired:
                wire_uv2_ao_to_material(mat, ao_img)
                wired.add(mat)
    for obj in meshes:
        layers = obj.data.uv_layers
        source = layers.get("UVMap") or layers[0]
        source.name = "UVMap"
        for layer in list(layers):
            if layer != source:
                layers.remove(layer)
        uv2 = layers.new(name="UV2")
        layers.active = uv2
        print(f"[SeaGiraffe] UV layers {obj.name}: {[layer.name for layer in layers]}")

    far = bpy.data.objects.get("SeaGiraffe_Far")
    far.hide_render = True
    far.hide_viewport = True
    bpy.ops.object.select_all(action='DESELECT')
    for obj in meshes:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(52.0), island_margin=0.002, area_weight=0.0, scale_to_bounds=False)
    bpy.ops.uv.pack_islands(margin=0.002, rotate=True)
    bpy.ops.object.mode_set(mode='OBJECT')
    for obj in meshes:
        obj.data.uv_layers.active = obj.data.uv_layers["UVMap"]
        obj.data.uv_layers["UVMap"].active_render = True

    scene = bpy.context.scene
    configure_cycles(scene, samples=32)
    scene.world = bpy.data.worlds.new("AO_World")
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

    pixels = np.array(ao_img.pixels[:], dtype=np.float32).reshape(-1, 4)
    pixels[:, :3] = 0.32 + 0.68 * pixels[:, :3]
    ao_img.pixels.foreach_set(pixels.ravel())
    ao_img.update()
    ao_img.filepath_raw = ao_path
    ao_img.file_format = 'PNG'
    ao_img.save()
    print(f"[SeaGiraffe] AO range {float(pixels[:, :3].min()):.3f}..{float(pixels[:, :3].max()):.3f}; {ao_path}")
    far.hide_viewport = False
    far.hide_render = False


def triangle_count(objs):
    return sum(sum(max(1, len(poly.vertices) - 2) for poly in obj.data.polygons) for obj in objs)


def export_asset(out_dir, tex_dir):
    bake_uv2_ao(tex_dir)
    bpy.ops.object.select_all(action='DESELECT')
    for obj in bpy.data.objects:
        obj.select_set(True)
    bpy.ops.export_scene.gltf(
        filepath=os.path.join(out_dir, "seagiraffe.gltf"),
        export_format='GLTF_SEPARATE',
        export_texcoords=True,
        export_normals=True,
        export_materials='EXPORT',
        export_apply=True,
        export_yup=True,
        export_extras=True,
        export_texture_dir='textures',
        export_cameras=False,
        export_lights=False,
        export_animations=False,
    )


def setup_studio():
    scene = bpy.context.scene
    configure_cycles(scene, samples=48)
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 1440
    scene.render.resolution_y = 1080
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.look = 'AgX - Medium High Contrast'
    scene.view_settings.exposure = -0.65

    scene.world = bpy.data.worlds.new("StudioWorld")
    scene.world.use_nodes = True
    background = scene.world.node_tree.nodes.get("Background")
    background.inputs["Color"].default_value = (0.20, 0.24, 0.30, 1.0)
    background.inputs["Strength"].default_value = 0.55

    floor_mat = make_solid_mat("StudioDeck", (0.26, 0.29, 0.33), metallic=0.05, roughness=0.78)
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

    area("Key", (3.0, 4.0, 5.0), (0, 0, 0.9), 650, 3.5, (1.0, 0.94, 0.86))
    area("Fill", (-3.8, 2.0, 2.8), (0, 0, 0.9), 350, 3.0, (0.80, 0.89, 1.0))
    area("Rim", (0.5, -4.0, 4.0), (0, 0, 1.0), 700, 3.0, (0.91, 0.95, 1.0))
    area("LowFill", (0, 1.0, 0.6), (0, 0, 0.65), 40, 1.8, (0.86, 0.91, 1.0))

    camera_data = bpy.data.cameras.new("PreviewCam")
    camera = bpy.data.objects.new("PreviewCam", camera_data)
    scene.collection.objects.link(camera)
    scene.camera = camera
    return scene, camera, camera_data


def render_views():
    os.makedirs(RENDER_DIR, exist_ok=True)
    far = bpy.data.objects.get("SeaGiraffe_Far")
    far.hide_render = True
    far.hide_viewport = True
    scene, camera, camera_data = setup_studio()

    def shoot(name, eye, target, ortho_scale=None, lens=55):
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

    shoot("seagiraffe_1_front34.png", (3.5, 4.5, 2.65), (0, 0, 0.93))
    shoot("seagiraffe_2_rear34.png", (-3.6, -4.5, 2.65), (0, 0, 0.93))
    shoot("seagiraffe_3_ortho_side_elev.png", (5, 0, 1.0), (0, 0, 0.95), ortho_scale=2.85)
    shoot("seagiraffe_4_ortho_front.png", (0, 5, 0.96), (0, 0, 0.96), ortho_scale=2.75)


def build_seagiraffe():
    reset_scene()
    out_dir = os.path.join(BASE_OUT, ASSET)
    tex_dir = os.path.join(out_dir, "textures")
    os.makedirs(out_dir, exist_ok=True)

    paint_paths = generate_surface_maps(tex_dir, "seagiraffe_paint", (0.53, 0.56, 0.55), seed=771)
    radome_paths = generate_surface_maps(tex_dir, "seagiraffe_radome", (0.61, 0.64, 0.60), seed=772, composite=True)
    mats = [
        make_tex_mat("M_SeaGiraffePaint", paint_paths, normal_strength=0.48),
        make_tex_mat("M_SeaGiraffe_Radome", radome_paths, normal_strength=0.22),
        make_solid_mat("M_SeaGiraffe_Gunmetal", (0.32, 0.34, 0.35), metallic=0.80, roughness=0.34),
        make_solid_mat("M_SeaGiraffe_Machined", (0.60, 0.63, 0.65), metallic=0.86, roughness=0.27),
        make_solid_mat("M_SeaGiraffe_Rubber", (0.18, 0.19, 0.18), metallic=0.0, roughness=0.74),
        make_solid_mat("M_SeaGiraffe_Gasket", (0.24, 0.26, 0.25), metallic=0.10, roughness=0.65),
    ]

    root = make_empty("SeaGiraffe", size=0.28)
    rot_node = make_empty("SeaGiraffe_Rot", loc=(0, 0, ROTOR_Z), parent=root, size=0.22)
    rake = math.radians(ARRAY_RAKE_DEG)
    array_loc = (0, 0, ARRAY_CENTER_Z - ROTOR_Z)
    array_rot = (rake, 0, 0)
    rot_matrix = Matrix.Rotation(rake, 3, 'X')

    def array_to_rot(point):
        return rot_matrix @ Vector(point) + Vector(array_loc)

    bm_base = bmesh.new()
    add_cylinder(bm_base, (0, 0, 0), (0, 0, 0.060), 0.40, segs=48, mat_idx=0)
    add_cylinder(bm_base, (0, 0, 0.060), (0, 0, 0.088), 0.36, segs=48, mat_idx=2)
    add_cylinder(bm_base, (0, 0, 0.088), (0, 0, ROTOR_Z), 0.30, r1=0.31, segs=40, mat_idx=0)
    finalize_obj("SeaGiraffe_Base", bm_base, mats, parent=root)

    bm_base_fine = bmesh.new()
    for i in range(16):
        angle = 2 * math.pi * i / 16
        x, y = 0.345 * math.cos(angle), 0.345 * math.sin(angle)
        add_cylinder(bm_base_fine, (x, y, 0.058), (x, y, 0.065), 0.024, segs=20, mat_idx=3)
        add_cylinder(bm_base_fine, (x, y, 0.065), (x, y, 0.084), 0.015, segs=6, mat_idx=2)
    finalize_obj("SeaGiraffe_Fine_BaseFasteners", bm_base_fine, mats, parent=root)

    bm_array = bmesh.new()
    add_loft(bm_array, [(-0.43, 2.02, 0.78, 0.10), (-0.34, 2.12, 0.86, 0.12),
                        (0.10, WIDTH, ARRAY_HEIGHT, 0.13), (0.19, WIDTH, ARRAY_HEIGHT, 0.13)], mat_idx=0)
    add_panel(bm_array, 0, 0.199, 0, 2.115, 0.815, 0.016, 0.090, mat_idx=5)
    add_panel(bm_array, 0, 0.214, 0, 2.075, 0.775, 0.026, 0.080, mat_idx=1)

    add_panel(bm_array, 0, -0.441, 0, 1.92, 0.69, 0.020, 0.075, mat_idx=5)
    add_panel(bm_array, 0, -0.458, 0, 1.80, 0.600, 0.018, 0.055, mat_idx=0)
    for x in (-0.62, 0.62):
        add_handle(bm_array, (x, -0.473, 0), (0, -1, 0),
                   height=0.190, standout=0.044, radius=0.010, mat_idx=0)
    for z in (-0.19, 0.0, 0.19):
        add_cylinder(bm_array, (-0.885, -0.468, z - 0.040), (-0.885, -0.468, z + 0.040),
                     0.016, segs=16, mat_idx=0)
        add_box(bm_array, (-0.865, -0.459, z), (0.065, 0.015, 0.032),
                bevel=0.004, mat_idx=0)
    for z in (-0.18, 0.18):
        add_box(bm_array, (0.875, -0.477, z), (0.040, 0.026, 0.070), bevel=0.006, mat_idx=2)

    for side in (-1, 1):
        add_box(bm_array, (side * 1.073, -0.055, 0), (0.024, 0.44, 0.60), bevel=0.012, mat_idx=5)
        add_box(bm_array, (side * 1.088, -0.055, 0), (0.022, 0.40, 0.56), bevel=0.010, mat_idx=0)
        add_handle(bm_array, (side * 1.105, -0.055, 0.02), (side, 0, 0),
                   height=0.19, standout=0.043, radius=0.010, mat_idx=0)

    for side in (-1, 1):
        cooler_x = side * 0.79
        add_box(bm_array, (cooler_x, -0.035, -0.525), (0.51, 0.42, 0.12), bevel=0.022, mat_idx=0)
        add_box(bm_array, (cooler_x, -0.035, -0.580), (0.48, 0.39, 0.025), bevel=0.006, mat_idx=2)
        for fin in range(13):
            x = cooler_x - 0.224 + fin * 0.448 / 12
            add_box(bm_array, (x, -0.035, -0.590), (0.012, 0.38, 0.090), bevel=0.002, mat_idx=0, segs=1)
        add_cylinder(bm_array, (cooler_x, -0.20, -0.50), (cooler_x, -0.25, -0.50),
                     0.032, segs=16, mat_idx=2)

    add_cylinder(bm_array, (0.40, -0.12, -0.46), (0.40, -0.12, -0.59), 0.13, segs=32, mat_idx=5)
    add_cylinder(bm_array, (0.40, -0.12, -0.58), (0.40, -0.12, -0.625), 0.115, segs=32, mat_idx=0)
    finalize_obj("SeaGiraffe_Array", bm_array, mats, parent=rot_node, loc=array_loc, rot=array_rot)

    bm_array_fine = bmesh.new()
    for x, z in [(x, z) for x in (-0.78, -0.26, 0.26, 0.78) for z in (-0.245, 0.245)]:
        add_cylinder(bm_array_fine, (x, -0.469, z), (x, -0.477, z), 0.009, segs=6, mat_idx=3)
    for i in range(8):
        angle = 2 * math.pi * i / 8
        x = 0.40 + 0.098 * math.cos(angle)
        y = -0.12 + 0.098 * math.sin(angle)
        add_cylinder(bm_array_fine, (x, y, -0.620), (x, y, -0.632), 0.008, segs=6, mat_idx=3)
    finalize_obj("SeaGiraffe_Fine_ArrayFasteners", bm_array_fine, mats,
                 parent=rot_node, loc=array_loc, rot=array_rot)

    bm_mech = bmesh.new()
    add_cylinder(bm_mech, (0, 0, 0), (0, 0, 0.075), 0.34, segs=48, mat_idx=2)
    add_cylinder(bm_mech, (0, 0, 0.075), (0, 0, 0.110), 0.39, segs=48, mat_idx=0)
    add_cylinder(bm_mech, (0, 0, 0.110), (0, 0, 0.50), 0.37, r1=0.25, segs=48, mat_idx=0)
    add_cylinder(bm_mech, (0, 0, 0.49), (0, 0, 0.68), 0.25, r1=0.24, segs=40, mat_idx=0)
    add_cylinder(bm_mech, (0, 0, 0.105), (0, 0, 0.128), 0.39, segs=48, mat_idx=3)
    add_box(bm_mech, (0, 0.085, 0.665), (0.55, 0.42, 0.105), bevel=0.024, mat_idx=0)
    for i in range(20):
        add_radial_gusset(bm_mech, 2 * math.pi * i / 20, 0.375, 0.255, 0.13, 0.50, thickness=0.024, mat_idx=0)

    add_cylinder(bm_mech, (0, 0.270, 0.315), (0, 0.348, 0.315), 0.135, segs=32, mat_idx=5)
    add_cylinder(bm_mech, (0, 0.342, 0.315), (0, 0.372, 0.315), 0.119, segs=32, mat_idx=0)

    for side in (-1, 1):
        rear = array_to_rot((side * 0.91, -0.30, -0.36))
        front = array_to_rot((side * 0.91, 0.08, -0.36))
        saddle = Vector((side * 0.23, -0.025, 0.54))
        add_beam(bm_mech, rear, saddle, width=0.047, depth=0.035, mat_idx=0)
        add_beam(bm_mech, saddle, front, width=0.047, depth=0.035, mat_idx=0)
        add_beam(bm_mech, rear, front, width=0.038, mat_idx=0)
        for point in (rear, front):
            add_box(bm_mech, point, (0.11, 0.065, 0.065), bevel=0.008, mat_idx=0, rot_euler=array_rot)
    add_beam(bm_mech, array_to_rot((-0.91, -0.30, -0.36)),
             array_to_rot((0.91, -0.30, -0.36)), width=0.040, mat_idx=0)

    duct_start = array_to_rot((-0.79, 0.10, -0.64))
    duct_end = Vector((-0.20, 0.12, 0.34))
    duct_points = bezier_points(duct_start, (-0.72, 0.33, 0.47), (-0.44, 0.33, 0.25), duct_end, samples=24)
    add_tube_path(bm_mech, duct_points, radius=0.090, segs=16, mat_idx=4)
    add_cylinder(bm_mech, duct_start, duct_start + (duct_points[1] - duct_start).normalized() * 0.040,
                 0.103, segs=24, mat_idx=2)
    add_cylinder(bm_mech, duct_end - (duct_points[-1] - duct_points[-2]).normalized() * 0.035,
                 duct_end, 0.102, segs=24, mat_idx=2)

    cable_start = array_to_rot((0.79, -0.20, -0.52))
    for offset in (0.0, 0.026):
        points = bezier_points(cable_start + Vector((offset, 0, 0)),
                               (0.68 + offset, -0.37, 0.52),
                               (0.33 + offset, -0.28, 0.34),
                               (0.22 + offset, -0.07, 0.43), samples=24)
        add_tube_path(bm_mech, points, radius=0.014, segs=10, mat_idx=4)
    finalize_obj("SeaGiraffe_Mechanical", bm_mech, mats, parent=rot_node)

    bm_mech_fine = bmesh.new()
    for i in range(8):
        angle = 2 * math.pi * i / 8
        x, z = 0.103 * math.cos(angle), 0.315 + 0.103 * math.sin(angle)
        add_cylinder(bm_mech_fine, (x, 0.370, z), (x, 0.381, z), 0.009, segs=6, mat_idx=3)
    finalize_obj("SeaGiraffe_Fine_ServiceFasteners", bm_mech_fine, mats, parent=rot_node)

    muzzle_loc = array_to_rot((0, 0.34, 0))
    make_empty("SeaGiraffe_Muzzle_01", loc=muzzle_loc, rot=array_rot, parent=rot_node, size=0.10)

    bm_far = bmesh.new()
    add_cylinder(bm_far, (0, 0, 0), (0, 0, 0.10), 0.40, segs=12, mat_idx=0)
    add_cylinder(bm_far, (0, 0, 0.10), (0, 0, 0.91), 0.37, r1=0.24, segs=12, mat_idx=0)
    start_verts = set(bm_far.verts)
    add_loft(bm_far, [(-0.40, 2.04, 0.80, 0.10), (0.19, WIDTH, ARRAY_HEIGHT, 0.13)], mat_idx=0, front_mat=1)
    transform = Matrix.Translation(Vector((0, 0, ARRAY_CENTER_Z))) @ rot_matrix.to_4x4()
    for vert in set(bm_far.verts) - start_verts:
        vert.co = transform @ vert.co
    finalize_obj("SeaGiraffe_Far", bm_far, mats, parent=root)

    bpy.context.view_layer.update()
    lod0 = [obj for obj in bpy.data.objects if obj.type == 'MESH' and obj.name != "SeaGiraffe_Far"]
    far = bpy.data.objects["SeaGiraffe_Far"]
    bounds = [obj.matrix_world @ Vector(corner) for obj in lod0 for corner in obj.bound_box]
    mins = [min(v[i] for v in bounds) for i in range(3)]
    maxs = [max(v[i] for v in bounds) for i in range(3)]
    print(f"[SeaGiraffe] LOD0 triangles: {triangle_count(lod0)}")
    print(f"[SeaGiraffe] Far triangles: {triangle_count([far])}")
    print(f"[SeaGiraffe] Bounds min={tuple(round(v, 3) for v in mins)} max={tuple(round(v, 3) for v in maxs)}")
    print(f"[SeaGiraffe] Dimensions={tuple(round(maxs[i] - mins[i], 3) for i in range(3))}")

    export_asset(out_dir, tex_dir)
    render_views()
    print(f"[SeaGiraffe] COMPLETE: {os.path.join(out_dir, 'seagiraffe.gltf')}")


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--only", default=ASSET)
    args = parser.parse_args(argv)
    selected = {item.strip().lower() for item in args.only.split(',') if item.strip()}
    if ASSET in selected:
        build_seagiraffe()
    else:
        print(f"No Sea Giraffe asset selected by --only {args.only}")


if __name__ == "__main__":
    main()
