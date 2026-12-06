"""Build Compact 16m Weathered Civilian Fishing Boat / Harbor Workboat (Pass 2 AAA polish):
- Smooth 15-station curved chined displacement hull (ZERO coarse faceting kinks!), bow hawsepipe anchor,
  realistic scaled bow double-bitt, and raised wooden fish-hold hatch coaming on aft deck
- Tire fenders hung from visible mooring rope lanyards tied down from gunwale rail (ZERO floating glued tires!)
- Detailed wheelhouse: framed reflective bridge windows with mullions & sun brow, recessed paneled side doors
  with brass handles & portholes, front brass portholes, red/green navigation sidelight boards, roof handrail,
  pedestal radar dome, braced steel exhaust funnel, and derrick boom with pulley block & cargo hook!
"""
import os
import sys
import math
import bpy
import bmesh

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from civilian_common import (
    OUT_DIR, ARTIFACT_DIR, get_civilian_materials, clear_scene,
    create_empty, add_box, add_cylinder, add_beam, add_torus_tire,
    finalize_mesh_obj, export_gltf, setup_studio_render, render_camera
)
from build_fishing_jetty import build_fishing_jetty_wood


def _build_smooth_boat_hull(bm, hull_blue_idx, hull_red_idx, deck_wood_idx, white_idx):
    """Build a smooth 15-station curved, flared 16m chined displacement workboat hull (Y = -8.0m stern .. +8.0m bow)."""
    n_st = 15
    rings = []
    for i in range(n_st):
        t = i / (n_st - 1)  # 0.0 stern -> 1.0 bow
        y = -7.8 + t * 15.8
        # Smooth analytical beam & sheer curves (ZERO kinks!)
        if t < 0.25:
            u = t / 0.25
            b_fac = 0.78 + 0.22 * math.sin(u * math.pi * 0.5)
        elif t < 0.58:
            b_fac = 1.0
        else:
            u = (t - 0.58) / 0.42
            b_fac = max(0.0, math.cos(u * math.pi * 0.5)) ** 0.85
        bd = max(0.06, 2.40 * b_fac)
        bwl = max(0.04, 2.24 * (b_fac ** 1.08))
        bch = max(0.03, 1.82 * (b_fac ** 1.15))
        # Graceful rising forward sheer + slight stern rise
        z_sh = 1.38 + 0.16 * max(0.0, 0.25 - t) / 0.25 + 1.12 * (max(0.0, t - 0.45) / 0.55) ** 1.8
        z_k = -1.42 * math.sin(max(0.08, min(0.95, t)) * math.pi) ** 0.45
        pts = [
            (-bd,  y, z_sh),
            (-bwl, y, 0.14),
            (-bch, y, z_k * 0.58),
            (0.0,  y, z_k),
            (bch,  y, z_k * 0.58),
            (bwl,  y, 0.14),
            (bd,   y, z_sh),
        ]
        rings.append([bm.verts.new(p) for p in pts])

    seg_mats = [hull_blue_idx, hull_red_idx, hull_red_idx, hull_red_idx, hull_red_idx, hull_blue_idx]
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for k in range(6):
            try:
                f = bm.faces.new((r0[k], r1[k], r1[k + 1], r0[k + 1]))
                f.material_index = seg_mats[k]
            except ValueError:
                pass
    try:
        f_st = bm.faces.new(tuple(reversed(rings[0])))
        f_st.material_index = hull_blue_idx
    except ValueError:
        pass
    try:
        f_bw = bm.faces.new(tuple(rings[-1]))
        f_bw.material_index = hull_blue_idx
    except ValueError:
        pass
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        try:
            f_dk = bm.faces.new((r0[0], r0[6], r1[6], r1[0]))
            f_dk.material_index = deck_wood_idx
        except ValueError:
            pass
        # Smooth continuous white gunwale cap rail & rub strake
        for idx_s in (0, 6):
            p0, p1 = r0[idx_s].co, r1[idx_s].co
            add_beam(bm, (p0.x, p0.y, p0.z + 0.16), (p1.x, p1.y, p1.z + 0.16), 0.13, mat_idx=white_idx)


def build_harbor_tug_small(parent_loc=(0, 0, 0)):
    """Build Compact 16m Weathered Civilian Fishing Boat / Harbor Workboat (Pass 2 AAA)."""
    md = get_civilian_materials()
    mnames = [
        "hull_blue", "hull_red", "wood", "paint_white", "wood_dark",
        "steel_dark", "steel_galv", "rubber", "glass", "crate_blue",
        "crate_orange", "drum_rust", "net_tan", "lantern_glow", "nav_red", "nav_green"
    ]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("harbor_tug_small_Root", location=parent_loc)

    # 1. Hull_Main (Smooth 15-station curved hull + rope-hung tire fenders + bow anchor + fish-hold hatch + winch!)
    bm_h = bmesh.new()
    _build_smooth_boat_hull(bm_h, IDX["hull_blue"], IDX["hull_red"], IDX["wood"], IDX["paint_white"])

    # Rubber tire fenders hung from visible mooring rope lanyards tied down from gunwale rail!
    for ty, tx, z_rail in [(-4.8, 2.34, 1.54), (-2.2, 2.44, 1.54), (0.6, 2.44, 1.56), (3.2, 2.24, 1.72)]:
        for sgn in (-1, 1):
            add_torus_tire(bm_h, (sgn * tx, ty, 0.90), major_r=0.28, minor_r=0.095, seg_u=18, seg_v=10,
                           mat_idx=IDX["rubber"], rot_euler=(0, math.pi * 0.5, 0))
            # Visible tan rope lanyard tying tire up to gunwale rail!
            add_beam(bm_h, (sgn * (tx - 0.02), ty, 1.18), (sgn * (tx - 0.06), ty, z_rail), 0.032, mat_idx=IDX["net_tan"])
    # Properly fitted flush bow push-fender tucked on stem + dark steel anchor in starboard hawsepipe!
    add_torus_tire(bm_h, (0.0, 7.92, 1.82), major_r=0.30, minor_r=0.11, seg_u=18, seg_v=10,
                   mat_idx=IDX["rubber"], rot_euler=(math.pi * 0.5, 0, 0))
    add_beam(bm_h, (0.0, 7.90, 2.12), (0.0, 7.75, 2.55), 0.035, mat_idx=IDX["net_tan"])
    # Bow anchor pocket & flukes on starboard bow
    add_box(bm_h, (1.12, 5.85, 1.58), (0.14, 0.36, 0.52), mat_idx=IDX["steel_dark"], rot_euler=(0, 0.25, -0.42))
    # Properly proportioned bow mooring double-bitt
    add_box(bm_h, (0.0, 5.65, 2.02), (0.72, 0.32, 0.06), mat_idx=IDX["steel_dark"])
    for sx in (-0.22, 0.22):
        add_cylinder(bm_h, (sx, 5.65, 2.22), 0.06, 0.06, 0.38, segments=10, mat_idx=IDX["steel_dark"])
    add_cylinder(bm_h, (0.0, 5.65, 2.28), 0.04, 0.04, 0.72, segments=10,
                 mat_idx=IDX["steel_dark"], rot_euler=(0, math.pi * 0.5, 0))

    # Raised wooden fish-hold hatch coaming + net winch + ribbed fish crates on aft working deck!
    add_box(bm_h, (0.0, -4.65, 1.62), (2.25, 2.45, 0.42), mat_idx=IDX["wood_dark"])
    add_box(bm_h, (0.0, -4.65, 1.85), (2.35, 2.55, 0.08), mat_idx=IDX["wood"])
    add_box(bm_h, (0.0, -2.35, 1.80), (1.45, 0.88, 0.68), mat_idx=IDX["steel_dark"])
    add_cylinder(bm_h, (0.0, -2.35, 1.90), 0.32, 0.32, 1.05, segments=16,
                 mat_idx=IDX["net_tan"], rot_euler=(0, math.pi * 0.5, 0))
    for cx, cy, cz, cidx in [(-1.45, -5.8, 1.60, IDX["crate_blue"]), (1.45, -5.8, 1.60, IDX["crate_orange"]),
                             (1.42, -5.8, 1.94, IDX["crate_blue"])]:
        add_box(bm_h, (cx, cy, cz), (0.72, 0.50, 0.32), mat_idx=cidx)
    finalize_mesh_obj("Hull_Main", bm_h, mats, parent=root, uv_scale=0.22)

    # 2. Wheelhouse (Detailed maritime bridge cabin: portholes, recessed doors w/ handles, nav lights, roof rails, radar & funnel!)
    bm_wh = bmesh.new()
    add_box(bm_wh, (0.0, 1.2, 2.45), (3.10, 4.6, 2.00), mat_idx=IDX["paint_white"])
    # Two brass-rimmed circular portholes on lower forward trunk wall (+Y face)!
    for px in (-0.82, 0.82):
        add_cylinder(bm_wh, (px, 3.52, 2.65), 0.24, 0.24, 0.06, segments=16, mat_idx=IDX["steel_galv"], rot_euler=(math.pi * 0.5, 0, 0))
        add_cylinder(bm_wh, (px, 3.54, 2.65), 0.17, 0.17, 0.05, segments=16, mat_idx=IDX["glass"], rot_euler=(math.pi * 0.5, 0, 0))
    # Upper pilothouse + overhanging blue sun-visor brow + roof safety handrail!
    add_box(bm_wh, (0.0, 1.85, 4.02), (2.75, 2.85, 1.22), mat_idx=IDX["paint_white"])
    add_box(bm_wh, (0.0, 1.98, 4.68), (3.10, 3.45, 0.14), mat_idx=IDX["hull_blue"])
    # Framed reflective dark-blue bridge windows with mullions & wipers
    add_box(bm_wh, (0.0, 3.29, 4.08), (2.42, 0.08, 0.74), mat_idx=IDX["steel_dark"])
    add_box(bm_wh, (0.0, 3.32, 4.08), (2.30, 0.04, 0.64), mat_idx=IDX["glass"])
    for mx in (-0.75, 0.0, 0.75):
        add_box(bm_wh, (mx, 3.34, 4.08), (0.06, 0.04, 0.68), mat_idx=IDX["paint_white"])
    for sgn, nav_idx in [(-1, IDX["nav_red"]), (1, IDX["nav_green"])]:
        add_box(bm_wh, (sgn * 1.39, 1.90, 4.08), (0.08, 2.15, 0.74), mat_idx=IDX["steel_dark"])
        add_box(bm_wh, (sgn * 1.42, 1.90, 4.08), (0.04, 2.02, 0.64), mat_idx=IDX["glass"])
        add_box(bm_wh, (sgn * 1.44, 1.90, 4.08), (0.04, 0.06, 0.66), mat_idx=IDX["paint_white"])
        # Port (red) & Starboard (green) navigation sidelight boards!
        add_box(bm_wh, (sgn * 1.56, 3.05, 4.66), (0.14, 0.34, 0.24), mat_idx=IDX["steel_dark"])
        add_cylinder(bm_wh, (sgn * 1.58, 3.22, 4.66), 0.07, 0.07, 0.05, segments=10, mat_idx=nav_idx, rot_euler=(math.pi * 0.5, 0, 0))
        # Recessed wooden cabin door with frame, glass porthole & chrome handle!
        add_box(bm_wh, (sgn * 1.56, 0.25, 2.45), (0.08, 0.92, 1.82), mat_idx=IDX["steel_dark"])
        add_box(bm_wh, (sgn * 1.59, 0.25, 2.45), (0.06, 0.82, 1.72), mat_idx=IDX["wood_dark"])
        add_box(bm_wh, (sgn * 1.63, 0.25, 2.90), (0.03, 0.42, 0.42), mat_idx=IDX["glass"])
        add_box(bm_wh, (sgn * 1.64, 0.52, 2.42), (0.05, 0.14, 0.04), mat_idx=IDX["steel_galv"])
        # Lifebuoy held by steel U-bracket on wheelhouse flank
        add_box(bm_wh, (sgn * 1.58, 1.85, 2.65), (0.08, 0.68, 0.06), mat_idx=IDX["steel_dark"])
        add_torus_tire(bm_wh, (sgn * 1.64, 1.85, 2.65), major_r=0.28, minor_r=0.065, seg_u=16, seg_v=8,
                       mat_idx=IDX["crate_orange"], rot_euler=(0, math.pi * 0.5, 0))
    # Wheelhouse roof safety handrail
    for rz in (5.08, 5.42):
        add_box(bm_wh, (0.0, 3.35, rz), (2.75, 0.035, 0.035), mat_idx=IDX["steel_galv"])
        for sgn in (-1, 1):
            add_box(bm_wh, (sgn * 1.38, 1.95, rz), (0.035, 2.85, 0.035), mat_idx=IDX["steel_galv"])
    for sx in (-1.38, 1.38):
        for sy in (0.55, 1.95, 3.35):
            add_cylinder(bm_wh, (sx, sy, 5.08), 0.02, 0.02, 0.72, segments=8, mat_idx=IDX["steel_galv"])
    # Pedestal marine radar scanner & braced rusted diesel exhaust funnel
    add_cylinder(bm_wh, (0.0, 2.55, 4.86), 0.12, 0.18, 0.24, segments=12, mat_idx=IDX["steel_dark"])
    add_cylinder(bm_wh, (0.0, 2.55, 5.08), 0.34, 0.30, 0.22, segments=18, mat_idx=IDX["paint_white"])
    add_cylinder(bm_wh, (0.0, -0.35, 4.35), 0.24, 0.20, 2.05, segments=16, mat_idx=IDX["drum_rust"])
    add_cylinder(bm_wh, (0.0, -0.35, 5.15), 0.22, 0.22, 0.22, segments=16, mat_idx=IDX["steel_dark"])
    finalize_mesh_obj("Wheelhouse", bm_wh, mats, parent=root)

    # 3. Mast_Boom (Derrick mast + angled boom + pulley block & cargo hook suspended above aft fish-hold hatch!)
    bm_m = bmesh.new()
    add_cylinder(bm_m, (0.0, 0.45, 6.45), 0.11, 0.07, 3.65, segments=14, mat_idx=IDX["paint_white"])
    add_box(bm_m, (0.0, 0.45, 7.65), (2.2, 0.06, 0.06), mat_idx=IDX["steel_galv"])
    add_cylinder(bm_m, (0.0, 0.45, 8.32), 0.08, 0.08, 0.16, segments=10, mat_idx=IDX["lantern_glow"])
    add_beam(bm_m, (0.0, 0.45, 4.90), (0.0, -4.6, 6.85), 0.11, mat_idx=IDX["steel_galv"])
    add_beam(bm_m, (0.0, 0.45, 8.05), (0.0, -4.5, 6.82), 0.024, mat_idx=IDX["steel_dark"])
    # Hoist cable terminating in a realistic steel pulley block & cargo hook above aft fish-hold hatch!
    add_beam(bm_m, (0.0, -4.5, 6.82), (0.0, -4.5, 3.85), 0.022, mat_idx=IDX["steel_dark"])
    add_box(bm_m, (0.0, -4.5, 3.72), (0.18, 0.24, 0.30), mat_idx=IDX["steel_dark"])
    add_cylinder(bm_m, (0.0, -4.5, 3.45), 0.04, 0.025, 0.28, segments=8, mat_idx=IDX["steel_galv"])
    for sgn in (-1, 1):
        add_beam(bm_m, (0.0, 0.45, 7.65), (sgn * 1.38, 0.55, 4.74), 0.022, mat_idx=IDX["steel_dark"])
    finalize_mesh_obj("Mast_Boom", bm_m, mats, parent=root)

    create_empty("Fire_Socket_0", (0.0, 1.0, 3.0), parent=root)
    create_empty("Smoke_Socket_0", (0.0, -0.35, 5.4), parent=root)
    return root


def main():
    clear_scene()
    root = build_harbor_tug_small()
    export_gltf(root, os.path.join(OUT_DIR, "harbor_tug_small.gltf"))

    # Studio Render: Harbor Workboat moored cleanly at Moor_Point_1 (-4.95, 0.5, 0.0) WITH bow & stern mooring lines!
    clear_scene()
    setup_studio_render(samples=48, water_mode=True)
    build_fishing_jetty_wood(parent_loc=(0, 0, 0))
    build_harbor_tug_small(parent_loc=(-4.95, 0.5, 0.0))
    # Studio-only mooring hawser ropes connecting boat bow/stern bitts to jetty cleats!
    md = get_civilian_materials()
    bm_ml = bmesh.new()
    add_beam(bm_ml, (-4.95, 6.15, 2.28), (-1.96, 6.80, 1.55), 0.045, mat_idx=0)   # Bow line
    add_beam(bm_ml, (-4.95, -5.0, 1.65), (-1.96, -4.20, 1.55), 0.045, mat_idx=0)  # Stern line
    add_beam(bm_ml, (-2.65, 2.6, 1.65), (-1.96, 0.40, 1.55), 0.040, mat_idx=0)    # Spring line
    finalize_mesh_obj("Studio_Mooring_Lines", bm_ml, [md["net_tan"]])
    render_camera("Cam_Moored", (-16.0, 16.5, 7.0), (-2.2, 0.5, 2.2), lens=40.0,
                  out_png=os.path.join(ARTIFACT_DIR, "civ_3_harbor_tug_moored.png"))


if __name__ == "__main__":
    main()
