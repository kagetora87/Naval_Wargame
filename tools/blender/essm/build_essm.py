r"""RIM-162 ESSM (Evolved SeaSparrow Missile) — Pass 2 AAA parametric build script.

Built for Naval Wargame in headless Blender 5.2 (bpy, pure numpy).
Matches docs/reference/essm/ref1_essm_flight.jpg & ref2_essm_launch.jpg:
  - Length: 3.66 m | Forward 8" section: R=0.1015 m | Aft 10" motor section: R=0.1270 m
  - Smooth conical flare (Y=2.38..2.52m) kept crisp white; narrow ordnance yellow band (Y=2.53..2.575m)
    placed accurately on the 8" forward section AHEAD of the flare!
  - Distinct matte warm light-grey ceramic radome (Y=3.12..3.66m) + stainless tip cap & dark base collar
  - Slim low-aspect-ratio cruciform strakes (R_tip=0.188m) with stepped root mounting rails & beveled edges
  - Low-profile contoured/chamfered dorsal & ventral launch-shoe pockets (NO raw box primitives!)
  - 4 swept cropped-delta aft control fins + machined metallic TVC tail collar & recessed nozzle
  - Circular countersunk rivet rows, zero UV wrap seam, aerospace semi-gloss clearcoat!

Named runtime nodes (compatible with Sm6Missile.cs SingleStage & standard missile FX):
  ESSM, ESSM_Body, ESSM_Far, Exhaust_Sustainer, Nozzle, Nose_Tip, Body_Mid
"""
import os
import math
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

REPO_ROOT = r"D:\Naval Wargame"
OUT_DIR = os.path.join(REPO_ROOT, "assets", "weapons", "essm")
TEX_DIR = os.path.join(OUT_DIR, "textures")
ARTIFACT_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"

L = 3.66
R_AFT = 0.1270
R_FWD = 0.1015
Y_TRANS_AFT = 2.38
Y_TRANS_FWD = 2.52
Y_RADOME_BASE = 3.12
V_BODY = 0.22


def _fbm(h, w, freqs=(4, 12, 32, 80), weights=(0.38, 0.28, 0.20, 0.14), seed=162):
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


def generate_essm_textures():
    """Generate crisp 2048x1024 RIM-162 ESSM PBR atlas with circular countersunk rivets & zero UV seam!"""
    os.makedirs(TEX_DIR, exist_ok=True)
    W, H = 2048, 1024
    u = np.linspace(0.0, 1.0, W, endpoint=False)[None, :]
    v = np.linspace(0.0, 1.0, H, endpoint=False)[:, None]
    y_m = u * L
    # Seamless angular coordinate v_ang in [0, 1) strictly inside body strip [V_BODY, 1.0)
    v_ang = np.clip((v - V_BODY) / (1.0 - V_BODY), 0.0, 1.0)

    n1 = _fbm(H, W, (6, 18, 48, 128), (0.36, 0.28, 0.22, 0.14), seed=1621)
    n2 = _fbm(H, W, (24, 64, 160), (0.42, 0.34, 0.24), seed=1622)

    # 1. Semi-gloss US Navy white polyurethane airframe vs distinct matte warm-grey ceramic radome (Y >= 3.12m)!
    radome = (y_m >= Y_RADOME_BASE).astype(np.float32)
    r = (0.89 * (1.0 - radome) + 0.72 * radome) * (0.97 + 0.04 * n1 + 0.015 * n2)
    g = (0.90 * (1.0 - radome) + 0.72 * radome) * (0.97 + 0.04 * n1 + 0.015 * n2)
    b = (0.90 * (1.0 - radome) + 0.70 * radome) * (0.97 + 0.04 * n1 + 0.015 * n2)
    rough = np.clip(0.30 + 0.08 * n1 + 0.32 * radome, 0.20, 0.85)
    metal = np.zeros((H, W), dtype=np.float32)
    hgt = (n2 - 0.5) * 0.04
    ao = np.ones((H, W), dtype=np.float32) * 0.96

    # 2. Exact Tactical Ordnance Bands (ref1_essm_flight.jpg & ref2_essm_launch.jpg!):
    # (a) Crisp NARROW ordnance yellow HE warhead band on 8" forward section AHEAD of flare (Y = 2.535 .. 2.578 m)!
    band_yel = ((y_m >= 2.535) & (y_m <= 2.578)).astype(np.float32)
    r = r * (1.0 - band_yel) + 0.94 * band_yel
    g = g * (1.0 - band_yel) + 0.74 * band_yel
    b = b * (1.0 - band_yel) + 0.04 * band_yel
    # (b) Narrow deep maroon/brown rocket-motor band aft (Y = 0.78 .. 0.845 m)
    band_brn = ((y_m >= 0.78) & (y_m <= 0.845)).astype(np.float32)
    r = r * (1.0 - band_brn) + 0.30 * band_brn
    g = g * (1.0 - band_brn) + 0.09 * band_brn
    b = b * (1.0 - band_brn) + 0.06 * band_brn

    # 3. Machined stainless TVC tail collar (Y <= 0.070m) + dark radome base ring + metallic nose tip cap (Y >= 3.60m)
    tvc_col = (y_m <= 0.070).astype(np.float32)
    nose_tip = (y_m >= 3.605).astype(np.float32)
    met_zone = np.maximum(tvc_col, nose_tip)
    r = r * (1.0 - met_zone) + 0.62 * met_zone
    g = g * (1.0 - met_zone) + 0.64 * met_zone
    b = b * (1.0 - met_zone) + 0.67 * met_zone
    metal = np.maximum(metal, met_zone * 0.88)
    rough = rough * (1.0 - met_zone) + 0.24 * met_zone

    # 4. Crisp section joint grooves + TRUE CIRCULAR countersunk fasteners (NO square pixel blocks!)
    joints = [0.070, 0.34, 1.05, 1.98, 2.38, 2.52, 2.78, 3.12]
    for yj in joints:
        jm = np.broadcast_to((np.abs(y_m - yj) < 0.0032).astype(np.float32), (H, W))
        r *= (1.0 - 0.62 * jm)
        g *= (1.0 - 0.62 * jm)
        b *= (1.0 - 0.62 * jm)
        hgt -= jm * 0.50
        ao *= (1.0 - 0.34 * jm)
        if yj in (0.34, 2.38, 2.52, 2.78, 3.12):
            n_riv = 28.0
            du = (y_m - (yj - 0.016)) / 0.0042
            dv_phase = ((v_ang * n_riv) % 1.0) - 0.5
            dv = dv_phase / 0.14
            dist2 = du * du + dv * dv
            riv = np.clip(1.0 - dist2, 0.0, 1.0) * (v >= V_BODY)
            r = r * (1.0 - 0.62 * riv) + 0.16 * riv
            g = g * (1.0 - 0.62 * riv) + 0.16 * riv
            b = b * (1.0 - 0.62 * riv) + 0.18 * riv
            hgt -= riv * 0.32
            metal = np.maximum(metal, riv * 0.55)

    # 5. Subtle launch-exhaust soot on aft 0.22m
    soot = np.broadcast_to(np.clip(1.0 - y_m / 0.22, 0.0, 1.0), (H, W)) * (0.18 + 0.14 * n1)
    r *= (1.0 - soot)
    g *= (1.0 - soot)
    b *= (1.0 - soot)
    rough = np.clip(rough + soot * 0.32, 0.20, 0.90)

    # 6. Fin & strake UV strip (v < V_BODY): white painted strakes + brushed stainless tail fins/leading edges
    is_fin = np.broadcast_to((v < V_BODY), (H, W))
    fin_met = np.broadcast_to((v < V_BODY * 0.38), (H, W))
    f_r = np.where(fin_met, 0.58 * (0.94 + 0.10 * n2), 0.88 * (0.97 + 0.04 * n1))
    f_g = np.where(fin_met, 0.60 * (0.94 + 0.10 * n2), 0.89 * (0.97 + 0.04 * n1))
    f_b = np.where(fin_met, 0.63 * (0.94 + 0.10 * n2), 0.89 * (0.97 + 0.04 * n1))
    r = np.where(is_fin, f_r, r)
    g = np.where(is_fin, f_g, g)
    b = np.where(is_fin, f_b, b)
    rough = np.where(is_fin, np.where(fin_met, 0.28 + 0.08 * n2, 0.32 + 0.07 * n1), rough)
    metal = np.where(is_fin, np.where(fin_met, 0.85, 0.04), metal)
    hgt = np.where(is_fin, (n2 - 0.5) * 0.03, hgt)

    p_alb = os.path.join(TEX_DIR, "essm_albedo.png")
    p_nrm = os.path.join(TEX_DIR, "essm_normal.png")
    p_orm = os.path.join(TEX_DIR, "essm_orm.png")
    _save_png(p_alb, np.stack([r, g, b], axis=-1), srgb=True)
    _save_png(p_nrm, _height_to_normal(hgt, 2.4), srgb=False)
    _save_png(p_orm, np.stack([ao, rough, metal], axis=-1), srgb=False)
    return p_alb, p_nrm, p_orm


def _make_pbr_mat(name, tex_tuple=None, color=(0.5, 0.5, 0.5, 1.0), metallic=0.0, roughness=0.45, coat=0.0):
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
    if coat > 0.0 and "Coat Weight" in bsdf.inputs:
        bsdf.inputs["Coat Weight"].default_value = coat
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
            # Use exact i/seg .. (i+1)/seg mapped strictly inside [V_BODY+0.002, 0.998] -> ZERO wrap seam!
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


def _add_airfoil_fin(bm, uvl, ang_deg, root_r, span_r, y_root_aft, y_root_fwd, y_tip_aft, y_tip_fwd,
                     half_t_root, half_t_tip, mi, uv_v=0.14):
    a = math.radians(ang_deg)
    out = Vector((math.cos(a), 0.0, math.sin(a)))
    tang = Vector((-math.sin(a), 0.0, math.cos(a)))
    r_le = out * root_r + Vector((0, y_root_fwd, 0))
    r_te = out * root_r + Vector((0, y_root_aft, 0))
    r_mid = out * root_r + Vector((0, 0.5 * (y_root_fwd + y_root_aft), 0))
    t_le = out * span_r + Vector((0, y_tip_fwd, 0))
    t_te = out * span_r + Vector((0, y_tip_aft, 0))
    t_mid = out * span_r + Vector((0, 0.5 * (y_tip_fwd + y_tip_aft), 0))
    vr = [bm.verts.new(p) for p in (r_le, r_mid + tang * half_t_root, r_te, r_mid - tang * half_t_root)]
    vt = [bm.verts.new(p) for p in (t_le, t_mid + tang * half_t_tip, t_te, t_mid - tang * half_t_tip)]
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


def _add_contoured_shoe(bm, uvl, ang_deg, y_ctr, mi):
    """Low-profile beveled Mk 41 / Mk 29 dorsal/ventral launch-shoe pocket (NO raw Lego box!)."""
    a = math.radians(ang_deg)
    out = Vector((math.cos(a), 0.0, math.sin(a)))
    tang = Vector((-math.sin(a), 0.0, math.cos(a)))
    # Tapered aerodynamic fairing shoe hugging R_AFT (protrudes only 10mm!)
    r_in = R_AFT - 0.004
    r_out = R_AFT + 0.011
    y0, y1 = y_ctr - 0.065, y_ctr + 0.065
    y0_t, y1_t = y_ctr - 0.042, y_ctr + 0.042
    ht_b, ht_t = 0.016, 0.010
    vb = [
        bm.verts.new(out * r_in + tang * ht_b + Vector((0, y0, 0))),
        bm.verts.new(out * r_in - tang * ht_b + Vector((0, y0, 0))),
        bm.verts.new(out * r_in - tang * ht_b + Vector((0, y1, 0))),
        bm.verts.new(out * r_in + tang * ht_b + Vector((0, y1, 0))),
    ]
    vt = [
        bm.verts.new(out * r_out + tang * ht_t + Vector((0, y0_t, 0))),
        bm.verts.new(out * r_out - tang * ht_t + Vector((0, y0_t, 0))),
        bm.verts.new(out * r_out - tang * ht_t + Vector((0, y1_t, 0))),
        bm.verts.new(out * r_out + tang * ht_t + Vector((0, y1_t, 0))),
    ]
    for i in range(4):
        j = (i + 1) % 4
        f = bm.faces.new([vb[i], vb[j], vt[j], vt[i]])
        f.material_index = mi
        for lp in f.loops:
            lp[uvl].uv = (0.5, 0.5)
    f_top = bm.faces.new(vt)
    f_top.material_index = mi
    for lp in f_top.loops:
        lp[uvl].uv = (0.5, 0.5)


def _finalize_obj(name, bm, mats, parent):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    for m in mats:
        mesh.materials.append(m)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.parent = parent
    return obj


def build_essm():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    tex_tuple = generate_essm_textures()
    m_body = _make_pbr_mat("ESSM_Airframe", tex_tuple=tex_tuple, coat=0.45)
    m_dark = _make_pbr_mat("ESSM_DarkMetal", color=(0.08, 0.085, 0.092, 1.0), metallic=0.84, roughness=0.38)
    m_noz = _make_pbr_mat("ESSM_NozzleInterior", color=(0.03, 0.03, 0.035, 1.0), metallic=0.50, roughness=0.68)
    mats = [m_body, m_dark, m_noz]

    root = bpy.data.objects.new("ESSM", None)
    bpy.context.collection.objects.link(root)

    bm = bmesh.new()
    uvl = bm.loops.layers.uv.new("UVMap")

    # Stepped 10" -> 8" fuselage + smooth 12-ring tangent-ogive ceramic radome (40 segments)
    prof = [
        (0.00, 0.112),
        (0.025, 0.123),
        (0.070, R_AFT),
        (0.34, R_AFT),
        (Y_TRANS_AFT, R_AFT),
        (Y_TRANS_FWD, R_FWD),
        (Y_RADOME_BASE, R_FWD),
    ]
    rad_len = L - Y_RADOME_BASE
    for k in range(1, 13):
        t = k / 13.0
        yy = Y_RADOME_BASE + t * rad_len
        rr = R_FWD * math.pow(max(0.0, 1.0 - t * t), 0.62)
        prof.append((yy, max(0.003, rr)))
    rings = _revolve(bm, uvl, prof, mi=0, seg=40, smooth=True)
    tip_v = bm.verts.new((0.0, L, 0.0))
    for i in range(40):
        f = bm.faces.new([rings[-1][i], rings[-1][(i + 1) % 40], tip_v])
        f.material_index = 0
        f.smooth = True
        for lp in f.loops:
            lp[uvl].uv = (0.995, V_BODY + 0.5)

    # Recessed carbon-phenolic TVC rocket nozzle bell at tail
    noz_prof = [(0.00, 0.112), (0.00, 0.088), (0.08, 0.058), (0.14, 0.042), (0.14, 0.002)]
    _revolve(bm, uvl, noz_prof, mi=2, seg=32, smooth=True, cap1=True, fixed_uv=(0.5, 0.5))

    # 4 Slim low-aspect-ratio cruciform strake wings (R_tip = 0.188m — accurate ref1/ref2 proportions!)
    # + stepped fuselage root mounting rails + 4 cropped-delta aft TVC control fins (R_tip = 0.255m)
    for ang in (45, 135, 225, 315):
        # Stepped root mounting rail along fuselage
        _add_airfoil_fin(bm, uvl, ang, root_r=R_AFT - 0.004, span_r=R_AFT + 0.012,
                         y_root_aft=0.35, y_root_fwd=2.36, y_tip_aft=0.36, y_tip_fwd=2.34,
                         half_t_root=0.015, half_t_tip=0.011, mi=0, uv_v=0.16)
        # Main slim aerodynamic strake fin
        _add_airfoil_fin(bm, uvl, ang, root_r=R_AFT + 0.008, span_r=0.188,
                         y_root_aft=0.38, y_root_fwd=2.32, y_tip_aft=0.46, y_tip_fwd=2.12,
                         half_t_root=0.009, half_t_tip=0.003, mi=0, uv_v=0.15)
        # 4 Swept cropped-delta aft TVC control fins (brushed stainless metal!)
        _add_airfoil_fin(bm, uvl, ang, root_r=R_AFT - 0.004, span_r=0.255,
                         y_root_aft=0.055, y_root_fwd=0.295, y_tip_aft=0.040, y_tip_fwd=0.175,
                         half_t_root=0.009, half_t_tip=0.0028, mi=0, uv_v=0.04)

    # Low-profile contoured dorsal & ventral Mk 41/Mk 29 launch-shoe pockets (NO protruding Lego blocks!)
    for a_deg in (0, 180):
        for ly in (1.15, 2.08):
            _add_contoured_shoe(bm, uvl, a_deg, ly, mi=1)

    _finalize_obj("ESSM_Body", bm, mats, root)

    # ESSM_Far (~72 tris)
    bm_f = bmesh.new()
    uvl_f = bm_f.loops.layers.uv.new("UVMap")
    _revolve(bm_f, uvl_f, [(0.0, R_AFT), (2.45, R_AFT), (3.12, R_FWD), (L, 0.005)], mi=0, seg=8, smooth=True, cap0=True, cap1=True)
    for ang in (45, 135, 225, 315):
        _add_airfoil_fin(bm_f, uvl_f, ang, R_AFT * 0.85, 0.19, 0.05, 2.30, 0.05, 2.10, 0.006, 0.003, 0, uv_v=0.14)
    _finalize_obj("ESSM_Far", bm_f, [m_body], root)

    for ename, loc in [
        ("Exhaust_Sustainer", (0.0, 0.0, 0.0)),
        ("Nozzle", (0.0, 0.0, 0.0)),
        ("Nose_Tip", (0.0, L, 0.0)),
        ("Body_Mid", (0.0, L * 0.5, 0.0)),
    ]:
        e = bpy.data.objects.new(ename, None)
        e.empty_display_type = "PLAIN_AXES"
        e.empty_display_size = 0.25
        e.location = loc
        bpy.context.collection.objects.link(e)
        e.parent = root

    return root


def export_essm(root):
    os.makedirs(OUT_DIR, exist_ok=True)
    out_path = os.path.join(OUT_DIR, "essm.gltf")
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
    tris = sum(len(p.vertices) - 2 for o in bpy.data.objects if o.type == "MESH" and o.name != "ESSM_Far" for p in o.data.polygons)
    print(f"[EXPORT] {out_path} ({tris} LOD0 tris)")


def render_essm_studio():
    if "ESSM_Far" in bpy.data.objects:
        bpy.data.objects["ESSM_Far"].hide_render = True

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

    world = bpy.data.worlds.new("MissileWorld")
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

    # 1. UNCROPPED full-silhouette 3/4 hero shot from radome tip to TVC tail nozzle!
    _shoot("Cam_ESSM_Hero", (4.0, 0.2, 1.75), (0.0, 1.83, 0.0), 42.0, "essm_1_hero.png")
    # 2. Close-up of 8"->10" flare, narrow yellow band ahead of flare, slim strakes & circular rivets!
    _shoot("Cam_ESSM_Detail", (1.65, 3.35, 0.65), (0.0, 2.42, 0.0), 56.0, "essm_2_detail.png")


if __name__ == "__main__":
    root = build_essm()
    export_essm(root)
    render_essm_studio()
