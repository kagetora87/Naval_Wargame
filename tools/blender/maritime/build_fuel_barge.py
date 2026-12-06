"""Build 36m Unmanned Flat-Deck Steel Harbor Fuel/Munitions Barge (fuel_barge_dumb.gltf) — Pass 2 AAA:
- 36m x 11.5m raked steel hull (oxide-red anti-fouling below waterline, black freeboard, dark non-skid deck)
- Interior steel bulwark knee-stays/brackets, bolted twin-horn mooring bitts, hanging torus rubber tire fenders on chains
- Bolted flanged cargo expansion trunks & hatches (gusset ribs, hinged lids, dog-bolts, P/V relief valves)
- Twin deck fuel piping manifolds terminating cleanly into bolted deck flange risers/strainer headers + midships
  cross-manifold with flanged T-joints, gate valves & spoked red handwheels (ZERO hatch clipping!)
- Detailed aft pump/control house (watertight door, intake louvers, exhaust muffler w/ rain cap, rooftop handrail)
  & realistic bow warping capstan with ratchet base & ribs + bow/stern navigation beacons (Beacon_Light)!
"""
import os
import sys
import math
import bpy
import bmesh

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from maritime_common import (
    OUT_DIR, ARTIFACT_DIR, get_maritime_materials, clear_scene,
    create_empty, add_box, add_cylinder, add_tube, finalize_mesh_obj,
    build_rubble_mound, export_gltf, setup_ocean_studio, render_camera
)


def _add_raked_hull_prism(bm, half_w, half_l, z_bot, z_top, rake_len, mat_idx=0):
    prof_yz = [
        (-half_l + rake_len, z_bot),
        (half_l - rake_len, z_bot),
        (half_l, z_top),
        (-half_l, z_top),
    ]
    vL = [bm.verts.new((-half_w, y, z)) for (y, z) in prof_yz]
    vR = [bm.verts.new((half_w, y, z)) for (y, z) in prof_yz]
    n = len(prof_yz)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((vL[i], vL[j], vR[j], vR[i])).material_index = mat_idx
    bm.faces.new(list(reversed(vL))).material_index = mat_idx
    bm.faces.new(vR).material_index = mat_idx


def _add_tire_fender(bm, x, y, z, sgn, rubber_idx, dark_idx):
    """Build a hanging rubber tire fender suspended by chain & padeye from the barge gunwale."""
    # Torus tire ring (12 segments around circle)
    r_maj, r_min = 0.34, 0.13
    for k in range(12):
        a0 = (k / 12.0) * 2.0 * math.pi
        a1 = ((k + 1) / 12.0) * 2.0 * math.pi
        p0 = (x, y + math.cos(a0) * r_maj, z + math.sin(a0) * r_maj)
        p1 = (x, y + math.cos(a1) * r_maj, z + math.sin(a1) * r_maj)
        add_tube(bm, p0, p1, r_min, 8, rubber_idx)
    # Chain & gunwale padeye strap
    add_tube(bm, (x, y, z + r_maj + 0.05), (x - sgn * 0.10, y, 2.25), 0.025, 6, dark_idx)
    add_box(bm, (x - sgn * 0.14, y, 2.26), (0.14, 0.18, 0.10), mat_idx=dark_idx)


def _add_spoked_handwheel(bm, x, y, z, r_wheel, red_idx, dark_idx):
    """Build a realistic spoked circular red valve handwheel on a gate-valve stem."""
    add_cylinder(bm, (x, y, z - 0.18), 0.10, 0.08, 0.24, segments=12, mat_idx=dark_idx)  # Valve bonnet
    add_cylinder(bm, (x, y, z - 0.02), 0.03, 0.03, 0.24, segments=8, mat_idx=dark_idx)   # Stem
    for k in range(10):
        a0 = (k / 10.0) * 2.0 * math.pi
        a1 = ((k + 1) / 10.0) * 2.0 * math.pi
        add_tube(bm, (x + math.cos(a0) * r_wheel, y + math.sin(a0) * r_wheel, z + 0.08),
                 (x + math.cos(a1) * r_wheel, y + math.sin(a1) * r_wheel, z + 0.08), 0.022, 6, red_idx)
    for k in range(4):
        a = (k / 4.0) * 2.0 * math.pi
        add_tube(bm, (x, y, z + 0.08), (x + math.cos(a) * r_wheel, y + math.sin(a) * r_wheel, z + 0.08), 0.016, 6, red_idx)


def build_fuel_barge_dumb(parent_loc=(0, 0, 0)):
    md = get_maritime_materials()
    mnames = [
        "hull_oxide", "hull_black", "steel_weathered", "steel_dark", "steel_galv",
        "buoy_red", "buoy_yellow", "rubber_black", "white_paint", "beacon_amber", "rubble"
    ]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("fuel_barge_dumb_Root", location=parent_loc)

    L = 36.0
    W = 11.5
    hl, hw = L * 0.5, W * 0.5
    deck_z = 1.80

    # 1. Hull_Base (Oxide-red lower hull, black freeboard, dark steel deck, bulwark knee-stays, bollards & tire fenders!)
    bm_h = bmesh.new()
    _add_raked_hull_prism(bm_h, hw, hl - 0.6, -1.90, 0.42, rake_len=2.8, mat_idx=IDX["hull_oxide"])
    _add_raked_hull_prism(bm_h, hw + 0.02, hl, 0.42, deck_z, rake_len=1.4, mat_idx=IDX["hull_black"])
    add_box(bm_h, (0.0, 0.0, deck_z + 0.04), (W - 0.35, L - 0.8, 0.08), mat_idx=IDX["steel_weathered"])
    # Perimeter steel bulwark coaming lip + yellow safety cap + interior knee-stay brackets every 3.5m!
    for sgn in (-1, 1):
        add_box(bm_h, (sgn * (hw - 0.12), 0.0, deck_z + 0.28), (0.20, L - 0.6, 0.48), mat_idx=IDX["hull_black"])
        add_box(bm_h, (sgn * (hw - 0.12), 0.0, deck_z + 0.54), (0.24, L - 0.6, 0.07), mat_idx=IDX["buoy_yellow"])
        for ky in range(-15, 16, 3):
            add_box(bm_h, (sgn * (hw - 0.34), float(ky), deck_z + 0.26), (0.28, 0.08, 0.40), mat_idx=IDX["steel_dark"])
    for sy in (-hl + 0.25, hl - 0.25):
        add_box(bm_h, (0.0, sy, deck_z + 0.28), (W, 0.22, 0.48), mat_idx=IDX["hull_black"])
    # 6 bolted twin-horn mooring bitts
    for sgn in (-1, 1):
        for by in (-14.5, 0.0, 14.5):
            add_box(bm_h, (sgn * (hw - 0.78), by, deck_z + 0.12), (0.55, 1.15, 0.10), mat_idx=IDX["steel_dark"])
            for dy in (-0.32, 0.32):
                add_cylinder(bm_h, (sgn * (hw - 0.78), by + dy, deck_z + 0.42), 0.14, 0.13, 0.54, segments=12, mat_idx=IDX["steel_dark"])
                add_cylinder(bm_h, (sgn * (hw - 0.78), by + dy, deck_z + 0.72), 0.18, 0.17, 0.08, segments=12, mat_idx=IDX["steel_dark"])
    # 10 hanging torus rubber tire fenders on chains
    for sgn in (-1, 1):
        for fy in (-12.0, -6.0, 0.0, 6.0, 12.0):
            _add_tire_fender(bm_h, sgn * (hw + 0.18), fy, 1.05, sgn, IDX["rubber_black"], IDX["steel_dark"])

    finalize_mesh_obj("Hull_Base", bm_h, mats, parent=root, uv_scale=0.14)

    # 2. Frag_Piping_Deck (6 flanged bolted cargo tank hatches, clean piping manifolds w/ deck risers & spoked handwheels,
    #    detailed aft pump house w/ door/louvers/handrail, ribbed bow capstan & nav beacon stanchions!)
    bm_d = bmesh.new()
    # 6 bolted flanged cargo expansion trunks & circular hinged hatches (positioned cleanly at Y=-10.0, -3.5, +8.5
    # so midships cross-manifold at Y=+2.5 has 100% clear unobstructed deck!)
    for sgn in (-1, 1):
        for ty in (-10.0, -3.5, 8.5):
            add_box(bm_d, (sgn * 3.1, ty, deck_z + 0.36), (2.2, 2.8, 0.56), mat_idx=IDX["steel_dark"])
            add_box(bm_d, (sgn * 3.1, ty, deck_z + 0.66), (2.34, 2.94, 0.06), mat_idx=IDX["steel_galv"])  # Bolted flange lip
            add_cylinder(bm_d, (sgn * 3.1, ty, deck_z + 0.80), 0.58, 0.58, 0.22, segments=18, mat_idx=IDX["steel_dark"])
            add_cylinder(bm_d, (sgn * 3.1, ty, deck_z + 0.94), 0.64, 0.60, 0.06, segments=18, mat_idx=IDX["buoy_red"])
            # P/V breather valve gooseneck beside hatch
            add_cylinder(bm_d, (sgn * 3.1 + sgn * 0.68, ty + 0.75, deck_z + 0.84), 0.09, 0.09, 0.36, segments=10, mat_idx=IDX["steel_galv"])

    # Twin longitudinal galvanized fuel header pipes terminating cleanly into bolted deck flange risers!
    for px in (-0.85, 0.85):
        add_cylinder(bm_d, (px, -1.0, deck_z + 0.62), 0.16, 0.16, 23.0, segments=16,
                     mat_idx=IDX["steel_galv"], rot_euler=(math.pi * 0.5, 0, 0))
        # Bolted deck flange risers at both ends (Y=-12.5 and Y=+10.5 — NEVER plunging nakedly into deck!)
        for ey in (-12.5, 10.5):
            add_cylinder(bm_d, (px, ey, deck_z + 0.36), 0.16, 0.16, 0.54, segments=14, mat_idx=IDX["steel_galv"])
            add_cylinder(bm_d, (px, ey, deck_z + 0.12), 0.28, 0.28, 0.08, segments=14, mat_idx=IDX["steel_dark"])
        for sy in (-10.0, -5.0, 0.0, 5.0, 8.5):
            add_box(bm_d, (px, sy, deck_z + 0.32), (0.34, 0.16, 0.48), mat_idx=IDX["steel_dark"])

    # Clear midships cross-ship shore-connection manifold at Y = +2.5m w/ drip tray, flanged T-joints & spoked handwheels!
    my = 2.5
    add_box(bm_d, (0.0, my, deck_z + 0.12), (8.8, 2.0, 0.16), mat_idx=IDX["steel_dark"])  # Spill containment drip tray
    for dy_p, m_pipe in [(-0.42, IDX["steel_galv"]), (0.42, IDX["buoy_yellow"])]:
        add_cylinder(bm_d, (0.0, my + dy_p, deck_z + 0.86), 0.15, 0.15, 8.4, segments=16,
                     mat_idx=m_pipe, rot_euler=(0, math.pi * 0.5, 0))
        # End shore-hose flanges
        for ex in (-4.2, 4.2):
            add_cylinder(bm_d, (ex, my + dy_p, deck_z + 0.86), 0.24, 0.24, 0.07, segments=14,
                         mat_idx=IDX["steel_dark"], rot_euler=(0, math.pi * 0.5, 0))
        for vx in (-3.2, -1.6, 1.6, 3.2):
            _add_spoked_handwheel(bm_d, vx, my + dy_p, deck_z + 1.18, 0.22, IDX["buoy_red"], IDX["steel_dark"])

    # Detailed aft cargo-pump & generator control house (Y = +14.2m) w/ watertight door, louvers, muffler & roof handrail!
    px, py = 0.0, 14.2
    add_box(bm_d, (px, py, deck_z + 1.05), (4.2, 3.0, 1.95), mat_idx=IDX["steel_dark"])
    add_box(bm_d, (px, py, deck_z + 2.08), (4.4, 3.2, 0.14), mat_idx=IDX["steel_galv"])
    # Watertight steel door facing forward (-Y) + side louver grilles
    add_box(bm_d, (px - 0.9, py - 1.52, deck_z + 0.98), (0.92, 0.10, 1.65), mat_idx=IDX["steel_galv"])
    add_box(bm_d, (px + 0.9, py - 1.52, deck_z + 1.15), (1.10, 0.10, 0.85), mat_idx=IDX["hull_black"])
    # Exhaust muffler stack w/ angled rain cap
    add_cylinder(bm_d, (px + 1.4, py + 0.5, deck_z + 2.55), 0.18, 0.18, 0.85, segments=14, mat_idx=IDX["steel_dark"])
    add_cylinder(bm_d, (px + 1.4, py + 0.5, deck_z + 3.25), 0.10, 0.10, 0.70, segments=12, mat_idx=IDX["steel_galv"])
    # Rooftop safety handrail around pump house
    for rz in (deck_z + 2.58, deck_z + 3.02):
        add_box(bm_d, (px, py - 1.48, rz), (4.1, 0.04, 0.04), mat_idx=IDX["buoy_yellow"])
        add_box(bm_d, (px, py + 1.48, rz), (4.1, 0.04, 0.04), mat_idx=IDX["buoy_yellow"])
        add_box(bm_d, (px - 2.02, py, rz), (0.04, 2.96, 0.04), mat_idx=IDX["buoy_yellow"])
        add_box(bm_d, (px + 2.02, py, rz), (0.04, 2.96, 0.04), mat_idx=IDX["buoy_yellow"])

    # Realistic bow warping capstan/windlass at Y = -15.2m (flanged ratchet base, ribbed drum, top cap & control stand!)
    add_cylinder(bm_d, (0.0, -15.2, deck_z + 0.16), 0.58, 0.54, 0.18, segments=16, mat_idx=IDX["steel_dark"])
    add_cylinder(bm_d, (0.0, -15.2, deck_z + 0.58), 0.34, 0.38, 0.68, segments=16, mat_idx=IDX["steel_galv"])
    add_cylinder(bm_d, (0.0, -15.2, deck_z + 0.96), 0.46, 0.44, 0.10, segments=16, mat_idx=IDX["steel_dark"])
    add_box(bm_d, (0.95, -15.2, deck_z + 0.55), (0.36, 0.36, 0.92), mat_idx=IDX["steel_dark"])  # Control stand

    # Bow & stern flanged navigation beacon stanchions (Beacon_Light at bow)
    for by in (-16.8, 16.8):
        add_cylinder(bm_d, (0.0, by, deck_z + 0.12), 0.20, 0.20, 0.08, segments=12, mat_idx=IDX["steel_dark"])
        add_cylinder(bm_d, (0.0, by, deck_z + 1.38), 0.065, 0.05, 2.48, segments=12, mat_idx=IDX["steel_galv"])
        add_cylinder(bm_d, (0.0, by, deck_z + 2.72), 0.12, 0.10, 0.22, segments=14, mat_idx=IDX["beacon_amber"])

    finalize_mesh_obj("Frag_Piping_Deck", bm_d, mats, parent=root, uv_scale=0.22)

    # 3. Gameplay & Destructibility Hooks
    create_empty("Beacon_Light", location=(0.0, -16.8, deck_z + 2.72), parent=root, size=0.6)
    create_empty("Fire_Node_1", location=(0.0, -4.0, deck_z + 0.8), parent=root, size=1.0)
    create_empty("Fire_Node_2", location=(0.0, 6.0, deck_z + 0.8), parent=root, size=1.0)
    ruin_empty = create_empty("Ruin_Base", location=(0.0, 0.0, 0.2), parent=root, size=1.0)
    bm_ru = bmesh.new()
    build_rubble_mound(bm_ru, 0.0, 0.0, 5.0, 10.0, 1.4, IDX["rubble"], seed=841)
    ruin_obj = finalize_mesh_obj("Ruin_Base_Mesh", bm_ru, mats, parent=ruin_empty, uv_scale=0.20)
    ruin_obj.hide_viewport = True
    ruin_obj.hide_render = True

    return root


if __name__ == "__main__":
    clear_scene()
    root = build_fuel_barge_dumb()
    export_gltf(root, os.path.join(OUT_DIR, "fuel_barge_dumb.gltf"))

    setup_ocean_studio(samples=48, res=(1280, 800), ocean_z=0.0)
    render_camera("Cam_Barge", loc=(-26.0, -32.0, 14.5), target=(0.0, 0.0, 1.8), lens=38.0,
                  out_png=os.path.join(ARTIFACT_DIR, "maritime_4_fuel_barge.png"))
