"""Sikorsky MH-60R Seahawk ("Romeo") — High-craft lofted geometry + 2048x2048 PBR textures.

Real-world dimensions (exact scale, 1 unit = 1 m):
  Main rotor diameter: 16.36 m (radius 8.18 m, 4 NACA airfoil swept-tip blades, articulated Blade_1..4)
  Tail rotor diameter:  3.35 m (radius 1.67 m, 4 airfoil blades canted 20 deg on starboard pylon)
  Operating length:    19.76 m (fuselage nose +5.85 m to tail rotor tip -10.8 m)
  Folded length:       12.50 m (TailFold hinged at Y=-6.65 m, Blade_1..4 fold aft)
  Height:               5.10 m (wheels resting flush at Z=0.0 for LCS-2 & DDG-51 flight decks)

Mission equipment:
  - AN/APS-153(V) circular chin maritime radar radome
  - AN/AAS-44C(V) nose FLIR/laser multi-spectral turret (FlirTurret)
  - 25-tube port sonobuoy launcher (5x5 visible tube array) + belly AN/AQS-22 dipping sonar well
  - AN/ALQ-210 ESM cheek pods, AN/ALE-47 flare dispensers, SATCOM dome, HF towel-bar antenna, rescue hoist
  - Twin T700-GE-401C sculpted nacelles with metallic intake lips & louvered HIRSS exhaust suppressors
  - Flush sculpted multi-pane cockpit canopy with mullions, interior glare shield & seats, open starboard doorway
    with sliding door parked aft on rails + DoorGun_Mount empty for real M240D & CrewFigure gunner
  - 4 detachable ordnance hardpoints (Pylon_L1, Pylon_L2, Pylon_R1, Pylon_R2) using real in-game
    light_missile.gltf (Hellfire) and mk54.gltf (Mk 54 Lightweight Torpedo).

Coordinate convention: Blender +Y nose forward, +Z up -> glTF export (export_yup=True) gives Godot -Z forward, +Y up.
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix, Euler

ROOT = r"D:\Naval Wargame"
MH60_DIR = os.path.join(ROOT, "assets", "aircraft", "mh60r")
TEX_DIR = os.path.join(MH60_DIR, "textures")
MK54_DIR = os.path.join(ROOT, "assets", "weapons", "mk54")
LIGHT_MISSILE_GLTF = os.path.join(ROOT, "assets", "weapons", "light_missile", "light_missile.gltf")
ARTIFACT_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\b948ef4d-380a-4f3b-aa6d-251d56f230ac"

for d in (MH60_DIR, TEX_DIR, MK54_DIR):
    os.makedirs(d, exist_ok=True)


# ================================================================ 2048x2048 PBR Texture Generation
def save_png(arr, path, srgb=True):
    h, w = arr.shape[:2]
    rgba = np.concatenate([arr, np.ones((h, w, 1), np.float32)], axis=-1) if arr.shape[2] == 3 else arr.astype(np.float32)
    flat = np.clip(rgba[::-1], 0.0, 1.0).astype(np.float32).ravel()
    img = bpy.data.images.new("_tmp_mh60_tex", width=w, height=h, alpha=(arr.shape[2] == 4))
    img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    img.pixels.foreach_set(flat)
    img.update()
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def fbm_noise(h, w, seed, grids=(8, 24, 64, 128)):
    acc = np.zeros((h, w), np.float32)
    amp, tot = 1.0, 0.0
    for idx, g in enumerate(grids):
        rng = np.random.default_rng(seed + idx * 31)
        pts = rng.random((g + 1, g + 1), dtype=np.float32)
        ys = np.linspace(0, g - 1e-4, h)
        xs = np.linspace(0, g - 1e-4, w)
        y0 = np.floor(ys).astype(int)
        x0 = np.floor(xs).astype(int)
        fy = (ys - y0)[:, None]
        fx = (xs - x0)[None, :]
        fy = fy * fy * (3 - 2 * fy)
        fx = fx * fx * (3 - 2 * fx)
        v = ((pts[y0[:, None], x0[None, :]] * (1 - fx) + pts[y0[:, None], x0[None, :] + 1] * fx) * (1 - fy)
             + (pts[y0[:, None] + 1, x0[None, :]] * (1 - fx) + pts[y0[:, None] + 1, x0[None, :] + 1] * fx) * fy)
        acc += v * amp
        tot += amp
        amp *= 0.48
    return acc / tot


def normal_from_height(hgt, strength=2.6):
    gy, gx = np.gradient(hgt)
    n = np.dstack([-gx * strength, gy * strength, np.ones_like(hgt, np.float32)])
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return n * 0.5 + 0.5


def generate_textures():
    W, H = 2048, 2048
    n = fbm_noise(H, W, 601, (10, 28, 72, 160))
    n2 = fbm_noise(H, W, 733, (16, 48, 128))
    u = np.linspace(0, 1, W)[None, :]   # 0 = tail, 1 = nose
    v = np.linspace(0, 1, H)[:, None]   # 0 = belly, 0.25 = stbd, 0.5 = top, 0.75 = port, 1.0 = belly

    # Smooth painted US Navy two-tone haze grey: FS 36320 upper (~0.38,0.41,0.44), FS 36375 lower (~0.48,0.51,0.54)
    top_mask = np.clip(1.0 - np.abs(v - 0.5) / 0.30, 0.0, 1.0)
    top_mask = top_mask * top_mask * (3 - 2 * top_mask)

    alb = np.empty((H, W, 3), np.float32)
    alb[..., 0] = (0.48 - 0.10 * top_mask) + 0.022 * (n - 0.5)
    alb[..., 1] = (0.51 - 0.095 * top_mask) + 0.022 * (n - 0.5)
    alb[..., 2] = (0.54 - 0.09 * top_mask) + 0.022 * (n - 0.5)

    hgt = (n2 - 0.5) * 0.018
    rough = 0.42 + 0.08 * n - 0.04 * top_mask
    metal = np.full((H, W), 0.10, np.float32)
    ao = np.ones((H, W), np.float32)

    # Very subtle painted fuselage station breaks only (no heavy quilted weld lines!)
    for uf in (0.18, 0.36, 0.54, 0.72, 0.86):
        m = np.abs(u - uf) < 0.00055
        hgt[np.broadcast_to(m, (H, W))] -= 0.035
        alb[np.broadcast_to(m, (H, W))] *= 0.986
    for vf in (0.16, 0.36, 0.64, 0.84):
        m = np.abs(v - vf) < 0.00050
        hgt[np.broadcast_to(m, (H, W))] -= 0.025
        alb[np.broadcast_to(m, (H, W))] *= 0.990

    # Subtle exhaust soot streaks aft of HIRSS nacelles
    soot_u = np.clip((u - 0.22) / 0.20, 0.0, 1.0) * np.clip((0.46 - u) / 0.08, 0.0, 1.0)
    soot_v = np.exp(-((v - 0.39) / 0.04) ** 2) + np.exp(-((v - 0.61) / 0.04) ** 2)
    soot = np.clip(soot_u * soot_v * (0.55 + 0.45 * n2), 0.0, 0.50)
    alb *= (1.0 - 0.38 * soot)[..., None]
    rough = np.clip(rough + 0.20 * soot, 0.15, 0.95)

    # Matte anti-glare charcoal nose deck in front of windshield (u > 0.81, top v near 0.5)
    ag = np.clip((u - 0.80) / 0.025, 0.0, 1.0) * np.clip((0.96 - u) / 0.025, 0.0, 1.0) * np.clip(1.0 - np.abs(v - 0.5) / 0.055, 0.0, 1.0)
    alb = alb * (1.0 - ag)[..., None] + np.array([0.11, 0.12, 0.13], np.float32) * ag[..., None]
    rough = rough * (1.0 - ag) + 0.78 * ag

    # Non-skid dark walkways on upper cabin deck
    walk = np.clip((u - 0.44) / 0.015, 0.0, 1.0) * np.clip((0.70 - u) / 0.015, 0.0, 1.0) * np.clip(1.0 - np.abs(v - 0.5) / 0.045, 0.0, 1.0)
    alb = alb * (1.0 - 0.55 * walk)[..., None] + np.array([0.16, 0.17, 0.18], np.float32) * (0.55 * walk)[..., None]
    rough = rough * (1.0 - walk) + 0.85 * walk

    # Subtle grime under belly
    belly = np.clip(1.0 - np.minimum(v, 1.0 - v) / 0.12, 0.0, 1.0)
    alb *= (1.0 - 0.08 * belly * (0.5 + 0.5 * n))[..., None]
    ao *= (1.0 - 0.08 * belly)

    # Save PBR maps (ORM: R=AO, G=Roughness, B=Metallic)
    alb_path = os.path.join(TEX_DIR, "mh60r_airframe_albedo.png")
    nrm_path = os.path.join(TEX_DIR, "mh60r_airframe_normal.png")
    orm_path = os.path.join(TEX_DIR, "mh60r_airframe_orm.png")
    save_png(alb, alb_path, srgb=True)
    save_png(normal_from_height(hgt, 1.2), nrm_path, srgb=False)
    save_png(np.dstack([np.clip(ao, 0.2, 1.0), np.clip(rough, 0.12, 0.96), np.clip(metal, 0.0, 1.0)]), orm_path, srgb=False)
    return alb_path, nrm_path, orm_path


# ================================================================ Scene & Material Helpers
def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_pbr_mat(name, alb_path, nrm_path, orm_path):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")

    def img_node(path, colorspace):
        n = nt.nodes.new("ShaderNodeTexImage")
        n.image = bpy.data.images.load(path)
        n.image.colorspace_settings.name = colorspace
        return n

    t_alb = img_node(alb_path, "sRGB")
    t_nrm = img_node(nrm_path, "Non-Color")
    t_orm = img_node(orm_path, "Non-Color")

    nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])

    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(t_orm.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])

    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nmap.inputs["Strength"].default_value = 0.35
    nt.links.new(t_nrm.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def make_mat(name, color, roughness=0.45, metallic=0.15, emission=None, alpha=1.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    if alpha < 0.99:
        bsdf.inputs["Alpha"].default_value = alpha
    if emission:
        bsdf.inputs["Emission Color"].default_value = (*emission, 1.0)
        bsdf.inputs["Emission Strength"].default_value = 1.1
    return mat


def add_obj(name, bm, mat, parent=None, loc=(0, 0, 0), rot=(0, 0, 0), smooth=True):
    mesh = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    if smooth:
        for p in mesh.polygons:
            p.use_smooth = True
    obj = bpy.data.objects.new(name, mesh)
    obj.data.materials.append(mat)
    bpy.context.collection.objects.link(obj)
    obj.location = loc
    obj.rotation_euler = rot
    if parent:
        obj.parent = parent
    return obj


def add_empty(name, parent, loc=(0, 0, 0), rot=(0, 0, 0)):
    e = bpy.data.objects.new(name, None)
    e.empty_display_size = 0.3
    bpy.context.collection.objects.link(e)
    e.location = loc
    e.rotation_euler = rot
    e.parent = parent
    return e


def make_box(bm, center, size, rot_euler=(0, 0, 0), bevel=0.0):
    mat = Matrix.Translation(center) @ Euler(rot_euler).to_matrix().to_4x4() @ Matrix.Diagonal((*size, 1.0))
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=mat)
    if bevel > 0.0:
        edges = list({e for v in res["verts"] for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=2, affect="EDGES")


def make_cyl_y(bm, y0, y1, r0, r1, seg=20, cx=0.0, cz=0.0, cap=True):
    ring0, ring1 = [], []
    for i in range(seg):
        a = 2.0 * math.pi * i / seg
        ca, sa = math.cos(a), math.sin(a)
        ring0.append(bm.verts.new((cx + ca * r0, y0, cz + sa * r0)))
        ring1.append(bm.verts.new((cx + ca * r1, y1, cz + sa * r1)))
    for i in range(seg):
        j = (i + 1) % seg
        bm.faces.new((ring0[i], ring0[j], ring1[j], ring1[i]))
    if cap:
        if r0 > 1e-4:
            bm.faces.new(list(reversed(ring0)))
        if r1 > 1e-4:
            bm.faces.new(ring1)


def make_tube(bm, p0, p1, r0, r1=None, seg=12):
    if r1 is None:
        r1 = r0
    v0, v1 = Vector(p0), Vector(p1)
    d = v1 - v0
    L = d.length
    if L < 1e-5:
        return
    z_axis = d.normalized()
    up = Vector((0, 0, 1)) if abs(z_axis.z) < 0.9 else Vector((1, 0, 0))
    x_axis = up.cross(z_axis).normalized()
    y_axis = z_axis.cross(x_axis).normalized()
    rA, rB = [], []
    for i in range(seg):
        a = 2.0 * math.pi * i / seg
        off = x_axis * math.cos(a) + y_axis * math.sin(a)
        rA.append(bm.verts.new(v0 + off * r0))
        rB.append(bm.verts.new(v1 + off * r1))
    for i in range(seg):
        j = (i + 1) % seg
        bm.faces.new((rA[i], rA[j], rB[j], rB[i]))
    bm.faces.new(list(reversed(rA)))
    bm.faces.new(rB)


def naca0012(x, thickness=0.12):
    """Symmetric NACA 00xx half-thickness at chord fraction x in [0,1]."""
    x = max(0.0, min(1.0, x))
    return 5.0 * thickness * (0.2969 * math.sqrt(x) - 0.1260 * x - 0.3516 * x**2 + 0.2843 * x**3 - 0.1036 * x**4)


def make_airfoil_loft(bm, stations, thickness=0.12, n_pts=14):
    """Lofts a wing/blade/fin through stations = [(center_vec, chord_vec, thick_vec), ...]."""
    xs = [0.5 * (1.0 - math.cos(math.pi * i / (n_pts - 1))) for i in range(n_pts)]
    profile = []
    for x in xs:
        profile.append((x - 0.30, naca0012(x, thickness)))
    for x in reversed(xs[1:-1]):
        profile.append((x - 0.30, -naca0012(x, thickness)))
    rings = []
    for c_vec, ch_vec, th_vec in stations:
        ring = [bm.verts.new(c_vec + ch_vec * px + th_vec * py) for px, py in profile]
        rings.append(ring)
    np_ = len(profile)
    for s in range(len(rings) - 1):
        for i in range(np_):
            j = (i + 1) % np_
            bm.faces.new((rings[s][i], rings[s][j], rings[s + 1][j], rings[s + 1][i]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])


def box_uv_project(bm, scale=0.16):
    uv_layer = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for lp in f.loops:
            co = lp.vert.co
            if ax >= ay and ax >= az:
                lp[uv_layer].uv = ((co.y + 7.0) * 0.075, (co.z) * 0.18 + 0.2)
            elif az >= ax and az >= ay:
                lp[uv_layer].uv = ((co.y + 7.0) * 0.075, 0.5 + co.x * 0.08)
            else:
                lp[uv_layer].uv = (co.x * scale + 0.5, co.z * scale + 0.3)


def export_gltf(filepath):
    bpy.ops.export_scene.gltf(
        filepath=filepath,
        export_format="GLTF_SEPARATE",
        export_yup=True,
        export_apply=False,
        export_materials="EXPORT",
    )


# ================================================================ 1. MK 54 LIGHTWEIGHT TORPEDO
def build_mk54():
    clear_scene()
    root = bpy.data.objects.new("Mk54", None)
    bpy.context.collection.objects.link(root)

    m_body = make_mat("M_Torp_Body", (0.16, 0.20, 0.18), roughness=0.40, metallic=0.28)
    m_nose = make_mat("M_Torp_Nose", (0.85, 0.36, 0.06), roughness=0.30, metallic=0.12)
    m_band = make_mat("M_Torp_Band", (0.82, 0.72, 0.12), roughness=0.35, metallic=0.10)
    m_shroud = make_mat("M_Torp_Shroud", (0.24, 0.26, 0.28), roughness=0.32, metallic=0.55)

    bm = bmesh.new()
    make_cyl_y(bm, -0.96, 1.08, 0.162, 0.162, seg=24)
    make_cyl_y(bm, -1.28, -0.96, 0.082, 0.162, seg=24)
    add_obj("Mk54_Body", bm, m_body, root)

    bm = bmesh.new()
    make_cyl_y(bm, 1.08, 1.24, 0.162, 0.132, seg=24)
    make_cyl_y(bm, 1.24, 1.33, 0.132, 0.072, seg=24)
    make_cyl_y(bm, 1.33, 1.36, 0.072, 0.015, seg=24)
    add_obj("Mk54_Nose", bm, m_nose, root)

    bm = bmesh.new()
    make_cyl_y(bm, 0.78, 0.85, 0.164, 0.164, seg=24, cap=False)
    add_obj("Mk54_Band", bm, m_band, root)

    bm = bmesh.new()
    make_cyl_y(bm, -1.36, -1.16, 0.155, 0.155, seg=24, cap=False)
    for k in range(4):
        ang = math.radians(k * 90)
        ca, sa = math.cos(ang), math.sin(ang)
        make_box(bm, (ca * 0.115, -1.24, sa * 0.115), (0.14, 0.22, 0.014), (0, -ang, 0))
    add_obj("Mk54_Tail", bm, m_shroud, root)

    export_gltf(os.path.join(MK54_DIR, "mk54.gltf"))
    print("Exported mk54.gltf")


# ================================================================ 2. SIKORSKY MH-60R SEAHAWK
def build_mh60r():
    clear_scene()
    alb_p, nrm_p, orm_p = generate_textures()

    root = bpy.data.objects.new("MH60R", None)
    bpy.context.collection.objects.link(root)

    m_air = make_pbr_mat("M_MH60_Airframe", alb_p, nrm_p, orm_p)
    m_dark = make_mat("M_MH60_Dark", (0.11, 0.12, 0.13), roughness=0.42, metallic=0.45)
    m_blade = make_mat("M_MH60_Blade", (0.13, 0.14, 0.15), roughness=0.38, metallic=0.22)
    m_tip = make_mat("M_MH60_Tip", (0.88, 0.72, 0.10), roughness=0.35, metallic=0.05)
    m_erosion = make_mat("M_MH60_Erosion", (0.58, 0.60, 0.62), roughness=0.26, metallic=0.80)
    m_glass = make_mat("M_MH60_Glass", (0.03, 0.07, 0.10), roughness=0.06, metallic=0.22)
    m_mullion = make_mat("M_MH60_Mullion", (0.34, 0.37, 0.40), roughness=0.44, metallic=0.14)
    m_interior = make_mat("M_MH60_Interior", (0.06, 0.07, 0.08), roughness=0.85, metallic=0.05)
    m_rubber = make_mat("M_MH60_Tire", (0.06, 0.06, 0.07), roughness=0.88, metallic=0.02)
    m_chrome = make_mat("M_MH60_Chrome", (0.76, 0.78, 0.80), roughness=0.14, metallic=0.95)
    m_metal = make_mat("M_MH60_Metal", (0.34, 0.36, 0.38), roughness=0.32, metallic=0.72)
    m_radome = make_mat("M_MH60_Radome", (0.24, 0.27, 0.30), roughness=0.44, metallic=0.08)
    m_exhaust = make_mat("M_MH60_Exhaust", (0.18, 0.16, 0.15), roughness=0.48, metallic=0.68)
    m_nav_r = make_mat("M_Nav_Red", (0.9, 0.1, 0.1), roughness=0.15, emission=(1.0, 0.15, 0.1))
    m_nav_g = make_mat("M_Nav_Green", (0.1, 0.9, 0.2), roughness=0.15, emission=(0.15, 1.0, 0.25))
    m_strobe = make_mat("M_Strobe", (1.0, 0.95, 0.85), roughness=0.15, emission=(1.0, 0.95, 0.85))

    # ---- 1. Sculpted 28-segment multi-station Seahawk fuselage loft with proper UVs
    # (y, half_width, top_z, bot_z, top_flatness, side_bulge)
    fuse_spec = [
        (-6.65, 0.30, 2.26, 1.56, 0.75, 0.78),   # tail-fold joint
        (-5.60, 0.36, 2.30, 1.48, 0.75, 0.78),
        (-4.50, 0.45, 2.34, 1.36, 0.76, 0.76),   # mid tail boom
        (-3.40, 0.58, 2.40, 1.20, 0.76, 0.76),
        (-2.50, 0.78, 2.48, 1.02, 0.74, 0.75),   # aft cabin taper
        (-1.75, 1.04, 2.58, 0.86, 0.70, 0.72),   # rear cabin bulkhead
        (-0.80, 1.16, 2.64, 0.80, 0.68, 0.70),   # main cabin rear
        ( 0.80, 1.18, 2.66, 0.78, 0.68, 0.70),   # main cabin mid (2.36 m beam)
        ( 1.90, 1.16, 2.64, 0.78, 0.68, 0.70),   # cockpit aft
        ( 2.65, 1.10, 2.54, 0.80, 0.72, 0.72),   # cockpit brow top
        ( 3.25, 1.02, 2.28, 0.84, 0.78, 0.74),   # windshield slope mid
        ( 3.85, 0.94, 1.94, 0.88, 0.80, 0.76),   # windshield base / instrument deck
        ( 4.55, 0.82, 1.78, 0.96, 0.82, 0.78),   # nose avionics bay
        ( 5.20, 0.62, 1.66, 1.06, 0.85, 0.82),   # nose taper
        ( 5.65, 0.36, 1.54, 1.16, 0.88, 0.88),   # nose cap
        ( 5.88, 0.12, 1.44, 1.24, 0.92, 0.92),   # nose tip
    ]

    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.verify()
    seg = 28
    rings = []
    for y, hw, z_top, z_bot, t_exp, s_exp in fuse_spec:
        zm = 0.5 * (z_top + z_bot)
        hz = 0.5 * (z_top - z_bot)
        ring = []
        for i in range(seg):
            # v = 0 at belly, 0.25 starboard, 0.5 top, 0.75 port
            ang = 2.0 * math.pi * i / seg - math.pi * 0.5
            ca, sa = math.cos(ang), math.sin(ang)
            x = math.copysign(abs(ca) ** s_exp, ca) * hw
            z = zm + math.copysign(abs(sa) ** t_exp, sa) * hz
            ring.append(bm_f.verts.new((x, y, z)))
        rings.append((y, ring))

    y_min, y_max = fuse_spec[0][0], fuse_spec[-1][0]
    for r in range(len(rings) - 1):
        y0, r0 = rings[r]
        y1, r1 = rings[r + 1]
        u0 = (y0 - y_min) / (y_max - y_min)
        u1 = (y1 - y_min) / (y_max - y_min)
        for i in range(seg):
            j = (i + 1) % seg
            v0, v1 = i / seg, (i + 1) / seg
            f = bm_f.faces.new((r0[i], r0[j], r1[j], r1[i]))
            f.loops[0][uv_f].uv = (u0, v0)
            f.loops[1][uv_f].uv = (u0, v1)
            f.loops[2][uv_f].uv = (u1, v1)
            f.loops[3][uv_f].uv = (u1, v0)
    bm_f.faces.new(list(reversed(rings[0][1])))
    bm_f.faces.new(rings[-1][1])
    add_obj("Fuselage", bm_f, m_air, root)

    # ---- 2. Authentic-scale MH-60R Cockpit Canopy, Compact Side Windows & Starboard Doorway
    bm_gl = bmesh.new()
    bm_mul = bmesh.new()
    # Sleek, properly scaled 3-pane MH-60R front windshield (center flat pane + angled pilot/copilot panes)
    ws_rows = [
        (3.70, 0.75, 2.09),  # bottom sill
        (3.33, 0.80, 2.32),  # mid slope
        (2.87, 0.81, 2.55),  # top brow
    ]
    ws_cols = 12
    ws_grid = []
    for y_r, hw_r, z_r in ws_rows:
        row = []
        for c in range(ws_cols + 1):
            t = -1.0 + 2.0 * c / ws_cols
            x = t * hw_r
            y = y_r - (t * t) * 0.18
            z = z_r - (t * t) * 0.06
            row.append(bm_gl.verts.new((x, y, z)))
        ws_grid.append(row)
    for r in range(len(ws_grid) - 1):
        for c in range(ws_cols):
            bm_gl.faces.new((ws_grid[r][c], ws_grid[r][c + 1], ws_grid[r + 1][c + 1], ws_grid[r + 1][c]))

    # Thin painted grey mullions framing the 3-pane windshield (outer posts + twin center posts)
    for c_idx in (0, 4, 8, ws_cols):
        p0, p1, p2 = ws_grid[0][c_idx].co, ws_grid[1][c_idx].co, ws_grid[2][c_idx].co
        make_tube(bm_mul, p0, p1, 0.018, 0.018, seg=8)
        make_tube(bm_mul, p1, p2, 0.018, 0.018, seg=8)
    for r_idx in (0, 2):
        for c in range(ws_cols):
            make_tube(bm_mul, ws_grid[r_idx][c].co, ws_grid[r_idx][c + 1].co, 0.018, 0.018, seg=8)

    # Compact upper-door cockpit windows (true MH-60R proportions: ~0.64 m long x 0.38 m tall)
    for s in (-1, 1):
        p_bl = Vector((s * 1.11, 3.08, 1.78))
        p_br = Vector((s * 1.16, 2.44, 1.76))
        p_tr = Vector((s * 1.08, 2.44, 2.16))
        p_tl = Vector((s * 0.99, 3.04, 2.14))
        v = [bm_gl.verts.new(p) for p in (p_bl, p_br, p_tr, p_tl)]
        bm_gl.faces.new(v if s > 0 else list(reversed(v)))
        for k in range(4):
            make_tube(bm_mul, (p_bl, p_br, p_tr, p_tl)[k], (p_bl, p_br, p_tr, p_tl)[(k + 1) % 4], 0.015, 0.015, seg=8)

    # Single compact port sensor-operator observer window (~0.54 m x 0.38 m, forward of sonobuoy array)
    p_pts = [Vector((-1.195, 1.10, 1.74)), Vector((-1.195, 0.56, 1.74)), Vector((-1.165, 0.56, 2.12)), Vector((-1.165, 1.10, 2.12))]
    bm_gl.faces.new(list(reversed([bm_gl.verts.new(p) for p in p_pts])))
    for k in range(4):
        make_tube(bm_mul, p_pts[k], p_pts[(k + 1) % 4], 0.015, 0.015, seg=8)

    # Compact window inset on the parked starboard sliding cabin door (door sits aft of doorway at y = -1.68..-0.48)
    sd_pts = [Vector((1.245, -0.82, 1.62)), Vector((1.245, -1.26, 1.62)), Vector((1.245, -1.26, 1.98)), Vector((1.245, -0.82, 1.98))]
    bm_gl.faces.new([bm_gl.verts.new(p) for p in sd_pts])
    for k in range(4):
        make_tube(bm_mul, sd_pts[k], sd_pts[(k + 1) % 4], 0.014, 0.014, seg=8)

    add_obj("Canopy_Glass", bm_gl, m_glass, root)
    add_obj("Canopy_Mullions", bm_mul, m_mullion, root)

    # Starboard open cabin doorway (y = -0.45..+0.75, z = 0.94..2.02) — completely clear aft of forward weapon stub wing!
    bm_int = bmesh.new()
    make_box(bm_int, (1.10, 0.15, 1.48), (0.16, 1.20, 1.08))  # dark open cabin interior
    add_obj("Cabin_Doorway", bm_int, m_interior, root)

    bm_door = bmesh.new()
    make_box(bm_door, (1.21, -1.08, 1.50), (0.055, 1.20, 1.10), bevel=0.015)
    make_box(bm_door, (1.20, -0.46, 2.08), (0.045, 2.50, 0.035))
    make_box(bm_door, (1.20, -0.46, 0.93), (0.045, 2.50, 0.035))
    box_uv_project(bm_door)
    add_obj("Sliding_Door", bm_door, m_air, root)

    # Rescue hoist winch drum mounted above starboard cabin doorway
    bm_h = bmesh.new()
    make_cyl_y(bm_h, 0.20, 0.78, 0.13, 0.13, seg=14, cx=1.26, cz=2.26)
    make_tube(bm_h, (1.05, 0.49, 2.34), (1.26, 0.49, 2.26), 0.042, 0.042, seg=8)
    add_obj("Rescue_Hoist", bm_h, m_dark, root)

    # ---- 3. Sculpted Twin T700-GE-401C Engine Nacelles, Dorsal Doghouse & Louvered HIRSS Exhausts
    bm_nac = bmesh.new()
    # Sculpted dorsal transmission deck & doghouse fairing
    dog_spec = [
        (-2.25, 0.34, 2.88, 2.38),
        (-1.40, 0.62, 3.06, 2.46),
        ( 0.35, 0.72, 3.16, 2.52),
        ( 1.55, 0.68, 3.10, 2.50),
        ( 2.25, 0.48, 2.88, 2.42),
        ( 2.65, 0.22, 2.64, 2.38),
    ]
    d_rings = []
    for y, hw, zt, zb in dog_spec:
        zm, hz = 0.5 * (zt + zb), 0.5 * (zt - zb)
        ring = []
        for i in range(16):
            a = 2.0 * math.pi * i / 16
            ring.append(bm_nac.verts.new((math.copysign(abs(math.cos(a)) ** 0.72, math.cos(a)) * hw,
                                          y, zm + math.copysign(abs(math.sin(a)) ** 0.72, math.sin(a)) * hz)))
        d_rings.append(ring)
    for r in range(len(d_rings) - 1):
        for i in range(16):
            j = (i + 1) % 16
            bm_nac.faces.new((d_rings[r][i], d_rings[r][j], d_rings[r + 1][j], d_rings[r + 1][i]))
    bm_nac.faces.new(list(reversed(d_rings[0])))
    bm_nac.faces.new(d_rings[-1])

    # Twin sculpted T700 pods
    for s in (-1, 1):
        make_cyl_y(bm_nac, -1.55, 1.55, 0.33, 0.37, seg=20, cx=s * 0.74, cz=2.76)
        make_cyl_y(bm_nac, 1.55, 2.08, 0.37, 0.25, seg=20, cx=s * 0.74, cz=2.76)
        make_cyl_y(bm_nac, -1.95, -1.55, 0.22, 0.33, seg=20, cx=s * 0.74, cz=2.76)
    box_uv_project(bm_nac)
    add_obj("Engine_Nacelles", bm_nac, m_air, root)

    # Metallic circular intake lips + compressor faces + louvered HIRSS exhaust baffles
    bm_in = bmesh.new()
    bm_ex = bmesh.new()
    for s in (-1, 1):
        make_cyl_y(bm_in, 2.04, 2.18, 0.26, 0.23, seg=20, cx=s * 0.74, cz=2.76, cap=False)
        make_cyl_y(bm_ex, 2.02, 2.06, 0.21, 0.21, seg=18, cx=s * 0.74, cz=2.76)  # dark intake throat
        # HIRSS IR-suppressor shroud & 3 internal louver baffles
        make_box(bm_ex, (s * 1.02, -1.28, 2.78), (0.34, 0.96, 0.38), (0, 0, s * math.radians(-14)), bevel=0.03)
        for b in (-0.10, 0.0, 0.10):
            make_box(bm_in, (s * 1.15, -1.30, 2.78 + b), (0.14, 0.78, 0.025), (0, 0, s * math.radians(-14)))
    add_obj("Engine_Intakes", bm_in, m_metal, root)
    add_obj("Engine_Exhausts", bm_ex, m_exhaust, root)

    # ---- 4. MH-60R Sensors & External Mission Hardware
    # AN/APS-153(V) chin radar radome with mounting collar
    bm_rad = bmesh.new()
    bmesh.ops.create_uvsphere(bm_rad, u_segments=24, v_segments=14, radius=0.74,
                              matrix=Matrix.Translation((0.0, 3.25, 0.80)) @ Matrix.Diagonal((1.0, 1.06, 0.38, 1.0)))
    add_obj("APS153_Radome", bm_rad, m_radome, root)

    # AN/AAS-44C FLIR multi-spectral turret on articulated gimbal yoke
    flir = add_empty("FlirTurret", root, loc=(0.0, 5.52, 0.92))
    bm_fl = bmesh.new()
    make_cyl_y(bm_fl, -0.10, 0.10, 0.14, 0.14, seg=14, cx=0, cz=0.22)
    make_box(bm_fl, (0, 0.0, 0.14), (0.34, 0.18, 0.18), bevel=0.02)
    bmesh.ops.create_uvsphere(bm_fl, u_segments=20, v_segments=12, radius=0.21, matrix=Matrix.Translation((0, 0.03, 0)))
    add_obj("AAS44_Turret", bm_fl, m_dark, flir)
    bm_op = bmesh.new()
    make_cyl_y(bm_op, 0.19, 0.25, 0.075, 0.075, seg=14, cx=0.055, cz=0.0)
    make_cyl_y(bm_op, 0.19, 0.24, 0.045, 0.045, seg=12, cx=-0.065, cz=0.025)
    add_obj("AAS44_Optics", bm_op, m_glass, flir)

    # Port 25-tube sonobuoy launcher (housing + visible 5x5 dark launch tubes!)
    bm_sb = bmesh.new()
    make_box(bm_sb, (-1.18, -1.20, 1.48), (0.20, 0.88, 0.62), bevel=0.02)
    box_uv_project(bm_sb)
    add_obj("Sonobuoy_Launcher", bm_sb, m_air, root)
    bm_sbt = bmesh.new()
    for r in range(5):
        for c in range(5):
            ty = -1.52 + c * 0.16
            tz = 1.24 + r * 0.12
            make_box(bm_sbt, (-1.285, ty, tz), (0.04, 0.09, 0.08))
    add_obj("Sonobuoy_Tubes", bm_sbt, m_dark, root)

    # AN/ALQ-210 ESM cheek pods, AN/ALE-47 chaff/flare dispensers, SATCOM dome, HF towel-bar, antennas, wire-cutters
    bm_det = bmesh.new()
    for s in (-1, 1):
        make_box(bm_det, (s * 0.86, 4.35, 1.38), (0.18, 0.78, 0.20), (0, 0, s * math.radians(-10)), bevel=0.03)  # ALQ-210
        make_box(bm_det, (s * 0.56, -3.75, 1.92), (0.14, 0.42, 0.22), (0, s * math.radians(20), 0), bevel=0.015)  # ALE-47
        make_tube(bm_det, (s * 0.55, 4.95, 1.62), (s * 0.62, 5.45, 1.62), 0.014, 0.008, seg=8)  # pitot probes
    # Dorsal SATCOM dome + UHF/VHF blade antennas + wire-strike cutters
    bmesh.ops.create_uvsphere(bm_det, u_segments=16, v_segments=10, radius=0.28,
                              matrix=Matrix.Translation((0.0, -2.15, 2.60)) @ Matrix.Diagonal((1.0, 1.2, 0.55, 1.0)))
    make_box(bm_det, (0.0, -3.55, 2.52), (0.03, 0.26, 0.34), (math.radians(-18), 0, 0))   # dorsal UHF blade
    make_box(bm_det, (0.0, -2.85, 0.96), (0.03, 0.28, 0.36), (math.radians(20), 0, 0))    # ventral VHF blade
    make_box(bm_det, (0.0, 2.75, 2.66), (0.025, 0.28, 0.28), (math.radians(-35), 0, 0))   # upper wire cutter
    make_box(bm_det, (0.0, 4.45, 0.82), (0.025, 0.26, 0.24), (math.radians(30), 0, 0))    # lower wire cutter
    # HF towel-bar antenna along starboard tail boom
    make_tube(bm_det, (0.58, -2.80, 1.85), (0.48, -5.85, 1.92), 0.014, 0.014, seg=8)
    make_tube(bm_det, (0.42, -2.80, 1.85), (0.58, -2.80, 1.85), 0.014, 0.014, seg=6)
    make_tube(bm_det, (0.32, -5.85, 1.92), (0.48, -5.85, 1.92), 0.014, 0.014, seg=6)
    # Belly AN/AQS-22 dipping sonar well collar
    make_cyl_y(bm_det, -0.35, 0.35, 0.26, 0.26, seg=18, cx=0.0, cz=0.76)
    add_obj("External_Sensors", bm_det, m_dark, root)

    # ---- 5. Forward-Mounted Airfoil Stub Wings (y = +1.70, clear FORWARD of open cabin doorway y = -0.45..+0.75!)
    bm_sw = bmesh.new()
    for s in (-1, 1):
        make_airfoil_loft(bm_sw, [
            (Vector((s * 1.06, 1.70, 1.32)), Vector((0.0, 0.78, 0.0)), Vector((0.0, 0.0, 0.78))),
            (Vector((s * 2.14, 1.66, 1.22)), Vector((0.0, 0.58, 0.0)), Vector((0.0, 0.0, 0.58))),
        ], thickness=0.18, n_pts=10)
    box_uv_project(bm_sw)
    add_obj("Stub_Wings", bm_sw, m_air, root)

    bm_py = bmesh.new()
    # Port M299 dual-rail strongback rack at y = +1.70 (forward of cabin doorway, clear of landing gear!)
    make_box(bm_py, (-1.72, 1.70, 1.15), (0.14, 0.74, 0.28), bevel=0.015)   # central M299 vertical strongback into wing
    make_box(bm_py, (-1.72, 1.70, 1.02), (0.54, 0.64, 0.075), bevel=0.01)   # horizontal spreader yoke spanning both rails

    # Starboard inboard BRU-14 torpedo pylon + sway braces (x = +1.64, clear outboard of landing gear tire at x=1.40!)
    make_box(bm_py, (1.64, 1.68, 1.16), (0.12, 0.84, 0.28), bevel=0.015)    # BRU-14 rack body solid into wing
    for sy in (1.38, 1.98):
        for sx in (-1, 1):
            make_box(bm_py, (1.64 + sx * 0.085, sy, 1.01), (0.04, 0.06, 0.09), (0, sx * math.radians(32), 0))  # sway braces

    # Full-length Hellfire launch rails (y = +1.06..+2.34, centered at y = +1.70) + vertical wing adapter pylons!
    # light_missile.gltf tail-origin at y = +0.81 -> extends +0.81..+2.59 (100% clear FORWARD of cabin doorway!)
    hellfire_stations = [
        ("Pylon_L1", -1.52, 0.89),
        ("Pylon_L2", -1.94, 0.89),
        ("Pylon_R2",  2.02, 0.89),
    ]
    for name, px, pz in hellfire_stations:
        make_box(bm_py, (px, 1.70, 1.12), (0.085, 0.68, 0.24), bevel=0.01)
        make_box(bm_py, (px, 1.70, pz + 0.112), (0.082, 1.28, 0.056), bevel=0.008)
        for cy in (1.22, 2.16):
            for sx in (-1, 1):
                make_box(bm_py, (px + sx * 0.038, cy, pz + 0.080), (0.020, 0.10, 0.042))
        add_empty(name, root, loc=(px, 0.81, pz))

    # Mk 54 torpedo hardpoint empty centered at (1.64, 1.68, 0.88) -> sits flush in BRU-14 sway braces, clear of gear!
    add_empty("Pylon_R1", root, loc=(1.64, 1.68, 0.88))
    add_obj("Pylon_Brackets", bm_py, m_dark, root)

    # Door gun mount right on the CABIN FLOOR sill edge of the open starboard doorway (x = 1.20, y = +0.20, z = 0.94)!
    add_empty("DoorGun_Mount", root, loc=(1.20, 0.20, 0.94))

    # Navigation & anti-collision strobe lights
    bm_nr = bmesh.new()
    bmesh.ops.create_uvsphere(bm_nr, u_segments=8, v_segments=6, radius=0.04, matrix=Matrix.Translation((-2.16, 1.68, 1.22)))
    add_obj("Nav_Port", bm_nr, m_nav_r, root)
    bm_ng = bmesh.new()
    bmesh.ops.create_uvsphere(bm_ng, u_segments=8, v_segments=6, radius=0.04, matrix=Matrix.Translation((2.16, 1.68, 1.22)))
    add_obj("Nav_Stbd", bm_ng, m_nav_g, root)
    bm_st = bmesh.new()
    bmesh.ops.create_uvsphere(bm_st, u_segments=8, v_segments=6, radius=0.045, matrix=Matrix.Translation((0.0, -1.85, 3.04)))
    add_obj("Strobe_Top", bm_st, m_strobe, root)

    # ---- 6. Detailed Main Landing Gear & Forward-Shifted Seahawk Tailwheel (flush at Z = 0.0)
    bm_lg = bmesh.new()
    bm_ch = bmesh.new()
    bm_tr = bmesh.new()
    for s in (-1, 1):
        # Upper shock strut housing + chrome lower oleo piston + diagonal drag brace
        make_tube(bm_lg, (s * 1.06, 1.62, 1.28), (s * 1.28, 1.62, 0.64), 0.068, 0.056, seg=12)
        make_tube(bm_ch, (s * 1.28, 1.62, 0.64), (s * 1.38, 1.62, 0.34), 0.042, 0.042, seg=12)
        make_tube(bm_lg, (s * 1.04, 1.02, 0.94), (s * 1.36, 1.56, 0.42), 0.044, 0.038, seg=10)
        # Wheel hub rim
        mat_hub = Matrix.Translation((s * 1.40, 1.62, 0.34)) @ Matrix.Rotation(math.pi * 0.5, 4, 'Y')
        bmesh.ops.create_cone(bm_lg, cap_ends=True, segments=18, radius1=0.16, radius2=0.16, depth=0.25, matrix=mat_hub)
        # Beveled rubber tire (radius 0.34 m centered at Z = 0.34 -> flush on deck Z = 0.0!)
        res_t = bmesh.ops.create_cone(bm_tr, cap_ends=True, segments=24, radius1=0.34, radius2=0.34, depth=0.22, matrix=mat_hub)
        edges_t = list({e for v in res_t["verts"] for e in v.link_edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > 0.6})
        bmesh.ops.bevel(bm_tr, geom=edges_t, offset=0.045, segments=3, affect="EDGES")

    # Seahawk forward-shifted tailwheel with dual fork strut at Y = -4.65, Z = 0.22
    make_tube(bm_lg, (0.0, -4.42, 1.42), (0.0, -4.60, 0.56), 0.062, 0.052, seg=12)
    make_tube(bm_ch, (0.0, -4.60, 0.56), (0.0, -4.65, 0.28), 0.038, 0.036, seg=10)
    for s in (-1, 1):
        make_tube(bm_lg, (s * 0.06, -4.62, 0.42), (s * 0.09, -4.65, 0.22), 0.022, 0.020, seg=8)
    mat_tw = Matrix.Translation((0.0, -4.65, 0.22)) @ Matrix.Rotation(math.pi * 0.5, 4, 'Y')
    bmesh.ops.create_cone(bm_lg, cap_ends=True, segments=14, radius1=0.10, radius2=0.10, depth=0.16, matrix=mat_tw)
    res_tw = bmesh.ops.create_cone(bm_tr, cap_ends=True, segments=20, radius1=0.22, radius2=0.22, depth=0.14, matrix=mat_tw)
    edges_tw = list({e for v in res_tw["verts"] for e in v.link_edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > 0.6})
    bmesh.ops.bevel(bm_tr, geom=edges_tw, offset=0.03, segments=2, affect="EDGES")

    add_obj("Gear_Struts", bm_lg, m_metal, root)
    add_obj("Gear_Pistons", bm_ch, m_chrome, root)
    add_obj("Gear_Tires", bm_tr, m_rubber, root)

    # ---- 7. Sculpted Folding Tail Pylon (Airfoil Fin + Airfoil Stabilator + 20° Canted Tail Rotor)
    tail_fold = add_empty("TailFold", root, loc=(0.0, -6.65, 1.90))
    bm_tf = bmesh.new()
    # Aft tail boom stub
    make_cyl_y(bm_tf, -2.30, 0.02, 0.21, 0.30, seg=20, cx=0.0, cz=0.0)
    # Swept airfoil vertical fin
    make_airfoil_loft(bm_tf, [
        (Vector((0.0, -1.70, 0.05)), Vector((0.0, 1.38, 0.0)), Vector((1.38, 0.0, 0.0))),
        (Vector((0.0, -2.28, 1.25)), Vector((0.0, 1.15, 0.0)), Vector((1.15, 0.0, 0.0))),
        (Vector((0.0, -2.75, 2.48)), Vector((0.0, 0.82, 0.0)), Vector((0.82, 0.0, 0.0))),
    ], thickness=0.18, n_pts=12)
    # Starboard folding airfoil stabilator (characteristic single-sided Seahawk stabilator)
    make_airfoil_loft(bm_tf, [
        (Vector((0.20, -1.90, 0.02)), Vector((0.0, 0.84, 0.0)), Vector((0.0, 0.0, 0.84))),
        (Vector((2.42, -2.02, -0.02)), Vector((0.0, 0.64, 0.0)), Vector((0.0, 0.0, 0.64))),
    ], thickness=0.14, n_pts=12)
    # Port stub fairing
    make_airfoil_loft(bm_tf, [
        (Vector((-0.20, -1.90, 0.02)), Vector((0.0, 0.72, 0.0)), Vector((0.0, 0.0, 0.72))),
        (Vector((-0.62, -1.96, 0.02)), Vector((0.0, 0.48, 0.0)), Vector((0.0, 0.0, 0.48))),
    ], thickness=0.14, n_pts=10)
    box_uv_project(bm_tf)
    add_obj("Tail_Pylon", bm_tf, m_air, tail_fold)

    # Tail rotor gearbox pod & 20° canted 4-blade airfoil tail rotor (diameter 3.35 m)
    tail_rotor = add_empty("TailRotor", tail_fold, loc=(0.40, -2.62, 2.22), rot=(0.0, math.radians(-20), 0.0))
    bm_trh = bmesh.new()
    bmesh.ops.create_cone(bm_trh, cap_ends=True, segments=16, radius1=0.16, radius2=0.14, depth=0.30,
                          matrix=Matrix.Rotation(math.pi * 0.5, 4, 'Y'))
    add_obj("TailRotor_Hub", bm_trh, m_dark, tail_rotor)

    bm_trb = bmesh.new()
    for k in range(4):
        ang = k * math.pi * 0.5
        R = Matrix.Rotation(ang, 3, 'X')
        make_airfoil_loft(bm_trb, [
            (R @ Vector((0.07, 0.0, 0.16)), R @ Vector((0.0, 0.18, 0.0)), R @ Vector((0.18, 0.0, 0.0))),
            (R @ Vector((0.07, 0.0, 1.67)), R @ Vector((0.0, 0.17, 0.0)), R @ Vector((0.17, 0.0, 0.0))),
        ], thickness=0.12, n_pts=10)
    add_obj("TailRotor_Blades", bm_trb, m_blade, tail_rotor)

    # ---- 8. Detailed Articulated 4-Blade Main Rotor Head (Swashplate, Pitch Links, Bifilar & Airfoil Blades)
    main_rotor = add_empty("MainRotor", root, loc=(0.0, 0.35, 3.86))
    bm_hub = bmesh.new()
    # Mast + lower/upper swashplates + central hub yoke + bifilar vibration absorber arms
    bmesh.ops.create_cone(bm_hub, cap_ends=True, segments=20, radius1=0.16, radius2=0.13, depth=0.82,
                          matrix=Matrix.Translation((0, 0, -0.36)))
    bmesh.ops.create_cone(bm_hub, cap_ends=True, segments=20, radius1=0.34, radius2=0.34, depth=0.06,
                          matrix=Matrix.Translation((0, 0, -0.22)))
    bmesh.ops.create_cone(bm_hub, cap_ends=True, segments=20, radius1=0.36, radius2=0.36, depth=0.05,
                          matrix=Matrix.Translation((0, 0, -0.14)))
    bmesh.ops.create_cone(bm_hub, cap_ends=True, segments=20, radius1=0.40, radius2=0.36, depth=0.16,
                          matrix=Matrix.Translation((0, 0, 0.02)))
    bmesh.ops.create_cone(bm_hub, cap_ends=True, segments=20, radius1=0.22, radius2=0.16, depth=0.14,
                          matrix=Matrix.Translation((0, 0, 0.15)))
    for k in range(4):
        a = k * math.pi * 0.5 + math.pi * 0.25
        ca, sa = math.cos(a), math.sin(a)
        # Pitch change links from upper swashplate to blade grip
        make_tube(bm_hub, (ca * 0.30, sa * 0.30, -0.14), (ca * 0.36, sa * 0.36, 0.02), 0.022, 0.022, seg=8)
        # Bifilar absorber arm on top of hub
        a2 = a + math.pi * 0.25
        make_tube(bm_hub, (0, 0, 0.14), (math.cos(a2) * 0.42, math.sin(a2) * 0.42, 0.14), 0.036, 0.048, seg=8)
    add_obj("Rotor_Hub", bm_hub, m_dark, main_rotor)

    # 4 individual folding airfoil blades (Blade_1..4, radius 8.18 m, 20° swept tips + yellow tip bands)
    for k in range(4):
        base_ang = k * math.pi * 0.5 + math.pi * 0.25
        blade_pivot = add_empty(f"Blade_{k + 1}", main_rotor, loc=(0.0, 0.0, 0.02), rot=(0.0, 0.0, base_ang))

        # Blade root cuff
        bm_cf = bmesh.new()
        make_box(bm_cf, (0.58, 0.0, 0.0), (0.62, 0.24, 0.11), bevel=0.02)
        add_obj(f"BladeCuff_{k + 1}", bm_cf, m_metal, blade_pivot)

        # True NACA airfoil blade with 20° swept tip
        bm_b = bmesh.new()
        make_airfoil_loft(bm_b, [
            (Vector((0.88, 0.0, 0.0)), Vector((0.0, -0.52, 0.0)), Vector((0.0, 0.0, 0.52))),
            (Vector((7.42, 0.0, 0.0)), Vector((0.0, -0.52, 0.0)), Vector((0.0, 0.0, 0.52))),
            (Vector((8.18, -0.26, 0.0)), Vector((0.0, -0.44, 0.0)), Vector((0.0, 0.0, 0.44))),
        ], thickness=0.11, n_pts=12)
        add_obj(f"BladeMesh_{k + 1}", bm_b, m_blade, blade_pivot)

        # Titanium leading-edge erosion strip + yellow tip warning stripe
        bm_er = bmesh.new()
        make_box(bm_er, (4.20, 0.155, 0.0), (6.40, 0.045, 0.032))
        add_obj(f"BladeEdge_{k + 1}", bm_er, m_erosion, blade_pivot)

        bm_t = bmesh.new()
        make_box(bm_t, (7.46, -0.02, 0.0), (0.28, 0.53, 0.062))
        add_obj(f"BladeTip_{k + 1}", bm_t, m_tip, blade_pivot)

    export_gltf(os.path.join(MH60_DIR, "mh60r.gltf"))
    print("Exported high-craft mh60r.gltf")

    render_previews(root, main_rotor, tail_fold)


def render_previews(root, main_rotor, tail_fold):
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 720
    scene.render.image_settings.file_format = "PNG"

    world = bpy.data.worlds.new("PreviewWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.14, 0.20, 0.28, 1.0)
    bg.inputs["Strength"].default_value = 0.85

    sun_data = bpy.data.lights.new("Sun", type="SUN")
    sun_data.energy = 3.6
    sun = bpy.data.objects.new("Sun", sun_data)
    sun.rotation_euler = (math.radians(46), math.radians(18), math.radians(-38))
    bpy.context.collection.objects.link(sun)

    fill_data = bpy.data.lights.new("Fill", type="AREA")
    fill_data.energy = 260
    fill_data.size = 12.0
    fill = bpy.data.objects.new("Fill", fill_data)
    fill.location = (-10, 8, 6)
    fill.rotation_euler = (Vector((0, 0, 1.5)) - fill.location).to_track_quat("-Z", "Y").to_euler()
    bpy.context.collection.objects.link(fill)

    bm_pad = bmesh.new()
    make_box(bm_pad, (0, -1.5, -0.05), (26, 26, 0.10))
    m_pad = make_mat("M_DeckPad", (0.15, 0.17, 0.19), roughness=0.82, metallic=0.05)
    add_obj("DeckPad", bm_pad, m_pad)

    # Mount the REAL in-game Hellfire (light_missile.gltf) and Mk 54 (mk54.gltf) at exact (0,0,0) hardpoint origin!
    def import_preview_ordnance(gltf_path, parent_name):
        p = bpy.data.objects.get(parent_name)
        if not p or not os.path.exists(gltf_path):
            return
        before = set(bpy.data.objects)
        bpy.ops.import_scene.gltf(filepath=gltf_path)
        added = set(bpy.data.objects) - before
        for o in added:
            # Hide distant LOD meshes (LM_Mid / LM_Far) so close-up preview shows true LM_Body!
            if o.name.startswith("LM_Mid") or o.name.startswith("LM_Far"):
                o.hide_render = True
                o.hide_viewport = True
            if o.parent is None:
                o.parent = p
                o.location = (0, 0, 0)
                o.rotation_euler = (0, 0, 0)

    import_preview_ordnance(LIGHT_MISSILE_GLTF, "Pylon_L1")
    import_preview_ordnance(LIGHT_MISSILE_GLTF, "Pylon_L2")
    import_preview_ordnance(os.path.join(MK54_DIR, "mk54.gltf"), "Pylon_R1")
    import_preview_ordnance(LIGHT_MISSILE_GLTF, "Pylon_R2")

    # Also mount real mg.gltf on DoorGun_Mount in preview so we verify pedestal sits squarely on the cabin floor!
    mg_gltf = os.path.join(ROOT, "assets", "weapons", "mg", "mg.gltf")
    dg = bpy.data.objects.get("DoorGun_Mount")
    if dg and os.path.exists(mg_gltf):
        before = set(bpy.data.objects)
        bpy.ops.import_scene.gltf(filepath=mg_gltf)
        for o in set(bpy.data.objects) - before:
            if o.parent is None:
                o.parent = dg
                o.location = (0, 0, 0)
                o.rotation_euler = (0, 0, -math.pi * 0.5)
                o.scale = (0.68, 0.68, 0.68)

    cam_data = bpy.data.cameras.new("Cam")
    cam_data.lens = 45
    cam = bpy.data.objects.new("Cam", cam_data)
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    def aim_and_render(cam_pos, target, filename):
        cam.location = Vector(cam_pos)
        direction = Vector(target) - cam.location
        cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(ARTIFACT_DIR, filename)
        bpy.ops.render.render(write_still=True)

    # 1. Three-quarter flight-ready view
    aim_and_render((11.2, 11.2, 5.8), (0.0, -0.8, 1.9), "mh60r_quarter.png")
    # 2. Close-up starboard / nose / canopy / sensors / Hellfire & Mk 54
    aim_and_render((5.8, 7.0, 2.5), (0.0, 1.8, 1.65), "mh60r_nose_weapons.png")

    # 3. Folded hangar-stowage view (port quarter showing sonobuoy 5x5 grid + folded tail & blades)
    tail_fold.rotation_euler = (0.0, 0.0, math.radians(-155))
    folded_angles = [math.radians(-84), math.radians(-96), math.radians(-84), math.radians(-96)]
    for k in range(4):
        b = bpy.data.objects.get(f"Blade_{k + 1}")
        if b:
            b.rotation_euler = (0.0, 0.0, folded_angles[k])
    aim_and_render((-10.2, 8.2, 4.8), (0.0, -1.0, 1.9), "mh60r_folded.png")
    print("Rendered high-craft MH-60R previews.")


if __name__ == "__main__":
    build_mk54()
    build_mh60r()
