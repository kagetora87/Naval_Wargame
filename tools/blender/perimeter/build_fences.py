"""Build Seamless Modular Military Chain-Link Security Fence Kit (Pass 2 AAA polish):
- fence_straight_20m.gltf & fence_corner_90.gltf
- Fine-scale (~6cm) alpha-tested galvanized chain-link wire mesh panels (NOT giant X-bars!)
- Smooth 14-segment 3D helical concertina razor-wire coils connecting continuously around the 90° corner
- Flush mitered concrete footing curb (exact same 0.22m height & 0.44m width, zero white protruding block)
- Corner diagonal braces anchored directly to adjacent line-post bases with steel rail-end collars & domed post caps.
"""
import os
import sys
import math
import bpy
import bmesh

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from perimeter_common import (
    OUT_DIR, ARTIFACT_DIR, get_perimeter_materials, clear_scene,
    create_empty, add_box, add_cylinder, add_beam, add_concertina_coil,
    finalize_mesh_obj, build_rubble_mound, export_gltf, setup_studio_render, render_camera
)


def _get_fence_mats():
    md = get_perimeter_materials()
    mnames = ["concrete", "concrete_light", "steel_galv", "steel_dark", "chrome", "chainlink", "rubble"]
    return [md[k] for k in mnames], {k: i for i, k in enumerate(mnames)}


def _add_chainlink_panel_quad(bm, p0, p1, z_lo, z_hi, mat_idx):
    """Add a clean double-sided UV-mapped fine chain-link mesh quad between p0 and p1."""
    uv_layer = bm.loops.layers.uv.verify()
    x0, y0 = p0
    x1, y1 = p1
    ln = math.hypot(x1 - x0, y1 - y0)
    h = z_hi - z_lo
    v00 = bm.verts.new((x0, y0, z_lo))
    v10 = bm.verts.new((x1, y1, z_lo))
    v11 = bm.verts.new((x1, y1, z_hi))
    v01 = bm.verts.new((x0, y0, z_hi))
    u_rep = ln * 0.85
    v_rep = h * 0.85
    for quad, uvs in [
        ((v00, v10, v11, v01), [(0, 0), (u_rep, 0), (u_rep, v_rep), (0, v_rep)]),
        ((v10, v00, v01, v11), [(u_rep, 0), (0, 0), (0, v_rep), (u_rep, v_rep)]),
    ]:
        try:
            f = bm.faces.new(quad)
            f.material_index = mat_idx
            for loop, uv in zip(f.loops, uvs):
                loop[uv_layer].uv = uv
        except ValueError:
            pass


def _add_fence_bay(bm, p0, p1, IDX, add_start_post=True, add_end_post=False, y_arm_dir=None):
    """Build a 2.5m modular chain-link security fence bay with fine alpha-tested mesh, Y-top barbed wire & concertina coil."""
    x0, y0 = p0
    x1, y1 = p1
    dx, dy = x1 - x0, y1 - y0
    ln = math.hypot(dx, dy)
    if ln < 0.1:
        return
    ux, uy = dx / ln, dy / ln
    nx, ny = -uy, ux
    ang = math.atan2(dy, dx)
    mx, my = 0.5 * (x0 + x1), 0.5 * (y0 + y1)

    fh = 2.45
    base_z = 0.22

    # Horizontal tension rails (bottom, mid, top)
    for rz in (base_z + 0.08, base_z + fh * 0.5, base_z + fh):
        add_box(bm, (mx, my, rz), (ln, 0.044, 0.044), mat_idx=IDX["steel_galv"], rot_euler=(0, 0, ang))

    # Fine-scale (~6cm diamond) alpha-tested galvanized chain-link mesh panel!
    _add_chainlink_panel_quad(bm, p0, p1, base_z + 0.08, base_z + fh, IDX["chainlink"])

    # Angled Y-top 3-strand barbed wire + smooth 14-segment 3D concertina razor-wire coil!
    y_z0 = base_z + fh
    y_z1 = y_z0 + 0.44
    y_off = 0.34
    for sgn in (-1, 1):
        for frac in (0.50, 0.78, 1.0):
            ox, oy = nx * sgn * y_off * frac, ny * sgn * y_off * frac
            oz = y_z0 + (y_z1 - y_z0) * frac
            add_beam(bm, (x0 + ox, y0 + oy, oz), (x1 + ox, y1 + oy, oz), 0.012, mat_idx=IDX["chrome"])
    add_concertina_coil(bm, (x0, y0, y_z0 + 0.24), (x1, y1, y_z0 + 0.24),
                        radius=0.22, coils_per_m=2.2, wire_w=0.015, mat_idx=IDX["chrome"])

    post_list = []
    if add_start_post:
        post_list.append((x0, y0))
    if add_end_post:
        post_list.append((x1, y1))
    anx, any_ = y_arm_dir if y_arm_dir is not None else (nx, ny)
    for px, py in post_list:
        add_cylinder(bm, (px, py, base_z + fh * 0.5), 0.046, 0.046, fh, segments=12, mat_idx=IDX["steel_galv"])
        # Domed steel post cap + bolted baseplate flange
        add_cylinder(bm, (px, py, base_z + fh + 0.03), 0.056, 0.028, 0.06, segments=12, mat_idx=IDX["steel_dark"])
        add_box(bm, (px, py, base_z + 0.02), (0.20, 0.20, 0.045), mat_idx=IDX["steel_dark"], rot_euler=(0, 0, ang))
        # Angled Y-top double outrigger arms with collar bracket
        for sgn in (-1, 1):
            add_beam(bm, (px, py, y_z0 - 0.02), (px + anx * sgn * y_off, py + any_ * sgn * y_off, y_z1),
                     0.036, mat_idx=IDX["steel_galv"])


def _add_open_curb(bm, p0, p1, IDX):
    """Add a continuous concrete footing curb (-0.35m skirt to +0.22m top) with OPEN end-caps for zero-seam tiling."""
    x0, y0 = p0
    x1, y1 = p1
    dx, dy = x1 - x0, y1 - y0
    ln = math.hypot(dx, dy)
    ux, uy = dx / ln, dy / ln
    nx, ny = -uy, ux
    prof = [(-0.24, -0.35), (-0.22, 0.16), (-0.16, 0.22), (0.16, 0.22), (0.22, 0.16), (0.24, -0.35)]
    r0 = [bm.verts.new((x0 + nx * u, y0 + ny * u, z)) for u, z in prof]
    r1 = [bm.verts.new((x1 + nx * u, y1 + ny * u, z)) for u, z in prof]
    for k in range(len(prof) - 1):
        try:
            f = bm.faces.new((r0[k], r1[k], r1[k + 1], r0[k + 1]))
            f.material_index = IDX["concrete_light"] if k == 2 else IDX["concrete"]
        except ValueError:
            pass


def build_fence_straight_20m(parent_loc=(0, 0, 0)):
    mats, IDX = _get_fence_mats()
    root = create_empty("fence_straight_20m_Root", location=parent_loc)

    bm_f = bmesh.new()
    _add_open_curb(bm_f, (-10.0, 0.0), (10.0, 0.0), IDX)
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root, uv_scale=0.25)

    bm_p = bmesh.new()
    for i in range(8):
        x0 = -10.0 + i * 2.5
        _add_fence_bay(bm_p, (x0, 0.0), (x0 + 2.5, 0.0), IDX, add_start_post=True, add_end_post=False)
    finalize_mesh_obj("Frag_Fence_Panel", bm_p, mats, parent=root, custom_uv=True)

    create_empty("Snap_Start", (-10.0, 0.0, 0.0), parent=root)
    create_empty("Snap_End", (10.0, 0.0, 0.0), parent=root)
    bm_r = bmesh.new()
    build_rubble_mound(bm_r, 0, 0, 8.5, 0.8, 0.55, IDX["rubble"], seed=304)
    r_obj = finalize_mesh_obj("Rubble_Base", bm_r, mats, parent=root)
    r_obj.hide_viewport = True
    r_obj.hide_render = True
    return root


def build_fence_corner_90(parent_loc=(0, 0, 0)):
    """Build 5.0m x 5.0m 90-degree L-corner security fence with flush mitered concrete curb,
    continuous corner concertina coil, and diagonal truss braces spanning to adjacent line-post bases!
    """
    mats, IDX = _get_fence_mats()
    root = create_empty("fence_corner_90_Root", location=parent_loc)

    # Flush mitered concrete footing curb (exact same Z = 0.22m height & 0.44m width — ZERO protruding white block!)
    bm_f = bmesh.new()
    _add_open_curb(bm_f, (-5.0, 0.0), (-0.22, 0.0), IDX)
    _add_open_curb(bm_f, (0.0, 0.22), (0.0, 5.0), IDX)
    add_box(bm_f, (0.0, 0.0, -0.065), (0.44, 0.44, 0.57), mat_idx=IDX["concrete"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root, uv_scale=0.25)

    bm_p = bmesh.new()
    # 2 bays along -X (-5..-2.5, -2.5..0) + 2 bays along +Y (0..2.5, 2.5..5)
    _add_fence_bay(bm_p, (-5.0, 0.0), (-2.5, 0.0), IDX, add_start_post=True, add_end_post=False)
    _add_fence_bay(bm_p, (-2.5, 0.0), (0.0, 0.0), IDX, add_start_post=True, add_end_post=False)
    # Corner post at (0, 0) uses clean 45-deg mitered Y-arm normal (-0.707, 0.707) so zero overlapping Y-arms!
    _add_fence_bay(bm_p, (0.0, 0.0), (0.0, 2.5), IDX, add_start_post=True, add_end_post=False, y_arm_dir=(-0.707, 0.707))
    _add_fence_bay(bm_p, (0.0, 2.5), (0.0, 5.0), IDX, add_start_post=True, add_end_post=False)
    # Continuous corner concertina coil bridge wrapping the 90° corner post cleanly!
    add_concertina_coil(bm_p, (-0.35, 0.0, 2.91), (0.0, 0.35, 2.91), radius=0.22, coils_per_m=3.0, wire_w=0.015, mat_idx=IDX["chrome"])
    # Structural diagonal corner braces spanning from corner post top directly to ADJACENT LINE-POST BASES (-2.5m & +2.5m) with collars!
    add_beam(bm_p, (0.0, 0.0, 2.50), (-2.50, 0.0, 0.30), 0.042, mat_idx=IDX["steel_galv"])
    add_beam(bm_p, (0.0, 0.0, 2.50), (0.0, 2.50, 0.30), 0.042, mat_idx=IDX["steel_galv"])
    for cx, cy, cz in [(0.0, 0.0, 2.50), (-2.50, 0.0, 0.30), (0.0, 2.50, 0.30)]:
        add_cylinder(bm_p, (cx, cy, cz), 0.068, 0.068, 0.12, segments=10, mat_idx=IDX["steel_dark"])
    finalize_mesh_obj("Frag_Fence_Panel", bm_p, mats, parent=root, custom_uv=True)

    create_empty("Snap_Start", (-5.0, 0.0, 0.0), parent=root)
    create_empty("Snap_End", (0.0, 5.0, 0.0), parent=root)
    bm_r = bmesh.new()
    build_rubble_mound(bm_r, -1.5, 1.5, 2.5, 2.5, 0.55, IDX["rubble"], seed=305)
    r_obj = finalize_mesh_obj("Rubble_Base", bm_r, mats, parent=root)
    r_obj.hide_viewport = True
    r_obj.hide_render = True
    return root


def main():
    clear_scene()
    root = build_fence_straight_20m()
    export_gltf(root, os.path.join(OUT_DIR, "fence_straight_20m.gltf"))

    clear_scene()
    root = build_fence_corner_90()
    export_gltf(root, os.path.join(OUT_DIR, "fence_corner_90.gltf"))

    clear_scene()
    setup_studio_render(samples=48)
    build_fence_straight_20m(parent_loc=(-15.0, 0.0, 0.0))
    build_fence_corner_90(parent_loc=(0.0, 0.0, 0.0))
    s2 = build_fence_straight_20m(parent_loc=(0.0, 15.0, 0.0))
    s2.rotation_euler = (0.0, 0.0, math.pi * 0.5)
    render_camera("Cam_Fence", (8.0, -9.5, 3.8), (-2.0, 2.0, 1.5), lens=44.0,
                  out_png=os.path.join(ARTIFACT_DIR, "perim_4_fence_kit.png"))


if __name__ == "__main__":
    main()
