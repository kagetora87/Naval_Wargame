"""Build 6x6 Heavy Military Munitions & Missile Reload Truck (assets/vehicles/support/munitions_truck_6x6.gltf):
- Matching HEMTT-style 6x6 armored cab (tactical tan/olive), heavy ladder chassis, spare tire, mudflaps &
  6 rigged wheels (Wheel_FL_Train / Wheel_FR_Train front steer + Wheel_L1..3_Roll / Wheel_R1..3_Roll driven roll!)
- Heavy steel flatbed with low side rails, wooden/steel skids & 2 strapped NSM / YJ-83 armored missile reload
  canister pallets (boxy reinforced launch canisters w/ bolted endcaps, handling rings & ratchet tie-down straps!)
- Rear articulated hydraulic knuckle-boom crane mounted on Crane_Train (0-1 yaw pivot!) with chrome hydraulic
  rams, main boom, articulated jib arm, winch hook & rear hydraulic outrigger stabilizer legs!
"""
import os
import sys
import math
import bpy
import bmesh

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from support_common import (
    VEH_OUT_DIR, ARTIFACT_DIR, get_support_materials, clear_scene,
    create_empty, add_box, add_cylinder, add_tube, finalize_mesh_obj,
    build_hemtt_6x6_base, export_gltf, setup_apron_studio, render_camera
)


def _add_missile_canister_pallet(bm, cx, cy, base_z, olive_idx, dark_idx, galv_idx, yellow_idx, wood_idx, orange_idx):
    """Build a strapped NSM/YJ-83 armored missile reload canister on a heavy pallet skid (4.4m L x 0.92m W)."""
    # Wooden/steel forklift shipping pallet skid
    add_box(bm, (cx, cy, base_z + 0.07), (0.94, 4.45, 0.14), mat_idx=wood_idx)
    # Heavy steel shipping cradles (3 transverse U-saddles)
    for sy in (-1.55, 0.0, 1.55):
        add_box(bm, (cx, cy + sy, base_z + 0.22), (0.96, 0.16, 0.18), mat_idx=dark_idx)
    # Armored rectangular/chamfered NSM / YJ-83 missile launch canister body
    add_box(bm, (cx, cy, base_z + 0.66), (0.82, 4.35, 0.78), mat_idx=olive_idx)
    # Reinforced circumferential structural ribs + bolted front/rear frangible launch endcaps!
    for sy in (-1.75, -0.58, 0.58, 1.75):
        add_box(bm, (cx, cy + sy, base_z + 0.66), (0.87, 0.10, 0.83), mat_idx=dark_idx)
    for ey in (-2.19, 2.19):
        add_box(bm, (cx, cy + ey, base_z + 0.66), (0.86, 0.08, 0.82), mat_idx=dark_idx)
        add_box(bm, (cx, cy + ey + (0.03 if ey > 0 else -0.03), base_z + 0.66), (0.64, 0.04, 0.60), mat_idx=galv_idx)
    # Yellow live-ordnance tactical band + heavy orange ratchet tie-down straps locking canister to flatbed!
    add_box(bm, (cx, cy - 1.15, base_z + 0.66), (0.84, 0.22, 0.80), mat_idx=yellow_idx)
    for sy in (-1.2, 1.2):
        add_box(bm, (cx, cy + sy, base_z + 0.58), (0.90, 0.08, 0.98), mat_idx=orange_idx)


def build_munitions_truck_6x6(parent_loc=(0, 0, 0), crane_yaw_01=0.08, force_tex=False):
    md = get_support_materials(force_textures=force_tex)
    mnames = [
        "carc_tan", "carc_olive", "steel_chassis", "steel_dark", "steel_galv",
        "chrome_ram", "rubber_tire", "glass_cab", "hazard_red", "hazard_orange",
        "gse_yellow", "wood_pallet", "headlight_glow", "amber_beacon", "rubble"
    ]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("munitions_truck_6x6_Root", location=parent_loc)

    # 1. Shared HEMTT 6x6 Armored Cab, Ladder Chassis & 6 Rigged Wheels (tactical tan primary!)
    build_hemtt_6x6_base(root, mats, IDX, body_mat_key="carc_tan")

    # 2. Frag_Cargo_Bed (Heavy steel flatbed, headache rack, stake sides, outriggers & 2 NSM/YJ-83 canister pallets!)
    bm_b = bmesh.new()
    bed_z = 1.22
    # Main steel cargo flatbed (Y = -1.35 .. +3.55m, 4.9m bed ahead of rear crane!)
    add_box(bm_b, (0.0, 1.10, bed_z), (2.48, 4.90, 0.16), mat_idx=IDX["steel_dark"])
    # Forward armored headache rack behind cab/spare tire
    add_box(bm_b, (0.0, -1.30, bed_z + 0.82), (2.44, 0.12, 1.50), mat_idx=IDX["steel_dark"])
    # Low hinged steel side drop-boards along cargo bed
    for sgn in (-1, 1):
        add_box(bm_b, (sgn * 1.22, 1.10, bed_z + 0.34), (0.08, 4.82, 0.52), mat_idx=IDX["carc_tan"])
        for py in (-1.15, 0.35, 1.85, 3.35):
            add_box(bm_b, (sgn * 1.24, py, bed_z + 0.36), (0.12, 0.10, 0.58), mat_idx=IDX["steel_dark"])

    # 2 Strapped NSM / YJ-83 Missile Reload Canister Pallets side-by-side on the flatbed!
    for cx in (-0.56, 0.56):
        _add_missile_canister_pallet(bm_b, cx, 1.12, bed_z + 0.08, IDX["carc_olive"], IDX["steel_dark"],
                                     IDX["steel_galv"], IDX["gse_yellow"], IDX["wood_pallet"], IDX["hazard_orange"])

    # Rear crane mounting pedestal sub-frame & stowed hydraulic outrigger stabilizer legs (Y = +4.05m)
    add_box(bm_b, (0.0, 4.05, bed_z), (2.46, 0.96, 0.36), mat_idx=IDX["steel_dark"])
    for sgn in (-1, 1):
        add_box(bm_b, (sgn * 1.28, 4.05, bed_z - 0.12), (0.22, 0.24, 0.72), mat_idx=IDX["gse_yellow"])
        add_box(bm_b, (sgn * 1.28, 4.05, bed_z - 0.50), (0.34, 0.34, 0.08), mat_idx=IDX["steel_dark"])

    finalize_mesh_obj("Frag_Cargo_Bed", bm_b, mats, parent=root, uv_scale=0.35)

    # 3. Crane_Train (0-1 yaw articulated hydraulic knuckle-boom crane mounted at rear Y=+4.05m!)
    crane_pivot = create_empty("Crane_Train", location=(0.0, 4.05, bed_z + 0.22), parent=root, size=0.8)
    crane_pivot.rotation_euler = (0.0, 0.0, crane_yaw_01 * 2.0 * math.pi)
    bm_c = bmesh.new()
    # Slewing turret column & hydraulic control valve bank
    add_cylinder(bm_c, (0.0, 0.0, 0.14), 0.44, 0.40, 0.28, segments=16, mat_idx=IDX["steel_dark"])
    add_box(bm_c, (0.0, 0.0, 0.78), (0.48, 0.52, 1.05), mat_idx=IDX["carc_tan"])
    # Main primary boom angling up & forward-left + shiny chrome hydraulic lift cylinder!
    p_base = (0.0, 0.0, 1.24)
    p_knuckle = (-0.85, -1.55, 2.38)
    p_tip = (-1.65, -3.10, 2.10)
    add_tube(bm_c, p_base, p_knuckle, 0.14, 10, IDX["carc_tan"])
    # Hydraulic lift cylinder (dark barrel + bright chrome piston rod!)
    add_tube(bm_c, (0.0, -0.22, 0.42), (-0.42, -0.82, 1.55), 0.075, 10, IDX["steel_dark"])
    add_tube(bm_c, (-0.42, -0.82, 1.55), (-0.64, -1.18, 2.02), 0.048, 10, IDX["chrome_ram"])
    # Knuckle pivot pin & articulated outer jib boom + chrome jib cylinder
    add_cylinder(bm_c, p_knuckle, 0.16, 0.16, 0.40, segments=12, mat_idx=IDX["steel_dark"], rot_euler=(0, math.pi * 0.5, 0))
    add_tube(bm_c, p_knuckle, p_tip, 0.11, 10, IDX["gse_yellow"])
    add_tube(bm_c, (-0.52, -0.95, 2.15), (-1.22, -2.30, 2.32), 0.055, 8, IDX["chrome_ram"])
    # Suspended multi-sheave crane pulley block & forged curved steel hook (NO raw yellow cube!)
    hx, hy, hz = p_tip[0], p_tip[1], p_tip[2] - 0.55
    add_tube(bm_c, (p_tip[0] - 0.04, p_tip[1], p_tip[2]), (hx - 0.04, hy, hz + 0.12), 0.016, 6, IDX["steel_dark"])
    add_tube(bm_c, (p_tip[0] + 0.04, p_tip[1], p_tip[2]), (hx + 0.04, hy, hz + 0.12), 0.016, 6, IDX["steel_dark"])
    add_box(bm_c, (hx, hy, hz), (0.16, 0.12, 0.22), mat_idx=IDX["gse_yellow"])
    add_cylinder(bm_c, (hx, hy, hz - 0.16), 0.032, 0.032, 0.12, segments=10, mat_idx=IDX["steel_dark"])
    add_tube(bm_c, (hx, hy, hz - 0.22), (hx + 0.08, hy, hz - 0.34), 0.026, 8, IDX["steel_dark"])
    add_tube(bm_c, (hx + 0.08, hy, hz - 0.34), (hx - 0.04, hy, hz - 0.42), 0.026, 8, IDX["steel_dark"])
    add_tube(bm_c, (hx - 0.04, hy, hz - 0.42), (hx - 0.12, hy, hz - 0.32), 0.022, 8, IDX["steel_dark"])
    finalize_mesh_obj("Crane_Boom_Mesh", bm_c, mats, parent=crane_pivot, uv_scale=0.40)

    # 4. Destructibility Hooks
    create_empty("Fire_Node_1", location=(0.0, 1.1, 2.2), parent=root, size=0.8)
    create_empty("Fire_Node_2", location=(0.0, -3.2, 2.2), parent=root, size=0.7)
    return root


if __name__ == "__main__":
    clear_scene()
    root = build_munitions_truck_6x6(crane_yaw_01=0.06, force_tex=False)
    export_gltf(root, os.path.join(VEH_OUT_DIR, "munitions_truck_6x6.gltf"))

    setup_apron_studio(samples=48, res=(1280, 800))
    render_camera("Cam_Munitions", loc=(-9.2, -9.0, 4.6), target=(0.0, 0.4, 1.8), lens=40.0,
                  out_png=os.path.join(ARTIFACT_DIR, "support_2_munitions_truck.png"))
