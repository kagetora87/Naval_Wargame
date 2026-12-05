"""Sikorsky MH-60R Seahawk ("Romeo") — AAA Hard-Surface Asset + 2048x2048 PBR Textures.

Real-world dimensions (exact 1:1 scale, 1 unit = 1 m):
  Main rotor diameter: 16.36 m (radius 8.18 m, 4 thin swept-tip NACA composite blades, Blade_1..4)
  Tail rotor diameter:  3.35 m (radius 1.67 m, 4 airfoil blades canted 20 deg on starboard pylon)
  Fuselage length:     ~15.26 m (19.76 m operating with rotors)
  Height:               5.10 m (all tires resting flush at Blender Z = 0.0)

Runtime Rigging Contract (Blender +Y forward, +X starboard, +Z up -> glTF export_yup=True gives Godot -Z forward, +Y up):
  MainRotor       -> Blade_1, Blade_2, Blade_3, Blade_4 (hinged at r=0.42 m root knuckles)
  TailFold        -> TailRotor (canted 20 deg), StabilatorFold (starboard-only stabilator)
  FlirTurret      -> AN/AAS-44C turret mounted ON TOP of forward chin shelf
  DoorGun_Mount   -> on cabin floor at open starboard doorway sill (clear hollow cabin behind it)
  Pylon_L1, Pylon_L2, Pylon_R1, Pylon_R2 -> exact ordnance hardpoint empties forward of doorway
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix, Euler

ROOT = r"D:\Naval Wargame"
MH60_DIR = os.path.join(ROOT, "assets", "aircraft", "mh60r")
TEX_DIR = os.path.join(MH60_DIR, "textures")
MK54_DIR = os.path.join(ROOT, "assets", "weapons", "mk54")
LIGHT_MISSILE_GLTF = os.path.join(ROOT, "assets", "weapons", "light_missile", "light_missile.gltf")
ARTIFACT_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\b948ef4d-380a-4f3b-aa6d-251d56f230ac"

for d in (MH60_DIR, TEX_DIR, MK54_DIR, ARTIFACT_DIR):
    os.makedirs(d, exist_ok=True)


# ================================================================ 1. Pure-NumPy 2048x2048 PBR Texture Engine
def save_png(arr, path, srgb=True):
    """Save float32 array [H, W, 3|4] where row 0 = UV v=0 (bottom), row H-1 = UV v=1 (top)."""
    h, w = arr.shape[:2]
    if arr.shape[2] == 3:
        rgba = np.concatenate([arr, np.ones((h, w, 1), np.float32)], axis=-1)
    else:
        rgba = arr.astype(np.float32)
    flat = np.clip(rgba, 0.0, 1.0).astype(np.float32).ravel()
    img = bpy.data.images.new("_tmp_mh60_tex", width=w, height=h, alpha=(arr.shape[2] == 4))
    img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    img.pixels.foreach_set(flat)
    img.update()
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def fbm_noise(h, w, seed, grids=(8, 24, 64, 160)):
    acc = np.zeros((h, w), np.float32)
    amp, tot = 1.0, 0.0
    for idx, g in enumerate(grids):
        rng = np.random.default_rng(seed + idx * 37)
        pts = rng.random((g + 1, g + 1), dtype=np.float32)
        ys = np.linspace(0, g - 1e-4, h)
        xs = np.linspace(0, g - 1e-4, w)
        y0 = np.floor(ys).astype(int)
        x0 = np.floor(xs).astype(int)
        fy = (ys - y0)[:, None]
        fx = (xs - x0)[None, :]
        fy = fy * fy * (3.0 - 2.0 * fy)
        fx = fx * fx * (3.0 - 2.0 * fx)
        v = (
            (pts[y0[:, None], x0[None, :]] * (1.0 - fx) + pts[y0[:, None], x0[None, :] + 1] * fx) * (1.0 - fy)
            + (pts[y0[:, None] + 1, x0[None, :]] * (1.0 - fx) + pts[y0[:, None] + 1, x0[None, :] + 1] * fx) * fy
        )
        acc += v * amp
        tot += amp
        amp *= 0.48
    return acc / tot


def normal_from_height(hgt, strength=2.2):
    gy, gx = np.gradient(hgt)
    n = np.dstack([-gx * strength, -gy * strength, np.ones_like(hgt, np.float32)])
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return n * 0.5 + 0.5


# Vector stroke font (coordinates in 0..1 x 0..1, origin bottom-left) for crisp anti-aliased stencils
FONT_STROKES = {
    "N": [((0.1, 0.0), (0.1, 1.0)), ((0.1, 1.0), (0.9, 0.0)), ((0.9, 0.0), (0.9, 1.0))],
    "A": [((0.1, 0.0), (0.5, 1.0)), ((0.5, 1.0), (0.9, 0.0)), ((0.25, 0.36), (0.75, 0.36))],
    "V": [((0.1, 1.0), (0.5, 0.0)), ((0.5, 0.0), (0.9, 1.0))],
    "Y": [((0.1, 1.0), (0.5, 0.5)), ((0.9, 1.0), (0.5, 0.5)), ((0.5, 0.5), (0.5, 0.0))],
    "7": [((0.1, 1.0), (0.9, 1.0)), ((0.9, 1.0), (0.35, 0.0))],
    "0": [((0.2, 0.0), (0.8, 0.0)), ((0.8, 0.0), (0.9, 0.2)), ((0.9, 0.2), (0.9, 0.8)), ((0.9, 0.8), (0.8, 1.0)),
          ((0.8, 1.0), (0.2, 1.0)), ((0.2, 1.0), (0.1, 0.8)), ((0.1, 0.8), (0.1, 0.2)), ((0.1, 0.2), (0.2, 0.0))],
    "1": [((0.3, 0.85), (0.55, 1.0)), ((0.55, 1.0), (0.55, 0.0)), ((0.25, 0.0), (0.85, 0.0))],
    "D": [((0.15, 0.0), (0.15, 1.0)), ((0.15, 1.0), (0.65, 1.0)), ((0.65, 1.0), (0.9, 0.72)),
          ((0.9, 0.72), (0.9, 0.28)), ((0.9, 0.28), (0.65, 0.0)), ((0.65, 0.0), (0.15, 0.0))],
    "G": [((0.85, 0.85), (0.65, 1.0)), ((0.65, 1.0), (0.25, 1.0)), ((0.25, 1.0), (0.1, 0.75)),
          ((0.1, 0.75), (0.1, 0.25)), ((0.1, 0.25), (0.25, 0.0)), ((0.25, 0.0), (0.75, 0.0)),
          ((0.75, 0.0), (0.9, 0.2)), ((0.9, 0.2), (0.9, 0.45)), ((0.9, 0.45), (0.52, 0.45))],
    "E": [((0.85, 1.0), (0.15, 1.0)), ((0.15, 1.0), (0.15, 0.0)), ((0.15, 0.0), (0.85, 0.0)), ((0.15, 0.52), (0.72, 0.52))],
    "R": [((0.15, 0.0), (0.15, 1.0)), ((0.15, 1.0), (0.72, 1.0)), ((0.72, 1.0), (0.88, 0.82)),
          ((0.88, 0.82), (0.88, 0.62)), ((0.88, 0.62), (0.72, 0.50)), ((0.72, 0.50), (0.15, 0.50)),
          ((0.55, 0.50), (0.9, 0.0))],
    "S": [((0.85, 0.86), (0.68, 1.0)), ((0.68, 1.0), (0.28, 1.0)), ((0.28, 1.0), (0.12, 0.82)),
          ((0.12, 0.82), (0.12, 0.62)), ((0.12, 0.62), (0.88, 0.38)), ((0.88, 0.38), (0.88, 0.16)),
          ((0.88, 0.16), (0.70, 0.0)), ((0.70, 0.0), (0.25, 0.0)), ((0.25, 0.0), (0.12, 0.15))],
    "C": [((0.88, 0.82), (0.68, 1.0)), ((0.68, 1.0), (0.28, 1.0)), ((0.28, 1.0), (0.12, 0.78)),
          ((0.12, 0.78), (0.12, 0.22)), ((0.12, 0.22), (0.28, 0.0)), ((0.28, 0.0), (0.68, 0.0)), ((0.68, 0.0), (0.88, 0.18))],
    "U": [((0.15, 1.0), (0.15, 0.22)), ((0.15, 0.22), (0.30, 0.0)), ((0.30, 0.0), (0.70, 0.0)),
          ((0.70, 0.0), (0.85, 0.22)), ((0.85, 0.22), (0.85, 1.0))],
}


def draw_segment_mask(mask, x0, y0, x1, y1, radius):
    h, w = mask.shape
    pad = int(math.ceil(radius + 2))
    ix0 = max(0, int(min(x0, x1)) - pad)
    ix1 = min(w, int(max(x0, x1)) + pad + 1)
    iy0 = max(0, int(min(y0, y1)) - pad)
    iy1 = min(h, int(max(y0, y1)) + pad + 1)
    if ix0 >= ix1 or iy0 >= iy1:
        return
    xs = np.arange(ix0, ix1, dtype=np.float32)[None, :]
    ys = np.arange(iy0, iy1, dtype=np.float32)[:, None]
    dx, dy = x1 - x0, y1 - y0
    l2 = dx * dx + dy * dy + 1e-6
    t = np.clip(((xs - x0) * dx + (ys - y0) * dy) / l2, 0.0, 1.0)
    dist = np.hypot(xs - (x0 + t * dx), ys - (y0 + t * dy))
    val = np.clip(radius + 0.75 - dist, 0.0, 1.0)
    mask[iy0:iy1, ix0:ix1] = np.maximum(mask[iy0:iy1, ix0:ix1], val)


def stamp_text(alb, text, u_center, v_center, char_w_uv, char_h_uv, color, thickness_px=3.5, flip180=False, spacing=1.22):
    H, W = alb.shape[:2]
    n = len(text)
    total_w = char_w_uv * (n * spacing - (spacing - 1.0))
    mask = np.zeros((H, W), np.float32)
    for idx, ch in enumerate(text):
        strokes = FONT_STROKES.get(ch.upper())
        if not strokes:
            continue
        x_start_rel = -0.5 * total_w + idx * char_w_uv * spacing
        for (ax, ay), (bx, by) in strokes:
            u0_rel = x_start_rel + ax * char_w_uv
            v0_rel = (ay - 0.5) * char_h_uv
            u1_rel = x_start_rel + bx * char_w_uv
            v1_rel = (by - 0.5) * char_h_uv
            if flip180:
                u0_rel, v0_rel = -u0_rel, -v0_rel
                u1_rel, v1_rel = -u1_rel, -v1_rel
            draw_segment_mask(
                mask,
                (u_center + u0_rel) * (W - 1),
                (v_center + v0_rel) * (H - 1),
                (u_center + u1_rel) * (W - 1),
                (v_center + v1_rel) * (H - 1),
                thickness_px,
            )
    col = np.array(color, np.float32)
    alb[:] = alb * (1.0 - mask[..., None]) + col * mask[..., None]


def stamp_star_and_bar(alb, u_c, v_c, rad_u, rad_v, color, bg_color, flip180=False):
    """Low-vis US Navy national insignia (circle + 5-point star + side bars)."""
    H, W = alb.shape[:2]
    cx, cy = u_c * (W - 1), v_c * (H - 1)
    rx, ry = rad_u * W, rad_v * H
    ix0, ix1 = max(0, int(cx - rx * 2.4)), min(W, int(cx + rx * 2.4) + 1)
    iy0, iy1 = max(0, int(cy - ry * 1.4)), min(H, int(cy + ry * 1.4) + 1)
    xs = (np.arange(ix0, ix1, dtype=np.float32)[None, :] - cx) / max(rx, 1.0)
    ys = (np.arange(iy0, iy1, dtype=np.float32)[:, None] - cy) / max(ry, 1.0)
    if flip180:
        xs, ys = -xs, -ys
    r = np.hypot(xs, ys)
    # Outer ring
    ring = np.clip((1.05 - r) * 8.0, 0.0, 1.0) * np.clip((r - 0.82) * 8.0, 0.0, 1.0)
    # Side bars (with center stripe)
    bar = (np.abs(xs) > 0.92) & (np.abs(xs) < 2.15) & (np.abs(ys) < 0.36)
    bar_mid = (np.abs(xs) > 0.98) & (np.abs(xs) < 2.08) & (np.abs(ys) < 0.12)
    # 5-point star via polar radius function
    ang = np.arctan2(ys, xs) - math.pi * 0.5
    ang5 = (ang % (2.0 * math.pi / 5.0)) - math.pi / 5.0
    r_star = 0.34 / np.maximum(np.cos(ang5) * 0.82 + np.abs(np.sin(ang5)) * 0.58, 0.25)
    star = np.clip((r_star * 0.85 - r) * 10.0, 0.0, 1.0)
    ins = np.clip(ring + star + bar.astype(np.float32) * 0.9 - bar_mid.astype(np.float32) * 0.55, 0.0, 1.0)
    col = np.array(color, np.float32)
    alb[iy0:iy1, ix0:ix1] = alb[iy0:iy1, ix0:ix1] * (1.0 - ins[..., None]) + col * ins[..., None]


def stamp_squadron_crest(alb, u_c, v_c, rad_u, rad_v, flip180=False):
    """Crisp high-res vector-drawn US Navy HSM squadron shield emblem (shield + swept wings + star)."""
    H, W = alb.shape[:2]
    cx, cy = u_c * (W - 1), v_c * (H - 1)
    rx, ry = rad_u * W, rad_v * H
    ix0, ix1 = max(0, int(cx - rx * 1.6)), min(W, int(cx + rx * 1.6) + 1)
    iy0, iy1 = max(0, int(cy - ry * 1.6)), min(H, int(cy + ry * 1.6) + 1)
    xs = (np.arange(ix0, ix1, dtype=np.float32)[None, :] - cx) / max(rx, 1.0)
    ys = (np.arange(iy0, iy1, dtype=np.float32)[:, None] - cy) / max(ry, 1.0)
    if flip180:
        xs, ys = -xs, -ys
    # Heraldic shield SDF (flat top, tapered pointed bottom)
    w_lim = np.where(ys >= 0.0, 0.88, 0.88 * np.clip(1.0 - (np.maximum(-ys, 0.0) ** 1.45) * 0.92, 0.0, 1.0))
    d_shield = np.maximum(np.abs(xs) - w_lim, np.maximum(ys - 0.86, -ys - 1.02))
    outer = np.clip(-d_shield * 16.0, 0.0, 1.0)
    inner = np.clip((-d_shield - 0.11) * 16.0, 0.0, 1.0)
    # Swept geometric wings inside shield
    wing_y = 0.06 + 0.34 * np.abs(xs)
    wings = (np.abs(ys - wing_y) < 0.14) & (np.abs(xs) > 0.14) & (np.abs(xs) < 0.72)
    wings2 = (np.abs(ys - (wing_y - 0.24)) < 0.09) & (np.abs(xs) > 0.18) & (np.abs(xs) < 0.56)
    # Crisp 5-point star at top center
    r = np.hypot(xs, ys - 0.42)
    ang = np.arctan2(ys - 0.42, xs) - math.pi * 0.5
    ang5 = (ang % (2.0 * math.pi / 5.0)) - math.pi / 5.0
    r_star = 0.15 / np.maximum(np.cos(ang5) * 0.82 + np.abs(np.sin(ang5)) * 0.58, 0.25)
    star = np.clip((r_star * 0.95 - r) * 18.0, 0.0, 1.0)
    emblem = np.clip(wings.astype(np.float32) + wings2.astype(np.float32) + star, 0.0, 1.0) * inner

    sub = alb[iy0:iy1, ix0:ix1]
    c_rim = np.array([0.15, 0.17, 0.20], np.float32)
    c_bg = np.array([0.33, 0.36, 0.40], np.float32)
    c_hi = np.array([0.58, 0.61, 0.64], np.float32)
    sub[:] = sub * (1.0 - outer[..., None]) + c_rim * outer[..., None]
    sub[:] = sub * (1.0 - inner[..., None]) + c_bg * inner[..., None]
    sub[:] = sub * (1.0 - emblem[..., None]) + c_hi * emblem[..., None]


def generate_textures():
    W, H = 2048, 2048
    n = fbm_noise(H, W, 601, (8, 24, 64, 160))
    n2 = fbm_noise(H, W, 733, (16, 48, 128, 256))
    n_salt = fbm_noise(H, W, 919, (12, 36, 96))

    u = np.linspace(0.0, 1.0, W, dtype=np.float32)[None, :]  # 0 = tail fold (-6.65), 1 = nose (+5.35)
    v = np.linspace(0.0, 1.0, H, dtype=np.float32)[:, None]  # 0 = belly, 0.25 = stbd, 0.5 = top, 0.75 = port, 1.0 = belly

    # Authentic US Navy TPS two-tone haze grey: FS 36320 upper (~0.37,0.40,0.43), FS 36375 lower (~0.48,0.51,0.54)
    top_mask = np.clip(1.0 - np.abs(v - 0.5) / 0.27, 0.0, 1.0)
    top_mask = top_mask * top_mask * (3.0 - 2.0 * top_mask)

    alb = np.empty((H, W, 3), np.float32)
    alb[..., 0] = (0.48 - 0.105 * top_mask) + 0.026 * (n - 0.5) + 0.015 * (n_salt - 0.5)
    alb[..., 1] = (0.51 - 0.100 * top_mask) + 0.026 * (n - 0.5) + 0.015 * (n_salt - 0.5)
    alb[..., 2] = (0.54 - 0.092 * top_mask) + 0.026 * (n - 0.5) + 0.015 * (n_salt - 0.5)

    hgt = (n2 - 0.5) * 0.014
    rough = 0.44 + 0.12 * n + 0.06 * (n_salt - 0.5) - 0.04 * top_mask
    metal = np.full((H, W), 0.12, np.float32)
    ao = np.ones((H, W), np.float32)

    # Crisp aircraft panel seams & station frames
    u_seams = (0.04, 0.14, 0.24, 0.34, 0.44, 0.53, 0.63, 0.72, 0.80, 0.88, 0.94)
    v_seams = (0.12, 0.22, 0.34, 0.44, 0.56, 0.66, 0.78, 0.88)
    for uf in u_seams:
        m = np.abs(u - uf) < 0.00065
        mb = np.broadcast_to(m, (H, W))
        hgt[mb] -= 0.055
        alb[mb] *= 0.92
        ao[mb] *= 0.90
        rough[mb] = np.minimum(rough[mb] + 0.08, 0.95)
        # Rivet dots flanking each station seam
        rv_u = np.abs(u - (uf + 0.0022)) < 0.00045
        rv_u |= np.abs(u - (uf - 0.0022)) < 0.00045
        rv_v = (np.sin(v * math.pi * 240.0) > 0.78)
        rm = rv_u & rv_v
        hgt[rm] -= 0.025
        alb[rm] *= 0.96

    for vf in v_seams:
        m = np.abs(v - vf) < 0.00060
        mb = np.broadcast_to(m, (H, W))
        hgt[mb] -= 0.045
        alb[mb] *= 0.94
        ao[mb] *= 0.92

    # Access hatches along aft tail boom only (keep cockpit & nose panels clean — zero ghost window outlines!)
    for hu0, hu1, hv0, hv1 in [
        (0.26, 0.32, 0.20, 0.28), (0.26, 0.32, 0.72, 0.80),
        (0.45, 0.50, 0.70, 0.78),
    ]:
        edge_u = ((np.abs(u - hu0) < 0.0007) | (np.abs(u - hu1) < 0.0007)) & (v >= hv0) & (v <= hv1)
        edge_v = ((np.abs(v - hv0) < 0.0007) | (np.abs(v - hv1) < 0.0007)) & (u >= hu0) & (u <= hu1)
        em = edge_u | edge_v
        hgt[em] -= 0.06
        alb[em] *= 0.88
        ao[em] *= 0.86

    # Heavy realistic exhaust soot streaks trailing aft from both T700 exhaust shrouds (u=0.14..0.44)
    soot_u = np.clip((u - 0.12) / 0.24, 0.0, 1.0) * np.clip((0.46 - u) / 0.06, 0.0, 1.0)
    soot_v = np.exp(-((v - 0.40) / 0.042) ** 2) + np.exp(-((v - 0.60) / 0.042) ** 2)
    soot = np.clip(soot_u * soot_v * (0.72 + 0.58 * n2), 0.0, 0.80)
    alb *= (1.0 - 0.68 * soot)[..., None]
    rough = np.clip(rough + 0.32 * soot, 0.15, 0.96)

    # Matte black non-skid walkways on upper cabin deck / engine cowling shoulders (NO dark stripe on nose!)
    walk = (
        np.clip((u - 0.42) / 0.012, 0.0, 1.0)
        * np.clip((0.72 - u) / 0.012, 0.0, 1.0)
        * np.clip(1.0 - np.abs(v - 0.50) / 0.072, 0.0, 1.0)
    )
    alb = alb * (1.0 - 0.72 * walk)[..., None] + np.array([0.11, 0.12, 0.13], np.float32) * (0.72 * walk)[..., None]
    rough = rough * (1.0 - walk) + 0.90 * walk
    hgt += walk * (n2 - 0.5) * 0.036

    # Maritime salt grime & hydraulic oil weathering along belly and lower fuselage
    belly = np.clip(1.0 - np.minimum(v, 1.0 - v) / 0.16, 0.0, 1.0)
    alb *= (1.0 - 0.16 * belly * (0.45 + 0.55 * n))[..., None]
    ao *= (1.0 - 0.14 * belly)
    rough = np.clip(rough + 0.14 * belly * n_salt + 0.06 * (n2 - 0.5), 0.15, 0.96)

    # ---- Authentic US Navy Low-Vis Markings (readable right-side-up on BOTH port & starboard, ZERO window overlap!)
    ink_dark = (0.15, 0.17, 0.20)
    ink_med = (0.21, 0.24, 0.27)
    ink_res = (0.48, 0.45, 0.22)  # subdued low-vis rescue yellow-grey

    # "NAVY" on both sides of the tail boom (Y = -5.4..-3.9 -> u ~ 0.10..0.22)
    stamp_text(alb, "NAVY", 0.165, 0.255, 0.022, 0.036, ink_dark, thickness_px=4.8, flip180=False)
    stamp_text(alb, "NAVY", 0.165, 0.745, 0.022, 0.036, ink_dark, thickness_px=4.8, flip180=True)

    # "701" modex centered cleanly on solid forward cheek panel (generous margin above chin window bezel!)
    stamp_text(alb, "701", 0.862, 0.292, 0.012, 0.021, ink_dark, thickness_px=3.6, flip180=False)
    stamp_text(alb, "701", 0.862, 0.708, 0.012, 0.021, ink_dark, thickness_px=3.6, flip180=True)

    # Low-vis US Star-and-Bar national insignia on aft cabin sides (Y ~ -2.1 -> u ~ 0.38)
    stamp_star_and_bar(alb, 0.375, 0.265, 0.014, 0.016, ink_med, (0.45, 0.48, 0.51), flip180=False)
    stamp_star_and_bar(alb, 0.375, 0.735, 0.014, 0.016, ink_med, (0.45, 0.48, 0.51), flip180=True)

    # Crisp vector HSM squadron shield crest forward of starboard doorway & on port forward cabin
    stamp_squadron_crest(alb, 0.695, 0.278, 0.015, 0.021, flip180=False)
    stamp_squadron_crest(alb, 0.695, 0.722, 0.015, 0.021, flip180=True)

    # Clean "RESCUE" stencil on solid airframe panel just aft of cockpit door seam (ZERO seam overlap!)
    stamp_text(alb, "RESCUE", 0.722, 0.248, 0.0050, 0.0090, ink_res, thickness_px=1.8, flip180=False)
    stamp_text(alb, "RESCUE", 0.722, 0.752, 0.0050, 0.0090, ink_res, thickness_px=1.8, flip180=True)
    stamp_text(alb, "DANGER", 0.055, 0.275, 0.0055, 0.0095, ink_dark, thickness_px=1.8, flip180=False)
    stamp_text(alb, "DANGER", 0.055, 0.725, 0.0055, 0.0095, ink_dark, thickness_px=1.8, flip180=True)

    alb_path = os.path.join(TEX_DIR, "mh60r_airframe_albedo.png")
    nrm_path = os.path.join(TEX_DIR, "mh60r_airframe_normal.png")
    orm_path = os.path.join(TEX_DIR, "mh60r_airframe_orm.png")
    save_png(alb, alb_path, srgb=True)
    save_png(normal_from_height(hgt, 1.8), nrm_path, srgb=False)
    save_png(np.dstack([np.clip(ao, 0.25, 1.0), np.clip(rough, 0.14, 0.96), np.clip(metal, 0.0, 1.0)]), orm_path, srgb=False)

    # ---- Dedicated 1024x512 Main Rotor Blade PBR texture (flush painted high-vis tip stripes + titanium leading edge!)
    BW, BH = 1024, 512
    bu = np.linspace(0.0, 1.0, BW, dtype=np.float32)[None, :]  # 0 = root, 1 = tip
    bv = np.linspace(0.0, 1.0, BH, dtype=np.float32)[:, None]  # 0/1 = trailing edge, 0.5 = leading edge
    bn = fbm_noise(BH, BW, 808, (8, 32, 96))

    b_alb = np.empty((BH, BW, 3), np.float32)
    b_alb[..., 0] = 0.12 + 0.02 * (bn - 0.5)
    b_alb[..., 1] = 0.13 + 0.02 * (bn - 0.5)
    b_alb[..., 2] = 0.14 + 0.02 * (bn - 0.5)
    b_rough = 0.42 + 0.08 * bn
    b_metal = np.full((BH, BW), 0.18, np.float32)

    # Titanium leading-edge erosion strip (bv near 0.5)
    le = np.clip(1.0 - np.abs(bv - 0.5) / 0.09, 0.0, 1.0)
    le = (le > 0.35).astype(np.float32) * (bu > 0.06)
    b_alb = b_alb * (1.0 - le)[..., None] + np.array([0.52, 0.54, 0.57], np.float32) * le[..., None]
    b_metal = b_metal * (1.0 - le) + 0.82 * le
    b_rough = b_rough * (1.0 - le) + 0.26 * le

    # Flush painted high-vis yellow + white tip warning stripes (u = 0.87..0.95)
    yel = ((bu >= 0.885) & (bu <= 0.925)).astype(np.float32)
    wht = (((bu >= 0.865) & (bu < 0.885)) | ((bu > 0.925) & (bu <= 0.945))).astype(np.float32)
    b_alb = b_alb * (1.0 - yel)[..., None] + np.array([0.88, 0.72, 0.10], np.float32) * yel[..., None]
    b_alb = b_alb * (1.0 - wht)[..., None] + np.array([0.84, 0.85, 0.86], np.float32) * wht[..., None]
    b_metal = b_metal * (1.0 - np.maximum(yel, wht)) + 0.05 * np.maximum(yel, wht)
    b_rough = b_rough * (1.0 - np.maximum(yel, wht)) + 0.36 * np.maximum(yel, wht)

    balb_path = os.path.join(TEX_DIR, "mh60r_blade_albedo.png")
    borm_path = os.path.join(TEX_DIR, "mh60r_blade_orm.png")
    save_png(b_alb, balb_path, srgb=True)
    save_png(np.dstack([np.ones((BH, BW), np.float32), np.clip(b_rough, 0.15, 0.95), np.clip(b_metal, 0.0, 1.0)]), borm_path, srgb=False)
    return alb_path, nrm_path, orm_path, balb_path, borm_path


# ================================================================ 2. Scene, Material & Geometry Helpers
def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_pbr_mat(name, alb_path, nrm_path, orm_path, normal_strength=0.45):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")

    def img_node(path, colorspace):
        n = nt.nodes.new("ShaderNodeTexImage")
        n.image = bpy.data.images.load(path)
        n.image.colorspace_settings.name = colorspace
        return n

    t_alb = img_node(alb_path, "sRGB")
    t_orm = img_node(orm_path, "Non-Color")
    nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])

    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(t_orm.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])

    if nrm_path:
        t_nrm = img_node(nrm_path, "Non-Color")
        nmap = nt.nodes.new("ShaderNodeNormalMap")
        nmap.inputs["Strength"].default_value = normal_strength
        nt.links.new(t_nrm.outputs["Color"], nmap.inputs["Color"])
        nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def make_mat(name, color, roughness=0.45, metallic=0.15, emission=None, alpha=1.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    if alpha < 0.99:
        bsdf.inputs["Alpha"].default_value = alpha
        if "IOR" in bsdf.inputs:
            bsdf.inputs["IOR"].default_value = 1.52
        if hasattr(mat, "blend_method"):
            mat.blend_method = "BLEND"
    if emission:
        bsdf.inputs["Emission Color"].default_value = (*emission, 1.0)
        bsdf.inputs["Emission Strength"].default_value = 1.4
    return mat


def add_obj(name, bm, mat, parent=None, loc=(0, 0, 0), rot=(0, 0, 0), smooth=True, auto_sharp_deg=44.0):
    """Create object with clean outward normals and sharp-edge splitting to eliminate shading smudges."""
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if smooth and auto_sharp_deg is not None:
        thresh = math.radians(auto_sharp_deg)
        sharp_edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > thresh]
        if sharp_edges:
            bmesh.ops.split_edges(bm, edges=sharp_edges)
    mesh = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    if smooth:
        for p in mesh.polygons:
            p.use_smooth = True
    obj = bpy.data.objects.new(name, mesh)
    obj.data.materials.append(mat)
    bpy.context.collection.objects.link(obj)
    obj.location = loc
    obj.rotation_euler = rot
    if parent:
        obj.parent = parent
    return obj


def add_empty(name, parent, loc=(0, 0, 0), rot=(0, 0, 0)):
    e = bpy.data.objects.new(name, None)
    e.empty_display_size = 0.25
    bpy.context.collection.objects.link(e)
    e.location = loc
    e.rotation_euler = rot
    e.parent = parent
    return e


def make_box(bm, center, size, rot_euler=(0, 0, 0), bevel=0.0):
    mat = Matrix.Translation(center) @ Euler(rot_euler).to_matrix().to_4x4() @ Matrix.Diagonal((*size, 1.0))
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=mat)
    if bevel > 0.0:
        edges = list({e for v in res["verts"] for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=2, affect="EDGES")


def make_cyl_y(bm, y0, y1, r0, r1, seg=24, cx=0.0, cz=0.0, cap0=True, cap1=True):
    ring0, ring1 = [], []
    for i in range(seg):
        a = 2.0 * math.pi * i / seg
        ca, sa = math.cos(a), math.sin(a)
        ring0.append(bm.verts.new((cx + ca * r0, y0, cz + sa * r0)))
        ring1.append(bm.verts.new((cx + ca * r1, y1, cz + sa * r1)))
    for i in range(seg):
        j = (i + 1) % seg
        bm.faces.new((ring0[i], ring0[j], ring1[j], ring1[i]))
    if cap0 and r0 > 1e-4:
        bm.faces.new(list(reversed(ring0)))
    if cap1 and r1 > 1e-4:
        bm.faces.new(ring1)


def make_tube(bm, p0, p1, r0, r1=None, seg=12, cap=True):
    if r1 is None:
        r1 = r0
    v0, v1 = Vector(p0), Vector(p1)
    d = v1 - v0
    if d.length < 1e-5:
        return
    z_axis = d.normalized()
    up = Vector((0, 0, 1)) if abs(z_axis.z) < 0.9 else Vector((1, 0, 0))
    x_axis = up.cross(z_axis).normalized()
    y_axis = z_axis.cross(x_axis).normalized()
    rA, rB = [], []
    for i in range(seg):
        a = 2.0 * math.pi * i / seg
        off = x_axis * math.cos(a) + y_axis * math.sin(a)
        rA.append(bm.verts.new(v0 + off * r0))
        rB.append(bm.verts.new(v1 + off * r1))
    for i in range(seg):
        j = (i + 1) % seg
        bm.faces.new((rA[i], rA[j], rB[j], rB[i]))
    if cap:
        bm.faces.new(list(reversed(rA)))
        bm.faces.new(rB)


def naca00xx(x, thickness=0.12):
    x = max(0.0, min(1.0, x))
    return 5.0 * thickness * (0.2969 * math.sqrt(x) - 0.1260 * x - 0.3516 * x**2 + 0.2843 * x**3 - 0.1036 * x**4)


def make_airfoil_loft(bm, stations, thickness=0.12, n_pts=14, blade_uv=False):
    xs = [0.5 * (1.0 - math.cos(math.pi * i / (n_pts - 1))) for i in range(n_pts)]
    profile = [(x - 0.30, naca00xx(x, thickness)) for x in xs]
    profile += [(x - 0.30, -naca00xx(x, thickness)) for x in reversed(xs[1:-1])]
    rings = []
    for c_vec, ch_vec, th_vec in stations:
        rings.append([bm.verts.new(c_vec + ch_vec * px + th_vec * py) for px, py in profile])
    np_ = len(profile)
    uv_layer = bm.loops.layers.uv.verify() if blade_uv else None
    n_st = len(rings)
    # Compute cumulative span fractions for blade UVs
    span_u = [0.0]
    for s in range(1, n_st):
        span_u.append(span_u[-1] + (stations[s][0] - stations[s - 1][0]).length)
    tot_span = max(span_u[-1], 1e-4)
    span_u = [su / tot_span for su in span_u]

    for s in range(n_st - 1):
        u0, u1 = span_u[s], span_u[s + 1]
        for i in range(np_):
            j = (i + 1) % np_
            f = bm.faces.new((rings[s][i], rings[s][j], rings[s + 1][j], rings[s + 1][i]))
            if blade_uv:
                # i=0 is leading edge (v=0.5), wrapping around to trailing edge (v=0/1)
                v0 = 0.5 + (i / np_ if i <= np_ // 2 else (i - np_) / np_)
                v1 = 0.5 + (j / np_ if j <= np_ // 2 else (j - np_) / np_)
                f.loops[0][uv_layer].uv = (u0, v0)
                f.loops[1][uv_layer].uv = (u0, v1)
                f.loops[2][uv_layer].uv = (u1, v1)
                f.loops[3][uv_layer].uv = (u1, v0)
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])


def box_uv_project(bm, y_min=-6.65, y_max=5.20):
    """Map secondary airframe parts strictly onto clean weathered grey atlas patches (NEVER walkway/soot/text!)."""
    uv_layer = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal
        for lp in f.loops:
            co = lp.vert.co
            # Clean weathered two-tone grey strip at u in [0.23, 0.33], v in [0.30..0.35] (side) or [0.45..0.48] (upper)
            u = 0.24 + ((co.y * 0.03) % 0.09)
            if abs(n.z) > 0.65:
                v = 0.34 if n.z > 0 else 0.14
            else:
                v = 0.31 + ((co.z * 0.02) % 0.04)
            lp[uv_layer].uv = (u, v)


def export_gltf(filepath):
    bpy.ops.export_scene.gltf(
        filepath=filepath,
        export_format="GLTF_SEPARATE",
        export_yup=True,
        export_apply=False,
        export_materials="EXPORT",
    )


# ================================================================ 3. MK 54 LIGHTWEIGHT TORPEDO
def build_mk54():
    clear_scene()
    root = bpy.data.objects.new("Mk54", None)
    bpy.context.collection.objects.link(root)

    m_body = make_mat("M_Torp_Body", (0.16, 0.20, 0.18), roughness=0.40, metallic=0.28)
    m_nose = make_mat("M_Torp_Nose", (0.85, 0.36, 0.06), roughness=0.30, metallic=0.12)
    m_band = make_mat("M_Torp_Band", (0.82, 0.72, 0.12), roughness=0.35, metallic=0.10)
    m_shroud = make_mat("M_Torp_Shroud", (0.24, 0.26, 0.28), roughness=0.32, metallic=0.55)

    bm = bmesh.new()
    make_cyl_y(bm, -0.96, 1.08, 0.162, 0.162, seg=24)
    make_cyl_y(bm, -1.28, -0.96, 0.082, 0.162, seg=24)
    add_obj("Mk54_Body", bm, m_body, root)

    bm = bmesh.new()
    make_cyl_y(bm, 1.08, 1.24, 0.162, 0.132, seg=24)
    make_cyl_y(bm, 1.24, 1.33, 0.132, 0.072, seg=24)
    make_cyl_y(bm, 1.33, 1.36, 0.072, 0.015, seg=24)
    add_obj("Mk54_Nose", bm, m_nose, root)

    bm = bmesh.new()
    make_cyl_y(bm, 0.78, 0.85, 0.164, 0.164, seg=24, cap0=False, cap1=False)
    add_obj("Mk54_Band", bm, m_band, root)

    bm = bmesh.new()
    make_cyl_y(bm, -1.36, -1.16, 0.155, 0.155, seg=24, cap0=False, cap1=False)
    for k in range(4):
        ang = math.radians(k * 90)
        ca, sa = math.cos(ang), math.sin(ang)
        make_box(bm, (ca * 0.115, -1.24, sa * 0.115), (0.14, 0.22, 0.014), (0, -ang, 0))
    add_obj("Mk54_Tail", bm, m_shroud, root)

    export_gltf(os.path.join(MK54_DIR, "mk54.gltf"))
    print("Exported mk54.gltf")


# ================================================================ 4. SIKORSKY MH-60R SEAHAWK
def build_mh60r():
    clear_scene()
    alb_p, nrm_p, orm_p, balb_p, borm_p = generate_textures()

    root = bpy.data.objects.new("MH60R", None)
    bpy.context.collection.objects.link(root)

    # PBR Materials
    m_air = make_pbr_mat("M_MH60_Airframe", alb_p, nrm_p, orm_p, normal_strength=0.45)
    m_blade = make_pbr_mat("M_MH60_Blade", balb_p, None, borm_p)
    m_dark = make_mat("M_MH60_Dark", (0.10, 0.11, 0.12), roughness=0.44, metallic=0.45)
    m_exhaust = make_mat("M_MH60_Exhaust", (0.07, 0.07, 0.075), roughness=0.62, metallic=0.35)
    m_intake_in = make_mat("M_MH60_IntakeDuct", (0.010, 0.012, 0.014), roughness=0.70, metallic=0.10)
    m_glass = make_mat("M_MH60_Glass", (0.010, 0.022, 0.036), roughness=0.02, metallic=0.32, alpha=0.62)
    bsdf_gl = m_glass.node_tree.nodes.get("Principled BSDF")
    if bsdf_gl and "Coat Weight" in bsdf_gl.inputs:
        bsdf_gl.inputs["Coat Weight"].default_value = 1.0
        bsdf_gl.inputs["Coat Roughness"].default_value = 0.02
    m_mullion = make_mat("M_MH60_Mullion", (0.10, 0.11, 0.12), roughness=0.42, metallic=0.22)  # crisp dark rubber window gaskets/mullions
    m_cabin_wall = make_mat("M_MH60_CabinWall", (0.44, 0.46, 0.48), roughness=0.72, metallic=0.08)
    m_cabin_floor = make_mat("M_MH60_CabinFloor", (0.20, 0.22, 0.24), roughness=0.78, metallic=0.15)
    m_seat = make_mat("M_MH60_Seat", (0.14, 0.16, 0.15), roughness=0.76, metallic=0.08)
    m_mfd = make_mat("M_MH60_MFD", (0.05, 0.18, 0.12), roughness=0.18, metallic=0.05, emission=(0.10, 0.55, 0.35))
    m_rubber = make_mat("M_MH60_Tire", (0.055, 0.058, 0.062), roughness=0.88, metallic=0.02)
    m_chrome = make_mat("M_MH60_Chrome", (0.78, 0.80, 0.82), roughness=0.12, metallic=0.96)
    m_metal = make_mat("M_MH60_Metal", (0.36, 0.38, 0.40), roughness=0.32, metallic=0.74)
    m_radome = make_mat("M_MH60_Radome", (0.54, 0.56, 0.58), roughness=0.42, metallic=0.06)
    m_bulkhead = make_mat("M_MH60_Bulkhead", (0.14, 0.15, 0.16), roughness=0.58, metallic=0.42)
    m_hoist_yel = make_mat("M_MH60_HoistAccent", (0.85, 0.68, 0.10), roughness=0.36, metallic=0.12)
    m_tail_tip = make_mat("M_MH60_TailTip", (0.82, 0.14, 0.10), roughness=0.36, metallic=0.06)
    m_nav_r = make_mat("M_Nav_Red", (0.9, 0.1, 0.1), roughness=0.15, emission=(1.0, 0.15, 0.1))
    m_nav_g = make_mat("M_Nav_Green", (0.1, 0.9, 0.2), roughness=0.15, emission=(0.15, 1.0, 0.25))
    m_strobe = make_mat("M_Strobe", (1.0, 0.95, 0.85), roughness=0.15, emission=(1.0, 0.95, 0.85))

    # ============================================================
    # 1. SCULPTED FUSELAGE LOFT WITH TRUE OPEN STARBOARD DOORWAY & COCKPIT CUTOUTS
    # ============================================================
    # Stations: (y, half_width, top_z, bot_z, top_exp, side_exp)
    # Shortened & rounded MH-60R nose (Y=+5.35) + smooth tapering tail boom (no cigar swelling!)
    fuse_spec = [
        (-6.65, 0.32, 2.26, 1.56, 0.72, 0.76),   # 0: tail-fold break
        (-5.75, 0.37, 2.30, 1.48, 0.72, 0.76),   # 1
        (-4.85, 0.44, 2.34, 1.38, 0.73, 0.76),   # 2: tailwheel area
        (-3.95, 0.52, 2.38, 1.26, 0.74, 0.75),   # 3: aft ESM blister area
        (-3.05, 0.65, 2.44, 1.12, 0.73, 0.74),   # 4
        (-2.25, 0.84, 2.50, 0.96, 0.70, 0.72),   # 5: aft cabin taper
        (-1.60, 1.06, 2.58, 0.84, 0.66, 0.68),   # 6: rear cabin bulkhead
        (-0.95, 1.16, 2.62, 0.80, 0.64, 0.66),   # 7: parked sliding door mid
        (-0.35, 1.18, 2.63, 0.78, 0.62, 0.64),   # 8: OPEN DOORWAY AFT EDGE
        ( 0.30, 1.18, 2.64, 0.78, 0.62, 0.64),   # 9: OPEN DOORWAY MID
        ( 0.95, 1.18, 2.64, 0.78, 0.62, 0.64),   # 10: OPEN DOORWAY FWD EDGE
        ( 1.95, 1.16, 2.62, 0.78, 0.64, 0.66),   # 11: cockpit rear bulkhead / cockpit door aft
        ( 2.88, 1.12, 2.56, 0.80, 0.66, 0.68),   # 12: tall upright windshield top brow / door top-fwd
        ( 3.25, 1.06, 2.24, 0.83, 0.70, 0.70),   # 13: tall 44-deg windshield mid slope
        ( 3.62, 1.00, 1.88, 0.87, 0.76, 0.74),   # 14: windshield base / nose deck
        ( 4.08, 0.88, 1.75, 0.94, 0.80, 0.78),   # 15: short stubby broad nose bay
        ( 4.44, 0.64, 1.58, 1.04, 0.86, 0.84),   # 16: blunt rounded nose shoulder
        ( 4.64, 0.34, 1.42, 1.14, 0.92, 0.92),   # 17: blunt rounded nose cap
        ( 4.72, 0.12, 1.32, 1.22, 0.96, 0.96),   # 18: blunt stubby Seahawk nose tip
    ]

    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.verify()
    seg = 40
    rings = []
    for y, hw, z_top, z_bot, t_exp, s_exp in fuse_spec:
        zm = 0.5 * (z_top + z_bot)
        hz = 0.5 * (z_top - z_bot)
        ring = []
        for i in range(seg):
            # v = 0 belly, 0.25 stbd, 0.50 top, 0.75 port
            ang = 2.0 * math.pi * i / seg - math.pi * 0.5
            ca, sa = math.cos(ang), math.sin(ang)
            x = math.copysign(abs(ca) ** s_exp, ca) * hw
            z = zm + math.copysign(abs(sa) ** t_exp, sa) * hz
            ring.append(bm_f.verts.new((x, y, z)))
        rings.append((y, ring))

    # Identify doorway cutout cells (stations 8..10, starboard side i in 5..14 -> Z ~ 0.92..2.08)
    # Identify windshield cutout cells (stations 12..14, upper front i in 15..25 -> across top-front)
    # Identify cockpit side door window cells (stations 11..13, stbd i in 10..14, port i in 26..30)
    # Identify lower chin window cells (stations 13..15, stbd i in 4..8, port i in 32..36)
    y_min, y_max = fuse_spec[0][0], fuse_spec[-1][0]
    door_v_indices = list(range(5, 15))  # 10 segments on starboard side: Z ~ 0.93 to 2.10
    ws_faces_coords = []
    chin_faces_coords = []
    doorwin_faces_coords = []

    for r in range(len(rings) - 1):
        y0, r0 = rings[r]
        y1, r1 = rings[r + 1]
        u0 = (y0 - y_min) / (y_max - y_min)
        u1 = (y1 - y_min) / (y_max - y_min)
        for i in range(seg):
            j = (i + 1) % seg
            v0, v1 = i / seg, (i + 1) / seg

            # 1) Starboard open cabin doorway cutout (stations 8..10, i in 5..13)
            if r in (8, 9) and (5 <= i <= 13):
                continue

            # 2) Tall broad 4-pane wraparound windshield cutout (stations 12..14, i in 14..25)
            if r in (12, 13) and (14 <= i <= 25):
                ws_faces_coords.append((r0[i].co.copy(), r0[j].co.copy(), r1[j].co.copy(), r1[i].co.copy()))
                continue

            # 3) Real 3D pilot/copilot cockpit door upper & lower window cutouts (station 11->12, stbd & port)
            if r == 11 and ((10 <= i <= 13) or (26 <= i <= 29) or (5 <= i <= 7) or (32 <= i <= 34)):
                doorwin_faces_coords.append((r0[i].co.copy(), r0[j].co.copy(), r1[j].co.copy(), r1[i].co.copy()))
                continue

            # 4) Large curved D-shaped/teardrop lower chin bubble window cutouts (stations 13..15, stbd 4..9 & port 30..35)
            if r in (13, 14) and ((4 <= i <= 9) or (30 <= i <= 35)):
                chin_faces_coords.append((r0[i].co.copy(), r0[j].co.copy(), r1[j].co.copy(), r1[i].co.copy()))
                continue

            f = bm_f.faces.new((r0[i], r0[j], r1[j], r1[i]))
            f.loops[0][uv_f].uv = (u0, v0)
            f.loops[1][uv_f].uv = (u0, v1)
            f.loops[2][uv_f].uv = (u1, v1)
            f.loops[3][uv_f].uv = (u1, v0)

    # Cap nose tip cleanly; leave tail-fold break (r=0) closed by recessed bulkhead separately
    bm_f.faces.new(rings[-1][1])

    # Build thick doorframe jamb around the open starboard doorway (extrude 0.08 m inward to seal to cabin!)
    jamb_depth = 0.085
    # Aft jamb (station 8, i = 5..14), Fwd jamb (station 10, i = 5..14), Sill (i = 5, r = 8..10), Header (i = 14, r = 8..10)
    def add_jamb_strip(v_list):
        in_verts = [bm_f.verts.new(v.co + Vector((-jamb_depth, 0.0, 0.0))) for v in v_list]
        for k in range(len(v_list) - 1):
            f = bm_f.faces.new((v_list[k], v_list[k + 1], in_verts[k + 1], in_verts[k]))
            for lp in f.loops:
                lp[uv_f].uv = (0.55, 0.25)

    add_jamb_strip([rings[8][1][i] for i in range(5, 15)])
    add_jamb_strip([rings[10][1][i] for i in range(14, 4, -1)])
    add_jamb_strip([rings[r][1][5] for r in (10, 9, 8)])
    add_jamb_strip([rings[r][1][14] for r in (8, 9, 10)])

    # Snapshot ring coordinates before bm_f is freed by add_obj()
    ring_coords = [[v.co.copy() for v in ring] for _, ring in rings]

    add_obj("Fuselage", bm_f, m_air, root, smooth=True, auto_sharp_deg=42.0)

    # ---- Fixed Forward Tail-Fold Bulkhead Face at Y = -6.65 (exposed when TailFold swings -175 deg!)
    bm_bh_fwd = bmesh.new()
    bh_ring = [bm_bh_fwd.verts.new(p) for p in ring_coords[0]]
    bm_bh_fwd.faces.new(list(reversed(bh_ring)))
    # Recessed structural ribs + tail rotor drive shaft coupling flange
    for rz in (1.72, 1.92, 2.10):
        make_box(bm_bh_fwd, (0.0, -6.665, rz), (0.46, 0.03, 0.032))
    for rx in (-0.14, 0.14):
        make_box(bm_bh_fwd, (rx, -6.665, 1.91), (0.03, 0.03, 0.48))
    make_cyl_y(bm_bh_fwd, -6.70, -6.64, 0.065, 0.065, seg=14, cx=0.0, cz=2.16)
    # External port-side hinge knuckles on fixed boom
    for hz in (1.74, 2.08):
        make_box(bm_bh_fwd, (-0.31, -6.64, hz), (0.09, 0.10, 0.065), bevel=0.008)
        make_tube(bm_bh_fwd, (-0.34, -6.65, hz - 0.045), (-0.34, -6.65, hz + 0.045), 0.022, 0.022, seg=10)
    add_obj("TailFold_Bulkhead_Fwd", bm_bh_fwd, m_bulkhead, root)

    # ============================================================
    # 2. TRUE HOLLOW LIT CABIN INTERIOR & COCKPIT INTERIOR
    # ============================================================
    bm_cw = bmesh.new()  # Light tactical grey cabin walls, ceiling, bulkheads
    bm_cf = bmesh.new()  # Dark ribbed cabin floor
    bm_st = bmesh.new()  # Seats, consoles, interior equipment
    bm_mf = bmesh.new()  # Glowing MFD instrument displays

    # Cabin floor (strictly inset inside fuselage chine; cockpit floor widened to seal lower cockpit door sill!)
    make_box(bm_cf, (0.0, 0.32, 0.90), (1.92, 3.24, 0.045))
    make_box(bm_cf, (0.0, 2.66, 0.91), (2.06, 1.56, 0.055))
    for sx in (-1, 1):
        # Lower interior cockpit sill kick-panel sealing lower door-sill corner against cabin floor (ZERO ground peek!)
        make_box(bm_cf, (sx * 1.02, 2.52, 1.00), (0.06, 1.24, 0.22))
    for tx in (-0.75, -0.38, 0.0, 0.38, 0.75):
        make_box(bm_cf, (tx, 0.32, 0.928), (0.025, 3.10, 0.012))

    # Light grey cabin interior shell strictly inset inside fuselage skin (Y = -1.25..+1.94, X = ±1.01, Z = 0.94..2.12)
    make_box(bm_cw, (-1.01, 0.34, 1.54), (0.05, 3.18, 1.16))       # Port cabin wall
    make_box(bm_cw, (0.0, 0.34, 2.13), (2.02, 3.18, 0.05))         # Cabin ceiling
    make_box(bm_cw, (0.0, -1.24, 1.54), (2.00, 0.07, 1.16))        # Aft cabin bulkhead
    # Starboard interior wall segments aft and forward of the open doorway (Y=-0.35..+0.95)
    make_box(bm_cw, (1.01, -0.80, 1.54), (0.05, 0.92, 1.16))       # Stbd aft cabin wall
    make_box(bm_cw, (1.01, 1.44, 1.54), (0.05, 0.98, 1.16))        # Stbd fwd cabin wall
    # Forward cockpit bulkhead with wide central walk-through opening (X = -0.36..+0.36)
    for sx in (-1, 1):
        make_box(bm_cw, (sx * 0.69, 1.92, 1.54), (0.62, 0.06, 1.16))
    make_box(bm_cw, (0.0, 1.92, 1.98), (0.76, 0.06, 0.28))
    # Ceiling transverse structural ribs
    for ry in (-1.05, -0.50, 0.05, 0.60, 1.15, 1.70):
        make_box(bm_cw, (0.0, ry, 2.09), (1.94, 0.05, 0.045))
    # Aft bulkhead stiffener ribs
    for rx in (-0.65, -0.22, 0.22, 0.65):
        make_box(bm_cw, (rx, -1.20, 1.54), (0.042, 0.035, 1.08))

    # Port-side SENSO (Sensor Operator) console, equipment rack & seats inside cabin (visible through open doorway!)
    make_box(bm_st, (-0.74, 0.45, 1.38), (0.46, 1.10, 0.86), bevel=0.015)   # SENSO console desk
    make_box(bm_st, (-0.76, -0.78, 1.48), (0.42, 0.78, 1.02), bevel=0.015)  # Aft avionics & sonobuoy rack
    make_box(bm_mf, (-0.505, 0.22, 1.52), (0.02, 0.28, 0.20))               # SENSO MFD 1
    make_box(bm_mf, (-0.505, 0.68, 1.52), (0.02, 0.28, 0.20))               # SENSO MFD 2
    # Two cabin operator/troop seats facing starboard/forward
    for sy in (-0.15, 0.55):
        make_box(bm_st, (-0.34, sy, 1.18), (0.36, 0.40, 0.07), bevel=0.01)
        make_box(bm_st, (-0.48, sy, 1.48), (0.08, 0.40, 0.56), bevel=0.01)
        make_tube(bm_st, (-0.20, sy - 0.15, 0.93), (-0.20, sy - 0.15, 1.18), 0.016, 0.016, seg=6)
        make_tube(bm_st, (-0.20, sy + 0.15, 0.93), (-0.20, sy + 0.15, 1.18), 0.016, 0.016, seg=6)

    # Cockpit interior: dual armored pilot/copilot seats, glare shield, instrument panel, center pedestal, cyclics
    for sx in (-1, 1):
        cx = sx * 0.44
        make_box(bm_st, (cx, 2.52, 1.18), (0.44, 0.44, 0.09), bevel=0.015)         # seat pan
        make_box(bm_st, (cx, 2.30, 1.56), (0.42, 0.10, 0.68), (math.radians(-10), 0, 0), bevel=0.015)  # armored seat back
        make_box(bm_st, (cx, 2.25, 1.94), (0.26, 0.09, 0.18), bevel=0.012)         # headrest
        make_box(bm_st, (cx + sx * 0.22, 2.48, 1.40), (0.05, 0.34, 0.34))          # side armor bolster
        # Cyclic control stick
        make_tube(bm_st, (cx, 2.94, 0.94), (cx, 2.84, 1.44), 0.016, 0.018, seg=8)
    # Center avionics pedestal
    make_box(bm_st, (0.0, 2.84, 1.24), (0.34, 0.84, 0.54), bevel=0.015)
    # Solid dark cockpit forward footwell & rudder-pedal tub tucked strictly INSIDE lower nose curve (ZERO protruding ledge!)
    make_box(bm_cf, (0.0, 3.42, 1.36), (1.36, 0.78, 0.56))
    make_box(bm_cf, (0.0, 3.84, 1.40), (0.98, 0.34, 0.42))
    for sx in (-1, 1):
        make_box(bm_st, (sx * 0.44, 3.38, 1.12), (0.14, 0.04, 0.18), (math.radians(-18), 0, 0))
        make_box(bm_st, (sx * 0.24, 3.38, 1.12), (0.14, 0.04, 0.18), (math.radians(-18), 0, 0))

    # Full-width instrument panel + glare shield hood (strictly inset inside cockpit glazing!)
    make_box(bm_st, (0.0, 3.20, 1.58), (1.46, 0.34, 0.42), (math.radians(16), 0, 0), bevel=0.015)
    make_box(bm_st, (0.0, 3.28, 1.82), (1.52, 0.42, 0.055), bevel=0.01)
    # 4 glowing cockpit MFDs
    for mx in (-0.54, -0.20, 0.20, 0.54):
        make_box(bm_mf, (mx, 3.04, 1.62), (0.22, 0.02, 0.18), (math.radians(16), 0, 0))

    add_obj("Cabin_Interior_Walls", bm_cw, m_cabin_wall, root)
    add_obj("Cabin_Interior_Floor", bm_cf, m_cabin_floor, root)
    add_obj("Cockpit_Cabin_Furnishings", bm_st, m_seat, root)
    add_obj("Cockpit_Cabin_MFDs", bm_mf, m_mfd, root)

    # ============================================================
    # 3. FLUSH WRAPAROUND COCKPIT GLAZING, CHIN WINDOWS, EYEBROW WINDOWS & WIPERS
    # ============================================================
    bm_gl = bmesh.new()
    bm_mul = bmesh.new()

    # Fill the exact fuselage cutout quads with flush semi-transparent glazing!
    for quad_list in (ws_faces_coords, doorwin_faces_coords):
        for q in quad_list:
            verts = [bm_gl.verts.new(p) for p in q]
            bm_gl.faces.new(verts)

    # Large curved outward-bulged D-shaped/teardrop chin bubble windows (matching MH-60R - 1.jpg & MH-60R folded.jpg!)
    for q in chin_faces_coords:
        # Subtle outward bubble puff on inner chin-window vertices for authentic curved acrylic dome look
        q_buf = []
        for p in q:
            if abs(p.y - 3.62) < 0.05 and 1.05 < p.z < 1.58:
                q_buf.append(p + Vector((math.copysign(0.035, p.x), 0.015, 0.0)))
            else:
                q_buf.append(p)
        bm_gl.faces.new([bm_gl.verts.new(p) for p in q_buf])

    # Smooth curved overhead eyebrow windows above windshield corners
    for s in (-1, 1):
        eb = [
            Vector((s * 0.16, 2.88, 2.56)),
            Vector((s * 0.72, 2.86, 2.46)),
            Vector((s * 0.68, 2.46, 2.53)),
            Vector((s * 0.16, 2.46, 2.61)),
        ]
        v = [bm_gl.verts.new(p) for p in eb]
        bm_gl.faces.new(v if s > 0 else list(reversed(v)))
        for k in range(4):
            make_tube(bm_mul, eb[k], eb[(k + 1) % 4], 0.014, 0.014, seg=6)

    # Crisp thin dark rubber mullions for tall broad 4-pane windshield (outer A-pillars, corner posts, center post, sill/brow)
    for i_post in (14, 17, 20, 23, 26):
        p0, p1, p2 = ring_coords[12][i_post], ring_coords[13][i_post], ring_coords[14][i_post]
        make_tube(bm_mul, p0, p1, 0.020, 0.020, seg=8)
        make_tube(bm_mul, p1, p2, 0.020, 0.020, seg=8)
    for r_edge in (12, 14):
        for i_c in range(14, 26):
            make_tube(bm_mul, ring_coords[r_edge][i_c], ring_coords[r_edge][i_c + 1], 0.018, 0.018, seg=8)

    # Real 3D Pilot & Copilot Cockpit Side Doors (Port & Starboard): 3D perimeter frame, hinge knuckles, handle & shaped glazing!
    bm_cdoors = bmesh.new()
    for s in (-1, 1):
        # Upper door window gasket trim (station 11->12, i in 10..14 stbd / 26..30 port)
        i0, i1 = (10, 14) if s > 0 else (26, 30)
        for ii in range(i0, i1):
            make_tube(bm_mul, ring_coords[11][ii], ring_coords[11][ii + 1], 0.016, 0.016, seg=6)
            make_tube(bm_mul, ring_coords[12][ii], ring_coords[12][ii + 1], 0.016, 0.016, seg=6)
        make_tube(bm_mul, ring_coords[11][i0], ring_coords[12][i0], 0.016, 0.016, seg=6)
        make_tube(bm_mul, ring_coords[11][i1], ring_coords[12][i1], 0.016, 0.016, seg=6)

        # Lower door window gasket trim (station 11->12, i in 5..8 stbd / 32..35 port)
        l0, l1 = (5, 8) if s > 0 else (32, 35)
        for ii in range(l0, l1):
            make_tube(bm_mul, ring_coords[11][ii], ring_coords[11][ii + 1], 0.015, 0.015, seg=6)
            make_tube(bm_mul, ring_coords[12][ii], ring_coords[12][ii + 1], 0.015, 0.015, seg=6)
        make_tube(bm_mul, ring_coords[11][l0], ring_coords[12][l0], 0.015, 0.015, seg=6)
        make_tube(bm_mul, ring_coords[11][l1], ring_coords[12][l1], 0.015, 0.015, seg=6)

        # 3D raised/recessed cockpit door outer perimeter frame & seam line (tracing real pilot door contour!)
        d_bot, d_top = (4, 14) if s > 0 else (26, 36)
        for ii in range(d_bot, d_top):
            p_a = ring_coords[11][ii] + Vector((s * 0.008, 0.02, 0.0))
            p_b = ring_coords[11][ii + 1] + Vector((s * 0.008, 0.02, 0.0))
            make_tube(bm_cdoors, p_a, p_b, 0.014, 0.014, seg=6)  # aft vertical door edge
            p_c = ring_coords[12][ii] + Vector((s * 0.008, -0.02, 0.0))
            p_d = ring_coords[12][ii + 1] + Vector((s * 0.008, -0.02, 0.0))
            make_tube(bm_cdoors, p_c, p_d, 0.014, 0.014, seg=6)  # forward hinged door edge
        make_tube(bm_cdoors, ring_coords[11][d_bot] + Vector((s * 0.008, 0.02, 0)),
                  ring_coords[12][d_bot] + Vector((s * 0.008, -0.02, 0)), 0.014, 0.014, seg=6)  # bottom door sill
        make_tube(bm_cdoors, ring_coords[11][d_top] + Vector((s * 0.008, 0.02, 0)),
                  ring_coords[12][d_top] + Vector((s * 0.008, -0.02, 0)), 0.014, 0.014, seg=6)  # top door header
        # Twin forward cockpit door hinge knuckles & 3D exterior recessed door handle
        for h_idx in ((7, 12) if s > 0 else (28, 33)):
            hp = ring_coords[12][h_idx] + Vector((s * 0.012, -0.02, 0.0))
            make_box(bm_mul, hp, (0.028, 0.055, 0.042), bevel=0.005)
        make_box(bm_mul, (s * 1.155, 2.12, 1.52), (0.032, 0.14, 0.032), bevel=0.005)

        # Large curved chin bubble window dark rubber gasket seal (stations 13..15, stbd 4..10 / port 30..36)
        c0, c1 = (4, 10) if s > 0 else (30, 36)
        for ii in range(c0, c1):
            make_tube(bm_mul, ring_coords[13][ii], ring_coords[13][ii + 1], 0.016, 0.016, seg=6)
            make_tube(bm_mul, ring_coords[15][ii], ring_coords[15][ii + 1], 0.016, 0.016, seg=6)
        for rr in (13, 14):
            make_tube(bm_mul, ring_coords[rr][c0], ring_coords[rr + 1][c0], 0.016, 0.016, seg=6)
            make_tube(bm_mul, ring_coords[rr][c1], ring_coords[rr + 1][c1], 0.016, 0.016, seg=6)

    box_uv_project(bm_cdoors)
    add_obj("Cockpit_Door_Frames", bm_cdoors, m_air, root)

    # Enlarged refined port sensor-operator cabin window with rounded corners & sliding frame
    po_c = Vector((-1.185, 0.56, 1.74))
    po_pts = []
    for ang_deg, dx, dz in [
        (-135, -0.34, -0.22), (-45, 0.34, -0.22), (45, 0.34, 0.22), (135, -0.34, 0.22)
    ]:
        for k in range(3):
            a = math.radians(ang_deg - 30 + k * 30)
            wy = po_c.y + dx + math.cos(a) * 0.06
            wz = po_c.z + dz + math.sin(a) * 0.06
            wx = -1.195 + (wz - 1.50) * 0.05
            po_pts.append(Vector((wx, wy, wz)))
    bm_gl.faces.new(list(reversed([bm_gl.verts.new(p) for p in po_pts])))
    for k in range(len(po_pts)):
        make_tube(bm_mul, po_pts[k], po_pts[(k + 1) % len(po_pts)], 0.014, 0.014, seg=6)
    make_tube(bm_mul, Vector((-1.192, 0.62, 1.48)), Vector((-1.168, 0.62, 2.00)), 0.010, 0.010, seg=6)

    # Recessed window on the parked starboard sliding cabin door (door sits at Y = -1.66..-0.36)
    sd = [
        Vector((1.275, -0.74, 1.50)), Vector((1.275, -1.28, 1.50)),
        Vector((1.275, -1.28, 1.94)), Vector((1.275, -0.74, 1.94)),
    ]
    bm_gl.faces.new([bm_gl.verts.new(p) for p in sd])
    for k in range(4):
        make_tube(bm_mul, sd[k], sd[(k + 1) % 4], 0.014, 0.014, seg=6)

    add_obj("Canopy_Glass", bm_gl, m_glass, root, smooth=True, auto_sharp_deg=55.0)
    add_obj("Canopy_Mullions", bm_mul, m_mullion, root)

    # Twin flush windshield wipers + PHYSICALLY ANCHORED cockpit wing mirrors (anchored directly to windshield A-pillar vertices — ZERO floating!)
    bm_wp = bmesh.new()
    for s in (-1, 1):
        # Thin flush wiper arm + blade resting on the upright center windshield panes
        make_tube(bm_wp, (s * 0.24, 3.60, 1.92), (s * 0.34, 3.30, 2.22), 0.007, 0.006, seg=6)
        make_tube(bm_wp, (s * 0.34, 3.30, 2.22), (s * 0.22, 3.16, 2.34), 0.006, 0.005, seg=6)
        # Solid L-bracket anchored directly into the exact windshield A-pillar vertex (i=14 stbd, i=26 port at station 12/13!)
        p_top = ring_coords[12][14 if s > 0 else 26]
        p_mid = ring_coords[13][14 if s > 0 else 26]
        p_anchor_u = p_top.lerp(p_mid, 0.30) + Vector((-s * 0.03, 0.0, 0.0))  # embedded 3 cm inside A-pillar!
        p_anchor_l = p_top.lerp(p_mid, 0.62) + Vector((-s * 0.03, 0.0, 0.0))
        p_mirror = p_top.lerp(p_mid, 0.38) + Vector((s * 0.13, 0.05, 0.02))
        make_tube(bm_wp, p_anchor_u, p_mirror, 0.009, 0.008, seg=8)
        make_tube(bm_wp, p_anchor_l, p_mirror, 0.008, 0.008, seg=8)
        make_box(bm_wp, p_mirror + Vector((s * 0.015, 0.0, 0.0)), (0.036, 0.068, 0.112), (0, 0, s * math.radians(-18)), bevel=0.014)
    add_obj("Wipers_Mirrors", bm_wp, m_dark, root)

    # ============================================================
    # 4. PARKED STARBOARD SLIDING DOOR, EXTERNAL TRACK RAILS & RESCUE HOIST
    # ============================================================
    bm_door = bmesh.new()
    # Curved sliding door panel parked aft of open doorway (Y = -1.66..-0.36)
    make_box(bm_door, (1.235, -1.01, 1.50), (0.065, 1.30, 1.16), bevel=0.016)
    # Upper and lower external door guide tracks/rails spanning open doorway + parked area
    make_box(bm_door, (1.215, -0.35, 2.11), (0.055, 2.66, 0.042), bevel=0.006)
    make_box(bm_door, (1.215, -0.35, 0.90), (0.055, 2.66, 0.042), bevel=0.006)
    # Roller carriage arms connecting door to tracks
    for ry in (-1.52, -0.48):
        make_box(bm_door, (1.22, ry, 2.09), (0.06, 0.08, 0.05))
        make_box(bm_door, (1.22, ry, 0.92), (0.06, 0.08, 0.05))
    box_uv_project(bm_door)
    add_obj("Sliding_Door", bm_door, m_air, root)

    # Detailed Starboard Rescue Hoist with mounting brackets, hydraulic ribs & cable-guide boom arm
    bm_h = bmesh.new()
    make_cyl_y(bm_h, 0.24, 0.82, 0.135, 0.135, seg=24, cx=1.30, cz=2.26)
    make_cyl_y(bm_h, 0.82, 0.90, 0.135, 0.085, seg=24, cx=1.30, cz=2.26)
    make_cyl_y(bm_h, 0.16, 0.24, 0.085, 0.135, seg=24, cx=1.30, cz=2.26)
    # Upper & lower fuselage structural mounting brackets + flange pads
    for by in (0.32, 0.74):
        make_box(bm_h, (1.14, by, 2.36), (0.14, 0.08, 0.12), bevel=0.01)
        make_tube(bm_h, (1.10, by, 2.38), (1.30, by, 2.28), 0.032, 0.030, seg=10)
        make_tube(bm_h, (1.12, by, 2.18), (1.30, by, 2.22), 0.024, 0.022, seg=8)
    # Curved outboard cable-guide boom arm + fairlead pulley + diagonal brace + cable
    make_tube(bm_h, (1.30, 0.53, 2.32), (1.50, 0.53, 2.40), 0.028, 0.024, seg=10)
    make_tube(bm_h, (1.50, 0.53, 2.40), (1.60, 0.53, 2.28), 0.024, 0.020, seg=10)
    make_tube(bm_h, (1.30, 0.53, 2.18), (1.50, 0.53, 2.36), 0.016, 0.016, seg=8)
    make_tube(bm_h, (1.60, 0.53, 2.28), (1.60, 0.53, 2.02), 0.007, 0.007, seg=6)
    add_obj("Rescue_Hoist", bm_h, m_dark, root)
    bm_hk = bmesh.new()
    bmesh.ops.create_cone(bm_hk, cap_ends=True, segments=12, radius1=0.042, radius2=0.022, depth=0.09,
                          matrix=Matrix.Translation((1.60, 0.53, 1.98)))
    add_obj("Rescue_Hoist_Hook", bm_hk, m_hoist_yel, root)

    # ============================================================
    # 5. DORSAL DOGHOUSE, HOLLOW T700 INTAKES & DARK CURVED MH-60R EXHAUST SHROUDS
    # ============================================================
    bm_nac = bmesh.new()
    # Sculpted dorsal transmission doghouse fairing blending smoothly into tail boom
    dog_spec = [
        (-2.55, 0.30, 2.74, 2.36),
        (-1.65, 0.54, 3.00, 2.44),
        (-0.50, 0.68, 3.14, 2.50),
        ( 0.55, 0.72, 3.16, 2.52),
        ( 1.55, 0.68, 3.10, 2.50),
        ( 2.25, 0.48, 2.86, 2.42),
        ( 2.68, 0.22, 2.62, 2.38),
    ]
    d_rings = []
    for y, hw, zt, zb in dog_spec:
        zm, hz = 0.5 * (zt + zb), 0.5 * (zt - zb)
        ring = []
        for i in range(20):
            a = 2.0 * math.pi * i / 20
            ring.append(bm_nac.verts.new((
                math.copysign(abs(math.cos(a)) ** 0.72, math.cos(a)) * hw,
                y,
                zm + math.copysign(abs(math.sin(a)) ** 0.72, math.sin(a)) * hz,
            )))
        d_rings.append(ring)
    for r in range(len(d_rings) - 1):
        for i in range(20):
            j = (i + 1) % 20
            bm_nac.faces.new((d_rings[r][i], d_rings[r][j], d_rings[r + 1][j], d_rings[r + 1][i]))
    bm_nac.faces.new(list(reversed(d_rings[0])))
    bm_nac.faces.new(d_rings[-1])

    # Low-profile sloped aerodynamic dorsal transmission oil-cooler intake fairing (NO boxy crate!)
    oc_spec = [
        (-1.42, 0.22, 3.04, 2.94),
        (-1.05, 0.24, 3.24, 3.02),
        (-0.56, 0.22, 3.28, 3.08),
    ]
    oc_rings = []
    for y, hw, zt, zb in oc_spec:
        zm, hz = 0.5 * (zt + zb), 0.5 * (zt - zb)
        oc_rings.append([bm_nac.verts.new((math.copysign(abs(math.cos(2 * math.pi * i / 12)) ** 0.65, math.cos(2 * math.pi * i / 12)) * hw,
                                           y, zm + math.copysign(abs(math.sin(2 * math.pi * i / 12)) ** 0.65, math.sin(2 * math.pi * i / 12)) * hz)) for i in range(12)])
    for r in range(len(oc_rings) - 1):
        for i in range(12):
            j = (i + 1) % 12
            bm_nac.faces.new((oc_rings[r][i], oc_rings[r][j], oc_rings[r + 1][j], oc_rings[r + 1][i]))
    bm_nac.faces.new(list(reversed(oc_rings[0])))
    bm_nac.faces.new(oc_rings[-1])

    # Twin sculpted T700-GE-401C engine nacelle shells (hollow open front, 36 smooth segments!)
    for s in (-1, 1):
        cx, cz = s * 0.74, 2.76
        nac_st = [
            (-1.45, 0.30, 0.30),
            (-0.40, 0.35, 0.34),
            ( 0.85, 0.37, 0.36),
            ( 1.65, 0.35, 0.34),
            ( 2.06, 0.27, 0.26),
        ]
        n_rings = []
        for ny, rx, rz in nac_st:
            ring = []
            for i in range(36):
                a = 2.0 * math.pi * i / 36
                ring.append(bm_nac.verts.new((cx + math.cos(a) * rx, ny, cz + math.sin(a) * rz)))
            n_rings.append(ring)
        for r in range(len(n_rings) - 1):
            for i in range(36):
                j = (i + 1) % 36
                bm_nac.faces.new((n_rings[r][i], n_rings[r][j], n_rings[r + 1][j], n_rings[r + 1][i]))
        bm_nac.faces.new(list(reversed(n_rings[0])))  # aft closed into exhaust shroud; front stays HOLLOW!
    box_uv_project(bm_nac)
    add_obj("Engine_Nacelles", bm_nac, m_air, root)

    # Hollow T700 Metallic Intake Lip Rings (36 smooth segments) + Deep Dark Inlet Ducts + Particle-Separator Cones/Vanes
    bm_lip = bmesh.new()
    bm_duct = bmesh.new()
    for s in (-1, 1):
        cx, cz = s * 0.74, 2.76
        lip_prof = [
            (2.04, 0.275, 0.265),
            (2.14, 0.272, 0.262),
            (2.18, 0.248, 0.238),
            (2.15, 0.222, 0.212),
            (2.02, 0.215, 0.205),
        ]
        l_rings = []
        for ly, rx, rz in lip_prof:
            l_rings.append([bm_lip.verts.new((cx + math.cos(2 * math.pi * i / 36) * rx, ly, cz + math.sin(2 * math.pi * i / 36) * rz)) for i in range(36)])
        for r in range(len(l_rings) - 1):
            for i in range(36):
                j = (i + 1) % 36
                bm_lip.faces.new((l_rings[r][i], l_rings[r][j], l_rings[r + 1][j], l_rings[r + 1][i]))

        # Deep hollow dark inlet duct extending 0.62 m inside nacelle (crisp deep shadow contrast!)
        make_cyl_y(bm_duct, 1.42, 2.04, 0.205, 0.212, seg=32, cx=cx, cz=cz, cap0=True, cap1=False)
        # Dark recessed particle-separator bullet cone + 6 thin radial inlet guide vanes
        make_cyl_y(bm_duct, 1.50, 1.94, 0.082, 0.016, seg=18, cx=cx, cz=cz, cap0=True, cap1=True)
        for v_idx in range(6):
            va = v_idx * math.pi / 3.0
            make_box(bm_duct, (cx + math.cos(va) * 0.135, 1.78, cz + math.sin(va) * 0.135),
                     (0.11, 0.06, 0.011), (0, -va, 0))

    # Recessed intake grille on sloped oil-cooler fairing
    make_box(bm_duct, (0.0, -0.555, 3.18), (0.34, 0.03, 0.13))
    for gz in (-0.04, 0.0, 0.04):
        make_box(bm_lip, (0.0, -0.542, 3.18 + gz), (0.32, 0.02, 0.010))

    add_obj("Engine_Intakes", bm_lip, m_metal, root)
    add_obj("Engine_Intake_Ducts", bm_duct, m_intake_in, root)

    # Dark/Blackened Curved Upturned & Tightly-Tucked MH-60R Exhaust Shrouds
    bm_ex = bmesh.new()
    for s in (-1, 1):
        ex_stations = [
            (Vector((s * 0.72, -1.12, 2.76)), 0.29, 0.29, 0.0),
            (Vector((s * 0.76, -1.42, 2.79)), 0.27, 0.27, s * 0.14),
            (Vector((s * 0.84, -1.68, 2.84)), 0.24, 0.25, s * 0.34),
            (Vector((s * 0.94, -1.88, 2.90)), 0.20, 0.21, s * 0.52),
        ]
        ex_rings = []
        for c, rx, rz, yaw in ex_stations:
            R = Matrix.Rotation(-yaw, 3, 'Z')
            ring = []
            for i in range(24):
                a = 2.0 * math.pi * i / 24
                pt = R @ Vector((math.cos(a) * rx, 0.0, math.sin(a) * rz))
                ring.append(bm_ex.verts.new(c + pt))
            ex_rings.append(ring)
        for r in range(len(ex_rings) - 1):
            for i in range(24):
                j = (i + 1) % 24
                bm_ex.faces.new((ex_rings[r][i], ex_rings[r][j], ex_rings[r + 1][j], ex_rings[r + 1][i]))
        c_end, rx_e, rz_e, yaw_e = ex_stations[-1]
        R_e = Matrix.Rotation(-yaw_e, 3, 'Z')
        in_ring = [bm_ex.verts.new(c_end + R_e @ Vector((math.cos(2 * math.pi * i / 24) * rx_e * 0.78, 0.0, math.sin(2 * math.pi * i / 24) * rz_e * 0.78))) for i in range(24)]
        deep_ring = [bm_ex.verts.new(c_end + R_e @ Vector((math.cos(2 * math.pi * i / 24) * rx_e * 0.72, 0.28, math.sin(2 * math.pi * i / 24) * rz_e * 0.72))) for i in range(24)]
        for i in range(24):
            j = (i + 1) % 24
            bm_ex.faces.new((ex_rings[-1][i], ex_rings[-1][j], in_ring[j], in_ring[i]))
            bm_ex.faces.new((in_ring[i], in_ring[j], deep_ring[j], deep_ring[i]))
        bm_ex.faces.new(deep_ring)
    add_obj("Engine_Exhausts", bm_ex, m_exhaust, root)

    # ============================================================
    # 6. NOSE CHIN SHELF, FLIR ON TOP, TWIN CHIN ESM BOXES, RADOME & 25-TUBE SONOBUOY
    # ============================================================
    # Seamless Forward Chin Shelf blended cleanly into the shorter blunt nose (ZERO air gap above twin ESM boxes!)
    bm_sh = bmesh.new()
    make_box(bm_sh, (0.0, 4.68, 1.15), (0.62, 0.96, 0.085), bevel=0.015)     # chin shelf snug at blunt nose tip
    for s in (-1, 1):
        make_tube(bm_sh, (s * 0.22, 4.30, 0.96), (s * 0.22, 5.04, 1.12), 0.022, 0.020, seg=8)
        # Twin rectangular box-shaped nose ESM / avionics housings tucked FLUSH into underside of nose/shelf!
        make_box(bm_sh, (s * 0.42, 4.34, 1.12), (0.30, 0.46, 0.25), (0, 0, s * math.radians(-8)), bevel=0.020)
    box_uv_project(bm_sh)
    add_obj("Nose_Chin_Shelf_ESM", bm_sh, m_air, root)

    # Small recessed circular apertures on front of twin chin ESM boxes
    bm_esma = bmesh.new()
    for s in (-1, 1):
        make_cyl_y(bm_esma, 4.55, 4.585, 0.048, 0.048, seg=14, cx=s * 0.42, cz=1.12)
    add_obj("Nose_ESM_Apertures", bm_esma, m_dark, root)

    # FlirTurret (AN/AAS-44C) mounted ON TOP of the forward chin shelf!
    flir = add_empty("FlirTurret", root, loc=(0.0, 4.96, 1.42))
    bm_fl = bmesh.new()
    # Azimuth base ring sitting flush on shelf top (local Z = -0.24 -> world Z = 1.16)
    bmesh.ops.create_cone(bm_fl, cap_ends=True, segments=20, radius1=0.16, radius2=0.14, depth=0.08,
                          matrix=Matrix.Translation((0, 0, -0.20)))
    # Twin-arm elevation gimbal yoke
    make_box(bm_fl, (0, 0, -0.14), (0.36, 0.16, 0.06), bevel=0.01)
    for s in (-1, 1):
        make_box(bm_fl, (s * 0.175, 0, -0.02), (0.055, 0.15, 0.24), bevel=0.01)
    # Spherical multi-spectral sensor turret ball
    bmesh.ops.create_uvsphere(bm_fl, u_segments=24, v_segments=14, radius=0.175, matrix=Matrix.Translation((0, 0.01, 0.02)))
    box_uv_project(bm_fl)
    add_obj("AAS44_Turret", bm_fl, m_air, flir)

    # Recessed dark optical bezel & dual lenses on FLIR ball
    bm_op = bmesh.new()
    make_box(bm_op, (0.0, 0.155, 0.02), (0.20, 0.04, 0.13), bevel=0.01)
    add_obj("AAS44_Bezel", bm_op, m_dark, flir)
    bm_ln = bmesh.new()
    make_cyl_y(bm_ln, 0.165, 0.185, 0.046, 0.046, seg=16, cx=0.048, cz=0.02)
    make_cyl_y(bm_ln, 0.165, 0.182, 0.028, 0.028, seg=14, cx=-0.052, cz=0.032)
    add_obj("AAS44_Optics", bm_ln, m_glass, flir)

    # Belly AN/APS-153(V) Wide Circular Saucer-Disc Maritime Radar Radome + Mounting Collar
    bm_rad = bmesh.new()
    # Mounting collar ring
    bmesh.ops.create_cone(bm_rad, cap_ends=True, segments=32, radius1=0.78, radius2=0.80, depth=0.08,
                          matrix=Matrix.Translation((0.0, 2.85, 0.80)))
    # Wide smooth saucer disc
    rad_st = [
        (0.78, 0.82),
        (0.70, 0.83),
        (0.62, 0.72),
        (0.56, 0.44),
        (0.54, 0.08),
    ]
    r_rings = []
    for rz, rr in rad_st:
        r_rings.append([bm_rad.verts.new((math.cos(2 * math.pi * i / 32) * rr, 2.85 + math.sin(2 * math.pi * i / 32) * rr * 1.04, rz)) for i in range(32)])
    for r in range(len(r_rings) - 1):
        for i in range(32):
            j = (i + 1) % 32
            bm_rad.faces.new((r_rings[r][i], r_rings[r][j], r_rings[r + 1][j], r_rings[r + 1][i]))
    bm_rad.faces.new(r_rings[-1])
    add_obj("APS153_Radome", bm_rad, m_radome, root)

    # Aft Belly Dome (hemispherical sensor dome under tail boom transition)
    bm_abd = bmesh.new()
    bmesh.ops.create_uvsphere(bm_abd, u_segments=20, v_segments=12, radius=0.22,
                              matrix=Matrix.Translation((0.0, -5.05, 1.34)) @ Matrix.Diagonal((1.0, 1.12, 0.82, 1.0)))
    add_obj("Aft_Belly_Dome", bm_abd, m_radome, root)

    # Port 25-Tube Sonobuoy Launcher (TRULY FLUSH slanted bezel plate + 25 flat-recessed dark circular bores, ZERO protruding bumps!)
    bm_sbp = bmesh.new()
    bm_sbb = bmesh.new()
    make_box(bm_sbp, (-1.164, -0.85, 1.73), (0.018, 0.88, 0.52), (0, math.radians(-6), 0), bevel=0.006)
    box_uv_project(bm_sbp)
    add_obj("Sonobuoy_Launcher_Plate", bm_sbp, m_air, root)
    # 5x5 flush flat circular dark launch bores sitting 0.002 m on the bezel face (zero shadow-casting bumps!)
    for row in range(5):
        for col in range(5):
            ty = -1.17 + col * 0.16
            tz = 1.54 + row * 0.095
            tx = -1.175 + (row - 2) * 0.010
            mat_bore = Matrix.Translation((tx, ty, tz)) @ Matrix.Rotation(math.pi * 0.5, 4, 'Y')
            bmesh.ops.create_cone(bm_sbb, cap_ends=True, segments=16, radius1=0.032, radius2=0.032, depth=0.0025, matrix=mat_bore)
    add_obj("Sonobuoy_Bores", bm_sbb, m_intake_in, root)

    # Wider, Smoothly Beveled Trapezoidal Aft ESM Fairings (AN/ALQ-210 — matching MH-60R - 2.png / - 3.jpg!)
    bm_esm = bmesh.new()
    for s in (-1, 1):
        esm_st = [
            (-4.04, 0.01, 0.10),
            (-3.86, 0.11, 0.18),
            (-3.42, 0.12, 0.19),
            (-3.20, 0.01, 0.10),
        ]
        e_rings = []
        for ey, dx, hz in esm_st:
            cx_e = s * (0.52 + (ey + 3.62) * 0.05)
            ring = [
                bm_esm.verts.new((cx_e, ey, 1.82 - hz)),
                bm_esm.verts.new((cx_e + s * dx, ey, 1.82 - hz * 0.65)),
                bm_esm.verts.new((cx_e + s * dx, ey, 1.82 + hz * 0.65)),
                bm_esm.verts.new((cx_e, ey, 1.82 + hz)),
            ]
            e_rings.append(ring if s > 0 else list(reversed(ring)))
        for r in range(len(e_rings) - 1):
            for i in range(4):
                j = (i + 1) % 4
                bm_esm.faces.new((e_rings[r][i], e_rings[r][j], e_rings[r + 1][j], e_rings[r + 1][i]))
        bm_esm.faces.new(list(reversed(e_rings[0])))
        bm_esm.faces.new(e_rings[-1])
    box_uv_project(bm_esm)
    add_obj("ESM_Blisters", bm_esm, m_air, root)

    # Clean dark aerodynamic teardrop cheek ESM domes (snug on shorter blunt nose!)
    bm_chd = bmesh.new()
    for s in (-1, 1):
        bmesh.ops.create_uvsphere(bm_chd, u_segments=20, v_segments=12, radius=0.095,
                                  matrix=Matrix.Translation((s * 0.88, 3.88, 1.56)) @ Matrix.Diagonal((0.50, 2.0, 0.60, 1.0)))
    add_obj("Cheek_ESM_Domes", bm_chd, m_dark, root)

    # External Sensors: Notched triangular WSPS cutters, pitot probes, SATCOM dome, HF towel-bar, razor-sleek airfoil antennas
    bm_det = bmesh.new()
    for s in (-1, 1):
        make_tube(bm_det, (s * 0.40, 4.38, 1.54), (s * 0.46, 4.78, 1.54), 0.011, 0.006, seg=8)  # pitot probes
    # Dorsal SATCOM dome
    bmesh.ops.create_uvsphere(bm_det, u_segments=20, v_segments=12, radius=0.24,
                              matrix=Matrix.Translation((0.0, -2.18, 2.58)) @ Matrix.Diagonal((1.0, 1.18, 0.50, 1.0)))

    # Crisp notched triangular WSPS wire-strike cutter blades (thin 12 mm blade with real forward wire-catcher V-notch!)
    def add_wsps_blade(pts_yz, half_t=0.007):
        left = [bm_det.verts.new((-half_t, y, z)) for y, z in pts_yz]
        right = [bm_det.verts.new((half_t, y, z)) for y, z in pts_yz]
        bm_det.faces.new(left)
        bm_det.faces.new(list(reversed(right)))
        n_p = len(pts_yz)
        for i in range(n_p):
            j = (i + 1) % n_p
            bm_det.faces.new((left[i], right[i], right[j], left[j]))

    add_wsps_blade([(2.98, 2.52), (2.88, 2.60), (2.92, 2.64), (2.78, 2.72), (2.66, 2.55)])   # upper brow WSPS
    add_wsps_blade([(4.04, 0.94), (3.94, 0.86), (3.98, 0.82), (3.84, 0.75), (3.72, 0.92)])   # lower chin WSPS

    # Razor-sleek tapered airfoil dorsal UHF & ventral VHF blade antennas
    make_airfoil_loft(bm_det, [
        (Vector((0.0, -3.55, 2.38)), Vector((0.0, 0.20, 0.0)), Vector((0.20, 0.0, 0.0))),
        (Vector((0.0, -3.65, 2.64)), Vector((0.0, 0.07, 0.0)), Vector((0.07, 0.0, 0.0))),
    ], thickness=0.05, n_pts=8)
    make_airfoil_loft(bm_det, [
        (Vector((0.0, -3.05, 1.14)), Vector((0.0, 0.18, 0.0)), Vector((0.18, 0.0, 0.0))),
        (Vector((0.0, -3.14, 0.94)), Vector((0.0, 0.06, 0.0)), Vector((0.06, 0.0, 0.0))),
    ], thickness=0.05, n_pts=8)
    # Grounded pedestal base for dorsal anti-collision strobe
    bmesh.ops.create_cone(bm_det, cap_ends=True, segments=14, radius1=0.065, radius2=0.042, depth=0.12,
                          matrix=Matrix.Translation((0.0, -1.85, 2.94)))
    # HF towel-bar antenna along upper starboard tail boom (clear ABOVE "NAVY" markings!)
    make_tube(bm_det, (0.50, -2.95, 2.08), (0.39, -5.95, 2.12), 0.012, 0.012, seg=8)
    make_tube(bm_det, (0.36, -2.95, 2.08), (0.50, -2.95, 2.08), 0.012, 0.012, seg=6)
    make_tube(bm_det, (0.26, -5.95, 2.12), (0.39, -5.95, 2.12), 0.012, 0.012, seg=6)
    # Belly AN/AQS-22 dipping sonar well collar + RAST haul-down probe
    make_cyl_y(bm_det, -0.32, 0.32, 0.25, 0.25, seg=18, cx=0.0, cz=0.76)
    make_tube(bm_det, (0.0, -3.92, 1.24), (0.0, -3.92, 0.66), 0.030, 0.022, seg=10)
    add_obj("External_Sensors", bm_det, m_dark, root)

    # ============================================================
    # 7. THICK AIRFOIL-FAIRED STUB WEAPON PYLONS & CLEAN ASYMMETRIC LOADOUT
    #    Port: 2x2 M299 Quad-Rail Hellfire (Pylon_L1..L4) | Starboard: Single BRU-14 Mk 54 Torpedo (Pylon_R1)
    # ============================================================
    bm_sw = bmesh.new()
    # Port faired airfoil stub wing (raised +8 cm so lower Hellfire has clean visual clearance above main tire!)
    make_airfoil_loft(bm_sw, [
        (Vector((-1.04, 1.56, 1.46)), Vector((0.0, 0.88, 0.0)), Vector((0.0, 0.0, 0.88))),
        (Vector((-1.54, 1.56, 1.42)), Vector((0.0, 0.78, 0.0)), Vector((0.0, 0.0, 0.78))),
        (Vector((-2.16, 1.52, 1.36)), Vector((0.0, 0.56, 0.0)), Vector((0.0, 0.0, 0.56))),
    ], thickness=0.22, n_pts=12)
    # Starboard compact faired airfoil stub wing (spanning X = +1.04 to +1.98 for single BRU-14 torpedo rack)
    make_airfoil_loft(bm_sw, [
        (Vector((1.04, 1.56, 1.46)), Vector((0.0, 0.88, 0.0)), Vector((0.0, 0.0, 0.88))),
        (Vector((1.54, 1.56, 1.42)), Vector((0.0, 0.76, 0.0)), Vector((0.0, 0.0, 0.76))),
        (Vector((1.98, 1.54, 1.38)), Vector((0.0, 0.54, 0.0)), Vector((0.0, 0.0, 0.54))),
    ], thickness=0.22, n_pts=12)
    # Prominent cylindrical lower-fuselage MH-60R main gear sponson pods (unmistakably visible forward of weapons!)
    for s in (-1, 1):
        make_cyl_y(bm_sw, 1.35, 2.48, 0.145, 0.155, seg=20, cx=s * 1.18, cz=0.96)
        make_cyl_y(bm_sw, 2.48, 2.66, 0.155, 0.055, seg=20, cx=s * 1.18, cz=0.96)
        make_cyl_y(bm_sw, 1.18, 1.35, 0.065, 0.145, seg=20, cx=s * 1.18, cz=0.96)
    box_uv_project(bm_sw)
    add_obj("Stub_Wings_Sponsons", bm_sw, m_air, root)

    bm_py = bmesh.new()
    # Port M299 2x2 Quad-Rail Hellfire Launcher (raised +9 cm for crisp tire clearance!)
    make_box(bm_py, (-1.84, 1.56, 1.21), (0.14, 0.82, 0.44), bevel=0.015)   # M299 central strongback
    make_box(bm_py, (-1.84, 1.56, 1.25), (0.50, 0.70, 0.065), bevel=0.01)   # upper spreader yoke
    make_box(bm_py, (-1.84, 1.56, 1.02), (0.50, 0.70, 0.065), bevel=0.01)   # lower spreader yoke
    for name, px, pz in [
        ("Pylon_L1", -1.66, 1.14),   # Port inboard upper
        ("Pylon_L2", -2.02, 1.14),   # Port outboard upper
        ("Pylon_L3", -1.66, 0.91),   # Port inboard lower (clean 14 cm above tire!)
        ("Pylon_L4", -2.02, 0.91),   # Port outboard lower
    ]:
        make_box(bm_py, (px, 1.56, pz + 0.095), (0.072, 1.24, 0.048), bevel=0.008)
        for cy in (1.12, 2.00):
            for sx in (-1, 1):
                make_box(bm_py, (px + sx * 0.032, cy, pz + 0.070), (0.018, 0.09, 0.036))
        add_empty(name, root, loc=(px, 0.69, pz))

    # Starboard single BRU-14 torpedo pylon + sway braces (Pylon_R1 ONLY)
    make_box(bm_py, (1.72, 1.52, 1.26), (0.14, 0.88, 0.30), bevel=0.016)
    for sy in (1.20, 1.84):
        for sx in (-1, 1):
            make_box(bm_py, (1.72 + sx * 0.092, sy, 1.10), (0.042, 0.068, 0.098), (0, sx * math.radians(32), 0))
    add_empty("Pylon_R1", root, loc=(1.72, 1.52, 0.96))

    # Recessed aerodynamic wingtip nav-light housings
    make_box(bm_py, (-2.17, 1.54, 1.36), (0.06, 0.16, 0.075), bevel=0.018)
    make_box(bm_py, ( 1.99, 1.56, 1.38), (0.06, 0.16, 0.075), bevel=0.018)
    add_obj("Pylon_Brackets", bm_py, m_dark, root)

    # DoorGun_Mount empty right on the CABIN FLOOR sill edge of the open starboard doorway (clean empty in glTF!)
    add_empty("DoorGun_Mount", root, loc=(1.12, 0.30, 0.92))

    # Recessed navigation light lenses & grounded dorsal strobe dome
    for nm, pos, rad, mat_l in [
        ("Nav_Port", (-2.195, 1.59, 1.36), 0.024, m_nav_r),
        ("Nav_Stbd", ( 2.015, 1.61, 1.38), 0.024, m_nav_g),
        ("Strobe_Top", (0.0, -1.85, 3.01), 0.038, m_strobe),
    ]:
        bm_l = bmesh.new()
        bmesh.ops.create_uvsphere(bm_l, u_segments=10, v_segments=6, radius=rad, matrix=Matrix.Translation(pos))
        add_obj(nm, bm_l, mat_l, root)

    # ============================================================
    # 8. PROMINENT FORWARD-SWEPT MAIN LANDING GEAR & DUAL-WHEEL TAIL GEAR (FLUSH AT Z = 0.0!)
    # ============================================================
    bm_lg = bmesh.new()
    bm_ch = bmesh.new()
    bm_tr = bmesh.new()

    for s in (-1, 1):
        # Heavy forward-swept trailing-arm strut + inclined shock strut + bright chrome oleo (UNMISTAKABLY visible!)
        make_tube(bm_lg, (s * 1.18, 2.38, 0.96), (s * 1.38, 2.04, 0.36), 0.072, 0.064, seg=16)  # heavy forward-swept main trailing arm
        make_tube(bm_lg, (s * 1.18, 1.88, 1.02), (s * 1.32, 1.96, 0.66), 0.082, 0.070, seg=16)  # upper shock cylinder housing
        make_tube(bm_ch, (s * 1.32, 1.96, 0.66), (s * 1.40, 2.02, 0.34), 0.052, 0.050, seg=16)  # bright inclined chrome oleo
        make_tube(bm_lg, (s * 1.14, 1.42, 0.94), (s * 1.38, 1.94, 0.44), 0.048, 0.042, seg=12)  # aft diagonal drag brace
        # Articulated torque scissor links
        make_tube(bm_lg, (s * 1.30, 2.04, 0.68), (s * 1.38, 2.16, 0.52), 0.020, 0.020, seg=8)
        make_tube(bm_lg, (s * 1.38, 2.16, 0.52), (s * 1.40, 2.06, 0.38), 0.020, 0.020, seg=8)
        # Axle stub + detailed wheel hub & beveled rubber tire (Y = +2.02, Z = 0.34 -> flush at Z = 0.0!)
        make_tube(bm_lg, (s * 1.34, 2.02, 0.34), (s * 1.48, 2.02, 0.34), 0.055, 0.055, seg=12)
        mat_hub = Matrix.Translation((s * 1.44, 2.02, 0.34)) @ Matrix.Rotation(math.pi * 0.5, 4, 'Y')
        bmesh.ops.create_cone(bm_lg, cap_ends=True, segments=20, radius1=0.175, radius2=0.175, depth=0.25, matrix=mat_hub)
        res_t = bmesh.ops.create_cone(bm_tr, cap_ends=True, segments=28, radius1=0.34, radius2=0.34, depth=0.22, matrix=mat_hub)
        edges_t = list({e for v in res_t["verts"] for e in v.link_edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > 0.6})
        bmesh.ops.bevel(bm_tr, geom=edges_t, offset=0.048, segments=3, affect="EDGES")

    # MH-60R DUAL-WHEEL (TWIN-TIRE) Forward-Mounted Tail Gear at Y = -4.45, Z = 0.0 flush!
    make_tube(bm_lg, (0.0, -4.22, 1.34), (0.0, -4.40, 0.62), 0.068, 0.056, seg=14)       # heavy shock strut housing
    make_tube(bm_ch, (0.0, -4.40, 0.62), (0.0, -4.45, 0.30), 0.042, 0.040, seg=12)       # chrome oleo piston
    make_tube(bm_lg, (0.0, -3.72, 1.28), (0.0, -4.38, 0.68), 0.036, 0.032, seg=10)       # angled forward drag brace
    make_tube(bm_lg, (-0.16, -4.45, 0.22), (0.16, -4.45, 0.22), 0.030, 0.030, seg=10)    # dual-wheel axle
    make_box(bm_lg, (0.0, -4.45, 0.30), (0.14, 0.10, 0.14), bevel=0.012)                 # yoke block
    for s in (-1, 1):
        mat_tw = Matrix.Translation((s * 0.125, -4.45, 0.22)) @ Matrix.Rotation(math.pi * 0.5, 4, 'Y')
        bmesh.ops.create_cone(bm_lg, cap_ends=True, segments=16, radius1=0.105, radius2=0.105, depth=0.115, matrix=mat_tw)
        res_tw = bmesh.ops.create_cone(bm_tr, cap_ends=True, segments=24, radius1=0.22, radius2=0.22, depth=0.105, matrix=mat_tw)
        edges_tw = list({e for v in res_tw["verts"] for e in v.link_edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > 0.6})
        bmesh.ops.bevel(bm_tr, geom=edges_tw, offset=0.028, segments=2, affect="EDGES")

    add_obj("Gear_Struts", bm_lg, m_metal, root)
    add_obj("Gear_Pistons", bm_ch, m_chrome, root)
    add_obj("Gear_Tires", bm_tr, m_rubber, root)

    # ============================================================
    # 9. PORT-HINGED TAILFOLD, SPLIT BULKHEAD, STARBOARD-ONLY STABILATORFOLD & 20° TAILROTOR
    # ============================================================
    # TailFold pivot on the PORT SIDE of the tail-boom break: X = -0.34, Y = -6.65, Z = 1.92
    # Rotating TailFold by -175 deg around Blender Z (= -175 deg around Godot Y) swings the entire tail pylon
    # forward flush along the PORT side of the tail boom!
    tf_x, tf_y, tf_z = -0.34, -6.65, 1.92
    tail_fold = add_empty("TailFold", root, loc=(tf_x, tf_y, tf_z))
    ox = -tf_x  # +0.34 m offset from port hinge pivot back to fuselage centerline

    bm_tf = bmesh.new()
    # Smooth tapering aft tail boom stub + tapered aerodynamic tail-cone fairing (NO blunt cylinder endcap!)
    tf_boom = [
        ( 0.00, 0.32, 0.34, -0.36),
        (-0.80, 0.29, 0.32, -0.30),
        (-1.60, 0.25, 0.30, -0.24),
        (-2.15, 0.21, 0.26, -0.18),
        (-2.48, 0.14, 0.18, -0.10),
        (-2.70, 0.04, 0.08,  0.00),
    ]
    tb_rings = []
    for by, hw, zt, zb in tf_boom:
        zm, hz = 0.5 * (zt + zb), 0.5 * (zt - zb)
        ring = []
        for i in range(24):
            a = 2.0 * math.pi * i / 24 - math.pi * 0.5
            ring.append(bm_tf.verts.new((
                ox + math.copysign(abs(math.cos(a)) ** 0.76, math.cos(a)) * hw,
                by,
                zm + math.copysign(abs(math.sin(a)) ** 0.72, math.sin(a)) * hz,
            )))
        tb_rings.append(ring)
    for r in range(len(tb_rings) - 1):
        for i in range(24):
            j = (i + 1) % 24
            bm_tf.faces.new((tb_rings[r][i], tb_rings[r][j], tb_rings[r + 1][j], tb_rings[r + 1][i]))
    bm_tf.faces.new(tb_rings[-1])

    # Swept NACA airfoil vertical fin (compact height Z_local=2.05 -> world Z=3.97, cleanly BELOW folded main blades!)
    make_airfoil_loft(bm_tf, [
        (Vector((ox, -1.65, 0.04)), Vector((0.0, 1.42, 0.0)), Vector((1.42, 0.0, 0.0))),
        (Vector((ox, -2.14, 1.05)), Vector((0.0, 1.10, 0.0)), Vector((1.10, 0.0, 0.0))),
        (Vector((ox, -2.58, 2.05)), Vector((0.0, 0.78, 0.0)), Vector((0.78, 0.0, 0.0))),
    ], thickness=0.18, n_pts=14)
    # Rounded aerodynamic tail-rotor gearbox bullet fairing at top of vertical fin
    bmesh.ops.create_uvsphere(bm_tf, u_segments=22, v_segments=14, radius=0.21,
                              matrix=Matrix.Translation((ox + 0.14, -2.50, 1.84)) @ Matrix.Diagonal((1.35, 1.65, 1.0, 1.0)))
    # Starboard stabilator root hinge fairing (NO port stabilator!)
    make_box(bm_tf, (ox + 0.22, -1.92, -0.02), (0.18, 0.62, 0.18), bevel=0.03)
    tb_ring0_coords = [v.co.copy() for v in tb_rings[0]]
    box_uv_project(bm_tf)
    add_obj("Tail_Pylon", bm_tf, m_air, tail_fold)

    # Aft Split Structural Bulkhead Face on TailFold (matching fixed boom face at local Y = 0.0!)
    bm_bh_aft = bmesh.new()
    aft_ring = [bm_bh_aft.verts.new(p) for p in tb_ring0_coords]
    bm_bh_aft.faces.new(aft_ring)
    for rz in (-0.20, 0.0, 0.18):
        make_box(bm_bh_aft, (ox, 0.015, rz), (0.46, 0.03, 0.032))
    for rx in (-0.14, 0.14):
        make_box(bm_bh_aft, (ox + rx, 0.015, -0.01), (0.03, 0.03, 0.48))
    make_cyl_y(bm_bh_aft, -0.02, 0.04, 0.065, 0.065, seg=14, cx=ox, cz=0.24)
    add_obj("TailFold_Bulkhead_Aft", bm_bh_aft, m_bulkhead, tail_fold)

    # StabilatorFold — STARBOARD-ONLY horizontal stabilator (child of TailFold!)
    # Hinged at starboard fin root; rotates -84 deg around local Y (Godot +84 deg around Z) to fold vertically flush against pylon!
    stab_fold = add_empty("StabilatorFold", tail_fold, loc=(ox + 0.26, -2.02, -0.02))
    bm_stf = bmesh.new()
    make_airfoil_loft(bm_stf, [
        (Vector((0.0, 0.0, 0.0)), Vector((0.0, 0.88, 0.0)), Vector((0.0, 0.0, 0.88))),
        (Vector((1.20, -0.06, 0.0)), Vector((0.0, 0.78, 0.0)), Vector((0.0, 0.0, 0.78))),
        (Vector((2.18, -0.12, -0.02)), Vector((0.0, 0.64, 0.0)), Vector((0.0, 0.0, 0.64))),
    ], thickness=0.14, n_pts=14)
    box_uv_project(bm_stf)
    add_obj("Stabilator_Mesh", bm_stf, m_air, stab_fold)

    # Canted 20° 4-Blade Tail Rotor (child of TailFold!)
    tail_rotor = add_empty("TailRotor", tail_fold, loc=(ox + 0.40, -2.50, 1.84), rot=(0.0, math.radians(-20), 0.0))
    bm_trh = bmesh.new()
    bmesh.ops.create_cone(bm_trh, cap_ends=True, segments=18, radius1=0.15, radius2=0.12, depth=0.30,
                          matrix=Matrix.Rotation(math.pi * 0.5, 4, 'Y'))
    bmesh.ops.create_cone(bm_trh, cap_ends=True, segments=14, radius1=0.07, radius2=0.05, depth=0.18,
                          matrix=Matrix.Translation((0.18, 0, 0)) @ Matrix.Rotation(math.pi * 0.5, 4, 'Y'))
    add_obj("TailRotor_Hub", bm_trh, m_dark, tail_rotor)

    bm_trb = bmesh.new()
    bm_trt = bmesh.new()
    for k in range(4):
        ang = k * math.pi * 0.5
        R = Matrix.Rotation(ang, 3, 'X')
        make_airfoil_loft(bm_trb, [
            (R @ Vector((0.08, 0.0, 0.16)), R @ Vector((0.0, 0.19, 0.0)), R @ Vector((0.19, 0.0, 0.0))),
            (R @ Vector((0.08, 0.0, 1.50)), R @ Vector((0.0, 0.18, 0.0)), R @ Vector((0.18, 0.0, 0.0))),
        ], thickness=0.12, n_pts=10)
        make_airfoil_loft(bm_trt, [
            (R @ Vector((0.08, 0.0, 1.50)), R @ Vector((0.0, 0.18, 0.0)), R @ Vector((0.18, 0.0, 0.0))),
            (R @ Vector((0.08, 0.0, 1.67)), R @ Vector((0.0, 0.17, 0.0)), R @ Vector((0.17, 0.0, 0.0))),
        ], thickness=0.12, n_pts=10)
    add_obj("TailRotor_Blades", bm_trb, m_dark, tail_rotor)
    add_obj("TailRotor_Tips", bm_trt, m_tail_tip, tail_rotor)

    # ============================================================
    # 10. DETAILED MH-60R MAIN ROTOR HEAD & THIN SWEPT-TIP COMPOSITE BLADES
    # ============================================================
    main_rotor = add_empty("MainRotor", root, loc=(0.0, 0.35, 4.22))
    bm_hub = bmesh.new()
    bm_hub_m = bmesh.new()

    # Exposed main rotor mast
    bmesh.ops.create_cone(bm_hub, cap_ends=True, segments=24, radius1=0.155, radius2=0.135, depth=1.18,
                          matrix=Matrix.Translation((0, 0, -0.54)))
    # Lower stationary & upper rotating swashplates
    bmesh.ops.create_cone(bm_hub_m, cap_ends=True, segments=24, radius1=0.35, radius2=0.35, depth=0.055,
                          matrix=Matrix.Translation((0, 0, -0.26)))
    bmesh.ops.create_cone(bm_hub, cap_ends=True, segments=24, radius1=0.37, radius2=0.37, depth=0.05,
                          matrix=Matrix.Translation((0, 0, -0.17)))
    # Central titanium hub body & top cap
    bmesh.ops.create_cone(bm_hub_m, cap_ends=True, segments=24, radius1=0.38, radius2=0.35, depth=0.14,
                          matrix=Matrix.Translation((0, 0, 0.02)))
    bmesh.ops.create_cone(bm_hub, cap_ends=True, segments=20, radius1=0.22, radius2=0.18, depth=0.12,
                          matrix=Matrix.Translation((0, 0, 0.14)))

    # Scissor drive levers (2 opposing pairs between swashplate & mast)
    for k in range(2):
        a = k * math.pi + math.pi * 0.12
        ca, sa = math.cos(a), math.sin(a)
        make_tube(bm_hub_m, (ca * 0.34, sa * 0.34, -0.17), (ca * 0.44, sa * 0.44, -0.06), 0.018, 0.018, seg=8)
        make_tube(bm_hub_m, (ca * 0.44, sa * 0.44, -0.06), (ca * 0.24, sa * 0.24, 0.02), 0.018, 0.018, seg=8)

    # 4 pitch-change rods, 4 elastomeric bearings/spindles, 4-arm bifilar vibration absorber + end weights
    for k in range(4):
        a = k * math.pi * 0.5 + math.pi * 0.25
        ca, sa = math.cos(a), math.sin(a)
        # Vertical pitch-change rod from upper swashplate to blade horn
        make_tube(bm_hub_m, (ca * 0.32, sa * 0.32, -0.17), (ca * 0.38, sa * 0.38, 0.04), 0.018, 0.018, seg=8)
        # Elastomeric bearing spindle & blade-fold root hinge knuckle at r = 0.42 m
        make_tube(bm_hub, (ca * 0.20, sa * 0.20, 0.02), (ca * 0.42, sa * 0.42, 0.02), 0.068, 0.062, seg=10)
        make_tube(bm_hub_m, (ca * 0.42, sa * 0.42, -0.05), (ca * 0.42, sa * 0.42, 0.09), 0.028, 0.028, seg=10)
        # 4-arm bifilar vibration absorber on top of hub
        ab = a + math.pi * 0.25
        cb, sb = math.cos(ab), math.sin(ab)
        make_tube(bm_hub_m, (0, 0, 0.16), (cb * 0.46, sb * 0.46, 0.16), 0.032, 0.038, seg=8)
        make_box(bm_hub, (cb * 0.48, sb * 0.48, 0.16), (0.12, 0.18, 0.075), (0, 0, ab), bevel=0.014)

    add_obj("Rotor_Hub", bm_hub, m_dark, main_rotor)
    add_obj("Rotor_Hub_Linkages", bm_hub_m, m_metal, main_rotor)

    # 4 Individual Folding Thin Swept-Tip Composite Main Blades (Blade_1..4, radius 8.18 m total!)
    # Hinged at exact root hinge pins (r = 0.42 m) with neat upper/lower pair stagger cleanly ABOVE folded tail fin!
    blade_z_stagger = [0.055, 0.055, -0.025, -0.025]
    for k in range(4):
        base_ang = k * math.pi * 0.5 + math.pi * 0.25
        hx, hy = math.cos(base_ang) * 0.42, math.sin(base_ang) * 0.42
        blade_pivot = add_empty(f"Blade_{k + 1}", main_rotor, loc=(hx, hy, 0.02 + blade_z_stagger[k]), rot=(0.0, 0.0, base_ang))

        # Blade root fold cuff & hydraulic fold actuator linkage
        bm_cf = bmesh.new()
        make_box(bm_cf, (0.28, 0.0, 0.0), (0.56, 0.22, 0.088), bevel=0.016)
        make_tube(bm_cf, (0.04, 0.11, 0.0), (0.42, 0.11, 0.0), 0.020, 0.020, seg=8)
        add_obj(f"BladeCuff_{k + 1}", bm_cf, m_metal, blade_pivot)

        # Thin NACA 0009 composite airfoil blade (local X = 0.52..7.76 -> total radius 8.18 m!)
        # Level/slight droop (-0.015 m) so folded blades ride a full 25+ cm clearly ABOVE the folded fin & tail rotor!
        bm_b = bmesh.new()
        make_airfoil_loft(bm_b, [
            (Vector((0.52,  0.00,  0.000)), Vector((0.0, -0.52, 0.0)), Vector((0.0, 0.0, 0.52))),
            (Vector((2.60,  0.00, -0.002)), Vector((0.0, -0.52, 0.0)), Vector((0.0, 0.0, 0.52))),
            (Vector((5.20,  0.00, -0.006)), Vector((0.0, -0.52, 0.0)), Vector((0.0, 0.0, 0.52))),
            (Vector((6.95,  0.00, -0.011)), Vector((0.0, -0.52, 0.0)), Vector((0.0, 0.0, 0.52))),
            (Vector((7.76, -0.28, -0.015)), Vector((0.0, -0.44, 0.0)), Vector((0.0, 0.0, 0.44))),
        ], thickness=0.088, n_pts=16, blade_uv=True)
        add_obj(f"BladeMesh_{k + 1}", bm_b, m_blade, blade_pivot, smooth=True, auto_sharp_deg=60.0)

    # Print mesh & triangle stats before exporting
    tot_verts = sum(len(o.data.vertices) for o in bpy.data.objects if o.type == "MESH")
    tot_tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in bpy.data.objects if o.type == "MESH")
    tot_meshes = sum(1 for o in bpy.data.objects if o.type == "MESH")
    print(f"MH-60R Stats: {tot_meshes} meshes, {tot_verts} verts, {tot_tris} tris")

    export_gltf(os.path.join(MH60_DIR, "mh60r.gltf"))
    print("Exported AAA mh60r.gltf")

    render_previews(root, main_rotor, tail_fold, stab_fold)


# ================================================================ 5. 5 HIGH-RES 1440x900 STUDIO RENDERS
def render_previews(root, main_rotor, tail_fold, stab_fold):
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = 1440
    scene.render.resolution_y = 900
    scene.render.image_settings.file_format = "PNG"

    world = bpy.data.worlds.new("PreviewWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.18, 0.24, 0.32, 1.0)
    bg.inputs["Strength"].default_value = 0.95

    # Studio 3-point lighting + subtle interior cabin bounce light so open doorway interior reads clearly!
    sun_data = bpy.data.lights.new("Sun", type="SUN")
    sun_data.energy = 3.8
    sun = bpy.data.objects.new("Sun", sun_data)
    sun.rotation_euler = (math.radians(44), math.radians(16), math.radians(-42))
    bpy.context.collection.objects.link(sun)

    fill_data = bpy.data.lights.new("Fill", type="AREA")
    fill_data.energy = 320
    fill_data.size = 14.0
    fill = bpy.data.objects.new("Fill", fill_data)
    fill.location = (-10, 9, 6)
    fill.rotation_euler = (Vector((0, 0, 1.5)) - fill.location).to_track_quat("-Z", "Y").to_euler()
    bpy.context.collection.objects.link(fill)

    rim_data = bpy.data.lights.new("Rim", type="AREA")
    rim_data.energy = 240
    rim_data.size = 10.0
    rim = bpy.data.objects.new("Rim", rim_data)
    rim.location = (8, -11, 5)
    rim.rotation_euler = (Vector((0, -2, 1.8)) - rim.location).to_track_quat("-Z", "Y").to_euler()
    bpy.context.collection.objects.link(rim)

    # Flight deck pad at Z = 0.0 (to verify all 4 tires sit flush!)
    bm_pad = bmesh.new()
    make_box(bm_pad, (0, -1.5, -0.05), (28, 28, 0.10))
    m_pad = make_mat("M_DeckPad", (0.14, 0.16, 0.18), roughness=0.84, metallic=0.04)
    add_obj("DeckPad", bm_pad, m_pad)

    # Mount real in-game ordnance (4x Port Hellfire on M299 quad rack + 1x Starboard Mk 54 on BRU-14)
    m_seeker = make_mat("M_Hellfire_Seeker", (0.04, 0.045, 0.055), roughness=0.10, metallic=0.25)

    def import_preview_ordnance(gltf_path, parent_name, darken_seeker=False):
        p = bpy.data.objects.get(parent_name)
        if not p or not os.path.exists(gltf_path):
            return
        before = set(bpy.data.objects)
        bpy.ops.import_scene.gltf(filepath=gltf_path)
        for o in set(bpy.data.objects) - before:
            if o.name.startswith("LM_Mid") or o.name.startswith("LM_Far"):
                o.hide_render = True
                o.hide_viewport = True
            if darken_seeker and o.type == "MESH" and o.name.startswith("LM_Body"):
                # Replace bright-white seeker dome faces on preview Hellfire with dark glossy AGM-114R laser seeker glass
                o.data.materials.append(m_seeker)
                mat_idx = len(o.data.materials) - 1
                for poly in o.data.polygons:
                    if poly.center.y > 1.46:
                        poly.material_index = mat_idx
            if o.parent is None:
                o.parent = p
                o.location = (0, 0, 0)
                o.rotation_euler = (0, 0, 0)

    for pn in ("Pylon_L1", "Pylon_L2", "Pylon_L3", "Pylon_L4"):
        import_preview_ordnance(LIGHT_MISSILE_GLTF, pn, darken_seeker=True)
    import_preview_ordnance(os.path.join(MK54_DIR, "mk54.gltf"), "Pylon_R1")

    mg_gltf = os.path.join(ROOT, "assets", "weapons", "mg", "mg.gltf")
    dg = bpy.data.objects.get("DoorGun_Mount")
    if dg and os.path.exists(mg_gltf):
        before = set(bpy.data.objects)
        bpy.ops.import_scene.gltf(filepath=mg_gltf)
        for o in set(bpy.data.objects) - before:
            if o.parent is None:
                o.parent = dg
                o.location = (0, 0, 0)
                o.rotation_euler = (0, 0, -math.pi * 0.5)
                o.scale = (0.68, 0.68, 0.68)

    cam_data = bpy.data.cameras.new("Cam")
    cam_data.lens = 48
    cam = bpy.data.objects.new("Cam", cam_data)
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    def aim_and_render(cam_pos, target, filename, lens=48):
        cam_data.lens = lens
        cam.location = Vector(cam_pos)
        direction = Vector(target) - cam.location
        cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(ARTIFACT_DIR, filename)
        bpy.ops.render.render(write_still=True)

    # 1. Starboard-front 3/4 view (full nose FLIR to tail rotor!)
    aim_and_render((12.4, 11.4, 4.4), (0.0, -1.1, 1.90), "mh60r_quarter.png", lens=44)

    # 2. Port-front 3/4 view (full nose FLIR, 25-tube sonobuoy plate, port pylon, chin windows, dual tailwheel)
    aim_and_render((-12.2, 11.0, 4.0), (0.0, -1.1, 1.90), "mh60r_port_quarter.png", lens=44)

    # 3. Close-up on nose chin shelf/FLIR/ESM + cockpit glazing/interior + hollow intakes + open doorway + hoist + main gear
    aim_and_render((6.8, 7.6, 2.35), (0.2, 2.75, 1.62), "mh60r_nose_weapons.png", lens=48)

    # 5. Tail close-up (dual tailwheel, aft ESM blisters, tail-fold seam, starboard-only stabilator, canted tail rotor, NAVY)
    aim_and_render((5.8, -11.4, 3.2), (0.2, -6.2, 2.0), "mh60r_tail_closeup.png", lens=46)

    # 4. Folded hangar configuration (TailFold = -175 deg around Z, StabilatorFold = -84 deg around Y, blades cleanly ABOVE fin!)
    tail_fold.rotation_euler = (0.0, 0.0, math.radians(-175.0))
    stab_fold.rotation_euler = (0.0, math.radians(-84.0), 0.0)
    folded_angles = [math.radians(-82.0), math.radians(-86.0), math.radians(-89.0), math.radians(-85.0)]
    for k in range(4):
        b = bpy.data.objects.get(f"Blade_{k + 1}")
        if b:
            b.rotation_euler = (0.0, 0.0, folded_angles[k])
    aim_and_render((10.4, -13.6, 5.8), (-0.4, -1.6, 2.2), "mh60r_folded.png", lens=44)
    print("Rendered all 5 AAA 1440x900 MH-60R studio previews.")


if __name__ == "__main__":
    build_mk54()
    build_mh60r()
