r"""PLANAF Modular Ordnance Suite (Pass 2 AAA): PL-10, PL-12, PL-15 AAMs, YJ-12 AShM, and JH-7 Ventral Tank.

Built for Naval Wargame in headless Blender 5.2 (bpy).
Outputs 5 standalone modular glTF assets:
  - assets/weapons/pl10/pl10.gltf          (PL-10 short-range IIR AAM: 3.00 m x 0.160 m)
  - assets/weapons/pl12/pl12.gltf          (PL-12 medium-range active radar AAM: 3.93 m x 0.203 m)
  - assets/weapons/pl15/pl15.gltf          (PL-15 long-range BVRAAM: 4.00 m x 0.203 m)
  - assets/weapons/yj12/yj12.gltf          (YJ-12 supersonic ramjet AShM: 6.30 m x 0.600 m)
  - assets/weapons/jh7_tank/jh7_tank.gltf  (JH-7A 1,400 L detachable ventral drop tank: 4.55 m x 0.620 m)

Usage:
  D:\Blender\blender.exe -b --python "D:\Naval Wargame\tools\blender\plan_ordnance\build_plan_ordnance.py"
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
PREVIEW_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"
os.makedirs(PREVIEW_DIR, exist_ok=True)

# ==============================================================================
# PURE-NUMPY VECTOR STENCIL & PBR TEXTURE ENGINE
# ==============================================================================
FONT_STROKES = {
    "A": [((0, 6), (2, 0)), ((2, 0), (4, 6)), ((0.8, 4), (3.2, 4))],
    "C": [((4, 1), (3, 0)), ((3, 0), (1, 0)), ((1, 0), (0, 1)), ((0, 1), (0, 5)), ((0, 5), (1, 6)), ((1, 6), (3, 6)), ((3, 6), (4, 5))],
    "D": [((0, 0), (0, 6)), ((0, 0), (2.5, 0)), ((2.5, 0), (4, 1.5)), ((4, 1.5), (4, 4.5)), ((4, 4.5), (2.5, 6)), ((2.5, 6), (0, 6))],
    "E": [((0, 0), (0, 6)), ((0, 0), (4, 0)), ((0, 3), (3.2, 3)), ((0, 6), (4, 6))],
    "J": [((1, 0), (4, 0)), ((3, 0), (3, 5)), ((3, 5), (2, 6)), ((2, 6), (1, 6)), ((1, 6), (0, 5))],
    "L": [((0, 0), (0, 6)), ((0, 6), (4, 6))],
    "N": [((0, 6), (0, 0)), ((0, 0), (4, 6)), ((4, 6), (4, 0))],
    "O": [((1, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 5)), ((4, 5), (3, 6)), ((3, 6), (1, 6)), ((1, 6), (0, 5)), ((0, 5), (0, 1)), ((0, 1), (1, 0))],
    "P": [((0, 6), (0, 0)), ((0, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 2.2)), ((4, 2.2), (3, 3.2)), ((3, 3.2), (0, 3.2))],
    "S": [((4, 1), (3, 0)), ((3, 0), (1, 0)), ((1, 0), (0, 1)), ((0, 1), (0, 2)), ((0, 2), (1, 3)), ((1, 3), (3, 3)), ((3, 3), (4, 4)), ((4, 4), (4, 5)), ((4, 5), (3, 6)), ((3, 6), (1, 6)), ((1, 6), (0, 5))],
    "T": [((0, 0), (4, 0)), ((2, 0), (2, 6))],
    "Y": [((0, 0), (2, 3)), ((4, 0), (2, 3)), ((2, 3), (2, 6))],
    "0": [((1, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 5)), ((4, 5), (3, 6)), ((3, 6), (1, 6)), ((1, 6), (0, 5)), ((0, 5), (0, 1)), ((0, 1), (1, 0)), ((0.7, 5.2), (3.3, 0.8))],
    "1": [((1, 1.2), (2, 0)), ((2, 0), (2, 6)), ((0.8, 6), (3.2, 6))],
    "2": [((0, 1), (1, 0)), ((1, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 2.2)), ((4, 2.2), (0, 6)), ((0, 6), (4, 6))],
    "3": [((0, 0.8), (1, 0)), ((1, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 2)), ((4, 2), (2.8, 3)), ((1.4, 3), (2.8, 3)), ((2.8, 3), (4, 4)), ((4, 4), (4, 5)), ((4, 5), (3, 6)), ((3, 6), (1, 6)), ((1, 6), (0, 5.2))],
    "4": [((3, 6), (3, 0)), ((3, 0), (0, 4)), ((0, 4), (4, 4))],
    "5": [((4, 0), (0, 0)), ((0, 0), (0, 2.8)), ((0, 2.8), (3, 2.8)), ((3, 2.8), (4, 3.8)), ((4, 3.8), (4, 5)), ((4, 5), (3, 6)), ((3, 6), (1, 6)), ((1, 6), (0, 5.2))],
    "6": [((3.6, 0.6), (2.6, 0)), ((2.6, 0), (1, 0)), ((1, 0), (0, 1.2)), ((0, 1.2), (0, 5)), ((0, 5), (1, 6)), ((1, 6), (3, 6)), ((3, 6), (4, 5)), ((4, 5), (4, 3.8)), ((4, 3.8), (3, 3)), ((3, 3), (0, 3))],
    "7": [((0, 0), (4, 0)), ((4, 0), (1.4, 6))],
    "8": [((1, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 2)), ((4, 2), (3, 3)), ((1, 3), (3, 3)), ((1, 3), (0, 2)), ((0, 2), (0, 1)), ((0, 1), (1, 0)), ((3, 3), (4, 4)), ((4, 4), (4, 5)), ((4, 5), (3, 6)), ((3, 6), (1, 6)), ((1, 6), (0, 5)), ((0, 5), (0, 4)), ((0, 4), (1, 3))],
    "9": [((0.4, 5.4), (1.4, 6)), ((1.4, 6), (3, 6)), ((3, 6), (4, 4.8)), ((4, 4.8), (4, 1)), ((4, 1), (3, 0)), ((3, 0), (1, 0)), ((1, 0), (0, 1)), ((0, 1), (0, 2.2)), ((0, 2.2), (1, 3)), ((1, 3), (4, 3))],
    "-": [((0.6, 3), (3.4, 3))],
    " ": [],
}


def draw_seg(img, x0, y0, x1, y1, rx, ry, color):
    h, w = img.shape[:2]
    ix0 = max(0, int(math.floor(min(x0, x1))) - int(math.ceil(rx + 2)))
    ix1 = min(w - 1, int(math.ceil(max(x0, x1))) + int(math.ceil(rx + 2)))
    iy0 = max(0, int(math.floor(min(y0, y1))) - int(math.ceil(ry + 2)))
    iy1 = min(h - 1, int(math.ceil(max(y0, y1))) + int(math.ceil(ry + 2)))
    if ix0 > ix1 or iy0 > iy1:
        return
    xs = np.arange(ix0, ix1 + 1, dtype=np.float32)[None, :]
    ys = np.arange(iy0, iy1 + 1, dtype=np.float32)[:, None]
    nx0, ny0, nx1, ny1 = x0 / rx, y0 / ry, x1 / rx, y1 / ry
    nxs, nys = xs / rx, ys / ry
    dx, dy = nx1 - nx0, ny1 - ny0
    l2 = dx * dx + dy * dy
    dist = np.sqrt((nxs - nx0) ** 2 + (nys - ny0) ** 2) if l2 < 1e-6 else np.sqrt(
        (nxs - (nx0 + np.clip(((nxs - nx0) * dx + (nys - ny0) * dy) / l2, 0, 1) * dx)) ** 2 +
        (nys - (ny0 + np.clip(((nxs - nx0) * dx + (nys - ny0) * dy) / l2, 0, 1) * dy)) ** 2
    )
    cov = np.clip((1.0 - dist) * min(rx, ry) + 0.5, 0.0, 1.0)
    if cov.max() <= 0:
        return
    c = np.array(color, dtype=np.float32)[None, None, :]
    sub = img[iy0:iy1 + 1, ix0:ix1 + 1]
    img[iy0:iy1 + 1, ix0:ix1 + 1] = sub * (1.0 - cov[:, :, None]) + c * cov[:, :, None]


def draw_text_cyl(img, text, u_pos, v_pos, char_h_px, phys_L, phys_R, color=(0.10, 0.11, 0.13),
                  stroke_frac=0.13, tracking=1.35, flip_u=False, flip_v=False):
    """Draw 1:1 true-aspect text on a (H, W) missile body texture (W = length L, H = circumference 2*pi*R)."""
    H, W = img.shape[:2]
    # Physical meters per pixel: m_per_px_x = L / W, m_per_px_y = (2*pi*R) / H
    # So to achieve 1:1 physical proportions, px_per_m_x / px_per_m_y = (W / L) / (H / (2*pi*R))!
    x_over_y = (W / phys_L) / (H / (2.0 * math.pi * phys_R))
    cx = u_pos * W
    cy = (1.0 - v_pos) * H
    sy = char_h_px / 6.0
    sx = sy * x_over_y
    char_w = 4.0 * sx
    step = char_w * tracking
    total_w = max(0.0, (len(text) - 1) * step + char_w)
    ry = max(1.1, char_h_px * stroke_frac)
    rx = max(1.0, ry * x_over_y)

    for idx, ch in enumerate(text.upper()):
        ox = (cx - total_w * 0.5 + idx * step) if not flip_u else (cx + total_w * 0.5 - idx * step)
        x_dir = 1.0 if not flip_u else -1.0
        oy = (cy - char_h_px * 0.5) if not flip_v else (cy + char_h_px * 0.5)
        y_dir = 1.0 if not flip_v else -1.0
        for (p0, p1) in FONT_STROKES.get(ch, []):
            draw_seg(img, ox + p0[0] * sx * x_dir, oy + p0[1] * sy * y_dir,
                     ox + p1[0] * sx * x_dir, oy + p1[1] * sy * y_dir, rx, ry, color)


def draw_cg_crosshair(img, u_pos, v_pos, rad_v, phys_L, phys_R, color=(0.10, 0.11, 0.13)):
    H, W = img.shape[:2]
    x_over_y = (W / phys_L) / (H / (2.0 * math.pi * phys_R))
    cx, cy = u_pos * W, (1.0 - v_pos) * H
    rv = rad_v
    ru = rad_v * x_over_y
    for i in range(16):
        a0, a1 = 2 * math.pi * i / 16, 2 * math.pi * (i + 1) / 16
        draw_seg(img, cx + math.cos(a0) * ru, cy + math.sin(a0) * rv,
                 cx + math.cos(a1) * ru, cy + math.sin(a1) * rv, max(1.0, ru * 0.16), max(1.2, rv * 0.16), color)
    draw_seg(img, cx - ru * 1.45, cy, cx + ru * 1.45, cy, max(1.0, ru * 0.16), max(1.2, rv * 0.16), color)
    draw_seg(img, cx, cy - rv * 1.45, cx, cy + rv * 1.45, max(1.0, ru * 0.16), max(1.2, rv * 0.16), color)


def draw_avic_emblem(img, u_pos, v_pos, rad_v, phys_L, phys_R):
    """Draw circular blue/white AVIC/CASC tail emblem (matching ref2_pl10.png & ref4_pl15.jpg)."""
    H, W = img.shape[:2]
    x_over_y = (W / phys_L) / (H / (2.0 * math.pi * phys_R))
    cx, cy = u_pos * W, (1.0 - v_pos) * H
    rv, ru = rad_v, rad_v * x_over_y
    ix0, ix1 = max(0, int(cx - ru - 2)), min(W - 1, int(cx + ru + 2))
    iy0, iy1 = max(0, int(cy - rv - 2)), min(H - 1, int(cy + rv + 2))
    xs = (np.arange(ix0, ix1 + 1, dtype=np.float32)[None, :] - cx) / max(1e-5, ru)
    ys = (np.arange(iy0, iy1 + 1, dtype=np.float32)[:, None] - cy) / max(1e-5, rv)
    r2 = xs * xs + ys * ys
    sub = img[iy0:iy1 + 1, ix0:ix1 + 1]
    sub[r2 <= 1.0] = (0.08, 0.24, 0.56)
    sub[(r2 <= 0.72) & (xs + ys > -0.15)] = (0.90, 0.92, 0.94)
    sub[r2 <= 0.28] = (0.08, 0.24, 0.56)
    img[iy0:iy1 + 1, ix0:ix1 + 1] = sub


def draw_fuze_window_pair(alb, rough, hgt, u_pos, v_list, phys_L, phys_R, win_h_px=34):
    """Draw authentic dark paired vertical pill-shaped proximity fuze windows (||)."""
    H, W = alb.shape[:2]
    x_over_y = (W / phys_L) / (H / (2.0 * math.pi * phys_R))
    win_w_px = max(3, int(win_h_px * 0.24 * x_over_y))
    gap_px = max(3, int(win_w_px * 1.4))
    cx = int(u_pos * W)
    for v_pos in v_list:
        cy = int((1.0 - v_pos) * H)
        for dx in (-gap_px, gap_px):
            x0, x1 = max(0, cx + dx - win_w_px // 2), min(W, cx + dx + win_w_px // 2 + 1)
            y0, y1 = max(0, cy - win_h_px // 2), min(H, cy + win_h_px // 2 + 1)
            alb[y0:y1, x0:x1] = (0.06, 0.07, 0.085)
            rough[y0:y1, x0:x1] = 0.14
            hgt[y0:y1, x0:x1] -= 0.40


def draw_rivet_ring(alb, hgt, ao, u_pos, n_rivets=28):
    H, W = alb.shape[:2]
    ix = int(u_pos * W)
    yy, xx = np.mgrid[0:H, max(0, ix - 4):min(W, ix + 5)]
    for k in range(n_rivets):
        iy = int((k + 0.5) * H / n_rivets)
        d2 = (xx - ix) ** 2 + (yy - iy) ** 2
        mask = d2 < 2.2 ** 2
        alb[:, max(0, ix - 4):min(W, ix + 5)][mask] *= 0.86
        hgt[:, max(0, ix - 4):min(W, ix + 5)][mask] -= 0.22
        ao[:, max(0, ix - 4):min(W, ix + 5)][mask] *= 0.88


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


# ==============================================================================
# MATERIAL & GEOMETRY HELPERS (BLENDER +Y = NOSE FORWARD)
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
    mix_ao.inputs["Factor"].default_value = 0.60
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


def make_solid_mat(name, rgba, metallic=0.0, roughness=0.40, double_sided=False, spec=0.5, coat=0.0, alpha=1.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.use_backface_culling = not double_sided
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (rgba[0], rgba[1], rgba[2], 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Specular IOR Level"].default_value = spec
    bsdf.inputs["Alpha"].default_value = alpha
    if "Coat Weight" in bsdf.inputs:
        bsdf.inputs["Coat Weight"].default_value = coat
    return m


def add_loft_y(bm, uv_layer, profile, seg=48, u_range=None, mat_idx=0, cap_aft=True, cap_fwd=True):
    """Loft revolved missile body [(y, r), ...] along Blender +Y (v=0 bot, 0.25 stbd, 0.5 top, 0.75 port)."""
    y_min = u_range[0] if u_range else profile[0][0]
    y_max = u_range[1] if u_range else profile[-1][0]
    y_span = max(1e-6, y_max - y_min)
    rings = []
    for y, r in profile:
        if r <= 1e-5:
            rings.append((y, None, bm.verts.new((0.0, y, 0.0))))
        else:
            ring = [bm.verts.new((math.cos(2 * math.pi * i / seg - math.pi * 0.5) * r, y,
                                  math.sin(2 * math.pi * i / seg - math.pi * 0.5) * r)) for i in range(seg)]
            rings.append((y, ring, None))

    for ri in range(len(rings) - 1):
        y0, r0, pt0 = rings[ri]
        y1, r1, pt1 = rings[ri + 1]
        u0, u1 = np.clip((y0 - y_min) / y_span, 0.0, 1.0), np.clip((y1 - y_min) / y_span, 0.0, 1.0)
        if r0 is not None and r1 is not None:
            for i in range(seg):
                j = (i + 1) % seg
                f = bm.faces.new((r0[i], r1[i], r1[j], r0[j]))
                f.smooth = True
                f.material_index = mat_idx
                for loop, uv in zip(f.loops, [(u0, i / seg), (u1, i / seg), (u1, (i + 1) / seg), (u0, (i + 1) / seg)]):
                    loop[uv_layer].uv = uv
        elif r0 is not None and pt1 is not None:
            for i in range(seg):
                j = (i + 1) % seg
                f = bm.faces.new((r0[i], pt1, r0[j]))
                f.smooth = True
                f.material_index = mat_idx
                for loop, uv in zip(f.loops, [(u0, i / seg), (u1, (i + 0.5) / seg), (u0, (i + 1) / seg)]):
                    loop[uv_layer].uv = uv
        elif pt0 is not None and r1 is not None:
            for i in range(seg):
                j = (i + 1) % seg
                f = bm.faces.new((pt0, r1[i], r1[j]))
                f.smooth = True
                f.material_index = mat_idx
                for loop, uv in zip(f.loops, [(u0, (i + 0.5) / seg), (u1, i / seg), (u1, (i + 1) / seg)]):
                    loop[uv_layer].uv = uv

    if cap_aft and rings[0][1] is not None:
        y0, r0, _ = rings[0]
        vc = bm.verts.new((0.0, y0, 0.0))
        for i in range(seg):
            j = (i + 1) % seg
            f = bm.faces.new((vc, r0[i], r0[j]))
            f.material_index = mat_idx
            for loop in f.loops:
                loop[uv_layer].uv = (0.01, 0.5)
    if cap_fwd and rings[-1][1] is not None:
        y1, r1, _ = rings[-1]
        vc = bm.verts.new((0.0, y1, 0.0))
        for i in range(seg):
            j = (i + 1) % seg
            f = bm.faces.new((vc, r1[j], r1[i]))
            f.material_index = mat_idx
            for loop in f.loops:
                loop[uv_layer].uv = (0.99, 0.5)


def add_supersonic_fin(bm, uv_layer, stations, rot_deg, mat_idx=0):
    rot = Matrix.Rotation(math.radians(rot_deg), 4, "Y")
    sec_rings = []
    for r, y_aft, y_fwd, ht in stations:
        chord = max(0.01, y_fwd - y_aft)
        y_le_b, y_te_b = y_fwd - chord * 0.24, y_aft + chord * 0.24
        pts = [
            Vector((r, y_fwd, 0.0)), Vector((r, y_le_b, ht)), Vector((r, y_te_b, ht)),
            Vector((r, y_aft, 0.0)), Vector((r, y_te_b, -ht)), Vector((r, y_le_b, -ht)),
        ]
        sec_rings.append([bm.verts.new(rot @ p) for p in pts])
    for s in range(len(sec_rings) - 1):
        r0, r1 = sec_rings[s], sec_rings[s + 1]
        for i in range(6):
            j = (i + 1) % 6
            f = bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
            f.smooth = False
            f.material_index = mat_idx
            for loop in f.loops:
                loop[uv_layer].uv = (0.5, 0.5)
    bm.faces.new(sec_rings[-1]).material_index = mat_idx


def append_beveled_box(bm, uv_layer, center, size, rot_euler=(0, 0, 0), bevel=0.002, mat_idx=0):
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
            loop[uv_layer].uv = (0.5, 0.5)
    tmp.free()


def add_tslot_lug(bm, uv_layer, y_pos, r_body, mat_idx=0):
    """Contoured military T-slot rail-launch shoe / hanger (narrow-stem forged T-profile!)."""
    append_beveled_box(bm, uv_layer, (0.0, y_pos, r_body + 0.002), (0.032, 0.072, 0.007), bevel=0.0015, mat_idx=mat_idx)
    append_beveled_box(bm, uv_layer, (0.0, y_pos, r_body + 0.011), (0.011, 0.056, 0.014), bevel=0.0015, mat_idx=mat_idx)
    append_beveled_box(bm, uv_layer, (0.0, y_pos, r_body + 0.020), (0.028, 0.054, 0.006), bevel=0.0015, mat_idx=mat_idx)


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
    e.empty_display_size = 0.15
    e.location = loc
    e.rotation_euler = rot
    bpy.context.scene.collection.objects.link(e)
    if parent is not None:
        e.parent = parent
    return e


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


# ==============================================================================
# 1. PL-10 SHORT-RANGE IIR AAM (3.00 m x 0.160 m, PASS 2 AAA matching ref2_pl10.png)
# ==============================================================================
def build_pl10():
    out_dir = os.path.join(ROOT, "assets", "weapons", "pl10")
    tex_dir = os.path.join(out_dir, "textures")
    os.makedirs(tex_dir, exist_ok=True)

    L, R = 3.00, 0.080
    H, W = 1024, 2048
    n_m = smooth_noise(H, W, 32, 32, 10)
    n_f = smooth_noise(H, W, 6, 6, 11)
    alb = np.ones((H, W, 3), dtype=np.float32)
    alb[:, :, 0] = 0.70 + (n_m - 0.5) * 0.04
    alb[:, :, 1] = 0.73 + (n_m - 0.5) * 0.04
    alb[:, :, 2] = 0.76 + (n_m - 0.5) * 0.04
    hgt = (n_f - 0.5) * 0.04
    rough = np.full((H, W), 0.36, dtype=np.float32) + (n_m - 0.5) * 0.08
    metal = np.full((H, W), 0.24, dtype=np.float32)
    ao = np.ones((H, W), dtype=np.float32)

    for u_s in (0.14, 0.34, 0.56, 0.74, 0.88):
        ix = int(u_s * W)
        hgt[:, ix - 2:ix + 2] -= 0.48
        ao[:, ix - 3:ix + 3] *= 0.74
        alb[:, ix - 1:ix + 1] *= 0.76
        draw_rivet_ring(alb, hgt, ao, u_s + 0.012, 20)
    # Longitudinally paired dark optical proximity fuze windows (ref2_pl10.png!)
    draw_fuze_window_pair(alb, rough, hgt, 0.79, (0.125, 0.375, 0.625, 0.875), L, R, win_h_px=30)

    # Crisp 1:1 true-aspect stencils + AVIC tail emblem on both sides!
    for v_s, fl in ((0.25, False), (0.75, True)):
        draw_text_cyl(alb, "P10E00420106", 0.85, v_s, 30, L, R, flip_u=fl, flip_v=fl)
        draw_text_cyl(alb, "03-3467-600200", 0.70, v_s, 24, L, R, flip_u=fl, flip_v=fl)
        draw_cg_crosshair(alb, 0.50, v_s, 24, L, R)
        draw_text_cyl(alb, "12-628000-2106", 0.27, v_s, 26, L, R, flip_u=fl, flip_v=fl)
        draw_avic_emblem(alb, 0.19, v_s, 36, L, R)

    p_alb, p_nrm, p_orm = [os.path.join(tex_dir, f"pl10_{k}.png") for k in ("albedo", "normal", "orm")]
    save_png(alb, p_alb, True)
    save_png(normal_from_height(hgt, 2.4), p_nrm, False)
    save_png(np.dstack([ao, rough, metal]), p_orm, False)

    m_body = make_pbr_mat("PL10_Body", p_alb, p_nrm, p_orm)
    m_fin = make_solid_mat("PL10_FinGrey", (0.58, 0.61, 0.65), metallic=0.38, roughness=0.36)
    m_glass = make_solid_mat("PL10_IIRGlass", (0.02, 0.025, 0.032), metallic=0.08, roughness=0.04, spec=0.95, coat=1.0)
    m_dark = make_solid_mat("PL10_DarkMetal", (0.14, 0.15, 0.17), metallic=0.78, roughness=0.34)
    m_throat = make_solid_mat("PL10_Throat", (0.01, 0.01, 0.012), metallic=0.0, roughness=0.95, double_sided=True, spec=0.04)

    root = make_empty("PL10")
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # Body with stepped rear TVC nozzle collar & slim metallic seeker bezel!
    body_prof = [(-1.50, R * 0.72), (-1.45, R * 0.86), (-1.40, R * 0.96), (-1.34, R), (1.408, R), (1.414, R * 0.985)]
    add_loft_y(bm, uv, body_prof, seg=44, u_range=(-1.50, 1.50), mat_idx=0, cap_aft=False, cap_fwd=False)
    # Thin metallic seeker retaining bezel ring (Y = +1.412..+1.425, matching ref2_pl10.png!)
    add_loft_y(bm, uv, [(1.412, R * 1.005), (1.425, R * 0.985)], seg=44, mat_idx=3, cap_aft=False, cap_fwd=False)
    # Glossy dark IIR seeker dome (Y = +1.424..+1.50)
    dome_prof = [(1.424 + math.sin(a) * 0.076, math.cos(a) * R * 0.98) for a in np.linspace(0.0, math.pi * 0.5, 10)]
    dome_prof[-1] = (1.50, 0.0)
    add_loft_y(bm, uv, dome_prof, seg=44, mat_idx=2, cap_aft=False, cap_fwd=False)
    # Recessed dark rocket nozzle + metallic rim at Y = -1.50
    add_loft_y(bm, uv, [(-1.50, R * 0.72), (-1.50, R * 0.56), (-1.40, R * 0.48)], seg=28, mat_idx=3, cap_aft=False, cap_fwd=False)
    add_loft_y(bm, uv, [(-1.40, R * 0.48), (-1.32, R * 0.44)], seg=24, mat_idx=4, cap_aft=False, cap_fwd=True)

    # 4 Small Forward Vortex-Generator Strakes (Y = +1.08..+1.30)
    for deg in (45, 135, 225, 315):
        add_supersonic_fin(bm, uv, [(R * 0.94, 1.08, 1.30, 0.005), (R + 0.024, 1.09, 1.28, 0.002)], deg, mat_idx=1)

    # 4 Long Mid-Body Strake Wings (tighter aft gap matching ref2_pl10.png!) + Flush Bolted Root Mounting Plates
    for deg in (45, 135, 225, 315):
        add_supersonic_fin(bm, uv, [(R * 0.94, -0.78, 0.46, 0.009), (R + 0.115, -0.76, 0.34, 0.003)], deg, mat_idx=1)
        rot = Matrix.Rotation(math.radians(deg), 4, "Y")
        for by in (-0.48, 0.14):
            p_b = rot @ Vector((R + 0.002, by, 0.0))
            append_beveled_box(bm, uv, p_b, (0.010, 0.056, 0.018), rot_euler=(0, math.radians(deg), 0), bevel=0.0015, mat_idx=3)

    # 4 Prominent Dark-Metallic Bolted Tail Fin Actuator Housings + Stepped Z-Profile TVC Tail Fins (ref2_pl10.png!)
    for deg in (45, 135, 225, 315):
        rot = Matrix.Rotation(math.radians(deg), 4, "Y")
        p_act = rot @ Vector((R + 0.010, -1.27, 0.0))
        append_beveled_box(bm, uv, p_act, (0.024, 0.24, 0.026), rot_euler=(0, math.radians(deg), 0), bevel=0.004, mat_idx=3)
        add_supersonic_fin(bm, uv, [(R * 0.94, -1.40, -1.14, 0.009), (R + 0.095, -1.42, -1.22, 0.005)], deg, mat_idx=1)
        add_supersonic_fin(bm, uv, [(R + 0.090, -1.48, -1.26, 0.005), (R + 0.182, -1.46, -1.36, 0.002)], deg, mat_idx=1)

    # 3 Contoured T-Slot Dorsal Rail-Launch Shoes (ref2_pl10.png!)
    for ly in (-0.96, -0.14, 0.68):
        add_tslot_lug(bm, uv, ly, R, mat_idx=3)

    make_obj("PL10_Body", bm, [m_body, m_fin, m_glass, m_dark, m_throat], parent=root)
    make_empty("Exhaust_Rocket", parent=root, loc=(0.0, -1.50, 0.0))
    make_empty("Attach_Pylon", parent=root, loc=(0.0, 0.0, R + 0.026))

    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    add_loft_y(bm_f, uv_f, [(-1.50, R), (1.42, R), (1.50, 0.0)], seg=8, u_range=(-1.50, 1.50), mat_idx=0)
    make_obj("PL10_Far", bm_f, [m_body], parent=root)
    return root, os.path.join(out_dir, "pl10.gltf")


# ==============================================================================
# 2. PL-12 MEDIUM-RANGE AAM (3.93 m x 0.203 m, PASS 2 AAA matching ref3_pl12.jpg)
# ==============================================================================
def build_pl12():
    out_dir = os.path.join(ROOT, "assets", "weapons", "pl12")
    tex_dir = os.path.join(out_dir, "textures")
    os.makedirs(tex_dir, exist_ok=True)

    L, R = 3.93, 0.1015
    H, W = 1024, 2048
    n_m = smooth_noise(H, W, 32, 32, 20)
    n_f = smooth_noise(H, W, 6, 6, 21)
    alb = np.ones((H, W, 3), dtype=np.float32)
    alb[:, :, 0] = 0.78 + (n_m - 0.5) * 0.035
    alb[:, :, 1] = 0.81 + (n_m - 0.5) * 0.035
    alb[:, :, 2] = 0.84 + (n_m - 0.5) * 0.032
    hgt = (n_f - 0.5) * 0.035
    rough = np.full((H, W), 0.34, dtype=np.float32) + (n_m - 0.5) * 0.08
    metal = np.full((H, W), 0.22, dtype=np.float32)
    ao = np.ones((H, W), dtype=np.float32)

    # Dielectric white nose radome (u = 0.88..1.0, higher roughness, 0 metallic)
    alb[:, int(0.88 * W):] = (0.93, 0.94, 0.95)
    metal[:, int(0.88 * W):] = 0.0
    rough[:, int(0.88 * W):] = 0.24

    for u_s in (0.10, 0.42, 0.58, 0.72, 0.88):
        ix = int(u_s * W)
        hgt[:, ix - 2:ix + 2] -= 0.45
        ao[:, ix - 3:ix + 3] *= 0.74
        alb[:, ix - 1:ix + 1] *= 0.78
        draw_rivet_ring(alb, hgt, ao, u_s + 0.008, 24)

    # 4 Flush Glossy Metallic Golden-Bronze Conformal Antenna Panels at 45-deg quadrants + aft secondary bronze window (ref3_pl12.jpg!)
    for v_b in (0.125, 0.375, 0.625, 0.875):
        iy = int((1.0 - v_b) * H)
        alb[iy - 28:iy + 28, int(0.62 * W):int(0.76 * W)] = (0.64, 0.48, 0.26)
        metal[iy - 28:iy + 28, int(0.62 * W):int(0.76 * W)] = 0.86
        rough[iy - 28:iy + 28, int(0.62 * W):int(0.76 * W)] = 0.18
        hgt[iy - 28:iy + 28, int(0.62 * W):int(0.76 * W)] -= 0.10
        # Secondary smaller bronze window aft of forward fuze pair
        alb[iy - 16:iy + 16, int(0.50 * W):int(0.53 * W)] = (0.62, 0.46, 0.24)
        metal[iy - 16:iy + 16, int(0.50 * W):int(0.53 * W)] = 0.84
        rough[iy - 16:iy + 16, int(0.50 * W):int(0.53 * W)] = 0.20

    # Forward & aft pairs of vertical pill-shaped dark proximity fuze windows (||)
    draw_fuze_window_pair(alb, rough, hgt, 0.55, (0.25, 0.75), L, R, win_h_px=34)
    draw_fuze_window_pair(alb, rough, hgt, 0.14, (0.25, 0.75), L, R, win_h_px=30)

    # Crisp 1:1 stencils on CLEAN WHITE side skin between the 45-deg bronze panels!
    for v_s, fl in ((0.25, False), (0.75, True)):
        draw_text_cyl(alb, "P12004820240625", 0.69, v_s, 36, L, R, flip_u=fl, flip_v=fl)
        draw_text_cyl(alb, "440-60-01920", 0.81, v_s, 24, L, R, flip_u=fl, flip_v=fl)
        draw_text_cyl(alb, "440-60-01920", 0.24, v_s, 22, L, R, flip_u=fl, flip_v=fl)
        draw_cg_crosshair(alb, 0.44, v_s, 26, L, R)

    p_alb, p_nrm, p_orm = [os.path.join(tex_dir, f"pl12_{k}.png") for k in ("albedo", "normal", "orm")]
    save_png(alb, p_alb, True)
    save_png(normal_from_height(hgt, 2.4), p_nrm, False)
    save_png(np.dstack([ao, rough, metal]), p_orm, False)

    m_body = make_pbr_mat("PL12_Body", p_alb, p_nrm, p_orm)
    m_fin = make_solid_mat("PL12_FinWhite", (0.82, 0.84, 0.87), metallic=0.22, roughness=0.32)
    m_dark = make_solid_mat("PL12_DarkMetal", (0.14, 0.15, 0.17), metallic=0.78, roughness=0.34)
    m_throat = make_solid_mat("PL12_Throat", (0.01, 0.01, 0.012), metallic=0.0, roughness=0.95, double_sided=True, spec=0.04)

    root = make_empty("PL12")
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # Clear conical boat-tail starting under rear fin roots (-1.965..-1.62) + cylinder + ogive nose (+1.48..+1.965)
    prof = [(-1.965, R * 0.62), (-1.86, R * 0.78), (-1.62, R), (1.48, R)]
    for t in np.linspace(0.12, 0.96, 10):
        y = 1.48 + t * 0.485
        r = R * (1.0 - t ** 1.75)
        prof.append((y, max(0.012, r)))
    prof.append((1.965, 0.0))
    add_loft_y(bm, uv, prof, seg=44, u_range=(-1.965, 1.965), mat_idx=0, cap_aft=False, cap_fwd=False)
    add_loft_y(bm, uv, [(-1.965, R * 0.62), (-1.965, R * 0.50), (-1.84, R * 0.44)], seg=28, mat_idx=2, cap_aft=False, cap_fwd=False)
    add_loft_y(bm, uv, [(-1.84, R * 0.44), (-1.76, R * 0.40)], seg=24, mat_idx=3, cap_aft=False, cap_fwd=True)

    for deg in (45, 135, 225, 315):
        add_supersonic_fin(bm, uv, [(R * 0.94, -0.32, 0.16, 0.012), (R + 0.24, -0.32, -0.22, 0.003)], deg, mat_idx=1)
        add_supersonic_fin(bm, uv, [(R * 0.72, -1.91, -1.52, 0.012), (R + 0.27, -1.96, -1.78, 0.003)], deg, mat_idx=1)

    # All 3 dorsal T-slot lugs (aft, mid, AND forward ahead of bronze panel matching ref3_pl12.jpg!)
    for ly in (-1.30, 0.35, 1.06):
        add_tslot_lug(bm, uv, ly, R, mat_idx=2)

    make_obj("PL12_Body", bm, [m_body, m_fin, m_dark, m_throat], parent=root)
    make_empty("Exhaust_Rocket", parent=root, loc=(0.0, -1.965, 0.0))
    make_empty("Attach_Pylon", parent=root, loc=(0.0, 0.0, R + 0.026))

    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    add_loft_y(bm_f, uv_f, [(-1.965, R), (1.48, R), (1.965, 0.0)], seg=8, u_range=(-1.965, 1.965), mat_idx=0)
    make_obj("PL12_Far", bm_f, [m_body], parent=root)
    return root, os.path.join(out_dir, "pl12.gltf")


# ==============================================================================
# 3. PL-15 LONG-RANGE BVRAAM (4.00 m x 0.203 m, PASS 2 AAA matching ref4_pl15.jpg)
# ==============================================================================
def build_pl15():
    out_dir = os.path.join(ROOT, "assets", "weapons", "pl15")
    tex_dir = os.path.join(out_dir, "textures")
    os.makedirs(tex_dir, exist_ok=True)

    L, R = 4.00, 0.1015
    H, W = 1024, 2048
    n_m = smooth_noise(H, W, 32, 32, 30)
    n_f = smooth_noise(H, W, 6, 6, 31)
    alb = np.ones((H, W, 3), dtype=np.float32)
    alb[:, :, 0] = 0.74 + (n_m - 0.5) * 0.035
    alb[:, :, 1] = 0.78 + (n_m - 0.5) * 0.035
    alb[:, :, 2] = 0.82 + (n_m - 0.5) * 0.032
    hgt = (n_f - 0.5) * 0.035
    rough = np.full((H, W), 0.34, dtype=np.float32) + (n_m - 0.5) * 0.08
    metal = np.full((H, W), 0.24, dtype=np.float32)
    ao = np.ones((H, W), dtype=np.float32)

    alb[:, int(0.87 * W):] = (0.88, 0.90, 0.92)
    metal[:, int(0.87 * W):] = 0.0
    rough[:, int(0.87 * W):] = 0.24

    for u_s in (0.12, 0.48, 0.62, 0.76, 0.87):
        ix = int(u_s * W)
        hgt[:, ix - 2:ix + 2] -= 0.45
        ao[:, ix - 3:ix + 3] *= 0.74
        alb[:, ix - 1:ix + 1] *= 0.78
        draw_rivet_ring(alb, hgt, ao, u_s + 0.008, 24)

    # Forward, mid, and aft pairs of dark vertical slot windows (||)
    for u_w in (0.18, 0.60, 0.78):
        draw_fuze_window_pair(alb, rough, hgt, u_w, (0.25, 0.75), L, R, win_h_px=30)

    for v_s, fl in ((0.25, False), (0.75, True)):
        draw_text_cyl(alb, "P15D141061066", 0.69, v_s, 30, L, R, flip_u=fl, flip_v=fl)
        draw_cg_crosshair(alb, 0.50, v_s, 24, L, R)
        draw_avic_emblem(alb, 0.28, v_s, 36, L, R)

    p_alb, p_nrm, p_orm = [os.path.join(tex_dir, f"pl15_{k}.png") for k in ("albedo", "normal", "orm")]
    save_png(alb, p_alb, True)
    save_png(normal_from_height(hgt, 2.4), p_nrm, False)
    save_png(np.dstack([ao, rough, metal]), p_orm, False)

    m_body = make_pbr_mat("PL15_Body", p_alb, p_nrm, p_orm)
    m_fin = make_solid_mat("PL15_FinGrey", (0.70, 0.74, 0.78), metallic=0.28, roughness=0.34)
    m_dark = make_solid_mat("PL15_DarkMetal", (0.14, 0.15, 0.17), metallic=0.78, roughness=0.34)
    m_throat = make_solid_mat("PL15_Throat", (0.01, 0.01, 0.012), metallic=0.0, roughness=0.95, double_sided=True, spec=0.04)

    root = make_empty("PL15")
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # Clear conical boat-tail shroud (-2.00..-1.66) + dual-pulse motor + tangent-ogive nose
    prof = [(-2.00, R * 0.62), (-1.88, R * 0.78), (-1.66, R), (1.48, R)]
    for t in np.linspace(0.12, 0.96, 10):
        y = 1.48 + t * 0.52
        r = R * (1.0 - t ** 1.70)
        prof.append((y, max(0.012, r)))
    prof.append((2.00, 0.0))
    add_loft_y(bm, uv, prof, seg=44, u_range=(-2.00, 2.00), mat_idx=0, cap_aft=False, cap_fwd=False)
    add_loft_y(bm, uv, [(-2.00, R * 0.62), (-2.00, R * 0.50), (-1.86, R * 0.44)], seg=28, mat_idx=2, cap_aft=False, cap_fwd=False)
    add_loft_y(bm, uv, [(-1.86, R * 0.44), (-1.78, R * 0.40)], seg=24, mat_idx=3, cap_aft=False, cap_fwd=True)

    # Sleeker low-span, longer-chord clipped PL-15 strakes & forward-swept TE cropped rear fins + root actuator fairings (ref4_pl15.jpg!)
    for deg in (45, 135, 225, 315):
        add_supersonic_fin(bm, uv, [(R * 0.94, -0.40, 0.30, 0.010), (R + 0.112, -0.32, 0.08, 0.003)], deg, mat_idx=1)
        add_supersonic_fin(bm, uv, [(R * 0.72, -1.94, -1.52, 0.010), (R + 0.118, -1.88, -1.66, 0.003)], deg, mat_idx=1)
        rot = Matrix.Rotation(math.radians(deg), 4, "Y")
        p_act = rot @ Vector((R * 0.86, -1.72, 0.0))
        append_beveled_box(bm, uv, p_act, (0.018, 0.24, 0.020), rot_euler=(0, math.radians(deg), 0), bevel=0.003, mat_idx=1)

    for ly in (-1.36, 0.36):
        add_tslot_lug(bm, uv, ly, R, mat_idx=2)

    make_obj("PL15_Body", bm, [m_body, m_fin, m_dark, m_throat], parent=root)
    make_empty("Exhaust_Rocket", parent=root, loc=(0.0, -2.00, 0.0))
    make_empty("Attach_Pylon", parent=root, loc=(0.0, 0.0, R + 0.026))

    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    add_loft_y(bm_f, uv_f, [(-2.00, R), (1.48, R), (2.00, 0.0)], seg=8, u_range=(-2.00, 2.00), mat_idx=0)
    make_obj("PL15_Far", bm_f, [m_body], parent=root)
    return root, os.path.join(out_dir, "pl15.gltf")


# ==============================================================================
# 4. YJ-12 SUPERSONIC RAMJET AShM (6.30 m x 0.60 m, PASS 2 AAA — FIXED 45-DEG CLOCKING!)
# ==============================================================================
def build_yj12():
    out_dir = os.path.join(ROOT, "assets", "weapons", "yj12")
    tex_dir = os.path.join(out_dir, "textures")
    os.makedirs(tex_dir, exist_ok=True)

    L, R = 6.30, 0.300
    H, W = 1024, 2048
    n_m = smooth_noise(H, W, 32, 32, 40)
    n_f = smooth_noise(H, W, 6, 6, 41)

    alb = np.ones((H, W, 3), dtype=np.float32)
    alb[:, :, 0] = 0.87 + (n_m - 0.5) * 0.030
    alb[:, :, 1] = 0.88 + (n_m - 0.5) * 0.030
    alb[:, :, 2] = 0.89 + (n_m - 0.5) * 0.028
    hgt = (n_f - 0.5) * 0.035
    rough = np.full((H, W), 0.32, dtype=np.float32) + (n_m - 0.5) * 0.08
    metal = np.full((H, W), 0.14, dtype=np.float32)
    ao = np.ones((H, W), dtype=np.float32)

    # Dark-grey radar nose radome (u = 0.855..1.000)
    alb[:, int(0.855 * W):] = (0.31, 0.33, 0.36)
    rough[:, int(0.855 * W):] = 0.42
    metal[:, int(0.855 * W):] = 0.04

    # Iconic bright orange-red nose bands (u = 0.805..0.832 & 0.785..0.793)
    alb[:, int(0.805 * W):int(0.832 * W)] = (0.90, 0.25, 0.08)
    alb[:, int(0.785 * W):int(0.793 * W)] = (0.85, 0.20, 0.08)
    # Twin narrow crimson stripes forward right ahead of intake shoulder (u = 0.655..0.663 & 0.671..0.679, ref5_yj12.png!)
    alb[:, int(0.655 * W):int(0.663 * W)] = (0.76, 0.14, 0.12)
    alb[:, int(0.671 * W):int(0.679 * W)] = (0.76, 0.14, 0.12)
    # Twin metallic dark-charcoal structural clamp bands with silver latch breaks (u = 0.18..0.205 & 0.35..0.375)
    for u0, u1 in ((0.18, 0.205), (0.35, 0.375)):
        alb[:, int(u0 * W):int(u1 * W)] = (0.14, 0.15, 0.17)
        metal[:, int(u0 * W):int(u1 * W)] = 0.72
        rough[:, int(u0 * W):int(u1 * W)] = 0.36
        hgt[:, int(u0 * W):int(u1 * W)] += 0.25
        for v_l in (0.25, 0.75):
            iy = int((1.0 - v_l) * H)
            alb[iy - 16:iy + 16, int(u0 * W):int(u1 * W)] = (0.64, 0.67, 0.70)
            metal[iy - 16:iy + 16, int(u0 * W):int(u1 * W)] = 0.88

    for u_s in (0.12, 0.34, 0.52, 0.68, 0.855):
        ix = int(u_s * W)
        hgt[:, ix - 2:ix + 2] -= 0.48
        ao[:, ix - 3:ix + 3] *= 0.74
        draw_rivet_ring(alb, hgt, ao, u_s + 0.008, 32)

    # Crisp 1:1 true-aspect "YJ-12" stencil readable left-to-right on BOTH open side centerlines (v=0.25 & 0.75)!
    for v_s, fl in ((0.25, False), (0.75, True)):
        draw_text_cyl(alb, "YJ-12", 0.735, v_s, 62, L, R, color=(0.08, 0.09, 0.11), stroke_frac=0.14, flip_u=fl, flip_v=fl)

    p_alb, p_nrm, p_orm = [os.path.join(tex_dir, f"yj12_{k}.png") for k in ("albedo", "normal", "orm")]
    save_png(alb, p_alb, True)
    save_png(normal_from_height(hgt, 2.4), p_nrm, False)
    save_png(np.dstack([ao, rough, metal]), p_orm, False)

    m_body = make_pbr_mat("YJ12_Body", p_alb, p_nrm, p_orm)
    m_wing = make_solid_mat("YJ12_WingWhite", (0.86, 0.88, 0.90), metallic=0.16, roughness=0.34)
    m_tip = make_solid_mat("YJ12_DarkTip", (0.26, 0.28, 0.31), metallic=0.30, roughness=0.40)
    m_intake_in = make_solid_mat("YJ12_IntakeHollow", (0.010, 0.012, 0.016), metallic=0.10, roughness=0.94, double_sided=True, spec=0.04)
    m_nozzle = make_solid_mat("YJ12_RamjetNozzle", (0.20, 0.21, 0.24), metallic=0.84, roughness=0.32)

    root = make_empty("YJ12")
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # Main cylinder (-3.10..+2.24) + sharp dark-grey ogive nose (+2.24..+3.15) + dark metallic exhaust collar (-3.15..-3.10)
    prof = [(-3.10, R), (2.24, R)]
    for t in np.linspace(0.12, 1.0, 10):
        y = 2.24 + t * 0.91
        r = R * (1.0 - t ** 1.55)
        prof.append((y, max(0.0, r)))
    add_loft_y(bm, uv, prof, seg=48, u_range=(-3.15, 3.15), mat_idx=0, cap_aft=False, cap_fwd=False)
    # Dark titanium ramjet exhaust collar & recessed throat at Y = -3.15
    add_loft_y(bm, uv, [(-3.15, R * 0.94), (-3.10, R), (-3.10, R * 0.99)], seg=48, mat_idx=4, cap_aft=False, cap_fwd=False)
    add_loft_y(bm, uv, [(-3.15, R * 0.94), (-3.15, R * 0.78), (-2.80, R * 0.68)], seg=36, mat_idx=4, cap_aft=False, cap_fwd=False)
    add_loft_y(bm, uv, [(-2.80, R * 0.68), (-2.65, R * 0.64)], seg=36, mat_idx=3, cap_aft=False, cap_fwd=True)

    # 4 Compact Chamfered Cruciform Supersonic Ramjet Intakes at 45, 135, 225, 315 DEG (X-CONFIG, matching ref5_yj12.png!)
    # With CLEARLY VISIBLE forward-facing dark hollow oblique-shock cavities & inspection hatches!
    for deg in (45, 135, 225, 315):
        rot = Matrix.Rotation(math.radians(deg), 4, "Y")
        r_in, r_out, hw = R * 0.88, R + 0.108, 0.068
        # 6-point chamfered hexagonal intake fairing hugging the fuselage!
        def intake_ring(y_st, ri, ro, w, y_top_extra=0.0):
            rm = ri + (ro - ri) * 0.68
            pts = [
                Vector((ri, y_st,               -w)),
                Vector((rm, y_st + y_top_extra * 0.4, -w * 0.95)),
                Vector((ro, y_st + y_top_extra, -w * 0.68)),
                Vector((ro, y_st + y_top_extra,  w * 0.68)),
                Vector((rm, y_st + y_top_extra * 0.4,  w * 0.95)),
                Vector((ri, y_st,                w)),
            ]
            return [bm.verts.new(rot @ p) for p in pts]

        rings = [
            intake_ring(-2.45, r_in, r_in + 0.022, hw * 0.65),
            intake_ring(-2.15, r_in, r_out,        hw),
            intake_ring( 0.68, r_in, r_out,        hw),
            intake_ring( 0.82, r_in, r_out,        hw, y_top_extra=0.14),  # forward oblique cowl lip!
        ]
        for s in range(len(rings) - 1):
            r0, r1 = rings[s], rings[s + 1]
            for i in range(6):
                j = (i + 1) % 6
                f = bm.faces.new((r0[i], r1[i], r1[j], r0[j]))
                f.smooth = False
                f.material_index = 1
        # Thin dark metallic cowl lip + deep dark hollow inlet cavity (clearly visible from front & side-3/4!)
        v_lip = rings[-1]
        v_mi = intake_ring(0.80, r_in + 0.010, r_out - 0.012, hw * 0.84, y_top_extra=0.10)
        v_md = intake_ring(0.32, r_in + 0.014, r_out - 0.016, hw * 0.78, y_top_extra=0.0)
        for i in range(6):
            j = (i + 1) % 6
            bm.faces.new((v_lip[i], v_lip[j], v_mi[j], v_mi[i])).material_index = 2
            bm.faces.new((v_mi[i], v_mi[j], v_md[j], v_md[i])).material_index = 3
        bm.faces.new(list(reversed(v_md))).material_index = 3
        # Flush inspection hatch & seam strip on outer intake spine
        p_h = rot @ Vector((r_out + 0.002, -0.35, 0.0))
        append_beveled_box(bm, uv, p_h, (0.006, 0.36, 0.055), rot_euler=(0, math.radians(deg), 0), bevel=0.001, mat_idx=2)

    # 4 Swept Trapezoidal Main Wings + 4 Swept Aft Steering Fins at 0, 90, 180, 270 DEG (+ CONFIG, matching ref5_yj12.png!)
    # Rear fins placed cleanly forward of intake aft taper so white intake fairings extend aft of rear fins!
    for deg in (0, 90, 180, 270):
        add_supersonic_fin(bm, uv, [(R * 0.94, -0.78, 0.14, 0.020), (R + 0.36, -0.78, -0.34, 0.008)], deg, mat_idx=1)
        add_supersonic_fin(bm, uv, [(R + 0.35, -0.78, -0.33, 0.008), (R + 0.45, -0.78, -0.45, 0.005)], deg, mat_idx=2)
        add_supersonic_fin(bm, uv, [(R * 0.94, -1.78, -1.44, 0.014), (R + 0.21, -1.82, -1.62, 0.005)], deg, mat_idx=1)
        add_supersonic_fin(bm, uv, [(R + 0.20, -1.82, -1.61, 0.005), (R + 0.27, -1.83, -1.68, 0.004)], deg, mat_idx=2)

    # 2 Contoured Metallic Dorsal Pylon Lug Housings on top (+Z = 90 deg clear between top fin? Offset slightly or astride top wing!)
    for ly in (-1.15, 0.45):
        add_tslot_lug(bm, uv, ly, R, mat_idx=4)

    make_obj("YJ12_Body", bm, [m_body, m_wing, m_tip, m_intake_in, m_nozzle], parent=root)
    make_empty("Exhaust_Ramjet", parent=root, loc=(0.0, -3.15, 0.0))
    make_empty("Attach_Pylon", parent=root, loc=(0.0, 0.0, R + 0.04))

    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    add_loft_y(bm_f, uv_f, [(-3.15, R), (2.24, R), (3.15, 0.0)], seg=8, u_range=(-3.15, 3.15), mat_idx=0)
    make_obj("YJ12_Far", bm_f, [m_body], parent=root)
    return root, os.path.join(out_dir, "yj12.gltf")


# ==============================================================================
# 5. JH-7A DETACHABLE VENTRAL DROP FUEL TANK (4.55 m x 0.62 m, PASS 2 AAA)
# ==============================================================================
def build_jh7_tank():
    out_dir = os.path.join(ROOT, "assets", "weapons", "jh7_tank")
    tex_dir = os.path.join(out_dir, "textures")
    os.makedirs(tex_dir, exist_ok=True)

    L, R = 4.55, 0.310
    H, W = 1024, 2048
    n_m = smooth_noise(H, W, 48, 48, 50)
    n_f = smooth_noise(H, W, 8, 8, 51)
    alb = np.ones((H, W, 3), dtype=np.float32)
    alb[:, :, 0] = 0.55 + (n_m - 0.5) * 0.025 + (n_f - 0.5) * 0.012
    alb[:, :, 1] = 0.59 + (n_m - 0.5) * 0.025 + (n_f - 0.5) * 0.012
    alb[:, :, 2] = 0.63 + (n_m - 0.5) * 0.022 + (n_f - 0.5) * 0.012
    hgt = (n_f - 0.5) * 0.035
    rough = np.full((H, W), 0.44, dtype=np.float32) + (n_m - 0.5) * 0.09
    metal = np.full((H, W), 0.24, dtype=np.float32)
    ao = np.ones((H, W), dtype=np.float32)

    # Circumferential tank section weld seams + rivet rings + longitudinal panel seams
    for u_s in (0.14, 0.28, 0.50, 0.72, 0.84):
        ix = int(u_s * W)
        hgt[:, ix - 2:ix + 2] -= 0.45
        ao[:, ix - 3:ix + 3] *= 0.74
        alb[:, ix - 1:ix + 1] *= 0.80
        draw_rivet_ring(alb, hgt, ao, u_s + 0.008, 32)
    for v_l in (0.25, 0.75):
        iy = int((1.0 - v_l) * H)
        hgt[iy - 1:iy + 2, :] -= 0.28
        ao[iy - 2:iy + 3, :] *= 0.84
    # NO STEP cleanly on UPPER dorsal shoulders (v=0.36 starboard upper, v=0.64 port upper — NOT belly!)
    draw_text_cyl(alb, "NO STEP", 0.58, 0.36, 30, L, R, color=(0.14, 0.15, 0.17), flip_u=False, flip_v=False)
    draw_text_cyl(alb, "NO STEP", 0.58, 0.64, 30, L, R, color=(0.14, 0.15, 0.17), flip_u=True, flip_v=True)

    p_alb, p_nrm, p_orm = [os.path.join(tex_dir, f"jh7_tank_{k}.png") for k in ("albedo", "normal", "orm")]
    save_png(alb, p_alb, True)
    save_png(normal_from_height(hgt, 2.2), p_nrm, False)
    save_png(np.dstack([ao, rough, metal]), p_orm, False)

    m_tank = make_pbr_mat("JH7Tank_Body", p_alb, p_nrm, p_orm)
    m_steel = make_solid_mat("JH7Tank_Steel", (0.30, 0.33, 0.36), metallic=0.78, roughness=0.34)
    m_red = make_solid_mat("JH7Tank_FillerRed", (0.76, 0.14, 0.10), metallic=0.10, roughness=0.34)

    root = make_empty("JH7_Ventral_Tank")
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # C2-SMOOTH 34-station supersonic drop tank with softly rounded hemispherical nose cap (ZERO cusp pinch!)
    prof = []
    for t in np.linspace(0.0, 1.0, 34):
        y = -2.275 + t * 4.55
        if t < 0.28:
            s = t / 0.28
            r = R * math.sin(s * math.pi * 0.5) ** 0.78
        elif t <= 0.72:
            r = R
        else:
            s = (1.0 - t) / 0.28
            r = R * math.sin(s * math.pi * 0.5) ** 0.68
        prof.append((y, max(0.022 if t > 0.96 else 0.0, r)))
    prof[0] = (-2.275, 0.0)
    prof.append((2.285, 0.0))
    add_loft_y(bm, uv, prof, seg=56, u_range=(-2.275, 2.285), mat_idx=0, cap_aft=False, cap_fwd=False)

    # Twin Beveled Aft Stabilizing Fins with Tapered Root Fillet Collars!
    for deg in (0, 180):
        add_supersonic_fin(bm, uv, [(R * 0.25, -2.14, -1.42, 0.016), (R + 0.14, -2.18, -1.86, 0.004)], deg, mat_idx=0)
        rot = Matrix.Rotation(math.radians(deg), 4, "Y")
        p_f = rot @ Vector((R * 0.62, -1.78, 0.0))
        append_beveled_box(bm, uv, p_f, (0.048, 0.68, 0.044), bevel=0.010, mat_idx=1)

    # Contoured Recessed Suspension Lug Pockets + Curved Sway-Brace Pads + Umbilical Plate (no raw plank!)
    for ly in (-0.38, 0.38):
        append_beveled_box(bm, uv, (0.0, ly, R + 0.002), (0.085, 0.16, 0.014), bevel=0.005, mat_idx=1)
        add_tslot_lug(bm, uv, ly, R + 0.006, mat_idx=1)
        for sx in (-0.11, 0.11):
            append_beveled_box(bm, uv, (sx, ly, R - 0.014), (0.052, 0.11, 0.016), (0, sx * 2.8, 0), bevel=0.004, mat_idx=1)
    # Central fuel transfer umbilical plate
    append_beveled_box(bm, uv, (0.0, 0.0, R + 0.004), (0.075, 0.18, 0.010), bevel=0.003, mat_idx=1)
    # Prominent 3D Red Fuel Filler Cap Bezel on upper-forward port & starboard shoulders!
    for sx in (-0.14, 0.14):
        append_beveled_box(bm, uv, (sx, 0.68, R * 0.89), (0.068, 0.068, 0.020), (0, sx * 2.2, 0), bevel=0.005, mat_idx=2)
        append_beveled_box(bm, uv, (sx * 1.03, 0.68, R * 0.90), (0.044, 0.044, 0.020), (0, sx * 2.2, 0), bevel=0.003, mat_idx=1)

    make_obj("JH7_Ventral_Tank_Body", bm, [m_tank, m_steel, m_red], parent=root)
    make_empty("Attach_Pylon", parent=root, loc=(0.0, 0.0, R + 0.042))

    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    add_loft_y(bm_f, uv_f, [(-2.275, 0.0), (-0.95, R), (0.95, R), (2.275, 0.0)], seg=10, u_range=(-2.275, 2.275), mat_idx=0)
    make_obj("JH7_Ventral_Tank_Far", bm_f, [m_tank], parent=root)
    return root, os.path.join(out_dir, "jh7_tank.gltf")


# ==============================================================================
# STUDIO RENDERING (5 CRISP 1440x900 EEVEE AgX VIEWS)
# ==============================================================================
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
    sc.view_settings.exposure = -0.12

    world = bpy.data.worlds.new("StudioWorld")
    sc.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (0.24, 0.28, 0.34, 1.0)
    bg.inputs["Strength"].default_value = 0.85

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

    add_area("KeyLight",  (5.0, 3.0, 6.0),  (0.0, 0.0, 0.0), 1600, 4.0, 3.0, (1.0, 0.98, 0.95))
    add_area("FillLight", (-5.5, 2.0, 1.5), (0.0, 0.0, 0.0), 520,  5.0, 3.5, (0.82, 0.90, 1.0))
    add_area("RimLight",  (-2.5, -5.5, 3.5),(0.0, 0.0, 0.0), 1100, 4.0, 2.5, (0.95, 0.98, 1.0))

    cam_d = bpy.data.cameras.new("StudioCam")
    cam_d.lens = 55.0
    cam_d.clip_start = 0.02
    cam_d.clip_end = 100.0
    cam = bpy.data.objects.new("StudioCam", cam_d)
    sc.collection.objects.link(cam)
    sc.camera = cam
    return sc, cam


def aim_cam(cam, pos, target, lens=55.0):
    cam.data.lens = lens
    cam.location = pos
    cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()


def hide_tree(root, hidden):
    for o in [root] + list(root.children_recursive):
        o.hide_render = True if "_Far" in o.name else hidden


def main():
    for builder in (build_pl10, build_pl12, build_pl15, build_yj12, build_jh7_tank):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        root, path = builder()
        export_gltf(root, path)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    r_pl10, _ = build_pl10()
    r_pl12, _ = build_pl12()
    r_pl15, _ = build_pl15()
    r_yj12, _ = build_yj12()
    r_tank, _ = build_jh7_tank()
    all_roots = [r_pl10, r_pl12, r_pl15, r_yj12, r_tank]
    sc, cam = setup_studio_eevee()

    def render(fn):
        sc.render.filepath = os.path.join(PREVIEW_DIR, fn)
        bpy.ops.render.render(write_still=True)

    # VIEW 1: 1:1 Scale Lineup
    for r in all_roots:
        hide_tree(r, False)
    r_pl10.location = (0.0, 0.0,  1.65)
    r_pl12.location = (0.0, 0.0,  0.95)
    r_pl15.location = (0.0, 0.0,  0.25)
    r_yj12.location = (0.0, 0.0, -0.75)
    r_tank.location = (0.0, 0.0, -1.85)
    aim_cam(cam, (-10.8, 0.4, 0.1), (0.0, 0.0, -0.10), lens=46.0)
    render("plan_ord_1_lineup.png")

    # VIEW 2: YJ-12 Hero 3/4 View (showing 45-deg hollow intakes + 0/90/180/270 wings & crisp YJ-12!)
    for r in all_roots:
        hide_tree(r, r != r_yj12)
    r_yj12.location = (0.0, 0.0, 0.0)
    aim_cam(cam, (-7.6, 4.6, 2.2), (0.0, 0.0, 0.0), lens=50.0)
    render("plan_ord_2_yj12_hero.png")

    # VIEW 3: PL-10 Hero 3/4 Close-Up
    for r in all_roots:
        hide_tree(r, r != r_pl10)
    r_pl10.location = (0.0, 0.0, 0.0)
    aim_cam(cam, (-3.9, 2.5, 1.3), (0.0, 0.0, 0.0), lens=52.0)
    render("plan_ord_3_pl10_hero.png")

    # VIEW 4: PL-12 (top) vs PL-15 (bottom) Profile Comparison
    for r in all_roots:
        hide_tree(r, r not in (r_pl12, r_pl15))
    r_pl12.location = (0.0, 0.0,  0.52)
    r_pl15.location = (0.0, 0.0, -0.52)
    aim_cam(cam, (-6.2, 1.4, 0.4), (0.0, 0.0, 0.0), lens=50.0)
    render("plan_ord_4_pl12_pl15_compare.png")

    # VIEW 5: JH-7A Ventral Drop Fuel Tank Hero 3/4 View
    for r in all_roots:
        hide_tree(r, r != r_tank)
    r_tank.location = (0.0, 0.0, 0.0)
    aim_cam(cam, (-6.0, 3.4, 1.8), (0.0, 0.0, 0.0), lens=50.0)
    render("plan_ord_5_tank_hero.png")

    print("ALL 5 PLANAF ORDNANCE ASSETS (PASS 2) EXPORTED & RENDERED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
