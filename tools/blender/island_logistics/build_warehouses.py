"""Build AAA Industrial Storage Warehouses (ref3_pier_warehouses.jpg):
1. warehouse_medium.gltf (24m x 36m x 10.2m — 2 wide drive-in vehicle loading bays with sliding doors)
2. warehouse_large.gltf  (34m x 56m x 11.8m — long port transit shed with 4 drive-in loading bays, canopy & vents)
Both feature spacious hollow lit interiors with exposed steel roof trusses, pallet storage racks along walls,
clear vehicle drive-in lanes (Park_Slot_0..N), anchored door tracks, protective yellow bollards, and full destructibility.
"""
import os
import sys
import math
import numpy as np
import bpy
import bmesh
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from logistics_common import (
    REPO_ROOT, ARTIFACT_DIR, get_logistics_materials, clear_scene,
    create_empty, add_box, add_cylinder, finalize_mesh_obj,
    build_rubble_mound, export_gltf, setup_studio_render, render_camera
)

OUT_DIR = os.path.join(REPO_ROOT, "assets", "buildings", "warehouses")


def add_gable_prism(bm, y_center, width, thickness, z_eave, z_ridge, mat_idx):
    hw, ht = width * 0.5, thickness * 0.5
    v_fl = bm.verts.new((-hw, y_center - ht, z_eave))
    v_fr = bm.verts.new((hw, y_center - ht, z_eave))
    v_ft = bm.verts.new((0.0, y_center - ht, z_ridge))
    v_bl = bm.verts.new((-hw, y_center + ht, z_eave))
    v_br = bm.verts.new((hw, y_center + ht, z_eave))
    v_bt = bm.verts.new((0.0, y_center + ht, z_ridge))
    for fv in [(v_fl, v_fr, v_ft), (v_br, v_bl, v_bt), (v_fl, v_ft, v_bt, v_bl), (v_fr, v_br, v_bt, v_ft), (v_bl, v_br, v_fr, v_fl)]:
        f = bm.faces.new(fv)
        f.material_index = mat_idx


def build_warehouse(variant_name, width, depth, eave_h, ridge_h, bay_xs, door_w, door_h,
                    parent_loc=(0, 0, 0), open_doors=False):
    """Build a destructible vehicle-entry industrial storage warehouse."""
    md = get_logistics_materials()
    mnames = [
        "wh_siding", "wh_roof", "bunker_conc", "concrete", "steel_dark", "trim_grey",
        "glass", "hazard_yellow", "light_bay", "crate_wood", "crate_olive", "paint_red", "rubble"
    ]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty(f"{variant_name}_Root", location=parent_loc)
    hw, hd = width * 0.5, depth * 0.5
    wall_t = 0.55

    # 1. Foundation_Base (concrete slab + front truck loading apron + painted interior vehicle drive-in lanes)
    bm_f = bmesh.new()
    apron_ext = 6.0
    add_box(bm_f, (0, -apron_ext * 0.5, -0.40), (width + 3.0, depth + apron_ext + 2.0, 0.80), mat_idx=IDX["concrete"])
    add_box(bm_f, (0, 0, 0.018), (width - 1.0, depth - 1.0, 0.036), mat_idx=IDX["concrete"])
    # Yellow vehicle drive-in guide lines & Park_Slot sockets for each loading bay!
    for i, bx in enumerate(bay_xs):
        add_box(bm_f, (bx, -1.5, 0.042), (0.24, depth * 0.82, 0.01), mat_idx=IDX["hazard_yellow"])
        add_box(bm_f, (bx, depth * 0.28, 0.042), (2.4, 0.30, 0.01), mat_idx=IDX["hazard_yellow"])
        # Protective yellow crash bollards positioned strictly OUTBOARD of sliding door travel envelope (ZERO clipping!)
        for sx in (-1, 1):
            add_cylinder(bm_f, (bx + sx * (door_w * 0.5 + 0.45), -hd - 1.05, 0.55), 0.12, 0.12, 1.1, segments=12, mat_idx=IDX["hazard_yellow"])
        create_empty(f"Park_Slot_{i}", (bx, 3.0, 0.04), (0, 0, math.pi), parent=root, size=2.0)
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root)

    # 2. Side Walls (Frag_Wall_L, Frag_Wall_R) — concrete lower dado + ribbed metal upper siding + clerestory windows
    dado_h = 3.2
    for side, sname in [(-1, "Frag_Wall_L"), (1, "Frag_Wall_R")]:
        bm = bmesh.new()
        wx = side * (hw - wall_t * 0.5)
        x_out = wx + side * (wall_t * 0.5)
        x_in = wx - side * (wall_t * 0.5)
        add_box(bm, (wx, 0, dado_h * 0.5), (wall_t, depth, dado_h), mat_idx=IDX["bunker_conc"])
        add_box(bm, (wx, 0, dado_h + (eave_h - dado_h) * 0.5), (wall_t, depth, eave_h - dado_h), mat_idx=IDX["wh_siding"])
        # Interior steel columns & concrete exterior pilasters
        n_bays = max(5, int(depth // 7))
        for b in range(n_bays + 1):
            py = -hd + 1.8 + b * ((depth - 3.6) / n_bays)
            add_box(bm, (x_out + side * 0.12, py, eave_h * 0.5), (0.28, 0.44, eave_h - 0.15), mat_idx=IDX["trim_grey"])
            add_box(bm, (x_in - side * 0.28, py, (eave_h - 0.8) * 0.5), (0.34, 0.30, eave_h - 0.8), mat_idx=IDX["trim_grey"])
        # High clerestory industrial ribbon windows
        n_win = max(4, int(depth // 7.5))
        for i in range(n_win):
            wy = -hd + 4.0 + i * ((depth - 8.0) / max(n_win - 1, 1))
            add_box(bm, (x_out + side * 0.08, wy, eave_h - 1.45), (0.18, 3.2, 1.35), mat_idx=IDX["trim_grey"])
            add_box(bm, (x_out + side * 0.14, wy, eave_h - 1.45), (0.06, 2.9, 1.12), mat_idx=IDX["glass"])
        # Side personnel service door + canopy
        add_box(bm, (x_out + side * 0.08, -hd + 4.2, 1.2), (0.16, 1.25, 2.3), mat_idx=IDX["steel_dark"])
        add_box(bm, (x_out + side * 0.48, -hd + 4.2, 2.55), (0.95, 2.0, 0.16), mat_idx=IDX["trim_grey"])
        finalize_mesh_obj(sname, bm, mats, parent=root, origin_world=(wx, 0, eave_h * 0.5))

    # 3. Back Wall (Frag_Wall_Back)
    bm_b = bmesh.new()
    by = hd - wall_t * 0.5
    add_box(bm_b, (0, by, dado_h * 0.5), (width, wall_t, dado_h), mat_idx=IDX["bunker_conc"])
    add_box(bm_b, (0, by, dado_h + (eave_h - dado_h) * 0.5), (width, wall_t, eave_h - dado_h), mat_idx=IDX["wh_siding"])
    add_gable_prism(bm_b, by, width, wall_t, eave_h, ridge_h, IDX["wh_siding"])
    # Rear steel loading door + awning
    add_box(bm_b, (0, hd + 0.08, 2.1), (4.2, 0.18, 4.0), mat_idx=IDX["steel_dark"])
    add_box(bm_b, (0, hd + 0.85, 4.35), (5.2, 1.7, 0.24), mat_idx=IDX["trim_grey"])
    finalize_mesh_obj("Frag_Wall_Back", bm_b, mats, parent=root, origin_world=(0, by, eave_h * 0.5))

    # 4. Front Loading Wall with Open Vehicle Bays & Overhanging Rain Canopy (Frag_Front_Wall)
    bm_fr = bmesh.new()
    fy = -hd + wall_t * 0.5
    # Build solid wall piers between and outside the vehicle door bays!
    intervals = []
    cur_x = -hw
    for bx in sorted(bay_xs):
        d0, d1 = bx - door_w * 0.5, bx + door_w * 0.5
        if d0 > cur_x + 0.1:
            intervals.append((cur_x, d0))
        cur_x = d1
    if hw > cur_x + 0.1:
        intervals.append((cur_x, hw))

    for x0, x1 in intervals:
        pw = x1 - x0
        pcx = 0.5 * (x0 + x1)
        add_box(bm_fr, (pcx, fy, dado_h * 0.5), (pw, wall_t, dado_h), mat_idx=IDX["bunker_conc"])
        add_box(bm_fr, (pcx, fy, dado_h + (door_h - dado_h) * 0.5), (pw, wall_t, door_h - dado_h), mat_idx=IDX["wh_siding"])

    # Upper front wall spanning above all vehicle bays + gable triangle
    add_box(bm_fr, (0, fy, door_h + (eave_h - door_h) * 0.5), (width, wall_t, eave_h - door_h), mat_idx=IDX["wh_siding"])
    add_gable_prism(bm_fr, fy, width, wall_t, eave_h, ridge_h, IDX["wh_siding"])
    # Continuous overhanging steel loading-dock rain canopy with diagonal steel tie-rods & overhead box track!
    add_box(bm_fr, (0, -hd - 1.35, door_h + 0.55), (width - 0.8, 2.75, 0.24), mat_idx=IDX["wh_roof"], rot_euler=(-0.08, 0, 0))
    for tx in np.linspace(-hw + 2.0, hw - 2.0, max(4, len(bay_xs) + 2)):
        add_box(bm_fr, (float(tx), -hd - 1.15, door_h + 1.25), (0.08, 2.35, 0.08), mat_idx=IDX["steel_dark"], rot_euler=(-0.55, 0, 0))
    add_box(bm_fr, (0, -hd - 0.32, door_h + 0.28), (width - 0.8, 0.65, 0.36), mat_idx=IDX["steel_dark"])
    for bx in bay_xs:
        add_box(bm_fr, (bx, -hd - 0.02, door_h + 0.04), (door_w, 0.10, 0.20), mat_idx=IDX["hazard_yellow"])
    finalize_mesh_obj("Frag_Front_Wall", bm_fr, mats, parent=root, origin_world=(0, fy, eave_h * 0.5))

    # 5. Bi-Parting Sliding Vehicle Loading Doors (staggered dual-track Y so open leaves never Z-fight!)
    for i, bx in enumerate(bay_xs):
        leaf_w = door_w * 0.5 + 0.12
        for side, s_lbl in [(-1, "L"), (1, "R")]:
            bm_d = bmesh.new()
            shift = (door_w * 0.44) if open_doors else 0.0
            dx = bx + side * (door_w * 0.25 + shift)
            # Stagger L and R tracks by 0.26m in Y so adjacent open door leaves pass cleanly on separate rails!
            dy = -hd - (0.18 if side < 0 else 0.44)
            add_box(bm_d, (dx, dy, door_h * 0.5 + 0.05), (leaf_w, 0.20, door_h - 0.08), mat_idx=IDX["steel_dark"])
            add_box(bm_d, (dx, dy - 0.11, 0.28), (leaf_w - 0.12, 0.05, 0.32), mat_idx=IDX["hazard_yellow"])
            add_box(bm_d, (dx, dy - 0.11, door_h * 0.52), (leaf_w, 0.06, 0.14), mat_idx=IDX["trim_grey"])
            finalize_mesh_obj(f"Door_Slide_{i}_{s_lbl}", bm_d, mats, parent=root, origin_world=(dx, dy, door_h * 0.5))

    # 6. Roof Halves (Frag_Roof_L, Frag_Roof_R) with dark standing-seam metal, exposed grey steel roof trusses,
    #    glowing high-bay interior lights, and rooftop ridge vents (ref3!)
    roof_slope = math.atan2(ridge_h - eave_h, hw)
    rafter_len = math.hypot(hw + 0.75, ridge_h - eave_h)
    n_trusses = max(5, int(depth // 7))
    for side, rname in [(-1, "Frag_Roof_L"), (1, "Frag_Roof_R")]:
        bm_r = bmesh.new()
        cx = side * (hw * 0.5 + 0.12)
        cz = 0.5 * (eave_h + ridge_h) + 0.22
        add_box(bm_r, (cx, 0, cz), (rafter_len, depth + 1.2, 0.30),
                mat_idx=IDX["wh_roof"], rot_euler=(0, side * roof_slope, 0))
        add_box(bm_r, (side * (hw + 0.58), 0, eave_h + 0.02), (0.24, depth + 1.3, 0.45), mat_idx=IDX["trim_grey"])
        # Low-profile dark metal ridge flashing (zero glaring white ridge box!)
        add_box(bm_r, (side * 0.20, 0, ridge_h + 0.32), (0.48, depth + 1.25, 0.16), mat_idx=IDX["steel_dark"])
        # Interior steel roof trusses & glowing LED high-bay lamps
        truss_z = eave_h - 0.55
        for t in range(1, n_trusses):
            ty = -hd + t * (depth / n_trusses)
            add_box(bm_r, (side * (hw * 0.5 - 0.3), ty, truss_z), (hw - 0.6, 0.24, 0.26), mat_idx=IDX["trim_grey"])
            add_box(bm_r, (side * (hw * 0.45), ty, truss_z - 0.24), (1.3, 0.55, 0.12), mat_idx=IDX["steel_dark"])
            add_box(bm_r, (side * (hw * 0.45), ty, truss_z - 0.32), (1.15, 0.44, 0.06), mat_idx=IDX["light_bay"])
        # Rectangular louvered industrial rooftop exhaust housings (matches ref3, zero cone pimples!)
        n_v = max(4, int(depth // 10))
        for v in range(n_v):
            vy = -hd + 5.0 + v * ((depth - 10.0) / max(n_v - 1, 1))
            vx = side * (hw * 0.32)
            vz = ridge_h - (ridge_h - eave_h) * 0.32 + 0.34
            add_box(bm_r, (vx, vy, vz), (1.45, 2.2, 0.52), mat_idx=IDX["steel_dark"])
            add_box(bm_r, (vx, vy, vz + 0.30), (1.65, 2.4, 0.12), mat_idx=IDX["wh_roof"])
        finalize_mesh_obj(rname, bm_r, mats, parent=root, origin_world=(cx, 0, cz))

    # 7. Detailed Multi-Tier Steel Pallet Racking & Stacked Cargo Crates/Drums along side walls!
    bm_st = bmesh.new()
    for side in (-1, 1):
        rx = side * (hw - 2.3)
        for py in range(int(-hd + 6), int(hd - 5), 5):
            # Vertical steel rack uprights + orange/yellow load crossbeams
            for dy in (-2.0, 2.0):
                for dx in (-1.0, 1.0):
                    add_box(bm_st, (rx + dx, py + dy, 2.25), (0.10, 0.10, 4.4), mat_idx=IDX["steel_dark"])
            add_box(bm_st, (rx, py, 2.15), (2.1, 4.1, 0.14), mat_idx=IDX["hazard_yellow"])
            add_box(bm_st, (rx, py, 4.15), (2.1, 4.1, 0.14), mat_idx=IDX["hazard_yellow"])
            # Wooden pallets + varied cargo crates & steel drums
            add_box(bm_st, (rx, py, 0.92), (1.75, 3.2, 1.55), mat_idx=IDX["crate_wood"])
            add_box(bm_st, (rx, py - 0.85, 3.00), (1.65, 1.45, 1.40), mat_idx=IDX["crate_olive"])
            add_cylinder(bm_st, (rx, py + 0.85, 2.75), 0.34, 0.34, 0.98, segments=12, mat_idx=IDX["paint_red"])
            add_cylinder(bm_st, (rx - 0.55, py + 0.85, 2.75), 0.34, 0.34, 0.98, segments=12, mat_idx=IDX["steel_dark"])
    finalize_mesh_obj("Interior_Cargo_Racks", bm_st, mats, parent=root, origin_world=(0, 0, 2.0))

    rubble = build_rubble_mound("Rubble_Base", width * 0.88, depth * 0.88, 3.0, mats, IDX["rubble"], IDX["steel_dark"], root, seed=601 + int(width))
    create_empty("Hit_Center", (0, 0, eave_h * 0.5), parent=root)
    create_empty("Fire_Socket_0", (0, -hd * 0.3, eave_h * 0.65), parent=root)
    create_empty("Fire_Socket_1", (0, hd * 0.3, eave_h * 0.65), parent=root)
    create_empty("Smoke_Socket_0", (0, 0, ridge_h + 0.5), parent=root)
    return root, rubble


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    specs = [
        # Lower transit-shed roof pitch matching ref3!
        ("warehouse_medium", 24.0, 36.0, 8.2, 9.6, [-5.2, 5.2], 6.4, 5.2),
        ("warehouse_large", 34.0, 56.0, 9.2, 10.8, [-9.5, 0.0, 9.5], 6.8, 5.5),
    ]
    for sp in specs:
        clear_scene()
        root, _ = build_warehouse(*sp, parent_loc=(0, 0, 0), open_doors=False)
        export_gltf(root, os.path.join(OUT_DIR, f"{sp[0]}.gltf"))

    # Studio Showcase Renders (with warm high-bay interior fill lights so open cargo racks & trusses read clearly!)
    clear_scene()
    setup_studio_render(samples=48, res_x=1280, res_y=800)
    _, r1 = build_warehouse(*specs[0], parent_loc=(-24.0, 0.0, 0.0), open_doors=False)
    _, r2 = build_warehouse(*specs[1], parent_loc=(22.0, 0.0, 0.0), open_doors=True)
    r1.hide_render = True
    r2.hide_render = True

    for ly in (-16.0, -4.0, 10.0):
        for lx in (12.0, 22.0, 32.0):
            ld = bpy.data.lights.new(f"WhBayLight_{lx}_{ly}", type="POINT")
            ld.energy = 12000.0
            ld.color = (1.0, 0.96, 0.88)
            ld.shadow_soft_size = 1.2
            lo = bpy.data.objects.new(f"WhBayLight_{lx}_{ly}", ld)
            lo.location = (lx, ly, 7.8)
            bpy.context.collection.objects.link(lo)

    render_camera(
        os.path.join(ARTIFACT_DIR, "log_warehouses_1_lineup.png"),
        cam_pos=(-6.0, -98.0, 32.0),
        target_pos=(2.0, 0.0, 6.0),
        lens=35.0,
    )
    render_camera(
        os.path.join(ARTIFACT_DIR, "log_warehouses_2_interior_open.png"),
        cam_pos=(18.0, -44.0, 4.2),
        target_pos=(22.0, 4.0, 4.0),
        lens=32.0,
    )


if __name__ == "__main__":
    main()
