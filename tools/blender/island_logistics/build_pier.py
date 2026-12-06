"""Build Modular Pier & Quay Wall Kit (ref3_pier_warehouses.jpg):
1. quay_wall_straight.gltf (16m x 40m coastal seawall/quay with rubber fenders, bollards, sea ladder & pilings to -10m)
2. quay_wall_corner.gltf   (16m x 16m chamfered quay corner with wrap-around fenders & corner bollard)
3. pier_straight.gltf      (28m x 40m double-sided ship-berthing pier on concrete pilings with floodlights & shore power)
4. pier_endcap.gltf        (28m x 20m chamfered pier nose with perimeter fenders, bollards & navigation beacon)
Deck elevation sits at Z = +2.6m above sea level (Z = 0.0m) with pilings extending down to Z = -10.0m.
"""
import os
import sys
import math
import bpy
import bmesh
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from logistics_common import (
    REPO_ROOT, ARTIFACT_DIR, get_logistics_materials, make_pbr_material,
    clear_scene, create_empty, add_box, add_cylinder, finalize_mesh_obj,
    export_gltf, setup_studio_render, render_camera
)

OUT_DIR = os.path.join(REPO_ROOT, "assets", "buildings", "pier")
DECK_Z = 2.60
PILE_BOT = -10.0


def add_mooring_bollard(bm, x, y, z, steel_idx, yellow_idx):
    """Beveled cast-iron T-head/mushroom ship mooring bollard on a bolted steel baseplate."""
    add_box(bm, (x, y, z + 0.05), (0.88, 0.88, 0.10), mat_idx=steel_idx)
    add_cylinder(bm, (x, y, z + 0.16), 0.30, 0.24, 0.14, segments=18, mat_idx=steel_idx)
    add_cylinder(bm, (x, y, z + 0.42), 0.22, 0.19, 0.44, segments=18, mat_idx=yellow_idx)
    add_cylinder(bm, (x, y, z + 0.68), 0.34, 0.28, 0.14, segments=18, mat_idx=steel_idx)
    add_cylinder(bm, (x, y, z + 0.78), 0.28, 0.18, 0.08, segments=18, mat_idx=steel_idx)


def add_rubber_fender(bm, x, y, z_center, normal_axis, normal_sign, rubber_idx, steel_idx):
    """Chamfered marine cylindrical rubber fender with steel mounting frame & upper/lower shackles."""
    s = normal_sign
    if normal_axis == "X":
        add_box(bm, (x + s * 0.08, y, z_center), (0.16, 1.45, 1.85), mat_idx=steel_idx)
        add_cylinder(bm, (x + s * 0.40, y, z_center), 0.34, 0.34, 1.55, segments=18, mat_idx=rubber_idx)
        add_cylinder(bm, (x + s * 0.40, y, z_center + 0.85), 0.34, 0.22, 0.16, segments=18, mat_idx=rubber_idx)
        add_cylinder(bm, (x + s * 0.40, y, z_center - 0.85), 0.22, 0.34, 0.16, segments=18, mat_idx=rubber_idx)
        # Steel mounting collars & chains
        add_box(bm, (x + s * 0.22, y, z_center + 0.72), (0.36, 0.90, 0.12), mat_idx=steel_idx)
        add_box(bm, (x + s * 0.22, y, z_center - 0.72), (0.36, 0.90, 0.12), mat_idx=steel_idx)
    else:
        add_box(bm, (x, y + s * 0.08, z_center), (1.45, 0.16, 1.85), mat_idx=steel_idx)
        add_cylinder(bm, (x, y + s * 0.40, z_center), 0.34, 0.34, 1.55, segments=18, mat_idx=rubber_idx)
        add_cylinder(bm, (x, y + s * 0.40, z_center + 0.85), 0.34, 0.22, 0.16, segments=18, mat_idx=rubber_idx)
        add_cylinder(bm, (x, y + s * 0.40, z_center - 0.85), 0.22, 0.34, 0.16, segments=18, mat_idx=rubber_idx)
        add_box(bm, (x, y + s * 0.22, z_center + 0.72), (0.90, 0.36, 0.12), mat_idx=steel_idx)
        add_box(bm, (x, y + s * 0.22, z_center - 0.72), (0.90, 0.36, 0.12), mat_idx=steel_idx)


def add_dock_floodlight(bm, x, y, z_base, steel_idx, trim_idx, light_idx):
    """Add a galvanized port floodlight mast with twin LED heads."""
    add_box(bm, (x, y, z_base + 0.35), (0.65, 0.65, 0.70), mat_idx=trim_idx)
    add_cylinder(bm, (x, y, z_base + 5.2), 0.14, 0.08, 9.2, segments=10, mat_idx=trim_idx)
    add_box(bm, (x, y, z_base + 9.8), (1.6, 0.22, 0.22), mat_idx=steel_idx)
    for dx in (-0.55, 0.55):
        add_box(bm, (x + dx, y, z_base + 10.0), (0.48, 0.34, 0.24), mat_idx=steel_idx)
        add_box(bm, (x + dx, y, z_base + 9.86), (0.42, 0.28, 0.06), mat_idx=light_idx)


def build_quay_wall_straight(parent_loc=(0, 0, 0)):
    """16m wide x 40m long coastal seawall/quay facing -X (water on -X, land on +X)."""
    md = get_logistics_materials()
    mnames = ["pier_conc", "bunker_conc", "rubber_black", "steel_dark", "trim_grey", "hazard_yellow", "light_bay", "paint_white"]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("quay_wall_straight_Root", location=parent_loc)
    W, L = 16.0, 40.0
    hw, hl = W * 0.5, L * 0.5

    bm = bmesh.new()
    # Heavy concrete quay deck slab (Z = 1.6 .. 2.6m) + seawall caisson skirt down to -10m
    add_box(bm, (0, 0, DECK_Z - 0.50), (W, L, 1.0), mat_idx=IDX["pier_conc"])
    add_box(bm, (-hw + 1.2, 0, 0.5 * (DECK_Z - 1.0 + PILE_BOT)), (2.4, L, (DECK_Z - 1.0) - PILE_BOT), mat_idx=IDX["bunker_conc"])
    # Back retaining fill wall & concrete curbing
    add_box(bm, (1.2, 0, 0.5 * (DECK_Z - 1.0 + PILE_BOT)), (W - 2.4, L, (DECK_Z - 1.0) - PILE_BOT), mat_idx=IDX["bunker_conc"])
    # Raised coping beam & yellow safety edge stripe along water face (-X)
    add_box(bm, (-hw + 0.30, 0, DECK_Z + 0.08), (0.60, L, 0.16), mat_idx=IDX["trim_grey"])
    add_box(bm, (-hw + 0.95, 0, DECK_Z + 0.02), (0.28, L, 0.02), mat_idx=IDX["hazard_yellow"])
    # Vertical sheet-pile concrete buttress ribs + rubber dock fenders along -X water face
    for y in (-16.0, -8.0, 0.0, 8.0, 16.0):
        add_box(bm, (-hw - 0.08, y, 0.5 * (DECK_Z - 0.6 + PILE_BOT)), (0.26, 0.55, (DECK_Z - 0.6) - PILE_BOT), mat_idx=IDX["bunker_conc"])
        add_rubber_fender(bm, -hw, y, 1.35, "X", -1, IDX["rubber_black"], IDX["steel_dark"])
    # Cast-iron mooring bollards cleanly inboard of curb (zero clipping!)
    for i, y in enumerate((-13.0, 0.0, 13.0)):
        add_mooring_bollard(bm, -hw + 1.45, y, DECK_Z, IDX["steel_dark"], IDX["hazard_yellow"])
        create_empty(f"Moor_Bollard_{i}", (-hw + 1.45, y, DECK_Z + 0.4), parent=root)
    # Recessed steel sea ladder with top safety grab-rails + detailed louvered shore-power utility cabinet!
    add_box(bm, (-hw - 0.12, 4.0 - 0.22, 0.8), (0.06, 0.06, 5.0), mat_idx=IDX["steel_dark"])
    add_box(bm, (-hw - 0.12, 4.0 + 0.22, 0.8), (0.06, 0.06, 5.0), mat_idx=IDX["steel_dark"])
    for rz in [-1.2 + k * 0.40 for k in range(11)]:
        add_box(bm, (-hw - 0.12, 4.0, rz), (0.05, 0.44, 0.05), mat_idx=IDX["steel_dark"])
    # Detailed shore-power cabinet on concrete plinth (doors, vents, overhang roof)
    add_box(bm, (-hw + 3.6, -6.0, DECK_Z + 0.12), (1.4, 2.2, 0.24), mat_idx=IDX["bunker_conc"])
    add_box(bm, (-hw + 3.6, -6.0, DECK_Z + 0.98), (1.1, 1.85, 1.50), mat_idx=IDX["trim_grey"])
    add_box(bm, (-hw + 3.6, -6.0, DECK_Z + 1.78), (1.28, 2.02, 0.12), mat_idx=IDX["steel_dark"])
    add_box(bm, (-hw + 3.04, -6.0, DECK_Z + 0.98), (0.06, 1.45, 1.15), mat_idx=IDX["steel_dark"])

    finalize_mesh_obj("Quay_Deck_Mesh", bm, mats, parent=root)
    create_empty("Connect_North", (0, hl, DECK_Z), (0, 0, 0), parent=root, size=2.0)
    create_empty("Connect_South", (0, -hl, DECK_Z), (0, 0, math.pi), parent=root, size=2.0)
    create_empty("Road_Connect_Land", (hw, 0, DECK_Z), (0, 0, -math.pi * 0.5), parent=root, size=2.0)
    create_empty("Hit_Center", (0, 0, DECK_Z * 0.5), parent=root)
    return root


def build_quay_wall_corner(parent_loc=(0, 0, 0)):
    """16m x 16m chamfered outer quay corner (water on -X and -Y)."""
    md = get_logistics_materials()
    mnames = ["pier_conc", "bunker_conc", "rubber_black", "steel_dark", "trim_grey", "hazard_yellow"]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("quay_wall_corner_Root", location=parent_loc)
    S = 16.0
    hs = S * 0.5
    bm = bmesh.new()
    add_box(bm, (0, 0, DECK_Z - 0.50), (S, S, 1.0), mat_idx=IDX["pier_conc"])
    add_box(bm, (0, 0, 0.5 * (DECK_Z - 1.0 + PILE_BOT)), (S, S, (DECK_Z - 1.0) - PILE_BOT), mat_idx=IDX["bunker_conc"])
    add_box(bm, (-hs + 0.30, 0, DECK_Z + 0.08), (0.60, S, 0.16), mat_idx=IDX["trim_grey"])
    add_box(bm, (0, -hs + 0.30, DECK_Z + 0.08), (S, 0.60, 0.16), mat_idx=IDX["trim_grey"])
    add_box(bm, (-hs + 0.95, 0.3, DECK_Z + 0.02), (0.28, S - 0.6, 0.02), mat_idx=IDX["hazard_yellow"])
    add_box(bm, (0.3, -hs + 0.95, DECK_Z + 0.02), (S - 0.6, 0.28, 0.02), mat_idx=IDX["hazard_yellow"])
    for d in (-3.5, 3.5):
        add_rubber_fender(bm, -hs, d, 1.35, "X", -1, IDX["rubber_black"], IDX["steel_dark"])
        add_rubber_fender(bm, d, -hs, 1.35, "Y", -1, IDX["rubber_black"], IDX["steel_dark"])
    add_mooring_bollard(bm, -hs + 1.4, -hs + 1.4, DECK_Z, IDX["steel_dark"], IDX["hazard_yellow"])
    finalize_mesh_obj("Quay_Corner_Mesh", bm, mats, parent=root)
    create_empty("Moor_Bollard_0", (-hs + 1.4, -hs + 1.4, DECK_Z + 0.4), parent=root)
    return root


def build_pier_straight(parent_loc=(0, 0, 0)):
    """28m wide x 40m long double-sided deep-water ship pier supported on concrete pilings (Z = -10..+2.6m)."""
    md = get_logistics_materials()
    mnames = ["pier_conc", "bunker_conc", "rubber_black", "steel_dark", "trim_grey", "hazard_yellow", "light_bay", "paint_white"]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("pier_straight_Root", location=parent_loc)
    W, L = 28.0, 40.0
    hw, hl = W * 0.5, L * 0.5

    bm = bmesh.new()
    # Heavy reinforced-concrete pier deck slab + edge coping beams
    add_box(bm, (0, 0, DECK_Z - 0.45), (W, L, 0.90), mat_idx=IDX["pier_conc"])
    for sx in (-1, 1):
        add_box(bm, (sx * (hw - 0.30), 0, DECK_Z + 0.08), (0.60, L, 0.16), mat_idx=IDX["trim_grey"])
        add_box(bm, (sx * (hw - 0.95), 0, DECK_Z + 0.02), (0.28, L, 0.02), mat_idx=IDX["hazard_yellow"])
    # Central vehicle driving lane flush painted markings (0.005m thin, zero floating 3D bar look!)
    for y in (-14.0, -4.5, 4.5, 14.0):
        add_box(bm, (0, y, DECK_Z + 0.004), (0.20, 4.2, 0.006), mat_idx=IDX["paint_white"])

    # Heavy concrete end-diaphragm beams + transverse pile caps & deep-water pilings with wet tidal band!
    pile_h = (DECK_Z - 0.90) - PILE_BOT
    pile_z = 0.5 * (DECK_Z - 0.90 + PILE_BOT)
    for y in (-19.2, -12.0, -4.0, 4.0, 12.0, 19.2):
        add_box(bm, (0, y, DECK_Z - 1.15), (W - 0.6, 1.05, 0.72), mat_idx=IDX["bunker_conc"])
        for px in (-hw + 1.3, -hw * 0.5, 0.0, hw * 0.5, hw - 1.3):
            add_cylinder(bm, (px, y, pile_z), 0.48, 0.48, pile_h, segments=16, mat_idx=IDX["bunker_conc"])
            # Dark wet tidal marine-growth collar around waterline (Z = -0.3 .. +0.75m)
            add_cylinder(bm, (px, y, 0.22), 0.50, 0.50, 1.05, segments=16, mat_idx=IDX["rubber_black"])
    # Rubber fenders placed neatly BETWEEN pile bents so they never overlap pilings!
    for y in (-16.0, -8.0, 0.0, 8.0, 16.0):
        for sx in (-1, 1):
            add_rubber_fender(bm, sx * hw, y, 1.35, "X", sx, IDX["rubber_black"], IDX["steel_dark"])

    # Mooring bollards cleanly inboard of curb (zero clipping!) + dock floodlight poles
    for i, y in enumerate((-13.0, 0.0, 13.0)):
        for sx, sname in [(-1, "L"), (1, "R")]:
            add_mooring_bollard(bm, sx * (hw - 1.55), y, DECK_Z, IDX["steel_dark"], IDX["hazard_yellow"])
            create_empty(f"Moor_Bollard_{sname}_{i}", (sx * (hw - 1.55), y, DECK_Z + 0.4), parent=root)
    add_dock_floodlight(bm, -hw + 2.8, -10.0, DECK_Z, IDX["steel_dark"], IDX["trim_grey"], IDX["light_bay"])
    add_dock_floodlight(bm, hw - 2.8, 10.0, DECK_Z, IDX["steel_dark"], IDX["trim_grey"], IDX["light_bay"])

    finalize_mesh_obj("Pier_Deck_Mesh", bm, mats, parent=root)
    create_empty("Connect_North", (0, hl, DECK_Z), (0, 0, 0), parent=root, size=2.0)
    create_empty("Connect_South", (0, -hl, DECK_Z), (0, 0, math.pi), parent=root, size=2.0)
    create_empty("Hit_Center", (0, 0, DECK_Z * 0.5), parent=root)
    return root


def build_pier_endcap(parent_loc=(0, 0, 0)):
    """28m wide x 20m long chamfered pier nose (ref3 foreground!) with perimeter fenders, bollards & nav beacon."""
    md = get_logistics_materials()
    mnames = ["pier_conc", "bunker_conc", "rubber_black", "steel_dark", "trim_grey", "hazard_yellow", "light_bay", "paint_red"]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("pier_endcap_Root", location=parent_loc)
    W, L = 28.0, 20.0
    hw, hl = W * 0.5, L * 0.5

    bm = bmesh.new()
    # Chamfered octagonal-nose concrete deck (Z = 1.7 .. 2.6m)
    ch = 5.5
    pts = [(-hw, -hl), (hw, -hl), (hw, hl - ch), (hw - ch, hl), (-hw + ch, hl), (-hw, hl - ch)]
    v_top = [bm.verts.new((px, py, DECK_Z)) for px, py in pts]
    v_bot = [bm.verts.new((px, py, DECK_Z - 0.90)) for px, py in pts]
    f_t = bm.faces.new(v_top); f_t.material_index = IDX["pier_conc"]
    f_b = bm.faces.new(list(reversed(v_bot))); f_b.material_index = IDX["bunker_conc"]
    for i in range(len(pts)):
        j = (i + 1) % len(pts)
        fs = bm.faces.new((v_bot[i], v_bot[j], v_top[j], v_top[i]))
        fs.material_index = IDX["trim_grey"]

    # Continuous perimeter raised bull-rail curb & yellow safety stripe wrapping ALL nose facets!
    for i in range(1, len(pts)):
        p0 = Vector((pts[i][0], pts[i][1], 0))
        p1 = Vector((pts[(i + 1) % len(pts)][0], pts[(i + 1) % len(pts)][1], 0))
        seg = p1 - p0
        slen = seg.length
        ang = math.atan2(seg.y, seg.x)
        # Inward normal
        inw = Vector((-seg.y, seg.x, 0)).normalized()
        mid = 0.5 * (p0 + p1)
        add_box(bm, (mid.x + inw.x * 0.30, mid.y + inw.y * 0.30, DECK_Z + 0.08),
                (slen + 0.25, 0.58, 0.16), mat_idx=IDX["trim_grey"], rot_euler=(0, 0, ang))
        add_box(bm, (mid.x + inw.x * 0.92, mid.y + inw.y * 0.92, DECK_Z + 0.015),
                (slen - 0.3, 0.26, 0.015), mat_idx=IDX["hazard_yellow"], rot_euler=(0, 0, ang))

    # Dense perimeter pilings & pile-cap beams wrapping continuously under ALL nose facets (zero unsupported nose!)
    pile_h = (DECK_Z - 0.90) - PILE_BOT
    pile_z = 0.5 * (DECK_Z - 0.90 + PILE_BOT)
    nose_piles = [
        (-hw + 1.3, -8.0), (-6.5, -8.0), (0.0, -8.0), (6.5, -8.0), (hw - 1.3, -8.0),
        (-hw + 1.3, 0.0), (-6.5, 0.0), (0.0, 0.0), (6.5, 0.0), (hw - 1.3, 0.0),
        (-hw + 1.6, hl - ch - 0.5), (-hw + 4.8, hl - 2.6), (-4.0, hl - 1.3),
        (4.0, hl - 1.3), (hw - 4.8, hl - 2.6), (hw - 1.6, hl - ch - 0.5),
    ]
    for px, py in nose_piles:
        add_cylinder(bm, (px, py, pile_z), 0.48, 0.48, pile_h, segments=16, mat_idx=IDX["bunker_conc"])
        add_cylinder(bm, (px, py, 0.22), 0.50, 0.50, 1.05, segments=16, mat_idx=IDX["rubber_black"])

    # Perimeter fenders & corner bollards (cleanly inboard of curb!) + detailed marine navigation beacon!
    for y in (-4.0, 3.0):
        for sx in (-1, 1):
            add_rubber_fender(bm, sx * hw, y, 1.35, "X", sx, IDX["rubber_black"], IDX["steel_dark"])
    for x in (-4.5, 4.5):
        add_rubber_fender(bm, x, hl, 1.35, "Y", 1, IDX["rubber_black"], IDX["steel_dark"])
    add_mooring_bollard(bm, -hw + 2.4, hl - 4.8, DECK_Z, IDX["steel_dark"], IDX["hazard_yellow"])
    add_mooring_bollard(bm, hw - 2.4, hl - 4.8, DECK_Z, IDX["steel_dark"], IDX["hazard_yellow"])
    # Detailed marine navigation beacon: bolted flange, battery/solar box, tapered mast, cylindrical Fresnel lantern!
    bx, by = 0.0, hl - 2.6
    add_box(bm, (bx, by, DECK_Z + 0.14), (1.1, 1.1, 0.28), mat_idx=IDX["bunker_conc"])
    add_box(bm, (bx, by, DECK_Z + 0.65), (0.72, 0.62, 0.78), mat_idx=IDX["trim_grey"])
    add_cylinder(bm, (bx, by, DECK_Z + 2.85), 0.16, 0.11, 3.8, segments=14, mat_idx=IDX["trim_grey"])
    add_cylinder(bm, (bx, by, DECK_Z + 4.82), 0.42, 0.42, 0.10, segments=16, mat_idx=IDX["steel_dark"])
    add_cylinder(bm, (bx, by, DECK_Z + 5.12), 0.22, 0.22, 0.48, segments=16, mat_idx=IDX["paint_red"])
    add_cylinder(bm, (bx, by, DECK_Z + 5.42), 0.28, 0.12, 0.14, segments=16, mat_idx=IDX["steel_dark"])

    finalize_mesh_obj("Pier_Endcap_Mesh", bm, mats, parent=root)
    create_empty("Connect_South", (0, -hl, DECK_Z), (0, 0, math.pi), parent=root, size=2.0)
    create_empty("Hit_Center", (0, 0, DECK_Z * 0.5), parent=root)
    return root


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    builders = [
        ("quay_wall_straight", build_quay_wall_straight),
        ("quay_wall_corner", build_quay_wall_corner),
        ("pier_straight", build_pier_straight),
        ("pier_endcap", build_pier_endcap),
    ]
    for name, fn in builders:
        clear_scene()
        root = fn((0, 0, 0))
        export_gltf(root, os.path.join(OUT_DIR, f"{name}.gltf"))

    # Studio Coastal Harbor Showcase Render (water plane at Z = 0.0m!)
    clear_scene()
    ground = setup_studio_render(samples=48, res_x=1280, res_y=800)
    # Replace studio ground with dark ocean harbor water surface at Z = 0.0m!
    bpy.data.objects.remove(ground, do_unlink=True)
    bm_w = bmesh.new()
    add_box(bm_w, (0, 0, -0.50), (1600, 1600, 1.0), mat_idx=0)
    water_mat = make_pbr_material("Mat_Harbor_Water", None, color=(0.04, 0.11, 0.16), rough=0.14, metal=0.10)
    finalize_mesh_obj("_HarborWater", bm_w, [water_mat])

    # Assemble a complete modular harbor: Quay Wall Straight + Corner + Double-Sided Pier + Pier End-Cap!
    q1 = build_quay_wall_straight((22.0, -30.0, 0.0))
    q2 = build_quay_wall_corner((22.0, -58.0, 0.0))
    p1 = build_pier_straight((-26.0, -20.0, 0.0))
    p2 = build_pier_straight((-26.0, 20.0, 0.0))
    pe = build_pier_endcap((-26.0, 50.0, 0.0))

    render_camera(
        os.path.join(ARTIFACT_DIR, "log_pier_1_harbor_overview.png"),
        cam_pos=(-86.0, -68.0, 34.0),
        target_pos=(-8.0, 6.0, 2.0),
        lens=36.0,
    )
    render_camera(
        os.path.join(ARTIFACT_DIR, "log_pier_2_fender_closeup.png"),
        cam_pos=(-52.0, 26.0, 8.5),
        target_pos=(-26.0, 44.0, 2.2),
        lens=36.0,
    )


if __name__ == "__main__":
    main()
