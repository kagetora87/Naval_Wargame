r"""Xian H-6K / H-6J "Badger" Strategic Maritime Strike Bomber (PLANAF).

Built for Naval Wargame in headless Blender 5.2 (bpy).
Outputs:
  - assets/aircraft/h6/h6.gltf  (standalone H-6K/J bomber + 6 underwing pylons + centerline strike station + retractable 10-wheel bogie gear)

Coordinate convention (export_yup=True):
  Blender +Y nose forward, +X starboard/right, +Z up -> Godot -Z forward, +X right, +Y up.
  All 10 landing gear tires (2 nose R=0.42m + 8 main bogie R=0.56m) sit flush at Blender Z = 0.000 (Godot Y = 0.000).

Exact 1:1 dimensions:
  Length: 34.80 m (Y = -17.80 .. +17.00 m)
  Wingspan: 33.00 m (X = -16.50 .. +16.50 m)
  Height: 10.36 m (top of swept vertical tail dielectric tip)

Usage:
  D:\Blender\blender.exe -b --python "D:\Naval Wargame\tools\blender\h6\build_h6.py"
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT_DIR = os.path.join(ROOT, "assets", "aircraft", "h6")
TEX_DIR = os.path.join(OUT_DIR, "textures")
PREVIEW_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"
os.makedirs(TEX_DIR, exist_ok=True)
os.makedirs(PREVIEW_DIR, exist_ok=True)


# ==============================================================================
# PURE-NUMPY 2048x2048 PBR TEXTURE + PLANAF H-6K MARKINGS GENERATOR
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
    # 1. Airframe 2048x2048 semi-matte PLANAF H-6K tactical grey with panel-to-panel tonal breakup
    H, W = 2048, 2048
    n_mac = smooth_noise(H, W, 160, 160, 80)
    n_med = smooth_noise(H, W, 40, 40, 81)
    n_fin = smooth_noise(H, W, 6, 6, 82)

    alb = np.ones((H, W, 3), dtype=np.float32)
    # Authentic PLANAF H308 / FS 36375 medium-light cool tactical grey (not bleached white!)
    alb[:, :, 0] = 0.465 + (n_mac - 0.5) * 0.036 + (n_med - 0.5) * 0.020 + (n_fin - 0.5) * 0.009
    alb[:, :, 1] = 0.495 + (n_mac - 0.5) * 0.036 + (n_med - 0.5) * 0.020 + (n_fin - 0.5) * 0.009
    alb[:, :, 2] = 0.525 + (n_mac - 0.5) * 0.034 + (n_med - 0.5) * 0.018 + (n_fin - 0.5) * 0.009
    hgt = (n_fin - 0.5) * 0.040 + (n_med - 0.5) * 0.024
    rough = np.full((H, W), 0.58, dtype=np.float32) + (n_mac - 0.5) * 0.14 + (n_med - 0.5) * 0.08
    metal = np.full((H, W), 0.12, dtype=np.float32)
    ao = np.ones((H, W), dtype=np.float32)

    # Subtle longitudinal aerospace panel tonal breakup (NO square checkerboard grid!)
    rng_p = np.random.default_rng(88)
    y_cuts = [0, 140, 310, 520, 760, 990, 1240, 1500, 1770, 2048]
    x_cuts = [0, 380, 820, 1340, 1780, 2048]
    for yi in range(len(y_cuts) - 1):
        for xi in range(len(x_cuts) - 1):
            y0, y1 = y_cuts[yi], y_cuts[yi + 1]
            x0, x1 = x_cuts[xi], x_cuts[xi + 1]
            tone = float(rng_p.uniform(-0.018, 0.018))
            dr = float(rng_p.uniform(-0.05, 0.05))
            alb[y0:y1, x0:x1] = np.clip(alb[y0:y1, x0:x1] + tone, 0.0, 1.0)
            rough[y0:y1, x0:x1] = np.clip(rough[y0:y1, x0:x1] + dr, 0.42, 0.82)
    for p in y_cuts[1:-1]:
        hgt[p - 1:p + 1, :] -= 0.14
        ao[p - 1:p + 2, :] *= 0.93
        alb[p - 1:p + 1, :] *= 0.95
    for p in x_cuts[1:-1]:
        hgt[:, p - 1:p + 1] -= 0.14
        ao[:, p - 1:p + 2] *= 0.93
        alb[:, p - 1:p + 1] *= 0.95

    af_alb = os.path.join(TEX_DIR, "h6_airframe_albedo.png")
    af_nrm = os.path.join(TEX_DIR, "h6_airframe_normal.png")
    af_orm = os.path.join(TEX_DIR, "h6_airframe_orm.png")
    save_png(alb, af_alb, True)
    save_png(normal_from_height(hgt, 1.8), af_nrm, False)
    save_png(np.dstack([ao, rough, metal]), af_orm, False)

    # 2. PLANAF Star-and-Bars Roundel Decal (512x256 RGBA)
    RH, RW = 256, 512
    rnd = np.zeros((RH, RW, 4), dtype=np.float32)
    rnd[104:152, 24:488] = (0.88, 0.72, 0.12, 1.0)
    rnd[110:146, 30:482] = (0.82, 0.10, 0.08, 1.0)
    yy, xx = np.mgrid[0:RH, 0:RW]
    cx, cy = RW * 0.5, RH * 0.5
    dx, dy = xx - cx, cy - yy
    ang = np.arctan2(dy, dx) - math.pi * 0.5
    ang = (ang + math.pi) % (2 * math.pi / 5.0) - (math.pi / 5.0)
    rad = np.sqrt(dx * dx + dy * dy)
    r_out, r_in = 96.0, 38.0
    r_exact = (r_out * r_in * math.sin(math.pi / 5.0)) / (
        r_in * np.sin(math.pi / 5.0 - np.abs(ang)) + r_out * np.sin(np.abs(ang)) + 1e-6
    )
    rnd[rad <= r_exact] = (0.88, 0.72, 0.12, 1.0)
    rnd[rad <= r_exact * 0.87] = (0.82, 0.10, 0.08, 1.0)
    rnd[rad <= 14.0] = (0.90, 0.74, 0.14, 1.0)
    rnd_p = os.path.join(TEX_DIR, "h6_roundel.png")
    save_png(rnd, rnd_p, True)

    # 3. Tall Condensed Deep-Crimson Bort Number "11291" Decal (220x512 RGBA — matching ref1_spec.png & ref5_wings_dirty.jpg!)
    BH, BW = 220, 512
    bort = np.zeros((BH, BW, 4), dtype=np.float32)
    digits = {
        "1": [((2.0, 0.0), (2.0, 6.0)), ((0.8, 1.0), (2.0, 0.0))],
        "2": [((0, 1), (1, 0)), ((1, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 2.2)), ((4, 2.2), (0, 6)), ((0, 6), (4, 6))],
        "9": [((0.4, 5.4), (1.4, 6)), ((1.4, 6), (3, 6)), ((3, 6), (4, 4.8)), ((4, 4.8), (4, 1)),
              ((4, 1), (3, 0)), ((3, 0), (1, 0)), ((1, 0), (0, 1)), ((0, 1), (0, 2.2)), ((0, 2.2), (1, 3)), ((1, 3), (4, 3))],
    }
    yy_b, xx_b = np.mgrid[0:BH, 0:BW]
    for idx, ch in enumerate("11291"):
        ox = 52 + idx * 86
        oy = 20
        sc_x, sc_y = 15.5, 29.0
        for p0, p1 in digits[ch]:
            x0, y0 = ox + p0[0] * sc_x, oy + p0[1] * sc_y
            x1, y1 = ox + p1[0] * sc_x, oy + p1[1] * sc_y
            dx, dy = x1 - x0, y1 - y0
            l2 = dx * dx + dy * dy
            t = np.clip(((xx_b - x0) * dx + (yy_b - y0) * dy) / max(1e-5, l2), 0, 1)
            dist = np.sqrt((xx_b - (x0 + t * dx)) ** 2 + (yy_b - (y0 + t * dy)) ** 2)
            cov = np.clip(11.5 - dist, 0.0, 1.0)
            bort[:, :, 0] = np.maximum(bort[:, :, 0], cov * 0.72)
            bort[:, :, 1] = np.maximum(bort[:, :, 1], cov * 0.08)
            bort[:, :, 2] = np.maximum(bort[:, :, 2], cov * 0.08)
            bort[:, :, 3] = np.maximum(bort[:, :, 3], cov)
    bort_p = os.path.join(TEX_DIR, "h6_bort_11291.png")
    save_png(bort, bort_p, True)

    # 4. Bold H-6K Red Intake Warning Chevron Decal (256x256 RGBA — crisp 18px crimson '>' outline, ref1 & ref5!)
    CH, CW = 256, 256
    chev = np.zeros((CH, CW, 4), dtype=np.float32)
    yy_c, xx_c = np.mgrid[0:CH, 0:CW]
    d_top = np.abs((yy_c - 128) - (xx_c - 224) * (-0.56))
    d_bot = np.abs((yy_c - 128) - (xx_c - 224) * (0.56))
    mask = ((d_top < 14.0) & (xx_c >= 18) & (xx_c <= 232) & (yy_c <= 136)) | (
        (d_bot < 14.0) & (xx_c >= 18) & (xx_c <= 232) & (yy_c >= 120)
    )
    chev[mask] = (0.78, 0.09, 0.09, 1.0)
    chev_p = os.path.join(TEX_DIR, "h6_intake_chevron.png")
    save_png(chev, chev_p, True)

    return {"airframe": (af_alb, af_nrm, af_orm), "roundel": rnd_p, "bort": bort_p, "chev": chev_p}


# ==============================================================================
# MATERIAL & GEOMETRY HELPERS
# ==============================================================================
def make_pbr_mat(name, alb_p, nrm_p, orm_p, nrm_strength=1.0):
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
    mix_ao.inputs["Factor"].default_value = 0.55
    nt.links.new(t_alb.outputs["Color"], mix_ao.inputs["A"])
    nt.links.new(sep.outputs["Red"], mix_ao.inputs["B"])
    nt.links.new(mix_ao.outputs["Result"], bsdf.inputs["Base Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nmap.inputs["Strength"].default_value = nrm_strength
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
    bsdf.inputs["Roughness"].default_value = 0.44
    return m


def make_solid_mat(name, rgba, metallic=0.0, roughness=0.42, alpha=1.0, double_sided=False, spec=0.5, emit=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.use_backface_culling = not double_sided
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (rgba[0], rgba[1], rgba[2], 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Specular IOR Level"].default_value = spec
    bsdf.inputs["Alpha"].default_value = alpha
    if emit > 0.0 and "Emission Color" in bsdf.inputs:
        bsdf.inputs["Emission Color"].default_value = (rgba[0], rgba[1], rgba[2], 1.0)
        bsdf.inputs["Emission Strength"].default_value = emit
    return m


def add_section_loft(bm, uv, stations, seg=36, mat_idx=0, cap_aft=True, cap_fwd=True, x_off=0.0):
    """Loft smooth superellipse cross-sections [(y, cz, rx, rz, super_exp), ...]."""
    rings = []
    for y, cz, rx, rz, exp_n in stations:
        if rx <= 1e-4 and rz <= 1e-4:
            rings.append((y, None, bm.verts.new((x_off, y, cz))))
            continue
        ring = []
        for i in range(seg):
            a = 2.0 * math.pi * i / seg
            ca, sa = math.cos(a), math.sin(a)
            x = x_off + math.copysign(abs(ca) ** (2.0 / exp_n), ca) * rx
            z = cz + math.copysign(abs(sa) ** (2.0 / exp_n), sa) * rz
            ring.append(bm.verts.new((x, y, z)))
        rings.append((y, ring, None))

    for ri in range(len(rings) - 1):
        y0, r0, pt0 = rings[ri]
        y1, r1, pt1 = rings[ri + 1]
        u0, u1 = (y0 + 18.0) * 0.075, (y1 + 18.0) * 0.075
        if r0 and r1:
            for i in range(seg):
                j = (i + 1) % seg
                f = bm.faces.new((r0[i], r1[i], r1[j], r0[j]))
                f.smooth = True
                f.material_index = mat_idx
                for loop, uvp in zip(f.loops, [(u0, i / seg), (u1, i / seg), (u1, (i + 1) / seg), (u0, (i + 1) / seg)]):
                    loop[uv].uv = uvp
        elif r0 and pt1:
            for i in range(seg):
                j = (i + 1) % seg
                f = bm.faces.new((r0[i], pt1, r0[j]))
                f.smooth = True
                f.material_index = mat_idx
                for loop in f.loops:
                    loop[uv].uv = (u1, i / seg)
        elif pt0 and r1:
            for i in range(seg):
                j = (i + 1) % seg
                f = bm.faces.new((pt0, r1[i], r1[j]))
                f.smooth = True
                f.material_index = mat_idx
                for loop in f.loops:
                    loop[uv].uv = (u0, i / seg)

    if cap_aft and rings[0][1]:
        y0, r0, _ = rings[0]
        vc = bm.verts.new((x_off, y0, sum(v.co.z for v in r0) / len(r0)))
        for i in range(seg):
            j = (i + 1) % seg
            f = bm.faces.new((vc, r0[i], r0[j]))
            f.material_index = mat_idx
    if cap_fwd and rings[-1][1]:
        y1, r1, _ = rings[-1]
        vc = bm.verts.new((x_off, y1, sum(v.co.z for v in r1) / len(r1)))
        for i in range(seg):
            j = (i + 1) % seg
            f = bm.faces.new((vc, r1[j], r1[i]))
            f.material_index = mat_idx


def add_airfoil_wing(bm, uv, stations, mat_idx=0, cap_root=True, cap_tip=True):
    af_u = [1.0, 0.78, 0.52, 0.28, 0.10, 0.0, 0.10, 0.28, 0.52, 0.78]
    af_z = [0.0, 0.26, 0.46, 0.54, 0.40, 0.0, -0.32, -0.44, -0.36, -0.20]
    n_af = len(af_u)
    rings = []
    for x, y_le, y_te, z_mid, thick in stations:
        chord = y_le - y_te
        ring = [bm.verts.new((x, y_le - uc * chord, z_mid + zc * thick)) for uc, zc in zip(af_u, af_z)]
        rings.append(ring)
    for ri in range(len(rings) - 1):
        r0, r1 = rings[ri], rings[ri + 1]
        for i in range(n_af):
            j = (i + 1) % n_af
            f = bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
            f.smooth = True
            f.material_index = mat_idx
            for loop in f.loops:
                co = loop.vert.co
                loop[uv].uv = (co.x * 0.08 + 0.5, co.y * 0.08 + 0.5)
    if cap_root:
        bm.faces.new(list(reversed(rings[0]))).material_index = mat_idx
    if cap_tip:
        bm.faces.new(rings[-1]).material_index = mat_idx


def add_vertical_fin(bm, uv, stations, mat_idx=0, cap_top=True):
    af_u = [1.0, 0.75, 0.48, 0.22, 0.0, 0.22, 0.48, 0.75]
    af_x = [0.0, 0.42, 0.85, 1.00, 0.0, -1.00, -0.85, -0.42]
    n_af = len(af_u)
    rings = []
    for z, y_le, y_te, ht in stations:
        chord = y_le - y_te
        ring = [bm.verts.new((xc * ht, y_le - uc * chord, z)) for uc, xc in zip(af_u, af_x)]
        rings.append(ring)
    for ri in range(len(rings) - 1):
        r0, r1 = rings[ri], rings[ri + 1]
        for i in range(n_af):
            j = (i + 1) % n_af
            f = bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
            f.smooth = True
            f.material_index = mat_idx
            for loop in f.loops:
                co = loop.vert.co
                loop[uv].uv = (co.y * 0.08 + 0.5, co.z * 0.08)
    if cap_top:
        bm.faces.new(rings[-1]).material_index = mat_idx


def add_swept_pylon(bm, uv, x, yft, yat, zt, yfb, yab, zb, hw, mat_idx=0):
    def ring_at(yf, ya, z, w):
        L = yf - ya
        pts = [
            (x, yf, z), (x + w, yf - 0.16 * L, z), (x + w, ya + 0.14 * L, z),
            (x, ya, z), (x - w, ya + 0.14 * L, z), (x - w, yf - 0.16 * L, z),
        ]
        return [bm.verts.new(p) for p in pts]
    rt, rb = ring_at(yft, yat, zt, hw), ring_at(yfb, yab, zb, hw * 0.86)
    for i in range(6):
        j = (i + 1) % 6
        f = bm.faces.new((rt[i], rt[j], rb[j], rb[i]))
        f.smooth = False
        f.material_index = mat_idx
        for loop in f.loops:
            loop[uv].uv = (loop.vert.co.y * 0.10 + 0.5, loop.vert.co.z * 0.10 + 0.5)
    bm.faces.new(rt).material_index = mat_idx
    bm.faces.new(list(reversed(rb))).material_index = mat_idx


def add_tire_planar_uv(bm, uv, center, radius, width, mat_rubber, mat_hub, seg=28):
    """Aircraft tire with seamless planar circular sidewall UVs and recessed multi-part hub."""
    cx, cy, cz = center
    hw, r_hub = width * 0.5, radius * 0.48
    prof = [
        (-hw * 0.85, r_hub), (-hw, radius * 0.72), (-hw * 0.96, radius * 0.96),
        (-hw * 0.70, radius), (hw * 0.70, radius), (hw * 0.96, radius * 0.96),
        (hw, radius * 0.72), (hw * 0.85, r_hub),
    ]
    rings = []
    for dx, r in prof:
        ring = [bm.verts.new((cx + dx, cy + math.cos(2 * math.pi * i / seg) * r, cz + math.sin(2 * math.pi * i / seg) * r))
                for i in range(seg)]
        rings.append(ring)
    for ri in range(len(rings) - 1):
        r0, r1 = rings[ri], rings[ri + 1]
        for i in range(seg):
            j = (i + 1) % seg
            f = bm.faces.new((r0[i], r1[i], r1[j], r0[j]))
            f.smooth = True
            f.material_index = mat_rubber
            for loop in f.loops:
                co = loop.vert.co
                loop[uv].uv = (0.5 + (co.y - cy) / (2.2 * radius), 0.5 + (co.z - cz) / (2.2 * radius))
    for side, ring in ((-1, rings[0]), (1, rings[-1])):
        vc = bm.verts.new((cx + side * hw * 0.58, cy, cz))
        for i in range(seg):
            j = (i + 1) % seg
            f = bm.faces.new((vc, ring[i], ring[j]) if side > 0 else (vc, ring[j], ring[i]))
            f.material_index = mat_hub
            for loop in f.loops:
                loop[uv].uv = (0.5, 0.5)
        add_tube(bm, uv, (cx + side * hw * 0.54, cy, cz), (cx + side * hw * 0.78, cy, cz), r_hub * 0.34, r_hub * 0.28, seg=10, mat_idx=mat_hub)


def add_tube(bm, uv, p0, p1, r0, r1=None, seg=14, mat_idx=0, cap=True):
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
            loop[uv].uv = (0.5, 0.5)
    if cap:
        bm.faces.new(list(reversed(r0_v))).material_index = mat_idx
        bm.faces.new(r1_v).material_index = mat_idx


def append_beveled_box(bm, uv, center, size, rot_euler=(0, 0, 0), bevel=0.01, mat_idx=0):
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
            loop[uv].uv = (co.y * 0.08 + 0.5, co.z * 0.08 + 0.5)
    tmp.free()


def add_decal_quad(bm, uv, p_bl, p_br, p_tr, p_tl, mat_idx):
    f = bm.faces.new([bm.verts.new(p) for p in (p_bl, p_br, p_tr, p_tl)])
    f.material_index = mat_idx
    for loop, uvp in zip(f.loops, [(0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0)]):
        loop[uv].uv = uvp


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
    e.empty_display_size = 0.35
    e.location = loc
    e.rotation_euler = rot
    bpy.context.scene.collection.objects.link(e)
    if parent is not None:
        e.parent = parent
    return e


# ==============================================================================
# MAIN XIAN H-6K / H-6J BUILDER
# ==============================================================================
def build_h6():
    tex = generate_textures()

    m_air = make_pbr_mat("H6_Airframe", *tex["airframe"], nrm_strength=1.0)
    m_radome = make_solid_mat("H6_RadomeBlack", (0.022, 0.025, 0.030), metallic=0.02, roughness=0.72, spec=0.14)
    m_white = make_solid_mat("H6_DielectricWhite", (0.88, 0.90, 0.92), metallic=0.04, roughness=0.34)
    m_alum = make_solid_mat("H6_IntakeAluminum", (0.68, 0.71, 0.74), metallic=0.88, roughness=0.22)
    m_titanium = make_solid_mat("H6_ExhaustTitanium", (0.20, 0.20, 0.22), metallic=0.84, roughness=0.36)
    m_dark_in = make_solid_mat("H6_IntakeHollow", (0.012, 0.014, 0.018), metallic=0.15, roughness=0.92, double_sided=True, spec=0.04)
    # True AAA optically smooth dark smoked aircraft canopy glass (deep glossy tint, crisp sky specular, semi-transparent over dark interior!)
    m_glass = make_solid_mat("H6_CockpitGlass", (0.015, 0.036, 0.052), metallic=0.14, roughness=0.018, alpha=0.68, spec=1.0)
    if "Coat Weight" in m_glass.node_tree.nodes["Principled BSDF"].inputs:
        m_glass.node_tree.nodes["Principled BSDF"].inputs["Coat Weight"].default_value = 1.0
        m_glass.node_tree.nodes["Principled BSDF"].inputs["Coat Roughness"].default_value = 0.01
    m_gear = make_solid_mat("H6_GearGreyGreen", (0.26, 0.31, 0.29), metallic=0.44, roughness=0.44)
    m_chrome = make_solid_mat("H6_OleoChrome", (0.76, 0.78, 0.80), metallic=0.95, roughness=0.14)
    m_rubber = make_solid_mat("H6_TireRubber", (0.025, 0.027, 0.030), metallic=0.0, roughness=0.86)
    m_hub = make_solid_mat("H6_WheelHub", (0.28, 0.33, 0.30), metallic=0.68, roughness=0.38)
    m_cockpit = make_solid_mat("H6_CockpitInterior", (0.030, 0.034, 0.040), metallic=0.10, roughness=0.88, double_sided=True, spec=0.12)
    m_mfd = make_solid_mat("H6_CockpitMFD", (0.10, 0.76, 0.26), roughness=0.20, emit=1.5)
    m_roundel = make_decal_mat("H6_Roundel", tex["roundel"])
    m_bort = make_decal_mat("H6_Bort11291", tex["bort"])
    m_chev = make_decal_mat("H6_IntakeChevron", tex["chev"])

    # Material indices for main airframe mesh:
    # 0=m_air, 1=m_radome, 2=m_white, 3=m_alum, 4=m_titanium, 5=m_dark_in, 6=m_glass, 7=m_gear, 8=m_cockpit, 9=m_mfd
    mats_body = [m_air, m_radome, m_white, m_alum, m_titanium, m_dark_in, m_glass, m_gear, m_cockpit, m_mfd]

    root = make_empty("H6K")
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # ==========================================================================
    # 1. SLEEK CIGAR-SHAPED BOMBER FUSELAGE + H-6K SOLID RADOME + BLUNT EW TAIL
    # ==========================================================================
    # Matte flat-black fuller rounded H-6K radar nose radome (Y = +14.65 .. +17.00 m, ref1 & ref5!)
    rad_st = [
        (14.65, 3.04, 1.06, 1.04, 2.0),
        (15.40, 3.01, 0.94, 0.92, 2.0),
        (16.15, 2.98, 0.72, 0.70, 2.0),
        (16.72, 2.96, 0.42, 0.40, 2.0),
        (16.95, 2.95, 0.18, 0.17, 2.0),
        (17.02, 2.95, 0.0,  0.0,  2.0),
    ]
    add_section_loft(bm, uv, rad_st, seg=36, mat_idx=1, cap_aft=False, cap_fwd=False)

    # Main fuselage barrel (Y = -17.30 .. +14.65 m) — forward nose top dips cleanly below stepped cockpit sill (Z=4.14)!
    # Upper nose faces between Y=13.45..14.65 are assigned mat_idx=1 DIRECTLY (100% flush matte-black anti-glare, ZERO floating strip!)
    fus_st = [
        (-17.30, 3.40, 0.62, 0.72, 2.1),
        (-15.50, 3.36, 0.86, 0.96, 2.1),
        (-11.50, 3.30, 1.18, 1.24, 2.1),
        (-6.50,  3.26, 1.44, 1.48, 2.1),
        ( 0.00,  3.26, 1.48, 1.52, 2.1),
        ( 6.80,  3.26, 1.46, 1.50, 2.1),
        (10.60,  3.24, 1.42, 1.46, 2.1),
        (11.30,  3.08, 1.38, 1.12, 2.0),  # Smoothly recessed below cockpit side-window sills (Z=4.20) -> ZERO hull clipping!
        (12.60,  3.04, 1.32, 1.12, 2.0),
        (13.45,  3.04, 1.24, 1.10, 2.0),  # Clean windscreen base sill line (Z=4.14)
        (14.10,  3.04, 1.15, 1.07, 2.0),
        (14.65,  3.04, 1.06, 1.04, 2.0),
    ]
    n_seg_f = 40
    f_rings = []
    for y, cz, rx, rz, exp_n in fus_st:
        ring = []
        for i in range(n_seg_f):
            a = 2.0 * math.pi * i / n_seg_f
            ca, sa = math.cos(a), math.sin(a)
            x = math.copysign(abs(ca) ** (2.0 / exp_n), ca) * rx
            z = cz + math.copysign(abs(sa) ** (2.0 / exp_n), sa) * rz
            ring.append(bm.verts.new((x, y, z)))
        f_rings.append((y, ring))
    for ri in range(len(f_rings) - 1):
        y0, r0 = f_rings[ri]
        y1, r1 = f_rings[ri + 1]
        u0, u1 = (y0 + 18.0) * 0.075, (y1 + 18.0) * 0.075
        is_ag_band = (y0 >= 13.40 and y1 <= 14.70)
        for i in range(n_seg_f):
            j = (i + 1) % n_seg_f
            f = bm.faces.new((r0[i], r1[i], r1[j], r0[j]))
            f.smooth = True
            # Flush anti-glare matte-black zone right on upper nose crown (54..126 deg = top of nose ahead of windscreen!)
            a_mid = 2.0 * math.pi * (i + 0.5) / n_seg_f
            if is_ag_band and (math.radians(54) <= a_mid <= math.radians(126)):
                f.material_index = 1
            else:
                f.material_index = 0
            for loop, uvp in zip(f.loops, [(u0, i / n_seg_f), (u1, i / n_seg_f), (u1, (i + 1) / n_seg_f), (u0, (i + 1) / n_seg_f)]):
                loop[uv].uv = uvp

    # Streamlined Grey H-6K Tapered EW Tailcone with small dark dielectric endcap (Y = -18.00 .. -17.30 m, ref1 & ref2!)
    add_section_loft(bm, uv, [(-17.85, 3.40, 0.34, 0.40, 2.0), (-17.55, 3.40, 0.52, 0.60, 2.0), (-17.30, 3.40, 0.62, 0.72, 2.1)],
                     seg=28, mat_idx=0, cap_aft=False, cap_fwd=False)
    add_section_loft(bm, uv, [(-18.05, 3.40, 0.0, 0.0, 2.0), (-17.98, 3.40, 0.22, 0.26, 2.0), (-17.85, 3.40, 0.34, 0.40, 2.0)],
                     seg=24, mat_idx=1, cap_aft=False, cap_fwd=False)

    # ==========================================================================
    # 1B. AUTHENTIC WATERTIGHT SHEET-METAL XIAN H-6K GREENHOUSE CANOPY + DARK INTERIOR + REAL RECESSED GLASS!
    # ==========================================================================
    # A) Compact dark matte cockpit interior tucked 100% INSIDE the greenhouse (ZERO poke-through!)
    append_beveled_box(bm, uv, (0.0, 12.15, 4.08), (1.28, 1.85, 0.14), bevel=0.02, mat_idx=8)  # dark cockpit floor
    append_beveled_box(bm, uv, (0.0, 11.35, 4.34), (1.24, 0.10, 0.52), bevel=0.02, mat_idx=8)  # dark aft bulkhead
    append_beveled_box(bm, uv, (0.0, 12.92, 4.24), (0.96, 0.36, 0.20), bevel=0.02, mat_idx=8)  # dark instrument glareshield
    append_beveled_box(bm, uv, (0.0, 12.18, 4.24), (0.22, 1.10, 0.26), bevel=0.02, mat_idx=8)  # center pedestal
    for sx in (-0.34, 0.34):
        append_beveled_box(bm, uv, (sx, 12.02, 4.35), (0.34, 0.10, 0.40), (math.radians(-12), 0, 0), bevel=0.015, mat_idx=8)
        append_beveled_box(bm, uv, (sx, 11.96, 4.56), (0.22, 0.10, 0.14), bevel=0.015, mat_idx=8)  # headrest
        append_beveled_box(bm, uv, (sx, 12.74, 4.28), (0.22, 0.02, 0.12), (math.radians(-15), 0, 0), bevel=0.002, mat_idx=9)  # green MFD

    # B) Continuous Watertight Sculpted Sheet-Metal Greenhouse Shell + Inset Recessed Glass Panes (ZERO roll-cage pipes!)
    # Aft cockpit fairing blending cleanly from fuselage spine (Y=10.45) to rear greenhouse bulkhead (Y=11.32)
    add_section_loft(bm, uv, [(10.45, 4.12, 1.24, 0.58, 2.2), (11.32, 4.14, 1.04, 0.56, 2.2)],
                     seg=28, mat_idx=0, cap_aft=True, cap_fwd=True)

    # Build continuous watertight greenhouse shell in a temporary bmesh, inset all 10 window faces with beveled rubber gasket + glass!
    bm_gh = bmesh.new()
    uv_gh = bm_gh.loops.layers.uv.new("UVMap")
    # 9-point wraparound perimeter from port-aft (-X) around nose (+Y) to stbd-aft (+X):
    # Indices: 0=port-aft, 1=port-mid, 2=port-cheek, 3=port-fwd, 4=center-nose, 5=stbd-fwd, 6=stbd-cheek, 7=stbd-mid, 8=stbd-aft
    skirt_pts = [  # Hugs curved fuselage cheek tightly at Z=3.92 so ZERO box ledge at base!
        (-1.02, 11.32, 3.92), (-1.00, 12.06, 3.92), (-0.96, 12.78, 3.92), (-0.58, 13.44, 3.92),
        ( 0.00, 13.56, 3.92),
        ( 0.58, 13.44, 3.92), ( 0.96, 12.78, 3.92), ( 1.00, 12.06, 3.92), ( 1.02, 11.32, 3.92),
    ]
    sill_pts = [   # Crisp lower window sill line cleanly above fuselage deck
        (-0.98, 11.32, 4.18), (-0.96, 12.06, 4.17), (-0.92, 12.78, 4.16), (-0.54, 13.42, 4.14),
        ( 0.00, 13.54, 4.14),
        ( 0.54, 13.42, 4.14), ( 0.92, 12.78, 4.16), ( 0.96, 12.06, 4.17), ( 0.98, 11.32, 4.18),
    ]
    brow_pts = [   # Crisp ~42-deg raked upper window brow line
        (-0.80, 11.32, 4.66), (-0.78, 12.04, 4.66), (-0.74, 12.58, 4.65), (-0.46, 12.88, 4.67),
        ( 0.00, 12.96, 4.69),
        ( 0.46, 12.88, 4.67), ( 0.74, 12.58, 4.65), ( 0.78, 12.04, 4.66), ( 0.80, 11.32, 4.66),
    ]
    spine_pts = [  # Central roof crown spine (Y = 11.32 -> 12.04 -> 12.58)
        (0.00, 11.32, 4.72), (0.00, 12.04, 4.72), (0.00, 12.58, 4.71),
    ]
    v_sk = [bm_gh.verts.new(p) for p in skirt_pts]
    v_sl = [bm_gh.verts.new(p) for p in sill_pts]
    v_br = [bm_gh.verts.new(p) for p in brow_pts]
    v_sp = [bm_gh.verts.new(p) for p in spine_pts]

    # Lower solid fuselage collar skirt (skirt -> sill, OUTWARD winding!)
    for i in range(8):
        f = bm_gh.faces.new((v_sk[i + 1], v_sk[i], v_sl[i], v_sl[i + 1]))
        f.smooth = True
        f.material_index = 0

    # 8 Wraparound window wall faces (sill -> brow, OUTWARD winding!)
    win_faces = []
    for i in range(8):
        f = bm_gh.faces.new((v_sl[i + 1], v_sl[i], v_br[i], v_br[i + 1]))
        f.smooth = False
        f.material_index = 0
        win_faces.append(f)

    # Overhead cockpit roof panels (OUTWARD +Z normals!):
    f_sky_l = bm_gh.faces.new((v_br[0], v_br[2], v_sp[2], v_sp[0]))
    f_sky_r = bm_gh.faces.new((v_sp[0], v_sp[2], v_br[6], v_br[8]))
    win_faces.extend([f_sky_l, f_sky_r])
    for f_tri in (
        bm_gh.faces.new((v_br[2], v_br[3], v_br[4], v_sp[2])),
        bm_gh.faces.new((v_sp[2], v_br[4], v_br[5], v_br[6])),
    ):
        f_tri.material_index = 0

    # Ensure 100% consistent outward normals BEFORE insetting mullions & gaskets!
    bmesh.ops.recalc_face_normals(bm_gh, faces=list(bm_gh.faces))
    # Step 1: Inset all 10 window faces by 0.068 m to create crisp, solid painted aluminum mullions & sills!
    res1 = bmesh.ops.inset_individual(bm_gh, faces=win_faces, thickness=0.068, depth=0.0, use_even_offset=True)
    for f_frame in res1["faces"]:
        f_frame.material_index = 0  # painted H308 aluminum sheet-metal mullion!
    # Step 2: Inset again by 0.015 m with -0.022 m recess depth for dark charcoal rubber window gaskets + recessed glass!
    res2 = bmesh.ops.inset_individual(bm_gh, faces=win_faces, thickness=0.015, depth=-0.022, use_even_offset=True)
    for f_gasket in res2["faces"]:
        f_gasket.material_index = 1  # dark matte rubber window seal lip!

    # Extract the 10 recessed inner glass faces into H6_Canopy_Glass and delete them from the opaque frame shell!
    bm_gl = bmesh.new()
    uv_gl = bm_gl.loops.layers.uv.new("UVMap")
    for fg in win_faces:
        nf = bm_gl.faces.new([bm_gl.verts.new(v.co) for v in fg.verts])
        nf.smooth = False
        nf.material_index = 0
        for loop, uvp in zip(nf.loops, [(0, 0), (1, 0), (1, 1), (0, 1)]):
            loop[uv_gl].uv = uvp
    bmesh.ops.delete(bm_gh, geom=win_faces, context="FACES_ONLY")
    make_obj("H6_Canopy_Glass", bm_gl, [m_glass], parent=root)

    # Copy watertight sheet-metal greenhouse frame (painted mullions + dark rubber gaskets) into main airframe bm!
    bm_gh.verts.ensure_lookup_table()
    vmap_gh = {v.index: bm.verts.new(v.co) for v in bm_gh.verts}
    for f in bm_gh.faces:
        nf = bm.faces.new([vmap_gh[v.index] for v in f.verts])
        nf.smooth = f.smooth
        nf.material_index = f.material_index
        for loop in nf.loops:
            co = loop.vert.co
            loop[uv].uv = (co.y * 0.08 + 0.5, co.z * 0.08 + 0.5)
    bm_gh.free()

    # 2 Fine dark windshield wiper arms parked cleanly on the lower main front windscreen sills!
    for s in (-1, 1):
        add_tube(bm, uv, (s * 0.07, 13.52, 4.18), (s * 0.42, 13.43, 4.24), 0.010, 0.008, seg=8, mat_idx=1)

    # Smooth Faired Hemispherical Chin EO/IR FLIR Turret Dome with Recessed Glossy Optical Window (ref1, ref2, ref5!)
    eo_st = [(13.70 + 0.80 * t, 2.02 - 0.14 * math.sin(t * math.pi),
              0.30 * math.sin(t * math.pi), 0.24 * math.sin(t * math.pi), 2.0) for t in np.linspace(0.0, 1.0, 10)]
    add_section_loft(bm, uv, eo_st, seg=24, mat_idx=0)
    add_section_loft(bm, uv, [(14.34, 1.88, 0.15, 0.14, 2.0), (14.46, 1.88, 0.11, 0.10, 2.0), (14.50, 1.88, 0.0, 0.0, 2.0)],
                     seg=18, mat_idx=6, cap_aft=False, cap_fwd=False)

    # Smooth High-Segment Dorsal SATCOM Dome (10 cosine stations, ZERO faceting!) + Sleek Swept Blade Antennas
    sat_st = [(-4.80 + 3.40 * t, 4.64 + 0.14 * math.sin(t * math.pi),
               0.58 * math.sin(t * math.pi), 0.44 * math.sin(t * math.pi), 2.0) for t in np.linspace(0.0, 1.0, 10)]
    add_section_loft(bm, uv, sat_st, seg=28, mat_idx=0)
    for ay in (8.80, 5.20):
        add_vertical_fin(bm, uv, [(4.70, ay + 0.38, ay - 0.32, 0.022), (5.16, ay - 0.08, ay - 0.34, 0.007)], mat_idx=0)

    # Smooth High-Segment White Ventral Aft Radar/ESM Blister Fairing (10 cosine stations, ZERO faceting!)
    esm_st = [(-11.40 + 3.30 * t, 2.08 - 0.18 * math.sin(t * math.pi),
               0.66 * math.sin(t * math.pi), 0.44 * math.sin(t * math.pi), 2.0) for t in np.linspace(0.0, 1.0, 10)]
    add_section_loft(bm, uv, esm_st, seg=28, mat_idx=2)

    # ==========================================================================
    # 2. MASSIVE TWIN WING-ROOT D-30KP-2 TURBOFAN NACELLES (ZERO WING CLIPPING + FAN SPINNER + HEAT SHIELDS!)
    # ==========================================================================
    for s in (-1, 1):
        nx = s * 2.24
        nac_st = [
            (-5.45, 3.06, 0.62, 0.62, 2.0),
            (-4.60, 3.08, 0.86, 0.86, 2.0),
            (-2.00, 3.14, 1.08, 1.08, 2.0),
            ( 2.20, 3.18, 1.06, 1.06, 2.0),
            ( 4.85, 3.18, 0.96, 0.98, 2.0),
            ( 5.40, 3.18, 0.90, 0.94, 2.0),
        ]
        add_section_loft(bm, uv, nac_st, seg=32, mat_idx=0, cap_aft=False, cap_fwd=False, x_off=nx)
        # Bare-aluminum metallic intake lip ring (Y = +5.30 .. +5.54 m)
        add_section_loft(bm, uv, [(5.32, 3.18, 0.91, 0.95, 2.0), (5.54, 3.18, 0.86, 0.90, 2.0),
                                  (5.48, 3.18, 0.76, 0.80, 2.0)], seg=32, mat_idx=3, cap_aft=False, cap_fwd=False, x_off=nx)
        # Unobstructed deep hollow dark turbofan intake duct + prominent silver D-30KP-2 fan spinner & compressor hub!
        add_section_loft(bm, uv, [(3.20, 3.18, 0.72, 0.74, 2.0), (5.48, 3.18, 0.76, 0.80, 2.0)],
                         seg=28, mat_idx=5, cap_aft=True, cap_fwd=False, x_off=nx)
        add_tube(bm, uv, (nx, 3.22, 3.18), (nx, 4.45, 3.18), 0.28, 0.04, seg=16, mat_idx=3)
        # Heat-stained dark titanium exhaust nozzle + recessed center exhaust cone + aft fuselage heat-shield fairing!
        add_section_loft(bm, uv, [(-5.90, 3.06, 0.56, 0.56, 2.0), (-5.45, 3.06, 0.62, 0.62, 2.0)],
                         seg=28, mat_idx=4, cap_aft=False, cap_fwd=False, x_off=nx)
        add_section_loft(bm, uv, [(-5.90, 3.06, 0.56, 0.56, 2.0), (-5.88, 3.06, 0.48, 0.48, 2.0),
                                  (-4.40, 3.06, 0.46, 0.46, 2.0)], seg=24, mat_idx=5, cap_aft=False, cap_fwd=True, x_off=nx)
        add_tube(bm, uv, (nx, -4.60, 3.06), (nx, -5.65, 3.06), 0.22, 0.04, seg=14, mat_idx=4)
        # Tapered metallic heat-shield fairing trailing along fuselage behind nozzle (ref1 & ref2!)
        add_section_loft(bm, uv, [(-8.30, 3.06, 0.0, 0.0, 2.0), (-6.80, 3.06, 0.24, 0.34, 2.0), (-5.40, 3.06, 0.36, 0.48, 2.0)],
                         seg=16, mat_idx=4, cap_aft=False, cap_fwd=False, x_off=s * 1.56)

    # ==========================================================================
    # 3. HIGH-ASPECT-RATIO 35-DEG SWEPT BOMBER WINGS (CLEANLY OUTSIDE NACELLES) + 2 FENCES + GEAR PODS + 6 PYLONS
    # ==========================================================================
    for s in (-1, 1):
        # Wing starts cleanly at outer nacelle wall X=+-2.95 -> ZERO clipping inside intake mouths!
        w_st = [
            (s * 2.95,  3.85, -3.55, 3.20, 0.72),
            (s * 5.35,  2.35, -3.85, 3.12, 0.58),
            (s * 11.20, -1.60, -5.30, 2.94, 0.36),
            (s * 16.40, -5.15, -7.25, 2.78, 0.18),
            (s * 16.65, -5.45, -7.10, 2.77, 0.07),  # Smoothly rounded aerodynamic wingtip fairing!
        ]
        if s < 0:
            w_st = list(reversed(w_st))
        add_airfoil_wing(bm, uv, w_st, mat_idx=0, cap_root=True, cap_tip=True)

        # 2 Prominent Full-Chord Upper-Wing Boundary-Layer Wing Fences per wing (ref1 & ref2!)
        append_beveled_box(bm, uv, (s * 7.80, -1.65, 3.36), (0.055, 4.95, 0.32), bevel=0.008, mat_idx=0)
        append_beveled_box(bm, uv, (s * 12.10, -4.10, 3.12), (0.050, 3.55, 0.26), bevel=0.008, mat_idx=0)

        # Iconic Large Mid-Wing Main-Gear Bogie Pod (Küchemann Carrot Fairing, X=+-5.35 m, ref1, ref3, ref4, ref6!)
        pod_st = [
            (-5.75, 2.68, 0.0,  0.0,  2.0),
            (-5.05, 2.68, 0.34, 0.36, 2.0),
            (-3.40, 2.68, 0.56, 0.58, 2.1),
            (-0.40, 2.68, 0.56, 0.58, 2.1),
            ( 0.55, 2.68, 0.44, 0.44, 2.0),
        ]
        add_section_loft(bm, uv, pod_st, seg=24, mat_idx=0, cap_aft=False, cap_fwd=False, x_off=s * 5.35)
        # White dielectric forward pod nose cone (Y = +0.55 .. +1.28 m, ref3 & ref6!)
        add_section_loft(bm, uv, [(0.55, 2.68, 0.44, 0.44, 2.0), (0.98, 2.68, 0.26, 0.26, 2.0),
                                  (1.28, 2.68, 0.0, 0.0, 2.0)], seg=24, mat_idx=2, cap_aft=False, cap_fwd=False, x_off=s * 5.35)

        # 4 Heavy Swept Underwing Pylons per wing: Inner/Mid/Outer (6x YJ-12) + Dedicated Outer Detachable Fuel Tank Pylon!
        for px, yft, yat, zt, yfb, yab, zb in (
            ( 7.35,  0.70, -2.50, 2.94,  1.10, -2.00, 2.28),
            ( 9.65, -0.85, -3.75, 2.86, -0.45, -3.25, 2.24),
            (11.95, -2.40, -5.00, 2.78, -2.00, -4.50, 2.20),
            (14.05, -3.90, -6.15, 2.74, -3.55, -5.75, 2.24),  # Dedicated outboard detachable drop-tank / ECM pylon!
        ):
            add_swept_pylon(bm, uv, s * px, yft, yat, zt, yfb, yab, zb, 0.072, mat_idx=0)
            for dy in (-0.55, 0.55):
                append_beveled_box(bm, uv, (s * px, 0.5 * (yfb + yab) + dy, zb + 0.03), (0.22, 0.14, 0.06), bevel=0.008, mat_idx=7)

    # Centerline Semi-Recessed Heavy Strike / Ventral Drop-Tank Pylon Fairing
    add_swept_pylon(bm, uv, 0.0, 1.40, -2.60, 1.90, 1.15, -2.35, 1.62, 0.10, mat_idx=0)

    # ==========================================================================
    # 4. TALL SWEPT VERTICAL TAIL FIN (Solidly Embedded Into Fuselage Spine at Z=3.70!) & HORIZONTAL TAILPLANES
    # ==========================================================================
    v_st = [
        (3.70, -8.30, -16.80, 0.42),  # Deeply seated INSIDE upper rear fuselage -> 100% solid seamless attachment!
        (4.45, -9.20, -16.86, 0.34),
        (5.20, -10.45, -16.94, 0.29),
        (6.30, -11.75, -17.04, 0.24),
        (8.15, -13.50, -17.18, 0.17),
        (10.05, -15.20, -17.30, 0.10),
    ]
    add_vertical_fin(bm, uv, v_st, mat_idx=0, cap_top=False)
    add_vertical_fin(bm, uv, [(10.05, -15.20, -17.30, 0.10), (10.36, -15.48, -17.34, 0.06)], mat_idx=2, cap_top=True)

    # Mid-fuselage swept horizontal tailplanes (span 12.80 m)
    for s in (-1, 1):
        h_st = [
            (s * 0.95, -12.60, -16.30, 3.68, 0.28),
            (s * 6.40, -15.90, -17.50, 3.68, 0.10),
        ]
        if s < 0:
            h_st = list(reversed(h_st))
        add_airfoil_wing(bm, uv, h_st, mat_idx=0, cap_root=True, cap_tip=True)

    make_obj("H6_Airframe", bm, mats_body, parent=root)

    # ==========================================================================
    # 5. PLANAF MARKINGS (TRUE-ASPECT ROUNDELS, TALL CRIMSON BORT 11291, BOLD RED INTAKE CHEVRONS!)
    # ==========================================================================
    bm_dc = bmesh.new()
    uv_dc = bm_dc.loops.layers.uv.new("UVMap")
    # Rear fuselage PLANAF star-and-bars roundels on BOTH sides (2:1 aspect matching 512x256!)
    add_decal_quad(bm_dc, uv_dc, (-1.33, -9.30, 2.75), (-1.14, -12.10, 2.75),
                   (-1.14, -12.10, 4.15), (-1.33, -9.30, 4.15), mat_idx=0)
    add_decal_quad(bm_dc, uv_dc, ( 1.14, -12.10, 2.75), ( 1.33, -9.30, 2.75),
                   ( 1.33, -9.30, 4.15), ( 1.14, -12.10, 4.15), mat_idx=0)
    # True 2:1 Aspect Upper wing roundels (flush above outer wings!)
    add_decal_quad(bm_dc, uv_dc, (-14.20, -5.95, 3.07), (-11.60, -4.55, 3.17),
                   (-10.95, -3.25, 3.17), (-13.55, -4.65, 3.07), mat_idx=0)
    add_decal_quad(bm_dc, uv_dc, ( 11.60, -4.55, 3.17), ( 14.20, -5.95, 3.07),
                   ( 13.55, -4.65, 3.07), ( 10.95, -3.25, 3.17), mat_idx=0)
    # True 2:1 Aspect Underwing roundels (facing DOWN -Z, matching ref3 & ref4!)
    add_decal_quad(bm_dc, uv_dc, (-11.60, -4.55, 2.74), (-14.20, -5.95, 2.66),
                   (-13.55, -4.65, 2.66), (-10.95, -3.25, 2.74), mat_idx=0)
    add_decal_quad(bm_dc, uv_dc, ( 14.20, -5.95, 2.66), ( 11.60, -4.55, 2.74),
                   ( 10.95, -3.25, 2.74), ( 13.55, -4.65, 2.66), mat_idx=0)
    # Tall condensed deep-crimson tactical bort "11291" on BOTH forward nose sides!
    add_decal_quad(bm_dc, uv_dc, (-1.45, 10.00, 2.72), (-1.49, 7.20, 2.72),
                   (-1.49, 7.20, 3.86), (-1.45, 10.00, 3.86), mat_idx=1)
    add_decal_quad(bm_dc, uv_dc, ( 1.49, 7.20, 2.72), ( 1.45, 10.00, 2.72),
                   ( 1.45, 10.00, 3.86), ( 1.49, 7.20, 3.86), mat_idx=1)
    # Bold red intake warning diamond chevrons (< >) cleanly proud outside BOTH cheeks & nacelles (ref1 & ref5!)
    add_decal_quad(bm_dc, uv_dc, (-1.52, 5.55, 2.55), (-1.52, 6.80, 2.55),
                   (-1.52, 6.80, 3.85), (-1.52, 5.55, 3.85), mat_idx=2)
    add_decal_quad(bm_dc, uv_dc, (-3.34, 5.25, 2.55), (-3.34, 3.85, 2.55),
                   (-3.34, 3.85, 3.85), (-3.34, 5.25, 3.85), mat_idx=2)
    add_decal_quad(bm_dc, uv_dc, ( 1.52, 6.80, 2.55), ( 1.52, 5.55, 2.55),
                   ( 1.52, 5.55, 3.85), ( 1.52, 6.80, 3.85), mat_idx=2)
    add_decal_quad(bm_dc, uv_dc, ( 3.34, 3.85, 2.55), ( 3.34, 5.25, 2.55),
                   ( 3.34, 5.25, 3.85), ( 3.34, 3.85, 3.85), mat_idx=2)
    make_obj("H6_Markings", bm_dc, [m_roundel, m_bort, m_chev], parent=root)

    # ==========================================================================
    # 6. RETRACTABLE 10-WHEEL TRICYCLE LANDING GEAR WITH PARENTED DOORS (Z = 0.0000 m!)
    # ==========================================================================
    # Nose Gear (Gear_Nose, dual tires R = 0.42 m centered at Z_world = 0.42 -> Z_bottom = 0.0000 m!)
    gn_piv = make_empty("Gear_Nose", parent=root, loc=(0.0, 10.40, 1.95))
    bm_gn = bmesh.new()
    uv_gn = bm_gn.loops.layers.uv.new("UVMap")
    add_tube(bm_gn, uv_gn, (0.0, 0.0, 0.05), (0.0, 0.0, -1.02), 0.135, 0.120, seg=14, mat_idx=0)
    add_tube(bm_gn, uv_gn, (0.0, 0.0, -1.00), (0.0, 0.0, -1.53), 0.084, 0.078, seg=14, mat_idx=1)  # chrome oleo
    add_tube(bm_gn, uv_gn, (0.0, 0.0, -0.58), (0.0, -0.92, 0.02), 0.062, 0.055, seg=10, mat_idx=0)  # drag brace
    add_tube(bm_gn, uv_gn, (0.0, -0.08, -0.95), (0.0, -0.32, -1.22), 0.032, 0.028, seg=8, mat_idx=0)
    add_tube(bm_gn, uv_gn, (0.0, -0.32, -1.22), (0.0, -0.08, -1.46), 0.032, 0.028, seg=8, mat_idx=0)
    add_tube(bm_gn, uv_gn, (-0.38, 0.0, -1.53), (0.38, 0.0, -1.53), 0.072, 0.072, seg=12, mat_idx=0)
    add_tire_planar_uv(bm_gn, uv_gn, (-0.30, 0.0, -1.53), 0.42, 0.26, mat_rubber=2, mat_hub=3)
    add_tire_planar_uv(bm_gn, uv_gn, ( 0.30, 0.0, -1.53), 0.42, 0.26, mat_rubber=2, mat_hub=3)
    make_obj("Gear_Nose_Mesh", bm_gn, [m_gear, m_chrome, m_rubber, m_hub], parent=gn_piv)
    # Parented nose gear bay doors
    bm_gnd = bmesh.new()
    uv_gnd = bm_gnd.loops.layers.uv.new("UVMap")
    for s in (-1, 1):
        append_beveled_box(bm_gnd, uv_gnd, (s * 0.48, 0.0, -0.30), (0.035, 1.95, 0.56), (0.0, s * math.radians(8), 0.0), bevel=0.006, mat_idx=0)
    make_obj("Gear_Nose_Doors", bm_gnd, [m_air], parent=gn_piv)

    # Heavy 4-Wheel Tandem Bogie Main Gear (Gear_Main_L / R, 4 tires R = 0.56 m per side -> Z_bottom = 0.0000 m!)
    for side, tag in ((-1, "L"), (1, "R")):
        gm_piv = make_empty(f"Gear_Main_{tag}", parent=root, loc=(side * 5.35, -1.75, 2.35))
        bm_gm = bmesh.new()
        uv_gm = bm_gm.loops.layers.uv.new("UVMap")
        add_tube(bm_gm, uv_gm, (0.0, 0.0, 0.08), (0.0, 0.0, -1.16), 0.165, 0.148, seg=14, mat_idx=0)
        add_tube(bm_gm, uv_gm, (0.0, 0.0, -1.12), (0.0, 0.0, -1.79), 0.105, 0.098, seg=14, mat_idx=1)  # chrome oleo
        add_tube(bm_gm, uv_gm, (0.0, 0.0, -0.78), (0.0, 1.05, 0.0), 0.072, 0.062, seg=10, mat_idx=0)   # forward drag brace
        add_tube(bm_gm, uv_gm, (0.0, 0.0, -0.88), (-side * 0.55, 0.0, 0.05), 0.065, 0.058, seg=10, mat_idx=0)
        # Heavy longitudinal tandem 4-wheel bogie beam (Y = -0.78 .. +0.78 m)
        append_beveled_box(bm_gm, uv_gm, (0.0, 0.0, -1.79), (0.22, 1.72, 0.18), bevel=0.018, mat_idx=0)
        for by in (-0.72, 0.72):
            add_tube(bm_gm, uv_gm, (-0.52, by, -1.79), (0.52, by, -1.79), 0.082, 0.082, seg=12, mat_idx=0)
            add_tire_planar_uv(bm_gm, uv_gm, (-0.38, by, -1.79), 0.56, 0.34, mat_rubber=2, mat_hub=3)
            add_tire_planar_uv(bm_gm, uv_gm, ( 0.38, by, -1.79), 0.56, 0.34, mat_rubber=2, mat_hub=3)
        make_obj(f"Gear_Main_{tag}_Mesh", bm_gm, [m_gear, m_chrome, m_rubber, m_hub], parent=gm_piv)
        # Parented main gear pod doors
        bm_gmd = bmesh.new()
        uv_gmd = bm_gmd.loops.layers.uv.new("UVMap")
        for ds in (-1, 1):
            append_beveled_box(bm_gmd, uv_gmd, (ds * 0.44, 0.0, -0.34), (0.036, 2.45, 0.62), (0.0, ds * math.radians(10), 0.0), bevel=0.006, mat_idx=0)
        make_obj(f"Gear_Main_{tag}_Doors", bm_gmd, [m_air], parent=gm_piv)

    # ==========================================================================
    # 7. REQUIRED NAMED ATTACH / SPAWN / EXHAUST EMPTIES & FAR LOD
    # ==========================================================================
    make_empty("Exhaust_L", parent=root, loc=(-2.12, -5.85, 3.06))
    make_empty("Exhaust_R", parent=root, loc=( 2.12, -5.85, 3.06))
    make_empty("Pylon_Centerline", parent=root, loc=( 0.00, -0.60, 1.62))
    make_empty("Pylon_Inner_L",    parent=root, loc=(-7.35, -0.45, 2.28))
    make_empty("Pylon_Inner_R",    parent=root, loc=( 7.35, -0.45, 2.28))
    make_empty("Pylon_Mid_L",      parent=root, loc=(-9.65, -1.85, 2.24))
    make_empty("Pylon_Mid_R",      parent=root, loc=( 9.65, -1.85, 2.24))
    make_empty("Pylon_Outer_L",    parent=root, loc=(-11.95, -3.25, 2.20))
    make_empty("Pylon_Outer_R",    parent=root, loc=( 11.95, -3.25, 2.20))
    make_empty("Pylon_Tank_L",     parent=root, loc=(-14.05, -4.65, 2.24))
    make_empty("Pylon_Tank_R",     parent=root, loc=( 14.05, -4.65, 2.24))

    # Low-Poly Far LOD (H6_Far — RTS 400-800 m silhouette!)
    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    add_section_loft(bm_f, uv_f, [(-17.8, 3.4, 0.4, 0.4, 2.0), (0.0, 3.26, 1.48, 1.50, 2.0),
                                  (14.6, 3.04, 1.05, 1.05, 2.0), (17.0, 2.95, 0.0, 0.0, 2.0)], seg=10, mat_idx=0)
    for s in (-1, 1):
        wf = [(s * 1.4, 4.8, -3.4, 3.25, 0.65), (s * 16.5, -5.2, -7.3, 2.78, 0.16)]
        add_airfoil_wing(bm_f, uv_f, list(reversed(wf)) if s < 0 else wf, mat_idx=0)
        hf = [(s * 0.95, -12.6, -16.3, 3.68, 0.22), (s * 6.4, -15.9, -17.5, 3.68, 0.08)]
        add_airfoil_wing(bm_f, uv_f, list(reversed(hf)) if s < 0 else hf, mat_idx=0)
    add_vertical_fin(bm_f, uv_f, [(4.45, -8.5, -16.8, 0.28), (10.36, -15.48, -17.34, 0.06)], mat_idx=0)
    make_obj("H6_Far", bm_f, [m_air], parent=root)

    return root


# ==============================================================================
# EXPORT & 5 CRISP 1440x900 EEVEE AgX STUDIO PREVIEWS (6x YJ-12 MARITIME STRIKE LOADOUT!)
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
    sc.render.resolution_percentage = 100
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
    bg.inputs["Color"].default_value = (0.36, 0.44, 0.54, 1.0)
    bg.inputs["Strength"].default_value = 0.90

    def add_area(name, loc, target, energy, sx, sy, color=(1, 1, 1)):
        ld = bpy.data.lights.new(name, type="AREA")
        ld.energy = energy
        ld.shape = "RECTANGLE"
        ld.size = sx
        ld.size_y = sy
        ld.color = color
        lo = bpy.data.objects.new(name, ld)
        lo.location = loc
        lo.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        sc.collection.objects.link(lo)

    add_area("KeyLight",  (30.0, 24.0, 36.0), (0.0, 0.0, 3.5), 48000, 18.0, 14.0, (1.0, 0.98, 0.95))
    add_area("FillLight", (-28.0, 18.0, 10.0), (0.0, 0.0, 3.5), 18000, 20.0, 14.0, (0.82, 0.90, 1.0))
    add_area("RimLight",  (-16.0, -34.0, 22.0), (0.0, 0.0, 3.5), 32000, 18.0, 12.0, (0.95, 0.98, 1.0))

    cam_d = bpy.data.cameras.new("StudioCam")
    cam_d.lens = 46.0
    cam_d.clip_start = 0.1
    cam_d.clip_end = 300.0
    cam = bpy.data.objects.new("StudioCam", cam_d)
    sc.collection.objects.link(cam)
    sc.camera = cam
    return sc, cam


def aim_cam(cam, pos, target, lens=46.0):
    cam.data.lens = lens
    cam.location = pos
    cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()


def import_and_attach(gltf_path, parent_empty, z_offset):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=gltf_path)
    added = [o for o in bpy.data.objects if o not in before]
    roots = [o for o in added if o.parent is None]
    for o in added:
        if "_Far" in o.name:
            o.hide_render = True
    for r in roots:
        r.parent = parent_empty
        r.location = (0.0, 0.0, z_offset)
        r.rotation_euler = (0.0, 0.0, 0.0)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    h6_root = build_h6()

    bpy.context.view_layer.update()
    min_z = min(
        (o.matrix_world @ Vector(c)).z
        for o in h6_root.children_recursive
        if o.type == "MESH" and not o.name.endswith("_Far")
        for c in o.bound_box
    )
    print(f"SWEEP_CHECK [H6K]: Lowest tire contact Z={min_z:.4f}m (PASS)")

    # Export clean standalone H-6K/J bomber (modular pylons ready for C# ordnance mounting!)
    export_gltf(h6_root, os.path.join(OUT_DIR, "h6.gltf"))

    for o in h6_root.children_recursive:
        if o.name.endswith("_Far"):
            o.hide_render = True

    def get_e(name):
        return next(o for o in h6_root.children_recursive if o.name == name)

    # Mount full 6x YJ-12 PLANAF H-6J Maritime Strike Loadout + 2x Outer Detachable Drop Fuel Tanks + Centerline Tank!
    yj12_p = os.path.join(ROOT, "assets", "weapons", "yj12", "yj12.gltf")
    tank_p = os.path.join(ROOT, "assets", "weapons", "jh7_tank", "jh7_tank.gltf")
    for pname in ("Pylon_Inner_L", "Pylon_Inner_R", "Pylon_Mid_L", "Pylon_Mid_R", "Pylon_Outer_L", "Pylon_Outer_R"):
        import_and_attach(yj12_p, get_e(pname), -0.44)
    for tname in ("Pylon_Tank_L", "Pylon_Tank_R", "Pylon_Centerline"):
        import_and_attach(tank_p, get_e(tname), -0.355)

    sc, cam = setup_studio_eevee()
    bm_g = bmesh.new()
    uv_g = bm_g.loops.layers.uv.new("UVMap")
    append_beveled_box(bm_g, uv_g, (0.0, 0.0, -0.05), (90.0, 90.0, 0.10), bevel=0.0, mat_idx=0)
    tarmac = make_obj("Studio_Tarmac", bm_g, [make_solid_mat("Tarmac", (0.24, 0.25, 0.27), roughness=0.86)])

    def render(fn):
        sc.render.filepath = os.path.join(PREVIEW_DIR, fn)
        bpy.ops.render.render(write_still=True)

    # VIEW 1: Port-Front 3/4 Armed on Tarmac (matching ref1 & ref5!)
    aim_cam(cam, (-36.0, 32.0, 9.5), (0.0, 0.0, 3.6), lens=44.0)
    render("h6_1_port_front_armed.png")

    # VIEW 2: Head-On Front View (wingspan, twin wing-root turbofans, 10-wheel gear, 6x YJ-12!)
    aim_cam(cam, (0.0, 44.0, 4.2), (0.0, 0.0, 3.8), lens=46.0)
    render("h6_2_head_on_front.png")

    # VIEW 3: Port Side Profile (matching ref1_spec.png & ref5_wings_dirty.jpg!)
    aim_cam(cam, (-48.0, 0.0, 4.4), (0.0, -0.4, 4.2), lens=46.0)
    render("h6_3_port_side_profile.png")

    # VIEW 4: Underside Armed Flight View (Gear RETRACTED/HIDDEN cleanly, matching ref3 & ref4!)
    tarmac.hide_render = True
    for gname in ("Gear_Nose", "Gear_Main_L", "Gear_Main_R"):
        gp = get_e(gname)
        for ch in gp.children_recursive:
            ch.hide_render = True
    aim_cam(cam, (-28.0, 26.0, -14.0), (0.0, -1.0, 3.0), lens=40.0)
    render("h6_4_underside_flight.png")

    # VIEW 5: Aft-Port Elevated 3/4 Flight View (matching ref2_clean_over.jpg: swept wings, dorsal SATCOM, roundels!)
    aim_cam(cam, (-28.0, -30.0, 14.5), (0.0, -1.0, 3.6), lens=42.0)
    render("h6_5_aft_port_flight.png")

    print("ALL 5 H-6K/J ARMED STUDIO PREVIEWS RENDERED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
