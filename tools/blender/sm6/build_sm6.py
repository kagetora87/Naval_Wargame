r"""RIM-174 SM-6 Standard ERAM missile with detachable Mk 72 Solid Rocket Booster.

Built for Naval Wargame in headless Blender 5.2 (bpy).
Coordinate convention:
  Blender +Y = nose forward, +Z = up, centered near Y = 0
  Nose tip: Y = +3.28 m, Booster TVC nozzle exit: Y = -3.27 m (total length 6.55 m, L/D = 19.1)
  glTF export (export_yup=True) -> Godot -Z forward, +Y up.

Exact 1:1 dimensions:
  Upper stage (SM-6 body): D = 0.343 m (R = 0.1715 m), Y = +3.28 m .. -1.80 m (L = 5.08 m)
  Mk 72 Booster (SM6_Booster): D = 0.533 m (R = 0.2665 m), Y = -1.80 m .. -3.27 m (L = 1.47 m, 2.76 D)
  Tail steering fins wingspan: 1.08 m (R_tip = 0.54 m)
  Dorsal strakes: chord ~1.42 m (leaving ~0.87 m bare MK104 aft gap), span ~0.55 m (half tail fin span)

Named runtime nodes:
  SM6                 root empty
  SM6_Body            upper stage fuselage, continuous tangent-ogive radome, 4 cable raceways,
                      4 dorsal strakes, 4 tail steering fins with root saddles, brushed silver
                      interstage collar, recessed sustainer nozzle
  SM6_Booster         detachable Mk 72 booster stage (casing, ellipsoidal dome, clamp ring,
                      dark steel band, 2 wide beveled fairings with aft pockets, structured dark
                      thermal bulkhead, 4 large gimbaled TVC nozzles)
  Exhaust_Sustainer   empty at (0, -1.80, 0)
  Exhaust_Booster     empty at (0, -3.28, 0), parented to SM6_Booster
  SM6_Far             low-poly far LOD mesh

Usage:
  D:\Blender\blender.exe -b --python "D:\Naval Wargame\tools\blender\sm6\build_sm6.py"
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT_DIR = os.path.join(ROOT, "assets", "weapons", "sm6")
TEX_DIR = os.path.join(OUT_DIR, "textures")
PREVIEW_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\b948ef4d-380a-4f3b-aa6d-251d56f230ac"

os.makedirs(TEX_DIR, exist_ok=True)
os.makedirs(PREVIEW_DIR, exist_ok=True)

# Key Y stations (Blender +Y nose forward, total length = 6.55 m)
Y_NOSE = 3.28
Y_TIP_CAP = 3.07
Y_OGIVE_BASE = 2.56
Y_FWD_BAND_AFT = 2.40
Y_BAY_SPLIT = 1.82
Y_YELLOW_FWD = 1.195
Y_YELLOW_AFT = 1.160   # crisp narrow 35 mm tactical yellow HE stripe
Y_TEL_AFT = 0.880      # matte-satin charcoal telemetry band
Y_STRAKE_AFT = -0.240  # leaves 0.87 m (~2.54 calibers) bare MK104 cylinder gap!
Y_MOT_BAND_FWD = -1.110
Y_MOT_BAND_AFT = -1.200
Y_INTERSTAGE_FWD = -1.670
Y_SEP = -1.800         # upper stage / Mk 72 booster separation plane (L_booster = 1.47 m)
Y_DOME_AFT = -2.140    # generous smooth ellipsoidal dome (-1.86 .. -2.14)
Y_BOOSTER_AFT = -3.240
Y_NOZZLE_EXIT = -3.270

R_BODY = 0.1715        # 0.343 m diameter
R_BOOSTER = 0.2665     # 0.533 m diameter


# ================================================================ Pure-NumPy PBR Texture Generator
def save_png(arr, path, srgb=True):
    """Save float32 (H, W, 3|4) array in [0, 1] as PNG via Blender."""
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


def tileable_noise(h, w, seed, grid_y=16, grid_x=16):
    rng = np.random.default_rng(seed)
    g = rng.random((grid_y, grid_x), dtype=np.float32)
    ys = np.linspace(0, grid_y, h, endpoint=False)
    xs = np.linspace(0, grid_x, w, endpoint=False)
    y0 = np.floor(ys).astype(int) % grid_y
    x0 = np.floor(xs).astype(int) % grid_x
    y1 = (y0 + 1) % grid_y
    x1 = (x0 + 1) % grid_x
    fy = (ys - np.floor(ys))[:, None]
    fx = (xs - np.floor(xs))[None, :]
    fy = fy * fy * (3.0 - 2.0 * fy)
    fx = fx * fx * (3.0 - 2.0 * fx)
    v00 = g[y0[:, None], x0[None, :]]
    v10 = g[y0[:, None], x1[None, :]]
    v01 = g[y1[:, None], x0[None, :]]
    v11 = g[y1[:, None], x1[None, :]]
    return (v00 * (1.0 - fx) + v10 * fx) * (1.0 - fy) + (v01 * (1.0 - fx) + v11 * fx) * fy


def fbm_noise(h, w, seed, octaves=((8, 0.5), (24, 0.3), (72, 0.15), (180, 0.05))):
    acc = np.zeros((h, w), np.float32)
    for idx, (g, wt) in enumerate(octaves):
        acc += wt * tileable_noise(h, w, seed + idx * 17, g, g)
    return acc


def height_to_normal(height, strength=3.0):
    dh_du = np.gradient(height, axis=1) * strength
    dh_dv = -np.gradient(height, axis=0) * strength
    nx = -dh_du
    ny = -dh_dv
    nz = np.ones_like(height)
    inv_len = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    return np.dstack([nx * inv_len * 0.5 + 0.5, ny * inv_len * 0.5 + 0.5, nz * inv_len * 0.5 + 0.5]).astype(np.float32)


def add_seam_u(height, ao, alb, rough, u_grid, u_pos, half_w=0.0009, depth=0.32, dark=0.70):
    d = np.abs(u_grid - u_pos)
    mask = np.clip(1.0 - d / half_w, 0.0, 1.0)
    mask2 = mask * mask
    height -= depth * mask2
    ao *= (1.0 - 0.42 * mask2)
    alb *= (1.0 - (1.0 - dark) * mask2)[..., None]
    rough[:] = np.maximum(rough, 0.72 * mask2 + rough * (1.0 - mask2))


def add_fine_fasteners(height, ao, alb, rough, metal, u_grid, v_grid, u_pos, count=48, r_u=0.00055, r_v=0.0018, raised=False):
    """Crisp, fine aerospace flush fasteners / bolts (never oversized polka dots)."""
    du = (u_grid - u_pos) / r_u
    v_scaled = v_grid * count
    dv = (v_scaled - np.round(v_scaled)) / (r_v * count)
    r2 = du * du + dv * dv
    riv = np.clip(1.0 - r2, 0.0, 1.0)
    ring = np.clip(1.0 - np.abs(np.sqrt(r2 + 1e-6) - 0.85) / 0.30, 0.0, 1.0)
    if raised:
        height += 0.24 * riv - 0.12 * ring
    else:
        height -= 0.18 * riv
    ao *= (1.0 - 0.20 * ring - 0.10 * riv)
    alb *= (1.0 - 0.14 * ring - 0.08 * riv)[..., None]
    rough[:] = rough * (1.0 - 0.4 * riv) + 0.30 * (0.4 * riv)
    metal[:] = np.maximum(metal, 0.50 * riv)


def generate_textures():
    """Generate real 2048x2048 PBR texture sets (albedo, normal, ORM) for SM-6 & Mk 72."""
    N = 2048
    u_1d = np.linspace(0.0, 1.0, N, dtype=np.float32)
    v_1d = np.linspace(1.0, 0.0, N, dtype=np.float32)
    u_grid = np.broadcast_to(u_1d[None, :], (N, N))
    v_grid = np.broadcast_to(v_1d[:, None], (N, N))

    def y_to_u_body(y):
        return (y - Y_SEP) / (Y_NOSE - Y_SEP)

    # ================================================================
    # 1. SM-6 UPPER STAGE BODY (2048x2048)
    # ================================================================
    n_paint = fbm_noise(N, N, seed=101)
    n_micro = tileable_noise(N, N, seed=109, grid_y=256, grid_x=256)
    n_brush = tileable_noise(N, N, seed=115, grid_y=10, grid_x=512)

    alb = np.empty((N, N, 3), np.float32)
    alb[..., 0] = 0.840 + 0.030 * (n_paint - 0.5)
    alb[..., 1] = 0.848 + 0.030 * (n_paint - 0.5)
    alb[..., 2] = 0.838 + 0.028 * (n_paint - 0.5)
    rough = 0.40 + 0.08 * n_paint + 0.02 * n_micro
    metal = np.zeros((N, N), np.float32)
    ao = np.ones((N, N), np.float32)
    height = 0.012 * n_micro + 0.008 * n_paint

    # Subtle tonal separation between off-white fuselage bays
    for y0, y1, tint in [
        (Y_OGIVE_BASE, Y_TIP_CAP, (0.975, 0.980, 0.965)),       # ceramic radome
        (Y_BAY_SPLIT, Y_FWD_BAND_AFT, (1.010, 1.010, 1.005)),   # forward Guidance bay
        (Y_YELLOW_FWD, Y_BAY_SPLIT, (0.978, 0.982, 0.986)),     # aft Ordnance bay
        (Y_MOT_BAND_FWD, Y_TEL_AFT, (1.000, 1.000, 0.996)),     # Mk 104 DTRM motor casing
        (Y_INTERSTAGE_FWD, Y_MOT_BAND_AFT, (0.972, 0.976, 0.982)),  # Steering Control Section
    ]:
        m = (u_grid >= y_to_u_body(y0)) & (u_grid <= y_to_u_body(y1))
        alb[m] *= np.array(tint, np.float32)

    # 1a. Dielectric black tip radome cap (Y >= Y_TIP_CAP) - sleek satin dielectric
    m_tip = u_grid >= y_to_u_body(Y_TIP_CAP)
    alb[m_tip] = np.array([0.032, 0.035, 0.040], np.float32) + 0.006 * (n_paint[m_tip, None] - 0.5)
    rough[m_tip] = 0.24 + 0.04 * n_micro[m_tip]
    metal[m_tip] = 0.04

    # 1b. Forward black band (Y = 2.40 .. 2.56) - realistic military matte/satin (roughness ~0.50-0.56)
    m_fband = (u_grid >= y_to_u_body(Y_FWD_BAND_AFT)) & (u_grid <= y_to_u_body(Y_OGIVE_BASE))
    alb[m_fband] = np.array([0.052, 0.055, 0.060], np.float32) + 0.012 * (n_paint[m_fband, None] - 0.5)
    rough[m_fband] = 0.50 + 0.07 * n_paint[m_fband]

    # 1c. Crisp narrow yellow HE warhead tactical stripe (Y = 1.160 .. 1.195)
    m_yel = (u_grid >= y_to_u_body(Y_YELLOW_AFT)) & (u_grid <= y_to_u_body(Y_YELLOW_FWD))
    alb[m_yel] = np.array([0.84, 0.73, 0.13], np.float32) + 0.025 * (n_paint[m_yel, None] - 0.5)
    rough[m_yel] = 0.42 + 0.05 * n_paint[m_yel]

    # 1d. Dark charcoal/black Power Control & Telemetry band (Y = 0.880 .. 1.160) - matte/satin
    m_tel = (u_grid >= y_to_u_body(Y_TEL_AFT)) & (u_grid <= y_to_u_body(Y_YELLOW_AFT))
    alb[m_tel] = np.array([0.058, 0.061, 0.066], np.float32) + 0.014 * (n_paint[m_tel, None] - 0.5)
    rough[m_tel] = 0.52 + 0.07 * n_paint[m_tel]

    # 1e. Aft brown/dark rocket motor band (Y = -1.20 .. -1.11) - matte/satin dark brown
    m_mot = (u_grid >= y_to_u_body(Y_MOT_BAND_AFT)) & (u_grid <= y_to_u_body(Y_MOT_BAND_FWD))
    alb[m_mot] = np.array([0.16, 0.098, 0.062], np.float32) + 0.016 * (n_paint[m_mot, None] - 0.5)
    rough[m_mot] = 0.48 + 0.06 * n_paint[m_mot]

    # 1f. Bright brushed silver metallic interstage collar (Y = -1.80 .. -1.67)
    m_col = u_grid <= y_to_u_body(Y_INTERSTAGE_FWD)
    brush_val = 0.82 + 0.08 * (n_brush - 0.5) + 0.03 * (n_paint - 0.5)
    alb[m_col, 0] = brush_val[m_col] * 0.97
    alb[m_col, 1] = brush_val[m_col] * 0.99
    alb[m_col, 2] = brush_val[m_col] * 1.02
    rough[m_col] = 0.19 + 0.08 * n_brush[m_col]
    metal[m_col] = 0.95
    height[m_col] += 0.035 * (n_brush[m_col] - 0.5)

    # Crisp circumferential panel seam grooves
    for y_seam, hw, dp in [
        (Y_TIP_CAP, 0.0007, 0.20),
        (Y_OGIVE_BASE, 0.0010, 0.34),
        (Y_FWD_BAND_AFT, 0.0010, 0.34),
        (Y_BAY_SPLIT, 0.0011, 0.36),
        (Y_YELLOW_FWD, 0.0009, 0.28),
        (Y_YELLOW_AFT, 0.0008, 0.22),
        (Y_TEL_AFT, 0.0011, 0.36),
        (0.25, 0.0008, 0.22),
        (-0.55, 0.0008, 0.22),
        (Y_MOT_BAND_FWD, 0.0009, 0.26),
        (Y_MOT_BAND_AFT, 0.0011, 0.34),
        (Y_INTERSTAGE_FWD, 0.0012, 0.40),
        (-1.735, 0.0008, 0.20),
    ]:
        add_seam_u(height, ao, alb, rough, u_grid, y_to_u_body(y_seam), half_w=hw, depth=dp)

    # Fine aerospace flush fasteners along major joints & interstage bolt ring
    for y_riv, cnt, raised in [
        (Y_OGIVE_BASE + 0.025, 48, False),
        (Y_FWD_BAND_AFT - 0.025, 44, False),
        (Y_BAY_SPLIT + 0.022, 44, False),
        (Y_BAY_SPLIT - 0.022, 44, False),
        (Y_YELLOW_FWD + 0.022, 44, False),
        (Y_TEL_AFT - 0.022, 44, False),
        (Y_MOT_BAND_AFT - 0.022, 44, False),
        (Y_INTERSTAGE_FWD + 0.022, 44, False),
        (-1.702, 36, True),   # bright interstage forward bolt ring
        (-1.768, 36, True),   # bright interstage aft bolt ring
    ]:
        add_fine_fasteners(height, ao, alb, rough, metal, u_grid, v_grid, y_to_u_body(y_riv), count=cnt, raised=raised)

    # Actuator access panel seams in Steering Control Section (-1.62 .. -1.24)
    for v_fin in (0.125, 0.375, 0.625, 0.875):
        u0, u1 = y_to_u_body(-1.58), y_to_u_body(-1.26)
        v0, v1 = v_fin - 0.032, v_fin + 0.032
        in_u = (u_grid >= u0) & (u_grid <= u1)
        in_v = (v_grid >= v0) & (v_grid <= v1)
        edge_u = ((np.abs(u_grid - u0) < 0.0008) | (np.abs(u_grid - u1) < 0.0008)) & in_v
        edge_v = ((np.abs(v_grid - v0) < 0.0012) | (np.abs(v_grid - v1) < 0.0012)) & in_u
        border = edge_u | edge_v
        height[border] -= 0.16
        alb[border] *= 0.80
        ao[border] *= 0.84

    # Subtle dark technical stencils on port/starboard sides
    for v_st in (0.125, 0.625):
        for u_s, u_e in [(y_to_u_body(1.98), y_to_u_body(2.18)), (y_to_u_body(-0.68), y_to_u_body(-0.46))]:
            m_st = (u_grid >= u_s) & (u_grid <= u_e) & (np.abs(v_grid - v_st) < 0.005)
            dash = (np.sin(u_grid * 950.0) > 0.2) & (np.sin(v_grid * 650.0) > -0.2)
            alb[m_st & dash] *= 0.45

    alb_out = alb * (0.88 + 0.12 * ao)[..., None]
    norm = height_to_normal(height, strength=4.0)
    orm = np.dstack([ao, np.clip(rough, 0.05, 0.98), np.clip(metal, 0.0, 1.0)])

    save_png(alb_out, os.path.join(TEX_DIR, "sm6_body_albedo.png"), srgb=True)
    save_png(norm, os.path.join(TEX_DIR, "sm6_body_normal.png"), srgb=False)
    save_png(orm, os.path.join(TEX_DIR, "sm6_body_orm.png"), srgb=False)

    # ================================================================
    # 2. MK 72 BOOSTER CASING (2048x2048)
    # ================================================================
    def y_to_u_boost(y):
        return (y - Y_NOZZLE_EXIT) / (Y_SEP - Y_NOZZLE_EXIT)

    nb = fbm_noise(N, N, seed=202)
    nb_micro = tileable_noise(N, N, seed=211, grid_y=256, grid_x=256)

    # Warmer cream/off-white Mk 72 booster paint (distinct tonal separation from upper stage!)
    balb = np.empty((N, N, 3), np.float32)
    balb[..., 0] = 0.835 + 0.036 * (nb - 0.5)
    balb[..., 1] = 0.810 + 0.034 * (nb - 0.5)
    balb[..., 2] = 0.748 + 0.032 * (nb - 0.5)
    brough = 0.44 + 0.08 * nb + 0.02 * nb_micro
    bmetal = np.full((N, N), 0.04, np.float32)
    bao = np.ones((N, N), np.float32)
    bheight = 0.015 * nb_micro + 0.010 * nb

    # Dark matte-steel forward clamp ring on dome (-1.86 .. -1.80)
    m_bclamp = u_grid >= y_to_u_boost(-1.865)
    balb[m_bclamp] = np.array([0.075, 0.080, 0.088], np.float32) + 0.016 * (nb[m_bclamp, None] - 0.5)
    brough[m_bclamp] = 0.48 + 0.07 * nb[m_bclamp]
    bmetal[m_bclamp] = 0.72

    # Circumferential dark steel/brown band (-2.58 .. -2.50) - military satin/matte
    m_bband = (u_grid >= y_to_u_boost(-2.58)) & (u_grid <= y_to_u_boost(-2.50))
    balb[m_bband] = np.array([0.085, 0.074, 0.066], np.float32) + 0.015 * (nb[m_bband, None] - 0.5)
    brough[m_bband] = 0.50 + 0.07 * nb[m_bband]
    bmetal[m_bband] = 0.42

    # Aft reinforced dark steel skirt rim (-3.27 .. -3.14) - military matte/satin
    m_baft = u_grid <= y_to_u_boost(-3.14)
    balb[m_baft] = np.array([0.070, 0.074, 0.082], np.float32) + 0.016 * (nb[m_baft, None] - 0.5)
    brough[m_baft] = 0.50 + 0.07 * nb[m_baft]
    bmetal[m_baft] = 0.65

    # Subtle soot darkening near aft lip
    soot = np.clip(1.0 - (u_grid / max(y_to_u_boost(-3.08), 1e-4)), 0.0, 1.0)
    balb *= (1.0 - 0.22 * soot * soot)[..., None]

    # Crisp circumferential weld seams & subtle fine fasteners (no polka dots!)
    for y_s, hw, dp in [
        (-1.865, 0.0018, 0.36),
        (Y_DOME_AFT, 0.0015, 0.26),
        (-2.50, 0.0016, 0.32),
        (-2.58, 0.0016, 0.32),
        (-3.14, 0.0018, 0.36),
    ]:
        add_seam_u(bheight, bao, balb, brough, u_grid, y_to_u_boost(y_s), half_w=hw, depth=dp)

    for y_r, cnt, raised in [
        (-1.832, 40, True),
        (-2.165, 56, False),
        (-2.480, 56, False),
        (-2.600, 56, False),
        (-3.120, 56, False),
        (-3.175, 44, True),
    ]:
        add_fine_fasteners(bheight, bao, balb, brough, bmetal, u_grid, v_grid, y_to_u_boost(y_r), count=cnt, r_u=0.00085, r_v=0.0016, raised=raised)

    balb_out = balb * (0.88 + 0.12 * bao)[..., None]
    bnorm = height_to_normal(bheight, strength=4.2)
    borm = np.dstack([bao, np.clip(brough, 0.05, 0.98), np.clip(bmetal, 0.0, 1.0)])

    save_png(balb_out, os.path.join(TEX_DIR, "sm6_booster_albedo.png"), srgb=True)
    save_png(bnorm, os.path.join(TEX_DIR, "sm6_booster_normal.png"), srgb=False)
    save_png(borm, os.path.join(TEX_DIR, "sm6_booster_orm.png"), srgb=False)

    # ================================================================
    # 3. AEROSURFACES (STRAKES, TAIL FINS, FAIRINGS) (2048x2048)
    # ================================================================
    nf = fbm_noise(N, N, seed=303)
    nf_micro = tileable_noise(N, N, seed=313, grid_y=256, grid_x=256)
    # Distinct slightly cooler light-gray so strakes & fins separate cleanly from off-white body
    falb = np.empty((N, N, 3), np.float32)
    falb[..., 0] = 0.740 + 0.032 * (nf - 0.5)
    falb[..., 1] = 0.755 + 0.032 * (nf - 0.5)
    falb[..., 2] = 0.770 + 0.030 * (nf - 0.5)
    frough = 0.42 + 0.08 * nf + 0.02 * nf_micro
    fmetal = np.full((N, N), 0.16, np.float32)
    fao = np.ones((N, N), np.float32)
    fheight = 0.012 * nf_micro + 0.008 * nf

    # Subtle metallic leading-edge wear (U near 1.0)
    le_wear = np.clip((u_grid - 0.88) / 0.12, 0.0, 1.0)
    falb = falb * (1.0 - 0.16 * le_wear[..., None]) + np.array([0.62, 0.64, 0.67], np.float32) * (0.16 * le_wear[..., None])
    fmetal = np.maximum(fmetal, 0.55 * le_wear)
    frough = frough * (1.0 - 0.30 * le_wear) + 0.26 * (0.30 * le_wear)

    # Subtle structural panel seams & tiny fasteners
    for pos in (0.30, 0.68):
        add_seam_u(fheight, fao, falb, frough, u_grid, pos, half_w=0.0010, depth=0.18, dark=0.82)
    for pos in (0.14, 0.52):
        add_seam_u(fheight, fao, falb, frough, v_grid, pos, half_w=0.0010, depth=0.18, dark=0.82)
    add_fine_fasteners(fheight, fao, falb, frough, fmetal, u_grid, v_grid, 0.32, count=32, r_u=0.0008, r_v=0.0022)
    add_fine_fasteners(fheight, fao, falb, frough, fmetal, u_grid, v_grid, 0.66, count=32, r_u=0.0008, r_v=0.0022)

    falb_out = falb * (0.90 + 0.10 * fao)[..., None]
    fnorm = height_to_normal(fheight, strength=3.4)
    form = np.dstack([fao, np.clip(frough, 0.05, 0.98), np.clip(fmetal, 0.0, 1.0)])

    save_png(falb_out, os.path.join(TEX_DIR, "sm6_fin_albedo.png"), srgb=True)
    save_png(fnorm, os.path.join(TEX_DIR, "sm6_fin_normal.png"), srgb=False)
    save_png(form, os.path.join(TEX_DIR, "sm6_fin_orm.png"), srgb=False)


# ================================================================ Material Builder
def make_pbr_mat(name, alb_path=None, norm_path=None, orm_path=None, base_color=(0.5, 0.5, 0.5), rough=0.45, metal=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = nt.nodes["Principled BSDF"]

    if alb_path:
        t_alb = nt.nodes.new("ShaderNodeTexImage")
        t_alb.image = bpy.data.images.load(alb_path)
        t_alb.image.colorspace_settings.name = "sRGB"
        nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])
    else:
        bsdf.inputs["Base Color"].default_value = (*base_color, 1.0)

    if orm_path:
        t_orm = nt.nodes.new("ShaderNodeTexImage")
        t_orm.image = bpy.data.images.load(orm_path)
        t_orm.image.colorspace_settings.name = "Non-Color"
        sep = nt.nodes.new("ShaderNodeSeparateColor")
        nt.links.new(t_orm.outputs["Color"], sep.inputs["Color"])
        nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
        nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])
    else:
        bsdf.inputs["Roughness"].default_value = rough
        bsdf.inputs["Metallic"].default_value = metal

    if norm_path:
        t_nrm = nt.nodes.new("ShaderNodeTexImage")
        t_nrm.image = bpy.data.images.load(norm_path)
        t_nrm.image.colorspace_settings.name = "Non-Color"
        nrm = nt.nodes.new("ShaderNodeNormalMap")
        nrm.inputs["Strength"].default_value = 1.0
        nt.links.new(t_nrm.outputs["Color"], nrm.inputs["Color"])
        nt.links.new(nrm.outputs["Normal"], bsdf.inputs["Normal"])

    return m


# ================================================================ Geometry Helpers
def add_loft_y(bm, uvl, profile, seg=64, u_range=None, mat_idx=0, cap_start=False, cap_end=False, smooth=True, center_xz=(0.0, 0.0)):
    cx, cz = center_xz
    if u_range is None:
        ys = [p[0] for p in profile]
        u_min, u_max = min(ys), max(ys)
    else:
        u_min, u_max = u_range
    u_span = max(abs(u_max - u_min), 1e-6)

    rings = []
    ring_u = []
    for y, r in profile:
        u_val = (y - u_min) / u_span
        if r <= 1e-5:
            rings.append([bm.verts.new((cx, y, cz))])
        else:
            ring = []
            for k in range(seg):
                a = 2.0 * math.pi * k / seg
                ring.append(bm.verts.new((cx + r * math.cos(a), y, cz + r * math.sin(a))))
            rings.append(ring)
        ring_u.append(u_val)

    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        u0, u1 = ring_u[i], ring_u[i + 1]
        if len(r0) == 1 and len(r1) > 1:
            for k in range(seg):
                kn = (k + 1) % seg
                f = bm.faces.new((r0[0], r1[kn], r1[k]))
                f.material_index = mat_idx
                f.smooth = smooth
                for lp, uv in zip(f.loops, ((u0, (k + 0.5) / seg), (u1, (k + 1) / seg), (u1, k / seg))):
                    lp[uvl].uv = uv
        elif len(r1) == 1 and len(r0) > 1:
            for k in range(seg):
                kn = (k + 1) % seg
                f = bm.faces.new((r0[k], r0[kn], r1[0]))
                f.material_index = mat_idx
                f.smooth = smooth
                for lp, uv in zip(f.loops, ((u0, k / seg), (u0, (k + 1) / seg), (u1, (k + 0.5) / seg))):
                    lp[uvl].uv = uv
        elif len(r0) > 1 and len(r1) > 1:
            for k in range(seg):
                kn = (k + 1) % seg
                f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
                f.material_index = mat_idx
                f.smooth = smooth
                for lp, uv in zip(f.loops, ((u0, k / seg), (u0, (k + 1) / seg), (u1, (k + 1) / seg), (u1, k / seg))):
                    lp[uvl].uv = uv

    if cap_start and len(rings[0]) > 1:
        f = bm.faces.new(list(reversed(rings[0])))
        f.material_index = mat_idx
        f.smooth = False
        for lp in f.loops:
            lp[uvl].uv = (ring_u[0], 0.5)
    if cap_end and len(rings[-1]) > 1:
        f = bm.faces.new(rings[-1])
        f.material_index = mat_idx
        f.smooth = False
        for lp in f.loops:
            lp[uvl].uv = (ring_u[-1], 0.5)


def add_beveled_airfoil_fin(bm, uvl, sections, angle_rad, mat_idx=0):
    """Crisp supersonic double-wedge / beveled hexagonal airfoil fin radiating at angle_rad."""
    ca, sa = math.cos(angle_rad), math.sin(angle_rad)

    def pt(r, y, t):
        return (ca * r - sa * t, y, sa * r + ca * t)

    rings = []
    span_u = []
    r_min, r_max = sections[0][0], sections[-1][0]
    for r, y_te, y_le, ht, f_le, f_te, eht in sections:
        chord = y_le - y_te
        y_b_te = y_te + chord * f_te
        y_b_le = y_le - chord * f_le
        pts = [
            (r, y_te, -eht),
            (r, y_b_te, -ht),
            (r, y_b_le, -ht),
            (r, y_le, -eht),
            (r, y_le, +eht),
            (r, y_b_le, +ht),
            (r, y_b_te, +ht),
            (r, y_te, +eht),
        ]
        rings.append([bm.verts.new(pt(*p)) for p in pts])
        span_u.append((r - r_min) / max(r_max - r_min, 1e-6))

    u_chord = [0.0, 0.25, 0.75, 1.0, 1.0, 0.75, 0.25, 0.0]
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        v0, v1 = span_u[i], span_u[i + 1]
        for k in range(8):
            kn = (k + 1) % 8
            f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
            f.material_index = mat_idx
            f.smooth = False
            for lp, uv in zip(f.loops, ((u_chord[k], v0), (u_chord[kn], v0), (u_chord[kn], v1), (u_chord[k], v1))):
                lp[uvl].uv = uv

    tip = rings[-1]
    for q in ((0, 1, 6, 7), (1, 2, 5, 6), (2, 3, 4, 5)):
        f = bm.faces.new([tip[idx] for idx in q])
        f.material_index = mat_idx
        f.smooth = False
        for lp in f.loops:
            lp[uvl].uv = (0.5, 0.98)


def add_raceway_strip(bm, uvl, y_stations, angle_rad, mat_top=1, mat_side=4):
    """Beveled trapezoidal longitudinal conduit/fairing conforming to a body radius curve."""
    ca, sa = math.cos(angle_rad), math.sin(angle_rad)

    def pt(r, y, t):
        return (ca * r - sa * t, y, sa * r + ca * t)

    rings = []
    y0, y1 = y_stations[0][0], y_stations[-1][0]
    y_span = max(abs(y1 - y0), 1e-6)
    u_vals = []
    for y, rb, wb, wt, hp in y_stations:
        pts = [
            (rb - 0.004, y, -wb),
            (rb + hp, y, -wt),
            (rb + hp, y, +wt),
            (rb - 0.004, y, +wb),
        ]
        rings.append([bm.verts.new(pt(*p)) for p in pts])
        u_vals.append((y - y0) / y_span)

    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        u0, u1 = u_vals[i], u_vals[i + 1]
        for k in range(3):
            f = bm.faces.new((r0[k], r0[k + 1], r1[k + 1], r1[k]))
            f.material_index = mat_top if k == 1 else mat_side
            f.smooth = False
            for lp, uv in zip(f.loops, ((u0, k / 3.0), (u0, (k + 1) / 3.0), (u1, (k + 1) / 3.0), (u1, k / 3.0))):
                lp[uvl].uv = uv

    for f in (bm.faces.new(list(reversed(rings[0]))), bm.faces.new(rings[-1])):
        f.material_index = mat_side
        f.smooth = False
        for lp in f.loops:
            lp[uvl].uv = (0.5, 0.5)


def add_box_oriented(bm, uvl, center, size, angle_rad=0.0, mat_idx=0):
    """Add an oriented rectangular box (rotated around Y axis by angle_rad)."""
    res = bmesh.ops.create_cube(bm, size=1.0)
    verts = res["verts"]
    rot = Matrix.Rotation(angle_rad, 4, "Y")
    scale = Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    xf = Matrix.Translation(center) @ rot @ scale
    bmesh.ops.transform(bm, matrix=xf, verts=verts)
    vset = set(verts)
    for f in bm.faces:
        if all(v in vset for v in f.verts):
            f.material_index = mat_idx
            f.smooth = False
            for lp in f.loops:
                lp[uvl].uv = (0.5, 0.5)


def make_obj(name, bm, mats, parent=None, loc=(0, 0, 0)):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for m in mats:
        me.materials.append(m)
    obj = bpy.data.objects.new(name, me)
    obj.location = loc
    bpy.context.scene.collection.objects.link(obj)
    if parent:
        obj.parent = parent
    return obj


def make_empty(name, parent=None, loc=(0, 0, 0)):
    emp = bpy.data.objects.new(name, None)
    emp.empty_display_type = "PLAIN_AXES"
    emp.empty_display_size = 0.15
    emp.location = loc
    bpy.context.scene.collection.objects.link(emp)
    if parent:
        emp.parent = parent
    return emp


# ================================================================ Build SM-6 + Mk 72 Booster
def build_sm6():
    m_body = make_pbr_mat(
        "SM6_Body_PBR",
        os.path.join(TEX_DIR, "sm6_body_albedo.png"),
        os.path.join(TEX_DIR, "sm6_body_normal.png"),
        os.path.join(TEX_DIR, "sm6_body_orm.png"),
    )
    m_boost = make_pbr_mat(
        "SM6_Booster_PBR",
        os.path.join(TEX_DIR, "sm6_booster_albedo.png"),
        os.path.join(TEX_DIR, "sm6_booster_normal.png"),
        os.path.join(TEX_DIR, "sm6_booster_orm.png"),
    )
    m_fin = make_pbr_mat(
        "SM6_Fin_PBR",
        os.path.join(TEX_DIR, "sm6_fin_albedo.png"),
        os.path.join(TEX_DIR, "sm6_fin_normal.png"),
        os.path.join(TEX_DIR, "sm6_fin_orm.png"),
    )
    # Carbon-phenolic ablative nozzle bell + deep matte-black throat + dark thermal bulkhead
    m_nozzle = make_pbr_mat("SM6_Nozzle_Carbon", base_color=(0.058, 0.062, 0.068), rough=0.44, metal=0.42)
    m_throat = make_pbr_mat("SM6_Nozzle_Throat", base_color=(0.012, 0.012, 0.014), rough=0.92, metal=0.05)
    m_dark_trim = make_pbr_mat("SM6_Dark_Trim", base_color=(0.050, 0.054, 0.060), rough=0.56, metal=0.28)
    m_bulkhead = make_pbr_mat("SM6_Thermal_Bulkhead", base_color=(0.038, 0.040, 0.044), rough=0.74, metal=0.22)

    root = make_empty("SM6")

    # ================================================================
    # 1. UPPER STAGE BODY (SM6_Body)
    # ================================================================
    bm_u = bmesh.new()
    uv_u = bm_u.loops.layers.uv.new("UVMap")

    # Exact C1-continuous spherically blunted tangent ogive:
    # Base at Y_OGIVE_BASE = 2.56 (R = 0.1715), apex at Y_NOSE = 3.28 (L = 0.72 m), nose tip radius r_n = 0.010 m
    L_og = Y_NOSE - Y_OGIVE_BASE
    r_n = 0.010
    # Ogive arc radius rho tangent to cylinder at x=0 and tangent to spherical cap of radius r_n at apex x=L_og:
    # Center of ogive arc is at (x=0, r = R_BODY - rho).
    # Distance from (0, R_BODY - rho) to sphere center (L_og - r_n, 0) equals (rho - r_n):
    # (L_og - r_n)^2 + (rho - R_BODY)^2 = (rho - r_n)^2
    rho = ((L_og - r_n) ** 2 + R_BODY ** 2 - r_n ** 2) / (2.0 * (R_BODY - r_n))
    # Tangent point between ogive arc and spherical nose cap:
    x_tan = (L_og - r_n) * rho / (rho - r_n)
    # Wait: by similar triangles, tangent point is along line from (0, R_BODY - rho) to (L_og - r_n, 0)
    dx_c = L_og - r_n
    dr_c = rho - R_BODY
    d_cc = math.hypot(dx_c, dr_c)  # == rho - r_n
    x_t = dx_c * (rho / d_cc)
    r_t = (R_BODY - rho) + dr_c * (rho / d_cc)  # Wait: sphere center is at r=0, so tangent r = r_n * (dr_c / d_cc)
    x_t = (L_og - r_n) + r_n * (dx_c / d_cc)
    r_t = r_n * (dr_c / d_cc)

    body_profile = [
        # Brushed silver metallic interstage collar seating flush onto Mk 72 clamp ring (no gap!)
        (Y_SEP, R_BODY * 0.995),
        (Y_SEP + 0.008, R_BODY * 1.006),
        (Y_INTERSTAGE_FWD - 0.006, R_BODY * 1.006),
        (Y_INTERSTAGE_FWD, R_BODY * 0.996),
        (Y_INTERSTAGE_FWD + 0.005, R_BODY),
        # Main cylindrical fuselage bays
        (Y_MOT_BAND_AFT, R_BODY),
        (Y_MOT_BAND_FWD, R_BODY),
        (-0.55, R_BODY),
        (Y_STRAKE_AFT, R_BODY),
        (0.25, R_BODY),
        (Y_TEL_AFT, R_BODY),
        (Y_YELLOW_AFT, R_BODY),
        (Y_YELLOW_FWD, R_BODY),
        (Y_BAY_SPLIT, R_BODY),
        (Y_FWD_BAND_AFT, R_BODY),
        (Y_OGIVE_BASE, R_BODY),
    ]

    # 30 smooth rings along exact tangent ogive from x=0 to x=x_t
    n_og = 30
    for i in range(1, n_og + 1):
        x = x_t * (i / n_og)
        r = math.sqrt(max(rho ** 2 - x ** 2, 0.0)) + R_BODY - rho
        body_profile.append((Y_OGIVE_BASE + x, r))

    # 8 smooth rings along C1-tangent spherical nose cap from tangent angle to apex (0)
    alpha_t = math.atan2(r_t, x_t - (L_og - r_n))
    n_cap = 8
    for i in range(1, n_cap + 1):
        a = alpha_t * (1.0 - i / n_cap)
        x = (L_og - r_n) + r_n * math.cos(a)
        r = r_n * math.sin(a)
        body_profile.append((Y_OGIVE_BASE + x, max(r, 0.0)))

    add_loft_y(bm_u, uv_u, body_profile, seg=64, u_range=(Y_SEP, Y_NOSE), mat_idx=0, cap_start=False, cap_end=False)

    # Recessed Mk 104 DTRM Sustainer Nozzle inside aft end of upper stage (visible after booster sep!)
    sust_profile = [
        (Y_SEP, R_BODY * 0.995),
        (Y_SEP + 0.03, R_BODY * 0.72),
        (Y_SEP + 0.02, R_BODY * 0.64),
        (Y_SEP + 0.002, R_BODY * 0.56),
        (Y_SEP + 0.010, R_BODY * 0.52),
        (Y_SEP + 0.14, R_BODY * 0.30),
    ]
    add_loft_y(bm_u, uv_u, sust_profile, seg=36, mat_idx=2, cap_end=True)

    # 4 Continuous longitudinal cable raceway conduits (0, 90, 180, 270 deg):
    # Run cleanly forward from strake LE to forward black band (Y=2.40),
    # AND cleanly aft from strake TE across bare MK104 tube to interstage collar (Y=-1.67)!
    for deg in (0, 90, 180, 270):
        ang = math.radians(deg)
        # Forward conduit (Ordnance + Guidance bays)
        fwd_race = [
            (Y_YELLOW_AFT, R_BODY, 0.013, 0.008, 0.009),
            (Y_BAY_SPLIT,  R_BODY, 0.013, 0.008, 0.009),
            (Y_FWD_BAND_AFT - 0.05, R_BODY, 0.012, 0.007, 0.0085),
            (Y_FWD_BAND_AFT, R_BODY, 0.008, 0.004, 0.002),
        ]
        add_raceway_strip(bm_u, uv_u, fwd_race, ang, mat_top=1, mat_side=4)

        # Aft conduit (bare MK104 cylinder + aft brown band -> interstage)
        aft_race = [
            (Y_INTERSTAGE_FWD, R_BODY, 0.009, 0.005, 0.002),
            (Y_INTERSTAGE_FWD + 0.04, R_BODY, 0.012, 0.007, 0.008),
            (Y_MOT_BAND_FWD, R_BODY, 0.013, 0.008, 0.0085),
            (Y_STRAKE_AFT + 0.02, R_BODY, 0.013, 0.008, 0.009),
        ]
        add_raceway_strip(bm_u, uv_u, aft_race, ang, mat_top=1, mat_side=4)

    # 4 Cruciform low-aspect-ratio beveled dorsal strakes (clean light-gray m_fin, ZERO paint bleed!)
    # Root chord = 1.40 m (Y = -0.24 .. +1.16), leaving ~0.87 m bare MK104 aft gap!
    # Span = 0.55 m (R_tip = 0.275 m, roughly half the 1.08 m tail fin span!)
    for deg in (0, 90, 180, 270):
        ang = math.radians(deg)
        strake_sections = [
            # (r_span, y_te, y_le, half_thick, le_bev_frac, te_bev_frac, edge_ht)
            (R_BODY - 0.008, Y_STRAKE_AFT,        Y_YELLOW_AFT, 0.0135, 0.10, 0.10, 0.0020),
            (R_BODY + 0.008, Y_STRAKE_AFT + 0.02, Y_YELLOW_AFT - 0.02, 0.0110, 0.10, 0.10, 0.0018),
            (0.258,          Y_STRAKE_AFT + 0.26, 0.86,         0.0072, 0.12, 0.12, 0.0016),
            (0.275,          Y_STRAKE_AFT + 0.28, 0.84,         0.0020, 0.14, 0.14, 0.0010),
        ]
        add_beveled_airfoil_fin(bm_u, uv_u, strake_sections, ang, mat_idx=1)

    # 4 Cruciform swept clipped-delta tail steering fins (wingspan = 1.08 m -> R_tip = 0.54 m)
    # Plus raised fin root fairings/saddles hugging the Steering Control Section!
    for deg in (0, 90, 180, 270):
        ang = math.radians(deg)
        # Raised beveled root saddle fairing hugging the cylinder around the fin pivot
        saddle_stations = [
            (-1.645, R_BODY, 0.012, 0.006, 0.003),
            (-1.600, R_BODY, 0.026, 0.016, 0.015),
            (-1.280, R_BODY, 0.026, 0.016, 0.015),
            (-1.225, R_BODY, 0.012, 0.006, 0.003),
        ]
        add_raceway_strip(bm_u, uv_u, saddle_stations, ang, mat_top=1, mat_side=1)

        # Crisp double-wedge diamond supersonic airfoil fin (1.08 m total span!)
        fin_sections = [
            (R_BODY - 0.005, -1.630, -1.240, 0.0130, 0.42, 0.45, 0.0016),
            (R_BODY + 0.022, -1.632, -1.258, 0.0115, 0.42, 0.45, 0.0015),
            (0.525,          -1.648, -1.472, 0.0054, 0.40, 0.45, 0.0012),
            (0.540,          -1.650, -1.480, 0.0018, 0.40, 0.45, 0.0010),
        ]
        add_beveled_airfoil_fin(bm_u, uv_u, fin_sections, ang, mat_idx=1)

    make_obj(
        "SM6_Body",
        bm_u,
        [m_body, m_fin, m_nozzle, m_throat, m_dark_trim],
        parent=root,
    )

    # ================================================================
    # 2. MK 72 SOLID ROCKET BOOSTER (SM6_Booster - detachable child!)
    # ================================================================
    bm_b = bmesh.new()
    uv_b = bm_b.loops.layers.uv.new("UVMap")

    # Outer booster casing: aft skirt -> cylinder with raised band -> generous ellipsoidal dome -> clamp ring
    booster_profile = [
        (-3.235, R_BOOSTER * 0.90),
        (-3.245, R_BOOSTER * 0.948),
        (-3.235, R_BOOSTER * 0.988),
        (-3.200, R_BOOSTER),
        (-3.140, R_BOOSTER),
        # Raised circumferential dark steel band (-2.58 .. -2.50)
        (-2.585, R_BOOSTER),
        (-2.578, R_BOOSTER + 0.0022),
        (-2.502, R_BOOSTER + 0.0022),
        (-2.495, R_BOOSTER),
        (Y_DOME_AFT, R_BOOSTER),
    ]

    # Generous smooth ellipsoidal pressure-vessel forward dome (-2.14 -> -1.865, R = 0.2665 -> 0.184)
    n_dome = 22
    y_d0, y_d1 = Y_DOME_AFT, -1.865
    r_d0, r_d1 = R_BOOSTER, 0.182
    for i in range(1, n_dome + 1):
        th = (math.pi * 0.5) * (i / n_dome)
        # True ellipsoid shoulder with smooth C1 tangent to cylinder at y_d0
        y_v = y_d0 + (y_d1 - y_d0) * math.sin(th)
        r_v = r_d1 + (r_d0 - r_d1) * math.cos(th)
        booster_profile.append((y_v, r_v))

    # Dark forward clamp ring seating cleanly onto brushed silver interstage collar at Y_SEP = -1.80
    booster_profile.extend([
        (-1.855, 0.184),
        (-1.812, 0.182),
        (Y_SEP - 0.001, R_BODY * 0.995),
        (Y_SEP - 0.001, 0.0),
    ])

    add_loft_y(bm_b, uv_b, booster_profile, seg=64, u_range=(Y_NOZZLE_EXIT, Y_SEP), mat_idx=0, cap_start=False, cap_end=False)

    # Dark structured thermal aft bulkhead & inner skirt wall (NO bright silver empty bowl!)
    aft_bulkhead = [
        (-3.135, 0.0),
        (-3.135, R_BOOSTER * 0.88),
        (-3.235, R_BOOSTER * 0.90),
    ]
    add_loft_y(bm_b, uv_b, aft_bulkhead, seg=64, mat_idx=5, cap_start=False, cap_end=False)

    # Central dark structural cruciform thermal rib & hub inside aft bulkhead (between the 4 TVC nozzles)
    add_loft_y(bm_b, uv_b, [(-3.135, 0.052), (-3.162, 0.044), (-3.162, 0.0)], seg=24, mat_idx=4)
    add_box_oriented(bm_b, uv_b, (0.0, -3.148, 0.0), (0.44, 0.026, 0.022), 0.0, mat_idx=4)
    add_box_oriented(bm_b, uv_b, (0.0, -3.148, 0.0), (0.022, 0.026, 0.44), 0.0, mat_idx=4)

    # 2 Wider, solid, low-profile beveled dorsal/ventral booster fairings (+Z=90, -Z=270 deg)
    # Conforming smoothly to the ellipsoidal dome and terminating in rectangular pockets at aft black ring!
    for deg in (90, 270):
        ang = math.radians(deg)
        ca, sa = math.cos(ang), math.sin(ang)
        fairing_stations = [
            (-3.145, R_BOOSTER,         0.036, 0.028, 0.013),
            (-2.590, R_BOOSTER,         0.036, 0.028, 0.013),
            (-2.490, R_BOOSTER,         0.036, 0.028, 0.013),
            (Y_DOME_AFT, R_BOOSTER,     0.036, 0.028, 0.013),
            (-2.060, R_BOOSTER - 0.004, 0.034, 0.025, 0.012),
            (-1.990, R_BOOSTER - 0.017, 0.030, 0.021, 0.010),
            (-1.930, R_BOOSTER - 0.038, 0.024, 0.015, 0.007),
            (-1.880, 0.194,             0.015, 0.008, 0.002),
        ]
        add_raceway_strip(bm_b, uv_b, fairing_stations, ang, mat_top=1, mat_side=4)

        # Rectangular pocket termination housing on the aft black skirt ring (-3.225 .. -3.145)
        pocket_c = (ca * (R_BOOSTER + 0.005), -3.185, sa * (R_BOOSTER + 0.005))
        if deg == 90 or deg == 270:
            add_box_oriented(bm_b, uv_b, pocket_c, (0.068, 0.082, 0.022), 0.0, mat_idx=4)
            # Inner dark recessed pocket notch at aft end
            notch_c = (ca * (R_BOOSTER + 0.010), -3.222, sa * (R_BOOSTER + 0.010))
            add_box_oriented(bm_b, uv_b, notch_c, (0.044, 0.016, 0.014), 0.0, mat_idx=3)

    # 4 Larger Gimbaled TVC Exhaust Nozzles cleanly seated in dark thermal bulkhead (45, 135, 225, 315 deg)
    r_noz_off = 0.122
    for deg in (45, 135, 225, 315):
        ang = math.radians(deg)
        cx = r_noz_off * math.cos(ang)
        cz = r_noz_off * math.sin(ang)

        # Neat recessed gimbal housing collar seated flush into dark thermal bulkhead (no stray floating rods!)
        gimbal_housing = [
            (-3.130, 0.072),
            (-3.152, 0.068),
            (-3.158, 0.056),
            (-3.135, 0.052),
        ]
        add_loft_y(bm_b, uv_b, gimbal_housing, seg=32, mat_idx=4, center_xz=(cx, cz))

        # Large dark carbon-phenolic convergent-divergent TVC nozzle bell
        noz_bell = [
            (-3.132, 0.050),
            (-3.150, 0.044),          # throat waist
            (-3.178, 0.052),
            (-3.218, 0.065),
            (-3.255, 0.074),
            (Y_NOZZLE_EXIT, 0.076),   # exit lip outer
            (Y_NOZZLE_EXIT, 0.070),   # exit lip inner
            (-3.245, 0.064),
            (-3.195, 0.050),
            (-3.152, 0.039),          # inner throat
        ]
        add_loft_y(bm_b, uv_b, noz_bell, seg=36, mat_idx=2, center_xz=(cx, cz))

        # Deep matte-black ablative nozzle throat interior
        throat_prof = [
            (-3.152, 0.039),
            (-3.112, 0.036),
            (-3.112, 0.0),
        ]
        add_loft_y(bm_b, uv_b, throat_prof, seg=24, mat_idx=3, center_xz=(cx, cz))

    booster_obj = make_obj(
        "SM6_Booster",
        bm_b,
        [m_boost, m_fin, m_nozzle, m_throat, m_dark_trim, m_bulkhead],
        parent=root,
    )

    # ================================================================
    # 3. REQUIRED NAMED EMPTIES
    # ================================================================
    make_empty("Exhaust_Sustainer", parent=root, loc=(0.0, Y_SEP, 0.0))
    make_empty("Exhaust_Booster", parent=booster_obj, loc=(0.0, -3.28, 0.0))

    # ================================================================
    # 4. LOW-POLY FAR LOD (SM6_Far)
    # ================================================================
    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    far_prof = [
        (Y_NOZZLE_EXIT, R_BOOSTER * 0.94),
        (Y_DOME_AFT, R_BOOSTER),
        (Y_SEP, R_BODY),
        (Y_OGIVE_BASE, R_BODY),
        (2.96, R_BODY * 0.56),
        (Y_NOSE, 0.0),
    ]
    add_loft_y(bm_f, uv_f, far_prof, seg=12, u_range=(Y_SEP, Y_NOSE), mat_idx=0, cap_start=True)
    for deg in (0, 90, 180, 270):
        ang = math.radians(deg)
        add_beveled_airfoil_fin(bm_f, uv_f, [
            (R_BODY, Y_STRAKE_AFT, Y_YELLOW_AFT, 0.008, 0.15, 0.15, 0.002),
            (0.275, Y_STRAKE_AFT + 0.28, 0.84, 0.003, 0.15, 0.15, 0.002),
        ], ang, mat_idx=1)
        add_beveled_airfoil_fin(bm_f, uv_f, [
            (R_BODY, -1.63, -1.24, 0.008, 0.40, 0.40, 0.002),
            (0.54, -1.65, -1.48, 0.003, 0.40, 0.40, 0.002),
        ], ang, mat_idx=1)

    make_obj("SM6_Far", bm_f, [m_body, m_fin], parent=root)
    return root


# ================================================================ Export glTF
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
    body_faces = sum(
        len(o.data.polygons)
        for o in [root] + list(root.children_recursive)
        if o.type == "MESH" and not o.name.endswith("_Far")
    )
    far_faces = sum(
        len(o.data.polygons)
        for o in [root] + list(root.children_recursive)
        if o.type == "MESH" and o.name.endswith("_Far")
    )
    print(f"EXPORTED {path} (LOD0={body_faces} faces, Far={far_faces} faces)")


# ================================================================ Eevee Studio Previews (1600x900)
def setup_studio_eevee():
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    sc.eevee.taa_render_samples = 64
    sc.render.resolution_x = 1600
    sc.render.resolution_y = 900
    sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = "PNG"

    sc.view_settings.view_transform = "AgX"
    try:
        sc.view_settings.look = "AgX - Medium High Contrast"
    except Exception:
        pass
    sc.view_settings.exposure = -0.18

    world = bpy.data.worlds.new("StudioWorld")
    sc.world = world
    world.use_nodes = True
    nt = world.node_tree
    bg = nt.nodes["Background"]
    bg.inputs["Color"].default_value = (0.44, 0.48, 0.54, 1.0)
    bg.inputs["Strength"].default_value = 0.85

    def add_area(name, loc, target, energy, size_x, size_y, color=(1.0, 1.0, 1.0)):
        ld = bpy.data.lights.new(name, type="AREA")
        ld.energy = energy
        ld.shape = "RECTANGLE"
        ld.size = size_x
        ld.size_y = size_y
        ld.color = color
        lo = bpy.data.objects.new(name, ld)
        lo.location = loc
        d = Vector(target) - Vector(loc)
        lo.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
        sc.collection.objects.link(lo)
        return lo

    add_area("KeyLight",  (5.0, 2.0, 6.0),  (0.0, 0.0, 0.0), energy=1500, size_x=3.5, size_y=2.5, color=(1.0, 0.98, 0.95))
    add_area("FillLight", (-5.5, 1.5, 0.8), (0.0, 0.0, 0.0), energy=380,  size_x=5.0, size_y=3.5, color=(0.82, 0.90, 1.0))
    add_area("RimLight",  (-2.5, -5.8, 3.0),(0.0, -1.8, 0.0),energy=1100, size_x=3.2, size_y=2.2, color=(0.95, 0.98, 1.0))
    add_area("AftFill",   (1.5, -5.2, -1.2),(0.0, -3.1, 0.0),energy=420,  size_x=2.5, size_y=2.0, color=(0.92, 0.95, 1.0))

    cam_d = bpy.data.cameras.new("StudioCam")
    cam_d.lens = 70
    cam_d.clip_start = 0.05
    cam_d.clip_end = 100.0
    cam = bpy.data.objects.new("StudioCam", cam_d)
    sc.collection.objects.link(cam)
    sc.camera = cam
    return sc, cam


def aim_cam(cam, pos, target, lens=70.0, roll_deg=0.0):
    cam.data.lens = lens
    cam.location = pos
    d = Vector(target) - Vector(pos)
    q = d.to_track_quat("-Z", "Y")
    if abs(roll_deg) > 1e-4:
        q = q @ Matrix.Rotation(math.radians(roll_deg), 3, "Z").to_quaternion()
    cam.rotation_euler = q.to_euler()


def render_previews():
    sc, cam = setup_studio_eevee()

    for o in bpy.data.objects:
        if o.name.endswith("_Far"):
            o.hide_render = True

    # 1. sm6_quarter.png — exact 3/4 angle matching Reference 1 (full 6.55 m missile)
    aim_cam(cam, (5.8, 5.4, 4.6), (0.0, 0.30, -0.05), lens=48.0, roll_deg=-26.0)
    sc.render.filepath = os.path.join(PREVIEW_DIR, "sm6_quarter.png")
    bpy.ops.render.render(write_still=True)

    # 2. sm6_profile.png — clean full side profile matching MDA diagram (nose left, booster right!)
    aim_cam(cam, (-14.5, 0.0, 0.0), (0.0, 0.0, 0.0), lens=72.0, roll_deg=0.0)
    sc.render.filepath = os.path.join(PREVIEW_DIR, "sm6_profile.png")
    bpy.ops.render.render(write_still=True)

    # 3. sm6_booster_closeup.png — close-up of tail steering fins, metallic interstage, Mk 72 dome & 4 TVC nozzles
    aim_cam(cam, (2.20, -4.85, 1.10), (0.0, -2.25, 0.0), lens=54.0, roll_deg=0.0)
    sc.render.filepath = os.path.join(PREVIEW_DIR, "sm6_booster_closeup.png")
    bpy.ops.render.render(write_still=True)

    print("STUDIO PREVIEWS SAVED ->", PREVIEW_DIR)


if __name__ == "__main__":
    bpy.ops.wm.read_factory_settings(use_empty=True)
    generate_textures()
    sm6_root = build_sm6()
    export_gltf(sm6_root, os.path.join(OUT_DIR, "sm6.gltf"))
    render_previews()
