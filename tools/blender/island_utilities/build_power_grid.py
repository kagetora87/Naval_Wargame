"""Build AAA Island Power Grid Infrastructure (Pass 2 AAA polish):
- power_tower_hv.gltf (28m 3-arm double-circuit 6-phase steel lattice HV pylon matching ref1)
- power_pole_dist.gltf (11.5m concrete utility distribution pole with V-braces, banded transformer & bushings)
- power_line_span_40m.gltf (smooth 24-step 6-phase + ground-wire catenary span with spherical aviation markers)
- power_substation_small.gltf (14m x 10m fenced substation with open picket fence/gate, barbed-wire arms,
  gravel oil pit, ribbed transformer bushings, busbars, and detailed switchgear kiosk with HVAC)
"""
import os
import sys
import math
import bpy
import bmesh

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from utilities_common import (
    REPO_ROOT, ARTIFACT_DIR, get_utilities_materials, clear_scene,
    create_empty, add_box, add_cylinder, add_sphere, add_beam, add_catenary_cable,
    finalize_mesh_obj, build_rubble_mound, export_gltf, setup_studio_render, render_camera
)

OUT_DIR = os.path.join(REPO_ROOT, "assets", "buildings", "power")

# Exact 3-arm double-circuit (6-phase) geometry shared between power_tower_hv and power_line_span_40m
HV_ARMS = [
    (15.6, 1.48, 4.6, 0),  # Lower arm pair
    (19.6, 1.32, 5.6, 1),  # Middle widest arm pair (classic double-circuit silhouette!)
    (23.6, 1.15, 4.3, 2),  # Upper arm pair
]
INS_LEN = 1.55


def _get_power_mats():
    md = get_utilities_materials()
    mnames = [
        "steel_galv", "steel_dark", "concrete", "ceramic_brown", "cable_dark",
        "transformer", "gravel", "hazard_yellow", "safety_red", "safety_orange",
        "gen_white_smooth", "chrome", "rubble"
    ]
    return [md[k] for k in mnames], {k: i for i, k in enumerate(mnames)}


def add_insulator_string(bm, top_pos, length=INS_LEN, n_discs=7, ceramic_idx=3, steel_idx=0, upright=False):
    """Add a realistic ribbed ceramic disc insulator string (hanging or upright bushing)."""
    x, y, z = top_pos
    sgn = 1.0 if upright else -1.0
    add_cylinder(bm, (x, y, z + sgn * length * 0.5), 0.042, 0.042, length, segments=10, mat_idx=steel_idx)
    for k in range(n_discs):
        dz = z + sgn * (0.14 + (k / max(1, n_discs - 1)) * (length - 0.28))
        r_disc = 0.14 if not upright else 0.12 - (k / max(1, n_discs - 1)) * 0.03
        add_cylinder(bm, (x, y, dz), r_disc, r_disc * 0.78, 0.085, segments=12, mat_idx=ceramic_idx)
    return (x, y, z + sgn * length)


def build_power_tower_hv(parent_loc=(0, 0, 0)):
    """Build 28m Tall 3-Arm Double-Circuit (6-Phase) Steel Lattice HV Transmission Pylon (ref1!)."""
    mats, IDX = _get_power_mats()
    root = create_empty("power_tower_hv_Root", location=parent_loc)

    # 1. Foundation_Base (4 chamfered concrete pier footings + steel baseplates + 4 anchor bolts each!)
    bm_f = bmesh.new()
    base_hw = 3.35
    for sx in (-1, 1):
        for sy in (-1, 1):
            fx, fy = sx * base_hw, sy * base_hw
            add_box(bm_f, (fx, fy, 0.35), (1.10, 1.10, 1.10), mat_idx=IDX["concrete"])
            add_box(bm_f, (fx, fy, 0.94), (0.64, 0.64, 0.10), mat_idx=IDX["steel_dark"])
            for bx in (-0.22, 0.22):
                for by in (-0.22, 0.22):
                    add_cylinder(bm_f, (fx + bx, fy + by, 1.02), 0.035, 0.035, 0.12, segments=8, mat_idx=IDX["chrome"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root)

    tiers = [
        (0.95, 3.35), (4.6, 2.75), (8.4, 2.20), (12.0, 1.72),
        (15.6, 1.48), (19.6, 1.32), (23.6, 1.15), (26.2, 0.68), (28.0, 0.10)
    ]

    def _add_lattice_range(bm, idx_start, idx_end, leg_w=0.14, brace_w=0.068):
        for t in range(idx_start, idx_end):
            z0, w0 = tiers[t]
            z1, w1 = tiers[t + 1]
            zm, wm = 0.5 * (z0 + z1), 0.5 * (w0 + w1)
            c0 = [(-w0, -w0, z0), (w0, -w0, z0), (w0, w0, z0), (-w0, w0, z0)]
            c1 = [(-w1, -w1, z1), (w1, -w1, z1), (w1, w1, z1), (-w1, w1, z1)]
            cm = [(-wm, -wm, zm), (wm, -wm, zm), (wm, wm, zm), (-wm, wm, zm)]
            for k in range(4):
                add_beam(bm, c0[k], c1[k], leg_w, mat_idx=IDX["steel_galv"])
            for k in range(4):
                kn = (k + 1) % 4
                add_beam(bm, c1[k], c1[kn], brace_w * 1.15, mat_idx=IDX["steel_galv"])
                add_beam(bm, c0[k], c1[kn], brace_w, mat_idx=IDX["steel_galv"])
                add_beam(bm, c0[kn], c1[k], brace_w, mat_idx=IDX["steel_galv"])
                # Secondary horizontal mid-sub-brace for authentic ref1 lattice density!
                if w0 > 1.0:
                    add_beam(bm, cm[k], cm[kn], brace_w * 0.72, mat_idx=IDX["steel_galv"])
            # Internal plan diaphragm X-brace every 2 tiers
            if t % 2 == 0 and w1 > 0.7:
                add_beam(bm, c1[0], c1[2], brace_w * 0.75, mat_idx=IDX["steel_galv"])
                add_beam(bm, c1[1], c1[3], brace_w * 0.75, mat_idx=IDX["steel_galv"])

    # 2. Frag_Tower_Lower
    bm_lo = bmesh.new()
    _add_lattice_range(bm_lo, 0, 4, leg_w=0.145, brace_w=0.072)
    finalize_mesh_obj("Frag_Tower_Lower", bm_lo, mats, parent=root)

    # 3. Frag_Tower_Upper + 3 cantilevered double-circuit crossarms (6 phase insulator strings!)
    bm_up = bmesh.new()
    _add_lattice_range(bm_up, 4, len(tiers) - 1, leg_w=0.12, brace_w=0.062)

    for az, tw, reach, aidx in HV_ARMS:
        for side in (-1, 1):
            x_in = side * tw
            x_out = side * reach
            for sy in (-1, 1):
                p_in_bot = (x_in, sy * tw, az)
                p_in_top = (x_in, sy * tw, az + 1.35)
                p_tip = (x_out, 0.0, az + 0.12)
                add_beam(bm_up, p_in_bot, p_tip, 0.095, mat_idx=IDX["steel_galv"])
                add_beam(bm_up, p_in_top, p_tip, 0.088, mat_idx=IDX["steel_galv"])
            for frac in (0.33, 0.66):
                xm = x_in + (x_out - x_in) * frac
                ym = tw * (1.0 - frac)
                zt = az + 1.35 * (1.0 - frac) + 0.12 * frac
                add_beam(bm_up, (xm, -ym, az + 0.08), (xm, ym, az + 0.08), 0.06, mat_idx=IDX["steel_galv"])
                add_beam(bm_up, (xm, -ym, az + 0.08), (xm, 0.0, zt), 0.06, mat_idx=IDX["steel_galv"])
                add_beam(bm_up, (xm, ym, az + 0.08), (xm, 0.0, zt), 0.06, mat_idx=IDX["steel_galv"])
            ins_bot = add_insulator_string(bm_up, (x_out, 0.0, az + 0.04), length=INS_LEN, n_discs=7,
                                           ceramic_idx=IDX["ceramic_brown"], steel_idx=IDX["steel_galv"])
            add_catenary_cable(bm_up, (x_out, -0.50, ins_bot[2]), (x_out, 0.50, ins_bot[2]),
                               sag=0.52, radius=0.024, steps=10, mat_idx=IDX["cable_dark"])
            create_empty(f"Wire_Socket_{'L' if side < 0 else 'R'}{aidx}", ins_bot, parent=root, size=0.8)

    # Top ground-wire shield peak + spherical red obstruction beacon
    add_sphere(bm_up, (0, 0, 28.18), radius=0.14, u_seg=12, v_seg=8, mat_idx=IDX["safety_red"])
    create_empty("Wire_Socket_Top", (0, 0, 28.02), parent=root, size=0.8)
    finalize_mesh_obj("Frag_Tower_Upper", bm_up, mats, parent=root)

    bm_r = bmesh.new()
    build_rubble_mound(bm_r, 0, 0, 3.6, 3.6, 1.1, IDX["rubble"], seed=101)
    r_obj = finalize_mesh_obj("Rubble_Base", bm_r, mats, parent=root)
    r_obj.hide_viewport = True
    r_obj.hide_render = True
    create_empty("Fire_Socket_0", (0, 0, 2.5), parent=root)
    create_empty("Smoke_Socket_0", (0, 0, 5.0), parent=root)
    return root


def build_power_pole_dist(parent_loc=(0, 0, 0)):
    """Build 11.5m Concrete Distribution Pole with V-Braced Crossarm, Banded Transformer, Ribbed Bushings & Wires."""
    mats, IDX = _get_power_mats()
    root = create_empty("power_pole_dist_Root", location=parent_loc)

    bm_f = bmesh.new()
    add_cylinder(bm_f, (0, 0, 0.18), 0.52, 0.44, 0.65, segments=14, mat_idx=IDX["concrete"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root)

    bm_p = bmesh.new()
    add_cylinder(bm_p, (0, 0, 5.95), 0.24, 0.14, 11.5, segments=16, mat_idx=IDX["concrete"])
    # Galvanized steel crossarm + crisp diagonal V-braces + pole collar clamp
    add_box(bm_p, (0, 0.18, 10.6), (3.1, 0.14, 0.16), mat_idx=IDX["steel_galv"])
    add_cylinder(bm_p, (0, 0, 10.6), 0.17, 0.17, 0.22, segments=14, mat_idx=IDX["steel_dark"])
    for sx in (-1, 1):
        add_beam(bm_p, (0, 0.14, 9.55), (sx * 1.15, 0.18, 10.55), 0.065, mat_idx=IDX["steel_galv"])
    # 3 ribbed porcelain pin insulators + short stub conductor tails!
    for sx, lbl in [(-1.35, "L"), (0.0, "C"), (1.35, "R")]:
        add_insulator_string(bm_p, (sx, 0.18, 10.68), length=0.34, n_discs=3,
                             ceramic_idx=IDX["ceramic_brown"], steel_idx=IDX["steel_galv"], upright=True)
        add_catenary_cable(bm_p, (sx, -1.6, 11.02), (sx, 1.6, 11.02), sag=0.06, radius=0.022, steps=8, mat_idx=IDX["cable_dark"])
        create_empty(f"Wire_Socket_{lbl}", (sx, 0.18, 11.02), parent=root, size=0.5)
    for rz in range(3, 10):
        add_box(bm_p, (0.20 if rz % 2 == 0 else -0.20, 0.0, rz * 1.0), (0.16, 0.03, 0.03), mat_idx=IDX["steel_galv"])
    finalize_mesh_obj("Frag_Pole_Shaft", bm_p, mats, parent=root)

    # Pole-mounted transformer with steel mounting collar bands, cooling fins, ribbed HV/LV bushings & jumper leads!
    bm_t = bmesh.new()
    add_cylinder(bm_t, (0, -0.56, 8.2), 0.34, 0.34, 1.18, segments=18, mat_idx=IDX["transformer"])
    add_cylinder(bm_t, (0, -0.56, 8.81), 0.37, 0.37, 0.06, segments=18, mat_idx=IDX["steel_dark"])
    # Steel pole-mounting bands & stand-off brackets
    for bz in (7.85, 8.55):
        add_cylinder(bm_t, (0, 0, bz), 0.21, 0.21, 0.09, segments=14, mat_idx=IDX["steel_galv"])
        add_box(bm_t, (0, -0.26, bz), (0.18, 0.34, 0.09), mat_idx=IDX["steel_galv"])
    # Vertical cooling fins on front of drum
    for fx in (-0.22, -0.08, 0.08, 0.22):
        add_box(bm_t, (fx, -0.88, 8.15), (0.04, 0.18, 0.85), mat_idx=IDX["transformer"])
    # 2 ribbed HV bushings + jumper cables up to crossarm conductors!
    for bx, wx in [(-0.15, -1.35), (0.15, 1.35)]:
        tip = add_insulator_string(bm_t, (bx, -0.56, 8.84), length=0.45, n_discs=4,
                                   ceramic_idx=IDX["ceramic_brown"], steel_idx=IDX["steel_galv"], upright=True)
        add_catenary_cable(bm_t, tip, (wx * 0.55, 0.18, 10.98), sag=0.14, radius=0.018, steps=8, mat_idx=IDX["cable_dark"])
    # 3 LV side bushings + weatherhead conduit drop
    for bx in (-0.14, 0.0, 0.14):
        add_cylinder(bm_t, (bx, -0.95, 8.52), 0.032, 0.028, 0.18, segments=8,
                     mat_idx=IDX["ceramic_brown"], rot_euler=(math.pi * 0.5, 0, 0))
    create_empty("Building_Drop_Socket", (0, -1.04, 8.52), parent=root, size=0.5)
    finalize_mesh_obj("Frag_Transformer", bm_t, mats, parent=root)

    bm_r = bmesh.new()
    build_rubble_mound(bm_r, 0, 0, 1.2, 1.2, 0.55, IDX["rubble"], seed=102)
    r_obj = finalize_mesh_obj("Rubble_Base", bm_r, mats, parent=root)
    r_obj.hide_viewport = True
    r_obj.hide_render = True
    create_empty("Fire_Socket_0", (0, -0.5, 8.4), parent=root)
    return root


def build_power_line_span_40m(parent_loc=(0, 0, 0)):
    """Build Smooth 40m 6-Phase + Ground-Wire Catenary Span (exact match to HV_ARMS, ZERO crossing/clipping!)."""
    mats, IDX = _get_power_mats()
    root = create_empty("power_line_span_40m_Root", location=parent_loc)
    bm = bmesh.new()
    for az, _, reach, _ in HV_ARMS:
        wz = az + 0.04 - INS_LEN
        for side in (-1, 1):
            wx = side * reach
            add_catenary_cable(bm, (wx, -20.0, wz), (wx, 20.0, wz), sag=1.75, radius=0.032,
                               steps=24, segments=8, mat_idx=IDX["cable_dark"])
    # Top overhead shield/ground wire + true SPHERICAL orange aviation marker balls!
    add_catenary_cable(bm, (0.0, -20.0, 28.02), (0.0, 20.0, 28.02), sag=1.20, radius=0.024,
                       steps=24, segments=8, mat_idx=IDX["cable_dark"])
    for my in (-10.0, 0.0, 10.0):
        t = (my + 20.0) / 40.0
        mz = 28.02 - 4.0 * 1.20 * t * (1.0 - t)
        add_sphere(bm, (0.0, my, mz), radius=0.28, u_seg=14, v_seg=10, mat_idx=IDX["safety_orange"])
    finalize_mesh_obj("Power_Lines_Mesh", bm, mats, parent=root)
    create_empty("Span_Start", (0, -20.0, 0), parent=root)
    create_empty("Span_End", (0, 20.0, 0), parent=root)
    return root


def build_power_substation_small(parent_loc=(0, 0, 0)):
    """Build 14m x 10m AAA Island Distribution Substation (open picket fence/gate, barbed wire, gravel oil pit,
    ribbed transformer bushings, busbars, and detailed switchgear kiosk with framed doors & HVAC).
    """
    mats, IDX = _get_power_mats()
    root = create_empty("power_substation_small_Root", location=parent_loc)

    W, D = 14.0, 10.0
    hw, hd = W * 0.5, D * 0.5

    # 1. Foundation_Base (concrete apron, recessed crushed-gravel oil containment pit, open picket security fence + barbed wire!)
    bm_f = bmesh.new()
    add_box(bm_f, (0, 0, -0.15), (W + 0.6, D + 0.6, 0.65), mat_idx=IDX["concrete"])
    # Crushed-gravel oil containment basin with raised concrete curb under transformer
    add_box(bm_f, (-1.8, 0.4, 0.21), (4.6, 3.8, 0.08), mat_idx=IDX["gravel"])
    for sx in (-4.15, 0.55):
        add_box(bm_f, (sx, 0.4, 0.28), (0.18, 3.98, 0.22), mat_idx=IDX["concrete"])
    for sy in (-1.55, 2.35):
        add_box(bm_f, (-1.8, sy, 0.28), (4.88, 0.18, 0.22), mat_idx=IDX["concrete"])
    # Raised equipment plinth under switchgear kiosk
    add_box(bm_f, (3.8, -1.2, 0.27), (3.8, 3.2, 0.24), mat_idx=IDX["concrete"])

    # Perimeter security fence: main posts + top/mid/bot rails + vertical steel pickets + 45° barbed-wire arms!
    fh = 2.35
    def _add_fence_run(p0, p1, is_gate=False):
        x0, y0 = p0
        x1, y1 = p1
        ln = math.hypot(x1 - x0, y1 - y0)
        mx, my = 0.5 * (x0 + x1), 0.5 * (y0 + y1)
        ang = math.atan2(y1 - y0, x1 - x0)
        # Top, mid, bottom horizontal rails
        for rz in (0.38, 1.35, 2.32):
            add_box(bm_f, (mx, my, rz), (ln, 0.05, 0.05), mat_idx=IDX["steel_galv"], rot_euler=(0, 0, ang))
        # Vertical steel pickets every 0.42m (open, see-through industrial security fence — zero solid slabs!)
        n_pickets = max(2, int(ln / 0.42))
        for k in range(1, n_pickets):
            t = k / n_pickets
            px, py = x0 + (x1 - x0) * t, y0 + (y1 - y0) * t
            add_cylinder(bm_f, (px, py, 1.35), 0.018, 0.018, 1.94, segments=6, mat_idx=IDX["steel_dark"])
        if is_gate:
            # Diagonal gate bracing & center latch post
            add_beam(bm_f, (x0 + 0.1, y0, 0.40), (x1 - 0.1, y1, 2.28), 0.04, mat_idx=IDX["steel_galv"])

    # Back (+Y), Left (-X), Right (+X), Front-Left, Front-Right runs + Open Double Security Gate!
    _add_fence_run((-hw, hd), (hw, hd))
    _add_fence_run((-hw, -hd), (-hw, hd))
    _add_fence_run((hw, -hd), (hw, hd))
    _add_fence_run((-hw, -hd), (-2.0, -hd))
    _add_fence_run((2.0, -hd), (hw, -hd))
    _add_fence_run((-1.95, -hd), (-0.06, -hd), is_gate=True)
    _add_fence_run((0.06, -hd), (1.95, -hd), is_gate=True)

    # Corner & intermediate main fence posts + 45° outward barbed-wire extension arms!
    post_pts = [
        (-hw, hd, 0, 1), (-3.5, hd, 0, 1), (0, hd, 0, 1), (3.5, hd, 0, 1), (hw, hd, 0, 1),
        (-hw, -hd, 0, -1), (-2.0, -hd, 0, -1), (2.0, -hd, 0, -1), (hw, -hd, 0, -1),
        (-hw, -1.7, -1, 0), (-hw, 1.7, -1, 0), (hw, -1.7, 1, 0), (hw, 1.7, 1, 0),
    ]
    for px, py, nx, ny in post_pts:
        add_cylinder(bm_f, (px, py, 0.18 + fh * 0.5), 0.055, 0.055, fh, segments=10, mat_idx=IDX["steel_galv"])
        # Angled barbed-wire outrigger arm
        add_beam(bm_f, (px, py, 2.48), (px + nx * 0.35, py + ny * 0.35, 2.84), 0.04, mat_idx=IDX["steel_galv"])

    # Framed High-Voltage warning signs mounted on front fence
    for sx in (-4.6, 4.6):
        add_box(bm_f, (sx, -hd - 0.05, 1.55), (0.76, 0.04, 0.56), mat_idx=IDX["steel_dark"])
        add_box(bm_f, (sx, -hd - 0.08, 1.55), (0.68, 0.02, 0.48), mat_idx=IDX["hazard_yellow"])
        add_box(bm_f, (sx, -hd - 0.10, 1.68), (0.56, 0.015, 0.13), mat_idx=IDX["safety_red"])
        add_box(bm_f, (sx, -hd - 0.10, 1.46), (0.44, 0.015, 0.06), mat_idx=IDX["steel_dark"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root)

    # 2. Frag_Transformer (Heavy oil-filled step-down power transformer with slim radiator fins, conservator tank + piping, RIBBED bushings!)
    bm_tr = bmesh.new()
    tx, ty = -1.8, 0.4
    add_box(bm_tr, (tx, ty, 1.50), (2.6, 1.80, 2.25), mat_idx=IDX["transformer"])
    add_box(bm_tr, (tx, ty, 2.66), (2.74, 1.92, 0.10), mat_idx=IDX["steel_dark"])
    # Slim stacked cooling radiator fin banks + top/bottom oil manifold pipes!
    for sy_s in (-1, 1):
        for rx in (-1.00, -0.75, -0.50, -0.25, 0.0, 0.25, 0.50, 0.75, 1.00):
            add_box(bm_tr, (tx + rx, ty + sy_s * 1.14, 1.50), (0.045, 0.48, 1.72), mat_idx=IDX["transformer"])
        for mz in (0.78, 2.22):
            add_cylinder(bm_tr, (tx, ty + sy_s * 1.02, mz), 0.065, 0.065, 2.25, segments=10,
                         mat_idx=IDX["steel_dark"], rot_euler=(0, math.pi * 0.5, 0))
    # Conservator expansion tank with Buchholz piping, end sight-glass & mounting saddles
    add_cylinder(bm_tr, (tx + 0.55, ty - 0.52, 3.42), 0.34, 0.34, 1.70, segments=16,
                 mat_idx=IDX["transformer"], rot_euler=(0, math.pi * 0.5, 0))
    add_cylinder(bm_tr, (tx + 1.42, ty - 0.52, 3.42), 0.14, 0.14, 0.04, segments=12,
                 mat_idx=IDX["chrome"], rot_euler=(0, math.pi * 0.5, 0))
    for lx in (0.10, 1.00):
        add_beam(bm_tr, (tx + lx, ty - 0.52, 2.70), (tx + lx, ty - 0.52, 3.12), 0.075, mat_idx=IDX["steel_dark"])
    add_beam(bm_tr, (tx - 0.10, ty - 0.20, 2.70), (tx + 0.25, ty - 0.52, 3.18), 0.065, mat_idx=IDX["steel_galv"])
    # 3 RIBBED porcelain HV bushings + 3 RIBBED LV bushings + overhead busbar conduit to switchgear kiosk!
    for k, bx in enumerate((-0.85, 0.0, 0.85)):
        add_insulator_string(bm_tr, (tx + bx, ty + 0.38, 2.70), length=1.28, n_discs=6,
                             ceramic_idx=IDX["ceramic_brown"], steel_idx=IDX["steel_galv"], upright=True)
        lv_top = add_insulator_string(bm_tr, (tx + bx, ty - 0.42, 2.70), length=0.62, n_discs=3,
                                      ceramic_idx=IDX["ceramic_brown"], steel_idx=IDX["steel_galv"], upright=True)
        # Busbar feeder cable linking transformer LV bushing to switchgear roof conduit!
        add_catenary_cable(bm_tr, lv_top, (2.25, -0.6 - k * 0.45, 2.95), sag=0.18, radius=0.024, steps=8, mat_idx=IDX["cable_dark"])
    finalize_mesh_obj("Frag_Transformer", bm_tr, mats, parent=root)

    # 3. Frag_Gantry (Trussed galvanized steel H-frame dead-end portal with ceramic insulators & jumper leads)
    bm_g = bmesh.new()
    gx_l, gx_r, gy_b = -5.0, 1.4, 3.2
    for gx in (gx_l, gx_r):
        add_box(bm_g, (gx, gy_b, 3.15), (0.30, 0.30, 6.0), mat_idx=IDX["steel_galv"])
        add_box(bm_g, (gx, gy_b, 0.22), (0.56, 0.56, 0.12), mat_idx=IDX["steel_dark"])
    add_box(bm_g, ((gx_l + gx_r) * 0.5, gy_b, 5.85), (gx_r - gx_l + 0.8, 0.34, 0.38), mat_idx=IDX["steel_galv"])
    for gx, sgn in [(gx_l, 1), (gx_r, -1)]:
        add_beam(bm_g, (gx, gy_b, 4.95), (gx + sgn * 0.95, gy_b, 5.75), 0.08, mat_idx=IDX["steel_galv"])
    for k, wx in enumerate((-3.8, -1.8, 0.2)):
        ins_b = add_insulator_string(bm_g, (wx, gy_b, 5.66), length=0.95, n_discs=5,
                                     ceramic_idx=IDX["ceramic_brown"], steel_idx=IDX["steel_galv"])
        add_catenary_cable(bm_g, ins_b, (tx + (k - 1) * 0.85, ty + 0.38, 3.98),
                           sag=0.22, radius=0.026, steps=10, mat_idx=IDX["cable_dark"])
        create_empty(f"Wire_In_Socket_{k}", (wx, gy_b + 0.3, 5.4), parent=root, size=0.6)
        create_empty(f"Wire_Out_Socket_{k}", (wx, gy_b - 0.3, 5.4), parent=root, size=0.6)
    finalize_mesh_obj("Frag_Gantry", bm_g, mats, parent=root)

    # 4. Frag_Switchgear (Detailed industrial switchgear kiosk: framed double doors, chrome handles, louvers, roof fascia & HVAC!)
    bm_sw = bmesh.new()
    sx, sy = 3.8, -1.2
    add_box(bm_sw, (sx, sy, 1.65), (3.2, 2.4, 2.52), mat_idx=IDX["gen_white_smooth"])
    # Stepped overhanging roof fascia + rooftop HVAC condenser unit!
    add_box(bm_sw, (sx, sy, 2.96), (3.48, 2.68, 0.14), mat_idx=IDX["steel_dark"])
    add_box(bm_sw, (sx, sy, 3.06), (3.36, 2.56, 0.06), mat_idx=IDX["steel_galv"])
    add_box(bm_sw, (sx + 0.65, sy + 0.35, 3.36), (1.05, 0.82, 0.56), mat_idx=IDX["steel_galv"])
    add_cylinder(bm_sw, (sx + 0.65, sy + 0.35, 3.66), 0.32, 0.32, 0.06, segments=14, mat_idx=IDX["steel_dark"])
    # Framed double industrial steel doors with chrome hinges, handles & louver vents
    add_box(bm_sw, (sx, sy - 1.21, 1.54), (2.22, 0.08, 2.08), mat_idx=IDX["steel_dark"])
    for dx in (-0.54, 0.54):
        add_box(bm_sw, (sx + dx, sy - 1.24, 1.54), (0.98, 0.06, 1.96), mat_idx=IDX["steel_galv"])
        # Slotted ventilation louver slats near door bottom
        for lz in (0.78, 0.88, 0.98, 1.08):
            add_box(bm_sw, (sx + dx, sy - 1.28, lz), (0.64, 0.03, 0.035), mat_idx=IDX["steel_dark"])
        # Chrome lever handle
        add_box(bm_sw, (sx + dx * 0.25, sy - 1.29, 1.52), (0.14, 0.06, 0.05), mat_idx=IDX["chrome"])
    # Side generator feed junction cabinet + vertical cable conduit risers!
    add_box(bm_sw, (sx + 1.66, sy, 1.38), (0.30, 1.05, 1.18), mat_idx=IDX["steel_galv"])
    add_box(bm_sw, (sx + 1.82, sy, 1.38), (0.04, 0.92, 1.04), mat_idx=IDX["steel_dark"])
    for cy in (-0.28, 0.0, 0.28):
        add_cylinder(bm_sw, (sx + 1.68, sy + cy, 0.62), 0.04, 0.04, 0.72, segments=8, mat_idx=IDX["steel_dark"])
    # Roof busbar weatherhead riser on -X side (receiving cables from transformer)
    add_box(bm_sw, (sx - 1.58, sy + 0.15, 2.95), (0.34, 1.35, 0.34), mat_idx=IDX["steel_dark"])
    create_empty("Gen_Feed_Socket", (sx + 1.85, sy, 1.25), parent=root, size=0.6)
    finalize_mesh_obj("Frag_Switchgear", bm_sw, mats, parent=root)

    bm_r = bmesh.new()
    build_rubble_mound(bm_r, 0, 0, 5.8, 4.2, 1.3, IDX["rubble"], seed=103)
    r_obj = finalize_mesh_obj("Rubble_Base", bm_r, mats, parent=root)
    r_obj.hide_viewport = True
    r_obj.hide_render = True
    for i, pos in enumerate([(-1.8, 0.4, 2.8), (3.8, -1.2, 2.5), (0, 2.0, 2.0)]):
        create_empty(f"Fire_Socket_{i}", pos, parent=root)
    create_empty("Smoke_Socket_0", (-1.8, 0.4, 4.2), parent=root)
    return root


def main():
    builders = [
        (build_power_tower_hv, os.path.join(OUT_DIR, "power_tower_hv.gltf")),
        (build_power_pole_dist, os.path.join(OUT_DIR, "power_pole_dist.gltf")),
        (build_power_line_span_40m, os.path.join(OUT_DIR, "power_line_span_40m.gltf")),
        (build_power_substation_small, os.path.join(OUT_DIR, "power_substation_small.gltf")),
    ]
    for fn, path in builders:
        clear_scene()
        root = fn()
        export_gltf(root, path)

    clear_scene()
    setup_studio_render(samples=48)
    build_power_tower_hv(parent_loc=(0, -20, 0))
    build_power_line_span_40m(parent_loc=(0, 0, 0))
    build_power_tower_hv(parent_loc=(0, 20, 0))
    build_power_pole_dist(parent_loc=(13, -6, 0))
    render_camera("Cam_Pwr1", (36, -34, 15.5), (2, 0, 13.0), lens=36.0,
                  out_png=os.path.join(ARTIFACT_DIR, "util_power_1_towers_lines.png"))

    clear_scene()
    setup_studio_render(samples=48)
    build_power_substation_small(parent_loc=(0, 0, 0))
    render_camera("Cam_Sub2", (13, -14, 7.5), (0, 0.5, 2.2), lens=44.0,
                  out_png=os.path.join(ARTIFACT_DIR, "util_power_2_substation_closeup.png"))


if __name__ == "__main__":
    main()
