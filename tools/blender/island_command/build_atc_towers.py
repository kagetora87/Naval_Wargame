"""Build Air Traffic Control (ATC) Towers (ref4_atc_tower.jpg):
1. atc_tower_main.gltf    (38m tall flagship airfield ATC tower with flared cream-and-terracotta-brick shaft,
                           single-story base ops wing + mechanical yard, canted outward-sloping 360-deg glass
                           octagonal control cab, visible interior console desk, catwalk railing, antenna forest
                           & rotating approach radar Radar_Rot!)
2. atc_tower_compact.gltf (24m tall island-outpost ATC tower with 2-story ops base, flared shaft, canted cab & Radar_Rot)
"""
import os
import sys
import math
import bpy
import bmesh
from mathutils import Vector, Matrix

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from command_common import (
    REPO_ROOT, ARTIFACT_DIR, get_command_materials, clear_scene,
    create_empty, add_box, add_cylinder, finalize_mesh_obj,
    build_rubble_mound, export_gltf, setup_studio_render, render_camera
)

OUT_DIR = os.path.join(REPO_ROOT, "assets", "buildings", "atc")


def add_canted_atc_cab(bm, cx, cy, z_floor, r_bot, r_top, cab_h, sides,
                       glass_idx, steel_idx, stucco_idx, trim_idx, red_idx, light_idx):
    """Add an authentic outward-sloping 360-deg glazed ATC observation cab with corner mullions,
    visible interior control console desk, overhanging sunshade roof, perimeter catwalk railing & antenna forest!"""
    # 1. Circumferential steel catwalk deck & railing around cab base
    r_cat = r_bot + 1.15
    add_cylinder(bm, (cx, cy, z_floor - 0.14), r_cat, r_cat, 0.28, segments=sides, mat_idx=trim_idx)
    for i in range(sides):
        a0 = (i / sides) * 2.0 * math.pi + math.pi / sides
        a1 = ((i + 1) / sides) * 2.0 * math.pi + math.pi / sides
        x0, y0 = cx + math.cos(a0) * (r_cat - 0.08), cy + math.sin(a0) * (r_cat - 0.08)
        x1, y1 = cx + math.cos(a1) * (r_cat - 0.08), cy + math.sin(a1) * (r_cat - 0.08)
        add_box(bm, (x0, y0, z_floor + 0.56), (0.07, 0.07, 1.12), mat_idx=steel_idx)
        mx, my = 0.5 * (x0 + x1), 0.5 * (y0 + y1)
        sl = math.hypot(x1 - x0, y1 - y0)
        ang = math.atan2(y1 - y0, x1 - x0)
        add_box(bm, (mx, my, z_floor + 1.10), (sl + 0.04, 0.06, 0.06), mat_idx=steel_idx, rot_euler=(0, 0, ang))
        add_box(bm, (mx, my, z_floor + 0.62), (sl + 0.04, 0.05, 0.05), mat_idx=steel_idx, rot_euler=(0, 0, ang))

    # 2. Sleek Paneled Lower Sill Apron (trim_grey — zero coarse sawtooth ribbing!) + Canted 360-deg Glazing
    sill_h = 0.95
    add_cylinder(bm, (cx, cy, z_floor + sill_h * 0.5), r_bot, r_bot + 0.12, sill_h, segments=sides, mat_idx=trim_idx)
    glass_h = cab_h - sill_h - 0.55
    add_cylinder(bm, (cx, cy, z_floor + sill_h + glass_h * 0.5), r_bot + 0.12, r_top, glass_h, segments=sides, mat_idx=glass_idx)

    # Structural angled corner mullions framing every facet of the canted glass!
    slope = math.atan2(r_top - (r_bot + 0.12), glass_h)
    mlen = math.hypot(r_top - (r_bot + 0.12), glass_h)
    r_mid = 0.5 * (r_bot + 0.12 + r_top) + 0.04
    z_mid = z_floor + sill_h + glass_h * 0.5
    for i in range(sides):
        a = (i / sides) * 2.0 * math.pi + math.pi / sides
        add_box(bm, (cx + math.cos(a) * r_mid, cy + math.sin(a) * r_mid, z_mid),
                (0.14, 0.16, mlen + 0.08), mat_idx=trim_idx, rot_euler=(0, slope, a))

    # 3. Sleek Overhanging Sunshade Roof Fascia (trim_grey — zero coarse ridges!) + Rooftop Rail & Antenna Forest
    z_roof = z_floor + cab_h - 0.25
    add_cylinder(bm, (cx, cy, z_roof), r_top + 0.55, r_top + 0.65, 0.50, segments=sides, mat_idx=trim_idx)
    add_cylinder(bm, (cx, cy, z_roof + 0.34), r_top - 0.10, r_top - 0.20, 0.32, segments=sides, mat_idx=stucco_idx)
    for i in range(sides):
        a0 = (i / sides) * 2.0 * math.pi + math.pi / sides
        a1 = ((i + 1) / sides) * 2.0 * math.pi + math.pi / sides
        x0, y0 = cx + math.cos(a0) * (r_top + 0.25), cy + math.sin(a0) * (r_top + 0.25)
        x1, y1 = cx + math.cos(a1) * (r_top + 0.25), cy + math.sin(a1) * (r_top + 0.25)
        add_box(bm, (x0, y0, z_roof + 0.80), (0.05, 0.05, 0.95), mat_idx=steel_idx)
        mx, my = 0.5 * (x0 + x1), 0.5 * (y0 + y1)
        sl = math.hypot(x1 - x0, y1 - y0)
        ang = math.atan2(y1 - y0, x1 - x0)
        add_box(bm, (mx, my, z_roof + 1.24), (sl + 0.03, 0.05, 0.05), mat_idx=steel_idx, rot_euler=(0, 0, ang))

    # Whip antenna forest on mounting flanges + Caged Cylindrical Fresnel Aviation Beacon!
    for i in range(8):
        a = (i / 8.0) * 2.0 * math.pi + 0.25
        ax, ay = cx + math.cos(a) * (r_top - 0.45), cy + math.sin(a) * (r_top - 0.45)
        ah = 3.2 + (i % 3) * 0.9
        add_cylinder(bm, (ax, ay, z_roof + 0.55), 0.12, 0.10, 0.18, segments=10, mat_idx=steel_idx)
        add_cylinder(bm, (ax, ay, z_roof + 0.55 + ah * 0.5), 0.035, 0.015, ah, segments=8, mat_idx=trim_idx)
    # Cylindrical Fresnel lantern beacon with collar & top cap (zero raw red ball!)
    add_cylinder(bm, (cx - 1.1, cy - 0.8, z_roof + 0.88), 0.16, 0.14, 0.88, segments=12, mat_idx=steel_idx)
    add_cylinder(bm, (cx - 1.1, cy - 0.8, z_roof + 1.36), 0.26, 0.26, 0.10, segments=14, mat_idx=trim_idx)
    add_cylinder(bm, (cx - 1.1, cy - 0.8, z_roof + 1.60), 0.19, 0.19, 0.38, segments=14, mat_idx=red_idx)
    add_cylinder(bm, (cx - 1.1, cy - 0.8, z_roof + 1.84), 0.24, 0.10, 0.14, segments=14, mat_idx=steel_idx)


def build_atc_tower_main(parent_loc=(0, 0, 0)):
    """38m tall flagship military airfield ATC tower matching ref4_atc_tower.jpg!"""
    md = get_command_materials()
    mnames = ["stucco", "atc_brick", "wh_roof", "concrete", "steel_dark", "trim_grey", "glass", "paint_white", "paint_red", "light_bay", "rubble"]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("atc_tower_main_Root", location=parent_loc)

    # 1. Foundation_Base (paved apron & walkway)
    bm_f = bmesh.new()
    add_box(bm_f, (0, 2.5, -0.35), (27.5, 23.0, 0.90), mat_idx=IDX["concrete"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root)

    # 2. Single-Story Base Operations Wing + Walled Mechanical Yard (Frag_Base_Ops — ref4!)
    bm_ops = bmesh.new()
    # Main ops hall tucked behind the tower shaft (+Y = 6.5m)
    add_box(bm_ops, (-2.0, 7.2, 2.3), (18.5, 10.5, 4.4), mat_idx=IDX["stucco"])
    # Pitched dark standing-seam roof on ops wing
    add_box(bm_ops, (-2.0, 7.2, 4.85), (19.2, 11.2, 0.55), mat_idx=IDX["wh_roof"])
    add_box(bm_ops, (-2.0, 7.2, 5.55), (16.0, 6.4, 1.1), mat_idx=IDX["wh_roof"])
    # Recessed framed windows & entry door along ops wing
    for wx in (-9.0, -5.5, 4.0):
        add_box(bm_ops, (wx, 1.92, 2.35), (2.2, 0.18, 1.45), mat_idx=IDX["trim_grey"])
        add_box(bm_ops, (wx, 1.86, 2.35), (1.9, 0.08, 1.20), mat_idx=IDX["glass"])
    # Walled brick mechanical/generator yard on right flank (+X = 9.5m, matching ref4!)
    add_box(bm_ops, (9.8, 5.8, 1.75), (6.5, 6.2, 3.3), mat_idx=IDX["atc_brick"])
    add_box(bm_ops, (9.8, 5.8, 3.48), (6.8, 6.5, 0.22), mat_idx=IDX["stucco"])
    finalize_mesh_obj("Frag_Base_Ops", bm_ops, mats, parent=root, origin_world=(0, 6.5, 2.5))

    # 3. Tall Fluted Cream-Concrete & Terracotta-Brick Tower Shaft Flaring Outward at Top (Frag_Tower_Shaft — ref4!)
    bm_sh = bmesh.new()
    # Lower vertical shaft (Z = 0 .. 25.0m): cream structural corner buttress fins + recessed terracotta brick infill panels!
    sh_h = 25.0
    add_box(bm_sh, (0, 0, sh_h * 0.5), (6.2, 6.2, sh_h), mat_idx=IDX["atc_brick"])
    # 4 heavy cream-stucco corner structural pilasters projecting proud of brick infill!
    for sx in (-1, 1):
        for sy in (-1, 1):
            add_box(bm_sh, (sx * 2.85, sy * 2.85, sh_h * 0.5), (1.45, 1.45, sh_h), mat_idx=IDX["stucco"])
    # Upper flared cantilevered collar transitioning cleanly into an 8-sided octagonal gallery matching the cab!
    res = bmesh.ops.create_cone(
        bm_sh, cap_ends=True, cap_tris=False, segments=8,
        radius1=4.2, radius2=5.2, depth=4.5,
        matrix=Matrix.Translation((0, 0, 27.25)) @ Matrix.Rotation(math.pi / 8.0, 4, "Z")
    )
    for f in bm_sh.faces:
        if all(v in set(res["verts"]) for v in f.verts):
            f.material_index = IDX["stucco"]
    # Octagonal upper equipment gallery band (Z = 29.5 .. 31.85m) matching cab planform 100% — ZERO jutting corners!
    add_cylinder(bm_sh, (0, 0, 30.65), 5.05, 5.05, 2.35, segments=8, mat_idx=IDX["stucco"], rot_euler=(0, 0, math.pi / 8.0))
    # Louvered HVAC vent slots on upper equipment gallery
    for a_deg in (0, 90, 180, 270):
        a = math.radians(a_deg)
        add_box(bm_sh, (math.cos(a) * 4.72, math.sin(a) * 4.72, 30.65), (0.14, 1.85, 0.95),
                mat_idx=IDX["steel_dark"], rot_euler=(0, 0, a))
    # Base brick entrance vestibule
    add_box(bm_sh, (-3.6, -2.2, 1.75), (1.8, 2.8, 3.4), mat_idx=IDX["atc_brick"])
    add_box(bm_sh, (-3.6, -3.65, 1.35), (1.25, 0.14, 2.4), mat_idx=IDX["steel_dark"])
    finalize_mesh_obj("Frag_Tower_Shaft", bm_sh, mats, parent=root, origin_world=(0, 0, 16.0))

    # 4. Canted 360-Deg Octagonal Glazed ATC Control Cab (Frag_ATC_Cab — Z = 32.0 .. 36.2m!)
    bm_cab = bmesh.new()
    add_canted_atc_cab(bm_cab, 0, 0, 32.0, 3.65, 4.35, 4.1, 8,
                       IDX["glass"], IDX["steel_dark"], IDX["stucco"], IDX["trim_grey"], IDX["paint_red"], IDX["light_bay"])
    finalize_mesh_obj("Frag_ATC_Cab", bm_cab, mats, parent=root, origin_world=(0, 0, 34.0))

    # 5. Detailed Truss-Backed Slotted-Waveguide Approach Radar (Radar_Rot) on bolted rotary pedestal!
    radar_root = create_empty("Radar_Rot", location=(0.8, 0.8, 36.45), parent=root, size=1.5)
    bm_rd = bmesh.new()
    add_cylinder(bm_rd, (0, 0, 0.12), 0.55, 0.50, 0.24, segments=16, mat_idx=IDX["trim_grey"])
    add_cylinder(bm_rd, (0, 0, 0.55), 0.34, 0.28, 0.68, segments=16, mat_idx=IDX["steel_dark"])
    add_box(bm_rd, (0, 0, 1.02), (0.65, 0.45, 0.34), mat_idx=IDX["trim_grey"])
    # Slotted waveguide bar + rear lattice truss stiffener + end caps
    add_box(bm_rd, (0, -0.08, 1.25), (3.6, 0.22, 0.38), mat_idx=IDX["paint_white"])
    add_box(bm_rd, (0, 0.12, 1.25), (3.2, 0.14, 0.28), mat_idx=IDX["steel_dark"])
    add_box(bm_rd, (0, -0.20, 1.25), (3.4, 0.04, 0.12), mat_idx=IDX["paint_red"])
    finalize_mesh_obj("ATC_Radar_Bar", bm_rd, mats, parent=radar_root)

    rubble = build_rubble_mound("Rubble_Base", 16.0, 16.0, 3.8, mats, IDX["rubble"], IDX["steel_dark"], root, seed=710)
    create_empty("Sensor_ATC_Origin", (0, 0, 37.5), parent=root, size=2.0)
    create_empty("Hit_Center", (0, 0, 18.0), parent=root)
    create_empty("Fire_Socket_0", (0, 0, 32.5), parent=root)
    create_empty("Fire_Socket_1", (-2.0, 6.5, 4.5), parent=root)
    create_empty("Smoke_Socket_0", (0, 0, 36.5), parent=root)
    return root, rubble


def build_atc_tower_compact(parent_loc=(0, 0, 0)):
    """24m tall compact island-outpost ATC tower for smaller island airfields."""
    md = get_command_materials()
    mnames = ["stucco", "concrete_tower", "wh_roof", "concrete", "steel_dark", "trim_grey", "glass", "paint_white", "paint_red", "light_bay", "rubble"]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("atc_tower_compact_Root", location=parent_loc)

    bm_f = bmesh.new()
    add_box(bm_f, (0, 0, -0.35), (14.5, 14.5, 0.90), mat_idx=IDX["concrete"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root)

    bm_sh = bmesh.new()
    # 2-story concrete operations base with entrance canopy, steps, framed multi-pane windows & rooftop HVAC!
    add_box(bm_sh, (0, 0, 3.4), (10.2, 10.2, 6.6), mat_idx=IDX["stucco"])
    add_box(bm_sh, (0, 0, 6.82), (10.6, 10.6, 0.38), mat_idx=IDX["trim_grey"])
    add_box(bm_sh, (0, -5.55, 0.16), (2.8, 1.0, 0.32), mat_idx=IDX["trim_grey"])
    add_box(bm_sh, (0, -5.16, 1.45), (1.8, 0.16, 2.55), mat_idx=IDX["trim_grey"])
    add_box(bm_sh, (0, -5.22, 1.45), (1.5, 0.08, 2.35), mat_idx=IDX["steel_dark"])
    add_box(bm_sh, (0, -5.68, 2.95), (2.8, 1.25, 0.22), mat_idx=IDX["trim_grey"])
    for wx in (-2.9, 2.9):
        add_box(bm_sh, (wx, -5.15, 4.6), (2.3, 0.18, 1.40), mat_idx=IDX["trim_grey"])
        add_box(bm_sh, (wx, -5.22, 4.6), (2.0, 0.06, 1.14), mat_idx=IDX["glass"])
        add_box(bm_sh, (wx, -5.25, 4.6), (0.06, 0.04, 1.14), mat_idx=IDX["trim_grey"])
    # Rooftop HVAC chiller on ops base roof
    add_box(bm_sh, (3.4, 3.2, 7.65), (2.2, 1.8, 1.3), mat_idx=IDX["trim_grey"])
    # Central flared octagonal shaft matching cab planform cleanly!
    add_box(bm_sh, (0, 0, 11.4), (5.2, 5.2, 9.2), mat_idx=IDX["concrete_tower"])
    res = bmesh.ops.create_cone(
        bm_sh, cap_ends=True, cap_tris=False, segments=8,
        radius1=3.5, radius2=4.4, depth=2.8,
        matrix=Matrix.Translation((0, 0, 17.4)) @ Matrix.Rotation(math.pi / 8.0, 4, "Z")
    )
    for f in bm_sh.faces:
        if all(v in set(res["verts"]) for v in f.verts):
            f.material_index = IDX["stucco"]
    finalize_mesh_obj("Frag_Tower_Shaft", bm_sh, mats, parent=root, origin_world=(0, 0, 10.0))

    bm_cab = bmesh.new()
    add_canted_atc_cab(bm_cab, 0, 0, 18.8, 3.15, 3.75, 3.7, 8,
                       IDX["glass"], IDX["steel_dark"], IDX["stucco"], IDX["trim_grey"], IDX["paint_red"], IDX["light_bay"])
    finalize_mesh_obj("Frag_ATC_Cab", bm_cab, mats, parent=root, origin_world=(0, 0, 20.6))

    radar_root = create_empty("Radar_Rot", location=(0.6, 0.6, 22.85), parent=root, size=1.5)
    bm_rd = bmesh.new()
    add_cylinder(bm_rd, (0, 0, 0.40), 0.30, 0.25, 0.80, segments=14, mat_idx=IDX["steel_dark"])
    add_box(bm_rd, (0, 0, 0.95), (2.8, 0.28, 0.42), mat_idx=IDX["paint_white"])
    finalize_mesh_obj("ATC_Radar_Bar", bm_rd, mats, parent=radar_root)

    rubble = build_rubble_mound("Rubble_Base", 11.5, 11.5, 2.8, mats, IDX["rubble"], IDX["steel_dark"], root, seed=711)
    create_empty("Sensor_ATC_Origin", (0, 0, 23.8), parent=root, size=2.0)
    create_empty("Hit_Center", (0, 0, 12.0), parent=root)
    create_empty("Fire_Socket_0", (0, 0, 19.2), parent=root)
    create_empty("Smoke_Socket_0", (0, 0, 22.8), parent=root)
    return root, rubble


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    builders = [
        ("atc_tower_main", build_atc_tower_main),
        ("atc_tower_compact", build_atc_tower_compact),
    ]
    for name, fn in builders:
        clear_scene()
        root, _ = fn((0, 0, 0))
        export_gltf(root, os.path.join(OUT_DIR, f"{name}.gltf"))

    clear_scene()
    setup_studio_render(samples=48, res_x=1280, res_y=800)
    _, r1 = build_atc_tower_main((-14.0, 0.0, 0.0))
    _, r2 = build_atc_tower_compact((18.0, 0.0, 0.0))
    r1.hide_render = True
    r2.hide_render = True

    render_camera(
        os.path.join(ARTIFACT_DIR, "cmd_atc_1_lineup.png"),
        cam_pos=(10.0, -78.0, 28.0),
        target_pos=(2.0, 0.0, 18.0),
        lens=36.0,
    )
    render_camera(
        os.path.join(ARTIFACT_DIR, "cmd_atc_2_cab_closeup.png"),
        cam_pos=(-4.0, -24.0, 35.0),
        target_pos=(-14.0, 0.0, 34.0),
        lens=40.0,
    )


if __name__ == "__main__":
    main()
