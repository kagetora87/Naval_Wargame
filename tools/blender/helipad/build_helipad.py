"""Build Standalone AAA Military Concrete Helipad (helipad_concrete.gltf) — Pass 2 AAA:
- 28m x 28m chamfered concrete pad (Z=+0.28m) with 31.6m beveled apron ramp & deep -1.60m terrain skirt
  so it sits flush on uneven island terrain without floating edges (sized for MH-60R & MV-22B Osprey!)
- Upgraded 1024x1024 weathered concrete PBR map (albedo, normal, ORM): directional broom-finish micro-grain,
  per-slab tonal/roughness breakup, bitumen expansion joints, smooth radial rotor-wash exhaust smudge + twin
  tire-scuff tracks (zero leopard-spot noise!), crisp NATO yellow TLOF circle, bold white 'H' with high-contrast
  black border, and yellow 0.65m stencil rings around each 0.26m recessed steel tie-down cup!
- 8 realistic semi-flush cast-aluminum perimeter edge light housings (0.26m dia x 4.5cm tall, anchor bolts,
  Pad_Light_1..8 Empties + recessed green NATO optical lenses)
- 4 realistic 0.26m recessed steel tie-down cups with forged pins & D-rings
- 4 flush slotted cast-iron drainage trench grates (actual slotted grating bars over recessed trench)
- Flanged galvanized 6.2m windsock mast on chamfered bolted plinth with electrical conduit, swivel throat hoop,
  4 bridle cords, smooth 24-segment drooping striped orange/white fabric cone & Windsock_Rot (0-1 yaw)
- Grounded wheeled flight-line twin-cylinder fire-extinguisher cart (open welded tubular steel frame, front
  support skid legs resting cleanly on deck_z, smooth 24-segment glossy red cylinders, brass valves, pressure
  gauges, connected black discharge hose + horn, pneumatic tires) inside an OPEN-FRONT U-frame of bolted
  yellow/black safety bollards + framed flight-line Fire Point sign & grounding reel!
- Landing_Spot Empty at (0, 0, 0.28) + full destructibility!
"""
import os
import sys
import math
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

REPO_ROOT = r"D:\Naval Wargame"
OUT_DIR = os.path.join(REPO_ROOT, "assets", "buildings", "helipad")
TEX_DIR = os.path.join(OUT_DIR, "textures")
ARTIFACT_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"


def _fbm(h, w, freqs=(4, 12, 32, 96), weights=(0.40, 0.28, 0.20, 0.12), seed=701):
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
        c00 = grid[iy, ix]
        c10 = grid[iy, ix1]
        c01 = grid[iy1, ix]
        c11 = grid[iy1, ix1]
        out += ((c00 * (1 - sx) + c10 * sx) * (1 - sy) + (c01 * (1 - sx) + c11 * sx) * sy) * wt
    return np.clip(out, 0.0, 1.0)


def _save_png(path, arr_rgb):
    h, w, ch = arr_rgb.shape
    img = bpy.data.images.new(os.path.basename(path), width=w, height=h, alpha=(ch == 4))
    rgba = np.ones((h, w, 4), dtype=np.float32)
    rgba[:, :, :ch] = np.clip(arr_rgb, 0.0, 1.0)
    img.pixels.foreach_set(rgba.ravel())
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()
    bpy.data.images.remove(img)


def _height_to_normal(height, strength=2.6):
    dx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * strength
    dy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * strength
    nx = -dx
    ny = -dy
    nz = np.ones_like(height)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    return np.stack([nx * inv * 0.5 + 0.5, ny * inv * 0.5 + 0.5, nz * inv * 0.5 + 0.5], axis=-1)


def generate_helipad_textures(force=True):
    """Generate crisp 1024x1024 weathered military concrete helipad PBR maps + 512x512 scorched rubble map."""
    os.makedirs(TEX_DIR, exist_ok=True)
    p_alb = os.path.join(TEX_DIR, "helipad_deck_albedo.png")
    p_nrm = os.path.join(TEX_DIR, "helipad_deck_normal.png")
    p_orm = os.path.join(TEX_DIR, "helipad_deck_orm.png")

    if force or not (os.path.exists(p_alb) and os.path.exists(p_nrm) and os.path.exists(p_orm)):
        sz = 1024
        coords = np.linspace(-15.8, 15.8, sz, dtype=np.float32)
        xx, yy = np.meshgrid(coords, coords)
        rr = np.sqrt(xx * xx + yy * yy)

        n1 = _fbm(sz, sz, (6, 18, 54, 140), (0.36, 0.28, 0.22, 0.14), seed=701)
        n2 = _fbm(sz, sz, (24, 72, 196), (0.42, 0.34, 0.24), seed=751)
        # Fine directional broom-finish micro-grain (stretched along X)
        rng_b = np.random.default_rng(777)
        broom = rng_b.normal(0.0, 0.035, (sz, sz // 4)).astype(np.float32)
        broom = np.repeat(broom, 4, axis=1)[:, :sz]
        # Fine paint-edge micro-chipping (high-frequency, no giant blotches!)
        n_chip = _fbm(sz, sz, (48, 128, 256), (0.45, 0.35, 0.20), seed=799)

        # 1. Poured concrete slabs (4.0m x 4.0m bitumen expansion joint grid)
        sx = (np.abs(((xx + 2.0) % 4.0) - 2.0) > 1.968).astype(np.float32)
        sy = (np.abs(((yy + 2.0) % 4.0) - 2.0) > 1.968).astype(np.float32)
        seam = np.maximum(sx, sy) * ((np.abs(xx) < 14.0) & (np.abs(yy) < 14.0)).astype(np.float32)

        # Pronounced realistic per-bay concrete pour tonal & roughness variation
        ix = np.floor((xx + 16.0) / 4.0).astype(np.int32)
        iy = np.floor((yy + 16.0) / 4.0).astype(np.int32)
        slab_hash = np.sin(ix * 12.9898 + iy * 78.233) * 43758.5453
        slab_var = (slab_hash - np.floor(slab_hash) - 0.5) * 0.085
        slab_rough = (np.sin(ix * 39.346 + iy * 11.135) * 43758.5453)
        slab_rough = (slab_rough - np.floor(slab_rough) - 0.5) * 0.10

        # Smooth directional radial rotor-wash exhaust smudge + twin parallel tire-scuff tracks (NO leopard spots!)
        soot = np.exp(-(rr * rr) / (2.0 * 6.2 * 6.2)) * (0.14 + 0.04 * n1)
        # Twin helicopter landing-gear tire scuff tracks at X = +/-1.75m, Y in -4.8..+4.8m
        t_left = np.exp(-((xx + 1.75) ** 2) / (2.0 * 0.38 ** 2)) * np.exp(-(yy ** 2) / (2.0 * 3.8 ** 2))
        t_right = np.exp(-((xx - 1.75) ** 2) / (2.0 * 0.38 ** 2)) * np.exp(-(yy ** 2) / (2.0 * 3.8 ** 2))
        tire_scuff = np.clip((t_left + t_right) * (0.55 + 0.45 * n2), 0.0, 1.0) * 0.14
        apron_dark = np.clip((np.maximum(np.abs(xx), np.abs(yy)) - 13.8) * 0.5, 0.0, 1.0) * 0.08

        base_v = 0.56 + slab_var + (n1 - 0.5) * 0.09 + (n2 - 0.5) * 0.05 + broom - soot - tire_scuff - apron_dark - seam * 0.30
        base_v = np.clip(base_v, 0.14, 0.78)
        r = base_v * 1.00
        g = base_v * 0.99
        b = base_v * 0.96

        # 2. Crisp Painted NATO Markings (broken cleanly at expansion seams, subtle realistic micro-wear)
        paint_wear = np.clip((n_chip - 0.16) * 4.5, 0.78, 1.0)

        # (a) Outer yellow octagonal boundary safety line (12.6m..12.96m)
        cham_d = (np.abs(xx) + np.abs(yy)) / math.sqrt(2.0)
        oct_dist = np.maximum(np.maximum(np.abs(xx), np.abs(yy)), cham_d * 0.855)
        outer_border = ((oct_dist >= 12.58) & (oct_dist <= 12.94)).astype(np.float32)

        # (b) Bold NATO Yellow Touchdown / TLOF Circle (radius 9.55m..10.35m, 0.80m wide)
        yellow_circle = ((rr >= 9.55) & (rr <= 10.35)).astype(np.float32)

        # (c) 4 yellow 0.65m RTS-readable stencil rings around the 4 corner tie-down cups at (+/-8.6, +/-8.6)!
        td_rings = np.zeros_like(rr)
        for tx, ty in [(-8.6, -8.6), (8.6, -8.6), (8.6, 8.6), (-8.6, 8.6)]:
            dr = np.sqrt((xx - tx) ** 2 + (yy - ty) ** 2)
            td_rings = np.maximum(td_rings, ((dr >= 0.24) & (dr <= 0.42)).astype(np.float32))

        # (d) SE corner equipment bay yellow/black keep-clear border (OPEN on pad-facing NW side!)
        eq_box = ((xx >= 10.4) & (xx <= 13.4) & (yy >= -13.0) & (yy <= -9.6)) & ~(
            (xx >= 10.65) & (xx <= 13.15) & (yy >= -12.75) & (yy <= -9.85)
        )
        eq_box = eq_box.astype(np.float32)

        yellow_mask = np.clip(np.maximum.reduce([outer_border, yellow_circle, td_rings, eq_box]) * paint_wear * (1.0 - seam * 0.92), 0.0, 1.0)

        # (e) Bold Stenciled White 'H' (9.4m tall, 6.2m wide, 1.25m thick bars) + CRISP 20cm dark black contrast border!
        h_left = (np.abs(xx + 2.45) <= 0.62) & (np.abs(yy) <= 4.70)
        h_right = (np.abs(xx - 2.45) <= 0.62) & (np.abs(yy) <= 4.70)
        h_mid = (np.abs(xx) <= 2.45) & (np.abs(yy) <= 0.65)
        h_mask = (h_left | h_right | h_mid).astype(np.float32)

        ho_left = (np.abs(xx + 2.45) <= 0.84) & (np.abs(yy) <= 4.92)
        ho_right = (np.abs(xx - 2.45) <= 0.84) & (np.abs(yy) <= 4.92)
        ho_mid = (np.abs(xx) <= 2.45) & (np.abs(yy) <= 0.87)
        h_outline = np.clip(((ho_left | ho_right | ho_mid).astype(np.float32) - h_mask), 0.0, 1.0) * paint_wear * (1.0 - seam * 0.92)
        white_mask = np.clip(h_mask * paint_wear * (1.0 - seam * 0.92), 0.0, 1.0)

        # Blend painted markings onto concrete (crisp high-contrast black border + traffic paint!)
        wear_tint = 1.0 - soot * 0.40 - tire_scuff * 0.45
        # Dark charcoal/black contrast border around H (#181A1C)
        r = r * (1.0 - h_outline * 0.88) + 0.10 * h_outline * 0.88
        g = g * (1.0 - h_outline * 0.88) + 0.105 * h_outline * 0.88
        b = b * (1.0 - h_outline * 0.88) + 0.11 * h_outline * 0.88
        # NATO Traffic Yellow (#DBA216)
        r = r * (1.0 - yellow_mask) + (0.86 * wear_tint) * yellow_mask
        g = g * (1.0 - yellow_mask) + (0.63 * wear_tint) * yellow_mask
        b = b * (1.0 - yellow_mask) + (0.08 * wear_tint) * yellow_mask
        # Crisp Traffic White 'H' (#EAECE9)
        r = r * (1.0 - white_mask) + (0.90 * wear_tint) * white_mask
        g = g * (1.0 - white_mask) + (0.90 * wear_tint) * white_mask
        b = b * (1.0 - white_mask) + (0.88 * wear_tint) * white_mask

        alb = np.stack([np.clip(r, 0, 1), np.clip(g, 0, 1), np.clip(b, 0, 1)], axis=-1)
        h_map = n2 * 0.42 + broom * 1.4 - seam * 0.90 + (white_mask + yellow_mask) * 0.05
        rough = np.clip(0.84 + slab_rough + (n1 - 0.5) * 0.12 - (white_mask + yellow_mask) * 0.20 - seam * 0.35, 0.36, 0.97)
        metal = np.zeros_like(rough)
        ao = np.clip(0.92 - seam * 0.48 - soot * 0.15, 0.40, 1.0)
        nrm = _height_to_normal(h_map, 3.0)
        orm = np.stack([ao, rough, metal], axis=-1)

        _save_png(p_alb, alb)
        _save_png(p_nrm, nrm)
        _save_png(p_orm, orm)

    pr_alb = os.path.join(TEX_DIR, "rubble_scorched_albedo.png")
    pr_nrm = os.path.join(TEX_DIR, "rubble_scorched_normal.png")
    pr_orm = os.path.join(TEX_DIR, "rubble_scorched_orm.png")
    if force or not os.path.exists(pr_alb):
        sz = 512
        n1 = _fbm(sz, sz, (4, 12, 36, 96), (0.35, 0.30, 0.20, 0.15), seed=710)
        n2 = _fbm(sz, sz, (16, 48, 128), (0.40, 0.35, 0.25), seed=711)
        v = 0.18 + n1 * 0.12 + (n2 - 0.5) * 0.08
        alb = np.stack([v * 1.05, v * 0.96, v * 0.88], axis=-1)
        nrm = _height_to_normal(n1 * 0.5 + n2 * 0.5, 4.0)
        orm = np.stack([np.clip(0.75 + (n1 - 0.5) * 0.3, 0.4, 1.0),
                        np.clip(0.92 + (n2 - 0.5) * 0.1, 0.8, 1.0),
                        np.zeros_like(n1)], axis=-1)
        _save_png(pr_alb, alb)
        _save_png(pr_nrm, nrm)
        _save_png(pr_orm, orm)

    return {"deck": (p_alb, p_nrm, p_orm), "rubble": (pr_alb, pr_nrm, pr_orm)}


def _make_pbr_mat(name, tex_tuple=None, base_color=(0.5, 0.5, 0.5, 1.0), metallic=0.0, roughness=0.5,
                  emission_color=None, emission_strength=0.0):
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    if tex_tuple is not None:
        p_alb, p_nrm, p_orm = tex_tuple
        tc = nt.nodes.new("ShaderNodeTexCoord")

        t_alb = nt.nodes.new("ShaderNodeTexImage")
        t_alb.image = bpy.data.images.load(p_alb, check_existing=True)
        nt.links.new(tc.outputs["UV"], t_alb.inputs["Vector"])
        nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])

        t_nrm = nt.nodes.new("ShaderNodeTexImage")
        t_nrm.image = bpy.data.images.load(p_nrm, check_existing=True)
        t_nrm.image.colorspace_settings.name = 'Non-Color'
        nt.links.new(tc.outputs["UV"], t_nrm.inputs["Vector"])
        nmap = nt.nodes.new("ShaderNodeNormalMap")
        nmap.inputs["Strength"].default_value = 0.85
        nt.links.new(t_nrm.outputs["Color"], nmap.inputs["Color"])
        nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])

        t_orm = nt.nodes.new("ShaderNodeTexImage")
        t_orm.image = bpy.data.images.load(p_orm, check_existing=True)
        t_orm.image.colorspace_settings.name = 'Non-Color'
        nt.links.new(tc.outputs["UV"], t_orm.inputs["Vector"])
        sep = nt.nodes.new("ShaderNodeSeparateColor")
        nt.links.new(t_orm.outputs["Color"], sep.inputs["Color"])
        nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
        nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])
    else:
        bsdf.inputs["Base Color"].default_value = base_color
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness

    if emission_color is not None and emission_strength > 0:
        bsdf.inputs["Emission Color"].default_value = emission_color
        bsdf.inputs["Emission Strength"].default_value = emission_strength
    return mat


def create_empty(name, location=(0, 0, 0), parent=None, size=0.8):
    obj = bpy.data.objects.new(name, None)
    obj.empty_display_type = 'PLAIN_AXES'
    obj.empty_display_size = size
    obj.location = location
    bpy.context.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


def add_box(bm, center, size, mat_idx=0, rot_euler=(0, 0, 0)):
    sx, sy, sz = size
    mat = (Matrix.Translation(center)
           @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
           @ Matrix.Diagonal((sx, sy, sz, 1.0)))
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=mat)
    verts = set(res["verts"])
    for f in bm.faces:
        if all(v in verts for v in f.verts):
            f.material_index = mat_idx


def add_cylinder(bm, center, radius_bot, radius_top, height, segments=20, mat_idx=0, rot_euler=(0, 0, 0), cap_ends=True):
    mat = Matrix.Translation(center) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4()
    res = bmesh.ops.create_cone(
        bm, cap_ends=cap_ends, cap_tris=False, segments=segments,
        radius1=radius_bot, radius2=radius_top, depth=height, matrix=mat
    )
    verts = set(res["verts"])
    for f in bm.faces:
        if all(v in verts for v in f.verts):
            f.material_index = mat_idx


def add_tube(bm, p0, p1, radius, segments=10, mat_idx=0):
    """Add a smooth cylindrical tubular steel strut between p0 and p1."""
    v0, v1 = Vector(p0), Vector(p1)
    d = v1 - v0
    ln = d.length
    if ln < 1e-4:
        return
    mid = (v0 + v1) * 0.5
    q = Vector((0, 0, 1)).rotation_difference(d.normalized())
    mat = Matrix.Translation(mid) @ q.to_matrix().to_4x4()
    res = bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segments,
        radius1=radius, radius2=radius, depth=ln, matrix=mat
    )
    verts = set(res["verts"])
    for f in bm.faces:
        if all(v in verts for v in f.verts):
            f.material_index = mat_idx


def _finalize_obj(name, bm, mats, parent=None, planar_pad_uv=False, uv_scale=0.25, smooth_angle_deg=42.0):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    uv_layer = bm.loops.layers.uv.verify()
    for f in bm.faces:
        if planar_pad_uv and f.material_index == 0:
            for loop in f.loops:
                co = loop.vert.co
                loop[uv_layer].uv = ((co.x + 15.8) / 31.6, (co.y + 15.8) / 31.6)
        else:
            n = f.normal
            ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
            for loop in f.loops:
                co = loop.vert.co
                if az >= ax and az >= ay:
                    loop[uv_layer].uv = (co.x * uv_scale, co.y * uv_scale)
                elif ax >= ay:
                    loop[uv_layer].uv = (co.y * uv_scale, co.z * uv_scale)
                else:
                    loop[uv_layer].uv = (co.x * uv_scale, co.z * uv_scale)

    thresh = math.radians(smooth_angle_deg)
    sharp_edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > thresh]
    if sharp_edges:
        bmesh.ops.split_edges(bm, edges=sharp_edges)

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    for p in mesh.polygons:
        p.use_smooth = True
    for m in mats:
        mesh.materials.append(m)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


def _chamfered_oct_ring(half_w, chamfer, z):
    c = half_w - chamfer
    return [
        (-c, -half_w, z), (c, -half_w, z),
        (half_w, -c, z), (half_w, c, z),
        (c, half_w, z), (-c, half_w, z),
        (-half_w, c, z), (-half_w, -c, z),
    ]


def _add_chamfered_pad(bm, deck_z=0.28, skirt_z=-1.60, mat_idx=0):
    """Build 28m x 28m chamfered concrete pad + 31.6m beveled apron ramp + deep -1.60m terrain skirt."""
    r_top = [bm.verts.new(p) for p in _chamfered_oct_ring(14.0, 2.4, deck_z)]
    r_mid = [bm.verts.new(p) for p in _chamfered_oct_ring(15.8, 3.0, 0.0)]
    r_bot = [bm.verts.new(p) for p in _chamfered_oct_ring(15.8, 3.0, skirt_z)]

    v_ctr = bm.verts.new((0.0, 0.0, deck_z))
    for i in range(8):
        j = (i + 1) % 8
        bm.faces.new((v_ctr, r_top[i], r_top[j])).material_index = mat_idx
        bm.faces.new((r_top[i], r_mid[i], r_mid[j], r_top[j])).material_index = mat_idx
        bm.faces.new((r_mid[i], r_bot[i], r_bot[j], r_mid[j])).material_index = mat_idx


def _add_perimeter_light(bm, x, y, deck_z, dark_idx, galv_idx, yellow_idx, green_glow_idx):
    """Build a realistic low-profile semi-flush airfield edge light (0.28m dia x 4.5cm tall, 4 bolts, green lens)."""
    # Yellow caution rim ring + semi-flush beveled steel housing
    add_cylinder(bm, (x, y, deck_z + 0.012), 0.16, 0.14, 0.024, segments=16, mat_idx=yellow_idx)
    add_cylinder(bm, (x, y, deck_z + 0.028), 0.13, 0.10, 0.024, segments=16, mat_idx=dark_idx)
    # 4 perimeter hex anchor bolts
    for a_deg in (45, 135, 225, 315):
        a = math.radians(a_deg)
        add_cylinder(bm, (x + math.cos(a) * 0.11, y + math.sin(a) * 0.11, deck_z + 0.032),
                     0.012, 0.012, 0.014, segments=6, mat_idx=galv_idx)
    # Recessed optical green NATO TLOF lens prism
    add_cylinder(bm, (x, y, deck_z + 0.044), 0.062, 0.048, 0.028, segments=14, mat_idx=green_glow_idx)


def _add_tiedown_well(bm, x, y, deck_z, dark_idx, galv_idx):
    """Build a realistic 0.26m flush recessed steel tie-down cup with forged mooring pin & D-ring."""
    add_cylinder(bm, (x, y, deck_z + 0.008), 0.135, 0.135, 0.016, segments=16, mat_idx=dark_idx)
    add_cylinder(bm, (x, y, deck_z + 0.014), 0.095, 0.095, 0.010, segments=16, mat_idx=galv_idx)
    # Forged mooring pin crossbar + D-ring
    add_cylinder(bm, (x, y, deck_z + 0.026), 0.014, 0.014, 0.14, segments=8, mat_idx=dark_idx, rot_euler=(0, math.pi * 0.5, 0))
    add_box(bm, (x, y + 0.03, deck_z + 0.024), (0.065, 0.055, 0.016), mat_idx=galv_idx)


def _add_slotted_drain(bm, cx, cy, deck_z, length_x, length_y, dark_idx, galv_idx):
    """Build a flush recessed concrete-framed trench drain with individual slotted cast-iron grating bars!"""
    # Outer dark trench bed flush with deck
    add_box(bm, (cx, cy, deck_z + 0.004), (length_x, length_y, 0.008), mat_idx=dark_idx)
    # Outer steel curb frame (4 thin strips)
    add_box(bm, (cx, cy - length_y * 0.5 + 0.03, deck_z + 0.010), (length_x, 0.05, 0.014), mat_idx=galv_idx)
    add_box(bm, (cx, cy + length_y * 0.5 - 0.03, deck_z + 0.010), (length_x, 0.05, 0.014), mat_idx=galv_idx)
    add_box(bm, (cx - length_x * 0.5 + 0.03, cy, deck_z + 0.010), (0.05, length_y, 0.014), mat_idx=galv_idx)
    add_box(bm, (cx + length_x * 0.5 - 0.03, cy, deck_z + 0.010), (0.05, length_y, 0.014), mat_idx=galv_idx)
    # Slotted grating ribs
    if length_x > length_y:
        for k in range(11):
            rx = cx - length_x * 0.44 + k * (length_x * 0.88 / 10.0)
            add_box(bm, (rx, cy, deck_z + 0.011), (0.06, length_y - 0.08, 0.012), mat_idx=galv_idx)
    else:
        for k in range(11):
            ry = cy - length_y * 0.44 + k * (length_y * 0.88 / 10.0)
            add_box(bm, (cx, ry, deck_z + 0.011), (length_x - 0.08, 0.06, 0.012), mat_idx=galv_idx)


def _add_bollard(bm, x, y, base_z, yellow_idx, dark_idx, galv_idx):
    """Build a bolted yellow-and-reflective-band flight-line safety pipe bollard."""
    # Square steel anchor flange plate with 4 hex bolts
    add_box(bm, (x, y, base_z + 0.018), (0.34, 0.34, 0.036), mat_idx=dark_idx)
    for bx in (-0.12, 0.12):
        for by in (-0.12, 0.12):
            add_cylinder(bm, (x + bx, y + by, base_z + 0.042), 0.016, 0.016, 0.02, segments=6, mat_idx=galv_idx)
    # Pipe shaft + dark & reflective safety tape bands + domed cap
    add_cylinder(bm, (x, y, base_z + 0.54), 0.095, 0.095, 1.02, segments=16, mat_idx=yellow_idx)
    add_cylinder(bm, (x, y, base_z + 0.82), 0.099, 0.099, 0.16, segments=16, mat_idx=dark_idx)
    add_cylinder(bm, (x, y, base_z + 0.82), 0.101, 0.101, 0.045, segments=16, mat_idx=galv_idx)
    add_cylinder(bm, (x, y, base_z + 1.07), 0.095, 0.055, 0.055, segments=16, mat_idx=yellow_idx)


def _add_fire_cart(bm, cx, cy, base_z, red_idx, yellow_idx, dark_idx, galv_idx, rubber_idx, brass_idx, white_idx):
    """Build a grounded, welded tubular-steel flight-line twin-cylinder AFFF/Halon fire-extinguisher cart."""
    # 1. Welded tubular yellow steel frame chassis (resting cleanly on twin wheels + twin front landing legs at base_z!)
    tray_z = base_z + 0.28
    # Base steel tray plate + perimeter tubular frame rails
    add_box(bm, (cx, cy, tray_z), (0.98, 1.32, 0.045), mat_idx=yellow_idx)
    for sgn in (-1, 1):
        # Longitudinal lower frame tubes
        add_tube(bm, (cx + sgn * 0.49, cy - 0.66, tray_z), (cx + sgn * 0.49, cy + 0.66, tray_z), 0.028, 10, yellow_idx)
        # Vertical upright tubular side posts (open tubular backrest — NO raw thick slab!)
        add_tube(bm, (cx + sgn * 0.47, cy - 0.52, tray_z), (cx + sgn * 0.47, cy - 0.52, base_z + 1.46), 0.028, 10, yellow_idx)
        # Diagonal side gusset struts bracing upright frame to front tray
        add_tube(bm, (cx + sgn * 0.47, cy - 0.52, base_z + 1.05), (cx + sgn * 0.47, cy + 0.25, tray_z + 0.02), 0.022, 8, yellow_idx)
        # Curved tubular push handle extending backward (-Y)
        add_tube(bm, (cx + sgn * 0.47, cy - 0.52, base_z + 1.44), (cx + sgn * 0.47, cy - 0.94, base_z + 1.24), 0.026, 10, yellow_idx)
        # Twin grounded front support legs + rubber foot pads resting FIRMLY at base_z (ZERO floating!)
        add_tube(bm, (cx + sgn * 0.42, cy - 0.52, tray_z), (cx + sgn * 0.42, cy - 0.56, base_z + 0.02), 0.026, 10, dark_idx)
        add_cylinder(bm, (cx + sgn * 0.42, cy - 0.56, base_z + 0.025), 0.055, 0.045, 0.05, segments=12, mat_idx=rubber_idx)
    # Crossbar tubes on open backrest & rubberized push-handle grip
    for hz in (base_z + 0.72, base_z + 1.12, base_z + 1.44):
        add_tube(bm, (cx - 0.47, cy - 0.52, hz), (cx + 0.47, cy - 0.52, hz), 0.024, 10, yellow_idx)
    add_tube(bm, (cx - 0.47, cy - 0.94, base_z + 1.24), (cx + 0.47, cy - 0.94, base_z + 1.24), 0.030, 12, rubber_idx)

    # 2. Solid steel axle + wheel brackets + twin pneumatic rubber tires touching base_z cleanly!
    axle_y = cy + 0.24
    axle_z = base_z + 0.27
    add_cylinder(bm, (cx, axle_y, axle_z), 0.032, 0.032, 1.26, segments=12,
                 mat_idx=dark_idx, rot_euler=(0, math.pi * 0.5, 0))
    for sgn in (-1, 1):
        wx = cx + sgn * 0.59
        # Pneumatic rubber tire (radius 0.27m -> bottom at base_z = 0.00!)
        add_cylinder(bm, (wx, axle_y, axle_z), 0.27, 0.27, 0.13, segments=24,
                     mat_idx=rubber_idx, rot_euler=(0, math.pi * 0.5, 0))
        # Steel wheel rim + hubcap + lug ring
        add_cylinder(bm, (wx, axle_y, axle_z), 0.15, 0.15, 0.145, segments=18,
                     mat_idx=galv_idx, rot_euler=(0, math.pi * 0.5, 0))
        add_cylinder(bm, (wx + sgn * 0.04, axle_y, axle_z), 0.065, 0.055, 0.09, segments=12,
                     mat_idx=dark_idx, rot_euler=(0, math.pi * 0.5, 0))

    # 3. Smooth 24-segment glossy red twin pressurized extinguisher cylinders + brass valves + squeeze triggers + gauges!
    for sx in (-0.24, 0.24):
        tx = cx + sx
        ty = cy - 0.06
        add_cylinder(bm, (tx, ty, tray_z + 0.62), 0.21, 0.21, 1.20, segments=24, mat_idx=red_idx)
        # Smooth multi-step domed shoulder (zero harsh faceting!)
        add_cylinder(bm, (tx, ty, tray_z + 1.27), 0.21, 0.16, 0.10, segments=24, mat_idx=red_idx)
        add_cylinder(bm, (tx, ty, tray_z + 1.35), 0.16, 0.075, 0.08, segments=24, mat_idx=red_idx)
        # Crisp white instruction band around cylinder torso
        add_cylinder(bm, (tx, ty, tray_z + 0.92), 0.213, 0.213, 0.22, segments=24, mat_idx=white_idx)
        # Steel cylinder retention straps
        add_cylinder(bm, (tx, ty, tray_z + 0.52), 0.216, 0.216, 0.055, segments=24, mat_idx=dark_idx)
        add_cylinder(bm, (tx, ty, tray_z + 1.12), 0.216, 0.216, 0.055, segments=24, mat_idx=dark_idx)
        # Brass valve body, pressure gauge dial & squeeze lever handle
        add_cylinder(bm, (tx, ty, tray_z + 1.46), 0.048, 0.048, 0.16, segments=14, mat_idx=brass_idx)
        add_cylinder(bm, (tx, ty + 0.065, tray_z + 1.49), 0.042, 0.042, 0.025, segments=14,
                     mat_idx=white_idx, rot_euler=(math.pi * 0.5, 0, 0))
        add_tube(bm, (tx, ty, tray_z + 1.52), (tx, ty - 0.15, tray_z + 1.57), 0.016, 8, dark_idx)

    # 4. Brass manifold bridge connecting both cylinders -> coiled black hose reel -> discharge hose -> flared cone horn!
    add_tube(bm, (cx - 0.24, cy - 0.06, tray_z + 1.46), (cx + 0.24, cy - 0.06, tray_z + 1.46), 0.020, 10, brass_idx)
    # Flexible black hose dropping from manifold to front hose reel
    add_tube(bm, (cx, cy - 0.06, tray_z + 1.46), (cx, cy + 0.26, tray_z + 1.12), 0.024, 10, rubber_idx)
    add_tube(bm, (cx, cy + 0.26, tray_z + 1.12), (cx, cy + 0.42, tray_z + 0.62), 0.024, 10, rubber_idx)
    # Front hose reel drum + steel side cheeks
    add_cylinder(bm, (cx, cy + 0.42, tray_z + 0.56), 0.23, 0.23, 0.26, segments=20,
                 mat_idx=rubber_idx, rot_euler=(0, math.pi * 0.5, 0))
    for sgn in (-1, 1):
        add_cylinder(bm, (cx + sgn * 0.15, cy + 0.42, tray_z + 0.56), 0.26, 0.26, 0.02, segments=20,
                     mat_idx=dark_idx, rot_euler=(0, math.pi * 0.5, 0))
    # Hose running from reel up to mounted discharge cone horn on side bracket
    add_tube(bm, (cx + 0.14, cy + 0.42, tray_z + 0.64), (cx + 0.44, cy + 0.34, tray_z + 0.72), 0.022, 10, rubber_idx)
    add_cylinder(bm, (cx + 0.44, cy + 0.34, tray_z + 0.90), 0.038, 0.11, 0.38, segments=16,
                 mat_idx=dark_idx, rot_euler=(0.15, 0, 0))


def build_helipad_concrete(parent_loc=(0, 0, 0), windsock_yaw_01=0.08):
    tp = generate_helipad_textures(force=True)
    mnames = [
        "deck", "steel_dark", "steel_galv", "safety_yellow", "fire_red",
        "windsock_orange", "windsock_white", "rubber_black", "brass",
        "pad_light_green", "beacon_red", "rubble"
    ]
    md = {
        "deck": _make_pbr_mat("Mat_Helipad_Deck", tp["deck"]),
        "steel_dark": _make_pbr_mat("Mat_Steel_Dark", base_color=(0.15, 0.16, 0.18, 1.0), metallic=0.76, roughness=0.44),
        "steel_galv": _make_pbr_mat("Mat_Steel_Galv", base_color=(0.60, 0.62, 0.64, 1.0), metallic=0.82, roughness=0.34),
        "safety_yellow": _make_pbr_mat("Mat_Safety_Yellow", base_color=(0.86, 0.62, 0.06, 1.0), metallic=0.22, roughness=0.38),
        "fire_red": _make_pbr_mat("Mat_Fire_Red", base_color=(0.72, 0.07, 0.06, 1.0), metallic=0.28, roughness=0.26),
        "windsock_orange": _make_pbr_mat("Mat_Windsock_Orange", base_color=(0.94, 0.28, 0.04, 1.0), metallic=0.0, roughness=0.80),
        "windsock_white": _make_pbr_mat("Mat_Windsock_White", base_color=(0.90, 0.90, 0.88, 1.0), metallic=0.0, roughness=0.82),
        "rubber_black": _make_pbr_mat("Mat_Rubber_Black", base_color=(0.06, 0.065, 0.07, 1.0), metallic=0.0, roughness=0.74),
        "brass": _make_pbr_mat("Mat_Brass", base_color=(0.78, 0.60, 0.22, 1.0), metallic=0.88, roughness=0.28),
        "pad_light_green": _make_pbr_mat("Mat_PadLight_Green", base_color=(0.12, 0.95, 0.36, 1.0), roughness=0.14,
                                         emission_color=(0.18, 1.0, 0.42, 1.0), emission_strength=6.5),
        "beacon_red": _make_pbr_mat("Mat_Beacon_Red", base_color=(0.95, 0.10, 0.08, 1.0), roughness=0.15,
                                    emission_color=(1.0, 0.12, 0.08, 1.0), emission_strength=7.5),
        "rubble": _make_pbr_mat("Mat_Rubble_Scorched", tp["rubble"]),
    }
    mats = [md[k] for k in mnames]
    IDX = {k: i for i, k in enumerate(mnames)}

    root = create_empty("helipad_concrete_Root", location=parent_loc)
    deck_z = 0.28

    # 1. Foundation_Pad (28m x 28m chamfered pad + 31.6m beveled apron & -1.6m skirt + 8 semi-flush edge lights
    #    + 4 realistic 0.26m recessed tie-down wells + 4 flush slotted drainage trench grates!)
    bm_p = bmesh.new()
    _add_chamfered_pad(bm_p, deck_z=deck_z, skirt_z=-1.60, mat_idx=IDX["deck"])

    light_pts = [
        (-5.5, -13.25), (5.5, -13.25),
        (13.25, -5.5), (13.25, 5.5),
        (5.5, 13.25), (-5.5, 13.25),
        (-13.25, 5.5), (-13.25, -5.5),
    ]
    for i, (lx, ly) in enumerate(light_pts, 1):
        _add_perimeter_light(bm_p, lx, ly, deck_z, IDX["steel_dark"], IDX["steel_galv"],
                             IDX["safety_yellow"], IDX["pad_light_green"])
        create_empty(f"Pad_Light_{i}", location=(lx, ly, deck_z + 0.06), parent=root, size=0.45)

    for tx, ty in [(-8.6, -8.6), (8.6, -8.6), (8.6, 8.6), (-8.6, 8.6)]:
        _add_tiedown_well(bm_p, tx, ty, deck_z, IDX["steel_dark"], IDX["steel_galv"])

    # 4 flush slotted cast-iron drainage trench grates
    _add_slotted_drain(bm_p, 0.0, -13.40, deck_z, 2.2, 0.42, IDX["steel_dark"], IDX["steel_galv"])
    _add_slotted_drain(bm_p, 0.0, 13.40, deck_z, 2.2, 0.42, IDX["steel_dark"], IDX["steel_galv"])
    _add_slotted_drain(bm_p, -13.40, 0.0, deck_z, 0.42, 2.2, IDX["steel_dark"], IDX["steel_galv"])
    _add_slotted_drain(bm_p, 13.40, 0.0, deck_z, 0.42, 2.2, IDX["steel_dark"], IDX["steel_galv"])

    _finalize_obj("Foundation_Pad", bm_p, mats, parent=root, planar_pad_uv=True, uv_scale=0.25)

    # 2. Frag_Windsock_Mast (6.2m flanged galvanized mast on chamfered bolted plinth w/ electrical conduit + Windsock_Rot!)
    wx, wy = -12.1, 11.4
    bm_m = bmesh.new()
    # Chamfered octagonal plinth + bolted steel baseplate + 4 anchor bolts
    add_cylinder(bm_m, (wx, wy, deck_z + 0.14), 0.62, 0.52, 0.28, segments=8, mat_idx=IDX["steel_dark"])
    add_box(bm_m, (wx, wy, deck_z + 0.30), (0.62, 0.62, 0.05), mat_idx=IDX["steel_galv"])
    for bx in (-0.23, 0.23):
        for by in (-0.23, 0.23):
            add_cylinder(bm_m, (wx + bx, wy + by, deck_z + 0.34), 0.022, 0.022, 0.04, segments=6, mat_idx=IDX["steel_dark"])
    # Tapered 6.2m galvanized steel mast
    mast_h = 6.2
    add_cylinder(bm_m, (wx, wy, deck_z + 0.32 + mast_h * 0.5), 0.105, 0.055, mast_h, segments=16, mat_idx=IDX["steel_galv"])
    # Electrical conduit pipe rising from plinth into weatherproof junction box
    add_tube(bm_m, (wx + 0.16, wy, deck_z + 0.28), (wx + 0.16, wy, deck_z + 1.55), 0.022, 8, IDX["steel_dark"])
    add_box(bm_m, (wx + 0.17, wy, deck_z + 1.65), (0.22, 0.32, 0.42), mat_idx=IDX["steel_galv"])
    # Collared red aviation obstruction beacon at mast apex
    add_cylinder(bm_m, (wx, wy, deck_z + 0.32 + mast_h + 0.24), 0.036, 0.036, 0.48, segments=10, mat_idx=IDX["steel_dark"])
    add_cylinder(bm_m, (wx, wy, deck_z + 0.32 + mast_h + 0.48), 0.11, 0.11, 0.06, segments=14, mat_idx=IDX["steel_dark"])
    add_cylinder(bm_m, (wx, wy, deck_z + 0.32 + mast_h + 0.59), 0.095, 0.065, 0.16, segments=16, mat_idx=IDX["beacon_red"])
    # 3 protective bolted bollards on pad-facing side
    for bx, by in [(wx + 1.15, wy - 0.65), (wx + 0.25, wy - 1.15), (wx - 0.85, wy - 0.85)]:
        _add_bollard(bm_m, bx, by, deck_z, IDX["safety_yellow"], IDX["steel_dark"], IDX["steel_galv"])
    _finalize_obj("Frag_Windsock_Mast", bm_m, mats, parent=root, uv_scale=0.35)

    # Windsock_Rot (0-1 yaw control on swivel pivot aligned to Wind.Direction)
    sock_z = deck_z + 0.32 + mast_h - 0.08
    ws_pivot = create_empty("Windsock_Rot", location=(wx, wy, sock_z), parent=root, size=0.8)
    ws_pivot.rotation_euler = (0.0, 0.0, windsock_yaw_01 * 2.0 * math.pi)
    bm_ws = bmesh.new()
    # Swivel collar + open circular steel throat hoop + 4 steel bridle cords!
    add_cylinder(bm_ws, (0.0, 0.0, 0.0), 0.085, 0.085, 0.22, segments=16, mat_idx=IDX["steel_dark"])
    throat_x = 0.54
    for ang_deg in (0, 90, 180, 270):
        a = math.radians(ang_deg)
        add_tube(bm_ws, (0.0, 0.0, 0.0), (throat_x, math.cos(a) * 0.36, math.sin(a) * 0.36), 0.012, 8, IDX["steel_galv"])
    # Circular open steel throat hoop ring
    for k in range(16):
        a0 = (k / 16.0) * 2.0 * math.pi
        a1 = ((k + 1) / 16.0) * 2.0 * math.pi
        add_tube(bm_ws, (throat_x, math.cos(a0) * 0.36, math.sin(a0) * 0.36),
                 (throat_x, math.cos(a1) * 0.36, math.sin(a1) * 0.36), 0.016, 8, IDX["steel_galv"])
    # 5 alternating International Orange & White gently drooping hollow fabric cone segments (24 segments smooth!)
    seg_len = 0.54
    for s in range(5):
        r0 = 0.36 - s * 0.044
        r1 = 0.36 - (s + 1) * 0.044
        x_mid = throat_x + (s + 0.5) * seg_len
        z_droop = -0.075 * (s + 0.5) ** 1.45
        pitch = 0.12 + s * 0.045
        mat_i = IDX["windsock_orange"] if (s % 2 == 0) else IDX["windsock_white"]
        add_cylinder(bm_ws, (x_mid, 0.0, z_droop), r0, r1, seg_len * 1.04, segments=24,
                     mat_idx=mat_i, rot_euler=(0.0, math.pi * 0.5 + pitch, 0.0), cap_ends=False)
    _finalize_obj("Windsock_Fabric_Mesh", bm_ws, mats, parent=ws_pivot, uv_scale=0.5)

    # 3. Frag_Fire_Cart (Grounded wheeled twin-cylinder fire cart + OPEN-FRONT U-frame bollards + framed Fire Point sign!)
    bm_fc = bmesh.new()
    # Position cart cleanly on flat deck at (11.8, -11.3), facing NW toward the helipad with OPEN egress path!
    _add_fire_cart(bm_fc, 11.8, -11.3, deck_z, IDX["fire_red"], IDX["safety_yellow"],
                   IDX["steel_dark"], IDX["steel_galv"], IDX["rubber_black"], IDX["brass"], IDX["windsock_white"])
    # Framed flight-line Fire Point sign + alarm bell + static grounding reel cleanly beside rear corner (NOT blocking wheels!)
    sx, sy = 13.05, -10.05
    add_box(bm_fc, (sx, sy, deck_z + 0.018), (0.30, 0.30, 0.036), mat_idx=IDX["steel_dark"])  # Bolted base flange
    add_cylinder(bm_fc, (sx, sy, deck_z + 0.85), 0.045, 0.045, 1.66, segments=12, mat_idx=IDX["steel_dark"])
    # Framed beveled Fire Point placard (steel outer frame + crisp white border + red center face)
    add_box(bm_fc, (sx, sy, deck_z + 1.56), (0.72, 0.055, 0.48), mat_idx=IDX["steel_dark"])
    add_box(bm_fc, (sx, sy - 0.018, deck_z + 1.56), (0.64, 0.04, 0.40), mat_idx=IDX["windsock_white"])
    add_box(bm_fc, (sx, sy - 0.028, deck_z + 1.56), (0.54, 0.03, 0.30), mat_idx=IDX["fire_red"])
    add_box(bm_fc, (sx, sy - 0.035, deck_z + 1.56), (0.40, 0.02, 0.07), mat_idx=IDX["windsock_white"])
    # Static grounding cable reel (steel cheek plates + wound black grounding cable + crank)
    add_cylinder(bm_fc, (sx, sy - 0.10, deck_z + 0.94), 0.16, 0.16, 0.09, segments=18,
                 mat_idx=IDX["rubber_black"], rot_euler=(math.pi * 0.5, 0, 0))
    for dy_r in (-0.05, -0.15):
        add_cylinder(bm_fc, (sx, sy + dy_r, deck_z + 0.94), 0.19, 0.19, 0.018, segments=18,
                     mat_idx=IDX["safety_yellow"], rot_euler=(math.pi * 0.5, 0, 0))
    # 3 bolted yellow/black safety bollards along outer rear/side edges ONLY — pad-facing NW egress lane is WIDE OPEN!
    for bx, by in [(10.55, -12.65), (11.85, -12.85), (13.05, -12.15)]:
        _add_bollard(bm_fc, bx, by, deck_z, IDX["safety_yellow"], IDX["steel_dark"], IDX["steel_galv"])
    _finalize_obj("Frag_Fire_Cart", bm_fc, mats, parent=root, uv_scale=0.35)

    # 4. Gameplay & Destructibility Hooks
    create_empty("Landing_Spot", location=(0.0, 0.0, deck_z), parent=root, size=2.0)
    create_empty("Fire_Node_1", location=(0.0, 0.0, deck_z + 0.2), parent=root, size=1.0)
    create_empty("Fire_Node_2", location=(11.8, -11.3, deck_z + 0.6), parent=root, size=0.8)

    ruin_empty = create_empty("Ruin_Base", location=(0.0, 0.0, deck_z), parent=root, size=1.0)
    bm_ru = bmesh.new()
    rng = np.random.default_rng(707)
    add_cylinder(bm_ru, (0.0, 0.0, 0.18), 5.2, 2.8, 0.36, segments=14, mat_idx=IDX["rubble"])
    for _ in range(14):
        ox, oy = rng.uniform(-6.0, 6.0), rng.uniform(-6.0, 6.0)
        add_box(bm_ru, (ox, oy, 0.25), (rng.uniform(0.7, 1.9), rng.uniform(0.7, 1.9), rng.uniform(0.25, 0.65)),
                mat_idx=IDX["rubble"], rot_euler=(rng.uniform(-0.3, 0.3), rng.uniform(-0.3, 0.3), rng.uniform(0, 3.14)))
    ruin_obj = _finalize_obj("Ruin_Base_Mesh", bm_ru, mats, parent=ruin_empty, uv_scale=0.20)
    ruin_obj.hide_viewport = True
    ruin_obj.hide_render = True

    return root


def count_tris_under(root):
    total = 0
    for obj in bpy.data.objects:
        p = obj
        while p is not None:
            if p == root:
                if obj.type == 'MESH':
                    total += sum(len(poly.vertices) - 2 for poly in obj.data.polygons)
                break
            p = p.parent
    return total


def export_gltf(root, filepath):
    os.makedirs(os.path.dirname(filepath), exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT')
    for obj in bpy.data.objects:
        p = obj
        while p is not None:
            if p == root:
                obj.select_set(True)
                break
            p = p.parent
    bpy.ops.export_scene.gltf(
        filepath=filepath,
        export_format='GLTF_SEPARATE',
        use_selection=True,
        export_apply=True,
        export_yup=True,
        export_materials='EXPORT',
        export_normals=True,
        export_texcoords=True,
    )
    print(f"[EXPORT] {filepath} ({count_tris_under(root)} tris)")


def setup_studio(samples=52, res=(1280, 800)):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = samples
    scene.cycles.use_denoising = True
    scene.render.resolution_x = res[0]
    scene.render.resolution_y = res[1]
    scene.render.image_settings.file_format = 'PNG'
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.exposure = -2.25

    world = bpy.data.worlds.new("HelipadWorld")
    scene.world = world
    world.use_nodes = True
    nt = world.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputWorld")
    bg = nt.nodes.new("ShaderNodeBackground")
    sky = nt.nodes.new("ShaderNodeTexSky")
    sky.sky_type = 'MULTIPLE_SCATTERING'
    sky.sun_disc = True
    sky.sun_elevation = math.radians(32.0)
    sky.sun_rotation = math.radians(40.0)
    bg.inputs["Strength"].default_value = 0.30
    nt.links.new(sky.outputs["Color"], bg.inputs["Color"])
    nt.links.new(bg.outputs["Background"], out.inputs["Surface"])

    bm_g = bmesh.new()
    add_box(bm_g, (0.0, 0.0, -0.50), (420.0, 420.0, 1.0), mat_idx=0)
    gmat = _make_pbr_mat("Mat_Island_Terrain", base_color=(0.24, 0.28, 0.19, 1.0), roughness=0.94)
    _finalize_obj("Studio_Island_Ground", bm_g, [gmat])


def render_cam(name, loc, target, lens=40.0, out_png=None):
    cam_data = bpy.data.cameras.new(name)
    cam_data.lens = lens
    cam_data.clip_end = 1000.0
    cam_obj = bpy.data.objects.new(name, cam_data)
    bpy.context.collection.objects.link(cam_obj)
    cam_obj.location = Vector(loc)
    direction = Vector(target) - Vector(loc)
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    bpy.context.scene.camera = cam_obj
    if out_png:
        bpy.context.scene.render.filepath = out_png
        bpy.ops.render.render(write_still=True)
        print(f"[RENDER] {out_png}")


if __name__ == "__main__":
    bpy.ops.wm.read_factory_settings(use_empty=True)
    root = build_helipad_concrete(windsock_yaw_01=0.08)
    export_gltf(root, os.path.join(OUT_DIR, "helipad_concrete.gltf"))

    setup_studio(samples=52, res=(1280, 800))
    render_cam("Cam_Overview", loc=(26.0, -30.0, 22.0), target=(0.0, 0.5, 0.5), lens=38.0,
               out_png=os.path.join(ARTIFACT_DIR, "helipad_1_overview.png"))
    render_cam("Cam_Closeup", loc=(15.2, -14.8, 3.2), target=(11.2, -10.8, 0.9), lens=44.0,
               out_png=os.path.join(ARTIFACT_DIR, "helipad_2_closeup.png"))
