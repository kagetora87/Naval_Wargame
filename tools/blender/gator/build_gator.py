r"""USMC AN/TPS-80 G/ATOR Towed AESA Radar & Oshkosh MTVR MK23 7-Ton 6x6 Prime Mover — AAA Procedural Blender 5.2 Generator.

Built for Naval Wargame (EABO Thread ready).
Outputs:
  - assets/vehicles/gator/gator_system.gltf  (LOD0 + GATOR_Far, sculpted Oshkosh MTVR MK23 6x6 with crowned hood, recessed mesh grille, arched fenders, TAK-4 suspension, perforated exhaust, West Coast mirrors, opening Door_L/R, detailed cab interior + 2 disembarkable Crew_Driver/Passenger Marines, twin 60kW MEP-1070 PEG generators with spinning-blade fans; articulated Trailer_Hitch_Pivot with jockey wheel, 4 heavy box-section Outrigger_FL/FR/RL/RR jacks with pyramidal footpads, exposed-gear Radar_Azimuth_Pivot, twin-actuator Radar_Elevation_Pivot 0..74 deg, beveled AESA array + bottom cooling pods + standoff IFF bar, and EABO sockets)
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
# PURE-NUMPY 2048x2048 USMC 3-COLOR NATO CARC CAMO PBR + AESA RADOME + STENCILS
# ==============================================================================
FONT_ST = {
    "U": [((0,0),(0,5)),((0,5),(1,6)),((1,6),(3,6)),((3,6),(4,5)),((4,5),(4,0))],
    "S": [((4,1),(3,0)),((3,0),(1,0)),((1,0),(0,1)),((0,1),(0,2.2)),((0,2.2),(1,3)),((1,3),(3,3)),((3,3),(4,4)),((4,4),(4,5)),((4,5),(3,6)),((3,6),(1,6)),((1,6),(0,5))],
    "M": [((0,6),(0,0)),((0,0),(2,3)),((2,3),(4,0)),((4,0),(4,6))],
    "C": [((4,1),(3,0)),((3,0),(1,0)),((1,0),(0,1)),((0,1),(0,5)),((0,5),(1,6)),((1,6),(3,6)),((3,6),(4,5))],
    "T": [((0,0),(4,0)),((2,0),(2,6))],
    "5": [((4,0),(0,0)),((0,0),(0,2.6)),((0,2.6),(3,2.6)),((3,2.6),(4,3.6)),((4,3.6),(4,5)),((4,5),(3,6)),((3,6),(1,6)),((1,6),(0,5))],
    "9": [((4,2.8),(1,2.8)),((1,2.8),(0,1.8)),((0,1.8),(0,1)),((0,1),(1,0)),((1,0),(3,0)),((3,0),(4,1)),((4,1),(4,5)),((4,5),(3,6)),((3,6),(1,6))],
    "2": [((0,1),(1,0)),((1,0),(3,0)),((3,0),(4,1)),((4,1),(4,2.2)),((4,2.2),(0,6)),((0,6),(4,6))],
    "0": [((1,0),(3,0)),((3,0),(4,1)),((4,1),(4,5)),((4,5),(3,6)),((3,6),(1,6)),((1,6),(0,5)),((0,5),(0,1)),((0,1),(1,0))],
    "6": [((3.6,0.8),(2.8,0)),((2.8,0),(1.2,0)),((1.2,0),(0,1.2)),((0,1.2),(0,4.8)),((0,4.8),(1.2,6)),((1.2,6),(2.8,6)),((2.8,6),(4,4.8)),((4,4.8),(4,3.6)),((4,3.6),(2.8,2.6)),((2.8,2.6),(0,2.6))],
    " ": [],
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


def draw_text(dc, xx, yy, text, cx, cy, sc, color, thickness=0.62):
    adv = 5.4 * sc
    x0 = cx - len(text) * adv * 0.5 + 0.5 * sc
    y0 = cy - 3.0 * sc
    for ci, ch in enumerate(text):
        ox = x0 + ci * adv
        for p0, p1 in FONT_ST.get(ch, []):
            ax, ay = ox + p0[0] * sc, y0 + p0[1] * sc
            bx, by = ox + p1[0] * sc, y0 + p1[1] * sc
            ddx, ddy = bx - ax, by - ay
            t = np.clip(((xx - ax) * ddx + (yy - ay) * ddy) / max(1e-5, ddx * ddx + ddy * ddy), 0.0, 1.0)
            dist = np.sqrt((xx - (ax + t * ddx)) ** 2 + (yy - (ay + t * ddy)) ** 2)
            m = dist <= sc * thickness
            dc[m, :3] = color
            dc[m, 3] = 0.92


def generate_textures():
    """Generate 2048x2048 USMC 3-Color NATO CARC Woodland Camo PBR, Olive-Tan AESA Radome PBR, & Stencil Decals."""
    H, W = 1024, 2048
    c_brn = smooth_noise(H, W, 115, 115, 8001) * 0.70 + smooth_noise(H, W, 40, 40, 8002) * 0.30
    c_blk = smooth_noise(H, W, 98, 98, 8003) * 0.70 + smooth_noise(H, W, 36, 36, 8004) * 0.30
    n_wea = smooth_noise(H, W, 28, 28, 8005)
    n_fin = smooth_noise(H, W, 6, 6, 8006)

    # Base: Deep USMC CARC Forest Green 383 (calibrated for AgX!)
    alb = np.zeros((H, W, 3), dtype=np.float32)
    alb[:, :, 0] = 0.095
    alb[:, :, 1] = 0.132
    alb[:, :, 2] = 0.072

    # Organic NATO Field Drab / Earth Brown patches
    m_brn = c_brn > 0.54
    alb[m_brn, 0] = 0.140
    alb[m_brn, 1] = 0.102
    alb[m_brn, 2] = 0.068

    # Organic NATO CARC Matte Black patches
    m_blk = c_blk > 0.61
    alb[m_blk, 0] = 0.032
    alb[m_blk, 1] = 0.034
    alb[m_blk, 2] = 0.032

    # Subtle dust/operational weathering & fine CARC grain
    alb = np.clip(alb + (n_wea[:, :, None] - 0.5) * 0.028 + (n_fin[:, :, None] - 0.5) * 0.012, 0.015, 0.95)
    hgt = (n_fin - 0.5) * 0.022 + (n_wea - 0.5) * 0.012
    ao = np.ones((H, W), dtype=np.float32)
    # Bolted armor/sheet-metal panel seams & rivet lines
    for p in (128, 256, 384, 512, 640, 768, 896):
        hgt[p:p + 2, :] -= 0.20
        ao[p - 2:p + 3, :] *= 0.88
        alb[p:p + 1, :] *= 0.84
        # Rivets along seam
        for rx in range(24, W, 48):
            hgt[p - 6:p - 3, rx:rx + 3] += 0.14
            hgt[p + 4:p + 7, rx:rx + 3] += 0.14
    for p in range(180, W, 210):
        hgt[:, p:p + 2] -= 0.20
        ao[:, p - 2:p + 3] *= 0.88
        alb[:, p:p + 1] *= 0.84

    rough = np.clip(0.84 + (n_wea - 0.5) * 0.12, 0.72, 0.95)  # dead-flat CARC military paint!
    metal = np.full((H, W), 0.12, dtype=np.float32)

    p_alb = os.path.join(TEX_DIR, "gator_nato_albedo.png")
    p_nrm = os.path.join(TEX_DIR, "gator_nato_normal.png")
    p_orm = os.path.join(TEX_DIR, "gator_nato_orm.png")
    save_png(alb, p_alb, True)
    save_png(normal_from_height(hgt, 2.2), p_nrm, False)
    save_png(np.dstack([ao, rough, metal]), p_orm, False)

    # 2. AN/TPS-80 Dielectric AESA Planar Radome Face PBR (512x1024 olive-tan composite, ref1 & ref3!)
    RH, RW = 1024, 512
    nr = smooth_noise(RH, RW, 40, 40, 8010)
    nf = smooth_noise(RH, RW, 8, 8, 8011)
    r_alb = np.zeros((RH, RW, 3), dtype=np.float32)
    r_alb[:, :, 0] = 0.21 + (nr - 0.5) * 0.025 + (nf - 0.5) * 0.010
    r_alb[:, :, 1] = 0.24 + (nr - 0.5) * 0.025 + (nf - 0.5) * 0.010
    r_alb[:, :, 2] = 0.13 + (nr - 0.5) * 0.020 + (nf - 0.5) * 0.008
    r_hgt = (nf - 0.5) * 0.016
    # Perimeter bolted trim & subtle modular AESA tile lines
    for b in (18, RH - 22):
        r_hgt[b:b + 4, :] -= 0.26
        r_alb[b:b + 4, :] *= 0.80
    for b in (18, RW - 22):
        r_hgt[:, b:b + 4] -= 0.26
        r_alb[:, b:b + 4] *= 0.80
    for p in (256, 512, 768):
        r_hgt[p:p + 2, 22:-22] -= 0.12
        r_alb[p:p + 2, 22:-22] *= 0.92
    r_rgh = np.clip(0.76 + (nr - 0.5) * 0.10, 0.64, 0.88)
    r_met = np.full((RH, RW), 0.05, dtype=np.float32)

    p_r_alb = os.path.join(TEX_DIR, "gator_aesa_albedo.png")
    p_r_nrm = os.path.join(TEX_DIR, "gator_aesa_normal.png")
    p_r_orm = os.path.join(TEX_DIR, "gator_aesa_orm.png")
    save_png(r_alb, p_r_alb, True)
    save_png(normal_from_height(r_hgt, 2.0), p_r_nrm, False)
    save_png(np.dstack([np.ones((RH, RW), np.float32) * 0.94, r_rgh, r_met]), p_r_orm, False)

    # 3. USMC Hood Registration Stencil ("USMC 592506", 512x128 RGBA, ref2 & ref3!)
    SH, SW = 128, 512
    sd = np.zeros((SH, SW, 4), dtype=np.float32)
    yy, xx = np.mgrid[0:SH, 0:SW]
    draw_text(sd, xx, yy, "USMC 592506", 256.0, 64.0, sc=7.4, color=(0.04, 0.04, 0.04), thickness=0.60)
    p_sd = os.path.join(TEX_DIR, "gator_usmc_stencil.png")
    save_png(sd, p_sd, True)

    # 4. White "T" Tie-Down / Generator Stencil (128x128 RGBA, ref2 & ref4!)
    td = np.zeros((128, 128, 4), dtype=np.float32)
    yy_t, xx_t = np.mgrid[0:128, 0:128]
    draw_text(td, xx_t, yy_t, "T", 64.0, 64.0, sc=13.0, color=(0.86, 0.86, 0.82), thickness=0.66)
    p_td = os.path.join(TEX_DIR, "gator_t_stencil.png")
    save_png(td, p_td, True)

    # 2B. Weathered Matte CARC Olive-Drab 383 PBR (for generators, trailer, PEC & outriggers — ZERO flat plastic!)
    n_o1 = smooth_noise(512, 512, 36, 36, 8020)
    n_o2 = smooth_noise(512, 512, 8, 8, 8021)
    o_alb = np.zeros((512, 512, 3), dtype=np.float32)
    o_alb[:, :, 0] = np.clip(0.085 + (n_o1 - 0.5) * 0.024 + (n_o2 - 0.5) * 0.012, 0.03, 0.25)
    o_alb[:, :, 1] = np.clip(0.118 + (n_o1 - 0.5) * 0.026 + (n_o2 - 0.5) * 0.012, 0.04, 0.30)
    o_alb[:, :, 2] = np.clip(0.064 + (n_o1 - 0.5) * 0.018 + (n_o2 - 0.5) * 0.010, 0.02, 0.20)
    o_hgt = (n_o2 - 0.5) * 0.020
    o_ao = np.ones((512, 512), dtype=np.float32)
    for p in (64, 192, 320, 448):
        o_hgt[p:p + 2, :] -= 0.20
        o_ao[p - 2:p + 3, :] *= 0.88
        o_alb[p:p + 1, :] *= 0.82
        o_hgt[:, p:p + 2] -= 0.20
        o_ao[:, p - 2:p + 3] *= 0.88
        o_alb[:, p:p + 1] *= 0.82
    o_rgh = np.clip(0.84 + (n_o1 - 0.5) * 0.14, 0.70, 0.95)
    o_met = np.full((512, 512), 0.14, dtype=np.float32)
    p_o_alb = os.path.join(TEX_DIR, "gator_olive_albedo.png")
    p_o_nrm = os.path.join(TEX_DIR, "gator_olive_normal.png")
    p_o_orm = os.path.join(TEX_DIR, "gator_olive_orm.png")
    save_png(o_alb, p_o_alb, True)
    save_png(normal_from_height(o_hgt, 2.2), p_o_nrm, False)
    save_png(np.dstack([o_ao, o_rgh, o_met]), p_o_orm, False)

    return {
        "nato": (p_alb, p_nrm, p_orm),
        "aesa": (p_r_alb, p_r_nrm, p_r_orm),
        "olive": (p_o_alb, p_o_nrm, p_o_orm),
        "usmc": p_sd,
        "t_mark": p_td,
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
    mix_ao.inputs["Factor"].default_value = 0.48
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
    bsdf.inputs["Roughness"].default_value = 0.80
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
    # Uniform world-scale triplanar UV (1 tile = 4.5 m) -> zero vertical stretching on hood, doors & pillars!
    if nrm is not None and abs(nrm.x) > 0.45:
        return ((co.y + 9.0) / 7.5, (co.z + 0.5) / 4.2)
    if nrm is not None and abs(nrm.y) > 0.45:
        return ((co.x + 2.5) / 4.2, (co.z + 0.5) / 4.2)
    return ((co.y + 9.0) / 7.5, (co.x + 2.5) / 4.2)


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


def add_loft_hood(bm, uv, stations, mat_idx=0):
    """Smoothly crowned, shoulder-beveled MTVR hood loft from list of (y, hw_top, hw_bot, z_top, z_bot, crown)."""
    rings = []
    for y, hwt, hwb, zt, zb, cr in stations:
        pts = [
            (-hwt * 0.72, y, zt),
            ( 0.0,        y, zt + cr),
            ( hwt * 0.72, y, zt),
            ( hwt,        y, zt - 0.14),
            ( hwb,        y, zb + 0.08),
            ( hwb - 0.08, y, zb),
            (-hwb + 0.08, y, zb),
            (-hwb,        y, zb + 0.08),
            (-hwt,        y, zt - 0.14),
        ]
        rings.append([bm.verts.new(p) for p in pts])
    n = len(rings[0])
    for ri in range(len(rings) - 1):
        r0, r1 = rings[ri], rings[ri + 1]
        for k in range(n):
            kn = (k + 1) % n
            f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
            f.smooth = True
            f.material_index = mat_idx
            fn = f.normal
            for loop in f.loops:
                loop[uv].uv = truck_uv(loop.vert.co, fn)
    bm.faces.new(rings[0]).material_index = mat_idx
    bm.faces.new(list(reversed(rings[-1]))).material_index = mat_idx


def add_arched_fender(bm, uv, side_sign, y_center, z_axle, r_arch, w_fend, mat_idx=0):
    """Contoured arched MTVR wheel-well fender with rolled lip wrapping smoothly around the front tire (ref3!)."""
    segs = 10
    pts_in, pts_out = [], []
    x_in = side_sign * 0.84
    x_out = side_sign * (0.84 + w_fend)
    for i in range(segs + 1):
        ang = math.radians(15.0 + 150.0 * (i / segs))  # front-low -> over tire -> rear-low
        y = y_center + math.cos(ang) * r_arch
        z = z_axle + math.sin(ang) * r_arch
        pts_in.append((x_in, y, z))
        pts_out.append((x_out, y, z))
    thick = 0.055
    for i in range(segs):
        p0i, p1i = Vector(pts_in[i]), Vector(pts_in[i + 1])
        p0o, p1o = Vector(pts_out[i]), Vector(pts_out[i + 1])
        mid = 0.25 * (p0i + p1i + p0o + p1o)
        dy, dz = p1i.y - p0i.y, p1i.z - p0i.z
        seg_len = math.hypot(dy, dz) + 0.03
        pitch = math.atan2(dz, dy)
        append_box(bm, uv, mid, (w_fend, seg_len, thick), (pitch, 0, 0), bevel=0.012, mat_idx=mat_idx, smooth=False)


def build_michelin_xzl_wheel(bm, uv, r_tire, w_tire, mat_tire, mat_rim, mat_dark):
    """AAA 16.00R20 Michelin XZL radial tire: smooth rounded chunky mud-terrain shoulders (NO spiky gear teeth!) & dark 10-lug hub!"""
    seg = 32
    r_rim = r_tire * 0.48
    r_hub = r_tire * 0.40
    hw = w_tire * 0.5
    prof = [
        (-hw * 0.76, r_tire * 1.00, mat_tire),
        (-hw * 0.94, r_tire * 0.96, mat_tire),
        (-hw * 1.00, r_tire * 0.80, mat_tire),
        (-hw * 0.95, r_rim,         mat_tire),
        (-hw * 0.62, r_rim,         mat_dark),
        (-hw * 0.54, r_hub,         mat_rim),
        ( hw * 0.54, r_hub,         mat_rim),
        ( hw * 0.62, r_rim,         mat_dark),
        ( hw * 0.95, r_rim,         mat_tire),
        ( hw * 1.00, r_tire * 0.80, mat_tire),
        ( hw * 0.94, r_tire * 0.96, mat_tire),
        ( hw * 0.76, r_tire * 1.00, mat_tire),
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

    # Deeply recessed dark military split-rim dish + 10 perimeter wheel lug nuts + dark CTIS center hub guard!
    add_tube(bm, uv, (-hw * 0.60, 0, 0), (hw * 0.60, 0, 0), r_hub, r_hub, seg=24, mat_idx=mat_rim)
    add_tube(bm, uv, (-hw * 0.80, 0, 0), (hw * 0.80, 0, 0), r_hub * 0.44, r_hub * 0.36, seg=14, mat_idx=mat_dark)
    for li in range(10):
        ang = 2.0 * math.pi * li / 10.0
        ly, lz = math.cos(ang) * (r_hub * 0.74), math.sin(ang) * (r_hub * 0.74)
        add_tube(bm, uv, (-hw * 0.70, ly, lz), (hw * 0.70, ly, lz), 0.022, 0.022, seg=6, mat_idx=mat_dark)
    # Flush wide beveled off-road chevron tread blocks (integrated cleanly into crown — ZERO spiky gear teeth!)
    for ti in range(20):
        ang = 2.0 * math.pi * ti / 20.0
        for sx in (-1, 1):
            a_st = ang + (0.08 if sx > 0 else 0.0)
            ly, lz = math.cos(a_st) * (r_tire * 0.975), math.sin(a_st) * (r_tire * 0.975)
            append_box(bm, uv, (sx * hw * 0.42, ly, lz), (w_tire * 0.40, 0.115, 0.045), (a_st, 0, sx * 0.18), bevel=0.008, mat_idx=mat_tire)


def build_little_marine(name, parent, loc, rot, mats):
    """Articulated little USMC Marine crewman matching NMESIS/truck disembarkable crew style."""
    piv = make_empty(name, parent=parent, loc=loc, rot=rot, size=0.18)
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    add_sphere(bm, uv, (0.0, 0.0, 0.28), 0.19, 0.13, 0.24, seg=12, rings=8, mat_idx=10)       # rounded shoulders/torso
    append_box(bm, uv, (0.0, 0.02, 0.28), (0.28, 0.20, 0.32), bevel=0.04, mat_idx=2)           # tactical plate carrier
    add_sphere(bm, uv, (0.0, 0.02, 0.60), 0.11, 0.11, 0.12, seg=12, rings=8, mat_idx=11)       # head
    add_sphere(bm, uv, (0.0, 0.01, 0.64), 0.128, 0.135, 0.105, seg=12, rings=8, mat_idx=10)    # USMC combat helmet!
    for lx in (-0.09, 0.09):
        add_tube(bm, uv, (lx, 0.04, 0.04), (lx, 0.34, 0.02), 0.056, 0.050, seg=10, mat_idx=10)
        add_tube(bm, uv, (lx, 0.34, 0.02), (lx, 0.36, -0.40), 0.050, 0.044, seg=10, mat_idx=10)
        append_box(bm, uv, (lx, 0.40, -0.43), (0.10, 0.19, 0.08), bevel=0.02, mat_idx=3)
    for ax in (-0.19, 0.19):
        add_tube(bm, uv, (ax, 0.0, 0.40), (ax * 0.72, 0.28, 0.26), 0.042, 0.036, seg=10, mat_idx=10)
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
# MAIN AAA USMC MTVR MK23 6x6 + TOWED AN/TPS-80 G/ATOR RADAR BUILDER
# ==============================================================================
def build_gator_system():
    tex = generate_textures()

    m_nato = make_pbr_mat("GATOR_NATOCamo", *tex["nato"])
    m_aesa = make_pbr_mat("GATOR_AESAFace", *tex["aesa"])
    # Textured weathered CARC Olive-Drab 383 PBR (panel seams, AO & roughness breakup — ZERO flat plastic!)
    m_olive = make_pbr_mat("GATOR_OliveDrab", *tex["olive"])
    m_dark = make_solid_mat("GATOR_DarkSteel", (0.032, 0.035, 0.038), metallic=0.68, roughness=0.52)
    m_tire = make_solid_mat("GATOR_TireBlack", (0.022, 0.022, 0.025), metallic=0.01, roughness=0.94, spec=0.10)
    m_chrome = make_solid_mat("GATOR_GrilleChrome", (0.72, 0.74, 0.76), metallic=0.88, roughness=0.22)
    m_glass = make_solid_mat("GATOR_CabGlass", (0.015, 0.035, 0.042), metallic=0.10, roughness=0.03, alpha=0.36, spec=0.84)
    m_headlight = make_solid_mat("GATOR_Headlight", (0.94, 0.92, 0.84), metallic=0.10, roughness=0.10, spec=0.90, emit=0.55)
    m_amber = make_solid_mat("GATOR_AmberLight", (0.85, 0.42, 0.04), metallic=0.05, roughness=0.20, emit=0.45)
    m_red = make_solid_mat("GATOR_TailLight", (0.68, 0.05, 0.04), metallic=0.05, roughness=0.20, emit=0.40)
    m_marine = make_solid_mat("GATOR_MarineCamo", (0.072, 0.098, 0.052), metallic=0.02, roughness=0.88)
    m_skin = make_solid_mat("GATOR_CrewSkin", (0.50, 0.37, 0.28), metallic=0.01, roughness=0.80)
    m_usmc_dec = make_decal_mat("GATOR_USMCStencil", tex["usmc"])
    m_t_dec = make_decal_mat("GATOR_TStencil", tex["t_mark"])

    # 0=nato, 1=aesa, 2=olive, 3=dark, 4=tire, 5=chrome, 6=glass, 7=headlight, 8=amber, 9=red, 10=marine, 11=skin
    mats = [m_nato, m_aesa, m_olive, m_dark, m_tire, m_chrome, m_glass, m_headlight, m_amber, m_red, m_marine, m_skin]

    root = make_empty("GATOR_System", size=0.9)

    # ==========================================================================
    # PART 1: SCULPTED OSHKOSH MTVR MK23 7-TON 6x6 PRIME MOVER + TWIN 60kW PEG GENERATORS
    # ==========================================================================
    bm_t = bmesh.new()
    uv_t = bm_t.loops.layers.uv.new("UVMap")

    # Heavy Ladder Chassis Rails + Visible TAK-4 Independent Coil-Spring Suspension + Skid Plate + Rear Mudflaps!
    for sx in (-1, 1):
        append_box(bm_t, uv_t, (sx * 0.46, 1.05, 1.04), (0.15, 7.85, 0.26), bevel=0.015, mat_idx=3)
        # TAK-4 coil-spring suspension towers & lower A-arms on all 3 axles (ref3!)
        for ay in (3.35, -0.55, -2.00):
            add_tube(bm_t, uv_t, (sx * 0.56, ay, 1.15), (sx * 0.78, ay, 0.66), 0.11, 0.11, seg=12, mat_idx=3)  # coil spring!
            add_tube(bm_t, uv_t, (sx * 0.32, ay, 0.64), (sx * 0.96, ay, 0.64), 0.065, 0.065, seg=10, mat_idx=3)  # drive shaft
        # Heavy rubber mudflaps behind tandem rear axles (ref1!)
        append_box(bm_t, uv_t, (sx * 1.04, -2.74, 0.86), (0.50, 0.04, 0.68), mat_idx=4)
    append_box(bm_t, uv_t, (0.0, 4.45, 0.82), (0.88, 0.92, 0.08), (math.radians(-22), 0, 0), mat_idx=3)  # front skid plate!
    for ay in (3.35, -0.55, -2.00):
        add_sphere(bm_t, uv_t, (0.0, ay, 0.66), 0.25, 0.25, 0.24, seg=12, rings=8, mat_idx=3)

    # Under-cab Strapped Cylindrical Fuel Tank with Filler Cap, Battery Box, Air Reservoirs & Serrated 2-Rung Entry Steps!
    add_tube(bm_t, uv_t, (0.86, 0.62, 1.02), (0.86, 1.62, 1.02), 0.32, 0.32, seg=18, mat_idx=2)
    for fy in (0.82, 1.42):
        add_tube(bm_t, uv_t, (0.86, fy - 0.03, 1.02), (0.86, fy + 0.03, 1.02), 0.332, 0.332, seg=18, mat_idx=3)  # fuel straps!
    add_tube(bm_t, uv_t, (0.86, 1.50, 1.30), (0.86, 1.50, 1.42), 0.05, 0.05, seg=10, mat_idx=3)  # filler cap!
    append_box(bm_t, uv_t, (-0.88, 1.12, 1.04), (0.48, 0.92, 0.46), bevel=0.025, mat_idx=3)  # battery box
    add_tube(bm_t, uv_t, (-0.86, 0.32, 0.96), (-0.86, 0.62, 0.96), 0.14, 0.14, seg=12, mat_idx=3)  # air reservoir tank

    # CROWNED, SLOPED, SHOULDER-BEVELED OSHKOSH MTVR MK23 HOOD (ZERO sharp rectangular box!)
    hood_st = [
        (4.92, 0.82, 0.86, 2.24, 1.32, 0.06),  # Tapered lower nose grille face!
        (4.20, 0.88, 0.92, 2.32, 1.34, 0.08),
        (2.86, 0.94, 0.96, 2.38, 1.36, 0.09),  # Meets cab firewall smoothly!
    ]
    add_loft_hood(bm_t, uv_t, hood_st, mat_idx=0)
    # Hood side rubber latches + driver-side hood-mounted blackout drive light (ref3!)
    for sx in (-1, 1):
        append_box(bm_t, uv_t, (sx * 0.91, 4.55, 1.65), (0.04, 0.08, 0.22), mat_idx=3)
    add_tube(bm_t, uv_t, (-0.82, 4.65, 2.18), (-0.98, 4.72, 2.18), 0.075, 0.065, seg=12, mat_idx=2)  # blackout light pod!

    # Recessed Rounded-Corner Brushed-Chrome Oshkosh Grille Bezel + Dark Steel Mesh over Deep Radiator Core (ref3!)
    append_box(bm_t, uv_t, (0.0, 4.93, 1.82), (1.30, 0.07, 0.86), bevel=0.035, mat_idx=5)
    append_box(bm_t, uv_t, (0.0, 4.95, 1.82), (1.18, 0.06, 0.74), bevel=0.02, mat_idx=4)   # pitch-dark radiator core!
    for gi in range(9):
        append_box(bm_t, uv_t, (0.0, 4.98, 1.50 + gi * 0.08), (1.16, 0.020, 0.016), mat_idx=3)  # dark steel mesh bars
    for vx in (-0.38, 0.0, 0.38):
        append_box(bm_t, uv_t, (vx, 4.98, 1.82), (0.018, 0.020, 0.72), mat_idx=3)
    append_box(bm_t, uv_t, (0.0, 4.94, 2.31), (0.48, 0.03, 0.06), mat_idx=5)

    # CONTOURED ARCHED FRONT WHEEL FENDERS + RECESSED HEADLIGHT HOUSINGS + STAMPED STEEL BUMPER (ref3!)
    for sx in (-1, 1):
        add_arched_fender(bm_t, uv_t, sx, 3.35, 0.64, 0.90, 0.44, mat_idx=0)  # arched wrap-around wheel well!
        # Front headlight wing housing + dark recessed bezel + clear lens + amber side marker!
        append_box(bm_t, uv_t, (sx * 1.06, 4.55, 1.52), (0.44, 0.64, 0.34), bevel=0.03, mat_idx=0)
        append_box(bm_t, uv_t, (sx * 1.06, 4.88, 1.52), (0.34, 0.05, 0.22), bevel=0.01, mat_idx=3)  # dark bezel
        append_box(bm_t, uv_t, (sx * 1.06, 4.90, 1.52), (0.28, 0.03, 0.16), mat_idx=7)              # headlight lens
        make_empty(f"Headlight_{'R' if sx > 0 else 'L'}", parent=root, loc=(sx * 1.06, 4.94, 1.52), size=0.18)
        append_box(bm_t, uv_t, (sx * 1.28, 4.62, 1.52), (0.04, 0.14, 0.08), mat_idx=8)              # amber side marker!
        # Stamped steel bumper recessed round amber turn lights + heavy forged D-ring tow shackles!
        add_tube(bm_t, uv_t, (sx * 1.02, 5.14, 1.18), (sx * 1.02, 5.20, 1.18), 0.09, 0.09, seg=14, mat_idx=3)
        add_tube(bm_t, uv_t, (sx * 1.02, 5.19, 1.18), (sx * 1.02, 5.22, 1.18), 0.07, 0.07, seg=14, mat_idx=8)
        append_box(bm_t, uv_t, (sx * 0.56, 5.18, 1.16), (0.10, 0.18, 0.20), bevel=0.02, mat_idx=3)  # forged clevis mount
        add_tube(bm_t, uv_t, (sx * 0.56, 5.24, 1.08), (sx * 0.56, 5.24, 1.24), 0.035, 0.035, seg=10, mat_idx=3)
    # Passenger-side convex fender spotter mirror on curved tripod bracket (ref2 & ref3!)
    add_tube(bm_t, uv_t, (1.12, 4.48, 1.70), (1.30, 4.55, 2.28), 0.016, 0.016, seg=8, mat_idx=3)
    add_sphere(bm_t, uv_t, (1.30, 4.55, 2.32), 0.12, 0.06, 0.12, seg=12, rings=8, mat_idx=3)
    # Chamfered stamped steel front bumper with central fairlead recess
    append_box(bm_t, uv_t, (0.0, 5.04, 1.18), (2.48, 0.26, 0.34), bevel=0.04, mat_idx=0)
    append_box(bm_t, uv_t, (0.0, 5.16, 1.18), (0.52, 0.06, 0.18), mat_idx=3)  # winch fairlead recess!

    # SCULPTED HOLLOW 3D MTVR CAB (RAKED WINDSCREEN, BROW VISOR, WIPERS, GRAB HANDLES & DETAILED INTERIOR!)
    append_box(bm_t, uv_t, (0.0, 2.16, 1.42), (2.28, 1.44, 0.14), mat_idx=3)
    append_box(bm_t, uv_t, (0.0, 2.12, 3.04), (2.28, 1.52, 0.14), bevel=0.04, mat_idx=0)  # beveled cab roof
    append_box(bm_t, uv_t, (0.0, 2.92, 3.04), (2.22, 0.20, 0.07), (math.radians(-12), 0, 0), bevel=0.015, mat_idx=0)  # sun visor brow!
    append_box(bm_t, uv_t, (0.0, 1.46, 2.24), (2.26, 0.12, 1.58), bevel=0.02, mat_idx=0)
    append_box(bm_t, uv_t, (0.0, 2.86, 1.82), (2.24, 0.12, 0.72), mat_idx=0)
    for rx in (-0.82, -0.40, 0.0, 0.40, 0.82):
        append_box(bm_t, uv_t, (rx, 2.94, 3.08), (0.09, 0.05, 0.05), bevel=0.01, mat_idx=8)  # 5 recessed amber markers!
    for sx in (-1, 1):
        # Slightly raked A-pillar (+8 deg) + B-pillar + cab grab handle + serrated 2-rung entry steps!
        append_box(bm_t, uv_t, (sx * 1.08, 2.82, 2.58), (0.12, 0.12, 0.96), (math.radians(8), 0, 0), bevel=0.015, mat_idx=0)
        append_box(bm_t, uv_t, (sx * 1.08, 1.50, 2.58), (0.14, 0.14, 0.94), bevel=0.015, mat_idx=0)
        add_tube(bm_t, uv_t, (sx * 1.18, 1.46, 1.85), (sx * 1.18, 1.46, 2.48), 0.018, 0.018, seg=8, mat_idx=3)  # grab handle!
        # Serrated 2-rung cab entry steps
        for sz in (0.98, 1.24):
            append_box(bm_t, uv_t, (sx * 1.22, 2.02, sz), (0.28, 0.56, 0.05), bevel=0.01, mat_idx=3)
        # Sculpted cab seat with backrest & headrest!
        append_box(bm_t, uv_t, (sx * 0.54, 1.84, 1.72), (0.48, 0.46, 0.22), bevel=0.04, mat_idx=3)
        append_box(bm_t, uv_t, (sx * 0.54, 1.64, 2.12), (0.46, 0.14, 0.62), (math.radians(-10), 0, 0), bevel=0.04, mat_idx=3)
        # Dual windshield wipers at base of raked windscreen!
        add_tube(bm_t, uv_t, (sx * 0.18, 2.90, 2.18), (sx * 0.52, 2.86, 2.48), 0.014, 0.012, seg=6, mat_idx=3)
    # Raked single-pane windscreen glass + contoured dashboard + 3-spoke spoked steering wheel (NO solid disc!)
    append_box(bm_t, uv_t, (0.0, 2.84, 2.58), (2.06, 0.04, 0.84), (math.radians(8), 0, 0), mat_idx=6)
    append_box(bm_t, uv_t, (0.0, 2.64, 2.06), (2.04, 0.36, 0.24), bevel=0.03, mat_idx=3)
    append_box(bm_t, uv_t, (-0.54, 2.66, 2.20), (0.56, 0.22, 0.12), bevel=0.02, mat_idx=3)  # instrument binnacle
    add_tube(bm_t, uv_t, (-0.54, 2.58, 2.04), (-0.54, 2.34, 2.22), 0.032, 0.028, seg=10, mat_idx=3)
    # Spoked steering wheel (torus ring + 3 spokes!)
    sw_c = Vector((-0.54, 2.34, 2.22))
    sw_n = Vector((0.0, -0.78, 0.62)).normalized()
    sw_u = Vector((1.0, 0.0, 0.0))
    sw_v = sw_n.cross(sw_u).normalized()
    sw_r = 0.21
    for si in range(16):
        a0, a1 = 2 * math.pi * si / 16, 2 * math.pi * (si + 1) / 16
        p0 = sw_c + (sw_u * math.cos(a0) + sw_v * math.sin(a0)) * sw_r
        p1 = sw_c + (sw_u * math.cos(a1) + sw_v * math.sin(a1)) * sw_r
        add_tube(bm_t, uv_t, p0, p1, 0.020, 0.020, seg=6, mat_idx=3, cap=False)
    for sa in (0.0, 2.1, 4.2):
        add_tube(bm_t, uv_t, sw_c, sw_c + (sw_u * math.cos(sa) + sw_v * math.sin(sa)) * sw_r, 0.016, 0.016, seg=6, mat_idx=3)

    # Perforated Dark-Steel Heat-Shielded Vertical Exhaust Stack (NO bright-white zebra stripes! ref2 & ref3)
    add_tube(bm_t, uv_t, (1.18, 1.28, 1.15), (1.18, 1.28, 3.50), 0.082, 0.082, seg=16, mat_idx=3)
    add_tube(bm_t, uv_t, (1.18, 1.28, 3.48), (1.28, 1.18, 3.64), 0.082, 0.075, seg=12, mat_idx=3)
    add_tube(bm_t, uv_t, (1.18, 1.28, 1.68), (1.18, 1.28, 2.86), 0.155, 0.155, seg=20, mat_idx=4)  # dark perforated heat shield!
    for hz in (1.74, 2.27, 2.80):
        add_tube(bm_t, uv_t, (1.18, 1.28, hz - 0.018), (1.18, 1.28, hz + 0.018), 0.168, 0.168, seg=20, mat_idx=3)  # subtle dark clamping bands!

    # RIBBED CARGO BED + TWIN DETAILED 60 kW MEP-1070 PEG GENERATORS (RECESSED FAN SHROUDS + VISIBLE 5-BLADE FANS!)
    append_box(bm_t, uv_t, (0.0, -0.80, 1.46), (2.46, 4.15, 0.22), bevel=0.02, mat_idx=0)
    for sx in (-1, 1):
        append_box(bm_t, uv_t, (sx * 1.19, -0.80, 1.88), (0.09, 4.08, 0.64), bevel=0.015, mat_idx=0)
        # Corrugated vertical bed ribs & tie-down loops
        for py in (-2.70, -2.20, -1.70, -1.20, -0.70, -0.20, 0.30, 0.80, 1.15):
            append_box(bm_t, uv_t, (sx * 1.24, py, 1.88), (0.03, 0.06, 0.60), mat_idx=0)
        for py in (-2.70, -1.75, -0.80, 0.15, 1.10):
            add_tube(bm_t, uv_t, (sx * 1.22, py, 1.56), (sx * 1.22, py, 2.96), 0.026, 0.026, seg=8, mat_idx=2)
        # Recessed composite military taillight cluster on rear bumperette
        append_box(bm_t, uv_t, (sx * 0.96, -2.89, 1.38), (0.36, 0.08, 0.18), bevel=0.01, mat_idx=3)
        add_tube(bm_t, uv_t, (sx * 1.04, -2.92, 1.38), (sx * 1.04, -2.95, 1.38), 0.055, 0.055, seg=12, mat_idx=9)
        add_tube(bm_t, uv_t, (sx * 0.88, -2.92, 1.38), (sx * 0.88, -2.95, 1.38), 0.045, 0.045, seg=12, mat_idx=8)

    # Twin 60 kW MEP-1070 PEG Generator Units (Recessed Dark Fan Shrouds, Dark Blades behind Dense Wire Mesh & Louvers!)
    for gy in (0.20, -1.45):
        append_box(bm_t, uv_t, (0.0, gy, 2.38), (1.92, 1.38, 1.62), bevel=0.04, mat_idx=2)
        append_box(bm_t, uv_t, (0.0, gy, 3.22), (1.52, 1.04, 0.10), bevel=0.02, mat_idx=3)
        for sx in (-1, 1):
            # Smooth 28-segment circular recessed fan shroud + deep dark fan cavity + dark steel blades + dense wire grille!
            add_tube(bm_t, uv_t, (sx * 0.94, gy, 2.55), (sx * 1.01, gy, 2.55), 0.39, 0.37, seg=28, mat_idx=2, cap=False)
            add_tube(bm_t, uv_t, (sx * 0.92, gy, 2.55), (sx * 0.95, gy, 2.55), 0.35, 0.35, seg=24, mat_idx=4)  # deep dark cavity!
            for bi in range(6):
                ba = 2.0 * math.pi * bi / 6.0
                append_box(bm_t, uv_t, (sx * 0.96, gy + math.cos(ba) * 0.15, 2.55 + math.sin(ba) * 0.15), (0.025, 0.24, 0.08), (ba, 0, 0), mat_idx=3)
            # Dense dark protective wire mesh grille (4 crossbars + concentric guard ring)
            for ga in (0.0, math.pi * 0.25, math.pi * 0.5, math.pi * 0.75):
                dy, dz = math.cos(ga) * 0.35, math.sin(ga) * 0.35
                add_tube(bm_t, uv_t, (sx * 1.00, gy - dy, 2.55 - dz), (sx * 1.00, gy + dy, 2.55 + dz), 0.010, 0.010, seg=6, mat_idx=3)
            # Lower louvered inspection door panels on generator side
            append_box(bm_t, uv_t, (sx * 0.97, gy, 1.88), (0.04, 0.96, 0.44), bevel=0.015, mat_idx=3)
        add_tube(bm_t, uv_t, (0.68, gy + 0.52, 3.18), (0.68, gy + 0.52, 3.62), 0.06, 0.055, seg=10, mat_idx=3)
        add_tube(bm_t, uv_t, (0.68, gy + 0.52, 3.60), (0.80, gy + 0.52, 3.70), 0.055, 0.050, seg=10, mat_idx=3)
    for cx in (-0.65, -0.35, 0.45):
        append_box(bm_t, uv_t, (cx, -2.45, 1.88), (0.22, 0.38, 0.56), bevel=0.02, mat_idx=2)

    # Rear Pintle Tow Hook + Safety Chains + EABO Hook Empties!
    add_tube(bm_t, uv_t, (0.0, -2.85, 0.94), (0.0, -3.16, 0.94), 0.075, 0.065, seg=10, mat_idx=3)
    make_empty("Hitch_Pintle_Socket", parent=root, loc=(0.0, -3.15, 0.94), size=0.25)
    make_empty("Power_Cable_Socket", parent=root, loc=(0.45, -2.88, 1.56), size=0.22)

    make_obj("MTVR_Chassis", bm_t, mats, parent=root)

    # Crisp USMC Hood Stencils ("USMC 592506") & White "T" Generator Markings (ref2 & ref3!)
    for s in (-1, 1):
        bm_us = bmesh.new()
        uv_us = bm_us.loops.layers.uv.new("UVMap")
        ux = s * 0.96
        pts = [(ux, 3.15, 2.04), (ux, 4.15, 2.04), (ux, 4.15, 2.28), (ux, 3.15, 2.28)] if s > 0 else [(ux, 4.15, 2.04), (ux, 3.15, 2.04), (ux, 3.15, 2.28), (ux, 4.15, 2.28)]
        f = bm_us.faces.new([bm_us.verts.new(p) for p in pts])
        f.material_index = 0
        for loop, uvp in zip(f.loops, [(0, 0), (1, 0), (1, 1), (0, 1)]):
            loop[uv_us].uv = uvp
        ou = make_obj(f"MTVR_USMC_Stencil_{'R' if s > 0 else 'L'}", bm_us, [m_usmc_dec], parent=root)
        ou.visible_shadow = False

        # White "T" stencil centered cleanly on solid rear panel door (ZERO collision with fan shroud!)
        bm_tm = bmesh.new()
        uv_tm = bm_tm.loops.layers.uv.new("UVMap")
        tx = s * 0.98
        tpts = [(tx, -2.06, 2.86), (tx, -1.78, 2.86), (tx, -1.78, 3.14), (tx, -2.06, 3.14)] if s > 0 else [(tx, -1.78, 2.86), (tx, -2.06, 2.86), (tx, -2.06, 3.14), (tx, -1.78, 3.14)]
        ft = bm_tm.faces.new([bm_tm.verts.new(p) for p in tpts])
        ft.material_index = 0
        for loop, uvp in zip(ft.loops, [(0, 0), (1, 0), (1, 1), (0, 1)]):
            loop[uv_tm].uv = uvp
        ot = make_obj(f"PEG_T_Stencil_{'R' if s > 0 else 'L'}", bm_tm, [m_t_dec], parent=root)
        ot.visible_shadow = False

    # Opening Cab Doors (Door_L & Door_R — West Coast mirror brackets anchored cleanly to OUTER front door frame!)
    doors = {}
    for s, side in ((-1, "L"), (1, "R")):
        dp = make_empty(f"Door_{side}", parent=root, loc=(s * 1.14, 2.82, 2.22), size=0.22)
        bm_d = bmesh.new()
        uv_d = bm_d.loops.layers.uv.new("UVMap")
        append_box(bm_d, uv_d, (0.0, -0.62, -0.38), (0.09, 1.24, 0.78), bevel=0.02, mat_idx=0)
        append_box(bm_d, uv_d, (0.0, -0.62,  0.74), (0.08, 1.24, 0.09), bevel=0.015, mat_idx=0)
        append_box(bm_d, uv_d, (0.0, -0.04,  0.36), (0.08, 0.09, 0.78), bevel=0.015, mat_idx=0)
        append_box(bm_d, uv_d, (0.0, -1.20,  0.36), (0.08, 0.09, 0.78), bevel=0.015, mat_idx=0)
        append_box(bm_d, uv_d, (0.0, -0.62,  0.36), (0.04, 1.08, 0.68), mat_idx=6)
        for hz in (-0.12, -0.58):
            append_box(bm_d, uv_d, (s * 0.055, -0.05, hz), (0.04, 0.08, 0.09), mat_idx=3)
        append_box(bm_d, uv_d, (s * 0.055, -1.04, -0.10), (0.03, 0.14, 0.06), mat_idx=3)
        append_box(bm_d, uv_d, (-s * 0.07, -0.62, -0.18), (0.06, 0.44, 0.07), bevel=0.015, mat_idx=3)
        # West Coast mirror brackets attached cleanly to OUTER front pillar of door (ZERO bars crossing window glass!)
        add_tube(bm_d, uv_d, (s * 0.04, -0.05, 0.68), (s * 0.34, -0.14, 0.68), 0.016, 0.016, seg=8, mat_idx=3)
        add_tube(bm_d, uv_d, (s * 0.04, -0.05, 0.06), (s * 0.34, -0.14, 0.06), 0.016, 0.016, seg=8, mat_idx=3)
        append_box(bm_d, uv_d, (s * 0.34, -0.14, 0.37), (0.055, 0.18, 0.52), bevel=0.015, mat_idx=3)
        append_box(bm_d, uv_d, (s * 0.34, -0.23, 0.37), (0.042, 0.015, 0.46), mat_idx=5)
        make_obj(f"Door_{side}_Mesh", bm_d, mats, parent=dp)
        doors[side] = dp

    build_little_marine("Crew_Driver",    root, (-0.54, 1.98, 2.02), (0, 0, 0), mats)
    build_little_marine("Crew_Passenger", root, ( 0.54, 1.98, 2.02), (0, 0, 0), mats)

    # 6 Heavy MTVR 16.00R20 Michelin XZL Off-Road Wheels (r = 0.64 m, ground contact Z = 0.0!)
    for w_name, wx, wy in [
        ("Wheel_FL", -1.04,  3.35), ("Wheel_FR",  1.04,  3.35),
        ("Wheel_ML", -1.04, -0.55), ("Wheel_MR",  1.04, -0.55),
        ("Wheel_RL", -1.04, -2.00), ("Wheel_RR",  1.04, -2.00),
    ]:
        wp = make_empty(w_name, parent=root, loc=(wx, wy, 0.64), size=0.25)
        bm_w = bmesh.new()
        uv_w = bm_w.loops.layers.uv.new("UVMap")
        build_michelin_xzl_wheel(bm_w, uv_w, 0.64, 0.42, mat_tire=4, mat_rim=2, mat_dark=3)
        make_obj(f"{w_name}_Mesh", bm_w, mats, parent=wp)

    # ==========================================================================
    # PART 2: TOWED AN/TPS-80 G/ATOR IMP RADAR TRAILER (AAA MECHANICAL REBUILD!)
    # ==========================================================================
    trailer_piv = make_empty("Trailer_Hitch_Pivot", parent=root, loc=(0.0, -3.15, 0.94), size=0.35)
    bm_tr = bmesh.new()
    uv_tr = bm_tr.loops.layers.uv.new("UVMap")

    # Reinforced A-Frame Drawbar + Pintle Lunette + Hand-Crank Jockey Wheel + Coiled Umbilical Hoses (ref2 & ref4!)
    add_tube(bm_tr, uv_tr, (0.0, 0.0, 0.0), (-0.78, -1.45, -0.04), 0.072, 0.072, seg=10, mat_idx=2)
    add_tube(bm_tr, uv_tr, (0.0, 0.0, 0.0), ( 0.78, -1.45, -0.04), 0.072, 0.072, seg=10, mat_idx=2)
    append_box(bm_tr, uv_tr, (0.0, -0.78, -0.02), (0.86, 0.14, 0.10), mat_idx=2)  # A-frame cross-gusset!
    # Hand-crank jockey/landing wheel tucked cleanly UP inside A-frame drawbar for transit (ref2!)
    add_tube(bm_tr, uv_tr, (0.0, -0.45, 0.22), (0.0, -0.45, -0.10), 0.045, 0.040, seg=10, mat_idx=3)
    add_tube(bm_tr, uv_tr, (-0.05, -0.45, -0.14), (0.05, -0.45, -0.14), 0.09, 0.09, seg=12, mat_idx=4)
    # Safety chains & coiled power/air hoses from pintle to trailer front
    for sx in (-1, 1):
        add_tube(bm_tr, uv_tr, (sx * 0.18, 0.08, -0.08), (sx * 0.36, -1.35, 0.15), 0.024, 0.024, seg=8, mat_idx=3)

    # Main IMP Trailer Deck Chassis + Contoured Sheet-Metal Wheel Fenders + Detailed Rear Taillight Fascia (ref1!)
    append_box(bm_tr, uv_tr, (0.0, -3.30, 0.06), (2.28, 3.92, 0.34), bevel=0.03, mat_idx=2)
    add_tube(bm_tr, uv_tr, (-1.00, -3.65, -0.38), (1.00, -3.65, -0.38), 0.115, 0.115, seg=12, mat_idx=3)
    for sx in (-1, 1):
        # Contoured trapezoidal wheel fenders wrapping around trailer tires (ref1!)
        append_box(bm_tr, uv_tr, (sx * 1.12, -3.65, 0.34), (0.48, 0.96, 0.07), bevel=0.015, mat_idx=2)
        append_box(bm_tr, uv_tr, (sx * 1.12, -2.98, 0.14), (0.48, 0.56, 0.07), (math.radians(-38), 0, 0), bevel=0.015, mat_idx=2)
        append_box(bm_tr, uv_tr, (sx * 1.12, -4.32, 0.14), (0.48, 0.56, 0.07), (math.radians(38), 0, 0), bevel=0.015, mat_idx=2)
        append_box(bm_tr, uv_tr, (sx * 1.36, -3.65, 0.34), (0.03, 0.10, 0.05), mat_idx=9)  # fender marker light!
        # Rear fascia: armored recessed taillight brush-guard housing + dual lamps + D-ring recovery shackles (ref1!)
        append_box(bm_tr, uv_tr, (sx * 0.68, -5.28, 0.10), (0.40, 0.08, 0.18), bevel=0.015, mat_idx=3)
        add_tube(bm_tr, uv_tr, (sx * 0.78, -5.30, 0.10), (sx * 0.78, -5.33, 0.10), 0.058, 0.058, seg=14, mat_idx=9)
        add_tube(bm_tr, uv_tr, (sx * 0.58, -5.30, 0.10), (sx * 0.58, -5.33, 0.10), 0.048, 0.048, seg=12, mat_idx=8)
        append_box(bm_tr, uv_tr, (sx * 0.96, -5.28, -0.02), (0.09, 0.14, 0.18), bevel=0.02, mat_idx=3)
    # 3 Central Red ICC Marker Lights + Lower License/Bumper Plate Bracket (ref1!)
    for mx in (-0.14, 0.0, 0.14):
        add_tube(bm_tr, uv_tr, (mx, -5.26, 0.02), (mx, -5.30, 0.02), 0.032, 0.032, seg=10, mat_idx=9)
    append_box(bm_tr, uv_tr, (0.0, -5.26, -0.20), (1.12, 0.06, 0.24), bevel=0.015, mat_idx=2)

    # Detailed Forward Power/Electronics Cabinet (PEC) with Recessed Doors, Louvers, Receptacles & Tubular Stowage A-Frame (ref1, ref2, ref4!)
    append_box(bm_tr, uv_tr, (0.0, -1.94, 0.82), (1.78, 1.16, 1.18), bevel=0.035, mat_idx=2)
    append_box(bm_tr, uv_tr, (0.0, -1.35, 0.82), (1.48, 0.06, 0.96), bevel=0.015, mat_idx=3)  # recessed front panel
    for sx in (-1, 1):
        append_box(bm_tr, uv_tr, (sx * 0.90, -1.94, 0.82), (0.05, 0.88, 0.86), bevel=0.015, mat_idx=3)  # recessed side doors
        # Forward tubular radar-stowage support A-frame above PEC (ref2 & ref4!)
        add_tube(bm_tr, uv_tr, (sx * 0.82, -1.42, 1.38), (sx * 0.72, -1.94, 1.74), 0.034, 0.034, seg=8, mat_idx=2)
        add_tube(bm_tr, uv_tr, (sx * 0.82, -2.46, 1.38), (sx * 0.72, -1.94, 1.74), 0.034, 0.034, seg=8, mat_idx=2)
    add_tube(bm_tr, uv_tr, (-0.74, -1.94, 1.74), (0.74, -1.94, 1.74), 0.038, 0.038, seg=8, mat_idx=2)

    # Shrouded CARC Dark-Olive Slew-Ring Turntable Pedestal (NO bright silver cylinder! ref4)
    add_tube(bm_tr, uv_tr, (0.0, -3.85, 0.22), (0.0, -3.85, 0.46), 0.84, 0.82, seg=24, mat_idx=2)
    add_tube(bm_tr, uv_tr, (0.0, -3.85, 0.46), (0.0, -3.85, 0.54), 0.86, 0.86, seg=24, mat_idx=3)
    make_obj("GATOR_Trailer", bm_tr, mats, parent=trailer_piv)

    # 2 Heavy Off-Road Michelin XZL Trailer Wheels (r = 0.56 m, ground contact Z = 0.0!)
    for side, wx in (("L", -1.04), ("R", 1.04)):
        twp = make_empty(f"Wheel_Trailer_{side}", parent=trailer_piv, loc=(wx, -3.65, -0.38), size=0.22)
        bm_tw = bmesh.new()
        uv_tw = bm_tw.loops.layers.uv.new("UVMap")
        build_michelin_xzl_wheel(bm_tw, uv_tw, 0.56, 0.38, mat_tire=4, mat_rim=2, mat_dark=3)
        make_obj(f"Wheel_Trailer_{side}_Mesh", bm_tw, mats, parent=twp)

    # 4 HEAVY BOX-SECTION HYDRAULIC OUTRIGGER JACKS WITH PYRAMIDAL FOOTPADS (ref4 — folds tightly at ~52 deg when stowed!)
    outriggers = []
    for o_name, ox, oy in [
        ("Outrigger_FL", -1.16, -2.55), ("Outrigger_FR",  1.16, -2.55),
        ("Outrigger_RL", -1.16, -4.95), ("Outrigger_RR",  1.16, -4.95),
    ]:
        op = make_empty(o_name, parent=trailer_piv, loc=(ox, oy, 0.04), size=0.18)
        bm_o = bmesh.new()
        uv_o = bm_o.loops.layers.uv.new("UVMap")
        # Heavy square box-section outer jack housing + telescoping chrome steel inner leg + webbed pyramidal footpad (ref4!)
        append_box(bm_o, uv_o, (0.0, 0.0, -0.18), (0.18, 0.18, 0.68), bevel=0.015, mat_idx=2)
        add_tube(bm_o, uv_o, (0.0, 0.0, -0.50), (0.0, 0.0, -0.84), 0.062, 0.058, seg=12, mat_idx=5)   # chrome hydraulic ram!
        add_tube(bm_o, uv_o, (0.0, 0.0, -0.82), (0.0, 0.0, -0.96), 0.10, 0.34, seg=4, mat_idx=3)      # pyramidal conical footpad!
        append_box(bm_o, uv_o, (0.0, 0.0, -0.97), (0.50, 0.50, 0.04), bevel=0.01, mat_idx=3)          # wide ground baseplate!
        make_obj(f"{o_name}_Mesh", bm_o, mats, parent=op)
        outriggers.append((o_name, op))

    # ==========================================================================
    # PART 3: 360-DEG ROTATING CRADLE (Radar_Azimuth_Pivot) + HYDRAULIC AESA ARRAY (Radar_Elevation_Pivot)!
    # ==========================================================================
    az_piv = make_empty("Radar_Azimuth_Pivot", parent=trailer_piv, loc=(0.0, -3.85, 0.54), size=0.40)
    bm_az = bmesh.new()
    uv_az = bm_az.loops.layers.uv.new("UVMap")
    # Heavy Framed Turntable Cradle + Rear Counterweight Equipment Frame + Trunnion Brackets (ref1 & ref4!)
    append_box(bm_az, uv_az, (0.0, 0.0, 0.14), (1.96, 2.30, 0.28), bevel=0.03, mat_idx=0)
    append_box(bm_az, uv_az, (0.0, 0.85, 0.52), (1.76, 0.58, 0.52), bevel=0.03, mat_idx=0)  # rear counterweight equipment box!
    for sx in (-1, 1):
        append_box(bm_az, uv_az, (sx * 0.90, -0.25, 0.54), (0.20, 1.72, 0.56), bevel=0.025, mat_idx=2)  # heavy trunnion walls!
        add_tube(bm_az, uv_az, (sx * 0.82, -0.78, 0.72), (sx * 1.02, -0.78, 0.72), 0.11, 0.11, seg=14, mat_idx=3)  # trunnion pin!
    make_obj("GATOR_Turntable_Mesh", bm_az, mats, parent=az_piv)

    # Hydraulic Elevating AN/TPS-80 AESA Planar Array (0 deg = STOWED FLAT, +74 deg = DEPLOYED OPERATIONAL!)
    el_piv = make_empty("Radar_Elevation_Pivot", parent=az_piv, loc=(0.0, -0.78, 0.72), size=0.38)
    bm_el = bmesh.new()
    uv_el = bm_el.loops.layers.uv.new("UVMap")
    # Beveled Composite NATO-Camo Array Housing (4.38 m x 2.24 m x 0.42 m) + Rear Structural Ribs!
    append_box(bm_el, uv_el, (0.0, 1.95, 0.21), (2.24, 4.38, 0.42), bevel=0.045, mat_idx=0)
    # Matte Olive-Tan Dielectric AESA Phased-Array Radome Face (+Z face -> faces forward/up when raised +74 deg!)
    p_aesa = [
        (-1.08, -0.18, 0.43), ( 1.08, -0.18, 0.43),
        ( 1.08,  4.08, 0.43), (-1.08,  4.08, 0.43),
    ]
    fa = bm_el.faces.new([bm_el.verts.new(p) for p in p_aesa])
    fa.material_index = 1
    for loop, uvp in zip(fa.loops, [(0, 0), (1, 0), (1, 1), (0, 1)]):
        loop[uv_el].uv = uvp

    # Standoff Top-Mounted IFF Bar Antenna tucked compactly at top edge + Corner Whip Antennas (ref2, ref3, ref4!)
    append_box(bm_el, uv_el, (0.0, 4.34, 0.28), (2.16, 0.30, 0.18), bevel=0.025, mat_idx=2)
    for sx in (-1, 1):
        append_box(bm_el, uv_el, (sx * 0.76, 4.16, 0.26), (0.14, 0.16, 0.14), bevel=0.015, mat_idx=3)
        add_tube(bm_el, uv_el, (sx * 0.98, 4.34, 0.36), (sx * 0.98, 4.78, 0.36), 0.010, 0.005, seg=6, mat_idx=3)
        # Prominent Angled Cylindrical Cooling Blower / Heat-Exchanger Pods at Bottom Rear Corners (ref1 & ref4!)
        add_tube(bm_el, uv_el, (sx * 0.78, -0.32, 0.16), (sx * 0.86, 0.24, -0.12), 0.22, 0.19, seg=16, mat_idx=3)
        # TWIN SIDE-MOUNTED HYDRAULIC ACTUATORS + REAR A-FRAME SUPPORT STRUTS ANCHORED 100% INSIDE CRADLE (ZERO floating rod!)
        add_tube(bm_el, uv_el, (sx * 0.96, 0.12, -0.52), (sx * 0.96, 1.48, -0.26), 0.068, 0.064, seg=12, mat_idx=2)  # outer cyl anchored in cradle!
        add_tube(bm_el, uv_el, (sx * 0.96, 1.44, -0.27), (sx * 0.96, 2.70, -0.02), 0.044, 0.042, seg=10, mat_idx=5)  # chrome rod!
        add_tube(bm_el, uv_el, (sx * 0.82, 0.18, -0.58), (sx * 0.82, 2.85,  0.00), 0.040, 0.036, seg=10, mat_idx=3)  # secondary brace anchored in cradle!
    # Rear cooling manifold box & CARC olive structural frame ribs on array back (readable under studio light!)
    append_box(bm_el, uv_el, (0.0, -0.30, 0.16), (1.02, 0.26, 0.36), bevel=0.025, mat_idx=2)
    for ry in (0.65, 1.65, 2.65, 3.55):
        append_box(bm_el, uv_el, (0.0, ry, -0.01), (2.10, 0.08, 0.06), mat_idx=2)
    make_obj("GATOR_Array_Mesh", bm_el, mats, parent=el_piv)
    make_empty("Sensor_Radar_Origin", parent=el_piv, loc=(0.0, 2.00, 0.50), size=0.35)

    # ==========================================================================
    # PART 4: LOW-POLY FAR LOD (GATOR_Far ~24 tris)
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
    add_area("RimLight",  (14.0, -20.0, 12.0), (0.0, -3.5, 2.0), 22000, 12.0, 7.0, (0.95, 0.98, 1.0))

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
        # Retract telescoping ram (scale Z=0.55) & tuck tightly inward along chassis fender at ±48 deg (ref1 & ref2!)
        if stowed:
            op.scale = (1.0, 1.0, 0.52)
            op.rotation_euler = (math.radians(-48.0) if name.endswith(("FL", "FR")) else math.radians(48.0), 0.0, 0.0)
        else:
            op.scale = (1.0, 1.0, 1.0)
            op.rotation_euler = (0.0, 0.0, 0.0)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    rig = build_gator_system()
    root = rig["root"]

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

    # 2. Deployed Operational Front-Port 3/4 View (MTVR crowned hood, arched fenders, recessed grille + raised AESA face & IFF bar!)
    set_outriggers_stowed(rig, False)
    rig["az_piv"].rotation_euler = (0.0, 0.0, math.radians(-145.0))
    rig["el_piv"].rotation_euler = (math.radians(74.0), 0.0, 0.0)
    aim_cam(cam, (-12.5, 12.0, 3.8), (0.0, -1.5, 2.4), lens=42.0)
    render("gator_2_deployed_front_34.png")

    # 3. Deployed Aft-Starboard 3/4 Hero View (100% uncropped raised AESA, twin side hydraulic actuators + A-frame struts, pyramidal outriggers!)
    rig["az_piv"].rotation_euler = (0.0, 0.0, math.radians(-35.0))
    aim_cam(cam, (12.8, -15.8, 4.0), (0.0, -4.5, 2.9), lens=42.0)
    render("gator_3_deployed_aft_34.png")

    # 4. Cab Close-Up with Doors Swung Wide Outward, West Coast Mirrors, 3-Spoke Steering Wheel & Disembarkable Marines!
    rig["doors"]["L"].rotation_euler = (0.0, 0.0, math.radians(-74.0))
    rig["doors"]["R"].rotation_euler = (0.0, 0.0, math.radians(74.0))
    aim_cam(cam, (-4.8, 0.4, 2.5), (0.0, 2.2, 2.1), lens=44.0)
    render("gator_4_cab_doors_crew.png")

    print("ALL 4 AAA G/ATOR + MTVR STUDIO PREVIEWS RENDERED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
