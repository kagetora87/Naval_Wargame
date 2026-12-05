"""
AAA USMC Oshkosh M1278/M1280 JLTV 4-Door Armored Command Vehicle (NMESIS Leader / C2 Vehicle)
Pass 2 AAA Hard-Surface Build: Squat recessed JLTV ballistic windows, inward-canted faceted cab,
deep-dish 8-lug CTIS road wheels, recessed Donaldson cyclonic air filter, cleanly mitered OGPK turret
with perforated M2HB .50 cal, gusseted cargo rack + draped canvas tarp, perforated exhaust, & black CARC stencils.

Coordinate system:
  Blender: +Y forward (front bumper), +X right (starboard), +Z up, tires resting flush at Z = 0.0.
  glTF export_yup=True -> Godot: -Z forward, +X right, +Y up.
  Door swings (Godot +Y / Blender +Z):
    Door_FL, Door_RL: NEGATIVE (0 deg closed -> -65 deg swung outward to -X)
    Door_FR, Door_RR: POSITIVE (0 deg closed -> +65 deg swung outward to +X)
  Turret:
    Turret_Train: rotates 360 deg around Godot +Y / Blender +Z
    Turret_Elev: rotates around Godot +X / Blender +X (positive pitches muzzle UP)
"""

import os
import math
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix

# ==============================================================================
# PATHS
# ==============================================================================
OUT_DIR = r"D:\Naval Wargame\assets\vehicles\jltv"
TEX_DIR = os.path.join(OUT_DIR, "textures")
GLTF_PATH = os.path.join(OUT_DIR, "jltv.gltf")
RENDER_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\b948ef4d-380a-4f3b-aa6d-251d56f230ac"

os.makedirs(TEX_DIR, exist_ok=True)
os.makedirs(RENDER_DIR, exist_ok=True)

# ==============================================================================
# BITMAP FONT (5x7) FOR CRISP BLACK CARC MILITARY STENCILS
# ==============================================================================
FONT_5X7 = {
    'A': ["01110", "10001", "10001", "11111", "10001", "10001", "10001"],
    'B': ["11110", "10001", "10001", "11110", "10001", "10001", "11110"],
    'C': ["01110", "10001", "10000", "10000", "10000", "10001", "01110"],
    'D': ["11110", "10001", "10001", "10001", "10001", "10001", "11110"],
    'E': ["11111", "10000", "10000", "11110", "10000", "10000", "11111"],
    'F': ["11111", "10000", "10000", "11110", "10000", "10000", "10000"],
    'G': ["01110", "10001", "10000", "10111", "10001", "10001", "01110"],
    'H': ["10001", "10001", "10001", "11111", "10001", "10001", "10001"],
    'I': ["01110", "00100", "00100", "00100", "00100", "00100", "01110"],
    'J': ["00111", "00010", "00010", "00010", "10010", "10010", "01100"],
    'K': ["10001", "10010", "10100", "11000", "10100", "10010", "10001"],
    'L': ["10000", "10000", "10000", "10000", "10000", "10000", "11111"],
    'M': ["10001", "11011", "10101", "10101", "10001", "10001", "10001"],
    'N': ["10001", "11001", "10101", "10011", "10001", "10001", "10001"],
    'O': ["01110", "10001", "10001", "10001", "10001", "10001", "01110"],
    'P': ["11110", "10001", "10001", "11110", "10000", "10000", "10000"],
    'R': ["11110", "10001", "10001", "11110", "10100", "10010", "10001"],
    'S': ["01111", "10000", "10000", "01110", "00001", "00001", "11110"],
    'T': ["11111", "00100", "00100", "00100", "00100", "00100", "00100"],
    'U': ["10001", "10001", "10001", "10001", "10001", "10001", "01110"],
    'V': ["10001", "10001", "10001", "10001", "10001", "01010", "00100"],
    'W': ["10001", "10001", "10001", "10101", "10101", "11011", "10001"],
    'X': ["10001", "10001", "01010", "00100", "01010", "10001", "10001"],
    '0': ["01110", "10011", "10101", "10101", "11001", "10001", "01110"],
    '1': ["00100", "01100", "00100", "00100", "00100", "00100", "01110"],
    '2': ["01110", "10001", "00001", "00110", "01000", "10000", "11111"],
    '3': ["11110", "00001", "00001", "01110", "00001", "00001", "11110"],
    '4': ["00010", "00110", "01010", "10010", "11111", "00010", "00010"],
    '5': ["11111", "10000", "11110", "00001", "00001", "10001", "01110"],
    '6': ["01110", "10000", "11110", "10001", "10001", "10001", "01110"],
    '7': ["11111", "00001", "00010", "00100", "01000", "01000", "01000"],
    '8': ["01110", "10001", "10001", "01110", "10001", "10001", "01110"],
    '9': ["01110", "10001", "10001", "01111", "00001", "00001", "01110"],
    '-': ["00000", "00000", "00000", "11111", "00000", "00000", "00000"],
    ' ': ["00000", "00000", "00000", "00000", "00000", "00000", "00000"],
}


def draw_text(img, text, x0, y0, scale, color):
    h, w, _ = img.shape
    cx = x0
    for ch in text.upper():
        glyph = FONT_5X7.get(ch, FONT_5X7[' '])
        for row_idx, row in enumerate(glyph):
            for col_idx, bit in enumerate(row):
                if bit == '1':
                    px0 = cx + col_idx * scale
                    py0 = y0 + (6 - row_idx) * scale
                    px1 = min(w, px0 + scale)
                    py1 = min(h, py0 + scale)
                    if px0 >= 0 and py0 >= 0 and px0 < w and py0 < h:
                        img[py0:py1, px0:px1] = color
        cx += 6 * scale


def save_np_png(arr_rgb, filepath, is_srgb=True):
    h, w, _ = arr_rgb.shape
    rgba = np.ones((h, w, 4), dtype=np.float32)
    rgba[:, :, :3] = np.clip(arr_rgb, 0.0, 1.0)
    img_name = os.path.basename(filepath)
    if img_name in bpy.data.images:
        bpy.data.images.remove(bpy.data.images[img_name])
    img = bpy.data.images.new(img_name, width=w, height=h, alpha=False, float_buffer=False)
    img.colorspace_settings.name = 'sRGB' if is_srgb else 'Non-Color'
    img.pixels.foreach_set(rgba.ravel())
    img.filepath_raw = filepath
    img.file_format = 'PNG'
    img.save()
    return img


def height_to_normal(height, strength=3.0):
    gx = np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)
    gy = np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)
    nx = -gx * strength
    ny = -gy * strength
    nz = np.ones_like(height)
    norm = np.sqrt(nx * nx + ny * ny + nz * nz) + 1e-8
    out = np.zeros((height.shape[0], height.shape[1], 3), dtype=np.float32)
    out[:, :, 0] = (nx / norm) * 0.5 + 0.5
    out[:, :, 1] = (ny / norm) * 0.5 + 0.5
    out[:, :, 2] = (nz / norm) * 0.5 + 0.5
    return out


def value_noise_2d(h, w, cell, seed=0):
    rng = np.random.default_rng(seed)
    gh, gw = max(2, h // cell), max(2, w // cell)
    grid = rng.random((gh, gw), dtype=np.float32)
    y = np.linspace(0, gh, h, endpoint=False)
    x = np.linspace(0, gw, w, endpoint=False)
    yi = np.floor(y).astype(np.int32)
    xi = np.floor(x).astype(np.int32)
    yf = (y - yi)[:, None]
    xf = (x - xi)[None, :]
    yi1 = (yi + 1) % gh
    xi1 = (xi + 1) % gw
    c00 = grid[yi[:, None], xi[None, :]]
    c10 = grid[yi[:, None], xi1[None, :]]
    c01 = grid[yi1[:, None], xi[None, :]]
    c11 = grid[yi1[:, None], xi1[None, :]]
    sx = xf * xf * (3.0 - 2.0 * xf)
    sy = yf * yf * (3.0 - 2.0 * yf)
    return (c00 * (1 - sx) + c10 * sx) * (1 - sy) + (c01 * (1 - sx) + c11 * sx) * sy


def fbm_2d(h, w, seed=0):
    n = np.zeros((h, w), dtype=np.float32)
    for cell, amp, s in [(256, 0.45, 1), (64, 0.30, 2), (16, 0.17, 3), (4, 0.08, 4)]:
        n += value_noise_2d(h, w, cell, seed + s * 17) * amp
    return n


# ==============================================================================
# 1. GENERATE 2048x2048 AAA PBR TEXTURE SET (WEATHERED USMC CARC DESERT TAN)
# ==============================================================================
def generate_all_textures():
    print("[JLTV] Generating 2048x2048 AAA CARC Desert Tan PBR textures...")
    S = 2048
    yy, xx = np.ogrid[:S, :S]

    # ------------------------------------------------------------------
    # A. BODY TEXTURE SET (Weathered USMC CARC Desert Tan 686A + Dense Bolt Rows)
    # ------------------------------------------------------------------
    noise_c = fbm_2d(S, S, seed=401)
    fine_c = value_noise_2d(S, S, 4, seed=409)

    base_tan = np.array([0.700, 0.608, 0.452], dtype=np.float32)
    albedo = np.ones((S, S, 3), dtype=np.float32) * base_tan
    albedo += (noise_c[:, :, None] - 0.5) * np.array([0.072, 0.065, 0.052], dtype=np.float32)
    albedo += (fine_c[:, :, None] - 0.5) * 0.022

    height = np.ones((S, S), dtype=np.float32) * 0.5 + (noise_c - 0.5) * 0.036 + (fine_c - 0.5) * 0.020
    ao = np.ones((S, S), dtype=np.float32)
    rough = np.ones((S, S), dtype=np.float32) * 0.85 + (noise_c - 0.5) * 0.14
    metal = np.zeros((S, S), dtype=np.float32)

    panel_x = [0, 512, 1024, 1536, 2048]
    panel_y = [0, 512, 1024, 1536, 2048]
    rng = np.random.default_rng(77)
    for i in range(len(panel_y) - 1):
        for j in range(len(panel_x) - 1):
            albedo[panel_y[i]:panel_y[i + 1], panel_x[j]:panel_x[j + 1]] += rng.uniform(-0.016, 0.016)

    for px in panel_x[1:-1]:
        height[:, px - 2:px + 2] -= 0.16
        ao[:, px - 4:px + 4] *= 0.80
        albedo[:, px - 2:px + 2] *= 0.84
    for py in panel_y[1:-1]:
        height[py - 2:py + 2, :] -= 0.16
        ao[py - 4:py + 4, :] *= 0.80
        albedo[py - 2:py + 2, :] *= 0.84

    # Dense armor hex-bolt / rivet rows along seams
    for py in panel_y[1:-1]:
        for offset in (-16, 16):
            ry = py + offset
            for rx in range(28, S - 20, 64):
                ys = slice(max(0, ry - 7), min(S, ry + 8))
                xs = slice(max(0, rx - 7), min(S, rx + 8))
                r2 = (yy[ys, :] - ry) ** 2 + (xx[:, xs] - rx) ** 2
                mask = r2 <= 22
                ring = (r2 > 18) & (r2 <= 34)
                height[ys, xs][mask] += 0.18
                ao[ys, xs][ring] *= 0.78
                albedo[ys, xs][ring] *= 0.88
                metal[ys, xs][mask] = 0.28
                rough[ys, xs][mask] = 0.52

    # Desert dust & subtle oil/grime breakup
    dust_mask = np.clip((noise_c - 0.48) * 0.56, 0.0, 0.30)
    dust_col = np.array([0.58, 0.51, 0.40], dtype=np.float32)
    albedo = albedo * (1.0 - dust_mask[:, :, None]) + dust_col * dust_mask[:, :, None]
    rough = np.clip(rough + dust_mask * 0.10, 0.46, 0.96)

    save_np_png(albedo, os.path.join(TEX_DIR, "jltv_body_albedo.png"), is_srgb=True)
    save_np_png(height_to_normal(height, strength=4.2), os.path.join(TEX_DIR, "jltv_body_normal.png"), is_srgb=False)
    save_np_png(np.stack([np.clip(ao, 0, 1), np.clip(rough, 0, 1), np.clip(metal, 0, 1)], axis=-1),
                os.path.join(TEX_DIR, "jltv_body_orm.png"), is_srgb=False)

    # ------------------------------------------------------------------
    # B. CANVAS CARGO TARP TEXTURE SET (Woven Khaki Cloth + Fold Shading)
    # ------------------------------------------------------------------
    CS = 1024
    nc = fbm_2d(CS, CS, seed=505)
    cy_g, cx_g = np.ogrid[:CS, :CS]
    weave = (np.sin(cx_g * 0.9) * np.sin(cy_g * 0.9)) * 0.5 + 0.5
    folds = np.sin(cx_g * 0.032 + nc * 2.5) * 0.5 + 0.5
    canvas_base = np.array([0.55, 0.47, 0.34], dtype=np.float32)
    c_alb = np.ones((CS, CS, 3), dtype=np.float32) * canvas_base
    c_alb += (nc[:, :, None] - 0.5) * 0.08 + (folds[:, :, None] - 0.5) * 0.06 + (weave[:, :, None] - 0.5) * 0.025
    c_h = 0.5 + (folds - 0.5) * 0.22 + (nc - 0.5) * 0.12 + (weave - 0.5) * 0.06
    c_orm = np.stack([np.clip(0.85 + folds * 0.15, 0.7, 1.0),
                      np.ones((CS, CS), dtype=np.float32) * 0.92,
                      np.zeros((CS, CS), dtype=np.float32)], axis=-1)
    save_np_png(c_alb, os.path.join(TEX_DIR, "jltv_canvas_albedo.png"), is_srgb=True)
    save_np_png(height_to_normal(c_h, strength=4.5), os.path.join(TEX_DIR, "jltv_canvas_normal.png"), is_srgb=False)
    save_np_png(c_orm, os.path.join(TEX_DIR, "jltv_canvas_orm.png"), is_srgb=False)

    # ------------------------------------------------------------------
    # C. TIRE TEXTURE SET (2048x2048 Smooth Dark Matte Sidewalls + Dusty Tread, ZERO Sidewall Seam!)
    # UV Layout:
    #   Outer sidewall faces use planar circular UV in [0..0.5, 0..1.0] (uniform smooth dark rubber, flat normal!)
    #   Tread crown faces use [0.5..1.0, 0..1.0] (dusty desert rubber + subtle tread siping)
    # ------------------------------------------------------------------
    noise_t = fbm_2d(S, S, seed=603)
    fine_t = value_noise_2d(S, S, 4, seed=617)
    rubber_dark = np.array([0.075, 0.078, 0.082], dtype=np.float32)
    dust_tread = np.array([0.22, 0.195, 0.16], dtype=np.float32)

    u_x = np.linspace(0.0, 1.0, S)[None, :]
    in_tread = (u_x >= 0.50).astype(np.float32)

    alb_t = np.ones((S, S, 3), dtype=np.float32) * rubber_dark + (fine_t[:, :, None] - 0.5) * 0.010
    tread_dust = in_tread * (0.18 + 0.30 * noise_t)
    alb_t = alb_t * (1.0 - tread_dust[:, :, None]) + dust_tread * tread_dust[:, :, None]

    # Flat normal on sidewall half (u < 0.50) so ZERO tangent seam can ever appear!
    h_t = np.ones((S, S), dtype=np.float32) * 0.5 + in_tread * ((fine_t - 0.5) * 0.05)
    ao_t = np.broadcast_to(np.clip(0.92 - in_tread * 0.10, 0.72, 1.0), (S, S)).copy()
    rough_t = np.clip(0.88 + (fine_t - 0.5) * 0.04, 0.82, 0.95)
    metal_t = np.zeros((S, S), dtype=np.float32)

    save_np_png(alb_t, os.path.join(TEX_DIR, "jltv_tire_albedo.png"), is_srgb=True)
    save_np_png(height_to_normal(h_t, strength=2.0), os.path.join(TEX_DIR, "jltv_tire_normal.png"), is_srgb=False)
    save_np_png(np.stack([ao_t, rough_t, metal_t], axis=-1), os.path.join(TEX_DIR, "jltv_tire_orm.png"), is_srgb=False)

    # ------------------------------------------------------------------
    # D. DETAIL MAPS (Diamond Grille, Perforated Exhaust/M2HB Jacket, Black CARC Stencils)
    # ------------------------------------------------------------------
    gs = 512
    gy, gx = np.ogrid[:gs, :gs]
    d1 = np.abs(((gx + gy) % 24) - 12)
    d2 = np.abs(((gx - gy) % 24) - 12)
    wire = ((d1 < 2.2) | (d2 < 2.2)).astype(np.float32)
    gr_alb = np.ones((gs, gs, 3), dtype=np.float32) * np.array([0.014, 0.016, 0.018], dtype=np.float32)
    gr_alb = gr_alb * (1.0 - wire[:, :, None]) + np.array([0.072, 0.076, 0.082], dtype=np.float32) * wire[:, :, None]
    save_np_png(gr_alb, os.path.join(TEX_DIR, "jltv_grille_albedo.png"), is_srgb=True)
    save_np_png(height_to_normal(wire * 0.6, strength=5.0), os.path.join(TEX_DIR, "jltv_grille_normal.png"), is_srgb=False)

    # Perforated Metallic Heat Shield / M2HB Barrel Cooling Jacket Texture
    px_m = (gx % 20) - 10
    py_m = (gy % 20) - 10
    hole = ((px_m * px_m + py_m * py_m) < 28).astype(np.float32)
    pf_alb = np.ones((gs, gs, 3), dtype=np.float32) * np.array([0.11, 0.11, 0.11], dtype=np.float32)
    pf_alb = pf_alb * (1.0 - hole[:, :, None]) + np.array([0.012, 0.012, 0.012], dtype=np.float32) * hole[:, :, None]
    save_np_png(pf_alb, os.path.join(TEX_DIR, "jltv_perforated_albedo.png"), is_srgb=True)
    save_np_png(height_to_normal(1.0 - hole * 0.75, strength=5.0), os.path.join(TEX_DIR, "jltv_perforated_normal.png"), is_srgb=False)

    # Crisp Black CARC Stencil on matching Desert Tan ("USMC 628104")
    st_w, st_h = 1024, 256
    st = np.ones((st_h, st_w, 3), dtype=np.float32) * base_tan
    st += (value_noise_2d(st_h, st_w, 16, seed=88)[:, :, None] - 0.5) * 0.03
    draw_text(st, "USMC 628104", 55, 86, 13, np.array([0.09, 0.09, 0.08]))
    save_np_png(st, os.path.join(TEX_DIR, "jltv_hood_stencil.png"), is_srgb=True)

    # Crisp Bold Black CARC Door Stencil ("NO LIFT" / "TIE DOWN" on exact matching Desert Tan — ZERO smudge!)
    ds = np.ones((st_h, st_w, 3), dtype=np.float32) * base_tan
    draw_text(ds, "NO LIFT", 55, 138, 13, np.array([0.07, 0.07, 0.06]))
    draw_text(ds, "TIE DOWN", 55, 28, 13, np.array([0.07, 0.07, 0.06]))
    save_np_png(ds, os.path.join(TEX_DIR, "jltv_door_stencil.png"), is_srgb=True)

    print("[JLTV] All AAA PBR textures generated.")


# ==============================================================================
# 2. PBR MATERIAL BUILDER
# ==============================================================================
def get_or_create_gltf_ao_group():
    name = "glTF Material Output"
    if name in bpy.data.node_groups:
        return bpy.data.node_groups[name]
    ng = bpy.data.node_groups.new(name, "ShaderNodeTree")
    ng.interface.new_socket(name="Occlusion", in_out='INPUT', socket_type='NodeSocketFloat')
    return ng


def make_textured_pbr(name, prefix, normal_strength=1.0):
    mat = bpy.data.materials.new(name)
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    img_alb = bpy.data.images.load(os.path.join(TEX_DIR, f"{prefix}_albedo.png"), check_existing=True)
    img_alb.colorspace_settings.name = 'sRGB'
    tex_alb = nt.nodes.new("ShaderNodeTexImage"); tex_alb.image = img_alb
    nt.links.new(tex_alb.outputs["Color"], bsdf.inputs["Base Color"])

    img_orm = bpy.data.images.load(os.path.join(TEX_DIR, f"{prefix}_orm.png"), check_existing=True)
    img_orm.colorspace_settings.name = 'Non-Color'
    tex_orm = nt.nodes.new("ShaderNodeTexImage"); tex_orm.image = img_orm
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(tex_orm.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])

    gltf_ao = nt.nodes.new("ShaderNodeGroup")
    gltf_ao.node_tree = get_or_create_gltf_ao_group()
    nt.links.new(sep.outputs["Red"], gltf_ao.inputs["Occlusion"])

    img_nrm = bpy.data.images.load(os.path.join(TEX_DIR, f"{prefix}_normal.png"), check_existing=True)
    img_nrm.colorspace_settings.name = 'Non-Color'
    tex_nrm = nt.nodes.new("ShaderNodeTexImage"); tex_nrm.image = img_nrm
    nrm_map = nt.nodes.new("ShaderNodeNormalMap")
    nrm_map.inputs["Strength"].default_value = normal_strength
    nt.links.new(tex_nrm.outputs["Color"], nrm_map.inputs["Color"])
    nt.links.new(nrm_map.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def make_simple_tex_pbr(name, alb_file, nrm_file=None, roughness=0.55, metallic=0.1, nrm_strength=1.0, backface_cull=False):
    mat = bpy.data.materials.new(name)
    mat.use_backface_culling = backface_cull
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    img_alb = bpy.data.images.load(os.path.join(TEX_DIR, alb_file), check_existing=True)
    img_alb.colorspace_settings.name = 'sRGB'
    tex_alb = nt.nodes.new("ShaderNodeTexImage"); tex_alb.image = img_alb
    nt.links.new(tex_alb.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    if nrm_file:
        img_nrm = bpy.data.images.load(os.path.join(TEX_DIR, nrm_file), check_existing=True)
        img_nrm.colorspace_settings.name = 'Non-Color'
        tex_nrm = nt.nodes.new("ShaderNodeTexImage"); tex_nrm.image = img_nrm
        nm = nt.nodes.new("ShaderNodeNormalMap")
        nm.inputs["Strength"].default_value = nrm_strength
        nt.links.new(tex_nrm.outputs["Color"], nm.inputs["Color"])
        nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def make_solid_pbr(name, color, roughness=0.55, metallic=0.1, alpha=1.0, emission=None, emission_strength=0.0):
    mat = bpy.data.materials.new(name)
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    if alpha < 1.0:
        bsdf.inputs["Alpha"].default_value = alpha
        try:
            mat.blend_method = 'BLEND'
        except Exception:
            pass
    if emission is not None and emission_strength > 0.0:
        bsdf.inputs["Emission Color"].default_value = (*emission, 1.0)
        bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def create_materials():
    mats = {}
    mats["body"] = make_textured_pbr("Mat_JLTV_Body", "jltv_body", normal_strength=1.0)
    mats["canvas"] = make_textured_pbr("Mat_JLTV_Canvas", "jltv_canvas", normal_strength=1.05)
    mats["tire"] = make_textured_pbr("Mat_JLTV_Tire", "jltv_tire", normal_strength=0.90)

    mats["grille"] = make_simple_tex_pbr("Mat_JLTV_Grille", "jltv_grille_albedo.png", "jltv_grille_normal.png",
                                         roughness=0.72, metallic=0.35, nrm_strength=1.25)
    mats["perforated"] = make_simple_tex_pbr("Mat_JLTV_Perforated", "jltv_perforated_albedo.png", "jltv_perforated_normal.png",
                                             roughness=0.46, metallic=0.76, nrm_strength=1.4)
    mats["hood_stencil"] = make_simple_tex_pbr("Mat_JLTV_HoodStencil", "jltv_hood_stencil.png",
                                               roughness=0.86, metallic=0.0, backface_cull=True)
    mats["door_stencil"] = make_simple_tex_pbr("Mat_JLTV_DoorStencil", "jltv_door_stencil.png",
                                               roughness=0.86, metallic=0.0, backface_cull=True)

    mats["black_steel"] = make_solid_pbr("Mat_BlackSteel", (0.042, 0.045, 0.048), roughness=0.50, metallic=0.48)
    mats["composite_black"] = make_solid_pbr("Mat_CompositeBlack", (0.028, 0.030, 0.032), roughness=0.78, metallic=0.05)
    mats["gunmetal"] = make_solid_pbr("Mat_Gunmetal", (0.14, 0.15, 0.16), roughness=0.34, metallic=0.82)
    mats["steel_cable"] = make_solid_pbr("Mat_SteelCable", (0.28, 0.29, 0.31), roughness=0.40, metallic=0.88)
    mats["brass"] = make_solid_pbr("Mat_Brass", (0.68, 0.52, 0.18), roughness=0.28, metallic=0.92)
    mats["interior_dark"] = make_solid_pbr("Mat_CabInterior", (0.075, 0.080, 0.078), roughness=0.82, metallic=0.08)
    mats["seat_fabric"] = make_solid_pbr("Mat_SeatFabric", (0.14, 0.13, 0.11), roughness=0.90, metallic=0.0)
    mats["c2_screen"] = make_solid_pbr("Mat_C2Screen", (0.04, 0.24, 0.17), roughness=0.14, metallic=0.1,
                                       emission=(0.12, 0.85, 0.55), emission_strength=2.2)
    mats["glass"] = make_solid_pbr("Mat_BallisticGlass", (0.07, 0.13, 0.12), roughness=0.05, metallic=0.14, alpha=0.32)
    mats["mirror"] = make_solid_pbr("Mat_Mirror", (0.82, 0.85, 0.88), roughness=0.04, metallic=0.98)
    mats["gps_white"] = make_solid_pbr("Mat_GPSWhite", (0.85, 0.85, 0.82), roughness=0.38, metallic=0.02)
    mats["headlight"] = make_solid_pbr("Mat_HeadlightLED", (0.85, 0.88, 0.92), roughness=0.08, metallic=0.15,
                                       emission=(0.90, 0.94, 1.0), emission_strength=2.6)
    mats["amber_light"] = make_solid_pbr("Mat_AmberLED", (0.82, 0.34, 0.03), roughness=0.18, metallic=0.05,
                                         emission=(0.95, 0.40, 0.02), emission_strength=1.8)
    mats["amber_reflector"] = make_solid_pbr("Mat_AmberReflector", (0.52, 0.22, 0.02), roughness=0.35, metallic=0.08)
    mats["tow_red"] = make_solid_pbr("Mat_TowHookRed", (0.62, 0.06, 0.04), roughness=0.42, metallic=0.35)
    mats["tail_red"] = make_solid_pbr("Mat_TailRed", (0.82, 0.04, 0.03), roughness=0.16, metallic=0.05,
                                      emission=(0.95, 0.06, 0.03), emission_strength=2.4)
    return mats


# ==============================================================================
# 3. BMESH & OBJECT HELPERS
# ==============================================================================
def box_project_uvs(bm, scale=0.35):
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


def finalize_mesh(bm, name, mat, parent=None, loc=(0, 0, 0), rot=(0, 0, 0),
                  uv_scale=0.35, auto_uv=True, smooth_angle=35.0):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if auto_uv:
        box_project_uvs(bm, scale=uv_scale)
    mesh = bpy.data.meshes.new(name + "_Mesh")
    bm.to_mesh(mesh)
    bm.free()

    n_polys = len(mesh.polygons)
    if n_polys > 0:
        mesh.polygons.foreach_set("use_smooth", [True] * n_polys)

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    obj.location = loc
    obj.rotation_euler = rot
    if mat is not None:
        if isinstance(mat, list):
            for m in mat:
                obj.data.materials.append(m)
        else:
            obj.data.materials.append(mat)
    if parent is not None:
        obj.parent = parent

    mod = obj.modifiers.new("EdgeSplit", 'EDGE_SPLIT')
    mod.split_angle = math.radians(smooth_angle)
    mod.use_edge_angle = True
    return obj


def add_beveled_box(bm, center, size, bevel=0.014, segments=2, mat_idx=0):
    sx, sy, sz = size
    mat = Matrix.Translation(center) @ Matrix.Diagonal((sx, sy, sz, 1.0))
    ret = bmesh.ops.create_cube(bm, size=1.0, matrix=mat)
    verts = ret["verts"]
    edges = list({e for v in verts for e in v.link_edges})
    for v in verts:
        for f in v.link_faces:
            f.material_index = mat_idx
    if bevel > 0.0:
        b = min(bevel, min(sx, sy, sz) * 0.35)
        res = bmesh.ops.bevel(bm, geom=edges, offset=b, offset_type='OFFSET',
                              segments=segments, profile=0.5, affect='EDGES', clamp_overlap=True)
        for f in res.get("faces", []):
            f.material_index = mat_idx


def add_cylinder_part(bm, p0, p1, r0, r1=None, segs=24, cap=True, mat_idx=0):
    if r1 is None:
        r1 = r0
    v0, v1 = Vector(p0), Vector(p1)
    dv = v1 - v0
    if dv.length < 1e-5:
        return
    mid = (v0 + v1) * 0.5
    quat = Vector((0, 0, 1)).rotation_difference(dv.normalized())
    mat = Matrix.Translation(mid) @ quat.to_matrix().to_4x4()
    ret = bmesh.ops.create_cone(bm, cap_ends=cap, cap_tris=False, segments=segs,
                                radius1=r0, radius2=r1, depth=dv.length, matrix=mat)
    for v in ret["verts"]:
        for f in v.link_faces:
            f.material_index = mat_idx


def add_hollow_tube(bm, p0, p1, r_out, r_in, segs=20, mat_idx=0):
    v0, v1 = Vector(p0), Vector(p1)
    dv = v1 - v0
    if dv.length < 1e-5:
        return
    z_axis = dv.normalized()
    up = Vector((0, 0, 1)) if abs(z_axis.z) < 0.9 else Vector((1, 0, 0))
    x_axis = up.cross(z_axis).normalized()
    y_axis = z_axis.cross(x_axis).normalized()

    out0, out1, in0, in1 = [], [], [], []
    for k in range(segs):
        a = 2.0 * math.pi * k / segs
        dir_r = x_axis * math.cos(a) + y_axis * math.sin(a)
        out0.append(bm.verts.new(v0 + dir_r * r_out))
        out1.append(bm.verts.new(v1 + dir_r * r_out))
        in0.append(bm.verts.new(v0 + dir_r * r_in))
        in1.append(bm.verts.new(v1 + dir_r * r_in))

    for k in range(segs):
        kn = (k + 1) % segs
        for quad in [
            (out0[k], out0[kn], out1[kn], out1[k]),
            (in0[kn], in0[k], in1[k], in1[kn]),
            (out0[kn], out0[k], in0[k], in0[kn]),
            (out1[k], out1[kn], in1[kn], in1[k]),
        ]:
            try:
                f = bm.faces.new(quad)
                f.material_index = mat_idx
            except ValueError:
                pass


def add_loft(bm, sections, closed_loop=True, cap_start=True, cap_end=True, mat_idx=0):
    rings = [[bm.verts.new(Vector(p)) for p in sec] for sec in sections]
    n = len(rings[0])
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        count = n if closed_loop else n - 1
        for j in range(count):
            jn = (j + 1) % n
            try:
                f = bm.faces.new((r0[j], r0[jn], r1[jn], r1[j]))
                f.material_index = mat_idx
            except ValueError:
                pass
    if cap_start and len(rings[0]) >= 3:
        try:
            f = bm.faces.new(list(reversed(rings[0])))
            f.material_index = mat_idx
        except ValueError:
            pass
    if cap_end and len(rings[-1]) >= 3:
        try:
            f = bm.faces.new(rings[-1])
            f.material_index = mat_idx
        except ValueError:
            pass


def make_empty(name, loc=(0, 0, 0), rot=(0, 0, 0), parent=None, size=0.18):
    emp = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(emp)
    emp.empty_display_type = 'ARROWS'
    emp.empty_display_size = size
    emp.location = loc
    emp.rotation_euler = rot
    if parent is not None:
        emp.parent = parent
    return emp


# ==============================================================================
# 4. DEEP-DISH 8-LUG CTIS BEADLOCK WHEELS (LEFT & RIGHT MATCHING SPARE! R = 0.59m)
# ==============================================================================
def build_wheel(name, is_right, mats, parent=None, loc=(0, 0, 0), rot=(0, 0, 0)):
    bm = bmesh.new()
    outer_sign = 1.0 if is_right else -1.0
    uv_layer = bm.loops.layers.uv.verify()

    segs_c = 52
    profile = [
        (-0.155, 0.278), (-0.178, 0.305), (-0.196, 0.365), (-0.200, 0.435),
        (-0.194, 0.500), (-0.174, 0.548), (-0.145, 0.564), (-0.075, 0.567),
        (0.000, 0.568), (0.075, 0.567), (0.145, 0.564), (0.174, 0.548),
        (0.194, 0.500), (0.200, 0.435), (0.196, 0.365), (0.178, 0.305), (0.155, 0.278),
    ]
    rings = []
    for i in range(segs_c):
        ang = (2.0 * math.pi * i) / segs_c
        ca, sa = math.cos(ang), math.sin(ang)
        rings.append([bm.verts.new((px, pr * ca, pr * sa)) for px, pr in profile])

    n_p = len(profile)
    for i in range(segs_c):
        inext = (i + 1) % segs_c
        for j in range(n_p - 1):
            f = bm.faces.new((rings[i][j], rings[inext][j], rings[inext][j + 1], rings[i][j + 1]))
            f.material_index = 0
            # Planar circular UVs on sidewalls (j < 5 or j >= 11) in [0.02..0.48] -> ZERO shading seam!
            # Tread crown faces (5 <= j < 11) in [0.52..0.98]
            is_crown = (5 <= j < 11)
            for lp in f.loops:
                co = lp.vert.co
                if is_crown:
                    lp[uv_layer].uv = (0.55 + ((co.x + 0.16) / 0.32) * 0.40, (i / segs_c))
                else:
                    lp[uv_layer].uv = (0.25 + (co.y / 1.25) * 0.20, 0.50 + (co.z / 1.25) * 0.40)

    n_lugs = 24
    for side in (-1, 1):
        for k in range(n_lugs):
            ang = (2.0 * math.pi * (k + (0.5 if side > 0 else 0.0))) / n_lugs
            r_mid = 0.573
            cy, cz = r_mid * math.cos(ang), r_mid * math.sin(ang)
            radial = Vector((0, math.cos(ang), math.sin(ang)))
            tang = Vector((0, -math.sin(ang), math.cos(ang)))
            rot_m = Matrix(((1, tang.x, radial.x, 0), (0, tang.y, radial.y, 0),
                            (0, tang.z, radial.z, 0), (0, 0, 0, 1)))
            lug_m = Matrix.Translation((side * 0.118, cy, cz)) @ rot_m @ Matrix.Rotation(side * 0.28, 4, 'Z') @ Matrix.Diagonal((0.105, 0.092, 0.032, 1.0))
            ret = bmesh.ops.create_cube(bm, size=1.0, matrix=lug_m)
            edges = list({e for v in ret["verts"] for e in v.link_edges})
            res = bmesh.ops.bevel(bm, geom=edges, offset=0.008, segments=1, affect='EDGES', clamp_overlap=True)
            for v in [vv for vv in res.get("verts", []) if vv.is_valid]:
                rad_limit = 0.590 - max(0.0, (abs(v.co.x) - 0.125) * 0.22)
                rad_yz = math.hypot(v.co.y, v.co.z)
                if rad_yz > rad_limit:
                    s = rad_limit / rad_yz
                    v.co.y *= s; v.co.z *= s
                for f in v.link_faces:
                    f.material_index = 0
                    for lp in f.loops:
                        lp[uv_layer].uv = (0.75, k / n_lugs)

            ang2 = ang + math.pi / n_lugs
            cy2, cz2 = r_mid * math.cos(ang2), r_mid * math.sin(ang2)
            radial2 = Vector((0, math.cos(ang2), math.sin(ang2)))
            tang2 = Vector((0, -math.sin(ang2), math.cos(ang2)))
            rot_m2 = Matrix(((1, tang2.x, radial2.x, 0), (0, tang2.y, radial2.y, 0),
                             (0, tang2.z, radial2.z, 0), (0, 0, 0, 1)))
            lug_m2 = Matrix.Translation((side * 0.036, cy2, cz2)) @ rot_m2 @ Matrix.Rotation(-side * 0.18, 4, 'Z') @ Matrix.Diagonal((0.058, 0.088, 0.032, 1.0))
            ret2 = bmesh.ops.create_cube(bm, size=1.0, matrix=lug_m2)
            for v in ret2["verts"]:
                rad_yz = math.hypot(v.co.y, v.co.z)
                if rad_yz > 0.590:
                    s = 0.590 / rad_yz
                    v.co.y *= s; v.co.z *= s
                for f in v.link_faces:
                    f.material_index = 0
                    for lp in f.loops:
                        lp[uv_layer].uv = (0.75, k / n_lugs)

    # FIXED: Inner barrel spans from INBOARD (-0.155 * outer_sign) to recessed dish (+0.045 * outer_sign),
    # leaving BOTH left & right wheels deeply dished identically to the spare tire!
    add_cylinder_part(bm, (-0.155 * outer_sign, 0, 0), (0.045 * outer_sign, 0, 0), 0.282, 0.282, segs=32, cap=True, mat_idx=1)
    add_hollow_tube(bm, (0.040 * outer_sign, 0, 0), (0.165 * outer_sign, 0, 0), 0.286, 0.238, segs=32, mat_idx=1)
    add_hollow_tube(bm, (0.155 * outer_sign, 0, 0), (0.178 * outer_sign, 0, 0), 0.294, 0.234, segs=32, mat_idx=1)
    for k in range(24):
        a = 2.0 * math.pi * k / 24.0
        add_cylinder_part(bm, (outer_sign * 0.172, 0.264 * math.cos(a), 0.264 * math.sin(a)),
                          (outer_sign * 0.192, 0.264 * math.cos(a), 0.264 * math.sin(a)), 0.009, 0.009, segs=6, cap=True, mat_idx=2)
    add_cylinder_part(bm, (outer_sign * 0.038, 0, 0), (outer_sign * 0.082, 0, 0), 0.230, 0.200, segs=28, cap=True, mat_idx=1)
    for k in range(8):
        a = 2.0 * math.pi * k / 8.0
        add_cylinder_part(bm, (outer_sign * 0.072, 0.156 * math.cos(a), 0.156 * math.sin(a)),
                          (outer_sign * 0.132, 0.156 * math.cos(a), 0.156 * math.sin(a)), 0.020, 0.017, segs=6, cap=True, mat_idx=2)
    add_cylinder_part(bm, (outer_sign * 0.080, 0, 0), (outer_sign * 0.166, 0, 0), 0.106, 0.084, segs=24, cap=True, mat_idx=1)
    add_cylinder_part(bm, (outer_sign * 0.166, 0, 0), (outer_sign * 0.192, 0, 0), 0.068, 0.056, segs=18, cap=True, mat_idx=2)

    return finalize_mesh(bm, name, [mats["tire"], mats["black_steel"], mats["gunmetal"]],
                         parent=parent, loc=loc, rot=rot, auto_uv=False, smooth_angle=68.0)


# ==============================================================================
# 5. CHASSIS, TAK-4i, WINCH, RECESSED AIR FILTER, HOLLOW CAB, CARGO RACK & DETAILS
# ==============================================================================
def build_jltv_chassis_and_cab(mats):
    # --- A. Undercarriage, TAK-4i, Detailed Winch, Recessed Air Filter, Perforated Exhaust & Masts ---
    bm_u = bmesh.new()
    # Material slots: 0=black_steel, 1=composite_black, 2=gunmetal, 3=gps_white, 4=perforated, 5=steel_cable, 6=tow_red, 7=body

    for sx in (-0.44, 0.44):
        add_beveled_box(bm_u, (sx, 0.02, 0.78), (0.14, 5.30, 0.22), bevel=0.015, mat_idx=0)
    for cy in (-2.46, -1.88, -0.60, 0.65, 1.88, 2.52):
        add_beveled_box(bm_u, (0.0, cy, 0.78), (0.86, 0.14, 0.18), bevel=0.012, mat_idx=0)

    # V-Hull Mine-Blast Armored Belly Skid Plate (narrowed so TAK-4i lower A-arms & shocks read clearly!)
    skid_secs = [
        [(-0.34, 1.66, 0.48), (0.0, 1.66, 0.43), (0.34, 1.66, 0.48), (0.34, 1.66, 0.54), (-0.34, 1.66, 0.54)],
        [(-0.33, 2.56, 0.52), (0.0, 2.56, 0.48), (0.33, 2.56, 0.52), (0.33, 2.56, 0.58), (-0.33, 2.56, 0.58)],
        [(-0.30, 2.84, 0.78), (0.0, 2.84, 0.76), (0.30, 2.84, 0.78), (0.30, 2.84, 0.84), (-0.30, 2.84, 0.84)],
    ]
    add_loft(bm_u, skid_secs, closed_loop=True, mat_idx=0)
    add_beveled_box(bm_u, (0.0, 0.15, 0.66), (0.44, 0.74, 0.30), bevel=0.03, mat_idx=0)
    add_cylinder_part(bm_u, (0.0, -1.88, 0.54), (0.0, 1.88, 0.54), 0.052, 0.052, segs=16, mat_idx=0)

    # TAK-4i Independent Suspension + Black Inner Wheel-Well Liners
    for ay in (1.88, -1.88):
        add_beveled_box(bm_u, (0.0, ay, 0.54), (0.38, 0.34, 0.28), bevel=0.04, mat_idx=0)
        for s in (-1, 1):
            add_cylinder_part(bm_u, (s * 0.16, ay, 0.55), (s * 0.82, ay, 0.59), 0.038, 0.038, segs=14, mat_idx=0)
            add_cylinder_part(bm_u, (s * 0.34, ay + 0.24, 0.48), (s * 0.80, ay + 0.05, 0.46), 0.034, 0.030, segs=12, mat_idx=0)
            add_cylinder_part(bm_u, (s * 0.34, ay - 0.24, 0.48), (s * 0.80, ay - 0.05, 0.46), 0.034, 0.030, segs=12, mat_idx=0)
            add_cylinder_part(bm_u, (s * 0.38, ay + 0.19, 0.78), (s * 0.80, ay + 0.03, 0.74), 0.028, 0.025, segs=12, mat_idx=0)
            add_cylinder_part(bm_u, (s * 0.38, ay - 0.19, 0.78), (s * 0.80, ay - 0.03, 0.74), 0.028, 0.025, segs=12, mat_idx=0)
            add_beveled_box(bm_u, (s * 0.82, ay, 0.60), (0.11, 0.19, 0.32), bevel=0.015, mat_idx=0)
            p_bot, p_top = Vector((s * 0.68, ay - 0.06, 0.50)), Vector((s * 0.50, ay - 0.06, 1.06))
            add_cylinder_part(bm_u, p_bot, p_top, 0.040, 0.040, segs=14, mat_idx=2)
            for k in range(7):
                t0 = 0.18 + k * 0.095
                add_cylinder_part(bm_u, p_bot.lerp(p_top, t0), p_bot.lerp(p_top, t0 + 0.042), 0.066, 0.066, segs=14, mat_idx=0)
            # Matte-black inner wheel-well arch liner hugging inside the thick armor fenders!
            r_wl = 0.68 if ay > 0 else 0.65
            x0, x1 = (s * 0.76, s * 1.14) if s > 0 else (s * 1.14, s * 0.76)
            wl_rings = []
            for k in range(17):
                ang = math.radians(16 + 148 * k / 16.0)
                py = ay + math.cos(ang) * r_wl
                pz = 0.64 + math.sin(ang) * (r_wl - 0.02)
                wl_rings.append([(x0, py, pz - 0.02), (x1, py, pz - 0.02), (x1, py, pz + 0.02), (x0, py, pz + 0.02)])
            add_loft(bm_u, wl_rings, closed_loop=True, mat_idx=1)

    # --- 3. Detailed Front Recovery Winch (Spooled Cable Drum, 4-Roller Fairlead, Motor, Hook & Clevis!) ---
    add_beveled_box(bm_u, (0.0, 2.86, 0.88), (0.64, 0.24, 0.19), bevel=0.016, mat_idx=0)
    # Spooled steel wire cable drum (ribbed cable wraps!)
    for wx in np.linspace(-0.18, 0.14, 14):
        add_cylinder_part(bm_u, (float(wx), 2.86, 1.07), (float(wx) + 0.020, 2.86, 1.07), 0.105, 0.105, segs=20, mat_idx=5)
    # Left winch motor cylinder + right gear housing + top solenoid control box
    add_cylinder_part(bm_u, (-0.32, 2.86, 1.07), (-0.19, 2.86, 1.07), 0.118, 0.118, segs=22, mat_idx=0)
    add_cylinder_part(bm_u, (0.16, 2.86, 1.07), (0.27, 2.86, 1.07), 0.115, 0.110, segs=22, mat_idx=0)
    add_beveled_box(bm_u, (-0.22, 2.82, 1.21), (0.14, 0.12, 0.09), bevel=0.010, mat_idx=1)
    # Front 4-roller steel hawse fairlead & hanging recovery hook/clevis
    add_cylinder_part(bm_u, (-0.16, 2.98, 1.01), (0.14, 2.98, 1.01), 0.016, 0.016, segs=12, mat_idx=2)
    add_cylinder_part(bm_u, (-0.16, 2.98, 1.13), (0.14, 2.98, 1.13), 0.016, 0.016, segs=12, mat_idx=2)
    add_cylinder_part(bm_u, (-0.16, 2.98, 1.01), (-0.16, 2.98, 1.13), 0.016, 0.016, segs=12, mat_idx=2)
    add_cylinder_part(bm_u, (0.14, 2.98, 1.01), (0.14, 2.98, 1.13), 0.016, 0.016, segs=12, mat_idx=2)
    # Bold red recovery tow hook & clevis hanging from front winch fairlead
    add_beveled_box(bm_u, (0.0, 3.01, 1.04), (0.055, 0.065, 0.11), bevel=0.010, mat_idx=6)
    add_cylinder_part(bm_u, (-0.035, 3.02, 0.99), (0.035, 3.02, 0.99), 0.014, 0.014, segs=10, mat_idx=2)
    # Hollow curved tubular brush-guard horns + heavy tow shackles
    bar_pts = [(-1.18, 2.80, 0.84), (-0.86, 2.93, 0.88), (-0.36, 2.97, 0.89),
               (0.00, 2.97, 0.89), (0.36, 2.97, 0.89), (0.86, 2.93, 0.88), (1.18, 2.80, 0.84)]
    for i in range(len(bar_pts) - 1):
        add_hollow_tube(bm_u, bar_pts[i], bar_pts[i + 1], 0.046, 0.034, segs=18, mat_idx=0)
    for sx in (-0.36, 0.36):
        add_beveled_box(bm_u, (sx, 2.92, 0.89), (0.09, 0.16, 0.14), bevel=0.012, mat_idx=0)
        add_cylinder_part(bm_u, (sx - 0.065, 2.95, 0.89), (sx + 0.065, 2.95, 0.89), 0.022, 0.022, segs=12, mat_idx=2)
        add_cylinder_part(bm_u, (sx - 0.032, 2.95, 0.83), (sx - 0.032, 2.95, 0.75), 0.014, 0.014, segs=10, mat_idx=2)
        add_cylinder_part(bm_u, (sx + 0.032, 2.95, 0.83), (sx + 0.032, 2.95, 0.75), 0.014, 0.014, segs=10, mat_idx=2)
        add_cylinder_part(bm_u, (sx - 0.032, 2.95, 0.75), (sx + 0.032, 2.95, 0.75), 0.014, 0.014, segs=10, mat_idx=2)
    add_cylinder_part(bm_u, (0.78, 2.86, 0.96), (0.78, 2.92, 0.96), 0.082, 0.078, segs=20, cap=True, mat_idx=0)

    # --- 4. Recessed Angled Donaldson Cyclonic Air Filter into Driver-Side Cowl (ref1 & ref3!) ---
    # Horizontal/angled drum recessed neatly into the left cowl cheek with bolted endcap + curved intake stack!
    add_cylinder_part(bm_u, (-0.82, 1.32, 1.48), (-1.04, 1.32, 1.48), 0.155, 0.152, segs=26, cap=True, mat_idx=1)
    add_cylinder_part(bm_u, (-1.04, 1.32, 1.48), (-1.065, 1.32, 1.48), 0.145, 0.130, segs=24, cap=True, mat_idx=2)
    # Curved intake elbow rising cleanly up to compact black mushroom pre-cleaner cap above cowl
    add_cylinder_part(bm_u, (-0.96, 1.28, 1.58), (-0.96, 1.22, 1.78), 0.085, 0.082, segs=20, cap=True, mat_idx=1)
    add_cylinder_part(bm_u, (-0.96, 1.22, 1.78), (-0.96, 1.22, 1.85), 0.135, 0.130, segs=24, cap=True, mat_idx=1)
    add_cylinder_part(bm_u, (-0.96, 1.22, 1.85), (-0.96, 1.22, 1.88), 0.130, 0.065, segs=24, cap=True, mat_idx=1)

    # --- 8. Perforated Exhaust Heat Shield + Spare Tire Carrier Arm + Spring-Base Whips + GPS Tripod ---
    add_cylinder_part(bm_u, (1.02, -1.24, 0.96), (1.02, -1.24, 2.26), 0.058, 0.058, segs=18, mat_idx=0)
    # Real perforated metallic cylindrical heat-shield shroud + clamping bands!
    add_cylinder_part(bm_u, (1.02, -1.24, 1.12), (1.02, -1.24, 1.98), 0.098, 0.098, segs=24, cap=True, mat_idx=4)
    for ez in (1.16, 1.55, 1.94):
        add_cylinder_part(bm_u, (1.02, -1.24, ez), (1.02, -1.24, ez + 0.028), 0.104, 0.104, segs=24, mat_idx=2)
    add_hollow_tube(bm_u, (1.02, -1.24, 2.26), (1.02, -1.36, 2.36), 0.060, 0.048, segs=16, mat_idx=0)

    # Heavy Steel Spare Tire Carrier Arm, Diagonal Brace & Center Hub Retaining Bracket (zero floating spare!)
    add_beveled_box(bm_u, (0.0, -2.66, 1.54), (0.42, 0.14, 0.42), bevel=0.012, mat_idx=0)
    add_cylinder_part(bm_u, (0.0, -2.62, 1.54), (0.0, -2.92, 1.54), 0.088, 0.082, segs=18, mat_idx=0)
    add_cylinder_part(bm_u, (0.0, -2.92, 1.54), (0.0, -2.96, 1.54), 0.135, 0.125, segs=18, mat_idx=2)  # outer retaining hub plate
    # Diagonal structural carrier arms tying spare hub to left/right rear rack uprights & rear bumper!
    add_cylinder_part(bm_u, (-0.88, -2.58, 1.54), (0.0, -2.72, 1.54), 0.034, 0.034, segs=12, mat_idx=0)
    add_cylinder_part(bm_u, (0.88, -2.58, 1.54), (0.0, -2.72, 1.54), 0.034, 0.034, segs=12, mat_idx=0)
    add_cylinder_part(bm_u, (0.0, -2.64, 0.92), (0.0, -2.74, 1.54), 0.042, 0.042, segs=12, mat_idx=0)

    # Flush Windshield Wipers (seated 100% flush along exact raked windshield plane: y=1.03->0.56, z=1.68->2.28!)
    for wx in (-0.36, 0.36):
        p_piv = Vector((wx, 1.03, 1.69))
        p_tip = Vector((wx - 0.14, 0.78, 2.02))
        add_cylinder_part(bm_u, (wx, 1.04, 1.68), p_piv, 0.018, 0.016, segs=10, mat_idx=1)
        add_cylinder_part(bm_u, p_piv, p_tip, 0.009, 0.008, segs=8, mat_idx=1)
        # Flush wiper blade parallel to glass slope
        b0 = p_tip + Vector((-0.02, 0.12, -0.15))
        b1 = p_tip + Vector((0.02, -0.12, 0.15))
        add_cylinder_part(bm_u, b0, b1, 0.008, 0.008, segs=8, mat_idx=1)

    # Rear Tow Bumper, Bold Pintle Tow Hook, Twin Recovery D-Ring Shackles, Mudflaps & Side Entry Steps
    add_beveled_box(bm_u, (0.0, -2.66, 0.84), (1.84, 0.18, 0.20), bevel=0.016, mat_idx=0)
    add_beveled_box(bm_u, (0.0, -2.78, 0.84), (0.16, 0.12, 0.14), bevel=0.012, mat_idx=2)  # pintle base
    add_hollow_tube(bm_u, (0.0, -2.84, 0.80), (0.0, -2.84, 0.90), 0.055, 0.032, segs=16, mat_idx=2)  # pintle ring hook
    for s in (-1, 1):
        add_beveled_box(bm_u, (s * 0.44, -2.76, 0.84), (0.09, 0.12, 0.12), bevel=0.010, mat_idx=2)
        add_cylinder_part(bm_u, (s * 0.44 - 0.04, -2.82, 0.84), (s * 0.44 + 0.04, -2.82, 0.84), 0.016, 0.016, segs=10, mat_idx=2)
        add_cylinder_part(bm_u, (s * 0.44 - 0.03, -2.82, 0.84), (s * 0.44 - 0.03, -2.82, 0.74), 0.014, 0.014, segs=10, mat_idx=2)
        add_cylinder_part(bm_u, (s * 0.44 + 0.03, -2.82, 0.84), (s * 0.44 + 0.03, -2.82, 0.74), 0.014, 0.014, segs=10, mat_idx=2)
        add_cylinder_part(bm_u, (s * 0.44 - 0.03, -2.82, 0.74), (s * 0.44 + 0.03, -2.82, 0.74), 0.014, 0.014, segs=10, mat_idx=2)
        add_beveled_box(bm_u, (s * 1.00, -2.56, 0.54), (0.40, 0.022, 0.36), bevel=0.004, mat_idx=1)
        add_beveled_box(bm_u, (s * 1.04, -0.14, 0.72), (0.18, 1.56, 0.045), bevel=0.008, mat_idx=0)
        for sy in (-0.75, -0.14, 0.48):
            add_cylinder_part(bm_u, (s * 0.98, sy, 0.74), (s * 0.88, sy, 0.88), 0.016, 0.016, segs=8, mat_idx=0)

    # Rear C2 Whip Antennas with L-Bracket Mounts & Heavy Helical Spring Bases (ref1/ref2!)
    for sx, h_top in [(-0.92, 4.05), (0.92, 3.78)]:
        add_beveled_box(bm_u, (sx, -2.52, 2.28), (0.09, 0.11, 0.05), bevel=0.005, mat_idx=7)  # tan L-bracket
        add_cylinder_part(bm_u, (sx, -2.52, 2.30), (sx, -2.52, 2.38), 0.042, 0.036, segs=14, mat_idx=2)
        for k in range(5):
            sz = 2.38 + k * 0.022
            add_cylinder_part(bm_u, (sx, -2.52, sz), (sx, -2.52, sz + 0.014), 0.032, 0.032, segs=14, mat_idx=0)
        add_cylinder_part(bm_u, (sx, -2.52, 2.49), (sx, -2.52, 2.68), 0.024, 0.020, segs=12, mat_idx=1)
        add_cylinder_part(bm_u, (sx, -2.52, 2.68), (sx, -2.52, h_top), 0.011, 0.004, segs=10, mat_idx=1)

    # Desert-Tan Roof GPS Tripod Mast with Bolted Roof Foot Pads, Multi-Ring GPS Dome & Coax Cable (ref1!)
    gps_top = Vector((-0.62, -1.04, 2.86))
    for dx, dy in [(-0.12, -0.10), (0.12, -0.10), (0.0, 0.12)]:
        foot = Vector((-0.62 + dx, -1.04 + dy, 2.34))
        add_beveled_box(bm_u, foot, (0.060, 0.060, 0.026), bevel=0.004, mat_idx=7)
        add_cylinder_part(bm_u, foot, gps_top, 0.017, 0.015, segs=10, mat_idx=7)  # Desert Tan tripod struts!
    add_cylinder_part(bm_u, gps_top - Vector((0, 0, 0.02)), gps_top + Vector((0, 0, 0.01)), 0.068, 0.072, segs=20, mat_idx=7)
    add_cylinder_part(bm_u, gps_top + Vector((0, 0, 0.01)), gps_top + Vector((0, 0, 0.035)), 0.095, 0.095, segs=24, mat_idx=3)
    add_cylinder_part(bm_u, gps_top + Vector((0, 0, 0.035)), gps_top + Vector((0, 0, 0.055)), 0.088, 0.068, segs=24, mat_idx=3)
    add_cylinder_part(bm_u, (-0.62, -1.04, 2.84), (-0.56, -1.00, 2.60), 0.011, 0.011, segs=8, mat_idx=1)
    add_cylinder_part(bm_u, (-0.56, -1.00, 2.60), (-0.64, -0.98, 2.35), 0.011, 0.011, segs=8, mat_idx=1)

    # Twin Hood Tie-Down Lifting Rings + Rubber Hood Latches (ref2/ref3!)
    for sx in (-0.30, 0.30):
        add_beveled_box(bm_u, (sx, 1.38, 1.66), (0.042, 0.072, 0.036), bevel=0.005, mat_idx=2)
    for s in (-1, 1):
        add_beveled_box(bm_u, (s * 0.94, 2.15, 1.36), (0.032, 0.06, 0.11), bevel=0.006, mat_idx=1)

    # Canvas Tarp Cinch Straps & Metallic Buckles strapping tarp into rear rack
    for sy in (-1.45, -1.85, -2.25):
        for s in (-1, 1):
            add_cylinder_part(bm_u, (s * 0.78, sy, 1.32), (s * 0.74, sy, 1.98), 0.014, 0.014, segs=8, mat_idx=1)
            add_beveled_box(bm_u, (s * 0.77, sy, 1.48), (0.032, 0.045, 0.055), bevel=0.004, mat_idx=2)

    finalize_mesh(
        bm_u, "JLTV_Undercarriage",
        [mats["black_steel"], mats["composite_black"], mats["gunmetal"],
         mats["gps_white"], mats["perforated"], mats["steel_cable"], mats["tow_red"], mats["body"]],
        uv_scale=0.65, smooth_angle=40.0
    )

    # --- B. Main USMC CARC Desert Tan Armored Body (Sculpted Hood, Thick Fenders, Squat Faceted Cab, Gusseted Rack) ---
    bm_b = bmesh.new()
    # Material slots: 0=body (CARC Tan), 1=interior_dark, 2=gunmetal

    # 2. Clean Sculpted Tapered JLTV Hood (NO flat rectangular plank on top!)
    hood_secs = [
        [(-0.98, 1.05, 1.16), (-0.98, 1.05, 1.48), (-0.78, 1.05, 1.64), (-0.32, 1.05, 1.68),
         (0.32, 1.05, 1.68), (0.78, 1.05, 1.64), (0.98, 1.05, 1.48), (0.98, 1.05, 1.16)],
        [(-0.96, 1.72, 1.16), (-0.96, 1.72, 1.46), (-0.74, 1.72, 1.61), (-0.30, 1.72, 1.65),
         (0.30, 1.72, 1.65), (0.74, 1.72, 1.61), (0.96, 1.72, 1.46), (0.96, 1.72, 1.16)],
        [(-0.92, 2.48, 1.14), (-0.92, 2.48, 1.42), (-0.70, 2.48, 1.54), (-0.28, 2.48, 1.58),
         (0.28, 2.48, 1.58), (0.70, 2.48, 1.54), (0.92, 2.48, 1.42), (0.92, 2.48, 1.14)],
        [(-0.88, 2.75, 1.04), (-0.88, 2.71, 1.40), (-0.64, 2.69, 1.51), (-0.26, 2.68, 1.54),
         (0.26, 2.68, 1.54), (0.64, 2.69, 1.51), (0.88, 2.71, 1.40), (0.88, 2.75, 1.04)],
    ]
    add_loft(bm_b, hood_secs, closed_loop=True, mat_idx=0)

    # Iconic Tan Oshkosh Vertical Grille Center Divider T-Bar
    add_beveled_box(bm_b, (0.0, 2.74, 1.28), (0.072, 0.055, 0.48), bevel=0.008, mat_idx=0)
    add_beveled_box(bm_b, (0.0, 2.72, 1.49), (0.26, 0.055, 0.060), bevel=0.008, mat_idx=0)

    # Stepped Armored Front Bumper with Bolted Gussets & Smooth Sloping Outer Fender Brows (NO boxy cheek cubes!)
    for s in (-1, 1):
        add_beveled_box(bm_b, (s * 0.78, 2.76, 0.98), (0.74, 0.28, 0.21), bevel=0.020, mat_idx=0)
        add_beveled_box(bm_b, (s * 1.05, 2.66, 0.97), (0.28, 0.22, 0.18), bevel=0.016, mat_idx=0)
        # Smoothly lofted sloping outer fender brow curving cleanly around headlight bucket!
        brow_secs = [
            [(s * 0.84, 2.42, 1.12), (s * 0.98, 2.42, 1.12), (s * 0.96, 2.42, 1.42), (s * 0.84, 2.42, 1.46)],
            [(s * 0.82, 2.72, 1.06), (s * 0.94, 2.72, 1.06), (s * 0.90, 2.70, 1.38), (s * 0.82, 2.70, 1.42)],
        ]
        if s < 0:
            brow_secs = [list(reversed(r)) for r in brow_secs]
        add_loft(bm_b, brow_secs, closed_loop=True, mat_idx=0)

    # Thick Faceted Bolted Armor Fenders (front & rear, 0.14m thick!)
    for s in (-1, 1):
        x_in, x_out = (s * 0.86, s * 1.21) if s > 0 else (s * 1.21, s * 0.86)
        for ay, r_arc, z_off in [(1.88, 0.72, 0.73), (-1.88, 0.68, 0.73)]:
            a_rings = []
            for k in range(21):
                ang = math.radians(14 + 152 * k / 20.0)
                py = ay + math.cos(ang) * r_arc
                pz = z_off + math.sin(ang) * (r_arc - 0.04)
                a_rings.append([
                    (x_in, py, pz - 0.12), (x_out, py, pz - 0.13),
                    (x_out - s * 0.04, py, pz + 0.025), (x_in, py, pz + 0.055),
                ])
            add_loft(bm_b, a_rings, closed_loop=True, mat_idx=0)

    # --- 1. TRUE HOLLOW SQUAT FACETED ARMORED CAB (Roof Z = 2.34, Aggressive Inward Tumblehome!) ---
    add_beveled_box(bm_b, (0.0, -0.07, 0.89), (1.96, 2.26, 0.10), bevel=0.012, mat_idx=0)
    add_beveled_box(bm_b, (0.0, 1.04, 1.30), (1.96, 0.08, 0.76), bevel=0.010, mat_idx=0)

    # Thick beveled A-pillars (flush with roof header — ZERO protruding top corner bumps!), B-pillars & C-pillars
    for s in (-1, 1):
        a_secs = [
            [(s * 0.96, 1.06, 1.62), (s * 0.82, 1.06, 1.62), (s * 0.82, 0.95, 1.62), (s * 0.96, 0.95, 1.62)],
            [(s * 0.78, 0.56, 2.32), (s * 0.64, 0.56, 2.32), (s * 0.64, 0.44, 2.32), (s * 0.78, 0.44, 2.32)],
        ]
        if s < 0:
            a_secs = [list(reversed(r)) for r in a_secs]
        add_loft(bm_b, a_secs, closed_loop=True, mat_idx=0)
        # B-pillar (Y = -0.08)
        b_secs = [
            [(s * 0.96, -0.01, 0.92), (s * 0.84, -0.01, 0.92), (s * 0.84, -0.15, 0.92), (s * 0.96, -0.15, 0.92)],
            [(s * 0.96, -0.01, 1.64), (s * 0.84, -0.01, 1.64), (s * 0.84, -0.15, 1.64), (s * 0.96, -0.15, 1.64)],
            [(s * 0.78, -0.01, 2.35), (s * 0.68, -0.01, 2.35), (s * 0.68, -0.15, 2.35), (s * 0.78, -0.15, 2.35)],
        ]
        if s < 0:
            b_secs = [list(reversed(r)) for r in b_secs]
        add_loft(bm_b, b_secs, closed_loop=True, mat_idx=0)
        # C-pillar with recessed rear cab side bevel/pocket (ref1!)
        c_secs = [
            [(s * 0.96, -1.06, 0.92), (s * 0.84, -1.06, 0.92), (s * 0.84, -1.22, 0.92), (s * 0.96, -1.22, 0.92)],
            [(s * 0.96, -1.06, 1.64), (s * 0.84, -1.06, 1.64), (s * 0.84, -1.22, 1.64), (s * 0.96, -1.22, 1.64)],
            [(s * 0.78, -1.06, 2.35), (s * 0.68, -1.06, 2.35), (s * 0.68, -1.22, 2.35), (s * 0.78, -1.22, 2.35)],
        ]
        if s < 0:
            c_secs = [list(reversed(r)) for r in c_secs]
        add_loft(bm_b, c_secs, closed_loop=True, mat_idx=0)
        # Heavy roof side header rail
        add_beveled_box(bm_b, (s * 0.73, -0.33, 2.31), (0.14, 1.78, 0.10), bevel=0.012, mat_idx=0)
        # Dense perimeter hex bolts along cab side sill & upper roof rail (ref1/ref2!)
        for by in np.linspace(-1.12, 0.88, 12):
            add_cylinder_part(bm_b, (s * 0.955, float(by), 0.91), (s * 0.975, float(by), 0.91), 0.010, 0.010, segs=6, mat_idx=2)

    # Squat Armored Windshield Surround (thick cowl, thick top header, thick center mullion!)
    add_beveled_box(bm_b, (0.0, 0.50, 2.30), (1.56, 0.16, 0.13), bevel=0.012, mat_idx=0)
    add_beveled_box(bm_b, (0.0, 1.02, 1.67), (1.84, 0.16, 0.10), bevel=0.012, mat_idx=0)
    m_secs = [
        [(-0.055, 1.06, 1.66), (0.055, 1.06, 1.66), (0.055, 0.95, 1.66), (-0.055, 0.95, 1.66)],
        [(-0.055, 0.56, 2.32), (0.055, 0.56, 2.32), (0.055, 0.45, 2.32), (-0.055, 0.45, 2.32)],
    ]
    add_loft(bm_b, m_secs, closed_loop=True, mat_idx=0)

    # Rear Cab Bulkhead with Compact Armored Rear Window Opening
    add_beveled_box(bm_b, (0.0, -1.18, 1.38), (1.86, 0.09, 0.92), bevel=0.010, mat_idx=0)
    add_beveled_box(bm_b, (0.0, -1.18, 2.22), (1.56, 0.09, 0.24), bevel=0.010, mat_idx=0)
    for sx in (-0.62, 0.62):
        add_beveled_box(bm_b, (sx, -1.18, 1.96), (0.38, 0.09, 0.34), bevel=0.010, mat_idx=0)

    # Armored Cab Roof Panel with OPEN CIRCULAR GUNNER HATCH (centered at (0, -0.32, 2.34))
    add_beveled_box(bm_b, (0.0, 0.32, 2.33), (1.50, 0.42, 0.07), bevel=0.010, mat_idx=0)
    add_beveled_box(bm_b, (0.0, -0.96, 2.33), (1.50, 0.44, 0.07), bevel=0.010, mat_idx=0)
    for sx in (-0.58, 0.58):
        add_beveled_box(bm_b, (sx, -0.32, 2.33), (0.34, 0.88, 0.07), bevel=0.010, mat_idx=0)
    add_hollow_tube(bm_b, (0.0, -0.32, 2.32), (0.0, -0.32, 2.42), 0.52, 0.42, segs=32, mat_idx=0)

    # --- 8. Gusseted Rear Armored Cargo Rack, Stowage Cutouts & Corner Taillight Boxes (ref1/ref2!) ---
    add_beveled_box(bm_b, (0.0, -1.94, 1.18), (1.86, 1.48, 0.16), bevel=0.014, mat_idx=0)
    add_beveled_box(bm_b, (0.0, -2.62, 1.42), (1.86, 0.10, 0.44), bevel=0.014, mat_idx=0)
    for s in (-1, 1):
        add_beveled_box(bm_b, (s * 0.94, -1.94, 1.24), (0.14, 1.44, 0.36), bevel=0.014, mat_idx=0)
        add_beveled_box(bm_b, (s * 0.99, -2.50, 1.00), (0.34, 0.28, 0.38), bevel=0.014, mat_idx=0)
        # Main rack beams + corner structural gussets + mid stowage partition
        add_beveled_box(bm_b, (s * 0.94, -1.94, 2.24), (0.11, 1.46, 0.12), bevel=0.012, mat_idx=0)
        add_beveled_box(bm_b, (s * 0.94, -1.32, 1.80), (0.11, 0.15, 0.84), bevel=0.012, mat_idx=0)
        add_beveled_box(bm_b, (s * 0.94, -2.58, 1.80), (0.11, 0.15, 0.84), bevel=0.012, mat_idx=0)
        add_beveled_box(bm_b, (s * 0.94, -2.14, 1.80), (0.08, 0.10, 0.82), bevel=0.010, mat_idx=0)  # rear stowage bay divider
        add_beveled_box(bm_b, (s * 0.94, -1.94, 1.54), (0.11, 1.46, 0.10), bevel=0.010, mat_idx=0)
        # Structural corner gusset plates & exterior grab handle
        for gy_g in (-1.42, -2.48):
            add_beveled_box(bm_b, (s * 0.94, gy_g, 2.12), (0.07, 0.16, 0.14), bevel=0.008, mat_idx=0)
        add_cylinder_part(bm_b, (s * 1.02, -2.58, 1.62), (s * 1.02, -2.58, 2.02), 0.014, 0.014, segs=10, mat_idx=2)
    add_beveled_box(bm_b, (0.0, -2.58, 2.24), (1.86, 0.12, 0.12), bevel=0.012, mat_idx=0)

    finalize_mesh(bm_b, "JLTV_Body", [mats["body"], mats["interior_dark"], mats["gunmetal"]], uv_scale=0.35, smooth_angle=35.0)

    # --- C. Smooth Subdivided Draped Khaki Canvas Cargo Tarp (Zero Dark Corner Streaks!) ---
    bm_cv = bmesh.new()
    cv_secs = []
    for k in range(15):
        t = k / 14.0
        py = -2.42 + t * 1.16
        sag = -0.028 * abs(math.sin(t * 2.0 * math.pi))
        cv_secs.append([
            (-0.76, py, 1.28),
            (0.76, py, 1.28),
            (0.75, py, 1.76),
            (0.68, py, 2.00 + sag),
            (0.42, py, 2.13 + sag * 0.6),
            (0.00, py, 2.16 + sag * 0.4),
            (-0.42, py, 2.13 + sag * 0.6),
            (-0.68, py, 2.00 + sag),
            (-0.75, py, 1.76),
        ])
    add_loft(bm_cv, cv_secs, closed_loop=True, mat_idx=0)
    finalize_mesh(bm_cv, "JLTV_CargoCanvas", mats["canvas"], uv_scale=0.55, smooth_angle=75.0)

    # --- D. Rear-Mounted Deep-Dish Spare Michelin XZL Tire ---
    build_wheel("JLTV_SpareTire", is_right=True, mats=mats, parent=None,
                loc=(0.0, -2.86, 1.54), rot=(0.0, 0.0, math.radians(-90.0)))

    # --- E. Rich Hollow Cab Interior (Gauges, C2 MFD, Steering Wheel, Pedals, Radio Console, 4 Armored Seats) ---
    bm_i = bmesh.new()
    # Material slots: 0=interior_dark, 1=seat_fabric, 2=black_steel, 3=c2_screen, 4=gunmetal

    add_beveled_box(bm_i, (0.0, 0.84, 1.44), (1.76, 0.34, 0.28), bevel=0.02, mat_idx=0)
    add_beveled_box(bm_i, (-0.50, 0.78, 1.60), (0.44, 0.22, 0.10), bevel=0.015, mat_idx=0)
    # Instrument gauge dials + center glowing C2 MFD display
    for gx in (-0.58, -0.42):
        add_cylinder_part(bm_i, (gx, 0.67, 1.58), (gx, 0.655, 1.58), 0.045, 0.045, segs=16, mat_idx=4)
    add_beveled_box(bm_i, (0.04, 0.68, 1.50), (0.28, 0.05, 0.20), bevel=0.008, mat_idx=2)
    add_beveled_box(bm_i, (0.04, 0.652, 1.50), (0.23, 0.015, 0.15), bevel=0.003, mat_idx=3)
    # Steering Column, Wheel & Floor Pedals (brake & accelerator)
    add_cylinder_part(bm_i, (-0.50, 0.82, 1.44), (-0.50, 0.56, 1.56), 0.032, 0.028, segs=12, mat_idx=2)
    add_hollow_tube(bm_i, (-0.50, 0.56, 1.55), (-0.50, 0.53, 1.57), 0.165, 0.135, segs=22, mat_idx=2)
    add_cylinder_part(bm_i, (-0.50, 0.55, 1.56), (-0.36, 0.55, 1.56), 0.014, 0.014, segs=8, mat_idx=2)
    add_cylinder_part(bm_i, (-0.50, 0.55, 1.56), (-0.64, 0.55, 1.56), 0.014, 0.014, segs=8, mat_idx=2)
    add_cylinder_part(bm_i, (-0.50, 0.55, 1.56), (-0.50, 0.55, 1.42), 0.014, 0.014, segs=8, mat_idx=2)
    for px in (-0.58, -0.44):
        add_beveled_box(bm_i, (px, 0.78, 1.04), (0.06, 0.025, 0.11), bevel=0.004, mat_idx=4)

    # Center Transmission Tunnel & C2 SINCGARS Tactical Radio Console
    add_beveled_box(bm_i, (0.0, 0.14, 1.12), (0.38, 1.24, 0.38), bevel=0.018, mat_idx=0)
    add_beveled_box(bm_i, (0.0, 0.26, 1.38), (0.30, 0.44, 0.18), bevel=0.010, mat_idx=2)
    add_beveled_box(bm_i, (0.0, 0.26, 1.48), (0.24, 0.32, 0.03), bevel=0.005, mat_idx=4)

    # 4 Sculpted Military Mine-Blast-Attenuating Armored Seats + Crew Seat Empties!
    for s_name, sx, sy in [("Seat_FL", -0.50, 0.26), ("Seat_FR", 0.50, 0.26),
                           ("Seat_RL", -0.50, -0.66), ("Seat_RR", 0.50, -0.66)]:
        add_beveled_box(bm_i, (sx, sy, 1.08), (0.28, 0.32, 0.30), bevel=0.012, mat_idx=2)
        add_beveled_box(bm_i, (sx, sy + 0.02, 1.28), (0.44, 0.44, 0.09), bevel=0.022, mat_idx=1)
        add_beveled_box(bm_i, (sx, sy - 0.18, 1.60), (0.42, 0.09, 0.58), bevel=0.020, mat_idx=1)
        add_beveled_box(bm_i, (sx, sy - 0.20, 1.96), (0.24, 0.09, 0.16), bevel=0.020, mat_idx=1)
        make_empty(s_name, loc=(sx, sy + 0.02, 1.32), size=0.16)

    finalize_mesh(bm_i, "JLTV_CabInterior",
                  [mats["interior_dark"], mats["seat_fabric"], mats["black_steel"], mats["c2_screen"], mats["gunmetal"]],
                  uv_scale=0.8, smooth_angle=40.0)

    # --- F. Recessed Diamond Grille, Hood Louvers, Trapezoidal LED Headlights, Squat Ballistic Glass & Stencils ---
    bm_d = bmesh.new()
    # Material slots:
    # 0=grille, 1=black_steel, 2=headlight, 3=amber_light, 4=tail_red,
    # 5=glass, 6=hood_stencil, 7=gunmetal, 8=amber_reflector

    # Slim metallic grille frame over recessed coarse diamond mesh + radiator core depth
    gr_secs = [
        [(-0.52, 2.71, 1.04), (0.52, 2.71, 1.04), (0.47, 2.67, 1.52), (-0.47, 2.67, 1.52)],
        [(-0.52, 2.75, 1.04), (0.52, 2.75, 1.04), (0.47, 2.71, 1.52), (-0.47, 2.71, 1.52)],
    ]
    add_loft(bm_d, gr_secs, closed_loop=True, mat_idx=0)
    add_beveled_box(bm_d, (0.0, 2.63, 1.28), (0.98, 0.05, 0.46), bevel=0.005, mat_idx=1)
    add_beveled_box(bm_d, (0.0, 2.71, 1.52), (1.00, 0.05, 0.036), bevel=0.006, mat_idx=1)
    add_beveled_box(bm_d, (0.0, 2.75, 1.04), (1.06, 0.05, 0.036), bevel=0.006, mat_idx=1)
    add_cylinder_part(bm_d, (-0.52, 2.75, 1.04), (-0.47, 2.71, 1.52), 0.022, 0.022, segs=8, mat_idx=1)
    add_cylinder_part(bm_d, (0.52, 2.75, 1.04), (0.47, 2.71, 1.52), 0.022, 0.022, segs=8, mat_idx=1)

    # Clean recessed dark hood louver pockets (replacing raised hood plank!)
    for s in (-1, 1):
        add_beveled_box(bm_d, (s * 0.52, 1.72, 1.622), (0.26, 0.68, 0.016), bevel=0.004, mat_idx=1)
        for ly in np.linspace(1.44, 2.00, 6):
            add_beveled_box(bm_d, (s * 0.52, float(ly), 1.628), (0.23, 0.030, 0.010), bevel=0.003, mat_idx=7)

    # Recessed Angled Trapezoidal Multi-Element LED Headlight Housings + Non-Glowing Subtle Amber Reflectors
    for s in (-1, 1):
        hx = s * 0.70
        add_beveled_box(bm_d, (hx, 2.69, 1.33), (0.26, 0.09, 0.18), bevel=0.016, mat_idx=1)
        for dx, dz, rad in [(-s * 0.050, -0.020, 0.025), (s * 0.010, -0.032, 0.021), (-s * 0.010, 0.026, 0.017)]:
            add_cylinder_part(bm_d, (hx + dx, 2.725, 1.33 + dz), (hx + dx, 2.752, 1.33 + dz), rad + 0.007, rad + 0.005, segs=16, mat_idx=7)
            add_cylinder_part(bm_d, (hx + dx, 2.748, 1.33 + dz), (hx + dx, 2.758, 1.33 + dz), rad, rad * 0.92, segs=16, mat_idx=2)
        ax, az = hx + s * 0.072, 1.375
        add_cylinder_part(bm_d, (ax, 2.725, az), (ax, 2.752, az), 0.028, 0.026, segs=16, mat_idx=7)
        add_cylinder_part(bm_d, (ax, 2.748, az), (ax, 2.758, az), 0.021, 0.019, segs=16, mat_idx=3)
        # Subtle dark amber reflectors (NO glowing pale-orange blocks!)
        add_beveled_box(bm_d, (s * 1.19, 2.66, 0.97), (0.018, 0.034, 0.088), bevel=0.003, mat_idx=8)
        add_beveled_box(bm_d, (s * 0.935, 2.34, 1.390), (0.018, 0.080, 0.028), bevel=0.003, mat_idx=8)
        # Recessed rear LED taillights
        add_beveled_box(bm_d, (s * 0.99, -2.645, 0.98), (0.24, 0.025, 0.095), bevel=0.005, mat_idx=1)
        add_beveled_box(bm_d, (s * 0.96, -2.655, 0.98), (0.14, 0.018, 0.065), bevel=0.004, mat_idx=4)
        add_beveled_box(bm_d, (s * 1.07, -2.655, 0.98), (0.055, 0.018, 0.065), bevel=0.004, mat_idx=3)

    # Squat Recessed 2-Pane Ballistic Windshield Glass (Z = 1.71..2.25) & Compact Rear Cab Window
    for s in (-1, 1):
        x_in, x_out_b, x_out_t = s * 0.055, s * 0.83, s * 0.65
        if s < 0:
            ws = [
                [(x_out_b, 1.00, 1.71), (x_in, 1.00, 1.71), (x_in, 0.56, 2.25), (x_out_t, 0.56, 2.25)],
                [(x_out_b, 0.97, 1.71), (x_in, 0.97, 1.71), (x_in, 0.53, 2.25), (x_out_t, 0.53, 2.25)],
            ]
        else:
            ws = [
                [(x_in, 1.00, 1.71), (x_out_b, 1.00, 1.71), (x_out_t, 0.56, 2.25), (x_in, 0.56, 2.25)],
                [(x_in, 0.97, 1.71), (x_out_b, 0.97, 1.71), (x_out_t, 0.53, 2.25), (x_in, 0.53, 2.25)],
            ]
        add_loft(bm_d, ws, closed_loop=True, mat_idx=5)
    add_beveled_box(bm_d, (0.0, -1.18, 1.96), (0.86, 0.025, 0.30), bevel=0.002, mat_idx=5)

    bmesh.ops.recalc_face_normals(bm_d, faces=bm_d.faces)
    uv_d = bm_d.loops.layers.uv.verify()
    for f in bm_d.faces:
        for lp in f.loops:
            lp[uv_d].uv = (lp.vert.co.x * 1.8, lp.vert.co.z * 1.8)

    # Flush single-sided black CARC "USMC 628104" hood bevel stencils on BOTH sides
    def add_hood_stencil(sign_x):
        y0, y1 = 1.72, 2.24
        def bevel_pt(y, tb):
            ty = (y - 1.72) / (2.48 - 1.72)
            xb = 0.96 - 0.04 * ty
            zb = 1.46 - 0.04 * ty
            xt = 0.74 - 0.04 * ty
            zt = 1.61 - 0.07 * ty
            return (sign_x * (xb + (xt - xb) * tb + 0.008 * 0.57), y, zb + (zt - zb) * tb + 0.008 * 0.82)
        p00, p10 = bevel_pt(y0, 0.06), bevel_pt(y1, 0.06)
        p11, p01 = bevel_pt(y1, 0.58), bevel_pt(y0, 0.58)
        verts = ([bm_d.verts.new(p00), bm_d.verts.new(p10), bm_d.verts.new(p11), bm_d.verts.new(p01)] if sign_x > 0
                 else [bm_d.verts.new(p10), bm_d.verts.new(p00), bm_d.verts.new(p01), bm_d.verts.new(p11)])
        f = bm_d.faces.new(verts)
        f.material_index = 6
        f.loops[0][uv_d].uv = (0.0, 0.0); f.loops[1][uv_d].uv = (1.0, 0.0)
        f.loops[2][uv_d].uv = (1.0, 1.0); f.loops[3][uv_d].uv = (0.0, 1.0)

    add_hood_stencil(+1)
    add_hood_stencil(-1)

    finalize_mesh(
        bm_d, "JLTV_FrontGlassDetails",
        [mats["grille"], mats["black_steel"], mats["headlight"], mats["amber_light"],
         mats["tail_red"], mats["glass"], mats["hood_stencil"], mats["gunmetal"], mats["amber_reflector"]],
        auto_uv=False, smooth_angle=40.0
    )


# ==============================================================================
# 6. THICK DETAILED ARMORED DOORS WITH SQUAT JLTV WINDOWS & BLACK CARC STENCILS
# ==============================================================================
def build_armored_door(name, is_right, is_front, mats):
    """
    Thick (0.12 m) armored JLTV door with squat recessed ballistic viewport, inner trim panel,
    combat latch, interior grab handle, weather seal, dual-pane tactical mirrors (front), & black CARC stencils.
    """
    s = 1.0 if is_right else -1.0
    hinge_x = s * 0.96
    hinge_y = 0.94 if is_front else -0.10
    hinge_z = 1.28

    bm = bmesh.new()
    # Material slots: 0=body, 1=black_steel, 2=glass, 3=mirror, 4=door_stencil, 5=interior_dark, 6=gunmetal

    door_len = 0.94 if is_front else 0.98
    # Squat JLTV window heights:
    # Front door window: z = +0.42 .. +0.94 (0.52m tall, clipped front corner!)
    # Rear door window:  z = +0.58 .. +0.92 (compact 0.34m horizontal trapezoid set high in armor!)
    sill_z = 0.42 if is_front else 0.58
    top_z = 1.02

    # Thick lower armored door body (0.12 m thick!) + dark interior trim panel + grab handle
    add_beveled_box(bm, (-s * 0.055, -door_len * 0.5, (sill_z - 0.34) * 0.5), (0.11, door_len, sill_z + 0.34), bevel=0.012, mat_idx=0)
    add_beveled_box(bm, (-s * 0.112, -door_len * 0.5, (sill_z - 0.28) * 0.5), (0.018, door_len - 0.08, sill_z + 0.22), bevel=0.006, mat_idx=5)
    # Interior grab handle & combat deadbolt latch
    add_beveled_box(bm, (-s * 0.135, -door_len * 0.52, 0.14), (0.030, 0.24, 0.032), bevel=0.006, mat_idx=1)
    add_beveled_box(bm, (-s * 0.132, -door_len + 0.16, 0.26), (0.028, 0.10, 0.045), bevel=0.005, mat_idx=6)
    # Black rubber weather seal perimeter strip along rear & bottom door jamb
    add_beveled_box(bm, (-s * 0.09, -door_len - 0.005, 0.04), (0.025, 0.016, 0.72), bevel=0.003, mat_idx=1)

    # Upper tumbled-in armored window frame (x = 0 at z=0.36 -> x = -s*0.18 at z=1.02)
    def tumble_x(z):
        t = max(0.0, (z - 0.36) / (top_z - 0.36))
        return -s * 0.18 * t

    x_sill = tumble_x(sill_z)
    x_top = tumble_x(top_z)
    y_top_front = -0.38 if is_front else -0.06
    y_top_rear = -door_len + (0.04 if is_front else 0.16)
    y_bot_front = -0.04 if is_front else -0.10
    y_bot_rear = -door_len + (0.04 if is_front else 0.16)

    # Thick beveled window sill & top header rail
    add_beveled_box(bm, (x_sill - s * 0.055, -door_len * 0.5, sill_z), (0.11, door_len, 0.07), bevel=0.008, mat_idx=0)
    add_beveled_box(bm, (x_top - s * 0.055, (y_top_front + y_top_rear) * 0.5, top_z),
                    (0.10, abs(y_top_rear - y_top_front) + 0.16, 0.09), bevel=0.008, mat_idx=0)
    # Thick front & rear window pillars (heavy armor flanking the compact ballistic viewport!)
    w_p_f = 0.11 if is_front else 0.16
    w_p_r = 0.11 if is_front else 0.22
    fp_secs = [
        [(x_sill, 0.0, sill_z), (x_sill - s * 0.10, 0.0, sill_z),
         (x_sill - s * 0.10, -w_p_f, sill_z), (x_sill, -w_p_f, sill_z)],
        [(x_top, y_top_front, top_z), (x_top - s * 0.10, y_top_front, top_z),
         (x_top - s * 0.10, y_top_front - w_p_f, top_z), (x_top, y_top_front - w_p_f, top_z)],
    ]
    if not is_right:
        fp_secs = [list(reversed(r)) for r in fp_secs]
    add_loft(bm, fp_secs, closed_loop=True, mat_idx=0)

    rp_secs = [
        [(x_sill, -door_len + w_p_r, sill_z), (x_sill - s * 0.10, -door_len + w_p_r, sill_z),
         (x_sill - s * 0.10, -door_len, sill_z), (x_sill, -door_len, sill_z)],
        [(x_top, -door_len + w_p_r, top_z), (x_top - s * 0.10, -door_len + w_p_r, top_z),
         (x_top - s * 0.10, -door_len, top_z), (x_top, -door_len, top_z)],
    ]
    if not is_right:
        rp_secs = [list(reversed(r)) for r in rp_secs]
    add_loft(bm, rp_secs, closed_loop=True, mat_idx=0)

    # Recessed dark steel window bezel & semi-transparent ballistic glass!
    g_secs = [
        [(x_sill - s * 0.04, -w_p_f, sill_z + 0.03), (x_sill - s * 0.07, -w_p_f, sill_z + 0.03),
         (x_sill - s * 0.07, -door_len + w_p_r, sill_z + 0.03), (x_sill - s * 0.04, -door_len + w_p_r, sill_z + 0.03)],
        [(x_top - s * 0.04, y_top_front - w_p_f, top_z - 0.04), (x_top - s * 0.07, y_top_front - w_p_f, top_z - 0.04),
         (x_top - s * 0.07, -door_len + w_p_r, top_z - 0.04), (x_top - s * 0.04, -door_len + w_p_r, top_z - 0.04)],
    ]
    if not is_right:
        g_secs = [list(reversed(r)) for r in g_secs]
    add_loft(bm, g_secs, closed_loop=True, mat_idx=2)

    # Exterior armored pull handle, bolted hinge brackets & perimeter door bolts
    handle_y = -door_len + 0.18 if is_front else -0.22
    add_beveled_box(bm, (s * 0.015, handle_y, 0.22), (0.035, 0.16, 0.038), bevel=0.006, mat_idx=1)
    for hz in (-0.22, 0.24):
        add_beveled_box(bm, (s * 0.005, -0.02, hz), (0.032, 0.06, 0.085), bevel=0.005, mat_idx=1)
        add_cylinder_part(bm, (0.0, 0.0, hz - 0.05), (0.0, 0.0, hz + 0.05), 0.018, 0.018, segs=12, mat_idx=6)

    # Front doors: Beveled Dual-Pane Tactical Side Mirrors (main + lower convex spotter) on twin bolted arms!
    if is_front:
        add_cylinder_part(bm, (-s * 0.02, -0.04, 0.44), (s * 0.20, -0.10, 0.48), 0.012, 0.012, segs=10, mat_idx=1)
        add_cylinder_part(bm, (-s * 0.11, -0.22, 0.84), (s * 0.20, -0.10, 0.84), 0.012, 0.012, segs=10, mat_idx=1)
        # Main beveled mirror housing + reflective pane
        add_beveled_box(bm, (s * 0.20, -0.10, 0.70), (0.062, 0.14, 0.26), bevel=0.014, mat_idx=1)
        add_beveled_box(bm, (s * 0.20, -0.172, 0.70), (0.015, 0.010, 0.21), bevel=0.002, mat_idx=3)
        # Lower convex spotter mirror pod
        add_beveled_box(bm, (s * 0.20, -0.10, 0.51), (0.056, 0.12, 0.10), bevel=0.014, mat_idx=1)
        add_beveled_box(bm, (s * 0.20, -0.162, 0.51), (0.012, 0.010, 0.075), bevel=0.002, mat_idx=3)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    box_project_uvs(bm, scale=0.35)

    # Crisp Bold Black CARC Stencil ("NO LIFT / TIE DOWN") flush on front door lower panel
    if is_front:
        uv_l = bm.loops.layers.uv.verify()
        px = s * 0.004
        y0, y1, z0, z1 = -0.78, -0.34, -0.26, -0.10
        verts = ([bm.verts.new((px, y0, z0)), bm.verts.new((px, y1, z0)),
                  bm.verts.new((px, y1, z1)), bm.verts.new((px, y0, z1))] if is_right
                 else [bm.verts.new((px, y1, z0)), bm.verts.new((px, y0, z0)),
                       bm.verts.new((px, y0, z1)), bm.verts.new((px, y1, z1))])
        f = bm.faces.new(verts)
        f.material_index = 4
        f.loops[0][uv_l].uv = (0.0, 0.0); f.loops[1][uv_l].uv = (1.0, 0.0)
        f.loops[2][uv_l].uv = (1.0, 1.0); f.loops[3][uv_l].uv = (0.0, 1.0)

    return finalize_mesh(
        bm, name,
        [mats["body"], mats["black_steel"], mats["glass"], mats["mirror"],
         mats["door_stencil"], mats["interior_dark"], mats["gunmetal"]],
        loc=(hinge_x, hinge_y, hinge_z), auto_uv=False, smooth_angle=38.0
    )


# ==============================================================================
# 7. CLEANLY MITERED SLOPED OGPK TURRET SHIELD + PERFORATED M2HB .50 CAL HMG
# ==============================================================================
def build_roof_turret(mats):
    roof_mount = make_empty("Roof_Mount", loc=(0.0, -0.32, 2.38), size=0.28)
    turret_train = make_empty("Turret_Train", loc=(0.0, 0.0, 0.0), parent=roof_mount, size=0.25)
    make_empty("Turret_Gunner", loc=(0.0, -0.10, -0.22), parent=turret_train, size=0.20)

    # --- Cleanly Mitered, Continuously Lofted, Sloped OGPK Armored Turret Shield (seated flush on ring!) ---
    bm_t = bmesh.new()
    # Material slots: 0=body (CARC Tan), 1=black_steel, 2=glass, 3=gunmetal
    add_hollow_tube(bm_t, (0, 0, 0.0), (0, 0, 0.11), 0.50, 0.41, segs=32, mat_idx=1)

    # Continuous 8-sided sloped OGPK armor wrap (outer & inner skins joined cleanly — ZERO floating slabs!)
    def ogpk_poly(r_scale, z_h):
        # Octagonal ballistic turret wrap with narrower front gun-slot opening
        pts = [
            (-0.14, 0.47), (-0.36, 0.42), (-0.49, 0.14), (-0.46, -0.22),
            (-0.30, -0.44), (0.30, -0.44), (0.46, -0.22), (0.49, 0.14),
            (0.36, 0.42), (0.14, 0.47),
        ]
        return [(px * r_scale, py * r_scale, z_h) for px, py in pts]

    # Build thick solid mitered U-wrap wall (leaving front gun slot open between x=-0.14..+0.14!)
    outer_bot = ogpk_poly(1.00, 0.09)
    outer_top = ogpk_poly(0.92, 0.62)  # authentic inward ballistic slope!
    inner_bot = ogpk_poly(0.90, 0.09)
    inner_top = ogpk_poly(0.83, 0.62)

    vb_o = [bm_t.verts.new(Vector(p)) for p in outer_bot]
    vt_o = [bm_t.verts.new(Vector(p)) for p in outer_top]
    vb_i = [bm_t.verts.new(Vector(p)) for p in inner_bot]
    vt_i = [bm_t.verts.new(Vector(p)) for p in inner_top]
    n_pts = len(outer_bot)
    for k in range(n_pts - 1):
        # Outer face, inner face, top bevel cap, bottom seat
        for quad in [
            (vb_o[k], vb_o[k + 1], vt_o[k + 1], vt_o[k]),
            (vb_i[k + 1], vb_i[k], vt_i[k], vt_i[k + 1]),
            (vt_o[k], vt_o[k + 1], vt_i[k + 1], vt_i[k]),
            (vb_i[k], vb_i[k + 1], vb_o[k + 1], vb_o[k]),
        ]:
            f = bm_t.faces.new(quad)
            f.material_index = 0
    # Close the two front gun-slot vertical edges cleanly
    for idx in (0, n_pts - 1):
        quad = (vb_o[idx], vt_o[idx], vt_i[idx], vb_i[idx]) if idx == 0 else (vb_i[idx], vt_i[idx], vt_o[idx], vb_o[idx])
        f = bm_t.faces.new(quad)
        f.material_index = 0

    # Clean continuous lower front chin armor bridging the gun slot (ZERO vertical center notch or ring cutout!)
    add_beveled_box(bm_t, (0.0, 0.445, 0.21), (0.32, 0.045, 0.22), bevel=0.006, mat_idx=0)
    add_cylinder_part(bm_t, (0.0, 0.40, 0.11), (0.0, 0.40, 0.42), 0.042, 0.036, segs=16, mat_idx=1)

    # Recessed transparent ballistic glass viewports in bolted dark-steel frames on front cheek facets!
    for s in (-1, 1):
        p_mid = Vector((s * 0.245, 0.440, 0.44))
        ang_z = -s * math.atan2(0.05, 0.22)
        rot_vp = Matrix.Translation(p_mid) @ Matrix.Rotation(ang_z, 4, 'Z') @ Matrix.Rotation(math.radians(-7), 4, 'X')
        # 4 bolted perimeter steel frame bars around the recessed transparent glass pane
        for dx_f, dz_f, sx_f, sz_f in [(0, 0.08, 0.18, 0.022), (0, -0.08, 0.18, 0.022),
                                        (-0.08, 0, 0.022, 0.16), (0.08, 0, 0.022, 0.16)]:
            m_bar = rot_vp @ Matrix.Translation((dx_f, 0.015, dz_f)) @ Matrix.Diagonal((sx_f, 0.024, sz_f, 1.0))
            ret_f = bmesh.ops.create_cube(bm_t, size=1.0, matrix=m_bar)
            for v in ret_f["verts"]:
                for f in v.link_faces:
                    f.material_index = 1
        # Tinted transparent ballistic glass pane
        ret_g = bmesh.ops.create_cube(bm_t, size=1.0, matrix=rot_vp @ Matrix.Translation((0, 0.014, 0)) @ Matrix.Diagonal((0.145, 0.014, 0.145, 1.0)))
        for v in ret_g["verts"]:
            for f in v.link_faces:
                f.material_index = 2

    finalize_mesh(bm_t, "JLTV_TurretShield", [mats["body"], mats["black_steel"], mats["glass"], mats["gunmetal"]],
                  parent=turret_train, uv_scale=0.5, smooth_angle=35.0)

    # --- Detailed M2HB .50 Cal HMG (Perforated Barrel Jacket, Carry Handle, Spade Grips, Iron Sights & Ammo Can!) ---
    turret_elev = make_empty("Turret_Elev", loc=(0.0, 0.40, 0.42), parent=turret_train, size=0.18)

    bm_g = bmesh.new()
    # Material slots: 0=gunmetal, 1=black_steel, 2=body (tan ammo can), 3=brass, 4=perforated
    add_beveled_box(bm_g, (0.0, 0.0, 0.02), (0.16, 0.26, 0.09), bevel=0.008, mat_idx=1)  # pintle cradle
    add_beveled_box(bm_g, (0.0, 0.06, 0.11), (0.115, 0.54, 0.135), bevel=0.008, mat_idx=0)  # receiver
    add_beveled_box(bm_g, (0.0, 0.08, 0.185), (0.105, 0.42, 0.025), bevel=0.005, mat_idx=1)  # top feed cover
    # Right-side charging/cocking handle + top flip-up iron rear/front sights
    add_cylinder_part(bm_g, (0.058, 0.10, 0.11), (0.105, 0.10, 0.11), 0.012, 0.012, segs=10, mat_idx=1)
    add_beveled_box(bm_g, (0.0, -0.10, 0.23), (0.032, 0.024, 0.075), bevel=0.003, mat_idx=1)  # rear iron sight
    add_beveled_box(bm_g, (0.0, 0.30, 0.21), (0.024, 0.024, 0.045), bevel=0.003, mat_idx=1)   # front sight post
    # Optical reflex sight + barrel carry handle
    add_beveled_box(bm_g, (0.0, 0.06, 0.235), (0.060, 0.14, 0.068), bevel=0.008, mat_idx=1)
    add_cylinder_part(bm_g, (0.0, 0.44, 0.14), (0.075, 0.44, 0.21), 0.009, 0.009, segs=8, mat_idx=1)  # carry handle
    add_cylinder_part(bm_g, (0.075, 0.44, 0.21), (0.075, 0.54, 0.21), 0.013, 0.013, segs=10, mat_idx=1)
    # Twin Rear Spade Grips & Butterfly Trigger
    for sx in (-0.068, 0.068):
        add_cylinder_part(bm_g, (sx, -0.23, 0.05), (sx, -0.23, 0.17), 0.015, 0.015, segs=12, mat_idx=1)
        add_beveled_box(bm_g, (sx * 0.5, -0.21, 0.11), (0.07, 0.04, 0.03), bevel=0.004, mat_idx=0)
    # Perforated Cooling Barrel Jacket + Heavy Tapered .50 Cal Barrel + Flash Suppressor
    add_cylinder_part(bm_g, (0.0, 0.33, 0.11), (0.0, 0.68, 0.11), 0.038, 0.036, segs=20, mat_idx=4)
    add_cylinder_part(bm_g, (0.0, 0.68, 0.11), (0.0, 1.24, 0.11), 0.022, 0.017, segs=18, mat_idx=0)
    add_hollow_tube(bm_g, (0.0, 1.24, 0.11), (0.0, 1.34, 0.11), 0.024, 0.014, segs=16, mat_idx=1)
    # Left-side .50 cal ammo can + feed tray + brass cartridge belt (tucked cleanly behind shield!)
    add_beveled_box(bm_g, (-0.15, -0.12, 0.04), (0.14, 0.26, 0.19), bevel=0.010, mat_idx=2)
    add_beveled_box(bm_g, (-0.08, -0.02, 0.13), (0.09, 0.10, 0.026), bevel=0.004, mat_idx=3)

    finalize_mesh(
        bm_g, "JLTV_M2HB_HMG",
        [mats["gunmetal"], mats["black_steel"], mats["body"], mats["brass"], mats["perforated"]],
        parent=turret_elev, uv_scale=1.2, smooth_angle=40.0
    )

    make_empty("Turret_Muzzle", loc=(0.0, 1.36, 0.11), parent=turret_elev, size=0.14)
    return roof_mount, turret_train, turret_elev


# ==============================================================================
# 8. COMPLETE JLTV ASSEMBLY & glTF EXPORT
# ==============================================================================
def build_jltv_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    generate_all_textures()
    mats = create_materials()

    w_fl_steer = make_empty("Wheel_FL_Steer", loc=(-1.03, 1.88, 0.59), size=0.22)
    build_wheel("Wheel_FL", is_right=False, mats=mats, parent=w_fl_steer, loc=(0, 0, 0))

    w_fr_steer = make_empty("Wheel_FR_Steer", loc=(1.03, 1.88, 0.59), size=0.22)
    build_wheel("Wheel_FR", is_right=True, mats=mats, parent=w_fr_steer, loc=(0, 0, 0))

    build_wheel("Wheel_RL", is_right=False, mats=mats, parent=None, loc=(-1.03, -1.88, 0.59))
    build_wheel("Wheel_RR", is_right=True, mats=mats, parent=None, loc=(1.03, -1.88, 0.59))

    make_empty("Headlight_L", loc=(-0.70, 2.82, 1.33), size=0.14)
    make_empty("Headlight_R", loc=(0.70, 2.82, 1.33), size=0.14)

    build_jltv_chassis_and_cab(mats)

    doors = {
        "Door_FL": build_armored_door("Door_FL", is_right=False, is_front=True, mats=mats),
        "Door_FR": build_armored_door("Door_FR", is_right=True, is_front=True, mats=mats),
        "Door_RL": build_armored_door("Door_RL", is_right=False, is_front=False, mats=mats),
        "Door_RR": build_armored_door("Door_RR", is_right=True, is_front=False, mats=mats),
    }

    roof_mount, turret_train, turret_elev = build_roof_turret(mats)

    bpy.context.view_layer.update()
    total_tris = 0
    mesh_count = 0
    for obj in list(bpy.data.objects):
        if obj.type == 'MESH':
            mesh_count += 1
            bpy.context.view_layer.objects.active = obj
            for mod in list(obj.modifiers):
                bpy.ops.object.modifier_apply(modifier=mod.name)
            total_tris += sum(len(p.vertices) - 2 for p in obj.data.polygons)

    print(f"[JLTV] Built {mesh_count} meshes, {total_tris} triangles total.")

    bpy.ops.export_scene.gltf(
        filepath=GLTF_PATH,
        export_format='GLTF_SEPARATE',
        export_texture_dir="textures",
        export_yup=True,
        export_apply=False,
        export_materials='EXPORT',
        export_normals=True,
        export_texcoords=True,
    )
    print(f"[JLTV] Exported glTF to {GLTF_PATH}")
    return doors, turret_train, turret_elev, mesh_count, total_tris


# ==============================================================================
# 9. STUDIO EEVEE RENDERER (5 VERIFICATION RENDERS AT 1440x900)
# ==============================================================================
def setup_studio():
    sc = bpy.context.scene
    try:
        sc.render.engine = 'BLENDER_EEVEE'
    except Exception:
        sc.render.engine = 'BLENDER_EEVEE_NEXT'
    sc.render.resolution_x = 1440
    sc.render.resolution_y = 900
    sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = 'PNG'
    sc.view_settings.view_transform = 'AgX'
    try:
        sc.view_settings.look = 'AgX - Punchy'
    except Exception:
        pass
    sc.view_settings.exposure = 0.25

    world = bpy.data.worlds.new("StudioWorld")
    sc.world = world
    nt = world.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputWorld")
    bg = nt.nodes.new("ShaderNodeBackground")
    bg.inputs["Color"].default_value = (0.48, 0.56, 0.68, 1.0)
    bg.inputs["Strength"].default_value = 0.85
    nt.links.new(bg.outputs["Background"], out.inputs["Surface"])

    bm_fl = bmesh.new()
    bmesh.ops.create_grid(bm_fl, x_segments=1, y_segments=1, size=35.0)
    mat_fl = make_solid_pbr("Mat_Tarmac", (0.28, 0.29, 0.30), roughness=0.82, metallic=0.0)
    finalize_mesh(bm_fl, "StudioFloor", mat_fl, loc=(0, 0, -0.002), auto_uv=False)

    sun = bpy.data.objects.new("KeySun", bpy.data.lights.new("KeySun", 'SUN'))
    sc.collection.objects.link(sun)
    sun.data.energy = 4.2
    sun.data.color = (1.0, 0.96, 0.88)
    sun.data.angle = math.radians(2.0)
    sun.rotation_euler = (math.radians(48), math.radians(12), math.radians(-38))

    fill = bpy.data.objects.new("FillArea", bpy.data.lights.new("FillArea", 'AREA'))
    sc.collection.objects.link(fill)
    fill.data.energy = 480.0
    fill.data.size = 7.0
    fill.data.color = (0.78, 0.88, 1.0)
    fill.location = (-6.5, 5.5, 4.2)
    fill.rotation_euler = (Vector((0, 0, 1.4)) - fill.location).to_track_quat('-Z', 'Y').to_euler()

    rim = bpy.data.objects.new("RimArea", bpy.data.lights.new("RimArea", 'AREA'))
    sc.collection.objects.link(rim)
    rim.data.energy = 380.0
    rim.data.size = 5.0
    rim.data.color = (1.0, 0.95, 0.85)
    rim.location = (5.0, -7.5, 4.5)
    rim.rotation_euler = (Vector((0, 0, 1.4)) - rim.location).to_track_quat('-Z', 'Y').to_euler()

    cam_data = bpy.data.cameras.new("StudioCam")
    cam_obj = bpy.data.objects.new("StudioCam", cam_data)
    sc.collection.objects.link(cam_obj)
    sc.camera = cam_obj
    return cam_obj


def render_shot(cam_obj, filename, loc, target, lens=42.0):
    cam_obj.location = Vector(loc)
    direction = Vector(target) - cam_obj.location
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    cam_obj.data.lens = lens
    out_path = os.path.join(RENDER_DIR, filename)
    bpy.context.scene.render.filepath = out_path
    bpy.ops.render.render(write_still=True)
    print(f"[JLTV] Rendered {out_path}")


def run_all():
    doors, turret_train, turret_elev, mesh_count, total_tris = build_jltv_scene()
    cam = setup_studio()

    # 1. jltv_front_quarter.png
    turret_train.rotation_euler = (0.0, 0.0, math.radians(18.0))
    turret_elev.rotation_euler = (math.radians(6.0), 0.0, 0.0)
    bpy.context.view_layer.update()
    render_shot(cam, "jltv_front_quarter.png", (-4.8, 7.6, 1.72), (0.0, 0.05, 1.50), lens=42.0)

    # 2. jltv_side_profile.png
    turret_train.rotation_euler = (0.0, 0.0, 0.0)
    turret_elev.rotation_euler = (0.0, 0.0, 0.0)
    bpy.context.view_layer.update()
    render_shot(cam, "jltv_side_profile.png", (-10.4, 0.0, 1.80), (0.0, 0.0, 1.60), lens=46.0)

    # 3. jltv_rear_quarter.png
    render_shot(cam, "jltv_rear_quarter.png", (5.4, -7.2, 2.50), (0.0, -0.25, 1.50), lens=42.0)

    # 4. jltv_doors_open.png (angled into open left doorway clearly revealing steering wheel, C2 MFD, seats & inner door trim!)
    doors["Door_FL"].rotation_euler = (0.0, 0.0, math.radians(-68.0))
    doors["Door_RL"].rotation_euler = (0.0, 0.0, math.radians(-68.0))
    bpy.context.view_layer.update()
    render_shot(cam, "jltv_doors_open.png", (-4.3, -1.35, 1.88), (0.0, 0.35, 1.48), lens=38.0)

    # 5. jltv_turret_closeup.png
    doors["Door_FL"].rotation_euler = (0.0, 0.0, 0.0)
    doors["Door_RL"].rotation_euler = (0.0, 0.0, 0.0)
    turret_train.rotation_euler = (0.0, 0.0, math.radians(22.0))
    turret_elev.rotation_euler = (math.radians(8.0), 0.0, 0.0)
    bpy.context.view_layer.update()
    render_shot(cam, "jltv_turret_closeup.png", (-2.6, 3.4, 3.15), (0.0, -0.05, 2.55), lens=46.0)

    print(f"[JLTV] ALL DONE! Meshes={mesh_count}, Tris={total_tris}")


if __name__ == "__main__":
    run_all()
