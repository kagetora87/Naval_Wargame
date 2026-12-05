r"""Shenyang J-11B / J-11BG "Flanker-B+" Air-Superiority Fighter — 1:1 Procedural Blender 5.2 Generator (AAA Pass 3).

Built for Naval Wargame.
Outputs:
  - assets/aircraft/j11/j11.gltf  (LOD0 + J11_Far, 10 modular AA/fuel-tank pylons, retractable Gear_Nose/Main_L/Main_R with rounded tires & recessed Soviet-green hubs, long teardrop canopy + K-36 cockpit, raked hollow intakes, 16-petal feathered nozzles + satin heat-blued titanium shrouds + Exhaust_Engine_L/R)
  - 5 studio verification renders in artifact folder (j11_1..5.png)

Coordinate convention (export_yup=True, matching jh7.gltf & h6.gltf):
  Blender: +Y nose forward, +X starboard, +Z up -> Godot: -Z nose forward, +X starboard, +Y up.
Exact 1:1 OSINT dimensions:
  Length: 21.94 m (Y = -10.97 .. +10.97 m) | Wingspan: 14.70 m (X = -7.35 .. +7.35 m) | Height: 5.92 m

Usage:
  D:\Blender\blender.exe -b --python "D:\Naval Wargame\tools\blender\j11\build_j11.py"
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT_DIR = os.path.join(ROOT, "assets", "aircraft", "j11")
TEX_DIR = os.path.join(OUT_DIR, "textures")
PREVIEW_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"
os.makedirs(TEX_DIR, exist_ok=True)
os.makedirs(PREVIEW_DIR, exist_ok=True)


# ==============================================================================
# PURE-NUMPY 2048x2048 J-11B MATTE TACTICAL BLUE-GREY PBR + TRUE 5-POINT PLAAF DECALS
# ==============================================================================
FONT_NUM = {
    "0": [((1,0),(3,0)),((3,0),(4,1)),((4,1),(4,5)),((4,5),(3,6)),((3,6),(1,6)),((1,6),(0,5)),((0,5),(0,1)),((0,1),(1,0))],
    "1": [((1,1.2),(2.2,0)),((2.2,0),(2.2,6)),((0.8,6),(3.4,6))],
    "2": [((0.4,1),(1.2,0)),((1.2,0),(3,0)),((3,0),(4,1)),((4,1),(4,2.2)),((4,2.2),(0,6)),((0,6),(4,6))],
    "6": [((3.6,0.8),(2.8,0)),((2.8,0),(1.2,0)),((1.2,0),(0,1.2)),((0,1.2),(0,4.8)),((0,4.8),(1.2,6)),((1.2,6),(2.8,6)),((2.8,6),(4,4.8)),((4,4.8),(4,3.6)),((4,3.6),(2.8,2.6)),((2.8,2.6),(0,2.6))],
    "8": [((1,0),(3,0)),((3,0),(4,1)),((4,1),(4,2)),((4,2),(3,3)),((1,3),(3,3)),((3,3),(4,4)),((4,4),(4,5)),((4,5),(3,6)),((3,6),(1,6)),((1,6),(0,5)),((0,5),(0,4)),((0,4),(1,3)),((1,3),(0,2)),((0,2),(0,1)),((0,1),(1,0))],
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


def normal_from_height(hgt, strength=2.0):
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


def star5_mask(xx, yy, cx, cy, r_outer, r_inner_ratio=0.382):
    """Exact 10-vertex 5-pointed star polygon mask (pointed upright, zero pentagon distortion!)."""
    pts = []
    for k in range(10):
        ang = -math.pi * 0.5 + k * (math.pi / 5.0)
        r = r_outer if (k % 2 == 0) else (r_outer * r_inner_ratio)
        pts.append((cx + r * math.cos(ang), cy + r * math.sin(ang)))
    inside = np.zeros(xx.shape, dtype=bool)
    n = len(pts)
    for i in range(n):
        x1, y1 = pts[i]
        x2, y2 = pts[(i + 1) % n]
        cond = ((y1 > yy) != (y2 > yy)) & (xx < (x2 - x1) * (yy - y1) / ((y2 - y1) + 1e-9) + x1)
        inside ^= cond
    return inside


def draw_plaaf_roundel(dc, xx, yy, cx, cy, scale=1.0):
    """Draw authentic PLAAF/PLANAF gold-bordered 5-pointed red star + flanking red bars + gold '八一' strokes."""
    bw = 175.0 * scale
    bh = 22.0 * scale
    gap = 46.0 * scale
    bdr = 5.0 * scale
    r_star = 62.0 * scale

    bar_outer = (np.abs(yy - cy) <= bh + bdr) & (np.abs(xx - cx) <= bw + bdr) & (np.abs(xx - cx) >= gap - bdr)
    bar_inner = (np.abs(yy - cy) <= bh) & (np.abs(xx - cx) <= bw) & (np.abs(xx - cx) >= gap)
    dc[bar_outer, :3] = (0.90, 0.74, 0.16)
    dc[bar_outer, 3] = 1.0
    dc[bar_inner, :3] = (0.80, 0.11, 0.09)
    dc[bar_inner, 3] = 1.0

    st_gold = star5_mask(xx, yy, cx, cy, r_star + bdr * 1.4, 0.382)
    st_red = star5_mask(xx, yy, cx, cy, r_star, 0.382)
    dc[st_gold, :3] = (0.90, 0.74, 0.16)
    dc[st_gold, 3] = 1.0
    dc[st_red, :3] = (0.82, 0.11, 0.09)
    dc[st_red, 3] = 1.0

    # Gold "八一" emblem inside the 5-pointed star
    def stroke(ax, ay, bx, by, w_px):
        ddx, ddy = bx - ax, by - ay
        t = np.clip(((xx - ax) * ddx + (yy - ay) * ddy) / max(1e-5, ddx * ddx + ddy * ddy), 0.0, 1.0)
        dist = np.sqrt((xx - (ax + t * ddx)) ** 2 + (yy - (ay + t * ddy)) ** 2)
        m = dist <= w_px
        dc[m, :3] = (0.94, 0.78, 0.18)
        dc[m, 3] = 1.0

    s = scale
    stroke(cx - 8 * s, cy - 10 * s, cx - 18 * s, cy + 12 * s, 3.0 * s)  # 八 left
    stroke(cx - 2 * s, cy - 10 * s, cx + 6 * s,  cy + 12 * s, 3.0 * s)  # 八 right
    stroke(cx + 10 * s, cy + 2 * s, cx + 26 * s, cy + 2 * s,  3.2 * s)  # 一


def generate_textures():
    """Generate matte/satin 2048x2048 J-11B Tactical Blue-Grey PBR, Satin Heat-Blued Titanium PBR, & PLAAF Decals."""
    H, W = 1024, 2048
    n_mac = smooth_noise(H, W, 128, 128, 1001)
    n_med = smooth_noise(H, W, 32, 32, 1002)
    n_fin = smooth_noise(H, W, 8, 8, 1003)

    # 1. Matte/Satin PLAAF/PLANAF J-11B Tactical Blue-Grey (subtle realistic weathering, zero blotchy clouds!)
    alb = np.ones((H, W, 3), dtype=np.float32)
    alb[:, :, 0] = 0.28 + (n_mac - 0.5) * 0.024 + (n_med - 0.5) * 0.012
    alb[:, :, 1] = 0.33 + (n_mac - 0.5) * 0.025 + (n_med - 0.5) * 0.012
    alb[:, :, 2] = 0.38 + (n_mac - 0.5) * 0.026 + (n_med - 0.5) * 0.014

    hgt = (n_fin - 0.5) * 0.018 + (n_med - 0.5) * 0.010
    ao = np.ones((H, W), dtype=np.float32)
    rough = np.clip(0.68 + (n_mac - 0.5) * 0.14 + (n_med - 0.5) * 0.06, 0.54, 0.84)

    # Fine aerospace skin panel seams + staggered inspection hatches (no graph-paper grid!)
    for p in (118, 265, 420, 595, 745, 895):
        hgt[p:p + 2, :] -= 0.14
        ao[p - 1:p + 2, :] *= 0.93
        alb[p:p + 1, :] *= 0.92
        rough[p - 2:p + 3, :] = np.minimum(0.88, rough[p - 2:p + 3, :] + 0.08)
    for p in (185, 410, 660, 910, 1180, 1425, 1680, 1910):
        hgt[:, p:p + 2] -= 0.14
        ao[:, p - 1:p + 2] *= 0.93
        alb[:, p:p + 1] *= 0.92
    # Subtle darker maintenance access panels
    for (y0, y1, x0, x1) in [(290, 355, 710, 820), (630, 700, 1020, 1120), (450, 520, 1480, 1590)]:
        alb[y0:y1, x0:x1] *= 0.94
        rough[y0:y1, x0:x1] = np.clip(rough[y0:y1, x0:x1] - 0.06, 0.48, 0.85)
        hgt[y0:y0 + 2, x0:x1] -= 0.16
        hgt[y1 - 2:y1, x0:x1] -= 0.16
        hgt[y0:y1, x0:x0 + 2] -= 0.16
        hgt[y0:y1, x1 - 2:x1] -= 0.16

    metal = np.full((H, W), 0.10, dtype=np.float32)

    p_alb = os.path.join(TEX_DIR, "j11_airframe_albedo.png")
    p_nrm = os.path.join(TEX_DIR, "j11_airframe_normal.png")
    p_orm = os.path.join(TEX_DIR, "j11_airframe_orm.png")
    save_png(alb, p_alb, True)
    save_png(normal_from_height(hgt, 1.8), p_nrm, False)
    save_png(np.dstack([ao, rough, metal]), p_orm, False)

    # 2. Satin Brushed Heat-Blued / Straw-Tinted Bare Titanium Nacelle Shroud PBR (NOT mirror-chrome!)
    T = 512
    nt1 = smooth_noise(T, T, 24, 8, 1010)
    nt2 = smooth_noise(T, T, 6, 4, 1011)
    yy_t = np.linspace(0, 1, T, dtype=np.float32)[:, None]  # along nacelle axis (V coordinate)
    t_alb = np.zeros((T, T, 3), dtype=np.float32)
    # Realistic AL-31F/WS-10 titanium heat bands: raw grey -> straw bronze -> steel blue -> dark gunmetal!
    t_alb[:, :, 0] = np.clip(0.30 + 0.12 * np.sin(yy_t * math.pi * 2.4) + (nt1 - 0.5) * 0.05, 0.14, 0.48)
    t_alb[:, :, 1] = np.clip(0.28 + 0.08 * np.sin(yy_t * math.pi * 2.4 + 0.7) + (nt1 - 0.5) * 0.05, 0.14, 0.44)
    t_alb[:, :, 2] = np.clip(0.31 + 0.10 * np.cos(yy_t * math.pi * 2.1) + (nt1 - 0.5) * 0.05, 0.16, 0.48)
    t_hgt = (nt2 - 0.5) * 0.035
    # Titanium heat-shield sheet panel seams & circumferential rings
    for p in range(64, T, 64):
        t_hgt[p - 1:p + 2, :] -= 0.30
        t_alb[p - 1:p + 1, :] *= 0.76
    for p in range(48, T, 96):
        t_hgt[:, p - 1:p + 1] -= 0.24
        t_alb[:, p - 1:p + 1] *= 0.82
    t_rgh = np.clip(0.46 + (nt1 - 0.5) * 0.14, 0.34, 0.64)  # satin brushed metal, zero chrome mirror!
    t_met = np.full((T, T), 0.78, dtype=np.float32)
    p_t_alb = os.path.join(TEX_DIR, "j11_titanium_albedo.png")
    p_t_nrm = os.path.join(TEX_DIR, "j11_titanium_normal.png")
    p_t_orm = os.path.join(TEX_DIR, "j11_titanium_orm.png")
    save_png(t_alb, p_t_alb, True)
    save_png(normal_from_height(t_hgt, 2.2), p_t_nrm, False)
    save_png(np.dstack([np.ones((T, T), np.float32) * 0.90, t_rgh, t_met]), p_t_orm, False)

    # 3. PLAAF/PLANAF 5-Pointed Red Star-and-Bars + Golden "61028" Tail Decal (512x512 RGBA)
    SH, SW = 512, 512
    dc = np.zeros((SH, SW, 4), dtype=np.float32)
    yy, xx = np.mgrid[0:SH, 0:SW]
    draw_plaaf_roundel(dc, xx, yy, 256.0, 165.0, scale=0.92)

    bort = "61028"
    sc = 11.0
    adv = 5.6 * sc
    x0_b = SW * 0.5 - len(bort) * adv * 0.5 + 0.6 * sc
    y0_b = 320 - 3.0 * sc
    for ci, ch in enumerate(bort):
        ox = x0_b + ci * adv
        for p0, p1 in FONT_NUM.get(ch, []):
            ax, ay = ox + p0[0] * sc, y0_b + p0[1] * sc
            bx, by = ox + p1[0] * sc, y0_b + p1[1] * sc
            ddx, ddy = bx - ax, by - ay
            t = np.clip(((xx - ax) * ddx + (yy - ay) * ddy) / max(1e-5, ddx * ddx + ddy * ddy), 0.0, 1.0)
            dist = np.sqrt((xx - (ax + t * ddx)) ** 2 + (yy - (ay + t * ddy)) ** 2)
            cov = np.clip(sc * 0.70 - dist, 0.0, 1.0)
            dc[:, :, 0] = np.maximum(dc[:, :, 0], cov * 0.90)
            dc[:, :, 1] = np.maximum(dc[:, :, 1], cov * 0.72)
            dc[:, :, 2] = np.maximum(dc[:, :, 2], cov * 0.16)
            dc[:, :, 3] = np.maximum(dc[:, :, 3], np.clip(cov * 2.0, 0.0, 1.0))

    p_dc = os.path.join(TEX_DIR, "j11_tail_decal.png")
    save_png(dc, p_dc, True)

    # 4. Wing Upper-Surface PLAAF 5-Pointed Red Star-and-Bars Decal (512x512 RGBA, spanwise!)
    wdc = np.zeros((SH, SW, 4), dtype=np.float32)
    draw_plaaf_roundel(wdc, xx, yy, 256.0, 256.0, scale=1.22)
    p_wdc = os.path.join(TEX_DIR, "j11_wing_decal.png")
    save_png(wdc, p_wdc, True)

    return {
        "airframe": (p_alb, p_nrm, p_orm),
        "titanium": (p_t_alb, p_t_nrm, p_t_orm),
        "decal": p_dc,
        "wing_decal": p_wdc,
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
    bsdf.inputs["Roughness"].default_value = 0.62
    return m


def make_solid_mat(name, rgba, metallic=0.10, roughness=0.55, alpha=1.0, spec=0.45):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (rgba[0], rgba[1], rgba[2], 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Specular IOR Level"].default_value = spec
    bsdf.inputs["Alpha"].default_value = alpha
    return m


def air_uv(co):
    return ((co.y + 11.2) / 22.4, (co.x + 7.5) / 15.0)


def append_box(bm, uv, center, size, rot_euler=(0, 0, 0), bevel=0.0, mat_idx=0, smooth=False):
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
        nf.smooth = smooth
        nf.material_index = mat_idx
        for loop in nf.loops:
            loop[uv].uv = air_uv(loop.vert.co)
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


def add_swept_surface(bm, uv, sections, mat_idx=0, is_right=True, smooth=True):
    """Build crisp airfoil wing/stabilizer from list of (x, y_le, y_te, z, half_thick)."""
    rings = []
    for x, yle, yte, z, ht in sections:
        ch = yle - yte
        pts = [
            (x, yle, z),
            (x, yle - ch * 0.24, z + ht),
            (x, yle - ch * 0.62, z + ht * 0.72),
            (x, yte, z + 0.006),
            (x, yte, z - 0.006),
            (x, yle - ch * 0.62, z - ht * 0.62),
            (x, yle - ch * 0.24, z - ht * 0.85),
        ]
        rings.append([bm.verts.new(p) for p in pts])
    for ri in range(len(rings) - 1):
        r0, r1 = rings[ri], rings[ri + 1]
        for k in range(len(r0)):
            kn = (k + 1) % len(r0)
            f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]) if is_right else (r0[kn], r0[k], r1[k], r1[kn]))
            f.smooth = smooth
            f.material_index = mat_idx
            for loop in f.loops:
                loop[uv].uv = air_uv(loop.vert.co)
    bm.faces.new(rings[-1] if is_right else list(reversed(rings[-1]))).material_index = mat_idx
    bm.faces.new(list(reversed(rings[0])) if is_right else rings[0]).material_index = mat_idx


def add_vertical_fin(bm, uv, x_base, cant_x, poly_yz, half_thick, mat_idx=0):
    """Crisp flat-sided beveled trapezoidal vertical tail fin (both-sided thickness!)."""
    tmp = bmesh.new()
    z_min = min(z for _, z in poly_yz)
    z_max = max(z for _, z in poly_yz)
    v_l, v_r = [], []
    for y, z in poly_yz:
        t = (z - z_min) / max(0.01, z_max - z_min)
        xc = x_base + cant_x * t
        ht = half_thick * (1.0 - 0.42 * t)
        v_l.append(tmp.verts.new((xc - ht, y, z)))
        v_r.append(tmp.verts.new((xc + ht, y, z)))
    tmp.faces.new(list(reversed(v_l)))
    tmp.faces.new(v_r)
    for k in range(len(poly_yz)):
        kn = (k + 1) % len(poly_yz)
        tmp.faces.new((v_l[k], v_l[kn], v_r[kn], v_r[k]))
    bmesh.ops.recalc_face_normals(tmp, faces=list(tmp.faces))
    bmesh.ops.bevel(tmp, geom=list(tmp.edges), offset=0.010, segments=1, affect="EDGES", clamp_overlap=True)
    tmp.verts.ensure_lookup_table()
    vmap = {v.index: bm.verts.new(v.co) for v in tmp.verts}
    for f in tmp.faces:
        nf = bm.faces.new([vmap[v.index] for v in f.verts])
        nf.smooth = False
        nf.material_index = mat_idx
        for loop in nf.loops:
            loop[uv].uv = air_uv(loop.vert.co)
    tmp.free()


def build_rounded_wheel(bm, uv, center, r_tire, w_tire, mat_tire, mat_hub, mat_dark):
    """AAA lathed aircraft wheel: rounded rubber tire sidewalls + recessed metallic rim + dark Soviet/PLAN green hub + brake axle!"""
    cx, cy, cz = center
    seg = 24
    r_rim = r_tire * 0.56
    r_hub = r_tire * 0.46
    hw = w_tire * 0.5
    # Lathed profile in (x_offset, radius): outer tire crown -> rounded sidewalls -> recessed rim lip -> deep hub dish!
    prof = [
        (-hw * 0.55, r_tire * 0.99, mat_tire),
        (-hw * 0.88, r_tire * 0.94, mat_tire),
        (-hw * 1.00, r_tire * 0.78, mat_tire),
        (-hw * 0.96, r_rim,         mat_tire),
        (-hw * 0.72, r_rim,         mat_dark),
        (-hw * 0.68, r_hub,         mat_hub),
        ( hw * 0.68, r_hub,         mat_hub),
        ( hw * 0.72, r_rim,         mat_dark),
        ( hw * 0.96, r_rim,         mat_tire),
        ( hw * 1.00, r_tire * 0.78, mat_tire),
        ( hw * 0.88, r_tire * 0.94, mat_tire),
        ( hw * 0.55, r_tire * 0.99, mat_tire),
    ]
    rings = []
    for xo, rad, mi in prof:
        ring = [bm.verts.new((cx + xo, cy + rad * math.cos(2 * math.pi * i / seg), cz + rad * math.sin(2 * math.pi * i / seg))) for i in range(seg)]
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
    # Close tire crown & recessed hub caps + center axle nut
    r_last, _ = rings[-1]
    r_first, _ = rings[0]
    for i in range(seg):
        j = (i + 1) % seg
        f = bm.faces.new((r_last[i], r_last[j], r_first[j], r_first[i]))
        f.smooth = True
        f.material_index = mat_tire
    # Recessed green hub discs on both faces + dark center axle boss
    add_tube(bm, uv, (cx - hw * 0.74, cy, cz), (cx + hw * 0.74, cy, cz), r_hub, r_hub, seg=20, mat_idx=mat_hub)
    add_tube(bm, uv, (cx - hw * 0.84, cy, cz), (cx + hw * 0.84, cy, cz), r_hub * 0.34, r_hub * 0.34, seg=12, mat_idx=mat_dark)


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
# MAIN SHENYANG J-11B FLANKER-B+ BUILDER (AAA PASS 3)
# ==============================================================================
def build_j11():
    tex = generate_textures()

    m_air = make_pbr_mat("J11_Airframe", *tex["airframe"])
    m_ti = make_pbr_mat("J11_BurntTitanium", *tex["titanium"])
    # True matte charcoal-black dielectric radome (ref3 & ref4!)
    m_radome = make_solid_mat("J11_BlackRadome", (0.018, 0.020, 0.024), metallic=0.02, roughness=0.78, spec=0.14)
    m_dark = make_solid_mat("J11_DarkMetal", (0.07, 0.08, 0.10), metallic=0.68, roughness=0.46)
    m_glass = make_solid_mat("J11_CanopyGlass", (0.028, 0.046, 0.062), metallic=0.06, roughness=0.11, alpha=0.52, spec=0.52)
    m_strut = make_solid_mat("J11_GearStrutGrey", (0.56, 0.59, 0.62), metallic=0.52, roughness=0.38)
    m_tire = make_solid_mat("J11_TireBlack", (0.04, 0.04, 0.045), metallic=0.01, roughness=0.90, spec=0.18)
    # Realistic weathered dark Soviet/PLAAF wheel-hub green (ref4!)
    m_hub = make_solid_mat("J11_PLANHubGreen", (0.065, 0.21, 0.095), metallic=0.25, roughness=0.58)
    m_cavity = make_solid_mat("J11_DeepCavityBlack", (0.008, 0.009, 0.011), metallic=0.05, roughness=0.96, spec=0.04)
    m_chrome = make_solid_mat("J11_OleoChrome", (0.82, 0.84, 0.86), metallic=0.94, roughness=0.12)
    m_decal = make_decal_mat("J11_TailDecal", tex["decal"])
    m_wdecal = make_decal_mat("J11_WingDecal", tex["wing_decal"])

    # Material slots: 0=m_air, 1=m_ti, 2=m_radome, 3=m_dark, 4=m_glass, 5=m_strut, 6=m_tire, 7=m_hub, 8=m_cavity, 9=m_chrome
    mats = [m_air, m_ti, m_radome, m_dark, m_glass, m_strut, m_tire, m_hub, m_cavity, m_chrome]

    root = make_empty("J11", size=0.8)
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # ==========================================================================
    # 1. ICONIC SLIM DROOPED SWAN-NECK FORWARD FUSELAGE + NARROW DORSAL SPINE + FLAT-SIDED TAIL STING!
    # ==========================================================================
    # Authentic Flanker S-curved drooped nose -> raised cockpit -> SLIM narrow dorsal spine (so twin nacelles & dorsal valley stand out cleanly in planform!)
    fuse_st = [
        ( 10.18, 0.02, -0.52, -0.55, 2),   # Drooped Flanker radome tip!
        (  9.85, 0.20, -0.32, -0.66, 2),
        (  9.25, 0.40, -0.10, -0.76, 2),
        (  8.45, 0.56,  0.08, -0.82, 2),
        (  7.60, 0.65,  0.22, -0.82, 2),   # Matte black dielectric radome end (ref2 & ref3!)
        (  6.70, 0.72,  0.42, -0.76, 0),   # Swan-neck upward curve into windscreen sill!
        (  5.40, 0.82,  0.58, -0.66, 0),   # Cockpit shoulders (slender!)
        (  3.80, 0.94,  0.86, -0.52, 0),   # Sleek Flanker dorsal hump behind canopy!
        (  1.80, 1.02,  0.90, -0.40, 0),   # Narrow central dorsal spine!
        ( -1.00, 0.96,  0.82, -0.34, 0),   # Dorsal trough separates spine from twin nacelles!
        ( -4.20, 0.78,  0.66, -0.28, 0),
        ( -6.20, 0.52,  0.48, -0.18, 0),   # Transition to slender central tail sting!
    ]
    N_F = 24
    f_rings = []
    for y, rx, zt, zb, mi in fuse_st:
        zc = 0.5 * (zt + zb)
        rz = 0.5 * (zt - zb)
        ring = []
        for i in range(N_F):
            a = 2.0 * math.pi * i / N_F
            ring.append(bm.verts.new((math.cos(a) * rx, y, zc + math.sin(a) * rz)))
        f_rings.append((ring, mi))
    for ri in range(len(f_rings) - 1):
        r0, mi0 = f_rings[ri]
        r1, mi1 = f_rings[ri + 1]
        for i in range(N_F):
            j = (i + 1) % N_F
            f = bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
            f.smooth = True
            f.material_index = mi0
            for loop in f.loops:
                loop[uv].uv = air_uv(loop.vert.co)
    bm.faces.new(f_rings[0][0]).material_index = 2
    bm.faces.new(list(reversed(f_rings[-1][0]))).material_index = 0

    # Slender Flat-Sided Flanker Central Tail Sting (Y = -6.00 .. -10.95 m) + Dorsal Chaff/Flare Boxes + Stepped ECM Cap (ref1 & ref2!)
    sting_st = [
        (-6.00, 0.44,  0.44, -0.14),
        (-7.80, 0.34,  0.38, -0.06),
        (-9.60, 0.24,  0.30,  0.02),
        (-10.55, 0.16, 0.25,  0.08),
        (-10.95, 0.08, 0.20,  0.12),
    ]
    s_rings = []
    for y, hw, zt, zb in sting_st:
        ch = hw * 0.28
        pts = [
            (-hw + ch, y, zt), ( hw - ch, y, zt),
            ( hw, y, zt - ch), ( hw, y, zb + ch),
            ( hw - ch, y, zb), (-hw + ch, y, zb),
            (-hw, y, zb + ch), (-hw, y, zt - ch),
        ]
        s_rings.append([bm.verts.new(p) for p in pts])
    for ri in range(len(s_rings) - 1):
        r0, r1 = s_rings[ri], s_rings[ri + 1]
        for k in range(8):
            kn = (k + 1) % 8
            f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
            f.smooth = False
            f.material_index = 2 if ri == len(s_rings) - 2 else 0  # stepped dark ECM tip cap!
            for loop in f.loops:
                loop[uv].uv = air_uv(loop.vert.co)
    bm.faces.new(list(reversed(s_rings[-1]))).material_index = 2
    # Dorsal chaff/flare dispenser boxes on tail sting
    append_box(bm, uv, (0.0, -7.25, 0.41), (0.34, 1.35, 0.09), bevel=0.015, mat_idx=3)

    # Flat Blended Lifting-Body Center Deck bridging between the slim spine and wide-spaced twin engine nacelles!
    append_box(bm, uv, (0.0, -1.60, 0.16), (2.45, 7.60, 0.34), bevel=0.08, mat_idx=0, smooth=True)

    # Needle Nose Pitot Probe (Y = +10.15 .. +10.97 m) & Faired Starboard-Offset OLS-27 IRST Teardrop Housing (ref3!)
    add_tube(bm, uv, (0.0, 10.14, -0.53), (0.0, 10.97, -0.53), 0.022, 0.005, seg=10, mat_idx=3)
    # Faired teardrop IRST housing seated flush into forward nose just starboard of windscreen!
    add_tube(bm, uv, (0.16, 6.68, 0.35), (0.16, 7.10, 0.33), 0.105, 0.085, seg=14, mat_idx=0)
    add_sphere(bm, uv, (0.16, 7.10, 0.33), 0.085, 0.095, 0.085, seg=12, rings=8, mat_idx=8)  # dark optical lens!

    # ==========================================================================
    # 2. LONG, LOW-SLUNG TEARDROP FLANKER BUBBLE CANOPY + SCULPTED K-36 COCKPIT (ref2, ref3, ref4!)
    # ==========================================================================
    # Cleanly recessed dark cockpit tub + matte glareshield + dark K-36 seat + dark-visor pilot helmet (ZERO white box/polygon artifacts!)
    append_box(bm, uv, (0.0, 5.15, 0.50), (0.64, 2.20, 0.24), mat_idx=8)
    append_box(bm, uv, (0.0, 6.22, 0.64), (0.48, 0.52, 0.14), (math.radians(-10), 0, 0), bevel=0.02, mat_idx=8)  # matte glareshield
    append_box(bm, uv, (0.0, 4.95, 0.86), (0.38, 0.24, 0.58), (math.radians(-16), 0, 0), bevel=0.03, mat_idx=3)  # K-36 seatback
    append_box(bm, uv, (0.0, 4.90, 1.12), (0.28, 0.18, 0.16), (math.radians(-16), 0, 0), bevel=0.02, mat_idx=8)  # K-36 headrest
    # Pilot shoulders & dark-olive/grey helmet with dark visor (NOT raw white sphere!)
    append_box(bm, uv, (0.0, 5.10, 0.78), (0.40, 0.24, 0.24), bevel=0.06, mat_idx=3)
    add_sphere(bm, uv, (0.0, 5.14, 0.98), 0.12, 0.14, 0.13, seg=12, rings=8, mat_idx=5)
    add_sphere(bm, uv, (0.0, 5.21, 0.98), 0.10, 0.08, 0.07, seg=10, rings=6, mat_idx=8)  # dark tinted visor!

    # Long, Sleek, Low-Slung Flanker Teardrop Canopy seated 100% FLUSH into fuselage shoulders (zero daylight gap!)
    can_st = [
        (6.95, 0.16, 0.28, 0.42),
        (6.45, 0.42, 0.36, 0.92),
        (5.75, 0.50, 0.42, 1.26),   # Low-slung sleek Flanker crown!
        (4.95, 0.49, 0.48, 1.29),
        (4.10, 0.42, 0.58, 1.14),
        (3.15, 0.22, 0.72, 0.88),   # Seamless teardrop blend into dorsal spine!
    ]
    c_rings = []
    for y, rx, zb, zt in can_st:
        ring = []
        for i in range(13):
            a = math.pi * i / 12.0
            ring.append(bm.verts.new((math.cos(a) * rx, y, zb + math.sin(a) * (zt - zb))))
        c_rings.append(ring)
    for ri in range(len(c_rings) - 1):
        r0, r1 = c_rings[ri], c_rings[ri + 1]
        # Aft turtledeck fairing (last segment) is SOLID painted fuselage grey (ref1 & ref2!), glass forward!
        seg_mat = 0 if (ri == len(c_rings) - 2) else 4
        for i in range(12):
            f = bm.faces.new((r0[i], r0[i + 1], r1[i + 1], r1[i]))
            f.smooth = True
            f.material_index = seg_mat
            if seg_mat == 0:
                for loop in f.loops:
                    loop[uv].uv = air_uv(loop.vert.co)
    # Crisp, solid dark-grey structural canopy framing: windscreen base arch, bow arch, rear arch & sill rails!
    for ring_idx in (1, 2, 4):
        for i in range(12):
            add_tube(bm, uv, c_rings[ring_idx][i].co, c_rings[ring_idx][i + 1].co, 0.028, 0.028, seg=8, mat_idx=3)
    for ri in range(len(c_rings) - 1):
        add_tube(bm, uv, c_rings[ri][0].co, c_rings[ri + 1][0].co, 0.032, 0.032, seg=8, mat_idx=3)
        add_tube(bm, uv, c_rings[ri][12].co, c_rings[ri + 1][12].co, 0.032, 0.032, seg=8, mat_idx=3)

    # Iconic Flanker Dorsal Airbrake Outline Panel & Starboard LERX GSh-30-1 30mm Gun-Port Blast Panel!
    append_box(bm, uv, (0.0, 1.35, 0.90), (0.88, 2.35, 0.025), bevel=0.008, mat_idx=0)
    append_box(bm, uv, (0.0, 1.35, 0.895), (0.93, 2.40, 0.015), mat_idx=3)  # crisp airbrake seam outline
    append_box(bm, uv, (1.12, 2.75, 0.25), (0.28, 1.15, 0.04), (0, math.radians(10), 0), bevel=0.008, mat_idx=1)  # titanium gun blast shield!
    add_tube(bm, uv, (1.18, 3.20, 0.25), (1.18, 3.48, 0.25), 0.040, 0.035, seg=10, mat_idx=8)  # 30mm cannon muzzle!

    # ==========================================================================
    # 3. WIDELY SPACED TWIN ENGINE NACELLES, DEEP RAKED HOLLOW INTAKES & 16-PETAL FEATHERED NOZZLES!
    # ==========================================================================
    def add_sculpted_intake(side_sign):
        nx = side_sign * 1.28
        # Raked ~34-deg Flanker under-fuselage intake with visible boundary-layer splitter gap below LERX!
        st = [
            (3.15, 2.45, 0.45, 0.41, -0.20, -1.04),
            (1.90, 1.55, 0.49, 0.45, -0.16, -1.05),
            (0.35, 0.20, 0.56, 0.50, -0.10, -1.00),
            (-1.25, -1.25, 0.64, 0.58, 0.04, -0.92),
        ]
        def make_ring(yt, yb, hwt, hwb, zt, zb, inset=0.0):
            ht = max(0.05, hwt - inset)
            hb = max(0.05, hwb - inset)
            zt_i = zt - inset
            zb_i = zb + inset
            ch = 0.08
            pts = [
                (nx - ht + ch, yt, zt_i),
                (nx + ht - ch, yt, zt_i),
                (nx + ht, yt - 0.08 * (yt - yb), zt_i - ch),
                (nx + hb, yb + 0.08 * (yt - yb), zb_i + ch),
                (nx + hb - ch, yb, zb_i),
                (nx - hb + ch, yb, zb_i),
                (nx - hb, yb + 0.08 * (yt - yb), zb_i + ch),
                (nx - ht, yt - 0.08 * (yt - yb), zt_i - ch),
            ]
            return [bm.verts.new(p) for p in pts]

        outer_rings = [make_ring(*s_row, inset=0.0) for s_row in st]
        for ri in range(len(outer_rings) - 1):
            r0, r1 = outer_rings[ri], outer_rings[ri + 1]
            for k in range(8):
                kn = (k + 1) % 8
                f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
                f.smooth = True
                f.material_index = 0
                for loop in f.loops:
                    loop[uv].uv = air_uv(loop.vert.co)
        bm.faces.new(list(reversed(outer_rings[-1]))).material_index = 0

        # Boundary-layer splitter gap standoffs between intake roof & LERX underside
        append_box(bm, uv, (nx, 2.35, -0.12), (0.36, 1.15, 0.14), mat_idx=8)

        # REAL 2.2 m DEEP PITCH-BLACK HOLLOW INTAKE THROAT + thin sharp raked lip!
        lip_in = make_ring(*st[0], inset=0.036)
        throat_deep = make_ring(0.75, 0.55, 0.42, 0.38, -0.22, -0.96, inset=0.036)
        for k in range(8):
            kn = (k + 1) % 8
            fl = bm.faces.new((outer_rings[0][k], lip_in[k], lip_in[kn], outer_rings[0][kn]))
            fl.smooth = False
            fl.material_index = 3
            ft = bm.faces.new((lip_in[k], throat_deep[k], throat_deep[kn], lip_in[kn]))
            ft.smooth = False
            ft.material_index = 8  # ultra-dark matte cavity black!
        bm.faces.new(throat_deep).material_index = 8

        # Bottom-hinged FOD auxiliary intake louver slats (6 crisp dark slats under each intake, ref2 & ref4!)
        for li in range(6):
            ly = 2.15 - li * 0.22
            append_box(bm, uv, (nx, ly, -1.06), (0.68, 0.09, 0.035), (math.radians(22), 0, 0), mat_idx=8)

    def add_feathered_nozzle(nx, y_start, y_end, z_c):
        """16-petal convergent-divergent feathered afterburner nozzle + 1.6m deep hollow dark flameholder duct!"""
        n_petals = 16
        r_fwd = 0.58
        r_aft = 0.44
        for pi in range(n_petals):
            ang = 2.0 * math.pi * pi / n_petals
            ang_w = (2.0 * math.pi / n_petals) * 0.46
            # Slight alternating radius overlap for authentic Russian turkey-feather petals!
            dr = 0.014 if (pi % 2 == 0) else 0.0
            ca0, sa0 = math.cos(ang - ang_w), math.sin(ang - ang_w)
            ca1, sa1 = math.cos(ang + ang_w), math.sin(ang + ang_w)
            p00 = bm.verts.new((nx + ca0 * (r_fwd + dr), y_start, z_c + sa0 * (r_fwd + dr)))
            p01 = bm.verts.new((nx + ca1 * (r_fwd + dr), y_start, z_c + sa1 * (r_fwd + dr)))
            p11 = bm.verts.new((nx + ca1 * (r_aft + dr), y_end,   z_c + sa1 * (r_aft + dr)))
            p10 = bm.verts.new((nx + ca0 * (r_aft + dr), y_end,   z_c + sa0 * (r_aft + dr)))
            fp = bm.faces.new((p00, p01, p11, p10))
            fp.smooth = False
            fp.material_index = 1 if (pi % 2 == 0) else 3
            for loop, uvp in zip(fp.loops, [(0, 0), (1, 0), (1, 1), (0, 1)]):
                loop[uv].uv = uvp
        # Deep 1.6 m hollow pitch-black afterburner interior liner (open at aft end, NO flat brown cap!)
        seg = 22
        r_aft_in = [bm.verts.new((nx + math.cos(2 * math.pi * i / seg) * 0.42, y_end + 0.02, z_c + math.sin(2 * math.pi * i / seg) * 0.42)) for i in range(seg)]
        r_deep_in = [bm.verts.new((nx + math.cos(2 * math.pi * i / seg) * 0.48, y_start + 0.85, z_c + math.sin(2 * math.pi * i / seg) * 0.48)) for i in range(seg)]
        for i in range(seg):
            j = (i + 1) % seg
            f = bm.faces.new((r_aft_in[j], r_aft_in[i], r_deep_in[i], r_deep_in[j]))
            f.smooth = True
            f.material_index = 8
        bm.faces.new(list(reversed(r_deep_in))).material_index = 8  # deep interior turbine face

    for s in (-1, 1):
        nx = s * 1.28
        add_sculpted_intake(s)
        # Widely spaced cylindrical engine nacelle (distinct dorsal valley visible between L & R nacelles!)
        add_tube(bm, uv, (nx, -1.10, -0.34), (nx, -4.45, -0.14), 0.65, 0.64, seg=24, mat_idx=0)
        # Satin heat-blued bare titanium aft shroud (ref1, ref2, ref4!)
        add_tube(bm, uv, (nx, -4.45, -0.14), (nx, -6.90, -0.08), 0.64, 0.59, seg=24, mat_idx=1)
        # 16-petal feathered afterburner nozzle + deep hollow interior!
        add_feathered_nozzle(nx, -6.88, -7.86, -0.08)
        make_empty(f"Exhaust_Engine_{'R' if s > 0 else 'L'}", parent=root, loc=(nx, -7.92, -0.08), size=0.35)

    # ==========================================================================
    # 4. 42-DEG SWEPT CROPPED-DELTA WINGS, LERX, WINGTIP RAILS, TWIN TAILS WITH ROOT BOOMS & SMOOTH STABILATORS!
    # ==========================================================================
    for s in (-1, 1):
        # Swept LERX + 42-deg Cropped-Delta Main Wing (Span = 14.70 m!)
        wing_sec = [
            (s * 0.82,  4.45, -3.95, 0.16, 0.20),   # Sleek LERX root blended cleanly into slim spine!
            (s * 1.92,  2.85, -3.95, 0.11, 0.18),   # Inner wing root
            (s * 4.45,  0.35, -4.25, 0.04, 0.13),   # Mid wing
            (s * 7.15, -2.35, -4.55, -0.02, 0.06),  # Cropped delta wingtip!
        ]
        add_swept_surface(bm, uv, wing_sec, mat_idx=0, is_right=(s > 0), smooth=True)
        # Iconic Wingtip Missile Launch Rail (L = 2.65 m, ref1 & ref2!)
        append_box(bm, uv, (s * 7.24, -3.25, -0.02), (0.14, 2.65, 0.12), bevel=0.02, mat_idx=3)

        # Sleek Smooth-Shaded All-Moving Horizontal Stabilators (zero diagonal triangulation artifacts!)
        stab_sec = [
            (s * 1.88, -5.65, -8.50, -0.06, 0.055),
            (s * 4.55, -7.45, -9.15, -0.10, 0.028),
        ]
        add_swept_surface(bm, uv, stab_sec, mat_idx=0, is_right=(s > 0), smooth=True)

        # Streamlined Tapered Tail-Boom Root Fairing (blends flush forward into wing root, tapers to pointed cone aft!)
        bx = s * 1.68
        add_tube(bm, uv, (bx, -2.90, 0.20), (bx, -4.60, 0.28), 0.04, 0.16, seg=14, mat_idx=0, cap=False)
        add_tube(bm, uv, (bx, -4.60, 0.28), (bx, -7.15, 0.30), 0.16, 0.14, seg=14, mat_idx=0, cap=False)
        add_tube(bm, uv, (bx, -7.15, 0.30), (bx, -8.35, 0.28), 0.14, 0.015, seg=14, mat_idx=0, cap=True)
        # Subtle leading-edge slat & trailing-edge flaperon hinge seam strips on upper wing (close-up breakup!)
        add_tube(bm, uv, (s * 2.25, 2.20, 0.22), (s * 6.95, -2.30, 0.045), 0.014, 0.010, seg=6, mat_idx=3)
        add_tube(bm, uv, (s * 2.20, -3.20, 0.17), (s * 6.80, -3.75, 0.035), 0.014, 0.010, seg=6, mat_idx=3)
        # Twin Tall Swept Vertical Tail Fins (Z = +0.32 .. +4.32 m)
        vfin_poly = [(-7.25, 0.32), (-3.55, 0.32), (-6.25, 4.32), (-7.45, 4.02)]
        add_vertical_fin(bm, uv, s * 1.68, s * 0.08, vfin_poly, half_thick=0.10, mat_idx=0)
        # Matte-black dielectric antenna tip cap spanning FULL fin thickness (visible cleanly on BOTH sides, ref3!)
        vtip_poly = [(-7.36, 3.74), (-5.88, 3.74), (-6.25, 4.32), (-7.45, 4.02)]
        add_vertical_fin(bm, uv, s * 1.74, s * 0.02, vtip_poly, half_thick=0.105, mat_idx=2)

        # Twin Angled Ventral Stabilizer Strakes under aft nacelles (ref2 & ref4!)
        vent_poly = [(-7.20, -0.44), (-5.10, -0.44), (-6.15, -1.24), (-7.55, -1.12)]
        add_vertical_fin(bm, uv, s * 1.80, s * 0.18, vent_poly, half_thick=0.042, mat_idx=0)

        # 3 Cleanly Spaced Underwing Pylons per wing (Out, Mid, In — generous clearance from intakes!) + Wingtip Rail
        for p_name, px, py, pz, pl in [
            (f"Pylon_Out_{'R' if s > 0 else 'L'}", s * 5.55, -2.75, -0.22, 1.80),
            (f"Pylon_Mid_{'R' if s > 0 else 'L'}", s * 4.25, -1.90, -0.22, 2.10),
            (f"Pylon_In_{'R' if s > 0 else 'L'}",  s * 2.95, -1.10, -0.24, 2.30),
        ]:
            append_box(bm, uv, (px, py, pz), (0.12, pl, 0.38), bevel=0.015, mat_idx=0)
            make_empty(p_name, parent=root, loc=(px, py, pz - 0.25), size=0.25)
        make_empty(f"Pylon_Tip_{'R' if s > 0 else 'L'}", parent=root, loc=(s * 7.36, -3.15, -0.02), size=0.25)

    # Tandem Centerline Tunnel Hardpoints between Wide-Spaced Nacelles (clean drop-tank or BVR missile clearance!)
    append_box(bm, uv, (0.0,  0.40, -0.48), (0.16, 2.30, 0.36), bevel=0.015, mat_idx=3)
    append_box(bm, uv, (0.0, -2.75, -0.42), (0.14, 2.00, 0.32), bevel=0.015, mat_idx=3)
    make_empty("Pylon_Center_Fwd", parent=root, loc=(0.0,  0.40, -0.72), size=0.28)
    make_empty("Pylon_Center_Aft", parent=root, loc=(0.0, -2.75, -0.64), size=0.28)

    # Flush dark recessed wheel-well cutouts inside airframe belly (visible from below, zero flight protrusion!)
    append_box(bm, uv, (0.0, 4.65, -0.54), (0.42, 1.35, 0.10), mat_idx=8)
    for s in (-1, 1):
        append_box(bm, uv, (s * 2.18, -1.65, -0.06), (0.64, 1.65, 0.14), mat_idx=8)

    make_obj("J11_Airframe", bm, mats, parent=root)

    # PLAAF/PLANAF 5-Pointed Red Star & Golden "61028" Decals on Outer Faces of Twin Vertical Tails!
    for s in (-1, 1):
        bm_d = bmesh.new()
        uv_d = bm_d.loops.layers.uv.new("UVMap")
        xo = s * 1.82
        if s > 0:
            pts = [(xo, -7.10, 1.45), (xo, -5.20, 1.45), (xo, -5.20, 3.15), (xo, -7.10, 3.15)]
        else:
            pts = [(xo, -5.20, 1.45), (xo, -7.10, 1.45), (xo, -7.10, 3.15), (xo, -5.20, 3.15)]
        fd = bm_d.faces.new([bm_d.verts.new(p) for p in pts])
        fd.material_index = 0
        for loop, uvp in zip(fd.loops, [(0, 0), (1, 0), (1, 1), (0, 1)]):
            loop[uv_d].uv = uvp
        make_obj(f"J11_TailDecal_{'R' if s > 0 else 'L'}", bm_d, [m_decal], parent=root)

    # PLAAF/PLANAF 5-Pointed Red Star-and-Bars Upper-Wing Decals (BARS ORIENTED SPANWISE along X, ref1 & ref3!)
    for s in (-1, 1):
        bm_w = bmesh.new()
        uv_w = bm_w.loops.layers.uv.new("UVMap")
        cx, cy, cz = s * 5.25, -2.35, 0.155
        hw, hl = 0.78, 0.78
        # U runs along +X (spanwise bars!), V runs along +Y (star points nose-forward!)
        pts = [(cx - hw, cy - hl, cz), (cx + hw, cy - hl, cz), (cx + hw, cy + hl, cz), (cx - hw, cy + hl, cz)]
        fw = bm_w.faces.new([bm_w.verts.new(p) for p in pts])
        fw.material_index = 0
        for loop, uvp in zip(fw.loops, [(0, 0), (1, 0), (1, 1), (0, 1)]):
            loop[uv_w].uv = uvp
        make_obj(f"J11_WingDecal_{'R' if s > 0 else 'L'}", bm_w, [m_wdecal], parent=root)

    # ==========================================================================
    # 5. AAA RETRACTABLE TRICYCLE LANDING GEAR (ROUNDED TIRES, RECESSED DARK GREEN HUBS, OLEO CHROME & FOD FENDER!)
    # ==========================================================================
    # Nose Gear (Gear_Nose — retracts aft by -92 deg around +X!)
    gn_piv = make_empty("Gear_Nose", parent=root, loc=(0.0, 4.95, -0.58), size=0.30)
    bm_gn = bmesh.new()
    uv_gn = bm_gn.loops.layers.uv.new("UVMap")
    # Heavy upper oleo cylinder anchored firmly inside belly (+0.16) + chrome lower piston + solid fork yoke!
    add_tube(bm_gn, uv_gn, (0.0, 0.0, 0.16), (0.0, 0.08, -1.12), 0.100, 0.092, seg=14, mat_idx=5)
    add_tube(bm_gn, uv_gn, (0.0, 0.08, -1.08), (0.0, 0.14, -1.52), 0.072, 0.068, seg=14, mat_idx=9)  # chrome oleo!
    # Solid dark-steel nose wheel fork/yoke gripping both sides of the wheel axle (zero hovering!)
    append_box(bm_gn, uv_gn, (0.0, 0.14, -1.48), (0.36, 0.14, 0.10), bevel=0.015, mat_idx=3)
    for sx in (-1, 1):
        add_tube(bm_gn, uv_gn, (sx * 0.155, 0.14, -1.48), (sx * 0.155, 0.14, -1.78), 0.036, 0.032, seg=10, mat_idx=3)
    add_tube(bm_gn, uv_gn, (-0.18, 0.14, -1.76), (0.18, 0.14, -1.76), 0.044, 0.044, seg=10, mat_idx=3)  # axle shaft!
    add_tube(bm_gn, uv_gn, (0.0, -0.62, 0.10), (0.0, 0.06, -0.98), 0.054, 0.048, seg=10, mat_idx=5)  # drag brace into belly!
    add_tube(bm_gn, uv_gn, (0.0, -0.35, 0.10), (0.0, 0.04, -0.64), 0.038, 0.038, seg=8, mat_idx=3)   # retraction actuator
    # Scissor torque links + twin taxi/landing light canisters on nose oleo
    add_tube(bm_gn, uv_gn, (0.0, 0.10, -0.98), (0.0, 0.34, -1.24), 0.028, 0.028, seg=8, mat_idx=5)
    add_tube(bm_gn, uv_gn, (0.0, 0.34, -1.24), (0.0, 0.14, -1.48), 0.028, 0.028, seg=8, mat_idx=5)
    add_tube(bm_gn, uv_gn, (-0.13, 0.15, -0.84), (-0.13, 0.28, -0.84), 0.052, 0.052, seg=10, mat_idx=5)
    add_tube(bm_gn, uv_gn, ( 0.13, 0.15, -0.84), ( 0.13, 0.28, -0.84), 0.052, 0.052, seg=10, mat_idx=5)
    # AAA rounded nose tire + recessed dark Soviet/PLAAF green hub + curved Flanker FOD mudguard fender (ref4!)
    build_rounded_wheel(bm_gn, uv_gn, (0.0, 0.14, -1.76), 0.35, 0.24, mat_tire=6, mat_hub=7, mat_dark=3)
    append_box(bm_gn, uv_gn, (0.0, -0.22, -1.62), (0.30, 0.44, 0.045), (math.radians(-42), 0, 0), bevel=0.01, mat_idx=5)
    append_box(bm_gn, uv_gn, (0.0, -0.05, -1.36), (0.30, 0.30, 0.040), (math.radians(-10), 0, 0), bevel=0.01, mat_idx=5)
    # Flush-hinged nose gear bay door anchored seamlessly into belly skin (zero floating gap!)
    append_box(bm_gn, uv_gn, (0.28, -0.25, -0.18), (0.045, 1.32, 0.52), (0, math.radians(-8), 0), bevel=0.008, mat_idx=0)
    append_box(bm_gn, uv_gn, (0.25, -0.25, -0.18), (0.020, 1.16, 0.38), (0, math.radians(-8), 0), mat_idx=5)
    add_tube(bm_gn, uv_gn, (0.14,  0.10, 0.04), (0.26,  0.10, -0.12), 0.022, 0.022, seg=6, mat_idx=3)
    add_tube(bm_gn, uv_gn, (0.14, -0.58, 0.04), (0.26, -0.58, -0.12), 0.022, 0.022, seg=6, mat_idx=3)
    make_obj("Gear_Nose_Mesh", bm_gn, mats, parent=gn_piv)

    # Main Landing Gear (Gear_Main_L & Gear_Main_R — heavy oleos + chrome pistons + rounded tires + dark green hubs + recessed bay & doors!)
    gear_mains = []
    for s, side in ((-1, "L"), (1, "R")):
        gm_piv = make_empty(f"Gear_Main_{side}", parent=root, loc=(s * 2.18, -1.65, -0.26), size=0.30)
        bm_gm = bmesh.new()
        uv_gm = bm_gm.loops.layers.uv.new("UVMap")
        # Dark recessed wheel-well collar visible right at strut exit
        append_box(bm_gm, uv_gm, (0.0, -0.10, 0.02), (0.58, 1.48, 0.10), mat_idx=8)
        add_tube(bm_gm, uv_gm, (0.0, 0.0, 0.0), (s * 0.08, 0.0, -1.12), 0.115, 0.105, seg=14, mat_idx=5)
        add_tube(bm_gm, uv_gm, (s * 0.08, 0.0, -1.08), (s * 0.14, 0.0, -1.68), 0.082, 0.078, seg=14, mat_idx=9)  # chrome oleo!
        add_tube(bm_gm, uv_gm, (-s * 0.58, 0.28, -0.08), (s * 0.07, 0.0, -1.08), 0.056, 0.052, seg=10, mat_idx=5)  # side brace
        add_tube(bm_gm, uv_gm, (0.0, 0.52, -0.08), (s * 0.05, 0.0, -0.82), 0.044, 0.044, seg=8, mat_idx=3)  # actuator
        # Scissor torque links on main oleo
        add_tube(bm_gm, uv_gm, (s * 0.08, -0.02, -0.98), (s * 0.08, -0.32, -1.26), 0.032, 0.032, seg=8, mat_idx=5)
        add_tube(bm_gm, uv_gm, (s * 0.08, -0.32, -1.26), (s * 0.12, -0.02, -1.54), 0.032, 0.032, seg=8, mat_idx=5)
        # AAA rounded main tire + recessed dark Soviet/PLAAF green hub + axle fork!
        add_tube(bm_gm, uv_gm, (s * 0.08, 0.0, -1.72), (s * 0.28, 0.0, -1.72), 0.068, 0.068, seg=10, mat_idx=3)
        build_rounded_wheel(bm_gm, uv_gm, (s * 0.28, 0.0, -1.74), 0.54, 0.34, mat_tire=6, mat_hub=7, mat_dark=3)
        # Prominent flush-hinged open main gear bay doors (outboard + inboard clamshell!) with inner ribs & hinge arms!
        append_box(bm_gm, uv_gm, (s * 0.38, -0.10, -0.36), (0.055, 1.48, 0.72), (0, s * math.radians(-14), 0), bevel=0.01, mat_idx=0)
        append_box(bm_gm, uv_gm, (s * 0.34, -0.10, -0.36), (0.025, 1.30, 0.56), (0, s * math.radians(-14), 0), mat_idx=5)
        append_box(bm_gm, uv_gm, (-s * 0.34, -0.10, -0.32), (0.050, 1.38, 0.62), (0, s * math.radians(16), 0), bevel=0.01, mat_idx=0)
        add_tube(bm_gm, uv_gm, (s * 0.18,  0.30, -0.02), (s * 0.34,  0.30, -0.22), 0.024, 0.024, seg=6, mat_idx=3)
        add_tube(bm_gm, uv_gm, (s * 0.18, -0.50, -0.02), (s * 0.34, -0.50, -0.22), 0.024, 0.024, seg=6, mat_idx=3)
        make_obj(f"Gear_Main_{side}_Mesh", bm_gm, mats, parent=gm_piv)
        gear_mains.append(gm_piv)

    # ==========================================================================
    # 6. LOW-POLY FAR LOD (J11_Far ~48 tris)
    # ==========================================================================
    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    append_box(bm_f, uv_f, (0.0, 0.0, 0.0), (1.8, 20.5, 1.1), mat_idx=0)
    append_box(bm_f, uv_f, (0.0, -1.8, 0.0), (14.6, 4.2, 0.2), mat_idx=0)
    for s in (-1, 1):
        append_box(bm_f, uv_f, (s * 1.7, -5.8, 2.2), (0.15, 2.8, 3.8), mat_idx=0)
    make_obj("J11_Far", bm_f, mats, parent=root)

    return root, gn_piv, gear_mains


# ==============================================================================
# EXPORT & 5 STUDIO VERIFICATION RENDERS (ARMED IN-FLIGHT + LANDING GEAR DOWN!)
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
    bg.inputs["Strength"].default_value = 0.88

    def add_area(name, loc, target, energy, sx, sy, color=(1, 1, 1)):
        ld = bpy.data.lights.new(name, type="AREA")
        ld.energy, ld.shape, ld.size, ld.size_y, ld.color = energy, "RECTANGLE", sx, sy, color
        lo = bpy.data.objects.new(name, ld)
        lo.location = loc
        lo.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        sc.collection.objects.link(lo)

    add_area("KeyLight",  (18.0, 16.0, 22.0), (0.0, 0.0, 0.5), 34000, 12.0, 8.0, (1.0, 0.98, 0.94))
    add_area("FillLight", (-18.0, 12.0, 8.0), (0.0, 0.0, 0.5), 15000, 14.0, 8.0, (0.82, 0.90, 1.0))
    add_area("RimLight",  (-12.0, -22.0, 14.0), (0.0, 0.0, 0.5), 20000, 12.0, 7.0, (0.95, 0.98, 1.0))

    cam_d = bpy.data.cameras.new("StudioCam")
    cam_d.clip_start, cam_d.clip_end = 0.1, 500.0
    cam = bpy.data.objects.new("StudioCam", cam_d)
    sc.collection.objects.link(cam)
    sc.camera = cam
    return sc, cam


def aim_cam(cam, pos, target, lens=46.0):
    cam.data.lens = lens
    cam.location = pos
    cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()


def mount_weapon(root, pylon_name, gltf_rel):
    pylon = next(o for o in root.children_recursive if o.name == pylon_name)
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=os.path.join(ROOT, gltf_rel))
    added = [o for o in bpy.data.objects if o not in before]
    for o in added:
        if o.name.endswith("_Far"):
            o.hide_render = True
    wr = next(o for o in added if o.parent is None)
    wr.parent = pylon
    wr.location = (0.0, 0.0, 0.0)
    wr.rotation_euler = (0.0, 0.0, 0.0)
    return wr


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    root, gn_piv, gear_mains = build_j11()
    export_gltf(root, os.path.join(OUT_DIR, "j11.gltf"))

    for o in root.children_recursive:
        if o.name.endswith("_Far"):
            o.hide_render = True

    # Clean, ZERO-CLIPPING AA loadout + detachable centerline drop fuel tank!
    mount_weapon(root, "Pylon_Tip_L", "assets/weapons/pl10/pl10.gltf")
    mount_weapon(root, "Pylon_Tip_R", "assets/weapons/pl10/pl10.gltf")
    mount_weapon(root, "Pylon_Out_L", "assets/weapons/pl12/pl12.gltf")
    mount_weapon(root, "Pylon_Out_R", "assets/weapons/pl12/pl12.gltf")
    mount_weapon(root, "Pylon_Mid_L", "assets/weapons/pl15/pl15.gltf")
    mount_weapon(root, "Pylon_Mid_R", "assets/weapons/pl15/pl15.gltf")
    mount_weapon(root, "Pylon_In_L",  "assets/weapons/pl15/pl15.gltf")
    mount_weapon(root, "Pylon_In_R",  "assets/weapons/pl15/pl15.gltf")
    mount_weapon(root, "Pylon_Center_Fwd", "assets/weapons/jh7_tank/jh7_tank.gltf")

    sc, cam = setup_studio_eevee()

    def render(fn):
        sc.render.filepath = os.path.join(PREVIEW_DIR, fn)
        bpy.ops.render.render(write_still=True)

    # Hide landing gear for clean in-flight shots 1..4!
    for gp in [gn_piv] + gear_mains:
        for ch in [gp] + list(gp.children_recursive):
            ch.hide_render = True

    # 1. Port-Front 3/4 Armed In-Flight View
    aim_cam(cam, (-17.5, 19.0, 7.5), (0.0, 0.0, 0.4), lens=46.0)
    render("j11_1_front_34_armed.png")

    # 2. Starboard-Aft 3/4 View (Feathered Nozzles, Satin Titanium Nacelles, Slender Tail Sting & 61028 Tails!)
    aim_cam(cam, (16.5, -19.5, 6.8), (0.0, -2.0, 0.7), lens=46.0)
    render("j11_2_aft_34_titanium.png")

    # 3. Starboard Side Profile (matching ref2_j11_profile.png!)
    aim_cam(cam, (28.5, 0.0, 0.8), (0.0, 0.0, 0.5), lens=48.0)
    render("j11_3_side_profile.png")

    # 4. Top-Down Planform View (matching ref1_j11_top.png — 100% uncropped!)
    cam.data.lens = 45.0
    cam.location = (0.0, 0.0, 35.0)
    cam.rotation_euler = (0.0, 0.0, math.radians(-90.0))
    render("j11_4_top_planform.png")

    # 5. Landing Gear Extended View (matching ref4_j11_gear.jpg: rounded tires, recessed green hubs, FOD mudguard!)
    for gp in [gn_piv] + gear_mains:
        for ch in [gp] + list(gp.children_recursive):
            ch.hide_render = False
    aim_cam(cam, (21.5, 16.5, 1.8), (0.0, 0.6, -0.3), lens=44.0)
    render("j11_5_landing_gear_down.png")

    print("ALL 5 J-11B FLANKER PASS 3 STUDIO PREVIEWS RENDERED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
