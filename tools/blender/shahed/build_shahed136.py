r"""Shahed-136 / Geran-2 Loitering Munition — 1:1 Procedural Blender 5.2 Generator.

Built for Naval Wargame.
Outputs:
  - assets/weapons/shahed136/shahed136.gltf  (LOD0 + Shahed_Far, Propeller pivot, detachable Booster_RATO + Exhaust_Booster, Exhaust_Engine)
  - 4 studio verification renders in artifact folder (shahed_1..4.png)

Coordinate convention (export_yup=True, matching jh7.gltf / h6.gltf):
  Blender: +Y nose forward, +X starboard, +Z up -> Godot: -Z nose forward, +X starboard, +Y up.
Exact 1:1 dimensions (ref3_shahed_3view.png):
  Length: 3.50 m (Y = -1.75 .. +1.75 m)
  Wingspan: 2.50 m (X = -1.25 .. +1.25 m)
  Wingtip Endplate Height: 0.56 m

Usage:
  D:\Blender\blender.exe -b --python "D:\Naval Wargame\tools\blender\shahed\build_shahed136.py"
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT_DIR = os.path.join(ROOT, "assets", "weapons", "shahed136")
TEX_DIR = os.path.join(OUT_DIR, "textures")
PREVIEW_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"
os.makedirs(TEX_DIR, exist_ok=True)
os.makedirs(PREVIEW_DIR, exist_ok=True)


# ==============================================================================
# PURE-NUMPY 2048x2048 COMPOSITE AIRFRAME PBR GENERATOR
# ==============================================================================
FONT = {
    "S": [((4,1),(3,0)),((3,0),(1,0)),((1,0),(0,1)),((0,1),(0,2.2)),((0,2.2),(4,3.8)),((4,3.8),(4,5)),((4,5),(3,6)),((3,6),(1,6)),((1,6),(0,5))],
    "-": [((0.8,3),(3.2,3))],
    "1": [((1,1.2),(2.2,0)),((2.2,0),(2.2,6)),((0.8,6),(3.4,6))],
    "3": [((0.5,0.6),(1.2,0)),((1.2,0),(3,0)),((3,0),(4,1)),((4,1),(4,2.2)),((4,2.2),(2.8,3)),((1.6,3),(2.8,3)),((2.8,3),(4,3.8)),((4,3.8),(4,5)),((4,5),(3,6)),((3,6),(1.2,6)),((1.2,6),(0.4,5.2))],
    "6": [((3.6,0.8),(2.8,0)),((2.8,0),(1.2,0)),((1.2,0),(0,1.2)),((0,1.2),(0,4.8)),((0,4.8),(1.2,6)),((1.2,6),(2.8,6)),((2.8,6),(4,4.8)),((4,4.8),(4,3.6)),((4,3.6),(2.8,2.6)),((2.8,2.6),(0,2.6))],
}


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


def normal_from_height(hgt, strength=2.2):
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
    """Generate 2048x2048 planar top-down Shahed-136 composite PBR + S-136 fin stencil."""
    H, W = 2048, 2048
    n_mac = smooth_noise(H, W, 128, 128, 301)
    n_med = smooth_noise(H, W, 32, 32, 302)
    n_fin = smooth_noise(H, W, 8, 8, 303)

    # Warm desert-grey / light sand-grey matte composite with realistic weathering & panel contrast (ref1 & ref2!)
    alb = np.ones((H, W, 3), dtype=np.float32)
    alb[:, :, 0] = 0.70 + (n_mac - 0.5) * 0.055 + (n_med - 0.5) * 0.028 + (n_fin - 0.5) * 0.012
    alb[:, :, 1] = 0.68 + (n_mac - 0.5) * 0.055 + (n_med - 0.5) * 0.028 + (n_fin - 0.5) * 0.012
    alb[:, :, 2] = 0.62 + (n_mac - 0.5) * 0.048 + (n_med - 0.5) * 0.024 + (n_fin - 0.5) * 0.010

    hgt = (n_fin - 0.5) * 0.035 + (n_med - 0.5) * 0.020
    ao = np.ones((H, W), dtype=np.float32)
    rough = np.clip(0.54 + (n_mac - 0.5) * 0.18 + (n_med - 0.5) * 0.08, 0.30, 0.88)
    metal = np.full((H, W), 0.08, dtype=np.float32)

    # UV mapping: u = (x + 1.30) / 2.60 (0..1), v = (y + 1.80) / 3.60 (0..1 -> row = (1-v)*H)
    def rect_panel(x0, x1, y0, y1, lw=3):
        u0, u1 = int((x0 + 1.30) / 2.60 * W), int((x1 + 1.30) / 2.60 * W)
        r1, r0 = int((1.0 - (y0 + 1.80) / 3.60) * H), int((1.0 - (y1 + 1.80) / 3.60) * H)
        u0, u1 = max(0, min(W - 1, u0)), max(0, min(W - 1, u1))
        r0, r1 = max(0, min(H - 1, r0)), max(0, min(H - 1, r1))
        for rr in (r0, r1):
            hgt[max(0, rr - lw):min(H, rr + lw), u0:u1] -= 0.42
            ao[max(0, rr - lw):min(H, rr + lw), u0:u1] *= 0.72
            alb[max(0, rr - lw):min(H, rr + lw), u0:u1] *= 0.78
        for uu in (u0, u1):
            hgt[r0:r1, max(0, uu - lw):min(W, uu + lw)] -= 0.42
            ao[r0:r1, max(0, uu - lw):min(W, uu + lw)] *= 0.72
            alb[r0:r1, max(0, uu - lw):min(W, uu + lw)] *= 0.78

    # Authentic Shahed-136 rectangular wing & fuselage inspection hatches (ref2 & ref3!)
    for s in (-1, 1):
        rect_panel(min(s * 0.22, s * 0.62), max(s * 0.22, s * 0.62), -0.82, -0.32, lw=3)
        rect_panel(min(s * 0.30, s * 0.88), max(s * 0.30, s * 0.88), -1.30, -0.92, lw=3)
        rect_panel(min(s * 0.20, s * 1.18), max(s * 0.20, s * 1.18), -1.56, -1.36, lw=3)  # elevon hinge seam
    rect_panel(-0.11, 0.11, -1.25, -0.45, lw=3)  # spine avionics access panel
    rect_panel(-0.10, 0.10, -0.35, 0.35, lw=3)   # forward fuel/electronics bay

    # Dark composite nose-warhead separation collar band (Y = +0.94 .. +1.01 m, ref1 & ref2!)
    r_col1 = int((1.0 - (0.94 + 1.80) / 3.60) * H)
    r_col0 = int((1.0 - (1.01 + 1.80) / 3.60) * H)
    alb[r_col0:r_col1, :] = (0.09, 0.10, 0.11)
    rough[r_col0:r_col1, :] = 0.44
    hgt[r_col0 - 2:r_col0 + 2, :] -= 0.35
    hgt[r_col1 - 2:r_col1 + 2, :] -= 0.35

    # Subtle engine oil/exhaust darkening near aft fuselage cutout
    yy_n, xx_n = np.mgrid[0:H, 0:W]
    vy = 1.80 - (yy_n / H) * 3.60
    vx = (xx_n / W) * 2.60 - 1.30
    soot = np.clip(1.0 - np.sqrt((vx / 0.28) ** 2 + ((vy + 1.56) / 0.26) ** 2), 0.0, 1.0)
    alb *= (1.0 - soot[:, :, None] * 0.22)
    rough = np.clip(rough + soot * 0.18, 0.30, 0.92)

    p_alb = os.path.join(TEX_DIR, "shahed_albedo.png")
    p_nrm = os.path.join(TEX_DIR, "shahed_normal.png")
    p_orm = os.path.join(TEX_DIR, "shahed_orm.png")
    save_png(alb, p_alb, True)
    save_png(normal_from_height(hgt, 2.2), p_nrm, False)
    save_png(np.dstack([ao, rough, metal]), p_orm, False)

    # Wingtip Endplate Fin Stencil Decal ("S-136", 512x512 RGBA)
    SH, SW = 512, 512
    st_img = np.zeros((SH, SW, 4), dtype=np.float32)
    sy, sx = np.mgrid[0:SH, 0:SW]
    text = "S-136"
    sc = 11.5
    adv = 5.4 * sc
    x0_s = SW * 0.5 - len(text) * adv * 0.5 + 0.6 * sc
    y0_s = SH * 0.42 - 3.0 * sc
    for ci, ch in enumerate(text):
        segs = FONT.get(ch, [])
        ox = x0_s + ci * adv
        for p0, p1 in segs:
            ax, ay = ox + p0[0] * sc, y0_s + p0[1] * sc
            bx, by = ox + p1[0] * sc, y0_s + p1[1] * sc
            dx, dy = bx - ax, by - ay
            t = np.clip(((sx - ax) * dx + (sy - ay) * dy) / max(1e-5, dx * dx + dy * dy), 0.0, 1.0)
            dist = np.sqrt((sx - (ax + t * dx)) ** 2 + (sy - (ay + t * dy)) ** 2)
            cov = np.clip(sc * 0.88 - dist, 0.0, 1.0)
            for c in range(3):
                st_img[:, :, c] = np.maximum(st_img[:, :, c], cov * 0.03)
            st_img[:, :, 3] = np.maximum(st_img[:, :, 3], np.clip(cov * 2.5, 0.0, 1.0))
    # Bold underline bar under S-136 (matching ref2!)
    bar_mask = (sy >= int(SH * 0.58)) & (sy <= int(SH * 0.62)) & (sx >= int(SW * 0.16)) & (sx <= int(SW * 0.84))
    st_img[bar_mask, :3] = 0.03
    st_img[bar_mask, 3] = 1.0
    p_st = os.path.join(TEX_DIR, "shahed_fin_stencil.png")
    save_png(st_img, p_st, True)

    return {"body": (p_alb, p_nrm, p_orm), "stencil": p_st}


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
    nmap.inputs["Strength"].default_value = 0.85
    nt.links.new(t_nrm.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def make_decal_mat(name, path):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.use_backface_culling = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    img = bpy.data.images.load(path, check_existing=True)
    img.colorspace_settings.name = "sRGB"
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = img
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])
    bsdf.inputs["Roughness"].default_value = 0.55
    return m


def make_solid_mat(name, rgba, metallic=0.1, roughness=0.5, spec=0.5):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (rgba[0], rgba[1], rgba[2], 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Specular IOR Level"].default_value = spec
    return m


def planar_uv(co):
    return ((co.x + 1.30) / 2.60, (co.y + 1.80) / 3.60)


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
            loop[uv].uv = planar_uv(loop.vert.co)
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
        for loop in f.loops:
            loop[uv].uv = planar_uv(loop.vert.co)
    if cap:
        for fl in (list(reversed(r0_v)), r1_v):
            fc = bm.faces.new(fl)
            fc.material_index = mat_idx
            for loop in fc.loops:
                loop[uv].uv = planar_uv(loop.vert.co)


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


def make_empty(name, parent=None, loc=(0, 0, 0), rot=(0, 0, 0)):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = "PLAIN_AXES"
    e.empty_display_size = 0.25
    e.location = loc
    e.rotation_euler = rot
    bpy.context.scene.collection.objects.link(e)
    if parent is not None:
        e.parent = parent
    return e


# ==============================================================================
# MAIN SHAHED-136 BUILDER
# ==============================================================================
def build_shahed136():
    tex = generate_textures()

    m_body = make_pbr_mat("Shahed_Body", *tex["body"])
    m_dark = make_solid_mat("Shahed_DarkMetal", (0.11, 0.12, 0.13), metallic=0.72, roughness=0.40)
    m_alum = make_solid_mat("Shahed_EngineCast", (0.24, 0.25, 0.27), metallic=0.84, roughness=0.38)
    m_exh = make_solid_mat("Shahed_ExhaustSteel", (0.20, 0.15, 0.12), metallic=0.80, roughness=0.46)
    m_prop = make_solid_mat("Shahed_PropWood", (0.20, 0.13, 0.08), metallic=0.05, roughness=0.36)
    m_rato = make_solid_mat("Shahed_RATO_Olive", (0.24, 0.27, 0.21), metallic=0.38, roughness=0.46)
    m_stencil = make_decal_mat("Shahed_FinStencil", tex["stencil"])

    # Material slots: 0=m_body, 1=m_dark, 2=m_alum, 3=m_exh, 4=m_prop, 5=m_rato
    mats = [m_body, m_dark, m_alum, m_exh, m_prop, m_rato]

    root = make_empty("Shahed136")
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # ==========================================================================
    # 1. BLENDED CROPPED-DELTA WING-BODY + OGIVE WARHEAD NOSE (3.50 m L x 2.50 m Span)
    # ==========================================================================
    # Dense 21-station smooth ogive nose + blended cropped-delta wing-body (ZERO nose faceting!)
    stations = [
        ( 1.750, 0.006, 0.006,  0.006, -0.006, 0.003),
        ( 1.738, 0.042, 0.042,  0.042, -0.042, 0.012),
        ( 1.712, 0.078, 0.078,  0.078, -0.078, 0.020),
        ( 1.670, 0.108, 0.108,  0.108, -0.108, 0.028),
        ( 1.610, 0.132, 0.132,  0.132, -0.132, 0.034),
        ( 1.530, 0.150, 0.150,  0.150, -0.150, 0.040),
        ( 1.430, 0.161, 0.161,  0.161, -0.161, 0.044),
        ( 1.280, 0.166, 0.166,  0.166, -0.166, 0.045),
        ( 1.020, 0.168, 0.168,  0.168, -0.168, 0.045),  # Warhead collar fwd
        ( 0.920, 0.175, 0.172,  0.170, -0.168, 0.050),  # Collar aft / wing root start
        ( 0.650, 0.340, 0.195,  0.176, -0.165, 0.062),
        ( 0.300, 0.560, 0.215,  0.180, -0.160, 0.072),
        (-0.100, 0.800, 0.225,  0.178, -0.154, 0.078),
        (-0.500, 1.030, 0.225,  0.172, -0.146, 0.074),
        (-0.880, 1.240, 0.215,  0.162, -0.136, 0.060),  # Cropped delta wingtip corner
        (-1.200, 1.246, 0.200,  0.148, -0.122, 0.042),
        (-1.420, 1.246, 0.182,  0.132, -0.108, 0.024),
        (-1.550, 1.246, 0.165,  0.118, -0.095, 0.010),  # Crisp trailing edge
    ]

    # 32-point smooth cross-section per station (continuous blended fuselage spine + airfoil wings!)
    N_PTS = 32
    rings = []
    for y, hs, frx, zt, zb, wt in stations:
        ring = []
        for i in range(N_PTS):
            ang = 2.0 * math.pi * i / N_PTS  # 0 = +X stbd tip, pi/2 = top center, pi = -X port tip, 3pi/2 = bot center
            ca = math.cos(ang)
            sa = math.sin(ang)
            x = ca * hs
            # Smooth Gaussian-like blended fuselage bulge over the thin airfoil wing!
            blend = math.exp(-((x / max(0.05, frx * 1.15)) ** 2) * 1.35)
            wing_t = wt * (1.0 - 0.55 * (abs(x) / max(0.05, hs)) ** 1.4)
            z_env = (zt if sa >= 0 else abs(zb)) * blend + wing_t * (1.0 - blend)
            # Round nose purely circular where hs <= frx * 1.05
            if hs <= frx * 1.05:
                z = sa * (zt if sa >= 0 else abs(zb))
            else:
                z = sa * z_env
            ring.append(bm.verts.new((x, y, z)))
        rings.append(ring)

    for ri in range(len(rings) - 1):
        r0, r1 = rings[ri], rings[ri + 1]
        for i in range(N_PTS):
            j = (i + 1) % N_PTS
            f = bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
            f.smooth = True
            f.material_index = 0
            for loop in f.loops:
                loop[uv].uv = planar_uv(loop.vert.co)
    # Cap nose & aft engine bulkhead
    for fl, m_i in ((rings[0], 0), (list(reversed(rings[-1])), 1)):
        fc = bm.faces.new(fl)
        fc.material_index = m_i
        for loop in fc.loops:
            loop[uv].uv = planar_uv(loop.vert.co)

    # ==========================================================================
    # 2. CRISP FLAT-SIDED WINGTIP ENDPLATE VERTICAL STABILIZERS (ZERO BALLOONING/FLARE, ref2 & ref3!)
    # ==========================================================================
    for s in (-1, 1):
        # Clean thin (0.018 m) flat-sided trapezoidal fin parallel to fuselage centerline at X = s * 1.248 m!
        xm = s * 1.248
        ht = 0.009
        # 5-point crisp trapezoidal fin profile in (Y, Z)
        poly_yz = [
            (-1.56, -0.20),   # bottom rear
            (-1.08, -0.20),   # bottom front
            (-0.88,  0.00),   # leading edge apex at wingtip
            (-1.14,  0.34),   # top front
            (-1.56,  0.34),   # top rear
        ]
        tmp_f = bmesh.new()
        v_in = [tmp_f.verts.new((xm - s * ht, y, z)) for y, z in poly_yz]
        v_out = [tmp_f.verts.new((xm + s * ht, y, z)) for y, z in poly_yz]
        tmp_f.faces.new(list(reversed(v_in)) if s > 0 else v_in)
        tmp_f.faces.new(v_out if s > 0 else list(reversed(v_out)))
        for k in range(len(poly_yz)):
            kn = (k + 1) % len(poly_yz)
            tmp_f.faces.new((v_in[k], v_in[kn], v_out[kn], v_out[k]))
        bmesh.ops.recalc_face_normals(tmp_f, faces=list(tmp_f.faces))
        bmesh.ops.bevel(tmp_f, geom=list(tmp_f.edges), offset=0.003, segments=1, affect="EDGES", clamp_overlap=True)
        tmp_f.verts.ensure_lookup_table()
        vmap = {v.index: bm.verts.new(v.co) for v in tmp_f.verts}
        for f in tmp_f.faces:
            nf = bm.faces.new([vmap[v.index] for v in f.verts])
            nf.smooth = False  # Flat crisp composite plate — ZERO smooth-shading pinching!
            nf.material_index = 0
            for loop in nf.loops:
                loop[uv].uv = (0.5, 0.5)
        tmp_f.free()

        # Lower wingtip launch rail guide lug / fairing (visible in ref1!)
        append_box(bm, uv, (s * 1.22, -1.36, -0.17), (0.042, 0.34, 0.048), bevel=0.006, mat_idx=1)

        # Slender realistic elevon actuator horns & pushrods (ref2 & ref3!)
        for ex in (0.42, 0.68):
            add_tube(bm, uv, (s * ex, -1.30, 0.036), (s * ex, -1.44, 0.030), 0.005, 0.004, seg=8, mat_idx=1)
            append_box(bm, uv, (s * ex, -1.42, 0.032), (0.008, 0.045, 0.018), mat_idx=1)

    # Starboard Leading-Edge Pitot Tube (embedded cleanly into wing leading edge, ref1..ref3!)
    add_tube(bm, uv, (0.56, 0.08, 0.01), (0.56, 0.62, 0.01), 0.012, 0.006, seg=10, mat_idx=2)

    # ==========================================================================
    # 3. EXPOSED 4-CYLINDER BOXER PUSHER ENGINE (Mado MD-550, ref1 & ref2!)
    # ==========================================================================
    # Central cast-aluminum crankcase mounted on aft fuselage firewall
    append_box(bm, uv, (0.0, -1.64, 0.01), (0.14, 0.18, 0.13), bevel=0.015, mat_idx=2)
    add_tube(bm, uv, (0.0, -1.55, 0.01), (0.0, -1.78, 0.01), 0.042, 0.032, seg=16, mat_idx=1)  # prop shaft housing
    # 4 Opposed Finned Cylinders (2 port, 2 starboard) + cooling fins + twin exhaust stubs!
    for s in (-1, 1):
        for cy in (-1.60, -1.68):
            add_tube(bm, uv, (s * 0.06, cy, 0.01), (s * 0.18, cy, 0.01), 0.036, 0.034, seg=12, mat_idx=2)
            # Cooling fin rings
            for k in range(4):
                fx = s * (0.085 + k * 0.022)
                add_tube(bm, uv, (fx, cy, 0.01), (fx + s * 0.006, cy, 0.01), 0.046, 0.046, seg=12, mat_idx=1)
        # Curved twin downward exhaust pipes
        add_tube(bm, uv, (s * 0.11, -1.64, -0.02), (s * 0.13, -1.67, -0.14), 0.015, 0.014, seg=10, mat_idx=3)
        add_tube(bm, uv, (s * 0.13, -1.67, -0.14), (s * 0.13, -1.76, -0.16), 0.014, 0.013, seg=10, mat_idx=3)

    make_obj("Shahed_Airframe", bm, mats, parent=root)

    # Wingtip Fin "S-136" Stencil Decals on Outer Faces (flush 2mm off flat outer fin face, reading left-to-right!)
    for s in (-1, 1):
        bm_st = bmesh.new()
        uv_st = bm_st.loops.layers.uv.new("UVMap")
        xo = s * 1.260
        if s > 0:
            pts = [(xo, -1.52, 0.02), (xo, -1.08, 0.02), (xo, -1.08, 0.28), (xo, -1.52, 0.28)]
        else:
            pts = [(xo, -1.08, 0.02), (xo, -1.52, 0.02), (xo, -1.52, 0.28), (xo, -1.08, 0.28)]
        f_st = bm_st.faces.new([bm_st.verts.new(p) for p in pts])
        f_st.material_index = 0
        for loop, uvp in zip(f_st.loops, [(0, 0), (1, 0), (1, 1), (0, 1)]):
            loop[uv_st].uv = uvp
        make_obj(f"Shahed_FinStencil_{'R' if s > 0 else 'L'}", bm_st, [m_stencil], parent=root)

    # ==========================================================================
    # 4. SPINNING 2-BLADE PUSHER PROPELLER (Propeller Pivot!)
    # ==========================================================================
    prop_piv = make_empty("Propeller", parent=root, loc=(0.0, -1.78, 0.01))
    bm_pr = bmesh.new()
    uv_pr = bm_pr.loops.layers.uv.new("UVMap")
    # Aluminum hub + spinner cone
    add_tube(bm_pr, uv_pr, (0.0, 0.02, 0.0), (0.0, -0.055, 0.0), 0.036, 0.008, seg=16, mat_idx=2)
    # 2 sculpted twisted pusher blades (D = 0.58 m -> radius 0.29 m)
    for b_ang in (0.0, math.pi):
        blade_st = [
            (0.03, 0.024, 0.014, 24.0),
            (0.09, 0.044, 0.012, 22.0),
            (0.18, 0.048, 0.009, 17.0),
            (0.25, 0.036, 0.006, 13.0),
            (0.29, 0.014, 0.004, 10.0),
        ]
        b_rings = []
        for rad, ch, th, pitch_d in blade_st:
            pr = math.radians(pitch_d)
            # Local blade section in (X, Y, Z) before rotating by b_ang around Y
            sec = []
            for k in range(8):
                a = 2.0 * math.pi * k / 8
                lx = math.cos(a) * ch * 0.5
                ly = math.sin(a) * th * 0.5
                # Pitch twist around radial axis (Z)
                px = lx * math.cos(pr) - ly * math.sin(pr)
                py = lx * math.sin(pr) + ly * math.cos(pr)
                # Rotate around Y axis by b_ang
                rx = px * math.cos(b_ang) + rad * math.sin(b_ang)
                rz = -px * math.sin(b_ang) + rad * math.cos(b_ang)
                sec.append(bm_pr.verts.new((rx, py, rz)))
            b_rings.append(sec)
        for ri in range(len(b_rings) - 1):
            r0, r1 = b_rings[ri], b_rings[ri + 1]
            for k in range(8):
                kn = (k + 1) % 8
                f = bm_pr.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
                f.smooth = True
                f.material_index = 4
        bm_pr.faces.new(b_rings[-1]).material_index = 4
    make_obj("Propeller_Mesh", bm_pr, mats, parent=prop_piv)

    # ==========================================================================
    # 5. DETACHABLE VENTRAL RATO ROCKET BOOSTER (ref3_shahed_3view.png!)
    # ==========================================================================
    rato_piv = make_empty("Booster_RATO", parent=root, loc=(0.0, -0.88, -0.225))
    bm_rt = bmesh.new()
    uv_rt = bm_rt.loops.layers.uv.new("UVMap")
    # Cylindrical olive solid rocket motor (L = 0.82 m, D = 0.125 m)
    add_tube(bm_rt, uv_rt, (0.0, -0.34, 0.0), (0.0, 0.34, 0.0), 0.062, 0.062, seg=20, mat_idx=5)
    add_tube(bm_rt, uv_rt, (0.0, 0.34, 0.0), (0.0, 0.42, 0.0), 0.062, 0.015, seg=20, mat_idx=5)  # rounded fwd cap
    # Twin quick-release belly attachment lugs & clamp bands
    for cy in (-0.22, 0.22):
        add_tube(bm_rt, uv_rt, (0.0, cy - 0.018, 0.0), (0.0, cy + 0.018, 0.0), 0.068, 0.068, seg=20, mat_idx=1)
        append_box(bm_rt, uv_rt, (0.0, cy, 0.072), (0.036, 0.040, 0.065), mat_idx=1)
    # Downward-canted (20 deg) steel rocket nozzle!
    noz_dir = Vector((0.0, -math.cos(math.radians(20.0)), -math.sin(math.radians(20.0))))
    p_n0 = Vector((0.0, -0.33, 0.0))
    p_n1 = p_n0 + noz_dir * 0.14
    add_tube(bm_rt, uv_rt, p_n0, p_n0 + noz_dir * 0.04, 0.056, 0.036, seg=18, mat_idx=1)
    add_tube(bm_rt, uv_rt, p_n0 + noz_dir * 0.04, p_n1, 0.036, 0.054, seg=18, mat_idx=3)
    make_obj("Booster_RATO_Mesh", bm_rt, mats, parent=rato_piv)

    # Exhaust Empties (Exhaust_Booster oriented along nozzle exit for Nulka-style blue rocket flame!)
    make_empty("Exhaust_Booster", parent=rato_piv, loc=tuple(p_n1), rot=(math.radians(-20.0), 0.0, 0.0))
    make_empty("Exhaust_Engine", parent=root, loc=(0.0, -1.78, -0.10))

    # ==========================================================================
    # 6. LOW-POLY FAR LOD (Shahed_Far ~120 tris)
    # ==========================================================================
    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    v_n = bm_f.verts.new((0.0, 1.75, 0.0))
    v_l = bm_f.verts.new((-1.25, -1.55, 0.0))
    v_r = bm_f.verts.new(( 1.25, -1.55, 0.0))
    v_t = bm_f.verts.new((0.0, -0.40, 0.16))
    v_b = bm_f.verts.new((0.0, -0.40, -0.14))
    for tri in ((v_n, v_r, v_t), (v_n, v_t, v_l), (v_t, v_r, v_l),
                (v_n, v_b, v_r), (v_n, v_l, v_b), (v_b, v_l, v_r)):
        f = bm_f.faces.new(tri)
        f.material_index = 0
        for loop in f.loops:
            loop[uv_f].uv = planar_uv(loop.vert.co)
    for s in (-1, 1):
        append_box(bm_f, uv_f, (s * 1.25, -1.32, 0.06), (0.03, 0.50, 0.54), mat_idx=0)
    make_obj("Shahed_Far", bm_f, mats, parent=root)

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
    bg.inputs["Color"].default_value = (0.44, 0.52, 0.62, 1.0)
    bg.inputs["Strength"].default_value = 0.90

    def add_area(name, loc, target, energy, sx, sy, color=(1, 1, 1)):
        ld = bpy.data.lights.new(name, type="AREA")
        ld.energy, ld.shape, ld.size, ld.size_y, ld.color = energy, "RECTANGLE", sx, sy, color
        lo = bpy.data.objects.new(name, ld)
        lo.location = loc
        lo.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        sc.collection.objects.link(lo)

    add_area("KeyLight",  (4.5, 4.0, 5.5), (0.0, 0.0, 0.0), 1600, 3.0, 2.5, (1.0, 0.98, 0.94))
    add_area("FillLight", (-4.5, 2.5, 2.0), (0.0, 0.0, 0.0), 650, 3.5, 2.5, (0.82, 0.90, 1.0))
    add_area("RimLight",  (-2.5, -5.0, 3.5), (0.0, 0.0, 0.0), 900, 3.0, 2.0, (0.95, 0.98, 1.0))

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
    root = build_shahed136()
    export_gltf(root, os.path.join(OUT_DIR, "shahed136.gltf"))

    for o in root.children_recursive:
        if o.name.endswith("_Far"):
            o.hide_render = True

    sc, cam = setup_studio_eevee()

    def render(fn):
        sc.render.filepath = os.path.join(PREVIEW_DIR, fn)
        bpy.ops.render.render(write_still=True)

    # 1. Port-Front 3/4 View
    aim_cam(cam, (-3.4, 3.6, 1.8), (0.0, 0.0, -0.05), lens=50.0)
    render("shahed_1_front_34.png")

    # 2. Starboard-Aft 3/4 Engine & Propeller Close-Up
    aim_cam(cam, (2.8, -3.4, 1.4), (0.0, -0.45, -0.04), lens=52.0)
    render("shahed_2_aft_34.png")

    # 3. Starboard Side Profile (100% uncropped: airfoil, wingtip endplate & detachable RATO booster)
    aim_cam(cam, (6.4, 0.0, 0.0), (0.0, 0.0, -0.04), lens=50.0)
    render("shahed_3_side_profile.png")

    # 4. Top-Down Planform View (100% uncropped)
    cam.data.lens = 48.0
    cam.location = (0.0, 0.0, 6.4)
    cam.rotation_euler = (0.0, 0.0, math.radians(-90.0))
    render("shahed_4_top_planform.png")

    print("ALL 4 SHAHED-136 STUDIO PREVIEWS RENDERED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
