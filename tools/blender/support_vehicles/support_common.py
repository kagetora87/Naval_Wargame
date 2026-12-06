"""Shared procedural PBR textures, bmesh builders, HEMTT-style 6x6 chassis/cab/wheel rig,
and Cycles studio setup for Base Logistics & Airfield GSE Pack (tools/blender/support_vehicles/).
"""
import os
import math
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

REPO_ROOT = r"D:\Naval Wargame"
VEH_OUT_DIR = os.path.join(REPO_ROOT, "assets", "vehicles", "support")
GSE_OUT_DIR = os.path.join(REPO_ROOT, "assets", "props", "gse")
TEX_DIR = os.path.join(VEH_OUT_DIR, "textures")
ARTIFACT_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"


def _fbm(h, w, freqs=(4, 12, 32, 96), weights=(0.38, 0.28, 0.20, 0.14), seed=901):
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


def _height_to_normal(height, strength=2.4):
    dx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * strength
    dy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * strength
    nx = -dx
    ny = -dy
    nz = np.ones_like(height)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    return np.stack([nx * inv * 0.5 + 0.5, ny * inv * 0.5 + 0.5, nz * inv * 0.5 + 0.5], axis=-1)


def ensure_support_textures(force=False):
    os.makedirs(TEX_DIR, exist_ok=True)
    specs = [
        ("carc_olive", 512, 901),
        ("carc_tan", 512, 902),
        ("gse_yellow", 512, 903),
        ("steel_chassis", 512, 904),
        ("rubble_scorched", 512, 905),
    ]
    paths = {}
    for name, sz, seed in specs:
        p_alb = os.path.join(TEX_DIR, f"{name}_albedo.png")
        p_nrm = os.path.join(TEX_DIR, f"{name}_normal.png")
        p_orm = os.path.join(TEX_DIR, f"{name}_orm.png")
        paths[name] = (p_alb, p_nrm, p_orm)
        if not force and os.path.exists(p_alb) and os.path.exists(p_nrm) and os.path.exists(p_orm):
            continue

        n1 = _fbm(sz, sz, (4, 12, 36, 96), (0.36, 0.28, 0.22, 0.14), seed=seed)
        n2 = _fbm(sz, sz, (16, 48, 128), (0.40, 0.35, 0.25), seed=seed + 37)

        if name == "carc_olive":
            # Matte CARC military olive-drab armor paint with subtle road dust & edge scuffing
            dust = np.clip((n1 - 0.54) * 1.8, 0.0, 0.38)
            r = (0.23 + (n2 - 0.5) * 0.04) * (1.0 - dust) + 0.42 * dust
            g = (0.27 + (n2 - 0.5) * 0.04) * (1.0 - dust) + 0.38 * dust
            b = (0.18 + (n2 - 0.5) * 0.04) * (1.0 - dust) + 0.28 * dust
            alb = np.stack([r, g, b], axis=-1)
            rough = np.clip(0.68 + dust * 0.22 + (n2 - 0.5) * 0.10, 0.48, 0.92)
            metal = np.clip(0.18 * (1.0 - dust), 0.04, 0.24)
            ao = np.clip(0.88 + (n2 - 0.5) * 0.16, 0.58, 1.0)
            nrm = _height_to_normal(n1 * 0.35 + n2 * 0.65, 1.8)

        elif name == "carc_tan":
            # Matte desert/coastal tactical tan CARC military paint
            grime = np.clip((n1 - 0.58) * 1.8, 0.0, 0.34)
            r = (0.58 + (n2 - 0.5) * 0.05) * (1.0 - grime) + 0.28 * grime
            g = (0.52 + (n2 - 0.5) * 0.05) * (1.0 - grime) + 0.25 * grime
            b = (0.39 + (n2 - 0.5) * 0.05) * (1.0 - grime) + 0.20 * grime
            alb = np.stack([r, g, b], axis=-1)
            rough = np.clip(0.66 + grime * 0.22 + (n2 - 0.5) * 0.10, 0.46, 0.90)
            metal = np.clip(0.16 * (1.0 - grime), 0.04, 0.22)
            ao = np.clip(0.88 + (n2 - 0.5) * 0.16, 0.58, 1.0)
            nrm = _height_to_normal(n1 * 0.35 + n2 * 0.65, 1.8)

        elif name == "gse_yellow":
            # Weathered high-vis military airfield GSE yellow with oil/grease scuffs
            oil = np.clip((n1 - 0.58) * 2.1, 0.0, 0.42)
            r = (0.86 + (n2 - 0.5) * 0.05) * (1.0 - oil) + 0.20 * oil
            g = (0.64 + (n2 - 0.5) * 0.05) * (1.0 - oil) + 0.18 * oil
            b = (0.07 + (n2 - 0.5) * 0.03) * (1.0 - oil) + 0.14 * oil
            alb = np.stack([r, g, b], axis=-1)
            rough = np.clip(0.44 + oil * 0.36 + (n2 - 0.5) * 0.10, 0.28, 0.86)
            metal = np.clip(0.24 * (1.0 - oil * 0.5), 0.06, 0.30)
            ao = np.clip(0.88 + (n2 - 0.5) * 0.16, 0.58, 1.0)
            nrm = _height_to_normal(n1 * 0.35 + n2 * 0.65, 1.6)

        elif name == "steel_chassis":
            rust = np.clip((n1 - 0.62) * 2.2, 0.0, 0.38)
            v = 0.18 + (n2 - 0.5) * 0.06
            alb = np.stack([v * (1.0 - rust) + 0.34 * rust, v * (1.0 - rust) + 0.18 * rust, v * 1.04 * (1.0 - rust) + 0.11 * rust], axis=-1)
            rough = np.clip(0.52 + rust * 0.34, 0.34, 0.90)
            metal = np.clip(0.72 * (1.0 - rust * 0.6), 0.18, 0.78)
            ao = np.clip(0.86 + (n2 - 0.5) * 0.18, 0.54, 1.0)
            nrm = _height_to_normal(n1 * 0.4 + n2 * 0.6, 2.2)

        else:  # rubble_scorched
            v = 0.16 + n1 * 0.12 + (n2 - 0.5) * 0.08
            alb = np.stack([v * 1.05, v * 0.96, v * 0.88], axis=-1)
            rough = np.clip(0.92 + (n2 - 0.5) * 0.1, 0.80, 1.0)
            metal = np.zeros_like(rough)
            ao = np.clip(0.75 + (n1 - 0.5) * 0.3, 0.40, 1.0)
            nrm = _height_to_normal(n1 * 0.5 + n2 * 0.5, 4.0)

        orm = np.stack([ao, rough, metal], axis=-1)
        _save_png(p_alb, alb)
        _save_png(p_nrm, nrm)
        _save_png(p_orm, orm)
    return paths


def _make_pbr_mat(name, tex_tuple=None, base_color=(0.5, 0.5, 0.5, 1.0), metallic=0.0, roughness=0.5,
                  emission_color=None, emission_strength=0.0):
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
        nmap.inputs["Strength"].default_value = 0.80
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

    if emission_color is not None and emission_strength > 0:
        bsdf.inputs["Emission Color"].default_value = emission_color
        bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def get_support_materials(force_textures=False):
    tp = ensure_support_textures(force=force_textures)
    return {
        "carc_olive": _make_pbr_mat("Mat_CARC_Olive", tp["carc_olive"]),
        "carc_tan": _make_pbr_mat("Mat_CARC_Tan", tp["carc_tan"]),
        "gse_yellow": _make_pbr_mat("Mat_GSE_Yellow", tp["gse_yellow"]),
        "steel_chassis": _make_pbr_mat("Mat_Steel_Chassis", tp["steel_chassis"]),
        "rubble": _make_pbr_mat("Mat_Rubble_Scorched", tp["rubble_scorched"]),
        "steel_dark": _make_pbr_mat("Mat_Steel_Dark", base_color=(0.14, 0.15, 0.17, 1.0), metallic=0.76, roughness=0.44),
        "steel_galv": _make_pbr_mat("Mat_Steel_Galv", base_color=(0.60, 0.62, 0.64, 1.0), metallic=0.84, roughness=0.34),
        "chrome_ram": _make_pbr_mat("Mat_Chrome_Ram", base_color=(0.82, 0.84, 0.86, 1.0), metallic=0.96, roughness=0.14),
        "rubber_tire": _make_pbr_mat("Mat_Rubber_Tire", base_color=(0.06, 0.065, 0.07, 1.0), metallic=0.0, roughness=0.78),
        "glass_cab": _make_pbr_mat("Mat_Cab_Glass", base_color=(0.05, 0.09, 0.13, 1.0), metallic=0.22, roughness=0.08),
        "hazard_red": _make_pbr_mat("Mat_Hazard_Red", base_color=(0.78, 0.08, 0.06, 1.0), metallic=0.15, roughness=0.36),
        "hazard_orange": _make_pbr_mat("Mat_Hazard_Orange", base_color=(0.94, 0.34, 0.04, 1.0), metallic=0.10, roughness=0.38),
        "white_paint": _make_pbr_mat("Mat_White_Paint", base_color=(0.90, 0.90, 0.88, 1.0), metallic=0.05, roughness=0.42),
        "missile_grey": _make_pbr_mat("Mat_Missile_Grey", base_color=(0.44, 0.47, 0.50, 1.0), metallic=0.32, roughness=0.38),
        "wood_pallet": _make_pbr_mat("Mat_Wood_Pallet", base_color=(0.48, 0.36, 0.22, 1.0), metallic=0.0, roughness=0.86),
        "headlight_glow": _make_pbr_mat("Mat_Headlight_Glow", base_color=(1.0, 0.96, 0.86, 1.0), roughness=0.12,
                                        emission_color=(1.0, 0.95, 0.82, 1.0), emission_strength=4.5),
        "amber_beacon": _make_pbr_mat("Mat_Amber_Beacon", base_color=(1.0, 0.65, 0.06, 1.0), roughness=0.14,
                                      emission_color=(1.0, 0.68, 0.08, 1.0), emission_strength=6.5),
    }


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def create_empty(name, location=(0, 0, 0), parent=None, size=0.6):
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


def finalize_mesh_obj(name, bm, mats, parent=None, uv_scale=0.30, smooth_angle_deg=40.0):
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


def build_heavy_wheel_mesh(name, radius, width, mats, tire_idx, hub_idx, dark_idx, parent):
    """Build a detailed heavy off-road HEMTT-style military wheel with smooth beveled tire shoulders,
    clearly visible recessed steel wheel dish, planetary hub & 8 lug bolts!"""
    bm = bmesh.new()
    # Smooth 32-segment rubber tire carcass + beveled sidewall shoulders (recessed center for visible dish rim!)
    add_cylinder(bm, (0, 0, 0), radius, radius, width * 0.72, segments=32, mat_idx=tire_idx, rot_euler=(0, math.pi * 0.5, 0))
    for sgn in (-1, 1):
        add_cylinder(bm, (sgn * width * 0.42, 0, 0), radius, radius * 0.86, width * 0.12, segments=32,
                     mat_idx=tire_idx, rot_euler=(0, math.pi * 0.5, 0))
        # Painted armored steel outer rim lip & recessed wheel dish proudly visible outside tire sidewall!
        add_cylinder(bm, (sgn * width * 0.46, 0, 0), radius * 0.62, radius * 0.58, width * 0.08, segments=24,
                     mat_idx=hub_idx, rot_euler=(0, math.pi * 0.5, 0))
        add_cylinder(bm, (sgn * width * 0.49, 0, 0), radius * 0.50, radius * 0.46, width * 0.04, segments=24,
                     mat_idx=dark_idx, rot_euler=(0, math.pi * 0.5, 0))
        # Central planetary reduction hubcap & 8 perimeter lug nuts
        add_cylinder(bm, (sgn * width * 0.52, 0, 0), radius * 0.24, radius * 0.20, width * 0.10, segments=16,
                     mat_idx=hub_idx, rot_euler=(0, math.pi * 0.5, 0))
        for k in range(8):
            a = (k / 8.0) * 2.0 * math.pi
            add_cylinder(bm, (sgn * width * 0.52, math.cos(a) * radius * 0.36, math.sin(a) * radius * 0.36),
                         0.024, 0.024, 0.05, segments=6, mat_idx=dark_idx, rot_euler=(0, math.pi * 0.5, 0))
    return finalize_mesh_obj(name, bm, mats, parent=parent, uv_scale=0.50)


def build_hemtt_6x6_base(root, mats, IDX, body_mat_key="carc_olive"):
    """Build the shared HEMTT-style 6x6 military armored cab (Pass 2 AAA — true sloped recessed split windshield,
    slatted radiator grille, zero tire-clipping entry steps, heat-shielded exhaust & 6 detailed rigged wheels)!"""
    body_i = IDX[body_mat_key]
    wheel_r = 0.64
    wheel_w = 0.42
    axle_ys = [-3.25, 1.55, 3.05]

    bm = bmesh.new()
    # Heavy twin steel ladder frame rails & differential axle housings
    for sgn in (-1, 1):
        add_box(bm, (sgn * 0.52, -0.05, 0.88), (0.16, 9.25, 0.30), mat_idx=IDX["steel_chassis"])
    for ay in axle_ys:
        add_cylinder(bm, (0.0, ay, wheel_r), 0.14, 0.14, 1.85, segments=14,
                     mat_idx=IDX["steel_dark"], rot_euler=(0, math.pi * 0.5, 0))
        add_sphere(bm, (0.0, ay, wheel_r), 0.24, 14, 10, IDX["steel_dark"])

    # Heavy beveled front steel bumper + headlight bezels + tow shackles + brush guard bars!
    add_box(bm, (0.0, -4.68, 0.96), (2.48, 0.34, 0.42), mat_idx=IDX["steel_dark"])
    for sgn in (-1, 1):
        # Recessed headlight bezel housing + parabolic glowing lens
        add_box(bm, (sgn * 0.86, -4.83, 0.98), (0.36, 0.08, 0.22), mat_idx=IDX["steel_chassis"])
        add_box(bm, (sgn * 0.86, -4.86, 0.98), (0.28, 0.05, 0.14), mat_idx=IDX["headlight_glow"])
        add_tube(bm, (sgn * 0.52, -4.84, 0.84), (sgn * 0.52, -4.94, 0.92), 0.032, 8, IDX["steel_galv"])
        # Wheel arch fenders & rear mudflaps (CLEAR of all tires!)
        add_box(bm, (sgn * 1.12, -3.25, 1.44), (0.48, 1.45, 0.08), mat_idx=body_i)
        add_box(bm, (sgn * 1.12, -2.52, 0.86), (0.44, 0.05, 0.56), mat_idx=IDX["rubber_tire"])
        add_box(bm, (sgn * 1.12, 2.30, 1.42), (0.50, 3.05, 0.08), mat_idx=IDX["steel_dark"])
        add_box(bm, (sgn * 1.12, 3.84, 0.78), (0.46, 0.05, 0.68), mat_idx=IDX["rubber_tire"])
    add_box(bm, (0.0, 4.62, 0.90), (2.46, 0.24, 0.36), mat_idx=IDX["steel_dark"])
    for sgn in (-1, 1):
        add_box(bm, (sgn * 0.96, 4.74, 0.92), (0.28, 0.06, 0.14), mat_idx=IDX["hazard_red"])

    # HEMTT-style forward-control armored cab (Y = -4.55 .. -2.15m, Z = 1.05 .. 2.86m)
    add_box(bm, (0.0, -3.35, 1.66), (2.44, 2.36, 1.12), mat_idx=body_i)            # Lower armored cab nose/doors
    add_box(bm, (0.0, -3.10, 2.52), (2.36, 1.88, 0.72), mat_idx=body_i)            # Rear/upper armored greenhouse
    # True BACKWARD-SLOPED recessed two-piece armored windshield (Y = -4.50 -> -4.04m) w/ central pillar & wipers!
    add_box(bm, (0.0, -4.16, 2.48), (2.34, 0.36, 0.74), mat_idx=body_i, rot_euler=(-0.22, 0, 0))
    for sgn in (-1, 1):
        # Recessed dark rubber windshield frame + specular dark armored glass pane + wiper blade!
        add_box(bm, (sgn * 0.56, -4.34, 2.48), (0.98, 0.08, 0.58), mat_idx=IDX["steel_dark"], rot_euler=(-0.22, 0, 0))
        add_box(bm, (sgn * 0.56, -4.37, 2.48), (0.88, 0.06, 0.48), mat_idx=IDX["glass_cab"], rot_euler=(-0.22, 0, 0))
        add_tube(bm, (sgn * 0.30, -4.35, 2.26), (sgn * 0.72, -4.43, 2.54), 0.012, 6, IDX["steel_dark"])
        # Recessed framed side door windows + door handle + entry stirrup step BEHIND front wheel (ZERO tire clip!)
        add_box(bm, (sgn * 1.19, -3.45, 2.48), (0.08, 0.92, 0.54), mat_idx=IDX["steel_dark"])
        add_box(bm, (sgn * 1.22, -3.45, 2.48), (0.05, 0.80, 0.44), mat_idx=IDX["glass_cab"])
        add_box(bm, (sgn * 1.24, -2.95, 1.78), (0.05, 0.16, 0.05), mat_idx=IDX["steel_dark"])
        # Side mirrors on tubular steel brackets
        add_tube(bm, (sgn * 1.22, -4.02, 2.68), (sgn * 1.48, -4.06, 2.62), 0.018, 6, IDX["steel_dark"])
        add_tube(bm, (sgn * 1.22, -4.02, 2.18), (sgn * 1.48, -4.06, 2.22), 0.018, 6, IDX["steel_dark"])
        add_box(bm, (sgn * 1.48, -4.06, 2.42), (0.08, 0.18, 0.46), mat_idx=IDX["steel_dark"])
        # Cab entry stirrup ladder cleanly tucked BEHIND front wheel well at Y = -2.35m (zero tire collision!)
        add_box(bm, (sgn * 1.16, -2.35, 0.66), (0.24, 0.36, 0.05), mat_idx=IDX["steel_dark"])
        add_tube(bm, (sgn * 1.22, -2.42, 1.55), (sgn * 1.22, -2.42, 2.25), 0.018, 6, IDX["steel_dark"])  # Grab handle

    # Slatted armored radiator louver grille (6 crisp horizontal bars over recessed dark core!)
    add_box(bm, (0.0, -4.55, 1.66), (1.76, 0.08, 0.74), mat_idx=IDX["steel_chassis"])
    for kz in range(6):
        add_box(bm, (0.0, -4.59, 1.38 + kz * 0.11), (1.66, 0.05, 0.045), mat_idx=body_i)
    # Roof escape hatch + collared amber strobe beacon
    add_cylinder(bm, (0.55, -3.10, 2.92), 0.42, 0.40, 0.12, segments=18, mat_idx=body_i)
    add_cylinder(bm, (-0.75, -3.20, 2.91), 0.11, 0.10, 0.08, segments=14, mat_idx=IDX["steel_dark"])
    add_cylinder(bm, (-0.75, -3.20, 3.02), 0.085, 0.075, 0.14, segments=14, mat_idx=IDX["amber_beacon"])

    # Behind-cab vertical diesel exhaust stack w/ heat shield cage, curved turnout tip & mounting brackets!
    add_cylinder(bm, (-1.08, -1.92, 2.15), 0.085, 0.085, 2.20, segments=16, mat_idx=IDX["steel_dark"])
    add_cylinder(bm, (-1.08, -1.92, 2.15), 0.125, 0.125, 1.35, segments=16, mat_idx=IDX["steel_galv"], cap_ends=False)
    add_tube(bm, (-1.08, -1.92, 3.24), (-1.24, -1.92, 3.42), 0.075, 10, IDX["steel_dark"])  # Curved turnout tip
    # Spare tire behind cab on starboard side + under-chassis fuel/battery lockers
    add_cylinder(bm, (0.45, -1.78, 1.78), 0.56, 0.56, 0.36, segments=24,
                 mat_idx=IDX["rubber_tire"], rot_euler=(math.pi * 0.5, 0, 0))
    add_cylinder(bm, (0.45, -1.78, 1.78), 0.30, 0.30, 0.39, segments=18,
                 mat_idx=body_i, rot_euler=(math.pi * 0.5, 0, 0))
    add_box(bm, (-1.02, -0.55, 0.85), (0.52, 1.45, 0.52), mat_idx=IDX["steel_dark"])
    add_box(bm, (1.02, -0.55, 0.85), (0.52, 1.35, 0.48), mat_idx=IDX["steel_dark"])

    finalize_mesh_obj("Cab_And_Chassis", bm, mats, parent=root, uv_scale=0.35)

    for idx_a, ay in enumerate(axle_ys, 1):
        for side, sgn in (("L", -1), ("R", 1)):
            wx = sgn * 1.06
            if idx_a == 1:
                steer_name = "Wheel_FL_Train" if side == "L" else "Wheel_FR_Train"
                steer_empty = create_empty(steer_name, location=(wx, ay, wheel_r), parent=root, size=0.45)
                roll_empty = create_empty(f"Wheel_{side}{idx_a}_Roll", location=(0, 0, 0), parent=steer_empty, size=0.4)
            else:
                roll_empty = create_empty(f"Wheel_{side}{idx_a}_Roll", location=(wx, ay, wheel_r), parent=root, size=0.4)
            build_heavy_wheel_mesh(f"Wheel_{side}{idx_a}_Mesh", wheel_r, wheel_w, mats,
                                   IDX["rubber_tire"], body_i, IDX["steel_dark"], parent=roll_empty)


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


def setup_apron_studio(samples=48, res=(1280, 800)):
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

    world = bpy.data.worlds.new("SupportWorld")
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
    sky.sun_rotation = math.radians(42.0)
    bg.inputs["Strength"].default_value = 0.30
    nt.links.new(sky.outputs["Color"], bg.inputs["Color"])
    nt.links.new(bg.outputs["Background"], out.inputs["Surface"])

    bm_g = bmesh.new()
    add_box(bm_g, (0.0, 0.0, -0.50), (300.0, 300.0, 1.0), mat_idx=0)
    gmat = _make_pbr_mat("Mat_Apron_Concrete", base_color=(0.36, 0.37, 0.35, 1.0), roughness=0.88)
    finalize_mesh_obj("Studio_Apron", bm_g, [gmat])


def render_camera(name, loc, target, lens=42.0, out_png=None):
    cam_data = bpy.data.cameras.new(name)
    cam_data.lens = lens
    cam_data.clip_end = 1000.0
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
