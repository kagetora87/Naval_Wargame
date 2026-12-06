"""Build 6x6 Heavy Military Aviation/Naval Fuel Tanker Truck (assets/vehicles/support/fuel_tanker_6x6.gltf):
- HEMTT M978-style 6x6 armored cab, heavy ladder chassis, exhaust stack, spare tire, mudflaps & 6 rigged wheels
  (Wheel_FL_Train / Wheel_FR_Train front steer + Wheel_L1..3_Roll / Wheel_R1..3_Roll driven roll!)
- Elliptical/cylindrical baffled military olive/tan steel fuel tank (5.6m L) w/ 4 reinforcing baffle bands,
  bolted tank saddle cradles, top grated catwalk + folding tubular safety railings + 3 domed fill hatches
- Side pump & metering cabinet with recessed dual coiled fuel hose reels, pressure valves, rear ladder,
  diamond red/white FLAMMABLE hazard placards & rear grounding reel!
"""
import os
import sys
import math
import bpy
import bmesh

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from support_common import (
    VEH_OUT_DIR, ARTIFACT_DIR, get_support_materials, clear_scene,
    create_empty, add_box, add_cylinder, add_sphere, add_tube, finalize_mesh_obj,
    build_hemtt_6x6_base, export_gltf, setup_apron_studio, render_camera
)


def build_fuel_tanker_6x6(parent_loc=(0, 0, 0), force_tex=True):
    md = get_support_materials(force_textures=force_tex)
    mnames = [
        "carc_olive", "carc_tan", "steel_chassis", "steel_dark", "steel_galv",
        "rubber_tire", "glass_cab", "hazard_red", "hazard_orange", "white_paint",
        "gse_yellow", "headlight_glow", "amber_beacon", "rubble"
    ]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("fuel_tanker_6x6_Root", location=parent_loc)

    # 1. Shared HEMTT 6x6 Armored Cab, Ladder Chassis & 6 Rigged Wheels (olive-drab primary!)
    build_hemtt_6x6_base(root, mats, IDX, body_mat_key="carc_olive")

    # 2. Frag_Fuel_Tank (Baffled elliptical steel fuel tank, saddles, top catwalk + railings, 3 fill domes,
    #    side pump/hose-reel cabinets, rear climb ladder & FLAMMABLE hazard placards!)
    bm = bmesh.new()
    ty_c = 1.48   # Tank center Y (Y in -1.25 .. +4.25m, 5.5m tank length)
    tz_c = 2.08   # Tank axis Z
    tank_l = 5.45
    r_tank = 1.02

    # 4 heavy steel tank saddle cradles bolted to ladder chassis rails
    for sy in (-0.85, 0.70, 2.25, 3.80):
        add_box(bm, (0.0, sy, 1.24), (1.72, 0.24, 0.42), mat_idx=IDX["steel_dark"])

    # Main cylindrical baffled military steel tank hull (smooth 36-segment!) + domed endcaps + 4 baffle bands!
    add_cylinder(bm, (0.0, ty_c, tz_c), r_tank, r_tank, tank_l, segments=36,
                 mat_idx=IDX["carc_olive"], rot_euler=(math.pi * 0.5, 0, 0))
    for end_y in (ty_c - tank_l * 0.5, ty_c + tank_l * 0.5):
        add_sphere(bm, (0.0, end_y, tz_c), r_tank, u_segs=36, v_segs=16,
                   mat_idx=IDX["carc_olive"], scale=(1.0, 0.34, 1.0))
    for by in (-0.45, 0.85, 2.15, 3.45):
        add_cylinder(bm, (0.0, by, tz_c), r_tank + 0.032, r_tank + 0.032, 0.14, segments=36,
                     mat_idx=IDX["steel_dark"], rot_euler=(math.pi * 0.5, 0, 0))

    # Top dark non-skid grated steel catwalk + 3 bolted fuel fill-dome manways + tubular steel safety handrails!
    top_z = tz_c + r_tank + 0.04
    add_box(bm, (0.0, ty_c, top_z), (1.18, tank_l - 0.35, 0.06), mat_idx=IDX["steel_chassis"])
    for fy in (ty_c - 1.65, ty_c, ty_c + 1.65):
        add_cylinder(bm, (0.0, fy, top_z + 0.12), 0.32, 0.30, 0.18, segments=20, mat_idx=IDX["steel_dark"])
        add_cylinder(bm, (0.0, fy, top_z + 0.23), 0.35, 0.33, 0.05, segments=20, mat_idx=IDX["steel_galv"])
    # Tubular side safety rails along tank catwalk
    for sgn in (-1, 1):
        rx = sgn * 0.62
        add_tube(bm, (rx, ty_c - 2.45, top_z + 0.38), (rx, ty_c + 2.45, top_z + 0.38), 0.022, 6, IDX["steel_dark"])
        for py in (ty_c - 2.4, ty_c - 0.8, ty_c + 0.8, ty_c + 2.4):
            add_tube(bm, (rx, py, top_z), (rx, py, top_z + 0.38), 0.020, 6, IDX["steel_dark"])

    # Side aviation refueling pump/metering cabinets w/ dual coiled black rubber hose reels (X = +/-1.08, Y = -0.35m)!
    for sgn in (-1, 1):
        cx = sgn * 0.96
        add_box(bm, (cx, -0.35, 1.48), (0.58, 1.55, 0.82), mat_idx=IDX["carc_tan"])
        # Recessed front pump panel & coiled black refueling hose reel
        add_box(bm, (cx + sgn * 0.26, -0.35, 1.48), (0.08, 1.32, 0.64), mat_idx=IDX["steel_dark"])
        add_cylinder(bm, (cx + sgn * 0.30, -0.62, 1.48), 0.26, 0.26, 0.14, segments=18,
                     mat_idx=IDX["rubber_tire"], rot_euler=(0, math.pi * 0.5, 0))
        add_cylinder(bm, (cx + sgn * 0.30, -0.05, 1.48), 0.22, 0.22, 0.14, segments=18,
                     mat_idx=IDX["gse_yellow"], rot_euler=(0, math.pi * 0.5, 0))
        # Red/white diamond FLAMMABLE hazard placard on tank mid-flank!
        add_box(bm, (sgn * (r_tank + 0.02), ty_c + 0.4, tz_c - 0.08), (0.04, 0.44, 0.44),
                mat_idx=IDX["white_paint"], rot_euler=(math.pi * 0.25, 0, 0))
        add_box(bm, (sgn * (r_tank + 0.03), ty_c + 0.4, tz_c - 0.08), (0.03, 0.36, 0.36),
                mat_idx=IDX["hazard_red"], rot_euler=(math.pi * 0.25, 0, 0))

    # Rear steel access climb ladder descending from tank catwalk to rear bumper + rear FLAMMABLE placard!
    rear_y = ty_c + tank_l * 0.5 + 0.36
    for lx in (-0.22, 0.22):
        add_tube(bm, (lx, rear_y + 0.04, 1.05), (lx, rear_y - 0.10, top_z + 0.35), 0.022, 6, IDX["steel_dark"])
    for kz in range(7):
        rz = 1.25 + kz * 0.30
        ry = rear_y + 0.02 - kz * 0.02
        add_tube(bm, (-0.22, ry, rz), (0.22, ry, rz), 0.016, 6, IDX["steel_galv"])
    add_box(bm, (-0.58, rear_y - 0.02, tz_c), (0.40, 0.04, 0.40), mat_idx=IDX["hazard_red"], rot_euler=(0, math.pi * 0.25, 0))

    finalize_mesh_obj("Frag_Fuel_Tank", bm, mats, parent=root, uv_scale=0.35)

    # 3. Destructibility Hooks
    create_empty("Fire_Node_1", location=(0.0, ty_c, tz_c + 0.4), parent=root, size=0.8)
    create_empty("Fire_Node_2", location=(0.0, -3.2, 2.2), parent=root, size=0.7)
    return root


if __name__ == "__main__":
    clear_scene()
    root = build_fuel_tanker_6x6(force_tex=False)
    export_gltf(root, os.path.join(VEH_OUT_DIR, "fuel_tanker_6x6.gltf"))

    setup_apron_studio(samples=48, res=(1280, 800))
    render_camera("Cam_Tanker", loc=(-8.8, -9.2, 4.4), target=(0.0, 0.2, 1.6), lens=42.0,
                  out_png=os.path.join(ARTIFACT_DIR, "support_1_fuel_tanker.png"))
