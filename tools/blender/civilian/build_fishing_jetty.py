"""Build Modular 20m Weathered Timber Fishing Jetty (Pass 2 AAA polish):
- Solid weather-tight boathouse shack (full gable walls & soffit under corrugated roof — ZERO hollow top void!)
  with mullioned glazed window, sliding door, dock lantern & wall-mounted orange lifebuoy
- Open-weave alpha-tested knotted fishing net (fishnet_rgba.png) with perimeter rope & orange cork floats
- Dry weathered timber bollards with steel caps (ZERO green wet algae on dry deck, ZERO prop clipping!)
- Under-pier diagonal X-braces framed strictly BETWEEN outer pilings (ZERO braces jutting into open air!)
- Moor_Point_1 (-4.95, 0.5, 0.0) & Moor_Point_2 (+4.95, 0.5, 0.0) waterline anchors for harbor_tug_small.gltf.
"""
import os
import sys
import math
import numpy as np
import bpy
import bmesh

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from civilian_common import (
    OUT_DIR, ARTIFACT_DIR, get_civilian_materials, clear_scene,
    create_empty, add_box, add_cylinder, add_beam, add_torus_tire,
    finalize_mesh_obj, build_rubble_mound, export_gltf, setup_studio_render, render_camera
)


def _add_cleat(bm, x, y, z, rot_z, dark_idx):
    add_box(bm, (x, y, z + 0.025), (0.36, 0.16, 0.045), mat_idx=dark_idx, rot_euler=(0, 0, rot_z))
    add_cylinder(bm, (x, y, z + 0.10), 0.04, 0.04, 0.13, segments=10, mat_idx=dark_idx)
    add_box(bm, (x, y, z + 0.18), (0.48, 0.08, 0.07), mat_idx=dark_idx, rot_euler=(0, 0, rot_z))


def _add_fish_crate(bm, cx, cy, cz, rot_z, col_idx, dark_idx):
    """Add a realistic ribbed plastic fish crate with corner reinforcement posts & open top rim."""
    add_box(bm, (cx, cy, cz + 0.17), (0.72, 0.48, 0.32), mat_idx=col_idx, rot_euler=(0, 0, rot_z))
    add_box(bm, (cx, cy, cz + 0.34), (0.76, 0.52, 0.045), mat_idx=col_idx, rot_euler=(0, 0, rot_z))
    add_box(bm, (cx, cy, cz + 0.355), (0.62, 0.38, 0.02), mat_idx=dark_idx, rot_euler=(0, 0, rot_z))
    # Molded vertical side ribs
    ca, sa = math.cos(rot_z), math.sin(rot_z)
    for rx in (-0.34, 0.0, 0.34):
        for ry in (-0.24, 0.24):
            px = cx + rx * ca - ry * sa
            py = cy + rx * sa + ry * ca
            add_box(bm, (px, py, cz + 0.17), (0.04, 0.03, 0.32), mat_idx=col_idx, rot_euler=(0, 0, rot_z))


def _add_fuel_drum(bm, cx, cy, cz, drum_idx, dark_idx):
    add_cylinder(bm, (cx, cy, cz + 0.45), 0.29, 0.29, 0.90, segments=18, mat_idx=drum_idx)
    for hz in (0.04, 0.32, 0.60, 0.88):
        add_cylinder(bm, (cx, cy, cz + hz), 0.305, 0.305, 0.035, segments=18, mat_idx=dark_idx)
    add_cylinder(bm, (cx + 0.12, cy + 0.08, cz + 0.915), 0.035, 0.035, 0.03, segments=10, mat_idx=dark_idx)


def _add_open_draped_fishnet(bm, x0, y0, z_top, width, drop_h, net_idx, rope_idx, float_idx):
    """Add a realistic double-sided ALPHA-TESTED knotted fishing net with gravity folds, edge rope & cork floats!"""
    uv_layer = bm.loops.layers.uv.verify()
    nx, nz = 12, 8
    verts = []
    for iz in range(nz + 1):
        row = []
        v = iz / nz
        vz = z_top - v * drop_h
        for ix in range(nx + 1):
            u = ix / nx
            vy = y0 + (u - 0.5) * width
            # Natural gravity drape & folded bunching
            vx = x0 + 0.10 * math.sin(v * math.pi) + 0.11 * math.sin(u * 5.0 * math.pi + v * 1.8) * (0.25 + 0.75 * v)
            row.append(bm.verts.new((vx, vy, vz)))
        verts.append(row)
    for iz in range(nz):
        for ix in range(nx):
            u0, u1 = (ix / nx) * 2.2, ((ix + 1) / nx) * 2.2
            v0, v1 = (iz / nz) * 1.6, ((iz + 1) / nz) * 1.6
            for quad, uvs in [
                ((verts[iz][ix], verts[iz][ix + 1], verts[iz + 1][ix + 1], verts[iz + 1][ix]),
                 [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]),
                ((verts[iz][ix + 1], verts[iz][ix], verts[iz + 1][ix], verts[iz + 1][ix + 1]),
                 [(u1, v0), (u0, v0), (u0, v1), (u1, v1)]),
            ]:
                try:
                    f = bm.faces.new(quad)
                    f.material_index = net_idx
                    for loop, uv in zip(f.loops, uvs):
                        loop[uv_layer].uv = uv
                except ValueError:
                    pass
    # Cork floats strung along the top drying edge + weighted rope along bottom!
    for k in range(7):
        fy = y0 - width * 0.44 + (k / 6.0) * (width * 0.88)
        add_cylinder(bm, (x0 + 0.05, fy, z_top - 0.02), 0.055, 0.055, 0.12, segments=10,
                     mat_idx=float_idx, rot_euler=(math.pi * 0.5, 0, 0))
    add_cylinder(bm, (x0 + 0.04, y0, z_top - drop_h), 0.028, 0.028, width, segments=8,
                 mat_idx=rope_idx, rot_euler=(math.pi * 0.5, 0, 0))


def build_fishing_jetty_wood(parent_loc=(0, 0, 0)):
    md = get_civilian_materials()
    mnames = [
        "wood", "piling", "wood_dark", "corrug_rust", "steel_dark", "steel_galv",
        "crate_blue", "crate_orange", "drum_rust", "net_tan", "fishnet", "glass", "lantern_glow", "rubble"
    ]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("fishing_jetty_wood_Root", location=parent_loc)

    L, W = 20.0, 4.2
    deck_z = 1.35

    # 1. Foundation_Pilings (Barnacle-stained pilings below deck + dry weathered timber bollard tops + cleanly framed X-braces!)
    bm_p = bmesh.new()
    bent_ys = [-9.2, -6.0, -2.8, 0.4, 3.6, 6.8, 9.4]
    for by in bent_ys:
        for sx in (-1.85, 0.0, 1.85):
            # Below-deck barnacle-stained piling (-4.5m seabed up to deck_z - 0.12m)
            top_p = deck_z - 0.12
            bot_p = -4.5
            add_cylinder(bm_p, (sx, by, 0.5 * (top_p + bot_p)), 0.21, 0.18, top_p - bot_p, segments=14, mat_idx=IDX["piling"])
            # Clean dry weathered timber mooring bollards ONLY at outer front & mid bents (clear of boathouse & props!)
            if abs(sx) > 1.0 and by in (-2.8, 3.6, 9.4):
                add_cylinder(bm_p, (sx, by, deck_z + 0.36), 0.175, 0.165, 0.72, segments=14, mat_idx=IDX["wood_dark"])
                add_cylinder(bm_p, (sx, by, deck_z + 0.74), 0.17, 0.14, 0.05, segments=14, mat_idx=IDX["steel_dark"])
        # Transverse pile-cap timber girder & diagonal X-bracing framed STRICTLY BETWEEN (-1.85 .. +1.85)!
        add_box(bm_p, (0.0, by, deck_z - 0.24), (W + 0.08, 0.26, 0.26), mat_idx=IDX["wood_dark"])
        add_beam(bm_p, (-1.75, by, 0.18), (1.75, by, deck_z - 0.26), 0.13, mat_idx=IDX["wood_dark"])
        add_beam(bm_p, (1.75, by, 0.18), (-1.75, by, deck_z - 0.26), 0.13, mat_idx=IDX["wood_dark"])
    for sx in (-1.65, -0.55, 0.55, 1.65):
        add_box(bm_p, (sx, 0.0, deck_z - 0.08), (0.18, L, 0.16), mat_idx=IDX["wood_dark"])
    finalize_mesh_obj("Foundation_Pilings", bm_p, mats, parent=root, uv_scale=0.30)

    # 2. Frag_Deck (Individual weathered planks, cleats, ribbed fish crates, rusted fuel drums & alpha-tested draped fishnet!)
    bm_d = bmesh.new()
    rng = np.random.default_rng(501)
    n_planks = 56
    plank_w = L / n_planks
    for i in range(n_planks):
        py = -L * 0.5 + (i + 0.5) * plank_w
        dz = rng.uniform(-0.007, 0.009)
        add_box(bm_d, (0.0, py, deck_z + 0.04 + dz), (W, plank_w - 0.03, 0.075), mat_idx=IDX["wood"])
    for sx in (-W * 0.5 + 0.12, W * 0.5 - 0.12):
        add_box(bm_d, (sx, 0.0, deck_z + 0.13), (0.18, L, 0.12), mat_idx=IDX["wood_dark"])
    for cy in (-4.2, 0.4, 6.8):
        _add_cleat(bm_d, -W * 0.5 + 0.14, cy, deck_z + 0.18, math.pi * 0.5, IDX["steel_dark"])
        _add_cleat(bm_d, W * 0.5 - 0.14, cy, deck_z + 0.18, math.pi * 0.5, IDX["steel_dark"])

    # Stacked ribbed plastic fish crates
    _add_fish_crate(bm_d, -1.25, 1.6, deck_z + 0.08, 0.12, IDX["crate_blue"], IDX["steel_dark"])
    _add_fish_crate(bm_d, -1.22, 1.62, deck_z + 0.44, -0.05, IDX["crate_blue"], IDX["steel_dark"])
    _add_fish_crate(bm_d, -1.28, 2.35, deck_z + 0.08, -0.18, IDX["crate_orange"], IDX["steel_dark"])
    _add_fish_crate(bm_d, 1.25, 7.6, deck_z + 0.08, 0.25, IDX["crate_orange"], IDX["steel_dark"])
    _add_fish_crate(bm_d, 1.22, 7.62, deck_z + 0.44, 0.08, IDX["crate_blue"], IDX["steel_dark"])

    # Rusted 55-gallon steel fuel drums (using real weathered rust PBR!)
    _add_fuel_drum(bm_d, 1.32, -3.7, deck_z + 0.08, IDX["drum_rust"], IDX["steel_dark"])
    _add_fuel_drum(bm_d, 1.38, -3.0, deck_z + 0.08, IDX["drum_rust"], IDX["steel_dark"])
    _add_fuel_drum(bm_d, -1.32, 8.2, deck_z + 0.08, IDX["drum_rust"], IDX["steel_dark"])

    # Timber drying rack + ALPHA-TESTED open-weave knotted fishing net with orange cork floats!
    for ry in (4.1, 6.5):
        add_cylinder(bm_d, (1.58, ry, deck_z + 0.85), 0.06, 0.05, 1.60, segments=10, mat_idx=IDX["wood_dark"])
    add_cylinder(bm_d, (1.58, 5.3, deck_z + 1.58), 0.045, 0.045, 2.65, segments=10,
                 mat_idx=IDX["wood_dark"], rot_euler=(math.pi * 0.5, 0, 0))
    _add_open_draped_fishnet(bm_d, 1.58, 5.3, deck_z + 1.55, 2.2, 1.42, IDX["fishnet"], IDX["net_tan"], IDX["crate_orange"])
    add_torus_tire(bm_d, (-1.15, 6.2, deck_z + 0.14), major_r=0.32, minor_r=0.07, seg_u=16, seg_v=8, mat_idx=IDX["net_tan"])
    finalize_mesh_obj("Frag_Deck", bm_d, mats, parent=root, custom_uv=True)

    # 3. Frag_Boathouse (100% weather-tight solid corrugated boathouse shack — ZERO hollow roof gap! Glazed window & wall-mounted lifebuoy!)
    bm_bh = bmesh.new()
    bx, by = -0.35, -7.2
    bw, bd, bh = 3.2, 4.4, 2.45
    # Main corrugated shack body + solid upper gable infill under sloped roof so ZERO hollow top from ANY angle!
    add_box(bm_bh, (bx, by, deck_z + 0.08 + bh * 0.5), (bw, bd, bh), mat_idx=IDX["corrug_rust"])
    # Pitched gable roof (2 clean slopes + solid triangular front/rear corrugated gable walls + timber fascia!)
    z_eave = deck_z + 0.08 + bh
    ridge_h = 0.72
    pitch = math.atan2(ridge_h, bw * 0.5 + 0.35)
    slope_l = math.hypot(bw * 0.5 + 0.35, ridge_h)
    for side in (-1, 1):
        add_box(bm_bh, (bx + side * (bw * 0.25 + 0.16), by, z_eave + ridge_h * 0.5),
                (slope_l + 0.10, bd + 0.68, 0.14), mat_idx=IDX["corrug_rust"], rot_euler=(0, side * pitch, 0))
    # Solid front (+Y) & rear (-Y) gable end triangles sealing roof 100% weather-tight!
    for sy_g in (-1, 1):
        gy = by + sy_g * (bd * 0.5 - 0.02)
        v0 = bm_bh.verts.new((bx - bw * 0.5, gy, z_eave - 0.02))
        v1 = bm_bh.verts.new((bx + bw * 0.5, gy, z_eave - 0.02))
        v2 = bm_bh.verts.new((bx, gy, z_eave + ridge_h))
        v0b = bm_bh.verts.new((bx - bw * 0.5, gy - sy_g * 0.14, z_eave - 0.02))
        v1b = bm_bh.verts.new((bx + bw * 0.5, gy - sy_g * 0.14, z_eave - 0.02))
        v2b = bm_bh.verts.new((bx, gy - sy_g * 0.14, z_eave + ridge_h))
        for tri in [(v0, v1, v2), (v1b, v0b, v2b)]:
            try:
                f = bm_bh.faces.new(tri if sy_g < 0 else tuple(reversed(tri)))
                f.material_index = IDX["corrug_rust"]
            except ValueError:
                pass
    add_cylinder(bm_bh, (bx, by, z_eave + ridge_h + 0.06), 0.09, 0.09, bd + 0.70, segments=10,
                 mat_idx=IDX["steel_dark"], rot_euler=(math.pi * 0.5, 0, 0))
    # Timber corner posts
    for sx in (-bw * 0.5, bw * 0.5):
        for sy in (-bd * 0.5, bd * 0.5):
            add_box(bm_bh, (bx + sx, by + sy, deck_z + 0.08 + bh * 0.5), (0.14, 0.14, bh + 0.04), mat_idx=IDX["wood_dark"])
    # Sliding wooden barn door facing pier (+Y) + mullioned reflective-glass side window + wall-mounted orange lifebuoy!
    add_box(bm_bh, (bx + 0.15, by + bd * 0.5 + 0.05, deck_z + 1.12), (1.35, 0.08, 1.98), mat_idx=IDX["wood"])
    add_box(bm_bh, (bx + 0.15, by + bd * 0.5 + 0.08, deck_z + 2.18), (2.2, 0.08, 0.08), mat_idx=IDX["steel_dark"])
    # Glazed mullioned window on +X side wall
    add_box(bm_bh, (bx + bw * 0.5 + 0.04, by, deck_z + 1.55), (0.10, 1.10, 0.90), mat_idx=IDX["wood_dark"])
    add_box(bm_bh, (bx + bw * 0.5 + 0.08, by, deck_z + 1.55), (0.04, 0.92, 0.72), mat_idx=IDX["glass"])
    add_box(bm_bh, (bx + bw * 0.5 + 0.10, by, deck_z + 1.55), (0.03, 0.05, 0.72), mat_idx=IDX["wood_dark"])
    add_box(bm_bh, (bx + bw * 0.5 + 0.10, by, deck_z + 1.55), (0.03, 0.92, 0.05), mat_idx=IDX["wood_dark"])
    # Orange lifebuoy mounted cleanly on steel bracket on boathouse front wall (ZERO bollard clipping!)
    add_torus_tire(bm_bh, (bx - 0.95, by + bd * 0.5 + 0.10, deck_z + 1.55), major_r=0.30, minor_r=0.07, seg_u=16, seg_v=8,
                   mat_idx=IDX["crate_orange"], rot_euler=(math.pi * 0.5, 0, 0))
    # Hanging warm maritime lantern on timber bracket
    add_box(bm_bh, (bx + 1.15, by + bd * 0.5 + 0.25, deck_z + 2.12), (0.08, 0.45, 0.08), mat_idx=IDX["steel_dark"])
    add_cylinder(bm_bh, (bx + 1.15, by + bd * 0.5 + 0.42, deck_z + 1.92), 0.10, 0.08, 0.24, segments=10, mat_idx=IDX["lantern_glow"])
    finalize_mesh_obj("Frag_Boathouse", bm_bh, mats, parent=root, uv_scale=0.25)

    # 4. Gameplay Hooks: Moor_Point_1 (-X waterline) & Moor_Point_2 (+X waterline) + Snap_Shore!
    create_empty("Moor_Point_1", (-4.95, 0.5, 0.0), parent=root, size=1.5)
    m2 = create_empty("Moor_Point_2", (4.95, 0.5, 0.0), parent=root, size=1.5)
    m2.rotation_euler = (0.0, 0.0, math.pi)
    create_empty("Snap_Shore", (0.0, -10.0, deck_z), parent=root, size=1.0)

    bm_r = bmesh.new()
    build_rubble_mound(bm_r, 0, -5.0, 2.5, 4.5, 0.9, IDX["rubble"], seed=403)
    r_obj = finalize_mesh_obj("Rubble_Base", bm_r, mats, parent=root)
    r_obj.hide_viewport = True
    r_obj.hide_render = True
    create_empty("Fire_Socket_0", (0, -7.0, deck_z + 1.6), parent=root)
    create_empty("Fire_Socket_1", (0, 3.0, deck_z + 0.6), parent=root)
    create_empty("Smoke_Socket_0", (0, -6.5, deck_z + 3.2), parent=root)
    return root


def main():
    clear_scene()
    root = build_fishing_jetty_wood()
    export_gltf(root, os.path.join(OUT_DIR, "fishing_jetty_wood.gltf"))

    clear_scene()
    setup_studio_render(samples=48, water_mode=True)
    build_fishing_jetty_wood(parent_loc=(0, 0, 0))
    render_camera("Cam_Jetty", (14.5, -13.5, 7.2), (0.0, 0.0, 1.4), lens=38.0,
                  out_png=os.path.join(ARTIFACT_DIR, "civ_2_fishing_jetty.png"))


if __name__ == "__main__":
    main()
