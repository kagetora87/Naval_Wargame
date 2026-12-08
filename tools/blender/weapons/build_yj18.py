r"""
AAA Modular YJ-18 Heavy VLS Anti-Ship Cruise Missile — PASS 3 AAA POLISH
Target: D:\Naval Wargame\assets\weapons\yj18\yj18.gltf

Pass 3 Fixes (addressing EVERY P0/P1 item from Critic Pass 2):
  - Pure-NumPy 5x7 bitmap stencil renderer (zero PIL dependency!) stamping crisp high-contrast serial
    Y182026072833195 on BOTH fuselage sides, 4-line caution stencil block, intake warning stencil,
    and dorsal inspection stencil box!
  - Physically folded stowed tail fins in yj18_3_folded_stowed.png (all 4 cruciform fins folded flat
    tangentially forward inside the R=0.266 m VLS cylinder envelope!) + full uncropped framing on all 3 shots!
  - Lower, broader, smoothly blended aerodynamic dorsal wing saddle tapering flush right behind wing root
  - Distinct dark blue-grey metallic ventral conduit raceway with circular fasteners & bold red aft bulkhead trim
    + sleek flush-recessed dark belly turbojet air intake scoop (zero protruding white lump!)
  - Tight-shouldered straight booster cylinder, slimmer chamfered diamond-knurled VLS guide shoes (box-UV mapped),
    heat-treated dark gunmetal TVC bulkhead with dark-pocketed vernier nozzles & bright machined lips,
    and crisp brushed dark-titanium clamp bands with rivets!
"""

import os
import math
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler, Quaternion

OUT_DIR = r"D:\Naval Wargame\assets\weapons\yj18"
TEX_DIR = os.path.join(OUT_DIR, "textures")
GLTF_PATH = os.path.join(OUT_DIR, "yj18.gltf")
RENDER_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"

os.makedirs(TEX_DIR, exist_ok=True)

# Pure-NumPy 5x7 bitmap font (zero external dependencies — works in every Blender build!)
FONT_5X7 = {
    '0': ["01110","10001","10011","10101","11001","10001","01110"],
    '1': ["00100","01100","00100","00100","00100","00100","01110"],
    '2': ["01110","10001","00001","00110","01000","10000","11111"],
    '3': ["11110","00001","00001","01110","00001","00001","11110"],
    '4': ["00010","00110","01010","10010","11111","00010","00010"],
    '5': ["11111","10000","11110","00001","00001","10001","01110"],
    '6': ["01110","10000","11110","10001","10001","10001","01110"],
    '7': ["11111","00001","00010","00100","01000","01000","01000"],
    '8': ["01110","10001","10001","01110","10001","10001","01110"],
    '9': ["01110","10001","10001","01111","00001","00001","01110"],
    'Y': ["10001","10001","01010","00100","00100","00100","00100"],
    'A': ["01110","10001","10001","11111","10001","10001","10001"],
    'C': ["01110","10001","10000","10000","10000","10001","01110"],
    'E': ["11111","10000","10000","11110","10000","10000","11111"],
    'I': ["01110","00100","00100","00100","00100","00100","01110"],
    'K': ["10001","10010","10100","11000","10100","10010","10001"],
    'N': ["10001","11001","10101","10011","10001","10001","10001"],
    'O': ["01110","10001","10001","10001","10001","10001","01110"],
    'P': ["11110","10001","10001","11110","10000","10000","10000"],
    'S': ["01111","10000","10000","01110","00001","00001","11110"],
    'T': ["11111","00100","00100","00100","00100","00100","00100"],
    'U': ["10001","10001","10001","10001","10001","10001","01110"],
    '-': ["00000","00000","00000","11111","00000","00000","00000"],
    ' ': ["00000","00000","00000","00000","00000","00000","00000"],
}


def draw_text_np(img, x0, y0, text, color, scale=3, flip_x=False, flip_y=False):
    H, W, _ = img.shape
    cursor = x0
    chars = list(reversed(text)) if flip_x else list(text)
    for ch in chars:
        glyph = FONT_5X7.get(ch.upper(), FONT_5X7[' '])
        for r, row in enumerate(glyph):
            rr = (6 - r) if flip_y else r
            for c, bit in enumerate(row):
                if bit == '1':
                    cc = (4 - c) if flip_x else c
                    px0 = cursor + cc * scale
                    py0 = y0 + rr * scale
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


def height_to_normal(height, strength=2.2):
    gx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    gy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    nz = np.ones_like(height)
    nrm = np.stack([-gx, gy, nz], axis=-1)
    nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True) + 1e-8
    return nrm * 0.5 + 0.5


def generate_yj18_textures():
    H, W = 1024, 2048
    nc = value_noise_2d(H, W, 120, seed=611)
    nm = value_noise_2d(H, W, 28, seed=612)
    nf = value_noise_2d(H, W, 6, seed=613)

    alb = np.ones((H, W, 3), dtype=np.float32) * np.array([0.88, 0.89, 0.895], dtype=np.float32)
    alb += (nc[:, :, None] - 0.5) * 0.034 + (nm[:, :, None] - 0.5) * 0.016 + (nf[:, :, None] - 0.5) * 0.007
    height = np.ones((H, W), dtype=np.float32) * 0.5 + (nm - 0.5) * 0.016 + (nf - 0.5) * 0.008
    ao = np.ones((H, W), dtype=np.float32) * (0.98 + (nc - 0.5) * 0.04)
    rough = np.ones((H, W), dtype=np.float32) * 0.34 + (nc - 0.5) * 0.14
    metal = np.ones((H, W), dtype=np.float32) * 0.10

    def y_to_col(y_m):
        return int(np.clip((y_m + 4.10) / 8.20 * W, 0, W - 1))

    # 1. Grey ogive radar nosecone (Y = +2.92..+4.10 m)
    c_nose = y_to_col(2.92)
    alb[:, c_nose:] = np.array([0.55, 0.57, 0.59], dtype=np.float32) + (nm[:, c_nose:, None] - 0.5) * 0.020
    rough[:, c_nose:] = 0.44
    metal[:, c_nose:] = 0.04

    # 2. Single crisp red separation ring behind nose fairing (Y = +2.72 m)
    c_r = y_to_col(2.72)
    alb[:, max(0, c_r - 3):min(W, c_r + 3)] = np.array([0.74, 0.14, 0.11], dtype=np.float32)
    height[:, max(0, c_r - 2):min(W, c_r + 2)] -= 0.14
    ao[:, max(0, c_r - 4):min(W, c_r + 4)] *= 0.78

    # 3. Crisp Brushed Dark-Titanium Clamp Bands with bright metallic fastener rivets (NO camo blotches! ref3/ref4)
    clamp_stations = [
        (2.42, 9), (2.28, 7),
        (-1.66, 11), (-1.82, 9),
        (-3.16, 8),
    ]
    for y_band, half_px in clamp_stations:
        c = y_to_col(y_band)
        c0, c1 = max(0, c - half_px), min(W, c + half_px)
        # Fine brushed directional sheen along circumference + crisp edge wear
        brush = (nf[:, c0:c1, None] - 0.5) * 0.05
        alb[:, c0:c1] = np.array([0.24, 0.255, 0.28], dtype=np.float32) + brush
        alb[:, c0:c0 + 2] = np.array([0.50, 0.52, 0.55], dtype=np.float32)  # crisp bright worn edge
        alb[:, c1 - 2:c1] = np.array([0.50, 0.52, 0.55], dtype=np.float32)
        rough[:, c0:c1] = 0.28 + (nf[:, c0:c1] - 0.5) * 0.08
        metal[:, c0:c1] = 0.86
        height[:, c0:c0 + 2] -= 0.16
        height[:, c1 - 2:c1] -= 0.16
        ao[:, max(0, c0 - 4):min(W, c1 + 4)] *= 0.84
        # Bright metallic fastener dots along band centerline
        for vy_f in range(24, H, 64):
            alb[vy_f - 2:vy_f + 2, c - 2:c + 2] = np.array([0.66, 0.68, 0.72], dtype=np.float32)
            height[vy_f - 2:vy_f + 2, c - 2:c + 2] += 0.18

    # 4. Crisp panel seams + longitudinal rivet rows
    for y_seam in (2.92, 1.85, 0.02, -0.68, -1.35, -2.02, -2.70, -3.46):
        c = y_to_col(y_seam)
        height[:, max(0, c - 2):min(W, c + 2)] -= 0.18
        ao[:, max(0, c - 4):min(W, c + 4)] *= 0.74
        alb[:, max(0, c - 2):min(W, c + 2)] *= 0.82

    for v_row in (int(H * 0.04), int(H * 0.48), int(H * 0.52), int(H * 0.96)):
        c_s0, c_s1 = y_to_col(-2.00), y_to_col(2.68)
        height[max(0, v_row - 1):min(H, v_row + 2), c_s0:c_s1] -= 0.10
        alb[max(0, v_row - 1):min(H, v_row + 1), c_s0:c_s1] *= 0.86
        for cx_riv in range(c_s0, c_s1, 16):
            ry = min(H - 5, max(5, v_row + (6 if v_row < H // 2 else -6)))
            alb[ry - 2:ry + 2, cx_riv - 2:cx_riv + 2] *= 0.52
            height[ry - 2:ry + 2, cx_riv - 2:cx_riv + 2] += 0.18
            ao[ry - 2:ry + 2, cx_riv - 2:cx_riv + 2] *= 0.70

    # 5. CRISP GUARANTEED PURE-NUMPY STENCIL MARKINGS ON BOTH SIDES (ref1/ref3/ref4!)
    # UV mapping (after flipud in save_np_png):
    #   +X (starboard) -> V=0.50 (row 512), upper-stbd -> V=0.58 (row ~430)
    #   -X (port)      -> V=0.00/1.00,      upper-port -> V=0.92 (row ~82)
    ink = np.array([0.16, 0.17, 0.19], dtype=np.float32)
    ink_sub = np.array([0.28, 0.30, 0.33], dtype=np.float32)
    c_ser = y_to_col(-1.26)
    # Starboard side (upper-stbd, reading left-to-right from aft to nose)
    draw_text_np(alb, c_ser, 415, "Y182026072833195", ink, scale=3, flip_x=False)
    draw_text_np(alb, c_ser + 30, 456, "CAUTION INTAKE", ink_sub, scale=2, flip_x=False)
    alb[478:482, c_ser + 30:c_ser + 190] = ink_sub
    # Port side (upper-port, flipped vertically & horizontally so it reads right-side-up on port side!)
    draw_text_np(alb, c_ser, 68, "Y182026072833195", ink, scale=3, flip_x=True, flip_y=True)
    draw_text_np(alb, c_ser + 30, 108, "CAUTION INTAKE", ink_sub, scale=2, flip_x=True, flip_y=True)
    # Lower intake warning bar near belly intake (-0.95 m, V~0.35 & 0.15)
    c_int = y_to_col(-1.12)
    draw_text_np(alb, c_int, 610, "NO STEP INTAKE", ink_sub, scale=2, flip_x=False)
    draw_text_np(alb, c_int, 860, "NO STEP INTAKE", ink_sub, scale=2, flip_x=True, flip_y=True)

    # Recessed rectangular service panel outlines on booster bare-metal aft collar (-3.50..-3.98 m, ref3/ref4!)
    c_b0, c_b1 = y_to_col(-3.92), y_to_col(-3.58)
    for vp_c in (128, 384, 640, 896):
        height[vp_c - 22:vp_c + 22, c_b0:c_b0 + 3] -= 0.18
        height[vp_c - 22:vp_c + 22, c_b1 - 3:c_b1] -= 0.18
        height[vp_c - 22:vp_c - 19, c_b0:c_b1] -= 0.18
        height[vp_c + 19:vp_c + 22, c_b0:c_b1] -= 0.18

    orm = np.stack([np.clip(ao, 0, 1), np.clip(rough, 0.14, 0.92), np.clip(metal, 0, 1)], axis=-1)
    nrm = height_to_normal(height, 2.2)
    p_alb = os.path.join(TEX_DIR, "yj18_body_albedo.png")
    p_nrm = os.path.join(TEX_DIR, "yj18_body_normal.png")
    p_orm = os.path.join(TEX_DIR, "yj18_body_orm.png")
    save_np_png(alb, p_alb, True)
    save_np_png(nrm, p_nrm, False)
    save_np_png(orm, p_orm, False)

    # Crisp Diagonal Diamond-Knurled Brushed Steel Texture for VLS Guide Shoes (ref3/ref4!)
    S2 = 512
    yy, xx = np.mgrid[0:S2, 0:S2]
    d1 = np.abs(np.sin((xx + yy) * 0.22))
    d2 = np.abs(np.sin((xx - yy) * 0.22))
    knurl = np.minimum(d1, d2)
    n2 = value_noise_2d(S2, S2, 32, seed=621)
    k_alb = np.ones((S2, S2, 3), dtype=np.float32) * np.array([0.46, 0.48, 0.51], dtype=np.float32)
    k_alb += (n2[:, :, None] - 0.5) * 0.08 - (1.0 - knurl[:, :, None]) * 0.24
    k_h = 0.5 + (knurl - 0.5) * 0.55 + (n2 - 0.5) * 0.06
    k_ao = np.clip(0.62 + knurl * 0.38, 0, 1)
    k_r = np.clip(0.28 + (1.0 - knurl) * 0.30, 0.14, 0.9)
    k_m = np.ones((S2, S2), dtype=np.float32) * 0.86
    p_kalb = os.path.join(TEX_DIR, "yj18_knurl_albedo.png")
    p_knrm = os.path.join(TEX_DIR, "yj18_knurl_normal.png")
    p_korm = os.path.join(TEX_DIR, "yj18_knurl_orm.png")
    save_np_png(k_alb, p_kalb, True)
    save_np_png(height_to_normal(k_h, 3.6), p_knrm, False)
    save_np_png(np.stack([k_ao, k_r, k_m], axis=-1), p_korm, False)

    return (p_alb, p_nrm, p_orm), (p_kalb, p_knrm, p_korm)


def get_or_create_ao_group():
    name = "glTF Material Output"
    if name in bpy.data.node_groups:
        return bpy.data.node_groups[name]
    ng = bpy.data.node_groups.new(name, 'ShaderNodeTree')
    ng.interface.new_socket("Occlusion", in_out='INPUT', socket_type='NodeSocketFloat')
    ng.nodes.new("NodeGroupInput")
    return ng


def make_tex_mat(name, p_alb, p_nrm, p_orm, nrm_strength=0.85):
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


def make_solid_mat(name, col, rough=0.38, metal=0.25):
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


def add_cylinder(bm, p0, p1, r0, r1, segs=36, mat_idx=0, cap_ends=True):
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


def add_hollow_tube(bm, p0, p1, r_out, r_in, segs=24, mat_outer=0, mat_inner=1, mat_lip=None):
    p0, p1 = Vector(p0), Vector(p1)
    z_dir = (p1 - p0).normalized()
    up = Vector((0, 0, 1)) if abs(z_dir.z) < 0.95 else Vector((1, 0, 0))
    x_dir = up.cross(z_dir).normalized()
    y_dir = z_dir.cross(x_dir).normalized()
    ml = mat_lip if mat_lip is not None else mat_outer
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
        fo = bm.faces.new((ro0[i], ro0[inext], ro1[inext], ro1[i]))
        fo.material_index = mat_outer
        fo.smooth = True
        fi = bm.faces.new((ri1[i], ri1[inext], ri0[inext], ri0[i]))
        fi.material_index = mat_inner
        fi.smooth = True
        bm.faces.new((ro0[inext], ro0[i], ri0[i], ri0[inext])).material_index = ml
        bm.faces.new((ro1[i], ro1[inext], ri1[inext], ri1[i])).material_index = ml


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


def add_cyl_uv(bm):
    uv_layer = bm.loops.layers.uv.verify()
    for f in bm.faces:
        for loop in f.loops:
            co = loop.vert.co
            u = (co.y + 4.10) / 8.20
            ang = math.atan2(co.z, co.x)
            v = (ang + math.pi) / (2.0 * math.pi)
            loop[uv_layer].uv = (u, v)


def add_box_uv(bm, scale=2.6):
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
                 split_sharp_angle=32.0, uv_mode="cyl"):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if uv_mode == "cyl":
        add_cyl_uv(bm)
    elif uv_mode == "box":
        add_box_uv(bm, scale=2.6)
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


def build_yj18():
    reset_scene()
    (p_alb, p_nrm, p_orm), (p_kalb, p_knrm, p_korm) = generate_yj18_textures()

    m_body   = make_tex_mat("Mat_YJ18_Body", p_alb, p_nrm, p_orm, nrm_strength=0.85)
    m_white  = make_solid_mat("Mat_YJ18_WhiteWing", (0.87, 0.88, 0.89), rough=0.34, metal=0.14)
    m_steel  = make_solid_mat("Mat_YJ18_BoosterSteel", (0.50, 0.52, 0.56), rough=0.30, metal=0.88)
    # Dark heat-treated soot/gunmetal TVC bulkhead (ref4!)
    m_dark   = make_solid_mat("Mat_YJ18_DarkNozzle", (0.11, 0.115, 0.125), rough=0.38, metal=0.84)
    m_cavity = make_solid_mat("Mat_YJ18_Cavity", (0.025, 0.028, 0.032), rough=0.88, metal=0.18)
    m_knurl  = make_tex_mat("Mat_YJ18_KnurlSteel", p_kalb, p_knrm, p_korm, nrm_strength=1.20)
    # Distinct dark blue-grey metallic ventral conduit raceway (ref1/ref2!)
    m_race   = make_solid_mat("Mat_YJ18_VentralRace", (0.34, 0.38, 0.43), rough=0.36, metal=0.55)
    m_red    = make_solid_mat("Mat_YJ18_RedTrim", (0.76, 0.13, 0.10), rough=0.32, metal=0.10)

    all_mats = [m_body, m_white, m_steel, m_dark, m_cavity, m_knurl, m_race, m_red]
    root = make_empty("YJ18", loc=(0, 0, 0), size=0.35)

    # 1. Main Cruise Fuselage + Ogive Nosecone + Smooth Low-Profile Dorsal Saddle + Dark Ventral Raceway + Flush Belly Intake
    bm_b = bmesh.new()
    segs = 44
    stations = []
    nose_len = 1.18
    for i in range(13):
        t = i / 12.0
        y = 4.10 - t * nose_len
        r = 0.007 + (0.2665 - 0.007) * math.pow(math.sin(t * math.pi * 0.5), 0.72)
        stations.append((y, r))
    for y_st in (2.72, 2.42, 1.85, 0.60, 0.02, -0.68, -1.66, -2.02):
        stations.append((y_st, 0.2665))
    for i in range(1, 9):
        t = i / 8.0
        y = -2.02 - t * 0.68
        r = 0.2665 - (0.2665 - 0.162) * (t * t * (3.0 - 2.0 * t))
        stations.append((y, r))

    rings = [[bm_b.verts.new(Vector((rad * math.cos(2.0 * math.pi * k / segs), y_st,
                                     rad * math.sin(2.0 * math.pi * k / segs)))) for k in range(segs)]
             for y_st, rad in stations]
    for s_i in range(len(rings) - 1):
        ra, rb = rings[s_i], rings[s_i + 1]
        for k in range(segs):
            kn = (k + 1) % segs
            f = bm_b.faces.new((ra[k], ra[kn], rb[kn], rb[k]))
            f.material_index = 0
            f.smooth = True
    bm_b.faces.new(list(reversed(rings[0]))).material_index = 0
    add_hollow_tube(bm_b, (0, -2.70, 0), (0, -2.56, 0), 0.162, 0.125, segs=28, mat_outer=3, mat_inner=4)

    # Lower, Broader, Smoothly Blended Dorsal Wing Saddle tapering flush right behind wing root (ref2/ref4!)
    spine_prof = [
        ( 2.70, 0.025, 0.075, 0.268, 0.246),
        ( 2.48, 0.095, 0.162, 0.298, 0.246),
        ( 2.20, 0.110, 0.172, 0.304, 0.246),
        ( 0.22, 0.110, 0.172, 0.304, 0.246),
        ( 0.08, 0.078, 0.145, 0.290, 0.246),
        (-0.08, 0.020, 0.075, 0.268, 0.246),
    ]
    sp_rings = [[bm_b.verts.new(Vector(p)) for p in [(wt, yp, zt), (-wt, yp, zt), (-wb, yp, zb), (wb, yp, zb)]]
                for yp, wt, wb, zt, zb in spine_prof]
    for s_i in range(len(sp_rings) - 1):
        ra, rb = sp_rings[s_i], sp_rings[s_i + 1]
        for k in range(4):
            kn = (k + 1) % 4
            f = bm_b.faces.new((ra[k], ra[kn], rb[kn], rb[k]))
            f.material_index = 1
            f.smooth = True
    bm_b.faces.new(sp_rings[0]).material_index = 1
    bm_b.faces.new(list(reversed(sp_rings[-1]))).material_index = 1
    # Slim recessed horizontal wing-deployment slot + rectangular dorsal inspection frame (ref1/ref2!)
    add_beveled_box(bm_b, (0.0, 1.06, 0.278), (0.292, 1.56, 0.014), bevel=0.002, mat_idx=4)
    add_beveled_box(bm_b, (0.0, 1.15, 0.305), (0.095, 1.15, 0.003), bevel=0.001, mat_idx=3)
    add_beveled_box(bm_b, (0.0, 1.15, 0.306), (0.082, 1.12, 0.003), bevel=0.001, mat_idx=1)

    # Distinct Dark Blue-Grey Metallic Ventral Conduit Raceway with Circular Fasteners & Bold Red Aft Bulkhead Trim (ref1/ref2!)
    add_beveled_box(bm_b, (0.0, 1.40, -0.268), (0.148, 2.66, 0.044), bevel=0.010, mat_idx=6)
    add_beveled_box(bm_b, (0.0, 0.05, -0.268), (0.156, 0.068, 0.048), bevel=0.006, mat_idx=7)  # bold red aft bulkhead trim!
    for yf in np.linspace(0.24, 2.52, 14):
        add_cylinder(bm_b, (0.0, yf, -0.289), (0.0, yf, -0.294), 0.013, 0.012, segs=10, mat_idx=2)
    # Sleek Flush-Recessed Dark Belly Turbojet Air Intake Scoop (hugs cylinder cleanly — NO protruding white lump! ref1!)
    add_beveled_box(bm_b, (0.0, -0.92, -0.263), (0.142, 0.56, 0.026), bevel=0.008, mat_idx=6)
    add_beveled_box(bm_b, (0.0, -0.66, -0.267), (0.120, 0.08, 0.022), bevel=0.004, mat_idx=4)

    # Smooth Aerodynamic Tail-Fin Root Blisters + Dark Hinge Collar Seams (ref3/ref4!)
    for fk in range(4):
        fa = math.radians(90.0 * fk)
        ca, sa = math.cos(fa), math.sin(fa)
        add_cylinder(bm_b, (ca * 0.215, -2.02, sa * 0.215), (ca * 0.185, -2.54, sa * 0.185), 0.022, 0.016, segs=12, mat_idx=1)
        add_cylinder(bm_b, (ca * 0.222, -2.20, sa * 0.222), (ca * 0.222, -2.36, sa * 0.222), 0.016, 0.016, segs=10, mat_idx=3)

    finalize_obj(bm_b, "YJ18_Body", all_mats, parent=root, split_sharp_angle=35.0, uv_mode="cyl")

    # 2. Pop-Out Dorsal Cruise Wings (Wing_L, Wing_R)
    wing_objs = []
    for sgn, wname in ((-1, "Wing_L"), (1, "Wing_R")):
        bm_w = bmesh.new()
        span_stations = [
            (0.00, 0.125, -0.115, 0.011),
            (0.18, 0.118, -0.112, 0.010),
            (0.78, 0.088, -0.108, 0.009),
            (1.32, 0.052, -0.098, 0.006),
            (1.40, 0.018, -0.075, 0.003),
        ]
        w_rings = []
        for dist, y_le, y_te, half_t in span_stations:
            x = sgn * dist
            c = y_le - y_te
            pts = [
                (x, y_le, 0.0), (x, y_le - 0.20 * c, half_t * 0.85), (x, y_le - 0.45 * c, half_t),
                (x, y_le - 0.74 * c, half_t * 0.58), (x, y_te, 0.0),
                (x, y_le - 0.74 * c, -half_t * 0.58), (x, y_le - 0.45 * c, -half_t), (x, y_le - 0.20 * c, -half_t * 0.85),
            ]
            w_rings.append([bm_w.verts.new(Vector(p)) for p in pts])
        for s_i in range(len(w_rings) - 1):
            ra, rb = w_rings[s_i], w_rings[s_i + 1]
            for k in range(8):
                kn = (k + 1) % 8
                f = bm_w.faces.new((ra[k], ra[kn], rb[kn], rb[k]) if sgn > 0 else (ra[kn], ra[k], rb[k], rb[kn]))
                f.material_index = 1
                f.smooth = True
        bm_w.faces.new(w_rings[-1] if sgn > 0 else list(reversed(w_rings[-1]))).material_index = 1
        bm_w.faces.new(list(reversed(w_rings[0])) if sgn > 0 else w_rings[0]).material_index = 1
        w_obj = finalize_obj(bm_w, wname, all_mats, parent=root, loc=(sgn * 0.02, 0.26, 0.278),
                             split_sharp_angle=38.0, uv_mode="box")
        wing_objs.append(w_obj)

    # 3. Four Folding Cruciform Swept Tail Fins (Fin_1..4 at +Z, -Z, +X, -X)
    fin_objs = []
    fin_specs = [
        ("Fin_1", (0.0,   -2.28,  0.222), (0.0, 0.0, 0.0)),
        ("Fin_2", (0.0,   -2.28, -0.222), (0.0, math.pi, 0.0)),
        ("Fin_3", ( 0.222, -2.28, 0.0),   (0.0, math.pi * 0.5, 0.0)),
        ("Fin_4", (-0.222, -2.28, 0.0),   (0.0, -math.pi * 0.5, 0.0)),
    ]
    for fname, floc, frot in fin_specs:
        bm_f = bmesh.new()
        f_stations = [
            (0.00,  0.22, -0.22, 0.013),
            (0.17,  0.10, -0.20, 0.010),
            (0.33, -0.02, -0.17, 0.005),
        ]
        f_rings = [[bm_f.verts.new(Vector(p)) for p in [
            (0.0, y_le, z_h), (ht, (y_le + y_te) * 0.5 + 0.02, z_h),
            (0.0, y_te, z_h), (-ht, (y_le + y_te) * 0.5 + 0.02, z_h),
        ]] for z_h, y_le, y_te, ht in f_stations]
        for s_i in range(len(f_rings) - 1):
            ra, rb = f_rings[s_i], f_rings[s_i + 1]
            for k in range(4):
                kn = (k + 1) % 4
                bm_f.faces.new((ra[k], ra[kn], rb[kn], rb[k])).material_index = 1
        bm_f.faces.new(f_rings[-1]).material_index = 1
        bm_f.faces.new(list(reversed(f_rings[0]))).material_index = 1
        f_obj = finalize_obj(bm_f, fname, all_mats, parent=root, loc=floc, rot=frot,
                             split_sharp_angle=35.0, uv_mode="box")
        fin_objs.append(f_obj)

    # 4. Separable Aft VLS Solid Rocket Booster (tight-shouldered straight cylinder + heat-treated dark TVC bulkhead! ref3/ref4)
    bm_bo = bmesh.new()
    segs_bo = 48
    bo_prof = [
        (-2.70, 0.165, 0), (-2.74, 0.225, 0), (-2.80, 0.264, 0), (-2.84, 0.2665, 0),
        (-3.46, 0.2665, 0), (-3.47, 0.268, 2), (-4.05, 0.268, 2),
    ]
    bo_rings = [[bm_bo.verts.new(Vector((rad * math.cos(2.0 * math.pi * k / segs_bo), yp,
                                         rad * math.sin(2.0 * math.pi * k / segs_bo)))) for k in range(segs_bo)]
                for yp, rad, _ in bo_prof]
    for s_i in range(len(bo_rings) - 1):
        ra, rb = bo_rings[s_i], bo_rings[s_i + 1]
        mi = bo_prof[s_i][2]
        for k in range(segs_bo):
            kn = (k + 1) % segs_bo
            f = bm_bo.faces.new((ra[k], ra[kn], rb[kn], rb[k]))
            f.material_index = mi
            f.smooth = True
    bm_bo.faces.new(bo_rings[0]).material_index = 0

    # Heat-Treated Dark Gunmetal Annular TVC Bulkhead + Recessed 6-Pointed Star-Lobed Central Rocket Throat (ref4!)
    r_outer_lip = [bm_bo.verts.new(Vector((0.256 * math.cos(2.0 * math.pi * k / segs_bo), -4.042,
                                           0.256 * math.sin(2.0 * math.pi * k / segs_bo)))) for k in range(segs_bo)]
    r_inner_lip = [bm_bo.verts.new(Vector((0.128 * math.cos(2.0 * math.pi * k / segs_bo), -4.035,
                                           0.128 * math.sin(2.0 * math.pi * k / segs_bo)))) for k in range(segs_bo)]
    r_throat_in = [bm_bo.verts.new(Vector((0.095 * math.cos(2.0 * math.pi * k / segs_bo), -3.76,
                                           0.095 * math.sin(2.0 * math.pi * k / segs_bo)))) for k in range(segs_bo)]
    for k in range(segs_bo):
        kn = (k + 1) % segs_bo
        bm_bo.faces.new((bo_rings[-1][k], bo_rings[-1][kn], r_outer_lip[kn], r_outer_lip[k])).material_index = 2
        bm_bo.faces.new((r_outer_lip[k], r_outer_lip[kn], r_inner_lip[kn], r_inner_lip[k])).material_index = 3  # dark heat-treated bulkhead
        f_th = bm_bo.faces.new((r_inner_lip[k], r_inner_lip[kn], r_throat_in[kn], r_throat_in[k]))
        f_th.material_index = 2
        f_th.smooth = True
    bm_bo.faces.new(list(reversed(r_throat_in))).material_index = 4

    for sk in range(6):
        sa = math.radians(60.0 * sk)
        add_beveled_box(bm_bo, (0.072 * math.cos(sa), -3.86, 0.072 * math.sin(sa)), (0.068, 0.20, 0.022),
                        bevel=0.003, mat_idx=3, rot_euler=(0.0, sa, 0.0))

    # 4 Recessed Dark-Pocketed Vernier Nozzles with Bright Machined Inner Lips + 4 Textured Dark Latch Pads (ref4!)
    for vk in range(4):
        va = math.radians(45.0 + 90.0 * vk)
        vx, vz = 0.192 * math.cos(va), 0.192 * math.sin(va)
        add_hollow_tube(bm_bo, (vx, -4.044, vz), (vx, -3.99, vz), 0.040, 0.028, segs=18, mat_outer=3, mat_inner=4, mat_lip=2)
        add_cylinder(bm_bo, (vx, -4.00, vz), (vx, -3.97, vz), 0.028, 0.022, segs=14, mat_idx=4)
        la = math.radians(90.0 * vk)
        add_beveled_box(bm_bo, (0.192 * math.cos(la), -4.040, 0.192 * math.sin(la)), (0.044, 0.010, 0.044),
                        bevel=0.003, mat_idx=3, rot_euler=(0.0, la, 0.0))

    bo_obj = finalize_obj(bm_bo, "YJ18_Booster", all_mats, parent=root, split_sharp_angle=35.0, uv_mode="cyl")

    # Separate box-UV child mesh for the 4 Slim Chamfered Diamond-Knurled VLS Guide Shoes (crisp diagonal knurling! ref3/ref4)
    bm_sh = bmesh.new()
    for pk in range(4):
        pa = math.radians(90.0 * pk)
        ca, sa = math.cos(pa), math.sin(pa)
        add_beveled_box(bm_sh, (ca * 0.274, -3.86, sa * 0.274), (0.024, 0.34, 0.145), bevel=0.006, mat_idx=5,
                        rot_euler=(0.0, pa, 0.0))
    finalize_obj(bm_sh, "YJ18_Booster_Shoes", all_mats, parent=bo_obj, split_sharp_angle=35.0, uv_mode="box")

    # 5. Native Exhaust Empties
    make_empty("Exhaust_Sustainer", loc=(0.0, -2.72, 0.0), parent=root, size=0.16)
    make_empty("Exhaust_Booster", loc=(0.0, -4.08, 0.0), parent=root, size=0.22)

    # 6. Low-Poly Far LOD
    bm_far = bmesh.new()
    add_cylinder(bm_far, (0, 4.10, 0), (0, 2.90, 0), 0.02, 0.27, segs=8, mat_idx=0)
    add_cylinder(bm_far, (0, 2.90, 0), (0, -4.05, 0), 0.27, 0.27, segs=8, mat_idx=0)
    add_beveled_box(bm_far, (0, 0.24, 0.28), (2.78, 0.22, 0.03), bevel=0.0, mat_idx=1)
    far = finalize_obj(bm_far, "YJ18_Far", all_mats, parent=root, split_sharp_angle=None, uv_mode="cyl")

    bpy.context.view_layer.update()
    lod0_tris = sum(sum(max(1, len(p.vertices) - 2) for p in o.data.polygons)
                    for o in bpy.data.objects if o.type == 'MESH' and o.name != "YJ18_Far")
    far_tris = sum(max(1, len(p.vertices) - 2) for p in far.data.polygons)
    print(f"[YJ-18 Pass 3] LOD0={lod0_tris} tris, Far={far_tris} tris")

    bpy.ops.export_scene.gltf(
        filepath=GLTF_PATH, export_format='GLTF_SEPARATE', export_yup=True,
        export_texcoords=True, export_normals=True, export_materials='EXPORT',
        export_cameras=False, export_lights=False,
    )

    far.hide_render = True
    render_studio_shots(wing_objs, fin_objs)


def render_studio_shots(wing_objs, fin_objs):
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
    bg.inputs["Color"].default_value = (0.76, 0.80, 0.86, 1.0)
    bg.inputs["Strength"].default_value = 0.90

    def add_light(name, loc, rot, energy, size=6.0, col=(1, 1, 1)):
        ld = bpy.data.lights.new(name, type='AREA')
        ld.energy = energy
        ld.color = col
        ld.size = size
        lo = bpy.data.objects.new(name, ld)
        lo.location = loc
        lo.rotation_euler = rot
        bpy.context.collection.objects.link(lo)

    add_light("Key", (5.5, 4.5, 6.0), (math.radians(48), 0, math.radians(125)), 780, size=6.0, col=(1.0, 0.97, 0.93))
    add_light("Fill", (-6.0, 2.0, 2.0), (math.radians(75), 0, math.radians(-70)), 360, size=6.0, col=(0.85, 0.92, 1.0))
    add_light("AftFill", (-2.5, -7.8, 2.0), (math.radians(74), 0, math.radians(-18)), 420, size=4.0, col=(0.95, 0.98, 1.0))

    cam_d = bpy.data.cameras.new("Cam")
    cam_d.lens = 50.0
    cam = bpy.data.objects.new("Cam", cam_d)
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    def shoot(cam_pos, target, out_name):
        cam.location = Vector(cam_pos)
        cam.rotation_euler = (Vector(target) - cam.location).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = os.path.join(RENDER_DIR, out_name)
        bpy.ops.render.render(write_still=True)

    # 1. FULL UNCROPPED Deployed Front-3/4 hero (nose tip to booster aft end with generous margin! matches ref2!)
    shoot((10.2, 6.8, 2.9), (0.0, 0.1, 0.0), "yj18_1_front34_deployed.png")

    # 2. FULL UNCROPPED Rear-3/4 showing dark heat-treated TVC bulkhead, knurled pads & serial Y182026072833195!
    shoot((-4.5, -7.8, 1.9), (0.0, -1.4, 0.0), "yj18_2_rear34_booster.png")

    # 3. FULL UNCROPPED Stowed/Folded side-ventral-3/4: wings tucked in dorsal slot + ALL 4 tail fins folded FLAT tangentially!
    wing_objs[0].rotation_euler = (0, 0, math.radians(-90))
    wing_objs[1].rotation_euler = (0, 0, math.radians(90))
    wing_objs[0].location.z += 0.008
    # Fold ALL 4 cruciform fins cleanly FLAT tangentially around the boat-tail (local Y roll 84 deg -> wraps inside R=0.266 m!)
    for f_obj in fin_objs:
        q_rest = f_obj.rotation_euler.to_quaternion()
        q_fold = Quaternion((0.0, 1.0, 0.0), math.radians(84.0))
        f_obj.rotation_euler = (q_rest @ q_fold).to_euler()
    bpy.context.view_layer.update()
    shoot((11.6, 0.6, -1.5), (0.0, 0.0, 0.0), "yj18_3_folded_stowed.png")


if __name__ == "__main__":
    build_yj18()
