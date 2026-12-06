"""Build Sea Mines & Military Inflatable Life Raft (Pass 2 AAA):
- mine_moored_horned.gltf: Ø 1.05m spherical cast-iron moored Hertz-horn sea mine w/ bolted equatorial flange,
  14 collared Hertz horns, mooring shackle & swivel tether, mounted above a detailed welded-steel naval hydro-sinker
  carriage (open steel frame, internal mooring-cable winch drum, hydrostatic release gear & flanged rail wheels!)
- mine_influence_bottom.gltf: 2.8m cylindrical bottom influence/CAPTOR sea mine w/ hemispherical nose dome,
  recessed acoustic/magnetic sensor windows, bolted maintenance hatch, beveled hydrodynamic tail shroud & swept fins
- life_raft_orange.gltf: Smooth 16-sided inflatable high-vis international orange military 20-person life raft w/
  twin stacked buoyancy tubes, arched ribbed canopy, FLUSH conformal SOLAS reflective tape (NO floating bricks!),
  boarding ramp, perimeter grab lifeline & collared top Beacon_Light strobe!
- Rendered COMPLETELY UNCROPPED with generous framing!
"""
import os
import sys
import math
import bpy
import bmesh
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from maritime_common import (
    OUT_DIR, ARTIFACT_DIR, get_maritime_materials, clear_scene,
    create_empty, add_box, add_cylinder, add_sphere, add_tube, finalize_mesh_obj,
    export_gltf, setup_ocean_studio, render_camera
)


def build_mine_moored_horned(parent_loc=(0, 0, 0)):
    md = get_maritime_materials()
    mnames = ["mine_iron", "steel_dark", "steel_galv", "buoy_yellow", "brass"]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("mine_moored_horned_Root", location=parent_loc)
    bm = bmesh.new()

    # Main spherical cast-iron mine casing centered at Z = +1.52m
    mz = 1.52
    r_mine = 0.52
    add_sphere(bm, (0, 0, mz), r_mine, u_segs=28, v_segs=18, mat_idx=IDX["mine_iron"])
    # Riveted equatorial bolted flange ring + 16 perimeter flange bolts
    add_cylinder(bm, (0, 0, mz), r_mine + 0.042, r_mine + 0.042, 0.065, segments=28, mat_idx=IDX["steel_dark"])
    for k in range(16):
        a = (k / 16.0) * 2.0 * math.pi
        add_cylinder(bm, (math.cos(a) * (r_mine + 0.03), math.sin(a) * (r_mine + 0.03), mz + 0.04),
                     0.014, 0.014, 0.03, segments=6, mat_idx=IDX["steel_galv"])

    # 14 protruding lead-sheathed Hertz chemical horns with threaded steel base sockets & brass arming plug!
    horn_dirs = [(0.0, 0.0, 1.0)]
    for k in range(6):
        a = math.radians(k * 60.0)
        horn_dirs.append((math.cos(a) * 0.72, math.sin(a) * 0.72, 0.69))
    for k in range(7):
        a = math.radians(k * (360.0 / 7.0) + 18.0)
        horn_dirs.append((math.cos(a) * 0.98, math.sin(a) * 0.98, 0.16))
    for dx, dy, dz in horn_dirs:
        d = Vector((dx, dy, dz)).normalized()
        p_base = Vector((0, 0, mz)) + d * (r_mine - 0.02)
        p_tip = Vector((0, 0, mz)) + d * (r_mine + 0.18)
        add_tube(bm, p_base, p_base + d * 0.06, 0.052, 12, IDX["steel_dark"])
        add_tube(bm, p_base + d * 0.05, p_tip, 0.024, 12, IDX["steel_galv"])
        add_sphere(bm, p_tip, 0.024, 10, 8, IDX["steel_galv"])

    # Mooring shackle, steel wire tether & detailed welded-steel naval hydro-sinker carriage (NO pink box!)
    add_cylinder(bm, (0, 0, mz - r_mine - 0.05), 0.11, 0.15, 0.13, segments=14, mat_idx=IDX["steel_dark"])
    add_tube(bm, (0, 0, mz - r_mine - 0.08), (0, 0, 0.46), 0.014, 8, IDX["steel_galv"])  # Thin steel mooring wire
    # Welded dark steel hydro-sinker carriage frame (Z = 0.08 .. 0.48m) + internal cable winch drum + flanged rail wheels!
    add_box(bm, (0, 0, 0.12), (0.86, 0.86, 0.08), mat_idx=IDX["steel_dark"])  # Bottom ballast plate
    for sx in (-0.39, 0.39):
        for sy in (-0.39, 0.39):
            add_box(bm, (sx, sy, 0.28), (0.07, 0.07, 0.34), mat_idx=IDX["steel_dark"])
    add_box(bm, (0, 0, 0.45), (0.84, 0.84, 0.06), mat_idx=IDX["steel_dark"])  # Upper saddle ring
    # Internal mooring-cable winch drum & brass hydrostatic release cylinder
    add_cylinder(bm, (0, 0, 0.28), 0.20, 0.20, 0.56, segments=16, mat_idx=IDX["mine_iron"], rot_euler=(0, math.pi * 0.5, 0))
    add_cylinder(bm, (0.26, -0.24, 0.28), 0.08, 0.08, 0.28, segments=12, mat_idx=IDX["brass"])
    # 4 flanged steel mine-rail wheels resting cleanly at Z = 0.0!
    for sx in (-0.44, 0.44):
        for sy in (-0.32, 0.32):
            add_cylinder(bm, (sx, sy, 0.11), 0.11, 0.11, 0.07, segments=16, mat_idx=IDX["steel_dark"], rot_euler=(0, math.pi * 0.5, 0))
            add_cylinder(bm, (sx - (0.04 if sx > 0 else -0.04), sy, 0.11), 0.135, 0.135, 0.025, segments=16,
                         mat_idx=IDX["steel_galv"], rot_euler=(0, math.pi * 0.5, 0))

    finalize_mesh_obj("Mine_Moored_Horned_Mesh", bm, mats, parent=root, uv_scale=0.60)
    return root


def build_mine_influence_bottom(parent_loc=(0, 0, 0)):
    md = get_maritime_materials()
    mnames = ["olive_drab", "mine_iron", "steel_dark", "steel_galv", "buoy_yellow", "brass"]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("mine_influence_bottom_Root", location=parent_loc)
    bm = bmesh.new()

    cz = 0.28
    r = 0.28
    # Main cylindrical warhead/sensor hull along Y (-1.05 .. +1.05m)
    add_cylinder(bm, (0, 0.0, cz), r, r, 2.10, segments=28, mat_idx=IDX["olive_drab"], rot_euler=(math.pi * 0.5, 0, 0))
    add_sphere(bm, (0, 1.05, cz), r, u_segs=28, v_segs=16, mat_idx=IDX["mine_iron"], scale=(1.0, 0.88, 1.0))
    # Dual yellow live-warhead tactical bands & bolted hull section rings
    for by in (0.64, 0.82):
        add_cylinder(bm, (0, by, cz), r + 0.005, r + 0.005, 0.09, segments=28,
                     mat_idx=IDX["buoy_yellow"], rot_euler=(math.pi * 0.5, 0, 0))
    for ry in (-0.68, 0.18):
        add_cylinder(bm, (0, ry, cz), r + 0.012, r + 0.012, 0.055, segments=28,
                     mat_idx=IDX["steel_dark"], rot_euler=(math.pi * 0.5, 0, 0))
    # Recessed acoustic/magnetic hydrophone transducer dome, bolted inspection hatch & lifting lugs!
    add_cylinder(bm, (0, 0.42, cz + r + 0.015), 0.075, 0.062, 0.05, segments=16, mat_idx=IDX["brass"])
    add_box(bm, (0, -0.22, cz + r - 0.01), (0.24, 0.34, 0.04), mat_idx=IDX["steel_dark"])
    for ly in (-0.52, 0.06):
        add_tube(bm, (0, ly - 0.06, cz + r), (0, ly + 0.06, cz + r), 0.018, 8, IDX["steel_galv"])
    # Beveled hydrodynamic tail stabilizer cone + ring shroud & 4 cruciform fins (-Y = -1.05 .. -1.52m)
    add_cylinder(bm, (0, -1.26, cz), r * 0.96, r * 0.62, 0.44, segments=24,
                 mat_idx=IDX["steel_dark"], rot_euler=(math.pi * 0.5, 0, 0))
    add_cylinder(bm, (0, -1.36, cz), r * 0.96, r * 0.96, 0.22, segments=24,
                 mat_idx=IDX["steel_dark"], rot_euler=(math.pi * 0.5, 0, 0), cap_ends=False)
    for a_deg in (0, 90, 180, 270):
        a = math.radians(a_deg)
        add_box(bm, (math.cos(a) * (r * 0.80), -1.34, cz + math.sin(a) * (r * 0.80)),
                (0.025, 0.28, 0.18), mat_idx=IDX["steel_dark"], rot_euler=(0, a, 0))

    finalize_mesh_obj("Mine_Influence_Bottom_Mesh", bm, mats, parent=root, uv_scale=0.50)
    return root


def build_life_raft_orange(parent_loc=(0, 0, 0)):
    md = get_maritime_materials()
    mnames = ["safety_orange", "rubber_black", "white_paint", "steel_dark", "beacon_white"]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("life_raft_orange_Root", location=parent_loc)
    bm = bmesh.new()

    # Smooth 16-sided inflatable high-vis international orange military 20-person life raft (Ø 3.8m)!
    R = 1.78
    n_sides = 16
    for tz, r_tube, m_i in [(0.18, 0.21, IDX["rubber_black"]), (0.50, 0.21, IDX["safety_orange"])]:
        for k in range(n_sides):
            a0 = (k / n_sides) * 2.0 * math.pi
            a1 = ((k + 1) / n_sides) * 2.0 * math.pi
            p0 = (math.cos(a0) * R, math.sin(a0) * R, tz)
            p1 = (math.cos(a1) * R, math.sin(a1) * R, tz)
            add_tube(bm, p0, p1, r_tube, 14, m_i)
            add_sphere(bm, p0, r_tube * 1.01, 12, 8, m_i)
    add_cylinder(bm, (0, 0, 0.12), R - 0.10, R - 0.10, 0.16, segments=16, mat_idx=IDX["rubber_black"])

    # Smooth 24-segment arched inflatable orange canopy tent + external inflatable arch ribs (ZERO floating white bricks!)
    add_sphere(bm, (0, 0, 0.62), R - 0.06, u_segs=24, v_segs=14, mat_idx=IDX["safety_orange"], scale=(1.0, 1.0, 0.64))
    # Conformal arched inflatable canopy ribs + flush SOLAS retro-reflective tape collar ring at canopy crown!
    for a_deg in (45, 135):
        a = math.radians(a_deg)
        for s in range(10):
            th0 = math.radians(12 + s * 15.6)
            th1 = math.radians(12 + (s + 1) * 15.6)
            p0 = (math.cos(a) * math.cos(th0) * (R - 0.04), math.sin(a) * math.cos(th0) * (R - 0.04), 0.62 + math.sin(th0) * (R - 0.04) * 0.64)
            p1 = (math.cos(a) * math.cos(th1) * (R - 0.04), math.sin(a) * math.cos(th1) * (R - 0.04), 0.62 + math.sin(th1) * (R - 0.04) * 0.64)
            add_tube(bm, p0, p1, 0.065, 8, IDX["safety_orange"])
    # Flush conformal SOLAS retro-reflective white ring hugging the upper canopy dome (zero floating gap!)
    add_cylinder(bm, (0, 0, 1.56), 0.94, 0.78, 0.09, segments=24, mat_idx=IDX["white_paint"], cap_ends=False)

    # Boarding entrance archway & inflatable boarding step ramp on -Y face
    add_box(bm, (0.0, -R + 0.14, 0.92), (0.98, 0.24, 0.68), mat_idx=IDX["rubber_black"])
    add_box(bm, (0.0, -R - 0.30, 0.14), (1.06, 0.56, 0.16), mat_idx=IDX["safety_orange"], rot_euler=(0.18, 0, 0))
    # Exterior grab lifeline rope in beckets around perimeter
    for k in range(n_sides):
        a0 = (k / n_sides) * 2.0 * math.pi
        a1 = ((k + 1) / n_sides) * 2.0 * math.pi
        add_tube(bm, (math.cos(a0) * (R + 0.22), math.sin(a0) * (R + 0.22), 0.48),
                 (math.cos(a1) * (R + 0.22), math.sin(a1) * (R + 0.22), 0.48), 0.020, 6, IDX["white_paint"])

    # Collared SOLAS water-activated strobe Beacon_Light housing at canopy apex
    add_cylinder(bm, (0, 0, 1.74), 0.12, 0.10, 0.08, segments=14, mat_idx=IDX["steel_dark"])
    add_cylinder(bm, (0, 0, 1.85), 0.068, 0.058, 0.13, segments=14, mat_idx=IDX["beacon_white"])

    finalize_mesh_obj("Life_Raft_Orange_Mesh", bm, mats, parent=root, uv_scale=0.40)
    create_empty("Beacon_Light", location=(0.0, 0.0, 1.85), parent=root, size=0.35)
    return root


if __name__ == "__main__":
    for fn, fname in [
        (build_mine_moored_horned, "mine_moored_horned.gltf"),
        (build_mine_influence_bottom, "mine_influence_bottom.gltf"),
        (build_life_raft_orange, "life_raft_orange.gltf"),
    ]:
        clear_scene()
        r = fn(parent_loc=(0, 0, 0))
        export_gltf(r, os.path.join(OUT_DIR, fname))

    # Render COMPLETELY UNCROPPED studio lineup of all 3 props with generous margin!
    clear_scene()
    build_mine_moored_horned(parent_loc=(-3.0, 0.0, 0.0))
    build_mine_influence_bottom(parent_loc=(0.0, 0.0, 0.0))
    build_life_raft_orange(parent_loc=(3.4, 0.0, 0.0))
    setup_ocean_studio(samples=48, res=(1280, 800), add_ground=True)
    render_camera("Cam_MinesRaft", loc=(0.4, -10.8, 3.8), target=(0.4, 0.0, 0.95), lens=36.0,
                  out_png=os.path.join(ARTIFACT_DIR, "maritime_6_mines_raft.png"))
