"""Shared procedural PBR textures, bmesh builders, parabolic reflector generator, and Cycles studio setup
for Tactical Communications & SATCOM Pack (tools/blender/comms/).
"""
import os
import math
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

REPO_ROOT = r"D:\Naval Wargame"
OUT_DIR = os.path.join(REPO_ROOT, "assets", "buildings", "comms")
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


def ensure_comms_textures():
    os.makedirs(TEX_DIR, exist_ok=True)
    specs = [
        ("concrete_pad", 512, 301),
        ("steel_galv", 512, 302),
        ("iso_olive_corrug", 512, 303),
        ("rubble_scorched", 512, 304),
    ]
    paths = {}
    for name, sz, seed in specs:
        p_alb = os.path.join(TEX_DIR, f"{name}_albedo.png")
        p_nrm = os.path.join(TEX_DIR, f"{name}_normal.png")
        p_orm = os.path.join(TEX_DIR, f"{name}_orm.png")
        paths[name] = (p_alb, p_nrm, p_orm)
        if os.path.exists(p_alb) and os.path.exists(p_nrm) and os.path.exists(p_orm):
            continue

        yy = np.linspace(0, 1, sz, endpoint=False)[:, None]
        xx = np.linspace(0, 1, sz, endpoint=False)[None, :]
        n1 = _fbm(sz, sz, (4, 12, 36, 96), (0.35, 0.30, 0.20, 0.15), seed=seed)
        n2 = _fbm(sz, sz, (16, 48, 128), (0.40, 0.35, 0.25), seed=seed + 50)

        if name == "concrete_pad":
            sx = np.broadcast_to((np.abs((xx * 4.0) % 1.0) < 0.012).astype(np.float32), (sz, sz))
            sy = np.broadcast_to((np.abs((yy * 4.0) % 1.0) < 0.012).astype(np.float32), (sz, sz))
            seam = np.maximum(sx, sy)
            v = 0.45 + (n1 - 0.5) * 0.12 + (n2 - 0.5) * 0.05 - seam * 0.11
            alb = np.stack([v * 1.01, v * 1.00, v * 0.96], axis=-1)
            h_map = n2 * 0.5 - seam * 0.6
            rough = np.clip(0.86 + (n1 - 0.5) * 0.14, 0.68, 0.96)
            metal = np.zeros_like(rough)
            ao = np.clip(0.90 - seam * 0.28, 0.52, 1.0)
            nrm = _height_to_normal(h_map, 2.4)

        elif name == "steel_galv":
            spangle = _fbm(sz, sz, (12, 40, 110), (0.35, 0.35, 0.30), seed=seed + 3)
            v = 0.38 + (spangle - 0.5) * 0.10 + (n1 - 0.5) * 0.06
            alb = np.stack([v * 0.96, v * 0.99, v * 1.04], axis=-1)
            h_map = spangle * 0.45 + n2 * 0.35
            rough = np.clip(0.44 + (n1 - 0.5) * 0.18, 0.26, 0.70)
            metal = np.full_like(rough, 0.80)
            ao = np.clip(0.90 + (spangle - 0.5) * 0.12, 0.70, 1.0)
            nrm = _height_to_normal(h_map, 1.6)

        elif name == "iso_olive_corrug":
            # Military olive-drab/CARC-tan corrugated 20ft ISO comms shelter siding with subtle salt/dust wear
            rib = 0.5 + 0.5 * np.sin(xx * 24.0 * 2.0 * math.pi)
            rib_sq = np.broadcast_to(np.clip((rib - 0.5) * 3.0 + 0.5, 0.0, 1.0), (sz, sz))
            r = 0.28 + (n1 - 0.5) * 0.06 - (1.0 - rib_sq) * 0.04
            g = 0.31 + (n1 - 0.5) * 0.06 - (1.0 - rib_sq) * 0.04
            b = 0.21 + (n2 - 0.5) * 0.04 - (1.0 - rib_sq) * 0.03
            alb = np.stack([r, g, b], axis=-1)
            h_map = rib_sq * 0.85 + n2 * 0.15
            rough = np.clip(0.64 + (n1 - 0.5) * 0.14, 0.46, 0.84)
            metal = np.full_like(rough, 0.25)
            ao = np.clip(0.84 + rib_sq * 0.16, 0.65, 1.0)
            nrm = _height_to_normal(h_map, 3.2)

        else:  # rubble_scorched
            v = 0.16 + n1 * 0.12 + (n2 - 0.5) * 0.08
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


def get_comms_materials():
    tp = ensure_comms_textures()
    return {
        "concrete": _make_pbr_mat("Mat_Comms_Concrete", tp["concrete_pad"]),
        "steel_galv": _make_pbr_mat("Mat_Comms_Galv", tp["steel_galv"]),
        "iso_olive": _make_pbr_mat("Mat_ISO_Olive", tp["iso_olive_corrug"]),
        "rubble": _make_pbr_mat("Mat_Rubble_Scorched", tp["rubble_scorched"]),
        "olive_trim": _make_pbr_mat("Mat_Olive_Trim", base_color=(0.24, 0.27, 0.19, 1.0), metallic=0.28, roughness=0.58),
        "tan_trim": _make_pbr_mat("Mat_Tan_Trim", base_color=(0.56, 0.51, 0.40, 1.0), metallic=0.18, roughness=0.60),
        "dish_white": _make_pbr_mat("Mat_Dish_White", base_color=(0.84, 0.85, 0.83, 1.0), metallic=0.12, roughness=0.38),
        "radome_white": _make_pbr_mat("Mat_Radome_White", base_color=(0.86, 0.86, 0.84, 1.0), roughness=0.42),
        "steel_dark": _make_pbr_mat("Mat_Steel_Dark", base_color=(0.14, 0.15, 0.17, 1.0), metallic=0.74, roughness=0.44),
        "cable_black": _make_pbr_mat("Mat_Coax_Black", base_color=(0.06, 0.065, 0.07, 1.0), roughness=0.55),
        "chrome": _make_pbr_mat("Mat_Chrome", base_color=(0.78, 0.80, 0.82, 1.0), metallic=0.92, roughness=0.22),
        "copper": _make_pbr_mat("Mat_Copper_Ground", base_color=(0.76, 0.42, 0.20, 1.0), metallic=0.88, roughness=0.32),
        "hazard_yellow": _make_pbr_mat("Mat_Hazard_Yellow", base_color=(0.88, 0.68, 0.08, 1.0), roughness=0.40),
        "safety_red": _make_pbr_mat("Mat_Safety_Red", base_color=(0.78, 0.10, 0.08, 1.0), roughness=0.38),
        "beacon_glow": _make_pbr_mat("Mat_Beacon_Red_Glow", base_color=(0.95, 0.12, 0.08, 1.0), roughness=0.18,
                                     emission_color=(1.0, 0.10, 0.05, 1.0), emission_strength=6.0),
    }


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def create_empty(name, location=(0, 0, 0), parent=None, size=0.6):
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


def add_sphere(bm, center, radius=0.18, u_seg=14, v_seg=10, mat_idx=0):
    mat = Matrix.Translation(center)
    res = bmesh.ops.create_uvsphere(bm, u_segments=u_seg, v_segments=v_seg, radius=radius, matrix=mat)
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


def add_parabolic_dish(bm, diameter=3.5, depth=0.62, thickness=0.055, n_rad=8, n_seg=28,
                       front_idx=0, back_idx=1, rim_idx=2):
    """Build a true solid concave parabolic reflector dish centered at origin, facing +Y!"""
    R = diameter * 0.5
    front_rings = []
    back_rings = []
    # Center apex vertices
    vf_c = bm.verts.new((0.0, 0.0, 0.0))
    vb_c = bm.verts.new((0.0, -thickness, 0.0))
    for ir in range(1, n_rad + 1):
        r = R * (ir / n_rad)
        y_f = depth * (r / R) ** 2
        y_b = y_f - thickness
        fr, br = [], []
        for iseg in range(n_seg):
            ang = 2.0 * math.pi * (iseg / n_seg)
            x = r * math.cos(ang)
            z = r * math.sin(ang)
            fr.append(bm.verts.new((x, y_f, z)))
            br.append(bm.verts.new((x, y_b, z)))
        front_rings.append(fr)
        back_rings.append(br)

    # Center triangle fans (front & back)
    for iseg in range(n_seg):
        isn = (iseg + 1) % n_seg
        try:
            ff = bm.faces.new((vf_c, front_rings[0][isn], front_rings[0][iseg]))
            ff.material_index = front_idx
            fb = bm.faces.new((vb_c, back_rings[0][iseg], back_rings[0][isn]))
            fb.material_index = back_idx
        except ValueError:
            pass
    # Concentric quad bands
    for ir in range(len(front_rings) - 1):
        for iseg in range(n_seg):
            isn = (iseg + 1) % n_seg
            try:
                ff = bm.faces.new((front_rings[ir][iseg], front_rings[ir][isn], front_rings[ir + 1][isn], front_rings[ir + 1][iseg]))
                ff.material_index = front_idx
                fb = bm.faces.new((back_rings[ir][isn], back_rings[ir][iseg], back_rings[ir + 1][iseg], back_rings[ir + 1][isn]))
                fb.material_index = back_idx
            except ValueError:
                pass
    # Outer rim lip connecting front & back shells
    for iseg in range(n_seg):
        isn = (iseg + 1) % n_seg
        try:
            frim = bm.faces.new((front_rings[-1][iseg], front_rings[-1][isn], back_rings[-1][isn], back_rings[-1][iseg]))
            frim.material_index = rim_idx
        except ValueError:
            pass


def _apply_box_uv(bm, uv_scale=0.25):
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


def finalize_mesh_obj(name, bm, mats, parent=None, uv_scale=0.25, smooth_angle_deg=38.0):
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
        sx = rng.uniform(0.5, 1.4)
        sy = rng.uniform(0.5, 1.4)
        sz = rng.uniform(0.25, 0.75)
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


def setup_studio_render(samples=48, res=(1280, 800)):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = samples
    scene.cycles.use_denoising = True
    scene.render.resolution_x = res[0]
    scene.render.resolution_y = res[1]
    scene.render.image_settings.file_format = 'PNG'
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.exposure = -2.35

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
    sky.sun_rotation = math.radians(44.0)
    bg.inputs["Strength"].default_value = 0.28
    nt.links.new(sky.outputs["Color"], bg.inputs["Color"])
    nt.links.new(bg.outputs["Background"], out.inputs["Surface"])

    bm_g = bmesh.new()
    add_box(bm_g, (0, 0, -0.52), (400, 400, 1.0), mat_idx=0)
    gmat = _make_pbr_mat("Mat_Studio_Ground", base_color=(0.35, 0.36, 0.29, 1.0), roughness=0.94)
    finalize_mesh_obj("Studio_Ground", bm_g, [gmat])


def render_camera(name, loc, target, lens=42.0, out_png=None):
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
    return cam_obj
