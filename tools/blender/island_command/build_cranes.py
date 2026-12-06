"""Build Modular Ship-to-Shore (STS) Pier Cargo Gantry Cranes (ref1, ref2, ref3):
- crane_sts_blue.gltf   (Teal-Blue marine port crane — ref1/ref2)
- crane_sts_orange.gltf (Safety-Orange marine port crane — ref3)
Working 0-1 animated rig:
- Crane_Boom_Elev      (waterside outreach boom pivoting 0 deg horizontal .. +72 deg stowed up!)
- Crane_Trolley_Slide  (traveling trolley + under-slung glazed operator cab riding along boom)
- Crane_Spreader_Hoist (telescoping 40ft container spreader beam + steel hoist cables + Cargo_Attach_Socket)
18.0m rail gauge designed to sit modularly anywhere on pier_straight.gltf / quay_wall_straight.gltf!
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

OUT_DIR = os.path.join(REPO_ROOT, "assets", "buildings", "cranes")


def add_beam(bm, p0, p1, thickness, mat_idx):
    """Add a 3D structural box-girder beam connecting two world points p0 -> p1."""
    v0, v1 = Vector(p0), Vector(p1)
    dv = v1 - v0
    length = dv.length
    if length < 1e-4:
        return
    mid = 0.5 * (v0 + v1)
    yaw = math.atan2(dv.y, dv.x)
    pitch = -math.atan2(dv.z, math.hypot(dv.x, dv.y))
    add_box(bm, mid, (length, thickness, thickness), mat_idx=mat_idx, rot_euler=(0, pitch, yaw))


def build_sts_crane(variant_name, paint_key="crane_teal", parent_loc=(0, 0, 0),
                    boom_up=False, trolley_x=22.0, hoist_drop=11.0, attach_demo_container=False):
    """Build a fully rigged, modular, destructible Ship-to-Shore (STS) Container Gantry Crane.
    Orientation: Waterside outreach extends toward +X (over moored ship), Landside backreach toward -X.
    Rail travel axis is along Y (18.0m gauge in X: waterside rail at X=+9.0m, landside rail at X=-9.0m).
    """
    md = get_command_materials()
    mnames = [
        paint_key, "paint_white", "steel_dark", "trim_grey", "glass",
        "hazard_yellow", "paint_red", "light_bay", "rubble", "cont_red", "cont_blue"
    ]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}
    P = IDX[paint_key]

    root = create_empty(f"{variant_name}_Root", location=parent_loc)

    # Key structural dimensions (1:1 real-world Panamax/Post-Panamax STS crane):
    # Rail gauge: X = -9.0 (landside) to +9.0 (waterside), Wheelbase in Y: -9.5 to +9.5 (19.0m clear span!)
    # Main boom elevation height: Z = 27.5m, A-frame apex: Z = 43.0m
    rx = 9.0
    ry = 9.5
    boom_z = 27.5
    apex_z = 43.0

    # 1. Foundation_Base (crane rail steel I-beams flush on pier deck)
    bm_f = bmesh.new()
    for sx in (-1, 1):
        add_box(bm_f, (sx * rx, 0, 0.08), (0.36, 26.0, 0.16), mat_idx=IDX["steel_dark"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root)

    # 2. Portal Frame, Articulated Bogie Trucks, A-Frame Tower & Access Stairway (Frag_Portal_Legs)
    bm_p = bmesh.new()
    # 4 Articulated 8-wheel rail bogie equalizer beams at bottom of legs (with yellow storm bumpers!)
    for sx in (-1, 1):
        # Continuous sill beam tying front & rear legs along Y
        add_box(bm_p, (sx * rx, 0, 1.55), (1.45, 22.0, 1.15), mat_idx=P)
        for sy in (-1, 1):
            # Lower equalizer bogie housings + flanged steel rail wheels
            add_box(bm_p, (sx * rx, sy * 7.8, 0.65), (1.15, 5.4, 0.72), mat_idx=IDX["steel_dark"])
            for wy in (-2.0, -0.7, 0.7, 2.0):
                add_cylinder(bm_p, (sx * rx, sy * 7.8 + wy, 0.36), 0.34, 0.34, 0.75, segments=14,
                             mat_idx=IDX["trim_grey"], rot_euler=(0, math.pi * 0.5, 0))
            # Yellow safety bumper at bogie ends
            add_box(bm_p, (sx * rx, sy * 11.1, 0.95), (1.52, 0.35, 0.65), mat_idx=IDX["hazard_yellow"])

        # Main inclined box-girder portal legs rising from sill beam (Z=2.0) to boom girder level (Z=27.5)
        for sy in (-1, 1):
            p_bot = (sx * rx, sy * ry, 2.0)
            p_top = (sx * rx, sy * 7.2, boom_z)
            add_beam(bm_p, p_bot, p_top, 1.35, P)

        # Horizontal portal tie-beam at Z=13.5m (clears trucks/containers driving underneath!)
        add_beam(bm_p, (sx * rx, -8.3, 13.5), (sx * rx, 8.3, 13.5), 1.05, P)
        # Diagonal K-bracing meeting solidly into a gusset plate under boom girder (zero diamond gap!)
        add_beam(bm_p, (sx * rx, -8.0, 13.5), (sx * rx, 0.0, boom_z - 0.1), 0.72, P)
        add_beam(bm_p, (sx * rx, 8.0, 13.5), (sx * rx, 0.0, boom_z - 0.1), 0.72, P)
        add_box(bm_p, (sx * rx, 0.0, boom_z - 0.25), (1.42, 2.2, 1.15), mat_idx=P)

    # Cross-girders connecting waterside (+X) and landside (-X) legs at Z=21.5m & Z=27.5m (leaving huge portal clearance!)
    for sy in (-1, 1):
        add_beam(bm_p, (-rx, sy * 7.6, 21.5), (rx, sy * 7.6, 21.5), 1.10, P)
        add_beam(bm_p, (-rx, sy * 7.2, boom_z), (rx, sy * 7.2, boom_z), 1.35, P)
        # Diagonal knee struts supporting cross-girder
        add_beam(bm_p, (-rx, sy * 8.0, 14.5), (-4.5, sy * 7.6, 21.5), 0.72, P)
        add_beam(bm_p, (rx, sy * 8.0, 14.5), (4.5, sy * 7.6, 21.5), 0.72, P)

        # Upper A-frame apex tower legs rising from waterside & landside corners up to Z=43.0m!
        add_beam(bm_p, (rx, sy * 7.2, boom_z), (rx - 1.5, sy * 5.8, apex_z), 0.95, P)
        add_beam(bm_p, (-rx, sy * 7.2, boom_z), (rx - 1.5, sy * 5.8, apex_z), 0.88, P)
        # Backstay tension link from apex back to rear backreach girder (-X = -19.0m)!
        add_beam(bm_p, (rx - 1.5, sy * 5.8, apex_z), (-19.0, sy * 3.8, boom_z + 0.6), 0.42, P)

    # Top apex cross-head beam + red aviation obstruction beacon!
    add_beam(bm_p, (rx - 1.5, -6.2, apex_z), (rx - 1.5, 6.2, apex_z), 0.95, P)
    add_cylinder(bm_p, (rx - 1.5, 0.0, apex_z + 1.2), 0.08, 0.05, 1.8, segments=10, mat_idx=IDX["trim_grey"])
    add_cylinder(bm_p, (rx - 1.5, 0.0, apex_z + 2.2), 0.22, 0.22, 0.35, segments=12, mat_idx=IDX["paint_red"])

    # Fixed Landside Backreach Boom Girder + Perimeter Catwalk Handrails!
    for sy in (-1, 1):
        add_box(bm_p, (-5.5, sy * 3.8, boom_z + 0.35), (29.5, 0.85, 1.35), mat_idx=P)
        add_box(bm_p, (-5.5, sy * 3.25, boom_z - 0.15), (29.5, 0.35, 0.22), mat_idx=IDX["steel_dark"])
        # Continuous catwalk safety handrail along outer edge of backreach girder
        add_box(bm_p, (-5.5, sy * 4.35, boom_z + 1.95), (29.0, 0.06, 0.06), mat_idx=IDX["trim_grey"])
        add_box(bm_p, (-5.5, sy * 4.35, boom_z + 1.48), (29.0, 0.05, 0.05), mat_idx=IDX["trim_grey"])
        for px in range(-19, 10, 3):
            add_box(bm_p, (px, sy * 4.35, boom_z + 1.48), (0.06, 0.06, 1.05), mat_idx=IDX["trim_grey"])
    for bx in (-19.0, -14.0, -9.0, -4.0, 1.0, 6.0):
        add_box(bm_p, (bx, 0, boom_z + 0.95), (0.55, 7.6, 0.45), mat_idx=P)

    # Structurally anchored zig-zag maintenance stairway with brackets, landings & safety handrails!
    for f in range(6):
        z0 = 2.5 + f * 4.2
        z1 = z0 + 4.2
        y_a = 8.2 if (f % 2 == 0) else 5.0
        y_b = 5.0 if (f % 2 == 0) else 8.2
        add_beam(bm_p, (-rx - 1.05, y_a, z0), (-rx - 1.05, y_b, z1), 0.32, IDX["trim_grey"])
        add_beam(bm_p, (-rx - 1.45, y_a, z0 + 1.05), (-rx - 1.45, y_b, z1 + 1.05), 0.06, IDX["steel_dark"])
        add_box(bm_p, (-rx - 1.05, y_b, z1), (1.35, 1.45, 0.16), mat_idx=IDX["trim_grey"])
        # Structural bracket tying landing solidly to landside portal leg
        add_box(bm_p, (-rx - 0.55, y_b, z1 - 0.15), (1.1, 0.24, 0.24), mat_idx=P)
    # Landside cable power reel drum at base of landside sill
    add_cylinder(bm_p, (-rx - 0.95, -5.5, 2.1), 1.05, 1.05, 0.75, segments=18,
                 mat_idx=IDX["hazard_yellow"], rot_euler=(0, math.pi * 0.5, 0))

    finalize_mesh_obj("Frag_Portal_Legs", bm_p, mats, parent=root, origin_world=(0, 0, 16.0))

    # 3. Detailed Machinery House with Overhang Roof, Louvered HVAC Chillers, Framed Door & Catwalk (Frag_Machinery_House)
    bm_m = bmesh.new()
    mh_x, mh_z = -7.5, boom_z + 3.2
    add_box(bm_m, (mh_x, 0, mh_z), (11.5, 8.6, 4.4), mat_idx=IDX["paint_white"])
    add_box(bm_m, (mh_x, 0, mh_z + 2.32), (12.2, 9.2, 0.28), mat_idx=IDX["trim_grey"])
    # Twin rooftop HVAC chillers with top exhaust fans
    for dx, dy in [(-2.4, 1.8), (2.4, -1.8)]:
        add_box(bm_m, (mh_x + dx, dy, mh_z + 2.95), (2.4, 1.8, 1.1), mat_idx=IDX["trim_grey"])
        add_cylinder(bm_m, (mh_x + dx, dy, mh_z + 3.58), 0.52, 0.50, 0.22, segments=14, mat_idx=IDX["steel_dark"])
    # Framed recessed cooling louver banks & personnel maintenance door
    for sy in (-1, 1):
        add_box(bm_m, (mh_x + 1.2, sy * 4.34, mh_z + 0.2), (4.8, 0.16, 1.9), mat_idx=IDX["trim_grey"])
        add_box(bm_m, (mh_x + 1.2, sy * 4.40, mh_z + 0.2), (4.4, 0.08, 1.6), mat_idx=IDX["steel_dark"])
    add_box(bm_m, (mh_x - 3.6, -4.34, mh_z - 0.85), (1.35, 0.16, 2.35), mat_idx=IDX["trim_grey"])
    add_box(bm_m, (mh_x - 3.6, -4.40, mh_z - 0.85), (1.12, 0.08, 2.15), mat_idx=IDX["steel_dark"])
    finalize_mesh_obj("Frag_Machinery_House", bm_m, mats, parent=root, origin_world=(mh_x, 0, mh_z))

    # 4. Hinged Waterside Outreach Boom with Full Catwalk Handrails & Articulated Stowed Link Stays (Crane_Boom_Elev)
    boom_pivot = create_empty("Crane_Boom_Elev", location=(rx, 0.0, boom_z), parent=root, size=2.5)
    bm_b = bmesh.new()
    boom_len = 36.0
    for sy in (-1, 1):
        add_box(bm_b, (boom_len * 0.5, sy * 3.8, 0.35), (boom_len, 0.78, 1.25), mat_idx=P)
        add_box(bm_b, (boom_len * 0.5, sy * 3.25, -0.15), (boom_len, 0.32, 0.20), mat_idx=IDX["steel_dark"])
        # Continuous boom walkway safety handrail
        add_box(bm_b, (boom_len * 0.5, sy * 4.30, 1.85), (boom_len - 1.0, 0.06, 0.06), mat_idx=IDX["trim_grey"])
        add_box(bm_b, (boom_len * 0.5, sy * 4.30, 1.40), (boom_len - 1.0, 0.05, 0.05), mat_idx=IDX["trim_grey"])
        for px in range(2, int(boom_len), 4):
            add_box(bm_b, (px, sy * 4.30, 1.40), (0.06, 0.06, 1.0), mat_idx=IDX["trim_grey"])
        # Red/white aviation warning bands near outer boom tip
        add_box(bm_b, (boom_len - 2.0, sy * 3.8, 0.35), (3.8, 0.84, 1.30), mat_idx=IDX["paint_red"])
        add_box(bm_b, (boom_len - 5.8, sy * 3.8, 0.35), (3.6, 0.84, 1.30), mat_idx=IDX["paint_white"])
        # Articulated pivot hinge pin housing at X=0
        add_cylinder(bm_b, (0.0, sy * 3.8, 0.35), 0.55, 0.55, 1.35, segments=14,
                     mat_idx=IDX["steel_dark"], rot_euler=(math.pi * 0.5, 0, 0))
        if not boom_up:
            add_beam(bm_b, (-1.5, sy * 5.8, apex_z - boom_z), (16.5, sy * 3.8, 1.0), 0.14, IDX["steel_dark"])
            add_beam(bm_b, (-1.5, sy * 5.8, apex_z - boom_z), (32.5, sy * 3.8, 1.0), 0.14, IDX["steel_dark"])
    for bx in (4.0, 10.0, 16.0, 22.0, 28.0, 34.0):
        add_box(bm_b, (bx, 0, 0.90), (0.48, 7.6, 0.38), mat_idx=P)
    add_box(bm_b, (boom_len, 0, 0.35), (0.65, 8.2, 1.25), mat_idx=IDX["hazard_yellow"])
    finalize_mesh_obj("Frag_Boom_Arm", bm_b, mats, parent=boom_pivot)

    if boom_up:
        boom_pivot.rotation_euler = (0, math.radians(-70.0), 0)

    # 5. Traveling Trolley & Multi-Pane Glazed Operator Cab with Sheave Blocks (Crane_Trolley_Slide)
    tx_actual = -4.0 if boom_up else trolley_x
    trolley_root = create_empty("Crane_Trolley_Slide", location=(tx_actual, 0.0, boom_z - 0.25), parent=root, size=2.0)
    bm_tr = bmesh.new()
    add_box(bm_tr, (0, 0, 0.10), (4.8, 6.8, 0.65), mat_idx=IDX["steel_dark"])
    # 4 flanged trolley steel rail wheels riding on boom rails
    for wx in (-1.8, 1.8):
        for wy in (-3.25, 3.25):
            add_cylinder(bm_tr, (wx, wy, 0.05), 0.32, 0.32, 0.24, segments=12,
                         mat_idx=IDX["trim_grey"], rot_euler=(math.pi * 0.5, 0, 0))
    # Angled multi-pane glazed operator cabin with framing mullions & floor viewing window
    add_box(bm_tr, (0.6, 0, -1.55), (3.4, 2.3, 2.2), mat_idx=IDX["paint_white"])
    add_box(bm_tr, (0.6, 0, -1.65), (3.48, 2.36, 1.35), mat_idx=IDX["glass"])
    for sx in (-1.0, 0.6, 2.2):
        add_box(bm_tr, (sx, 0, -1.65), (0.12, 2.40, 1.45), mat_idx=IDX["steel_dark"])
    add_box(bm_tr, (0.6, 0, -2.72), (3.5, 2.4, 0.20), mat_idx=IDX["hazard_yellow"])
    finalize_mesh_obj("Trolley_Cab_Mesh", bm_tr, mats, parent=trolley_root)

    # 6. Telescopic 40ft Container Spreader + Sheaves + Corrugated Demo Container (ZERO clipping when stowed!)
    drop = 5.2 if boom_up else hoist_drop
    spreader_root = create_empty("Crane_Spreader_Hoist", location=(0.0, 0.0, -drop), parent=trolley_root, size=1.8)
    bm_sp = bmesh.new()
    # Telescopic spreader beams + central hydraulic powerpack + angled yellow corner guide flippers
    add_box(bm_sp, (0, 0, 0.45), (2.55, 12.3, 0.68), mat_idx=IDX["hazard_yellow"])
    add_box(bm_sp, (0, 0, 0.92), (2.2, 4.0, 0.52), mat_idx=IDX["steel_dark"])
    for sx in (-1.28, 1.28):
        for sy in (-6.05, 6.05):
            add_box(bm_sp, (sx, sy, 0.02), (0.30, 0.38, 0.52), mat_idx=IDX["steel_dark"])
            # Angled container alignment flipper
            add_box(bm_sp, (sx * 1.12, sy, -0.22), (0.14, 0.35, 0.45), mat_idx=IDX["hazard_yellow"], rot_euler=(0, sx * 0.35, 0))
    # 4 vertical steel hoist wire ropes cleanly reaching from spreader sheaves up to trolley drum!
    for sx in (-1.05, 1.05):
        for sy in (-2.2, 2.2):
            add_cylinder(bm_sp, (sx, sy, 1.15), 0.26, 0.26, 0.16, segments=12,
                         mat_idx=IDX["trim_grey"], rot_euler=(0, math.pi * 0.5, 0))
            add_cylinder(bm_sp, (sx, sy, drop * 0.5 + 0.55), 0.045, 0.045, max(0.8, drop - 1.1), segments=8, mat_idx=IDX["steel_dark"])
    # Corrugated 40ft ISO Shipping Container with vertical ribs & corner castings for studio showcase!
    if attach_demo_container and not boom_up:
        c_mat = IDX["cont_red"] if paint_key == "crane_teal" else IDX["cont_blue"]
        add_box(bm_sp, (0, 0, -1.35), (2.40, 12.16, 2.56), mat_idx=c_mat)
        # Side corrugated ribs & heavy corner castings
        for ry_c in range(-5, 6):
            add_box(bm_sp, (0, ry_c * 1.05, -1.35), (2.48, 0.28, 2.38), mat_idx=c_mat)
        for sx in (-1.18, 1.18):
            for sy in (-5.98, 5.98):
                for sz in (-0.12, -2.58):
                    add_box(bm_sp, (sx, sy, sz), (0.20, 0.22, 0.20), mat_idx=IDX["steel_dark"])
    finalize_mesh_obj("Spreader_Hoist_Mesh", bm_sp, mats, parent=spreader_root)
    create_empty("Cargo_Attach_Socket", (0, 0, -0.05), parent=spreader_root, size=1.5)

    # 7. Rubble & Gameplay Sockets
    rubble = build_rubble_mound("Rubble_Base", 18.0, 20.0, 3.8, mats, IDX["rubble"], IDX["steel_dark"], root, seed=701)
    create_empty("Hit_Center", (0, 0, 18.0), parent=root)
    create_empty("Fire_Socket_0", (mh_x, 0, mh_z + 1.0), parent=root)
    create_empty("Fire_Socket_1", (0, 0, 12.0), parent=root)
    create_empty("Smoke_Socket_0", (mh_x, 0, mh_z + 3.0), parent=root)
    return root, rubble


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    get_command_materials(force_regen=False)

    # Export clean modular GLTFs (working horizontal boom, no demo container attached!)
    for name, pkey in [("crane_sts_blue", "crane_teal"), ("crane_sts_orange", "crane_orange")]:
        clear_scene()
        root, _ = build_sts_crane(name, pkey, (0, 0, 0), boom_up=False, trolley_x=18.0, hoist_drop=8.0, attach_demo_container=False)
        export_gltf(root, os.path.join(OUT_DIR, f"{name}.gltf"))

    # Studio Showcase Renders:
    # Show Blue STS Crane actively lifting a 40ft shipping container + Orange STS Crane with boom stowed UP (ref2/ref3!)
    clear_scene()
    setup_studio_render(samples=48, res_x=1280, res_y=800)
    _, r1 = build_sts_crane("crane_sts_blue", "crane_teal", (0.0, -24.0, 0.0),
                            boom_up=False, trolley_x=22.0, hoist_drop=12.0, attach_demo_container=True)
    _, r2 = build_sts_crane("crane_sts_orange", "crane_orange", (0.0, 22.0, 0.0),
                            boom_up=True, trolley_x=-4.0, hoist_drop=3.5, attach_demo_container=False)
    r1.hide_render = True
    r2.hide_render = True

    render_camera(
        os.path.join(ARTIFACT_DIR, "cmd_cranes_1_active_stowed.png"),
        cam_pos=(68.0, -88.0, 34.0),
        target_pos=(6.0, -2.0, 19.0),
        lens=32.0,
    )
    render_camera(
        os.path.join(ARTIFACT_DIR, "cmd_cranes_2_trolley_closeup.png"),
        cam_pos=(48.0, -52.0, 22.0),
        target_pos=(10.0, -24.0, 20.0),
        lens=36.0,
    )


if __name__ == "__main__":
    main()
