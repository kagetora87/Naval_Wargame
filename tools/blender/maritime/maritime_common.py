"""Shared procedural PBR textures, bmesh builders, and Cycles ocean studio setup for
Sea-Surface & Coastal Edge Prop Pack (tools/blender/maritime/).
"""
import os
import math
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

REPO_ROOT = r"D:\Naval Wargame"
OUT_DIR = os.path.join(REPO_ROOT, "assets", "props", "maritime")
TEX_DIR = os.path.join(OUT_DIR, "textures")
ARTIFACT_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"


def _fbm(h, w, freqs=(4, 12, 32, 96), weights=(0.38, 0.28, 0.20, 0.14), seed=801):
    rng = np.random.default_rng(seed)
    out = np.zeros((h, w), dtype=np.float32)
    yy = np.linspace(0, 1, h, endpoint=False)[:, None]
    xx = np.linspace(0, 1, w, endpoint=False)[None, :]
    for freq, wt in zip(freqs, weights):
        grid = rng.random((freq, freq), dtype=np.float32)
        fy = (yy * freq) % freq
        fx = (xx * freq) % freq
        iy = np.floor(fy).astype(np.int32)
        ix = np.floor(fx).astype(np.int32)
        ty = fy - iy
        tx = fx - ix
        sy = ty * ty * (3 - 2 * ty)
        sx = tx * tx * (3 - 2 * tx)
        iy1 = (iy + 1) % freq
        ix1 = (ix + 1) % freq
        c00 = grid[iy, ix]
        c10 = grid[iy, ix1]
        c01 = grid[iy1, ix]
        c11 = grid[iy1, ix1]
        out += ((c00 * (1 - sx) + c10 * sx) * (1 - sy) + (c01 * (1 - sx) + c11 * sx) * sy) * wt
    return np.clip(out, 0.0, 1.0)


def _save_png(path, arr_rgb):
    h, w, ch = arr_rgb.shape
    img = bpy.data.images.new(os.path.basename(path), width=w, height=h, alpha=(ch == 4))
    rgba = np.ones((h, w, 4), dtype=np.float32)
    rgba[:, :, :ch] = np.clip(arr_rgb, 0.0, 1.0)
    img.pixels.foreach_set(rgba.ravel())
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()
    bpy.data.images.remove(img)


def _height_to_normal(height, strength=2.8):
    dx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * strength
    dy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * strength
    nx = -dx
    ny = -dy
    nz = np.ones_like(height)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    return np.stack([nx * inv * 0.5 + 0.5, ny * inv * 0.5 + 0.5, nz * inv * 0.5 + 0.5], axis=-1)


def ensure_maritime_textures(force=False):
    os.makedirs(TEX_DIR, exist_ok=True)
    specs = [
        ("concrete_sea", 512, 801),
        ("rock_rubble", 512, 802),
        ("steel_weathered", 512, 803),
        ("plaster_white", 512, 804),
        ("mine_iron", 512, 805),
        ("rubble_scorched", 512, 806),
    ]
    paths = {}
    for name, sz, seed in specs:
        p_alb = os.path.join(TEX_DIR, f"{name}_albedo.png")
        p_nrm = os.path.join(TEX_DIR, f"{name}_normal.png")
        p_orm = os.path.join(TEX_DIR, f"{name}_orm.png")
        paths[name] = (p_alb, p_nrm, p_orm)
        if not force and os.path.exists(p_alb) and os.path.exists(p_nrm) and os.path.exists(p_orm):
            continue

        n1 = _fbm(sz, sz, (4, 12, 36, 96), (0.35, 0.30, 0.20, 0.15), seed=seed)
        n2 = _fbm(sz, sz, (16, 48, 128), (0.40, 0.35, 0.25), seed=seed + 41)

        if name == "concrete_sea":
            # Salt-weathered marine concrete for breakwater crowns, tetrapods & lighthouse plinths
            algae = np.clip((n1 - 0.58) * 1.8, 0.0, 0.40)
            v = 0.54 + (n1 - 0.5) * 0.14 + (n2 - 0.5) * 0.08
            alb = np.stack([v * (1.0 - algae * 0.30), v * (0.99 + algae * 0.06), v * (0.95 - algae * 0.22)], axis=-1)
            h_map = n1 * 0.45 + n2 * 0.55
            rough = np.clip(0.84 + (n2 - 0.5) * 0.16, 0.65, 0.96)
            metal = np.zeros_like(rough)
            ao = np.clip(0.86 + (n2 - 0.5) * 0.22, 0.48, 1.0)
            nrm = _height_to_normal(h_map, 3.0)

        elif name == "rock_rubble":
            # Coarse coastal quarry basalt/granite armor stone
            v = 0.28 + (n1 - 0.5) * 0.16 + (n2 - 0.5) * 0.10
            alb = np.stack([v * 1.02, v * 0.98, v * 0.92], axis=-1)
            h_map = n1 * 0.6 + n2 * 0.4
            rough = np.clip(0.88 + (n2 - 0.5) * 0.14, 0.70, 0.98)
            metal = np.zeros_like(rough)
            ao = np.clip(0.76 + (n1 - 0.5) * 0.32, 0.38, 1.0)
            nrm = _height_to_normal(h_map, 4.2)

        elif name == "steel_weathered":
            # Salt-streaked dark marine structural steel (barge deck, platform jacket, buoys)
            rust = np.clip((n1 - 0.58) * 2.2, 0.0, 0.52)
            v = 0.24 + (n2 - 0.5) * 0.07
            r = v * 0.94 * (1.0 - rust) + 0.38 * rust
            g = v * 0.98 * (1.0 - rust) + 0.19 * rust
            b = v * 1.04 * (1.0 - rust) + 0.12 * rust
            alb = np.stack([r, g, b], axis=-1)
            h_map = n1 * 0.35 + n2 * 0.65
            rough = np.clip(0.46 + rust * 0.38, 0.30, 0.88)
            metal = np.clip(0.74 * (1.0 - rust * 0.65), 0.18, 0.80)
            ao = np.clip(0.88 + (n2 - 0.5) * 0.18, 0.56, 1.0)
            nrm = _height_to_normal(h_map, 2.2)

        elif name == "plaster_white":
            # Sun-bleached coastal lighthouse whitewash with subtle salt/rain weathering
            v = 0.84 + (n1 - 0.5) * 0.09 + (n2 - 0.5) * 0.05
            alb = np.stack([v * 1.00, v * 0.99, v * 0.96], axis=-1)
            h_map = n1 * 0.4 + n2 * 0.6
            rough = np.clip(0.80 + (n2 - 0.5) * 0.14, 0.64, 0.94)
            metal = np.zeros_like(rough)
            ao = np.clip(0.90 + (n2 - 0.5) * 0.14, 0.64, 1.0)
            nrm = _height_to_normal(h_map, 2.0)

        elif name == "mine_iron":
            # Heavy pitted dark cast-iron sea mine shell with subtle marine corrosion & barnacle crust
            rust = np.clip((n1 - 0.56) * 2.4, 0.0, 0.45)
            v = 0.16 + (n2 - 0.5) * 0.06
            r = v * (1.0 - rust) + 0.30 * rust
            g = v * (1.0 - rust) + 0.17 * rust
            b = v * 1.04 * (1.0 - rust) + 0.11 * rust
            alb = np.stack([r, g, b], axis=-1)
            h_map = n1 * 0.4 + n2 * 0.6
            rough = np.clip(0.56 + rust * 0.30, 0.36, 0.90)
            metal = np.clip(0.68 * (1.0 - rust * 0.60), 0.22, 0.74)
            ao = np.clip(0.84 + (n2 - 0.5) * 0.22, 0.48, 1.0)
            nrm = _height_to_normal(h_map, 3.0)

        else:  # rubble_scorched
            v = 0.18 + n1 * 0.12 + (n2 - 0.5) * 0.08
            alb = np.stack([v * 1.05, v * 0.96, v * 0.88], axis=-1)
            h_map = n1 * 0.5 + n2 * 0.5
            rough = np.clip(0.92 + (n2 - 0.5) * 0.1, 0.80, 1.0)
            metal = np.zeros_like(rough)
            ao = np.clip(0.75 + (n1 - 0.5) * 0.3, 0.40, 1.0)
            nrm = _height_to_normal(h_map, 4.0)

        orm = np.stack([ao, rough, metal], axis=-1)
        _save_png(p_alb, alb)
        _save_png(p_nrm, nrm)
        _save_png(p_orm, orm)
    return paths


def _make_pbr_mat(name, tex_tuple=None, base_color=(0.5, 0.5, 0.5, 1.0), metallic=0.0, roughness=0.5,
                  emission_color=None, emission_strength=0.0, transmission=0.0):
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    if tex_tuple is not None:
        p_alb, p_nrm, p_orm = tex_tuple
        tc = nt.nodes.new("ShaderNodeTexCoord")

        t_alb = nt.nodes.new("ShaderNodeTexImage")
        t_alb.image = bpy.data.images.load(p_alb, check_existing=True)
        nt.links.new(tc.outputs["UV"], t_alb.inputs["Vector"])
        nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])

        t_nrm = nt.nodes.new("ShaderNodeTexImage")
        t_nrm.image = bpy.data.images.load(p_nrm, check_existing=True)
        t_nrm.image.colorspace_settings.name = 'Non-Color'
        nt.links.new(tc.outputs["UV"], t_nrm.inputs["Vector"])
        nmap = nt.nodes.new("ShaderNodeNormalMap")
        nmap.inputs["Strength"].default_value = 0.85
        nt.links.new(t_nrm.outputs["Color"], nmap.inputs["Color"])
        nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])

        t_orm = nt.nodes.new("ShaderNodeTexImage")
        t_orm.image = bpy.data.images.load(p_orm, check_existing=True)
        t_orm.image.colorspace_settings.name = 'Non-Color'
        nt.links.new(tc.outputs["UV"], t_orm.inputs["Vector"])
        sep = nt.nodes.new("ShaderNodeSeparateColor")
        nt.links.new(t_orm.outputs["Color"], sep.inputs["Color"])
        nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
        nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])
    else:
        bsdf.inputs["Base Color"].default_value = base_color
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness

    if transmission > 0.0 and "Transmission Weight" in bsdf.inputs:
        bsdf.inputs["Transmission Weight"].default_value = transmission
    if emission_color is not None and emission_strength > 0:
        bsdf.inputs["Emission Color"].default_value = emission_color
        bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def get_maritime_materials(force_textures=False):
    tp = ensure_maritime_textures(force=force_textures)
    return {
        "concrete_sea": _make_pbr_mat("Mat_Maritime_Concrete", tp["concrete_sea"]),
        "rock_rubble": _make_pbr_mat("Mat_Breakwater_Rock", tp["rock_rubble"]),
        "steel_weathered": _make_pbr_mat("Mat_Steel_Weathered", tp["steel_weathered"]),
        "plaster_white": _make_pbr_mat("Mat_Lighthouse_White", tp["plaster_white"]),
        "mine_iron": _make_pbr_mat("Mat_Mine_CastIron", tp["mine_iron"]),
        "rubble": _make_pbr_mat("Mat_Rubble_Scorched", tp["rubble_scorched"]),
        "buoy_red": _make_pbr_mat("Mat_Buoy_Red", base_color=(0.74, 0.09, 0.07, 1.0), metallic=0.25, roughness=0.38),
        "buoy_green": _make_pbr_mat("Mat_Buoy_Green", base_color=(0.07, 0.44, 0.16, 1.0), metallic=0.25, roughness=0.38),
        "buoy_yellow": _make_pbr_mat("Mat_Buoy_Yellow", base_color=(0.88, 0.66, 0.05, 1.0), metallic=0.22, roughness=0.38),
        "hull_oxide": _make_pbr_mat("Mat_Hull_OxideRed", base_color=(0.46, 0.11, 0.09, 1.0), metallic=0.18, roughness=0.56),
        "hull_black": _make_pbr_mat("Mat_Hull_Black", base_color=(0.09, 0.10, 0.11, 1.0), metallic=0.32, roughness=0.48),
        "steel_dark": _make_pbr_mat("Mat_Steel_Dark", base_color=(0.15, 0.16, 0.18, 1.0), metallic=0.76, roughness=0.44),
        "steel_galv": _make_pbr_mat("Mat_Steel_Galv", base_color=(0.58, 0.60, 0.62, 1.0), metallic=0.80, roughness=0.36),
        "steel_grey": _make_pbr_mat("Mat_Platform_Grey", base_color=(0.36, 0.40, 0.44, 1.0), metallic=0.52, roughness=0.46),
        "solar_blue": _make_pbr_mat("Mat_Solar_Panel", base_color=(0.04, 0.09, 0.24, 1.0), metallic=0.30, roughness=0.14),
        "rubber_black": _make_pbr_mat("Mat_Rubber_Black", base_color=(0.06, 0.065, 0.07, 1.0), metallic=0.0, roughness=0.76),
        "safety_orange": _make_pbr_mat("Mat_Safety_Orange", base_color=(0.94, 0.26, 0.04, 1.0), metallic=0.05, roughness=0.52),
        "helideck_green": _make_pbr_mat("Mat_Helideck_Green", base_color=(0.14, 0.34, 0.20, 1.0), metallic=0.05, roughness=0.78),
        "white_paint": _make_pbr_mat("Mat_White_Paint", base_color=(0.88, 0.88, 0.86, 1.0), metallic=0.05, roughness=0.45),
        "brass": _make_pbr_mat("Mat_Brass", base_color=(0.78, 0.60, 0.22, 1.0), metallic=0.88, roughness=0.28),
        "olive_drab": _make_pbr_mat("Mat_Mine_Olive", base_color=(0.24, 0.28, 0.20, 1.0), metallic=0.35, roughness=0.52),
        "glass_lantern": _make_pbr_mat("Mat_Lantern_Glass", base_color=(0.72, 0.84, 0.90, 1.0), metallic=0.10, roughness=0.08, transmission=0.65),
        "glass_dark": _make_pbr_mat("Mat_Window_Dark", base_color=(0.06, 0.11, 0.16, 1.0), metallic=0.18, roughness=0.08),
        "beacon_red": _make_pbr_mat("Mat_Beacon_Red", base_color=(0.98, 0.10, 0.08, 1.0), roughness=0.14,
                                    emission_color=(1.0, 0.14, 0.08, 1.0), emission_strength=7.5),
        "beacon_green": _make_pbr_mat("Mat_Beacon_Green", base_color=(0.10, 0.96, 0.36, 1.0), roughness=0.14,
                                      emission_color=(0.14, 1.0, 0.40, 1.0), emission_strength=7.5),
        "beacon_amber": _make_pbr_mat("Mat_Beacon_Amber", base_color=(1.0, 0.72, 0.08, 1.0), roughness=0.14,
                                      emission_color=(1.0, 0.74, 0.10, 1.0), emission_strength=7.5),
        "beacon_white": _make_pbr_mat("Mat_Beacon_White", base_color=(1.0, 0.96, 0.86, 1.0), roughness=0.12,
                                      emission_color=(1.0, 0.96, 0.84, 1.0), emission_strength=9.0),
        "flare_flame": _make_pbr_mat("Mat_Flare_Flame", base_color=(1.0, 0.45, 0.06, 1.0), roughness=0.20,
                                     emission_color=(1.0, 0.50, 0.08, 1.0), emission_strength=11.0),
    }


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def create_empty(name, location=(0, 0, 0), parent=None, size=0.8):
    obj = bpy.data.objects.new(name, None)
    obj.empty_display_type = 'PLAIN_AXES'
    obj.empty_display_size = size
    obj.location = location
    bpy.context.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


def add_box(bm, center, size, mat_idx=0, rot_euler=(0, 0, 0)):
    sx, sy, sz = size
    mat = (Matrix.Translation(center)
           @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
           @ Matrix.Diagonal((sx, sy, sz, 1.0)))
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=mat)
    verts = set(res["verts"])
    for f in bm.faces:
        if all(v in verts for v in f.verts):
            f.material_index = mat_idx


def add_cylinder(bm, center, radius_bot, radius_top, height, segments=20, mat_idx=0, rot_euler=(0, 0, 0), cap_ends=True):
    mat = Matrix.Translation(center) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    res = bmesh.ops.create_cone(
        bm, cap_ends=cap_ends, cap_tris=False, segments=segments,
        radius1=radius_bot, radius2=radius_top, depth=height, matrix=mat
    )
    verts = set(res["verts"])
    for f in bm.faces:
        if all(v in verts for v in f.verts):
            f.material_index = mat_idx


def add_sphere(bm, center, radius, u_segs=20, v_segs=14, mat_idx=0, scale=(1.0, 1.0, 1.0)):
    mat = Matrix.Translation(center) @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
    res = bmesh.ops.create_uvsphere(bm, u_segments=u_segs, v_segments=v_segs, radius=radius, matrix=mat)
    verts = set(res["verts"])
    for f in bm.faces:
        if all(v in verts for v in f.verts):
            f.material_index = mat_idx


def add_tube(bm, p0, p1, radius, segments=10, mat_idx=0):
    v0, v1 = Vector(p0), Vector(p1)
    d = v1 - v0
    ln = d.length
    if ln < 1e-4:
        return
    mid = (v0 + v1) * 0.5
    q = Vector((0, 0, 1)).rotation_difference(d.normalized())
    mat = Matrix.Translation(mid) @ q.to_matrix().to_4x4()
    res = bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segments,
        radius1=radius, radius2=radius, depth=ln, matrix=mat
    )
    verts = set(res["verts"])
    for f in bm.faces:
        if all(v in verts for v in f.verts):
            f.material_index = mat_idx


def add_beam(bm, p0, p1, width, mat_idx=0):
    v0, v1 = Vector(p0), Vector(p1)
    d = v1 - v0
    ln = d.length
    if ln < 1e-4:
        return
    mid = (v0 + v1) * 0.5
    q = Vector((0, 0, 1)).rotation_difference(d.normalized())
    mat = Matrix.Translation(mid) @ q.to_matrix().to_4x4() @ Matrix.Diagonal((width, width, ln, 1.0))
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=mat)
    verts = set(res["verts"])
    for f in bm.faces:
        if all(v in verts for v in f.verts):
            f.material_index = mat_idx


def finalize_mesh_obj(name, bm, mats, parent=None, uv_scale=0.20, smooth_angle_deg=40.0):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    uv_layer = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in f.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                loop[uv_layer].uv = (co.x * uv_scale, co.y * uv_scale)
            elif ax >= ay:
                loop[uv_layer].uv = (co.y * uv_scale, co.z * uv_scale)
            else:
                loop[uv_layer].uv = (co.x * uv_scale, co.z * uv_scale)
    thresh = math.radians(smooth_angle_deg)
    sharp_edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > thresh]
    if sharp_edges:
        bmesh.ops.split_edges(bm, edges=sharp_edges)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    for p in mesh.polygons:
        p.use_smooth = True
    for m in mats:
        mesh.materials.append(m)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


def build_rubble_mound(bm, cx, cy, rx, ry, h, mat_idx, seed=810):
    rng = np.random.default_rng(seed)
    add_cylinder(bm, (cx, cy, h * 0.35), max(rx, ry) * 0.72, max(rx, ry) * 0.25, h * 0.7, segments=12, mat_idx=mat_idx)
    for _ in range(10):
        ox = rng.uniform(-rx * 0.65, rx * 0.65)
        oy = rng.uniform(-ry * 0.65, ry * 0.65)
        add_box(bm, (cx + ox, cy + oy, 0.35),
                (rng.uniform(0.7, 1.8), rng.uniform(0.7, 1.8), rng.uniform(0.3, 0.9)),
                mat_idx=mat_idx, rot_euler=(rng.uniform(-0.3, 0.3), rng.uniform(-0.3, 0.3), rng.uniform(0, 3.14)))


def count_tris_under(root):
    total = 0
    for obj in bpy.data.objects:
        p = obj
        while p is not None:
            if p == root:
                if obj.type == 'MESH':
                    total += sum(len(poly.vertices) - 2 for poly in obj.data.polygons)
                break
            p = p.parent
    return total


def export_gltf(root, filepath):
    os.makedirs(os.path.dirname(filepath), exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')
    for obj in bpy.data.objects:
        p = obj
        while p is not None:
            if p == root:
                obj.select_set(True)
                break
            p = p.parent
    bpy.ops.export_scene.gltf(
        filepath=filepath,
        export_format='GLTF_SEPARATE',
        use_selection=True,
        export_apply=True,
        export_yup=True,
        export_materials='EXPORT',
        export_normals=True,
        export_texcoords=True,
    )
    print(f"[EXPORT] {filepath} ({count_tris_under(root)} tris)")


def setup_ocean_studio(samples=48, res=(1280, 800), ocean_z=0.0, add_ground=False):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = samples
    scene.cycles.use_denoising = True
    scene.render.resolution_x = res[0]
    scene.render.resolution_y = res[1]
    scene.render.image_settings.file_format = 'PNG'
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.exposure = -2.25

    world = bpy.data.worlds.new("MaritimeWorld")
    scene.world = world
    world.use_nodes = True
    nt = world.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputWorld")
    bg = nt.nodes.new("ShaderNodeBackground")
    sky = nt.nodes.new("ShaderNodeTexSky")
    sky.sky_type = 'MULTIPLE_SCATTERING'
    sky.sun_disc = True
    sky.sun_elevation = math.radians(30.0)
    sky.sun_rotation = math.radians(40.0)
    bg.inputs["Strength"].default_value = 0.30
    nt.links.new(sky.outputs["Color"], bg.inputs["Color"])
    nt.links.new(bg.outputs["Background"], out.inputs["Surface"])

    if add_ground:
        bm_g = bmesh.new()
        add_box(bm_g, (0.0, 0.0, -0.50), (300.0, 300.0, 1.0), mat_idx=0)
        gmat = _make_pbr_mat("Mat_Studio_Deck", base_color=(0.30, 0.32, 0.34, 1.0), roughness=0.86)
        finalize_mesh_obj("Studio_Deck", bm_g, [gmat])
    else:
        bm_w = bmesh.new()
        add_box(bm_w, (0.0, 0.0, ocean_z - 0.05), (900.0, 900.0, 0.10), mat_idx=0)
        wmat = _make_pbr_mat("Mat_Studio_Ocean", base_color=(0.035, 0.13, 0.19, 1.0), metallic=0.08, roughness=0.12)
        finalize_mesh_obj("Studio_Ocean", bm_w, [wmat])


def render_camera(name, loc, target, lens=42.0, out_png=None):
    cam_data = bpy.data.cameras.new(name)
    cam_data.lens = lens
    cam_data.clip_end = 1500.0
    cam_obj = bpy.data.objects.new(name, cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector(loc)
    direction = Vector(target) - Vector(loc)
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    bpy.context.scene.camera = cam_obj
    if out_png:
        bpy.context.scene.render.filepath = out_png
        bpy.ops.render.render(write_still=True)
        print(f"[RENDER] {out_png}")
    return cam_obj
