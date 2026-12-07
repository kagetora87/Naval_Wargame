r"""HHQ-10 (FL-3000N) Short-Range Naval Point-Defense SAM — AAA parametric build script.

Built for Naval Wargame in headless Blender 5.2 (bpy).
Coordinate convention (export_yup=True):
  Blender +Y = nose forward, +X = starboard, +Z = up
  Tail nozzle at Y = 0.00 m, nose IR dome tip at Y = +2.00 m -> Godot -Z forward, +Y up.

Exact 1:1 dimensions (from published FL-3000N / HHQ-10 specs & ref1_hhq10_side.jpg):
  Length:   2.00 m (RF interferometer tips extend to Y = 2.025 m)
  Diameter: 0.120 m (R = 0.060 m)
  Fin span: 0.30 m (R_tip = 0.150 m)

Named runtime nodes (compatible with weapons/Interceptor.cs):
  HHQ10          root empty
  HHQ10_Body     body, ogive nose, black IR seeker dome + bezel, 2 RF prongs, 4 canards, nozzle
  HHQ10_Fin_1..4 4 cruciform tail fins (origin at body root hinge for fold/unfold)
  HHQ10_Decal_L/R flush unmirrored FL-3000N stencil decals (both sides read left-to-right)
  HHQ10_Far      low-poly far LOD mesh (~50 tris)
  Nozzle         empty at (0, 0, 0)
  Nose_Tip       empty at (0, 2.00, 0)
  Body_Mid       empty at (0, 1.00, 0)

Usage:
  D:\Blender\blender.exe -b --python "D:\Naval Wargame\tools\blender\hhq10\build_hhq10.py"
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT_DIR = os.path.join(ROOT, "assets", "weapons", "hhq10")
TEX_DIR = os.path.join(OUT_DIR, "textures")
RENDER_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\a4fe0ccc-c62e-4b25-962b-eb0a849707a2"

os.makedirs(TEX_DIR, exist_ok=True)
os.makedirs(RENDER_DIR, exist_ok=True)

# Parametric dimensions (meters)
L = 2.00
R = 0.060
Y_BOATTAIL = 0.11
Y_FIN_AFT = 0.075
Y_FIN_FWD = 0.245
Y_JOINT_AFT = 0.295
Y_JOINT_MOT = 1.24
Y_BAND_AFT = 1.43
Y_BAND_FWD = 1.485
Y_CANARD_AFT = 1.495
Y_CANARD_FWD = 1.610
Y_NOSE_BASE = 1.72
Y_DOME_BASE = 1.958
R_DOME = 0.030


# ================================================================ PBR Texture Generation (2048x2048)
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
        out += amp * tileable_noise(h, w, seed + i * 17, g, g)
        amp *= 0.5
    return out / 0.9375


def normal_from_height(hgt, strength=2.5):
    gx = (np.roll(hgt, -1, axis=1) - np.roll(hgt, 1, axis=1)) * 0.5 * strength
    gy = (np.roll(hgt, -1, axis=0) - np.roll(hgt, 1, axis=0)) * 0.5 * strength
    nz = np.ones_like(hgt)
    inv = 1.0 / np.sqrt(gx * gx + gy * gy + nz * nz)
    nrm = np.stack([-gx * inv, -gy * inv, nz * inv], axis=-1)
    return np.clip(nrm * 0.5 + 0.5, 0.0, 1.0)


def save_png(arr, path, srgb=True):
    """Save float32 (H, W, 3|4) array in [0, 1] as PNG via Blender."""
    h, w = arr.shape[:2]
    if arr.shape[2] == 3:
        rgba = np.concatenate([arr, np.ones((h, w, 1), np.float32)], axis=-1)
    else:
        rgba = arr.astype(np.float32)
    flat = np.clip(rgba[::-1], 0.0, 1.0).astype(np.float32).ravel()
    img = bpy.data.images.new("_tmp_tex", width=w, height=h, alpha=(arr.shape[2] == 4))
    img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    img.pixels.foreach_set(flat)
    img.update()
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def box_blur(arr, r=2):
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


# Smooth anti-aliased SDF vector glyph renderer for crisp condensed military lettering (zero pixelation!)
def _sd_seg(px, py, ax, ay, bx, by):
    pax, pay = px - ax, py - ay
    bax, bay = bx - ax, by - ay
    h = np.clip((pax * bax + pay * bay) / (bax * bax + bay * bay + 1e-8), 0.0, 1.0)
    return np.hypot(pax - bax * h, pay - bay * h)


def _sd_oval(px, py, cx, cy, rx, ry):
    # Gradient-normalized ellipse SDF so horizontal & vertical strokes have identical uniform width!
    dx = (px - cx) / rx
    dy = (py - cy) / ry
    f = np.hypot(dx, dy) - 1.0
    gx = dx / (rx * np.maximum(f + 1.0, 1e-4))
    gy = dy / (ry * np.maximum(f + 1.0, 1e-4))
    return np.abs(f) / np.maximum(np.hypot(gx, gy), 1e-5)


def render_stencil_rgba(text, w, h, color_rgb=(0.11, 0.30, 0.62)):
    """Render razor-sharp anti-aliased condensed sans-serif text in pure NumPy."""
    rgba = np.zeros((h, w, 4), dtype=np.float32)
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    n = len(text)
    gw = w * 0.84 / (n * 1.18 - 0.18)
    gh = h * 0.66
    stroke = max(3.0, gh * 0.115)
    x0 = (w - (n * 1.18 - 0.18) * gw) * 0.5
    y0 = (h - gh) * 0.5
    dist = np.full((h, w), 1e6, dtype=np.float32)

    for idx, ch in enumerate(text):
        cx = x0 + idx * 1.18 * gw
        # Normalized local coords inside glyph box [0..1, 0..1]
        def seg(x1, y1, x2, y2):
            nonlocal dist
            d = _sd_seg(xx, yy, cx + x1 * gw, y0 + y1 * gh, cx + x2 * gw, y0 + y2 * gh)
            dist = np.minimum(dist, d)

        if ch == "F":
            seg(0.15, 0.08, 0.15, 0.92)
            seg(0.15, 0.08, 0.88, 0.08)
            seg(0.15, 0.48, 0.76, 0.48)
        elif ch == "L":
            seg(0.15, 0.08, 0.15, 0.92)
            seg(0.15, 0.92, 0.88, 0.92)
        elif ch == "-":
            seg(0.18, 0.50, 0.82, 0.50)
        elif ch == "N":
            seg(0.14, 0.92, 0.14, 0.08)
            seg(0.14, 0.08, 0.86, 0.92)
            seg(0.86, 0.92, 0.86, 0.08)
        elif ch == "0":
            # Rounded stadium oval
            r_x, r_y = 0.36 * gw, 0.42 * gh
            d = _sd_oval(xx, yy, cx + 0.50 * gw, y0 + 0.50 * gh, r_x, r_y)
            dist = np.minimum(dist, d)
        elif ch == "3":
            # Upper & lower arcs of '3'
            r_x, r_y = 0.36 * gw, 0.21 * gh
            d1 = _sd_oval(xx, yy, cx + 0.48 * gw, y0 + 0.29 * gh, r_x, r_y)
            d1 = np.where((xx < cx + 0.42 * gw) & (yy > y0 + 0.24 * gh) & (yy < y0 + 0.48 * gh), 1e6, d1)
            d2 = _sd_oval(xx, yy, cx + 0.48 * gw, y0 + 0.71 * gh, r_x, r_y)
            d2 = np.where((xx < cx + 0.42 * gw) & (yy > y0 + 0.52 * gh) & (yy < y0 + 0.76 * gh), 1e6, d2)
            dist = np.minimum(dist, np.minimum(d1, d2))
            seg(0.38, 0.50, 0.55, 0.50)

    # Crisp anti-aliased edge
    alpha = np.clip((stroke * 0.55 - dist) / 1.8 + 0.5, 0.0, 1.0)
    rgba[..., 0] = color_rgb[0]
    rgba[..., 1] = color_rgb[1]
    rgba[..., 2] = color_rgb[2]
    rgba[..., 3] = alpha * 0.96
    return rgba


def generate_textures():
    W, H = 2048, 2048
    n1 = fbm(H, W, 101)
    n2 = fbm(H, W, 202)
    u = (np.arange(W, dtype=np.float32) / W)[None, :]   # along missile length Y/L (0=tail, 1=nose)

    # Warm satin naval white (matches ref1_hhq10_side.jpg)
    base_col = np.array([0.915, 0.908, 0.882], dtype=np.float32)
    alb = base_col[None, None, :] * (0.97 + 0.04 * n1[..., None] + 0.02 * n2[..., None])

    # Subtle warmer nose dielectric tint forward of Y_NOSE_BASE
    nose_mask = np.clip((u - Y_NOSE_BASE / L) * 40.0, 0.0, 1.0)
    alb = alb * (1.0 - 0.015 * nose_mask[..., None]) + np.array([0.93, 0.92, 0.88])[None, None, :] * (0.015 * nose_mask[..., None])

    hgt = (n2 - 0.5) * 0.08

    # Deep cobalt/navy blue warhead/guidance band (unified satin finish matching ref1_hhq10_side.jpg)
    x_b0 = int((Y_BAND_AFT / L) * W)
    x_b1 = int((Y_BAND_FWD / L) * W)
    alb[:, x_b0:x_b1, :] = np.array([22 / 255.0, 54 / 255.0, 118 / 255.0], dtype=np.float32)
    alb[:, max(0, x_b0 - 4):x_b0, :] = np.array([0.82, 0.83, 0.84], dtype=np.float32)

    # Section joint seams (clear of fin roots!)
    for yj, w_px in ((Y_JOINT_AFT, 2), (Y_JOINT_MOT, 3), (Y_BAND_AFT, 2), (Y_BAND_FWD, 2), (Y_NOSE_BASE, 2)):
        xj = int((yj / L) * W)
        xa, xb = max(0, xj - w_px // 2), min(W, xj + (w_px + 1) // 2)
        alb[:, xa:xb, :] = np.array([0.34, 0.35, 0.37], dtype=np.float32)
        hgt[:, max(0, xa - 1):min(W, xb + 1)] -= 0.40

    # Aspect-corrected circular rivets (U covers L=2.0m, V covers 2*pi*R=0.377m -> aspect ~5.3:1)
    for yj in (Y_JOINT_AFT + 0.018, Y_JOINT_MOT - 0.018, Y_JOINT_MOT + 0.018, Y_NOSE_BASE - 0.018):
        xr = int((yj / L) * W)
        for py in range(24, H, 64):
            ya, yb = max(0, py - 6), min(H, py + 7)
            xa, xb = max(0, xr - 1), min(W, xr + 2)
            alb[ya:yb, xa:xb, :] *= 0.84
            hgt[ya:yb, xa:xb] += 0.25

    # Small dark service hatches / umbilical ports along motor body
    for (yu, vu, rw, rh) in ((0.62, 0.25, 22, 16), (0.62, 0.75, 22, 16), (1.08, 0.50, 26, 20)):
        xc, yc = int((yu / L) * W), int(vu * H)
        alb[yc - rh:yc - rh + 2, xc - rw:xc + rw, :] = 0.35
        alb[yc + rh - 2:yc + rh, xc - rw:xc + rw, :] = 0.35
        alb[yc - rh:yc + rh, xc - rw:xc - rw + 2, :] = 0.35
        alb[yc - rh:yc + rh, xc + rw - 2:xc + rw, :] = 0.35
        hgt[yc - rh:yc - rh + 3, xc - rw:xc + rw] -= 0.35
        hgt[yc + rh - 3:yc + rh, xc - rw:xc + rw] -= 0.35
        hgt[yc - rh:yc + rh, xc - rw:xc - rw + 3] -= 0.35
        hgt[yc - rh:yc + rh, xc + rw - 3:xc + rw] -= 0.35

    hgt = box_blur(hgt, r=1)

    # Subtle handling scuffs & light exhaust soot at the very tail
    tail_soot = np.clip(1.0 - u / (0.14 / L), 0.0, 1.0)[..., None]
    alb = alb * (1.0 - 0.25 * tail_soot * (0.6 + 0.4 * n1[..., None]))

    # Roughness: unified satin painted finish (~0.34) across body & blue band, rougher tail soot
    rough = 0.34 + 0.05 * (n1 - 0.5) + 0.03 * (n2 - 0.5)
    rough = np.clip(rough + tail_soot[..., 0] * 0.32, 0.22, 0.90)
    metal = np.zeros((H, W), dtype=np.float32)
    ao = np.clip(1.0 - np.abs(hgt) * 0.25 - tail_soot[..., 0] * 0.15, 0.65, 1.0)

    nrm = normal_from_height(hgt, strength=2.6)
    orm = np.stack([ao, rough, metal], axis=-1)

    save_png(alb, os.path.join(TEX_DIR, "hhq10_albedo.png"), srgb=True)
    save_png(nrm, os.path.join(TEX_DIR, "hhq10_normal.png"), srgb=False)
    save_png(orm, os.path.join(TEX_DIR, "hhq10_orm.png"), srgb=False)

    # Tall, bold, condensed "FL-3000N" stencil matching ref1_hhq10_side.jpg
    dec_rgba = render_stencil_rgba("FL-3000N", 1024, 384, color_rgb=(0.10, 0.24, 0.50))
    save_png(dec_rgba, os.path.join(TEX_DIR, "hhq10_decal.png"), srgb=True)


# ================================================================ Blender Helpers
def make_pbr_mat(name, alb_path, nrm_path, orm_path):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tex_alb = nt.nodes.new("ShaderNodeTexImage")
    tex_alb.image = bpy.data.images.load(alb_path)
    tex_alb.image.colorspace_settings.name = "sRGB"
    nt.links.new(tex_alb.outputs["Color"], bsdf.inputs["Base Color"])

    tex_nrm = nt.nodes.new("ShaderNodeTexImage")
    tex_nrm.image = bpy.data.images.load(nrm_path)
    tex_nrm.image.colorspace_settings.name = "Non-Color"
    nrm_node = nt.nodes.new("ShaderNodeNormalMap")
    nt.links.new(tex_nrm.outputs["Color"], nrm_node.inputs["Color"])
    nt.links.new(nrm_node.outputs["Normal"], bsdf.inputs["Normal"])

    tex_orm = nt.nodes.new("ShaderNodeTexImage")
    tex_orm.image = bpy.data.images.load(orm_path)
    tex_orm.image.colorspace_settings.name = "Non-Color"
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(tex_orm.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])
    return mat


def make_solid_mat(name, color, rough=0.35, metal=0.0, coat=0.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    if "Coat Weight" in bsdf.inputs:
        bsdf.inputs["Coat Weight"].default_value = coat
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
    bsdf.inputs["Roughness"].default_value = 0.35
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(decal_path)
    tex.image.colorspace_settings.name = "sRGB"
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def set_smooth_weighted(obj):
    bpy.context.view_layer.objects.active = obj
    for p in obj.data.polygons:
        p.use_smooth = True
    mod = obj.modifiers.new("WeightedNormal", "WEIGHTED_NORMAL")
    mod.keep_sharp = True
    bpy.ops.object.modifier_apply(modifier=mod.name)


def add_lathe_section(bm, uv_layer, profile, segs=48, mat_idx=0, cap_start=False, cap_end=False):
    """profile: list of (y, r) pairs."""
    rings = []
    for y, r in profile:
        ring = []
        for i in range(segs):
            a = 2.0 * math.pi * i / segs
            v = bm.verts.new((r * math.cos(a), y, r * math.sin(a)))
            ring.append(v)
        rings.append((y, ring))

    for ri in range(len(rings) - 1):
        y0, r0 = rings[ri]
        y1, r1 = rings[ri + 1]
        u0, u1 = max(0.0, min(1.0, y0 / L)), max(0.0, min(1.0, y1 / L))
        for i in range(segs):
            j = (i + 1) % segs
            v0, v1 = i / segs, (i + 1) / segs
            f = bm.faces.new((r0[i], r1[i], r1[j], r0[j]))
            f.material_index = mat_idx
            f.smooth = True
            f.loops[0][uv_layer].uv = (u0, v0)
            f.loops[1][uv_layer].uv = (u1, v0)
            f.loops[2][uv_layer].uv = (u1, v1)
            f.loops[3][uv_layer].uv = (u0, v1)

    if cap_start:
        y0, r0 = rings[0]
        f = bm.faces.new(list(reversed(r0)))
        f.material_index = mat_idx
    if cap_end:
        y1, r1 = rings[-1]
        f = bm.faces.new(r1)
        f.material_index = mat_idx


def add_fin_bmesh(bm, uv_layer, root_y0, root_y1, tip_y0, tip_y1, span, t_root, t_tip, r_start, angle_rad, mat_idx=0):
    """Build a crisp double-wedge diamond airfoil fin at radial angle_rad around Y axis."""
    ca, sa = math.cos(angle_rad), math.sin(angle_rad)
    rad_dir = Vector((ca, 0.0, sa))
    tan_dir = Vector((-sa, 0.0, ca))

    def ring_pts(r_off, y0, y1, th):
        ym = 0.5 * (y0 + y1)
        p_le = rad_dir * r_off + Vector((0.0, y1, 0.0))
        p_t1 = rad_dir * r_off + Vector((0.0, ym, 0.0)) + tan_dir * (th * 0.5)
        p_te = rad_dir * r_off + Vector((0.0, y0, 0.0))
        p_t2 = rad_dir * r_off + Vector((0.0, ym, 0.0)) - tan_dir * (th * 0.5)
        return [bm.verts.new(p) for p in (p_le, p_t1, p_te, p_t2)]

    r_root = ring_pts(r_start, root_y0, root_y1, t_root)
    r_tip = ring_pts(r_start + span, tip_y0, tip_y1, t_tip)

    for i in range(4):
        j = (i + 1) % 4
        f = bm.faces.new((r_root[i], r_tip[i], r_tip[j], r_root[j]))
        f.material_index = mat_idx
        f.smooth = False
        for lp in f.loops:
            lp[uv_layer].uv = (0.35, 0.5)

    # Tip cap & root cap
    ft = bm.faces.new(r_tip)
    ft.material_index = mat_idx
    for lp in ft.loops:
        lp[uv_layer].uv = (0.35, 0.5)
    fr = bm.faces.new(list(reversed(r_root)))
    fr.material_index = mat_idx


def add_rf_prong(bm, uv_layer, sign_z, mat_idx=0):
    """Sleek passive RF interferometer antenna prong tucked inside fuselage silhouette (ref1_hhq10_side.jpg)."""
    r_probe = 0.0072
    z_probe = sign_z * 0.0435

    # Smooth hemispherical tip (zero stepped crease) + slender probe body
    segs = 24
    probe_prof = [
        (1.735, 0.002),
        (1.765, r_probe * 0.88),
        (1.800, r_probe),
        (2.008, r_probe),
    ]
    for k in range(1, 7):
        phi = (math.pi * 0.5) * (k / 6.0)
        probe_prof.append((2.008 + r_probe * 1.15 * math.sin(phi), max(0.0005, r_probe * math.cos(phi))))
    rings = []
    for y, rr in probe_prof:
        ring = []
        for i in range(segs):
            a = 2.0 * math.pi * i / segs
            v = bm.verts.new((rr * math.cos(a), y, z_probe + rr * math.sin(a)))
            ring.append(v)
        rings.append(ring)
    for ri in range(len(rings) - 1):
        for i in range(segs):
            j = (i + 1) % segs
            f = bm.faces.new((rings[ri][i], rings[ri + 1][i], rings[ri + 1][j], rings[ri][j]))
            f.material_index = mat_idx
            f.smooth = True
            for lp in f.loops:
                lp[uv_layer].uv = (0.85, 0.5)

    # Sleek forward-extending streamlined blade pylon blending cleanly from nose cone into probe
    z_in = sign_z * 0.028
    z_out = sign_z * 0.043
    th = 0.0065
    pts_in = [
        bm.verts.new((0.0, 1.945, z_in)),
        bm.verts.new((th * 0.5, 1.855, z_in)),
        bm.verts.new((0.0, 1.725, z_in)),
        bm.verts.new((-th * 0.5, 1.855, z_in)),
    ]
    pts_out = [
        bm.verts.new((0.0, 1.965, z_out)),
        bm.verts.new((th * 0.45, 1.855, z_out)),
        bm.verts.new((0.0, 1.745, z_out)),
        bm.verts.new((-th * 0.45, 1.855, z_out)),
    ]
    if sign_z < 0:
        pts_in, pts_out = pts_out, pts_in
    for i in range(4):
        j = (i + 1) % 4
        f = bm.faces.new((pts_in[i], pts_out[i], pts_out[j], pts_in[j]))
        f.material_index = mat_idx
        f.smooth = True
        for lp in f.loops:
            lp[uv_layer].uv = (0.85, 0.5)


def build_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    generate_textures()

    mat_body = make_pbr_mat(
        "HHQ10_BodyMat",
        os.path.join(TEX_DIR, "hhq10_albedo.png"),
        os.path.join(TEX_DIR, "hhq10_normal.png"),
        os.path.join(TEX_DIR, "hhq10_orm.png"),
    )
    mat_dome = make_solid_mat("HHQ10_IRDome", (0.015, 0.016, 0.020), rough=0.05, metal=0.05, coat=1.0)
    mat_bezel = make_solid_mat("HHQ10_Bezel", (0.18, 0.19, 0.21), rough=0.30, metal=0.85)
    mat_nozzle = make_solid_mat("HHQ10_Nozzle", (0.08, 0.08, 0.09), rough=0.45, metal=0.75)
    mat_decal = make_decal_mat("HHQ10_DecalMat", os.path.join(TEX_DIR, "hhq10_decal.png"))

    root = bpy.data.objects.new("HHQ10", None)
    bpy.context.collection.objects.link(root)

    # ---------------- Main Body Mesh ----------------
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # Fuselage profile (Y, R) from aft nozzle to nose dome bezel
    body_prof = [
        (0.000, 0.044),
        (0.030, 0.048),
        (0.080, 0.055),
        (Y_BOATTAIL, R),
        (0.350, R),
        (Y_JOINT_MOT, R),
        (Y_BAND_AFT, R),
        (Y_BAND_FWD, R),
        (Y_NOSE_BASE, R),
    ]
    # Smooth tapered ogive nose from Y_NOSE_BASE to Y_DOME_BASE
    n_nose = 14
    for k in range(1, n_nose + 1):
        t = k / n_nose
        y = Y_NOSE_BASE + (Y_DOME_BASE - Y_NOSE_BASE) * t
        # Gentle convex ogive blending from R to R_DOME
        r = R_DOME + (R - R_DOME) * (1.0 - t ** 1.35)
        body_prof.append((y, r))

    add_lathe_section(bm, uv, body_prof, segs=64, mat_idx=0)

    # Flush dark seam ring (zero protruding collar — nose cone tapers smoothly into black IR dome!)
    bezel_prof = [
        (Y_DOME_BASE, R_DOME),
        (Y_DOME_BASE + 0.003, R_DOME - 0.0006),
    ]
    add_lathe_section(bm, uv, bezel_prof, segs=64, mat_idx=2)

    # Glossy black hemispherical IR dome
    dome_prof = []
    n_dome = 16
    dome_len = L - (Y_DOME_BASE + 0.003)
    for k in range(n_dome + 1):
        phi = (math.pi * 0.5) * (k / n_dome)
        y = (Y_DOME_BASE + 0.003) + dome_len * math.sin(phi)
        r = max(0.0005, (R_DOME - 0.0006) * math.cos(phi))
        dome_prof.append((y, r))
    add_lathe_section(bm, uv, dome_prof, segs=64, mat_idx=1, cap_end=True)

    # Smooth 64-segment recessed rocket exhaust nozzle bell with crisp beveled lip
    noz_prof = [
        (0.000, 0.044),
        (-0.003, 0.0432),
        (-0.006, 0.0410),
        (-0.004, 0.0375),
        (0.002, 0.0355),
        (0.034, 0.0215),
        (0.056, 0.0275),
        (0.068, 0.002),
    ]
    add_lathe_section(bm, uv, noz_prof, segs=64, mat_idx=3, cap_end=True)

    # Two prominent passive RF interferometer prongs (+Z top, -Z bottom)
    add_rf_prong(bm, uv, +1.0, mat_idx=0)
    add_rf_prong(bm, uv, -1.0, mat_idx=0)

    # Two slim horizontal rolling-airframe steering canard fins right ahead of the blue band
    for ang_deg in (0.0, 180.0):
        add_fin_bmesh(
            bm, uv,
            root_y0=Y_CANARD_AFT, root_y1=Y_CANARD_FWD,
            tip_y0=Y_CANARD_AFT + 0.006, tip_y1=Y_CANARD_FWD - 0.038,
            span=0.030, t_root=0.0045, t_tip=0.0018,
            r_start=R - 0.004, angle_rad=math.radians(ang_deg), mat_idx=0,
        )

    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    mesh_body = bpy.data.meshes.new("HHQ10_Body")
    bm.to_mesh(mesh_body)
    bm.free()
    obj_body = bpy.data.objects.new("HHQ10_Body", mesh_body)
    for m in (mat_body, mat_dome, mat_bezel, mat_nozzle):
        obj_body.data.materials.append(m)
    bpy.context.collection.objects.link(obj_body)
    obj_body.parent = root
    set_smooth_weighted(obj_body)

    # ---------------- 4 Hinged Cruciform Tail Fins (HHQ10_Fin_1..4) ----------------
    for k in range(4):
        ang = math.radians(k * 90.0)
        ca, sa = math.cos(ang), math.sin(ang)
        hinge = Vector((R * ca, 0.16, R * sa))

        bm_f = bmesh.new()
        uv_f = bm_f.loops.layers.uv.new("UVMap")
        # Sharper, narrow-tipped swept tail fin planform matching ref1_hhq10_side.jpg
        add_fin_bmesh(
            bm_f, uv_f,
            root_y0=Y_FIN_AFT, root_y1=Y_FIN_FWD,
            tip_y0=Y_FIN_AFT + 0.006, tip_y1=Y_FIN_FWD - 0.118,
            span=0.092, t_root=0.007, t_tip=0.0022,
            r_start=R - 0.006, angle_rad=ang, mat_idx=0,
        )
        bmesh.ops.translate(bm_f, verts=bm_f.verts, vec=-hinge)
        m_fin = bpy.data.meshes.new(f"HHQ10_Fin_{k + 1}")
        bm_f.to_mesh(m_fin)
        bm_f.free()
        o_fin = bpy.data.objects.new(f"HHQ10_Fin_{k + 1}", m_fin)
        o_fin.data.materials.append(mat_body)
        o_fin.location = hinge
        bpy.context.collection.objects.link(o_fin)
        o_fin.parent = root

    # ---------------- Unmirrored Curved Decals ("FL-3000N" on both sides) ----------------
    for side_name, side_sign in (("HHQ10_Decal_L", -1.0), ("HHQ10_Decal_R", 1.0)):
        bm_d = bmesh.new()
        uv_d = bm_d.loops.layers.uv.new("UVMap")
        r_dec = R + 0.0012
        y0, y1 = 0.44, 0.84  # taller condensed FL-3000N stencil matching ref1_hhq10_side.jpg
        n_arc = 14
        arc_half = math.radians(36.0)
        # On port (-X), looking from -X toward +X: left is +Y (nose) and right is -Y (tail) -> FL-3000N reads left-to-right!
        # Wait: let's verify!
        # Looking at Port (-X) side from (-1, 0, 0) toward origin with +Z up:
        #   Camera right = cross(forward=(+1,0,0), up=(0,0,1)) = (0, -1, 0) = -Y (tail)!
        #   So left-to-right is +Y -> -Y!
        # Looking at Starboard (+X) side from (+1, 0, 0) toward origin with +Z up:
        #   Camera right = cross(forward=(-1,0,0), up=(0,0,1)) = (0, +1, 0) = +Y (nose)!
        #   So left-to-right is -Y -> +Y!
        u_y0 = 1.0 if side_sign < 0 else 0.0
        u_y1 = 0.0 if side_sign < 0 else 1.0
        rings = []
        for y_val, u_val in ((y0, u_y0), (y1, u_y1)):
            ring = []
            for i in range(n_arc + 1):
                t = i / n_arc
                th = -arc_half + 2.0 * arc_half * t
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
            # Face normal must point OUTWARD (toward side_sign * +X)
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

    # ---------------- Far LOD Mesh (HHQ10_Far) ----------------
    bm_far = bmesh.new()
    uv_far = bm_far.loops.layers.uv.new("UVMap")
    add_lathe_section(bm_far, uv_far, [(0.0, 0.048), (0.14, R), (1.72, R), (2.00, 0.005)], segs=8, mat_idx=0, cap_start=True, cap_end=True)
    for k in range(4):
        add_fin_bmesh(bm_far, uv_far, 0.08, 0.25, 0.10, 0.18, 0.095, 0.010, 0.006, R - 0.005, math.radians(k * 90.0), mat_idx=0)
    bmesh.ops.triangulate(bm_far, faces=[f for f in bm_far.faces if len(f.verts) > 4])
    m_far = bpy.data.meshes.new("HHQ10_Far")
    bm_far.to_mesh(m_far)
    bm_far.free()
    o_far = bpy.data.objects.new("HHQ10_Far", m_far)
    o_far.data.materials.append(mat_body)
    bpy.context.collection.objects.link(o_far)
    o_far.parent = root

    # ---------------- Runtime Empties ----------------
    for name, loc in (("Nozzle", (0.0, 0.0, 0.0)), ("Nose_Tip", (0.0, L, 0.0)), ("Body_Mid", (0.0, L * 0.5, 0.0))):
        e = bpy.data.objects.new(name, None)
        e.empty_display_size = 0.12
        e.location = loc
        bpy.context.collection.objects.link(e)
        e.parent = root

    # ---------------- Export glTF ----------------
    bpy.ops.object.select_all(action="SELECT")
    gltf_path = os.path.join(OUT_DIR, "hhq10.gltf")
    bpy.ops.export_scene.gltf(
        filepath=gltf_path,
        export_format="GLTF_SEPARATE",
        export_texture_dir="textures",
        export_yup=True,
        export_apply=True,
        export_normals=True,
        export_tangents=True,
    )

    # Triangle count report
    tri_lod0 = sum(len(o.data.polygons) for o in (obj_body,) if o.type == "MESH")
    tri_lod0 = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in bpy.data.objects if o.type == "MESH" and o.name != "HHQ10_Far")
    tri_far = sum(len(p.vertices) - 2 for p in o_far.data.polygons)
    print(f"HHQ10 exported: {gltf_path} | LOD0 tris={tri_lod0}, Far tris={tri_far}")
    return o_far


def render_studio(o_far):
    # Hide Far LOD during studio beauty renders
    o_far.hide_render = True
    o_far.hide_viewport = True

    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = 1440
    scene.render.resolution_y = 900
    scene.render.film_transparent = False
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"

    world = bpy.data.worlds.new("Studio")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.16, 0.19, 0.24, 1.0)
    bg.inputs["Strength"].default_value = 0.9

    # Studio 3-point lighting
    def add_light(name, ltype, loc, rot_deg, energy, size=1.5, color=(1, 1, 1)):
        ld = bpy.data.lights.new(name, type=ltype)
        ld.energy = energy
        ld.color = color
        if ltype == "AREA":
            ld.size = size
        lo = bpy.data.objects.new(name, ld)
        lo.location = loc
        lo.rotation_euler = tuple(math.radians(a) for a in rot_deg)
        bpy.context.collection.objects.link(lo)

    add_light("Key", "AREA", (-2.2, 1.8, 2.4), (48, 0, -135), 240, size=2.2, color=(1.0, 0.98, 0.94))
    add_light("Fill", "AREA", (2.5, 0.6, 1.4), (62, 0, 115), 110, size=2.8, color=(0.82, 0.90, 1.0))
    add_light("Rim", "AREA", (0.2, -1.6, 1.8), (55, 0, 0), 160, size=1.8, color=(0.95, 0.97, 1.0))

    cam_d = bpy.data.cameras.new("Cam")
    cam_d.lens = 65
    cam = bpy.data.objects.new("Cam", cam_d)
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    def shoot(fname, loc, target, lens=65):
        cam_d.lens = lens
        cam.location = Vector(loc)
        direction = Vector(target) - cam.location
        cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(RENDER_DIR, fname)
        bpy.ops.render.render(write_still=True)

    shoot("hhq10_view1_ref_angle.png", (-1.95, 2.85, 0.65), (0.0, 1.05, 0.0), lens=50)
    shoot("hhq10_view2_side.png", (-3.15, 1.02, 0.06), (0.0, 1.02, 0.0), lens=52)
    shoot("hhq10_view3_nose_closeup.png", (-0.85, 2.45, 0.24), (0.0, 1.78, 0.0), lens=65)
    shoot("hhq10_view4_tail_closeup.png", (-0.68, -0.58, 0.30), (0.0, 0.18, 0.0), lens=65)
    shoot("hhq10_view5_opposite_side.png", (2.45, 0.55, 0.42), (0.0, 0.98, 0.0), lens=50)
    print("HHQ10 studio renders complete.")


if __name__ == "__main__":
    far_obj = build_scene()
    render_studio(far_obj)
