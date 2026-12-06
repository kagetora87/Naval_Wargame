"""Build Military 20-ft ISO SATCOM Shelter & 3.5m Parabolic SATCOM Dish Terminal (Pass 2 AAA polish):
- True 44-segment sculpted concave 3.5m parabolic dish with curved back-shell stiffening ribs (ZERO front poke-through!)
- Mechanically accurate offset elevation jackscrew actuator + motor housing + trunnion bearing caps
- Elevated galvanized steel cable bridge connecting ISO shelter patch panel to SATCOM pedestal junction box
- Olive corrugated roof on 20-ft ISO shelter, visible curved insulated HVAC ducts + fan blades, shock-spring
  whip antenna base, detailed ribbed cable reels w/ cranks, copper grounding pit w/ clamp & front-3/4 dish render!
"""
import os
import sys
import math
import bpy
import bmesh

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from comms_common import (
    OUT_DIR, ARTIFACT_DIR, get_comms_materials, clear_scene,
    create_empty, add_box, add_cylinder, add_beam, add_parabolic_dish,
    finalize_mesh_obj, build_rubble_mound, export_gltf, setup_studio_render, render_camera
)


def _add_cable_reel(bm, cx, cy, z_base, rot_z, olive_idx, dark_idx, cable_idx, chrome_idx):
    """Add a detailed military steel tactical cable reel with coiled cable ridges, axle bearings & hand-crank."""
    ca, sa = math.cos(rot_z), math.sin(rot_z)
    for side in (-0.34, 0.34):
        ox, oy = side * ca, side * sa
        add_beam(bm, (cx + ox - 0.34 * sa, cy + oy + 0.34 * ca, z_base), (cx + ox, cy + oy, z_base + 0.56), 0.045, mat_idx=dark_idx)
        add_beam(bm, (cx + ox + 0.34 * sa, cy + oy - 0.34 * ca, z_base), (cx + ox, cy + oy, z_base + 0.56), 0.045, mat_idx=dark_idx)
    rot_e = (0.0, math.pi * 0.5, rot_z)
    add_cylinder(bm, (cx, cy, z_base + 0.56), 0.042, 0.042, 0.88, segments=12, mat_idx=chrome_idx, rot_euler=rot_e)
    # Ribbed wound black cable drum (7 distinct coiled cable bands!)
    for k in range(-3, 4):
        off = k * 0.072
        r_c = 0.34 if k % 2 == 0 else 0.325
        add_cylinder(bm, (cx + off * ca, cy + off * sa, z_base + 0.56), r_c, r_c, 0.068, segments=24, mat_idx=cable_idx, rot_euler=rot_e)
    # Flanged steel reel discs + side hand-crank handle!
    for side in (-0.28, 0.28):
        add_cylinder(bm, (cx + side * ca, cy + side * sa, z_base + 0.56), 0.44, 0.44, 0.04, segments=24, mat_idx=olive_idx, rot_euler=rot_e)
        add_cylinder(bm, (cx + side * ca, cy + side * sa, z_base + 0.56), 0.14, 0.14, 0.065, segments=14, mat_idx=dark_idx, rot_euler=rot_e)
    # Crank handle on +side
    add_box(bm, (cx + 0.42 * ca, cy + 0.42 * sa, z_base + 0.72), (0.035, 0.035, 0.32), mat_idx=dark_idx)
    add_cylinder(bm, (cx + 0.48 * ca, cy + 0.48 * sa, z_base + 0.86), 0.025, 0.025, 0.14, segments=8, mat_idx=chrome_idx, rot_euler=rot_e)


def build_satcom_terminal_iso(parent_loc=(0, 0, 0), train_deg=0.0, elev_deg=35.0):
    md = get_comms_materials()
    mnames = [
        "concrete", "iso_olive", "olive_trim", "tan_trim", "dish_white",
        "steel_galv", "steel_dark", "cable_black", "chrome", "copper",
        "hazard_yellow", "safety_red", "rubble"
    ]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("satcom_terminal_iso_Root", location=parent_loc)

    # 1. Foundation_Base (10.8m x 7.8m concrete pad, raised pedestal plinth, elevated cable bridge, cable reels & grounding pit!)
    bm_f = bmesh.new()
    add_box(bm_f, (0.0, 0.0, -0.18), (10.8, 7.8, 0.64), mat_idx=IDX["concrete"])
    add_box(bm_f, (3.0, 0.0, 0.22), (2.4, 2.4, 0.20), mat_idx=IDX["concrete"])
    # Elevated galvanized steel cable bridge carrying 3 armored coax/power cables from shelter (+X) to SATCOM pedestal!
    add_box(bm_f, (0.85, 0.0, 0.52), (3.4, 0.46, 0.06), mat_idx=IDX["steel_galv"])
    for sx_b in (-0.35, 0.85, 2.05):
        for sy_b in (-0.20, 0.20):
            add_cylinder(bm_f, (sx_b, sy_b, 0.32), 0.03, 0.03, 0.40, segments=8, mat_idx=IDX["steel_dark"])
    for ky in (-0.14, 0.0, 0.14):
        add_beam(bm_f, (-1.10, ky, 0.58), (2.55, ky, 0.58), 0.044, mat_idx=IDX["cable_black"])
    # Two detailed military steel cable reels on A-frame stands
    _add_cable_reel(bm_f, 0.15, -2.55, 0.14, 0.25, IDX["olive_trim"], IDX["steel_dark"], IDX["cable_black"], IDX["chrome"])
    _add_cable_reel(bm_f, 1.38, -2.65, 0.14, -0.15, IDX["tan_trim"], IDX["steel_dark"], IDX["cable_black"], IDX["chrome"])
    # Recessed grounding rod earth-pit box + copper rod + brass clamp + copper busbar strap to shelter!
    add_box(bm_f, (-4.35, -2.95, 0.15), (0.58, 0.58, 0.06), mat_idx=IDX["rubble"])
    add_cylinder(bm_f, (-4.35, -2.95, 0.34), 0.024, 0.024, 0.44, segments=10, mat_idx=IDX["copper"])
    add_box(bm_f, (-4.35, -2.95, 0.48), (0.08, 0.08, 0.06), mat_idx=IDX["hazard_yellow"])
    add_beam(bm_f, (-4.35, -2.95, 0.48), (-3.55, -2.45, 0.30), 0.028, mat_idx=IDX["copper"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root, uv_scale=0.18)

    # 2. Frag_Shelter (True 20-ft olive-drab corrugated ISO shelter w/ olive roof, ISO corner castings, HVAC + curved ducts, grated step!)
    bm_sh = bmesh.new()
    sx, sy = -2.35, 0.25
    add_box(bm_sh, (sx, sy, 1.46), (2.44, 6.06, 2.59), mat_idx=IDX["iso_olive"])
    # Corrugated military olive roof (NOT stark flat white!) + ISO corner castings with dark twist-lock apertures!
    add_box(bm_sh, (sx, sy, 2.78), (2.46, 6.08, 0.08), mat_idx=IDX["iso_olive"])
    for ox in (-1.18, 1.18):
        for oy in (-2.99, 2.99):
            add_box(bm_sh, (sx + ox, sy + oy, 1.46), (0.18, 0.18, 2.64), mat_idx=IDX["olive_trim"])
            for cz in (0.24, 2.70):
                add_box(bm_sh, (sx + ox, sy + oy, cz), (0.24, 0.24, 0.20), mat_idx=IDX["steel_dark"])
                add_box(bm_sh, (sx + ox, sy + oy + (0.125 if oy > 0 else -0.125), cz), (0.10, 0.02, 0.08), mat_idx=IDX["cable_black"])
    # Detailed weatherproof steel personnel door on front (-Y) end with hinges, cam-bar, louvers, RF sign & grated steps!
    add_box(bm_sh, (sx, sy - 3.04, 1.28), (1.14, 0.08, 2.10), mat_idx=IDX["steel_dark"])
    add_box(bm_sh, (sx, sy - 3.07, 1.28), (0.98, 0.06, 1.96), mat_idx=IDX["tan_trim"])
    add_box(bm_sh, (sx + 0.34, sy - 3.12, 1.22), (0.16, 0.06, 0.05), mat_idx=IDX["chrome"])
    for hz in (0.65, 1.28, 1.90):
        add_box(bm_sh, (sx - 0.48, sy - 3.11, hz), (0.08, 0.05, 0.08), mat_idx=IDX["steel_dark"])
    add_box(bm_sh, (sx, sy - 3.11, 1.72), (0.42, 0.02, 0.24), mat_idx=IDX["hazard_yellow"])
    add_box(bm_sh, (sx, sy - 3.125, 1.76), (0.34, 0.015, 0.07), mat_idx=IDX["safety_red"])
    add_box(bm_sh, (sx, sy - 3.11, 0.38), (0.86, 0.02, 0.09), mat_idx=IDX["hazard_yellow"])
    # Grated metal entry step
    add_box(bm_sh, (sx, sy - 3.42, 0.22), (1.35, 0.65, 0.16), mat_idx=IDX["steel_dark"])
    for kx in range(-4, 5):
        add_box(bm_sh, (sx + kx * 0.14, sy - 3.42, 0.31), (0.04, 0.56, 0.015), mat_idx=IDX["steel_galv"])

    # Side-mounted military ECU / HVAC unit offset 0.32m from -X wall on steel brackets with 2 VISIBLE insulated ducts & fan blades!
    hx, hy = sx - 1.88, sy - 0.85
    add_box(bm_sh, (hx, hy, 1.15), (0.85, 1.45, 1.55), mat_idx=IDX["tan_trim"])
    add_box(bm_sh, (hx, hy, 0.28), (0.92, 1.52, 0.24), mat_idx=IDX["steel_dark"])
    # Recessed circular fan shroud + 4 angled fan blades + protective grille crossbars!
    add_cylinder(bm_sh, (hx - 0.42, hy, 1.46), 0.34, 0.34, 0.10, segments=20, mat_idx=IDX["steel_dark"], rot_euler=(0, math.pi * 0.5, 0))
    for k in range(4):
        ang = k * (math.pi * 0.5)
        add_box(bm_sh, (hx - 0.46, hy + math.cos(ang) * 0.14, 1.46 + math.sin(ang) * 0.14),
                (0.03, 0.24, 0.06), mat_idx=IDX["steel_galv"], rot_euler=(ang + 0.35, 0, 0))
    for lz in (0.60, 0.72, 0.84, 0.96):
        add_box(bm_sh, (hx - 0.44, hy, lz), (0.04, 1.05, 0.035), mat_idx=IDX["steel_dark"])
    # 2 prominent black insulated supply/return HVAC ducts bridging clearly from ECU into shelter wall!
    for dy, dz in [(-0.36, 1.52), (0.36, 1.12)]:
        add_cylinder(bm_sh, (sx - 1.38, hy + dy, dz), 0.13, 0.13, 0.65, segments=14,
                     mat_idx=IDX["cable_black"], rot_euler=(0, math.pi * 0.5, 0))
        add_cylinder(bm_sh, (sx - 1.24, hy + dy, dz), 0.16, 0.16, 0.06, segments=14,
                     mat_idx=IDX["steel_galv"], rot_euler=(0, math.pi * 0.5, 0))

    # Side I/O MIL-SPEC patch panel on +X wall feeding the elevated cable bridge!
    add_box(bm_sh, (sx + 1.24, 0.0, 1.05), (0.14, 1.15, 0.95), mat_idx=IDX["steel_dark"])
    for ky in (-0.14, 0.0, 0.14):
        add_beam(bm_sh, (sx + 1.32, ky, 0.88), (-1.10, ky, 0.58), 0.044, mat_idx=IDX["cable_black"])
    # Rooftop tactical VHF whip antenna with coiled shock-spring base & ceramic insulator + GPS timing dome!
    add_box(bm_sh, (sx + 0.75, sy + 2.15, 2.86), (0.24, 0.24, 0.10), mat_idx=IDX["steel_dark"])
    add_cylinder(bm_sh, (sx + 0.75, sy + 2.15, 3.04), 0.055, 0.055, 0.28, segments=12, mat_idx=IDX["steel_galv"])
    add_cylinder(bm_sh, (sx + 0.75, sy + 2.15, 4.18), 0.022, 0.010, 2.05, segments=8, mat_idx=IDX["steel_dark"])
    add_cylinder(bm_sh, (sx - 0.65, sy - 2.10, 2.94), 0.14, 0.11, 0.16, segments=16, mat_idx=IDX["dish_white"])
    finalize_mesh_obj("Frag_Shelter", bm_sh, mats, parent=root, uv_scale=0.22)

    # 3. Frag_Dish_Base (Heavy bolted conical steel pedestal with bracketed junction box & slew ring drive motor!)
    bm_pb = bmesh.new()
    dx, dy = 3.0, 0.0
    add_cylinder(bm_pb, (dx, dy, 0.38), 0.88, 0.88, 0.12, segments=24, mat_idx=IDX["steel_dark"])
    for k in range(8):
        ang = k * (math.pi / 4.0)
        add_cylinder(bm_pb, (dx + math.cos(ang) * 0.74, dy + math.sin(ang) * 0.74, 0.46), 0.032, 0.032, 0.08, segments=8, mat_idx=IDX["chrome"])
    add_cylinder(bm_pb, (dx, dy, 1.18), 0.56, 0.38, 1.52, segments=24, mat_idx=IDX["olive_trim"])
    add_cylinder(bm_pb, (dx, dy, 1.98), 0.46, 0.46, 0.14, segments=24, mat_idx=IDX["steel_dark"])
    # Bracket-mounted servo junction box receiving cable bridge conduits!
    add_box(bm_pb, (dx - 0.58, dy, 0.92), (0.34, 0.52, 0.62), mat_idx=IDX["steel_dark"])
    add_box(bm_pb, (dx - 0.42, dy, 0.92), (0.24, 0.18, 0.42), mat_idx=IDX["steel_galv"])
    add_beam(bm_pb, (2.55, 0.0, 0.58), (dx - 0.58, 0.0, 0.64), 0.055, mat_idx=IDX["cable_black"])
    finalize_mesh_obj("Frag_Dish_Base", bm_pb, mats, parent=root)

    # 4. Dish_Train (0-1 azimuth yaw turret + heavy welded U-yoke fork + offset elevation jackscrew motor!)
    train_pivot = create_empty("Dish_Train", (dx, dy, 2.05), parent=root, size=0.9)
    train_pivot.rotation_euler = (0.0, 0.0, math.radians(train_deg))
    bm_tr = bmesh.new()
    add_cylinder(bm_tr, (0, 0, 0.14), 0.44, 0.44, 0.28, segments=24, mat_idx=IDX["tan_trim"])
    add_box(bm_tr, (0, 0, 0.32), (1.38, 0.44, 0.18), mat_idx=IDX["olive_trim"])
    for sx_y in (-0.61, 0.61):
        add_box(bm_tr, (sx_y, 0, 0.68), (0.16, 0.36, 0.74), mat_idx=IDX["olive_trim"])
        # Bolted trunnion bearing cap on top of each yoke ear!
        add_cylinder(bm_tr, (sx_y, 0, 0.96), 0.15, 0.15, 0.24, segments=16, mat_idx=IDX["steel_dark"], rot_euler=(0, math.pi * 0.5, 0))
    # Rear offset elevation jackscrew motor housing & linear actuator arm (real moment arm behind pivot axis!)
    add_box(bm_tr, (0.0, -0.36, 0.36), (0.28, 0.34, 0.22), mat_idx=IDX["steel_dark"])
    add_beam(bm_tr, (0.0, -0.44, 0.40), (0.0, -0.22, 0.72), 0.09, mat_idx=IDX["olive_trim"])
    add_beam(bm_tr, (0.0, -0.22, 0.72), (0.0, -0.08, 0.92), 0.055, mat_idx=IDX["chrome"])
    finalize_mesh_obj("Dish_Yoke_Mesh", bm_tr, mats, parent=train_pivot)

    # 5. Dish_Elev (0-1 elevation pitch rig at Z=+0.96m local -> 44-seg sculpted 3.5m concave parabolic dish!)
    elev_pivot = create_empty("Dish_Elev", (0.0, 0.0, 0.96), parent=train_pivot, size=0.9)
    elev_pivot.rotation_euler = (math.radians(elev_deg), 0.0, 0.0)
    bm_d = bmesh.new()
    dish_bm = bmesh.new()
    add_parabolic_dish(dish_bm, diameter=3.5, depth=0.60, thickness=0.065, n_rad=10, n_seg=44,
                       front_idx=IDX["dish_white"], back_idx=IDX["tan_trim"], rim_idx=IDX["steel_dark"])
    for v in dish_bm.verts:
        v.co.y += 0.38
    vmap = {v: bm_d.verts.new(v.co) for v in dish_bm.verts}
    for f in dish_bm.faces:
        nf = bm_d.faces.new([vmap[v] for v in f.verts])
        nf.material_index = f.material_index
    dish_bm.free()

    # Rear steel backing hub, offset actuator clevis lug & 8 curved-path rear stiffening ribs (ZERO front poke-through!)
    add_cylinder(bm_d, (0.0, 0.16, 0.0), 0.56, 0.42, 0.34, segments=22,
                 mat_idx=IDX["olive_trim"], rot_euler=(math.pi * 0.5, 0, 0))
    add_box(bm_d, (0.0, -0.06, -0.22), (0.26, 0.24, 0.34), mat_idx=IDX["steel_dark"])  # Offset actuator clevis lug!
    for k in range(8):
        ang = k * (math.pi / 4.0)
        ca, sa = math.cos(ang), math.sin(ang)
        # Follow exact parabolic back-shell curvature minus 0.05m offset in 2 clean segments -> NEVER clips front face!
        r0, r1, r2 = 0.44, 1.05, 1.62
        y0 = 0.38 + 0.60 * (r0 / 1.75) ** 2 - 0.12
        y1 = 0.38 + 0.60 * (r1 / 1.75) ** 2 - 0.12
        y2 = 0.38 + 0.60 * (r2 / 1.75) ** 2 - 0.10
        add_beam(bm_d, (ca * r0, y0, sa * r0), (ca * r1, y1, sa * r1), 0.052, mat_idx=IDX["olive_trim"])
        add_beam(bm_d, (ca * r1, y1, sa * r1), (ca * r2, y2, sa * r2), 0.044, mat_idx=IDX["olive_trim"])
    # Central LNB feed waveguide + 3 tripod support struts holding Cassegrain sub-reflector at focal point (Y = +1.72m)!
    add_cylinder(bm_d, (0.0, 0.58, 0.0), 0.15, 0.10, 0.44, segments=16,
                 mat_idx=IDX["steel_dark"], rot_euler=(math.pi * 0.5, 0, 0))
    add_cylinder(bm_d, (0.0, 1.72, 0.0), 0.28, 0.18, 0.16, segments=22,
                 mat_idx=IDX["dish_white"], rot_euler=(math.pi * 0.5, 0, 0))
    for k in range(3):
        ang = k * (2.0 * math.pi / 3.0) + math.pi * 0.5
        p_rim = (math.cos(ang) * 1.38, 0.78, math.sin(ang) * 1.38)
        p_sub = (math.cos(ang) * 0.22, 1.72, math.sin(ang) * 0.22)
        add_beam(bm_d, p_rim, p_sub, 0.042, mat_idx=IDX["steel_galv"])
    finalize_mesh_obj("SATCOM_Dish_Mesh", bm_d, mats, parent=elev_pivot)

    bm_r = bmesh.new()
    build_rubble_mound(bm_r, 0, 0, 4.8, 3.6, 1.2, IDX["rubble"], seed=502)
    r_obj = finalize_mesh_obj("Rubble_Base", bm_r, mats, parent=root)
    r_obj.hide_viewport = True
    r_obj.hide_render = True
    create_empty("Fire_Socket_0", (-2.35, 0.25, 2.2), parent=root)
    create_empty("Fire_Socket_1", (3.0, 0.0, 2.4), parent=root)
    create_empty("Smoke_Socket_0", (0.0, 0.0, 3.8), parent=root)
    return root


def main():
    clear_scene()
    root = build_satcom_terminal_iso(train_deg=0.0, elev_deg=35.0)
    export_gltf(root, os.path.join(OUT_DIR, "satcom_terminal_iso.gltf"))

    # Hero 3/4 view with dish trained toward camera (-148°, elev 32°) showing BOTH olive ISO shelter + HVAC ducts + cable bridge
    # AND the full concave front parabolic reflector + tripod Cassegrain sub-reflector & LNB feed horn!
    clear_scene()
    setup_studio_render(samples=48)
    build_satcom_terminal_iso(parent_loc=(0, 0, 0), train_deg=-148.0, elev_deg=32.0)
    render_camera("Cam_Satcom", (-9.5, -11.5, 5.2), (0.2, 0.0, 2.1), lens=40.0,
                  out_png=os.path.join(ARTIFACT_DIR, "comms_3_satcom_terminal.png"))


if __name__ == "__main__":
    main()
