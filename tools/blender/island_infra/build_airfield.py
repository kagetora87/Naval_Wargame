"""Build Modular Island Airfield Kit (Pass 2 AAA Polish):
- Subtle weathered poured concrete (zero checkerboard tile look) + heavy rubber tire skid streaks
- Aviation-accurate ICAO markings: yellow chevron blast pad, white piano keys, painted '09' runway numbers,
  touchdown zone (TDZ) bars, aiming blocks, solid unbroken centerline dashes, wide dark-asphalt shoulders
- Hold-short yellow bars (double solid + double dashed) on runway connectors, unbroken taxiway turn-ins,
  zero dangling stubs, full-width hangar aprons covering opened doors & ATC tower
- Color-coded frangible edge lights (white runway, green threshold bar, blue taxiway) on concrete pads
- Beveled terrain-blending gravel/earth skirts + island grass infield & perimeter service road showcase.
"""
import os
import sys
import math
import numpy as np
import bpy
import bmesh
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from infra_common import (
    REPO_ROOT, ARTIFACT_DIR, ensure_dir, tileable_noise, save_pbr_set,
    make_pbr_material, get_common_materials, clear_scene, create_empty,
    add_box, add_cylinder, finalize_mesh_obj, export_gltf, setup_studio_render, render_camera
)
import build_hangars
import build_residential
import build_radomes

OUT_DIR = os.path.join(REPO_ROOT, "assets", "buildings", "airfield")
AF_TEX_DIR = os.path.join(OUT_DIR, "textures")


def base_concrete_slab(H, W, seed=401, grid_x=10, grid_y=12, asphalt_tint=0.0):
    """Subtle weathered poured concrete with natural slab variation (zero harsh checkerboard grid)."""
    n1 = tileable_noise(H, W, seed=seed, octaves=(4, 8, 16, 32, 64))
    n2 = tileable_noise(H, W, seed=seed + 1, octaves=(16, 32, 64, 128))
    yy, xx = np.mgrid[0:H, 0:W]
    gx = max(1, W // grid_x)
    gy = max(1, H // grid_y)
    # Offset X joints slightly so no joint sits dead-center at x=0.50 (prevents splitting centerline dashes!)
    joint = ((((xx + gx // 2) % gx) < 2) | ((yy % gy) < 2)).astype(np.float32)

    rng = np.random.default_rng(seed + 7)
    cell_var = rng.uniform(-0.028, 0.028, (grid_y + 2, grid_x + 2)).astype(np.float32)
    pv = cell_var[yy // gy, ((xx + gx // 2) // gx) % (grid_x + 1)]

    base_tone = 0.57 - 0.12 * asphalt_tint
    alb = np.zeros((H, W, 3), dtype=np.float32)
    alb[:, :, 0] = np.clip(base_tone + pv - 0.08 * n1 - 0.042 * joint, 0.14, 0.85)
    alb[:, :, 1] = np.clip(base_tone - 0.01 + pv - 0.08 * n1 - 0.042 * joint, 0.14, 0.85)
    alb[:, :, 2] = np.clip(base_tone - 0.03 + pv - 0.07 * n1 - 0.038 * joint, 0.14, 0.85)

    height = np.clip(0.55 + 0.16 * n2 - 0.14 * joint, 0.0, 1.0)
    rough = np.clip(0.84 + 0.10 * n2 - 0.08 * n1, 0.65, 0.96)
    metal = np.zeros((H, W), dtype=np.float32)
    ao = np.clip(1.0 - 0.10 * joint - 0.08 * n1, 0.65, 1.0)
    return alb, height, rough, metal, ao


def paint_rect(alb, rough, x0, x1, y0, y1, color, wear_noise=None, wear_amt=0.16):
    H, W = alb.shape[:2]
    ix0, ix1 = int(max(0, x0 * W)), int(min(W, x1 * W))
    iy0, iy1 = int(max(0, y0 * H)), int(min(H, y1 * H))
    if ix1 <= ix0 or iy1 <= iy0:
        return
    mask = np.ones((iy1 - iy0, ix1 - ix0), dtype=np.float32)
    if wear_noise is not None:
        wn = wear_noise[iy0:iy1, ix0:ix1]
        mask = np.clip(1.0 - wear_amt * np.clip((wn - 0.42) * 2.5, 0, 1), 0.45, 1.0)
    for c in range(3):
        alb[iy0:iy1, ix0:ix1, c] = alb[iy0:iy1, ix0:ix1, c] * (1.0 - mask) + color[c] * mask
    rough[iy0:iy1, ix0:ix1] = rough[iy0:iy1, ix0:ix1] * (1.0 - 0.35 * mask) + 0.70 * (0.35 * mask)


def paint_digit(alb, rough, digit, x0, y0, w, h, color, wn):
    """Paint elongated ICAO runway designation block digit ('0','9','2','7') in PNG coords (y0=top, y0+h=bottom)."""
    t = 0.22
    # In PNG coordinates: 0.0 is TOP of digit (north/far), 1.0 is BOTTOM of digit (south/near)
    segs = {
        "0": [(0, 0, 1, t), (0, 1 - t, 1, 1), (0, 0, t, 1), (1 - t, 0, 1, 1)],
        "9": [(0, 0, 1, t), (0, 0.45, 1, 0.45 + t), (0, 1 - t, 1, 1), (0, 0, t, 0.55), (1 - t, 0, 1, 1)],
        "2": [(0, 0, 1, t), (0, 0.44, 1, 0.44 + t), (0, 1 - t, 1, 1), (1 - t, 0, 1, 0.55), (0, 0.44, t, 1)],
        "7": [(0, 0, 1, t), (1 - t, 0, 1, 1)],
    }
    for sx0, sy0, sx1, sy1 in segs.get(digit, []):
        paint_rect(alb, rough, x0 + sx0 * w, x0 + sx1 * w, y0 + sy0 * h, y0 + sy1 * h, color, wn, 0.14)


def make_threshold_texture(tex_name, digits, seed=410):
    """Generate a runway threshold texture ('09' or '27') with seamless dark asphalt shoulders/blast-pad,
    elongated 3:1 ICAO numbers, crisp piano keys, and heavy feathered rubber touchdown skids."""
    S = 1024
    WHITE = (0.92, 0.92, 0.89)
    YELLOW = (0.86, 0.67, 0.12)
    SHOULDER = (0.29, 0.30, 0.28)

    alb, hgt, rgh, mtl, ao = base_concrete_slab(S, S, seed=seed, grid_x=10, grid_y=12, asphalt_tint=0.20)
    wn = tileable_noise(S, S, seed=seed + 1, octaves=(8, 16, 32, 64))
    yy, xx = np.mgrid[0:S, 0:S]
    xn = xx / float(S)
    yn = yy / float(S)

    # Seamless weathered asphalt shoulders & blast pad (overwrite concrete joints completely!)
    asph_mask = (xn < 0.095) | (xn > 0.905) | (yn > 0.78)
    for c in range(3):
        alb[:, :, c] = np.where(asph_mask, SHOULDER[c] - 0.04 * wn, alb[:, :, c])
    hgt = np.where(asph_mask, 0.50 + 0.08 * wn, hgt)
    ao = np.where(asph_mask, 0.95 - 0.05 * wn, ao)

    # Yellow Blast-Pad Chevrons cleanly inset inside blast pad (yn in [0.79, 0.98])
    dx_c = np.abs(xn - 0.50)
    chev = ((yn > 0.80) & (yn < 0.97) & (xn > 0.12) & (xn < 0.88) &
            (((yn - 0.80 + dx_c * 0.45) % 0.095) < 0.022))
    for c in range(3):
        alb[:, :, c] = np.where(chev, YELLOW[c], alb[:, :, c])

    # Crisp white runway edge stripes + threshold bar + 8 piano keys
    paint_rect(alb, rgh, 0.100, 0.122, 0.0, 0.78, WHITE, wn, 0.12)
    paint_rect(alb, rgh, 0.878, 0.900, 0.0, 0.78, WHITE, wn, 0.12)
    paint_rect(alb, rgh, 0.100, 0.900, 0.76, 0.78, WHITE, wn, 0.12)
    for bx in (0.15, 0.23, 0.31, 0.39, 0.57, 0.65, 0.73, 0.81):
        paint_rect(alb, rgh, bx, bx + 0.042, 0.52, 0.74, WHITE, wn, 0.14)

    # Elongated ~2.8:1 ICAO Runway Designation Numbers (e.g. '09' or '27')
    paint_digit(alb, rgh, digits[0], 0.35, 0.18, 0.115, 0.30, WHITE, wn)
    paint_digit(alb, rgh, digits[1], 0.535, 0.18, 0.115, 0.30, WHITE, wn)
    # Bright solid white centerline dash
    paint_rect(alb, rgh, 0.484, 0.516, 0.01, 0.13, WHITE, wn, 0.12)

    # Heavy feathered dark rubber touchdown skid streaks on northern half
    skid_l = np.exp(-((xn - 0.435) / 0.052) ** 2)
    skid_r = np.exp(-((xn - 0.565) / 0.052) ** 2)
    skid_c = np.exp(-((xn - 0.50) / 0.12) ** 2) * 0.65
    skid = np.clip(skid_l + skid_r + skid_c, 0, 1.3) * np.clip((0.52 - yn) / 0.44, 0, 1) * (0.45 + 0.55 * wn)
    for c in range(3):
        alb[:, :, c] = np.clip(alb[:, :, c] * (1.0 - 0.62 * skid), 0.07, 1.0)
    rgh = np.clip(rgh - 0.22 * skid, 0.38, 0.96)
    save_pbr_set(tex_name, alb, hgt, rgh, mtl, ao, normal_strength=2.2, tex_dir=AF_TEX_DIR)


def generate_airfield_textures(force=True):
    """Generate crisp 1024px ICAO airfield PBR maps with heavy tire skids & zero checkerboard seams."""
    ensure_dir(AF_TEX_DIR)
    S = 1024
    WHITE = (0.92, 0.92, 0.89)
    YELLOW = (0.86, 0.67, 0.12)
    RED = (0.72, 0.16, 0.14)
    SHOULDER = (0.29, 0.30, 0.28)

    # 1. Runway Threshold Tiles ('09' and reciprocal '27'!)
    if force or not os.path.exists(os.path.join(AF_TEX_DIR, "runway_threshold_albedo.png")):
        make_threshold_texture("runway_threshold", "09", seed=410)
        make_threshold_texture("runway_threshold_27", "27", seed=415)

    # 2. Runway Mid-Section Tile (bright white centerline dashes + TDZ bars + heavy rubber tire skids + seamless asphalt shoulders)
    if force or not os.path.exists(os.path.join(AF_TEX_DIR, "runway_mid_albedo.png")):
        alb, hgt, rgh, mtl, ao = base_concrete_slab(S, S, seed=420, grid_x=10, grid_y=12, asphalt_tint=0.20)
        wn = tileable_noise(S, S, seed=421, octaves=(8, 16, 32, 64))
        yy, xx = np.mgrid[0:S, 0:S]
        xn = xx / float(S)

        asph_mask = (xn < 0.095) | (xn > 0.905)
        for c in range(3):
            alb[:, :, c] = np.where(asph_mask, SHOULDER[c] - 0.04 * wn, alb[:, :, c])
        hgt = np.where(asph_mask, 0.50 + 0.08 * wn, hgt)
        ao = np.where(asph_mask, 0.95 - 0.05 * wn, ao)

        paint_rect(alb, rgh, 0.100, 0.122, 0.0, 1.0, WHITE, wn, 0.12)
        paint_rect(alb, rgh, 0.878, 0.900, 0.0, 1.0, WHITE, wn, 0.12)
        # Bright crisp solid centerline dashes
        for y0 in (0.06, 0.39, 0.72):
            paint_rect(alb, rgh, 0.484, 0.516, y0, y0 + 0.19, WHITE, wn, 0.12)
        # Aiming point blocks + twin TDZ bars
        for bx in (0.24, 0.70):
            paint_rect(alb, rgh, bx, bx + 0.062, 0.14, 0.44, WHITE, wn, 0.16)
        for bx in (0.22, 0.29, 0.67, 0.74):
            paint_rect(alb, rgh, bx, bx + 0.032, 0.64, 0.88, WHITE, wn, 0.16)

        # Heavy unmistakable twin-gear rubber touchdown skid streaks down full length!
        skid_l = np.exp(-((xn - 0.435) / 0.052) ** 2)
        skid_r = np.exp(-((xn - 0.565) / 0.052) ** 2)
        skid_c = np.exp(-((xn - 0.50) / 0.13) ** 2) * 0.60
        skid = np.clip(skid_l + skid_r + skid_c, 0, 1.35) * (0.45 + 0.55 * wn)
        for c in range(3):
            alb[:, :, c] = np.clip(alb[:, :, c] * (1.0 - 0.64 * skid), 0.07, 1.0)
        rgh = np.clip(rgh - 0.22 * skid, 0.38, 0.96)
        save_pbr_set("runway_mid", alb, hgt, rgh, mtl, ao, normal_strength=2.2, tex_dir=AF_TEX_DIR)

    # 3. Taxiway Straight Tile (yellow centerline + double yellow edges + dark asphalt shoulders)
    if force or not os.path.exists(os.path.join(AF_TEX_DIR, "taxiway_straight_albedo.png")):
        alb, hgt, rgh, mtl, ao = base_concrete_slab(S, S, seed=430, grid_x=6, grid_y=10, asphalt_tint=0.08)
        wn = tileable_noise(S, S, seed=431, octaves=(8, 16, 32, 64))
        paint_rect(alb, rgh, 0.0, 0.09, 0.0, 1.0, SHOULDER, wn, 0.12)
        paint_rect(alb, rgh, 0.91, 1.0, 0.0, 1.0, SHOULDER, wn, 0.12)
        paint_rect(alb, rgh, 0.10, 0.125, 0.0, 1.0, YELLOW, wn, 0.15)
        paint_rect(alb, rgh, 0.875, 0.90, 0.0, 1.0, YELLOW, wn, 0.15)
        paint_rect(alb, rgh, 0.484, 0.516, 0.0, 1.0, YELLOW, wn, 0.15)
        save_pbr_set("taxiway_straight", alb, hgt, rgh, mtl, ao, normal_strength=2.2, tex_dir=AF_TEX_DIR)

    # 4. Taxiway Connector with ICAO Hold-Short Bars (double solid + double dashed yellow lines!)
    if force or not os.path.exists(os.path.join(AF_TEX_DIR, "taxiway_connector_albedo.png")):
        alb, hgt, rgh, mtl, ao = base_concrete_slab(S, S, seed=435, grid_x=6, grid_y=6, asphalt_tint=0.08)
        wn = tileable_noise(S, S, seed=436, octaves=(8, 16, 32, 64))
        paint_rect(alb, rgh, 0.0, 0.09, 0.0, 1.0, SHOULDER, wn, 0.12)
        paint_rect(alb, rgh, 0.91, 1.0, 0.0, 1.0, SHOULDER, wn, 0.12)
        paint_rect(alb, rgh, 0.10, 0.125, 0.0, 1.0, YELLOW, wn, 0.15)
        paint_rect(alb, rgh, 0.875, 0.90, 0.0, 1.0, YELLOW, wn, 0.15)
        paint_rect(alb, rgh, 0.484, 0.516, 0.0, 1.0, YELLOW, wn, 0.15)
        # ICAO Hold-Short Pattern near runway side (yn = 0.22 .. 0.32): 2 solid + 2 dashed yellow bars!
        paint_rect(alb, rgh, 0.125, 0.875, 0.22, 0.242, YELLOW, wn, 0.12)
        paint_rect(alb, rgh, 0.125, 0.875, 0.255, 0.277, YELLOW, wn, 0.12)
        for bx in (0.14, 0.28, 0.42, 0.56, 0.70, 0.80):
            paint_rect(alb, rgh, bx, bx + 0.08, 0.292, 0.312, YELLOW, wn, 0.12)
            paint_rect(alb, rgh, bx, bx + 0.08, 0.325, 0.345, YELLOW, wn, 0.12)
        save_pbr_set("taxiway_connector", alb, hgt, rgh, mtl, ao, normal_strength=2.2, tex_dir=AF_TEX_DIR)

    # 5. Taxiway 90-deg Turn / Junction Tile (broken edge lines + curved yellow turn-in arc)
    if force or not os.path.exists(os.path.join(AF_TEX_DIR, "taxiway_turn_albedo.png")):
        alb, hgt, rgh, mtl, ao = base_concrete_slab(S, S, seed=440, grid_x=8, grid_y=8, asphalt_tint=0.08)
        wn = tileable_noise(S, S, seed=441, octaves=(8, 16, 32, 64))
        yy, xx = np.mgrid[0:S, 0:S]
        xn = xx / float(S)
        yn = yy / float(S)
        # Straight through yellow centerline + curved turn-in arc to West (-X)
        paint_rect(alb, rgh, 0.484, 0.516, 0.0, 1.0, YELLOW, wn, 0.14)
        paint_rect(alb, rgh, 0.0, 0.50, 0.484, 0.516, YELLOW, wn, 0.14)
        # Curved fillet arcs
        rad1 = np.sqrt((xn - 0.0) ** 2 + (yn - 0.0) ** 2)
        rad2 = np.sqrt((xn - 0.0) ** 2 + (yn - 1.0) ** 2)
        arc = (np.abs(rad1 - 0.50) < 0.015) | (np.abs(rad2 - 0.50) < 0.015)
        for c in range(3):
            alb[:, :, c] = np.where(arc, YELLOW[c], alb[:, :, c])
        # East edge line only (West edge stays open for connector!)
        paint_rect(alb, rgh, 0.875, 0.90, 0.0, 1.0, YELLOW, wn, 0.14)
        save_pbr_set("taxiway_turn", alb, hgt, rgh, mtl, ao, normal_strength=2.2, tex_dir=AF_TEX_DIR)

    # 6. Concrete Apron Pad (continuous lead-ins straight into hangar bays + oil/fuel grime)
    if force or not os.path.exists(os.path.join(AF_TEX_DIR, "apron_pad_albedo.png")):
        alb, hgt, rgh, mtl, ao = base_concrete_slab(S, S, seed=450, grid_x=12, grid_y=10, asphalt_tint=0.0)
        wn = tileable_noise(S, S, seed=451, octaves=(8, 16, 32, 64))
        yy, xx = np.mgrid[0:S, 0:S]
        xn = xx / float(S)
        yn = yy / float(S)
        # Main horizontal yellow apron taxi lane + continuous perpendicular lead-in lines straight to back edge!
        paint_rect(alb, rgh, 0.0, 1.0, 0.14, 0.168, YELLOW, wn, 0.16)
        paint_rect(alb, rgh, 0.0, 1.0, 0.24, 0.258, RED, wn, 0.18)
        for lx in (0.20, 0.50, 0.80):
            paint_rect(alb, rgh, lx - 0.012, lx + 0.012, 0.15, 1.0, YELLOW, wn, 0.18)
            paint_rect(alb, rgh, lx - 0.06, lx + 0.06, 0.68, 0.704, YELLOW, wn, 0.16)
            # Oil/exhaust weathering stain at each parking spot
            oil = np.exp(-((xn - lx) / 0.07) ** 2 - ((yn - 0.62) / 0.12) ** 2) * (0.4 + 0.6 * wn)
            for c in range(3):
                alb[:, :, c] = np.clip(alb[:, :, c] * (1.0 - 0.25 * oil), 0.12, 1.0)
            rgh = np.clip(rgh - 0.22 * oil, 0.45, 0.96)
        save_pbr_set("apron_pad", alb, hgt, rgh, mtl, ao, normal_strength=2.2, tex_dir=AF_TEX_DIR)


def build_beveled_slab(name, width, length, top_mat, skirt_mat, light_mat, parent_loc=(0, 0, 0),
                       add_edge_lights=True, light_spacing=15.0, add_threshold_lights=False,
                       green_mat=None, sockets=None):
    """Build a terrain-blending modular airfield slab with beveled concrete curb + graded gravel skirt
    and modeled frangible color-coded edge light fixtures."""
    root = create_empty(f"{name}_Root", location=parent_loc)
    bm = bmesh.new()
    hw, hl = width * 0.5, length * 0.5
    skirt_flare = 2.4

    zt = 0.05
    zb = -1.00
    t_bl = bm.verts.new((-hw, -hl, zt))
    t_br = bm.verts.new((hw, -hl, zt))
    t_tr = bm.verts.new((hw, hl, zt))
    t_tl = bm.verts.new((-hw, hl, zt))

    b_bl = bm.verts.new((-hw - skirt_flare, -hl - skirt_flare, zb))
    b_br = bm.verts.new((hw + skirt_flare, -hl - skirt_flare, zb))
    b_tr = bm.verts.new((hw + skirt_flare, hl + skirt_flare, zb))
    b_tl = bm.verts.new((-hw - skirt_flare, hl + skirt_flare, zb))

    f_top = bm.faces.new((t_bl, t_br, t_tr, t_tl))
    f_top.material_index = 0
    for fv in [
        (b_bl, b_br, t_br, t_bl),
        (b_br, b_tr, t_tr, t_br),
        (b_tr, b_tl, t_tl, t_tr),
        (b_tl, b_bl, t_bl, t_tl),
    ]:
        f = bm.faces.new(fv)
        f.material_index = 1

    # Modeled frangible edge light fixtures (concrete mount pad + dark collar + emissive glass dome!)
    if add_edge_lights and light_mat is not None:
        n_l = max(2, int(length // light_spacing))
        for i in range(n_l):
            ly = -hl + (i + 0.5) * (length / n_l)
            for sx in (-1, 1):
                lx = sx * (hw - 1.4)
                add_cylinder(bm, (lx, ly, zt + 0.04), 0.32, 0.28, 0.08, segments=10, mat_idx=1)
                add_cylinder(bm, (lx, ly, zt + 0.16), 0.14, 0.12, 0.18, segments=10, mat_idx=1)
                add_cylinder(bm, (lx, ly, zt + 0.30), 0.12, 0.07, 0.14, segments=10, mat_idx=2)

    # Green threshold light bar across runway threshold line
    if add_threshold_lights and green_mat is not None:
        for i in range(8):
            lx = -hw + 6.0 + i * ((width - 12.0) / 7.0)
            ly = -hl + length * 0.23
            add_cylinder(bm, (lx, ly, zt + 0.05), 0.28, 0.24, 0.10, segments=10, mat_idx=1)
            add_cylinder(bm, (lx, ly, zt + 0.18), 0.14, 0.10, 0.14, segments=10, mat_idx=3)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    uv_layer = bm.loops.layers.uv.verify()
    for f in bm.faces:
        if f.material_index == 0:
            for loop in f.loops:
                u = (loop.vert.co.x + hw) / width
                v = (loop.vert.co.y + hl) / length
                loop[uv_layer].uv = (u, v)
        else:
            for loop in f.loops:
                loop[uv_layer].uv = (loop.vert.co.x * 0.1, loop.vert.co.z * 0.5)

    sharp_edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(32)]
    if sharp_edges:
        bmesh.ops.split_edges(bm, edges=sharp_edges)

    mesh = bpy.data.meshes.new(f"{name}_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    mats = [top_mat, skirt_mat]
    if light_mat is not None:
        mats.append(light_mat)
    if green_mat is not None:
        mats.append(green_mat)
    for m in mats:
        mesh.materials.append(m)
    mesh.polygons.foreach_set("use_smooth", [True] * len(mesh.polygons))

    obj = bpy.data.objects.new("Slab_Surface", mesh)
    bpy.context.collection.objects.link(obj)
    obj.parent = root

    create_empty("Hit_Center", (0, 0, 0.1), parent=root)
    create_empty("Crater_Socket_0", (0, 0, 0.06), parent=root)
    create_empty("Fire_Socket_0", (0, 0, 0.15), parent=root)
    if sockets:
        for sname, sloc, srot in sockets:
            create_empty(sname, sloc, srot, parent=root, size=2.5)
    return root


def get_airfield_materials(force_regen=False):
    generate_airfield_textures(force=force_regen)
    common = get_common_materials()
    return {
        "rwy_thresh": make_pbr_material("Mat_Runway_Threshold", "runway_threshold", uv_scale=1.0, tex_dir=AF_TEX_DIR),
        "rwy_thresh_27": make_pbr_material("Mat_Runway_Threshold_27", "runway_threshold_27", uv_scale=1.0, tex_dir=AF_TEX_DIR),
        "rwy_mid": make_pbr_material("Mat_Runway_Mid", "runway_mid", uv_scale=1.0, tex_dir=AF_TEX_DIR),
        "txy_str": make_pbr_material("Mat_Taxiway_Straight", "taxiway_straight", uv_scale=1.0, tex_dir=AF_TEX_DIR),
        "txy_conn": make_pbr_material("Mat_Taxiway_Connector", "taxiway_connector", uv_scale=1.0, tex_dir=AF_TEX_DIR),
        "txy_turn": make_pbr_material("Mat_Taxiway_Turn", "taxiway_turn", uv_scale=1.0, tex_dir=AF_TEX_DIR),
        "apron": make_pbr_material("Mat_Apron_Pad", "apron_pad", uv_scale=1.0, tex_dir=AF_TEX_DIR),
        "skirt": make_pbr_material("Mat_Gravel_Skirt", None, color=(0.40, 0.39, 0.35), rough=0.92, metal=0.0),
        "road_asphalt": make_pbr_material("Mat_Base_Road", None, color=(0.24, 0.25, 0.25), rough=0.88, metal=0.0),
        "turf_infield": make_pbr_material("Mat_Infield_Turf", None, color=(0.26, 0.35, 0.21), rough=0.95, metal=0.0),
        "light_white": common["light_bay"],
        "light_blue": common["light_blue"],
        "light_green": common["light_green"],
    }


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    generate_airfield_textures(force=True)

    tiles = [
        ("runway_threshold", 54.0, 60.0, "rwy_thresh", "light_white", True, True, [
            ("Connect_North", (0, 30.0, 0), (0, 0, 0)),
            ("Connect_South", (0, -30.0, 0), (0, 0, math.pi)),
        ]),
        ("runway_mid", 54.0, 60.0, "rwy_mid", "light_white", True, False, [
            ("Connect_North", (0, 30.0, 0), (0, 0, 0)),
            ("Connect_South", (0, -30.0, 0), (0, 0, math.pi)),
            ("Taxiway_Connect_E", (27.0, 0, 0), (0, 0, -math.pi * 0.5)),
            ("Taxiway_Connect_W", (-27.0, 0, 0), (0, 0, math.pi * 0.5)),
        ]),
        ("taxiway_straight", 22.0, 40.0, "txy_str", "light_blue", True, False, [
            ("Connect_North", (0, 20.0, 0), (0, 0, 0)),
            ("Connect_South", (0, -20.0, 0), (0, 0, math.pi)),
            ("Road_Connect_E", (11.0, 0, 0), (0, 0, -math.pi * 0.5)),
        ]),
        ("taxiway_turn", 22.0, 40.0, "txy_turn", "light_blue", False, False, [
            ("Connect_North", (0, 20.0, 0), (0, 0, 0)),
            ("Connect_West", (-11.0, 0, 0), (0, 0, math.pi * 0.5)),
        ]),
        ("apron_pad", 60.0, 40.0, "apron", "light_blue", False, False, [
            ("Taxiway_Connect_Front", (0, -20.0, 0), (0, 0, math.pi)),
            ("Hangar_Connect_Back", (0, 20.0, 0), (0, 0, 0)),
            ("Road_Connect_E", (30.0, 0, 0), (0, 0, -math.pi * 0.5)),
            ("Road_Connect_W", (-30.0, 0, 0), (0, 0, math.pi * 0.5)),
        ]),
    ]

    for name, w, l, mkey, lkey, lights, thresh_l, socks in tiles:
        clear_scene()
        afm = get_airfield_materials(force_regen=False)
        root = build_beveled_slab(name, w, l, afm[mkey], afm["skirt"], afm[lkey],
                                  add_edge_lights=lights, add_threshold_lights=thresh_l,
                                  green_mat=afm["light_green"] if thresh_l else None, sockets=socks)
        export_gltf(root, os.path.join(OUT_DIR, f"{name}.gltf"))

    # Full Composite Island Airbase Showcase Render (matching ref2!)
    clear_scene()
    setup_studio_render(samples=48, res_x=1280, res_y=800)
    afm = get_airfield_materials(force_regen=False)

    # 1. Graded green island infield + base service road (non-overlapping Z so zero black square!)
    bm_env = bmesh.new()
    add_box(bm_env, (100.0, 0.0, -0.04), (360.0, 440.0, 0.04), mat_idx=0)
    # Continuous concrete base apron under hangars & barracks + non-overlapping asphalt service road
    add_box(bm_env, (168.0, 0.0, 0.01), (10.0, 290.0, 0.02), mat_idx=1)
    add_box(bm_env, (124.0, 148.0, 0.02), (82.0, 10.0, 0.02), mat_idx=1)
    finalize_mesh_obj("_IslandInfield", bm_env, [afm["turf_infield"], afm["road_asphalt"]])

    # 2. Realistic-length 360m Runway: South '09' Threshold + 4 Mid + North '27' Threshold!
    build_beveled_slab("Rwy_S", 54.0, 60.0, afm["rwy_thresh"], afm["skirt"], afm["light_white"],
                       (0, -150, 0), True, 15.0, True, afm["light_green"])
    for my in (-90, -30, 30, 90):
        build_beveled_slab(f"Rwy_M_{my}", 54.0, 60.0, afm["rwy_mid"], afm["skirt"], afm["light_white"], (0, my, 0))
    rn = build_beveled_slab("Rwy_N", 54.0, 60.0, afm["rwy_thresh_27"], afm["skirt"], afm["light_white"],
                            (0, 150, 0), True, 15.0, True, afm["light_green"])
    rn.rotation_euler = (0, 0, math.pi)

    # 3. Parallel Taxiway (+X = 62m) terminating cleanly at Y = -120 and +120 (ZERO dangling stub!) + blue edge lights!
    for ty in (-100, -60, -20, 20, 60, 100):
        mkey = "txy_turn" if ty in (-100, 20, 100) else "txy_str"
        build_beveled_slab(f"Txy_{ty}", 22.0, 40.0, afm[mkey], afm["skirt"], afm["light_blue"], (62, ty, 0), True, 12.0)

    # 4. Runway-to-Taxiway Connectors with ICAO Hold-Short Bars (+X = 27..51)
    for cy in (-100, 20, 100):
        c = build_beveled_slab(f"Conn_{cy}", 22.0, 24.0, afm["txy_conn"], afm["skirt"], afm["light_blue"], (39.0, cy, 0), True, 10.0)
        c.rotation_euler = (0, 0, math.pi * 0.5)

    # 5. Full-Width Concrete Apron spanning Y = -120 .. +120, X = 73 .. 153 (covers ALL hangars + doors + ATC tower!)
    for ay in (-90, -30, 30, 90):
        a = build_beveled_slab(f"Apron_{ay}", 60.0, 40.0, afm["apron"], afm["skirt"], afm["light_blue"], (93, ay, 0), False)
        a.rotation_euler = (0, 0, -math.pi * 0.5)
        a2 = build_beveled_slab(f"ApronBack_{ay}", 60.0, 40.0, afm["apron"], afm["skirt"], afm["light_blue"], (133, ay, 0), False)
        a2.rotation_euler = (0, 0, -math.pi * 0.5)

    # 6. Place our AAA Hangars (generous spacing so zero outrigger clips ATC tower!), Barracks & Radomes!
    h1, rb1 = build_hangars.build_hangar("hangar_small", 22.0, 28.0, 9.2, 11.0, 18.0, 8.0, 1, False, (128, -92, 0), True)
    h1.rotation_euler = (0, 0, -math.pi * 0.5)
    rb1.hide_render = True

    h2, rb2 = build_hangars.build_hangar("hangar_medium", 40.0, 30.0, 10.6, 12.6, 34.0, 8.8, 2, False, (129, -32, 0), False)
    h2.rotation_euler = (0, 0, -math.pi * 0.5)
    rb2.hide_render = True

    h3, rb3 = build_hangars.build_hangar("hangar_large", 58.0, 36.0, 12.6, 15.2, 48.0, 10.5, 3, True, (132, 56, 0), True)
    h3.rotation_euler = (0, 0, -math.pi * 0.5)
    rb3.hide_render = True

    b1, rbb1 = build_residential.build_barracks_lshape((192, -32, 0))
    b1.rotation_euler = (0, 0, -math.pi * 0.5)
    rbb1.hide_render = True
    b2, rbb2 = build_residential.build_barracks_large((194, 30, 0))
    b2.rotation_euler = (0, 0, -math.pi * 0.5)
    rbb2.hide_render = True

    rd1, rbr1 = build_radomes.build_radome_tower_tall((86, 166, 0))
    rbr1.hide_render = True
    rd2, rbr2 = build_radomes.build_radome_pedestal_med((114, 166, 0))
    rbr2.hide_render = True
    rd3, rbr3 = build_radomes.build_radome_bunker_cluster((150, 166, 0))
    rbr3.hide_render = True

    # Shot 1: Runway Threshold + '09' Numbers + Blast Pad Chevrons + Hold-Short Connector Close-up
    render_camera(
        os.path.join(ARTIFACT_DIR, "infra_airfield_1_threshold_closeup.png"),
        cam_pos=(-44.0, -212.0, 30.0),
        target_pos=(16.0, -125.0, 1.0),
        lens=36.0,
    )
    # Shot 2: Full Composite Island Airbase Aerial Overview (matching ref2!)
    render_camera(
        os.path.join(ARTIFACT_DIR, "infra_airfield_2_island_base_overview.png"),
        cam_pos=(-155.0, -275.0, 148.0),
        target_pos=(75.0, 10.0, 5.0),
        lens=34.0,
    )


if __name__ == "__main__":
    main()
