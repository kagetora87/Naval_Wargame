"""Shared procedural PBR textures, bmesh builders, and Cycles studio setup for
Civilian Coastal Village & Fishing Jetty Pack (tools/blender/civilian/).
"""
import os
import math
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

REPO_ROOT = r"D:\Naval Wargame"
OUT_DIR = os.path.join(REPO_ROOT, "assets", "buildings", "civilian")
TEX_DIR = os.path.join(OUT_DIR, "textures")
ARTIFACT_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"


def _fbm(h, w, freqs=(4, 12, 32, 80), weights=(0.45, 0.28, 0.17, 0.10), seed=42):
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
        interp = (c00 * (1 - sx) + c10 * sx) * (1 - sy) + (c01 * (1 - sx) + c11 * sx) * sy
        out += interp * wt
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


def _height_to_normal(height, strength=2.6):
    dx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * strength
    dy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * strength
    nx = -dx
    ny = -dy
    nz = np.ones_like(height)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    return np.stack([nx * inv * 0.5 + 0.5, ny * inv * 0.5 + 0.5, nz * inv * 0.5 + 0.5], axis=-1)


def ensure_civilian_textures():
    os.makedirs(TEX_DIR, exist_ok=True)
    specs = [
        ("stucco_warm", 512, 201),
        ("clay_tiles", 512, 202),
        ("wood_weathered", 512, 203),
        ("piling_barnacle", 512, 204),
        ("corrug_rust", 512, 205),
        ("concrete_coastal", 512, 206),
        ("rubble_scorched", 512, 207),
    ]
    paths = {}
    for name, sz, seed in specs:
        p_alb = os.path.join(TEX_DIR, f"{name}_albedo.png")
        p_nrm = os.path.join(TEX_DIR, f"{name}_normal.png")
        p_orm = os.path.join(TEX_DIR, f"{name}_orm.png")
        paths[name] = (p_alb, p_nrm, p_orm)
        if os.path.exists(p_alb) and os.path.exists(p_nrm) and os.path.exists(p_orm):
            continue

        yy = np.linspace(0, 1, sz, endpoint=False)[:, None]
        xx = np.linspace(0, 1, sz, endpoint=False)[None, :]
        n1 = _fbm(sz, sz, (4, 12, 36, 96), (0.35, 0.30, 0.20, 0.15), seed=seed)
        n2 = _fbm(sz, sz, (16, 48, 128), (0.40, 0.35, 0.25), seed=seed + 50)

        if name == "stucco_warm":
            # Sun-bleached Mediterranean/Indo-Pacific warm cream-ochre stucco with salt/rain weathering
            v = 0.72 + (n1 - 0.5) * 0.14 + (n2 - 0.5) * 0.06
            alb = np.stack([v * 1.04, v * 0.96, v * 0.82], axis=-1)
            h_map = n1 * 0.4 + n2 * 0.6
            rough = np.clip(0.86 + (n1 - 0.5) * 0.14, 0.70, 0.97)
            metal = np.zeros_like(rough)
            ao = np.clip(0.88 + (n2 - 0.5) * 0.18, 0.60, 1.0)
            nrm = _height_to_normal(h_map, 2.4)

        elif name == "clay_tiles":
            # Terracotta Spanish barrel clay roof tiles with overlapping horizontal courses & moss/sun variation
            wave_x = 0.5 + 0.5 * np.sin(xx * 14.0 * 2.0 * math.pi)
            course_y = (yy * 10.0) % 1.0
            lip = (course_y < 0.10).astype(np.float32)
            tile_h = np.broadcast_to(wave_x, (sz, sz)) * 0.70 + course_y * 0.30 - lip * 0.35
            r = 0.52 + (n1 - 0.5) * 0.16 - lip * 0.12
            g = 0.24 + (n1 - 0.5) * 0.10 - lip * 0.06
            b = 0.14 + (n2 - 0.5) * 0.06 - lip * 0.04
            alb = np.stack([r, g, b], axis=-1)
            rough = np.clip(0.80 + (n1 - 0.5) * 0.16, 0.58, 0.95)
            metal = np.zeros_like(rough)
            ao = np.clip(0.82 + np.broadcast_to(wave_x, (sz, sz)) * 0.18 - lip * 0.30, 0.40, 1.0)
            nrm = _height_to_normal(tile_h, 4.2)

        elif name == "wood_weathered":
            # Salt-bleached silver-brown driftwood / weathered pier timber planks with woodgrain & plank seams
            grain = _fbm(sz, sz, (8, 48, 128), (0.35, 0.40, 0.25), seed=seed + 3)
            plank_seam = np.broadcast_to((np.abs((xx * 6.0) % 1.0) < 0.022).astype(np.float32), (sz, sz))
            v = 0.34 + (n1 - 0.5) * 0.12 + (grain - 0.5) * 0.08 - plank_seam * 0.18
            alb = np.stack([v * 1.06, v * 0.94, v * 0.78], axis=-1)
            h_map = grain * 0.60 - plank_seam * 0.80
            rough = np.clip(0.88 + (grain - 0.5) * 0.14, 0.70, 0.98)
            metal = np.zeros_like(rough)
            ao = np.clip(0.88 - plank_seam * 0.45, 0.35, 1.0)
            nrm = _height_to_normal(h_map, 3.4)

        elif name == "piling_barnacle":
            # Creosote dark-brown timber piling with green algae & pale barnacle crust near waterline!
            water_band = np.exp(-((yy - 0.55) / 0.16) ** 2)
            barnacle = np.clip((n2 - 0.52) * 3.0, 0.0, 1.0) * water_band
            r = 0.20 + (n1 - 0.5) * 0.08 - water_band * 0.06 + barnacle * 0.34
            g = 0.16 + (n1 - 0.5) * 0.06 + water_band * 0.06 + barnacle * 0.32
            b = 0.12 + (n1 - 0.5) * 0.05 - water_band * 0.02 + barnacle * 0.28
            alb = np.stack([r, g, b], axis=-1)
            h_map = n1 * 0.40 + barnacle * 0.80
            rough = np.clip(0.86 - water_band * 0.22 + barnacle * 0.18, 0.48, 0.98)
            metal = np.zeros_like(rough)
            ao = np.clip(0.80 + (n2 - 0.5) * 0.25, 0.45, 1.0)
            nrm = _height_to_normal(h_map, 4.0)

        elif name == "corrug_rust":
            # Sun-faded galvanized corrugated sheet metal with coastal salt-air rust patches
            rib = 0.5 + 0.5 * np.sin(xx * 26.0 * 2.0 * math.pi)
            rib_sq = np.broadcast_to(np.clip((rib - 0.5) * 3.0 + 0.5, 0.0, 1.0), (sz, sz))
            rust = np.clip((n1 - 0.48) * 2.6, 0.0, 0.85)
            base_v = 0.44 + (n2 - 0.5) * 0.08 - (1.0 - rib_sq) * 0.07
            r = base_v * (1.0 - rust) + (0.42 + n2 * 0.12) * rust
            g = base_v * (1.0 - rust) + (0.20 + n2 * 0.06) * rust
            b = base_v * 1.04 * (1.0 - rust) + (0.11 + n2 * 0.04) * rust
            alb = np.stack([r, g, b], axis=-1)
            h_map = rib_sq * 0.80 + n2 * 0.20
            rough = np.clip(0.52 + rust * 0.38, 0.34, 0.94)
            metal = np.clip(0.68 * (1.0 - rust * 0.85), 0.08, 0.72)
            ao = np.clip(0.84 + rib_sq * 0.16, 0.62, 1.0)
            nrm = _height_to_normal(h_map, 3.2)

        elif name == "concrete_coastal":
            v = 0.46 + (n1 - 0.5) * 0.14 + (n2 - 0.5) * 0.06
            alb = np.stack([v * 1.02, v * 0.99, v * 0.93], axis=-1)
            h_map = n1 * 0.45 + n2 * 0.55
            rough = np.clip(0.88 + (n1 - 0.5) * 0.12, 0.72, 0.98)
            metal = np.zeros_like(rough)
            ao = np.clip(0.88 + (n2 - 0.5) * 0.18, 0.55, 1.0)
            nrm = _height_to_normal(h_map, 2.6)

        else:  # rubble_scorched
            v = 0.16 + n1 * 0.12 + (n2 - 0.5) * 0.08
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

    # Fine-scale alpha-tested knotted fishing net RGBA texture!
    p_net = os.path.join(TEX_DIR, "fishnet_rgba.png")
    if not os.path.exists(p_net):
        sz = 512
        yy = np.linspace(0, 1, sz, endpoint=False)[:, None]
        xx = np.linspace(0, 1, sz, endpoint=False)[None, :]
        freq = 14.0
        d1 = np.abs(((xx + yy) * freq) % 1.0 - 0.5)
        d2 = np.abs(((xx - yy) * freq) % 1.0 - 0.5)
        cord = np.maximum((d1 < 0.085).astype(np.float32), (d2 < 0.085).astype(np.float32))
        n_w = _fbm(sz, sz, (8, 24), (0.6, 0.4), seed=505)
        rgba = np.stack([
            0.40 + (n_w - 0.5) * 0.14,
            0.36 + (n_w - 0.5) * 0.12,
            0.24 + (n_w - 0.5) * 0.08,
            cord,
        ], axis=-1)
        _save_png(p_net, rgba)
    paths["fishnet_rgba"] = p_net
    return paths


def _make_pbr_mat(name, tex_tuple=None, base_color=(0.5, 0.5, 0.5, 1.0), metallic=0.0, roughness=0.5,
                  emission_color=None, emission_strength=0.0, uv_scale=(1.0, 1.0)):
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
        mp = nt.nodes.new("ShaderNodeMapping")
        mp.inputs["Scale"].default_value = (uv_scale[0], uv_scale[1], 1.0)
        nt.links.new(tc.outputs["UV"], mp.inputs["Vector"])

        t_alb = nt.nodes.new("ShaderNodeTexImage")
        t_alb.image = bpy.data.images.load(p_alb, check_existing=True)
        nt.links.new(mp.outputs["Vector"], t_alb.inputs["Vector"])
        nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])

        t_nrm = nt.nodes.new("ShaderNodeTexImage")
        t_nrm.image = bpy.data.images.load(p_nrm, check_existing=True)
        t_nrm.image.colorspace_settings.name = 'Non-Color'
        nt.links.new(mp.outputs["Vector"], t_nrm.inputs["Vector"])
        nmap = nt.nodes.new("ShaderNodeNormalMap")
        nmap.inputs["Strength"].default_value = 0.85
        nt.links.new(t_nrm.outputs["Color"], nmap.inputs["Color"])
        nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])

        t_orm = nt.nodes.new("ShaderNodeTexImage")
        t_orm.image = bpy.data.images.load(p_orm, check_existing=True)
        t_orm.image.colorspace_settings.name = 'Non-Color'
        nt.links.new(mp.outputs["Vector"], t_orm.inputs["Vector"])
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


def _make_alpha_mat(name, rgba_path, roughness=0.88):
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    if hasattr(mat, 'blend_method'):
        mat.blend_method = 'CLIP'
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = roughness
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(rgba_path, check_existing=True)
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])
    return mat


def get_civilian_materials():
    tp = ensure_civilian_textures()
    return {
        "stucco": _make_pbr_mat("Mat_Stucco_Warm", tp["stucco_warm"]),
        "clay_tiles": _make_pbr_mat("Mat_Clay_Tiles", tp["clay_tiles"]),
        "wood": _make_pbr_mat("Mat_Wood_Weathered", tp["wood_weathered"]),
        "piling": _make_pbr_mat("Mat_Piling_Barnacle", tp["piling_barnacle"]),
        "corrug_rust": _make_pbr_mat("Mat_Corrug_Rust", tp["corrug_rust"]),
        "concrete": _make_pbr_mat("Mat_Concrete_Coastal", tp["concrete_coastal"]),
        "rubble": _make_pbr_mat("Mat_Rubble_Scorched", tp["rubble_scorched"]),
        "fishnet": _make_alpha_mat("Mat_Fishnet_Mesh", tp["fishnet_rgba"], roughness=0.90),
        "shutter_blue": _make_pbr_mat("Mat_Shutter_Blue", base_color=(0.18, 0.36, 0.48, 1.0), roughness=0.68),
        "shutter_green": _make_pbr_mat("Mat_Shutter_Green", base_color=(0.20, 0.36, 0.28, 1.0), roughness=0.70),
        "wood_dark": _make_pbr_mat("Mat_Wood_Dark", base_color=(0.24, 0.16, 0.10, 1.0), roughness=0.82),
        "hull_blue": _make_pbr_mat("Mat_Hull_Blue", base_color=(0.14, 0.28, 0.42, 1.0), metallic=0.18, roughness=0.52),
        "hull_red": _make_pbr_mat("Mat_Hull_Antifoul", base_color=(0.48, 0.12, 0.10, 1.0), roughness=0.66),
        "paint_white": _make_pbr_mat("Mat_Paint_White", base_color=(0.82, 0.81, 0.77, 1.0), roughness=0.54),
        "steel_dark": _make_pbr_mat("Mat_Steel_Dark", base_color=(0.14, 0.15, 0.17, 1.0), metallic=0.72, roughness=0.48),
        "steel_galv": _make_pbr_mat("Mat_Steel_Galv", base_color=(0.56, 0.58, 0.60, 1.0), metallic=0.78, roughness=0.40),
        "rubber": _make_pbr_mat("Mat_Tire_Rubber", base_color=(0.08, 0.08, 0.09, 1.0), roughness=0.88),
        "glass": _make_pbr_mat("Mat_Window_Glass", base_color=(0.05, 0.15, 0.24, 1.0), metallic=0.22, roughness=0.06),
        "crate_blue": _make_pbr_mat("Mat_Crate_Blue", base_color=(0.12, 0.38, 0.68, 1.0), roughness=0.48),
        "crate_orange": _make_pbr_mat("Mat_Crate_Orange", base_color=(0.82, 0.34, 0.08, 1.0), roughness=0.48),
        "net_tan": _make_pbr_mat("Mat_Net_Tan", base_color=(0.46, 0.42, 0.30, 1.0), roughness=0.92),
        "drum_rust": _make_pbr_mat("Mat_Drum_Rust", tp["corrug_rust"], uv_scale=(0.5, 0.5)),
        "tank_blue": _make_pbr_mat("Mat_WaterTank_Blue", base_color=(0.14, 0.34, 0.56, 1.0), roughness=0.38),
        "lantern_glow": _make_pbr_mat("Mat_Lantern_Glow", base_color=(1.0, 0.90, 0.65, 1.0), roughness=0.20,
                                      emission_color=(1.0, 0.82, 0.45, 1.0), emission_strength=3.0),
        "nav_red": _make_pbr_mat("Mat_Nav_Red", base_color=(0.82, 0.08, 0.06, 1.0), roughness=0.25,
                                 emission_color=(1.0, 0.12, 0.08, 1.0), emission_strength=1.6),
        "nav_green": _make_pbr_mat("Mat_Nav_Green", base_color=(0.08, 0.72, 0.18, 1.0), roughness=0.25,
                                   emission_color=(0.10, 0.95, 0.25, 1.0), emission_strength=1.6),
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


def add_cylinder(bm, center, radius_bot, radius_top, height, segments=16, mat_idx=0, rot_euler=(0, 0, 0)):
    mat = (Matrix.Translation(center)
           @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4())
    res = bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segments,
        radius1=radius_bot, radius2=radius_top, depth=height, matrix=mat
    )
    verts = set(res["verts"])
    for f in bm.faces:
        if all(v in verts for v in f.verts):
            f.material_index = mat_idx


def add_torus_tire(bm, center, major_r=0.32, minor_r=0.11, seg_u=18, seg_v=10, mat_idx=0, rot_euler=(0, 0, 0)):
    """Add a smooth 3D rubber tire fender ring (used along harbor boat rub-rail!)."""
    rot_m = Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    trans_m = Matrix.Translation(center) @ rot_m
    rings = []
    for iu in range(seg_u):
        au = 2.0 * math.pi * (iu / seg_u)
        cu, su = math.cos(au), math.sin(au)
        ring = []
        for iv in range(seg_v):
            av = 2.0 * math.pi * (iv / seg_v)
            r = major_r + minor_r * math.cos(av)
            p = trans_m @ Vector((r * cu, r * su, minor_r * math.sin(av)))
            ring.append(bm.verts.new(p))
        rings.append(ring)
    for iu in range(seg_u):
        r0 = rings[iu]
        r1 = rings[(iu + 1) % seg_u]
        for iv in range(seg_v):
            ivn = (iv + 1) % seg_v
            try:
                f = bm.faces.new((r0[iv], r1[iv], r1[ivn], r0[ivn]))
                f.material_index = mat_idx
            except ValueError:
                pass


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


def _apply_box_uv(bm, uv_scale=0.25):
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


def finalize_mesh_obj(name, bm, mats, parent=None, uv_scale=0.25, smooth_angle_deg=38.0, custom_uv=False):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if not custom_uv:
        _apply_box_uv(bm, uv_scale=uv_scale)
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


def build_rubble_mound(bm, cx, cy, rx, ry, h, mat_idx, seed=10):
    rng = np.random.default_rng(seed)
    add_cylinder(bm, (cx, cy, h * 0.35), max(rx, ry) * 0.72, max(rx, ry) * 0.25, h * 0.7, segments=12, mat_idx=mat_idx)
    for _ in range(10):
        ox = rng.uniform(-rx * 0.65, rx * 0.65)
        oy = rng.uniform(-ry * 0.65, ry * 0.65)
        sx = rng.uniform(0.5, 1.4)
        sy = rng.uniform(0.5, 1.4)
        sz = rng.uniform(0.25, 0.75)
        add_box(bm, (cx + ox, cy + oy, sz * 0.45), (sx, sy, sz), mat_idx=mat_idx,
                rot_euler=(rng.uniform(-0.3, 0.3), rng.uniform(-0.3, 0.3), rng.uniform(0, 3.14)))


def count_tris_under(root):
    total = 0
    for obj in bpy.data.objects:
        p = obj
        under = False
        while p is not None:
            if p == root:
                under = True
                break
            p = p.parent
        if under and obj.type == 'MESH':
            for poly in obj.data.polygons:
                total += len(poly.vertices) - 2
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


def setup_studio_render(samples=48, res=(1280, 800), water_mode=False):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = samples
    scene.cycles.use_denoising = True
    scene.render.resolution_x = res[0]
    scene.render.resolution_y = res[1]
    scene.render.image_settings.file_format = 'PNG'
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.exposure = -2.35

    world = bpy.data.worlds.new("StudioWorld")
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
    sky.sun_rotation = math.radians(46.0)
    bg.inputs["Strength"].default_value = 0.28
    nt.links.new(sky.outputs["Color"], bg.inputs["Color"])
    nt.links.new(bg.outputs["Background"], out.inputs["Surface"])

    bm_g = bmesh.new()
    if water_mode:
        # Realistic coastal ocean plane at Z = 0.0m for jetty & boat renders!
        add_box(bm_g, (0, 0, -0.50), (400, 400, 1.0), mat_idx=0)
        gmat = _make_pbr_mat("Mat_Studio_Ocean", base_color=(0.04, 0.14, 0.20, 1.0), metallic=0.10, roughness=0.14)
    else:
        add_box(bm_g, (0, 0, -0.52), (400, 400, 1.0), mat_idx=0)
        gmat = _make_pbr_mat("Mat_Studio_Ground", base_color=(0.36, 0.35, 0.28, 1.0), roughness=0.94)
    finalize_mesh_obj("Studio_Ground", bm_g, [gmat])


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
