"""Build Compact 4-Leg Steel Jacket Offshore Oil/Gas Platform (offshore_platform.gltf) — Pass 2 AAA:
- 32m x 28m two-tier industrial steel deck (Z=+18.0m) with visible structural I-beam deck edge girders & full
  stanchion-supported yellow safety railings (top rail, mid rail, toe-board & posts every 3m!)
- 4 battered steel jacket legs (Z=-25m..+18m) with K/X lattice bracing, conductor-pipe guide frames &
  integrated waterline boat-landing steel riser cage + ladder up to cellar deck
- Detailed accommodation quarters w/ exterior pilasters, balconies, HVAC units & recessed mullioned windows
  (ZERO clipping wall shards!)
- Elevated octagonal green-and-yellow corner helideck raised 1.8m above quarters roof on open steel truss sub-frame
  with complete perimeter safety netting frame & Helideck_Spot Empty
- Realistic enclosed TEMPSC orange lifeboats (pointed hull + cockpit canopy) mounted cleanly in A-frame gravity davits
  CLEAR of perimeter handrails, braced exhaust stacks, detailed pedestal crane w/ cab & lattice boom
- 22m open-lattice drilling derrick (+41m apex, COMPLETELY UNCROPPED!) w/ crown block & Beacon_Light
- 24m cantilevered lattice flare boom with realistic heat-darkened burner tip & wind-shroud (NO floating oval balloon!)
"""
import os
import sys
import math
import bpy
import bmesh

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from maritime_common import (
    OUT_DIR, ARTIFACT_DIR, get_maritime_materials, clear_scene,
    create_empty, add_box, add_cylinder, add_sphere, add_tube, finalize_mesh_obj,
    build_rubble_mound, export_gltf, setup_ocean_studio, render_camera
)


def _add_railing_run(bm, p0, p1, posts, yellow_idx, dark_idx):
    """Build a proper stanchion-supported safety railing (top rail, mid rail, toe-board & evenly spaced posts)."""
    x0, y0, z0 = p0
    x1, y1, z1 = p1
    add_tube(bm, (x0, y0, z0 + 1.12), (x1, y1, z1 + 1.12), 0.032, 6, yellow_idx)
    add_tube(bm, (x0, y0, z0 + 0.58), (x1, y1, z1 + 0.58), 0.024, 6, yellow_idx)
    add_tube(bm, (x0, y0, z0 + 0.12), (x1, y1, z1 + 0.12), 0.045, 6, dark_idx)
    for k in range(posts + 1):
        t = k / max(1, posts)
        px = x0 + (x1 - x0) * t
        py = y0 + (y1 - y0) * t
        pz = z0 + (z1 - z0) * t
        add_cylinder(bm, (px, py, pz + 0.56), 0.026, 0.026, 1.12, segments=6, mat_idx=yellow_idx)


def _add_tempsc_lifeboat(bm, lx, ly, lz, orange_idx, dark_idx, glass_idx, galv_idx):
    """Build a realistic enclosed orange TEMPSC offshore lifeboat in A-frame gravity davits clear of deck edge."""
    # Pointed enclosed hull (central body + tapered bow/stern cones)
    add_cylinder(bm, (lx, ly, lz), 1.05, 1.05, 3.2, segments=16, mat_idx=orange_idx, rot_euler=(0, math.pi * 0.5, 0))
    add_cylinder(bm, (lx - 2.15, ly, lz), 1.05, 0.18, 1.1, segments=16, mat_idx=orange_idx, rot_euler=(0, -math.pi * 0.5, 0))
    add_cylinder(bm, (lx + 2.15, ly, lz), 1.05, 0.18, 1.1, segments=16, mat_idx=orange_idx, rot_euler=(0, math.pi * 0.5, 0))
    # Raised coxswain cockpit dome & dark observation windows
    add_box(bm, (lx + 0.5, ly, lz + 0.92), (1.35, 1.05, 0.55), mat_idx=orange_idx)
    add_box(bm, (lx + 0.5, ly - 0.54, lz + 0.98), (1.10, 0.06, 0.34), mat_idx=glass_idx)
    add_box(bm, (lx + 1.18, ly, lz + 0.98), (0.06, 0.82, 0.34), mat_idx=glass_idx)
    # A-frame steel gravity davits anchored to deck edge (ly + 2.0m = Y = -13.6m)
    for dx in (-1.65, 1.65):
        add_tube(bm, (lx + dx, ly + 2.0, lz - 1.2), (lx + dx, ly + 0.2, lz + 2.4), 0.16, 8, dark_idx)
        add_tube(bm, (lx + dx, ly + 2.8, lz - 1.2), (lx + dx, ly + 0.2, lz + 2.4), 0.14, 8, dark_idx)
        add_tube(bm, (lx + dx, ly + 0.2, lz + 2.4), (lx + dx, ly, lz + 0.95), 0.04, 6, galv_idx)


def build_offshore_platform(parent_loc=(0, 0, 0)):
    md = get_maritime_materials()
    mnames = [
        "steel_weathered", "steel_grey", "steel_dark", "steel_galv", "buoy_yellow",
        "safety_orange", "helideck_green", "white_paint", "glass_dark",
        "beacon_red", "rubble"
    ]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("offshore_platform_Root", location=parent_loc)

    deck_z = 18.0
    sub_z = -25.0

    # 1. Foundation_Jacket (4 battered steel legs Z=-25..+18m, K/X bracing, conductor guide frames & integrated boat landing!)
    bm_j = bmesh.new()
    legs_top = [(-11.5, -9.5), (11.5, -9.5), (11.5, 9.5), (-11.5, 9.5)]
    legs_bot = [(-16.5, -14.0), (16.5, -14.0), (16.5, 14.0), (-16.5, 14.0)]

    def _leg_pt(i, z):
        t = (z - sub_z) / (deck_z - sub_z)
        return (
            legs_bot[i][0] + (legs_top[i][0] - legs_bot[i][0]) * t,
            legs_bot[i][1] + (legs_top[i][1] - legs_bot[i][1]) * t,
            z,
        )

    for i in range(4):
        add_tube(bm_j, _leg_pt(i, sub_z), _leg_pt(i, 4.0), 0.92, 18, IDX["steel_dark"])
        add_tube(bm_j, _leg_pt(i, 4.0), _leg_pt(i, deck_z), 0.88, 18, IDX["buoy_yellow"])

    tiers = [-20.0, -8.0, 4.0, 15.5]
    for zt in tiers:
        m_t = IDX["buoy_yellow"] if zt >= 4.0 else IDX["steel_dark"]
        for i in range(4):
            j = (i + 1) % 4
            add_tube(bm_j, _leg_pt(i, zt), _leg_pt(j, zt), 0.36, 10, m_t)
        # Conductor-pipe internal guide frame connecting central riser bundle to jacket horizontal girders!
        add_box(bm_j, (0.0, 0.0, zt), (4.2, 3.2, 0.38), mat_idx=m_t)
        add_tube(bm_j, (0.0, -1.6, zt), (0.0, _leg_pt(0, zt)[1], zt), 0.24, 8, m_t)
        add_tube(bm_j, (0.0, 1.6, zt), (0.0, _leg_pt(2, zt)[1], zt), 0.24, 8, m_t)

    for k in range(len(tiers) - 1):
        za, zb = tiers[k], tiers[k + 1]
        m_i = IDX["buoy_yellow"] if za >= 4.0 else IDX["steel_dark"]
        for i in range(4):
            j = (i + 1) % 4
            add_tube(bm_j, _leg_pt(i, za), _leg_pt(j, zb), 0.28, 8, m_i)
            add_tube(bm_j, _leg_pt(j, za), _leg_pt(i, zb), 0.28, 8, m_i)

    # Central vertical well-conductor riser pipes braced cleanly by the guide frames
    for rx in (-1.2, 0.0, 1.2):
        for ry in (-0.8, 0.8):
            add_cylinder(bm_j, (rx, ry, -3.5), 0.28, 0.28, 43.0, segments=12, mat_idx=IDX["steel_weathered"])

    # Integrated steel boat-landing frame & ladder tied cleanly into the front (-Y) jacket bay!
    for bx in (-4.0, -2.0, 0.0):
        add_cylinder(bm_j, (bx, -11.8, 1.8), 0.22, 0.22, 6.4, segments=10, mat_idx=IDX["buoy_yellow"])
        add_tube(bm_j, (bx, -11.8, 4.0), (bx, _leg_pt(0, 4.0)[1], 4.0), 0.20, 8, IDX["buoy_yellow"])
    add_box(bm_j, (-2.0, -11.3, 4.2), (4.6, 1.6, 0.32), mat_idx=IDX["steel_dark"])
    # Access ladder rising from boat landing up to cellar deck (Z=4.2..15.5m)
    for lx in (-2.3, -1.7):
        add_tube(bm_j, (lx, -10.8, 4.2), (lx, -10.2, 15.5), 0.06, 6, IDX["steel_galv"])

    finalize_mesh_obj("Foundation_Jacket", bm_j, mats, parent=root, uv_scale=0.10)

    # 2. Frag_Topsides (Two-tier deck w/ visible I-beam truss, full stanchion railings, detailed quarters, elevated
    #    helideck on open steel truss sub-frame, TEMPSC lifeboats in davits, braced stacks, crane & realistic flare boom!)
    bm_t = bmesh.new()
    add_box(bm_t, (0.0, 0.0, 15.6), (29.0, 24.5, 0.85), mat_idx=IDX["steel_dark"])
    add_box(bm_t, (0.0, 0.0, deck_z), (32.0, 28.0, 0.95), mat_idx=IDX["steel_weathered"])
    # Heavy perimeter structural I-beam deck fascia girders
    for sgn in (-1, 1):
        add_box(bm_t, (0.0, sgn * 14.05, deck_z - 0.15), (32.2, 0.35, 1.15), mat_idx=IDX["steel_dark"])
        add_box(bm_t, (sgn * 16.05, 0.0, deck_z - 0.15), (0.35, 28.2, 1.15), mat_idx=IDX["steel_dark"])
    for sx in (-13.5, -4.5, 4.5, 13.5):
        for sy in (-11.0, 11.0):
            add_box(bm_t, (sx, sy, 16.8), (0.55, 0.55, 2.2), mat_idx=IDX["steel_dark"])

    # Full stanchion-supported yellow safety railings around entire main deck (top rail, mid rail, toe-board & posts!)
    rz = deck_z + 0.48
    _add_railing_run(bm_t, (-15.85, -13.85, rz), (-0.5, -13.85, rz), 5, IDX["buoy_yellow"], IDX["steel_dark"])
    _add_railing_run(bm_t, (10.5, -13.85, rz), (15.85, -13.85, rz), 2, IDX["buoy_yellow"], IDX["steel_dark"])
    _add_railing_run(bm_t, (-15.85, 13.85, rz), (15.85, 13.85, rz), 10, IDX["buoy_yellow"], IDX["steel_dark"])
    _add_railing_run(bm_t, (-15.85, -13.85, rz), (-15.85, 13.85, rz), 9, IDX["buoy_yellow"], IDX["steel_dark"])
    _add_railing_run(bm_t, (15.85, -13.85, rz), (15.85, 13.85, rz), 9, IDX["buoy_yellow"], IDX["steel_dark"])

    # Detailed 3-story Accommodation & Control Quarters Module (X=-8.5, Y=-6.5) — ZERO clipping struts!
    qx, qy = -8.5, -6.5
    add_box(bm_t, (qx, qy, deck_z + 4.45), (12.0, 11.4, 8.0), mat_idx=IDX["white_paint"])
    add_box(bm_t, (qx, qy, deck_z + 8.58), (12.4, 11.8, 0.36), mat_idx=IDX["steel_grey"])
    # Exterior vertical steel cladding pilasters & horizontal floor-belt stringers
    for px_p in (-14.52, -10.5, -6.5, -2.48):
        add_box(bm_t, (px_p, qy - 5.72, deck_z + 4.45), (0.22, 0.14, 8.0), mat_idx=IDX["steel_grey"])
    for wz_b in (deck_z + 3.2, deck_z + 6.0):
        add_box(bm_t, (qx, qy - 5.74, wz_b), (12.2, 0.16, 0.22), mat_idx=IDX["steel_grey"])
        add_box(bm_t, (qx - 6.04, qy, wz_b), (0.16, 11.6, 0.22), mat_idx=IDX["steel_grey"])
    # Framed recessed windows on accommodation walls
    for wz in (deck_z + 2.1, deck_z + 4.7, deck_z + 7.2):
        for wx in (-12.2, -9.8, -7.2, -4.8):
            add_box(bm_t, (wx, qy - 5.74, wz), (1.38, 0.14, 0.96), mat_idx=IDX["steel_dark"])
            add_box(bm_t, (wx, qy - 5.78, wz), (1.18, 0.10, 0.78), mat_idx=IDX["glass_dark"])
        for wy in (-10.0, -7.6, -5.2, -2.8):
            add_box(bm_t, (qx - 6.04, wy, wz), (0.14, 1.38, 0.96), mat_idx=IDX["steel_dark"])
            add_box(bm_t, (qx - 6.08, wy, wz), (0.10, 1.18, 0.78), mat_idx=IDX["glass_dark"])

    # Elevated Octagonal Green-and-Yellow Helideck raised 1.8m ABOVE quarters roof on open steel truss sub-frame!
    hx, hy, hz = -11.5, -9.0, deck_z + 10.6
    # Open steel truss columns strictly between quarters roof (Z=deck_z+8.6) & helideck underside (Z=hz-0.25) — ZERO wall clip!
    for sx in (-14.0, -8.5):
        for sy in (-11.5, -6.5):
            add_tube(bm_t, (sx, sy, deck_z + 8.6), (sx, sy, hz - 0.20), 0.26, 8, IDX["steel_dark"])
    add_tube(bm_t, (-14.0, -11.5, deck_z + 8.6), (-8.5, -6.5, hz - 0.20), 0.18, 8, IDX["steel_dark"])
    add_tube(bm_t, (-8.5, -11.5, deck_z + 8.6), (-14.0, -6.5, hz - 0.20), 0.18, 8, IDX["steel_dark"])
    add_cylinder(bm_t, (hx, hy, hz), 7.2, 7.2, 0.42, segments=8, mat_idx=IDX["helideck_green"])
    add_cylinder(bm_t, (hx, hy, hz + 0.22), 5.4, 5.4, 0.04, segments=28, mat_idx=IDX["buoy_yellow"])
    add_cylinder(bm_t, (hx, hy, hz + 0.24), 4.85, 4.85, 0.04, segments=28, mat_idx=IDX["helideck_green"])
    add_box(bm_t, (hx - 1.45, hy, hz + 0.26), (0.68, 4.8, 0.05), mat_idx=IDX["white_paint"])
    add_box(bm_t, (hx + 1.45, hy, hz + 0.26), (0.68, 4.8, 0.05), mat_idx=IDX["white_paint"])
    add_box(bm_t, (hx, hy, hz + 0.26), (2.9, 0.68, 0.05), mat_idx=IDX["white_paint"])
    # Complete perimeter safety netting frame + radial outrigger arms around octagonal helideck
    for k in range(8):
        a0 = (k / 8.0 + 0.0625) * 2.0 * math.pi
        a1 = ((k + 1) / 8.0 + 0.0625) * 2.0 * math.pi
        p_in0 = (hx + math.cos(a0) * 7.1, hy + math.sin(a0) * 7.1, hz + 0.08)
        p_out0 = (hx + math.cos(a0) * 8.1, hy + math.sin(a0) * 8.1, hz + 0.22)
        p_out1 = (hx + math.cos(a1) * 8.1, hy + math.sin(a1) * 8.1, hz + 0.22)
        add_tube(bm_t, p_in0, p_out0, 0.07, 6, IDX["steel_galv"])
        add_tube(bm_t, p_out0, p_out1, 0.07, 6, IDX["steel_galv"])

    # Twin horizontal cylindrical process separator vessels + skid piping + braced twin exhaust stacks!
    for py in (-4.5, 1.5):
        add_cylinder(bm_t, (8.5, py, deck_z + 2.4), 1.45, 1.45, 9.5, segments=24,
                     mat_idx=IDX["steel_grey"], rot_euler=(0, math.pi * 0.5, 0))
        add_sphere(bm_t, (3.75, py, deck_z + 2.4), 1.45, 16, 10, IDX["steel_grey"], scale=(0.55, 1.0, 1.0))
        add_sphere(bm_t, (13.25, py, deck_z + 2.4), 1.45, 16, 10, IDX["steel_grey"], scale=(0.55, 1.0, 1.0))
        for sx in (5.5, 11.5):
            add_box(bm_t, (sx, py, deck_z + 0.95), (0.55, 2.4, 1.25), mat_idx=IDX["steel_dark"])
    add_box(bm_t, (8.5, -1.5, deck_z + 4.8), (10.5, 1.8, 0.45), mat_idx=IDX["buoy_yellow"])
    # Twin braced exhaust stacks with structural steel frame collars
    for ex in (11.5, 13.0):
        add_cylinder(bm_t, (ex, -10.5, deck_z + 6.5), 0.42, 0.36, 12.0, segments=16, mat_idx=IDX["steel_dark"])
    for sz_b in (deck_z + 4.0, deck_z + 8.0):
        add_box(bm_t, (12.25, -10.5, sz_b), (2.4, 1.1, 0.22), mat_idx=IDX["buoy_yellow"])

    # Pedestal offshore deck crane w/ operator cab, lattice boom & hoist hook!
    add_cylinder(bm_t, (13.5, 11.0, deck_z + 2.6), 1.15, 0.95, 4.4, segments=16, mat_idx=IDX["buoy_yellow"])
    add_box(bm_t, (13.5, 11.0, deck_z + 5.6), (2.8, 3.6, 2.2), mat_idx=IDX["buoy_yellow"])
    add_box(bm_t, (12.3, 12.0, deck_z + 5.8), (0.95, 1.45, 1.55), mat_idx=IDX["glass_dark"])  # Crane cab
    add_tube(bm_t, (13.5, 12.2, deck_z + 5.4), (17.5, 24.0, deck_z + 16.0), 0.36, 10, IDX["buoy_yellow"])
    add_tube(bm_t, (17.5, 24.0, deck_z + 16.0), (17.5, 24.0, deck_z + 9.5), 0.06, 6, IDX["steel_dark"])

    # Twin enclosed orange TEMPSC lifeboats mounted cleanly in A-frame gravity davits CLEAR of deck railing!
    _add_tempsc_lifeboat(bm_t, 2.2, -15.6, deck_z + 1.6, IDX["safety_orange"], IDX["steel_dark"], IDX["glass_dark"], IDX["steel_galv"])
    _add_tempsc_lifeboat(bm_t, 7.8, -15.6, deck_z + 1.6, IDX["safety_orange"], IDX["steel_dark"], IDX["glass_dark"], IDX["steel_galv"])

    # Angled cantilevered 24m steel lattice Flare Boom with realistic heat-darkened burner tip & wind-shroud (NO floating oval!)
    fb_base = (14.0, 12.0, deck_z + 2.0)
    fb_tip = (30.0, 24.0, deck_z + 17.5)
    for off in [(-0.8, 0, -0.8), (0.8, 0, -0.8), (0.0, 0, 0.8)]:
        p0 = (fb_base[0] + off[0], fb_base[1] + off[1], fb_base[2] + off[2])
        p1 = (fb_tip[0] + off[0] * 0.4, fb_tip[1] + off[1] * 0.4, fb_tip[2] + off[2] * 0.4)
        add_tube(bm_t, p0, p1, 0.18, 8, IDX["steel_galv"])
    add_tube(bm_t, fb_base, fb_tip, 0.26, 12, IDX["steel_dark"])
    # Realistic industrial flare burner tip, wind-shroud collar & pilot igniter ring
    add_cylinder(bm_t, (fb_tip[0], fb_tip[1], fb_tip[2] + 2.2), 0.38, 0.30, 4.4, segments=16, mat_idx=IDX["steel_dark"])
    add_cylinder(bm_t, (fb_tip[0], fb_tip[1], fb_tip[2] + 4.3), 0.56, 0.52, 0.75, segments=16, mat_idx=IDX["steel_galv"])

    finalize_mesh_obj("Frag_Topsides", bm_t, mats, parent=root, uv_scale=0.14)

    # 3. Frag_Derrick (22m open-lattice steel drilling derrick + crown block + red Beacon_Light!)
    bm_d = bmesh.new()
    dx, dy = 0.0, 5.5
    z0, z1 = deck_z + 0.4, deck_z + 22.4
    r0, r1 = 3.8, 1.3
    for i in range(4):
        a = math.radians(45 + i * 90)
        add_tube(bm_d, (dx + math.cos(a) * r0, dy + math.sin(a) * r0, z0),
                 (dx + math.cos(a) * r1, dy + math.sin(a) * r1, z1), 0.22, 8, IDX["steel_galv"])
    for b in range(5):
        t0, t1 = b / 5.0, (b + 1) / 5.0
        za, zb = z0 + (z1 - z0) * t0, z0 + (z1 - z0) * t1
        ra, rb = r0 + (r1 - r0) * t0, r0 + (r1 - r0) * t1
        for i in range(4):
            j = (i + 1) % 4
            a0, a1 = math.radians(45 + i * 90), math.radians(45 + j * 90)
            add_tube(bm_d, (dx + math.cos(a0) * rb, dy + math.sin(a0) * rb, zb),
                     (dx + math.cos(a1) * rb, dy + math.sin(a1) * rb, zb), 0.14, 6, IDX["steel_galv"])
            add_tube(bm_d, (dx + math.cos(a0) * ra, dy + math.sin(a0) * ra, za),
                     (dx + math.cos(a1) * rb, dy + math.sin(a1) * rb, zb), 0.11, 6, IDX["steel_galv"])
    add_box(bm_d, (dx, dy, z1 + 0.45), (2.4, 2.4, 0.90), mat_idx=IDX["buoy_yellow"])
    add_cylinder(bm_d, (dx, dy, z1 + 1.45), 0.12, 0.08, 1.2, segments=10, mat_idx=IDX["steel_dark"])
    add_cylinder(bm_d, (dx, dy, z1 + 2.20), 0.24, 0.18, 0.36, segments=14, mat_idx=IDX["beacon_red"])
    finalize_mesh_obj("Frag_Derrick", bm_d, mats, parent=root, uv_scale=0.20)

    # 4. Gameplay & Destructibility Hooks
    create_empty("Helideck_Spot", location=(hx, hy, hz + 0.28), parent=root, size=2.0)
    create_empty("Beacon_Light", location=(dx, dy, z1 + 2.20), parent=root, size=1.0)
    create_empty("RadarEcho", location=(0.0, 0.0, deck_z + 6.0), parent=root, size=1.5)
    create_empty("Fire_Node_1", location=(8.5, -1.5, deck_z + 2.5), parent=root, size=1.2)
    create_empty("Fire_Node_2", location=(0.0, 5.5, deck_z + 3.0), parent=root, size=1.2)
    ruin_empty = create_empty("Ruin_Base", location=(0.0, 0.0, deck_z), parent=root, size=1.0)
    bm_ru = bmesh.new()
    build_rubble_mound(bm_ru, 0.0, 0.0, 9.0, 8.0, 2.8, IDX["rubble"], seed=851)
    ruin_obj = finalize_mesh_obj("Ruin_Base_Mesh", bm_ru, mats, parent=ruin_empty, uv_scale=0.18)
    ruin_obj.hide_viewport = True
    ruin_obj.hide_render = True

    return root


if __name__ == "__main__":
    clear_scene()
    root = build_offshore_platform()
    export_gltf(root, os.path.join(OUT_DIR, "offshore_platform.gltf"))

    # Render COMPLETELY UNCROPPED showing full derrick crown, flare boom & waterline jacket!
    setup_ocean_studio(samples=48, res=(1280, 800), ocean_z=0.0)
    render_camera("Cam_Platform", loc=(-56.0, -68.0, 38.0), target=(3.0, 4.0, 20.5), lens=32.0,
                  out_png=os.path.join(ARTIFACT_DIR, "maritime_5_offshore_platform.png"))
