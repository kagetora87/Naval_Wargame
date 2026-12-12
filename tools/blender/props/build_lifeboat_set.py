"""
AAA Naval Survival & Liferaft Set Builder (AAA Overhaul Pass)
=============================================================
Builds 4 true-AAA modular survival assets in D:\\Naval Wargame:
  1. SOLAS Enclosed Survival Lifeboat (SB75P)    -> assets/props/lifeboat/lifeboat.gltf
  2. Encapsulated Liferaft Canister (2 Halves)   -> assets/props/liferaft_canister/liferaft_canister.gltf
  3. Inflatable Warship Liferaft (with inflate)  -> assets/props/liferaft_inflated/liferaft_inflated.gltf
  4. Inclined Dual-Canister Liferaft Deck Rack   -> assets/props/liferaft_rack/liferaft_rack.gltf

AAA Upgrades:
  - Surface-projected curved doors, recessed cupola windows, and SOLAS tape on the exact
    analytical hull loft (ZERO floating windows, ZERO clipping slabs!).
  - Rich weathered marine fiberglass gelcoat (vertical salt/rust streaks, micro-grain,
    glossy clearcoat sheen), Hypalon woven fabric PBR, and detailed DDG-51 steel rack PBR.
  - Seamless single-mesh canister half-shells with integrated 360-deg flange, curved smooth
    lashing straps, and detailed Hammar H20 HRU shackle assembly.
  - C2-smooth hexagonal double-entrance liferaft tent dome with inflatable entrance arch tubes,
    flush Hypalon D-ring patches, rectangular fabric water-ballast bags with flood holes,
    and clean inward inflation animation.
  - Contoured curved concave steel cradle saddles, clevis-hinged drop-gate, and realistic
    pelican-hook release assembly on the inclined deck rack.
"""

import bpy
import bmesh
import math
import os
import sys
import numpy as np
from mathutils import Vector, Matrix, Euler

REPO_ROOT = r"D:\Naval Wargame"
ASSETS_PROPS = os.path.join(REPO_ROOT, "assets", "props")
DDG51_TEX_DIR = os.path.join(REPO_ROOT, "assets", "ships", "ddg51", "textures")
RENDER_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"

os.makedirs(RENDER_DIR, exist_ok=True)


# ==============================================================================
#  AAA PROCEDURAL PBR TEXTURES (WEATHERED GELCOAT, HYPALON WEAVE, NAVAL STEEL)
# ==============================================================================

def save_rgba_png(arr_rgba, path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    h, w, _ = arr_rgba.shape
    img = bpy.data.images.new(os.path.basename(path), width=w, height=h, alpha=True)
    img.pixels.foreach_set(arr_rgba[::-1].reshape(-1).astype(np.float32))
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()
    bpy.data.images.remove(img)


def value_noise_2d(h, w, scale, seed):
    rng = np.random.default_rng(seed)
    gh = max(2, int(round(h / scale)))
    gw = max(2, int(round(w / scale)))
    grid = rng.random((gh + 1, gw + 1)).astype(np.float32)
    grid[-1, :] = grid[0, :]
    grid[:, -1] = grid[:, 0]
    y = np.linspace(0, gh, h, endpoint=False)
    x = np.linspace(0, gw, w, endpoint=False)
    yi = np.floor(y).astype(np.int32)
    xi = np.floor(x).astype(np.int32)
    yf = (y - yi)[:, None]
    xf = (x - xi)[None, :]
    u = yf * yf * (3.0 - 2.0 * yf)
    v = xf * xf * (3.0 - 2.0 * xf)
    n00 = grid[yi[:, None], xi[None, :]]
    n10 = grid[yi[:, None] + 1, xi[None, :]]
    n01 = grid[yi[:, None], xi[None, :] + 1]
    n11 = grid[yi[:, None] + 1, xi[None, :] + 1]
    return (n00 * (1 - u) + n10 * u) * (1 - v) + (n01 * (1 - u) + n11 * u) * v


def fbm_2d(h, w, scales, weights, seed_base):
    acc = np.zeros((h, w), dtype=np.float32)
    for idx, (s, wt) in enumerate(zip(scales, weights)):
        acc += wt * value_noise_2d(h, w, s, seed_base + idx * 137)
    return acc / sum(weights)


def height_to_normal(height, strength=0.8):
    gy = np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)
    gx = np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)
    nx = -gx * strength
    ny = -gy * strength
    nz = np.ones_like(height)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    out = np.ones((height.shape[0], height.shape[1], 4), dtype=np.float32)
    out[..., 0] = nx * inv * 0.5 + 0.5
    out[..., 1] = ny * inv * 0.5 + 0.5
    out[..., 2] = nz * inv * 0.5 + 0.5
    return out


def generate_weathered_gelcoat_pbr(tex_dir, prefix, base_rgb, rough_base=0.30, seed_base=5100, vertical_streaks=True):
    """AAA weathered marine fiberglass gelcoat with subtle vertical rain/salt/rust streaks & roughness breakup."""
    os.makedirs(tex_dir, exist_ok=True)
    albedo_path = os.path.join(tex_dir, f"{prefix}_albedo.png")
    orm_path = os.path.join(tex_dir, f"{prefix}_orm.png")
    normal_path = os.path.join(tex_dir, f"{prefix}_normal.png")
    sz = 1024
    broad = fbm_2d(sz, sz, [256, 96, 32], [0.55, 0.30, 0.15], seed_base)
    fine = value_noise_2d(sz, sz, 6, seed_base + 307)

    # Subtle bilinear salt-spray / rain weathering breakup (authentic marine gelcoat, zero woodgrain!)
    if vertical_streaks:
        rng = np.random.default_rng(seed_base + 701)
        col_noise = rng.random((8, 64)).astype(np.float32)
        y_idx = np.linspace(0, 7, sz, endpoint=False)
        x_idx = np.linspace(0, 63, sz, endpoint=False)
        yi, xi = np.floor(y_idx).astype(np.int32), np.floor(x_idx).astype(np.int32)
        yf, xf = (y_idx - yi)[:, None], (x_idx - xi)[None, :]
        yi1, xi1 = (yi + 1) % 8, (xi + 1) % 64
        c00 = col_noise[yi[:, None], xi[None, :]]
        c01 = col_noise[yi[:, None], xi1[None, :]]
        c10 = col_noise[yi1[:, None], xi[None, :]]
        c11 = col_noise[yi1[:, None], xi1[None, :]]
        st = (c00 * (1 - xf) + c01 * xf) * (1 - yf) + (c10 * (1 - xf) + c11 * xf) * yf
        streaks = np.clip((st - 0.56) * 1.8, 0.0, 1.0) * broad
    else:
        streaks = np.zeros((sz, sz), dtype=np.float32)

    alb = np.ones((sz, sz, 4), dtype=np.float32)
    grime_rgb = (0.48, 0.30, 0.16) if base_rgb[0] > 0.7 and base_rgb[2] < 0.3 else (0.64, 0.66, 0.65)
    for c in range(3):
        val = base_rgb[c] + (broad - 0.5) * 0.050 + (fine - 0.5) * 0.012
        val = val * (1.0 - streaks * 0.09) + grime_rgb[c] * (streaks * 0.09)
        alb[..., c] = np.clip(val, 0.03, 0.96)

    orm = np.ones((sz, sz, 4), dtype=np.float32)
    orm[..., 0] = 1.0
    orm[..., 1] = np.clip(rough_base + (broad - 0.5) * 0.12 + streaks * 0.16 + (fine - 0.5) * 0.025, 0.18, 0.68)
    orm[..., 2] = 0.03

    nrm = height_to_normal(fine * 0.5 + broad * 0.5, 0.45)
    save_rgba_png(alb, albedo_path)
    save_rgba_png(orm, orm_path)
    save_rgba_png(nrm, normal_path)
    return albedo_path, orm_path, normal_path


def generate_hypalon_fabric_pbr(tex_dir, prefix, base_rgb, rough_base=0.52, seed_base=5300):
    """AAA heavy-duty marine Hypalon/PU-coated inflatable raft fabric with crisp micro-weave & tension shading."""
    os.makedirs(tex_dir, exist_ok=True)
    albedo_path = os.path.join(tex_dir, f"{prefix}_albedo.png")
    orm_path = os.path.join(tex_dir, f"{prefix}_orm.png")
    normal_path = os.path.join(tex_dir, f"{prefix}_normal.png")
    sz = 512
    broad = fbm_2d(sz, sz, [128, 48, 16], [0.50, 0.32, 0.18], seed_base)
    # Fine woven ripstop grid micro-texture
    yy, xx = np.mgrid[:sz, :sz]
    weave = 0.5 + 0.25 * np.sin(xx * (2.0 * math.pi / 4.0)) * np.sin(yy * (2.0 * math.pi / 4.0))
    ripstop = ((xx % 24 == 0) | (yy % 24 == 0)).astype(np.float32) * 0.15

    alb = np.ones((sz, sz, 4), dtype=np.float32)
    for c in range(3):
        val = base_rgb[c] + (broad - 0.5) * 0.065 + (weave - 0.5) * 0.015 - ripstop * 0.03
        alb[..., c] = np.clip(val, 0.04, 0.96)

    orm = np.ones((sz, sz, 4), dtype=np.float32)
    orm[..., 0] = 1.0
    orm[..., 1] = np.clip(rough_base + (broad - 0.5) * 0.14 + ripstop * 0.10, 0.34, 0.76)
    orm[..., 2] = 0.02

    nrm = height_to_normal(weave * 0.7 + ripstop * 0.8 + broad * 0.2, 0.65)
    save_rgba_png(alb, albedo_path)
    save_rgba_png(orm, orm_path)
    save_rgba_png(nrm, normal_path)
    return albedo_path, orm_path, normal_path


def generate_solas_placard_textures(tex_dir):
    """High-res 512px procedural SOLAS orange launching pictogram & white spec table decals."""
    os.makedirs(tex_dir, exist_ok=True)
    orange_path = os.path.join(tex_dir, "canister_placard_orange.png")
    spec_path = os.path.join(tex_dir, "canister_placard_spec.png")

    h, w = 512, 384
    img = np.ones((h, w, 4), dtype=np.float32)
    img[..., 0], img[..., 1], img[..., 2] = 0.84, 0.28, 0.07
    # Header bar
    img[16:48, 22:w - 22, :3] = [0.95, 0.95, 0.94]
    img[24:40, 60:w - 60, :3] = [0.16, 0.17, 0.20]
    # 3x2 grid of detailed launching sequence cards
    for r in range(3):
        for c in range(2):
            y0, y1 = 68 + r * 140, 194 + r * 140
            x0, x1 = 22 + c * 174, 184 + c * 174
            img[y0:y1, x0:x1, :3] = [0.95, 0.95, 0.93]
            # Step badge in top-left corner of each card
            img[y0 + 6:y0 + 26, x0 + 6:x0 + 26, :3] = [0.84, 0.28, 0.07]
            # Caption lines
            img[y0 + 10:y0 + 16, x0 + 34:x1 - 12, :3] = [0.18, 0.19, 0.22]
            img[y0 + 20:y0 + 24, x0 + 34:x1 - 28, :3] = [0.32, 0.34, 0.38]
            # Stylized ship/canister/water/raft illustration
            img[y0 + 86:y1 - 8, x0 + 8:x1 - 8, :3] = [0.70, 0.80, 0.88]  # water
            if r == 0:
                # Canister on rack
                img[y0 + 46:y0 + 78, x0 + 42:x1 - 42, :3] = [0.82, 0.83, 0.84]
                img[y0 + 76:y0 + 86, x0 + 34:x1 - 34, :3] = [0.28, 0.30, 0.34]
            elif r == 1:
                # Dropping & pulling painter line
                img[y0 + 58:y0 + 84, x0 + 52:x1 - 52, :3] = [0.84, 0.28, 0.07]
                img[y0 + 42:y0 + 46, x0 + 24:x1 - 24, :3] = [0.18, 0.19, 0.22]
            else:
                # Inflated orange/yellow raft on water
                img[y0 + 46:y0 + 72, x0 + 46:x1 - 46, :3] = [0.86, 0.34, 0.10]
                img[y0 + 72:y0 + 88, x0 + 34:x1 - 34, :3] = [0.90, 0.72, 0.08]
    save_rgba_png(img, orange_path)

    # Authentic SOLAS marine spec & capacity stencil placard (25 PERSON / SOLAS A PACK + service date grid — NO barcode!)
    h2, w2 = 512, 320
    sp = np.ones((h2, w2, 4), dtype=np.float32)
    sp[..., :3] = [0.92, 0.92, 0.90]
    # Crisp dark navy border
    sp[8:16, 8:w2 - 8, :3] = [0.14, 0.16, 0.22]
    sp[h2 - 16:h2 - 8, 8:w2 - 8, :3] = [0.14, 0.16, 0.22]
    sp[8:h2 - 8, 8:16, :3] = [0.14, 0.16, 0.22]
    sp[8:h2 - 8, w2 - 16:w2 - 8, :3] = [0.14, 0.16, 0.22]
    # Top bold SOLAS orange header banner
    sp[24:92, 24:w2 - 24, :3] = [0.86, 0.28, 0.06]
    sp[44:72, 48:w2 - 48, :3] = [0.95, 0.95, 0.94]
    # Large capacity block ("25 PERSON" emblem + circular SOLAS icon)
    yy, xx = np.ogrid[:h2, :w2]
    dist = np.sqrt((yy - 165) ** 2 + (xx - 92) ** 2)
    sp[(dist <= 44), :3] = [0.14, 0.16, 0.22]
    sp[(dist <= 32), :3] = [0.92, 0.92, 0.90]
    sp[(dist <= 16), :3] = [0.86, 0.28, 0.06]
    # Bold right-hand capacity text blocks
    sp[132:162, 154:w2 - 32, :3] = [0.16, 0.18, 0.22]
    sp[176:196, 154:w2 - 58, :3] = [0.30, 0.32, 0.36]
    # Structured 2-column inspection/service table grid
    sp[228:234, 24:w2 - 24, :3] = [0.22, 0.24, 0.28]
    sp[234:472, w2 // 2 - 2:w2 // 2 + 2, :3] = [0.35, 0.37, 0.40]
    for ry in (286, 344, 402, 460):
        sp[ry:ry + 3, 24:w2 - 24, :3] = [0.38, 0.40, 0.44]
        sp[ry - 34:ry - 22, 34:w2 // 2 - 18, :3] = [0.26, 0.28, 0.32]
        sp[ry - 34:ry - 22, w2 // 2 + 16:w2 - 38, :3] = [0.42, 0.44, 0.48]
    save_rgba_png(sp, spec_path)
    return orange_path, spec_path


def prepare_naval_paint_pbr(tex_dir, prefix, target_rgb=(0.56, 0.59, 0.63), seed_base=5500):
    os.makedirs(tex_dir, exist_ok=True)
    albedo_path = os.path.join(tex_dir, f"{prefix}_paint_albedo.png")
    orm_path = os.path.join(tex_dir, f"{prefix}_paint_orm.png")
    normal_path = os.path.join(tex_dir, f"{prefix}_paint_normal.png")

    src_alb = os.path.join(DDG51_TEX_DIR, "ddg51_paint_albedo.png")
    src_orm = os.path.join(DDG51_TEX_DIR, "ddg51_paint_orm.png")
    src_nrm = os.path.join(DDG51_TEX_DIR, "ddg51_paint_normal.png")

    if os.path.exists(src_alb) and os.path.exists(src_orm) and os.path.exists(src_nrm):
        for src, dst, is_alb in ((src_alb, albedo_path, True), (src_orm, orm_path, False), (src_nrm, normal_path, False)):
            img = bpy.data.images.load(src, check_existing=False)
            w, h = img.size
            pix = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)[::-1]
            bpy.data.images.remove(img)
            if is_alb:
                mean_rgb = pix[..., :3].mean(axis=(0, 1))
                centered = (pix[..., :3] - mean_rgb) * 0.48 + np.array(target_rgb, dtype=np.float32)
                pix[..., :3] = np.clip(centered, 0.04, 0.96)
            save_rgba_png(pix, dst)
        return albedo_path, orm_path, normal_path

    return generate_weathered_gelcoat_pbr(tex_dir, f"{prefix}_paint", target_rgb, rough_base=0.48, seed_base=seed_base)


def make_pbr_mat(name, albedo_path, orm_path, normal_path, normal_strength=0.14, coat=0.0, coat_rough=0.14):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    if coat > 0.0 and "Coat Weight" in bsdf.inputs:
        bsdf.inputs["Coat Weight"].default_value = coat
        bsdf.inputs["Coat Roughness"].default_value = coat_rough

    uv1 = nt.nodes.new("ShaderNodeUVMap")
    uv1.uv_map = "UVMap"

    t_alb = nt.nodes.new("ShaderNodeTexImage")
    t_alb.image = bpy.data.images.load(albedo_path, check_existing=False)
    t_alb.image.colorspace_settings.name = 'sRGB'
    nt.links.new(uv1.outputs["UV"], t_alb.inputs["Vector"])
    nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])

    t_orm = nt.nodes.new("ShaderNodeTexImage")
    t_orm.image = bpy.data.images.load(orm_path, check_existing=False)
    t_orm.image.colorspace_settings.name = 'Non-Color'
    nt.links.new(uv1.outputs["UV"], t_orm.inputs["Vector"])
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(t_orm.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])

    t_nrm = nt.nodes.new("ShaderNodeTexImage")
    t_nrm.image = bpy.data.images.load(normal_path, check_existing=False)
    t_nrm.image.colorspace_settings.name = 'Non-Color'
    nt.links.new(uv1.outputs["UV"], t_nrm.inputs["Vector"])
    nrm_node = nt.nodes.new("ShaderNodeNormalMap")
    nrm_node.uv_map = "UVMap"
    nrm_node.inputs["Strength"].default_value = normal_strength
    nt.links.new(t_nrm.outputs["Color"], nrm_node.inputs["Color"])
    nt.links.new(nrm_node.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def make_decal_mat(name, albedo_path, roughness=0.34, coat=0.45):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = 0.02
    if coat > 0.0 and "Coat Weight" in bsdf.inputs:
        bsdf.inputs["Coat Weight"].default_value = coat
        bsdf.inputs["Coat Roughness"].default_value = 0.16
    uv1 = nt.nodes.new("ShaderNodeUVMap")
    uv1.uv_map = "UVMap"
    t_alb = nt.nodes.new("ShaderNodeTexImage")
    t_alb.image = bpy.data.images.load(albedo_path, check_existing=False)
    t_alb.image.colorspace_settings.name = 'sRGB'
    nt.links.new(uv1.outputs["UV"], t_alb.inputs["Vector"])
    nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def make_solid_mat(name, rgb, metallic=0.1, roughness=0.40, coat=0.0, coat_rough=0.10):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Base Color"].default_value = (rgb[0], rgb[1], rgb[2], 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    if coat > 0.0 and "Coat Weight" in bsdf.inputs:
        bsdf.inputs["Coat Weight"].default_value = coat
        bsdf.inputs["Coat Roughness"].default_value = coat_rough
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


# ==============================================================================
#  SCENE & BMESH GEOMETRY HELPERS
# ==============================================================================

def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def new_empty(name, parent=None, loc=(0, 0, 0), rot=(0, 0, 0)):
    obj = bpy.data.objects.new(name, None)
    obj.location = Vector(loc)
    obj.rotation_euler = Euler(rot, 'XYZ')
    bpy.context.scene.collection.objects.link(obj)
    if parent:
        obj.parent = parent
    return obj


def apply_box_uv(bm, scale=0.40):
    uv_layer = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in f.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                u, v = co.x, co.y
            elif ax >= ay:
                u, v = co.y, co.z
            else:
                u, v = co.x, co.z
            loop[uv_layer].uv = (u * scale, v * scale)


def finalize_bmesh_object(name, bm, mat, parent=None, smooth_angle_deg=35.0, uv_scale=0.40, keep_existing_uv=False):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if not keep_existing_uv:
        apply_box_uv(bm, scale=uv_scale)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    if mesh.uv_layers:
        mesh.uv_layers[0].name = "UVMap"
    for p in mesh.polygons:
        p.use_smooth = True
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    if mat:
        obj.data.materials.append(mat)
    if parent:
        obj.parent = parent
    if smooth_angle_deg is not None:
        mod = obj.modifiers.new("AutoSmooth", 'EDGE_SPLIT')
        mod.split_angle = math.radians(smooth_angle_deg)
        mod.use_edge_angle = True
        mod.use_edge_sharp = False
    return obj


def bm_add_box(bm, center, size, rot_euler=(0, 0, 0), bevel=0.0, bevel_segs=2):
    sx, sy, sz = size
    mat = Matrix.Translation(Vector(center)) @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4() @ Matrix.Diagonal((sx, sy, sz, 1.0))
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=mat)
    verts = res["verts"]
    if bevel > 0.0:
        edges = list({e for v in verts for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=bevel_segs, affect='EDGES', clamp_overlap=True)
    return verts


def bm_add_cyl(bm, p0, p1, r0, r1=None, segs=32, cap=True, rot_z_offset=0.0):
    if r1 is None:
        r1 = r0
    v0, v1 = Vector(p0), Vector(p1)
    dv = v1 - v0
    length = dv.length
    if length < 1e-6:
        return []
    mid = (v0 + v1) * 0.5
    quat = Vector((0, 0, 1)).rotation_difference(dv.normalized())
    mat = Matrix.Translation(mid) @ quat.to_matrix().to_4x4() @ Matrix.Rotation(rot_z_offset, 4, 'Z')
    res = bmesh.ops.create_cone(
        bm, cap_ends=cap, cap_tris=False, segments=segs,
        radius1=r0, radius2=r1, depth=length, matrix=mat
    )
    return res["verts"]


def bm_add_hollow_tube(bm, p0, p1, r_out, r_in, segs=32, back_cap=False):
    v0, v1 = Vector(p0), Vector(p1)
    dv = v1 - v0
    quat = Vector((0, 0, 1)).rotation_difference(dv.normalized())
    rot = quat.to_matrix()
    ro0, ro1, ri0, ri1 = [], [], [], []
    for i in range(segs):
        a = 2.0 * math.pi * i / segs
        dir_r = rot @ Vector((math.cos(a), math.sin(a), 0.0))
        ro0.append(bm.verts.new(v0 + dir_r * r_out))
        ro1.append(bm.verts.new(v1 + dir_r * r_out))
        ri0.append(bm.verts.new(v0 + dir_r * r_in))
        ri1.append(bm.verts.new(v1 + dir_r * r_in))
    for i in range(segs):
        j = (i + 1) % segs
        bm.faces.new((ro0[i], ro0[j], ro1[j], ro1[i]))
        bm.faces.new((ri0[j], ri0[i], ri1[i], ri1[j]))
        bm.faces.new((ro1[i], ro1[j], ri1[j], ri1[i]))
        if not back_cap:
            bm.faces.new((ri0[i], ri0[j], ro0[j], ro0[i]))
    if back_cap:
        bm.faces.new(list(reversed(ro0)))
        bm.faces.new(ri0)


def bm_add_pipe_curve(bm, points, radius, segs=12, closed=False):
    pts = [Vector(p) for p in points]
    n = len(pts)
    rings = []
    b1_prev = None
    for idx, p in enumerate(pts):
        if closed:
            t = ((p - pts[(idx - 1) % n]).normalized() + (pts[(idx + 1) % n] - p).normalized()).normalized()
        elif idx == 0:
            t = (pts[1] - pts[0]).normalized()
        elif idx == n - 1:
            t = (pts[-1] - pts[-2]).normalized()
        else:
            t = ((pts[idx] - pts[idx - 1]).normalized() + (pts[idx + 1] - pts[idx]).normalized()).normalized()
        if b1_prev is None:
            up = Vector((0, 0, 1)) if abs(t.z) < 0.90 else Vector((1, 0, 0))
            b1 = t.cross(up).normalized()
        else:
            proj = b1_prev - t * b1_prev.dot(t)
            if proj.length < 1e-5:
                up = Vector((0, 0, 1)) if abs(t.z) < 0.90 else Vector((1, 0, 0))
                b1 = t.cross(up).normalized()
            else:
                b1 = proj.normalized()
        b2 = t.cross(b1).normalized()
        b1_prev = b1
        ring = []
        for j in range(segs):
            a = 2.0 * math.pi * j / segs
            ring.append(bm.verts.new(p + (b1 * math.cos(a) + b2 * math.sin(a)) * radius))
        rings.append(ring)
    count = n if closed else n - 1
    for i in range(count):
        i2 = (i + 1) % n
        for j in range(segs):
            j2 = (j + 1) % segs
            bm.faces.new((rings[i][j], rings[i][j2], rings[i2][j2], rings[i2][j]))
    if not closed:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])


def eval_cubic_bezier(p0, p1, p2, p3, n=16):
    v0, v1, v2, v3 = Vector(p0), Vector(p1), Vector(p2), Vector(p3)
    return [((1 - t) ** 3) * v0 + 3 * ((1 - t) ** 2) * t * v1 + 3 * (1 - t) * (t ** 2) * v2 + (t ** 3) * v3
            for t in (i / (n - 1) for i in range(n))]


def bm_add_surface_patch(bm, pt_fn, u0, u1, v0, v1, nu=8, nv=8, offset_out=0.008, thickness=0.0, flip_norm=False):
    """Projects a curved panel/window/door/tape DIRECTLY onto an analytical surface pt_fn(u, v)
    using exact local surface normals! Guarantees 100% flush curvature fit (ZERO floating, ZERO clipping!)."""
    us = np.linspace(u0, u1, nu + 1)
    vs = np.linspace(v0, v1, nv + 1)
    du = (u1 - u0) * 0.015
    dv = (v1 - v0) * 0.015

    top_grid = []
    bot_grid = []
    for u in us:
        t_row, b_row = [], []
        for v in vs:
            p = pt_fn(u, v)
            pu = pt_fn(u + du, v) - pt_fn(u - du, v)
            pv = pt_fn(u, v + dv) - pt_fn(u, v - dv)
            n = pu.cross(pv)
            if n.length < 1e-6:
                n = Vector((0, 0, 1))
            else:
                n.normalize()
            if flip_norm:
                n = -n
            t_row.append(bm.verts.new(p + n * (offset_out + thickness)))
            if thickness > 0.0:
                b_row.append(bm.verts.new(p + n * offset_out))
        top_grid.append(t_row)
        if thickness > 0.0:
            bot_grid.append(b_row)

    for iu in range(nu):
        for iv in range(nv):
            q = (top_grid[iu][iv], top_grid[iu + 1][iv], top_grid[iu + 1][iv + 1], top_grid[iu][iv + 1])
            bm.faces.new(q if not flip_norm else tuple(reversed(q)))
            if thickness > 0.0:
                qb = (bot_grid[iu][iv], bot_grid[iu][iv + 1], bot_grid[iu + 1][iv + 1], bot_grid[iu + 1][iv])
                bm.faces.new(qb if not flip_norm else tuple(reversed(qb)))
    if thickness > 0.0:
        for iu in range(nu):
            bm.faces.new((bot_grid[iu][0], bot_grid[iu + 1][0], top_grid[iu + 1][0], top_grid[iu][0]))
            bm.faces.new((top_grid[iu][nv], top_grid[iu + 1][nv], bot_grid[iu + 1][nv], bot_grid[iu][nv]))
        for iv in range(nv):
            bm.faces.new((top_grid[0][iv], top_grid[0][iv + 1], bot_grid[0][iv + 1], bot_grid[0][iv]))
            bm.faces.new((bot_grid[nu][iv], bot_grid[nu][iv + 1], top_grid[nu][iv + 1], top_grid[nu][iv]))


# ==============================================================================
#  SHARED SEAMLESS HOLLOW CANISTER SHELL BUILDER (NO DOUBLE-SEAM ARTIFACT!)
# ==============================================================================

def canister_barrel_r(x, length=1.36, radius=0.340):
    # Clean stiffening ribs ONLY on the straight cylindrical barrel (|x| <= L_cyl = 0.34)
    # so they blend to 0.0 smoothly well before the hemispherical endcaps (ZERO bumps/pinches!)
    rib_bump = 0.0
    for rx in (-0.18, 0.18):
        d = abs(x - rx)
        if d < 0.042:
            rib_bump = max(rib_bump, 0.014 * (0.5 * (1.0 + math.cos(math.pi * d / 0.042))))
    return radius + rib_bump


def build_canister_half_bmesh(is_top=True, length=1.36, radius=0.340, wall=0.022):
    """Single-piece hollow fiberglass half-shell with ONE clean integrated 360-deg perimeter flange
    (72-seg smooth perimeter, ZERO bumps, ZERO inner-lip tear, ZERO double-lip seams!)."""
    bm = bmesh.new()
    sign_z = 1.0 if is_top else -1.0
    n_u = 72  # silky-smooth 360-deg perimeter (zero flange faceting!)
    n_v = 16  # smooth vault curvature from flange to crown
    half_l = length * 0.5
    flange_w = 0.036

    # Parametric 360-deg true stadium perimeter (straight sides along X=-L_cyl..+L_cyl, exact semicircular ends!)
    L_cyl = max(0.05, half_l - radius)

    def stadium_ring_pt(th, phi, extra_flange=0.0):
        # Map angle th in [0, 2pi) uniformly around true stadium perimeter
        # Straight top/bottom sides + exact hemispherical ends -> ZERO pole pinch, ZERO crown ridge!
        p_perim = 4.0 * L_cyl + 2.0 * math.pi * radius
        s = (th / (2.0 * math.pi)) * p_perim
        if s < 2.0 * L_cyl:
            # Front straight side (+Y)
            x0 = -L_cyl + s
            y0 = radius
            is_cap = False
            cx = x0
        elif s < 2.0 * L_cyl + math.pi * radius:
            # Right semicircular end (+X)
            a = math.pi * 0.5 - (s - 2.0 * L_cyl) / radius
            x0 = L_cyl + radius * math.cos(a)
            y0 = radius * math.sin(a)
            is_cap = True
            cx = L_cyl
        elif s < 4.0 * L_cyl + math.pi * radius:
            # Rear straight side (-Y)
            x0 = L_cyl - (s - (2.0 * L_cyl + math.pi * radius))
            y0 = -radius
            is_cap = False
            cx = x0
        else:
            # Left semicircular end (-X)
            a = -math.pi * 0.5 - (s - (4.0 * L_cyl + math.pi * radius)) / radius
            x0 = -L_cyl + radius * math.cos(a)
            y0 = radius * math.sin(a)
            is_cap = True
            cx = -L_cyl

        if extra_flange != 0.0:
            # Offset outward along exact 2D perimeter normal
            dx, dy = (x0 - cx), y0
            ln = max(1e-6, math.hypot(dx, dy))
            return x0 + (dx / ln) * extra_flange, y0 + (dy / ln) * extra_flange, 0.0

        c_phi = math.cos(phi)
        s_phi = math.sin(phi)
        if not is_cap:
            r_loc = canister_barrel_r(x0, length, radius)
            ox = x0
            oy = math.copysign(r_loc * c_phi, y0)
            oz = sign_z * (0.020 + (r_loc - 0.020) * s_phi)
        else:
            # True spherical endcap (C1/C2 continuous with cylinder!)
            ox = cx + (x0 - cx) * c_phi
            oy = y0 * c_phi
            oz = sign_z * (0.020 + (radius - 0.020) * s_phi)
        return ox, oy, oz

    # Build continuous 360-deg outer flange skirt -> barrel shell -> smooth crown!
    outer_rings = []
    inner_rings = []

    for iv in range(n_v + 1):
        o_ring, i_ring = [], []
        if iv == 0:
            for iu in range(n_u):
                th = 2.0 * math.pi * iu / n_u
                ox, oy, _ = stadium_ring_pt(th, 0.0, extra_flange=flange_w)
                ix, iy, _ = stadium_ring_pt(th, 0.0, extra_flange=-wall)
                o_ring.append(bm.verts.new(Vector((ox, oy, sign_z * 0.002))))
                i_ring.append(bm.verts.new(Vector((ix, iy, sign_z * 0.002))))
        elif iv == 1:
            for iu in range(n_u):
                th = 2.0 * math.pi * iu / n_u
                ox, oy, _ = stadium_ring_pt(th, 0.0, extra_flange=flange_w * 0.94)
                ix, iy, _ = stadium_ring_pt(th, 0.0, extra_flange=-wall)
                o_ring.append(bm.verts.new(Vector((ox, oy, sign_z * 0.020))))
                i_ring.append(bm.verts.new(Vector((ix, iy, sign_z * 0.020))))
        else:
            t = (iv - 2) / max(1, n_v - 2)
            # Stop just shy of pi/2 (0.985) so the crown cap is a clean flat strip without zero-length pinch
            phi = t * (math.pi * 0.492)
            for iu in range(n_u):
                th = 2.0 * math.pi * iu / n_u
                ox, oy, oz = stadium_ring_pt(th, phi, extra_flange=0.0)
                # Clean concentric inner cavity (radius - wall) with ZERO inner-lip crease/tear
                r_in = radius - wall
                c_phi = math.cos(phi)
                s_phi = math.sin(phi)
                if abs(ox) <= L_cyl:
                    ix = ox
                    iy = math.copysign(r_in * c_phi, oy) if abs(oy) > 1e-6 else 0.0
                else:
                    cx_i = math.copysign(L_cyl, ox)
                    ix = cx_i + (ox - cx_i) * (r_in / radius)
                    iy = oy * (r_in / radius)
                iz = sign_z * (0.020 + (r_in - 0.020) * s_phi)
                o_ring.append(bm.verts.new(Vector((ox, oy, oz))))
                i_ring.append(bm.verts.new(Vector((ix, iy, iz))))
        outer_rings.append(o_ring)
        inner_rings.append(i_ring)

    # Connect rings into clean watertight hollow shell!
    for iv in range(n_v):
        for iu in range(n_u):
            iu2 = (iu + 1) % n_u
            qo = (outer_rings[iv][iu], outer_rings[iv][iu2], outer_rings[iv + 1][iu2], outer_rings[iv + 1][iu])
            qi = (inner_rings[iv][iu], inner_rings[iv + 1][iu], inner_rings[iv + 1][iu2], inner_rings[iv][iu2])
            bm.faces.new(qo if is_top else tuple(reversed(qo)))
            bm.faces.new(qi if is_top else tuple(reversed(qi)))

    # Close flat mating flange rim connecting outer_rings[0] to inner_rings[0]
    for iu in range(n_u):
        iu2 = (iu + 1) % n_u
        qe = (outer_rings[0][iu], inner_rings[0][iu], inner_rings[0][iu2], outer_rings[0][iu2])
        bm.faces.new(qe if is_top else tuple(reversed(qe)))

    # Close top/bottom center ridge line (outer_rings[-1] & inner_rings[-1])
    bm.faces.new(outer_rings[-1] if is_top else list(reversed(outer_rings[-1])))
    bm.faces.new(list(reversed(inner_rings[-1])) if is_top else inner_rings[-1])

    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.001)
    return bm


def bm_add_curved_canister_decal(bm, x0, x1, ang0_deg, ang1_deg, radius=0.340, n_x=8, n_a=12):
    uv_layer = bm.loops.layers.uv.verify()
    xs = np.linspace(x0, x1, n_x + 1)
    angs = np.linspace(math.radians(ang0_deg), math.radians(ang1_deg), n_a + 1)
    grid = []
    for x in xs:
        row = []
        r_loc = canister_barrel_r(x, 1.36, radius) + 0.0022
        for a in angs:
            # Match exact stadium_ring_pt Z = 0.020 + (r_loc - 0.020) * sin(a) so decal hugs barrel 100% flush!
            y = math.cos(a) * r_loc
            z = 0.020 + (r_loc - 0.020) * math.sin(a)
            row.append(bm.verts.new(Vector((x, y, z))))
        grid.append(row)
    for ix in range(n_x):
        for ia in range(n_a):
            f = bm.faces.new((grid[ix][ia], grid[ix + 1][ia], grid[ix + 1][ia + 1], grid[ix][ia + 1]))
            u0, u1 = ix / n_x, (ix + 1) / n_x
            v0, v1 = ia / n_a, (ia + 1) / n_a
            for loop, uv in zip(f.loops, [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]):
                loop[uv_layer].uv = uv


# ==============================================================================
#  1. SOLAS ENCLOSED SURVIVAL LIFEBOAT (SB75P — SURFACE-PROJECTED AAA!)
# ==============================================================================

def build_lifeboat():
    print("\n=== Building SOLAS Totally Enclosed Survival Lifeboat (SB75P AAA) ===")
    reset_scene()
    out_dir = os.path.join(ASSETS_PROPS, "lifeboat")
    tex_dir = os.path.join(out_dir, "textures")

    # AAA weathered glossy clearcoat international-orange fiberglass gelcoat!
    orange_paths = generate_weathered_gelcoat_pbr(tex_dir, "lifeboat_orange", (0.94, 0.30, 0.05), rough_base=0.28, seed_base=5101, vertical_streaks=True)
    mat_orange = make_pbr_mat("LB_OrangeGelcoat", *orange_paths, normal_strength=0.10, coat=0.90, coat_rough=0.12)
    mat_rub = make_solid_mat("LB_BlackRubber", (0.08, 0.085, 0.095), metallic=0.02, roughness=0.60)
    mat_steel = make_solid_mat("LB_Stainless", (0.76, 0.79, 0.82), metallic=0.88, roughness=0.24)
    mat_glass = make_solid_mat("LB_Glass", (0.015, 0.032, 0.052), metallic=0.38, roughness=0.02, coat=1.0, coat_rough=0.02)
    mat_solas = make_solid_mat("LB_SolasTape", (0.94, 0.95, 0.96), metallic=0.12, roughness=0.22, coat=0.7)
    mat_bronze = make_solid_mat("LB_Bronze", (0.64, 0.48, 0.22), metallic=0.86, roughness=0.28)
    mat_rope = make_solid_mat("LB_Lifeline", (0.82, 0.82, 0.78), metallic=0.02, roughness=0.72)

    root = new_empty("PROP")
    main = new_empty("PROP_Main", root)
    prop_pivot = new_empty("PROP_Prop", root, (0.0, -4.02, 0.30))

    bm_hull = bmesh.new()
    bm_rub = bmesh.new()
    bm_stl = bmesh.new()
    bm_gl = bmesh.new()
    bm_tape = bmesh.new()
    bm_rope = bmesh.new()

    n_y = 64
    ys = np.linspace(-4.42, 4.42, n_y)
    Z_RUB = 1.24

    def half_beam(y):
        if y >= 0.0:
            t = min(1.0, y / 4.42)
            return 1.65 * (max(0.0, 1.0 - (t ** 2.15)) ** 0.58)
        else:
            t = min(1.0, (-y) / 4.42)
            return 1.65 * (max(0.0, 1.0 - (t ** 3.10)) ** 0.45)

    def canopy_top_z(y):
        base_z = 2.40
        if y > 2.65:
            t = min(1.0, (y - 2.65) / 1.77)
            base_z = 2.40 - 1.12 * (t ** 2.1)
        elif y < -3.65:
            t = min(1.0, (-y - 3.65) / 0.77)
            base_z = 1.42 - 0.16 * t
        elif -3.65 <= y <= -1.20:
            if y > -2.05:
                s = (-1.20 - y) / 0.85
                base_z = 2.40 + 0.68 * (s * s * (3.0 - 2.0 * s))
            elif y >= -3.25:
                base_z = 3.08
            else:
                s = (y - (-3.65)) / 0.40
                base_z = 1.42 + 1.66 * (s * s * (3.0 - 2.0 * s))
        return base_z

    def hull_pt(y, a):
        hb = half_beam(y)
        zt = canopy_top_z(y)
        z_keel = 0.22 if abs(y) < 3.4 else 0.22 + 0.82 * (((abs(y) - 3.4) / 1.02) ** 2.0)
        ca, sa = math.cos(a), math.sin(a)
        if sa >= 0.0:
            p_exp = 3.6
            den = (abs(ca) ** p_exp + abs(sa) ** p_exp) ** (1.0 / p_exp)
            nx, nz = ca / den, sa / den
            taper = 0.22 if (-3.65 <= y <= -1.40) else 0.16
            x = nx * hb * (1.0 - taper * nz)
            z = Z_RUB + nz * max(0.06, zt - Z_RUB)
        else:
            bow_v = max(0.0, (y - 1.5) / 2.92)
            p_exp = 2.4 - 0.85 * bow_v
            den = (abs(ca) ** p_exp + abs(sa) ** p_exp) ** (1.0 / p_exp)
            nx, nz = ca / den, sa / den
            x = nx * hb
            z = Z_RUB + nz * max(0.08, Z_RUB - z_keel)
        return Vector((x, y, z))

    n_c = 60
    rings = [[bm_hull.verts.new(hull_pt(y, 2.0 * math.pi * ic / n_c)) for ic in range(n_c)] for y in ys]
    for iy in range(n_y - 1):
        for ic in range(n_c):
            ic2 = (ic + 1) % n_c
            bm_hull.faces.new((rings[iy][ic], rings[iy + 1][ic], rings[iy + 1][ic2], rings[iy][ic2]))
    bm_hull.faces.new(list(reversed(rings[0])))
    bm_hull.faces.new(rings[-1])

    # Continuous 360-deg wraparound black rubber fender + gunwale flange lip
    rub_pts = [(half_beam(y) + 0.040, y, Z_RUB) for y in ys] + [(-(half_beam(y) + 0.040), y, Z_RUB) for y in reversed(ys)]
    bm_add_pipe_curve(bm_rub, rub_pts, 0.072, segs=12, closed=True)
    bm_add_pipe_curve(bm_hull, [(p[0] * 0.99, p[1], Z_RUB + 0.055) for p in rub_pts], 0.042, segs=8, closed=True)

    # --- SURFACE-PROJECTED FLUSH WINDOWS, DOORS, & SOLAS TAPE (ZERO FLOATING / ZERO CLIPPING!) ---
    # 1. Side Cupola Windows (flush rubber gasket + glossy dark marine glass)
    for (a0, a1) in ((math.radians(30.0), math.radians(48.0)), (math.radians(132.0), math.radians(150.0))):
        bm_add_surface_patch(bm_rub, hull_pt, -3.02, -2.22, a0, a1, nu=8, nv=6, offset_out=0.004, thickness=0.010, flip_norm=False)
        bm_add_surface_patch(bm_gl, hull_pt, -2.97, -2.27, a0 + 0.03, a1 - 0.03, nu=8, nv=6, offset_out=0.010, thickness=0.005, flip_norm=False)

    # 2. Forward Twin Angled Cupola Windshields (strictly inside front ramp Y=-1.82..-1.36 -> ZERO roofline protrusion!)
    for (a0, a1) in ((math.radians(62.0), math.radians(84.0)), (math.radians(96.0), math.radians(118.0))):
        bm_add_surface_patch(bm_rub, hull_pt, -1.82, -1.36, a0, a1, nu=8, nv=6, offset_out=0.004, thickness=0.010, flip_norm=False)
        bm_add_surface_patch(bm_gl, hull_pt, -1.78, -1.40, a0 + 0.03, a1 - 0.03, nu=8, nv=6, offset_out=0.010, thickness=0.005, flip_norm=False)

    # 3. Aft Rear Transom Cupola Window (cleanly centered on aft ramp Y=-3.52..-3.34)
    bm_add_surface_patch(bm_rub, hull_pt, -3.52, -3.34, math.radians(72.0), math.radians(108.0), nu=6, nv=8, offset_out=0.004, thickness=0.010, flip_norm=False)
    bm_add_surface_patch(bm_gl, hull_pt, -3.49, -3.37, math.radians(75.0), math.radians(105.0), nu=6, nv=8, offset_out=0.010, thickness=0.005, flip_norm=False)

    # 4. Twin Port & Starboard Side Gull-Wing Boarding Doors (100% curved, flush gasket + recessed rotary latch!)
    for (a_lo, a_hi, a_mid, sx_s) in ((math.radians(8.0), math.radians(38.0), math.radians(23.0), 1.0),
                                      (math.radians(142.0), math.radians(172.0), math.radians(157.0), -1.0)):
        for (y0, y1) in ((-0.82, -0.08), (0.68, 1.42)):
            ym = 0.5 * (y0 + y1)
            # Dark recessed perimeter rubber weatherseal
            bm_add_surface_patch(bm_rub, hull_pt, y0 - 0.025, y1 + 0.025, a_lo - 0.018, a_hi + 0.018, nu=8, nv=8, offset_out=0.003, thickness=0.006, flip_norm=False)
            # Flush curved fiberglass boarding door panel
            bm_add_surface_patch(bm_hull, hull_pt, y0, y1, a_lo, a_hi, nu=8, nv=8, offset_out=0.007, thickness=0.010, flip_norm=False)
            # Paper-thin flush SOLAS white cross on door
            bm_add_surface_patch(bm_tape, hull_pt, ym - 0.13, ym + 0.13, a_mid - 0.024, a_mid + 0.024, nu=4, nv=4, offset_out=0.0185, thickness=0.0018, flip_norm=False)
            bm_add_surface_patch(bm_tape, hull_pt, ym - 0.030, ym + 0.030, a_mid - 0.10, a_mid + 0.10, nu=4, nv=4, offset_out=0.0185, thickness=0.0018, flip_norm=False)
            # Stainless hinges + rotary dogging handle seated cleanly on door surface
            for a_h in (a_lo + 0.08, a_hi - 0.08):
                p_hg = hull_pt(y0 + 0.03, a_h) + Vector((sx_s * 0.020, 0, 0))
                bm_add_box(bm_stl, p_hg, (0.018, 0.095, 0.030), bevel=0.004)
            p_hd = hull_pt(y1 - 0.08, a_mid) + Vector((sx_s * 0.024, 0, 0))
            bm_add_cyl(bm_stl, p_hd - Vector((sx_s * 0.012, 0, 0)), p_hd + Vector((sx_s * 0.014, 0, 0)), 0.024, 0.024, segs=12)
            bm_add_box(bm_stl, p_hd + Vector((sx_s * 0.016, 0, 0)), (0.012, 0.11, 0.022), bevel=0.003)

    # 5. Forward Roof Escape Hatch (projected cleanly onto hull_pt, removed broken aft corner hatch!)
    bm_add_surface_patch(bm_rub, hull_pt, 1.84, 2.58, math.radians(74.0), math.radians(106.0), nu=8, nv=8, offset_out=0.003, thickness=0.006, flip_norm=False)
    bm_add_surface_patch(bm_hull, hull_pt, 1.86, 2.56, math.radians(75.5), math.radians(104.5), nu=8, nv=8, offset_out=0.007, thickness=0.012, flip_norm=False)

    # 6. Paper-Thin Flush SOLAS White Reflective Dashes & Roof Crosses (ZERO peeling/floating!)
    for (a_mid,) in ((math.radians(23.0),), (math.radians(157.0),)):
        for ty in (-2.95, -2.25, 0.30, 1.85, 2.55, 3.20):
            bm_add_surface_patch(bm_tape, hull_pt, ty - 0.12, ty + 0.12, a_mid - 0.022, a_mid + 0.022, nu=4, nv=3, offset_out=0.0022, thickness=0.0018, flip_norm=False)
    for ty in (-0.45, 0.50, 1.40, 2.22):
        off_z = 0.021 if ty > 1.8 else 0.0022
        bm_add_surface_patch(bm_tape, hull_pt, ty - 0.15, ty + 0.15, math.radians(88.0), math.radians(92.0), nu=4, nv=3, offset_out=off_z, thickness=0.0018, flip_norm=False)
        bm_add_surface_patch(bm_tape, hull_pt, ty - 0.036, ty + 0.036, math.radians(81.5), math.radians(98.5), nu=3, nv=4, offset_out=off_z, thickness=0.0018, flip_norm=False)

    # --- Stainless Deluge/Handrail Piping with Dense Stanchions, Water-Spray Nozzles & Cupola Strobe! ---
    for sx_s in (-1.0, 1.0):
        rail_ys = [4.05, 3.60, 3.00, 2.35, 1.65, 0.90, 0.10, -0.65, -1.25, -1.95, -2.55, -3.12]
        rail_pts = []
        for ry in rail_ys:
            p_s = hull_pt(ry, math.radians(54.0 if sx_s > 0 else 126.0))
            p_out = p_s + Vector((sx_s * 0.048, 0.0, 0.048))
            rail_pts.append(p_out)
            bm_add_cyl(bm_stl, p_s - Vector((sx_s * 0.02, 0, 0.02)), p_out, 0.011, 0.011, segs=6)
        # Cleanly terminate aft rail end directly INTO the cupola roof shoulder (ZERO mid-air ends!)
        p_end_hull = hull_pt(-3.20, math.radians(56.0 if sx_s > 0 else 124.0)) - Vector((sx_s * 0.015, 0, 0.015))
        rail_pts.append(p_end_hull)
        bm_add_pipe_curve(bm_stl, rail_pts, 0.018, segs=8)
        # Water-spray deluge nozzles along the rail
        for ry_noz in (2.35, 0.90, -0.65, -2.55):
            pn = hull_pt(ry_noz, math.radians(54.0 if sx_s > 0 else 126.0)) + Vector((sx_s * 0.048, 0.0, 0.058))
            bm_add_cyl(bm_stl, pn, pn + Vector((0, 0, 0.045)), 0.014, 0.008, segs=8)

    # Top-mounted SOLAS Cupola Strobe Beacon + Twin Air Vents
    bm_add_cyl(bm_stl, (0.0, -2.65, 3.06), (0.0, -2.65, 3.16), 0.065, 0.055, segs=16)
    bm_add_cyl(bm_tape, (0.0, -2.65, 3.16), (0.0, -2.65, 3.24), 0.048, 0.036, segs=16)
    for vx in (-0.38, 0.38):
        bm_add_cyl(bm_stl, (vx, -3.02, 3.05), (vx, -3.02, 3.13), 0.045, 0.048, segs=12)
    p_bow_r = hull_pt(4.05, math.radians(54.0)) + Vector((0.052, 0.0, 0.052))
    p_bow_l = hull_pt(4.05, math.radians(126.0)) + Vector((-0.052, 0.0, 0.052))
    bm_add_pipe_curve(bm_stl, eval_cubic_bezier(p_bow_r, Vector((0.55, 4.34, 1.48)), Vector((-0.55, 4.34, 1.48)), p_bow_l, n=12), 0.020, segs=8)

    # Smooth 9-point catenary grab-line rope loops under the wraparound black fender + float beads
    for sx_s in (-1.0, 1.0):
        ll_ys = np.linspace(-3.45, 3.55, 11)
        for idx_l in range(len(ll_ys) - 1):
            y0, y1 = ll_ys[idx_l], ll_ys[idx_l + 1]
            cat_pts = []
            for k in range(9):
                t = k / 8.0
                yk = y0 + (y1 - y0) * t
                sag = 0.28 * (1.0 - (2.0 * t - 1.0) ** 2)
                cat_pts.append((sx_s * (half_beam(yk) + 0.025), yk, Z_RUB - 0.08 - sag))
            bm_add_pipe_curve(bm_rope, cat_pts, 0.011, segs=6)
            bm_add_cyl(bm_stl, (cat_pts[4][0], cat_pts[4][1] - 0.035, cat_pts[4][2]),
                       (cat_pts[4][0], cat_pts[4][1] + 0.035, cat_pts[4][2]), 0.019, 0.019, segs=8)
            bm_add_cyl(bm_stl, (cat_pts[0][0] - sx_s * 0.02, y0, Z_RUB - 0.08),
                       (cat_pts[0][0] + sx_s * 0.02, y0, Z_RUB - 0.08), 0.016, 0.016, segs=8)

    # Detailed Bow & Stern Articulated Davit Release Hook Assemblies (twin cheek plates + pin + lifting ring!)
    for hy in (4.20, -4.14):
        bm_add_box(bm_stl, (0.0, hy, 1.34), (0.20, 0.24, 0.08), bevel=0.008)
        for sx_c in (-0.065, 0.065):
            bm_add_box(bm_stl, (sx_c, hy, 1.54), (0.032, 0.16, 0.34), bevel=0.006)
        bm_add_cyl(bm_stl, (-0.095, hy, 1.62), (0.095, hy, 1.62), 0.026, 0.026, segs=12)
        bm_add_hollow_tube(bm_stl, (-0.022, hy, 1.72), (0.022, hy, 1.72), 0.065, 0.042, segs=18)

    # Underwater Kort-Nozzle Ducted Shroud, Stern Skeg & Rudder
    bm_add_box(bm_hull, (0.0, -3.55, 0.26), (0.14, 1.10, 0.28), bevel=0.015)
    bm_add_hollow_tube(bm_hull, (0.0, -4.18, 0.30), (0.0, -3.86, 0.30), 0.29, 0.25, segs=28)
    bm_add_box(bm_stl, (0.0, -4.22, 0.30), (0.045, 0.32, 0.52), bevel=0.008)
    bm_add_box(bm_stl, (0.0, -4.02, 0.04), (0.12, 0.44, 0.05), bevel=0.006)

    # 4-Blade Bronze Propeller inside Kort Nozzle
    bm_prop = bmesh.new()
    bm_add_cyl(bm_prop, (0.0, -0.10, 0.0), (0.0, 0.14, 0.0), 0.055, 0.045, segs=16)
    for bi in range(4):
        ba = math.pi * 0.5 * bi
        bm_add_box(bm_prop, (math.cos(ba) * 0.14, 0.0, math.sin(ba) * 0.14), (0.18, 0.025, 0.085), rot_euler=(0.45, ba, 0.0), bevel=0.005)
    finalize_bmesh_object("PROP_Prop_Blades", bm_prop, mat_bronze, prop_pivot, smooth_angle_deg=34.0)

    finalize_bmesh_object("PROP_Main_Hull", bm_hull, mat_orange, main, smooth_angle_deg=44.0, uv_scale=0.18)
    finalize_bmesh_object("PROP_Main_RubRail", bm_rub, mat_rub, main, smooth_angle_deg=36.0)
    finalize_bmesh_object("PROP_Main_Hardware", bm_stl, mat_steel, main, smooth_angle_deg=32.0)
    finalize_bmesh_object("PROP_Main_Glass", bm_gl, mat_glass, main, smooth_angle_deg=36.0)
    finalize_bmesh_object("PROP_Main_SolasTape", bm_tape, mat_solas, main, smooth_angle_deg=36.0)
    finalize_bmesh_object("PROP_Main_Lifelines", bm_rope, mat_rope, main, smooth_angle_deg=34.0)

    bm_far = bmesh.new()
    bm_add_box(bm_far, (0.0, 0.0, 1.35), (3.20, 8.60, 2.20), bevel=0.45, bevel_segs=2)
    bm_add_box(bm_far, (0.0, -2.50, 2.70), (2.20, 2.20, 0.80), bevel=0.20)
    finalize_bmesh_object("PROP_Far", bm_far, mat_orange, root, smooth_angle_deg=45.0)

    export_and_render(
        "lifeboat", os.path.join(out_dir, "lifeboat.gltf"),
        radius=10.5, center=(0.0, 0.0, 1.45)
    )


# ==============================================================================
#  2. ENCAPSULATED LIFERAFT CANISTER (SEAMLESS FLANGE + SMOOTH STRAPS + HRU)
# ==============================================================================

def build_liferaft_canister():
    print("\n=== Building Encapsulated Liferaft Canister (AAA Overhaul) ===")
    reset_scene()
    out_dir = os.path.join(ASSETS_PROPS, "liferaft_canister")
    tex_dir = os.path.join(out_dir, "textures")

    white_paths = generate_weathered_gelcoat_pbr(tex_dir, "canister_white", (0.89, 0.90, 0.88), rough_base=0.30, seed_base=5201, vertical_streaks=False)
    orange_dec, spec_dec = generate_solas_placard_textures(tex_dir)

    mat_white = make_pbr_mat("Can_WhiteGelcoat", *white_paths, normal_strength=0.06, coat=0.82, coat_rough=0.14)
    mat_cradle = make_solid_mat("Can_Cradle", (0.72, 0.74, 0.77), metallic=0.45, roughness=0.42)
    mat_strap = make_solid_mat("Can_Strap", (0.14, 0.15, 0.16), metallic=0.06, roughness=0.68)
    mat_po = make_decal_mat("Can_PlacardOrange", orange_dec, roughness=0.34, coat=0.40)
    mat_ps = make_decal_mat("Can_PlacardSpec", spec_dec, roughness=0.36, coat=0.35)
    mat_hru = make_solid_mat("Can_HRUOrange", (0.85, 0.28, 0.08), metallic=0.05, roughness=0.36, coat=0.45)
    mat_stl = make_solid_mat("Can_Steel", (0.76, 0.79, 0.82), metallic=0.88, roughness=0.24)
    mat_red = make_solid_mat("Can_WeakLinkRed", (0.80, 0.12, 0.10), metallic=0.04, roughness=0.42)

    root = new_empty("CANISTER")
    Z_CENTER = 0.44
    top_half = new_empty("CANISTER_TopHalf", root, (0, 0, Z_CENTER))
    bot_half = new_empty("CANISTER_BottomHalf", root, (0, 0, Z_CENTER))
    cradle = new_empty("CANISTER_Cradle", root)
    straps = new_empty("CANISTER_Straps", root)

    bm_top = build_canister_half_bmesh(is_top=True, length=1.36, radius=0.340, wall=0.022)
    bm_bot = build_canister_half_bmesh(is_top=False, length=1.36, radius=0.340, wall=0.022)

    finalize_bmesh_object("CANISTER_TopHalf_Shell", bm_top, mat_white, top_half, smooth_angle_deg=44.0, uv_scale=0.55)
    finalize_bmesh_object("CANISTER_BottomHalf_Shell", bm_bot, mat_white, bot_half, smooth_angle_deg=44.0, uv_scale=0.55)

    bm_po = bmesh.new()
    bm_add_curved_canister_decal(bm_po, -0.32, -0.22, 62.0, 118.0, radius=0.340)
    finalize_bmesh_object("CANISTER_TopHalf_PlacardOrange", bm_po, mat_po, top_half, smooth_angle_deg=48.0, keep_existing_uv=True)

    bm_ps = bmesh.new()
    bm_add_curved_canister_decal(bm_ps, 0.22, 0.32, 60.0, 120.0, radius=0.340)
    finalize_bmesh_object("CANISTER_TopHalf_PlacardSpec", bm_ps, mat_ps, top_half, smooth_angle_deg=48.0, keep_existing_uv=True)

    # Compact bolted deck cradle conforming OUTSIDE lower shell with chamfered steel & curved contact shoes
    bm_cr = bmesh.new()
    bm_cr_stl = bmesh.new()
    for sx in (-0.30, 0.30):
        bm_add_box(bm_cr, (sx, 0.0, 0.02), (0.056, 0.76, 0.032), bevel=0.006)
        for sy_s in (-1.0, 1.0):
            bm_add_box(bm_cr, (sx, sy_s * 0.375, 0.21), (0.054, 0.028, 0.39), bevel=0.006)
            bm_add_cyl(bm_cr, (sx, sy_s * 0.36, 0.04), (sx, sy_s * 0.23, 0.195), 0.018, 0.018, segs=10)
            bm_add_box(bm_cr, (sx, sy_s * 0.22, 0.195), (0.064, 0.055, 0.022), rot_euler=(sy_s * 0.65, 0, 0), bevel=0.004)
            # Hex bolt heads + washers seated flush on cradle uprights
            for bz in (0.035, 0.34):
                bm_add_cyl(bm_cr_stl, (sx, sy_s * 0.388, bz), (sx, sy_s * 0.402, bz), 0.013, 0.013, segs=6)
    for sy_s in (-1.0, 1.0):
        bm_add_box(bm_cr, (0.0, sy_s * 0.375, 0.02), (0.66, 0.044, 0.032), bevel=0.006)
    bm_add_pipe_curve(bm_cr_stl, [(-0.14, 0.392, 0.02), (-0.14, 0.440, 0.02), (0.14, 0.440, 0.02), (0.14, 0.392, 0.02)], 0.008, segs=8)
    finalize_bmesh_object("CANISTER_Cradle_Frame", bm_cr, mat_cradle, cradle, smooth_angle_deg=34.0)
    finalize_bmesh_object("CANISTER_Cradle_Bolts", bm_cr_stl, mat_stl, cradle, smooth_angle_deg=32.0)

    # 100% Symmetrical Smooth Lashing Straps hugging exact barrel + flange clearance (ZERO clipping, ZERO air gap!)
    bm_st = bmesh.new()
    bm_hru = bmesh.new()
    bm_hru_hw = bmesh.new()
    bm_wl = bmesh.new()
    for sx in (-0.09, 0.09):
        r_s = canister_barrel_r(sx, 1.36, 0.340) + 0.011
        y_fl = 0.340 + 0.036 + 0.011
        s_pts = [
            (sx, 0.385, 0.035),
            (sx, y_fl, 0.22),
            (sx, y_fl, Z_CENTER - 0.01),
            (sx, y_fl, Z_CENTER + 0.032),
        ]
        for i in range(1, 24):
            a = math.radians(8.0 + 164.0 * (i / 24.0))
            # Exact match to stadium_ring_pt Z_top = Z_CENTER + 0.020 + (r_s - 0.020)*sin(a)!
            s_pts.append((sx, math.cos(a) * r_s, Z_CENTER + 0.020 + (r_s - 0.020) * math.sin(a)))
        s_pts.extend([
            (sx, -y_fl, Z_CENTER + 0.032),
            (sx, -y_fl, Z_CENTER - 0.01),
            (sx, -y_fl, 0.22),
            (sx, -0.385, 0.035),
        ])
        bm_add_pipe_curve(bm_st, s_pts, 0.010, segs=8)
        # Stainless senhouse slip / turnbuckle shackle at front strap base
        bm_add_box(bm_hru_hw, (sx, 0.392, 0.125), (0.028, 0.026, 0.060), bevel=0.005)
        bm_add_cyl(bm_hru_hw, (sx - 0.018, 0.392, 0.145), (sx + 0.018, 0.392, 0.145), 0.008, 0.008, segs=8)

    # Detailed Hammar H20 Hydrostatic Release Unit (flanged drum + stainless mounting bracket + shackle + red weak-link!)
    bm_add_box(bm_hru_hw, (0.0, 0.372, 0.09), (0.095, 0.032, 0.14), bevel=0.005)
    bm_add_cyl(bm_hru, (0.0, 0.388, 0.16), (0.0, 0.432, 0.16), 0.044, 0.042, segs=22)
    bm_add_cyl(bm_hru_hw, (0.0, 0.430, 0.16), (0.0, 0.442, 0.16), 0.028, 0.026, segs=18)
    # Red weak-link toggle + white/steel lashing shackle bridging HRU to both strap turnbuckles!
    bm_add_cyl(bm_wl, (-0.048, 0.408, 0.16), (0.048, 0.408, 0.16), 0.011, 0.011, segs=10)
    bm_add_pipe_curve(bm_hru_hw, [(-0.10, 0.388, 0.15), (-0.05, 0.408, 0.16), (0.05, 0.408, 0.16), (0.10, 0.388, 0.15)], 0.007, segs=8)

    finalize_bmesh_object("CANISTER_Straps_Bands", bm_st, mat_strap, straps, smooth_angle_deg=34.0)
    finalize_bmesh_object("CANISTER_Straps_HRU", bm_hru, mat_hru, straps, smooth_angle_deg=34.0)
    finalize_bmesh_object("CANISTER_Straps_Bracket", bm_hru_hw, mat_stl, straps, smooth_angle_deg=32.0)
    finalize_bmesh_object("CANISTER_Straps_WeakLink", bm_wl, mat_red, straps, smooth_angle_deg=34.0)

    bm_far = bmesh.new()
    bm_add_cyl(bm_far, (-0.68, 0, Z_CENTER), (0.68, 0, Z_CENTER), 0.35, 0.35, segs=12)
    finalize_bmesh_object("CANISTER_Far", bm_far, mat_white, root, smooth_angle_deg=45.0)

    export_and_render(
        "canister", os.path.join(out_dir, "liferaft_canister.gltf"),
        radius=2.15, center=(0.0, 0.0, 0.42),
        canister_split=(top_half, bot_half, straps, cradle)
    )


# ==============================================================================
#  3. INFLATABLE WARSHIP LIFERAFT (C2-SMOOTH TENT DOME + HYPALON + BALLAST BAGS)
# ==============================================================================

def hex_ring_points(r_x, r_y, z, n_pts=48, corner_round=0.24):
    verts = [Vector((math.cos(math.radians(30.0 + k * 60.0)) * r_x,
                     math.sin(math.radians(30.0 + k * 60.0)) * r_y, z)) for k in range(6)]
    pts = []
    per_side = max(4, n_pts // 6)
    for k in range(6):
        p_prev, p_curr, p_next = verts[(k - 1) % 6], verts[k], verts[(k + 1) % 6]
        c0 = p_curr.lerp(p_prev, corner_round)
        c1 = p_curr.lerp(p_next, corner_round)
        for i in range(per_side // 2):
            t = i / max(1, per_side // 2)
            pts.append(((1 - t) ** 2) * c0 + 2 * (1 - t) * t * p_curr + (t ** 2) * c1)
        c_next0 = p_next.lerp(p_curr, corner_round)
        for i in range(per_side // 2):
            t = i / max(1, per_side // 2)
            pts.append(c1.lerp(c_next0, t))
    return pts


def build_liferaft_inflated():
    print("\n=== Building Inflatable Warship Liferaft (AAA Overhaul) ===")
    reset_scene()
    out_dir = os.path.join(ASSETS_PROPS, "liferaft_inflated")
    tex_dir = os.path.join(out_dir, "textures")

    # AAA woven Hypalon coated naval raft fabric (subtle wet-sheen coat, crisp ripstop weave!)
    yellow_paths = generate_hypalon_fabric_pbr(tex_dir, "raft_yellow", (0.90, 0.70, 0.07), rough_base=0.50, seed_base=5301)
    orange_paths = generate_hypalon_fabric_pbr(tex_dir, "raft_orange", (0.86, 0.36, 0.11), rough_base=0.54, seed_base=5311)
    white_paths = generate_weathered_gelcoat_pbr(tex_dir, "raft_capsule", (0.89, 0.90, 0.88), rough_base=0.30, seed_base=5321, vertical_streaks=False)

    mat_yellow = make_pbr_mat("Raft_YellowTube", *yellow_paths, normal_strength=0.14, coat=0.22, coat_rough=0.32)
    mat_orange = make_pbr_mat("Raft_OrangeCanopy", *orange_paths, normal_strength=0.16, coat=0.15, coat_rough=0.36)
    mat_capsule = make_pbr_mat("Raft_CapsuleShell", *white_paths, normal_strength=0.06, coat=0.82, coat_rough=0.14)
    mat_web = make_solid_mat("Raft_BlackWebbing", (0.09, 0.095, 0.105), metallic=0.04, roughness=0.72)
    mat_solas = make_solid_mat("Raft_SolasTape", (0.95, 0.96, 0.97), metallic=0.14, roughness=0.22, coat=0.6)
    mat_line = make_solid_mat("Raft_PainterLine", (0.90, 0.90, 0.88), metallic=0.02, roughness=0.68)
    mat_stl = make_solid_mat("Raft_AlumRungs", (0.78, 0.80, 0.82), metallic=0.86, roughness=0.24)

    root = new_empty("LIFERAFT")

    # 1. Two Seamless Pop-Out Empty Fiberglass Capsule Halves
    cap_top = new_empty("CANISTER_TopHalf", root, (0.0, 2.35, 0.08), (math.radians(14), 0, math.radians(18)))
    cap_bot = new_empty("CANISTER_BottomHalf", root, (0.0, -2.35, 0.08), (math.radians(-14), 0, math.radians(-15)))
    finalize_bmesh_object("CANISTER_TopHalf_Shell", build_canister_half_bmesh(True), mat_capsule, cap_top, smooth_angle_deg=44.0, uv_scale=0.55)
    finalize_bmesh_object("CANISTER_BottomHalf_Shell", build_canister_half_bmesh(False), mat_capsule, cap_bot, smooth_angle_deg=44.0, uv_scale=0.55)

    # 2. Yellow Twin-Tube Hexagonal Buoyancy Base (RAFT_Base)
    raft_base = new_empty("RAFT_Base", root)

    bm_yel = bmesh.new()
    bm_ballast = bmesh.new()
    bm_web = bmesh.new()
    bm_line = bmesh.new()
    bm_stl = bmesh.new()

    lower_pts = hex_ring_points(1.42, 1.38, 0.20, n_pts=48, corner_round=0.26)
    upper_pts = hex_ring_points(1.36, 1.32, 0.54, n_pts=48, corner_round=0.26)
    bm_add_pipe_curve(bm_yel, lower_pts, 0.205, segs=18, closed=True)
    bm_add_pipe_curve(bm_yel, upper_pts, 0.185, segs=18, closed=True)

    # Recessed yellow inflatable floor slab
    floor_pts = hex_ring_points(1.36, 1.32, 0.12, n_pts=36, corner_round=0.24)
    vf_top = [bm_yel.verts.new(Vector((p.x, p.y, 0.14))) for p in floor_pts]
    vf_bot = [bm_yel.verts.new(Vector((p.x, p.y, 0.04))) for p in floor_pts]
    nf = len(floor_pts)
    for i in range(nf):
        j = (i + 1) % nf
        bm_yel.faces.new((vf_bot[i], vf_bot[j], vf_top[j], vf_top[i]))
    bm_yel.faces.new(vf_top)
    bm_yel.faces.new(list(reversed(vf_bot)))

    # 4 Tapered Soft-Pleated Weighted Fabric Water-Ballast Pouches with 4 dark flood-aperture ports (NO Lego cubes!)
    for (bx, by, rot_z) in [(0.0, 0.96, 0.0), (0.0, -0.96, 0.0), (-0.98, 0.0, math.pi * 0.5), (0.98, 0.0, math.pi * 0.5)]:
        rot_m = Euler((0, 0, rot_z), 'XYZ').to_matrix()
        # Tapered soft pouch lofted from wider top seam down to weighted rounded bottom hem
        z_lvls = [(0.00, 0.40, 0.12), (-0.16, 0.37, 0.105), (-0.34, 0.32, 0.082), (-0.48, 0.27, 0.052)]
        p_rings = []
        for (zl, hx, hy) in z_lvls:
            ring = []
            for k in range(16):
                a = 2.0 * math.pi * k / 16.0
                ca, sa = math.cos(a), math.sin(a)
                # Soft rounded superellipse + gentle fabric pleats
                den = (abs(ca) ** 2.6 + abs(sa) ** 2.6) ** (1.0 / 2.6)
                pleat = 1.0 + 0.035 * math.sin(a * 6.0)
                pt_l = Vector(((ca / den) * hx * pleat, (sa / den) * hy * pleat, zl))
                ring.append(bm_ballast.verts.new(Vector((bx, by, 0.0)) + rot_m @ pt_l))
            p_rings.append(ring)
        for ir in range(len(p_rings) - 1):
            for k in range(16):
                k2 = (k + 1) % 16
                bm_ballast.faces.new((p_rings[ir][k], p_rings[ir + 1][k], p_rings[ir + 1][k2], p_rings[ir][k2]))
        bm_ballast.faces.new(p_rings[0])
        bm_ballast.faces.new(list(reversed(p_rings[-1])))
        # 4 circular dark water-inlet flood apertures along top outer face of each ballast pouch
        for hx in (-0.22, -0.075, 0.075, 0.22):
            p_h0 = Vector((bx, by, 0.0)) + rot_m @ Vector((hx, 0.095, -0.08))
            p_h1 = Vector((bx, by, 0.0)) + rot_m @ Vector((hx, 0.118, -0.08))
            bm_add_cyl(bm_web, p_h0, p_h1, 0.028, 0.028, segs=12)

    # Tightly-fitted catenary perimeter grab webbing & flush oval Hypalon D-ring patches cleanly proud of outer tube flank!
    n_grab = 72
    base_ring_out = hex_ring_points(1.555, 1.515, 0.54, n_pts=n_grab, corner_round=0.26)
    step_p = n_grab // 12
    for ip in range(12):
        idx0 = ip * step_p
        p_patch = base_ring_out[idx0]
        bm_add_cyl(bm_web, (p_patch.x * 0.985, p_patch.y * 0.985, 0.54), (p_patch.x * 1.008, p_patch.y * 1.008, 0.54), 0.038, 0.036, segs=14)
        seg_pts = []
        for k in range(step_p + 1):
            t = k / step_p
            pk = base_ring_out[(idx0 + k) % n_grab]
            sag = 0.055 * (1.0 - (2.0 * t - 1.0) ** 2)
            seg_pts.append(Vector((pk.x * 1.015, pk.y * 1.015, 0.54 - sag)))
        bm_add_pipe_curve(bm_web, seg_pts, 0.012, segs=6)

    # Fore & Aft Flexible Boarding Ladders cleanly clearing upper & lower yellow tube shoulders!
    for sy_s in (-1.0, 1.0):
        for lx in (-0.16, 0.16):
            bm_add_cyl(bm_web, (lx, sy_s * 1.12, 0.70), (lx, sy_s * 1.12, 0.735), 0.042, 0.042, segs=12)
            strap = [
                (lx, sy_s * 1.12, 0.725),
                (lx, sy_s * 1.30, 0.742),
                (lx, sy_s * 1.46, 0.64),
                (lx, sy_s * 1.52, 0.46),
                (lx, sy_s * 1.54, 0.25),
                (lx, sy_s * 1.49, 0.06),
                (lx, sy_s * 1.40, -0.14),
                (lx, sy_s * 1.36, -0.40),
            ]
            bm_add_pipe_curve(bm_web, strap, 0.014, segs=6)
        for (ry, rz) in ((1.40, -0.12), (1.36, -0.34)):
            bm_add_cyl(bm_stl, (-0.17, sy_s * ry, rz), (0.17, sy_s * ry, rz), 0.013, 0.013, segs=10)
        bm_add_pipe_curve(bm_web, [(-0.20, sy_s * 1.47, 0.56), (0.20, sy_s * 1.47, 0.56)], 0.013, segs=6)

    # Inflation / relief valves flush on upper & lower yellow tubes
    bm_add_cyl(bm_line, (1.16, 0.68, 0.22), (1.24, 0.73, 0.22), 0.036, 0.030, segs=14)
    bm_add_cyl(bm_line, (1.12, 0.65, 0.54), (1.20, 0.70, 0.54), 0.034, 0.028, segs=14)

    finalize_bmesh_object("RAFT_Base_Tubes", bm_yel, mat_yellow, raft_base, smooth_angle_deg=44.0, uv_scale=0.45)
    finalize_bmesh_object("RAFT_Base_Ballast", bm_ballast, mat_orange, raft_base, smooth_angle_deg=44.0, uv_scale=0.45)
    finalize_bmesh_object("RAFT_Base_Webbing", bm_web, mat_web, raft_base, smooth_angle_deg=34.0)
    finalize_bmesh_object("RAFT_Base_Lines", bm_line, mat_line, raft_base, smooth_angle_deg=34.0)
    finalize_bmesh_object("RAFT_Base_Ladder", bm_stl, mat_stl, raft_base, smooth_angle_deg=32.0)

    # 3. C2-SMOOTH Double-Entrance Tent Dome + Inflatable Orange Entrance Arch Tube (ZERO hard creases!)
    canopy_pivots = []
    for side_name, sx_s in (("Port", -1.0), ("Stbd", 1.0)):
        piv_x = sx_s * 1.28
        piv = new_empty(f"RAFT_Canopy_{side_name}", raft_base, (piv_x, 0.0, 0.66))
        canopy_pivots.append((piv, sx_s))
        bm_can = bmesh.new()
        bm_tape = bmesh.new()

        # C2-smooth rounded superellipse rim (ZERO sharp vertical crease at av=0.5!)
        def base_rim_world(v):
            # v in [-1, 1] maps smoothly along the side arc from rear doorway (-1) through mid-side (0) to front doorway (+1)
            th = v * math.radians(66.0)
            ct, st = math.cos(th), math.sin(th)
            p_exp = 2.6
            den = (abs(ct) ** p_exp + abs(st) ** p_exp) ** (1.0 / p_exp)
            x = sx_s * 1.40 * (ct / den)
            y = 1.22 * (st / den)
            return Vector((x, y, 0.64))

        def ridge_world(v):
            y = v * 0.78
            z = 1.84 - 0.14 * (v * v)
            return Vector((0.0, y, z))

        def canopy_pt_local(u, v):
            pb = base_rim_world(v)
            pr = ridge_world(v)
            ang = u * (math.pi * 0.5)
            fx = 1.0 - math.cos(ang)
            fz = math.sin(ang)
            wx = pb.x * (1.0 - fx) + pr.x * fx
            wy = pb.y * (1.0 - u ** 1.35) + pr.y * (u ** 1.35)
            wz = pb.z + (pr.z - pb.z) * fz
            return Vector((wx - piv_x, wy, wz - 0.66))

        n_u, n_v = 18, 28
        thick = 0.016
        outer_g, inner_g = [], []
        for iu in range(n_u + 1):
            u = iu / n_u
            o_row, i_row = [], []
            for iv in range(n_v + 1):
                v = -1.0 + 2.0 * (iv / n_v)
                po = canopy_pt_local(u, v)
                pu = canopy_pt_local(min(1.0, u + 0.02), v) - canopy_pt_local(max(0.0, u - 0.02), v)
                pv = canopy_pt_local(u, min(1.0, v + 0.02)) - canopy_pt_local(u, max(-1.0, v - 0.02))
                n_out = pu.cross(pv).normalized()
                if n_out.z < 0:
                    n_out = -n_out
                o_row.append(bm_can.verts.new(po))
                i_row.append(bm_can.verts.new(po - n_out * thick))
            outer_g.append(o_row)
            inner_g.append(i_row)

        for iu in range(n_u):
            for iv in range(n_v):
                qo = (outer_g[iu][iv], outer_g[iu + 1][iv], outer_g[iu + 1][iv + 1], outer_g[iu][iv + 1])
                qi = (inner_g[iu][iv], inner_g[iu][iv + 1], inner_g[iu + 1][iv + 1], inner_g[iu + 1][iv])
                bm_can.faces.new(qo if sx_s > 0 else tuple(reversed(qo)))
                bm_can.faces.new(qi if sx_s > 0 else tuple(reversed(qi)))
        for iu in range(n_u):
            for iv_e, flip in ((0, sx_s < 0), (n_v, sx_s > 0)):
                qe = (outer_g[iu][iv_e], inner_g[iu][iv_e], inner_g[iu + 1][iv_e], outer_g[iu + 1][iv_e])
                bm_can.faces.new(qe if not flip else tuple(reversed(qe)))
        for iv in range(n_v):
            for iu_e, flip in ((0, sx_s > 0), (n_u, sx_s < 0)):
                qe = (outer_g[iu_e][iv], inner_g[iu_e][iv], inner_g[iu_e][iv + 1], outer_g[iu_e][iv + 1])
                bm_can.faces.new(qe if not flip else tuple(reversed(qe)))

        # Inflatable orange arch support tube framing both fore (+1) and aft (-1) doorway edges + rolled-up door flap!
        for v_arch in (-1.0, 1.0):
            arch_pts = [canopy_pt_local(k / 14.0, v_arch) for k in range(15)]
            bm_add_pipe_curve(bm_can, arch_pts, 0.034, segs=10)
        # Welded fabric panel seam ribs across dome for authentic tensioned-tent structure
        for v_seam in (-0.36, 0.36):
            seam_pts = [canopy_pt_local(k / 12.0, v_seam) for k in range(13)]
            bm_add_pipe_curve(bm_can, seam_pts, 0.010, segs=6)

        # Paper-thin flush NARROW SOLAS reflective strips conformed tightly onto dome outer surface (ZERO shadow gap!)
        for (u0, u1, v0, v1) in ((0.36, 0.56, 0.24, 0.29), (0.62, 0.80, -0.14, -0.09), (0.42, 0.60, -0.46, -0.41)):
            bm_add_surface_patch(bm_tape, canopy_pt_local, u0, u1, v0, v1, nu=5, nv=5, offset_out=0.0014, thickness=0.0012, flip_norm=(sx_s > 0))

        # Top SOLAS Strobe Beacon parented directly to Stbd canopy apex so it rises locked to dome during 'inflate'!
        if sx_s > 0:
            bm_st_base = bmesh.new()
            bm_add_cyl(bm_st_base, (-piv_x, 0.0, 1.15), (-piv_x, 0.0, 1.22), 0.052, 0.044, segs=16)
            finalize_bmesh_object("RAFT_Canopy_Stbd_StrobeBase", bm_st_base, mat_web, piv, smooth_angle_deg=34.0)
            bm_add_cyl(bm_tape, (-piv_x, 0.0, 1.22), (-piv_x, 0.0, 1.285), 0.036, 0.026, segs=16)

        finalize_bmesh_object(f"RAFT_Canopy_{side_name}_Fabric", bm_can, mat_orange, piv, smooth_angle_deg=56.0, uv_scale=0.45)
        finalize_bmesh_object(f"RAFT_Canopy_{side_name}_SolasTape", bm_tape, mat_solas, piv, smooth_angle_deg=52.0)

    bm_far = bmesh.new()
    bm_add_cyl(bm_far, (0, 0, 0.0), (0, 0, 0.72), 1.55, 1.50, segs=8)
    bm_add_cyl(bm_far, (0, 0, 0.72), (0, 0, 1.82), 1.40, 0.30, segs=8)
    finalize_bmesh_object("LIFERAFT_Far", bm_far, mat_orange, root, smooth_angle_deg=45.0)

    # Embedded glTF 'inflate' Animation (0..75 frames @ 30fps = 2.5s)
    scene = bpy.context.scene
    scene.render.fps = 30
    scene.frame_start = 0
    scene.frame_end = 75

    def key(obj, frame, loc=None, rot_deg=None, scale=None):
        if loc is not None:
            obj.location = Vector(loc)
            obj.keyframe_insert(data_path="location", frame=frame)
        if rot_deg is not None:
            obj.rotation_euler = Euler([math.radians(a) for a in rot_deg], 'XYZ')
            obj.keyframe_insert(data_path="rotation_euler", frame=frame)
        if scale is not None:
            obj.scale = Vector(scale)
            obj.keyframe_insert(data_path="scale", frame=frame)

    # Ejected empty canister halves pop cleanly outward to port/starboard-aft flanks at waterline (ZERO doorway obstruction!)
    key(cap_top, 0, loc=(0.0, 0.0, 0.36), rot_deg=(0, 0, 0))
    key(cap_top, 12, loc=(1.45, -0.30, 0.55), rot_deg=(24, 18, 12))
    key(cap_top, 28, loc=(2.45, -0.55, 0.02), rot_deg=(12, 8, 22))
    key(cap_top, 75, loc=(2.65, -0.60, -0.02), rot_deg=(10, 6, 24))

    key(cap_bot, 0, loc=(0.0, 0.0, 0.36), rot_deg=(0, 0, 0))
    key(cap_bot, 12, loc=(-1.45, -0.30, 0.45), rot_deg=(-22, -16, -10))
    key(cap_bot, 28, loc=(-2.45, -0.55, 0.02), rot_deg=(-12, -8, -18))
    key(cap_bot, 75, loc=(-2.65, -0.60, -0.02), rot_deg=(-10, -6, -20))

    key(raft_base, 0, loc=(0, 0, 0.30), scale=(0.12, 0.12, 0.12))
    key(raft_base, 6, loc=(0, 0, 0.25), scale=(0.18, 0.18, 0.16))
    key(raft_base, 24, loc=(0, 0, 0.05), scale=(0.78, 0.78, 0.65))
    key(raft_base, 40, loc=(0, 0, 0.0), scale=(1.0, 1.0, 1.0))
    key(raft_base, 75, loc=(0, 0, 0.0), scale=(1.0, 1.0, 1.0))

    for (piv, sx_s) in canopy_pivots:
        key(piv, 0, rot_deg=(0, 0, 0), scale=(1.0, 0.90, 0.06))
        key(piv, 34, rot_deg=(0, 0, 0), scale=(1.0, 0.94, 0.12))
        key(piv, 54, rot_deg=(0, 0, 0), scale=(1.0, 0.98, 0.62))
        key(piv, 72, rot_deg=(0, 0, 0), scale=(1.0, 1.0, 1.0))
        key(piv, 75, rot_deg=(0, 0, 0), scale=(1.0, 1.0, 1.0))

    for obj in (cap_top, cap_bot, raft_base, canopy_pivots[0][0], canopy_pivots[1][0]):
        if obj.animation_data and obj.animation_data.action:
            obj.animation_data.action.name = "inflate"

    scene.frame_set(75)

    export_and_render(
        "liferaft", os.path.join(out_dir, "liferaft_inflated.gltf"),
        radius=5.2, center=(0.0, 0.0, 0.62),
        raft_anim_mid_frame=50
    )


# ==============================================================================
#  4. INCLINED DUAL-CANISTER LIFERAFT DECK RACK (CURVED SADDLES + CLEVIS LINKAGE)
# ==============================================================================

def bm_add_curved_saddle(bm_steel, bm_pad, x_pos, y_center, z_rail, slope_rad, r_can=0.355):
    """Sculpts a real contoured concave curved steel cradle saddle + fitted neoprene rubber pad
    matching the exact cylindrical canister radius (ZERO blocky cubes!)."""
    n_arc = 10
    ang_span = math.radians(34.0)  # ±34 deg concave cradle arc
    w_steel = 0.072
    w_pad = 0.064
    # Center of canister sitting tangent to inclined rail
    c_can = Vector((x_pos, y_center, z_rail)) + Vector((0, math.sin(slope_rad), math.cos(slope_rad))) * (r_can + 0.040)

    def arc_pt(a, r_off):
        # Local arc around canister bottom in sloped plane
        ang_w = -math.pi * 0.5 + slope_rad + a
        return Vector((x_pos, c_can.y + math.cos(ang_w) * (r_can + r_off), c_can.z + math.sin(ang_w) * (r_can + r_off)))

    # Extruded curved steel saddle cradle resting solidly on rail
    pts_top = [arc_pt(-ang_span + 2.0 * ang_span * (i / n_arc), 0.014) for i in range(n_arc + 1)]
    pts_bot = [Vector((x_pos, p.y, z_rail + 0.010 - (p.y - y_center) * math.tan(slope_rad))) for p in pts_top]
    for side_x in (-w_steel * 0.5, w_steel * 0.5):
        pass
    v_tl = [bm_steel.verts.new(Vector((x_pos - w_steel * 0.5, p.y, p.z))) for p in pts_top]
    v_tr = [bm_steel.verts.new(Vector((x_pos + w_steel * 0.5, p.y, p.z))) for p in pts_top]
    v_bl = [bm_steel.verts.new(Vector((x_pos - w_steel * 0.5, p.y, p.z))) for p in pts_bot]
    v_br = [bm_steel.verts.new(Vector((x_pos + w_steel * 0.5, p.y, p.z))) for p in pts_bot]
    for i in range(n_arc):
        bm_steel.faces.new((v_tl[i], v_tr[i], v_tr[i + 1], v_tl[i + 1]))
        bm_steel.faces.new((v_bl[i], v_bl[i + 1], v_br[i + 1], v_br[i]))
        bm_steel.faces.new((v_bl[i], v_tl[i], v_tl[i + 1], v_bl[i + 1]))
        bm_steel.faces.new((v_br[i], v_br[i + 1], v_tr[i + 1], v_tr[i]))
    bm_steel.faces.new((v_bl[0], v_br[0], v_tr[0], v_tl[0]))
    bm_steel.faces.new((v_bl[-1], v_tl[-1], v_tr[-1], v_br[-1]))

    # Fitted curved neoprene rubber liner pad sitting snugly inside the steel saddle!
    pad_pts = [arc_pt(-ang_span * 0.92 + 1.84 * ang_span * (i / n_arc), 0.004) for i in range(n_arc + 1)]
    p_tl = [bm_pad.verts.new(Vector((x_pos - w_pad * 0.5, p.y, p.z))) for p in pad_pts]
    p_tr = [bm_pad.verts.new(Vector((x_pos + w_pad * 0.5, p.y, p.z))) for p in pad_pts]
    p_bl = [bm_pad.verts.new(Vector((x_pos - w_pad * 0.5, p.y, p.z - 0.014))) for p in pad_pts]
    p_br = [bm_pad.verts.new(Vector((x_pos + w_pad * 0.5, p.y, p.z - 0.014))) for p in pad_pts]
    for i in range(n_arc):
        bm_pad.faces.new((p_tl[i], p_tr[i], p_tr[i + 1], p_tl[i + 1]))
        bm_pad.faces.new((p_bl[i], p_tl[i], p_tl[i + 1], p_bl[i + 1]))
        bm_pad.faces.new((p_br[i], p_br[i + 1], p_tr[i + 1], p_tr[i]))
    bm_pad.faces.new((p_bl[0], p_br[0], p_tr[0], p_tl[0]))
    bm_pad.faces.new((p_bl[-1], p_tl[-1], p_tr[-1], p_br[-1]))


def build_liferaft_rack():
    print("\n=== Building Naval Warship Liferaft Capsule Deck Rack (AAA Overhaul) ===")
    reset_scene()
    out_dir = os.path.join(ASSETS_PROPS, "liferaft_rack")
    tex_dir = os.path.join(out_dir, "textures")

    paint_paths = prepare_naval_paint_pbr(tex_dir, "rack", target_rgb=(0.56, 0.59, 0.63), seed_base=5501)
    mat_paint = make_pbr_mat("Rack_Paint", *paint_paths, normal_strength=0.22)
    mat_rub = make_solid_mat("Rack_NeoprenePad", (0.10, 0.105, 0.115), metallic=0.02, roughness=0.78)
    mat_stl = make_solid_mat("Rack_Stainless", (0.76, 0.79, 0.82), metallic=0.88, roughness=0.24)
    mat_red = make_solid_mat("Rack_ReleaseRed", (0.76, 0.14, 0.10), metallic=0.10, roughness=0.34, coat=0.6)

    root = new_empty("PROP")
    main = new_empty("PROP_Main", root)

    bm_p = bmesh.new()
    bm_rub = bmesh.new()
    bm_stl = bmesh.new()
    bm_red = bmesh.new()

    SLOPE = math.radians(22.0)
    Z_MID = 0.58

    def rail_z(y):
        return Z_MID - y * math.tan(SLOPE)

    # 1. Bolted Stanchions + Welded Gussets + Clean Non-Clipping Diagonal Braces
    for sx in (-0.54, 0.54):
        for sy in (-0.76, 0.76):
            zh = rail_z(sy)
            bm_add_box(bm_p, (sx, sy, 0.015), (0.18, 0.18, 0.030), bevel=0.005)
            for bx in (-0.062, 0.062):
                for by in (-0.062, 0.062):
                    bm_add_cyl(bm_stl, (sx + bx, sy + by, 0.030), (sx + bx, sy + by, 0.048), 0.008, 0.008, segs=6)
            bm_add_box(bm_p, (sx, sy, zh * 0.5), (0.068, 0.068, zh), bevel=0.008)
            in_y = -1.0 if sy > 0 else 1.0
            bm_add_box(bm_p, (sx, sy + in_y * 0.065, 0.075), (0.020, 0.080, 0.080), rot_euler=(0.785, 0, 0), bevel=0.004)
        # Clean lower horizontal tie-bar + single diagonal compression strut (ZERO interpenetrating X-clash!)
        bm_add_box(bm_p, (sx, 0.0, 0.14), (0.044, 1.46, 0.044), bevel=0.006)
        bm_add_cyl(bm_p, (sx, 0.72, 0.16), (sx, -0.72, rail_z(-0.72) - 0.06), 0.020, 0.020, segs=10)

    for sy in (-0.76, 0.76):
        bm_add_box(bm_p, (0.0, sy, 0.14), (1.02, 0.046, 0.046), bevel=0.006)
        bm_add_box(bm_p, (0.0, sy, rail_z(sy) - 0.05), (1.02, 0.052, 0.052), bevel=0.006)

    # 2. Twin Inclined Steel Launch Rails (cleanly mitered flush inside uprights!) + 4 Gusseted Curved Saddles + Padeyes!
    for sx in (-0.54, 0.54):
        p_back = Vector((sx, -0.73, rail_z(-0.73)))
        p_front = Vector((sx, 0.76, rail_z(0.76)))
        mid = (p_back + p_front) * 0.5
        length = (p_front - p_back).length
        bm_add_box(bm_p, mid, (0.074, length, 0.066), rot_euler=(-SLOPE, 0, 0), bevel=0.008)
        for by in (-0.38, 0.34):
            bm_add_curved_saddle(bm_p, bm_rub, sx, by, rail_z(by), SLOPE, r_can=0.355)
            # Welded stainless lashing padeye D-ring on outer rail flank for canister strap retention
            s_out = 1.0 if sx > 0 else -1.0
            bm_add_hollow_tube(bm_stl, (sx + s_out * 0.042, by, rail_z(by)), (sx + s_out * 0.058, by, rail_z(by)), 0.024, 0.014, segs=14)

    # 3. Mitered Rear Stop Frame (flush welded onto rear uprights)
    z_rear = rail_z(-0.76)
    for sx in (-0.54, 0.54):
        bm_add_box(bm_p, (sx, -0.76, z_rear + 0.17), (0.064, 0.064, 0.34), bevel=0.008)
    bm_add_box(bm_p, (0.0, -0.76, z_rear + 0.34), (1.14, 0.056, 0.056), bevel=0.008)

    # 4. Clevis-Hinged Forward Drop-Gate (cleanly clear of front cradle!) + Cranked Release Handle + Bracketed HRU!
    z_front = rail_z(0.76)
    for sx in (-0.54, 0.54):
        for dx_e in (-0.036, 0.036):
            bm_add_box(bm_stl, (sx + dx_e, 0.82, z_front + 0.02), (0.018, 0.075, 0.068), bevel=0.005)
        bm_add_box(bm_p, (sx, 0.84, z_front + 0.17), (0.046, 0.046, 0.28), bevel=0.006)
    bm_add_cyl(bm_stl, (-0.61, 0.84, z_front + 0.03), (0.63, 0.84, z_front + 0.03), 0.016, 0.016, segs=12)
    bm_add_box(bm_p, (0.0, 0.84, z_front + 0.29), (1.12, 0.046, 0.046), bevel=0.006)
    # Release-bar latch hooks on front gate
    for hx in (-0.28, 0.28):
        bm_add_box(bm_stl, (hx, 0.84, z_front + 0.06), (0.024, 0.055, 0.065), bevel=0.004)

    # Starboard Manual Release Pelican-Hook Lever (flanged housing + cranked collar + grip handle!)
    bm_add_box(bm_stl, (0.62, 0.80, z_front + 0.02), (0.065, 0.095, 0.095), bevel=0.008)
    bm_add_cyl(bm_stl, (0.64, 0.80, z_front + 0.03), (0.68, 0.74, z_front + 0.17), 0.013, 0.013, segs=10)
    bm_add_cyl(bm_stl, (0.675, 0.745, z_front + 0.16), (0.685, 0.735, z_front + 0.185), 0.022, 0.022, segs=12)
    bm_add_cyl(bm_red, (0.685, 0.735, z_front + 0.185), (0.72, 0.67, z_front + 0.33), 0.020, 0.018, segs=14)

    # Port Bracketed Hammar HRU + Stainless Mounting Plate + Trip Linkage Cable to Drop-Gate Shaft!
    bm_add_box(bm_stl, (-0.60, 0.76, z_front - 0.04), (0.065, 0.09, 0.12), bevel=0.005)
    bm_add_cyl(bm_red, (-0.62, 0.76, z_front - 0.04), (-0.68, 0.76, z_front - 0.04), 0.042, 0.040, segs=20)
    bm_add_cyl(bm_stl, (-0.68, 0.76, z_front - 0.04), (-0.695, 0.76, z_front - 0.04), 0.024, 0.022, segs=14)
    bm_add_pipe_curve(bm_stl, [(-0.64, 0.76, z_front), (-0.63, 0.80, z_front + 0.04), (-0.59, 0.81, z_front + 0.04)], 0.007, segs=8)

    finalize_bmesh_object("PROP_Main_Frame", bm_p, mat_paint, main, smooth_angle_deg=34.0, uv_scale=0.45)
    finalize_bmesh_object("PROP_Main_Pads", bm_rub, mat_rub, main, smooth_angle_deg=34.0)
    finalize_bmesh_object("PROP_Main_Hardware", bm_stl, mat_stl, main, smooth_angle_deg=32.0)
    finalize_bmesh_object("PROP_Main_Release", bm_red, mat_red, main, smooth_angle_deg=34.0)

    bm_far = bmesh.new()
    bm_add_box(bm_far, (0.0, 0.0, 0.42), (1.42, 1.64, 0.72))
    finalize_bmesh_object("PROP_Far", bm_far, mat_paint, root, smooth_angle_deg=45.0)

    export_and_render(
        "liferaft_rack", os.path.join(out_dir, "liferaft_rack.gltf"),
        radius=2.85, center=(0.0, 0.0, 0.55)
    )


# ==============================================================================
#  CYCLES 3D UV2 AO BAKE, GLTF EXPORT & 4-VIEW VERIFICATION RENDERS
# ==============================================================================

def wire_uv2_ao_to_material(mat, ao_img):
    nt = mat.node_tree
    uv1 = None
    for node in list(nt.nodes):
        if node.type == 'TEX_IMAGE' and node.name != "AO_BAKE":
            if uv1 is None:
                uv1 = nt.nodes.new("ShaderNodeUVMap")
                uv1.uv_map = "UVMap"
            if not node.inputs["Vector"].is_linked:
                nt.links.new(uv1.outputs["UV"], node.inputs["Vector"])
        elif node.type == 'NORMAL_MAP':
            node.uv_map = "UVMap"
        elif node.type == 'GROUP' and node.node_tree and node.node_tree.name == "glTF Material Output":
            nt.nodes.remove(node)

    ao_node = nt.nodes.get("AO_BAKE")
    if ao_node is None:
        ao_node = nt.nodes.new("ShaderNodeTexImage")
        ao_node.name = "AO_BAKE"
    ao_node.image = ao_img
    ao_node.image.colorspace_settings.name = 'Non-Color'

    uv2 = nt.nodes.new("ShaderNodeUVMap")
    uv2.uv_map = "UV2"
    nt.links.new(uv2.outputs["UV"], ao_node.inputs["Vector"])

    gltf_grp = bpy.data.node_groups.get("glTF Material Output")
    if gltf_grp is None:
        gltf_grp = bpy.data.node_groups.new("glTF Material Output", "ShaderNodeTree")
        gltf_grp.interface.new_socket(name="Occlusion", in_out='INPUT', socket_type='NodeSocketFloat')
    gnode = nt.nodes.new("ShaderNodeGroup")
    gnode.node_tree = gltf_grp
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(ao_node.outputs["Color"], sep.inputs["Color"])
    nt.links.new(sep.outputs["Red"], gnode.inputs["Occlusion"])


def bake_3d_uv2_ao(asset_name, tex_dir, size=1024, samples=32):
    os.makedirs(tex_dir, exist_ok=True)
    ao_path = os.path.join(tex_dir, f"{asset_name}_ao.png")

    lod0_meshes = [
        o for o in bpy.context.scene.objects
        if o.type == 'MESH' and not o.name.endswith("_Far")
    ]
    if not lod0_meshes:
        return None

    for o in bpy.context.scene.objects:
        if o.type == 'MESH' and o.name.endswith("_Far"):
            o.hide_render = True
            o.hide_viewport = True

    bpy.ops.object.select_all(action='DESELECT')
    for o in lod0_meshes:
        if not o.data.uv_layers:
            o.data.uv_layers.new(name="UVMap")
        if "UV2" not in o.data.uv_layers:
            o.data.uv_layers.new(name="UV2")
        o.data.uv_layers.active = o.data.uv_layers["UV2"]
        o.select_set(True)
    bpy.context.view_layer.objects.active = lod0_meshes[0]

    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66.0), island_margin=0.018, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
    bpy.ops.uv.pack_islands(margin=0.015, rotate=True)
    bpy.ops.object.mode_set(mode='OBJECT')

    ao_img = bpy.data.images.new(f"{asset_name}_ao", width=size, height=size, alpha=False)
    ao_img.colorspace_settings.name = 'Non-Color'
    ao_img.generated_color = (1.0, 1.0, 1.0, 1.0)

    mats_used = []
    for o in lod0_meshes:
        for slot in o.material_slots:
            if slot.material and slot.material not in mats_used:
                mats_used.append(slot.material)

    for mat in mats_used:
        nt = mat.node_tree
        ao_node = nt.nodes.new("ShaderNodeTexImage")
        ao_node.name = "AO_BAKE"
        ao_node.image = ao_img
        for n in nt.nodes:
            n.select = False
        ao_node.select = True
        nt.nodes.active = ao_node

    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = samples
    scene.cycles.use_adaptive_sampling = True
    scene.cycles.use_denoising = False
    scene.render.bake.margin = 4
    scene.render.bake.use_clear = True
    try:
        prefs = bpy.context.preferences.addons['cycles'].preferences
        for dev_type in ('OPTIX', 'CUDA'):
            try:
                prefs.compute_device_type = dev_type
                prefs.get_devices()
                if any(d.type == dev_type for d in prefs.devices):
                    for d in prefs.devices:
                        d.use = (d.type == dev_type)
                    scene.cycles.device = 'GPU'
                    break
            except Exception:
                pass
    except Exception:
        scene.cycles.device = 'CPU'

    bpy.ops.object.bake(type='AO')

    ao_img.filepath_raw = ao_path
    ao_img.file_format = 'PNG'
    ao_img.save()

    for mat in mats_used:
        wire_uv2_ao_to_material(mat, ao_img)

    for o in lod0_meshes:
        o.data.uv_layers.active = o.data.uv_layers["UVMap"]
        o.data.uv_layers["UVMap"].active_render = True

    for o in bpy.context.scene.objects:
        if o.type == 'MESH' and o.name.endswith("_Far"):
            o.hide_render = False
            o.hide_viewport = False

    print(f"  Baked 3D UV2 AO ({size}x{size}, {samples} spp) -> {ao_path}")
    return ao_img


def preview_multiply_ao_in_eevee(ao_img, factor=0.45):
    if ao_img is None:
        return
    for mat in bpy.data.materials:
        if not mat.use_nodes:
            continue
        nt = mat.node_tree
        bsdf = next((n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'), None)
        ao_node = nt.nodes.get("AO_BAKE")
        if bsdf is None or ao_node is None:
            continue
        bc = bsdf.inputs["Base Color"]
        mix = nt.nodes.new("ShaderNodeMix")
        mix.data_type = 'RGBA'
        mix.blend_type = 'MULTIPLY'
        mix.inputs["Factor"].default_value = factor
        if bc.is_linked:
            src_sock = bc.links[0].from_socket
            nt.links.remove(bc.links[0])
            nt.links.new(src_sock, mix.inputs["A"])
        else:
            mix.inputs["A"].default_value = tuple(bc.default_value)
        nt.links.new(ao_node.outputs["Color"], mix.inputs["B"])
        nt.links.new(mix.outputs["Result"], bc)


def setup_studio_scene():
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 960
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.look = 'AgX - Punchy'
    scene.view_settings.exposure = 0.05

    world = bpy.data.worlds.new("StudioWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.30, 0.34, 0.40, 1.0)
        bg.inputs["Strength"].default_value = 0.90

    for name, energy, rot, size in [
        ("KeySun", 3.6, (math.radians(48), math.radians(15), math.radians(-35)), 1.8),
        ("FillSun", 1.3, (math.radians(65), math.radians(-10), math.radians(140)), 5.0),
        ("RimSun", 1.6, (math.radians(30), 0.0, math.radians(-150)), 2.2),
    ]:
        ldata = bpy.data.lights.new(name, type='SUN')
        ldata.energy = energy
        ldata.angle = math.radians(size)
        lobj = bpy.data.objects.new(name, ldata)
        lobj.rotation_euler = Euler(rot, 'XYZ')
        scene.collection.objects.link(lobj)

    cam_data = bpy.data.cameras.new("RenderCam")
    cam_obj = bpy.data.objects.new("RenderCam", cam_data)
    scene.collection.objects.link(cam_obj)
    scene.camera = cam_obj
    return cam_obj


def point_camera(cam_obj, loc, target, ortho=False, ortho_scale=3.0, lens=50.0):
    cam_obj.location = Vector(loc)
    direction = Vector(target) - Vector(loc)
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    cam_obj.data.type = 'ORTHO' if ortho else 'PERSP'
    cam_obj.data.ortho_scale = ortho_scale
    cam_obj.data.lens = lens


def count_tris():
    lod0, far = 0, 0
    deps = bpy.context.evaluated_depsgraph_get()
    for o in bpy.context.scene.objects:
        if o.type != 'MESH':
            continue
        ev = o.evaluated_get(deps)
        m = ev.to_mesh()
        m.calc_loop_triangles()
        n = len(m.loop_triangles)
        ev.to_mesh_clear()
        if o.name.endswith("_Far"):
            far += n
        else:
            lod0 += n
    return lod0, far


def set_hierarchy_hidden(obj, hidden):
    obj.hide_render = hidden
    obj.hide_viewport = hidden
    for c in obj.children:
        set_hierarchy_hidden(c, hidden)


def export_and_render(asset_name, gltf_path, radius, center, canister_split=None, raft_anim_mid_frame=None):
    tex_dir = os.path.join(os.path.dirname(gltf_path), "textures")
    ao_img = bake_3d_uv2_ao(asset_name, tex_dir, size=1024, samples=32)

    lod0_tris, far_tris = count_tris()
    print(f"  Exporting {gltf_path} — LOD0: {lod0_tris:,} tris | Far LOD: {far_tris:,} tris")

    os.makedirs(os.path.dirname(gltf_path), exist_ok=True)
    bpy.ops.export_scene.gltf(
        filepath=gltf_path,
        export_format='GLTF_SEPARATE',
        export_texture_dir="textures",
        export_yup=True,
        export_apply=True,
        export_normals=True,
        export_tangents=False,
        export_materials='EXPORT',
        export_extras=True,
        export_animations=(raft_anim_mid_frame is not None),
    )

    preview_multiply_ao_in_eevee(ao_img, factor=0.45)

    for o in bpy.context.scene.objects:
        if o.type == 'MESH' and o.name.endswith("_Far"):
            o.hide_render = True
            o.hide_viewport = True

    cam = setup_studio_scene()
    cx, cy, cz = center
    scene = bpy.context.scene

    views = [
        (f"{asset_name}_1_front34.png", (cx + radius * 0.78, cy + radius * 0.82, cz + radius * 0.36), False, radius * 1.15, 48.0, "default"),
        (f"{asset_name}_2_alt34.png", (cx - radius * 0.78, cy - radius * 0.80, cz + radius * 0.42), False, radius * 1.15, 48.0, "alt"),
        (f"{asset_name}_3_ortho_side.png", (cx + radius * 1.55, cy, cz), True, radius * 1.25, 50.0, "default"),
        (f"{asset_name}_4_ortho_front.png", (cx, cy + radius * 1.55, cz), True, radius * 1.25, 50.0, "default"),
    ]

    for fname, loc, is_ortho, oscale, lens, mode in views:
        if canister_split is not None:
            top_h, bot_h, st_obj, cr_obj = canister_split
            if mode == "alt":
                top_h.location = Vector((0.0, 0.42, 0.56))
                top_h.rotation_euler = Euler((math.radians(36), 0, 0), 'XYZ')
                bot_h.location = Vector((0.0, -0.34, 0.32))
                bot_h.rotation_euler = Euler((math.radians(-16), 0, 0), 'XYZ')
                set_hierarchy_hidden(st_obj, True)
                set_hierarchy_hidden(cr_obj, True)
            else:
                top_h.location = Vector((0.0, 0.0, 0.44))
                top_h.rotation_euler = Euler((0, 0, 0), 'XYZ')
                bot_h.location = Vector((0.0, 0.0, 0.44))
                bot_h.rotation_euler = Euler((0, 0, 0), 'XYZ')
                set_hierarchy_hidden(st_obj, False)
                set_hierarchy_hidden(cr_obj, False)
        if raft_anim_mid_frame is not None:
            scene.frame_set(raft_anim_mid_frame if mode == "alt" else 75)
        point_camera(cam, loc, center, ortho=is_ortho, ortho_scale=oscale, lens=lens)
        scene.render.filepath = os.path.join(RENDER_DIR, fname)
        bpy.ops.render.render(write_still=True)


def main():
    argv = sys.argv
    only = None
    if "--only" in argv:
        idx = argv.index("--only")
        if idx + 1 < len(argv):
            only = argv[idx + 1].lower()

    if only in (None, "lifeboat"):
        build_lifeboat()
    if only in (None, "canister", "liferaft_canister"):
        build_liferaft_canister()
    if only in (None, "liferaft", "liferaft_inflated", "raft"):
        build_liferaft_inflated()
    if only in (None, "rack", "liferaft_rack"):
        build_liferaft_rack()

    print("\nALL AAA OVERHAUL SURVIVAL / LIFERAFT SET ASSETS BUILT, AO-BAKED & RENDERED SUCCESSFULLY.")


if __name__ == "__main__":
    main()
