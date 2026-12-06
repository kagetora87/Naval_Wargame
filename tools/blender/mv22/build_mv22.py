r"""Bell Boeing MV-22B Osprey Tiltrotor — 1:1 Procedural Blender 5.2 Generator (AAA Pass 4).

Built for Naval Wargame.
Outputs:
  - assets/aircraft/mv22/mv22.gltf  (LOD0 + MV22_Far, Wing_Pivot BFWS carousel, Nacelle_L/R tilt 0..90 deg, Rotor_Hub_L/R + 6 foldable Blade_L/R_0..2, recessed starboard Door_Cabin_Upper/Lower airstair + crewman, recessed aft Ramp_Aft_Lower + Door_Aft_Upper + hollow troop bay, retractable dual-wheel Gear_Nose/Main_L/Main_R, Exhaust_Engine_L/R)
  - 5 studio verification renders in artifact folder (mv22_1..5.png)

Coordinate convention (export_yup=True, matching mh60r, jh7, h6, j11):
  Blender: +Y nose forward, +X starboard, +Z up -> Godot: -Z nose forward, +X starboard, +Y up.
Exact 1:1 OSINT dimensions:
  Fuselage Length: 17.48 m (Y = -8.74 .. +8.74 m) | Wingspan: 14.00 m (X = -7.00 .. +7.00 m)
  Proprotor Diameter: 11.60 m (5.80 m radius; 25.80 m overall width turning) | Height (VTOL): 6.73 m

Usage:
  D:\Blender\blender.exe -b --python "D:\Naval Wargame\tools\blender\mv22\build_mv22.py"
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT_DIR = os.path.join(ROOT, "assets", "aircraft", "mv22")
TEX_DIR = os.path.join(OUT_DIR, "textures")
PREVIEW_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"
os.makedirs(TEX_DIR, exist_ok=True)
os.makedirs(PREVIEW_DIR, exist_ok=True)


# ==============================================================================
# PURE-NUMPY 2048x2048 USMC 3-TONE GHOST GREY PBR + CRISP LOW-VIS DECALS
# ==============================================================================
FONT_STROKE = {
    "M": [((0,6),(0,0)),((0,0),(2,3)),((2,3),(4,0)),((4,0),(4,6))],
    "A": [((0,6),(2,0)),((2,0),(4,6)),((0.8,4),(3.2,4))],
    "R": [((0,6),(0,0)),((0,0),(3,0)),((3,0),(4,1)),((4,1),(4,2.2)),((4,2.2),(3,3)),((3,3),(0,3)),((2,3),(4,6))],
    "I": [((2,0),(2,6)),((0.8,0),(3.2,0)),((0.8,6),(3.2,6))],
    "N": [((0,6),(0,0)),((0,0),(4,6)),((4,6),(4,0))],
    "E": [((4,0),(0,0)),((0,0),(0,6)),((0,6),(4,6)),((0,3),(3,3))],
    "S": [((4,1),(3,0)),((3,0),(1,0)),((1,0),(0,1)),((0,1),(0,2.2)),((0,2.2),(1,3)),((1,3),(3,3)),((3,3),(4,4)),((4,4),(4,5)),((4,5),(3,6)),((3,6),(1,6)),((1,6),(0,5))],
    "V": [((0,0),(2,6)),((2,6),(4,0))],
    "Y": [((0,0),(2,3)),((4,0),(2,3)),((2,3),(2,6))],
    "Z": [((0,0),(4,0)),((4,0),(0,6)),((0,6),(4,6))],
    "-": [((0.8,3),(3.2,3))],
    "0": [((1,0),(3,0)),((3,0),(4,1)),((4,1),(4,5)),((4,5),(3,6)),((3,6),(1,6)),((1,6),(0,5)),((0,5),(0,1)),((0,1),(1,0))],
    "2": [((0.4,1),(1.2,0)),((1.2,0),(3,0)),((3,0),(4,1)),((4,1),(4,2.2)),((4,2.2),(0,6)),((0,6),(4,6))],
    "3": [((0,1),(1,0)),((1,0),(3,0)),((3,0),(4,1)),((4,1),(4,2)),((4,2),(3,3)),((1.2,3),(3,3)),((3,3),(4,4)),((4,4),(4,5)),((4,5),(3,6)),((3,6),(1,6)),((1,6),(0,5))],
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


def normal_from_height(hgt, strength=1.5):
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


def draw_text(dc, xx, yy, text, cx, cy, sc, color, thickness=0.58):
    adv = 5.4 * sc
    x0 = cx - len(text) * adv * 0.5 + 0.5 * sc
    y0 = cy - 3.0 * sc
    for ci, ch in enumerate(text):
        ox = x0 + ci * adv
        for p0, p1 in FONT_STROKE.get(ch, []):
            ax, ay = ox + p0[0] * sc, y0 + p0[1] * sc
            bx, by = ox + p1[0] * sc, y0 + p1[1] * sc
            ddx, ddy = bx - ax, by - ay
            t = np.clip(((xx - ax) * ddx + (yy - ay) * ddy) / max(1e-5, ddx * ddx + ddy * ddy), 0.0, 1.0)
            dist = np.sqrt((xx - (ax + t * ddx)) ** 2 + (yy - (ay + t * ddy)) ** 2)
            m = dist <= sc * thickness
            dc[m, :3] = color
            dc[m, 3] = 0.90


def star5_mask(xx, yy, cx, cy, r_outer, r_inner_ratio=0.382):
    pts = []
    for k in range(10):
        ang = -math.pi * 0.5 + k * (math.pi / 5.0)
        r = r_outer if (k % 2 == 0) else (r_outer * r_inner_ratio)
        pts.append((cx + r * math.cos(ang), cy + r * math.sin(ang)))
    inside = np.zeros(xx.shape, dtype=bool)
    for i in range(10):
        x1, y1 = pts[i]
        x2, y2 = pts[(i + 1) % 10]
        cond = ((y1 > yy) != (y2 > yy)) & (xx < (x2 - x1) * (yy - y1) / ((y2 - y1) + 1e-9) + x1)
        inside ^= cond
    return inside


def generate_textures():
    """Generate clean 2048x2048 USMC 3-Tone Ghost Grey PBR (zero speckled noise!) + crisp low-vis decals."""
    H, W = 1024, 2048
    n_mac = smooth_noise(H, W, 128, 128, 2201)
    n_med = smooth_noise(H, W, 36, 36, 2202)

    # USMC Tactical Compass Ghost Grey (FS 36320 / 36375 — clean maritime weathering, zero grainy speckle!)
    alb = np.ones((H, W, 3), dtype=np.float32)
    alb[:, :, 0] = 0.35 + (n_mac - 0.5) * 0.026 + (n_med - 0.5) * 0.010
    alb[:, :, 1] = 0.37 + (n_mac - 0.5) * 0.026 + (n_med - 0.5) * 0.010
    alb[:, :, 2] = 0.40 + (n_mac - 0.5) * 0.028 + (n_med - 0.5) * 0.010

    hgt = (n_med - 0.5) * 0.010
    ao = np.ones((H, W), dtype=np.float32)
    rough = np.clip(0.70 + (n_mac - 0.5) * 0.14 + (n_med - 0.5) * 0.05, 0.56, 0.86)

    # Crisp aerospace panel seams, access hatches & subtle hydraulic grime streaks!
    for p in (108, 248, 398, 558, 718, 878):
        hgt[p:p + 2, :] -= 0.18
        ao[p - 1:p + 3, :] *= 0.90
        alb[p:p + 2, :] *= 0.88
    for p in (155, 375, 605, 845, 1085, 1335, 1585, 1835):
        hgt[:, p:p + 2] -= 0.18
        ao[:, p - 1:p + 3] *= 0.90
        alb[:, p:p + 2] *= 0.88
    # Maintenance inspection hatches & subtle dark panel contrast
    for (y0, y1, x0, x1) in [(265, 345, 650, 770), (585, 665, 1130, 1250), (415, 495, 1610, 1730)]:
        alb[y0:y1, x0:x1] *= 0.93
        rough[y0:y1, x0:x1] = np.clip(rough[y0:y1, x0:x1] - 0.08, 0.48, 0.86)
        hgt[y0:y0 + 2, x0:x1] -= 0.22
        hgt[y1 - 2:y1, x0:x1] -= 0.22
        hgt[y0:y1, x0:x0 + 2] -= 0.22
        hgt[y0:y1, x1 - 2:x1] -= 0.22

    metal = np.full((H, W), 0.08, dtype=np.float32)
    p_alb = os.path.join(TEX_DIR, "mv22_airframe_albedo.png")
    p_nrm = os.path.join(TEX_DIR, "mv22_airframe_normal.png")
    p_orm = os.path.join(TEX_DIR, "mv22_airframe_orm.png")
    save_png(alb, p_alb, True)
    save_png(normal_from_height(hgt, 1.5), p_nrm, False)
    save_png(np.dstack([ao, rough, metal]), p_orm, False)

    # 1. Low-Vis USMC Aft Fuselage Decal (1024x384 RGBA — exact 2.67:1 aspect ratio, zero squashing!)
    DH, DW = 384, 1024
    fd = np.zeros((DH, DW, 4), dtype=np.float32)
    yy, xx = np.mgrid[0:DH, 0:DW]
    lv_dark = (0.16, 0.18, 0.20)
    cx, cy = 220.0, 192.0
    r_c = np.sqrt((xx - cx) ** 2 + (yy - cy) ** 2)
    ring_m = (r_c <= 66) & (r_c >= 54)
    bar_out = (np.abs(yy - cy) <= 30) & (np.abs(xx - cx) <= 154) & (np.abs(xx - cx) >= 62)
    bar_in = (np.abs(yy - cy) <= 20) & (np.abs(xx - cx) <= 144) & (np.abs(xx - cx) >= 70)
    bar_mid = (np.abs(yy - cy) <= 6) & (np.abs(xx - cx) <= 148) & (np.abs(xx - cx) >= 66)
    st_m = star5_mask(xx, yy, cx, cy, 54.0, 0.382)
    for m in (ring_m, bar_out & (~bar_in), bar_mid, st_m):
        fd[m, :3] = lv_dark
        fd[m, 3] = 0.88
    draw_text(fd, xx, yy, "MARINES", 660.0, 165.0, sc=15.0, color=lv_dark, thickness=0.62)
    draw_text(fd, xx, yy, "VMM-263", 660.0, 265.0, sc=8.5, color=lv_dark, thickness=0.58)
    p_fd = os.path.join(TEX_DIR, "mv22_fuselage_decal.png")
    save_png(fd, p_fd, True)

    # 2. Low-Vis USMC Tail Decal ("03" + "YZ", 512x640 RGBA matching vertical fin aspect ratio!)
    TH, TW = 640, 512
    td = np.zeros((TH, TW, 4), dtype=np.float32)
    yy_t, xx_t = np.mgrid[0:TH, 0:TW]
    draw_text(td, xx_t, yy_t, "03", 256.0, 175.0, sc=19.0, color=lv_dark, thickness=0.62)
    draw_text(td, xx_t, yy_t, "YZ", 256.0, 415.0, sc=27.0, color=lv_dark, thickness=0.62)
    p_td = os.path.join(TEX_DIR, "mv22_tail_decal.png")
    save_png(td, p_td, True)

    # 3. Forward Flank Modex ("03", 256x256 RGBA, ref5 & ref7!)
    MH, MW = 256, 256
    md = np.zeros((MH, MW, 4), dtype=np.float32)
    yy_m, xx_m = np.mgrid[0:MH, 0:MW]
    draw_text(md, xx_m, yy_m, "03", 128.0, 128.0, sc=18.0, color=lv_dark, thickness=0.64)
    p_md = os.path.join(TEX_DIR, "mv22_modex_decal.png")
    save_png(md, p_md, True)

    return {
        "airframe": (p_alb, p_nrm, p_orm),
        "fuse_decal": p_fd,
        "tail_decal": p_td,
        "modex_decal": p_md,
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
    mix_ao.inputs["Factor"].default_value = 0.42
    nt.links.new(t_alb.outputs["Color"], mix_ao.inputs["A"])
    nt.links.new(sep.outputs["Red"], mix_ao.inputs["B"])
    nt.links.new(mix_ao.outputs["Result"], bsdf.inputs["Base Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nmap.inputs["Strength"].default_value = 0.72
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
    bsdf.inputs["Roughness"].default_value = 0.74
    return m


def make_solid_mat(name, rgba, metallic=0.10, roughness=0.58, alpha=1.0, spec=0.45):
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
    return ((co.y + 9.0) / 18.0, (co.x + 7.5) / 15.0)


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


def add_loft_oct(bm, uv, stations, mat_idx=0, smooth=True, cap_start=True, cap_end=True, x_offset=0.0):
    """Loft a smooth 12-point rounded-rectangle cross-section (zero coarse vertical faceting!)."""
    rings = []
    for y, hwt, hwb, zt, zb, ch in stations:
        c = min(ch, hwt * 0.45, hwb * 0.45, (zt - zb) * 0.35)
        zm = 0.5 * (zt + zb)
        hwm = 0.5 * (hwt + hwb)
        pts = [
            (x_offset - hwt + c, y, zt),
            (x_offset + hwt - c, y, zt),
            (x_offset + hwt - c * 0.28, y, zt - c * 0.28),
            (x_offset + hwt, y, zt - c),
            (x_offset + hwm, y, zm),
            (x_offset + hwb, y, zb + c),
            (x_offset + hwb - c * 0.28, y, zb + c * 0.28),
            (x_offset + hwb - c, y, zb),
            (x_offset - hwb + c, y, zb),
            (x_offset - hwb + c * 0.28, y, zb + c * 0.28),
            (x_offset - hwb, y, zb + c),
            (x_offset - hwm, y, zm),
            (x_offset - hwt, y, zt - c),
            (x_offset - hwt + c * 0.28, y, zt - c * 0.28),
        ]
        rings.append([bm.verts.new(p) for p in pts])
    n = len(rings[0])
    for ri in range(len(rings) - 1):
        r0, r1 = rings[ri], rings[ri + 1]
        for k in range(n):
            kn = (k + 1) % n
            f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
            f.smooth = smooth
            f.material_index = mat_idx
            for loop in f.loops:
                loop[uv].uv = air_uv(loop.vert.co)
    if cap_start:
        bm.faces.new(rings[0]).material_index = mat_idx
    if cap_end:
        bm.faces.new(list(reversed(rings[-1]))).material_index = mat_idx


def add_swept_surface(bm, uv, sections, mat_idx=0, is_right=True, smooth=True):
    rings = []
    for x, yle, yte, z, ht in sections:
        ch = yle - yte
        pts = [
            (x, yle, z),
            (x, yle - ch * 0.22, z + ht),
            (x, yle - ch * 0.65, z + ht * 0.78),
            (x, yte, z + 0.010),
            (x, yte, z - 0.010),
            (x, yle - ch * 0.65, z - ht * 0.68),
            (x, yle - ch * 0.22, z - ht * 0.85),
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
    tmp = bmesh.new()
    z_min = min(z for _, z in poly_yz)
    z_max = max(z for _, z in poly_yz)
    v_l, v_r = [], []
    for y, z in poly_yz:
        t = (z - z_min) / max(0.01, z_max - z_min)
        xc = x_base + cant_x * t
        ht = half_thick * (1.0 - 0.35 * abs(t - 0.35))
        v_l.append(tmp.verts.new((xc - ht, y, z)))
        v_r.append(tmp.verts.new((xc + ht, y, z)))
    tmp.faces.new(list(reversed(v_l)))
    tmp.faces.new(v_r)
    for k in range(len(poly_yz)):
        kn = (k + 1) % len(poly_yz)
        tmp.faces.new((v_l[k], v_l[kn], v_r[kn], v_r[k]))
    bmesh.ops.recalc_face_normals(tmp, faces=list(tmp.faces))
    bmesh.ops.bevel(tmp, geom=list(tmp.edges), offset=0.012, segments=1, affect="EDGES", clamp_overlap=True)
    tmp.verts.ensure_lookup_table()
    vmap = {v.index: bm.verts.new(v.co) for v in tmp.verts}
    for f in tmp.faces:
        nf = bm.faces.new([vmap[v.index] for v in f.verts])
        nf.smooth = False
        nf.material_index = mat_idx
        for loop in nf.loops:
            loop[uv].uv = air_uv(loop.vert.co)
    tmp.free()


def build_rounded_wheel(bm, uv, center, r_tire, w_tire, mat_tire, mat_rim, mat_dark):
    """AAA lathed aircraft wheel with rounded tire sidewalls & recessed dark-gunmetal military rim!"""
    cx, cy, cz = center
    seg = 22
    r_rim = r_tire * 0.54
    r_hub = r_tire * 0.44
    hw = w_tire * 0.5
    prof = [
        (-hw * 0.55, r_tire * 0.99, mat_tire),
        (-hw * 0.88, r_tire * 0.94, mat_tire),
        (-hw * 1.00, r_tire * 0.78, mat_tire),
        (-hw * 0.96, r_rim,         mat_tire),
        (-hw * 0.70, r_rim,         mat_dark),
        (-hw * 0.65, r_hub,         mat_rim),
        ( hw * 0.65, r_hub,         mat_rim),
        ( hw * 0.70, r_rim,         mat_dark),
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
    r_last, _ = rings[-1]
    r_first, _ = rings[0]
    for i in range(seg):
        j = (i + 1) % seg
        f = bm.faces.new((r_last[i], r_last[j], r_first[j], r_first[i]))
        f.smooth = True
        f.material_index = mat_tire
    add_tube(bm, uv, (cx - hw * 0.72, cy, cz), (cx + hw * 0.72, cy, cz), r_hub, r_hub, seg=18, mat_idx=mat_rim)
    add_tube(bm, uv, (cx - hw * 0.82, cy, cz), (cx + hw * 0.82, cy, cz), r_hub * 0.34, r_hub * 0.34, seg=12, mat_idx=mat_dark)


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
# MAIN BELL BOEING MV-22B OSPREY BUILDER (AAA PASS 4)
# ==============================================================================
def build_mv22():
    tex = generate_textures()

    m_air = make_pbr_mat("MV22_GhostGrey", *tex["airframe"])
    m_slate = make_solid_mat("MV22_UpperSlate", (0.21, 0.23, 0.26), metallic=0.08, roughness=0.76)
    m_blade = make_solid_mat("MV22_BladeBlack", (0.022, 0.024, 0.028), metallic=0.04, roughness=0.62, spec=0.22)
    m_dark = make_solid_mat("MV22_DarkMetal", (0.07, 0.08, 0.10), metallic=0.65, roughness=0.46)
    # Crisp anti-reflective tinted aviation glass (dark green-slate tint, zero milky noise!)
    m_glass = make_solid_mat("MV22_CockpitGlass", (0.015, 0.036, 0.044), metallic=0.10, roughness=0.02, alpha=0.34, spec=0.82)
    m_strut = make_solid_mat("MV22_GearGrey", (0.42, 0.44, 0.46), metallic=0.48, roughness=0.46)
    m_rim = make_solid_mat("MV22_RimGunmetal", (0.22, 0.24, 0.26), metallic=0.58, roughness=0.48)
    m_tire = make_solid_mat("MV22_TireBlack", (0.032, 0.032, 0.036), metallic=0.01, roughness=0.90, spec=0.14)
    m_cavity = make_solid_mat("MV22_DeepCavity", (0.010, 0.011, 0.013), metallic=0.04, roughness=0.96, spec=0.04)
    m_chrome = make_solid_mat("MV22_ChromeOleo", (0.80, 0.82, 0.84), metallic=0.94, roughness=0.12)
    m_red = make_solid_mat("MV22_TipCrimson", (0.34, 0.05, 0.05), metallic=0.04, roughness=0.68, spec=0.22)
    m_stripe = make_solid_mat("MV22_TipStripe", (0.68, 0.68, 0.66), metallic=0.04, roughness=0.64)
    m_interior = make_solid_mat("MV22_CabinInterior", (0.14, 0.15, 0.15), metallic=0.12, roughness=0.84)
    m_mfd = make_solid_mat("MV22_MFDScreen", (0.05, 0.48, 0.26), metallic=0.05, roughness=0.18, spec=0.60)
    m_marine = make_solid_mat("MV22_MarineCamo", (0.16, 0.19, 0.13), metallic=0.02, roughness=0.88)  # dark tactical olive!
    m_skin = make_solid_mat("MV22_CrewSkin", (0.52, 0.39, 0.30), metallic=0.01, roughness=0.80)
    m_helmet = make_solid_mat("MV22_FlightHelmet", (0.15, 0.16, 0.17), metallic=0.12, roughness=0.48)  # matte dark-charcoal HGU-56!
    m_fdec = make_decal_mat("MV22_FuselageDecal", tex["fuse_decal"])
    m_tdec = make_decal_mat("MV22_TailDecal", tex["tail_decal"])
    m_mdec = make_decal_mat("MV22_ModexDecal", tex["modex_decal"])

    # 0=air, 1=slate, 2=blade, 3=dark, 4=glass, 5=strut, 6=tire, 7=cavity, 8=chrome, 9=red, 10=stripe, 11=interior, 12=rim, 13=mfd, 14=marine, 15=skin, 16=helmet
    mats = [m_air, m_slate, m_blade, m_dark, m_glass, m_strut, m_tire, m_cavity, m_chrome, m_red, m_stripe, m_interior, m_rim, m_mfd, m_marine, m_skin, m_helmet]

    root = make_empty("MV22", size=0.9)
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # ==========================================================================
    # 1. BROAD STUBBY OSPREY FUSELAGE (REAL HOLLOW FLIGHT DECK + REAL WALK-IN AFT TROOP BAY!)
    # ==========================================================================
    # 1A. Smooth 24-Segment Forward Nose + Integrated Matte-Black Weather Radome (ZERO sawtooth seam, ZERO faceting!)
    # Smoothly lofted circular-to-oval nose cone (radome Y=8.72..8.22 in mat_idx=2, Ghost Grey nose Y=8.22..7.35 in mat_idx=0!)
    rad_st = [
        (8.72, 0.04, -0.42, -0.46, 2),
        (8.64, 0.26, -0.26, -0.60, 2),
        (8.46, 0.46, -0.14, -0.74, 2),
        (8.22, 0.62, -0.04, -0.86, 2),  # Razor-clean circular radome panel line!
        (7.85, 0.84,  0.14, -0.96, 0),
        (7.35, 1.00,  0.34, -1.02, 0),  # Windscreen sill base!
    ]
    N_RN = 24
    rn_rings = []
    for y, rx, zt, zb, mi in rad_st:
        zc, rz = 0.5 * (zt + zb), 0.5 * (zt - zb)
        ring = [bm.verts.new((math.cos(2 * math.pi * i / N_RN) * rx, y, zc + math.sin(2 * math.pi * i / N_RN) * rz)) for i in range(N_RN)]
        rn_rings.append((ring, mi))
    for ri in range(len(rn_rings) - 1):
        r0, mi0 = rn_rings[ri]
        r1, mi1 = rn_rings[ri + 1]
        for i in range(N_RN):
            j = (i + 1) % N_RN
            f = bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
            f.smooth = True
            f.material_index = mi0
            for loop in f.loops:
                loop[uv].uv = air_uv(loop.vert.co)
    bm.faces.new(rn_rings[0][0]).material_index = 2

    # Lower Cockpit Tub (Y = 7.35 .. 5.30, tops out at windscreen sill Z = 0.34 so flight deck is REAL HOLLOW!)
    tub_st = [
        (7.35, 1.00, 1.02, 0.34, -1.02, 0.24),
        (6.45, 1.08, 1.12, 0.36, -1.04, 0.22),
        (5.30, 1.14, 1.18, 0.38, -1.06, 0.22),
    ]
    add_loft_oct(bm, uv, tub_st, mat_idx=0, smooth=True)

    # 1B. Main Mid-Fuselage Shell (Y = +5.35 .. -3.65) — hollow inside at rear (cap_end=False) for walk-in troop bay!
    # Built as outer shell + inner cabin floor/walls/ceiling so looking from the aft ramp opens into a REAL 5.5 m deep troop bay!
    mid_st = [
        ( 5.35, 1.13, 1.18,  1.38, -1.06, 0.34),  # Cockpit aft bulkhead
        ( 2.20, 1.16, 1.22,  1.44, -1.06, 0.34),  # Mid cabin under BFWS carousel
        (-1.20, 1.14, 1.20,  1.42, -1.04, 0.34),  # Aft cabin
        (-3.65, 1.04, 1.08,  1.26, -0.92, 0.32),  # Rear ramp bulkhead frame (OPEN!)
    ]
    add_loft_oct(bm, uv, mid_st, mat_idx=0, smooth=True, cap_start=True, cap_end=False)

    # 1C. REAL HOLLOW OPEN BEAVER-TAIL TROOP BAY TUNNEL (clean flat-beveled walls — ZERO dark smoothing artifacts!)
    append_box(bm, uv, (0.0, -4.75, 1.14), (1.76, 2.25, 0.18), (math.radians(-5), 0, 0), bevel=0.03, mat_idx=0, smooth=False)
    for s in (-1, 1):
        # Clean tapered outer/inner side flanks framing the open aft cargo bay (smooth=False -> crisp edges, zero dark smudges!)
        append_box(bm, uv, (s * 0.90, -4.65, 0.38), (0.20, 2.10, 1.44), (0, 0, s * math.radians(-10)), bevel=0.03, mat_idx=0, smooth=False)
        # Ribbed interior cabin side walls extending forward to Y = +0.50!
        append_box(bm, uv, (s * 0.92, -1.75, 0.16), (0.10, 4.40, 1.95), mat_idx=11)
        for ry in (-3.3, -2.6, -1.9, -1.2, -0.5, 0.2):
            append_box(bm, uv, (s * 0.85, ry, 0.16), (0.05, 0.07, 1.90), mat_idx=3)
    # Interior troop-bay floor, bulkhead, ceiling, cargo tracks, tubular bench frames & olive canvas webbing (NO random red blocks!)
    append_box(bm, uv, (0.0, -1.75, -0.82), (1.76, 4.40, 0.10), mat_idx=11)
    append_box(bm, uv, (0.0, -1.75,  1.16), (1.76, 4.40, 0.10), mat_idx=11)
    append_box(bm, uv, (0.0,  0.42,  0.16), (1.76, 0.14, 1.95), mat_idx=11)
    for sx in (-1, 1):
        append_box(bm, uv, (sx * 0.34, -1.85, -0.76), (0.09, 3.80, 0.025), mat_idx=3)  # cargo floor roller track
        # Tubular dark-steel bench frame + olive canvas troop-seat cushion & backrest webbing!
        add_tube(bm, uv, (sx * 0.54, -3.55, -0.36), (sx * 0.54, -0.20, -0.36), 0.024, 0.024, seg=8, mat_idx=3)
        for ly in (-3.45, -2.35, -1.25, -0.30):
            add_tube(bm, uv, (sx * 0.54, ly, -0.36), (sx * 0.54, ly, -0.80), 0.020, 0.020, seg=8, mat_idx=3)
        append_box(bm, uv, (sx * 0.69, -1.88, -0.35), (0.30, 3.35, 0.06), mat_idx=14)  # olive canvas bench seat
        append_box(bm, uv, (sx * 0.82, -1.88,  0.04), (0.05, 3.35, 0.52), mat_idx=14)  # olive canvas backrest!
    # Compact overhead cabin dome light fixture
    append_box(bm, uv, (0.0, -2.40, 1.10), (0.18, 0.65, 0.04), mat_idx=10)

    # 1D. Upswept Closed Tail Boom (Y = -5.75 .. -8.45, stays cleanly ABOVE the open troop bay doorway!)
    tail_st = [
        (-5.75, 0.72, 0.56,  1.06,  0.46, 0.20),
        (-7.45, 0.44, 0.32,  0.96,  0.48, 0.16),
        (-8.45, 0.22, 0.16,  0.88,  0.54, 0.10),
    ]
    add_loft_oct(bm, uv, tail_st, mat_idx=0, smooth=True)

    # Streamlined Chin AN/AAQ-27 FLIR Turret Shroud + Cheek Pitot/AOA Probes + Faired Starboard Refueling Probe (ref2, ref4!)
    append_box(bm, uv, (0.0, 7.45, -0.96), (0.56, 0.96, 0.28), bevel=0.08, mat_idx=0, smooth=True)
    add_sphere(bm, uv, (0.0, 7.78, -1.10), 0.20, 0.22, 0.18, seg=16, rings=10, mat_idx=2)
    for sx in (-1, 1):
        add_tube(bm, uv, (sx * 0.82, 7.75, -0.44), (sx * 0.84, 8.22, -0.44), 0.018, 0.006, seg=8, mat_idx=3)  # cheek pitot!
    # Faired starboard refueling probe housing blended into right nose cheek
    append_box(bm, uv, (0.88, 6.85, -0.54), (0.24, 1.55, 0.24), bevel=0.06, mat_idx=0, smooth=True)
    add_tube(bm, uv, (0.86, 7.60, -0.52), (0.82, 8.55, -0.50), 0.048, 0.028, seg=10, mat_idx=3)

    # ==========================================================================
    # 1E. AAA AUTHENTIC 2-FRONT-PANE + STEPPED SIDE-WINDOW MV-22B GREENHOUSE (ref2, ref4, ref7!)
    # ==========================================================================
    # Smoothly sculpted cockpit brow & roof cap blending into cabin spine
    roof_st = [
        (6.46, 0.94, 1.00, 1.26, 1.18, 0.12),
        (5.30, 1.08, 1.14, 1.38, 1.18, 0.16),
    ]
    add_loft_oct(bm, uv, roof_st, mat_idx=0, smooth=True)

    # Dark Flight Deck Interior: contoured black glareshield hood, 4 glowing MFD screens, center TCL pedestal & 2 USMC pilots!
    append_box(bm, uv, (0.0, 6.50, 0.34), (1.76, 1.20, 0.08), mat_idx=7)  # dark cockpit floor/deck
    append_box(bm, uv, (0.0, 6.54, 0.46), (1.36, 0.54, 0.20), (math.radians(-6), 0, 0), bevel=0.04, mat_idx=2)  # contoured glareshield!
    append_box(bm, uv, (0.0, 6.46, 0.56), (1.28, 0.36, 0.05), bevel=0.02, mat_idx=7)  # matte anti-glare hood lip!
    for mx in (-0.46, -0.16, 0.16, 0.46):
        append_box(bm, uv, (mx, 6.26, 0.46), (0.22, 0.05, 0.17), (math.radians(16), 0, 0), mat_idx=13)  # 4 glowing green MFDs!
    append_box(bm, uv, (0.0, 6.04, 0.38), (0.30, 0.88, 0.28), bevel=0.02, mat_idx=2)  # center avionics pedestal
    append_box(bm, uv, (0.0, 6.04, 1.14), (0.56, 0.84, 0.07), mat_idx=2)  # overhead switch console!
    for sx in (-1, 1):
        append_box(bm, uv, (sx * 0.44, 5.66, 0.64), (0.38, 0.12, 0.68), (math.radians(-10), 0, 0), bevel=0.03, mat_idx=2)
        add_sphere(bm, uv, (sx * 0.44, 5.84, 0.62), 0.19, 0.14, 0.24, seg=12, rings=8, mat_idx=14)  # dark olive flight suit!
        append_box(bm, uv, (sx * 0.44, 5.88, 0.64), (0.28, 0.18, 0.32), bevel=0.03, mat_idx=3)     # dark tactical survival vest!
        add_tube(bm, uv, (sx * 0.44 - sx * 0.14, 5.84, 0.72), (sx * 0.44 - sx * 0.04, 6.14, 0.54), 0.048, 0.040, seg=8, mat_idx=14)
        add_tube(bm, uv, (sx * 0.44 + sx * 0.14, 5.84, 0.72), (sx * 0.44 + sx * 0.06, 6.14, 0.54), 0.048, 0.040, seg=8, mat_idx=14)
        add_sphere(bm, uv, (sx * 0.44, 5.88, 0.94), 0.12, 0.135, 0.13, seg=12, rings=8, mat_idx=16)  # matte dark-charcoal flight helmet!
        add_sphere(bm, uv, (sx * 0.44, 5.96, 0.94), 0.10, 0.08, 0.065, seg=10, rings=6, mat_idx=7)   # black tinted visor!
        add_tube(bm, uv, (sx * 0.44, 6.16, 0.34), (sx * 0.44, 6.12, 0.58), 0.020, 0.016, seg=8, mat_idx=3)

    # Flush Dark-Charcoal Structural Window Mullions (2 WIDE Front Panes + Narrow Corner + Divided Side Window, ref2 & ref4!)
    def add_mullion(p0, p1, w=0.065, d=0.055, mat_i=3):
        v0, v1 = Vector(p0), Vector(p1)
        vec = v1 - v0
        L = vec.length
        if L < 1e-5:
            return
        mid = 0.5 * (v0 + v1)
        rot = vec.to_track_quat("Z", "Y").to_euler()
        append_box(bm, uv, mid, (w, d, L + 0.02), rot, bevel=0.010, mat_idx=mat_i)

    # Single central windscreen post separating the 2 WIDE front windscreen panes (X = -0.84..0 and 0..+0.84!)
    add_mullion((0.0, 7.26, 0.34), (0.0, 6.46, 1.22), w=0.075, d=0.065, mat_i=3)
    add_mullion((-0.82, 6.44, 1.21), (0.82, 6.44, 1.21), w=0.075, d=0.075, mat_i=3)
    add_mullion((-0.84, 7.06, 0.34), (0.0, 7.26, 0.34), w=0.075, d=0.075, mat_i=3)
    add_mullion(( 0.0, 7.26, 0.34), (0.84, 7.06, 0.34), w=0.075, d=0.075, mat_i=3)

    for sx in (-1, 1):
        # Flush outer front A-pillar (at X=±0.84 -> wide front panes!), corner B-pillar, divided side-window bar & rear C-pillar!
        add_mullion((sx * 0.84, 7.06, 0.34), (sx * 0.82, 6.44, 1.21), w=0.078, d=0.068, mat_i=3)
        add_mullion((sx * 1.07, 6.54, 0.35), (sx * 0.96, 6.38, 1.20), w=0.082, d=0.072, mat_i=3)
        add_mullion((sx * 1.10, 5.96, 0.36), (sx * 1.02, 5.92, 1.21), w=0.055, d=0.055, mat_i=3)  # side-window vertical divider (ref4!)
        add_mullion((sx * 1.12, 5.34, 0.36), (sx * 1.06, 5.34, 1.23), w=0.095, d=0.085, mat_i=3)
        add_mullion((sx * 0.82, 6.44, 1.21), (sx * 0.96, 6.38, 1.20), w=0.075, d=0.075, mat_i=3)
        add_mullion((sx * 0.96, 6.38, 1.20), (sx * 1.06, 5.34, 1.23), w=0.080, d=0.080, mat_i=3)
        add_mullion((sx * 0.84, 7.06, 0.34), (sx * 1.07, 6.54, 0.35), w=0.080, d=0.080, mat_i=3)
        add_mullion((sx * 1.07, 6.54, 0.35), (sx * 1.12, 5.34, 0.36), w=0.080, d=0.080, mat_i=3)

        # Symmetrical Windshield Wiper (pivot boss + angled arm + blade seated flush on each of the 2 wide front panes!)
        add_sphere(bm, uv, (sx * 0.14, 7.24, 0.36), 0.025, 0.025, 0.025, seg=8, rings=6, mat_idx=2)
        add_tube(bm, uv, (sx * 0.14, 7.24, 0.36), (sx * 0.56, 7.02, 0.54), 0.012, 0.010, seg=6, mat_idx=2)
        add_tube(bm, uv, (sx * 0.52, 7.05, 0.51), (sx * 0.62, 6.96, 0.62), 0.010, 0.010, seg=6, mat_idx=2)

        # 1. WIDE Front Windscreen Pane (0.0 -> ±0.84!)
        fg = bm.faces.new([
            bm.verts.new((0.0, 7.25, 0.35)),
            bm.verts.new((sx * 0.84, 7.05, 0.35)),
            bm.verts.new((sx * 0.82, 6.44, 1.21)),
            bm.verts.new((0.0, 6.45, 1.22)),
        ] if sx > 0 else [
            bm.verts.new((sx * 0.84, 7.05, 0.35)),
            bm.verts.new((0.0, 7.25, 0.35)),
            bm.verts.new((0.0, 6.45, 1.22)),
            bm.verts.new((sx * 0.82, 6.44, 1.21)),
        ])
        fg.material_index = 4
        # 2. Compact Angled Corner Pane
        cg = bm.faces.new([
            bm.verts.new((sx * 0.84, 7.05, 0.35)),
            bm.verts.new((sx * 1.07, 6.54, 0.35)),
            bm.verts.new((sx * 0.96, 6.38, 1.20)),
            bm.verts.new((sx * 0.82, 6.44, 1.21)),
        ] if sx > 0 else [
            bm.verts.new((sx * 1.07, 6.54, 0.35)),
            bm.verts.new((sx * 0.84, 7.05, 0.35)),
            bm.verts.new((sx * 0.82, 6.44, 1.21)),
            bm.verts.new((sx * 0.96, 6.38, 1.20)),
        ])
        cg.material_index = 4
        # 3. Divided Side Cockpit Window Pane
        sg = bm.faces.new([
            bm.verts.new((sx * 1.07, 6.54, 0.35)),
            bm.verts.new((sx * 1.12, 5.34, 0.36)),
            bm.verts.new((sx * 1.06, 5.34, 1.23)),
            bm.verts.new((sx * 0.96, 6.38, 1.20)),
        ] if sx > 0 else [
            bm.verts.new((sx * 1.12, 5.34, 0.36)),
            bm.verts.new((sx * 1.07, 6.54, 0.35)),
            bm.verts.new((sx * 0.96, 6.38, 1.20)),
            bm.verts.new((sx * 1.06, 5.34, 1.23)),
        ])
        sg.material_index = 4

    # Rounded Rubber-Framed Reflective Cabin Windows with Emergency-Exit Outlines (ref1, ref4, ref6!)
    for sx in (-1, 1):
        for wy in (2.35, -0.85):
            append_box(bm, uv, (sx * 1.22, wy, 0.42), (0.05, 0.56, 0.54), bevel=0.05, mat_idx=3)
            append_box(bm, uv, (sx * 1.24, wy, 0.42), (0.03, 0.40, 0.38), bevel=0.04, mat_idx=4)

    # ==========================================================================
    # 2. CONFORMAL SCULPTED LOWER FLANK SPONSONS (FUSED INTO FUSELAGE & BELLY, ref1, ref2, ref5, ref7!)
    # ==========================================================================
    for s in (-1, 1):
        sp_st = [
            ( 4.10, 0.10, 0.08, -0.34, -0.88, 0.05),
            ( 3.00, 0.48, 0.44, -0.14, -0.98, 0.16),
            ( 0.80, 0.56, 0.54, -0.10, -1.04, 0.18),
            (-1.50, 0.58, 0.54, -0.10, -1.04, 0.18),  # Wide main-gear housing blister!
            (-3.25, 0.46, 0.42, -0.16, -0.94, 0.15),
            (-4.45, 0.12, 0.10, -0.32, -0.74, 0.06),
        ]
        # Positioned inboard at X = s * 1.18 so sponsons conform smoothly into fuselage flanks (NOT detached torpedoes!)
        add_loft_oct(bm, uv, sp_st, mat_idx=0, smooth=True, x_offset=s * 1.18)

    # ==========================================================================
    # 3. REAL RECESSED STARBOARD DOORWAY + AFT CARGO BAY OPENING + LOW-VIS DORSAL ANTENNAS!
    # ==========================================================================
    # Starboard forward crew doorway frame & deep dark recessed interior (clearly visible when Door_Cabin_Upper/Lower open!)
    append_box(bm, uv, (1.20, 3.95, 0.20), (0.10, 1.12, 1.66), mat_idx=3)  # outer doorway sill frame
    append_box(bm, uv, (1.16, 3.95, 0.20), (0.14, 0.96, 1.52), mat_idx=7)  # deep pitch-black cabin doorway opening!
    # USMC Crew Chief silhouette standing inside starboard doorway (just like ref2 & ref7!)
    append_box(bm, uv, (1.06, 3.95, 0.05), (0.28, 0.36, 0.72), bevel=0.05, mat_idx=1)  # flight suit torso
    add_sphere(bm, uv, (1.06, 3.95, 0.58), 0.12, 0.13, 0.13, seg=12, rings=8, mat_idx=5)  # crewman white/grey helmet!
    add_sphere(bm, uv, (1.13, 3.95, 0.58), 0.08, 0.10, 0.06, seg=10, rings=6, mat_idx=7)  # dark visor!

    # Low-vis dark-slate dorsal APU exhaust fairing, non-skid walkway strip & UHF/SATCOM blade antennas (NO white cylinder!)
    append_box(bm, uv, (0.0, -2.55, 1.44), (0.68, 2.35, 0.18), bevel=0.05, mat_idx=1)
    add_sphere(bm, uv, (0.0, -3.55, 1.46), 0.22, 0.26, 0.14, seg=12, rings=8, mat_idx=1)
    append_box(bm, uv, (0.0, -5.20, 1.24), (0.05, 0.34, 0.32), (math.radians(-18), 0, 0), mat_idx=3)  # UHF blade antenna

    # ==========================================================================
    # 4. SWEPT TAPERED MV-22B H-TAIL + THIN FLUSH DARK-CRIMSON TIP STRIPS (ref1, ref4, ref6!)
    # ==========================================================================
    for s in (-1, 1):
        hstab = [
            (s * 0.20, -7.10, -8.55, 0.72, 0.12),
            (s * 2.88, -7.22, -8.58, 0.72, 0.085),
        ]
        add_swept_surface(bm, uv, hstab, mat_idx=0, is_right=(s > 0), smooth=True)
        # Authentic swept leading edge, tapered chord & angled trapezoidal ventral fin!
        vfin_poly = [
            (-8.55, -0.36), (-7.20, -0.20),
            (-6.90,  0.72), (-7.65,  3.28),
            (-8.72,  3.22), (-8.65,  0.72),
        ]
        add_vertical_fin(bm, uv, s * 2.88, s * 0.18, vfin_poly, half_thick=0.105, mat_idx=0)
        # Thin flush dark-crimson painted fin-tip strip + tiny anti-collision beacon dome (ref6!)
        append_box(bm, uv, (s * 3.06, -8.18, 3.27), (0.12, 1.02, 0.045), bevel=0.008, mat_idx=9)
        add_sphere(bm, uv, (s * 3.06, -7.85, 3.32), 0.045, 0.06, 0.045, seg=10, rings=6, mat_idx=9)

    # Raised Wing Stowage Carousel Ring & Sculpted Dorsal Collar (clears cockpit brow in BFWS stowed mode, ref5!)
    add_tube(bm, uv, (0.0, 0.55, 1.34), (0.0, 0.55, 1.72), 1.24, 1.16, seg=24, mat_idx=1)

    make_obj("MV22_Airframe", bm, mats, parent=root)

    # ==========================================================================
    # 4B. 6 SEATED LITTLE MARINES INSIDE THE WALK-IN TROOP BAY (Troop_Bay_Crew — disembarkable!)
    # ==========================================================================
    crew_root = make_empty("Troop_Bay_Crew", parent=root, loc=(0.0, 0.0, 0.0), size=0.30)
    for si, s in enumerate((-1, 1)):
        for mi, my in enumerate((-3.15, -2.35, -1.55)):
            m_piv = make_empty(f"Marine_{'L' if s < 0 else 'R'}_{mi}", parent=crew_root, loc=(s * 0.62, my, -0.34), rot=(0.0, 0.0, math.radians(-90.0 if s > 0 else 90.0)), size=0.15)
            bm_m = bmesh.new()
            uv_m = bm_m.loops.layers.uv.new("UVMap")
            # Seated little Marine (same clean placeholder style as our machine gunners & truck crew!)
            append_box(bm_m, uv_m, (0.0, 0.0, 0.26), (0.34, 0.22, 0.44), bevel=0.04, mat_idx=14)       # torso + plate carrier
            add_sphere(bm_m, uv_m, (0.0, 0.02, 0.60), 0.11, 0.11, 0.12, seg=10, rings=8, mat_idx=15)   # head
            add_sphere(bm_m, uv_m, (0.0, 0.01, 0.64), 0.125, 0.13, 0.10, seg=10, rings=6, mat_idx=14)  # combat helmet!
            for lx in (-0.09, 0.09):
                add_tube(bm_m, uv_m, (lx, 0.04, 0.04), (lx, 0.34, 0.02), 0.055, 0.050, seg=8, mat_idx=14)   # thighs
                add_tube(bm_m, uv_m, (lx, 0.34, 0.02), (lx, 0.36, -0.40), 0.050, 0.045, seg=8, mat_idx=14)  # lower legs
                append_box(bm_m, uv_m, (lx, 0.40, -0.43), (0.10, 0.18, 0.08), mat_idx=3)                    # combat boots!
            # Arms + carbine held across lap
            for ax in (-0.20, 0.20):
                add_tube(bm_m, uv_m, (ax, 0.0, 0.40), (ax * 0.65, 0.22, 0.20), 0.042, 0.038, seg=8, mat_idx=14)
            add_tube(bm_m, uv_m, (-0.18, 0.24, 0.20), (0.28, 0.24, 0.26), 0.022, 0.018, seg=8, mat_idx=3)  # M27 rifle!
            make_obj(f"Marine_{'L' if s < 0 else 'R'}_{mi}_Mesh", bm_m, mats, parent=m_piv)

    # Clean, Non-Ghosted, Aspect-Correct Low-Vis USMC Decals (Fuselage MARINES+VMM-263, Tail 03/YZ, Forward Modex 03!)
    for s in (-1, 1):
        # Aft fuselage MARINES + Star-and-Bars (2.80 m x 1.05 m = exact 2.67:1 aspect ratio, offset cleanly outside skin!)
        bm_fd = bmesh.new()
        uv_fd = bm_fd.loops.layers.uv.new("UVMap")
        xo = s * 1.18
        if s > 0:
            pts = [(xo, -4.45, 0.18), (xo, -1.65, 0.18), (xo, -1.65, 1.23), (xo, -4.45, 1.23)]
        else:
            pts = [(xo, -1.65, 0.18), (xo, -4.45, 0.18), (xo, -4.45, 1.23), (xo, -1.65, 1.23)]
        f = bm_fd.faces.new([bm_fd.verts.new(p) for p in pts])
        f.material_index = 0
        for loop, uvp in zip(f.loops, [(0, 0), (1, 0), (1, 1), (0, 1)]):
            loop[uv_fd].uv = uvp
        ob_fd = make_obj(f"MV22_FuselageDecal_{'R' if s > 0 else 'L'}", bm_fd, [m_fdec], parent=root)
        ob_fd.visible_shadow = False

        # Forward flank modex "03" (1:1 aspect ratio, ref5 & ref7!)
        bm_md = bmesh.new()
        uv_md = bm_md.loops.layers.uv.new("UVMap")
        mx = s * 1.22
        if s > 0:
            mpts = [(mx, 2.55, -0.35), (mx, 3.35, -0.35), (mx, 3.35, 0.45), (mx, 2.55, 0.45)]
        else:
            mpts = [(mx, 3.35, -0.35), (mx, 2.55, -0.35), (mx, 2.55, 0.45), (mx, 3.35, 0.45)]
        fm = bm_md.faces.new([bm_md.verts.new(p) for p in mpts])
        fm.material_index = 0
        for loop, uvp in zip(fm.loops, [(0, 0), (1, 0), (1, 1), (0, 1)]):
            loop[uv_md].uv = uvp
        ob_md = make_obj(f"MV22_ModexDecal_{'R' if s > 0 else 'L'}", bm_md, [m_mdec], parent=root)
        ob_md.visible_shadow = False

        # Tail "03" / "YZ" decal (1.28 m x 1.60 m = exact 4:5 aspect ratio matching 512x640, zero stretch!)
        bm_td = bmesh.new()
        uv_td = bm_td.loops.layers.uv.new("UVMap")
        tx = s * 3.12
        if s > 0:
            tpts = [(tx, -8.62, 0.90), (tx, -7.34, 0.90), (tx, -7.34, 2.50), (tx, -8.62, 2.50)]
        else:
            tpts = [(tx, -7.34, 0.90), (tx, -8.62, 0.90), (tx, -8.62, 2.50), (tx, -7.34, 2.50)]
        ft = bm_td.faces.new([bm_td.verts.new(p) for p in tpts])
        ft.material_index = 0
        for loop, uvp in zip(ft.loops, [(0, 0), (1, 0), (1, 1), (0, 1)]):
            loop[uv_td].uv = uvp
        ob_td = make_obj(f"MV22_TailDecal_{'R' if s > 0 else 'L'}", bm_td, [m_tdec], parent=root)
        ob_td.visible_shadow = False

    # ==========================================================================
    # 5. WING_PIVOT (RAISED BFWS CAROUSEL AT Z = 1.72 -> CLEARS COCKPIT BROW CLEANLY!)
    # ==========================================================================
    wing_piv = make_empty("Wing_Pivot", parent=root, loc=(0.0, 0.55, 1.72), size=0.6)
    bm_w = bmesh.new()
    uv_w = bm_w.loops.layers.uv.new("UVMap")
    append_box(bm_w, uv_w, (0.0, 0.0, 0.14), (2.48, 2.88, 0.42), bevel=0.08, mat_idx=0, smooth=True)
    for s in (-1, 1):
        w_sec = [
            (s * 0.90,  1.25, -1.35, 0.14, 0.24),
            (s * 3.90,  1.45, -1.05, 0.22, 0.22),
            (s * 6.95,  1.65, -0.75, 0.30, 0.20),
        ]
        add_swept_surface(bm_w, uv_w, w_sec, mat_idx=0, is_right=(s > 0), smooth=True)
        add_tube(bm_w, uv_w, (s * 1.15, 1.26, 0.14), (s * 6.85, 1.65, 0.30), 0.065, 0.055, seg=10, mat_idx=2)
        add_tube(bm_w, uv_w, (s * 1.15, -0.95, 0.18), (s * 6.80, -0.52, 0.34), 0.025, 0.022, seg=8, mat_idx=3)
        # Bulky cylindrical wingtip conversion-spindle drum seamlessly bridging wingtip into nacelle (ZERO bare pin gap!)
        add_tube(bm_w, uv_w, (s * 6.50, 0.35, 0.30), (s * 7.26, 0.35, 0.30), 0.46, 0.44, seg=18, mat_idx=0)
        add_tube(bm_w, uv_w, (s * 6.90, 0.35, 0.30), (s * 7.36, 0.35, 0.30), 0.38, 0.36, seg=16, mat_idx=3)
    make_obj("MV22_Wing", bm_w, mats, parent=wing_piv)

    # ==========================================================================
    # 6. SCULPTED ROLLS-ROYCE T406 NACELLES + OGIVE SPINNERS + ZERO-Z-FIGHTING FOLDABLE BLADES!
    # ==========================================================================
    nacelles = {}
    rotor_hubs = {}
    blade_pivs = {"L": [], "R": []}

    for s, side in ((-1, "L"), (1, "R")):
        nac_piv = make_empty(f"Nacelle_{side}", parent=wing_piv, loc=(s * 7.24, 0.35, 0.30), size=0.45)
        bm_n = bmesh.new()
        uv_n = bm_n.loops.layers.uv.new("UVMap")

        # Smooth blended teardrop cowling around engine & proprotor gearbox (local Z = -1.75 .. +1.90)
        add_tube(bm_n, uv_n, (s * 0.24, 0.04, -1.25), (s * 0.24, 0.04, 1.88), 0.56, 0.44, seg=22, mat_idx=0)
        # Blended forward upper intake fairing + contoured dark circular turboshaft air intake scoop
        add_tube(bm_n, uv_n, (s * 0.24, 0.36, -0.80), (s * 0.24, 0.34, 1.38), 0.40, 0.34, seg=18, mat_idx=0)
        add_tube(bm_n, uv_n, (s * 0.24, 0.34, 1.34), (s * 0.24, 0.34, 1.54), 0.31, 0.29, seg=16, mat_idx=7)
        # Sculpted Infrared-Suppressor (IRS) exhaust box + recessed dark exhaust duct + dark thermal louvers
        append_box(bm_n, uv_n, (s * 0.24, -0.04, -1.32), (0.82, 0.94, 1.12), bevel=0.07, mat_idx=0, smooth=True)
        append_box(bm_n, uv_n, (s * 0.24, -0.04, -1.84), (0.68, 0.78, 0.22), mat_idx=7)
        append_box(bm_n, uv_n, (s * 0.66, -0.04, -1.38), (0.03, 0.74, 0.84), mat_idx=3)
        # Inner spindle collar ring
        add_tube(bm_n, uv_n, (0.0, 0.0, 0.0), (s * 0.36, 0.0, 0.0), 0.42, 0.42, seg=16, mat_idx=0)
        make_obj(f"Nacelle_{side}_Mesh", bm_n, mats, parent=nac_piv)
        make_empty(f"Exhaust_Engine_{side}", parent=nac_piv, loc=(s * 0.24, -0.04, -1.94), size=0.30)

        # Compact Sculpted Ogive Proprotor Spinner + Hub Pitch-Link Fairing (NO raw sphere!)
        hub_piv = make_empty(f"Rotor_Hub_{side}", parent=nac_piv, loc=(s * 0.24, 0.0, 2.02), size=0.35)
        bm_h = bmesh.new()
        uv_h = bm_h.loops.layers.uv.new("UVMap")
        add_tube(bm_h, uv_h, (0.0, 0.0, -0.22), (0.0, 0.0, 0.16), 0.36, 0.42, seg=18, mat_idx=3)
        add_tube(bm_h, uv_h, (0.0, 0.0, 0.16), (0.0, 0.0, 0.48), 0.42, 0.26, seg=18, mat_idx=2, cap=False)
        add_sphere(bm_h, uv_h, (0.0, 0.0, 0.46), 0.26, 0.26, 0.18, seg=16, rings=8, mat_idx=2)  # crisp ogive dome!
        make_obj(f"Rotor_Hub_{side}_Mesh", bm_h, mats, parent=hub_piv)

        # 3 Individually Foldable 5.80 m Radius Composite Proprotor Blades (with sculpted grip cuffs & thin low-vis stripes!)
        for bi in range(3):
            az = math.radians(bi * 120.0 + (30.0 if s > 0 else 90.0))
            bp = make_empty(f"Blade_{side}_{bi}", parent=hub_piv, loc=(0.0, 0.0, 0.08), rot=(0.0, 0.0, az), size=0.20)
            bm_b = bmesh.new()
            uv_b = bm_b.loops.layers.uv.new("UVMap")
            # Sculpted blade grip cuff + fold knuckle collar (r = 0.26 .. 0.92 m)
            add_tube(bm_b, uv_b, (0.24, 0.0, 0.0), (0.72, 0.0, 0.0), 0.14, 0.12, seg=12, mat_idx=3)
            append_box(bm_b, uv_b, (0.76, 0.0, 0.0), (0.36, 0.36, 0.14), bevel=0.03, mat_idx=3)  # fold hinge knuckle!
            b_sec = [
                (0.88,  0.34, -0.34, 0.0, 0.044),
                (2.40,  0.31, -0.29, 0.0, 0.034),
                (4.40,  0.25, -0.23, 0.0, 0.022),
                (5.78,  0.17, -0.15, 0.0, 0.012),
            ]
            add_swept_surface(bm_b, uv_b, b_sec, mat_idx=2, is_right=True, smooth=True)
            # Thin crisp low-vis light-grey safety tip stripes (NOT thick double white blocks!)
            append_box(bm_b, uv_b, (4.92, 0.0, 0.0), (0.06, 0.44, 0.036), mat_idx=10)
            append_box(bm_b, uv_b, (5.16, 0.0, 0.0), (0.06, 0.42, 0.034), mat_idx=10)
            make_obj(f"Blade_{side}_{bi}_Mesh", bm_b, mats, parent=bp)
            blade_pivs[side].append(bp)

        nacelles[side] = nac_piv
        rotor_hubs[side] = hub_piv

    # ==========================================================================
    # 7. WORKING CABIN DOORS (STARBOARD CLAMSHELL AIRSTAIR + AFT HYDRAULIC CARGO RAMP!)
    # ==========================================================================
    door_up = make_empty("Door_Cabin_Upper", parent=root, loc=(1.22, 3.95, 1.00), size=0.22)
    bm_du = bmesh.new()
    uv_du = bm_du.loops.layers.uv.new("UVMap")
    append_box(bm_du, uv_du, (0.0, 0.0, -0.40), (0.07, 1.00, 0.80), bevel=0.015, mat_idx=0)
    append_box(bm_du, uv_du, (0.02, 0.0, -0.35), (0.04, 0.46, 0.42), bevel=0.03, mat_idx=4)
    make_obj("Door_Cabin_Upper_Mesh", bm_du, mats, parent=door_up)

    door_lo = make_empty("Door_Cabin_Lower", parent=root, loc=(1.22, 3.95, -0.62), size=0.22)
    bm_dl = bmesh.new()
    uv_dl = bm_dl.loops.layers.uv.new("UVMap")
    append_box(bm_dl, uv_dl, (0.0, 0.0, 0.41), (0.07, 1.00, 0.82), bevel=0.015, mat_idx=0)
    for si in range(3):
        append_box(bm_dl, uv_dl, (-0.11, 0.0, 0.16 + si * 0.24), (0.16, 0.80, 0.035), mat_idx=3)
    make_obj("Door_Cabin_Lower_Mesh", bm_dl, mats, parent=door_lo)

    # Aft Hydraulic Cargo Ramp with non-skid tread, hinge knuckles, side hydraulic struts & articulated toe-ramp lip!
    ramp_lo = make_empty("Ramp_Aft_Lower", parent=root, loc=(0.0, -3.75, -0.84), size=0.28)
    bm_rl = bmesh.new()
    uv_rl = bm_rl.loops.layers.uv.new("UVMap")
    append_box(bm_rl, uv_rl, (0.0, -0.96, 0.36), (1.16, 1.98, 0.14), (math.radians(21), 0, 0), bevel=0.02, mat_idx=0)
    append_box(bm_rl, uv_rl, (0.0, -0.96, 0.43), (0.98, 1.82, 0.025), (math.radians(21), 0, 0), mat_idx=3)  # non-skid tread!
    # Articulated toe-ramp lip at bottom edge + hinge knuckles at cabin sill + twin side hydraulic actuator rails!
    append_box(bm_rl, uv_rl, (0.0, -2.02, 0.72), (1.12, 0.34, 0.06), (math.radians(12), 0, 0), bevel=0.01, mat_idx=3)
    for hx in (-0.42, 0.0, 0.42):
        add_tube(bm_rl, uv_rl, (hx - 0.06, 0.0, 0.0), (hx + 0.06, 0.0, 0.0), 0.055, 0.055, seg=10, mat_idx=3)
    for sx in (-1, 1):
        append_box(bm_rl, uv_rl, (sx * 0.56, -0.96, 0.45), (0.05, 1.92, 0.10), (math.radians(21), 0, 0), mat_idx=3)
    make_obj("Ramp_Aft_Lower_Mesh", bm_rl, mats, parent=ramp_lo)

    door_aft_up = make_empty("Door_Aft_Upper", parent=root, loc=(0.0, -3.85, 0.88), size=0.24)
    bm_au = bmesh.new()
    uv_au = bm_au.loops.layers.uv.new("UVMap")
    append_box(bm_au, uv_au, (0.0, -0.78, -0.14), (1.06, 1.56, 0.10), (math.radians(-10), 0, 0), bevel=0.02, mat_idx=0)
    for sx in (-1, 1):
        add_tube(bm_au, uv_au, (sx * 0.48, -0.10, 0.14), (sx * 0.48, -0.30, -0.06), 0.026, 0.026, seg=8, mat_idx=3)  # hinge strut
    make_obj("Door_Aft_Upper_Mesh", bm_au, mats, parent=door_aft_up)

    # ==========================================================================
    # 8. AAA RETRACTABLE DUAL-WHEEL LANDING GEAR (DARK GUNMETAL RIMS, SCISSOR LINKS & FLUSH DOORS!)
    # ==========================================================================
    gn_piv = make_empty("Gear_Nose", parent=root, loc=(0.0, 6.55, -0.92), size=0.28)
    bm_gn = bmesh.new()
    uv_gn = bm_gn.loops.layers.uv.new("UVMap")
    append_box(bm_gn, uv_gn, (0.0, -0.05, 0.06), (0.62, 1.05, 0.12), mat_idx=7)  # recessed nose wheel well
    add_tube(bm_gn, uv_gn, (0.0, 0.0, 0.18), (0.0, 0.04, -0.76), 0.090, 0.082, seg=14, mat_idx=5)
    add_tube(bm_gn, uv_gn, (0.0, 0.04, -0.72), (0.0, 0.06, -1.16), 0.064, 0.060, seg=12, mat_idx=8)  # chrome oleo!
    add_tube(bm_gn, uv_gn, (0.0, -0.48, 0.12), (0.0, 0.03, -0.68), 0.048, 0.044, seg=10, mat_idx=5)  # drag brace
    add_tube(bm_gn, uv_gn, (0.0, 0.05, -0.64), (0.0, 0.24, -0.84), 0.024, 0.024, seg=8, mat_idx=5)   # scissor link
    add_tube(bm_gn, uv_gn, (0.0, 0.24, -0.84), (0.0, 0.06, -1.02), 0.024, 0.024, seg=8, mat_idx=5)
    add_tube(bm_gn, uv_gn, (-0.28, 0.06, -1.16), (0.28, 0.06, -1.16), 0.048, 0.048, seg=10, mat_idx=3)
    for sx in (-1, 1):
        build_rounded_wheel(bm_gn, uv_gn, (sx * 0.22, 0.06, -1.16), 0.28, 0.18, mat_tire=6, mat_rim=12, mat_dark=3)
        append_box(bm_gn, uv_gn, (sx * 0.34, -0.06, -0.14), (0.045, 1.02, 0.44), (0, sx * math.radians(-8), 0), mat_idx=0)
    make_obj("Gear_Nose_Mesh", bm_gn, mats, parent=gn_piv)

    gear_mains = []
    for s, side in ((-1, "L"), (1, "R")):
        gm_piv = make_empty(f"Gear_Main_{side}", parent=root, loc=(s * 1.44, -1.55, -0.88), size=0.28)
        bm_gm = bmesh.new()
        uv_gm = bm_gm.loops.layers.uv.new("UVMap")
        append_box(bm_gm, uv_gm, (0.0, 0.0, 0.06), (0.68, 1.38, 0.14), mat_idx=7)  # dark recessed sponson well!
        add_tube(bm_gm, uv_gm, (0.0, 0.0, 0.18), (s * 0.06, 0.0, -0.78), 0.110, 0.098, seg=14, mat_idx=5)
        add_tube(bm_gm, uv_gm, (s * 0.06, 0.0, -0.74), (s * 0.10, 0.0, -1.18), 0.078, 0.072, seg=14, mat_idx=8)  # chrome oleo!
        add_tube(bm_gm, uv_gm, (-s * 0.38, 0.32, 0.10), (s * 0.05, 0.0, -0.74), 0.052, 0.048, seg=10, mat_idx=5)
        add_tube(bm_gm, uv_gm, (s * 0.06, -0.04, -0.68), (s * 0.06, -0.26, -0.90), 0.028, 0.028, seg=8, mat_idx=5)
        add_tube(bm_gm, uv_gm, (s * 0.06, -0.26, -0.90), (s * 0.09, -0.04, -1.10), 0.028, 0.028, seg=8, mat_idx=5)
        add_tube(bm_gm, uv_gm, (s * 0.10 - 0.34, 0.0, -1.18), (s * 0.10 + 0.34, 0.0, -1.18), 0.058, 0.058, seg=10, mat_idx=3)
        for dx in (-0.25, 0.25):
            build_rounded_wheel(bm_gm, uv_gm, (s * 0.10 + dx, 0.0, -1.18), 0.40, 0.22, mat_tire=6, mat_rim=12, mat_dark=3)
        append_box(bm_gm, uv_gm, (s * 0.42, 0.0, -0.18), (0.05, 1.32, 0.56), (0, s * math.radians(-12), 0), mat_idx=0)
        make_obj(f"Gear_Main_{side}_Mesh", bm_gm, mats, parent=gm_piv)
        gear_mains.append(gm_piv)

    # ==========================================================================
    # 9. LOW-POLY FAR LOD (MV22_Far ~72 tris)
    # ==========================================================================
    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    append_box(bm_f, uv_f, (0.0, 0.0, 0.2), (2.4, 17.2, 2.3), mat_idx=0)
    append_box(bm_f, uv_f, (0.0, 0.6, 1.7), (14.2, 2.4, 0.4), mat_idx=0)
    for s in (-1, 1):
        append_box(bm_f, uv_f, (s * 7.2, 0.8, 2.1), (1.1, 1.4, 3.4), mat_idx=0)
        append_box(bm_f, uv_f, (s * 2.9, -7.8, 1.5), (0.2, 1.8, 3.2), mat_idx=0)
    make_obj("MV22_Far", bm_f, mats, parent=root)

    return {
        "root": root,
        "wing_piv": wing_piv,
        "nacelles": nacelles,
        "rotor_hubs": rotor_hubs,
        "blade_pivs": blade_pivs,
        "door_up": door_up,
        "door_lo": door_lo,
        "ramp_lo": ramp_lo,
        "door_aft_up": door_aft_up,
        "gn_piv": gn_piv,
        "gear_mains": gear_mains,
    }


# ==============================================================================
# EXPORT & 5 STUDIO VERIFICATION RENDERS (ALL FLIGHT, DOOR & FOLDING MODES!)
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
    bg.inputs["Strength"].default_value = 0.88

    def add_area(name, loc, target, energy, sx, sy, color=(1, 1, 1)):
        ld = bpy.data.lights.new(name, type="AREA")
        ld.energy, ld.shape, ld.size, ld.size_y, ld.color = energy, "RECTANGLE", sx, sy, color
        lo = bpy.data.objects.new(name, ld)
        lo.location = loc
        lo.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        sc.collection.objects.link(lo)

    add_area("KeyLight",  (20.0, 18.0, 24.0), (0.0, 0.0, 0.5), 36000, 14.0, 9.0, (1.0, 0.98, 0.94))
    add_area("FillLight", (-20.0, 14.0, 10.0), (0.0, 0.0, 0.5), 16000, 14.0, 9.0, (0.84, 0.91, 1.0))
    add_area("RimLight",  (-14.0, -24.0, 16.0), (0.0, 0.0, 0.5), 22000, 14.0, 8.0, (0.95, 0.98, 1.0))

    cam_d = bpy.data.cameras.new("StudioCam")
    cam_d.clip_start, cam_d.clip_end = 0.1, 500.0
    cam = bpy.data.objects.new("StudioCam", cam_d)
    sc.collection.objects.link(cam)
    sc.camera = cam
    return sc, cam


def aim_cam(cam, pos, target, lens=44.0):
    cam.data.lens = lens
    cam.location = pos
    cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()


def set_gear_visible(rig, visible):
    for gp in [rig["gn_piv"]] + rig["gear_mains"]:
        for ch in [gp] + list(gp.children_recursive):
            ch.hide_render = not visible


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    rig = build_mv22()
    root = rig["root"]

    export_gltf(root, os.path.join(OUT_DIR, "mv22.gltf"))

    for o in root.children_recursive:
        if o.name.endswith("_Far"):
            o.hide_render = True

    sc, cam = setup_studio_eevee()

    def render(fn):
        sc.render.filepath = os.path.join(PREVIEW_DIR, fn)
        bpy.ops.render.render(write_still=True)

    # 1. VTOL / Helicopter Takeoff Mode (nacelles vertical 0 deg, gear down, starboard upper door open with crewman!)
    set_gear_visible(rig, True)
    rig["door_up"].rotation_euler = (0.0, math.radians(-82.0), 0.0)
    aim_cam(cam, (22.0, 21.0, 6.5), (0.0, 0.2, 1.2), lens=44.0)
    render("mv22_1_vtol_takeoff.png")
    rig["door_up"].rotation_euler = (0.0, 0.0, 0.0)

    # 2. Conversion / Tilt Mode (nacelles tilted forward -35 deg, gear down!)
    for side in ("L", "R"):
        rig["nacelles"][side].rotation_euler = (math.radians(-35.0), 0.0, 0.0)
    set_gear_visible(rig, True)
    aim_cam(cam, (-24.0, 12.0, 3.5), (0.0, 0.2, 1.2), lens=44.0)
    render("mv22_2_tilt_conversion.png")

    # 3. Airplane / Fast-Flying Cruise Mode (nacelles horizontal -90 deg, gear stowed, 100% uncropped!)
    for side in ("L", "R"):
        rig["nacelles"][side].rotation_euler = (math.radians(-90.0), 0.0, 0.0)
    set_gear_visible(rig, False)
    aim_cam(cam, (-32.0, 1.5, 1.8), (0.0, 0.0, 1.2), lens=44.0)
    render("mv22_3_fast_airplane_mode.png")

    # 4. BFWS Folded / Ship-Stow Mode (ZERO clipping, ZERO blade z-fighting! Clean parallel blade stack over stowed wing!)
    set_gear_visible(rig, True)
    rig["wing_piv"].rotation_euler = (0.0, 0.0, math.radians(-90.0))
    for side in ("L", "R"):
        rig["nacelles"][side].rotation_euler = (math.radians(-82.0), 0.0, 0.0)
        base_az = 0.0 if side == "L" else 180.0
        for bi, bp in enumerate(rig["blade_pivs"][side]):
            # Distinct clean vertical/lateral root separation so all 3 blades stack strictly PARALLEL with ZERO z-fighting!
            bp.location = (0.0, (bi - 1) * 0.28, 0.08 + (bi - 1) * 0.20)
            bp.rotation_euler = (0.0, math.radians((bi - 1) * 3.0), math.radians(base_az))
    aim_cam(cam, (-21.0, 18.5, 11.8), (0.0, -0.4, 1.1), lens=44.0)
    render("mv22_4_folded_bfws.png")

    # 5. Aft-Starboard 3/4 Doors & Cargo Ramp OPEN (Ramp lowered +50 deg to deck, upper hatch raised, clamshell airstair open!)
    rig["wing_piv"].rotation_euler = (0.0, 0.0, 0.0)
    for side in ("L", "R"):
        rig["nacelles"][side].rotation_euler = (0.0, 0.0, 0.0)
        s = -1 if side == "L" else 1
        for bi, bp in enumerate(rig["blade_pivs"][side]):
            bp.location = (0.0, 0.0, 0.08)
            bp.rotation_euler = (0.0, 0.0, math.radians(bi * 120.0 + (30.0 if s > 0 else 90.0)))
    rig["door_up"].rotation_euler = (0.0, math.radians(-86.0), 0.0)
    rig["door_lo"].rotation_euler = (0.0, math.radians(104.0), 0.0)
    rig["ramp_lo"].rotation_euler = (math.radians(48.0), 0.0, 0.0)     # Swings DOWN cleanly to deck level!
    rig["door_aft_up"].rotation_euler = (math.radians(14.0), 0.0, 0.0) # Tucks cleanly up inside beaver-tail roof!
    aim_cam(cam, (19.5, -19.5, 4.5), (0.0, -1.5, 0.5), lens=44.0)
    render("mv22_5_aft_ramp_doors_open.png")

    # 6. Direct Rear Troop-Bay Close-Up (looking straight up the lowered aft ramp into hollow troop bay & 6 seated Marines!)
    aim_cam(cam, (0.9, -11.6, -0.55), (0.0, -2.0, -0.05), lens=40.0)
    render("mv22_6_rear_troop_bay_closeup.png")

    # 7. Dedicated AAA Cockpit Close-Up (flush painted structural 6-pane greenhouse, hollow 3D flight deck, MFDs, pilots & FLIR!)
    rig["door_up"].rotation_euler = (0.0, 0.0, 0.0)
    rig["door_lo"].rotation_euler = (0.0, 0.0, 0.0)
    rig["ramp_lo"].rotation_euler = (0.0, 0.0, 0.0)
    rig["door_aft_up"].rotation_euler = (0.0, 0.0, 0.0)
    aim_cam(cam, (5.2, 11.2, 1.35), (0.0, 6.65, 0.55), lens=50.0)
    render("mv22_7_cockpit_closeup.png")

    print("ALL 7 MV-22B OSPREY STUDIO PREVIEWS RENDERED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
