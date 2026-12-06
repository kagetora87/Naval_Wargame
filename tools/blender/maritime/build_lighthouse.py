"""Build 22m Classic Tapered Coastal Maritime Lighthouse (coastal_lighthouse.gltf) — Pass 2 AAA:
- Tapered cylindrical masonry/concrete tower (white with bold red band) on a concrete + basalt riprap rock-footing
  plinth with boat-landing steel ladder, mooring bollard & perimeter safety rail
- Recessed framed doors & mullioned staircase windows, cantilevered gallery with underside corbel brackets,
  toe kickplate, balustrade railing & stanchion flanges
- Multi-pane glazed lantern room with multi-tier brass/glass Fresnel catadioptric optic & glowing Beacon_Light
- Ribbed red domed cupola + brass vent finial + lightning rod
- Detailed keeper/generator outbuilding with standing-seam red roof, eaves fascia, gutters, chimney flashing/cap,
  recessed mullioned windows, generator louver/exhaust stack & cradle-mounted diesel tank w/ fuel piping
- Rendered COMPLETELY UNCROPPED from rock waterline plinth to lightning rod apex!
"""
import os
import sys
import math
import numpy as np
import bpy
import bmesh

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from maritime_common import (
    OUT_DIR, ARTIFACT_DIR, get_maritime_materials, clear_scene,
    create_empty, add_box, add_cylinder, add_sphere, add_tube, finalize_mesh_obj,
    build_rubble_mound, export_gltf, setup_ocean_studio, render_camera
)


def build_coastal_lighthouse(parent_loc=(0, 0, 0)):
    md = get_maritime_materials()
    mnames = [
        "plaster_white", "buoy_red", "concrete_sea", "rock_rubble", "steel_dark",
        "steel_galv", "glass_lantern", "glass_dark", "brass", "beacon_white", "rubble"
    ]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("coastal_lighthouse_Root", location=parent_loc)

    # 1. Foundation_Plinth (Concrete terrace + interlocking basalt riprap boulder armor skirt + boat ladder & bollard!)
    bm_f = bmesh.new()
    # Deep concrete rock-footing core descending to Z = -3.0m
    add_cylinder(bm_f, (1.5, 0.0, -1.6), 9.4, 8.2, 3.0, segments=16, mat_idx=IDX["rock_rubble"])
    # Interlocking coastal basalt riprap armor boulders around the waterline perimeter!
    rng = np.random.default_rng(825)
    for k in range(22):
        a = (k / 22.0) * 2.0 * math.pi
        rx = 1.5 + math.cos(a) * (7.8 + rng.uniform(-0.4, 0.6))
        ry = math.sin(a) * (6.8 + rng.uniform(-0.4, 0.6))
        add_sphere(bm_f, (rx, ry, rng.uniform(-0.1, 0.45)), rng.uniform(0.95, 1.55),
                   u_segs=8, v_segs=6, mat_idx=IDX["rock_rubble"],
                   scale=(rng.uniform(0.8, 1.3), rng.uniform(0.8, 1.3), rng.uniform(0.55, 0.85)))

    # Dressed concrete foundation terrace (offset east wing by 0.02m in Z so ZERO coplanar overlap!)
    add_cylinder(bm_f, (0.0, 0.0, 0.60), 5.6, 5.2, 1.60, segments=20, mat_idx=IDX["concrete_sea"])
    add_box(bm_f, (5.8, 0.0, 0.58), (8.8, 7.2, 1.56), mat_idx=IDX["concrete_sea"])
    # Stone entry steps + steel boat-landing ladder & mooring bollard at front lip
    for s in range(4):
        add_box(bm_f, (0.0, -3.7 - s * 0.38, 1.28 - s * 0.22), (1.7, 0.42, 0.24), mat_idx=IDX["concrete_sea"])
    # Boat-landing steel ladder descending into ocean at X=-3.2, Y=-4.3
    for lx in (-3.45, -2.95):
        add_tube(bm_f, (lx, -4.35, -0.4), (lx, -4.15, 1.55), 0.032, 8, IDX["steel_dark"])
    for rz in range(6):
        add_tube(bm_f, (-3.45, -4.28 + rz * 0.02, -0.1 + rz * 0.30),
                 (-2.95, -4.28 + rz * 0.02, -0.1 + rz * 0.30), 0.022, 6, IDX["steel_galv"])
    add_cylinder(bm_f, (-1.8, -4.4, 1.66), 0.16, 0.14, 0.52, segments=12, mat_idx=IDX["steel_dark"])
    add_cylinder(bm_f, (-1.8, -4.4, 1.94), 0.21, 0.19, 0.08, segments=12, mat_idx=IDX["steel_dark"])

    finalize_mesh_obj("Foundation_Plinth", bm_f, mats, parent=root, uv_scale=0.14)

    # 2. Frag_Tower (22m tapered white/red lighthouse tower + corbeled gallery + Fresnel optic lantern + red cupola!)
    bm_t = bmesh.new()
    base_z = 1.40
    add_cylinder(bm_t, (0, 0, base_z + 3.4), 3.10, 2.58, 6.8, segments=32, mat_idx=IDX["plaster_white"])
    add_cylinder(bm_t, (0, 0, base_z + 9.4), 2.58, 2.22, 5.2, segments=32, mat_idx=IDX["buoy_red"])
    add_cylinder(bm_t, (0, 0, base_z + 14.4), 2.22, 1.92, 4.8, segments=32, mat_idx=IDX["plaster_white"])

    # Recessed arched stone entrance portal + framed paneled steel door & handle
    add_box(bm_t, (0.0, -2.92, base_z + 1.28), (1.55, 0.65, 2.56), mat_idx=IDX["concrete_sea"])
    add_box(bm_t, (0.0, -3.22, base_z + 1.15), (1.10, 0.14, 2.20), mat_idx=IDX["steel_dark"])
    add_box(bm_t, (0.0, -3.28, base_z + 1.15), (0.92, 0.08, 2.04), mat_idx=IDX["buoy_red"])
    add_box(bm_t, (0.34, -3.34, base_z + 1.10), (0.14, 0.06, 0.05), mat_idx=IDX["brass"])
    # Recessed mullioned vertical staircase windows with projecting stone sills
    for wz, wr in [(base_z + 5.4, 2.72), (base_z + 10.6, 2.34), (base_z + 15.2, 2.02)]:
        for wy_sgn in (-1, 1):
            add_box(bm_t, (0.0, wy_sgn * wr, wz), (0.72, 0.24, 1.22), mat_idx=IDX["steel_dark"])
            add_box(bm_t, (0.0, wy_sgn * (wr + 0.05), wz), (0.56, 0.16, 1.04), mat_idx=IDX["glass_dark"])
            add_box(bm_t, (0.0, wy_sgn * (wr + 0.10), wz), (0.58, 0.06, 0.06), mat_idx=IDX["steel_dark"])  # Mullion
            add_box(bm_t, (0.0, wy_sgn * (wr + 0.10), wz - 0.64), (0.86, 0.30, 0.12), mat_idx=IDX["concrete_sea"])  # Sill

    # Corbeled stone gallery deck with 16 underside structural corbel brackets + toe kickplate + iron balustrade!
    gal_z = base_z + 16.8   # Z = 18.2m
    add_cylinder(bm_t, (0, 0, gal_z + 0.22), 1.92, 2.75, 0.45, segments=28, mat_idx=IDX["concrete_sea"])
    add_cylinder(bm_t, (0, 0, gal_z + 0.56), 2.82, 2.82, 0.28, segments=28, mat_idx=IDX["concrete_sea"])
    for i in range(16):
        a = (i / 16.0) * 2.0 * math.pi
        add_box(bm_t, (math.cos(a) * 2.25, math.sin(a) * 2.25, gal_z + 0.08), (0.55, 0.18, 0.45),
                mat_idx=IDX["concrete_sea"], rot_euler=(0, 0, a))
    deck_z = gal_z + 0.70   # Z = 18.9m
    n_rail = 16
    r_rail = 2.68
    for i in range(n_rail):
        a0 = (i / n_rail) * 2.0 * math.pi
        a1 = ((i + 1) / n_rail) * 2.0 * math.pi
        p0 = (math.cos(a0) * r_rail, math.sin(a0) * r_rail)
        p1 = (math.cos(a1) * r_rail, math.sin(a1) * r_rail)
        add_cylinder(bm_t, (p0[0], p0[1], deck_z + 0.04), 0.07, 0.07, 0.08, segments=8, mat_idx=IDX["steel_dark"])
        add_cylinder(bm_t, (p0[0], p0[1], deck_z + 0.56), 0.032, 0.032, 1.12, segments=6, mat_idx=IDX["steel_dark"])
        add_tube(bm_t, (p0[0], p0[1], deck_z + 1.10), (p1[0], p1[1], deck_z + 1.10), 0.038, 6, IDX["steel_dark"])
        add_tube(bm_t, (p0[0], p0[1], deck_z + 0.58), (p1[0], p1[1], deck_z + 0.58), 0.025, 6, IDX["steel_dark"])
        add_tube(bm_t, (p0[0], p0[1], deck_z + 0.12), (p1[0], p1[1], deck_z + 0.12), 0.035, 6, IDX["steel_dark"])

    # Lantern room base drum + glazed multi-pane lantern + detailed brass Fresnel catadioptric optic!
    add_cylinder(bm_t, (0, 0, deck_z + 0.55), 1.74, 1.74, 1.10, segments=28, mat_idx=IDX["buoy_red"])
    lan_z = deck_z + 1.10   # Z = 20.0m
    add_cylinder(bm_t, (0, 0, lan_z + 1.05), 1.64, 1.64, 2.10, segments=28, mat_idx=IDX["glass_lantern"])
    for i in range(12):
        a = (i / 12.0) * 2.0 * math.pi
        add_cylinder(bm_t, (math.cos(a) * 1.66, math.sin(a) * 1.66, lan_z + 1.05), 0.038, 0.038, 2.12,
                     segments=6, mat_idx=IDX["steel_dark"])
    # Multi-tier brass & glowing glass Fresnel lens assembly inside lantern room
    add_cylinder(bm_t, (0, 0, lan_z + 0.40), 0.72, 0.58, 0.80, segments=18, mat_idx=IDX["brass"])
    for rz_f in (0.88, 1.18, 1.48):
        add_cylinder(bm_t, (0, 0, lan_z + rz_f), 0.82, 0.82, 0.07, segments=20, mat_idx=IDX["brass"])
    add_cylinder(bm_t, (0, 0, lan_z + 1.18), 0.76, 0.76, 0.92, segments=20, mat_idx=IDX["beacon_white"])
    add_cylinder(bm_t, (0, 0, lan_z + 1.72), 0.78, 0.28, 0.28, segments=20, mat_idx=IDX["brass"])

    # Ribbed red domed cupola + brass vent ball + lightning rod (apex Z = 24.4m!)
    cup_z = lan_z + 2.10
    add_cylinder(bm_t, (0, 0, cup_z + 0.08), 1.92, 1.84, 0.18, segments=28, mat_idx=IDX["steel_dark"])
    add_sphere(bm_t, (0, 0, cup_z + 0.16), 1.74, u_segs=28, v_segs=14, mat_idx=IDX["buoy_red"], scale=(1.0, 1.0, 0.80))
    add_sphere(bm_t, (0, 0, cup_z + 1.66), 0.28, u_segs=16, v_segs=10, mat_idx=IDX["brass"])
    add_cylinder(bm_t, (0, 0, cup_z + 2.40), 0.036, 0.014, 1.40, segments=8, mat_idx=IDX["steel_galv"])

    finalize_mesh_obj("Frag_Tower", bm_t, mats, parent=root, uv_scale=0.16)

    # 3. Frag_Keeper_House (Detailed keeper/generator outbuilding w/ eaves, gutters, chimney cap, mullioned windows,
    #    generator exhaust louver/stack & cradle-mounted diesel tank solidly inside plinth!)
    bm_k = bmesh.new()
    kx, ky, kz = 5.4, 0.0, 1.40
    add_box(bm_k, (kx, ky, kz + 1.65), (5.8, 4.8, 3.30), mat_idx=IDX["plaster_white"])
    for gx_s in (-1, 1):
        gx = kx + gx_s * 2.84
        v0 = bm_k.verts.new((gx - 0.06, ky - 2.4, kz + 3.30))
        v1 = bm_k.verts.new((gx - 0.06, ky + 2.4, kz + 3.30))
        v2 = bm_k.verts.new((gx - 0.06, ky, kz + 4.45))
        v3 = bm_k.verts.new((gx + 0.06, ky - 2.4, kz + 3.30))
        v4 = bm_k.verts.new((gx + 0.06, ky + 2.4, kz + 3.30))
        v5 = bm_k.verts.new((gx + 0.06, ky, kz + 4.45))
        for fv in [(v0, v1, v2), (v5, v4, v3), (v0, v3, v4, v1), (v1, v4, v5, v2), (v2, v5, v3, v0)]:
            bm_k.faces.new(fv).material_index = IDX["plaster_white"]
    roof_ang = math.atan2(1.15, 2.4)
    for sy_s in (-1, 1):
        add_box(bm_k, (kx, ky + sy_s * 1.32, kz + 3.88), (6.4, 2.95, 0.16),
                mat_idx=IDX["buoy_red"], rot_euler=(-sy_s * roof_ang, 0, 0))
        # Eaves rain gutter
        add_box(bm_k, (kx, ky + sy_s * 2.68, kz + 3.22), (6.45, 0.16, 0.14), mat_idx=IDX["steel_dark"])
    add_box(bm_k, (kx, ky, kz + 4.52), (6.48, 0.28, 0.16), mat_idx=IDX["steel_dark"])
    # Chimney w/ concrete cap & flashing + generator exhaust muffler stack
    add_box(bm_k, (kx + 1.6, ky + 1.2, kz + 4.65), (0.72, 0.72, 1.60), mat_idx=IDX["concrete_sea"])
    add_box(bm_k, (kx + 1.6, ky + 1.2, kz + 5.50), (0.88, 0.88, 0.14), mat_idx=IDX["steel_dark"])
    add_cylinder(bm_k, (kx + 2.4, ky - 1.2, kz + 4.25), 0.11, 0.11, 1.85, segments=10, mat_idx=IDX["steel_dark"])
    # Cradle-mounted horizontal diesel generator fuel tank solidly inside plinth (X=9.0m) w/ saddles, straps & fuel pipe!
    tx, ty = 8.95, 0.0
    for s_y in (-0.75, 0.75):
        add_box(bm_k, (tx, ty + s_y, kz + 0.35), (1.05, 0.18, 0.70), mat_idx=IDX["steel_dark"])
    add_cylinder(bm_k, (tx, ty, kz + 0.96), 0.52, 0.52, 2.2, segments=20,
                 mat_idx=IDX["steel_galv"], rot_euler=(math.pi * 0.5, 0, 0))
    for s_y in (-0.65, 0.65):
        add_cylinder(bm_k, (tx, ty + s_y, kz + 0.96), 0.54, 0.54, 0.06, segments=20,
                     mat_idx=IDX["steel_dark"], rot_euler=(math.pi * 0.5, 0, 0))
    add_tube(bm_k, (tx - 0.45, ty, kz + 0.65), (kx + 2.9, ty, kz + 0.65), 0.055, 8, IDX["steel_dark"])
    # Recessed mullioned windows, sills & paneled door w/ concrete threshold step
    for wx_off in (-1.45, 1.45):
        add_box(bm_k, (kx + wx_off, ky - 2.42, kz + 1.88), (1.18, 0.16, 1.26), mat_idx=IDX["steel_dark"])
        add_box(bm_k, (kx + wx_off, ky - 2.46, kz + 1.88), (0.98, 0.10, 1.06), mat_idx=IDX["glass_dark"])
        add_box(bm_k, (kx + wx_off, ky - 2.50, kz + 1.88), (1.00, 0.05, 0.05), mat_idx=IDX["steel_dark"])
        add_box(bm_k, (kx + wx_off, ky - 2.50, kz + 1.88), (0.05, 0.05, 1.08), mat_idx=IDX["steel_dark"])
        add_box(bm_k, (kx + wx_off, ky - 2.50, kz + 1.22), (1.30, 0.22, 0.10), mat_idx=IDX["concrete_sea"])
    add_box(bm_k, (kx, ky - 2.42, kz + 1.12), (1.06, 0.16, 2.24), mat_idx=IDX["steel_dark"])
    add_box(bm_k, (kx, ky - 2.48, kz + 1.10), (0.88, 0.08, 2.08), mat_idx=IDX["buoy_red"])
    add_box(bm_k, (kx, ky - 2.65, kz + 0.10), (1.30, 0.45, 0.20), mat_idx=IDX["concrete_sea"])

    finalize_mesh_obj("Frag_Keeper_House", bm_k, mats, parent=root, uv_scale=0.18)

    # 4. Gameplay & Destructibility Hooks
    create_empty("Beacon_Light", location=(0.0, 0.0, lan_z + 1.18), parent=root, size=1.0)
    create_empty("RadarEcho", location=(0.0, 0.0, 12.0), parent=root, size=1.0)
    create_empty("Fire_Node_1", location=(5.4, 0.0, 3.0), parent=root, size=0.9)
    ruin_empty = create_empty("Ruin_Base", location=(0.0, 0.0, 1.4), parent=root, size=1.0)
    bm_ru = bmesh.new()
    build_rubble_mound(bm_ru, 0.0, 0.0, 4.0, 4.0, 2.2, IDX["rubble"], seed=821)
    ruin_obj = finalize_mesh_obj("Ruin_Base_Mesh", bm_ru, mats, parent=ruin_empty, uv_scale=0.20)
    ruin_obj.hide_viewport = True
    ruin_obj.hide_render = True

    return root


if __name__ == "__main__":
    clear_scene()
    root = build_coastal_lighthouse()
    export_gltf(root, os.path.join(OUT_DIR, "coastal_lighthouse.gltf"))

    # Render COMPLETELY UNCROPPED full silhouette from rock riprap plinth to cupola lightning rod!
    setup_ocean_studio(samples=48, res=(1280, 800), ocean_z=0.0)
    render_camera("Cam_Lighthouse", loc=(24.0, -48.0, 16.5), target=(2.2, 0.0, 11.5), lens=32.0,
                  out_png=os.path.join(ARTIFACT_DIR, "maritime_2_lighthouse.png"))
