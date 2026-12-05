"""Virginia-class Block V Attack Submarine (SSN-774 / VPM) — High-craft lofted geometry + 2048x2048 PBR textures.

Real-world dimensions (exact 1:1 scale, 1 unit = 1 m):
  LOA:        140.2 m (460 ft — includes 25.3 m midships Virginia Payload Module)
  Beam:        10.4 m (34 ft, hull radius 5.20 m)
  Waterline:  Z = 0.0 surfaced (hull center Z = -3.0 m, keel Z = -8.2 m, sail top Z = +8.8 m)

Armament & Sensors (Block V):
  - 2x Forward VPT (Virginia Payload Tubes, 6 Tomahawks each = 12) with hinged VPT_Cover_1..2 & VLS_Tube_1..2
  - 4x Midships VPM (Virginia Payload Module, 7 Tomahawks each = 28) with hinged VPM_Cover_1..4 & VLS_Tube_3..6
    -> Total: 40 BGM-109 Tomahawk Block V cruise missiles
  - 4x 533 mm (21") forward torpedo tubes (Torp_Tube_1..4, 2 port + 2 starboard) for Mk 48 Mod 7 ADCAP
  - Large Aperture Bow (LAB) conformal sonar, chin active HF sonar fairing, 3x/side LWWAA flank panels,
    cruciform stern with towed-array (TB-29A) fairing, shrouded pump-jet propulsor (PumpJet_Rotor)
  - Blended cusp sail with retractable Sail_Masts (AN/BVS-1 photonics, AN/BPS-16 radar, AN/BLQ-10 ESM, SubHDR)
  - Retractable bow dive planes (BowPlane_P, BowPlane_S)

Coordinate convention: Blender +Y bow forward, +Z up -> glTF export (export_yup=True) gives Godot -Z forward, +Y up.
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix, Euler

ROOT = r"D:\Naval Wargame"
SSN_DIR = os.path.join(ROOT, "assets", "ships", "ssn774")
TEX_DIR = os.path.join(SSN_DIR, "textures")
ARTIFACT_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\b948ef4d-380a-4f3b-aa6d-251d56f230ac"

for d in (SSN_DIR, TEX_DIR):
    os.makedirs(d, exist_ok=True)


# ================================================================ 2048x2048 PBR Anechoic Tile Textures
def save_png(arr, path, srgb=True):
    h, w = arr.shape[:2]
    rgba = np.concatenate([arr, np.ones((h, w, 1), np.float32)], axis=-1) if arr.shape[2] == 3 else arr.astype(np.float32)
    flat = np.clip(rgba[::-1], 0.0, 1.0).astype(np.float32).ravel()
    img = bpy.data.images.new("_tmp_ssn_tex", width=w, height=h, alpha=(arr.shape[2] == 4))
    img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    img.pixels.foreach_set(flat)
    img.update()
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def generate_textures():
    """Generates 2048x2048 anechoic rubber tile albedo, normal, and ORM maps."""
    rng = np.random.default_rng(7745)
    H = W = 2048
    ys = np.linspace(0.0, 1.0, H, dtype=np.float32)[:, None]
    xs = np.linspace(0.0, 1.0, W, dtype=np.float32)[None, :]

    # Subtle multi-scale ocean/hull weathering noise
    def fbm(res_list):
        acc = np.zeros((H, W), np.float32)
        amp = 1.0
        norm = 0.0
        for r in res_list:
            g = rng.random((r, r), dtype=np.float32)
            # Bilinear upsample via repeat + smooth
            yi = (ys * (r - 1)).astype(np.int32)
            xi = (xs * (r - 1)).astype(np.int32)
            yf = ys * (r - 1) - yi
            xf = xs * (r - 1) - xi
            y1 = np.minimum(yi + 1, r - 1)
            x1 = np.minimum(xi + 1, r - 1)
            v = ((1 - xf) * (1 - yf) * g[yi, xi]
                 + xf * (1 - yf) * g[yi, x1]
                 + (1 - xf) * yf * g[y1, xi]
                 + xf * yf * g[y1, x1])
            acc += v * amp
            norm += amp
            amp *= 0.5
        return acc / norm

    macro = fbm([8, 16, 32, 64])
    micro = fbm([128, 256])

    # Anechoic rubber tile grid (64 x 128 tiles with subtle per-tile tone variation)
    tx = (xs * 128.0).astype(np.int32) % 128
    ty = (ys * 64.0).astype(np.int32) % 64
    tile_tone = rng.normal(0.0, 0.012, (64, 128)).astype(np.float32)[ty, tx]

    # Delicate tile seam grooves (very subtle so it reads as matte rubber tiles, not weld lines)
    fx = (xs * 128.0) % 1.0
    fy = (ys * 64.0) % 1.0
    seam = ((fx < 0.045) | (fy < 0.045)).astype(np.float32)

    # Base dark charcoal-navy anechoic rubber (slightly lighter than pure black so contours read in sunlit ocean)
    base = np.zeros((H, W, 3), np.float32)
    base[..., 0] = 0.068 + 0.022 * macro + 0.008 * micro + tile_tone - 0.014 * seam
    base[..., 1] = 0.074 + 0.024 * macro + 0.008 * micro + tile_tone - 0.015 * seam
    base[..., 2] = 0.084 + 0.026 * macro + 0.009 * micro + tile_tone - 0.015 * seam

    # Subtle salt-spray / waterline band lightening near upper-middle UV
    salt = np.exp(-((ys - 0.52) / 0.14) ** 2) * (0.012 + 0.018 * macro)
    base += salt[..., None] * np.array([0.85, 0.90, 0.96], np.float32)

    # Heightmap for normal generation (gentle rubber tile bevels + micro grain)
    height = 0.5 - 0.22 * seam + 0.08 * micro + 0.05 * tile_tone * 10.0
    gx = np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)
    gy = np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)
    strength = 1.6
    nx = -gx * strength
    ny = -gy * strength
    nz = np.ones_like(nx)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz)
    nrm = np.stack([nx * inv * 0.5 + 0.5, ny * inv * 0.5 + 0.5, nz * inv * 0.5 + 0.5], axis=-1)

    # ORM: R=AO, G=Roughness (0.68..0.86 wet matte rubber), B=Metallic (0.04)
    ao = np.clip(1.0 - 0.18 * seam - 0.08 * (1.0 - macro), 0.65, 1.0)
    rough = np.clip(0.70 + 0.12 * macro + 0.06 * micro + 0.05 * seam, 0.52, 0.92)
    metal = np.full((H, W), 0.04, np.float32)
    orm = np.stack([ao, rough, metal], axis=-1)

    p_alb = os.path.join(TEX_DIR, "ssn774_hull_albedo.png")
    p_nrm = os.path.join(TEX_DIR, "ssn774_hull_normal.png")
    p_orm = os.path.join(TEX_DIR, "ssn774_hull_orm.png")
    save_png(base, p_alb, srgb=True)
    save_png(nrm, p_nrm, srgb=False)
    save_png(orm, p_orm, srgb=False)
    return p_alb, p_nrm, p_orm


# ================================================================ Material Helpers
def make_textured_mat(name, p_alb, p_nrm, p_orm):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    tex_alb = nt.nodes.new("ShaderNodeTexImage")
    tex_alb.image = bpy.data.images.load(p_alb)
    tex_alb.image.colorspace_settings.name = "sRGB"
    nt.links.new(tex_alb.outputs["Color"], bsdf.inputs["Base Color"])

    tex_orm = nt.nodes.new("ShaderNodeTexImage")
    tex_orm.image = bpy.data.images.load(p_orm)
    tex_orm.image.colorspace_settings.name = "Non-Color"
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(tex_orm.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])

    tex_nrm = nt.nodes.new("ShaderNodeTexImage")
    tex_nrm.image = bpy.data.images.load(p_nrm)
    tex_nrm.image.colorspace_settings.name = "Non-Color"
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nmap.inputs["Strength"].default_value = 0.55
    nt.links.new(tex_nrm.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def make_solid_mat(name, rgba, rough=0.45, metal=0.25):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = rgba
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    return mat


def set_smooth(obj):
    if obj.type != "MESH":
        return
    for p in obj.data.polygons:
        p.use_smooth = True


def box_uv(mesh, scale=0.06):
    uv_layer = mesh.uv_layers.new(name="UVMap")
    for poly in mesh.polygons:
        n = poly.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for li in poly.loop_indices:
            v = mesh.vertices[mesh.loops[li].vertex_index].co
            if az >= ax and az >= ay:
                uv = (v.x * scale, v.y * scale)
            elif ax >= ay:
                uv = (v.y * scale, v.z * scale)
            else:
                uv = (v.x * scale, v.z * scale)
            uv_layer.data[li].uv = uv


def link_obj(obj, parent=None):
    bpy.context.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


# ================================================================ Hull Profile Mathematics
# Virginia-class Block V: LOA = 140.2 m (y in [-70.1, +70.1]), Beam = 10.4 m (R = 5.20 m)
# Hull axis at Z = -3.00 m so surfaced waterline Z = 0.0 puts top of casing at +2.2 m and keel at -8.2 m.
HULL_Z = -3.00
R_MAX = 5.20
Y_BOW = 70.10
Y_STERN = -70.10


def hull_radius(y):
    """Smooth teardrop/parabolic bow + long cylindrical Block V midbody + sleek parabolic stern."""
    # Bow dome: y from +55.5 to +70.1 (14.6 m elliptical nose)
    if y > 55.5:
        t = min(max((y - 55.5) / (Y_BOW - 55.5), 0.0), 1.0)
        # Blunt acoustic LAB dome: super-ellipse n=2.2
        return R_MAX * max(1.0 - t ** 2.15, 0.0) ** (1.0 / 2.15)
    # Parallel midbody (includes 25.3 m VPM section): y from -36.0 to +55.5
    if y >= -36.0:
        return R_MAX
    # Tapered stern cone: y from -36.0 down to -70.1 (34.1 m smooth tail taper to propulsor hub)
    t = min(max((-36.0 - y) / (-36.0 - Y_STERN), 0.0), 1.0)
    # Smooth cubic taper down to 0.78 m hub radius at propulsor
    s = 1.0 - (3 * t * t - 2 * t * t * t) * 0.86
    return max(R_MAX * s, 0.65)


def build_hull(mat_hull, mat_dark, parent):
    """Builds the main lofted Virginia Block V pressure hull + blended flat dorsal casing + VPM hump."""
    bm = bmesh.new()
    # Dense y stations around bow, VPT, sail, VPM, and stern
    ys_list = (
        list(np.linspace(Y_STERN, -62.0, 10))
        + list(np.linspace(-60.0, -36.0, 16))
        + list(np.linspace(-34.0, 54.0, 44))
        + list(np.linspace(55.5, 68.5, 16))
        + [69.3, 69.8, 70.05]
    )
    n_seg = 48
    rings = []

    for y in ys_list:
        r = hull_radius(y)
        ring = []
        # Dorsal casing flat-top blend along midbody (-42 <= y <= +54)
        casing_w = 0.0
        if -44.0 < y < 56.0:
            # Smooth ramp at bow & stern ends of casing
            f_bow = min(max((56.0 - y) / 7.0, 0.0), 1.0)
            f_aft = min(max((y + 44.0) / 10.0, 0.0), 1.0)
            casing_w = f_bow * f_aft

        # Raised VPM dorsal collar hump (-24.5 <= y <= -6.0)
        vpm_hump = 0.0
        if -25.0 < y < -5.5:
            fb = min(max((-5.5 - y) / 3.0, 0.0), 1.0)
            fa = min(max((y + 25.0) / 3.0, 0.0), 1.0)
            vpm_hump = 0.68 * fb * fa

        for i in range(n_seg):
            ang = 2.0 * math.pi * i / n_seg  # 0 = +Z top, pi/2 = +X starboard
            sx = math.sin(ang)
            cz = math.cos(ang)
            x = r * sx
            z = HULL_Z + r * cz

            # Flatten top of hull into crisp Virginia dorsal walking deck + slight VPM hump
            if casing_w > 0.0 and cz > 0.62:
                # Blend top arc toward flat deck at Z = HULL_Z + R_MAX * 0.965 + vpm_hump
                top_z = HULL_Z + r * 0.965 + vpm_hump
                blend = min((cz - 0.62) / 0.25, 1.0) * casing_w
                z = z * (1.0 - blend) + top_z * blend
                # Slight shoulder fairing widen for VPM collar
                if vpm_hump > 0.05:
                    x *= 1.0 + 0.055 * blend * (vpm_hump / 0.68)

            ring.append(bm.verts.new((x, y, z)))
        rings.append(ring)

    # Connect rings
    for ri in range(len(rings) - 1):
        r0, r1 = rings[ri], rings[ri + 1]
        for i in range(n_seg):
            ni = (i + 1) % n_seg
            bm.faces.new((r0[i], r0[ni], r1[ni], r1[i]))

    # Cap bow nose tip & stern hub
    bow_tip = bm.verts.new((0.0, Y_BOW, HULL_Z))
    for i in range(n_seg):
        ni = (i + 1) % n_seg
        bm.faces.new((rings[-1][i], rings[-1][ni], bow_tip))

    stern_cap = bm.verts.new((0.0, Y_STERN - 0.35, HULL_Z))
    for i in range(n_seg):
        ni = (i + 1) % n_seg
        bm.faces.new((rings[0][ni], rings[0][i], stern_cap))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("SSN774_Hull_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    box_uv(mesh, scale=0.045)
    mesh.materials.append(mat_hull)
    obj = bpy.data.objects.new("SSN774_Hull", mesh)
    set_smooth(obj)
    return link_obj(obj, parent)


def build_sail_and_masts(mat_hull, mat_metal, mat_optics, mat_white, parent):
    """Builds the Virginia-class blended-cusp sail + retractable Sail_Masts group."""
    # Sail spans y = +24.5 (trailing edge) to +35.0 (leading edge), height Z = +1.6 to +8.6 m
    # Leading edge has the signature blended cusp fillet sweeping forward to y = +38.5 at hull join!
    bm = bmesh.new()
    z_levels = [1.4, 2.0, 2.7, 3.5, 4.6, 5.8, 7.0, 8.1, 8.55, 8.75]
    n_seg = 32
    rings = []

    for zl in z_levels:
        t = min(max((zl - 1.4) / (8.75 - 1.4), 0.0), 1.0)
        # Cusp fillet at bottom of leading edge
        cusp_fwd = 3.8 * ((1.0 - min(t / 0.36, 1.0)) ** 2.2)
        y_le = 35.0 + cusp_fwd - 0.45 * t
        y_te = 24.6 + 0.25 * t
        half_w = (1.52 - 0.14 * t) * (1.0 + 0.18 * ((1.0 - min(t / 0.28, 1.0)) ** 2))
        if zl >= 8.70:
            half_w *= 0.72
            y_le -= 0.25
            y_te += 0.25

        chord = y_le - y_te
        ring = []
        for i in range(n_seg):
            ang = 2.0 * math.pi * i / n_seg  # 0 = leading edge (+Y), pi = trailing edge (-Y)
            u = 0.5 * (1.0 - math.cos(ang))  # 0 at LE, 1 at TE
            y = y_le - u * chord
            # NACA-like streamlined sail cross section: fuller forward, crisp tapered tail
            profile = math.sin(ang)
            thickness = math.pow(max(1.0 - u, 0.0), 0.45) * (0.45 + 0.55 * math.sin(math.pi * math.pow(u, 0.7)))
            x = math.copysign(half_w * thickness, profile) if abs(profile) > 1e-5 else 0.0
            ring.append(bm.verts.new((x, y, zl)))
        rings.append(ring)

    for ri in range(len(rings) - 1):
        r0, r1 = rings[ri], rings[ri + 1]
        for i in range(n_seg):
            ni = (i + 1) % n_seg
            bm.faces.new((r0[i], r0[ni], r1[ni], r1[i]))

    # Cap sail top
    top_c = bm.verts.new((0.0, 29.8, 8.78))
    for i in range(n_seg):
        ni = (i + 1) % n_seg
        bm.faces.new((rings[-1][i], rings[-1][ni], top_c))

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("SSN774_Sail_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    box_uv(mesh, scale=0.07)
    mesh.materials.append(mat_hull)
    sail = bpy.data.objects.new("SSN774_Sail", mesh)
    set_smooth(sail)
    link_obj(sail, parent)

    # Retractable Sail Masts parent (Submarine.cs smoothly raises/lowers this at Periscope Depth)
    masts_root = bpy.data.objects.new("Sail_Masts", None)
    masts_root.location = (0.0, 29.8, 8.65)
    link_obj(masts_root, parent)

    # 6 realistic masts: AN/BVS-1 photonics (x2), AN/BPS-16 radar, AN/BLQ-10 ESM, SubHDR SATCOM, Snorkel
    mast_specs = [
        ("Mast_Photonics_1",  0.32,  2.2, 0.14, 5.2, True),
        ("Mast_Photonics_2", -0.32,  1.5, 0.14, 4.9, True),
        ("Mast_BPS16_Radar",  0.00,  3.3, 0.16, 3.6, False),
        ("Mast_BLQ10_ESM",    0.26, -0.4, 0.15, 5.6, False),
        ("Mast_SubHDR",      -0.28, -1.2, 0.13, 4.7, False),
        ("Mast_Snorkel",      0.00, -2.5, 0.24, 3.2, False),
    ]
    for mname, mx, my, mr, mh, is_opt in mast_specs:
        bm_m = bmesh.new()
        bmesh.ops.create_cone(
            bm_m, cap_ends=True, cap_tris=False, segments=16,
            radius1=mr * 1.15, radius2=mr * 0.85, depth=mh,
            matrix=Matrix.Translation((mx, my, mh * 0.5 - 1.2)),
        )
        # Sensor head housing at mast tip
        head_r = mr * 1.55 if is_opt else mr * 1.35
        bmesh.ops.create_cone(
            bm_m, cap_ends=True, cap_tris=False, segments=16,
            radius1=head_r, radius2=head_r * 0.82, depth=0.65,
            matrix=Matrix.Translation((mx, my, mh - 1.05)),
        )
        mm = bpy.data.meshes.new(mname + "_Mesh")
        bm_m.to_mesh(mm)
        bm_m.free()
        mm.materials.append(mat_optics if is_opt else mat_metal)
        mo = bpy.data.objects.new(mname, mm)
        set_smooth(mo)
        link_obj(mo, masts_root)

    return sail, masts_root


def build_sonar_and_hydroplanes(mat_hull, mat_dark, parent):
    """Builds LWWAA flank sonar panels, chin HF active sonar fairing, retractable bow planes, and stern stabilizers."""
    # 1. LWWAA Flank Sonar Panels (3 conformal streamlined blisters per side, matching Ref Images 2 & 3)
    bm_flank = bmesh.new()
    flank_ys = [26.0, 1.5, -24.0]
    for side in (-1.0, 1.0):
        for fy in flank_ys:
            # Streamlined bevelled conformal panel protruding slightly from hull side
            res = bmesh.ops.create_cube(bm_flank, size=1.0)
            for v in res["verts"]:
                # Taper forward/aft and top/bottom edges smoothly
                edge_f = 0.72 if abs(v.co.y) > 0.4 or abs(v.co.z) > 0.4 else 1.0
                vx = side * (R_MAX - 0.18 + (0.42 if v.co.x * side > 0 else -0.20) * edge_f)
                vy = fy + v.co.y * 8.6
                vz = HULL_Z - 0.65 + v.co.z * 2.35
                v.co = Vector((vx, vy, vz))
    bmesh.ops.bevel(bm_flank, geom=list(bm_flank.edges), offset=0.22, segments=3, affect="EDGES")
    m_flank = bpy.data.meshes.new("LWWAA_Flank_Arrays_Mesh")
    bm_flank.to_mesh(m_flank)
    bm_flank.free()
    box_uv(m_flank, scale=0.08)
    m_flank.materials.append(mat_hull)
    o_flank = bpy.data.objects.new("LWWAA_Flank_Arrays", m_flank)
    set_smooth(o_flank)
    link_obj(o_flank, parent)

    # 2. Chin-mounted HF active sonar dome under the bow (Ref Images 2, 3, 4)
    bm_chin = bmesh.new()
    bmesh.ops.create_icosphere(bm_chin, subdivisions=3, radius=1.0)
    for v in bm_chin.verts:
        v.co = Vector((v.co.x * 1.45, 60.5 + v.co.y * 3.8, HULL_Z - 4.75 + v.co.z * 0.95))
    m_chin = bpy.data.meshes.new("Chin_Sonar_Mesh")
    bm_chin.to_mesh(m_chin)
    bm_chin.free()
    box_uv(m_chin, scale=0.1)
    m_chin.materials.append(mat_dark)
    o_chin = bpy.data.objects.new("Chin_Sonar", m_chin)
    set_smooth(o_chin)
    link_obj(o_chin, parent)

    # 3. Retractable Bow Dive Planes (NACA airfoil hydroplanes, y = +43.0, z = -1.55)
    def make_airfoil_fin(name, root_chord, tip_chord, span, thick, sweep_aft, loc, rot_euler, mat):
        bm_f = bmesh.new()
        n_c = 18
        # Build root and tip airfoil profiles along local +X span
        rings_f = []
        for s_frac in (0.0, 0.35, 0.75, 1.0):
            ch = root_chord * (1.0 - s_frac) + tip_chord * s_frac
            th = thick * (1.0 - 0.35 * s_frac)
            x_s = span * s_frac
            y_off = -sweep_aft * s_frac
            ring = []
            for i in range(n_c):
                ang = 2.0 * math.pi * i / n_c
                u = 0.5 * (1.0 - math.cos(ang))  # 0 LE, 1 TE
                y_c = (0.35 - u) * ch + y_off
                # Symmetric NACA 0015 thickness
                yt = 5.0 * th * (0.2969 * math.sqrt(max(u, 0.0)) - 0.1260 * u - 0.3516 * u * u + 0.2843 * u ** 3 - 0.1015 * u ** 4)
                z_c = math.copysign(yt, math.sin(ang)) if abs(math.sin(ang)) > 1e-5 else 0.0
                ring.append(bm_f.verts.new((x_s, y_c, z_c)))
            rings_f.append(ring)
        for ri in range(len(rings_f) - 1):
            r0, r1 = rings_f[ri], rings_f[ri + 1]
            for i in range(n_c):
                ni = (i + 1) % n_c
                bm_f.faces.new((r0[i], r0[ni], r1[ni], r1[i]))
        # Cap tip & root
        bm_f.faces.new(rings_f[-1])
        bm_f.faces.new(list(reversed(rings_f[0])))
        bmesh.ops.recalc_face_normals(bm_f, faces=bm_f.faces)
        mf = bpy.data.meshes.new(name + "_Mesh")
        bm_f.to_mesh(mf)
        bm_f.free()
        box_uv(mf, scale=0.12)
        mf.materials.append(mat)
        of = bpy.data.objects.new(name, mf)
        of.location = loc
        of.rotation_euler = rot_euler
        set_smooth(of)
        return link_obj(of, parent)

    make_airfoil_fin("BowPlane_S", 2.7, 1.5, 3.6, 0.42, 0.85, (4.55, 43.2, HULL_Z + 1.35), (0.0, 0.0, 0.0), mat_hull)
    make_airfoil_fin("BowPlane_P", 2.7, 1.5, 3.6, 0.42, 0.85, (-4.55, 43.2, HULL_Z + 1.35), (0.0, math.pi, 0.0), mat_hull)

    # 4. Cruciform Stern Stabilizers (Upper Rudder, Lower Rudder, Starboard & Port Stern Planes)
    make_airfoil_fin("Rudder_Upper", 5.2, 2.8, 5.4, 0.65, 1.75, (0.0, -61.5, HULL_Z + 1.15), (0.0, -math.pi * 0.5, 0.0), mat_hull)
    make_airfoil_fin("Rudder_Lower", 4.8, 2.5, 4.7, 0.60, 1.55, (0.0, -61.5, HULL_Z - 1.15), (0.0, math.pi * 0.5, 0.0), mat_hull)
    make_airfoil_fin("SternPlane_S", 4.6, 2.4, 5.2, 0.55, 1.50, (1.15, -61.5, HULL_Z), (0.0, 0.0, 0.0), mat_hull)
    make_airfoil_fin("SternPlane_P", 4.6, 2.4, 5.2, 0.55, 1.50, (-1.15, -61.5, HULL_Z), (0.0, math.pi, 0.0), mat_hull)

    # Towed-array (TB-29A) streamlined deployment fairing atop upper rudder
    bm_ta = bmesh.new()
    bmesh.ops.create_cone(
        bm_ta, cap_ends=True, cap_tris=False, segments=16,
        radius1=0.22, radius2=0.14, depth=4.6,
        matrix=Matrix.Translation((0.0, -62.8, HULL_Z + 6.45)) @ Matrix.Rotation(math.pi * 0.5, 4, "X"),
    )
    m_ta = bpy.data.meshes.new("TowedArray_Fairing_Mesh")
    bm_ta.to_mesh(m_ta)
    bm_ta.free()
    m_ta.materials.append(mat_dark)
    o_ta = bpy.data.objects.new("TowedArray_Fairing", m_ta)
    set_smooth(o_ta)
    link_obj(o_ta, parent)


def build_pumpjet(mat_hull, mat_metal, parent):
    """Builds the Virginia-class shrouded stern pump-jet propulsor + spinning PumpJet_Rotor."""
    # Annular airfoil shroud around stern hub (y = -66.6 to -70.4)
    bm_s = bmesh.new()
    n_u = 36
    # Cross-section profile of shroud wall (radius, y)
    prof = [
        (2.38, -66.5), (2.56, -67.2), (2.60, -68.2), (2.44, -69.4),
        (2.16, -70.45), (2.06, -70.35), (2.18, -69.2), (2.22, -68.0), (2.22, -67.0),
    ]
    rings = []
    for rad, py in prof:
        ring = []
        for i in range(n_u):
            a = 2.0 * math.pi * i / n_u
            ring.append(bm_s.verts.new((rad * math.cos(a), py, HULL_Z + rad * math.sin(a))))
        rings.append(ring)
    for ri in range(len(rings)):
        r0 = rings[ri]
        r1 = rings[(ri + 1) % len(rings)]
        for i in range(n_u):
            ni = (i + 1) % n_u
            bm_s.faces.new((r0[i], r0[ni], r1[ni], r1[i]))
    # 7 stator struts connecting hull cone to shroud
    for k in range(7):
        ang = 2.0 * math.pi * k / 7.0
        res = bmesh.ops.create_cube(bm_s, size=1.0)
        rot = Matrix.Rotation(ang, 4, "Y")
        for v in res["verts"]:
            p = Vector((1.45 + v.co.x * 1.45, -67.4 + v.co.y * 0.9, v.co.z * 0.14))
            p = rot @ p
            v.co = Vector((p.x, p.y, HULL_Z + p.z))

    bmesh.ops.recalc_face_normals(bm_s, faces=bm_s.faces)
    ms = bpy.data.meshes.new("PumpJet_Shroud_Mesh")
    bm_s.to_mesh(ms)
    bm_s.free()
    box_uv(ms, scale=0.12)
    ms.materials.append(mat_hull)
    os_obj = bpy.data.objects.new("PumpJet_Shroud", ms)
    set_smooth(os_obj)
    link_obj(os_obj, parent)

    # Spinning multi-blade pump-jet rotor inside shroud
    bm_r = bmesh.new()
    bmesh.ops.create_cone(
        bm_r, cap_ends=True, cap_tris=False, segments=20,
        radius1=0.68, radius2=0.18, depth=2.6,
        matrix=Matrix.Rotation(math.pi * 0.5, 4, "X"),
    )
    for k in range(9):
        ang = 2.0 * math.pi * k / 9.0
        res = bmesh.ops.create_cube(bm_r, size=1.0)
        rot = Matrix.Rotation(ang, 4, "Y") @ Matrix.Rotation(0.55, 4, "X")
        for v in res["verts"]:
            p = Vector((1.25 + v.co.x * 1.35, v.co.y * 0.55, v.co.z * 0.08))
            v.co = rot @ p
    bmesh.ops.recalc_face_normals(bm_r, faces=bm_r.faces)
    mr = bpy.data.meshes.new("PumpJet_Rotor_Mesh")
    bm_r.to_mesh(mr)
    bm_r.free()
    mr.materials.append(mat_metal)
    or_obj = bpy.data.objects.new("PumpJet_Rotor", mr)
    or_obj.location = (0.0, -68.9, HULL_Z)
    set_smooth(or_obj)
    link_obj(or_obj, parent)


def build_vls_and_torpedo_tubes(mat_hull, mat_hatch_in, mat_dark, parent):
    """Builds 2x forward VPT + 4x midships VPM hinged covers (ModelRig _Cover_), launch empties, and 4x 533mm torpedo tubes."""
    # VLS Tube positions: 2 forward VPT (6 Tomahawks each) + 4 midships VPM (7 Tomahawks each) = 40 Tomahawks
    vls_specs = [
        ("VPT_Cover_1", "VLS_Tube_1",  52.2, HULL_Z + R_MAX * 0.965, 1.18),
        ("VPT_Cover_2", "VLS_Tube_2",  48.0, HULL_Z + R_MAX * 0.965, 1.18),
        ("VPM_Cover_1", "VLS_Tube_3",  -9.0, HULL_Z + R_MAX * 0.965 + 0.68, 1.24),
        ("VPM_Cover_2", "VLS_Tube_4", -12.8, HULL_Z + R_MAX * 0.965 + 0.68, 1.24),
        ("VPM_Cover_3", "VLS_Tube_5", -16.6, HULL_Z + R_MAX * 0.965 + 0.68, 1.24),
        ("VPM_Cover_4", "VLS_Tube_6", -20.4, HULL_Z + R_MAX * 0.965 + 0.68, 1.24),
    ]

    for cover_name, tube_name, ty, tz, rad in vls_specs:
        # 1. Recessed circular tube coaming collar on deck
        bm_c = bmesh.new()
        bmesh.ops.create_cone(
            bm_c, cap_ends=True, cap_tris=False, segments=28,
            radius1=rad * 1.12, radius2=rad * 1.06, depth=0.32,
            matrix=Matrix.Translation((0.0, ty, tz - 0.04)),
        )
        mc = bpy.data.meshes.new(tube_name + "_Collar_Mesh")
        bm_c.to_mesh(mc)
        bm_c.free()
        mc.materials.append(mat_dark)
        oc = bpy.data.objects.new(tube_name + "_Collar", mc)
        set_smooth(oc)
        link_obj(oc, parent)

        # 2. Hinged circular payload hatch cover (origin at aft hinge edge so ModelRig local-X rotation swings it open!)
        bm_h = bmesh.new()
        bmesh.ops.create_cone(
            bm_h, cap_ends=True, cap_tris=False, segments=28,
            radius1=rad, radius2=rad * 0.96, depth=0.18,
            matrix=Matrix.Translation((0.0, rad, 0.09)),
        )
        # Pale metallic inner face (matches Ref Image 1!)
        bmesh.ops.create_cone(
            bm_h, cap_ends=True, cap_tris=False, segments=24,
            radius1=rad * 0.86, radius2=rad * 0.86, depth=0.04,
            matrix=Matrix.Translation((0.0, rad, 0.01)),
        )
        mh = bpy.data.meshes.new(cover_name + "_Mesh")
        bm_h.to_mesh(mh)
        bm_h.free()
        mh.materials.append(mat_hull)
        mh.materials.append(mat_hatch_in)
        for p in mh.polygons:
            if p.normal.z < -0.5:
                p.material_index = 1
        oh = bpy.data.objects.new(cover_name, mh)
        oh.location = (0.0, ty - rad, tz + 0.12)
        set_smooth(oh)
        link_obj(oh, parent)

        # 3. VLS vertical launch empty inside tube
        emp = bpy.data.objects.new(tube_name, None)
        emp.location = (0.0, ty, tz - 0.25)
        link_obj(emp, parent)

    # 4 x 533 mm (21") Forward Torpedo Tube shutters & launch empties (2 port, 2 starboard, angled 7 deg outboard)
    torp_specs = [
        ("Torp_Tube_1", -3.95, 52.8, HULL_Z - 0.35,  math.radians(7.0)),
        ("Torp_Tube_2",  3.95, 52.8, HULL_Z - 0.35, -math.radians(7.0)),
        ("Torp_Tube_3", -3.65, 50.2, HULL_Z - 1.65,  math.radians(7.0)),
        ("Torp_Tube_4",  3.65, 50.2, HULL_Z - 1.65, -math.radians(7.0)),
    ]
    bm_sh = bmesh.new()
    for tname, tx, ty, tz, yaw in torp_specs:
        # Flush dark shutter outline on bow flank
        res = bmesh.ops.create_cube(bm_sh, size=1.0)
        for v in res["verts"]:
            v.co = Vector((tx + math.copysign(0.28, tx) + v.co.x * 0.22, ty + v.co.y * 2.1, tz + v.co.z * 0.72))
        emp = bpy.data.objects.new(tname, None)
        emp.location = (tx + math.copysign(0.55, tx), ty, tz)
        emp.rotation_euler = (0.0, 0.0, yaw)
        link_obj(emp, parent)

    m_sh = bpy.data.meshes.new("Torpedo_Shutters_Mesh")
    bm_sh.to_mesh(m_sh)
    bm_sh.free()
    m_sh.materials.append(mat_dark)
    o_sh = bpy.data.objects.new("Torpedo_Shutters", m_sh)
    link_obj(o_sh, parent)


def build_far_lod(mat_hull, parent):
    """Low-poly SSN774_Far mesh for distant RTS rendering."""
    bm = bmesh.new()
    ys = [-70.0, -56.0, -36.0, 0.0, 55.5, 66.0, 70.0]
    n_seg = 12
    rings = []
    for y in ys:
        r = max(hull_radius(y), 0.5)
        rings.append([bm.verts.new((r * math.sin(2 * math.pi * i / n_seg), y, HULL_Z + r * math.cos(2 * math.pi * i / n_seg))) for i in range(n_seg)])
    for ri in range(len(rings) - 1):
        for i in range(n_seg):
            ni = (i + 1) % n_seg
            bm.faces.new((rings[ri][i], rings[ri][ni], rings[ri + 1][ni], rings[ri + 1][i]))
    # Simple sail box
    res = bmesh.ops.create_cube(bm, size=1.0)
    for v in res["verts"]:
        v.co = Vector((v.co.x * 2.8, 30.0 + v.co.y * 10.5, 5.0 + v.co.z * 7.2))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mf = bpy.data.meshes.new("SSN774_Far_Mesh")
    bm.to_mesh(mf)
    bm.free()
    mf.materials.append(mat_hull)
    of = bpy.data.objects.new("SSN774_Far", mf)
    set_smooth(of)
    link_obj(of, parent)


# ================================================================ Preview Renderer
def render_previews():
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 720
    scene.render.film_transparent = False

    # Bright maritime sky studio backdrop
    world = bpy.data.worlds.new("SSN_Studio")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.18, 0.34, 0.56, 1.0)
    bg.inputs["Strength"].default_value = 1.2

    # Key + Rim + Fill lights
    def add_sun(name, energy, rot, col=(1.0, 0.98, 0.95)):
        ld = bpy.data.lights.new(name, "SUN")
        ld.energy = energy
        ld.color = col
        lo = bpy.data.objects.new(name, ld)
        lo.rotation_euler = rot
        bpy.context.collection.objects.link(lo)

    add_sun("KeySun", 3.6, (math.radians(48), math.radians(15), math.radians(-38)))
    add_sun("FillSun", 1.4, (math.radians(65), math.radians(-20), math.radians(135)), (0.72, 0.86, 1.0))

    cam_d = bpy.data.cameras.new("PreviewCam")
    cam_d.lens = 45.0
    cam_o = bpy.data.objects.new("PreviewCam", cam_d)
    bpy.context.collection.objects.link(cam_o)
    scene.camera = cam_o

    def shoot(filename, pos, target):
        cam_o.location = pos
        direction = Vector(target) - Vector(pos)
        cam_o.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(ARTIFACT_DIR, filename)
        bpy.ops.render.render(write_still=True)

    # Shot 1: Starboard bow 3/4 with VPT/VPM hatches open upward (matching Ref Image 1!)
    covers = [o for o in bpy.data.objects if "_Cover_" in o.name]
    for c in covers:
        c.rotation_euler = (math.radians(105.0), 0.0, 0.0)
    shoot("ssn774_quarter.png", (86.0, 92.0, 32.0), (0.0, 0.0, -1.5))

    # Shot 2: Close-up of sail, retractable masts, forward VPT hatches & bow planes
    shoot("ssn774_sail_vpt.png", (24.0, 56.0, 14.0), (0.0, 38.0, 1.5))

    # Shot 3: Stern 3/4 showing VPM 4-tube module, cruciform stern, towed array pod & pump-jet
    shoot("ssn774_stern_vpm.png", (38.0, -76.0, 18.0), (0.0, -34.0, -1.5))

    # Close hatches back to flush for glTF export
    for c in covers:
        c.rotation_euler = (0.0, 0.0, 0.0)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    p_alb, p_nrm, p_orm = generate_textures()

    mat_hull = make_textured_mat("SSN774_Anechoic", p_alb, p_nrm, p_orm)
    mat_dark = make_solid_mat("SSN774_DarkSteel", (0.04, 0.045, 0.052, 1.0), rough=0.55, metal=0.45)
    mat_metal = make_solid_mat("SSN774_Gunmetal", (0.22, 0.24, 0.27, 1.0), rough=0.32, metal=0.82)
    mat_optics = make_solid_mat("SSN774_Optics", (0.12, 0.16, 0.22, 1.0), rough=0.14, metal=0.90)
    mat_hatch_in = make_solid_mat("SSN774_HatchInterior", (0.72, 0.74, 0.76, 1.0), rough=0.38, metal=0.55)
    mat_white = make_solid_mat("SSN774_WhiteMark", (0.85, 0.87, 0.88, 1.0), rough=0.50, metal=0.05)

    root = bpy.data.objects.new("SSN774_Root", None)
    link_obj(root)

    build_hull(mat_hull, mat_dark, root)
    build_sail_and_masts(mat_hull, mat_metal, mat_optics, mat_white, root)
    build_sonar_and_hydroplanes(mat_hull, mat_dark, root)
    build_pumpjet(mat_hull, mat_metal, root)
    build_vls_and_torpedo_tubes(mat_hull, mat_hatch_in, mat_dark, root)
    build_far_lod(mat_hull, root)

    render_previews()

    # Select only submarine hierarchy for clean glTF export
    bpy.ops.object.select_all(action="DESELECT")
    for obj in bpy.data.objects:
        if obj.type in ("MESH", "EMPTY"):
            obj.select_set(True)

    out_gltf = os.path.join(SSN_DIR, "ssn774.gltf")
    bpy.ops.export_scene.gltf(
        filepath=out_gltf,
        export_format="GLTF_SEPARATE",
        export_yup=True,
        use_selection=True,
        export_materials="EXPORT",
        export_texcoords=True,
        export_normals=True,
        export_image_format="AUTO",
        export_texture_dir="textures",
    )
    print(f"Exported Virginia-class Block V SSN-774 to {out_gltf}")


if __name__ == "__main__":
    main()
