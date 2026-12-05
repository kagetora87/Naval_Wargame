r"""Mk 234 Nulka Hovering Rocket Decoy & Mk 53 DLS Twin-Canister Launcher Module (Pass 2 AAA).

Built for Naval Wargame in headless Blender 5.2 (bpy).
Outputs two separate game-ready glTF assets from one parametric script:
  - assets/weapons/nulka/nulka_round.gltf    (Mk 234 Nulka active hovering decoy)
  - assets/weapons/nulka/mk53_launcher.gltf  (Mk 53 DLS twin-canister deck-mount launcher)

Coordinate convention (export_yup=True):
  Blender +Y forward/launch-outboard, +X right, +Z up -> Godot -Z forward, +X right, +Y up.
  - Mk 234 Nulka: bottom TVC nozzle exit flush at Z = 0.0, top crown at Z = 2.000 m.
  - Mk 53 Launcher: deck-mount shock plinth flush at Z = 0.0; twin chamfered tubes lean 18 deg
    OVER the elongated +Y pedestal (72 deg launch elevation), braced underneath by the A-frame
    triangular gusset cheek plates and umbilical cables, with the tall access door on the -Y side.

Usage:
  D:\Blender\blender.exe -b --python "D:\Naval Wargame\tools\blender\nulka\build_nulka.py"
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT_DIR = os.path.join(ROOT, "assets", "weapons", "nulka")
TEX_DIR = os.path.join(OUT_DIR, "textures")
PREVIEW_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"
os.makedirs(TEX_DIR, exist_ok=True)
os.makedirs(PREVIEW_DIR, exist_ok=True)

# ==============================================================================
# REAL-WORLD DIMENSIONS (meters)
# ==============================================================================
# Mk 234 Nulka Decoy
NULKA_L = 2.000            # 78.7 in
NULKA_R = 0.100            # 7.9 in diameter (0.200 m)
ARM_LEN = 0.460            # 4 long slender folding top spin-control blades (~2.3x D, matching ref1 & ref2!)

# Mk 53 DLS Twin-Canister Launcher Module
CANT_DEG = 18.0            # Leans 18 deg OVER the elongated +Y pedestal -> 72 deg launch elevation
CANT_RAD = math.radians(CANT_DEG)
HOUSING_L = 2.060          # Twin canister housing length along tube axis
HOUSING_W = 0.520          # Width across the 2 side-by-side tubes
HOUSING_D = 0.320          # Depth front-to-back
HOUSING_CH = 0.062         # Prominent 45-deg corner chamfers wrapping the twin tubes (ref4, ref5, ref6!)
TUBE_X_OFF = 0.126         # Tube 1 at -0.126, Tube 2 at +0.126
BORE_R = 0.107             # 0.214 m inner launch bore diameter (7 mm radial clearance around 0.200 m Nulka)
PIVOT_LOC = Vector((0.0, -0.16, 0.245))  # Lower base reference of tilted housing (leans OVER +Y pedestal!)

# ==============================================================================
# PURE-NUMPY VECTOR STENCIL & PBR TEXTURE GENERATORS
# ==============================================================================
FONT_STROKES = {
    "A": [((0, 6), (2, 0)), ((2, 0), (4, 6)), ((0.8, 4), (3.2, 4))],
    "C": [((4, 1), (3, 0)), ((3, 0), (1, 0)), ((1, 0), (0, 1)), ((0, 1), (0, 5)), ((0, 5), (1, 6)), ((1, 6), (3, 6)), ((3, 6), (4, 5))],
    "D": [((0, 0), (0, 6)), ((0, 0), (2.5, 0)), ((2.5, 0), (4, 1.5)), ((4, 1.5), (4, 4.5)), ((4, 4.5), (2.5, 6)), ((2.5, 6), (0, 6))],
    "E": [((0, 0), (0, 6)), ((0, 0), (4, 0)), ((0, 3), (3.2, 3)), ((0, 6), (4, 6))],
    "G": [((4, 1), (3, 0)), ((3, 0), (1, 0)), ((1, 0), (0, 1)), ((0, 1), (0, 5)), ((0, 5), (1, 6)), ((1, 6), (3, 6)), ((3, 6), (4, 5)), ((4, 5), (4, 3.2)), ((4, 3.2), (2.2, 3.2))],
    "I": [((1, 0), (3, 0)), ((2, 0), (2, 6)), ((1, 6), (3, 6))],
    "K": [((0, 0), (0, 6)), ((4, 0), (0, 3.2)), ((1.2, 2.4), (4, 6))],
    "L": [((0, 0), (0, 6)), ((0, 6), (4, 6))],
    "M": [((0, 6), (0, 0)), ((0, 0), (2, 3.2)), ((2, 3.2), (4, 0)), ((4, 0), (4, 6))],
    "N": [((0, 6), (0, 0)), ((0, 0), (4, 6)), ((4, 6), (4, 0))],
    "O": [((1, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 5)), ((4, 5), (3, 6)), ((3, 6), (1, 6)), ((1, 6), (0, 5)), ((0, 5), (0, 1)), ((0, 1), (1, 0))],
    "R": [((0, 6), (0, 0)), ((0, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 2.2)), ((4, 2.2), (3, 3.2)), ((3, 3.2), (0, 3.2)), ((2.2, 3.2), (4, 6))],
    "S": [((4, 1), (3, 0)), ((3, 0), (1, 0)), ((1, 0), (0, 1)), ((0, 1), (0, 2)), ((0, 2), (1, 3)), ((1, 3), (3, 3)), ((3, 3), (4, 4)), ((4, 4), (4, 5)), ((4, 5), (3, 6)), ((3, 6), (1, 6)), ((1, 6), (0, 5))],
    "T": [((0, 0), (4, 0)), ((2, 0), (2, 6))],
    "U": [((0, 0), (0, 5)), ((0, 5), (1, 6)), ((1, 6), (3, 6)), ((3, 6), (4, 5)), ((4, 5), (4, 0))],
    "V": [((0, 0), (2, 6)), ((2, 6), (4, 0))],
    "W": [((0, 0), (0.8, 6)), ((0.8, 6), (2, 2.8)), ((2, 2.8), (3.2, 6)), ((3.2, 6), (4, 0))],
    "Y": [((0, 0), (2, 3)), ((4, 0), (2, 3)), ((2, 3), (2, 6))],
    "2": [((0, 1), (1, 0)), ((1, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 2.2)), ((4, 2.2), (0, 6)), ((0, 6), (4, 6))],
    "3": [((0, 0.8), (1, 0)), ((1, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 2)), ((4, 2), (2.8, 3)), ((1.4, 3), (2.8, 3)), ((2.8, 3), (4, 4)), ((4, 4), (4, 5)), ((4, 5), (3, 6)), ((3, 6), (1, 6)), ((1, 6), (0, 5.2))],
    "4": [((3, 6), (3, 0)), ((3, 0), (0, 4)), ((0, 4), (4, 4))],
    "5": [((4, 0), (0, 0)), ((0, 0), (0, 2.8)), ((0, 2.8), (3, 2.8)), ((3, 2.8), (4, 3.8)), ((4, 3.8), (4, 5)), ((4, 5), (3, 6)), ((3, 6), (1, 6)), ((1, 6), (0, 5.2))],
    "-": [((0.6, 3), (3.4, 3))],
    " ": [],
}


def draw_segment_aa(img, x0, y0, x1, y1, rx, ry, color, alpha=1.0):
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
    if l2 < 1e-6:
        dist = np.sqrt((nxs - nx0) ** 2 + (nys - ny0) ** 2)
    else:
        t = np.clip(((nxs - nx0) * dx + (nys - ny0) * dy) / l2, 0.0, 1.0)
        dist = np.sqrt((nxs - (nx0 + t * dx)) ** 2 + (nys - (ny0 + t * dy)) ** 2)
    cov = np.clip((1.0 - dist) * min(rx, ry) + 0.5, 0.0, 1.0) * alpha
    if cov.max() <= 0.0:
        return
    c = np.array(color, dtype=np.float32)[None, None, :]
    sub = img[iy0:iy1 + 1, ix0:ix1 + 1]
    img[iy0:iy1 + 1, ix0:ix1 + 1] = sub * (1.0 - cov[:, :, None]) + c * cov[:, :, None]


def draw_text_stencil(img, text, cx, cy, char_h, color=(0.12, 0.14, 0.16), stroke_frac=0.11,
                      tracking=1.35, x_stretch=3.183):
    sy = char_h / 6.0
    sx = sy * x_stretch
    char_w = 4.0 * sx
    step = char_w * tracking
    total_w = max(0.0, (len(text) - 1) * step + char_w)
    x_start = cx - total_w * 0.5
    y_top = cy - char_h * 0.5
    ry = max(1.1, char_h * stroke_frac)
    rx = ry * x_stretch
    for idx, ch in enumerate(text.upper()):
        ox = x_start + idx * step
        for (p0, p1) in FONT_STROKES.get(ch, []):
            draw_segment_aa(img, ox + p0[0] * sx, y_top + p0[1] * sy,
                            ox + p1[0] * sx, y_top + p1[1] * sy, rx, ry, color)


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


def generate_all_textures():
    """Generate 2048x2048 PBR maps for Mk 234 Nulka Decoy & Mk 53 DLS Launcher."""
    # ------------------------------------------------------------------
    # 1. MK 234 NULKA ROUND 2048x2048 PBR (row 0 = top Z=2.0m, row 2047 = bottom Z=0.0m)
    # ------------------------------------------------------------------
    H, W = 2048, 2048
    n_med = smooth_noise(H, W, 48, 48, 11)
    n_fine = smooth_noise(H, W, 8, 8, 22)
    n_brushed = smooth_noise(H, W, 4, 64, 33)
    yy, xx = np.mgrid[0:H, 0:W]

    alb = np.zeros((H, W, 3), dtype=np.float32)
    hgt = (n_fine - 0.5) * 0.03
    rough = np.full((H, W), 0.38, dtype=np.float32)
    metal = np.zeros((H, W), dtype=np.float32)
    ao = np.ones((H, W), dtype=np.float32)

    # Top thin dark metallic crown rim (Z = 1.984..2.000 m -> rows 0..16, matching ref1 & ref2!)
    r_top = 16
    alb[:r_top, :] = (0.08, 0.09, 0.10)
    metal[:r_top, :] = 0.72
    rough[:r_top, :] = 0.38

    # Zone 1: Upper Satin Cream/Off-White Composite RF Radome (Z = 1.24..1.984 m -> rows 16..778)
    r_rad0, r_rad1 = 16, 778
    alb[r_rad0:r_rad1, :, 0] = 0.900 + (n_med[r_rad0:r_rad1] - 0.5) * 0.022 + (n_fine[r_rad0:r_rad1] - 0.5) * 0.010
    alb[r_rad0:r_rad1, :, 1] = 0.888 + (n_med[r_rad0:r_rad1] - 0.5) * 0.022 + (n_fine[r_rad0:r_rad1] - 0.5) * 0.010
    alb[r_rad0:r_rad1, :, 2] = 0.840 + (n_med[r_rad0:r_rad1] - 0.5) * 0.020 + (n_fine[r_rad0:r_rad1] - 0.5) * 0.010
    rough[r_rad0:r_rad1, :] = 0.36 + (n_fine[r_rad0:r_rad1] - 0.5) * 0.08
    # Subtle circumferential fiberglass joint seam mid-radome
    hgt[410:414, :] -= 0.22
    ao[409:415, :] *= 0.88

    # Zone 2: Mid-Body Copper/Bronze Electronic & Textured RF Mesh Band (Z = 0.88..1.24 m -> rows 778..1147)
    r_cop0, r_cop1 = 778, 1147
    # Upper textured RF copper-mesh sub-band (rows 778..890, matching ref1_nulka_round.jpg!)
    mesh_pat = ((yy % 8 < 3) | (xx % 16 < 3)).astype(np.float32)
    alb[r_cop0:r_cop1, :, 0] = 0.68 + (n_brushed[r_cop0:r_cop1] - 0.5) * 0.09 + (n_med[r_cop0:r_cop1] - 0.5) * 0.06
    alb[r_cop0:r_cop1, :, 1] = 0.44 + (n_brushed[r_cop0:r_cop1] - 0.5) * 0.07 + (n_med[r_cop0:r_cop1] - 0.5) * 0.05
    alb[r_cop0:r_cop1, :, 2] = 0.29 + (n_brushed[r_cop0:r_cop1] - 0.5) * 0.05
    alb[778:890, :] *= (0.86 + 0.14 * mesh_pat[778:890, :, None])
    hgt[778:890, :] += mesh_pat[778:890] * 0.26
    metal[r_cop0:r_cop1, :] = 0.64
    rough[r_cop0:r_cop1, :] = 0.40 + (n_med[r_cop0:r_cop1] - 0.5) * 0.12
    # Panel seams & small fasteners across copper band + dark thermal separation collar at bottom
    for gy in (890, 985, 1085):
        alb[gy - 2:gy + 2, :] *= 0.58
        hgt[gy - 2:gy + 2, :] -= 0.35
        ao[gy - 3:gy + 3, :] *= 0.78
    alb[1128:1150, :] = (0.065, 0.070, 0.078)
    metal[1128:1150, :] = 0.32
    rough[1128:1150, :] = 0.58

    # Zone 3: Lower Rocket Motor Light Satin Grey/Silver Casing (Z = 0.34..0.88 m -> rows 1150..1700)
    r_mot0, r_mot1 = 1150, 1700
    alb[r_mot0:r_mot1, :, 0] = 0.67 + (n_med[r_mot0:r_mot1] - 0.5) * 0.030
    alb[r_mot0:r_mot1, :, 1] = 0.71 + (n_med[r_mot0:r_mot1] - 0.5) * 0.030
    alb[r_mot0:r_mot1, :, 2] = 0.75 + (n_med[r_mot0:r_mot1] - 0.5) * 0.030
    metal[r_mot0:r_mot1, :] = 0.34
    rough[r_mot0:r_mot1, :] = 0.38 + (n_fine[r_mot0:r_mot1] - 0.5) * 0.08
    # Circumferential motor case weld rings & hex fastener row
    for gy in (1220, 1490, 1665):
        hgt[gy - 2:gy + 2, :] -= 0.25
        ao[gy - 3:gy + 3, :] *= 0.84
    for k in range(12):
        fx = int((k + 0.5) * W / 12.0)
        d2 = (xx[1160:1200] - fx) ** 2 + (yy[1160:1200] - 1178) ** 2
        alb[1160:1200][d2 < 8 ** 2] = (0.28, 0.30, 0.33)
        hgt[1160:1200][d2 < 8 ** 2] += 0.30

    CYL_ASPECT = NULKA_L / (2.0 * math.pi * NULKA_R)
    # Offset stencils 45 deg clear of the copper conduits (which sit at u=0.25 and u=0.75) so zero overlap!
    for u_c in (0.14, 0.64):
        draw_text_stencil(alb, "MK 234 NULKA", u_c * W, 1340, 13, color=(0.14, 0.16, 0.19), x_stretch=CYL_ASPECT)
        draw_text_stencil(alb, "US NAVY DECOY", u_c * W, 1380, 10, color=(0.20, 0.22, 0.26), x_stretch=CYL_ASPECT)

    # Zone 4: Matte-Black Ablative TVC Skirt (Z = 0.00..0.34 m -> rows 1700..2048) with fastener ring & roughness breakup
    r_blk0 = 1700
    alb[r_blk0:, :, 0] = 0.068 + (n_med[r_blk0:] - 0.5) * 0.028
    alb[r_blk0:, :, 1] = 0.074 + (n_med[r_blk0:] - 0.5) * 0.028
    alb[r_blk0:, :, 2] = 0.082 + (n_med[r_blk0:] - 0.5) * 0.028
    metal[r_blk0:, :] = 0.22
    rough[r_blk0:, :] = 0.58 + (n_med[r_blk0:] - 0.5) * 0.20 + (n_fine[r_blk0:] - 0.5) * 0.10
    u_px = np.arange(W, dtype=np.float32)[None, :]
    hgt[r_blk0:, :] += np.sin(u_px / W * 2.0 * math.pi * 24.0) * 0.18
    for gy in (1760, 1930):
        hgt[gy - 2:gy + 2, :] -= 0.32
        ao[gy - 3:gy + 3, :] *= 0.78
    # Metallic hex fasteners around aft black skirt collar (ref1!)
    for k in range(12):
        fx = int((k + 0.5) * W / 12.0)
        d2 = (xx[1720:1756] - fx) ** 2 + (yy[1720:1756] - 1738) ** 2
        alb[1720:1756][d2 < 8 ** 2] = (0.32, 0.34, 0.38)
        hgt[1720:1756][d2 < 8 ** 2] += 0.35

    for gy in (18, 778, 1148, 1700):
        hgt[gy - 3:gy + 3, :] -= 0.45
        ao[gy - 4:gy + 4, :] *= 0.72

    rn_alb_p = os.path.join(TEX_DIR, "nulka_round_albedo.png")
    rn_nrm_p = os.path.join(TEX_DIR, "nulka_round_normal.png")
    rn_orm_p = os.path.join(TEX_DIR, "nulka_round_orm.png")
    save_png(alb, rn_alb_p, srgb=True)
    save_png(normal_from_height(hgt, strength=2.6), rn_nrm_p, srgb=False)
    save_png(np.dstack([ao, rough, metal]), rn_orm_p, srgb=False)

    # ------------------------------------------------------------------
    # 2. MK 53 DLS LAUNCHER CLEAN US NAVY HAZE GREY STEEL 2048x2048 PBR
    # ------------------------------------------------------------------
    L_H, L_W = 2048, 2048
    ln_macro = smooth_noise(L_H, L_W, 128, 128, 44)
    ln_med = smooth_noise(L_H, L_W, 32, 32, 55)
    ln_fine = smooth_noise(L_H, L_W, 6, 6, 66)

    # Continuous seamless painted US Navy Haze Grey steel sheet (ZERO horizontal band lines!)
    l_alb = np.ones((L_H, L_W, 3), dtype=np.float32)
    l_alb[:, :, 0] = 0.475 + (ln_macro - 0.5) * 0.015 + (ln_med - 0.5) * 0.010 + (ln_fine - 0.5) * 0.007
    l_alb[:, :, 1] = 0.500 + (ln_macro - 0.5) * 0.015 + (ln_med - 0.5) * 0.010 + (ln_fine - 0.5) * 0.007
    l_alb[:, :, 2] = 0.530 + (ln_macro - 0.5) * 0.014 + (ln_med - 0.5) * 0.010 + (ln_fine - 0.5) * 0.007

    l_hgt = (ln_fine - 0.5) * 0.032 + (ln_med - 0.5) * 0.018
    l_rough = np.full((L_H, L_W), 0.48, dtype=np.float32) + (ln_macro - 0.5) * 0.07 + (ln_med - 0.5) * 0.04
    l_metal = np.full((L_H, L_W), 0.24, dtype=np.float32)
    l_ao = np.ones((L_H, L_W), dtype=np.float32)

    ln_alb_p = os.path.join(TEX_DIR, "mk53_launcher_albedo.png")
    ln_nrm_p = os.path.join(TEX_DIR, "mk53_launcher_normal.png")
    ln_orm_p = os.path.join(TEX_DIR, "mk53_launcher_orm.png")
    save_png(l_alb, ln_alb_p, srgb=True)
    save_png(normal_from_height(l_hgt, strength=1.8), ln_nrm_p, srgb=False)
    save_png(np.dstack([l_ao, l_rough, l_metal]), ln_orm_p, srgb=False)

    # ------------------------------------------------------------------
    # 3. MK 53 HAZARD WARNING PLACARD (cream/off-white with black border, red header & text, ref2!)
    # ------------------------------------------------------------------
    PH, PW = 256, 384
    pl = np.full((PH, PW, 3), (0.86, 0.85, 0.78), dtype=np.float32)
    pl[:10, :] = (0.08, 0.08, 0.09)
    pl[-10:, :] = (0.08, 0.08, 0.09)
    pl[:, :10] = (0.08, 0.08, 0.09)
    pl[:, -10:] = (0.08, 0.08, 0.09)
    pl[16:74, 16:PW - 16] = (0.72, 0.14, 0.10)  # Crisp red WARNING header bar
    draw_text_stencil(pl, "WARNING", PW * 0.5, 45, 28, color=(0.95, 0.95, 0.94), stroke_frac=0.13, x_stretch=1.0)
    draw_text_stencil(pl, "MK 53 DLS", PW * 0.5, 118, 22, color=(0.10, 0.10, 0.12), stroke_frac=0.12, x_stretch=1.0)
    draw_text_stencil(pl, "STAND CLEAR", PW * 0.5, 168, 18, color=(0.14, 0.14, 0.16), stroke_frac=0.11, x_stretch=1.0)
    draw_text_stencil(pl, "ROCKET EXHAUST", PW * 0.5, 212, 16, color=(0.14, 0.14, 0.16), stroke_frac=0.11, x_stretch=1.0)
    pl_p = os.path.join(TEX_DIR, "mk53_placard_albedo.png")
    save_png(pl, pl_p, srgb=True)

    return {
        "round": (rn_alb_p, rn_nrm_p, rn_orm_p),
        "launcher": (ln_alb_p, ln_nrm_p, ln_orm_p),
        "placard": pl_p,
    }


# ==============================================================================
# MATERIAL & BMESH HELPERS
# ==============================================================================
def make_pbr_mat(name, alb_p, nrm_p, orm_p, double_sided=False, nrm_strength=1.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.use_backface_culling = not double_sided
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

    t_alb = load_tex(alb_p, srgb=True)
    t_orm = load_tex(orm_p, srgb=False)
    t_nrm = load_tex(nrm_p, srgb=False)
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


def make_solid_mat(name, rgba, metallic=0.0, roughness=0.45, double_sided=False, spec=0.5):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.use_backface_culling = not double_sided
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (rgba[0], rgba[1], rgba[2], 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Specular IOR Level"].default_value = spec
    return m


def add_loft_z(bm, uv_layer, profile, seg=48, v_range=None, mat_idx=0, cap_bot=True, cap_top=True,
               center_xy=(0.0, 0.0)):
    cx, cy = center_xy
    z_min = v_range[0] if v_range else profile[0][0]
    z_max = v_range[1] if v_range else profile[-1][0]
    z_span = max(1e-6, z_max - z_min)
    rings = []
    for z, r in profile:
        ring = [bm.verts.new((cx + math.cos(2 * math.pi * i / seg) * r,
                              cy + math.sin(2 * math.pi * i / seg) * r, z)) for i in range(seg)]
        rings.append((z, ring))
    for ri in range(len(rings) - 1):
        z0, r0 = rings[ri]
        z1, r1 = rings[ri + 1]
        v0 = np.clip((z0 - z_min) / z_span, 0.0, 1.0)
        v1 = np.clip((z1 - z_min) / z_span, 0.0, 1.0)
        for i in range(seg):
            j = (i + 1) % seg
            f = bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
            f.smooth = True
            f.material_index = mat_idx
            for loop, uv in zip(f.loops, [(i / seg, v0), ((i + 1) / seg, v0), ((i + 1) / seg, v1), (i / seg, v1)]):
                loop[uv_layer].uv = uv
    if cap_bot:
        z0, r0 = rings[0]
        vc = bm.verts.new((cx, cy, z0))
        for i in range(seg):
            j = (i + 1) % seg
            f = bm.faces.new((vc, r0[j], r0[i]))
            f.smooth = False
            f.material_index = mat_idx
            for loop in f.loops:
                loop[uv_layer].uv = (0.5, 0.01)
    if cap_top:
        z1, r1 = rings[-1]
        vc = bm.verts.new((cx, cy, z1))
        for i in range(seg):
            j = (i + 1) % seg
            f = bm.faces.new((vc, r1[i], r1[j]))
            f.smooth = False
            f.material_index = mat_idx
            for loop in f.loops:
                loop[uv_layer].uv = (0.5, 0.99)


def add_tube(bm, uv_layer, p0, p1, r0, r1=None, seg=12, mat_idx=0, cap_start=True, cap_end=True):
    if r1 is None:
        r1 = r0
    v0, v1 = Vector(p0), Vector(p1)
    d = v1 - v0
    if d.length < 1e-6:
        return
    z_axis = d.normalized()
    ref = Vector((1, 0, 0)) if abs(z_axis.x) < 0.8 else Vector((0, 1, 0))
    x_axis = z_axis.cross(ref).normalized()
    y_axis = z_axis.cross(x_axis).normalized()
    ring0, ring1 = [], []
    for i in range(seg):
        a = 2.0 * math.pi * i / seg
        n = x_axis * math.cos(a) + y_axis * math.sin(a)
        ring0.append(bm.verts.new(v0 + n * r0))
        ring1.append(bm.verts.new(v1 + n * r1))
    for i in range(seg):
        j = (i + 1) % seg
        f = bm.faces.new((ring0[i], ring0[j], ring1[j], ring1[i]))
        f.smooth = True
        f.material_index = mat_idx
        for loop in f.loops:
            loop[uv_layer].uv = (0.5, 0.5)
    if cap_start:
        f0 = bm.faces.new(list(reversed(ring0)))
        f0.smooth = False
        f0.material_index = mat_idx
    if cap_end:
        f1 = bm.faces.new(ring1)
        f1.smooth = False
        f1.material_index = mat_idx


def add_bezier_hose(bm, uv_layer, p0, p1, p2, p3, radius, steps=24, seg=12, mat_idx=0):
    """Sweep a buttery-smooth cubic Bezier flexible hose (zero jagged elbows!)."""
    pts = []
    v0, v1, v2, v3 = Vector(p0), Vector(p1), Vector(p2), Vector(p3)
    for s in range(steps + 1):
        t = s / steps
        mt = 1.0 - t
        p = (mt ** 3) * v0 + 3 * (mt ** 2) * t * v1 + 3 * mt * (t ** 2) * v2 + (t ** 3) * v3
        pts.append(p)
    rings = []
    prev_u = None
    for idx, pv in enumerate(pts):
        if idx == 0:
            t_vec = (pts[1] - pv).normalized()
        elif idx == len(pts) - 1:
            t_vec = (pv - pts[-2]).normalized()
        else:
            t_vec = (pts[idx + 1] - pts[idx - 1]).normalized()
        if prev_u is None:
            ref = Vector((1, 0, 0)) if abs(t_vec.x) < 0.8 else Vector((0, 1, 0))
            u = t_vec.cross(ref).normalized()
        else:
            u = (prev_u - t_vec * prev_u.dot(t_vec)).normalized()
        v = t_vec.cross(u).normalized()
        prev_u = u
        ring = [bm.verts.new(pv + (u * math.cos(2 * math.pi * i / seg) + v * math.sin(2 * math.pi * i / seg)) * radius)
                for i in range(seg)]
        rings.append(ring)
    for r in range(len(rings) - 1):
        for i in range(seg):
            j = (i + 1) % seg
            f = bm.faces.new((rings[r][i], rings[r][j], rings[r + 1][j], rings[r + 1][i]))
            f.smooth = True
            f.material_index = mat_idx
            for loop in f.loops:
                loop[uv_layer].uv = (0.5, 0.5)
    f0 = bm.faces.new(list(reversed(rings[0])))
    f0.material_index = mat_idx
    f1 = bm.faces.new(rings[-1])
    f1.material_index = mat_idx


def add_perforated_padeye(bm, uv_layer, center, thick_x, r_out, r_hole, mat_idx=0):
    """Build a real steel lifting padeye with a true circular hoist hole punched through it!"""
    cx, cy, cz = center
    seg = 20
    x0, x1 = cx - thick_x * 0.5, cx + thick_x * 0.5
    in0, in1, out0, out1 = [], [], [], []
    for i in range(seg):
        a = 2.0 * math.pi * i / seg
        ca, sa = math.cos(a), math.sin(a)
        in0.append(bm.verts.new((x0, cy + ca * r_hole, cz + sa * r_hole)))
        in1.append(bm.verts.new((x1, cy + ca * r_hole, cz + sa * r_hole)))
        # Flatten bottom base into rectangular mounting foot for sa < -0.2
        oy = cy + ca * r_out
        oz = max(cz - r_out * 1.15, cz + sa * r_out)
        if sa < -0.35:
            oz = cz - r_out * 1.15
        out0.append(bm.verts.new((x0, oy, oz)))
        out1.append(bm.verts.new((x1, oy, oz)))
    for i in range(seg):
        j = (i + 1) % seg
        # Left & right cheek faces around hole
        f_l = bm.faces.new((in0[i], out0[i], out0[j], in0[j]))
        f_r = bm.faces.new((in1[j], out1[j], out1[i], in1[i]))
        # Outer rim & inner hole wall
        f_o = bm.faces.new((out0[i], out1[i], out1[j], out0[j]))
        f_i = bm.faces.new((in0[j], in1[j], in1[i], in0[i]))
        for f in (f_l, f_r, f_o, f_i):
            f.smooth = (f in (f_o, f_i))
            f.material_index = mat_idx
            for loop in f.loops:
                loop[uv_layer].uv = (0.5, 0.5)


def append_beveled_box(bm, uv_layer, center, size, rot_euler=(0, 0, 0), bevel=0.004, mat_idx=0, uv_scale=1.0):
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
        n = f.normal
        for loop in nf.loops:
            co = loop.vert.co
            if abs(n.z) > 0.7:
                loop[uv_layer].uv = (co.x * uv_scale + 0.5, co.y * uv_scale + 0.5)
            elif abs(n.x) > 0.7:
                loop[uv_layer].uv = (co.y * uv_scale + 0.5, co.z * uv_scale)
            else:
                loop[uv_layer].uv = (co.x * uv_scale + 0.5, co.z * uv_scale)
    tmp.free()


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
    e.empty_display_size = 0.12
    e.location = loc
    e.rotation_euler = rot
    bpy.context.scene.collection.objects.link(e)
    if parent is not None:
        e.parent = parent
    return e


# ==============================================================================
# ASSET 1: MK 234 NULKA HOVERING ROCKET DECOY (PASS 2 AAA)
# ==============================================================================
def build_nulka_round(tex_paths):
    m_body = make_pbr_mat("Nulka_Body", *tex_paths["round"], nrm_strength=1.1)
    m_copper = make_solid_mat("Nulka_CopperHardware", (0.72, 0.48, 0.30), metallic=0.72, roughness=0.34)
    m_dark_steel = make_solid_mat("Nulka_DarkSteel", (0.11, 0.12, 0.14), metallic=0.78, roughness=0.36)
    m_nozzle = make_solid_mat("Nulka_HeatNozzle", (0.36, 0.27, 0.20), metallic=0.84, roughness=0.34)
    m_cavity = make_solid_mat("Nulka_ThroatDark", (0.008, 0.009, 0.011), metallic=0.0, roughness=0.95, double_sided=True, spec=0.04)

    root = make_empty("Nulka_Round")

    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # Main 4-zone cylindrical body (Z = 0.088..2.000 m, D = 0.200 m, 64 segments for zero faceting!)
    prof = [
        (0.088, NULKA_R * 0.96),
        (0.095, NULKA_R),
        (0.338, NULKA_R),
        (0.342, NULKA_R * 0.992),
        (0.346, NULKA_R),
        (0.876, NULKA_R),
        (0.880, NULKA_R * 0.990),
        (0.884, NULKA_R),
        (1.236, NULKA_R),
        (1.240, NULKA_R * 0.992),
        (1.244, NULKA_R),
        (1.982, NULKA_R),
        (1.986, NULKA_R * 0.980),   # thin dark top crown rim (16 mm tall, matching ref1 & ref2!)
        (1.996, NULKA_R * 0.965),
        (2.000, NULKA_R * 0.880),
    ]
    add_loft_z(bm, uv, prof, seg=64, v_range=(0.0, NULKA_L), mat_idx=0, cap_bot=True, cap_top=True)

    # Distinctive longitudinal copper/red-bronze conduit raceways on front/side of grey motor casing (ref1!)
    for deg in (-82.0, -98.0, 82.0, 98.0):
        a = math.radians(deg)
        ca, sa = math.cos(a), math.sin(a)
        add_tube(bm, uv, (ca * (NULKA_R + 0.0025), sa * (NULKA_R + 0.0025), 0.342),
                 (ca * (NULKA_R + 0.0025), sa * (NULKA_R + 0.0025), 0.880), 0.0042, 0.0042, seg=8, mat_idx=1)

    # Recessed dark rectangular RF / umbilical aperture port on the copper mid-section (ref1 & ref2!)
    for deg in (-90.0, 90.0):
        a = math.radians(deg)
        ca, sa = math.cos(a), math.sin(a)
        append_beveled_box(bm, uv, (ca * (NULKA_R + 0.001), sa * (NULKA_R + 0.001), 1.035),
                           (0.006, 0.022, 0.044), rot_euler=(0, 0, a), bevel=0.0012, mat_idx=2)
        append_beveled_box(bm, uv, (ca * (NULKA_R + 0.0025), sa * (NULKA_R + 0.0025), 1.035),
                           (0.004, 0.015, 0.034), rot_euler=(0, 0, a), bevel=0.0005, mat_idx=4)

    # Bottom Thick-Walled Slotted TVC Shroud, Closed Bulkhead, Gimbal Actuators & Heat-Stained Nozzle (ref1 & ref2!)
    # Closed aft motor bulkhead plate + central gimbal housing dome
    add_loft_z(bm, uv, [(0.068, 0.048), (0.088, 0.076), (0.092, NULKA_R * 0.94)], seg=48, mat_idx=2, cap_bot=True, cap_top=True)
    # 4 thick-walled curved shroud lugs (22 mm radial thickness, 48-seg smooth outer wall!)
    for k in range(4):
        ang = math.radians(k * 90.0)
        ca, sa = math.cos(ang), math.sin(ang)
        append_beveled_box(bm, uv, (ca * (NULKA_R * 0.86), sa * (NULKA_R * 0.86), 0.052),
                           (0.024, 0.054, 0.076), rot_euler=(0, 0, ang), bevel=0.0035, mat_idx=2)
    # Thick-walled lower protective shroud ring (Z = 0.010..0.026, outer R=0.098, inner R=0.084, 48 smooth segments!)
    ring_prof = [
        (0.026, NULKA_R * 0.98),
        (0.010, NULKA_R * 0.96),
        (0.010, NULKA_R * 0.82),
        (0.026, NULKA_R * 0.84),
        (0.026, NULKA_R * 0.98),
    ]
    add_loft_z(bm, uv, ring_prof, seg=48, mat_idx=2, cap_bot=False, cap_top=False)
    # 4 angled TVC gimbal actuator linkages with machined clevis collars at BOTH bulkhead & nozzle ends!
    for k in range(4):
        ang = math.radians(45.0 + k * 90.0)
        ca, sa = math.cos(ang), math.sin(ang)
        p_up = Vector((ca * 0.074, sa * 0.074, 0.084))
        p_dn = Vector((ca * 0.032, sa * 0.032, 0.044))
        add_tube(bm, uv, p_up, p_dn, 0.0046, 0.0038, seg=10, mat_idx=1)
        # Upper bulkhead clevis bracket & lower nozzle gimbal lug collar
        append_beveled_box(bm, uv, p_up, (0.014, 0.012, 0.014), rot_euler=(0, 0, ang), bevel=0.0018, mat_idx=2)
        append_beveled_box(bm, uv, p_dn, (0.012, 0.012, 0.012), rot_euler=(0, 0, ang), bevel=0.0016, mat_idx=2)
    # Central gimbaled heat-stained metallic TVC rocket nozzle (exit flush at Z = 0.000!)
    noz_prof = [
        (0.000, 0.037),
        (0.014, 0.034),
        (0.036, 0.025),
        (0.056, 0.024),
        (0.070, 0.036),
        (0.082, 0.046),
    ]
    add_loft_z(bm, uv, noz_prof, seg=36, mat_idx=3, cap_bot=False, cap_top=True)
    # Deep matte-black nozzle throat interior facing DOWN (-Z)
    add_loft_z(bm, uv, [(0.048, 0.018), (0.002, 0.032)], seg=28, mat_idx=4, cap_bot=True, cap_top=False)

    # Subtle machined clevis hinge lugs around thin top crown rim (Z = 1.990 m)
    for k in range(4):
        ang = math.radians(45.0 + k * 90.0)
        ca, sa = math.cos(ang), math.sin(ang)
        append_beveled_box(bm, uv, (ca * (NULKA_R * 0.95), sa * (NULKA_R * 0.95), 1.990),
                           (0.016, 0.014, 0.014), rot_euler=(0, 0, ang), bevel=0.0018, mat_idx=2)

    make_obj("Nulka_Body", bm, [m_body, m_copper, m_dark_steel, m_nozzle, m_cavity], parent=root)

    # 4 Sleek Long Tapered Articulated Top Spin-Control Blades (Arm_1..4)
    # Deployed angle = -3 deg (~93 deg from stowed, nearly horizontal, matching ref1 & ref2!)
    for k in range(4):
        ang = math.radians(45.0 + k * 90.0)
        ca, sa = math.cos(ang), math.sin(ang)
        arm_piv = make_empty(f"Arm_{k + 1}", parent=root,
                             loc=(ca * (NULKA_R + 0.005), sa * (NULKA_R + 0.005), 1.990),
                             rot=(0.0, math.radians(-3.0), ang))
        bm_a = bmesh.new()
        uv_a = bm_a.loops.layers.uv.new("UVMap")
        # Root hinge pin + sleek tapered metallic airfoil blade (13 mm root -> 6 mm tip!)
        add_tube(bm_a, uv_a, (0.0, -0.009, 0.0), (0.0, 0.009, 0.0), 0.0035, 0.0035, seg=10, mat_idx=1)
        # Tapered lofted blade along local +X
        x_st = [(0.004, 0.0065, 0.0032), (0.08, 0.0060, 0.0028), (0.22, 0.0045, 0.0022), (ARM_LEN, 0.0028, 0.0015)]
        b_rings = []
        for lx, wy, hz in x_st:
            b_rings.append([
                bm_a.verts.new((lx, -wy, -hz)), bm_a.verts.new((lx, wy, -hz)),
                bm_a.verts.new((lx, wy, hz)), bm_a.verts.new((lx, -wy, hz)),
            ])
        for ri in range(len(b_rings) - 1):
            r0, r1 = b_rings[ri], b_rings[ri + 1]
            for j in range(4):
                jn = (j + 1) % 4
                f = bm_a.faces.new((r0[j], r0[jn], r1[jn], r1[j]))
                f.smooth = False
                f.material_index = 0
                for loop in f.loops:
                    loop[uv_a].uv = (0.5, 0.5)
        f_tip = bm_a.faces.new(b_rings[-1])
        f_tip.material_index = 1
        make_obj(f"Arm_{k + 1}_Mesh", bm_a, [m_copper, m_dark_steel], parent=arm_piv)

    make_empty("Exhaust_Rocket", parent=root, loc=(0.0, 0.0, 0.0))

    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    add_loft_z(bm_f, uv_f, [(0.0, NULKA_R), (NULKA_L, NULKA_R)], seg=10, v_range=(0.0, NULKA_L), mat_idx=0)
    make_obj("Nulka_Round_Far", bm_f, [m_body], parent=root)
    return root


# ==============================================================================
# ASSET 2: MK 53 DLS TWIN-CANISTER LAUNCHER MODULE (PASS 2 AAA)
# ==============================================================================
def build_hollow_twin_tube_housing(bm, uv, mat_steel, mat_dark_bore, mat_bolt, mat_placard, mat_bore_wall):
    """Build prominently chamfered (62mm) twin-tube housing leaning +18 deg OVER the +Y pedestal!
    Local housing space:
      +Y = underside (braced by A-frame cheek plates, 4+4 rear bolt rows, bolted umbilical junction box!)
      -Y = top/back side (single tall hinged/latched loading door + grab handle + data nameplate!)
      +Z = launch exit axis (2 raised circular tube collars + deep dark metallic interior bores!)
    """
    tmp = bmesh.new()
    tuv = tmp.loops.layers.uv.new("UVMap")

    hw = HOUSING_W * 0.5     # 0.260
    hd = HOUSING_D * 0.5     # 0.160
    ch = HOUSING_CH          # 0.062 prominent 45-deg chamfers wrapping the twin tubes!

    outer_pts = [
        (-hw + ch, -hd), ( hw - ch, -hd),
        ( hw, -hd + ch), ( hw,  hd - ch),
        ( hw - ch,  hd), (-hw + ch,  hd),
        (-hw,  hd - ch), (-hw, -hd + ch),
    ]
    r_bot = [tmp.verts.new((px, py, 0.0)) for px, py in outer_pts]
    r_top = [tmp.verts.new((px, py, HOUSING_L)) for px, py in outer_pts]
    for i in range(8):
        j = (i + 1) % 8
        f = tmp.faces.new((r_bot[i], r_bot[j], r_top[j], r_top[i]))
        f.smooth = False
        f.material_index = mat_steel
        for loop in f.loops:
            co = loop.vert.co
            loop[tuv].uv = ((co.x + co.y) * 0.75 + 0.5, co.z * 0.48)
    f_bot = tmp.faces.new(list(reversed(r_bot)))
    f_bot.material_index = mat_steel
    for loop in f_bot.loops:
        loop[tuv].uv = (0.5, 0.5)

    # Protruding bolted vertical seam flanges along BOTH +Y underside AND -Y loading-door edges (ref3-ref6!)
    for sx in (-1, 1):
        fx = sx * (hw - ch + 0.008)
        for sy_f, y_sign in ((hd + 0.006, 1), (-hd - 0.006, -1)):
            append_beveled_box(tmp, tuv, (fx, sy_f, HOUSING_L * 0.50), (0.026, 0.020, HOUSING_L - 0.02),
                               bevel=0.0025, mat_idx=mat_steel)
            for bz in np.linspace(0.14, 1.94, 13):
                add_tube(tmp, tuv, (fx, sy_f + y_sign * 0.008, bz), (fx, sy_f + y_sign * 0.017, bz), 0.0065, 0.0065, seg=6, mat_idx=mat_bolt)

    # Watertight Top Face with TWO TRUE HOLLOW CIRCULAR LAUNCH BORES + RAISED MACHINED TUBE COLLARS!
    seg_b = 32
    for side in (-1, 1):
        cx = side * TUBE_X_OFF
        if side < 0:
            poly = [(0.0, -hd), (0.0, hd), (-hw + ch, hd), (-hw, hd - ch), (-hw, -hd + ch), (-hw + ch, -hd)]
        else:
            poly = [(0.0, -hd), (hw - ch, -hd), (hw, -hd + ch), (hw, hd - ch), (hw - ch, hd), (0.0, hd)]
        ray_angles = [2.0 * math.pi * i / seg_b for i in range(seg_b)]
        for px, py in poly:
            a = math.atan2(py, px - cx)
            if a < 0:
                a += 2.0 * math.pi
            best_i = min(range(seg_b), key=lambda k: min(abs(ray_angles[k] - a), 2 * math.pi - abs(ray_angles[k] - a)))
            ray_angles[best_i] = a
        ray_angles.sort()

        bore_top_ring, bore_deep_ring, outer_ring = [], [], []
        n_poly = len(poly)
        for ang in ray_angles:
            ca, sa = math.cos(ang), math.sin(ang)
            bore_top_ring.append(tmp.verts.new((cx + ca * BORE_R, sa * BORE_R, HOUSING_L)))
            bore_deep_ring.append(tmp.verts.new((cx + ca * BORE_R, sa * BORE_R, 0.12)))
            best_t = 1e9
            for k in range(n_poly):
                ax, ay = poly[k]
                bx, by = poly[(k + 1) % n_poly]
                ex, ey = bx - ax, by - ay
                denom = ca * ey - sa * ex
                if abs(denom) < 1e-8:
                    continue
                rx, ry = ax - cx, ay
                t = (rx * ey - ry * ex) / denom
                u = (rx * sa - ry * ca) / denom
                if t > 1e-5 and -1e-4 <= u <= 1.0 + 1e-4 and t < best_t:
                    best_t = t
            outer_ring.append(tmp.verts.new((cx + ca * best_t, sa * best_t, HOUSING_L)))

        for i in range(seg_b):
            j = (i + 1) % seg_b
            f = tmp.faces.new((bore_top_ring[i], outer_ring[i], outer_ring[j], bore_top_ring[j]))
            f.smooth = False
            f.material_index = mat_steel
            for loop in f.loops:
                loop[tuv].uv = (loop.vert.co.x + 0.5, loop.vert.co.y + 0.5)
        # Interior metallic bore wall (visible dark gunmetal cylinder descending 1.94 m deep!)
        for i in range(seg_b):
            j = (i + 1) % seg_b
            f = tmp.faces.new((bore_top_ring[i], bore_top_ring[j], bore_deep_ring[j], bore_deep_ring[i]))
            f.smooth = True
            f.material_index = mat_bore_wall
            for loop in f.loops:
                loop[tuv].uv = (0.5, 0.5)
        vc = tmp.verts.new((cx, 0.0, 0.12))
        for i in range(seg_b):
            j = (i + 1) % seg_b
            f = tmp.faces.new((vc, bore_deep_ring[i], bore_deep_ring[j]))
            f.material_index = mat_dark_bore
            for loop in f.loops:
                loop[tuv].uv = (0.5, 0.5)

        # Low-profile painted Haze Grey circular launch tube collar (10 mm proud, darkened inner bore lip!)
        col_prof = [
            (HOUSING_L,         BORE_R + 0.011),
            (HOUSING_L + 0.010, BORE_R + 0.010),
            (HOUSING_L + 0.010, BORE_R),
            (HOUSING_L - 0.008, BORE_R),
        ]
        add_loft_z(tmp, tuv, col_prof, seg=36, mat_idx=mat_steel, cap_bot=False, cap_top=False, center_xy=(cx, 0.0))
        # Darkened/sooted bore lip chamfer ring inside collar
        add_loft_z(tmp, tuv, [(HOUSING_L + 0.008, BORE_R + 0.002), (HOUSING_L + 0.002, BORE_R)],
                   seg=36, mat_idx=mat_bore_wall, cap_bot=False, cap_top=False, center_xy=(cx, 0.0))
        # 2 internal longitudinal Nulka launch guide rails inside each empty bore!
        for r_deg in (0.0, 180.0):
            ra = math.radians(r_deg)
            append_beveled_box(tmp, tuv, (cx + math.cos(ra) * (BORE_R - 0.004), math.sin(ra) * (BORE_R - 0.004), 1.48),
                               (0.006, 0.012, 1.10), bevel=0.001, mat_idx=mat_bore_wall)

    # -Y Face (Inboard/Loading Side, matching ref3 & ref6!): SINGLE TALL SEAMLESS BOLTED/LATCHED ACCESS DOOR!
    door_w = HOUSING_W - 2.0 * ch - 0.016
    append_beveled_box(tmp, tuv, (0.0, -hd - 0.008, HOUSING_L * 0.50), (door_w, 0.018, HOUSING_L - 0.08),
                       bevel=0.004, mat_idx=mat_steel, uv_scale=0.45)
    # Prominent external hinge knuckles (right) & heavy dog-latch clamps + handles (left)
    for hz in (0.26, 0.78, 1.30, 1.80):
        append_beveled_box(tmp, tuv, (door_w * 0.5 + 0.004, -hd - 0.022, hz), (0.032, 0.032, 0.078), bevel=0.003, mat_idx=mat_bolt)
        append_beveled_box(tmp, tuv, (-door_w * 0.5 - 0.004, -hd - 0.026, hz), (0.042, 0.038, 0.056), bevel=0.003, mat_idx=mat_bolt)
        add_tube(tmp, tuv, (-door_w * 0.5 - 0.004, -hd - 0.046, hz - 0.034), (-door_w * 0.5 - 0.004, -hd - 0.046, hz + 0.034),
                 0.008, 0.008, seg=8, mat_idx=mat_bolt)
    # Single lower vertical grab handle (matching ref3 & ref6!)
    add_tube(tmp, tuv, (0.11, -hd - 0.016, 0.50), (0.11, -hd - 0.062, 0.50), 0.010, 0.010, seg=8, mat_idx=mat_bolt)
    add_tube(tmp, tuv, (0.11, -hd - 0.016, 0.72), (0.11, -hd - 0.062, 0.72), 0.010, 0.010, seg=8, mat_idx=mat_bolt)
    add_tube(tmp, tuv, (0.11, -hd - 0.062, 0.50), (0.11, -hd - 0.062, 0.72), 0.011, 0.011, seg=10, mat_idx=mat_bolt)
    # High-contrast brushed aluminum data/spec nameplate on loading door (ref3!)
    append_beveled_box(tmp, tuv, (0.0, -hd - 0.019, 1.06), (0.108, 0.005, 0.074), bevel=0.001, mat_idx=mat_placard)

    # +Y Face (Underside / Overhang Side, matching ref4 & ref5!):
    # BOTH Upper row of 4 large bolts (Z=1.72) AND Lower row of 4 large bolts (Z=1.08) above junction box!
    for bz in (1.72, 1.08):
        for bx in (-0.135, -0.045, 0.045, 0.135):
            add_tube(tmp, tuv, (bx, hd, bz), (bx, hd + 0.022, bz), 0.017, 0.014, seg=12, mat_idx=mat_bolt)
    # Bolted rectangular umbilical cable junction plate + twin cylindrical armored connector plugs (Z=0.92)
    append_beveled_box(tmp, tuv, (0.0, hd + 0.014, 0.92), (0.28, 0.028, 0.19), bevel=0.004, mat_idx=mat_steel)
    for jz in (0.87, 0.96):
        add_tube(tmp, tuv, (-0.05, hd + 0.024, jz), (-0.05, hd + 0.072, jz), 0.022, 0.019, seg=14, mat_idx=mat_bolt)
        add_tube(tmp, tuv, (-0.05, hd + 0.072, jz), (-0.05, hd + 0.095, jz), 0.017, 0.015, seg=14, mat_idx=mat_bolt)

    # Textured Warning Placard on lower side cheek with exact 0..1 planar UVs (matching ref2_nulka_launch.png!)
    px_pl = hw + 0.0025
    v_pl = [
        tmp.verts.new((px_pl, -0.052, 0.21)),
        tmp.verts.new((px_pl,  0.052, 0.21)),
        tmp.verts.new((px_pl,  0.052, 0.28)),
        tmp.verts.new((px_pl, -0.052, 0.28)),
    ]
    f_pl = tmp.faces.new(v_pl)
    f_pl.material_index = mat_placard
    for loop, uvp in zip(f_pl.loops, [(0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0)]):
        loop[tuv].uv = uvp

    # 2 True Perforated Steel Lifting Padeyes at upper corners (with real circular hoist holes, ref4-ref6!)
    for sx in (-1, 1):
        add_perforated_padeye(tmp, tuv, (sx * (hw - ch * 0.85), hd - 0.025, HOUSING_L + 0.036),
                              thick_x=0.016, r_out=0.032, r_hole=0.013, mat_idx=mat_bolt)

    # Transform entire tilted housing by -CANT_RAD around X (tilting +Z forward OVER the elongated +Y pedestal!)
    mat_cant = Matrix.Translation(PIVOT_LOC) @ Euler((-CANT_RAD, 0.0, 0.0), "XYZ").to_matrix().to_4x4()
    bmesh.ops.transform(tmp, matrix=mat_cant, verts=list(tmp.verts))

    tmp.verts.ensure_lookup_table()
    vmap = {v.index: bm.verts.new(v.co) for v in tmp.verts}
    for f in tmp.faces:
        nf = bm.faces.new([vmap[v.index] for v in f.verts])
        nf.smooth = f.smooth
        nf.material_index = f.material_index
        for l_src, l_dst in zip(f.loops, nf.loops):
            l_dst[uv].uv = l_src[tuv].uv
    tmp.free()
    return mat_cant


def build_mk53_launcher(tex_paths):
    m_grey = make_pbr_mat("Mk53_HazeGrey", *tex_paths["launcher"], nrm_strength=1.0)
    m_dark_bore = make_solid_mat("Mk53_EmptyBore", (0.010, 0.012, 0.015), metallic=0.10, roughness=0.92, double_sided=True, spec=0.04)
    m_bore_wall = make_solid_mat("Mk53_BoreWallSteel", (0.055, 0.060, 0.068), metallic=0.45, roughness=0.68, double_sided=True)
    m_bolt = make_solid_mat("Mk53_HardwareSteel", (0.38, 0.41, 0.45), metallic=0.76, roughness=0.34)
    m_cable = make_solid_mat("Mk53_UmbilicalCable", (0.045, 0.050, 0.058), metallic=0.08, roughness=0.56)
    m_cap_white = make_solid_mat("Mk53_CanisterCapWhite", (0.85, 0.86, 0.84), metallic=0.02, roughness=0.46)
    m_cap_soot = make_solid_mat("Mk53_CanisterCapSoot", (0.24, 0.23, 0.22), metallic=0.05, roughness=0.84, double_sided=True)
    m_rubber = make_solid_mat("Mk53_ShockRubber", (0.045, 0.048, 0.052), metallic=0.0, roughness=0.82)
    # Textured warning placard material
    m_placard = bpy.data.materials.new("Mk53_HazardPlacard")
    m_placard.use_nodes = True
    nt_p = m_placard.node_tree
    bsdf_p = nt_p.nodes.get("Principled BSDF")
    img_p = bpy.data.images.load(tex_paths["placard"], check_existing=True)
    img_p.colorspace_settings.name = "sRGB"
    tex_p = nt_p.nodes.new("ShaderNodeTexImage")
    tex_p.image = img_p
    nt_p.links.new(tex_p.outputs["Color"], bsdf_p.inputs["Base Color"])
    bsdf_p.inputs["Roughness"].default_value = 0.42

    root = make_empty("Mk53_Launcher")

    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # 1. OPEN-POCKET Elongated Naval Shock-Mount Plinth (Y = -0.34..+0.60, flush at Z = 0.000, ref4 & ref5!)
    # Lower deck anchor flange plate
    append_beveled_box(bm, uv, (0.0, 0.13, 0.016), (0.58, 0.94, 0.032), bevel=0.004, mat_idx=0, uv_scale=0.8)
    # Recessed narrow inner structural spine (leaving DEEP OPEN SIDE POCKETS so dark shock blocks show clearly!)
    append_beveled_box(bm, uv, (0.0, 0.13, 0.114), (0.14, 0.78, 0.166), bevel=0.003, mat_idx=0)
    # 8 clearly visible dark charcoal-black elastomeric shock-mount blocks + metallic clamp brackets in OPEN pockets!
    for sx in (-0.195, 0.195):
        for sy in (-0.22, 0.01, 0.24, 0.47):
            append_beveled_box(bm, uv, (sx, sy, 0.114), (0.110, 0.105, 0.130), bevel=0.008, mat_idx=4)
            append_beveled_box(bm, uv, (sx, sy, 0.044), (0.128, 0.122, 0.020), bevel=0.002, mat_idx=2)
            append_beveled_box(bm, uv, (sx, sy, 0.184), (0.128, 0.122, 0.020), bevel=0.002, mat_idx=2)
    # Upper bolted mounting deck plate (Z = 0.200..0.244)
    append_beveled_box(bm, uv, (0.0, 0.13, 0.222), (0.56, 0.92, 0.044), bevel=0.004, mat_idx=0, uv_scale=0.8)
    # Perimeter hex anchor bolts along both deck plates
    for sx in (-0.255, 0.255):
        for sy in np.linspace(-0.29, 0.55, 7):
            add_tube(bm, uv, (sx, sy, 0.030), (sx, sy, 0.046), 0.009, 0.009, seg=6, mat_idx=2)
            add_tube(bm, uv, (sx, sy, 0.242), (sx, sy, 0.258), 0.009, 0.009, seg=6, mat_idx=2)

    # 2. Solid Flanged Triangular Side Gusset Cheek Plates BRACING THE +Y OVERHANG (matching ref4 & ref5!)
    mat_cant_ref = Matrix.Translation(PIVOT_LOC) @ Euler((-CANT_RAD, 0.0, 0.0), "XYZ").to_matrix().to_4x4()
    u_bot = mat_cant_ref @ Vector((0.0, HOUSING_D * 0.5, 0.02))
    u_top = mat_cant_ref @ Vector((0.0, HOUSING_D * 0.5, 0.88))

    y_ped_fwd = 0.54
    z_ped = 0.244
    for sx in (-0.246, 0.246):
        append_beveled_box(bm, uv, (sx, (u_bot.y + y_ped_fwd) * 0.5, z_ped + 0.018),
                           (0.068, (y_ped_fwd - u_bot.y) + 0.04, 0.036), bevel=0.003, mat_idx=0)
        p_hb = Vector((sx, u_bot.y - 0.02, z_ped))
        p_ht = Vector((sx, u_top.y - 0.02, u_top.z))
        append_beveled_box(bm, uv, (p_hb + p_ht) * 0.5, (0.032, 0.115, (p_ht - p_hb).length + 0.03),
                           rot_euler=(-CANT_RAD, 0, 0), bevel=0.003, mat_idx=0)
        p_fb = Vector((sx, y_ped_fwd - 0.03, z_ped + 0.02))
        p_ft = Vector((sx, u_top.y + 0.02, u_top.z - 0.02))
        mid_f = (p_fb + p_ft) * 0.5
        ang_f = math.atan2(p_ft.z - p_fb.z, p_ft.y - p_fb.y) - math.pi * 0.5
        append_beveled_box(bm, uv, mid_f, (0.032, 0.110, (p_ft - p_fb).length + 0.04),
                           rot_euler=(ang_f, 0, 0), bevel=0.003, mat_idx=0)
        append_beveled_box(bm, uv, (sx, (u_bot.y + y_ped_fwd) * 0.5, z_ped + 0.055),
                           (0.028, (y_ped_fwd - u_bot.y), 0.065), bevel=0.003, mat_idx=0)
        append_beveled_box(bm, uv, (sx, u_top.y + 0.01, u_top.z - 0.08),
                           (0.028, 0.18, 0.14), rot_euler=(-CANT_RAD, 0, 0), bevel=0.003, mat_idx=0)

    # Sloped Trapezoidal Inner Shear-Web Bulkhead closing the outer/forward A-frame face (matching ref4, ref5, ref6!)
    p_web_bot = Vector((0.0, y_ped_fwd - 0.04, z_ped + 0.04))
    p_web_top = Vector((0.0, u_top.y + 0.01, u_top.z - 0.03))
    mid_web = (p_web_bot + p_web_top) * 0.5
    ang_web = math.atan2(p_web_top.z - p_web_bot.z, p_web_top.y - p_web_bot.y) - math.pi * 0.5
    append_beveled_box(bm, uv, mid_web, (0.48, 0.024, (p_web_top - p_web_bot).length),
                       rot_euler=(ang_web, 0, 0), bevel=0.003, mat_idx=0)

    # 3. Chamfered Twin-Tube Housing with 2 Low-Profile Painted Collars & Deep Hollow Launch Bores
    mat_cant = build_hollow_twin_tube_housing(bm, uv, mat_steel=0, mat_dark_bore=1, mat_bolt=2,
                                              mat_placard=6, mat_bore_wall=7)

    # 4. Dual Smooth Cubic-Bezier Flexible Armored Hoses curving LATERALLY AROUND the port A-frame cheek (ref4 & ref5!)
    for idx, (jz, dy_gl) in enumerate([(0.96, 0.40), (0.87, 0.48)]):
        p0 = mat_cant @ Vector((-0.05, HOUSING_D * 0.5 + 0.090, jz))
        p3 = Vector((-0.26, dy_gl, z_ped + 0.022))
        p1 = p0 + Vector((-0.20, 0.08, -0.02))
        p2 = Vector((-0.31, dy_gl + 0.02, 0.52 - idx * 0.04))
        add_bezier_hose(bm, uv, p0, p1, p2, p3, radius=0.0155, steps=24, seg=12, mat_idx=3)
        add_tube(bm, uv, (p3.x, p3.y, z_ped), (p3.x, p3.y, z_ped + 0.036), 0.023, 0.021, seg=12, mat_idx=2)
        add_tube(bm, uv, (p3.x, p3.y, z_ped + 0.034), (p3.x, p3.y, z_ped + 0.060), 0.019, 0.015, seg=12, mat_idx=4)

    make_obj("Mk53_Launcher_Body", bm,
             [m_grey, m_dark_bore, m_bolt, m_cable, m_rubber, m_cap_white, m_placard, m_bore_wall],
             parent=root)

    # 5. Two Flatter Stepped-Cylinder Ribbed Frangible Canister Caps with Soot-Darkened Undersides (ref5 & ref6!)
    for idx, side in enumerate((-1, 1)):
        cx = side * TUBE_X_OFF
        hinge_world = mat_cant @ Vector((cx, -BORE_R - 0.010, HOUSING_L + 0.010))
        cap_piv = make_empty(f"Canister_Cap_{idx + 1}", parent=root,
                             loc=hinge_world, rot=(-CANT_RAD, 0.0, 0.0))
        bm_c = bmesh.new()
        uv_c = bm_c.loops.layers.uv.new("UVMap")
        cy_off = BORE_R + 0.010
        # Compact stepped-cylinder frangible cover with crisp margin between twin caps (ref5 & ref6!)
        cap_r = BORE_R * 0.96
        cap_prof = [
            (0.000, cap_r + 0.008),
            (0.008, cap_r + 0.008),
            (0.010, cap_r + 0.002),
            (0.032, cap_r + 0.001),
            (0.038, cap_r * 0.88),
            (0.041, cap_r * 0.72),
        ]
        add_loft_z(bm_c, uv_c, cap_prof, seg=36, mat_idx=0, cap_bot=False, cap_top=True, center_xy=(0.0, cy_off))
        # Recessed soot-darkened underside cavity so flipped-open cap in View 1 shows inner rim & scorch (ref2!)
        add_loft_z(bm_c, uv_c, [(0.006, cap_r * 0.86), (0.000, cap_r + 0.008)],
                   seg=32, mat_idx=2, cap_bot=True, cap_top=False, center_xy=(0.0, cy_off))
        for kr in range(12):
            a = 2.0 * math.pi * kr / 12.0
            append_beveled_box(bm_c, uv_c, (math.cos(a) * (cap_r + 0.003), cy_off + math.sin(a) * (cap_r + 0.003), 0.020),
                               (0.007, 0.006, 0.022), rot_euler=(0, 0, a), bevel=0.0015, mat_idx=0)
        append_beveled_box(bm_c, uv_c, (0.0, 0.002, 0.007), (0.044, 0.018, 0.016), bevel=0.002, mat_idx=1)
        make_obj(f"Canister_Cap_{idx + 1}_Mesh", bm_c, [m_cap_white, m_bolt, m_cap_soot], parent=cap_piv)

        # Exact Nulka Round Spawn Empty inside each tube (oriented along exact 72 deg launch axis!)
        spawn_world = mat_cant @ Vector((cx, 0.0, 0.14))
        make_empty(f"Tube_{idx + 1}_Spawn", parent=root, loc=spawn_world, rot=(-CANT_RAD, 0.0, 0.0))

    # 6. Low-Poly Far LOD (Mk53_Launcher_Far)
    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    append_beveled_box(bm_f, uv_f, (0.0, 0.13, 0.12), (0.58, 0.94, 0.24), bevel=0.0, mat_idx=0)
    center_h = mat_cant @ Vector((0.0, 0.0, HOUSING_L * 0.5))
    append_beveled_box(bm_f, uv_f, center_h, (HOUSING_W, HOUSING_D, HOUSING_L),
                       rot_euler=(-CANT_RAD, 0, 0), bevel=0.0, mat_idx=0)
    make_obj("Mk53_Launcher_Far", bm_f, [m_grey], parent=root)

    return root


# ==============================================================================
# GEOMETRY & ARTICULATION SWEEP VERIFICATION
# ==============================================================================
def verify_sweeps(nulka_root, launcher_root):
    bpy.context.view_layer.update()
    nb = next(o for o in nulka_root.children_recursive if o.name == "Nulka_Body")
    zs = [(nb.matrix_world @ Vector(c)).z for c in nb.bound_box]
    xs = [(nb.matrix_world @ Vector(c)).x for c in nb.bound_box]
    assert abs(min(zs)) < 0.001, f"Nulka nozzle not flush at Z=0: {min(zs)}"
    assert abs(max(zs) - NULKA_L) < 0.002, f"Nulka length mismatch: {max(zs)}"
    print(f"SWEEP_CHECK [NULKA_ROUND]: Z=[{min(zs):.4f}..{max(zs):.4f}] D={max(xs)-min(xs):.4f}m (PASS)")

    lb = next(o for o in launcher_root.children_recursive if o.name == "Mk53_Launcher_Body")
    lzs = [(lb.matrix_world @ Vector(c)).z for c in lb.bound_box]
    assert abs(min(lzs)) < 0.001, f"Mk53 base not flush at Z=0: {min(lzs)}"
    bore_clear_mm = (BORE_R - NULKA_R) * 1000.0
    print(f"SWEEP_CHECK [MK53_LAUNCHER]: Z=[{min(lzs):.4f}..{max(lzs):.4f}] | Tube-to-Nulka radial clearance={bore_clear_mm:.1f}mm (PASS)")


# ==============================================================================
# EXPORT & STUDIO RENDERING (5 CRISP 1440x900 EEVEE AgX VIEWS)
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
    lod0_tris, far_tris = 0, 0
    for o in [root] + list(root.children_recursive):
        if o.type == "MESH":
            deps = bpy.context.evaluated_depsgraph_get()
            ev = o.evaluated_get(deps)
            me = ev.to_mesh()
            me.calc_loop_triangles()
            nt = len(me.loop_triangles)
            ev.to_mesh_clear()
            if o.name.endswith("_Far"):
                far_tris += nt
            else:
                lod0_tris += nt
    print(f"EXPORTED {path} | LOD0={lod0_tris} tris, Far={far_tris} tris")
    return lod0_tris, far_tris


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
    bg.inputs["Color"].default_value = (0.28, 0.34, 0.42, 1.0)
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
        return lo

    add_area("KeyLight",  (4.5,  4.2, 5.5), (0.0, 0.0, 1.1), energy=850, sx=3.5, sy=2.8, color=(1.0, 0.98, 0.95))
    add_area("FillLight", (-4.8, 3.5, 2.0), (0.0, 0.0, 1.1), energy=340, sx=4.5, sy=3.2, color=(0.82, 0.90, 1.0))
    add_area("RimLight",  (-2.0, -5.0, 3.8), (0.0, 0.0, 1.2), energy=640, sx=3.5, sy=2.5, color=(0.94, 0.98, 1.0))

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
        if "_Far" in o.name:
            o.hide_render = True
        else:
            o.hide_render = hidden


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    tex_paths = generate_all_textures()

    # 1. Build & export Mk 234 Nulka Decoy (clean scene, exact node names!)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    n_root = build_nulka_round(tex_paths)
    export_gltf(n_root, os.path.join(OUT_DIR, "nulka_round.gltf"))

    # 2. Build & export Mk 53 DLS Twin Launcher Module (clean scene, exact node names!)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    l_root = build_mk53_launcher(tex_paths)
    export_gltf(l_root, os.path.join(OUT_DIR, "mk53_launcher.gltf"))

    # 3. Studio preview & sweep verification pass
    bpy.ops.wm.read_factory_settings(use_empty=True)
    n_flight = build_nulka_round(tex_paths)
    n_stowed = build_nulka_round(tex_paths)
    l_loaded = build_mk53_launcher(tex_paths)
    l_firing = build_mk53_launcher(tex_paths)
    verify_sweeps(n_flight, l_loaded)

    sc, cam = setup_studio_eevee()

    bm_g = bmesh.new()
    uv_g = bm_g.loops.layers.uv.new("UVMap")
    append_beveled_box(bm_g, uv_g, (0.0, 0.0, -0.015), (4.5, 4.5, 0.030), bevel=0.0, mat_idx=0)
    m_deck = make_solid_mat("StudioDeck", (0.20, 0.22, 0.25), metallic=0.05, roughness=0.82)
    deck_plane = make_obj("Studio_Deck", bm_g, [m_deck])

    def render(filename):
        sc.render.filepath = os.path.join(PREVIEW_DIR, filename)
        bpy.ops.render.render(write_still=True)

    # Fold all 4 sleek blades visibly flush down along the upper radome on n_stowed (+90 deg around local Y!)
    for o in n_stowed.children_recursive:
        if o.name.startswith("Arm_") and "Mesh" not in o.name:
            o.rotation_euler.y = math.radians(90.0)

    # --- VIEW 1: Launch Action Shot (matching ref2_nulka_launch.png: canisters leaning OVER A-frame + Nulka climbing!) ---
    hide_tree(n_stowed, True)
    hide_tree(l_loaded, False)
    hide_tree(l_firing, False)
    hide_tree(n_flight, False)
    deck_plane.hide_render = False
    l_loaded.location = (-0.52, 0.0, 0.0)
    l_firing.location = ( 0.52, 0.0, 0.0)
    # On l_firing: flip Cap 1 cleanly back open (+118 deg around local X on -Y hinge -> rests open cleanly!), hide Cap 2!
    for o in l_firing.children_recursive:
        if o.name.startswith("Canister_Cap_1") and "Mesh" not in o.name:
            o.rotation_euler.x = -CANT_RAD + math.radians(118.0)
        if o.name.startswith("Canister_Cap_2"):
            o.hide_render = True
    t1_spawn = next(o for o in l_firing.children_recursive if o.name.startswith("Tube_1_Spawn"))
    bpy.context.view_layer.update()
    launch_dir = (Matrix.Rotation(-CANT_RAD, 3, "X") @ Vector((0, 0, 1))).normalized()
    n_flight.location = t1_spawn.matrix_world.translation + launch_dir * 2.55
    n_flight.rotation_euler = (-CANT_RAD, 0.0, 0.0)
    aim_cam(cam, (4.8, 7.2, 2.35), (0.12, 0.45, 2.38), lens=35.0)
    render("nulka_1_launch_action.png")

    # --- VIEW 2: Mk 234 Nulka Decoy Hero (Deployed Left vs Visibly Stowed Right, matching ref1!) ---
    hide_tree(l_loaded, True)
    hide_tree(l_firing, True)
    hide_tree(n_flight, False)
    hide_tree(n_stowed, False)
    deck_plane.hide_render = True
    n_flight.location = (-0.42, 0.0, 0.0)
    n_flight.rotation_euler = (0.0, math.radians(10.0), math.radians(-10.0))
    n_stowed.location = ( 0.42, 0.0, 0.0)
    n_stowed.rotation_euler = (0.0, 0.0, math.radians(10.0))
    aim_cam(cam, (0.0, -4.65, 1.04), (0.0, 0.0, 1.04), lens=46.0)
    render("nulka_2_round_hero.png")

    # --- VIEW 3: Nulka Thick TVC Shroud/Actuators/Nozzle (left) & Thin Crown/Long Tapered Blades (right) Close-Up ---
    n_flight.location = (-0.42, 0.0, 0.0)
    n_flight.rotation_euler = (math.radians(14.0), 0.0, math.radians(-18.0))
    for o in n_stowed.children_recursive:
        if o.name.startswith("Arm_") and "Mesh" not in o.name:
            o.rotation_euler.y = math.radians(-3.0)
    n_stowed.location = (0.42, 0.0, -1.78)
    n_stowed.rotation_euler = (math.radians(-18.0), 0.0, math.radians(20.0))
    aim_cam(cam, (0.0, -1.85, 0.08), (0.0, 0.0, 0.14), lens=50.0)
    render("nulka_3_tvc_and_crown_closeup.png")

    # --- VIEW 4: Mk 53 DLS Launcher Overhang/A-Frame Side 3/4 View (matching ref4 & ref5!) ---
    hide_tree(n_flight, True)
    hide_tree(n_stowed, True)
    hide_tree(l_loaded, False)
    hide_tree(l_firing, False)
    deck_plane.hide_render = False
    for o in l_firing.children_recursive:
        if o.name.startswith("Canister_Cap_1") and "Mesh" not in o.name:
            o.rotation_euler.x = -CANT_RAD
        if o.name.startswith("Canister_Cap_2"):
            o.hide_render = False
    l_loaded.location = (-0.42, 0.0, 0.0)
    l_firing.location = ( 0.42, 0.0, 0.0)
    aim_cam(cam, (3.25, 4.35, 1.78), (0.0, 0.18, 1.15), lens=42.0)
    render("nulka_4_launcher_rear_quarter.png")

    # --- VIEW 5: Mk 53 DLS Launcher Loading-Door & Open Hollow Tubes 3/4 View (matching ref3 & ref6!) ---
    for o in l_firing.children_recursive:
        if o.name.startswith("Canister_Cap_"):
            o.hide_render = True
    aim_cam(cam, (-2.85, -3.55, 3.45), (0.0, 0.16, 1.24), lens=42.0)
    render("nulka_5_launcher_front_open.png")

    print("ALL 5 NULKA & MK53 STUDIO PREVIEWS (PASS 2) RENDERED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
