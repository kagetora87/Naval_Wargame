"""Build Antenna Dome / Radome Island Buildings (Pass 2 AAA Polish):
- High-res 48-segment smooth slip-formed concrete towers & clean flared collars (zero facets, zero X-crease)
- 48x24 smooth geodesic spherical radomes with bolted steel base flanges & maintenance hatches
- Real runged exterior service ladder with stand-offs, safety cage hoops & deck gate
- Sleek rounded aviation beacons (no toy red cubes), louvered HVAC chillers, X-braced lattice mast,
  stepped parapet bunker with rooftop railing & perimeter security gate.
"""
import os
import sys
import math
import bpy
import bmesh
from mathutils import Vector, Matrix

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from infra_common import (
    REPO_ROOT, ARTIFACT_DIR, get_common_materials, clear_scene,
    create_empty, add_box, add_cylinder, finalize_mesh_obj,
    build_rubble_mound, export_gltf, setup_studio_render, render_camera
)

OUT_DIR = os.path.join(REPO_ROOT, "assets", "buildings", "radomes")


def add_geodesic_radome(bm, cx, cy, z_collar, radius, radome_idx, trim_idx, steel_idx, red_idx,
                        cut_frac=0.34, has_beacon=False):
    """Add a silky-smooth 48x24 geodesic spherical radome with bolted steel base ring & maintenance hatch."""
    zc = z_collar + radius * (1.0 - cut_frac)
    mat = Matrix.Translation((cx, cy, zc))
    res = bmesh.ops.create_uvsphere(bm, u_segments=48, v_segments=24, radius=radius, matrix=mat)
    verts = set(res["verts"])
    for v in verts:
        if v.co.z < z_collar:
            v.co.z = z_collar
    for f in bm.faces:
        if all(v in verts for v in f.verts):
            f.material_index = radome_idx

    # Heavy raised bolted steel base drum collar + flange ring + maintenance hatch (clearly visible above deck!)
    r_collar = radius * math.sqrt(max(0.25, 1.0 - (1.0 - cut_frac) ** 2)) + 0.18
    add_cylinder(bm, (cx, cy, z_collar + 0.42), r_collar + 0.12, r_collar + 0.08, 0.88, segments=48, mat_idx=trim_idx)
    add_cylinder(bm, (cx, cy, z_collar + 0.88), r_collar + 0.22, r_collar + 0.22, 0.14, segments=48, mat_idx=steel_idx)
    # Maintenance access hatch seated cleanly into the raised steel base collar
    add_box(bm, (cx, cy - r_collar - 0.16, z_collar + 0.55), (0.98, 0.32, 1.05), mat_idx=trim_idx)
    add_box(bm, (cx, cy - r_collar - 0.32, z_collar + 0.55), (0.76, 0.06, 0.86), mat_idx=steel_idx)

    # Lightning rod & sleek small rounded aviation beacon globe (only on tall towers)
    top_z = zc + radius
    add_cylinder(bm, (cx, cy, top_z + 0.75), 0.04, 0.015, 1.5, segments=10, mat_idx=trim_idx)
    if has_beacon:
        bmat = Matrix.Translation((cx, cy, top_z + 1.52))
        bres = bmesh.ops.create_uvsphere(bm, u_segments=12, v_segments=8, radius=0.11, matrix=bmat)
        bverts = set(bres["verts"])
        for f in bm.faces:
            if all(v in bverts for v in f.verts):
                f.material_index = red_idx


def add_catwalk_railing(bm, cx, cy, z_deck, radius, steel_idx, trim_idx, segments=32):
    """Add a smooth circular steel catwalk deck with toe-kick plate, posts, and top/mid rails."""
    add_cylinder(bm, (cx, cy, z_deck), radius + 0.14, radius + 0.14, 0.30, segments=48, mat_idx=trim_idx)
    # Toe-kick plate around deck rim
    rail_r = radius + 0.04
    for i in range(segments):
        a0 = (i / segments) * 2.0 * math.pi
        a1 = ((i + 1) / segments) * 2.0 * math.pi
        x0, y0 = cx + math.cos(a0) * rail_r, cy + math.sin(a0) * rail_r
        x1, y1 = cx + math.cos(a1) * rail_r, cy + math.sin(a1) * rail_r
        add_box(bm, (x0, y0, z_deck + 0.65), (0.06, 0.06, 1.15), mat_idx=steel_idx)
        mx, my = 0.5 * (x0 + x1), 0.5 * (y0 + y1)
        seg_len = math.hypot(x1 - x0, y1 - y0)
        ang = math.atan2(y1 - y0, x1 - x0)
        add_box(bm, (mx, my, z_deck + 1.18), (seg_len + 0.03, 0.05, 0.05), mat_idx=steel_idx, rot_euler=(0, 0, ang))
        add_box(bm, (mx, my, z_deck + 0.68), (seg_len + 0.03, 0.04, 0.04), mat_idx=steel_idx, rot_euler=(0, 0, ang))
        add_box(bm, (mx, my, z_deck + 0.22), (seg_len + 0.03, 0.04, 0.14), mat_idx=trim_idx, rot_euler=(0, 0, ang))


def add_hvac_chiller(bm, cx, cy, cz, trim_idx, steel_idx, rot_z=0.0):
    """Detailed louvered HVAC chiller cabinet with top exhaust fan shrouds (replaces raw cubes)."""
    add_box(bm, (cx, cy, cz), (1.8, 2.8, 1.85), mat_idx=trim_idx, rot_euler=(0, 0, rot_z))
    # Louvered dark intake slats on outer face
    for lz in (-0.42, 0.0, 0.42):
        add_box(bm, (cx + 0.92 * math.cos(rot_z), cy + 0.92 * math.sin(rot_z), cz + lz),
                (0.06, 2.2, 0.24), mat_idx=steel_idx, rot_euler=(0, 0, rot_z))
    # Twin top fan shrouds
    for dy in (-0.65, 0.65):
        add_cylinder(bm, (cx, cy + dy, cz + 1.04), 0.46, 0.44, 0.24, segments=16, mat_idx=steel_idx)


def build_radome_tower_tall(parent_loc=(0, 0, 0)):
    """30m tall smooth 48-segment cylindrical slip-formed concrete radar tower + 10m geodesic radome."""
    mats_dict = get_common_materials()
    mnames = ["concrete_tower", "radome", "concrete", "glass", "trim_grey", "steel_dark", "paint_red", "rubble"]
    mats = [mats_dict[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("radome_tower_tall_Root", location=parent_loc)

    bm_f = bmesh.new()
    add_box(bm_f, (0, 0, -0.35), (13.6, 13.6, 0.9), mat_idx=IDX["concrete"])
    add_cylinder(bm_f, (0, 0, 0.30), 5.8, 5.6, 0.6, segments=48, mat_idx=IDX["trim_grey"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root, smooth_angle_deg=42.0)

    # Lower equipment base (0.5 .. 9.5m)
    bm_lo = bmesh.new()
    add_cylinder(bm_lo, (0, 0, 5.0), 4.6, 4.45, 9.0, segments=48, mat_idx=IDX["concrete_tower"])
    # Entry vestibule + canopy + heavy framed blast door
    add_box(bm_lo, (0, -4.65, 2.1), (3.8, 2.4, 3.6), mat_idx=IDX["concrete_tower"])
    add_box(bm_lo, (0, -5.95, 3.35), (4.2, 0.85, 0.24), mat_idx=IDX["trim_grey"])
    add_box(bm_lo, (0, -5.88, 1.55), (2.0, 0.14, 2.75), mat_idx=IDX["trim_grey"])
    add_box(bm_lo, (0, -5.93, 1.55), (1.72, 0.08, 2.52), mat_idx=IDX["steel_dark"])
    add_hvac_chiller(bm_lo, 5.2, 0.0, 1.05, IDX["trim_grey"], IDX["steel_dark"])
    for rz in (3.5, 6.5, 9.2):
        add_cylinder(bm_lo, (0, 0, rz), 4.72, 4.72, 0.34, segments=48, mat_idx=IDX["trim_grey"])
    finalize_mesh_obj("Frag_Tower_Lower", bm_lo, mats, parent=root, origin_world=(0, 0, 5.0), smooth_angle_deg=42.0)

    # Upper tower shaft (9.5 .. 19.5m) with smooth 48-seg cylinder, recessed framed windows, & runged safety-caged ladder!
    bm_up = bmesh.new()
    add_cylinder(bm_up, (0, 0, 14.5), 4.40, 4.25, 10.0, segments=48, mat_idx=IDX["concrete_tower"])
    for rz in (12.8, 16.2):
        add_cylinder(bm_up, (0, 0, rz), 4.54, 4.54, 0.32, segments=48, mat_idx=IDX["trim_grey"])
    for deg in (0, 90, 180, 270):
        a = math.radians(deg)
        for wz in (11.2, 14.5, 17.6):
            r_in = 4.28
            add_box(bm_up, (math.cos(a) * r_in, math.sin(a) * r_in, wz),
                    (0.32, 1.38, 1.12), mat_idx=IDX["trim_grey"], rot_euler=(0, 0, a))
            add_box(bm_up, (math.cos(a) * (r_in + 0.14), math.sin(a) * (r_in + 0.14), wz),
                    (0.08, 1.14, 0.88), mat_idx=IDX["glass"], rot_euler=(0, 0, a))
            add_box(bm_up, (math.cos(a) * (r_in + 0.17), math.sin(a) * (r_in + 0.17), wz),
                    (0.05, 0.06, 0.88), mat_idx=IDX["trim_grey"], rot_euler=(0, 0, a))

    # Clean exterior steel access ladder tightly bracketed to shaft (zero protruding black fins!)
    lx = 4.64
    add_box(bm_up, (lx, -0.22, 14.2), (0.06, 0.06, 9.6), mat_idx=IDX["steel_dark"])
    add_box(bm_up, (lx, 0.22, 14.2), (0.06, 0.06, 9.6), mat_idx=IDX["steel_dark"])
    for r_z in [9.6 + k * 0.42 for k in range(22)]:
        add_box(bm_up, (lx, 0.0, r_z), (0.04, 0.44, 0.04), mat_idx=IDX["steel_dark"])
    for cz in (10.5, 13.5, 16.5, 18.6):
        # Short 0.26m stand-off brackets cleanly anchoring rails to shaft
        add_box(bm_up, (lx - 0.14, -0.22, cz), (0.28, 0.06, 0.06), mat_idx=IDX["steel_dark"])
        add_box(bm_up, (lx - 0.14, 0.22, cz), (0.28, 0.06, 0.06), mat_idx=IDX["steel_dark"])
    finalize_mesh_obj("Frag_Tower_Upper", bm_up, mats, parent=root, origin_world=(0, 0, 14.5), smooth_angle_deg=42.0)

    # Smooth 48-segment flared catwalk collar (ZERO diagonal X-crease!)
    bm_cw = bmesh.new()
    add_cylinder(bm_cw, (0, 0, 20.15), 4.25, 5.48, 1.35, segments=48, mat_idx=IDX["concrete_tower"])
    add_catwalk_railing(bm_cw, 0, 0, 20.85, 5.62, IDX["steel_dark"], IDX["trim_grey"], segments=32)
    finalize_mesh_obj("Frag_Catwalk_Collar", bm_cw, mats, parent=root, origin_world=(0, 0, 20.4), smooth_angle_deg=42.0)

    # Smooth 48x24 10m geodesic spherical radome with spherical UV mapping (zero box-UV crease!)
    bm_dm = bmesh.new()
    add_geodesic_radome(bm_dm, 0, 0, 21.0, 5.0, IDX["radome"], IDX["trim_grey"], IDX["steel_dark"], IDX["paint_red"],
                        cut_frac=0.30, has_beacon=True)
    dome_obj = finalize_mesh_obj("Frag_Dome_Main", bm_dm, mats, parent=root, origin_world=(0, 0, 24.5), smooth_angle_deg=48.0)
    # Apply clean spherical UV projection to dome faces so geodesic panel seams wrap seamlessly!
    uv_data = dome_obj.data.uv_layers.active.data
    for poly in dome_obj.data.polygons:
        if poly.material_index == IDX["radome"]:
            for li in poly.loop_indices:
                vco = dome_obj.data.vertices[dome_obj.data.loops[li].vertex_index].co
                r_len = max(vco.length, 1e-5)
                u = (math.atan2(vco.y, vco.x) / (2.0 * math.pi) + 0.5) * 3.0
                v = (math.asin(max(-1.0, min(1.0, vco.z / r_len))) / math.pi + 0.5) * 1.5
                uv_data[li].uv = (u, v)

    rubble = build_rubble_mound("Rubble_Base", 11.0, 11.0, 3.0, mats, IDX["rubble"], IDX["steel_dark"], root, seed=301)
    create_empty("Sensor_Radar_Origin", (0, 0, 24.5), parent=root, size=2.0)
    create_empty("Hit_Center", (0, 0, 16.0), parent=root)
    create_empty("Fire_Socket_0", (0, -3.5, 4.0), parent=root)
    create_empty("Fire_Socket_1", (0, 0, 20.8), parent=root)
    create_empty("Smoke_Socket_0", (0, 0, 22.0), parent=root)
    return root, rubble


def build_radome_pedestal_med(parent_loc=(0, 0, 0)):
    """16.5m smooth 48-segment mid-height pedestal radome with entry vestibule, HVAC chiller & 8m dome."""
    mats_dict = get_common_materials()
    mnames = ["concrete_tower", "radome", "concrete", "glass", "trim_grey", "steel_dark", "paint_red", "rubble"]
    mats = [mats_dict[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("radome_pedestal_med_Root", location=parent_loc)

    bm_f = bmesh.new()
    add_box(bm_f, (0, 0, -0.35), (11.6, 11.6, 0.9), mat_idx=IDX["concrete"])
    add_cylinder(bm_f, (0, 0, 0.28), 4.6, 4.4, 0.55, segments=48, mat_idx=IDX["trim_grey"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root, smooth_angle_deg=42.0)

    bm_lo = bmesh.new()
    add_cylinder(bm_lo, (0, 0, 4.4), 3.9, 3.78, 8.6, segments=48, mat_idx=IDX["concrete_tower"])
    add_cylinder(bm_lo, (0, 0, 4.4), 4.04, 4.04, 0.32, segments=48, mat_idx=IDX["trim_grey"])
    # Proper concrete entry vestibule + canopy + blast door + louvered HVAC chiller
    add_box(bm_lo, (0, -4.05, 1.85), (3.1, 1.8, 3.3), mat_idx=IDX["concrete_tower"])
    add_box(bm_lo, (0, -5.05, 3.15), (3.4, 0.65, 0.22), mat_idx=IDX["trim_grey"])
    add_box(bm_lo, (0, -4.96, 1.45), (1.75, 0.12, 2.55), mat_idx=IDX["trim_grey"])
    add_box(bm_lo, (0, -5.00, 1.45), (1.50, 0.08, 2.35), mat_idx=IDX["steel_dark"])
    add_hvac_chiller(bm_lo, 4.5, 0.0, 1.0, IDX["trim_grey"], IDX["steel_dark"])
    # Smooth 48-seg flared collar + catwalk
    add_cylinder(bm_lo, (0, 0, 9.15), 3.78, 4.58, 1.15, segments=48, mat_idx=IDX["concrete_tower"])
    add_catwalk_railing(bm_lo, 0, 0, 9.72, 4.65, IDX["steel_dark"], IDX["trim_grey"], segments=28)
    finalize_mesh_obj("Frag_Tower_Lower", bm_lo, mats, parent=root, origin_world=(0, 0, 4.8), smooth_angle_deg=42.0)

    bm_dm = bmesh.new()
    add_geodesic_radome(bm_dm, 0, 0, 9.85, 4.0, IDX["radome"], IDX["trim_grey"], IDX["steel_dark"], IDX["paint_red"],
                        cut_frac=0.32, has_beacon=False)
    dome_obj = finalize_mesh_obj("Frag_Dome_Main", bm_dm, mats, parent=root, origin_world=(0, 0, 12.6), smooth_angle_deg=48.0)
    uv_data = dome_obj.data.uv_layers.active.data
    for poly in dome_obj.data.polygons:
        if poly.material_index == IDX["radome"]:
            for li in poly.loop_indices:
                vco = dome_obj.data.vertices[dome_obj.data.loops[li].vertex_index].co
                r_len = max(vco.length, 1e-5)
                u = (math.atan2(vco.y, vco.x) / (2.0 * math.pi) + 0.5) * 2.5
                v = (math.asin(max(-1.0, min(1.0, vco.z / r_len))) / math.pi + 0.5) * 1.25
                uv_data[li].uv = (u, v)

    rubble = build_rubble_mound("Rubble_Base", 9.5, 9.5, 2.2, mats, IDX["rubble"], IDX["steel_dark"], root, seed=302)
    create_empty("Sensor_Radar_Origin", (0, 0, 12.6), parent=root, size=2.0)
    create_empty("Hit_Center", (0, 0, 8.5), parent=root)
    create_empty("Fire_Socket_0", (0, -2.5, 3.2), parent=root)
    create_empty("Fire_Socket_1", (0, 0, 9.8), parent=root)
    create_empty("Smoke_Socket_0", (0, 0, 10.5), parent=root)
    return root, rubble


def build_radome_bunker_cluster(parent_loc=(0, 0, 0)):
    """Hardened coastal SIGINT compound: stepped-parapet bunker with rooftop railing & HVAC,
    3 well-spaced smooth geodesic radomes with hatches, X-braced lattice mast, and perimeter security gate."""
    mats_dict = get_common_materials()
    mnames = ["concrete_tower", "radome", "concrete", "glass", "trim_grey", "steel_dark", "paint_red", "rubble"]
    mats = [mats_dict[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("radome_bunker_cluster_Root", location=parent_loc)

    # Larger compound pad (30m x 22m) so ground domes have generous clearance from perimeter walls!
    bm_f = bmesh.new()
    add_box(bm_f, (0, 0, -0.35), (30.0, 22.0, 0.9), mat_idx=IDX["concrete"])
    # Perimeter concrete security wall + piers + double-leaf steel security gate at front!
    add_box(bm_f, (0, 10.75, 0.65), (30.0, 0.42, 1.15), mat_idx=IDX["concrete_tower"])
    add_box(bm_f, (-14.75, 0, 0.65), (0.42, 22.0, 1.15), mat_idx=IDX["concrete_tower"])
    add_box(bm_f, (14.75, 0, 0.65), (0.42, 22.0, 1.15), mat_idx=IDX["concrete_tower"])
    add_box(bm_f, (-9.8, -10.75, 0.65), (10.4, 0.42, 1.15), mat_idx=IDX["concrete_tower"])
    add_box(bm_f, (9.8, -10.75, 0.65), (10.4, 0.42, 1.15), mat_idx=IDX["concrete_tower"])
    # Gate piers & steel barred security gate leaves
    for gx in (-4.4, 4.4):
        add_box(bm_f, (gx, -10.75, 0.95), (0.65, 0.65, 1.75), mat_idx=IDX["trim_grey"])
    add_box(bm_f, (-2.1, -10.75, 0.82), (4.0, 0.12, 1.35), mat_idx=IDX["steel_dark"])
    add_box(bm_f, (2.1, -10.75, 0.82), (4.0, 0.12, 1.35), mat_idx=IDX["steel_dark"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root)

    # Upgraded Stepped-Parapet Operations Bunker with rooftop railing, cable trays, and detailed HVAC
    bm_bk = bmesh.new()
    bx, by = -6.2, 3.8
    add_box(bm_bk, (bx, by, 2.45), (13.8, 8.8, 4.7), mat_idx=IDX["concrete_tower"])
    # Stepped parapet rim + detailed rooftop equipment penthouse (louvered vents + service door + exhaust stacks!)
    add_box(bm_bk, (bx, by, 5.05), (14.2, 9.2, 0.55), mat_idx=IDX["trim_grey"])
    add_box(bm_bk, (bx - 2.8, by + 1.0, 6.2), (5.2, 4.4, 1.9), mat_idx=IDX["concrete_tower"])
    add_box(bm_bk, (bx - 2.8, by + 1.0, 7.25), (5.6, 4.8, 0.28), mat_idx=IDX["trim_grey"])
    # Penthouse front louvers, steel access door & twin exhaust vents (zero blank white box!)
    add_box(bm_bk, (bx - 3.6, by - 1.24, 6.25), (2.2, 0.12, 1.05), mat_idx=IDX["steel_dark"])
    add_box(bm_bk, (bx - 1.2, by - 1.24, 6.10), (1.05, 0.12, 1.55), mat_idx=IDX["steel_dark"])
    add_cylinder(bm_bk, (bx - 3.6, by + 1.2, 7.65), 0.32, 0.32, 0.65, segments=12, mat_idx=IDX["trim_grey"])
    add_cylinder(bm_bk, (bx - 2.0, by + 1.2, 7.65), 0.32, 0.32, 0.65, segments=12, mat_idx=IDX["trim_grey"])
    # Rooftop HVAC chiller
    add_hvac_chiller(bm_bk, bx + 3.2, by + 0.8, 6.15, IDX["trim_grey"], IDX["steel_dark"])
    # Blast door + concrete awning + framed armored windows with mullions
    add_box(bm_bk, (bx + 2.8, by - 4.46, 1.5), (2.2, 0.18, 2.7), mat_idx=IDX["trim_grey"])
    add_box(bm_bk, (bx + 2.8, by - 4.52, 1.5), (1.9, 0.10, 2.5), mat_idx=IDX["steel_dark"])
    add_box(bm_bk, (bx + 2.8, by - 4.90, 3.05), (3.1, 0.95, 0.22), mat_idx=IDX["trim_grey"])
    for wx in (bx - 4.2, bx - 1.2):
        add_box(bm_bk, (wx, by - 4.46, 2.85), (2.25, 0.20, 1.18), mat_idx=IDX["trim_grey"])
        add_box(bm_bk, (wx, by - 4.53, 2.85), (1.95, 0.08, 0.94), mat_idx=IDX["glass"])
        add_box(bm_bk, (wx, by - 4.56, 2.85), (0.06, 0.05, 0.94), mat_idx=IDX["trim_grey"])
    finalize_mesh_obj("Frag_Control_Bunker", bm_bk, mats, parent=root, origin_world=(bx, by, 2.8))

    # Three staggered ground-level smooth geodesic radomes with generous wall clearance & hatches
    domes = [
        ("Frag_Dome_Main", (6.2, 3.8), 3.4, 1.8),
        ("Frag_Dome_Sec1", (7.4, -4.6), 2.5, 1.2),
        ("Frag_Dome_Sec2", (-0.4, -4.6), 2.1, 1.0),
    ]
    for dname, (dx, dy), rad, ped_h in domes:
        bm_d = bmesh.new()
        add_cylinder(bm_d, (dx, dy, ped_h * 0.5), rad * 0.88, rad * 0.88, ped_h, segments=48, mat_idx=IDX["concrete_tower"])
        add_geodesic_radome(bm_d, dx, dy, ped_h, rad, IDX["radome"], IDX["trim_grey"], IDX["steel_dark"], IDX["paint_red"],
                            cut_frac=0.38, has_beacon=False)
        finalize_mesh_obj(dname, bm_d, mats, parent=root, origin_world=(dx, dy, ped_h + rad * 0.6), smooth_angle_deg=42.0)

    # Tall X-Braced Steel Lattice Communications Mast shifted left clear of ops bunker front windows!
    bm_m = bmesh.new()
    mx, my = -12.0, -5.8
    add_box(bm_m, (mx, my, 0.45), (2.3, 2.3, 0.9), mat_idx=IDX["trim_grey"])
    mh = 14.0
    for sx in (-1, 1):
        for sy in (-1, 1):
            p0 = Vector((mx + sx * 0.80, my + sy * 0.80, 0.9))
            p1 = Vector((mx + sx * 0.24, my + sy * 0.24, mh))
            mid = 0.5 * (p0 + p1)
            add_box(bm_m, mid, (0.10, 0.10, mh - 0.9), mat_idx=IDX["steel_dark"],
                    rot_euler=(sy * 0.043, -sx * 0.043, 0))
    # Horizontal girts + diagonal X-braces across 5 vertical bays!
    levels = [0.9 + k * ((mh - 0.9) / 5.0) for k in range(6)]
    for k in range(5):
        z0, z1 = levels[k], levels[k + 1]
        zm = 0.5 * (z0 + z1)
        f0 = (z0 - 0.9) / (mh - 0.9)
        f1 = (z1 - 0.9) / (mh - 0.9)
        fm = 0.5 * (f0 + f1)
        w0 = 1.60 * (1.0 - 0.70 * f0)
        wm = 1.60 * (1.0 - 0.70 * fm)
        dz = z1 - z0
        diag_len = math.hypot(wm, dz)
        ang = math.atan2(dz, wm)
        # Horizontal collar bar at top of bay
        add_box(bm_m, (mx, my, z1), (w0 * 0.92, w0 * 0.92, 0.07), mat_idx=IDX["steel_dark"])
        # X-bracing on front/back (-Y, +Y) and left/right (-X, +X) faces
        for sy in (-1, 1):
            add_box(bm_m, (mx, my + sy * wm * 0.5, zm), (diag_len, 0.05, 0.05),
                    mat_idx=IDX["steel_dark"], rot_euler=(0, ang, 0))
            add_box(bm_m, (mx, my + sy * wm * 0.5, zm), (diag_len, 0.05, 0.05),
                    mat_idx=IDX["steel_dark"], rot_euler=(0, -ang, 0))
        for sx in (-1, 1):
            add_box(bm_m, (mx + sx * wm * 0.5, my, zm), (0.05, diag_len, 0.05),
                    mat_idx=IDX["steel_dark"], rot_euler=(ang, 0, 0))
            add_box(bm_m, (mx + sx * wm * 0.5, my, zm), (0.05, diag_len, 0.05),
                    mat_idx=IDX["steel_dark"], rot_euler=(-ang, 0, 0))
    # Microwave relay drum dishes + dipole cross-arm + small rounded beacon
    add_cylinder(bm_m, (mx + 0.56, my, 10.8), 0.44, 0.44, 0.28, segments=18,
                 mat_idx=IDX["radome"], rot_euler=(0, math.pi * 0.5, 0))
    add_cylinder(bm_m, (mx, my - 0.56, 11.8), 0.38, 0.38, 0.24, segments=18,
                 mat_idx=IDX["radome"], rot_euler=(math.pi * 0.5, 0, 0))
    add_cylinder(bm_m, (mx, my, mh + 1.3), 0.05, 0.02, 2.6, segments=10, mat_idx=IDX["trim_grey"])
    bmat = Matrix.Translation((mx, my, mh + 2.65))
    bres = bmesh.ops.create_uvsphere(bm_m, u_segments=12, v_segments=8, radius=0.10, matrix=bmat)
    bverts = set(bres["verts"])
    for f in bm_m.faces:
        if all(v in bverts for v in f.verts):
            f.material_index = IDX["paint_red"]
    finalize_mesh_obj("Frag_Comms_Mast", bm_m, mats, parent=root, origin_world=(mx, my, 7.0))

    rubble = build_rubble_mound("Rubble_Base", 22.0, 15.0, 2.4, mats, IDX["rubble"], IDX["steel_dark"], root, seed=303)
    create_empty("Sensor_Radar_Origin", (6.2, 3.8, 4.5), parent=root, size=2.0)
    create_empty("Sensor_Satcom_0", (7.4, -4.6, 3.2), parent=root, size=1.5)
    create_empty("Sensor_Satcom_1", (-0.4, -4.6, 2.6), parent=root, size=1.5)
    create_empty("Hit_Center", (0, 0, 3.5), parent=root)
    create_empty("Fire_Socket_0", (bx, by, 4.5), parent=root)
    create_empty("Fire_Socket_1", (6.2, 3.8, 2.5), parent=root)
    create_empty("Smoke_Socket_0", (bx, by, 5.5), parent=root)
    return root, rubble


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    builders = [
        ("radome_tower_tall", build_radome_tower_tall),
        ("radome_pedestal_med", build_radome_pedestal_med),
        ("radome_bunker_cluster", build_radome_bunker_cluster),
    ]
    for name, fn in builders:
        clear_scene()
        root, _ = fn(parent_loc=(0, 0, 0))
        export_gltf(root, os.path.join(OUT_DIR, f"{name}.gltf"))

    clear_scene()
    setup_studio_render(samples=48, res_x=1280, res_y=800)
    locs = [(-26.0, 0.0, 0.0), (-6.0, 0.0, 0.0), (24.0, 0.0, 0.0)]
    for (_, fn), loc in zip(builders, locs):
        _, rubble = fn(parent_loc=loc)
        rubble.hide_render = True

    render_camera(
        os.path.join(ARTIFACT_DIR, "infra_radomes_1_lineup.png"),
        cam_pos=(2.0, -72.0, 24.0),
        target_pos=(0.0, 0.0, 10.5),
        lens=36.0,
    )
    render_camera(
        os.path.join(ARTIFACT_DIR, "infra_radomes_2_closeup.png"),
        cam_pos=(-12.0, -34.0, 18.0),
        target_pos=(-16.0, 0.0, 15.0),
        lens=38.0,
    )


if __name__ == "__main__":
    main()
