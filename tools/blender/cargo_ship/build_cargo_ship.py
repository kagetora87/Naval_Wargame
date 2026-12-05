r"""White Shipping Feeder Container Ship (MV Husky Runner Class) — Standalone Hull & Modular Cargo Bays.

Built for Naval Wargame in headless Blender 5.2 (bpy).
Outputs:
  - assets/ships/cargo_ship/cargo_ship.gltf  (standalone ship without baked-in containers; 7 named Cargo_Bay_* empties for C# modular container spawning & RigidBody3D tipping/detachment!)

Coordinate convention (export_yup=True, matching ddg51.gltf):
  Blender +Y bow forward, +X starboard, Z = 0.000 m design waterline -> Godot -Z forward, +X starboard, Y = 0.000 m waterline.

Exact 1:1 dimensions:
  LOA: 138.0 m (Y = -69.0 .. +69.0 m, bulbous bow tip +71.2 m)
  Beam: 22.6 m (X = -11.3 .. +11.3 m)
  Draft: 7.8 m (Z = -7.8 .. 0.0 m)
  Freeboard / Main Deck: Z = +5.8 m; Forecastle Deck: Z = +8.6 m; Hatch Cover Top: Z = +7.4 m
  Masthead Height: 32.8 m above waterline

Usage:
  D:\Blender\blender.exe -b --python "D:\Naval Wargame\tools\blender\cargo_ship\build_cargo_ship.py"
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT_DIR = os.path.join(ROOT, "assets", "ships", "cargo_ship")
TEX_DIR = os.path.join(OUT_DIR, "textures")
PREVIEW_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"
os.makedirs(TEX_DIR, exist_ok=True)
os.makedirs(PREVIEW_DIR, exist_ok=True)


# ==============================================================================
# PURE-NUMPY 2048x2048 MARITIME HULL PBR + STERN NAMEPLATE GENERATOR
# ==============================================================================
FONT = {
    "D": [((0,0),(0,6)),((0,0),(2.6,0)),((2.6,0),(4,1.4)),((4,1.4),(4,4.6)),((4,4.6),(2.6,6)),((2.6,6),(0,6))],
    "E": [((4,0),(0,0)),((0,0),(0,6)),((0,6),(4,6)),((0,3),(3,3))],
    "H": [((0,0),(0,6)),((4,0),(4,6)),((0,3),(4,3))],
    "K": [((0,0),(0,6)),((4,0),(0.5,3)),((0.5,3),(4,6))],
    "L": [((0,0),(0,6)),((0,6),(4,6))],
    "N": [((0,6),(0,0)),((0,0),(4,6)),((4,6),(4,0))],
    "O": [((1,0),(3,0)),((3,0),(4,1)),((4,1),(4,5)),((4,5),(3,6)),((3,6),(1,6)),((1,6),(0,5)),((0,5),(0,1)),((0,1),(1,0))],
    "R": [((0,6),(0,0)),((0,0),(3,0)),((3,0),(4,1)),((4,1),(4,2.2)),((4,2.2),(3,3.2)),((3,3.2),(0,3.2)),((2,3.2),(4,6))],
    "S": [((4,1),(3,0)),((3,0),(1,0)),((1,0),(0,1)),((0,1),(0,2.2)),((0,2.2),(4,3.8)),((4,3.8),(4,5)),((4,5),(3,6)),((3,6),(1,6)),((1,6),(0,5))],
    "U": [((0,0),(0,5)),((0,5),(1,6)),((1,6),(3,6)),((3,6),(4,5)),((4,5),(4,0))],
    "Y": [((0,0),(2,3)),((4,0),(2,3)),((2,3),(2,6))],
}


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


def normal_from_height(hgt, strength=2.0):
    gx = (np.roll(hgt, -1, axis=1) - np.roll(hgt, 1, axis=1)) * 0.5 * strength
    gy = (np.roll(hgt, -1, axis=0) - np.roll(hgt, 1, axis=0)) * 0.5 * strength
    nx, ny, nz = -gx, gy, np.ones_like(hgt)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    return np.dstack([nx * inv * 0.5 + 0.5, ny * inv * 0.5 + 0.5, nz * inv * 0.5 + 0.5]).astype(np.float32)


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


def generate_textures():
    # 1. Maritime Blue Freeboard Welded Steel Plate PBR (1024x2048, horizontal strakes + subtle waterline wear, NO repetitive vertical streaks!)
    H, W = 1024, 2048
    n_mac = smooth_noise(H, W, 96, 96, 120)
    n_med = smooth_noise(H, W, 24, 24, 121)
    n_fin = smooth_noise(H, W, 6, 6, 122)

    alb = np.ones((H, W, 3), dtype=np.float32)
    alb[:, :, 0] = 0.11 + (n_mac - 0.5) * 0.030 + (n_med - 0.5) * 0.016
    alb[:, :, 1] = 0.41 + (n_mac - 0.5) * 0.036 + (n_med - 0.5) * 0.018
    alb[:, :, 2] = 0.68 + (n_mac - 0.5) * 0.036 + (n_med - 0.5) * 0.018

    hgt = (n_fin - 0.5) * 0.035 + (n_med - 0.5) * 0.020
    ao = np.ones((H, W), dtype=np.float32)
    # Welded horizontal hull strake plate seams
    for p in range(128, H, 128):
        hgt[p - 1:p + 2, :] -= 0.22
        ao[p - 2:p + 3, :] *= 0.90
        alb[p - 1:p + 1, :] *= 0.92
    for p in range(256, W, 256):
        hgt[:, p - 1:p + 2] -= 0.16
        ao[:, p - 1:p + 2] *= 0.94
    rough = np.clip(0.48 + (n_mac - 0.5) * 0.14 + (n_med - 0.5) * 0.06, 0.28, 0.85)
    metal = np.full((H, W), 0.22, dtype=np.float32)

    p_alb = os.path.join(TEX_DIR, "cargo_hull_albedo.png")
    p_nrm = os.path.join(TEX_DIR, "cargo_hull_normal.png")
    p_orm = os.path.join(TEX_DIR, "cargo_hull_orm.png")
    save_png(alb, p_alb, True)
    save_png(normal_from_height(hgt, 2.0), p_nrm, False)
    save_png(np.dstack([ao, rough, metal]), p_orm, False)

    # 2. Stern Transom Nameplate Decal ("HUSKY RUNNER / LONDON", 256x1024 RGBA)
    NH, NW = 256, 1024
    np_img = np.zeros((NH, NW, 4), dtype=np.float32)
    yy, xx = np.mgrid[0:NH, 0:NW]

    def draw_str(text, cy, sc):
        adv = 5.4 * sc
        x0_s = NW * 0.5 - len(text) * adv * 0.5
        y0_s = cy - 3.0 * sc
        for idx, ch in enumerate(text):
            segs = FONT.get(ch)
            if not segs:
                continue
            ox = x0_s + idx * adv
            for p0, p1 in segs:
                ax, ay = ox + p0[0] * sc, y0_s + p0[1] * sc
                bx, by = ox + p1[0] * sc, y0_s + p1[1] * sc
                dx, dy = bx - ax, by - ay
                t = np.clip(((xx - ax) * dx + (yy - ay) * dy) / max(1e-5, dx * dx + dy * dy), 0, 1)
                dist = np.sqrt((xx - (ax + t * dx)) ** 2 + (yy - (ay + t * dy)) ** 2)
                cov = np.clip(sc * 0.55 - dist, 0.0, 1.0)
                for c in range(3):
                    np_img[:, :, c] = np.maximum(np_img[:, :, c], cov * 0.94)
                np_img[:, :, 3] = np.maximum(np_img[:, :, 3], cov)

    draw_str("HUSKY RUNNER", 92, 13.5)
    draw_str("LONDON", 184, 9.5)
    p_name = os.path.join(TEX_DIR, "cargo_stern_name.png")
    save_png(np_img, p_name, True)

    return {"hull": (p_alb, p_nrm, p_orm), "name": p_name}


# ==============================================================================
# MATERIAL & GEOMETRY HELPERS
# ==============================================================================
def make_pbr_mat(name, alb_p, nrm_p, orm_p):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    def load_tex(path, srgb=True):
        img = bpy.data.images.load(path, check_existing=True)
        img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = img
        return tex

    t_alb, t_orm, t_nrm = load_tex(alb_p, True), load_tex(orm_p, False), load_tex(nrm_p, False)
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(t_orm.outputs["Color"], sep.inputs["Color"])
    mix_ao = nt.nodes.new("ShaderNodeMix")
    mix_ao.data_type = "RGBA"
    mix_ao.blend_type = "MULTIPLY"
    mix_ao.inputs["Factor"].default_value = 0.50
    nt.links.new(t_alb.outputs["Color"], mix_ao.inputs["A"])
    nt.links.new(sep.outputs["Red"], mix_ao.inputs["B"])
    nt.links.new(mix_ao.outputs["Result"], bsdf.inputs["Base Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nmap.inputs["Strength"].default_value = 1.0
    nt.links.new(t_nrm.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def make_decal_mat(name, path):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.use_backface_culling = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    img = bpy.data.images.load(path, check_existing=True)
    img.colorspace_settings.name = "sRGB"
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = img
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])
    bsdf.inputs["Roughness"].default_value = 0.45
    return m


def make_solid_mat(name, rgba, metallic=0.0, roughness=0.45, alpha=1.0, double_sided=False, spec=0.5):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.use_backface_culling = not double_sided
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (rgba[0], rgba[1], rgba[2], 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Specular IOR Level"].default_value = spec
    bsdf.inputs["Alpha"].default_value = alpha
    return m


def append_box(bm, uv, center, size, rot_euler=(0, 0, 0), bevel=0.0, mat_idx=0):
    tmp = bmesh.new()
    bmesh.ops.create_cube(tmp, size=1.0, matrix=Matrix.Diagonal((size[0], size[1], size[2], 1.0)))
    if bevel > 0.0:
        bmesh.ops.bevel(tmp, geom=list(tmp.edges), offset=bevel, segments=2, affect="EDGES", clamp_overlap=True)
    mat = Matrix.Translation(center) @ Euler(rot_euler, "XYZ").to_matrix().to_4x4()
    bmesh.ops.transform(tmp, matrix=mat, verts=list(tmp.verts))
    tmp.verts.ensure_lookup_table()
    vmap = {v.index: bm.verts.new(v.co) for v in tmp.verts}
    for f in tmp.faces:
        nf = bm.faces.new([vmap[v.index] for v in f.verts])
        nf.smooth = False
        nf.material_index = mat_idx
        for loop in nf.loops:
            co = loop.vert.co
            loop[uv].uv = (co.y * 0.025 + 0.5, co.z * 0.04 + 0.5)
    tmp.free()


def add_tube(bm, uv, p0, p1, r0, r1=None, seg=14, mat_idx=0, cap=True):
    if r1 is None:
        r1 = r0
    v0, v1 = Vector(p0), Vector(p1)
    d = v1 - v0
    if d.length < 1e-6:
        return
    z_a = d.normalized()
    ref = Vector((1, 0, 0)) if abs(z_a.x) < 0.8 else Vector((0, 1, 0))
    x_a = z_a.cross(ref).normalized()
    y_a = z_a.cross(x_a).normalized()
    r0_v = [bm.verts.new(v0 + (x_a * math.cos(2 * math.pi * i / seg) + y_a * math.sin(2 * math.pi * i / seg)) * r0) for i in range(seg)]
    r1_v = [bm.verts.new(v1 + (x_a * math.cos(2 * math.pi * i / seg) + y_a * math.sin(2 * math.pi * i / seg)) * r1) for i in range(seg)]
    for i in range(seg):
        j = (i + 1) % seg
        f = bm.faces.new((r0_v[i], r0_v[j], r1_v[j], r1_v[i]))
        f.smooth = True
        f.material_index = mat_idx
        for loop in f.loops:
            loop[uv].uv = (0.5, 0.5)
    if cap:
        bm.faces.new(list(reversed(r0_v))).material_index = mat_idx
        bm.faces.new(r1_v).material_index = mat_idx


def make_obj(name, bm, mats, parent=None, loc=(0, 0, 0), rot=(0, 0, 0)):
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    for m in mats:
        mesh.materials.append(m)
    obj = bpy.data.objects.new(name, mesh)
    obj.location = loc
    obj.rotation_euler = rot
    bpy.context.scene.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


def make_empty(name, parent=None, loc=(0, 0, 0), rot=(0, 0, 0)):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = "PLAIN_AXES"
    e.empty_display_size = 1.0
    e.location = loc
    e.rotation_euler = rot
    bpy.context.scene.collection.objects.link(e)
    if parent is not None:
        e.parent = parent
    return e


# ==============================================================================
# MAIN FEEDER CONTAINER SHIP BUILDER (MV HUSKY RUNNER CLASS)
# ==============================================================================
def build_cargo_ship():
    tex = generate_textures()

    m_hull = make_pbr_mat("Cargo_HullBlue", *tex["hull"])
    m_red = make_solid_mat("Cargo_AntifoulRed", (0.56, 0.11, 0.10), metallic=0.05, roughness=0.58)
    m_white = make_solid_mat("Cargo_SuperWhite", (0.86, 0.87, 0.88), metallic=0.06, roughness=0.46)
    m_deck = make_solid_mat("Cargo_DeckGrey", (0.28, 0.30, 0.33), metallic=0.22, roughness=0.68)
    m_dark = make_solid_mat("Cargo_FunnelBlack", (0.10, 0.11, 0.12), metallic=0.30, roughness=0.48)
    m_yellow = make_solid_mat("Cargo_CraneYellow", (0.82, 0.64, 0.12), metallic=0.25, roughness=0.42)
    m_orange = make_solid_mat("Cargo_LifeboatOrange", (0.88, 0.28, 0.06), metallic=0.08, roughness=0.34)
    m_glass = make_solid_mat("Cargo_BridgeGlass", (0.02, 0.05, 0.07), metallic=0.16, roughness=0.03, alpha=0.72, spec=0.98)
    m_bronze = make_solid_mat("Cargo_PropBronze", (0.64, 0.48, 0.20), metallic=0.90, roughness=0.26)
    m_name = make_decal_mat("Cargo_SternName", tex["name"])

    # Material indices: 0=m_hull, 1=m_red, 2=m_white, 3=m_deck, 4=m_dark, 5=m_yellow, 6=m_orange, 7=m_glass, 8=m_bronze
    mats_ship = [m_hull, m_red, m_white, m_deck, m_dark, m_yellow, m_orange, m_glass, m_bronze]

    root = make_empty("CargoShip")
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # ==========================================================================
    # 1. SCULPTED COMMERCIAL CONTAINER HULL (Smooth Parabolic Bow, Raked Stem, Smooth Underwater Bilge!)
    # Beam = 19.6 m (X = -9.8 .. +9.8 m) so 7 full 40-ft container rows fill the beam tightly out to the gunwales (ref1 & ref4!)
    # ==========================================================================
    hull_st = [
        (-69.0, 6.8, 8.6, -1.2, 5.8),   # Transom stern
        (-62.0, 8.2, 9.4, -4.8, 5.8),
        (-52.0, 9.3, 9.8, -7.2, 5.8),
        (-40.0, 9.8, 9.8, -7.8, 5.8),   # Parallel midbody aft
        (  0.0, 9.8, 9.8, -7.8, 5.8),   # Midship
        ( 34.0, 9.8, 9.8, -7.8, 5.8),   # Parallel midbody fwd
        ( 46.0, 8.6, 9.5, -7.6, 8.6),   # Forecastle step up!
        ( 53.0, 6.8, 8.6, -7.3, 8.6),   # Smooth parabolic flared bow stations
        ( 59.0, 4.6, 7.2, -6.8, 8.6),
        ( 64.0, 2.4, 5.0, -6.2, 8.6),
        ( 67.2, 0.9, 2.5, -5.6, 8.6),
        ( 69.0, 0.15, 0.4, -5.0, 8.6),  # Rounded parabolic stem
    ]
    # 13-point smooth rounded bilge cross-section per station (ZERO underwater bilge faceting!)
    h_rings = []
    for y, b_wl, b_dk, zk, zdk in hull_st:
        # Sweeping raked bow stem: upper deck extends slightly forward of waterline at bow!
        y_dk = y + (1.8 if y > 63.0 else (0.9 if y > 58.0 else 0.0))
        pts = [
            (-b_dk,        y_dk, zdk),
            (-b_wl,        y,    0.0),
            (-b_wl * 0.97, y,    zk * 0.35),
            (-b_wl * 0.88, y,    zk * 0.68),
            (-b_wl * 0.72, y,    zk * 0.90),
            (-b_wl * 0.45, y,    zk),
            ( 0.0,         y,    zk),
            ( b_wl * 0.45, y,    zk),
            ( b_wl * 0.72, y,    zk * 0.90),
            ( b_wl * 0.88, y,    zk * 0.68),
            ( b_wl * 0.97, y,    zk * 0.35),
            ( b_wl,        y,    0.0),
            ( b_dk,        y_dk, zdk),
        ]
        h_rings.append((y, [bm.verts.new(p) for p in pts]))

    for ri in range(len(h_rings) - 1):
        y0, r0 = h_rings[ri]
        y1, r1 = h_rings[ri + 1]
        for k in range(12):
            f = bm.faces.new((r0[k], r0[k + 1], r1[k + 1], r1[k]))
            f.smooth = True
            f.material_index = 0 if k in (0, 11) else 1
            for loop in f.loops:
                co = loop.vert.co
                loop[uv].uv = ((co.y + 70.0) / 140.0 * 4.0, (co.z + 8.0) / 17.0)
        fd = bm.faces.new((r0[0], r1[0], r1[12], r0[12]))
        fd.smooth = False
        fd.material_index = 0 if y0 >= 46.0 else 3
        for loop in fd.loops:
            loop[uv].uv = (0.5, 0.5)

    bm.faces.new(h_rings[0][1]).material_index = 0
    bm.faces.new(list(reversed(h_rings[-1][1]))).material_index = 0

    # Smoothly Blended Oxide-Red Bulbous Bow (Y = +59 .. +72.0 m, Z = -4.2 m, ref1 & ref3!)
    bulb_st = [
        (59.0, -4.5, 2.3, 2.4),
        (64.5, -4.3, 2.0, 2.1),
        (68.5, -4.2, 1.5, 1.6),
        (70.8, -4.2, 0.9, 1.0),
        (71.8, -4.2, 0.35, 0.4),
        (72.1, -4.2, 0.0, 0.0),
    ]
    b_rings = []
    for yb, zb, rx, rz in bulb_st:
        if rx <= 1e-4:
            b_rings.append((None, bm.verts.new((0.0, yb, zb))))
        else:
            b_rings.append(([bm.verts.new((math.cos(2 * math.pi * i / 24) * rx, yb, zb + math.sin(2 * math.pi * i / 24) * rz)) for i in range(24)], None))
    for ri in range(len(b_rings) - 1):
        r0, _ = b_rings[ri]
        r1, pt1 = b_rings[ri + 1]
        for i in range(24):
            j = (i + 1) % 24
            f = bm.faces.new((r0[i], r1[i], r1[j], r0[j])) if r1 else bm.faces.new((r0[i], pt1, r0[j]))
            f.smooth = True
            f.material_index = 1

    # Contoured Stern Skeg, Propeller Bossing & Rudder Horn (ref2!)
    add_tube(bm, uv, (0.0, -52.0, -5.0), (0.0, -63.5, -5.0), 1.35, 0.65, seg=18, mat_idx=1)
    append_box(bm, uv, (0.0, -66.5, -1.8), (0.85, 2.6, 2.8), bevel=0.18, mat_idx=1)  # rudder horn

    # ==========================================================================
    # 2. FORECASTLE DETAILS (Full-Perimeter Flared Blue Bulwark, Yellow Bow Mast, Mooring Winches, Chains & Anchors!)
    # ==========================================================================
    append_box(bm, uv, (0.0, 46.2, 7.6), (19.0, 0.55, 3.6), mat_idx=0)  # Forecastle breakwater coaming
    # Perimeter flared forecastle bulwark wall wrapping around parabolic bow!
    for ri in range(6, len(h_rings) - 1):
        for side_i in (0, 12):
            p0 = h_rings[ri][1][side_i].co
            p1 = h_rings[ri + 1][1][side_i].co
            v00, v01 = bm.verts.new(p0), bm.verts.new(p1)
            v11, v10 = bm.verts.new(p1 + Vector((0, 0, 1.15))), bm.verts.new(p0 + Vector((0, 0, 1.15)))
            f = bm.faces.new((v00, v01, v11, v10) if side_i == 0 else (v01, v00, v10, v11))
            f.material_index = 0
    # Tapered yellow forward navigation/anchor mast with yardarms & ladder rungs (ref1 & ref3!)
    add_tube(bm, uv, (0.0, 57.5, 8.6), (0.0, 57.5, 21.8), 0.68, 0.18, seg=16, mat_idx=5)
    append_box(bm, uv, (0.0, 57.8, 18.4), (2.8, 0.24, 0.16), mat_idx=5)
    append_box(bm, uv, (0.0, 57.8, 15.8), (1.8, 0.20, 0.14), mat_idx=5)
    # Twin-drum anchor windlasses with dark anchor chains, mooring winches & deck bollards (ref1 & ref4!)
    for wx, wy in ((-3.0, 53.5), (3.0, 53.5), (-3.2, 60.5), (3.2, 60.5)):
        append_box(bm, uv, (wx, wy, 9.25), (1.7, 2.2, 1.1), bevel=0.10, mat_idx=5)
        add_tube(bm, uv, (wx - 1.15, wy, 9.5), (wx + 1.15, wy, 9.5), 0.52, 0.52, seg=14, mat_idx=3)
    for s in (-1, 1):
        add_tube(bm, uv, (s * 3.0, 54.5, 8.8), (s * 5.2, 60.8, 8.65), 0.14, 0.14, seg=8, mat_idx=4)  # anchor chain
        # Bollard pairs & fairlead chocks
        for by_b in (51.0, 58.0, 63.0):
            add_tube(bm, uv, (s * 6.4, by_b, 8.6), (s * 6.4, by_b, 9.4), 0.22, 0.22, seg=10, mat_idx=4)
        # Flush dark anchor hawse pocket + stockless bower anchor flukes tucked on bow flank!
        append_box(bm, uv, (s * 6.5, 60.5, 5.2), (0.18, 1.4, 1.5), (0, 0, s * math.radians(28)), mat_idx=4)
        append_box(bm, uv, (s * 6.62, 60.5, 4.9), (0.28, 0.95, 1.1), (0, 0, s * math.radians(28)), bevel=0.05, mat_idx=4)

    # ==========================================================================
    # 3. CARGO DECK HATCH COAMINGS, SIDE BULWARKS & 7 FULL-BEAM 40-FT CONTAINER BAYS
    # ==========================================================================
    for s in (-1, 1):
        append_box(bm, uv, (s * 9.65, 1.5, 6.8), (0.30, 89.0, 2.0), mat_idx=0)
    bay_ys = [-37.0, -24.1, -11.2, 1.7, 14.6, 27.5, 40.4]
    for by in bay_ys:
        # Raised steel hatch cover & transverse lashing bridge girder (17.8 m W x 12.25 m L, Z = 5.8..7.4 m!)
        append_box(bm, uv, (0.0, by, 6.6), (17.9, 12.25, 1.6), bevel=0.06, mat_idx=3)
        append_box(bm, uv, (0.0, by - 6.30, 8.4), (18.4, 0.45, 0.35), mat_idx=2)  # transverse lashing catwalk!
        for s in (-1, 1):
            append_box(bm, uv, (s * 9.25, by - 6.30, 7.6), (0.28, 0.36, 3.6), mat_idx=2)

    # ==========================================================================
    # 4. OPEN MULTI-DECK AFT SUPERSTRUCTURE, STAIRWAYS, BRIDGE TRUSSES, FUNNEL, LATTICE MAST, LIFEBOAT & RESCUE BOAT
    # ==========================================================================
    # Lower aft poop hull (recessed open mooring gallery at stern supported by white structural columns, ref2!)
    append_box(bm, uv, (0.0, -56.0, 6.1), (18.2, 24.0, 0.6), mat_idx=3)          # Main aft working deck floor
    append_box(bm, uv, (0.0, -56.0, 9.6), (18.2, 24.0, 0.45), mat_idx=3)         # Upper poop deck slab (open gallery below!)
    append_box(bm, uv, (0.0, -51.5, 7.8), (13.6, 12.0, 3.4), mat_idx=2)          # Recessed inner crew deckhouse core
    # White structural columns framing open stern mooring gallery & side walkways (ref2!)
    for cy in (-67.4, -63.0, -58.5, -54.0, -49.5, -45.5):
        for s in (-1, 1):
            append_box(bm, uv, (s * 8.85, cy, 7.8), (0.35, 0.35, 3.4), mat_idx=2)
    for cx in (-6.0, -3.0, 0.0, 3.0, 6.0):
        append_box(bm, uv, (cx, -67.4, 7.8), (0.35, 0.35, 3.4), mat_idx=2)

    # Mid & upper white accommodation tower (Y = -57.0 .. -45.5 m) + open aft balcony walkways & exterior stairways!
    append_box(bm, uv, (0.0, -51.2, 15.6), (13.8, 11.4, 11.6), bevel=0.06, mat_idx=2)
    for rx in np.linspace(-8.8, 8.8, 10):
        add_tube(bm, uv, (rx, -67.6, 9.8), (rx, -67.6, 11.1), 0.055, 0.055, seg=6, mat_idx=5)
    add_tube(bm, uv, (-8.8, -67.6, 11.0), (8.8, -67.6, 11.0), 0.065, 0.065, seg=6, mat_idx=5)
    add_tube(bm, uv, (-8.8, -67.6, 10.4), (8.8, -67.6, 10.4), 0.045, 0.045, seg=6, mat_idx=5)
    for s in (-1, 1):
        add_tube(bm, uv, (s * 8.8, -67.6, 11.0), (s * 8.8, -45.5, 11.0), 0.065, 0.065, seg=6, mat_idx=5)
        add_tube(bm, uv, (s * 8.8, -67.6, 10.4), (s * 8.8, -45.5, 10.4), 0.045, 0.045, seg=6, mat_idx=5)
    # 3 Aft open balcony walkways + angled exterior deck-to-deck steel stairways with handrails (ref2!)
    for idx_b, bz in enumerate((13.0, 16.0, 19.0)):
        append_box(bm, uv, (0.0, -57.8, bz), (11.2, 2.0, 0.25), mat_idx=3)
        add_tube(bm, uv, (-5.6, -58.7, bz + 1.1), (5.6, -58.7, bz + 1.1), 0.055, 0.055, seg=6, mat_idx=5)
        add_tube(bm, uv, (-5.6, -58.7, bz + 0.55), (5.6, -58.7, bz + 0.55), 0.04, 0.04, seg=6, mat_idx=5)
        # Angled exterior steel staircase climbing between decks
        sx_dir = 1 if idx_b % 2 == 0 else -1
        add_tube(bm, uv, (sx_dir * -2.8, -58.4, bz), (sx_dir * 2.2, -58.4, bz + 3.0), 0.22, 0.22, seg=6, mat_idx=4)

    # Cantilevered Navigation Bridge Deck + Full-Width Bridge Wings + Large Triangular Support Brackets (ref1, ref2, ref3!)
    append_box(bm, uv, (0.0, -49.5, 22.1), (20.8, 6.2, 0.85), bevel=0.06, mat_idx=2)
    append_box(bm, uv, (0.0, -49.5, 24.45), (15.4, 6.5, 0.42), bevel=0.05, mat_idx=2)
    for s in (-1, 1):
        # Heavy triangular under-wing structural support brackets (ref1 & ref3!)
        add_tube(bm, uv, (s * 6.8, -48.0, 18.2), (s * 10.0, -48.0, 21.8), 0.30, 0.26, seg=10, mat_idx=2)
        add_tube(bm, uv, (s * 6.8, -51.0, 18.2), (s * 10.0, -51.0, 21.8), 0.30, 0.26, seg=10, mat_idx=2)
    # Dark bridge interior + glossy wraparound bridge windows + 7 crisp painted mullions!
    append_box(bm, uv, (0.0, -49.8, 23.3), (13.6, 5.0, 1.8), mat_idx=4)
    append_box(bm, uv, (0.0, -46.85, 23.35), (14.0, 0.16, 1.35), mat_idx=7)
    for mx in (-6.4, -4.3, -2.15, 0.0, 2.15, 4.3, 6.4):
        append_box(bm, uv, (mx, -46.75, 23.35), (0.24, 0.18, 1.48), mat_idx=2)
    for s in (-1, 1):
        append_box(bm, uv, (s * 7.05, -49.6, 23.35), (0.16, 5.0, 1.35), mat_idx=7)
        for my in (-47.6, -49.6, -51.6):
            append_box(bm, uv, (s * 7.12, my, 23.35), (0.18, 0.24, 1.48), mat_idx=2)
        append_box(bm, uv, (s * 10.3, -49.5, 23.1), (0.20, 6.2, 1.2), mat_idx=2)
        append_box(bm, uv, (s * 8.6, -46.4, 23.1), (3.4, 0.20, 1.2), mat_idx=2)
        add_tube(bm, uv, (s * 7.6, -46.4, 25.6), (s * 7.6, -52.6, 25.6), 0.06, 0.06, seg=6, mat_idx=5)
    add_tube(bm, uv, (-7.6, -46.4, 25.6), (7.6, -46.4, 25.6), 0.06, 0.06, seg=6, mat_idx=5)
    # Recessed cabin windows on white accommodation front & sides
    for wz in (13.0, 16.0, 19.0):
        for wx in (-4.8, -2.4, 0.0, 2.4, 4.8):
            append_box(bm, uv, (wx, -45.45, wz), (0.95, 0.14, 0.82), mat_idx=4)
        for wy in (-47.6, -51.2, -54.8):
            for s in (-1, 1):
                append_box(bm, uv, (s * 6.95, wy, wz), (0.14, 0.95, 0.82), mat_idx=4)

    # Tapered Black Funnel Casing + Aft Grey Louver Panels + Angled Multi-Pipe Orange Exhausts (ref2!)
    f_bot = [bm.verts.new(p) for p in ((-2.3, -59.5, 21.0), (2.3, -59.5, 21.0), (2.3, -53.2, 21.0), (-2.3, -53.2, 21.0))]
    f_top = [bm.verts.new(p) for p in ((-1.6, -58.6, 29.8), (1.6, -58.6, 29.8), (1.6, -54.2, 29.8), (-1.6, -54.2, 29.8))]
    for i in range(4):
        j = (i + 1) % 4
        bm.faces.new((f_bot[i], f_bot[j], f_top[j], f_top[i])).material_index = 4
    bm.faces.new(f_top).material_index = 4
    # Twin grey vent louver panels on aft face of funnel (ref2!)
    append_box(bm, uv, (0.0, -59.1, 24.4), (2.6, 0.18, 2.0), mat_idx=2)
    append_box(bm, uv, (0.0, -58.9, 27.2), (2.2, 0.18, 1.6), mat_idx=2)
    add_tube(bm, uv, (-0.65, -56.4, 29.4), (-0.65, -57.1, 31.8), 0.56, 0.50, seg=14, mat_idx=6)
    add_tube(bm, uv, ( 0.65, -56.4, 29.4), ( 0.65, -57.1, 31.8), 0.56, 0.50, seg=14, mat_idx=6)
    add_tube(bm, uv, ( 0.0,  -55.6, 29.4), ( 0.0,  -56.0, 31.0), 0.34, 0.30, seg=12, mat_idx=6)

    # Main Radar Mast + Platform + Scanners + Lattice SATCOM Radome Tower (ref2!)
    add_tube(bm, uv, (0.0, -50.8, 24.6), (0.0, -50.8, 34.2), 0.52, 0.18, seg=12, mat_idx=4)
    append_box(bm, uv, (0.0, -50.8, 29.8), (3.4, 1.4, 0.18), mat_idx=4)  # mast platform
    append_box(bm, uv, (0.0, -50.1, 31.2), (4.2, 0.35, 0.22), mat_idx=4)
    append_box(bm, uv, (0.0, -49.8, 33.2), (2.8, 0.28, 0.24), mat_idx=2)
    # 4-legged lattice tower supporting white SATCOM radome (ref2!)
    for lx in (4.1, 5.1):
        for ly in (-50.1, -51.1):
            add_tube(bm, uv, (lx, ly, 24.6), (4.6, -50.6, 29.2), 0.07, 0.05, seg=6, mat_idx=4)
    sat_st = [(29.0 + 1.4 * t, 0.72 * math.sin(t * math.pi)) for t in np.linspace(0.0, 1.0, 8)]
    for i_s in range(len(sat_st) - 1):
        z0, r0 = sat_st[i_s]
        z1, r1 = sat_st[i_s + 1]
        if r0 > 1e-4 and r1 > 1e-4:
            add_tube(bm, uv, (4.6, -50.6, z0), (4.6, -50.6, z1), r0, r1, seg=14, mat_idx=2, cap=False)

    # Detailed Yellow Aft Provision Crane (turntable, hydraulic piston, hoist wire) + Port Secondary Crane & Rescue Boat (ref2!)
    add_tube(bm, uv, (5.4, -60.5, 9.8), (5.4, -60.5, 14.8), 0.75, 0.68, seg=14, mat_idx=5)
    append_box(bm, uv, (0.6, -60.5, 15.2), (10.8, 0.82, 0.82), bevel=0.06, mat_idx=5)
    add_tube(bm, uv, (4.6, -60.5, 12.0), (1.8, -60.5, 14.9), 0.16, 0.14, seg=8, mat_idx=3)  # hydraulic luffing piston
    add_tube(bm, uv, (-4.2, -60.5, 15.0), (-4.2, -60.5, 11.4), 0.04, 0.04, seg=6, mat_idx=4)  # hoist wire
    append_box(bm, uv, (-4.2, -60.5, 11.2), (0.45, 0.45, 0.55), mat_idx=6)  # red hook block
    # Port aft rescue boat + secondary jib crane (ref2!)
    add_tube(bm, uv, (-6.2, -62.5, 9.8), (-6.2, -62.5, 12.6), 0.45, 0.40, seg=10, mat_idx=5)
    append_box(bm, uv, (-3.2, -62.5, 12.9), (6.6, 0.52, 0.50), bevel=0.05, mat_idx=5)
    append_box(bm, uv, (-4.8, -64.5, 10.6), (1.8, 4.4, 1.1), bevel=0.35, mat_idx=6)  # orange port rescue boat!

    # Sculpted Bright-Orange Enclosed Free-Fall Stern Lifeboat + A-Frame Davit Cradle + Dark Cabin Windows (ref2 & ref3!)
    append_box(bm, uv, (7.0, -63.8, 11.0), (2.2, 7.6, 0.30), (math.radians(-30), 0, 0), bevel=0.04, mat_idx=2)
    for ds in (-1.15, 1.15):
        add_tube(bm, uv, (7.0 + ds, -67.0, 9.6), (7.0 + ds, -61.5, 13.8), 0.14, 0.12, seg=8, mat_idx=2)  # A-frame davit
    lb_mat = Matrix.Translation((7.0, -63.4, 12.4)) @ Euler((math.radians(-30), 0, 0), "XYZ").to_matrix().to_4x4()
    lb_st = [(-3.6, 0.0, 0.0), (-2.6, 0.85, 0.72), (-0.8, 1.15, 0.95), (1.8, 1.12, 0.92), (3.4, 0.75, 0.68), (3.8, 0.0, 0.0)]
    lb_rings = []
    for yl, rx, rz in lb_st:
        if rx <= 1e-4:
            lb_rings.append((None, bm.verts.new(lb_mat @ Vector((0, yl, 0)))))
        else:
            lb_rings.append(([bm.verts.new(lb_mat @ Vector((math.cos(2 * math.pi * i / 16) * rx, yl, math.sin(2 * math.pi * i / 16) * rz))) for i in range(16)], None))
    for ri in range(len(lb_rings) - 1):
        r0, pt0 = lb_rings[ri]
        r1, pt1 = lb_rings[ri + 1]
        for i in range(16):
            j = (i + 1) % 16
            f = bm.faces.new((r0[i], r1[i], r1[j], r0[j])) if (r0 and r1) else (bm.faces.new((pt0, r1[i], r1[j])) if pt0 else bm.faces.new((r0[i], pt1, r0[j])))
            f.smooth = True
            f.material_index = 6
    append_box(bm, uv, (7.0, -61.6, 13.8), (1.35, 1.2, 0.55), (math.radians(-30), 0, 0), mat_idx=4)  # lifeboat cabin windows

    # White Draft/Plimsoll Marks & Bow-Thruster Emblem on Both Hull Flanks (ref1 & ref3!)
    for s in (-1, 1):
        for dy_m in (-28.0, 32.0):
            append_box(bm, uv, (s * 9.84, dy_m, 2.2), (0.04, 0.25, 2.2), mat_idx=2)
            append_box(bm, uv, (s * 9.84, dy_m, 1.1), (0.04, 0.95, 0.22), mat_idx=2)

    make_obj("CargoShip_Hull", bm, mats_ship, parent=root)

    # Stern Transom Nameplate Decal ("HUSKY RUNNER / LONDON" — crisp, properly proportioned!)
    bm_nm = bmesh.new()
    uv_nm = bm_nm.loops.layers.uv.new("UVMap")
    f_nm = bm_nm.faces.new([
        bm_nm.verts.new((-5.2, -69.08, 1.8)), bm_nm.verts.new(( 5.2, -69.08, 1.8)),
        bm_nm.verts.new(( 5.2, -69.08, 4.6)), bm_nm.verts.new((-5.2, -69.08, 4.6)),
    ])
    f_nm.material_index = 0
    for loop, uvp in zip(f_nm.loops, [(0, 0), (1, 0), (1, 1), (0, 1)]):
        loop[uv_nm].uv = uvp
    make_obj("CargoShip_Nameplate", bm_nm, [m_name], parent=root)

    # ==========================================================================
    # 5. ARTICULATED UNDERWATER RUNNING GEAR (Larger Contoured 4-Blade Brass Propeller & Rudder!)
    # ==========================================================================
    prop_piv = make_empty("Propeller", parent=root, loc=(0.0, -64.0, -4.9))
    bm_pr = bmesh.new()
    uv_pr = bm_pr.loops.layers.uv.new("UVMap")
    add_tube(bm_pr, uv_pr, (0.0, -0.8, 0.0), (0.0, 0.9, 0.0), 0.62, 0.72, seg=16, mat_idx=0)
    for k in range(4):
        ang = k * math.pi * 0.5
        bx, bz = math.cos(ang) * 1.75, math.sin(ang) * 1.75
        append_box(bm_pr, uv_pr, (bx, 0.0, bz), (2.7, 0.22, 1.15), (math.radians(30), -ang, 0), bevel=0.10, mat_idx=0)
    make_obj("Propeller_Mesh", bm_pr, [m_bronze], parent=prop_piv)

    rud_piv = make_empty("Rudder", parent=root, loc=(0.0, -66.8, -4.6))
    bm_rd = bmesh.new()
    uv_rd = bm_rd.loops.layers.uv.new("UVMap")
    append_box(bm_rd, uv_rd, (0.0, -0.4, 0.0), (0.58, 3.2, 5.2), bevel=0.18, mat_idx=0)
    make_obj("Rudder_Mesh", bm_rd, [m_red], parent=rud_piv)

    # ==========================================================================
    # 6. NAMED CARGO BAY EMPTIES (FOR C# MODULAR DETACHABLE CONTAINER SPAWNING!) + EXHAUST + FAR LOD
    # ==========================================================================
    for idx, by in enumerate(bay_ys, start=1):
        make_empty(f"Cargo_Bay_{idx}", parent=root, loc=(0.0, by, 7.40))
    make_empty("Exhaust_Funnel", parent=root, loc=(0.0, -57.0, 31.5))

    # Low-Poly Far LOD (CargoShip_Far — RTS 1-5 km silhouette!)
    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    append_box(bm_f, uv_f, (0.0, 0.0, 1.0), (22.0, 134.0, 10.0), mat_idx=0)
    append_box(bm_f, uv_f, (0.0, -52.0, 15.0), (16.0, 14.0, 18.0), mat_idx=2)
    append_box(bm_f, uv_f, (0.0, -56.0, 26.0), (4.4, 6.0, 8.0), mat_idx=4)
    make_obj("CargoShip_Far", bm_f, mats_ship, parent=root)

    return root, bay_ys


# ==============================================================================
# EXPORT & 5 CRISP 1440x900 EEVEE AgX STUDIO PREVIEWS (WITH MODULAR DETACHABLE CONTAINERS!)
# ==============================================================================
def export_gltf(root, path):
    bpy.ops.object.select_all(action="DESELECT")
    for o in [root] + list(root.children_recursive):
        o.select_set(True)
    bpy.ops.export_scene.gltf(
        filepath=path, export_format="GLTF_SEPARATE", use_selection=True,
        export_texture_dir="textures", export_apply=True, export_yup=True,
    )
    lod0, far = 0, 0
    for o in [root] + list(root.children_recursive):
        if o.type == "MESH":
            deps = bpy.context.evaluated_depsgraph_get()
            ev = o.evaluated_get(deps)
            me = ev.to_mesh()
            me.calc_loop_triangles()
            nt = len(me.loop_triangles)
            ev.to_mesh_clear()
            if o.name.endswith("_Far"):
                far += nt
            else:
                lod0 += nt
    print(f"EXPORTED {path} | LOD0={lod0} tris, Far={far} tris")


def setup_studio_eevee():
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    sc.eevee.taa_render_samples = 64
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

    add_area("KeyLight",  (120.0, 90.0, 140.0), (0.0, 0.0, 8.0), 850000, 60.0, 40.0, (1.0, 0.98, 0.94))
    add_area("FillLight", (-110.0, 70.0, 50.0), (0.0, 0.0, 8.0), 320000, 70.0, 45.0, (0.82, 0.90, 1.0))
    add_area("RimLight",  (-70.0, -130.0, 90.0),(0.0, 0.0, 8.0), 520000, 60.0, 35.0, (0.95, 0.98, 1.0))

    cam_d = bpy.data.cameras.new("StudioCam")
    cam_d.clip_start, cam_d.clip_end = 0.5, 1000.0
    cam = bpy.data.objects.new("StudioCam", cam_d)
    sc.collection.objects.link(cam)
    sc.camera = cam
    return sc, cam


def aim_cam(cam, pos, target, lens=45.0):
    cam.data.lens = lens
    cam.location = pos
    cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    ship_root, bay_ys = build_cargo_ship()

    # Export clean standalone container ship (NO baked-in containers!)
    export_gltf(ship_root, os.path.join(OUT_DIR, "cargo_ship.gltf"))

    for o in ship_root.children_recursive:
        if o.name.endswith("_Far"):
            o.hide_render = True

    # Load all 6 standalone modular container glTFs once as reusable templates, then instance across the 7 cargo bays!
    variants = ["red", "blue", "navy", "white", "green", "orange"]
    templates = {}
    for v in variants:
        before = set(bpy.data.objects)
        bpy.ops.import_scene.gltf(filepath=os.path.join(ROOT, "assets", "props", "containers", f"container_{v}.gltf"))
        added = [o for o in bpy.data.objects if o not in before]
        mesh_obj = next(o for o in added if o.type == "MESH")
        templates[v] = mesh_obj.data
        for o in added:
            bpy.data.objects.remove(o, do_unlink=True)

    # Populate all 7 cargo bays with authentic stacked containers (2-5 tiers high, matching ref1..ref4!)
    rng = np.random.default_rng(42)
    bay_tiers = [5, 5, 4, 4, 4, 2, 2]  # Tall aft near bridge, stepped lower forward for bridge visibility (ref3!)
    row_xs = [-7.62, -5.08, -2.54, 0.0, 2.54, 5.08, 7.62]
    spawned_boxes = []
    for b_idx, (by, max_t) in enumerate(zip(bay_ys, bay_tiers)):
        bay_empty = next(o for o in ship_root.children_recursive if o.name == f"Cargo_Bay_{b_idx + 1}")
        for r_idx, rx in enumerate(row_xs):
            # Forward bays narrow slightly near forecastle
            if b_idx >= 5 and abs(rx) > 5.5:
                continue
            for tier in range(max_t):
                v = variants[int(rng.integers(0, len(variants)))]
                bo = bpy.data.objects.new(f"Box_B{b_idx+1}_R{r_idx}_T{tier}", templates[v])
                bo.parent = bay_empty
                bo.location = (rx, 0.0, tier * 2.59)
                bpy.context.scene.collection.objects.link(bo)
                spawned_boxes.append((b_idx, r_idx, tier, bo))

    sc, cam = setup_studio_eevee()

    def render(fn):
        sc.render.filepath = os.path.join(PREVIEW_DIR, fn)
        bpy.ops.render.render(write_still=True)

    # VIEW 1: Port-Bow 3/4 View (matching ref1.png, 100% uncropped!)
    aim_cam(cam, (-124.0, 128.0, 48.0), (0.0, 2.0, 9.0), lens=44.0)
    render("cargo_1_port_bow_34.png")

    # VIEW 2: Starboard-Stern 3/4 View (matching ref2.png: superstructure, funnel, lifeboat, cranes, propeller & rudder!)
    aim_cam(cam, (108.0, -132.0, 40.0), (0.0, -14.0, 10.0), lens=44.0)
    render("cargo_2_stbd_stern_34.png")

    # VIEW 3: Starboard Broadside Profile (matching ref3.png, 100% uncropped!)
    aim_cam(cam, (212.0, 0.0, 14.0), (0.0, 0.0, 10.0), lens=46.0)
    render("cargo_3_stbd_profile.png")

    # VIEW 4: Top-Down Horizontal Planform View (matching ref4.png, 100% uncropped!)
    cam.data.lens = 45.0
    cam.location = (0.0, 0.0, 215.0)
    cam.rotation_euler = (0.0, 0.0, math.radians(-90.0))
    render("cargo_4_top_planform.png")

    # VIEW 5: Foundering / Heavy Starboard List Demo (cleanly outboard falling containers — ZERO hull/stack clipping!)
    ship_root.rotation_euler = (0.0, math.radians(22.0), 0.0)
    fall_idx = 0
    for b_idx, r_idx, tier, bo in spawned_boxes:
        if r_idx == 6 and tier >= 2 and b_idx in (1, 2, 3):
            # Detach & tumble cleanly outboard of starboard gunwale (X = +12.5..+18.5 m, ZERO clipping!)
            fall_idx += 1
            bo.location = (12.8 + (tier - 2) * 3.2, (fall_idx % 3 - 1) * 1.2, 4.0 - (tier - 2) * 3.8)
            bo.rotation_euler = (math.radians(14 * (fall_idx % 3 - 1)), math.radians(32 + tier * 16), math.radians(-16 + fall_idx * 9))
    aim_cam(cam, (112.0, 96.0, 36.0), (8.0, -4.0, 6.0), lens=44.0)
    render("cargo_5_list_detachment_demo.png")

    print("ALL 5 CARGO CONTAINER SHIP STUDIO PREVIEWS RENDERED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
