"""Build Military Security Checkpoint Gate & Elevated Perimeter Watchtower (Pass 2 AAA polish):
- checkpoint_gate.gltf: Gate_Arm_Elev mounted forward of canopy (Y=-3.85m, canopy ends Y=-2.65m) so 0°..82° sweep
  is 100% collision-free; guardhouse cleanly offset from columns with visible door/steps/HVAC/hooded signals;
  clean wide chicane NJ barriers well clear of stop line; framed LED floodlight yokes.
- guard_tower.gltf: Exterior caged steel ladder with flared entry hoop, extended grab-rails, open deck handrail gate,
  visible cab access door, bolted pier baseplates, deck toe-kickboards, angled tinted-glass cab, roof Searchlight_Rot.
"""
import os
import sys
import math
import bpy
import bmesh

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from perimeter_common import (
    OUT_DIR, ARTIFACT_DIR, get_perimeter_materials, clear_scene,
    create_empty, add_box, add_cylinder, add_beam, finalize_mesh_obj,
    build_rubble_mound, export_gltf, setup_studio_render, render_camera
)


def _add_jersey_barrier(bm, center, length=2.8, rot_z=0.0, conc_idx=0, cap_idx=1, red_idx=11, white_idx=10, dark_idx=5):
    """Add an authentic sloped New Jersey precast concrete traffic barrier with slim bolted reflective delineators."""
    cx, cy, cz = center
    ca, sa = math.cos(rot_z), math.sin(rot_z)
    prof = [
        (-0.34, 0.0), (-0.32, 0.16), (-0.16, 0.42), (-0.10, 0.92),
        (0.10, 0.92), (0.16, 0.42), (0.32, 0.16), (0.34, 0.0),
    ]
    hl = length * 0.5
    r0, r1 = [], []
    for u, z in prof:
        x0, y0 = cx + (-hl * ca - u * sa), cy + (-hl * sa + u * ca)
        x1, y1 = cx + (hl * ca - u * sa), cy + (hl * sa + u * ca)
        r0.append(bm.verts.new((x0, y0, cz + z)))
        r1.append(bm.verts.new((x1, y1, cz + z)))
    for k in range(len(prof)):
        kn = (k + 1) % len(prof)
        try:
            f = bm.faces.new((r0[k], r1[k], r1[kn], r0[kn]))
            f.material_index = conc_idx if k != 3 else cap_idx
        except ValueError:
            pass
    for ring, rev in [(r0, True), (r1, False)]:
        try:
            f = bm.faces.new(tuple(reversed(ring)) if rev else tuple(ring))
            f.material_index = conc_idx
        except ValueError:
            pass
    # Slim vertical bolted reflector delineator tabs on top crest (not chunky Lego bricks!)
    for k in (-0.85, 0.0, 0.85):
        sx = cx + k * ca
        sy = cy + k * sa
        add_box(bm, (sx, sy, cz + 0.99), (0.14, 0.03, 0.14), mat_idx=dark_idx, rot_euler=(0, 0, rot_z))
        add_box(bm, (sx, sy, cz + 1.00), (0.10, 0.036, 0.10),
                mat_idx=(red_idx if k != 0.0 else white_idx), rot_euler=(0, 0, rot_z))


def build_checkpoint_gate(parent_loc=(0, 0, 0), arm_open_deg=0.0):
    """Build Road-Spanning Military Security Checkpoint Gate (20m modular road slot, collision-free Gate_Arm_Elev)."""
    md = get_perimeter_materials()
    mnames = [
        "concrete", "concrete_light", "asphalt", "steel_galv", "canopy",
        "steel_dark", "steel_olive", "chrome", "glass", "hazard_yellow",
        "paint_white", "safety_red", "light_glow", "rubble"
    ]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("checkpoint_gate_Root", location=parent_loc)

    # 1. Foundation_Base (20m asphalt roadbed Z=0.088m + wide concrete guardhouse/sidewalk islands)
    bm_f = bmesh.new()
    add_box(bm_f, (0.0, 0.0, -0.262), (6.82, 20.0, 0.70), mat_idx=IDX["asphalt"])
    add_box(bm_f, (-6.7, 0.0, -0.18), (6.58, 20.0, 0.72), mat_idx=IDX["concrete"])
    add_box(bm_f, (5.2, 0.0, -0.18), (3.58, 20.0, 0.72), mat_idx=IDX["concrete"])
    bm_f.faces.ensure_lookup_table()
    end_f = [f for f in bm_f.faces if abs(abs(f.calc_center_median().y) - 10.0) < 0.02 and abs(f.normal.y) > 0.9]
    if end_f:
        bmesh.ops.delete(bm_f, geom=end_f, context='FACES')
    # Stop lines cleanly outside chicane & barrier boom (Y = -5.2m & +5.2m) + yellow speed-bump strips
    for sy in (-5.2, 5.2):
        add_box(bm_f, (0.0, sy, 0.095), (6.4, 0.42, 0.012), mat_idx=IDX["paint_white"])
    for sy in (-2.0, 2.0):
        add_box(bm_f, (0.0, sy, 0.115), (6.2, 0.36, 0.052), mat_idx=IDX["hazard_yellow"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root, uv_scale=0.16)

    # 2. Frag_Guardhouse (Cleanly offset at X=-6.9m — 1.5m clear of canopy columns! Visible door, sliding window, slatted HVAC & hooded signals!)
    bm_gh = bmesh.new()
    gx, gy = -6.9, 0.0
    add_box(bm_gh, (gx, gy, 1.78), (3.4, 4.6, 3.20), mat_idx=IDX["concrete"])
    add_box(bm_gh, (gx, gy, 3.44), (3.76, 4.96, 0.18), mat_idx=IDX["concrete_light"])
    # Road-facing (+X) recessed ID-check sliding observation window with exterior sill shelf & sun visor!
    add_box(bm_gh, (gx + 1.72, gy, 2.24), (0.10, 3.4, 1.18), mat_idx=IDX["steel_dark"])
    add_box(bm_gh, (gx + 1.76, gy, 2.24), (0.04, 3.16, 0.96), mat_idx=IDX["glass"])
    add_box(bm_gh, (gx + 1.84, gy, 1.66), (0.28, 3.48, 0.08), mat_idx=IDX["steel_galv"])
    add_box(bm_gh, (gx + 1.88, gy, 2.86), (0.36, 3.52, 0.06), mat_idx=IDX["steel_olive"])
    for my in (-1.05, 0.0, 1.05):
        add_box(bm_gh, (gx + 1.78, gy + my, 2.24), (0.06, 0.07, 0.98), mat_idx=IDX["steel_dark"])
    # Front (-Y) visible steel security door with concrete entry step, frame, window slit & chrome handle!
    add_box(bm_gh, (gx - 0.65, gy - 2.32, 1.24), (1.06, 0.10, 2.12), mat_idx=IDX["steel_dark"])
    add_box(bm_gh, (gx - 0.65, gy - 2.36, 1.24), (0.92, 0.06, 1.98), mat_idx=IDX["steel_olive"])
    add_box(bm_gh, (gx - 0.65, gy - 2.40, 1.78), (0.48, 0.03, 0.42), mat_idx=IDX["glass"])
    add_box(bm_gh, (gx - 0.32, gy - 2.41, 1.20), (0.14, 0.06, 0.05), mat_idx=IDX["chrome"])
    add_box(bm_gh, (gx - 0.65, gy - 2.72, 0.24), (1.35, 0.72, 0.16), mat_idx=IDX["concrete_light"])
    # Front (-Y) observation window beside door
    add_box(bm_gh, (gx + 0.75, gy - 2.32, 2.24), (1.28, 0.10, 1.18), mat_idx=IDX["steel_dark"])
    add_box(bm_gh, (gx + 0.75, gy - 2.36, 2.24), (1.10, 0.04, 0.96), mat_idx=IDX["glass"])
    # Detailed rooftop HVAC condenser with mounting rails, slatted louver front & top fan shroud + whip antenna!
    add_box(bm_gh, (gx - 0.4, gy + 0.6, 3.84), (1.18, 0.92, 0.58), mat_idx=IDX["steel_galv"])
    add_cylinder(bm_gh, (gx - 0.4, gy + 0.6, 4.16), 0.34, 0.34, 0.06, segments=16, mat_idx=IDX["steel_dark"])
    for lz in (3.66, 3.76, 3.86, 3.96):
        add_box(bm_gh, (gx - 0.4, gy + 0.12, lz), (0.86, 0.04, 0.035), mat_idx=IDX["steel_dark"])
    add_cylinder(bm_gh, (gx - 1.2, gy - 1.6, 4.95), 0.024, 0.010, 2.8, segments=8, mat_idx=IDX["chrome"])

    # Motorized barrier boom pedestal cabinet mounted FORWARD of canopy at Y = -3.85m (100% open-air 0°..82° sweep!)
    add_box(bm_gh, (-3.75, -3.85, 0.72), (0.62, 0.62, 1.14), mat_idx=IDX["hazard_yellow"])
    add_box(bm_gh, (-3.75, -3.85, 1.32), (0.68, 0.68, 0.10), mat_idx=IDX["steel_dark"])
    add_box(bm_gh, (-3.75, -4.17, 0.72), (0.48, 0.04, 0.76), mat_idx=IDX["steel_galv"])
    # Receiver catch fork post on right side (X = +3.55, Y = -3.85)
    add_box(bm_gh, (3.55, -3.85, 0.68), (0.18, 0.18, 1.06), mat_idx=IDX["hazard_yellow"])
    add_box(bm_gh, (3.55, -3.85, 1.22), (0.24, 0.24, 0.08), mat_idx=IDX["steel_dark"])

    # Hooded red/green traffic control signal box mounted cleanly on front-left canopy column
    add_box(bm_gh, (-4.15, -2.62, 3.15), (0.36, 0.28, 0.78), mat_idx=IDX["steel_dark"])
    for sz, lmat in [(3.34, IDX["safety_red"]), (2.96, IDX["light_glow"])]:
        add_cylinder(bm_gh, (-4.15, -2.78, sz), 0.095, 0.095, 0.04, segments=14, mat_idx=lmat, rot_euler=(math.pi * 0.5, 0, 0))
        add_box(bm_gh, (-4.15, -2.86, sz + 0.09), (0.22, 0.18, 0.03), mat_idx=IDX["steel_dark"])
    finalize_mesh_obj("Frag_Guardhouse", bm_gh, mats, parent=root, uv_scale=0.22)

    # 3. Frag_Canopy (Cantilevered corrugated metal roof spanning road at Y=-2.55..+2.55, framed chevron fascia & LED floodlight yokes!)
    bm_c = bmesh.new()
    can_z = 5.20
    for cx in (-4.15, 4.15):
        for cy in (-2.05, 2.05):
            add_box(bm_c, (cx, cy, 0.18 + can_z * 0.5), (0.36, 0.36, can_z), mat_idx=IDX["steel_dark"])
            add_box(bm_c, (cx, cy, 0.22), (0.64, 0.64, 0.08), mat_idx=IDX["steel_dark"])
            add_box(bm_c, (cx, cy, 0.68), (0.56, 0.56, 0.96), mat_idx=IDX["hazard_yellow"])
            add_box(bm_c, (cx, cy, 0.92), (0.58, 0.58, 0.18), mat_idx=IDX["steel_dark"])
    # Canopy roof slab (Y in -2.65..+2.65m — leaves 1.20m clear air ahead of Y=-3.85m barrier boom!)
    add_box(bm_c, (0.0, 0.0, can_z + 0.34), (11.6, 5.3, 0.22), mat_idx=IDX["canopy"])
    add_box(bm_c, (0.0, 0.0, can_z + 0.18), (11.8, 5.4, 0.48), mat_idx=IDX["steel_olive"])
    # Framed red/white safety chevron fascia board on approach (-Y) & exit (+Y)
    for sy_f in (-1, 1):
        add_box(bm_c, (0.0, sy_f * 2.72, can_z + 0.18), (7.6, 0.06, 0.38), mat_idx=IDX["steel_dark"])
        for k in range(11):
            c_idx = IDX["safety_red"] if k % 2 == 0 else IDX["paint_white"]
            add_box(bm_c, (-3.25 + k * 0.65, sy_f * 2.76, can_z + 0.18), (0.58, 0.03, 0.28), mat_idx=c_idx)
    # 4 Detailed overhead LED floodlights on angled yoke brackets + Light_Socket_0..3!
    for i, (lx, ly) in enumerate([(-2.2, -2.55), (2.2, -2.55), (-2.2, 2.55), (2.2, 2.55)]):
        add_box(bm_c, (lx, ly, can_z - 0.08), (0.14, 0.14, 0.20), mat_idx=IDX["steel_galv"])
        add_box(bm_c, (lx, ly, can_z - 0.22), (0.58, 0.28, 0.16), mat_idx=IDX["steel_dark"])
        add_box(bm_c, (lx, ly, can_z - 0.31), (0.48, 0.20, 0.03), mat_idx=IDX["light_glow"])
        create_empty(f"Light_Socket_{i}", (lx, ly, can_z - 0.36), parent=root, size=0.5)
    finalize_mesh_obj("Frag_Canopy", bm_c, mats, parent=root, uv_scale=0.18)

    # 4. Gate_Arm_Elev (0-1 pivot rig at Y=-3.85m, Z=1.08m — 100% collision-free 0°..82° vertical open sweep!)
    pivot = create_empty("Gate_Arm_Elev", (-3.75, -3.85, 1.08), parent=root, size=0.8)
    pivot.rotation_euler = (0.0, -math.radians(arm_open_deg), 0.0)
    bm_arm = bmesh.new()
    # Visible bolted side pivot hub plate + steel shaft + weighted counterweight box (-X side!)
    add_cylinder(bm_arm, (0.0, -0.34, 0.0), 0.18, 0.18, 0.12, segments=16, mat_idx=IDX["steel_dark"], rot_euler=(math.pi * 0.5, 0, 0))
    add_cylinder(bm_arm, (0.0, -0.42, 0.0), 0.08, 0.08, 0.10, segments=12, mat_idx=IDX["chrome"], rot_euler=(math.pi * 0.5, 0, 0))
    add_box(bm_arm, (-0.52, -0.36, 0.0), (0.95, 0.10, 0.14), mat_idx=IDX["steel_dark"])
    add_box(bm_arm, (-0.88, -0.36, 0.0), (0.28, 0.24, 0.34), mat_idx=IDX["hazard_yellow"])
    # 7.3m red/white striped aluminum barrier arm (clean slim arm with LED warning strip — zero non-folding fence!)
    n_seg = 12
    seg_l = 7.3 / n_seg
    for k in range(n_seg):
        c_idx = IDX["safety_red"] if k % 2 == 0 else IDX["paint_white"]
        add_box(bm_arm, (0.12 + (k + 0.5) * seg_l, -0.36, 0.0), (seg_l + 0.004, 0.07, 0.13), mat_idx=c_idx)
    finalize_mesh_obj("Gate_Boom_Mesh", bm_arm, mats, parent=pivot)

    # 5. Frag_Barriers (Cleanly aligned wide-lane staggered NJ barriers well behind stop line at Y=-5.2m!)
    bm_b = bmesh.new()
    _add_jersey_barrier(bm_b, (-2.15, -8.8, 0.088), length=2.4, rot_z=0.06,
                        conc_idx=IDX["concrete"], cap_idx=IDX["concrete_light"],
                        red_idx=IDX["safety_red"], white_idx=IDX["paint_white"], dark_idx=IDX["steel_dark"])
    _add_jersey_barrier(bm_b, (2.15, -6.8, 0.088), length=2.4, rot_z=-0.06,
                        conc_idx=IDX["concrete"], cap_idx=IDX["concrete_light"],
                        red_idx=IDX["safety_red"], white_idx=IDX["paint_white"], dark_idx=IDX["steel_dark"])
    _add_jersey_barrier(bm_b, (2.15, 7.8, 0.088), length=2.4, rot_z=0.06,
                        conc_idx=IDX["concrete"], cap_idx=IDX["concrete_light"],
                        red_idx=IDX["safety_red"], white_idx=IDX["paint_white"], dark_idx=IDX["steel_dark"])
    finalize_mesh_obj("Frag_Barriers", bm_b, mats, parent=root)

    bm_r = bmesh.new()
    build_rubble_mound(bm_r, -3.5, 0, 5.5, 4.5, 1.3, IDX["rubble"], seed=302)
    r_obj = finalize_mesh_obj("Rubble_Base", bm_r, mats, parent=root)
    r_obj.hide_viewport = True
    r_obj.hide_render = True
    create_empty("Fire_Socket_0", (-6.9, 0, 2.5), parent=root)
    create_empty("Fire_Socket_1", (0.0, 0, 4.8), parent=root)
    create_empty("Smoke_Socket_0", (-5.5, 0, 4.5), parent=root)
    return root


def build_guard_tower(parent_loc=(0, 0, 0), searchlight_yaw_deg=0.0):
    """Build 9.4m Elevated Perimeter Watchtower (Pass 2 AAA: exterior caged ladder with flared entry hoop,
    extended grab-rails, open handrail gate, visible cab door, bolted footings & roof Searchlight_Rot!).
    """
    md = get_perimeter_materials()
    mnames = [
        "concrete", "concrete_light", "steel_galv", "steel_dark", "steel_olive",
        "canopy", "chrome", "glass", "hazard_yellow", "light_glow", "rubble"
    ]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("guard_tower_Root", location=parent_loc)

    # 1. Foundation_Base (textured concrete pad + 4 uniform bolted concrete pier footings)
    bm_f = bmesh.new()
    add_box(bm_f, (0, 0, -0.18), (5.4, 5.4, 0.56), mat_idx=IDX["concrete"])
    leg_hw = 1.95
    for sx in (-1, 1):
        for sy in (-1, 1):
            fx, fy = sx * leg_hw, sy * leg_hw
            add_box(bm_f, (fx, fy, 0.34), (0.68, 0.68, 0.52), mat_idx=IDX["concrete"])
            add_box(bm_f, (fx, fy, 0.63), (0.44, 0.44, 0.08), mat_idx=IDX["steel_dark"])
            for bx in (-0.15, 0.15):
                for by in (-0.15, 0.15):
                    add_cylinder(bm_f, (fx + bx, fy + by, 0.69), 0.025, 0.025, 0.08, segments=8, mat_idx=IDX["chrome"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root)

    # 2. Frag_Tower_Legs (X-braced steel lattice frame + EXTERIOR caged steel ladder with flared entry hoop & extended grab rails!)
    bm_lg = bmesh.new()
    deck_z = 6.20
    top_hw = 1.55
    tiers = [(0.65, leg_hw), (2.50, 1.82), (4.35, 1.68), (deck_z, top_hw)]
    for t in range(len(tiers) - 1):
        z0, w0 = tiers[t]
        z1, w1 = tiers[t + 1]
        c0 = [(-w0, -w0, z0), (w0, -w0, z0), (w0, w0, z0), (-w0, w0, z0)]
        c1 = [(-w1, -w1, z1), (w1, -w1, z1), (w1, w1, z1), (-w1, w1, z1)]
        for k in range(4):
            add_beam(bm_lg, c0[k], c1[k], 0.16, mat_idx=IDX["steel_galv"])
        for k in range(4):
            kn = (k + 1) % 4
            add_beam(bm_lg, c1[k], c1[kn], 0.11, mat_idx=IDX["steel_galv"])
            add_beam(bm_lg, c0[k], c1[kn], 0.075, mat_idx=IDX["steel_galv"])
            add_beam(bm_lg, c0[kn], c1[k], 0.075, mat_idx=IDX["steel_galv"])

    # EXTERIOR caged vertical steel access ladder mounted on +X side (X = +2.34m, 100% clear of X-braces!)
    # Runs from ground Z=0.10m straight up to deck edge AND extends 1.05m grab rails above deck!
    lx = 2.34
    for ly in (-0.25, 0.25):
        add_cylinder(bm_lg, (lx, ly, 3.72), 0.026, 0.026, 7.25, segments=10, mat_idx=IDX["steel_dark"])
        # Horizontal stand-off anchor brackets tying ladder cleanly into tower structure
        for bz in (2.50, 4.35, 6.20):
            add_box(bm_lg, (lx - 0.30, ly, bz), (0.62, 0.05, 0.06), mat_idx=IDX["steel_galv"])
    for k in range(20):
        add_cylinder(bm_lg, (lx, 0.0, 0.38 + k * 0.31), 0.016, 0.016, 0.50, segments=8,
                     mat_idx=IDX["chrome"], rot_euler=(math.pi * 0.5, 0, 0))
    # Safety cage hoops (flared entry hoop at Z=2.35m -> uniform hoops up to Z=6.20m) + 3 vertical bars!
    cage_cx = lx + 0.38
    for hz, cr in [(2.35, 0.48), (3.10, 0.38), (3.85, 0.38), (4.60, 0.38), (5.35, 0.38), (6.10, 0.38)]:
        for seg in range(10):
            a0 = -math.pi * 0.55 + math.pi * 1.1 * (seg / 10.0)
            a1 = -math.pi * 0.55 + math.pi * 1.1 * ((seg + 1) / 10.0)
            p0 = (cage_cx + math.cos(a0) * cr, math.sin(a0) * cr, hz)
            p1 = (cage_cx + math.cos(a1) * cr, math.sin(a1) * cr, hz)
            add_beam(bm_lg, p0, p1, 0.024, mat_idx=IDX["steel_galv"])
    for ang_v in (-0.30 * math.pi, 0.0, 0.30 * math.pi):
        vx0, vy0 = cage_cx + math.cos(ang_v) * 0.48, math.sin(ang_v) * 0.48
        vx1, vy1 = cage_cx + math.cos(ang_v) * 0.38, math.sin(ang_v) * 0.38
        add_beam(bm_lg, (vx0, vy0, 2.35), (vx1, vy1, 3.10), 0.022, mat_idx=IDX["steel_galv"])
        add_beam(bm_lg, (vx1, vy1, 3.10), (vx1, vy1, 6.10), 0.022, mat_idx=IDX["steel_galv"])
    finalize_mesh_obj("Frag_Tower_Legs", bm_lg, mats, parent=root)

    # 3. Frag_Watch_Cab (Cantilevered deck with toe-kickboards, open ladder handrail gate, visible cab door, angled glass cab & roof!)
    bm_cab = bmesh.new()
    dw = 4.55
    hdw = dw * 0.5
    add_box(bm_cab, (0, 0, deck_z + 0.10), (dw, dw, 0.22), mat_idx=IDX["steel_dark"])
    # Toe-kickboards around deck rim + knee-braces with gusset plates
    for sx in (-1, 1):
        for sy in (-1, 1):
            add_beam(bm_cab, (sx * top_hw, sy * top_hw, deck_z - 0.85), (sx * (hdw - 0.14), sy * (hdw - 0.14), deck_z), 0.085, mat_idx=IDX["steel_galv"])
    rh = 1.10
    # Handrail bars on -Y, +Y, -X sides + split +X side leaving clear 0.90m ladder entry gate!
    for rz in (deck_z + 0.26, deck_z + 0.72, deck_z + 0.20 + rh):
        add_box(bm_cab, (0, -hdw + 0.04, rz), (dw, 0.045, 0.045), mat_idx=IDX["steel_galv"])
        add_box(bm_cab, (0, hdw - 0.04, rz), (dw, 0.045, 0.045), mat_idx=IDX["steel_galv"])
        add_box(bm_cab, (-hdw + 0.04, 0, rz), (0.045, dw, 0.045), mat_idx=IDX["steel_galv"])
        add_box(bm_cab, (hdw - 0.04, -1.36, rz), (0.045, 1.82, 0.045), mat_idx=IDX["steel_galv"])
        add_box(bm_cab, (hdw - 0.04, 1.36, rz), (0.045, 1.82, 0.045), mat_idx=IDX["steel_galv"])
    # Toe-kickboard plates along bottom of handrail
    add_box(bm_cab, (0, -hdw + 0.04, deck_z + 0.27), (dw, 0.03, 0.14), mat_idx=IDX["hazard_yellow"])
    add_box(bm_cab, (0, hdw - 0.04, deck_z + 0.27), (dw, 0.03, 0.14), mat_idx=IDX["hazard_yellow"])
    add_box(bm_cab, (-hdw + 0.04, 0, deck_z + 0.27), (0.03, dw, 0.14), mat_idx=IDX["hazard_yellow"])
    # Stanchion posts
    for px in (-hdw + 0.04, 0.0, hdw - 0.04):
        for py in (-hdw + 0.04, hdw - 0.04):
            add_cylinder(bm_cab, (px, py, deck_z + 0.20 + rh * 0.5), 0.028, 0.028, rh, segments=8, mat_idx=IDX["steel_galv"])
    add_cylinder(bm_cab, (-hdw + 0.04, 0.0, deck_z + 0.20 + rh * 0.5), 0.028, 0.028, rh, segments=8, mat_idx=IDX["steel_galv"])
    for py in (-0.46, 0.46):
        add_cylinder(bm_cab, (hdw - 0.04, py, deck_z + 0.20 + rh * 0.5), 0.028, 0.028, rh, segments=8, mat_idx=IDX["steel_galv"])

    # Armored concrete ballistic lower apron + VISIBLE STEEL CAB ACCESS DOOR on +X face (next to ladder landing!)
    add_box(bm_cab, (0, 0, deck_z + 0.72), (2.95, 2.95, 1.04), mat_idx=IDX["concrete"])
    add_box(bm_cab, (1.49, 0.0, deck_z + 1.16), (0.08, 0.92, 1.92), mat_idx=IDX["steel_dark"])
    add_box(bm_cab, (1.52, 0.0, deck_z + 1.16), (0.05, 0.80, 1.80), mat_idx=IDX["steel_olive"])
    add_box(bm_cab, (1.55, 0.0, deck_z + 1.62), (0.03, 0.44, 0.42), mat_idx=IDX["glass"])
    add_box(bm_cab, (1.56, -0.28, deck_z + 1.12), (0.05, 0.12, 0.04), mat_idx=IDX["chrome"])

    # Outward-canted 360-degree tinted glass observation cab + mullions
    add_cylinder(bm_cab, (0, 0, deck_z + 1.86), 2.08, 2.30, 1.24, segments=4, mat_idx=IDX["glass"], rot_euler=(0, 0, math.pi * 0.25))
    for sx in (-1, 1):
        for sy in (-1, 1):
            add_beam(bm_cab, (sx * 1.48, sy * 1.48, deck_z + 1.22), (sx * 1.64, sy * 1.64, deck_z + 2.50), 0.11, mat_idx=IDX["steel_dark"])
    for sgn in (-1, 1):
        add_beam(bm_cab, (0.0, sgn * 1.48, deck_z + 1.22), (0.0, sgn * 1.64, deck_z + 2.50), 0.06, mat_idx=IDX["steel_dark"])
        add_beam(bm_cab, (sgn * 1.48, 0.0, deck_z + 1.22), (sgn * 1.64, 0.0, deck_z + 2.50), 0.06, mat_idx=IDX["steel_dark"])
    # Deep overhanging pitched corrugated roof crown + whip comms antennas
    add_box(bm_cab, (0, 0, deck_z + 2.56), (4.05, 4.05, 0.20), mat_idx=IDX["steel_olive"])
    add_cylinder(bm_cab, (0, 0, deck_z + 2.86), 2.82, 0.45, 0.42, segments=4, mat_idx=IDX["canopy"], rot_euler=(0, 0, math.pi * 0.25))
    for ax, ay in [(-1.45, 1.45), (1.45, 1.45)]:
        add_cylinder(bm_cab, (ax, ay, deck_z + 3.85), 0.022, 0.010, 2.2, segments=8, mat_idx=IDX["chrome"])
    finalize_mesh_obj("Frag_Watch_Cab", bm_cab, mats, parent=root)

    # 4. Searchlight_Rot (0-1 yaw pivot rig on rooftop rotating searchlight!)
    sl_pivot = create_empty("Searchlight_Rot", (0.0, 0.0, deck_z + 3.08), parent=root, size=0.8)
    sl_pivot.rotation_euler = (0.0, 0.0, math.radians(searchlight_yaw_deg))
    bm_sl = bmesh.new()
    add_cylinder(bm_sl, (0, 0, 0.16), 0.24, 0.18, 0.32, segments=16, mat_idx=IDX["steel_dark"])
    add_box(bm_sl, (0, 0, 0.34), (0.62, 0.10, 0.08), mat_idx=IDX["steel_dark"])
    for sx in (-0.28, 0.28):
        add_box(bm_sl, (sx, 0, 0.58), (0.07, 0.10, 0.44), mat_idx=IDX["steel_dark"])
    add_cylinder(bm_sl, (0, -0.05, 0.72), 0.26, 0.21, 0.56, segments=20,
                 mat_idx=IDX["steel_olive"], rot_euler=(math.pi * 0.5 + 0.18, 0, 0))
    add_cylinder(bm_sl, (0, -0.34, 0.67), 0.23, 0.23, 0.05, segments=20,
                 mat_idx=IDX["light_glow"], rot_euler=(math.pi * 0.5 + 0.18, 0, 0))
    create_empty("Searchlight_Beam_Socket", (0, -0.40, 0.66), parent=sl_pivot, size=0.5)
    finalize_mesh_obj("Searchlight_Head", bm_sl, mats, parent=sl_pivot)

    bm_r = bmesh.new()
    build_rubble_mound(bm_r, 0, 0, 2.8, 2.8, 1.2, IDX["rubble"], seed=303)
    r_obj = finalize_mesh_obj("Rubble_Base", bm_r, mats, parent=root)
    r_obj.hide_viewport = True
    r_obj.hide_render = True
    create_empty("Fire_Socket_0", (0, 0, 6.8), parent=root)
    create_empty("Fire_Socket_1", (0, 0, 2.2), parent=root)
    create_empty("Smoke_Socket_0", (0, 0, 8.5), parent=root)
    return root


def main():
    clear_scene()
    root = build_checkpoint_gate(arm_open_deg=0.0)
    export_gltf(root, os.path.join(OUT_DIR, "checkpoint_gate.gltf"))

    clear_scene()
    root = build_guard_tower(searchlight_yaw_deg=0.0)
    export_gltf(root, os.path.join(OUT_DIR, "guard_tower.gltf"))

    # Render Checkpoint Gate with boom raised to 55° in open air ahead of canopy!
    clear_scene()
    setup_studio_render(samples=48)
    build_checkpoint_gate(parent_loc=(0, 0, 0), arm_open_deg=55.0)
    render_camera("Cam_Gate", (15.5, -18.5, 7.2), (-1.2, -0.5, 2.5), lens=38.0,
                  out_png=os.path.join(ARTIFACT_DIR, "perim_2_checkpoint_gate.png"))

    # Render Guard Tower showing ENTIRE 9.4m height (bolted footings + exterior caged ladder + cab door + roof Searchlight_Rot!)
    clear_scene()
    setup_studio_render(samples=48)
    build_guard_tower(parent_loc=(0, 0, 0), searchlight_yaw_deg=-25.0)
    render_camera("Cam_Tower", (15.5, -16.5, 7.8), (0.2, 0.0, 4.9), lens=38.0,
                  out_png=os.path.join(ARTIFACT_DIR, "perim_3_guard_tower.png"))


if __name__ == "__main__":
    main()
