"""Build AAA Modular Asphalt & Dirt Road Kits (Pass 2 AAA polish — zero seams, filleted curb returns,
corrugated W-beam guardrails, sculpted organic dirt tracks with real culverts & smooth boulders).
"""
import os
import sys
import math
import numpy as np
import bpy
import bmesh

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from utilities_common import (
    REPO_ROOT, ARTIFACT_DIR, get_utilities_materials, clear_scene,
    create_empty, add_box, add_cylinder, add_sphere, finalize_mesh_obj,
    export_gltf, setup_studio_render, render_camera
)

ASPH_DIR = os.path.join(REPO_ROOT, "assets", "buildings", "roads", "asphalt")
DIRT_DIR = os.path.join(REPO_ROOT, "assets", "buildings", "roads", "dirt")


def _extrude_profile_strip(bm, frames, profile_pts, mat_indices, u_width=9.0, v_repeats=None):
    uv_layer = bm.loops.layers.uv.verify()
    rings = []
    cum_len = [0.0]
    for i in range(1, len(frames)):
        dx = frames[i][0][0] - frames[i - 1][0][0]
        dy = frames[i][0][1] - frames[i - 1][0][1]
        cum_len.append(cum_len[-1] + math.hypot(dx, dy))

    total_len = max(cum_len[-1], 1e-5)
    v_scale = (v_repeats / total_len) if v_repeats is not None else (max(1.0, round(total_len * 0.15)) / total_len)

    for pos, right, _ in frames:
        ring = []
        for u, z in profile_pts:
            ring.append(bm.verts.new((pos[0] + right[0] * u, pos[1] + right[1] * u, pos[2] + z)))
        rings.append(ring)

    n_seg = len(profile_pts) - 1
    half_w = u_width * 0.5
    for fi in range(len(frames) - 1):
        r0, r1 = rings[fi], rings[fi + 1]
        v0 = cum_len[fi] * v_scale
        v1 = cum_len[fi + 1] * v_scale
        for si in range(n_seg):
            try:
                f = bm.faces.new((r0[si], r0[si + 1], r1[si + 1], r1[si]))
                f.material_index = mat_indices[si]
                u0 = (profile_pts[si][0] + half_w) / u_width
                u1 = (profile_pts[si + 1][0] + half_w) / u_width
                for loop, uv in zip(f.loops, [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]):
                    loop[uv_layer].uv = uv
            except ValueError:
                pass


# Asphalt 9.0m cross-section profile: exact Z=0.088m flat carriageway matching junctions 1:1 (ZERO step or shadow seam!)
ASPH_PROFILE = [
    (-4.85, -0.55), (-4.50, 0.03), (-3.65, 0.03),
    (-3.62, 0.175), (-3.41, 0.175), (-3.41, 0.088),
    (-1.75, 0.088), (0.00, 0.088), (1.75, 0.088),
    (3.41, 0.088), (3.41, 0.175), (3.62, 0.175),
    (3.65, 0.03), (4.50, 0.03), (4.85, -0.55),
]

# Dirt 5.0m cross-section profile: wheel ruts sit cleanly at +0.025m (above Z=0 terrain!) with +0.11m grass crown & -0.50m earth skirt!
DIRT_PROFILE = [
    (-2.90, -0.50), (-2.50, 0.01), (-1.95, 0.09),
    (-1.25, 0.075), (-0.85, 0.025), (-0.45, 0.070),
    (0.00, 0.110),
    (0.45, 0.070), (0.85, 0.025), (1.25, 0.075),
    (1.95, 0.09), (2.50, 0.01), (2.90, -0.50),
]


def _get_road_mats():
    md = get_utilities_materials()
    mnames = [
        "asphalt", "curb", "gravel", "paint_white", "paint_yellow",
        "steel_galv", "steel_dark", "dirt", "grass_crown", "concrete", "wood_post", "safety_red"
    ]
    return [md[k] for k in mnames], {k: i for i, k in enumerate(mnames)}


def _asph_mat_indices(IDX):
    return [
        IDX["gravel"], IDX["gravel"],
        IDX["curb"], IDX["curb"], IDX["curb"],
        IDX["asphalt"], IDX["asphalt"], IDX["asphalt"], IDX["asphalt"],
        IDX["curb"], IDX["curb"], IDX["curb"],
        IDX["gravel"], IDX["gravel"],
    ]


def _dirt_mat_indices(IDX):
    # Unified road_dirt PBR material across all 12 strips so ruts, grass crown & gravel shoulders blend organically!
    return [IDX["dirt"]] * 12


def build_asphalt_straight(parent_loc=(0, 0, 0)):
    mats, IDX = _get_road_mats()
    root = create_empty("road_asphalt_straight_20m_Root", location=parent_loc)
    bm = bmesh.new()
    # Exact -10.000..+10.000 boundaries (ZERO overlap Z-fighting, ZERO gap!) with exact integer V repeats!
    frames = [((0.0, -10.0 + i * 2.5, 0.0), (1.0, 0.0, 0.0), (0.0, 0.0, 1.0)) for i in range(9)]
    _extrude_profile_strip(bm, frames, ASPH_PROFILE, _asph_mat_indices(IDX), u_width=9.0, v_repeats=3.0)

    for sx in (-3.18, 3.18):
        add_box(bm, (sx, 0.0, 0.094), (0.14, 20.0, 0.010), mat_idx=IDX["paint_white"])
    for cy in (-6.6, 0.0, 6.6):
        add_box(bm, (0.0, cy, 0.094), (0.14, 3.2, 0.010), mat_idx=IDX["paint_yellow"])
    # Recessed cast-iron storm drain grates with slatted bars along curb gutter
    for sx in (-3.24, 3.24):
        for gy in (-5.0, 5.0):
            add_box(bm, (sx, gy, 0.092), (0.34, 0.72, 0.014), mat_idx=IDX["steel_dark"])
            for k in range(-2, 3):
                add_box(bm, (sx, gy + k * 0.12, 0.100), (0.28, 0.04, 0.008), mat_idx=IDX["steel_galv"])
    finalize_mesh_obj("Road_Asphalt_Straight", bm, mats, parent=root, custom_uv=True)
    create_empty("Snap_Start", (0, -10.0, 0), parent=root)
    create_empty("Snap_End", (0, 10.0, 0), parent=root)
    return root


def build_asphalt_curve_90(parent_loc=(0, 0, 0)):
    mats, IDX = _get_road_mats()
    root = create_empty("road_asphalt_curve_90_Root", location=parent_loc)
    bm = bmesh.new()
    R = 14.0
    n_steps = 18
    frames = []
    for i in range(n_steps + 1):
        ang = (math.pi * 0.5) * (i / n_steps)
        px = R - R * math.cos(ang)
        py = R * math.sin(ang)
        right = (math.cos(ang), -math.sin(ang), 0.0)
        frames.append(((px, py, 0.0), right, (0.0, 0.0, 1.0)))
    _extrude_profile_strip(bm, frames, ASPH_PROFILE, _asph_mat_indices(IDX), u_width=9.0, v_repeats=3.0)

    # Curved lane markings + true corrugated W-beam highway guardrail with offset blocks & flared end terminals!
    for i in range(n_steps):
        a0 = (math.pi * 0.5) * (i / n_steps)
        a1 = (math.pi * 0.5) * ((i + 1) / n_steps)
        am = 0.5 * (a0 + a1)
        seg_len = R * (a1 - a0)
        if i % 3 != 2:
            cx = R - R * math.cos(am)
            cy = R * math.sin(am)
            add_box(bm, (cx, cy, 0.094), (0.14, seg_len * 0.96, 0.010),
                    mat_idx=IDX["paint_yellow"], rot_euler=(0, 0, -am))
        for dr, hz in [(-3.18, 0.094), (3.18, 0.094)]:
            rr = R - dr
            ex = R - rr * math.cos(am)
            ey = rr * math.sin(am)
            add_box(bm, (ex, ey, hz), (0.14, rr * (a1 - a0) * 1.02, 0.010),
                    mat_idx=IDX["paint_white"], rot_euler=(0, 0, -am))
        # Corrugated 3-rib W-beam steel guardrail on outer verge (rg = R + 4.05m)
        rg = R + 4.05
        gx = R - rg * math.cos(am)
        gy = rg * math.sin(am)
        rail_len = rg * (a1 - a0) * 1.04
        # Top wave, center trough, bottom wave of W-beam!
        add_box(bm, (gx, gy, 0.78), (0.09, rail_len, 0.10), mat_idx=IDX["steel_galv"], rot_euler=(0, 0, -am))
        add_box(bm, (gx, gy, 0.68), (0.05, rail_len, 0.10), mat_idx=IDX["steel_dark"], rot_euler=(0, 0, -am))
        add_box(bm, (gx, gy, 0.58), (0.09, rail_len, 0.10), mat_idx=IDX["steel_galv"], rot_euler=(0, 0, -am))
        # Steel I-post + spacer blockout + amber/red reflector delineator every 2 steps
        if i % 2 == 0 or i == n_steps - 1:
            ang_p = a0 if i % 2 == 0 else a1
            px_p = R - (rg + 0.14) * math.cos(ang_p)
            py_p = (rg + 0.14) * math.sin(ang_p)
            add_box(bm, (px_p, py_p, 0.42), (0.12, 0.12, 0.86), mat_idx=IDX["steel_dark"], rot_euler=(0, 0, -ang_p))
            px_b = R - (rg + 0.07) * math.cos(ang_p)
            py_b = (rg + 0.07) * math.sin(ang_p)
            add_box(bm, (px_b, py_b, 0.68), (0.10, 0.12, 0.28), mat_idx=IDX["steel_galv"], rot_euler=(0, 0, -ang_p))
            add_box(bm, (px_p, py_p, 0.89), (0.08, 0.05, 0.11), mat_idx=IDX["safety_red"], rot_euler=(0, 0, -ang_p))

    # Flared safety end-terminals at start & end of guardrail
    for ang_e, dy_e in [(0.0, -0.55), (math.pi * 0.5, 0.55)]:
        rg = R + 4.12
        tx = R - rg * math.cos(ang_e) + (0.0 if ang_e == 0.0 else 0.45)
        ty = rg * math.sin(ang_e) + (-0.45 if ang_e == 0.0 else 0.0)
        add_box(bm, (tx, ty, 0.46), (0.12, 1.05, 0.26), mat_idx=IDX["steel_galv"],
                rot_euler=(0.45 if ang_e == 0.0 else 0.0, 0.0 if ang_e == 0.0 else 0.45, -ang_e))

    finalize_mesh_obj("Road_Asphalt_Curve_90", bm, mats, parent=root, custom_uv=True)
    create_empty("Snap_Start", (0, 0, 0), parent=root)
    create_empty("Snap_End", (R, R, 0), parent=root)
    return root


def _add_filleted_curb_corner(bm, cx, cy, start_ang, curb_idx, gravel_idx, r=2.0, n_seg=6):
    """Add a smooth curved curb-return radius + gravel apron fillet at an intersection corner."""
    for i in range(n_seg):
        a0 = start_ang + (math.pi * 0.5) * (i / n_seg)
        a1 = start_ang + (math.pi * 0.5) * ((i + 1) / n_seg)
        am = 0.5 * (a0 + a1)
        seg_l = r * (a1 - a0) * 1.10
        px = cx + math.cos(am) * r
        py = cy + math.sin(am) * r
        add_box(bm, (px, py, 0.11), (0.24, seg_l, 0.13), mat_idx=curb_idx, rot_euler=(0, 0, am))
        gx = cx + math.cos(am) * (r - 0.45)
        gy = cy + math.sin(am) * (r - 0.45)
        add_box(bm, (gx, gy, -0.25), (0.85, seg_l, 0.58), mat_idx=gravel_idx, rot_euler=(0, 0, am))


def build_asphalt_junction(kind="T", parent_loc=(0, 0, 0)):
    mats, IDX = _get_road_mats()
    name = "road_asphalt_junction_t" if kind == "T" else "road_asphalt_junction_x"
    root = create_empty(f"{name}_Root", location=parent_loc)
    bm = bmesh.new()

    # Single unified top height Z = 0.088m (EXACT match to ASPH_PROFILE — ZERO step, ZERO shadow seam!)
    add_box(bm, (0, 0, -0.262), (6.82, 6.82, 0.70), mat_idx=IDX["asphalt"])

    branches = [(0, -1), (0, 1), (1, 0)]
    if kind == "X":
        branches.append((-1, 0))
    for bx, by in branches:
        cx, cy = bx * 6.705, by * 6.705
        is_x = (bx != 0)
        sx, sy = (6.59, 6.82) if is_x else (6.82, 6.59)
        add_box(bm, (cx, cy, -0.262), (sx, sy, 0.70), mat_idx=IDX["asphalt"])
        for sgn in (-1, 1):
            if is_x:
                add_box(bm, (bx * 7.80, cy + sgn * 3.515, 0.11), (4.40, 0.21, 0.13), mat_idx=IDX["curb"])
                add_box(bm, (bx * 7.80, cy + sgn * 4.075, -0.27), (4.40, 0.85, 0.60), mat_idx=IDX["gravel"])
            else:
                add_box(bm, (cx + sgn * 3.515, by * 7.80, 0.11), (0.21, 4.40, 0.13), mat_idx=IDX["curb"])
                add_box(bm, (cx + sgn * 4.075, by * 7.80, -0.27), (0.85, 4.40, 0.60), mat_idx=IDX["gravel"])
        if is_x:
            add_box(bm, (bx * 8.35, 0.0, 0.094), (0.42, 6.4, 0.010), mat_idx=IDX["paint_white"])
            for kz in (-2.4, -1.2, 0.0, 1.2, 2.4):
                add_box(bm, (bx * 6.55, kz, 0.094), (1.75, 0.54, 0.010), mat_idx=IDX["paint_white"])
        else:
            add_box(bm, (0.0, by * 8.35, 0.094), (6.4, 0.42, 0.010), mat_idx=IDX["paint_white"])
            for kx in (-2.4, -1.2, 0.0, 1.2, 2.4):
                add_box(bm, (kx, by * 6.55, 0.094), (0.54, 1.75, 0.010), mat_idx=IDX["paint_white"])

    # Clean single-ribbon curved curb-return arcs (ZERO black overlapping triangular notches!)
    corners = [(5.6, 5.6, math.pi, 1, 1), (5.6, -5.6, math.pi * 0.5, 1, -1)]
    if kind == "X":
        corners += [(-5.6, 5.6, math.pi * 1.5, -1, 1), (-5.6, -5.6, 0.0, -1, -1)]
    else:
        add_box(bm, (-3.515, 0.0, 0.11), (0.21, 11.2, 0.13), mat_idx=IDX["curb"])
        add_box(bm, (-4.075, 0.0, -0.27), (0.85, 11.2, 0.60), mat_idx=IDX["gravel"])
    for ccx, ccy, ang0, sx_c, sy_c in corners:
        n_arc = 8
        curb_frames = []
        for k in range(n_arc + 1):
            a = ang0 + (math.pi * 0.5) * (k / n_arc)
            px = ccx + math.cos(a) * 2.085
            py = ccy + math.sin(a) * 2.085
            r_vec = (-math.cos(a), -math.sin(a), 0.0)
            curb_frames.append(((px, py, 0.0), r_vec, (0.0, 0.0, 1.0)))
        curb_prof = [(-0.85, 0.03), (-0.11, 0.03), (-0.11, 0.175), (0.11, 0.175), (0.11, 0.088)]
        _extrude_profile_strip(bm, curb_frames, curb_prof,
                               [IDX["gravel"], IDX["curb"], IDX["curb"], IDX["curb"]], u_width=2.0, v_repeats=1.0)
        add_box(bm, (sx_c * 3.82, sy_c * 3.82, -0.264), (1.10, 1.10, 0.698),
                mat_idx=IDX["asphalt"], rot_euler=(0, 0, math.pi * 0.25))

    # Delete vertical end-cap faces at +/-10.0m so snapped road tiles join with ZERO hairline seam!
    bm.faces.ensure_lookup_table()
    end_faces = []
    for f in bm.faces:
        c = f.calc_center_median()
        n = f.normal
        if (abs(abs(c.y) - 10.0) < 0.02 and abs(n.y) > 0.9) or (abs(abs(c.x) - 10.0) < 0.02 and abs(n.x) > 0.9):
            end_faces.append(f)
    if end_faces:
        bmesh.ops.delete(bm, geom=end_faces, context='FACES')

    add_cylinder(bm, (0.0, 0.0, 0.094), 0.52, 0.52, 0.016, segments=18, mat_idx=IDX["steel_galv"])
    add_cylinder(bm, (0.0, 0.0, 0.098), 0.42, 0.42, 0.014, segments=18, mat_idx=IDX["steel_dark"])
    finalize_mesh_obj(f"Road_Asphalt_Junction_{kind}", bm, mats, parent=root, uv_scale=0.15)
    return root


def _add_dirt_culvert(bm, y_pos, conc_idx, dark_idx, galv_idx):
    """Add a realistic recessed corrugated culvert pipe with angled concrete headwalls & dark bore."""
    for sgn in (-1, 1):
        # Sloped concrete wing-wall headwall
        add_box(bm, (sgn * 2.55, y_pos, -0.06), (0.20, 1.35, 0.52), mat_idx=conc_idx)
        for wy in (-0.65, 0.65):
            add_box(bm, (sgn * 2.82, y_pos + wy, -0.14), (0.52, 0.16, 0.38),
                    mat_idx=conc_idx, rot_euler=(0, 0, sgn * (0.35 if wy > 0 else -0.35)))
        # Corrugated galvanized steel culvert pipe lip + dark hollow bore interior!
        add_cylinder(bm, (sgn * 2.56, y_pos, -0.16), 0.24, 0.24, 0.36, segments=16,
                     mat_idx=galv_idx, rot_euler=(0, math.pi * 0.5, 0))
        add_cylinder(bm, (sgn * 2.75, y_pos, -0.16), 0.19, 0.19, 0.04, segments=14,
                     mat_idx=dark_idx, rot_euler=(0, math.pi * 0.5, 0))


def build_dirt_straight(parent_loc=(0, 0, 0)):
    mats, IDX = _get_road_mats()
    root = create_empty("road_dirt_straight_20m_Root", location=parent_loc)
    bm = bmesh.new()
    # Exact -10.000..+10.000 boundaries (ZERO overlap Z-fighting!) + exact integer V repeats (3.0)!
    frames = [((0.0, -10.0 + i * 2.5, 0.0), (1.0, 0.0, 0.0), (0.0, 0.0, 1.0)) for i in range(9)]
    _extrude_profile_strip(bm, frames, DIRT_PROFILE, _dirt_mat_indices(IDX), u_width=5.0, v_repeats=3.0)

    _add_dirt_culvert(bm, 0.0, IDX["concrete"], IDX["steel_dark"], IDX["steel_galv"])
    # Organic smooth roadside boulders & weathered timber marker posts with dirt mounds
    rng = np.random.default_rng(77)
    for ry in (-7.2, -3.5, 3.6, 7.6):
        side = -1 if ry < 0 else 1
        add_sphere(bm, (side * 2.28, ry, 0.04), radius=rng.uniform(0.18, 0.30), u_seg=10, v_seg=8,
                   mat_idx=IDX["gravel"], scale=(1.2, 0.9, 0.58))
    for sy in (-6.0, 6.0):
        add_cylinder(bm, (2.35, sy, 0.03), 0.26, 0.12, 0.10, segments=10, mat_idx=IDX["dirt"])
        add_cylinder(bm, (2.35, sy, 0.44), 0.07, 0.06, 0.88, segments=10, mat_idx=IDX["wood_post"])
        add_cylinder(bm, (2.35, sy, 0.78), 0.065, 0.065, 0.14, segments=10, mat_idx=IDX["paint_white"])

    finalize_mesh_obj("Road_Dirt_Straight", bm, mats, parent=root, custom_uv=True)
    create_empty("Snap_Start", (0, -10.0, 0), parent=root)
    create_empty("Snap_End", (0, 10.0, 0), parent=root)
    return root


def build_dirt_curve_90(parent_loc=(0, 0, 0)):
    mats, IDX = _get_road_mats()
    root = create_empty("road_dirt_curve_90_Root", location=parent_loc)
    bm = bmesh.new()
    R = 12.0
    n_steps = 18
    frames = []
    for i in range(n_steps + 1):
        ang = (math.pi * 0.5) * (i / n_steps)
        px = R - R * math.cos(ang)
        py = R * math.sin(ang)
        right = (math.cos(ang), -math.sin(ang), 0.0)
        frames.append(((px, py, 0.0), right, (0.0, 0.0, 1.0)))
    _extrude_profile_strip(bm, frames, DIRT_PROFILE, _dirt_mat_indices(IDX), u_width=5.0, v_repeats=3.0)

    for i in range(0, n_steps + 1, 3):
        ang = (math.pi * 0.5) * (i / n_steps)
        rp = R + 2.42
        px = R - rp * math.cos(ang)
        py = rp * math.sin(ang)
        add_cylinder(bm, (px, py, 0.03), 0.24, 0.12, 0.10, segments=10, mat_idx=IDX["dirt"])
        add_cylinder(bm, (px, py, 0.44), 0.07, 0.06, 0.88, segments=10, mat_idx=IDX["wood_post"])
        add_cylinder(bm, (px, py, 0.80), 0.065, 0.065, 0.14, segments=10, mat_idx=IDX["safety_red"])
    finalize_mesh_obj("Road_Dirt_Curve_90", bm, mats, parent=root, custom_uv=True)
    create_empty("Snap_Start", (0, 0, 0), parent=root)
    create_empty("Snap_End", (R, R, 0), parent=root)
    return root


def build_dirt_junction_t(parent_loc=(0, 0, 0)):
    mats, IDX = _get_road_mats()
    root = create_empty("road_dirt_junction_t_Root", location=parent_loc)
    bm = bmesh.new()
    # Strictly NON-OVERLAPPING slabs (zero pitch-black coplanar Z-fighting!)
    # Main 16m dirt bed along Y (X in -2.5..+2.5)
    add_box(bm, (0.0, 0.0, -0.26), (5.0, 16.0, 0.60), mat_idx=IDX["dirt"])
    # East branch starting cleanly at X = +2.501..+8.00 (ZERO overlap with main bed!)
    add_box(bm, (5.255, 0.0, -0.26), (5.50, 5.0, 0.60), mat_idx=IDX["dirt"])
    # Smoothly blended corner gravel/earth fillets & timber guide posts
    for py in (-2.75, 2.75):
        add_sphere(bm, (2.85, py, 0.02), radius=0.42, u_seg=10, v_seg=8, mat_idx=IDX["gravel"], scale=(1.2, 1.2, 0.35))
        add_cylinder(bm, (2.85, py, 0.44), 0.07, 0.06, 0.88, segments=10, mat_idx=IDX["wood_post"])
        add_cylinder(bm, (2.85, py, 0.80), 0.065, 0.065, 0.14, segments=10, mat_idx=IDX["paint_white"])
    add_cylinder(bm, (-2.65, 0.0, 0.44), 0.07, 0.06, 0.88, segments=10, mat_idx=IDX["wood_post"])
    add_cylinder(bm, (-2.65, 0.0, 0.80), 0.065, 0.065, 0.14, segments=10, mat_idx=IDX["paint_white"])
    finalize_mesh_obj("Road_Dirt_Junction_T", bm, mats, parent=root, uv_scale=0.20)
    return root


def build_asphalt_to_dirt_transition(parent_loc=(0, 0, 0)):
    mats, IDX = _get_road_mats()
    root = create_empty("road_asphalt_to_dirt_transition_Root", location=parent_loc)
    bm = bmesh.new()
    frames_a = [((0.0, -6.0 + i * 2.0, 0.0), (1.0, 0.0, 0.0), (0.0, 0.0, 1.0)) for i in range(4)]
    _extrude_profile_strip(bm, frames_a, ASPH_PROFILE, _asph_mat_indices(IDX), u_width=9.0, v_repeats=1.0)
    add_box(bm, (0.0, 0.15, -0.23), (7.6, 0.85, 0.66), mat_idx=IDX["concrete"])
    frames_d = [((0.0, 0.20 + i * 1.9333333, 0.0), (1.0, 0.0, 0.0), (0.0, 0.0, 1.0)) for i in range(4)]
    _extrude_profile_strip(bm, frames_d, DIRT_PROFILE, _dirt_mat_indices(IDX), u_width=5.0, v_repeats=1.0)
    for sx in (-3.6, 3.6):
        add_cylinder(bm, (sx, 0.15, 0.52), 0.09, 0.09, 1.04, segments=12, mat_idx=IDX["paint_yellow"])
        add_cylinder(bm, (sx, 0.15, 0.85), 0.094, 0.094, 0.16, segments=12, mat_idx=IDX["safety_red"])
    finalize_mesh_obj("Road_Asphalt_To_Dirt_Transition", bm, mats, parent=root, custom_uv=True)
    create_empty("Snap_Asphalt", (0, -6.0, 0), parent=root)
    create_empty("Snap_Dirt", (0, 6.0, 0), parent=root)
    return root


def main():
    builders = [
        (build_asphalt_straight, os.path.join(ASPH_DIR, "road_asphalt_straight_20m.gltf")),
        (build_asphalt_curve_90, os.path.join(ASPH_DIR, "road_asphalt_curve_90.gltf")),
        (lambda: build_asphalt_junction("T"), os.path.join(ASPH_DIR, "road_asphalt_junction_t.gltf")),
        (lambda: build_asphalt_junction("X"), os.path.join(ASPH_DIR, "road_asphalt_junction_x.gltf")),
        (build_dirt_straight, os.path.join(DIRT_DIR, "road_dirt_straight_20m.gltf")),
        (build_dirt_curve_90, os.path.join(DIRT_DIR, "road_dirt_curve_90.gltf")),
        (build_dirt_junction_t, os.path.join(DIRT_DIR, "road_dirt_junction_t.gltf")),
        (build_asphalt_to_dirt_transition, os.path.join(DIRT_DIR, "road_asphalt_to_dirt_transition.gltf")),
    ]
    for fn, path in builders:
        clear_scene()
        root = fn()
        export_gltf(root, path)

    clear_scene()
    setup_studio_render(samples=48)
    build_asphalt_straight(parent_loc=(0, -20, 0))
    build_asphalt_junction("X", parent_loc=(0, 0, 0))
    build_asphalt_curve_90(parent_loc=(0, 10, 0))
    render_camera("Cam_Asph", (28, -28, 17), (4, 2, 0.5), lens=38.0,
                  out_png=os.path.join(ARTIFACT_DIR, "util_roads_1_asphalt_kit.png"))

    clear_scene()
    setup_studio_render(samples=48)
    build_asphalt_to_dirt_transition(parent_loc=(0, -16, 0))
    build_dirt_straight(parent_loc=(0, 0, 0))
    build_dirt_curve_90(parent_loc=(0, 10, 0))
    build_dirt_junction_t(parent_loc=(13, -4, 0))
    render_camera("Cam_Dirt", (22, -24, 13), (3, 1, 0.3), lens=40.0,
                  out_png=os.path.join(ARTIFACT_DIR, "util_roads_2_dirt_transition.png"))


if __name__ == "__main__":
    main()
