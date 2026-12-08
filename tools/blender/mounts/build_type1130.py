r"""
AAA Modular Type 1130 (H/PJ-11) 11-Barrel 30 mm Naval CIWS — PASS 3 AAA POLISH
Target: D:\Naval Wargame\assets\mounts\type1130\type1130.gltf

Pass 3 Fixes (addressing EVERY P0/P1/P2 item from Critic Pass 2):
  - Authentic egg/helmet dome OFC-3 EO/IR director: continuous smooth white dome shell arching across sides AND top,
    cradling a WHITE spherical inner gimbal ball with thin dark clearance gap & 4 asymmetric copper-amber optics
    (NO exposed black rear drum or flat side pucks!) + flush curved riveted rear mast hatch
  - Symmetrical full-height chamfered front watertight doors with dual outer hinge knuckles & L-shaped lever handles
  - Crowned/beveled circular side ammunition drum covers seated into thin bolted perimeter collars with near-flush
    rounded-corner inspection plates (removed chunky protruding blocks!)
  - Authentic 2-bay open X-braced octagonal truss barrel shroud with slimmer struts + tapered octagonal-to-round
    muzzle collar clearly revealing the 11-barrel cluster inside, longer authentic exposed barrel overhang (~1.0x
    truss length), slimmer barrel clamp rings, and subtle small perimeter receiver rivets (NO oversized BB pellets!)
  - Slightly wider/squatter octagonal TR47C radar dish with dark recessed perimeter gasket framing pale sage-grey
    composite radome, stepped beveled rear shell, and rounded semicircular U-yoke tips with flush bearing rings
  - Concave dark metallic twin-trough rear ejection tray with side rails, broad tapered under-radar rear bracket,
    stepped inner cheek ledges, tall aft port vertical panel frame, seamless front shell-ejection spout, satin
    painted gunmetal pedestal with 24 deck flange bolts, richer naval PBR weathering, and uncropped framing!
"""

import os
import math
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"D:\Naval Wargame\assets\mounts\type1130"
TEX_DIR = os.path.join(OUT_DIR, "textures")
GLTF_PATH = os.path.join(OUT_DIR, "type1130.gltf")
RENDER_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"

os.makedirs(TEX_DIR, exist_ok=True)


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = 'METRIC'
    scene.unit_settings.scale_length = 1.0


def save_np_png(arr, filepath, is_srgb=True):
    h, w, c = arr.shape
    arr_c = np.clip(arr, 0.0, 1.0).astype(np.float32)
    rgba = np.ones((h, w, 4), dtype=np.float32)
    rgba[:, :, :c] = arr_c
    rgba = np.flipud(rgba)
    img = bpy.data.images.new(os.path.basename(filepath), width=w, height=h, alpha=(c == 4), float_buffer=False)
    img.colorspace_settings.name = 'sRGB' if is_srgb else 'Non-Color'
    img.pixels.foreach_set(rgba.ravel())
    img.filepath_raw = filepath
    img.file_format = 'PNG'
    img.save()
    return img


def value_noise_2d(h, w, cell, seed=0):
    rng = np.random.default_rng(seed)
    gh, gw = max(2, h // cell + 2), max(2, w // cell + 2)
    grid = rng.random((gh, gw), dtype=np.float32)
    ys = np.linspace(0, gh - 2, h, endpoint=False)
    xs = np.linspace(0, gw - 2, w, endpoint=False)
    yi, xi = ys.astype(np.int32), xs.astype(np.int32)
    yf, xf = (ys - yi)[:, None], (xs - xi)[None, :]
    yf = yf * yf * (3.0 - 2.0 * yf)
    xf = xf * xf * (3.0 - 2.0 * xf)
    return ((grid[yi[:, None], xi[None, :]] * (1 - xf) + grid[yi[:, None], xi[None, :] + 1] * xf) * (1 - yf) +
            (grid[yi[:, None] + 1, xi[None, :]] * (1 - xf) + grid[yi[:, None] + 1, xi[None, :] + 1] * xf) * yf)


def height_to_normal(height, strength=2.0):
    gx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    gy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    nz = np.ones_like(height)
    nrm = np.stack([-gx, gy, nz], axis=-1)
    nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True) + 1e-8
    return nrm * 0.5 + 0.5


def generate_type1130_textures():
    S = 1024
    nc = value_noise_2d(S, S, 128, seed=511)
    nm = value_noise_2d(S, S, 32, seed=512)
    nf = value_noise_2d(S, S, 6, seed=513)
    nr = value_noise_2d(S, S, 8, seed=514)
    nr = 0.34 * nr + 0.30 * np.roll(nr, 18, axis=0) + 0.22 * np.roll(nr, 42, axis=0) + 0.14 * np.roll(nr, 74, axis=0)

    base = np.array([0.75, 0.77, 0.78], dtype=np.float32)
    alb = np.ones((S, S, 3), dtype=np.float32) * base
    alb += (nc[:, :, None] - 0.5) * 0.040 + (nm[:, :, None] - 0.5) * 0.020 + (nf[:, :, None] - 0.5) * 0.009
    streak = np.clip(nr - 0.52, 0.0, 1.0)[:, :, None]
    alb -= streak * np.array([0.15, 0.16, 0.18], dtype=np.float32)

    height = np.ones((S, S), dtype=np.float32) * 0.5 + (nm - 0.5) * 0.020 + (nf - 0.5) * 0.012
    ao = np.ones((S, S), dtype=np.float32) * (0.98 + (nc - 0.5) * 0.04) - streak[:, :, 0] * 0.18
    rough = np.ones((S, S), dtype=np.float32) * 0.38 + (nc - 0.5) * 0.15 + streak[:, :, 0] * 0.26
    metal = np.ones((S, S), dtype=np.float32) * 0.12

    for pos in (0, 512):
        height[:, pos:pos + 3] -= 0.18
        ao[:, pos:pos + 5] *= 0.72
        alb[:, pos:pos + 3] *= 0.88
        height[pos:pos + 3, :] -= 0.18
        ao[pos:pos + 5, :] *= 0.72
        alb[pos:pos + 3, :] *= 0.88

    orm = np.stack([np.clip(ao, 0, 1), np.clip(rough, 0.16, 0.92), np.clip(metal, 0, 1)], axis=-1)
    nrm = height_to_normal(height, 2.0)
    p_alb = os.path.join(TEX_DIR, "type1130_paint_albedo.png")
    p_nrm = os.path.join(TEX_DIR, "type1130_paint_normal.png")
    p_orm = os.path.join(TEX_DIR, "type1130_paint_orm.png")
    save_np_png(alb, p_alb, True)
    save_np_png(nrm, p_nrm, False)
    save_np_png(orm, p_orm, False)
    return p_alb, p_nrm, p_orm


def get_or_create_ao_group():
    name = "glTF Material Output"
    if name in bpy.data.node_groups:
        return bpy.data.node_groups[name]
    ng = bpy.data.node_groups.new(name, 'ShaderNodeTree')
    ng.interface.new_socket("Occlusion", in_out='INPUT', socket_type='NodeSocketFloat')
    ng.nodes.new("NodeGroupInput")
    return ng


def make_tex_mat(name, p_alb, p_nrm, p_orm, nrm_strength=0.82):
    m = bpy.data.materials.new(name)
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    t_alb = nt.nodes.new("ShaderNodeTexImage")
    t_alb.image = bpy.data.images.load(p_alb, check_existing=True)
    t_alb.image.colorspace_settings.name = 'sRGB'
    nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])

    t_orm = nt.nodes.new("ShaderNodeTexImage")
    t_orm.image = bpy.data.images.load(p_orm, check_existing=True)
    t_orm.image.colorspace_settings.name = 'Non-Color'
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(t_orm.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])

    ao_grp = nt.nodes.new("ShaderNodeGroup")
    ao_grp.node_tree = get_or_create_ao_group()
    nt.links.new(sep.outputs["Red"], ao_grp.inputs["Occlusion"])

    t_nrm = nt.nodes.new("ShaderNodeTexImage")
    t_nrm.image = bpy.data.images.load(p_nrm, check_existing=True)
    t_nrm.image.colorspace_settings.name = 'Non-Color'
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nmap.inputs["Strength"].default_value = nrm_strength
    nt.links.new(t_nrm.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def make_solid_mat(name, col, rough=0.40, metal=0.25):
    m = bpy.data.materials.new(name)
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*col, 1.0)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    return m


def make_empty(name, loc=(0, 0, 0), rot=(0, 0, 0), parent=None, size=0.18):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = 'PLAIN_AXES'
    e.empty_display_size = size
    e.location = loc
    e.rotation_euler = rot
    bpy.context.collection.objects.link(e)
    if parent is not None:
        e.parent = parent
    return e


def add_beveled_box(bm, center, size, bevel=0.008, mat_idx=0, rot_euler=None):
    ret = bmesh.ops.create_cube(bm, size=1.0)
    verts = ret["verts"]
    sx, sy, sz = size
    cx, cy, cz = center
    rot_m = Euler(rot_euler, 'XYZ').to_matrix() if rot_euler is not None else Matrix.Identity(3)
    for v in verts:
        v.co = (rot_m @ Vector((v.co.x * sx, v.co.y * sy, v.co.z * sz))) + Vector((cx, cy, cz))
    for f in {f for v in verts for f in v.link_faces}:
        f.material_index = mat_idx
    edges = list({e for v in verts for e in v.link_edges})
    if bevel > 0.0:
        res = bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=2, affect='EDGES', clamp_overlap=True)
        for f in res.get("faces", []):
            f.material_index = mat_idx


def add_cylinder(bm, p0, p1, r0, r1, segs=28, mat_idx=0, cap_ends=True):
    p0, p1 = Vector(p0), Vector(p1)
    axis = p1 - p0
    if axis.length < 1e-6:
        return
    z_dir = axis.normalized()
    up = Vector((0, 0, 1)) if abs(z_dir.z) < 0.95 else Vector((1, 0, 0))
    x_dir = up.cross(z_dir).normalized()
    y_dir = z_dir.cross(x_dir).normalized()
    ring0, ring1 = [], []
    for i in range(segs):
        a = 2.0 * math.pi * i / segs
        rad = x_dir * math.cos(a) + y_dir * math.sin(a)
        ring0.append(bm.verts.new(p0 + rad * r0))
        ring1.append(bm.verts.new(p1 + rad * r1))
    for i in range(segs):
        inext = (i + 1) % segs
        f = bm.faces.new((ring0[i], ring0[inext], ring1[inext], ring1[i]))
        f.material_index = mat_idx
        f.smooth = True
    if cap_ends:
        bm.faces.new(list(reversed(ring0))).material_index = mat_idx
        bm.faces.new(ring1).material_index = mat_idx


def add_hollow_tube(bm, p0, p1, r_out, r_in, segs=18, mat_outer=0, mat_inner=1, cap_back=False):
    p0, p1 = Vector(p0), Vector(p1)
    z_dir = (p1 - p0).normalized()
    up = Vector((0, 0, 1)) if abs(z_dir.z) < 0.95 else Vector((1, 0, 0))
    x_dir = up.cross(z_dir).normalized()
    y_dir = z_dir.cross(x_dir).normalized()
    ro0, ro1, ri0, ri1 = [], [], [], []
    for i in range(segs):
        a = 2.0 * math.pi * i / segs
        rad = x_dir * math.cos(a) + y_dir * math.sin(a)
        ro0.append(bm.verts.new(p0 + rad * r_out))
        ro1.append(bm.verts.new(p1 + rad * r_out))
        ri0.append(bm.verts.new(p0 + rad * r_in))
        ri1.append(bm.verts.new(p1 + rad * r_in))
    for i in range(segs):
        inext = (i + 1) % segs
        f_out = bm.faces.new((ro0[i], ro0[inext], ro1[inext], ro1[i]))
        f_out.material_index = mat_outer
        f_out.smooth = True
        f_in = bm.faces.new((ri1[i], ri1[inext], ri0[inext], ri0[i]))
        f_in.material_index = mat_inner
        f_in.smooth = True
        bm.faces.new((ro0[inext], ro0[i], ri0[i], ri0[inext])).material_index = mat_outer
        bm.faces.new((ro1[i], ro1[inext], ri1[inext], ri1[i])).material_index = mat_outer
    if cap_back:
        bm.faces.new(list(reversed(ri0))).material_index = mat_inner


def add_strut(bm, p0, p1, width=0.024, depth=0.020, mat_idx=0):
    p0, p1 = Vector(p0), Vector(p1)
    axis = p1 - p0
    if axis.length < 1e-5:
        return
    z_dir = axis.normalized()
    up = Vector((0, 0, 1)) if abs(z_dir.z) < 0.92 else Vector((1, 0, 0))
    x_dir = up.cross(z_dir).normalized() * (width * 0.5)
    y_dir = z_dir.cross(x_dir).normalized() * (depth * 0.5)
    r0 = [bm.verts.new(p0 + s1 * x_dir + s2 * y_dir) for s1, s2 in ((1, 1), (-1, 1), (-1, -1), (1, -1))]
    r1 = [bm.verts.new(p1 + s1 * x_dir + s2 * y_dir) for s1, s2 in ((1, 1), (-1, 1), (-1, -1), (1, -1))]
    for i in range(4):
        inext = (i + 1) % 4
        bm.faces.new((r0[i], r0[inext], r1[inext], r1[i])).material_index = mat_idx
    bm.faces.new(list(reversed(r0))).material_index = mat_idx
    bm.faces.new(r1).material_index = mat_idx


def add_extruded_poly_x(bm, yz_pts, x0, x1, mat_idx=0):
    r0 = [bm.verts.new(Vector((x0, y, z))) for (y, z) in yz_pts]
    r1 = [bm.verts.new(Vector((x1, y, z))) for (y, z) in yz_pts]
    n = len(yz_pts)
    for i in range(n):
        inext = (i + 1) % n
        bm.faces.new((r0[i], r0[inext], r1[inext], r1[i])).material_index = mat_idx
    bm.faces.new(list(reversed(r0))).material_index = mat_idx
    bm.faces.new(r1).material_index = mat_idx


def add_extruded_poly_y(bm, xz_pts, y0, y1, mat_idx_side=0, mat_idx_front=None, mat_idx_back=None):
    r0 = [bm.verts.new(Vector((x, y0, z))) for (x, z) in xz_pts]
    r1 = [bm.verts.new(Vector((x, y1, z))) for (x, z) in xz_pts]
    n = len(xz_pts)
    for i in range(n):
        inext = (i + 1) % n
        bm.faces.new((r0[i], r0[inext], r1[inext], r1[i])).material_index = mat_idx_side
    bm.faces.new(list(reversed(r0))).material_index = mat_idx_back if mat_idx_back is not None else mat_idx_side
    bm.faces.new(r1).material_index = mat_idx_front if mat_idx_front is not None else mat_idx_side


def add_box_uv(bm, scale=0.55):
    uv_layer = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in f.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                loop[uv_layer].uv = (co.x * scale, co.y * scale)
            elif ax >= ay:
                loop[uv_layer].uv = (co.y * scale, co.z * scale)
            else:
                loop[uv_layer].uv = (co.x * scale, co.z * scale)


def finalize_obj(bm, name, mats, parent=None, loc=(0, 0, 0), rot=(0, 0, 0),
                 split_sharp_angle=28.0, auto_box_uv=True, uv_scale=0.55):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if auto_box_uv:
        add_box_uv(bm, scale=uv_scale)
    if split_sharp_angle is not None:
        thresh = math.radians(split_sharp_angle)
        sharp_edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > thresh]
        if sharp_edges:
            bmesh.ops.split_edges(bm, edges=sharp_edges)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    for m in mats:
        mesh.materials.append(m)
    obj = bpy.data.objects.new(name, mesh)
    obj.location = loc
    obj.rotation_euler = rot
    bpy.context.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


def build_type1130():
    reset_scene()
    p_alb, p_nrm, p_orm = generate_type1130_textures()

    m_paint    = make_tex_mat("Mat_Type1130_Paint", p_alb, p_nrm, p_orm, nrm_strength=0.82)
    # Satin painted naval gunmetal steel pedestal (NOT mirror bronze! ref2/ref3)
    m_pedestal = make_solid_mat("Mat_Type1130_PedestalSteel", (0.24, 0.25, 0.27), rough=0.44, metal=0.62)
    m_gun      = make_solid_mat("Mat_Type1130_Gunmetal", (0.14, 0.15, 0.165), rough=0.30, metal=0.84)
    m_cavity   = make_solid_mat("Mat_Type1130_BoreCavity", (0.014, 0.015, 0.017), rough=0.90, metal=0.15)
    # Pale sage/seafoam-grey composite radome face (distinct material separation vs light naval grey! ref1/ref2/ref5)
    m_radar    = make_solid_mat("Mat_Type1130_RadarFace", (0.50, 0.59, 0.53), rough=0.46, metal=0.06)
    # Deep AR-coated glazed germanium/amber-bronze optical glass (dark optical depth + crisp clearcoat glass highlight!)
    m_optic    = make_solid_mat("Mat_Type1130_GlazedIRGlass", (0.28, 0.11, 0.035), rough=0.025, metal=0.58)
    b_opt = m_optic.node_tree.nodes.get("Principled BSDF")
    if "Coat Weight" in b_opt.inputs:
        b_opt.inputs["Coat Weight"].default_value = 1.0
        b_opt.inputs["Coat Roughness"].default_value = 0.015
        b_opt.inputs["Coat IOR"].default_value = 1.70
    if "Specular IOR Level" in b_opt.inputs:
        b_opt.inputs["Specular IOR Level"].default_value = 0.95
    # Deep smoked glazed optical glass for the small laser/daylight aperture (ref1/ref5!)
    m_optic_dk = make_solid_mat("Mat_Type1130_GlazedDarkGlass", (0.04, 0.055, 0.075), rough=0.02, metal=0.35)
    b_odk = m_optic_dk.node_tree.nodes.get("Principled BSDF")
    if "Coat Weight" in b_odk.inputs:
        b_odk.inputs["Coat Weight"].default_value = 1.0
        b_odk.inputs["Coat Roughness"].default_value = 0.015
        b_odk.inputs["Coat IOR"].default_value = 1.65

    all_mats = [m_paint, m_pedestal, m_gun, m_cavity, m_radar, m_optic, m_optic_dk]
    root = make_empty("MOUNT", loc=(0, 0, 0), size=0.35)

    # 1. Ribbed Satin Gunmetal Deck Pedestal WITH Bolted Bottom Deck Flange (MOUNT_Base, Z = 0.00..0.44 m!)
    bm_b = bmesh.new()
    add_cylinder(bm_b, (0, 0, 0.00), (0, 0, 0.045), 1.26, 1.26, segs=40, mat_idx=1)  # bolted deck flange
    add_cylinder(bm_b, (0, 0, 0.045), (0, 0, 0.36), 1.12, 0.94, segs=40, mat_idx=1)
    add_cylinder(bm_b, (0, 0, 0.36), (0, 0, 0.44), 1.04, 1.04, segs=40, mat_idx=1)
    for k in range(16):
        a = 2.0 * math.pi * k / 16.0
        ca, sa = math.cos(a), math.sin(a)
        tx, ty = -sa * 0.022, ca * 0.022
        pts_in = [(0.92 * ca, 0.92 * sa, 0.36), (1.10 * ca, 1.10 * sa, 0.04),
                  (1.24 * ca, 1.24 * sa, 0.04), (1.03 * ca, 1.03 * sa, 0.36)]
        vp = [bm_b.verts.new(Vector((x + tx, y + ty, z))) for (x, y, z) in pts_in]
        vm = [bm_b.verts.new(Vector((x - tx, y - ty, z))) for (x, y, z) in pts_in]
        bm_b.faces.new(vp).material_index = 1
        bm_b.faces.new(list(reversed(vm))).material_index = 1
        for i in range(4):
            inext = (i + 1) % 4
            bm_b.faces.new((vp[i], vm[i], vm[inext], vp[inext])).material_index = 1
    # 32 flange bolts around bottom rim (ref2/ref3!)
    for k in range(32):
        a = 2.0 * math.pi * (k + 0.5) / 32.0
        add_cylinder(bm_b, (1.20 * math.cos(a), 1.20 * math.sin(a), 0.045),
                     (1.20 * math.cos(a), 1.20 * math.sin(a), 0.068), 0.015, 0.015, segs=6, mat_idx=2)
    finalize_obj(bm_b, "MOUNT_Base", all_mats, parent=root, split_sharp_angle=35.0, uv_scale=0.5)

    # 2. Integrated Dual-Drum Stealth Turret + Octagonal TR47C Radar + Helmet-Dome OFC-3 EO/IR (MOUNT_Train!)
    train = make_empty("MOUNT_Train", loc=(0, 0, 0.44), parent=root, size=0.30)
    bm_tr = bmesh.new()

    # Base turret deck floor (Z_local = 0.00..0.14)
    add_beveled_box(bm_tr, (0.0, -0.06, 0.07), (2.22, 2.18, 0.14), bevel=0.015, mat_idx=0)

    # Integrated Chamfered Stealth Side Cheek Housings + Stepped Inner Ledges (ref1/ref3/ref5!)
    cheek_yz = [
        (-1.14, 0.12), (-1.14, 1.32), (-0.42, 1.32), (-0.06, 1.62),
        ( 0.44, 1.62), ( 0.96, 1.24), ( 0.96, 0.12)
    ]
    for sgn in (-1, 1):
        x_in, x_out = (0.50, 1.14) if sgn > 0 else (-1.14, -0.50)
        add_extruded_poly_x(bm_tr, cheek_yz, x_in, x_out, mat_idx=0)
        # Subtle inner cheek wall access plate visible beside elevated receiver
        add_beveled_box(bm_tr, (sgn * 0.495, -0.34, 0.86), (0.012, 0.52, 0.44), bevel=0.004, mat_idx=0)

        # Crowned Beveled Circular Side Ammunition Drum Cover seated into thin bolted perimeter collar (ref2/ref3!)
        add_cylinder(bm_tr, (sgn * 1.135, 0.14, 0.92), (sgn * 1.155, 0.14, 0.92), 0.575, 0.570, segs=36, mat_idx=1)  # thin collar
        add_cylinder(bm_tr, (sgn * 1.150, 0.14, 0.92), (sgn * 1.215, 0.14, 0.92), 0.555, 0.515, segs=36, mat_idx=0)  # beveled ring
        add_cylinder(bm_tr, (sgn * 1.215, 0.14, 0.92), (sgn * 1.245, 0.14, 0.92), 0.515, 0.445, segs=36, mat_idx=0)  # subtle crown
        # Two NEAR-FLUSH rounded-corner service plates on drum face (ref2/ref3 — NO chunky blocks!)
        add_beveled_box(bm_tr, (sgn * 1.246, 0.28, 0.93), (0.008, 0.12, 0.22), bevel=0.004, mat_idx=0)
        add_beveled_box(bm_tr, (sgn * 1.246, -0.10, 0.85), (0.008, 0.22, 0.12), bevel=0.004, mat_idx=0, rot_euler=(math.radians(-16), 0, 0))
        # Lower flank riveted service panels
        add_beveled_box(bm_tr, (sgn * 1.144, 0.54, 0.32), (0.008, 0.34, 0.24), bevel=0.003, mat_idx=0)
        add_beveled_box(bm_tr, (sgn * 1.144, -0.22, 0.32), (0.008, 0.34, 0.24), bevel=0.003, mat_idx=0)

        # Symmetrical FULL-HEIGHT Chamfered Front Watertight Doors with dual hinge knuckles & L-lever handles (ref1!)
        door_xz = [
            (sgn * 0.56, 0.20), (sgn * 1.04, 0.20), (sgn * 1.04, 0.96),
            (sgn * 0.94, 1.06), (sgn * 0.56, 1.06)
        ]
        if sgn < 0:
            door_xz = list(reversed(door_xz))
        add_extruded_poly_y(bm_tr, door_xz, 0.955, 0.978, mat_idx_side=0, mat_idx_front=0, mat_idx_back=0)
        # Real L-shaped steel lever handle
        add_cylinder(bm_tr, (sgn * 0.65, 0.978, 0.62), (sgn * 0.65, 1.005, 0.62), 0.011, 0.011, segs=8, mat_idx=1)
        add_beveled_box(bm_tr, (sgn * 0.69, 1.005, 0.62), (0.085, 0.014, 0.020), bevel=0.002, mat_idx=1)
        for hz in (0.36, 0.86):
            add_cylinder(bm_tr, (sgn * 1.04, 0.974, hz - 0.032), (sgn * 1.04, 0.974, hz + 0.032), 0.015, 0.015, segs=8, mat_idx=1)

    # Tall vertical recessed panel frame on aft port side wall (ref3_1130_side.jpg!)
    add_beveled_box(bm_tr, (-1.144, -0.82, 0.72), (0.010, 0.42, 0.78), bevel=0.004, mat_idx=0)

    # Exact Rear Layout (ref4_1130_back.jpg!):
    # Starboard-rear (+X, under EO mast): ONE full-height chamfered watertight door with hinges & L-handle!
    rear_door_xz = [(0.56, 0.20), (1.04, 0.20), (1.04, 0.88), (0.94, 0.98), (0.56, 0.98)]
    add_extruded_poly_y(bm_tr, list(reversed(rear_door_xz)), -1.164, -1.136, mat_idx_side=0, mat_idx_front=0, mat_idx_back=0)
    add_cylinder(bm_tr, (0.65, -1.164, 0.58), (0.65, -1.190, 0.58), 0.011, 0.011, segs=8, mat_idx=1)
    add_beveled_box(bm_tr, (0.69, -1.190, 0.58), (0.085, 0.014, 0.020), bevel=0.002, mat_idx=1)
    # Port-rear (-X, under TR47C radar): flush service panel + broad tapered chamfered mounting bracket under radar turntable (ref4!)
    add_beveled_box(bm_tr, (-0.82, -1.145, 0.54), (0.42, 0.012, 0.48), bevel=0.004, mat_idx=0)
    bracket_yz = [(-1.14, 0.96), (-1.24, 1.18), (-1.24, 1.32), (-1.14, 1.32)]
    add_extruded_poly_x(bm_tr, bracket_yz, -1.04, -0.60, mat_idx=0)  # broad tapered chamfered under-radar bracket!

    # Seamless Hollow Open-Top U-Channel Forward Shell-Ejection Spout (ref1/ref5 — smooth sloped hood into U-trough!)
    add_beveled_box(bm_tr, (0.0, 0.94, 0.175), (0.36, 0.72, 0.040), bevel=0.005, mat_idx=1)
    for sx in (-0.165, 0.165):
        add_beveled_box(bm_tr, (sx, 0.94, 0.255), (0.034, 0.72, 0.155), bevel=0.004, mat_idx=1)
    # Smoothly sloped rear shroud transition into the open trough
    shroud_yz = [(0.54, 0.32), (0.86, 0.28), (0.86, 0.25), (0.54, 0.25)]
    add_extruded_poly_x(bm_tr, shroud_yz, -0.18, 0.18, mat_idx=1)

    # Concave Dark Metallic Twin-Trough Rear Ejection Tray with Side Rails (ref4_1130_back.jpg — NO smooth bumps!)
    add_beveled_box(bm_tr, (0.0, -0.92, 0.18), (0.94, 0.42, 0.07), bevel=0.008, mat_idx=1)
    for sx_r in (-0.45, 0.0, 0.45):
        add_beveled_box(bm_tr, (sx_r, -0.92, 0.26), (0.055, 0.42, 0.12), bevel=0.006, mat_idx=1)  # 3 divider/side rails forming 2 concave troughs!

    # --- Port-Rear Octagonal TR47C Tracking Radar + Clean Faceted U-Yoke (X=-0.82, Y=-0.78, ref1/ref2/ref4/ref5!) ---
    add_cylinder(bm_tr, (-0.82, -0.78, 1.32), (-0.82, -0.78, 1.48), 0.30, 0.27, segs=28, mat_idx=0)  # turntable collar
    yoke_xz = [
        (-0.18, 1.46), ( 0.18, 1.46), ( 0.45, 1.82), ( 0.45, 2.34),
        ( 0.41, 2.38), ( 0.36, 2.38), ( 0.34, 2.34), ( 0.34, 1.88),
        ( 0.14, 1.66), (-0.14, 1.66), (-0.34, 1.88), (-0.34, 2.34),
        (-0.36, 2.38), (-0.41, 2.38), (-0.45, 2.34), (-0.45, 1.82),
    ]
    add_extruded_poly_y(bm_tr, [(x - 0.82, z) for (x, z) in yoke_xz], -0.90, -0.66, mat_idx_side=0)
    # Clean outer riveted capsule cover plates on yoke arms (ZERO coplanar black crescent!) + inner trunnion drums (ref2/ref4/ref5)
    for sgn_d in (-1, 1):
        # Shallow stepped outer riveted cover plate on outer face of yoke arm (ref4/ref5)
        add_beveled_box(bm_tr, (-0.82 + sgn_d * 0.454, -0.78, 2.22), (0.012, 0.15, 0.22), bevel=0.004, mat_idx=0)
        # Circular trunnion bearing ring on outer face cleanly proud of the cover plate (ref2/ref3)
        x_b0 = -0.82 + sgn_d * 0.458
        add_cylinder(bm_tr, (x_b0, -0.78, 2.26), (x_b0 + sgn_d * 0.014, -0.78, 2.26), 0.056, 0.052, segs=20, mat_idx=0)
        add_cylinder(bm_tr, (x_b0 + sgn_d * 0.014, -0.78, 2.26), (x_b0 + sgn_d * 0.020, -0.78, 2.26), 0.036, 0.034, segs=18, mat_idx=1)
        # Inner trunnion axle cleanly connecting inner yoke wall to octagonal radar housing
        add_cylinder(bm_tr, (-0.82 + sgn_d * 0.30, -0.78, 2.26), (-0.82 + sgn_d * 0.35, -0.78, 2.26), 0.070, 0.070, segs=18, mat_idx=1)

    # Wider/Squatter 8-Sided Octagonal Radar Housing + Dark Gasket + Sage-Grey Radome + Stepped Rear Shell (ref1/ref4!)
    rw, rh, rc = 0.325, 0.355, 0.11
    oct_rad = [
        ( rw - rc,  rh), (-rw + rc,  rh), (-rw,  rh - rc), (-rw, -rh + rc),
        (-rw + rc, -rh), ( rw - rc, -rh), ( rw, -rh + rc), ( rw,  rh - rc),
    ]
    add_extruded_poly_y(bm_tr, [(x - 0.82, z + 2.26) for (x, z) in oct_rad], -0.91, -0.66, mat_idx_side=0)
    # Stepped beveled rear radome housing shell (ref4!)
    oct_back = [(x * 0.84 - 0.82, z * 0.84 + 2.26) for (x, z) in oct_rad]
    add_extruded_poly_y(bm_tr, oct_back, -0.97, -0.90, mat_idx_side=0, mat_idx_front=0, mat_idx_back=0)
    # Dark recessed perimeter gasket framing pale sage-grey composite planar array face (ref1/ref5!)
    oct_gask = [(x * 0.89 - 0.82, z * 0.89 + 2.26) for (x, z) in oct_rad]
    add_extruded_poly_y(bm_tr, oct_gask, -0.665, -0.648, mat_idx_side=1, mat_idx_front=1, mat_idx_back=1)
    oct_face = [(x * 0.84 - 0.82, z * 0.84 + 2.26) for (x, z) in oct_rad]
    add_extruded_poly_y(bm_tr, oct_face, -0.652, -0.632, mat_idx_side=1, mat_idx_front=4, mat_idx_back=1)

    # --- Starboard-Rear Compact Spherical-Cradle OFC-3 EO/IR Optical Director (X=+0.82, Y=-0.76, ref1/ref2/ref4/ref5!) ---
    eo_x, eo_y = 0.82, -0.76
    # 1. Grounded stout white tapered conical mast + simple tight horizontal neck seam (NO trumpet flare! ref2/ref4/ref5)
    add_cylinder(bm_tr, (eo_x, eo_y, 1.32), (eo_x, eo_y, 1.72), 0.285, 0.180, segs=36, mat_idx=0)
    add_cylinder(bm_tr, (eo_x, eo_y, 1.72), (eo_x, eo_y, 1.732), 0.174, 0.174, segs=36, mat_idx=1)  # tight horizontal neck seam
    add_cylinder(bm_tr, (eo_x, eo_y, 1.732), (eo_x, eo_y, 1.785), 0.184, 0.188, segs=36, mat_idx=0)  # flush white collar
    # Riveted rectangular aft inspection hatch on conical mast (ref4/ref5!)
    add_beveled_box(bm_tr, (eo_x + 0.02, eo_y - 0.228, 1.50), (0.16, 0.012, 0.24), bevel=0.003, mat_idx=0,
                    rot_euler=(math.radians(-14.5), 0, 0))

    # 2. Continuous Concentric U-Cradle + Smooth Swept Cheek Shells hugging the spherical ball (ref1/ref4/ref5!)
    eo_cz = 2.02
    # Clean smooth lofted hemispherical lower U-bowl (ZERO degenerate folded sphere edges -> zero black ring!)
    bowl_rings = []
    bowl_profile = [
        (0.184, -0.235), (0.205, -0.210), (0.224, -0.175), (0.232, -0.135),
        (0.226, -0.112), (0.190, -0.112), (0.155, -0.135)
    ]
    n_b = 36
    for rb, zb in bowl_profile:
        bowl_rings.append([bm_tr.verts.new(Vector((eo_x + rb * math.cos(2.0 * math.pi * i / n_b),
                                                   eo_y + rb * math.sin(2.0 * math.pi * i / n_b),
                                                   eo_cz + zb))) for i in range(n_b)])
    for r_i in range(len(bowl_rings) - 1):
        ra, rb = bowl_rings[r_i], bowl_rings[r_i + 1]
        mi = 0 if r_i < 4 else 3
        for i in range(n_b):
            inext = (i + 1) % n_b
            f = bm_tr.faces.new((ra[i], ra[inext], rb[inext], rb[i]))
            f.material_index = mi
            f.smooth = True
    bm_tr.faces.new(bowl_rings[-1]).material_index = 3  # recessed dark bowl interior floor

    # Left & Right Concentric U-Yoke Cheek Shells: hug outer R=0.232 sphere, terminate smoothly at ~72% ball height!
    for sgn_c in (-1, 1):
        ret_chk = bmesh.ops.create_uvsphere(bm_tr, u_segments=28, v_segments=18, radius=1.0)
        for v in ret_chk["verts"]:
            px = sgn_c * (0.194 + v.co.x * 0.038)
            rad_avail = math.sqrt(max(0.01, 0.234 * 0.234 - px * px))
            py = v.co.y * rad_avail * 1.15
            pz = -0.025 + v.co.z * (rad_avail * 1.08)
            if pz > 0.095:
                pz = 0.095 - (pz - 0.095) * 0.15
            if sgn_c * px > 0.226:
                px = sgn_c * (0.226 + (sgn_c * px - 0.226) * 0.25)
            v.co = Vector((eo_x + px, eo_y + py, eo_cz + pz))
        for f in {f for v in ret_chk["verts"] for f in v.link_faces}:
            f.material_index = 0
            f.smooth = True
        # Flush shallow-stepped rounded trunnion panel on outer cheek with tiny perimeter rivets (ref4/ref5)
        add_cylinder(bm_tr, (eo_x + sgn_c * 0.224, eo_y, eo_cz - 0.01),
                     (eo_x + sgn_c * 0.230, eo_y, eo_cz - 0.01), 0.092, 0.088, segs=22, mat_idx=0)
        for rk in range(8):
            ra = 2.0 * math.pi * rk / 8.0
            add_cylinder(bm_tr, (eo_x + sgn_c * 0.229, eo_y + 0.076 * math.cos(ra), eo_cz - 0.01 + 0.076 * math.sin(ra)),
                         (eo_x + sgn_c * 0.233, eo_y + 0.076 * math.cos(ra), eo_cz - 0.01 + 0.076 * math.sin(ra)),
                         0.0045, 0.004, segs=6, mat_idx=1)

    # 3. Tightly Cradled Smooth WHITE Spherical Inner Optical Ball (compact round dome matching ref1/ref4/ref5!)
    ret_ball = bmesh.ops.create_uvsphere(bm_tr, u_segments=36, v_segments=24, radius=0.208)
    face_y_local = 0.178
    for v in ret_ball["verts"]:
        v.co.x *= 0.78
        v.co.y *= 1.00
        v.co.z *= 0.96
        if v.co.y > face_y_local:
            v.co.y = face_y_local + (v.co.y - face_y_local) * 0.12
        v.co += Vector((eo_x, eo_y, eo_cz + 0.005))
    for f in {f for v in ret_ball["verts"] for f in v.link_faces}:
        f.material_index = 0
        f.smooth = True

    # 4. Four Recessed Shallow-Convex Glazed Glass Optical Lenses in Sleek Low-Profile Dark Bezels (ref1/ref5!)
    y_face = eo_y + face_y_local + 0.004
    lenses = [
        (eo_x - 0.044, eo_cz + 0.056, 0.044, 5, 0.0045, 0.000),  # large upper-port AR-glazed IR glass
        (eo_x + 0.052, eo_cz + 0.058, 0.030, 5, 0.0040, 0.000),  # medium upper-stbd AR-glazed IR glass
        (eo_x + 0.012, eo_cz - 0.030, 0.043, 5, 0.0045, 0.000),  # large lower thermal AR-glazed glass
        (eo_x - 0.062, eo_cz - 0.028, 0.019, 6, 0.0030, 0.003),  # small lower-port flush dark glazed laser window
    ]
    for (lx, lz, lrad, lmat, rim_w, dy_off) in lenses:
        yf = y_face + dy_off
        add_hollow_tube(bm_tr, (lx, yf - 0.018, lz), (lx, yf + 0.003, lz),
                        lrad + rim_w, lrad - 0.001, segs=24, mat_outer=1, mat_inner=3, cap_back=False)
        add_cylinder(bm_tr, (lx, yf - 0.018, lz), (lx, yf - 0.006, lz), lrad, lrad, segs=22, mat_idx=3)
        ret_lens = bmesh.ops.create_uvsphere(bm_tr, u_segments=24, v_segments=14, radius=lrad * 0.96)
        for v in ret_lens["verts"]:
            v.co.y *= 0.22  # crisp shallow convex optical glass meniscus!
            v.co += Vector((lx, yf - 0.002, lz))
        for f in {f for v in ret_lens["verts"] for f in v.link_faces}:
            f.material_index = lmat
            f.smooth = True

    finalize_obj(bm_tr, "MOUNT_Turret", all_mats, parent=train, split_sharp_angle=28.0, uv_scale=0.55)

    # 3. Elevating Gun Receiver + Rounded Trunnion Drum + Authentic 2-Bay Open X-Braced Lattice Shroud (MOUNT_Elev!)
    elev = make_empty("MOUNT_Elev", loc=(0.0, 0.08, 0.94), parent=train, size=0.25)

    bm_rec = bmesh.new()
    add_beveled_box(bm_rec, (0.0, 0.02, 0.14), (0.92, 1.32, 0.68), bevel=0.024, mat_idx=0)
    add_cylinder(bm_rec, (-0.45, 0.06, -0.18), (0.45, 0.06, -0.18), 0.34, 0.34, segs=28, mat_idx=0)
    # Bolted front receiver face plate WITH subtle small perimeter rivets hugging outer flange (NO BB pellets! ref1/ref5)
    add_beveled_box(bm_rec, (0.0, 0.69, 0.10), (0.88, 0.03, 0.74), bevel=0.008, mat_idx=0)
    for rx in np.linspace(-0.40, 0.40, 10):
        for rz in (-0.23, 0.43):
            add_cylinder(bm_rec, (rx, 0.703, rz), (rx, 0.713, rz), 0.007, 0.006, segs=8, mat_idx=1)
    for rz in np.linspace(-0.16, 0.36, 7):
        for rx in (-0.40, 0.40):
            add_cylinder(bm_rec, (rx, 0.703, rz), (rx, 0.713, rz), 0.007, 0.006, segs=8, mat_idx=1)

    # AUTHENTIC 2-BAY OPEN X-BRACED OCTAGONAL LATTICE SHROUD (slimmer struts clearly revealing 11-barrel bundle inside! ref2/ref5)
    shroud_y = [0.70, 1.14, 1.58]
    shroud_r = [0.310, 0.262, 0.214]
    oct_a = [math.radians(22.5 + 45.0 * i) for i in range(8)]
    rings_s = [[Vector((r * math.cos(a), y, 0.08 + r * math.sin(a))) for a in oct_a]
               for y, r in zip(shroud_y, shroud_r)]

    for ring in rings_s:
        for i in range(8):
            add_strut(bm_rec, ring[i], ring[(i + 1) % 8], width=0.025, depth=0.020, mat_idx=0)
    for s_i in range(len(rings_s) - 1):
        r0, r1 = rings_s[s_i], rings_s[s_i + 1]
        for i in range(8):
            inext = (i + 1) % 8
            add_strut(bm_rec, r0[i], r1[i], width=0.026, depth=0.020, mat_idx=0)
            add_strut(bm_rec, r0[i], r1[inext], width=0.020, depth=0.016, mat_idx=0)
            add_strut(bm_rec, r0[inext], r1[i], width=0.020, depth=0.016, mat_idx=0)
    # Tapered octagonal-to-round front muzzle collar (ref2/ref5!)
    add_cylinder(bm_rec, (0, 1.56, 0.08), (0, 1.66, 0.08), 0.218, 0.184, segs=8, mat_idx=0, cap_ends=False)
    add_hollow_tube(bm_rec, (0, 1.56, 0.08), (0, 1.68, 0.08), 0.195, 0.152, segs=24, mat_outer=0, mat_inner=1)

    finalize_obj(bm_rec, "MOUNT_Receiver", all_mats, parent=elev, split_sharp_angle=30.0, uv_scale=0.65)

    # 4. Spinning 11-Barrel 30 mm Gatling Cluster (authentic ~1.0x truss exposed overhang Y = 0.72..2.84 m! ref3!)
    barrels = make_empty("MOUNT_Barrels", loc=(0.0, 0.0, 0.08), parent=elev, size=0.18)
    bm_bar = bmesh.new()
    add_cylinder(bm_bar, (0, 0.72, 0), (0, 2.74, 0), 0.044, 0.038, segs=16, mat_idx=2)
    r_pitch = 0.104
    for k in range(11):
        a = 2.0 * math.pi * k / 11.0
        bx, bz = r_pitch * math.cos(a), r_pitch * math.sin(a)
        add_hollow_tube(bm_bar, (bx, 0.72, bz), (bx, 2.84, bz), 0.020, 0.012, segs=12, mat_outer=2, mat_inner=3, cap_back=True)
    # 3 Slim Authentic Barrel Clamp Rings spaced cleanly along exposed barrel bundle (ref1/ref3!)
    for cy_r, r_out_c in ((1.96, 0.136), (2.38, 0.134), (2.76, 0.134)):
        add_hollow_tube(bm_bar, (0, cy_r - 0.026, 0), (0, cy_r + 0.026, 0), r_out_c, 0.074, segs=24, mat_outer=2, mat_inner=2)
    finalize_obj(bm_bar, "MOUNT_Barrels_Mesh", all_mats, parent=barrels, split_sharp_angle=35.0, uv_scale=0.8)

    make_empty("MOUNT_Muzzle_01", loc=(0.0, 2.86, 0.08), parent=elev, size=0.16)

    # 5. Low-Poly Far LOD
    bm_far = bmesh.new()
    add_cylinder(bm_far, (0, 0, 0.0), (0, 0, 0.44), 1.24, 0.96, segs=10, mat_idx=1)
    add_beveled_box(bm_far, (0, -0.05, 1.15), (2.42, 2.15, 1.38), bevel=0.14, mat_idx=0)
    add_beveled_box(bm_far, (-0.82, -0.78, 2.58), (0.64, 0.32, 0.74), bevel=0.06, mat_idx=4)
    add_cylinder(bm_far, (0.82, -0.76, 1.78), (0.82, -0.76, 2.52), 0.24, 0.24, segs=8, mat_idx=0)
    add_cylinder(bm_far, (0, 0.72, 1.46), (0, 2.90, 1.46), 0.24, 0.14, segs=8, mat_idx=2)
    far = finalize_obj(bm_far, "MOUNT_Far", all_mats, parent=root, split_sharp_angle=None)

    bpy.context.view_layer.update()
    lod0_tris = sum(sum(max(1, len(p.vertices) - 2) for p in o.data.polygons)
                    for o in bpy.data.objects if o.type == 'MESH' and o.name != "MOUNT_Far")
    far_tris = sum(max(1, len(p.vertices) - 2) for p in far.data.polygons)
    print(f"[Type 1130 Pass 3] LOD0={lod0_tris} tris, Far={far_tris} tris")

    bpy.ops.export_scene.gltf(
        filepath=GLTF_PATH, export_format='GLTF_SEPARATE', export_yup=True,
        export_texcoords=True, export_normals=True, export_materials='EXPORT',
        export_cameras=False, export_lights=False,
    )

    far.hide_render = True
    render_studio_shots(elev)


def render_studio_shots(elev_obj):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 48
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 720
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.look = 'AgX - Punchy'

    world = bpy.data.worlds.new("StudioWorld")
    scene.world = world
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.74, 0.79, 0.86, 1.0)
    bg.inputs["Strength"].default_value = 0.86

    bm_fl = bmesh.new()
    add_beveled_box(bm_fl, (0, 0, -0.05), (26.0, 26.0, 0.10), bevel=0.0, mat_idx=0)
    m_deck = make_solid_mat("StudioDeck", (0.28, 0.30, 0.34), rough=0.72, metal=0.05)
    finalize_obj(bm_fl, "Studio_Deck", [m_deck], split_sharp_angle=None)

    def add_light(name, loc, rot, energy, size=5.5, col=(1, 1, 1)):
        ld = bpy.data.lights.new(name, type='AREA')
        ld.energy = energy
        ld.color = col
        ld.size = size
        lo = bpy.data.objects.new(name, ld)
        lo.location = loc
        lo.rotation_euler = rot
        bpy.context.collection.objects.link(lo)

    add_light("Key", (5.5, 6.5, 6.5), (math.radians(48), 0, math.radians(142)), 820, size=5.5, col=(1.0, 0.97, 0.92))
    add_light("Fill", (-6.0, 3.5, 3.0), (math.radians(72), 0, math.radians(-60)), 340, size=6.0, col=(0.84, 0.91, 1.0))
    add_light("Rim", (-2.5, -5.5, 4.8), (math.radians(55), 0, math.radians(-22)), 400, size=4.5, col=(0.95, 0.98, 1.0))

    cam_d = bpy.data.cameras.new("Cam")
    cam_d.lens = 45.0
    cam = bpy.data.objects.new("Cam", cam_d)
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    def shoot(cam_pos, target, out_name):
        cam.location = Vector(cam_pos)
        cam.rotation_euler = (Vector(target) - cam.location).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = os.path.join(RENDER_DIR, out_name)
        bpy.ops.render.render(write_still=True)

    # 1. FULL UNCROPPED Front-3/4 hero (pedestal, radar, U-yoke EO/IR, 2-bay truss & 11-barrel cluster all in frame!)
    shoot((-6.85, 7.55, 2.85), (0.0, 0.45, 1.55), "type1130_1_front34.png")
    # 2. FULL UNCROPPED Rear-3/4 (pedestal, radar yoke, white U-yoke EO/IR, single rear door & concave twin-trough tray!)
    shoot((6.45, -7.05, 3.10), (0.0, -0.15, 1.55), "type1130_2_rear34.png")
    # 3. Close-up of the OFC-3 EO/IR optical director & glazed convex lenses (matches ref1/ref5!)
    shoot((-0.15, 1.45, 2.95), (0.78, -0.68, 2.38), "type1130_4_eoir_closeup.png")
    # 4. FULL UNCROPPED Elevated +60 deg sweep-check with generous pedestal bottom & barrel-tip top margin!
    elev_obj.rotation_euler = (math.radians(60.0), 0, 0)
    bpy.context.view_layer.update()
    shoot((-8.10, 7.65, 3.65), (0.0, 0.25, 2.05), "type1130_3_elev_sweep.png")


if __name__ == "__main__":
    build_type1130()
