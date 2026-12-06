"""Build 3 Steel Pillar/Spar Navigation & MCM Buoys (Pass 2 AAA):
- buoy_channel_red.gltf, buoy_channel_green.gltf, buoy_mcm_yellow.gltf
- Smooth 32-segment float body & rubber fender ring + bolted tower foot-plates + forged steel lifting padeyes
- Octahedral radar reflector sized cleanly INSIDE the 4-leg lattice tower on bolted strut brackets (ZERO clipping!)
- Louvered bolted battery enclosure w/ conduit pipe to tilt-bracketed solar panel
- Proper IALA topmark & guarded Fresnel/LED beacon lantern pedestal (never balanced on a cone tip or V-notch!)
- Submerged counterweight skirt (-2.4m, zero underwater show-through) + Beacon_Light Empty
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
    export_gltf, setup_ocean_studio, render_camera
)


def build_buoy(name, body_mat_key, beacon_mat_key, topmark_type="cone", parent_loc=(0, 0, 0), force_tex=False):
    md = get_maritime_materials(force_textures=force_tex)
    mnames = [body_mat_key, "hull_oxide", "steel_dark", "steel_galv", "solar_blue", "white_paint", "rubber_black", beacon_mat_key]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}
    body_i = 0
    beacon_i = 7

    root = create_empty(f"{name}_Root", location=parent_loc)
    bm = bmesh.new()

    # 1. Submerged counterweight skirt & mooring eye (Z = -2.4m .. 0.0m)
    add_cylinder(bm, (0, 0, -0.35), 0.92, 1.08, 0.70, segments=32, mat_idx=IDX["hull_oxide"])
    add_cylinder(bm, (0, 0, -1.35), 0.36, 0.44, 1.35, segments=20, mat_idx=IDX["steel_dark"])
    add_cylinder(bm, (0, 0, -2.18), 0.58, 0.52, 0.38, segments=20, mat_idx=IDX["steel_dark"])

    # 2. Smooth 32-segment above-waterline cylindrical steel float body + rubber fender collar + deck inspection hatch
    add_cylinder(bm, (0, 0, 0.36), 1.08, 1.07, 0.72, segments=32, mat_idx=body_i)
    add_cylinder(bm, (0, 0, 0.76), 1.07, 0.92, 0.12, segments=32, mat_idx=body_i)
    # Heavy rubber rub-rail fender ring & bolted steel clamping straps
    add_cylinder(bm, (0, 0, 0.24), 1.13, 1.13, 0.12, segments=32, mat_idx=IDX["rubber_black"])
    add_cylinder(bm, (0, 0, 0.24), 1.14, 1.14, 0.025, segments=32, mat_idx=IDX["steel_galv"])
    # Bolted circular deck inspection hatch + 4 forged steel lifting padeye bails (arched U-lugs, NOT cubes!)
    add_cylinder(bm, (0.0, 0.52, 0.83), 0.24, 0.24, 0.05, segments=16, mat_idx=IDX["steel_dark"])
    for a_deg in (45, 135, 225, 315):
        a = math.radians(a_deg)
        px, py = math.cos(a) * 0.86, math.sin(a) * 0.86
        add_cylinder(bm, (px, py, 0.83), 0.08, 0.08, 0.03, segments=10, mat_idx=IDX["steel_dark"])
        add_tube(bm, (px - math.sin(a) * 0.05, py + math.cos(a) * 0.05, 0.84),
                 (px - math.sin(a) * 0.05, py + math.cos(a) * 0.05, 0.94), 0.016, 8, IDX["steel_dark"])
        add_tube(bm, (px + math.sin(a) * 0.05, py - math.cos(a) * 0.05, 0.84),
                 (px + math.sin(a) * 0.05, py - math.cos(a) * 0.05, 0.94), 0.016, 8, IDX["steel_dark"])
        add_tube(bm, (px - math.sin(a) * 0.05, py + math.cos(a) * 0.05, 0.94),
                 (px + math.sin(a) * 0.05, py - math.cos(a) * 0.05, 0.94), 0.016, 8, IDX["steel_dark"])

    # 3. 4-leg tapered open steel lattice daymark tower (Z = +0.82m .. +2.92m) with bolted gusset foot-plates!
    z0, z1 = 0.82, 2.92
    r0, r1 = 0.64, 0.34
    corners_b = [(math.cos(math.radians(a)) * r0, math.sin(math.radians(a)) * r0, z0) for a in (45, 135, 225, 315)]
    corners_t = [(math.cos(math.radians(a)) * r1, math.sin(math.radians(a)) * r1, z1) for a in (45, 135, 225, 315)]
    for i in range(4):
        # Bolted steel foot-plate where each leg meets the deck
        add_box(bm, (corners_b[i][0], corners_b[i][1], z0 + 0.02), (0.16, 0.16, 0.04), mat_idx=IDX["steel_dark"])
        add_tube(bm, corners_b[i], corners_t[i], 0.038, 10, body_i)
    for t in (0.33, 0.66, 1.0):
        zt = z0 + (z1 - z0) * t
        rt = r0 + (r1 - r0) * t
        ring = [(math.cos(math.radians(a)) * rt, math.sin(math.radians(a)) * rt, zt) for a in (45, 135, 225, 315)]
        for i in range(4):
            add_tube(bm, ring[i], ring[(i + 1) % 4], 0.025, 8, body_i)
    for t0, t1 in [(0.0, 0.33), (0.33, 0.66), (0.66, 1.0)]:
        za, zb = z0 + (z1 - z0) * t0, z0 + (z1 - z0) * t1
        ra, rb = r0 + (r1 - r0) * t0, r0 + (r1 - r0) * t1
        for i in range(4):
            j = (i + 1) % 4
            a0, a1 = math.radians(45 + i * 90), math.radians(45 + j * 90)
            add_tube(bm, (math.cos(a0) * ra, math.sin(a0) * ra, za),
                     (math.cos(a1) * rb, math.sin(a1) * rb, zb), 0.018, 6, body_i)

    # 4. Bolted louvered battery enclosure on feet + conduit pipe + tilt-bracketed marine solar panel!
    add_box(bm, (0.0, 0.0, 0.86), (0.48, 0.44, 0.06), mat_idx=IDX["steel_dark"])  # Mounting feet plinth
    add_box(bm, (0.0, 0.0, 1.08), (0.44, 0.40, 0.38), mat_idx=IDX["steel_dark"])
    add_box(bm, (0.0, 0.0, 1.29), (0.48, 0.44, 0.04), mat_idx=IDX["steel_galv"])  # Weatherproof lid
    add_box(bm, (0.0, -0.21, 1.08), (0.32, 0.03, 0.24), mat_idx=IDX["steel_galv"])  # Front latch panel
    # Tilt-bracketed solar panel mounted cleanly outside front crossbar (Z=1.62m) w/ conduit into battery box!
    add_tube(bm, (-0.18, -0.34, 1.52), (-0.18, -0.45, 1.62), 0.018, 6, IDX["steel_dark"])
    add_tube(bm, (0.18, -0.34, 1.52), (0.18, -0.45, 1.62), 0.018, 6, IDX["steel_dark"])
    add_tube(bm, (0.0, -0.42, 1.56), (0.0, -0.18, 1.26), 0.016, 6, IDX["rubber_black"])  # Power conduit
    add_box(bm, (0.0, -0.48, 1.66), (0.54, 0.05, 0.40), mat_idx=IDX["steel_galv"], rot_euler=(0.48, 0, 0))
    add_box(bm, (0.0, -0.50, 1.67), (0.48, 0.03, 0.34), mat_idx=IDX["solar_blue"], rot_euler=(0.48, 0, 0))

    # 5. Octahedral marine radar reflector strictly INSIDE the upper tower cage (0.36m) on bolted struts!
    rr_z = 2.48
    add_box(bm, (0.0, 0.0, rr_z), (0.36, 0.36, 0.018), mat_idx=IDX["steel_galv"], rot_euler=(0, 0, math.pi * 0.25))
    add_box(bm, (0.0, 0.0, rr_z), (0.36, 0.018, 0.36), mat_idx=IDX["steel_galv"], rot_euler=(0, math.pi * 0.25, 0))
    add_box(bm, (0.0, 0.0, rr_z), (0.018, 0.36, 0.36), mat_idx=IDX["steel_galv"], rot_euler=(math.pi * 0.25, 0, 0))
    add_tube(bm, (0.0, 0.0, 2.22), (0.0, 0.0, 2.92), 0.022, 8, IDX["steel_dark"])  # Central mounting spindle

    # 6. Top beacon deck + IALA Daymark Topmark + Guarded Fresnel/LED Beacon Lantern Pedestal (apex Z=+3.65m!)
    add_cylinder(bm, (0, 0, 2.95), 0.38, 0.38, 0.07, segments=24, mat_idx=body_i)
    # Central steel lantern pedestal mast passing cleanly through the topmark so lantern is solidly supported!
    add_cylinder(bm, (0, 0, 3.16), 0.055, 0.055, 0.38, segments=12, mat_idx=IDX["steel_dark"])
    if topmark_type == "cone":
        # Truncated red cone daymark seated on flange collar (lantern sits on solid pedestal plate above!)
        add_cylinder(bm, (0, 0, 3.12), 0.24, 0.08, 0.26, segments=20, mat_idx=body_i)
    elif topmark_type == "can":
        add_cylinder(bm, (0, 0, 3.12), 0.21, 0.21, 0.26, segments=20, mat_idx=body_i)
    else:  # yellow X-cross St. Andrew's special mark (offset slightly in Y so zero coplanar overlap!)
        add_box(bm, (0, -0.02, 3.14), (0.40, 0.04, 0.075), mat_idx=body_i, rot_euler=(0, math.pi * 0.25, 0))
        add_box(bm, (0, 0.02, 3.14), (0.40, 0.04, 0.075), mat_idx=body_i, rot_euler=(0, -math.pi * 0.25, 0))
    # Flanged marine LED/Fresnel lantern pedestal + glowing lens + 4-bar protective cage & bird-spike cap!
    add_cylinder(bm, (0, 0, 3.36), 0.14, 0.12, 0.12, segments=16, mat_idx=IDX["steel_dark"])
    add_cylinder(bm, (0, 0, 3.50), 0.095, 0.085, 0.17, segments=16, mat_idx=beacon_i)
    add_cylinder(bm, (0, 0, 3.60), 0.115, 0.04, 0.05, segments=16, mat_idx=IDX["steel_dark"])
    for a_deg in (0, 90, 180, 270):
        a = math.radians(a_deg)
        add_tube(bm, (math.cos(a) * 0.11, math.sin(a) * 0.11, 3.38),
                 (math.cos(a) * 0.10, math.sin(a) * 0.10, 3.60), 0.008, 6, IDX["steel_galv"])

    finalize_mesh_obj(f"{name}_Mesh", bm, mats, parent=root, uv_scale=0.35)
    create_empty("Beacon_Light", location=(0.0, 0.0, 3.50), parent=root, size=0.35)
    return root


if __name__ == "__main__":
    variants = [
        ("buoy_channel_red", "buoy_red", "beacon_red", "cone", -3.4),
        ("buoy_channel_green", "buoy_green", "beacon_green", "can", 0.0),
        ("buoy_mcm_yellow", "buoy_yellow", "beacon_amber", "x", 3.4),
    ]
    for idx, (bname, bmat, lmat, tmark, _) in enumerate(variants):
        clear_scene()
        root = build_buoy(bname, bmat, lmat, tmark, parent_loc=(0, 0, 0), force_tex=(idx == 0))
        export_gltf(root, os.path.join(OUT_DIR, f"{bname}.gltf"))

    # Render trio COMPLETELY UNCROPPED with generous ocean margin!
    clear_scene()
    for bname, bmat, lmat, tmark, ox in variants:
        build_buoy(bname, bmat, lmat, tmark, parent_loc=(ox, 0, 0), force_tex=False)
    setup_ocean_studio(samples=48, res=(1280, 800), ocean_z=0.0)
    render_camera("Cam_Buoys", loc=(0.0, -12.8, 3.6), target=(0.0, 0.0, 1.55), lens=38.0,
                  out_png=os.path.join(ARTIFACT_DIR, "maritime_1_buoys.png"))
