r"""White Shipping Cargo Container Ship — Hull Color Variants, 20 Stern Nameplates & AIS Registry Generator.

Built for Naval Wargame in headless Blender 5.2 (bpy).
Outputs:
  - assets/ships/cargo_ship/textures/cargo_hull_{blue,navy,black,green,red,grey}_albedo.png
  - assets/ships/cargo_ship/textures/nameplates/nameplate_01.png .. nameplate_20.png
  - assets/ships/cargo_ship/cargo_ship_registry.json
  - Preview renders in artifact folder:
      cargo_6_variants_fleet.png       (All 6 hull color variants in 3/4 fleet showcase)
      cargo_7_stern_nameplates.png     (Close-up stern transom verification across hull colors & names)

Usage:
  D:\Blender\blender.exe -b --python "D:\Naval Wargame\tools\blender\cargo_ship\build_cargo_variants.py"
"""
import json
import math
import os
import bpy
import numpy as np
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT_DIR = os.path.join(ROOT, "assets", "ships", "cargo_ship")
TEX_DIR = os.path.join(OUT_DIR, "textures")
NP_DIR = os.path.join(TEX_DIR, "nameplates")
PREVIEW_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"
os.makedirs(TEX_DIR, exist_ok=True)
os.makedirs(NP_DIR, exist_ok=True)
os.makedirs(PREVIEW_DIR, exist_ok=True)


# ==============================================================================
# COMPLETE A-Z + 0-9 MARITIME VECTOR STROKE FONT (4x6 GRID)
# ==============================================================================
FONT = {
    "A": [((0, 6), (2, 0)), ((2, 0), (4, 6)), ((0.8, 3.8), (3.2, 3.8))],
    "B": [((0, 0), (0, 6)), ((0, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 2)), ((4, 2), (3, 3)),
          ((0, 3), (3, 3)), ((3, 3), (4, 4)), ((4, 4), (4, 5)), ((4, 5), (3, 6)), ((3, 6), (0, 6))],
    "C": [((4, 1), (3, 0)), ((3, 0), (1, 0)), ((1, 0), (0, 1)), ((0, 1), (0, 5)),
          ((0, 5), (1, 6)), ((1, 6), (3, 6)), ((3, 6), (4, 5))],
    "D": [((0, 0), (0, 6)), ((0, 0), (2.6, 0)), ((2.6, 0), (4, 1.4)), ((4, 1.4), (4, 4.6)),
          ((4, 4.6), (2.6, 6)), ((2.6, 6), (0, 6))],
    "E": [((4, 0), (0, 0)), ((0, 0), (0, 6)), ((0, 6), (4, 6)), ((0, 3), (3.1, 3))],
    "F": [((4, 0), (0, 0)), ((0, 0), (0, 6)), ((0, 3), (3.1, 3))],
    "G": [((4, 1), (3, 0)), ((3, 0), (1, 0)), ((1, 0), (0, 1)), ((0, 1), (0, 5)),
          ((0, 5), (1, 6)), ((1, 6), (3.2, 6)), ((3.2, 6), (4, 5)), ((4, 5), (4, 3.3)), ((4, 3.3), (2.2, 3.3))],
    "H": [((0, 0), (0, 6)), ((4, 0), (4, 6)), ((0, 3), (4, 3))],
    "I": [((0.8, 0), (3.2, 0)), ((2, 0), (2, 6)), ((0.8, 6), (3.2, 6))],
    "J": [((1, 0), (4, 0)), ((3.2, 0), (3.2, 4.8)), ((3.2, 4.8), (2.2, 6)), ((2.2, 6), (0.8, 6)), ((0.8, 6), (0, 5))],
    "K": [((0, 0), (0, 6)), ((4, 0), (0.5, 3)), ((0.5, 3), (4, 6))],
    "L": [((0, 0), (0, 6)), ((0, 6), (4, 6))],
    "M": [((0, 6), (0, 0)), ((0, 0), (2, 3.2)), ((2, 3.2), (4, 0)), ((4, 0), (4, 6))],
    "N": [((0, 6), (0, 0)), ((0, 0), (4, 6)), ((4, 6), (4, 0))],
    "O": [((1, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 5)), ((4, 5), (3, 6)),
          ((3, 6), (1, 6)), ((1, 6), (0, 5)), ((0, 5), (0, 1)), ((0, 1), (1, 0))],
    "P": [((0, 6), (0, 0)), ((0, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 2.3)),
          ((4, 2.3), (3, 3.3)), ((3, 3.3), (0, 3.3))],
    "Q": [((1, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 4.8)), ((4, 4.8), (3, 6)),
          ((3, 6), (1, 6)), ((1, 6), (0, 5)), ((0, 5), (0, 1)), ((0, 1), (1, 0)), ((2.4, 4.2), (4.2, 6.2))],
    "R": [((0, 6), (0, 0)), ((0, 0), (3, 0)), ((3, 0), (4, 1)), ((4, 1), (4, 2.2)),
          ((4, 2.2), (3, 3.2)), ((3, 3.2), (0, 3.2)), ((2, 3.2), (4, 6))],
    "S": [((4, 1), (3, 0)), ((3, 0), (1, 0)), ((1, 0), (0, 1)), ((0, 1), (0, 2.2)),
          ((0, 2.2), (4, 3.8)), ((4, 3.8), (4, 5)), ((4, 5), (3, 6)), ((3, 6), (1, 6)), ((1, 6), (0, 5))],
    "T": [((0, 0), (4, 0)), ((2, 0), (2, 6))],
    "U": [((0, 0), (0, 5)), ((0, 5), (1, 6)), ((1, 6), (3, 6)), ((3, 6), (4, 5)), ((4, 5), (4, 0))],
    "V": [((0, 0), (2, 6)), ((4, 0), (2, 6))],
    "W": [((0, 0), (0.8, 6)), ((0.8, 6), (2, 2.8)), ((2, 2.8), (3.2, 6)), ((3.2, 6), (4, 0))],
    "X": [((0, 0), (4, 6)), ((4, 0), (0, 6))],
    "Y": [((0, 0), (2, 3)), ((4, 0), (2, 3)), ((2, 3), (2, 6))],
    "Z": [((0, 0), (4, 0)), ((4, 0), (0, 6)), ((0, 6), (4, 6))],
    "-": [((0.8, 3), (3.2, 3))],
}


# ==============================================================================
# 6 REALISTIC MERCHANT HULL COLOR VARIANTS
# ==============================================================================
HULL_VARIANTS = {
    "blue":  {"label": "Maritime Blue",     "rgb": (0.11, 0.41, 0.68), "hex": "#1C69AD"},
    "navy":  {"label": "Deep Navy",         "rgb": (0.06, 0.14, 0.28), "hex": "#0F2447"},
    "black": {"label": "Merchant Black",    "rgb": (0.08, 0.09, 0.10), "hex": "#14171A"},
    "green": {"label": "Evergreen Green",   "rgb": (0.07, 0.34, 0.20), "hex": "#125733"},
    "red":   {"label": "Crimson Oxide",     "rgb": (0.48, 0.12, 0.11), "hex": "#7A1F1C"},
    "grey":  {"label": "Slate Merchant",    "rgb": (0.34, 0.38, 0.43), "hex": "#57616E"},
}


# ==============================================================================
# 20 REALISTIC WHITE-SHIPPING VESSEL IDENTITIES (FOR AIS / PID / STERN NAME)
# ==============================================================================
VESSELS = [
    {"id": "cargo_01", "name": "HUSKY RUNNER",    "homeport": "LONDON",     "flag": "GB", "flag_name": "United Kingdom",   "imo": "9342180", "mmsi": "235084210", "callsign": "MHRU7", "hull_color": "blue"},
    {"id": "cargo_02", "name": "PACIFIC VOYAGER", "homeport": "SINGAPORE",  "flag": "SG", "flag_name": "Singapore",        "imo": "9418722", "mmsi": "563091420", "callsign": "9V8412", "hull_color": "navy"},
    {"id": "cargo_03", "name": "NORTHERN STAR",   "homeport": "PANAMA",     "flag": "PA", "flag_name": "Panama",           "imo": "9286514", "mmsi": "354128930", "callsign": "3FPV4", "hull_color": "black"},
    {"id": "cargo_04", "name": "EMERALD BAY",     "homeport": "BUSAN",      "flag": "KR", "flag_name": "South Korea",      "imo": "9521048", "mmsi": "440812650", "callsign": "D7EB9", "hull_color": "green"},
    {"id": "cargo_05", "name": "GOLDEN MERIDIAN", "homeport": "TOKYO",      "flag": "JP", "flag_name": "Japan",            "imo": "9394416", "mmsi": "431502190", "callsign": "7JGM3", "hull_color": "red"},
    {"id": "cargo_06", "name": "BALTIC SPIRIT",   "homeport": "ROTTERDAM",  "flag": "NL", "flag_name": "Netherlands",      "imo": "9462309", "mmsi": "244670310", "callsign": "PBBS5", "hull_color": "grey"},
    {"id": "cargo_07", "name": "ATLANTIC TRADER", "homeport": "MONROVIA",   "flag": "LR", "flag_name": "Liberia",          "imo": "9317845", "mmsi": "636019480", "callsign": "A8AT2", "hull_color": "blue"},
    {"id": "cargo_08", "name": "CORAL HORIZON",   "homeport": "HONG KONG",  "flag": "HK", "flag_name": "Hong Kong",        "imo": "9508931", "mmsi": "477924160", "callsign": "VRCH8", "hull_color": "navy"},
    {"id": "cargo_09", "name": "SILVER TIDE",     "homeport": "VALLETTA",   "flag": "MT", "flag_name": "Malta",            "imo": "9275162", "mmsi": "249415820", "callsign": "9HST6", "hull_color": "black"},
    {"id": "cargo_10", "name": "IRON NAVIGATOR",  "homeport": "LIMASSOL",   "flag": "CY", "flag_name": "Cyprus",           "imo": "9433604", "mmsi": "210348790", "callsign": "5BIN4", "hull_color": "green"},
    {"id": "cargo_11", "name": "OCEAN PIONEER",   "homeport": "MAJURO",     "flag": "MH", "flag_name": "Marshall Islands", "imo": "9487215", "mmsi": "538007610", "callsign": "V7OP9", "hull_color": "red"},
    {"id": "cargo_12", "name": "CAPE FORTUNE",    "homeport": "NASSAU",     "flag": "BS", "flag_name": "Bahamas",          "imo": "9361950", "mmsi": "311042870", "callsign": "C6CF3", "hull_color": "grey"},
    {"id": "cargo_13", "name": "ORIENT EXPRESS",  "homeport": "KAOHSIUNG",  "flag": "TW", "flag_name": "Taiwan",           "imo": "9544287", "mmsi": "416289340", "callsign": "BMOE2", "hull_color": "green"},
    {"id": "cargo_14", "name": "SUNRISE CARRIER", "homeport": "MANILA",     "flag": "PH", "flag_name": "Philippines",      "imo": "9309471", "mmsi": "548712030", "callsign": "DUSC7", "hull_color": "blue"},
    {"id": "cargo_15", "name": "AEGEAN WIND",     "homeport": "PIRAEUS",    "flag": "GR", "flag_name": "Greece",           "imo": "9402836", "mmsi": "240918450", "callsign": "SVAW5", "hull_color": "navy"},
    {"id": "cargo_16", "name": "BLUE MARINER",    "homeport": "HAMBURG",    "flag": "DE", "flag_name": "Germany",          "imo": "9471592", "mmsi": "211482960", "callsign": "DFBM8", "hull_color": "blue"},
    {"id": "cargo_17", "name": "SOLAR VENTURE",   "homeport": "OSLO",       "flag": "NO", "flag_name": "Norway",           "imo": "9358240", "mmsi": "257634120", "callsign": "LASV4", "hull_color": "red"},
    {"id": "cargo_18", "name": "TITAN BRIDGE",    "homeport": "ANTWERP",    "flag": "BE", "flag_name": "Belgium",          "imo": "9516398", "mmsi": "205419280", "callsign": "ONTB6", "hull_color": "black"},
    {"id": "cargo_19", "name": "HARBOR CREST",    "homeport": "SYDNEY",     "flag": "AU", "flag_name": "Australia",        "imo": "9384712", "mmsi": "503741890", "callsign": "VJHC9", "hull_color": "grey"},
    {"id": "cargo_20", "name": "WESTWARD BOUND",  "homeport": "SEATTLE",    "flag": "US", "flag_name": "United States",    "imo": "9451063", "mmsi": "367418250", "callsign": "WDF8421", "hull_color": "navy"},
]


# ==============================================================================
# PURE-NUMPY TEXTURE GENERATORS
# ==============================================================================
def save_png(arr, path, srgb=True):
    h, w = arr.shape[:2]
    rgba = np.concatenate([arr, np.ones((h, w, 1), np.float32)], axis=-1) if arr.shape[2] == 3 else arr.astype(np.float32)
    flat = np.clip(rgba[::-1], 0.0, 1.0).astype(np.float32).ravel()
    img = bpy.data.images.new("_tmp_tex", width=w, height=h, alpha=(arr.shape[2] == 4))
    img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    img.pixels.foreach_set(flat)
    img.update()
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def smooth_noise(h, w, sy, sx, seed):
    rng = np.random.default_rng(seed)
    gh, gw = max(2, h // sy), max(2, w // sx)
    grid = rng.uniform(0.0, 1.0, (gh, gw)).astype(np.float32)
    yy = np.linspace(0, gh - 1, h, dtype=np.float32)
    xx = np.linspace(0, gw - 1, w, dtype=np.float32)
    y0, x0 = np.floor(yy).astype(np.int32), np.floor(xx).astype(np.int32)
    y1, x1 = np.minimum(y0 + 1, gh - 1), np.minimum(x0 + 1, gw - 1)
    fy, fx = (yy - y0)[:, None], (xx - x0)[None, :]
    top = grid[y0[:, None], x0[None, :]] * (1.0 - fx) + grid[y0[:, None], x1[None, :]] * fx
    bot = grid[y1[:, None], x0[None, :]] * (1.0 - fx) + grid[y1[:, None], x1[None, :]] * fx
    return top * (1.0 - fy) + bot * fy


def generate_hull_albedos():
    """Generate 6 welded-steel hull albedo PNGs matching cargo_hull_normal.png & cargo_hull_orm.png."""
    H, W = 1024, 2048
    n_mac = smooth_noise(H, W, 96, 96, 120)
    n_med = smooth_noise(H, W, 24, 24, 121)

    paths = {}
    for color_key, info in HULL_VARIANTS.items():
        r, g, b = info["rgb"]
        # Scale noise amplitude gently for darker hulls so black/navy don't clip to 0
        amp_mac = 0.024 if max(r, g, b) < 0.25 else 0.034
        amp_med = 0.012 if max(r, g, b) < 0.25 else 0.018
        alb = np.ones((H, W, 3), dtype=np.float32)
        alb[:, :, 0] = np.clip(r + (n_mac - 0.5) * amp_mac + (n_med - 0.5) * amp_med, 0.02, 0.96)
        alb[:, :, 1] = np.clip(g + (n_mac - 0.5) * amp_mac + (n_med - 0.5) * amp_med, 0.02, 0.96)
        alb[:, :, 2] = np.clip(b + (n_mac - 0.5) * amp_mac + (n_med - 0.5) * amp_med, 0.02, 0.96)

        # Match horizontal welded hull strake seam darkening from cargo_hull_normal.png
        for p in range(128, H, 128):
            alb[p - 1:p + 1, :] *= 0.91

        out_p = os.path.join(TEX_DIR, f"cargo_hull_{color_key}_albedo.png")
        save_png(alb, out_p, srgb=True)
        paths[color_key] = out_p
        print(f"  Generated hull albedo: {out_p}")
    return paths


def generate_nameplates():
    """Generate 20 crisp transparent RGBA 1024x256 stern nameplate decals."""
    NH, NW = 256, 1024
    yy, xx = np.mgrid[0:NH, 0:NW]
    paths = {}

    for idx, v in enumerate(VESSELS, start=1):
        np_img = np.zeros((NH, NW, 4), dtype=np.float32)

        def draw_str(text, cy, base_sc):
            # Auto-fit scale so long names (15+ chars) never clip left/right margins!
            max_w = NW * 0.88
            adv_unit = 5.4
            needed_sc = max_w / max(1.0, len(text) * adv_unit)
            sc = min(base_sc, needed_sc)
            adv = adv_unit * sc
            x0_s = NW * 0.5 - len(text) * adv * 0.5 + 0.7 * sc
            y0_s = cy - 3.0 * sc
            for ci, ch in enumerate(text.upper()):
                segs = FONT.get(ch)
                if not segs:
                    continue
                ox = x0_s + ci * adv
                for p0, p1 in segs:
                    ax, ay = ox + p0[0] * sc, y0_s + p0[1] * sc
                    bx, by = ox + p1[0] * sc, y0_s + p1[1] * sc
                    dx, dy = bx - ax, by - ay
                    t = np.clip(((xx - ax) * dx + (yy - ay) * dy) / max(1e-5, dx * dx + dy * dy), 0.0, 1.0)
                    dist = np.sqrt((xx - (ax + t * dx)) ** 2 + (yy - (ay + t * dy)) ** 2)
                    cov = np.clip(sc * 0.56 - dist, 0.0, 1.0)
                    for c in range(3):
                        np_img[:, :, c] = np.maximum(np_img[:, :, c], cov * 0.95)
                    np_img[:, :, 3] = np.maximum(np_img[:, :, 3], cov)

        draw_str(v["name"], 92, 13.5)
        draw_str(v["homeport"], 184, 9.5)

        fn = f"nameplate_{idx:02d}.png"
        out_p = os.path.join(NP_DIR, fn)
        save_png(np_img, out_p, srgb=True)
        paths[v["id"]] = out_p
    print(f"  Generated {len(paths)} stern nameplate PNGs in {NP_DIR}")
    return paths


def write_registry_json():
    """Write machine-readable AIS / Visual-ID / Variant Registry JSON for C#."""
    registry = {
        "schema_version": 1,
        "ship_scene_path": "res://assets/ships/cargo_ship/cargo_ship.gltf",
        "hull_material_name": "Cargo_HullBlue",
        "hull_mesh_nodes": ["CargoShip_Hull", "CargoShip_Far"],
        "nameplate_material_name": "Cargo_SternName",
        "nameplate_mesh_node": "CargoShip_Nameplate",
        "dimensions": {
            "length_m": 138.0,
            "beam_m": 19.6,
            "draft_m": 7.8,
            "masthead_m": 34.2,
        },
        "hull_variants": {
            k: {
                "label": info["label"],
                "swatch_hex": info["hex"],
                "albedo_path": f"res://assets/ships/cargo_ship/textures/cargo_hull_{k}_albedo.png",
            }
            for k, info in HULL_VARIANTS.items()
        },
        "vessels": [],
    }

    for idx, v in enumerate(VESSELS, start=1):
        c = v["hull_color"]
        registry["vessels"].append({
            "id": v["id"],
            "name": v["name"],
            "homeport": v["homeport"],
            "flag": v["flag"],
            "flag_name": v["flag_name"],
            "imo": v["imo"],
            "mmsi": v["mmsi"],
            "callsign": v["callsign"],
            "ais_ship_type": 70,
            "ais_type_label": "Cargo - Container Ship",
            "default_hull_color": c,
            "hull_albedo_path": f"res://assets/ships/cargo_ship/textures/cargo_hull_{c}_albedo.png",
            "nameplate_texture_path": f"res://assets/ships/cargo_ship/textures/nameplates/nameplate_{idx:02d}.png",
        })

    reg_path = os.path.join(OUT_DIR, "cargo_ship_registry.json")
    with open(reg_path, "w", encoding="utf-8") as f:
        json.dump(registry, f, indent=2)
    print(f"  Wrote AIS/Variant registry: {reg_path}")
    return reg_path


# ==============================================================================
# STUDIO VERIFICATION RENDERS (ALL 6 HULL COLORS + STERN NAMEPLATES!)
# ==============================================================================
def setup_studio_eevee():
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    sc.eevee.taa_render_samples = 48
    sc.render.resolution_x = 1440
    sc.render.resolution_y = 900
    sc.render.image_settings.file_format = "PNG"
    sc.view_settings.view_transform = "AgX"
    try:
        sc.view_settings.look = "AgX - Medium High Contrast"
    except Exception:
        pass
    sc.view_settings.exposure = -0.10

    world = bpy.data.worlds.new("StudioWorld")
    sc.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs["Color"].default_value = (0.42, 0.50, 0.60, 1.0)
    bg.inputs["Strength"].default_value = 0.92

    def add_area(name, loc, target, energy, sx, sy, color=(1, 1, 1)):
        ld = bpy.data.lights.new(name, type="AREA")
        ld.energy, ld.shape, ld.size, ld.size_y, ld.color = energy, "RECTANGLE", sx, sy, color
        lo = bpy.data.objects.new(name, ld)
        lo.location = loc
        lo.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        sc.collection.objects.link(lo)

    add_area("KeyLight",  (180.0, 160.0, 220.0), (0.0, 0.0, 8.0), 1900000, 120.0, 90.0, (1.0, 0.98, 0.94))
    add_area("FillLight", (-160.0, 120.0, 90.0), (0.0, 0.0, 8.0), 750000, 140.0, 90.0, (0.82, 0.90, 1.0))
    add_area("RimLight",  (-60.0, -240.0, 130.0), (0.0, -40.0, 8.0), 1200000, 140.0, 80.0, (0.95, 0.98, 1.0))

    cam_d = bpy.data.cameras.new("StudioCam")
    cam_d.clip_start, cam_d.clip_end = 0.5, 2000.0
    cam = bpy.data.objects.new("StudioCam", cam_d)
    sc.collection.objects.link(cam)
    sc.camera = cam
    return sc, cam


def aim_cam(cam, pos, target, lens=45.0):
    cam.data.lens = lens
    cam.location = pos
    cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()


def swap_ship_textures(ship_objs, hull_alb_path, nameplate_path):
    """Duplicate Cargo_HullBlue & Cargo_SternName materials per ship instance and swap textures (mirrors C# workflow!)."""
    hull_img = bpy.data.images.load(hull_alb_path, check_existing=True)
    hull_img.colorspace_settings.name = "sRGB"
    np_img = bpy.data.images.load(nameplate_path, check_existing=True)
    np_img.colorspace_settings.name = "sRGB"

    for o in ship_objs:
        if o.type != "MESH":
            continue
        if o.name.endswith("_Far") or "CargoShip_Far" in o.name:
            o.hide_render = True
            continue
        for idx, mat in enumerate(o.data.materials):
            if mat is None:
                continue
            if mat.name.startswith("Cargo_HullBlue"):
                m_dup = mat.copy()
                for n in m_dup.node_tree.nodes:
                    if n.type == "TEX_IMAGE" and n.image and "albedo" in n.image.name.lower():
                        n.image = hull_img
                o.data.materials[idx] = m_dup
            elif mat.name.startswith("Cargo_SternName"):
                m_dup = mat.copy()
                for n in m_dup.node_tree.nodes:
                    if n.type == "TEX_IMAGE":
                        n.image = np_img
                o.data.materials[idx] = m_dup


def render_variant_showcases(hull_paths, np_paths):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc, cam = setup_studio_eevee()

    # Load container mesh templates for realistic loaded deck appearance
    c_variants = ["red", "blue", "navy", "white", "green", "orange"]
    c_templates = {}
    for cv in c_variants:
        before = set(bpy.data.objects)
        bpy.ops.import_scene.gltf(filepath=os.path.join(ROOT, "assets", "props", "containers", f"container_{cv}.gltf"))
        added = [o for o in bpy.data.objects if o not in before]
        mo = next(o for o in added if o.type == "MESH")
        c_templates[cv] = mo.data
        for o in added:
            bpy.data.objects.remove(o, do_unlink=True)

    # Spawn 6 ships side-by-side showing all 6 hull color variants + first 6 distinct vessel names!
    showcase_vessels = VESSELS[:6]  # blue, navy, black, green, red, grey
    gltf_path = os.path.join(OUT_DIR, "cargo_ship.gltf")
    row_xs = [-7.62, -5.08, -2.54, 0.0, 2.54, 5.08, 7.62]
    bay_tiers = [4, 4, 3, 3, 3, 2, 2]

    for s_idx, v in enumerate(showcase_vessels):
        before = set(bpy.data.objects)
        bpy.ops.import_scene.gltf(filepath=gltf_path)
        added = [o for o in bpy.data.objects if o not in before]
        # Make meshes unique per ship instance so material slot swaps are independent
        for o in added:
            if o.type == "MESH":
                o.data = o.data.copy()
        swap_ship_textures(added, hull_paths[v["hull_color"]], np_paths[v["id"]])

        # Find root empty
        roots = [o for o in added if o.parent is None]
        ship_root = roots[0]
        # Arrange in 2x3 staggered fleet formation for crisp 3/4 view, then move into line-abreast for stern close-up!
        ship_root["variant_idx"] = s_idx
        col = s_idx % 3
        row = s_idx // 3
        ship_root.location = ((col - 1) * 56.0, (0.5 - row) * 168.0, 0.0)

        # Populate a few container stacks on each ship
        rng = np.random.default_rng(100 + s_idx)
        bays = sorted([o for o in added if o.name.startswith("Cargo_Bay_")], key=lambda o: o.name)
        for b_idx, bay in enumerate(bays):
            if b_idx >= len(bay_tiers):
                break
            for rx in row_xs:
                if b_idx >= 5 and abs(rx) > 5.5:
                    continue
                for tier in range(bay_tiers[b_idx]):
                    cv = c_variants[int(rng.integers(0, len(c_variants)))]
                    bo = bpy.data.objects.new(f"C_{s_idx}_{b_idx}_{tier}", c_templates[cv])
                    bo.parent = bay
                    bo.location = (rx, 0.0, tier * 2.59)
                    sc.collection.objects.link(bo)

    # RENDER 1: All 6 Hull Color Variants in 3/4 Fleet Showcase (100% uncropped!)
    aim_cam(cam, (-240.0, 285.0, 148.0), (0.0, -6.0, 8.0), lens=42.0)
    sc.render.filepath = os.path.join(PREVIEW_DIR, "cargo_6_variants_fleet.png")
    bpy.ops.render.render(write_still=True)

    # RENDER 2: Close-Up Stern Transom Nameplate Verification (all 6 sterns uncropped, rich color!)
    ship_roots = [o for o in bpy.data.objects if o.parent is None and "variant_idx" in o]
    for sr in ship_roots:
        idx = int(sr["variant_idx"])
        col = idx % 3
        row = idx // 3
        # Place sterns at Y=0 (transom is at local Y=-69.08, so shift ship to Y=+69.08!)
        sr.location = ((col - 1) * 23.0, 69.08, (1 - row) * 16.0)
    # Soft off-axis aft fill so hull colors stay rich & saturated while white lettering pops!
    ld = bpy.data.lights.new("SternFill", type="AREA")
    ld.energy, ld.shape, ld.size, ld.size_y = 95000, "RECTANGLE", 70.0, 35.0
    lo = bpy.data.objects.new("SternFill", ld)
    lo.location = (38.0, -72.0, 32.0)
    lo.rotation_euler = (Vector((0.0, 0.0, 10.0)) - Vector(lo.location)).to_track_quat("-Z", "Y").to_euler()
    sc.collection.objects.link(lo)

    aim_cam(cam, (0.0, -98.0, 11.5), (0.0, 0.0, 11.5), lens=44.0)
    sc.render.filepath = os.path.join(PREVIEW_DIR, "cargo_7_stern_nameplates.png")
    bpy.ops.render.render(write_still=True)
    print("VARIANT SHOWCASE RENDERS COMPLETE.")


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    hull_paths = generate_hull_albedos()
    np_paths = generate_nameplates()
    write_registry_json()
    render_variant_showcases(hull_paths, np_paths)


if __name__ == "__main__":
    main()
