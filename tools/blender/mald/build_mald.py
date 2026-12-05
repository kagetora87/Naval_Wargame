r"""ADM-160B/C MALD (Miniature Air-Launched Decoy) — 1:1 Procedural Blender 5.2 Generator.

Built for Naval Wargame.
Outputs:
  - assets/weapons/mald/mald.gltf  (LOD0 + MALD_Far, articulated Wing_L & Wing_R pivots, Exhaust_Jet, Lug_Fwd & Lug_Aft)
  - 4 studio verification renders in artifact folder (mald_1..4.png)

Coordinate convention (export_yup=True, matching jh7.gltf / yj12.gltf / tomahawk.gltf):
  Blender: +Y nose forward, +X starboard, +Z up -> Godot: -Z nose forward, +X starboard, +Y up.
Exact 1:1 dimensions (ADM-160B/C):
  Length: 2.85 m (Y = -1.425 .. +1.425 m)
  Deployed Wingspan: 1.71 m (X = -0.855 .. +0.855 m)
  Fuselage cross-section: 0.24 m W x 0.24 m H chamfered stealthy chined profile

Usage:
  D:\Blender\blender.exe -b --python "D:\Naval Wargame\tools\blender\mald\build_mald.py"
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT_DIR = os.path.join(ROOT, "assets", "weapons", "mald")
TEX_DIR = os.path.join(OUT_DIR, "textures")
PREVIEW_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"
os.makedirs(TEX_DIR, exist_ok=True)
os.makedirs(PREVIEW_DIR, exist_ok=True)


# ==============================================================================
# PURE-NUMPY 2048x2048 GULL-GREY COMPOSITE & GOLD RF BAND PBR GENERATOR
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
    """Generate 2048x2048 cylindrical/longitudinal MALD airframe PBR (u = longitudinal Y, v = circumference)."""
    H, W = 1024, 2048
    n_mac = smooth_noise(H, W, 96, 96, 501)
    n_med = smooth_noise(H, W, 24, 24, 502)
    n_fin = smooth_noise(H, W, 6, 6, 503)

    # Authentic USAF/USN FS 36375 Light Compass Ghost Grey matte composite with subtle weathering (ref1 & ref2!)
    alb = np.ones((H, W, 3), dtype=np.float32)
    alb[:, :, 0] = 0.55 + (n_mac - 0.5) * 0.055 + (n_med - 0.5) * 0.024 + (n_fin - 0.5) * 0.010
    alb[:, :, 1] = 0.58 + (n_mac - 0.5) * 0.055 + (n_med - 0.5) * 0.024 + (n_fin - 0.5) * 0.010
    alb[:, :, 2] = 0.61 + (n_mac - 0.5) * 0.055 + (n_med - 0.5) * 0.024 + (n_fin - 0.5) * 0.010

    hgt = (n_fin - 0.5) * 0.035 + (n_med - 0.5) * 0.018
    ao = np.ones((H, W), dtype=np.float32)
    rough = np.clip(0.52 + (n_mac - 0.5) * 0.18 + (n_med - 0.5) * 0.08, 0.34, 0.84)
    metal = np.full((H, W), 0.10, dtype=np.float32)

    # Longitudinal UV: u = (y + 1.45) / 2.90 -> col = int(u * W)
    def y_to_u(y):
        return max(0, min(W - 1, int((y + 1.45) / 2.90 * W)))

    # Signature metallic gold/ochre RF emitter band behind nose cone (Y = +0.86 .. +0.98 m, ref2!)
    u0, u1 = y_to_u(0.86), y_to_u(0.98)
    alb[:, u0:u1, 0] = 0.68 + (n_med[:, u0:u1] - 0.5) * 0.04
    alb[:, u0:u1, 1] = 0.53 + (n_med[:, u0:u1] - 0.5) * 0.03
    alb[:, u0:u1, 2] = 0.15 + (n_med[:, u0:u1] - 0.5) * 0.02
    metal[:, u0:u1] = 0.55
    rough[:, u0:u1] = 0.32

    # Crisp circumferential fuselage section panel seams & rivets (ref2!)
    for sy in (-1.15, -0.58, 0.12, 0.62, 0.86, 0.98):
        uc = y_to_u(sy)
        hgt[:, max(0, uc - 2):min(W, uc + 3)] -= 0.42
        ao[:, max(0, uc - 3):min(W, uc + 4)] *= 0.74
        alb[:, max(0, uc - 2):min(W, uc + 3)] *= 0.80
        # Flush fastener dots flanking seam
        for rv in range(24, H, 48):
            for du in (-12, 12):
                ru = max(2, min(W - 3, uc + du))
                hgt[rv - 2:rv + 2, ru - 2:ru + 2] -= 0.24
                alb[rv - 2:rv + 2, ru - 2:ru + 2] *= 0.82

    # Subtle side maintenance stencil block on port/starboard mid-forward flanks (v ~ 0.0 & 0.5, NOT top/belly!)
    pu0, pu1 = y_to_u(0.38), y_to_u(0.58)
    for pr0, pr1 in ((485, 535), (0, 26), (998, 1024)):
        alb[pr0:pr1, pu0:pu1] *= 0.84
        for ln in range(pr0 + 6, pr1 - 4, 8):
            alb[ln:ln + 2, pu0 + 6:pu1 - 6] *= 0.62

    # Subtle aft turbojet heat-soot darkening near tail nozzle (Y < -1.25)
    u_aft = y_to_u(-1.25)
    ramp = np.linspace(1.0, 0.0, max(1, u_aft), dtype=np.float32)[None, :]
    alb[:, :u_aft] *= (1.0 - ramp[:, :, None] * 0.20)
    rough[:, :u_aft] = np.clip(rough[:, :u_aft] + ramp * 0.18, 0.22, 0.88)

    p_alb = os.path.join(TEX_DIR, "mald_albedo.png")
    p_nrm = os.path.join(TEX_DIR, "mald_normal.png")
    p_orm = os.path.join(TEX_DIR, "mald_orm.png")
    save_png(alb, p_alb, True)
    save_png(normal_from_height(hgt, 2.4), p_nrm, False)
    save_png(np.dstack([ao, rough, metal]), p_orm, False)
    return (p_alb, p_nrm, p_orm)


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
    mix_ao.inputs["Factor"].default_value = 0.48
    nt.links.new(t_alb.outputs["Color"], mix_ao.inputs["A"])
    nt.links.new(sep.outputs["Red"], mix_ao.inputs["B"])
    nt.links.new(mix_ao.outputs["Result"], bsdf.inputs["Base Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nmap.inputs["Strength"].default_value = 0.90
    nt.links.new(t_nrm.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def make_solid_mat(name, rgba, metallic=0.1, roughness=0.45):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (rgba[0], rgba[1], rgba[2], 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    return m


def body_uv(co):
    u = (co.y + 1.45) / 2.90
    ang = math.atan2(co.z, co.x)
    v = (ang + math.pi) / (2.0 * math.pi)
    return (u, v)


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
            loop[uv].uv = (0.25, 0.5)
    tmp.free()


def add_tube(bm, uv, p0, p1, r0, r1=None, seg=20, mat_idx=0, cap=True):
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
            loop[uv].uv = (0.25, 0.5)
    if cap:
        bm.faces.new(list(reversed(r0_v))).material_index = mat_idx
        bm.faces.new(r1_v).material_index = mat_idx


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


def make_empty(name, parent=None, loc=(0, 0, 0), rot=(0, 0, 0), size=0.18):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = "PLAIN_AXES"
    e.empty_display_size = size
    e.location = loc
    e.rotation_euler = rot
    bpy.context.scene.collection.objects.link(e)
    if parent is not None:
        e.parent = parent
    return e


def superellipse_ring(y, rx, rz, n_exp, z_off=0.0, n_pts=24):
    """Smooth superellipse cross-section: n_exp=2.0 -> circle/oval; n_exp=3.4 -> stealth chamfered square!"""
    pts = []
    for i in range(n_pts):
        a = 2.0 * math.pi * i / n_pts
        ca, sa = math.cos(a), math.sin(a)
        x = math.copysign(abs(ca) ** (2.0 / n_exp), ca) * rx
        z = math.copysign(abs(sa) ** (2.0 / n_exp), sa) * rz + z_off
        pts.append((x, y, z))
    return pts


def build_flat_fin(bm, uv, poly_yz, x_center, half_thick, mat_idx=0):
    """Build crisp flat-sided beveled trapezoidal vertical stabilizer fin (ZERO smooth-shading ballooning!)."""
    tmp = bmesh.new()
    v_l = [tmp.verts.new((x_center - half_thick, y, z)) for y, z in poly_yz]
    v_r = [tmp.verts.new((x_center + half_thick, y, z)) for y, z in poly_yz]
    tmp.faces.new(list(reversed(v_l)))
    tmp.faces.new(v_r)
    for k in range(len(poly_yz)):
        kn = (k + 1) % len(poly_yz)
        tmp.faces.new((v_l[k], v_l[kn], v_r[kn], v_r[k]))
    bmesh.ops.recalc_face_normals(tmp, faces=list(tmp.faces))
    bmesh.ops.bevel(tmp, geom=list(tmp.edges), offset=0.0025, segments=1, affect="EDGES", clamp_overlap=True)
    tmp.verts.ensure_lookup_table()
    vmap = {v.index: bm.verts.new(v.co) for v in tmp.verts}
    for f in tmp.faces:
        nf = bm.faces.new([vmap[v.index] for v in f.verts])
        nf.smooth = False
        nf.material_index = mat_idx
        for loop in nf.loops:
            loop[uv].uv = (0.25, 0.5)
    tmp.free()


# ==============================================================================
# MAIN ADM-160B/C MALD DECOY BUILDER
# ==============================================================================
def build_mald():
    p_alb, p_nrm, p_orm = generate_textures()

    m_body = make_pbr_mat("MALD_Body", p_alb, p_nrm, p_orm)
    m_dark = make_solid_mat("MALD_DarkBay", (0.018, 0.020, 0.024), metallic=0.25, roughness=0.82)
    m_nozzle = make_solid_mat("MALD_NozzleMetal", (0.20, 0.19, 0.18), metallic=0.88, roughness=0.34)
    m_wing = make_solid_mat("MALD_WingGrey", (0.55, 0.58, 0.61), metallic=0.10, roughness=0.50)

    # Material slots: 0=m_body, 1=m_dark, 2=m_nozzle, 3=m_wing
    mats = [m_body, m_dark, m_nozzle, m_wing]

    root = make_empty("MALD")
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # ==========================================================================
    # 1. STEALTHY CHINED CHAMFERED-SQUARE FUSELAGE + SILKY OGIVE NOSE (L = 2.85 m)
    # ==========================================================================
    # (y, rx, rz, n_exp, z_off) — chined rounded-rectangular stealth cross-section (n_exp=4.4, ref2!)
    fuse_st = [
        ( 1.425, 0.004, 0.004, 2.0,  0.000),
        ( 1.410, 0.022, 0.020, 2.1,  0.000),
        ( 1.380, 0.042, 0.038, 2.3,  0.000),
        ( 1.330, 0.064, 0.056, 2.6,  0.000),
        ( 1.250, 0.086, 0.076, 3.0,  0.000),
        ( 1.140, 0.106, 0.094, 3.5,  0.000),
        ( 1.000, 0.119, 0.108, 4.0,  0.000),
        ( 0.850, 0.123, 0.115, 4.4,  0.000),
        ( 0.600, 0.124, 0.117, 4.6,  0.000),
        ( 0.200, 0.124, 0.117, 4.6,  0.000),
        (-0.300, 0.124, 0.117, 4.6,  0.000),
        (-0.750, 0.122, 0.115, 4.0,  0.002),
        (-1.100, 0.114, 0.108, 3.0,  0.006),
        (-1.320, 0.100, 0.098, 2.2,  0.010),
        (-1.410, 0.090, 0.090, 2.0,  0.010),
    ]
    rings = []
    for y, rx, rz, ne, zo in fuse_st:
        rings.append((y, [bm.verts.new(p) for p in superellipse_ring(y, rx, rz, ne, zo, n_pts=28)]))

    for ri in range(len(rings) - 1):
        y0, r0 = rings[ri]
        y1, r1 = rings[ri + 1]
        u0, u1 = (y0 + 1.45) / 2.90, (y1 + 1.45) / 2.90
        for i in range(28):
            j = (i + 1) % 28
            v0, v1 = i / 28.0, (i + 1) / 28.0  # Continuous non-wrapping UV — ZERO seam smearing!
            f = bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
            f.smooth = True
            f.material_index = 0
            for loop, uvp in zip(f.loops, [(u0, v0), (u0, v1), (u1, v1), (u1, v0)]):
                loop[uv].uv = uvp
    bm.faces.new(rings[0][1]).material_index = 0
    bm.faces.new(list(reversed(rings[-1][1]))).material_index = 1

    # Deep dark recessed wing-fold slot strictly AFT of wing root (wings fold rearward, ref1 & ref2!)
    for s in (-1, 1):
        append_box(bm, uv, (s * 0.121, -0.34, -0.042), (0.016, 0.88, 0.036), mat_idx=1)

    # Contoured aerodynamic BRU-46/A 14-inch sway-brace suspension lugs on upper spine (NOT raw boxes!)
    for ly in (0.35, -0.005):
        add_tube(bm, uv, (0.0, ly - 0.022, 0.118), (0.0, ly + 0.022, 0.118), 0.010, 0.010, seg=10, mat_idx=2)
        add_tube(bm, uv, (-0.012, ly, 0.130), (0.012, ly, 0.130), 0.006, 0.006, seg=10, mat_idx=2)

    # ==========================================================================
    # 2. VENTRAL TJ-150 MICRO-TURBOJET INTAKE SCOOP (DEEP DARK THROAT + LIP + DIVERTER, ref1 & ref2!)
    # ==========================================================================
    # Outer faired semi-elliptical belly intake duct with small boundary-layer diverter gap at mouth (Y = -0.52 .. -1.36 m)
    in_st = [
        (-0.52, 0.068, 0.042, -0.158),
        (-0.56, 0.072, 0.046, -0.156),
        (-0.75, 0.078, 0.052, -0.144),
        (-1.05, 0.082, 0.054, -0.122),
        (-1.28, 0.078, 0.052, -0.080),
        (-1.38, 0.068, 0.048, -0.032),
    ]
    in_rings = []
    for y, rx, rz, zo in in_st:
        in_rings.append((y, [bm.verts.new(p) for p in superellipse_ring(y, rx, rz, 2.2, zo, n_pts=20)]))
    for ri in range(len(in_rings) - 1):
        y0, r0 = in_rings[ri]
        y1, r1 = in_rings[ri + 1]
        u0, u1 = (y0 + 1.45) / 2.90, (y1 + 1.45) / 2.90
        for i in range(20):
            j = (i + 1) % 20
            v0, v1 = i / 20.0, (i + 1) / 20.0
            f = bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
            f.smooth = True
            f.material_index = 0
            for loop, uvp in zip(f.loops, [(u0, v0), (u0, v1), (u1, v1), (u1, v0)]):
                loop[uv].uv = uvp
    # Real recessed deep dark intake duct throat (0.18 m deep inside thin lip, ref2!)
    lip_in = [bm.verts.new(p) for p in superellipse_ring(-0.522, 0.060, 0.034, 2.2, -0.158, n_pts=20)]
    throat_back = [bm.verts.new(p) for p in superellipse_ring(-0.700, 0.054, 0.030, 2.2, -0.148, n_pts=20)]
    r_lip_out = in_rings[0][1]
    for i in range(20):
        j = (i + 1) % 20
        fl = bm.faces.new((r_lip_out[i], lip_in[i], lip_in[j], r_lip_out[j]))
        fl.smooth = True
        fl.material_index = 2  # crisp metallic inlet lip
        ft = bm.faces.new((lip_in[i], throat_back[i], throat_back[j], lip_in[j]))
        ft.smooth = True
        ft.material_index = 1  # deep dark shadowed duct wall
    bm.faces.new(throat_back).material_index = 1
    bm.faces.new(list(reversed(in_rings[-1][1]))).material_index = 0
    # Small boundary-layer diverter pylon between intake lip and belly
    append_box(bm, uv, (0.0, -0.60, -0.118), (0.055, 0.14, 0.025), mat_idx=1)

    # Circular Metallic TJ-150 Turbojet Exhaust Nozzle + Center Exhaust Cone (ref1!)
    add_tube(bm, uv, (0.0, -1.39, 0.010), (0.0, -1.445, 0.010), 0.078, 0.064, seg=24, mat_idx=2, cap=False)
    add_tube(bm, uv, (0.0, -1.40, 0.010), (0.0, -1.440, 0.010), 0.062, 0.056, seg=24, mat_idx=1, cap=False)
    add_tube(bm, uv, (0.0, -1.38, 0.010), (0.0, -1.455, 0.010), 0.032, 0.005, seg=18, mat_idx=2, cap=True)  # turbine bullet cone

    # ==========================================================================
    # 3. COMPACT SWEPT TAIL EMPENNAGE (MATCHING ref1_mald_flight.jpg PROPORTIONS!)
    # ==========================================================================
    # Compact stubby swept dorsal vertical stabilizer (~0.95x fuselage height above spine, ref1!)
    build_flat_fin(bm, uv, [(-1.38, 0.08), (-1.14, 0.08), (-1.24, 0.255), (-1.38, 0.255)], 0.0, 0.006, mat_idx=3)
    # Compact swept ventral stabilizer fin
    build_flat_fin(bm, uv, [(-1.38, -0.07), (-1.18, -0.07), (-1.28, -0.20), (-1.38, -0.20)], 0.0, 0.005, mat_idx=3)
    # Slim, sleek tapered horizontal stabilizer tailplanes (NOT thick flat slabs!)
    for s in (-1, 1):
        tmp_h = bmesh.new()
        r_root = [
            tmp_h.verts.new((s * 0.07, -1.16, 0.010)),
            tmp_h.verts.new((s * 0.07, -1.24, 0.016)),
            tmp_h.verts.new((s * 0.07, -1.36, 0.010)),
            tmp_h.verts.new((s * 0.07, -1.24, 0.004)),
        ]
        r_tip = [
            tmp_h.verts.new((s * 0.27, -1.25, 0.010)),
            tmp_h.verts.new((s * 0.27, -1.30, 0.0125)),
            tmp_h.verts.new((s * 0.27, -1.36, 0.010)),
            tmp_h.verts.new((s * 0.27, -1.30, 0.0075)),
        ]
        for k in range(4):
            kn = (k + 1) % 4
            tmp_h.faces.new((r_root[k], r_root[kn], r_tip[kn], r_tip[k]) if s > 0 else (r_root[kn], r_root[k], r_tip[k], r_tip[kn]))
        tmp_h.faces.new(r_tip if s > 0 else list(reversed(r_tip)))
        bmesh.ops.recalc_face_normals(tmp_h, faces=list(tmp_h.faces))
        tmp_h.verts.ensure_lookup_table()
        vmap = {v.index: bm.verts.new(v.co) for v in tmp_h.verts}
        for f in tmp_h.faces:
            nf = bm.faces.new([vmap[v.index] for v in f.verts])
            nf.smooth = False
            nf.material_index = 3
            for loop in nf.loops:
                loop[uv].uv = (0.25, 0.5)
        tmp_h.free()

    make_obj("MALD_Fuselage", bm, mats, parent=root)

    # ==========================================================================
    # 4. ARTICULATED FOLDING HIGH-ASPECT-RATIO WINGS (Wing_L, Wing_R — Span = 1.71 m!)
    # ==========================================================================
    # Root hinge pivots at (s*0.095, +0.08, -0.042); deployed at 0 deg, fold aft by +/-82 deg around Z!
    for s, w_name in ((-1, "Wing_L"), (1, "Wing_R")):
        piv = make_empty(w_name, parent=root, loc=(s * 0.095, 0.08, -0.042), size=0.14)
        bm_w = bmesh.new()
        uv_w = bm_w.loops.layers.uv.new("UVMap")
        # Crisp tapered airfoil wing extending spanwise from x=0.0 (hinge) to x=s*0.76 (total span = 1.71 m!)
        # 8 deg aft sweep, chord tapers 0.165 m root -> 0.105 m tip
        w_st = [
            (0.00,  0.06, -0.105, 0.018),
            (0.38,  0.00, -0.135, 0.014),
            (0.76, -0.05, -0.155, 0.009),
        ]
        w_rings = []
        for dx, y_le, y_te, th in w_st:
            x = s * dx
            ch = y_le - y_te
            # Clean 8-point airfoil cross-section
            pts = [
                (x, y_le, 0.0),
                (x, y_le - ch * 0.25,  th * 0.58),
                (x, y_le - ch * 0.55,  th * 0.45),
                (x, y_te, 0.002),
                (x, y_te, -0.002),
                (x, y_le - ch * 0.55, -th * 0.38),
                (x, y_le - ch * 0.25, -th * 0.48),
            ]
            w_rings.append([bm_w.verts.new(p) for p in pts])
        for ri in range(len(w_rings) - 1):
            r0, r1 = w_rings[ri], w_rings[ri + 1]
            for k in range(len(r0)):
                kn = (k + 1) % len(r0)
                f = bm_w.faces.new((r0[k], r0[kn], r1[kn], r1[k]) if s > 0 else (r0[kn], r0[k], r1[k], r1[kn]))
                f.smooth = False
                f.material_index = 3
                for loop in f.loops:
                    loop[uv_w].uv = (0.25, 0.5)
        bm_w.faces.new(w_rings[-1] if s > 0 else list(reversed(w_rings[-1]))).material_index = 3
        bm_w.faces.new(list(reversed(w_rings[0])) if s > 0 else w_rings[0]).material_index = 3
        make_obj(f"{w_name}_Mesh", bm_w, mats, parent=piv)

    # Named Runtime Empties
    make_empty("Exhaust_Jet", parent=root, loc=(0.0, -1.45, 0.010), size=0.16)
    make_empty("Lug_Fwd", parent=root, loc=(0.0, 0.35, 0.138), size=0.10)
    make_empty("Lug_Aft", parent=root, loc=(0.0, -0.005, 0.138), size=0.10)

    # ==========================================================================
    # 5. LOW-POLY FAR LOD (MALD_Far ~44 tris)
    # ==========================================================================
    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    append_box(bm_f, uv_f, (0.0, 0.0, 0.0), (0.24, 2.80, 0.23), mat_idx=0)
    append_box(bm_f, uv_f, (0.0, -0.02, -0.04), (1.71, 0.14, 0.02), mat_idx=3)
    append_box(bm_f, uv_f, (0.0, -1.28, 0.18), (0.02, 0.24, 0.32), mat_idx=3)
    make_obj("MALD_Far", bm_f, mats, parent=root)

    return root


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
    bg.inputs["Color"].default_value = (0.42, 0.50, 0.60, 1.0)
    bg.inputs["Strength"].default_value = 0.90

    def add_area(name, loc, target, energy, sx, sy, color=(1, 1, 1)):
        ld = bpy.data.lights.new(name, type="AREA")
        ld.energy, ld.shape, ld.size, ld.size_y, ld.color = energy, "RECTANGLE", sx, sy, color
        lo = bpy.data.objects.new(name, ld)
        lo.location = loc
        lo.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        sc.collection.objects.link(lo)

    add_area("KeyLight",  (4.0, 3.8, 4.8), (0.0, 0.0, 0.0), 1400, 3.0, 2.5, (1.0, 0.98, 0.94))
    add_area("FillLight", (-4.2, 2.2, -1.8), (0.0, 0.0, 0.0), 750, 3.5, 2.5, (0.84, 0.91, 1.0))
    add_area("RimLight",  (-2.5, -4.5, 3.0), (0.0, 0.0, 0.0), 850, 3.0, 2.0, (0.95, 0.98, 1.0))

    cam_d = bpy.data.cameras.new("StudioCam")
    cam_d.clip_start, cam_d.clip_end = 0.05, 100.0
    cam = bpy.data.objects.new("StudioCam", cam_d)
    sc.collection.objects.link(cam)
    sc.camera = cam
    return sc, cam


def aim_cam(cam, pos, target, lens=50.0):
    cam.data.lens = lens
    cam.location = pos
    cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    root = build_mald()
    export_gltf(root, os.path.join(OUT_DIR, "mald.gltf"))

    for o in root.children_recursive:
        if o.name.endswith("_Far"):
            o.hide_render = True

    sc, cam = setup_studio_eevee()

    def render(fn):
        sc.render.filepath = os.path.join(PREVIEW_DIR, fn)
        bpy.ops.render.render(write_still=True)

    # 1. Ventral-Front 3/4 View (matching ref2_mald_static.jpg: gold RF band, belly intake, deployed wings!)
    aim_cam(cam, (-2.6, 2.8, -1.1), (0.0, 0.0, -0.02), lens=50.0)
    render("mald_1_front_ventral_34.png")

    # 2. Aft-Starboard 3/4 View (matching ref1_mald_flight.jpg: TJ-150 nozzle, belly intake, 4-fin tail & wings!)
    aim_cam(cam, (2.6, -2.9, 1.0), (0.0, -0.15, 0.0), lens=50.0)
    render("mald_2_aft_34.png")

    # 3. Starboard Side Profile (100% uncropped)
    aim_cam(cam, (4.8, 0.0, 0.0), (0.0, 0.0, 0.0), lens=52.0)
    render("mald_3_side_profile.png")

    # 4. Top-Down Planform View (100% uncropped)
    cam.data.lens = 48.0
    cam.location = (0.0, 0.0, 4.8)
    cam.rotation_euler = (0.0, 0.0, math.radians(-90.0))
    render("mald_4_top_planform.png")

    print("ALL 4 MALD STUDIO PREVIEWS RENDERED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
