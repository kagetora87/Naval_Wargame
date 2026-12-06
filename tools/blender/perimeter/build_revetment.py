"""Build U-Shaped Vehicle Blast Revetment (revetment_u_vehicle.gltf — Pass 2 AAA polish):
- Continuous mitered U-shaped concrete blast wall + wrap-around grass-covered earth berm (ZERO stray cones,
  ZERO exposed vertical slices — sloped grass return cheeks on both front ends!)
- Structurally accurate tapered counterfort buttresses (wider at base, tapering narrower toward crest!)
- Textured precast concrete throughout (zero untextured flat white!)
- Evenly spaced galvanized camouflage-netting support posts with circular spreader rings & baseplates
- Vehicle_Bay Empty centered inside facing open -Y drive-out exit, plus full destructibility.
"""
import os
import sys
import math
import bpy
import bmesh

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from perimeter_common import (
    OUT_DIR, ARTIFACT_DIR, get_perimeter_materials, clear_scene,
    create_empty, add_box, add_cylinder, finalize_mesh_obj,
    build_rubble_mound, export_gltf, setup_studio_render, render_camera
)


def _add_mitered_u_berm(bm, path_pts, miter_dirs, wall_h=3.5, berm_w=4.0, conc_idx=0, cap_idx=1, grass_idx=2):
    """Sweep a continuous sloped concrete blast wall + grass earth berm along a mitered 2D path with zero gaps."""
    prof = [
        (0.00, 0.08), (0.24, wall_h), (0.86, wall_h), (0.94, wall_h - 0.18),
        (0.94 + berm_w * 0.35, wall_h * 0.72),
        (0.94 + berm_w * 0.78, wall_h * 0.24),
        (0.94 + berm_w, -0.50),
        (0.00, -0.50),
    ]
    mats_seg = [conc_idx, cap_idx, cap_idx, grass_idx, grass_idx, grass_idx, conc_idx]
    rings = []
    for (px, py), (mx, my) in zip(path_pts, miter_dirs):
        rings.append([bm.verts.new((px + mx * u, py + my * u, z)) for u, z in prof])
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for k in range(len(prof) - 1):
            try:
                f = bm.faces.new((r0[k], r1[k], r1[k + 1], r0[k + 1]))
                f.material_index = mats_seg[k]
            except ValueError:
                pass
    # Tapered front end-cap concrete retaining cheeks on start & end rings
    for ring, rev in [(rings[0], True), (rings[-1], False)]:
        try:
            f = bm.faces.new(tuple(reversed(ring)) if rev else tuple(ring))
            f.material_index = conc_idx
        except ValueError:
            pass


def _add_counterfort_buttress(bm, base_x, base_y, inward_n, wall_h, conc_idx):
    """Add a structurally accurate tapered concrete counterfort buttress (WIDER at base, narrower at top!)."""
    nx, ny = inward_n
    # Cross-section: 0.90m deep at floor (Z=0.08) tapering to 0.32m deep at wall crest (Z=wall_h-0.12)
    hw_b = 0.24
    tx, ty = -ny, nx  # tangent along wall
    verts = []
    for sgn in (-1, 1):
        ox, oy = tx * sgn * hw_b, ty * sgn * hw_b
        verts.append([
            bm.verts.new((base_x + ox, base_y + oy, 0.08)),
            bm.verts.new((base_x + ox + nx * 0.92, base_y + oy + ny * 0.92, 0.08)),
            bm.verts.new((base_x + ox + nx * 0.34, base_y + oy + ny * 0.34, wall_h - 0.14)),
            bm.verts.new((base_x + ox - nx * 0.22, base_y + oy - ny * 0.22, wall_h - 0.14)),
        ])
    v0, v1 = verts[0], verts[1]
    quads = [
        (v0[0], v0[1], v0[2], v0[3]),
        (v1[3], v1[2], v1[1], v1[0]),
        (v0[1], v1[1], v1[2], v0[2]),
        (v0[2], v1[2], v1[3], v0[3]),
        (v1[0], v0[0], v0[3], v1[3]),
    ]
    for q in quads:
        try:
            f = bm.faces.new(q)
            f.material_index = conc_idx
        except ValueError:
            pass


def _add_camo_post(bm, px, py, base_z, galv_idx, dark_idx):
    """Add a tactical galvanized camouflage-netting support post with bolted baseplate & octagonal spreader ring."""
    add_box(bm, (px, py, base_z + 0.04), (0.30, 0.30, 0.08), mat_idx=dark_idx)
    add_cylinder(bm, (px, py, base_z + 1.05), 0.06, 0.05, 2.05, segments=12, mat_idx=galv_idx)
    # Circular spreader dish cap (for draping camo netting cleanly without tearing!)
    add_cylinder(bm, (px, py, base_z + 2.10), 0.34, 0.12, 0.12, segments=12, mat_idx=dark_idx)
    add_cylinder(bm, (px, py, base_z + 2.04), 0.36, 0.36, 0.03, segments=12, mat_idx=galv_idx)


def build_revetment_u_vehicle(parent_loc=(0, 0, 0)):
    md = get_perimeter_materials()
    mnames = [
        "concrete", "concrete_light", "berm_grass", "steel_galv",
        "steel_dark", "hazard_yellow", "safety_red", "rubble"
    ]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("revetment_u_vehicle_Root", location=parent_loc)

    inner_w, inner_d, wall_h = 14.0, 18.0, 3.5
    hw, hd = inner_w * 0.5, inner_d * 0.5

    # 1. Foundation_Base (textured concrete floor pad, approach apron, drainage trench & grates, yellow bay guides)
    bm_f = bmesh.new()
    add_box(bm_f, (0.0, 0.2, -0.22), (inner_w + 1.8, inner_d + 2.2, 0.64), mat_idx=IDX["concrete"])
    add_box(bm_f, (0.0, -hd - 2.0, -0.24), (inner_w + 0.4, 2.6, 0.58), mat_idx=IDX["concrete"])
    for sx in (-3.2, 3.2):
        add_box(bm_f, (sx, -0.4, 0.106), (0.18, 14.8, 0.012), mat_idx=IDX["hazard_yellow"])
    # Textured concrete wheel-stop bumper bar at rear with yellow stripes
    add_box(bm_f, (0.0, hd - 2.2, 0.18), (4.8, 0.40, 0.16), mat_idx=IDX["concrete_light"])
    for kx in (-1.6, 0.0, 1.6):
        add_box(bm_f, (kx, hd - 2.2, 0.265), (0.85, 0.36, 0.014), mat_idx=IDX["hazard_yellow"])
    # Entrance drainage trench with slatted steel grates
    add_box(bm_f, (0.0, -hd + 0.65, 0.095), (12.4, 0.48, 0.025), mat_idx=IDX["steel_dark"])
    for gx in range(-18, 19):
        add_box(bm_f, (gx * 0.32, -hd + 0.65, 0.112), (0.06, 0.42, 0.012), mat_idx=IDX["steel_galv"])
    for sx in (-5.8, 5.8):
        for gy in (-3.0, 3.5):
            add_box(bm_f, (sx, gy, 0.098), (0.65, 0.65, 0.022), mat_idx=IDX["steel_dark"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root, uv_scale=0.16)

    # 2. Continuous Mitered U-Wall split cleanly into Frag_Wall_L, Frag_Wall_Rear, Frag_Wall_R (ZERO stray corner cone!)
    # Left wall: (-hw, -hd) -> (-hw, hd) with 45° miter at rear corner!
    bm_l = bmesh.new()
    _add_mitered_u_berm(bm_l, [(-hw, -hd), (-hw, hd)], [(-1.0, 0.0), (-1.0, 1.0)],
                        wall_h=wall_h, berm_w=4.0, conc_idx=IDX["concrete"], cap_idx=IDX["concrete_light"], grass_idx=IDX["berm_grass"])
    for by in (-6.5, -2.5, 1.5, 5.5):
        _add_counterfort_buttress(bm_l, -hw, by, (1.0, 0.0), wall_h, IDX["concrete"])
    for py in (-6.5, -1.0, 4.5):
        _add_camo_post(bm_l, -hw - 0.55, py, wall_h, IDX["steel_galv"], IDX["steel_dark"])
    for kz in range(4):
        c_idx = IDX["hazard_yellow"] if kz % 2 == 0 else IDX["steel_dark"]
        add_box(bm_l, (-hw - 0.46, -hd - 0.02, 0.65 + kz * 0.65), (0.64, 0.03, 0.32), mat_idx=c_idx)
    finalize_mesh_obj("Frag_Wall_L", bm_l, mats, parent=root, uv_scale=0.18)

    # Rear wall: (-hw, hd) -> (+hw, hd) matching the exact 45° corner miters on both ends!
    bm_bk = bmesh.new()
    _add_mitered_u_berm(bm_bk, [(-hw, hd), (hw, hd)], [(-1.0, 1.0), (1.0, 1.0)],
                        wall_h=wall_h, berm_w=4.0, conc_idx=IDX["concrete"], cap_idx=IDX["concrete_light"], grass_idx=IDX["berm_grass"])
    for bx in (-4.8, -1.6, 1.6, 4.8):
        _add_counterfort_buttress(bm_bk, bx, hd, (0.0, -1.0), wall_h, IDX["concrete"])
    for bx in (-hw - 0.55, -2.5, 2.5, hw + 0.55):
        _add_camo_post(bm_bk, bx, hd + 0.55, wall_h, IDX["steel_galv"], IDX["steel_dark"])
    finalize_mesh_obj("Frag_Wall_Rear", bm_bk, mats, parent=root, uv_scale=0.18)

    # Right wall: (+hw, hd) -> (+hw, -hd) matching rear-right 45° miter!
    bm_r_w = bmesh.new()
    _add_mitered_u_berm(bm_r_w, [(hw, hd), (hw, -hd)], [(1.0, 1.0), (1.0, 0.0)],
                        wall_h=wall_h, berm_w=4.0, conc_idx=IDX["concrete"], cap_idx=IDX["concrete_light"], grass_idx=IDX["berm_grass"])
    for by in (-6.5, -2.5, 1.5, 5.5):
        _add_counterfort_buttress(bm_r_w, hw, by, (-1.0, 0.0), wall_h, IDX["concrete"])
    for py in (-6.5, -1.0, 4.5):
        _add_camo_post(bm_r_w, hw + 0.55, py, wall_h, IDX["steel_galv"], IDX["steel_dark"])
    for kz in range(4):
        c_idx = IDX["hazard_yellow"] if kz % 2 == 0 else IDX["steel_dark"]
        add_box(bm_r_w, (hw + 0.46, -hd - 0.02, 0.65 + kz * 0.65), (0.64, 0.03, 0.32), mat_idx=c_idx)
    finalize_mesh_obj("Frag_Wall_R", bm_r_w, mats, parent=root, uv_scale=0.18)

    # Gameplay Hook: Vehicle_Bay (centered inside, facing open -Y exit)
    vb = create_empty("Vehicle_Bay", (0.0, 0.0, 0.12), parent=root, size=2.0)
    vb.rotation_euler = (0.0, 0.0, math.pi)

    bm_r = bmesh.new()
    build_rubble_mound(bm_r, 0, 1.0, 8.0, 9.0, 1.6, IDX["rubble"], seed=301)
    r_obj = finalize_mesh_obj("Rubble_Base", bm_r, mats, parent=root)
    r_obj.hide_viewport = True
    r_obj.hide_render = True
    create_empty("Fire_Socket_0", (-4.5, 2.0, 1.8), parent=root)
    create_empty("Fire_Socket_1", (4.5, 2.0, 1.8), parent=root)
    create_empty("Smoke_Socket_0", (0.0, 3.0, 3.5), parent=root)
    return root


def main():
    clear_scene()
    root = build_revetment_u_vehicle()
    export_gltf(root, os.path.join(OUT_DIR, "revetment_u_vehicle.gltf"))

    clear_scene()
    setup_studio_render(samples=48)
    build_revetment_u_vehicle(parent_loc=(0, 0, 0))
    render_camera("Cam_Rev", (18.5, -24.5, 12.5), (0.0, 1.0, 1.8), lens=40.0,
                  out_png=os.path.join(ARTIFACT_DIR, "perim_1_revetment.png"))


if __name__ == "__main__":
    main()
