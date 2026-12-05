r"""PLAN YJ-83 8x8 Coastal Defense TEL Truck (Wanshan WS2400 Class) — 1:1 Procedural Blender 5.2 Generator.

Built for Naval Wargame — matches NMESIS & JLTV rigging conventions 100%!
Outputs:
  - assets/vehicles/yj83_tel/yj83_tel.gltf  (stowed neutral pose; 8x8 wheels + front 2 steered axles, NLU_Elev tilt cradle, 3 hollow scorched cylindrical canisters + hinged Canister_Cap_1..3 + Missile_Spawn_1..3 + Backblast_1..3, opening Door_FL/FR + disembarkable Crew_Driver & Crew_Commander, 4 outriggers, twin hydraulic rams, Far LOD)
  - 4 studio verification renders in artifact folder (yj83_tel_1..4.png)

Coordinate convention (export_yup=True, matching nmesis.gltf & jltv.gltf):
  Blender: +Y forward, +X right (starboard), +Z up, tires flush at Z = 0.0.
  Godot:   -Z forward, +X right (starboard), +Y up, tires flush at Y = 0.0.
  NLU_Elev rotation: +X POSITIVE (0 deg stowed -> +35 deg launch-ready).
  Door_FL: Godot +Y / Blender +Z NEGATIVE (0 deg -> -68 deg outward).
  Door_FR: Godot +Y / Blender +Z POSITIVE (0 deg -> +68 deg outward).

Usage:
  D:\Blender\blender.exe -b --python "D:\Naval Wargame\tools\blender\yj83\build_yj83_tel.py"
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT_DIR = os.path.join(ROOT, "assets", "vehicles", "yj83_tel")
TEX_DIR = os.path.join(OUT_DIR, "textures")
PREVIEW_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"
os.makedirs(TEX_DIR, exist_ok=True)
os.makedirs(PREVIEW_DIR, exist_ok=True)


# ==============================================================================
# PURE-NUMPY PLAN MARINE DIGITAL BLUE PIXEL CAMOUFLAGE & SCORCHED BORE PBR
# ==============================================================================
def save_png(arr, path, srgb=True):
    h, w = arr.shape[:2]
    rgba = np.concatenate([arr, np.ones((h, w, 1), np.float32)], axis=-1) if arr.shape[2] == 3 else arr.astype(np.float32)
    flat = np.clip(rgba[::-1], 0.0, 1.0).astype(np.float32).ravel()
    img = bpy.data.images.new("_tmp_tex", width=w, height=h, alpha=(arr.shape[2] == 4))
    img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    img.pixels.foreach_set(flat)
    img.update()
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def normal_from_height(hgt, strength=2.4):
    gx = (np.roll(hgt, -1, axis=1) - np.roll(hgt, 1, axis=1)) * 0.5 * strength
    gy = (np.roll(hgt, -1, axis=0) - np.roll(hgt, 1, axis=0)) * 0.5 * strength
    nx, ny, nz = -gx, gy, np.ones_like(hgt)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    return np.dstack([nx * inv * 0.5 + 0.5, ny * inv * 0.5 + 0.5, nz * inv * 0.5 + 0.5]).astype(np.float32)


def smooth_noise(h, w, sy, sx, seed):
    rng = np.random.default_rng(seed)
    gh, gw = max(2, h // sy), max(2, w // sx)
    grid = rng.uniform(0.0, 1.0, (gh, gw)).astype(np.float32)
    yy = np.linspace(0, gh - 1, h, dtype=np.float32)
    xx = np.linspace(0, gw - 1, w, dtype=np.float32)
    y0, x0 = np.floor(yy).astype(np.int32), np.floor(xx).astype(np.int32)
    y1, x1 = np.minimum(y0 + 1, gh - 1), np.minimum(x0 + 1, gw - 1)
    fy, fx = (yy - y0)[:, None], (xx - x0)[None, :]
    top = grid[y0[:, None], x0[None, :]] * (1.0 - fx) + grid[y0[:, None], x1[None, :]] * fx
    bot = grid[y1[:, None], x0[None, :]] * (1.0 - fx) + grid[y1[:, None], x1[None, :]] * fx
    return top * (1.0 - fy) + bot * fy


def generate_textures():
    """Generate 1024x1024 PLAN Digital Blue Camo PBR + Scorched Canister Interior + Off-Road Tire PBR."""
    H, W = 1024, 1024
    rng = np.random.default_rng(701)

    # 1. Authentic PLAN Coastal Defense Digital Blue Pixel Camouflage (ref3..ref5!)
    # Coarse 32x32 pixel grid quantized into 4 PLAN Marine Camo colors (sky blue, royal blue, navy, light grey!)
    g_coarse = smooth_noise(32, 32, 4, 4, 702)
    g_detail = rng.uniform(0.0, 1.0, (32, 32)).astype(np.float32)
    v = g_coarse * 0.72 + g_detail * 0.28
    # Expand 32x32 crisp pixel blocks to 1024x1024 (32px per digital camo square!)
    idx_map = np.zeros((32, 32), dtype=np.int32)
    idx_map[v > 0.34] = 1
    idx_map[v > 0.62] = 2
    idx_map[v > 0.78] = 3
    pix = np.repeat(np.repeat(idx_map, 32, axis=0), 32, axis=1)

    palette = np.array([
        [0.24, 0.66, 0.86],  # 0: PLAN Sky Blue (dominant base)
        [0.14, 0.44, 0.78],  # 1: Medium Royal Blue
        [0.09, 0.18, 0.46],  # 2: Deep Marine Navy
        [0.78, 0.82, 0.84],  # 3: Light Sea-Spray Grey
    ], dtype=np.float32)

    n_med = smooth_noise(H, W, 24, 24, 703)
    n_fin = smooth_noise(H, W, 6, 6, 704)
    alb = palette[pix] + (n_med[:, :, None] - 0.5) * 0.035 + (n_fin[:, :, None] - 0.5) * 0.015
    alb = np.clip(alb, 0.03, 0.96)
    hgt = (n_fin - 0.5) * 0.035
    ao = np.ones((H, W), dtype=np.float32)
    # Welded armor panel seams
    for p in range(256, H, 256):
        hgt[p - 1:p + 2, :] -= 0.32
        ao[p - 2:p + 3, :] *= 0.82
        alb[p - 1:p + 1, :] *= 0.84
    for p in range(256, W, 256):
        hgt[:, p - 1:p + 2] -= 0.32
        ao[:, p - 2:p + 3] *= 0.82
        alb[:, p - 1:p + 1] *= 0.84
    rough = np.clip(0.46 + (n_med - 0.5) * 0.16, 0.28, 0.80)
    metal = np.full((H, W), 0.22, dtype=np.float32)

    p_c_alb = os.path.join(TEX_DIR, "tel_camo_albedo.png")
    p_c_nrm = os.path.join(TEX_DIR, "tel_camo_normal.png")
    p_c_orm = os.path.join(TEX_DIR, "tel_camo_orm.png")
    save_png(alb, p_c_alb, True)
    save_png(normal_from_height(hgt, 2.2), p_c_nrm, False)
    save_png(np.dstack([ao, rough, metal]), p_c_orm, False)

    # 2. Scorched Canister Interior Soot PBR (visible inside hollow empty tubes after launch!)
    S = 512
    ns1 = smooth_noise(S, S, 32, 16, 710)
    ns2 = smooth_noise(S, S, 8, 8, 711)
    yy_s = np.linspace(0, 1, S, dtype=np.float32)[:, None]
    # Heaviest black carbon scorch near mouth & rear exhaust, dark heat-blistered steel in middle
    scorch = np.clip(0.55 + 0.40 * np.cos(yy_s * 2.0 * math.pi) + (ns1 - 0.5) * 0.35, 0.0, 1.0)
    s_alb = np.zeros((S, S, 3), dtype=np.float32)
    s_alb[:, :, 0] = np.clip(0.14 - scorch * 0.10 + (ns2 - 0.5) * 0.04, 0.02, 0.28)
    s_alb[:, :, 1] = np.clip(0.12 - scorch * 0.09 + (ns2 - 0.5) * 0.03, 0.02, 0.24)
    s_alb[:, :, 2] = np.clip(0.11 - scorch * 0.08 + (ns2 - 0.5) * 0.03, 0.02, 0.22)
    s_rgh = np.clip(0.82 + scorch * 0.14, 0.65, 0.98)
    s_met = np.clip(0.35 - scorch * 0.28, 0.04, 0.45)
    p_s_alb = os.path.join(TEX_DIR, "canister_scorch_albedo.png")
    p_s_orm = os.path.join(TEX_DIR, "canister_scorch_orm.png")
    save_png(s_alb, p_s_alb, True)
    save_png(np.dstack([np.ones((S, S), np.float32) * 0.8, s_rgh, s_met]), p_s_orm, False)

    # 3. Heavy Off-Road Chevron Military Tire Rubber PBR
    yy_t = np.linspace(0, 1, 512, dtype=np.float32)[:, None]
    xx_t = np.linspace(0, 1, 512, dtype=np.float32)[None, :]
    chev = ((np.sin((yy_t * 24.0 + np.abs(xx_t - 0.5) * 8.0) * 2.0 * math.pi) > 0.0).astype(np.float32) *
            (np.abs(xx_t - 0.5) > 0.05).astype(np.float32))
    t_alb = np.full((512, 512, 3), 0.08, dtype=np.float32) + chev[:, :, None] * 0.025
    t_rgh = np.full((512, 512), 0.84, dtype=np.float32)
    t_met = np.full((512, 512), 0.02, dtype=np.float32)
    p_t_alb = os.path.join(TEX_DIR, "tel_tire_albedo.png")
    p_t_nrm = os.path.join(TEX_DIR, "tel_tire_normal.png")
    p_t_orm = os.path.join(TEX_DIR, "tel_tire_orm.png")
    save_png(t_alb, p_t_alb, True)
    save_png(normal_from_height(chev * 0.5, 2.8), p_t_nrm, False)
    save_png(np.dstack([0.75 + chev * 0.25, t_rgh, t_met]), p_t_orm, False)

    return {
        "camo": (p_c_alb, p_c_nrm, p_c_orm),
        "scorch": (p_s_alb, p_s_orm),
        "tire": (p_t_alb, p_t_nrm, p_t_orm),
    }


# ==============================================================================
# MATERIAL & GEOMETRY HELPERS
# ==============================================================================
def make_pbr_mat(name, alb_p, nrm_p, orm_p):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    def load_tex(path, srgb=True):
        img = bpy.data.images.load(path, check_existing=True)
        img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = img
        return tex

    t_alb, t_orm = load_tex(alb_p, True), load_tex(orm_p, False)
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(t_orm.outputs["Color"], sep.inputs["Color"])
    mix_ao = nt.nodes.new("ShaderNodeMix")
    mix_ao.data_type = "RGBA"
    mix_ao.blend_type = "MULTIPLY"
    mix_ao.inputs["Factor"].default_value = 0.48
    nt.links.new(t_alb.outputs["Color"], mix_ao.inputs["A"])
    nt.links.new(sep.outputs["Red"], mix_ao.inputs["B"])
    nt.links.new(mix_ao.outputs["Result"], bsdf.inputs["Base Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])
    if nrm_p:
        t_nrm = load_tex(nrm_p, False)
        nmap = nt.nodes.new("ShaderNodeNormalMap")
        nmap.inputs["Strength"].default_value = 0.90
        nt.links.new(t_nrm.outputs["Color"], nmap.inputs["Color"])
        nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def make_solid_mat(name, rgba, metallic=0.15, roughness=0.45, alpha=1.0, spec=0.5, emission=None, em_str=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (rgba[0], rgba[1], rgba[2], 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Specular IOR Level"].default_value = spec
    bsdf.inputs["Alpha"].default_value = alpha
    if emission is not None and em_str > 0.0:
        bsdf.inputs["Emission Color"].default_value = (emission[0], emission[1], emission[2], 1.0)
        bsdf.inputs["Emission Strength"].default_value = em_str
    return m


def append_box(bm, uv, center, size, rot_euler=(0, 0, 0), bevel=0.0, mat_idx=0, uv_scale=0.22):
    tmp = bmesh.new()
    bmesh.ops.create_cube(tmp, size=1.0, matrix=Matrix.Diagonal((size[0], size[1], size[2], 1.0)))
    if bevel > 0.0:
        bmesh.ops.bevel(tmp, geom=list(tmp.edges), offset=bevel, segments=2, affect="EDGES", clamp_overlap=True)
    mat = Matrix.Translation(center) @ Euler(rot_euler, "XYZ").to_matrix().to_4x4()
    bmesh.ops.transform(tmp, matrix=mat, verts=list(tmp.verts))
    tmp.verts.ensure_lookup_table()
    vmap = {v.index: bm.verts.new(v.co) for v in tmp.verts}
    for f in tmp.faces:
        nf = bm.faces.new([vmap[v.index] for v in f.verts])
        nf.smooth = False
        nf.material_index = mat_idx
        nf.normal_update()
        nrm = nf.normal
        for loop in nf.loops:
            co = loop.vert.co
            if abs(nrm.z) > 0.65:
                loop[uv].uv = (co.x * uv_scale + 0.5, co.y * uv_scale + 0.5)
            elif abs(nrm.y) > 0.65:
                loop[uv].uv = (co.x * uv_scale + 0.5, co.z * uv_scale + 0.5)
            else:
                loop[uv].uv = (co.y * uv_scale + 0.5, co.z * uv_scale + 0.5)
    tmp.free()


def add_tube(bm, uv, p0, p1, r0, r1=None, seg=18, mat_idx=0, cap=True):
    if r1 is None:
        r1 = r0
    v0, v1 = Vector(p0), Vector(p1)
    d = v1 - v0
    if d.length < 1e-6:
        return
    z_a = d.normalized()
    ref = Vector((1, 0, 0)) if abs(z_a.x) < 0.8 else Vector((0, 1, 0))
    x_a = z_a.cross(ref).normalized()
    y_a = z_a.cross(x_a).normalized()
    r0_v = [bm.verts.new(v0 + (x_a * math.cos(2 * math.pi * i / seg) + y_a * math.sin(2 * math.pi * i / seg)) * r0) for i in range(seg)]
    r1_v = [bm.verts.new(v1 + (x_a * math.cos(2 * math.pi * i / seg) + y_a * math.sin(2 * math.pi * i / seg)) * r1) for i in range(seg)]
    for i in range(seg):
        j = (i + 1) % seg
        f = bm.faces.new((r0_v[i], r0_v[j], r1_v[j], r1_v[i]))
        f.smooth = True
        f.material_index = mat_idx
        for loop, uvp in zip(f.loops, [(i / seg, 0.0), ((i + 1) / seg, 0.0), ((i + 1) / seg, 1.0), (i / seg, 1.0)]):
            loop[uv].uv = uvp
    if cap:
        bm.faces.new(list(reversed(r0_v))).material_index = mat_idx
        bm.faces.new(r1_v).material_index = mat_idx


def add_sphere(bm, uv, center, rx, ry=None, rz=None, seg=14, rings=10, mat_idx=0):
    if ry is None:
        ry = rx
    if rz is None:
        rz = rx
    tmp = bmesh.new()
    bmesh.ops.create_uvsphere(tmp, u_segments=seg, v_segments=rings, radius=1.0)
    mat = Matrix.Translation(center) @ Matrix.Diagonal((rx, ry, rz, 1.0))
    bmesh.ops.transform(tmp, matrix=mat, verts=list(tmp.verts))
    tmp.verts.ensure_lookup_table()
    vmap = {v.index: bm.verts.new(v.co) for v in tmp.verts}
    for f in tmp.faces:
        nf = bm.faces.new([vmap[v.index] for v in f.verts])
        nf.smooth = True
        nf.material_index = mat_idx
        for loop in nf.loops:
            loop[uv].uv = (0.5, 0.5)
    tmp.free()


def make_obj(name, bm, mats, parent=None, loc=(0, 0, 0), rot=(0, 0, 0)):
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    for m in mats:
        mesh.materials.append(m)
    obj = bpy.data.objects.new(name, mesh)
    obj.location = loc
    obj.rotation_euler = rot
    bpy.context.scene.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


def make_empty(name, parent=None, loc=(0, 0, 0), rot=(0, 0, 0), size=0.25):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = "PLAIN_AXES"
    e.empty_display_size = size
    e.location = loc
    e.rotation_euler = rot
    bpy.context.scene.collection.objects.link(e)
    if parent is not None:
        e.parent = parent
    return e


# ==============================================================================
# 1. HEAVY 8x8 MILITARY OFF-ROAD WHEEL WITH BLUE PLANETARY HUB (R = 0.64 m!)
# ==============================================================================
def build_tel_wheel(name, is_right, mats, parent=None, loc=(0, 0, 0)):
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    s = 1.0 if is_right else -1.0
    # Heavy wide off-road tire (R = 0.64 m, width = 0.44 m)
    prof = [(-0.22, 0.34), (-0.22, 0.58), (-0.18, 0.64), (0.18, 0.64), (0.22, 0.58), (0.22, 0.34)]
    rings = []
    for px, pr in prof:
        rings.append([bm.verts.new((px, math.cos(2 * math.pi * i / 28) * pr, math.sin(2 * math.pi * i / 28) * pr)) for i in range(28)])
    for ri in range(len(rings) - 1):
        r0, r1 = rings[ri], rings[ri + 1]
        for i in range(28):
            j = (i + 1) % 28
            f = bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
            f.smooth = True
            f.material_index = 0
            for loop in f.loops:
                loop[uv].uv = (ri / 5.0, i / 28.0)
    # Recessed royal-blue military wheel dish + planetary hub + 10 lug bolts (ref3..ref5!)
    hx = 0.20 * s
    dish_x = 0.08 * s
    add_tube(bm, uv, (-0.18, 0, 0), (hx, 0, 0), 0.345, 0.345, seg=24, mat_idx=1)
    add_tube(bm, uv, (hx, 0, 0), (dish_x, 0, 0), 0.33, 0.27, seg=24, mat_idx=1, cap=False)
    add_tube(bm, uv, (dish_x - 0.02 * s, 0, 0), (dish_x, 0, 0), 0.28, 0.28, seg=24, mat_idx=1)
    add_tube(bm, uv, (dish_x, 0, 0), (dish_x + 0.11 * s, 0, 0), 0.145, 0.125, seg=20, mat_idx=1)
    add_tube(bm, uv, (dish_x + 0.11 * s, 0, 0), (dish_x + 0.13 * s, 0, 0), 0.085, 0.080, seg=16, mat_idx=2)
    for k in range(10):
        a = 2.0 * math.pi * k / 10
        ly, lz = math.cos(a) * 0.205, math.sin(a) * 0.205
        add_tube(bm, uv, (dish_x, ly, lz), (dish_x + 0.04 * s, ly, lz), 0.018, 0.016, seg=8, mat_idx=2)
    return make_obj(name, bm, [mats["tire"], mats["hub_blue"], mats["black_steel"]], parent=parent, loc=loc)


# ==============================================================================
# 2. DISEMBARKABLE SEATED CREW PLACEHOLDER FIGURES (MATCHING SHAHED/JLTV!)
# ==============================================================================
def build_crew_figure(name, is_driver, mats, parent=None, loc=(0, 0, 0)):
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    # Pelvis & legs
    append_box(bm, uv, (0.0, 0.04, 0.05), (0.34, 0.26, 0.14), bevel=0.04, mat_idx=0)
    for s in (-1, 1):
        add_tube(bm, uv, (s * 0.10, 0.06, 0.04), (s * 0.12, 0.42, 0.01), 0.082, 0.068, seg=12, mat_idx=0)
        add_tube(bm, uv, (s * 0.12, 0.42, 0.01), (s * 0.12, 0.45, -0.36), 0.064, 0.050, seg=12, mat_idx=0)
        append_box(bm, uv, (s * 0.12, 0.51, -0.40), (0.10, 0.22, 0.09), bevel=0.02, mat_idx=3)
    # Contoured humanoid torso + tactical vest + head + cap & headset
    add_tube(bm, uv, (0.0, -0.01, 0.10), (0.0, -0.03, 0.50), 0.155, 0.185, seg=16, mat_idx=0)
    add_sphere(bm, uv, (0.0, -0.03, 0.46), 0.205, 0.125, 0.12, seg=14, rings=10, mat_idx=0)
    append_box(bm, uv, (0.0, 0.01, 0.34), (0.31, 0.21, 0.30), (math.radians(-6), 0, 0), bevel=0.05, mat_idx=2)
    add_tube(bm, uv, (0.0, -0.03, 0.54), (0.0, -0.02, 0.65), 0.054, 0.048, seg=14, mat_idx=1)
    add_sphere(bm, uv, (0.0, -0.01, 0.74), 0.092, 0.108, 0.118, seg=16, rings=12, mat_idx=1)
    add_sphere(bm, uv, (0.0, -0.02, 0.79), 0.098, 0.114, 0.072, seg=16, rings=10, mat_idx=2)
    append_box(bm, uv, (0.0, 0.10, 0.79), (0.15, 0.11, 0.016), (math.radians(8), 0, 0), bevel=0.004, mat_idx=2)
    for s in (-1, 1):
        add_sphere(bm, uv, (s * 0.10, -0.02, 0.73), 0.024, 0.032, 0.038, seg=10, rings=8, mat_idx=2)
        if is_driver:
            add_tube(bm, uv, (s * 0.21, 0.00, 0.49), (s * 0.22, 0.24, 0.36), 0.050, 0.042, seg=10, mat_idx=0)
            add_tube(bm, uv, (s * 0.22, 0.24, 0.36), (s * 0.16, 0.44, 0.41), 0.040, 0.034, seg=10, mat_idx=0)
        else:
            add_tube(bm, uv, (s * 0.21, 0.00, 0.49), (s * 0.22, 0.18, 0.32), 0.050, 0.042, seg=10, mat_idx=0)
            add_tube(bm, uv, (s * 0.22, 0.18, 0.32), (s * 0.12, 0.36, 0.30), 0.040, 0.034, seg=10, mat_idx=0)
    return make_obj(name, bm, [mats["crew_uniform"], mats["crew_skin"], mats["black_steel"], mats["tire"]], parent=parent, loc=loc)


# ==============================================================================
# 3. OPENING ARMORED CAB DOORS (Door_FL, Door_FR — MATCHING JLTV!)
# ==============================================================================
def build_tel_door(name, is_right, mats, parent=None, loc=(0, 0, 0)):
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    s = 1.0 if is_right else -1.0
    dlen = 1.12
    append_box(bm, uv, (-s * 0.05, -dlen * 0.5, -0.26), (0.10, dlen, 0.96), bevel=0.015, mat_idx=0)
    append_box(bm, uv, (-s * 0.105, -dlen * 0.5, -0.24), (0.02, dlen - 0.08, 0.84), mat_idx=3)
    append_box(bm, uv, (s * 0.01, -dlen + 0.18, -0.02), (0.03, 0.16, 0.045), bevel=0.006, mat_idx=1)
    # Upper window frame & glass
    append_box(bm, uv, (-s * 0.045, -0.045, 0.52), (0.09, 0.09, 0.68), bevel=0.008, mat_idx=0)
    append_box(bm, uv, (-s * 0.045, -dlen + 0.045, 0.52), (0.09, 0.09, 0.68), bevel=0.008, mat_idx=0)
    append_box(bm, uv, (-s * 0.045, -dlen * 0.5, 0.84), (0.09, dlen, 0.08), bevel=0.008, mat_idx=0)
    append_box(bm, uv, (-s * 0.045, -dlen * 0.5, 0.51), (0.018, dlen - 0.16, 0.58), mat_idx=2)
    # Armored wing mirror
    add_tube(bm, uv, (s * 0.01, -0.10, 0.72), (s * 0.26, -0.04, 0.72), 0.016, 0.016, seg=8, mat_idx=1)
    add_tube(bm, uv, (s * 0.01, -0.10, 0.28), (s * 0.26, -0.04, 0.28), 0.016, 0.016, seg=8, mat_idx=1)
    append_box(bm, uv, (s * 0.26, -0.04, 0.50), (0.06, 0.14, 0.44), bevel=0.012, mat_idx=1)
    return make_obj(name, bm, [mats["camo"], mats["black_steel"], mats["glass"], mats["interior"]], parent=parent, loc=loc)


# ==============================================================================
# 4. MAIN YJ-83 8x8 TEL BUILDER
# ==============================================================================
def build_yj83_tel():
    tex = generate_textures()

    mats = {
        "camo": make_pbr_mat("TEL_DigitalCamo", *tex["camo"]),
        "scorch": make_pbr_mat("TEL_ScorchedBore", tex["scorch"][0], None, tex["scorch"][1]),
        "tire": make_pbr_mat("TEL_Tire", *tex["tire"]),
        "hub_blue": make_solid_mat("TEL_HubBlue", (0.12, 0.30, 0.72), metallic=0.55, roughness=0.38),
        "black_steel": make_solid_mat("TEL_BlackSteel", (0.07, 0.08, 0.09), metallic=0.58, roughness=0.48),
        "chrome": make_solid_mat("TEL_Chrome", (0.86, 0.88, 0.90), metallic=0.96, roughness=0.10),
        "glass": make_solid_mat("TEL_Glass", (0.06, 0.10, 0.13), metallic=0.12, roughness=0.04, alpha=0.34, spec=0.95),
        "interior": make_solid_mat("TEL_Interior", (0.11, 0.12, 0.13), metallic=0.05, roughness=0.80),
        "headlight": make_solid_mat("TEL_Headlight", (0.96, 0.96, 0.92), emission=(1.0, 0.96, 0.86), em_str=2.4),
        "amber": make_solid_mat("TEL_Amber", (0.95, 0.52, 0.05), emission=(1.0, 0.50, 0.05), em_str=1.5),
        "taillight": make_solid_mat("TEL_Taillight", (0.80, 0.06, 0.05), emission=(0.9, 0.05, 0.04), em_str=1.6),
        "crew_uniform": make_solid_mat("PLAN_CrewUniform", (0.18, 0.32, 0.48), metallic=0.02, roughness=0.82),
        "crew_skin": make_solid_mat("PLAN_CrewSkin", (0.72, 0.55, 0.43), metallic=0.0, roughness=0.62),
    }

    root = make_empty("YJ83_TEL", size=0.6)

    # ---- A. 8x8 WHEELS (FRONT 2 AXLES STEERED, MATCHING NMESIS!) ----
    axle_ys = [3.90, 2.05, -2.05, -3.75]
    for idx, ay in enumerate(axle_ys[:2], start=1):
        sl = make_empty(f"Wheel_FL{idx}_Steer", parent=root, loc=(-1.24, ay, 0.64))
        build_tel_wheel(f"Wheel_FL{idx}", is_right=False, mats=mats, parent=sl)
        sr = make_empty(f"Wheel_FR{idx}_Steer", parent=root, loc=( 1.24, ay, 0.64))
        build_tel_wheel(f"Wheel_FR{idx}", is_right=True,  mats=mats, parent=sr)
    for idx, ay in enumerate(axle_ys[2:], start=1):
        build_tel_wheel(f"Wheel_RL{idx}", is_right=False, mats=mats, parent=root, loc=(-1.24, ay, 0.64))
        build_tel_wheel(f"Wheel_RR{idx}", is_right=True,  mats=mats, parent=root, loc=( 1.24, ay, 0.64))

    # ---- B. CHASSIS, 4-DOOR ARMORED CAB, FACETED EQUIPMENT SHELTER & INTERIOR ----
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    # Material slots: 0=camo, 1=black_steel, 2=glass, 3=interior, 4=headlight, 5=amber, 6=taillight, 7=chrome
    tel_mats = [mats["camo"], mats["black_steel"], mats["glass"], mats["interior"],
                mats["headlight"], mats["amber"], mats["taillight"], mats["chrome"]]

    # Twin heavy black ladder frame rails (Y = -5.40 .. +5.50 m) + axles + differentials
    for s in (-1, 1):
        append_box(bm, uv, (s * 0.54, 0.05, 1.12), (0.18, 10.90, 0.30), mat_idx=1)
    for ay in axle_ys:
        add_tube(bm, uv, (-1.10, ay, 0.64), (1.10, ay, 0.64), 0.10, 0.10, seg=14, mat_idx=1)
        add_sphere(bm, uv, (0.0, ay, 0.64), 0.21, 0.20, 0.20, seg=12, rings=8, mat_idx=1)
    # Rear steel flatbed deck (Y = -5.35 .. +0.35 m, Z = 1.32..1.44 m) + side fuel/battery boxes
    append_box(bm, uv, (0.0, -2.50, 1.38), (2.82, 5.72, 0.12), bevel=0.02, mat_idx=0)
    for s in (-1, 1):
        append_box(bm, uv, (s * 1.18, 0.0, 0.96), (0.58, 2.30, 0.62), bevel=0.03, mat_idx=0)
        # Curved wheel-arch fenders over all 4 axles (ref3..ref5!)
        for ay in axle_ys:
            for k in range(10):
                a0 = math.radians(-10.0 + k * 20.0)
                a1 = math.radians(-10.0 + (k + 1) * 20.0)
                am = 0.5 * (a0 + a1)
                ry, rz = ay + math.cos(am) * 0.74, 0.64 + math.sin(am) * 0.74
                if rz < 0.74:
                    continue
                append_box(bm, uv, (s * 1.24, ry, rz), (0.52, 0.74 * (a1 - a0) + 0.03, 0.07), (am - math.pi * 0.5, 0, 0), bevel=0.01, mat_idx=0)

    # Rear bumper + taillights
    append_box(bm, uv, (0.0, -5.42, 0.98), (2.80, 0.18, 0.22), bevel=0.02, mat_idx=0)
    for s in (-1, 1):
        append_box(bm, uv, (s * 1.12, -5.52, 0.98), (0.30, 0.05, 0.12), mat_idx=6)

    # ---- ARMORED WS2400 FORWARD CAB (Y = +2.85 .. +5.65 m, ref4 & ref5!) ----
    append_box(bm, uv, (0.0, 4.25, 1.42), (2.86, 2.75, 0.18), bevel=0.03, mat_idx=0)  # cab floor
    # Heavy front bumper, lower skid plate & recessed twin headlights + brush guards (ref4 & ref5!)
    append_box(bm, uv, (0.0, 5.58, 1.14), (2.90, 0.34, 0.46), bevel=0.04, mat_idx=0)
    append_box(bm, uv, (0.0, 5.25, 0.78), (1.85, 0.72, 0.08), (math.radians(-26), 0, 0), mat_idx=0)  # sloped belly skid plate
    for s in (-1, 1):
        append_box(bm, uv, (s * 1.04, 5.74, 1.18), (0.48, 0.06, 0.22), mat_idx=1)
        append_box(bm, uv, (s * 1.00, 5.76, 1.18), (0.34, 0.03, 0.14), mat_idx=4)  # headlights
        append_box(bm, uv, (s * 1.24, 5.75, 1.18), (0.09, 0.04, 0.14), mat_idx=5)  # amber indicators
        # Boarding stirrup steps hanging below front cab doors (ref5!)
        append_box(bm, uv, (s * 1.38, 4.92, 0.62), (0.24, 0.42, 0.04), mat_idx=1)
        append_box(bm, uv, (s * 1.38, 4.92, 0.96), (0.24, 0.42, 0.04), mat_idx=1)
    # Front radiator fascia + louvered grille slats
    append_box(bm, uv, (0.0, 5.48, 1.84), (2.84, 0.28, 0.98), bevel=0.05, mat_idx=0)
    append_box(bm, uv, (0.0, 5.62, 1.78), (1.76, 0.04, 0.56), mat_idx=1)
    for gz in (1.58, 1.72, 1.86, 2.00):
        append_box(bm, uv, (0.0, 5.645, gz), (1.68, 0.03, 0.05), mat_idx=0)

    # Cab Rear Wall, Roof, Seamless Corner A-Pillars & Split Twin Windshield (ref4 & ref5!)
    append_box(bm, uv, (0.0, 2.92, 2.34), (2.86, 0.16, 1.84), bevel=0.03, mat_idx=0)
    append_box(bm, uv, (0.0, 4.18, 3.24), (2.84, 2.58, 0.18), bevel=0.05, mat_idx=0)
    for s in (-1, 1):
        append_box(bm, uv, (s * 1.38, 5.42, 2.74), (0.14, 0.20, 0.98), (math.radians(8), 0, 0), bevel=0.02, mat_idx=0)
        append_box(bm, uv, (s * 1.38, 5.26, 1.84), (0.16, 0.62, 0.96), bevel=0.025, mat_idx=0)
        # Rear cab crew compartment side panels & rear side windows (4-door WS2400 silhouette!)
        append_box(bm, uv, (s * 1.38, 3.42, 1.86), (0.14, 1.12, 0.96), bevel=0.02, mat_idx=0)
        append_box(bm, uv, (s * 1.38, 3.42, 3.06), (0.12, 1.12, 0.24), mat_idx=0)
        append_box(bm, uv, (s * 1.38, 2.98, 2.58), (0.12, 0.24, 0.80), mat_idx=0)
        append_box(bm, uv, (s * 1.38, 3.88, 2.58), (0.12, 0.22, 0.80), mat_idx=0)
        append_box(bm, uv, (s * 1.38, 3.43, 2.64), (0.02, 0.66, 0.56), mat_idx=2)  # rear cab side window
    # Split twin windshield + central mullion + wipers (ref4 & ref5!)
    append_box(bm, uv, (0.0, 5.42, 2.74), (0.10, 0.12, 0.92), (math.radians(8), 0, 0), mat_idx=0)
    for sx in (-0.66, 0.66):
        append_box(bm, uv, (sx, 5.42, 2.74), (1.22, 0.025, 0.86), (math.radians(8), 0, 0), mat_idx=2)
    append_box(bm, uv, (0.0, 5.50, 2.30), (2.68, 0.06, 0.07), mat_idx=1)
    for wx in (-0.75, 0.55):
        append_box(bm, uv, (wx, 5.52, 2.40), (0.52, 0.02, 0.025), (0, math.radians(14), 0), mat_idx=1)

    # Hollow Cab Interior (Dashboard, Steering Wheel, 2 Seats)
    append_box(bm, uv, (0.0, 5.05, 2.04), (2.62, 0.56, 0.48), bevel=0.03, mat_idx=3)
    add_tube(bm, uv, (-0.72, 4.98, 1.92), (-0.72, 4.64, 2.20), 0.038, 0.034, seg=12, mat_idx=1)
    for k in range(16):
        a0, a1 = 2.0 * math.pi * k / 16, 2.0 * math.pi * (k + 1) / 16
        r_sw = 0.22
        p0 = Vector((-0.72 + math.cos(a0) * r_sw, 4.62 + math.sin(a0) * r_sw * 0.45, 2.22 + math.sin(a0) * r_sw * 0.88))
        p1 = Vector((-0.72 + math.cos(a1) * r_sw, 4.62 + math.sin(a1) * r_sw * 0.45, 2.22 + math.sin(a1) * r_sw * 0.88))
        add_tube(bm, uv, p0, p1, 0.018, 0.018, seg=8, mat_idx=1, cap=False)
    for sx in (-0.72, 0.72):
        append_box(bm, uv, (sx, 4.18, 1.74), (0.54, 0.54, 0.14), bevel=0.03, mat_idx=3)
        append_box(bm, uv, (sx, 3.90, 2.18), (0.52, 0.14, 0.80), (math.radians(-8), 0, 0), bevel=0.03, mat_idx=3)

    # ---- FACETED ARMORED EQUIPMENT / GENERATOR SHELTER BEHIND CAB (Y = +0.75 .. +2.68 m, ref3..ref5!) ----
    append_box(bm, uv, (0.0, 1.72, 2.48), (2.82, 1.92, 1.92), bevel=0.06, mat_idx=0)
    # Angled chamfered upper front/side shelter roof corners + small dark porthole windows (ref3 & ref5!)
    append_box(bm, uv, (0.0, 2.38, 3.12), (2.78, 0.72, 0.76), (math.radians(32), 0, 0), bevel=0.04, mat_idx=0)
    for s in (-1, 1):
        append_box(bm, uv, (s * 1.415, 1.72, 3.06), (0.03, 0.44, 0.30), bevel=0.01, mat_idx=2)  # side porthole
        add_tube(bm, uv, (s * 1.32, 2.74, 2.52), (s * 1.32, 2.74, 2.98), 0.24, 0.24, seg=16, mat_idx=0)  # air cleaner drum

    # Rear launcher hinge clevis brackets at Y = -4.45, Z = 1.48 + 4 fixed outrigger housings
    for sx in (-0.98, 0.98):
        append_box(bm, uv, (sx, -4.45, 1.52), (0.16, 0.34, 0.22), bevel=0.015, mat_idx=0)
        add_tube(bm, uv, (sx - 0.14, -4.45, 1.52), (sx + 0.14, -4.45, 1.52), 0.045, 0.045, seg=12, mat_idx=7)
    for ox, oy in ((-1.38, 0.92), (1.38, 0.92), (-1.38, -4.82), (1.38, -4.82)):
        append_box(bm, uv, (ox, oy, 1.12), (0.22, 0.22, 0.64), bevel=0.015, mat_idx=0)

    make_obj("TEL_Chassis_Cab", bm, tel_mats, parent=root)

    # Lights, Seats, Opening Doors & Disembarkable Crew
    make_empty("Headlight_L", parent=root, loc=(-1.00, 5.80, 1.18), size=0.18)
    make_empty("Headlight_R", parent=root, loc=( 1.00, 5.80, 1.18), size=0.18)
    make_empty("Taillight_L", parent=root, loc=(-1.12, -5.56, 0.98), size=0.18)
    make_empty("Taillight_R", parent=root, loc=( 1.12, -5.56, 0.98), size=0.18)
    make_empty("Seat_FL", parent=root, loc=(-0.72, 4.18, 1.82), size=0.18)
    make_empty("Seat_FR", parent=root, loc=( 0.72, 4.18, 1.82), size=0.18)

    build_crew_figure("Crew_Driver",    is_driver=True,  mats=mats, parent=root, loc=(-0.72, 4.18, 1.82))
    build_crew_figure("Crew_Commander", is_driver=False, mats=mats, parent=root, loc=( 0.72, 4.18, 1.82))

    door_fl = build_tel_door("Door_FL", is_right=False, mats=mats, parent=root, loc=(-1.42, 4.98, 2.16))
    door_fr = build_tel_door("Door_FR", is_right=True,  mats=mats, parent=root, loc=( 1.42, 4.98, 2.16))

    # 4 Telescoping Stabilizer Outriggers (stowed Z=1.42 -> deployed Z=0.76 flush on ground!)
    outriggers = []
    for o_name, ox, oy in [("Outrigger_FL", -1.38, 0.92), ("Outrigger_FR", 1.38, 0.92),
                           ("Outrigger_RL", -1.38, -4.82), ("Outrigger_RR", 1.38, -4.82)]:
        bm_o = bmesh.new()
        uv_o = bm_o.loops.layers.uv.new("UVMap")
        add_tube(bm_o, uv_o, (0, 0, 0.20), (0, 0, -0.72), 0.062, 0.062, seg=14, mat_idx=0)
        append_box(bm_o, uv_o, (0, 0, -0.74), (0.42, 0.42, 0.06), bevel=0.01, mat_idx=1)
        outriggers.append(make_obj(o_name, bm_o, [mats["chrome"], mats["camo"]], parent=root, loc=(ox, oy, 1.42)))

    # ---- C. TILTING 3-TUBE CYLINDRICAL YJ-83 LAUNCHER (NLU_Elev, MATCHING NMESIS!) ----
    nlu = make_empty("NLU_Elev", parent=root, loc=(0.0, -4.45, 1.52), size=0.50)

    bm_l = bmesh.new()
    uv_l = bm_l.loops.layers.uv.new("UVMap")
    # Material slots: 0=camo, 1=scorch (hollow blackened tube interior!), 2=black_steel, 3=chrome
    l_mats = [mats["camo"], mats["scorch"], mats["black_steel"], mats["chrome"]]

    # Elevating steel truss cradle under the 3 cylindrical canisters (Y_loc = -0.80 .. +4.85 m, ref3 & ref4!)
    for sx in (-1.05, 1.05):
        append_box(bm_l, uv_l, (sx, 2.02, 0.22), (0.16, 5.60, 0.28), bevel=0.015, mat_idx=0)
    for iy in np.linspace(-0.65, 4.65, 8):
        append_box(bm_l, uv_l, (0.0, float(iy), 0.22), (2.26, 0.14, 0.22), mat_idx=0)

    # 3 Large Ribbed Cylindrical YJ-83 Canisters (2 outer + 1 center raised slightly — ref4 & ref5!)
    # Each tube has a REAL DEEP HOLLOW SCORCHED BORE (r_out=0.45 m, r_in=0.40 m, L=6.80 m)!
    tube_specs = [
        (1, -0.96, 0.92),  # Left canister
        (2,  0.00, 1.18),  # Center raised canister (ref4!)
        (3,  0.96, 0.92),  # Right canister
    ]
    caps = []
    y_aft, y_fwd = -1.10, 5.65
    for tid, tx, tz in tube_specs:
        # Outer cylindrical wall + inner hollow scorched wall + front/rear lip bevels!
        seg = 28
        ro, ri = 0.44, 0.39
        r_oa = [bm_l.verts.new((tx + math.cos(2 * math.pi * i / seg) * ro, y_aft, tz + math.sin(2 * math.pi * i / seg) * ro)) for i in range(seg)]
        r_of = [bm_l.verts.new((tx + math.cos(2 * math.pi * i / seg) * ro, y_fwd, tz + math.sin(2 * math.pi * i / seg) * ro)) for i in range(seg)]
        r_ia = [bm_l.verts.new((tx + math.cos(2 * math.pi * i / seg) * ri, y_aft, tz + math.sin(2 * math.pi * i / seg) * ri)) for i in range(seg)]
        r_if = [bm_l.verts.new((tx + math.cos(2 * math.pi * i / seg) * ri, y_fwd, tz + math.sin(2 * math.pi * i / seg) * ri)) for i in range(seg)]
        for i in range(seg):
            j = (i + 1) % seg
            # Outer digital-camo tube
            fo = bm_l.faces.new((r_oa[i], r_oa[j], r_of[j], r_of[i]))
            fo.smooth = True
            fo.material_index = 0
            for loop, uvp in zip(fo.loops, [(i / seg, 0.0), ((i + 1) / seg, 0.0), ((i + 1) / seg, 1.5), (i / seg, 1.5)]):
                loop[uv_l].uv = uvp
            # Inner hollow SCORCHED bore (normals face INWARD!)
            fi = bm_l.faces.new((r_ia[j], r_ia[i], r_if[i], r_if[j]))
            fi.smooth = True
            fi.material_index = 1
            for loop, uvp in zip(fi.loops, [((i + 1) / seg, 0.0), (i / seg, 0.0), (i / seg, 1.0), ((i + 1) / seg, 1.0)]):
                loop[uv_l].uv = uvp
            # Front & rear metallic rim rings
            bm_l.faces.new((r_of[i], r_of[j], r_if[j], r_if[i])).material_index = 2
            bm_l.faces.new((r_oa[j], r_oa[i], r_ia[i], r_ia[j])).material_index = 2

        # 6 External Circumferential Stiffening Rib Bands along each canister (ref3 & ref4!)
        for ry in np.linspace(y_aft + 0.35, y_fwd - 0.35, 6):
            add_tube(bm_l, uv_l, (tx, float(ry) - 0.06, tz), (tx, float(ry) + 0.06, tz), 0.472, 0.472, seg=28, mat_idx=0)
        # Cradle saddle supports under tube
        for sy in (0.2, 2.4, 4.4):
            append_box(bm_l, uv_l, (tx, sy, tz * 0.5 + 0.14), (0.36, 0.24, tz - 0.35), mat_idx=0)

        # Top-Hinged Front Canister Cap (Canister_Cap_1..3 — flips open +105 deg on launch revealing scorched empty bore!)
        bm_cap = bmesh.new()
        uv_cap = bm_cap.loops.layers.uv.new("UVMap")
        add_tube(bm_cap, uv_cap, (0.0, 0.0, -0.45), (0.0, 0.06, -0.45), 0.455, 0.445, seg=28, mat_idx=0)
        append_box(bm_cap, uv_cap, (0.0, 0.065, -0.45), (0.68, 0.04, 0.08), mat_idx=0)  # lid stiffening bar
        append_box(bm_cap, uv_cap, (0.0, 0.03, -0.02), (0.24, 0.09, 0.09), mat_idx=1)  # top hinge knuckle
        cap_obj = make_obj(f"Canister_Cap_{tid}", bm_cap, [mats["camo"], mats["black_steel"]], parent=nlu, loc=(tx, y_fwd + 0.01, tz + 0.45))
        caps.append(cap_obj)

        # Named Missile Spawn & Rear Back-Blast Empties!
        make_empty(f"Missile_Spawn_{tid}", parent=nlu, loc=(tx, 2.25, tz), size=0.28)
        make_empty(f"Backblast_{tid}", parent=nlu, loc=(tx, y_aft - 0.08, tz), rot=(0.0, 0.0, math.pi), size=0.28)

    make_obj("Launcher_Tubes", bm_l, l_mats, parent=nlu)

    # ---- D. TWIN TELESCOPING HYDRAULIC LIFT RAMS ----
    hyds = []
    for side, sx in (("L", -0.68), ("R", 0.68)):
        bm_hb = bmesh.new()
        uv_hb = bm_hb.loops.layers.uv.new("UVMap")
        add_tube(bm_hb, uv_hb, (0, 0, 0), (0, 0, 1.35), 0.078, 0.078, seg=16, mat_idx=0)
        hb = make_obj(f"Hydraulic_Barrel_{side}", bm_hb, [mats["camo"]], parent=root, loc=(sx, -1.75, 1.40))
        bm_hp = bmesh.new()
        uv_hp = bm_hp.loops.layers.uv.new("UVMap")
        add_tube(bm_hp, uv_hp, (0, 0, 0), (0, 0, 1.35), 0.052, 0.052, seg=14, mat_idx=0)
        hp = make_obj(f"Hydraulic_Piston_{side}", bm_hp, [mats["chrome"]], parent=hb)
        hyds.append((sx, hb, hp))

    # ---- E. LOW-POLY FAR LOD (YJ83_TEL_Far ~48 tris) ----
    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    append_box(bm_f, uv_f, (0.0, 4.20, 2.20), (2.86, 2.75, 2.10), mat_idx=0)
    append_box(bm_f, uv_f, (0.0, 1.72, 2.48), (2.82, 1.92, 1.92), mat_idx=0)
    append_box(bm_f, uv_f, (0.0, -2.20, 2.35), (2.60, 6.75, 1.35), mat_idx=0)
    append_box(bm_f, uv_f, (0.0, 0.0, 0.90), (2.80, 10.60, 0.85), mat_idx=1)
    make_obj("YJ83_TEL_Far", bm_f, [mats["camo"], mats["black_steel"]], parent=root)

    return root, nlu, caps, (door_fl, door_fr), outriggers, hyds


def pose_tel_hydraulics(hyds, elev_deg):
    pivot = Vector((0.0, -4.45, 1.52))
    rot_m = Matrix.Rotation(math.radians(elev_deg), 4, "X")
    for sx, hb, hp in hyds:
        p_base = Vector((sx, -1.75, 1.40))
        p_top = pivot + (rot_m @ Vector((sx, 2.70, 0.16)))
        dv = p_top - p_base
        dist = dv.length
        if dist < 0.25:
            hb.hide_render = True
            hp.hide_render = True
            continue
        hb.hide_render = False
        hp.hide_render = False
        hb.location = p_base
        hb.rotation_euler = dv.to_track_quat("Z", "Y").to_euler()
        hp.location = (0.0, 0.0, max(0.0, dist - 1.35))


# ==============================================================================
# EXPORT & 4 STUDIO VERIFICATION RENDERS
# ==============================================================================
def export_gltf(root, path):
    bpy.ops.object.select_all(action="DESELECT")
    for o in [root] + list(root.children_recursive):
        o.select_set(True)
    bpy.ops.export_scene.gltf(
        filepath=path, export_format="GLTF_SEPARATE", use_selection=True,
        export_texture_dir="textures", export_apply=True, export_yup=True,
    )
    lod0, far = 0, 0
    for o in [root] + list(root.children_recursive):
        if o.type == "MESH":
            deps = bpy.context.evaluated_depsgraph_get()
            ev = o.evaluated_get(deps)
            me = ev.to_mesh()
            me.calc_loop_triangles()
            nt = len(me.loop_triangles)
            ev.to_mesh_clear()
            if o.name.endswith("_Far"):
                far += nt
            else:
                lod0 += nt
    print(f"EXPORTED {path} | LOD0={lod0} tris, Far={far} tris")


def setup_studio_eevee():
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    sc.eevee.taa_render_samples = 64
    sc.render.resolution_x = 1440
    sc.render.resolution_y = 900
    sc.render.image_settings.file_format = "PNG"
    sc.view_settings.view_transform = "AgX"
    try:
        sc.view_settings.look = "AgX - Medium High Contrast"
    except Exception:
        pass
    sc.view_settings.exposure = -0.10

    world = bpy.data.worlds.new("StudioWorld")
    sc.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (0.42, 0.48, 0.56, 1.0)
    bg.inputs["Strength"].default_value = 0.88

    bpy.ops.mesh.primitive_plane_add(size=100.0, location=(0.0, 0.0, 0.0))
    fl = bpy.context.active_object
    fl.data.materials.append(make_solid_mat("StudioFloorMat", (0.36, 0.38, 0.41), metallic=0.0, roughness=0.88))

    def add_area(name, loc, target, energy, sx, sy, color=(1, 1, 1)):
        ld = bpy.data.lights.new(name, type="AREA")
        ld.energy, ld.shape, ld.size, ld.size_y, ld.color = energy, "RECTANGLE", sx, sy, color
        lo = bpy.data.objects.new(name, ld)
        lo.location = loc
        lo.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        sc.collection.objects.link(lo)

    add_area("KeyLight",  (15.0, 15.0, 20.0), (0.0, 0.0, 2.5), 24000, 10.0, 7.0, (1.0, 0.98, 0.94))
    add_area("FillLight", (-15.0, 10.0, 8.0), (0.0, 0.0, 2.5), 9500, 11.0, 7.0, (0.82, 0.90, 1.0))
    add_area("RimLight",  (-10.0, -16.0, 13.0), (0.0, 0.0, 2.5), 14000, 9.0, 6.0, (0.95, 0.98, 1.0))

    cam_d = bpy.data.cameras.new("StudioCam")
    cam_d.clip_start, cam_d.clip_end = 0.05, 500.0
    cam = bpy.data.objects.new("StudioCam", cam_d)
    sc.collection.objects.link(cam)
    sc.camera = cam
    return sc, cam


def aim_cam(cam, pos, target, lens=45.0):
    cam.data.lens = lens
    cam.location = pos
    cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    root, nlu, caps, (door_fl, door_fr), outriggers, hyds = build_yj83_tel()
    pose_tel_hydraulics(hyds, 0.0)
    export_gltf(root, os.path.join(OUT_DIR, "yj83_tel.gltf"))

    for o in root.children_recursive:
        if o.name.endswith("_Far"):
            o.hide_render = True

    sc, cam = setup_studio_eevee()

    def render(fn):
        sc.render.filepath = os.path.join(PREVIEW_DIR, fn)
        bpy.ops.render.render(write_still=True)

    # 1. Stowed 3/4 Front-Right (matching ref5_tel_34.png!)
    aim_cam(cam, (11.5, 12.2, 5.2), (0.0, 0.2, 2.0), lens=44.0)
    render("yj83_tel_1_stowed_34.png")

    # 2. Elevated Launch-Ready (NLU_Elev = +35 deg, outriggers & hydraulic rams deployed, Tube 2 fired -> open scorched bore!)
    nlu.rotation_euler = (math.radians(35.0), 0.0, 0.0)
    pose_tel_hydraulics(hyds, 35.0)
    for o in outriggers:
        o.location.z = 0.77
    caps[1].rotation_euler = (math.radians(-105.0), 0.0, 0.0)  # Center cap flipped open revealing empty scorched bore!
    # Spawn a YJ-83 missile launching out of Tube 2!
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=os.path.join(ROOT, "assets", "weapons", "yj83", "yj83.gltf"))
    added = [o for o in bpy.data.objects if o not in before]
    for o in added:
        if o.name.endswith("_Far"):
            o.hide_render = True
    m_root = next(o for o in added if o.parent is None)
    slot2 = next(o for o in root.children_recursive if o.name == "Missile_Spawn_2")
    m_root.parent = slot2
    m_root.location = (0.0, 5.8, 0.0)

    aim_cam(cam, (12.8, 13.5, 6.2), (0.0, 0.4, 3.4), lens=42.0)
    render("yj83_tel_2_elevated_launch.png")

    # 3. Cab Close-Up with Doors Open + Crew Inside & Open Scorched Tube Visible Above!
    m_root.hide_render = True
    for c in m_root.children_recursive:
        c.hide_render = True
    door_fl.rotation_euler = (0.0, 0.0, math.radians(-68.0))
    door_fr.rotation_euler = (0.0, 0.0, math.radians( 68.0))
    aim_cam(cam, (-4.5, 9.2, 3.2), (0.0, 4.2, 2.3), lens=46.0)
    render("yj83_tel_3_doors_crew.png")

    print("ALL 3 YJ-83 TEL STUDIO PREVIEWS RENDERED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
