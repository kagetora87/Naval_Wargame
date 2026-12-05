"""
AAA USMC NMESIS (Oshkosh ROGUE-Fires JLTV 4x4 + Raytheon Twin-Canister NSM Launch Unit)
Blender 5.2 procedural hard-surface generator, 2048x2048 PBR texture baker, glTF exporter & studio renderer.

Coordinate system:
  Blender: +Y forward (front bumper), +X right (starboard), +Z up, tires resting flush at Z = 0.0.
  glTF export_yup=True -> Godot: -Z forward, +X right, +Y up.
  NLU_Elev rotation: +X positive (0 deg stowed -> +35 deg launch ready) in both Blender and Godot.
  NSM_Cover_1/2 rotation: +X negative (0 deg closed -> -100 deg open downward) in both Blender and Godot.
"""

import os
import math
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix

# ==============================================================================
# PATHS
# ==============================================================================
OUT_DIR = r"D:\Naval Wargame\assets\vehicles\nmesis"
TEX_DIR = os.path.join(OUT_DIR, "textures")
GLTF_PATH = os.path.join(OUT_DIR, "nmesis.gltf")
RENDER_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\b948ef4d-380a-4f3b-aa6d-251d56f230ac"

os.makedirs(TEX_DIR, exist_ok=True)
os.makedirs(RENDER_DIR, exist_ok=True)

# ==============================================================================
# BITMAP FONT (5x7) FOR CRISP MILITARY STENCILS ON 2048x2048 TEXTURES
# ==============================================================================
FONT_5X7 = {
    'A': ["01110", "10001", "10001", "11111", "10001", "10001", "10001"],
    'B': ["11110", "10001", "10001", "11110", "10001", "10001", "11110"],
    'C': ["01110", "10001", "10000", "10000", "10000", "10001", "01110"],
    'D': ["11110", "10001", "10001", "10001", "10001", "10001", "11110"],
    'E': ["11111", "10000", "10000", "11110", "10000", "10000", "11111"],
    'F': ["11111", "10000", "10000", "11110", "10000", "10000", "10000"],
    'G': ["01110", "10001", "10000", "10111", "10001", "10001", "01110"],
    'H': ["10001", "10001", "10001", "11111", "10001", "10001", "10001"],
    'I': ["01110", "00100", "00100", "00100", "00100", "00100", "01110"],
    'K': ["10001", "10010", "10100", "11000", "10100", "10010", "10001"],
    'L': ["10000", "10000", "10000", "10000", "10000", "10000", "11111"],
    'M': ["10001", "11011", "10101", "10101", "10001", "10001", "10001"],
    'N': ["10001", "11001", "10101", "10011", "10001", "10001", "10001"],
    'O': ["01110", "10001", "10001", "10001", "10001", "10001", "01110"],
    'P': ["11110", "10001", "10001", "11110", "10000", "10000", "10000"],
    'R': ["11110", "10001", "10001", "11110", "10100", "10010", "10001"],
    'S': ["01111", "10000", "10000", "01110", "00001", "00001", "11110"],
    'T': ["11111", "00100", "00100", "00100", "00100", "00100", "00100"],
    'U': ["10001", "10001", "10001", "10001", "10001", "10001", "01110"],
    'V': ["10001", "10001", "10001", "10001", "10001", "01010", "00100"],
    'W': ["10001", "10001", "10001", "10101", "10101", "11011", "10001"],
    'X': ["10001", "10001", "01010", "00100", "01010", "10001", "10001"],
    '0': ["01110", "10011", "10101", "10101", "11001", "10001", "01110"],
    '1': ["00100", "01100", "00100", "00100", "00100", "00100", "01110"],
    '2': ["01110", "10001", "00001", "00110", "01000", "10000", "11111"],
    '3': ["11110", "00001", "00001", "01110", "00001", "00001", "11110"],
    '4': ["00010", "00110", "01010", "10010", "11111", "00010", "00010"],
    '5': ["11111", "10000", "11110", "00001", "00001", "10001", "01110"],
    '6': ["01110", "10000", "11110", "10001", "10001", "10001", "01110"],
    '7': ["11111", "00001", "00010", "00100", "01000", "01000", "01000"],
    '8': ["01110", "10001", "10001", "01110", "10001", "10001", "01110"],
    '9': ["01110", "10001", "10001", "01111", "00001", "00001", "01110"],
    '-': ["00000", "00000", "00000", "11111", "00000", "00000", "00000"],
    '.': ["00000", "00000", "00000", "00000", "00000", "01100", "01100"],
    ' ': ["00000", "00000", "00000", "00000", "00000", "00000", "00000"],
}


def draw_text(img, text, x0, y0, scale, color):
    h, w, _ = img.shape
    cx = x0
    for ch in text.upper():
        glyph = FONT_5X7.get(ch, FONT_5X7[' '])
        for row_idx, row in enumerate(glyph):
            for col_idx, bit in enumerate(row):
                if bit == '1':
                    px0 = cx + col_idx * scale
                    py0 = y0 + (6 - row_idx) * scale
                    px1 = min(w, px0 + scale)
                    py1 = min(h, py0 + scale)
                    if px0 >= 0 and py0 >= 0 and px0 < w and py0 < h:
                        img[py0:py1, px0:px1] = color
        cx += 6 * scale


def save_np_png(arr_rgb, filepath, is_srgb=True):
    h, w, _ = arr_rgb.shape
    rgba = np.ones((h, w, 4), dtype=np.float32)
    rgba[:, :, :3] = np.clip(arr_rgb, 0.0, 1.0)
    img_name = os.path.basename(filepath)
    if img_name in bpy.data.images:
        bpy.data.images.remove(bpy.data.images[img_name])
    img = bpy.data.images.new(img_name, width=w, height=h, alpha=False, float_buffer=False)
    img.colorspace_settings.name = 'sRGB' if is_srgb else 'Non-Color'
    img.pixels.foreach_set(rgba.ravel())
    img.filepath_raw = filepath
    img.file_format = 'PNG'
    img.save()
    return img


def height_to_normal(height, strength=3.0):
    gx = np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)
    gy = np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)
    nx = -gx * strength
    ny = -gy * strength
    nz = np.ones_like(height)
    norm = np.sqrt(nx * nx + ny * ny + nz * nz) + 1e-8
    out = np.zeros((height.shape[0], height.shape[1], 3), dtype=np.float32)
    out[:, :, 0] = (nx / norm) * 0.5 + 0.5
    out[:, :, 1] = (ny / norm) * 0.5 + 0.5
    out[:, :, 2] = (nz / norm) * 0.5 + 0.5
    return out


def value_noise_2d(h, w, cell, seed=0):
    rng = np.random.default_rng(seed)
    gh, gw = max(2, h // cell), max(2, w // cell)
    grid = rng.random((gh, gw), dtype=np.float32)
    y = np.linspace(0, gh, h, endpoint=False)
    x = np.linspace(0, gw, w, endpoint=False)
    yi = np.floor(y).astype(np.int32)
    xi = np.floor(x).astype(np.int32)
    yf = (y - yi)[:, None]
    xf = (x - xi)[None, :]
    yi1 = (yi + 1) % gh
    xi1 = (xi + 1) % gw
    c00 = grid[yi[:, None], xi[None, :]]
    c10 = grid[yi[:, None], xi1[None, :]]
    c01 = grid[yi1[:, None], xi[None, :]]
    c11 = grid[yi1[:, None], xi1[None, :]]
    sx = xf * xf * (3.0 - 2.0 * xf)
    sy = yf * yf * (3.0 - 2.0 * yf)
    return (c00 * (1 - sx) + c10 * sx) * (1 - sy) + (c01 * (1 - sx) + c11 * sx) * sy


def fbm_2d(h, w, seed=0):
    n = np.zeros((h, w), dtype=np.float32)
    for cell, amp, s in [(256, 0.45, 1), (64, 0.30, 2), (16, 0.17, 3), (4, 0.08, 4)]:
        n += value_noise_2d(h, w, cell, seed + s * 17) * amp
    return n


# ==============================================================================
# 1. GENERATE REAL 2048x2048 PBR TEXTURE SET
# ==============================================================================
def generate_all_textures():
    print("[NMESIS] Generating 2048x2048 AAA PBR texture set...")
    S = 2048
    yy, xx = np.ogrid[:S, :S]

    # ------------------------------------------------------------------
    # A. CHASSIS TEXTURE SET (Dead-matte USMC CARC Olive Drab Green)
    # ------------------------------------------------------------------
    noise_c = fbm_2d(S, S, seed=101)
    fine_c = value_noise_2d(S, S, 4, seed=109)

    base_od = np.array([0.270, 0.318, 0.232], dtype=np.float32)
    albedo = np.ones((S, S, 3), dtype=np.float32) * base_od
    albedo += (noise_c[:, :, None] - 0.5) * np.array([0.048, 0.052, 0.040], dtype=np.float32)
    albedo += (fine_c[:, :, None] - 0.5) * 0.016

    height = np.ones((S, S), dtype=np.float32) * 0.5 + (noise_c - 0.5) * 0.032 + (fine_c - 0.5) * 0.016
    ao = np.ones((S, S), dtype=np.float32)
    rough = np.ones((S, S), dtype=np.float32) * 0.85 + (noise_c - 0.5) * 0.10
    metal = np.zeros((S, S), dtype=np.float32)

    # Large armor plate seams & subtle per-plate tone shift
    panel_x = [0, 682, 1365, 2048]
    panel_y = [0, 682, 1365, 2048]
    rng = np.random.default_rng(42)
    for i in range(len(panel_y) - 1):
        for j in range(len(panel_x) - 1):
            albedo[panel_y[i]:panel_y[i + 1], panel_x[j]:panel_x[j + 1]] += rng.uniform(-0.012, 0.012)

    for px in panel_x[1:-1]:
        height[:, px - 2:px + 2] -= 0.14
        ao[:, px - 4:px + 4] *= 0.80
        albedo[:, px - 2:px + 2] *= 0.82
    for py in panel_y[1:-1]:
        height[py - 2:py + 2, :] -= 0.14
        ao[py - 4:py + 4, :] *= 0.80
        albedo[py - 2:py + 2, :] *= 0.82

    # Perimeter armor bolts along seams
    for py in panel_y[1:-1]:
        for offset in (-18, 18):
            ry = py + offset
            for rx in range(36, S - 24, 88):
                ys = slice(max(0, ry - 7), min(S, ry + 8))
                xs = slice(max(0, rx - 7), min(S, rx + 8))
                r2 = (yy[ys, :] - ry) ** 2 + (xx[:, xs] - rx) ** 2
                mask = r2 <= 22
                ring = (r2 > 18) & (r2 <= 34)
                height[ys, xs][mask] += 0.16
                ao[ys, xs][ring] *= 0.80
                metal[ys, xs][mask] = 0.28
                rough[ys, xs][mask] = 0.52

    # Subtle CARC road-dust breakup
    dust_mask = np.clip((noise_c - 0.50) * 0.58, 0.0, 0.30)
    dust_col = np.array([0.36, 0.34, 0.28], dtype=np.float32)
    albedo = albedo * (1.0 - dust_mask[:, :, None]) + dust_col * dust_mask[:, :, None]
    rough = np.clip(rough + dust_mask * 0.08, 0.45, 0.96)

    normal_c = height_to_normal(height, strength=4.0)
    orm_c = np.stack([np.clip(ao, 0, 1), np.clip(rough, 0, 1), np.clip(metal, 0, 1)], axis=-1)

    save_np_png(albedo, os.path.join(TEX_DIR, "nmesis_chassis_albedo.png"), is_srgb=True)
    save_np_png(normal_c, os.path.join(TEX_DIR, "nmesis_chassis_normal.png"), is_srgb=False)
    save_np_png(orm_c, os.path.join(TEX_DIR, "nmesis_chassis_orm.png"), is_srgb=False)

    # ------------------------------------------------------------------
    # A2. DEDICATED CRISP USMC DATA PLACARD + HOOD STENCIL + PERFORATED GRILLE/EXHAUST
    # ------------------------------------------------------------------
    dp_w, dp_h = 1024, 512
    dp = np.ones((dp_h, dp_w, 3), dtype=np.float32) * np.array([0.82, 0.83, 0.80], dtype=np.float32)
    dp[:16, :] = 0.12
    dp[-16:, :] = 0.12
    dp[:, :16] = 0.12
    dp[:, -16:] = 0.12
    dp[340:352, 24:dp_w - 24] = 0.18
    draw_text(dp, "USMC ROGUE-FIRES", 52, 395, 7, np.array([0.07, 0.08, 0.07]))
    draw_text(dp, "NMESIS LAUNCH UNIT", 52, 265, 6, np.array([0.08, 0.09, 0.08]))
    draw_text(dp, "GVW 10200 KG  4X4", 52, 185, 6, np.array([0.12, 0.12, 0.12]))
    draw_text(dp, "CAUTION AUTONOMOUS", 52, 85, 6, np.array([0.74, 0.10, 0.07]))
    save_np_png(dp, os.path.join(TEX_DIR, "nmesis_placard_albedo.png"), is_srgb=True)

    # Hood side stencil ("USMC 627561" in crisp pale tan/yellow on CARC Olive Drab, matching ref1 & ref4!)
    st_w, st_h = 1024, 256
    st = np.ones((st_h, st_w, 3), dtype=np.float32) * base_od
    st += (value_noise_2d(st_h, st_w, 16, seed=77)[:, :, None] - 0.5) * 0.025
    draw_text(st, "USMC 627561", 55, 86, 13, np.array([0.86, 0.81, 0.60]))
    save_np_png(st, os.path.join(TEX_DIR, "nmesis_hood_stencil.png"), is_srgb=True)

    # Coarse Diamond Honeycomb Grille Texture (512x512)
    gs = 512
    gy, gx = np.ogrid[:gs, :gs]
    d1 = np.abs(((gx + gy) % 24) - 12)
    d2 = np.abs(((gx - gy) % 24) - 12)
    wire = ((d1 < 2.2) | (d2 < 2.2)).astype(np.float32)
    gr_alb = np.ones((gs, gs, 3), dtype=np.float32) * np.array([0.015, 0.017, 0.019], dtype=np.float32)
    gr_alb = gr_alb * (1.0 - wire[:, :, None]) + np.array([0.075, 0.080, 0.085], dtype=np.float32) * wire[:, :, None]
    gr_nrm = height_to_normal(wire * 0.6, strength=5.0)
    save_np_png(gr_alb, os.path.join(TEX_DIR, "nmesis_grille_albedo.png"), is_srgb=True)
    save_np_png(gr_nrm, os.path.join(TEX_DIR, "nmesis_grille_normal.png"), is_srgb=False)

    # Perforated Exhaust Heat Shield Texture (512x512)
    px_m = (gx % 20) - 10
    py_m = (gy % 20) - 10
    hole = ((px_m * px_m + py_m * py_m) < 28).astype(np.float32)
    ex_alb = np.ones((gs, gs, 3), dtype=np.float32) * np.array([0.095, 0.092, 0.088], dtype=np.float32)
    ex_alb = ex_alb * (1.0 - hole[:, :, None]) + np.array([0.012, 0.012, 0.012], dtype=np.float32) * hole[:, :, None]
    ex_nrm = height_to_normal(1.0 - hole * 0.7, strength=5.0)
    save_np_png(ex_alb, os.path.join(TEX_DIR, "nmesis_exhaust_albedo.png"), is_srgb=True)
    save_np_png(ex_nrm, os.path.join(TEX_DIR, "nmesis_exhaust_normal.png"), is_srgb=False)

    # ------------------------------------------------------------------
    # B. CANISTER TEXTURE SET (Semi-matte Weathered Light Naval Gray)
    #   v in [0.0, 0.50]: Clean weathered naval gray (top, bottom, doors, rear)
    #   v in [0.50, 1.00]: Full-length canister side wall with crisp stencils & 1.1E diamond
    # ------------------------------------------------------------------
    noise_k = fbm_2d(S, S, seed=202)
    fine_k = value_noise_2d(S, S, 4, seed=211)

    base_gray = np.array([0.650, 0.675, 0.690], dtype=np.float32)
    alb_k = np.ones((S, S, 3), dtype=np.float32) * base_gray
    alb_k += (noise_k[:, :, None] - 0.5) * np.array([0.052, 0.052, 0.048], dtype=np.float32)
    alb_k += (fine_k[:, :, None] - 0.5) * 0.014

    h_k = np.ones((S, S), dtype=np.float32) * 0.5 + (noise_k - 0.5) * 0.022 + (fine_k - 0.5) * 0.010
    ao_k = np.ones((S, S), dtype=np.float32)
    rough_k = np.ones((S, S), dtype=np.float32) * 0.58 + (noise_k - 0.5) * 0.12
    metal_k = np.ones((S, S), dtype=np.float32) * 0.16

    # Panel weld seams & subtle vertical bolted panel seams on canister side walls (ref2 & ref3!)
    for px in [341, 682, 1024, 1365, 1706]:
        h_k[:, px - 2:px + 2] -= 0.16
        ao_k[:, px - 4:px + 4] *= 0.80
        alb_k[:, px - 2:px + 2] *= 0.84
        # Vertical rivet/bolt column along each side panel seam
        for ry in range(1180, 1900, 56):
            for dx_b in (-12, 12):
                bx = px + dx_b
                ys = slice(ry - 5, ry + 6)
                xs = slice(bx - 5, bx + 6)
                r2 = (yy[ys, :] - ry) ** 2 + (xx[:, xs] - bx) ** 2
                m_b = r2 <= 14
                h_k[ys, xs][m_b] += 0.14
                ao_k[ys, xs][m_b] *= 0.82
                metal_k[ys, xs][m_b] = 0.45
    for py in [1024, 1140, 1920]:
        h_k[py - 2:py + 2, :] -= 0.14
        ao_k[py - 4:py + 4, :] *= 0.82
        alb_k[py - 2:py + 2, :] *= 0.85

    # Subtle grime/metallic wear along lower rail edge (v in [0.50..0.56])
    side_wear = np.zeros((S, S), dtype=np.float32)
    side_wear[1024:1150, :] = np.linspace(1.0, 0.0, 126)[:, None]
    metal_k = np.clip(metal_k + side_wear * 0.45 * noise_k, 0.0, 0.82)
    rough_k = np.clip(rough_k - side_wear * 0.18 * noise_k, 0.28, 0.85)
    alb_k = alb_k * (1.0 - side_wear[:, :, None] * 0.14)

    # Explosive 1.1E Orange/Red Hazard Diamond (properly proportioned per ref3)
    cx, cy = 1040, 1525
    ys = slice(cy - 60, cy + 60)
    xs = slice(cx - 60, cx + 60)
    dy_m = np.abs(yy[ys, :] - cy)
    dx_m = np.abs(xx[:, xs] - cx)
    d_mask = (dx_m + dy_m) <= 50
    d_border = ((dx_m + dy_m) > 44) & ((dx_m + dy_m) <= 50)
    alb_k[ys, xs][d_mask] = np.array([0.85, 0.25, 0.07], dtype=np.float32)
    alb_k[ys, xs][d_border] = np.array([0.08, 0.08, 0.08], dtype=np.float32)
    rough_k[ys, xs][d_mask] = 0.40
    draw_text(alb_k, "1.1E", cx - 32, cy - 10, 3, np.array([0.08, 0.08, 0.08]))

    # Secondary smaller orange tag beside diamond
    alb_k[1498:1552, 1120:1188] = np.array([0.84, 0.30, 0.08], dtype=np.float32)
    draw_text(alb_k, "NSM", 1128, 1515, 3, np.array([0.08, 0.08, 0.08]))

    # White technical label above diamond
    alb_k[1610:1668, 955:1210] = np.array([0.88, 0.89, 0.88], dtype=np.float32)
    draw_text(alb_k, "NSM CANISTER", 972, 1628, 3, np.array([0.10, 0.10, 0.10]))

    # Symmetric stencils along lower rail (read left-to-right right-side-up on BOTH sides!)
    st_dark = np.array([0.12, 0.13, 0.14], dtype=np.float32)
    draw_text(alb_k, "LIFTING POINT", 120, 1165, 4, st_dark)
    draw_text(alb_k, "FORK LIFT MAX 1440", 540, 1165, 4, st_dark)
    draw_text(alb_k, "FORK LIFT MAX 1440", 1160, 1165, 4, st_dark)
    draw_text(alb_k, "LIFTING POINT", 1680, 1165, 4, st_dark)

    normal_k = height_to_normal(h_k, strength=3.4)
    orm_k = np.stack([np.clip(ao_k, 0, 1), np.clip(rough_k, 0, 1), np.clip(metal_k, 0, 1)], axis=-1)

    save_np_png(alb_k, os.path.join(TEX_DIR, "nmesis_canister_albedo.png"), is_srgb=True)
    save_np_png(normal_k, os.path.join(TEX_DIR, "nmesis_canister_normal.png"), is_srgb=False)
    save_np_png(orm_k, os.path.join(TEX_DIR, "nmesis_canister_orm.png"), is_srgb=False)

    # ------------------------------------------------------------------
    # C. TIRE TEXTURE SET (Smooth dark matte rubber sidewalls + dusty tread crown, ZERO radial striping!)
    # ------------------------------------------------------------------
    noise_t = fbm_2d(S, S, seed=303)
    fine_t = value_noise_2d(S, S, 4, seed=317)

    rubber_dark = np.array([0.095, 0.098, 0.102], dtype=np.float32)
    dust_tread = np.array([0.205, 0.195, 0.178], dtype=np.float32)

    # Profile V in [0..1]: 0.0..0.28 = inner sidewall, 0.28..0.72 = tread crown, 0.72..1.0 = outer sidewall
    v_prof = np.linspace(0.0, 1.0, S)[None, :]
    in_tread = ((v_prof >= 0.28) & (v_prof <= 0.72)).astype(np.float32)

    # Smooth uniform dark matte rubber everywhere first
    alb_t = np.ones((S, S, 3), dtype=np.float32) * rubber_dark
    alb_t += (fine_t[:, :, None] - 0.5) * 0.014

    # Subtle dusty rubber ONLY inside tread crown & very faint road dust on lower shoulder
    tread_dust = in_tread * (0.18 + 0.35 * noise_t)
    sidewall_dust = (1.0 - in_tread) * (0.04 + 0.08 * noise_t)
    total_dust = np.clip(tread_dust + sidewall_dust, 0.0, 0.42)
    alb_t = alb_t * (1.0 - total_dust[:, :, None]) + dust_tread * total_dust[:, :, None]

    # Subtle fine rubber grain + faint circumferential bead line on sidewall (NO radial bars!)
    h_t = np.ones((S, S), dtype=np.float32) * 0.5 + (fine_t - 0.5) * 0.04
    # Subtle tread siping micro-relief inside crown only
    u_ang = np.linspace(0, 28, S, endpoint=False)[:, None]
    sipe = in_tread * (0.5 + 0.5 * np.sin((u_ang + np.abs(v_prof - 0.5) * 6.0) * math.pi * 2.0)) * 0.18
    h_t += sipe

    ao_t = np.clip(0.88 - in_tread * 0.12 + (fine_t - 0.5) * 0.06, 0.65, 1.0)
    rough_t = np.clip(0.87 + (noise_t - 0.5) * 0.07, 0.78, 0.96)
    metal_t = np.zeros((S, S), dtype=np.float32)

    normal_t = height_to_normal(h_t, strength=2.6)
    orm_t = np.stack([ao_t, rough_t, metal_t], axis=-1)

    save_np_png(alb_t, os.path.join(TEX_DIR, "nmesis_tire_albedo.png"), is_srgb=True)
    save_np_png(normal_t, os.path.join(TEX_DIR, "nmesis_tire_normal.png"), is_srgb=False)
    save_np_png(orm_t, os.path.join(TEX_DIR, "nmesis_tire_orm.png"), is_srgb=False)
    print("[NMESIS] All 2048x2048 PBR textures + detail maps generated.")


# ==============================================================================
# 2. PBR MATERIAL BUILDER
# ==============================================================================
def get_or_create_gltf_ao_group():
    name = "glTF Material Output"
    if name in bpy.data.node_groups:
        return bpy.data.node_groups[name]
    ng = bpy.data.node_groups.new(name, "ShaderNodeTree")
    ng.interface.new_socket(name="Occlusion", in_out='INPUT', socket_type='NodeSocketFloat')
    return ng


def make_textured_pbr(name, prefix, normal_strength=1.0):
    mat = bpy.data.materials.new(name)
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    out.location = (500, 0)
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.location = (180, 0)
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    img_alb = bpy.data.images.load(os.path.join(TEX_DIR, f"{prefix}_albedo.png"), check_existing=True)
    img_alb.colorspace_settings.name = 'sRGB'
    tex_alb = nt.nodes.new("ShaderNodeTexImage")
    tex_alb.image = img_alb
    tex_alb.location = (-420, 260)
    nt.links.new(tex_alb.outputs["Color"], bsdf.inputs["Base Color"])

    img_orm = bpy.data.images.load(os.path.join(TEX_DIR, f"{prefix}_orm.png"), check_existing=True)
    img_orm.colorspace_settings.name = 'Non-Color'
    tex_orm = nt.nodes.new("ShaderNodeTexImage")
    tex_orm.image = img_orm
    tex_orm.location = (-420, -20)

    sep = nt.nodes.new("ShaderNodeSeparateColor")
    sep.location = (-140, -20)
    nt.links.new(tex_orm.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])

    gltf_ao = nt.nodes.new("ShaderNodeGroup")
    gltf_ao.node_tree = get_or_create_gltf_ao_group()
    gltf_ao.location = (180, -240)
    nt.links.new(sep.outputs["Red"], gltf_ao.inputs["Occlusion"])

    img_nrm = bpy.data.images.load(os.path.join(TEX_DIR, f"{prefix}_normal.png"), check_existing=True)
    img_nrm.colorspace_settings.name = 'Non-Color'
    tex_nrm = nt.nodes.new("ShaderNodeTexImage")
    tex_nrm.image = img_nrm
    tex_nrm.location = (-420, -320)

    nrm_map = nt.nodes.new("ShaderNodeNormalMap")
    nrm_map.inputs["Strength"].default_value = normal_strength
    nrm_map.location = (-100, -320)
    nt.links.new(tex_nrm.outputs["Color"], nrm_map.inputs["Color"])
    nt.links.new(nrm_map.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def make_simple_tex_pbr(name, alb_file, nrm_file=None, roughness=0.55, metallic=0.1, nrm_strength=1.0):
    mat = bpy.data.materials.new(name)
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    img_alb = bpy.data.images.load(os.path.join(TEX_DIR, alb_file), check_existing=True)
    img_alb.colorspace_settings.name = 'sRGB'
    tex_alb = nt.nodes.new("ShaderNodeTexImage")
    tex_alb.image = img_alb
    nt.links.new(tex_alb.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    if nrm_file:
        img_nrm = bpy.data.images.load(os.path.join(TEX_DIR, nrm_file), check_existing=True)
        img_nrm.colorspace_settings.name = 'Non-Color'
        tex_nrm = nt.nodes.new("ShaderNodeTexImage")
        tex_nrm.image = img_nrm
        nm = nt.nodes.new("ShaderNodeNormalMap")
        nm.inputs["Strength"].default_value = nrm_strength
        nt.links.new(tex_nrm.outputs["Color"], nm.inputs["Color"])
        nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def make_solid_pbr(name, color, roughness=0.55, metallic=0.1, emission=None, emission_strength=0.0):
    mat = bpy.data.materials.new(name)
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    if emission is not None and emission_strength > 0.0:
        bsdf.inputs["Emission Color"].default_value = (*emission, 1.0)
        bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def create_materials():
    mats = {}
    mats["chassis"] = make_textured_pbr("Mat_NMESIS_Chassis", "nmesis_chassis", normal_strength=0.95)
    mats["canister"] = make_textured_pbr("Mat_NMESIS_Canister", "nmesis_canister", normal_strength=0.90)
    mats["tire"] = make_textured_pbr("Mat_NMESIS_Tire", "nmesis_tire", normal_strength=0.90)

    mats["grille"] = make_simple_tex_pbr("Mat_Grille", "nmesis_grille_albedo.png", "nmesis_grille_normal.png",
                                         roughness=0.72, metallic=0.35, nrm_strength=1.2)
    mats["exhaust_perf"] = make_simple_tex_pbr("Mat_ExhaustPerf", "nmesis_exhaust_albedo.png", "nmesis_exhaust_normal.png",
                                               roughness=0.52, metallic=0.72, nrm_strength=1.3)
    mats["placard"] = make_simple_tex_pbr("Mat_Placard", "nmesis_placard_albedo.png", roughness=0.45, metallic=0.0)
    mats["placard"].use_backface_culling = True
    mats["hood_stencil"] = make_simple_tex_pbr("Mat_HoodStencil", "nmesis_hood_stencil.png", roughness=0.86, metallic=0.0)
    mats["hood_stencil"].use_backface_culling = True

    mats["black_steel"] = make_solid_pbr("Mat_BlackSteel", (0.042, 0.045, 0.048), roughness=0.52, metallic=0.45)
    mats["composite_black"] = make_solid_pbr("Mat_CompositeBlack", (0.032, 0.034, 0.036), roughness=0.76, metallic=0.06)
    mats["exhaust_pipe"] = make_solid_pbr("Mat_ExhaustPipe", (0.075, 0.070, 0.065), roughness=0.54, metallic=0.75)
    mats["interior"] = make_solid_pbr("Mat_CanisterInterior", (0.022, 0.025, 0.028), roughness=0.88, metallic=0.18)
    mats["chrome"] = make_solid_pbr("Mat_Chrome", (0.84, 0.86, 0.88), roughness=0.10, metallic=0.98)
    mats["gunmetal"] = make_solid_pbr("Mat_Gunmetal", (0.14, 0.15, 0.16), roughness=0.38, metallic=0.78)
    mats["gps_white"] = make_solid_pbr("Mat_GPSWhite", (0.86, 0.86, 0.83), roughness=0.36, metallic=0.02)
    mats["gps_tan"] = make_solid_pbr("Mat_GPSTan", (0.56, 0.52, 0.40), roughness=0.55, metallic=0.04)
    mats["sensor_glass"] = make_solid_pbr("Mat_SensorGlass", (0.015, 0.042, 0.055), roughness=0.04, metallic=0.30)
    mats["headlight"] = make_solid_pbr(
        "Mat_HeadlightLED", (0.95, 0.97, 1.0), roughness=0.06, metallic=0.05,
        emission=(0.95, 0.98, 1.0), emission_strength=6.0
    )
    mats["amber_light"] = make_solid_pbr(
        "Mat_AmberLED", (0.95, 0.42, 0.03), roughness=0.14, metallic=0.05,
        emission=(1.0, 0.44, 0.02), emission_strength=4.8
    )
    mats["tail_red"] = make_solid_pbr(
        "Mat_TailRed", (0.82, 0.04, 0.03), roughness=0.16, metallic=0.05,
        emission=(0.95, 0.06, 0.03), emission_strength=2.4
    )
    mats["nsm_body"] = make_solid_pbr("Mat_NSM_Body", (0.48, 0.52, 0.56), roughness=0.40, metallic=0.22)
    mats["nsm_seeker"] = make_solid_pbr("Mat_NSM_Seeker", (0.03, 0.04, 0.055), roughness=0.05, metallic=0.42)
    mats["nsm_booster"] = make_solid_pbr("Mat_NSM_Booster", (0.15, 0.15, 0.17), roughness=0.45, metallic=0.75)
    return mats


# ==============================================================================
# 3. BMESH & OBJECT HELPERS
# ==============================================================================
def box_project_uvs(bm, scale=0.35, uv_region=None):
    uv_layer = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in f.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                u, v = co.x * scale, co.y * scale
            elif ax >= ay and ax >= az:
                u, v = co.y * scale, co.z * scale
            else:
                u, v = co.x * scale, co.z * scale
            if uv_region is not None:
                u0, v0, u1, v1 = uv_region
                u = u0 + (u % 1.0) * (u1 - u0)
                v = v0 + (v % 1.0) * (v1 - v0)
            loop[uv_layer].uv = (u, v)


def finalize_mesh(bm, name, mat, parent=None, loc=(0, 0, 0), rot=(0, 0, 0),
                  uv_scale=0.35, auto_uv=True, smooth_angle=35.0):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if auto_uv:
        box_project_uvs(bm, scale=uv_scale)
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()

    n_polys = len(mesh.polygons)
    if n_polys > 0:
        mesh.polygons.foreach_set("use_smooth", [True] * n_polys)

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    obj.location = loc
    obj.rotation_euler = rot
    if mat is not None:
        if isinstance(mat, list):
            for m in mat:
                obj.data.materials.append(m)
        else:
            obj.data.materials.append(mat)
    if parent is not None:
        obj.parent = parent

    mod = obj.modifiers.new("EdgeSplit", 'EDGE_SPLIT')
    mod.split_angle = math.radians(smooth_angle)
    mod.use_edge_angle = True
    return obj


def add_beveled_box(bm, center, size, bevel=0.014, segments=2, mat_idx=0):
    sx, sy, sz = size
    mat = Matrix.Translation(center) @ Matrix.Diagonal((sx, sy, sz, 1.0))
    ret = bmesh.ops.create_cube(bm, size=1.0, matrix=mat)
    verts = ret["verts"]
    edges = list({e for v in verts for e in v.link_edges})
    faces = list({f for v in verts for f in v.link_faces})
    for f in faces:
        f.material_index = mat_idx
    if bevel > 0.0:
        b = min(bevel, min(sx, sy, sz) * 0.35)
        res = bmesh.ops.bevel(
            bm, geom=edges, offset=b, offset_type='OFFSET',
            segments=segments, profile=0.5, affect='EDGES', clamp_overlap=True
        )
        for f in res.get("faces", []):
            f.material_index = mat_idx
    return verts


def add_cylinder_part(bm, p0, p1, r0, r1=None, segs=24, cap=True, mat_idx=0):
    if r1 is None:
        r1 = r0
    v0 = Vector(p0)
    v1 = Vector(p1)
    dv = v1 - v0
    length = dv.length
    if length < 1e-5:
        return
    mid = (v0 + v1) * 0.5
    quat = Vector((0, 0, 1)).rotation_difference(dv.normalized())
    mat = Matrix.Translation(mid) @ quat.to_matrix().to_4x4()
    ret = bmesh.ops.create_cone(
        bm, cap_ends=cap, cap_tris=False, segments=segs,
        radius1=r0, radius2=r1, depth=length, matrix=mat
    )
    for v in ret["verts"]:
        for f in v.link_faces:
            f.material_index = mat_idx


def add_hollow_tube(bm, p0, p1, r_out, r_in, segs=20, mat_idx=0):
    """Add a real hollow open-ended tube (e.g. hollow bumper brush-guard horns)."""
    v0 = Vector(p0)
    v1 = Vector(p1)
    dv = v1 - v0
    if dv.length < 1e-5:
        return
    z_axis = dv.normalized()
    up = Vector((0, 0, 1)) if abs(z_axis.z) < 0.9 else Vector((1, 0, 0))
    x_axis = up.cross(z_axis).normalized()
    y_axis = z_axis.cross(x_axis).normalized()

    out0, out1, in0, in1 = [], [], [], []
    for k in range(segs):
        a = 2.0 * math.pi * k / segs
        ca, sa = math.cos(a), math.sin(a)
        dir_r = x_axis * ca + y_axis * sa
        out0.append(bm.verts.new(v0 + dir_r * r_out))
        out1.append(bm.verts.new(v1 + dir_r * r_out))
        in0.append(bm.verts.new(v0 + dir_r * r_in))
        in1.append(bm.verts.new(v1 + dir_r * r_in))

    for k in range(segs):
        kn = (k + 1) % segs
        for quad in [
            (out0[k], out0[kn], out1[kn], out1[k]),
            (in0[kn], in0[k], in1[k], in1[kn]),
            (out0[kn], out0[k], in0[k], in0[kn]),
            (out1[k], out1[kn], in1[kn], in1[k]),
        ]:
            try:
                f = bm.faces.new(quad)
                f.material_index = mat_idx
            except ValueError:
                pass


def add_loft(bm, sections, closed_loop=True, cap_start=True, cap_end=True, mat_idx=0):
    rings = []
    for sec in sections:
        rings.append([bm.verts.new(Vector(p)) for p in sec])
    n = len(rings[0])
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        count = n if closed_loop else n - 1
        for j in range(count):
            jn = (j + 1) % n
            try:
                f = bm.faces.new((r0[j], r0[jn], r1[jn], r1[j]))
                f.material_index = mat_idx
            except ValueError:
                pass
    if cap_start and len(rings[0]) >= 3:
        try:
            f = bm.faces.new(list(reversed(rings[0])))
            f.material_index = mat_idx
        except ValueError:
            pass
    if cap_end and len(rings[-1]) >= 3:
        try:
            f = bm.faces.new(rings[-1])
            f.material_index = mat_idx
        except ValueError:
            pass


def make_empty(name, loc=(0, 0, 0), rot=(0, 0, 0), parent=None, size=0.18):
    emp = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(emp)
    emp.empty_display_type = 'ARROWS'
    emp.empty_display_size = size
    emp.location = loc
    emp.rotation_euler = rot
    if parent is not None:
        emp.parent = parent
    return emp


# ==============================================================================
# 4. WHEEL & MICHELIN XZL 395/85R20 TIRE + DEEP-DISH 8-LUG BEADLOCK RIM (R=0.59m)
# ==============================================================================
def build_wheel(name, is_right, mats, parent=None, loc=(0, 0, 0)):
    """
    Michelin XZL 395/85R20 tire + deep-dish 8-lug military CTIS beadlock rim.
    Exact outer radius = 0.590 m, width = 0.40 m, smooth dark rubber sidewalls,
    staggered rounded-shoulder chevron tread lugs, spinning concentrically around local X.
    """
    bm = bmesh.new()
    # Material slots: 0=tire, 1=black_steel (rim), 2=gunmetal (lugs & beadlock bolts)
    outer_sign = 1.0 if is_right else -1.0
    uv_layer = bm.loops.layers.uv.verify()

    # --- A. Smooth Lathed Tire Carcass (R_base = 0.566, lugs reach exact 0.590 m) ---
    segs_c = 56
    profile = [
        (-0.155, 0.278),
        (-0.178, 0.305),
        (-0.196, 0.365),
        (-0.200, 0.435),
        (-0.194, 0.500),
        (-0.174, 0.548),
        (-0.145, 0.564),
        (-0.075, 0.567),
        (0.000, 0.568),
        (0.075, 0.567),
        (0.145, 0.564),
        (0.174, 0.548),
        (0.194, 0.500),
        (0.200, 0.435),
        (0.196, 0.365),
        (0.178, 0.305),
        (0.155, 0.278),
    ]
    rings = []
    for i in range(segs_c):
        ang = (2.0 * math.pi * i) / segs_c
        ca, sa = math.cos(ang), math.sin(ang)
        rings.append([bm.verts.new((px, pr * ca, pr * sa)) for px, pr in profile])

    n_p = len(profile)
    for i in range(segs_c):
        inext = (i + 1) % segs_c
        u0 = i / segs_c
        u1 = (i + 1) / segs_c
        for j in range(n_p - 1):
            v0 = j / (n_p - 1)
            v1 = (j + 1) / (n_p - 1)
            f = bm.faces.new((rings[i][j], rings[inext][j], rings[inext][j + 1], rings[i][j + 1]))
            f.material_index = 0
            f.loops[0][uv_layer].uv = (u0, v0)
            f.loops[1][uv_layer].uv = (u1, v0)
            f.loops[2][uv_layer].uv = (u1, v1)
            f.loops[3][uv_layer].uv = (u0, v1)

    # --- B. Staggered Michelin XZL Rounded-Shoulder Chevron Tread Blocks (max R = exact 0.590 m) ---
    n_lugs = 24
    for side in (-1, 1):
        for k in range(n_lugs):
            ang = (2.0 * math.pi * (k + (0.5 if side > 0 else 0.0))) / n_lugs
            r_mid = 0.573
            cy, cz = r_mid * math.cos(ang), r_mid * math.sin(ang)
            radial = Vector((0, math.cos(ang), math.sin(ang)))
            tang = Vector((0, -math.sin(ang), math.cos(ang)))
            rot_m = Matrix((
                (1, tang.x, radial.x, 0),
                (0, tang.y, radial.y, 0),
                (0, tang.z, radial.z, 0),
                (0, 0, 0, 1)
            ))
            # Outer shoulder chevron lug (beveled & tapered for realistic rounded tire shoulder!)
            skew = Matrix.Rotation(side * 0.28, 4, 'Z')
            lug_m = Matrix.Translation((side * 0.118, cy, cz)) @ rot_m @ skew @ Matrix.Diagonal((0.105, 0.092, 0.032, 1.0))
            ret = bmesh.ops.create_cube(bm, size=1.0, matrix=lug_m)
            edges = list({e for v in ret["verts"] for e in v.link_edges})
            res = bmesh.ops.bevel(bm, geom=edges, offset=0.008, segments=1, affect='EDGES', clamp_overlap=True)
            all_v = [v for v in res.get("verts", []) if v.is_valid]
            for v in all_v:
                # Taper outer shoulder slightly so tire silhouette is smoothly crowned
                rad_limit = 0.590 - max(0.0, (abs(v.co.x) - 0.125) * 0.22)
                rad_yz = math.hypot(v.co.y, v.co.z)
                if rad_yz > rad_limit:
                    s = rad_limit / rad_yz
                    v.co.y *= s
                    v.co.z *= s
                for f in v.link_faces:
                    f.material_index = 0
                    for lp in f.loops:
                        lp[uv_layer].uv = (k / n_lugs, 0.50)

            # Center staggered chevron block
            ang2 = ang + math.pi / n_lugs
            cy2, cz2 = r_mid * math.cos(ang2), r_mid * math.sin(ang2)
            radial2 = Vector((0, math.cos(ang2), math.sin(ang2)))
            tang2 = Vector((0, -math.sin(ang2), math.cos(ang2)))
            rot_m2 = Matrix((
                (1, tang2.x, radial2.x, 0),
                (0, tang2.y, radial2.y, 0),
                (0, tang2.z, radial2.z, 0),
                (0, 0, 0, 1)
            ))
            lug_m2 = Matrix.Translation((side * 0.036, cy2, cz2)) @ rot_m2 @ Matrix.Rotation(-side * 0.18, 4, 'Z') @ Matrix.Diagonal((0.058, 0.088, 0.032, 1.0))
            ret2 = bmesh.ops.create_cube(bm, size=1.0, matrix=lug_m2)
            for v in ret2["verts"]:
                rad_yz = math.hypot(v.co.y, v.co.z)
                if rad_yz > 0.590:
                    s = 0.590 / rad_yz
                    v.co.y *= s
                    v.co.z *= s
                for f in v.link_faces:
                    f.material_index = 0
                    for lp in f.loops:
                        lp[uv_layer].uv = (k / n_lugs, 0.50)

    # --- C. Deep-Dish 8-Lug Military CTIS Beadlock Rim (20-inch) ---
    # Inner barrel & recessed deep dish (center face sits deep at 0.055 m while outer rim lip is at 0.165 m!)
    add_cylinder_part(bm, (-0.155, 0, 0), (0.055 * outer_sign, 0, 0), 0.282, 0.282, segs=36, cap=True, mat_idx=1)
    # Hollow outer deep-dish rim barrel wall
    add_hollow_tube(bm, (0.050 * outer_sign, 0, 0), (0.165 * outer_sign, 0, 0), 0.285, 0.242, segs=36, mat_idx=1)
    # Heavy bolted beadlock ring on outer lip
    add_hollow_tube(bm, (0.155 * outer_sign, 0, 0), (0.178 * outer_sign, 0, 0), 0.292, 0.236, segs=36, mat_idx=1)
    # 24 perimeter beadlock bolts
    for k in range(24):
        a = 2.0 * math.pi * k / 24.0
        by, bz = 0.264 * math.cos(a), 0.264 * math.sin(a)
        add_cylinder_part(bm, (outer_sign * 0.172, by, bz),
                          (outer_sign * 0.190, by, bz), 0.009, 0.009, segs=6, cap=True, mat_idx=2)
    # Sculpted recessed center lug plate
    add_cylinder_part(bm, (outer_sign * 0.045, 0, 0), (outer_sign * 0.088, 0, 0), 0.232, 0.205, segs=32, cap=True, mat_idx=1)
    # 8 heavy recessed military lug nuts around hub
    for k in range(8):
        a = 2.0 * math.pi * k / 8.0
        ly, lz = 0.158 * math.cos(a), 0.158 * math.sin(a)
        add_cylinder_part(bm, (outer_sign * 0.075, ly, lz),
                          (outer_sign * 0.132, ly, lz), 0.020, 0.017, segs=6, cap=True, mat_idx=2)
    # Central CTIS hub housing & armored cap
    add_cylinder_part(bm, (outer_sign * 0.085, 0, 0), (outer_sign * 0.168, 0, 0), 0.108, 0.086, segs=24, cap=True, mat_idx=1)
    add_cylinder_part(bm, (outer_sign * 0.168, 0, 0), (outer_sign * 0.192, 0, 0), 0.068, 0.056, segs=18, cap=True, mat_idx=2)
    # 6 CTIS cap bolts
    for k in range(6):
        a = 2.0 * math.pi * k / 6.0
        add_cylinder_part(bm, (outer_sign * 0.165, 0.075 * math.cos(a), 0.075 * math.sin(a)),
                          (outer_sign * 0.180, 0.075 * math.cos(a), 0.075 * math.sin(a)), 0.007, 0.007, segs=6, mat_idx=2)

    return finalize_mesh(bm, name, [mats["tire"], mats["black_steel"], mats["gunmetal"]],
                         parent=parent, loc=loc, auto_uv=False, smooth_angle=44.0)


# ==============================================================================
# 5. CHASSIS, TAK-4i SUSPENSION, SCULPTED JLTV HOOD, BULKHEAD, EXHAUST & MASTS
# ==============================================================================
def build_chassis_and_suspension(mats):
    # --- A. Undercarriage Frame, TAK-4i Suspension, Push Bumper, Exhaust, Air Filter & Masts ---
    bm_u = bmesh.new()
    # Material slots: 0=black_steel, 1=composite_black, 2=exhaust_pipe, 3=exhaust_perf, 4=gunmetal

    # Main boxed frame rails + crossmembers
    for sx in (-0.44, 0.44):
        add_beveled_box(bm_u, (sx, 0.02, 0.78), (0.14, 5.24, 0.22), bevel=0.015, mat_idx=0)
    for cy in (-2.44, -1.88, -0.60, 0.65, 1.88, 2.52):
        add_beveled_box(bm_u, (0.0, cy, 0.78), (0.86, 0.14, 0.18), bevel=0.012, mat_idx=0)

    # Narrower armored front belly skid plate so angled TAK-4i lower A-arms are clearly visible (ref1!)
    skid_secs = [
        [(-0.34, 1.68, 0.46), (0.34, 1.68, 0.46), (0.34, 1.68, 0.52), (-0.34, 1.68, 0.52)],
        [(-0.33, 2.58, 0.50), (0.33, 2.58, 0.50), (0.33, 2.58, 0.56), (-0.33, 2.58, 0.56)],
        [(-0.30, 2.84, 0.78), (0.30, 2.84, 0.78), (0.30, 2.84, 0.84), (-0.30, 2.84, 0.84)],
    ]
    add_loft(bm_u, skid_secs, closed_loop=True, mat_idx=0)

    # Transfer case & driveshaft
    add_beveled_box(bm_u, (0.0, 0.15, 0.66), (0.44, 0.74, 0.30), bevel=0.03, mat_idx=0)
    add_cylinder_part(bm_u, (0.0, -1.88, 0.54), (0.0, 1.88, 0.54), 0.052, 0.052, segs=16, mat_idx=0)

    # Front & Rear Differentials + TAK-4i Independent Suspension A-arms & Coilovers
    for ay in (1.88, -1.88):
        add_beveled_box(bm_u, (0.0, ay, 0.54), (0.38, 0.34, 0.28), bevel=0.04, mat_idx=0)
        for s in (-1, 1):
            # Half-shaft axle + CV boots
            add_cylinder_part(bm_u, (s * 0.16, ay, 0.55), (s * 0.82, ay, 0.59), 0.038, 0.038, segs=14, mat_idx=0)
            add_cylinder_part(bm_u, (s * 0.24, ay, 0.555), (s * 0.36, ay, 0.562), 0.058, 0.048, segs=14, mat_idx=1)
            add_cylinder_part(bm_u, (s * 0.66, ay, 0.580), (s * 0.76, ay, 0.586), 0.048, 0.058, segs=14, mat_idx=1)
            # Heavy angled lower A-arms
            add_cylinder_part(bm_u, (s * 0.34, ay + 0.24, 0.48), (s * 0.80, ay + 0.05, 0.46), 0.034, 0.030, segs=12, mat_idx=0)
            add_cylinder_part(bm_u, (s * 0.34, ay - 0.24, 0.48), (s * 0.80, ay - 0.05, 0.46), 0.034, 0.030, segs=12, mat_idx=0)
            # Upper A-arms
            add_cylinder_part(bm_u, (s * 0.38, ay + 0.19, 0.78), (s * 0.80, ay + 0.03, 0.74), 0.028, 0.025, segs=12, mat_idx=0)
            add_cylinder_part(bm_u, (s * 0.38, ay - 0.19, 0.78), (s * 0.80, ay - 0.03, 0.74), 0.028, 0.025, segs=12, mat_idx=0)
            # Steering knuckle upright
            add_beveled_box(bm_u, (s * 0.82, ay, 0.60), (0.11, 0.19, 0.32), bevel=0.015, mat_idx=0)
            # TAK-4i Coilover shock strut + spring coils
            p_bot = Vector((s * 0.68, ay - 0.06, 0.50))
            p_top = Vector((s * 0.50, ay - 0.06, 1.06))
            add_cylinder_part(bm_u, p_bot, p_top, 0.040, 0.040, segs=16, mat_idx=4)
            for k in range(8):
                t0 = 0.16 + k * 0.088
                t1 = t0 + 0.042
                add_cylinder_part(bm_u, p_bot.lerp(p_top, t0), p_bot.lerp(p_top, t1), 0.068, 0.068, segs=16, mat_idx=0)

    # --- Front Bumper Curved Hollow Tubular Brush-Guard Horns, Winch & Shackles (ref1 & ref4!) ---
    add_beveled_box(bm_u, (0.0, 2.86, 0.88), (0.64, 0.24, 0.19), bevel=0.016, mat_idx=0)
    # Central winch/radar mounting frame above push bar
    add_beveled_box(bm_u, (0.0, 2.80, 1.05), (0.56, 0.16, 0.13), bevel=0.010, mat_idx=0)
    add_beveled_box(bm_u, (0.0, 2.89, 1.05), (0.28, 0.04, 0.06), bevel=0.006, mat_idx=4)  # fairlead roller
    # Hollow curved tubular brush-guard horns sweeping outward to X = +-1.18!
    bar_pts = [
        (-1.18, 2.80, 0.84),
        (-0.86, 2.93, 0.88),
        (-0.36, 2.97, 0.89),
        (0.00, 2.97, 0.89),
        (0.36, 2.97, 0.89),
        (0.86, 2.93, 0.88),
        (1.18, 2.80, 0.84),
    ]
    for i in range(len(bar_pts) - 1):
        add_hollow_tube(bm_u, bar_pts[i], bar_pts[i + 1], 0.046, 0.034, segs=18, mat_idx=0)
    # Twin heavy tow clevises + steel shackles & pins
    for sx in (-0.36, 0.36):
        add_beveled_box(bm_u, (sx, 2.92, 0.89), (0.09, 0.16, 0.14), bevel=0.012, mat_idx=0)
        add_cylinder_part(bm_u, (sx - 0.065, 2.95, 0.89), (sx + 0.065, 2.95, 0.89), 0.022, 0.022, segs=12, mat_idx=4)
        add_cylinder_part(bm_u, (sx - 0.032, 2.95, 0.83), (sx - 0.032, 2.95, 0.75), 0.014, 0.014, segs=10, mat_idx=4)
        add_cylinder_part(bm_u, (sx + 0.032, 2.95, 0.83), (sx + 0.032, 2.95, 0.75), 0.014, 0.014, segs=10, mat_idx=4)
        add_cylinder_part(bm_u, (sx - 0.032, 2.95, 0.75), (sx + 0.032, 2.95, 0.75), 0.014, 0.014, segs=10, mat_idx=4)
    # Left-side circular louvered vent / blackout housing on front bumper wing (ref1 & ref4!)
    add_cylinder_part(bm_u, (0.78, 2.86, 0.96), (0.78, 2.92, 0.96), 0.082, 0.078, segs=22, cap=True, mat_idx=0)
    add_cylinder_part(bm_u, (0.78, 2.91, 0.96), (0.78, 2.93, 0.96), 0.062, 0.062, segs=22, cap=True, mat_idx=1)

    # --- Deep, Tight, Ribbed Black Composite Rear Fender Arches (hugging rear tires per ref2!) ---
    for s in (-1, 1):
        f_segs = 22
        r_in, r_out = 0.635, 0.665
        x0, x1 = s * 0.79, s * 1.22
        if x0 > x1:
            x0, x1 = x1, x0
        f_rings = []
        for k in range(f_segs + 1):
            ang = math.radians(10 + 160 * k / f_segs)
            cy = -1.88 + math.cos(ang) * r_out
            cz = 0.59 + math.sin(ang) * r_out
            cy_i = -1.88 + math.cos(ang) * r_in
            cz_i = 0.59 + math.sin(ang) * r_in
            f_rings.append([(x0, cy_i, cz_i), (x1, cy_i, cz_i), (x1, cy, cz), (x0, cy, cz)])
        add_loft(bm_u, f_rings, closed_loop=True, mat_idx=1)
        # 5 crisp longitudinal stiffening ribs along the composite fender top
        for r_frac in (0.14, 0.32, 0.50, 0.68, 0.86):
            rx = x0 + (x1 - x0) * r_frac
            for k in range(f_segs):
                a0 = math.radians(14 + 152 * k / f_segs)
                a1 = math.radians(14 + 152 * (k + 1) / f_segs)
                p0 = (rx, -1.88 + math.cos(a0) * (r_out + 0.011), 0.59 + math.sin(a0) * (r_out + 0.011))
                p1 = (rx, -1.88 + math.cos(a1) * (r_out + 0.011), 0.59 + math.sin(a1) * (r_out + 0.011))
                add_cylinder_part(bm_u, p0, p1, 0.010, 0.010, segs=8, cap=True, mat_idx=1)
        # Compact angled rubber mudflap hanging under rear taillight box
        add_beveled_box(bm_u, (s * 1.00, -2.56, 0.54), (0.40, 0.022, 0.36), bevel=0.004, mat_idx=1)

    # Heavy Rear Tow Frame, Pintle Hook & Shackles (ref2!)
    add_beveled_box(bm_u, (0.0, -2.62, 0.84), (1.74, 0.18, 0.20), bevel=0.016, mat_idx=0)
    add_beveled_box(bm_u, (0.0, -2.74, 0.82), (0.16, 0.14, 0.14), bevel=0.015, mat_idx=4)  # pintle hitch
    for sx in (-0.44, 0.44):
        add_beveled_box(bm_u, (sx, -2.74, 0.84), (0.09, 0.14, 0.12), bevel=0.012, mat_idx=4)

    # --- 1. Sculpted Cyclonic Air Filter (Outboard on Left Cowl, ZERO Mast Clipping! ref1 & ref3) ---
    af_x, af_y = -1.08, 1.30
    # Lower stepped cyclonic drum
    add_cylinder_part(bm_u, (af_x, af_y, 1.46), (af_x, af_y, 1.80), 0.155, 0.155, segs=26, cap=True, mat_idx=1)
    # Twin steel mounting straps clamping drum to cowl
    for sz in (1.54, 1.70):
        add_cylinder_part(bm_u, (af_x, af_y, sz), (af_x, af_y, sz + 0.025), 0.161, 0.161, segs=26, mat_idx=4)
    # Upper stepped collar + flared mushroom cyclonic pre-cleaner cap
    add_cylinder_part(bm_u, (af_x, af_y, 1.80), (af_x, af_y, 1.86), 0.122, 0.122, segs=24, cap=True, mat_idx=1)
    add_cylinder_part(bm_u, (af_x, af_y, 1.86), (af_x, af_y, 1.92), 0.168, 0.162, segs=26, cap=True, mat_idx=1)
    add_cylinder_part(bm_u, (af_x, af_y, 1.92), (af_x, af_y, 1.95), 0.162, 0.080, segs=26, cap=True, mat_idx=1)
    # Intake duct elbow curving into hood
    add_cylinder_part(bm_u, (af_x + 0.06, af_y, 1.60), (-0.84, 1.34, 1.54), 0.070, 0.066, segs=18, cap=True, mat_idx=1)

    # --- 3. Forward-Leaning (~20 deg) Perforated Passenger-Side Exhaust Stack (Cleanly Outboard of Canister!) ---
    p_ex0 = Vector((0.64, 0.68, 0.68))
    p_ex1 = Vector((1.08, 0.70, 0.72))
    p_ex2 = Vector((1.11, 0.78, 0.90))
    p_ex3 = Vector((1.11, 1.04, 1.60))   # ~20 deg forward lean, outboard X=1.11 (17 cm clear of canister!)
    p_ex4 = Vector((1.11, 1.09, 1.80))
    p_ex5 = Vector((1.11, 0.97, 1.89))   # short curved top tip venting REARWARD (-Y), cleanly clear!
    add_cylinder_part(bm_u, p_ex0, p_ex1, 0.052, 0.052, segs=16, mat_idx=2)
    add_cylinder_part(bm_u, p_ex1, p_ex2, 0.054, 0.056, segs=16, mat_idx=2)
    add_cylinder_part(bm_u, p_ex2, p_ex3, 0.060, 0.060, segs=18, mat_idx=2)
    add_cylinder_part(bm_u, p_ex2, p_ex3, 0.102, 0.102, segs=24, cap=True, mat_idx=3)
    for frac in (0.04, 0.50, 0.94):
        pa = p_ex2.lerp(p_ex3, frac)
        pb = p_ex2.lerp(p_ex3, frac + 0.04)
        add_cylinder_part(bm_u, pa, pb, 0.108, 0.108, segs=24, mat_idx=4)
    add_cylinder_part(bm_u, p_ex3, p_ex4, 0.052, 0.052, segs=16, mat_idx=2)
    add_hollow_tube(bm_u, p_ex4, p_ex5, 0.054, 0.044, segs=16, mat_idx=2)

    # --- 2. Square-Profile Steel Masts + Horizontal Offset Arms + Flat White Disc GPS Pucks ---
    # Mounted OUTBOARD & FORWARD on cowl/bulkhead corners (X = +-1.08, Y = +1.04 & +0.86)
    # -> Over 30 cm clear of elevated (+35 deg) sled AND 14 cm outboard of stowed (0 deg) canisters!
    bm_gps = bmesh.new()
    masts = [
        # (x, y, z_base, z_top, has_gps_puck, arm_dir_x)
        (-1.08, 1.04, 1.50, 2.58, True, -1.0),   # Front-left GPS mast
        (-1.08, 0.86, 1.72, 2.94, False, -1.0),  # Rear-left tall datalink whip mast
        (1.08, 1.04, 1.50, 2.58, True, 1.0),     # Front-right GPS mast
        (1.08, 0.86, 1.50, 2.94, False, 1.0),    # Rear-right tall datalink whip mast
    ]
    for mx, my, zb, zt, has_puck, arm_s in masts:
        # Outboard steel mounting bracket connecting cowl to mast base
        add_beveled_box(bm_u, (mx - arm_s * 0.06, my, zb + 0.04), (0.14, 0.08, 0.07), bevel=0.006, mat_idx=0)
        add_beveled_box(bm_u, (mx, my, zb + 0.06), (0.082, 0.082, 0.11), bevel=0.008, mat_idx=0)
        mast_h = (zt - 0.10) - (zb + 0.06)
        add_beveled_box(bm_u, (mx, my, zb + 0.06 + mast_h * 0.5), (0.040, 0.040, mast_h), bevel=0.005, mat_idx=0)
        if has_puck:
            arm_x = mx + arm_s * 0.085
            add_beveled_box(bm_u, (mx + arm_s * 0.045, my, zt - 0.10), (0.11, 0.036, 0.026), bevel=0.004, mat_idx=0)
            add_cylinder_part(bm_u, (arm_x, my, zt - 0.09), (arm_x, my, zt - 0.045), 0.016, 0.016, segs=12, mat_idx=4)
            add_cylinder_part(bm_gps, (arm_x, my, zt - 0.045), (arm_x, my, zt - 0.012), 0.086, 0.086, segs=24, cap=True, mat_idx=0)
            add_cylinder_part(bm_gps, (arm_x, my, zt - 0.012), (arm_x, my, zt - 0.002), 0.086, 0.072, segs=24, cap=True, mat_idx=0)
        else:
            add_beveled_box(bm_u, (mx, my, zt - 0.35), (0.062, 0.062, 0.058), bevel=0.006, mat_idx=4)
            add_cylinder_part(bm_u, (mx, my, zt - 0.12), (mx, my, zt + 0.14), 0.022, 0.017, segs=14, mat_idx=1)
            add_cylinder_part(bm_u, (mx, my, zt + 0.14), (mx, my, zt + 0.38), 0.008, 0.004, segs=10, mat_idx=1)

    # Central rear-hood cowl GPS puck inside protective steel collar (tan/olive flat disc, ref1 & ref2!)
    add_hollow_tube(bm_u, (0.0, 1.00, 1.65), (0.0, 1.00, 1.72), 0.082, 0.068, segs=16, mat_idx=0)
    add_cylinder_part(bm_gps, (0.0, 1.00, 1.67), (0.0, 1.00, 1.735), 0.062, 0.056, segs=20, cap=True, mat_idx=1)

    # Rear deck hydraulic manifolds, control levers & braided hoses (ref2!)
    add_beveled_box(bm_u, (0.0, -0.10, 1.22), (0.28, 0.34, 0.09), bevel=0.008, mat_idx=4)
    add_beveled_box(bm_u, (-0.28, -0.35, 1.21), (0.16, 0.24, 0.07), bevel=0.006, mat_idx=0)
    # Manual hydraulic control lever on deck
    add_cylinder_part(bm_u, (0.14, -0.12, 1.24), (0.26, -0.22, 1.28), 0.012, 0.012, segs=10, mat_idx=4)
    add_cylinder_part(bm_u, (0.26, -0.22, 1.28), (0.31, -0.26, 1.29), 0.018, 0.018, segs=10, mat_idx=1)
    # Braided black hydraulic hoses running from manifold to lift cylinder base cradle
    for s in (-1, 1):
        hose_pts = [
            (s * 0.12, -0.18, 1.23),
            (s * 0.26, -0.32, 1.22),
            (s * 0.36, -0.46, 1.20),
            (s * 0.38, -0.56, 1.19),
        ]
        for i in range(len(hose_pts) - 1):
            add_cylinder_part(bm_u, hose_pts[i], hose_pts[i + 1], 0.014, 0.014, segs=10, mat_idx=1)
    # Tie-down cleats along deck rails
    for sx in (-0.82, 0.82):
        for cy in (-1.20, -0.45, 0.30):
            add_beveled_box(bm_u, (sx, cy, 1.23), (0.05, 0.10, 0.04), bevel=0.005, mat_idx=4)

    # Twin hood lifting shackles/rings (ref2!)
    for sx in (-0.28, 0.28):
        add_beveled_box(bm_u, (sx, 1.24, 1.67), (0.04, 0.07, 0.035), bevel=0.005, mat_idx=4)

    # Sleek armored corner turn-signal housings solidly seated on the front hood-cheek corners (ZERO air gap!)
    for s in (-1, 1):
        add_beveled_box(bm_u, (s * 0.84, 2.65, 1.465), (0.16, 0.09, 0.052), bevel=0.010, mat_idx=0)
        # Solid mounting pedestal anchoring cleanly into the sloped hood-cheek armor below
        add_beveled_box(bm_u, (s * 0.84, 2.64, 1.420), (0.11, 0.07, 0.065), bevel=0.006, mat_idx=0)

    finalize_mesh(
        bm_u, "NMESIS_Undercarriage",
        [mats["black_steel"], mats["composite_black"], mats["exhaust_pipe"], mats["exhaust_perf"], mats["gunmetal"]],
        uv_scale=0.65, smooth_angle=40.0
    )
    finalize_mesh(bm_gps, "NMESIS_GPS_Domes", [mats["gps_white"], mats["gps_tan"]], uv_scale=1.0, smooth_angle=50.0)

    # --- B. Main USMC Olive Drab Armored Body (Sculpted JLTV Hood, Smooth Fenders, Bulkhead, Deck) ---
    bm_b = bmesh.new()
    # Sculpted Oshkosh JLTV Armored Hood (tapered, slanted nose, beveled shoulders)
    hood_secs = [
        [(-0.98, 0.88, 1.18), (-0.98, 0.88, 1.48), (-0.80, 0.88, 1.62), (-0.36, 0.88, 1.68),
         (0.36, 0.88, 1.68), (0.80, 0.88, 1.62), (0.98, 0.88, 1.48), (0.98, 0.88, 1.18)],
        [(-0.96, 1.65, 1.18), (-0.96, 1.65, 1.46), (-0.76, 1.65, 1.60), (-0.34, 1.65, 1.65),
         (0.34, 1.65, 1.65), (0.76, 1.65, 1.60), (0.96, 1.65, 1.46), (0.96, 1.65, 1.18)],
        [(-0.92, 2.48, 1.15), (-0.92, 2.48, 1.43), (-0.72, 2.48, 1.55), (-0.32, 2.48, 1.59),
         (0.32, 2.48, 1.59), (0.72, 2.48, 1.55), (0.92, 2.48, 1.43), (0.92, 2.48, 1.15)],
        # Slanted nose face (top leans slightly back vs bottom bumper line!)
        [(-0.88, 2.75, 1.04), (-0.88, 2.71, 1.41), (-0.66, 2.69, 1.52), (-0.30, 2.68, 1.55),
         (0.30, 2.68, 1.55), (0.66, 2.69, 1.52), (0.88, 2.71, 1.41), (0.88, 2.75, 1.04)],
    ]
    add_loft(bm_b, hood_secs, closed_loop=True, mat_idx=0)
    # Sculpted center hood power-bulge
    add_beveled_box(bm_b, (0.0, 1.80, 1.64), (0.54, 1.34, 0.048), bevel=0.020, mat_idx=0)

    # Front armored bumper wings & headlight cheek panels
    for s in (-1, 1):
        add_beveled_box(bm_b, (s * 0.78, 2.76, 0.98), (0.74, 0.28, 0.21), bevel=0.020, mat_idx=0)
        add_beveled_box(bm_b, (s * 1.05, 2.66, 0.97), (0.28, 0.22, 0.18), bevel=0.016, mat_idx=0)
        add_beveled_box(bm_b, (s * 0.88, 2.58, 1.24), (0.24, 0.34, 0.30), bevel=0.018, mat_idx=0)

    # Higher-Segment (20-seg) Butter-Smooth Armored Front Wheel Arch Flares (exposing vertical hood cheek for USMC stencil!)
    for s in (-1, 1):
        x_in = s * 0.88
        x_out = s * 1.20
        if x_in > x_out:
            x_in, x_out = x_out, x_in
        a_rings = []
        arch_segs = 20
        for k in range(arch_segs + 1):
            t = k / arch_segs
            ang = math.radians(14 + 152 * t)
            py = 1.88 + math.cos(ang) * 0.72
            pz = 0.73 + math.sin(ang) * 0.68
            a_rings.append([
                (x_in, py, pz - 0.07),
                (x_out, py, pz - 0.09),
                (x_out - s * 0.035, py, pz + 0.02),
                (x_in, py, pz + 0.04),
            ])
        add_loft(bm_b, a_rings, closed_loop=True, mat_idx=0)
        add_beveled_box(bm_b, (s * 0.95, 1.00, 1.32), (0.14, 0.44, 0.42), bevel=0.015, mat_idx=0)

    # Cab-Delete Sloped Armored Bulkhead with Twin Detailed Angled Inspection Hatches (ref2!)
    bulk_secs = [
        [(-0.98, 0.60, 1.16), (0.98, 0.60, 1.16), (0.98, 0.60, 1.28), (-0.98, 0.60, 1.28)],
        [(-0.98, 0.86, 1.16), (0.98, 0.86, 1.16), (0.98, 0.86, 1.62), (-0.98, 0.86, 1.62)],
    ]
    add_loft(bm_b, bulk_secs, closed_loop=True, mat_idx=0)
    for sx in (-0.42, 0.42):
        # Twin angled armored inspection hatch covers
        h_secs = [
            [(sx - 0.34, 0.62, 1.22), (sx + 0.34, 0.62, 1.22), (sx + 0.34, 0.65, 1.24), (sx - 0.34, 0.65, 1.24)],
            [(sx - 0.34, 0.82, 1.54), (sx + 0.34, 0.82, 1.54), (sx + 0.34, 0.85, 1.56), (sx - 0.34, 0.85, 1.56)],
        ]
        add_loft(bm_b, h_secs, closed_loop=True, mat_idx=0)
        # Hatch latch handle
        add_beveled_box(bm_b, (sx, 0.68, 1.32), (0.12, 0.04, 0.03), bevel=0.005, mat_idx=0)

    # Left-side tall vertical electronics/battery cabinet behind cowl (ref1 & ref3)
    add_beveled_box(bm_b, (-0.86, 0.72, 1.44), (0.28, 0.38, 0.80), bevel=0.016, mat_idx=0)

    # Rear Chassis Deck (Z = 1.08..1.18, low & clean so stowed sled nests flush!)
    add_beveled_box(bm_b, (0.0, -0.88, 1.11), (1.88, 3.12, 0.14), bevel=0.014, mat_idx=0)
    for sx in (-0.82, -0.34, 0.34, 0.82):
        add_beveled_box(bm_b, (sx, -0.78, 1.19), (0.065, 2.56, 0.04), bevel=0.007, mat_idx=0)

    # Perimeter-Bolted Side Equipment / Battery Skirts (ref2!)
    for s in (-1, 1):
        add_beveled_box(bm_b, (s * 0.96, -0.22, 0.93), (0.16, 1.72, 0.44), bevel=0.014, mat_idx=0)
        # Bottom flange bolt row along side skirt
        for by in np.linspace(-1.00, 0.56, 12):
            add_cylinder_part(bm_b, (s * 1.035, float(by), 0.75), (s * 1.052, float(by), 0.75), 0.010, 0.010, segs=6, mat_idx=0)
        # Vertical olive-green rear taillight/fender corner boxes meeting rear fenders cleanly (ref2!)
        add_beveled_box(bm_b, (s * 0.99, -2.46, 0.98), (0.36, 0.30, 0.38), bevel=0.015, mat_idx=0)

    # Rear Trunnion Hinge Brackets supporting LOWERED NLU_Elev at (0, -2.18, 1.32)!
    for sx in (-0.72, -0.48, 0.48, 0.72):
        add_beveled_box(bm_b, (sx, -2.18, 1.24), (0.07, 0.30, 0.28), bevel=0.010, mat_idx=0)
    add_cylinder_part(bm_b, (-0.80, -2.18, 1.32), (0.80, -2.18, 1.32), 0.044, 0.044, segs=20, mat_idx=0)

    finalize_mesh(bm_b, "NMESIS_Chassis", mats["chassis"], uv_scale=0.35, smooth_angle=35.0)

    # --- C. Slanted Diamond-Mesh Grille, Sculpted EO/IR Pod, Crisp 3-Projector Headlights, Stencils & Placards ---
    bm_d = bmesh.new()
    # Material slots:
    # 0=grille, 1=black_steel, 2=sensor_glass, 3=headlight, 4=amber_light,
    # 5=tail_red, 6=placard, 7=hood_stencil, 8=gunmetal

    # Signature JLTV Tapered/Slanted Armored Grille Opening (wider bottom, narrower top, slanted back)
    gr_secs = [
        [(-0.52, 2.71, 1.04), (0.52, 2.71, 1.04), (0.47, 2.67, 1.52), (-0.47, 2.67, 1.52)],
        [(-0.52, 2.75, 1.04), (0.52, 2.75, 1.04), (0.47, 2.71, 1.52), (-0.47, 2.71, 1.52)],
    ]
    add_loft(bm_d, gr_secs, closed_loop=True, cap_start=True, cap_end=True, mat_idx=0)
    # Dark radiator depth backing behind mesh
    add_beveled_box(bm_d, (0.0, 2.64, 1.28), (0.98, 0.05, 0.46), bevel=0.005, mat_idx=1)
    # Slanted beveled grille surround frame
    add_beveled_box(bm_d, (0.0, 2.71, 1.52), (1.02, 0.06, 0.042), bevel=0.008, mat_idx=1)
    add_beveled_box(bm_d, (0.0, 2.75, 1.04), (1.08, 0.06, 0.042), bevel=0.008, mat_idx=1)
    add_cylinder_part(bm_d, (-0.52, 2.75, 1.04), (-0.47, 2.71, 1.52), 0.026, 0.026, segs=8, mat_idx=1)
    add_cylinder_part(bm_d, (0.52, 2.75, 1.04), (0.47, 2.71, 1.52), 0.026, 0.026, segs=8, mat_idx=1)

    # Recessed dark slatted hood louver pockets on left & right top sides (ref2!)
    for s in (-1, 1):
        add_beveled_box(bm_d, (s * 0.56, 1.68, 1.622), (0.28, 0.72, 0.018), bevel=0.004, mat_idx=1)
        for ly in np.linspace(1.38, 1.98, 6):
            add_beveled_box(bm_d, (s * 0.56, float(ly), 1.630), (0.25, 0.032, 0.012), bevel=0.003, mat_idx=8)

    # Sculpted Autonomous EO/IR Dual-Camera Sensor Pod in Upper Grille (ref1 & ref4!)
    add_beveled_box(bm_d, (0.0, 2.76, 1.41), (0.34, 0.15, 0.155), bevel=0.026, mat_idx=1)
    # Protective overhanging visor + top/bottom steel mounting brackets
    add_beveled_box(bm_d, (0.0, 2.81, 1.485), (0.36, 0.09, 0.022), bevel=0.005, mat_idx=1)
    for sx in (-0.12, 0.12):
        add_beveled_box(bm_d, (sx, 2.74, 1.50), (0.035, 0.06, 0.04), bevel=0.004, mat_idx=8)
        add_beveled_box(bm_d, (sx, 2.75, 1.32), (0.035, 0.06, 0.04), bevel=0.004, mat_idx=8)
    # Asymmetric optical apertures with metallic lens bezels (larger thermal left + smaller EO right + center LRF)
    add_cylinder_part(bm_d, (-0.082, 2.81, 1.41), (-0.082, 2.848, 1.41), 0.052, 0.048, segs=22, mat_idx=8)
    add_cylinder_part(bm_d, (-0.082, 2.842, 1.41), (-0.082, 2.854, 1.41), 0.040, 0.038, segs=22, mat_idx=2)
    add_cylinder_part(bm_d, (0.088, 2.81, 1.41), (0.088, 2.846, 1.41), 0.040, 0.036, segs=20, mat_idx=8)
    add_cylinder_part(bm_d, (0.088, 2.840, 1.41), (0.088, 2.852, 1.41), 0.030, 0.028, segs=20, mat_idx=2)
    add_beveled_box(bm_d, (0.01, 2.842, 1.41), (0.042, 0.022, 0.044), bevel=0.005, mat_idx=2)

    # Crisp Dark Recessed Angled Headlight Buckets with 3 Small Projector Lenses + Outer Amber Turn Signal (ref1 & ref4!)
    for s in (-1, 1):
        hx = s * 0.71
        # Deep dark recessed bucket housing
        add_beveled_box(bm_d, (hx, 2.69, 1.34), (0.28, 0.09, 0.19), bevel=0.015, mat_idx=1)
        # 3 crisp small circular LED projector bezels & glowing lenses (NOT oversized blobs!)
        proj_offsets = [(-s * 0.055, -0.022, 0.026), (s * 0.008, -0.035, 0.022), (-s * 0.012, 0.028, 0.018)]
        for dx, dz, rad in proj_offsets:
            add_cylinder_part(bm_d, (hx + dx, 2.725, 1.34 + dz), (hx + dx, 2.752, 1.34 + dz), rad + 0.008, rad + 0.006, segs=16, mat_idx=8)
            add_cylinder_part(bm_d, (hx + dx, 2.748, 1.34 + dz), (hx + dx, 2.758, 1.34 + dz), rad, rad * 0.92, segs=16, mat_idx=3)
        # Crisp small outer amber turn-signal lens (upper-outer corner)
        ax, az = hx + s * 0.078, 1.385
        add_cylinder_part(bm_d, (ax, 2.725, az), (ax, 2.752, az), 0.030, 0.028, segs=16, mat_idx=8)
        add_cylinder_part(bm_d, (ax, 2.748, az), (ax, 2.758, az), 0.023, 0.021, segs=16, mat_idx=4)

        # Amber side reflectors on front bumper corner & forward hood cheek (flush on tapered cheek, ahead of USMC 627561!)
        add_beveled_box(bm_d, (s * 1.19, 2.66, 0.97), (0.020, 0.038, 0.095), bevel=0.003, mat_idx=4)
        add_beveled_box(bm_d, (s * 0.935, 2.34, 1.395), (0.020, 0.088, 0.030), bevel=0.003, mat_idx=4)

        # Recessed rectangular rear taillight lamps inside vertical olive-green rear boxes (ref2!)
        add_beveled_box(bm_d, (s * 0.99, -2.615, 0.96), (0.24, 0.025, 0.095), bevel=0.005, mat_idx=1)
        add_beveled_box(bm_d, (s * 0.96, -2.625, 0.96), (0.14, 0.018, 0.065), bevel=0.004, mat_idx=5)
        add_beveled_box(bm_d, (s * 1.07, -2.625, 0.96), (0.055, 0.018, 0.065), bevel=0.004, mat_idx=4)

    # Explicit UVs on grille, scaled-down recessed data placards, and USMC hood-side stencils
    bmesh.ops.recalc_face_normals(bm_d, faces=bm_d.faces)
    uv_d = bm_d.loops.layers.uv.verify()
    for f in bm_d.faces:
        for lp in f.loops:
            co = lp.vert.co
            lp[uv_d].uv = (co.x * 1.8, co.z * 1.8)

    def add_mapped_quad(x, y0, y1, z0, z1, normal_sign, mat_idx):
        if normal_sign > 0:
            verts = [bm_d.verts.new((x, y0, z0)), bm_d.verts.new((x, y1, z0)),
                     bm_d.verts.new((x, y1, z1)), bm_d.verts.new((x, y0, z1))]
        else:
            verts = [bm_d.verts.new((x, y1, z0)), bm_d.verts.new((x, y0, z0)),
                     bm_d.verts.new((x, y0, z1)), bm_d.verts.new((x, y1, z1))]
        f = bm_d.faces.new(verts)
        f.material_index = mat_idx
        f.loops[0][uv_d].uv = (0.0, 0.0)
        f.loops[1][uv_d].uv = (1.0, 0.0)
        f.loops[2][uv_d].uv = (1.0, 1.0)
        f.loops[3][uv_d].uv = (0.0, 1.0)

    # Scaled-down, realistic, recessed framed data placards on side skirts & left cabinet (ref1 & ref2!)
    for s in (-1, 1):
        add_beveled_box(bm_d, (s * 1.042, 0.14, 0.94), (0.012, 0.30, 0.17), bevel=0.003, mat_idx=1)
        add_mapped_quad(s * 1.050, 0.00, 0.28, 0.865, 1.015, s, 6)
    add_beveled_box(bm_d, (-1.004, 0.72, 1.52), (0.012, 0.20, 0.22), bevel=0.003, mat_idx=1)
    add_mapped_quad(-1.012, 0.63, 0.81, 1.42, 1.62, -1, 6)

    # Crisp pale tan/yellow "USMC 627561" stencils seated mathematically flush (+0.003 m) INSIDE the
    # upper-side hood shoulder bevel face (well below the top crease, zero overhang, single-sided outward!)
    def add_tapered_hood_stencil(sign_x):
        y0, y1 = 1.68, 2.22
        def bevel_pt(y, tb):
            ty = (y - 1.65) / (2.48 - 1.65)
            xb = 0.96 - 0.04 * ty
            zb = 1.46 - 0.03 * ty
            xt = 0.76 - 0.04 * ty
            zt = 1.60 - 0.05 * ty
            x = xb + (xt - xb) * tb + 0.008 * 0.57
            z = zb + (zt - zb) * tb + 0.008 * 0.82
            return (sign_x * x, y, z)

        tb0, tb1 = 0.06, 0.58
        p00 = bevel_pt(y0, tb0)
        p10 = bevel_pt(y1, tb0)
        p11 = bevel_pt(y1, tb1)
        p01 = bevel_pt(y0, tb1)
        if sign_x > 0:
            verts = [bm_d.verts.new(p00), bm_d.verts.new(p10), bm_d.verts.new(p11), bm_d.verts.new(p01)]
        else:
            verts = [bm_d.verts.new(p10), bm_d.verts.new(p00), bm_d.verts.new(p01), bm_d.verts.new(p11)]
        f = bm_d.faces.new(verts)
        f.material_index = 7
        f.loops[0][uv_d].uv = (0.0, 0.0)
        f.loops[1][uv_d].uv = (1.0, 0.0)
        f.loops[2][uv_d].uv = (1.0, 1.0)
        f.loops[3][uv_d].uv = (0.0, 1.0)

    add_tapered_hood_stencil(+1)
    add_tapered_hood_stencil(-1)

    finalize_mesh(
        bm_d, "NMESIS_FrontRearDetails",
        [mats["grille"], mats["black_steel"], mats["sensor_glass"],
         mats["headlight"], mats["amber_light"], mats["tail_red"],
         mats["placard"], mats["hood_stencil"], mats["gunmetal"]],
        auto_uv=False, smooth_angle=40.0
    )


# ==============================================================================
# 6. ARTICULATED TWIN-CANISTER NSM LAUNCH UNIT (LOWERED NLU_Elev AT Z=1.32)
# ==============================================================================
def build_nsm_missile(name, mats, parent, loc):
    """
    Properly scaled, sleek chined Kongsberg NSM stealth airframe sitting inside each hollow canister.
    Smooth naval low-observable gray composite + flush dark sapphire/obsidian IIR seeker window on nose bevel.
    """
    bm = bmesh.new()
    # Material slots: 0=nsm_body, 1=nsm_seeker, 2=nsm_booster

    def chine_ring(y, w, h_top, h_bot, chine_z=0.0):
        return [
            (-w * 0.66, y, h_top),
            (w * 0.66, y, h_top),
            (w, y, chine_z),
            (w * 0.76, y, -h_bot),
            (-w * 0.76, y, -h_bot),
            (-w, y, chine_z),
        ]

    # Dead-center sleek pointed chined stealth NSM nosecone & forward fuselage (ref3!)
    body_secs = [
        chine_ring(-2.45, 0.190, 0.175, 0.165),
        chine_ring(-0.65, 0.210, 0.192, 0.178),
        chine_ring(-0.30, 0.195, 0.178, 0.165),
        chine_ring(-0.04, 0.155, 0.142, 0.130),
        chine_ring(0.18, 0.105, 0.095, 0.088),
        chine_ring(0.34, 0.052, 0.046, 0.042),
        chine_ring(0.45, 0.008, 0.007, 0.007),
    ]
    add_loft(bm, body_secs, closed_loop=True, cap_start=True, cap_end=True, mat_idx=0)

    # Dark sapphire/obsidian angled IIR seeker band wrapping the sleek pointed nosecone facets (ref3!)
    seeker_secs = [
        chine_ring(0.19, 0.106, 0.096, 0.089),
        chine_ring(0.35, 0.054, 0.048, 0.044),
        chine_ring(0.42, 0.022, 0.020, 0.018),
    ]
    add_loft(bm, seeker_secs, closed_loop=True, cap_start=False, cap_end=False, mat_idx=1)

    # Folded swept stealth mid-wings tucked cleanly inside tube
    for s in (-1, 1):
        add_beveled_box(bm, (s * 0.22, -0.95, 0.11), (0.035, 0.90, 0.12), bevel=0.008, mat_idx=0)
    # Folded cruciform tail fins
    for s in (-1, 1):
        add_beveled_box(bm, (s * 0.22, -2.18, 0.0), (0.03, 0.38, 0.16), bevel=0.006, mat_idx=0)
        add_beveled_box(bm, (0.0, -2.18, s * 0.20), (0.16, 0.38, 0.03), bevel=0.006, mat_idx=0)

    # Rear solid-rocket booster stage & nozzle
    add_cylinder_part(bm, (0, -2.45, 0), (0, -2.92, 0), 0.165, 0.175, segs=22, cap=True, mat_idx=2)
    add_cylinder_part(bm, (0, -2.92, 0), (0, -3.05, 0), 0.125, 0.155, segs=22, cap=True, mat_idx=2)

    return finalize_mesh(
        bm, name, [mats["nsm_body"], mats["nsm_seeker"], mats["nsm_booster"]],
        parent=parent, loc=loc, uv_scale=0.8, smooth_angle=38.0
    )


def build_nlu(mats):
    """
    Articulated twin-canister NSM Launch Unit (NLU_Elev) pivoted at lowered rear trunnion
    (0.0, -2.18, 1.32) so stowed canisters nest low & flush onto the chassis bed (ref4)!
    """
    nlu = make_empty("NLU_Elev", loc=(0.0, -2.18, 1.32), size=0.35)

    # --- A. Structural Beam/Truss Weapon Sled Frame + Detailed FWD & AFT FCS Boxes ---
    bm_sled = bmesh.new()
    # Material slots: 0=chassis (CARC olive green), 1=black_steel (hardware/connectors), 2=gunmetal

    # 8. Deep structural I-beam / truss cradle underneath canisters (shifted 12 cm aft so front cleanly clears masts!)
    for sx in (-0.86, -0.34, 0.34, 0.86):
        add_beveled_box(bm_sled, (sx, 1.28, 0.105), (0.11, 4.18, 0.025), bevel=0.005, mat_idx=0)
        add_beveled_box(bm_sled, (sx, 1.28, 0.025), (0.04, 4.14, 0.145), bevel=0.004, mat_idx=0)
        add_beveled_box(bm_sled, (sx, 1.28, -0.055), (0.11, 4.18, 0.025), bevel=0.005, mat_idx=0)
    for cy in (-0.72, 0.0, 0.64, 1.32, 2.00, 2.68, 3.32):
        add_beveled_box(bm_sled, (0.0, cy, 0.025), (1.82, 0.10, 0.15), bevel=0.008, mat_idx=0)
    for cy0, cy1 in [(0.0, 0.64), (0.64, 1.32), (1.32, 2.00), (2.00, 2.68), (2.68, 3.32)]:
        for sx0, sx1 in [(-0.84, -0.36), (-0.32, 0.32), (0.36, 0.84)]:
            add_cylinder_part(bm_sled, (sx0, cy0, -0.04), (sx1, cy1, -0.04), 0.018, 0.018, segs=8, mat_idx=0)
    for sx in (-0.60, 0.60):
        add_beveled_box(bm_sled, (sx, 0.0, -0.02), (0.16, 0.24, 0.24), bevel=0.018, mat_idx=0)
    add_beveled_box(bm_sled, (0.0, 1.32, -0.08), (0.94, 0.14, 0.08), bevel=0.010, mat_idx=0)
    for sx in (-0.38, 0.38):
        for dx in (-0.05, 0.05):
            add_beveled_box(bm_sled, (sx + dx, 1.32, -0.14), (0.03, 0.16, 0.14), bevel=0.006, mat_idx=0)
        add_cylinder_part(bm_sled, (sx - 0.08, 1.32, -0.17), (sx + 0.08, 1.32, -0.17), 0.022, 0.022, segs=12, mat_idx=2)

    for sx in (-0.955, 0.955):
        for ry in (-0.54, 0.33, 1.26, 2.20, 3.10):
            add_beveled_box(bm_sled, (sx, ry, 0.15), (0.032, 0.12, 0.08), bevel=0.005, mat_idx=0)
            add_cylinder_part(bm_sled, (sx, ry, 0.16), (sx + (0.022 if sx > 0 else -0.022), ry, 0.16), 0.009, 0.009, segs=6, mat_idx=2)

    # Central Olive-Green FWD FCS Box (shifted 12 cm aft to match canisters)
    add_beveled_box(bm_sled, (0.0, 2.26, 0.50), (0.46, 2.18, 0.76), bevel=0.014, mat_idx=0)
    add_beveled_box(bm_sled, (0.0, 3.35, 0.50), (0.39, 0.022, 0.67), bevel=0.004, mat_idx=1)
    add_beveled_box(bm_sled, (0.0, 3.365, 0.50), (0.35, 0.024, 0.63), bevel=0.006, mat_idx=0)
    for hz in (0.32, 0.68):
        add_cylinder_part(bm_sled, (-0.175, 3.38, hz - 0.045), (-0.175, 3.38, hz + 0.045), 0.012, 0.012, segs=10, mat_idx=2)
    add_beveled_box(bm_sled, (0.145, 3.385, 0.50), (0.024, 0.028, 0.14), bevel=0.004, mat_idx=2)

    # Central Olive-Green AFT FCS Box (prominent circular electrical connectors & looped black cable harnesses! ref2)
    add_beveled_box(bm_sled, (0.0, -0.30, 0.42), (0.46, 1.06, 0.60), bevel=0.014, mat_idx=0)
    add_beveled_box(bm_sled, (0.0, -0.83, 0.42), (0.40, 0.035, 0.52), bevel=0.006, mat_idx=0)
    # 5 prominent circular Mil-Spec cannon-plug electrical connectors on rear face
    for cx_c, cz_c, rad_c in [(-0.12, 0.54, 0.032), (0.0, 0.54, 0.032), (0.12, 0.54, 0.032), (-0.10, 0.34, 0.028), (0.10, 0.34, 0.028)]:
        add_cylinder_part(bm_sled, (cx_c, -0.84, cz_c), (cx_c, -0.90, cz_c), rad_c, rad_c * 0.85, segs=16, mat_idx=2)
        add_cylinder_part(bm_sled, (cx_c, -0.895, cz_c), (cx_c, -0.915, cz_c), rad_c * 0.65, rad_c * 0.65, segs=14, mat_idx=1)
    # Heavy black looped electrical cable harnesses dangling & routing cleanly on rear face
    cable1 = [(-0.12, -0.90, 0.54), (-0.14, -0.95, 0.42), (-0.06, -0.96, 0.26), (0.08, -0.95, 0.25), (0.10, -0.90, 0.34)]
    cable2 = [(0.12, -0.90, 0.54), (0.15, -0.94, 0.44), (0.02, -0.96, 0.30), (-0.10, -0.90, 0.34)]
    for path in (cable1, cable2):
        for i in range(len(path) - 1):
            add_cylinder_part(bm_sled, path[i], path[i + 1], 0.018, 0.018, segs=10, mat_idx=1)

    finalize_mesh(
        bm_sled, "NLU_Sled_FCS", [mats["chassis"], mats["black_steel"], mats["gunmetal"]],
        parent=nlu, uv_scale=0.35, smooth_angle=35.0
    )

    # --- B. Twin Hollow Light Naval Gray NSM Canisters (wider flat roof, narrower 0.065m chamfers, NO roof bricks!) ---
    bm_can = bmesh.new()
    # Material slots: 0=canister, 1=interior, 2=gunmetal

    def canister_ring(cx, y, hw, z_bot, z_top, cham):
        return [
            (cx - hw, y, z_bot),
            (cx + hw, y, z_bot),
            (cx + hw, y, z_top - cham),
            (cx + hw - cham, y, z_top),
            (cx - hw + cham, y, z_top),
            (cx - hw, y, z_top - cham),
        ]

    y_rear = -0.86
    y_front = 3.41   # exact 4.27 m length, shifted 12 cm aft for generous mast & exhaust clearance!
    z_bot = 0.12     # sits flush on lowered sled!
    z_top = 0.90     # exact 0.78 m height
    hw = 0.34        # exact 0.68 m width
    cham = 0.065     # crisp narrow 45-deg upper chamfer matching ref1 & ref2!
    wall = 0.032

    for cx in (-0.60, 0.60):
        # Outer shell (front open)
        out_r0 = canister_ring(cx, y_rear, hw, z_bot, z_top, cham)
        out_r1 = canister_ring(cx, y_front, hw, z_bot, z_top, cham)
        add_loft(bm_can, [out_r0, out_r1], closed_loop=True, cap_start=True, cap_end=False, mat_idx=0)

        # Hollow dark interior walls
        in_r0 = canister_ring(cx, y_rear + 0.18, hw - wall, z_bot + wall, z_top - wall, cham * 0.8)
        in_r1 = canister_ring(cx, y_front, hw - wall, z_bot + wall, z_top - wall, cham * 0.8)
        add_loft(bm_can, [list(reversed(in_r0)), list(reversed(in_r1))],
                 closed_loop=True, cap_start=True, cap_end=False, mat_idx=1)

        # Metallic beveled front mouth lip flange connecting outer shell to inner tube
        v_out = [bm_can.verts.new(Vector(p)) for p in out_r1]
        v_in = [bm_can.verts.new(Vector(p)) for p in in_r1]
        for j in range(6):
            jn = (j + 1) % 6
            f = bm_can.faces.new((v_out[j], v_out[jn], v_in[jn], v_in[j]))
            f.material_index = 2

        # Internal metallic launch rail tracks inside the hollow mouth (visible when door opens!)
        for s in (-1, 1):
            add_beveled_box(bm_can, (cx + s * (hw - wall - 0.022), 1.58, z_bot + 0.39), (0.038, 3.62, 0.048), bevel=0.005, mat_idx=2)
        add_beveled_box(bm_can, (cx, 1.58, z_bot + wall + 0.018), (0.14, 3.62, 0.024), bevel=0.004, mat_idx=2)

        # Embossed rear blow-out endcap ring & radial stiffener ribs (ref2!)
        add_cylinder_part(bm_can, (cx, y_rear + 0.01, z_bot + 0.39), (cx, y_rear - 0.042, z_bot + 0.39), 0.27, 0.25, segs=26, cap=True, mat_idx=0)
        add_cylinder_part(bm_can, (cx, y_rear - 0.038, z_bot + 0.39), (cx, y_rear - 0.052, z_bot + 0.39), 0.19, 0.19, segs=26, cap=True, mat_idx=1)
        for ang_r in (0, 60, 120):
            rad_a = math.radians(ang_r)
            dx_r, dz_r = math.cos(rad_a) * 0.22, math.sin(rad_a) * 0.22
            add_cylinder_part(bm_can, (cx - dx_r, y_rear - 0.045, z_bot + 0.39 - dz_r),
                              (cx + dx_r, y_rear - 0.045, z_bot + 0.39 + dz_r), 0.010, 0.010, segs=8, mat_idx=0)

    # Recalc normals BEFORE reading face normals so left/right side stencils read right-side-up on BOTH sides!
    bmesh.ops.recalc_face_normals(bm_can, faces=bm_can.faces)
    uv_can = bm_can.loops.layers.uv.verify()
    can_len = y_front - y_rear
    can_h = z_top - z_bot
    for f in bm_can.faces:
        n = f.normal
        if f.material_index == 0 and abs(n.x) > 0.85:
            avg_x = sum(v.co.x for v in f.verts) / len(f.verts)
            if abs(avg_x) > 0.88:
                for lp in f.loops:
                    co = lp.vert.co
                    u = (co.y - y_rear) / can_len if avg_x > 0 else (y_front - co.y) / can_len
                    v = 0.50 + ((co.z - z_bot) / can_h) * 0.49
                    lp[uv_can].uv = (u, v)
                continue
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for lp in f.loops:
            co = lp.vert.co
            if az >= ax and az >= ay:
                u, v = (co.x * 0.25) % 1.0, 0.02 + ((co.y * 0.22) % 1.0) * 0.44
            elif ax >= ay and ax >= az:
                u, v = (co.y * 0.22) % 1.0, 0.02 + ((co.z * 0.35) % 1.0) * 0.44
            else:
                u, v = (co.x * 0.35) % 1.0, 0.02 + ((co.z * 0.35) % 1.0) * 0.44
            lp[uv_can].uv = (u, v)

    finalize_mesh(
        bm_can, "NLU_Canisters",
        [mats["canister"], mats["interior"], mats["gunmetal"]],
        parent=nlu, auto_uv=False, smooth_angle=35.0
    )

    # --- C. Bottom-Hinged Front Canister Flaps (NSM_Cover_1, NSM_Cover_2) ---
    # Tight bottom hinge seated cleanly against the canister lip at BOTH 0 deg and -100 deg!
    covers = []
    for idx, cx in enumerate((-0.60, 0.60), start=1):
        bm_cov = bmesh.new()
        d_r0 = canister_ring(0.0, -0.002, hw, -0.004, 0.776, cham)
        d_r1 = canister_ring(0.0, 0.032, hw - 0.008, 0.002, 0.772, cham)
        add_loft(bm_cov, [d_r0, d_r1], closed_loop=True, cap_start=True, cap_end=True, mat_idx=0)

        # Twin prominent gray vertical stiffener ribs terminating tightly into bottom hinge knuckles
        for rx in (-0.155, 0.155):
            add_beveled_box(bm_cov, (rx, 0.050, 0.27), (0.056, 0.044, 0.48), bevel=0.008, mat_idx=0)
            add_beveled_box(bm_cov, (rx, 0.034, 0.022), (0.072, 0.056, 0.058), bevel=0.006, mat_idx=0)
            add_cylinder_part(bm_cov, (rx - 0.052, 0.0, 0.0), (rx + 0.052, 0.0, 0.0), 0.016, 0.016, segs=12, mat_idx=1)

        box_project_uvs(bm_cov, scale=0.35, uv_region=(0.0, 0.02, 1.0, 0.46))
        cov_obj = finalize_mesh(
            bm_cov, f"NSM_Cover_{idx}", [mats["canister"], mats["gunmetal"]],
            parent=nlu, loc=(cx, y_front + 0.002, z_bot + 0.004), auto_uv=False, smooth_angle=35.0
        )
        covers.append(cov_obj)

    # --- D. Mouth Empties, Rear Exhaust Empties & Sleek Visible NSM Missiles Inside Tubes ---
    for idx, cx in enumerate((-0.60, 0.60), start=1):
        make_empty(f"NSM_{idx}", loc=(cx, y_front + 0.02, z_bot + 0.39), parent=nlu, size=0.16)
        make_empty(f"NSM_Rear_{idx}", loc=(cx, y_rear - 0.05, z_bot + 0.39), parent=nlu, size=0.16)
        build_nsm_missile(f"NSM_Round_{idx}", mats, parent=nlu, loc=(cx, y_front + 0.02 - 0.45, z_bot + 0.39))

    return nlu, covers


# ==============================================================================
# 7. TELESCOPING HYDRAULIC LIFT CYLINDERS WITH CLEVIS MOUNTS & YOKE LINKAGE
# ==============================================================================
def build_hydraulic_cylinders(mats, nlu_elev_deg=0.0):
    for name in ("NMESIS_Hydraulics",):
        if name in bpy.data.objects:
            bpy.data.objects.remove(bpy.data.objects[name], do_unlink=True)

    bm = bmesh.new()
    # Material slots: 0=black_steel (barrel/clevis), 1=chrome (piston rod), 2=gunmetal (pins/yoke)
    pivot = Vector((0.0, -2.18, 1.32))
    rot_m = Matrix.Rotation(math.radians(nlu_elev_deg), 4, 'X')

    p_lows = []
    for sx in (-0.38, 0.38):
        p_base = Vector((sx, -0.56, 1.17))
        local_top = Vector((sx, 1.32, -0.17))
        p_top = pivot + (rot_m @ local_top)
        dv = p_top - p_base
        dist = dv.length
        dir_v = dv.normalized()

        # Dual-ear deck clevis mount + steel trunnion pin
        for dx in (-0.055, 0.055):
            add_beveled_box(bm, p_base + Vector((dx, 0, 0.02)), (0.028, 0.14, 0.11), bevel=0.005, mat_idx=0)
        add_cylinder_part(bm, p_base + Vector((-0.08, 0, 0.03)), p_base + Vector((0.08, 0, 0.03)), 0.020, 0.020, segs=12, mat_idx=2)

        # Outer hydraulic cylinder barrel + gland collar (NO mid-stroke crossbar blocking retraction!)
        barrel_len = min(0.92, dist * 0.62)
        p_mid = p_base + dir_v * barrel_len
        p_lows.append(p_base + dir_v * (barrel_len * 0.25))
        add_cylinder_part(bm, p_base, p_mid, 0.052, 0.052, segs=18, cap=True, mat_idx=0)
        add_cylinder_part(bm, p_mid - dir_v * 0.045, p_mid + dir_v * 0.02, 0.064, 0.060, segs=18, cap=True, mat_idx=2)
        # Telescoping chrome piston rod + top rod-eye clevis
        add_cylinder_part(bm, p_mid, p_top, 0.032, 0.032, segs=16, cap=True, mat_idx=1)
        add_cylinder_part(bm, p_top - Vector((0.04, 0, 0)), p_top + Vector((0.04, 0, 0)), 0.036, 0.036, segs=14, mat_idx=2)

        # Visible flexible black hydraulic supply hose routed cleanly along the fixed barrel (ref2!)
        hose_offset = Vector((0.068 if sx > 0 else -0.068, -0.02, 0.0))
        h0 = p_base + Vector((0.0, 0.08, 0.01))
        h1 = p_base + hose_offset + dir_v * (barrel_len * 0.18)
        h2 = p_base + hose_offset + dir_v * (barrel_len * 0.85)
        h3 = p_mid - dir_v * 0.06
        add_cylinder_part(bm, h0, h1, 0.014, 0.014, segs=10, mat_idx=0)
        add_cylinder_part(bm, h1, h2, 0.014, 0.014, segs=10, mat_idx=0)
        add_cylinder_part(bm, h2, h3, 0.014, 0.014, segs=10, mat_idx=0)

    # Stabilizer cross-brace mounted LOW on the fixed black cylinder barrels near trunnion base!
    if len(p_lows) == 2:
        add_cylinder_part(bm, p_lows[0], p_lows[1], 0.024, 0.024, segs=12, mat_idx=0)

    return finalize_mesh(
        bm, "NMESIS_Hydraulics", [mats["black_steel"], mats["chrome"], mats["gunmetal"]],
        uv_scale=1.0, smooth_angle=45.0
    )


# ==============================================================================
# 8. COMPLETE VEHICLE ASSEMBLY & glTF EXPORT
# ==============================================================================
def build_nmesis_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    generate_all_textures()
    mats = create_materials()

    # Exact 17 runtime rigging nodes preserved!
    w_fl_steer = make_empty("Wheel_FL_Steer", loc=(-1.03, 1.88, 0.59), size=0.22)
    build_wheel("Wheel_FL", is_right=False, mats=mats, parent=w_fl_steer, loc=(0, 0, 0))

    w_fr_steer = make_empty("Wheel_FR_Steer", loc=(1.03, 1.88, 0.59), size=0.22)
    build_wheel("Wheel_FR", is_right=True, mats=mats, parent=w_fr_steer, loc=(0, 0, 0))

    build_wheel("Wheel_RL", is_right=False, mats=mats, parent=None, loc=(-1.03, -1.88, 0.59))
    build_wheel("Wheel_RR", is_right=True, mats=mats, parent=None, loc=(1.03, -1.88, 0.59))

    make_empty("Headlight_L", loc=(-0.71, 2.82, 1.34), size=0.14)
    make_empty("Headlight_R", loc=(0.71, 2.82, 1.34), size=0.14)

    build_chassis_and_suspension(mats)
    nlu, covers = build_nlu(mats)
    build_hydraulic_cylinders(mats, nlu_elev_deg=0.0)

    bpy.context.view_layer.update()
    total_tris = 0
    mesh_count = 0
    for obj in list(bpy.data.objects):
        if obj.type == 'MESH':
            mesh_count += 1
            bpy.context.view_layer.objects.active = obj
            for mod in list(obj.modifiers):
                bpy.ops.object.modifier_apply(modifier=mod.name)
            total_tris += sum(len(p.vertices) - 2 for p in obj.data.polygons)

    print(f"[NMESIS] Built {mesh_count} meshes, {total_tris} triangles total.")

    bpy.ops.export_scene.gltf(
        filepath=GLTF_PATH,
        export_format='GLTF_SEPARATE',
        export_texture_dir="textures",
        export_yup=True,
        export_apply=False,
        export_materials='EXPORT',
        export_normals=True,
        export_texcoords=True,
    )
    print(f"[NMESIS] Exported glTF to {GLTF_PATH}")
    return nlu, covers, mats, mesh_count, total_tris


# ==============================================================================
# 9. STUDIO EEVEE RENDERER (5 VERIFICATION RENDERS AT 1440x900)
# ==============================================================================
def setup_studio():
    sc = bpy.context.scene
    try:
        sc.render.engine = 'BLENDER_EEVEE'
    except Exception:
        sc.render.engine = 'BLENDER_EEVEE_NEXT'
    sc.render.resolution_x = 1440
    sc.render.resolution_y = 900
    sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = 'PNG'
    sc.view_settings.view_transform = 'AgX'
    try:
        sc.view_settings.look = 'AgX - Punchy'
    except Exception:
        pass
    sc.view_settings.exposure = 0.25

    world = bpy.data.worlds.new("StudioWorld")
    sc.world = world
    nt = world.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputWorld")
    bg = nt.nodes.new("ShaderNodeBackground")
    bg.inputs["Color"].default_value = (0.48, 0.56, 0.68, 1.0)
    bg.inputs["Strength"].default_value = 0.85
    nt.links.new(bg.outputs["Background"], out.inputs["Surface"])

    bm_fl = bmesh.new()
    bmesh.ops.create_grid(bm_fl, x_segments=1, y_segments=1, size=35.0)
    mat_fl = make_solid_pbr("Mat_Tarmac", (0.28, 0.29, 0.30), roughness=0.82, metallic=0.0)
    finalize_mesh(bm_fl, "StudioFloor", mat_fl, loc=(0, 0, -0.002), auto_uv=False)

    sun = bpy.data.objects.new("KeySun", bpy.data.lights.new("KeySun", 'SUN'))
    sc.collection.objects.link(sun)
    sun.data.energy = 4.2
    sun.data.color = (1.0, 0.96, 0.88)
    sun.data.angle = math.radians(2.0)
    sun.rotation_euler = (math.radians(48), math.radians(12), math.radians(-38))

    fill = bpy.data.objects.new("FillArea", bpy.data.lights.new("FillArea", 'AREA'))
    sc.collection.objects.link(fill)
    fill.data.energy = 460.0
    fill.data.size = 7.0
    fill.data.color = (0.78, 0.88, 1.0)
    fill.location = (-6.5, 5.5, 4.2)
    fill.rotation_euler = (Vector((0, 0, 1.4)) - fill.location).to_track_quat('-Z', 'Y').to_euler()

    rim = bpy.data.objects.new("RimArea", bpy.data.lights.new("RimArea", 'AREA'))
    sc.collection.objects.link(rim)
    rim.data.energy = 380.0
    rim.data.size = 5.0
    rim.data.color = (1.0, 0.95, 0.85)
    rim.location = (5.0, -7.5, 4.5)
    rim.rotation_euler = (Vector((0, 0, 1.4)) - rim.location).to_track_quat('-Z', 'Y').to_euler()

    cam_data = bpy.data.cameras.new("StudioCam")
    cam_obj = bpy.data.objects.new("StudioCam", cam_data)
    sc.collection.objects.link(cam_obj)
    sc.camera = cam_obj
    return cam_obj


def render_shot(cam_obj, filename, loc, target, lens=42.0):
    cam_obj.location = Vector(loc)
    direction = Vector(target) - cam_obj.location
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    cam_obj.data.lens = lens
    out_path = os.path.join(RENDER_DIR, filename)
    bpy.context.scene.render.filepath = out_path
    bpy.ops.render.render(write_still=True)
    print(f"[NMESIS] Rendered {out_path}")


def run_all():
    nlu, covers, mats, mesh_count, total_tris = build_nmesis_scene()
    cam = setup_studio()

    # 1. nmesis_front_elevated.png (ref1: NLU +35 deg, flaps closed)
    nlu.rotation_euler = (math.radians(35.0), 0.0, 0.0)
    covers[0].rotation_euler = (0.0, 0.0, 0.0)
    covers[1].rotation_euler = (0.0, 0.0, 0.0)
    build_hydraulic_cylinders(mats, nlu_elev_deg=35.0)
    bpy.context.view_layer.update()
    render_shot(cam, "nmesis_front_elevated.png", (-5.1, 8.6, 2.25), (0.0, 0.1, 1.95), lens=38.0)

    # 2. nmesis_rear_elevated.png (ref2: rear-right elevated 3/4, NLU +35 deg)
    render_shot(cam, "nmesis_rear_elevated.png", (7.2, -6.5, 5.1), (0.0, 0.1, 1.75), lens=38.0)

    # 3. nmesis_launch_open.png (NLU +35 deg + NSM_Cover_1 open at -100 deg revealing sleek NSM_Round_1!)
    covers[0].rotation_euler = (math.radians(-100.0), 0.0, 0.0)
    bpy.context.view_layer.update()
    render_shot(cam, "nmesis_launch_open.png", (-3.2, 6.2, 4.2), (-0.55, 0.90, 2.95), lens=44.0)

    # 4. nmesis_side_profile.png (ref3: clean side profile, NLU +35 deg, cover 1 open at -100 deg!)
    render_shot(cam, "nmesis_side_profile.png", (-11.4, 0.10, 2.15), (0.0, 0.10, 2.00), lens=44.0)

    # 5. nmesis_stowed.png (ref4: NLU stowed low & flush at 0 deg, glowing crisp headlights & amber markers!)
    nlu.rotation_euler = (0.0, 0.0, 0.0)
    covers[0].rotation_euler = (0.0, 0.0, 0.0)
    covers[1].rotation_euler = (0.0, 0.0, 0.0)
    build_hydraulic_cylinders(mats, nlu_elev_deg=0.0)
    bpy.context.view_layer.update()
    render_shot(cam, "nmesis_stowed.png", (4.5, 7.6, 1.50), (0.0, 0.15, 1.32), lens=40.0)

    print(f"[NMESIS] ALL DONE! Meshes={mesh_count}, Tris={total_tris}")


if __name__ == "__main__":
    run_all()
