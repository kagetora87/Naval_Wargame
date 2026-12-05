r"""Mk 15 Phalanx CIWS Block 1B ("R2-D2") — Standalone AAA 1:1 Scale 3D Asset.

Built for Naval Wargame in headless Blender 5.2 (bpy).
Coordinate convention:
  Blender +Y = gun barrel forward, +Z = up, +X = starboard, -X = port.
  Origin (0, 0, 0) = bottom center of circular deck mounting flange.
  glTF export (export_yup=True) -> Godot -Z forward, +Y up, +X right.

Exact 1:1 dimensions:
  Total height: 4.70 m (deck flange Z=0.00 to radome top Z=4.70 m)
  Low-profile circular bolted deck turntable base: D = 1.85 m, H = 0.22 m
  Twin Haze-Gray side yoke arms (CIWS_Train) with outward knee flare, 3 stacked
    radiused-corner hatches, and stout U-bar grab handles rising to Z = 2.05 m
  Elevating assembly (CIWS_Elev) pivoted at (0, 0, 2.05), clean sweep -25..+85 deg:
    - Tall matte off-white Ku-band radome (D = 1.06 m -> World Z = 4.70 m) with
      full dome cap, draw-latch flange ring, vertical seam bolts & gusseted U-brackets
    - Multi-material Block 1B port-side FLIR / EO-IR turret (cream head, tan/khaki
      gimbal pedestal, dark charcoal bolted bezel + smoked-cobalt optical dome,
      Haze Gray lower electronics box, bolted radome bracket & smooth flexible hose)
    - Open X-truss gun shroud / cradle with chamfered cheeks, chin bevel & interior breech
    - Under-slung 1,550-round cylindrical ammo drum (D = 0.72 m, L = 1.05 m) with
      solid stepped Haze Gray hub & dark-steel linkless feed chute carrying brass/green 20mm rounds
    - 6-barrel M61A1 20 mm Vulcan rotary cannon (CIWS_Barrels, L = 1.52 m forward) in
      satin Parkerized gunmetal with mid-clamp, perforated muzzle sleeve & dark steel bores
    - Empty CIWS_Muzzle at barrel tip

Named runtime node hierarchy:
  CIWS_Base      fixed low-profile deck mounting flange (Z = 0)
    CIWS_Train   azimuth carriage / twin yoke arms (rotates around Godot +Y)
      CIWS_Elev  elevating assembly at (0, 0, 2.05) (rotates around Godot +X)
        CIWS_Barrels  6-barrel rotary cluster (spins around Godot -Z)
        CIWS_Muzzle   empty at barrel muzzle tip
    CIWS_Far     low-poly far LOD mesh

Usage:
  D:\Blender\blender.exe -b --python "D:\Naval Wargame\tools\blender\ciws\build_ciws.py"
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT_DIR = os.path.join(ROOT, "assets", "weapons", "ciws")
TEX_DIR = os.path.join(OUT_DIR, "textures")
PREVIEW_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\b948ef4d-380a-4f3b-aa6d-251d56f230ac"

os.makedirs(TEX_DIR, exist_ok=True)
os.makedirs(PREVIEW_DIR, exist_ok=True)

# Key 1:1 dimensions (meters)
Z_BASE_TOP = 0.20          # Low-profile bolted deck turntable height (Ref 1 & Ref 2)
Z_TRUNNION = 2.05          # Elevation pivot Z
D_BASE = 1.86              # Circular pedestal outer bolt flange diameter
R_BASE = D_BASE * 0.5      # 0.93 m

# Elevating assembly local coords (relative to Z_TRUNNION = 2.05 m)
RADOME_Y = -0.10           # Radome centerline slightly aft of trunnion
RADOME_Z0 = 0.24           # Radome base flange (world Z = 2.29 m)
RADOME_R = 0.53            # D = 1.06 m
RADOME_CYL_H = 1.93        # Cylinder height up to dome shoulder
RADOME_DOME_H = 0.48       # Slightly fuller rounded dome cap (world Z = 2.05 + 0.24 + 1.93 + 0.48 = 4.70 m!)
RADOME_TOP_Z = RADOME_Z0 + RADOME_CYL_H + RADOME_DOME_H

BARREL_Z = -0.02           # Gun centerline in CIWS_Elev local Z
BARREL_Y0 = 0.84           # Front bulkhead exit Y (CIWS_Barrels pivot)
BARREL_LEN = 1.52          # Exposed barrel length forward of bulkhead

DRUM_R = 0.36              # D = 0.72 m
DRUM_LEN = 1.05            # L = 1.05 m
DRUM_Z = -0.58             # Under-slung below cradle
DRUM_Y_AFT = -0.28
DRUM_Y_FWD = DRUM_Y_AFT + DRUM_LEN  # +0.77 m


# ================================================================ Pure-NumPy 2048x2048 PBR Texture Generator
def save_png(arr, path, srgb=True):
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


def fbm_noise(h, w, seed, octaves=((8, 0.45), (24, 0.30), (64, 0.17), (160, 0.08))):
    acc = np.zeros((h, w), np.float32)
    for idx, (g, wt) in enumerate(octaves):
        acc += wt * tileable_noise(h, w, seed + idx * 31, g, g)
    return acc


def height_to_normal(height, strength=3.0):
    dh_du = np.gradient(height, axis=1) * strength
    dh_dv = -np.gradient(height, axis=0) * strength
    nx = -dh_du
    ny = -dh_dv
    nz = np.ones_like(height)
    inv_len = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    return np.dstack([nx * inv_len * 0.5 + 0.5, ny * inv_len * 0.5 + 0.5, nz * inv_len * 0.5 + 0.5]).astype(np.float32)


def add_seam_line(height, ao, alb, rough, coord, pos, half_w=0.0012, depth=0.24, dark=0.76):
    d = np.abs(coord - pos)
    m = np.clip(1.0 - d / half_w, 0.0, 1.0)
    m = m * m * (3.0 - 2.0 * m)
    height -= depth * m
    ao *= (1.0 - 0.28 * m)
    alb *= (1.0 - (1.0 - dark) * m)[..., None]
    rough += 0.12 * m


def add_rivet_row(height, ao, alb, rough, metal, u_grid, v_grid, pos_u, count=24, r=0.0020, along_v=True):
    if along_v:
        du = u_grid - pos_u
        dv = ((v_grid * count) % 1.0 - 0.5) / count
    else:
        du = ((u_grid * count) % 1.0 - 0.5) / count
        dv = v_grid - pos_u
    dist = np.sqrt(du * du + dv * dv)
    dome = np.clip(1.0 - (dist / r) ** 2, 0.0, 1.0)
    ring = np.clip(1.0 - np.abs(dist - r * 1.18) / (r * 0.45), 0.0, 1.0)
    height += 0.18 * dome - 0.07 * ring
    ao *= (1.0 - 0.18 * ring)
    alb[:] = alb * (1.0 - 0.06 * ring)[..., None] + 0.015 * dome[..., None]
    rough[:] = np.clip(rough - 0.06 * dome + 0.05 * ring, 0.05, 0.98)
    metal[:] = np.clip(metal + 0.10 * dome, 0.0, 1.0)


def generate_textures():
    S = 2048
    u = np.linspace(0.0, 1.0, S, endpoint=False, dtype=np.float32)
    v = np.linspace(0.0, 1.0, S, endpoint=False, dtype=np.float32)
    u_grid, v_grid = np.meshgrid(u, v)

    # ------------------------------------------------------------ 1. US Navy Haze Gray 5H Painted Steel
    # Crisp high-frequency isotropic painted-steel micro-grain (zero blurry/stretched blotches!)
    n_macro = fbm_noise(S, S, 111, ((16, 0.28), (48, 0.30), (128, 0.26), (320, 0.16)))
    n_micro = tileable_noise(S, S, 222, 420, 420)
    n_grain = tileable_noise(S, S, 333, 640, 640)

    # Subtle panel-to-panel tonal variation (4x4 plate grid)
    pu_idx = np.floor(u_grid * 4.0).astype(int) % 4
    pv_idx = np.floor(v_grid * 4.0).astype(int) % 4
    rng_p = np.random.default_rng(77)
    panel_tint = rng_p.uniform(0.975, 1.025, (4, 4)).astype(np.float32)[pv_idx, pu_idx]

    base_gray = np.array([0.41, 0.445, 0.485], dtype=np.float32)
    alb = np.ones((S, S, 3), np.float32) * base_gray[None, None, :]
    alb *= (panel_tint * (0.955 + 0.085 * n_macro))[..., None]
    # Fine salt-spray micro-speckle
    salt = np.clip((n_macro - 0.60) * 2.0, 0.0, 1.0) * 0.022
    alb += salt[..., None] * np.array([1.0, 1.0, 0.97], np.float32)

    height = 0.020 * n_macro + 0.018 * n_micro + 0.014 * n_grain
    ao = np.ones((S, S), np.float32) - 0.04 * (1.0 - n_macro)
    rough = np.clip(0.54 + 0.10 * (1.0 - n_macro) + 0.05 * n_micro, 0.40, 0.74)
    metal = np.full((S, S), 0.06, np.float32)

    # Crisp painted steel panel seams & subtle painted rivets
    for p in (0.0, 0.25, 0.50, 0.75):
        add_seam_line(height, ao, alb, rough, u_grid, p, half_w=0.0012, depth=0.25, dark=0.74)
        add_seam_line(height, ao, alb, rough, v_grid, p, half_w=0.0012, depth=0.25, dark=0.74)
    for p in (0.012, 0.238, 0.262, 0.488, 0.512, 0.738, 0.762, 0.988):
        add_rivet_row(height, ao, alb, rough, metal, u_grid, v_grid, p, count=32, r=0.0018, along_v=True)
        add_rivet_row(height, ao, alb, rough, metal, u_grid, v_grid, p, count=32, r=0.0018, along_v=False)

    alb_out = np.clip(alb * (0.88 + 0.12 * ao)[..., None], 0.0, 1.0)
    norm_out = height_to_normal(height, strength=3.2)
    orm_out = np.dstack([np.clip(ao, 0.0, 1.0), np.clip(rough, 0.05, 0.98), np.clip(metal, 0.0, 1.0)])
    save_png(alb_out, os.path.join(TEX_DIR, "ciws_gray_albedo.png"), srgb=True)
    save_png(norm_out, os.path.join(TEX_DIR, "ciws_gray_normal.png"), srgb=False)
    save_png(orm_out, os.path.join(TEX_DIR, "ciws_gray_orm.png"), srgb=False)

    # ------------------------------------------------------------ 2. Matte Off-White Fiberglass Ku-Band Radome
    # Albedo lowered to ~0.77 (non-clipping off-white/light-gray fiberglass so seams & shading read cleanly!)
    nr_macro = fbm_noise(S, S, 414, ((6, 0.48), (18, 0.30), (54, 0.15), (144, 0.07)))
    nr_micro = tileable_noise(S, S, 515, 280, 280)

    rad_base = np.array([0.77, 0.78, 0.79], dtype=np.float32)
    ralb = np.ones((S, S, 3), np.float32) * rad_base[None, None, :]
    ralb *= (0.95 + 0.09 * nr_macro)[..., None]

    # ONLY the real circumferential flange seam at UV v = 0.78 (row 0.22 before save_png vertical flip!)
    v_uv = 1.0 - v_grid  # Matches Blender UV v=0 at bottom, v=1 at top after save_png's rgba[::-1]
    base_grime = np.clip(1.0 - v_uv / 0.10, 0.0, 1.0) ** 1.7 * (0.45 + 0.55 * nr_macro)
    ralb *= (1.0 - 0.14 * base_grime)[..., None]

    rheight = 0.015 * nr_macro + 0.012 * nr_micro
    rao = np.ones((S, S), np.float32) - 0.10 * base_grime
    rrough = np.clip(0.42 + 0.12 * (1.0 - nr_macro) + 0.05 * nr_micro + 0.14 * base_grime, 0.30, 0.72)
    rmetal = np.full((S, S), 0.02, np.float32)

    add_seam_line(rheight, rao, ralb, rrough, v_uv, 0.78, half_w=0.0018, depth=0.34, dark=0.68)
    for pu in (0.105, 0.605):
        add_seam_line(rheight, rao, ralb, rrough, u_grid, pu, half_w=0.0014, depth=0.26, dark=0.72)
        add_rivet_row(rheight, rao, ralb, rrough, rmetal, u_grid, v_uv, pu + 0.008, count=48, r=0.0015, along_v=True)
        add_rivet_row(rheight, rao, ralb, rrough, rmetal, u_grid, v_uv, pu - 0.008, count=48, r=0.0015, along_v=True)

    ralb_out = np.clip(ralb * (0.90 + 0.10 * rao)[..., None], 0.0, 1.0)
    rnorm_out = height_to_normal(rheight, strength=3.0)
    rorm_out = np.dstack([np.clip(rao, 0.0, 1.0), np.clip(rrough, 0.05, 0.98), np.clip(rmetal, 0.0, 1.0)])
    save_png(ralb_out, os.path.join(TEX_DIR, "ciws_radome_albedo.png"), srgb=True)
    save_png(rnorm_out, os.path.join(TEX_DIR, "ciws_radome_normal.png"), srgb=False)
    save_png(rorm_out, os.path.join(TEX_DIR, "ciws_radome_orm.png"), srgb=False)

    # ------------------------------------------------------------ 3. Matte/Satin Parkerized Gunmetal (M61A1 Vulcan)
    ng_macro = fbm_noise(S, S, 717, ((8, 0.45), (28, 0.30), (80, 0.17), (180, 0.08)))
    ng_brush = tileable_noise(S, S, 818, 240, 24)
    ng_micro = tileable_noise(S, S, 919, 320, 320)

    # Authentic Parkerized dark gunmetal (charcoal-steel, NOT glossy pitch-black!)
    gun_base = np.array([0.19, 0.20, 0.22], dtype=np.float32)
    galb = np.ones((S, S, 3), np.float32) * gun_base[None, None, :]
    galb *= (0.86 + 0.28 * ng_macro)[..., None]
    galb += (ng_brush - 0.5)[..., None] * 0.025

    gheight = 0.022 * ng_brush + 0.018 * ng_micro
    gao = np.ones((S, S), np.float32) - 0.12 * (1.0 - ng_macro)
    grough = np.clip(0.40 + 0.14 * (1.0 - ng_macro) + 0.06 * ng_micro, 0.32, 0.62)
    gmetal = np.clip(0.68 + 0.14 * ng_macro, 0.58, 0.84)

    galb_out = np.clip(galb, 0.0, 1.0)
    gnorm_out = height_to_normal(gheight, strength=2.8)
    gorm_out = np.dstack([np.clip(gao, 0.0, 1.0), grough, gmetal])
    save_png(galb_out, os.path.join(TEX_DIR, "ciws_gunmetal_albedo.png"), srgb=True)
    save_png(gnorm_out, os.path.join(TEX_DIR, "ciws_gunmetal_normal.png"), srgb=False)
    save_png(gorm_out, os.path.join(TEX_DIR, "ciws_gunmetal_orm.png"), srgb=False)

    print("GENERATED 2048x2048 PBR TEXTURES ->", TEX_DIR)


# ================================================================ Material Builder
def get_or_create_gltf_output_group():
    name = "glTF Material Output"
    if name in bpy.data.node_groups:
        return bpy.data.node_groups[name]
    ng = bpy.data.node_groups.new(name, "ShaderNodeTree")
    ng.interface.new_socket(name="Occlusion", in_out="INPUT", socket_type="NodeSocketFloat")
    return ng


def make_pbr_mat(name, alb_path=None, norm_path=None, orm_path=None,
                 base_color=(0.5, 0.5, 0.5), rough=0.45, metal=0.0, coat=0.0):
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
        gltf_out = nt.nodes.new("ShaderNodeGroup")
        gltf_out.node_tree = get_or_create_gltf_output_group()
        nt.links.new(sep.outputs["Red"], gltf_out.inputs["Occlusion"])
    else:
        bsdf.inputs["Roughness"].default_value = rough
        bsdf.inputs["Metallic"].default_value = metal

    if coat > 0.0 and "Coat Weight" in bsdf.inputs:
        bsdf.inputs["Coat Weight"].default_value = coat
        bsdf.inputs["Coat Roughness"].default_value = 0.04

    if norm_path:
        t_nrm = nt.nodes.new("ShaderNodeTexImage")
        t_nrm.image = bpy.data.images.load(norm_path)
        t_nrm.image.colorspace_settings.name = "Non-Color"
        nrm = nt.nodes.new("ShaderNodeNormalMap")
        nrm.inputs["Strength"].default_value = 1.0
        nt.links.new(t_nrm.outputs["Color"], nrm.inputs["Color"])
        nt.links.new(nrm.outputs["Normal"], bsdf.inputs["Normal"])

    return m


def build_materials():
    m_gray = make_pbr_mat(
        "CIWS_HazeGray5H",
        os.path.join(TEX_DIR, "ciws_gray_albedo.png"),
        os.path.join(TEX_DIR, "ciws_gray_normal.png"),
        os.path.join(TEX_DIR, "ciws_gray_orm.png"),
    )
    m_radome = make_pbr_mat(
        "CIWS_RadomeWhite",
        os.path.join(TEX_DIR, "ciws_radome_albedo.png"),
        os.path.join(TEX_DIR, "ciws_radome_normal.png"),
        os.path.join(TEX_DIR, "ciws_radome_orm.png"),
    )
    m_flir_cream = make_pbr_mat(
        "CIWS_FLIRCream",
        alb_path=None,
        norm_path=os.path.join(TEX_DIR, "ciws_radome_normal.png"),
        orm_path=os.path.join(TEX_DIR, "ciws_radome_orm.png"),
        base_color=(0.74, 0.72, 0.66),
    )
    m_gunmetal = make_pbr_mat(
        "CIWS_Gunmetal",
        os.path.join(TEX_DIR, "ciws_gunmetal_albedo.png"),
        os.path.join(TEX_DIR, "ciws_gunmetal_normal.png"),
        os.path.join(TEX_DIR, "ciws_gunmetal_orm.png"),
    )
    m_dark_cavity = make_pbr_mat(
        "CIWS_DarkCavity",
        base_color=(0.012, 0.014, 0.016),
        rough=0.94,
        metal=0.05,
    )
    # Toned-down painted steel fasteners (no bright white pinpricks!)
    m_bolt_gray = make_pbr_mat(
        "CIWS_PaintedFastener",
        base_color=(0.33, 0.36, 0.39),
        rough=0.46,
        metal=0.42,
    )
    m_brass = make_pbr_mat(
        "CIWS_CartridgeBrass",
        base_color=(0.74, 0.56, 0.21),
        rough=0.28,
        metal=0.90,
    )
    m_ammo_green = make_pbr_mat(
        "CIWS_AmmoGreen",
        base_color=(0.14, 0.25, 0.12),
        rough=0.40,
        metal=0.20,
    )
    # Deep dark smoked-cobalt reflective optical glass (Ref 1 & Ref 2!)
    m_optic = make_pbr_mat(
        "CIWS_FLIROptic",
        base_color=(0.015, 0.032, 0.068),
        rough=0.04,
        metal=0.58,
        coat=1.0,
    )
    m_caution = make_pbr_mat(
        "CIWS_CautionYellow",
        base_color=(0.68, 0.50, 0.06),
        rough=0.48,
        metal=0.05,
    )
    # Tan / beige-khaki FLIR azimuth/elevation pedestal & yoke (Ref 2!)
    m_flir_tan = make_pbr_mat(
        "CIWS_FLIRTan",
        base_color=(0.60, 0.52, 0.40),
        rough=0.50,
        metal=0.08,
    )
    # Dark charcoal/black anodized bezel, connector ports & flexible hose
    m_charcoal = make_pbr_mat(
        "CIWS_DarkCharcoal",
        base_color=(0.065, 0.070, 0.078),
        rough=0.42,
        metal=0.35,
    )
    # Brushed steel (hydraulic piston rods, breech rails)
    m_steel = make_pbr_mat(
        "CIWS_MachinedSteel",
        base_color=(0.46, 0.48, 0.51),
        rough=0.32,
        metal=0.84,
    )
    return [
        m_gray,        # 0: Haze Gray 5H
        m_radome,      # 1: Matte Off-White Radome
        m_flir_cream,  # 2: Cream/Off-White FLIR Head
        m_gunmetal,    # 3: Matte/Satin Parkerized Gunmetal
        m_dark_cavity, # 4: Deep Bore / Recess Shadow
        m_bolt_gray,   # 5: Painted Haze-Gray Steel Fasteners
        m_brass,       # 6: 20mm Cartridge Brass
        m_ammo_green,  # 7: 20mm Olive-Green Projectile
        m_optic,       # 8: Dark Smoked-Cobalt FLIR Lens
        m_caution,     # 9: Caution Placard Yellow
        m_flir_tan,    # 10: Tan/Beige-Khaki FLIR Gimbal Pedestal
        m_charcoal,    # 11: Dark Charcoal Bezel / Ports / Hose
        m_steel,       # 12: Machined Steel (hydraulic rods / breech)
    ]


# ================================================================ Geometry Helpers
def box_project_uvs(bm, uvl, scale=0.65, faces=None):
    target = faces if faces is not None else bm.faces
    for f in target:
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for lp in f.loops:
            co = lp.vert.co
            if az >= ax and az >= ay:
                lp[uvl].uv = (co.x * scale, co.y * scale)
            elif ax >= ay and ax >= az:
                lp[uvl].uv = (co.y * scale, co.z * scale)
            else:
                lp[uvl].uv = (co.x * scale, co.z * scale)


def add_loft_z(bm, uvl, profile, seg=48, center=(0.0, 0.0), mat_idx=0,
               cap_start=False, cap_end=False, smooth=True, v_range=None):
    cx, cy = center
    if v_range is None:
        zs = [p[0] for p in profile]
        z_min, z_max = min(zs), max(zs)
    else:
        z_min, z_max = v_range
    z_span = max(abs(z_max - z_min), 1e-6)

    rings, ring_v = [], []
    for z, r in profile:
        v_val = (z - z_min) / z_span
        if r <= 1e-5:
            rings.append([bm.verts.new((cx, cy, z))])
        else:
            ring = []
            for k in range(seg):
                a = 2.0 * math.pi * k / seg
                ring.append(bm.verts.new((cx + r * math.cos(a), cy + r * math.sin(a), z)))
            rings.append(ring)
        ring_v.append(v_val)

    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        v0, v1 = ring_v[i], ring_v[i + 1]
        if len(r0) == 1 and len(r1) > 1:
            for k in range(seg):
                kn = (k + 1) % seg
                f = bm.faces.new((r0[0], r1[kn], r1[k]))
                f.material_index = mat_idx
                f.smooth = smooth
                for lp, uv in zip(f.loops, (((k + 0.5) / seg, v0), ((k + 1) / seg, v1), (k / seg, v1))):
                    lp[uvl].uv = uv
        elif len(r1) == 1 and len(r0) > 1:
            for k in range(seg):
                kn = (k + 1) % seg
                f = bm.faces.new((r0[k], r0[kn], r1[0]))
                f.material_index = mat_idx
                f.smooth = smooth
                for lp, uv in zip(f.loops, ((k / seg, v0), ((k + 1) / seg, v0), ((k + 0.5) / seg, v1))):
                    lp[uvl].uv = uv
        elif len(r0) > 1 and len(r1) > 1:
            for k in range(seg):
                kn = (k + 1) % seg
                f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
                f.material_index = mat_idx
                f.smooth = smooth
                for lp, uv in zip(f.loops, ((k / seg, v0), ((k + 1) / seg, v0), ((k + 1) / seg, v1), (k / seg, v1))):
                    lp[uvl].uv = uv

    if cap_start and len(rings[0]) > 1:
        f = bm.faces.new(list(reversed(rings[0])))
        f.material_index = mat_idx
        f.smooth = False
        box_project_uvs(bm, uvl, 0.65, [f])
    if cap_end and len(rings[-1]) > 1:
        f = bm.faces.new(rings[-1])
        f.material_index = mat_idx
        f.smooth = False
        box_project_uvs(bm, uvl, 0.65, [f])


def add_loft_y(bm, uvl, profile, seg=48, center=(0.0, 0.0), mat_idx=0,
               cap_start=False, cap_end=False, smooth=True, u_range=None, world_uv=False):
    cx, cz = center
    if u_range is None:
        ys = [p[0] for p in profile]
        y_min, y_max = min(ys), max(ys)
    else:
        y_min, y_max = u_range
    y_span = max(abs(y_max - y_min), 1e-6)
    avg_r = max(sum(p[1] for p in profile) / max(len(profile), 1), 0.05)
    v_scale = (2.0 * math.pi * avg_r * 0.65) if world_uv else 1.0

    rings, ring_u = [], []
    for y, r in profile:
        u_val = (y * 0.65) if world_uv else ((y - y_min) / y_span)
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
                for lp, uv in zip(f.loops, ((u0, ((k + 0.5) / seg) * v_scale), (u1, ((k + 1) / seg) * v_scale), (u1, (k / seg) * v_scale))):
                    lp[uvl].uv = uv
        elif len(r1) == 1 and len(r0) > 1:
            for k in range(seg):
                kn = (k + 1) % seg
                f = bm.faces.new((r0[k], r0[kn], r1[0]))
                f.material_index = mat_idx
                f.smooth = smooth
                for lp, uv in zip(f.loops, ((u0, (k / seg) * v_scale), (u0, ((k + 1) / seg) * v_scale), (u1, ((k + 0.5) / seg) * v_scale))):
                    lp[uvl].uv = uv
        elif len(r0) > 1 and len(r1) > 1:
            for k in range(seg):
                kn = (k + 1) % seg
                f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
                f.material_index = mat_idx
                f.smooth = smooth
                for lp, uv in zip(f.loops, ((u0, (k / seg) * v_scale), (u0, ((k + 1) / seg) * v_scale), (u1, ((k + 1) / seg) * v_scale), (u1, (k / seg) * v_scale))):
                    lp[uvl].uv = uv

    if cap_start and len(rings[0]) > 1:
        f = bm.faces.new(list(reversed(rings[0])))
        f.material_index = mat_idx
        f.smooth = False
        box_project_uvs(bm, uvl, 0.65, [f])
    if cap_end and len(rings[-1]) > 1:
        f = bm.faces.new(rings[-1])
        f.material_index = mat_idx
        f.smooth = False
        box_project_uvs(bm, uvl, 0.65, [f])


def add_cylinder_between(bm, uvl, p0, p1, r0, r1=None, seg=16, mat_idx=0, cap_ends=True, smooth=True):
    if r1 is None:
        r1 = r0
    v0, v1 = Vector(p0), Vector(p1)
    axis = v1 - v0
    length = axis.length
    if length < 1e-6:
        return
    z_dir = axis / length
    up = Vector((0, 0, 1)) if abs(z_dir.z) < 0.92 else Vector((1, 0, 0))
    x_dir = up.cross(z_dir).normalized()
    y_dir = z_dir.cross(x_dir).normalized()

    ring0, ring1 = [], []
    for k in range(seg):
        a = 2.0 * math.pi * k / seg
        radial = x_dir * math.cos(a) + y_dir * math.sin(a)
        ring0.append(bm.verts.new(v0 + radial * r0))
        ring1.append(bm.verts.new(v1 + radial * r1))

    new_faces = []
    for k in range(seg):
        kn = (k + 1) % seg
        f = bm.faces.new((ring0[k], ring0[kn], ring1[kn], ring1[k]))
        f.material_index = mat_idx
        f.smooth = smooth
        new_faces.append(f)
    if cap_ends:
        f0 = bm.faces.new(list(reversed(ring0)))
        f0.material_index = mat_idx
        f0.smooth = False
        f1 = bm.faces.new(ring1)
        f1.material_index = mat_idx
        f1.smooth = False
        new_faces.extend([f0, f1])
    box_project_uvs(bm, uvl, 0.8, new_faces)


def add_smooth_tube(bm, uvl, points, radius=0.015, seg=12, mat_idx=11):
    """Smooth continuous swept hose/cable through a polyline of 3D points."""
    pts = [Vector(p) for p in points]
    rings = []
    prev_x = None
    for i, p in enumerate(pts):
        if i == 0:
            tang = (pts[1] - pts[0]).normalized()
        elif i == len(pts) - 1:
            tang = (pts[-1] - pts[-2]).normalized()
        else:
            tang = (pts[i + 1] - pts[i - 1]).normalized()
        if prev_x is None:
            up = Vector((0, 0, 1)) if abs(tang.z) < 0.9 else Vector((1, 0, 0))
            x_dir = up.cross(tang).normalized()
        else:
            x_dir = (prev_x - tang * prev_x.dot(tang)).normalized()
        y_dir = tang.cross(x_dir).normalized()
        prev_x = x_dir
        ring = []
        for k in range(seg):
            a = 2.0 * math.pi * k / seg
            ring.append(bm.verts.new(p + (x_dir * math.cos(a) + y_dir * math.sin(a)) * radius))
        rings.append(ring)

    new_faces = []
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for k in range(seg):
            kn = (k + 1) % seg
            f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
            f.material_index = mat_idx
            f.smooth = True
            new_faces.append(f)
    box_project_uvs(bm, uvl, 1.0, new_faces)


def add_chamfered_box(bm, uvl, center, size, bevel=0.008, mat_idx=0, rot_euler=None):
    cx, cy, cz = center
    sx, sy, sz = size
    ret = bmesh.ops.create_cube(bm, size=1.0)
    verts = ret["verts"]
    for v in verts:
        v.co.x *= sx
        v.co.y *= sy
        v.co.z *= sz
    if bevel > 1e-4:
        edges = list({e for v in verts for e in v.link_edges})
        b_ret = bmesh.ops.bevel(bm, geom=edges, offset=min(bevel, min(sx, sy, sz) * 0.35),
                                segments=2, affect="EDGES", clamp_overlap=True)
        verts = [v for v in b_ret["verts"] if v.is_valid]
    if rot_euler is not None:
        m = Euler(rot_euler, "XYZ").to_matrix()
        for v in verts:
            v.co = m @ v.co
    for v in verts:
        v.co.x += cx
        v.co.y += cy
        v.co.z += cz
    faces = list({f for v in verts for f in v.link_faces})
    for f in faces:
        f.material_index = mat_idx
        f.smooth = False
    box_project_uvs(bm, uvl, 0.65, faces)
    return faces


def add_beam_between(bm, uvl, p0, p1, width, thickness, bevel=0.006, mat_idx=0):
    v0, v1 = Vector(p0), Vector(p1)
    d = v1 - v0
    length = d.length
    if length < 1e-5:
        return
    mid = (v0 + v1) * 0.5
    q = d.to_track_quat("Y", "Z")
    add_chamfered_box(bm, uvl, mid, (width, length, thickness), bevel=bevel, mat_idx=mat_idx, rot_euler=q.to_euler())


def add_stout_u_grab(bm, uvl, p1_wall, p2_wall, out_dir, depth=0.072, tube_r=0.017, mat_idx=0):
    """Stout, compact U-bar grab handle with heavy welded mounting pads (Ref 1 & Ref 2)."""
    pt = Vector(p1_wall)
    pb = Vector(p2_wall)
    od = Vector(out_dir).normalized()
    pt_out = pt + od * depth
    pb_out = pb + od * depth
    # Heavy welded base mounting plates
    add_cylinder_between(bm, uvl, pt - od * 0.008, pt + od * 0.016, tube_r * 1.95, tube_r * 1.80, seg=10, mat_idx=mat_idx)
    add_cylinder_between(bm, uvl, pb - od * 0.008, pb + od * 0.016, tube_r * 1.95, tube_r * 1.80, seg=10, mat_idx=mat_idx)
    # Stout U-bar legs & cross-bar
    add_cylinder_between(bm, uvl, pt, pt_out, tube_r, tube_r, seg=12, mat_idx=mat_idx)
    add_cylinder_between(bm, uvl, pb, pb_out, tube_r, tube_r, seg=12, mat_idx=mat_idx)
    add_cylinder_between(bm, uvl, pt_out, pb_out, tube_r, tube_r, seg=12, mat_idx=mat_idx)
    for corner in (pt_out, pb_out):
        ret = bmesh.ops.create_icosphere(bm, subdivisions=2, radius=tube_r * 1.03)
        for v in ret["verts"]:
            v.co += corner
        fs = list({f for v in ret["verts"] for f in v.link_faces})
        for f in fs:
            f.material_index = mat_idx
            f.smooth = True
        box_project_uvs(bm, uvl, 1.0, fs)


def add_radome_gusset_bracket(bm, uvl, base_pt, out_v, tang_v, depth=0.095, width=0.145, mat_idx=1):
    """Open U-loop radome climbing bracket with crisp dark shadow gasket & steel bolts for high readability (Ref 1!)."""
    q_wall = out_v.to_track_quat("Y", "Z")
    # Subtle recessed dark shadow/gasket backer plate right against radome wall for crisp edge-AO separation
    add_chamfered_box(bm, uvl, base_pt + out_v * 0.004, (width + 0.048, 0.010, 0.064),
                      bevel=0.002, mat_idx=5, rot_euler=q_wall.to_euler())
    # Painted white wall mounting base flange with twin steel bolts
    add_chamfered_box(bm, uvl, base_pt + out_v * 0.012, (width + 0.036, 0.014, 0.052),
                      bevel=0.003, mat_idx=mat_idx, rot_euler=q_wall.to_euler())
    for sign in (-0.5, +0.5):
        bp = base_pt + tang_v * (sign * (width + 0.012)) + out_v * 0.018
        add_cylinder_between(bm, uvl, bp, bp + out_v * 0.010, 0.007, 0.006, seg=6, mat_idx=5, smooth=False)
    # Open tubular U-loop grab handle (clear daylight cutout inside the loop!)
    p_l0 = base_pt - tang_v * (width * 0.45) + out_v * 0.015
    p_r0 = base_pt + tang_v * (width * 0.45) + out_v * 0.015
    p_l1 = p_l0 + out_v * (depth - 0.015)
    p_r1 = p_r0 + out_v * (depth - 0.015)
    add_cylinder_between(bm, uvl, p_l0, p_l1, 0.012, 0.012, seg=10, mat_idx=mat_idx)
    add_cylinder_between(bm, uvl, p_r0, p_r1, 0.012, 0.012, seg=10, mat_idx=mat_idx)
    add_cylinder_between(bm, uvl, p_l1, p_r1, 0.013, 0.013, seg=10, mat_idx=mat_idx)
    # Small triangular top/bottom gusset ribs on the two side legs (leaving center loop 100% open!)
    for sign in (-0.45, +0.45):
        gp = base_pt + tang_v * (sign * width) + out_v * (depth * 0.45)
        add_chamfered_box(bm, uvl, gp, (0.016, depth * 0.65, 0.034), bevel=0.003, mat_idx=mat_idx, rot_euler=q_wall.to_euler())


def add_bolt_ring_z(bm, uvl, z, radius, count=24, bolt_r=0.016, bolt_h=0.018, center=(0.0, 0.0), mat_idx=5):
    cx, cy = center
    for k in range(count):
        a = 2.0 * math.pi * k / count
        bx = cx + radius * math.cos(a)
        by = cy + radius * math.sin(a)
        add_cylinder_between(bm, uvl, (bx, by, z), (bx, by, z + bolt_h), bolt_r, bolt_r * 0.90,
                             seg=6, mat_idx=mat_idx, smooth=False)


def add_bolt_ring_y(bm, uvl, y, radius, count=16, bolt_r=0.010, bolt_h=0.014, center=(0.0, 0.0), mat_idx=5):
    cx, cz = center
    for k in range(count):
        a = 2.0 * math.pi * k / count
        bx = cx + radius * math.cos(a)
        bz = cz + radius * math.sin(a)
        add_cylinder_between(bm, uvl, (bx, y, bz), (bx, y + bolt_h, bz), bolt_r, bolt_r * 0.90,
                             seg=6, mat_idx=mat_idx, smooth=False)


def make_obj(name, bm, mats, parent=None, location=(0.0, 0.0, 0.0)):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    # Crisp hard-surface edge split on sharp corners (> 38 deg) so flat caps & machined flanges NEVER pinch!
    sharp_edges = [
        e for e in bm.edges
        if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(38.0)
    ]
    if sharp_edges:
        bmesh.ops.split_edges(bm, edges=sharp_edges)
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    for m in mats:
        mesh.materials.append(m)
    obj = bpy.data.objects.new(name, mesh)
    obj.location = location
    bpy.context.scene.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


# ================================================================ 1. CIWS_Base (Low-Profile Bolted Deck Turntable Ring)
def build_base(mats):
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")

    # Authentic low-profile circular bolted deck mounting flange & bearing race (Z = 0.00..0.20 m, Ref 1 & 2!)
    base_prof = [
        (0.000, R_BASE + 0.02),   # Wide bolted deck flange D = 1.90 m
        (0.045, R_BASE + 0.02),
        (0.055, R_BASE - 0.03),
        (0.060, 0.875),           # Low-profile turntable bearing drum
        (0.165, 0.875),
        (0.180, 0.895),           # Slew-bearing race lip
        (0.200, 0.860),
    ]
    add_loft_z(bm, uvl, base_prof, seg=64, mat_idx=0, cap_start=True, cap_end=True, smooth=True)

    # 28 painted deck mounting hex bolts around bottom flange
    add_bolt_ring_z(bm, uvl, 0.045, R_BASE - 0.012, count=28, bolt_r=0.017, bolt_h=0.022, mat_idx=5)

    return make_obj("CIWS_Base", bm, mats, parent=None, location=(0.0, 0.0, 0.0))


# ================================================================ 2. CIWS_Train (Azimuth Carriage & Flared Twin Yoke Arms)
def add_radiused_hatch(bm, uvl, x_wall, side_sign, y_center, z_center, w_bot, w_top, height,
                       bevel_r=0.045, tilt_x=0.0):
    """Radiused-corner naval access hatch with perimeter flange, bolt ring, twin hinges & latch dog (Ref 2!)."""
    s = side_sign
    # Build 2D rounded trapezoid profile in YZ plane and extrude outward along s*X
    hw_b, hw_t, hh = w_bot * 0.5, w_top * 0.5, height * 0.5
    r = min(bevel_r, hh * 0.35)

    def rounded_trap_pts(inset=0.0):
        wb = hw_b - inset
        wt = hw_t - inset
        h = hh - inset
        ri = max(r - inset * 0.6, 0.008)
        corners = [
            (-wb + ri, -h + ri, math.pi, 1.5 * math.pi),
            (+wb - ri, -h + ri, 1.5 * math.pi, 2.0 * math.pi),
            (+wt - ri, +h - ri, 0.0, 0.5 * math.pi),
            (-wt + ri, +h - ri, 0.5 * math.pi, math.pi),
        ]
        pts = []
        for cy_c, cz_c, a0, a1 in corners:
            for j in range(4):
                a = a0 + (a1 - a0) * (j / 3.0)
                pts.append((y_center + cy_c + ri * math.cos(a), z_center + cz_c + ri * math.sin(a)))
        return pts

    def extrude_plate(pts_yz, x0, x1, mat_idx=0):
        r0, r1 = [], []
        for py, pz in pts_yz:
            dx = (pz - z_center) * tilt_x
            r0.append(bm.verts.new((s * (x0 + dx), py, pz)))
            r1.append(bm.verts.new((s * (x1 + dx), py, pz)))
        if s < 0:
            r0, r1 = list(reversed(r0)), list(reversed(r1))
        fs = []
        n = len(r0)
        for k in range(n):
            kn = (k + 1) % n
            f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
            f.material_index = mat_idx
            f.smooth = False
            fs.append(f)
        cap = bm.faces.new(r1)
        cap.material_index = mat_idx
        cap.smooth = False
        fs.append(cap)
        box_project_uvs(bm, uvl, 0.7, fs)

    outer_pts = rounded_trap_pts(0.0)
    inner_pts = rounded_trap_pts(0.032)
    extrude_plate(outer_pts, x_wall - 0.005, x_wall + 0.020, mat_idx=0)
    extrude_plate(inner_pts, x_wall + 0.018, x_wall + 0.034, mat_idx=0)

    # Perimeter painted bolt heads around outer flange
    bolt_pts = rounded_trap_pts(0.015)
    for idx in range(0, len(bolt_pts), 2):
        py, pz = bolt_pts[idx]
        dx = (pz - z_center) * tilt_x
        add_cylinder_between(bm, uvl,
                             (s * (x_wall + dx + 0.018), py, pz),
                             (s * (x_wall + dx + 0.028), py, pz),
                             0.007, 0.006, seg=6, mat_idx=5, smooth=False)

    # Heavy twin knuckle hinges on forward edge (+Y)
    w_mid = (hw_b + hw_t) * 0.5
    for dz in (-hh * 0.45, +hh * 0.45):
        dx = dz * tilt_x
        add_chamfered_box(bm, uvl, (s * (x_wall + dx + 0.030), y_center + w_mid - 0.01, z_center + dz),
                          (0.034, 0.056, 0.044), bevel=0.006, mat_idx=0)
        add_cylinder_between(bm, uvl,
                             (s * (x_wall + dx + 0.044), y_center + w_mid + 0.005, z_center + dz - 0.026),
                             (s * (x_wall + dx + 0.044), y_center + w_mid + 0.005, z_center + dz + 0.026),
                             0.009, 0.009, seg=8, mat_idx=5)

    # Heavy latch dog on aft edge (-Y)
    add_chamfered_box(bm, uvl, (s * (x_wall + 0.036), y_center - w_mid + 0.01, z_center),
                      (0.028, 0.048, 0.095), bevel=0.006, mat_idx=5)


def build_yoke_arm(bm, uvl, side_sign):
    """Sculpted Haze-Gray yoke arm with outward lower knee flare, 3 stacked radiused hatches & stout U-bars."""
    s = side_sign
    # Loft 6 vertical cross-sections from Z=0.24 up to softened trunnion crown Z=2.36:
    # Includes outward stepped lower knee flare/skirt at Z=0.24..0.72 (Ref 1 & Ref 2!)
    sections = [
        (0.24, 0.56, 0.96, -0.72, +0.66, 0.08),  # Wide flared base skirt directly on turntable!
        (0.66, 0.56, 0.94, -0.68, +0.62, 0.08),  # Knee flare top
        (0.80, 0.56, 0.85, -0.63, +0.56, 0.07),  # Crisp inward step above lower skirt
        (1.58, 0.56, 0.82, -0.55, +0.50, 0.07),  # Mid yoke wall
        (2.22, 0.56, 0.78, -0.47, +0.44, 0.08),  # Upper shoulder
        (2.36, 0.61, 0.73, -0.39, +0.36, 0.08),  # Softened rounded/beveled crown
    ]

    rings = []
    for z, xi, xo, ya, yf, ch in sections:
        pts_2d = [
            (s * xi, ya + ch),
            (s * (xi + ch * 0.65), ya),
            (s * (xo - ch), ya),
            (s * xo, ya + ch),
            (s * xo, yf - ch),
            (s * (xo - ch), yf),
            (s * (xi + ch * 0.65), yf),
            (s * xi, yf - ch),
        ]
        if s < 0:
            pts_2d = list(reversed(pts_2d))
        rings.append([bm.verts.new((x, y, z)) for (x, y) in pts_2d])

    new_faces = []
    n = len(rings[0])
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for k in range(n):
            kn = (k + 1) % n
            f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
            f.material_index = 0
            f.smooth = False
            new_faces.append(f)
    f_bot = bm.faces.new(list(reversed(rings[0])))
    f_bot.material_index = 0
    f_top = bm.faces.new(rings[-1])
    f_top.material_index = 0
    new_faces.extend([f_bot, f_top])
    box_project_uvs(bm, uvl, 0.65, new_faces)

    # Vertical front & rear flange channels framing the yoke edges (Ref 1!)
    add_beam_between(bm, uvl, (s * 0.84, +0.55, 0.80), (s * 0.78, +0.43, 2.22), 0.048, 0.042, bevel=0.008, mat_idx=0)
    add_beam_between(bm, uvl, (s * 0.84, -0.62, 0.80), (s * 0.78, -0.46, 2.22), 0.048, 0.042, bevel=0.008, mat_idx=0)

    # ALL 3 stacked radiused-corner side access hatches (including lower trapezoidal skirt hatch, Ref 2!)
    add_radiused_hatch(bm, uvl, 0.800, s, -0.02, 1.92, 0.44, 0.40, 0.42, bevel_r=0.048, tilt_x=-0.055)
    add_radiused_hatch(bm, uvl, 0.835, s, -0.02, 1.24, 0.48, 0.45, 0.44, bevel_r=0.048, tilt_x=-0.040)
    add_radiused_hatch(bm, uvl, 0.945, s, -0.02, 0.46, 0.56, 0.48, 0.32, bevel_r=0.042, tilt_x=-0.045)

    # Stout, compact U-bar grab handles wrapped cleanly around front & rear corners (4 front, 4 rear, Ref 1 & 2!)
    rung_zs = (0.52, 1.02, 1.50, 1.98)
    for rz in rung_zs:
        if rz < 0.72:
            xo, yf, ya = 0.94, 0.63, -0.69
        else:
            t = (rz - 0.80) / (2.22 - 0.80)
            xo = 0.85 + t * (0.78 - 0.85)
            yf = 0.56 + t * (0.44 - 0.56)
            ya = -0.63 + t * (-0.47 - (-0.63))
        x_rung = s * (xo - 0.11)
        # Front compact stout U-bar
        add_stout_u_grab(bm, uvl,
                         (x_rung - s * 0.075, yf - 0.01, rz),
                         (x_rung + s * 0.075, yf - 0.01, rz),
                         (0.0, 1.0, 0.0), depth=0.072, tube_r=0.017, mat_idx=0)
        # Rear compact stout U-bar
        add_stout_u_grab(bm, uvl,
                         (x_rung - s * 0.075, ya + 0.01, rz),
                         (x_rung + s * 0.075, ya + 0.01, rz),
                         (0.0, -1.0, 0.0), depth=0.072, tube_r=0.017, mat_idx=0)

    # Inner trunnion bearing collar at Z = Z_TRUNNION (2.05 m)
    add_cylinder_between(bm, uvl, (s * 0.56, 0.0, Z_TRUNNION), (s * 0.47, 0.0, Z_TRUNNION),
                         0.155, 0.145, seg=24, mat_idx=0)
    add_cylinder_between(bm, uvl, (s * 0.47, 0.0, Z_TRUNNION), (s * 0.42, 0.0, Z_TRUNNION),
                         0.095, 0.095, seg=20, mat_idx=5)

    # Hydraulic elevation actuator cylinder tucked inside yoke wall
    add_cylinder_between(bm, uvl, (s * 0.50, +0.26, 0.62), (s * 0.50, +0.24, 1.52),
                         0.048, 0.048, seg=16, mat_idx=0)
    add_cylinder_between(bm, uvl, (s * 0.50, +0.24, 1.52), (s * 0.50, +0.22, 1.96),
                         0.025, 0.025, seg=14, mat_idx=12)
    add_chamfered_box(bm, uvl, (s * 0.51, +0.26, 0.60), (0.09, 0.10, 0.09), bevel=0.008, mat_idx=0)
    add_chamfered_box(bm, uvl, (s * 0.51, +0.22, 1.98), (0.09, 0.10, 0.09), bevel=0.008, mat_idx=0)

    # Yellow CAUTION placard on lower front-outer knee bevel (Ref 1 & Ref 2!)
    add_chamfered_box(bm, uvl, (s * 0.935, +0.52, 0.44), (0.010, 0.13, 0.10), bevel=0.002,
                      mat_idx=9, rot_euler=(0.0, 0.0, s * math.radians(-22)))


def build_train(mats, parent):
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")

    # Rotating turntable plate sitting directly on low-profile deck base (Z = 0.20..0.28 m)
    deck_prof = [
        (Z_BASE_TOP, 0.875),
        (Z_BASE_TOP + 0.015, 0.915),
        (Z_BASE_TOP + 0.070, 0.915),
        (Z_BASE_TOP + 0.085, 0.890),
    ]
    add_loft_z(bm, uvl, deck_prof, seg=64, mat_idx=0, cap_start=True, cap_end=True, smooth=True)

    # Low structural cross-beam tying the two flared yoke arms (Z=0.28..0.46, huge drum sweep clearance!)
    add_chamfered_box(bm, uvl, (0.0, -0.05, 0.36), (1.16, 0.98, 0.16), bevel=0.015, mat_idx=0)
    add_chamfered_box(bm, uvl, (0.0, -0.60, 0.48), (0.78, 0.30, 0.32), bevel=0.014, mat_idx=0)

    build_yoke_arm(bm, uvl, +1.0)
    build_yoke_arm(bm, uvl, -1.0)

    return make_obj("CIWS_Train", bm, mats, parent=parent, location=(0.0, 0.0, 0.0))


# ================================================================ 3. CIWS_Elev (Radome, FLIR, X-Truss, Ammo Drum, Feed Chute)
def build_radome(bm, uvl):
    """Matte off-white Ku-band radome (D=1.06 m, World Z_max=4.70 m) with fuller dome, draw latches & gusseted brackets."""
    cy = RADOME_Y
    z_dome_base = RADOME_Z0 + RADOME_CYL_H
    prof = [
        (RADOME_Z0, RADOME_R + 0.032),
        (RADOME_Z0 + 0.045, RADOME_R + 0.032),
        (RADOME_Z0 + 0.055, RADOME_R),
        (RADOME_Z0 + 0.65, RADOME_R),
        (RADOME_Z0 + 1.30, RADOME_R),
        (z_dome_base - 0.02, RADOME_R),
        (z_dome_base, RADOME_R),
    ]
    # Slightly fuller, shorter rounded dome cap above clamp ring (Ref 1 & Ref 2!)
    dome_steps = 22
    for i in range(1, dome_steps + 1):
        theta = (math.pi * 0.5) * (i / dome_steps)
        r = RADOME_R * (math.cos(theta) ** 0.92)
        z = z_dome_base + RADOME_DOME_H * (math.sin(theta) ** 0.94)
        prof.append((z, max(r, 0.0)))

    add_loft_z(bm, uvl, prof, seg=64, center=(0.0, cy), mat_idx=1,
               cap_start=True, cap_end=False, smooth=True, v_range=(RADOME_Z0, RADOME_TOP_Z))

    # Haze-Gray lower mounting flange collar beneath radome + painted bolt ring
    flange_prof = [
        (RADOME_Z0 - 0.045, RADOME_R + 0.044),
        (RADOME_Z0, RADOME_R + 0.044),
    ]
    add_loft_z(bm, uvl, flange_prof, seg=64, center=(0.0, cy), mat_idx=0, cap_start=True, cap_end=True, smooth=True)
    add_bolt_ring_z(bm, uvl, RADOME_Z0 + 0.045, RADOME_R + 0.016, count=28, bolt_r=0.010, bolt_h=0.013,
                    center=(0.0, cy), mat_idx=5)

    # Bold circumferential bolted flange ring & heavy draw latches with crisp dark gasket line (Ref 1 & Ref 2!)
    z_ring = z_dome_base - 0.06
    # Subtle dark rubber gasket seam right under the clamp band for crisp readability against white radome
    add_loft_z(bm, uvl, [
        (z_ring - 0.022, RADOME_R + 0.010),
        (z_ring - 0.015, RADOME_R + 0.010),
    ], seg=64, center=(0.0, cy), mat_idx=5, smooth=True)
    ring_prof = [
        (z_ring - 0.015, RADOME_R - 0.002),
        (z_ring - 0.013, RADOME_R + 0.024),
        (z_ring + 0.013, RADOME_R + 0.024),
        (z_ring + 0.016, RADOME_R - 0.002),
    ]
    add_loft_z(bm, uvl, ring_prof, seg=64, center=(0.0, cy), mat_idx=1, smooth=True)
    # 8 heavy rectangular over-center draw latches + dark steel toggle levers & catch pins
    for k in range(8):
        a = 2.0 * math.pi * k / 8.0 + math.radians(22.5)
        px = (RADOME_R + 0.026) * math.cos(a)
        py = cy + (RADOME_R + 0.026) * math.sin(a)
        add_chamfered_box(bm, uvl, (px, py, z_ring), (0.032, 0.044, 0.084), bevel=0.005,
                          mat_idx=1, rot_euler=(0.0, 0.0, a))
        add_chamfered_box(bm, uvl, (px + 0.014 * math.cos(a), py + 0.014 * math.sin(a), z_ring - 0.012),
                          (0.016, 0.026, 0.056), bevel=0.003, mat_idx=11, rot_euler=(0.0, 0.0, a))

    # Crisp vertical seam flanges with dense hex bolt rows (Ref 1 & Ref 2!)
    for deg in (38.0, 218.0):
        a = math.radians(deg)
        fx = (RADOME_R + 0.012) * math.cos(a)
        fy = cy + (RADOME_R + 0.012) * math.sin(a)
        add_chamfered_box(bm, uvl, (fx, fy, (RADOME_Z0 + 0.06 + z_ring) * 0.5),
                          (0.026, 0.032, z_ring - RADOME_Z0 - 0.07), bevel=0.004,
                          mat_idx=1, rot_euler=(0.0, 0.0, a))
        for j in range(18):
            fz = RADOME_Z0 + 0.11 + j * ((z_ring - RADOME_Z0 - 0.20) / 17.0)
            bx = (RADOME_R + 0.022) * math.cos(a)
            by = cy + (RADOME_R + 0.022) * math.sin(a)
            add_cylinder_between(bm, uvl, (bx, by, fz),
                                 (bx + 0.009 * math.cos(a), by + 0.009 * math.sin(a), fz),
                                 0.008, 0.007, seg=6, mat_idx=5, smooth=False)

    # 5 Bold rectangular U-bracket climbing handles with side gusset plates on starboard radome (Ref 1!)
    a_climb = math.radians(16.0)
    out_v = Vector((math.cos(a_climb), math.sin(a_climb), 0.0))
    tang_v = Vector((-math.sin(a_climb), math.cos(a_climb), 0.0))
    for j in range(5):
        hz = RADOME_Z0 + 0.20 + j * 0.37
        base_pt = Vector((RADOME_R * out_v.x, cy + RADOME_R * out_v.y, hz))
        add_radome_gusset_bracket(bm, uvl, base_pt, out_v, tang_v, depth=0.095, width=0.145, mat_idx=1)

    # Upper front radome grab bail just below seam ring (Ref 1!)
    a_front = math.radians(78.0)
    out_f = Vector((math.cos(a_front), math.sin(a_front), 0.0))
    tang_f = Vector((-math.sin(a_front), math.cos(a_front), 0.0))
    base_f = Vector((RADOME_R * out_f.x, cy + RADOME_R * out_f.y, z_ring - 0.09))
    add_stout_u_grab(bm, uvl,
                     base_f - tang_f * 0.09,
                     base_f + tang_f * 0.09,
                     out_f, depth=0.068, tube_r=0.011, mat_idx=1)


def build_flir_turret(bm, uvl):
    """Multi-material Block 1B Port-Side Stabilized FLIR / EO-IR Turret & Haze-Gray Electronics Box (Ref 1 & 2!)."""
    cy = RADOME_Y - 0.08
    x_wall = -RADOME_R  # -0.53 m

    # 1. Heavy bolted radome mounting bracket assembly + twin diagonal stabilizer struts (Haze Gray & Tan)
    # Bolted radome wall saddle plate
    add_chamfered_box(bm, uvl, (x_wall - 0.03, cy, 0.94), (0.08, 0.42, 0.42), bevel=0.010, mat_idx=0)
    for dy in (-0.16, 0.0, +0.16):
        for dz in (-0.16, +0.16):
            add_cylinder_between(bm, uvl, (x_wall - 0.07, cy + dy, 0.94 + dz),
                                 (x_wall - 0.085, cy + dy, 0.94 + dz), 0.010, 0.009, seg=6, mat_idx=5, smooth=False)
    # Heavy circular rotary mounting flange collar (tan/khaki, matching Ref 2!)
    add_cylinder_between(bm, uvl, (x_wall - 0.06, cy, 0.94), (x_wall - 0.18, cy, 0.94),
                         0.20, 0.18, seg=32, mat_idx=10)
    # Twin diagonal tubular stabilizer struts anchoring bracket to radome wall (Ref 1 & 2!)
    add_cylinder_between(bm, uvl, (x_wall + 0.02, cy + 0.10, 1.32), (x_wall - 0.20, cy + 0.06, 1.06),
                         0.022, 0.020, seg=12, mat_idx=0)
    add_cylinder_between(bm, uvl, (x_wall + 0.02, cy - 0.10, 1.32), (x_wall - 0.20, cy - 0.06, 1.06),
                         0.022, 0.020, seg=12, mat_idx=0)

    # 2. Lower rectangular electronics / processor box in HAZE GRAY 5H (extended deeper front-to-back, Ref 2!)
    add_chamfered_box(bm, uvl, (x_wall - 0.24, cy - 0.14, 0.56), (0.26, 0.54, 0.20), bevel=0.012, mat_idx=0)
    # Circular Haze-Gray / light-gray front-port cover cap on electronics box (Ref 2!)
    add_cylinder_between(bm, uvl, (x_wall - 0.36, cy + 0.11, 0.60), (x_wall - 0.40, cy + 0.11, 0.60),
                         0.115, 0.110, seg=28, mat_idx=0)
    add_cylinder_between(bm, uvl, (x_wall - 0.40, cy + 0.11, 0.60), (x_wall - 0.415, cy + 0.11, 0.60),
                         0.095, 0.092, seg=24, mat_idx=1)
    # Dark charcoal connector ports & glands on top of electronics box
    for dy in (-0.18, -0.10, -0.02):
        add_cylinder_between(bm, uvl, (x_wall - 0.24, cy + dy, 0.65), (x_wall - 0.24, cy + dy, 0.73),
                             0.018, 0.015, seg=10, mat_idx=11)

    # 3. Stabilized 2-axis gimbal pedestal & yoke cradle in TAN / BEIGE-KHAKI (Ref 2!)
    gx, gy = x_wall - 0.28, cy + 0.02
    add_loft_z(bm, uvl, [
        (0.71, 0.140),
        (0.74, 0.152),
        (0.86, 0.152),
        (0.89, 0.132),
        (0.98, 0.132),
        (1.01, 0.142),
    ], seg=32, center=(gx, gy), mat_idx=10, cap_start=True, cap_end=True, smooth=True)
    # Dark charcoal rotary bearing seal ring
    add_loft_z(bm, uvl, [(0.865, 0.155), (0.888, 0.155)], seg=32, center=(gx, gy), mat_idx=11, smooth=True)
    # Tan/khaki horizontal yoke cradle & vertical trunnion arms
    add_chamfered_box(bm, uvl, (gx, gy, 1.03), (0.30, 0.20, 0.062), bevel=0.008, mat_idx=10)
    for sx in (-0.13, +0.13):
        add_chamfered_box(bm, uvl, (gx + sx, gy, 1.17), (0.052, 0.15, 0.25), bevel=0.008, mat_idx=10)
        # Side elevation bearing caps
        add_cylinder_between(bm, uvl, (gx + sx, gy, 1.22), (gx + sx + (0.038 if sx > 0 else -0.038), gy, 1.22),
                             0.055, 0.048, seg=18, mat_idx=11)

    # 4. FLIR / EO-IR Sensor Head in CREAM / OFF-WHITE with DARK CHARCOAL BOLTED BEZEL & SMOKED-COBALT DOME!
    hx, hy, hz = gx, gy + 0.04, 1.22
    # Cream outer optical barrel housing (ends cleanly behind bezel so full optical dome is unobstructed!)
    barrel_prof = [
        (hy - 0.06, 0.140),
        (hy + 0.142, 0.140),
    ]
    add_loft_y(bm, uvl, barrel_prof, seg=36, center=(hx, hz), mat_idx=2, cap_start=True, cap_end=False, smooth=True)

    # Thick DARK CHARCOAL bolted front optical bezel ring (Ref 1 & Ref 2!)
    bezel_prof = [
        (hy + 0.142, 0.144),
        (hy + 0.188, 0.144),
        (hy + 0.194, 0.134),
        (hy + 0.194, 0.114),
        (hy + 0.138, 0.112),
    ]
    add_loft_y(bm, uvl, bezel_prof, seg=36, center=(hx, hz), mat_idx=11, smooth=True)
    add_bolt_ring_y(bm, uvl, hy + 0.188, 0.128, count=12, bolt_r=0.006, bolt_h=0.008, center=(hx, hz), mat_idx=5)

    # Contoured curved top sun-hood visor arching over top half of bezel (Ref 1!)
    hood_segs = 14
    r_hood_in, r_hood_out = 0.144, 0.156
    y_h0, y_h1 = hy + 0.10, hy + 0.225
    hood_faces = []
    for k in range(hood_segs):
        a0 = math.radians(20.0 + 140.0 * k / hood_segs)
        a1 = math.radians(20.0 + 140.0 * (k + 1) / hood_segs)
        v00 = bm.verts.new((hx + r_hood_out * math.cos(a0), y_h0, hz + r_hood_out * math.sin(a0)))
        v01 = bm.verts.new((hx + r_hood_out * math.cos(a1), y_h0, hz + r_hood_out * math.sin(a1)))
        v10 = bm.verts.new((hx + r_hood_out * math.cos(a0), y_h1, hz + r_hood_out * math.sin(a0)))
        v11 = bm.verts.new((hx + r_hood_out * math.cos(a1), y_h1, hz + r_hood_out * math.sin(a1)))
        u00 = bm.verts.new((hx + r_hood_in * math.cos(a0), y_h0, hz + r_hood_in * math.sin(a0)))
        u01 = bm.verts.new((hx + r_hood_in * math.cos(a1), y_h0, hz + r_hood_in * math.sin(a1)))
        u10 = bm.verts.new((hx + r_hood_in * math.cos(a0), y_h1, hz + r_hood_in * math.sin(a0)))
        u11 = bm.verts.new((hx + r_hood_in * math.cos(a1), y_h1, hz + r_hood_in * math.sin(a1)))
        for verts_f in ((v00, v01, v11, v10), (u10, u11, u01, u00), (v10, v11, u11, u10)):
            f = bm.faces.new(verts_f)
            f.material_index = 2
            f.smooth = True
            hood_faces.append(f)
    box_project_uvs(bm, uvl, 0.8, hood_faces)

    # Recessed dark smoked-cobalt reflective optical glass dome (Ref 1!)
    optic_prof = [
        (hy + 0.135, 0.112),
        (hy + 0.147, 0.088),
        (hy + 0.155, 0.050),
        (hy + 0.158, 0.0),
    ]
    add_loft_y(bm, uvl, optic_prof, seg=32, center=(hx, hz), mat_idx=8, smooth=True)

    # Rear cream sensor / cooler housing with recessed dark cooling vents & fasteners (Ref 2!)
    add_chamfered_box(bm, uvl, (hx, hy - 0.17, hz + 0.01), (0.23, 0.30, 0.24), bevel=0.014, mat_idx=2)
    # Recessed dark cooling louver bay on port side of rear housing
    add_chamfered_box(bm, uvl, (hx - 0.114, hy - 0.18, hz + 0.02), (0.016, 0.15, 0.13), bevel=0.004, mat_idx=11)
    for vz in (-0.04, -0.01, +0.02, +0.05):
        add_chamfered_box(bm, uvl, (hx - 0.122, hy - 0.18, hz + 0.02 + vz), (0.008, 0.13, 0.012), bevel=0.002, mat_idx=5)
    # Rear dark connector bulkhead plate
    add_chamfered_box(bm, uvl, (hx, hy - 0.322, hz), (0.15, 0.016, 0.15), bevel=0.004, mat_idx=11)

    # Smooth 16-segment curved flexible black umbilical hose (cubic Bezier from FLIR rear to electronics box!)
    p0 = Vector((hx - 0.03, hy - 0.32, hz - 0.05))
    p1 = Vector((hx - 0.11, hy - 0.44, hz - 0.18))
    p2 = Vector((hx - 0.09, hy - 0.38, 0.72))
    p3 = Vector((x_wall - 0.24, cy - 0.22, 0.65))
    hose_pts = []
    for i in range(17):
        t = i / 16.0
        mt = 1.0 - t
        pt = (mt**3) * p0 + 3 * (mt**2) * t * p1 + 3 * mt * (t**2) * p2 + (t**3) * p3
        hose_pts.append(pt)
    add_smooth_tube(bm, uvl, hose_pts, radius=0.016, seg=12, mat_idx=11)


def build_x_truss_cradle(bm, uvl):
    """Open X-truss gun shroud with chamfered cheeks, chin bevel, filleted gussets & interior breech (Ref 1 & 2!)."""
    xw = 0.37
    z_top = 0.18
    z_bot = -0.24
    y_aft = -0.06
    y_fwd = 0.72
    y_nose = BARREL_Y0  # +0.84 m

    # Twin side X-truss frames (port & starboard)
    for s in (-1.0, +1.0):
        x = s * xw
        # Heavy top & bottom longitudinal box-girder rails
        add_beam_between(bm, uvl, (x, y_aft - 0.30, z_top), (x, y_fwd, z_top), 0.056, 0.066, bevel=0.008, mat_idx=0)
        add_beam_between(bm, uvl, (x, y_aft - 0.30, z_bot), (x, y_fwd, z_bot), 0.056, 0.066, bevel=0.008, mat_idx=0)
        # Front & rear vertical posts
        add_beam_between(bm, uvl, (x, y_aft, z_bot), (x, y_aft, z_top), 0.056, 0.076, bevel=0.008, mat_idx=0)
        add_beam_between(bm, uvl, (x, y_fwd, z_bot), (x, y_fwd, z_top), 0.056, 0.074, bevel=0.008, mat_idx=0)
        # Signature thick diagonal X-brace struts!
        add_beam_between(bm, uvl, (x, y_aft + 0.02, z_bot + 0.02), (x, y_fwd - 0.02, z_top - 0.02),
                         0.050, 0.066, bevel=0.008, mat_idx=0)
        add_beam_between(bm, uvl, (x, y_aft + 0.02, z_top - 0.02), (x, y_fwd - 0.02, z_bot + 0.02),
                         0.050, 0.066, bevel=0.008, mat_idx=0)
        # Thickened/filleted center X-gusset & 4 corner gusset plates
        add_chamfered_box(bm, uvl, (x, (y_aft + y_fwd) * 0.5, (z_bot + z_top) * 0.5),
                          (0.056, 0.16, 0.14), bevel=0.012, mat_idx=0)
        for gy, gz in ((y_aft + 0.05, z_top - 0.04), (y_aft + 0.05, z_bot + 0.04),
                       (y_fwd - 0.05, z_top - 0.04), (y_fwd - 0.05, z_bot + 0.04)):
            add_chamfered_box(bm, uvl, (x, gy, gz), (0.054, 0.10, 0.09), bevel=0.010, mat_idx=0)

        # Clean planar chamfered front side cheek (exact non-overlapping flat-shaded panel, zero diagonal creases!)
        add_beam_between(bm, uvl, (x, y_fwd, z_top), (s * 0.22, y_nose - 0.01, z_top - 0.02),
                         0.052, 0.064, bevel=0.004, mat_idx=0)
        add_beam_between(bm, uvl, (x, y_fwd, z_bot), (s * 0.22, y_nose - 0.01, z_bot + 0.06),
                         0.052, 0.064, bevel=0.004, mat_idx=0)
        add_beam_between(bm, uvl, (x * 0.96, y_fwd + 0.01, BARREL_Z), (s * 0.23, y_nose - 0.02, BARREL_Z),
                         0.038, 0.34, bevel=0.003, mat_idx=0)

    # Top deck plate under radome & rear bulkhead
    add_chamfered_box(bm, uvl, (0.0, -0.10, z_top + 0.01), (xw * 2.04, 0.86, 0.056), bevel=0.008, mat_idx=0)
    add_chamfered_box(bm, uvl, (0.0, -0.36, (z_top + z_bot) * 0.5), (xw * 2.02, 0.07, z_top - z_bot), bevel=0.008, mat_idx=0)
    add_chamfered_box(bm, uvl, (0.0, y_fwd, z_bot), (xw * 2.02, 0.072, 0.064), bevel=0.008, mat_idx=0)
    add_chamfered_box(bm, uvl, (0.0, y_fwd, z_top), (xw * 2.02, 0.072, 0.064), bevel=0.008, mat_idx=0)

    # Angled underside chin bevel sloping cleanly up from bottom cross-bar (y_fwd) to nose bulkhead (Ref 1 & 2!)
    add_beam_between(bm, uvl, (0.0, y_fwd, z_bot), (0.0, y_nose - 0.02, z_bot + 0.07),
                     0.46, 0.065, bevel=0.006, mat_idx=0)

    # Faceted front gun-mount bulkhead plate around barrel exit
    add_chamfered_box(bm, uvl, (0.0, y_nose - 0.025, BARREL_Z + 0.01), (0.45, 0.065, 0.36), bevel=0.010, mat_idx=0)

    # Crisp flat-stepped machined gunmetal bearing flange collar (sharp edges split cleanly, zero wavy torus look!)
    collar_prof = [
        (y_nose - 0.010, 0.164),
        (y_nose + 0.026, 0.164),
        (y_nose + 0.026, 0.144),
        (y_nose + 0.042, 0.144),
        (y_nose + 0.042, 0.114),
        (y_nose - 0.030, 0.114),
    ]
    add_loft_y(bm, uvl, collar_prof, seg=40, center=(0.0, BARREL_Z), mat_idx=3, smooth=True)
    add_bolt_ring_y(bm, uvl, y_nose + 0.026, 0.153, count=12, bolt_r=0.007, bolt_h=0.009,
                    center=(0.0, BARREL_Z), mat_idx=11)

    # Visible interior M61A1 Vulcan breech housing, delinker feeder & machined steel guide rails inside X-truss!
    recv_prof = [
        (-0.30, 0.148),
        (0.28, 0.148),
        (0.36, 0.125),
        (0.68, 0.125),
    ]
    add_loft_y(bm, uvl, recv_prof, seg=24, center=(0.0, BARREL_Z), mat_idx=3, cap_start=True, cap_end=True, smooth=True)
    # Brushed-steel internal receiver stiffening ribs & hydraulic drive motor visible through triangular cutouts!
    for ry in (0.05, 0.25, 0.45, 0.62):
        add_loft_y(bm, uvl, [(ry - 0.02, 0.156), (ry + 0.02, 0.156)], seg=20, center=(0.0, BARREL_Z), mat_idx=12, smooth=True)
    for sx in (-0.17, +0.17):
        add_cylinder_between(bm, uvl, (sx, -0.02, BARREL_Z - 0.08), (sx, 0.64, BARREL_Z - 0.08), 0.038, 0.038, seg=14, mat_idx=12)
        add_cylinder_between(bm, uvl, (sx, 0.02, BARREL_Z + 0.07), (sx, 0.56, BARREL_Z + 0.07), 0.028, 0.028, seg=12, mat_idx=5)

    # Trunnion side drive-hub bosses connecting cradle to yoke arms
    for s in (-1.0, +1.0):
        add_cylinder_between(bm, uvl, (s * 0.36, 0.0, 0.0), (s * 0.47, 0.0, 0.0), 0.145, 0.135, seg=24, mat_idx=0)


def build_ammo_drum_and_feed_chute(bm, uvl):
    """Under-slung 1,550-round ammo drum with solid stepped Haze Gray hub & framed dark-steel linkless feed chute."""
    # 1. Main cylindrical ammo drum (D = 0.72 m, L = 1.05 m)
    drum_prof = [
        (DRUM_Y_AFT, DRUM_R - 0.03),
        (DRUM_Y_AFT + 0.025, DRUM_R),
        (DRUM_Y_AFT + 0.30, DRUM_R),
        (DRUM_Y_AFT + 0.32, DRUM_R + 0.016),
        (DRUM_Y_AFT + 0.36, DRUM_R + 0.016),
        (DRUM_Y_AFT + 0.38, DRUM_R),
        (DRUM_Y_FWD - 0.24, DRUM_R),
        (DRUM_Y_FWD - 0.22, DRUM_R + 0.016),
        (DRUM_Y_FWD - 0.18, DRUM_R + 0.016),
        (DRUM_Y_FWD - 0.16, DRUM_R),
        (DRUM_Y_FWD - 0.02, DRUM_R),
        (DRUM_Y_FWD, DRUM_R - 0.022),
    ]
    add_loft_y(bm, uvl, drum_prof, seg=48, center=(0.0, DRUM_Z), mat_idx=0, cap_start=True, cap_end=True, smooth=True, world_uv=True)

    # Rear endcap bolted inspection plate
    add_cylinder_between(bm, uvl, (0.0, DRUM_Y_AFT, DRUM_Z), (0.0, DRUM_Y_AFT - 0.035, DRUM_Z),
                         0.24, 0.22, seg=32, mat_idx=0)
    add_bolt_ring_y(bm, uvl, DRUM_Y_AFT - 0.040, 0.19, count=12, bolt_r=0.009, bolt_h=0.010,
                    center=(0.0, DRUM_Z), mat_idx=5)

    # CRISP FLAT-STEPPED MACHINED HAZE GRAY FRONT ENDCAP HUB (zero pinched navel dimple — sharp edges split cleanly!)
    add_cylinder_between(bm, uvl, (0.0, DRUM_Y_FWD - 0.005, DRUM_Z), (0.0, DRUM_Y_FWD + 0.038, DRUM_Z),
                         0.305, 0.295, seg=44, mat_idx=0)
    add_cylinder_between(bm, uvl, (0.0, DRUM_Y_FWD + 0.038, DRUM_Z), (0.0, DRUM_Y_FWD + 0.058, DRUM_Z),
                         0.262, 0.256, seg=44, mat_idx=0)
    add_cylinder_between(bm, uvl, (0.0, DRUM_Y_FWD + 0.058, DRUM_Z), (0.0, DRUM_Y_FWD + 0.076, DRUM_Z),
                         0.118, 0.112, seg=32, mat_idx=0)
    # Flat machined central spindle cap & bolted retainer ring (no pinched dimple!)
    add_cylinder_between(bm, uvl, (0.0, DRUM_Y_FWD + 0.076, DRUM_Z), (0.0, DRUM_Y_FWD + 0.088, DRUM_Z),
                         0.062, 0.058, seg=24, mat_idx=5)
    add_bolt_ring_y(bm, uvl, DRUM_Y_FWD + 0.038, 0.278, count=16, bolt_r=0.008, bolt_h=0.010,
                    center=(0.0, DRUM_Z), mat_idx=5)
    add_bolt_ring_y(bm, uvl, DRUM_Y_FWD + 0.076, 0.090, count=6, bolt_r=0.006, bolt_h=0.008,
                    center=(0.0, DRUM_Z), mat_idx=5)

    # Angled rectangular feed-drive transfer gearbox on lower-port quadrant of front drum face (Ref 1!)
    gb_center = (-0.17, DRUM_Y_FWD + 0.085, DRUM_Z + 0.01)
    add_chamfered_box(bm, uvl, gb_center, (0.21, 0.13, 0.25),
                      bevel=0.010, mat_idx=0, rot_euler=(0.0, math.radians(-26), 0.0))
    # Heavy bolted dark-steel feed exit boot/socket angled right into the chute entry (ZERO gap!)
    add_chamfered_box(bm, uvl, (-0.23, DRUM_Y_FWD + 0.02, DRUM_Z - 0.13), (0.16, 0.21, 0.14),
                      bevel=0.008, mat_idx=3, rot_euler=(0.0, math.radians(-32), 0.0))
    # Small brass hydraulic fitting on gearbox top
    add_cylinder_between(bm, uvl, (-0.13, DRUM_Y_FWD + 0.09, DRUM_Z + 0.14),
                         (-0.13, DRUM_Y_FWD + 0.13, DRUM_Z + 0.17), 0.013, 0.011, seg=8, mat_idx=6)

    # Twin mounting suspension straps attaching ammo drum to bottom of X-truss cradle
    for sy in (DRUM_Y_AFT + 0.22, DRUM_Y_FWD - 0.16):
        for sx in (-0.28, +0.28):
            add_beam_between(bm, uvl, (sx, sy, -0.24), (sx * 0.92, sy, DRUM_Z + 0.26),
                             0.055, 0.045, bevel=0.005, mat_idx=0)

    # 2. Framed dark-steel linkless feed chute seated 100% seamlessly into transfer box boot -> under drum -> into receiver!
    num_links = 44
    r_chute = DRUM_R + 0.072  # ~0.432 m orbital radius tightly hugging drum
    rail_pts_fwd, rail_pts_aft = [], []

    for i in range(num_links):
        t = i / (num_links - 1)
        # Sweep starts right INSIDE the transfer box boot (-126 deg, pulled inward to boot center!)
        # and wraps smoothly under the drum (-90 deg) and up starboard side (+56 deg) into gun receiver!
        ang = math.radians(-128.0 + t * 184.0)
        # Smoothly blend radial distance from inside the transfer boot (t=0..0.14) onto r_chute!
        if t < 0.16:
            b_in = (1.0 - t / 0.16) ** 1.5
            r_cur = r_chute * (1.0 - 0.38 * b_in)
            cx = r_cur * math.cos(ang) - 0.04 * b_in
            cz = DRUM_Z + r_cur * math.sin(ang) + 0.05 * b_in
            cy = (DRUM_Y_FWD + 0.01) * (1.0 - t) + 0.08 * t
        else:
            cx = r_chute * math.cos(ang)
            cz = DRUM_Z + r_chute * math.sin(ang)
            cy = (DRUM_Y_FWD + 0.01) * (1.0 - t) + 0.08 * t

        # Smoothly tuck top end into gun receiver feed port
        if t > 0.74:
            blend = ((t - 0.74) / 0.26) ** 1.4
            cx = cx * (1.0 - blend * 0.58)
            cz += blend * 0.22

        nx, nz = math.cos(ang), math.sin(ang)
        tang_ang = ang + math.pi * 0.5

        # Outer dark-steel side guide rail points (framing the recessed cartridges all the way into the boot!)
        rail_pts_fwd.append((cx + nx * 0.026, cy + 0.084, cz + nz * 0.026))
        rail_pts_aft.append((cx + nx * 0.026, cy - 0.084, cz + nz * 0.026))

        # Dark-steel articulated chute backing link & cross-ribs
        add_chamfered_box(bm, uvl, (cx - nx * 0.008, cy, cz - nz * 0.008), (0.026, 0.178, 0.032),
                          bevel=0.003, mat_idx=3, rot_euler=(0.0, -tang_ang, 0.0))

        # 20 mm cartridge recessed cleanly INSIDE the dark steel chute rails (brass casing + olive-green tip)
        px = cx + nx * 0.015
        pz = cz + nz * 0.015
        add_cylinder_between(bm, uvl, (px, cy - 0.066, pz), (px, cy + 0.014, pz),
                             0.0095, 0.0092, seg=8, mat_idx=6, smooth=True)
        add_cylinder_between(bm, uvl, (px, cy + 0.014, pz), (px, cy + 0.058, pz),
                             0.0090, 0.0066, seg=8, mat_idx=7, smooth=True)
        add_cylinder_between(bm, uvl, (px, cy + 0.058, pz), (px, cy + 0.074, pz),
                             0.0066, 0.0018, seg=8, mat_idx=7, smooth=True)

    # Continuous dark-steel framing side rails along both edges of the linkless feed chute!
    add_smooth_tube(bm, uvl, rail_pts_fwd, radius=0.013, seg=8, mat_idx=11)
    add_smooth_tube(bm, uvl, rail_pts_aft, radius=0.013, seg=8, mat_idx=11)


def build_elev(mats, parent):
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")

    build_radome(bm, uvl)
    build_flir_turret(bm, uvl)
    build_x_truss_cradle(bm, uvl)
    build_ammo_drum_and_feed_chute(bm, uvl)

    return make_obj("CIWS_Elev", bm, mats, parent=parent, location=(0.0, 0.0, Z_TRUNNION))


# ================================================================ 4. CIWS_Barrels (6-Barrel M61A1 20mm Vulcan)
def build_barrels(mats, parent):
    """6-barrel M61A1 20mm Vulcan in satin Parkerized gunmetal with clear inter-barrel gaps & dark rifled bores."""
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")

    r_cluster = 0.068  # Bolt-circle radius giving clear daylight gaps between all 6 barrels!
    for k in range(6):
        a = math.radians(30.0 + k * 60.0)
        bx = r_cluster * math.cos(a)
        bz = r_cluster * math.sin(a)
        # Thinned realistic 20mm barrel profile (R=0.0155 -> 0.0145 m) with solid dark steel rifled muzzle (Ref 2!)
        barrel_prof = [
            (-0.52, 0.0180),
            (0.06, 0.0180),
            (0.10, 0.0158),
            (BARREL_LEN - 0.010, 0.0148),
            (BARREL_LEN, 0.0136),          # Crisp chamfered dark-steel muzzle crown
            (BARREL_LEN, 0.0098),          # Solid steel bore lip
            (BARREL_LEN - 0.07, 0.0095),   # Deep dark recessed bore
        ]
        add_loft_y(bm, uvl, barrel_prof, seg=18, center=(bx, bz), mat_idx=3,
                   cap_start=True, cap_end=False, smooth=True)
        # Deep dark bore interior cap (no hollow gold rings!)
        add_cylinder_between(bm, uvl, (bx, BARREL_LEN - 0.072, bz), (bx, BARREL_LEN - 0.064, bz),
                             0.0096, 0.0096, seg=12, mat_idx=4, smooth=False)

    # Central slender rotor drive shaft (thinned so daylight passes cleanly between barrels!)
    add_cylinder_between(bm, uvl, (0.0, -0.52, 0.0), (0.0, BARREL_LEN - 0.04, 0.0),
                         0.022, 0.018, seg=16, mat_idx=3)

    # Mid-barrel stabilizer clamp (Y = 0.56..0.64 m)
    mid_prof = [
        (0.560, 0.082),
        (0.568, 0.092),
        (0.632, 0.092),
        (0.640, 0.082),
    ]
    add_loft_y(bm, uvl, mid_prof, seg=36, center=(0.0, 0.0), mat_idx=3, cap_start=True, cap_end=True, smooth=True)

    # Iconic perforated cylindrical muzzle clamp (Y = 1.06..1.50 m, satin Parkerized gunmetal)
    clamp_y0 = 1.06
    clamp_y1 = BARREL_LEN - 0.015
    clamp_r = 0.096
    clamp_prof = [
        (clamp_y0, clamp_r - 0.009),
        (clamp_y0 + 0.012, clamp_r),
        (clamp_y1 - 0.012, clamp_r),
        (clamp_y1, clamp_r - 0.007),
    ]
    add_loft_y(bm, uvl, clamp_prof, seg=48, center=(0.0, 0.0), mat_idx=3, cap_start=True, cap_end=True, smooth=True)

    # Deep dark recessed circular perforations with crisp gunmetal rims around muzzle clamp (Ref 1 & 2!)
    hole_ys = (1.12, 1.19, 1.26, 1.33, 1.40)
    for hy in hole_ys:
        for k in range(6):
            a = math.radians(k * 60.0)
            nx, nz = math.cos(a), math.sin(a)
            # Subtle chamfered outer port collar + deep recessed dark interior
            p_mid = (nx * (clamp_r - 0.016), hy, nz * (clamp_r - 0.016))
            p_out = (nx * (clamp_r + 0.0012), hy, nz * (clamp_r + 0.0012))
            add_cylinder_between(bm, uvl, p_mid, p_out, 0.017, 0.016, seg=14, mat_idx=4, smooth=False)

    return make_obj("CIWS_Barrels", bm, mats, parent=parent, location=(0.0, BARREL_Y0, BARREL_Z))


# ================================================================ 5. CIWS_Muzzle (Empty at Barrel Tip)
def build_muzzle_empty(parent):
    empty = bpy.data.objects.new("CIWS_Muzzle", None)
    empty.empty_display_type = "ARROWS"
    empty.empty_display_size = 0.25
    empty.location = (0.0, BARREL_Y0 + BARREL_LEN, BARREL_Z)
    bpy.context.scene.collection.objects.link(empty)
    empty.parent = parent
    return empty


# ================================================================ 6. CIWS_Far (Low-Poly Far LOD)
def build_far_lod(mats, parent):
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")

    # Low-profile turntable base
    add_loft_z(bm, uvl, [(0.0, R_BASE), (0.24, 0.88)], seg=12, mat_idx=0, cap_start=True, cap_end=True, smooth=True)
    # Twin flared yoke arms
    for s in (-1.0, +1.0):
        add_chamfered_box(bm, uvl, (s * 0.74, -0.04, 1.30), (0.30, 1.08, 2.08), bevel=0.0, mat_idx=0)
    # Radome
    z_db = Z_TRUNNION + RADOME_Z0 + RADOME_CYL_H
    r_prof = [(Z_TRUNNION + RADOME_Z0, RADOME_R), (z_db, RADOME_R)]
    for i in range(1, 5):
        th = (math.pi * 0.5) * (i / 4.0)
        r_prof.append((z_db + RADOME_DOME_H * math.sin(th), RADOME_R * math.cos(th)))
    add_loft_z(bm, uvl, r_prof, seg=12, center=(0.0, RADOME_Y), mat_idx=1, cap_start=True, smooth=True)
    # FLIR turret silhouette
    add_chamfered_box(bm, uvl, (-0.80, -0.18, Z_TRUNNION + 1.15), (0.28, 0.46, 0.38), bevel=0.0, mat_idx=2)
    add_chamfered_box(bm, uvl, (-0.77, -0.22, Z_TRUNNION + 0.56), (0.26, 0.52, 0.20), bevel=0.0, mat_idx=0)
    # Gun cradle, ammo drum & barrel cluster
    add_chamfered_box(bm, uvl, (0.0, 0.24, Z_TRUNNION - 0.02), (0.74, 1.08, 0.44), bevel=0.0, mat_idx=0)
    add_loft_y(bm, uvl, [(DRUM_Y_AFT, DRUM_R), (DRUM_Y_FWD, DRUM_R)], seg=10,
               center=(0.0, Z_TRUNNION + DRUM_Z), mat_idx=0, cap_start=True, cap_end=True, smooth=True)
    add_loft_y(bm, uvl, [(BARREL_Y0, 0.090), (BARREL_Y0 + BARREL_LEN, 0.095)], seg=10,
               center=(0.0, Z_TRUNNION + BARREL_Z), mat_idx=3, cap_start=True, cap_end=True, smooth=True)

    return make_obj("CIWS_Far", bm, mats, parent=parent, location=(0.0, 0.0, 0.0))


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
    lod0_faces = sum(
        len(o.data.polygons)
        for o in [root] + list(root.children_recursive)
        if o.type == "MESH" and not o.name.endswith("_Far")
    )
    far_faces = sum(
        len(o.data.polygons)
        for o in [root] + list(root.children_recursive)
        if o.type == "MESH" and o.name.endswith("_Far")
    )
    print(f"EXPORTED {path} (LOD0={lod0_faces} faces, Far={far_faces} faces)")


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
    sc.view_settings.exposure = -0.22

    world = bpy.data.worlds.new("StudioWorld")
    sc.world = world
    world.use_nodes = True
    nt = world.node_tree
    bg = nt.nodes["Background"]
    bg.inputs["Color"].default_value = (0.30, 0.42, 0.58, 1.0)
    bg.inputs["Strength"].default_value = 0.75

    bm_floor = bmesh.new()
    bmesh.ops.create_grid(bm_floor, x_segments=1, y_segments=1, size=18.0)
    m_floor = make_pbr_mat("StudioFloor", base_color=(0.24, 0.27, 0.31), rough=0.72, metal=0.05)
    floor_obj = make_obj("_StudioFloor", bm_floor, [m_floor], location=(0.0, 0.0, -0.002))

    def add_area(name, loc, target, energy, sx, sy, color=(1.0, 1.0, 1.0)):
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

    add_area("KeyLight",  (6.0, 5.5, 7.5),  (0.0, 0.0, 2.3), energy=1650, sx=4.0, sy=3.0, color=(1.0, 0.98, 0.94))
    add_area("FillLight", (-6.0, 3.5, 2.8), (0.0, 0.0, 2.2), energy=560,  sx=5.5, sy=4.0, color=(0.82, 0.90, 1.0))
    add_area("RimLight",  (-3.5, -6.5, 4.5),(0.0, 0.0, 2.5), energy=1200, sx=4.0, sy=3.0, color=(0.94, 0.97, 1.0))
    add_area("LowBounce", (2.5, 4.5, 0.6),  (0.0, 0.3, 1.5), energy=360,  sx=3.5, sy=2.0, color=(0.88, 0.92, 0.98))

    cam_d = bpy.data.cameras.new("StudioCam")
    cam_d.lens = 50.0
    cam_d.clip_start = 0.05
    cam_d.clip_end = 100.0
    cam = bpy.data.objects.new("StudioCam", cam_d)
    sc.collection.objects.link(cam)
    sc.camera = cam
    return sc, cam, floor_obj


def aim_cam(cam, pos, target, lens=50.0):
    cam.data.lens = lens
    cam.location = pos
    cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()


def render_previews(elev_obj):
    sc, cam, _ = setup_studio_eevee()

    for o in bpy.data.objects:
        if o.name.endswith("_Far"):
            o.hide_render = True

    # 1. ciws_front_quarter.png — full 4.70 m silhouette matching Reference Photo 1
    elev_obj.rotation_euler = (0.0, 0.0, 0.0)
    aim_cam(cam, (5.45, 8.05, 1.85), (0.0, 0.25, 2.38), lens=38.0)
    sc.render.filepath = os.path.join(PREVIEW_DIR, "ciws_front_quarter.png")
    bpy.ops.render.render(write_still=True)

    # 2. ciws_flir_gun_closeup.png — hero close-up of FLIR turret, X-truss, 6-barrel Vulcan & ammo drum/chute
    elev_obj.rotation_euler = (math.radians(8.0), 0.0, 0.0)
    aim_cam(cam, (-3.65, 4.35, 2.65), (-0.12, 0.65, 2.38), lens=44.0)
    sc.render.filepath = os.path.join(PREVIEW_DIR, "ciws_flir_gun_closeup.png")
    bpy.ops.render.render(write_still=True)

    # 3. ciws_side_elevated.png — full 4.70 m tilted +30 deg elevation matching Reference Photo 2
    elev_obj.rotation_euler = (math.radians(30.0), 0.0, 0.0)
    aim_cam(cam, (-9.40, 2.00, 3.45), (0.0, 0.05, 2.38), lens=40.0)
    sc.render.filepath = os.path.join(PREVIEW_DIR, "ciws_side_elevated.png")
    bpy.ops.render.render(write_still=True)

    # Reset CIWS_Elev cleanly back to 0 deg
    elev_obj.rotation_euler = (0.0, 0.0, 0.0)
    print("STUDIO PREVIEWS SAVED ->", PREVIEW_DIR)


def verify_dimensions(root):
    deps = bpy.context.evaluated_depsgraph_get()
    zs = []
    for o in [root] + list(root.children_recursive):
        if o.type == "MESH" and not o.name.endswith("_Far"):
            eo = o.evaluated_get(deps)
            m = eo.matrix_world
            for v in eo.data.vertices:
                zs.append((m @ v.co).z)
    print(f"DIMENSION CHECK: Z_min={min(zs):.4f} m, Z_max={max(zs):.4f} m (target: 0.0000 .. 4.7000 m)")


if __name__ == "__main__":
    bpy.ops.wm.read_factory_settings(use_empty=True)
    generate_textures()
    mats = build_materials()

    base = build_base(mats)
    train = build_train(mats, parent=base)
    elev = build_elev(mats, parent=train)
    barrels = build_barrels(mats, parent=elev)
    muzzle = build_muzzle_empty(parent=elev)
    far = build_far_lod(mats, parent=base)

    # Ensure CIWS_Elev is strictly at 0 deg before export
    elev.rotation_euler = (0.0, 0.0, 0.0)
    bpy.context.view_layer.update()
    verify_dimensions(base)

    export_gltf(base, os.path.join(OUT_DIR, "phalanx_block1b.gltf"))
    render_previews(elev)
