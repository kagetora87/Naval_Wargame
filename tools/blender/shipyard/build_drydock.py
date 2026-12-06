"""Build 130m x 26m Recessed Concrete Graving Drydock Basin (drydock_graving.gltf) — Pass 2 AAA:
- 130m L x 26m W inner bay (floor Z=-8.2m, waterline Z=0.0m, coping deck Z=+2.8m)
- Non-overlapping concrete coping slabs (zero coplanar Z-fighting at corners!)
- 3 wide clearly-stepped concrete altar terraces + real stepped concrete maintenance stairways with handrails
- 28 closely-spaced centerline concrete-and-hardwood keel cribs + symmetrical port/starboard adjustable bilge-block tracks
- Recessed concrete caisson sill & abutment quoins + sliding watertight steel caisson gate (Caisson_Gate_Slide 0-1)
  with flush pedestrian deck, watertight rubber seal trim, and continuous handrails
- Symmetrical twin crane rails on both quay walls with recessed channels & yellow/black end buffer stops
- Continuous perimeter safety railings, 6 detailed dockside utility umbilical stations, 6 outboard tapered floodlight towers,
  cast-iron bollards, mooring capstans, and a head-corner pump/valve control kiosk
- Dock_Berth Empty at (0, 0, 0) centerline/waterline facing -Y sea mouth, plus full destructibility!
"""
import os
import sys
import math
import bpy
import bmesh

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from shipyard_common import (
    OUT_DIR, ARTIFACT_DIR, get_shipyard_materials, clear_scene,
    create_empty, add_box, add_cylinder, add_beam, finalize_mesh_obj,
    build_rubble_mound, export_gltf, setup_studio_render, render_camera
)


def _add_floodlight_tower(bm, x, y, base_z, aim_x, galv_idx, dark_idx, glow_idx, yellow_idx):
    """Add a 14m tapered octagonal galvanized floodlight tower with bolted flange, climb ladder & 6-lamp LED bank."""
    h = 14.0
    # Concrete & bolted steel base flange
    add_box(bm, (x, y, base_z + 0.22), (1.35, 1.35, 0.44), mat_idx=dark_idx)
    add_box(bm, (x, y, base_z + 0.48), (0.95, 0.95, 0.08), mat_idx=galv_idx)
    # Tapered octagonal galvanized mast
    add_cylinder(bm, (x, y, base_z + 0.48 + h * 0.5), 0.34, 0.16, h, segments=8, mat_idx=galv_idx)
    # Maintenance climb ladder rails on outboard side
    sgn = 1.0 if aim_x > x else -1.0
    lx = x - sgn * 0.34
    for dy in (-0.18, 0.18):
        add_box(bm, (lx, y + dy, base_z + 0.48 + h * 0.48), (0.04, 0.04, h - 0.6), mat_idx=galv_idx)
    for rz in range(1, 14):
        add_box(bm, (lx, y, base_z + 0.5 + rz * 0.95), (0.03, 0.36, 0.03), mat_idx=galv_idx)
    # Top maintenance basket & cross-arm yoke
    tz = base_z + 0.48 + h
    add_box(bm, (x, y, tz), (0.95, 3.4, 0.14), mat_idx=dark_idx)
    add_box(bm, (x - sgn * 0.45, y, tz + 0.55), (0.05, 3.4, 0.05), mat_idx=yellow_idx)
    # 6 aimed LED floodlight housings facing inward toward drydock basin
    for ly in (-1.35, -0.81, -0.27, 0.27, 0.81, 1.35):
        add_box(bm, (x + sgn * 0.36, y + ly, tz + 0.36), (0.36, 0.42, 0.30),
                mat_idx=dark_idx, rot_euler=(0, sgn * 0.52, 0))
        add_box(bm, (x + sgn * 0.53, y + ly, tz + 0.27), (0.06, 0.34, 0.22),
                mat_idx=glow_idx, rot_euler=(0, sgn * 0.52, 0))


def _add_utility_pedestal(bm, x, y, base_z, yellow_idx, dark_idx, galv_idx, cable_idx):
    """Add a detailed dockside shore-power & compressed-air umbilical station with rain hood, gauges & hose reels."""
    sgn = 1.0 if x < 0 else -1.0
    # Concrete plinth
    add_box(bm, (x, y, base_z + 0.10), (1.15, 1.70, 0.20), mat_idx=dark_idx)
    # Main louvered steel cabinet
    add_box(bm, (x, y, base_z + 0.90), (0.85, 1.45, 1.40), mat_idx=yellow_idx)
    # Sloped dark steel rain hood
    add_box(bm, (x, y, base_z + 1.66), (1.02, 1.60, 0.12), mat_idx=dark_idx, rot_euler=(0, sgn * 0.08, 0))
    # Louvered front door panel & pressure manifold box
    add_box(bm, (x + sgn * 0.44, y - 0.25, base_z + 0.92), (0.06, 0.65, 0.95), mat_idx=dark_idx)
    add_box(bm, (x + sgn * 0.46, y + 0.35, base_z + 1.15), (0.08, 0.36, 0.36), mat_idx=galv_idx)
    # Coiled umbilical hoses on side rack
    add_cylinder(bm, (x, y + 0.80, base_z + 0.85), 0.30, 0.30, 0.16, segments=14,
                 mat_idx=cable_idx, rot_euler=(math.pi * 0.5, 0, 0))
    add_cylinder(bm, (x, y - 0.80, base_z + 0.85), 0.26, 0.26, 0.14, segments=14,
                 mat_idx=cable_idx, rot_euler=(math.pi * 0.5, 0, 0))


def _add_stepped_stairway(bm, x_outer, x_inner, y_top, y_bot, z_top, z_bot, conc_idx, galv_idx):
    """Add a real stepped concrete stairway with individual treads & galvanized handrail descending the altar wall."""
    steps = 18
    dy = (y_bot - y_top) / steps
    dz = (z_bot - z_top) / steps
    w = abs(x_outer - x_inner)
    xm = 0.5 * (x_outer + x_inner)
    for i in range(steps):
        sy = y_top + (i + 0.5) * dy
        sz_top_step = z_top + i * dz
        sh = sz_top_step - z_bot
        if sh > 0.05:
            add_box(bm, (xm, sy, z_bot + sh * 0.5), (w, abs(dy) * 1.05, sh), mat_idx=conc_idx)
    # Continuous galvanized handrail along inner stair edge
    add_beam(bm, (x_inner, y_top, z_top + 1.0), (x_inner, y_bot, z_bot + 1.0), 0.06, mat_idx=galv_idx)
    for k in range(0, steps + 1, 3):
        py = y_top + k * dy
        pz = z_top + k * dz
        add_cylinder(bm, (x_inner, py, pz + 0.50), 0.03, 0.03, 1.0, segments=8, mat_idx=galv_idx)


def build_drydock_graving(parent_loc=(0, 0, 0), gate_slide_01=0.0):
    md = get_shipyard_materials(force_textures=False)
    mnames = [
        "concrete", "concrete_wet", "caisson", "timber", "steel_dark",
        "steel_galv", "rail_shiny", "crane_yellow", "oxide_red", "cladding",
        "glass_dark", "light_glow", "cable_black", "rubble"
    ]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("drydock_graving_Root", location=parent_loc)

    L = 130.0   # Inner basin length: Y in -65.0 .. +65.0
    W = 26.0    # Inner basin width at coping: X in -13.0 .. +13.0
    hw, hl = W * 0.5, L * 0.5
    floor_z = -8.2
    cope_z = 2.8

    # 1. Foundation_Basin (Recessed floor, 3 wide stepped concrete altar terraces, head wall, non-overlapping coping!)
    bm_b = bmesh.new()
    # Heavy recessed concrete basin floor slab (Z = -9.8 .. -8.2m)
    add_box(bm_b, (0.0, 0.0, floor_z - 0.80), (W + 22.0, L + 22.0, 1.60), mat_idx=IDX["concrete_wet"])
    # Symmetrical drainage gutter grates along BOTH left & right basin floor edges
    for sgn in (-1, 1):
        add_box(bm_b, (sgn * 8.6, 0.0, floor_z + 0.03), (0.70, L - 6.0, 0.06), mat_idx=IDX["steel_dark"])

    # Stepped concrete altar walls along BOTH port (-X) & starboard (+X) flanks (3 wide readable terraces!)
    # Terrace 1 (lowest): X = +/-9.6 .. +/-10.8, Z = -8.2 .. -5.2
    # Terrace 2 (mid):    X = +/-10.8 .. +/-12.0, Z = -8.2 .. -2.0
    # Terrace 3 (upper):  X = +/-12.0 .. +/-13.0, Z = -8.2 .. +0.6
    # Main Quay Wall:     X = +/-13.0 .. +/-22.0, Y = -70.0 .. +65.0 (ends cleanly at Y=+65.0 — NO overlap with headwall!)
    for sgn in (-1, 1):
        add_box(bm_b, (sgn * 10.2, 0.0, -6.7), (1.2, L, 3.0), mat_idx=IDX["concrete_wet"])
        add_box(bm_b, (sgn * 11.4, 0.0, -5.1), (1.2, L, 6.2), mat_idx=IDX["concrete_wet"])
        add_box(bm_b, (sgn * 12.5, 0.0, -3.8), (1.0, L, 8.8), mat_idx=IDX["concrete"])
        # Main quay coping wall & 9.0m wide dockside apron (Y = -70.0 .. +65.0, L=135.0, center Y=-2.5)
        add_box(bm_b, (sgn * 17.5, -2.5, -2.7), (9.0, 135.0, 11.0), mat_idx=IDX["concrete"])
        # Caisson abutment quoin shoulder at sea mouth (Y = -65.0 .. -69.5, recessed groove for gate seating!)
        add_box(bm_b, (sgn * 12.6, -65.4, -2.7), (0.8, 0.8, 11.0), mat_idx=IDX["concrete_wet"])
        add_box(bm_b, (sgn * 12.6, -68.8, -2.7), (0.8, 0.8, 11.0), mat_idx=IDX["concrete_wet"])
        # Yellow safety edge stripe along inner dock coping lip
        add_box(bm_b, (sgn * (hw + 0.32), 0.0, cope_z + 0.02), (0.34, L, 0.04), mat_idx=IDX["crane_yellow"])
        # Symmetrical dockside crane rail channels + shiny steel I-rails on BOTH coping walls (X = +/-16.2 & +/-19.4)
        for rx in (16.2, 19.4):
            add_box(bm_b, (sgn * rx, -2.0, cope_z + 0.02), (0.42, L + 6.0, 0.04), mat_idx=IDX["steel_dark"])
            add_box(bm_b, (sgn * rx, -2.0, cope_z + 0.09), (0.14, L + 5.6, 0.12), mat_idx=IDX["rail_shiny"])
            # Yellow/black steel end buffer stops at both ends of every crane rail!
            for by in (-66.8, 62.8):
                add_box(bm_b, (sgn * rx, by, cope_z + 0.42), (0.55, 0.70, 0.84), mat_idx=IDX["crane_yellow"])
                add_box(bm_b, (sgn * rx, by, cope_z + 0.76), (0.60, 0.76, 0.16), mat_idx=IDX["steel_dark"])

        # Cast-iron twin-horn mooring bollards every 18m along quay lip (X = +/-14.1, clear of railings & crane rails)
        for by in (-54.0, -36.0, -18.0, 0.0, 18.0, 36.0, 54.0):
            add_box(bm_b, (sgn * 14.1, by, cope_z + 0.06), (0.65, 1.05, 0.12), mat_idx=IDX["steel_dark"])
            for dy in (-0.28, 0.28):
                add_cylinder(bm_b, (sgn * 14.1, by + dy, cope_z + 0.36), 0.16, 0.15, 0.56, segments=10, mat_idx=IDX["steel_dark"])
                add_cylinder(bm_b, (sgn * 14.1, by + dy, cope_z + 0.66), 0.21, 0.19, 0.09, segments=10, mat_idx=IDX["steel_dark"])

        # Continuous perimeter safety handrails along entire dock coping lip (leaving ONLY 1.8m gate at stairway!)
        for seg_y0, seg_y1 in [(-64.8, 49.0), (51.0, 65.0)]:
            sy_m = 0.5 * (seg_y0 + seg_y1)
            sl = seg_y1 - seg_y0
            for rz in (cope_z + 0.56, cope_z + 1.12):
                add_box(bm_b, (sgn * (hw + 0.14), sy_m, rz), (0.05, sl, 0.05), mat_idx=IDX["steel_galv"])
            n_p = max(2, int(sl / 3.0))
            for k in range(n_p + 1):
                py = seg_y0 + (k / n_p) * sl
                add_cylinder(bm_b, (sgn * (hw + 0.14), py, cope_z + 0.56), 0.032, 0.032, 1.14, segments=8, mat_idx=IDX["steel_galv"])

        # Real stepped concrete access stairway descending altar wall near headwall (Y = +50 -> +34)
        _add_stepped_stairway(bm_b, sgn * 12.9, sgn * 11.4, 50.0, 34.0, cope_z, floor_z,
                              IDX["concrete"], IDX["steel_galv"])

    # Head wall (+Y = +65.0 .. +75.0) cleanly flush with side walls (NO overlap, ZERO Z-fighting!)
    add_box(bm_b, (0.0, hl + 5.0, -2.7), (W + 18.0, 10.0, 11.0), mat_idx=IDX["concrete"])
    # Stepped head-wall altar terraces
    add_box(bm_b, (0.0, hl - 0.6, -6.7), (W - 6.8, 1.2, 3.0), mat_idx=IDX["concrete_wet"])
    add_box(bm_b, (0.0, hl - 1.2, -5.1), (W - 4.4, 1.2, 6.2), mat_idx=IDX["concrete_wet"])
    add_box(bm_b, (0.0, hl + 0.32, cope_z + 0.02), (W + 0.6, 0.34, 0.04), mat_idx=IDX["crane_yellow"])
    # Continuous head-wall safety railing with posts
    for rz in (cope_z + 0.56, cope_z + 1.12):
        add_box(bm_b, (0.0, hl + 0.14, rz), (W + 0.28, 0.05, 0.05), mat_idx=IDX["steel_galv"])
    for kx in range(-12, 13, 3):
        add_cylinder(bm_b, (float(kx), hl + 0.14, cope_z + 0.56), 0.032, 0.032, 1.14, segments=8, mat_idx=IDX["steel_galv"])

    # Heavy mooring capstans at head corners
    for sgn in (-1, 1):
        add_cylinder(bm_b, (sgn * 14.5, hl + 3.2, cope_z + 0.55), 0.55, 0.42, 1.10, segments=14, mat_idx=IDX["steel_dark"])
        add_cylinder(bm_b, (sgn * 14.5, hl + 3.2, cope_z + 1.12), 0.62, 0.60, 0.14, segments=14, mat_idx=IDX["crane_yellow"])

    # Sea-mouth concrete sill under caisson gate
    add_box(bm_b, (0.0, -hl - 2.1, floor_z + 0.32), (W + 2.0, 4.4, 0.72), mat_idx=IDX["concrete_wet"])

    # Head-corner pump & valve control kiosk (starboard head corner X=+17.5, Y=+70.5)
    add_box(bm_b, (17.5, 70.5, cope_z + 1.90), (5.2, 6.2, 3.8), mat_idx=IDX["cladding"])
    add_box(bm_b, (17.5, 70.5, cope_z + 3.92), (5.6, 6.6, 0.24), mat_idx=IDX["steel_dark"])
    add_box(bm_b, (14.88, 70.5, cope_z + 2.30), (0.12, 2.4, 1.1), mat_idx=IDX["glass_dark"])
    add_box(bm_b, (14.86, 68.4, cope_z + 1.15), (0.10, 1.0, 2.2), mat_idx=IDX["steel_dark"])

    finalize_mesh_obj("Foundation_Basin", bm_b, mats, parent=root, uv_scale=0.08)

    # 2. Frag_Keel_Blocks (28 closely-spaced centerline keel cribs + symmetrical port/starboard bilge-block tracks!)
    bm_kb = bmesh.new()
    # Centerline keel cribs every 4.2m from Y=-56.0 to +57.4
    for i in range(28):
        ky = -56.0 + i * 4.2
        # Heavy poured concrete base plinth
        add_box(bm_kb, (0.0, ky, floor_z + 0.55), (2.4, 1.15, 1.10), mat_idx=IDX["concrete"])
        # Stepped oak/hardwood timber crib stack + steel wedge plates
        add_box(bm_kb, (0.0, ky, floor_z + 1.32), (1.9, 0.92, 0.44), mat_idx=IDX["timber"])
        add_box(bm_kb, (0.0, ky, floor_z + 1.66), (1.5, 0.72, 0.24), mat_idx=IDX["timber"])
        add_box(bm_kb, (0.0, ky, floor_z + 1.81), (1.4, 0.65, 0.06), mat_idx=IDX["steel_dark"])
    # Symmetrical port & starboard adjustable bilge-block tracks & cradles
    for sgn in (-1, 1):
        add_box(bm_kb, (sgn * 5.4, 0.0, floor_z + 0.05), (0.55, 114.0, 0.10), mat_idx=IDX["steel_dark"])
        for i in range(14):
            by = -52.0 + i * 8.0
            add_box(bm_kb, (sgn * 5.4, by, floor_z + 0.48), (1.6, 1.1, 0.78), mat_idx=IDX["concrete"])
            add_box(bm_kb, (sgn * 5.4, by, floor_z + 1.02), (1.3, 0.85, 0.32), mat_idx=IDX["timber"])
            add_box(bm_kb, (sgn * 5.4, by, floor_z + 1.22), (1.1, 0.75, 0.08), mat_idx=IDX["steel_dark"])
    finalize_mesh_obj("Frag_Keel_Blocks", bm_kb, mats, parent=root, uv_scale=0.22)

    # 3. Frag_Utilities (6 outboard tapered floodlight towers + 6 detailed umbilical stations — ZERO collisions!)
    bm_u = bmesh.new()
    # 6 symmetrical floodlight towers outboard of crane rails at X = +/-20.8m
    for sgn in (-1, 1):
        for ty in (-46.0, 0.0, 46.0):
            _add_floodlight_tower(bm_u, sgn * 20.8, ty, cope_z, 0.0,
                                  IDX["steel_galv"], IDX["steel_dark"], IDX["light_glow"], IDX["crane_yellow"])
    # 6 dockside shore-power & compressed-air umbilical stations cleanly placed at X = +/-14.6m (between railing & inner rail!)
    for sgn in (-1, 1):
        for uy in (-42.0, -4.0, 34.0):
            _add_utility_pedestal(bm_u, sgn * 14.6, uy, cope_z,
                                  IDX["crane_yellow"], IDX["steel_dark"], IDX["steel_galv"], IDX["cable_black"])
    finalize_mesh_obj("Frag_Utilities", bm_u, mats, parent=root, uv_scale=0.25)

    # 4. Caisson_Gate_Slide (0-1 sliding watertight steel caisson gate seated cleanly in quoin grooves at Y = -67.1m!)
    gate_pivot = create_empty("Caisson_Gate_Slide", location=(gate_slide_01 * 28.0, -hl - 2.1, floor_z), parent=root, size=2.0)
    bm_g = bmesh.new()
    gate_h = cope_z - floor_z - 0.14   # Flush top deck with coping at Z = +2.80!
    # Main watertight steel box hull
    add_box(bm_g, (0.0, 0.0, gate_h * 0.5), (W + 0.6, 3.0, gate_h), mat_idx=IDX["caisson"])
    # Dark watertight rubber seal strips seating into quoin grooves on both ends
    for sgn in (-1, 1):
        add_box(bm_g, (sgn * (hw + 0.34), 0.0, gate_h * 0.5), (0.14, 3.12, gate_h), mat_idx=IDX["cable_black"])
    # Heavy vertical steel stiffener ribs on both inner & seaward faces
    for kx in range(-12, 13, 2):
        add_box(bm_g, (float(kx), -1.58, gate_h * 0.5), (0.24, 0.24, gate_h - 0.4), mat_idx=IDX["steel_dark"])
        add_box(bm_g, (float(kx), 1.58, gate_h * 0.5), (0.24, 0.24, gate_h - 0.4), mat_idx=IDX["steel_dark"])
    # Flush top steel road/walkway deck + transition plates + safety handrails
    add_box(bm_g, (0.0, 0.0, gate_h + 0.07), (W + 1.2, 3.4, 0.14), mat_idx=IDX["steel_galv"])
    for dy in (-1.58, 1.58):
        for rz in (gate_h + 0.62, gate_h + 1.18):
            add_box(bm_g, (0.0, dy, rz), (W + 0.8, 0.05, 0.05), mat_idx=IDX["crane_yellow"])
        for kx in range(-12, 13, 3):
            add_cylinder(bm_g, (float(kx), dy, gate_h + 0.64), 0.032, 0.032, 1.14, segments=8, mat_idx=IDX["crane_yellow"])
    # Top ballast-valve handwheels
    for vx in (-8.0, 0.0, 8.0):
        add_cylinder(bm_g, (vx, 0.0, gate_h + 0.60), 0.05, 0.05, 1.0, segments=8, mat_idx=IDX["steel_dark"])
        add_cylinder(bm_g, (vx, 0.0, gate_h + 1.10), 0.34, 0.34, 0.06, segments=12, mat_idx=IDX["oxide_red"])
    finalize_mesh_obj("Caisson_Gate_Mesh", bm_g, mats, parent=gate_pivot, uv_scale=0.14)

    # 5. Gameplay & Destructibility Hooks
    create_empty("Dock_Berth", location=(0.0, 0.0, 0.0), parent=root, size=2.5)
    for idx_f, fpos in enumerate([(-14.5, -20.0, cope_z + 0.5), (14.5, 15.0, cope_z + 0.5), (0.0, -hl - 1.5, cope_z + 0.5)], 1):
        create_empty(f"Fire_Node_{idx_f}", location=fpos, parent=root, size=1.0)
    ruin_empty = create_empty("Ruin_Base", location=(0.0, 0.0, 0.0), parent=root, size=1.0)
    bm_r = bmesh.new()
    build_rubble_mound(bm_r, -16.5, -18.0, 4.5, 8.0, 1.8, IDX["rubble"], seed=601)
    build_rubble_mound(bm_r, 16.5, 22.0, 4.5, 8.0, 1.8, IDX["rubble"], seed=602)
    ruin_obj = finalize_mesh_obj("Ruin_Base_Mesh", bm_r, mats, parent=ruin_empty, uv_scale=0.20)
    ruin_obj.hide_viewport = True
    ruin_obj.hide_render = True

    return root


if __name__ == "__main__":
    clear_scene()
    root = build_drydock_graving()
    out_path = os.path.join(OUT_DIR, "drydock_graving.gltf")
    export_gltf(root, out_path)

    # Render with ocean cleanly seaward of caisson (-68.7m) and surrounding quay land around dock cutout!
    setup_studio_render(
        samples=52, res=(1280, 800), water_mode=True, water_y_max=-68.7,
        land_cutout=(-22.0, 22.0, -70.0, 75.0), land_z=2.65
    )
    render_camera("Cam_Drydock", loc=(-68.0, -108.0, 46.0), target=(2.0, 4.0, -2.0), lens=36.0,
                  out_png=os.path.join(ARTIFACT_DIR, "shipyard_1_drydock.png"))
