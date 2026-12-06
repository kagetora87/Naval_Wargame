"""Build 45m x 24m x 18m Tall Open-Ended Naval Fabrication Gantry Shed (shipyard_gantry_shed.gltf) — Pass 2 AAA:
- Monumental 45m L x 24m W x 18m H open-ended steel shipyard assembly hall with weathered fine-ribbed steel cladding
- Realistic poured-concrete 2.2m stem wall + extended work apron with dual embedded transfer rails & yellow safety lines
- Recessed translucent ribbed polycarbonate clerestory skylight strips framed with steel flashing, vertical mullions
  every 3.0m & visible interior steel girts (ZERO solid white strip!)
- 7 full-span interior pitched Warren/Pratt steel roof trusses, purlins, wind bracing & high-bay LED luminaires
- Traveling double-girder yellow overhead bridge crane offset cleanly inside the hall (Y=-12.0m) on continuous steel
  runway I-beams & column corbels, complete with wheeled end trucks, rubber bumpers, catwalk railing, wheeled hoist
  trolley, grooved cable drum, 4-fall wire ropes, sheave pulley block & curved steel crane hook!
- Flashed louvered roof ventilation monitors with angled sheet-metal curbs, exterior H-beam pilasters, gutters &
  downspouts, recessed steel personnel man-doors with canopies, portal jamb bollards & electrical disconnect boxes
- Full destructibility (Foundation_Base + Frag_Walls_L/R + Frag_Roof + Frag_Bridge_Crane + Fire_Node_1..3 + Ruin_Base)!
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


def build_shipyard_gantry_shed(parent_loc=(0, 0, 0)):
    md = get_shipyard_materials()
    mnames = [
        "concrete", "cladding", "steel_dark", "steel_galv", "rail_shiny",
        "crane_yellow", "oxide_red", "skylight", "glass_dark", "light_glow",
        "cable_black", "rubble"
    ]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("shipyard_gantry_shed_Root", location=parent_loc)

    L = 45.0   # Y in -22.5 .. +22.5
    W = 24.0   # X in -12.0 .. +12.0
    H_eave = 15.2
    H_ridge = 18.6
    hw, hl = W * 0.5, L * 0.5
    plinth_h = 2.2
    runway_z = 12.6
    truss_ys = [-22.1, -14.8, -7.4, 0.0, 7.4, 14.8, 22.1]

    # 1. Foundation_Base (Extended concrete slab apron + embedded dual transfer-rail channels + portal safety bollards!)
    bm_f = bmesh.new()
    # Heavy concrete floor slab extending 6m beyond both open ends (Y = -28.5 .. +28.5)
    add_box(bm_f, (0.0, 0.0, -0.35), (W + 3.2, L + 12.0, 0.70), mat_idx=IDX["concrete"])
    # Embedded hull-block transfer rail channels & shiny steel rail crowns running through hall & aprons
    for rx in (-5.2, 5.2):
        add_box(bm_f, (rx, 0.0, 0.02), (0.50, L + 11.4, 0.04), mat_idx=IDX["steel_dark"])
        add_box(bm_f, (rx, 0.0, 0.06), (0.14, L + 11.2, 0.08), mat_idx=IDX["rail_shiny"])
    # Yellow floor safety aisle stripes flanking interior work bay
    for sx in (-8.8, 8.8):
        add_box(bm_f, (sx, 0.0, 0.015), (0.24, L + 8.0, 0.03), mat_idx=IDX["crane_yellow"])
    # Yellow-and-black steel pipe bollards protecting all 4 open portal jambs (human-scale landmark!)
    for sy in (-hl - 0.85, hl + 0.85):
        for sx in (-hw + 0.55, hw - 0.55):
            add_cylinder(bm_f, (sx, sy, 0.65), 0.14, 0.14, 1.30, segments=12, mat_idx=IDX["crane_yellow"])
            add_cylinder(bm_f, (sx, sy, 1.05), 0.145, 0.145, 0.22, segments=12, mat_idx=IDX["steel_dark"])
            add_cylinder(bm_f, (sx, sy, 1.32), 0.14, 0.10, 0.08, segments=12, mat_idx=IDX["crane_yellow"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root, uv_scale=0.06)

    # 2. Frag_Walls_L & Frag_Walls_R (Poured concrete stem wall, fine-ribbed cladding, recessed framed translucent
    #    skylight strip w/ vertical mullions, heavy steel columns, corbels, continuous crane runway I-beams,
    #    exterior pilasters, downspouts, man-doors w/ canopies & electrical boxes!)
    for side_name, sgn in (("Frag_Walls_L", -1), ("Frag_Walls_R", 1)):
        bm_w = bmesh.new()
        wx = sgn * (hw - 0.18)
        # Poured concrete 2.2m stem wall with chamfered cap
        add_box(bm_w, (wx, 0.0, plinth_h * 0.5), (0.44, L, plinth_h), mat_idx=IDX["concrete"])
        add_box(bm_w, (wx, 0.0, plinth_h + 0.08), (0.52, L + 0.12, 0.16), mat_idx=IDX["concrete"])

        # Lower ribbed steel cladding wall (Z = 2.36 .. 10.6m)
        add_box(bm_w, (wx, 0.0, 6.48), (0.28, L, 8.24), mat_idx=IDX["cladding"])
        # Upper ribbed steel cladding fascia above skylight (Z = 13.0 .. 15.2m)
        add_box(bm_w, (wx, 0.0, 14.10), (0.28, L, 2.20), mat_idx=IDX["cladding"])

        # Recessed translucent ribbed polycarbonate skylight band (Z = 10.6 .. 13.0m) FLUSH inside wall plane!
        add_box(bm_w, (wx, 0.0, 11.80), (0.10, L - 0.6, 2.32), mat_idx=IDX["skylight"])
        # Top & bottom dark steel window flashing channels
        add_box(bm_w, (wx, 0.0, 10.62), (0.36, L, 0.14), mat_idx=IDX["steel_dark"])
        add_box(bm_w, (wx, 0.0, 12.98), (0.36, L, 0.14), mat_idx=IDX["steel_dark"])
        # Interior steel horizontal girt visible through translucent skylight + vertical mullions every 3.0m!
        add_box(bm_w, (wx - sgn * 0.10, 0.0, 11.80), (0.08, L - 0.8, 0.14), mat_idx=IDX["steel_dark"])
        for k in range(16):
            my = -hl + 0.4 + k * ((L - 0.8) / 15.0)
            add_box(bm_w, (wx, my, 11.80), (0.22, 0.10, 2.36), mat_idx=IDX["steel_dark"])

        # 7 Heavy structural steel H-columns (interior + exterior pilaster flange), column corbels & downspouts
        for cy in truss_ys:
            # Main interior structural steel H-column
            add_box(bm_w, (sgn * (hw - 0.56), cy, H_eave * 0.5), (0.58, 0.48, H_eave), mat_idx=IDX["steel_dark"])
            # Exterior pilaster rib breaking up long facade cleanly
            add_box(bm_w, (sgn * (hw + 0.06), cy, H_eave * 0.5), (0.24, 0.34, H_eave), mat_idx=IDX["steel_dark"])
            # Heavy cantilevered steel corbel bracket supporting the crane runway girder at Z = runway_z
            add_box(bm_w, (sgn * (hw - 1.15), cy, runway_z - 0.72), (0.95, 0.44, 0.55), mat_idx=IDX["steel_dark"])
            add_beam(bm_w, (sgn * (hw - 0.65), cy, runway_z - 1.75), (sgn * (hw - 1.45), cy, runway_z - 0.85),
                     0.22, mat_idx=IDX["steel_dark"])
        # Galvanized rainwater downspouts on exterior facade (every second bay)
        for dy in (-14.8, 0.0, 14.8):
            add_cylinder(bm_w, (sgn * (hw + 0.24), dy + 0.42, H_eave * 0.5), 0.08, 0.08, H_eave - 0.4,
                         segments=10, mat_idx=IDX["steel_galv"])

        # Continuous heavy steel overhead bridge-crane runway I-beam & crane rail (Z = runway_z)
        add_box(bm_w, (sgn * (hw - 1.25), 0.0, runway_z - 0.22), (0.52, L - 0.4, 0.65), mat_idx=IDX["steel_dark"])
        add_box(bm_w, (sgn * (hw - 1.25), 0.0, runway_z + 0.16), (0.14, L - 0.6, 0.12), mat_idx=IDX["rail_shiny"])
        # Yellow crane runway end stops at both open portals
        for ey in (-hl + 0.55, hl - 0.55):
            add_box(bm_w, (sgn * (hw - 1.25), ey, runway_z + 0.45), (0.42, 0.48, 0.52), mat_idx=IDX["crane_yellow"])

        # Human-scale exterior steel personnel man-doors (2 per side) with rain canopies & electrical disconnect boxes!
        for door_y in (-11.0, 11.0):
            dx = sgn * (hw + 0.06)
            add_box(bm_w, (dx, door_y, 1.15), (0.14, 1.25, 2.30), mat_idx=IDX["steel_dark"])
            add_box(bm_w, (dx + sgn * 0.04, door_y, 1.15), (0.08, 1.05, 2.12), mat_idx=IDX["oxide_red"])
            add_box(bm_w, (dx + sgn * 0.35, door_y, 2.45), (0.85, 1.85, 0.10), mat_idx=IDX["steel_dark"],
                    rot_euler=(0, -sgn * 0.15, 0))
            # Electrical panel & welding manifold beside door
            add_box(bm_w, (dx + sgn * 0.12, door_y + 1.45, 1.55), (0.28, 0.72, 0.95), mat_idx=IDX["steel_galv"])

        # Portal jamb hazard chevrons (yellow/black industrial safety stripes on both open end columns!)
        for ey in (-hl + 0.24, hl - 0.24):
            for hz in (0.6, 1.8, 3.0):
                add_box(bm_w, (sgn * (hw - 0.56), ey, hz), (0.64, 0.54, 0.42), mat_idx=IDX["crane_yellow"])

        finalize_mesh_obj(side_name, bm_w, mats, parent=root, uv_scale=0.14)

    # 3. Frag_Roof (7 full-span pitched Warren/Pratt steel roof trusses, purlins, high-bay LEDs, fine-ribbed steel roof,
    #    translucent roof skylight panels, eave gutters & 3 flashed louvered roof ventilation monitors!)
    bm_rf = bmesh.new()
    pitch_rad = math.atan2(H_ridge - H_eave, hw)
    slope_w = math.hypot(hw, H_ridge - H_eave) + 0.95

    # 7 full-span interior pitched steel Warren/Pratt roof trusses!
    for ty in truss_ys:
        # Horizontal bottom tie chord (at Z = H_eave = 15.2m)
        add_box(bm_rf, (0.0, ty, H_eave), (W - 0.8, 0.24, 0.28), mat_idx=IDX["steel_dark"])
        # Pitched top chords
        add_beam(bm_rf, (-hw + 0.3, ty, H_eave + 0.15), (0.0, ty, H_ridge - 0.10), 0.26, mat_idx=IDX["steel_dark"])
        add_beam(bm_rf, (hw - 0.3, ty, H_eave + 0.15), (0.0, ty, H_ridge - 0.10), 0.26, mat_idx=IDX["steel_dark"])
        # Vertical & diagonal web struts inside each truss
        for kx in (-8.0, -4.0, 0.0, 4.0, 8.0):
            top_z = H_ridge - (abs(kx) / hw) * (H_ridge - H_eave) - 0.12
            if top_z > H_eave + 0.25:
                add_beam(bm_rf, (kx, ty, H_eave), (kx, ty, top_z), 0.15, mat_idx=IDX["steel_dark"])
        for kx0, kx1 in [(-8.0, -4.0), (-4.0, 0.0), (4.0, 0.0), (8.0, 4.0)]:
            z1 = H_ridge - (abs(kx1) / hw) * (H_ridge - H_eave) - 0.12
            add_beam(bm_rf, (kx0, ty, H_eave + 0.1), (kx1, ty, z1), 0.13, mat_idx=IDX["steel_dark"])
        # High-bay industrial LED luminaire fixtures suspended under interior trusses (prevents dark interior!)
        if abs(ty) < 20.0:
            for lx in (-6.0, 0.0, 6.0):
                add_box(bm_rf, (lx, ty, H_eave - 0.35), (0.75, 0.55, 0.16), mat_idx=IDX["steel_dark"])
                add_box(bm_rf, (lx, ty, H_eave - 0.45), (0.62, 0.42, 0.06), mat_idx=IDX["light_glow"])

    # Longitudinal roof purlins spanning all trusses
    for px in (-9.0, -5.5, -2.0, 2.0, 5.5, 9.0):
        pz = H_ridge - (abs(px) / hw) * (H_ridge - H_eave) - 0.08
        add_box(bm_rf, (px, 0.0, pz), (0.16, L, 0.18), mat_idx=IDX["steel_dark"])

    # Pitched ribbed steel roof decks (left & right slopes) + eave gutters + translucent roof skylight panels!
    for sgn in (-1, 1):
        add_box(bm_rf, (sgn * (hw * 0.5 + 0.18), 0.0, 0.5 * (H_eave + H_ridge) + 0.12),
                (slope_w, L + 1.1, 0.20), mat_idx=IDX["cladding"], rot_euler=(0, sgn * pitch_rad, 0))
        # Eave rainwater gutter along full 45m roof edge
        add_box(bm_rf, (sgn * (hw + 0.52), 0.0, H_eave - 0.05), (0.28, L + 1.1, 0.24), mat_idx=IDX["steel_galv"])
        # Translucent roof skylight strips inset along mid-slope
        for sky_y in (-11.1, 0.0, 11.1):
            add_box(bm_rf, (sgn * 5.8, sky_y, H_ridge - (5.8 / hw) * (H_ridge - H_eave) + 0.19),
                    (2.6, 5.2, 0.10), mat_idx=IDX["skylight"], rot_euler=(0, sgn * pitch_rad, 0))

    # Exact triangular gable pediment cladding at front (-Y) & rear (+Y) open portal tops (zero roof poke-through!)
    for gy in (-hl + 0.18, hl - 0.18):
        y0, y1 = gy - 0.12, gy + 0.12
        v0 = bm_rf.verts.new((-hw, y0, H_eave))
        v1 = bm_rf.verts.new((hw, y0, H_eave))
        v2 = bm_rf.verts.new((0.0, y0, H_ridge))
        v3 = bm_rf.verts.new((-hw, y1, H_eave))
        v4 = bm_rf.verts.new((hw, y1, H_eave))
        v5 = bm_rf.verts.new((0.0, y1, H_ridge))
        for fverts in [(v0, v1, v2), (v5, v4, v3), (v0, v3, v4, v1), (v1, v4, v5, v2), (v2, v5, v3, v0)]:
            face = bm_rf.faces.new(fverts)
            face.material_index = IDX["cladding"]
        # Crisp portal header fascia beam at Z = H_eave
        add_box(bm_rf, (0.0, gy, H_eave - 0.14), (W + 0.2, 0.42, 0.36), mat_idx=IDX["steel_dark"])

    # 3 Flashed louvered roof ventilation monitors along ridge with angled sheet-metal flashing curbs!
    for my in (-13.5, 0.0, 13.5):
        # Flashing curb skirt wrapping smoothly into pitched roof
        add_box(bm_rf, (0.0, my, H_ridge + 0.15), (4.6, 7.6, 0.85), mat_idx=IDX["steel_dark"])
        # Main louvered monitor housing
        add_box(bm_rf, (0.0, my, H_ridge + 1.05), (4.1, 7.0, 1.15), mat_idx=IDX["steel_galv"])
        # Horizontal dark steel louver blades along both flanks
        for sgn in (-1, 1):
            for lz in (H_ridge + 0.72, H_ridge + 1.02, H_ridge + 1.32):
                add_box(bm_rf, (sgn * 2.08, my, lz), (0.14, 6.4, 0.12), mat_idx=IDX["steel_dark"],
                        rot_euler=(0, sgn * 0.35, 0))
        # Pitched rain cap roof on monitor
        add_box(bm_rf, (0.0, my, H_ridge + 1.72), (4.8, 7.6, 0.22), mat_idx=IDX["steel_dark"])

    finalize_mesh_obj("Frag_Roof", bm_rf, mats, parent=root, uv_scale=0.14)

    # 4. Frag_Bridge_Crane (Double-girder yellow overhead traveling bridge crane offset CLEANLY INSIDE at Y=-12.0m,
    #    wheeled end trucks riding on both runway I-beams, maintenance catwalk, wheeled hoist trolley, grooved cable drum,
    #    4-fall wire ropes, multi-sheave pulley block & forged curved steel crane hook!)
    bm_cr = bmesh.new()
    cr_y = -12.0   # 10.5m inside the open portal so it clearly reads as a traveling bridge crane (NOT a door lintel!)
    span_x = W - 2.50  # 21.5m between runway beam centers (X = +/-10.75m)
    girder_z = runway_z + 0.92

    # Double yellow box-girder bridge beams (front & rear girders separated by 2.2m)
    for dy in (-1.10, 1.10):
        add_box(bm_cr, (0.0, cr_y + dy, girder_z), (span_x, 0.56, 1.15), mat_idx=IDX["crane_yellow"])
        # Top shiny rail on each girder for the traveling hoist trolley
        add_box(bm_cr, (0.0, cr_y + dy, girder_z + 0.62), (span_x - 0.8, 0.12, 0.10), mat_idx=IDX["rail_shiny"])

    # Maintenance catwalk deck & yellow safety handrail along rear girder
    add_box(bm_cr, (0.0, cr_y + 1.72, girder_z - 0.10), (span_x - 1.2, 0.68, 0.08), mat_idx=IDX["steel_dark"])
    add_box(bm_cr, (0.0, cr_y + 2.02, girder_z + 0.92), (span_x - 1.2, 0.05, 0.05), mat_idx=IDX["crane_yellow"])
    add_box(bm_cr, (0.0, cr_y + 2.02, girder_z + 0.42), (span_x - 1.2, 0.05, 0.05), mat_idx=IDX["crane_yellow"])
    for kx in range(-9, 10, 3):
        add_cylinder(bm_cr, (float(kx), cr_y + 2.02, girder_z + 0.44), 0.03, 0.03, 1.0, segments=8, mat_idx=IDX["crane_yellow"])

    # Wheeled steel end trucks riding directly on BOTH left & right runway rails (X = +/-10.75m) + rubber bumpers!
    for sgn in (-1, 1):
        ex = sgn * (hw - 1.25)
        add_box(bm_cr, (ex, cr_y, runway_z + 0.58), (0.62, 4.2, 0.68), mat_idx=IDX["crane_yellow"])
        # Rubber end bumpers
        for by in (-2.22, 2.22):
            add_cylinder(bm_cr, (ex, cr_y + by, runway_z + 0.55), 0.16, 0.14, 0.28, segments=10,
                         mat_idx=IDX["cable_black"], rot_euler=(math.pi * 0.5, 0, 0))
        # Twin flanged steel runway wheels per end truck
        for wy in (-1.55, 1.55):
            add_cylinder(bm_cr, (ex, cr_y + wy, runway_z + 0.36), 0.28, 0.28, 0.26, segments=14,
                         mat_idx=IDX["steel_dark"], rot_euler=(0, math.pi * 0.5, 0))

    # Wheeled overhead hoist trolley positioned at X = +2.8m along the double girders!
    tx = 2.8
    trolley_z = girder_z + 0.95
    add_box(bm_cr, (tx, cr_y, trolley_z), (2.4, 2.7, 0.55), mat_idx=IDX["steel_dark"])
    # 4 trolley wheels sitting on girder rails
    for wx in (-0.95, 0.95):
        for wy in (-1.10, 1.10):
            add_cylinder(bm_cr, (tx + wx, cr_y + wy, girder_z + 0.78), 0.18, 0.18, 0.16, segments=12,
                         mat_idx=IDX["rail_shiny"], rot_euler=(math.pi * 0.5, 0, 0))
    # Grooved steel wire-rope hoist drum & drive motor atop trolley
    add_cylinder(bm_cr, (tx, cr_y, trolley_z + 0.62), 0.44, 0.44, 1.55, segments=16,
                 mat_idx=IDX["steel_galv"], rot_euler=(0, math.pi * 0.5, 0))
    add_box(bm_cr, (tx - 1.15, cr_y, trolley_z + 0.55), (0.65, 0.72, 0.62), mat_idx=IDX["crane_yellow"])

    # 4-fall wire ropes descending from hoist drum to heavy yellow/black multi-sheave pulley block & curved steel hook!
    hook_block_z = 7.4
    for rx_o in (-0.36, 0.36):
        for ry_o in (-0.22, 0.22):
            add_beam(bm_cr, (tx + rx_o, cr_y + ry_o, trolley_z + 0.25),
                     (tx + rx_o * 0.65, cr_y + ry_o * 0.7, hook_block_z + 0.45), 0.04, mat_idx=IDX["cable_black"])
    # Heavy yellow-and-black sheave pulley block (chamfered industrial housing + visible steel sheaves)
    add_box(bm_cr, (tx, cr_y, hook_block_z), (0.95, 0.58, 1.05), mat_idx=IDX["crane_yellow"])
    add_box(bm_cr, (tx, cr_y, hook_block_z + 0.38), (1.02, 0.62, 0.18), mat_idx=IDX["steel_dark"])
    add_box(bm_cr, (tx, cr_y, hook_block_z - 0.38), (1.02, 0.62, 0.18), mat_idx=IDX["steel_dark"])
    # Swivel clevis shank + curved forged steel crane hook
    add_cylinder(bm_cr, (tx, cr_y, hook_block_z - 0.72), 0.12, 0.12, 0.45, segments=10, mat_idx=IDX["steel_dark"])
    add_beam(bm_cr, (tx, cr_y, hook_block_z - 0.92), (tx + 0.22, cr_y, hook_block_z - 1.25), 0.14, mat_idx=IDX["steel_dark"])
    add_beam(bm_cr, (tx + 0.22, cr_y, hook_block_z - 1.25), (tx - 0.05, cr_y, hook_block_z - 1.52), 0.14, mat_idx=IDX["steel_dark"])
    add_beam(bm_cr, (tx - 0.05, cr_y, hook_block_z - 1.52), (tx - 0.34, cr_y, hook_block_z - 1.28), 0.12, mat_idx=IDX["steel_dark"])

    finalize_mesh_obj("Frag_Bridge_Crane", bm_cr, mats, parent=root, uv_scale=0.25)

    # 5. Gameplay & Destructibility Hooks
    for idx_f, fpos in enumerate([(-6.0, -10.0, 2.0), (6.0, 10.0, 2.0), (0.0, 0.0, H_eave)], 1):
        create_empty(f"Fire_Node_{idx_f}", location=fpos, parent=root, size=1.0)
    ruin_empty = create_empty("Ruin_Base", location=(0.0, 0.0, 0.0), parent=root, size=1.0)
    bm_ru = bmesh.new()
    build_rubble_mound(bm_ru, -5.0, -8.0, 5.0, 6.0, 1.8, IDX["rubble"], seed=604)
    build_rubble_mound(bm_ru, 5.0, 8.0, 5.0, 6.0, 1.8, IDX["rubble"], seed=605)
    ruin_obj = finalize_mesh_obj("Ruin_Base_Mesh", bm_ru, mats, parent=ruin_empty, uv_scale=0.20)
    ruin_obj.hide_viewport = True
    ruin_obj.hide_render = True

    return root


if __name__ == "__main__":
    clear_scene()
    root = build_shipyard_gantry_shed()
    out_path = os.path.join(OUT_DIR, "shipyard_gantry_shed.gltf")
    export_gltf(root, out_path)

    setup_studio_render(samples=52, res=(1280, 800), water_mode=False)
    render_camera("Cam_GantryShed", loc=(34.0, -48.0, 17.5), target=(0.0, 0.0, 8.5), lens=38.0,
                  out_png=os.path.join(ARTIFACT_DIR, "shipyard_3_gantry_shed.png"))
