r"""RIM-116 RAM (Rolling Airframe Missile) — Pass 2 AAA parametric build script (pure numpy + bpy).

Matches docs/reference/ram/ref1_ram_studio.png & ref2_ram_launch.jpg while preserving 100% compatibility
with weapons/Interceptor.cs (Length 3.36m, Dia 0.152m, RAM_Fin_1..4 hinged at R=0.076m, Y=0.04m!):
  - Dark gunmetal seeker retaining bezel (NO flat white donut!) revealing deep dark optical cavity with
    12-tooth scalloped internal aperture ring, dark IR primary mirror & gimbal behind clear AR glass dome
  - 2 stout tubular RF interferometer antenna pods (180 deg apart) stepping through clamp collars into
    bluntly-ogive dark-gunmetal RF horn tips
  - Operational US Navy tactical white airframe with dark-gunmetal canard & tail fin collars, crisp black
    and deep-brown mid-body bands (NO bright orange-yellow band!), circular countersunk rivets & zero UV seam
  - Forward canards with longitudinal pivot-spindle root fairings + recessed circular collar ports +
    chamfered rectangular dorsal sensor pocket between upper canards
  - Compact stubby swept tail stabilizer fins (RAM_Fin_1..4) matching ref1 & ref2!
"""
import os
import math
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

REPO_ROOT = r"D:\Naval Wargame"
OUT_DIR = os.path.join(REPO_ROOT, "assets", "weapons", "ram")
TEX_DIR = os.path.join(OUT_DIR, "textures")
ARTIFACT_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"

L = 3.36
R = 0.076
J1 = 1.88
J2 = 2.42
V_BODY = 0.22


def _fbm(h, w, freqs=(4, 12, 32, 80), weights=(0.38, 0.28, 0.20, 0.14), seed=116):
    rng = np.random.default_rng(seed)
    out = np.zeros((h, w), dtype=np.float32)
    yy = np.linspace(0, 1, h, endpoint=False)[:, None]
    xx = np.linspace(0, 1, w, endpoint=False)[None, :]
    for freq, wt in zip(freqs, weights):
        grid = rng.random((freq, freq), dtype=np.float32)
        fy = (yy * freq) % freq
        fx = (xx * freq) % freq
        iy = np.floor(fy).astype(np.int32)
        ix = np.floor(fx).astype(np.int32)
        ty = fy - iy
        tx = fx - ix
        sy = ty * ty * (3 - 2 * ty)
        sx = tx * tx * (3 - 2 * tx)
        iy1 = (iy + 1) % freq
        ix1 = (ix + 1) % freq
        out += ((grid[iy, ix] * (1 - sx) + grid[iy, ix1] * sx) * (1 - sy)
                + (grid[iy1, ix] * (1 - sx) + grid[iy1, ix1] * sx) * sy) * wt
    return np.clip(out, 0.0, 1.0)


def _save_png(path, arr_rgb, srgb=True):
    h, w, ch = arr_rgb.shape
    img = bpy.data.images.new(os.path.basename(path), width=w, height=h, alpha=(ch == 4))
    img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    rgba = np.ones((h, w, 4), dtype=np.float32)
    rgba[:, :, :ch] = np.clip(arr_rgb, 0.0, 1.0)
    img.pixels.foreach_set(rgba.ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def _height_to_normal(hgt, strength=2.4):
    dx = (np.roll(hgt, -1, axis=1) - np.roll(hgt, 1, axis=1)) * strength
    dy = (np.roll(hgt, -1, axis=0) - np.roll(hgt, 1, axis=0)) * strength
    nx, ny, nz = -dx, -dy, np.ones_like(hgt)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    return np.stack([nx * inv * 0.5 + 0.5, ny * inv * 0.5 + 0.5, nz * inv * 0.5 + 0.5], axis=-1)


def generate_ram_textures():
    """Generate crisp 2048x1024 RIM-116 RAM PBR atlas matching ref2_ram_launch.jpg & ref1_ram_studio.png!"""
    os.makedirs(TEX_DIR, exist_ok=True)
    W, H = 2048, 1024
    u = np.linspace(0.0, 1.0, W, endpoint=False)[None, :]
    v = np.linspace(0.0, 1.0, H, endpoint=False)[:, None]
    y_m = u * L
    v_ang = np.clip((v - V_BODY) / (1.0 - V_BODY), 0.0, 1.0)

    n1 = _fbm(H, W, (6, 18, 48, 128), (0.36, 0.28, 0.22, 0.14), seed=1161)
    n2 = _fbm(H, W, (24, 64, 160), (0.42, 0.34, 0.24), seed=1162)

    # 1. Operational US Navy semi-gloss tactical white body (ref2_ram_launch.jpg)
    r = 0.88 * (0.97 + 0.04 * n1 + 0.015 * n2)
    g = 0.89 * (0.97 + 0.04 * n1 + 0.015 * n2)
    b = 0.89 * (0.97 + 0.04 * n1 + 0.015 * n2)
    rough = np.clip(0.32 + 0.08 * n1, 0.20, 0.86)
    metal = np.zeros((H, W), dtype=np.float32)
    hgt = (n2 - 0.5) * 0.04
    ao = np.ones((H, W), dtype=np.float32) * 0.96

    # 2. Dark gunmetal/black canard actuator collar (Y = 2.42..2.72m), dark tail fin collar (Y = 0.20..0.42m),
    #    and dark gunmetal seeker bezel collar (Y = 3.14..3.25m) — matching ref2_ram_launch.jpg!
    dark_collars = (
        ((y_m >= 2.42) & (y_m <= 2.72)) |
        ((y_m >= 0.20) & (y_m <= 0.42)) |
        ((y_m >= 3.14) & (y_m <= 3.25))
    ).astype(np.float32)
    r = r * (1.0 - dark_collars) + (0.14 * (0.92 + 0.12 * n2)) * dark_collars
    g = g * (1.0 - dark_collars) + (0.15 * (0.92 + 0.12 * n2)) * dark_collars
    b = b * (1.0 - dark_collars) + (0.17 * (0.92 + 0.12 * n2)) * dark_collars
    metal = np.maximum(metal, dark_collars * 0.80)
    rough = rough * (1.0 - dark_collars) + (0.30 + 0.06 * n2) * dark_collars

    # 3. Crisp operational mid-body bands (ref2_ram_launch.jpg: narrow black band + deep-brown motor band, NO orange!)
    band_blk = ((y_m >= 1.56) & (y_m <= 1.63)).astype(np.float32)
    r = r * (1.0 - band_blk) + 0.12 * band_blk
    g = g * (1.0 - band_blk) + 0.12 * band_blk
    b = b * (1.0 - band_blk) + 0.13 * band_blk

    band_brn = ((y_m >= 1.84) & (y_m <= 1.92)).astype(np.float32)
    r = r * (1.0 - band_brn) + 0.34 * band_brn
    g = g * (1.0 - band_brn) + 0.16 * band_brn
    b = b * (1.0 - band_brn) + 0.09 * band_brn

    # Narrow dark umbilical collar at Y = 2.18..2.23m (ref2_ram_launch.jpg)
    band_umb = ((y_m >= 2.18) & (y_m <= 2.23)).astype(np.float32)
    r = r * (1.0 - band_umb) + 0.24 * band_umb
    g = g * (1.0 - band_umb) + 0.25 * band_umb
    b = b * (1.0 - band_umb) + 0.26 * band_umb
    metal = np.maximum(metal, band_umb * 0.60)

    # 4. Crisp section joints + TRUE CIRCULAR countersunk fasteners + recessed circular ports on actuator collar!
    for yj in (0.20, 0.42, 1.56, J1, 2.18, J2, 2.72, 3.14):
        jm = np.broadcast_to((np.abs(y_m - yj) < 0.0032).astype(np.float32), (H, W))
        r *= (1.0 - 0.62 * jm)
        g *= (1.0 - 0.62 * jm)
        b *= (1.0 - 0.62 * jm)
        hgt -= jm * 0.50
        ao *= (1.0 - 0.32 * jm)
        if yj in (J1, J2, 2.72, 3.14):
            n_riv = 24.0
            du = (y_m - (yj + 0.015)) / 0.0038
            dv = (((v_ang * n_riv) % 1.0) - 0.5) / 0.14
            riv = np.clip(1.0 - (du * du + dv * dv), 0.0, 1.0) * (v >= V_BODY)
            r = r * (1.0 - 0.55 * riv) + 0.28 * riv
            g = g * (1.0 - 0.55 * riv) + 0.29 * riv
            b = b * (1.0 - 0.55 * riv) + 0.31 * riv
            hgt -= riv * 0.32
            metal = np.maximum(metal, riv * 0.70)

    # Recessed circular instrumentation ports just aft of canard collar (Y = 2.34m, matching ref1_ram_studio.png!)
    du_p = (y_m - 2.34) / 0.018
    dv_p = (((v_ang * 4.0) % 1.0) - 0.5) / 0.08
    ports = np.clip(1.0 - (du_p * du_p + dv_p * dv_p), 0.0, 1.0) * (v >= V_BODY)
    r = r * (1.0 - 0.78 * ports) + 0.08 * ports
    g = g * (1.0 - 0.78 * ports) + 0.09 * ports
    b = b * (1.0 - 0.78 * ports) + 0.10 * ports
    hgt -= ports * 0.65

    # Launch-tube soot on aft 0.20m
    soot = np.broadcast_to(np.clip(1.0 - y_m / 0.20, 0.0, 1.0), (H, W)) * (0.28 + 0.16 * n1)
    r *= (1.0 - soot)
    g *= (1.0 - soot)
    b *= (1.0 - soot)
    rough = np.clip(rough + soot * 0.32, 0.20, 0.90)

    # 5. Fin & canard atlas strip (v < V_BODY): brushed bare titanium/steel & dark gunmetal roots!
    is_fin = np.broadcast_to((v < V_BODY), (H, W))
    fin_dark = np.broadcast_to((v < V_BODY * 0.42), (H, W))
    f_v = np.where(fin_dark, 0.14 * (0.92 + 0.12 * n2), 0.54 * (0.94 + 0.10 * n2))
    r = np.where(is_fin, f_v, r)
    g = np.where(is_fin, f_v * 1.01, g)
    b = np.where(is_fin, f_v * 1.05, b)
    rough = np.where(is_fin, 0.28 + 0.08 * n2, rough)
    metal = np.where(is_fin, 0.85, metal)
    hgt = np.where(is_fin, (n2 - 0.5) * 0.03, hgt)

    p_alb = os.path.join(TEX_DIR, "ram_albedo.png")
    p_nrm = os.path.join(TEX_DIR, "ram_normal.png")
    p_orm = os.path.join(TEX_DIR, "ram_orm.png")
    _save_png(p_alb, np.stack([r, g, b], axis=-1), srgb=True)
    _save_png(p_nrm, _height_to_normal(hgt, 2.4), srgb=False)
    _save_png(p_orm, np.stack([ao, rough, metal], axis=-1), srgb=False)
    return p_alb, p_nrm, p_orm


def _make_pbr_mat(name, tex_tuple=None, color=(0.5, 0.5, 0.5, 1.0), metallic=0.0, roughness=0.45,
                  transmission=0.0, alpha=1.0, coat=0.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    if tex_tuple:
        p_alb, p_nrm, p_orm = tex_tuple
        tc = nt.nodes.new("ShaderNodeTexCoord")
        t_a = nt.nodes.new("ShaderNodeTexImage")
        t_a.image = bpy.data.images.load(p_alb, check_existing=True)
        nt.links.new(tc.outputs["UV"], t_a.inputs["Vector"])
        nt.links.new(t_a.outputs["Color"], bsdf.inputs["Base Color"])

        t_n = nt.nodes.new("ShaderNodeTexImage")
        t_n.image = bpy.data.images.load(p_nrm, check_existing=True)
        t_n.image.colorspace_settings.name = "Non-Color"
        nt.links.new(tc.outputs["UV"], t_n.inputs["Vector"])
        nm = nt.nodes.new("ShaderNodeNormalMap")
        nm.inputs["Strength"].default_value = 0.85
        nt.links.new(t_n.outputs["Color"], nm.inputs["Color"])
        nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])

        t_o = nt.nodes.new("ShaderNodeTexImage")
        t_o.image = bpy.data.images.load(p_orm, check_existing=True)
        t_o.image.colorspace_settings.name = "Non-Color"
        nt.links.new(tc.outputs["UV"], t_o.inputs["Vector"])
        sep = nt.nodes.new("ShaderNodeSeparateColor")
        nt.links.new(t_o.outputs["Color"], sep.inputs["Color"])
        nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
        nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])
    else:
        bsdf.inputs["Base Color"].default_value = color
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
    if transmission > 0.0 and "Transmission Weight" in bsdf.inputs:
        bsdf.inputs["Transmission Weight"].default_value = transmission
    if coat > 0.0 and "Coat Weight" in bsdf.inputs:
        bsdf.inputs["Coat Weight"].default_value = coat
    if alpha < 1.0:
        bsdf.inputs["Alpha"].default_value = alpha
        try:
            mat.surface_render_method = "BLENDED"
        except AttributeError:
            pass
    return mat


def _revolve(bm, uvl, profile, mi, seg=40, smooth=True, cap0=False, cap1=False, fixed_uv=None):
    rings = [[bm.verts.new((r * math.cos(2.0 * math.pi * i / seg), y, r * math.sin(2.0 * math.pi * i / seg))) for i in range(seg)] for (y, r) in profile]
    for k in range(len(profile) - 1):
        y0, y1 = profile[k][0], profile[k + 1][0]
        for i in range(seg):
            j = (i + 1) % seg
            f = bm.faces.new([rings[k][i], rings[k][j], rings[k + 1][j], rings[k + 1][i]])
            f.material_index = mi
            f.smooth = smooth
            v0 = V_BODY + 0.002 + (i / seg) * (0.996 - V_BODY)
            v1 = V_BODY + 0.002 + ((i + 1) / seg) * (0.996 - V_BODY)
            for lp, yy, vv in zip(f.loops, (y0, y0, y1, y1), (v0, v1, v1, v0)):
                lp[uvl].uv = fixed_uv if fixed_uv else (min(max(yy / L, 0.0), 1.0), vv)
    if cap0:
        f = bm.faces.new(list(reversed(rings[0])))
        f.material_index = mi
        for lp in f.loops:
            lp[uvl].uv = fixed_uv if fixed_uv else (0.01, V_BODY + 0.02)
    if cap1:
        f = bm.faces.new(rings[-1])
        f.material_index = mi
        for lp in f.loops:
            lp[uvl].uv = fixed_uv if fixed_uv else (0.99, V_BODY + 0.02)
    return rings


def _add_beveled_fin(bm, uvl, out, tang, y_r0, y_r1, y_t0, y_t1, r0, r1, ht_r, ht_t, mi, uv_v=0.14):
    r_le = out * r0 + Vector((0, y_r1, 0))
    r_te = out * r0 + Vector((0, y_r0, 0))
    r_mid = out * r0 + Vector((0, 0.5 * (y_r0 + y_r1), 0))
    t_le = out * r1 + Vector((0, y_t1, 0))
    t_te = out * r1 + Vector((0, y_t0, 0))
    t_mid = out * r1 + Vector((0, 0.5 * (y_t0 + y_t1), 0))
    vr = [bm.verts.new(p) for p in (r_le, r_mid + tang * ht_r, r_te, r_mid - tang * ht_r)]
    vt = [bm.verts.new(p) for p in (t_le, t_mid + tang * ht_t, t_te, t_mid - tang * ht_t)]
    for i in range(4):
        j = (i + 1) % 4
        f = bm.faces.new([vr[i], vr[j], vt[j], vt[i]])
        f.material_index = mi
        f.smooth = False
        for lp in f.loops:
            lp[uvl].uv = (0.5, uv_v)
    ft = bm.faces.new(vt)
    ft.material_index = mi
    for lp in ft.loops:
        lp[uvl].uv = (0.5, uv_v)


def _finalize_obj(name, bm, mats, parent, loc=(0, 0, 0)):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    for m in mats:
        mesh.materials.append(m)
    obj = bpy.data.objects.new(name, mesh)
    obj.location = loc
    bpy.context.collection.objects.link(obj)
    obj.parent = parent
    return obj


def build_ram():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    tex_tuple = generate_ram_textures()
    m_body = _make_pbr_mat("RAM_Airframe", tex_tuple=tex_tuple, coat=0.45)
    m_dome = _make_pbr_mat("RAM_SeekerDome", color=(0.76, 0.86, 0.92, 1.0), metallic=0.05, roughness=0.05,
                           transmission=0.78, alpha=0.34, coat=0.80)
    m_dark = _make_pbr_mat("RAM_DarkMetal", color=(0.07, 0.075, 0.085, 1.0), metallic=0.86, roughness=0.32)
    m_seek = _make_pbr_mat("RAM_SeekerOptics", color=(0.018, 0.022, 0.032, 1.0), metallic=0.75, roughness=0.10)
    m_silver = _make_pbr_mat("RAM_ScallopRing", color=(0.66, 0.68, 0.70, 1.0), metallic=0.90, roughness=0.22)
    mats = [m_body, m_dome, m_dark, m_seek, m_silver]

    root = bpy.data.objects.new("RAM", None)
    bpy.context.collection.objects.link(root)

    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")

    # 1. Main 40-segment body tube ending cleanly at dark gunmetal dome retaining bezel (NO flat white cap!)
    _revolve(bm, uvl, [(0.00, R * 0.90), (0.03, R), (L - 0.115, R)], mi=0, seg=40, smooth=True, cap1=False)
    # Recessed dark gunmetal seeker cavity wall + deep dark optical IR primary mirror & gimbal inside dome!
    _revolve(bm, uvl, [(L - 0.115, R), (L - 0.115, 0.068), (L - 0.160, 0.064), (L - 0.160, 0.002)],
             mi=2, seg=32, smooth=True, cap1=True, fixed_uv=(0.5, 0.5))
    # Internal dark IR seeker mirror + gimbal housing seated inside the dark cavity
    _revolve(bm, uvl, [(L - 0.150, 0.052), (L - 0.095, 0.048), (L - 0.072, 0.036), (L - 0.058, 0.018)],
             mi=3, seg=24, smooth=True, cap1=True, fixed_uv=(0.5, 0.5))
    # Signature 12-tooth scalloped metallic internal seeker aperture petals (matching ref1_ram_studio.png!)
    for k in range(12):
        a = (k / 12.0) * 2.0 * math.pi
        out = Vector((math.cos(a), 0.0, math.sin(a)))
        tang = Vector((-math.sin(a), 0.0, math.cos(a)))
        p_b1 = out * 0.066 + tang * 0.012 + Vector((0, L - 0.116, 0))
        p_b2 = out * 0.066 - tang * 0.012 + Vector((0, L - 0.116, 0))
        p_tip = out * 0.044 + Vector((0, L - 0.094, 0))
        f = bm.faces.new([bm.verts.new(p_b1), bm.verts.new(p_b2), bm.verts.new(p_tip)])
        f.material_index = 4
        for lp in f.loops:
            lp[uvl].uv = (0.5, 0.5)

    # Clear hemispherical AR-coated optical glass IR seeker dome
    dome_prof = [(L - 0.115, R)]
    for k in range(1, 10):
        a = (k / 10.0) * (math.pi * 0.5)
        dome_prof.append((L - 0.115 + 0.115 * math.sin(a), R * math.cos(a)))
    d_rings = _revolve(bm, uvl, dome_prof, mi=1, seg=40, smooth=True, fixed_uv=(0.5, 0.5))
    d_tip = bm.verts.new((0.0, L, 0.0))
    for i in range(40):
        f = bm.faces.new([d_rings[-1][i], d_rings[-1][(i + 1) % 40], d_tip])
        f.material_index = 1
        f.smooth = True

    # Recessed dark steel rocket nozzle at tail
    _revolve(bm, uvl, [(0.00, R * 0.90), (0.00, 0.052), (0.08, 0.036), (0.08, 0.002)],
             mi=2, seg=28, smooth=True, cap1=True, fixed_uv=(0.5, 0.5))

    # 2. Two STOUT tubular RF interferometer antenna pods (180 deg apart) w/ clamp collars & bluntly-ogive dark horn tips!
    for sx in (-1, 1):
        fx = sx * (R - 0.003)
        # Stout aerodynamic fairing body along seeker flank (Y = 2.76 .. 3.24m)
        fair_prof = [(2.76, 0.005), (2.82, 0.016), (3.22, 0.016), (3.24, 0.015)]
        f_rings = [[bm.verts.new((fx + sx * 0.004 + r * math.cos(2.0 * math.pi * i / 14), y, r * math.sin(2.0 * math.pi * i / 14)))
                    for i in range(14)] for (y, r) in fair_prof]
        for k in range(len(f_rings) - 1):
            for i in range(14):
                j = (i + 1) % 14
                f = bm.faces.new([f_rings[k][i], f_rings[k][j], f_rings[k + 1][j], f_rings[k + 1][i]])
                f.material_index = 0
                f.smooth = True
                for lp in f.loops:
                    lp[uvl].uv = (0.88, 0.55)
        # Machined clamp collar + stout cylindrical-to-bluntly-ogive dark-gunmetal RF horn tip (Y = 3.24 .. 3.40m!)
        pr_prof = [(3.24, 0.016), (3.27, 0.014), (3.36, 0.013), (3.385, 0.009), (3.40, 0.004)]
        p_rings = [[bm.verts.new((fx + sx * 0.004 + r * math.cos(2.0 * math.pi * i / 14), y, r * math.sin(2.0 * math.pi * i / 14)))
                    for i in range(14)] for (y, r) in pr_prof]
        for k in range(len(p_rings) - 1):
            for i in range(14):
                j = (i + 1) % 14
                f = bm.faces.new([p_rings[k][i], p_rings[k][j], p_rings[k + 1][j], p_rings[k + 1][i]])
                f.material_index = 2
                f.smooth = True
                for lp in f.loops:
                    lp[uvl].uv = (0.5, 0.5)
        bm.faces.new(p_rings[-1]).material_index = 2

    # 3. 4 Forward Cruciform Swept Rolling Canards + longitudinal pivot-spindle root fairings + dorsal sensor pocket!
    for ang_deg in (0, 90, 180, 270):
        a = math.radians(ang_deg)
        out = Vector((math.cos(a), 0.0, math.sin(a)))
        tang = Vector((-math.sin(a), 0.0, math.cos(a)))
        # Longitudinal root actuator spindle fairing
        _add_beveled_fin(bm, uvl, out, tang, y_r0=2.44, y_r1=2.72, y_t0=2.46, y_t1=2.70,
                         r0=R - 0.003, r1=R + 0.012, ht_r=0.012, ht_t=0.008, mi=2, uv_v=0.04)
        # Swept beveled titanium/steel rolling canard blade
        _add_beveled_fin(bm, uvl, out, tang, y_r0=2.48, y_r1=2.69, y_t0=2.50, y_t1=2.61,
                         r0=R + 0.008, r1=0.195, ht_r=0.006, ht_t=0.0022, mi=0, uv_v=0.14)
    # Chamfered rectangular dorsal sensor/umbilical pocket ahead of upper canards (ref1_ram_studio.png!)
    mat_pkt = Matrix.Translation((0.0, 2.78, R + 0.006)) @ Matrix.Diagonal((0.032, 0.068, 0.016, 1.0))
    res_p = bmesh.ops.create_cube(bm, size=1.0, matrix=mat_pkt)
    vp = set(res_p["verts"])
    for f in bm.faces:
        if all(v in vp for v in f.verts):
            f.material_index = 2
            for lp in f.loops:
                lp[uvl].uv = (0.5, 0.5)

    _finalize_obj("RAM_Body", bm, mats, root)

    # 4. RAM_Fin_1..4 (Compact stubby swept stabilizer fins matching ref1 & ref2, preserving EXACT Interceptor.cs hinge!)
    for k, ang in enumerate((45, 135, 225, 315)):
        a = math.radians(ang)
        out = Vector((math.cos(a), 0.0, math.sin(a)))
        tang = Vector((-math.sin(a), 0.0, math.cos(a)))
        bm_f = bmesh.new()
        uvl_f = bm_f.loops.layers.uv.new("UVMap")
        _add_beveled_fin(bm_f, uvl_f, out, tang, y_r0=0.00, y_r1=0.20, y_t0=-0.01, y_t1=0.10,
                         r0=-0.004, r1=0.138, ht_r=0.006, ht_t=0.0025, mi=0, uv_v=0.14)
        hr = [[bm_f.verts.new(Vector((0, y, 0)) + out * (0.007 * math.cos(t)) + tang * (0.010 * math.sin(t)))
               for t in [2.0 * math.pi * i / 8 for i in range(8)]] for y in (0.01, 0.19)]
        for i in range(8):
            j = (i + 1) % 8
            f = bm_f.faces.new([hr[0][i], hr[0][j], hr[1][j], hr[1][i]])
            f.material_index = 0
            f.smooth = True
            for lp in f.loops:
                lp[uvl_f].uv = (0.5, 0.04)
        bm_f.faces.new(list(reversed(hr[0]))).material_index = 0
        bm_f.faces.new(hr[1]).material_index = 0
        _finalize_obj(f"RAM_Fin_{k + 1}", bm_f, [m_body], root, loc=tuple(out * R + Vector((0, 0.04, 0))))

    # 5. RAM_Far (~56 tris)
    bm_far = bmesh.new()
    uvl_far = bm_far.loops.layers.uv.new("UVMap")
    _revolve(bm_far, uvl_far, [(0.0, R), (L - 0.12, R), (L, 0.005)], mi=0, seg=8, smooth=True, cap0=True, cap1=True)
    for ang in (45, 135, 225, 315):
        a = math.radians(ang)
        out = Vector((math.cos(a), 0.0, math.sin(a)))
        tang = Vector((-math.sin(a), 0.0, math.cos(a)))
        _add_beveled_fin(bm_far, uvl_far, out, tang, 0.04, 0.24, 0.03, 0.15, R * 0.85, 0.21, 0.005, 0.002, 0, uv_v=0.14)
    _finalize_obj("RAM_Far", bm_far, [m_body], root)

    for ename, loc in [
        ("Nozzle", (0.0, 0.0, 0.0)),
        ("Exhaust_Sustainer", (0.0, 0.0, 0.0)),
        ("Nose_Tip", (0.0, L, 0.0)),
        ("Body_Mid", (0.0, L * 0.5, 0.0)),
    ]:
        e = bpy.data.objects.new(ename, None)
        e.empty_display_type = "PLAIN_AXES"
        e.empty_display_size = 0.22
        e.location = loc
        bpy.context.collection.objects.link(e)
        e.parent = root

    return root


def export_ram(root):
    os.makedirs(OUT_DIR, exist_ok=True)
    out_path = os.path.join(OUT_DIR, "ram.gltf")
    bpy.ops.object.select_all(action="DESELECT")
    for obj in bpy.data.objects:
        p = obj
        while p is not None:
            if p == root:
                obj.select_set(True)
                break
            p = p.parent
    bpy.ops.export_scene.gltf(
        filepath=out_path,
        export_format="GLTF_SEPARATE",
        use_selection=True,
        export_apply=True,
        export_yup=True,
        export_materials="EXPORT",
        export_normals=True,
        export_texcoords=True,
    )
    tris = sum(len(p.vertices) - 2 for o in bpy.data.objects if o.type == "MESH" and o.name != "RAM_Far" for p in o.data.polygons)
    print(f"[EXPORT] {out_path} ({tris} LOD0 tris)")


def render_ram_studio():
    if "RAM_Far" in bpy.data.objects:
        bpy.data.objects["RAM_Far"].hide_render = True

    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 56
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 720
    scene.render.image_settings.file_format = "PNG"
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.exposure = -2.25

    world = bpy.data.worlds.new("RAMWorld")
    scene.world = world
    world.use_nodes = True
    nt = world.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputWorld")
    bg = nt.nodes.new("ShaderNodeBackground")
    sky = nt.nodes.new("ShaderNodeTexSky")
    sky.sky_type = "MULTIPLE_SCATTERING"
    sky.sun_disc = True
    sky.sun_elevation = math.radians(34.0)
    sky.sun_rotation = math.radians(36.0)
    bg.inputs["Strength"].default_value = 0.30
    nt.links.new(sky.outputs["Color"], bg.inputs["Color"])
    nt.links.new(bg.outputs["Background"], out.inputs["Surface"])

    def _shoot(name, loc, target, lens, png):
        cd = bpy.data.cameras.new(name)
        cd.lens = lens
        co = bpy.data.objects.new(name, cd)
        bpy.context.collection.objects.link(co)
        co.location = Vector(loc)
        co.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        scene.camera = co
        scene.render.filepath = os.path.join(ARTIFACT_DIR, png)
        bpy.ops.render.render(write_still=True)
        print(f"[RENDER] {scene.render.filepath}")

    # 1. UNCROPPED full-silhouette 3/4 hero shot from RF interferometer tips to tail fins!
    _shoot("Cam_RAM_Hero", (3.5, 4.9, 1.35), (0.0, 1.70, 0.0), 42.0, "ram_1_hero.png")
    # 2. Close-up of dark gunmetal bezel, scalloped internal seeker optics, stout RF pods & canards!
    _shoot("Cam_RAM_Seeker", (0.78, 3.85, 0.36), (0.0, 2.88, 0.0), 56.0, "ram_2_seeker.png")


if __name__ == "__main__":
    root = build_ram()
    export_ram(root)
    render_ram_studio()
