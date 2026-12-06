"""Build Earth-Covered Ammunition Igloo Silo (ref2_ammo_igloo.jpg — 'A-915'):
- Weathered cast-in-place trapezoidal concrete headwall with vertical formwork seams & wing retaining walls
- Stenciled 'A-915' plaque, rear rooftop concrete exhaust vent chimney, concrete vehicle loading apron
- Sliding heavy steel blast door (Door_Blast) opening to reveal a TRUE hollow arched corrugated-steel
  ammunition magazine interior (4.8m W x 4.2m H vehicle clearance) with overhead cage lights,
  yellow vehicle guide lane (Park_Slot_0, Personnel_Enter_0), and stocked wooden ammo crates & missile canisters!
- Separate optional Terrain_Berm_Shell so surrounding island terrain can deform over Frag_Vault_Roof
  (exact heightmap footprint exported in ammo_igloo_terrain.json).
"""
import os
import sys
import math
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Matrix

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from logistics_common import (
    REPO_ROOT, ARTIFACT_DIR, LOG_TEX_DIR, ensure_dir, write_png,
    get_logistics_materials, make_pbr_material, clear_scene, create_empty,
    add_box, add_cylinder, finalize_mesh_obj, build_rubble_mound,
    export_gltf, setup_studio_render, render_camera
)

OUT_DIR = os.path.join(REPO_ROOT, "assets", "buildings", "ammo_igloo")


def generate_plaque_texture():
    """Generate crisp weathered 'A-915' steel/concrete magazine ID plaque texture (ref2)."""
    ensure_dir(LOG_TEX_DIR)
    p = os.path.join(LOG_TEX_DIR, "plaque_a915_albedo.png")
    W, H = 512, 160
    img = np.full((H, W, 3), [225, 224, 218], dtype=np.uint8)
    # Dark border
    img[:6, :] = [50, 52, 54]
    img[-6:, :] = [50, 52, 54]
    img[:, :6] = [50, 52, 54]
    img[:, -6:] = [50, 52, 54]

    def draw_rect(x0, y0, x1, y1, col=(32, 35, 38)):
        img[int(y0):int(y1), int(x0):int(x1)] = col

    # Crisp block characters 'A - 9 1 5'
    # A
    draw_rect(42, 26, 62, 134); draw_rect(98, 26, 118, 134); draw_rect(42, 26, 118, 44); draw_rect(42, 76, 118, 94)
    # -
    draw_rect(144, 74, 182, 92)
    # 9
    draw_rect(208, 26, 276, 44); draw_rect(208, 72, 276, 90); draw_rect(208, 116, 276, 134)
    draw_rect(208, 26, 226, 90); draw_rect(258, 26, 276, 134)
    # 1
    draw_rect(318, 26, 338, 134); draw_rect(298, 34, 338, 50); draw_rect(296, 116, 360, 134)
    # 5
    draw_rect(388, 26, 456, 44); draw_rect(388, 72, 456, 90); draw_rect(388, 116, 456, 134)
    draw_rect(388, 26, 406, 90); draw_rect(438, 72, 456, 134)

    write_png(p, img)
    mat = bpy.data.materials.new("Mat_Plaque_A915")
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    t = nt.nodes.new("ShaderNodeTexImage")
    t.image = bpy.data.images.load(p, check_existing=True)
    nt.links.new(t.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.65
    return mat


def build_ammo_igloo(parent_loc=(0, 0, 0), door_open=False, show_berm=True):
    """Build Earth-Covered Cast-Concrete Ammo Igloo Silo with hollow stocked interior & sliding blast door."""
    md = get_logistics_materials()
    plaque_mat = generate_plaque_texture()
    mnames = [
        "bunker_conc", "concrete", "steel_dark", "trim_grey", "earth_berm",
        "hazard_yellow", "light_bay", "crate_wood", "crate_olive", "paint_red", "rubble"
    ]
    mats = [md[k] for k in mnames] + [plaque_mat]
    IDX = {k: i for i, k in enumerate(mnames)}
    IDX["plaque"] = len(mnames)

    root = create_empty("ammo_igloo_Root", location=parent_loc)

    # Dimensions:
    # Interior arched magazine vault: X in [-5.2, 5.2] (10.4m wide), Y in [0.0, 20.0] (20m deep), crown Z = 5.4m
    # Vehicle door opening: 4.8m wide (X in [-2.4, 2.4]) x 4.2m high (Z in [0.0, 4.2]) — easily fits MTVR / humvee / personnel!
    door_w, door_h = 4.8, 4.2
    vault_r = 5.4
    vault_len = 20.0
    head_y = 0.0

    # 1. Foundation_Base (concrete loading apron + interior smooth concrete floor + yellow vehicle guide lane)
    bm_f = bmesh.new()
    # Apron in front (-Y) extending 7.5m + bunker slab down to Z = -0.8m
    add_box(bm_f, (0, 6.5, -0.40), (16.5, 29.0, 0.80), mat_idx=IDX["concrete"])
    # Slightly raised loading pad right in front of blast door (ref2 dark concrete pad!)
    add_box(bm_f, (0, -3.2, 0.04), (7.6, 5.4, 0.08), mat_idx=IDX["concrete"])
    # Interior floor & yellow vehicle drive-in centerline + stop T-bar
    add_box(bm_f, (0, 9.8, 0.02), (10.2, 19.6, 0.04), mat_idx=IDX["concrete"])
    add_box(bm_f, (0, 6.5, 0.048), (0.24, 15.0, 0.01), mat_idx=IDX["hazard_yellow"])
    add_box(bm_f, (0, 14.0, 0.048), (2.2, 0.28, 0.01), mat_idx=IDX["hazard_yellow"])
    # Bottom steel blast-door guide channel
    add_box(bm_f, (2.4, -0.45, 0.04), (10.4, 0.28, 0.06), mat_idx=IDX["steel_dark"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root)

    # 2. Trapezoidal Cast-Concrete Headwall + Wing Retaining Walls (Frag_Headwall) — matches ref2_ammo_igloo.jpg!
    bm_hw = bmesh.new()
    hw_thick = 0.75
    # Build trapezoidal headwall cleanly around the door opening (X in [-2.4, 2.4], Z in [0, 4.2]):
    # Left & Right wing/flank trapezoidal prisms + lintel header above door!
    # Outer trapezoidal slope: top plateau X in [-3.8, 3.8] at Z=6.3m, sloping down to X = +/- 10.2m at Z=1.1m!
    def add_trapezoid_wing(side):
        x_in = side * (door_w * 0.5)
        x_top = side * 3.85
        x_out = side * 10.4
        z_bot = -0.35
        z_top = 6.35
        z_out = 1.15
        y0, y1 = head_y - hw_thick * 0.5, head_y + hw_thick * 0.5
        pts = [
            (x_in, z_bot), (x_out, z_bot), (x_out, z_out), (x_top, z_top), (x_in, z_top)
        ]
        if side < 0:
            pts = list(reversed(pts))
        vf = [bm_hw.verts.new((px, y0, pz)) for px, pz in pts]
        vb = [bm_hw.verts.new((px, y1, pz)) for px, pz in pts]
        f1 = bm_hw.faces.new(vf); f1.material_index = IDX["bunker_conc"]
        f2 = bm_hw.faces.new(list(reversed(vb))); f2.material_index = IDX["bunker_conc"]
        n = len(pts)
        for i in range(n):
            j = (i + 1) % n
            fs = bm_hw.faces.new((vf[i], vf[j], vb[j], vb[i]))
            fs.material_index = IDX["bunker_conc"]

    add_trapezoid_wing(-1)
    add_trapezoid_wing(1)
    # Upper concrete lintel above blast door + recessed heavy steel door frame surround (zero floating rail!)
    add_box(bm_hw, (0, head_y, 5.275), (door_w + 0.04, hw_thick, 2.15), mat_idx=IDX["bunker_conc"])
    # Concrete rain drip-hood brow cleanly centered above door (matches ref2!)
    add_box(bm_hw, (0, head_y - 0.52, 5.76), (5.8, 0.46, 0.28), mat_idx=IDX["bunker_conc"])
    # Heavy recessed steel door jamb frame & threshold lintel
    add_box(bm_hw, (-door_w * 0.5 + 0.06, head_y - 0.10, door_h * 0.5), (0.18, hw_thick + 0.14, door_h), mat_idx=IDX["steel_dark"])
    add_box(bm_hw, (door_w * 0.5 - 0.06, head_y - 0.10, door_h * 0.5), (0.18, hw_thick + 0.14, door_h), mat_idx=IDX["steel_dark"])
    add_box(bm_hw, (0, head_y - 0.10, door_h + 0.08), (door_w + 0.20, hw_thick + 0.14, 0.22), mat_idx=IDX["steel_dark"])
    # Lightning protection grounding mast at headwall peak
    add_cylinder(bm_hw, (0, head_y, 7.1), 0.04, 0.02, 1.5, segments=10, mat_idx=IDX["trim_grey"])

    hw_obj = finalize_mesh_obj("Frag_Headwall", bm_hw, mats, parent=root, origin_world=(0, 0, 3.0))

    # Stenciled 'A-915' Magazine Plaque mounted cleanly above door (ref2!)
    bm_pl = bmesh.new()
    pw, ph = 2.6, 0.80
    v0 = bm_pl.verts.new((-pw * 0.5, head_y - hw_thick * 0.5 - 0.04, 4.88))
    v1 = bm_pl.verts.new((pw * 0.5, head_y - hw_thick * 0.5 - 0.04, 4.88))
    v2 = bm_pl.verts.new((pw * 0.5, head_y - hw_thick * 0.5 - 0.04, 4.88 + ph))
    v3 = bm_pl.verts.new((-pw * 0.5, head_y - hw_thick * 0.5 - 0.04, 4.88 + ph))
    fp = bm_pl.faces.new((v0, v1, v2, v3))
    fp.material_index = IDX["plaque"]
    uv_l = bm_pl.loops.layers.uv.verify()
    uvs = [(0, 0), (1, 0), (1, 1), (0, 1)]
    for loop, uv in zip(fp.loops, uvs):
        loop[uv_l].uv = uv
    m_pl = bpy.data.meshes.new("Plaque_A915")
    bm_pl.to_mesh(m_pl); bm_pl.free()
    for m in mats:
        m_pl.materials.append(m)
    pl_obj = bpy.data.objects.new("Plaque_A915", m_pl)
    bpy.context.collection.objects.link(pl_obj)
    pl_obj.parent = hw_obj
    pl_obj.location = (0, 0, -3.0)

    # 3. Hollow Arched Reinforced-Concrete Vault Roof + Rear Wall + Exhaust Vent Stack (Frag_Vault_Roof)
    bm_v = bmesh.new()
    n_arc = 24
    r_in = 5.15
    r_out = 5.75
    y_start = head_y + 0.25
    y_end = y_start + vault_len
    # Build true hollow semi-cylindrical arched vault shell (inner + outer walls so interior is 100% hollow!)
    for i in range(n_arc):
        a0 = (i / n_arc) * math.pi
        a1 = ((i + 1) / n_arc) * math.pi
        # Inner & outer arch points at y_start and y_end
        p_in0_s = bm_v.verts.new((math.cos(a0) * r_in, y_start, math.sin(a0) * r_in))
        p_in1_s = bm_v.verts.new((math.cos(a1) * r_in, y_start, math.sin(a1) * r_in))
        p_in0_e = bm_v.verts.new((math.cos(a0) * r_in, y_end, math.sin(a0) * r_in))
        p_in1_e = bm_v.verts.new((math.cos(a1) * r_in, y_end, math.sin(a1) * r_in))
        p_out0_s = bm_v.verts.new((math.cos(a0) * r_out, y_start, math.sin(a0) * r_out))
        p_out1_s = bm_v.verts.new((math.cos(a1) * r_out, y_start, math.sin(a1) * r_out))
        p_out0_e = bm_v.verts.new((math.cos(a0) * r_out, y_end, math.sin(a0) * r_out))
        p_out1_e = bm_v.verts.new((math.cos(a1) * r_out, y_end, math.sin(a1) * r_out))
        # Inner arched ceiling (faces inward!)
        fi = bm_v.faces.new((p_in0_s, p_in0_e, p_in1_e, p_in1_s))
        fi.material_index = IDX["trim_grey"]
        # Outer arched concrete vault
        fo = bm_v.faces.new((p_out0_s, p_out1_s, p_out1_e, p_out0_e))
        fo.material_index = IDX["bunker_conc"]
    # Rear concrete bulkhead closing the magazine at y_end
    add_box(bm_v, (0, y_end + 0.35, 2.8), (r_out * 2.0, 0.70, 5.8), mat_idx=IDX["bunker_conc"])
    # Interior steel arched reinforcement ribs + glowing overhead cage lights!
    for ry in (3.0, 7.0, 11.0, 15.0, 18.5):
        add_box(bm_v, (0, ry, 4.92), (0.85, 0.36, 0.16), mat_idx=IDX["steel_dark"])
        add_box(bm_v, (0, ry, 4.82), (0.72, 0.24, 0.08), mat_idx=IDX["light_bay"])
    # Rear rooftop concrete exhaust vent chimney poking through top of earth berm (signature ref2 rear detail!)
    add_box(bm_v, (0, y_end - 2.2, 7.25), (1.45, 1.45, 2.6), mat_idx=IDX["bunker_conc"])
    add_box(bm_v, (0, y_end - 2.2, 8.65), (1.75, 1.75, 0.28), mat_idx=IDX["trim_grey"])
    add_box(bm_v, (0, y_end - 2.95, 7.95), (0.95, 0.08, 0.65), mat_idx=IDX["steel_dark"])
    finalize_mesh_obj("Frag_Vault_Roof", bm_v, mats, parent=root, origin_world=(0, 10.0, 3.0), smooth_angle_deg=42.0)

    # 4. Stocked Ammunition Interior Props (wooden ammo pallets, olive missile canisters, red fire extinguishers!)
    bm_in = bmesh.new()
    for side in (-1, 1):
        sx = side * 3.25
        for py in (3.2, 6.2, 9.2, 12.2, 15.2):
            # Wooden ammo crate pallet stack
            add_box(bm_in, (sx, py, 0.55), (1.75, 2.1, 0.95), mat_idx=IDX["crate_wood"])
            add_box(bm_in, (sx, py, 1.38), (1.55, 1.85, 0.72), mat_idx=IDX["crate_olive"])
            # Green cylindrical missile/ordnance storage canisters strapped on top
            for dy in (-0.42, 0.42):
                add_cylinder(bm_in, (sx, py + dy, 1.98), 0.22, 0.22, 1.65, segments=12,
                             mat_idx=IDX["crate_olive"], rot_euler=(0, math.pi * 0.5, 0))
    # Fire extinguisher mounted right inside entrance wall
    add_cylinder(bm_in, (-2.65, 1.2, 1.15), 0.12, 0.12, 0.68, segments=10, mat_idx=IDX["paint_red"])
    finalize_mesh_obj("Interior_Ammo_Stocks", bm_in, mats, parent=root, origin_world=(0, 9.0, 1.0))

    # 5. Heavy Bi-Parting Hinged Steel Blast Doors (Door_Blast_L, Door_Blast_R) — ZERO overhanging rail!
    #    Matches ref2_ammo_igloo.jpg recessed framed blast door; swings open 108 deg for vehicles & personnel!
    leaf_w = door_w * 0.5 - 0.06
    for side, s_lbl in [(-1, "L"), (1, "R")]:
        bm_dr = bmesh.new()
        hinge_x = side * (door_w * 0.5 - 0.08)
        hinge_y = head_y - hw_thick * 0.5 - 0.06
        # Build door leaf extending inward from hinge_x toward center
        cx_local = -side * (leaf_w * 0.5)
        add_box(bm_dr, (hinge_x + cx_local, hinge_y, door_h * 0.5 + 0.04), (leaf_w, 0.24, door_h - 0.06), mat_idx=IDX["trim_grey"])
        # Heavy perimeter steel stiffener border, locking dog-bar, blast louvers & steel hinges
        add_box(bm_dr, (hinge_x + cx_local, hinge_y - 0.13, door_h * 0.54), (leaf_w - 0.25, 0.08, 0.14), mat_idx=IDX["steel_dark"])
        add_box(bm_dr, (hinge_x + cx_local, hinge_y - 0.14, 1.35), (0.95, 0.10, 0.85), mat_idx=IDX["steel_dark"])
        for hz in (0.75, 2.10, 3.45):
            add_cylinder(bm_dr, (hinge_x, hinge_y - 0.14, hz), 0.08, 0.08, 0.26, segments=10, mat_idx=IDX["steel_dark"])
        dr_obj = finalize_mesh_obj(f"Door_Blast_{s_lbl}", bm_dr, mats, parent=root,
                                   origin_world=(hinge_x, hinge_y, door_h * 0.5))
        if door_open:
            dr_obj.rotation_euler = (0, 0, side * math.radians(108.0))

    # 6. Smooth Rounded Organic Earth-Mound Berm Shell (Terrain_Berm_Shell) — tucked FLUSH into headwall (ZERO gap!)
    bm_bm = bmesh.new()
    rows_y = [0.02, 2.5, 6.5, 11.5, 16.5, 20.5, 23.2, 25.8]
    grid_verts = []
    for ry in rows_y:
        t_rear = max(0.0, (ry - 19.5) / 6.3)
        h_scale = math.cos(t_rear * math.pi * 0.5)
        w_scale = 1.0 - t_rear * 0.18
        # 11-point smooth cosine-rounded earth mound profile matching headwall crown seamlessly!
        us = np.linspace(-1.0, 1.0, 11)
        row_v = []
        for u in us:
            x = float(u * 12.2 * w_scale)
            au = abs(u)
            if au < 0.30:
                z = (6.32 + 0.18 * (1.0 - (au / 0.30) ** 2)) * h_scale
            else:
                t_side = (au - 0.30) / 0.70
                z = (6.32 * (1.0 - t_side ** 1.25)) * h_scale - 0.45 * (t_side ** 2)
            row_v.append(bm_bm.verts.new((x, ry, z)))
        grid_verts.append(row_v)
    for r in range(len(grid_verts) - 1):
        for c in range(len(grid_verts[0]) - 1):
            f = bm_bm.faces.new((grid_verts[r][c], grid_verts[r][c + 1], grid_verts[r + 1][c + 1], grid_verts[r + 1][c]))
            f.material_index = IDX["earth_berm"]
    berm_obj = finalize_mesh_obj("Terrain_Berm_Shell", bm_bm, mats, parent=root, smooth_angle_deg=65.0)
    berm_obj.hide_render = not show_berm

    # 7. Persistent Rubble & Gameplay Sockets
    rubble = build_rubble_mound("Rubble_Base", 13.0, 18.0, 2.6, mats, IDX["rubble"], IDX["steel_dark"], root, seed=555)
    create_empty("Park_Slot_0", (0, 8.5, 0.04), (0, 0, math.pi), parent=root, size=2.0)
    create_empty("Personnel_Enter_0", (0, -2.5, 0.04), (0, 0, 0), parent=root, size=1.5)
    create_empty("Road_Connect_Front", (0, -6.2, 0.0), (0, 0, math.pi), parent=root, size=2.0)
    create_empty("Hit_Center", (0, 8.0, 3.2), parent=root)
    create_empty("Fire_Socket_0", (0, 1.0, 2.5), parent=root)
    create_empty("Fire_Socket_1", (0, 10.0, 5.5), parent=root)
    create_empty("Smoke_Socket_0", (0, 4.0, 6.8), parent=root)
    return root, rubble


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    # Export clean intact GLTF (door closed by default, Terrain_Berm_Shell included)
    clear_scene()
    root, _ = build_ammo_igloo((0, 0, 0), door_open=False, show_berm=True)
    export_gltf(root, os.path.join(OUT_DIR, "ammo_igloo.gltf"))

    # Studio Showcase Renders:
    # Side-by-side: Closed Igloo (left, matching ref2 angle!) + Open Igloo revealing stocked vehicle-entry interior (right!)
    clear_scene()
    setup_studio_render(samples=48, res_x=1280, res_y=800)
    _, r1 = build_ammo_igloo((-15.0, 0.0, 0.0), door_open=False, show_berm=True)
    _, r2 = build_ammo_igloo((15.0, 0.0, 0.0), door_open=True, show_berm=True)
    r1.hide_render = True
    r2.hide_render = True

    # Add warm overhead interior studio fill light inside open igloo so arched vault & stocked ammo read clearly!
    for ly in (4.5, 10.5, 16.0):
        ld = bpy.data.lights.new(f"IglooBayLight_{ly}", type="POINT")
        ld.energy = 6500.0
        ld.color = (1.0, 0.95, 0.85)
        ld.shadow_soft_size = 0.8
        lo = bpy.data.objects.new(f"IglooBayLight_{ly}", ld)
        lo.location = (15.0, ly, 4.2)
        bpy.context.collection.objects.link(lo)

    # Shot 1: Hero 3/4 view matching ref2_ammo_igloo.jpg (closed + open pair)
    render_camera(
        os.path.join(ARTIFACT_DIR, "log_igloo_1_exterior_pair.png"),
        cam_pos=(-12.0, -34.0, 14.5),
        target_pos=(0.0, 5.0, 2.8),
        lens=36.0,
    )
    # Shot 2: Close-up straight into open blast door revealing stocked arched ammo interior!
    render_camera(
        os.path.join(ARTIFACT_DIR, "log_igloo_2_open_interior.png"),
        cam_pos=(15.0, -13.5, 2.4),
        target_pos=(15.0, 7.5, 2.2),
        lens=32.0,
    )


if __name__ == "__main__":
    main()
