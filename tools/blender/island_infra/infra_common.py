"""Shared PBR texture generator, geometry helpers, and studio renderer for Island Infrastructure."""
import os
import math
import struct
import zlib
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

REPO_ROOT = r"D:\Naval Wargame"
ARTIFACT_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"
TEX_DIR = os.path.join(REPO_ROOT, "assets", "buildings", "textures")


def ensure_dir(path):
    os.makedirs(path, exist_ok=True)


def write_png(filepath, arr_u8):
    """Write an HxWx3 or HxWx4 uint8 numpy array to PNG (no PIL required)."""
    h, w = arr_u8.shape[:2]
    c = arr_u8.shape[2] if arr_u8.ndim == 3 else 1
    if c == 1:
        arr_u8 = np.repeat(arr_u8[:, :, None], 3, axis=2)
        c = 3
    color_type = 2 if c == 3 else 6
    raw = bytearray()
    for y in range(h):
        raw.append(0)
        raw.extend(arr_u8[y].tobytes())
    compressed = zlib.compress(bytes(raw), level=6)

    def chunk(tag, data):
        return (
            struct.pack(">I", len(data))
            + tag
            + data
            + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)
        )

    ihdr = struct.pack(">IIBBBBB", w, h, 8, color_type, 0, 0, 0)
    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", compressed) + chunk(b"IEND", b"")
    ensure_dir(os.path.dirname(filepath))
    with open(filepath, "wb") as f:
        f.write(png)


def tileable_noise(h, w, seed=42, octaves=(4, 8, 16, 32, 64)):
    """Fast tileable multi-octave value noise in [0, 1]."""
    rng = np.random.default_rng(seed)
    out = np.zeros((h, w), dtype=np.float32)
    amp = 0.5
    tot = 0.0
    yy = np.linspace(0, 1, h, endpoint=False, dtype=np.float32)
    xx = np.linspace(0, 1, w, endpoint=False, dtype=np.float32)
    for freq in octaves:
        grid = rng.random((freq, freq), dtype=np.float32)
        gy = yy * freq
        gx = xx * freq
        y0 = np.floor(gy).astype(np.int32) % freq
        x0 = np.floor(gx).astype(np.int32) % freq
        y1 = (y0 + 1) % freq
        x1 = (x0 + 1) % freq
        fy = gy - np.floor(gy)
        fx = gx - np.floor(gx)
        # smoothstep
        fy = fy * fy * (3.0 - 2.0 * fy)
        fx = fx * fx * (3.0 - 2.0 * fx)
        v00 = grid[y0[:, None], x0[None, :]]
        v10 = grid[y0[:, None], x1[None, :]]
        v01 = grid[y1[:, None], x0[None, :]]
        v11 = grid[y1[:, None], x1[None, :]]
        v0 = v00 * (1.0 - fx[None, :]) + v10 * fx[None, :]
        v1 = v01 * (1.0 - fx[None, :]) + v11 * fx[None, :]
        out += (v0 * (1.0 - fy[:, None]) + v1 * fy[:, None]) * amp
        tot += amp
        amp *= 0.5
    return out / max(tot, 1e-6)


def height_to_normal(height, strength=3.0):
    """Convert float32 [0,1] heightmap to tangent-space uint8 RGB normal map."""
    gx = np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)
    gy = np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)
    nx = -gx * strength
    ny = gy * strength
    nz = np.ones_like(height)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    rgb = np.stack([nx * inv * 0.5 + 0.5, ny * inv * 0.5 + 0.5, nz * inv * 0.5 + 0.5], axis=-1)
    return np.clip(rgb * 255.0, 0, 255).astype(np.uint8)


def save_pbr_set(name, albedo_f, height_f, rough_f, metal_f, ao_f=None, normal_strength=3.0, tex_dir=TEX_DIR):
    """Save <name>_albedo.png, <name>_normal.png, <name>_orm.png."""
    ensure_dir(tex_dir)
    if ao_f is None:
        ao_f = np.ones_like(rough_f)
    albedo_u8 = np.clip(albedo_f * 255.0, 0, 255).astype(np.uint8)
    normal_u8 = height_to_normal(height_f, strength=normal_strength)
    orm_u8 = np.clip(np.stack([ao_f, rough_f, metal_f], axis=-1) * 255.0, 0, 255).astype(np.uint8)
    p_alb = os.path.join(tex_dir, f"{name}_albedo.png")
    p_nrm = os.path.join(tex_dir, f"{name}_normal.png")
    p_orm = os.path.join(tex_dir, f"{name}_orm.png")
    write_png(p_alb, albedo_u8)
    write_png(p_nrm, normal_u8)
    write_png(p_orm, orm_u8)
    return p_alb, p_nrm, p_orm


def generate_shared_textures(force=False):
    """Generate all shared architectural PBR texture maps once."""
    ensure_dir(TEX_DIR)
    S = 1024

    # 1. Stucco Cream / Painted Tropical Concrete (subtle plaster seams + rain streaks, zero harsh square tile grid)
    if force or not os.path.exists(os.path.join(TEX_DIR, "stucco_cream_albedo.png")):
        n1 = tileable_noise(S, S, seed=11, octaves=(4, 8, 16, 32, 64))
        n2 = tileable_noise(S, S, seed=12, octaves=(16, 32, 64, 128))
        streaks = tileable_noise(S, S, seed=13, octaves=(8, 16, 32))
        streaks = np.mean(np.stack([np.roll(streaks, k, axis=0) for k in range(0, 64, 8)], axis=0), axis=0)
        yy, xx = np.mgrid[0:S, 0:S]
        # Very subtle architectural expansion joint only (no bathroom tile look!)
        seam_y = ((yy % 256) < 2).astype(np.float32)
        seams = seam_y * 0.45
        base = np.zeros((S, S, 3), dtype=np.float32)
        base[:, :, 0] = 0.845 - 0.075 * n1 - 0.055 * streaks - 0.045 * seams
        base[:, :, 1] = 0.818 - 0.075 * n1 - 0.060 * streaks - 0.045 * seams
        base[:, :, 2] = 0.748 - 0.065 * n1 - 0.065 * streaks - 0.040 * seams
        height = 0.55 + 0.22 * n2 - 0.14 * seams
        rough = np.clip(0.82 + 0.12 * n1 + 0.06 * streaks, 0.68, 0.96)
        metal = np.zeros((S, S), dtype=np.float32)
        ao = np.clip(1.0 - 0.10 * seams - 0.10 * streaks, 0.65, 1.0)
        save_pbr_set("stucco_cream", base, height, rough, metal, ao, normal_strength=2.0)

    # 1b. Slip-Formed Concrete (dedicated for Radome towers — horizontal pour bands, zero tile grid)
    if force or not os.path.exists(os.path.join(TEX_DIR, "concrete_tower_albedo.png")):
        n1 = tileable_noise(S, S, seed=17, octaves=(4, 8, 16, 32, 64))
        n2 = tileable_noise(S, S, seed=18, octaves=(16, 32, 64, 128))
        streaks = tileable_noise(S, S, seed=19, octaves=(8, 16, 32))
        streaks = np.mean(np.stack([np.roll(streaks, k, axis=0) for k in range(0, 64, 8)], axis=0), axis=0)
        yy, xx = np.mgrid[0:S, 0:S]
        pour_band = ((yy % 170) < 2).astype(np.float32)
        base = np.zeros((S, S, 3), dtype=np.float32)
        base[:, :, 0] = 0.86 - 0.06 * n1 - 0.05 * streaks - 0.03 * pour_band
        base[:, :, 1] = 0.85 - 0.06 * n1 - 0.05 * streaks - 0.03 * pour_band
        base[:, :, 2] = 0.81 - 0.06 * n1 - 0.05 * streaks - 0.03 * pour_band
        height = 0.55 + 0.18 * n2 - 0.10 * pour_band
        rough = np.clip(0.80 + 0.12 * n1, 0.65, 0.95)
        metal = np.zeros((S, S), dtype=np.float32)
        ao = np.clip(1.0 - 0.08 * pour_band - 0.08 * streaks, 0.70, 1.0)
        save_pbr_set("concrete_tower", base, height, rough, metal, ao, normal_strength=1.8)

    # 2. Crisp Standing-Seam Corrugated Metal Roof (hangar roof — zero blotchy noise!)
    if force or not os.path.exists(os.path.join(TEX_DIR, "roof_metal_albedo.png")):
        n1 = tileable_noise(S, S, seed=21, octaves=(8, 16, 32, 64))
        streaks = tileable_noise(S, S, seed=22, octaves=(8, 16, 32))
        streaks = np.mean(np.stack([np.roll(streaks, k, axis=0) for k in range(0, 80, 8)], axis=0), axis=0)
        yy, xx = np.mgrid[0:S, 0:S]
        seam = ((xx % 32) < 4).astype(np.float32)
        rib = 0.5 + 0.5 * np.sin(xx * (2.0 * math.pi * 64.0 / S))
        lap = ((yy % 256) < 3).astype(np.float32)
        grime = np.clip((streaks - 0.42) * 1.4, 0.0, 1.0)
        base = np.zeros((S, S, 3), dtype=np.float32)
        base[:, :, 0] = 0.66 - 0.05 * seam - 0.03 * (1 - rib) - 0.08 * grime - 0.06 * lap
        base[:, :, 1] = 0.64 - 0.05 * seam - 0.03 * (1 - rib) - 0.09 * grime - 0.06 * lap
        base[:, :, 2] = 0.59 - 0.05 * seam - 0.03 * (1 - rib) - 0.10 * grime - 0.06 * lap
        height = 0.35 + 0.45 * seam + 0.18 * rib - 0.15 * lap
        rough = np.clip(0.54 + 0.18 * grime + 0.06 * n1, 0.40, 0.85)
        metal = np.clip(0.42 - 0.16 * grime, 0.15, 0.48)
        ao = np.clip(0.92 - 0.16 * seam - 0.12 * lap, 0.65, 1.0)
        save_pbr_set("roof_metal", base, height, rough, metal, ao, normal_strength=4.0)

    # 2b. Ribbed Light-Cream/Off-White Industrial Steel Hangar Doors (matching ref3!)
    if force or not os.path.exists(os.path.join(TEX_DIR, "door_hangar_cream_albedo.png")):
        n1 = tileable_noise(S, S, seed=25, octaves=(8, 16, 32, 64))
        yy, xx = np.mgrid[0:S, 0:S]
        rib = 0.5 + 0.5 * np.sin(xx * (2.0 * math.pi * 48.0 / S))
        panel = ((yy % 256) < 3).astype(np.float32)
        base = np.zeros((S, S, 3), dtype=np.float32)
        base[:, :, 0] = 0.77 - 0.05 * (1 - rib) - 0.04 * n1 - 0.08 * panel
        base[:, :, 1] = 0.75 - 0.05 * (1 - rib) - 0.04 * n1 - 0.08 * panel
        base[:, :, 2] = 0.70 - 0.05 * (1 - rib) - 0.04 * n1 - 0.07 * panel
        height = 0.30 + 0.55 * rib - 0.18 * panel
        rough = np.clip(0.52 + 0.12 * n1, 0.38, 0.72)
        metal = np.full((S, S), 0.35, dtype=np.float32)
        ao = np.clip(0.86 + 0.14 * rib - 0.18 * panel, 0.58, 1.0)
        save_pbr_set("door_hangar_cream", base, height, rough, metal, ao, normal_strength=3.6)

    # 3. Dark Corrugated Industrial Steel (hangar doors & trusses)
    if force or not os.path.exists(os.path.join(TEX_DIR, "steel_dark_albedo.png")):
        n1 = tileable_noise(S, S, seed=31, octaves=(4, 8, 16, 32))
        yy, xx = np.mgrid[0:S, 0:S]
        rib = 0.5 + 0.5 * np.sin(xx * (2.0 * math.pi * 40.0 / S))
        panel = ((yy % 256) < 4).astype(np.float32)
        base = np.zeros((S, S, 3), dtype=np.float32)
        base[:, :, 0] = 0.23 + 0.04 * rib - 0.04 * n1 - 0.06 * panel
        base[:, :, 1] = 0.26 + 0.04 * rib - 0.04 * n1 - 0.06 * panel
        base[:, :, 2] = 0.30 + 0.05 * rib - 0.04 * n1 - 0.06 * panel
        height = 0.30 + 0.55 * rib - 0.20 * panel + 0.05 * n1
        rough = np.clip(0.50 + 0.14 * n1, 0.38, 0.72)
        metal = np.full((S, S), 0.68, dtype=np.float32)
        ao = np.clip(0.82 + 0.18 * rib - 0.22 * panel, 0.5, 1.0)
        save_pbr_set("steel_dark", base, height, rough, metal, ao, normal_strength=3.8)

    # 4. Slate / Tropical Clay Roof Tile (residential hip roofs)
    if force or not os.path.exists(os.path.join(TEX_DIR, "roof_tile_slate_albedo.png")):
        n1 = tileable_noise(S, S, seed=41, octaves=(4, 8, 16, 32))
        yy, xx = np.mgrid[0:S, 0:S]
        row = (yy % 48) / 48.0
        col_phase = ((yy // 48) % 2) * 16
        wave = 0.5 + 0.5 * np.sin((xx + col_phase) * (2.0 * math.pi / 32.0))
        lip = (row < 0.10).astype(np.float32)
        base = np.zeros((S, S, 3), dtype=np.float32)
        base[:, :, 0] = 0.45 + 0.06 * wave - 0.09 * n1 - 0.14 * lip
        base[:, :, 1] = 0.41 + 0.05 * wave - 0.09 * n1 - 0.13 * lip
        base[:, :, 2] = 0.40 + 0.05 * wave - 0.08 * n1 - 0.12 * lip
        height = 0.25 + 0.40 * wave + 0.30 * (1.0 - row) - 0.25 * lip
        rough = np.clip(0.74 + 0.14 * n1, 0.60, 0.92)
        metal = np.zeros((S, S), dtype=np.float32)
        ao = np.clip(0.78 + 0.22 * wave - 0.25 * lip, 0.45, 1.0)
        save_pbr_set("roof_tile_slate", base, height, rough, metal, ao, normal_strength=4.5)

        # Deep weathered tropical terracotta clay variant (matches ref1, zero salmon-pink!)
        base_tc = np.zeros_like(base)
        base_tc[:, :, 0] = np.clip(0.48 + 0.06 * wave - 0.11 * n1 - 0.14 * lip, 0.10, 0.72)
        base_tc[:, :, 1] = np.clip(0.24 + 0.03 * wave - 0.07 * n1 - 0.09 * lip, 0.06, 0.45)
        base_tc[:, :, 2] = np.clip(0.19 + 0.02 * wave - 0.05 * n1 - 0.08 * lip, 0.05, 0.36)
        save_pbr_set("roof_tile_terracotta", base_tc, height, rough, metal, ao, normal_strength=4.5)

    # 5. Geodesic White Radome Fiberglass
    if force or not os.path.exists(os.path.join(TEX_DIR, "radome_white_albedo.png")):
        n1 = tileable_noise(S, S, seed=51, octaves=(4, 8, 16, 32))
        yy, xx = np.mgrid[0:S, 0:S]
        # Triangular/diamond geodesic panel seams
        d1 = ((yy + xx) % 96) < 2
        d2 = ((yy - xx) % 96) < 2
        h1 = (yy % 96) < 2
        seams = (d1 | d2 | h1).astype(np.float32)
        base = np.zeros((S, S, 3), dtype=np.float32)
        base[:, :, 0] = 0.93 - 0.03 * n1 - 0.09 * seams
        base[:, :, 1] = 0.93 - 0.03 * n1 - 0.09 * seams
        base[:, :, 2] = 0.91 - 0.03 * n1 - 0.08 * seams
        height = 0.65 - 0.45 * seams + 0.03 * n1
        rough = np.clip(0.38 + 0.08 * n1 + 0.22 * seams, 0.30, 0.70)
        metal = np.zeros((S, S), dtype=np.float32)
        ao = np.clip(1.0 - 0.22 * seams, 0.70, 1.0)
        save_pbr_set("radome_white", base, height, rough, metal, ao, normal_strength=2.2)

    # 6. Concrete Floor / Apron (subtle weathered poured concrete — zero harsh black tile grid!)
    if force or not os.path.exists(os.path.join(TEX_DIR, "concrete_apron_albedo.png")):
        n1 = tileable_noise(S, S, seed=61, octaves=(4, 8, 16, 32, 64))
        n2 = tileable_noise(S, S, seed=62, octaves=(16, 32, 64, 128))
        yy, xx = np.mgrid[0:S, 0:S]
        joint = (((yy % 256) < 2) | ((xx % 256) < 2)).astype(np.float32)
        oil = np.clip((n1 - 0.56) * 2.2, 0.0, 1.0) * 0.12
        base = np.zeros((S, S, 3), dtype=np.float32)
        base[:, :, 0] = 0.60 - 0.09 * n1 - oil - 0.055 * joint
        base[:, :, 1] = 0.59 - 0.09 * n1 - oil - 0.055 * joint
        base[:, :, 2] = 0.56 - 0.08 * n1 - oil - 0.050 * joint
        height = 0.55 + 0.18 * n2 - 0.18 * joint
        rough = np.clip(0.84 + 0.10 * n2 - 0.22 * oil, 0.55, 0.96)
        metal = np.zeros((S, S), dtype=np.float32)
        ao = np.clip(1.0 - 0.12 * joint - 0.08 * n1, 0.65, 1.0)
        save_pbr_set("concrete_apron", base, height, rough, metal, ao, normal_strength=2.2)

    # 7. Scorched Rubble & Broken Concrete
    if force or not os.path.exists(os.path.join(TEX_DIR, "rubble_scorched_albedo.png")):
        n1 = tileable_noise(S, S, seed=71, octaves=(4, 8, 16, 32, 64))
        n2 = tileable_noise(S, S, seed=72, octaves=(8, 16, 32, 64, 128))
        soot = np.clip((n1 - 0.35) * 1.8, 0.0, 1.0)
        base = np.zeros((S, S, 3), dtype=np.float32)
        base[:, :, 0] = 0.34 - 0.18 * soot + 0.08 * n2
        base[:, :, 1] = 0.32 - 0.18 * soot + 0.07 * n2
        base[:, :, 2] = 0.30 - 0.17 * soot + 0.06 * n2
        height = 0.2 + 0.7 * n2
        rough = np.clip(0.90 + 0.08 * n1, 0.82, 0.98)
        metal = np.zeros((S, S), dtype=np.float32)
        ao = np.clip(0.55 + 0.45 * n2, 0.40, 1.0)
        save_pbr_set("rubble_scorched", base, height, rough, metal, ao, normal_strength=5.5)


def make_pbr_material(name, tex_prefix=None, color=(0.7, 0.7, 0.7), rough=0.7, metal=0.0,
                      uv_scale=1.0, emission=None, emission_strength=0.0, tex_dir=TEX_DIR):
    """Create or return a Principled BSDF material wired to PBR texture maps."""
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    if tex_prefix is not None:
        p_alb = os.path.join(tex_dir, f"{tex_prefix}_albedo.png")
        p_nrm = os.path.join(tex_dir, f"{tex_prefix}_normal.png")
        p_orm = os.path.join(tex_dir, f"{tex_prefix}_orm.png")

        tc = nt.nodes.new("ShaderNodeTexCoord")
        mp = nt.nodes.new("ShaderNodeMapping")
        mp.inputs["Scale"].default_value = (uv_scale, uv_scale, uv_scale)
        nt.links.new(tc.outputs["UV"], mp.inputs["Vector"])

        img_a = bpy.data.images.load(p_alb, check_existing=True)
        img_a.colorspace_settings.name = "sRGB"
        t_a = nt.nodes.new("ShaderNodeTexImage")
        t_a.image = img_a
        nt.links.new(mp.outputs["Vector"], t_a.inputs["Vector"])
        nt.links.new(t_a.outputs["Color"], bsdf.inputs["Base Color"])

        img_o = bpy.data.images.load(p_orm, check_existing=True)
        img_o.colorspace_settings.name = "Non-Color"
        t_o = nt.nodes.new("ShaderNodeTexImage")
        t_o.image = img_o
        nt.links.new(mp.outputs["Vector"], t_o.inputs["Vector"])
        sep = nt.nodes.new("ShaderNodeSeparateColor")
        nt.links.new(t_o.outputs["Color"], sep.inputs["Color"])
        nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
        nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])

        img_n = bpy.data.images.load(p_nrm, check_existing=True)
        img_n.colorspace_settings.name = "Non-Color"
        t_n = nt.nodes.new("ShaderNodeTexImage")
        t_n.image = img_n
        nt.links.new(mp.outputs["Vector"], t_n.inputs["Vector"])
        nmap = nt.nodes.new("ShaderNodeNormalMap")
        nmap.inputs["Strength"].default_value = 0.85
        nt.links.new(t_n.outputs["Color"], nmap.inputs["Color"])
        nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    else:
        bsdf.inputs["Base Color"].default_value = (*color, 1.0)
        bsdf.inputs["Roughness"].default_value = rough
        bsdf.inputs["Metallic"].default_value = metal

    if emission is not None and emission_strength > 0:
        bsdf.inputs["Emission Color"].default_value = (*emission, 1.0)
        bsdf.inputs["Emission Strength"].default_value = emission_strength

    return mat


def get_common_materials(force_regen=False):
    """Return dict of shared architectural materials."""
    generate_shared_textures(force=force_regen)
    return {
        "stucco": make_pbr_material("Mat_Stucco_Cream", "stucco_cream", uv_scale=0.14),
        "concrete_tower": make_pbr_material("Mat_Concrete_Tower", "concrete_tower", uv_scale=0.12),
        "roof_metal": make_pbr_material("Mat_Roof_Metal", "roof_metal", uv_scale=0.22),
        "door_cream": make_pbr_material("Mat_Door_Hangar_Cream", "door_hangar_cream", uv_scale=0.20),
        "steel_dark": make_pbr_material("Mat_Steel_Dark", "steel_dark", uv_scale=0.22),
        "roof_slate": make_pbr_material("Mat_Roof_Tile_Slate", "roof_tile_slate", uv_scale=0.22),
        "roof_terracotta": make_pbr_material("Mat_Roof_Tile_Terracotta", "roof_tile_terracotta", uv_scale=0.22),
        "radome": make_pbr_material("Mat_Radome_White", "radome_white", uv_scale=0.35),
        "concrete": make_pbr_material("Mat_Concrete_Apron", "concrete_apron", uv_scale=0.10),
        "rubble": make_pbr_material("Mat_Rubble_Scorched", "rubble_scorched", uv_scale=0.25),
        "glass": make_pbr_material("Mat_Window_Glass", None, color=(0.09, 0.14, 0.21), rough=0.08, metal=0.25),
        "trim_grey": make_pbr_material("Mat_Trim_Grey", None, color=(0.48, 0.49, 0.50), rough=0.58, metal=0.22),
        "hazard_yellow": make_pbr_material("Mat_Hazard_Yellow", None, color=(0.86, 0.66, 0.10), rough=0.55, metal=0.05),
        "paint_white": make_pbr_material("Mat_Paint_White", None, color=(0.90, 0.90, 0.88), rough=0.72, metal=0.0),
        "paint_red": make_pbr_material("Mat_Paint_Red", None, color=(0.72, 0.14, 0.12), rough=0.52, metal=0.05),
        "light_bay": make_pbr_material("Mat_Light_Bay", None, color=(0.98, 0.96, 0.88), rough=0.20, metal=0.0,
                                       emission=(1.0, 0.95, 0.84), emission_strength=4.5),
        "light_blue": make_pbr_material("Mat_Light_Blue", None, color=(0.18, 0.55, 1.0), rough=0.20, metal=0.0,
                                        emission=(0.15, 0.55, 1.0), emission_strength=4.0),
        "light_green": make_pbr_material("Mat_Light_Green", None, color=(0.12, 0.92, 0.25), rough=0.20, metal=0.0,
                                         emission=(0.12, 0.92, 0.25), emission_strength=4.0),
    }


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def create_empty(name, location=(0, 0, 0), rotation=(0, 0, 0), parent=None, size=1.0):
    emp = bpy.data.objects.new(name, None)
    emp.empty_display_type = "ARROWS"
    emp.empty_display_size = size
    emp.location = location
    emp.rotation_euler = rotation
    bpy.context.collection.objects.link(emp)
    if parent is not None:
        emp.parent = parent
    return emp


def box_uv_bmesh(bm, scale=1.0):
    """Apply clean world-space triplanar/box UV projection to a bmesh."""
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
            loop[uv_layer].uv = (u, v)


def add_box(bm, center, size, mat_idx=0, rot_euler=(0, 0, 0)):
    """Add an oriented box to bmesh with material index."""
    sx, sy, sz = size
    mat = Matrix.Translation(center) @ Euler(rot_euler, "XYZ").to_matrix().to_4x4() @ Matrix.Diagonal((sx, sy, sz, 1.0))
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=mat)
    verts = set(res["verts"])
    for f in bm.faces:
        if all(v in verts for v in f.verts):
            f.material_index = mat_idx
    return res["verts"]


def add_cylinder(bm, center, radius_bottom, radius_top, depth, segments=16, mat_idx=0, rot_euler=(0, 0, 0)):
    mat = Matrix.Translation(center) @ Euler(rot_euler, "XYZ").to_matrix().to_4x4()
    res = bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segments,
        radius1=radius_bottom,
        radius2=radius_top,
        depth=depth,
        matrix=mat,
    )
    verts = set(res["verts"])
    for f in bm.faces:
        if all(v in verts for v in f.verts):
            f.material_index = mat_idx
    return res["verts"]


def finalize_mesh_obj(name, bm, materials, parent=None, origin_world=None, smooth_angle_deg=35.0, uv_scale=1.0):
    """Convert bmesh to Blender Object, optionally shifting local origin for rigidbody destructibility."""
    if origin_world is not None:
        shift = Vector(origin_world)
        for v in bm.verts:
            v.co -= shift
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    box_uv_bmesh(bm, scale=uv_scale)

    # Split sharp edges (> smooth_angle_deg) so flat walls/roofs/windows have crisp normals
    # while curved cylinders and spherical radomes remain smoothly shaded.
    rad = math.radians(smooth_angle_deg)
    sharp_edges = [
        e for e in bm.edges
        if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > rad
    ]
    if sharp_edges:
        bmesh.ops.split_edges(bm, edges=sharp_edges)

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()

    for m in materials:
        mesh.materials.append(m)

    mesh.polygons.foreach_set("use_smooth", [True] * len(mesh.polygons))
    obj = bpy.data.objects.new(name, mesh)
    if origin_world is not None:
        obj.location = Vector(origin_world)
    bpy.context.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


def build_rubble_mound(name, footprint_w, footprint_d, height, mats_list, rubble_idx, steel_idx, parent, seed=101):
    """Build a scorched collapsed concrete & rebar rubble mound inside building footprint."""
    rng = np.random.default_rng(seed)
    bm = bmesh.new()
    # Base jagged rubble heap
    n_slabs = 18
    for i in range(n_slabs):
        rx = rng.uniform(-footprint_w * 0.40, footprint_w * 0.40)
        ry = rng.uniform(-footprint_d * 0.40, footprint_d * 0.40)
        dist = math.sqrt((rx / (footprint_w * 0.5 + 1e-6)) ** 2 + (ry / (footprint_d * 0.5 + 1e-6)) ** 2)
        h_local = max(0.35, height * (1.0 - 0.65 * dist)) * rng.uniform(0.6, 1.15)
        sw = rng.uniform(2.0, min(6.5, footprint_w * 0.30))
        sd = rng.uniform(2.0, min(6.5, footprint_d * 0.30))
        sh = rng.uniform(0.45, max(0.85, h_local * 0.55))
        rot = (rng.uniform(-0.35, 0.35), rng.uniform(-0.35, 0.35), rng.uniform(0, math.pi))
        add_box(bm, (rx, ry, h_local * 0.45), (sw, sd, sh), mat_idx=rubble_idx, rot_euler=rot)

    # Protruding bent steel girders / rebar
    for i in range(10):
        rx = rng.uniform(-footprint_w * 0.32, footprint_w * 0.32)
        ry = rng.uniform(-footprint_d * 0.32, footprint_d * 0.32)
        blen = rng.uniform(2.2, 5.2)
        rot = (rng.uniform(-0.6, 0.6), rng.uniform(-0.6, 0.6), rng.uniform(0, math.pi))
        add_box(bm, (rx, ry, height * 0.55), (0.16, blen, 0.16), mat_idx=steel_idx, rot_euler=rot)

    obj = finalize_mesh_obj(name, bm, mats_list, parent=parent, origin_world=(0, 0, 0))
    return obj


def export_gltf(root_obj, filepath):
    """Export root_obj and its entire hierarchy to GLTF 2.0 (separate .gltf + .bin)."""
    ensure_dir(os.path.dirname(filepath))
    bpy.ops.object.select_all(action="DESELECT")

    def select_recursive(o):
        o.select_set(True)
        for ch in o.children:
            select_recursive(ch)

    select_recursive(root_obj)
    bpy.context.view_layer.objects.active = root_obj
    bpy.ops.export_scene.gltf(
        filepath=filepath,
        export_format="GLTF_SEPARATE",
        use_selection=True,
        export_apply=True,
        export_yup=True,
        export_materials="EXPORT",
        export_texcoords=True,
        export_normals=True,
    )
    # Count triangles
    tris = 0
    stack = [root_obj]
    while stack:
        o = stack.pop()
        if o.type == "MESH" and o.data:
            o.data.calc_loop_triangles()
            tris += len(o.data.loop_triangles)
        stack.extend(o.children)
    print(f"[EXPORT] {filepath} ({tris} tris)")
    return tris


def setup_studio_render(samples=48, res_x=1280, res_y=800):
    """Configure bright tropical daylight studio Cycles render for AAA visual inspection."""
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = samples
    scene.cycles.use_denoising = True
    scene.render.resolution_x = res_x
    scene.render.resolution_y = res_y
    scene.render.image_settings.file_format = "PNG"
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.view_settings.exposure = -2.35

    # Bright sunlit tropical sky
    world = bpy.data.worlds.new("StudioWorld")
    scene.world = world
    world.use_nodes = True
    nt = world.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputWorld")
    bg = nt.nodes.new("ShaderNodeBackground")
    sky = nt.nodes.new("ShaderNodeTexSky")
    sky.sky_type = "MULTIPLE_SCATTERING"
    sky.sun_elevation = math.radians(38.0)
    sky.sun_rotation = math.radians(42.0)
    sky.air_density = 1.0
    bg.inputs["Strength"].default_value = 0.28
    nt.links.new(sky.outputs["Color"], bg.inputs["Color"])
    nt.links.new(bg.outputs["Background"], out.inputs["Surface"])

    # Crisp sun key light
    sun_data = bpy.data.lights.new("SunKey", type="SUN")
    sun_data.energy = 2.8
    sun_data.angle = math.radians(1.2)
    sun_data.color = (1.0, 0.97, 0.92)
    sun_obj = bpy.data.objects.new("SunKey", sun_data)
    sun_obj.rotation_euler = (math.radians(52), math.radians(15), math.radians(-38))
    bpy.context.collection.objects.link(sun_obj)

    # Natural island turf / coral gravel studio ground plane
    bm = bmesh.new()
    add_box(bm, (0, 0, -0.52), (1600, 1600, 1.0), mat_idx=0)
    gmat = make_pbr_material("Mat_Studio_Ground", None, color=(0.30, 0.34, 0.26), rough=0.94, metal=0.0)
    ground = finalize_mesh_obj("_StudioGround", bm, [gmat])
    return ground


def render_camera(filepath, cam_pos, target_pos, lens=38.0):
    """Place a camera looking at target_pos and render to filepath."""
    cam_data = bpy.data.cameras.new("RenderCam")
    cam_data.lens = lens
    cam_data.clip_end = 2500.0
    cam_obj = bpy.data.objects.new("RenderCam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector(cam_pos)
    direction = Vector(target_pos) - Vector(cam_pos)
    cam_obj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.camera = cam_obj
    bpy.context.scene.render.filepath = filepath
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam_obj, do_unlink=True)
    bpy.data.cameras.remove(cam_data, do_unlink=True)
    print(f"[RENDER] {filepath}")
