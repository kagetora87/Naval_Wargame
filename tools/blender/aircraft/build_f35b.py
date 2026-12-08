r"""
AAA Modular F-35B Lightning II (STOVL) — PASS 6 UNIFIED BLENDED SURFACE + ORTHO VERIFICATION
Target: D:\Naval Wargame\assets\aircraft\f35b\f35b.gltf

Pass 6 Architectural Breakthrough (addressing ALL 4 user silhouette points + Critic Pass 5):
  1. Unified Blended Lifting-Body Fuselage + Flush Upper Wing Plane:
     - Lowered/flattened mid-aft fuselage shoulder and raised wing roots cleanly into the upper fuselage
       shoulder (Z_wing_root_top = +0.44 m blending smoothly out of Z_spine = +0.82 m) so the upper fuselage
       deck flows 100% continuously & flush into the upper wing surfaces (ZERO vertical wall step!).
  2. True Stealth-Aligned Horizontal Stabilators (FORWARD-Swept Trailing Edge!):
     - Leading edge sweeps back ~27 deg (Y=-4.80 -> -5.95), trailing edge sweeps FORWARD ~10 deg
       (Y=-7.10 -> -6.68, parallel to main wing TE!), with a clean clipped 0.73 m tip chord.
  3. True F-35B Chopped-Back Horseshoe Canopy:
     - Replaced teardrop sin(t*pi) crown with authentic F-35B high-backed profile: sleek ~27 deg windscreen
       rising to Z=1.12 m, staying HIGH (Z=0.94 m) into the raised LiftFan spine, terminating at the back
       in a wide, near-vertical U-arched rear frame right behind the pilot's headrest (ref7/ref9!).
  4. True Rounded-Arch Curved LiftFan_Door Scoop Shell + Compact Butterfly Aux Doors:
     - LiftFan_Door is now a deeply arched, rounded-front horseshoe scoop shell (NOT a flat rectangular plank!),
       and AuxInlet_Door_L/R are compact outward-folding butterfly flaps (~50 deg open) over a recessed bay.
  5. Added Orthographic Top-Down (f35b_ortho_top.png) & Side-Profile (f35b_ortho_side.png) blueprint renders
     + fixed aft MARINES / nose decal aspect ratio, crisp geometric RAM borders, prominent EOTS chin prism,
     and visible metallic flameholder inside the 3BSD nozzle.
"""

import os
import math
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"D:\Naval Wargame\assets\aircraft\f35b"
TEX_DIR = os.path.join(OUT_DIR, "textures")
GLTF_PATH = os.path.join(OUT_DIR, "f35b.gltf")
RENDER_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"

os.makedirs(TEX_DIR, exist_ok=True)


def srgb_to_lin(c):
    return tuple(((v / 12.92) if v <= 0.04045 else (((v + 0.055) / 1.055) ** 2.4)) for v in c)


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = 'METRIC'
    scene.unit_settings.scale_length = 1.0


def save_np_png(arr, filepath, is_srgb=True):
    h, w, c = arr.shape
    arr_c = np.clip(arr, 0.0, 1.0).astype(np.float32)
    rgba = np.ones((h, w, 4), dtype=np.float32)
    rgba[:, :, :c] = arr_c
    rgba = np.flipud(rgba)
    img = bpy.data.images.new(os.path.basename(filepath), width=w, height=h, alpha=(c == 4), float_buffer=False)
    img.colorspace_settings.name = 'sRGB' if is_srgb else 'Non-Color'
    img.pixels.foreach_set(rgba.ravel())
    img.filepath_raw = filepath
    img.file_format = 'PNG'
    img.save()
    return img


def value_noise_2d(h, w, cell, seed=0):
    rng = np.random.default_rng(seed)
    gh, gw = max(2, h // cell + 2), max(2, w // cell + 2)
    grid = rng.random((gh, gw), dtype=np.float32)
    ys = np.linspace(0, gh - 2, h, endpoint=False)
    xs = np.linspace(0, gw - 2, w, endpoint=False)
    yi, xi = ys.astype(np.int32), xs.astype(np.int32)
    yf, xf = (ys - yi)[:, None], (xs - xi)[None, :]
    yf = yf * yf * (3.0 - 2.0 * yf)
    xf = xf * xf * (3.0 - 2.0 * xf)
    return ((grid[yi[:, None], xi[None, :]] * (1 - xf) + grid[yi[:, None], xi[None, :] + 1] * xf) * (1 - yf) +
            (grid[yi[:, None] + 1, xi[None, :]] * (1 - xf) + grid[yi[:, None] + 1, xi[None, :] + 1] * xf) * yf)


def height_to_normal(height, strength=1.8):
    gx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    gy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    nz = np.ones_like(height)
    nrm = np.stack([-gx, gy, nz], axis=-1)
    nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True) + 1e-8
    return nrm * 0.5 + 0.5


STROKE_FONT = {
    'A': [((0.0, 1.0), (0.5, 0.0)), ((0.5, 0.0), (1.0, 1.0)), ((0.2, 0.65), (0.8, 0.65))],
    'C': [((0.95, 0.15), (0.2, 0.15)), ((0.2, 0.15), (0.05, 0.3)), ((0.05, 0.3), (0.05, 0.7)),
          ((0.05, 0.7), (0.2, 0.85)), ((0.2, 0.85), (0.95, 0.85))],
    'E': [((0.9, 0.05), (0.1, 0.05)), ((0.1, 0.05), (0.1, 0.95)), ((0.1, 0.5), (0.75, 0.5)), ((0.1, 0.95), (0.9, 0.95))],
    'F': [((0.9, 0.05), (0.1, 0.05)), ((0.1, 0.05), (0.1, 0.95)), ((0.1, 0.5), (0.75, 0.5))],
    'I': [((0.2, 0.05), (0.8, 0.05)), ((0.5, 0.05), (0.5, 0.95)), ((0.2, 0.95), (0.8, 0.95))],
    'K': [((0.1, 0.05), (0.1, 0.95)), ((0.9, 0.05), (0.15, 0.52)), ((0.30, 0.44), (0.92, 0.95))],
    'M': [((0.05, 0.95), (0.05, 0.05)), ((0.05, 0.05), (0.5, 0.62)), ((0.5, 0.62), (0.95, 0.05)), ((0.95, 0.05), (0.95, 0.95))],
    'N': [((0.1, 0.95), (0.1, 0.05)), ((0.1, 0.05), (0.9, 0.95)), ((0.9, 0.95), (0.9, 0.05))],
    'R': [((0.1, 0.95), (0.1, 0.05)), ((0.1, 0.05), (0.78, 0.05)), ((0.78, 0.05), (0.9, 0.25)),
          ((0.9, 0.25), (0.78, 0.50)), ((0.78, 0.50), (0.1, 0.50)), ((0.50, 0.50), (0.92, 0.95))],
    'S': [((0.9, 0.12), (0.2, 0.05)), ((0.2, 0.05), (0.08, 0.25)), ((0.08, 0.25), (0.2, 0.48)),
          ((0.2, 0.48), (0.82, 0.52)), ((0.82, 0.52), (0.92, 0.75)), ((0.92, 0.75), (0.78, 0.95)), ((0.78, 0.95), (0.1, 0.88))],
    'U': [((0.1, 0.05), (0.1, 0.80)), ((0.1, 0.80), (0.3, 0.95)), ((0.3, 0.95), (0.7, 0.95)),
          ((0.7, 0.95), (0.9, 0.80)), ((0.9, 0.80), (0.9, 0.05))],
    'V': [((0.05, 0.05), (0.5, 0.95)), ((0.5, 0.95), (0.95, 0.05))],
    '0': [((0.25, 0.05), (0.75, 0.05)), ((0.75, 0.05), (0.9, 0.25)), ((0.9, 0.25), (0.9, 0.75)),
          ((0.9, 0.75), (0.75, 0.95)), ((0.75, 0.95), (0.25, 0.95)), ((0.25, 0.95), (0.1, 0.75)),
          ((0.1, 0.75), (0.1, 0.25)), ((0.1, 0.25), (0.25, 0.05))],
    '1': [((0.25, 0.20), (0.52, 0.05)), ((0.52, 0.05), (0.52, 0.95)), ((0.22, 0.95), (0.82, 0.95))],
    '2': [((0.12, 0.22), (0.30, 0.05)), ((0.30, 0.05), (0.75, 0.05)), ((0.75, 0.05), (0.90, 0.25)),
          ((0.90, 0.25), (0.10, 0.95)), ((0.10, 0.95), (0.92, 0.95))],
    '-': [((0.15, 0.50), (0.85, 0.50))],
    ' ': [],
}


def draw_aa_segment(img, x0, y0, x1, y1, thickness, color, alpha=1.0):
    h, w = img.shape[:2]
    pad = int(thickness + 3)
    c_min, c_max = max(0, int(min(x0, x1) - pad)), min(w, int(max(x0, x1) + pad + 1))
    r_min, r_max = max(0, int(min(y0, y1) - pad)), min(h, int(max(y0, y1) + pad + 1))
    if c_min >= c_max or r_min >= r_max:
        return
    yy, xx = np.mgrid[r_min:r_max, c_min:c_max].astype(np.float32)
    dx, dy = x1 - x0, y1 - y0
    l2 = dx * dx + dy * dy + 1e-8
    t = np.clip(((xx - x0) * dx + (yy - y0) * dy) / l2, 0.0, 1.0)
    dist = np.sqrt((xx - (x0 + t * dx)) ** 2 + (yy - (y0 + t * dy)) ** 2)
    cov = np.clip(thickness * 0.5 + 0.75 - dist, 0.0, 1.0) * alpha
    col3 = np.array(color[:3], dtype=np.float32)
    if img.shape[2] == 4:
        img[r_min:r_max, c_min:c_max, :3] = img[r_min:r_max, c_min:c_max, :3] * (1.0 - cov[:, :, None]) + col3 * cov[:, :, None]
        img[r_min:r_max, c_min:c_max, 3] = np.maximum(img[r_min:r_max, c_min:c_max, 3], cov)
    else:
        img[r_min:r_max, c_min:c_max] = img[r_min:r_max, c_min:c_max] * (1.0 - cov[:, :, None]) + col3 * cov[:, :, None]


def draw_vector_text(img, text, r0, c0, char_h, char_w, thickness, color, alpha=1.0, spacing=1.28):
    cx = float(c0)
    for ch in text.upper():
        for (ax, ay), (bx, by) in STROKE_FONT.get(ch, []):
            draw_aa_segment(img, cx + ax * char_w, r0 + ay * char_h,
                            cx + bx * char_w, r0 + by * char_h, thickness, color, alpha)
        cx += char_w * spacing


def draw_us_roundel_aa(alb, rc, cc, rad_px, color_bar, color_bg):
    h, w = alb.shape[:2]
    c_bar = np.array(color_bar, dtype=np.float32)
    c_bg = np.array(color_bg, dtype=np.float32)
    bh = max(4, int(rad_px * 0.36))
    bw = int(rad_px * 2.05)
    alb[max(0, rc - bh):min(h, rc + bh), max(0, cc - bw):min(w, cc + bw), :3] = c_bar
    if alb.shape[2] == 4:
        alb[max(0, rc - bh):min(h, rc + bh), max(0, cc - bw):min(w, cc + bw), 3] = 1.0
    bh2 = max(2, int(rad_px * 0.14))
    alb[max(0, rc - bh2):min(h, rc + bh2), max(0, cc - bw + 3):min(w, cc + bw - 3), :3] = c_bg
    yy, xx = np.ogrid[:h, :w]
    d2 = (yy - rc) ** 2 + (xx - cc) ** 2
    mask_o = d2 <= rad_px ** 2
    mask_i = d2 <= (rad_px * 0.84) ** 2
    alb[mask_o, :3] = c_bar
    if alb.shape[2] == 4:
        alb[mask_o, 3] = 1.0
    alb[mask_i, :3] = c_bg
    pts = []
    for i in range(10):
        ang = -math.pi * 0.5 + i * math.pi / 5.0
        rr = rad_px * (0.80 if i % 2 == 0 else 0.32)
        pts.append((cc + rr * math.cos(ang), rc + rr * math.sin(ang)))
    r_min, r_max = max(0, int(rc - rad_px)), min(h, int(rc + rad_px + 1))
    c_min, c_max = max(0, int(cc - rad_px)), min(w, int(cc + rad_px + 1))
    gy, gx = np.mgrid[r_min:r_max, c_min:c_max]
    inside = np.zeros_like(gx, dtype=bool)
    for i in range(len(pts)):
        x1, y1 = pts[i]
        x2, y2 = pts[(i + 1) % len(pts)]
        inside ^= ((y1 > gy) != (y2 > gy)) & (gx < (x2 - x1) * (gy - y1) / ((y2 - y1) + 1e-9) + x1)
    alb[r_min:r_max, c_min:c_max, :3][inside] = c_bar


HGV_SRGB    = (0.295, 0.312, 0.334)
RAM_SRGB    = (0.460, 0.478, 0.500)
MARK_SRGB   = (0.565, 0.582, 0.605)
RADOME_SRGB = (0.265, 0.280, 0.300)


def generate_f35b_textures():
    """4096x4096 Metallic Have Glass V PBR skin with crisp rectilinear RAM panels, forward-swept stabilator RAM & proper decal aspect ratios."""
    S = 4096
    nc = value_noise_2d(S, S, 260, seed=911)
    nm = value_noise_2d(S, S, 64, seed=912)
    nf = value_noise_2d(S, S, 12, seed=913)

    base = np.array(HGV_SRGB, dtype=np.float32)
    ram_tape = np.array(RAM_SRGB, dtype=np.float32)
    alb = np.ones((S, S, 3), dtype=np.float32) * base
    alb += (nc[:, :, None] - 0.5) * 0.028 + (nm[:, :, None] - 0.5) * 0.014 + (nf[:, :, None] - 0.5) * 0.005

    height = np.ones((S, S), dtype=np.float32) * 0.5 + (nm - 0.5) * 0.014 + (nf - 0.5) * 0.006
    ao = np.ones((S, S), dtype=np.float32) * (0.96 + (nc - 0.5) * 0.05)
    rough = np.ones((S, S), dtype=np.float32) * 0.39 + (nc - 0.5) * 0.10 + (nm - 0.5) * 0.04
    metal = np.ones((S, S), dtype=np.float32) * 0.43 + (nc - 0.5) * 0.06

    def x_to_c(xm): return (xm + 5.60) / 11.20 * S
    def y_to_r(ym): return (1.0 - (ym + 7.60) / 15.20) * S

    def shade_panel_rect(x0, y0, x1, y1, d_alb=0.0, d_rough=0.0, d_metal=0.0):
        c0, c1 = int(np.clip(min(x_to_c(x0), x_to_c(x1)), 0, S)), int(np.clip(max(x_to_c(x0), x_to_c(x1)), 0, S))
        r0, r1 = int(np.clip(min(y_to_r(y0), y_to_r(y1)), 0, S)), int(np.clip(max(y_to_r(y0), y_to_r(y1)), 0, S))
        alb[r0:r1, c0:c1] += d_alb
        rough[r0:r1, c0:c1] += d_rough
        metal[r0:r1, c0:c1] += d_metal

    for sgn in (-1, 1):
        shade_panel_rect(sgn * 1.42, -3.1, sgn * 5.4,  1.6, d_alb=-0.040, d_rough=0.09, d_metal=-0.03)
        shade_panel_rect(sgn * 1.55, -2.2, sgn * 4.9, -1.6, d_alb=-0.012, d_rough=-0.02, d_metal=0.03)
        shade_panel_rect(sgn * 0.85, -7.3, sgn * 3.4, -4.7, d_alb=-0.036, d_rough=0.08, d_metal=-0.03)
        shade_panel_rect(sgn * 0.10, -4.6, sgn * 0.9, -0.7, d_alb= 0.008, d_rough=-0.03, d_metal=0.05)

    def draw_ram_tape(x0, y0, x1, y1, width_m=0.044, sawtooth=False, tooth_len_m=0.18, tooth_amp_m=0.018, dark_seam=True):
        c0, r0 = x_to_c(x0), y_to_r(y0)
        c1, r1 = x_to_c(x1), y_to_r(y1)
        dist_m = math.hypot(x1 - x0, y1 - y0)
        if dist_m < 1e-4:
            return
        px_per_m = S / 11.20
        half_w = max(2, int(width_m * 0.5 * px_per_m))
        ang = math.atan2(r1 - r0, c1 - c0) + math.pi * 0.5
        nx, ny = math.cos(ang), math.sin(ang)
        steps = max(4, int(math.hypot(c1 - c0, r1 - r0) * 1.2))
        amp_px = tooth_amp_m * px_per_m
        for s in range(steps + 1):
            t = s / steps
            cc = c0 + (c1 - c0) * t
            rr = r0 + (r1 - r0) * t
            if sawtooth:
                phase = ((t * dist_m) / tooth_len_m) % 1.0
                # Crisp rectilinear stepped/sawtooth F-35 stealth tape (NOT wavy worms!)
                tri = (phase * 4.0 - 1.0) if phase < 0.5 else (3.0 - phase * 4.0)
                cc += nx * tri * amp_px
                rr += ny * tri * amp_px
            ci, ri = int(cc), int(rr)
            ra, rb = max(0, ri - half_w), min(S, ri + half_w + 1)
            ca, cb = max(0, ci - half_w), min(S, ci + half_w + 1)
            alb[ra:rb, ca:cb] = ram_tape + (nm[ra:rb, ca:cb, None] - 0.5) * 0.010
            rough[ra:rb, ca:cb] = 0.50
            metal[ra:rb, ca:cb] = 0.22
            height[ra:rb, ca:cb] = 0.55
            if dark_seam:
                sra, srb = max(0, ri - 2), min(S, ri + 2)
                sca, scb = max(0, ci - 2), min(S, ci + 2)
                alb[sra:srb, sca:scb] = base * 0.52
                height[sra:srb, sca:scb] = 0.36
                ao[sra:srb, sca:scb] = 0.72

    # 1. Crisp sawtooth radome collar (Y = +5.75 m)
    draw_ram_tape(-0.92, 5.75, 0.92, 5.75, width_m=0.048, sawtooth=True, tooth_len_m=0.22, tooth_amp_m=0.024)
    for sgn in (-1, 1):
        draw_ram_tape(sgn * 0.40, 5.75, sgn * 0.80, 5.15, width_m=0.034, sawtooth=False, dark_seam=True)

    # 2. Dorsal LiftFan horseshoe, AuxInlet & LERX RAM borders
    draw_ram_tape(-0.66, 0.85, 0.66, 0.85, width_m=0.044, sawtooth=False, dark_seam=True)
    draw_ram_tape(-0.66, -0.45, 0.66, -0.45, width_m=0.044, sawtooth=False, dark_seam=True)
    draw_ram_tape(0.0, 0.85, 0.0, -0.45, width_m=0.028, sawtooth=False, dark_seam=True)
    for sgn in (-1, 1):
        draw_ram_tape(sgn * 0.66, 2.25, sgn * 0.66, -0.45, width_m=0.044, sawtooth=True, tooth_len_m=0.18, tooth_amp_m=0.016)
        draw_ram_tape(sgn * 0.66, 2.15, sgn * 1.42, 1.50, width_m=0.040, sawtooth=True, tooth_len_m=0.18, tooth_amp_m=0.016)
        draw_ram_tape(sgn * 0.68, 0.50, sgn * 1.48, 0.15, width_m=0.036, sawtooth=False, dark_seam=True)

    # 3. Crisp Nested Rectilinear Dorsal Engine-Bay Hatches (ref9!)
    for sgn in (-1, 1):
        draw_ram_tape(sgn * 0.94, -0.65, sgn * 0.94, -4.55, width_m=0.044, sawtooth=True, tooth_len_m=0.20, tooth_amp_m=0.018)
        draw_ram_tape(sgn * 0.56, -0.85, sgn * 0.56, -4.35, width_m=0.034, sawtooth=False, dark_seam=True)
        draw_ram_tape(sgn * 0.22, -0.85, sgn * 0.22, -4.35, width_m=0.034, sawtooth=False, dark_seam=True)
        for yb in (-1.30, -2.00, -2.70, -3.40, -4.10):
            draw_ram_tape(sgn * 0.22, yb, sgn * 0.94, yb, width_m=0.038, sawtooth=False, dark_seam=True)
        for y_a, y_b in ((-1.52, -1.86), (-2.92, -3.26)):
            draw_ram_tape(sgn * 0.34, y_a, sgn * 0.80, y_a, width_m=0.026, sawtooth=False)
            draw_ram_tape(sgn * 0.34, y_b, sgn * 0.80, y_b, width_m=0.026, sawtooth=False)
    for yb in (-0.65, -2.35, -3.75, -4.55):
        draw_ram_tape(-0.94, yb, 0.94, yb, width_m=0.044, sawtooth=False, dark_seam=True)
    draw_ram_tape(-0.82, -5.35, 0.82, -5.35, width_m=0.044, sawtooth=True, tooth_len_m=0.18, tooth_amp_m=0.018)

    # 4. Wing & Forward-Swept-TE Stabilator Dual-Tone RAM Borders + Control-Surface Hinge Grooves
    for sgn in (-1, 1):
        draw_ram_tape(sgn * 1.25,  1.54, sgn * 5.30, -1.18, width_m=0.078, sawtooth=False, dark_seam=False)
        draw_ram_tape(sgn * 1.25, -2.98, sgn * 5.28, -2.06, width_m=0.066, sawtooth=False, dark_seam=False)
        draw_ram_tape(sgn * 1.48, -2.14, sgn * 5.12, -1.66, width_m=0.036, sawtooth=False, dark_seam=True)
        draw_ram_tape(sgn * 1.56,  0.86, sgn * 5.16, -1.36, width_m=0.036, sawtooth=False, dark_seam=True)
        draw_ram_tape(sgn * 2.15,  0.30, sgn * 2.15, -2.12, width_m=0.038, sawtooth=False, dark_seam=True)
        draw_ram_tape(sgn * 3.35, -0.45, sgn * 3.35, -1.94, width_m=0.036, sawtooth=False, dark_seam=True)
        draw_ram_tape(sgn * 2.15, -0.95, sgn * 3.35, -1.25, width_m=0.030, sawtooth=False, dark_seam=True)
        # Forward-swept-TE horizontal stabilator RAM borders (root -4.80..-7.10, tip -5.95..-6.68!)
        draw_ram_tape(sgn * 0.86, -4.80, sgn * 3.32, -5.95, width_m=0.070, sawtooth=False, dark_seam=False)
        draw_ram_tape(sgn * 0.86, -7.10, sgn * 3.32, -6.68, width_m=0.062, sawtooth=False, dark_seam=False)
        draw_ram_tape(sgn * 3.30, -5.95, sgn * 3.30, -6.68, width_m=0.056, sawtooth=False, dark_seam=False)

    r_rad = int(np.clip(y_to_r(5.75), 0, S))
    alb[:r_rad, :] = np.array(RADOME_SRGB, dtype=np.float32) + (nm[:r_rad, :, None] - 0.5) * 0.012
    rough[:r_rad, :] = 0.48
    metal[:r_rad, :] = 0.16

    orm = np.stack([np.clip(ao, 0, 1), np.clip(rough, 0.20, 0.90), np.clip(metal, 0, 1)], axis=-1)
    nrm = height_to_normal(height, 1.8)
    p_alb = os.path.join(TEX_DIR, "f35b_skin_albedo.png")
    p_nrm = os.path.join(TEX_DIR, "f35b_skin_normal.png")
    p_orm = os.path.join(TEX_DIR, "f35b_skin_orm.png")
    save_np_png(alb, p_alb, True)
    save_np_png(nrm, p_nrm, False)
    save_np_png(orm, p_orm, False)

    # --- 1024x1024 OUTBOARD & CLEAN INBOARD VERTICAL TAIL TEXTURES ---
    T = 1024
    tn = value_noise_2d(T, T, 56, seed=921)
    t_in = np.ones((T, T, 3), dtype=np.float32) * base + (tn[:, :, None] - 0.5) * 0.022
    t_in[:, :54] = ram_tape
    t_in[:, -46:] = ram_tape
    t_in[:48, :] = ram_tape
    r_col = int(T * 0.66)
    t_in[:, r_col:r_col + 18] = ram_tape
    t_in[:, r_col + 7:r_col + 11] = base * 0.48
    p_tail_in = os.path.join(TEX_DIR, "f35b_tail_inboard.png")
    save_np_png(t_in, p_tail_in, True)

    t_out = t_in.copy()
    draw_vector_text(t_out, "VK", 210, 210, char_h=150, char_w=95, thickness=18, color=MARK_SRGB, alpha=0.92)
    draw_vector_text(t_out, "MARINES", 470, 115, char_h=72, char_w=42, thickness=9, color=MARK_SRGB, alpha=0.90)
    draw_vector_text(t_out, "VMFA-121", 585, 118, char_h=58, char_w=34, thickness=7.5, color=MARK_SRGB, alpha=0.88)
    draw_vector_text(t_out, "01", 700, 255, char_h=105, char_w=64, thickness=14, color=MARK_SRGB, alpha=0.92)
    p_tail_out = os.path.join(TEX_DIR, "f35b_tail_albedo.png")
    save_np_png(t_out, p_tail_out, True)

    # --- 1024x512 TRANSPARENT FUSELAGE-SIDE MARKINGS (True 1:1 Aspect Ratio — ZERO vertical squashing!) ---
    dh, dw = 512, 1024
    dec = np.zeros((dh, dw, 4), dtype=np.float32)
    # Zone 1 (u=0.00..0.33, 338x512 px mapped to 1.15m x 0.44m -> compensate taller char_h so 1:1 in 3D!)
    draw_us_roundel_aa(dec, rc=315, cc=165, rad_px=58, color_bar=MARK_SRGB, color_bg=HGV_SRGB)
    draw_vector_text(dec, "RESCUE", 95, 48, char_h=72, char_w=19, thickness=5.5, color=MARK_SRGB, alpha=0.92)
    draw_aa_segment(dec, 44, 182, 205, 182, 5.5, MARK_SRGB, 0.90)
    draw_aa_segment(dec, 272, 95, 308, 185, 5.0, MARK_SRGB, 0.92)
    draw_aa_segment(dec, 308, 185, 236, 185, 5.0, MARK_SRGB, 0.92)
    draw_aa_segment(dec, 236, 185, 272, 95, 5.0, MARK_SRGB, 0.92)
    # Zone 2 (u=0.35..0.67): Intake flank — VMFA-121 ONLY
    draw_vector_text(dec, "VMFA-121", 190, 372, char_h=115, char_w=28, thickness=8.0, color=MARK_SRGB, alpha=0.92)
    # Zone 3 (u=0.69..1.00): Aft flank — MARINES ONLY (compensated aspect ratio -> crisp tall letters!)
    draw_vector_text(dec, "MARINES", 190, 722, char_h=125, char_w=31, thickness=8.5, color=MARK_SRGB, alpha=0.92)
    p_decal = os.path.join(TEX_DIR, "f35b_side_decals.png")
    save_np_png(dec, p_decal, True)

    # --- 512x256 20"x8" PANORAMIC COCKPIT DISPLAY (PCD) ---
    ph, pw = 256, 512
    pcd = np.ones((ph, pw, 3), dtype=np.float32) * np.array([0.02, 0.035, 0.04], dtype=np.float32)
    c_em = np.array([0.10, 0.78, 0.50], dtype=np.float32)
    c_cy = np.array([0.14, 0.62, 0.88], dtype=np.float32)
    c_am = np.array([0.90, 0.65, 0.14], dtype=np.float32)
    pcd[12:16, 14:pw-14] = c_em * 0.55
    pcd[ph-16:ph-12, 14:pw-14] = c_em * 0.55
    pcd[12:ph-12, 14:18] = c_em * 0.55
    pcd[12:ph-12, pw-18:pw-14] = c_em * 0.55
    pcd[12:ph-12, pw//2-2:pw//2+2] = c_em * 0.65
    pcd[ph//2-1:ph//2+2, 34:pw//2-22] = c_cy
    for dy in (-44, -22, 22, 44):
        pcd[ph//2+dy-1:ph//2+dy+1, 88:pw//2-76] = c_em * 0.80
    yy, xx = np.ogrid[:ph, :pw]
    rc_r, cc_r = ph // 2 + 12, int(pw * 0.75)
    dist = np.sqrt((yy - rc_r) ** 2 + (xx - cc_r) ** 2)
    for rad in (28, 56, 84):
        pcd[np.abs(dist - rad) < 1.5] = c_em * 0.70
    pcd[rc_r-35:rc_r-27, cc_r+20:cc_r+28] = c_am
    pcd[rc_r-55:rc_r-47, cc_r-32:cc_r-24] = c_am
    p_pcd = os.path.join(TEX_DIR, "f35b_pcd_display.png")
    save_np_png(pcd, p_pcd, True)

    return p_alb, p_nrm, p_orm, p_tail_out, p_tail_in, p_decal, p_pcd


def get_or_create_ao_group():
    name = "glTF Material Output"
    if name in bpy.data.node_groups:
        return bpy.data.node_groups[name]
    ng = bpy.data.node_groups.new(name, 'ShaderNodeTree')
    ng.interface.new_socket("Occlusion", in_out='INPUT', socket_type='NodeSocketFloat')
    ng.nodes.new("NodeGroupInput")
    return ng


def make_tex_mat(name, p_alb, p_nrm, p_orm, nrm_strength=0.82):
    m = bpy.data.materials.new(name)
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    t_alb = nt.nodes.new("ShaderNodeTexImage")
    t_alb.image = bpy.data.images.load(p_alb, check_existing=True)
    t_alb.image.colorspace_settings.name = 'sRGB'
    nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])

    t_orm = nt.nodes.new("ShaderNodeTexImage")
    t_orm.image = bpy.data.images.load(p_orm, check_existing=True)
    t_orm.image.colorspace_settings.name = 'Non-Color'
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(t_orm.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])

    ao_grp = nt.nodes.new("ShaderNodeGroup")
    ao_grp.node_tree = get_or_create_ao_group()
    nt.links.new(sep.outputs["Red"], ao_grp.inputs["Occlusion"])

    t_nrm = nt.nodes.new("ShaderNodeTexImage")
    t_nrm.image = bpy.data.images.load(p_nrm, check_existing=True)
    t_nrm.image.colorspace_settings.name = 'Non-Color'
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nmap.inputs["Strength"].default_value = nrm_strength
    nt.links.new(t_nrm.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def make_simple_tex_mat(name, p_alb, rough=0.39, metal=0.43, emis_strength=0.0, use_alpha=False):
    m = bpy.data.materials.new(name)
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    t_alb = nt.nodes.new("ShaderNodeTexImage")
    t_alb.image = bpy.data.images.load(p_alb, check_existing=True)
    t_alb.image.colorspace_settings.name = 'sRGB'
    nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])
    if use_alpha:
        nt.links.new(t_alb.outputs["Alpha"], bsdf.inputs["Alpha"])
        if hasattr(m, "blend_method"):
            m.blend_method = 'BLEND'
    if emis_strength > 0.0 and "Emission Color" in bsdf.inputs:
        nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Emission Color"])
        bsdf.inputs["Emission Strength"].default_value = emis_strength
        if "Coat Weight" in bsdf.inputs:
            bsdf.inputs["Coat Weight"].default_value = 0.9
            bsdf.inputs["Coat Roughness"].default_value = 0.04
    return m


def make_solid_mat(name, col_srgb, rough=0.39, metal=0.43, alpha=1.0, coat=0.0, ior=1.50, emis_srgb=None):
    m = bpy.data.materials.new(name)
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*srgb_to_lin(col_srgb), 1.0)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    if "IOR" in b.inputs:
        b.inputs["IOR"].default_value = ior
    if alpha < 0.999:
        b.inputs["Alpha"].default_value = alpha
        if hasattr(m, "blend_method"):
            m.blend_method = 'BLEND'
    if coat > 0.0 and "Coat Weight" in b.inputs:
        b.inputs["Coat Weight"].default_value = coat
        b.inputs["Coat Roughness"].default_value = 0.012
        b.inputs["Coat IOR"].default_value = 1.78
    if emis_srgb is not None and "Emission Color" in b.inputs:
        b.inputs["Emission Color"].default_value = (*srgb_to_lin(emis_srgb), 1.0)
        b.inputs["Emission Strength"].default_value = 2.0
    return m


def make_empty(name, loc=(0, 0, 0), rot=(0, 0, 0), parent=None, size=0.20):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = 'PLAIN_AXES'
    e.empty_display_size = size
    e.location = loc
    e.rotation_euler = rot
    bpy.context.collection.objects.link(e)
    if parent is not None:
        e.parent = parent
    return e


def add_cylinder(bm, p0, p1, r0, r1, segs=24, mat_idx=0, cap_ends=True):
    p0, p1 = Vector(p0), Vector(p1)
    axis = p1 - p0
    if axis.length < 1e-6:
        return
    z_dir = axis.normalized()
    up = Vector((0, 0, 1)) if abs(z_dir.z) < 0.95 else Vector((1, 0, 0))
    x_dir = up.cross(z_dir).normalized()
    y_dir = z_dir.cross(x_dir).normalized()
    ring0, ring1 = [], []
    for i in range(segs):
        a = 2.0 * math.pi * i / segs
        rad = x_dir * math.cos(a) + y_dir * math.sin(a)
        ring0.append(bm.verts.new(p0 + rad * r0))
        ring1.append(bm.verts.new(p1 + rad * r1))
    for i in range(segs):
        inext = (i + 1) % segs
        f = bm.faces.new((ring0[i], ring0[inext], ring1[inext], ring1[i]))
        f.material_index = mat_idx
        f.smooth = True
    if cap_ends:
        bm.faces.new(list(reversed(ring0))).material_index = mat_idx
        bm.faces.new(ring1).material_index = mat_idx


def add_swept_ribbon_arch(bm, pts, width_y=0.056, thick_r=0.024, mat_idx=17):
    rings = []
    n = len(pts)
    for i, p in enumerate(pts):
        tang = (pts[min(n - 1, i + 1)] - pts[max(0, i - 1)]).normalized()
        side = Vector((0, 1, 0))
        norm = tang.cross(side).normalized()
        if norm.z < 0 and abs(p.x) < 0.25:
            norm = -norm
        hy, hr = width_y * 0.5, thick_r * 0.5
        prof = [
            p + side * hy + norm * (hr * 0.6),
            p + side * (hy * 0.6) + norm * hr,
            p - side * (hy * 0.6) + norm * hr,
            p - side * hy + norm * (hr * 0.6),
            p - side * hy - norm * (hr * 0.6),
            p - side * (hy * 0.6) - norm * hr,
            p + side * (hy * 0.6) - norm * hr,
            p + side * hy - norm * (hr * 0.6),
        ]
        rings.append([bm.verts.new(v) for v in prof])
    for i in range(n - 1):
        ra, rb = rings[i], rings[i + 1]
        for k in range(8):
            kn = (k + 1) % 8
            f = bm.faces.new((ra[k], ra[kn], rb[kn], rb[k]))
            f.material_index = mat_idx
            f.smooth = True


def add_sculpted_tire(bm, center, radius, half_width, mat_tire=6, mat_hub=18, mat_brake=2):
    cx, cy, cz = center
    segs_a = 30
    prof = [
        (0.0,               0.0,             mat_hub),
        (half_width * 0.66, radius * 0.48,   mat_hub),
        (half_width * 0.78, radius * 0.56,   mat_brake),
        (half_width * 0.96, radius * 0.72,   mat_tire),
        (half_width * 1.00, radius * 0.92,   mat_tire),
        (half_width * 0.84, radius * 1.00,   mat_tire),
        (-half_width * 0.84, radius * 1.00,  mat_tire),
        (-half_width * 1.00, radius * 0.92,  mat_tire),
        (-half_width * 0.96, radius * 0.72,  mat_tire),
        (-half_width * 0.78, radius * 0.56,  mat_brake),
        (-half_width * 0.66, radius * 0.48,  mat_hub),
        (0.0,               0.0,             mat_hub),
    ]
    rings = []
    for xo, rad, _ in prof[1:-1]:
        ring = [bm.verts.new(Vector((cx + xo, cy + rad * math.cos(2.0 * math.pi * k / segs_a),
                                     cz + rad * math.sin(2.0 * math.pi * k / segs_a)))) for k in range(segs_a)]
        rings.append(ring)
    for r_i in range(len(rings) - 1):
        ra, rb = rings[r_i], rings[r_i + 1]
        mi = prof[r_i + 1][2]
        for k in range(segs_a):
            kn = (k + 1) % segs_a
            f = bm.faces.new((ra[k], ra[kn], rb[kn], rb[k]))
            f.material_index = mi
            f.smooth = True
    bm.faces.new(list(reversed(rings[0]))).material_index = mat_hub
    bm.faces.new(rings[-1]).material_index = mat_hub
    for sgn_x in (-1, 1):
        add_cylinder(bm, (cx + sgn_x * half_width * 0.62, cy, cz),
                     (cx + sgn_x * half_width * 0.76, cy, cz),
                     radius * 0.16, radius * 0.11, segs=12, mat_idx=mat_brake)
        for sp in range(8):
            sa = 2.0 * math.pi * sp / 8.0
            add_cylinder(bm, (cx + sgn_x * half_width * 0.64, cy + radius * 0.31 * math.cos(sa), cz + radius * 0.31 * math.sin(sa)),
                         (cx + sgn_x * half_width * 0.72, cy + radius * 0.31 * math.cos(sa), cz + radius * 0.31 * math.sin(sa)),
                         radius * 0.042, radius * 0.042, segs=8, mat_idx=mat_brake)


def add_beveled_box(bm, center, size, bevel=0.008, mat_idx=0, rot_euler=None, segs=2):
    ret = bmesh.ops.create_cube(bm, size=1.0)
    verts = ret["verts"]
    sx, sy, sz = size
    cx, cy, cz = center
    rot_m = Euler(rot_euler, 'XYZ').to_matrix() if rot_euler is not None else Matrix.Identity(3)
    for v in verts:
        v.co = (rot_m @ Vector((v.co.x * sx, v.co.y * sy, v.co.z * sz))) + Vector((cx, cy, cz))
    for f in {f for v in verts for f in v.link_faces}:
        f.material_index = mat_idx
        f.smooth = True
    edges = list({e for v in verts for e in v.link_edges})
    if bevel > 0.0:
        res = bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=segs, affect='EDGES', clamp_overlap=True)
        for f in res.get("faces", []):
            f.material_index = mat_idx
            f.smooth = True


def add_planar_uv(bm):
    uv_layer = bm.loops.layers.uv.verify()
    for f in bm.faces:
        for loop in f.loops:
            co = loop.vert.co
            u = (co.x + 5.60) / 11.20
            v = (co.y + 7.60) / 15.20
            loop[uv_layer].uv = (u, v)


def finalize_obj(bm, name, mats, parent=None, loc=(0, 0, 0), rot=(0, 0, 0),
                 split_sharp_angle=48.0, use_planar_uv=True):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if use_planar_uv:
        add_planar_uv(bm)
    if split_sharp_angle is not None:
        thresh = math.radians(split_sharp_angle)
        sharp_edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > thresh]
        if sharp_edges:
            bmesh.ops.split_edges(bm, edges=sharp_edges)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    for m in mats:
        mesh.materials.append(m)
    obj = bpy.data.objects.new(name, mesh)
    obj.location = loc
    obj.rotation_euler = rot
    bpy.context.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


# --- TRUE F-35B CHOPPED-BACK HIGH-SPINE CANOPY CURVE (ref7 & ref9 — NO teardrop taper!) ---
def cockpit_sill(t):
    """
    t in [0..1] from sleek forward windscreen nose (Y=+5.10) to wide near-vertical rear arch (Y=+2.42).
    Unlike a teardrop canopy, the F-35B canopy STAYS HIGH (z_crown=0.92 at t=1.0) and WIDE (hw=0.56 at t=1.0)
    right into the raised LiftFan dorsal hump!
    """
    y = 5.10 - 2.68 * t
    # Sleek triangular-raked nose widening rapidly to 1.28 m shoulders & STAYING WIDE (1.12 m) at the rear arch!
    if t < 0.48:
        hw = 0.055 + 0.595 * math.pow(math.sin((t / 0.48) * math.pi * 0.5), 0.72)
    else:
        u = (t - 0.48) / 0.52
        hw = 0.650 - 0.095 * (u * u)  # Stays wide (0.555 m half-width!) all the way to the rear LiftFan bulkhead!
    z_sill = 0.40 + 0.34 * math.pow(t, 0.85)  # Rises smoothly from Z=0.40 at nose to Z=0.74 at rear sill
    # Crown rises at ~27 deg windscreen rake to Z=1.10 at t=0.46, then STAYS HIGH to Z=0.93 at rear arch (t=1.0)!
    if t < 0.46:
        u = t / 0.46
        z_crown = z_sill + 0.53 * math.pow(math.sin(u * math.pi * 0.5), 0.78)
    else:
        u = (t - 0.46) / 0.54
        # Gentle flat crown sloping smoothly from Z=1.10 -> Z=0.92 flush with LiftFan door crown!
        z_crown = (1.10 * (1.0 - u) + 0.92 * u) + 0.035 * math.sin(u * math.pi)
    return y, hw, z_sill, z_crown


def build_airfoil_surface(bm, root_le, root_te, tip_le, tip_te, root_t, tip_t,
                          mat_idx=0, n_span=6, up_vec=None, set_local_uv=False,
                          mat_idx_neg=None, flip_u_pos=True):
    up = Vector((0, 0, 1)) if up_vec is None else up_vec.normalized()
    uv_layer = bm.loops.layers.uv.verify() if set_local_uv else None
    rings = []
    u_fracs = [0.0, 0.22, 0.48, 0.78, 1.0, 0.78, 0.48, 0.22]
    for i in range(n_span + 1):
        f = i / n_span
        p_le = root_le.lerp(tip_le, f)
        p_te = root_te.lerp(tip_te, f)
        ht = (root_t * (1.0 - f) + tip_t * f) * 0.5
        c_vec = p_te - p_le
        pts = [
            p_le,
            p_le + c_vec * 0.22 + up * (ht * 0.85),
            p_le + c_vec * 0.48 + up * ht,
            p_le + c_vec * 0.78 + up * (ht * 0.52),
            p_te,
            p_le + c_vec * 0.78 - up * (ht * 0.52),
            p_le + c_vec * 0.48 - up * ht,
            p_le + c_vec * 0.22 - up * (ht * 0.85),
        ]
        rings.append([bm.verts.new(p) for p in pts])
    for i in range(n_span):
        ra, rb = rings[i], rings[i + 1]
        v0, v1 = i / n_span, (i + 1) / n_span
        for k in range(8):
            kn = (k + 1) % 8
            face = bm.faces.new((ra[k], ra[kn], rb[kn], rb[k]))
            face.material_index = (mat_idx_neg if (mat_idx_neg is not None and k >= 4) else mat_idx)
            face.smooth = True
            if set_local_uv:
                if (k < 4) == flip_u_pos:
                    u0, u1 = 1.0 - u_fracs[k], 1.0 - u_fracs[kn]
                else:
                    u0, u1 = u_fracs[k], u_fracs[kn]
                uvs = [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]
                for lp, uv in zip(face.loops, uvs):
                    lp[uv_layer].uv = uv
    bm.faces.new(rings[-1]).material_index = mat_idx_neg if mat_idx_neg is not None else mat_idx
    bm.faces.new(list(reversed(rings[0]))).material_index = mat_idx_neg if mat_idx_neg is not None else mat_idx


def build_f35b():
    reset_scene()
    p_alb, p_nrm, p_orm, p_tail_out, p_tail_in, p_decal, p_pcd = generate_f35b_textures()

    m_skin     = make_tex_mat("Mat_F35B_Skin", p_alb, p_nrm, p_orm, nrm_strength=0.82)
    m_hgv      = make_solid_mat("Mat_F35B_HaveGlassSolid", HGV_SRGB, rough=0.39, metal=0.43)
    m_dark     = make_solid_mat("Mat_F35B_DarkMetal", (0.20, 0.21, 0.23), rough=0.36, metal=0.82)
    m_cavity   = make_solid_mat("Mat_F35B_DeepCavity", (0.04, 0.042, 0.048), rough=0.92, metal=0.10)
    m_baywhite = make_solid_mat("Mat_F35B_BayWhite", (0.85, 0.86, 0.87), rough=0.36, metal=0.08)
    m_chrome   = make_solid_mat("Mat_F35B_OleoChrome", (0.88, 0.90, 0.92), rough=0.08, metal=0.96)
    m_tire     = make_solid_mat("Mat_F35B_TireRubber", (0.19, 0.20, 0.215), rough=0.78, metal=0.04)
    m_nozzle   = make_solid_mat("Mat_F35B_TitaniumNozzle", (0.26, 0.27, 0.29), rough=0.28, metal=0.88)
    m_glass    = make_solid_mat("Mat_F35B_EnameledGlass", (0.35, 0.30, 0.23), rough=0.014, metal=0.22, alpha=0.36, coat=1.0, ior=1.56)
    m_eots     = make_solid_mat("Mat_F35B_EotsGlass", (0.50, 0.34, 0.16), rough=0.025, metal=0.48, coat=1.0, ior=1.68)
    m_cockpit  = make_solid_mat("Mat_F35B_CockpitDark", (0.20, 0.22, 0.245), rough=0.68, metal=0.16)
    m_pcd      = make_simple_tex_mat("Mat_F35B_GlassDisplay", p_pcd, rough=0.08, metal=0.15, emis_strength=1.6)
    m_slime    = make_solid_mat("Mat_F35B_SlimeLight", (0.76, 0.85, 0.62), rough=0.28, metal=0.08, emis_srgb=(0.55, 0.64, 0.42))
    m_ejhandle = make_solid_mat("Mat_F35B_EjectYellow", (0.94, 0.76, 0.08), rough=0.35, metal=0.10)
    m_tail_out = make_simple_tex_mat("Mat_F35B_TailOutboard", p_tail_out, rough=0.39, metal=0.43)
    m_ceramic  = make_solid_mat("Mat_F35B_CeramicLiner", (0.36, 0.37, 0.39), rough=0.56, metal=0.32)
    m_harness  = make_solid_mat("Mat_F35B_HarnessOlive", (0.32, 0.34, 0.27), rough=0.76, metal=0.05)
    m_bezel    = make_solid_mat("Mat_F35B_CanopyBezel", (0.23, 0.245, 0.265), rough=0.38, metal=0.30)
    m_wheelhub = make_solid_mat("Mat_F35B_WheelHub", (0.58, 0.60, 0.63), rough=0.32, metal=0.78)
    m_decal    = make_simple_tex_mat("Mat_F35B_SideDecals", p_decal, rough=0.42, metal=0.28, use_alpha=True)
    m_tail_in  = make_simple_tex_mat("Mat_F35B_TailInboard", p_tail_in, rough=0.39, metal=0.43)

    all_mats = [m_skin, m_hgv, m_dark, m_cavity, m_baywhite, m_chrome, m_tire, m_nozzle,
                m_glass, m_eots, m_cockpit, m_pcd, m_slime, m_ejhandle, m_tail_out, m_ceramic,
                m_harness, m_bezel, m_wheelhub, m_decal, m_tail_in]
    root = make_empty("F35B", loc=(0, 0, 0), size=0.45)

    # =========================================================================
    # 1. UNIFIED BLENDED LIFTING-BODY FUSELAGE (gentle continuous upper slope -> FLUSH wings!)
    # =========================================================================
    bm = bmesh.new()

    def fuse_station(y, hw_c, z_c, hw_t, z_t, hw_b, z_b):
        # 24-vert smooth blended lifting-body cross-section:
        # Upper deck slopes GENTLY from spine (0, z_t) out to high wing-chine (hw_c, z_c) — ZERO vertical cliff!
        return [
            ( 0.00,       y, z_t),
            ( hw_t*0.38,  y, z_t - 0.008),
            ( hw_t*0.72,  y, z_t - 0.024),
            ( hw_t,       y, z_t - 0.052),                                 # 3: upper spine shoulder
            ( hw_t + (hw_c - hw_t)*0.38, y, z_c + (z_t - z_c)*0.56),       # 4: gentle blended LERX deck!
            ( hw_t + (hw_c - hw_t)*0.74, y, z_c + (z_t - z_c)*0.22),       # 5: flush wing-root plane!
            ( hw_c,       y, z_c),                                         # 6: crisp stealth chine / wing plane!
            ( hw_c*0.92,  y, z_c - (z_c - z_b)*0.34),
            ( hw_c*0.80,  y, z_c - (z_c - z_b)*0.64),
            ( hw_b*1.08,  y, z_b + 0.07),
            ( hw_b*0.74,  y, z_b + 0.025),
            ( hw_b*0.36,  y, z_b + 0.006),
            ( 0.00,       y, z_b),                                         # 12: belly centerline
            (-hw_b*0.36,  y, z_b + 0.006),
            (-hw_b*0.74,  y, z_b + 0.025),
            (-hw_b*1.08,  y, z_b + 0.07),
            (-hw_c*0.80,  y, z_c - (z_c - z_b)*0.64),
            (-hw_c*0.92,  y, z_c - (z_c - z_b)*0.34),
            (-hw_c,       y, z_c),                                         # 18: crisp stealth chine / wing plane!
            (-(hw_t + (hw_c - hw_t)*0.74), y, z_c + (z_t - z_c)*0.22),
            (-(hw_t + (hw_c - hw_t)*0.38), y, z_c + (z_t - z_c)*0.56),
            (-hw_t,       y, z_t - 0.052),                                 # 21: upper spine shoulder
            (-hw_t*0.72,  y, z_t - 0.024),
            (-hw_t*0.38,  y, z_t - 0.008),
        ]

    # Raised chine/wing plane (z_c = 0.34..0.38 m) & lower blended dorsal spine (z_t = 0.80..0.92 m) -> 100% FLUSH wings!
    f_specs = [
        ( 7.35, 0.048, -0.02, 0.032,  0.018, 0.032, -0.052), # 0: Rounded blunt ogive nose cap
        ( 7.16, 0.25,  -0.01, 0.14,   0.11,  0.14,  -0.13),  # 1
        ( 6.82, 0.49,   0.01, 0.27,   0.22,  0.27,  -0.23),  # 2
        ( 6.36, 0.72,   0.04, 0.39,   0.31,  0.39,  -0.33),  # 3
        ( 5.82, 0.90,   0.08, 0.47,   0.37,  0.48,  -0.42),  # 4: Radome collar seam
        ( 5.45, 0.99,   0.11, 0.51,   0.40,  0.53,  -0.46),  # 5
        ( 5.10, 1.05,   0.14, 0.54,   0.42,  0.56,  -0.48),  # 6: Windscreen nose (t=0)
        ( 4.43, 1.14,   0.19, 0.65,   0.52,  0.63,  -0.54),  # 7: Cockpit fwd
        ( 3.76, 1.26,   0.25, 0.70,   0.62,  0.70,  -0.60),  # 8: Cockpit mid
        ( 3.09, 1.38,   0.30, 0.70,   0.71,  0.78,  -0.65),  # 9: Cockpit aft
        ( 2.42, 1.50,   0.34, 0.66,   0.92,  0.86,  -0.68),  # 10: Rear canopy arch -> raised LiftFan hump!
        ( 1.64, 1.56,   0.36, 0.68,   0.90,  0.92,  -0.70),  # 11: LiftFan center
        ( 0.85, 1.56,   0.36, 0.68,   0.86,  0.92,  -0.70),  # 12: LiftFan rear hinge / AuxInlet fwd
        ( 0.20, 1.54,   0.35, 0.68,   0.83,  0.92,  -0.70),  # 13: AuxInlet center
        (-0.45, 1.52,   0.34, 0.68,   0.80,  0.92,  -0.68),  # 14: AuxInlet rear
        (-2.05, 1.48,   0.32, 0.68,   0.75,  0.88,  -0.64),  # 15: Aft wing root (wing sits FLUSH at Z=0.32!)
        (-3.55, 1.36,   0.28, 0.64,   0.68,  0.80,  -0.54),  # 16: Aft fuselage
        (-4.80, 1.22,   0.24, 0.58,   0.58,  0.68,  -0.42),  # 17: Stabilator LE root
        (-5.65, 0.90,   0.18, 0.50,   0.52,  0.54,  -0.40),  # 18: Pre-nozzle fairing
        (-6.00, 0.60,   0.12, 0.44,   0.48,  0.44,  -0.40),  # 19: 3BSD nozzle collar
    ]

    f_rings = [[bm.verts.new(Vector(p)) for p in fuse_station(*sp)] for sp in f_specs]
    for s_i in range(len(f_rings) - 1):
        ra, rb = f_rings[s_i], f_rings[s_i + 1]
        in_cockpit = (6 <= s_i < 10)
        in_liftfan = (10 <= s_i < 12)
        in_aux     = (12 <= s_i < 14)
        in_bombbay = (11 <= s_i < 15)
        for k in range(24):
            kn = (k + 1) % 24
            if (in_cockpit or in_liftfan or in_aux) and k in (0, 1, 2, 21, 22, 23):
                continue
            if in_bombbay and k in (10, 11, 12, 13):
                continue
            face = bm.faces.new((ra[k], ra[kn], rb[kn], rb[k]))
            face.material_index = 0
            face.smooth = True
    nose_tip_v = bm.verts.new(Vector((0.0, 7.40, -0.02)))
    for k in range(24):
        kn = (k + 1) % 24
        f = bm.faces.new((f_rings[0][kn], f_rings[0][k], nose_tip_v))
        f.material_index = 0
        f.smooth = True

    # --- FLUSH FAIRED TWIN TAILBOOMS (ZERO protruding shelf!) ---
    for sgn in (-1, 1):
        tb_specs = [
            (-3.55, sgn * 0.66, sgn * 1.24,  0.42, -0.18),
            (-4.75, sgn * 0.64, sgn * 1.18,  0.40, -0.16),
            (-5.85, sgn * 0.60, sgn * 1.06,  0.32, -0.12),
            (-6.85, sgn * 0.60, sgn * 0.80,  0.18, -0.02),
        ]
        tb_rings = []
        for yt, xi, xo, zt, zb in tb_specs:
            xm = (xi + xo) * 0.5
            zm = (zt + zb) * 0.5
            pts = [
                (xi, yt, zt), (xm, yt, zt + 0.03), (xo, yt, zm + 0.04), (xo, yt, zm - 0.04),
                (xm, yt, zb - 0.02), (xi, yt, zb), (xi, yt, zm - 0.04), (xi, yt, zm + 0.04),
            ]
            if sgn < 0:
                pts = list(reversed(pts))
            tb_rings.append([bm.verts.new(Vector(p)) for p in pts])
        for s_i in range(len(tb_rings) - 1):
            ra, rb = tb_rings[s_i], tb_rings[s_i + 1]
            for k in range(8):
                kn = (k + 1) % 8
                f = bm.faces.new((ra[k], ra[kn], rb[kn], rb[k]))
                f.material_index = 0
                f.smooth = True
        tb_tip = bm.verts.new(Vector((sgn * 0.70, -7.08, 0.08)))
        for k in range(8):
            kn = (k + 1) % 8
            f = bm.faces.new((tb_rings[-1][k], tb_rings[-1][kn], tb_tip))
            f.material_index = 0
            f.smooth = True

    # --- SMOOTH HIGH-RES COCKPIT TUB + BEVELED SILL SEAL FLANGE ---
    n_c = 32
    sill_L, sill_R, flange_L, flange_R, tub_L, tub_R = [], [], [], [], [], []
    for i in range(n_c + 1):
        t = i / n_c
        yc, hwc, zsc, _ = cockpit_sill(t)
        sill_L.append(bm.verts.new(Vector((-hwc, yc, zsc))))
        sill_R.append(bm.verts.new(Vector(( hwc, yc, zsc))))
        flange_L.append(bm.verts.new(Vector((-hwc * 0.90, yc, zsc - 0.035))))
        flange_R.append(bm.verts.new(Vector(( hwc * 0.90, yc, zsc - 0.035))))
        tub_L.append(bm.verts.new(Vector((-hwc * 0.84, yc, -0.18))))
        tub_R.append(bm.verts.new(Vector(( hwc * 0.84, yc, -0.18))))
    for i in range(n_c):
        for f_t, mi in ((bm.faces.new((sill_R[i], sill_R[i + 1], flange_R[i + 1], flange_R[i])), 17),
                        (bm.faces.new((sill_L[i + 1], sill_L[i], flange_L[i], flange_L[i + 1])), 17),
                        (bm.faces.new((flange_R[i], flange_R[i + 1], tub_R[i + 1], tub_R[i])), 10),
                        (bm.faces.new((flange_L[i + 1], flange_L[i], tub_L[i], tub_L[i + 1])), 10),
                        (bm.faces.new((tub_L[i], tub_R[i], tub_R[i + 1], tub_L[i + 1])), 10)):
            f_t.material_index = mi
            f_t.smooth = True
    bm.faces.new((sill_L[0], sill_R[0], tub_R[0], tub_L[0])).material_index = 10
    bm.faces.new((sill_R[-1], sill_L[-1], tub_L[-1], tub_R[-1])).material_index = 10

    # Smoothly stitch fuselage outer shoulder (stations 6..10, verts 3 & 21) to sill_R / sill_L
    for s_i in range(6, 10):
        i0 = (s_i - 6) * 8
        for sub in range(8):
            f0, f1 = sub / 8.0, (sub + 1) / 8.0
            p_out_R = f_rings[s_i][3] if sub == 0 else bm.verts.new(f_rings[s_i][3].co.lerp(f_rings[s_i + 1][3].co, f0))
            p_out_L = f_rings[s_i][21] if sub == 0 else bm.verts.new(f_rings[s_i][21].co.lerp(f_rings[s_i + 1][21].co, f0))
            p_next_R = f_rings[s_i + 1][3] if sub == 7 else bm.verts.new(f_rings[s_i][3].co.lerp(f_rings[s_i + 1][3].co, f1))
            p_next_L = f_rings[s_i + 1][21] if sub == 7 else bm.verts.new(f_rings[s_i][21].co.lerp(f_rings[s_i + 1][21].co, f1))
            for f in (bm.faces.new((p_out_R, p_next_R, sill_R[i0 + sub + 1], sill_R[i0 + sub])),
                      bm.faces.new((p_next_L, p_out_L, sill_L[i0 + sub], sill_L[i0 + sub + 1]))):
                f.material_index = 0
                f.smooth = True
    for v_seq in ((f_rings[6][0], f_rings[6][1], f_rings[6][2], f_rings[6][3], sill_R[0]),
                  (f_rings[6][0], sill_L[0], f_rings[6][21], f_rings[6][22], f_rings[6][23])):
        f = bm.faces.new(v_seq)
        f.material_index = 0
        f.smooth = True

    # --- AAA COCKPIT INTERIOR: CLEAN ARCHED GLARESHIELD + FULL 20"x8" PCD + SCULPTED US16E SEAT ---
    shroud_r = []
    for yi, hw_s, z_base, z_arc in ((4.95, 0.24, 0.34, 0.40),
                                    (4.70, 0.38, 0.36, 0.48),
                                    (4.44, 0.40, 0.36, 0.50),
                                    (4.28, 0.39, 0.35, 0.49)):
        row = []
        for k in range(13):
            a = math.pi * k / 12.0
            row.append(bm.verts.new(Vector((hw_s * math.cos(a), yi, z_base + (z_arc - z_base) * math.sin(a)))))
        shroud_r.append(row)
    for si in range(len(shroud_r) - 1):
        for k in range(12):
            f = bm.faces.new((shroud_r[si][k], shroud_r[si][k + 1], shroud_r[si + 1][k + 1], shroud_r[si + 1][k]))
            f.material_index = 10
            f.smooth = True
    add_beveled_box(bm, (0.0, 4.30, 0.24), (0.68, 0.14, 0.34), bevel=0.016, mat_idx=10)
    add_beveled_box(bm, (0.0, 4.18, 0.30), (0.58, 0.04, 0.24), bevel=0.010, mat_idx=17, rot_euler=(math.radians(-35), 0, 0))
    pcd_uv = bm.loops.layers.uv.verify()
    pcd_c = Vector((0.0, 4.155, 0.315))
    pcd_rot = Euler((math.radians(-35), 0, 0), 'XYZ').to_matrix()
    pw_h, ph_h = 0.26, 0.10
    pv = [bm.verts.new(pcd_c + pcd_rot @ Vector((sx, 0.0, sz)))
          for sx, sz in ((-pw_h, -ph_h), (pw_h, -ph_h), (pw_h, ph_h), (-pw_h, ph_h))]
    f_pcd = bm.faces.new(pv)
    f_pcd.material_index = 11
    for lp, uv in zip(f_pcd.loops, ((0, 0), (1, 0), (1, 1), (0, 1))):
        lp[pcd_uv].uv = uv

    for sgn in (-1, 1):
        add_beveled_box(bm, (sgn * 0.42, 3.68, 0.08), (0.20, 1.44, 0.30), bevel=0.018, mat_idx=10)
        add_beveled_box(bm, (sgn * 0.41, 3.78, 0.235), (0.14, 1.18, 0.025), bevel=0.005, mat_idx=17,
                        rot_euler=(0, math.radians(-10 * sgn), 0))
        add_beveled_box(bm, (sgn * 0.15, 4.30, -0.06), (0.09, 0.04, 0.14), bevel=0.006, mat_idx=2)
    add_cylinder(bm, (0.38, 3.88, 0.22), (0.36, 3.92, 0.38), 0.018, 0.022, segs=12, mat_idx=2)
    add_beveled_box(bm, (0.36, 3.93, 0.39), (0.045, 0.055, 0.055), bevel=0.014, mat_idx=17, segs=3)
    add_beveled_box(bm, (-0.38, 3.92, 0.26), (0.07, 0.22, 0.045), bevel=0.010, mat_idx=2)
    add_beveled_box(bm, (-0.37, 3.96, 0.31), (0.09, 0.07, 0.055), bevel=0.016, mat_idx=17, segs=3)

    # SCULPTED CURVED MARTIN-BAKER US16E EJECTION SEAT (reclined +16 deg AFT!)
    recline = math.radians(16.0)
    add_beveled_box(bm, (0.0, 3.50, -0.02), (0.46, 0.52, 0.18), bevel=0.045, mat_idx=10, segs=3)
    add_beveled_box(bm, (0.0, 3.52,  0.07), (0.38, 0.44, 0.07), bevel=0.028, mat_idx=16, segs=3)
    add_beveled_box(bm, (0.0, 3.22, 0.36), (0.44, 0.17, 0.72), bevel=0.048, mat_idx=10, rot_euler=(recline, 0, 0), segs=3)
    for cz_off, cy_off in ((0.22, 3.32), (0.38, 3.27), (0.54, 3.22)):
        add_beveled_box(bm, (0.0, cy_off, cz_off), (0.34, 0.075, 0.14), bevel=0.028, mat_idx=16, rot_euler=(recline, 0, 0), segs=3)
    add_beveled_box(bm, (0.0, 3.10, 0.76), (0.36, 0.20, 0.26), bevel=0.068, mat_idx=10, rot_euler=(recline, 0, 0), segs=3)
    add_beveled_box(bm, (0.0, 3.18, 0.78), (0.24, 0.08, 0.16), bevel=0.032, mat_idx=17, rot_euler=(recline, 0, 0), segs=3)
    for sgn in (-1, 1):
        add_beveled_box(bm, (sgn * 0.23, 3.50, 0.09), (0.060, 0.50, 0.22), bevel=0.022, mat_idx=10, segs=3)
        add_beveled_box(bm, (sgn * 0.22, 3.23, 0.38), (0.070, 0.19, 0.66), bevel=0.026, mat_idx=10, rot_euler=(recline, 0, 0), segs=3)
        add_beveled_box(bm, (sgn * 0.10, 3.31, 0.44), (0.045, 0.03, 0.54), bevel=0.008, mat_idx=16, rot_euler=(recline, 0, 0))
        add_beveled_box(bm, (sgn * 0.17, 3.08, 0.36), (0.042, 0.055, 0.94), bevel=0.012, mat_idx=2, rot_euler=(recline, 0, 0))
    add_beveled_box(bm, (0.0, 3.78, 0.06), (0.11, 0.035, 0.09), bevel=0.012, mat_idx=13)
    add_beveled_box(bm, (0.0, 3.79, 0.06), (0.05, 0.040, 0.05), bevel=0.006, mat_idx=10)

    # Flush dorsal turtledeck spandrels sealing the rounded horseshoe front corners of LiftFan_Door (ZERO closed-door gap!)
    # Matches exact LiftFan_Door outer horseshoe arch (Y=1.87..2.42) seamlessly to fuselage shoulders!
    for sgn in (-1, 1):
        sp_in, sp_out = [], []
        for k in range(7):
            uu = k / 6.0
            u = 0.65 + 0.35 * uu
            yp = 0.85 + 1.57 * u
            hw_arch = 0.64 * math.sqrt(max(0.02, 1.0 - 0.86 * uu * uu))
            z_arch = 0.86 + 0.06 * u - 0.14 * (hw_arch / 0.68) * (1.0 - math.pow(0.15, 0.65))
            # Fuselage outer shoulder interpolates from station 11 (Y=1.64) to station 10 (Y=2.42)
            ff = (yp - 1.64) / (2.42 - 1.64)
            hw_sh = 0.68 * (1.0 - ff) + 0.66 * ff
            z_sh = (0.90 - 0.052) * (1.0 - ff) + (0.92 - 0.052) * ff
            sp_in.append(bm.verts.new(Vector((sgn * hw_arch * 0.96, yp, z_sh + 0.025))))
            sp_out.append(bm.verts.new(Vector((sgn * hw_sh * 1.02, yp, z_sh))))
        for k in range(6):
            verts_sp = (sp_out[k], sp_out[k + 1], sp_in[k + 1], sp_in[k]) if sgn > 0 else (sp_out[k + 1], sp_out[k], sp_in[k], sp_in[k + 1])
            f_sp = bm.faces.new(verts_sp)
            f_sp.material_index = 0
            f_sp.smooth = True

    # --- RECESSED CIRCULAR LIFTFAN DUCT & BELLMOUTH (strictly below closed arched door!) ---
    add_cylinder(bm, (0.0, 1.62, 0.12), (0.0, 1.62, 0.76), 0.56, 0.56, segs=36, mat_idx=3, cap_ends=False)
    add_cylinder(bm, (0.0, 1.62, 0.10), (0.0, 1.62, 0.16), 0.56, 0.56, segs=36, mat_idx=3)
    n_lf = 36
    lf_o = [bm.verts.new(Vector((0.64 * math.cos(2.0 * math.pi * k / n_lf), 1.62 + 0.64 * math.sin(2.0 * math.pi * k / n_lf), 0.76))) for k in range(n_lf)]
    lf_i = [bm.verts.new(Vector((0.55 * math.cos(2.0 * math.pi * k / n_lf), 1.62 + 0.55 * math.sin(2.0 * math.pi * k / n_lf), 0.72))) for k in range(n_lf)]
    for k in range(n_lf):
        kn = (k + 1) % n_lf
        f = bm.faces.new((lf_o[k], lf_o[kn], lf_i[kn], lf_i[k]))
        f.material_index = 4
        f.smooth = True
    # Recessed AuxInlet bay plenum cavity underneath the twin butterfly doors!
    add_beveled_box(bm, (0.0, 0.20, 0.56), (1.24, 1.24, 0.06), bevel=0.005, mat_idx=3)
    for sgn in (-1, 1):
        add_beveled_box(bm, (sgn * 0.62, 0.92, 0.66), (0.05, 2.75, 0.22), bevel=0.004, mat_idx=4)
    add_beveled_box(bm, (0.0, 2.38, 0.66), (1.24, 0.06, 0.22), bevel=0.004, mat_idx=4)
    add_beveled_box(bm, (0.0, 0.85, 0.66), (1.24, 0.06, 0.22), bevel=0.004, mat_idx=4)
    add_beveled_box(bm, (0.0, -0.45, 0.66), (1.24, 0.06, 0.22), bevel=0.004, mat_idx=4)

    # --- RECESSED WHITE VENTRAL INTERNAL WEAPONS BAY ---
    add_beveled_box(bm, (0.0, -0.35, -0.26), (1.36, 3.84, 0.08), bevel=0.005, mat_idx=4)
    add_beveled_box(bm, (0.0, -0.35, -0.47), (0.14, 3.84, 0.40), bevel=0.005, mat_idx=4)
    for sgn in (-1, 1):
        add_beveled_box(bm, (sgn * 0.66, -0.35, -0.47), (0.06, 3.84, 0.40), bevel=0.005, mat_idx=4)
        add_beveled_box(bm, (sgn * 0.36, -0.35, -0.36), (0.08, 2.40, 0.08), bevel=0.005, mat_idx=2)
    for yb in (1.52, 0.55, -0.35, -1.25, -2.22):
        add_beveled_box(bm, (0.0, yb, -0.46), (1.32, 0.05, 0.36), bevel=0.004, mat_idx=4)

    # --- PROMINENT FACETED SAPPHIRE-AMBER EOTS CHIN PRISM (clearly visible from front 3/4! ref1/ref8) ---
    add_beveled_box(bm, (0.0, 5.56, -0.46), (0.40, 0.68, 0.16), bevel=0.024, mat_idx=1)
    eots_pts = [
        Vector((0.0, 6.08, -0.42)), Vector((0.23, 5.58, -0.48)), Vector((-0.23, 5.58, -0.48)),
        Vector((0.0, 5.64, -0.74)), Vector((0.18, 5.18, -0.50)), Vector((-0.18, 5.18, -0.50)),
    ]
    ve = [bm.verts.new(p) for p in eots_pts]
    for f_idx in ((0, 1, 3), (0, 3, 2), (1, 4, 3), (3, 5, 2), (4, 5, 3)):
        bm.faces.new([ve[i] for i in f_idx]).material_index = 9

    # --- SCULPTED ORGANIC DSI ENGINE INTAKES WITH PROMINENT TEARDROP COMPRESSION BUMPS ---
    for sgn in (-1, 1):
        dsi_prof = [
            ( 3.30, sgn * 0.92, sgn * 1.54,  0.34, -0.38),
            ( 2.86, sgn * 0.96, sgn * 1.62,  0.42, -0.46),
            ( 1.50, sgn * 1.00, sgn * 1.62,  0.44, -0.50),
            (-0.45, sgn * 0.98, sgn * 1.48,  0.38, -0.46),
        ]
        d_rings = []
        for yp, xi, xo, zt, zb in dsi_prof:
            xm = (xi + xo) * 0.52
            pts = [
                (xi, yp, zt),
                (xi + (xo - xi)*0.32, yp, zt - 0.015),
                (xm, yp, zt - 0.045),
                (xo, yp, zt - 0.16),
                (xo, yp, zb + 0.14),
                (xm, yp, zb + 0.02),
                (xi, yp, zb),
            ]
            if sgn < 0:
                pts = list(reversed(pts))
            d_rings.append([bm.verts.new(Vector(p)) for p in pts])
        for s_i in range(len(d_rings) - 1):
            ra, rb = d_rings[s_i], d_rings[s_i + 1]
            for k in range(7):
                kn = (k + 1) % 7
                f = bm.faces.new((ra[k], ra[kn], rb[kn], rb[k]))
                f.material_index = 1
                f.smooth = True
        d_in = [bm.verts.new(v.co + Vector((-sgn * 0.06, -1.65, 0.0))) for v in d_rings[0]]
        for k in range(7):
            kn = (k + 1) % 7
            bm.faces.new((d_rings[0][kn], d_rings[0][k], d_in[k], d_in[kn])).material_index = 3
        bm.faces.new(d_in).material_index = 3
        ret_b = bmesh.ops.create_uvsphere(bm, u_segments=20, v_segments=14, radius=1.0)
        for v in ret_b["verts"]:
            v.co = Vector((sgn * (1.08 + v.co.x * 0.22), 3.16 + v.co.y * 0.52, 0.00 + v.co.z * 0.28))
        for f in {f for v in ret_b["verts"] for f in v.link_faces}:
            f.material_index = 1
            f.smooth = True
        add_beveled_box(bm, (sgn * 1.15, 3.70, 0.30), (0.015, 0.44, 0.030), bevel=0.003, mat_idx=12,
                        rot_euler=(0, math.radians(-22 * sgn), math.radians(10 * sgn)))

    # --- 100% FLUSH BLENDED WINGS (Z=0.36 -> 0.20, seamless with upper fuselage deck!) + FORWARD-SWEPT-TE STABILATORS! ---
    for sgn in (-1, 1):
        # Inner root embedded at X=+-0.86, Z=0.46 sloping smoothly through X=+-1.54, Z=0.36 -> wingtip Z=0.20!
        f_le = Vector((sgn * 0.86,  1.88,  0.46))
        f_te = Vector((sgn * 0.86, -3.14,  0.40))
        r_le = Vector((sgn * 1.56,  1.38,  0.36))
        r_te = Vector((sgn * 1.56, -2.96,  0.32))
        t_le = Vector((sgn * 5.335, -1.18, 0.20))
        t_te = Vector((sgn * 5.335, -2.06, 0.20))
        if sgn > 0:
            build_airfoil_surface(bm, f_le, f_te, r_le, r_te, 0.44, 0.26, mat_idx=0, n_span=3)
            build_airfoil_surface(bm, r_le, r_te, t_le, t_te, 0.26, 0.075, mat_idx=0, n_span=6)
        else:
            build_airfoil_surface(bm, r_le, r_te, f_le, f_te, 0.26, 0.44, mat_idx=0, n_span=3)
            build_airfoil_surface(bm, t_le, t_te, r_le, r_te, 0.075, 0.26, mat_idx=0, n_span=6)

        # --- TRUE F-35B FORWARD-SWEPT-TE CLIPPED-DIAMOND HORIZONTAL STABILATORS (ref9 & ref7!) ---
        # LE sweeps back (-4.80 -> -5.95), TE sweeps FORWARD (-7.10 -> -6.68, parallel to main wing TE!)
        h_r_le = Vector((sgn * 0.84, -4.80,  0.24))
        h_r_te = Vector((sgn * 0.84, -7.10,  0.22))
        h_t_le = Vector((sgn * 3.32, -5.95,  0.18))
        h_t_te = Vector((sgn * 3.32, -6.68,  0.18))
        if sgn > 0:
            build_airfoil_surface(bm, h_r_le, h_r_te, h_t_le, h_t_te, 0.14, 0.045, mat_idx=0, n_span=4)
        else:
            build_airfoil_surface(bm, h_t_le, h_t_te, h_r_le, h_r_te, 0.045, 0.14, mat_idx=0, n_span=4)

        # 6 Sleek under-wing stealth weapon pylons (fully rigged!)
        for p_tag, px, py_c, plen, ph in (("In", 2.25, -0.55, 1.65, 0.28),
                                          ("Mid", 3.35, -1.05, 1.45, 0.24),
                                          ("Out", 4.35, -1.45, 1.15, 0.20)):
            p_top_le = Vector((sgn * px, py_c + plen * 0.52,  0.24))
            p_top_te = Vector((sgn * px, py_c - plen * 0.44,  0.24))
            p_bot_le = Vector((sgn * px, py_c + plen * 0.28,  0.24 - ph))
            p_bot_te = Vector((sgn * px, py_c - plen * 0.46,  0.24 - ph))
            build_airfoil_surface(bm, p_top_le, p_top_te, p_bot_le, p_bot_te, 0.085, 0.045,
                                  mat_idx=1, n_span=2, up_vec=Vector((1, 0, 0)))
            make_empty(f"Pylon_{p_tag}_{'R' if sgn > 0 else 'L'}", loc=(sgn * px, py_c - 0.08, 0.24 - ph - 0.04), parent=root, size=0.14)

    # Outer serrated RAM shroud collar around 3BSD nozzle base
    for sk in range(15):
        sa = 2.0 * math.pi * (sk + 0.5) / 15.0
        ca, sa_s = math.cos(sa), math.sin(sa)
        tx, tz = -sa_s, ca
        p1 = Vector((0.58 * ca + 0.11 * tx, -5.80, 0.08 + 0.58 * sa_s + 0.11 * tz))
        p2 = Vector((0.58 * ca - 0.11 * tx, -5.80, 0.08 + 0.58 * sa_s - 0.11 * tz))
        pt = Vector((0.54 * ca, -6.10, 0.08 + 0.54 * sa_s))
        pi1 = Vector((0.54 * ca + 0.10 * tx, -5.80, 0.08 + 0.54 * sa_s + 0.10 * tz))
        pi2 = Vector((0.54 * ca - 0.10 * tx, -5.80, 0.08 + 0.54 * sa_s - 0.10 * tz))
        vs = [bm.verts.new(p) for p in (p1, p2, pt, pi1, pi2)]
        bm.faces.new((vs[0], vs[1], vs[2])).material_index = 1
        bm.faces.new((vs[4], vs[3], vs[2])).material_index = 2
        bm.faces.new((vs[0], vs[2], vs[3])).material_index = 1
        bm.faces.new((vs[1], vs[4], vs[2])).material_index = 1

    finalize_obj(bm, "F35B_Airframe", all_mats, parent=root, split_sharp_angle=48.0, use_planar_uv=True)

    # --- FLUSH FUSELAGE-SIDE USMC DECALS (True 1:1 Aspect Ratio — ZERO squashing!) ---
    bm_dec = bmesh.new()
    dec_uv = bm_dec.loops.layers.uv.verify()
    for sgn in (-1, 1):
        # 1. Nose cheek: cleanly centered off lower chine crease
        p_a = Vector((sgn * 0.96, 5.45, -0.26))
        p_b = Vector((sgn * 1.12, 4.25, -0.26))
        p_c = Vector((sgn * 1.15, 4.25,  0.14))
        p_d = Vector((sgn * 1.00, 5.45,  0.12))
        verts = [bm_dec.verts.new(p) for p in ((p_b, p_a, p_d, p_c) if sgn > 0 else (p_a, p_b, p_c, p_d))]
        f = bm_dec.faces.new(verts)
        f.material_index = 19
        for lp, uv in zip(f.loops, ((0.0, 0.0), (0.33, 0.0), (0.33, 1.0), (0.0, 1.0))):
            lp[dec_uv].uv = uv
        # 2. Intake flank: VMFA-121 ONLY
        q_a = Vector((sgn * 1.63, 2.55, -0.28))
        q_b = Vector((sgn * 1.63, 1.15, -0.28))
        q_c = Vector((sgn * 1.63, 1.15,  0.22))
        q_d = Vector((sgn * 1.63, 2.55,  0.22))
        qverts = [bm_dec.verts.new(p) for p in ((q_b, q_a, q_d, q_c) if sgn > 0 else (q_a, q_b, q_c, q_d))]
        fq = bm_dec.faces.new(qverts)
        fq.material_index = 19
        for lp, uv in zip(fq.loops, ((0.35, 0.0), (0.67, 0.0), (0.67, 1.0), (0.35, 1.0))):
            lp[dec_uv].uv = uv
        # 3. Aft fuselage flank under stabilator: MARINES ONLY (tall 0.44 m panel -> zero squashing!)
        r_a = Vector((sgn * 1.33, -3.55, -0.20))
        r_b = Vector((sgn * 1.23, -4.75, -0.16))
        r_c = Vector((sgn * 1.21, -4.75,  0.26))
        r_d = Vector((sgn * 1.31, -3.55,  0.28))
        rverts = [bm_dec.verts.new(p) for p in ((r_b, r_a, r_d, r_c) if sgn > 0 else (r_a, r_b, r_c, r_d))]
        fr = bm_dec.faces.new(rverts)
        fr.material_index = 19
        for lp, uv in zip(fr.loops, ((0.69, 0.0), (1.00, 0.0), (1.00, 1.0), (0.69, 1.0))):
            lp[dec_uv].uv = uv
    finalize_obj(bm_dec, "F35B_SideMarkings", all_mats, parent=root, split_sharp_angle=None, use_planar_uv=False)

    # --- TWIN OUTWARD-CANTED VERTICAL STABILIZERS (Outboard markings ONLY, clean inboard RAM!) ---
    bm_vt = bmesh.new()
    for sgn in (-1, 1):
        cant_ang = math.radians(24.0 * sgn)
        cant_m = Matrix.Rotation(cant_ang, 3, 'Y')
        v_r_le = Vector((sgn * 0.90, -3.75, 0.34))
        v_r_te = Vector((sgn * 0.90, -5.85, 0.28))
        v_t_le = v_r_le + cant_m @ Vector((0, -1.35, 2.26))
        v_t_te = v_r_te + cant_m @ Vector((0, -0.38, 2.26))
        tail_n = cant_m @ Vector((sgn, 0, 0))
        build_airfoil_surface(bm_vt, v_r_le, v_r_te, v_t_le, v_t_te, 0.15, 0.055,
                              mat_idx=14, n_span=5, up_vec=tail_n, set_local_uv=True, mat_idx_neg=20,
                              flip_u_pos=(sgn > 0))
        p_sl = v_r_te.lerp(v_t_te, 0.72) + Vector((0, 0.24, 0))
        add_beveled_box(bm_vt, p_sl + tail_n * 0.042, (0.012, 0.055, 0.44), bevel=0.002, mat_idx=12,
                        rot_euler=(0, cant_ang, 0))
    finalize_obj(bm_vt, "F35B_VerticalTails", all_mats, parent=root, split_sharp_angle=38.0, use_planar_uv=False)

    # =========================================================================
    # 2. TRUE F-35B CHOPPED-BACK HIGH-SPINE CANOPY (STAYS HIGH into LiftFan arch! ref7/ref9!)
    # =========================================================================
    hinge_pos = Vector((0.0, 5.10, 0.40))
    canopy = make_empty("Canopy", loc=hinge_pos, parent=root, size=0.25)
    bm_can = bmesh.new()
    n_u, n_v = 40, 28
    can_grid = []
    for iu in range(n_u + 1):
        t = iu / n_u
        yc, hwc, zsc, zcr = cockpit_sill(t)
        row_v = []
        for iv in range(n_v + 1):
            ang = math.pi * iv / n_v
            x = hwc * math.cos(ang)
            z = zsc + (zcr - zsc) * math.pow(max(0.0, math.sin(ang)), 0.60)
            row_v.append(bm_can.verts.new(Vector((x, yc, z)) - hinge_pos))
        can_grid.append(row_v)
    for iu in range(n_u):
        for iv in range(n_v):
            f = bm_can.faces.new((can_grid[iu][iv], can_grid[iu + 1][iv], can_grid[iu + 1][iv + 1], can_grid[iu][iv + 1]))
            # Wide rear U-arched bulkhead frame (iu >= n_u-3) + flush U-shaped sill bezel (iv <= 1 / >= n_v-2)
            if iu >= n_u - 3 or iv <= 1 or iv >= n_v - 2:
                f.material_index = 17
            else:
                f.material_index = 8
            f.smooth = True
    # Close the near-vertical rear U-arched canopy bulkhead cleanly (meets the LiftFan door front arch!)
    rear_c = bm_can.verts.new(Vector((0.0, 2.42, 0.74)) - hinge_pos)
    for iv in range(n_v):
        f = bm_can.faces.new((can_grid[-1][iv + 1], can_grid[-1][iv], rear_c))
        f.material_index = 17
        f.smooth = True

    # Continuous smooth-shaded internal canopy arch bow ribbon (ZERO cylinder-segment rings!)
    yc_b, hwc_b, zsc_b, zcr_b = cockpit_sill(0.46)
    n_bow = 40
    bow_pts = [Vector((hwc_b * 0.96 * math.cos(math.pi * k / n_bow),
                       yc_b - 0.08 * math.sin(math.pi * k / n_bow),
                       zsc_b + (zcr_b - zsc_b) * 0.96 * math.pow(max(0.0, math.sin(math.pi * k / n_bow)), 0.60))) - hinge_pos
               for k in range(n_bow + 1)]
    add_swept_ribbon_arch(bm_can, bow_pts, width_y=0.056, thick_r=0.024, mat_idx=17)
    # Recessed twin forward hinge arms inside nose pocket
    for sgn in (-1, 1):
        add_beveled_box(bm_can, (sgn * 0.08, -0.24, -0.04), (0.032, 0.28, 0.028), bevel=0.006, mat_idx=2)

    finalize_obj(bm_can, "Canopy_Mesh", all_mats, parent=canopy, split_sharp_angle=55.0, use_planar_uv=False)
    make_empty("Pilot_Seat", loc=(0.0, 3.44, 0.16), parent=root, size=0.22)
    make_empty("Pilot_Head", loc=(0.0, 3.28, 0.78), parent=root, size=0.14)

    # =========================================================================
    # 3. TRUE ROUNDED-ARCH CURVED LIFTFAN SCOOP DOOR + COMPACT BUTTERFLY AUX DOORS + 3BSD NOZZLE
    # =========================================================================
    # 3a. Curved Rounded-Top Horseshoe Scoop LiftFan_Door (matching ref7_f35b_stovl_top.jpg!)
    lf_hinge = Vector((0.0, 0.85, 0.86))
    lf_door = make_empty("LiftFan_Door", loc=lf_hinge, parent=root, size=0.22)
    bm_lfd = bmesh.new()
    # 8 stations from rear hinge (dy=0.0, Y=0.85) to ROUNDED ARCH FRONT EDGE (dy=1.57, Y=2.42)
    # Width narrows smoothly along a rounded horseshoe arch at the front so raised door has a CURVED ROUNDED TOP!
    lfd_rows = []
    n_lfu, n_lfv = 10, 12
    for iu in range(n_lfu + 1):
        u = iu / n_lfu
        dy = 1.57 * u
        # Smooth rounded horseshoe front profile (full width 0.68 at hinge -> smoothly rounded arch at u=1.0!)
        if u < 0.65:
            hw = 0.68 - 0.04 * (u / 0.65)
        else:
            uu = (u - 0.65) / 0.35
            hw = 0.64 * math.sqrt(max(0.02, 1.0 - 0.86 * uu * uu))
        # Exact dorsal spine crown height from Y=0.85 (z=0.86 -> dz=0.0) to Y=2.42 (z=0.92 -> dz=+0.06)
        dz_crown = 0.06 * u
        dz_side = dz_crown - 0.14 * (hw / 0.68)  # Deeply arched curved tortoise-shell cross-section!
        outer_row, inner_row = [], []
        for iv in range(n_lfv + 1):
            ang = math.pi * iv / n_lfv
            x = hw * math.cos(ang)
            z_out = dz_side + (dz_crown - dz_side) * math.pow(max(0.0, math.sin(ang)), 0.65)
            z_in  = z_out - 0.042
            outer_row.append(bm_lfd.verts.new(Vector((x, dy, z_out))))
            inner_row.append(bm_lfd.verts.new(Vector((x * 0.94, dy, z_in))))
        lfd_rows.append((outer_row, inner_row))
    for iu in range(n_lfu):
        o0, i0 = lfd_rows[iu]
        o1, i1 = lfd_rows[iu + 1]
        for iv in range(n_lfv):
            fo = bm_lfd.faces.new((o0[iv], o1[iv], o1[iv + 1], o0[iv + 1]))
            fo.material_index = 0
            fo.smooth = True
            fi = bm_lfd.faces.new((i0[iv + 1], i1[iv + 1], i1[iv], i0[iv]))
            fi.material_index = 4  # White structural underside
            fi.smooth = True
        # Side thickness rim
        bm_lfd.faces.new((o0[0], i0[0], i1[0], o1[0])).material_index = 4
        bm_lfd.faces.new((o1[-1], i1[-1], i0[-1], o0[-1])).material_index = 4
    # Front & rear thickness rims
    for iv in range(n_lfv):
        bm_lfd.faces.new((lfd_rows[0][0][iv + 1], lfd_rows[0][1][iv + 1], lfd_rows[0][1][iv], lfd_rows[0][0][iv])).material_index = 4
        bm_lfd.faces.new((lfd_rows[-1][0][iv], lfd_rows[-1][1][iv], lfd_rows[-1][1][iv + 1], lfd_rows[-1][0][iv + 1])).material_index = 4
    finalize_obj(bm_lfd, "LiftFan_Door_Mesh", all_mats, parent=lf_door, split_sharp_angle=45.0, use_planar_uv=True)

    # 3b. 24-Blade LiftFan Rotor inside recessed circular duct
    lf_rotor = make_empty("LiftFan_Blades", loc=(0.0, 1.62, 0.62), parent=root, size=0.20)
    bm_lfb = bmesh.new()
    add_cylinder(bm_lfb, (0, 0, -0.10), (0, 0, 0.14), 0.16, 0.08, segs=24, mat_idx=7)
    for bk in range(24):
        ba = 2.0 * math.pi * bk / 24.0
        add_beveled_box(bm_lfb, (0.34 * math.cos(ba), 0.34 * math.sin(ba), 0.0), (0.40, 0.085, 0.014),
                        bevel=0.003, mat_idx=18, rot_euler=(math.radians(30), 0, ba))
    finalize_obj(bm_lfb, "LiftFan_Blades_Mesh", all_mats, parent=lf_rotor, split_sharp_angle=35.0, use_planar_uv=False)

    # 3c. Compact Outward-Folding Butterfly AuxInlet Doors (matching ref7!)
    aux_doors = []
    for sgn, aname in ((-1, "AuxInlet_Door_L"), (1, "AuxInlet_Door_R")):
        ad = make_empty(aname, loc=(sgn * 0.66, 0.20, 0.78), parent=root, size=0.16)
        bm_ad = bmesh.new()
        ad_prof = [(0.62, 0.025), (0.00, 0.000), (-0.62, -0.025)]
        ad_rings = []
        for dy, dzy in ad_prof:
            pts = [
                ( 0.00,        dy, dzy),
                (-sgn * 0.30,  dy, dzy + 0.028),
                (-sgn * 0.65,  dy, dzy + 0.044),
                (-sgn * 0.65,  dy, dzy + 0.012),
                (-sgn * 0.04,  dy, dzy - 0.028),
            ]
            if sgn < 0:
                pts = list(reversed(pts))
            ad_rings.append([bm_ad.verts.new(Vector(p)) for p in pts])
        for s_i in range(len(ad_rings) - 1):
            ra, rb = ad_rings[s_i], ad_rings[s_i + 1]
            for k in range(5):
                kn = (k + 1) % 5
                f = bm_ad.faces.new((ra[k], ra[kn], rb[kn], rb[k]))
                f.material_index = 4 if (k == 3 if sgn > 0 else k == 1) else 1
                f.smooth = True
        bm_ad.faces.new(list(reversed(ad_rings[0]))).material_index = 1
        bm_ad.faces.new(ad_rings[-1]).material_index = 1
        finalize_obj(bm_ad, f"{aname}_Mesh", all_mats, parent=ad, split_sharp_angle=35.0, use_planar_uv=False)
        aux_doors.append((sgn, ad))

    # 3d. Sleek Overlapping 15-Petal 3BSD Nozzle + Bright Metallic Recessed Flameholder Core!
    nozzle = make_empty("Nozzle_3BSD", loc=(0.0, -5.80, 0.08), parent=root, size=0.28)
    bm_nz = bmesh.new()
    add_cylinder(bm_nz, (0,  0.42, 0), (0,  0.04, 0), 0.56, 0.54, segs=32, mat_idx=7, cap_ends=False)
    add_cylinder(bm_nz, (0,  0.04, 0), (0, -0.34, 0), 0.54, 0.51, segs=32, mat_idx=2, cap_ends=False)
    add_cylinder(bm_nz, (0, -0.34, 0), (0, -0.74, 0), 0.51, 0.47, segs=36, mat_idx=7, cap_ends=False)
    add_cylinder(bm_nz, (0, -0.32, 0), (0, -0.74, 0), 0.46, 0.43, segs=32, mat_idx=15, cap_ends=False)
    add_cylinder(bm_nz, (0,  0.05, 0), (0, -0.38, 0), 0.45, 0.36, segs=24, mat_idx=3)
    add_cylinder(bm_nz, (0, -0.38, 0), (0, -0.48, 0), 0.32, 0.30, segs=24, mat_idx=18, cap_ends=False)
    add_cylinder(bm_nz, (0, -0.38, 0), (0, -0.56, 0), 0.18, 0.03, segs=18, mat_idx=18)
    for nk in range(15):
        na = 2.0 * math.pi * nk / 15.0
        ca, sa = math.cos(na), math.sin(na)
        tx, tz = -sa, ca
        p_b1  = Vector((0.475 * ca + 0.102 * tx, -0.72, 0.475 * sa + 0.102 * tz))
        p_b2  = Vector((0.475 * ca - 0.102 * tx, -0.72, 0.475 * sa - 0.102 * tz))
        p_tip = Vector((0.445 * ca, -0.94, 0.445 * sa))
        p_in1 = Vector((0.438 * ca + 0.095 * tx, -0.72, 0.438 * sa + 0.095 * tz))
        p_in2 = Vector((0.438 * ca - 0.095 * tx, -0.72, 0.438 * sa - 0.095 * tz))
        p_tin = Vector((0.422 * ca, -0.92, 0.422 * sa))
        vp = [bm_nz.verts.new(p) for p in (p_b1, p_b2, p_tip, p_in1, p_in2, p_tin)]
        bm_nz.faces.new((vp[0], vp[1], vp[2])).material_index = 7
        bm_nz.faces.new((vp[4], vp[3], vp[5])).material_index = 15
        bm_nz.faces.new((vp[0], vp[2], vp[5], vp[3])).material_index = 7
        bm_nz.faces.new((vp[1], vp[4], vp[5], vp[2])).material_index = 7
    finalize_obj(bm_nz, "Nozzle_3BSD_Mesh", all_mats, parent=nozzle, split_sharp_angle=35.0, use_planar_uv=False)
    make_empty("Exhaust_Engine", loc=(0.0, -0.96, 0.0), parent=nozzle, size=0.22)
    make_empty("Exhaust_LiftFan", loc=(0.0, 1.62, -0.74), parent=root, size=0.22)

    ventral_stovl_doors = []
    for sgn, vname, vy, vlen in ((-1, "LiftFan_Ventral_L", 1.62, 1.15),
                                 ( 1, "LiftFan_Ventral_R", 1.62, 1.15),
                                 (-1, "Nozzle_Bay_Door_L", -5.20, 1.08),
                                 ( 1, "Nozzle_Bay_Door_R", -5.20, 1.08)):
        vd = make_empty(vname, loc=(sgn * 0.56, vy, -0.62 if vy > 0 else -0.40), parent=root, size=0.14)
        bm_vd = bmesh.new()
        add_beveled_box(bm_vd, (-sgn * 0.26, 0.0, 0.0), (0.52, vlen, 0.032), bevel=0.006, mat_idx=1)
        add_beveled_box(bm_vd, (-sgn * 0.26, 0.0, 0.018), (0.46, vlen * 0.90, 0.016), bevel=0.004, mat_idx=4)
        finalize_obj(bm_vd, f"{vname}_Mesh", all_mats, parent=vd, split_sharp_angle=35.0, use_planar_uv=False)
        ventral_stovl_doors.append((sgn, vd))

    # =========================================================================
    # 4. DETAILED RETRACTABLE LANDING GEAR + DOORS + VENTRAL WEAPONS BAY
    # =========================================================================
    g_nose = make_empty("Gear_Nose", loc=(0.0, 4.35, -0.46), parent=root, size=0.20)
    bm_gn = bmesh.new()
    add_cylinder(bm_gn, (0, 0, 0.0), (0, -0.05, -0.70), 0.074, 0.066, segs=18, mat_idx=4)
    add_cylinder(bm_gn, (0, -0.05, -0.70), (0, -0.05, -0.98), 0.046, 0.046, segs=16, mat_idx=5)
    add_beveled_box(bm_gn, (0.0, -0.05, -0.72), (0.16, 0.12, 0.06), bevel=0.010, mat_idx=4)
    add_cylinder(bm_gn, (0, -0.05, -0.64), (0, -0.18, -0.78), 0.018, 0.018, segs=8, mat_idx=4)
    add_cylinder(bm_gn, (0, -0.18, -0.78), (0, -0.05, -0.92), 0.018, 0.018, segs=8, mat_idx=4)
    add_cylinder(bm_gn, (0, -0.02, -0.22), (0, -0.52, 0.04), 0.032, 0.032, segs=10, mat_idx=4)
    add_cylinder(bm_gn, (-0.045, 0.04, -0.44), (-0.045, 0.10, -0.44), 0.038, 0.038, segs=14, mat_idx=12)
    add_cylinder(bm_gn, ( 0.045, 0.04, -0.44), ( 0.045, 0.10, -0.44), 0.038, 0.038, segs=14, mat_idx=12)
    add_sculpted_tire(bm_gn, (0.0, -0.05, -0.98), 0.28, 0.11, mat_tire=6, mat_hub=18, mat_brake=2)
    finalize_obj(bm_gn, "Gear_Nose_Mesh", all_mats, parent=g_nose, split_sharp_angle=35.0, use_planar_uv=False)

    gd_nose = make_empty("Gear_Door_Nose", loc=(0.28, 4.45, -0.48), parent=root, size=0.14)
    bm_gdn = bmesh.new()
    add_beveled_box(bm_gdn, (0.0, 0.0, -0.22), (0.032, 1.28, 0.42), bevel=0.008, mat_idx=1)
    add_beveled_box(bm_gdn, (-0.018, 0.0, -0.22), (0.012, 1.18, 0.36), bevel=0.004, mat_idx=4)
    finalize_obj(bm_gdn, "Gear_Door_Nose_Mesh", all_mats, parent=gd_nose, split_sharp_angle=35.0, use_planar_uv=False)

    for sgn, gname, dname in ((-1, "Gear_Main_L", "Gear_Door_Main_L"), (1, "Gear_Main_R", "Gear_Door_Main_R")):
        gm = make_empty(gname, loc=(sgn * 1.52, -1.65, -0.44), parent=root, size=0.22)
        bm_gm = bmesh.new()
        add_cylinder(bm_gm, (0, 0, 0.0), (sgn * 0.12, 0.0, -0.66), 0.084, 0.074, segs=18, mat_idx=4)
        add_cylinder(bm_gm, (sgn * 0.12, 0.0, -0.66), (sgn * 0.12, 0.0, -0.92), 0.054, 0.054, segs=16, mat_idx=5)
        add_cylinder(bm_gm, (sgn * 0.04, 0.0, -0.24), (-sgn * 0.45, 0.30, 0.08), 0.036, 0.036, segs=10, mat_idx=4)
        add_cylinder(bm_gm, (sgn * 0.08, 0.0, -0.52), (-sgn * 0.35, -0.22, 0.06), 0.030, 0.030, segs=10, mat_idx=4)
        add_cylinder(bm_gm, (sgn * 0.12, -0.02, -0.62), (sgn * 0.12, -0.18, -0.76), 0.018, 0.018, segs=8, mat_idx=4)
        add_cylinder(bm_gm, (sgn * 0.12, -0.18, -0.76), (sgn * 0.12, -0.02, -0.90), 0.018, 0.018, segs=8, mat_idx=4)
        add_sculpted_tire(bm_gm, (sgn * 0.18, 0.0, -0.92), 0.36, 0.14, mat_tire=6, mat_hub=18, mat_brake=2)
        finalize_obj(bm_gm, f"{gname}_Mesh", all_mats, parent=gm, split_sharp_angle=35.0, use_planar_uv=False)

        gdm = make_empty(dname, loc=(sgn * 1.68, -1.55, -0.44), parent=root, size=0.14)
        bm_gdm = bmesh.new()
        add_beveled_box(bm_gdm, (0.0, 0.0, -0.24), (0.034, 1.42, 0.48), bevel=0.008, mat_idx=1)
        add_beveled_box(bm_gdm, (-sgn * 0.018, 0.0, -0.24), (0.012, 1.32, 0.42), bevel=0.004, mat_idx=4)
        finalize_obj(bm_gdm, f"{dname}_Mesh", all_mats, parent=gdm, split_sharp_angle=35.0, use_planar_uv=False)

    bay_doors = []
    for sgn, bname in ((-1, "Bay_Door_L"), (1, "Bay_Door_R")):
        bd = make_empty(bname, loc=(sgn * 0.66, -0.35, -0.66), parent=root, size=0.18)
        bm_bd = bmesh.new()
        add_beveled_box(bm_bd, (-sgn * 0.31, 0.0, 0.0), (0.62, 3.76, 0.036), bevel=0.008, mat_idx=1)
        add_beveled_box(bm_bd, (-sgn * 0.31, 0.0, 0.020), (0.54, 3.60, 0.018), bevel=0.004, mat_idx=4)
        finalize_obj(bm_bd, f"{bname}_Mesh", all_mats, parent=bd, split_sharp_angle=35.0, use_planar_uv=False)
        bay_doors.append((sgn, bd))
        make_empty(f"Bay_Pylon_{'R' if sgn > 0 else 'L'}", loc=(sgn * 0.36, -0.35, -0.46), parent=root, size=0.16)

    # =========================================================================
    # 5. LOW-POLY FAR LOD (F35B_Far)
    # =========================================================================
    bm_far = bmesh.new()
    add_cylinder(bm_far, (0, 7.35, 0.0), (0, -6.10, 0.08), 0.05, 0.65, segs=8, mat_idx=1)
    add_beveled_box(bm_far, (0, -0.75, 0.30), (10.60, 2.80, 0.14), bevel=0.02, mat_idx=1)
    add_beveled_box(bm_far, (0, -6.00, 0.20), (6.60, 1.50, 0.10), bevel=0.02, mat_idx=1)
    far = finalize_obj(bm_far, "F35B_Far", all_mats, parent=root, split_sharp_angle=None, use_planar_uv=False)

    bpy.context.view_layer.update()
    lod0_tris = sum(sum(max(1, len(p.vertices) - 2) for p in o.data.polygons)
                    for o in bpy.data.objects if o.type == 'MESH' and o.name != "F35B_Far")
    far_tris = sum(max(1, len(p.vertices) - 2) for p in far.data.polygons)
    print(f"[F-35B Pass 6] LOD0={lod0_tris} tris, Far={far_tris} tris")

    bpy.ops.export_scene.gltf(
        filepath=GLTF_PATH, export_format='GLTF_SEPARATE', export_yup=True,
        export_texcoords=True, export_normals=True, export_materials='EXPORT',
        export_cameras=False, export_lights=False,
    )

    far.hide_render = True
    render_studio_shots(canopy, lf_door, aux_doors, nozzle, bay_doors, ventral_stovl_doors)


def render_studio_shots(canopy, lf_door, aux_doors, nozzle, bay_doors, ventral_stovl_doors):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 48
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 720
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.look = 'AgX - Punchy'

    world = bpy.data.worlds.new("StudioWorld")
    scene.world = world
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.72, 0.77, 0.84, 1.0)
    bg.inputs["Strength"].default_value = 0.66

    bm_fl = bmesh.new()
    add_beveled_box(bm_fl, (0, 0, -1.77), (60.0, 60.0, 0.10), bevel=0.0, mat_idx=0)
    m_deck = make_solid_mat("StudioDeck", (0.50, 0.52, 0.56), rough=0.78, metal=0.04)
    finalize_obj(bm_fl, "Studio_Deck", [m_deck], split_sharp_angle=None, use_planar_uv=False)

    def add_light(name, loc, rot, energy, size=10.0, col=(1, 1, 1)):
        ld = bpy.data.lights.new(name, type='AREA')
        ld.energy = energy
        ld.color = col
        ld.size = size
        lo = bpy.data.objects.new(name, ld)
        lo.location = loc
        lo.rotation_euler = rot
        bpy.context.collection.objects.link(lo)

    add_light("Key", (14.0, 14.0, 13.0), (math.radians(52), 0, math.radians(135)), 5600, size=9.0, col=(1.0, 0.97, 0.92))
    add_light("Fill", (-14.0, 8.0, 7.0), (math.radians(68), 0, math.radians(-62)), 2400, size=12.0, col=(0.86, 0.92, 1.0))
    add_light("Rim", (-6.0, -14.0, 10.0), (math.radians(54), 0, math.radians(-22)), 2900, size=9.0, col=(0.95, 0.98, 1.0))

    cam_d = bpy.data.cameras.new("Cam")
    cam_d.lens = 50.0
    cam = bpy.data.objects.new("Cam", cam_d)
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    def shoot(cam_pos, target, out_name, ortho_scale=None):
        if ortho_scale is not None:
            cam_d.type = 'ORTHO'
            cam_d.ortho_scale = ortho_scale
        else:
            cam_d.type = 'PERSP'
            cam_d.lens = 50.0
        cam.location = Vector(cam_pos)
        cam.rotation_euler = (Vector(target) - cam.location).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = os.path.join(RENDER_DIR, out_name)
        bpy.ops.render.render(write_still=True)

    # 0a. ORTHOGRAPHIC TOP-DOWN BLUEPRINT CHECK (full uncropped nose-to-stabilators planform!)
    shoot((0.0, 0.0, 22.0), (0.0, 0.0, 0.0), "f35b_ortho_top.png", ortho_scale=21.5)
    # 0b. ORTHOGRAPHIC SIDE-PROFILE BLUEPRINT CHECK (verifies nose, chopped-back canopy, flush wings!)
    shoot((22.0, 0.0, 0.2), (0.0, 0.0, 0.2), "f35b_ortho_side.png", ortho_scale=17.5)

    # 1. FULL UNCROPPED Front-3/4 hero matching ref9_f35b_hero_top34.jpg!
    shoot((14.0, 13.0, 7.8), (0.0, -0.2, 0.0), "f35b_1_front34_clean.png")

    # 2. FULL UNCROPPED Rear-3/4
    shoot((-13.2, -14.8, 5.8), (0.0, -0.8, 0.2), "f35b_3_rear34.png")

    # 3. TIGHT CLOSE-UP of CLOSED chopped-back F-35B canopy & flush LiftFan spine!
    shoot((3.7, 5.7, 2.05), (0.0, 3.65, 0.72), "f35b_4_cockpit_closed.png")

    # 4. TIGHT CLOSE-UP of OPEN canopy
    canopy.rotation_euler = (math.radians(-48.0), 0, 0)
    bpy.context.view_layer.update()
    shoot((3.1, 1.9, 2.55), (0.0, 3.90, 0.48), "f35b_5_cockpit_open.png")

    # 5. CLEAN STOVL HOVER / LANDING MODE: Curved rounded-top LiftFan_Door (+70 deg) + compact butterfly Aux Doors (+52 deg)!
    canopy.rotation_euler = (0, 0, 0)
    lf_door.rotation_euler = (math.radians(70.0), 0, 0)
    for sgn, ad in aux_doors:
        ad.rotation_euler = (0, math.radians(52.0 * sgn), 0)
    nozzle.rotation_euler = (math.radians(86.0), 0, 0)
    for sgn, vd in ventral_stovl_doors:
        vd.rotation_euler = (0, math.radians(-80.0 * sgn), 0)
    bpy.context.view_layer.update()
    shoot((15.4, 9.8, 4.8), (0.0, -0.4, 0.0), "f35b_2_stovl_hover.png")


if __name__ == "__main__":
    build_f35b()
