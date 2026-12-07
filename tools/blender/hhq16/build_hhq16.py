r"""HHQ-16 (LY-80 / HQ-16B) Medium-Range VLS Naval SAM — AAA parametric build script.

Built for Naval Wargame in headless Blender 5.2 (bpy).
Coordinate convention (export_yup=True):
  Blender +Y = nose forward, +X = starboard, +Z = up
  TVC nozzle exit at Y = 0.00 m, ogive nose tip at Y = +5.20 m -> Godot -Z forward, +Y up.

Exact 1:1 dimensions (from published HQ-16 / LY-80 specs & ref1-3):
  Length:      5.20 m
  Diameter:    0.340 m (R = 0.170 m)
  Strake span: 0.72 m (R_tip = 0.360 m)
  Tail span:   0.92 m (R_tip = 0.460 m)

Named runtime nodes (compatible with weapons/sm6/Sm6Missile.cs SingleStage mode):
  HHQ16              root empty
  HHQ16_Body         fuselage, tangent-ogive radome, 4 long-chord strakes + root fairings,
                     4 tail control fins + mid-chord actuator pods, reddish-brown phenolic TVC
                     collar + 4 actuator blocks + 4 graphite jet vanes, recessed nozzle
  HHQ16_Decal_L/R    flush unmirrored red "LY-80" stencil decals (left-to-right on both sides)
  HHQ16_Far          low-poly far LOD mesh (~80 tris)
  Exhaust_Sustainer  empty at (0, 0, 0)
  Nozzle             empty at (0, 0, 0)
  Nose_Tip           empty at (0, 5.20, 0)

Usage:
  D:\Blender\blender.exe -b --python "D:\Naval Wargame\tools\blender\hhq16\build_hhq16.py"
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT_DIR = os.path.join(ROOT, "assets", "weapons", "hhq16")
TEX_DIR = os.path.join(OUT_DIR, "textures")
RENDER_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\a4fe0ccc-c62e-4b25-962b-eb0a849707a2"

os.makedirs(TEX_DIR, exist_ok=True)
os.makedirs(RENDER_DIR, exist_ok=True)

# Parametric dimensions (meters)
L = 5.20
R = 0.170
Y_TVC_END = 0.15
Y_TAIL_AFT = 0.20
Y_TAIL_FWD = 0.62
Y_STRAKE_AFT = 0.90
Y_STRAKE_FWD = 3.12
Y_FAIRING_FWD = 3.28
Y_NOSE_BASE = 4.20


# ================================================================ Pure-NumPy PBR Texture Generator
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


def tileable_noise(h, w, seed, gy=16, gx=16):
    rng = np.random.default_rng(seed)
    g = rng.random((gy, gx), dtype=np.float32)
    ys = np.linspace(0, gy, h, endpoint=False)
    xs = np.linspace(0, gx, w, endpoint=False)
    yi = np.floor(ys).astype(np.int32)
    xi = np.floor(xs).astype(np.int32)
    yf = (ys - yi)[:, None]
    xf = (xs - xi)[None, :]
    yf = yf * yf * (3.0 - 2.0 * yf)
    xf = xf * xf * (3.0 - 2.0 * xf)
    y0, y1 = yi % gy, (yi + 1) % gy
    x0, x1 = xi % gx, (xi + 1) % gx
    c00 = g[y0[:, None], x0[None, :]]
    c10 = g[y0[:, None], x1[None, :]]
    c01 = g[y1[:, None], x0[None, :]]
    c11 = g[y1[:, None], x1[None, :]]
    return (c00 * (1 - xf) + c10 * xf) * (1 - yf) + (c01 * (1 - xf) + c11 * xf) * yf


def fbm(h, w, seed):
    out = np.zeros((h, w), dtype=np.float32)
    amp = 0.5
    for i, g in enumerate((8, 16, 32, 64)):
        out += amp * tileable_noise(h, w, seed + i * 23, g, g)
        amp *= 0.5
    return out / 0.9375


def box_blur(arr, r=1):
    out = arr.copy()
    for _ in range(2):
        acc = np.zeros_like(out)
        for dy in range(-r, r + 1):
            acc += np.roll(out, dy, axis=0)
        out = acc / (2 * r + 1)
        acc = np.zeros_like(out)
        for dx in range(-r, r + 1):
            acc += np.roll(out, dx, axis=1)
        out = acc / (2 * r + 1)
    return out


def normal_from_height(hgt, strength=3.0):
    gx = (np.roll(hgt, -1, axis=1) - np.roll(hgt, 1, axis=1)) * 0.5 * strength
    gy = (np.roll(hgt, -1, axis=0) - np.roll(hgt, 1, axis=0)) * 0.5 * strength
    nz = np.ones_like(hgt)
    inv = 1.0 / np.sqrt(gx * gx + gy * gy + nz * nz)
    return np.clip(np.stack([-gx * inv, -gy * inv, nz * inv], axis=-1) * 0.5 + 0.5, 0.0, 1.0)


def _sd_seg(px, py, ax, ay, bx, by):
    pax, pay = px - ax, py - ay
    bax, bay = bx - ax, by - ay
    h = np.clip((pax * bax + pay * bay) / (bax * bax + bay * bay + 1e-8), 0.0, 1.0)
    return np.hypot(pax - bax * h, pay - bay * h)


def _sd_oval(px, py, cx, cy, rx, ry):
    dx = (px - cx) / rx
    dy = (py - cy) / ry
    return np.abs(np.hypot(dx, dy) - 1.0) * min(rx, ry)


def render_stencil_rgba(text, w, h, color_rgb=(0.76, 0.13, 0.12)):
    rgba = np.zeros((h, w, 4), dtype=np.float32)
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    n = len(text)
    gw = w * 0.84 / (n * 1.16 - 0.16)
    gh = h * 0.72
    stroke = max(4.0, gh * 0.145)
    x0 = (w - (n * 1.16 - 0.16) * gw) * 0.5
    y0 = (h - gh) * 0.5
    dist = np.full((h, w), 1e6, dtype=np.float32)

    for idx, ch in enumerate(text):
        cx = x0 + idx * 1.16 * gw

        def seg(x1, y1, x2, y2):
            nonlocal dist
            dist = np.minimum(dist, _sd_seg(xx, yy, cx + x1 * gw, y0 + y1 * gh, cx + x2 * gw, y0 + y2 * gh))

        if ch == "L":
            seg(0.16, 0.08, 0.16, 0.92)
            seg(0.16, 0.92, 0.86, 0.92)
        elif ch == "Y":
            seg(0.12, 0.08, 0.50, 0.50)
            seg(0.88, 0.08, 0.50, 0.50)
            seg(0.50, 0.50, 0.50, 0.92)
        elif ch == "-":
            seg(0.18, 0.50, 0.82, 0.50)
        elif ch == "8":
            d1 = _sd_oval(xx, yy, cx + 0.50 * gw, y0 + 0.29 * gh, 0.32 * gw, 0.21 * gh)
            d2 = _sd_oval(xx, yy, cx + 0.50 * gw, y0 + 0.71 * gh, 0.36 * gw, 0.22 * gh)
            dist = np.minimum(dist, np.minimum(d1, d2))
        elif ch == "0":
            d = _sd_oval(xx, yy, cx + 0.50 * gw, y0 + 0.50 * gh, 0.36 * gw, 0.42 * gh)
            dist = np.minimum(dist, d)

    alpha = np.clip((stroke * 0.55 - dist) / 1.8 + 0.5, 0.0, 1.0)
    rgba[..., 0] = color_rgb[0]
    rgba[..., 1] = color_rgb[1]
    rgba[..., 2] = color_rgb[2]
    rgba[..., 3] = alpha * 0.96
    return rgba


def generate_textures():
    W, H = 2048, 2048
    n1 = fbm(H, W, 303)
    n2 = fbm(H, W, 404)
    u = (np.arange(W, dtype=np.float32) / W)[None, :]

    # Crisp cool-white satin naval SAM finish (matches ref1 & ref2)
    base_col = np.array([0.925, 0.930, 0.928], dtype=np.float32)
    alb = base_col[None, None, :] * (0.965 + 0.045 * n1[..., None] + 0.02 * n2[..., None])

    # Slightly warmer matte-satin dielectric radome forward of Y_NOSE_BASE
    nose_m = np.clip((u - Y_NOSE_BASE / L) * 50.0, 0.0, 1.0)
    radome_col = np.array([0.935, 0.928, 0.910], dtype=np.float32)
    alb = alb * (1.0 - nose_m[..., None]) + (radome_col * (0.98 + 0.03 * n1[..., None])) * nose_m[..., None]

    hgt = (n2 - 0.5) * 0.03

    # Crisp flush section joint panel seams (no wide blurry trenches!)
    for yj, w_px in ((0.16, 2), (0.76, 2), (2.55, 2), (3.42, 2), (Y_NOSE_BASE, 3)):
        xj = int((yj / L) * W)
        xa, xb = max(0, xj - w_px // 2), min(W, xj + (w_px + 1) // 2)
        alb[:, xa:xb, :] = np.array([0.42, 0.43, 0.45], dtype=np.float32)
        hgt[:, xa:xb] -= 0.28

    # Thin tan/copper RF proximity fuze antenna strips centered in the quadrants BETWEEN the X-wings (0, 90, 180, 270 deg)
    xf0, xf1 = int((3.52 / L) * W), int((4.06 / L) * W)
    for v_ang in (0.0, 0.25, 0.50, 0.75):
        yc = int(v_ang * H)
        for dy in range(-5, 6):
            yy = (yc + dy) % H
            alb[yy, xf0:xf1, :] = np.array([0.62, 0.44, 0.24], dtype=np.float32)
            hgt[yy, xf0:xf1] += 0.18

    # 3 crisp aspect-corrected circular recessed ports between fin pairs on aft fuselage (ref3_hhq16_rear.jpg!)
    # UV aspect ratio: L=5.20 m along U, C=2*pi*0.17=1.068 m along V -> aspect = 4.87:1 (rx_u : ry_v = 1 : 4.87)
    yy_i, xx_i = np.ogrid[:H, :W]
    for y_port in (0.32, 0.45, 0.58):
        xp = int((y_port / L) * W)
        for v_ang in (0.0, 0.25, 0.50, 0.75):
            yp = int(v_ang * H)
            d2 = ((xx_i - xp) / 4.0) ** 2 + ((yy_i - yp) / 19.5) ** 2
            alb[d2 <= 1.0] = np.array([0.34, 0.36, 0.38], dtype=np.float32)
            hgt[d2 <= 1.0] -= 0.35

    # Aspect-corrected circular fastener rows near joints (subtle, never dashes!)
    for yj in (0.72, 0.80, 3.38, 3.46, Y_NOSE_BASE - 0.035):
        xr = int((yj / L) * W)
        for py in range(24, H, 64):
            ya, yb = max(0, py - 5), min(H, py + 6)
            xa, xb = max(0, xr - 1), min(W, xr + 2)
            alb[ya:yb, xa:xb, :] *= 0.86
            hgt[ya:yb, xa:xb] += 0.20

    # Evenly spaced pairs of dark recessed mounting-bolt pockets along each X-wing root (45, 135, 225, 315 deg — ref2 & ref3!)
    for v_ang in (0.125, 0.375, 0.625, 0.875):
        yc = int(v_ang * H)
        for y_bolt in (1.10, 1.48, 1.86, 2.24, 2.62, 2.98):
            xb_c = int((y_bolt / L) * W)
            for dv in (-28, 28):
                yp = (yc + dv) % H
                for dx_b in (-5, 5):
                    d2 = ((xx_i - (xb_c + dx_b)) / 2.6) ** 2 + ((yy_i - yp) / 11.0) ** 2
                    alb[d2 <= 1.0] = np.array([0.16, 0.17, 0.19], dtype=np.float32)
                    hgt[d2 <= 1.0] -= 0.42

    hgt = box_blur(hgt, r=1)

    # Light handling & launch-tube wear near aft end
    tail_wear = np.clip(1.0 - u / (0.28 / L), 0.0, 1.0)[..., None]
    alb = alb * (1.0 - 0.14 * tail_wear * (0.5 + 0.5 * n1[..., None]))

    rough = 0.34 + 0.04 * (n1 - 0.5) + 0.02 * (n2 - 0.5) + nose_m * 0.08 + tail_wear[..., 0] * 0.18
    rough = np.clip(rough, 0.22, 0.85)
    metal = np.zeros((H, W), dtype=np.float32)
    ao = np.clip(1.0 - np.abs(hgt) * 0.25, 0.72, 1.0)

    save_png(alb, os.path.join(TEX_DIR, "hhq16_albedo.png"), srgb=True)
    save_png(normal_from_height(hgt, strength=2.4), os.path.join(TEX_DIR, "hhq16_normal.png"), srgb=False)
    save_png(np.stack([ao, rough, metal], axis=-1), os.path.join(TEX_DIR, "hhq16_orm.png"), srgb=False)

    # Bold red "LY-80" stencil decal (matching ref2_hhq16_side.jpg)
    dec = render_stencil_rgba("LY-80", 1024, 320, color_rgb=(0.76, 0.13, 0.12))
    save_png(dec, os.path.join(TEX_DIR, "hhq16_decal.png"), srgb=True)


# ================================================================ Blender Helpers
def make_pbr_mat(name, alb_path, nrm_path, orm_path):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    t_alb = nt.nodes.new("ShaderNodeTexImage")
    t_alb.image = bpy.data.images.load(alb_path)
    t_alb.image.colorspace_settings.name = "sRGB"
    nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])

    t_nrm = nt.nodes.new("ShaderNodeTexImage")
    t_nrm.image = bpy.data.images.load(nrm_path)
    t_nrm.image.colorspace_settings.name = "Non-Color"
    n_node = nt.nodes.new("ShaderNodeNormalMap")
    nt.links.new(t_nrm.outputs["Color"], n_node.inputs["Color"])
    nt.links.new(n_node.outputs["Normal"], bsdf.inputs["Normal"])

    t_orm = nt.nodes.new("ShaderNodeTexImage")
    t_orm.image = bpy.data.images.load(orm_path)
    t_orm.image.colorspace_settings.name = "Non-Color"
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(t_orm.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])
    return mat


def make_solid_mat(name, color, rough=0.38, metal=0.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    return mat


def make_decal_mat(name, decal_path):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    mat.blend_method = "BLEND"
    mat.use_backface_culling = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = 0.34
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(decal_path)
    tex.image.colorspace_settings.name = "sRGB"
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def set_smooth_weighted(obj):
    """Preserve per-face smooth/flat flags so supersonic wings & TVC blocks stay crisp and faceted!"""
    bpy.context.view_layer.objects.active = obj
    mod = obj.modifiers.new("WeightedNormal", "WEIGHTED_NORMAL")
    mod.keep_sharp = True
    bpy.ops.object.modifier_apply(modifier=mod.name)


def add_tapered_rail(bm, uv_layer, y0, y1, r_base, h_rail, w_rail, angle_rad, mat_idx=0):
    """Aerodynamically tapered wing-root fairing rail (smooth sloped nose & tail ramps, zero blunt overhang)."""
    ca, sa = math.cos(angle_rad), math.sin(angle_rad)
    rad = Vector((ca, 0.0, sa))
    tan = Vector((-sa, 0.0, ca))
    stations = [
        (y0, 0.002, w_rail * 0.35),
        (y0 + 0.075, h_rail, w_rail),
        (y1 - 0.120, h_rail, w_rail),
        (y1, 0.002, w_rail * 0.35),
    ]
    rings = []
    for y, hh, ww in stations:
        r_in = r_base - 0.008
        r_out = r_base + hh
        rings.append([
            bm.verts.new(rad * r_in + Vector((0, y, 0)) - tan * (ww * 0.55)),
            bm.verts.new(rad * r_out + Vector((0, y, 0)) - tan * (ww * 0.42)),
            bm.verts.new(rad * r_out + Vector((0, y, 0)) + tan * (ww * 0.42)),
            bm.verts.new(rad * r_in + Vector((0, y, 0)) + tan * (ww * 0.55)),
        ])
    for ri in range(len(rings) - 1):
        for i in range(4):
            j = (i + 1) % 4
            f = bm.faces.new((rings[ri][i], rings[ri + 1][i], rings[ri + 1][j], rings[ri][j]))
            f.material_index = mat_idx
            f.smooth = False
            for lp in f.loops:
                lp[uv_layer].uv = (0.45, 0.50)
    f0 = bm.faces.new(list(reversed(rings[0])))
    f0.material_index = mat_idx
    f1 = bm.faces.new(rings[-1])
    f1.material_index = mat_idx


def add_lathe(bm, uv_layer, profile, segs=48, mat_idx=0, cap_start=False, cap_end=False):
    rings = []
    for y, r in profile:
        ring = []
        for i in range(segs):
            a = 2.0 * math.pi * i / segs
            ring.append(bm.verts.new((r * math.cos(a), y, r * math.sin(a))))
        rings.append((y, ring))

    for ri in range(len(rings) - 1):
        y0, r0 = rings[ri]
        y1, r1 = rings[ri + 1]
        u0, u1 = max(0.0, min(1.0, y0 / L)), max(0.0, min(1.0, y1 / L))
        for i in range(segs):
            j = (i + 1) % segs
            f = bm.faces.new((r0[i], r1[i], r1[j], r0[j]))
            f.material_index = mat_idx
            f.smooth = True
            f.loops[0][uv_layer].uv = (u0, i / segs)
            f.loops[1][uv_layer].uv = (u1, i / segs)
            f.loops[2][uv_layer].uv = (u1, (i + 1) / segs)
            f.loops[3][uv_layer].uv = (u0, (i + 1) / segs)

    if cap_start:
        f = bm.faces.new(list(reversed(rings[0][1])))
        f.material_index = mat_idx
    if cap_end:
        f = bm.faces.new(rings[-1][1])
        f.material_index = mat_idx


def add_beveled_wing(bm, uv_layer, ry0, ry1, ty0, ty1, span, t_root, t_tip, r_start, angle_rad, mat_idx=0):
    """6-point beveled hexagonal airfoil fin/strake (flat mid-chord faces + sharp beveled LE/TE)."""
    ca, sa = math.cos(angle_rad), math.sin(angle_rad)
    rad = Vector((ca, 0.0, sa))
    tan = Vector((-sa, 0.0, ca))

    def pts(r_off, y0, y1, th):
        c = y1 - y0
        yb1 = y0 + 0.14 * c
        yb2 = y1 - 0.14 * c
        return [
            bm.verts.new(rad * r_off + Vector((0, y1, 0))),
            bm.verts.new(rad * r_off + Vector((0, yb2, 0)) + tan * (th * 0.5)),
            bm.verts.new(rad * r_off + Vector((0, yb1, 0)) + tan * (th * 0.5)),
            bm.verts.new(rad * r_off + Vector((0, y0, 0))),
            bm.verts.new(rad * r_off + Vector((0, yb1, 0)) - tan * (th * 0.5)),
            bm.verts.new(rad * r_off + Vector((0, yb2, 0)) - tan * (th * 0.5)),
        ]

    rr = pts(r_start, ry0, ry1, t_root)
    rt = pts(r_start + span, ty0, ty1, t_tip)
    n = len(rr)
    for i in range(n):
        j = (i + 1) % n
        f = bm.faces.new((rr[i], rt[i], rt[j], rr[j]))
        f.material_index = mat_idx
        f.smooth = False
        for lp in f.loops:
            lp[uv_layer].uv = (0.40, 0.50)
    ft = bm.faces.new(rt)
    ft.material_index = mat_idx
    for lp in ft.loops:
        lp[uv_layer].uv = (0.40, 0.50)
    fr = bm.faces.new(list(reversed(rr)))
    fr.material_index = mat_idx


def add_box_oriented(bm, uv_layer, center, rad, tan, size_r, size_y, size_t, mat_idx=0):
    """Oriented box along (rad, +Y, tan) frame."""
    hr, hy, ht = size_r * 0.5, size_y * 0.5, size_t * 0.5
    yv = Vector((0, 1, 0))
    verts = []
    for sr in (-1, 1):
        for sy in (-1, 1):
            for st in (-1, 1):
                verts.append(bm.verts.new(center + rad * (sr * hr) + yv * (sy * hy) + tan * (st * ht)))
    # 6 quad faces
    faces_idx = [
        (0, 1, 3, 2), (4, 6, 7, 5),
        (0, 4, 5, 1), (2, 3, 7, 6),
        (0, 2, 6, 4), (1, 5, 7, 3),
    ]
    for fi in faces_idx:
        f = bm.faces.new([verts[i] for i in fi])
        f.material_index = mat_idx
        f.smooth = False
        for lp in f.loops:
            lp[uv_layer].uv = (0.35, 0.50)


def add_pod_along_y(bm, uv_layer, center_xz, y0, y1, radius, segs=16, mat_idx=0):
    """Bullet-shaped actuator pod along Y (used on HHQ-16 tail fins & root fairings)."""
    cx, cz = center_xz
    prof = [
        (y0, 0.001),
        (y0 + 0.035, radius * 0.85),
        (y0 + 0.065, radius),
        (y1 - 0.065, radius),
        (y1 - 0.030, radius * 0.80),
        (y1, 0.001),
    ]
    rings = []
    for y, rr in prof:
        ring = []
        for i in range(segs):
            a = 2.0 * math.pi * i / segs
            ring.append(bm.verts.new((cx + rr * math.cos(a), y, cz + rr * math.sin(a))))
        rings.append(ring)
    for ri in range(len(rings) - 1):
        for i in range(segs):
            j = (i + 1) % segs
            f = bm.faces.new((rings[ri][i], rings[ri + 1][i], rings[ri + 1][j], rings[ri][j]))
            f.material_index = mat_idx
            f.smooth = True
            for lp in f.loops:
                lp[uv_layer].uv = (0.45, 0.50)


def build_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    generate_textures()

    mat_body = make_pbr_mat(
        "HHQ16_BodyMat",
        os.path.join(TEX_DIR, "hhq16_albedo.png"),
        os.path.join(TEX_DIR, "hhq16_normal.png"),
        os.path.join(TEX_DIR, "hhq16_orm.png"),
    )
    # Dark maroon-brown phenolic/composite TVC collar (matching ref3_hhq16_rear.jpg)
    mat_phenolic = make_solid_mat("HHQ16_PhenolicTVC", (0.14, 0.055, 0.032), rough=0.44, metal=0.12)
    # Dark gunmetal/graphite TVC jet vanes & exhaust nozzle cone
    mat_graphite = make_solid_mat("HHQ16_GraphiteNozzle", (0.055, 0.058, 0.064), rough=0.46, metal=0.68)
    # Brushed dark steel clevis brackets & radial adjustment pins
    mat_steel = make_solid_mat("HHQ16_SteelHardware", (0.28, 0.30, 0.32), rough=0.34, metal=0.82)
    mat_decal = make_decal_mat("HHQ16_DecalMat", os.path.join(TEX_DIR, "hhq16_decal.png"))

    root = bpy.data.objects.new("HHQ16", None)
    bpy.context.collection.objects.link(root)

    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # ---------------- Main Fuselage + Tangent-Ogive Radome ----------------
    prof = [
        (Y_TVC_END, R * 0.96),
        (Y_TVC_END + 0.02, R),
        (0.76, R),
        (2.55, R),
        (3.42, R),
        (Y_NOSE_BASE, R),
    ]
    L_n = L - Y_NOSE_BASE
    rho = (R * R + L_n * L_n) / (2.0 * R)
    n_og = 24
    for k in range(1, n_og + 1):
        t = k / n_og
        x_og = L_n * t
        y = Y_NOSE_BASE + x_og
        r = max(0.002, math.sqrt(max(0.0, rho * rho - x_og * x_og)) + R - rho)
        prof.append((y, r))
    add_lathe(bm, uv, prof, segs=64, mat_idx=0, cap_end=True)

    # ---------------- Dark Maroon-Brown Phenolic TVC Collar (ref3_hhq16_rear.jpg) ----------------
    tvc_prof = [
        (0.000, R * 0.93),
        (0.012, R * 0.985),
        (0.142, R * 0.985),
        (Y_TVC_END + 0.004, R * 0.96),
    ]
    add_lathe(bm, uv, tvc_prof, segs=64, mat_idx=1)

    # Dark graphite recessed rocket exhaust nozzle cone
    noz_prof = [
        (0.000, R * 0.93),
        (0.000, R * 0.74),
        (0.055, R * 0.64),
        (0.145, R * 0.44),
        (0.220, R * 0.52),
        (0.240, 0.005),
    ]
    add_lathe(bm, uv, noz_prof, segs=48, mat_idx=2, cap_end=True)

    # 4 machined TVC actuator lugs, cylindrical radial pins & 4 sharp trapezoidal graphite jet vanes
    # Clocked at 45, 135, 225, 315 deg — directly aligned behind the X-fins and clevis straps (ref2 & ref3)!
    for k in range(4):
        ang = math.radians(45.0 + k * 90.0)
        ca, sa = math.cos(ang), math.sin(ang)
        rad = Vector((ca, 0.0, sa))
        tan = Vector((-sa, 0.0, ca))
        # Crisp faceted phenolic actuator lug on collar rim
        add_box_oriented(bm, uv, rad * (R * 0.84) + Vector((0, 0.058, 0)), rad, tan, 0.056, 0.105, 0.058, mat_idx=1)
        # Cylindrical machined radial adjustment stud protruding radially outward from collar lug (ref3_hhq16_rear.jpg)
        pin_segs = 14
        pin_r0, pin_r1 = R * 0.96, R * 1.11
        p_ring0, p_ring1 = [], []
        yv = Vector((0.0, 1.0, 0.0))
        for i in range(pin_segs):
            pa = 2.0 * math.pi * i / pin_segs
            off = tan * (0.0085 * math.cos(pa)) + yv * (0.0085 * math.sin(pa))
            p_ring0.append(bm.verts.new(rad * pin_r0 + Vector((0, 0.058, 0)) + off))
            p_ring1.append(bm.verts.new(rad * pin_r1 + Vector((0, 0.058, 0)) + off))
        for i in range(pin_segs):
            j = (i + 1) % pin_segs
            fp = bm.faces.new((p_ring0[i], p_ring1[i], p_ring1[j], p_ring0[j]))
            fp.material_index = 3
            fp.smooth = True
            for lp in fp.loops:
                lp[uv].uv = (0.35, 0.50)
        fc = bm.faces.new(p_ring1)
        fc.material_index = 3
        # Sharp-edged trapezoidal dark metallic jet vane paddle on machined pivot inside exhaust
        add_beveled_wing(
            bm, uv,
            ry0=0.012, ry1=0.095,
            ty0=0.020, ty1=0.080,
            span=-0.068, t_root=0.010, t_tip=0.005,
            r_start=R * 0.72, angle_rad=ang, mat_idx=2,
        )

    # ---------------- 4 X-Configuration (45, 135, 225, 315 deg) Strakes, Tapered Rails, Tail Fins & Pods ----------------
    for k in range(4):
        ang = math.radians(45.0 + k * 90.0)
        ca, sa = math.cos(ang), math.sin(ang)
        rad = Vector((ca, 0.0, sa))
        tan = Vector((-sa, 0.0, ca))

        # Accurate-span (~0.40 D) low-aspect-ratio supersonic strake wing (flat faceted double-wedge!)
        add_beveled_wing(
            bm, uv,
            ry0=Y_STRAKE_AFT, ry1=Y_STRAKE_FWD,
            ty0=Y_STRAKE_AFT + 0.04, ty1=Y_STRAKE_FWD - 0.22,
            span=0.135, t_root=0.020, t_tip=0.006,
            r_start=R - 0.008, angle_rad=ang, mat_idx=0,
        )

        # Smoothly tapered aerodynamic wing-root rail (ends just ahead of LY-80, zero blunt overhang!)
        add_tapered_rail(bm, uv, Y_STRAKE_AFT - 0.04, Y_FAIRING_FWD, R, 0.020, 0.036, ang, mat_idx=0)

        # Evenly spaced pairs of dark recessed mounting-bolt pockets along BOTH sides of each wing-root rail (ref2 & ref3!)
        for y_bolt in (1.12, 1.50, 1.88, 2.26, 2.64, 3.00):
            for s_t in (-1.0, 1.0):
                for dy_b in (-0.018, 0.018):
                    add_box_oriented(
                        bm, uv,
                        center=rad * (R + 0.012) + Vector((0, y_bolt + dy_b, 0)) + tan * (s_t * 0.017),
                        rad=rad, tan=tan,
                        size_r=0.007, size_y=0.014, size_t=0.004,
                        mat_idx=2,
                    )

        # Clipped-delta / swept-trapezoidal tail control fin (flat faceted double-wedge!)
        add_beveled_wing(
            bm, uv,
            ry0=Y_TAIL_AFT, ry1=Y_TAIL_FWD,
            ty0=Y_TAIL_AFT - 0.04, ty1=Y_TAIL_FWD - 0.17,
            span=0.285, t_root=0.022, t_tip=0.007,
            r_start=R - 0.008, angle_rad=ang, mat_idx=0,
        )

        # Stubby rounded-nose/rounded-tail actuator pod embedded across fin mid-chord (ref2 & ref3!)
        pod_r = R + 0.072
        add_pod_along_y(bm, uv, (pod_r * ca, pod_r * sa), 0.19, 0.49, 0.022, segs=16, mat_idx=0)

        # Slotted steel clevis bracket (twin side rails + dark lightening-slot interior) bridging aft fuselage to TVC lug
        for s_t in (-1.0, 1.0):
            add_box_oriented(
                bm, uv,
                center=rad * (R + 0.011) + Vector((0, 0.135, 0)) + tan * (s_t * 0.012),
                rad=rad, tan=tan,
                size_r=0.008, size_y=0.115, size_t=0.006,
                mat_idx=3,
            )
        add_box_oriented(
            bm, uv,
            center=rad * (R + 0.009) + Vector((0, 0.135, 0)),
            rad=rad, tan=tan,
            size_r=0.006, size_y=0.090, size_t=0.014,
            mat_idx=2,
        )

    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    mesh_body = bpy.data.meshes.new("HHQ16_Body")
    bm.to_mesh(mesh_body)
    bm.free()
    obj_body = bpy.data.objects.new("HHQ16_Body", mesh_body)
    for m in (mat_body, mat_phenolic, mat_graphite, mat_steel):
        obj_body.data.materials.append(m)
    bpy.context.collection.objects.link(obj_body)
    obj_body.parent = root
    set_smooth_weighted(obj_body)

    # ---------------- Flush Unmirrored "LY-80" Decals centered at 0 / 180 deg (between X-wings, ref2_hhq16_side.jpg!) ----------------
    for side_name, side_sign in (("HHQ16_Decal_L", -1.0), ("HHQ16_Decal_R", 1.0)):
        bm_d = bmesh.new()
        uv_d = bm_d.loops.layers.uv.new("UVMap")
        r_dec = R + 0.0020
        y0, y1 = 2.68, 3.22
        n_arc = 12
        ang_center = 0.0  # centered on horizontal side midline, directly between the 45 deg X-strakes!
        arc_half = math.radians(17.5)
        u_y0 = 1.0 if side_sign < 0 else 0.0
        u_y1 = 0.0 if side_sign < 0 else 1.0
        rings = []
        for y_val, u_val in ((y0, u_y0), (y1, u_y1)):
            ring = []
            for i in range(n_arc + 1):
                t = i / n_arc
                th = ang_center - arc_half + 2.0 * arc_half * t
                x = side_sign * r_dec * math.cos(th)
                z = r_dec * math.sin(th)
                ring.append((bm_d.verts.new((x, y_val, z)), t))
            rings.append((u_val, ring))
        uA, rA = rings[0]
        uB, rB = rings[1]
        for i in range(n_arc):
            v0A, t0 = rA[i]
            v1A, t1 = rA[i + 1]
            v0B, _ = rB[i]
            v1B, _ = rB[i + 1]
            if side_sign > 0:
                f = bm_d.faces.new((v0A, v0B, v1B, v1A))
                uvs = ((uA, t0), (uB, t0), (uB, t1), (uA, t1))
            else:
                f = bm_d.faces.new((v0A, v1A, v1B, v0B))
                uvs = ((uA, t0), (uA, t1), (uB, t1), (uB, t0))
            f.smooth = True
            for lp, uv_pt in zip(f.loops, uvs):
                lp[uv_d].uv = uv_pt
        m_dec = bpy.data.meshes.new(side_name)
        bm_d.to_mesh(m_dec)
        bm_d.free()
        o_dec = bpy.data.objects.new(side_name, m_dec)
        o_dec.data.materials.append(mat_decal)
        bpy.context.collection.objects.link(o_dec)
        o_dec.parent = root

    # ---------------- Far LOD Mesh (HHQ16_Far) ----------------
    bm_far = bmesh.new()
    uv_far = bm_far.loops.layers.uv.new("UVMap")
    add_lathe(bm_far, uv_far, [(0.0, R * 0.94), (4.20, R), (5.20, 0.01)], segs=8, mat_idx=0, cap_start=True, cap_end=True)
    for k in range(4):
        ang = math.radians(45.0 + k * 90.0)
        add_beveled_wing(bm_far, uv_far, Y_STRAKE_AFT, Y_STRAKE_FWD, Y_STRAKE_AFT + 0.04, Y_STRAKE_FWD - 0.22, 0.135, 0.02, 0.01, R - 0.01, ang, 0)
        add_beveled_wing(bm_far, uv_far, Y_TAIL_AFT, Y_TAIL_FWD, Y_TAIL_AFT - 0.04, Y_TAIL_FWD - 0.17, 0.285, 0.02, 0.01, R - 0.01, ang, 0)
    bmesh.ops.triangulate(bm_far, faces=[f for f in bm_far.faces if len(f.verts) > 4])
    m_far = bpy.data.meshes.new("HHQ16_Far")
    bm_far.to_mesh(m_far)
    bm_far.free()
    o_far = bpy.data.objects.new("HHQ16_Far", m_far)
    o_far.data.materials.append(mat_body)
    bpy.context.collection.objects.link(o_far)
    o_far.parent = root

    # ---------------- Runtime Empties ----------------
    for name, loc in (("Nozzle", (0.0, 0.0, 0.0)), ("Exhaust_Sustainer", (0.0, 0.0, 0.0)), ("Nose_Tip", (0.0, L, 0.0))):
        e = bpy.data.objects.new(name, None)
        e.empty_display_size = 0.20
        e.location = loc
        bpy.context.collection.objects.link(e)
        e.parent = root

    # ---------------- Export glTF ----------------
    bpy.ops.object.select_all(action="SELECT")
    gltf_path = os.path.join(OUT_DIR, "hhq16.gltf")
    bpy.ops.export_scene.gltf(
        filepath=gltf_path,
        export_format="GLTF_SEPARATE",
        export_texture_dir="textures",
        export_yup=True,
        export_apply=True,
        export_normals=True,
        export_tangents=True,
    )

    tri_lod0 = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in bpy.data.objects if o.type == "MESH" and o.name != "HHQ16_Far")
    tri_far = sum(len(p.vertices) - 2 for p in o_far.data.polygons)
    print(f"HHQ16 exported: {gltf_path} | LOD0 tris={tri_lod0}, Far tris={tri_far}")
    return o_far


def render_studio(o_far):
    o_far.hide_render = True
    o_far.hide_viewport = True

    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = 1440
    scene.render.resolution_y = 900
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"

    world = bpy.data.worlds.new("Studio")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.15, 0.18, 0.23, 1.0)
    bg.inputs["Strength"].default_value = 0.9

    def add_light(name, loc, rot_deg, energy, size=3.5, color=(1, 1, 1)):
        ld = bpy.data.lights.new(name, type="AREA")
        ld.energy = energy
        ld.color = color
        ld.size = size
        lo = bpy.data.objects.new(name, ld)
        lo.location = loc
        lo.rotation_euler = tuple(math.radians(a) for a in rot_deg)
        bpy.context.collection.objects.link(lo)

    add_light("Key", (-4.8, 4.5, 4.8), (48, 0, -135), 950, size=4.5, color=(1.0, 0.98, 0.94))
    add_light("Fill", (5.5, 1.8, 3.0), (62, 0, 115), 420, size=5.5, color=(0.82, 0.90, 1.0))
    add_light("Rim", (0.5, -4.5, 3.2), (58, 0, 0), 650, size=3.5, color=(0.96, 0.97, 1.0))

    cam_d = bpy.data.cameras.new("Cam")
    cam = bpy.data.objects.new("Cam", cam_d)
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    def shoot(fname, loc, target, lens=55):
        cam_d.lens = lens
        cam.location = Vector(loc)
        cam.rotation_euler = (Vector(target) - cam.location).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(RENDER_DIR, fname)
        bpy.ops.render.render(write_still=True)

    # 5 views matching ref1 (3/4 front), ref2 (side), ref3 (3/4 rear TVC close-up), nose/strake close-up, opposite side
    shoot("hhq16_view1_34_front.png", (-4.2, 6.8, 1.65), (0.0, 2.75, 0.0), lens=50)
    shoot("hhq16_view2_side.png", (-7.8, 2.60, 0.25), (0.0, 2.60, 0.0), lens=52)
    shoot("hhq16_view3_rear_tvc.png", (-1.55, -1.65, 0.62), (0.0, 0.45, 0.0), lens=62)
    shoot("hhq16_view4_forebody_closeup.png", (-2.2, 4.8, 0.85), (0.0, 3.60, 0.0), lens=60)
    shoot("hhq16_view5_opposite_side.png", (6.2, 1.6, 1.35), (0.0, 2.65, 0.0), lens=50)
    print("HHQ16 studio renders complete.")


if __name__ == "__main__":
    far_obj = build_scene()
    render_studio(far_obj)
