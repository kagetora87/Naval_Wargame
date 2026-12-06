"""Build Storage Silos of various types & sizes (ref1_fuel_silos.jpg & ref3 background):
1. silo_fuel_large.gltf  (32m diameter x 16.5m fuel storage tank with ribbed dome roof, spiral exterior
                          staircase + handrail, wind-girder walkway, concrete containment bund, pump skid & pipe rack)
2. silo_fuel_twin.gltf   (Twin 11m diameter fuel storage tanks in shared bund with crossover catwalk bridge & manifolds)
3. silo_bulk_tall.gltf   (Triple tall 26m industrial bulk/grain/water silos with rooftop conveyor headhouse & elevator tower)
"""
import os
import sys
import math
import bpy
import bmesh
from mathutils import Vector, Matrix

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from logistics_common import (
    REPO_ROOT, ARTIFACT_DIR, get_logistics_materials, clear_scene,
    create_empty, add_box, add_cylinder, finalize_mesh_obj,
    build_rubble_mound, export_gltf, setup_studio_render, render_camera
)

OUT_DIR = os.path.join(REPO_ROOT, "assets", "buildings", "silos")


def add_ribbed_tank_roof(bm, cx, cy, z_eave, radius, peak_h, roof_idx, steel_idx, n_ribs=24):
    """Add a smooth low-pitch ribbed conical/domed fuel tank roof with continuous flush radial ribs (ref1)."""
    h1 = peak_h * 0.62
    r1 = radius * 0.56
    add_cylinder(bm, (cx, cy, z_eave + h1 * 0.5), radius + 0.15, r1, h1, segments=48, mat_idx=roof_idx)
    add_cylinder(bm, (cx, cy, z_eave + h1 + (peak_h - h1) * 0.5), r1, 0.9, peak_h - h1, segments=48, mat_idx=roof_idx)
    # Continuous radial standing-seam ribs lying FLUSH along the 2-tier conical roof all the way to the center cupola!
    slope1 = math.atan2(h1, radius - r1)
    len1 = math.hypot(radius - r1, h1)
    r_mid1 = 0.5 * (radius + r1)
    z_mid1 = z_eave + 0.5 * h1 + 0.04
    slope2 = math.atan2(peak_h - h1, r1 - 0.9)
    len2 = math.hypot(r1 - 0.9, peak_h - h1)
    r_mid2 = 0.5 * (r1 + 0.9)
    z_mid2 = z_eave + h1 + 0.5 * (peak_h - h1) + 0.04
    for i in range(n_ribs):
        a = (i / n_ribs) * 2.0 * math.pi
        add_box(bm, (cx + math.cos(a) * r_mid1, cy + math.sin(a) * r_mid1, z_mid1),
                (len1, 0.11, 0.12), mat_idx=steel_idx, rot_euler=(0, slope1, a))
        add_box(bm, (cx + math.cos(a) * r_mid2, cy + math.sin(a) * r_mid2, z_mid2),
                (len2, 0.11, 0.12), mat_idx=steel_idx, rot_euler=(0, slope2, a))
    # Center pressure-vacuum relief vent cupola + gauge platform
    add_cylinder(bm, (cx, cy, z_eave + peak_h + 0.45), 1.15, 1.05, 0.90, segments=28, mat_idx=steel_idx)
    add_cylinder(bm, (cx, cy, z_eave + peak_h + 1.00), 1.45, 0.55, 0.34, segments=28, mat_idx=steel_idx)


def add_spiral_tank_stair(bm, cx, cy, radius, z_start, z_end, angle_start, angle_sweep,
                          steel_idx, trim_idx, steps=44):
    """Add an authentic exterior spiral staircase hugging the cylindrical tank wall with outer handrail."""
    r_stair = radius + 0.68
    r_rail = radius + 1.18
    for i in range(steps):
        t0 = i / float(steps)
        t1 = (i + 1) / float(steps)
        tm = 0.5 * (t0 + t1)
        a = angle_start + tm * angle_sweep
        z = z_start + tm * (z_end - z_start)
        # Stair tread + gusset bracket every 6 steps anchoring stair to tank shell
        tx, ty = cx + math.cos(a) * r_stair, cy + math.sin(a) * r_stair
        add_box(bm, (tx, ty, z), (1.05, 0.45, 0.08), mat_idx=trim_idx, rot_euler=(0, 0, a))
        if i % 6 == 0:
            bx, by = cx + math.cos(a) * (radius + 0.42), cy + math.sin(a) * (radius + 0.42)
            add_box(bm, (bx, by, z - 0.35), (0.85, 0.12, 0.55), mat_idx=steel_idx, rot_euler=(0, 0, a))
        # Outer handrail post every 3 steps
        if i % 3 == 0:
            px, py = cx + math.cos(a) * r_rail, cy + math.sin(a) * r_rail
            add_box(bm, (px, py, z + 0.58), (0.06, 0.06, 1.15), mat_idx=steel_idx)
        # Continuous angled stringer & top handrail segment
        a0 = angle_start + t0 * angle_sweep
        a1 = angle_start + t1 * angle_sweep
        z0 = z_start + t0 * (z_end - z_start)
        z1 = z_start + t1 * (z_end - z_start)
        p0 = Vector((cx + math.cos(a0) * r_rail, cy + math.sin(a0) * r_rail, z0))
        p1 = Vector((cx + math.cos(a1) * r_rail, cy + math.sin(a1) * r_rail, z1))
        dv = p1 - p0
        seg_l = dv.length
        yaw = math.atan2(dv.y, dv.x)
        pitch = -math.atan2(dv.z, math.hypot(dv.x, dv.y))
        mid = 0.5 * (p0 + p1)
        add_box(bm, mid + Vector((0, 0, -0.05)), (seg_l + 0.04, 0.07, 0.24), mat_idx=steel_idx, rot_euler=(0, pitch, yaw))
        add_box(bm, mid + Vector((0, 0, 1.12)), (seg_l + 0.04, 0.05, 0.05), mat_idx=steel_idx, rot_euler=(0, pitch, yaw))


def add_ring_railing(bm, cx, cy, z_deck, radius, steel_idx, segments=36):
    """Add circumferential safety railing around a tank roof rim or wind girder."""
    for i in range(segments):
        a0 = (i / segments) * 2.0 * math.pi
        a1 = ((i + 1) / segments) * 2.0 * math.pi
        x0, y0 = cx + math.cos(a0) * radius, cy + math.sin(a0) * radius
        x1, y1 = cx + math.cos(a1) * radius, cy + math.sin(a1) * radius
        add_box(bm, (x0, y0, z_deck + 0.58), (0.06, 0.06, 1.15), mat_idx=steel_idx)
        mx, my = 0.5 * (x0 + x1), 0.5 * (y0 + y1)
        sl = math.hypot(x1 - x0, y1 - y0)
        ang = math.atan2(y1 - y0, x1 - x0)
        add_box(bm, (mx, my, z_deck + 1.12), (sl + 0.03, 0.05, 0.05), mat_idx=steel_idx, rot_euler=(0, 0, ang))
        add_box(bm, (mx, my, z_deck + 0.62), (sl + 0.03, 0.04, 0.04), mat_idx=steel_idx, rot_euler=(0, 0, ang))


def build_silo_fuel_large(parent_loc=(0, 0, 0)):
    """Massive 32m diameter x 16.5m fuel storage tank with spiral stair, wind girder, bund wall & pipe manifold (ref1)."""
    md = get_logistics_materials()
    mnames = ["tank_steel", "steel_dark", "trim_grey", "concrete", "pipe_silver", "hazard_yellow", "paint_red", "rubble"]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("silo_fuel_large_Root", location=parent_loc)
    R = 16.0
    H = 13.0

    # 1. Foundation_Base (concrete pad + perimeter concrete containment bund wall)
    bm_f = bmesh.new()
    bw = 38.0
    add_box(bm_f, (0, 0, -0.35), (bw, bw, 0.90), mat_idx=IDX["concrete"])
    # Low concrete spill containment bund walls around perimeter
    bh = 1.45
    add_box(bm_f, (0, -bw * 0.5 + 0.25, bh * 0.5), (bw, 0.50, bh), mat_idx=IDX["concrete"])
    add_box(bm_f, (0, bw * 0.5 - 0.25, bh * 0.5), (bw, 0.50, bh), mat_idx=IDX["concrete"])
    add_box(bm_f, (-bw * 0.5 + 0.25, 0, bh * 0.5), (0.50, bw - 1.0, bh), mat_idx=IDX["concrete"])
    add_box(bm_f, (bw * 0.5 - 0.25, 0, bh * 0.5), (0.50, bw - 1.0, bh), mat_idx=IDX["concrete"])
    # Tank concrete ringwall footing
    add_cylinder(bm_f, (0, 0, 0.35), R + 0.65, R + 0.55, 0.70, segments=48, mat_idx=IDX["trim_grey"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root, smooth_angle_deg=42.0)

    # 2. Main Cylindrical Welded Tank Shell + Wind Girder + Spiral Staircase (Frag_Tank_Shell)
    bm_s = bmesh.new()
    add_cylinder(bm_s, (0, 0, 0.65 + H * 0.5), R, R, H, segments=48, mat_idx=IDX["tank_steel"])
    # Upper circumferential wind-girder walkway collar + safety railing
    add_cylinder(bm_s, (0, 0, 0.65 + H - 1.1), R + 0.85, R + 0.85, 0.28, segments=48, mat_idx=IDX["trim_grey"])
    add_ring_railing(bm_s, 0, 0, 0.65 + H - 0.96, R + 0.78, IDX["steel_dark"], segments=40)
    # Exterior spiral staircase wrapping 115 degrees from ground up to roof rim!
    add_spiral_tank_stair(bm_s, 0, 0, R, 0.4, 0.65 + H - 1.0, math.radians(-20), math.radians(-115),
                          IDX["steel_dark"], IDX["trim_grey"], steps=48)
    # Vertical fire-foam riser pipes well clear of spiral staircase (-20..-135 deg -> place at +30, +150, +210 deg!)
    for deg in (30, 150, 210):
        a = math.radians(deg)
        add_cylinder(bm_s, (math.cos(a) * (R + 0.28), math.sin(a) * (R + 0.28), 0.65 + H * 0.5),
                     0.14, 0.14, H, segments=12, mat_idx=IDX["paint_red"])
    # Bolted base cleanout manway hatch on front shell
    add_cylinder(bm_s, (4.8, -R + 0.25, 1.55), 0.68, 0.68, 0.55, segments=18,
                 mat_idx=IDX["trim_grey"], rot_euler=(math.pi * 0.5, 0, 0.30))
    finalize_mesh_obj("Frag_Tank_Shell", bm_s, mats, parent=root, origin_world=(0, 0, H * 0.5), smooth_angle_deg=42.0)

    # 3. Ribbed Domed Tank Roof (Frag_Tank_Roof)
    bm_r = bmesh.new()
    add_ribbed_tank_roof(bm_r, 0, 0, 0.65 + H, R, 3.2, IDX["tank_steel"], IDX["steel_dark"], n_ribs=28)
    add_ring_railing(bm_r, 0, 0, 0.65 + H + 0.05, R - 0.15, IDX["steel_dark"], segments=40)
    finalize_mesh_obj("Frag_Tank_Roof", bm_r, mats, parent=root, origin_world=(0, 0, 0.65 + H + 1.2), smooth_angle_deg=42.0)

    # 4. Detailed Bund Pump House + Flanged Pipe Manifold with Gate Valves & Grounded Elbows (Frag_Pump_Manifold)
    bm_p = bmesh.new()
    # Pump house with pitched overhanging metal roof, framed door, intake louvers & exhaust vent
    add_box(bm_p, (-6.8, -16.8, 1.85), (4.8, 3.4, 3.1), mat_idx=IDX["tank_steel"])
    add_box(bm_p, (-6.8, -16.8, 3.55), (5.3, 3.9, 0.28), mat_idx=IDX["steel_dark"], rot_euler=(-0.08, 0, 0))
    add_box(bm_p, (-7.8, -18.54, 1.45), (1.35, 0.12, 2.3), mat_idx=IDX["trim_grey"])
    add_box(bm_p, (-7.8, -18.58, 1.45), (1.12, 0.06, 2.1), mat_idx=IDX["steel_dark"])
    add_box(bm_p, (-5.6, -18.54, 2.05), (1.45, 0.12, 1.05), mat_idx=IDX["steel_dark"])
    # Three flanged manifold pipes with red gate valves & 90-deg grounded elbows descending into concrete valve pit!
    add_box(bm_p, (-0.8, -20.4, 0.25), (4.8, 2.2, 0.65), mat_idx=IDX["concrete"])
    for dx in (-2.2, -0.8, 0.6):
        add_cylinder(bm_p, (dx, -17.6, 2.2), 0.24, 0.24, 5.4, segments=16,
                     mat_idx=IDX["pipe_silver"], rot_euler=(math.pi * 0.5, 0, 0))
        # Bolted flanges & red gate valve handwheel
        add_cylinder(bm_p, (dx, -17.2, 2.2), 0.38, 0.38, 0.14, segments=16,
                     mat_idx=IDX["steel_dark"], rot_euler=(math.pi * 0.5, 0, 0))
        add_cylinder(bm_p, (dx, -17.2, 2.75), 0.30, 0.30, 0.08, segments=14, mat_idx=IDX["paint_red"])
        add_cylinder(bm_p, (dx, -17.2, 2.48), 0.06, 0.06, 0.52, segments=8, mat_idx=IDX["steel_dark"])
        # Vertical riser from tank + grounded elbow descending into valve pit (no mid-air dead ends!)
        add_cylinder(bm_p, (dx, -15.2, 1.4), 0.24, 0.24, 1.8, segments=16, mat_idx=IDX["pipe_silver"])
        add_cylinder(bm_p, (dx, -20.2, 1.2), 0.24, 0.24, 2.1, segments=16, mat_idx=IDX["pipe_silver"])
    # Pipe rack H-frame steel support
    add_box(bm_p, (-0.8, -19.2, 1.82), (4.4, 0.22, 0.22), mat_idx=IDX["steel_dark"])
    add_box(bm_p, (-2.8, -19.2, 1.05), (0.22, 0.22, 2.1), mat_idx=IDX["steel_dark"])
    add_box(bm_p, (1.2, -19.2, 1.05), (0.22, 0.22, 2.1), mat_idx=IDX["steel_dark"])
    finalize_mesh_obj("Frag_Pump_Manifold", bm_p, mats, parent=root, origin_world=(-2.0, -17.5, 1.8))

    rubble = build_rubble_mound("Rubble_Base", 30.0, 30.0, 3.8, mats, IDX["rubble"], IDX["steel_dark"], root, seed=501)
    create_empty("Pipe_Connect_0", (-0.8, -20.6, 2.2), (0, 0, math.pi), parent=root, size=2.0)
    create_empty("Hit_Center", (0, 0, 8.0), parent=root)
    create_empty("Fire_Socket_0", (0, 0, 14.0), parent=root)
    create_empty("Fire_Socket_1", (-8.0, -8.0, 10.0), parent=root)
    create_empty("Fire_Socket_2", (8.0, 6.0, 10.0), parent=root)
    create_empty("Smoke_Socket_0", (0, 0, 16.5), parent=root)
    return root, rubble


def build_silo_fuel_twin(parent_loc=(0, 0, 0)):
    """Twin 11m diameter fuel storage tanks in shared concrete bund with steel crossover bridge & pipes."""
    md = get_logistics_materials()
    mnames = ["tank_steel", "steel_dark", "trim_grey", "concrete", "pipe_silver", "hazard_yellow", "paint_red", "rubble"]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("silo_fuel_twin_Root", location=parent_loc)
    R = 5.5
    H = 9.5

    bm_f = bmesh.new()
    add_box(bm_f, (0, 0, -0.35), (29.0, 16.5, 0.90), mat_idx=IDX["concrete"])
    bh = 1.25
    add_box(bm_f, (0, -8.0, bh * 0.5), (29.0, 0.45, bh), mat_idx=IDX["concrete"])
    add_box(bm_f, (0, 8.0, bh * 0.5), (29.0, 0.45, bh), mat_idx=IDX["concrete"])
    add_box(bm_f, (-14.25, 0, bh * 0.5), (0.45, 16.0, bh), mat_idx=IDX["concrete"])
    add_box(bm_f, (14.25, 0, bh * 0.5), (0.45, 16.0, bh), mat_idx=IDX["concrete"])
    for tx in (-7.2, 7.2):
        add_cylinder(bm_f, (tx, 0, 0.30), R + 0.45, R + 0.40, 0.60, segments=40, mat_idx=IDX["trim_grey"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root, smooth_angle_deg=42.0)

    for tx, fname in [(-7.2, "Frag_Tank_L"), (7.2, "Frag_Tank_R")]:
        bm = bmesh.new()
        add_cylinder(bm, (tx, 0, 0.55 + H * 0.5), R, R, H, segments=44, mat_idx=IDX["tank_steel"])
        add_ribbed_tank_roof(bm, tx, 0, 0.55 + H, R, 1.85, IDX["tank_steel"], IDX["steel_dark"], n_ribs=18)
        add_ring_railing(bm, tx, 0, 0.55 + H + 0.05, R - 0.12, IDX["steel_dark"], segments=28)
        # Exterior access ladder on front (-Y)
        add_box(bm, (tx - 0.22, -R - 0.25, 0.55 + H * 0.5), (0.06, 0.06, H), mat_idx=IDX["steel_dark"])
        add_box(bm, (tx + 0.22, -R - 0.25, 0.55 + H * 0.5), (0.06, 0.06, H), mat_idx=IDX["steel_dark"])
        for rz in [1.0 + k * 0.45 for k in range(20)]:
            add_box(bm, (tx, -R - 0.25, rz), (0.44, 0.04, 0.04), mat_idx=IDX["steel_dark"])
        finalize_mesh_obj(fname, bm, mats, parent=root, origin_world=(tx, 0, H * 0.5), smooth_angle_deg=42.0)

    # Steel crossover catwalk bridge linking the two tank roofs + ground connecting pipe manifold
    bm_br = bmesh.new()
    bz = 0.55 + H + 0.15
    add_box(bm_br, (0, 0, bz), (4.6, 1.25, 0.14), mat_idx=IDX["trim_grey"])
    for sy in (-0.58, 0.58):
        add_box(bm_br, (0, sy, bz + 1.08), (4.6, 0.05, 0.05), mat_idx=IDX["steel_dark"])
        add_box(bm_br, (0, sy, bz + 0.58), (4.6, 0.04, 0.04), mat_idx=IDX["steel_dark"])
        for px in (-2.0, -0.7, 0.7, 2.0):
            add_box(bm_br, (px, sy, bz + 0.58), (0.05, 0.05, 1.12), mat_idx=IDX["steel_dark"])
    # Interconnecting ground pipe manifold
    add_cylinder(bm_br, (0, -4.5, 1.65), 0.20, 0.20, 14.0, segments=12,
                 mat_idx=IDX["pipe_silver"], rot_euler=(0, math.pi * 0.5, 0))
    add_cylinder(bm_br, (0, -7.2, 1.65), 0.22, 0.22, 5.4, segments=12,
                 mat_idx=IDX["pipe_silver"], rot_euler=(math.pi * 0.5, 0, 0))
    finalize_mesh_obj("Frag_Bridge_Pipes", bm_br, mats, parent=root, origin_world=(0, 0, bz))

    rubble = build_rubble_mound("Rubble_Base", 25.0, 13.0, 2.6, mats, IDX["rubble"], IDX["steel_dark"], root, seed=502)
    create_empty("Pipe_Connect_0", (0, -9.8, 1.65), (0, 0, math.pi), parent=root, size=2.0)
    create_empty("Hit_Center", (0, 0, 5.5), parent=root)
    create_empty("Fire_Socket_0", (-7.2, 0, 10.5), parent=root)
    create_empty("Fire_Socket_1", (7.2, 0, 10.5), parent=root)
    create_empty("Smoke_Socket_0", (0, 0, 12.0), parent=root)
    return root, rubble


def build_silo_bulk_tall(parent_loc=(0, 0, 0)):
    """Triple tall 26m industrial bulk/grain/water silos with rooftop conveyor headhouse & elevator tower (ref3 bg)."""
    md = get_logistics_materials()
    mnames = ["concrete_tower", "tank_steel", "steel_dark", "trim_grey", "concrete", "pipe_silver", "glass", "rubble"]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("silo_bulk_tall_Root", location=parent_loc)
    R = 3.8
    H = 21.0

    bm_f = bmesh.new()
    add_box(bm_f, (0, 0, -0.35), (27.5, 13.5, 0.90), mat_idx=IDX["concrete"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root)

    # 3 Tall Slip-Formed Concrete Bulk Silos in a row
    for sx, fname in [(-7.8, "Frag_Silo_0"), (0.0, "Frag_Silo_1"), (7.8, "Frag_Silo_2")]:
        bm = bmesh.new()
        add_cylinder(bm, (sx, 0, H * 0.5), R, R, H, segments=40, mat_idx=IDX["concrete_tower"])
        add_cylinder(bm, (sx, 0, H + 0.95), R + 0.12, 1.6, 1.9, segments=40, mat_idx=IDX["tank_steel"])
        for rz in (5.0, 10.5, 16.0, 20.8):
            add_cylinder(bm, (sx, 0, rz), R + 0.14, R + 0.14, 0.24, segments=40, mat_idx=IDX["trim_grey"])
        finalize_mesh_obj(fname, bm, mats, parent=root, origin_world=(sx, 0, H * 0.5), smooth_angle_deg=42.0)

    # Enclosed Rooftop Conveyor Headhouse Gallery + Detailed Elevator Leg Tower + Dust Cyclone & Caged Ladder!
    bm_hd = bmesh.new()
    add_box(bm_hd, (0, 0, H + 3.0), (22.5, 4.4, 2.9), mat_idx=IDX["tank_steel"])
    add_box(bm_hd, (0, 0, H + 4.60), (23.2, 4.9, 0.36), mat_idx=IDX["steel_dark"])
    # Rooftop safety handrails along headhouse gallery
    for sy in (-2.15, 2.15):
        add_box(bm_hd, (0, sy, H + 5.75), (22.4, 0.06, 0.06), mat_idx=IDX["steel_dark"])
        add_box(bm_hd, (0, sy, H + 5.25), (22.4, 0.05, 0.05), mat_idx=IDX["steel_dark"])
        for px in range(-10, 11, 2):
            add_box(bm_hd, (px, sy, H + 5.25), (0.06, 0.06, 1.1), mat_idx=IDX["steel_dark"])
    # Recessed industrial windows along headhouse front
    for wx in (-7.8, 0.0, 7.8):
        add_box(bm_hd, (wx, -2.24, H + 3.1), (3.4, 0.14, 1.15), mat_idx=IDX["trim_grey"])
        add_box(bm_hd, (wx, -2.29, H + 3.1), (3.1, 0.06, 0.92), mat_idx=IDX["glass"])
    # Side vertical elevator leg tower on right (+X = 12.6m) with ground door, framed windows, dust cyclone & ducting!
    add_box(bm_hd, (12.6, 0, 14.0), (3.8, 4.6, 28.0), mat_idx=IDX["concrete_tower"])
    add_box(bm_hd, (12.6, 0, 28.25), (4.3, 5.1, 0.48), mat_idx=IDX["steel_dark"])
    # Ground steel access door + canopy
    add_box(bm_hd, (12.6, -2.36, 1.45), (1.8, 0.14, 2.7), mat_idx=IDX["trim_grey"])
    add_box(bm_hd, (12.6, -2.41, 1.45), (1.5, 0.06, 2.45), mat_idx=IDX["steel_dark"])
    add_box(bm_hd, (12.6, -2.85, 3.05), (2.5, 0.95, 0.22), mat_idx=IDX["trim_grey"])
    # Multi-pane windows on elevator tower
    for wz in (7.5, 13.0, 18.5, 24.5):
        add_box(bm_hd, (12.6, -2.35, wz), (2.2, 0.16, 1.28), mat_idx=IDX["trim_grey"])
        add_box(bm_hd, (12.6, -2.41, wz), (1.9, 0.06, 1.04), mat_idx=IDX["glass"])
        add_box(bm_hd, (12.6, -2.44, wz), (0.06, 0.04, 1.04), mat_idx=IDX["trim_grey"])
    # Industrial cyclone dust collector mounted on side of elevator tower
    add_cylinder(bm_hd, (15.4, -0.5, 19.5), 1.05, 1.05, 3.4, segments=20, mat_idx=IDX["pipe_silver"])
    add_cylinder(bm_hd, (15.4, -0.5, 16.4), 0.22, 1.05, 2.8, segments=20, mat_idx=IDX["pipe_silver"])
    add_cylinder(bm_hd, (15.4, -0.5, 22.0), 0.42, 0.42, 1.8, segments=14, mat_idx=IDX["steel_dark"])
    for sx in (-7.8, 0.0, 7.8):
        add_cylinder(bm_hd, (sx, 0, H + 1.6), 0.34, 0.34, 2.2, segments=14, mat_idx=IDX["pipe_silver"])
    finalize_mesh_obj("Frag_Headhouse_Tower", bm_hd, mats, parent=root, origin_world=(4.0, 0, H + 2.5))

    rubble = build_rubble_mound("Rubble_Base", 24.0, 11.0, 3.5, mats, IDX["rubble"], IDX["steel_dark"], root, seed=503)
    create_empty("Hit_Center", (0, 0, 12.0), parent=root)
    create_empty("Fire_Socket_0", (0, 0, 22.0), parent=root)
    create_empty("Fire_Socket_1", (12.6, -1.5, 16.0), parent=root)
    create_empty("Smoke_Socket_0", (0, 0, 25.0), parent=root)
    return root, rubble


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    get_logistics_materials(force_regen=False)
    builders = [
        ("silo_fuel_large", build_silo_fuel_large),
        ("silo_fuel_twin", build_silo_fuel_twin),
        ("silo_bulk_tall", build_silo_bulk_tall),
    ]
    for name, fn in builders:
        clear_scene()
        root, _ = fn((0, 0, 0))
        export_gltf(root, os.path.join(OUT_DIR, f"{name}.gltf"))

    # Studio Showcase Renders
    clear_scene()
    setup_studio_render(samples=48, res_x=1280, res_y=800)
    for (_, fn), loc in zip(builders, [(-38.0, 0.0, 0.0), (4.0, 0.0, 0.0), (42.0, 0.0, 0.0)]):
        _, rubble = fn(loc)
        rubble.hide_render = True

    render_camera(
        os.path.join(ARTIFACT_DIR, "log_silos_1_lineup.png"),
        cam_pos=(6.0, -112.0, 36.0),
        target_pos=(2.0, 0.0, 10.0),
        lens=34.0,
    )
    render_camera(
        os.path.join(ARTIFACT_DIR, "log_silos_2_closeup.png"),
        cam_pos=(-14.0, -48.0, 18.0),
        target_pos=(-36.0, 0.0, 8.5),
        lens=36.0,
    )


if __name__ == "__main__":
    main()
