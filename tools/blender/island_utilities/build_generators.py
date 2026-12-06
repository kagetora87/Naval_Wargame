"""Build AAA Diesel Generators (Pass 2 AAA polish matching ref2 & ref3):
- diesel_generator_large.gltf (40ft containerized industrial diesel generator on tandem-axle semi-trailer:
  smooth 32-seg dual tires with dished rims & lug nuts, braced A-frame landing gear + crank, mudflaps,
  brushed spec plate, recessed louver bank, ISO corner castings, rooftop muffler cradles & rain-caps)
- diesel_generator_mobile.gltf (compact towable tactical diesel generator: smooth 32-seg tires with 5-spoke
  dished white rims & lug nuts, clean non-clipping fender, tubular pintle hitch, clamped jockey jack + crank,
  recessed 6-outlet CEE/IEC panel, recessed windowed digital controller, guarded E-stop, slotted louver vents,
  and 4 outrigger jacks with chrome inner shafts & hand-crank handles)
"""
import os
import sys
import math
import bpy
import bmesh

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from utilities_common import (
    REPO_ROOT, ARTIFACT_DIR, get_utilities_materials, clear_scene,
    create_empty, add_box, add_cylinder, add_beam, finalize_mesh_obj,
    build_rubble_mound, export_gltf, setup_studio_render, render_camera
)

OUT_DIR = os.path.join(REPO_ROOT, "assets", "buildings", "power")


def _get_gen_mats():
    md = get_utilities_materials()
    mnames = [
        "gen_corrug", "gen_white_smooth", "steel_black", "steel_dark", "steel_galv",
        "chrome", "rubber", "safety_red", "hazard_yellow", "logo_blue", "screen_glow", "concrete", "rubble"
    ]
    return [md[k] for k in mnames], {k: i for i, k in enumerate(mnames)}


def add_detailed_wheel(bm, center, radius=0.52, width=0.28, tire_idx=6, rim_idx=4, hub_idx=3, bolt_idx=5, side_sign=1):
    """Add a smooth 32-segment AAA trailer wheel with deep dished rim, 6 lug nuts & center axle hub."""
    x, y, z = center
    rot = (math.pi * 0.5, 0, 0)
    # Smooth high-res rubber tire + sidewall bevel rings
    add_cylinder(bm, (x, y, z), radius, radius, width, segments=32, mat_idx=tire_idx, rot_euler=rot)
    add_cylinder(bm, (x, y, z), radius * 0.92, radius * 0.92, width + 0.025, segments=32, mat_idx=tire_idx, rot_euler=rot)
    # Deep dished steel rim lip + recessed rim face
    add_cylinder(bm, (x, y, z), radius * 0.58, radius * 0.58, width + 0.032, segments=24, mat_idx=rim_idx, rot_euler=rot)
    add_cylinder(bm, (x, y + side_sign * 0.015, z), radius * 0.44, radius * 0.44, width + 0.012, segments=20, mat_idx=hub_idx, rot_euler=rot)
    # Center axle hub cap
    add_cylinder(bm, (x, y + side_sign * 0.022, z), radius * 0.19, radius * 0.16, width + 0.055, segments=16, mat_idx=hub_idx, rot_euler=rot)
    # 6 chrome lug nuts around bolt circle
    r_bc = radius * 0.30
    for k in range(6):
        ang = k * (math.pi / 3.0)
        add_cylinder(bm, (x + math.cos(ang) * r_bc, y + side_sign * (width * 0.5 + 0.022), z + math.sin(ang) * r_bc),
                     radius * 0.045, radius * 0.045, 0.03, segments=8, mat_idx=bolt_idx, rot_euler=rot)


def build_diesel_generator_large(parent_loc=(0, 0, 0)):
    """Build Large 40ft Containerized Industrial Diesel Generator on Tandem-Axle Semi-Trailer (ref2!)."""
    mats, IDX = _get_gen_mats()
    root = create_empty("diesel_generator_large_Root", location=parent_loc)

    bm_f = bmesh.new()
    add_box(bm_f, (0.0, 0.0, -0.06), (13.0, 3.4, 0.14), mat_idx=IDX["concrete"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root)

    # 2. Frag_Chassis (Heavy black steel I-beam flatbed, braced A-frame landing gear + crank, gooseneck kingpin, 32-seg dual tires, mudflaps)
    bm_ch = bmesh.new()
    add_box(bm_ch, (0.0, 0.0, 1.18), (12.2, 2.48, 0.24), mat_idx=IDX["steel_black"])
    # Gooseneck front fifth-wheel kingpin plate & electrical glad-hand sockets (X = -5.2m)
    add_box(bm_ch, (-4.9, 0.0, 1.03), (1.8, 1.85, 0.08), mat_idx=IDX["steel_dark"])
    add_cylinder(bm_ch, (-5.1, 0.0, 0.92), 0.07, 0.05, 0.18, segments=12, mat_idx=IDX["chrome"])
    # Under-frame spine I-beam rails
    for sy in (-0.58, 0.58):
        add_box(bm_ch, (1.8, sy, 0.88), (7.6, 0.16, 0.36), mat_idx=IDX["steel_black"])
    # Braced A-frame landing gear legs with sand-shoes, diagonal strut braces & side crank handle (ref2!)
    for sy in (-0.82, 0.82):
        add_box(bm_ch, (-1.6, sy, 0.56), (0.18, 0.18, 1.06), mat_idx=IDX["steel_black"])
        add_box(bm_ch, (-1.6, sy, 0.04), (0.42, 0.38, 0.08), mat_idx=IDX["steel_dark"])
        add_beam(bm_ch, (-1.6, sy, 0.34), (-0.75, sy, 1.06), 0.075, mat_idx=IDX["steel_black"])
        add_beam(bm_ch, (-1.6, sy, 0.34), (-2.35, sy, 1.06), 0.075, mat_idx=IDX["steel_black"])
    add_beam(bm_ch, (-1.6, -0.82, 0.85), (-1.6, 0.82, 0.30), 0.07, mat_idx=IDX["steel_black"])
    add_beam(bm_ch, (-1.6, 0.82, 0.85), (-1.6, -0.82, 0.30), 0.07, mat_idx=IDX["steel_black"])
    # Landing gear crank handle on -Y side
    add_cylinder(bm_ch, (-1.6, -1.04, 0.78), 0.025, 0.025, 0.28, segments=8, mat_idx=IDX["chrome"], rot_euler=(math.pi * 0.5, 0, 0))
    add_box(bm_ch, (-1.6, -1.16, 0.64), (0.04, 0.04, 0.30), mat_idx=IDX["chrome"])
    # Tandem rear dual-wheel bogie axles (smooth 32-seg tires + dished rims + lug nuts + rear mudflaps!)
    for ax in (3.25, 4.65):
        add_cylinder(bm_ch, (ax, 0.0, 0.52), 0.09, 0.09, 2.15, segments=12,
                     mat_idx=IDX["steel_dark"], rot_euler=(math.pi * 0.5, 0, 0))
        for sy, sgn in [(-1.04, -1), (-0.72, -1), (0.72, 1), (1.04, 1)]:
            add_detailed_wheel(bm_ch, (ax, sy, 0.52), radius=0.52, width=0.25,
                               tire_idx=IDX["rubber"], rim_idx=IDX["steel_galv"], hub_idx=IDX["steel_dark"],
                               bolt_idx=IDX["chrome"], side_sign=sgn)
    # Rear black rubber mudflaps & DOT bumper bar behind rear wheels
    for sy in (-0.88, 0.88):
        add_box(bm_ch, (5.42, sy, 0.54), (0.04, 0.64, 0.72), mat_idx=IDX["rubber"])
    add_box(bm_ch, (5.92, 0.0, 0.66), (0.14, 2.38, 0.14), mat_idx=IDX["steel_black"])
    # Red/white DOT reflective tape along trailer rail
    for k in range(12):
        rx = -1.2 + k * 0.60
        c_idx = IDX["safety_red"] if k % 2 == 0 else IDX["gen_white_smooth"]
        for sy in (-1.25, 1.25):
            add_box(bm_ch, (rx, sy, 1.05), (0.52, 0.02, 0.08), mat_idx=c_idx)
    finalize_mesh_obj("Frag_Chassis", bm_ch, mats, parent=root)

    # 3. Frag_Generator_Body (40ft corrugated ISO container, ISO corner castings, recessed louver bank, spec plate, doors & cradled mufflers!)
    bm_b = bmesh.new()
    add_box(bm_b, (0.0, 0.0, 2.64), (12.1, 2.44, 2.68), mat_idx=IDX["gen_corrug"])
    # Heavy ISO corner castings & top/bottom structural rails
    for sx in (-5.98, 5.98):
        for sy in (-1.16, 1.16):
            add_box(bm_b, (sx, sy, 2.64), (0.22, 0.22, 2.74), mat_idx=IDX["gen_white_smooth"])
            for cz in (1.36, 3.92):
                add_box(bm_b, (sx, sy, cz), (0.28, 0.28, 0.22), mat_idx=IDX["steel_galv"])
    add_box(bm_b, (0.0, 0.0, 3.99), (12.22, 2.50, 0.10), mat_idx=IDX["gen_white_smooth"])

    for sy_s in (-1, 1):
        yf = sy_s * 1.23
        # Massive recessed horizontal radiator intake louver bank
        add_box(bm_b, (-0.15, yf - sy_s * 0.02, 2.86), (2.45, 0.08, 1.72), mat_idx=IDX["steel_black"])
        add_box(bm_b, (-0.15, yf + sy_s * 0.02, 3.74), (2.58, 0.09, 0.08), mat_idx=IDX["gen_white_smooth"])
        add_box(bm_b, (-0.15, yf + sy_s * 0.02, 1.98), (2.58, 0.09, 0.08), mat_idx=IDX["gen_white_smooth"])
        for sx_f in (-1.40, 1.10):
            add_box(bm_b, (sx_f, yf + sy_s * 0.02, 2.86), (0.08, 0.09, 1.80), mat_idx=IDX["gen_white_smooth"])
        for k in range(11):
            lz = 2.08 + k * 0.152
            add_box(bm_b, (-0.15, yf + sy_s * 0.03, lz), (2.38, 0.12, 0.045),
                    mat_idx=IDX["steel_galv"], rot_euler=(sy_s * 0.42, 0, 0))
        # Lower breaker/cable connection hatch with hazard warning plaque
        add_box(bm_b, (-0.15, yf + sy_s * 0.03, 1.62), (1.35, 0.08, 0.46), mat_idx=IDX["gen_white_smooth"])
        add_box(bm_b, (-0.15, yf + sy_s * 0.08, 1.62), (0.20, 0.03, 0.16), mat_idx=IDX["hazard_yellow"])
        # Framed acoustic personnel service door with chrome hinges, cam handle & hazard kick-plate
        add_box(bm_b, (2.85, yf + sy_s * 0.015, 2.52), (1.14, 0.06, 2.16), mat_idx=IDX["steel_galv"])
        add_box(bm_b, (2.85, yf + sy_s * 0.035, 2.52), (1.02, 0.06, 2.04), mat_idx=IDX["gen_white_smooth"])
        add_box(bm_b, (2.85, yf + sy_s * 0.075, 1.54), (0.88, 0.02, 0.08), mat_idx=IDX["hazard_yellow"])
        for hz in (1.85, 2.52, 3.18):
            add_box(bm_b, (2.38, yf + sy_s * 0.08, hz), (0.12, 0.06, 0.09), mat_idx=IDX["chrome"])
        add_box(bm_b, (3.24, yf + sy_s * 0.09, 2.48), (0.20, 0.08, 0.07), mat_idx=IDX["chrome"])
        # Clean brushed-steel industrial equipment spec/vent panel (replacing placeholder blue square!)
        add_box(bm_b, (-3.35, yf + sy_s * 0.025, 2.98), (2.15, 0.06, 1.32), mat_idx=IDX["steel_galv"])
        add_box(bm_b, (-3.35, yf + sy_s * 0.055, 2.98), (1.98, 0.03, 1.16), mat_idx=IDX["gen_white_smooth"])
        for k in range(5):
            add_box(bm_b, (-3.35, yf + sy_s * 0.075, 2.60 + k * 0.19), (1.76, 0.025, 0.045), mat_idx=IDX["steel_dark"])

    # Twin rooftop cylindrical exhaust silencers with steel mounting cradles, heat shields & angled rain-caps!
    for ey in (-0.48, 0.48):
        add_cylinder(bm_b, (-3.1, ey, 4.34), 0.24, 0.24, 2.45, segments=16,
                     mat_idx=IDX["steel_dark"], rot_euler=(0, math.pi * 0.5, 0))
        # Steel cradle brackets anchoring silencers to roof
        for cx in (-3.85, -2.35):
            add_box(bm_b, (cx, ey, 4.14), (0.14, 0.54, 0.26), mat_idx=IDX["steel_galv"])
        # Exhaust stack + angled rain-cap flap + dark soot tip
        add_cylinder(bm_b, (-4.32, ey, 4.72), 0.10, 0.10, 0.96, segments=12, mat_idx=IDX["chrome"])
        add_cylinder(bm_b, (-4.32, ey, 5.22), 0.12, 0.12, 0.04, segments=12,
                     mat_idx=IDX["steel_black"], rot_euler=(0, 0.28, 0))
    create_empty("Exhaust_Socket_0", (-4.32, -0.48, 5.24), parent=root)
    create_empty("Exhaust_Socket_1", (-4.32, 0.48, 5.24), parent=root)
    create_empty("Power_Out_Socket", (-0.15, -1.35, 1.62), parent=root)
    finalize_mesh_obj("Frag_Generator_Body", bm_b, mats, parent=root, uv_scale=0.18)

    bm_r = bmesh.new()
    build_rubble_mound(bm_r, 0, 0, 5.8, 2.0, 1.3, IDX["rubble"], seed=201)
    r_obj = finalize_mesh_obj("Rubble_Base", bm_r, mats, parent=root)
    r_obj.hide_viewport = True
    r_obj.hide_render = True
    create_empty("Fire_Socket_0", (-2.0, 0, 3.2), parent=root)
    create_empty("Fire_Socket_1", (2.0, 0, 3.2), parent=root)
    create_empty("Smoke_Socket_0", (0, 0, 4.5), parent=root)
    return root


def build_diesel_generator_mobile(parent_loc=(0, 0, 0)):
    """Build Compact Towable White Tactical Diesel Generator (Pass 2 AAA match to ref3!)."""
    mats, IDX = _get_gen_mats()
    root = create_empty("diesel_generator_mobile_Root", location=parent_loc)

    bm_f = bmesh.new()
    add_box(bm_f, (0.0, 0.0, -0.05), (5.2, 2.4, 0.10), mat_idx=IDX["concrete"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root)

    # 2. Frag_Trailer (Smooth 32-seg tires + dished white rims + lug nuts, clean fender, tubular pintle ring, clamped jockey jack + crank, cranked outriggers!)
    bm_tr = bmesh.new()
    add_box(bm_tr, (-0.2, 0.0, 0.56), (3.25, 1.48, 0.24), mat_idx=IDX["steel_black"])
    add_cylinder(bm_tr, (-0.65, 0.0, 0.38), 0.06, 0.06, 1.72, segments=12,
                 mat_idx=IDX["steel_dark"], rot_euler=(math.pi * 0.5, 0, 0))
    for sy, sgn in [(-0.82, -1), (0.82, 1)]:
        add_detailed_wheel(bm_tr, (-0.65, sy, 0.38), radius=0.38, width=0.22,
                           tire_idx=IDX["rubber"], rim_idx=IDX["gen_white_smooth"], hub_idx=IDX["steel_dark"],
                           bolt_idx=IDX["chrome"], side_sign=sgn)
        # Clean non-overlapping trapezoidal fender (skirts cleanly offset below top deck — ZERO black shading pinch!)
        add_box(bm_tr, (-0.65, sy, 0.85), (0.92, 0.28, 0.05), mat_idx=IDX["gen_white_smooth"])
        add_box(bm_tr, (-1.18, sy, 0.67), (0.05, 0.276, 0.36), mat_idx=IDX["gen_white_smooth"], rot_euler=(0, 0.42, 0))
        add_box(bm_tr, (-0.12, sy, 0.67), (0.05, 0.276, 0.36), mat_idx=IDX["gen_white_smooth"], rot_euler=(0, -0.42, 0))

    # 4 telescoping leveling outrigger jacks with chrome inner leg, steel footpad & top hand-crank handle!
    for ox, oy in [(-1.75, -0.82), (-1.75, 0.82), (0.85, -0.82), (0.85, 0.82)]:
        add_box(bm_tr, (ox, oy * 0.84, 0.56), (0.14, 0.32, 0.12), mat_idx=IDX["steel_black"])
        add_cylinder(bm_tr, (ox, oy, 0.48), 0.055, 0.055, 0.42, segments=12, mat_idx=IDX["steel_black"])
        add_cylinder(bm_tr, (ox, oy, 0.18), 0.038, 0.038, 0.32, segments=12, mat_idx=IDX["chrome"])
        add_box(bm_tr, (ox, oy, 0.03), (0.24, 0.24, 0.045), mat_idx=IDX["steel_galv"])
        # Side hand-crank handle
        sgn_y = -1 if oy < 0 else 1
        add_cylinder(bm_tr, (ox, oy + sgn_y * 0.09, 0.68), 0.018, 0.018, 0.16, segments=8,
                     mat_idx=IDX["chrome"], rot_euler=(math.pi * 0.5, 0, 0))
        add_box(bm_tr, (ox, oy + sgn_y * 0.16, 0.74), (0.03, 0.03, 0.14), mat_idx=IDX["steel_black"])

    # A-frame tow tongue (+X) + proper tubular pintle ring coupler + clamped jockey jack with top crank!
    for sy in (-0.52, 0.52):
        add_beam(bm_tr, (1.35, sy, 0.56), (2.42, 0.0, 0.56), 0.10, mat_idx=IDX["steel_black"])
    # Tubular pintle towing ring (built from 8 ring segments — real hollow ring, not a solid puck!)
    ring_cx, ring_r = 2.58, 0.095
    for k in range(8):
        a0, a1 = k * (math.pi / 4.0), (k + 1) * (math.pi / 4.0)
        p0 = (ring_cx + math.cos(a0) * ring_r, math.sin(a0) * ring_r, 0.56)
        p1 = (ring_cx + math.cos(a1) * ring_r, math.sin(a1) * ring_r, 0.56)
        add_beam(bm_tr, p0, p1, 0.036, mat_idx=IDX["steel_black"])
    # Clamped jockey jack mounted cleanly beside tongue with mounting bracket & top crank handle
    add_box(bm_tr, (1.88, -0.10, 0.56), (0.14, 0.18, 0.16), mat_idx=IDX["steel_dark"])
    add_cylinder(bm_tr, (1.88, -0.18, 0.50), 0.042, 0.042, 0.68, segments=12, mat_idx=IDX["chrome"])
    add_box(bm_tr, (1.96, -0.18, 0.85), (0.18, 0.03, 0.03), mat_idx=IDX["steel_black"])
    add_detailed_wheel(bm_tr, (1.88, -0.18, 0.12), radius=0.12, width=0.065,
                       tire_idx=IDX["rubber"], rim_idx=IDX["chrome"], hub_idx=IDX["steel_dark"],
                       bolt_idx=IDX["chrome"], side_sign=-1)
    create_empty("Tow_Hitch_Socket", (2.68, 0.0, 0.56), parent=root, size=0.4)
    finalize_mesh_obj("Frag_Trailer", bm_tr, mats, parent=root)

    # 3. Frag_Generator_Body (Recessed 6-outlet CEE/IEC panel, recessed digital controller with buttons/LEDs, guarded E-stop, slotted louver doors!)
    bm_b = bmesh.new()
    add_box(bm_b, (-0.2, 0.0, 1.41), (3.15, 1.44, 1.46), mat_idx=IDX["gen_white_smooth"])
    add_box(bm_b, (-0.2, 0.0, 2.15), (0.50, 0.36, 0.06), mat_idx=IDX["steel_dark"])
    add_cylinder(bm_b, (-1.25, 0.0, 2.28), 0.065, 0.065, 0.34, segments=12, mat_idx=IDX["chrome"])
    add_cylinder(bm_b, (-1.25, 0.0, 2.46), 0.075, 0.075, 0.03, segments=12, mat_idx=IDX["steel_black"], rot_euler=(0, 0.25, 0))

    # Twin side service doors with recessed frames, chrome hinges, black paddle latches & slotted louver grilles!
    for sy_s in (-1, 1):
        yf = sy_s * 0.722
        add_box(bm_b, (-0.55, yf + sy_s * 0.01, 1.38), (1.42, 0.03, 1.24), mat_idx=IDX["steel_galv"])
        add_box(bm_b, (-0.55, yf + sy_s * 0.025, 1.38), (1.34, 0.03, 1.16), mat_idx=IDX["gen_white_smooth"])
        add_box(bm_b, (-0.55, yf + sy_s * 0.045, 1.38), (0.025, 0.02, 1.15), mat_idx=IDX["steel_dark"])
        add_box(bm_b, (-0.70, yf + sy_s * 0.048, 1.35), (0.12, 0.035, 0.14), mat_idx=IDX["steel_black"])
        # Chrome side hinges
        for hz in (1.02, 1.74):
            add_box(bm_b, (-1.22, yf + sy_s * 0.045, hz), (0.06, 0.04, 0.07), mat_idx=IDX["chrome"])
            add_box(bm_b, (0.12, yf + sy_s * 0.045, hz), (0.06, 0.04, 0.07), mat_idx=IDX["chrome"])
        # Slotted horizontal louver grille on right door
        add_box(bm_b, (-0.16, yf + sy_s * 0.042, 1.38), (0.42, 0.02, 0.26), mat_idx=IDX["steel_dark"])
        for k in range(5):
            add_box(bm_b, (-0.16, yf + sy_s * 0.056, 1.28 + k * 0.05), (0.40, 0.02, 0.022), mat_idx=IDX["gen_white_smooth"])

    # Recessed white 6-outlet CEE/IEC weatherproof distribution bay (ref3!)
    add_box(bm_b, (0.78, -0.715, 1.24), (0.72, 0.06, 0.82), mat_idx=IDX["steel_galv"])
    add_box(bm_b, (0.78, -0.735, 1.24), (0.64, 0.03, 0.74), mat_idx=IDX["gen_white_smooth"])
    for rz in (1.04, 1.42):
        for cx in (0.58, 0.78, 0.98):
            # Weatherproof circular socket housing + inner dark bore + rotary switch knob above
            add_cylinder(bm_b, (cx, -0.76, rz - 0.07), 0.055, 0.055, 0.045, segments=14,
                         mat_idx=IDX["steel_galv"], rot_euler=(math.pi * 0.5, 0, 0))
            add_cylinder(bm_b, (cx, -0.782, rz - 0.07), 0.036, 0.036, 0.02, segments=12,
                         mat_idx=IDX["steel_black"], rot_euler=(math.pi * 0.5, 0, 0))
            add_box(bm_b, (cx, -0.76, rz + 0.07), (0.075, 0.035, 0.075), mat_idx=IDX["steel_dark"])
            add_box(bm_b, (cx, -0.782, rz + 0.07), (0.022, 0.025, 0.055), mat_idx=IDX["chrome"])
    # Guarded red/yellow Emergency Stop mushroom button (ref3!)
    add_cylinder(bm_b, (0.88, -0.74, 1.92), 0.095, 0.095, 0.05, segments=16,
                 mat_idx=IDX["hazard_yellow"], rot_euler=(math.pi * 0.5, 0, 0))
    add_cylinder(bm_b, (0.88, -0.77, 1.92), 0.055, 0.055, 0.055, segments=16,
                 mat_idx=IDX["safety_red"], rot_euler=(math.pi * 0.5, 0, 0))

    # Recessed windowed digital telemetry control panel (+X front face, ref3!)
    add_box(bm_b, (1.375, 0.0, 1.78), (0.06, 0.76, 0.48), mat_idx=IDX["steel_galv"])
    add_box(bm_b, (1.395, 0.0, 1.78), (0.04, 0.66, 0.38), mat_idx=IDX["steel_black"])
    add_box(bm_b, (1.418, -0.06, 1.82), (0.02, 0.34, 0.20), mat_idx=IDX["screen_glow"])
    # Indicator LEDs & control buttons beside LCD
    add_cylinder(bm_b, (1.418, 0.20, 1.86), 0.025, 0.025, 0.02, segments=10, mat_idx=IDX["safety_red"], rot_euler=(0, math.pi * 0.5, 0))
    add_cylinder(bm_b, (1.418, 0.20, 1.76), 0.025, 0.025, 0.02, segments=10, mat_idx=IDX["hazard_yellow"], rot_euler=(0, math.pi * 0.5, 0))
    for by in (-0.16, -0.06, 0.04):
        add_box(bm_b, (1.418, by, 1.66), (0.025, 0.05, 0.04), mat_idx=IDX["chrome"])
    # Lower front breaker access door with hinges & paddle latch
    add_box(bm_b, (1.375, 0.0, 1.15), (0.04, 0.92, 0.60), mat_idx=IDX["steel_galv"])
    add_box(bm_b, (1.390, 0.0, 1.15), (0.04, 0.86, 0.54), mat_idx=IDX["gen_white_smooth"])
    add_box(bm_b, (1.418, -0.32, 1.15), (0.035, 0.10, 0.12), mat_idx=IDX["steel_black"])

    create_empty("Power_Out_Socket", (0.78, -0.82, 1.24), parent=root, size=0.4)
    create_empty("Exhaust_Socket_0", (-1.25, 0.0, 2.48), parent=root, size=0.4)
    finalize_mesh_obj("Frag_Generator_Body", bm_b, mats, parent=root)

    bm_r = bmesh.new()
    build_rubble_mound(bm_r, 0, 0, 2.2, 1.2, 0.8, IDX["rubble"], seed=202)
    r_obj = finalize_mesh_obj("Rubble_Base", bm_r, mats, parent=root)
    r_obj.hide_viewport = True
    r_obj.hide_render = True
    create_empty("Fire_Socket_0", (-0.2, 0, 1.6), parent=root)
    create_empty("Smoke_Socket_0", (-0.2, 0, 2.4), parent=root)
    return root


def main():
    builders = [
        (build_diesel_generator_large, os.path.join(OUT_DIR, "diesel_generator_large.gltf")),
        (build_diesel_generator_mobile, os.path.join(OUT_DIR, "diesel_generator_mobile.gltf")),
    ]
    for fn, path in builders:
        clear_scene()
        root = fn()
        export_gltf(root, path)

    clear_scene()
    setup_studio_render(samples=48)
    build_diesel_generator_large(parent_loc=(0, 3.0, 0))
    build_diesel_generator_mobile(parent_loc=(2.5, -3.5, 0))
    render_camera("Cam_Gen1", (13.5, -13.5, 5.2), (0.5, 0.5, 2.0), lens=44.0,
                  out_png=os.path.join(ARTIFACT_DIR, "util_gen_1_pair_lineup.png"))

    clear_scene()
    setup_studio_render(samples=48)
    build_diesel_generator_mobile(parent_loc=(0, 0, 0))
    render_camera("Cam_Gen2", (5.0, -5.0, 2.0), (0.2, 0.0, 1.05), lens=50.0,
                  out_png=os.path.join(ARTIFACT_DIR, "util_gen_2_mobile_closeup.png"))


if __name__ == "__main__":
    main()
