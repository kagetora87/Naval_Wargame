r"""USMC AN/TPS-80 G/ATOR Towed AESA Radar & Oshkosh MTVR MK23 7-Ton 6x6 Prime Mover — 1:1 Blender 5.2 Generator.

Built for Naval Wargame (EABO Thread ready).
Outputs:
  - assets/vehicles/gator/gator_system.gltf  (LOD0 + GATOR_Far, 6x6 MTVR with 6 wheels, opening Door_L/R, Crew_Driver/Passenger, Headlight_L/R, twin 60kW PEG generators; articulated Trailer_Hitch_Pivot with 2 trailer wheels, 4 deployable Outrigger_FL/FR/RL/RR jacks, 360-deg Radar_Azimuth_Pivot, hydraulic Radar_Elevation_Pivot 0..74 deg, and EABO Sensor_Radar_Origin/Power_Cable_Socket hooks)
  - 4 studio verification renders in artifact folder (gator_1..4.png)

Coordinate convention (export_yup=True, matching nmesis, shahed_launcher, yj83_tel):
  Blender: +Y forward, +X starboard, +Z up (ground Z = 0.0) -> Godot: -Z forward, +X starboard, +Y up.
Exact 1:1 OSINT dimensions:
  MTVR MK23: 8.02 m L x 2.49 m W x 3.56 m H | G/ATOR Trailer: 5.20 m L x 2.45 m W (AESA array 4.40 m x 2.25 m)

Usage:
  D:\Blender\blender.exe -b --python "D:\Naval Wargame\tools\blender\gator\build_gator.py"
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT_DIR = os.path.join(ROOT, "assets", "vehicles", "gator")
TEX_DIR = os.path.join(OUT_DIR, "textures")
PREVIEW_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"
os.makedirs(TEX_DIR, exist_ok=True)
os.makedirs(PREVIEW_DIR, exist_ok=True)


# ==============================================================================
# PURE-NUMPY 2048x2048 USMC 3-COLOR NATO WOODLAND CARC CAMO PBR + AESA RADOME PBR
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


def normal_from_height(hgt, strength=1.8):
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
    """Generate 2048x2048 USMC 3-Color NATO Woodland CARC Camo PBR & Olive-Drab AESA Radome PBR."""
    H, W = 1024, 2048
    c_brn = smooth_noise(H, W, 130, 130, 8001) * 0.72 + smooth_noise(H, W, 48, 48, 8002) * 0.28
    c_blk = smooth_noise(H, W, 110, 110, 8003) * 0.72 + smooth_noise(H, W, 42, 42, 8004) * 0.28
    n_wea = smooth_noise(H, W, 32, 32, 8005)
    n_fin = smooth_noise(H, W, 8, 8, 8006)

    # Base: USMC CARC Forest Green (#383)
    alb = np.zeros((H, W, 3), dtype=np.float32)
    alb[:, :, 0] = 0.145
    alb[:, :, 1] = 0.185
    alb[:, :, 2] = 0.110

    # Organic NATO Earth Brown patches
    m_brn = c_brn > 0.56
    alb[m_brn, 0] = 0.175
    alb[m_brn, 1] = 0.130
    alb[m_brn, 2] = 0.088

    # Organic NATO Matte Black patches
    m_blk = c_blk > 0.62
    alb[m_blk, 0] = 0.045
    alb[m_blk, 1] = 0.048
    alb[m_blk, 2] = 0.045

    # Subtle dust/weathering variation
    alb = np.clip(alb + (n_wea[:, :, None] - 0.5) * 0.032, 0.02, 0.95)
    hgt = (n_fin - 0.5) * 0.018
    ao = np.ones((H, W), dtype=np.float32)
    for p in (128, 256, 384, 512, 640, 768, 896):
        hgt[p:p + 2, :] -= 0.16
        ao[p - 1:p + 3, :] *= 0.90
        alb[p:p + 1, :] *= 0.88
    for p in range(200, W, 220):
        hgt[:, p:p + 2] -= 0.16
        ao[:, p - 1:p + 3] *= 0.90
        alb[:, p:p + 1] *= 0.88

    rough = np.clip(0.82 + (n_wea - 0.5) * 0.12, 0.70, 0.94)  # authentic dead-flat CARC military paint!
    metal = np.full((H, W), 0.10, dtype=np.float32)

    p_alb = os.path.join(TEX_DIR, "gator_nato_albedo.png")
    p_nrm = os.path.join(TEX_DIR, "gator_nato_normal.png")
    p_orm = os.path.join(TEX_DIR, "gator_nato_orm.png")
    save_png(alb, p_alb, True)
    save_png(normal_from_height(hgt, 1.8), p_nrm, False)
    save_png(np.dstack([ao, rough, metal]), p_orm, False)

    # 2. AN/TPS-80 AESA Planar Radome Face PBR (512x1024 matte olive-green dielectric panel, ref1, ref3, ref4!)
    RH, RW = 1024, 512
    nr = smooth_noise(RH, RW, 48, 48, 8010)
    r_alb = np.zeros((RH, RW, 3), dtype=np.float32)
    r_alb[:, :, 0] = 0.22 + (nr - 0.5) * 0.024
    r_alb[:, :, 1] = 0.26 + (nr - 0.5) * 0.026
    r_alb[:, :, 2] = 0.15 + (nr - 0.5) * 0.020
    r_hgt = (nr - 0.5) * 0.012
    # Crisp outer fastener border & subtle modular AESA tile seams
    r_hgt[16:22, :] -= 0.22
    r_hgt[-22:-16, :] -= 0.22
    r_hgt[:, 16:22] -= 0.22
    r_hgt[:, -22:-16] -= 0.22
    r_alb[16:22, :] *= 0.84
    r_alb[-22:-16, :] *= 0.84
    r_alb[:, 16:22] *= 0.84
    r_alb[:, -22:-16] *= 0.84
    for p in (256, 512, 768):
        r_hgt[p:p + 2, 22:-22] -= 0.10
        r_alb[p:p + 2, 22:-22] *= 0.94
    r_rgh = np.clip(0.76 + (nr - 0.5) * 0.10, 0.64, 0.88)
    r_met = np.full((RH, RW), 0.04, dtype=np.float32)

    p_r_alb = os.path.join(TEX_DIR, "gator_aesa_albedo.png")
    p_r_nrm = os.path.join(TEX_DIR, "gator_aesa_normal.png")
    p_r_orm = os.path.join(TEX_DIR, "gator_aesa_orm.png")
    save_png(r_alb, p_r_alb, True)
    save_png(normal_from_height(r_hgt, 1.8), p_r_nrm, False)
    save_png(np.dstack([np.ones((RH, RW), np.float32) * 0.94, r_rgh, r_met]), p_r_orm, False)

    return {
        "nato": (p_alb, p_nrm, p_orm),
        "aesa": (p_r_alb, p_r_nrm, p_r_orm),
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

    t_alb, t_orm, t_nrm = load_tex(alb_p, True), load_tex(orm_p, False), load_tex(nrm_p, False)
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(t_orm.outputs["Color"], sep.inputs["Color"])
    mix_ao = nt.nodes.new("ShaderNodeMix")
    mix_ao.data_type = "RGBA"
    mix_ao.blend_type = "MULTIPLY"
    mix_ao.inputs["Factor"].default_value = 0.45
    nt.links.new(t_alb.outputs["Color"], mix_ao.inputs["A"])
    nt.links.new(sep.outputs["Red"], mix_ao.inputs["B"])
    nt.links.new(mix_ao.outputs["Result"], bsdf.inputs["Base Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nmap.inputs["Strength"].default_value = 0.80
    nt.links.new(t_nrm.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def make_solid_mat(name, rgba, metallic=0.10, roughness=0.65, alpha=1.0, spec=0.40, emit=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (rgba[0], rgba[1], rgba[2], 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Specular IOR Level"].default_value = spec
    bsdf.inputs["Alpha"].default_value = alpha
    if emit > 0.0:
        bsdf.inputs["Emission Color"].default_value = (rgba[0], rgba[1], rgba[2], 1.0)
        bsdf.inputs["Emission Strength"].default_value = emit
    return m


def truck_uv(co, nrm=None):
    if nrm is not None and abs(nrm.x) > 0.5:
        return ((co.y + 8.5) / 14.0, (co.z + 0.5) / 6.0)
    if nrm is not None and abs(nrm.y) > 0.5:
        return ((co.x + 2.5) / 6.0, (co.z + 0.5) / 6.0)
    return ((co.y + 8.5) / 14.0, (co.x + 2.5) / 6.0)


def append_box(bm, uv, center, size, rot_euler=(0, 0, 0), bevel=0.0, mat_idx=0, smooth=False):
    tmp = bmesh.new()
    bmesh.ops.create_cube(tmp, size=1.0, matrix=Matrix.Diagonal((size[0], size[1], size[2], 1.0)))
    if bevel > 0.0:
        bmesh.ops.bevel(tmp, geom=list(tmp.edges), offset=bevel, segments=2, affect="EDGES", clamp_overlap=True)
    mat = Matrix.Translation(center) @ Euler(rot_euler, "XYZ").to_matrix().to_4x4()
    bmesh.ops.transform(tmp, matrix=mat, verts=list(tmp.verts))
    tmp.verts.ensure_lookup_table()
    bmesh.ops.recalc_face_normals(tmp, faces=list(tmp.faces))
    vmap = {v.index: bm.verts.new(v.co) for v in tmp.verts}
    for f in tmp.faces:
        nf = bm.faces.new([vmap[v.index] for v in f.verts])
        nf.smooth = smooth
        nf.material_index = mat_idx
        fn = f.normal
        for loop in nf.loops:
            loop[uv].uv = truck_uv(loop.vert.co, fn)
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
        for loop, uvp in zip(f.loops, [(i / seg, 0.0), ((i + 1) / seg, 0.0), ((i + 1) / seg, 1.0), (i / seg, 1.0)]):
            loop[uv].uv = uvp
    if cap:
        bm.faces.new(list(reversed(r0_v))).material_index = mat_idx
        bm.faces.new(r1_v).material_index = mat_idx


def add_sphere(bm, uv, center, rx, ry=None, rz=None, seg=12, rings=8, mat_idx=0):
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


def build_offroad_wheel(bm, uv, r_tire, w_tire, mat_tire, mat_rim, mat_dark):
    """Heavy USMC 16.00R20 off-road wheel with rounded sidewalls, lugged shoulder blocks & recessed military hub!"""
    seg = 24
    r_rim = r_tire * 0.50
    r_hub = r_tire * 0.42
    hw = w_tire * 0.5
    prof = [
        (-hw * 0.72, r_tire * 0.99, mat_tire),
        (-hw * 0.94, r_tire * 0.94, mat_tire),
        (-hw * 1.00, r_tire * 0.76, mat_tire),
        (-hw * 0.94, r_rim,         mat_tire),
        (-hw * 0.68, r_rim,         mat_dark),
        (-hw * 0.62, r_hub,         mat_rim),
        ( hw * 0.62, r_hub,         mat_rim),
        ( hw * 0.68, r_rim,         mat_dark),
        ( hw * 0.94, r_rim,         mat_tire),
        ( hw * 1.00, r_tire * 0.76, mat_tire),
        ( hw * 0.94, r_tire * 0.94, mat_tire),
        ( hw * 0.72, r_tire * 0.99, mat_tire),
    ]
    rings = []
    for xo, rad, mi in prof:
        ring = [bm.verts.new((xo, rad * math.cos(2 * math.pi * i / seg), rad * math.sin(2 * math.pi * i / seg))) for i in range(seg)]
        rings.append((ring, mi))
    for ri in range(len(rings) - 1):
        r0, mi0 = rings[ri]
        r1, mi1 = rings[ri + 1]
        for i in range(seg):
            j = (i + 1) % seg
            f = bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
            f.smooth = True
            f.material_index = mi0
            for loop in f.loops:
                loop[uv].uv = (0.5, 0.5)
    r_last, _ = rings[-1]
    r_first, _ = rings[0]
    for i in range(seg):
        j = (i + 1) % seg
        f = bm.faces.new((r_last[i], r_last[j], r_first[j], r_first[i]))
        f.smooth = True
        f.material_index = mat_tire
    # Heavy military wheel hub + center CTIS axle cap + 18 off-road mud-terrain shoulder tread lugs!
    add_tube(bm, uv, (-hw * 0.70, 0, 0), (hw * 0.70, 0, 0), r_hub, r_hub, seg=18, mat_idx=mat_rim)
    add_tube(bm, uv, (-hw * 0.84, 0, 0), (hw * 0.84, 0, 0), r_hub * 0.42, r_hub * 0.42, seg=12, mat_idx=mat_dark)
    for ti in range(18):
        ang = 2.0 * math.pi * ti / 18.0
        ly = math.cos(ang) * (r_tire * 0.985)
        lz = math.sin(ang) * (r_tire * 0.985)
        append_box(bm, uv, (0.0, ly, lz), (w_tire * 0.84, 0.085, 0.055), (ang, 0, 0), mat_idx=mat_tire)


def build_little_marine(name, parent, loc, rot, mats):
    """Articulated little USMC Marine placeholder matching NMESIS/truck crew style (disembarkable!)."""
    piv = make_empty(name, parent=parent, loc=loc, rot=rot, size=0.18)
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    # Seated USMC Marine in MARPAT olive combat uniform, plate carrier, helmet & dark boots!
    append_box(bm, uv, (0.0, 0.0, 0.26), (0.36, 0.22, 0.46), bevel=0.04, mat_idx=10)       # torso
    append_box(bm, uv, (0.0, 0.02, 0.28), (0.30, 0.24, 0.34), bevel=0.03, mat_idx=2)       # tactical vest
    add_sphere(bm, uv, (0.0, 0.02, 0.61), 0.115, 0.115, 0.125, seg=10, rings=8, mat_idx=11)  # head
    add_sphere(bm, uv, (0.0, 0.01, 0.65), 0.13, 0.135, 0.105, seg=10, rings=6, mat_idx=10)   # USMC helmet!
    for lx in (-0.09, 0.09):
        add_tube(bm, uv, (lx, 0.04, 0.04), (lx, 0.34, 0.02), 0.058, 0.052, seg=8, mat_idx=10)
        add_tube(bm, uv, (lx, 0.34, 0.02), (lx, 0.36, -0.40), 0.052, 0.046, seg=8, mat_idx=10)
        append_box(bm, uv, (lx, 0.40, -0.43), (0.10, 0.19, 0.08), mat_idx=3)
    for ax in (-0.21, 0.21):
        add_tube(bm, uv, (ax, 0.0, 0.40), (ax * 0.72, 0.28, 0.26), 0.044, 0.038, seg=8, mat_idx=10)
    make_obj(f"{name}_Mesh", bm, mats, parent=piv)
    return piv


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


def make_empty(name, parent=None, loc=(0, 0, 0), rot=(0, 0, 0), size=0.35):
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
# MAIN USMC MTVR MK23 6x6 + TOWED AN/TPS-80 G/ATOR RADAR BUILDER
# ==============================================================================
def build_gator_system():
    tex = generate_textures()

    m_nato = make_pbr_mat("GATOR_NATOCamo", *tex["nato"])
    m_aesa = make_pbr_mat("GATOR_AESAFace", *tex["aesa"])
    # Deep authentic USMC CARC Forest Green (matches ref1..ref4 under AgX — zero pastel sage!)
    m_olive = make_solid_mat("GATOR_OliveDrab", (0.048, 0.072, 0.036), metallic=0.12, roughness=0.82)
    m_dark = make_solid_mat("GATOR_DarkSteel", (0.045, 0.048, 0.052), metallic=0.68, roughness=0.50)
    m_tire = make_solid_mat("GATOR_TireBlack", (0.035, 0.035, 0.038), metallic=0.01, roughness=0.92, spec=0.14)
    m_chrome = make_solid_mat("GATOR_GrilleChrome", (0.76, 0.78, 0.80), metallic=0.88, roughness=0.22)
    m_glass = make_solid_mat("GATOR_CabGlass", (0.02, 0.05, 0.06), metallic=0.08, roughness=0.04, alpha=0.34, spec=0.82)
    m_headlight = make_solid_mat("GATOR_Headlight", (0.98, 0.95, 0.82), metallic=0.05, roughness=0.15, emit=1.6)
    m_amber = make_solid_mat("GATOR_AmberLight", (0.95, 0.55, 0.06), metallic=0.05, roughness=0.22, emit=1.2)
    m_red = make_solid_mat("GATOR_TailLight", (0.85, 0.08, 0.06), metallic=0.05, roughness=0.22, emit=0.9)
    m_marine = make_solid_mat("GATOR_MarineCamo", (0.075, 0.105, 0.058), metallic=0.02, roughness=0.88)
    m_skin = make_solid_mat("GATOR_CrewSkin", (0.54, 0.40, 0.31), metallic=0.01, roughness=0.80)

    # 0=nato, 1=aesa, 2=olive, 3=dark, 4=tire, 5=chrome, 6=glass, 7=headlight, 8=amber, 9=red, 10=marine, 11=skin
    mats = [m_nato, m_aesa, m_olive, m_dark, m_tire, m_chrome, m_glass, m_headlight, m_amber, m_red, m_marine, m_skin]

    root = make_empty("GATOR_System", size=0.9)

    # ==========================================================================
    # PART 1: OSHKOSH MTVR MK23 7-TON 6x6 PRIME MOVER + TWIN 60kW PEG GENERATORS
    # ==========================================================================
    bm_t = bmesh.new()
    uv_t = bm_t.loops.layers.uv.new("UVMap")

    # Heavy Ladder Chassis Frame Rails (Y = -2.85 .. +5.05 m, Z = 1.02 m) + Axles & Fuel Tank
    for sx in (-1, 1):
        append_box(bm_t, uv_t, (sx * 0.48, 1.05, 1.02), (0.16, 7.80, 0.28), mat_idx=3)
    for ay in (3.35, -0.55, -2.00):
        add_tube(bm_t, uv_t, (-1.02, ay, 0.64), (1.02, ay, 0.64), 0.12, 0.12, seg=12, mat_idx=3)  # heavy differentials/axles!
        add_sphere(bm_t, uv_t, (0.0, ay, 0.64), 0.24, 0.24, 0.24, seg=10, rings=8, mat_idx=3)
    # Cylindrical fuel tank & battery box mounted between front & mid axles (ref2 & ref3!)
    add_tube(bm_t, uv_t, (0.86, 0.72, 1.02), (0.86, 1.65, 1.02), 0.32, 0.32, seg=16, mat_idx=2)
    append_box(bm_t, uv_t, (-0.90, 1.15, 1.02), (0.48, 0.95, 0.48), bevel=0.02, mat_idx=3)

    # Iconic Oshkosh MTVR MK23 Front Hood, Slatted Chrome-Framed Grille, Fenders & Bumper (ref3_gator_truck.jpg!)
    append_box(bm_t, uv_t, (0.0, 3.85, 1.88), (1.82, 2.05, 1.06), bevel=0.06, mat_idx=0)  # boxy hood!
    # Chrome-framed horizontal slatted Oshkosh radiator grille (signature MTVR face!)
    append_box(bm_t, uv_t, (0.0, 4.90, 1.86), (1.28, 0.08, 0.86), bevel=0.02, mat_idx=5)  # bright grille surround!
    append_box(bm_t, uv_t, (0.0, 4.92, 1.86), (1.16, 0.06, 0.74), mat_idx=3)              # dark radiator core
    for gi in range(6):
        append_box(bm_t, uv_t, (0.0, 4.95, 1.56 + gi * 0.12), (1.16, 0.04, 0.03), mat_idx=5)  # chrome slats!
    # Flared Front Wheel Fenders + Rectangular Headlights + Heavy Steel Front Bumper + Tow Shackles + Amber Signals!
    for sx in (-1, 1):
        append_box(bm_t, uv_t, (sx * 1.04, 3.88, 1.56), (0.44, 1.75, 0.36), bevel=0.03, mat_idx=0)
        append_box(bm_t, uv_t, (sx * 1.04, 4.78, 1.56), (0.34, 0.08, 0.20), mat_idx=7)  # working headlights!
        make_empty(f"Headlight_{'R' if sx > 0 else 'L'}", parent=root, loc=(sx * 1.04, 4.86, 1.56), size=0.18)
        append_box(bm_t, uv_t, (sx * 0.98, 5.14, 1.18), (0.24, 0.08, 0.14), mat_idx=8)  # amber bumper turn signals
        add_tube(bm_t, uv_t, (sx * 0.56, 5.10, 1.16), (sx * 0.56, 5.26, 1.16), 0.055, 0.055, seg=10, mat_idx=3)  # tow shackles!
    append_box(bm_t, uv_t, (0.0, 5.02, 1.18), (2.46, 0.24, 0.32), bevel=0.02, mat_idx=0)  # heavy front bumper!

    # REAL HOLLOW 3D MTVR CAB (Y = 1.45 .. 2.88 m, Z = 1.35 .. 3.08 m — open door frames for Door_L/R & Crew!)
    append_box(bm_t, uv_t, (0.0, 2.16, 1.42), (2.28, 1.42, 0.14), mat_idx=3)  # cab floor
    append_box(bm_t, uv_t, (0.0, 2.16, 3.04), (2.28, 1.46, 0.12), bevel=0.03, mat_idx=0)  # cab roof
    append_box(bm_t, uv_t, (0.0, 1.48, 2.24), (2.26, 0.12, 1.58), mat_idx=0)  # cab rear wall
    append_box(bm_t, uv_t, (0.0, 2.84, 1.82), (2.24, 0.12, 0.72), mat_idx=0)  # cab firewall
    # 5 Amber roof clearance marker lights (ref3!)
    for rx in (-0.82, -0.40, 0.0, 0.40, 0.82):
        append_box(bm_t, uv_t, (rx, 2.90, 3.08), (0.10, 0.06, 0.06), mat_idx=8)
    # Cab A-pillars & B-pillars + wide flat windscreen + dashboard + steering wheel + 2 seats!
    for sx in (-1, 1):
        append_box(bm_t, uv_t, (sx * 1.08, 2.84, 2.58), (0.12, 0.12, 0.94), mat_idx=0)  # A-pillar
        append_box(bm_t, uv_t, (sx * 1.08, 1.52, 2.58), (0.14, 0.14, 0.94), mat_idx=0)  # B-pillar
        append_box(bm_t, uv_t, (sx * 0.54, 1.82, 1.82), (0.48, 0.44, 0.56), bevel=0.03, mat_idx=3)  # cab seats
        append_box(bm_t, uv_t, (sx * 1.24, 2.02, 1.06), (0.28, 0.55, 0.08), mat_idx=3)  # boarding step!
    append_box(bm_t, uv_t, (0.0, 2.86, 2.58), (2.06, 0.05, 0.82), mat_idx=6)  # wide MTVR windscreen glass!
    append_box(bm_t, uv_t, (0.0, 2.66, 2.06), (2.04, 0.34, 0.24), mat_idx=3)  # dashboard
    add_tube(bm_t, uv_t, (-0.54, 2.60, 2.05), (-0.54, 2.34, 2.22), 0.03, 0.03, seg=8, mat_idx=3)  # steering column
    add_tube(bm_t, uv_t, (-0.54, 2.35, 2.22), (-0.54, 2.31, 2.24), 0.20, 0.20, seg=14, mat_idx=3)  # steering wheel!

    # Tall Vertical Exhaust Stack + Perforated Heat Shield behind Starboard Cab (signature MTVR silhouette, ref2 & ref3!)
    add_tube(bm_t, uv_t, (1.16, 1.28, 1.15), (1.16, 1.28, 3.55), 0.085, 0.085, seg=14, mat_idx=3)
    add_tube(bm_t, uv_t, (1.16, 1.28, 1.65), (1.16, 1.28, 2.85), 0.16, 0.16, seg=16, mat_idx=3)  # perforated muffler shield!

    # MTVR Flatbed Cargo Bed (Y = -2.85 .. +1.25 m, Z = 1.42 m) + Stake Side Rails + Twin 60kW MEP-1070 PEG Generators (ref2 & ref3!)
    append_box(bm_t, uv_t, (0.0, -0.80, 1.46), (2.46, 4.15, 0.22), bevel=0.02, mat_idx=0)
    for sx in (-1, 1):
        append_box(bm_t, uv_t, (sx * 1.19, -0.80, 1.88), (0.08, 4.08, 0.64), bevel=0.015, mat_idx=0)  # low cargo bed walls
        for py in (-2.70, -1.75, -0.80, 0.15, 1.10):
            add_tube(bm_t, uv_t, (sx * 1.21, py, 1.56), (sx * 1.21, py, 2.95), 0.026, 0.026, seg=8, mat_idx=2)  # stake posts!
        append_box(bm_t, uv_t, (sx * 1.02, -2.88, 1.38), (0.28, 0.08, 0.14), mat_idx=9)  # rear taillights!
    # Twin 60 kW MEP-1070 Tactical Generator Cabinets (Power Equipment Group — PEG, ref2 & ref3!)
    for gy in (0.20, -1.45):
        append_box(bm_t, uv_t, (0.0, gy, 2.38), (1.92, 1.38, 1.62), bevel=0.04, mat_idx=2)  # olive generator enclosure!
        append_box(bm_t, uv_t, (0.0, gy, 3.24), (1.40, 0.90, 0.12), mat_idx=3)              # roof radiator vent
        for sx in (-1, 1):
            add_tube(bm_t, uv_t, (sx * 0.94, gy, 2.55), (sx * 0.99, gy, 2.55), 0.36, 0.36, seg=16, mat_idx=3)  # cooling fan grille!
        add_tube(bm_t, uv_t, (0.68, gy + 0.52, 3.18), (0.68, gy + 0.52, 3.62), 0.06, 0.055, seg=10, mat_idx=3)  # gen exhaust!
    # Spare fuel cans & cable reels at rear of truck bed
    for cx in (-0.65, -0.35, 0.45):
        append_box(bm_t, uv_t, (cx, -2.45, 1.88), (0.22, 0.38, 0.56), bevel=0.02, mat_idx=2)

    # Rear Pintle Tow Hook + EABO Hook Empties!
    add_tube(bm_t, uv_t, (0.0, -2.85, 0.94), (0.0, -3.14, 0.94), 0.075, 0.065, seg=10, mat_idx=3)
    make_empty("Hitch_Pintle_Socket", parent=root, loc=(0.0, -3.15, 0.94), size=0.25)
    make_empty("Power_Cable_Socket", parent=root, loc=(0.45, -2.88, 1.56), size=0.22)

    make_obj("MTVR_Chassis", bm_t, mats, parent=root)

    # Opening Cab Doors (Door_L & Door_R — hinge at front A-pillar, swing outward ±78 deg!) + 2 Disembarkable Marines!
    doors = {}
    for s, side in ((-1, "L"), (1, "R")):
        dp = make_empty(f"Door_{side}", parent=root, loc=(s * 1.14, 2.82, 2.22), size=0.22)
        bm_d = bmesh.new()
        uv_d = bm_d.loops.layers.uv.new("UVMap")
        append_box(bm_d, uv_d, (0.0, -0.62, -0.38), (0.09, 1.24, 0.78), bevel=0.02, mat_idx=0)  # lower door skin
        append_box(bm_d, uv_d, (0.0, -0.62,  0.74), (0.08, 1.24, 0.09), mat_idx=0)              # upper window frame
        append_box(bm_d, uv_d, (0.0, -0.04,  0.36), (0.08, 0.09, 0.78), mat_idx=0)
        append_box(bm_d, uv_d, (0.0, -1.20,  0.36), (0.08, 0.09, 0.78), mat_idx=0)
        append_box(bm_d, uv_d, (0.0, -0.62,  0.36), (0.04, 1.08, 0.68), mat_idx=6)              # door glass!
        # Heavy West-Coast side mirror mounted on door!
        add_tube(bm_d, uv_d, (0.0, -0.18, 0.62), (s * 0.34, -0.18, 0.62), 0.018, 0.018, seg=8, mat_idx=3)
        add_tube(bm_d, uv_d, (0.0, -0.18, 0.14), (s * 0.34, -0.18, 0.14), 0.018, 0.018, seg=8, mat_idx=3)
        append_box(bm_d, uv_d, (s * 0.34, -0.18, 0.38), (0.06, 0.18, 0.48), bevel=0.01, mat_idx=3)
        make_obj(f"Door_{side}_Mesh", bm_d, mats, parent=dp)
        doors[side] = dp

    build_little_marine("Crew_Driver",    root, (-0.54, 1.98, 2.02), (0, 0, 0), mats)
    build_little_marine("Crew_Passenger", root, ( 0.54, 1.98, 2.02), (0, 0, 0), mats)

    # 6 Heavy MTVR 16.00R20 Off-Road Wheels (r = 0.64 m, ground contact Z = 0.0!)
    for w_name, wx, wy in [
        ("Wheel_FL", -1.04,  3.35), ("Wheel_FR",  1.04,  3.35),
        ("Wheel_ML", -1.04, -0.55), ("Wheel_MR",  1.04, -0.55),
        ("Wheel_RL", -1.04, -2.00), ("Wheel_RR",  1.04, -2.00),
    ]:
        wp = make_empty(w_name, parent=root, loc=(wx, wy, 0.64), size=0.25)
        bm_w = bmesh.new()
        uv_w = bm_w.loops.layers.uv.new("UVMap")
        build_offroad_wheel(bm_w, uv_w, 0.64, 0.42, mat_tire=4, mat_rim=2, mat_dark=3)
        make_obj(f"{w_name}_Mesh", bm_w, mats, parent=wp)

    # ==========================================================================
    # PART 2: TOWED AN/TPS-80 G/ATOR RADAR TRAILER (Trailer_Hitch_Pivot!)
    # ==========================================================================
    trailer_piv = make_empty("Trailer_Hitch_Pivot", parent=root, loc=(0.0, -3.15, 0.94), size=0.35)
    bm_tr = bmesh.new()
    uv_tr = bm_tr.loops.layers.uv.new("UVMap")

    # A-Frame Tow Tongue (local Y = 0.0 pintle -> -1.45 trailer front) + Lunette Ring + Folded Tongue Jack
    add_tube(bm_tr, uv_tr, (0.0, 0.0, 0.0), (-0.75, -1.45, -0.04), 0.065, 0.065, seg=10, mat_idx=2)
    add_tube(bm_tr, uv_tr, (0.0, 0.0, 0.0), ( 0.75, -1.45, -0.04), 0.065, 0.065, seg=10, mat_idx=2)
    add_tube(bm_tr, uv_tr, (0.0, -0.35, 0.0), (0.0, -0.35, -0.52), 0.04, 0.035, seg=8, mat_idx=3)  # tongue jack leg!
    # Main IMP Trailer Deck Chassis (local Y = -1.35 .. -5.25 m, Z = 0.06 m -> world Z = 1.00 m!)
    append_box(bm_tr, uv_tr, (0.0, -3.30, 0.06), (2.28, 3.90, 0.34), bevel=0.03, mat_idx=2)
    # Forward Electronics / Cooling Equipment Cabinet on front of trailer (ref1, ref2, ref4!)
    append_box(bm_tr, uv_tr, (0.0, -1.92, 0.82), (1.76, 1.12, 1.18), bevel=0.03, mat_idx=2)
    append_box(bm_tr, uv_tr, (0.0, -1.34, 0.82), (1.42, 0.06, 0.92), mat_idx=3)  # front control/cable panel!
    # Heavy Single Off-Road Axle (local Y = -3.65, world Z = 0.56 -> local Z = -0.38!) + Wheel Fenders + Rear Light Bar!
    add_tube(bm_tr, uv_tr, (-1.00, -3.65, -0.38), (1.00, -3.65, -0.38), 0.11, 0.11, seg=12, mat_idx=3)
    for sx in (-1, 1):
        append_box(bm_tr, uv_tr, (sx * 1.10, -3.65, 0.32), (0.48, 1.42, 0.12), bevel=0.02, mat_idx=2)  # wheel fenders
        append_box(bm_tr, uv_tr, (sx * 0.78, -5.26, 0.08), (0.24, 0.06, 0.14), mat_idx=9)              # red taillights!
        add_tube(bm_tr, uv_tr, (sx * 0.92, -5.24, 0.02), (sx * 0.92, -5.36, 0.02), 0.045, 0.045, seg=8, mat_idx=3)
    append_box(bm_tr, uv_tr, (0.0, -5.26, -0.18), (1.15, 0.06, 0.24), mat_idx=2)  # rear bumper bar
    # Central Turntable Pedestal Ring at local Y = -3.85, Z = +0.36
    add_tube(bm_tr, uv_tr, (0.0, -3.85, 0.22), (0.0, -3.85, 0.48), 0.82, 0.76, seg=24, mat_idx=3)
    make_obj("GATOR_Trailer", bm_tr, mats, parent=trailer_piv)

    # 2 Heavy Off-Road Trailer Wheels (r = 0.56 m, ground contact Z = 0.0!)
    for side, wx in (("L", -1.04), ("R", 1.04)):
        twp = make_empty(f"Wheel_Trailer_{side}", parent=trailer_piv, loc=(wx, -3.65, -0.38), size=0.22)
        bm_tw = bmesh.new()
        uv_tw = bm_tw.loops.layers.uv.new("UVMap")
        build_offroad_wheel(bm_tw, uv_tw, 0.56, 0.38, mat_tire=4, mat_rim=2, mat_dark=3)
        make_obj(f"Wheel_Trailer_{side}_Mesh", bm_tw, mats, parent=twp)

    # 4 Deployable Hydraulic Leveling Outrigger Jacks (Outrigger_FL/FR/RL/RR — stowed angled up, vertical down in deployed!)
    outriggers = []
    for o_name, ox, oy in [
        ("Outrigger_FL", -1.16, -2.55), ("Outrigger_FR",  1.16, -2.55),
        ("Outrigger_RL", -1.16, -4.95), ("Outrigger_RR",  1.16, -4.95),
    ]:
        op = make_empty(o_name, parent=trailer_piv, loc=(ox, oy, 0.02), size=0.18)
        bm_o = bmesh.new()
        uv_o = bm_o.loops.layers.uv.new("UVMap")
        add_tube(bm_o, uv_o, (0.0, 0.0, 0.14), (0.0, 0.0, -0.58), 0.075, 0.068, seg=10, mat_idx=2)  # outer jack cylinder
        add_tube(bm_o, uv_o, (0.0, 0.0, -0.54), (0.0, 0.0, -0.92), 0.048, 0.044, seg=10, mat_idx=5)  # chrome hydraulic ram!
        append_box(bm_o, uv_o, (0.0, 0.0, -0.94), (0.44, 0.44, 0.06), bevel=0.015, mat_idx=3)        # ground footpad!
        make_obj(f"{o_name}_Mesh", bm_o, mats, parent=op)
        outriggers.append((o_name, op))

    # ==========================================================================
    # PART 3: 360-DEG ROTATING PLATFORM (Radar_Azimuth_Pivot) + HYDRAULIC ELEVATING AESA ARRAY (Radar_Elevation_Pivot)!
    # ==========================================================================
    az_piv = make_empty("Radar_Azimuth_Pivot", parent=trailer_piv, loc=(0.0, -3.85, 0.50), size=0.40)
    bm_az = bmesh.new()
    uv_az = bm_az.loops.layers.uv.new("UVMap")
    # Heavy Rotating Turntable Base Frame & Rear Counterweight/Electronics Cradle (ref1 & ref4!)
    append_box(bm_az, uv_az, (0.0, 0.0, 0.14), (1.92, 2.25, 0.28), bevel=0.03, mat_idx=0)
    for sx in (-1, 1):
        append_box(bm_az, uv_az, (sx * 0.88, -0.25, 0.52), (0.18, 1.65, 0.52), bevel=0.02, mat_idx=2)  # trunnion cradle walls!
    make_obj("GATOR_Turntable_Mesh", bm_az, mats, parent=az_piv)

    # Hydraulic Elevating AN/TPS-80 AESA Planar Array (0 deg = STOWED FLAT HORIZONTAL, +74 deg = DEPLOYED OPERATIONAL!)
    el_piv = make_empty("Radar_Elevation_Pivot", parent=az_piv, loc=(0.0, -0.78, 0.72), size=0.38)
    bm_el = bmesh.new()
    uv_el = bm_el.loops.layers.uv.new("UVMap")
    # Massive 4.40 m x 2.25 m x 0.44 m AN/TPS-80 AESA Planar Array Housing (extends along +Y when stowed flat!)
    # NATO Camo Structural Backing Box (local Y = -0.25 .. +4.15, Z = 0.0 .. +0.44)
    append_box(bm_el, uv_el, (0.0, 1.95, 0.22), (2.24, 4.38, 0.42), bevel=0.04, mat_idx=0)
    # Matte Olive-Drab Dielectric AESA Phased-Array Face (local +Z face when stowed -> faces forward/up when raised +74 deg!)
    p_aesa = [
        (-1.08, -0.18, 0.44), ( 1.08, -0.18, 0.44),
        ( 1.08,  4.08, 0.44), (-1.08,  4.08, 0.44),
    ]
    fa = bm_el.faces.new([bm_el.verts.new(p) for p in p_aesa])
    fa.material_index = 1  # GATOR_AESAFace PBR!
    for loop, uvp in zip(fa.loops, [(0, 0), (1, 0), (1, 1), (0, 1)]):
        loop[uv_el].uv = uvp
    # Signature Top-Mounted Horizontal IFF Antenna Bar (mounted at top edge local Y = +4.35, ref3 & ref4!)
    append_box(bm_el, uv_el, (0.0, 4.38, 0.28), (2.18, 0.40, 0.18), bevel=0.02, mat_idx=2)
    for sx in (-1, 1):
        add_tube(bm_el, uv_el, (sx * 0.78, 4.14, 0.26), (sx * 0.78, 4.24, 0.26), 0.045, 0.045, seg=8, mat_idx=3)
        # Twin rear bottom cooling blower housings (ref1!)
        add_tube(bm_el, uv_el, (sx * 0.74, -0.34, 0.14), (sx * 0.74, -0.12, 0.14), 0.22, 0.20, seg=14, mat_idx=3)
        # Twin angled hydraulic lifting struts on the back of the array (matching ref1 & ref4!)
        add_tube(bm_el, uv_el, (sx * 0.78, 0.15, -0.58), (sx * 0.78, 2.65, -0.02), 0.058, 0.048, seg=10, mat_idx=3)
    append_box(bm_el, uv_el, (0.0, -0.32, 0.18), (0.98, 0.24, 0.34), bevel=0.02, mat_idx=2)  # bottom electronics manifold
    make_obj("GATOR_Array_Mesh", bm_el, mats, parent=el_piv)
    make_empty("Sensor_Radar_Origin", parent=el_piv, loc=(0.0, 2.00, 0.50), size=0.35)

    # ==========================================================================
    # PART 4: LOW-POLY FAR LOD (GATOR_Far ~48 tris)
    # ==========================================================================
    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    append_box(bm_f, uv_f, (0.0, 1.1, 1.8), (2.5, 8.0, 2.8), mat_idx=0)
    append_box(bm_f, uv_f, (0.0, -6.4, 1.5), (2.4, 5.0, 1.8), mat_idx=0)
    make_obj("GATOR_Far", bm_f, mats, parent=root)

    return {
        "root": root,
        "doors": doors,
        "trailer_piv": trailer_piv,
        "outriggers": outriggers,
        "az_piv": az_piv,
        "el_piv": el_piv,
    }


# ==============================================================================
# EXPORT & 4 STUDIO VERIFICATION RENDERS (STOWED TRANSIT, DEPLOYED & CAB CREW!)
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
    bg.inputs["Color"].default_value = (0.45, 0.52, 0.60, 1.0)
    bg.inputs["Strength"].default_value = 0.88

    # Matte ground studio pad at Z = 0.0 so wheels & outrigger pads ground cleanly!
    bm_g = bmesh.new()
    bmesh.ops.create_grid(bm_g, x_segments=1, y_segments=1, size=35.0)
    mg = bpy.data.meshes.new("StudioGround")
    bm_g.to_mesh(mg)
    bm_g.free()
    mat_g = make_solid_mat("StudioGroundMat", (0.34, 0.35, 0.36), metallic=0.0, roughness=0.92, spec=0.10)
    mg.materials.append(mat_g)
    og = bpy.data.objects.new("StudioGround", mg)
    og.location = (0.0, -1.5, 0.0)
    sc.collection.objects.link(og)

    def add_area(name, loc, target, energy, sx, sy, color=(1, 1, 1)):
        ld = bpy.data.lights.new(name, type="AREA")
        ld.energy, ld.shape, ld.size, ld.size_y, ld.color = energy, "RECTANGLE", sx, sy, color
        lo = bpy.data.objects.new(name, ld)
        lo.location = loc
        lo.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        sc.collection.objects.link(lo)

    add_area("KeyLight",  (16.0, 14.0, 20.0), (0.0, -1.5, 1.5), 34000, 12.0, 8.0, (1.0, 0.98, 0.94))
    add_area("FillLight", (-16.0, 10.0, 9.0), (0.0, -1.5, 1.5), 14000, 12.0, 8.0, (0.84, 0.91, 1.0))
    add_area("RimLight",  (-12.0, -20.0, 14.0), (0.0, -1.5, 1.5), 18000, 12.0, 7.0, (0.95, 0.98, 1.0))

    cam_d = bpy.data.cameras.new("StudioCam")
    cam_d.clip_start, cam_d.clip_end = 0.1, 500.0
    cam = bpy.data.objects.new("StudioCam", cam_d)
    sc.collection.objects.link(cam)
    sc.camera = cam
    return sc, cam


def aim_cam(cam, pos, target, lens=45.0):
    cam.data.lens = lens
    cam.location = pos
    cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()


def set_outriggers_stowed(rig, stowed=True):
    for name, op in rig["outriggers"]:
        sx = -1.0 if name.endswith("L") else 1.0
        # Rotate upward & tucked cleanly along trailer chassis in transit (zero low-hanging footpads!)
        op.rotation_euler = (math.radians(68.0) if name.endswith(("FL", "FR")) else math.radians(-68.0), 0.0, 0.0) if stowed else (0.0, 0.0, 0.0)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    rig = build_gator_system()
    root = rig["root"]

    # Export in clean STOWED TRANSIT pose (array flat 0 deg, outriggers angled stowed, doors closed!)
    set_outriggers_stowed(rig, True)
    export_gltf(root, os.path.join(OUT_DIR, "gator_system.gltf"))

    for o in root.children_recursive:
        if o.name.endswith("_Far"):
            o.hide_render = True

    sc, cam = setup_studio_eevee()

    def render(fn):
        sc.render.filepath = os.path.join(PREVIEW_DIR, fn)
        bpy.ops.render.render(write_still=True)

    # 1. Stowed Road-Transit Side Profile (matching ref2_gator_stowed.jpg!)
    aim_cam(cam, (21.5, -1.8, 2.2), (0.0, -1.8, 1.6), lens=46.0)
    render("gator_1_stowed_transit_side.png")

    # 2. Deployed Operational Front-Port 3/4 View (G/ATOR raised +74 deg & rotated so AESA face & top IFF bar face forward-port!)
    set_outriggers_stowed(rig, False)
    rig["az_piv"].rotation_euler = (0.0, 0.0, math.radians(-145.0))
    rig["el_piv"].rotation_euler = (math.radians(74.0), 0.0, 0.0)
    aim_cam(cam, (-12.5, 12.0, 3.8), (0.0, -1.5, 2.4), lens=42.0)
    render("gator_2_deployed_front_34.png")

    # 3. Deployed Aft-Starboard 3/4 Hero View (100% uncropped AESA face, top IFF bar, angled hydraulic struts & trailer rear!)
    rig["az_piv"].rotation_euler = (0.0, 0.0, math.radians(-35.0))
    aim_cam(cam, (12.8, -15.8, 4.0), (0.0, -4.5, 2.9), lens=42.0)
    render("gator_3_deployed_aft_34.png")

    # 4. Cab Close-Up with Doors Swung Wide OUTWARD (Door_L -74 deg, Door_R +74 deg) & 2 Disembarkable Marines!
    rig["doors"]["L"].rotation_euler = (0.0, 0.0, math.radians(-74.0))
    rig["doors"]["R"].rotation_euler = (0.0, 0.0, math.radians(74.0))
    aim_cam(cam, (-4.8, 0.4, 2.5), (0.0, 2.2, 2.1), lens=44.0)
    render("gator_4_cab_doors_crew.png")

    print("ALL 4 G/ATOR + MTVR STUDIO PREVIEWS RENDERED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
