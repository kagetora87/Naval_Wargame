r"""
AAA Raytheon Coyote C-UAS Asset Pack Parametric Builder — PASS 2
Targets (under D:\Naval Wargame\assets\weapons\coyote\):
  1. coyote.gltf                 - Coyote Block 2 kinetic interceptor
  2. coyote_b3.gltf              - Coyote Block 3 winged EW/loitering variant
  3. coyote_launcher_ground.gltf - FS-LIDS Fixed-Site 4-cell ground launcher + KuRFS mast
  4. coyote_launcher_jltv.gltf   - M-LIDS RIwP standalone drop-on JLTV turret/pod (R=0.50 m ring at Z=0)

Pass 2 AAA Fixes:
  - Clean CARC Desert Tan (FED-STD 33446) painted metal shader — ZERO polka-dot noise or random grid lines!
  - Real deep open hollow launch tubes (backing bulkhead recessed behind bores, bolted bezel face plate, zero plugged discs!)
  - Coyote B2: clean body gap ahead of broader clipped-rectangular tail fins, 4 metallic booster-latch blocks,
    open hollowed rocket nozzle throat, satin tactical black finish, metallic nose collar, zero strake z-fighting
  - Coyote B3: flush contoured low-profile wing slot (no chunky slab), broad-chord matte-black wings with razor split normals,
    matched dark canted tail fins, bare-metal machined nozzle collar with open rocket exhaust, tan-to-body collar ring
  - Ground Launcher: dual-arm welded A-frame trunnion yoke + diagonal gussets + twin hydraulic actuators,
    corrugated stamped shelter walls + ISO corner castings + raised skid feet + real slatted louver frame,
    framed hinged blast doors with hinge knuckles, full uncropped hero framing showing KuRFS radar head + pallet!
  - JLTV Turret: complete M230LF 30mm RWS (faceted armored receiver, trunnion cradle, side ammo box, recoil frame,
    tapered barrel, perforated heat jacket, slotted muzzle brake), angled desert-tan pod muzzle shroud with 2 open bores,
    elevated stanchion EO/IR gimbal (zero clipping!), low-profile faceted turret housing on bolted slew ring!
"""

import os
import math
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"D:\Naval Wargame\assets\weapons\coyote"
TEX_DIR = os.path.join(OUT_DIR, "textures")
RENDER_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"

os.makedirs(TEX_DIR, exist_ok=True)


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
    gh = max(2, h // cell + 2)
    gw = max(2, w // cell + 2)
    grid = rng.random((gh, gw), dtype=np.float32)
    ys = np.linspace(0, gh - 2, h, endpoint=False)
    xs = np.linspace(0, gw - 2, w, endpoint=False)
    yi = ys.astype(np.int32)
    xi = xs.astype(np.int32)
    yf = (ys - yi)[:, None]
    xf = (xs - xi)[None, :]
    yf = yf * yf * (3.0 - 2.0 * yf)
    xf = xf * xf * (3.0 - 2.0 * xf)
    v00 = grid[yi[:, None], xi[None, :]]
    v10 = grid[yi[:, None], xi[None, :] + 1]
    v01 = grid[yi[:, None] + 1, xi[None, :]]
    v11 = grid[yi[:, None] + 1, xi[None, :] + 1]
    return (v00 * (1 - xf) + v10 * xf) * (1 - yf) + (v01 * (1 - xf) + v11 * xf) * yf


def height_to_normal(height, strength=2.4):
    gx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    gy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    nz = np.ones_like(height)
    nrm = np.stack([-gx, gy, nz], axis=-1)
    nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True) + 1e-8
    return nrm * 0.5 + 0.5


def draw_circle_rivet(height, ao, alb, cy, cx, r_px=2.3):
    H, W = height.shape
    y0, y1 = max(0, int(cy - r_px - 2)), min(H, int(cy + r_px + 3))
    x0, x1 = max(0, int(cx - r_px - 2)), min(W, int(cx + r_px + 3))
    if y1 <= y0 or x1 <= x0:
        return
    yy, xx = np.ogrid[y0:y1, x0:x1]
    d = np.sqrt((yy - cy) ** 2 + (xx - cx) ** 2)
    ring = (d > r_px * 0.6) & (d <= r_px * 1.15)
    inner = d <= r_px * 0.6
    height[y0:y1, x0:x1][ring] -= 0.18
    height[y0:y1, x0:x1][inner] += 0.05
    ao[y0:y1, x0:x1][ring] *= 0.76
    alb[y0:y1, x0:x1][ring] *= 0.88


def generate_coyote_textures():
    paths = {}
    W, H = 2048, 1024
    nc = value_noise_2d(H, W, 80, seed=101)
    nf = value_noise_2d(H, W, 10, seed=102)

    def y2u(y, L=1.45):
        return int(np.clip(y / L, 0.0, 1.0) * (W - 1))

    # 1. Coyote Block 2 Pass 3 AAA: Matte RF radome + yellow HE band + woven carbon-composite body + gunmetal aft
    yy_b, xx_b = np.mgrid[0:H, 0:W]
    weave_b = ((((xx_b // 2) + (yy_b // 2)) % 4) < 2).astype(np.float32) - 0.5
    alb = np.ones((H, W, 3), dtype=np.float32) * np.array([0.068, 0.074, 0.082], dtype=np.float32)
    alb += weave_b[:, :, None] * 0.016 + (nc[:, :, None] - 0.5) * 0.024 + (nf[:, :, None] - 0.5) * 0.010
    height = np.ones((H, W), dtype=np.float32) * 0.5 + weave_b * 0.045 + (nf - 0.5) * 0.018
    ao = np.ones((H, W), dtype=np.float32) * (0.96 + (nc - 0.5) * 0.04)
    rough = np.ones((H, W), dtype=np.float32) * 0.32 + weave_b * 0.09 + (nc - 0.5) * 0.08
    metal = np.ones((H, W), dtype=np.float32) * 0.24

    # Matte dielectric dark-charcoal RF seeker radome (Y = 1.29..1.45 m, no carbon weave)
    u_rad = y2u(1.29)
    alb[:, u_rad:, :] = np.array([0.085, 0.088, 0.094], dtype=np.float32) + (nf[:, u_rad:, None] - 0.5) * 0.014
    height[:, u_rad:] = 0.5 + (nf[:, u_rad:] - 0.5) * 0.015
    rough[:, u_rad:] = 0.52 + (nc[:, u_rad:] - 0.5) * 0.06
    metal[:, u_rad:] = 0.06

    # Machined titanium nose seeker sensor ring (Y = 1.355..1.380 m)
    un0, un1 = y2u(1.355), y2u(1.380)
    alb[:, un0:un1, :] = np.array([0.44, 0.46, 0.49], dtype=np.float32)
    rough[:, un0:un1] = 0.24
    metal[:, un0:un1] = 0.88
    height[:, un0 - 2:un0 + 2] -= 0.20
    height[:, un1 - 2:un1 + 2] -= 0.20

    # High-visibility live yellow HE warhead band (Y = 1.21..1.28 m)
    u0, u1 = y2u(1.21), y2u(1.28)
    alb[:, u0:u1, :] = np.array([0.88, 0.77, 0.09], dtype=np.float32) * (0.94 + 0.10 * nf[:, u0:u1, None])
    rough[:, u0:u1] = 0.30
    metal[:, u0:u1] = 0.05
    for ue in (u0, u1):
        alb[:, max(0, ue - 3):min(W, ue + 3), :] = 0.03
        height[:, max(0, ue - 3):min(W, ue + 3)] -= 0.22
        ao[:, max(0, ue - 3):min(W, ue + 3)] *= 0.60

    # Gunmetal-anodized aft actuator & booster section (Y = 0.08..0.28 m)
    u_aft0, u_aft1 = y2u(0.08), y2u(0.28)
    alb[:, u_aft0:u_aft1, :] = np.array([0.14, 0.148, 0.160], dtype=np.float32) + (nc[:, u_aft0:u_aft1, None] - 0.5) * 0.020
    rough[:, u_aft0:u_aft1] = 0.34
    metal[:, u_aft0:u_aft1] = 0.65

    # Recessed ESAD safe/arming access port & umbilical panel (Y = 1.07..1.18 m)
    up0, up1 = y2u(1.09), y2u(1.17)
    vc_p = int(0.18 * H)
    alb[vc_p - 26:vc_p + 26, up0:up1, :] = np.array([0.18, 0.19, 0.21], dtype=np.float32)
    metal[vc_p - 26:vc_p + 26, up0:up1] = 0.70
    for dv in (vc_p - 26, vc_p + 26):
        height[dv - 2:dv + 2, up0:up1] -= 0.22
    for du in (up0, up1):
        height[vc_p - 26:vc_p + 26, du - 2:du + 2] -= 0.22
    # Small red/amber ESAD arming indicator dot
    alb[vc_p - 6:vc_p + 6, up0 + 18:up0 + 30, :] = np.array([0.82, 0.16, 0.10], dtype=np.float32)

    # Low-vis tactical stencil ticks on mid-body (away from strakes at 45/135/225/315 deg -> place at 0/180 deg!)
    us0, us1 = y2u(0.76), y2u(0.94)
    for vc in (int(0.01 * H) + 18, int(0.50 * H)):
        alb[vc - 5:vc - 1, us0:us1:5, :] = 0.64
        alb[vc + 3:vc + 7, us0:us0 + 90:5, :] = 0.64

    # Major structural bulkhead seams & bright countersunk circular fasteners
    for y_s in (0.28, 0.68, 1.06, 1.20):
        us = y2u(y_s)
        height[:, max(0, us - 2):min(W, us + 2)] -= 0.22
        ao[:, max(0, us - 2):min(W, us + 2)] *= 0.66
        for k in range(24):
            draw_circle_rivet(height, ao, alb, int((k + 0.5) / 24.0 * H), min(W - 4, us + 14), r_px=2.4)

    orm = np.stack([np.clip(ao, 0, 1), np.clip(rough, 0.05, 0.98), np.clip(metal, 0, 1)], axis=-1)
    nrm = height_to_normal(height, 2.8)
    paths["b2_alb"] = os.path.join(TEX_DIR, "coyote_b2_albedo.png")
    paths["b2_nrm"] = os.path.join(TEX_DIR, "coyote_b2_normal.png")
    paths["b2_orm"] = os.path.join(TEX_DIR, "coyote_b2_orm.png")
    save_np_png(alb, paths["b2_alb"], True)
    save_np_png(nrm, paths["b2_nrm"], False)
    save_np_png(orm, paths["b2_orm"], False)

    # 2. Coyote Block 3: Multi-section mechanical fuselage (tan radome + gold RF collar + satin avionics bay + dark carbon aft)
    alb3 = np.ones((H, W, 3), dtype=np.float32) * np.array([0.095, 0.102, 0.112], dtype=np.float32)
    alb3 += (nc[:, :, None] - 0.5) * 0.024 + (nf[:, :, None] - 0.5) * 0.012
    h3 = np.ones((H, W), dtype=np.float32) * 0.5 + (nf - 0.5) * 0.020
    ao3 = np.ones((H, W), dtype=np.float32) * 0.96
    r3 = np.ones((H, W), dtype=np.float32) * 0.38 + (nc - 0.5) * 0.08
    m3 = np.ones((H, W), dtype=np.float32) * 0.28

    # Forward satin anodized-grey avionics bay (Y = 0.62..1.10 m, matching ref5_coyote_b3_closeup.jpg!)
    u_av0, u_av1 = y2u(0.62, 1.48), y2u(1.10, 1.48)
    alb3[:, u_av0:u_av1, :] = np.array([0.32, 0.34, 0.36], dtype=np.float32) + (nc[:, u_av0:u_av1, None] - 0.5) * 0.032 + (nf[:, u_av0:u_av1, None] - 0.5) * 0.016
    r3[:, u_av0:u_av1] = 0.34 + (nc[:, u_av0:u_av1] - 0.5) * 0.08
    m3[:, u_av0:u_av1] = 0.58

    # Subtle woven carbon-fiber micro-pattern on aft propulsion section (Y = 0.14..0.62 m)
    u_aft0, u_aft1 = y2u(0.14, 1.48), u_av0
    yy_a, xx_a = np.mgrid[0:H, 0:(u_aft1 - u_aft0)]
    weave_a = (((xx_a // 3 + yy_a // 3) % 2).astype(np.float32) - 0.5) * 0.025
    alb3[:, u_aft0:u_aft1, :] = np.array([0.11, 0.115, 0.122], dtype=np.float32) + weave_a[:, :, None] + (nc[:, u_aft0:u_aft1, None] - 0.5) * 0.025
    h3[:, u_aft0:u_aft1] += weave_a * 1.4
    r3[:, u_aft0:u_aft1] = 0.36 + weave_a * 2.2
    m3[:, u_aft0:u_aft1] = 0.22

    # Gold/amber Kapton/brass RF interface collar behind nose radome (Y = 1.10..1.128 m, visible in ref5!)
    u_gold0, u_gold1 = y2u(1.10, 1.48), y2u(1.128, 1.48)
    alb3[:, u_gold0:u_gold1, :] = np.array([0.74, 0.54, 0.14], dtype=np.float32)
    r3[:, u_gold0:u_gold1] = 0.28
    m3[:, u_gold0:u_gold1] = 0.82
    h3[:, u_gold0 - 3:u_gold0 + 3] -= 0.24
    h3[:, u_gold1 - 3:u_gold1 + 3] -= 0.24

    # Matte tan-beige dielectric fiberglass RF nose radome (Y = 1.128..1.48 m)
    u_nose = u_gold1
    alb3[:, u_nose:, :] = np.array([0.60, 0.53, 0.41], dtype=np.float32) + (nc[:, u_nose:, None] - 0.5) * 0.030 + (nf[:, u_nose:, None] - 0.5) * 0.018
    r3[:, u_nose:] = 0.56 + (nc[:, u_nose:] - 0.5) * 0.08
    m3[:, u_nose:] = 0.04

    # Recessed rectangular avionics access hatches + fasteners on forward bay (Y = 0.68..0.98 m)
    for vc_frac in (0.22, 0.78):
        vc = int(vc_frac * H)
        uh0, uh1 = y2u(0.68, 1.48), y2u(0.96, 1.48)
        v0, v1 = vc - 56, vc + 56
        alb3[v0:v1, uh0:uh1, :] *= 0.92
        # Crisp recessed hatch perimeter groove
        for dv in (v0, v1):
            h3[dv - 2:dv + 2, uh0:uh1] -= 0.26
            ao3[dv - 2:dv + 2, uh0:uh1] *= 0.58
        for du in (uh0, uh1):
            h3[v0:v1, du - 2:du + 2] -= 0.26
            ao3[v0:v1, du - 2:du + 2] *= 0.58
        for ku in range(6):
            ux = int(uh0 + (ku + 0.5) / 6.0 * (uh1 - uh0))
            draw_circle_rivet(h3, ao3, alb3, v0 + 10, ux, r_px=2.5)
            draw_circle_rivet(h3, ao3, alb3, v1 - 10, ux, r_px=2.5)

    # Major bulkhead seams & circumferential rivet rings
    for y_s in (0.14, 0.36, 0.62, 1.08):
        us = y2u(y_s, 1.48)
        h3[:, max(0, us - 3):min(W, us + 3)] -= 0.22
        ao3[:, max(0, us - 3):min(W, us + 3)] *= 0.64
        for k in range(24):
            draw_circle_rivet(h3, ao3, alb3, int((k + 0.5) / 24.0 * H), min(W - 4, us + 14), r_px=2.4)

    # Ventral bright metallic optical/umbilical sensor ports (ref4 & ref5)
    for y_p in (0.48, 0.68):
        up = y2u(y_p, 1.48)
        vy = int(0.50 * H)
        draw_circle_rivet(h3, ao3, alb3, vy, up, r_px=13.0)
        yy, xx = np.ogrid[vy - 10:vy + 10, up - 10:up + 10]
        mask = (yy - vy) ** 2 + (xx - up) ** 2 <= 49
        alb3[vy - 10:vy + 10, up - 10:up + 10, :][mask] = 0.84
        m3[vy - 10:vy + 10, up - 10:up + 10][mask] = 0.90
        r3[vy - 10:vy + 10, up - 10:up + 10][mask] = 0.20

    orm3 = np.stack([np.clip(ao3, 0, 1), np.clip(r3, 0.05, 0.98), np.clip(m3, 0, 1)], axis=-1)
    nrm3 = height_to_normal(h3, 2.8)
    paths["b3_alb"] = os.path.join(TEX_DIR, "coyote_b3_albedo.png")
    paths["b3_nrm"] = os.path.join(TEX_DIR, "coyote_b3_normal.png")
    paths["b3_orm"] = os.path.join(TEX_DIR, "coyote_b3_orm.png")
    save_np_png(alb3, paths["b3_alb"], True)
    save_np_png(nrm3, paths["b3_nrm"], False)
    save_np_png(orm3, paths["b3_orm"], False)

    # 2b. Dedicated Woven Carbon-Fiber Wing & Tail PBR Atlas (1024x1024, U=span 0..1, V=chord 0=LE..1=TE)
    SW = 1024
    wnc = value_noise_2d(SW, SW, 64, seed=151)
    wnf = value_noise_2d(SW, SW, 8, seed=152)
    yy_w, xx_w = np.mgrid[0:SW, 0:SW]
    # Crisp 2x2 diagonal twill carbon-fiber weave!
    twill = ((((xx_w // 2) + (yy_w // 2)) % 4) < 2).astype(np.float32) - 0.5
    walb = np.ones((SW, SW, 3), dtype=np.float32) * np.array([0.075, 0.080, 0.088], dtype=np.float32)
    walb += twill[:, :, None] * 0.022 + (wnc[:, :, None] - 0.5) * 0.020 + (wnf[:, :, None] - 0.5) * 0.008
    wh = np.ones((SW, SW), dtype=np.float32) * 0.5 + twill * 0.065 + (wnf - 0.5) * 0.015
    wao = np.ones((SW, SW), dtype=np.float32) * 0.96
    wr = np.ones((SW, SW), dtype=np.float32) * 0.30 + twill * 0.12 + (wnc - 0.5) * 0.06
    wm = np.ones((SW, SW), dtype=np.float32) * 0.24

    # Matte dark-grey leading-edge erosion tape (V = 0.0..0.11)
    v_le = int(0.11 * SW)
    walb[:v_le, :, :] = np.array([0.14, 0.148, 0.158], dtype=np.float32) + (wnf[:v_le, :, None] - 0.5) * 0.012
    wr[:v_le, :] = 0.52
    wh[v_le - 2:v_le + 2, :] -= 0.18
    wao[v_le - 2:v_le + 2, :] *= 0.72

    # Structural wing spar line (V = 0.36) & flap/aileron hinge line (V = 0.72) + rib seams
    for v_frac, depth in ((0.36, 0.16), (0.72, 0.30)):
        vs = int(v_frac * SW)
        wh[vs - 3:vs + 3, :] -= depth
        wao[vs - 3:vs + 3, :] *= 0.62
        walb[vs - 2:vs + 2, :, :] *= 0.55
        for k in range(28):
            draw_circle_rivet(wh, wao, walb, max(4, vs - 10), int((k + 0.5) / 28.0 * SW), r_px=2.2)

    for u_frac in (0.20, 0.45, 0.70, 0.90):
        us = int(u_frac * SW)
        wh[:, us - 2:us + 2] -= 0.14
        wao[:, us - 2:us + 2] *= 0.78

    # Subtle matte tactical-grey tip accent strip
    walb[:, int(0.95 * SW):, :] *= 1.35

    worm = np.stack([np.clip(wao, 0, 1), np.clip(wr, 0.06, 0.96), np.clip(wm, 0, 1)], axis=-1)
    wnrm = height_to_normal(wh, 3.0)
    paths["b3_wing_alb"] = os.path.join(TEX_DIR, "coyote_b3_wing_albedo.png")
    paths["b3_wing_nrm"] = os.path.join(TEX_DIR, "coyote_b3_wing_normal.png")
    paths["b3_wing_orm"] = os.path.join(TEX_DIR, "coyote_b3_wing_orm.png")
    save_np_png(walb, paths["b3_wing_alb"], True)
    save_np_png(wnrm, paths["b3_wing_nrm"], False)
    save_np_png(worm, paths["b3_wing_orm"], False)

    # 3. Clean CARC Desert Tan (FED-STD 33446) Painted Armor Metal (ZERO Dalmatian spots or fake grids!)
    S = 1024
    tc = value_noise_2d(S, S, 128, seed=201)
    tm = value_noise_2d(S, S, 32, seed=202)
    tf = value_noise_2d(S, S, 6, seed=203)
    base_tan = np.array([0.65, 0.55, 0.40], dtype=np.float32)  # Authentic CARC Tan 686A
    t_alb = np.ones((S, S, 3), dtype=np.float32) * base_tan
    t_alb += (tc[:, :, None] - 0.5) * np.array([0.042, 0.036, 0.028], dtype=np.float32)
    t_alb += (tm[:, :, None] - 0.5) * 0.016 + (tf[:, :, None] - 0.5) * 0.010

    t_h = np.ones((S, S), dtype=np.float32) * 0.5 + (tm - 0.5) * 0.018 + (tf - 0.5) * 0.014
    t_ao = np.ones((S, S), dtype=np.float32) * (0.97 + (tc - 0.5) * 0.04)
    t_r = np.ones((S, S), dtype=np.float32) * 0.62 + (tc - 0.5) * 0.10 + (tm - 0.5) * 0.05
    t_m = np.ones((S, S), dtype=np.float32) * 0.08

    t_orm = np.stack([np.clip(t_ao, 0, 1), np.clip(t_r, 0.12, 0.96), np.clip(t_m, 0, 1)], axis=-1)
    t_nrm = height_to_normal(t_h, 1.8)
    paths["tan_alb"] = os.path.join(TEX_DIR, "coyote_tan_albedo.png")
    paths["tan_nrm"] = os.path.join(TEX_DIR, "coyote_tan_normal.png")
    paths["tan_orm"] = os.path.join(TEX_DIR, "coyote_tan_orm.png")
    save_np_png(t_alb, paths["tan_alb"], True)
    save_np_png(t_nrm, paths["tan_nrm"], False)
    save_np_png(t_orm, paths["tan_orm"], False)

    return paths


def get_or_create_ao_group():
    name = "glTF Material Output"
    if name in bpy.data.node_groups:
        return bpy.data.node_groups[name]
    ng = bpy.data.node_groups.new(name, 'ShaderNodeTree')
    ng.interface.new_socket("Occlusion", in_out='INPUT', socket_type='NodeSocketFloat')
    ng.nodes.new("NodeGroupInput")
    return ng


def make_tex_mat(name, p_alb, p_nrm, p_orm, nrm_strength=0.85):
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


def make_solid_mat(name, col, rough=0.42, metal=0.25):
    m = bpy.data.materials.new(name)
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*col, 1.0)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    return m


def make_empty(name, loc=(0, 0, 0), rot=(0, 0, 0), parent=None, size=0.14):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = 'PLAIN_AXES'
    e.empty_display_size = size
    e.location = loc
    e.rotation_euler = rot
    bpy.context.collection.objects.link(e)
    if parent is not None:
        e.parent = parent
    return e


def add_beveled_box(bm, center, size, bevel=0.008, mat_idx=0, rot_euler=None):
    ret = bmesh.ops.create_cube(bm, size=1.0)
    verts = ret["verts"]
    sx, sy, sz = size
    cx, cy, cz = center
    rot_m = Euler(rot_euler, 'XYZ').to_matrix() if rot_euler is not None else Matrix.Identity(3)
    for v in verts:
        v.co = (rot_m @ Vector((v.co.x * sx, v.co.y * sy, v.co.z * sz))) + Vector((cx, cy, cz))
    for f in {f for v in verts for f in v.link_faces}:
        f.material_index = mat_idx
    edges = list({e for v in verts for e in v.link_edges})
    if bevel > 0.0:
        res = bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=2, affect='EDGES', clamp_overlap=True)
        for f in res.get("faces", []):
            f.material_index = mat_idx


def add_cylinder(bm, p0, p1, r0, r1, segs=20, mat_idx=0, cap_ends=True):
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


def add_hollow_tube(bm, p0, p1, r_out, r_in, segs=24, mat_outer=0, mat_inner=1, cap_back=False):
    """Creates a genuine open hollow tube; optionally caps ONLY the deep back end (p0) so p1 is an open bore!"""
    p0, p1 = Vector(p0), Vector(p1)
    z_dir = (p1 - p0).normalized()
    up = Vector((0, 0, 1)) if abs(z_dir.z) < 0.95 else Vector((1, 0, 0))
    x_dir = up.cross(z_dir).normalized()
    y_dir = z_dir.cross(x_dir).normalized()
    ro0, ro1, ri0, ri1 = [], [], [], []
    for i in range(segs):
        a = 2.0 * math.pi * i / segs
        rad = x_dir * math.cos(a) + y_dir * math.sin(a)
        ro0.append(bm.verts.new(p0 + rad * r_out))
        ro1.append(bm.verts.new(p1 + rad * r_out))
        ri0.append(bm.verts.new(p0 + rad * r_in))
        ri1.append(bm.verts.new(p1 + rad * r_in))
    for i in range(segs):
        inext = (i + 1) % segs
        f_out = bm.faces.new((ro0[i], ro0[inext], ro1[inext], ro1[i]))
        f_out.material_index = mat_outer
        f_out.smooth = True
        f_in = bm.faces.new((ri1[i], ri1[inext], ri0[inext], ri0[i]))
        f_in.material_index = mat_inner
        f_in.smooth = True
        bm.faces.new((ro0[inext], ro0[i], ri0[i], ri0[inext])).material_index = mat_outer
        bm.faces.new((ro1[i], ro1[inext], ri1[inext], ri1[i])).material_index = mat_outer
    if cap_back:
        bm.faces.new(list(reversed(ri0))).material_index = mat_inner


def add_box_uv(bm, scale=0.6):
    uv_layer = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in f.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                loop[uv_layer].uv = (co.x * scale, co.y * scale)
            elif ax >= ay:
                loop[uv_layer].uv = (co.y * scale, co.z * scale)
            else:
                loop[uv_layer].uv = (co.x * scale, co.z * scale)


def finalize_obj(bm, name, mats, parent=None, loc=(0, 0, 0), rot=(0, 0, 0),
                 split_sharp_angle=35.0, auto_box_uv=False, uv_scale=0.55):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if auto_box_uv:
        add_box_uv(bm, scale=uv_scale)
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


def export_gltf(filepath):
    bpy.ops.export_scene.gltf(
        filepath=filepath, export_format='GLTF_SEPARATE', export_yup=True,
        export_texcoords=True, export_normals=True, export_materials='EXPORT',
        export_cameras=False, export_lights=False,
    )


def setup_studio_render(samples=44):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = samples
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 720
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.look = 'AgX - Punchy'

    world = bpy.data.worlds.new("StudioWorld")
    scene.world = world
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.76, 0.81, 0.88, 1.0)
    bg.inputs["Strength"].default_value = 0.85

    def add_light(name, loc, rot, energy, size=4.0, col=(1, 1, 1)):
        ld = bpy.data.lights.new(name, type='AREA')
        ld.energy = energy
        ld.color = col
        ld.size = size
        lo = bpy.data.objects.new(name, ld)
        lo.location = loc
        lo.rotation_euler = rot
        bpy.context.collection.objects.link(lo)

    add_light("Key", (5.0, 6.0, 6.0), (math.radians(52), 0, math.radians(142)), 580, size=5.0, col=(1.0, 0.96, 0.90))
    add_light("Fill", (-5.5, 3.5, 2.5), (math.radians(72), 0, math.radians(-62)), 240, size=5.5, col=(0.82, 0.90, 1.0))
    add_light("Rim", (-2.0, -5.0, 4.2), (math.radians(58), 0, math.radians(-22)), 280, size=3.5, col=(0.95, 0.98, 1.0))

    cam_d = bpy.data.cameras.new("Cam")
    cam_d.lens = 45.0
    cam = bpy.data.objects.new("Cam", cam_d)
    bpy.context.collection.objects.link(cam)
    scene.camera = cam
    return scene, cam


def shoot_cam(scene, cam, cam_pos, target, out_name):
    cam.location = Vector(cam_pos)
    cam.rotation_euler = (Vector(target) - cam.location).to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = os.path.join(RENDER_DIR, out_name)
    bpy.ops.render.render(write_still=True)


# ==============================================================================
# 1. COYOTE BLOCK 2 KINETIC INTERCEPTOR — PASS 3 AAA (coyote.gltf)
# ==============================================================================
def build_coyote_block2(tex):
    reset_scene()
    m_body = make_tex_mat("Mat_CoyoteB2_Body", tex["b2_alb"], tex["b2_nrm"], tex["b2_orm"], nrm_strength=1.0)
    m_fin = make_tex_mat("Mat_CoyoteB2_CarbonFin", tex["b3_wing_alb"], tex["b3_wing_nrm"], tex["b3_wing_orm"], nrm_strength=0.95)
    m_nozzle = make_solid_mat("Mat_CoyoteB2_Nozzle", (0.42, 0.44, 0.47), rough=0.28, metal=0.86)
    m_cavity = make_solid_mat("Mat_CoyoteB2_Cavity", (0.015, 0.016, 0.018), rough=0.90, metal=0.15)
    m_latch = make_solid_mat("Mat_CoyoteB2_MachinedAl", (0.66, 0.69, 0.72), rough=0.25, metal=0.86)

    root = make_empty("Coyote", size=0.22)
    L, R = 1.450, 0.065

    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    segs = 36
    prof = [
        (0.000, 0.050), (0.042, 0.059), (0.082, R),
        (0.280, R), (0.680, R), (1.060, R), (1.205, R), (1.285, R),
        (1.340, 0.062), (1.385, 0.051), (1.418, 0.036), (1.440, 0.018), (1.450, 0.003)
    ]
    rings = [[bm.verts.new(Vector((r * math.cos(2 * math.pi * i / segs), y, r * math.sin(2 * math.pi * i / segs))))
              for i in range(segs)] for y, r in prof]
    for idx in range(len(rings) - 1):
        r0, r1 = rings[idx], rings[idx + 1]
        u0, u1 = prof[idx][0] / L, prof[idx + 1][0] / L
        for i in range(segs):
            inext = (i + 1) % segs
            f = bm.faces.new((r0[i], r1[i], r1[inext], r0[inext]))
            f.material_index = 2 if idx < 2 else 0
            f.smooth = True
            for loop, uv_co in zip(f.loops, [(u0, i / segs), (u1, i / segs), (u1, (i + 1) / segs), (u0, (i + 1) / segs)]):
                loop[uv].uv = uv_co
    bm.faces.new(rings[-1]).material_index = 0

    # Deep open hollow rocket booster nozzle throat at Y = 0.00 m
    r_rim = [bm.verts.new(Vector((0.040 * math.cos(2 * math.pi * i / segs), 0.00, 0.040 * math.sin(2 * math.pi * i / segs)))) for i in range(segs)]
    r_deep = [bm.verts.new(Vector((0.025 * math.cos(2 * math.pi * i / segs), 0.14, 0.025 * math.sin(2 * math.pi * i / segs)))) for i in range(segs)]
    for i in range(segs):
        inext = (i + 1) % segs
        bm.faces.new((rings[0][inext], r_rim[inext], r_rim[i], rings[0][i])).material_index = 2
        bm.faces.new((r_rim[inext], r_deep[inext], r_deep[i], r_rim[i])).material_index = 3
    bm.faces.new(list(reversed(r_deep))).material_index = 3

    # 4 sleek cruciform body strakes with stepped root mounting rails & carbon-fiber UVs (Y = 0.36..1.04 m)
    for k in range(4):
        ang = math.radians(45.0 + 90.0 * k)
        ca, sa = math.cos(ang), math.sin(ang)
        tx, tz = -sa, ca
        # Low-profile stepped root fillet rail
        add_beveled_box(bm, ((R + 0.002) * ca, 0.70, (R + 0.002) * sa), (0.012, 0.70, 0.022),
                        bevel=0.002, mat_idx=1, rot_euler=(0, -ang, 0))
        # Tapered airfoil-beveled strake blade
        s_pts = [
            (0.36, R + 0.002, 0.008), (0.41, R + 0.038, 0.003),
            (0.98, R + 0.038, 0.003), (1.05, R + 0.002, 0.008)
        ]
        vp = [bm.verts.new(Vector((r * ca + hw * tx, y, r * sa + hw * tz))) for (y, r, hw) in s_pts]
        vm = [bm.verts.new(Vector((r * ca - hw * tx, y, r * sa - hw * tz))) for (y, r, hw) in s_pts]
        for face_v in ((vp[0], vp[1], vp[2], vp[3]), (vm[3], vm[2], vm[1], vm[0])):
            f = bm.faces.new(face_v)
            f.material_index = 1
            for loop, uv_co in zip(f.loops, [(0.0, 0.0), (0.0, 0.9), (1.0, 0.9), (1.0, 0.0)]):
                loop[uv].uv = uv_co
        for i in range(4):
            inext = (i + 1) % 4
            f = bm.faces.new((vp[i], vm[i], vm[inext], vp[inext]))
            f.material_index = 1
            for loop in f.loops:
                loop[uv].uv = (0.5, 0.5)

    # 2 Semi-Submerged JP-10 Sustainer Turbine Air Intake Scoops (dorsal +Z & ventral -Z at Y = 0.44..0.72 m!)
    for z_sgn in (1.0, -1.0):
        scoop_y = [0.44, 0.56, 0.68, 0.74]
        s_rings = []
        for idx, sy in enumerate(scoop_y):
            t = idx / (len(scoop_y) - 1)
            sw = 0.022 * (0.45 + 0.55 * math.sin(t * math.pi * 0.65 + 0.25))
            sh = 0.018 * (0.20 + 0.80 * (t ** 0.7))
            rz = z_sgn * (R - 0.004)
            s_rings.append([
                bm.verts.new(Vector((-sw, sy, rz))),
                bm.verts.new(Vector((-sw * 0.75, sy, rz + z_sgn * sh))),
                bm.verts.new(Vector((sw * 0.75, sy, rz + z_sgn * sh))),
                bm.verts.new(Vector((sw, sy, rz))),
            ])
        for i in range(len(s_rings) - 1):
            r0, r1 = s_rings[i], s_rings[i + 1]
            for j in range(3):
                quad = (r0[j], r1[j], r1[j + 1], r0[j + 1]) if z_sgn > 0 else (r0[j + 1], r1[j + 1], r1[j], r0[j])
                f = bm.faces.new(quad)
                f.material_index = 1
                f.smooth = True
        # Dark recessed forward-facing turbine air inlet mouth at Y = 0.74 m!
        mouth = s_rings[-1] if z_sgn < 0 else list(reversed(s_rings[-1]))
        bm.faces.new(mouth).material_index = 3

    # 4 Machined aluminum booster-latch housings between the tail fins + 4 fin-root folding hinge clevises!
    for k in range(4):
        ang = math.radians(90.0 * k)
        ca, sa = math.cos(ang), math.sin(ang)
        add_beveled_box(bm, ((R + 0.005) * ca, 0.21, (R + 0.005) * sa), (0.016, 0.056, 0.018),
                        bevel=0.0025, mat_idx=4, rot_euler=(0, -ang, 0))
    for k in range(4):
        ang = math.radians(45.0 + 90.0 * k)
        ca, sa = math.cos(ang), math.sin(ang)
        add_beveled_box(bm, ((R + 0.004) * ca, 0.165, (R + 0.004) * sa), (0.016, 0.048, 0.018),
                        bevel=0.002, mat_idx=4, rot_euler=(0, -ang, 0))

    finalize_obj(bm, "Coyote_Body", [m_body, m_fin, m_nozzle, m_cavity, m_latch], parent=root, split_sharp_angle=35.0)

    # 4 Broader clipped-rectangular woven carbon-fiber tail fins (Coyote_Fin_1..4, UV-mapped!)
    for k in range(4):
        ang = math.radians(45.0 + 90.0 * k)
        ca, sa = math.cos(ang), math.sin(ang)
        bm_f = bmesh.new()
        uv_f = bm_f.loops.layers.uv.new("UVMap")
        pts_out = [(0.0, 0.19, 0.006), (0.148, 0.145, 0.0025), (0.148, 0.005, 0.0025), (0.0, -0.025, 0.006)]
        uv_pts = [(0.0, 0.0), (1.0, 0.15), (1.0, 0.95), (0.0, 1.0)]
        vp = [bm_f.verts.new(Vector((x, y, th))) for (x, y, th) in pts_out]
        vm = [bm_f.verts.new(Vector((x, y, -th))) for (x, y, th) in pts_out]
        f1 = bm_f.faces.new((vp[0], vp[1], vp[2], vp[3]))
        f1.material_index = 0
        for loop, uv_co in zip(f1.loops, uv_pts):
            loop[uv_f].uv = uv_co
        f2 = bm_f.faces.new((vm[3], vm[2], vm[1], vm[0]))
        f2.material_index = 0
        for loop, uv_co in zip(f2.loops, reversed(uv_pts)):
            loop[uv_f].uv = uv_co
        for i in range(4):
            inext = (i + 1) % 4
            fe = bm_f.faces.new((vp[i], vm[i], vm[inext], vp[inext]))
            fe.material_index = 0
            for loop in fe.loops:
                loop[uv_f].uv = (0.5, 0.5)
        finalize_obj(bm_f, f"Coyote_Fin_{k + 1}", [m_fin], parent=root,
                     loc=(R * ca, 0.085, R * sa), rot=(0.0, -ang, 0.0), split_sharp_angle=25.0)

    # Far LOD
    bm_far = bmesh.new()
    add_cylinder(bm_far, (0, 0, 0), (0, 1.32, 0), R, R, segs=8, mat_idx=0)
    add_cylinder(bm_far, (0, 1.32, 0), (0, L, 0), R, 0.008, segs=8, mat_idx=0)
    add_beveled_box(bm_far, (0, 0.16, 0), (0.38, 0.16, 0.02), bevel=0.0, mat_idx=0)
    add_beveled_box(bm_far, (0, 0.16, 0), (0.02, 0.16, 0.38), bevel=0.0, mat_idx=0)
    far = finalize_obj(bm_far, "Coyote_Far", [m_fin], parent=root, split_sharp_angle=None)

    make_empty("Nozzle", loc=(0, 0.0, 0), parent=root)
    make_empty("Exhaust_Sustainer", loc=(0, -0.02, 0), parent=root)
    make_empty("Nose_Tip", loc=(0, L, 0), parent=root)
    make_empty("Body_Mid", loc=(0, L * 0.5, 0), parent=root)

    lod0_tris = sum(sum(max(1, len(p.vertices) - 2) for p in o.data.polygons)
                    for o in bpy.data.objects if o.type == 'MESH' and o.name != "Coyote_Far")
    far_tris = sum(max(1, len(p.vertices) - 2) for p in far.data.polygons)
    print(f"[Coyote B2 Pass 3 AAA] LOD0={lod0_tris} tris, Far={far_tris} tris")
    export_gltf(os.path.join(OUT_DIR, "coyote.gltf"))

    far.hide_render = True
    scene, cam = setup_studio_render(samples=48)
    # 1. Full uncropped hero shot
    shoot_cam(scene, cam, (1.48, 2.08, 0.65), (0.0, 0.72, 0.0), "coyote_1_b2_hero.png")
    # 2. Close-up aft/intake detail (shows open nozzle, fin hinges, booster latches, turbine air scoops & carbon weave!)
    shoot_cam(scene, cam, (-0.98, -0.52, 0.48), (0.0, 0.54, 0.0), "coyote_1b_b2_detail.png")


# ==============================================================================
# 2. COYOTE BLOCK 3 WINGED VARIANT — PASS 3 AAA (coyote_b3.gltf)
# ==============================================================================
def build_coyote_block3(tex):
    reset_scene()
    m_body = make_tex_mat("Mat_CoyoteB3_Body", tex["b3_alb"], tex["b3_nrm"], tex["b3_orm"], nrm_strength=1.0)
    m_wing = make_tex_mat("Mat_CoyoteB3_CarbonWing", tex["b3_wing_alb"], tex["b3_wing_nrm"], tex["b3_wing_orm"], nrm_strength=1.0)
    m_metal = make_solid_mat("Mat_CoyoteB3_MachinedAl", (0.64, 0.67, 0.70), rough=0.24, metal=0.88)
    m_cavity = make_solid_mat("Mat_CoyoteB3_Cavity", (0.015, 0.016, 0.018), rough=0.90, metal=0.15)
    m_dark_hw = make_solid_mat("Mat_CoyoteB3_Hardware", (0.10, 0.108, 0.118), rough=0.38, metal=0.68)

    root = make_empty("Coyote_B3", size=0.22)
    L, R = 1.480, 0.066

    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    segs = 36
    prof = [
        (0.000, 0.048), (0.048, 0.058), (0.105, R),
        (0.360, R), (0.620, R), (0.960, R), (1.128, R), (1.320, R),
        (1.375, 0.061), (1.420, 0.050), (1.452, 0.032), (1.472, 0.015), (1.480, 0.003)
    ]
    rings = [[bm.verts.new(Vector((r * math.cos(2 * math.pi * i / segs), y, r * math.sin(2 * math.pi * i / segs))))
              for i in range(segs)] for y, r in prof]
    for idx in range(len(rings) - 1):
        r0, r1 = rings[idx], rings[idx + 1]
        u0, u1 = prof[idx][0] / L, prof[idx + 1][0] / L
        for i in range(segs):
            inext = (i + 1) % segs
            f = bm.faces.new((r0[i], r1[i], r1[inext], r0[inext]))
            f.material_index = 2 if idx < 2 else 0
            f.smooth = True
            for loop, uv_co in zip(f.loops, [(u0, i / segs), (u1, i / segs), (u1, (i + 1) / segs), (u0, (i + 1) / segs)]):
                loop[uv].uv = uv_co
    bm.faces.new(rings[-1]).material_index = 0

    # Open hollowed machined-aluminum exhaust nozzle at Y=0.00
    r_rim = [bm.verts.new(Vector((0.038 * math.cos(2 * math.pi * i / segs), 0.00, 0.038 * math.sin(2 * math.pi * i / segs)))) for i in range(segs)]
    r_deep = [bm.verts.new(Vector((0.025 * math.cos(2 * math.pi * i / segs), 0.13, 0.025 * math.sin(2 * math.pi * i / segs)))) for i in range(segs)]
    for i in range(segs):
        inext = (i + 1) % segs
        bm.faces.new((rings[0][inext], r_rim[inext], r_rim[i], rings[0][i])).material_index = 2
        bm.faces.new((r_rim[inext], r_deep[inext], r_deep[i], r_rim[i])).material_index = 3
    bm.faces.new(list(reversed(r_deep))).material_index = 3

    # Flush machined wing-pivot scissor slot & longitudinal stowage channel (ref5_coyote_b3_closeup.jpg — NO bulky cylinder!)
    add_beveled_box(bm, (0.0, 0.80, 0.062), (0.044, 0.42, 0.014), bevel=0.003, mat_idx=4)   # dark recessed stowage slot
    add_beveled_box(bm, (0.0, 0.94, 0.066), (0.072, 0.11, 0.016), bevel=0.004, mat_idx=2)   # machined aluminum scissor hub
    add_cylinder(bm, (0.0, 0.94, 0.062), (0.0, 0.94, 0.078), 0.016, 0.016, segs=14, mat_idx=4)  # central pivot pin
    # Ventral stowage rail + sensor bosses (ref5)
    add_beveled_box(bm, (0.0, 0.78, -0.065), (0.030, 0.36, 0.010), bevel=0.002, mat_idx=4)
    for y_boss in (0.48, 0.68):
        add_cylinder(bm, (0.0, y_boss, -0.062), (0.0, y_boss, -0.070), 0.012, 0.011, segs=12, mat_idx=2)

    # Canted V-tail fins with physically separated Ruddervator flaps + machined root folding-hinge clevis brackets!
    for side in (-1.0, 1.0):
        rot_v = (0.0, side * math.radians(-26), side * math.radians(-8))
        # Machined aluminum tail-fin folding clevis bracket at root
        add_beveled_box(bm, (side * 0.062, 0.135, 0.028), (0.036, 0.088, 0.022), bevel=0.003, mat_idx=2, rot_euler=rot_v)
        # Main forward V-tail airfoil section (70% chord)
        add_beveled_box(bm, (side * 0.175, 0.155, 0.072), (0.255, 0.064, 0.010), bevel=0.002, mat_idx=1, rot_euler=rot_v)
        # Physically separated trailing-edge Ruddervator control surface (30% chord, 2mm hinge gap!)
        add_beveled_box(bm, (side * 0.185, 0.106, 0.074), (0.215, 0.028, 0.007), bevel=0.0015, mat_idx=1, rot_euler=rot_v)
        # Two tiny hinge knuckles bridging fin to ruddervator (exact plane of canted V-tail!)
        for frac in (0.12, 0.23):
            dz = (frac - 0.175) * math.tan(math.radians(26.0))
            dy = -(frac - 0.175) * math.tan(math.radians(8.0))
            add_beveled_box(bm, (side * frac, 0.123 + dy, 0.073 + dz), (0.014, 0.012, 0.008), bevel=0.001, mat_idx=2, rot_euler=rot_v)

    # Compact folding ventral stabilizer + machined hinge bracket
    add_beveled_box(bm, (0.0, 0.115, -0.064), (0.022, 0.075, 0.018), bevel=0.002, mat_idx=2)
    add_beveled_box(bm, (0.0, 0.110, -0.098), (0.009, 0.105, 0.062), bevel=0.002, mat_idx=1)

    finalize_obj(bm, "Coyote_B3_Body", [m_body, m_wing, m_metal, m_cavity, m_dark_hw], parent=root, split_sharp_angle=32.0)

    # Broad-chord Woven Carbon-Fiber Deployable Wings WITH Modeled Trailing-Edge Flaps/Ailerons & Actuator Horns!
    for side, wname in ((-1.0, "Wing_L"), (1.0, "Wing_R")):
        bm_w = bmesh.new()
        uv_w = bm_w.loops.layers.uv.new("UVMap")

        def add_wing_panel(t0, t1, c0, c1, n_s=4, deflect_deg=0.0):
            u_pts = [0.0, 0.16, 0.42, 0.72, 1.0]
            # Airfoil thickness envelope across chord fraction u_c in [c0, c1]
            def z_env(u_c, upper=True):
                if upper:
                    return 0.56 * math.sin(math.pi * (u_c ** 0.75))
                return -0.22 * math.sin(math.pi * (u_c ** 0.80))

            for is_up, flip in ((True, False), (False, True)):
                rows = []
                for s_i in range(n_s + 1):
                    t = t0 + (t1 - t0) * (s_i / n_s)
                    x = side * (0.64 * t)
                    le_y = -0.055 * t
                    ch = 0.165 * (1.0 - 0.07 * t)
                    th = 0.019 * (1.0 - 0.28 * t)
                    hinge_y = le_y - c0 * ch
                    rad_d = math.radians(deflect_deg)
                    row = []
                    for u_loc in u_pts:
                        u_c = c0 + (c1 - c0) * u_loc
                        py = le_y - u_c * ch
                        pz = z_env(u_c, is_up) * th
                        if abs(deflect_deg) > 1e-3:
                            dy = py - hinge_y
                            py = hinge_y + dy * math.cos(rad_d)
                            pz = pz + dy * math.sin(rad_d)
                        row.append((bm_w.verts.new(Vector((x, py, pz))), t, u_c))
                    rows.append(row)
                for s_i in range(n_s):
                    r0, r1 = rows[s_i], rows[s_i + 1]
                    for j in range(len(u_pts) - 1):
                        quad = (r0[j], r1[j], r1[j + 1], r0[j + 1]) if not flip else (r0[j + 1], r1[j + 1], r1[j], r0[j])
                        f = bm_w.faces.new([q[0] for q in quad])
                        f.material_index = 0
                        f.smooth = True
                        for loop, q in zip(f.loops, quad):
                            loop[uv_w].uv = (q[1], q[2])
            # Cap inboard (t0) & outboard (t1) ends cleanly
            for t_end, rev in ((t0, True), (t1, False)):
                x = side * (0.64 * t_end)
                le_y = -0.055 * t_end
                ch = 0.165 * (1.0 - 0.07 * t_end)
                th = 0.019 * (1.0 - 0.28 * t_end)
                hinge_y = le_y - c0 * ch
                rad_d = math.radians(deflect_deg)
                loop_v = []
                for u_loc in u_pts:
                    u_c = c0 + (c1 - c0) * u_loc
                    py, pz = le_y - u_c * ch, z_env(u_c, True) * th
                    if abs(deflect_deg) > 1e-3:
                        dy = py - hinge_y
                        py, pz = hinge_y + dy * math.cos(rad_d), pz + dy * math.sin(rad_d)
                    loop_v.append(bm_w.verts.new(Vector((x, py, pz))))
                for u_loc in reversed(u_pts[1:-1]):
                    u_c = c0 + (c1 - c0) * u_loc
                    py, pz = le_y - u_c * ch, z_env(u_c, False) * th
                    if abs(deflect_deg) > 1e-3:
                        dy = py - hinge_y
                        py, pz = hinge_y + dy * math.cos(rad_d), pz + dy * math.sin(rad_d)
                    loop_v.append(bm_w.verts.new(Vector((x, py, pz))))
                fc = bm_w.faces.new(list(reversed(loop_v)) if rev else loop_v)
                fc.material_index = 0

        # 1) Main forward wing box (0..100% span, 0..70% chord)
        add_wing_panel(0.00, 1.00, 0.00, 0.70, n_s=6, deflect_deg=0.0)
        # 2) Fixed inboard trailing edge (0..22% span, 70..100% chord)
        add_wing_panel(0.00, 0.22, 0.70, 1.00, n_s=2, deflect_deg=0.0)
        # 3) Fixed outboard wingtip trailing edge (88..100% span, 70..100% chord)
        add_wing_panel(0.88, 1.00, 0.70, 1.00, n_s=2, deflect_deg=0.0)
        # 4) Physically separated Trailing-Edge Flap / Aileron (23..87% span, 72..100% chord, slight 4-deg trim deflection!)
        add_wing_panel(0.23, 0.87, 0.72, 1.00, n_s=4, deflect_deg=-4.5)

        # 5) Machined Flap Hinge Brackets & Ventral Servo Actuator Horn Fairing!
        for t_h in (0.30, 0.56, 0.80):
            xh = side * (0.64 * t_h)
            yh = -0.055 * t_h - 0.71 * (0.165 * (1.0 - 0.07 * t_h))
            add_beveled_box(bm_w, (xh, yh, -0.005), (0.014, 0.022, 0.009), bevel=0.0015, mat_idx=1)
        # Sculpted ventral actuator horn & pushrod fairing at mid-flap (t=0.52)
        xa = side * (0.64 * 0.52)
        ya = -0.055 * 0.52 - 0.68 * (0.165 * (1.0 - 0.07 * 0.52))
        add_beveled_box(bm_w, (xa, ya, -0.011), (0.012, 0.052, 0.014), bevel=0.003, mat_idx=2)

        finalize_obj(bm_w, wname, [m_wing, m_metal, m_dark_hw], parent=root,
                     loc=(side * 0.028, 0.96, 0.060), split_sharp_angle=35.0)

    # Far LOD
    bm_far = bmesh.new()
    add_cylinder(bm_far, (0, 0, 0), (0, 1.34, 0), R, R, segs=8, mat_idx=0)
    add_cylinder(bm_far, (0, 1.34, 0), (0, L, 0), R, 0.008, segs=8, mat_idx=0)
    add_beveled_box(bm_far, (0, 0.84, 0.058), (1.34, 0.16, 0.02), bevel=0.0, mat_idx=0)
    add_beveled_box(bm_far, (0, 0.14, 0.05), (0.50, 0.09, 0.02), bevel=0.0, mat_idx=0)
    far = finalize_obj(bm_far, "Coyote_B3_Far", [m_wing], parent=root, split_sharp_angle=None)

    make_empty("Nozzle", loc=(0, 0.0, 0), parent=root)
    make_empty("Exhaust_Sustainer", loc=(0, -0.02, 0), parent=root)
    make_empty("Nose_Tip", loc=(0, L, 0), parent=root)
    make_empty("Body_Mid", loc=(0, L * 0.5, 0), parent=root)

    lod0_tris = sum(sum(max(1, len(p.vertices) - 2) for p in o.data.polygons)
                    for o in bpy.data.objects if o.type == 'MESH' and o.name != "Coyote_B3_Far")
    far_tris = sum(max(1, len(p.vertices) - 2) for p in far.data.polygons)
    print(f"[Coyote B3 Pass 3 AAA] LOD0={lod0_tris} tris, Far={far_tris} tris")
    export_gltf(os.path.join(OUT_DIR, "coyote_b3.gltf"))

    far.hide_render = True
    scene, cam = setup_studio_render(samples=48)
    # 1. Top-3/4 hero (shows woven carbon wings, trailing-edge flaps, gold collar, flush scissor pivot, ruddervators!)
    shoot_cam(scene, cam, (1.58, 2.15, 0.82), (0.0, 0.74, 0.02), "coyote_2_b3_hero.png")
    # 2. Close-up aft/ventral 3/4 (shows flaps, actuator horns, hatches, ventral sensor ports, open nozzle!)
    shoot_cam(scene, cam, (-1.18, -0.35, -0.58), (0.0, 0.72, 0.02), "coyote_2b_b3_detail.png")


# ==============================================================================
# 3. FS-LIDS FIXED-SITE GROUND LAUNCHER — PASS 2 (coyote_launcher_ground.gltf)
# ==============================================================================
def build_coyote_ground_launcher(tex):
    reset_scene()
    m_tan = make_tex_mat("Mat_CoyoteLch_Tan", tex["tan_alb"], tex["tan_nrm"], tex["tan_orm"], nrm_strength=0.85)
    m_dark = make_solid_mat("Mat_CoyoteLch_DarkSteel", (0.085, 0.090, 0.098), rough=0.45, metal=0.72)
    m_cavity = make_solid_mat("Mat_CoyoteLch_Cavity", (0.015, 0.016, 0.018), rough=0.92, metal=0.15)
    m_white = make_solid_mat("Mat_CoyoteLch_RadomeWhite", (0.88, 0.89, 0.90), rough=0.32, metal=0.05)
    m_red = make_solid_mat("Mat_CoyoteLch_Red", (0.80, 0.08, 0.06), rough=0.32, metal=0.10)
    m_cable = make_solid_mat("Mat_CoyoteLch_Cable", (0.035, 0.038, 0.042), rough=0.65, metal=0.05)

    all_mats = [m_tan, m_dark, m_cavity, m_white, m_red, m_cable]
    root = make_empty("Coyote_Launcher_Ground", size=0.35)

    bm = bmesh.new()
    # A. Heavy Desert-Tan Pallet Deck + Forklift Skids + Tie-Down Loops
    add_beveled_box(bm, (0.0, 0.0, 0.145), (2.06, 2.66, 0.075), bevel=0.010, mat_idx=0)
    for sx in (-0.96, 0.96):
        add_beveled_box(bm, (sx, 0.0, 0.055), (0.12, 2.62, 0.11), bevel=0.008, mat_idx=0)
    for sy in (-1.24, -0.36, 0.36, 1.24):
        add_beveled_box(bm, (0.0, sy, 0.055), (1.84, 0.16, 0.11), bevel=0.008, mat_idx=0)
    for sx in (-1.04, 1.04):
        for sy in (-1.25, -0.58, 0.58, 1.25):
            add_cylinder(bm, (sx - 0.03, sy, 0.11), (sx + 0.03, sy, 0.11), 0.028, 0.028, segs=12, mat_idx=1)

    # B. Corrugated Equipment/Storage Shelter Box with ISO Corner Castings, Raised Feet & Recessed Louvers (ref1/ref2)
    # Raised skid feet
    for fy in (-0.72, 0.52):
        add_beveled_box(bm, (-0.52, fy, 0.22), (0.86, 0.16, 0.08), bevel=0.006, mat_idx=0)
    # Main steel shelter body
    add_beveled_box(bm, (-0.52, -0.10, 0.80), (0.86, 1.48, 1.08), bevel=0.014, mat_idx=0)
    # 8 ISO corner casting blocks
    for cx in (-0.92, -0.12):
        for cy in (-0.81, 0.61):
            for cz in (0.30, 1.30):
                add_beveled_box(bm, (cx, cy, cz), (0.10, 0.10, 0.10), bevel=0.005, mat_idx=0)
    # Stamped corrugated vertical ribs along port side wall
    for ry_i in range(7):
        ry = -0.66 + ry_i * 0.19
        add_beveled_box(bm, (-0.955, ry, 0.80), (0.025, 0.065, 0.92), bevel=0.004, mat_idx=0)
    # Recessed front access door frame + horizontal stamped corrugations + recessed latch handle
    add_beveled_box(bm, (-0.52, 0.642, 0.80), (0.74, 0.024, 0.96), bevel=0.004, mat_idx=0)
    for rz in (0.46, 0.68, 0.90, 1.12):
        add_beveled_box(bm, (-0.52, 0.656, rz), (0.68, 0.018, 0.048), bevel=0.003, mat_idx=0)
    add_beveled_box(bm, (-0.24, 0.658, 0.80), (0.06, 0.022, 0.12), bevel=0.003, mat_idx=1)  # recessed latch pocket

    # C. Starboard Welded Trunnion Pedestal + Dual-Arm A-Frame Yoke + Twin Actuators + E-Stop Box (ref1/ref2)
    add_beveled_box(bm, (0.48, 0.04, 0.56), (0.84, 1.04, 0.76), bevel=0.014, mat_idx=0)
    # Recessed front service door + diagonal welded gusset plates on pedestal flanks
    add_beveled_box(bm, (0.48, 0.562, 0.56), (0.68, 0.022, 0.60), bevel=0.004, mat_idx=0)
    for sx in (0.05, 0.91):
        add_beveled_box(bm, (sx, 0.04, 0.56), (0.032, 0.88, 0.055), bevel=0.004, mat_idx=0, rot_euler=(math.radians(38), 0, 0))
    # Dual-arm welded A-frame trunnion yokes supporting the pod
    for sx in (0.13, 0.83):
        add_beveled_box(bm, (sx, -0.22, 1.04), (0.09, 0.28, 0.28), bevel=0.008, mat_idx=0)
        add_beveled_box(bm, (sx, 0.14, 1.00), (0.07, 0.44, 0.09), bevel=0.006, mat_idx=0, rot_euler=(math.radians(-28), 0, 0))
        add_cylinder(bm, (sx - 0.06, -0.22, 1.08), (sx + 0.06, -0.22, 1.08), 0.045, 0.045, segs=16, mat_idx=1)
    # Twin hydraulic elevation actuators (left & right of centerline, with chrome piston rod)
    for sx in (0.28, 0.68):
        add_cylinder(bm, (sx, 0.42, 0.92), (sx, 0.28, 1.18), 0.038, 0.038, segs=14, mat_idx=0)
        add_cylinder(bm, (sx, 0.28, 1.18), (sx, 0.18, 1.38), 0.022, 0.022, segs=14, mat_idx=1)
    # Side power/E-stop control enclosure with red emergency button & power cables
    add_beveled_box(bm, (0.93, -0.32, 0.62), (0.07, 0.26, 0.30), bevel=0.006, mat_idx=0)
    add_cylinder(bm, (0.965, -0.36, 0.66), (0.99, -0.36, 0.66), 0.025, 0.025, segs=14, mat_idx=4)

    # D. Tall KuRFS / Datalink Sensor Mast (X=0.84, Y=-1.04, Z=0.18..3.72) + Secondary Slender Mast (ref1)
    add_beveled_box(bm, (0.84, -1.04, 0.24), (0.24, 0.24, 0.12), bevel=0.008, mat_idx=0)
    add_beveled_box(bm, (0.84, -1.04, 1.94), (0.105, 0.105, 3.45), bevel=0.008, mat_idx=0)
    add_beveled_box(bm, (0.84, -1.04, 3.74), (0.38, 0.38, 0.06), bevel=0.012, mat_idx=0)  # top cap
    for a_deg in (0.0, 120.0, 240.0):
        ar = math.radians(a_deg)
        px, py = 0.84 + 0.16 * math.cos(ar), -1.04 + 0.16 * math.sin(ar)
        add_beveled_box(bm, (px, py, 3.48), (0.09, 0.25, 0.38), bevel=0.014, mat_idx=3, rot_euler=(0, 0, ar))
    for cz in (3.12, 2.35, 1.55, 0.78):
        add_cylinder(bm, (0.78, -1.04, cz + 0.34), (0.75, -0.97, cz - 0.34), 0.012, 0.012, segs=8, mat_idx=5)

    # Secondary slender telescoping sensor mast (X=0.84, Y=-0.52, Z=0.18..2.28, ref1)
    add_cylinder(bm, (0.84, -0.52, 0.18), (0.84, -0.52, 1.38), 0.036, 0.032, segs=14, mat_idx=0)
    add_cylinder(bm, (0.84, -0.52, 1.38), (0.84, -0.52, 2.22), 0.024, 0.020, segs=14, mat_idx=0)
    add_cylinder(bm, (0.84, -0.52, 2.22), (0.84, -0.52, 2.32), 0.028, 0.026, segs=14, mat_idx=1)

    # Draped rear cables (black & red, ref1)
    add_cylinder(bm, (0.62, -0.82, 0.72), (0.82, -0.96, 0.26), 0.016, 0.016, segs=8, mat_idx=5)
    add_cylinder(bm, (0.56, -0.78, 0.66), (0.78, -0.92, 0.22), 0.014, 0.014, segs=8, mat_idx=4)

    finalize_obj(bm, "Pallet_Base", all_mats, parent=root, split_sharp_angle=35.0, auto_box_uv=True, uv_scale=0.50)

    # E. Elevating 2x2 (4-Cell) Launch Pod with GENUINELY OPEN DEEP HOLLOW BORES!
    elev_pivot = make_empty("Launcher_Elev", loc=(0.48, -0.22, 1.08), rot=(math.radians(42.0), 0.0, 0.0), parent=root, size=0.24)
    bm_p = bmesh.new()
    # Main canister shell STOPS at Y = 0.92 m so the front 0.34 m around the 4 open tubes is a perimeter frame + open tubes!
    add_beveled_box(bm_p, (0.0, 0.16, 0.22), (0.64, 1.50, 0.64), bevel=0.016, mat_idx=0)
    # Front outer shroud walls framing the 4 open tubes (Y = 0.90..1.25 m — open in center!)
    add_beveled_box(bm_p, (0.0, 1.075, 0.525), (0.64, 0.35, 0.035), bevel=0.006, mat_idx=0)   # top lip
    add_beveled_box(bm_p, (0.0, 1.075, -0.085), (0.64, 0.35, 0.035), bevel=0.006, mat_idx=0)  # bottom lip
    add_beveled_box(bm_p, (-0.302, 1.075, 0.22), (0.036, 0.35, 0.64), bevel=0.006, mat_idx=0) # port wall
    add_beveled_box(bm_p, (0.302, 1.075, 0.22), (0.036, 0.35, 0.64), bevel=0.006, mat_idx=0)  # stbd wall
    # Diagonal under-pod structural gusset cradle + side avionics housing box (ref1)
    add_beveled_box(bm_p, (0.0, 0.28, -0.14), (0.56, 1.68, 0.08), bevel=0.008, mat_idx=0)
    add_beveled_box(bm_p, (0.37, 0.26, 0.24), (0.14, 0.74, 0.28), bevel=0.010, mat_idx=0)
    # Recessed dark backing bulkhead AT Y = 0.91 m (BEHIND the open tubes, never plugging them!)
    add_beveled_box(bm_p, (0.0, 0.915, 0.22), (0.56, 0.02, 0.56), bevel=0.002, mat_idx=2)

    # 4 GENUINE OPEN DEEP HOLLOW LAUNCH TUBES (Y = 0.91..1.24 m — deep dark circular bores!)
    tube_offsets = [(-0.135, 0.355), (0.135, 0.355), (-0.135, 0.085), (0.135, 0.085)]
    for idx, (tx, tz) in enumerate(tube_offsets):
        add_hollow_tube(bm_p, (tx, 0.91, tz), (tx, 1.24, tz), 0.116, 0.098, segs=24, mat_outer=1, mat_inner=2, cap_back=True)
        add_hollow_tube(bm_p, (tx, -0.62, tz), (tx, -0.57, tz), 0.106, 0.088, segs=16, mat_outer=1, mat_inner=2, cap_back=False)
        make_empty(f"Muzzle_{idx + 1}", loc=(tx, 1.26, tz), parent=elev_pivot, size=0.10)

    finalize_obj(bm_p, "Launch_Pod", all_mats, parent=elev_pivot, split_sharp_angle=35.0, auto_box_uv=True, uv_scale=0.60)

    # Framed Hinged Upper & Lower Blast Doors with perimeter stiffening frame & hinge knuckles (ref1!)
    def build_framed_door(name, loc_pos, rot_x, z_sign):
        bm_d = bmesh.new()
        add_beveled_box(bm_d, (0.0, 0.16, z_sign * 0.012), (0.58, 0.32, 0.018), bevel=0.003, mat_idx=1)
        # Perimeter stiffening rim
        add_beveled_box(bm_d, (0.0, 0.31, z_sign * 0.022), (0.58, 0.025, 0.018), bevel=0.003, mat_idx=1)
        for sx in (-0.28, 0.28):
            add_beveled_box(bm_d, (sx, 0.16, z_sign * 0.022), (0.025, 0.32, 0.018), bevel=0.003, mat_idx=1)
        # Hinge knuckles
        for hx in (-0.18, 0.18):
            add_cylinder(bm_d, (hx - 0.04, 0.0, 0.0), (hx + 0.04, 0.0, 0.0), 0.018, 0.018, segs=12, mat_idx=0)
        finalize_obj(bm_d, name, all_mats, parent=elev_pivot, loc=loc_pos, rot=(math.radians(rot_x), 0, 0),
                     split_sharp_angle=35.0, auto_box_uv=True)

    build_framed_door("Door_Top", (0.0, 1.24, 0.54), 38.0, 1.0)
    build_framed_door("Door_Bottom", (0.0, 1.24, -0.10), -38.0, -1.0)

    make_empty("Radar_Head", loc=(0.84, -1.04, 3.50), parent=root, size=0.20)

    # Far LOD
    bm_far = bmesh.new()
    add_beveled_box(bm_far, (0.0, 0.0, 0.10), (2.06, 2.66, 0.18), bevel=0.0, mat_idx=0)
    add_beveled_box(bm_far, (-0.52, -0.10, 0.80), (0.86, 1.48, 1.08), bevel=0.0, mat_idx=0)
    add_beveled_box(bm_far, (0.48, 0.05, 1.18), (0.64, 1.68, 0.64), bevel=0.0, mat_idx=0, rot_euler=(math.radians(42), 0, 0))
    add_beveled_box(bm_far, (0.84, -1.04, 1.94), (0.14, 0.14, 3.45), bevel=0.0, mat_idx=0)
    add_beveled_box(bm_far, (0.84, -1.04, 3.50), (0.38, 0.38, 0.38), bevel=0.0, mat_idx=3)
    far = finalize_obj(bm_far, "Coyote_Launcher_Ground_Far", all_mats, parent=root, split_sharp_angle=None)

    lod0_tris = sum(sum(max(1, len(p.vertices) - 2) for p in o.data.polygons)
                    for o in bpy.data.objects if o.type == 'MESH' and o.name != "Coyote_Launcher_Ground_Far")
    far_tris = sum(max(1, len(p.vertices) - 2) for p in far.data.polygons)
    print(f"[Coyote Ground Launcher Pass 2] LOD0={lod0_tris} tris, Far={far_tris} tris")
    export_gltf(os.path.join(OUT_DIR, "coyote_launcher_ground.gltf"))

    far.hide_render = True
    scene, cam = setup_studio_render(samples=44)
    # Full uncropped hero shot showing pallet base, corrugated shelter, open 4-cell bores, and KuRFS radar head!
    shoot_cam(scene, cam, (-5.75, 7.25, 3.65), (0.15, -0.20, 1.85), "coyote_3_ground_launcher.png")


# ==============================================================================
# 4. M-LIDS RIwP PORTABLE / JLTV DROP-ON TURRET — PASS 2 (coyote_launcher_jltv.gltf)
# ==============================================================================
def build_coyote_jltv_turret(tex):
    reset_scene()
    m_tan = make_tex_mat("Mat_CoyoteJLTV_Tan", tex["tan_alb"], tex["tan_nrm"], tex["tan_orm"], nrm_strength=0.85)
    m_dark = make_solid_mat("Mat_CoyoteJLTV_DarkSteel", (0.075, 0.080, 0.088), rough=0.42, metal=0.75)
    m_gun = make_solid_mat("Mat_CoyoteJLTV_Gunmetal", (0.12, 0.125, 0.135), rough=0.32, metal=0.86)
    m_cavity = make_solid_mat("Mat_CoyoteJLTV_Cavity", (0.015, 0.016, 0.018), rough=0.92, metal=0.15)
    m_glass = make_solid_mat("Mat_CoyoteJLTV_Optics", (0.02, 0.06, 0.12), rough=0.04, metal=0.18)

    all_mats = [m_tan, m_dark, m_gun, m_cavity, m_glass]
    root = make_empty("Coyote_Launcher_JLTV", size=0.28)

    # A. Low-Profile Bolted Slew Ring (R=0.50 m at Z=0.0 for exact jltv.gltf Roof_Mount snap-fit!)
    bm_base = bmesh.new()
    add_hollow_tube(bm_base, (0, 0, 0.00), (0, 0, 0.065), 0.50, 0.43, segs=36, mat_outer=1, mat_inner=1)
    add_hollow_tube(bm_base, (0, 0, 0.065), (0, 0, 0.085), 0.48, 0.43, segs=36, mat_outer=2, mat_inner=1)
    for k in range(20):
        a = 2.0 * math.pi * k / 20.0
        add_cylinder(bm_base, (0.465 * math.cos(a), 0.465 * math.sin(a), 0.065),
                     (0.465 * math.cos(a), 0.465 * math.sin(a), 0.080), 0.009, 0.009, segs=6, mat_idx=2)
    finalize_obj(bm_base, "Turret_Base", all_mats, parent=root, split_sharp_angle=35.0, auto_box_uv=True)

    # B. Turret_Train: Faceted Low-Profile RIwP Armored Turret Housing + Elevated EO/IR Sensor Stanchion (ref3!)
    turret_train = make_empty("Turret_Train", loc=(0, 0, 0.085), parent=root, size=0.22)
    bm_tr = bmesh.new()
    # Faceted armored turret deck (octagonal-chamfered low-profile RIwP housing, NOT a plain cube!)
    add_beveled_box(bm_tr, (0.0, -0.04, 0.13), (0.82, 0.84, 0.24), bevel=0.045, mat_idx=0)
    add_beveled_box(bm_tr, (0.0, -0.46, 0.17), (0.68, 0.30, 0.22), bevel=0.024, mat_idx=0)  # rear electronics bustle
    # Sloped front glacis cheek armor
    add_beveled_box(bm_tr, (0.0, 0.36, 0.14), (0.62, 0.16, 0.20), bevel=0.015, mat_idx=0, rot_euler=(math.radians(24), 0, 0))
    # Twin side trunnion uprights
    for sx in (-0.34, 0.34):
        add_beveled_box(bm_tr, (sx, 0.05, 0.38), (0.11, 0.30, 0.32), bevel=0.014, mat_idx=0)
        add_cylinder(bm_tr, (sx - 0.07, 0.05, 0.44), (sx + 0.07, 0.05, 0.44), 0.052, 0.052, segs=16, mat_idx=1)

    # Port-side Elevated EO/IR Multi-Spectral Targeting Gimbal (mounted cleanly on its own stanchion — ZERO clipping!)
    add_beveled_box(bm_tr, (-0.42, 0.18, 0.42), (0.14, 0.18, 0.26), bevel=0.010, mat_idx=0)  # vertical riser
    add_beveled_box(bm_tr, (-0.42, 0.18, 0.62), (0.26, 0.28, 0.22), bevel=0.018, mat_idx=0)  # armored gimbal shroud
    add_cylinder(bm_tr, (-0.42, 0.30, 0.62), (-0.42, 0.35, 0.62), 0.078, 0.072, segs=18, mat_idx=1)  # lens barrel
    add_cylinder(bm_tr, (-0.42, 0.35, 0.62), (-0.42, 0.358, 0.62), 0.060, 0.060, segs=18, mat_idx=4)  # sapphire lens
    add_cylinder(bm_tr, (-0.34, 0.31, 0.66), (-0.34, 0.34, 0.66), 0.026, 0.026, segs=12, mat_idx=4)  # laser rangefinder

    # Dual rear whip antennas
    for sx in (-0.26, 0.26):
        add_cylinder(bm_tr, (sx, -0.56, 0.28), (sx, -0.56, 0.35), 0.020, 0.015, segs=10, mat_idx=1)
        add_cylinder(bm_tr, (sx, -0.56, 0.35), (sx, -0.56, 0.96), 0.007, 0.004, segs=8, mat_idx=1)

    finalize_obj(bm_tr, "RIwP_Turret_Hull", all_mats, parent=turret_train, split_sharp_angle=35.0, auto_box_uv=True, uv_scale=0.75)

    # C. Turret_Elev: Complete M230LF 30mm RWS + Starboard 2-Cell Open-Bore Coyote Pod with Angled Shroud!
    turret_elev = make_empty("Turret_Elev", loc=(0.0, 0.05, 0.44), rot=(math.radians(28.0), 0.0, 0.0), parent=turret_train, size=0.20)
    bm_el = bmesh.new()

    # Central steel trunnion crossbar
    add_cylinder(bm_el, (-0.34, 0.0, 0.0), (0.48, 0.0, 0.0), 0.048, 0.048, segs=16, mat_idx=1)

    # 1) Starboard 2-Cell Vertical Coyote Launch Pod (X = +0.46) with GENUINELY OPEN BORES + angled muzzle shroud!
    # Main canister shell stops at Y = 0.68 m so front 0.28 m around the 2 open tubes is a real open shroud!
    add_beveled_box(bm_el, (0.46, 0.02, 0.08), (0.30, 1.34, 0.52), bevel=0.014, mat_idx=0)
    add_beveled_box(bm_el, (0.625, 0.04, 0.08), (0.06, 0.56, 0.24), bevel=0.008, mat_idx=0)  # side electronics box
    # Protruding angled desert-tan muzzle shroud walls (Y = 0.68..0.98 m, ref3_coyote_jltv.jpg!)
    add_beveled_box(bm_el, (0.46, 0.83, 0.325), (0.30, 0.30, 0.028), bevel=0.005, mat_idx=0)   # top shroud
    add_beveled_box(bm_el, (0.46, 0.80, -0.165), (0.30, 0.24, 0.028), bevel=0.005, mat_idx=0)  # bottom shroud
    add_beveled_box(bm_el, (0.322, 0.82, 0.08), (0.026, 0.28, 0.52), bevel=0.005, mat_idx=0)   # inner wall
    add_beveled_box(bm_el, (0.598, 0.82, 0.08), (0.026, 0.28, 0.52), bevel=0.005, mat_idx=0)   # outer wall
    # Recessed dark backing bulkhead BEHIND tubes at Y = 0.68 m
    add_beveled_box(bm_el, (0.46, 0.685, 0.08), (0.25, 0.02, 0.46), bevel=0.002, mat_idx=3)
    # 2 GENUINE OPEN DEEP HOLLOW LAUNCH TUBES!
    for idx, tz in enumerate((0.195, -0.035)):
        add_hollow_tube(bm_el, (0.46, 0.68, tz), (0.46, 0.94, tz), 0.102, 0.086, segs=22, mat_outer=1, mat_inner=3, cap_back=True)
        add_hollow_tube(bm_el, (0.46, -0.68, tz), (0.46, -0.64, tz), 0.094, 0.080, segs=14, mat_outer=1, mat_inner=3, cap_back=False)
        make_empty(f"Muzzle_{idx + 1}", loc=(0.46, 0.96, tz), parent=turret_elev, size=0.10)

    # 2) Complete M230LF 30mm Chain Gun RWS (center-left X = -0.06, full receiver, cradle, ammo box, brake!)
    add_beveled_box(bm_el, (-0.06, 0.06, 0.06), (0.26, 0.78, 0.26), bevel=0.016, mat_idx=0)   # faceted armored receiver
    add_beveled_box(bm_el, (-0.23, 0.02, 0.04), (0.14, 0.46, 0.24), bevel=0.010, mat_idx=0)   # port-side 30mm ammo feed box!
    add_beveled_box(bm_el, (-0.06, -0.02, -0.10), (0.28, 0.54, 0.08), bevel=0.008, mat_idx=1) # lower gun cradle/trunnion
    # Recoil frame & perforated heat-shield barrel jacket
    add_beveled_box(bm_el, (-0.06, 0.56, 0.06), (0.16, 0.34, 0.15), bevel=0.008, mat_idx=1)
    add_cylinder(bm_el, (-0.06, 0.70, 0.06), (-0.06, 1.56, 0.06), 0.034, 0.024, segs=18, mat_idx=2)  # heavy tapered 30mm barrel
    for ry in (0.76, 0.84, 0.92, 1.00):
        add_cylinder(bm_el, (-0.06, ry, 0.06), (-0.06, ry + 0.032, 0.06), 0.044, 0.044, segs=16, mat_idx=1)
    # Slotted 30mm dual-baffle muzzle brake (with open dark bore!)
    add_hollow_tube(bm_el, (-0.06, 1.54, 0.06), (-0.06, 1.72, 0.06), 0.040, 0.020, segs=16, mat_outer=1, mat_inner=3, cap_back=True)
    for by in (1.59, 1.66):
        add_beveled_box(bm_el, (-0.06, by, 0.06), (0.095, 0.024, 0.062), bevel=0.004, mat_idx=1)
    make_empty("Gun_Muzzle", loc=(-0.06, 1.73, 0.06), parent=turret_elev, size=0.10)

    finalize_obj(bm_el, "RIwP_Weapon_Cradle", all_mats, parent=turret_elev, split_sharp_angle=35.0, auto_box_uv=True, uv_scale=0.75)

    # Far LOD
    bm_far = bmesh.new()
    add_cylinder(bm_far, (0, 0, 0), (0, 0, 0.09), 0.50, 0.50, segs=12, mat_idx=1)
    add_beveled_box(bm_far, (0, -0.06, 0.28), (0.82, 0.98, 0.36), bevel=0.0, mat_idx=0)
    add_beveled_box(bm_far, (0.46, 0.18, 0.64), (0.30, 1.55, 0.52), bevel=0.0, mat_idx=0, rot_euler=(math.radians(28), 0, 0))
    add_cylinder(bm_far, (-0.06, 0.25, 0.58), (-0.06, 1.52, 1.28), 0.04, 0.03, segs=8, mat_idx=2)
    far = finalize_obj(bm_far, "Coyote_Launcher_JLTV_Far", all_mats, parent=root, split_sharp_angle=None)

    lod0_tris = sum(sum(max(1, len(p.vertices) - 2) for p in o.data.polygons)
                    for o in bpy.data.objects if o.type == 'MESH' and o.name != "Coyote_Launcher_JLTV_Far")
    far_tris = sum(max(1, len(p.vertices) - 2) for p in far.data.polygons)
    print(f"[Coyote JLTV Turret Pass 2] LOD0={lod0_tris} tris, Far={far_tris} tris")
    export_gltf(os.path.join(OUT_DIR, "coyote_launcher_jltv.gltf"))

    far.hide_render = True
    scene, cam = setup_studio_render(samples=44)
    # Full uncropped front-3/4 hero shot showing slew ring, EO/IR gimbal, 30mm gun brake, open 2-cell pod & whip antennas!
    shoot_cam(scene, cam, (2.65, 3.10, 1.85), (0.08, 0.28, 0.62), "coyote_4_jltv_turret.png")


if __name__ == "__main__":
    tex_paths = generate_coyote_textures()
    build_coyote_block2(tex_paths)
    build_coyote_block3(tex_paths)
    build_coyote_ground_launcher(tex_paths)
    build_coyote_jltv_turret(tex_paths)
    print("[Coyote Pack Pass 2] All 4 glTF assets and studio renders complete!")
