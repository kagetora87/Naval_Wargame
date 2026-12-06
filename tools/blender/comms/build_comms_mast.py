"""Build 35m Freestanding Galvanized Steel Lattice Communications Tower (Pass 2 AAA polish):
- Full-shot & top-shot framing verifying base cabinet, concrete pad, cable ice-bridge, dual 36-seg microwave
  drum dishes (clear of platform handrails!), dual-bracket Link-16 sector panels, balun-mounted HF dipoles,
  stand-off coaxial cable ladder with feeder jumpers, and caged red emissive Beacon_Light + Antenna_Top!
"""
import os
import sys
import math
import bpy
import bmesh

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from comms_common import (
    OUT_DIR, ARTIFACT_DIR, get_comms_materials, clear_scene,
    create_empty, add_box, add_cylinder, add_sphere, add_beam,
    finalize_mesh_obj, build_rubble_mound, export_gltf, setup_studio_render, render_camera
)


def _add_microwave_drum(bm, mount_pos, ladder_pos, radius, depth, az_rad, radome_idx, dark_idx, galv_idx, cable_idx):
    """Add a smooth 36-segment white shrouded microwave drum dish with bolted clamp plate, sway strut & coax feeder."""
    mx, my, mz = mount_pos
    dx, dy = math.cos(az_rad), math.sin(az_rad)
    # Bolted steel clamp plate on tower leg + standoff pipe arm + vertical mounting mast
    add_box(bm, (mx, my, mz), (0.24, 0.24, 0.32), mat_idx=dark_idx)
    cx, cy = mx + dx * 0.72, my + dy * 0.72
    add_beam(bm, (mx, my, mz), (cx, cy, mz), 0.08, mat_idx=galv_idx)
    add_cylinder(bm, (cx, cy, mz), 0.055, 0.055, radius * 1.55, segments=12, mat_idx=galv_idx)
    # Angled diagonal sway-strut stabilizing drum against wind load
    add_beam(bm, (mx, my, mz - radius * 0.85), (cx + dx * 0.25, cy + dy * 0.25, mz), 0.052, mat_idx=galv_idx)
    # Smooth 36-seg white shrouded drum + dark front lip ring + rear waveguide housing
    dcx, dcy = cx + dx * (depth * 0.5 + 0.14), cy + dy * (depth * 0.5 + 0.14)
    rot_e = (0.0, math.pi * 0.5, az_rad)
    add_cylinder(bm, (dcx, dcy, mz), radius, radius, depth, segments=36, mat_idx=radome_idx, rot_euler=rot_e)
    fcx, fcy = cx + dx * (depth + 0.14), cy + dy * (depth + 0.14)
    add_cylinder(bm, (fcx, fcy, mz), radius * 1.02, radius * 1.02, 0.055, segments=36, mat_idx=dark_idx, rot_euler=rot_e)
    add_cylinder(bm, (cx + dx * 0.12, cy + dy * 0.12, mz), radius * 0.36, radius * 0.26, 0.24, segments=18, mat_idx=dark_idx, rot_euler=rot_e)
    # Black coaxial waveguide jumper cable routed cleanly from dish rear to vertical cable ladder!
    add_beam(bm, (cx + dx * 0.05, cy + dy * 0.05, mz - 0.18), ladder_pos, 0.036, mat_idx=cable_idx)


def build_comms_mast_lattice(parent_loc=(0, 0, 0)):
    md = get_comms_materials()
    mnames = [
        "concrete", "steel_galv", "steel_dark", "radome_white", "dish_white",
        "cable_black", "chrome", "hazard_yellow", "safety_red", "beacon_glow", "rubble"
    ]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("comms_mast_lattice_Root", location=parent_loc)

    # 1. Foundation_Base (7.6m x 8.2m concrete pad + 4 bolted pier footings)
    bm_f = bmesh.new()
    add_box(bm_f, (0.0, -0.4, -0.18), (7.6, 8.2, 0.64), mat_idx=IDX["concrete"])
    base_hw = 2.15
    for sx in (-1, 1):
        for sy in (-1, 1):
            fx, fy = sx * base_hw, sy * base_hw
            add_box(bm_f, (fx, fy, 0.34), (0.88, 0.88, 0.56), mat_idx=IDX["concrete"])
            add_box(bm_f, (fx, fy, 0.66), (0.52, 0.52, 0.08), mat_idx=IDX["steel_dark"])
            for bx in (-0.18, 0.18):
                for by in (-0.18, 0.18):
                    add_cylinder(bm_f, (fx + bx, fy + by, 0.72), 0.028, 0.028, 0.10, segments=8, mat_idx=IDX["chrome"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root, uv_scale=0.20)

    # 2. Frag_Cabinet (Weatherproof base telecom cabinet + overhead steel cable ice-bridge into stand-off cable ladder!)
    bm_cb = bmesh.new()
    cx, cy = 0.0, -3.45
    add_box(bm_cb, (cx, cy, 1.15), (2.05, 1.18, 2.08), mat_idx=IDX["dish_white"])
    add_box(bm_cb, (cx, cy, 2.24), (2.22, 1.34, 0.12), mat_idx=IDX["steel_dark"])
    for dx in (-0.48, 0.48):
        add_box(bm_cb, (cx + dx, cy - 0.60, 1.12), (0.86, 0.04, 1.80), mat_idx=IDX["steel_galv"])
        for lz in (0.45, 0.55, 0.65, 0.75):
            add_box(bm_cb, (cx + dx, cy - 0.63, lz), (0.58, 0.025, 0.032), mat_idx=IDX["steel_dark"])
        add_box(bm_cb, (cx + dx * 0.25, cy - 0.64, 1.15), (0.06, 0.05, 0.16), mat_idx=IDX["chrome"])
    add_box(bm_cb, (cx + 0.56, cy - 0.63, 1.68), (0.38, 0.02, 0.28), mat_idx=IDX["hazard_yellow"])
    add_box(bm_cb, (cx + 0.56, cy - 0.645, 1.72), (0.30, 0.015, 0.08), mat_idx=IDX["safety_red"])
    # Overhead steel cable ice-bridge carrying 4 black coax cables cleanly into the exterior ladder at Y = -2.41m!
    add_box(bm_cb, (0.0, -2.55, 1.96), (0.64, 1.05, 0.08), mat_idx=IDX["steel_galv"])
    for sx in (-0.28, 0.28):
        add_cylinder(bm_cb, (sx, -2.65, 1.05), 0.04, 0.04, 1.86, segments=8, mat_idx=IDX["steel_dark"])
    for kx in (-0.18, -0.06, 0.06, 0.18):
        add_beam(bm_cb, (kx, cy + 0.56, 1.92), (kx, -2.41, 2.02), 0.040, mat_idx=IDX["cable_black"])
    finalize_mesh_obj("Frag_Cabinet", bm_cb, mats, parent=root)

    tiers = [
        (0.68, 2.15), (4.5, 1.90), (8.5, 1.66), (12.5, 1.44), (16.5, 1.24),
        (20.5, 1.06), (24.5, 0.90), (28.5, 0.74), (32.0, 0.62), (34.6, 0.52)
    ]

    def _add_mast_range(bm, idx_s, idx_e, leg_w=0.125, brace_w=0.058):
        for t in range(idx_s, idx_e):
            z0, w0 = tiers[t]
            z1, w1 = tiers[t + 1]
            c0 = [(-w0, -w0, z0), (w0, -w0, z0), (w0, w0, z0), (-w0, w0, z0)]
            c1 = [(-w1, -w1, z1), (w1, -w1, z1), (w1, w1, z1), (-w1, w1, z1)]
            # Galvanized lower/mid tower + alternating aviation red/white upper 3 tiers!
            if t < 6:
                m_idx = IDX["steel_galv"]
            else:
                m_idx = IDX["safety_red"] if t % 2 == 0 else IDX["dish_white"]
            for k in range(4):
                add_beam(bm, c0[k], c1[k], leg_w, mat_idx=m_idx)
            for k in range(4):
                kn = (k + 1) % 4
                add_beam(bm, c1[k], c1[kn], brace_w * 1.15, mat_idx=m_idx)
                add_beam(bm, c0[k], c1[kn], brace_w, mat_idx=m_idx)
                add_beam(bm, c0[kn], c1[k], brace_w, mat_idx=m_idx)
            if t % 2 == 1:
                add_beam(bm, c1[0], c1[2], brace_w * 0.75, mat_idx=m_idx)
                add_beam(bm, c1[1], c1[3], brace_w * 0.75, mat_idx=m_idx)
            # Stand-off coaxial cable ladder clearly offset 0.28m OUTSIDE -Y face (ZERO girt clipping!) + stand-off brackets!
            y0_c, y1_c = -w0 - 0.28, -w1 - 0.28
            for lx in (-0.28, 0.28):
                add_beam(bm, (lx, y0_c, z0), (lx, y1_c, z1), 0.036, mat_idx=IDX["steel_dark"])
                # Horizontal stand-off clamp bracket tying ladder to tower girt at z1
                add_beam(bm, (lx, -w1, z1), (lx, y1_c, z1), 0.032, mat_idx=IDX["steel_galv"])
            for r_step in range(1, 5):
                rf = r_step / 5.0
                rz = z0 + (z1 - z0) * rf
                ry = y0_c + (y1_c - y0_c) * rf
                add_beam(bm, (-0.28, ry, rz), (0.28, ry, rz), 0.022, mat_idx=IDX["steel_dark"])
            for kx in (-0.18, -0.06, 0.06, 0.18):
                add_beam(bm, (kx, y0_c + 0.04, z0), (kx, y1_c + 0.04, z1), 0.032, mat_idx=IDX["cable_black"])

    # 3. Frag_Mast_Lower
    bm_lo = bmesh.new()
    _add_mast_range(bm_lo, 0, 4, leg_w=0.13, brace_w=0.062)
    finalize_mesh_obj("Frag_Mast_Lower", bm_lo, mats, parent=root)

    # 4. Frag_Mast_Upper
    bm_up = bmesh.new()
    _add_mast_range(bm_up, 4, len(tiers) - 1, leg_w=0.105, brace_w=0.052)

    # Mid-tower maintenance deck platform at Z = 20.5m with yellow toe-kickboards & handrails!
    pz, pw = 20.5, 3.05
    add_box(bm_up, (0, 0, pz), (pw, pw, 0.14), mat_idx=IDX["steel_dark"])
    for sgn in (-1, 1):
        add_box(bm_up, (0, sgn * (pw * 0.5 - 0.04), pz + 0.14), (pw, 0.03, 0.14), mat_idx=IDX["hazard_yellow"])
        add_box(bm_up, (sgn * (pw * 0.5 - 0.04), 0, pz + 0.14), (0.03, pw, 0.14), mat_idx=IDX["hazard_yellow"])
    for rz in (pz + 0.56, pz + 1.08):
        for sgn in (-1, 1):
            add_box(bm_up, (0, sgn * (pw * 0.5 - 0.04), rz), (pw, 0.04, 0.04), mat_idx=IDX["steel_galv"])
            add_box(bm_up, (sgn * (pw * 0.5 - 0.04), 0, rz), (0.04, pw, 0.04), mat_idx=IDX["steel_galv"])
    for sx in (-1.48, 0.0, 1.48):
        for sy in (-1.48, 1.48):
            add_cylinder(bm_up, (sx, sy, pz + 0.56), 0.025, 0.025, 1.08, segments=8, mat_idx=IDX["steel_galv"])

    # Dual smooth 36-seg Microwave Drum Dishes (CLEAR above platform handrail at Z=23.2m & Z=26.6m, with coax feeders!)
    _add_microwave_drum(bm_up, (0.94, -0.20, 23.2), (0.18, -1.24, 23.0), radius=0.88, depth=0.60, az_rad=-0.35,
                        radome_idx=IDX["radome_white"], dark_idx=IDX["steel_dark"],
                        galv_idx=IDX["steel_galv"], cable_idx=IDX["cable_black"])
    _add_microwave_drum(bm_up, (-0.82, -0.30, 26.6), (-0.18, -1.10, 26.4), radius=0.72, depth=0.52, az_rad=math.pi + 0.45,
                        radome_idx=IDX["radome_white"], dark_idx=IDX["steel_dark"],
                        galv_idx=IDX["steel_galv"], cable_idx=IDX["cable_black"])

    # HF Dipole Crossarms with clamp collars & RF balun insulators at Z = 29.6m & Z = 32.8m!
    for hz, span in [(29.6, 4.6), (32.8, 3.6)]:
        add_box(bm_up, (0, 0, hz), (span, 0.08, 0.08), mat_idx=IDX["steel_galv"])
        add_box(bm_up, (0, 0, hz), (0.08, span, 0.08), mat_idx=IDX["steel_galv"])
        add_box(bm_up, (0, 0, hz), (0.28, 0.28, 0.14), mat_idx=IDX["steel_dark"])
        for sgn in (-1, 1):
            for (px, py) in [(sgn * (span * 0.48), 0), (0, sgn * (span * 0.48))]:
                # Black RF balun insulator clamp block + white vertical dipole whip
                add_box(bm_up, (px, py, hz), (0.14, 0.14, 0.22), mat_idx=IDX["steel_dark"])
                add_cylinder(bm_up, (px, py, hz + 0.55), 0.032, 0.020, 2.35, segments=10, mat_idx=IDX["dish_white"])
    # 3-Sector Link-16/UHF panel array around Z = 31.2m with DUAL top & bottom scissor brackets + RF coax jumpers!
    for k in range(3):
        ang = k * (2.0 * math.pi / 3.0) + 0.52
        px, py = math.cos(ang) * 1.05, math.sin(ang) * 1.05
        for bz in (30.65, 31.75):
            add_beam(bm_up, (math.cos(ang) * 0.64, math.sin(ang) * 0.64, bz), (px, py, bz), 0.045, mat_idx=IDX["steel_galv"])
        add_box(bm_up, (px, py, 31.2), (0.14, 0.34, 1.55), mat_idx=IDX["radome_white"], rot_euler=(0, 0, ang))
        add_beam(bm_up, (px, py, 30.40), (0.0, -0.92, 30.25), 0.028, mat_idx=IDX["cable_black"])

    # Top cap plate, lightning rod arrestor & protective wire cage around Beacon_Light!
    add_box(bm_up, (0, 0, 34.62), (1.16, 1.16, 0.08), mat_idx=IDX["steel_dark"])
    add_cylinder(bm_up, (0.36, 0.36, 35.75), 0.024, 0.008, 2.2, segments=8, mat_idx=IDX["chrome"])
    for k in range(4):
        ang = k * (math.pi * 0.5) + 0.4
        add_beam(bm_up, (math.cos(ang) * 0.22, math.sin(ang) * 0.22, 34.72),
                 (math.cos(ang) * 0.16, math.sin(ang) * 0.16, 35.30), 0.018, mat_idx=IDX["steel_galv"])
    finalize_mesh_obj("Frag_Mast_Upper", bm_up, mats, parent=root)

    # 5. Beacon_Light (Dedicated emissive red aviation strobe + Antenna_Top Empty!)
    bm_bc = bmesh.new()
    add_cylinder(bm_bc, (0, 0, 34.82), 0.14, 0.12, 0.28, segments=14, mat_idx=IDX["steel_dark"])
    add_sphere(bm_bc, (0, 0, 35.06), radius=0.17, u_seg=16, v_seg=12, mat_idx=IDX["beacon_glow"])
    finalize_mesh_obj("Beacon_Light", bm_bc, mats, parent=root)
    create_empty("Antenna_Top", (0.0, 0.0, 35.30), parent=root, size=1.5)

    bm_r = bmesh.new()
    build_rubble_mound(bm_r, 0, 0, 3.8, 3.8, 1.2, IDX["rubble"], seed=501)
    r_obj = finalize_mesh_obj("Rubble_Base", bm_r, mats, parent=root)
    r_obj.hide_viewport = True
    r_obj.hide_render = True
    create_empty("Fire_Socket_0", (0.0, -3.45, 1.5), parent=root)
    create_empty("Fire_Socket_1", (0.0, 0.0, 4.0), parent=root)
    create_empty("Smoke_Socket_0", (0.0, -2.5, 4.5), parent=root)
    return root


def main():
    clear_scene()
    root = build_comms_mast_lattice()
    export_gltf(root, os.path.join(OUT_DIR, "comms_mast_lattice.gltf"))

    # Render 1: Full 35m Mast Silhouette showing concrete pad, base cabinet, ice-bridge ALL THE WAY to red Beacon_Light!
    clear_scene()
    setup_studio_render(samples=48)
    build_comms_mast_lattice(parent_loc=(0, 0, 0))
    render_camera("Cam_MastFull", (38.0, -52.0, 19.0), (0.0, -0.5, 17.5), lens=32.0,
                  out_png=os.path.join(ARTIFACT_DIR, "comms_1_mast_full.png"))

    # Render 2: Upper Platform, BOTH Microwave Drum Dishes, Link-16 Panels, HF Dipoles & Red Beacon_Light!
    render_camera("Cam_MastTop", (15.5, -20.5, 29.5), (0.0, 0.0, 28.5), lens=36.0,
                  out_png=os.path.join(ARTIFACT_DIR, "comms_2_mast_antennas_closeup.png"))


if __name__ == "__main__":
    main()
