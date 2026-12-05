r"""Shahed-136 5-Cell Disguised Commercial Truck Launcher — 1:1 Procedural Blender 5.2 Generator.

Built for Naval Wargame — matches NMESIS & JLTV vehicle rigging conventions 100%!
Outputs:
  - assets/vehicles/shahed_launcher/shahed_launcher.gltf  (stowed neutral pose; 5 Drone_Slot_1..5 empties, NLU_Elev tilt pivot, Roof_Panel_1..5 collapsing accordion cover, Door_FL/FR opening cab doors, Crew_Driver & Crew_Operator inside cab, 6x4 wheels + steering, 4 outriggers, hydraulic ram, Far LOD)
  - 5 studio verification renders in artifact folder (shahed_launcher_1..5.png)

Coordinate convention (export_yup=True, matching nmesis.gltf & jltv.gltf):
  Blender: +Y forward (front bumper), +X right (starboard), +Z up, tires flush at Z = 0.0.
  Godot:   -Z forward, +X right, +Y up, tires flush at Y = 0.0.
  NLU_Elev rotation: +X POSITIVE (0 deg stowed -> +36 deg launch-ready) in both Blender and Godot.
  Door_FL rotation:  Godot +Y / Blender +Z NEGATIVE (0 deg closed -> -68 deg open outward to -X).
  Door_FR rotation:  Godot +Y / Blender +Z POSITIVE (0 deg closed -> +68 deg open outward to +X).

Usage:
  D:\Blender\blender.exe -b --python "D:\Naval Wargame\tools\blender\shahed\build_shahed_launcher.py"
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT_DIR = os.path.join(ROOT, "assets", "vehicles", "shahed_launcher")
TEX_DIR = os.path.join(OUT_DIR, "textures")
PREVIEW_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"
os.makedirs(TEX_DIR, exist_ok=True)
os.makedirs(PREVIEW_DIR, exist_ok=True)


# ==============================================================================
# PURE-NUMPY CORRUGATED CONTAINER & TRUCK CAB PBR TEXTURES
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


def normal_from_height(hgt, strength=2.6):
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
    """Generate 1024x1024 corrugated grey container PBR & tire tread PBR."""
    H, W = 1024, 1024
    n_mac = smooth_noise(H, W, 96, 96, 401)
    n_med = smooth_noise(H, W, 24, 24, 402)
    n_fin = smooth_noise(H, W, 6, 6, 403)

    # 1. Corrugated Industrial Grey Cargo Container PBR
    xx = np.linspace(0, 1, W, dtype=np.float32)[None, :]
    rib = np.broadcast_to(np.clip(np.sin(xx * 2.0 * math.pi * 24.0) * 1.4, -1.0, 1.0), (H, W))
    hgt = rib * 0.35 + (n_fin - 0.5) * 0.04
    ao = np.clip(0.92 + rib * 0.08, 0.72, 1.0)
    alb = np.ones((H, W, 3), dtype=np.float32)
    base = 0.54 + (n_mac - 0.5) * 0.05 + (n_med - 0.5) * 0.025 + rib * 0.025
    alb[:, :, 0] = base * 0.99
    alb[:, :, 1] = base * 1.00
    alb[:, :, 2] = base * 1.01
    rough = np.clip(0.54 + (n_mac - 0.5) * 0.14, 0.32, 0.85)
    metal = np.full((H, W), 0.28, dtype=np.float32)

    p_c_alb = os.path.join(TEX_DIR, "launcher_box_albedo.png")
    p_c_nrm = os.path.join(TEX_DIR, "launcher_box_normal.png")
    p_c_orm = os.path.join(TEX_DIR, "launcher_box_orm.png")
    save_png(alb, p_c_alb, True)
    save_png(normal_from_height(hgt, 2.8), p_c_nrm, False)
    save_png(np.dstack([ao, rough, metal]), p_c_orm, False)

    # 2. Commercial Heavy Truck Tire Rubber PBR
    yy_t = np.linspace(0, 1, 512, dtype=np.float32)[:, None]
    xx_t = np.linspace(0, 1, 512, dtype=np.float32)[None, :]
    tread = ((np.sin(yy_t * 2.0 * math.pi * 32.0) > 0.0).astype(np.float32) *
             (np.abs(np.sin(xx_t * 2.0 * math.pi * 4.0)) > 0.22).astype(np.float32))
    t_alb = np.full((512, 512, 3), 0.085, dtype=np.float32) + tread[:, :, None] * 0.018
    t_hgt = tread * 0.45
    t_ao = 0.75 + tread * 0.25
    t_rgh = np.full((512, 512), 0.82, dtype=np.float32)
    t_met = np.full((512, 512), 0.02, dtype=np.float32)

    p_t_alb = os.path.join(TEX_DIR, "truck_tire_albedo.png")
    p_t_nrm = os.path.join(TEX_DIR, "truck_tire_normal.png")
    p_t_orm = os.path.join(TEX_DIR, "truck_tire_orm.png")
    save_png(t_alb, p_t_alb, True)
    save_png(normal_from_height(t_hgt, 2.5), p_t_nrm, False)
    save_png(np.dstack([t_ao, t_rgh, t_met]), p_t_orm, False)

    # 3. Painted Commercial White Truck Cab PBR (subtle off-white paint weathering, micro-grain & panel breakup!)
    c_alb = np.ones((H, W, 3), dtype=np.float32)
    c_base = 0.87 + (n_mac - 0.5) * 0.045 + (n_med - 0.5) * 0.022
    c_alb[:, :, 0] = np.clip(c_base * 1.00, 0.0, 0.96)
    c_alb[:, :, 1] = np.clip(c_base * 0.995, 0.0, 0.96)
    c_alb[:, :, 2] = np.clip(c_base * 0.98, 0.0, 0.95)
    c_hgt = (n_fin - 0.5) * 0.025
    c_ao = np.clip(0.95 + (n_mac - 0.5) * 0.08, 0.82, 1.0)
    c_rgh = np.clip(0.34 + (n_mac - 0.5) * 0.14 + (n_med - 0.5) * 0.06, 0.18, 0.65)
    c_met = np.full((H, W), 0.12, dtype=np.float32)

    p_w_alb = os.path.join(TEX_DIR, "truck_cab_albedo.png")
    p_w_nrm = os.path.join(TEX_DIR, "truck_cab_normal.png")
    p_w_orm = os.path.join(TEX_DIR, "truck_cab_orm.png")
    save_png(c_alb, p_w_alb, True)
    save_png(normal_from_height(c_hgt, 1.4), p_w_nrm, False)
    save_png(np.dstack([c_ao, c_rgh, c_met]), p_w_orm, False)

    return {"box": (p_c_alb, p_c_nrm, p_c_orm), "tire": (p_t_alb, p_t_nrm, p_t_orm), "cab": (p_w_alb, p_w_nrm, p_w_orm)}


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

    t_alb, t_orm, t_nrm = load_tex(alb_p, True), load_tex(orm_p, False), load_tex(nrm_p, False)
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(t_orm.outputs["Color"], sep.inputs["Color"])
    mix_ao = nt.nodes.new("ShaderNodeMix")
    mix_ao.data_type = "RGBA"
    mix_ao.blend_type = "MULTIPLY"
    mix_ao.inputs["Factor"].default_value = 0.50
    nt.links.new(t_alb.outputs["Color"], mix_ao.inputs["A"])
    nt.links.new(sep.outputs["Red"], mix_ao.inputs["B"])
    nt.links.new(mix_ao.outputs["Result"], bsdf.inputs["Base Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nmap.inputs["Strength"].default_value = 1.0
    nt.links.new(t_nrm.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def make_solid_mat(name, rgba, metallic=0.1, roughness=0.45, alpha=1.0, spec=0.5, emission=None, em_str=0.0):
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


def append_box(bm, uv, center, size, rot_euler=(0, 0, 0), bevel=0.0, mat_idx=0):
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
        for loop in nf.loops:
            co = loop.vert.co
            loop[uv].uv = (co.y * 0.25 + 0.5, co.z * 0.35 + 0.5)
    tmp.free()


def add_tube(bm, uv, p0, p1, r0, r1=None, seg=16, mat_idx=0, cap=True):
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
        for loop in f.loops:
            loop[uv].uv = (i / seg, 0.5)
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


def make_empty(name, parent=None, loc=(0, 0, 0), rot=(0, 0, 0), size=0.22):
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
# 1. COMMERCIAL 6x4 TRUCK WHEELS (SINGLE STEER FRONT + DUAL TANDEM REAR)
# ==============================================================================
def build_truck_wheel(name, is_right, dual, mats, parent=None, loc=(0, 0, 0)):
    """Heavy commercial truck wheel (R = 0.52 m, flush at Z=0 when placed at Z=0.52)."""
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    s = 1.0 if is_right else -1.0
    # Material slots: 0=tire, 1=rim_silver, 2=black_steel, 3=chrome
    offsets = [-0.145 * s, 0.145 * s] if dual else [0.0]
    for ox in offsets:
        # Sculpted tire profile (R = 0.52 m, width = 0.27 m)
        prof = [
            (ox - 0.135, 0.30), (ox - 0.135, 0.48), (ox - 0.11, 0.52),
            (ox + 0.11, 0.52), (ox + 0.135, 0.48), (ox + 0.135, 0.30),
        ]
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
        # Rim barrel
        add_tube(bm, uv, (ox - 0.11, 0, 0), (ox + 0.11, 0, 0), 0.305, 0.305, seg=24, mat_idx=1)

    # Recessed deep-dish commercial steel wheel bowl (outer rim lip -> recessed inner dish -> raised hub + 10 lugs!)
    hx = (0.26 if dual else 0.125) * s
    # Outer rim lip ring
    add_tube(bm, uv, (hx - 0.04 * s, 0, 0), (hx, 0, 0), 0.305, 0.295, seg=28, mat_idx=1)
    # Recessed deep-dish inner face (indented inward by 0.11 m for real 3D hub depth!)
    dish_x = hx - (0.14 if dual else 0.085) * s
    add_tube(bm, uv, (hx, 0, 0), (dish_x, 0, 0), 0.285, 0.235, seg=28, mat_idx=1, cap=False)
    add_tube(bm, uv, (dish_x - 0.02 * s, 0, 0), (dish_x, 0, 0), 0.240, 0.240, seg=28, mat_idx=1)
    # Dark brake/vent cutout ring & raised central planetary axle hub + 10 chrome lug nuts!
    for k in range(6):
        a = 2.0 * math.pi * k / 6
        add_tube(bm, uv, (dish_x - 0.005 * s, math.cos(a) * 0.215, math.sin(a) * 0.215),
                 (dish_x + 0.015 * s, math.cos(a) * 0.215, math.sin(a) * 0.215), 0.028, 0.028, seg=10, mat_idx=2)
    add_tube(bm, uv, (dish_x, 0, 0), (dish_x + 0.095 * s, 0, 0), 0.115, 0.092, seg=20, mat_idx=2)
    add_tube(bm, uv, (dish_x + 0.095 * s, 0, 0), (dish_x + 0.115 * s, 0, 0), 0.072, 0.068, seg=16, mat_idx=3)
    for k in range(10):
        a = 2.0 * math.pi * k / 10
        ly, lz = math.cos(a) * 0.155, math.sin(a) * 0.155
        add_tube(bm, uv, (dish_x, ly, lz), (dish_x + 0.036 * s, ly, lz), 0.016, 0.014, seg=8, mat_idx=3)

    return make_obj(name, bm, [mats["tire"], mats["rim"], mats["black_steel"], mats["chrome"]], parent=parent, loc=loc)


# ==============================================================================
# 2. SEATED CAB CREW FIGURES (TWO LITTLE PEOPLE INSIDE CAB!)
# ==============================================================================
def build_seated_crew(name, is_driver, mats, parent=None, loc=(0, 0, 0)):
    """Stylized-realistic seated truck crew figure (visible through windshield & open doors!)."""
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    # Material slots: 0=uniform, 1=skin, 2=cap_dark, 3=boots, 4=tablet_screen
    # Local origin = hip center on seat cushion!
    # Pelvis & seated thighs extending forward (+Y)
    append_box(bm, uv, (0.0, 0.04, 0.05), (0.34, 0.26, 0.14), bevel=0.04, mat_idx=0)
    for s in (-1, 1):
        add_tube(bm, uv, (s * 0.10, 0.06, 0.04), (s * 0.12, 0.42, 0.01), 0.082, 0.068, seg=12, mat_idx=0)  # thigh
        add_tube(bm, uv, (s * 0.12, 0.42, 0.01), (s * 0.12, 0.45, -0.36), 0.064, 0.050, seg=12, mat_idx=0)  # calf
        append_box(bm, uv, (s * 0.12, 0.51, -0.40), (0.10, 0.22, 0.09), bevel=0.02, mat_idx=3)  # boot

    # Contoured humanoid torso: waist -> chest -> rounded shoulders + dark tactical vest!
    add_tube(bm, uv, (0.0, -0.01, 0.10), (0.0, -0.03, 0.50), 0.155, 0.185, seg=16, mat_idx=0)
    add_sphere(bm, uv, (0.0, -0.03, 0.46), 0.205, 0.125, 0.12, seg=14, rings=10, mat_idx=0)  # contoured shoulder yoke
    append_box(bm, uv, (0.0, 0.01, 0.34), (0.31, 0.21, 0.30), (math.radians(-6), 0, 0), bevel=0.05, mat_idx=2)  # dark vest
    # Neck, sculpted head + ears + tactical field cap & radio headset!
    add_tube(bm, uv, (0.0, -0.03, 0.54), (0.0, -0.02, 0.65), 0.054, 0.048, seg=14, mat_idx=1)
    add_sphere(bm, uv, (0.0, -0.01, 0.74), 0.092, 0.108, 0.118, seg=16, rings=12, mat_idx=1)
    add_sphere(bm, uv, (0.0, 0.04, 0.68), 0.068, 0.072, 0.062, seg=12, rings=8, mat_idx=1)  # sculpted jaw/chin
    add_sphere(bm, uv, (0.0, -0.02, 0.79), 0.098, 0.114, 0.072, seg=16, rings=10, mat_idx=2)  # cap crown
    append_box(bm, uv, (0.0, 0.10, 0.79), (0.15, 0.11, 0.016), (math.radians(8), 0, 0), bevel=0.004, mat_idx=2)  # cap visor
    for s in (-1, 1):
        add_sphere(bm, uv, (s * 0.10, -0.02, 0.73), 0.024, 0.032, 0.038, seg=10, rings=8, mat_idx=2)  # comms earcups

    # Arms: Driver holds steering wheel forward; Operator holds glowing launch-control tablet!
    if is_driver:
        for s in (-1, 1):
            add_tube(bm, uv, (s * 0.21, 0.00, 0.49), (s * 0.23, 0.24, 0.35), 0.052, 0.044, seg=10, mat_idx=0)
            add_tube(bm, uv, (s * 0.23, 0.24, 0.35), (s * 0.16, 0.44, 0.41), 0.042, 0.034, seg=10, mat_idx=0)
            add_sphere(bm, uv, (s * 0.16, 0.47, 0.42), 0.038, 0.042, 0.035, seg=10, rings=8, mat_idx=1)
    else:
        for s in (-1, 1):
            add_tube(bm, uv, (s * 0.21, 0.00, 0.49), (s * 0.22, 0.18, 0.31), 0.052, 0.044, seg=10, mat_idx=0)
            add_tube(bm, uv, (s * 0.22, 0.18, 0.31), (s * 0.12, 0.35, 0.28), 0.042, 0.034, seg=10, mat_idx=0)
            add_sphere(bm, uv, (s * 0.12, 0.37, 0.28), 0.038, 0.042, 0.035, seg=10, rings=8, mat_idx=1)
        # Ruggedized launch-control tablet in operator's hands!
        append_box(bm, uv, (0.0, 0.39, 0.30), (0.24, 0.025, 0.17), (math.radians(-38), 0, 0), bevel=0.005, mat_idx=2)
        append_box(bm, uv, (0.0, 0.378, 0.308), (0.20, 0.008, 0.13), (math.radians(-38), 0, 0), mat_idx=4)

    return make_obj(
        name, bm,
        [mats["crew_uniform"], mats["crew_skin"], mats["black_steel"], mats["tire"], mats["tablet_glow"]],
        parent=parent, loc=loc
    )


# ==============================================================================
# 3. OPENING CAB DOORS WITH WINDOWS & WEST-COAST MIRRORS (MATCHING JLTV!)
# ==============================================================================
def build_cab_door(name, is_right, mats, parent=None, loc=(0, 0, 0)):
    """Hinged commercial truck cab door (origin at front hinge edge!)."""
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    s = 1.0 if is_right else -1.0
    # Material slots: 0=cab_white, 1=black_steel, 2=glass, 3=interior, 4=chrome
    door_len = 1.08
    # Lower sculpted white door sheet metal (local Y = 0.0 at front hinge -> -1.08 at rear edge)
    append_box(bm, uv, (-s * 0.045, -door_len * 0.5, -0.26), (0.09, door_len, 0.88), bevel=0.015, mat_idx=0)
    # Dark interior door trim panel & armrest
    append_box(bm, uv, (-s * 0.095, -door_len * 0.5, -0.24), (0.02, door_len - 0.08, 0.78), bevel=0.005, mat_idx=3)
    append_box(bm, uv, (-s * 0.125, -door_len * 0.52, -0.10), (0.05, 0.34, 0.045), bevel=0.008, mat_idx=1)
    # Recessed black exterior door handle
    append_box(bm, uv, (s * 0.008, -door_len + 0.18, -0.02), (0.028, 0.16, 0.045), bevel=0.006, mat_idx=1)
    # Upper window frame pillars (front A-pillar edge, rear B-pillar edge, top roof rail)
    append_box(bm, uv, (-s * 0.040, -0.04, 0.50), (0.08, 0.08, 0.68), bevel=0.008, mat_idx=0)
    append_box(bm, uv, (-s * 0.040, -door_len + 0.04, 0.50), (0.08, 0.08, 0.68), bevel=0.008, mat_idx=0)
    append_box(bm, uv, (-s * 0.040, -door_len * 0.5, 0.82), (0.08, door_len, 0.07), bevel=0.008, mat_idx=0)
    # Clear side door window glass
    append_box(bm, uv, (-s * 0.040, -door_len * 0.5, 0.49), (0.016, door_len - 0.14, 0.60), mat_idx=2)
    # Commercial West-Coast wing mirror mounted on door (swings cleanly with door!)
    add_tube(bm, uv, (s * 0.01, -0.10, 0.68), (s * 0.24, -0.06, 0.68), 0.014, 0.014, seg=8, mat_idx=1)
    add_tube(bm, uv, (s * 0.01, -0.10, 0.24), (s * 0.24, -0.06, 0.24), 0.014, 0.014, seg=8, mat_idx=1)
    append_box(bm, uv, (s * 0.24, -0.06, 0.46), (0.055, 0.13, 0.42), bevel=0.012, mat_idx=1)
    append_box(bm, uv, (s * 0.23, -0.13, 0.46), (0.04, 0.012, 0.36), mat_idx=4)  # reflective glass

    return make_obj(
        name, bm,
        [mats["cab_white"], mats["black_steel"], mats["glass"], mats["interior"], mats["chrome"]],
        parent=parent, loc=loc
    )


# ==============================================================================
# 4. MAIN SHAHED 5-CELL TRUCK LAUNCHER BUILDER
# ==============================================================================
def build_shahed_launcher():
    tex = generate_textures()

    mats = {
        "box": make_pbr_mat("Launcher_BoxGrey", *tex["box"]),
        "tire": make_pbr_mat("Launcher_Tire", *tex["tire"]),
        "cab_white": make_pbr_mat("Launcher_CabWhite", *tex["cab"]),
        "black_steel": make_solid_mat("Launcher_BlackSteel", (0.08, 0.09, 0.10), metallic=0.55, roughness=0.48),
        "dark_grey": make_solid_mat("Launcher_DarkGrey", (0.20, 0.21, 0.23), metallic=0.35, roughness=0.56),
        "rim": make_solid_mat("Launcher_RimSilver", (0.68, 0.70, 0.72), metallic=0.82, roughness=0.32),
        "chrome": make_solid_mat("Launcher_Chrome", (0.86, 0.88, 0.90), metallic=0.96, roughness=0.10),
        "glass": make_solid_mat("Launcher_Glass", (0.08, 0.12, 0.15), metallic=0.10, roughness=0.04, alpha=0.32, spec=0.95),
        "interior": make_solid_mat("Launcher_Interior", (0.12, 0.13, 0.14), metallic=0.05, roughness=0.78),
        "headlight": make_solid_mat("Launcher_Headlight", (0.95, 0.96, 0.92), metallic=0.1, roughness=0.12, emission=(1.0, 0.96, 0.86), em_str=2.2),
        "amber": make_solid_mat("Launcher_Amber", (0.95, 0.52, 0.05), metallic=0.1, roughness=0.22, emission=(1.0, 0.50, 0.05), em_str=1.5),
        "taillight": make_solid_mat("Launcher_Taillight", (0.78, 0.06, 0.05), metallic=0.1, roughness=0.20, emission=(0.9, 0.05, 0.04), em_str=1.6),
        "crew_uniform": make_solid_mat("Crew_Uniform", (0.32, 0.34, 0.24), metallic=0.02, roughness=0.82),
        "crew_skin": make_solid_mat("Crew_Skin", (0.72, 0.54, 0.42), metallic=0.0, roughness=0.62),
        "tablet_glow": make_solid_mat("Crew_TabletScreen", (0.12, 0.78, 0.45), metallic=0.0, roughness=0.2, emission=(0.15, 0.85, 0.45), em_str=1.8),
        "box_interior": make_solid_mat("Launcher_BoxInterior", (0.24, 0.25, 0.27), metallic=0.30, roughness=0.65),
    }

    root = make_empty("ShahedLauncher", size=0.5)

    # ==========================================================================
    # A. 6x4 WHEELS & FRONT STEERING PIVOTS (MATCHING NMESIS!)
    # ==========================================================================
    fl_steer = make_empty("Wheel_FL_Steer", parent=root, loc=(-1.06, 2.68, 0.52))
    build_truck_wheel("Wheel_FL", is_right=False, dual=False, mats=mats, parent=fl_steer)
    fr_steer = make_empty("Wheel_FR_Steer", parent=root, loc=( 1.06, 2.68, 0.52))
    build_truck_wheel("Wheel_FR", is_right=True, dual=False, mats=mats, parent=fr_steer)

    build_truck_wheel("Wheel_ML", is_right=False, dual=True, mats=mats, parent=root, loc=(-1.02, -1.25, 0.52))
    build_truck_wheel("Wheel_MR", is_right=True,  dual=True, mats=mats, parent=root, loc=( 1.02, -1.25, 0.52))
    build_truck_wheel("Wheel_RL", is_right=False, dual=True, mats=mats, parent=root, loc=(-1.02, -2.55, 0.52))
    build_truck_wheel("Wheel_RR", is_right=True,  dual=True, mats=mats, parent=root, loc=( 1.02, -2.55, 0.52))

    # ==========================================================================
    # B. TRUCK CHASSIS, FLATBED, WHITE COE CAB & HOLLOW INTERIOR
    # ==========================================================================
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    # Material slots: 0=cab_white, 1=black_steel, 2=dark_grey, 3=glass, 4=interior, 5=headlight, 6=amber, 7=taillight, 8=chrome
    truck_mats = [mats["cab_white"], mats["black_steel"], mats["dark_grey"], mats["glass"],
                  mats["interior"], mats["headlight"], mats["amber"], mats["taillight"], mats["chrome"]]

    # Twin black ladder frame rails (Y = -3.85 .. +3.95 m) + axles + differentials
    for s in (-1, 1):
        append_box(bm, uv, (s * 0.44, 0.05, 0.88), (0.12, 7.80, 0.24), mat_idx=1)
    for ay in (2.68, -1.25, -2.55):
        add_tube(bm, uv, (-0.98, ay, 0.52), (0.98, ay, 0.52), 0.085, 0.085, seg=14, mat_idx=1)
        add_sphere(bm, uv, (0.0, ay, 0.52), 0.17, 0.16, 0.16, seg=12, rings=8, mat_idx=1)
    # Driveshaft
    add_tube(bm, uv, (0.0, 1.80, 0.62), (0.0, -2.55, 0.52), 0.05, 0.05, seg=12, mat_idx=1)

    # Steel Flatbed Deck (Y = -3.85 .. +1.55 m, Z = 1.04..1.14 m)
    append_box(bm, uv, (0.0, -1.15, 1.08), (2.42, 5.42, 0.10), bevel=0.015, mat_idx=1)
    # Side fuel tank, white tool/battery boxes & air cylinder between front & tandem rear axles (ref5 & ref6!)
    append_box(bm, uv, (-0.92, 0.10, 0.72), (0.48, 1.25, 0.54), bevel=0.03, mat_idx=0)  # left white battery/storage box
    append_box(bm, uv, ( 0.92, 0.10, 0.72), (0.50, 1.35, 0.54), bevel=0.03, mat_idx=0)  # right fuel/hydraulic tank
    add_tube(bm, uv, (-0.88, 1.35, 0.60), (-0.88, 1.35, 0.98), 0.21, 0.21, seg=16, mat_idx=0)  # air cleaner drum (ref5!)
    # Curved commercial tandem rear wheel-arch mudguards (matching ref5 & ref6!)
    for s in (-1, 1):
        for my in (-1.25, -2.55):
            n_arc = 10
            for k in range(n_arc):
                a0 = math.radians(-18.0 + k * (216.0 / n_arc))
                a1 = math.radians(-18.0 + (k + 1) * (216.0 / n_arc))
                am = 0.5 * (a0 + a1)
                ry, rz = my + math.cos(am) * 0.59, 0.52 + math.sin(am) * 0.59
                if rz < 0.58:
                    continue
                seg_l = 0.59 * (a1 - a0) + 0.02
                append_box(bm, uv, (s * 1.02, ry, rz), (0.64, seg_l, 0.055), (am - math.pi * 0.5, 0, 0), bevel=0.008, mat_idx=0)
            append_box(bm, uv, (s * 1.02, my - 0.59, 0.62), (0.60, 0.035, 0.44), mat_idx=1)
    append_box(bm, uv, (0.0, -3.92, 0.76), (2.36, 0.14, 0.18), bevel=0.02, mat_idx=1)
    for s in (-1, 1):
        append_box(bm, uv, (s * 0.96, -4.00, 0.76), (0.28, 0.04, 0.11), mat_idx=7)  # taillights
    add_tube(bm, uv, (0.55, -3.40, 0.58), (0.55, -4.15, 0.54), 0.055, 0.055, seg=12, mat_idx=2)  # exhaust tailpipe

    # ---- MODERN WHITE CAB-OVER-ENGINE (COE) TRUCK CAB (Y = +1.75 .. +4.05 m, ref5 & ref6!) ----
    # Cab floor pan & lower front nose apron
    append_box(bm, uv, (0.0, 2.90, 1.18), (2.36, 2.26, 0.16), bevel=0.02, mat_idx=0)
    # Sculpted front bumper, dark recessed headlight bezels with stone-guard bars & tow shackles (ref6!)
    append_box(bm, uv, (0.0, 4.02, 0.88), (2.40, 0.28, 0.42), bevel=0.04, mat_idx=0)
    append_box(bm, uv, (0.0, 4.15, 0.72), (1.30, 0.05, 0.14), bevel=0.01, mat_idx=1)  # lower bumper air intake
    for s in (-1, 1):
        append_box(bm, uv, (s * 0.90, 4.13, 0.92), (0.44, 0.06, 0.20), bevel=0.01, mat_idx=1)  # dark headlight housing
        append_box(bm, uv, (s * 0.88, 4.155, 0.92), (0.34, 0.03, 0.13), bevel=0.008, mat_idx=5)  # headlight lens
        append_box(bm, uv, (s * 1.09, 4.150, 0.92), (0.07, 0.05, 0.13), mat_idx=6)  # amber turn signal
        # Thin steel stone-guard bars over headlight (ref6!)
        for gz_h in (0.87, 0.92, 0.97):
            append_box(bm, uv, (s * 0.90, 4.175, gz_h), (0.44, 0.012, 0.012), mat_idx=2)
        add_tube(bm, uv, (s * 0.36, 4.14, 0.78), (s * 0.36, 4.24, 0.78), 0.032, 0.032, seg=10, mat_idx=1)  # tow hooks
    # Front cab lower face (Y = +3.94 m, Z = 1.08..2.02 m) with dark sculpted grille surround & 3 slats (ref6!)
    append_box(bm, uv, (0.0, 3.92, 1.54), (2.32, 0.24, 0.96), bevel=0.05, mat_idx=0)
    append_box(bm, uv, (0.0, 4.035, 1.48), (1.72, 0.03, 0.62), bevel=0.015, mat_idx=2)  # dark grille recess
    for gz, gw in ((1.26, 1.32), (1.48, 1.50), (1.70, 1.66)):
        append_box(bm, uv, (0.0, 4.055, gz), (gw, 0.045, 0.10), bevel=0.01, mat_idx=1)
    # Curved circular dark front wheel-arch fenders & contoured boarding steps (matching ref5 & ref6!)
    for s in (-1, 1):
        n_fa = 12
        for k in range(n_fa):
            a0 = math.radians(-15.0 + k * (210.0 / n_fa))
            a1 = math.radians(-15.0 + (k + 1) * (210.0 / n_fa))
            am = 0.5 * (a0 + a1)
            ry, rz = 2.68 + math.cos(am) * 0.61, 0.52 + math.sin(am) * 0.61
            if rz < 0.56:
                continue
            seg_l = 0.61 * (a1 - a0) + 0.025
            append_box(bm, uv, (s * 1.18, ry, rz), (0.24, seg_l, 0.075), (am - math.pi * 0.5, 0, 0), bevel=0.012, mat_idx=2)
        append_box(bm, uv, (s * 1.12, 3.40, 0.68), (0.18, 0.36, 0.055), bevel=0.01, mat_idx=1)  # entry step

    # Cab Rear Wall, Roof Cap, Seamless Corner A-Pillars (+9 deg backward rake!), B-Pillars & Side Panels
    append_box(bm, uv, (0.0, 1.82, 2.06), (2.36, 0.14, 1.78), bevel=0.03, mat_idx=0)  # rear cab wall
    append_box(bm, uv, (0.0, 2.80, 2.94), (2.34, 2.06, 0.16), bevel=0.05, mat_idx=0)  # cab roof
    append_box(bm, uv, (0.0, 3.84, 2.92), (2.26, 0.14, 0.08), (math.radians(12), 0, 0), bevel=0.015, mat_idx=1)  # dark sun visor brow
    # Black air intake snorkel tower behind cab (ref5!)
    append_box(bm, uv, (0.0, 1.68, 2.04), (0.68, 0.16, 1.62), bevel=0.02, mat_idx=1)
    # Seamless Front Corner Pillars (ZERO notch/gap at lower A-pillar!) + side panels
    for s in (-1, 1):
        append_box(bm, uv, (s * 1.13, 3.88, 2.45), (0.12, 0.18, 0.96), (math.radians(9), 0, 0), bevel=0.022, mat_idx=0)
        append_box(bm, uv, (s * 1.13, 3.74, 1.56), (0.14, 0.62, 0.94), bevel=0.025, mat_idx=0)  # fills lower corner seam completely!
        append_box(bm, uv, (s * 1.14, 2.02, 2.06), (0.10, 0.44, 1.76), bevel=0.015, mat_idx=0)
        append_box(bm, uv, (s * 1.14, 3.56, 2.46), (0.10, 0.48, 0.88), bevel=0.015, mat_idx=0)
    # Panoramic Raked Clear Windshield (+9 deg backward rake!) + Black Rubber Gasket + Twin Wipers
    append_box(bm, uv, (0.0, 3.86, 2.46), (2.14, 0.025, 0.86), (math.radians(9), 0, 0), mat_idx=3)
    append_box(bm, uv, (0.0, 3.94, 2.02), (2.22, 0.06, 0.07), mat_idx=1)  # bottom rubber gasket
    append_box(bm, uv, (0.0, 3.79, 2.87), (2.20, 0.06, 0.06), mat_idx=1)  # top rubber gasket
    for wx in (-0.45, 0.35):
        append_box(bm, uv, (wx, 3.96, 2.12), (0.48, 0.02, 0.025), (0, math.radians(14), 0), mat_idx=1)  # wipers

    # ---- HOLLOW CAB INTERIOR (DASHBOARD, STEERING WHEEL, TWO SEATS) ----
    append_box(bm, uv, (0.0, 3.52, 1.78), (2.14, 0.54, 0.48), bevel=0.03, mat_idx=4)  # dashboard
    # Steering column & steering wheel on left (driver side, X = -0.56)
    add_tube(bm, uv, (-0.56, 3.45, 1.66), (-0.56, 3.12, 1.94), 0.036, 0.032, seg=12, mat_idx=1)
    for k in range(16):
        a0 = 2.0 * math.pi * k / 16
        a1 = 2.0 * math.pi * (k + 1) / 16
        r_sw = 0.21
        p0 = Vector((-0.56 + math.cos(a0) * r_sw, 3.10 + math.sin(a0) * r_sw * 0.45, 1.96 + math.sin(a0) * r_sw * 0.88))
        p1 = Vector((-0.56 + math.cos(a1) * r_sw, 3.10 + math.sin(a1) * r_sw * 0.45, 1.96 + math.sin(a1) * r_sw * 0.88))
        add_tube(bm, uv, p0, p1, 0.018, 0.018, seg=8, mat_idx=1, cap=False)
    # Twin high-back commercial truck seats
    for sx in (-0.56, 0.56):
        append_box(bm, uv, (sx, 2.66, 1.48), (0.50, 0.52, 0.14), bevel=0.03, mat_idx=4)  # cushion
        append_box(bm, uv, (sx, 2.38, 1.92), (0.48, 0.14, 0.78), (math.radians(-8), 0, 0), bevel=0.03, mat_idx=4)  # backrest
        append_box(bm, uv, (sx, 2.66, 1.32), (0.32, 0.32, 0.24), mat_idx=1)  # seat pedestal

    # Rear container hinge clevis brackets on flatbed at Y = -3.55, Z = 1.12
    for sx in (-0.88, 0.88):
        append_box(bm, uv, (sx, -3.55, 1.16), (0.14, 0.28, 0.18), bevel=0.01, mat_idx=1)
        add_tube(bm, uv, (sx - 0.12, -3.55, 1.16), (sx + 0.12, -3.55, 1.16), 0.035, 0.035, seg=12, mat_idx=8)

    # Fixed outer outrigger housings on chassis (4 corners)
    for ox, oy in ((-1.18, 1.28), (1.18, 1.28), (-1.18, -3.62), (1.18, -3.62)):
        append_box(bm, uv, (ox, oy, 0.92), (0.18, 0.18, 0.54), bevel=0.01, mat_idx=1)

    make_obj("Truck_Chassis_Cab", bm, truck_mats, parent=root)

    # Light & Seat Empties
    make_empty("Headlight_L", parent=root, loc=(-0.92, 4.18, 0.92), size=0.15)
    make_empty("Headlight_R", parent=root, loc=( 0.92, 4.18, 0.92), size=0.15)
    make_empty("Taillight_L", parent=root, loc=(-0.96, -4.04, 0.76), size=0.15)
    make_empty("Taillight_R", parent=root, loc=( 0.96, -4.04, 0.76), size=0.15)
    make_empty("Seat_FL", parent=root, loc=(-0.56, 2.64, 1.56), size=0.16)
    make_empty("Seat_FR", parent=root, loc=( 0.56, 2.64, 1.56), size=0.16)

    # Two Seated Little Crew People Inside Cab!
    build_seated_crew("Crew_Driver",   is_driver=True,  mats=mats, parent=root, loc=(-0.56, 2.64, 1.56))
    build_seated_crew("Crew_Operator", is_driver=False, mats=mats, parent=root, loc=( 0.56, 2.64, 1.56))

    # Opening Cab Doors (matching JLTV pivot & rotation convention!)
    door_fl = build_cab_door("Door_FL", is_right=False, mats=mats, parent=root, loc=(-1.18, 3.32, 1.88))
    door_fr = build_cab_door("Door_FR", is_right=True,  mats=mats, parent=root, loc=( 1.18, 3.32, 1.88))

    # 4 Telescoping Stabilizer Outrigger Legs (stowed retracted at Z=1.22 -> extend down to Z=0.67 when firing!)
    outriggers = []
    for o_name, ox, oy in [("Outrigger_FL", -1.18, 1.28), ("Outrigger_FR", 1.18, 1.28),
                           ("Outrigger_RL", -1.18, -3.62), ("Outrigger_RR", 1.18, -3.62)]:
        bm_o = bmesh.new()
        uv_o = bm_o.loops.layers.uv.new("UVMap")
        add_tube(bm_o, uv_o, (0, 0, 0.15), (0, 0, -0.62), 0.048, 0.048, seg=12, mat_idx=0)
        append_box(bm_o, uv_o, (0, 0, -0.65), (0.24, 0.24, 0.05), bevel=0.008, mat_idx=1)  # ground pad
        outriggers.append(make_obj(o_name, bm_o, [mats["chrome"], mats["black_steel"]], parent=root, loc=(ox, oy, 1.22)))

    # ==========================================================================
    # C. TILTING 5-CELL DISGUISED CONTAINER LAUNCHER (NLU_Elev, MATCHING NMESIS!)
    # ==========================================================================
    # Rear hinge at (0.0, -3.55, 1.16); positive +X rotation tilts container UP (+36 deg launch-ready)!
    nlu = make_empty("NLU_Elev", parent=root, loc=(0.0, -3.55, 1.16), size=0.45)

    # Local container coordinates:
    #   Y_loc: -0.30 (rear bulkhead) .. +5.15 (front bulkhead behind cab) -> L = 5.45 m
    #   X_loc: -1.275 .. +1.275 -> W = 2.55 m (exact commercial ISO width, fits 2.50 m Shahed wingspan!)
    #   Z_loc:  0.00 (floor truss) .. +2.82 (roof top) -> H = 2.82 m (stowed truck H = 3.98 m!)
    bm_c = bmesh.new()
    uv_c = bm_c.loops.layers.uv.new("UVMap")
    # Material slots: 0=box (corrugated grey), 1=black_steel, 2=box_interior, 3=chrome
    box_mats = [mats["box"], mats["black_steel"], mats["box_interior"], mats["chrome"]]

    # Structural waffle/truss steel floor grid (matching ref6 underside!)
    for ix in np.linspace(-1.20, 1.20, 5):
        append_box(bm_c, uv_c, (float(ix), 2.42, 0.06), (0.10, 5.42, 0.12), mat_idx=1)
    for iy in np.linspace(-0.26, 5.10, 10):
        append_box(bm_c, uv_c, (0.0, float(iy), 0.06), (2.52, 0.10, 0.12), mat_idx=1)
    # Corrugated Left & Right Side Walls (thin walls so 2.50 m Shahed wings fit inside!)
    for s in (-1, 1):
        append_box(bm_c, uv_c, (s * 1.26, 2.42, 1.44), (0.045, 5.42, 2.74), mat_idx=0)
        # Upper roof guide rail channel for the collapsing accordion cover!
        append_box(bm_c, uv_c, (s * 1.24, 2.42, 2.80), (0.09, 5.44, 0.08), mat_idx=1)
    # Front Bulkhead Wall (behind cab, Y_loc = +5.12) & Rear Lower Bulkhead (Y_loc = -0.28)
    append_box(bm_c, uv_c, (0.0, 5.12, 1.44), (2.54, 0.06, 2.76), mat_idx=0)
    append_box(bm_c, uv_c, (0.0, -0.28, 0.62), (2.54, 0.06, 1.12), mat_idx=0)
    # Perimeter steel corner posts & ISO top/bottom corner castings
    for sx in (-1.24, 1.24):
        for sy in (-0.26, 5.10):
            append_box(bm_c, uv_c, (sx, sy, 1.44), (0.10, 0.10, 2.82), mat_idx=1)

    # 5 Internal Black Steel Stacked Launch Rails (ZERO front-bulkhead or floor-truss propeller pokethrough!)
    # Rail angle a = 46 deg relative to container floor (3.50*sin(46)=2.52 m < 2.82 m, 3.50*cos(46)=2.43 m!)
    #   When elevated (NLU_Elev = +34 deg): drones point AFT & UP at +12 deg launch elevation out the open roof!
    rail_angle = math.radians(46.0)
    dir_rail = Vector((0.0, -math.cos(rail_angle), math.sin(rail_angle)))  # tail -> nose direction in NLU_Elev local space!
    # 5 rail centers shifted safely aft of front bulkhead (Y_loc=5.12): tail of Slot 1 sits at Y_loc = 3.56 + 1.22 = 4.78 < 5.12!
    slot_ys = [3.56, 2.88, 2.20, 1.52, 0.84]
    for idx, sy in enumerate(slot_ys, start=1):
        rc = Vector((0.0, sy, 1.58))
        # Twin black steel guide rail beams + cross-bracing ladder truss under each drone!
        for rx in (-0.52, 0.52):
            p0 = rc - dir_rail * 1.45 + Vector((rx, 0.0, -0.18))
            p1 = rc + dir_rail * 1.45 + Vector((rx, 0.0, -0.18))
            add_tube(bm_c, uv_c, p0, p1, 0.032, 0.032, seg=8, mat_idx=1)
        for t_c in (-1.2, -0.4, 0.4, 1.2):
            pc = rc + dir_rail * t_c + Vector((0.0, 0.0, -0.18))
            add_tube(bm_c, uv_c, pc + Vector((-1.18, 0, 0)), pc + Vector((1.18, 0, 0)), 0.024, 0.024, seg=8, mat_idx=1)

        # Named Drone Launch Mount Empty (oriented so child shahed136.gltf +Y nose aligns with dir_rail!)
        # In Blender: rotate Z by 180 deg (nose points -Y), then pitch nose UP by +52 deg around local X ->
        # Actually let's compute exact Euler from orthonormal basis!
        y_ax = dir_rail.normalized()
        x_ax = Vector((-1.0, 0.0, 0.0))  # starboard of aft-facing drone is truck -X!
        z_ax = x_ax.cross(y_ax).normalized()
        rot_m = Matrix((x_ax, y_ax, z_ax)).transposed()
        slot_eul = rot_m.to_euler("XYZ")
        make_empty(f"Drone_Slot_{idx}", parent=nlu, loc=tuple(rc), rot=tuple(slot_eul), size=0.28)

    make_obj("Launcher_Container", bm_c, box_mats, parent=nlu)

    # ==========================================================================
    # D. RETRACTING COLLAPSING ACCORDION ROOF COVER (Roof_Panel_1..5, ref5!)
    # ==========================================================================
    # 5 segmented corrugated roof panels spanning Y_loc = +5.10 (front/top) down to -0.26 (rear)
    # Each panel slides upward toward Y_loc = +5.05 and folds +/-78 deg into a compact accordion bundle!
    make_empty("Roof_Retract_Anchor", parent=nlu, loc=(0.0, 5.05, 2.84), size=0.22)
    roof_panels = []
    panel_len = 5.36 / 5.0  # 1.072 m per slat
    for p_idx in range(5):
        y_front_edge = 5.10 - p_idx * panel_len
        bm_p = bmesh.new()
        uv_p = bm_p.loops.layers.uv.new("UVMap")
        # Panel extends from local Y = 0.0 (front hinge) to -panel_len
        append_box(bm_p, uv_p, (0.0, -panel_len * 0.5, 0.025), (2.46, panel_len - 0.015, 0.045), bevel=0.006, mat_idx=0)
        # Black steel hinge rib along front edge
        append_box(bm_p, uv_p, (0.0, -0.02, 0.045), (2.48, 0.04, 0.03), mat_idx=1)
        p_obj = make_obj(
            f"Roof_Panel_{p_idx + 1}", bm_p, [mats["box"], mats["black_steel"]],
            parent=nlu, loc=(0.0, y_front_edge, 2.82)
        )
        roof_panels.append(p_obj)

    # ==========================================================================
    # E. TELESCOPING HYDRAULIC LIFT RAM (Hydraulic_Barrel & Hydraulic_Piston)
    # ==========================================================================
    bm_hb = bmesh.new()
    uv_hb = bm_hb.loops.layers.uv.new("UVMap")
    add_tube(bm_hb, uv_hb, (0, 0, 0), (0, 0, 1.35), 0.088, 0.088, seg=18, mat_idx=0)
    add_tube(bm_hb, uv_hb, (0, 0, 1.30), (0, 0, 1.40), 0.105, 0.098, seg=18, mat_idx=1)
    hyd_barrel = make_obj("Hydraulic_Barrel", bm_hb, [mats["black_steel"], mats["dark_grey"]], parent=root, loc=(0.0, -1.12, 1.12))

    bm_hp = bmesh.new()
    uv_hp = bm_hp.loops.layers.uv.new("UVMap")
    add_tube(bm_hp, uv_hp, (0, 0, 0), (0, 0, 1.35), 0.056, 0.056, seg=16, mat_idx=0)
    hyd_piston = make_obj("Hydraulic_Piston", bm_hp, [mats["chrome"]], parent=hyd_barrel, loc=(0.0, 0.0, 0.0))

    # ==========================================================================
    # F. LOW-POLY FAR LOD (Shahed_Launcher_Far ~84 tris)
    # ==========================================================================
    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    append_box(bm_f, uv_f, (0.0, 2.90, 1.90), (2.38, 2.25, 2.15), mat_idx=0)
    append_box(bm_f, uv_f, (0.0, -1.12, 2.52), (2.54, 5.42, 2.78), mat_idx=1)
    append_box(bm_f, uv_f, (0.0, -1.12, 0.72), (2.30, 7.60, 0.70), mat_idx=2)
    make_obj("Shahed_Launcher_Far", bm_f, [mats["cab_white"], mats["box"], mats["black_steel"]], parent=root)

    return root, nlu, roof_panels, (door_fl, door_fr), outriggers, (hyd_barrel, hyd_piston)


def pose_hydraulics(hyd_barrel, hyd_piston, nlu_elev_deg):
    """Aim and telescope hydraulic lift ram smoothly from flatbed base to container underside."""
    pivot = Vector((0.0, -3.55, 1.16))
    p_base = Vector((0.0, -1.12, 1.12))
    local_attach = Vector((0.0, 2.43, 0.02))
    rot_m = Matrix.Rotation(math.radians(nlu_elev_deg), 4, "X")
    p_top = pivot + (rot_m @ local_attach)
    dv = p_top - p_base
    dist = dv.length
    if dist < 0.15:
        hyd_barrel.hide_render = True
        hyd_piston.hide_render = True
        return
    hyd_barrel.hide_render = False
    hyd_piston.hide_render = False
    hyd_barrel.location = p_base
    hyd_barrel.rotation_euler = dv.to_track_quat("Z", "Y").to_euler()
    hyd_piston.location = (0.0, 0.0, max(0.0, dist - 1.35))


def pose_roof_cover(roof_panels, retracted=False):
    """Stow flat (closed) or collapse cleanly into a compact pleated accordion cover seated on the top-front rail (ref5!)."""
    panel_len = 5.36 / 5.0
    for idx, p in enumerate(roof_panels):
        if not retracted:
            p.location = (0.0, 5.10 - idx * panel_len, 2.82)
            p.rotation_euler = (0.0, 0.0, 0.0)
            p.scale = (1.0, 1.0, 1.0)
        else:
            # Neatly seated compact pleated accordion stack tucked against the top-front header (Z_loc = 2.80, matching ref5!)
            p.location = (0.0, 5.08 - idx * 0.14, 2.80)
            p.rotation_euler = (math.radians(32.0 if idx % 2 == 0 else -32.0), 0.0, 0.0)
            p.scale = (1.0, 0.24, 1.0)


# ==============================================================================
# EXPORT & 5 STUDIO VERIFICATION RENDERS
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

    # Subtle matte ground studio floor so truck tires & outriggers ground cleanly!
    bpy.ops.mesh.primitive_plane_add(size=80.0, location=(0.0, 0.0, 0.0))
    fl = bpy.context.active_object
    fl.name = "StudioFloor"
    mf = make_solid_mat("StudioFloorMat", (0.36, 0.38, 0.41), metallic=0.0, roughness=0.88)
    fl.data.materials.append(mf)

    def add_area(name, loc, target, energy, sx, sy, color=(1, 1, 1)):
        ld = bpy.data.lights.new(name, type="AREA")
        ld.energy, ld.shape, ld.size, ld.size_y, ld.color = energy, "RECTANGLE", sx, sy, color
        lo = bpy.data.objects.new(name, ld)
        lo.location = loc
        lo.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        sc.collection.objects.link(lo)

    add_area("KeyLight",  (12.0, 12.0, 16.0), (0.0, 0.0, 2.0), 16000, 8.0, 6.0, (1.0, 0.98, 0.94))
    add_area("FillLight", (-13.0, 8.0, 7.0),  (0.0, 0.0, 2.0), 6500, 9.0, 6.0, (0.82, 0.90, 1.0))
    add_area("RimLight",  (-8.0, -14.0, 11.0),(0.0, 0.0, 2.0), 9500, 8.0, 5.0, (0.95, 0.98, 1.0))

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


def add_blue_launch_flame(parent_obj, loc):
    """Nulka-style tapered cobalt-blue & white-hot Mach-diamond RATO rocket plume aligned to canted nozzle!"""
    bm_fl = bmesh.new()
    uv_fl = bm_fl.loops.layers.uv.new("UVMap")
    # Tapered spindle-shaped rocket exhaust plume (narrow at nozzle -> expands -> tapers cleanly to point, ZERO clipping!)
    add_tube(bm_fl, uv_fl, (0, 0.0, 0), (0, -0.55, 0), 0.055, 0.145, seg=18, mat_idx=0)
    add_tube(bm_fl, uv_fl, (0, -0.55, 0), (0, -1.65, 0), 0.145, 0.015, seg=18, mat_idx=0)
    add_tube(bm_fl, uv_fl, (0, 0.0, 0), (0, -0.35, 0), 0.036, 0.072, seg=16, mat_idx=1)
    add_tube(bm_fl, uv_fl, (0, -0.35, 0), (0, -0.95, 0), 0.072, 0.010, seg=16, mat_idx=1)
    m_blue = make_solid_mat("Flame_Blue", (0.04, 0.36, 1.0), alpha=0.80, emission=(0.06, 0.45, 1.0), em_str=14.0)
    m_core = make_solid_mat("Flame_Core", (0.82, 0.95, 1.0), alpha=0.95, emission=(0.86, 0.97, 1.0), em_str=26.0)
    return make_obj("Demo_BlueFlame", bm_fl, [m_blue, m_core], parent=parent_obj, loc=loc, rot=(math.radians(-20.0), 0.0, 0.0))


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    root, nlu, roof_panels, (door_fl, door_fr), outriggers, (hyd_barrel, hyd_piston) = build_shahed_launcher()
    # Export in clean stowed neutral pose (NLU_Elev=0, roof closed, doors closed, outriggers retracted!)
    pose_hydraulics(hyd_barrel, hyd_piston, 0.0)
    pose_roof_cover(roof_panels, retracted=False)
    export_gltf(root, os.path.join(OUT_DIR, "shahed_launcher.gltf"))

    for o in root.children_recursive:
        if o.name.endswith("_Far"):
            o.hide_render = True

    # Import 5 standalone shahed136.gltf drones onto Drone_Slot_1..5 for authentic preview renders!
    shahed_path = os.path.join(ROOT, "assets", "weapons", "shahed136", "shahed136.gltf")
    drone_roots = []
    for idx in range(1, 6):
        slot = next(o for o in root.children_recursive if o.name == f"Drone_Slot_{idx}")
        before = set(bpy.data.objects)
        bpy.ops.import_scene.gltf(filepath=shahed_path)
        added = [o for o in bpy.data.objects if o not in before]
        for o in added:
            if o.name.endswith("_Far") or "Shahed_Far" in o.name:
                o.hide_render = True
        d_root = next(o for o in added if o.parent is None)
        d_root.parent = slot
        d_root.location = (0.0, 0.0, 0.0)
        d_root.rotation_euler = (0.0, 0.0, 0.0)
        drone_roots.append(d_root)

    sc, cam = setup_studio_eevee()

    def render(fn):
        sc.render.filepath = os.path.join(PREVIEW_DIR, fn)
        bpy.ops.render.render(write_still=True)

    # VIEW 1: Stowed Disguised Commercial Box Truck (3/4 front-left)
    aim_cam(cam, (-8.8, 9.6, 4.2), (0.0, 0.2, 1.9), lens=46.0)
    render("shahed_launcher_1_stowed_34.png")

    # VIEW 2: Elevated Launch-Ready (NLU_Elev=+34 deg, collapsing roof retracted upward, 4 outriggers & hydraulic ram deployed!)
    nlu.rotation_euler = (math.radians(34.0), 0.0, 0.0)
    pose_hydraulics(hyd_barrel, hyd_piston, 34.0)
    pose_roof_cover(roof_panels, retracted=True)
    for o in outriggers:
        o.location.z = 0.67  # footpad flush at Z=0.0!
    aim_cam(cam, (-11.6, 11.4, 5.4), (0.0, -0.5, 3.0), lens=42.0)
    render("shahed_launcher_2_elevated_34.png")

    # VIEW 3: Elevated Side Profile (100% uncropped, matching ref5_launcher_side_elevated.png!)
    aim_cam(cam, (-17.2, -0.4, 3.4), (0.0, -0.4, 3.0), lens=44.0)
    render("shahed_launcher_3_side_elevated.png")

    # VIEW 4: Cab Close-Up with BOTH Doors Swung Open showing BOTH Crew_Driver & Crew_Operator!
    door_fl.rotation_euler = (0.0, 0.0, math.radians(-68.0))
    door_fr.rotation_euler = (0.0, 0.0, math.radians( 68.0))
    aim_cam(cam, (-3.6, 6.8, 2.7), (0.0, 2.8, 1.90), lens=45.0)
    render("shahed_launcher_4_cab_doors_crew.png")

    # VIEW 5: Aft-Quarter Live Launch Demo (Top Shahed launching off Rail 1 with Nulka-style Blue Rocket Flame!)
    door_fl.rotation_euler = (0.0, 0.0, 0.0)
    door_fr.rotation_euler = (0.0, 0.0, 0.0)
    drone_roots[0].location = (0.0, 3.8, 0.0)  # Launching cleanly out the open roof!
    add_blue_launch_flame(drone_roots[0], (0.0, -1.35, -0.26))
    aim_cam(cam, (6.5, -11.5, 5.2), (0.0, -2.5, 3.8), lens=42.0)
    render("shahed_launcher_5_launch_blue_flame.png")

    print("ALL 5 SHAHED LAUNCHER TRUCK STUDIO PREVIEWS RENDERED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
