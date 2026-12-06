"""Build Civilian Indo-Pacific / Mediterranean Coastal Village Houses (Pass 2 AAA polish):
- Properly framed louvered shutters (solid stiles + rails, zero floating slats!), reflective glazed windows
- 2-story balcony cleanly framed with mid-rail & vertical balusters, zero shutter clipping, French door access,
  sloped concrete stair stringer & proper top landing, rooftop water tank on level flat rear terrace (zero roof clipping!)
- 1-story lean-to shed roof with down-slope corrugations, wall flashing & timber door; porch post shoes & solid steps.
"""
import os
import sys
import math
import bpy
import bmesh

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from civilian_common import (
    OUT_DIR, ARTIFACT_DIR, get_civilian_materials, clear_scene,
    create_empty, add_box, add_cylinder, add_beam, finalize_mesh_obj,
    build_rubble_mound, export_gltf, setup_studio_render, render_camera
)


def _get_house_mats():
    md = get_civilian_materials()
    mnames = [
        "stucco", "clay_tiles", "concrete", "wood", "wood_dark",
        "shutter_blue", "shutter_green", "corrug_rust", "steel_dark",
        "steel_galv", "glass", "tank_blue", "paint_white", "rubble"
    ]
    return [md[k] for k in mnames], {k: i for i, k in enumerate(mnames)}


def _add_shuttered_window(bm, cx, y_face, z_center, w, h, normal_y, shutter_idx, wood_idx, glass_idx, conc_idx, is_door=False):
    """Add a recessed coastal window/French door with stone sill, reflective glass, mullions & FULLY FRAMED louvered shutters."""
    s = normal_y
    if not is_door:
        add_box(bm, (cx, y_face + s * 0.08, z_center - h * 0.5 - 0.06), (w + 0.26, 0.24, 0.11), mat_idx=conc_idx)
    add_box(bm, (cx, y_face + s * 0.05, z_center + h * 0.5 + 0.06), (w + 0.22, 0.16, 0.10), mat_idx=conc_idx)
    # Recessed dark timber outer casing + reflective dark blue-teal glazing + crisp mullions
    add_box(bm, (cx, y_face + s * 0.02, z_center), (w + 0.12, 0.12, h + 0.10), mat_idx=wood_idx)
    add_box(bm, (cx, y_face + s * 0.055, z_center), (w - 0.08, 0.04, h - 0.08), mat_idx=glass_idx)
    add_box(bm, (cx, y_face + s * 0.08, z_center), (0.05, 0.04, h - 0.08), mat_idx=wood_idx)
    add_box(bm, (cx, y_face + s * 0.08, z_center), (w - 0.08, 0.04, 0.05), mat_idx=wood_idx)
    # Hinged-open FULLY FRAMED coastal shutters (solid outer stiles + top/bot rails + recessed louver panel!)
    sw = w * 0.44
    for side in (-1, 1):
        sx = cx + side * (w * 0.5 + sw * 0.5 + 0.07)
        # Solid backing frame panel
        add_box(bm, (sx, y_face + s * 0.05, z_center), (sw, 0.045, h), mat_idx=shutter_idx)
        # Raised left/right vertical stiles & top/bottom rails framing the louvers!
        for ox in (-sw * 0.42, sw * 0.42):
            add_box(bm, (sx + ox, y_face + s * 0.075, z_center), (0.065, 0.03, h), mat_idx=shutter_idx)
        for oz in (-h * 0.45, h * 0.45):
            add_box(bm, (sx, y_face + s * 0.075, z_center + oz), (sw, 0.03, 0.075), mat_idx=shutter_idx)
        # Louver slats recessed neatly inside frame stiles
        for k in range(-3, 4):
            add_box(bm, (sx, y_face + s * 0.082, z_center + k * (h * 0.115)), (sw - 0.12, 0.02, 0.026), mat_idx=wood_idx)


def _add_paneled_door(bm, cx, y_face, z_bot, w, h, normal_y, wood_idx, frame_idx, handle_idx, conc_idx):
    """Add a detailed framed coastal wooden door with recessed panels, lintel, threshold & handle."""
    s = normal_y
    zc = z_bot + h * 0.5
    add_box(bm, (cx, y_face + s * 0.06, z_bot + 0.04), (w + 0.24, 0.22, 0.08), mat_idx=conc_idx)
    add_box(bm, (cx, y_face + s * 0.05, z_bot + h + 0.06), (w + 0.24, 0.16, 0.10), mat_idx=conc_idx)
    add_box(bm, (cx, y_face + s * 0.03, zc), (w + 0.12, 0.12, h), mat_idx=frame_idx)
    add_box(bm, (cx, y_face + s * 0.07, zc), (w - 0.06, 0.06, h - 0.06), mat_idx=wood_idx)
    add_box(bm, (cx + w * 0.34, y_face + s * 0.11, z_bot + 1.02), (0.14, 0.05, 0.04), mat_idx=handle_idx)


def _add_gable_roof(bm, cx, cy, z_eave, w, d, ridge_h, roof_idx, wood_idx, stucco_idx, overhang=0.55):
    hw, hd = w * 0.5, d * 0.5
    ohw, ohd = hw + overhang, hd + overhang
    slope_len = math.hypot(ohd, ridge_h)
    pitch = math.atan2(ridge_h, ohd)
    for side in (-1, 1):
        ry = cy + side * (ohd * 0.5)
        rz = z_eave + ridge_h * 0.5
        add_box(bm, (cx, ry, rz), (ohw * 2.0, slope_len + 0.12, 0.16),
                mat_idx=roof_idx, rot_euler=(-side * pitch, 0, 0))
    add_cylinder(bm, (cx, cy, z_eave + ridge_h + 0.07), 0.14, 0.14, ohw * 2.02, segments=12,
                 mat_idx=roof_idx, rot_euler=(0, math.pi * 0.5, 0))
    # Continuous timber fascia soffit under overhangs
    for side in (-1, 1):
        add_box(bm, (cx, cy + side * (hd + overhang - 0.08), z_eave - 0.10), (ohw * 2.0, 0.08, 0.16), mat_idx=wood_idx)
    for side in (-1, 1):
        gx = cx + side * (hw - 0.10)
        v0 = bm.verts.new((gx, cy - hd, z_eave))
        v1 = bm.verts.new((gx, cy + hd, z_eave))
        v2 = bm.verts.new((gx, cy, z_eave + ridge_h))
        v0b = bm.verts.new((gx - side * 0.22, cy - hd, z_eave))
        v1b = bm.verts.new((gx - side * 0.22, cy + hd, z_eave))
        v2b = bm.verts.new((gx - side * 0.22, cy, z_eave + ridge_h))
        for verts in [(v0, v1, v2), (v1b, v0b, v2b)]:
            try:
                f = bm.faces.new(verts if side > 0 else tuple(reversed(verts)))
                f.material_index = stucco_idx
            except ValueError:
                pass


def _add_ac_unit(bm, center, rot_z, galv_idx, dark_idx):
    cx, cy, cz = center
    add_box(bm, (cx, cy, cz), (0.88, 0.38, 0.62), mat_idx=galv_idx, rot_euler=(0, 0, rot_z))
    add_cylinder(bm, (cx - math.sin(rot_z) * 0.20, cy + math.cos(rot_z) * 0.20, cz), 0.21, 0.21, 0.05, segments=14,
                 mat_idx=dark_idx, rot_euler=(math.pi * 0.5, 0, rot_z))


def build_coastal_house_small(parent_loc=(0, 0, 0)):
    """Build 1-Story Weathered Coastal Village House (Pass 2 AAA)."""
    mats, IDX = _get_house_mats()
    root = create_empty("coastal_house_small_Root", location=parent_loc)

    bm_f = bmesh.new()
    add_box(bm_f, (0.0, 0.0, -0.15), (9.8, 7.4, 0.90), mat_idx=IDX["concrete"])
    # Clean solid concrete porch steps (zero riser gap!)
    add_box(bm_f, (-1.8, -3.95, 0.14), (2.4, 0.60, 0.28), mat_idx=IDX["concrete"])
    add_box(bm_f, (-1.8, -4.35, 0.07), (2.4, 0.45, 0.14), mat_idx=IDX["concrete"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root, uv_scale=0.22)

    bm_w = bmesh.new()
    add_box(bm_w, (-0.7, 0.6, 1.825), (7.8, 5.2, 3.05), mat_idx=IDX["stucco"])
    _add_paneled_door(bm_w, -1.8, -2.00, 0.30, 1.05, 2.15, -1, IDX["wood"], IDX["wood_dark"], IDX["steel_galv"], IDX["concrete"])
    _add_shuttered_window(bm_w, 1.25, -2.00, 1.85, 1.20, 1.25, -1,
                          IDX["shutter_blue"], IDX["wood_dark"], IDX["glass"], IDX["concrete"])
    _add_shuttered_window(bm_w, -3.55, -2.00, 1.85, 1.00, 1.15, -1,
                          IDX["shutter_blue"], IDX["wood_dark"], IDX["glass"], IDX["concrete"])
    for rx in (-2.6, 1.2):
        _add_shuttered_window(bm_w, rx, 3.20, 1.85, 1.20, 1.20, 1,
                              IDX["shutter_blue"], IDX["wood_dark"], IDX["glass"], IDX["concrete"])
    # Veranda timber posts with concrete base plinths & angled knee brackets!
    for vx in (-4.4, -0.4, 2.95):
        add_box(bm_w, (vx, -3.35, 0.38), (0.28, 0.28, 0.16), mat_idx=IDX["concrete"])
        add_box(bm_w, (vx, -3.35, 1.65), (0.16, 0.16, 2.65), mat_idx=IDX["wood_dark"])
        add_beam(bm_w, (vx, -3.35, 2.45), (vx + (0.45 if vx < 0 else -0.45), -3.35, 2.92), 0.08, mat_idx=IDX["wood_dark"])
    add_box(bm_w, (-0.72, -3.35, 2.95), (7.55, 0.18, 0.18), mat_idx=IDX["wood_dark"])
    # Side corrugated lean-to shed with flashing strip, framed shed door & properly rotated down-slope corrugations!
    add_box(bm_w, (4.05, 0.9, 1.42), (1.75, 3.6, 2.25), mat_idx=IDX["corrug_rust"])
    add_box(bm_w, (3.24, 0.9, 2.84), (0.12, 3.92, 0.12), mat_idx=IDX["steel_dark"])  # Wall flashing
    add_box(bm_w, (4.05, -0.92, 1.28), (0.95, 0.08, 1.92), mat_idx=IDX["wood_dark"])  # Shed door
    # Rotate shed roof 90° around Z so corrugation ribs run down-slope along +X for rainwater runoff!
    add_box(bm_w, (4.05, 0.9, 2.66), (3.9, 2.05, 0.12), mat_idx=IDX["corrug_rust"], rot_euler=(-0.22, 0, math.pi * 0.5))
    _add_ac_unit(bm_w, (-4.82, 0.6, 1.65), math.pi * 0.5, IDX["steel_galv"], IDX["steel_dark"])
    finalize_mesh_obj("Frag_Walls", bm_w, mats, parent=root, uv_scale=0.24)

    bm_rf = bmesh.new()
    _add_gable_roof(bm_rf, -0.7, 0.6, 3.35, 7.8, 5.2, 1.45,
                    IDX["clay_tiles"], IDX["wood_dark"], IDX["stucco"], overhang=0.55)
    add_box(bm_rf, (-0.72, -2.75, 3.16), (8.2, 1.75, 0.12), mat_idx=IDX["clay_tiles"], rot_euler=(0.24, 0, 0))
    finalize_mesh_obj("Frag_Roof", bm_rf, mats, parent=root, uv_scale=0.28)

    bm_r = bmesh.new()
    build_rubble_mound(bm_r, 0, 0, 4.5, 3.5, 1.2, IDX["rubble"], seed=401)
    r_obj = finalize_mesh_obj("Rubble_Base", bm_r, mats, parent=root)
    r_obj.hide_viewport = True
    r_obj.hide_render = True
    create_empty("Fire_Socket_0", (-0.5, 0.5, 2.2), parent=root)
    create_empty("Smoke_Socket_0", (-0.5, 0.5, 4.2), parent=root)
    return root


def build_coastal_house_med(parent_loc=(0, 0, 0)):
    """Build 2-Story Weathered Coastal Village House (Pass 2 AAA: clean balcony railing with mid-rail & balusters,
    zero shutter clipping, French door access, sloped stair stringer, level terrace water tank!).
    """
    mats, IDX = _get_house_mats()
    root = create_empty("coastal_house_med_Root", location=parent_loc)

    bm_f = bmesh.new()
    add_box(bm_f, (0.0, 0.0, -0.15), (12.4, 8.8, 0.90), mat_idx=IDX["concrete"])
    finalize_mesh_obj("Foundation_Base", bm_f, mats, parent=root, uv_scale=0.20)

    bm_f1 = bmesh.new()
    add_box(bm_f1, (-0.8, 0.0, 1.85), (9.6, 7.0, 3.10), mat_idx=IDX["stucco"])
    _add_paneled_door(bm_f1, -3.2, -3.50, 0.30, 1.15, 2.20, -1, IDX["wood"], IDX["wood_dark"], IDX["steel_galv"], IDX["concrete"])
    for wx in (-0.4, 2.3):
        _add_shuttered_window(bm_f1, wx, -3.50, 1.90, 1.15, 1.25, -1,
                              IDX["shutter_green"], IDX["wood_dark"], IDX["glass"], IDX["concrete"])
    for wx in (-3.2, 0.2, 2.6):
        _add_shuttered_window(bm_f1, wx, 3.50, 1.90, 1.15, 1.20, 1,
                              IDX["shutter_green"], IDX["wood_dark"], IDX["glass"], IDX["concrete"])

    # Exterior precast concrete staircase with solid sloped stringer soffit, wide top landing & dual-rail handrail!
    n_steps = 12
    for k in range(n_steps):
        sy = -3.0 + k * 0.36
        sz = 0.42 + k * 0.25
        add_box(bm_f1, (4.70, sy, sz), (1.35, 0.40, 0.26), mat_idx=IDX["concrete"])
    # Solid sloped underside concrete stringer slab
    add_beam(bm_f1, (4.70, -3.0, 0.30), (4.70, 1.25, 3.18), 0.35, mat_idx=IDX["concrete"])
    add_box(bm_f1, (4.70, 2.25, 3.30), (1.42, 2.05, 0.24), mat_idx=IDX["concrete"])
    add_box(bm_f1, (5.25, 3.05, 1.75), (0.32, 0.32, 2.90), mat_idx=IDX["concrete"])
    for hz_off in (0.48, 0.96):
        add_beam(bm_f1, (5.32, -3.0, 0.42 + hz_off), (5.32, 1.25, 3.35 + hz_off), 0.042, mat_idx=IDX["steel_dark"])
        add_beam(bm_f1, (5.32, 1.25, 3.35 + hz_off), (5.32, 3.20, 3.35 + hz_off), 0.042, mat_idx=IDX["steel_dark"])
    for py, pz in [(-3.0, 0.88), (-1.5, 1.95), (0.0, 3.00), (1.25, 3.80), (2.25, 3.80), (3.20, 3.80)]:
        add_cylinder(bm_f1, (5.32, py, pz), 0.025, 0.025, 0.98, segments=8, mat_idx=IDX["steel_dark"])
    finalize_mesh_obj("Frag_Floor1", bm_f1, mats, parent=root, uv_scale=0.22)

    bm_f2 = bmesh.new()
    add_box(bm_f2, (-0.8, 0.0, 4.90), (9.6, 7.0, 3.00), mat_idx=IDX["stucco"])
    add_box(bm_f2, (-0.8, 0.0, 3.40), (9.85, 7.25, 0.22), mat_idx=IDX["concrete"])
    # Wide cantilevered front balcony (-4.55 .. +2.95) so railing returns hit clean stucco CLEAR of all shutters!
    bal_x0, bal_x1 = -4.55, 2.95
    bal_cx = 0.5 * (bal_x0 + bal_x1)
    bal_w = bal_x1 - bal_x0
    add_box(bm_f2, (bal_cx, -4.15, 3.40), (bal_w, 1.35, 0.20), mat_idx=IDX["concrete"])
    # Top rail + mid-rail + bottom rail + dense vertical balusters every 0.30m!
    for rz in (3.62, 4.02, 4.44):
        add_box(bm_f2, (bal_cx, -4.78, rz), (bal_w, 0.045, 0.045), mat_idx=IDX["steel_dark"])
        for bx in (bal_x0 + 0.04, bal_x1 - 0.04):
            add_box(bm_f2, (bx, -4.15, rz), (0.045, 1.30, 0.045), mat_idx=IDX["steel_dark"])
    n_bal = 25
    for k in range(n_bal + 1):
        px = bal_x0 + 0.04 + (k / n_bal) * (bal_w - 0.08)
        add_cylinder(bm_f2, (px, -4.78, 3.96), 0.018, 0.018, 0.96, segments=6, mat_idx=IDX["steel_dark"])
    for bx in (bal_x0 + 0.04, bal_x1 - 0.04):
        for py in (-4.45, -4.10, -3.75):
            add_cylinder(bm_f2, (bx, py, 3.96), 0.018, 0.018, 0.96, segments=6, mat_idx=IDX["steel_dark"])

    # Well-spaced upper windows + center balcony French door (ZERO shutter overlap, ZERO railing clip!)
    _add_shuttered_window(bm_f2, -3.15, -3.50, 4.95, 1.05, 1.25, -1,
                          IDX["shutter_blue"], IDX["wood_dark"], IDX["glass"], IDX["concrete"])
    _add_shuttered_window(bm_f2, -0.80, -3.50, 4.55, 1.15, 2.05, -1,
                          IDX["shutter_blue"], IDX["wood_dark"], IDX["glass"], IDX["concrete"], is_door=True)
    _add_shuttered_window(bm_f2, 1.55, -3.50, 4.95, 1.05, 1.25, -1,
                          IDX["shutter_blue"], IDX["wood_dark"], IDX["glass"], IDX["concrete"])
    for wx in (-3.0, 0.2, 2.6):
        _add_shuttered_window(bm_f2, wx, 3.50, 4.95, 1.15, 1.20, 1,
                              IDX["shutter_blue"], IDX["wood_dark"], IDX["glass"], IDX["concrete"])
    # Upper 2nd-floor entry door at top of exterior staircase (+X face)
    add_box(bm_f2, (4.02, 2.25, 4.45), (0.10, 1.05, 2.08), mat_idx=IDX["wood_dark"])
    add_box(bm_f2, (4.06, 2.25, 4.45), (0.06, 0.92, 1.96), mat_idx=IDX["wood"])
    _add_ac_unit(bm_f2, (-5.80, -0.8, 4.65), math.pi * 0.5, IDX["steel_galv"], IDX["steel_dark"])
    finalize_mesh_obj("Frag_Floor2", bm_f2, mats, parent=root, uv_scale=0.22)

    bm_rf = bmesh.new()
    # Pitched terracotta gable roof over front 5.4m (Y in -3.5..+1.9m), leaving clean flat rear utility terrace (Y in +1.9..+3.5m)!
    _add_gable_roof(bm_rf, -0.8, -0.8, 6.40, 9.6, 5.4, 1.50,
                    IDX["clay_tiles"], IDX["wood_dark"], IDX["stucco"], overhang=0.45)
    # Flat concrete utility terrace deck behind pitched roof (Y = +2.75m, completely clear of clay tiles!)
    add_box(bm_rf, (-0.8, 2.75, 6.46), (9.65, 1.55, 0.16), mat_idx=IDX["concrete"])
    # Rooftop water tank cleanly seated on steel-legged stand on the flat rear utility terrace + plumbing pipe!
    tx, ty = 1.9, 2.95
    for sx in (-0.42, 0.42):
        for sy in (-0.42, 0.42):
            add_beam(bm_rf, (tx + sx, ty + sy, 6.52), (tx + sx, ty + sy, 7.22), 0.055, mat_idx=IDX["steel_dark"])
    add_box(bm_rf, (tx, ty, 7.24), (1.04, 1.04, 0.06), mat_idx=IDX["steel_dark"])
    add_cylinder(bm_rf, (tx, ty, 7.88), 0.56, 0.56, 1.24, segments=20, mat_idx=IDX["tank_blue"])
    add_cylinder(bm_rf, (tx, ty, 8.54), 0.20, 0.20, 0.10, segments=12, mat_idx=IDX["steel_dark"])
    add_cylinder(bm_rf, (tx + 0.58, ty, 7.15), 0.032, 0.032, 1.35, segments=8, mat_idx=IDX["steel_galv"])
    _add_ac_unit(bm_rf, (-2.6, 2.95, 6.85), 0.0, IDX["steel_galv"], IDX["steel_dark"])
    finalize_mesh_obj("Frag_Roof", bm_rf, mats, parent=root, uv_scale=0.28)

    bm_r = bmesh.new()
    build_rubble_mound(bm_r, 0, 0, 5.5, 4.0, 1.5, IDX["rubble"], seed=402)
    r_obj = finalize_mesh_obj("Rubble_Base", bm_r, mats, parent=root)
    r_obj.hide_viewport = True
    r_obj.hide_render = True
    create_empty("Fire_Socket_0", (-2.0, 0.0, 2.5), parent=root)
    create_empty("Fire_Socket_1", (1.5, 0.0, 5.2), parent=root)
    create_empty("Smoke_Socket_0", (0.0, 0.0, 7.0), parent=root)
    return root


def main():
    clear_scene()
    root = build_coastal_house_small()
    export_gltf(root, os.path.join(OUT_DIR, "coastal_house_small.gltf"))

    clear_scene()
    root = build_coastal_house_med()
    export_gltf(root, os.path.join(OUT_DIR, "coastal_house_med.gltf"))

    clear_scene()
    setup_studio_render(samples=48, water_mode=False)
    build_coastal_house_small(parent_loc=(-7.2, 0.0, 0.0))
    build_coastal_house_med(parent_loc=(6.8, 0.0, 0.0))
    render_camera("Cam_Houses", (14.5, -22.5, 9.2), (0.2, 0.0, 3.2), lens=40.0,
                  out_png=os.path.join(ARTIFACT_DIR, "civ_1_coastal_houses.png"))


if __name__ == "__main__":
    main()
