"""Build 3 Airfield Flight-Line Ground Support Equipment (GSE) Props (assets/props/gse/):
1. tow_tractor.gltf: Low-profile military yellow/olive airfield aircraft tug w/ sloped hood, heavy ballast bumpers,
   operator seat + steering wheel + rollbar, recessed headlights & articulated aircraft towbar w/ lunette & clamp!
2. gpu_cart.gltf: Wheeled mobile 400Hz Ground Power Unit diesel generator cart w/ louvered olive/yellow canopy,
   muffler stack, recessed instrument control panel, 4 pneumatic wheels, steerable tow tongue & coiled yellow power cable!
3. ordnance_dolly.gltf: Low wheeled munitions trailer w/ tubular yellow/olive steel frame, towbar, 4 solid rubber
   tires, heavy steel V-cradle racks & 2 strapped missiles/PGMs (dark grey bodies, nose domes, yellow bands & tail fins)!
"""
import os
import sys
import math
import bpy
import bmesh

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from support_common import (
    GSE_OUT_DIR, ARTIFACT_DIR, get_support_materials, clear_scene,
    create_empty, add_box, add_cylinder, add_sphere, add_tube, finalize_mesh_obj,
    export_gltf, setup_apron_studio, render_camera
)


def _add_gse_wheel(bm, x, y, r, w, tire_idx, rim_idx, dark_idx):
    add_cylinder(bm, (x, y, r), r, r, w * 0.85, segments=26, mat_idx=tire_idx, rot_euler=(0, math.pi * 0.5, 0))
    for sgn in (-1, 1):
        add_cylinder(bm, (x + sgn * w * 0.44, y, r), r * 0.58, r * 0.54, w * 0.10, segments=20,
                     mat_idx=rim_idx, rot_euler=(0, math.pi * 0.5, 0))
        add_cylinder(bm, (x + sgn * w * 0.49, y, r), r * 0.24, r * 0.20, w * 0.10, segments=14,
                     mat_idx=dark_idx, rot_euler=(0, math.pi * 0.5, 0))


def build_tow_tractor(parent_loc=(0, 0, 0)):
    md = get_support_materials()
    mnames = [
        "gse_yellow", "carc_olive", "steel_dark", "steel_galv", "rubber_tire",
        "hazard_red", "headlight_glow", "amber_beacon"
    ]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("tow_tractor_Root", location=parent_loc)
    bm = bmesh.new()

    # Low-profile heavy steel ballast chassis (3.3m L x 1.62m W, Z = 0.24 .. 1.05m)
    add_box(bm, (0.0, 0.0, 0.52), (1.58, 3.15, 0.52), mat_idx=IDX["gse_yellow"])
    # Sloped low-profile front engine hood & louvered side grilles
    add_box(bm, (0.0, -0.68, 0.88), (1.42, 1.65, 0.28), mat_idx=IDX["gse_yellow"], rot_euler=(0.08, 0, 0))
    add_box(bm, (0.0, -1.56, 0.62), (1.28, 0.08, 0.34), mat_idx=IDX["steel_dark"])  # Front grille
    # Heavy cast-iron front & rear push/ballast bumpers + tow hitch pockets
    add_box(bm, (0.0, -1.64, 0.42), (1.66, 0.22, 0.32), mat_idx=IDX["steel_dark"])
    add_box(bm, (0.0, 1.62, 0.42), (1.66, 0.22, 0.32), mat_idx=IDX["steel_dark"])
    # Recessed LED headlights & rear taillights + amber flight-line strobe on rollbar
    for sgn in (-1, 1):
        add_box(bm, (sgn * 0.56, -1.58, 0.72), (0.24, 0.08, 0.14), mat_idx=IDX["headlight_glow"])
        add_box(bm, (sgn * 0.56, 1.64, 0.72), (0.22, 0.06, 0.12), mat_idx=IDX["hazard_red"])
        # Side wheel-arch fender flares
        add_box(bm, (sgn * 0.82, -0.95, 0.68), (0.14, 0.78, 0.06), mat_idx=IDX["steel_dark"])
        add_box(bm, (sgn * 0.82, 0.95, 0.74), (0.16, 0.92, 0.06), mat_idx=IDX["steel_dark"])

    # Open operator cockpit: seat, steering column, SPOKED steering wheel (open ring!) & braced rollbar!
    add_box(bm, (0.0, 0.72, 0.74), (1.18, 1.10, 0.10), mat_idx=IDX["steel_dark"])
    add_box(bm, (-0.28, 1.02, 0.94), (0.48, 0.46, 0.12), mat_idx=IDX["rubber_tire"])
    add_box(bm, (-0.28, 1.24, 1.18), (0.48, 0.12, 0.46), mat_idx=IDX["rubber_tire"])
    add_tube(bm, (-0.28, 0.35, 0.82), (-0.28, 0.68, 1.18), 0.030, 8, IDX["steel_dark"])
    # Open spoked steering wheel ring (12 segments)
    for k in range(12):
        a0 = (k / 12.0) * 2.0 * math.pi
        a1 = ((k + 1) / 12.0) * 2.0 * math.pi
        add_tube(bm, (-0.28 + math.cos(a0) * 0.17, 0.70 + math.sin(a0) * 0.10, 1.20 + math.sin(a0) * 0.13),
                 (-0.28 + math.cos(a1) * 0.17, 0.70 + math.sin(a1) * 0.10, 1.20 + math.sin(a1) * 0.13), 0.016, 6, IDX["rubber_tire"])
    # Slatted engine hood cooling louvers
    for ly in (-1.20, -0.95, -0.70, -0.45):
        add_box(bm, (0.0, ly, 1.01), (1.10, 0.08, 0.03), mat_idx=IDX["steel_dark"])
    # Rear steel ROPS safety rollbar + amber flight-line beacon
    for sgn in (-1, 1):
        add_tube(bm, (sgn * 0.64, 1.42, 0.78), (sgn * 0.64, 1.42, 1.56), 0.036, 8, IDX["steel_dark"])
    add_tube(bm, (-0.64, 1.42, 1.56), (0.64, 1.42, 1.56), 0.036, 8, IDX["steel_dark"])
    add_cylinder(bm, (0.0, 1.42, 1.66), 0.08, 0.07, 0.15, segments=12, mat_idx=IDX["amber_beacon"])

    # 4 heavy industrial flight-line wheels (front Ø 0.64m, wider rear drive Ø 0.72m)
    for sgn in (-1, 1):
        _add_gse_wheel(bm, sgn * 0.76, -0.95, 0.32, 0.24, IDX["rubber_tire"], IDX["gse_yellow"], IDX["steel_dark"])
        _add_gse_wheel(bm, sgn * 0.78, 0.95, 0.36, 0.30, IDX["rubber_tire"], IDX["gse_yellow"], IDX["steel_dark"])

    # Articulated forward yellow/black aircraft towbar (Y = -1.65 .. -4.75m) w/ caster wheels & nose-gear clamp head!
    add_tube(bm, (0.0, -1.65, 0.42), (0.0, -4.65, 0.32), 0.068, 12, IDX["gse_yellow"])
    # Small towbar transport dolly wheels near front end
    for sgn in (-1, 1):
        _add_gse_wheel(bm, sgn * 0.24, -3.75, 0.14, 0.08, IDX["rubber_tire"], IDX["steel_galv"], IDX["steel_dark"])
    add_tube(bm, (-0.26, -3.75, 0.14), (0.26, -3.75, 0.14), 0.025, 8, IDX["steel_dark"])
    add_box(bm, (0.0, -4.72, 0.32), (0.32, 0.28, 0.16), mat_idx=IDX["hazard_red"])  # Aircraft nose-gear shear-pin clamp!

    finalize_mesh_obj("Tow_Tractor_Mesh", bm, mats, parent=root, uv_scale=0.45)
    create_empty("Fire_Node_1", location=(0.0, -0.5, 0.9), parent=root, size=0.5)
    return root


def build_gpu_cart(parent_loc=(0, 0, 0)):
    md = get_support_materials()
    mnames = [
        "carc_olive", "gse_yellow", "steel_dark", "steel_galv", "rubber_tire",
        "hazard_red", "amber_beacon"
    ]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("gpu_cart_Root", location=parent_loc)
    bm = bmesh.new()

    # Heavy steel trailer chassis frame (2.7m L x 1.40m W) on 4 pneumatic wheels
    add_box(bm, (0.0, 0.0, 0.40), (1.36, 2.65, 0.14), mat_idx=IDX["steel_dark"])
    for sgn in (-1, 1):
        for wy in (-0.88, 0.88):
            _add_gse_wheel(bm, sgn * 0.68, wy, 0.26, 0.18, IDX["rubber_tire"], IDX["steel_galv"], IDX["steel_dark"])
    # Steerable front A-frame tow tongue with lunette eye (-Y = -1.32 .. -2.45m)
    add_tube(bm, (-0.42, -1.30, 0.38), (0.0, -2.38, 0.34), 0.032, 8, IDX["gse_yellow"])
    add_tube(bm, (0.42, -1.30, 0.38), (0.0, -2.38, 0.34), 0.032, 8, IDX["gse_yellow"])
    add_cylinder(bm, (0.0, -2.44, 0.34), 0.09, 0.09, 0.04, segments=12, mat_idx=IDX["steel_dark"])

    # Olive-drab weathered diesel GPU canopy housing w/ chamfered roof, side louvers & exhaust muffler stack!
    add_box(bm, (0.0, 0.05, 0.96), (1.28, 2.42, 1.02), mat_idx=IDX["carc_olive"])
    add_box(bm, (0.0, 0.05, 1.50), (1.32, 2.46, 0.08), mat_idx=IDX["gse_yellow"])   # High-vis yellow roof cap
    # Side cooling intake louvers & recessed rear operator control panel w/ dials
    for sgn in (-1, 1):
        for lz in (0.72, 0.88, 1.04, 1.20):
            add_box(bm, (sgn * 0.65, -0.25, lz), (0.04, 1.15, 0.08), mat_idx=IDX["steel_dark"])
    add_box(bm, (0.0, 1.27, 1.02), (0.86, 0.06, 0.62), mat_idx=IDX["steel_dark"])   # Instrument panel recess
    add_box(bm, (0.28, 1.30, 1.18), (0.12, 0.05, 0.12), mat_idx=IDX["hazard_red"])  # Emergency stop button
    # Exhaust muffler stack & top amber strobe
    add_cylinder(bm, (-0.38, -0.78, 1.72), 0.07, 0.07, 0.44, segments=12, mat_idx=IDX["steel_dark"])
    add_cylinder(bm, (0.0, 0.85, 1.62), 0.07, 0.06, 0.14, segments=12, mat_idx=IDX["amber_beacon"])

    # Side cable-reel drum housing holding coiled high-vis YELLOW 400Hz aircraft power cable (NO floating rings!)
    add_box(bm, (0.72, 0.55, 0.58), (0.28, 0.88, 0.08), mat_idx=IDX["steel_dark"])
    add_cylinder(bm, (0.76, 0.55, 0.86), 0.18, 0.18, 0.44, segments=16, mat_idx=IDX["steel_dark"])  # Inner steel drum
    add_cylinder(bm, (0.76, 0.55, 0.64), 0.32, 0.32, 0.03, segments=18, mat_idx=IDX["steel_galv"])  # Bottom reel flange
    add_cylinder(bm, (0.76, 0.55, 1.06), 0.32, 0.32, 0.03, segments=18, mat_idx=IDX["steel_galv"])  # Top reel flange
    add_cylinder(bm, (0.76, 0.55, 0.85), 0.28, 0.28, 0.36, segments=20, mat_idx=IDX["gse_yellow"])  # Wound yellow 400Hz cable
    add_cylinder(bm, (0.76, 0.16, 0.74), 0.055, 0.045, 0.18, segments=10,
                 mat_idx=IDX["rubber_tire"], rot_euler=(math.pi * 0.5, 0, 0))

    finalize_mesh_obj("GPU_Cart_Mesh", bm, mats, parent=root, uv_scale=0.45)
    create_empty("Fire_Node_1", location=(0.0, 0.0, 1.2), parent=root, size=0.5)
    return root


def _add_flightline_missile(bm, cx, cy, cz, grey_idx, dark_idx, yellow_idx, white_idx):
    """Build a detailed AIM-120 / AGM-class tactical missile pointing cleanly FORWARD (-Y) on the dolly cradle!"""
    # Main cylindrical missile airframe (Y in -1.25 .. +1.45m)
    add_cylinder(bm, (cx, cy + 0.10, cz), 0.13, 0.13, 2.70, segments=24,
                 mat_idx=grey_idx, rot_euler=(math.pi * 0.5, 0, 0))
    # Sleek forward-pointing white ogive radome nosecone (-Y = -1.25 .. -1.78m, narrow tip pointing -Y!)
    add_cylinder(bm, (cx, cy - 1.50, cz), 0.13, 0.012, 0.52, segments=24,
                 mat_idx=white_idx, rot_euler=(math.pi * 0.5, 0, 0))
    # Rear rocket motor exhaust nozzle (+Y = +1.45 .. +1.56m)
    add_cylinder(bm, (cx, cy + 1.50, cz), 0.10, 0.08, 0.12, segments=18,
                 mat_idx=dark_idx, rot_euler=(math.pi * 0.5, 0, 0))
    # Yellow live-warhead & dark rocket-motor tactical bands
    add_cylinder(bm, (cx, cy - 0.82, cz), 0.134, 0.134, 0.12, segments=24,
                 mat_idx=yellow_idx, rot_euler=(math.pi * 0.5, 0, 0))
    add_cylinder(bm, (cx, cy + 0.55, cz), 0.134, 0.134, 0.12, segments=24,
                 mat_idx=dark_idx, rot_euler=(math.pi * 0.5, 0, 0))
    # 4 mid-body wings & 4 cruciform tail fins (45 deg X-orientation cleanly clear of V-cradles!)
    for fy, fw, fl in [(cy - 0.10, 0.44, 0.34), (cy + 1.28, 0.48, 0.28)]:
        for a_deg in (45, 135):
            add_box(bm, (cx, fy, cz), (fw, fl, 0.022), mat_idx=dark_idx, rot_euler=(0, math.radians(a_deg), 0))


def build_ordnance_dolly(parent_loc=(0, 0, 0)):
    md = get_support_materials()
    mnames = [
        "gse_yellow", "carc_olive", "steel_dark", "steel_galv", "rubber_tire",
        "missile_grey", "white_paint", "hazard_orange"
    ]
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("ordnance_dolly_Root", location=parent_loc)
    bm = bmesh.new()

    # Low tubular yellow/olive steel ordnance trailer chassis (3.4m L x 1.56m W) on 4 solid rubber tires!
    for sgn in (-1, 1):
        add_box(bm, (sgn * 0.68, 0.0, 0.40), (0.12, 3.35, 0.14), mat_idx=IDX["gse_yellow"])
        for wy in (-1.15, 1.15):
            _add_gse_wheel(bm, sgn * 0.74, wy, 0.22, 0.16, IDX["rubber_tire"], IDX["steel_galv"], IDX["steel_dark"])
    for cy in (-1.45, -0.70, 0.70, 1.45):
        add_box(bm, (0.0, cy, 0.40), (1.42, 0.12, 0.12), mat_idx=IDX["gse_yellow"])
    # Steerable front towbar tongue (-Y = -1.65 .. -2.70m)
    add_tube(bm, (-0.36, -1.65, 0.40), (0.0, -2.65, 0.32), 0.030, 8, IDX["gse_yellow"])
    add_tube(bm, (0.36, -1.65, 0.40), (0.0, -2.65, 0.32), 0.030, 8, IDX["gse_yellow"])
    add_cylinder(bm, (0.0, -2.70, 0.32), 0.08, 0.08, 0.04, segments=12, mat_idx=IDX["steel_dark"])

    # Heavy steel V-cradle support racks + padded rubber chocks + orange tie-down straps!
    for mx in (-0.36, 0.36):
        for cy in (-0.70, 0.70):
            add_box(bm, (mx, cy, 0.64), (0.34, 0.12, 0.38), mat_idx=IDX["steel_dark"])
            add_tube(bm, (mx - 0.18, cy, 0.82), (mx - 0.10, cy, 0.72), 0.035, 8, IDX["rubber_tire"])
            add_tube(bm, (mx + 0.18, cy, 0.82), (mx + 0.10, cy, 0.72), 0.035, 8, IDX["rubber_tire"])
            # Orange nylon retention strap arcing over missile body
            add_cylinder(bm, (mx, cy, 0.90), 0.145, 0.145, 0.06, segments=16,
                         mat_idx=IDX["hazard_orange"], rot_euler=(math.pi * 0.5, 0, 0))
        # 2 Sleek tactical missiles cradled side-by-side!
        _add_flightline_missile(bm, mx, 0.0, 0.90, IDX["missile_grey"], IDX["steel_dark"],
                                IDX["gse_yellow"], IDX["white_paint"])

    finalize_mesh_obj("Ordnance_Dolly_Mesh", bm, mats, parent=root, uv_scale=0.45)
    create_empty("Fire_Node_1", location=(0.0, 0.0, 0.8), parent=root, size=0.5)
    return root


if __name__ == "__main__":
    for fn, fname in [
        (build_tow_tractor, "tow_tractor.gltf"),
        (build_gpu_cart, "gpu_cart.gltf"),
        (build_ordnance_dolly, "ordnance_dolly.gltf"),
    ]:
        clear_scene()
        r = fn(parent_loc=(0, 0, 0))
        export_gltf(r, os.path.join(GSE_OUT_DIR, fname))

    # Render crisp apron lineup of all 3 flight-line GSE props together!
    clear_scene()
    build_tow_tractor(parent_loc=(-3.2, 0.4, 0.0))
    build_gpu_cart(parent_loc=(0.2, 0.0, 0.0))
    build_ordnance_dolly(parent_loc=(3.4, 0.0, 0.0))
    setup_apron_studio(samples=48, res=(1280, 800))
    render_camera("Cam_GSE", loc=(0.4, -8.8, 3.6), target=(0.2, -0.5, 0.75), lens=38.0,
                  out_png=os.path.join(ARTIFACT_DIR, "support_3_gse_trio.png"))
