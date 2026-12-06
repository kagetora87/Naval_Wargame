"""Build Monumental Military Command HQ Building (ref5_military_hq.jpg):
- military_hq.gltf (54m W x 26m D x 17.5m H + ceremonial parade plaza apron & twin-flagpole plinth)
- Symmetrical 3-story warm sandstone-taupe precast stone neoclassical/modernist facade
- Rhythmic tall recessed multi-pane & arched window bays framed by full-height fluted pilasters
- Ground-floor perimeter colonnade walkway + cantilevered grand entrance portico with wide granite steps
- Deep overhanging stepped cornice + pitched standing-seam roof crown + rooftop comms array
- Full destructibility (Foundation_Base, Frag_Wing_L, Frag_Wing_R, Frag_Center_Hall, Frag_Entrance_Portico,
  Frag_Roof_Main, Rubble_Base, Fire_Socket_0..3, Smoke_Socket_0..1, Flag_Socket_0..1).
"""
import os
import sys
import math
import bpy
import bmesh
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from command_common import (
    REPO_ROOT, ARTIFACT_DIR, get_command_materials, clear_scene,
    create_empty, add_box, add_cylinder, finalize_mesh_obj,
    build_rubble_mound, export_gltf, setup_studio_render, render_camera
)

OUT_DIR = os.path.join(REPO_ROOT, "assets", "buildings", "hq")


def add_hq_window_bay(bm, cx, y_face, z_bot, bay_w, bay_h, normal_y, stone_idx, trim_idx, glass_idx, steel_idx,
                      add_left_pilaster=True, add_right_pilaster=False):
    """Add a tall monumental 2-story recessed ARCHED-TOP HQ window bay (zero duplicate coplanar pilasters!)."""
    s = normal_y
    win_w = bay_w - 0.88
    # Draw each pilaster strictly ONCE per bay boundary (eliminates 100% of black coplanar Z-fighting!)
    sides = ([(-1)] if add_left_pilaster else []) + ([(1)] if add_right_pilaster else [])
    for side in sides:
        add_box(bm, (cx + side * (bay_w * 0.5), y_face + s * 0.28, z_bot + bay_h * 0.5),
                (0.68, 0.62, bay_h + 0.25), mat_idx=stone_idx)
        add_box(bm, (cx + side * (bay_w * 0.5), y_face + s * 0.34, z_bot + bay_h + 0.04),
                (0.84, 0.74, 0.30), mat_idx=trim_idx)
        add_box(bm, (cx + side * (bay_w * 0.5), y_face + s * 0.34, z_bot - 0.04),
                (0.84, 0.74, 0.28), mat_idx=trim_idx)

    # Recessed dark solar glass sheet
    add_box(bm, (cx, y_face + s * 0.06, z_bot + bay_h * 0.48), (win_w, 0.08, bay_h - 0.45), mat_idx=glass_idx)
    # Horizontal floor-spandrel stone divider & fine dark mullions
    add_box(bm, (cx, y_face + s * 0.16, z_bot + bay_h * 0.48), (win_w + 0.10, 0.22, 0.72), mat_idx=trim_idx)
    for mx in (-win_w * 0.25, 0.0, win_w * 0.25):
        add_box(bm, (cx + mx, y_face + s * 0.10, z_bot + bay_h * 0.48), (0.06, 0.05, bay_h - 0.45), mat_idx=steel_idx)
    for mz in (0.24, 0.72):
        add_box(bm, (cx, y_face + s * 0.10, z_bot + bay_h * mz), (win_w, 0.05, 0.06), mat_idx=steel_idx)

    # Classical arched-top stone spandrel (true non-overlapping extruded semicircular arch — zero Z-fighting!)
    arch_r = win_w * 0.5
    arch_zc = z_bot + bay_h - 0.16 - arch_r * 0.52
    y_back = y_face + s * 0.04
    y_front = y_face + s * 0.28
    z_top_sp = z_bot + bay_h - 0.04
    n_arc = 10
    for k in range(n_arc):
        a0 = math.pi * (k / n_arc)
        a1 = math.pi * ((k + 1) / n_arc)
        x0 = cx - math.cos(a0) * arch_r
        z0 = arch_zc + math.sin(a0) * arch_r * 0.52
        x1 = cx - math.cos(a1) * arch_r
        z1 = arch_zc + math.sin(a1) * arch_r * 0.52
        # Build clean quad prism from arc segment up to z_top_sp
        p0f = bm.verts.new((x0, y_front, z0))
        p1f = bm.verts.new((x1, y_front, z1))
        p2f = bm.verts.new((x1, y_front, z_top_sp))
        p3f = bm.verts.new((x0, y_front, z_top_sp))
        p0b = bm.verts.new((x0, y_back, z0))
        p1b = bm.verts.new((x1, y_back, z1))
        p2b = bm.verts.new((x1, y_back, z_top_sp))
        p3b = bm.verts.new((x0, y_back, z_top_sp))
        quads = [
            (p0f, p1f, p2f, p3f),
            (p1b, p0b, p3b, p2b),
            (p0b, p1b, p1f, p0f),
            (p3f, p2f, p2b, p3b),
        ]
        if k == 0:
            quads.append((p0b, p0f, p3f, p3b))
        if k == n_arc - 1:
            quads.append((p1f, p1b, p2b, p2f))
        for q in quads:
            try:
                f = bm.faces.new(q if s < 0 else tuple(reversed(q)))
                f.material_index = stone_idx
            except ValueError:
                pass
    # Top entablature lintel & central keystone (offset slightly proud of spandrel front at s*0.31)
    add_box(bm, (cx, y_face + s * 0.24, z_bot + bay_h - 0.06), (bay_w - 0.70, 0.24, 0.26), mat_idx=trim_idx)
    add_box(bm, (cx, y_face + s * 0.30, z_bot + bay_h - 0.18), (0.34, 0.16, 0.44), mat_idx=trim_idx)


def add_wavy_flag(bm, pole_x, pole_y, z_top, width, height, mat_idx, phase=0.0):
    """Add a sculpted wavy cloth-draped ceremonial flag with natural folds (zero stiff plywood slab!)."""
    nx, nz = 8, 4
    verts = []
    for iz in range(nz + 1):
        row = []
        vz = z_top - (iz / nz) * height
        for ix in range(nx + 1):
            u = ix / nx
            vx = pole_x + 0.10 + u * width
            # Natural wind ripple growing with distance from flagpole
            vy = pole_y + math.sin(u * 2.2 * math.pi + phase + iz * 0.25) * 0.28 * u
            row.append(bm.verts.new((vx, vy, vz)))
        verts.append(row)
    for iz in range(nz):
        for ix in range(nx):
            f = bm.faces.new((verts[iz][ix], verts[iz][ix + 1], verts[iz + 1][ix + 1], verts[iz + 1][ix]))
            f.material_index = mat_idx


def add_ceremonial_lamppost(bm, x, y, z, steel_idx, light_idx):
    """Add a multi-globe ceremonial plaza lamppost (ref5 foreground!)."""
    add_cylinder(bm, (x, y, z + 0.30), 0.34, 0.24, 0.60, segments=12, mat_idx=steel_idx)
    add_cylinder(bm, (x, y, z + 2.85), 0.10, 0.06, 4.6, segments=10, mat_idx=steel_idx)
    for dx, dy in [(-0.45, 0), (0.45, 0), (0, -0.45), (0, 0.45), (0, 0)]:
        gz = z + (5.45 if (dx == 0 and dy == 0) else 5.05)
        add_box(bm, (x + dx * 0.5, y + dy * 0.5, z + 4.90), (abs(dx) + 0.06, abs(dy) + 0.06, 0.06), mat_idx=steel_idx)
        add_cylinder(bm, (x + dx, y + dy, gz), 0.18, 0.18, 0.26, segments=10, mat_idx=light_idx)


def build_military_hq(parent_loc=(0, 0, 0)):
    """Build Monumental 3-Story Military Command HQ Building + Ceremonial Flagpole Plaza (ref5_military_hq.jpg)."""
    md = get_command_materials()
    mnames = [
        "hq_sandstone", "hq_trim", "wh_roof", "concrete", "steel_dark",
        "trim_grey", "glass", "hq_banner_red", "paint_white", "hazard_yellow", "light_bay", "crane_teal", "rubble"
    ]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("military_hq_Root", location=parent_loc)

    W, D = 54.0, 22.0
    hw, hd = W * 0.5, D * 0.5
    gf_h = 4.4   # Grand ground-floor colonnade height
    uf_h = 8.4   # Tall 2-story monumental upper facade (floors 2 & 3)
    cornice_z = 0.6 + gf_h + uf_h  # 13.4m

    # 1. Foundation_Base (grand paved parade plaza apron + building granite plinth + ceremonial twin-flagpole dais!)
    bm_f = bmesh.new()
    # Wide paved ceremonial concrete plaza extending 18m in front (-Y)
    add_box(bm_f, (0, -9.0, -0.35), (W + 8.0, D + 20.0, 0.85), mat_idx=IDX["concrete"])
    # Raised granite base podium under building
    add_box(bm_f, (0, 0, 0.30), (W + 1.4, D + 1.4, 0.62), mat_idx=IDX["hq_trim"])
    # Stepped ceremonial twin-flagpole granite dais with front steps & flanking cheek-walls (ref5!)
    fx, fy = 0.0, -hd - 9.8
    add_box(bm_f, (fx, fy, 0.24), (8.2, 4.6, 0.48), mat_idx=IDX["hq_trim"])
    add_box(bm_f, (fx, fy + 0.2, 0.58), (6.4, 3.2, 0.32), mat_idx=IDX["hq_sandstone"])
    # Flanking angled cheek-walls on flagpole dais
    for sx in (-3.6, 3.6):
        add_box(bm_f, (fx + sx, fy - 0.4, 0.52), (0.55, 3.8, 0.78), mat_idx=IDX["hq_trim"])
    # Two tall tapered steel ceremonial flagpoles with BOTH sculpted wavy draped flags!
    for sx, idx_f, fmat, ph in [(-1.8, 0, IDX["crane_teal"], 0.0), (1.8, 1, IDX["hq_banner_red"], 1.4)]:
        add_cylinder(bm_f, (fx + sx, fy + 0.2, 9.6), 0.11, 0.05, 18.0, segments=14, mat_idx=IDX["trim_grey"])
        add_cylinder(bm_f, (fx + sx, fy + 0.2, 18.7), 0.16, 0.16, 0.22, segments=12, mat_idx=IDX["hazard_yellow"])
        add_wavy_flag(bm_f, fx + sx, fy + 0.2, 18.3, 2.75, 1.72, fmat, phase=ph)
        create_empty(f"Flag_Socket_{idx_f}", (fx + sx, fy + 0.2, 17.0), parent=root, size=1.5)
    # Flanking multi-globe ceremonial plaza lampposts (ref5!)
    for lx in (-12.5, 12.5):
        add_ceremonial_lamppost(bm_f, lx, -hd - 5.2, 0.06, IDX["steel_dark"], IDX["light_bay"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root)

    # 2. Left & Right Symmetrical Colonnade Wings (Frag_Wing_L, Frag_Wing_R)
    wing_w = 18.0
    for side, wname in [(-1, "Frag_Wing_L"), (1, "Frag_Wing_R")]:
        bm = bmesh.new()
        wcx = side * (hw - wing_w * 0.5)
        # Main stone wing mass
        add_box(bm, (wcx, 0.8, 0.6 + (gf_h + uf_h) * 0.5), (wing_w, D - 1.6, gf_h + uf_h), mat_idx=IDX["hq_sandstone"])
        # Ground-floor projecting covered colonnade loggia along front (-Y)!
        add_box(bm, (wcx, -hd + 0.1, 0.6 + gf_h - 0.35), (wing_w + 0.2, 2.2, 0.72), mat_idx=IDX["hq_sandstone"])
        add_box(bm, (wcx, -hd - 0.95, 0.6 + gf_h + 0.18), (wing_w + 0.3, 0.24, 0.45), mat_idx=IDX["hq_trim"])
        # 5 square colonnade piers along front ground floor
        n_bays = 5
        bay_w = (wing_w - 1.4) / n_bays
        x_start = wcx - (wing_w - 1.4) * 0.5
        for i in range(n_bays + 1):
            px = x_start + i * bay_w
            add_box(bm, (px, -hd - 0.72, 0.6 + gf_h * 0.5), (0.68, 0.68, gf_h), mat_idx=IDX["hq_sandstone"])
            add_box(bm, (px, -hd - 0.72, 0.74), (0.86, 0.86, 0.28), mat_idx=IDX["hq_trim"])
            add_box(bm, (px, -hd - 0.72, 0.6 + gf_h - 0.16), (0.86, 0.86, 0.28), mat_idx=IDX["hq_trim"])
            if i < n_bays:
                bx = px + bay_w * 0.5
                add_box(bm, (bx, -hd + 1.56, 0.6 + gf_h * 0.48), (bay_w - 0.75, 0.08, gf_h - 0.95), mat_idx=IDX["glass"])
                add_hq_window_bay(bm, bx, -hd + 0.02, 0.6 + gf_h + 0.3, bay_w, uf_h - 0.6, -1,
                                  IDX["hq_sandstone"], IDX["hq_trim"], IDX["glass"], IDX["steel_dark"],
                                  add_left_pilaster=True, add_right_pilaster=(i == n_bays - 1))
                add_hq_window_bay(bm, bx, hd - 0.02, 0.6 + gf_h + 0.3, bay_w, uf_h - 0.6, 1,
                                  IDX["hq_sandstone"], IDX["hq_trim"], IDX["glass"], IDX["steel_dark"],
                                  add_left_pilaster=True, add_right_pilaster=(i == n_bays - 1))
        # Outer side-wall monumental windows
        sx_face = side * hw
        for wy in (-6.0, 0.0, 6.0):
            add_box(bm, (sx_face + side * 0.08, wy, 0.6 + gf_h + uf_h * 0.5), (0.20, 2.8, uf_h - 1.2), mat_idx=IDX["hq_trim"])
            add_box(bm, (sx_face + side * 0.14, wy, 0.6 + gf_h + uf_h * 0.5), (0.06, 2.4, uf_h - 1.6), mat_idx=IDX["glass"])
        finalize_mesh_obj(wname, bm, mats, parent=root, origin_world=(wcx, 0, 7.0))

    # 3. Recessed Central Command Hall Pavilion (Frag_Center_Hall — X in [-9.0, +9.0])
    bm_c = bmesh.new()
    cw = 18.0
    add_box(bm_c, (0, 1.4, 0.6 + (gf_h + uf_h) * 0.5), (cw, D - 2.8, gf_h + uf_h), mat_idx=IDX["hq_sandstone"])
    # Deep recessed central monumental window colonnade (5 tall arched/mullioned bays!)
    cb_w = (cw - 2.0) / 5.0
    for i in range(5):
        bx = -8.0 + (i + 0.5) * cb_w
        add_hq_window_bay(bm_c, bx, -hd + 2.82, 0.6 + gf_h + 0.3, cb_w, uf_h - 0.6, -1,
                          IDX["hq_sandstone"], IDX["hq_trim"], IDX["glass"], IDX["steel_dark"],
                          add_left_pilaster=True, add_right_pilaster=(i == 4))
        add_hq_window_bay(bm_c, bx, hd - 0.02, 0.6 + gf_h + 0.3, cb_w, uf_h - 0.6, 1,
                          IDX["hq_sandstone"], IDX["hq_trim"], IDX["glass"], IDX["steel_dark"],
                          add_left_pilaster=True, add_right_pilaster=(i == 4))
    # Grand recessed dark-glass main lobby doors behind portico
    add_box(bm_c, (0, -hd + 2.75, 0.6 + 1.85), (7.6, 0.12, 3.6), mat_idx=IDX["glass"])
    for mx in (-2.5, 0.0, 2.5):
        add_box(bm_c, (mx, -hd + 2.70, 0.6 + 1.85), (0.12, 0.10, 3.6), mat_idx=IDX["steel_dark"])
    finalize_mesh_obj("Frag_Center_Hall", bm_c, mats, parent=root, origin_world=(0, 0, 7.0))

    # 4. Cantilevered Grand Entrance Portico with Wide Ceremonial Steps & Command Header Plaque (Frag_Entrance_Portico — ref5!)
    bm_p = bmesh.new()
    pw = 13.5
    # Wide tiered ceremonial steps descending to plaza
    add_box(bm_p, (0, -hd - 2.2, 0.20), (pw + 1.8, 5.2, 0.40), mat_idx=IDX["hq_trim"])
    add_box(bm_p, (0, -hd - 1.4, 0.48), (pw + 0.8, 3.8, 0.24), mat_idx=IDX["hq_sandstone"])
    # Heavy projecting portico canopy slab with framed architectural command frieze & brass crest emblem!
    add_box(bm_p, (0, -hd - 1.2, 0.6 + gf_h + 0.25), (pw, 4.6, 1.08), mat_idx=IDX["hq_sandstone"])
    add_box(bm_p, (0, -hd - 1.2, 0.6 + gf_h + 0.86), (pw + 0.5, 5.0, 0.22), mat_idx=IDX["hq_trim"])
    add_box(bm_p, (0, -hd - 3.54, 0.6 + gf_h + 0.25), (pw - 1.0, 0.14, 0.82), mat_idx=IDX["hq_trim"])
    add_box(bm_p, (0, -hd - 3.60, 0.6 + gf_h + 0.25), (pw - 1.4, 0.08, 0.64), mat_idx=IDX["hq_banner_red"])
    # Brass/gold command emblem bar centered in framed red frieze
    add_box(bm_p, (0, -hd - 3.65, 0.6 + gf_h + 0.25), (1.1, 0.05, 0.42), mat_idx=IDX["hazard_yellow"])
    for px in (-5.6, -2.4, 2.4, 5.6):
        add_box(bm_p, (px, -hd - 3.1, 0.6 + gf_h * 0.5), (0.85, 0.85, gf_h), mat_idx=IDX["hq_sandstone"])
        add_box(bm_p, (px, -hd - 3.1, 0.74), (1.04, 1.04, 0.28), mat_idx=IDX["hq_trim"])
        add_box(bm_p, (px, -hd - 3.1, 0.6 + gf_h - 0.16), (1.04, 1.04, 0.28), mat_idx=IDX["hq_trim"])
    finalize_mesh_obj("Frag_Entrance_Portico", bm_p, mats, parent=root, origin_world=(0, -hd - 1.5, 2.8))

    # 5. Deep Overhanging Stepped Cornice & Pitched Standing-Seam Roof Crown (Frag_Roof_Main — ref5!)
    bm_r = bmesh.new()
    # Heavy classical stepped overhanging cornice encircling the entire 54m x 22m headquarters!
    add_box(bm_r, (0, 0, cornice_z + 0.35), (W + 1.8, D + 1.8, 0.72), mat_idx=IDX["hq_trim"])
    add_box(bm_r, (0, 0, cornice_z + 0.92), (W + 2.8, D + 2.8, 0.48), mat_idx=IDX["hq_sandstone"])
    # Low-pitched standing-seam hipped roof crown (4-sided frustum!)
    hw_r, hd_r = (W + 1.2) * 0.5, (D + 1.2) * 0.5
    rh = 2.65
    v_bl = bm_r.verts.new((-hw_r, -hd_r, cornice_z + 1.16))
    v_br = bm_r.verts.new((hw_r, -hd_r, cornice_z + 1.16))
    v_tr = bm_r.verts.new((hw_r, hd_r, cornice_z + 1.16))
    v_tl = bm_r.verts.new((-hw_r, hd_r, cornice_z + 1.16))
    t_bl = bm_r.verts.new((-hw_r + 7.5, -hd_r + 7.5, cornice_z + 1.16 + rh))
    t_br = bm_r.verts.new((hw_r - 7.5, -hd_r + 7.5, cornice_z + 1.16 + rh))
    t_tr = bm_r.verts.new((hw_r - 7.5, hd_r - 7.5, cornice_z + 1.16 + rh))
    t_tl = bm_r.verts.new((-hw_r + 7.5, hd_r - 7.5, cornice_z + 1.16 + rh))
    for fv in [
        (v_bl, v_br, t_br, t_bl), (v_br, v_tr, t_tr, t_br),
        (v_tr, v_tl, t_tl, t_tr), (v_tl, v_bl, t_bl, t_tl),
        (t_bl, t_br, t_tr, t_tl),
    ]:
        f = bm_r.faces.new(fv)
        f.material_index = IDX["wh_roof"]
    # Rooftop crest ridge railing with rhythmic architectural cresting teeth (signature ref5 skyline!)
    add_box(bm_r, (0, 0, cornice_z + 1.16 + rh + 0.25), (W - 14.5, D - 14.5, 0.48), mat_idx=IDX["hq_trim"])
    for cx_t in range(-19, 20, 2):
        add_box(bm_r, (cx_t, -(D - 14.5) * 0.5, cornice_z + 1.16 + rh + 0.62), (0.55, 0.35, 0.36), mat_idx=IDX["hq_sandstone"])
    add_cylinder(bm_r, (0, 2.0, cornice_z + 6.4), 0.08, 0.04, 5.2, segments=10, mat_idx=IDX["trim_grey"])
    finalize_mesh_obj("Frag_Roof_Main", bm_r, mats, parent=root, origin_world=(0, 0, cornice_z + 1.8))

    rubble = build_rubble_mound("Rubble_Base", 46.0, 19.0, 4.0, mats, IDX["rubble"], IDX["steel_dark"], root, seed=720)
    create_empty("Road_Connect_Front", (0, -hd - 19.0, 0.0), (0, 0, math.pi), parent=root, size=2.5)
    create_empty("Hit_Center", (0, 0, 8.0), parent=root)
    for i, fl in enumerate([(0, -hd * 0.5, 6.0), (-18.0, 0, 8.5), (18.0, 0, 8.5), (0, 0, 13.5)]):
        create_empty(f"Fire_Socket_{i}", fl, parent=root)
    create_empty("Smoke_Socket_0", (0, 0, 16.5), parent=root)
    create_empty("Smoke_Socket_1", (-16.0, 0, 15.0), parent=root)
    return root, rubble


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    clear_scene()
    root, _ = build_military_hq((0, 0, 0))
    export_gltf(root, os.path.join(OUT_DIR, "military_hq.gltf"))

    clear_scene()
    setup_studio_render(samples=48, res_x=1280, res_y=800)
    _, rubble = build_military_hq((0, 0, 0))
    rubble.hide_render = True

    render_camera(
        os.path.join(ARTIFACT_DIR, "cmd_hq_1_plaza_front.png"),
        cam_pos=(-18.0, -64.0, 16.5),
        target_pos=(0.0, -2.0, 7.5),
        lens=34.0,
    )
    render_camera(
        os.path.join(ARTIFACT_DIR, "cmd_hq_2_facade_closeup.png"),
        cam_pos=(12.0, -34.0, 9.5),
        target_pos=(2.0, -10.0, 7.2),
        lens=36.0,
    )


if __name__ == "__main__":
    main()
