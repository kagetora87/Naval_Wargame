"""Build Aircraft Hangars (Small 1-craft, Medium 2-craft, Large 3-craft + Glazed ATC Annex Tower)
Pass 2 AAA Polish: anchored outrigger door tracks & end-columns, ribbed cream/grey steel doors (ref3),
real recessed multi-pane industrial windows, exposed Warren steel roof trusses + high-bay lamp housings,
flashed roof vent curbs, and full destructibility.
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

OUT_DIR = os.path.join(REPO_ROOT, "assets", "buildings", "hangars")


def add_gable_prism(bm, y_center, width, thickness, z_eave, z_ridge, mat_idx):
    """Add a clean, watertight 6-vertex triangular gable wall prism."""
    hw = width * 0.5
    ht = thickness * 0.5
    v_fl = bm.verts.new((-hw, y_center - ht, z_eave))
    v_fr = bm.verts.new((hw, y_center - ht, z_eave))
    v_ft = bm.verts.new((0.0, y_center - ht, z_ridge))
    v_bl = bm.verts.new((-hw, y_center + ht, z_eave))
    v_br = bm.verts.new((hw, y_center + ht, z_eave))
    v_bt = bm.verts.new((0.0, y_center + ht, z_ridge))
    for fv in [
        (v_fl, v_fr, v_ft),
        (v_br, v_bl, v_bt),
        (v_fl, v_ft, v_bt, v_bl),
        (v_fr, v_br, v_bt, v_ft),
        (v_bl, v_br, v_fr, v_fl),
    ]:
        f = bm.faces.new(fv)
        f.material_index = mat_idx


def add_recessed_window_row(bm, x_outer, y_start, y_end, z_center, count, win_w, win_h,
                            wall_normal_sign, trim_idx, glass_idx):
    """Add real 3D framed dark-glass industrial multi-pane windows proud of the outer wall face."""
    span = y_end - y_start
    step = span / max(count, 1)
    s = wall_normal_sign
    for i in range(count):
        yc = y_start + (i + 0.5) * step
        ft = 0.14
        # Outer 3D concrete reveal surround projecting +0.18m from wall face
        add_box(bm, (x_outer + s * 0.10, yc, z_center + win_h * 0.5 + ft * 0.5),
                (0.22, win_w + ft * 2, ft), mat_idx=trim_idx)
        add_box(bm, (x_outer + s * 0.12, yc, z_center - win_h * 0.5 - ft * 0.5),
                (0.26, win_w + ft * 2 + 0.1, ft * 1.25), mat_idx=trim_idx)
        add_box(bm, (x_outer + s * 0.09, yc - win_w * 0.5 - ft * 0.5, z_center),
                (0.20, ft, win_h), mat_idx=trim_idx)
        add_box(bm, (x_outer + s * 0.09, yc + win_w * 0.5 + ft * 0.5, z_center),
                (0.20, ft, win_h), mat_idx=trim_idx)
        # Dark reflective solar glass seated cleanly INSIDE the reveal (proud of wall face so NEVER buried!)
        add_box(bm, (x_outer + s * 0.04, yc, z_center), (0.06, win_w, win_h), mat_idx=glass_idx)
        # Vertical & horizontal aluminum mullions
        add_box(bm, (x_outer + s * 0.08, yc, z_center), (0.06, 0.07, win_h), mat_idx=trim_idx)
        add_box(bm, (x_outer + s * 0.08, yc, z_center), (0.06, win_w, 0.06), mat_idx=trim_idx)


def build_hangar(variant_name, width, depth, eave_h, ridge_h, door_w, door_h,
                 num_slots, has_tower=False, parent_loc=(0, 0, 0), open_doors=False):
    """Build a complete AAA destructible aircraft hangar with anchored telescopic/outrigger sliding doors."""
    mats_dict = get_common_materials()
    mat_names = [
        "stucco", "roof_metal", "door_cream", "steel_dark", "concrete", "glass",
        "trim_grey", "hazard_yellow", "paint_white", "light_bay", "rubble", "paint_red"
    ]
    mats = [mats_dict[k] for k in mat_names]
    IDX = {k: i for i, k in enumerate(mat_names)}

    root = create_empty(f"{variant_name}_Root", location=parent_loc)
    wall_t = 0.72
    half_w = width * 0.5
    half_d = depth * 0.5
    # Telescopic pocket width: each door half is 2 nested panels when open, requiring only a compact
    # anchored outrigger pocket of (door_w * 0.28) on each side (never floating 25m into thin air!)
    outrigger_ext = max(3.5, door_w * 0.26)
    track_half_w = half_w + outrigger_ext

    # 1. Foundation_Base (extended apron including anchored door-pocket pad + interior concrete floor)
    bm_f = bmesh.new()
    apron_ext = 5.5
    slab_w = (track_half_w * 2.0) + 2.0
    add_box(bm_f, (0, -apron_ext * 0.5, -0.40), (slab_w, depth + apron_ext + 1.5, 0.80), mat_idx=IDX["concrete"])
    # Interior bay floor slab
    add_box(bm_f, (0, 0, 0.015), (width - wall_t * 1.4, depth - wall_t * 1.4, 0.03), mat_idx=IDX["concrete"])

    # Painted yellow aircraft lead-in lines, nose stop bars, and wingtip clearance lines
    slot_spacing = (door_w - 2.0) / max(num_slots, 1)
    for s in range(num_slots):
        sx = -door_w * 0.5 + 1.0 + (s + 0.5) * slot_spacing if num_slots > 1 else 0.0
        add_box(bm_f, (sx, -2.5, 0.036), (0.30, depth * 0.84, 0.01), mat_idx=IDX["hazard_yellow"])
        add_box(bm_f, (sx, depth * 0.28, 0.036), (2.6, 0.36, 0.01), mat_idx=IDX["hazard_yellow"])
        if s < num_slots - 1:
            bx = sx + slot_spacing * 0.5
            add_box(bm_f, (bx, 0.5, 0.036), (0.18, depth * 0.72, 0.01), mat_idx=IDX["paint_white"])
        create_empty(f"Park_Slot_{s}", location=(sx, 2.0, 0.03), rotation=(0, 0, math.pi), parent=root, size=2.0)

    # Full-width recessed steel bottom guide track extending under outrigger pockets!
    add_box(bm_f, (0, -half_d - 0.36, 0.04), (track_half_w * 2.0, 0.55, 0.06), mat_idx=IDX["steel_dark"])
    # Red safety boundary across hangar mouth
    add_box(bm_f, (0, -half_d - 1.5, 0.018), (door_w, 0.26, 0.01), mat_idx=IDX["paint_red"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root)

    # 2. Side Walls (Frag_Wall_L, Frag_Wall_R) with pilasters, recessed dark-glass windows, interior steel columns & cabinets
    for side, sname in [(-1, "Frag_Wall_L"), (1, "Frag_Wall_R")]:
        bm = bmesh.new()
        wx = side * (half_w - wall_t * 0.5)
        x_outer = wx + side * (wall_t * 0.5)
        x_inner = wx - side * (wall_t * 0.5)

        add_box(bm, (wx, 0, eave_h * 0.5), (wall_t, depth, eave_h), mat_idx=IDX["stucco"])
        # Lower concrete plinth kick-base
        add_box(bm, (wx + side * 0.08, 0, 0.55), (wall_t + 0.18, depth + 0.12, 1.1), mat_idx=IDX["trim_grey"])

        # Exterior structural pilasters & interior steel I-beam columns (strictly inside wall envelope!)
        n_bays = max(4, int(depth // 6))
        for b in range(n_bays + 1):
            py = -half_d + 1.8 + b * ((depth - 3.6) / n_bays)
            add_box(bm, (wx + side * 0.14, py, eave_h * 0.5), (0.32, 0.50, eave_h - 0.15), mat_idx=IDX["stucco"])
            # Interior steel I-beam column (painted light industrial grey so trusses/columns read clearly!)
            add_box(bm, (x_inner - side * 0.34, py, (eave_h - 0.9) * 0.5),
                    (0.36, 0.32, eave_h - 0.9), mat_idx=IDX["trim_grey"])
            # Interior fire-suppression red standpipe along side wall
            if b == 1 or b == n_bays - 1:
                add_cylinder(bm, (x_inner - side * 0.56, py + 0.4, (eave_h - 1.2) * 0.5),
                             0.07, 0.07, eave_h - 1.2, segments=8, mat_idx=IDX["paint_red"])

        # Interior steel electrical/tool cabinets along side wall
        for cy in (-depth * 0.22, depth * 0.18):
            add_box(bm, (x_inner - side * 0.45, cy, 1.2), (0.65, 2.2, 2.2), mat_idx=IDX["trim_grey"])
            add_box(bm, (x_inner - side * 0.78, cy, 1.2), (0.04, 1.8, 1.8), mat_idx=IDX["steel_dark"])

        # Real recessed dark-glass industrial window rows (matching ref1!)
        win_count = max(4, int(depth // 5.5))
        add_recessed_window_row(bm, x_outer, -half_d + 2.5, half_d - 2.5,
                                eave_h * 0.72, win_count, 2.3, 1.40, side, IDX["trim_grey"], IDX["glass"])
        if eave_h >= 10.2:
            add_recessed_window_row(bm, x_outer, -half_d + 2.5, half_d - 2.5,
                                    eave_h * 0.42, win_count, 2.3, 1.40, side, IDX["trim_grey"], IDX["glass"])

        # Side personnel service door + concrete stoop + awning
        dy = -half_d + 3.4
        add_box(bm, (x_outer + side * 0.06, dy, 1.25), (0.14, 1.35, 2.4), mat_idx=IDX["trim_grey"])
        add_box(bm, (x_outer + side * 0.10, dy, 1.25), (0.08, 1.15, 2.2), mat_idx=IDX["steel_dark"])
        add_box(bm, (x_outer + side * 0.14, dy, 1.65), (0.04, 0.45, 0.55), mat_idx=IDX["glass"])
        add_box(bm, (x_outer + side * 0.48, dy, 2.65), (0.95, 2.1, 0.18), mat_idx=IDX["trim_grey"])

        finalize_mesh_obj(sname, bm, mats, parent=root, origin_world=(wx, 0, eave_h * 0.5))

    # 3. Back Wall (Frag_Wall_Back) with clean gable, framed service doors, louvers, concrete stoops, and bollards
    bm_b = bmesh.new()
    by = half_d - wall_t * 0.5
    y_back_out = by + wall_t * 0.5
    add_box(bm_b, (0, by, eave_h * 0.5), (width, wall_t, eave_h), mat_idx=IDX["stucco"])
    add_gable_prism(bm_b, by, width, wall_t, eave_h, ridge_h, IDX["stucco"])

    # Framed rear double service door + concrete stoop + awning + safety bollards
    add_box(bm_b, (0, y_back_out + 0.55, 0.15), (4.2, 1.2, 0.30), mat_idx=IDX["concrete"])
    add_box(bm_b, (0, y_back_out + 0.08, 1.65), (3.4, 0.18, 3.0), mat_idx=IDX["trim_grey"])
    add_box(bm_b, (0, y_back_out + 0.13, 1.65), (3.1, 0.10, 2.75), mat_idx=IDX["steel_dark"])
    add_box(bm_b, (0, y_back_out + 0.52, 3.30), (4.0, 1.0, 0.22), mat_idx=IDX["trim_grey"])
    for bx in (-2.0, 2.0):
        add_cylinder(bm_b, (bx, y_back_out + 0.95, 0.55), 0.10, 0.10, 0.95, segments=8, mat_idx=IDX["hazard_yellow"])
    # Framed recessed rear windows with dark reflective solar glass + aluminum mullions
    for lx in (-width * 0.28, width * 0.28):
        add_box(bm_b, (lx, y_back_out + 0.10, eave_h * 0.68), (3.7, 0.24, 1.85), mat_idx=IDX["trim_grey"])
        add_box(bm_b, (lx, y_back_out + 0.20, eave_h * 0.68), (3.3, 0.06, 1.50), mat_idx=IDX["glass"])
        add_box(bm_b, (lx, y_back_out + 0.24, eave_h * 0.68), (0.08, 0.05, 1.50), mat_idx=IDX["trim_grey"])
        add_box(bm_b, (lx, y_back_out + 0.24, eave_h * 0.68), (3.3, 0.05, 0.07), mat_idx=IDX["trim_grey"])
    # Interior rear wall columns & hazard stripe so open interior rear wall has rich industrial depth
    for rx in (-width * 0.30, 0.0, width * 0.30):
        add_box(bm_b, (rx, by - wall_t * 0.5 - 0.22, (eave_h - 0.8) * 0.5), (0.36, 0.36, eave_h - 0.8), mat_idx=IDX["trim_grey"])
    add_box(bm_b, (0, by - wall_t * 0.5 - 0.04, 1.25), (width - 2.0, 0.06, 0.28), mat_idx=IDX["hazard_yellow"])
    finalize_mesh_obj("Frag_Wall_Back", bm_b, mats, parent=root, origin_world=(0, by, eave_h * 0.5))

    # 4. Front Header, Door Jamb Piers & Anchored Steel Outrigger Door Track Frame (Frag_Header_Front)
    bm_fr = bmesh.new()
    fy = -half_d + wall_t * 0.5
    jamb_w = (width - door_w) * 0.5
    for side in (-1, 1):
        jx = side * (half_w - jamb_w * 0.5)
        add_box(bm_fr, (jx, fy, eave_h * 0.5), (jamb_w, wall_t, eave_h), mat_idx=IDX["stucco"])
        add_box(bm_fr, (side * (half_w - 0.36), fy - 0.18, eave_h * 0.5), (0.76, 0.55, eave_h), mat_idx=IDX["stucco"])

    header_h = eave_h - door_h
    add_box(bm_fr, (0, fy, door_h + header_h * 0.5), (door_w + 0.4, wall_t, header_h), mat_idx=IDX["stucco"])
    add_gable_prism(bm_fr, fy, width, wall_t, eave_h, ridge_h, IDX["stucco"])

    # Heavy anchored steel overhead sliding-door box track spanning FULL outrigger width + end support columns!
    add_box(bm_fr, (0, -half_d - 0.36, door_h + 0.42), (track_half_w * 2.0 + 0.4, 1.05, 0.72), mat_idx=IDX["steel_dark"])
    add_box(bm_fr, (0, -half_d - 0.78, door_h + 0.16), (track_half_w * 2.0 + 0.4, 0.24, 0.24), mat_idx=IDX["trim_grey"])
    # Vertical steel outrigger end-columns & diagonal knee braces anchoring the door pocket solidly to the apron!
    for side in (-1, 1):
        # Skip right outrigger post if tower annex occupies that exact flank (tower supports the beam!)
        if has_tower and side == 1:
            continue
        ox = side * (track_half_w - 0.20)
        add_box(bm_fr, (ox, -half_d - 0.36, (door_h + 0.15) * 0.5), (0.42, 0.48, door_h + 0.15), mat_idx=IDX["steel_dark"])
        # Concrete pier footpad
        add_box(bm_fr, (ox, -half_d - 0.36, 0.35), (0.85, 0.90, 0.70), mat_idx=IDX["trim_grey"])
        # Diagonal brace tying outrigger top back to hangar corner
        bx = side * (half_w + outrigger_ext * 0.5)
        add_box(bm_fr, (bx, -half_d - 0.36, door_h - 1.1), (outrigger_ext * 0.9, 0.24, 0.24),
                mat_idx=IDX["steel_dark"], rot_euler=(0, side * 0.32, 0))

    # Safety yellow clearance header bar
    add_box(bm_fr, (0, -half_d - 0.02, door_h + 0.04), (door_w, 0.12, 0.22), mat_idx=IDX["hazard_yellow"])
    finalize_mesh_obj("Frag_Header_Front", bm_fr, mats, parent=root, origin_world=(0, fy, door_h + header_h * 0.5))

    # 5. Roof Halves (Frag_Roof_L, Frag_Roof_R) with crisp standing-seam metal, exposed Warren roof trusses,
    #    industrial high-bay lamp housings, overhead crane rail, and flashed square vent curbs!
    roof_slope = math.atan2(ridge_h - eave_h, half_w)
    rafter_len = math.hypot(half_w + 0.90, ridge_h - eave_h)
    n_trusses = max(5, int(depth // 5.5))

    for side, rname in [(-1, "Frag_Roof_L"), (1, "Frag_Roof_R")]:
        bm_r = bmesh.new()
        cx = side * (half_w * 0.5 + 0.15)
        cz = 0.5 * (eave_h + ridge_h) + 0.25
        add_box(bm_r, (cx, 0, cz), (rafter_len, depth + 1.4, 0.34),
                mat_idx=IDX["roof_metal"], rot_euler=(0, side * roof_slope, 0))
        # Eave fascia & rainwater gutter
        add_box(bm_r, (side * (half_w + 0.68), 0, eave_h + 0.02), (0.28, depth + 1.5, 0.55), mat_idx=IDX["trim_grey"])
        add_box(bm_r, (side * (half_w + 0.88), 0, eave_h - 0.15), (0.22, depth + 1.5, 0.22), mat_idx=IDX["steel_dark"])
        # Ridge cap flashing (solid closed cap across peak — zero hole!)
        add_box(bm_r, (side * 0.28, 0, ridge_h + 0.44), (0.64, depth + 1.50, 0.30), mat_idx=IDX["trim_grey"])

        # Heavy exposed interior Warren steel roof trusses (light industrial grey so clearly legible!)
        truss_z = door_h - 0.15
        for t in range(1, n_trusses):
            ty = -half_d + t * (depth / n_trusses)
            add_box(bm_r, (side * (half_w * 0.5 - 0.35), ty, truss_z),
                    (half_w - 0.7, 0.32, 0.34), mat_idx=IDX["trim_grey"])
            add_box(bm_r, (side * (half_w * 0.5 - 0.35), ty, 0.5 * (eave_h + ridge_h) - 0.25),
                    (rafter_len - 1.2, 0.26, 0.26), mat_idx=IDX["trim_grey"], rot_euler=(0, side * roof_slope, 0))
            for frac in (0.20, 0.45, 0.70, 0.90):
                vx = side * (half_w * frac)
                top_z = ridge_h - (ridge_h - eave_h) * frac - 0.25
                vh = max(0.5, top_z - truss_z)
                add_box(bm_r, (vx, ty, truss_z + vh * 0.5), (0.20, 0.20, vh), mat_idx=IDX["trim_grey"])
            for lfrac in (0.30, 0.72):
                lx = side * (half_w * lfrac)
                add_box(bm_r, (lx, ty, truss_z - 0.22), (1.35, 0.65, 0.16), mat_idx=IDX["steel_dark"])
                add_box(bm_r, (lx, ty, truss_z - 0.32), (1.20, 0.52, 0.08), mat_idx=IDX["light_bay"])

        # Longitudinal steel purlins & bracketed yellow overhead crane rail beam
        add_box(bm_r, (side * (half_w * 0.50), 0, truss_z + 0.15), (0.24, depth - 1.4, 0.24), mat_idx=IDX["trim_grey"])
        add_box(bm_r, (side * (half_w - 1.35), 0, truss_z - 0.42), (0.30, depth - 2.6, 0.40), mat_idx=IDX["hazard_yellow"])
        for t in range(1, n_trusses):
            ty = -half_d + t * (depth / n_trusses)
            add_box(bm_r, (side * (half_w - 0.95), ty, truss_z - 0.42), (0.85, 0.24, 0.28), mat_idx=IDX["steel_dark"])

        # Rooftop mushroom exhaust vents seated on flashed square concrete/steel curbs!
        n_vents = max(3, int(depth // 7.5))
        for v in range(n_vents):
            vy = -half_d + 3.8 + v * ((depth - 7.6) / max(n_vents - 1, 1))
            vx = side * (half_w * 0.36)
            vz = ridge_h - (ridge_h - eave_h) * 0.36 + 0.35
            # Flashed square roof curb
            add_box(bm_r, (vx, vy, vz), (1.35, 1.35, 0.55), mat_idx=IDX["trim_grey"])
            add_cylinder(bm_r, (vx, vy, vz + 0.45), 0.44, 0.44, 0.55, segments=14, mat_idx=IDX["trim_grey"])
            add_cylinder(bm_r, (vx, vy, vz + 0.85), 0.80, 0.22, 0.38, segments=14, mat_idx=IDX["steel_dark"])

        finalize_mesh_obj(rname, bm_r, mats, parent=root, origin_world=(cx, 0, cz))

    # 6. Bi-Parting 2-Leaf Telescopic Ribbed Cream/Light-Grey Industrial Hangar Doors (Door_Slide_L, Door_Slide_R)
    # Matching ref3_radome_antenna_sites.jpg ribbed off-white doors!
    leaf_w = door_w * 0.5 + 0.20
    # When open, leaves telescope cleanly into the anchored outrigger pocket!
    half_panel_w = leaf_w * 0.52
    for side, dname in [(-1, "Door_Slide_L"), (1, "Door_Slide_R")]:
        bm_d = bmesh.new()
        dy_outer = -half_d - 0.22
        dy_inner = -half_d - 0.54
        if not open_doors:
            # Closed: two panels side-by-side spanning half the door opening
            p1_x = side * (door_w * 0.125)
            p2_x = side * (door_w * 0.375)
        else:
            # Open: both panels telescoped neatly into the anchored outrigger pocket!
            pocket_cx = side * (half_w + outrigger_ext * 0.5 - 0.4)
            p1_x = pocket_cx - side * 0.55
            p2_x = pocket_cx + side * 0.35

        for px, py in [(p1_x, dy_outer), (p2_x, dy_inner)]:
            add_box(bm_d, (px, py, door_h * 0.5 + 0.06), (half_panel_w, 0.24, door_h - 0.08), mat_idx=IDX["door_cream"])
            # Top steel trolley carriage header & wheel bogie housing
            add_box(bm_d, (px, py, door_h - 0.12), (half_panel_w + 0.06, 0.32, 0.34), mat_idx=IDX["steel_dark"])
            # Vertical structural edge stiles & center stiffener
            for rx in (px - half_panel_w * 0.48, px, px + half_panel_w * 0.48):
                add_box(bm_d, (rx, py - 0.13, door_h * 0.5 + 0.06), (0.16, 0.08, door_h - 0.12), mat_idx=IDX["trim_grey"])
            # Bottom hazard yellow safety kick-plate
            add_box(bm_d, (px, py - 0.13, 0.32), (half_panel_w - 0.15, 0.06, 0.38), mat_idx=IDX["hazard_yellow"])

        # Framed inset personnel wicket door with glass vision slit on outer panel
        wx_p = p2_x + side * (half_panel_w * 0.20)
        add_box(bm_d, (wx_p, dy_inner - 0.14, 1.25), (1.15, 0.08, 2.3), mat_idx=IDX["steel_dark"])
        add_box(bm_d, (wx_p, dy_inner - 0.17, 1.25), (0.96, 0.06, 2.1), mat_idx=IDX["trim_grey"])
        add_box(bm_d, (wx_p, dy_inner - 0.19, 1.70), (0.42, 0.04, 0.48), mat_idx=IDX["glass"])

        finalize_mesh_obj(dname, bm_d, mats, parent=root, origin_world=(p1_x, dy_outer, door_h * 0.5))

    # 7. Large Hangar Attached 4-Story Control/ATC Operations Tower Annex (matching ref1 & ref2!)
    if has_tower:
        bm_t = bmesh.new()
        tw, td, th = 8.2, 11.5, ridge_h + 7.2
        tx = half_w + tw * 0.5 - 0.35
        ty = -half_d + td * 0.5 + 0.8
        # Lower 3-story cream concrete shaft
        shaft_h = th - 3.6
        add_box(bm_t, (tx, ty, shaft_h * 0.5 - 0.4), (tw, td, shaft_h + 0.8), mat_idx=IDX["stucco"])
        # Stepped exterior recessed balconies & framed windows on lower floors
        for fl in range(3):
            fz = 2.6 + fl * 4.2
            if fz < shaft_h - 1.5:
                add_box(bm_t, (tx, ty - td * 0.5 - 0.55, fz - 0.95), (tw - 0.4, 1.2, 0.22), mat_idx=IDX["stucco"])
                add_box(bm_t, (tx, ty - td * 0.5 - 1.08, fz - 0.42), (tw - 0.4, 0.14, 0.92), mat_idx=IDX["stucco"])
                add_box(bm_t, (tx, ty - td * 0.5 - 1.08, fz + 0.06), (tw - 0.3, 0.18, 0.08), mat_idx=IDX["steel_dark"])
                add_box(bm_t, (tx, ty - td * 0.5 - 0.06, fz + 0.18), (tw - 1.6, 0.12, 1.55), mat_idx=IDX["glass"])
                add_box(bm_t, (tx + tw * 0.5 + 0.08, ty, fz + 0.18), (0.16, td - 2.2, 1.55), mat_idx=IDX["trim_grey"])
                add_box(bm_t, (tx + tw * 0.5 + 0.14, ty, fz + 0.18), (0.06, td - 2.6, 1.30), mat_idx=IDX["glass"])
                # Rear (+Y) framed windows & exterior stair balcony on tower annex (zero blank slab!)
                add_box(bm_t, (tx, ty + td * 0.5 + 0.45, fz - 0.95), (tw - 0.8, 0.95, 0.20), mat_idx=IDX["stucco"])
                add_box(bm_t, (tx, ty + td * 0.5 + 0.88, fz - 0.42), (tw - 0.8, 0.12, 0.88), mat_idx=IDX["stucco"])
                add_box(bm_t, (tx, ty + td * 0.5 + 0.08, fz + 0.18), (tw - 2.0, 0.16, 1.45), mat_idx=IDX["trim_grey"])
                add_box(bm_t, (tx, ty + td * 0.5 + 0.14, fz + 0.18), (tw - 2.4, 0.06, 1.22), mat_idx=IDX["glass"])

        # Top Glazed ATC Observation Cab with canted wrap-around dark glass, overhanging sunshade roof, & catwalk railing!
        cab_z = shaft_h
        # Circumferential observation catwalk deck
        add_box(bm_t, (tx, ty, cab_z + 0.15), (tw + 2.2, td + 2.2, 0.30), mat_idx=IDX["trim_grey"])
        # Perimeter steel catwalk handrail posts & rails
        for sx in (-1, 1):
            add_box(bm_t, (tx + sx * (tw * 0.5 + 1.02), ty, cab_z + 1.22), (0.08, td + 2.1, 0.08), mat_idx=IDX["steel_dark"])
            add_box(bm_t, (tx + sx * (tw * 0.5 + 1.02), ty, cab_z + 0.72), (0.06, td + 2.1, 0.06), mat_idx=IDX["steel_dark"])
        for sy in (-1, 1):
            add_box(bm_t, (tx, ty + sy * (td * 0.5 + 1.02), cab_z + 1.22), (tw + 2.1, 0.08, 0.08), mat_idx=IDX["steel_dark"])
            add_box(bm_t, (tx, ty + sy * (td * 0.5 + 1.02), cab_z + 0.72), (tw + 2.1, 0.06, 0.06), mat_idx=IDX["steel_dark"])
        # Glazed cab core + corner structural mullions
        add_box(bm_t, (tx, ty, cab_z + 1.85), (tw - 0.4, td - 0.4, 3.1), mat_idx=IDX["glass"])
        for sx in (-1, 1):
            for sy in (-1, 1):
                add_box(bm_t, (tx + sx * (tw * 0.5 - 0.18), ty + sy * (td * 0.5 - 0.18), cab_z + 1.85),
                        (0.32, 0.32, 3.2), mat_idx=IDX["trim_grey"])
        # Overhanging ATC cab sunshade roof + rooftop comms radar & antennas
        add_box(bm_t, (tx, ty, cab_z + 3.55), (tw + 2.4, td + 2.4, 0.45), mat_idx=IDX["stucco"])
        add_box(bm_t, (tx, ty + 1.0, cab_z + 4.35), (3.6, 4.2, 1.25), mat_idx=IDX["trim_grey"])
        add_cylinder(bm_t, (tx + 1.8, ty - 2.2, cab_z + 6.4), 0.10, 0.05, 4.8, segments=10, mat_idx=IDX["trim_grey"])
        add_cylinder(bm_t, (tx - 1.5, ty - 1.8, cab_z + 4.9), 0.35, 0.35, 0.9, segments=14, mat_idx=IDX["steel_dark"])
        add_box(bm_t, (tx - 1.5, ty - 1.8, cab_z + 5.55), (2.4, 0.32, 0.42), mat_idx=IDX["paint_white"])

        finalize_mesh_obj("Frag_Tower_Annex", bm_t, mats, parent=root, origin_world=(tx, ty, th * 0.5))

    # 8. Persistent Scorched Rubble Mound
    rubble = build_rubble_mound(
        "Rubble_Base", width * 0.88, depth * 0.88, min(3.2, eave_h * 0.28),
        mats, IDX["rubble"], IDX["steel_dark"], parent=root, seed=int(width * 10)
    )

    # 9. Gameplay Sockets
    create_empty("Apron_Connect_Front", location=(0, -half_d - apron_ext, 0), rotation=(0, 0, 0), parent=root, size=2.5)
    create_empty("Hit_Center", location=(0, 0, eave_h * 0.55), parent=root, size=2.0)
    for i, fl in enumerate([(0, -half_d * 0.3, eave_h * 0.7), (-half_w * 0.45, 0, eave_h * 0.5), (half_w * 0.45, half_d * 0.25, eave_h * 0.5)]):
        create_empty(f"Fire_Socket_{i}", location=fl, parent=root, size=1.5)
    create_empty("Smoke_Socket_0", location=(0, 0, ridge_h + 0.5), parent=root, size=2.0)
    create_empty("Smoke_Socket_1", location=(-half_w * 0.35, -half_d * 0.2, eave_h + 0.5), parent=root, size=2.0)

    return root, rubble


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    # Force texture regeneration once so all updated Pass 2 shared textures are written to disk
    get_common_materials(force_regen=False)

    specs = [
        ("hangar_small", 22.0, 28.0, 9.2, 11.0, 18.0, 8.0, 1, False),
        ("hangar_medium", 40.0, 30.0, 10.6, 12.6, 34.0, 8.8, 2, False),
        ("hangar_large", 58.0, 36.0, 12.6, 15.2, 48.0, 10.5, 3, True),
    ]

    for sp in specs:
        clear_scene()
        root, _ = build_hangar(*sp, parent_loc=(0, 0, 0), open_doors=False)
        export_gltf(root, os.path.join(OUT_DIR, f"{sp[0]}.gltf"))

    # Studio Showcase Renders
    clear_scene()
    setup_studio_render(samples=48, res_x=1280, res_y=800)
    placements = [
        (specs[0], (-84.0, 0.0, 0.0), False),
        (specs[1], (-28.0, 0.0, 0.0), False),
        (specs[2], (52.0, 0.0, 0.0), True),
    ]
    for sp, loc, is_open in placements:
        _, rubble = build_hangar(*sp, parent_loc=loc, open_doors=is_open)
        rubble.hide_render = True

    # Shot 1: Wide 3/4 Lineup framing ALL 3 Hangars + Glazed ATC Tower cleanly (zero cropping!)
    render_camera(
        os.path.join(ARTIFACT_DIR, "infra_hangars_1_lineup.png"),
        cam_pos=(6.0, -198.0, 54.0),
        target_pos=(2.0, 0.0, 8.0),
        lens=32.0,
    )
    # Shot 2: Close-up into Large Hangar open bay showing Warren steel trusses, lamp housings & parking lanes
    render_camera(
        os.path.join(ARTIFACT_DIR, "infra_hangars_2_interior_open.png"),
        cam_pos=(36.0, -56.0, 6.2),
        target_pos=(52.0, 6.0, 7.2),
        lens=32.0,
    )
    # Shot 3: Rear/Side 3/4 showing glazed ATC tower, side windows, rear service doors & flashed roof vents
    render_camera(
        os.path.join(ARTIFACT_DIR, "infra_hangars_3_rear_34.png"),
        cam_pos=(126.0, 58.0, 36.0),
        target_pos=(30.0, 0.0, 8.5),
        lens=36.0,
    )


if __name__ == "__main__":
    main()
