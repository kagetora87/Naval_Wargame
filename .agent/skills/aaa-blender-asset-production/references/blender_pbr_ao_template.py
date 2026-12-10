r"""
Reusable AAA Blender 5.2 Helper Library for Naval Wargame Asset Production.
Copy or import these helpers into any tools/blender/<category>/build_<asset>.py script.

Includes:
  - Unified sRGB -> Linear color calibration (srgb_to_lin, srgb_rgba)
  - NumPy-only PNG texture saver (no PIL required in Blender 5.2 embedded Python)
  - Procedural weathered PLAN/USN naval paint & readable satin gunmetal PBR generator
  - Asymmetric non-mirrored box UV projection (zero X=0 Rorschach mirroring)
  - BMesh modeling primitives (beveled box, cylinder, real hollow tube, torus, Bezier pipe, spoked wheel)
  - Cycles GPU 3D UV2 AO baker wired to glTF Material Output -> Occlusion (ModelRig.cs AOOnUV2 standard)
  - Clean glTF 2.0 separate exporter + 4-view studio & orthographic sweep renderer
"""

import os
import math
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler


# ==============================================================================
#  1. COLOR & TEXTURE UTILITIES
# ==============================================================================

def srgb_to_lin(c):
    if c <= 0.04045:
        return c / 12.92
    return ((c + 0.055) / 1.055) ** 2.4


def srgb_rgba(r, g, b, a=1.0):
    return (srgb_to_lin(r), srgb_to_lin(g), srgb_to_lin(b), a)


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
    nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True) + 1e-8
    return nrm * 0.5 + 0.5


def generate_naval_pbr_textures(tex_dir, prefix, base_srgb=(0.65, 0.67, 0.70), seed_base=100, rust_strength=0.14):
    """Generates clean 1024x1024 weathered naval paint + satin machined gunmetal PBR maps."""
    os.makedirs(tex_dir, exist_ok=True)
    S = 1024

    nc = value_noise_2d(S, S, 160, seed=seed_base + 1)
    nm = value_noise_2d(S, S, 48, seed=seed_base + 2)
    nf = value_noise_2d(S, S, 8, seed=seed_base + 3)
    nr = value_noise_2d(S, S, 12, seed=seed_base + 4)
    streak_v = (0.30 * nr + 0.28 * np.roll(nr, 14, axis=0) +
                0.24 * np.roll(nr, 32, axis=0) + 0.18 * np.roll(nr, 58, axis=0))

    alb = np.ones((S, S, 3), dtype=np.float32) * np.array(base_srgb, dtype=np.float32)
    alb += (nc[:, :, None] - 0.5) * 0.045 + (nm[:, :, None] - 0.5) * 0.020 + (nf[:, :, None] - 0.5) * 0.008

    grime = np.clip(streak_v - 0.55, 0.0, 1.0)[:, :, None]
    alb -= grime * np.array([0.085, 0.088, 0.095], dtype=np.float32)

    # Sparse vertical rust streaks only (never cow-spot blotches)
    rm = np.clip((streak_v - 0.72) * 3.2, 0.0, 1.0) * rust_strength * np.clip((nc - 0.55) * 3.0, 0.0, 1.0)
    alb = alb * (1.0 - rm[:, :, None]) + np.array([0.48, 0.29, 0.17], dtype=np.float32) * rm[:, :, None]

    height = np.ones((S, S), dtype=np.float32) * 0.5 + (nm - 0.5) * 0.016 + (nf - 0.5) * 0.009
    ao = np.ones((S, S), dtype=np.float32) * (0.98 + (nc - 0.5) * 0.04) - grime[:, :, 0] * 0.12
    rough = np.ones((S, S), dtype=np.float32) * 0.44 + (nc - 0.5) * 0.14 + grime[:, :, 0] * 0.18 + rm * 0.25
    metal = np.ones((S, S), dtype=np.float32) * 0.10 * (1.0 - rm)

    for pos in (0, 512):
        height[:, pos:pos + 2] -= 0.10
        ao[:, pos:pos + 4] *= 0.82
        alb[:, pos:pos + 2] *= 0.91
        height[pos:pos + 2, :] -= 0.10
        ao[pos:pos + 4, :] *= 0.82
        alb[pos:pos + 2, :] *= 0.91

    p_paint = (
        os.path.join(tex_dir, f"{prefix}_paint_albedo.png"),
        os.path.join(tex_dir, f"{prefix}_paint_normal.png"),
        os.path.join(tex_dir, f"{prefix}_paint_orm.png"),
    )
    save_np_png(alb, p_paint[0], True)
    save_np_png(height_to_normal(height, 1.6), p_paint[1], False)
    save_np_png(np.stack([np.clip(ao, 0, 1), np.clip(rough, 0.20, 0.92), np.clip(metal, 0, 1)], axis=-1), p_paint[2], False)

    # Readable satin dark gunmetal (never pitch-black)
    gm_c = value_noise_2d(S, S, 96, seed=seed_base + 11)
    gm_f = value_noise_2d(S, S, 8, seed=seed_base + 12)
    gm_lathe = np.sin(np.linspace(0, 220 * math.pi, S, dtype=np.float32))[:, None] * 0.010
    gm_alb = np.ones((S, S, 3), dtype=np.float32) * np.array([0.32, 0.34, 0.36], dtype=np.float32)
    gm_alb += (gm_c[:, :, None] - 0.5) * 0.045 + (gm_f[:, :, None] - 0.5) * 0.018
    gm_h = np.ones((S, S), dtype=np.float32) * 0.5 + gm_lathe + (gm_f - 0.5) * 0.012
    gm_orm = np.stack([
        np.clip(0.96 + (gm_c - 0.5) * 0.05, 0, 1),
        np.clip(0.34 + (gm_c - 0.5) * 0.14, 0.16, 0.72),
        np.ones((S, S), dtype=np.float32) * 0.80,
    ], axis=-1)

    p_gm = (
        os.path.join(tex_dir, f"{prefix}_gunmetal_albedo.png"),
        os.path.join(tex_dir, f"{prefix}_gunmetal_normal.png"),
        os.path.join(tex_dir, f"{prefix}_gunmetal_orm.png"),
    )
    save_np_png(gm_alb, p_gm[0], True)
    save_np_png(height_to_normal(gm_h, 1.5), p_gm[1], False)
    save_np_png(gm_orm, p_gm[2], False)
    return {"paint": p_paint, "gunmetal": p_gm}


def make_pbr_mat(name, alb_path, nrm_path, orm_path):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    uv1 = nt.nodes.new("ShaderNodeUVMap")
    uv1.uv_map = "UVMap"

    tex_alb = nt.nodes.new("ShaderNodeTexImage")
    tex_alb.image = bpy.data.images.load(alb_path, check_existing=True)
    tex_alb.image.colorspace_settings.name = 'sRGB'
    nt.links.new(uv1.outputs["UV"], tex_alb.inputs["Vector"])
    nt.links.new(tex_alb.outputs["Color"], bsdf.inputs["Base Color"])

    tex_orm = nt.nodes.new("ShaderNodeTexImage")
    tex_orm.image = bpy.data.images.load(orm_path, check_existing=True)
    tex_orm.image.colorspace_settings.name = 'Non-Color'
    nt.links.new(uv1.outputs["UV"], tex_orm.inputs["Vector"])
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(tex_orm.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])

    tex_nrm = nt.nodes.new("ShaderNodeTexImage")
    tex_nrm.image = bpy.data.images.load(nrm_path, check_existing=True)
    tex_nrm.image.colorspace_settings.name = 'Non-Color'
    nt.links.new(uv1.outputs["UV"], tex_nrm.inputs["Vector"])
    nrm_node = nt.nodes.new("ShaderNodeNormalMap")
    nrm_node.uv_map = "UVMap"
    nrm_node.inputs["Strength"].default_value = 0.75
    nt.links.new(tex_nrm.outputs["Color"], nrm_node.inputs["Color"])
    nt.links.new(nrm_node.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def make_solid_mat(name, srgb_col, metallic=0.0, roughness=0.5):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = srgb_rgba(*srgb_col)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    return mat


# ==============================================================================
#  2. ASYMMETRIC UV, MESH FINALIZER & CYCLES 3D UV2 AO BAKE
# ==============================================================================

def apply_box_uv(bm, scale=0.45):
    """Non-mirrored world-box UV projection (prevents X=0 Rorschach mirroring)."""
    uv_layer = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in f.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                u, v = (co.x + 1.37) * scale, (co.y + 0.83) * scale
            elif ax >= ay and ax >= az:
                u_off = 0.41 if n.x >= 0 else 1.73
                u, v = (co.y + u_off) * scale, (co.z + 0.19) * scale
            else:
                u_off = 0.67 if n.y >= 0 else 1.91
                u, v = (co.x + u_off) * scale, (co.z + 0.29) * scale
            loop[uv_layer].uv = (u, v)


def finalize_bmesh_object(name, bm, mat, parent=None, loc=(0, 0, 0), smooth_angle_deg=35.0, uv_scale=0.45):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_box_uv(bm, scale=uv_scale)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()

    mesh.polygons.foreach_set("use_smooth", [True] * len(mesh.polygons))
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    obj.location = Vector(loc)
    if parent is not None:
        obj.parent = parent
    if mat is not None:
        obj.data.materials.append(mat)

    if smooth_angle_deg is not None and smooth_angle_deg < 179.0:
        mod = obj.modifiers.new("AutoSmooth", 'EDGE_SPLIT')
        mod.split_angle = math.radians(smooth_angle_deg)
        mod.use_edge_angle = True
        mod.use_edge_sharp = False
    return obj


def wire_uv2_ao_to_material(mat, ao_img):
    """Wires Cycles baked UV2 AO image into glTF Material Output -> Occlusion (matches ModelRig.cs AOOnUV2)."""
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
    nt.links.new(uv2.outputs["UV"], ao_node.inputs["Vector"])

    sep2 = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(ao_node.outputs["Color"], sep2.inputs["Color"])

    grp = bpy.data.node_groups.get("glTF Material Output")
    if grp is None:
        grp = bpy.data.node_groups.new("glTF Material Output", "ShaderNodeTree")
        grp.interface.new_socket(name="Occlusion", in_out='INPUT', socket_type='NodeSocketFloat')
    gltf_occ = nt.nodes.new("ShaderNodeGroup")
    gltf_occ.node_tree = grp
    nt.links.new(sep2.outputs["Red"], gltf_occ.inputs["Occlusion"])
    nt.nodes.active = ao_node


def bake_uv2_ao(tex_dir, prefix, ao_size=1024, samples=32, distance=1.6):
    """Packs non-overlapping UV2 atlas across all LOD0 meshes and bakes Cycles 3D crevice AO."""
    meshes = [o for o in bpy.data.objects if o.type == 'MESH' and not o.name.endswith("_Far") and len(o.data.polygons) > 0]
    if not meshes:
        return

    ao_path = os.path.join(tex_dir, f"{prefix}_ao.png")
    ao_img = bpy.data.images.new(f"{prefix}_ao", width=ao_size, height=ao_size)
    ao_img.colorspace_settings.name = 'Non-Color'
    ao_img.generated_color = (1.0, 1.0, 1.0, 1.0)

    wired = set()
    for ob in meshes:
        for mat in ob.data.materials:
            if mat is not None and mat not in wired:
                wire_uv2_ao_to_material(mat, ao_img)
                wired.add(mat)

    for ob in meshes:
        me = ob.data
        if "UVMap" not in me.uv_layers:
            me.uv_layers.new(name="UVMap")
        if "UV2" not in me.uv_layers:
            me.uv_layers.new(name="UV2")
        me.uv_layers.active = me.uv_layers["UV2"]

    bpy.ops.object.select_all(action='DESELECT')
    for ob in meshes:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(52.0), island_margin=0.002, area_weight=0.0, scale_to_bounds=False)
    bpy.ops.uv.pack_islands(margin=0.002, rotate=True)
    bpy.ops.object.mode_set(mode='OBJECT')

    for ob in meshes:
        ob.data.uv_layers.active = ob.data.uv_layers["UVMap"]
        ob.data.uv_layers["UVMap"].active_render = True

    far_objs = [o for o in bpy.data.objects if o.name.endswith("_Far")]
    for f in far_objs:
        f.hide_render = True
        f.hide_viewport = True

    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'
    sc.cycles.samples = samples
    sc.cycles.use_denoising = False
    try:
        prefs = bpy.context.preferences.addons['cycles'].preferences
        for dt in ('OPTIX', 'CUDA', 'HIP'):
            try:
                prefs.compute_device_type = dt
                prefs.get_devices()
                if any(d.type == dt for d in prefs.devices):
                    for d in prefs.devices:
                        d.use = (d.type == dt)
                    sc.cycles.device = 'GPU'
                    break
            except TypeError:
                pass
    except Exception:
        pass

    sc.world = sc.world or bpy.data.worlds.new("BakeWorld")
    sc.world.light_settings.distance = distance
    sc.render.bake.margin = 4

    bpy.ops.object.select_all(action='DESELECT')
    for ob in meshes:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    bpy.ops.object.bake(type='AO', uv_layer="UV2", use_clear=True, margin=4)

    px = np.array(ao_img.pixels[:], dtype=np.float32).reshape(-1, 4)
    px[:, :3] = 0.32 + 0.68 * px[:, :3]
    ao_img.pixels.foreach_set(px.ravel())
    ao_img.update()
    ao_img.filepath_raw = ao_path
    ao_img.file_format = 'PNG'
    ao_img.save()

    for f in far_objs:
        f.hide_viewport = False
        f.hide_render = False


# ==============================================================================
#  3. GLTF EXPORT & 4-VIEW VERIFICATION RENDERING (3/4 + ORTHO SWEEP)
# ==============================================================================

def export_gltf_with_ao(gltf_path, ao_size=1024, ao_samples=32):
    os.makedirs(os.path.dirname(gltf_path), exist_ok=True)
    prefix = os.path.splitext(os.path.basename(gltf_path))[0]
    tex_dir = os.path.join(os.path.dirname(gltf_path), "textures")
    bake_uv2_ao(tex_dir, prefix, ao_size=ao_size, samples=ao_samples)

    bpy.ops.export_scene.gltf(
        filepath=gltf_path,
        export_format='GLTF_SEPARATE',
        export_texcoords=True,
        export_normals=True,
        export_materials='EXPORT',
        export_apply=True,
        export_yup=True,
        export_extras=True,
        export_texture_dir='textures',
    )


def render_4view_verification(render_dir, prefix, elev_node=None, elev_deg=30.0, radius=2.5, center=(0, 0, 1.0)):
    """Renders Front 3/4, Rear 3/4, Ortho Side (elevated sweep), and Ortho Front with uncropped framing."""
    os.makedirs(render_dir, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 900
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.look = 'AgX - Base Contrast'
    scene.view_settings.exposure = 0.08

    world = bpy.data.worlds.new("StudioWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.16, 0.18, 0.21, 1.0)
    bg.inputs["Strength"].default_value = 0.85

    for name, ltype, loc, rot_deg, energy, col, sz in [
        ("KeySun", 'SUN', (6, 8, 10), (50, 0, -145), 3.8, (1.0, 0.98, 0.94), 3.0),
        ("FillSky", 'AREA', (-6, 5, 5), (60, 0, -45), 165.0, (0.78, 0.88, 1.0), 6.5),
        ("RimLight", 'AREA', (3, -7, 4), (72, 0, 20), 125.0, (0.96, 0.97, 1.0), 5.5),
    ]:
        ld = bpy.data.lights.new(name, type=ltype)
        ld.energy, ld.color = energy, col
        if ltype == 'AREA':
            ld.size = sz
        lo = bpy.data.objects.new(name, ld)
        scene.collection.objects.link(lo)
        lo.location = Vector(loc)
        lo.rotation_euler = Euler([math.radians(a) for a in rot_deg], 'XYZ')

    for f in [o for o in bpy.data.objects if o.name.endswith("_Far")]:
        f.hide_render = True

    cam = bpy.data.objects.new("PreviewCam", bpy.data.cameras.new("PreviewCam"))
    scene.collection.objects.link(cam)
    scene.camera = cam

    def aim(eye, target, ortho=False, ortho_scale=3.0, lens=50.0):
        cam.location = Vector(eye)
        cam.rotation_euler = (Vector(target) - Vector(eye)).to_track_quat('-Z', 'Y').to_euler()
        cam.data.type = 'ORTHO' if ortho else 'PERSP'
        if ortho:
            cam.data.ortho_scale = ortho_scale
        else:
            cam.data.lens = lens

    cx, cy, cz = center
    if elev_node is not None:
        elev_node.rotation_euler = Euler((0.0, 0.0, 0.0), 'XYZ')
    aim((cx + radius * 1.18, cy + radius * 1.38, cz + radius * 0.50), (cx, cy, cz))
    scene.render.filepath = os.path.join(render_dir, f"{prefix}_1_front34.png")
    bpy.ops.render.render(write_still=True)

    aim((cx - radius * 1.18, cy - radius * 1.38, cz + radius * 0.52), (cx, cy, cz))
    scene.render.filepath = os.path.join(render_dir, f"{prefix}_2_rear34.png")
    bpy.ops.render.render(write_still=True)

    if elev_node is not None:
        elev_node.rotation_euler = Euler((math.radians(elev_deg), 0.0, 0.0), 'XYZ')
    aim((cx + radius * 2.5, cy, cz + 0.10), (cx, cy, cz + 0.10), ortho=True, ortho_scale=radius * 1.65)
    scene.render.filepath = os.path.join(render_dir, f"{prefix}_3_ortho_side_elev.png")
    bpy.ops.render.render(write_still=True)

    if elev_node is not None:
        elev_node.rotation_euler = Euler((0.0, 0.0, 0.0), 'XYZ')
    aim((cx, cy + radius * 2.5, cz), (cx, cy, cz), ortho=True, ortho_scale=radius * 1.48)
    scene.render.filepath = os.path.join(render_dir, f"{prefix}_4_ortho_front.png")
    bpy.ops.render.render(write_still=True)
