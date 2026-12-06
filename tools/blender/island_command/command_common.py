"""Shared PBR texture library for Island Command & Port Operations (STS Cargo Cranes, ATC Towers, Military HQ)."""
import os
import sys
import math
import numpy as np
import bpy

INFRA_DIR = os.path.join(r"D:\Naval Wargame\tools\blender\island_infra")
LOG_DIR = os.path.join(r"D:\Naval Wargame\tools\blender\island_logistics")
for d in (INFRA_DIR, LOG_DIR):
    if d not in sys.path:
        sys.path.insert(0, d)

from logistics_common import (
    REPO_ROOT, ARTIFACT_DIR, ensure_dir, write_png, tileable_noise, save_pbr_set,
    make_pbr_material, get_logistics_materials, clear_scene, create_empty,
    add_box, add_cylinder, finalize_mesh_obj, build_rubble_mound,
    export_gltf, setup_studio_render, render_camera
)

CMD_TEX_DIR = os.path.join(REPO_ROOT, "assets", "buildings", "command_textures")


def generate_command_textures(force=False):
    """Generate AAA PBR textures for STS cranes (teal-blue & orange), ATC terracotta brick, and HQ sandstone."""
    ensure_dir(CMD_TEX_DIR)
    S = 1024

    # 1. Painted Marine Gantry Crane Steel — Teal-Blue (ref1 & ref2!)
    if force or not os.path.exists(os.path.join(CMD_TEX_DIR, "crane_teal_albedo.png")):
        n1 = tileable_noise(S, S, seed=601, octaves=(4, 8, 16, 32, 64))
        streaks = tileable_noise(S, S, seed=602, octaves=(8, 16, 32))
        streaks = np.mean(np.stack([np.roll(streaks, k, axis=0) for k in range(0, 64, 6)], axis=0), axis=0)
        yy, xx = np.mgrid[0:S, 0:S]
        seam = (((yy % 256) < 2) | ((xx % 256) < 2)).astype(np.float32)
        rust = np.clip((streaks - 0.58) * 2.6, 0.0, 1.0) * 0.16
        # Teal-blue industrial marine paint (#2C7EA0)
        base = np.zeros((S, S, 3), dtype=np.float32)
        base[:, :, 0] = np.clip(0.18 - 0.04 * n1 - 0.04 * seam + 0.25 * rust, 0.05, 0.70)
        base[:, :, 1] = np.clip(0.50 - 0.07 * n1 - 0.05 * streaks - 0.06 * seam - 0.10 * rust, 0.12, 0.78)
        base[:, :, 2] = np.clip(0.64 - 0.07 * n1 - 0.05 * streaks - 0.07 * seam - 0.24 * rust, 0.15, 0.85)
        height = 0.55 + 0.12 * n1 + 0.18 * seam
        rough = np.clip(0.42 + 0.16 * n1 + 0.24 * rust, 0.28, 0.85)
        metal = np.clip(0.58 - 0.25 * rust, 0.20, 0.70)
        ao = np.clip(1.0 - 0.15 * seam - 0.08 * streaks, 0.65, 1.0)
        save_pbr_set("crane_teal", base, height, rough, metal, ao, normal_strength=2.2, tex_dir=CMD_TEX_DIR)

        # Safety-Orange industrial crane steel variant (ref3!)
        base_or = np.zeros((S, S, 3), dtype=np.float32)
        base_or[:, :, 0] = np.clip(0.80 - 0.08 * n1 - 0.06 * streaks - 0.08 * seam, 0.25, 0.92)
        base_or[:, :, 1] = np.clip(0.32 - 0.06 * n1 - 0.05 * streaks - 0.06 * seam, 0.10, 0.55)
        base_or[:, :, 2] = np.clip(0.11 - 0.03 * n1 - 0.03 * streaks - 0.04 * seam, 0.04, 0.25)
        save_pbr_set("crane_orange", base_or, height, rough, metal, ao, normal_strength=2.2, tex_dir=CMD_TEX_DIR)

    # 2. Architectural Terracotta Brick (for Main ATC Tower shaft & base ops — ref4!)
    if force or not os.path.exists(os.path.join(CMD_TEX_DIR, "atc_brick_albedo.png")):
        n1 = tileable_noise(S, S, seed=611, octaves=(4, 8, 16, 32, 64))
        yy, xx = np.mgrid[0:S, 0:S]
        row = yy // 24
        col_off = (row % 2) * 32
        mortar_y = ((yy % 24) < 3).astype(np.float32)
        mortar_x = (((xx + col_off) % 64) < 3).astype(np.float32)
        mortar = np.maximum(mortar_y, mortar_x)
        # Subtle per-brick tonal variation
        rng = np.random.default_rng(612)
        bvar = rng.uniform(-0.045, 0.045, (S // 24 + 2, S // 64 + 2)).astype(np.float32)
        bv = bvar[row, ((xx + col_off) // 64) % (S // 64 + 1)]
        base = np.zeros((S, S, 3), dtype=np.float32)
        base[:, :, 0] = np.where(mortar > 0.5, 0.62 - 0.06 * n1, np.clip(0.58 + bv - 0.08 * n1, 0.25, 0.78))
        base[:, :, 1] = np.where(mortar > 0.5, 0.59 - 0.06 * n1, np.clip(0.36 + bv * 0.7 - 0.06 * n1, 0.16, 0.55))
        base[:, :, 2] = np.where(mortar > 0.5, 0.53 - 0.05 * n1, np.clip(0.28 + bv * 0.5 - 0.05 * n1, 0.12, 0.44))
        height = np.clip(0.65 - 0.45 * mortar + 0.12 * n1, 0.0, 1.0)
        rough = np.clip(0.84 + 0.10 * n1 + 0.06 * mortar, 0.70, 0.98)
        metal = np.zeros((S, S), dtype=np.float32)
        ao = np.clip(1.0 - 0.30 * mortar - 0.08 * n1, 0.50, 1.0)
        save_pbr_set("atc_brick", base, height, rough, metal, ao, normal_strength=3.5, tex_dir=CMD_TEX_DIR)

    # 3. Warm Sandstone-Taupe Architectural Precast Stone (for Military HQ — ref5!)
    if force or not os.path.exists(os.path.join(CMD_TEX_DIR, "hq_sandstone_albedo.png")):
        n1 = tileable_noise(S, S, seed=621, octaves=(4, 8, 16, 32, 64))
        n2 = tileable_noise(S, S, seed=622, octaves=(16, 32, 64, 128))
        streaks = tileable_noise(S, S, seed=623, octaves=(8, 16, 32))
        streaks = np.mean(np.stack([np.roll(streaks, k, axis=0) for k in range(0, 64, 8)], axis=0), axis=0)
        yy, xx = np.mgrid[0:S, 0:S]
        # Clean monumental ashlar stone courses
        seam_y = ((yy % 128) < 2).astype(np.float32)
        seam_x = ((xx % 256) < 2).astype(np.float32)
        seams = np.maximum(seam_y, seam_x) * 0.55
        # Warm taupe/sandstone grey (#998E7F matching ref5_military_hq.jpg!)
        base = np.zeros((S, S, 3), dtype=np.float32)
        base[:, :, 0] = np.clip(0.58 - 0.06 * n1 - 0.04 * streaks - 0.06 * seams, 0.25, 0.78)
        base[:, :, 1] = np.clip(0.54 - 0.06 * n1 - 0.04 * streaks - 0.06 * seams, 0.22, 0.74)
        base[:, :, 2] = np.clip(0.48 - 0.05 * n1 - 0.04 * streaks - 0.05 * seams, 0.20, 0.68)
        height = np.clip(0.58 + 0.16 * n2 - 0.22 * seams, 0.0, 1.0)
        rough = np.clip(0.80 + 0.12 * n2, 0.66, 0.96)
        metal = np.zeros((S, S), dtype=np.float32)
        ao = np.clip(1.0 - 0.16 * seams - 0.08 * streaks, 0.65, 1.0)
        save_pbr_set("hq_sandstone", base, height, rough, metal, ao, normal_strength=2.2, tex_dir=CMD_TEX_DIR)


def get_command_materials(force_regen=False):
    generate_command_textures(force=force_regen)
    mats = get_logistics_materials(force_regen=False)
    mats.update({
        "crane_teal": make_pbr_material("Mat_Crane_Teal", "crane_teal", uv_scale=0.18, tex_dir=CMD_TEX_DIR),
        "crane_orange": make_pbr_material("Mat_Crane_Orange", "crane_orange", uv_scale=0.18, tex_dir=CMD_TEX_DIR),
        "atc_brick": make_pbr_material("Mat_ATC_Brick", "atc_brick", uv_scale=0.22, tex_dir=CMD_TEX_DIR),
        "hq_sandstone": make_pbr_material("Mat_HQ_Sandstone", "hq_sandstone", uv_scale=0.14, tex_dir=CMD_TEX_DIR),
        "hq_trim": make_pbr_material("Mat_HQ_Trim", None, color=(0.45, 0.42, 0.37), rough=0.76, metal=0.05),
        "hq_banner_red": make_pbr_material("Mat_HQ_Banner_Red", None, color=(0.68, 0.11, 0.10), rough=0.60, metal=0.0),
        "cont_red": make_pbr_material("Mat_Container_Red", None, color=(0.62, 0.16, 0.14), rough=0.62, metal=0.28),
        "cont_blue": make_pbr_material("Mat_Container_Blue", None, color=(0.12, 0.26, 0.48), rough=0.62, metal=0.28),
    })
    return mats
