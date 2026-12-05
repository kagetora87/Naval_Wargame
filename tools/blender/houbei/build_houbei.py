r"""PLAN Type 022 Houbei Wave-Piercing Catamaran Stealth Missile Boat — Ground-Up AAA Blender 5.2 Rebuild.

Built for Naval Wargame to exact 1:1 blueprint fidelity (ref1..ref3).
Outputs:
  - assets/ships/houbei/houbei.gltf  (LOD0 + Houbei_Far, waterline Z=0.0, continuous fused stealth catamaran hull + integrated aft YJ-83 V-trough missile bays with 8 quad scorched canister muzzles + Missile_Door_L/R + Missile_Spawn_1..8 + Backblast_L/R, faceted 7-pane wrap-around stealth bridge + Bridge_Crew_1/2, polygonal H/PJ-13 30mm rotary stealth turret, raked stealth mast + elliptical search radar + nav radar + EO/IR director, 4 shrouded stern waterjets, full deck guardrails/windlass/liferafts/louvers)
  - 5 studio verification renders in artifact folder (houbei_1..5.png)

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
# PURE-NUMPY 2048x1024 PLAN 4-TONE OCEAN DAZZLE CAMO & NON-SKID DECK PBR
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


def normal_from_height(hgt, strength=2.2):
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
    """Generate authentic 1024x2048 4-tone PLAN Ocean Dazzle Camouflage PBR + Dark Non-Skid Deck PBR."""
    H, W = 1024, 2048
    # Bold, interlocking 4-tone PLAN Ocean-Dazzle Camouflage (ZERO chalky white, ZERO tiny black pebbles! ref1 & ref2!)
    f_a = smooth_noise(H, W, 220, 260, 921)
    f_b = smooth_noise(H, W, 190, 230, 922)
    n_mac = smooth_noise(H, W, 64, 64, 905)
    n_med = smooth_noise(H, W, 20, 20, 906)
    n_fin = smooth_noise(H, W, 5, 5, 907)

    alb = np.zeros((H, W, 3), dtype=np.float32)
    # 1. Base: Medium Cool Naval Grey (#6F7C86)
    alb[:] = (0.43, 0.48, 0.52)
    # 2. Rich Saturated PLAN Cobalt / Ocean Blue (#0A3A8E) — bold sweeping bands!
    m_blue = (f_a > 0.48)
    alb[m_blue] = (0.04, 0.23, 0.56)
    # 3. Weathered Off-White / Sea-Foam Grey (#C2C8CC — NEVER chalky pure white!)
    m_white = (f_b > 0.56) & (~m_blue)
    alb[m_white] = (0.75, 0.78, 0.80)
    # 4. Bold Interlocking Deep Charcoal-Black Bands (#101418 — broad cohesive bands, ZERO pebble dots!)
    m_blk = (f_a < 0.34) & (f_b < 0.48)
    alb[m_blk] = (0.06, 0.08, 0.10)

    # Welded aluminum plate seams, waterline grime & subtle PBR weathering
    yy_v = np.linspace(1.0, 0.0, H, dtype=np.float32)[:, None]
    salt_grime = np.clip((0.20 - yy_v) / 0.20, 0.0, 1.0) * (0.45 + 0.55 * n_med)
    alb = alb * (1.0 - salt_grime[:, :, None] * 0.22) + np.array([0.28, 0.31, 0.33], dtype=np.float32) * (salt_grime[:, :, None] * 0.14)
    alb = np.clip(alb + (n_mac[:, :, None] - 0.5) * 0.045 + (n_med[:, :, None] - 0.5) * 0.024, 0.02, 0.90)

    hgt = (n_fin - 0.5) * 0.045 + (n_med - 0.5) * 0.025
    ao = np.ones((H, W), dtype=np.float32)
    for p in range(128, H, 128):
        hgt[p - 2:p + 2, :] -= 0.38
        ao[p - 3:p + 3, :] *= 0.80
        alb[p - 1:p + 1, :] *= 0.86
    for p in range(256, W, 256):
        hgt[:, p - 2:p + 2] -= 0.34
        ao[:, p - 3:p + 3] *= 0.82
        alb[:, p - 1:p + 1] *= 0.88

    # Authentic matte-to-satin marine aluminum paint (roughness 0.56..0.82, low metallic 0.08)
    rough = np.clip(0.66 + (n_mac - 0.5) * 0.18 + (n_med - 0.5) * 0.08 + salt_grime * 0.12, 0.48, 0.90)
    metal = np.full((H, W), 0.08, dtype=np.float32)

    p_alb = os.path.join(TEX_DIR, "houbei_camo_albedo.png")
    p_nrm = os.path.join(TEX_DIR, "houbei_camo_normal.png")
    p_orm = os.path.join(TEX_DIR, "houbei_camo_orm.png")
    save_png(alb, p_alb, True)
    save_png(normal_from_height(hgt, 2.8), p_nrm, False)
    save_png(np.dstack([ao, rough, metal]), p_orm, False)

    # 2. Dark Non-Skid Naval Walking Deck PBR (H 82 31 Dark Grey in ref3!)
    D = 512
    nd1 = smooth_noise(D, D, 48, 48, 910)
    nd2 = smooth_noise(D, D, 6, 6, 911)
    d_alb = np.ones((D, D, 3), dtype=np.float32)
    d_base = 0.23 + (nd1 - 0.5) * 0.045 + (nd2 - 0.5) * 0.025
    d_alb[:, :, 0] = d_base * 0.96
    d_alb[:, :, 1] = d_base * 1.00
    d_alb[:, :, 2] = d_base * 1.05
    d_rgh = np.clip(0.84 + (nd1 - 0.5) * 0.12, 0.70, 0.96)
    d_met = np.full((D, D), 0.06, dtype=np.float32)
    p_d_alb = os.path.join(TEX_DIR, "houbei_deck_albedo.png")
    p_d_nrm = os.path.join(TEX_DIR, "houbei_deck_normal.png")
    p_d_orm = os.path.join(TEX_DIR, "houbei_deck_orm.png")
    save_png(d_alb, p_d_alb, True)
    save_png(normal_from_height((nd2 - 0.5) * 0.25, 2.5), p_d_nrm, False)
    save_png(np.dstack([np.ones((D, D), np.float32) * 0.92, d_rgh, d_met]), p_d_orm, False)

    return {"camo": (p_alb, p_nrm, p_orm), "deck": (p_d_alb, p_d_nrm, p_d_orm)}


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
    nmap.inputs["Strength"].default_value = 0.90
    nt.links.new(t_nrm.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def make_solid_mat(name, rgba, metallic=0.10, roughness=0.58, alpha=1.0, spec=0.5):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (rgba[0], rgba[1], rgba[2], 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Specular IOR Level"].default_value = spec
    bsdf.inputs["Alpha"].default_value = alpha
    return m


def ship_uv(co, is_deck=False):
    if is_deck:
        return (co.x * 0.15 + 0.5, co.y * 0.15 + 0.5)
    # Seamless continuous side-projected world UV across hull, bridge cheeks, mast & fused aft missile bays!
    return ((co.y + 21.5) / 43.0, (co.z + 1.6) / 14.0)


def append_box(bm, uv, center, size, rot_euler=(0, 0, 0), bevel=0.0, mat_idx=0, is_deck=False):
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
            loop[uv].uv = ship_uv(loop.vert.co, is_deck=is_deck)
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


def add_sphere(bm, uv, center, rx, ry=None, rz=None, seg=14, rings=10, mat_idx=0):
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


def add_railing_run(bm, uv, pts, h=0.95, mat_idx=3):
    """Add authentic marine deck stanchion guardrails + 2 horizontal lifelines along polyline pts."""
    for i in range(len(pts)):
        p = Vector(pts[i])
        add_tube(bm, uv, p, p + Vector((0, 0, h)), 0.022, 0.020, seg=6, mat_idx=mat_idx)
        if i < len(pts) - 1:
            p2 = Vector(pts[i + 1])
            dist = (p2 - p).length
            n_mid = max(0, int(dist / 2.2) - 1)
            for m in range(1, n_mid + 1):
                pm = p.lerp(p2, m / (n_mid + 1))
                add_tube(bm, uv, pm, pm + Vector((0, 0, h)), 0.020, 0.018, seg=6, mat_idx=mat_idx)
            for zh in (h * 0.52, h):
                add_tube(bm, uv, p + Vector((0, 0, zh)), p2 + Vector((0, 0, zh)), 0.018, 0.018, seg=6, mat_idx=mat_idx)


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


def build_bridge_officer(name, mats, parent, loc):
    """Contoured bridge officer silhouette subtly visible behind dark-tinted marine bridge glass."""
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    for s in (-1, 1):
        add_tube(bm, uv, (s * 0.11, 0.0, 0.0), (s * 0.11, 0.0, 0.85), 0.068, 0.074, seg=10, mat_idx=0)
    add_tube(bm, uv, (0.0, 0.0, 0.82), (0.0, 0.0, 1.38), 0.155, 0.195, seg=14, mat_idx=0)
    add_sphere(bm, uv, (0.0, 0.0, 1.32), 0.21, 0.125, 0.115, seg=14, rings=10, mat_idx=0)
    add_tube(bm, uv, (0.0, 0.0, 1.38), (0.0, 0.0, 1.48), 0.052, 0.048, seg=12, mat_idx=1)
    add_sphere(bm, uv, (0.0, 0.0, 1.58), 0.095, 0.110, 0.118, seg=14, rings=10, mat_idx=1)
    add_sphere(bm, uv, (0.0, 0.0, 1.66), 0.112, 0.122, 0.052, seg=14, rings=8, mat_idx=2)
    append_box(bm, uv, (0.0, 0.11, 1.63), (0.14, 0.10, 0.016), mat_idx=3)
    return make_obj(name, bm, [mats["crew_blue"], mats["crew_skin"], mats["white_cap"], mats["dark_metal"]], parent=parent, loc=loc)


# ==============================================================================
# MAIN AAA TYPE 022 HOUBEI BUILDER
# ==============================================================================
def build_houbei():
    tex = generate_textures()

    mats = {
        "camo": make_pbr_mat("Houbei_DazzleCamo", *tex["camo"]),
        "deck": make_pbr_mat("Houbei_NonSkidDeck", *tex["deck"]),
        "antifoul": make_solid_mat("Houbei_AntifoulBlack", (0.06, 0.07, 0.08), metallic=0.08, roughness=0.68),
        "dark_metal": make_solid_mat("Houbei_DarkMetal", (0.12, 0.13, 0.15), metallic=0.62, roughness=0.46),
        "scorch": make_solid_mat("Houbei_ScorchedCell", (0.025, 0.025, 0.03), metallic=0.12, roughness=0.94),
        "glass": make_solid_mat("Houbei_BridgeGlass", (0.02, 0.05, 0.07), metallic=0.18, roughness=0.03, alpha=0.58, spec=0.98),
        "radome": make_solid_mat("Houbei_RadomeWhite", (0.84, 0.85, 0.86), metallic=0.04, roughness=0.42),
        "red_safety": make_solid_mat("Houbei_SafetyRed", (0.78, 0.12, 0.10), metallic=0.05, roughness=0.46),
        "crew_blue": make_solid_mat("PLAN_OfficerBlue", (0.12, 0.24, 0.42), metallic=0.02, roughness=0.80),
        "crew_skin": make_solid_mat("PLAN_OfficerSkin", (0.74, 0.56, 0.44), metallic=0.0, roughness=0.62),
        "white_cap": make_solid_mat("PLAN_WhiteCap", (0.94, 0.94, 0.92), metallic=0.02, roughness=0.50),
    }

    # Material slots: 0=camo, 1=antifoul, 2=deck, 3=dark_metal, 4=scorch, 5=glass, 6=radome, 7=red_safety
    hull_mats = [mats["camo"], mats["antifoul"], mats["deck"], mats["dark_metal"],
                 mats["scorch"], mats["glass"], mats["radome"], mats["red_safety"]]

    root = make_empty("Houbei", size=1.0)
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # ==========================================================================
    # 1. SLEEK KNIFE-EDGE WAVE-PIERCING CATAMARAN DEMIHULLS + 4 SHROUDED WATERJETS (ref3!)
    # ==========================================================================
    for s in (-1, 1):
        cx = s * 4.55
        # Smooth, sharp wave-piercing sponson hulls with matte-black antifouling boot-top!
        demi_st = [
            (-20.9, 1.32, 1.48, -1.15, 1.85),
            (-16.0, 1.44, 1.56, -1.45, 1.90),
            ( -6.0, 1.46, 1.56, -1.50, 1.90),
            (  5.0, 1.24, 1.34, -1.48, 1.75),
            ( 12.0, 0.78, 0.84, -1.40, 1.40),
            ( 16.5, 0.34, 0.30, -1.20, 0.80),
            ( 18.8, 0.10, 0.08, -0.85, 0.30),
            ( 19.6, 0.02, 0.02, -0.45, 0.05),  # razor-sharp wave-piercing bow!
        ]
        d_rings = []
        for y, hw_w, hw_t, zk, zt in demi_st:
            pts = [
                (cx - hw_t, y, zt),
                (cx - hw_w, y, 0.25),   # waterline boot-top!
                (cx - hw_w * 0.92, y, -0.35),
                (cx - hw_w * 0.65, y, zk * 0.85),
                (cx, y, zk),
                (cx + hw_w * 0.65, y, zk * 0.85),
                (cx + hw_w * 0.92, y, -0.35),
                (cx + hw_w, y, 0.25),
                (cx + hw_t, y, zt),
            ]
            d_rings.append([bm.verts.new(p) for p in pts])
        for ri in range(len(d_rings) - 1):
            r0, r1 = d_rings[ri], d_rings[ri + 1]
            for k in range(8):
                f = bm.faces.new((r0[k], r0[k + 1], r1[k + 1], r1[k]))
                f.smooth = True
                f.material_index = 0 if k in (0, 7) else 1
                for loop in f.loops:
                    loop[uv].uv = ship_uv(loop.vert.co)
            bm.faces.new((r0[0], r1[0], r1[8], r0[8])).material_index = 0
        bm.faces.new(d_rings[0]).material_index = 1
        bm.faces.new(list(reversed(d_rings[-1]))).material_index = 1

        # Shrouded Stern Waterjet Ducts & Reversing Steering Buckets (2 per demihull = 4 total, ref3 rear view!)
        append_box(bm, uv, (cx, -20.85, 0.72), (2.75, 0.65, 1.35), bevel=0.06, mat_idx=0)  # stern transom shroud
        for wx in (-0.58, 0.58):
            add_tube(bm, uv, (cx + wx, -20.65, -0.28), (cx + wx, -21.25, -0.28), 0.36, 0.28, seg=16, mat_idx=3)
            add_tube(bm, uv, (cx + wx, -21.25, -0.28), (cx + wx, -21.62, -0.28), 0.26, 0.22, seg=14, mat_idx=3)
            # Reversing steering bucket hood over each waterjet
            append_box(bm, uv, (cx + wx, -21.42, 0.04), (0.48, 0.42, 0.14), (math.radians(-18), 0, 0), bevel=0.02, mat_idx=3)
            make_empty(f"Waterjet_{'R' if s > 0 else 'L'}_{1 if wx < 0 else 2}", parent=root, loc=(cx + wx, -21.65, -0.28), size=0.3)

    # ==========================================================================
    # 2. SINGLE CONTINUOUS FACETED STEALTH HULL + FUSED AFT V-TROUGH MISSILE HOUSINGS (ref1..ref3!)
    # ==========================================================================
    # Look at ref3! The outer tumblehome hull walls rise SEAMLESSLY from waterline sheer up into the
    # aft missile bay tops (Y = -17.2 .. -4.6 m), with a carved V-trough valley down the center!
    # Forward of Y = -4.6 m, the deck steps down cleanly to the midships waist & sharp knife-edge bow (Y = +21.3 m)!
    # A. Main Forward & Midships Stealth Hull with SHARPLY RAKED 45-DEG OVERHANGING KNIFE BOW & U-CUTOUT STERN (ref1..ref3!)
    # Central bridge-deck terminates at Y = -18.0 m while twin outer stern sponsons extend aft to Y = -20.9 m (wide U-cutout!)
    hull_st = [
        (-18.0, 6.02, 5.26, 1.65, 3.40, 0.00, 0.00),   # U-cutout stern bridge-deck transom!
        (-11.0, 6.10, 5.35, 1.65, 4.15, 0.00, 0.00),   # Mid-aft full beam (12.2 m)
        ( -4.6, 6.10, 5.25, 1.65, 4.65, 0.00, 0.00),   # Forward face of missile bays
        (  5.5, 5.80, 4.85, 1.68, 4.65, 0.00, 0.00),   # Bridge shoulder
        ( 11.5, 4.75, 3.95, 1.68, 4.05, 0.25, 0.00),   # Foredeck gun zone
        ( 15.8, 2.65, 2.25, 1.50, 3.72, 0.55, 0.60),   # Raked bow start
        ( 18.6, 0.95, 0.78, 1.85, 3.65, 0.35, 1.35),   # Steep 45-deg forward-overhanging knife prow!
        ( 19.6, 0.06, 0.04, 2.95, 3.62, 0.05, 1.75),   # Razor-sharp overhanging bow tip (deck reaches Y = +21.35 m!)
    ]
    h_rings = []
    for y, hwb, hwd, zt, zd, kdrop, y_overhang in hull_st:
        y_dk = y + y_overhang
        pts = [
            (-hwd, y_dk, zd), (-hwb, y, zt + 0.55), (-hwb * 0.76, y, zt),
            ( 0.0, y, zt - kdrop),  # Sculpted under-arch tunnel + overhanging center bow keel!
            ( hwb * 0.76, y, zt), ( hwb, y, zt + 0.55), ( hwd, y_dk, zd),
        ]
        h_rings.append([bm.verts.new(p) for p in pts])
    for ri in range(len(h_rings) - 1):
        r0, r1 = h_rings[ri], h_rings[ri + 1]
        for k in range(6):
            f = bm.faces.new((r0[k], r0[k + 1], r1[k + 1], r1[k]))
            f.smooth = False
            f.material_index = 0
            for loop in f.loops:
                loop[uv].uv = ship_uv(loop.vert.co)
        fd = bm.faces.new((r0[0], r1[0], r1[6], r0[6]))
        fd.smooth = False
        fd.material_index = 2
        for loop in fd.loops:
            loop[uv].uv = ship_uv(loop.vert.co, is_deck=True)
    bm.faces.new(h_rings[0]).material_index = 0
    bm.faces.new(list(reversed(h_rings[-1]))).material_index = 0

    # Twin Outer Stern Quarterdeck Sponsons framing the signature U-shaped stern cutout (Y = -20.8 .. -17.8 m, ref3!)
    for s in (-1, 1):
        append_box(bm, uv, (s * 4.55, -19.35, 2.42), (2.75, 2.95, 1.58), bevel=0.04, mat_idx=0)
        append_box(bm, uv, (s * 4.55, -19.35, 3.22), (2.68, 2.90, 0.06), mat_idx=2, is_deck=True)

    # B. SEAMLESSLY FUSED AFT STEALTH MISSILE HOUSINGS WITH CARVED V-TROUGH VALLEY (Y = -17.4 .. -4.6 m, ref1..ref3!)
    # Outer tumblehome wall continues the EXACT slope of the main hull sides (x=5.30 at z=3.45 -> x=4.15 at z=7.95!)
    # Center V-trough valley drops to the dark non-skid deck at x=0, sloping up to the inner walls of both bays!
    bay_y_st = [
        (-17.4, 5.30, 4.65, 3.45, 5.35, 1.35, 0.35),  # Aft transom end of missile bays
        (-11.0, 5.35, 4.40, 4.15, 6.75, 1.15, 0.40),  # Mid-bay
        ( -4.6, 5.25, 4.15, 4.65, 8.05, 0.95, 0.45),  # Tall forward launch face!
    ]
    missile_doors = []
    for side, s in (("L", -1), ("R", 1)):
        s_rings = []
        for y, x_hull, x_top_out, zb, zt, x_top_in, x_val in bay_y_st:
            # 4-point cross-section fused right onto hull gunwale (x_hull, zb) and V-valley floor (x_val, zb)!
            p_out_b = (s * x_hull, y, zb - 0.05)
            p_out_t = (s * x_top_out, y, zt)
            p_in_t  = (s * x_top_in, y, zt - 0.15)
            p_in_b  = (s * x_val, y, zb - 0.05)
            pts = [p_in_b, p_out_b, p_out_t, p_in_t] if s > 0 else [p_out_b, p_in_b, p_in_t, p_out_t]
            s_rings.append([bm.verts.new(p) for p in pts])
        for ri in range(len(s_rings) - 1):
            r0, r1 = s_rings[ri], s_rings[ri + 1]
            for k in range(4):
                kn = (k + 1) % 4
                f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
                f.smooth = False
                # Roof face (k==2) gets segmented louver detail, outer/inner flanks get seamless dazzle camo!
                f.material_index = 0
                for loop in f.loops:
                    loop[uv].uv = ship_uv(loop.vert.co)
        # Aft bulkhead (camo) — DO NOT cap the front! Build a REAL DEEP HOLLOW 3D MISSILE BAY instead!
        bm.faces.new(s_rings[0]).material_index = 0

        # Real thick-walled front perimeter lip & deep hollow recessed interior chamber (Y = -4.6 -> -13.5 m!)
        r_front = s_rings[-1]  # 4 corner verts of the outer front opening at Y = -4.6
        # Compute 4 inset inner lip verts (inset 0.22 m inward from perimeter) + 4 deep rear chamber verts at Y = -13.5!
        c_front = sum((v.co for v in r_front), Vector()) * 0.25
        v_in_f = [bm.verts.new(v.co.lerp(c_front, 0.12)) for v in r_front]
        v_in_b = [bm.verts.new(Vector((v.co.x, -13.5, v.co.z - 1.55))) for v in v_in_f]
        for k in range(4):
            kn = (k + 1) % 4
            # Front steel lip bevel connecting outer shell to inner bay opening
            fl = bm.faces.new((r_front[k], r_front[kn], v_in_f[kn], v_in_f[k]))
            fl.material_index = 3
            # Deep inward-facing hollow bay walls, floor & ceiling (visible 9 meters deep inside!)
            fw = bm.faces.new((v_in_f[kn], v_in_f[k], v_in_b[k], v_in_b[kn]))
            fw.material_index = 3
        # Deep shadowed rear bay bulkhead at Y = -13.5 m
        bm.faces.new(list(reversed(v_in_b))).material_index = 4

        bx = s * 2.65
        # Flush low-profile segmented roof hatch panels on top of each missile bay (thin 2.5cm flush plates, ref3!)
        for ly in np.linspace(-16.0, -6.0, 6):
            lz = 5.35 + (float(ly) + 17.4) / 12.8 * 2.65
            append_box(bm, uv, (bx, float(ly), lz - 0.06), (2.70, 1.52, 0.03), (math.radians(12), 0, 0), bevel=0.005, mat_idx=2, is_deck=True)

        # Paired Dark Vertical Ventilation/Intake Louver Grilles seated 100% FLUSH on outer tumblehome plane (ZERO clipping!)
        for gy in (-11.6, -10.3):
            append_box(bm, uv, (s * 5.01, gy, 5.15), (0.06, 0.88, 1.15), (0, s * math.radians(20.1), 0), mat_idx=4)
            for gl in range(5):
                append_box(bm, uv, (s * 5.04, gy, 4.72 + gl * 0.21), (0.03, 0.82, 0.045), (0, s * math.radians(20.1), 0), mat_idx=3)

        # 4 REAL FULL-LENGTH HOLLOW INCLINED YJ-83 LAUNCH CANISTERS INSIDE THE OPEN 3D BAY!
        # Transverse steel mounting cradle beams inside the hollow bay
        append_box(bm, uv, (bx, -6.4, 5.10), (2.95, 0.22, 0.18), mat_idx=3)
        append_box(bm, uv, (bx, -9.8, 4.55), (2.95, 0.22, 0.18), mat_idx=3)
        for cell_i, cx_off in enumerate((-1.02, -0.34, 0.34, 1.02), start=1):
            slot_num = cell_i if s < 0 else (cell_i + 4)
            tx = bx + cx_off
            p_m0 = Vector((tx, -11.4, 4.55))   # Deep aft end of canister inside bay
            p_m1 = Vector((tx,  -5.05, 6.95))  # Open forward canister mouth recessed cleanly inside bay opening!
            # Real hollow double-walled launch tube (outer painted steel sleeve + inner blackened scorched bore + front flange!)
            d_t = (p_m1 - p_m0).normalized()
            x_a = Vector((1.0, 0.0, 0.0))
            y_a = d_t.cross(x_a).normalized()
            seg_c = 16
            ro_c, ri_c = 0.27, 0.22
            c_oa = [bm.verts.new(p_m0 + (x_a * math.cos(2 * math.pi * i / seg_c) + y_a * math.sin(2 * math.pi * i / seg_c)) * ro_c) for i in range(seg_c)]
            c_of = [bm.verts.new(p_m1 + (x_a * math.cos(2 * math.pi * i / seg_c) + y_a * math.sin(2 * math.pi * i / seg_c)) * ro_c) for i in range(seg_c)]
            c_ia = [bm.verts.new(p_m0 + (x_a * math.cos(2 * math.pi * i / seg_c) + y_a * math.sin(2 * math.pi * i / seg_c)) * ri_c) for i in range(seg_c)]
            c_if = [bm.verts.new(p_m1 + (x_a * math.cos(2 * math.pi * i / seg_c) + y_a * math.sin(2 * math.pi * i / seg_c)) * ri_c) for i in range(seg_c)]
            for i in range(seg_c):
                j = (i + 1) % seg_c
                fo = bm.faces.new((c_oa[i], c_oa[j], c_of[j], c_of[i]))
                fo.smooth = True
                fo.material_index = 2  # naval grey exterior canister
                fi = bm.faces.new((c_ia[j], c_ia[i], c_if[i], c_if[j]))
                fi.smooth = True
                fi.material_index = 4  # deep blackened scorched interior bore!
                bm.faces.new((c_of[i], c_of[j], c_if[j], c_if[i])).material_index = 3  # crisp steel muzzle rim
            bm.faces.new(c_ia).material_index = 4  # deep dark bore backstop
            make_empty(f"Missile_Spawn_{slot_num}", parent=root,
                       loc=(tx, -6.2, 6.50),
                       rot=(math.radians(21.0), 0.0, s * math.radians(-3.0)), size=0.35)

        # Flush louvered rear back-blast exhaust vent on aft missile bay face
        append_box(bm, uv, (bx, -17.42, 4.45), (2.75, 0.12, 1.25), mat_idx=4)
        for bl in range(4):
            append_box(bm, uv, (bx, -17.48, 4.02 + bl * 0.28), (2.68, 0.06, 0.05), mat_idx=3)
        make_empty(f"Backblast_{side}", parent=root, loc=(bx, -17.65, 4.45), rot=(math.radians(-12.0), 0, math.pi), size=0.45)

        # Hinged Forward Blast-Door Louver flush over the 4-cell opening (Missile_Door_L / Missile_Door_R)
        bm_d = bmesh.new()
        uv_d = bm_d.loops.layers.uv.new("UVMap")
        append_box(bm_d, uv_d, (0.0, 0.0, -1.55), (3.15, 0.14, 3.10), bevel=0.02, mat_idx=0)
        d_obj = make_obj(f"Missile_Door_{side}", bm_d, [mats["camo"]], parent=root, loc=(bx, -4.55, 7.92))
        missile_doors.append(d_obj)

    # ==========================================================================
    # 3. LOW-PROFILE INTEGRATED FACETED STEALTH BRIDGE (OPEN 7-PANE WRAP-AROUND GLASS + OFFICERS, ref1..ref3!)
    # ==========================================================================
    # Lower sloped bridge coaming (Z = 4.55 .. 5.35) + rear bulkhead + roof + recessed 7-pane tinted glass window band!
    br_low = [
        (2.4, 4.55, 4.30, 4.55, 5.35),
        (5.8, 4.35, 4.10, 4.55, 5.35),
        (7.8, 3.65, 3.35, 4.50, 5.35),
        (8.8, 3.15, 2.85, 4.35, 5.05),
    ]
    brl_rings = []
    for y, xb, xt, zb, zt in br_low:
        brl_rings.append([bm.verts.new(p) for p in [(-xb, y, zb), (xb, y, zb), (xt, y, zt), (-xt, y, zt)]])
    for ri in range(len(brl_rings) - 1):
        r0, r1 = brl_rings[ri], brl_rings[ri + 1]
        for k in range(4):
            kn = (k + 1) % 4
            f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
            f.smooth = False
            f.material_index = 0
            for loop in f.loops:
                loop[uv].uv = ship_uv(loop.vert.co)
    bm.faces.new(brl_rings[0]).material_index = 0
    bm.faces.new(list(reversed(brl_rings[-1]))).material_index = 0

    # Upper bridge roof slab trimmed flush with bridge cheeks (NO overhanging flat slab!)
    append_box(bm, uv, (0.0, 2.55, 5.95), (7.20, 0.35, 1.35), mat_idx=0)
    append_box(bm, uv, (0.0, 4.85, 6.50), (6.50, 4.75, 0.16), bevel=0.04, mat_idx=2, is_deck=True)
    append_box(bm, uv, (0.0, 7.15, 5.42), (5.60, 0.65, 0.55), mat_idx=3)
    for s in (-1, 1):
        # Side stealth bridge cheeks (Y = 2.5..6.1)
        append_box(bm, uv, (s * 3.72, 4.30, 5.95), (0.28, 3.65, 1.32), (0, s * math.radians(-16), 0), mat_idx=0)
        # Watertight cheek glass quad spanning EXACTLY from front corner mullion to side cheek!
        ck_pts = [
            (s * 2.90, 7.75, 5.35), (s * 3.72, 6.10, 5.35),
            (s * 3.45, 6.10, 6.48), (s * 2.90, 7.28, 6.48),
        ]
        fc_g = bm.faces.new([bm.verts.new(p) for p in (ck_pts if s > 0 else list(reversed(ck_pts)))])
        fc_g.material_index = 5
        # Sleek Faceted Stealth 4-Tube Decoy/Chaff Launchers faired into bridge cheeks (ref3!)
        append_box(bm, uv, (s * 3.55, 8.65, 4.65), (0.62, 0.92, 0.56), (math.radians(28), 0, s * math.radians(-20)), bevel=0.05, mat_idx=0)
        for ti in range(4):
            tx = s * 3.55 + (ti - 1.5) * 0.12
            add_tube(bm, uv, (tx, 8.65, 4.82), (tx + s * 0.16, 9.25, 5.28), 0.048, 0.048, seg=8, mat_idx=3)

    # Flush-Framed 5-Pane Forward Raked Dark Reflective Stealth Bridge Glass (+24 deg backward rake, tucked cleanly under roof!)
    append_box(bm, uv, (0.0, 7.52, 5.92), (5.85, 0.05, 1.18), (math.radians(24), 0, 0), mat_idx=5)
    for mx in np.linspace(-2.90, 2.90, 6):
        append_box(bm, uv, (float(mx), 7.54, 5.92), (0.12, 0.12, 1.24), (math.radians(24), 0, 0), mat_idx=0)
    # Upper stealth eyebrow lip over bridge windows
    append_box(bm, uv, (0.0, 7.28, 6.50), (6.50, 0.24, 0.16), bevel=0.02, mat_idx=0)

    # Detailed Gimbaled Fore-Bridge EO/IR Optical Fire-Control Director + Bolted SATCOM Domes (ref3!)
    add_tube(bm, uv, (0.0, 6.25, 6.56), (0.0, 6.25, 6.66), 0.34, 0.30, seg=14, mat_idx=3)  # bolted deck flange
    add_tube(bm, uv, (0.0, 6.25, 6.66), (0.0, 6.25, 7.05), 0.22, 0.18, seg=12, mat_idx=0)  # tapered pedestal
    for s in (-1, 1):
        append_box(bm, uv, (s * 0.22, 6.25, 7.22), (0.08, 0.22, 0.36), bevel=0.015, mat_idx=3)  # gimbal yoke arms
    append_box(bm, uv, (0.0, 6.25, 7.24), (0.34, 0.36, 0.30), bevel=0.04, mat_idx=3)  # faceted EO/IR sensor head
    append_box(bm, uv, (-0.08, 6.44, 7.25), (0.12, 0.04, 0.12), mat_idx=5)  # IR aperture lens
    append_box(bm, uv, ( 0.09, 6.44, 7.25), (0.10, 0.04, 0.10), mat_idx=5)  # daylight/laser lens
    for s in (-1, 1):
        add_tube(bm, uv, (s * 1.65, 4.95, 6.56), (s * 1.65, 4.95, 6.68), 0.38, 0.35, seg=14, mat_idx=3)  # SATCOM base collar
        add_sphere(bm, uv, (s * 1.65, 4.95, 6.72), 0.33, 0.33, 0.27, seg=14, rings=10, mat_idx=6)  # SATCOM radome

    # ==========================================================================
    # 4. DETAILED RAKED STEALTH MAST, CANTILEVERED PLATFORMS, YARDARMS & ANTENNAS (ref1..ref3!)
    # ==========================================================================
    m_st = [
        (6.45, 3.65, 1.05, 1.32),
        (9.20, 2.75, 0.72, 0.92),
        (11.65, 1.95, 0.45, 0.55),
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
    # Cantilevered forward nav-radar platform, aft ESM platform, and cross-yardarms with nav lights/dipoles!
    append_box(bm, uv, (0.0, 3.35, 10.25), (1.45, 1.15, 0.16), bevel=0.02, mat_idx=0)  # fwd nav platform
    append_box(bm, uv, (0.0, 1.85, 11.45), (2.40, 1.05, 0.18), bevel=0.02, mat_idx=0)  # top radar deck
    add_tube(bm, uv, (-2.65, 2.05, 11.35), (2.65, 2.05, 11.35), 0.065, 0.045, seg=10, mat_idx=3)  # yardarm
    add_tube(bm, uv, (0.0, 1.85, 11.55), (0.0, 1.55, 14.85), 0.11, 0.032, seg=10, mat_idx=3)  # tapered top mast
    for s in (-1, 1):
        append_box(bm, uv, (s * 2.55, 2.05, 11.50), (0.14, 0.22, 0.26), mat_idx=3)  # yardarm ESM/nav light pods
    # Tapered HF/UHF whip antennas with ceramic base insulator mounts along waist & aft missile bay ridges (clear of launch path!)
    for ax, ay, az, ah in [(-4.25, -8.5, 7.3, 4.2), (4.25, -8.5, 7.3, 4.2),
                           (-4.45, -13.8, 6.1, 3.8), (4.45, -13.8, 6.1, 3.8),
                           (-4.65, 1.2, 4.65, 3.6), (4.65, 1.2, 4.65, 3.6)]:
        add_tube(bm, uv, (ax, ay, az), (ax, ay, az + 0.35), 0.075, 0.055, seg=8, mat_idx=6)  # insulator base
        add_tube(bm, uv, (ax, ay, az + 0.35), (ax, ay, az + ah), 0.032, 0.010, seg=8, mat_idx=3)  # tapered whip

    # ==========================================================================
    # 5. COMPLETE DECK FITTINGS (GUARDRAILS, WINDLASS, BOLLARDS, LIFERAFTS, HATCHES — ref1 & ref3!)
    # ==========================================================================
    # Stanchion guardrails & lifelines around bow sheer, midships waist, and stern quarterdeck!
    for s in (-1, 1):
        add_railing_run(bm, uv, [(s * 0.25, 20.6, 3.58), (s * 2.00, 16.5, 3.72), (s * 3.85, 11.5, 4.08), (s * 4.75, 6.5, 4.65)], h=0.92, mat_idx=3)
        add_railing_run(bm, uv, [(s * 4.85, 4.8, 4.65), (s * 5.15, -4.4, 4.65)], h=0.95, mat_idx=3)  # waist rails
        add_railing_run(bm, uv, [(s * 5.15, -17.5, 3.45), (s * 5.05, -20.4, 3.25), (s * 1.40, -20.4, 3.25)], h=0.95, mat_idx=3)  # stern rails
        # Deck bollards & fairlead chocks
        for bx_b, by_b, bz_b in ((s * 2.6, 14.8, 3.85), (s * 4.4, 1.8, 4.65), (s * 4.6, -18.8, 3.35)):
            add_tube(bm, uv, (bx_b, by_b, bz_b), (bx_b, by_b, bz_b + 0.34), 0.11, 0.11, seg=8, mat_idx=3)
            add_tube(bm, uv, (bx_b, by_b + 0.32, bz_b), (bx_b, by_b + 0.32, bz_b + 0.34), 0.11, 0.11, seg=8, mat_idx=3)
        # White cylindrical inflatable liferaft canisters + red safety lifebuoy ring on midships waist (ref3 top view!)
        add_tube(bm, uv, (s * 4.25, -1.6, 4.92), (s * 4.25, -0.5, 4.92), 0.28, 0.28, seg=14, mat_idx=6)
        add_tube(bm, uv, (s * 4.25, -3.0, 4.92), (s * 4.25, -1.9, 4.92), 0.28, 0.28, seg=14, mat_idx=6)
        append_box(bm, uv, (s * 3.8, 1.8, 4.72), (0.85, 0.85, 0.14), bevel=0.02, mat_idx=3)  # watertight deck hatch
    # Bow anchor windlass, deck hawsepipe & bow jackstaff (ref3!)
    append_box(bm, uv, (0.0, 17.6, 3.92), (1.15, 0.95, 0.52), bevel=0.04, mat_idx=3)
    add_tube(bm, uv, (-0.75, 17.6, 4.02), (0.75, 17.6, 4.02), 0.22, 0.22, seg=12, mat_idx=3)
    add_tube(bm, uv, (0.0, 20.9, 3.55), (0.0, 20.9, 5.55), 0.035, 0.018, seg=8, mat_idx=3)  # bow jackstaff
    # Red life ring mounted on foredeck port rail (visible in ref3 top view!)
    add_tube(bm, uv, (-1.85, 15.8, 4.18), (-1.70, 15.8, 4.18), 0.26, 0.26, seg=14, mat_idx=7)

    make_obj("Houbei_Hull", bm, hull_mats, parent=root)

    # ==========================================================================
    # 6. ROTATING ELLIPTICAL SEARCH RADAR & SLOTTED NAV RADAR BAR (ref3!)
    # ==========================================================================
    rad_main = make_empty("Radar_Main", parent=root, loc=(0.0, 1.90, 12.05), size=0.35)
    bm_rm = bmesh.new()
    uv_rm = bm_rm.loops.layers.uv.new("UVMap")
    add_tube(bm_rm, uv_rm, (0, 0, -0.50), (0, 0, 0.05), 0.20, 0.16, seg=12, mat_idx=0)
    # Elliptical open lattice search radar dish (Type 362 / SR-60 style, ref3!)
    for rx_rib in np.linspace(-1.15, 1.15, 9):
        h_r = 0.42 * math.sqrt(max(0.05, 1.0 - (float(rx_rib) / 1.25) ** 2))
        add_tube(bm_rm, uv_rm, (float(rx_rib), 0.0, 0.40 - h_r), (float(rx_rib), 0.0, 0.40 + h_r), 0.028, 0.028, seg=6, mat_idx=1)
    for rz_rib in (0.14, 0.40, 0.66):
        w_r = 1.22 * math.sqrt(max(0.10, 1.0 - ((rz_rib - 0.40) / 0.46) ** 2))
        add_tube(bm_rm, uv_rm, (-w_r, 0.0, rz_rib), (w_r, 0.0, rz_rib), 0.030, 0.030, seg=6, mat_idx=1)
    add_tube(bm_rm, uv_rm, (0.0, 0.0, 0.40), (0.0, 0.55, 0.42), 0.035, 0.065, seg=10, mat_idx=1)  # feed horn
    make_obj("Radar_Main_Mesh", bm_rm, [mats["dark_metal"], mats["radome"]], parent=rad_main)

    rad_nav = make_empty("Radar_Nav", parent=root, loc=(0.0, 3.45, 10.55), size=0.28)
    bm_rn = bmesh.new()
    uv_rn = bm_rn.loops.layers.uv.new("UVMap")
    add_tube(bm_rn, uv_rn, (0, 0, -0.22), (0, 0, 0.0), 0.14, 0.12, seg=10, mat_idx=0)
    append_box(bm_rn, uv_rn, (0, 0, 0.08), (1.85, 0.20, 0.16), bevel=0.03, mat_idx=1)
    make_obj("Radar_Nav_Mesh", bm_rn, [mats["dark_metal"], mats["radome"]], parent=rad_nav)

    # ==========================================================================
    # 7. POLYGONAL H/PJ-13 (AK-630M STEALTH) 30mm ROTARY GUN TURRET (ref1 & ref3!)
    # ==========================================================================
    t_train = make_empty("Turret_Train", parent=root, loc=(0.0, 13.0, 3.92), size=0.35)
    bm_tt = bmesh.new()
    uv_tt = bm_tt.loops.layers.uv.new("UVMap")
    # Faceted octagonal stealth cupola (tapered inward toward roof, sloped forward glacis!)
    c_bot = [bm_tt.verts.new((math.cos(2 * math.pi * i / 8 + math.pi / 8) * 1.12, math.sin(2 * math.pi * i / 8 + math.pi / 8) * 1.25, 0.0)) for i in range(8)]
    c_mid = [bm_tt.verts.new((math.cos(2 * math.pi * i / 8 + math.pi / 8) * 1.18, math.sin(2 * math.pi * i / 8 + math.pi / 8) * 1.30, 0.55)) for i in range(8)]
    c_top = [bm_tt.verts.new((math.cos(2 * math.pi * i / 8 + math.pi / 8) * 0.72, math.sin(2 * math.pi * i / 8 + math.pi / 8) * 0.80 - 0.12, 1.32)) for i in range(8)]
    for r0, r1 in ((c_bot, c_mid), (c_mid, c_top)):
        for i in range(8):
            j = (i + 1) % 8
            f = bm_tt.faces.new((r0[i], r0[j], r1[j], r1[i]))
            f.smooth = False
            f.material_index = 0
            for loop in f.loops:
                loop[uv_tt].uv = ship_uv(loop.vert.co + Vector((0, 13.0, 3.92)))
    bm_tt.faces.new(c_top).material_index = 0
    append_box(bm_tt, uv_tt, (0.0, 1.05, 0.72), (0.48, 0.35, 0.44), mat_idx=1)  # recessed gun mantlet
    make_obj("Turret_30mm_Cupola", bm_tt, [mats["camo"], mats["dark_metal"]], parent=t_train)

    t_elev = make_empty("Turret_Elev", parent=t_train, loc=(0.0, 1.12, 0.72), size=0.25)
    bm_te = bmesh.new()
    uv_te = bm_te.loops.layers.uv.new("UVMap")
    # Shrouded cooling jacket + 6-barrel 30mm rotary cluster!
    add_tube(bm_te, uv_te, (0.0, 0.0, 0.0), (0.0, 1.25, 0.0), 0.135, 0.125, seg=14, mat_idx=0)
    for b_i in range(6):
        ba = 2.0 * math.pi * b_i / 6
        add_tube(bm_te, uv_te, (math.cos(ba) * 0.062, 1.20, math.sin(ba) * 0.062),
                 (math.cos(ba) * 0.062, 2.25, math.sin(ba) * 0.062), 0.022, 0.020, seg=6, mat_idx=0)
    add_tube(bm_te, uv_te, (0.0, 1.95, 0.0), (0.0, 2.05, 0.0), 0.095, 0.095, seg=12, mat_idx=0)  # muzzle clamp ring
    make_obj("Turret_30mm_Barrel", bm_te, [mats["dark_metal"]], parent=t_elev)
    make_empty("Muzzle_30mm", parent=t_elev, loc=(0.0, 2.30, 0.0), size=0.18)

    # ==========================================================================
    # 8. TWO CONTOURED BRIDGE OFFICER PLACEHOLDERS (SUBTLY VISIBLE BEHIND DARK GLASS!)
    # ==========================================================================
    build_bridge_officer("Bridge_Crew_1", mats, parent=root, loc=(-1.15, 6.65, 4.82))
    build_bridge_officer("Bridge_Crew_2", mats, parent=root, loc=( 1.15, 6.65, 4.82))

    # ==========================================================================
    # 9. LOW-POLY FAR LOD (Houbei_Far ~60 tris)
    # ==========================================================================
    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    append_box(bm_f, uv_f, (0.0, 0.0, 2.6), (11.5, 40.0, 3.6), mat_idx=0)
    append_box(bm_f, uv_f, (0.0, 5.2, 5.6), (7.2, 5.0, 1.8), mat_idx=0)
    append_box(bm_f, uv_f, (0.0, -10.8, 5.8), (10.2, 12.2, 3.0), mat_idx=0)
    append_box(bm_f, uv_f, (0.0, 2.4, 9.8), (1.4, 1.6, 6.2), mat_idx=0)
    make_obj("Houbei_Far", bm_f, [mats["camo"]], parent=root)

    return root, missile_doors


# ==============================================================================
# EXPORT & 5 STUDIO VERIFICATION RENDERS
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

    # 1. Port-Bow 3/4 View (continuous tumblehome hull, knife prow, 30mm polygonal turret, guardrails, dazzle camo!)
    aim_cam(cam, (-34.0, 38.0, 14.0), (0.0, 1.0, 4.2), lens=44.0)
    render("houbei_1_port_bow_34.png")

    # 2. Starboard-Stern 3/4 View (fused V-trough missile bays, flank louvers, 4 shrouded waterjets, dark non-skid deck!)
    aim_cam(cam, (32.0, -38.0, 15.0), (0.0, -4.0, 4.8), lens=44.0)
    render("houbei_2_stbd_stern_34.png")

    # 3. Port Broadside Profile + Open Blast Doors & Live YJ-83 Salvo Launch (clearing mast cleanly!)
    for d in missile_doors:
        d.rotation_euler = (math.radians(-105.0), 0.0, 0.0)
    for slot_id, fwd_dist in ((1, 8.5), (5, 14.5)):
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

    # 4. Close-Up of Faceted Stealth Bridge, 30mm Polygonal Turret, Decoy Launchers & Open Quad Missile Canisters!
    aim_cam(cam, (-11.5, 17.5, 8.8), (0.0, 4.0, 5.5), lens=48.0)
    render("houbei_4_bridge_crew.png")

    # 5. Top-Down Planform View (matching ref3_houdong_5view.png!)
    cam.data.lens = 45.0
    cam.location = (0.0, 0.0, 62.0)
    cam.rotation_euler = (0.0, 0.0, math.radians(-90.0))
    render("houbei_5_top_planform.png")

    print("ALL 5 AAA HOUBEI MISSILE BOAT STUDIO PREVIEWS RENDERED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
