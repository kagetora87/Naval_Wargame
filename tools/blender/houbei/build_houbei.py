r"""PLAN Type 022 Houbei Wave-Piercing Catamaran Stealth Missile Boat — 1:1 Procedural Blender 5.2 Generator.

Built for Naval Wargame.
Outputs:
  - assets/ships/houbei/houbei.gltf  (LOD0 + Houbei_Far, waterline Z=0.0, twin 4-cell inclined YJ-83 stealth bays with hollow scorched cells + Missile_Door_L/R + Missile_Spawn_1..8 + Backblast_L/R, Bridge_Crew_1/2 inside 7-window bridge, Turret_Train/Elev 30mm rotary gun, Radar_Main/Nav, 4 Waterjet nozzles)
  - 4 studio verification renders in artifact folder (houbei_1..4.png)

Coordinate convention (export_yup=True, matching ddg51.gltf & cargo_ship.gltf):
  Blender: +Y bow forward, +X starboard, Z = 0.000 m design waterline -> Godot: -Z forward, +X starboard, Y = 0.000 m waterline.
Exact 1:1 OSINT dimensions (ref3_houdong_5view.png):
  LOA: 42.6 m (Y = -21.3 .. +21.3 m) | Beam: 12.2 m (X = -6.1 .. +6.1 m) | Draft: 1.5 m | Masthead: 14.8 m

Usage:
  D:\Blender\blender.exe -b --python "D:\Naval Wargame\tools\blender\houbei\build_houbei.py"
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT_DIR = os.path.join(ROOT, "assets", "ships", "houbei")
TEX_DIR = os.path.join(OUT_DIR, "textures")
PREVIEW_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"
os.makedirs(TEX_DIR, exist_ok=True)
os.makedirs(PREVIEW_DIR, exist_ok=True)


# ==============================================================================
# PURE-NUMPY 2048x2048 PLAN ORGANIC MARITIME DAZZLE CAMOUFLAGE PBR GENERATOR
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
    """Generate 1024x2048 PLAN Type 022 Houbei Organic Blue/White/Grey/Black Dazzle Camouflage PBR (ref1..ref3!)."""
    H, W = 1024, 2048
    # Smooth low-frequency organic blob fields thresholded into crisp 4-color PLAN dazzle camo!
    f1 = smooth_noise(H, W, 190, 220, 801)
    f2 = smooth_noise(H, W, 140, 170, 802)
    n_med = smooth_noise(H, W, 28, 28, 803)
    n_fin = smooth_noise(H, W, 6, 6, 804)

    alb = np.zeros((H, W, 3), dtype=np.float32)
    # Base: Light Naval Grey (#B5BEC4)
    alb[:] = (0.68, 0.72, 0.75)
    # Bold PLAN Sea-Blue organic patches (#1B66B8)
    m_blue = (f1 > 0.50)
    alb[m_blue] = (0.11, 0.40, 0.74)
    # Crisp Off-White dazzle islands (#ECEFEF)
    m_white = (f2 > 0.64) & (~m_blue)
    alb[m_white] = (0.88, 0.90, 0.91)
    # Bold Charcoal-Black stealth breakup blobs (#14181C, matching ref1 & ref2!)
    m_blk = (f1 < 0.31) & (f2 < 0.46)
    alb[m_blk] = (0.08, 0.10, 0.12)

    alb = np.clip(alb + (n_med[:, :, None] - 0.5) * 0.030 + (n_fin[:, :, None] - 0.5) * 0.012, 0.02, 0.96)
    hgt = (n_fin - 0.5) * 0.028
    ao = np.ones((H, W), dtype=np.float32)
    for p in range(128, H, 128):
        hgt[p - 1:p + 2, :] -= 0.20
        ao[p - 2:p + 3, :] *= 0.90
    for p in range(256, W, 256):
        hgt[:, p - 1:p + 2] -= 0.18
        ao[:, p - 2:p + 3] *= 0.92
    rough = np.clip(0.46 + (n_med - 0.5) * 0.14, 0.28, 0.80)
    metal = np.full((H, W), 0.24, dtype=np.float32)

    p_alb = os.path.join(TEX_DIR, "houbei_camo_albedo.png")
    p_nrm = os.path.join(TEX_DIR, "houbei_camo_normal.png")
    p_orm = os.path.join(TEX_DIR, "houbei_camo_orm.png")
    save_png(alb, p_alb, True)
    save_png(normal_from_height(hgt, 2.0), p_nrm, False)
    save_png(np.dstack([ao, rough, metal]), p_orm, False)
    return (p_alb, p_nrm, p_orm)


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
    mix_ao.inputs["Factor"].default_value = 0.45
    nt.links.new(t_alb.outputs["Color"], mix_ao.inputs["A"])
    nt.links.new(sep.outputs["Red"], mix_ao.inputs["B"])
    nt.links.new(mix_ao.outputs["Result"], bsdf.inputs["Base Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nmap.inputs["Strength"].default_value = 0.85
    nt.links.new(t_nrm.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def make_solid_mat(name, rgba, metallic=0.15, roughness=0.45, alpha=1.0, spec=0.5):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (rgba[0], rgba[1], rgba[2], 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Specular IOR Level"].default_value = spec
    bsdf.inputs["Alpha"].default_value = alpha
    return m


def ship_uv(co):
    return ((co.y + 22.0) / 44.0, (co.z + 2.0) / 14.0)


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
            loop[uv].uv = ship_uv(loop.vert.co)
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
            loop[uv].uv = ship_uv(loop.vert.co)
    if cap:
        bm.faces.new(list(reversed(r0_v))).material_index = mat_idx
        bm.faces.new(r1_v).material_index = mat_idx


def add_sphere(bm, uv, center, rx, ry=None, rz=None, seg=12, rings=8, mat_idx=0):
    if ry is None:
        ry = rx
    if rz is None:
        rz = rx
    tmp = bmesh.new()
    bmesh.ops.create_uvsphere(tmp, u_segments=seg, v_segments=rings, radius=1.0)
    mat = Matrix.Translation(center) @ Matrix.Diagonal((rx, ry, rz, 1.0))
    bmesh.ops.transform(tmp, matrix=mat, verts=list(tmp.verts))
    tmp.verts.ensure_lookup_table()
    vmap = {v.index: bm.verts.new(v.co) for v in tmp.verts}
    for f in tmp.faces:
        nf = bm.faces.new([vmap[v.index] for v in f.verts])
        nf.smooth = True
        nf.material_index = mat_idx
        for loop in nf.loops:
            loop[uv].uv = (0.5, 0.5)
    tmp.free()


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


def make_empty(name, parent=None, loc=(0, 0, 0), rot=(0, 0, 0), size=0.4):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = "PLAIN_AXES"
    e.empty_display_size = size
    e.location = loc
    e.rotation_euler = rot
    bpy.context.scene.collection.objects.link(e)
    if parent is not None:
        e.parent = parent
    return e


def build_bridge_crew(name, mats, parent, loc):
    """Little standing/seated bridge officer placeholder visible through the 7-window stealth bridge!"""
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    # Legs, torso, shoulders, head & naval cap (H = 1.72 m!)
    for s in (-1, 1):
        add_tube(bm, uv, (s * 0.11, 0.0, 0.0), (s * 0.11, 0.0, 0.85), 0.068, 0.075, seg=10, mat_idx=0)
    add_tube(bm, uv, (0.0, 0.0, 0.82), (0.0, 0.0, 1.38), 0.155, 0.195, seg=14, mat_idx=0)
    add_sphere(bm, uv, (0.0, 0.0, 1.32), 0.22, 0.13, 0.12, seg=12, rings=8, mat_idx=0)
    add_tube(bm, uv, (0.0, 0.0, 1.38), (0.0, 0.0, 1.48), 0.055, 0.050, seg=10, mat_idx=1)
    add_sphere(bm, uv, (0.0, 0.0, 1.58), 0.098, 0.112, 0.120, seg=14, rings=10, mat_idx=1)
    add_sphere(bm, uv, (0.0, 0.0, 1.66), 0.115, 0.125, 0.055, seg=14, rings=8, mat_idx=2)  # white PLAN naval cap
    append_box(bm, uv, (0.0, 0.11, 1.63), (0.14, 0.10, 0.018), mat_idx=3)  # dark cap visor
    return make_obj(name, bm, [mats["crew_blue"], mats["crew_skin"], mats["white_cap"], mats["dark_metal"]], parent=parent, loc=loc)


# ==============================================================================
# MAIN TYPE 022 HOUBEI MISSILE BOAT BUILDER
# ==============================================================================
def build_houbei():
    p_alb, p_nrm, p_orm = generate_textures()

    mats = {
        "camo": make_pbr_mat("Houbei_DazzleCamo", p_alb, p_nrm, p_orm),
        "hull_dark": make_solid_mat("Houbei_AntifoulBlack", (0.08, 0.09, 0.10), metallic=0.15, roughness=0.58),
        "deck_grey": make_solid_mat("Houbei_DeckGrey", (0.34, 0.37, 0.40), metallic=0.20, roughness=0.68),
        "dark_metal": make_solid_mat("Houbei_DarkMetal", (0.12, 0.13, 0.15), metallic=0.65, roughness=0.44),
        "scorch": make_solid_mat("Houbei_ScorchedCell", (0.03, 0.03, 0.035), metallic=0.15, roughness=0.92),
        "glass": make_solid_mat("Houbei_BridgeGlass", (0.04, 0.08, 0.11), metallic=0.14, roughness=0.04, alpha=0.38, spec=0.96),
        "radome": make_solid_mat("Houbei_RadomeWhite", (0.86, 0.87, 0.88), metallic=0.05, roughness=0.38),
        "crew_blue": make_solid_mat("PLAN_OfficerBlue", (0.12, 0.24, 0.42), metallic=0.02, roughness=0.80),
        "crew_skin": make_solid_mat("PLAN_OfficerSkin", (0.74, 0.56, 0.44), metallic=0.0, roughness=0.62),
        "white_cap": make_solid_mat("PLAN_WhiteCap", (0.94, 0.94, 0.92), metallic=0.02, roughness=0.50),
    }

    # Material slots: 0=camo, 1=hull_dark, 2=deck_grey, 3=dark_metal, 4=scorch, 5=glass, 6=radome
    hull_mats = [mats["camo"], mats["hull_dark"], mats["deck_grey"], mats["dark_metal"], mats["scorch"], mats["glass"], mats["radome"]]

    root = make_empty("Houbei", size=1.0)
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # ==========================================================================
    # 1. TWIN WAVE-PIERCING CATAMARAN DEMIHULLS (X = +/-4.45 m, Z = -1.5 .. +1.8 m, ref3!)
    # ==========================================================================
    for s in (-1, 1):
        cx = s * 4.45
        # (y, half_w_wl, half_w_top, z_keel, z_top)
        demi_st = [
            (-20.8, 1.35, 1.55, -1.20, 1.75),
            (-14.0, 1.48, 1.65, -1.48, 1.80),
            (  0.0, 1.45, 1.60, -1.50, 1.80),
            (  9.0, 1.15, 1.30, -1.45, 1.65),
            ( 14.5, 0.65, 0.72, -1.35, 1.25),
            ( 17.8, 0.22, 0.18, -1.10, 0.55),
            ( 18.8, 0.04, 0.04, -0.70, 0.10),  # razor-sharp wave-piercing bow tip!
        ]
        d_rings = []
        for y, hw_w, hw_t, zk, zt in demi_st:
            pts = [
                (cx - hw_t, y, zt),
                (cx - hw_w, y, 0.0),
                (cx - hw_w * 0.75, y, zk * 0.75),
                (cx, y, zk),
                (cx + hw_w * 0.75, y, zk * 0.75),
                (cx + hw_w, y, 0.0),
                (cx + hw_t, y, zt),
            ]
            d_rings.append([bm.verts.new(p) for p in pts])
        for ri in range(len(d_rings) - 1):
            r0, r1 = d_rings[ri], d_rings[ri + 1]
            for k in range(6):
                f = bm.faces.new((r0[k], r0[k + 1], r1[k + 1], r1[k]))
                f.smooth = True
                f.material_index = 0 if k in (0, 5) else 1
                for loop in f.loops:
                    loop[uv].uv = ship_uv(loop.vert.co)
            bm.faces.new((r0[0], r1[0], r1[6], r0[6])).material_index = 0
        bm.faces.new(d_rings[0]).material_index = 1
        bm.faces.new(list(reversed(d_rings[-1]))).material_index = 1

        # Twin Stern Waterjet Thruster Nozzles per Demihull (4 total, ref3 stern view!)
        for wx in (-0.52, 0.52):
            add_tube(bm, uv, (cx + wx, -20.6, -0.45), (cx + wx, -21.45, -0.45), 0.34, 0.26, seg=14, mat_idx=3)
            make_empty(f"Waterjet_{'R' if s > 0 else 'L'}_{1 if wx < 0 else 2}", parent=root, loc=(cx + wx, -21.5, -0.45), size=0.3)

    # ==========================================================================
    # 2. FACETED STEALTH CATAMARAN BRIDGE-DECK, CENTRAL BOW NACELLE & TUMBLEHOME SIDES (ref3!)
    # ==========================================================================
    # (y, half_w_bot, half_w_deck, z_tunnel, z_deck)
    body_st = [
        (-20.4, 5.95, 5.10, 1.55, 3.60),   # Low aft deck transom
        (-16.5, 6.05, 5.20, 1.55, 3.85),
        ( -4.5, 6.10, 5.15, 1.55, 4.55),   # Midships full beam (12.2 m!)
        (  6.0, 5.75, 4.75, 1.60, 4.55),   # Forward bridge shoulder
        ( 12.0, 4.65, 3.85, 1.60, 3.85),   # Foredeck gun mount zone
        ( 17.5, 2.30, 1.90, 1.45, 3.45),   # Swept central wave-piercing bow
        ( 21.3, 0.15, 0.12, 1.85, 3.35),   # Sharp bow stem tip (LOA = 42.6 m!)
    ]
    b_rings = []
    for y, hwb, hwd, zt, zd in body_st:
        pts = [
            (-hwd, y, zd), (-hwb, y, zt + 0.45), (-hwb * 0.72, y, zt),
            ( 0.0, y, zt - (0.75 if y > 10.0 else 0.0)),  # Central bow wave-piercing keel nacelle!
            ( hwb * 0.72, y, zt), ( hwb, y, zt + 0.45), ( hwd, y, zd),
        ]
        b_rings.append([bm.verts.new(p) for p in pts])
    for ri in range(len(b_rings) - 1):
        r0, r1 = b_rings[ri], b_rings[ri + 1]
        for k in range(6):
            f = bm.faces.new((r0[k], r0[k + 1], r1[k + 1], r1[k]))
            f.smooth = False  # Crisp faceted stealth hull planes!
            f.material_index = 0
            for loop in f.loops:
                loop[uv].uv = ship_uv(loop.vert.co)
        fd = bm.faces.new((r0[0], r1[0], r1[6], r0[6]))
        fd.smooth = False
        fd.material_index = 2
        for loop in fd.loops:
            loop[uv].uv = ship_uv(loop.vert.co)
    bm.faces.new(b_rings[0]).material_index = 0
    bm.faces.new(list(reversed(b_rings[-1]))).material_index = 0

    # ==========================================================================
    # 3. FACETED 7-WINDOW STEALTH BRIDGE CABIN (HOLLOW INTERIOR FOR CREW PLACEHOLDERS!)
    # ==========================================================================
    # Seamless faceted stealth bridge integrated into hull deck (ref3!)
    append_box(bm, uv, (0.0, 5.2, 4.90), (7.6, 5.4, 0.88), bevel=0.05, mat_idx=0)  # lower bridge skirt
    append_box(bm, uv, (0.0, 2.7, 5.82), (7.4, 0.35, 1.65), mat_idx=0)  # rear bridge bulkhead
    append_box(bm, uv, (0.0, 4.75, 6.62), (7.0, 4.5, 0.22), bevel=0.04, mat_idx=0)  # bridge roof (cleanly meets backward-raked glass!)
    # Bridge interior dark helm console & chart table
    append_box(bm, uv, (0.0, 6.7, 5.35), (5.8, 0.75, 0.65), mat_idx=3)
    # Seamless side bridge cheeks closing corner gap with backward-raked windshield!
    for s in (-1, 1):
        append_box(bm, uv, (s * 3.52, 4.9, 5.88), (0.28, 4.5, 1.48), (0, s * math.radians(-10), 0), mat_idx=0)
    # Sloped backward-raked (+20 deg!) 7-pane tinted glass bridge windows + 8 crisp mullions tucked cleanly under roof (ref3!)
    append_box(bm, uv, (0.0, 7.12, 5.92), (6.70, 0.06, 1.32), (math.radians(20), 0, 0), mat_idx=5)
    for mx in np.linspace(-3.32, 3.32, 8):
        append_box(bm, uv, (float(mx), 7.14, 5.92), (0.14, 0.16, 1.38), (math.radians(20), 0, 0), mat_idx=0)

    # Twin 4-tube decoy/chaff launchers flanking bridge (4 real cylindrical tubes per mount, ref3!)
    for s in (-1, 1):
        append_box(bm, uv, (s * 3.4, 8.6, 4.60), (0.45, 0.45, 0.45), mat_idx=3)
        for ti in range(4):
            tx = s * 3.4 + (ti - 1.5) * 0.14
            add_tube(bm, uv, (tx, 8.5, 4.75), (tx + s * 0.22, 9.15, 5.25), 0.065, 0.065, seg=10, mat_idx=3)

    # ==========================================================================
    # 4. INTEGRATED TWIN 4-CELL AFT STEALTH YJ-83 MISSILE BAYS (TALL FWD, SLOPED DOWN AFT — ref1..ref3!)
    # ==========================================================================
    missile_doors = []
    for side, s in (("L", -1), ("R", 1)):
        # Continuous lofted stealth sponson seamlessly seated onto the aft deck (Z_base=3.75..4.55 -> ZERO floating gap!)
        # Tall at forward launch face (Y = -4.8, Z_top = 8.15) sloping cleanly down aft to transom (Y = -16.8, Z_top = 5.45)!
        bay_st = [
            (-16.8, s * 1.15, s * 5.25, 3.70, 5.35),
            (-11.0, s * 1.05, s * 5.25, 4.05, 6.75),
            ( -4.8, s * 0.95, s * 5.15, 4.45, 8.15),
        ]
        s_rings = []
        for y, x_in, x_out, zb, zt in bay_st:
            # Ordered so outward normals point cleanly out on both port & starboard
            xi, xo = min(x_in, x_out), max(x_in, x_out)
            # Tumblehome inward slope on outer wall & V-trench slope on inner wall
            xi_t = xi + (0.45 if s > 0 else 0.75)
            xo_t = xo - (0.75 if s > 0 else 0.45)
            pts = [(xi, y, zb), (xo, y, zb), (xo_t, y, zt), (xi_t, y, zt)]
            s_rings.append([bm.verts.new(p) for p in pts])
        for ri in range(len(s_rings) - 1):
            r0, r1 = s_rings[ri], s_rings[ri + 1]
            for k in range(4):
                kn = (k + 1) % 4
                f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
                f.smooth = False
                f.material_index = 0
                for loop in f.loops:
                    loop[uv].uv = ship_uv(loop.vert.co)
        # Rear face with recessed dark back-blast vent louver (flush on rear face!)
        bm.faces.new(s_rings[0]).material_index = 0
        # Forward launch opening face: dark recessed scorched 4-cell chamber!
        bm.faces.new(list(reversed(s_rings[-1]))).material_index = 4

        bx = s * 3.05
        # 3 internal cell divider ribs inside forward scorched bay face (4 cells per side = 8 YJ-83s!)
        for cx_off in (-0.76, 0.0, 0.76):
            append_box(bm, uv, (bx + cx_off, -4.95, 6.30), (0.09, 0.45, 2.80), mat_idx=3)
        # Flush rear back-blast vent louver on aft bay bulkhead
        append_box(bm, uv, (bx, -16.82, 4.55), (2.75, 0.08, 1.15), mat_idx=4)

        # 4 Named YJ-83 Launch Spawn Empties per bay (8 total, pitched +18 deg forward-up!)
        for cell_i, cx_off in enumerate((-1.14, -0.38, 0.38, 1.14), start=1):
            slot_num = cell_i if s < 0 else (cell_i + 4)
            make_empty(f"Missile_Spawn_{slot_num}", parent=root,
                       loc=(bx + cx_off, -6.5, 6.45), rot=(math.radians(18.0), 0.0, 0.0), size=0.35)
        make_empty(f"Backblast_{side}", parent=root, loc=(bx, -17.0, 4.55), rot=(math.radians(-14.0), 0.0, math.pi), size=0.45)

        # Hinged Forward Blast-Door Louver flush over the 4-cell opening (rotates around +X to open upward!)
        bm_d = bmesh.new()
        uv_d = bm_d.loops.layers.uv.new("UVMap")
        append_box(bm_d, uv_d, (0.0, 0.0, -1.45), (3.15, 0.14, 2.90), bevel=0.02, mat_idx=0)
        d_obj = make_obj(f"Missile_Door_{side}", bm_d, [mats["camo"]], parent=root, loc=(bx, -4.75, 8.05))
        missile_doors.append(d_obj)

    # ==========================================================================
    # 5. AFT-RAKED TAPERED STEALTH MAST, RADAR PIVOTS & ANTENNAS (ref1..ref3!)
    # ==========================================================================
    # Tapered faceted stealth mast raked BACKWARD (+Y -> -Y as Z rises, matching ref3!)
    m_st = [
        (6.5, 3.6, 1.05, 1.35),
        (9.2, 2.8, 0.78, 0.98),
        (11.6, 2.1, 0.52, 0.62),
    ]
    m_rings = []
    for zm, ym, hx, hy in m_st:
        m_rings.append([bm.verts.new(p) for p in [(-hx, ym - hy, zm), (hx, ym - hy, zm), (hx, ym + hy, zm), (-hx, ym + hy, zm)]])
    for ri in range(len(m_rings) - 1):
        r0, r1 = m_rings[ri], m_rings[ri + 1]
        for k in range(4):
            kn = (k + 1) % 4
            f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
            f.smooth = False
            f.material_index = 0
            for loop in f.loops:
                loop[uv].uv = ship_uv(loop.vert.co)
    bm.faces.new(m_rings[-1]).material_index = 0
    append_box(bm, uv, (0.0, 2.2, 11.4), (2.4, 0.90, 0.20), mat_idx=0)  # radar platform
    add_tube(bm, uv, (0.0, 2.0, 11.5), (0.0, 1.7, 14.8), 0.12, 0.035, seg=10, mat_idx=0)  # top pole mast
    for s in (-1, 1):
        add_tube(bm, uv, (s * 4.3, -6.5, 7.6), (s * 4.3, -6.5, 11.8), 0.032, 0.012, seg=8, mat_idx=3)
        add_tube(bm, uv, (s * 4.2, -14.2, 5.8), (s * 4.2, -14.2, 9.6), 0.028, 0.010, seg=8, mat_idx=3)

    make_obj("Houbei_Hull", bm, hull_mats, parent=root)

    # Rotating Main Search Radar & Navigation Radar Pivots
    rad_main = make_empty("Radar_Main", parent=root, loc=(0.0, 2.35, 12.15), size=0.35)
    bm_rm = bmesh.new()
    uv_rm = bm_rm.loops.layers.uv.new("UVMap")
    add_tube(bm_rm, uv_rm, (0, 0, -0.55), (0, 0, 0.0), 0.22, 0.18, seg=12, mat_idx=0)
    add_sphere(bm_rm, uv_rm, (0, 0, 0.25), 0.85, 0.65, 0.58, seg=16, rings=10, mat_idx=1)  # Type 362 / SR-60 radome
    make_obj("Radar_Main_Mesh", bm_rm, [mats["camo"], mats["radome"]], parent=rad_main)

    rad_nav = make_empty("Radar_Nav", parent=root, loc=(0.0, 3.25, 10.65), size=0.28)
    bm_rn = bmesh.new()
    uv_rn = bm_rn.loops.layers.uv.new("UVMap")
    append_box(bm_rn, uv_rn, (0, 0, 0), (1.75, 0.22, 0.18), bevel=0.02, mat_idx=0)
    make_obj("Radar_Nav_Mesh", bm_rn, [mats["radome"]], parent=rad_nav)

    # ==========================================================================
    # 6. FORWARD H/PJ-13 (AK-630) 30mm STEALTH ROTARY GUN TURRET (Turret_Train / Turret_Elev!)
    # ==========================================================================
    t_train = make_empty("Turret_Train", parent=root, loc=(0.0, 12.8, 3.85), size=0.35)
    bm_tt = bmesh.new()
    uv_tt = bm_tt.loops.layers.uv.new("UVMap")
    # Faceted stealth cupola turret (ref1..ref3!)
    append_box(bm_tt, uv_tt, (0.0, 0.0, 0.65), (1.75, 2.10, 1.25), bevel=0.28, mat_idx=0)
    make_obj("Turret_30mm_Cupola", bm_tt, [mats["camo"]], parent=t_train)

    t_elev = make_empty("Turret_Elev", parent=t_train, loc=(0.0, 0.95, 0.72), size=0.25)
    bm_te = bmesh.new()
    uv_te = bm_te.loops.layers.uv.new("UVMap")
    add_tube(bm_te, uv_te, (0.0, 0.0, 0.0), (0.0, 1.95, 0.0), 0.11, 0.085, seg=12, mat_idx=0)  # 6-barrel jacket
    make_obj("Turret_30mm_Barrel", bm_te, [mats["dark_metal"]], parent=t_elev)
    make_empty("Muzzle_30mm", parent=t_elev, loc=(0.0, 2.02, 0.0), size=0.18)

    # ==========================================================================
    # 7. TWO LITTLE BRIDGE CREW PLACEHOLDERS INSIDE BRIDGE CABIN!
    # ==========================================================================
    build_bridge_crew("Bridge_Crew_1", mats, parent=root, loc=(-1.35, 6.25, 4.78))
    build_bridge_crew("Bridge_Crew_2", mats, parent=root, loc=( 1.35, 6.25, 4.78))

    # ==========================================================================
    # 8. LOW-POLY FAR LOD (Houbei_Far ~60 tris)
    # ==========================================================================
    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    append_box(bm_f, uv_f, (0.0, 0.0, 2.6), (11.5, 40.0, 3.8), mat_idx=0)
    append_box(bm_f, uv_f, (0.0, 5.2, 5.6), (7.2, 5.0, 2.0), mat_idx=0)
    append_box(bm_f, uv_f, (0.0, -10.8, 6.0), (9.8, 11.2, 3.2), mat_idx=0)
    append_box(bm_f, uv_f, (0.0, 2.4, 9.8), (1.4, 1.6, 6.2), mat_idx=0)
    make_obj("Houbei_Far", bm_f, [mats["camo"]], parent=root)

    return root, missile_doors


# ==============================================================================
# EXPORT & 4 STUDIO VERIFICATION RENDERS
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
    bg.inputs["Strength"].default_value = 0.90

    def add_area(name, loc, target, energy, sx, sy, color=(1, 1, 1)):
        ld = bpy.data.lights.new(name, type="AREA")
        ld.energy, ld.shape, ld.size, ld.size_y, ld.color = energy, "RECTANGLE", sx, sy, color
        lo = bpy.data.objects.new(name, ld)
        lo.location = loc
        lo.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        sc.collection.objects.link(lo)

    add_area("KeyLight",  (45.0, 38.0, 55.0), (0.0, 0.0, 4.0), 180000, 26.0, 18.0, (1.0, 0.98, 0.94))
    add_area("FillLight", (-45.0, 25.0, 22.0), (0.0, 0.0, 4.0), 75000, 30.0, 20.0, (0.82, 0.90, 1.0))
    add_area("RimLight",  (-28.0, -50.0, 36.0), (0.0, 0.0, 4.0), 110000, 25.0, 16.0, (0.95, 0.98, 1.0))

    cam_d = bpy.data.cameras.new("StudioCam")
    cam_d.clip_start, cam_d.clip_end = 0.2, 1000.0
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
    root, missile_doors = build_houbei()
    export_gltf(root, os.path.join(OUT_DIR, "houbei.gltf"))

    for o in root.children_recursive:
        if o.name.endswith("_Far"):
            o.hide_render = True

    sc, cam = setup_studio_eevee()

    def render(fn):
        sc.render.filepath = os.path.join(PREVIEW_DIR, fn)
        bpy.ops.render.render(write_still=True)

    # 1. Port-Bow 3/4 View (wave-piercing catamaran hulls, 7-window bridge + crew, 30mm turret, dazzle camo!)
    aim_cam(cam, (-34.0, 38.0, 14.0), (0.0, 1.0, 4.2), lens=44.0)
    render("houbei_1_port_bow_34.png")

    # 2. Starboard-Stern 3/4 View (4 stern waterjets, twin aft stealth YJ-83 bays, V-trench, backblast vents!)
    aim_cam(cam, (32.0, -38.0, 15.0), (0.0, -4.0, 4.8), lens=44.0)
    render("houbei_2_stbd_stern_34.png")

    # 3. Port Broadside Profile + Open Missile Doors & Live YJ-83 Salvo Launch (matching ref2_houdong_launch.png!)
    for d in missile_doors:
        d.rotation_euler = (math.radians(-105.0), 0.0, 0.0)
    for slot_id, fwd_dist in ((1, 8.5), (5, 13.5)):
        before = set(bpy.data.objects)
        bpy.ops.import_scene.gltf(filepath=os.path.join(ROOT, "assets", "weapons", "yj83", "yj83.gltf"))
        added = [o for o in bpy.data.objects if o not in before]
        for o in added:
            if o.name.endswith("_Far"):
                o.hide_render = True
        mr = next(o for o in added if o.parent is None)
        sl = next(o for o in root.children_recursive if o.name == f"Missile_Spawn_{slot_id}")
        mr.parent = sl
        mr.location = (0.0, fwd_dist, 0.0)

    aim_cam(cam, (-54.0, 2.0, 7.0), (0.0, 1.0, 5.2), lens=46.0)
    render("houbei_3_launch_profile.png")

    # 4. Bridge Cabin Close-Up showing 7-Window Faceted Bridge & Two Bridge Crew Placeholders!
    aim_cam(cam, (-6.2, 16.5, 7.2), (0.0, 6.2, 5.8), lens=50.0)
    render("houbei_4_bridge_crew.png")

    print("ALL 4 HOUBEI MISSILE BOAT STUDIO PREVIEWS RENDERED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
