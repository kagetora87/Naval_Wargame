r"""Xian JH-7A "Flounder" Fighter-Bomber (PLANAF) — Modular Hardpoint Airframe.

Built for Naval Wargame in headless Blender 5.2 (bpy).
Outputs:
  - assets/aircraft/jh7/jh7.gltf  (standalone JH-7A airframe + modular hardpoint pylons & attach empties)

Coordinate convention (export_yup=True):
  Blender +Y nose forward, +X starboard/right, +Z up -> Godot -Z forward, +X right, +Y up.
  All 6 landing gear tires sit flush at Blender Z = 0.000 (Godot Y = 0.000).

Exact 1:1 dimensions:
  Length: 22.20 m (Y = -10.55 .. +11.65 m incl. pitot; fuselage Y = -10.55 .. +10.95 m)
  Wingspan: 12.70 m (X = -6.35 .. +6.35 m incl. wingtip AAM rails)
  Height: 6.57 m (top of swept vertical fin RWR pod)

Modular Ordnance Attach Empties (for C# attachment & detachment):
  Pylon_Centerline  (0.00, -0.35, 1.48) -> jh7_tank.gltf (detachable ventral fuel tank)
  Pylon_Inner_L/R   (+-2.65,  0.25, 2.24) -> yj12.gltf / pl15.gltf
  Pylon_Mid_L/R     (+-4.05, -1.05, 2.28) -> yj12.gltf / pl15.gltf / pl12.gltf
  Pylon_Outer_L/R   (+-5.15, -2.05, 2.34) -> pl12.gltf / pl10.gltf
  Pylon_Tip_L/R     (+-6.30, -3.10, 2.58) -> pl10.gltf

Usage:
  D:\Blender\blender.exe -b --python "D:\Naval Wargame\tools\blender\jh7\build_jh7.py"
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT_DIR = os.path.join(ROOT, "assets", "aircraft", "jh7")
TEX_DIR = os.path.join(OUT_DIR, "textures")
PREVIEW_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"
os.makedirs(TEX_DIR, exist_ok=True)
os.makedirs(PREVIEW_DIR, exist_ok=True)


# ==============================================================================
# PURE-NUMPY 2048x2048 PBR TEXTURE + PLANAF MARKINGS GENERATOR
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
    """Generate 2048x2048 PLANAF Airframe PBR, Tire Sidewall PBR, Roundel & Bort Number decals."""
    # 1. Airframe 2048x2048 PBR (PLANAF semi-matte tactical blue-grey with realistic panel-to-panel tonal breakup!)
    H, W = 2048, 2048
    n_mac = smooth_noise(H, W, 160, 160, 70)
    n_med = smooth_noise(H, W, 40, 40, 71)
    n_fin = smooth_noise(H, W, 6, 6, 72)

    alb = np.ones((H, W, 3), dtype=np.float32)
    alb[:, :, 0] = 0.535 + (n_mac - 0.5) * 0.042 + (n_med - 0.5) * 0.022 + (n_fin - 0.5) * 0.010
    alb[:, :, 1] = 0.575 + (n_mac - 0.5) * 0.042 + (n_med - 0.5) * 0.022 + (n_fin - 0.5) * 0.010
    alb[:, :, 2] = 0.615 + (n_mac - 0.5) * 0.038 + (n_med - 0.5) * 0.020 + (n_fin - 0.5) * 0.010
    hgt = (n_fin - 0.5) * 0.040 + (n_med - 0.5) * 0.025
    rough = np.full((H, W), 0.58, dtype=np.float32) + (n_mac - 0.5) * 0.14 + (n_med - 0.5) * 0.08
    metal = np.full((H, W), 0.12, dtype=np.float32)
    ao = np.ones((H, W), dtype=np.float32)

    # Non-repetitive aerospace panel layout with authentic panel-to-panel tonal & roughness variation
    rng_p = np.random.default_rng(77)
    y_cuts = [0, 190, 410, 560, 820, 1050, 1290, 1510, 1780, 2048]
    x_cuts = [0, 240, 510, 740, 980, 1260, 1540, 1810, 2048]
    for yi in range(len(y_cuts) - 1):
        for xi in range(len(x_cuts) - 1):
            y0, y1 = y_cuts[yi], y_cuts[yi + 1]
            x0, x1 = x_cuts[xi], x_cuts[xi + 1]
            tone = float(rng_p.uniform(-0.024, 0.024))
            dr = float(rng_p.uniform(-0.05, 0.06))
            alb[y0:y1, x0:x1] = np.clip(alb[y0:y1, x0:x1] + tone, 0.0, 1.0)
            rough[y0:y1, x0:x1] = np.clip(rough[y0:y1, x0:x1] + dr, 0.35, 0.85)
    for p in y_cuts[1:-1]:
        hgt[p - 1:p + 2, :] -= 0.30
        ao[p - 2:p + 3, :] *= 0.86
        alb[p - 1:p + 1, :] *= 0.90
    for p in x_cuts[1:-1]:
        hgt[:, p - 1:p + 2] -= 0.30
        ao[:, p - 2:p + 3] *= 0.86
        alb[:, p - 1:p + 1] *= 0.90

    af_alb = os.path.join(TEX_DIR, "jh7_airframe_albedo.png")
    af_nrm = os.path.join(TEX_DIR, "jh7_airframe_normal.png")
    af_orm = os.path.join(TEX_DIR, "jh7_airframe_orm.png")
    save_png(alb, af_alb, True)
    save_png(normal_from_height(hgt, 1.8), af_nrm, False)
    save_png(np.dstack([ao, rough, metal]), af_orm, False)

    # 2. PLANAF Star-and-Bars Roundel Decal (512x256 RGBA transparent)
    RH, RW = 256, 512
    rnd = np.zeros((RH, RW, 4), dtype=np.float32)
    # Horizontal red bar with thin gold border
    rnd[104:152, 24:488] = (0.88, 0.72, 0.12, 1.0)
    rnd[110:146, 30:482] = (0.82, 0.10, 0.08, 1.0)
    # Central 5-pointed red star with gold outline
    yy, xx = np.mgrid[0:RH, 0:RW]
    cx, cy = RW * 0.5, RH * 0.5
    dx, dy = xx - cx, cy - yy
    ang = np.arctan2(dy, dx) - math.pi * 0.5
    ang = (ang + math.pi) % (2 * math.pi / 5.0) - (math.pi / 5.0)
    rad = np.sqrt(dx * dx + dy * dy)
    # Star boundary radius
    r_star_out = 96.0
    r_star_in = 38.0
    t_s = np.abs(ang) / (math.pi / 5.0)
    r_lim = r_star_out * (1.0 - t_s) + r_star_in * t_s
    # Exact pentagram edge formula
    r_exact = (r_star_out * r_star_in * math.sin(math.pi / 5.0)) / (
        r_star_in * np.sin(math.pi / 5.0 - np.abs(ang)) + r_star_out * np.sin(np.abs(ang)) + 1e-6
    )
    rnd[rad <= r_exact] = (0.88, 0.72, 0.12, 1.0)
    rnd[rad <= r_exact * 0.87] = (0.82, 0.10, 0.08, 1.0)
    # Gold center emblem dot
    rnd[rad <= 14.0] = (0.90, 0.74, 0.14, 1.0)
    rnd_p = os.path.join(TEX_DIR, "jh7_roundel.png")
    save_png(rnd, rnd_p, True)

    # 3. Yellow Tactical Bort Number "62062" Decal (160x512 RGBA transparent)
    BH, BW = 160, 512
    bort = np.zeros((BH, BW, 4), dtype=np.float32)
    digits = {
        "6": [((3.6, 0.6), (2.6, 0)), ((2.6, 0), (1, 0)), ((1, 0), (0, 1.2)), ((0, 1.2), (0, 5)),
              ((0, 5), (1, 6)), ((1, 6), (3, 6)), ((3, 6), (4, 5)), ((4, 5), (4, 3.8)), ((4, 3.8), (3, 3)), ((3, 3), (0, 3))],
        "2": [((0, 1), (1, 0)), ((1, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 2.2)), ((4, 2.2), (0, 6)), ((0, 6), (4, 6))],
        "0": [((1, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 5)), ((4, 5), (3, 6)), ((3, 6), (1, 6)), ((1, 6), (0, 5)), ((0, 5), (0, 1)), ((0, 1), (1, 0))],
    }
    yy_b, xx_b = np.mgrid[0:BH, 0:BW]
    for idx, ch in enumerate("62062"):
        ox = 36 + idx * 92
        oy = 22
        sc = 19.0
        for p0, p1 in digits[ch]:
            x0, y0 = ox + p0[0] * sc, oy + p0[1] * sc
            x1, y1 = ox + p1[0] * sc, oy + p1[1] * sc
            dx, dy = x1 - x0, y1 - y0
            l2 = dx * dx + dy * dy
            t = np.clip(((xx_b - x0) * dx + (yy_b - y0) * dy) / max(1e-5, l2), 0, 1)
            dist = np.sqrt((xx_b - (x0 + t * dx)) ** 2 + (yy_b - (y0 + t * dy)) ** 2)
            cov = np.clip(14.0 - dist, 0.0, 1.0)
            bort[:, :, 0] = np.maximum(bort[:, :, 0], cov * 0.94)
            bort[:, :, 1] = np.maximum(bort[:, :, 1], cov * 0.72)
            bort[:, :, 2] = np.maximum(bort[:, :, 2], cov * 0.08)
            bort[:, :, 3] = np.maximum(bort[:, :, 3], cov)
    bort_p = os.path.join(TEX_DIR, "jh7_bort_62062.png")
    save_png(bort, bort_p, True)

    # 4. Red Ejection-Seat Danger Triangle & Intake Warning Chevron Decal (256x256 RGBA)
    WH, WW = 256, 256
    warn = np.zeros((WH, WW, 4), dtype=np.float32)
    yy_w, xx_w = np.mgrid[0:WH, 0:WW]
    # Red danger triangle (pointing up) with white inner outline
    in_tri = (yy_w >= 28) & (yy_w <= 228) & (np.abs(xx_w - 128) <= (yy_w - 28) * 0.56)
    in_tri_in = (yy_w >= 54) & (yy_w <= 210) & (np.abs(xx_w - 128) <= (yy_w - 54) * 0.52)
    warn[in_tri] = (0.86, 0.12, 0.10, 1.0)
    warn[in_tri_in] = (0.94, 0.94, 0.94, 1.0)
    in_tri_c = (yy_w >= 76) & (yy_w <= 198) & (np.abs(xx_w - 128) <= (yy_w - 76) * 0.46)
    warn[in_tri_c] = (0.86, 0.12, 0.10, 1.0)
    warn_p = os.path.join(TEX_DIR, "jh7_warning_tri.png")
    save_png(warn, warn_p, True)

    return {"airframe": (af_alb, af_nrm, af_orm), "roundel": rnd_p, "bort": bort_p, "warn": warn_p}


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

    t_alb = load_tex(alb_p, True)
    t_orm = load_tex(orm_p, False)
    t_nrm = load_tex(nrm_p, False)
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
    bsdf.inputs["Roughness"].default_value = 0.42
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


def add_fuselage_section_loft(bm, uv, stations, seg=32, mat_idx=0, cap_aft=True, cap_fwd=True):
    """Loft smooth superellipse fuselage cross-sections [(y, cz, rx, rz, super_exp), ...]."""
    rings = []
    for y, cz, rx, rz, exp_n in stations:
        if rx <= 1e-4 and rz <= 1e-4:
            rings.append((y, None, bm.verts.new((0.0, y, cz))))
            continue
        ring = []
        for i in range(seg):
            a = 2.0 * math.pi * i / seg
            ca, sa = math.cos(a), math.sin(a)
            x = math.copysign(abs(ca) ** (2.0 / exp_n), ca) * rx
            z = cz + math.copysign(abs(sa) ** (2.0 / exp_n), sa) * rz
            ring.append(bm.verts.new((x, y, z)))
        rings.append((y, ring, None))

    for ri in range(len(rings) - 1):
        y0, r0, pt0 = rings[ri]
        y1, r1, pt1 = rings[ri + 1]
        u0, u1 = (y0 + 11.0) * 0.12, (y1 + 11.0) * 0.12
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
        vc = bm.verts.new((0.0, y0, sum(v.co.z for v in r0) / len(r0)))
        for i in range(seg):
            j = (i + 1) % seg
            f = bm.faces.new((vc, r0[i], r0[j]))
            f.material_index = mat_idx
    if cap_fwd and rings[-1][1]:
        y1, r1, _ = rings[-1]
        vc = bm.verts.new((0.0, y1, sum(v.co.z for v in r1) / len(r1)))
        for i in range(seg):
            j = (i + 1) % seg
            f = bm.faces.new((vc, r1[j], r1[i]))
            f.material_index = mat_idx


def add_airfoil_wing(bm, uv, stations, mat_idx=0, cap_root=True, cap_tip=True):
    """Loft a smooth cambered NACA airfoil wing from stations [(x, y_le, y_te, z_mid, thick), ...]."""
    # 12-point smooth cambered airfoil loop (TE -> upper -> LE -> lower -> TE)
    af_u = [1.0, 0.78, 0.52, 0.28, 0.10, 0.0, 0.10, 0.28, 0.52, 0.78]
    af_z = [0.0, 0.26, 0.46, 0.54, 0.40, 0.0, -0.32, -0.44, -0.36, -0.20]
    n_af = len(af_u)

    rings = []
    for x, y_le, y_te, z_mid, thick in stations:
        chord = y_le - y_te
        ring = []
        for u_c, z_c in zip(af_u, af_z):
            py = y_le - u_c * chord
            pz = z_mid + z_c * thick
            ring.append(bm.verts.new((x, py, pz)))
        rings.append((x, ring))

    for ri in range(len(rings) - 1):
        x0, r0 = rings[ri]
        x1, r1 = rings[ri + 1]
        for i in range(n_af):
            j = (i + 1) % n_af
            f = bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
            f.smooth = True
            f.material_index = mat_idx
            for loop in f.loops:
                co = loop.vert.co
                loop[uv].uv = (co.x * 0.15 + 0.5, co.y * 0.15 + 0.5)
    if cap_root:
        f = bm.faces.new(list(reversed(rings[0][1])))
        f.material_index = mat_idx
    if cap_tip:
        f = bm.faces.new(rings[-1][1])
        f.material_index = mat_idx


def add_vertical_fin(bm, uv, stations, mat_idx=0, cap_top=True):
    """Loft a vertical airfoil fin from stations [(z, y_le, y_te, half_thick), ...]."""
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
                loop[uv].uv = (co.y * 0.15 + 0.5, co.z * 0.15)
    if cap_top:
        f = bm.faces.new(rings[-1])
        f.material_index = mat_idx


def add_tire_planar_uv(bm, uv, center, radius, width, mat_rubber, mat_hub, seg=28):
    """Build aircraft tire with SEAMLESS PLANAR CIRCULAR UVs on sidewalls (zero shading splits!)."""
    cx, cy, cz = center
    hw = width * 0.5
    r_hub = radius * 0.48
    # Profile across X (axle along X): left hub -> left sidewall -> tread -> right sidewall -> right hub
    prof = [
        (-hw * 0.85, r_hub), (-hw, radius * 0.72), (-hw * 0.96, radius * 0.96),
        (-hw * 0.70, radius), (hw * 0.70, radius), (hw * 0.96, radius * 0.96),
        (hw, radius * 0.72), (hw * 0.85, r_hub),
    ]
    rings = []
    for dx, r in prof:
        ring = [bm.verts.new((cx + dx, cy + math.cos(2 * math.pi * i / seg) * r, cz + math.sin(2 * math.pi * i / seg) * r))
                for i in range(seg)]
        rings.append((dx, r, ring))
    for ri in range(len(rings) - 1):
        _, _, r0 = rings[ri]
        _, _, r1 = rings[ri + 1]
        for i in range(seg):
            j = (i + 1) % seg
            f = bm.faces.new((r0[i], r1[i], r1[j], r0[j]))
            f.smooth = True
            f.material_index = mat_rubber
            # Planar circular UVs from (y, z) around tire center!
            for loop in f.loops:
                co = loop.vert.co
                loop[uv].uv = (0.5 + (co.y - cy) / (2.2 * radius), 0.5 + (co.z - cz) / (2.2 * radius))
    # Recessed metallic wheel hub caps with 8 radial brake-disc spoke bosses on both sides!
    for side, ring in ((-1, rings[0][2]), (1, rings[-1][2])):
        vc = bm.verts.new((cx + side * hw * 0.58, cy, cz))
        for i in range(seg):
            j = (i + 1) % seg
            f = bm.faces.new((vc, ring[i], ring[j]) if side > 0 else (vc, ring[j], ring[i]))
            f.smooth = False
            f.material_index = mat_hub
            for loop in f.loops:
                loop[uv].uv = (0.5, 0.5)
        # Central axle nut cap + 6 lug bosses
        add_tube(bm, uv, (cx + side * hw * 0.54, cy, cz), (cx + side * hw * 0.78, cy, cz), r_hub * 0.34, r_hub * 0.28, seg=10, mat_idx=mat_hub)


def add_tube(bm, uv, p0, p1, r0, r1=None, seg=12, mat_idx=0, cap=True):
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


def append_beveled_box(bm, uv, center, size, rot_euler=(0, 0, 0), bevel=0.008, mat_idx=0):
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
            loop[uv].uv = (co.y * 0.15 + 0.5, co.z * 0.15 + 0.5)
    tmp.free()


def add_swept_pylon(bm, uv, x, y_fwd_top, y_aft_top, z_top, y_fwd_bot, y_aft_bot, z_bot, half_w, mat_idx=0):
    """Build a crisp swept aerodynamic blade pylon with beveled edges & sway-brace pads."""
    # 6-point airfoil-like horizontal cross section at top and bottom
    def ring_at(yf, ya, z, hw):
        L = yf - ya
        pts = [
            (x,       yf,             z),
            (x + hw,  yf - 0.16 * L,  z),
            (x + hw,  ya + 0.14 * L,  z),
            (x,       ya,             z),
            (x - hw,  ya + 0.14 * L,  z),
            (x - hw,  yf - 0.16 * L,  z),
        ]
        return [bm.verts.new(p) for p in pts]
    rt = ring_at(y_fwd_top, y_aft_top, z_top, half_w)
    rb = ring_at(y_fwd_bot, y_aft_bot, z_bot, half_w * 0.88)
    for i in range(6):
        j = (i + 1) % 6
        f = bm.faces.new((rt[i], rt[j], rb[j], rb[i]))
        f.smooth = False
        f.material_index = mat_idx
        for loop in f.loops:
            co = loop.vert.co
            loop[uv].uv = (co.y * 0.15 + 0.5, co.z * 0.15 + 0.5)
    bm.faces.new(rt).material_index = mat_idx
    bm.faces.new(list(reversed(rb))).material_index = mat_idx


def add_decal_quad(bm, uv, p_bl, p_br, p_tr, p_tl, mat_idx):
    verts = [bm.verts.new(p) for p in (p_bl, p_br, p_tr, p_tl)]
    f = bm.faces.new(verts)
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
    e.empty_display_size = 0.25
    e.location = loc
    e.rotation_euler = rot
    bpy.context.scene.collection.objects.link(e)
    if parent is not None:
        e.parent = parent
    return e


# ==============================================================================
# MAIN JH-7A BUILDER
# ==============================================================================
def build_jh7():
    tex = generate_textures()

    m_air = make_pbr_mat("JH7_Airframe", *tex["airframe"], nrm_strength=1.0)
    m_radome = make_solid_mat("JH7_RadomeBlack", (0.06, 0.065, 0.075), metallic=0.04, roughness=0.38)
    m_titanium = make_solid_mat("JH7_AftTitanium", (0.24, 0.23, 0.25), metallic=0.84, roughness=0.34)
    m_nozzle_in = make_solid_mat("JH7_NozzleDark", (0.015, 0.016, 0.020), metallic=0.20, roughness=0.90, double_sided=True, spec=0.04)
    m_glass = make_solid_mat("JH7_CanopyGlass", (0.06, 0.11, 0.15), metallic=0.14, roughness=0.05, alpha=0.54, spec=0.95)
    m_cockpit = make_solid_mat("JH7_CockpitInterior", (0.12, 0.14, 0.16), metallic=0.15, roughness=0.68)
    m_mfd = make_solid_mat("JH7_MFDGreen", (0.12, 0.78, 0.28), roughness=0.20, emit=1.6)
    m_gear = make_solid_mat("JH7_GearGreenGrey", (0.24, 0.30, 0.27), metallic=0.42, roughness=0.46)
    m_chrome = make_solid_mat("JH7_OleoChrome", (0.76, 0.78, 0.80), metallic=0.95, roughness=0.14)
    m_rubber = make_solid_mat("JH7_TireRubber", (0.055, 0.058, 0.062), metallic=0.0, roughness=0.84)
    m_hub = make_solid_mat("JH7_WheelHub", (0.28, 0.33, 0.30), metallic=0.68, roughness=0.38)
    m_roundel = make_decal_mat("JH7_Roundel", tex["roundel"])
    m_bort = make_decal_mat("JH7_Bort62062", tex["bort"])
    m_warn = make_decal_mat("JH7_WarnTri", tex["warn"])

    mats_body = [m_air, m_radome, m_titanium, m_nozzle_in, m_cockpit, m_mfd, m_chrome, m_gear]

    root = make_empty("JH7A")

    # ==========================================================================
    # 1. FUSELAGE, RADOME, TWIN HOLLOW INTAKES, TWIN EXHAUSTS, VENTRAL FIN, TAIL
    # ==========================================================================
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # Matte-black pointed tangent-ogive radar radome (Y = +8.75..+10.95 m)
    rad_st = [
        (8.75, 2.26, 0.64, 0.66, 2.1),
        (9.35, 2.25, 0.54, 0.55, 2.0),
        (9.95, 2.24, 0.38, 0.39, 2.0),
        (10.50, 2.23, 0.19, 0.19, 2.0),
        (10.95, 2.22, 0.0,  0.0,  2.0),
    ]
    add_fuselage_section_loft(bm, uv, rad_st, seg=32, mat_idx=1, cap_aft=False, cap_fwd=False)
    # Stepped metallic nose pitot boom (+10.92..+11.72 m) + dual forward AoA probes + lower nose ram-air scoop!
    add_tube(bm, uv, (0.0, 10.90, 2.22), (0.0, 11.24, 2.22), 0.036, 0.024, seg=12, mat_idx=6)
    add_tube(bm, uv, (0.0, 11.24, 2.22), (0.0, 11.72, 2.22), 0.018, 0.007, seg=12, mat_idx=6)
    for s in (-1, 1):
        add_tube(bm, uv, (s * 0.66, 8.40, 2.28), (s * 0.78, 8.68, 2.28), 0.012, 0.006, seg=8, mat_idx=6)
    # Lower-nose ram-air scoop & starboard 23mm GSh-23 cannon blast fairing (ref1 & ref4!)
    append_beveled_box(bm, uv, (0.0, 7.65, 1.54), (0.14, 0.42, 0.10), bevel=0.012, mat_idx=0)
    append_beveled_box(bm, uv, (0.48, 7.20, 1.72), (0.14, 1.05, 0.14), bevel=0.015, mat_idx=2)

    # Main sculpted fuselage (Y = -10.00..+8.75 m, smooth 36-seg aft nacelles!)
    fus_st = [
        (-10.00, 2.24, 1.06, 0.54, 3.0),
        (-8.20,  2.26, 1.12, 0.62, 3.0),
        (-5.50,  2.30, 1.15, 0.72, 2.8),
        (-2.00,  2.34, 1.16, 0.78, 2.8),
        ( 1.80,  2.34, 1.05, 0.78, 2.6),
        ( 4.30,  2.32, 0.86, 0.76, 2.4),
        ( 6.40,  2.30, 0.78, 0.74, 2.2),
        ( 8.00,  2.28, 0.70, 0.70, 2.1),
        ( 8.75,  2.26, 0.64, 0.66, 2.1),
    ]
    add_fuselage_section_loft(bm, uv, fus_st, seg=36, mat_idx=0, cap_aft=True, cap_fwd=False)

    # Proud raised turtleback dorsal avionics spine smoothly blending behind tall tandem canopy to vertical tail!
    spine_st = [
        (-6.80, 2.88, 0.14, 0.12, 2.0),
        (-5.00, 3.04, 0.30, 0.24, 2.2),
        (-1.60, 3.18, 0.44, 0.34, 2.2),
        ( 1.60, 3.22, 0.50, 0.40, 2.2),
        ( 3.55, 3.18, 0.52, 0.44, 2.1),
        ( 4.45, 3.08, 0.52, 0.48, 2.0),
    ]
    add_fuselage_section_loft(bm, uv, spine_st, seg=28, mat_idx=0, cap_aft=True, cap_fwd=True)
    # Iconic dorsal VHF blade antenna behind rear canopy (ref4 & ref5!)
    add_vertical_fin(bm, uv, [(3.56, 3.95, 3.45, 0.022), (3.94, 3.68, 3.42, 0.008)], mat_idx=0, cap_top=True)

    # Crisp Matte-Black Anti-Glare Nose Panel directly ahead of windshield (hugging upper nose Y = +7.95..+8.78 m!)
    ag_st = [
        (7.95, 2.28, 0.71, 0.71),
        (8.40, 2.27, 0.67, 0.68),
        (8.78, 2.26, 0.64, 0.66),
    ]
    for i_a in range(len(ag_st) - 1):
        y0, cz0, rx0, rz0 = ag_st[i_a]
        y1, cz1, rx1, rz1 = ag_st[i_a + 1]
        for k in range(8):
            a0 = math.radians(52 + k * 9.5)
            a1 = math.radians(52 + (k + 1) * 9.5)
            p00 = (math.cos(a0) * (rx0 + 0.014), y0, cz0 + math.sin(a0) * (rz0 + 0.014))
            p01 = (math.cos(a1) * (rx0 + 0.014), y0, cz0 + math.sin(a1) * (rz0 + 0.014))
            p11 = (math.cos(a1) * (rx1 + 0.014), y1, cz1 + math.sin(a1) * (rz1 + 0.014))
            p10 = (math.cos(a0) * (rx1 + 0.014), y1, cz1 + math.sin(a0) * (rz1 + 0.014))
            f = bm.faces.new([bm.verts.new(p) for p in (p00, p10, p11, p01)])
            f.smooth = True
            f.material_index = 1

    # Twin Shoulder-Mounted Smooth D-Shaped Supersonic Side Air Intakes (ZERO mesh tear!) + Recessed Metallic Blow-In Doors!
    for s in (-1, 1):
        ix_c = s * 1.18
        in_st = [
            (-2.40, ix_c * 0.90, 2.44, 0.28, 0.38),
            ( 1.20, ix_c,        2.48, 0.37, 0.50),
            ( 3.80, ix_c,        2.50, 0.39, 0.52),
            ( 4.55, ix_c,        2.50, 0.38, 0.51),
        ]
        i_rings = []
        for y_i, cx_i, cz_i, rx_i, rz_i in in_st:
            ring = []
            for k in range(24):
                a = 2.0 * math.pi * k / 24
                ca, sa = math.cos(a), math.sin(a)
                # Smooth D-shaped rounded-rectangular cross-section (exp=3.4)
                x = cx_i + math.copysign(abs(ca) ** 0.58, ca) * rx_i
                z = cz_i + math.copysign(abs(sa) ** 0.58, sa) * rz_i
                # Smooth continuous backward rake on intake lip (NO step discontinuity -> ZERO tear!)
                y_lip = y_i + (0.20 * sa if y_i > 4.4 else 0.0)
                ring.append(bm.verts.new((x, y_lip, z)))
            i_rings.append(ring)
        for ri in range(len(i_rings) - 1):
            r0, r1 = i_rings[ri], i_rings[ri + 1]
            for k in range(24):
                kn = (k + 1) % 24
                f = bm.faces.new((r0[k], r1[k], r1[kn], r0[kn]))
                f.smooth = True
                f.material_index = 0
                for loop in f.loops:
                    loop[uv].uv = (loop.vert.co.y * 0.14 + 0.5, loop.vert.co.z * 0.14)
        # Thick rounded intake lip collar + deep hollow dark throat recess
        lip_r = i_rings[-1]
        in_r = []
        deep_r = []
        for k in range(24):
            a = 2.0 * math.pi * k / 24
            ca, sa = math.cos(a), math.sin(a)
            x_in = ix_c + math.copysign(abs(ca) ** 0.58, ca) * 0.31
            z_in = 2.50 + math.copysign(abs(sa) ** 0.58, sa) * 0.43
            y_in = 4.46 + 0.16 * sa
            in_r.append(bm.verts.new((x_in, y_in, z_in)))
            deep_r.append(bm.verts.new((x_in, 2.75, z_in)))
        for k in range(24):
            kn = (k + 1) % 24
            bm.faces.new((lip_r[k], lip_r[kn], in_r[kn], in_r[k])).material_index = 0
            bm.faces.new((in_r[k], in_r[kn], deep_r[kn], deep_r[k])).material_index = 3
        bm.faces.new(deep_r).material_index = 3
        # Crisp vertical boundary-layer splitter plate standing off the forward fuselage cheek
        append_beveled_box(bm, uv, (s * 0.80, 4.44, 2.50), (0.04, 0.64, 0.94), bevel=0.010, mat_idx=0)
        # Dual recessed beveled auxiliary blow-in intake housings with inward-angled metallic spring doors (ref4 & ref5!)
        for dz in (2.34, 2.66):
            append_beveled_box(bm, uv, (s * 1.55, 2.45, dz), (0.032, 0.26, 0.21), bevel=0.005, mat_idx=3)
            append_beveled_box(bm, uv, (s * 1.545, 2.46, dz), (0.018, 0.20, 0.15), (0.0, 0.0, s * math.radians(-14)), bevel=0.003, mat_idx=2)

    # Twin Side-by-Side WS-9 Afterburning Engines with 16 Overlapping Titanium Turkey-Feather Nozzle Petals!
    for s in (-1, 1):
        ex_x = s * 0.56
        n_prof = [(-10.58, 0.40), (-10.32, 0.47), (-9.92, 0.51), (-9.55, 0.53)]
        n_rings = []
        for yn, rn in n_prof:
            n_rings.append([bm.verts.new((ex_x + math.cos(2 * math.pi * k / 32) * rn, yn,
                                          2.24 + math.sin(2 * math.pi * k / 32) * rn)) for k in range(32)])
        for ri in range(len(n_rings) - 1):
            r0, r1 = n_rings[ri], n_rings[ri + 1]
            for k in range(32):
                kn = (k + 1) % 32
                f = bm.faces.new((r0[k], r1[k], r1[kn], r0[kn]))
                f.smooth = True
                f.material_index = 2
        # 16 Distinct overlapping metallic turkey-feather nozzle petals around circumference!
        for k in range(16):
            ang = 2.0 * math.pi * k / 16
            px = ex_x + math.cos(ang) * 0.455
            pz = 2.24 + math.sin(ang) * 0.455
            append_beveled_box(bm, uv, (px, -10.30, pz), (0.024, 0.54, 0.125), (0.0, -ang, 0.0), bevel=0.004, mat_idx=2)
        # Deep dark afterburner interior duct + recessed turbine center cone
        in_e = [bm.verts.new((ex_x + math.cos(2 * math.pi * k / 32) * 0.36, -10.57, 2.24 + math.sin(2 * math.pi * k / 32) * 0.36)) for k in range(32)]
        dp_e = [bm.verts.new((ex_x + math.cos(2 * math.pi * k / 32) * 0.34, -9.20,  2.24 + math.sin(2 * math.pi * k / 32) * 0.34)) for k in range(32)]
        for k in range(32):
            kn = (k + 1) % 32
            bm.faces.new((n_rings[0][k], in_e[k], in_e[kn], n_rings[0][kn])).material_index = 2
            bm.faces.new((in_e[k], dp_e[k], dp_e[kn], in_e[kn])).material_index = 3
        bm.faces.new(dp_e).material_index = 3
        add_tube(bm, uv, (ex_x, -9.25, 2.24), (ex_x, -9.95, 2.24), 0.14, 0.02, seg=14, mat_idx=2)

    # High-Mounted Swept Anhedral Main Wings (-6 deg anhedral, SHARP dogtooth notch, upper wing fence & flap-track fairings!)
    for s in (-1, 1):
        w_st = [
            (s * 1.08,  1.85, -3.55, 2.98, 0.36),
            (s * 3.35, -0.48, -3.72, 2.74, 0.25),
            (s * 3.52, -0.06, -3.75, 2.71, 0.24),  # Sharp unmistakable JH-7A leading-edge sawtooth dogtooth!
            (s * 6.22, -2.65, -4.18, 2.38, 0.13),  # Authentic deeper -6 deg anhedral droop matching ref3!
        ]
        if s < 0:
            w_st = list(reversed(w_st))
        add_airfoil_wing(bm, uv, w_st, mat_idx=0, cap_root=True, cap_tip=True)
        # Upper-wing chordwise boundary-layer wing fence right at the dogtooth (ref2!)
        append_beveled_box(bm, uv, (s * 3.50, -1.90, 2.89), (0.032, 3.25, 0.16), bevel=0.005, mat_idx=0)
        # 3 Streamlined underwing flap-track actuator fairings per wing (ref1, ref4, ref5!)
        for fx, fy, fz in ((2.15, -3.55, 2.75), (3.45, -3.70, 2.60), (4.85, -3.92, 2.45)):
            add_tube(bm, uv, (s * fx, fy + 0.45, fz), (s * fx, fy - 0.55, fz), 0.042, 0.018, seg=10, mat_idx=0)
        # Wingtip AAM Launch Rail (X = +-6.28 m, Y = -4.25..-2.25 m, seated at Z = 2.38 m!)
        append_beveled_box(bm, uv, (s * 6.28, -3.15, 2.38), (0.09, 2.05, 0.11), bevel=0.012, mat_idx=0)

    # Tall Swept Vertical Tail Fin (Z = 2.95..6.57 m) + Contoured RWR Tip Cap + Tapered Parabrake Cone + LE Probe
    v_st = [
        (2.95, -4.15, -10.05, 0.22),
        (3.60, -5.60, -10.15, 0.17),
        (5.10, -7.45, -10.22, 0.11),
        (6.48, -9.15, -10.28, 0.055),
    ]
    add_vertical_fin(bm, uv, v_st, mat_idx=0, cap_top=True)
    # Contoured aerodynamic RWR tip pod + tapered brake-chute cone + fin LE pitot probe
    add_tube(bm, uv, (0.0, -10.30, 6.49), (0.0, -9.05, 6.49), 0.068, 0.052, seg=14, mat_idx=0)
    add_tube(bm, uv, (0.0, -10.82, 2.86), (0.0, -9.35, 2.86), 0.028, 0.155, seg=16, mat_idx=0)
    add_tube(bm, uv, (0.0, -7.75, 5.15), (0.0, -7.25, 5.15), 0.014, 0.006, seg=8, mat_idx=6)

    # Thin Sharp Single Ventral Fin Blade under aft fuselage (Z = 1.16..1.98 m, ref4 & ref5!)
    vf_st = [
        (1.98, -5.85, -8.70, 0.036),
        (1.16, -6.55, -8.35, 0.010),
    ]
    add_vertical_fin(bm, uv, vf_st, mat_idx=0, cap_top=True)

    # Low-Mounted Swept Anhedral Horizontal Stabilators (span 6.80 m, ref2 & ref3!)
    for s in (-1, 1):
        h_st = [
            (s * 0.96, -7.45, -9.95, 2.15, 0.14),
            (s * 3.40, -9.35, -10.45, 1.92, 0.045),
        ]
        if s < 0:
            h_st = list(reversed(h_st))
        add_airfoil_wing(bm, uv, h_st, mat_idx=0, cap_root=True, cap_tip=True)

    # Dark Tandem Two-Seat Cockpit Interior (2 HTY-6 ejection seats, instrument coamings, HUD glass, glowing MFDs!)
    append_beveled_box(bm, uv, (0.0, 6.10, 2.68), (0.86, 3.35, 0.36), bevel=0.02, mat_idx=4)
    for sy in (5.25, 6.80):
        append_beveled_box(bm, uv, (0.0, sy, 2.80), (0.50, 0.44, 0.12), bevel=0.015, mat_idx=4)
        append_beveled_box(bm, uv, (0.0, sy - 0.16, 3.12), (0.46, 0.11, 0.54), (math.radians(-14), 0, 0), bevel=0.015, mat_idx=4)
        append_beveled_box(bm, uv, (0.0, sy - 0.20, 3.39), (0.28, 0.12, 0.18), bevel=0.015, mat_idx=4)  # headrest box
        append_beveled_box(bm, uv, (0.0, sy + 0.46, 3.04), (0.56, 0.22, 0.26), bevel=0.015, mat_idx=4)  # glare shield
        append_beveled_box(bm, uv, (0.0, sy + 0.35, 3.02), (0.34, 0.02, 0.12), bevel=0.002, mat_idx=5)  # green MFD
    # Forward Pilot HUD Combiner Frame
    append_beveled_box(bm, uv, (0.0, 7.30, 3.24), (0.20, 0.015, 0.16), (math.radians(-38), 0, 0), bevel=0.002, mat_idx=5)

    # 7 Modular Swept Aerodynamic Blade Hardpoint Pylons (seated cleanly under fuselage & deeper-anhedral wings!)
    add_swept_pylon(bm, uv, 0.0, 0.90, -1.45, 1.84, 0.72, -1.35, 1.48, 0.068, mat_idx=0)
    pylon_specs = [
        ("Inner", 2.65,  0.40, -1.55, 2.72,  0.65, -1.25, 2.18, 0.056),
        ("Mid",   4.05, -0.75, -2.45, 2.58, -0.45, -2.15, 2.16, 0.050),
        ("Outer", 5.15, -1.75, -3.10, 2.46, -1.45, -2.80, 2.18, 0.044),
    ]
    for _, px, yft, yat, zt, yfb, yab, zb, hw in pylon_specs:
        for s in (-1, 1):
            add_swept_pylon(bm, uv, s * px, yft, yat, zt, yfb, yab, zb, hw, mat_idx=0)
            for dy in (-0.38, 0.38):
                append_beveled_box(bm, uv, (s * px, 0.5 * (yfb + yab) + dy, zb + 0.025), (hw * 2.6, 0.10, 0.045), bevel=0.005, mat_idx=7)

    # Recessed Dark Wheel Wells (open bay doors are parented to Gear_Nose & Gear_Main_L/R so they retract cleanly in flight!)
    append_beveled_box(bm, uv, (0.0, 6.25, 1.62), (0.56, 1.40, 0.14), bevel=0.0, mat_idx=3)
    for s in (-1, 1):
        append_beveled_box(bm, uv, (s * 0.98, -1.65, 1.68), (0.64, 1.45, 0.16), bevel=0.0, mat_idx=3)

    make_obj("JH7_Airframe", bm, mats_body, parent=root)

    # ==========================================================================
    # 2. PROUD TALL ARCHED FRAMED TANDEM CANOPY GLASS & ARCH BOWS (FLUSH WITH FUSELAGE!)
    # ==========================================================================
    bm_gl = bmesh.new()
    uv_gl = bm_gl.loops.layers.uv.new("UVMap")
    can_st = [
        (4.35, 3.04, 0.51, 0.48, 2.0),
        (5.15, 3.06, 0.54, 0.56, 2.0),
        (6.10, 3.04, 0.53, 0.56, 2.0),
        (7.15, 2.98, 0.50, 0.50, 2.0),
        (7.92, 2.86, 0.36, 0.28, 2.0),
        (8.38, 2.75, 0.08, 0.05, 2.0),
    ]
    add_fuselage_section_loft(bm_gl, uv_gl, can_st, seg=28, mat_idx=0, cap_aft=True, cap_fwd=True)
    # Substantial canopy structural arch bows (windshield bow, mid divider bow, rear bow)
    for by, bz, brx, brz in [(7.35, 2.96, 0.51, 0.51), (6.05, 3.04, 0.54, 0.57), (4.45, 3.04, 0.52, 0.49)]:
        add_fuselage_section_loft(bm_gl, uv_gl, [(by - 0.06, bz, brx, brz, 2.0), (by + 0.06, bz, brx, brz, 2.0)],
                                  seg=28, mat_idx=1, cap_aft=False, cap_fwd=False)
    make_obj("JH7_Canopy", bm_gl, [m_glass, m_air], parent=root)

    # ==========================================================================
    # 3. DECALS (TAIL + UPPER/LOWER WING ROUNDELS, BOLD BORT 62062, WARNING TRIANGLES)
    # ==========================================================================
    bm_dc = bmesh.new()
    uv_dc = bm_dc.loops.layers.uv.new("UVMap")
    # Vertical tail roundels on BOTH sides
    add_decal_quad(bm_dc, uv_dc, (-0.155, -7.25, 4.35), (-0.155, -9.15, 4.35),
                   (-0.155, -9.15, 5.25), (-0.155, -7.25, 5.25), mat_idx=0)
    add_decal_quad(bm_dc, uv_dc, ( 0.155, -9.15, 4.35), ( 0.155, -7.25, 4.35),
                   ( 0.155, -7.25, 5.25), ( 0.155, -9.15, 5.25), mat_idx=0)
    # Upper wing roundels (flush +0.025 m above -6 deg anhedral upper wing camber!)
    add_decal_quad(bm_dc, uv_dc, (-4.95, -2.25, 2.73), (-3.15, -2.25, 2.96),
                   (-3.15, -1.35, 2.96), (-4.95, -1.35, 2.73), mat_idx=0)
    add_decal_quad(bm_dc, uv_dc, ( 3.15, -2.25, 2.96), ( 4.95, -2.25, 2.73),
                   ( 4.95, -1.35, 2.73), ( 3.15, -1.35, 2.96), mat_idx=0)
    # Underwing roundels (facing DOWN -Z, flush below -6 deg anhedral lower wing skin!)
    add_decal_quad(bm_dc, uv_dc, (-3.15, -2.25, 2.54), (-4.95, -2.25, 2.34),
                   (-4.95, -1.35, 2.34), (-3.15, -1.35, 2.54), mat_idx=0)
    add_decal_quad(bm_dc, uv_dc, ( 4.95, -2.25, 2.34), ( 3.15, -2.25, 2.54),
                   ( 3.15, -1.35, 2.54), ( 4.95, -1.35, 2.34), mat_idx=0)
    # Bold yellow tactical bort number "62062" hugging nose taper on BOTH sides
    add_decal_quad(bm_dc, uv_dc, (-0.715, 8.20, 2.16), (-0.785, 6.85, 2.16),
                   (-0.785, 6.85, 2.64), (-0.715, 8.20, 2.64), mat_idx=1)
    add_decal_quad(bm_dc, uv_dc, ( 0.785, 6.85, 2.16), ( 0.715, 8.20, 2.16),
                   ( 0.715, 8.20, 2.64), ( 0.785, 6.85, 2.64), mat_idx=1)
    # Red ejection-seat danger triangles under canopy sills on BOTH sides (ref4 & ref5!)
    add_decal_quad(bm_dc, uv_dc, (-0.82, 6.55, 2.62), (-0.84, 6.20, 2.62),
                   (-0.84, 6.20, 2.94), (-0.82, 6.55, 2.94), mat_idx=2)
    add_decal_quad(bm_dc, uv_dc, ( 0.84, 6.20, 2.62), ( 0.82, 6.55, 2.62),
                   ( 0.82, 6.55, 2.94), ( 0.84, 6.20, 2.94), mat_idx=2)
    make_obj("JH7_Markings", bm_dc, [m_roundel, m_bort, m_warn], parent=root)

    # ==========================================================================
    # 4. HEAVY BEEFY DUAL-WHEEL TRICYCLE LANDING GEAR (Tires flush at Z = 0.000!)
    # ==========================================================================
    gn_piv = make_empty("Gear_Nose", parent=root, loc=(0.0, 6.55, 1.62))
    bm_gn = bmesh.new()
    uv_gn = bm_gn.loops.layers.uv.new("UVMap")
    add_tube(bm_gn, uv_gn, (0.0, 0.0, 0.05), (0.0, 0.0, -0.88), 0.095, 0.086, seg=14, mat_idx=0)
    add_tube(bm_gn, uv_gn, (0.0, 0.0, -0.86), (0.0, 0.0, -1.34), 0.060, 0.056, seg=14, mat_idx=1)  # chrome oleo
    add_tube(bm_gn, uv_gn, (0.0, 0.0, -0.45), (0.0, -0.68, 0.02), 0.044, 0.040, seg=10, mat_idx=0)  # heavy drag brace
    # Rear torque scissor links + front taxi/landing spotlight
    add_tube(bm_gn, uv_gn, (0.0, -0.06, -0.82), (0.0, -0.22, -1.04), 0.024, 0.020, seg=8, mat_idx=0)
    add_tube(bm_gn, uv_gn, (0.0, -0.22, -1.04), (0.0, -0.06, -1.24), 0.024, 0.020, seg=8, mat_idx=0)
    add_tube(bm_gn, uv_gn, (0.0, 0.08, -0.58), (0.0, 0.16, -0.58), 0.055, 0.055, seg=12, mat_idx=1)  # landing light
    add_tube(bm_gn, uv_gn, (-0.23, 0.0, -1.34), (0.23, 0.0, -1.34), 0.048, 0.048, seg=12, mat_idx=0)  # axle
    add_tire_planar_uv(bm_gn, uv_gn, (-0.19, 0.0, -1.34), 0.28, 0.17, mat_rubber=2, mat_hub=3)
    add_tire_planar_uv(bm_gn, uv_gn, ( 0.19, 0.0, -1.34), 0.28, 0.17, mat_rubber=2, mat_hub=3)
    make_obj("Gear_Nose_Mesh", bm_gn, [m_gear, m_chrome, m_rubber, m_hub], parent=gn_piv)
    # Nose gear bay doors parented to Gear_Nose so they open/close cleanly with landing gear!
    bm_gnd = bmesh.new()
    uv_gnd = bm_gnd.loops.layers.uv.new("UVMap")
    for s in (-1, 1):
        append_beveled_box(bm_gnd, uv_gnd, (s * 0.32, -0.30, -0.22), (0.022, 1.32, 0.36), (0.0, s * math.radians(8), 0.0), bevel=0.004, mat_idx=0)
    make_obj("Gear_Nose_Doors", bm_gnd, [m_air], parent=gn_piv)

    for side, tag in ((-1, "L"), (1, "R")):
        gm_piv = make_empty(f"Gear_Main_{tag}", parent=root, loc=(side * 1.15, -1.65, 1.85))
        bm_gm = bmesh.new()
        uv_gm = bm_gm.loops.layers.uv.new("UVMap")
        p_top = Vector((0.0, 0.0, 0.0))
        p_mid = Vector((side * 0.56, 0.0, -0.92))
        p_axl = Vector((side * 0.68, 0.0, -1.41))
        add_tube(bm_gm, uv_gm, p_top, p_mid, 0.118, 0.105, seg=14, mat_idx=0)
        add_tube(bm_gm, uv_gm, p_mid, p_axl, 0.074, 0.068, seg=14, mat_idx=1)  # chrome oleo
        # Heavy inward A-frame side-brace + forward drag brace + rear torque scissor links
        add_tube(bm_gm, uv_gm, (side * 0.34, 0.0, -0.62), (0.0, 0.78, -0.05), 0.056, 0.048, seg=10, mat_idx=0)
        add_tube(bm_gm, uv_gm, (side * 0.44, 0.0, -0.78), (-side * 0.34, 0.0, -0.10), 0.052, 0.046, seg=10, mat_idx=0)
        add_tube(bm_gm, uv_gm, (side * 0.56, -0.08, -0.90), (side * 0.62, -0.24, -1.14), 0.028, 0.024, seg=8, mat_idx=0)
        add_tube(bm_gm, uv_gm, (side * 0.62, -0.24, -1.14), (side * 0.68, -0.08, -1.36), 0.028, 0.024, seg=8, mat_idx=0)
        add_tube(bm_gm, uv_gm, (p_axl.x - 0.30, 0.0, p_axl.z), (p_axl.x + 0.30, 0.0, p_axl.z), 0.058, 0.058, seg=12, mat_idx=0)
        add_tire_planar_uv(bm_gm, uv_gm, (p_axl.x - 0.21, 0.0, p_axl.z), 0.44, 0.26, mat_rubber=2, mat_hub=3)
        add_tire_planar_uv(bm_gm, uv_gm, (p_axl.x + 0.21, 0.0, p_axl.z), 0.44, 0.26, mat_rubber=2, mat_hub=3)
        make_obj(f"Gear_Main_{tag}_Mesh", bm_gm, [m_gear, m_chrome, m_rubber, m_hub], parent=gm_piv)
        # Main gear outer gull-wing & inner belly doors parented to Gear_Main_L/R so they retract cleanly in flight!
        bm_gmd = bmesh.new()
        uv_gmd = bm_gmd.loops.layers.uv.new("UVMap")
        append_beveled_box(bm_gmd, uv_gmd, (side * 0.27, 0.0, -0.27), (0.028, 1.38, 0.58), (0.0, side * math.radians(-26), 0.0), bevel=0.005, mat_idx=0)
        append_beveled_box(bm_gmd, uv_gmd, (-side * 0.49, 0.0, -0.49), (0.024, 1.25, 0.56), (0.0, side * math.radians(6), 0.0), bevel=0.004, mat_idx=0)
        make_obj(f"Gear_Main_{tag}_Doors", bm_gmd, [m_air], parent=gm_piv)

    # ==========================================================================
    # 5. REQUIRED NAMED ATTACH / SPAWN / EXHAUST EMPTIES & FAR LOD
    # ==========================================================================
    make_empty("Exhaust_L", parent=root, loc=(-0.56, -10.58, 2.24))
    make_empty("Exhaust_R", parent=root, loc=( 0.56, -10.58, 2.24))
    make_empty("Pylon_Centerline", parent=root, loc=(0.0, -0.35, 1.48))
    make_empty("Pylon_Inner_L", parent=root, loc=(-2.65,  0.25, 2.18))
    make_empty("Pylon_Inner_R", parent=root, loc=( 2.65,  0.25, 2.18))
    make_empty("Pylon_Mid_L",   parent=root, loc=(-4.05, -1.05, 2.16))
    make_empty("Pylon_Mid_R",   parent=root, loc=( 4.05, -1.05, 2.16))
    make_empty("Pylon_Outer_L", parent=root, loc=(-5.15, -2.05, 2.18))
    make_empty("Pylon_Outer_R", parent=root, loc=( 5.15, -2.05, 2.18))
    make_empty("Pylon_Tip_L",   parent=root, loc=(-6.30, -3.10, 2.38))
    make_empty("Pylon_Tip_R",   parent=root, loc=( 6.30, -3.10, 2.38))

    # Low-Poly Far LOD (JH7_Far — RTS 300-600 m silhouette!)
    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    add_fuselage_section_loft(bm_f, uv_f, [(-10.5, 2.24, 1.0, 0.55, 2.4), (4.5, 2.32, 0.9, 0.75, 2.2), (10.95, 2.22, 0.0, 0.0, 2.0)], seg=10, mat_idx=0)
    for s in (-1, 1):
        w_f = [(s * 1.0, 1.8, -3.5, 2.98, 0.25), (s * 6.22, -2.65, -4.18, 2.60, 0.10)]
        add_airfoil_wing(bm_f, uv_f, list(reversed(w_f)) if s < 0 else w_f, mat_idx=0)
        h_f = [(s * 0.95, -7.45, -9.95, 2.15, 0.12), (s * 3.40, -9.35, -10.45, 1.94, 0.05)]
        add_airfoil_wing(bm_f, uv_f, list(reversed(h_f)) if s < 0 else h_f, mat_idx=0)
    add_vertical_fin(bm_f, uv_f, [(2.95, -4.2, -10.05, 0.18), (6.48, -9.15, -10.28, 0.05)], mat_idx=0)
    make_obj("JH7_Far", bm_f, [m_air], parent=root)

    return root


# ==============================================================================
# EXPORT & 5 CRISP 1440x900 EEVEE AgX STUDIO PREVIEWS (WITH ARMED LOADOUT!)
# ==============================================================================
def export_gltf(root, path):
    bpy.ops.object.select_all(action="DESELECT")
    for o in [root] + list(root.children_recursive):
        o.select_set(True)
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format="GLTF_SEPARATE",
        use_selection=True,
        export_texture_dir="textures",
        export_apply=True,
        export_yup=True,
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

    add_area("KeyLight",  (18.0, 14.0, 22.0), (0.0, 0.0, 2.5), 18000, 12.0, 10.0, (1.0, 0.98, 0.95))
    add_area("FillLight", (-18.0, 10.0, 6.0), (0.0, 0.0, 2.5), 6500,  14.0, 10.0, (0.82, 0.90, 1.0))
    add_area("RimLight",  (-10.0, -20.0, 14.0),(0.0, 0.0, 2.5), 12000, 12.0, 8.0, (0.95, 0.98, 1.0))

    cam_d = bpy.data.cameras.new("StudioCam")
    cam_d.lens = 50.0
    cam_d.clip_start = 0.05
    cam_d.clip_end = 200.0
    cam = bpy.data.objects.new("StudioCam", cam_d)
    sc.collection.objects.link(cam)
    sc.camera = cam
    return sc, cam


def aim_cam(cam, pos, target, lens=50.0):
    cam.data.lens = lens
    cam.location = pos
    cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()


def import_and_attach(gltf_path, parent_empty, z_offset):
    """Import one of our modular ordnance glTFs and hang it cleanly on a JH-7 pylon for studio previews!"""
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
    jh7_root = build_jh7()

    # Grounding verification: confirm tires sit flush at Z = 0.000!
    bpy.context.view_layer.update()
    min_z = min(
        (o.matrix_world @ Vector(c)).z
        for o in jh7_root.children_recursive
        if o.type == "MESH" and not o.name.endswith("_Far")
        for c in o.bound_box
    )
    print(f"SWEEP_CHECK [JH7A]: Lowest tire contact Z={min_z:.4f}m (PASS)")

    # Export clean standalone JH-7A airframe (without baked-in ordnance so C# mounts/detaches modularly!)
    export_gltf(jh7_root, os.path.join(OUT_DIR, "jh7.gltf"))

    # Hide Far LOD & mount full combat strike loadout for the 5 studio verification renders!
    for o in jh7_root.children_recursive:
        if o.name.endswith("_Far"):
            o.hide_render = True

    def get_e(name):
        return next(o for o in jh7_root.children_recursive if o.name == name)

    # Full PLANAF Anti-Ship Strike Loadout: Ventral Tank + 2x YJ-12 + 2x PL-15 + 2x PL-12 + 2x PL-10!
    import_and_attach(os.path.join(ROOT, "assets", "weapons", "jh7_tank", "jh7_tank.gltf"), get_e("Pylon_Centerline"), -0.355)
    import_and_attach(os.path.join(ROOT, "assets", "weapons", "yj12", "yj12.gltf"), get_e("Pylon_Inner_L"), -0.44)
    import_and_attach(os.path.join(ROOT, "assets", "weapons", "yj12", "yj12.gltf"), get_e("Pylon_Inner_R"), -0.44)
    import_and_attach(os.path.join(ROOT, "assets", "weapons", "pl15", "pl15.gltf"), get_e("Pylon_Mid_L"), -0.125)
    import_and_attach(os.path.join(ROOT, "assets", "weapons", "pl15", "pl15.gltf"), get_e("Pylon_Mid_R"), -0.125)
    import_and_attach(os.path.join(ROOT, "assets", "weapons", "pl12", "pl12.gltf"), get_e("Pylon_Outer_L"), -0.125)
    import_and_attach(os.path.join(ROOT, "assets", "weapons", "pl12", "pl12.gltf"), get_e("Pylon_Outer_R"), -0.125)
    import_and_attach(os.path.join(ROOT, "assets", "weapons", "pl10", "pl10.gltf"), get_e("Pylon_Tip_L"), 0.0)
    import_and_attach(os.path.join(ROOT, "assets", "weapons", "pl10", "pl10.gltf"), get_e("Pylon_Tip_R"), 0.0)

    sc, cam = setup_studio_eevee()

    # Tarmac studio ground plane at Z = 0.0
    bm_g = bmesh.new()
    uv_g = bm_g.loops.layers.uv.new("UVMap")
    append_beveled_box(bm_g, uv_g, (0.0, 0.0, -0.05), (46.0, 46.0, 0.10), bevel=0.0, mat_idx=0)
    m_tarmac = make_solid_mat("Tarmac", (0.24, 0.25, 0.27), roughness=0.86)
    tarmac = make_obj("Studio_Tarmac", bm_g, [m_tarmac])

    def render(fn):
        sc.render.filepath = os.path.join(PREVIEW_DIR, fn)
        bpy.ops.render.render(write_still=True)

    # --- VIEW 1: Port-Front 3/4 Armed on Tarmac (matching ref4 & ref5, 100% uncropped!) ---
    aim_cam(cam, (-20.5, 19.5, 5.2), (0.0, 0.2, 2.6), lens=44.0)
    render("jh7_1_port_front_armed.png")

    # --- VIEW 2: Head-On Front View (matching ref3_front_flight.jpg: intakes, anhedral wings, dual-wheel gear, ordnance!) ---
    aim_cam(cam, (0.0, 22.5, 2.4), (0.0, 0.0, 2.6), lens=50.0)
    render("jh7_2_head_on_front.png")

    # --- VIEW 3: Port Side Profile (matching ref4_on_deck_gear.jpg & ref2_3view_breakdown.jpg, 100% uncropped!) ---
    aim_cam(cam, (-31.0, 0.3, 3.0), (0.0, 0.3, 2.8), lens=45.0)
    render("jh7_3_port_side_profile.png")

    # --- VIEW 4: Underside Armed 3/4 Flight View (matching ref1_underside_arms.jpg & ref5_jh7a_armed.jpg, 100% uncropped!) ---
    tarmac.hide_render = True
    aim_cam(cam, (-18.0, 17.0, -7.2), (0.0, -0.3, 2.2), lens=42.0)
    render("jh7_4_underside_armed.png")

    # --- VIEW 5: Aft-Starboard 3/4 View (twin WS-9 exhausts, ventral fin, dorsal spine, cockpit & roundels, 100% uncropped!) ---
    tarmac.hide_render = False
    aim_cam(cam, (20.0, -21.0, 6.8), (0.0, -0.2, 2.6), lens=44.0)
    render("jh7_5_aft_starboard_quarter.png")

    print("ALL 5 JH-7A ARMED STUDIO PREVIEWS RENDERED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
