"""Build 60m+ Sloped Concrete Marine Railway Slipway & Wheeled Hull-Transfer Cradle (slipway_cradle.gltf) — Pass 2 AAA:
- 72m total sloped concrete marine railway ramp (extending deep underwater to Y=-48m so cradle never overhangs!)
- 72 closely-spaced railway ties (~0.95m pitch), twin steel I-rails with shiny crowns, and a central toothed
  anti-rollback pawl/ratchet rack
- Real welded steel truss hull-transfer cradle with 12 flanged steel rail wheel bogies clamped cleanly onto the rails,
  gusseted cross-girders, and adjustable keel & bilge cribbing blocks with diagonal screw-jack struts
- Heavy geared electric marine winch (wire-rope drum, gearbox, motor, brake) + tensioned haul cable & V-bridle shackle
- Properly enclosed gabled corrugated winch house with closed gable fascia, recessed 3x2 dark-framed industrial window,
  recessed steel personnel door with frame/handle, and stepped concrete embankment skirt
- Stepped concrete worker stairs with galvanized handrails flanking the ramp + mooring bollards & floodlights
- Cradle_Winch (0-1 translation along sloped rails, sweep-checked) + full destructibility!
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


def _add_truss_cradle(bm, slope_rad, yellow_idx, dark_idx, galv_idx, timber_idx, rail_idx):
    """Build a heavy welded steel truss hull-transfer cradle with 12 flanged steel wheel bogies riding on the rails."""
    # Local origin of Cradle_Mesh is at (0, 0, 0) on the sloped ramp centerline at ramp surface Z = 0
    # Cradle runs along local Y from -7.5m (seaward) to +7.5m (landward); ramp slopes upward in +Y at slope_rad.
    # Because the cradle's horizontal ship-support deck stays LEVEL while its runner frames follow the slope:
    # At local y, ramp surface height relative to cradle origin is z_rail(y) = y * tan(slope_rad).
    t_s = math.tan(slope_rad)
    deck_z = 2.65   # Horizontal upper keel/bilge beam deck height above cradle origin

    # 1. Twin sloped steel box-beam rail runners sitting directly atop the 12 flanged wheel bogies (X = +/-3.2m)
    runner_len = 15.2
    for sgn in (-1, 1):
        rx = sgn * 3.2
        # Main sloped runner I-beam along rail slope
        add_beam(bm, (rx, -7.4, -7.4 * t_s + 0.56), (rx, 7.4, 7.4 * t_s + 0.56), 0.34, mat_idx=yellow_idx)
        # 6 flanged steel wheel bogies per rail (12 total!) clamped cleanly onto the steel I-rail!
        for by in (-6.6, -4.0, -1.4, 1.4, 4.0, 6.6):
            bz = by * t_s
            # Bogie side cheeks
            add_box(bm, (rx - 0.24, by, bz + 0.36), (0.08, 1.15, 0.34), mat_idx=dark_idx, rot_euler=(slope_rad, 0, 0))
            add_box(bm, (rx + 0.24, by, bz + 0.36), (0.08, 1.15, 0.34), mat_idx=dark_idx, rot_euler=(slope_rad, 0, 0))
            # Twin flanged steel wheels inside each bogie sitting right on top of the rail (z = bz + 0.22)
            for wy in (-0.34, 0.34):
                wpy = by + wy * math.cos(slope_rad)
                wpz = bz + wy * math.sin(slope_rad) + 0.22
                add_cylinder(bm, (rx, wpy, wpz), 0.20, 0.20, 0.22, segments=14,
                             mat_idx=rail_idx, rot_euler=(0, math.pi * 0.5, 0))
                add_cylinder(bm, (rx - 0.12, wpy, wpz), 0.25, 0.25, 0.04, segments=14,
                             mat_idx=dark_idx, rot_euler=(0, math.pi * 0.5, 0))
                add_cylinder(bm, (rx + 0.12, wpy, wpz), 0.25, 0.25, 0.04, segments=14,
                             mat_idx=dark_idx, rot_euler=(0, math.pi * 0.5, 0))

    # 2. Horizontal steel upper hull-support truss & vertical/diagonal steel columns connecting runners to level deck
    # Longitudinal level upper girders (X = +/-3.2m & X = 0.0 centerline)
    for gx in (-3.2, 0.0, 3.2):
        add_box(bm, (gx, 0.0, deck_z), (0.34, 14.8, 0.38), mat_idx=yellow_idx)
    # 5 heavy transverse cross-girders + vertical columns + diagonal truss bracing + adjustable bilge cribs!
    for cy in (-6.4, -3.2, 0.0, 3.2, 6.4):
        rz = cy * t_s + 0.56
        col_h = max(0.35, deck_z - rz)
        # Lower tie-beam spanning between sloped runners
        add_box(bm, (0.0, cy, rz), (7.0, 0.28, 0.28), mat_idx=dark_idx)
        # Upper level transverse cross-girder spanning full 9.6m cradle width
        add_box(bm, (0.0, cy, deck_z), (9.6, 0.36, 0.36), mat_idx=yellow_idx)
        # Vertical H-beam columns from runners to level cross-girder
        for sgn in (-1, 1):
            add_box(bm, (sgn * 3.2, cy, rz + col_h * 0.5), (0.30, 0.30, col_h), mat_idx=dark_idx)
            # Diagonal steel truss knee-brace
            if col_h > 0.65:
                add_beam(bm, (sgn * 3.2, cy, rz + 0.15), (sgn * 1.4, cy, deck_z - 0.10), 0.16, mat_idx=yellow_idx)
            # Adjustable sliding bilge-block cradle + diagonal screw-jack strut on outer wings (X = +/-4.1m)
            add_box(bm, (sgn * 4.1, cy, deck_z + 0.65), (0.55, 0.72, 1.15), mat_idx=dark_idx)
            add_box(bm, (sgn * 3.95, cy, deck_z + 1.32), (0.95, 0.78, 0.34), mat_idx=timber_idx,
                    rot_euler=(0, sgn * 0.28, 0))
            add_beam(bm, (sgn * 4.65, cy, deck_z + 0.10), (sgn * 4.25, cy, deck_z + 1.15), 0.14, mat_idx=galv_idx)
        # Centerline hardwood keel block on each cross-girder
        add_box(bm, (0.0, cy, deck_z + 0.42), (1.35, 0.68, 0.48), mat_idx=timber_idx)

    # 3. Front steel drawbar & V-bridle shackle at landward end (Y = +7.4m)
    z_front = 7.4 * t_s + 0.56
    add_beam(bm, (-3.2, 7.4, z_front), (0.0, 9.2, z_front + 0.25), 0.18, mat_idx=dark_idx)
    add_beam(bm, (3.2, 7.4, z_front), (0.0, 9.2, z_front + 0.25), 0.18, mat_idx=dark_idx)
    add_cylinder(bm, (0.0, 9.25, z_front + 0.25), 0.24, 0.24, 0.20, segments=12, mat_idx=galv_idx)


def build_slipway_cradle(parent_loc=(0, 0, 0), winch_pos_01=0.35):
    md = get_shipyard_materials()
    mnames = [
        "concrete", "concrete_wet", "cladding", "timber", "steel_dark",
        "steel_galv", "rail_shiny", "crane_yellow", "oxide_red",
        "glass_dark", "light_glow", "cable_black", "rubble"
    ]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("slipway_cradle_Root", location=parent_loc)

    # Ramp geometry: 72m long marine railway descending at 5.5 degrees from landward head (Y=+24m, Z=+2.6m)
    # all the way deep underwater to Y=-48m (Z=-4.33m) so cradle stays 100% supported on tracks at all winch positions!
    slope_deg = 5.5
    slope_rad = math.radians(slope_deg)
    t_s = math.tan(slope_rad)
    y_top = 24.0
    z_top = 2.60
    y_bot = -48.0
    ramp_len = y_top - y_bot  # 72.0m
    ramp_mid_y = 0.5 * (y_top + y_bot)
    ramp_mid_z = z_top - (y_top - ramp_mid_y) * t_s

    # 1. Foundation_Ramp (Sloped concrete marine railway, 72 closely-spaced sleepers, twin I-rails, toothed pawl rack,
    #    stepped worker stairs w/ handrails, head pad & deep quay embankment skirt!)
    bm_r = bmesh.new()
    # Main sloped concrete marine railway bed (upper dry section + lower wet tidal/submerged section)
    # Upper dry section: Y = +24 to +2 (L=22m)
    y_u0, y_u1 = 2.0, y_top
    l_u = y_u1 - y_u0
    ym_u = 0.5 * (y_u0 + y_u1)
    zm_u = z_top - (y_top - ym_u) * t_s
    add_box(bm_r, (0.0, ym_u, zm_u - 0.85), (12.8, l_u / math.cos(slope_rad), 1.70),
            mat_idx=IDX["concrete"], rot_euler=(slope_rad, 0, 0))
    # Lower wet/submerged section: Y = +2 to -48 (L=50m)
    y_l0, y_l1 = y_bot, 2.0
    l_l = y_l1 - y_l0
    ym_l = 0.5 * (y_l0 + y_l1)
    zm_l = z_top - (y_top - ym_l) * t_s
    add_box(bm_r, (0.0, ym_l, zm_l - 0.85), (12.8, l_l / math.cos(slope_rad), 1.70),
            mat_idx=IDX["concrete_wet"], rot_euler=(slope_rad, 0, 0))

    # Concrete retaining curbs on both flanks of the sloped ramp
    for sgn in (-1, 1):
        add_box(bm_r, (sgn * 6.0, ramp_mid_y, ramp_mid_z + 0.15), (0.85, ramp_len / math.cos(slope_rad), 0.70),
                mat_idx=IDX["concrete"], rot_euler=(slope_rad, 0, 0))

    # 72 closely-spaced railway sleepers/ties (~0.95m pitch) + central anti-rollback toothed pawl rack!
    n_ties = 72
    for i in range(n_ties):
        ty = y_bot + 1.0 + i * ((ramp_len - 2.0) / (n_ties - 1))
        tz = z_top - (y_top - ty) * t_s
        add_box(bm_r, (0.0, ty, tz + 0.06), (8.2, 0.24, 0.14), mat_idx=IDX["timber"], rot_euler=(slope_rad, 0, 0))
        # Central pawl/ratchet tooth bar every sleeper
        add_box(bm_r, (0.0, ty, tz + 0.16), (0.42, 0.16, 0.12), mat_idx=IDX["steel_dark"], rot_euler=(slope_rad, 0, 0))

    # Twin steel I-rails (dark steel web + shiny wheel-contact crown) & central pawl track rails at X=+/-3.2m
    for sgn in (-1, 1):
        add_box(bm_r, (sgn * 3.2, ramp_mid_y, ramp_mid_z + 0.16), (0.20, ramp_len / math.cos(slope_rad), 0.16),
                mat_idx=IDX["steel_dark"], rot_euler=(slope_rad, 0, 0))
        add_box(bm_r, (sgn * 3.2, ramp_mid_y, ramp_mid_z + 0.25), (0.14, ramp_len / math.cos(slope_rad), 0.05),
                mat_idx=IDX["rail_shiny"], rot_euler=(slope_rad, 0, 0))
    # Central pawl rack side rails
    for sgn in (-1, 1):
        add_box(bm_r, (sgn * 0.24, ramp_mid_y, ramp_mid_z + 0.15), (0.08, ramp_len / math.cos(slope_rad), 0.12),
                mat_idx=IDX["steel_dark"], rot_euler=(slope_rad, 0, 0))

    # Stepped concrete worker stairs & galvanized safety handrail along starboard (+X = +7.0m) edge of upper/mid ramp!
    stair_steps = 28
    for i in range(stair_steps):
        sy = -6.0 + i * (30.0 / stair_steps)
        sz = z_top - (y_top - sy) * t_s
        add_box(bm_r, (7.0, sy, sz - 0.10), (1.35, 1.15, 0.55), mat_idx=IDX["concrete"])
    add_beam(bm_r, (7.58, -6.0, z_top - 30.0 * t_s + 1.15), (7.58, 24.0, z_top + 1.15), 0.055, mat_idx=IDX["steel_galv"])
    add_beam(bm_r, (7.58, -6.0, z_top - 30.0 * t_s + 0.60), (7.58, 24.0, z_top + 0.60), 0.045, mat_idx=IDX["steel_galv"])
    for k in range(0, 11):
        py = -6.0 + k * 3.0
        pz = z_top - (y_top - py) * t_s
        add_cylinder(bm_r, (7.58, py, pz + 0.62), 0.03, 0.03, 1.18, segments=8, mat_idx=IDX["steel_galv"])

    # Landward concrete head pad (Y = +24..+37m, Z = -2.0..+2.6m) with solid quay embankment skirt (never floats!)
    add_box(bm_r, (0.0, 30.5, 0.30), (16.4, 13.0, 4.60), mat_idx=IDX["concrete"])
    # Heavy cast-iron mooring bollards on head pad corners
    for sgn in (-1, 1):
        for by in (25.5, 34.5):
            add_cylinder(bm_r, (sgn * 6.8, by, z_top + 0.38), 0.22, 0.20, 0.72, segments=12, mat_idx=IDX["steel_dark"])
            add_cylinder(bm_r, (sgn * 6.8, by, z_top + 0.76), 0.28, 0.26, 0.10, segments=12, mat_idx=IDX["steel_dark"])
        # 2 floodlight stanchions on head pad illuminating slipway
        add_cylinder(bm_r, (sgn * 7.2, 27.5, z_top + 4.5), 0.16, 0.10, 9.0, segments=10, mat_idx=IDX["steel_galv"])
        add_box(bm_r, (sgn * 7.2, 27.2, z_top + 9.0), (0.85, 0.35, 0.32), mat_idx=IDX["steel_dark"], rot_euler=(0.45, 0, 0))
        add_box(bm_r, (sgn * 7.2, 27.02, z_top + 8.92), (0.72, 0.06, 0.22), mat_idx=IDX["light_glow"], rot_euler=(0.45, 0, 0))

    finalize_mesh_obj("Foundation_Ramp", bm_r, mats, parent=root, uv_scale=0.12)

    # 2. Frag_Winch_House (Properly enclosed corrugated winch house w/ closed gable, recessed 3x2 dark-framed window,
    #    personnel door, heavy geared electric marine winch & tensioned haul cable!)
    bm_w = bmesh.new()
    wh_y = 32.0
    wh_w, wh_l, wh_h = 8.4, 7.2, 4.4
    # Main corrugated steel winch house walls
    add_box(bm_w, (0.0, wh_y, z_top + wh_h * 0.5), (wh_w, wh_l, wh_h), mat_idx=IDX["cladding"])
    # Closed gable end triangles (stepped solid gable infill so ZERO black void exists under the roof ridge!)
    for step_i in range(6):
        frac = step_i / 6.0
        gw = wh_w * (1.0 - frac)
        gz = z_top + wh_h + frac * 1.15 + 0.10
        add_box(bm_w, (0.0, wh_y, gz), (gw, wh_l - 0.08, 0.22), mat_idx=IDX["cladding"])
    # Pitched ribbed steel roof slabs with crisp eave fascia trim
    roof_ang = math.radians(16.0)
    for sgn in (-1, 1):
        add_box(bm_w, (sgn * 2.35, wh_y, z_top + wh_h + 0.62), (4.95, wh_l + 0.9, 0.18),
                mat_idx=IDX["cladding"], rot_euler=(0, sgn * roof_ang, 0))
    add_box(bm_w, (0.0, wh_y, z_top + wh_h + 1.34), (0.48, wh_l + 0.96, 0.16), mat_idx=IDX["steel_dark"])
    # Roof exhaust vent hood
    add_box(bm_w, (1.8, wh_y + 1.0, z_top + wh_h + 1.25), (0.85, 0.85, 0.65), mat_idx=IDX["steel_galv"])

    # Recessed 3x2 dark-framed industrial observation window facing the slipway (-Y face of winch house!)
    win_y = wh_y - wh_l * 0.5 - 0.02
    add_box(bm_w, (0.0, win_y, z_top + 2.85), (3.6, 0.16, 1.45), mat_idx=IDX["steel_dark"])      # Outer steel frame
    add_box(bm_w, (0.0, win_y - 0.05, z_top + 2.85), (3.35, 0.08, 1.20), mat_idx=IDX["glass_dark"])  # Reflective dark glass
    # Steel window mullions (2 vertical + 1 horizontal) & angled rain hood
    for mx in (-1.1, 1.1):
        add_box(bm_w, (mx, win_y - 0.09, z_top + 2.85), (0.08, 0.08, 1.24), mat_idx=IDX["steel_dark"])
    add_box(bm_w, (0.0, win_y - 0.09, z_top + 2.85), (3.40, 0.08, 0.08), mat_idx=IDX["steel_dark"])
    add_box(bm_w, (0.0, win_y - 0.16, z_top + 3.62), (3.85, 0.36, 0.08), mat_idx=IDX["steel_dark"], rot_euler=(0.18, 0, 0))

    # Recessed steel personnel door with frame, threshold step & handle on starboard (+X) wall
    dx = wh_w * 0.5 + 0.02
    add_box(bm_w, (dx, wh_y - 1.2, z_top + 1.15), (0.14, 1.24, 2.30), mat_idx=IDX["steel_dark"])
    add_box(bm_w, (dx + 0.04, wh_y - 1.2, z_top + 1.15), (0.08, 1.04, 2.12), mat_idx=IDX["oxide_red"])
    add_box(bm_w, (dx + 0.10, wh_y - 1.56, z_top + 1.10), (0.08, 0.18, 0.05), mat_idx=IDX["steel_galv"])
    add_box(bm_w, (dx + 0.16, wh_y - 1.2, z_top + 2.38), (0.42, 1.48, 0.08), mat_idx=IDX["steel_dark"], rot_euler=(0, -0.15, 0))
    # Exterior electrical disconnect box beside door
    add_box(bm_w, (dx + 0.12, wh_y + 0.6, z_top + 1.45), (0.28, 0.65, 0.85), mat_idx=IDX["steel_galv"])

    # Heavy geared electric marine winch assembly on concrete plinth in front of winch house (Y = +26.4m)
    add_box(bm_w, (0.0, 26.4, z_top + 0.25), (4.6, 3.0, 0.50), mat_idx=IDX["concrete"])
    # Main grooved steel wire-rope hoist drum + flanged yellow cheeks
    add_cylinder(bm_w, (0.0, 26.4, z_top + 1.25), 0.88, 0.88, 2.4, segments=20,
                 mat_idx=IDX["steel_dark"], rot_euler=(0, math.pi * 0.5, 0))
    for sgn in (-1, 1):
        add_cylinder(bm_w, (sgn * 1.24, 26.4, z_top + 1.25), 1.18, 1.18, 0.12, segments=20,
                     mat_idx=IDX["crane_yellow"], rot_euler=(0, math.pi * 0.5, 0))
        # Heavy steel bearing pillow-block pedestals
        add_box(bm_w, (sgn * 1.52, 26.4, z_top + 0.90), (0.34, 1.30, 0.95), mat_idx=IDX["steel_dark"])
    # Geared reduction box & electric drive motor on starboard side of winch
    add_box(bm_w, (2.25, 26.4, z_top + 1.15), (0.95, 1.55, 1.30), mat_idx=IDX["steel_dark"])
    add_cylinder(bm_w, (2.30, 27.55, z_top + 1.10), 0.45, 0.45, 1.10, segments=14,
                 mat_idx=IDX["steel_galv"], rot_euler=(math.pi * 0.5, 0, 0))
    # Tensioned steel haul cable from winch drum down centerline to cradle drawbar + roller guide sheaves
    cradle_y = -24.0 + winch_pos_01 * 34.0   # 0 -> -24m (submerged lower ramp), 1 -> +10m (upper dry ramp)
    cradle_z = z_top - (y_top - cradle_y) * t_s
    drawbar_y = cradle_y + 9.25
    drawbar_z = cradle_z + 7.4 * t_s + 0.81
    add_beam(bm_w, (0.0, 25.4, z_top + 0.65), (0.0, drawbar_y, drawbar_z), 0.085, mat_idx=IDX["cable_black"])
    # Cable roller sheaves along upper ramp centerline
    for ry in (18.0, 10.0, 2.0):
        if ry > drawbar_y + 1.0:
            rz = z_top - (y_top - ry) * t_s
            add_cylinder(bm_w, (0.0, ry, rz + 0.34), 0.16, 0.16, 0.48, segments=12,
                         mat_idx=IDX["steel_galv"], rot_euler=(0, math.pi * 0.5, 0))

    finalize_mesh_obj("Frag_Winch_House", bm_w, mats, parent=root, uv_scale=0.18)

    # 3. Cradle_Winch (0-1 sliding hull-transfer cradle seated cleanly on the twin steel rails!)
    cradle_pivot = create_empty("Cradle_Winch", location=(0.0, cradle_y, cradle_z), parent=root, size=2.0)
    bm_c = bmesh.new()
    _add_truss_cradle(bm_c, slope_rad, IDX["crane_yellow"], IDX["steel_dark"],
                      IDX["steel_galv"], IDX["timber"], IDX["rail_shiny"])
    finalize_mesh_obj("Cradle_Mesh", bm_c, mats, parent=cradle_pivot, uv_scale=0.22)

    # 4. Destructibility Hooks
    for idx_f, fpos in enumerate([(0.0, 32.0, z_top + 2.0), (0.0, 26.4, z_top + 1.2)], 1):
        create_empty(f"Fire_Node_{idx_f}", location=fpos, parent=root, size=1.0)
    ruin_empty = create_empty("Ruin_Base", location=(0.0, 32.0, z_top), parent=root, size=1.0)
    bm_ru = bmesh.new()
    build_rubble_mound(bm_ru, 0.0, 0.0, 4.0, 3.8, 1.5, IDX["rubble"], seed=603)
    ruin_obj = finalize_mesh_obj("Ruin_Base_Mesh", bm_ru, mats, parent=ruin_empty, uv_scale=0.20)
    ruin_obj.hide_viewport = True
    ruin_obj.hide_render = True

    return root


if __name__ == "__main__":
    clear_scene()
    root = build_slipway_cradle(winch_pos_01=0.35)
    out_path = os.path.join(OUT_DIR, "slipway_cradle.gltf")
    export_gltf(root, out_path)

    # Waterline at Z=0 intersects ramp around Y=-3m; place coastal quay land cleanly behind headwall (Y >= +24m)
    setup_studio_render(
        samples=52, res=(1280, 800), water_mode=True, water_y_max=24.0,
        land_cutout=(-8.2, 8.2, 24.0, 37.0), land_z=2.45
    )
    render_camera("Cam_Slipway", loc=(-36.0, -40.0, 22.0), target=(0.0, 6.0, 1.5), lens=38.0,
                  out_png=os.path.join(ARTIFACT_DIR, "shipyard_2_slipway.png"))
