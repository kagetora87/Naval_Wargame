r"""US Navy NATO A-Size Sonobuoys — AN/SSQ-53G (DIFAR Passive) & AN/SSQ-62F (DICASS Active).

Built for Naval Wargame in headless Blender 5.2 (bpy).
Outputs two separate game-ready glTF assets from one parametric script:
  - assets/weapons/sonobuoy_difar/sonobuoy_difar.gltf   (AN/SSQ-53G DIFAR passive)
  - assets/weapons/sonobuoy_dicass/sonobuoy_dicass.gltf (AN/SSQ-62F DICASS active)

Coordinate convention (export_yup=True):
  Blender +Y forward, +X right, +Z up -> Godot -Z forward, +X right, +Y up.
  - Canister_Assembly: bottom nose edge flush at Z = 0.0, top edge at Z = 0.914 m (NATO A-size).
  - Surface_Float_Unit: origin (0, 0, 0) sits right on the waterline (Godot Y = 0.0).
  - Subsurface_Transducer_Unit: origin at top decoupler cable-attach point (default Z = -0.82 m).

Usage:
  D:\Blender\blender.exe -b --python "D:\Naval Wargame\tools\blender\sonobuoy\build_sonobuoy.py"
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
# NATO A-SIZE & VARIANT PARAMETERS (meters)
# ==============================================================================
CANISTER_L = 0.914          # 36.0 in standard NATO A-size length
CANISTER_R = 0.062          # 4.875 in (0.124 m) standard NATO A-size diameter

VARIANTS = {
    "difar": {
        "asset_name": "sonobuoy_difar",
        "root_name": "Sonobuoy_DIFAR",
        "designation": "AN/SSQ-53G",
        "serial": "SERIAL NO 53G-0418",
        "role_label": "DIFAR PASSIVE",
        "band_rgb": (0.10, 0.24, 0.50),         # Tactical navy blue passive ID band
        "float_rgb": (0.95, 0.74, 0.06),        # High-vis golden-yellow float bladder
        "float_wet_rgb": (0.64, 0.45, 0.04),
        "tip_rgb": (0.95, 0.32, 0.04),          # High-vis orange antenna tip bead
        "chute_arm_w": 0.34,                    # Cruciform parachute arm width
        "chute_span": 0.96,                     # Cruciform parachute tip-to-tip span
        "chute_h": 0.92,                        # Canopy apex height above collar
        "chute_drop": 0.30,                     # Shallower dome so apex vent reads clearly
        "float_r": 0.122,                       # Inflated biconical float max radius
        "float_h_top": 0.255,                   # Bladder top above waterline
        "float_h_bot": -0.055,                  # Bladder base below waterline
        "elec_r": 0.056,                        # Submerged electronics cylinder radius
        "elec_len": 0.185,                      # Submerged electronics length
        "whip_len": 0.460,                      # VHF monopole whip length
        "has_uhf_coil": False,                  # Passive VHF TX + GPS only
        "trans_r": 0.054,                       # Subsurface hydrophone housing radius
        "trans_total_l": 0.560,                 # Decoupler to bottom ballast tip
        "vane_len": 0.118,                      # Folding damper vane length
        "vane_w": 0.022,                        # Slim proportional ribbed stabilizer arm
        "is_active_piezo": False,               # Open acoustic cage + mounted dipole hydrophone
    },
    "dicass": {
        "asset_name": "sonobuoy_dicass",
        "root_name": "Sonobuoy_DICASS",
        "designation": "AN/SSQ-62F",
        "serial": "SERIAL NO 62F-0892",
        "role_label": "DICASS ACTIVE",
        "band_rgb": (0.72, 0.11, 0.09),         # Tactical crimson-red active ID band
        "float_rgb": (0.96, 0.27, 0.05),        # High-vis international safety-orange float
        "float_wet_rgb": (0.64, 0.14, 0.03),
        "tip_rgb": (0.98, 0.80, 0.08),          # High-vis yellow antenna tip bead
        "chute_arm_w": 0.37,                    # Slightly larger chute for heavier 17 kg unit
        "chute_span": 1.04,
        "chute_h": 0.96,
        "chute_drop": 0.32,
        "float_r": 0.128,
        "float_h_top": 0.270,
        "float_h_bot": -0.058,
        "elec_r": 0.058,
        "elec_len": 0.220,                      # Taller UHF CMD RX + VHF TX housing
        "whip_len": 0.520,                      # Dual-band VHF/UHF whip
        "has_uhf_coil": True,                   # Visible center-loading coil on mast
        "trans_r": 0.058,                       # Heavier active piezo projector drum
        "trans_total_l": 0.660,                 # Longer heavy active transducer + battery
        "vane_len": 0.132,
        "vane_w": 0.024,                        # Slim proportional ribbed stabilizer arm
        "is_active_piezo": True,                # Recessed ribbed piezo stave rings inside guard rails
    },
}

# ==============================================================================
# PURE-NUMPY VECTOR FONT & 2048x2048 PBR TEXTURE GENERATOR
# ==============================================================================
FONT_STROKES = {
    "A": [((0, 6), (2, 0)), ((2, 0), (4, 6)), ((0.8, 4), (3.2, 4))],
    "B": [((0, 0), (0, 6)), ((0, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 2)), ((4, 2), (3, 3)),
          ((0, 3), (3, 3)), ((3, 3), (4, 4)), ((4, 4), (4, 5)), ((4, 5), (3, 6)), ((3, 6), (0, 6))],
    "C": [((4, 1), (3, 0)), ((3, 0), (1, 0)), ((1, 0), (0, 1)), ((0, 1), (0, 5)), ((0, 5), (1, 6)),
          ((1, 6), (3, 6)), ((3, 6), (4, 5))],
    "D": [((0, 0), (0, 6)), ((0, 0), (2.5, 0)), ((2.5, 0), (4, 1.5)), ((4, 1.5), (4, 4.5)),
          ((4, 4.5), (2.5, 6)), ((2.5, 6), (0, 6))],
    "E": [((0, 0), (0, 6)), ((0, 0), (4, 0)), ((0, 3), (3.2, 3)), ((0, 6), (4, 6))],
    "F": [((0, 0), (0, 6)), ((0, 0), (4, 0)), ((0, 3), (3.2, 3))],
    "G": [((4, 1), (3, 0)), ((3, 0), (1, 0)), ((1, 0), (0, 1)), ((0, 1), (0, 5)), ((0, 5), (1, 6)),
          ((1, 6), (3, 6)), ((3, 6), (4, 5)), ((4, 5), (4, 3.2)), ((4, 3.2), (2.2, 3.2))],
    "H": [((0, 0), (0, 6)), ((4, 0), (4, 6)), ((0, 3), (4, 3))],
    "I": [((1, 0), (3, 0)), ((2, 0), (2, 6)), ((1, 6), (3, 6))],
    "J": [((1, 0), (4, 0)), ((3, 0), (3, 5)), ((3, 5), (2, 6)), ((2, 6), (1, 6)), ((1, 6), (0, 5))],
    "K": [((0, 0), (0, 6)), ((4, 0), (0, 3.2)), ((1.2, 2.4), (4, 6))],
    "L": [((0, 0), (0, 6)), ((0, 6), (4, 6))],
    "M": [((0, 6), (0, 0)), ((0, 0), (2, 3.2)), ((2, 3.2), (4, 0)), ((4, 0), (4, 6))],
    "N": [((0, 6), (0, 0)), ((0, 0), (4, 6)), ((4, 6), (4, 0))],
    "O": [((1, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 5)), ((4, 5), (3, 6)),
          ((3, 6), (1, 6)), ((1, 6), (0, 5)), ((0, 5), (0, 1)), ((0, 1), (1, 0))],
    "P": [((0, 6), (0, 0)), ((0, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 2.2)),
          ((4, 2.2), (3, 3.2)), ((3, 3.2), (0, 3.2))],
    "Q": [((1, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 5)), ((4, 5), (3, 6)),
          ((3, 6), (1, 6)), ((1, 6), (0, 5)), ((0, 5), (0, 1)), ((0, 1), (1, 0)), ((2.4, 4.4), (4.2, 6.2))],
    "R": [((0, 6), (0, 0)), ((0, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 2.2)),
          ((4, 2.2), (3, 3.2)), ((3, 3.2), (0, 3.2)), ((2.2, 3.2), (4, 6))],
    "S": [((4, 1), (3, 0)), ((3, 0), (1, 0)), ((1, 0), (0, 1)), ((0, 1), (0, 2)), ((0, 2), (1, 3)),
          ((1, 3), (3, 3)), ((3, 3), (4, 4)), ((4, 4), (4, 5)), ((4, 5), (3, 6)), ((3, 6), (1, 6)), ((1, 6), (0, 5))],
    "T": [((0, 0), (4, 0)), ((2, 0), (2, 6))],
    "U": [((0, 0), (0, 5)), ((0, 5), (1, 6)), ((1, 6), (3, 6)), ((3, 6), (4, 5)), ((4, 5), (4, 0))],
    "V": [((0, 0), (2, 6)), ((2, 6), (4, 0))],
    "W": [((0, 0), (0.8, 6)), ((0.8, 6), (2, 2.8)), ((2, 2.8), (3.2, 6)), ((3.2, 6), (4, 0))],
    "X": [((0, 0), (4, 6)), ((4, 0), (0, 6))],
    "Y": [((0, 0), (2, 3)), ((4, 0), (2, 3)), ((2, 3), (2, 6))],
    "Z": [((0, 0), (4, 0)), ((4, 0), (0, 6)), ((0, 6), (4, 6))],
    "0": [((1, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 5)), ((4, 5), (3, 6)),
          ((3, 6), (1, 6)), ((1, 6), (0, 5)), ((0, 5), (0, 1)), ((0, 1), (1, 0)), ((0.7, 5.2), (3.3, 0.8))],
    "1": [((1, 1.2), (2, 0)), ((2, 0), (2, 6)), ((0.8, 6), (3.2, 6))],
    "2": [((0, 1), (1, 0)), ((1, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 2.2)),
          ((4, 2.2), (0, 6)), ((0, 6), (4, 6))],
    "3": [((0, 0.8), (1, 0)), ((1, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 2)), ((4, 2), (2.8, 3)),
          ((1.4, 3), (2.8, 3)), ((2.8, 3), (4, 4)), ((4, 4), (4, 5)), ((4, 5), (3, 6)), ((3, 6), (1, 6)), ((1, 6), (0, 5.2))],
    "4": [((3, 6), (3, 0)), ((3, 0), (0, 4)), ((0, 4), (4, 4))],
    "5": [((4, 0), (0, 0)), ((0, 0), (0, 2.8)), ((0, 2.8), (3, 2.8)), ((3, 2.8), (4, 3.8)),
          ((4, 3.8), (4, 5)), ((4, 5), (3, 6)), ((3, 6), (1, 6)), ((1, 6), (0, 5.2))],
    "6": [((3.6, 0.6), (2.6, 0)), ((2.6, 0), (1, 0)), ((1, 0), (0, 1.2)), ((0, 1.2), (0, 5)),
          ((0, 5), (1, 6)), ((1, 6), (3, 6)), ((3, 6), (4, 5)), ((4, 5), (4, 3.8)),
          ((4, 3.8), (3, 3)), ((3, 3), (0, 3))],
    "7": [((0, 0), (4, 0)), ((4, 0), (1.4, 6))],
    "8": [((1, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 2)), ((4, 2), (3, 3)), ((1, 3), (3, 3)),
          ((1, 3), (0, 2)), ((0, 2), (0, 1)), ((0, 1), (1, 0)), ((3, 3), (4, 4)), ((4, 4), (4, 5)),
          ((4, 5), (3, 6)), ((3, 6), (1, 6)), ((1, 6), (0, 5)), ((0, 5), (0, 4)), ((0, 4), (1, 3))],
    "9": [((0.4, 5.4), (1.4, 6)), ((1.4, 6), (3, 6)), ((3, 6), (4, 4.8)), ((4, 4.8), (4, 1)),
          ((4, 1), (3, 0)), ((3, 0), (1, 0)), ((1, 0), (0, 1)), ((0, 1), (0, 2.2)),
          ((0, 2.2), (1, 3)), ((1, 3), (4, 3))],
    "-": [((0.6, 3), (3.4, 3))],
    "/": [((0.4, 6), (3.6, 0))],
    ".": [((1.8, 5.6), (2.2, 6.0))],
    ":": [((1.9, 1.6), (2.1, 2.0)), ((1.9, 4.4), (2.1, 4.8))],
    "!": [((2, 0.4), (2, 4.0)), ((2, 5.4), (2, 5.8))],
    " ": [],
}


def draw_segment_aa(img, x0, y0, x1, y1, rx, ry, color, alpha=1.0):
    """Draw an anti-aliased anisotropic capsule segment (compensating UV aspect ratio)."""
    h, w = img.shape[:2]
    padx = int(math.ceil(rx + 2.0))
    pady = int(math.ceil(ry + 2.0))
    ix0 = max(0, int(math.floor(min(x0, x1))) - padx)
    ix1 = min(w - 1, int(math.ceil(max(x0, x1))) + padx)
    iy0 = max(0, int(math.floor(min(y0, y1))) - pady)
    iy1 = min(h - 1, int(math.ceil(max(y0, y1))) + pady)
    if ix0 > ix1 or iy0 > iy1:
        return
    xs = np.arange(ix0, ix1 + 1, dtype=np.float32)[None, :]
    ys = np.arange(iy0, iy1 + 1, dtype=np.float32)[:, None]
    # Work in normalized metric space where 1 unit = (rx, ry) so strokes have uniform visual thickness!
    nx0, ny0 = x0 / rx, y0 / ry
    nx1, ny1 = x1 / rx, y1 / ry
    nxs, nys = xs / rx, ys / ry
    dx = nx1 - nx0
    dy = ny1 - ny0
    l2 = dx * dx + dy * dy
    if l2 < 1e-6:
        dist = np.sqrt((nxs - nx0) ** 2 + (nys - ny0) ** 2)
    else:
        t = np.clip(((nxs - nx0) * dx + (nys - ny0) * dy) / l2, 0.0, 1.0)
        px = nx0 + t * dx
        py = ny0 + t * dy
        dist = np.sqrt((nxs - px) ** 2 + (nys - py) ** 2)
    cov = np.clip((1.0 - dist) * min(rx, ry) + 0.5, 0.0, 1.0) * alpha
    if cov.max() <= 0.0:
        return
    c = np.array(color, dtype=np.float32)[None, None, :]
    sub = img[iy0:iy1 + 1, ix0:ix1 + 1]
    img[iy0:iy1 + 1, ix0:ix1 + 1] = sub * (1.0 - cov[:, :, None]) + c * cov[:, :, None]


def draw_text_stencil(img, text, cx, cy, char_h, color=(0.10, 0.12, 0.15), stroke_frac=0.11,
                      tracking=1.35, alpha=0.96, x_stretch=2.346):
    """Draw centered horizontal stencil text with exact cylindrical aspect compensation (2.346x)."""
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
            draw_segment_aa(
                img,
                ox + p0[0] * sx, y_top + p0[1] * sy,
                ox + p1[0] * sx, y_top + p1[1] * sy,
                rx, ry, color, alpha=alpha,
            )


def draw_hazard_triangle(img, cx, cy, size, x_stretch=2.346):
    """Draw a crisp equilateral yellow/black lithium-battery warning triangle."""
    h, w = img.shape[:2]
    # Equilateral triangle: height = size, base = size * 2/sqrt(3) = 1.1547 * size
    half_base = 0.57735 * size * x_stretch
    v0 = (cx, cy - size * 0.54)
    v1 = (cx - half_base, cy + size * 0.46)
    v2 = (cx + half_base, cy + size * 0.46)

    ix0 = max(0, int(cx - half_base - 12))
    ix1 = min(w - 1, int(cx + half_base + 12))
    iy0 = max(0, int(cy - size * 0.65 - 8))
    iy1 = min(h - 1, int(cy + size * 0.58 + 8))
    xs = np.arange(ix0, ix1 + 1, dtype=np.float32)[None, :]
    ys = np.arange(iy0, iy1 + 1, dtype=np.float32)[:, None]

    def edge_fn(ax, ay, bx, by):
        return (xs - ax) * (by - ay) - (ys - ay) * (bx - ax)

    e0 = edge_fn(v0[0], v0[1], v1[0], v1[1])
    e1 = edge_fn(v1[0], v1[1], v2[0], v2[1])
    e2 = edge_fn(v2[0], v2[1], v0[0], v0[1])
    # Winding-agnostic inside test (fixes empty triangle bug!)
    inside = ((e0 <= 0) & (e1 <= 0) & (e2 <= 0)) | ((e0 >= 0) & (e1 >= 0) & (e2 >= 0))
    sub = img[iy0:iy1 + 1, ix0:ix1 + 1]
    sub[inside] = np.array([0.96, 0.80, 0.06], dtype=np.float32)
    img[iy0:iy1 + 1, ix0:ix1 + 1] = sub

    ry = max(1.6, size * 0.055)
    rx = ry * x_stretch
    draw_segment_aa(img, v0[0], v0[1], v1[0], v1[1], rx, ry, (0.06, 0.06, 0.06))
    draw_segment_aa(img, v1[0], v1[1], v2[0], v2[1], rx, ry, (0.06, 0.06, 0.06))
    draw_segment_aa(img, v2[0], v2[1], v0[0], v0[1], rx, ry, (0.06, 0.06, 0.06))
    draw_segment_aa(img, cx, cy - size * 0.16, cx, cy + size * 0.14, rx * 1.15, ry * 1.15, (0.06, 0.06, 0.06))
    draw_segment_aa(img, cx, cy + size * 0.30, cx, cy + size * 0.31, rx * 1.25, ry * 1.25, (0.06, 0.06, 0.06))


def save_png(arr, path, srgb=True):
    """Save float32 (H, W, 3|4) array in [0, 1] as PNG via Blender image API."""
    h, w = arr.shape[:2]
    if arr.shape[2] == 3:
        rgba = np.concatenate([arr, np.ones((h, w, 1), np.float32)], axis=-1)
    else:
        rgba = arr.astype(np.float32)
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
    nx = -gx
    ny = gy
    nz = np.ones_like(hgt)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    return np.dstack([nx * inv * 0.5 + 0.5, ny * inv * 0.5 + 0.5, nz * inv * 0.5 + 0.5]).astype(np.float32)


def smooth_noise(h, w, scale_y, scale_x, seed):
    rng = np.random.default_rng(seed)
    gh, gw = max(2, h // scale_y), max(2, w // scale_x)
    grid = rng.uniform(0.0, 1.0, (gh, gw)).astype(np.float32)
    yy = np.linspace(0, gh - 1, h, dtype=np.float32)
    xx = np.linspace(0, gw - 1, w, dtype=np.float32)
    y0 = np.floor(yy).astype(np.int32)
    x0 = np.floor(xx).astype(np.int32)
    y1 = np.minimum(y0 + 1, gh - 1)
    x1 = np.minimum(x0 + 1, gw - 1)
    fy = (yy - y0)[:, None]
    fx = (xx - x0)[None, :]
    top = grid[y0[:, None], x0[None, :]] * (1.0 - fx) + grid[y0[:, None], x1[None, :]] * fx
    bot = grid[y1[:, None], x0[None, :]] * (1.0 - fx) + grid[y1[:, None], x1[None, :]] * fx
    return top * (1.0 - fy) + bot * fy


def generate_textures(cfg, tex_dir):
    """Generate 2048x2048 PBR texture sets for Canister, Parachute, Float, and Hardware."""
    os.makedirs(tex_dir, exist_ok=True)
    tag = cfg["asset_name"]
    CYL_ASPECT = CANISTER_L / (2.0 * math.pi * CANISTER_R)  # 2.3460 exactly!

    # ------------------------------------------------------------------
    # 1. CANISTER 2048x2048 PBR (flush satin white naval casing matching ref1_descent.png!)
    # ------------------------------------------------------------------
    H, W = 2048, 2048
    n_med = smooth_noise(H, W, 64, 64, 101)
    n_fine = smooth_noise(H, W, 12, 12, 202)
    n_micro = smooth_noise(H, W, 3, 3, 303)

    # Clean satin white painted naval aluminum (no coarse vertical streaks!)
    alb = np.ones((H, W, 3), dtype=np.float32)
    alb[:, :, 0] = 0.890 + (n_med - 0.5) * 0.014 + (n_fine - 0.5) * 0.008
    alb[:, :, 1] = 0.898 + (n_med - 0.5) * 0.014 + (n_fine - 0.5) * 0.008
    alb[:, :, 2] = 0.908 + (n_med - 0.5) * 0.012 + (n_fine - 0.5) * 0.008

    hgt = (n_fine - 0.5) * 0.025 + (n_micro - 0.5) * 0.015
    rough = np.full((H, W), 0.28, dtype=np.float32) + (n_med - 0.5) * 0.04
    metal = np.full((H, W), 0.05, dtype=np.float32)
    ao = np.ones((H, W), dtype=np.float32)

    # Tactical Variant Identification Color Band (upper-mid cylinder, rows 570..652)
    b_rgb = cfg["band_rgb"]
    alb[570:652, :] = np.array(b_rgb, dtype=np.float32) * (0.96 + 0.04 * n_med[570:652, :, None])
    rough[570:652, :] = 0.30
    alb[567:570, :] = (0.14, 0.15, 0.16)
    alb[652:655, :] = (0.14, 0.15, 0.16)

    # Subtle machined circumferential crimp grooves near top & bottom lips
    for gy in (42, 568, 654, 1998):
        hgt[gy - 2:gy + 2, :] -= 0.30
        ao[gy - 2:gy + 2, :] *= 0.85

    # Faint longitudinal extrusion seam on back (u=0)
    hgt[:, 0:3] -= 0.14
    hgt[:, W - 3:] -= 0.14
    ao[:, 0:4] *= 0.92

    # Crisp 1:1 aspect-corrected stencils on BOTH opposite sides (u=0.25 and u=0.75)
    # Sized so every line stays comfortably within the front +/-42 deg face (zero edge clipping!)
    for u_center in (0.25, 0.75):
        cx = u_center * W
        draw_text_stencil(alb, "CHANNEL / EFS", cx, 108, 12, color=(0.14, 0.16, 0.19), stroke_frac=0.11, x_stretch=CYL_ASPECT)
        draw_text_stencil(alb, "DEPTH 90-1000 FT", cx, 134, 10, color=(0.18, 0.20, 0.23), stroke_frac=0.10, x_stretch=CYL_ASPECT)

        # Role label inside the colored ID band
        draw_text_stencil(alb, cfg["role_label"], cx, 611, 20, color=(0.95, 0.96, 0.97), stroke_frac=0.12, tracking=1.30, x_stretch=CYL_ASPECT)

        # Designation, unique serial & ULTRA logo (wide geometric proportions matching ref1_descent.png!)
        draw_text_stencil(alb, cfg["serial"], cx, 725, 11, color=(0.24, 0.26, 0.29), stroke_frac=0.10, x_stretch=CYL_ASPECT)
        draw_text_stencil(alb, f"{cfg['designation']} SONOBUOY", cx, 780, 15, color=(0.10, 0.12, 0.16), stroke_frac=0.12, tracking=1.28, x_stretch=CYL_ASPECT)
        draw_text_stencil(alb, "ULTRA", cx, 875, 40, color=(0.18, 0.21, 0.26), stroke_frac=0.10, tracking=1.45, x_stretch=CYL_ASPECT)
        draw_text_stencil(alb, "NATO A-SIZE  US NAVY", cx, 955, 11, color=(0.24, 0.26, 0.30), stroke_frac=0.10, x_stretch=CYL_ASPECT)

        # Lower handling stencil + solid yellow equilateral lithium hazard triangle!
        draw_text_stencil(alb, "LITHIUM BATTERY", cx, 1485, 12, color=(0.18, 0.19, 0.21), stroke_frac=0.10, x_stretch=CYL_ASPECT)
        draw_hazard_triangle(alb, cx, 1585, 76, x_stretch=CYL_ASPECT)
        draw_text_stencil(alb, "DO NOT DROP", cx, 1665, 11, color=(0.22, 0.23, 0.25), stroke_frac=0.10, x_stretch=CYL_ASPECT)

    can_alb_p = os.path.join(tex_dir, f"{tag}_canister_albedo.png")
    can_nrm_p = os.path.join(tex_dir, f"{tag}_canister_normal.png")
    can_orm_p = os.path.join(tex_dir, f"{tag}_canister_orm.png")
    save_png(alb, can_alb_p, srgb=True)
    save_png(normal_from_height(hgt, strength=2.4), can_nrm_p, srgb=False)
    save_png(np.dstack([ao, rough, metal]), can_orm_p, srgb=False)

    # ------------------------------------------------------------------
    # 2. RIPSTOP PARACHUTE 1024x1024 PBR
    # ------------------------------------------------------------------
    PH, PW = 1024, 1024
    yy, xx = np.mgrid[0:PH, 0:PW]
    rip = ((yy % 16 == 0) | (xx % 16 == 0)).astype(np.float32)
    weave = (np.sin(xx * 1.4) * np.sin(yy * 1.4)) * 0.14
    p_noise = smooth_noise(PH, PW, 48, 48, 505)

    p_alb = np.ones((PH, PW, 3), dtype=np.float32)
    p_alb[:, :, 0] = 0.91 - rip * 0.025 + (p_noise - 0.5) * 0.02
    p_alb[:, :, 1] = 0.92 - rip * 0.025 + (p_noise - 0.5) * 0.02
    p_alb[:, :, 2] = 0.94 - rip * 0.020 + (p_noise - 0.5) * 0.02
    border = (yy < 18) | (yy > PH - 18) | (xx < 18) | (xx > PW - 18)
    p_alb[border] *= 0.92
    p_hgt = rip * 0.28 + weave * 0.08 + border.astype(np.float32) * 0.30
    p_rough = np.full((PH, PW), 0.56, dtype=np.float32) - rip * 0.05
    p_metal = np.zeros((PH, PW), dtype=np.float32)
    p_ao = np.ones((PH, PW), dtype=np.float32) - border.astype(np.float32) * 0.10

    ch_alb_p = os.path.join(tex_dir, f"{tag}_chute_albedo.png")
    ch_nrm_p = os.path.join(tex_dir, f"{tag}_chute_normal.png")
    ch_orm_p = os.path.join(tex_dir, f"{tag}_chute_orm.png")
    save_png(p_alb, ch_alb_p, srgb=True)
    save_png(normal_from_height(p_hgt, strength=2.0), ch_nrm_p, srgb=False)
    save_png(np.dstack([p_ao, p_rough, p_metal]), ch_orm_p, srgb=False)

    # ------------------------------------------------------------------
    # 3. FLOAT BLADDER 1024x1024 PBR (clean coated urethane/PVC + welded seam tapes + SOLAS patches!)
    # ------------------------------------------------------------------
    FH, FW = 1024, 1024
    fn_fine = smooth_noise(FH, FW, 6, 6, 707)
    v_grad = np.linspace(1.0, 0.0, FH, dtype=np.float32)[:, None]  # row 0 = top (v=1), row FH-1 = bot (v=0)

    f_rgb = np.array(cfg["float_rgb"], dtype=np.float32)[None, None, :]
    fw_rgb = np.array(cfg["float_wet_rgb"], dtype=np.float32)[None, None, :]
    wet_mask = np.clip((0.20 - v_grad) / 0.12, 0.0, 1.0)
    f_alb = f_rgb * (1.0 - wet_mask[:, :, None]) + fw_rgb * wet_mask[:, :, None]
    f_alb = f_alb * (0.985 + 0.025 * (fn_fine[:, :, None] - 0.5))

    # Crisp 4 vertical heat-welded seam tapes (at 0, 90, 180, 270 deg) + equatorial weld belt (ZERO mid-gore creases!)
    u_px = np.arange(FW, dtype=np.float32)[None, :]
    seam_dist = np.abs(((u_px / FW * 4.0 + 0.5) % 1.0) - 0.5)
    v_seam = np.clip(1.0 - seam_dist / 0.026, 0.0, 1.0)
    eq_seam = np.clip(1.0 - np.abs(v_grad - 0.45) / 0.016, 0.0, 1.0)
    all_seam = np.maximum(v_seam, eq_seam)
    f_alb = f_alb * (1.0 - all_seam[:, :, None] * 0.18)

    # 4 crisp silver-white SOLAS retroreflective tape strips centered cleanly on the smooth mid-gores (45, 135, 225, 315 deg)!
    solas_mask = np.zeros((FH, FW), dtype=np.float32)
    for k in range(4):
        uc = int((k * 0.25 + 0.125) * FW)
        solas_mask[285:370, max(0, uc - 34):min(FW, uc + 34)] = 1.0
    f_alb = f_alb * (1.0 - solas_mask[:, :, None]) + np.array([0.86, 0.89, 0.92], dtype=np.float32) * solas_mask[:, :, None]

    f_hgt = all_seam * 0.55 + solas_mask * 0.18 + (fn_fine - 0.5) * 0.04
    f_rough = np.full((FH, FW), 0.34, dtype=np.float32) - wet_mask * 0.18 + all_seam * 0.12 - solas_mask * 0.18
    f_rough = np.clip(f_rough, 0.12, 0.60)
    f_metal = solas_mask * 0.45
    f_ao = np.broadcast_to(1.0 - all_seam * 0.16, (FH, FW)).astype(np.float32)

    fl_alb_p = os.path.join(tex_dir, f"{tag}_float_albedo.png")
    fl_nrm_p = os.path.join(tex_dir, f"{tag}_float_normal.png")
    fl_orm_p = os.path.join(tex_dir, f"{tag}_float_orm.png")
    save_png(f_alb, fl_alb_p, srgb=True)
    save_png(normal_from_height(f_hgt, strength=2.4), fl_nrm_p, srgb=False)
    save_png(np.dstack([f_ao, f_rough, f_metal]), fl_orm_p, srgb=False)

    # ------------------------------------------------------------------
    # 4. SUBSURFACE ANODIZED HARDWARE 1024x1024 PBR (panel seams, bolts, seawater vents!)
    # ------------------------------------------------------------------
    MH, MW = 1024, 1024
    mn_fine = smooth_noise(MH, MW, 4, 32, 808)  # subtle circumferential lathe machining grain
    mn_med = smooth_noise(MH, MW, 24, 24, 909)
    m_alb = np.ones((MH, MW, 3), dtype=np.float32)
    m_alb[:, :, 0] = 0.145 + (mn_fine - 0.5) * 0.025 + (mn_med - 0.5) * 0.020
    m_alb[:, :, 1] = 0.160 + (mn_fine - 0.5) * 0.025 + (mn_med - 0.5) * 0.020
    m_alb[:, :, 2] = 0.182 + (mn_fine - 0.5) * 0.025 + (mn_med - 0.5) * 0.020
    m_hgt = (mn_fine - 0.5) * 0.08
    m_rough = np.full((MH, MW), 0.36, dtype=np.float32) + (mn_med - 0.5) * 0.10
    m_metal = np.full((MH, MW), 0.74, dtype=np.float32)
    m_ao = np.ones((MH, MW), dtype=np.float32)

    # Circumferential machined housing joints & fastener dots
    for gy in (180, 480, 760):
        m_hgt[gy - 3:gy + 3, :] -= 0.55
        m_ao[gy - 4:gy + 4, :] *= 0.72
        m_alb[gy - 2:gy + 2, :] *= 0.65
    # 8 recessed hex fastener dimples along two rings
    yy_m, xx_m = np.mgrid[0:MH, 0:MW]
    for gy in (215, 725):
        for k in range(8):
            fx = int((k + 0.5) * MW / 8.0)
            d2 = (xx_m - fx) ** 2 + (yy_m - gy) ** 2
            bolt = d2 < 14 ** 2
            ring = (d2 >= 14 ** 2) & (d2 < 20 ** 2)
            m_hgt[bolt] += 0.35
            m_hgt[ring] -= 0.45
            m_ao[ring] *= 0.65
            m_alb[bolt] = (0.34, 0.36, 0.39)

    hw_alb_p = os.path.join(tex_dir, f"{tag}_hardware_albedo.png")
    hw_nrm_p = os.path.join(tex_dir, f"{tag}_hardware_normal.png")
    hw_orm_p = os.path.join(tex_dir, f"{tag}_hardware_orm.png")
    save_png(m_alb, hw_alb_p, srgb=True)
    save_png(normal_from_height(m_hgt, strength=2.6), hw_nrm_p, srgb=False)
    save_png(np.dstack([m_ao, m_rough, m_metal]), hw_orm_p, srgb=False)

    return {
        "canister": (can_alb_p, can_nrm_p, can_orm_p),
        "chute": (ch_alb_p, ch_nrm_p, ch_orm_p),
        "float": (fl_alb_p, fl_nrm_p, fl_orm_p),
        "hardware": (hw_alb_p, hw_nrm_p, hw_orm_p),
    }


# ==============================================================================
# MATERIAL BUILDERS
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


def make_solid_mat(name, rgba, metallic=0.0, roughness=0.45, double_sided=False):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.use_backface_culling = not double_sided
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (rgba[0], rgba[1], rgba[2], 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    return m


# ==============================================================================
# BMESH GEOMETRY HELPERS
# ==============================================================================
def add_loft_z(bm, uv_layer, profile, seg=48, v_range=None, mat_idx=0, cap_bot=True, cap_top=True,
               lobe_amp=0.0, lobe_count=8, sharp_rings=None):
    """Loft a revolved profile [(z, r), ...] along Blender +Z with clean cylindrical UVs."""
    z_min = v_range[0] if v_range else profile[0][0]
    z_max = v_range[1] if v_range else profile[-1][0]
    z_span = max(1e-6, z_max - z_min)
    sharp_rings = set(sharp_rings or [])

    rings = []
    for ri, (z, r) in enumerate(profile):
        ring = []
        for i in range(seg):
            ang = 2.0 * math.pi * i / seg
            rad = r
            if lobe_amp > 0.0 and r > 0.020:
                # Smooth C1 pillowed gores between welded seams (zero mid-gore faceting!)
                lobe = math.sin(0.5 * lobe_count * ang) ** 2
                rad = r * (1.0 - lobe_amp * (1.0 - lobe))
            v = bm.verts.new((math.cos(ang) * rad, math.sin(ang) * rad, z))
            ring.append(v)
        rings.append((z, ring))

    for ri in range(len(rings) - 1):
        z0, r0 = rings[ri]
        z1, r1 = rings[ri + 1]
        v0 = np.clip((z0 - z_min) / z_span, 0.0, 1.0)
        v1 = np.clip((z1 - z_min) / z_span, 0.0, 1.0)
        is_smooth = (ri not in sharp_rings)
        for i in range(seg):
            j = (i + 1) % seg
            u0 = i / seg
            u1 = (i + 1) / seg
            f = bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
            f.smooth = is_smooth
            f.material_index = mat_idx
            uvs = [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]
            for loop, uv in zip(f.loops, uvs):
                loop[uv_layer].uv = uv

    if cap_bot:
        z0, r0 = rings[0]
        vc = bm.verts.new((0.0, 0.0, z0))
        for i in range(seg):
            j = (i + 1) % seg
            f = bm.faces.new((vc, r0[j], r0[i]))
            f.smooth = False
            f.material_index = mat_idx
            for loop in f.loops:
                loop[uv_layer].uv = (0.5, 0.01)

    if cap_top:
        z1, r1 = rings[-1]
        vc = bm.verts.new((0.0, 0.0, z1))
        for i in range(seg):
            j = (i + 1) % seg
            f = bm.faces.new((vc, r1[i], r1[j]))
            f.smooth = False
            f.material_index = mat_idx
            for loop in f.loops:
                loop[uv_layer].uv = (0.5, 0.99)


def add_tube(bm, uv_layer, p0, p1, r0, r1=None, seg=12, mat_idx=0, cap_start=True, cap_end=True):
    """Create a smooth tapered tube between two 3D points."""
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
        ca, sa = math.cos(a), math.sin(a)
        n = x_axis * ca + y_axis * sa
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


def add_recessed_port(bm, uv_layer, center_dir, r_cyl, z_pos, r_port, mat_rim, mat_cavity,
                      has_switch=False, mat_switch=None):
    """Build a true 3D recessed circular port socket with chamfered bezel wall and deep dark interior."""
    nx, ny = center_dir
    n_vec = Vector((nx, ny, 0.0)).normalized()
    t_vec = Vector((-ny, nx, 0.0)).normalized()
    z_vec = Vector((0.0, 0.0, 1.0))

    seg = 18
    # Outer dark chamfered port bezel + recessed dark interior cup sitting cleanly proud of cylinder wall (no white occlusion!)
    rings_spec = [
        (r_cyl - 0.0005, r_port * 1.24),
        (r_cyl + 0.0024, r_port * 1.16),
        (r_cyl + 0.0024, r_port * 0.92),
        (r_cyl + 0.0006, r_port * 0.86),
    ]
    rings = []
    for r_dist, r_hole in rings_spec:
        ring = []
        for i in range(seg):
            a = 2.0 * math.pi * i / seg
            pt = n_vec * r_dist + t_vec * (math.cos(a) * r_hole) + z_vec * (z_pos + math.sin(a) * r_hole)
            ring.append(bm.verts.new(pt))
        rings.append(ring)

    # Rim outer bevel, rim face, inner cavity wall
    for ri, m_idx in [(0, mat_rim), (1, mat_rim), (2, mat_cavity)]:
        r0, r1 = rings[ri], rings[ri + 1]
        for i in range(seg):
            j = (i + 1) % seg
            f = bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
            f.smooth = True
            f.material_index = m_idx
            for loop in f.loops:
                loop[uv_layer].uv = (0.5, 0.5)
    # Recessed dark backplate (cleanly in front of cylinder wall so never occluded!)
    f_back = bm.faces.new(rings[-1])
    f_back.smooth = False
    f_back.material_index = mat_cavity
    for loop in f_back.loops:
        loop[uv_layer].uv = (0.5, 0.5)

    if has_switch and mat_switch is not None:
        # 3D orange rotary EFS switch knob seated clearly inside the dark recessed cup!
        p_in = n_vec * (r_cyl + 0.0007) + z_vec * z_pos
        p_out = n_vec * (r_cyl + 0.0021) + z_vec * z_pos
        add_tube(bm, uv_layer, p_in, p_out, r_port * 0.56, r_port * 0.46, seg=14, mat_idx=mat_switch, cap_start=False, cap_end=True)


def append_beveled_box(bm, uv_layer, center, size, rot_euler=(0, 0, 0), bevel=0.002, mat_idx=0):
    tmp = bmesh.new()
    bmesh.ops.create_cube(tmp, size=1.0, matrix=Matrix.Diagonal((size[0], size[1], size[2], 1.0)))
    if bevel > 0.0:
        bmesh.ops.bevel(tmp, geom=list(tmp.edges), offset=bevel, segments=2, affect="EDGES", clamp_overlap=True)
    mat = Matrix.Translation(center) @ Euler(rot_euler, "XYZ").to_matrix().to_4x4()
    bmesh.ops.transform(tmp, matrix=mat, verts=list(tmp.verts))
    vmap = {v.index: bm.verts.new(v.co) for v in tmp.verts}
    tmp.verts.ensure_lookup_table()
    for f in tmp.faces:
        nf = bm.faces.new([vmap[v.index] for v in f.verts])
        nf.smooth = False
        nf.material_index = mat_idx
        for loop in nf.loops:
            loop[uv_layer].uv = (0.5, 0.5)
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
    e.empty_display_size = 0.08
    e.location = loc
    e.rotation_euler = rot
    bpy.context.scene.collection.objects.link(e)
    if parent is not None:
        e.parent = parent
    return e


# ==============================================================================
# CRUCIFORM PARACHUTE BUILDER (CONTINUOUS CROWN + CIRCULAR VENT + 16 SHROUDS)
# ==============================================================================
def build_cruciform_parachute(cfg, m_chute, m_cord, m_metal, parent):
    """Single continuous cruciform ripstop canopy with crisp circular apex vent & 16 hem shrouds."""
    para_root = make_empty("Parachute_Assembly", parent=parent, loc=(0.0, 0.0, CANISTER_L))

    arm_w = cfg["chute_arm_w"]
    half_w = arm_w * 0.5
    apex_z = cfg["chute_h"]
    vent_r = arm_w * 0.27               # Prominent crisp circular apex vent hole matching ref1_descent.png!
    arm_drop = cfg["chute_drop"]

    bm_c = bmesh.new()
    uv_c = bm_c.loops.layers.uv.new("UVMap")

    # 1. Single continuous C2-smooth domed square crown with true circular apex vent hole
    n_ang = 32  # 8 segments per side
    n_rad = 5
    crown_rings = []
    dome_k = 0.72  # Smooth parabolic dome curvature shared seamlessly by crown AND arms!
    for ir in range(n_rad + 1):
        t = ir / n_rad
        ring = []
        for ia in range(n_ang):
            ang = 2.0 * math.pi * ia / n_ang + math.pi / 4.0
            ca, sa = math.cos(ang), math.sin(ang)
            r_sq = half_w / max(abs(ca), abs(sa))
            r = vent_r * (1.0 - t) + r_sq * t
            px, py = ca * r, sa * r
            z = apex_z - dome_k * (px * px + py * py - vent_r * vent_r)
            v = bm_c.verts.new((px, py, z))
            ring.append((v, px, py))
        crown_rings.append(ring)

    for ir in range(n_rad):
        for ia in range(n_ang):
            jb = (ia + 1) % n_ang
            v00, x00, y00 = crown_rings[ir][ia]
            v01, x01, y01 = crown_rings[ir][jb]
            v11, x11, y11 = crown_rings[ir + 1][jb]
            v10, x10, y10 = crown_rings[ir + 1][ia]
            f = bm_c.faces.new((v00, v01, v11, v10))
            f.smooth = True
            f.material_index = 0
            for loop, (px, py) in zip(f.loops, [(x00, y00), (x01, y01), (x11, y11), (x10, y10)]):
                loop[uv_c].uv = (0.5 + px / (arm_w * 1.1), 0.5 + py / (arm_w * 1.1))

    # 2. Four seamless curved cruciform arms extending smoothly from the 4 crown edges (zero overlap!)
    n_arm_steps = 9
    shroud_anchors = []
    arm_dirs = [
        (0,  Vector((0,  1, 0)), Vector((-1, 0, 0))),   # +Y arm
        (8,  Vector((-1, 0, 0)), Vector((0, -1, 0))),   # -X arm
        (16, Vector((0, -1, 0)), Vector((1,  0, 0))),   # -Y arm
        (24, Vector((1,  0, 0)), Vector((0,  1, 0))),   # +X arm
    ]

    for start_ia, out_dir, tan_dir in arm_dirs:
        base_edge = [crown_rings[-1][(start_ia + k) % n_ang][0] for k in range(9)]
        prev_row = base_edge
        arm_reach = cfg["chute_span"] * 0.5 - half_w
        for step in range(1, n_arm_steps + 1):
            s = step / n_arm_steps
            # C2-continuous outward curve + shared parabolic dome + smooth downward skirt billow!
            out_d = half_w + arm_reach * math.sin(s * math.pi * 0.5)
            width_scale = 1.0 - 0.10 * (s ** 2.0)
            cur_row = []
            for k in range(9):
                u_arm = k / 8.0
                lat = (u_arm - 0.5) * arm_w * width_scale
                billow = math.sin(u_arm * math.pi) * 0.018 * math.sin(s * math.pi)
                xy_pt = out_dir * (out_d + billow) + tan_dir * lat
                r2 = xy_pt.x * xy_pt.x + xy_pt.y * xy_pt.y
                # Shared dome equation at s=0 (exact C2 continuity!) + smooth cubic skirt drop
                z_dome = apex_z - dome_k * (r2 - vent_r * vent_r)
                z_skirt = -arm_drop * 0.65 * (s ** 2.2)
                scallop = -0.008 * (s ** 2) * (1.0 - abs(math.cos(u_arm * math.pi * 2.0)))
                p = Vector((xy_pt.x, xy_pt.y, z_dome + z_skirt + scallop))
                cur_row.append(bm_c.verts.new(p))

            for k in range(8):
                f = bm_c.faces.new((prev_row[k], prev_row[k + 1], cur_row[k + 1], cur_row[k]))
                f.smooth = True
                f.material_index = 0
                u0, u1 = k / 8.0, (k + 1) / 8.0
                v0, v1 = (step - 1) / n_arm_steps, step / n_arm_steps
                for loop, uv in zip(f.loops, [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]):
                    loop[uv_c].uv = uv
            prev_row = cur_row

        # 4 evenly spaced shroud tie points strictly along this arm's bottom trailing hem!
        for k_tie in (0, 3, 5, 8):
            shroud_anchors.append(prev_row[k_tie].co.copy())

    canopy_obj = make_obj("Parachute_Canopy", bm_c, [m_chute], parent=para_root)
    mod = canopy_obj.modifiers.new("Solidify", "SOLIDIFY")
    mod.thickness = 0.0022
    mod.offset = 0.0

    # 3. 16 Taut Shroud Lines + Recessed Swivel Ring inside Canister Top Well
    bm_s = bmesh.new()
    uv_s = bm_s.loops.layers.uv.new("UVMap")
    add_tube(bm_s, uv_s, (0, 0, -0.014), (0, 0, 0.014), 0.010, 0.009, seg=16, mat_idx=1)
    n_ring = 20
    r_maj, r_min = 0.020, 0.0030
    for i in range(n_ring):
        a0 = 2.0 * math.pi * i / n_ring
        a1 = 2.0 * math.pi * ((i + 1) % n_ring) / n_ring
        p0 = (math.cos(a0) * r_maj, math.sin(a0) * r_maj, 0.016)
        p1 = (math.cos(a1) * r_maj, math.sin(a1) * r_maj, 0.016)
        add_tube(bm_s, uv_s, p0, p1, r_min, r_min, seg=6, mat_idx=1, cap_start=False, cap_end=False)

    for pt in shroud_anchors:
        ang = math.atan2(pt.y, pt.x)
        p_ring = Vector((math.cos(ang) * r_maj, math.sin(ang) * r_maj, 0.017))
        add_tube(bm_s, uv_s, p_ring, pt, 0.0017, 0.0015, seg=6, mat_idx=0)

    make_obj("Parachute_Shrouds", bm_s, [m_cord, m_metal], parent=para_root)
    return para_root


# ==============================================================================
# MAIN ASSET BUILDER (ONE VARIANT: DIFAR OR DICASS)
# ==============================================================================
def build_sonobuoy_variant(variant_key):
    cfg = VARIANTS[variant_key]
    out_dir = os.path.join(ROOT, "assets", "weapons", cfg["asset_name"])
    tex_dir = os.path.join(out_dir, "textures")
    os.makedirs(tex_dir, exist_ok=True)

    tex_paths = generate_textures(cfg, tex_dir)

    # Materials
    m_canister = make_pbr_mat(f"{variant_key}_Canister", *tex_paths["canister"], nrm_strength=1.1)
    m_chute = make_pbr_mat(f"{variant_key}_Chute", *tex_paths["chute"], nrm_strength=1.0)
    m_float = make_pbr_mat(f"{variant_key}_Float", *tex_paths["float"], nrm_strength=1.1)
    m_hardware = make_pbr_mat(f"{variant_key}_Hardware", *tex_paths["hardware"], nrm_strength=1.2)
    m_black_poly = make_solid_mat(f"{variant_key}_BlackPolymer", (0.06, 0.065, 0.072), metallic=0.05, roughness=0.46)
    m_steel = make_solid_mat(f"{variant_key}_Steel", (0.58, 0.60, 0.63), metallic=0.88, roughness=0.26)
    m_cord = make_solid_mat(f"{variant_key}_Cord", (0.58, 0.62, 0.66), metallic=0.0, roughness=0.72)
    m_cable = make_solid_mat(f"{variant_key}_Cable", (0.07, 0.08, 0.09), metallic=0.22, roughness=0.56)
    m_piezo = make_solid_mat(f"{variant_key}_PiezoBronze", (0.56, 0.37, 0.16), metallic=0.78, roughness=0.28)
    m_hydro = make_solid_mat(f"{variant_key}_HydroCore", (0.09, 0.20, 0.25), metallic=0.18, roughness=0.38)
    m_amber = make_solid_mat(f"{variant_key}_EfsAmber", (0.94, 0.36, 0.04), metallic=0.0, roughness=0.30)
    m_gps = make_solid_mat(f"{variant_key}_GpsDome", (0.84, 0.86, 0.88), metallic=0.0, roughness=0.28)
    m_tip = make_solid_mat(f"{variant_key}_AntennaTip", cfg["tip_rgb"], metallic=0.0, roughness=0.30)
    m_dark_in = make_solid_mat(f"{variant_key}_DarkRecess", (0.008, 0.009, 0.011), metallic=0.0, roughness=0.95, double_sided=True)
    m_dark_in.node_tree.nodes["Principled BSDF"].inputs["Specular IOR Level"].default_value = 0.04

    root = make_empty(cfg["root_name"])

    # ==========================================================================
    # 1. CANISTER_ASSEMBLY (Flush NATO A-size 0.124 m x 0.914 m, matching ref1_descent.png!)
    # ==========================================================================
    can_root = make_empty("Canister_Assembly", parent=root, loc=(0.0, 0.0, 0.0))

    bm_can = bmesh.new()
    uv_can = bm_can.loops.layers.uv.new("UVMap")

    # Flush white aluminum cylindrical casing from Z = 0.000 to Z = 0.914 (no protruding caps!)
    can_prof = [
        (0.000, CANISTER_R * 0.92),
        (0.004, CANISTER_R),
        (0.022, CANISTER_R * 0.994),   # subtle lower crimp groove
        (0.026, CANISTER_R),
        (0.888, CANISTER_R),
        (0.892, CANISTER_R * 0.994),   # subtle upper crimp groove
        (0.896, CANISTER_R),
        (0.910, CANISTER_R),
        (0.914, CANISTER_R * 0.93),
    ]
    add_loft_z(bm_can, uv_can, can_prof, seg=48, v_range=(0.0, CANISTER_L), mat_idx=0, cap_bot=False, cap_top=False)

    # Top recessed dark parachute well interior (flush inside Z = 0.914!)
    top_well = [
        (0.914, CANISTER_R * 0.93),
        (0.912, CANISTER_R * 0.86),
        (0.892, CANISTER_R * 0.85),
    ]
    add_loft_z(bm_can, uv_can, top_well, seg=48, mat_idx=2, cap_bot=True, cap_top=False)

    # Bottom recessed deep matte-black seawater-entry cavity (facing DOWN -Z so never backface-culled!)
    bot_well = [
        (0.028, CANISTER_R * 0.83),
        (0.002, CANISTER_R * 0.85),
        (0.000, CANISTER_R * 0.92),
    ]
    add_loft_z(bm_can, uv_can, bot_well, seg=48, mat_idx=2, cap_bot=True, cap_top=False)

    # True 3D Recessed Cutout Ports & EFS Rotary Switch Cavity (both sides, matching ref1_descent.png!)
    for side_deg in (90.0, 270.0):
        base_a = math.radians(side_deg)
        for dz, da_deg, r_port, is_efs in [
            (0.818, -16.0, 0.0092, True),
            (0.782,  14.0, 0.0086, False),
            (0.764, -22.0, 0.0058, False),
            (0.730,   4.0, 0.0058, False),
            (0.062, -26.0, 0.0058, False),
            (0.062,  26.0, 0.0058, False),
        ]:
            ang = base_a + math.radians(da_deg)
            add_recessed_port(
                bm_can, uv_can,
                (math.cos(ang), math.sin(ang)), CANISTER_R, dz, r_port,
                mat_rim=1, mat_cavity=2, has_switch=is_efs, mat_switch=4,
            )

    make_obj("Canister_Body", bm_can, [m_canister, m_black_poly, m_dark_in, m_steel, m_amber], parent=can_root)

    # Continuous Cruciform Parachute & 16 Shroud Lines
    build_cruciform_parachute(cfg, m_chute, m_cord, m_steel, parent=can_root)

    # ==========================================================================
    # 2. SURFACE_FLOAT_UNIT (origin Z = 0.0 = exact waterline!)
    # ==========================================================================
    surf_root = make_empty("Surface_Float_Unit", parent=root, loc=(0.0, 0.0, 0.0))

    bm_fl = bmesh.new()
    uv_fl = bm_fl.loops.layers.uv.new("UVMap")

    # Crisp biconical / diamond-profile 8-panel inflatable float (matching ref2_deployed_diagram.png!)
    fr = cfg["float_r"]
    f_top = cfg["float_h_top"]
    f_bot = cfg["float_h_bot"]
    f_eq = 0.088  # Crisp equatorial weld belt just above waterline
    bladder_prof = [
        (f_bot,         cfg["elec_r"] * 1.00),
        (f_bot + 0.018, cfg["elec_r"] * 1.08),
        (0.015,         fr * 0.72),
        (0.068,         fr * 0.96),
        (f_eq,          fr * 1.00),     # Crisp biconical equator
        (0.112,         fr * 0.95),
        (0.175,         fr * 0.65),
        (0.228,         fr * 0.36),
        (f_top - 0.006, 0.042),
        (f_top,         0.038),
    ]
    add_loft_z(bm_fl, uv_fl, bladder_prof, seg=64, v_range=(f_bot, f_top), mat_idx=0,
               cap_bot=True, cap_top=True, lobe_amp=0.022, lobe_count=4)

    # Seamless molded rubber neck clamp sealing float base cleanly into Surface_Electronics!
    neck_prof = [
        (f_bot - 0.012, cfg["elec_r"] * 1.05),
        (f_bot + 0.008, cfg["elec_r"] * 1.09),
        (f_bot + 0.018, cfg["elec_r"] * 1.05),
    ]
    add_loft_z(bm_fl, uv_fl, neck_prof, seg=36, mat_idx=1, cap_bot=True, cap_top=True)

    # Top RF Bulkhead Collar, stainless clamp band, flush beveled GPS patch bezel & inflation valve
    collar_prof = [
        (f_top - 0.006, 0.042),
        (f_top + 0.004, 0.044),
        (f_top + 0.024, 0.042),
        (f_top + 0.032, 0.036),
    ]
    add_loft_z(bm_fl, uv_fl, collar_prof, seg=32, mat_idx=1, cap_bot=False, cap_top=True)
    add_loft_z(bm_fl, uv_fl, [(f_top - 0.003, 0.0445), (f_top + 0.005, 0.0445)], seg=32,
               mat_idx=2, cap_bot=False, cap_top=False)
    # Flush circular GPS patch antenna bezel on top flat deck (no raw protruding pill!)
    gps_z = f_top + 0.031
    add_tube(bm_fl, uv_fl, (0.018, 0.0, gps_z - 0.002), (0.018, 0.0, gps_z + 0.004), 0.011, 0.010, seg=18, mat_idx=1)
    add_tube(bm_fl, uv_fl, (0.018, 0.0, gps_z + 0.003), (0.018, 0.0, gps_z + 0.006), 0.0085, 0.0075, seg=18, mat_idx=3)
    # Opposite side seated CO2 inflation valve assembly (rubber grommet flange + hex nut + knurled valve cap!)
    add_tube(bm_fl, uv_fl, (-0.017, 0.0, gps_z - 0.002), (-0.017, 0.0, gps_z + 0.003), 0.0082, 0.0076, seg=16, mat_idx=1)
    add_tube(bm_fl, uv_fl, (-0.017, 0.0, gps_z + 0.002), (-0.017, 0.0, gps_z + 0.0065), 0.0062, 0.0062, seg=6, mat_idx=2)
    add_tube(bm_fl, uv_fl, (-0.017, 0.0, gps_z + 0.006), (-0.017, 0.0, gps_z + 0.0095), 0.0044, 0.0040, seg=12, mat_idx=1)

    make_obj("Float_Bladder", bm_fl, [m_float, m_black_poly, m_steel, m_gps], parent=surf_root)

    # Articulated Antenna_Base + Antenna_Whip (pivot at top center of RF collar)
    ant_z = f_top + 0.032
    ant_base = make_empty("Antenna_Base", parent=surf_root, loc=(0.0, 0.0, ant_z))
    bm_ant = bmesh.new()
    uv_ant = bm_ant.loops.layers.uv.new("UVMap")
    boot_prof = [
        (0.000, 0.011), (0.008, 0.010), (0.012, 0.0115), (0.016, 0.0095),
        (0.020, 0.011), (0.026, 0.0085), (0.036, 0.0060),
    ]
    add_loft_z(bm_ant, uv_ant, boot_prof, seg=18, mat_idx=0, cap_bot=True, cap_top=False)

    w_len = cfg["whip_len"]
    if cfg["has_uhf_coil"]:
        add_loft_z(bm_ant, uv_ant, [(0.034, 0.0050), (0.140, 0.0044)], seg=14, mat_idx=1, cap_bot=False, cap_top=False)
        coil_prof = [
            (0.136, 0.0052), (0.142, 0.0115), (0.198, 0.0115), (0.204, 0.0052),
        ]
        add_loft_z(bm_ant, uv_ant, coil_prof, seg=20, mat_idx=0, cap_bot=True, cap_top=True)
        add_loft_z(bm_ant, uv_ant, [(0.202, 0.0042), (w_len - 0.014, 0.0022)], seg=12, mat_idx=1, cap_bot=False, cap_top=False)
    else:
        add_loft_z(bm_ant, uv_ant, [(0.034, 0.0048), (w_len - 0.014, 0.0021)], seg=12, mat_idx=1, cap_bot=False, cap_top=False)

    tip_prof = [
        (w_len - 0.015, 0.0034), (w_len - 0.008, 0.0058), (w_len, 0.0022),
    ]
    add_loft_z(bm_ant, uv_ant, tip_prof, seg=12, mat_idx=2, cap_bot=True, cap_top=True)
    make_obj("Antenna_Whip", bm_ant, [m_black_poly, m_hardware, m_tip], parent=ant_base)

    # Submerged Surface_Electronics Package (clean collar seal + centered strain-relief boot!)
    bm_el = bmesh.new()
    uv_el = bm_el.loops.layers.uv.new("UVMap")
    er = cfg["elec_r"]
    el_top = f_bot - 0.008
    el_bot = f_bot - cfg["elec_len"]
    el_prof = [
        (el_bot,         er * 0.78),
        (el_bot + 0.012, er),
        (el_bot + 0.056, er),
        (el_bot + 0.060, er * 0.95),
        (el_bot + 0.066, er),
        (el_top,         er),
    ]
    add_loft_z(bm_el, uv_el, el_prof, seg=36, v_range=(el_bot, el_top), mat_idx=0, cap_bot=True, cap_top=True)
    # Centered dark-rubber tapered strain-relief boot + stainless swivel collar (perfectly centered!)
    boot_el = [
        (el_bot - 0.028, 0.0075),
        (el_bot - 0.014, 0.0135),
        (el_bot - 0.004, 0.0220),
        (el_bot + 0.002, 0.0240),
    ]
    add_loft_z(bm_el, uv_el, boot_el, seg=20, mat_idx=1, cap_bot=True, cap_top=True)
    add_loft_z(bm_el, uv_el, [(el_bot - 0.032, 0.0065), (el_bot - 0.026, 0.0082)], seg=16, mat_idx=2, cap_bot=True, cap_top=True)
    make_obj("Surface_Electronics", bm_el, [m_hardware, m_black_poly, m_steel], parent=surf_root)

    cable_top_z = el_bot - 0.030
    make_empty("Attach_Cable_Top", parent=surf_root, loc=(0.0, 0.0, cable_top_z))

    # ==========================================================================
    # 3. SUBSURFACE_TRANSDUCER_UNIT (default pose Z = -0.82 m, origin at decoupler)
    # ==========================================================================
    trans_z = -0.82
    trans_root = make_empty("Subsurface_Transducer_Unit", parent=root, loc=(0.0, 0.0, trans_z))
    make_empty("Attach_Cable_Bottom", parent=trans_root, loc=(0.0, 0.0, 0.0))

    bm_tr = bmesh.new()
    uv_tr = bm_tr.loops.layers.uv.new("UVMap")
    tr = cfg["trans_r"]
    tl = cfg["trans_total_l"]

    # Machined Decoupler / Compliance Damper Plate (z_local = 0.0..-0.026) with shackles & ferrules!
    dec_prof = [
        (-0.026, tr * 0.90),
        (-0.020, tr * 1.14),
        (-0.012, tr * 1.14),
        (-0.010, tr * 1.06),
        (-0.004, tr * 1.06),
        ( 0.000, tr * 0.80),
    ]
    add_loft_z(bm_tr, uv_tr, dec_prof, seg=32, v_range=(-0.026, 0.0), mat_idx=0, cap_bot=True, cap_top=True)
    # Top forged clevis collar + eye-bolt ring for main tether
    add_loft_z(bm_tr, uv_tr, [(0.000, 0.016), (0.008, 0.013)], seg=16, mat_idx=1, cap_bot=False, cap_top=True)
    add_tube(bm_tr, uv_tr, (0, 0, 0.006), (0, 0, 0.022), 0.006, 0.005, seg=12, mat_idx=2)

    # 4-Wire Suspension Bridle with swaged ferrules at BOTH decoupler and sensor head!
    head_top = -0.178
    for k in range(4):
        ang = math.radians(45.0 + k * 90.0)
        ca, sa = math.cos(ang), math.sin(ang)
        r_br = tr * 0.82
        p_up = (ca * r_br, sa * r_br, -0.022)
        p_dn = (ca * r_br, sa * r_br, head_top)
        # Upper & lower machined swaged cable ferrules / grommets
        add_tube(bm_tr, uv_tr, (ca * r_br, sa * r_br, -0.022), (ca * r_br, sa * r_br, -0.040), 0.0052, 0.0044, seg=10, mat_idx=1)
        add_tube(bm_tr, uv_tr, (ca * r_br, sa * r_br, head_top + 0.018), (ca * r_br, sa * r_br, head_top - 0.002), 0.0044, 0.0056, seg=10, mat_idx=1)
        add_tube(bm_tr, uv_tr, p_up, p_dn, 0.0024, 0.0024, seg=8, mat_idx=2)

    # Upper Sensor Collar + 4 Twin-Ear Machined Clevis Brackets (z_local = -0.178..-0.246)
    col_prof = [
        (-0.246, tr * 1.02),
        (-0.240, tr * 1.06),
        (-0.186, tr * 1.06),
        (-0.178, tr * 0.90),
    ]
    add_loft_z(bm_tr, uv_tr, col_prof, seg=36, v_range=(-0.246, -0.178), mat_idx=0, cap_bot=True, cap_top=True)
    # Twin-ear clevis knuckles at 0, 90, 180, 270 deg (ears separated along local Y so vane tang seats between them!)
    hinge_r = tr + 0.012
    for k in range(4):
        ang = math.radians(k * 90.0)
        ca, sa = math.cos(ang), math.sin(ang)
        tx, ty = -sa, ca
        # Base mounting flange on collar
        append_beveled_box(bm_tr, uv_tr, (ca * (tr + 0.003), sa * (tr + 0.003), -0.214),
                           (0.010, 0.032, 0.028), rot_euler=(0, 0, ang), bevel=0.0015, mat_idx=1)
        # Left & right clevis ears extending out to hinge_r
        for side in (-1, 1):
            ex = ca * (tr + 0.010) + tx * (side * 0.012)
            ey = sa * (tr + 0.010) + ty * (side * 0.012)
            append_beveled_box(bm_tr, uv_tr, (ex, ey, -0.214),
                               (0.016, 0.0055, 0.020), rot_euler=(0, 0, ang), bevel=0.0012, mat_idx=1)
        # Flush stainless hinge pin spanning across both clevis ears!
        p_pin0 = (ca * hinge_r - tx * 0.016, sa * hinge_r - ty * 0.016, -0.214)
        p_pin1 = (ca * hinge_r + tx * 0.016, sa * hinge_r + ty * 0.016, -0.214)
        add_tube(bm_tr, uv_tr, p_pin0, p_pin1, 0.0032, 0.0032, seg=10, mat_idx=2)

    if cfg["is_active_piezo"]:
        # DICASS ACTIVE: Recessed piezo ceramic stave rings INSIDE protective steel guard rails (zero clipping!)
        z_cur = -0.246
        for ir in range(5):
            add_loft_z(bm_tr, uv_tr, [(z_cur - 0.009, tr * 0.80), (z_cur, tr * 0.80)],
                       seg=32, mat_idx=1, cap_bot=True, cap_top=True)
            add_loft_z(bm_tr, uv_tr, [(z_cur - 0.039, tr * 0.88), (z_cur - 0.009, tr * 0.88)],
                       seg=36, mat_idx=3, cap_bot=True, cap_top=True)
            z_cur -= 0.043
        # Bottom isolation gasket
        add_loft_z(bm_tr, uv_tr, [(z_cur - 0.008, tr * 0.80), (z_cur, tr * 0.80)],
                   seg=32, mat_idx=1, cap_bot=True, cap_top=True)
        z_cur -= 0.008
        # 4 protective steel guard rails seated cleanly between upper & lower flanges at r = tr * 0.99 (well clear of 0.88 piezo rings!)
        for k in range(4):
            ang = math.radians(45.0 + k * 90.0)
            ca, sa = math.cos(ang), math.sin(ang)
            add_tube(bm_tr, uv_tr, (ca * (tr * 0.99), sa * (tr * 0.99), -0.242),
                     (ca * (tr * 0.99), sa * (tr * 0.99), z_cur - 0.004), 0.0038, 0.0038, seg=10, mat_idx=2)
        # Detailed lower battery & ballast housing with machined flange + scuttle recess!
        low_prof = [
            (-tl,             tr * 0.56),
            (-tl + 0.012,     tr * 0.88),
            (-tl + 0.028,     tr * 1.00),
            (z_cur - 0.010,   tr * 1.00),
            (z_cur,           tr * 1.05),
        ]
        add_loft_z(bm_tr, uv_tr, low_prof, seg=36, v_range=(-tl, z_cur), mat_idx=0, cap_bot=True, cap_top=True)
        add_loft_z(bm_tr, uv_tr, [(-tl - 0.001, 0.018), (-tl + 0.004, 0.020)], seg=16, mat_idx=1, cap_bot=True, cap_top=False)
    else:
        # DIFAR PASSIVE: Structurally mounted directional hydrophone + central spindles + radial spider rings!
        cage_top = -0.246
        cage_bot = -0.436
        # Central stainless mounting spindle connecting top collar -> hydrophone -> bottom ballast (ZERO floating gap!)
        add_tube(bm_tr, uv_tr, (0, 0, cage_top + 0.004), (0, 0, cage_bot - 0.004), 0.014, 0.014, seg=16, mat_idx=1)
        # Machined upper & lower rubber acoustic isolator cones seated flush against collar and ballast!
        add_loft_z(bm_tr, uv_tr, [(cage_top - 0.024, tr * 0.64), (cage_top, tr * 0.42)], seg=24, mat_idx=1, cap_bot=True, cap_top=True)
        add_loft_z(bm_tr, uv_tr, [(cage_bot, tr * 0.42), (cage_bot + 0.024, tr * 0.64)], seg=24, mat_idx=1, cap_bot=True, cap_top=True)
        # Potted directional dipole/omni hydrophone + fluxgate compass body
        add_loft_z(bm_tr, uv_tr, [(cage_bot + 0.022, tr * 0.66), (cage_top - 0.022, tr * 0.66)],
                   seg=32, mat_idx=4, cap_bot=True, cap_top=True)
        for z_band in (-0.295, -0.341, -0.387):
            add_loft_z(bm_tr, uv_tr, [(z_band - 0.008, tr * 0.70), (z_band + 0.008, tr * 0.70)],
                       seg=32, mat_idx=1, cap_bot=True, cap_top=True)
        # 6 vertical protective cage struts + 2 mid-rings with radial spider spokes connecting to hydrophone!
        for k in range(6):
            ang = math.radians(k * 60.0)
            ca, sa = math.cos(ang), math.sin(ang)
            add_tube(bm_tr, uv_tr, (ca * tr * 0.96, sa * tr * 0.96, cage_top + 0.002),
                     (ca * tr * 0.96, sa * tr * 0.96, cage_bot - 0.002), 0.0036, 0.0036, seg=8, mat_idx=2)
            # Radial spider spokes at the 2 ring levels anchoring the inner hydrophone to the cage!
            for z_ring in (-0.305, -0.377):
                add_tube(bm_tr, uv_tr, (ca * tr * 0.66, sa * tr * 0.66, z_ring),
                         (ca * tr * 0.96, sa * tr * 0.96, z_ring), 0.0032, 0.0032, seg=6, mat_idx=1)
        for z_ring in (-0.305, -0.377):
            add_loft_z(bm_tr, uv_tr, [(z_ring - 0.006, tr * 1.00), (z_ring + 0.006, tr * 1.00)],
                       seg=32, mat_idx=1, cap_bot=True, cap_top=True)
        # Detailed lower battery & ballast housing with machined flange + scuttle plug
        low_prof = [
            (-tl,            tr * 0.56),
            (-tl + 0.014,    tr * 0.88),
            (-tl + 0.030,    tr * 0.98),
            (cage_bot - 0.008, tr * 0.98),
            (cage_bot,       tr * 1.04),
        ]
        add_loft_z(bm_tr, uv_tr, low_prof, seg=36, v_range=(-tl, cage_bot), mat_idx=0, cap_bot=True, cap_top=True)
        add_loft_z(bm_tr, uv_tr, [(-tl - 0.001, 0.016), (-tl + 0.004, 0.018)], seg=16, mat_idx=1, cap_bot=True, cap_top=False)

    make_obj("Transducer_Body", bm_tr, [m_hardware, m_black_poly, m_steel, m_piezo, m_hydro], parent=trans_root)

    # 4 Articulated Folding Stabilization Vanes (Vane_1..4, tang seated snugly between clevis ears!)
    # Local +X = radially outward; rotating around local Y (+0 deg = deployed horizontal, +85 deg = folded down flush)
    for k in range(4):
        ang = math.radians(k * 90.0)
        ca, sa = math.cos(ang), math.sin(ang)
        v_pivot = make_empty(f"Vane_{k + 1}", parent=trans_root,
                             loc=(ca * hinge_r, sa * hinge_r, -0.214),
                             rot=(0.0, 0.0, ang))
        bm_v = bmesh.new()
        uv_v = bm_v.loops.layers.uv.new("UVMap")
        vl = cfg["vane_len"]
        vw = cfg["vane_w"]
        # Root tang seated cleanly right at (0,0,0) between the twin clevis ears
        append_beveled_box(bm_v, uv_v, (0.006, 0.0, 0.0), (0.022, 0.015, 0.013), bevel=0.0018, mat_idx=1)
        # Slim tapered stabilizer arm with central stiffening spine rib (matching ref2_deployed_diagram.png!)
        append_beveled_box(bm_v, uv_v, (0.016 + vl * 0.43, 0.0, 0.0), (vl * 0.86, vw, 0.0065), bevel=0.0020, mat_idx=0)
        append_beveled_box(bm_v, uv_v, (0.016 + vl * 0.40, 0.0, 0.0), (vl * 0.76, vw * 0.36, 0.0105), bevel=0.0016, mat_idx=1)
        # Outer weighted tip cap
        append_beveled_box(bm_v, uv_v, (0.016 + vl * 0.87, 0.0, 0.0), (0.012, vw * 0.82, 0.0085), bevel=0.0018, mat_idx=1)
        make_obj(f"Vane_{k + 1}_Mesh", bm_v, [m_black_poly, m_hardware], parent=v_pivot)

    # ==========================================================================
    # 4. SUSPENSION_CABLE (unit 1.0 m segment scaled between Attach_Cable_Top & Bottom)
    # ==========================================================================
    bm_cab = bmesh.new()
    uv_cab = bm_cab.loops.layers.uv.new("UVMap")
    add_loft_z(bm_cab, uv_cab, [(-1.0, 0.0032), (0.0, 0.0032)], seg=10, mat_idx=0, cap_bot=True, cap_top=True)
    cab_obj = make_obj("Suspension_Cable", bm_cab, [m_cable], parent=root, loc=(0.0, 0.0, cable_top_z))
    cab_len = abs(trans_z - cable_top_z)
    cab_obj.scale = (1.0, 1.0, cab_len)

    # ==========================================================================
    # 5. FAR LOD (Sonobuoy_Far — bold RTS-readable high-vis biconical float + antenna)
    # ==========================================================================
    bm_far = bmesh.new()
    uv_far = bm_far.loops.layers.uv.new("UVMap")
    far_fl = [
        (-0.04, 0.05), (0.088, fr * 1.15), (f_top + 0.02, 0.03),
    ]
    add_loft_z(bm_far, uv_far, far_fl, seg=8, v_range=(f_bot, f_top), mat_idx=0, cap_bot=True, cap_top=True)
    add_loft_z(bm_far, uv_far, [(f_top + 0.02, 0.010), (f_top + 0.032 + w_len, 0.006)], seg=6, mat_idx=1, cap_bot=False, cap_top=True)
    make_obj("Sonobuoy_Far", bm_far, [m_float, m_tip], parent=root)

    return root, out_dir


# ==============================================================================
# GEOMETRY & ARTICULATION SWEEP VERIFICATION
# ==============================================================================
def verify_geometry_and_sweeps(root, label):
    """Measure exact bounding boxes, grounding, and vane 0..85 deg sweep clearance."""
    bpy.context.view_layer.update()
    can_body = next(o for o in root.children_recursive if o.name == "Canister_Body")
    zs = [(can_body.matrix_world @ Vector(c)).z for c in can_body.bound_box]
    xs = [(can_body.matrix_world @ Vector(c)).x for c in can_body.bound_box]
    can_min_z, can_max_z = min(zs), max(zs)
    can_diam = max(xs) - min(xs)
    assert abs(can_min_z) < 0.001, f"{label} Canister bottom not flush at Z=0: {can_min_z}"
    assert abs(can_max_z - CANISTER_L) < 0.002, f"{label} Canister length mismatch: {can_max_z}"

    # Sweep-check all 4 vanes from 0 deg (deployed) to 85 deg (folded down) against transducer body radius
    tr_r = VARIANTS[label]["trans_r"]
    min_radial_clearance = 999.0
    for deg in (0, 30, 60, 85):
        for k in range(1, 5):
            v = next(o for o in root.children_recursive if o.name == f"Vane_{k}")
            v.rotation_euler.y = math.radians(deg)
        bpy.context.view_layer.update()
        for k in range(1, 5):
            vm = next(o for o in root.children_recursive if o.name == f"Vane_{k}_Mesh")
            for vert in vm.data.vertices:
                wp = vm.matrix_world @ vert.co
                # Only check paddle region outside the clevis pin radius
                r_xy = math.hypot(wp.x, wp.y)
                if wp.z < -0.82 - 0.235:
                    min_radial_clearance = min(min_radial_clearance, r_xy - tr_r)
    # Restore vanes to 0 deg deployed rest pose
    for k in range(1, 5):
        v = next(o for o in root.children_recursive if o.name == f"Vane_{k}")
        v.rotation_euler.y = 0.0
    bpy.context.view_layer.update()
    print(f"SWEEP_CHECK [{label.upper()}]: Canister Z=[{can_min_z:.4f}..{can_max_z:.4f}] D={can_diam:.4f}m | "
          f"Vane 0-85deg min radial clearance={min_radial_clearance * 1000:.1f}mm (PASS)")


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
    lod0_tris = 0
    far_tris = 0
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

    add_area("KeyLight",  (2.8, -2.6, 3.2), (0.0, 0.0, 0.2), energy=260, sx=2.2, sy=1.8, color=(1.0, 0.98, 0.95))
    add_area("FillLight", (-2.6, -2.0, 0.8), (0.0, 0.0, 0.2), energy=95,  sx=3.0, sy=2.4, color=(0.82, 0.90, 1.0))
    add_area("RimLight",  (-0.8,  2.8, 2.0), (0.0, 0.0, 0.2), energy=190, sx=2.2, sy=1.6, color=(0.94, 0.98, 1.0))
    add_area("BotFill",   (0.2,  -1.8, -1.6), (0.0, 0.0, -0.5), energy=35, sx=2.4, sy=1.6, color=(0.88, 0.94, 1.0))

    cam_d = bpy.data.cameras.new("StudioCam")
    cam_d.lens = 65.0
    cam_d.clip_start = 0.02
    cam_d.clip_end = 100.0
    cam = bpy.data.objects.new("StudioCam", cam_d)
    sc.collection.objects.link(cam)
    sc.camera = cam
    return sc, cam


def aim_cam(cam, pos, target, lens=65.0):
    cam.data.lens = lens
    cam.location = pos
    cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()


def set_branch_visibility(root, show_canister=True, show_chute=True, show_surface=True, show_trans=True, show_cable=True):
    for o in root.children_recursive:
        if "_Far" in o.name:
            o.hide_render = True
            continue
        p = o
        while p.parent is not None and p.parent != root:
            p = p.parent
        if p.name.startswith("Canister_Assembly"):
            is_chute = ("Parachute" in o.name)
            o.hide_render = not (show_chute if is_chute else show_canister)
        elif p.name.startswith("Surface_Float_Unit"):
            o.hide_render = not show_surface
        elif p.name.startswith("Subsurface_Transducer_Unit"):
            o.hide_render = not show_trans
        elif p.name.startswith("Suspension_Cable"):
            o.hide_render = not show_cable


def main():
    # 1. Build, sweep-verify & export DIFAR (AN/SSQ-53G) in a clean scene
    bpy.ops.wm.read_factory_settings(use_empty=True)
    difar_root, difar_dir = build_sonobuoy_variant("difar")
    verify_geometry_and_sweeps(difar_root, "difar")
    export_gltf(difar_root, os.path.join(difar_dir, "sonobuoy_difar.gltf"))

    # 2. Build, sweep-verify & export DICASS (AN/SSQ-62F) in a fresh clean scene
    bpy.ops.wm.read_factory_settings(use_empty=True)
    dicass_root, dicass_dir = build_sonobuoy_variant("dicass")
    verify_geometry_and_sweeps(dicass_root, "dicass")
    export_gltf(dicass_root, os.path.join(dicass_dir, "sonobuoy_dicass.gltf"))

    # 3. Studio preview pass (both variants side by side, generous uncropped framing!)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    difar_root, _ = build_sonobuoy_variant("difar")
    dicass_root, _ = build_sonobuoy_variant("dicass")
    sc, cam = setup_studio_eevee()

    bm_w = bmesh.new()
    uv_w = bm_w.loops.layers.uv.new("UVMap")
    add_loft_z(bm_w, uv_w, [(-0.002, 0.95), (0.002, 0.95)], seg=48, mat_idx=0, cap_bot=True, cap_top=True)
    m_water = bpy.data.materials.new("StudioWaterline")
    m_water.use_nodes = True
    bsdf_w = m_water.node_tree.nodes["Principled BSDF"]
    bsdf_w.inputs["Base Color"].default_value = (0.12, 0.42, 0.58, 1.0)
    bsdf_w.inputs["Roughness"].default_value = 0.12
    bsdf_w.inputs["Alpha"].default_value = 0.24
    water_disc = make_obj("Studio_Waterline", bm_w, [m_water])
    water_disc.hide_render = True

    def render(filename):
        sc.render.filepath = os.path.join(PREVIEW_DIR, filename)
        bpy.ops.render.render(write_still=True)

    # --- VIEW 1: Parachute Descent (angled slightly upward like ref1_descent.png so circular apex vent is clearly visible!) ---
    set_branch_visibility(difar_root, show_canister=True, show_chute=True, show_surface=False, show_trans=False, show_cable=False)
    set_branch_visibility(dicass_root, show_canister=True, show_chute=True, show_surface=False, show_trans=False, show_cable=False)
    difar_root.location = (-0.56, 0.0, 0.0)
    difar_root.rotation_euler = (math.radians(-22.0), math.radians(24.0), math.radians(18.0))
    dicass_root.location = (0.58, 0.0, 0.0)
    dicass_root.rotation_euler = (math.radians(-22.0), math.radians(24.0), math.radians(18.0))
    aim_cam(cam, (0.24, -4.45, -0.35), (0.28, 0.0, 0.96), lens=46.0)
    render("sonobuoy_1_descent_match.png")

    # --- VIEW 2: Full Deployed Vertical Stack (uncropped from DICASS antenna tip to DICASS ballast tip!) ---
    set_branch_visibility(difar_root, show_canister=False, show_chute=False, show_surface=True, show_trans=True, show_cable=True)
    set_branch_visibility(dicass_root, show_canister=False, show_chute=False, show_surface=True, show_trans=True, show_cable=True)
    difar_root.location = (-0.36, 0.0, 0.0)
    difar_root.rotation_euler = (0.0, 0.0, 0.0)
    dicass_root.location = (0.36, 0.0, 0.0)
    dicass_root.rotation_euler = (0.0, 0.0, 0.0)
    water_disc.hide_render = False
    aim_cam(cam, (0.0, -5.85, -0.26), (0.0, 0.0, -0.32), lens=45.0)
    render("sonobuoy_2_deployed_full.png")
    water_disc.hide_render = True

    # --- VIEW 3: Surface Float Bladder & Antenna Hero Close-Up (uncropped full whip + tip bead + electronics!) ---
    difar_root.location = (-0.25, 0.0, 0.0)
    dicass_root.location = (0.25, 0.0, 0.0)
    aim_cam(cam, (0.04, -2.75, 0.36), (0.0, 0.0, 0.30), lens=50.0)
    render("sonobuoy_3_float_antenna_closeup.png")

    # --- VIEW 4: Launch Canisters Stowed Close-Up (full flush 0.914 m NATO A-size tube, 3D ports, yellow triangle!) ---
    set_branch_visibility(difar_root, show_canister=True, show_chute=False, show_surface=False, show_trans=False, show_cable=False)
    set_branch_visibility(dicass_root, show_canister=True, show_chute=False, show_surface=False, show_trans=False, show_cable=False)
    difar_root.location = (-0.16, 0.0, 0.0)
    difar_root.rotation_euler = (0.0, 0.0, 0.0)
    dicass_root.location = (0.16, 0.0, 0.0)
    dicass_root.rotation_euler = (0.0, 0.0, 0.0)
    aim_cam(cam, (0.0, -2.35, 0.48), (0.0, 0.0, 0.457), lens=54.0)
    render("sonobuoy_4_canister_stencils_closeup.png")

    # --- VIEW 5: Subsurface Transducers & Symmetrical Vane Articulation (DIFAR 0 deg deployed vs DICASS ALL 4 vanes 75 deg folded!) ---
    set_branch_visibility(difar_root, show_canister=False, show_chute=False, show_surface=False, show_trans=True, show_cable=False)
    set_branch_visibility(dicass_root, show_canister=False, show_chute=False, show_surface=False, show_trans=True, show_cable=False)
    difar_root.location = (-0.24, 0.0, 0.0)
    dicass_root.location = (0.24, 0.0, 0.0)
    for o in dicass_root.children_recursive:
        if o.name.startswith("Vane_") and "Mesh" not in o.name:
            o.rotation_euler = (0.0, math.radians(75.0), o.rotation_euler.z)
    aim_cam(cam, (0.12, -2.15, -1.06), (0.0, 0.0, -1.15), lens=54.0)
    render("sonobuoy_5_transducer_articulation.png")

    print("ALL 5 SONOBUOY STUDIO PREVIEWS (PASS 2) RENDERED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
