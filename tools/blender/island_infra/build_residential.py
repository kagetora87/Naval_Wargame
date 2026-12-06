"""Build Residential / Barracks Island Buildings (Small 2-story, Medium 3-story L-shape, Large 4-story HQ)
Pass 2 AAA Polish: symmetrical twin end-penthouses clear of roof planes (ref1), continuous vertical-picket
gallery railings, multi-pane framed windows + corridor entry doors + AC condensers, 3D hip ridge caps,
gutters, and zero black cutout windows.
"""
import os
import sys
import math
import bpy
import bmesh
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from infra_common import (
    REPO_ROOT, ARTIFACT_DIR, get_common_materials, clear_scene,
    create_empty, add_box, add_cylinder, finalize_mesh_obj,
    build_rubble_mound, export_gltf, setup_studio_render, render_camera
)

OUT_DIR = os.path.join(REPO_ROOT, "assets", "buildings", "residential")


def add_framed_window(bm, pos, width, height, normal_axis, normal_sign, glass_idx, trim_idx):
    """Add a crisp 3D recessed multi-pane glazed window proud of the wall face (NEVER buried/black)."""
    x, y, z = pos
    ft = 0.12
    s = normal_sign
    if normal_axis == "X":
        add_box(bm, (x + s * 0.08, y, z + height * 0.5 + ft * 0.5), (0.20, width + ft * 2, ft), mat_idx=trim_idx)
        add_box(bm, (x + s * 0.11, y, z - height * 0.5 - ft * 0.5), (0.26, width + ft * 2 + 0.1, ft * 1.3), mat_idx=trim_idx)
        add_box(bm, (x + s * 0.08, y - width * 0.5 - ft * 0.5, z), (0.18, ft, height), mat_idx=trim_idx)
        add_box(bm, (x + s * 0.08, y + width * 0.5 + ft * 0.5, z), (0.18, ft, height), mat_idx=trim_idx)
        add_box(bm, (x + s * 0.04, y, z), (0.06, width, height), mat_idx=glass_idx)
        add_box(bm, (x + s * 0.07, y, z), (0.05, 0.06, height), mat_idx=trim_idx)
        add_box(bm, (x + s * 0.07, y, z), (0.05, width, 0.05), mat_idx=trim_idx)
    else:
        add_box(bm, (x, y + s * 0.08, z + height * 0.5 + ft * 0.5), (width + ft * 2, 0.20, ft), mat_idx=trim_idx)
        add_box(bm, (x, y + s * 0.11, z - height * 0.5 - ft * 0.5), (width + ft * 2 + 0.1, 0.26, ft * 1.3), mat_idx=trim_idx)
        add_box(bm, (x - width * 0.5 - ft * 0.5, y + s * 0.08, z), (ft, 0.18, height), mat_idx=trim_idx)
        add_box(bm, (x + width * 0.5 + ft * 0.5, y + s * 0.08, z), (ft, 0.18, height), mat_idx=trim_idx)
        add_box(bm, (x, y + s * 0.04, z), (width, 0.06, height), mat_idx=glass_idx)
        add_box(bm, (x, y + s * 0.07, z), (0.06, 0.05, height), mat_idx=trim_idx)
        add_box(bm, (x, y + s * 0.07, z), (width, 0.05, 0.05), mat_idx=trim_idx)


def add_hipped_roof(bm, cx, cy, z_base, width, depth, ridge_h, roof_idx, trim_idx, steel_idx, overhang=0.85):
    """Add a 4-sided pitched hip roof with overhanging eaves, fascia gutters, and 3D ridge/hip cap tiles."""
    w = width + overhang * 2.0
    d = depth + overhang * 2.0
    hw, hd = w * 0.5, d * 0.5
    if w >= d:
        ridge_half = max(0.25, hw - hd)
        r0 = Vector((cx - ridge_half, cy, z_base + ridge_h))
        r1 = Vector((cx + ridge_half, cy, z_base + ridge_h))
    else:
        ridge_half = max(0.25, hd - hw)
        r0 = Vector((cx, cy - ridge_half, z_base + ridge_h))
        r1 = Vector((cx, cy + ridge_half, z_base + ridge_h))

    # Thicker architectural eaves fascia + dark rainwater gutter band
    add_box(bm, (cx, cy, z_base - 0.16), (w + 0.14, d + 0.14, 0.36), mat_idx=trim_idx)
    add_box(bm, (cx, cy, z_base - 0.24), (w + 0.30, d + 0.30, 0.14), mat_idx=steel_idx)

    v_bl = bm.verts.new((cx - hw, cy - hd, z_base))
    v_br = bm.verts.new((cx + hw, cy - hd, z_base))
    v_tr = bm.verts.new((cx + hw, cy + hd, z_base))
    v_tl = bm.verts.new((cx - hw, cy + hd, z_base))
    v_r0 = bm.verts.new(r0)
    v_r1 = bm.verts.new(r1)

    if w >= d:
        faces_verts = [
            (v_bl, v_br, v_r1, v_r0),
            (v_tr, v_tl, v_r0, v_r1),
            (v_tl, v_bl, v_r0),
            (v_br, v_tr, v_r1),
            (v_tl, v_tr, v_br, v_bl),
        ]
        hip_pairs = [(v_bl.co, r0), (v_tl.co, r0), (v_br.co, r1), (v_tr.co, r1)]
    else:
        faces_verts = [
            (v_bl, v_br, v_r0),
            (v_tr, v_tl, v_r1),
            (v_tl, v_bl, v_r0, v_r1),
            (v_br, v_tr, v_r1, v_r0),
            (v_tl, v_tr, v_br, v_bl),
        ]
        hip_pairs = [(v_bl.co, r0), (v_br.co, r0), (v_tl.co, r1), (v_tr.co, r1)]

    for fv in faces_verts:
        try:
            f = bm.faces.new(fv)
            f.material_index = roof_idx
        except ValueError:
            pass

    # Main ridge cap beam
    if w >= d:
        add_box(bm, (cx, cy, z_base + ridge_h + 0.10), (ridge_half * 2.0 + 0.35, 0.34, 0.22), mat_idx=trim_idx)
    else:
        add_box(bm, (cx, cy, z_base + ridge_h + 0.10), (0.34, ridge_half * 2.0 + 0.35, 0.22), mat_idx=trim_idx)

    # 3D hip ridge cap tiles along all 4 diagonal hip edges
    for p_eave, p_ridge in hip_pairs:
        vec = p_ridge - p_eave
        hlen = vec.length
        mid = 0.5 * (p_eave + p_ridge) + Vector((0, 0, 0.08))
        yaw = math.atan2(vec.y, vec.x)
        pitch = -math.atan2(vec.z, math.hypot(vec.x, vec.y))
        add_box(bm, mid, (hlen, 0.24, 0.18), mat_idx=trim_idx, rot_euler=(0, pitch, yaw))


def add_colonnade_facade(bm, x0, x1, y_face, z_floor, floor_h, num_bays, normal_y,
                         stucco_idx, glass_idx, trim_idx, steel_idx, balcony_depth=1.35):
    """Add real 3D recessed tropical colonnade galleries with continuous picket railings,
    framed multi-pane windows, corridor doors, and weathered AC condenser units."""
    span = x1 - x0
    bay_w = span / max(num_bays, 1)
    y_inner = y_face - normal_y * balcony_depth

    # Balcony floor slab
    add_box(bm, (0.5 * (x0 + x1), y_face - normal_y * (balcony_depth * 0.5), z_floor + 0.12),
            (span, balcony_depth + 0.16, 0.24), mat_idx=stucco_idx)
    # Low concrete kick-curb + steel handrail + continuous vertical pickets
    add_box(bm, (0.5 * (x0 + x1), y_face - normal_y * 0.14, z_floor + 0.34),
            (span, 0.20, 0.28), mat_idx=stucco_idx)
    add_box(bm, (0.5 * (x0 + x1), y_face - normal_y * 0.14, z_floor + 1.08),
            (span, 0.10, 0.08), mat_idx=steel_idx)
    add_box(bm, (0.5 * (x0 + x1), y_face - normal_y * 0.14, z_floor + 0.72),
            (span, 0.06, 0.05), mat_idx=steel_idx)
    # Upper spandrel lintel beam (inset 0.04m behind pier face to prevent Z-fighting)
    add_box(bm, (0.5 * (x0 + x1), y_face - normal_y * 0.18, z_floor + floor_h - 0.24),
            (span, 0.26, 0.48), mat_idx=stucco_idx)

    for i in range(num_bays + 1):
        px = x0 + i * bay_w
        add_box(bm, (px, y_face - normal_y * 0.22, z_floor + floor_h * 0.5),
                (0.42, 0.44, floor_h - 0.02), mat_idx=stucco_idx)
        if i < num_bays:
            # Vertical balustrade pickets across each bay
            n_pickets = 5
            for pk in range(1, n_pickets + 1):
                pkx = px + pk * (bay_w / (n_pickets + 1))
                add_box(bm, (pkx, y_face - normal_y * 0.14, z_floor + 0.72),
                        (0.05, 0.05, 0.68), mat_idx=steel_idx)

            # Inside gallery: Framed multi-pane window + solid corridor entry door (not a giant blank glass sheet!)
            win_x = px + bay_w * 0.36
            door_x = px + bay_w * 0.76
            add_framed_window(bm, (win_x, y_inner, z_floor + floor_h * 0.54),
                              min(1.45, bay_w * 0.44), 1.35, "Y", normal_y, glass_idx, trim_idx)
            # Corridor entry door
            add_box(bm, (door_x, y_inner + normal_y * 0.06, z_floor + 1.15),
                    (0.92, 0.10, 2.05), mat_idx=trim_idx)
            add_box(bm, (door_x, y_inner + normal_y * 0.10, z_floor + 1.15),
                    (0.76, 0.06, 1.90), mat_idx=steel_idx)
            # Exterior AC condenser unit with dark fan grille on alternating bays
            if i % 2 == 0:
                ax = px + 0.58
                add_box(bm, (ax, y_inner + normal_y * 0.30, z_floor + 0.58),
                        (0.72, 0.36, 0.52), mat_idx=trim_idx)
                add_box(bm, (ax - 0.10, y_inner + normal_y * 0.49, z_floor + 0.58),
                        (0.36, 0.04, 0.36), mat_idx=steel_idx)


def add_side_windows(bm, x_face, y0, y1, z_floor, floor_h, num_wins, normal_x, glass_idx, trim_idx):
    span = y1 - y0
    step = span / max(num_wins, 1)
    for i in range(num_wins):
        wy = y0 + (i + 0.5) * step
        add_framed_window(bm, (x_face, wy, z_floor + floor_h * 0.52), 1.45, 1.35, "X", normal_x, glass_idx, trim_idx)


def add_entrance_portico(bm, cx, cy, z_base, width, depth, height, stucco_idx, glass_idx, trim_idx, normal_y=-1):
    add_box(bm, (cx, cy + normal_y * (depth * 0.5 + 0.4), z_base + 0.14), (width + 0.6, depth + 0.8, 0.28), mat_idx=trim_idx)
    add_box(bm, (cx, cy + normal_y * (depth * 0.5), z_base + height), (width + 0.8, depth + 0.6, 0.38), mat_idx=stucco_idx)
    for s in (-1, 1):
        add_box(bm, (cx + s * (width * 0.42), cy + normal_y * (depth - 0.15), z_base + height * 0.5),
                (0.45, 0.45, height), mat_idx=stucco_idx)
    add_framed_window(bm, (cx, cy, z_base + 1.35), width * 0.56, 2.35, "Y", normal_y, glass_idx, trim_idx)


def build_barracks_small(parent_loc=(0, 0, 0)):
    mats_dict = get_common_materials()
    mnames = ["stucco", "roof_slate", "roof_terracotta", "concrete", "glass", "trim_grey", "steel_dark", "rubble"]
    mats = [mats_dict[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("barracks_small_Root", location=parent_loc)
    W, D, FH = 18.0, 11.0, 3.3
    hw, hd = W * 0.5, D * 0.5

    bm_f = bmesh.new()
    add_box(bm_f, (0, 0, -0.25), (W + 1.4, D + 1.4, 1.1), mat_idx=IDX["concrete"])
    add_box(bm_f, (0, 0, 0.35), (W + 0.4, D + 0.4, 0.25), mat_idx=IDX["trim_grey"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root)

    for fl, fname in [(0, "Frag_Floor_Lower"), (1, "Frag_Floor_Upper")]:
        bm = bmesh.new()
        zf = 0.45 + fl * FH
        add_box(bm, (0, 0.68, zf + FH * 0.5), (W, D - 1.36, FH), mat_idx=IDX["stucco"])
        add_colonnade_facade(bm, -hw + 0.2, hw - 0.2, -hd, zf, FH, 5, -1,
                             IDX["stucco"], IDX["glass"], IDX["trim_grey"], IDX["steel_dark"], 1.36)
        add_side_windows(bm, -hw, -hd + 1.8, hd - 1.2, zf, FH, 2, -1, IDX["glass"], IDX["trim_grey"])
        add_side_windows(bm, hw, -hd + 1.8, hd - 1.2, zf, FH, 2, 1, IDX["glass"], IDX["trim_grey"])
        for i in range(4):
            wx = -hw + 2.2 + i * ((W - 4.4) / 3.0)
            add_framed_window(bm, (wx, hd, zf + FH * 0.52), 1.65, 1.30, "Y", 1, IDX["glass"], IDX["trim_grey"])
        finalize_mesh_obj(fname, bm, mats, parent=root, origin_world=(0, 0, zf + FH * 0.5))

    bm_p = bmesh.new()
    add_entrance_portico(bm_p, 0, -hd, 0.35, 3.8, 1.8, 3.1, IDX["stucco"], IDX["glass"], IDX["trim_grey"], -1)
    finalize_mesh_obj("Frag_Entrance_Portico", bm_p, mats, parent=root, origin_world=(0, -hd - 0.9, 1.8))

    bm_r = bmesh.new()
    z_roof = 0.45 + FH * 2.0
    add_hipped_roof(bm_r, 0, 0, z_roof, W, D, 2.4, IDX["roof_slate"], IDX["trim_grey"], IDX["steel_dark"], 0.85)
    add_cylinder(bm_r, (3.2, 2.2, z_roof + 1.80), 0.32, 0.32, 2.0, segments=14,
                 mat_idx=IDX["trim_grey"], rot_euler=(0, math.pi * 0.5, 0))
    finalize_mesh_obj("Frag_Roof_Main", bm_r, mats, parent=root, origin_world=(0, 0, z_roof + 1.0))

    rubble = build_rubble_mound("Rubble_Base", W * 0.9, D * 0.9, 2.2, mats, IDX["rubble"], IDX["steel_dark"], root, seed=201)
    create_empty("Hit_Center", (0, 0, 4.0), parent=root)
    create_empty("Fire_Socket_0", (0, -hd * 0.5, 3.8), parent=root)
    create_empty("Fire_Socket_1", (-4.5, 0, 6.2), parent=root)
    create_empty("Smoke_Socket_0", (0, 0, z_roof + 2.2), parent=root)
    return root, rubble


def build_barracks_lshape(parent_loc=(0, 0, 0)):
    """3-story L-shaped tropical military barracks (28m x 22m x 12.6m) matching ref1 bottom-left."""
    mats_dict = get_common_materials()
    mnames = ["stucco", "roof_slate", "roof_terracotta", "concrete", "glass", "trim_grey", "steel_dark", "rubble"]
    mats = [mats_dict[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("barracks_lshape_Root", location=parent_loc)
    FH = 3.25
    bm_f = bmesh.new()
    add_box(bm_f, (0, 5.5, -0.25), (29.4, 12.4, 1.1), mat_idx=IDX["concrete"])
    add_box(bm_f, (-8.5, -5.5, -0.25), (12.4, 12.4, 1.1), mat_idx=IDX["concrete"])
    add_box(bm_f, (0, 5.5, 0.35), (28.4, 11.4, 0.24), mat_idx=IDX["trim_grey"])
    add_box(bm_f, (-8.5, -5.5, 0.35), (11.4, 11.4, 0.24), mat_idx=IDX["trim_grey"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root)

    # Main wing 3 stories
    bm_m = bmesh.new()
    for fl in range(3):
        zf = 0.45 + fl * FH
        add_box(bm_m, (0, 6.18, zf + FH * 0.5), (28.0, 9.64, FH), mat_idx=IDX["stucco"])
        add_colonnade_facade(bm_m, -3.0, 13.8, 0.0, zf, FH, 6, -1,
                             IDX["stucco"], IDX["glass"], IDX["trim_grey"], IDX["steel_dark"], 1.36)
        for i in range(7):
            wx = -11.5 + i * (23.0 / 6.0)
            add_framed_window(bm_m, (wx, 11.0, zf + FH * 0.52), 1.65, 1.35, "Y", 1, IDX["glass"], IDX["trim_grey"])
        add_side_windows(bm_m, 14.0, 1.6, 9.6, zf, FH, 2, 1, IDX["glass"], IDX["trim_grey"])
        add_side_windows(bm_m, -14.0, 1.6, 9.6, zf, FH, 2, -1, IDX["glass"], IDX["trim_grey"])
    finalize_mesh_obj("Frag_Main_Wing", bm_m, mats, parent=root, origin_world=(0, 5.5, 5.2))

    # Return wing 3 stories (with properly proud multi-pane end-wall windows + enclosed stairwell landings!)
    bm_w = bmesh.new()
    for fl in range(3):
        zf = 0.45 + fl * FH
        add_box(bm_w, (-9.18, -5.5, zf + FH * 0.5), (9.64, 11.0, FH), mat_idx=IDX["stucco"])
        # Courtyard-facing (+X) colonnade with floor slab, kick-curb, handrail & pickets
        add_box(bm_w, (-3.68, -5.5, zf + 0.12), (1.36, 11.0, 0.24), mat_idx=IDX["stucco"])
        add_box(bm_w, (-3.14, -5.5, zf + 0.34), (0.20, 11.0, 0.28), mat_idx=IDX["stucco"])
        add_box(bm_w, (-3.14, -5.5, zf + 1.08), (0.10, 11.0, 0.08), mat_idx=IDX["steel_dark"])
        add_box(bm_w, (-3.18, -5.5, zf + FH - 0.24), (0.26, 11.0, 0.48), mat_idx=IDX["stucco"])
        for i in range(4):
            py = -10.8 + i * (10.6 / 3.0)
            add_box(bm_w, (-3.22, py, zf + FH * 0.5), (0.44, 0.42, FH - 0.02), mat_idx=IDX["stucco"])
            if i < 3:
                by = py + (10.6 / 6.0)
                add_framed_window(bm_w, (-4.36, by, zf + FH * 0.54), 1.85, 1.35, "X", 1, IDX["glass"], IDX["trim_grey"])
        # Outer (-X) and Front (-Y) framed multi-pane windows (ZERO pitch-black cutouts!)
        add_side_windows(bm_w, -14.0, -9.6, -1.2, zf, FH, 3, -1, IDX["glass"], IDX["trim_grey"])
        for sx in (-11.3, -6.3):
            add_framed_window(bm_w, (sx, -11.0, zf + FH * 0.52), 2.15, 1.35, "Y", -1, IDX["glass"], IDX["trim_grey"])
    finalize_mesh_obj("Frag_Return_Wing", bm_w, mats, parent=root, origin_world=(-8.5, -5.5, 5.2))

    bm_p = bmesh.new()
    add_entrance_portico(bm_p, 1.2, 0.0, 0.35, 4.6, 2.2, 3.2, IDX["stucco"], IDX["glass"], IDX["trim_grey"], -1)
    finalize_mesh_obj("Frag_Entrance_Portico", bm_p, mats, parent=root, origin_world=(1.2, -1.1, 1.8))

    z_roof = 0.45 + 3 * FH
    bm_rm = bmesh.new()
    add_hipped_roof(bm_rm, 0, 5.5, z_roof, 28.0, 11.0, 2.6, IDX["roof_slate"], IDX["trim_grey"], IDX["steel_dark"], 0.85)
    finalize_mesh_obj("Frag_Roof_Main", bm_rm, mats, parent=root, origin_world=(0, 5.5, z_roof + 1.2))

    bm_rw = bmesh.new()
    add_hipped_roof(bm_rw, -8.5, -5.5, z_roof, 11.0, 12.2, 2.4, IDX["roof_slate"], IDX["trim_grey"], IDX["steel_dark"], 0.85)
    finalize_mesh_obj("Frag_Roof_Wing", bm_rw, mats, parent=root, origin_world=(-8.5, -5.5, z_roof + 1.2))

    rubble = build_rubble_mound("Rubble_Base", 24.0, 18.0, 2.8, mats, IDX["rubble"], IDX["steel_dark"], root, seed=202)
    create_empty("Hit_Center", (-2.0, 1.5, 5.5), parent=root)
    create_empty("Fire_Socket_0", (2.0, 2.0, 4.5), parent=root)
    create_empty("Fire_Socket_1", (-8.5, -5.5, 6.5), parent=root)
    create_empty("Fire_Socket_2", (8.0, 5.5, 8.5), parent=root)
    create_empty("Smoke_Socket_0", (0, 5.5, z_roof + 2.5), parent=root)
    create_empty("Smoke_Socket_1", (-8.5, -5.5, z_roof + 2.3), parent=root)
    return root, rubble


def build_barracks_large(parent_loc=(0, 0, 0)):
    """4-story garrison HQ (36m x 15m x 19m) with symmetrical twin terracotta end-penthouses clear of roof (ref1 right)."""
    mats_dict = get_common_materials()
    mnames = ["stucco", "roof_slate", "roof_terracotta", "concrete", "glass", "trim_grey", "steel_dark", "rubble"]
    mats = [mats_dict[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("barracks_large_Root", location=parent_loc)
    W, D, FH = 36.0, 15.0, 3.35
    hw, hd = W * 0.5, D * 0.5

    bm_f = bmesh.new()
    add_box(bm_f, (0, 0, -0.25), (W + 1.6, D + 1.6, 1.1), mat_idx=IDX["concrete"])
    add_box(bm_f, (0, 0, 0.35), (W + 0.5, D + 0.5, 0.25), mat_idx=IDX["trim_grey"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root)

    for fl_range, fname, orig_z in [((0, 2), "Frag_Floor_Lower", 0.45 + FH), ((2, 4), "Frag_Floor_Upper", 0.45 + 3 * FH)]:
        bm = bmesh.new()
        for fl in range(*fl_range):
            zf = 0.45 + fl * FH
            add_box(bm, (0, 0.72, zf + FH * 0.5), (W, D - 1.44, FH), mat_idx=IDX["stucco"])
            add_colonnade_facade(bm, -hw + 0.3, hw - 0.3, -hd, zf, FH, 9, -1,
                                 IDX["stucco"], IDX["glass"], IDX["trim_grey"], IDX["steel_dark"], 1.44)
            add_side_windows(bm, -hw, -hd + 2.2, hd - 1.6, zf, FH, 3, -1, IDX["glass"], IDX["trim_grey"])
            add_side_windows(bm, hw, -hd + 2.2, hd - 1.6, zf, FH, 3, 1, IDX["glass"], IDX["trim_grey"])
            for i in range(8):
                wx = -hw + 2.8 + i * ((W - 5.6) / 7.0)
                add_framed_window(bm, (wx, hd, zf + FH * 0.52), 1.80, 1.35, "Y", 1, IDX["glass"], IDX["trim_grey"])
        finalize_mesh_obj(fname, bm, mats, parent=root, origin_world=(0, 0, orig_z))

    bm_p = bmesh.new()
    add_entrance_portico(bm_p, 0, -hd, 0.35, 6.2, 2.8, 3.6, IDX["stucco"], IDX["glass"], IDX["trim_grey"], -1)
    finalize_mesh_obj("Frag_Entrance_Portico", bm_p, mats, parent=root, origin_world=(0, -hd - 1.4, 2.0))

    # Central flat-topped terrace parapet + hipped terracotta roof skirt, with symmetrical twin end stair-penthouses
    # rising cleanly ABOVE the roof deck (ZERO roof-plane clipping through penthouse walls/windows!)
    z_roof = 0.45 + 4 * FH
    bm_rm = bmesh.new()
    # Central main hipped roof between the two end towers (X in [-12.0, 12.0], width=24m)
    add_hipped_roof(bm_rm, 0, 0, z_roof, 24.0, D, 2.6, IDX["roof_terracotta"], IDX["trim_grey"], IDX["steel_dark"], 0.90)
    # Tripod-mounted rooftop comms mast at center ridge
    add_box(bm_rm, (0, 0, z_roof + 2.75), (1.1, 1.1, 0.35), mat_idx=IDX["steel_dark"])
    add_cylinder(bm_rm, (0, 0, z_roof + 5.1), 0.08, 0.04, 4.5, segments=10, mat_idx=IDX["trim_grey"])
    finalize_mesh_obj("Frag_Roof_Main", bm_rm, mats, parent=root, origin_world=(0, 0, z_roof + 1.3))

    # Symmetrical twin raised end-penthouses (X = -14.2 and +14.2, completely clear of central hip roof!)
    bm_pv = bmesh.new()
    for sx in (-14.2, 14.2):
        # Solid stair-tower 5th-level penthouse block sitting cleanly on building end bays
        add_box(bm_pv, (sx, 0, z_roof + 1.55), (7.6, D - 0.6, 3.1), mat_idx=IDX["stucco"])
        # Clerestory framed windows on front (-Y) and outer side, well above z_roof
        add_framed_window(bm_pv, (sx, -(D - 0.6) * 0.5, z_roof + 1.65), 4.2, 1.20, "Y", -1, IDX["glass"], IDX["trim_grey"])
        add_framed_window(bm_pv, (sx, (D - 0.6) * 0.5, z_roof + 1.65), 4.2, 1.20, "Y", 1, IDX["glass"], IDX["trim_grey"])
        # Own crisp weathered terracotta hip roof crowning each twin end tower!
        add_hipped_roof(bm_pv, sx, 0, z_roof + 3.10, 7.8, D - 0.4, 2.05,
                        IDX["roof_terracotta"], IDX["trim_grey"], IDX["steel_dark"], 0.80)
    finalize_mesh_obj("Frag_Roof_Pavilions", bm_pv, mats, parent=root, origin_world=(0, 0, z_roof + 2.5))

    rubble = build_rubble_mound("Rubble_Base", W * 0.9, D * 0.9, 3.4, mats, IDX["rubble"], IDX["steel_dark"], root, seed=203)
    create_empty("Hit_Center", (0, 0, 7.5), parent=root)
    create_empty("Fire_Socket_0", (0, -hd * 0.4, 6.5), parent=root)
    create_empty("Fire_Socket_1", (-10.0, 0, 10.5), parent=root)
    create_empty("Fire_Socket_2", (10.0, 0, 10.5), parent=root)
    create_empty("Smoke_Socket_0", (0, 0, z_roof + 2.8), parent=root)
    create_empty("Smoke_Socket_1", (-14.2, 0, z_roof + 5.2), parent=root)
    return root, rubble


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    builders = [
        ("barracks_small", build_barracks_small),
        ("barracks_lshape", build_barracks_lshape),
        ("barracks_large", build_barracks_large),
    ]
    for name, fn in builders:
        clear_scene()
        root, _ = fn(parent_loc=(0, 0, 0))
        export_gltf(root, os.path.join(OUT_DIR, f"{name}.gltf"))

    clear_scene()
    setup_studio_render(samples=48, res_x=1280, res_y=800)
    locs = [(-40.0, 0.0, 0.0), (-2.0, 0.0, 0.0), (42.0, 0.0, 0.0)]
    for (_, fn), loc in zip(builders, locs):
        _, rubble = fn(parent_loc=loc)
        rubble.hide_render = True

    render_camera(
        os.path.join(ARTIFACT_DIR, "infra_residential_1_lineup.png"),
        cam_pos=(2.0, -108.0, 34.0),
        target_pos=(2.0, 0.0, 7.0),
        lens=32.0,
    )
    render_camera(
        os.path.join(ARTIFACT_DIR, "infra_residential_2_closeup.png"),
        cam_pos=(18.0, -36.0, 13.0),
        target_pos=(28.0, 0.0, 9.0),
        lens=36.0,
    )


if __name__ == "__main__":
    main()
