"""Shared PBR texture library for Island Logistics & Port Infrastructure (silos, piers, ammo igloo, warehouses)."""
import os
import sys
import math
import numpy as np
import bpy

INFRA_DIR = os.path.join(r"D:\Naval Wargame\tools\blender\island_infra")
if INFRA_DIR not in sys.path:
    sys.path.insert(0, INFRA_DIR)

from infra_common import (
    REPO_ROOT, ARTIFACT_DIR, ensure_dir, write_png, tileable_noise, save_pbr_set,
    make_pbr_material, get_common_materials, clear_scene, create_empty,
    add_box, add_cylinder, finalize_mesh_obj, build_rubble_mound,
    export_gltf, setup_studio_render, render_camera
)

LOG_TEX_DIR = os.path.join(REPO_ROOT, "assets", "buildings", "logistics_textures")


def generate_logistics_textures(force=False):
    """Generate dedicated AAA PBR textures for fuel tanks, weathered bunkers, piers, and warehouses."""
    ensure_dir(LOG_TEX_DIR)
    S = 1024

    # 1. Welded Painted Industrial Steel Tank Shell (light grey-white with horizontal welded plate courses & rain grime)
    if force or not os.path.exists(os.path.join(LOG_TEX_DIR, "tank_steel_albedo.png")):
        n1 = tileable_noise(S, S, seed=501, octaves=(4, 8, 16, 32, 64))
        streaks = tileable_noise(S, S, seed=502, octaves=(8, 16, 32))
        streaks = np.mean(np.stack([np.roll(streaks, k, axis=0) for k in range(0, 72, 6)], axis=0), axis=0)
        yy, xx = np.mgrid[0:S, 0:S]
        # Welded horizontal plate ring seams + staggered vertical weld seams
        h_seam = ((yy % 128) < 2).astype(np.float32)
        v_off = ((yy // 128) % 2) * 128
        v_seam = (((xx + v_off) % 256) < 2).astype(np.float32)
        seams = np.maximum(h_seam, v_seam * 0.7)
        rust = np.clip((streaks - 0.54) * 2.4, 0.0, 1.0) * 0.14
        base = np.zeros((S, S, 3), dtype=np.float32)
        base[:, :, 0] = np.clip(0.76 - 0.06 * n1 - 0.05 * streaks - 0.08 * seams + 0.06 * rust, 0.15, 0.90)
        base[:, :, 1] = np.clip(0.77 - 0.06 * n1 - 0.05 * streaks - 0.08 * seams - 0.03 * rust, 0.15, 0.90)
        base[:, :, 2] = np.clip(0.76 - 0.06 * n1 - 0.05 * streaks - 0.07 * seams - 0.08 * rust, 0.15, 0.90)
        height = 0.55 + 0.10 * n1 + 0.25 * seams
        rough = np.clip(0.46 + 0.16 * n1 + 0.18 * rust, 0.32, 0.85)
        metal = np.clip(0.45 - 0.22 * rust, 0.15, 0.55)
        ao = np.clip(1.0 - 0.14 * seams - 0.08 * streaks, 0.65, 1.0)
        save_pbr_set("tank_steel", base, height, rough, metal, ao, normal_strength=2.2, tex_dir=LOG_TEX_DIR)

    # 2. Weathered Cast-Concrete Bunker Headwall (vertical formwork board lines, dark water runoff streaks — ref2!)
    if force or not os.path.exists(os.path.join(LOG_TEX_DIR, "bunker_concrete_albedo.png")):
        n1 = tileable_noise(S, S, seed=511, octaves=(4, 8, 16, 32, 64))
        n2 = tileable_noise(S, S, seed=512, octaves=(16, 32, 64, 128))
        streaks = tileable_noise(S, S, seed=513, octaves=(8, 16, 32))
        streaks = np.mean(np.stack([np.roll(streaks, k, axis=0) for k in range(0, 96, 6)], axis=0), axis=0)
        yy, xx = np.mgrid[0:S, 0:S]
        v_form = ((xx % 128) < 3).astype(np.float32)
        tie_hole = ((((xx - 64) % 128) < 6) & (((yy - 64) % 128) < 6)).astype(np.float32)
        grime = np.clip((streaks - 0.42) * 1.8, 0.0, 1.0)
        base = np.zeros((S, S, 3), dtype=np.float32)
        base[:, :, 0] = np.clip(0.64 - 0.10 * n1 - 0.16 * grime - 0.10 * v_form - 0.20 * tie_hole, 0.12, 0.82)
        base[:, :, 1] = np.clip(0.65 - 0.10 * n1 - 0.15 * grime - 0.10 * v_form - 0.20 * tie_hole, 0.12, 0.82)
        base[:, :, 2] = np.clip(0.63 - 0.09 * n1 - 0.16 * grime - 0.09 * v_form - 0.18 * tie_hole, 0.12, 0.82)
        height = np.clip(0.55 + 0.22 * n2 - 0.25 * v_form - 0.35 * tie_hole, 0.0, 1.0)
        rough = np.clip(0.86 + 0.10 * n2, 0.72, 0.98)
        metal = np.zeros((S, S), dtype=np.float32)
        ao = np.clip(1.0 - 0.22 * v_form - 0.25 * tie_hole - 0.14 * grime, 0.45, 1.0)
        save_pbr_set("bunker_concrete", base, height, rough, metal, ao, normal_strength=3.2, tex_dir=LOG_TEX_DIR)

    # 3. Maritime Pier / Quay Concrete Deck (salt-bleached weathered slab with tire/cargo wear — ref3!)
    if force or not os.path.exists(os.path.join(LOG_TEX_DIR, "pier_concrete_albedo.png")):
        n1 = tileable_noise(S, S, seed=521, octaves=(4, 8, 16, 32, 64))
        n2 = tileable_noise(S, S, seed=522, octaves=(16, 32, 64, 128))
        yy, xx = np.mgrid[0:S, 0:S]
        joint = (((xx % 256) < 2) | ((yy % 256) < 2)).astype(np.float32)
        stains = np.clip((n1 - 0.52) * 2.0, 0.0, 1.0) * 0.14
        base = np.zeros((S, S, 3), dtype=np.float32)
        base[:, :, 0] = np.clip(0.62 - 0.10 * n1 - stains - 0.06 * joint, 0.18, 0.82)
        base[:, :, 1] = np.clip(0.61 - 0.10 * n1 - stains - 0.06 * joint, 0.18, 0.82)
        base[:, :, 2] = np.clip(0.59 - 0.09 * n1 - stains - 0.05 * joint, 0.18, 0.82)
        height = np.clip(0.55 + 0.20 * n2 - 0.18 * joint, 0.0, 1.0)
        rough = np.clip(0.85 + 0.10 * n2 - 0.15 * stains, 0.62, 0.96)
        metal = np.zeros((S, S), dtype=np.float32)
        ao = np.clip(1.0 - 0.14 * joint - 0.10 * n1, 0.60, 1.0)
        save_pbr_set("pier_concrete", base, height, rough, metal, ao, normal_strength=2.5, tex_dir=LOG_TEX_DIR)

    # 4. Industrial Warehouse Ribbed Steel Siding (weathered cool-grey corrugated cladding — ref3!)
    if force or not os.path.exists(os.path.join(LOG_TEX_DIR, "warehouse_siding_albedo.png")):
        n1 = tileable_noise(S, S, seed=531, octaves=(4, 8, 16, 32))
        streaks = tileable_noise(S, S, seed=532, octaves=(8, 16, 32))
        streaks = np.mean(np.stack([np.roll(streaks, k, axis=0) for k in range(0, 64, 8)], axis=0), axis=0)
        yy, xx = np.mgrid[0:S, 0:S]
        rib = 0.5 + 0.5 * np.sin(xx * (2.0 * math.pi * 56.0 / S))
        lap = ((yy % 256) < 3).astype(np.float32)
        base = np.zeros((S, S, 3), dtype=np.float32)
        base[:, :, 0] = np.clip(0.56 - 0.06 * (1 - rib) - 0.07 * streaks - 0.06 * lap, 0.18, 0.80)
        base[:, :, 1] = np.clip(0.57 - 0.06 * (1 - rib) - 0.07 * streaks - 0.06 * lap, 0.18, 0.80)
        base[:, :, 2] = np.clip(0.58 - 0.06 * (1 - rib) - 0.06 * streaks - 0.06 * lap, 0.18, 0.80)
        height = 0.30 + 0.55 * rib - 0.15 * lap
        rough = np.clip(0.56 + 0.14 * n1, 0.42, 0.82)
        metal = np.full((S, S), 0.48, dtype=np.float32)
        ao = np.clip(0.84 + 0.16 * rib - 0.16 * lap, 0.55, 1.0)
        save_pbr_set("warehouse_siding", base, height, rough, metal, ao, normal_strength=3.8, tex_dir=LOG_TEX_DIR)

    # 5. Dark Weathered Standing-Seam Warehouse Roof (charcoal-brown industrial metal — ref3!)
    if force or not os.path.exists(os.path.join(LOG_TEX_DIR, "warehouse_roof_albedo.png")):
        n1 = tileable_noise(S, S, seed=541, octaves=(4, 8, 16, 32))
        yy, xx = np.mgrid[0:S, 0:S]
        seam = ((xx % 32) < 4).astype(np.float32)
        base = np.zeros((S, S, 3), dtype=np.float32)
        base[:, :, 0] = np.clip(0.32 - 0.05 * seam - 0.06 * n1, 0.10, 0.50)
        base[:, :, 1] = np.clip(0.31 - 0.05 * seam - 0.06 * n1, 0.10, 0.50)
        base[:, :, 2] = np.clip(0.30 - 0.05 * seam - 0.05 * n1, 0.10, 0.50)
        height = 0.35 + 0.50 * seam + 0.10 * n1
        rough = np.clip(0.60 + 0.15 * n1, 0.45, 0.88)
        metal = np.full((S, S), 0.38, dtype=np.float32)
        ao = np.clip(0.92 - 0.18 * seam, 0.65, 1.0)
        save_pbr_set("warehouse_roof", base, height, rough, metal, ao, normal_strength=3.8, tex_dir=LOG_TEX_DIR)

    # 6. Coastal Grass / Scrub Earth Berm (for Ammo Igloo optional terrain overlay — ref2!)
    if force or not os.path.exists(os.path.join(LOG_TEX_DIR, "earth_berm_albedo.png")):
        n1 = tileable_noise(S, S, seed=551, octaves=(4, 8, 16, 32, 64))
        n2 = tileable_noise(S, S, seed=552, octaves=(16, 32, 64, 128))
        dirt = np.clip((n1 - 0.48) * 2.5, 0.0, 1.0)
        base = np.zeros((S, S, 3), dtype=np.float32)
        base[:, :, 0] = np.clip(0.28 + 0.14 * dirt + 0.07 * n2, 0.10, 0.65)
        base[:, :, 1] = np.clip(0.34 + 0.02 * dirt + 0.08 * n2, 0.12, 0.65)
        base[:, :, 2] = np.clip(0.18 + 0.06 * dirt + 0.04 * n2, 0.08, 0.45)
        height = np.clip(0.30 + 0.60 * n2, 0.0, 1.0)
        rough = np.clip(0.92 + 0.06 * n2, 0.85, 0.99)
        metal = np.zeros((S, S), dtype=np.float32)
        ao = np.clip(0.70 + 0.30 * n2, 0.55, 1.0)
        save_pbr_set("earth_berm", base, height, rough, metal, ao, normal_strength=4.5, tex_dir=LOG_TEX_DIR)


def get_logistics_materials(force_regen=False):
    """Return merged dict of shared + logistics-specific AAA PBR materials."""
    generate_logistics_textures(force=force_regen)
    mats = get_common_materials(force_regen=False)
    mats.update({
        "tank_steel": make_pbr_material("Mat_Tank_Steel", "tank_steel", uv_scale=0.14, tex_dir=LOG_TEX_DIR),
        "bunker_conc": make_pbr_material("Mat_Bunker_Concrete", "bunker_concrete", uv_scale=0.18, tex_dir=LOG_TEX_DIR),
        "pier_conc": make_pbr_material("Mat_Pier_Concrete", "pier_concrete", uv_scale=0.10, tex_dir=LOG_TEX_DIR),
        "wh_siding": make_pbr_material("Mat_Warehouse_Siding", "warehouse_siding", uv_scale=0.18, tex_dir=LOG_TEX_DIR),
        "wh_roof": make_pbr_material("Mat_Warehouse_Roof", "warehouse_roof", uv_scale=0.20, tex_dir=LOG_TEX_DIR),
        "earth_berm": make_pbr_material("Mat_Earth_Berm", "earth_berm", uv_scale=0.15, tex_dir=LOG_TEX_DIR),
        "rubber_black": make_pbr_material("Mat_Rubber_Fender", None, color=(0.08, 0.08, 0.09), rough=0.82, metal=0.05),
        "pipe_silver": make_pbr_material("Mat_Pipe_Silver", None, color=(0.74, 0.76, 0.78), rough=0.35, metal=0.82),
        "crate_olive": make_pbr_material("Mat_Crate_Olive", None, color=(0.24, 0.29, 0.19), rough=0.78, metal=0.05),
        "crate_wood": make_pbr_material("Mat_Crate_Wood", None, color=(0.54, 0.42, 0.26), rough=0.85, metal=0.0),
    })
    return mats
