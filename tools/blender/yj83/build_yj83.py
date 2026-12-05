r"""YJ-83 / YJ-83J (C-802A) Anti-Ship Cruise Missile — 1:1 Procedural Blender 5.2 Generator.

Built for Naval Wargame.
Outputs:
  - assets/weapons/yj83/yj83.gltf  (LOD0 + YJ83_Far, detachable Booster_Solid + Exhaust_Booster, Exhaust_Sustainer)
  - 3 studio verification renders in artifact folder (yj83_1..3.png)

Coordinate convention (export_yup=True, matching nsm.gltf / yj12.gltf):
  Blender: +Y nose forward, +X starboard, +Z up -> Godot: -Z nose forward, +X starboard, +Y up.
Exact 1:1 OSINT dimensions:
  Total Length: 6.86 m (Y = -3.43 .. +3.43 m; Sustainer = 5.38 m, Solid Booster = 1.48 m)
  Diameter: 0.36 m (R = 0.18 m) | Wingspan: 1.18 m (4 cruciform X-wings)

Usage:
  D:\Blender\blender.exe -b --python "D:\Naval Wargame\tools\blender\yj83\build_yj83.py"
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT_DIR = os.path.join(ROOT, "assets", "weapons", "yj83")
TEX_DIR = os.path.join(OUT_DIR, "textures")
PREVIEW_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"
os.makedirs(TEX_DIR, exist_ok=True)
os.makedirs(PREVIEW_DIR, exist_ok=True)


# ==============================================================================
# PURE-NUMPY 2048x1024 PLAN SKY-BLUE YJ-83 PBR GENERATOR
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
    """Generate 1024x2048 longitudinal YJ-83 airframe PBR (u = longitudinal Y in [-3.50..+3.50])."""
    H, W = 1024, 2048
    n_mac = smooth_noise(H, W, 96, 96, 601)
    n_med = smooth_noise(H, W, 24, 24, 602)
    n_fin = smooth_noise(H, W, 6, 6, 603)

    # Signature PLAN Duck-Egg / Pale Sky-Blue Anti-Ship Missile Paint (ref1 & ref2!)
    alb = np.ones((H, W, 3), dtype=np.float32)
    alb[:, :, 0] = 0.44 + (n_mac - 0.5) * 0.045 + (n_med - 0.5) * 0.020
    alb[:, :, 1] = 0.69 + (n_mac - 0.5) * 0.045 + (n_med - 0.5) * 0.020
    alb[:, :, 2] = 0.78 + (n_mac - 0.5) * 0.045 + (n_med - 0.5) * 0.020

    hgt = (n_fin - 0.5) * 0.028 + (n_med - 0.5) * 0.015
    ao = np.ones((H, W), dtype=np.float32)
    rough = np.clip(0.36 + (n_mac - 0.5) * 0.14 + (n_med - 0.5) * 0.06, 0.22, 0.70)
    metal = np.full((H, W), 0.16, dtype=np.float32)

    def y_to_u(y):
        return max(0, min(W - 1, int((y + 3.50) / 7.00 * W)))

    # Cream/off-white radar seeker ogive nose cone (Y > +2.68 m, ref2!)
    u_nose = y_to_u(2.68)
    alb[:, u_nose:, 0] = 0.85 + (n_med[:, u_nose:] - 0.5) * 0.03
    alb[:, u_nose:, 1] = 0.84 + (n_med[:, u_nose:] - 0.5) * 0.03
    alb[:, u_nose:, 2] = 0.78 + (n_med[:, u_nose:] - 0.5) * 0.03
    metal[:, u_nose:] = 0.04
    rough[:, u_nose:] = 0.30

    # Crisp red booster-separation band (Y = -1.96 .. -1.80 m, ref2!)
    u_r0, u_r1 = y_to_u(-1.96), y_to_u(-1.80)
    alb[:, u_r0:u_r1] = (0.76, 0.12, 0.11)
    rough[:, u_r0:u_r1] = 0.36

    # Circumferential fuselage joint seams & flush rivet rings
    for sy in (-3.15, -2.55, -1.96, -1.80, -0.95, 0.35, 1.55, 2.68):
        uc = y_to_u(sy)
        hgt[:, max(0, uc - 2):min(W, uc + 3)] -= 0.40
        ao[:, max(0, uc - 3):min(W, uc + 4)] *= 0.76
        alb[:, max(0, uc - 2):min(W, uc + 3)] *= 0.80

    p_alb = os.path.join(TEX_DIR, "yj83_albedo.png")
    p_nrm = os.path.join(TEX_DIR, "yj83_normal.png")
    p_orm = os.path.join(TEX_DIR, "yj83_orm.png")
    save_png(alb, p_alb, True)
    save_png(normal_from_height(hgt, 2.2), p_nrm, False)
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
    mix_ao.inputs["Factor"].default_value = 0.48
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


def make_solid_mat(name, rgba, metallic=0.15, roughness=0.40):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (rgba[0], rgba[1], rgba[2], 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    return m


def add_loft_cyl(bm, uv, stations, seg=28, mat_idx=0, cap_fwd=True, cap_aft=True):
    rings = []
    for y, r in stations:
        rings.append((y, [bm.verts.new((math.cos(2 * math.pi * i / seg) * r, y, math.sin(2 * math.pi * i / seg) * r)) for i in range(seg)]))
    for ri in range(len(rings) - 1):
        y0, r0 = rings[ri]
        y1, r1 = rings[ri + 1]
        u0, u1 = (y0 + 3.50) / 7.00, (y1 + 3.50) / 7.00
        for i in range(seg):
            j = (i + 1) % seg
            v0, v1 = i / seg, (i + 1) / seg
            f = bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
            f.smooth = True
            f.material_index = mat_idx
            for loop, uvp in zip(f.loops, [(u0, v0), (u0, v1), (u1, v1), (u1, v0)]):
                loop[uv].uv = uvp
    if cap_fwd:
        bm.faces.new(rings[0][1]).material_index = mat_idx
    if cap_aft:
        bm.faces.new(list(reversed(rings[-1][1]))).material_index = mat_idx


def add_cruciform_fin(bm, uv, angle_deg, poly_yr, half_thick, mat_idx=0):
    """Crisp flat-sided beveled trapezoidal fin rotated around missile Y axis by angle_deg (ZERO ballooning!)."""
    tmp = bmesh.new()
    v_l = [tmp.verts.new((-half_thick, y, r)) for y, r in poly_yr]
    v_r = [tmp.verts.new(( half_thick, y, r)) for y, r in poly_yr]
    tmp.faces.new(list(reversed(v_l)))
    tmp.faces.new(v_r)
    for k in range(len(poly_yr)):
        kn = (k + 1) % len(poly_yr)
        tmp.faces.new((v_l[k], v_l[kn], v_r[kn], v_r[k]))
    bmesh.ops.recalc_face_normals(tmp, faces=list(tmp.faces))
    bmesh.ops.bevel(tmp, geom=list(tmp.edges), offset=0.0025, segments=1, affect="EDGES", clamp_overlap=True)
    rot_m = Matrix.Rotation(math.radians(angle_deg), 4, "Y")
    bmesh.ops.transform(tmp, matrix=rot_m, verts=list(tmp.verts))
    tmp.verts.ensure_lookup_table()
    vmap = {v.index: bm.verts.new(v.co) for v in tmp.verts}
    for f in tmp.faces:
        nf = bm.faces.new([vmap[v.index] for v in f.verts])
        nf.smooth = False
        nf.material_index = mat_idx
        for loop in nf.loops:
            loop[uv].uv = (0.5, 0.5)
    tmp.free()


def add_tube(bm, uv, p0, p1, r0, r1=None, seg=18, mat_idx=0, cap=True):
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


def make_empty(name, parent=None, loc=(0, 0, 0), rot=(0, 0, 0), size=0.22):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = "PLAIN_AXES"
    e.empty_display_size = size
    e.location = loc
    e.rotation_euler = rot
    bpy.context.scene.collection.objects.link(e)
    if parent is not None:
        e.parent = parent
    return e


# ==============================================================================
# MAIN YJ-83 BUILDER
# ==============================================================================
def build_yj83():
    p_alb, p_nrm, p_orm = generate_textures()

    m_body = make_pbr_mat("YJ83_Body", p_alb, p_nrm, p_orm)
    m_wing = make_solid_mat("YJ83_WingBlue", (0.45, 0.70, 0.79), metallic=0.16, roughness=0.38)
    m_metal = make_solid_mat("YJ83_NozzleSteel", (0.20, 0.20, 0.22), metallic=0.88, roughness=0.34)
    m_dark = make_solid_mat("YJ83_DarkThroat", (0.02, 0.02, 0.025), metallic=0.2, roughness=0.85)

    # Material slots: 0=m_body, 1=m_wing, 2=m_metal, 3=m_dark
    mats = [m_body, m_wing, m_metal, m_dark]

    root = make_empty("YJ83")
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # 1. Sustainer Cylindrical Body + Silky-Smooth Ogive Seeker Nose (Y = -1.96 .. +3.43 m, D = 0.36 m)
    sust_st = [
        ( 3.430, 0.005),
        ( 3.410, 0.036),
        ( 3.360, 0.072),
        ( 3.280, 0.106),
        ( 3.160, 0.138),
        ( 3.000, 0.162),
        ( 2.820, 0.175),
        ( 2.680, 0.180),
        ( 1.550, 0.180),
        ( 0.350, 0.180),
        (-0.950, 0.180),
        (-1.800, 0.180),
        (-1.960, 0.176),
    ]
    add_loft_cyl(bm, uv, sust_st, seg=32, mat_idx=0, cap_fwd=True, cap_aft=True)

    # Side longitudinal cable raceway fairing strips (visible in ref1!)
    for s in (-1, 1):
        add_tube(bm, uv, (s * 0.182, -1.65, 0.0), (s * 0.182, 1.85, 0.0), 0.018, 0.016, seg=8, mat_idx=1)

    # Ventral Flush Turbojet Air Intake Fairing (Y = -0.55 .. -1.65 m, ref1!)
    add_tube(bm, uv, (0.0, -0.55, -0.175), (0.0, -0.78, -0.215), 0.068, 0.082, seg=16, mat_idx=1)
    add_tube(bm, uv, (0.0, -0.78, -0.215), (0.0, -1.60, -0.155), 0.082, 0.055, seg=16, mat_idx=1)
    add_tube(bm, uv, (0.0, -0.54, -0.175), (0.0, -0.58, -0.180), 0.056, 0.056, seg=16, mat_idx=3)  # dark intake mouth

    # Recessed Sustainer Turbojet Nozzle at Y = -1.96 m (exposed once booster drops!)
    add_tube(bm, uv, (0.0, -1.94, 0.0), (0.0, -2.01, 0.0), 0.135, 0.115, seg=24, mat_idx=2, cap=False)
    add_tube(bm, uv, (0.0, -1.94, 0.0), (0.0, -1.99, 0.0), 0.105, 0.095, seg=24, mat_idx=3, cap=True)

    # 4 Cruciform Clipped-Delta Mid-Body Wings (X-config at 45/135/225/315 deg, span = 1.18 m -> R = 0.59 m, ref1 & ref2!)
    wing_poly = [
        (-0.28, 0.15),   # root TE
        ( 1.22, 0.15),   # root LE
        ( 0.02, 0.59),   # tip LE
        (-0.28, 0.59),   # tip TE
    ]
    for ang in (45.0, 135.0, 225.0, 315.0):
        add_cruciform_fin(bm, uv, ang, wing_poly, half_thick=0.011, mat_idx=1)

    # 4 Small Cruciform Aft Control Fins ahead of red separation band (ref1 & ref2!)
    ctrl_poly = [
        (-1.72, 0.15),
        (-1.42, 0.15),
        (-1.60, 0.35),
        (-1.74, 0.35),
    ]
    for ang in (45.0, 135.0, 225.0, 315.0):
        add_cruciform_fin(bm, uv, ang, ctrl_poly, half_thick=0.008, mat_idx=1)

    make_obj("YJ83_Body", bm, mats, parent=root)
    make_empty("Exhaust_Sustainer", parent=root, loc=(0.0, -2.02, 0.0), size=0.18)

    # 2. Detachable Tandem Solid Rocket Booster (Booster_Solid, Y = -1.96 .. -3.43 m, ref2!)
    bst_piv = make_empty("Booster_Solid", parent=root, loc=(0.0, -1.96, 0.0), size=0.22)
    bm_b = bmesh.new()
    uv_b = bm_b.loops.layers.uv.new("UVMap")
    # Booster cylinder in local coords (y = 0.0 .. -1.47 m)
    add_tube(bm_b, uv_b, (0.0, 0.0, 0.0), (0.0, -1.28, 0.0), 0.180, 0.180, seg=32, mat_idx=1)
    add_tube(bm_b, uv_b, (0.0, -1.28, 0.0), (0.0, -1.46, 0.0), 0.172, 0.145, seg=28, mat_idx=2, cap=False)  # booster nozzle
    add_tube(bm_b, uv_b, (0.0, -1.26, 0.0), (0.0, -1.44, 0.0), 0.130, 0.125, seg=24, mat_idx=3, cap=True)
    # 4 Large Cruciform Swept Booster Stabilizer Fins (ref1 & ref2!)
    bfin_poly = [
        (-1.38, 0.16),
        (-0.42, 0.16),
        (-1.18, 0.62),
        (-1.46, 0.62),
    ]
    for ang in (45.0, 135.0, 225.0, 315.0):
        add_cruciform_fin(bm_b, uv_b, ang, bfin_poly, half_thick=0.011, mat_idx=1)
    make_obj("Booster_Solid_Mesh", bm_b, mats, parent=bst_piv)
    make_empty("Exhaust_Booster", parent=bst_piv, loc=(0.0, -1.47, 0.0), size=0.20)

    # 3. Low-Poly Far LOD (YJ83_Far ~44 tris)
    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    add_tube(bm_f, uv_f, (0.0, -3.40, 0.0), (0.0, 2.75, 0.0), 0.18, 0.18, seg=8, mat_idx=1)
    add_tube(bm_f, uv_f, (0.0, 2.75, 0.0), (0.0, 3.43, 0.0), 0.18, 0.02, seg=8, mat_idx=0)
    make_obj("YJ83_Far", bm_f, mats, parent=root)

    return root


# ==============================================================================
# EXPORT & 3 STUDIO VERIFICATION RENDERS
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

    add_area("KeyLight",  (6.0, 5.5, 6.5), (0.0, 0.0, 0.0), 3200, 4.0, 3.0, (1.0, 0.98, 0.94))
    add_area("FillLight", (-6.0, 3.0, -2.5), (0.0, 0.0, 0.0), 1500, 4.5, 3.0, (0.84, 0.91, 1.0))
    add_area("RimLight",  (-3.5, -6.5, 4.0), (0.0, 0.0, 0.0), 1800, 4.0, 2.5, (0.95, 0.98, 1.0))

    cam_d = bpy.data.cameras.new("StudioCam")
    cam_d.clip_start, cam_d.clip_end = 0.05, 100.0
    cam = bpy.data.objects.new("StudioCam", cam_d)
    sc.collection.objects.link(cam)
    sc.camera = cam
    return sc, cam


def aim_cam(cam, pos, target, lens=50.0):
    cam.data.lens = lens
    cam.location = pos
    cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    root = build_yj83()
    export_gltf(root, os.path.join(OUT_DIR, "yj83.gltf"))

    for o in root.children_recursive:
        if o.name.endswith("_Far"):
            o.hide_render = True

    sc, cam = setup_studio_eevee()

    def render(fn):
        sc.render.filepath = os.path.join(PREVIEW_DIR, fn)
        bpy.ops.render.render(write_still=True)

    aim_cam(cam, (-5.2, 5.4, 2.2), (0.0, 0.0, 0.0), lens=50.0)
    render("yj83_1_front_34.png")

    aim_cam(cam, (4.8, -5.6, 1.8), (0.0, -0.4, 0.0), lens=50.0)
    render("yj83_2_aft_34.png")

    aim_cam(cam, (9.8, 0.0, 0.0), (0.0, 0.0, 0.0), lens=52.0)
    render("yj83_3_side_profile.png")

    print("ALL 3 YJ-83 MISSILE STUDIO PREVIEWS RENDERED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
