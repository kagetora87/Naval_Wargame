"""Shared procedural PBR textures, bmesh builders, and Cycles studio setup for
Naval Shipyard Drydock & Slipway Pack (tools/blender/shipyard/).
"""
import os
import math
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

REPO_ROOT = r"D:\Naval Wargame"
OUT_DIR = os.path.join(REPO_ROOT, "assets", "buildings", "shipyard")
TEX_DIR = os.path.join(OUT_DIR, "textures")
ARTIFACT_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"


def _fbm(h, w, freqs=(4, 12, 32, 80), weights=(0.45, 0.28, 0.17, 0.10), seed=42):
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
        interp = (c00 * (1 - sx) + c10 * sx) * (1 - sy) + (c01 * (1 - sx) + c11 * sx) * sy
        out += interp * wt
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


def ensure_shipyard_textures(force=False):
    os.makedirs(TEX_DIR, exist_ok=True)
    specs = [
        ("concrete_dock", 512, 401),
        ("concrete_wet", 512, 402),
        ("cladding_bluegrey", 512, 403),
        ("steel_caisson", 512, 404),
        ("timber_keel", 512, 405),
        ("rubble_scorched", 512, 406),
    ]
    paths = {}
    for name, sz, seed in specs:
        p_alb = os.path.join(TEX_DIR, f"{name}_albedo.png")
        p_nrm = os.path.join(TEX_DIR, f"{name}_normal.png")
        p_orm = os.path.join(TEX_DIR, f"{name}_orm.png")
        paths[name] = (p_alb, p_nrm, p_orm)
        if not force and os.path.exists(p_alb) and os.path.exists(p_nrm) and os.path.exists(p_orm):
            continue

        yy = np.linspace(0, 1, sz, endpoint=False)[:, None]
        xx = np.linspace(0, 1, sz, endpoint=False)[None, :]
        n1 = _fbm(sz, sz, (4, 12, 36, 96), (0.35, 0.30, 0.20, 0.15), seed=seed)
        n2 = _fbm(sz, sz, (16, 48, 128), (0.40, 0.35, 0.25), seed=seed + 50)
        # Directional vertical streak noise (stretched vertically)
        n_v = _fbm(sz, sz, (2, 6, 18), (0.50, 0.30, 0.20), seed=seed + 99)
        streak = np.clip((n_v[:, ::4] if sz >= 4 else n_v), 0.0, 1.0)
        streak = np.repeat(streak, 4, axis=1)[:, :sz]

        if name == "concrete_dock":
            # Realistic poured marine concrete: subtle expansion joints + formwork tie-holes + vertical rain streaks
            sx = np.broadcast_to((np.abs((xx * 2.0) % 1.0) < 0.006).astype(np.float32), (sz, sz))
            sy = np.broadcast_to((np.abs((yy * 2.0) % 1.0) < 0.006).astype(np.float32), (sz, sz))
            seam = np.maximum(sx, sy)
            # Subtle formwork tie holes
            tx = ((xx * 8.0) % 1.0) - 0.5
            ty = ((yy * 4.0) % 1.0) - 0.5
            tie_hole = (np.sqrt(tx * tx + ty * ty) < 0.035).astype(np.float32) * 0.18
            v = 0.58 + (n1 - 0.5) * 0.12 + (n2 - 0.5) * 0.06 - seam * 0.09 - tie_hole - streak * 0.05
            alb = np.stack([v * 1.00, v * 0.99, v * 0.96], axis=-1)
            h_map = n2 * 0.45 - seam * 0.55 - tie_hole * 0.5
            rough = np.clip(0.84 + (n1 - 0.5) * 0.14, 0.66, 0.96)
            metal = np.zeros_like(rough)
            ao = np.clip(0.90 - seam * 0.22 - tie_hole * 0.4, 0.52, 1.0)
            nrm = _height_to_normal(h_map, 2.2)

        elif name == "concrete_wet":
            # Damp tidal marine concrete with algae fouling & wet sheen
            algae = np.clip((n1 - 0.42) * 1.9 + streak * 0.22, 0.0, 0.72)
            v = 0.36 + (n2 - 0.5) * 0.10
            r = v * (1.0 - algae * 0.42)
            g = v * (1.0 + algae * 0.14)
            b = v * (1.0 - algae * 0.34)
            alb = np.stack([r, g, b], axis=-1)
            h_map = n1 * 0.45 + n2 * 0.55
            rough = np.clip(0.48 + (n2 - 0.5) * 0.22, 0.26, 0.80)
            metal = np.zeros_like(rough)
            ao = np.clip(0.84 + (n2 - 0.5) * 0.20, 0.48, 1.0)
            nrm = _height_to_normal(h_map, 3.0)

        elif name == "cladding_bluegrey":
            # Crisp 48-rib industrial trapezoidal steel cladding with directional vertical rust streaks at lap seams
            rib = 0.5 + 0.5 * np.sin(xx * 48.0 * 2.0 * math.pi)
            rib_sq = np.broadcast_to(np.clip((rib - 0.5) * 3.5 + 0.5, 0.0, 1.0), (sz, sz))
            lap_y = np.broadcast_to(((yy * 3.0) % 1.0), (sz, sz))
            lap_seam = (lap_y < 0.015).astype(np.float32)
            # Directional rust weeping downward from horizontal sheet lap seams
            weep = np.clip(1.0 - lap_y * 4.5, 0.0, 1.0) * np.clip((streak - 0.48) * 2.8, 0.0, 1.0)
            rust = np.clip(weep * 0.70 + lap_seam * 0.30, 0.0, 0.62)
            r = (0.33 + (n2 - 0.5) * 0.04 - (1.0 - rib_sq) * 0.06) * (1.0 - rust) + 0.36 * rust
            g = (0.38 + (n2 - 0.5) * 0.04 - (1.0 - rib_sq) * 0.06) * (1.0 - rust) + 0.20 * rust
            b = (0.44 + (n2 - 0.5) * 0.04 - (1.0 - rib_sq) * 0.06) * (1.0 - rust) + 0.13 * rust
            alb = np.stack([r, g, b], axis=-1)
            h_map = rib_sq * 0.85 + n2 * 0.10 - lap_seam * 0.35
            rough = np.clip(0.48 + rust * 0.36, 0.32, 0.90)
            metal = np.clip(0.60 * (1.0 - rust * 0.72), 0.12, 0.65)
            ao = np.clip(0.84 + rib_sq * 0.16 - lap_seam * 0.25, 0.58, 1.0)
            nrm = _height_to_normal(h_map, 3.6)

        elif name == "steel_caisson":
            # Riveted naval drydock steel caisson plating with vertical rust drips
            rust = np.clip((streak - 0.50) * 1.9 + (n1 - 0.58) * 1.2, 0.0, 0.55)
            v = 0.28 + (n2 - 0.5) * 0.08
            r = v * 0.95 * (1.0 - rust) + 0.38 * rust
            g = v * 0.98 * (1.0 - rust) + 0.19 * rust
            b = v * 1.04 * (1.0 - rust) + 0.13 * rust
            alb = np.stack([r, g, b], axis=-1)
            h_map = n1 * 0.4 + n2 * 0.6
            rough = np.clip(0.50 + rust * 0.34, 0.32, 0.88)
            metal = np.clip(0.72 * (1.0 - rust * 0.65), 0.18, 0.76)
            ao = np.clip(0.86 + (n2 - 0.5) * 0.20, 0.55, 1.0)
            nrm = _height_to_normal(h_map, 2.2)

        elif name == "timber_keel":
            v = 0.32 + (n1 - 0.5) * 0.10 + (n2 - 0.5) * 0.06
            alb = np.stack([v * 1.15, v * 0.90, v * 0.62], axis=-1)
            h_map = n1 * 0.4 + n2 * 0.6
            rough = np.clip(0.86 + (n2 - 0.5) * 0.12, 0.70, 0.98)
            metal = np.zeros_like(rough)
            ao = np.clip(0.84 + (n2 - 0.5) * 0.22, 0.50, 1.0)
            nrm = _height_to_normal(h_map, 3.2)

        else:  # rubble_scorched
            v = 0.18 + n1 * 0.12 + (n2 - 0.5) * 0.08
            alb = np.stack([v * 1.05, v * 0.96, v * 0.88], axis=-1)
            h_map = n1 * 0.5 + n2 * 0.5
            rough = np.clip(0.92 + (n2 - 0.5) * 0.1, 0.80, 1.0)
            metal = np.zeros_like(rough)
            ao = np.clip(0.75 + (n1 - 0.5) * 0.3, 0.40, 1.0)
            nrm = _height_to_normal(h_map, 4.0)

        orm = np.stack([ao, rough, metal], axis=-1)
        _save_png(p_alb, alb)
        _save_png(p_nrm, nrm)
        _save_png(p_orm, orm)
    return paths


def _make_pbr_mat(name, tex_tuple=None, base_color=(0.5, 0.5, 0.5, 1.0), metallic=0.0, roughness=0.5,
                  emission_color=None, emission_strength=0.0, uv_scale=(1.0, 1.0)):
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
        mp = nt.nodes.new("ShaderNodeMapping")
        mp.inputs["Scale"].default_value = (uv_scale[0], uv_scale[1], 1.0)
        nt.links.new(tc.outputs["UV"], mp.inputs["Vector"])

        t_alb = nt.nodes.new("ShaderNodeTexImage")
        t_alb.image = bpy.data.images.load(p_alb, check_existing=True)
        nt.links.new(mp.outputs["Vector"], t_alb.inputs["Vector"])
        nt.links.new(t_alb.outputs["Color"], bsdf.inputs["Base Color"])

        t_nrm = nt.nodes.new("ShaderNodeTexImage")
        t_nrm.image = bpy.data.images.load(p_nrm, check_existing=True)
        t_nrm.image.colorspace_settings.name = 'Non-Color'
        nt.links.new(mp.outputs["Vector"], t_nrm.inputs["Vector"])
        nmap = nt.nodes.new("ShaderNodeNormalMap")
        nmap.inputs["Strength"].default_value = 0.85
        nt.links.new(t_nrm.outputs["Color"], nmap.inputs["Color"])
        nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])

        t_orm = nt.nodes.new("ShaderNodeTexImage")
        t_orm.image = bpy.data.images.load(p_orm, check_existing=True)
        t_orm.image.colorspace_settings.name = 'Non-Color'
        nt.links.new(mp.outputs["Vector"], t_orm.inputs["Vector"])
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


def get_shipyard_materials(force_textures=False):
    tp = ensure_shipyard_textures(force=force_textures)
    skylight_mat = _make_pbr_mat("Mat_Skylight_Frosted", base_color=(0.56, 0.68, 0.76, 1.0), metallic=0.05, roughness=0.26)
    # Set subtle translucency/transmission in Principled BSDF (Blender 5.2)
    for n in skylight_mat.node_tree.nodes:
        if n.type == 'BSDF_PRINCIPLED':
            if "Transmission Weight" in n.inputs:
                n.inputs["Transmission Weight"].default_value = 0.42
            if "Alpha" in n.inputs:
                n.inputs["Alpha"].default_value = 0.78
    return {
        "concrete": _make_pbr_mat("Mat_Dock_Concrete", tp["concrete_dock"]),
        "concrete_wet": _make_pbr_mat("Mat_Dock_Concrete_Wet", tp["concrete_wet"]),
        "cladding": _make_pbr_mat("Mat_Shed_Cladding", tp["cladding_bluegrey"]),
        "caisson": _make_pbr_mat("Mat_Caisson_Steel", tp["steel_caisson"]),
        "timber": _make_pbr_mat("Mat_Timber_Keel", tp["timber_keel"]),
        "rubble": _make_pbr_mat("Mat_Rubble_Scorched", tp["rubble_scorched"]),
        "steel_dark": _make_pbr_mat("Mat_Steel_Dark", base_color=(0.15, 0.16, 0.18, 1.0), metallic=0.76, roughness=0.44),
        "steel_galv": _make_pbr_mat("Mat_Steel_Galv", base_color=(0.56, 0.58, 0.60, 1.0), metallic=0.78, roughness=0.38),
        "rail_shiny": _make_pbr_mat("Mat_Rail_Shiny", base_color=(0.68, 0.70, 0.72, 1.0), metallic=0.92, roughness=0.22),
        "crane_yellow": _make_pbr_mat("Mat_Crane_Yellow", base_color=(0.86, 0.62, 0.06, 1.0), metallic=0.24, roughness=0.38),
        "oxide_red": _make_pbr_mat("Mat_Oxide_Red", base_color=(0.48, 0.16, 0.11, 1.0), metallic=0.28, roughness=0.58),
        "glass_dark": _make_pbr_mat("Mat_Window_Glass", base_color=(0.05, 0.10, 0.15, 1.0), metallic=0.18, roughness=0.08),
        "skylight": skylight_mat,
        "light_glow": _make_pbr_mat("Mat_Floodlight_Glow", base_color=(0.98, 0.96, 0.88, 1.0), roughness=0.15,
                                    emission_color=(1.0, 0.96, 0.85, 1.0), emission_strength=4.5),
        "cable_black": _make_pbr_mat("Mat_Cable_Black", base_color=(0.07, 0.075, 0.08, 1.0), roughness=0.55),
    }


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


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


def add_cylinder(bm, center, radius_bot, radius_top, height, segments=16, mat_idx=0, rot_euler=(0, 0, 0)):
    mat = (Matrix.Translation(center)
           @ Euler(rot_euler, 'XYZ').to_matrix().to_4x4())
    res = bmesh.ops.create_cone(
        bm, cap_ends=True, cap_tris=False, segments=segments,
        radius1=radius_bot, radius2=radius_top, depth=height, matrix=mat
    )
    verts = set(res["verts"])
    for f in bm.faces:
        if all(v in verts for v in f.verts):
            f.material_index = mat_idx


def add_beam(bm, p0, p1, width, mat_idx=0):
    v0, v1 = Vector(p0), Vector(p1)
    d = v1 - v0
    ln = d.length
    if ln < 1e-4:
        return
    mid = (v0 + v1) * 0.5
    q = Vector((0, 0, 1)).rotation_difference(d.normalized())
    mat = Matrix.Translation(mid) @ q.to_matrix().to_4x4() @ Matrix.Diagonal((width, width, ln, 1.0))
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=mat)
    verts = set(res["verts"])
    for f in bm.faces:
        if all(v in verts for v in f.verts):
            f.material_index = mat_idx


def _apply_box_uv(bm, uv_scale=0.14):
    uv_layer = bm.loops.layers.uv.verify()
    for f in bm.faces:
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


def finalize_mesh_obj(name, bm, mats, parent=None, uv_scale=0.14, smooth_angle_deg=38.0):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    _apply_box_uv(bm, uv_scale=uv_scale)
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


def build_rubble_mound(bm, cx, cy, rx, ry, h, mat_idx, seed=10):
    rng = np.random.default_rng(seed)
    add_cylinder(bm, (cx, cy, h * 0.35), max(rx, ry) * 0.72, max(rx, ry) * 0.25, h * 0.7, segments=12, mat_idx=mat_idx)
    for _ in range(10):
        ox = rng.uniform(-rx * 0.65, rx * 0.65)
        oy = rng.uniform(-ry * 0.65, ry * 0.65)
        sx = rng.uniform(0.8, 2.2)
        sy = rng.uniform(0.8, 2.2)
        sz = rng.uniform(0.4, 1.1)
        add_box(bm, (cx + ox, cy + oy, sz * 0.45), (sx, sy, sz), mat_idx=mat_idx,
                rot_euler=(rng.uniform(-0.3, 0.3), rng.uniform(-0.3, 0.3), rng.uniform(0, 3.14)))


def count_tris_under(root):
    total = 0
    for obj in bpy.data.objects:
        p = obj
        under = False
        while p is not None:
            if p == root:
                under = True
                break
            p = p.parent
        if under and obj.type == 'MESH':
            for poly in obj.data.polygons:
                total += len(poly.vertices) - 2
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


def setup_studio_render(samples=52, res=(1280, 800), water_mode=False, water_y_max=None,
                        land_cutout=None, land_z=1.85):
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

    world = bpy.data.worlds.new("StudioWorld")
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
    sky.sun_rotation = math.radians(42.0)
    bg.inputs["Strength"].default_value = 0.30
    nt.links.new(sky.outputs["Color"], bg.inputs["Color"])
    nt.links.new(bg.outputs["Background"], out.inputs["Surface"])

    if water_mode:
        # Ocean plane ONLY seaward of water_y_max so recessed drydock basin stays dry inside!
        bm_w = bmesh.new()
        ym = water_y_max if water_y_max is not None else 200.0
        add_box(bm_w, (0, ym - 240.0, -0.50), (800, 480, 1.0), mat_idx=0)
        wmat = _make_pbr_mat("Mat_Studio_Ocean", base_color=(0.04, 0.14, 0.20, 1.0), metallic=0.10, roughness=0.14)
        finalize_mesh_obj("Studio_Ocean", bm_w, [wmat])

        if land_cutout is not None:
            # Surrounding shipyard concrete/gravel quay land around the drydock/slipway cutout (x0, x1, y0, y1)
            # Non-overlapping exact boundaries so ZERO coplanar Z-fighting occurs!
            cx0, cx1, cy0, cy1 = land_cutout
            bm_l = bmesh.new()
            wing_l = max(1.0, cy1 - cy0)
            wing_my = 0.5 * (cy0 + cy1)
            # Left land wing (Y in cy0..cy1, X < cx0)
            add_box(bm_l, (cx0 - 140.0, wing_my, land_z * 0.5 - 3.0), (280.0, wing_l, land_z + 6.0), mat_idx=0)
            # Right land wing (Y in cy0..cy1, X > cx1)
            add_box(bm_l, (cx1 + 140.0, wing_my, land_z * 0.5 - 3.0), (280.0, wing_l, land_z + 6.0), mat_idx=0)
            # Back land strictly behind headwall (Y > cy1)
            add_box(bm_l, (0.0, cy1 + 140.0, land_z * 0.5 - 3.0), (600.0, 280.0, land_z + 6.0), mat_idx=0)
            lmat = _make_pbr_mat("Mat_Studio_QuayLand", base_color=(0.30, 0.31, 0.28, 1.0), roughness=0.92)
            finalize_mesh_obj("Studio_QuayLand", bm_l, [lmat])
    else:
        bm_g = bmesh.new()
        add_box(bm_g, (0, 0, -0.52), (500, 500, 1.0), mat_idx=0)
        gmat = _make_pbr_mat("Mat_Studio_Ground", base_color=(0.32, 0.33, 0.30, 1.0), roughness=0.92)
        finalize_mesh_obj("Studio_Ground", bm_g, [gmat])


def render_camera(name, loc, target, lens=42.0, out_png=None):
    cam_data = bpy.data.cameras.new(name)
    cam_data.lens = lens
    cam_data.clip_end = 1200.0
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
    return cam_obj
