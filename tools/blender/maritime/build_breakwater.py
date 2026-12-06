"""Build Modular 20m Harbor Breakwater Kit (breakwater_straight_20m.gltf & breakwater_endcap.gltf) — Pass 2 AAA:
- Seamless 20m rubble-mound + quarry boulder armor + smooth interlocking 12-segment concrete tetrapod armor units
- Clean continuous concrete crown deck & parapet wall (ZERO awkward endcap seam!), bolted twin-horn naval bollards,
  yellow deck safety curb stripe, and harbor-side steel quay ladder
- Rounded breakwater_endcap.gltf with wrapped quarry rocks + tetrapod armor + full port-entry beacon tower featuring
  COMPLETE continuous top/mid gallery railings, toe kickplate, access ladder, base door, and caged Fresnel Beacon_Light!
"""
import os
import sys
import math
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from maritime_common import (
    OUT_DIR, ARTIFACT_DIR, get_maritime_materials, clear_scene,
    create_empty, add_box, add_cylinder, add_sphere, add_tube, finalize_mesh_obj,
    export_gltf, setup_ocean_studio, render_camera
)


def _add_tetrapod(bm, center, scale=1.12, rot_euler=(0, 0, 0), mat_idx=0):
    """Build a smooth 12-segment 4-legged interlocking coastal concrete tetrapod armor unit."""
    dirs = [
        Vector((0.0, 0.0, 1.0)),
        Vector((0.9428, 0.0, -0.3333)),
        Vector((-0.4714, 0.8165, -0.3333)),
        Vector((-0.4714, -0.8165, -0.3333)),
    ]
    rot_m = Euler(rot_euler, 'XYZ').to_matrix()
    ctr = Vector(center)
    add_sphere(bm, ctr, 0.36 * scale, u_segs=10, v_segs=8, mat_idx=mat_idx)
    for d in dirs:
        wd = (rot_m @ d).normalized()
        p_mid = ctr + wd * (0.56 * scale)
        q = Vector((0, 0, 1)).rotation_difference(wd)
        mat = Matrix.Translation(p_mid) @ q.to_matrix().to_4x4()
        res = bmesh.ops.create_cone(
            bm, cap_ends=True, cap_tris=False, segments=12,
            radius1=0.36 * scale, radius2=0.21 * scale, depth=1.14 * scale, matrix=mat
        )
        verts = set(res["verts"])
        for f in bm.faces:
            if all(v in verts for v in f.verts):
                f.material_index = mat_idx


def _add_trapezoid_prism_y(bm, y0, y1, profile_xz, mat_idx=0, cap_y0=True, cap_y1=True):
    v0 = [bm.verts.new((x, y0, z)) for (x, z) in profile_xz]
    v1 = [bm.verts.new((x, y1, z)) for (x, z) in profile_xz]
    n = len(profile_xz)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((v0[i], v0[j], v1[j], v1[i])).material_index = mat_idx
    if cap_y0:
        bm.faces.new(list(reversed(v0))).material_index = mat_idx
    if cap_y1:
        bm.faces.new(v1).material_index = mat_idx


def _add_twin_bollard(bm, x, y, deck_z, dark_idx):
    add_box(bm, (x, y, deck_z + 0.05), (0.52, 0.96, 0.10), mat_idx=dark_idx)
    for dy in (-0.26, 0.26):
        add_cylinder(bm, (x, y + dy, deck_z + 0.32), 0.13, 0.12, 0.48, segments=12, mat_idx=dark_idx)
        add_cylinder(bm, (x, y + dy, deck_z + 0.58), 0.17, 0.16, 0.08, segments=12, mat_idx=dark_idx)


def build_breakwater_straight(parent_loc=(0, 0, 0)):
    md = get_maritime_materials()
    mnames = ["concrete_sea", "rock_rubble", "steel_dark", "steel_galv", "buoy_yellow"]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("breakwater_straight_20m_Root", location=parent_loc)
    bm = bmesh.new()

    # 1. Rubble-mound trapezoidal core + sculpted quarry armor boulders along seaward slope!
    core_prof = [(-9.4, -3.5), (5.6, -3.5), (3.8, 1.8), (-4.0, 2.2)]
    _add_trapezoid_prism_y(bm, -10.0, 10.0, core_prof, mat_idx=IDX["rock_rubble"], cap_y0=False, cap_y1=False)
    rng = np.random.default_rng(831)
    for ry in np.linspace(-9.2, 9.2, 14):
        for rx, rz in [(-4.8, 1.4), (-6.4, 0.5), (-7.8, -0.2)]:
            add_sphere(bm, (rx + rng.uniform(-0.3, 0.3), ry + rng.uniform(-0.4, 0.4), rz),
                       rng.uniform(0.65, 1.05), u_segs=7, v_segs=5, mat_idx=IDX["rock_rubble"],
                       scale=(1.1, 1.2, 0.72))

    # 2. Concrete crown cap roadway & raised seaward wave-deflector parapet wall (open ends for seamless join!)
    cap_prof = [(-3.6, 1.9), (3.6, 1.9), (3.6, 2.45), (-1.4, 2.45), (-1.4, 3.85), (-3.2, 3.85), (-3.6, 2.8)]
    _add_trapezoid_prism_y(bm, -10.0, 10.0, cap_prof, mat_idx=IDX["concrete_sea"], cap_y0=False, cap_y1=False)
    # Yellow deck safety curb stripe along leeward harbor edge
    add_box(bm, (3.42, 0.0, 2.47), (0.22, 20.0, 0.04), mat_idx=IDX["buoy_yellow"])

    # 3. Interlocking concrete tetrapod armor units cleanly spaced outside parapet wall (X=-5.0 & -6.9m, ZERO wall clip!)
    for row_x, row_z, n_t, sc in [(-5.1, 1.65, 7, 1.05), (-7.0, 0.48, 8, 1.12)]:
        for i in range(n_t):
            ty = -8.6 + i * (17.2 / max(1, n_t - 1)) + rng.uniform(-0.18, 0.18)
            tx = row_x + rng.uniform(-0.20, 0.20)
            tz = row_z + rng.uniform(-0.14, 0.16)
            _add_tetrapod(bm, (tx, ty, tz), scale=sc,
                          rot_euler=(rng.uniform(-0.4, 0.4), rng.uniform(-0.4, 0.4), rng.uniform(0, 6.28)),
                          mat_idx=IDX["concrete_sea"])

    # 4. Bolted twin-horn naval mooring bollards & harbor-side steel quay ladder
    for by in (-6.5, 0.0, 6.5):
        _add_twin_bollard(bm, 2.75, by, 2.45, IDX["steel_dark"])
    for ly in (-0.24, 0.24):
        add_tube(bm, (3.68, ly, -0.3), (3.68, ly, 2.45), 0.028, 8, IDX["steel_dark"])
    for kz in range(8):
        add_tube(bm, (3.68, -0.24, -0.1 + kz * 0.34), (3.68, 0.24, -0.1 + kz * 0.34), 0.020, 6, IDX["steel_galv"])

    finalize_mesh_obj("Breakwater_Straight_Mesh", bm, mats, parent=root, uv_scale=0.14)
    create_empty("Snap_South", location=(0.0, -10.0, 0.0), parent=root, size=1.0)
    create_empty("Snap_North", location=(0.0, 10.0, 0.0), parent=root, size=1.0)
    return root


def build_breakwater_endcap(parent_loc=(0, 0, 0)):
    md = get_maritime_materials()
    mnames = ["concrete_sea", "rock_rubble", "steel_dark", "steel_galv", "buoy_red", "white_paint", "buoy_yellow", "beacon_red"]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("breakwater_endcap_Root", location=parent_loc)
    bm = bmesh.new()

    # 1. Clean transition neck (Y=0..+4.2m) seamlessly matching straight deck + rounded concrete pierhead!
    core_prof = [(-9.4, -3.5), (5.6, -3.5), (3.8, 1.8), (-4.0, 2.2)]
    _add_trapezoid_prism_y(bm, 0.0, 4.2, core_prof, mat_idx=IDX["rock_rubble"], cap_y0=False, cap_y1=True)
    cap_prof = [(-3.6, 1.9), (3.6, 1.9), (3.6, 2.45), (-1.4, 2.45), (-1.4, 3.85), (-3.2, 3.85), (-3.6, 2.8)]
    _add_trapezoid_prism_y(bm, 0.0, 4.2, cap_prof, mat_idx=IDX["concrete_sea"], cap_y0=False, cap_y1=True)
    add_box(bm, (3.42, 2.1, 2.47), (0.22, 4.2, 0.04), mat_idx=IDX["buoy_yellow"])

    # Rounded armored headland nose (center Y = +4.5m, raised 0.04m above parapet top — ZERO coplanar Z-fighting!)
    add_cylinder(bm, (-0.4, 4.5, -0.7), 8.8, 5.4, 5.6, segments=22, mat_idx=IDX["rock_rubble"])
    add_cylinder(bm, (0.0, 4.5, 2.49), 4.6, 4.4, 2.80, segments=22, mat_idx=IDX["concrete_sea"])

    # Wrapped quarry armor boulders + smooth non-clipping tetrapod armor ring around the rounded seaward nose!
    rng = np.random.default_rng(839)
    for k in range(10):
        ang = math.radians(-18.0 + k * 23.0)
        for r_ring, z_ring, sc in [(5.7, 1.55, 1.06), (7.5, 0.45, 1.14)]:
            tx = -0.4 - math.sin(ang) * r_ring
            ty = 4.5 + math.cos(ang) * r_ring
            add_sphere(bm, (tx, ty, z_ring - 0.55), 0.95, u_segs=7, v_segs=5, mat_idx=IDX["rock_rubble"], scale=(1.1, 1.1, 0.7))
            _add_tetrapod(bm, (tx, ty, z_ring + rng.uniform(-0.12, 0.12)), scale=sc,
                          rot_euler=(rng.uniform(-0.4, 0.4), rng.uniform(-0.4, 0.4), rng.uniform(0, 6.28)),
                          mat_idx=IDX["concrete_sea"])

    # 2. Port-entry navigation beacon tower on pierhead w/ COMPLETE continuous gallery railings, ladder, door & caged lantern!
    bx, by, bz = 0.0, 4.5, 3.85
    add_cylinder(bm, (bx, by, bz + 0.25), 1.45, 1.32, 0.50, segments=16, mat_idx=IDX["concrete_sea"])
    add_cylinder(bm, (bx, by, bz + 1.85), 0.92, 0.72, 2.80, segments=20, mat_idx=IDX["buoy_red"])
    add_cylinder(bm, (bx, by, bz + 3.85), 0.72, 0.62, 1.20, segments=20, mat_idx=IDX["white_paint"])
    add_cylinder(bm, (bx, by, bz + 4.95), 0.62, 0.54, 1.00, segments=20, mat_idx=IDX["buoy_red"])
    # Watertight steel access door & vertical climb ladder on leeward (+X) shaft face
    add_box(bm, (bx + 0.88, by, bz + 1.25), (0.14, 0.72, 1.45), mat_idx=IDX["steel_dark"])
    for dy_l in (-0.18, 0.18):
        add_tube(bm, (bx + 0.82, by + dy_l, bz + 1.95), (bx + 0.62, by + dy_l, bz + 5.52), 0.022, 6, IDX["steel_galv"])
    for kz in range(9):
        t = kz / 8.0
        lx = bx + 0.82 - t * 0.20
        lz = bz + 2.15 + t * 3.25
        add_tube(bm, (lx, by - 0.18, lz), (lx, by + 0.18, lz), 0.016, 6, IDX["steel_galv"])

    # Top gallery deck + COMPLETE continuous top rail, mid rail, toe kickplate & 10 posts!
    gal_z = bz + 5.52
    add_cylinder(bm, (bx, by, gal_z), 1.12, 1.12, 0.14, segments=20, mat_idx=IDX["steel_dark"])
    n_p = 10
    r_p = 1.04
    for k in range(n_p):
        a0 = (k / n_p) * 2.0 * math.pi
        a1 = ((k + 1) / n_p) * 2.0 * math.pi
        p0 = (bx + math.cos(a0) * r_p, by + math.sin(a0) * r_p)
        p1 = (bx + math.cos(a1) * r_p, by + math.sin(a1) * r_p)
        add_cylinder(bm, (p0[0], p0[1], gal_z + 0.52), 0.026, 0.026, 0.96, segments=6, mat_idx=IDX["steel_galv"])
        add_tube(bm, (p0[0], p0[1], gal_z + 0.98), (p1[0], p1[1], gal_z + 0.98), 0.028, 6, IDX["steel_galv"])
        add_tube(bm, (p0[0], p0[1], gal_z + 0.52), (p1[0], p1[1], gal_z + 0.52), 0.020, 6, IDX["steel_galv"])
        add_tube(bm, (p0[0], p0[1], gal_z + 0.12), (p1[0], p1[1], gal_z + 0.12), 0.032, 6, IDX["steel_dark"])

    # Caged Fresnel port-entry beacon lantern
    add_cylinder(bm, (bx, by, gal_z + 0.42), 0.36, 0.32, 0.68, segments=16, mat_idx=IDX["steel_dark"])
    add_cylinder(bm, (bx, by, gal_z + 0.96), 0.26, 0.24, 0.44, segments=16, mat_idx=IDX["beacon_red"])
    add_cylinder(bm, (bx, by, gal_z + 1.26), 0.32, 0.08, 0.16, segments=16, mat_idx=IDX["steel_dark"])
    for k in range(6):
        a = (k / 6.0) * 2.0 * math.pi
        add_tube(bm, (bx + math.cos(a) * 0.29, by + math.sin(a) * 0.29, gal_z + 0.72),
                 (bx + math.cos(a) * 0.28, by + math.sin(a) * 0.28, gal_z + 1.22), 0.014, 6, IDX["steel_galv"])

    finalize_mesh_obj("Breakwater_Endcap_Mesh", bm, mats, parent=root, uv_scale=0.14)
    create_empty("Snap_Attach", location=(0.0, 0.0, 0.0), parent=root, size=1.0)
    create_empty("Beacon_Light", location=(bx, by, gal_z + 0.96), parent=root, size=0.6)
    return root


if __name__ == "__main__":
    clear_scene()
    r1 = build_breakwater_straight()
    export_gltf(r1, os.path.join(OUT_DIR, "breakwater_straight_20m.gltf"))

    clear_scene()
    r2 = build_breakwater_endcap()
    export_gltf(r2, os.path.join(OUT_DIR, "breakwater_endcap.gltf"))

    clear_scene()
    build_breakwater_straight(parent_loc=(0, -10.0, 0))
    build_breakwater_straight(parent_loc=(0, 10.0, 0))
    build_breakwater_endcap(parent_loc=(0, 20.0, 0))
    setup_ocean_studio(samples=48, res=(1280, 800), ocean_z=0.0)
    render_camera("Cam_Breakwater", loc=(-32.0, 36.0, 18.0), target=(0.0, 12.0, 2.8), lens=36.0,
                  out_png=os.path.join(ARTIFACT_DIR, "maritime_3_breakwater.png"))
