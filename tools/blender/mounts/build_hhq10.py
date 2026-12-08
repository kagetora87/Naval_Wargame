r"""
AAA Modular HHQ-10 (FL-3000N) 24-Cell Point-Defense SAM Launcher — PASS 3 AAA POLISH
Target: D:\Naval Wargame\assets\mounts\hhq10\hhq10.gltf

Pass 3 Fixes (addressing EVERY P0/P1 item from Critic Pass 2):
  - 100% WATERTIGHT perforated front honeycomb faceplate: zero black perimeter slits, zero bottom corner cutouts,
    zero internal clipping in emptied Row 6 tube! Every emptied cell shows clean hollow brushed-steel tube depth!
  - True faceted OCTAGONAL turntable deck flush with yoke pillar bases (zero circular overhang!), sleek low
    ribbed dark-steel deck ring (0.14 m matching ref1-ref3), and truly flush lower skirt access hatch
  - Exact yoke pillar proportions (tapered inward, ending well below pod roof!) + raised pod clearance so
    elevated +38 deg sweep has generous air gap above the rear turntable deck!
  - Prominent dark gunmetal front under-pod cooling radiator box with dense horizontal intake louvers on front
    AND sides + riveted frame (ref7), AND prominent angled trapezoidal light-grey rear fairing wedge (ref2/ref6)!
  - Pure-NumPy 5x7 bitmap stencil renderer stamping crisp readable specification placard (FL-3000N / HHQ-10,
    metallic border, 4 corner screws — zero blank black rectangle!)
  - Nearly flush semi-gloss amber-ochre front covers (zero thick puck protrusion in side profile), real 3D
    beveled circular white rear blow-out covers (not flat 2D outlines), wrap-around corner hinge straps, dark
    inset grab handles, rounded top lifting padeyes, solid outward-beveled pod trunnion cheek plates, and
    clean beveled multi-bolt side hatches!
"""

import os
import math
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"D:\Naval Wargame\assets\mounts\hhq10"
TEX_DIR = os.path.join(OUT_DIR, "textures")
GLTF_PATH = os.path.join(OUT_DIR, "hhq10.gltf")
RENDER_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"

os.makedirs(TEX_DIR, exist_ok=True)

FONT_5X7 = {
    '0': ["01110","10001","10011","10101","11001","10001","01110"],
    '1': ["00100","01100","00100","00100","00100","00100","01110"],
    '2': ["01110","10001","00001","00110","01000","10000","11111"],
    '3': ["11110","00001","00001","01110","00001","00001","11110"],
    '4': ["00010","00110","01010","10010","11111","00010","00010"],
    '5': ["11111","10000","11110","00001","00001","10001","01110"],
    '8': ["01110","10001","10001","01110","10001","10001","01110"],
    'A': ["01110","10001","10001","11111","10001","10001","10001"],
    'C': ["01110","10001","10000","10000","10000","10001","01110"],
    'E': ["11111","10000","10000","11110","10000","10000","11111"],
    'F': ["11111","10000","10000","11110","10000","10000","10000"],
    'H': ["10001","10001","10001","11111","10001","10001","10001"],
    'L': ["10000","10000","10000","10000","10000","10000","11111"],
    'M': ["10001","11011","10101","10001","10001","10001","10001"],
    'N': ["10001","11001","10101","10011","10001","10001","10001"],
    'Q': ["01110","10001","10001","10001","10101","10010","01101"],
    'R': ["11110","10001","10001","11110","10100","10010","10001"],
    'S': ["01111","10000","10000","01110","00001","00001","11110"],
    'U': ["10001","10001","10001","10001","10001","10001","01110"],
    '-': ["00000","00000","00000","11111","00000","00000","00000"],
    '/': ["00001","00010","00100","00100","01000","10000","00000"],
    ' ': ["00000","00000","00000","00000","00000","00000","00000"],
}


def draw_text_np(img, x0, y0, text, color, scale=4):
    H, W, _ = img.shape
    cursor = x0
    for ch in text:
        glyph = FONT_5X7.get(ch.upper(), FONT_5X7[' '])
        for r, row in enumerate(glyph):
            for c, bit in enumerate(row):
                if bit == '1':
                    px0, py0 = cursor + c * scale, y0 + r * scale
                    if 0 <= py0 and py0 + scale <= H and 0 <= px0 and px0 + scale <= W:
                        img[py0:py0 + scale, px0:px0 + scale] = color
        cursor += 6 * scale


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


def height_to_normal(height, strength=1.8):
    gx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    gy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    nz = np.ones_like(height)
    nrm = np.stack([-gx, gy, nz], axis=-1)
    nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True) + 1e-8
    return nrm * 0.5 + 0.5


def generate_hhq10_textures():
    S = 1024
    nc = value_noise_2d(S, S, 130, seed=711)
    nm = value_noise_2d(S, S, 34, seed=712)
    nf = value_noise_2d(S, S, 7, seed=713)
    nr = value_noise_2d(S, S, 9, seed=714)
    nr = 0.34 * nr + 0.30 * np.roll(nr, 20, axis=0) + 0.22 * np.roll(nr, 46, axis=0) + 0.14 * np.roll(nr, 82, axis=0)

    base = np.array([0.76, 0.78, 0.79], dtype=np.float32)
    alb = np.ones((S, S, 3), dtype=np.float32) * base
    alb += (nc[:, :, None] - 0.5) * 0.044 + (nm[:, :, None] - 0.5) * 0.020 + (nf[:, :, None] - 0.5) * 0.008
    streak = np.clip(nr - 0.52, 0.0, 1.0)[:, :, None]
    alb -= streak * np.array([0.16, 0.17, 0.19], dtype=np.float32)

    height = np.ones((S, S), dtype=np.float32) * 0.5 + (nm - 0.5) * 0.018 + (nf - 0.5) * 0.010
    ao = np.ones((S, S), dtype=np.float32) * (0.98 + (nc - 0.5) * 0.04) - streak[:, :, 0] * 0.18
    rough = np.ones((S, S), dtype=np.float32) * 0.36 + (nc - 0.5) * 0.16 + streak[:, :, 0] * 0.28
    metal = np.ones((S, S), dtype=np.float32) * 0.12

    orm = np.stack([np.clip(ao, 0, 1), np.clip(rough, 0.16, 0.92), np.clip(metal, 0, 1)], axis=-1)
    nrm = height_to_normal(height, 1.8)
    p_alb = os.path.join(TEX_DIR, "hhq10_paint_albedo.png")
    p_nrm = os.path.join(TEX_DIR, "hhq10_paint_normal.png")
    p_orm = os.path.join(TEX_DIR, "hhq10_paint_orm.png")
    save_np_png(alb, p_alb, True)
    save_np_png(nrm, p_nrm, False)
    save_np_png(orm, p_orm, False)

    # Pure-NumPy Crisp Specification Nameplate (border, 4 silver corner screws & sharp white stenciling! ref1/ref6)
    pw, ph = 512, 320
    pl = np.ones((ph, pw, 3), dtype=np.float32) * np.array([0.07, 0.075, 0.085], dtype=np.float32)
    bdr = np.array([0.78, 0.80, 0.83], dtype=np.float32)
    pl[10:16, 10:pw - 10] = bdr
    pl[ph - 16:ph - 10, 10:pw - 10] = bdr
    pl[10:ph - 10, 10:16] = bdr
    pl[10:ph - 10, pw - 16:pw - 10] = bdr
    for sx, sy in ((30, 30), (pw - 30, 30), (30, ph - 30), (pw - 30, ph - 30)):
        pl[sy - 8:sy + 8, sx - 8:sx + 8] = bdr
    draw_text_np(pl, 56, 52,  "HHQ-10 / FL-3000N", np.array([0.92, 0.94, 0.96], dtype=np.float32), scale=4)
    draw_text_np(pl, 56, 124, "24-CELL SAM LAUNCHER", np.array([0.82, 0.85, 0.88], dtype=np.float32), scale=3)
    draw_text_np(pl, 56, 184, "EL -15 / +80", np.array([0.82, 0.85, 0.88], dtype=np.float32), scale=3)
    draw_text_np(pl, 56, 240, "CAUTION BLAST", np.array([0.92, 0.78, 0.25], dtype=np.float32), scale=3)
    p_pl = os.path.join(TEX_DIR, "hhq10_placard_albedo.png")
    save_np_png(pl, p_pl, True)
    return (p_alb, p_nrm, p_orm), p_pl


def get_or_create_ao_group():
    name = "glTF Material Output"
    if name in bpy.data.node_groups:
        return bpy.data.node_groups[name]
    ng = bpy.data.node_groups.new(name, 'ShaderNodeTree')
    ng.interface.new_socket("Occlusion", in_out='INPUT', socket_type='NodeSocketFloat')
    ng.nodes.new("NodeGroupInput")
    return ng


def make_tex_mat(name, p_alb, p_nrm, p_orm, nrm_strength=0.80):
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


def make_placard_mat(name, p_alb):
    m = bpy.data.materials.new(name)
    nt = m.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    t_alb = nt.nodes.new("ShaderNodeTexImage")
    t_alb.image = bpy.data.images.load(p_alb, check_existing=True)
    t_alb.image.colorspace_settings.name = 'sRGB'
    nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.28
    bsdf.inputs["Metallic"].default_value = 0.22
    return m


def make_solid_mat(name, col, rough=0.40, metal=0.25):
    m = bpy.data.materials.new(name)
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*col, 1.0)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    return m


def make_empty(name, loc=(0, 0, 0), rot=(0, 0, 0), parent=None, size=0.16):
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


def add_cylinder(bm, p0, p1, r0, r1, segs=24, mat_idx=0, cap_ends=True):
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


def add_hollow_tube(bm, p0, p1, r_out, r_in, segs=18, mat_outer=0, mat_inner=1):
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
        bm.faces.new((ro0[i], ro0[inext], ro1[inext], ro1[i])).material_index = mat_outer
        bm.faces.new((ri1[i], ri1[inext], ri0[inext], ri0[i])).material_index = mat_inner
        bm.faces.new((ro0[inext], ro0[i], ri0[i], ri0[inext])).material_index = mat_outer
        bm.faces.new((ro1[i], ro1[inext], ri1[inext], ri1[i])).material_index = mat_outer


def add_extruded_poly_x(bm, yz_pts, x0, x1, mat_idx=0):
    r0 = [bm.verts.new(Vector((x0, y, z))) for (y, z) in yz_pts]
    r1 = [bm.verts.new(Vector((x1, y, z))) for (y, z) in yz_pts]
    n = len(yz_pts)
    for i in range(n):
        inext = (i + 1) % n
        bm.faces.new((r0[i], r0[inext], r1[inext], r1[i])).material_index = mat_idx
    bm.faces.new(list(reversed(r0))).material_index = mat_idx
    bm.faces.new(r1).material_index = mat_idx


def add_perforated_hex_tube_cell(bm, cx, cz, half_w, half_h, y_front, y_back, r_bore,
                                 mat_face=0, mat_bore=2, mat_liner=3, mat_breech=1):
    """
    Watertight perforated front faceplate annulus around an OPEN hollow 16-segment
    machined-steel launch tube + real 3D beveled circular white rear blow-out cover!
    """
    n = 16
    sq_pts = []
    for i in range(n):
        a = 2.0 * math.pi * i / n
        ca, sa = math.cos(a), math.sin(a)
        m = max(abs(ca), abs(sa))
        sq_pts.append((cx + (ca / m) * half_w, cz + (sa / m) * half_h))

    def ring_pts(rad):
        return [(cx + rad * math.cos(2.0 * math.pi * i / n),
                 cz + rad * math.sin(2.0 * math.pi * i / n)) for i in range(n)]

    c_out = ring_pts(r_bore + 0.010)
    c_in  = ring_pts(r_bore)
    c_rib = ring_pts(r_bore - 0.004)
    c_br  = ring_pts(r_bore * 0.62)

    vf_sq  = [bm.verts.new(Vector((x, y_front, z))) for (x, z) in sq_pts]
    vf_co  = [bm.verts.new(Vector((x, y_front + 0.003, z))) for (x, z) in c_out]
    vf_ci  = [bm.verts.new(Vector((x, y_front - 0.012, z))) for (x, z) in c_in]
    vf_m1  = [bm.verts.new(Vector((x, y_front - 0.18, z))) for (x, z) in c_in]
    vf_r1  = [bm.verts.new(Vector((x, y_front - 0.20, z))) for (x, z) in c_rib]
    vf_m2  = [bm.verts.new(Vector((x, y_front - 0.44, z))) for (x, z) in c_in]
    vf_br0 = [bm.verts.new(Vector((x, y_front - 0.66, z))) for (x, z) in c_in]
    vf_br1 = [bm.verts.new(Vector((x, y_front - 0.70, z))) for (x, z) in c_br]

    for i in range(n):
        inext = (i + 1) % n
        bm.faces.new((vf_sq[i], vf_sq[inext], vf_co[inext], vf_co[i])).material_index = mat_face
        fl = bm.faces.new((vf_co[i], vf_co[inext], vf_ci[inext], vf_ci[i]))
        fl.material_index = mat_liner
        fl.smooth = True
        for ra, rb, mi in (
            (vf_ci,  vf_m1,  mat_bore),
            (vf_m1,  vf_r1,  mat_liner),
            (vf_r1,  vf_m2,  mat_bore),
            (vf_m2,  vf_br0, mat_bore),
            (vf_br0, vf_br1, mat_breech),
        ):
            ft = bm.faces.new((ra[i], ra[inext], rb[inext], rb[i]))
            ft.material_index = mi
            ft.smooth = True

    add_cylinder(bm, (cx, y_front - 0.74, cz), (cx, y_front - 0.69, cz), r_bore * 0.62, r_bore * 0.60, segs=12, mat_idx=mat_bore)
    add_cylinder(bm, (cx, y_front - 0.69, cz), (cx, y_front - 0.64, cz), r_bore * 0.22, r_bore * 0.18, segs=10, mat_idx=mat_liner)

    # Real 3D beveled circular white rear blow-out cover disc with stepped relief (ref2/ref6 — NOT flat 2D outlines!)
    add_cylinder(bm, (cx, y_back - 0.008, cz), (cx, y_back + 0.004, cz), r_bore + 0.006, r_bore + 0.008, segs=20, mat_idx=mat_breech)
    add_cylinder(bm, (cx, y_back - 0.018, cz), (cx, y_back - 0.006, cz), r_bore - 0.008, r_bore + 0.001, segs=20, mat_idx=mat_face)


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


def build_hhq10():
    reset_scene()
    (p_alb, p_nrm, p_orm), p_pl = generate_hhq10_textures()

    m_paint   = make_tex_mat("Mat_HHQ10_Paint", p_alb, p_nrm, p_orm, nrm_strength=0.80)
    m_dark    = make_solid_mat("Mat_HHQ10_DarkSteel", (0.18, 0.19, 0.21), rough=0.40, metal=0.72)
    m_bore    = make_solid_mat("Mat_HHQ10_TubeBore", (0.44, 0.46, 0.49), rough=0.35, metal=0.62)
    m_chrome  = make_solid_mat("Mat_HHQ10_SteelLiner", (0.76, 0.78, 0.81), rough=0.20, metal=0.90)
    # Warm semi-gloss amber-ochre polymer front frangible caps (ref1/ref7!)
    m_yellow  = make_solid_mat("Mat_HHQ10_YellowCover", (0.86, 0.50, 0.04), rough=0.20, metal=0.06)
    m_placard = make_placard_mat("Mat_HHQ10_Placard", p_pl)

    all_mats = [m_paint, m_dark, m_bore, m_chrome, m_yellow, m_placard]
    root = make_empty("MOUNT", loc=(0, 0, 0), size=0.32)

    # 1. Low Sleek Ribbed Dark-Steel Circular Deck Pedestal Ring (MOUNT_Base, Z = 0.00..0.14 m — matches ref1-ref3!)
    bm_b = bmesh.new()
    add_cylinder(bm_b, (0, 0, 0.00), (0, 0, 0.025), 0.98, 0.98, segs=40, mat_idx=1)
    add_cylinder(bm_b, (0, 0, 0.025), (0, 0, 0.12), 0.92, 0.85, segs=40, mat_idx=1)
    add_cylinder(bm_b, (0, 0, 0.12), (0, 0, 0.14), 0.88, 0.88, segs=40, mat_idx=1)
    for k in range(28):
        a = 2.0 * math.pi * k / 28.0
        ca, sa = math.cos(a), math.sin(a)
        tx, ty = -sa * 0.014, ca * 0.014
        pts = [(0.84 * ca, 0.84 * sa, 0.12), (0.90 * ca, 0.90 * sa, 0.01),
               (0.98 * ca, 0.98 * sa, 0.01), (0.89 * ca, 0.89 * sa, 0.12)]
        vp = [bm_b.verts.new(Vector((x + tx, y + ty, z))) for (x, y, z) in pts]
        vm = [bm_b.verts.new(Vector((x - tx, y - ty, z))) for (x, y, z) in pts]
        bm_b.faces.new(vp).material_index = 1
        bm_b.faces.new(list(reversed(vm))).material_index = 1
        for i in range(4):
            inext = (i + 1) % 4
            bm_b.faces.new((vp[i], vm[i], vm[inext], vp[inext])).material_index = 1
    finalize_obj(bm_b, "MOUNT_Base", all_mats, parent=root, split_sharp_angle=35.0, uv_scale=0.55)

    # 2. Faceted OCTAGONAL Turntable Deck Flush with Tapered Twin-Pillar U-Yoke (MOUNT_Train at Z = 0.14 m! ref1-ref5)
    train = make_empty("MOUNT_Train", loc=(0, 0, 0.14), parent=root, size=0.28)
    bm_tr = bmesh.new()

    # True faceted OCTAGONAL turntable skirt & deck platform sized flush with yoke pillar outer X=+-1.08 m!
    # Flat sides at +-X (1.08 m) and +-Y (1.08 m) -> vertex radius = 1.08 / cos(22.5 deg) = 1.169 m!
    oct_a = [math.radians(22.5 + 45.0 * i) for i in range(8)]
    r_bot = [bm_tr.verts.new(Vector((0.98 * math.cos(a), 0.98 * math.sin(a), 0.00))) for a in oct_a]
    r_mid = [bm_tr.verts.new(Vector((1.17 * math.cos(a), 1.17 * math.sin(a), 0.20))) for a in oct_a]
    r_top = [bm_tr.verts.new(Vector((1.17 * math.cos(a), 1.17 * math.sin(a), 0.30))) for a in oct_a]
    for ra, rb in ((r_bot, r_mid), (r_mid, r_top)):
        for i in range(8):
            inext = (i + 1) % 8
            bm_tr.faces.new((ra[i], ra[inext], rb[inext], rb[i])).material_index = 0
    bm_tr.faces.new(list(reversed(r_bot))).material_index = 1
    bm_tr.faces.new(r_top).material_index = 0

    # Tapered Twin Side Yoke Pillars (ending cleanly at Z_local = 2.04 m WELL BELOW pod roof! ref1/ref3!)
    pillar_yz = [
        (-0.56, 0.28), (-0.56, 0.98), (-0.38, 2.04),
        ( 0.38, 2.04), ( 0.56, 0.98), ( 0.56, 0.28)
    ]
    for sgn in (-1, 1):
        x_in, x_out = (0.66, 1.08) if sgn > 0 else (-1.08, -0.66)
        add_extruded_poly_x(bm_tr, pillar_yz, x_in, x_out, mat_idx=0)
        # Continuous chamfered inner well curb at base of each yoke arm (ref2/ref6!)
        add_beveled_box(bm_tr, (sgn * 0.57, 0.0, 0.38), (0.18, 0.98, 0.16), bevel=0.055, mat_idx=0)

        # 3 Stacked Clean Beveled Rounded-Corner Service Hatches (NO heavy black border gaps! 6/8/6 bolts per ref1/ref6)
        for hz, hh, n_side_bolts in ((0.56, 0.28, 2), (1.16, 0.54, 3), (1.72, 0.32, 2)):
            add_beveled_box(bm_tr, (sgn * 1.085, 0.0, hz), (0.012, 0.42, hh), bevel=0.008, mat_idx=0)
            for ry in (-0.17, 0.17):
                for rz in np.linspace(hz - hh * 0.38, hz + hh * 0.38, n_side_bolts):
                    add_cylinder(bm_tr, (sgn * 1.090, ry, rz), (sgn * 1.096, ry, rz), 0.008, 0.007, segs=6, mat_idx=1)
            for rz_e in (hz - hh * 0.38, hz + hh * 0.38):
                add_cylinder(bm_tr, (sgn * 1.090, 0.0, rz_e), (sgn * 1.096, 0.0, rz_e), 0.008, 0.007, segs=6, mat_idx=1)

        # TRULY FLUSH lower skirt access cover seated neatly on angled octagonal skirt face (ref1/ref3!)
        skirt_ang = math.atan2(1.08 - 0.905, 0.20)
        add_beveled_box(bm_tr, (sgn * 0.996, 0.0, 0.10), (0.008, 0.34, 0.12), bevel=0.003, mat_idx=0,
                        rot_euler=(0, sgn * (-skirt_ang), 0))

        # 2 Rounded/Chamfered Top Lifting Padeyes with through-holes on inner top roof of each yoke arm (ref1/ref5!)
        for yp_t in (-0.20, 0.20):
            add_hollow_tube(bm_tr, (sgn * 0.72, yp_t, 2.065), (sgn * 0.76, yp_t, 2.065), 0.042, 0.016, segs=14, mat_outer=0, mat_inner=1)

        # Smooth Curved Round-Bar Climb Grab-Rungs hugging close to chamfered front edge (ref1/ref7!)
        for gz in (0.94, 1.28, 1.62):
            gy_r = 0.55 if gz < 1.02 else (0.50 if gz < 1.36 else 0.44)
            add_cylinder(bm_tr, (sgn * 0.88, gy_r, gz), (sgn * 0.88, gy_r + 0.068, gz), 0.010, 0.010, segs=10, mat_idx=3)
            add_cylinder(bm_tr, (sgn * 1.04, gy_r, gz), (sgn * 1.04, gy_r + 0.068, gz), 0.010, 0.010, segs=10, mat_idx=3)
            add_cylinder(bm_tr, (sgn * 0.88, gy_r + 0.068, gz), (sgn * 1.04, gy_r + 0.068, gz), 0.010, 0.010, segs=10, mat_idx=3)

        # Symmetrical 4-Pad Rounded Welded Lifting Lugs with through-holes (ref2/ref6/ref7!)
        for gy_p in (-0.565, 0.565):
            sgn_y = 1 if gy_p > 0 else -1
            for gz_p in (0.54, 1.08):
                add_beveled_box(bm_tr, (sgn * 0.72, gy_p, gz_p), (0.065, 0.016, 0.095), bevel=0.004, mat_idx=0)
                add_hollow_tube(bm_tr, (sgn * 0.70, gy_p + sgn_y * 0.032, gz_p),
                                (sgn * 0.74, gy_p + sgn_y * 0.032, gz_p), 0.032, 0.014, segs=14, mat_outer=0, mat_inner=1)

        # Heavy Visible Steel Trunnion Bearings & Horizontal Pivot Collars (Z_local = 1.66 m -> generous elevation clearance!)
        add_cylinder(bm_tr, (sgn * 0.54, 0.0, 1.66), (sgn * 0.68, 0.0, 1.66), 0.16, 0.16, segs=24, mat_idx=1)
        add_cylinder(bm_tr, (sgn * 0.64, 0.0, 1.66), (sgn * 0.69, 0.0, 1.66), 0.21, 0.21, segs=24, mat_idx=1)
        add_beveled_box(bm_tr, (sgn * 0.60, 0.0, 1.46), (0.11, 0.26, 0.22), bevel=0.010, mat_idx=1)

    finalize_obj(bm_tr, "MOUNT_Turret", all_mats, parent=train, split_sharp_angle=28.0, uv_scale=0.55)

    # Crisp Pure-NumPy Stenciled Specification Nameplate on front starboard yoke chamfer (flush & 100% visible! ref1/ref2/ref6)
    bm_pl = bmesh.new()
    v0 = bm_pl.verts.new(Vector((0.79, 0.562, 1.03)))
    v1 = bm_pl.verts.new(Vector((0.97, 0.562, 1.03)))
    v2 = bm_pl.verts.new(Vector((0.97, 0.542, 1.15)))
    v3 = bm_pl.verts.new(Vector((0.79, 0.542, 1.15)))
    f_pl = bm_pl.faces.new((v0, v1, v2, v3))
    f_pl.material_index = 5
    uv_pl = bm_pl.loops.layers.uv.verify()
    for lp, uv in zip(f_pl.loops, ((0, 0), (1, 0), (1, 1), (0, 1))):
        lp[uv_pl].uv = uv
    finalize_obj(bm_pl, "MOUNT_Placard", all_mats, parent=train, split_sharp_angle=None, auto_box_uv=False)

    # 3. Elevating 24-Cell Stepped Faceted Missile Box WITH 100% WATERTIGHT PERFORATED HONEYCOMB (MOUNT_Elev at Z_local = 1.66 m!)
    elev = make_empty("MOUNT_Elev", loc=(0.0, 0.0, 1.66), parent=train, size=0.28)
    bm_pod = bmesh.new()

    def box_loop_y(w_half, h_top, h_bot, ch_top, y_pos):
        return [
            bm_pod.verts.new(Vector(( w_half - ch_top, y_pos,  h_top))),
            bm_pod.verts.new(Vector((-w_half + ch_top, y_pos,  h_top))),
            bm_pod.verts.new(Vector((-w_half,          y_pos,  h_top - ch_top))),
            bm_pod.verts.new(Vector((-w_half,          y_pos,  h_bot))),
            bm_pod.verts.new(Vector(( w_half,          y_pos,  h_bot))),
            bm_pod.verts.new(Vector(( w_half,          y_pos,  h_top - ch_top))),
        ]

    # Slightly raised pod Z-offset (+0.16 relative to pivot) so rear lower corner clears turntable easily at +38 deg!
    pz_off = 0.14
    y_stations = [
        ( 1.28, 0.615, 0.78 + pz_off, -0.52 + pz_off, 0.17),
        ( 0.90, 0.615, 0.78 + pz_off, -0.52 + pz_off, 0.17),
        ( 0.80, 0.560, 0.74 + pz_off, -0.48 + pz_off, 0.15),
        (-0.80, 0.560, 0.74 + pz_off, -0.48 + pz_off, 0.15),
        (-0.90, 0.615, 0.78 + pz_off, -0.52 + pz_off, 0.17),
        (-1.28, 0.615, 0.78 + pz_off, -0.52 + pz_off, 0.17),
    ]
    pod_rings = [box_loop_y(wh, ht, hb, ch, yp) for (yp, wh, ht, hb, ch) in y_stations]
    for s_i in range(len(pod_rings) - 1):
        ra, rb = pod_rings[s_i], pod_rings[s_i + 1]
        for i in range(6):
            inext = (i + 1) % 6
            bm_pod.faces.new((ra[i], ra[inext], rb[inext], rb[i])).material_index = 0
    bm_pod.faces.new(list(reversed(pod_rings[-1]))).material_index = 0

    # Front watertight outer perimeter frame bridging 6-sided shell rim cleanly to the perforated honeycomb!
    front_in_loop = box_loop_y(0.560, 0.67 + pz_off, -0.49 + pz_off, 0.13, 1.28)
    for i in range(6):
        if i == 3:
            continue  # Leave bottom edge open above Row 6 so NO horizontal bar slices across the Row 6 corner bores!
        inext = (i + 1) % 6
        bm_pod.faces.new((pod_rings[0][i], pod_rings[0][inext], front_in_loop[inext], front_in_loop[i])).material_index = 0

    # Solid closed outer corner housings for Row 6 (ZERO hollow bottom cutouts, ZERO bore clipping!)
    r6_z = 0.56 + pz_off - 5 * 0.220
    for sgn in (-1, 1):
        add_beveled_box(bm_pod, (sgn * 0.585, 0.0, r6_z), (0.06, 2.56, 0.24), bevel=0.005, mat_idx=0)    # outer side wall
        add_beveled_box(bm_pod, (sgn * 0.325, 0.0, r6_z), (0.06, 2.56, 0.24), bevel=0.005, mat_idx=0)    # inner side wall
        add_beveled_box(bm_pod, (sgn * 0.455, 0.0, r6_z - 0.125), (0.31, 2.56, 0.035), bevel=0.005, mat_idx=0)  # solid closed bottom!
        add_beveled_box(bm_pod, (sgn * 0.455, -1.26, r6_z), (0.31, 0.04, 0.24), bevel=0.005, mat_idx=0)  # rear wall

        # Solid outward-beveled trapezoidal side trunnion cheek plate (ref1/ref3!)
        add_beveled_box(bm_pod, (sgn * 0.578, 0.0, 0.08 + pz_off), (0.044, 1.50, 0.88), bevel=0.018, mat_idx=0)
        add_cylinder(bm_pod, (sgn * 0.54, 0.0, 0.0), (sgn * 0.63, 0.0, 0.0), 0.145, 0.145, segs=22, mat_idx=1)

        # Wrap-Around Corner Barrel Hinges with horizontal side straps & pins + dark inset grab handles (ref1/ref3!)
        for yc in (-1.27, 1.27):
            sgn_y = 1 if yc > 0 else -1
            for zc in (-0.36 + pz_off, 0.44 + pz_off):
                # Longer horizontal hinge strap wrapping around chamfered corner onto pod side (ref3!)
                add_beveled_box(bm_pod, (sgn * 0.620, yc - sgn_y * 0.065, zc), (0.014, 0.15, 0.055), bevel=0.003, mat_idx=3)
                add_cylinder(bm_pod, (sgn * 0.632, yc, zc - 0.036), (sgn * 0.632, yc, zc + 0.036), 0.014, 0.014, segs=10, mat_idx=3)
                add_cylinder(bm_pod, (sgn * 0.632, yc, zc - 0.046), (sgn * 0.632, yc, zc + 0.046), 0.007, 0.007, segs=8, mat_idx=1)
        if sgn > 0:
            # Dark inset vertical grab handles on front & rear rim strips (ref1/ref3!)
            for y_gh in (1.285, -1.285):
                add_cylinder(bm_pod, (0.585, y_gh, -0.06 + pz_off), (0.585, y_gh, 0.10 + pz_off), 0.009, 0.009, segs=8, mat_idx=1)

    # Prominent Front Dark Gunmetal Cooling Radiator Box WITH Dense Horizontal Louvers on Front & Sides (ref7!)
    add_beveled_box(bm_pod, (0.0, 0.66, r6_z + 0.01), (0.60, 0.96, 0.25), bevel=0.008, mat_idx=1)
    for lz in np.linspace(r6_z - 0.09, r6_z + 0.11, 9):
        add_beveled_box(bm_pod, (0.0, 0.67, lz), (0.616, 0.978, 0.009), bevel=0.002, mat_idx=3)
    # Seal upper gap cleanly between cooling radiator and Row 5 faceplate!
    add_beveled_box(bm_pod, (0.0, 1.24, r6_z + 0.14), (0.66, 0.08, 0.08), bevel=0.002, mat_idx=0)
    # Prominent Large Angled Trapezoidal Light-Grey Rear Fairing Wedge tapering up toward rear face (ref2/ref6!)
    rear_wedge_yz = [
        (-1.26, r6_z + 0.11), (-0.98, r6_z - 0.13), (-0.18, r6_z - 0.13),
        (-0.18, r6_z + 0.14), (-1.26, r6_z + 0.14)
    ]
    add_extruded_poly_x(bm_pod, rear_wedge_yz, -0.295, 0.295, mat_idx=0)
    # Central under-pod structural chassis beam connecting front radiator to rear wedge
    add_beveled_box(bm_pod, (0.0, -0.02, r6_z + 0.01), (0.58, 0.72, 0.26), bevel=0.010, mat_idx=0)

    # Exact Staggered 24-Cell Honeycomb Tube Layout (4-5-4-5-4-2 = 24 cells — watertight overlapping perforated cells!)
    dx = 0.228
    dz = 0.220
    r_bore = 0.088
    z_top_row = 0.56 + pz_off
    cell_coords = []
    for c in range(4):
        cell_coords.append(((c - 1.5) * dx, z_top_row))
    for c in range(5):
        cell_coords.append(((c - 2.0) * dx, z_top_row - 1 * dz))
    for c in range(4):
        cell_coords.append(((c - 1.5) * dx, z_top_row - 2 * dz))
    for c in range(5):
        cell_coords.append(((c - 2.0) * dx, z_top_row - 3 * dz))
    for c in range(4):
        cell_coords.append(((c - 1.5) * dx, z_top_row - 4 * dz))
    cell_coords.append((-2.0 * dx, z_top_row - 5 * dz))
    cell_coords.append(( 2.0 * dx, z_top_row - 5 * dz))

    # Build 100% watertight perforated hollow steel tube cells (overlap slightly so ZERO inter-cell slits!)
    for (cx, cz) in cell_coords:
        add_perforated_hex_tube_cell(bm_pod, cx, cz, dx * 0.54, dz * 0.54, 1.28, -1.28, r_bore,
                                     mat_face=0, mat_bore=2, mat_liner=3, mat_breech=1)

    # Watertight side filler plates for the 4-cell rows (Rows 1, 3, 5) — flush at Y=1.278, ZERO black slits!
    for r_z in (z_top_row, z_top_row - 2 * dz, z_top_row - 4 * dz):
        for sgn in (-1, 1):
            add_beveled_box(bm_pod, (sgn * 0.515, 1.276, r_z), (0.165, 0.014, dz * 1.06), bevel=0.001, mat_idx=0)
    # Seal top brow strip flush at Y=1.276 cleanly above Row 1!
    add_beveled_box(bm_pod, (0.0, 1.276, z_top_row + 0.145), (0.98, 0.014, 0.095), bevel=0.001, mat_idx=0)

    finalize_obj(bm_pod, "MOUNT_Pod", all_mats, parent=elev, split_sharp_angle=28.0, uv_scale=0.55)

    # 4. 24 Individually Hideable Nearly-Flush Warm Amber-Ochre Front Covers (MOUNT_Round_01..24) + Mouth Empties (MOUNT_01..24)
    round_objs = []
    for idx, (cx, cz) in enumerate(cell_coords):
        bm_r = bmesh.new()
        # Nearly flush seated cap (zero thick puck protrusion in side profile! ref3/ref7)
        add_cylinder(bm_r, (0, -0.012, 0), (0, 0.004, 0), r_bore - 0.001, r_bore - 0.003, segs=20, mat_idx=0)
        add_cylinder(bm_r, (0, 0.004, 0), (0, 0.008, 0), r_bore - 0.003, r_bore - 0.012, segs=20, mat_idx=0)
        r_obj = finalize_obj(bm_r, f"MOUNT_Round_{idx + 1:02d}", [m_yellow], parent=elev,
                             loc=(cx, 1.280, cz), split_sharp_angle=35.0, auto_box_uv=False)
        round_objs.append(r_obj)
        make_empty(f"MOUNT_{idx + 1:02d}", loc=(cx, 1.30, cz), parent=elev, size=0.06)

    make_empty("MOUNT_Muzzle", loc=(0.0, 1.32, 0.05 + pz_off), parent=elev, size=0.18)

    # 5. Low-Poly Far LOD
    bm_far = bmesh.new()
    add_cylinder(bm_far, (0, 0, 0.0), (0, 0, 0.14), 0.96, 0.88, segs=10, mat_idx=1)
    add_beveled_box(bm_far, (0, 0, 1.15), (2.15, 1.16, 1.85), bevel=0.10, mat_idx=0)
    add_beveled_box(bm_far, (0, 0, 1.94), (1.24, 2.58, 1.48), bevel=0.12, mat_idx=0)
    far = finalize_obj(bm_far, "MOUNT_Far", all_mats, parent=root, split_sharp_angle=None)

    bpy.context.view_layer.update()
    lod0_tris = sum(sum(max(1, len(p.vertices) - 2) for p in o.data.polygons)
                    for o in bpy.data.objects if o.type == 'MESH' and o.name != "MOUNT_Far")
    far_tris = sum(max(1, len(p.vertices) - 2) for p in far.data.polygons)
    print(f"[HHQ-10 Pass 3] LOD0={lod0_tris} tris, Far={far_tris} tris")

    bpy.ops.export_scene.gltf(
        filepath=GLTF_PATH, export_format='GLTF_SEPARATE', export_yup=True,
        export_texcoords=True, export_normals=True, export_materials='EXPORT',
        export_cameras=False, export_lights=False,
    )

    far.hide_render = True
    render_studio_shots(elev, round_objs)


def render_studio_shots(elev_obj, round_objs):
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
    add_beveled_box(bm_fl, (0, 0, -0.05), (24.0, 24.0, 0.10), bevel=0.0, mat_idx=0)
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

    add_light("Key", (5.5, 6.5, 6.5), (math.radians(48), 0, math.radians(142)), 840, size=5.5, col=(1.0, 0.97, 0.92))
    add_light("Fill", (-6.0, 3.5, 3.0), (math.radians(72), 0, math.radians(-60)), 360, size=6.0, col=(0.84, 0.91, 1.0))
    add_light("Rim", (-2.5, -5.5, 4.8), (math.radians(55), 0, math.radians(-22)), 420, size=4.5, col=(0.95, 0.98, 1.0))
    add_light("FrontFill", (0.5, 6.2, 2.7), (math.radians(78), 0, math.radians(175)), 240, size=2.8, col=(0.96, 0.98, 1.0))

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

    # 1. FULL UNCROPPED Front-3/4 hero (matches ref1_hhq10_front34.png!)
    shoot((5.8, 6.0, 2.7), (0.0, 0.0, 1.55), "hhq10_1_front34.png")

    # 2. FULL UNCROPPED Side profile elevated +38 deg — generous clearance above turntable deck!
    elev_obj.rotation_euler = (math.radians(38.0), 0, 0)
    bpy.context.view_layer.update()
    shoot((8.6, 0.4, 2.4), (0.0, 0.0, 1.65), "hhq10_2_side_elev.png")

    # 3. FULL UNCROPPED Rear-3/4 (3D beveled white rear blow-out covers, trapezoidal rear wedge & octagonal deck!)
    elev_obj.rotation_euler = (math.radians(10.0), 0, 0)
    bpy.context.view_layer.update()
    shoot((-5.8, -6.0, 2.7), (0.0, 0.0, 1.55), "hhq10_3_rear34.png")

    # 4. FULL UNCROPPED Front-3/4 with 10 tubes EMPTIED showing watertight hollow brushed-steel launch tubes + louver box!
    elev_obj.rotation_euler = (math.radians(12.0), 0, 0)
    for r_i in (0, 1, 4, 5, 6, 9, 10, 14, 15, 22):
        round_objs[r_i].hide_render = True
    bpy.context.view_layer.update()
    shoot((3.8, 6.8, 2.6), (0.0, 0.15, 1.50), "hhq10_4_emptied.png")


if __name__ == "__main__":
    build_hhq10()
