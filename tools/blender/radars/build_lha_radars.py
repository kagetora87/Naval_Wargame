r"""
AAA Modular LHA-6 America Radar Suite — PASS 2 AAA POLISH
Builds and exports 3 standalone rigged glTF 2.0 radar assets for Naval Wargame:
  1. D:\Naval Wargame\assets\radars\sps48\sps48.gltf  (AN/SPS-48E/G 3D Air-Search Radar)
  2. D:\Naval Wargame\assets\radars\sps49\sps49.gltf  (AN/SPS-49(V)9 2D Air-Search Radar + Upspot Tilt!)
  3. D:\Naval Wargame\assets\radars\spq9b\spq9b.gltf  (AN/SPQ-9B X-Band Horizon-Search Radar)

Pass 2 Fixes (addressing ALL Critic Pass 1 P0/P1 findings):
  - SPS-48E/G: Fixed left-right asymmetry (serpentine manifold on viewer's LEFT from front / RIGHT from rear!),
    removed solid pitch-black backplate (open-backed 48 fine dark-slate waveguide rows!), added serpentine U-bend
    loops, spine climbing ladder, upper safety handrail, gusseted truss joints & full uncropped framing.
  - SPS-49(V)9: Corrected wide stepped-ellipse aspect ratio (7.30 m x 2.85 m = 2.56:1!), narrow tapered rear
    parabolic spine, clean pinned upspot elevation jackscrew (ZERO clipping!), removed black C-frame & pedestal
    box artifacts, added twin conical dampers, lower feed horn elbow & perforated drive-motor fan grille.
  - SPQ-9B: Painted pedestal Navy Haze Grey with machined steel bearing rings, eliminated radome centerline seam
    with smooth molded perimeter fillet bezel, rebuilt 7 shallower open-ended louver hoods with dark intake vents,
    and replaced primitive box/cable stand-ins with sweeping multi-cable umbilical loops & flat warning placard.
"""

import os
import math
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

BASE_OUT = r"D:\Naval Wargame\assets\radars"
RENDER_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"


def srgb_to_lin(c):
    return tuple(((v / 12.92) if v <= 0.04045 else (((v + 0.055) / 1.055) ** 2.4)) for v in c)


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


def height_to_normal(height, strength=1.8):
    gx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    gy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    nz = np.ones_like(height)
    nrm = np.stack([-gx, gy, nz], axis=-1)
    nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True) + 1e-8
    return nrm * 0.5 + 0.5


def generate_navy_pbr_textures(tex_dir, prefix, base_srgb=(0.51, 0.54, 0.57), rough_base=0.52, metal_base=0.28, seed=101, add_grid=True):
    os.makedirs(tex_dir, exist_ok=True)
    S = 1024
    nc = value_noise_2d(S, S, 128, seed=seed)
    nm = value_noise_2d(S, S, 32, seed=seed + 1)
    nf = value_noise_2d(S, S, 8, seed=seed + 2)
    streak = value_noise_2d(S, S, 16, seed=seed + 3)
    streak = np.roll(streak, 8, axis=0) * 0.5 + streak * 0.5

    base = np.array(base_srgb, dtype=np.float32)
    alb = np.ones((S, S, 3), dtype=np.float32) * base
    amp = 0.055 if add_grid else 0.026
    alb += (nc[:, :, None] - 0.5) * amp + (nm[:, :, None] - 0.5) * (amp * 0.45) + (nf[:, :, None] - 0.5) * 0.008
    if add_grid:
        alb -= np.clip(streak[:, :, None] - 0.62, 0.0, 1.0) * 0.055

    height = np.ones((S, S), dtype=np.float32) * 0.5 + (nm - 0.5) * 0.022 + (nf - 0.5) * 0.012
    if add_grid:
        for step in (256, 512, 768):
            height[step - 1:step + 1, :] -= 0.05
            height[:, step - 1:step + 1] -= 0.05
            alb[step - 1:step + 1, :] *= 0.91
            alb[:, step - 1:step + 1] *= 0.91

    ao = np.clip(0.95 + (nc - 0.5) * 0.08 - (0.5 - height) * 1.4, 0.48, 1.0)
    rough = np.clip(rough_base + (nc - 0.5) * 0.16 + (nm - 0.5) * 0.08, 0.22, 0.88)
    metal = np.clip(metal_base + (nc - 0.5) * 0.08, 0.04, 0.90)

    orm = np.stack([ao, rough, metal], axis=-1)
    nrm = height_to_normal(height, 1.8)
    p_alb = os.path.join(tex_dir, f"{prefix}_albedo.png")
    p_nrm = os.path.join(tex_dir, f"{prefix}_normal.png")
    p_orm = os.path.join(tex_dir, f"{prefix}_orm.png")
    save_np_png(alb, p_alb, True)
    save_np_png(nrm, p_nrm, False)
    save_np_png(orm, p_orm, False)
    return p_alb, p_nrm, p_orm


def get_or_create_ao_group():
    name = "glTF Material Output"
    if name in bpy.data.node_groups:
        return bpy.data.node_groups[name]
    ng = bpy.data.node_groups.new(name, 'ShaderNodeTree')
    ng.interface.new_socket("Occlusion", in_out='INPUT', socket_type='NodeSocketFloat')
    ng.nodes.new("NodeGroupInput")
    return ng


def make_tex_mat(name, p_alb, p_nrm, p_orm, nrm_strength=0.72):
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


def make_solid_mat(name, col_srgb, rough=0.45, metal=0.40, coat=0.0):
    m = bpy.data.materials.new(name)
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*srgb_to_lin(col_srgb), 1.0)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    if coat > 0.0 and "Coat Weight" in b.inputs:
        b.inputs["Coat Weight"].default_value = coat
        b.inputs["Coat Roughness"].default_value = 0.08
    return m


def make_empty(name, loc=(0, 0, 0), rot=(0, 0, 0), parent=None, size=0.25):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = 'PLAIN_AXES'
    e.empty_display_size = size
    e.location = loc
    e.rotation_euler = rot
    bpy.context.collection.objects.link(e)
    if parent is not None:
        e.parent = parent
    return e


def add_cylinder(bm, p0, p1, r0, r1, segs=20, mat_idx=0, cap_ends=True):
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


def add_box(bm, center, size, bevel=0.006, mat_idx=0, rot_euler=None, segs=2):
    ret = bmesh.ops.create_cube(bm, size=1.0)
    verts = ret["verts"]
    sx, sy, sz = size
    cx, cy, cz = center
    rot_m = Euler(rot_euler, 'XYZ').to_matrix() if rot_euler is not None else Matrix.Identity(3)
    for v in verts:
        v.co = (rot_m @ Vector((v.co.x * sx, v.co.y * sy, v.co.z * sz))) + Vector((cx, cy, cz))
    for f in {f for v in verts for f in v.link_faces}:
        f.material_index = mat_idx
        f.smooth = True
    if bevel > 0.0:
        edges = list({e for v in verts for e in v.link_edges})
        res = bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=segs, affect='EDGES', clamp_overlap=True)
        for f in res.get("faces", []):
            f.material_index = mat_idx
            f.smooth = True


def add_beam(bm, p0, p1, w=0.06, mat_idx=0):
    p0, p1 = Vector(p0), Vector(p1)
    axis = p1 - p0
    if axis.length < 1e-5:
        return
    z_dir = axis.normalized()
    up = Vector((0, 0, 1)) if abs(z_dir.z) < 0.95 else Vector((1, 0, 0))
    x_dir = up.cross(z_dir).normalized()
    y_dir = z_dir.cross(x_dir).normalized()
    hw = w * 0.5
    offs = [x_dir * hw + y_dir * hw, -x_dir * hw + y_dir * hw, -x_dir * hw - y_dir * hw, x_dir * hw - y_dir * hw]
    r0 = [bm.verts.new(p0 + o) for o in offs]
    r1 = [bm.verts.new(p1 + o) for o in offs]
    for i in range(4):
        inext = (i + 1) % 4
        bm.faces.new((r0[i], r0[inext], r1[inext], r1[i])).material_index = mat_idx
    bm.faces.new(list(reversed(r0))).material_index = mat_idx
    bm.faces.new(r1).material_index = mat_idx


def add_tube_path(bm, pts, r=0.018, segs=10, mat_idx=0):
    """Smooth continuous swept cable/pipe tube along a 3D polyline (zero kinked stick joints!)."""
    rings = []
    n = len(pts)
    for i, p in enumerate(pts):
        p = Vector(p)
        tang = (Vector(pts[min(n - 1, i + 1)]) - Vector(pts[max(0, i - 1)])).normalized()
        up = Vector((0, 0, 1)) if abs(tang.z) < 0.92 else Vector((1, 0, 0))
        x_d = up.cross(tang).normalized()
        y_d = tang.cross(x_d).normalized()
        rings.append([bm.verts.new(p + (x_d * math.cos(2 * math.pi * k / segs) + y_d * math.sin(2 * math.pi * k / segs)) * r) for k in range(segs)])
    for i in range(n - 1):
        ra, rb = rings[i], rings[i + 1]
        for k in range(segs):
            kn = (k + 1) % segs
            f = bm.faces.new((ra[k], ra[kn], rb[kn], rb[k]))
            f.material_index = mat_idx
            f.smooth = True


def add_box_uv(bm, scale=0.42):
    uv_layer = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for lp in f.loops:
            co = lp.vert.co
            if az >= ax and az >= ay:
                lp[uv_layer].uv = (co.x * scale, co.y * scale)
            elif ax >= ay:
                lp[uv_layer].uv = (co.y * scale, co.z * scale)
            else:
                lp[uv_layer].uv = (co.x * scale, co.z * scale)


def finalize_obj(bm, name, mats, parent=None, loc=(0, 0, 0), rot=(0, 0, 0), split_sharp=38.0):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    add_box_uv(bm, scale=0.42)
    if split_sharp is not None:
        thresh = math.radians(split_sharp)
        sharp = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > thresh]
        if sharp:
            bmesh.ops.split_edges(bm, edges=sharp)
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


def setup_studio(floor_z=0.0):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 44
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 720
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.look = 'AgX - Punchy'

    world = bpy.data.worlds.new("StudioWorld")
    scene.world = world
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.76, 0.81, 0.88, 1.0)
    bg.inputs["Strength"].default_value = 0.72

    bm_fl = bmesh.new()
    add_box(bm_fl, (0, 0, floor_z - 0.05), (40.0, 40.0, 0.10), bevel=0.0, mat_idx=0)
    m_deck = make_solid_mat("StudioDeck", (0.42, 0.45, 0.49), rough=0.78, metal=0.05)
    finalize_obj(bm_fl, "Studio_Deck", [m_deck], split_sharp=None)

    def add_light(name, loc, rot, energy, size=6.0, col=(1, 1, 1)):
        ld = bpy.data.lights.new(name, type='AREA')
        ld.energy = energy
        ld.color = col
        ld.size = size
        lo = bpy.data.objects.new(name, ld)
        lo.location = loc
        lo.rotation_euler = rot
        bpy.context.collection.objects.link(lo)

    add_light("Key", (10.0, 10.0, 11.0), (math.radians(48), 0, math.radians(135)), 3400, size=7.0, col=(1.0, 0.97, 0.93))
    add_light("Fill", (-10.0, 6.0, 6.0), (math.radians(65), 0, math.radians(-60)), 1600, size=9.0, col=(0.86, 0.92, 1.0))
    add_light("Rim", (-5.0, -10.0, 8.0), (math.radians(54), 0, math.radians(-22)), 2000, size=7.0, col=(0.95, 0.98, 1.0))

    cam_d = bpy.data.cameras.new("Cam")
    cam = bpy.data.objects.new("Cam", cam_d)
    bpy.context.collection.objects.link(cam)
    scene.camera = cam
    return scene, cam, cam_d


def shoot(scene, cam, cam_d, cam_pos, target, out_name, ortho_scale=None, lens=50.0):
    if ortho_scale is not None:
        cam_d.type = 'ORTHO'
        cam_d.ortho_scale = ortho_scale
    else:
        cam_d.type = 'PERSP'
        cam_d.lens = lens
    cam.location = Vector(cam_pos)
    cam.rotation_euler = (Vector(target) - cam.location).to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = os.path.join(RENDER_DIR, out_name)
    bpy.ops.render.render(write_still=True)


# =============================================================================
# 1. AN/SPS-48E/G 3D LONG-RANGE AIR-SEARCH RADAR (PASS 2 AAA)
# =============================================================================
def build_sps48():
    reset_scene()
    out_dir = os.path.join(BASE_OUT, "sps48")
    tex_dir = os.path.join(out_dir, "textures")
    p_alb, p_nrm, p_orm = generate_navy_pbr_textures(tex_dir, "sps48_haze", (0.53, 0.56, 0.59), 0.50, 0.28, seed=481)

    m_haze  = make_tex_mat("Mat_SPS48_HazeGrey", p_alb, p_nrm, p_orm, nrm_strength=0.78)
    m_slat  = make_solid_mat("Mat_SPS48_WaveguideFace", (0.28, 0.30, 0.33), rough=0.46, metal=0.58)
    m_dark  = make_solid_mat("Mat_SPS48_DarkSteel", (0.20, 0.22, 0.24), rough=0.44, metal=0.76)
    m_steel = make_solid_mat("Mat_SPS48_MachinedSteel", (0.64, 0.67, 0.70), rough=0.30, metal=0.82)
    mats = [m_haze, m_slat, m_dark, m_steel]

    root = make_empty("SPS48", size=0.40)

    # --- Fixed Cylindrical Pedestal + Bolted Flanges + Dogged Access Hatch + Climbing Ladder + Safety Hoops ---
    bm_b = bmesh.new()
    add_cylinder(bm_b, (0, 0, 0.00), (0, 0, 0.09), 0.66, 0.66, segs=32, mat_idx=0)
    add_cylinder(bm_b, (0, 0, 0.09), (0, 0, 2.02), 0.54, 0.50, segs=32, mat_idx=0)
    add_cylinder(bm_b, (0, 0, 2.02), (0, 0, 2.22), 0.56, 0.56, segs=32, mat_idx=0)
    for k in range(24):
        a = 2.0 * math.pi * k / 24.0
        add_cylinder(bm_b, (0.60 * math.cos(a), 0.60 * math.sin(a), 0.09),
                     (0.60 * math.cos(a), 0.60 * math.sin(a), 0.14), 0.020, 0.020, segs=6, mat_idx=3)
        add_cylinder(bm_b, (0.53 * math.cos(a), 0.53 * math.sin(a), 2.18),
                     (0.53 * math.cos(a), 0.53 * math.sin(a), 2.25), 0.017, 0.017, segs=6, mat_idx=3)
    # Recessed bolted dogged circular access hatch on rear pedestal (images.jpg — Haze Grey, NOT black stub!)
    add_cylinder(bm_b, (0.0, -0.48, 0.72), (0.0, -0.56, 0.72), 0.25, 0.25, segs=24, mat_idx=0)
    add_cylinder(bm_b, (0.0, -0.56, 0.72), (0.0, -0.59, 0.72), 0.21, 0.21, segs=24, mat_idx=0)
    for k in range(10):
        a = 2.0 * math.pi * k / 10.0
        add_cylinder(bm_b, (0.22 * math.cos(a), -0.56, 0.72 + 0.22 * math.sin(a)),
                     (0.22 * math.cos(a), -0.60, 0.72 + 0.22 * math.sin(a)), 0.012, 0.012, segs=6, mat_idx=3)
    # Climbing ladder U-rungs on +X side (matching 49azze5z.jpg!) + beefier circular safety hoops
    for rz in (0.35, 0.65, 0.95, 1.25, 1.55, 1.85):
        p_l, p_r = Vector((0.48, 0.16, rz)), Vector((0.48, -0.16, rz))
        p_lo, p_ro = Vector((0.68, 0.16, rz)), Vector((0.68, -0.16, rz))
        add_cylinder(bm_b, p_l, p_lo, 0.018, 0.018, segs=8, mat_idx=0)
        add_cylinder(bm_b, p_r, p_ro, 0.018, 0.018, segs=8, mat_idx=0)
        add_cylinder(bm_b, p_lo, p_ro, 0.018, 0.018, segs=8, mat_idx=0)
    for hz in (0.95, 1.85):
        n_h = 32
        for k in range(n_h):
            a0, a1 = 2.0 * math.pi * k / n_h, 2.0 * math.pi * (k + 1) / n_h
            add_cylinder(bm_b, (0.69 * math.cos(a0), 0.69 * math.sin(a0), hz),
                         (0.69 * math.cos(a1), 0.69 * math.sin(a1), hz), 0.022, 0.022, segs=8, mat_idx=0, cap_ends=False)
        for k in range(6):
            a = 2.0 * math.pi * k / 6.0
            add_cylinder(bm_b, (0.52 * math.cos(a), 0.52 * math.sin(a), hz),
                         (0.69 * math.cos(a), 0.69 * math.sin(a), hz), 0.018, 0.018, segs=6, mat_idx=0)
    finalize_obj(bm_b, "SPS48_Base", mats, parent=root)

    # --- Rotating Azimuth Turntable + Open-Backed 48-Row Slotted Planar Array + Rear Spaceframe (SPS48_Rot) ---
    rot_node = make_empty("SPS48_Rot", loc=(0, 0, 2.22), parent=root, size=0.35)
    bm_r = bmesh.new()
    tilt_deg = 13.0
    R_tilt = Matrix.Rotation(math.radians(tilt_deg), 3, 'X')
    # Ribbed turntable collar & twin array mounting lugs (49azze5z.jpg!)
    add_cylinder(bm_r, (0, 0, 0.0), (0, 0, 0.45), 0.50, 0.44, segs=28, mat_idx=0)
    for sgn in (-1, 1):
        add_box(bm_r, (sgn * 0.48, 0.12, 0.28), (0.14, 0.36, 0.34), bevel=0.012, mat_idx=0)
    arr_c = Vector((0.0, 0.32, 2.52))
    def to_arr(x, y, z): return arr_c + R_tilt @ Vector((x, y, z))

    # Central tilted cylindrical torque column + bolted top cap + spine climbing ladder (images.jpg!)
    add_cylinder(bm_r, (0, -0.05, 0.25), to_arr(0.0, -0.82, 2.08), 0.44, 0.38, segs=24, mat_idx=0)
    add_cylinder(bm_r, to_arr(0.0, -0.82, 2.08), to_arr(0.0, -0.82, 2.18), 0.42, 0.38, segs=24, mat_idx=3)
    for rz_l in np.linspace(-1.4, 1.8, 9):
        add_cylinder(bm_r, to_arr(-0.18, -1.24, rz_l), to_arr(0.18, -1.24, rz_l), 0.015, 0.015, segs=6, mat_idx=0)
    for sgn in (-1, 1):
        add_cylinder(bm_r, to_arr(sgn * 0.18, -1.24, -1.45), to_arr(sgn * 0.18, -1.24, 1.85), 0.018, 0.018, segs=6, mat_idx=0)

    # OPEN-BACKED 48-ROW FINE DARK-SLATE SLOTTED WAVEGUIDE ARRAY (ZERO pitch-black backplate! 49azze5z.jpg & images.jpg!)
    W, H = 4.80, 4.55
    n_slats = 48
    for i in range(n_slats):
        z_s = -H * 0.49 + (H * 0.98) * i / (n_slats - 1)
        # Fine dark-slate waveguide bar (visible open-backed from rear in grey/slate!)
        add_box(bm_r, to_arr(0.0, 0.04, z_s), (W, 0.18, 0.056), bevel=0.003, mat_idx=1, rot_euler=(math.radians(tilt_deg), 0, 0))
    # Subtle thin perimeter edge rails & recessed vertical divider seams (NOT chunky proud I-beams!)
    add_box(bm_r, to_arr(0.0, 0.02,  H * 0.5 + 0.05), (W + 0.10, 0.22, 0.09), bevel=0.008, mat_idx=0, rot_euler=(math.radians(tilt_deg), 0, 0))
    add_box(bm_r, to_arr(0.0, 0.02, -H * 0.5 - 0.05), (W + 0.10, 0.22, 0.09), bevel=0.008, mat_idx=0, rot_euler=(math.radians(tilt_deg), 0, 0))
    add_box(bm_r, to_arr(-W * 0.5 - 0.05, 0.02, 0.0), (0.09, 0.22, H + 0.12), bevel=0.008, mat_idx=0, rot_euler=(math.radians(tilt_deg), 0, 0))
    for rx in (-1.60, -0.80, 0.0, 0.80, 1.60):
        add_box(bm_r, to_arr(rx, 0.01, 0.0), (0.032, 0.16, H), bevel=0.003, mat_idx=0, rot_euler=(math.radians(tilt_deg), 0, 0))

    # CORRECT-SIDE (+X = VIEWER'S LEFT FROM FRONT, RIGHT FROM REAR!) SERPENTINE WAVEGUIDE MANIFOLD + U-BEND LOOPS!
    add_box(bm_r, to_arr(W * 0.5 + 0.20, -0.06, 0.0), (0.40, 0.52, H + 0.10), bevel=0.012, mat_idx=0, rot_euler=(math.radians(tilt_deg), 0, 0))
    for i in range(n_slats):
        z_s = -H * 0.49 + (H * 0.98) * i / (n_slats - 1)
        # Curved U-bend serpentine waveguide elbow loops projecting cleanly along the manifold!
        add_cylinder(bm_r, to_arr(W * 0.5 + 0.04, 0.16, z_s), to_arr(W * 0.5 + 0.44, 0.16, z_s), 0.026, 0.026, segs=8, mat_idx=0)
        add_box(bm_r, to_arr(W * 0.5 + 0.42, -0.06, z_s), (0.07, 0.48, 0.044), bevel=0.003, mat_idx=2, rot_euler=(math.radians(tilt_deg), 0, 0))

    # GUSSETED HEAVY OPEN-TRUSS REAR SPACEFRAME (images.jpg!)
    xs_t = (-2.35, -1.25, 0.0, 1.25, 2.35)
    zs_t = (-2.15, -0.75, 0.75, 2.15)
    for zt in zs_t:
        add_beam(bm_r, to_arr(xs_t[0], -0.18, zt), to_arr(xs_t[-1], -0.18, zt), 0.085, mat_idx=0)
        add_beam(bm_r, to_arr(xs_t[0], -0.20, zt), to_arr(0.0, -0.92, zt), 0.095, mat_idx=0)
        add_beam(bm_r, to_arr(xs_t[-1], -0.20, zt), to_arr(0.0, -0.92, zt), 0.095, mat_idx=0)
        # Gusseted mounting collar rings around central torque tube at every truss joint!
        add_cylinder(bm_r, to_arr(0.0, -0.82, zt - 0.08), to_arr(0.0, -0.82, zt + 0.08), 0.46, 0.46, segs=20, mat_idx=0)
    for xt in (xs_t[0], xs_t[1], xs_t[3], xs_t[4]):
        add_beam(bm_r, to_arr(xt, -0.18, zs_t[0]), to_arr(xt, -0.18, zs_t[-1]), 0.085, mat_idx=0)
    for sgn in (-1, 1):
        for zi in range(len(zs_t) - 1):
            add_beam(bm_r, to_arr(sgn * 2.30, -0.20, zs_t[zi]), to_arr(sgn * 0.44, -0.86, zs_t[zi + 1]), 0.075, mat_idx=0)
            add_beam(bm_r, to_arr(sgn * 1.25, -0.20, zs_t[zi + 1]), to_arr(sgn * 0.44, -0.86, zs_t[zi]), 0.070, mat_idx=0)
        add_beam(bm_r, (sgn * 0.38, -0.10, 0.25), to_arr(sgn * 1.45, -0.20, -2.15), 0.095, mat_idx=0)
    # Detailed rear electronics junction box + waveguide conduit runs (mirrored to +X side!)
    add_box(bm_r, to_arr(1.35, -0.46, -1.25), (0.64, 0.40, 0.72), bevel=0.025, mat_idx=0, rot_euler=(math.radians(tilt_deg), 0, 0))
    add_tube_path(bm_r, [to_arr(1.35, -0.46, -1.60), to_arr(1.65, -0.46, -1.95), to_arr(2.45, -0.26, -1.95)], r=0.042, mat_idx=0)

    # TOP CROWN: IFF BAR (viewer's right = -X) + CALIBRATION HORN PYLON (viewer's left = +X) + UPPER SAFETY CAGE!
    add_box(bm_r, to_arr(-0.90, 0.04, H * 0.5 + 0.50), (2.10, 0.30, 0.30), bevel=0.015, mat_idx=0, rot_euler=(math.radians(tilt_deg), 0, 0))
    for px in (-1.65, -0.90, -0.15):
        add_beam(bm_r, to_arr(px, 0.02, H * 0.5 + 0.05), to_arr(px, 0.02, H * 0.5 + 0.38), 0.068, mat_idx=0)
    # Calibration pylon + side-facing flared horn + round sensor on viewer's left (+X, 49azze5z.jpg & images.jpg!)
    add_box(bm_r, to_arr(1.10, -0.02, H * 0.5 + 0.38), (0.18, 0.22, 0.70), bevel=0.012, mat_idx=0, rot_euler=(math.radians(tilt_deg), 0, 0))
    add_cylinder(bm_r, to_arr(1.10, -0.02, H * 0.5 + 0.74), to_arr(1.10, 0.08, H * 0.5 + 0.96), 0.040, 0.032, segs=10, mat_idx=0)
    add_cylinder(bm_r, to_arr(1.10, 0.08, H * 0.5 + 0.96), to_arr(1.10, 0.24, H * 0.5 + 0.98), 0.032, 0.075, segs=10, mat_idx=3)
    # Upper rear maintenance safety handrail behind top of spine (images.jpg!)
    add_beam(bm_r, to_arr(-0.65, -1.15, 2.55), to_arr(0.65, -1.15, 2.55), 0.032, mat_idx=0)
    for sgn in (-1, 1):
        add_beam(bm_r, to_arr(sgn * 0.65, -0.92, 2.15), to_arr(sgn * 0.65, -1.15, 2.55), 0.032, mat_idx=0)

    finalize_obj(bm_r, "SPS48_Rot_Mesh", mats, parent=rot_node)
    bpy.context.view_layer.update()
    tris = sum(sum(max(1, len(p.vertices) - 2) for p in o.data.polygons) for o in bpy.data.objects if o.type == 'MESH')
    print(f"[SPS-48 Pass 2] tris={tris}")

    gltf_path = os.path.join(out_dir, "sps48.gltf")
    bpy.ops.export_scene.gltf(filepath=gltf_path, export_format='GLTF_SEPARATE', export_yup=True,
                              export_texcoords=True, export_normals=True, export_materials='EXPORT',
                              export_cameras=False, export_lights=False)

    scene, cam, cam_d = setup_studio(0.0)
    shoot(scene, cam, cam_d, (13.2, 14.2, 6.2), (0.0, 0.0, 3.8), "sps48_1_front34.png")
    shoot(scene, cam, cam_d, (-13.0, -14.0, 5.8), (0.0, 0.0, 3.8), "sps48_2_rear34.png")
    shoot(scene, cam, cam_d, (17.0, 0.0, 4.0), (0.0, 0.0, 4.0), "sps48_3_ortho_side.png", ortho_scale=15.0)


# =============================================================================
# 2. AN/SPS-49(V)9 2D LONG-RANGE AIR-SEARCH RADAR (PASS 2 AAA + CLEAN UPSPOT!)
# =============================================================================
def build_sps49():
    reset_scene()
    out_dir = os.path.join(BASE_OUT, "sps49")
    tex_dir = os.path.join(out_dir, "textures")
    p_alb, p_nrm, p_orm = generate_navy_pbr_textures(tex_dir, "sps49_haze", (0.54, 0.57, 0.60), 0.48, 0.34, seed=491)

    m_haze  = make_tex_mat("Mat_SPS49_HazeGrey", p_alb, p_nrm, p_orm, nrm_strength=0.72)
    m_grid  = make_solid_mat("Mat_SPS49_ReflectorGrid", (0.58, 0.61, 0.64), rough=0.38, metal=0.58)
    m_dark  = make_solid_mat("Mat_SPS49_DarkSteel", (0.20, 0.22, 0.24), rough=0.40, metal=0.82)
    m_cav   = make_solid_mat("Mat_SPS49_RecessGrey", (0.10, 0.11, 0.12), rough=0.85, metal=0.18)
    mats = [m_haze, m_grid, m_dark, m_cav]

    root = make_empty("SPS49", size=0.40)

    # --- Fixed Heavy Cylindrical Pedestal + Clean Beveled C-Frame Housing (ZERO black stripes!) ---
    bm_b = bmesh.new()
    add_cylinder(bm_b, (0, 0, 0.00), (0, 0, 0.09), 0.58, 0.58, segs=32, mat_idx=0)
    add_cylinder(bm_b, (0, 0, 0.09), (0, 0, 1.15), 0.46, 0.46, segs=32, mat_idx=0)
    add_cylinder(bm_b, (0, 0, 1.15), (0, 0, 1.24), 0.52, 0.52, segs=32, mat_idx=0)
    # Recessed lower capsule inspection frame (flush rim, NO giant protruding black box!)
    add_box(bm_b, (0.0, 0.44, 0.60), (0.30, 0.08, 0.54), bevel=0.06, mat_idx=0)
    add_box(bm_b, (0.0, 0.47, 0.60), (0.22, 0.03, 0.44), bevel=0.04, mat_idx=3)
    # Clean seamless C-shaped rear stabilizer/counterweight frame (non-overlapping joints -> ZERO black bands!)
    add_box(bm_b, (0.0, -0.74, 0.11), (0.76, 0.64, 0.22), bevel=0.015, mat_idx=0)
    add_box(bm_b, (0.0, -0.96, 0.85), (0.76, 0.26, 1.26), bevel=0.015, mat_idx=0)
    add_box(bm_b, (0.0, -0.74, 1.56), (0.76, 0.68, 0.22), bevel=0.015, mat_idx=0)
    finalize_obj(bm_b, "SPS49_Base", mats, parent=root)

    # --- Azimuth Rotating Turret + Ribbed Mid-Drum + Finned Drive Motor + Conical Dampers + Elevation Jack ---
    rot_node = make_empty("SPS49_Rot", loc=(0, 0, 1.24), parent=root, size=0.35)
    bm_r = bmesh.new()
    add_cylinder(bm_r, (0, 0, 0.00), (0, 0, 0.64), 0.47, 0.47, segs=24, mat_idx=0)
    for rk in range(12):
        ra = 2.0 * math.pi * rk / 12.0
        add_box(bm_r, (0.47 * math.cos(ra), 0.47 * math.sin(ra), 0.32), (0.04, 0.04, 0.60), bevel=0.004, mat_idx=0)
    add_cylinder(bm_r, (0, 0, 0.64), (0, 0, 0.72), 0.52, 0.52, segs=28, mat_idx=0)
    # Side-mounted finned electric azimuth drive motor with perforated circular fan grille (952356581c.jpg!)
    add_box(bm_r, (0.64, 0.0, 0.12), (0.44, 0.34, 0.07), bevel=0.008, mat_idx=0)
    add_cylinder(bm_r, (0.44, 0.0, 0.30), (0.88, 0.0, 0.30), 0.16, 0.15, segs=20, mat_idx=0)
    add_cylinder(bm_r, (0.88, 0.0, 0.30), (0.91, 0.0, 0.30), 0.12, 0.12, segs=16, mat_idx=3)
    for fk in range(10):
        fa = 2.0 * math.pi * fk / 10.0
        add_box(bm_r, (0.66, 0.16 * math.cos(fa), 0.30 + 0.16 * math.sin(fa)), (0.36, 0.014, 0.024), bevel=0.002, mat_idx=2, rot_euler=(fa, 0, 0))
    # Conical upper turret + twin hydraulic collar dampers (fde09c0cf9.jpg!) + clean square inspection bezel
    add_cylinder(bm_r, (0, 0, 0.72), (0, 0, 1.48), 0.44, 0.30, segs=28, mat_idx=0)
    add_cylinder(bm_r, (0, 0, 1.48), (0, 0, 1.82), 0.18, 0.18, segs=20, mat_idx=0)
    add_box(bm_r, (0.0, 0.35, 1.16), (0.24, 0.08, 0.24), bevel=0.025, mat_idx=0)
    add_box(bm_r, (0.0, 0.38, 1.16), (0.16, 0.03, 0.16), bevel=0.008, mat_idx=3)
    for sgn in (-1, 1):
        add_cylinder(bm_r, (sgn * 0.42, 0.18, 0.74), (sgn * 0.32, 0.24, 0.90), 0.055, 0.045, segs=12, mat_idx=0)
    # Rear elevation screw-jack actuator aligned directly to clevis at (0, -1.16, 2.06) — ZERO truss clipping!
    add_box(bm_r, (0.0, -0.50, 0.46), (0.24, 0.18, 0.16), bevel=0.01, mat_idx=0)  # lower trunnion clevis
    add_cylinder(bm_r, (0.0, -0.52, 0.50), (0.0, -0.84, 1.24), 0.105, 0.095, segs=16, mat_idx=0)
    add_cylinder(bm_r, (0.0, -0.84, 1.24), (0.0, -1.16, 2.04), 0.052, 0.052, segs=14, mat_idx=2)
    add_cylinder(bm_r, (0.0, -1.16, 2.04), (0.0, -1.18, 2.10), 0.088, 0.088, segs=14, mat_idx=0)  # upper clevis collar
    finalize_obj(bm_r, "SPS49_Rot_Mesh", mats, parent=rot_node)

    # --- Elevation Tilting Wide Stepped-Ellipse Parabolic Reflector (7.30 m x 2.85 m = 2.56:1! f6e0b9b2b5.jpg!) ---
    tilt_node = make_empty("SPS49_Tilt", loc=(0, 0, 1.82), parent=rot_node, size=0.35)
    bm_t = bmesh.new()
    # Horizontal cylindrical torque crossbeam & circular trunnion boss plates (952356581c.jpg & fab2de3020.jpg!)
    add_cylinder(bm_t, (-0.72, 0.0, 0.0), (0.72, 0.0, 0.0), 0.18, 0.18, segs=24, mat_idx=0)
    for sgn in (-1, 1):
        add_box(bm_t, (sgn * 0.70, 0.0, 0.0), (0.08, 0.54, 0.54), bevel=0.012, mat_idx=0)
        add_cylinder(bm_t, (sgn * 0.72, 0.0, 0.0), (sgn * 0.77, 0.0, 0.0), 0.16, 0.16, segs=18, mat_idx=0)

    W, H = 7.30, 2.85  # Authentic wide shallow 2.56:1 stepped-ellipse aspect ratio!
    def refl_pt(x, z):
        y = -0.32 + 0.095 * (x * x) + 0.085 * (z * z)
        return Vector((x, y, 1.55 + z))

    def half_h_at_x(ax):
        if ax < 1.80: return H * 0.50
        if ax < 2.50: return H * 0.42
        if ax < 3.10: return H * 0.33
        return H * 0.23

    # 24 Fine Dense Horizontal Curved Reflector Bars (cleanly clipped to stepped ellipse!)
    n_hb = 24
    n_seg_x = 28
    for j in range(n_hb):
        zf = -1.0 + 2.0 * j / (n_hb - 1)
        z = zf * (H * 0.50)
        max_x = 3.65 if abs(z) <= H * 0.23 else (3.10 if abs(z) <= H * 0.33 else (2.50 if abs(z) <= H * 0.42 else 1.80))
        pts = [refl_pt(-max_x + 2.0 * max_x * k / n_seg_x, z) for k in range(n_seg_x + 1)]
        for k in range(n_seg_x):
            add_beam(bm_t, pts[k], pts[k + 1], 0.024, mat_idx=1)

    # 17 Smooth Curved Vertical Reflector Stiffener Ribs
    xs_rib = np.linspace(-3.60, 3.60, 17)
    for rx in xs_rib:
        hh = half_h_at_x(abs(rx))
        pts = [refl_pt(rx, -hh + 2.0 * hh * k / 10) for k in range(11)]
        for k in range(10):
            add_beam(bm_t, pts[k], pts[k + 1], 0.030, mat_idx=1)

    # SLEEK TAPERED NARROW REAR PARABOLIC TRUSS SPINE (NOT a boxy rear cage! ece5582fce.jpg & 89ee7db3b9.jpg!)
    def spine_pt(x, z_off=0.0):
        y = -1.78 + 0.115 * (x * x)
        return Vector((x, y, 1.55 + z_off))

    xs_tr = [-3.20, -2.40, -1.60, -0.80, 0.0, 0.80, 1.60, 2.40, 3.20]
    for k in range(len(xs_tr) - 1):
        add_beam(bm_t, spine_pt(xs_tr[k],  0.22), spine_pt(xs_tr[k + 1],  0.22), 0.058, mat_idx=0)
        add_beam(bm_t, spine_pt(xs_tr[k], -0.22), spine_pt(xs_tr[k + 1], -0.22), 0.058, mat_idx=0)
        add_beam(bm_t, spine_pt(xs_tr[k], -0.22), spine_pt(xs_tr[k + 1],  0.22), 0.042, mat_idx=0)
    for xt in xs_tr:
        hh = half_h_at_x(abs(xt)) * 0.86
        add_beam(bm_t, spine_pt(xt, -0.22), spine_pt(xt, 0.22), 0.048, mat_idx=0)
        add_beam(bm_t, spine_pt(xt,  0.22), refl_pt(xt,  hh), 0.048, mat_idx=0)
        add_beam(bm_t, spine_pt(xt, -0.22), refl_pt(xt, -hh), 0.048, mat_idx=0)
    # Lower cradle & pinned rear clevis bar at (0, -1.16, 0.24) meeting the elevation jack cleanly!
    for sgn in (-1, 1):
        add_beam(bm_t, (sgn * 0.66, -0.12, 0.0), spine_pt(sgn * 0.80, -0.22), 0.075, mat_idx=0)
        add_beam(bm_t, (sgn * 0.66, -0.12, 0.0), refl_pt(sgn * 0.80, -1.20), 0.075, mat_idx=0)
        add_beam(bm_t, (sgn * 0.66, -0.12, 0.0), (sgn * 0.56, -1.16, 0.24), 0.072, mat_idx=0)
        add_beam(bm_t, (sgn * 0.56, -1.16, 0.24), spine_pt(sgn * 0.80, -0.22), 0.072, mat_idx=0)
    add_beam(bm_t, (-0.56, -1.16, 0.24), (0.56, -1.16, 0.24), 0.080, mat_idx=0)

    # FORWARD CANTILEVERED OPEN-TRUSS FEED BOOM + STEPPED RIBBED FEED HORN + LOWER ELBOW + OPEN IFF BAR!
    n_fb = 7
    for sgn in (-1, 1):
        p_t0, p_t1 = Vector((sgn * 0.62, 0.10, 0.16)), Vector((sgn * 0.36, 2.75, 0.56))
        p_b0, p_b1 = Vector((sgn * 0.62, 0.10, -0.14)), Vector((sgn * 0.36, 2.75, 0.36))
        add_beam(bm_t, p_t0, p_t1, 0.058, mat_idx=0)
        add_beam(bm_t, p_b0, p_b1, 0.058, mat_idx=0)
        for k in range(n_fb):
            f0, f1 = k / n_fb, (k + 1) / n_fb
            add_beam(bm_t, p_t0.lerp(p_t1, f0), p_b0.lerp(p_b1, f0), 0.038, mat_idx=0)
            add_beam(bm_t, p_b0.lerp(p_b1, f0), p_t0.lerp(p_t1, f1), 0.036, mat_idx=0)
    for k in range(n_fb + 1):
        f = k / n_fb
        add_beam(bm_t, (-(0.62 - 0.26 * f), 0.10 + 2.65 * f, 0.16 + 0.40 * f),
                 ( (0.62 - 0.26 * f), 0.10 + 2.65 * f, 0.16 + 0.40 * f), 0.040, mat_idx=0)
    # Stepped/ribbed flared waveguide feed horn + lower waveguide elbow seated cleanly onto boom!
    fh_rings = [(2.65, 0.15, 0.18, 0.64), (2.15, 0.19, 0.32, 0.74), (1.45, 0.23, 0.54, 0.84), (1.05, 0.25, 0.68, 0.90)]
    r_verts = [[bm_t.verts.new(Vector(p)) for p in [(-hw, yf, zc - hh * 0.5), (hw, yf, zc - hh * 0.5),
                                                    (hw, yf, zc + hh * 0.5), (-hw, yf, zc + hh * 0.5)]]
               for yf, hw, hh, zc in fh_rings]
    for i in range(len(r_verts) - 1):
        ra, rb = r_verts[i], r_verts[i + 1]
        for k in range(4):
            bm_t.faces.new((ra[k], ra[(k + 1) % 4], rb[(k + 1) % 4], rb[k])).material_index = 0
    bm_t.faces.new(list(reversed(r_verts[0]))).material_index = 0
    bm_t.faces.new(r_verts[-1]).material_index = 3
    for yf_r, hh_r, zc_r in ((2.35, 0.26, 0.70), (1.90, 0.42, 0.78), (1.45, 0.56, 0.85)):
        for sgn in (-1, 1):
            add_box(bm_t, (sgn * 0.24, yf_r, zc_r), (0.038, 0.038, hh_r), bevel=0.004, mat_idx=0)
    # Waveguide elbow connecting boom nose into feed horn & IFF bridge!
    add_box(bm_t, (0.0, 2.35, 0.50), (0.24, 0.42, 0.18), bevel=0.01, mat_idx=0)
    # Open-channel IFF dipole bar mounted cleanly at boom nose (ece5582fce.jpg & f6e0b9b2b5.jpg!)
    add_box(bm_t, (0.0, 2.86, 0.48), (2.40, 0.24, 0.05), bevel=0.006, mat_idx=0)
    add_box(bm_t, (0.0, 2.86, 0.28), (2.40, 0.24, 0.05), bevel=0.006, mat_idx=0)
    add_box(bm_t, (0.0, 2.75, 0.38), (2.40, 0.05, 0.22), bevel=0.006, mat_idx=0)
    for sgn in (-1, 1):
        add_box(bm_t, (sgn * 1.18, 2.86, 0.38), (0.05, 0.24, 0.22), bevel=0.006, mat_idx=0)

    finalize_obj(bm_t, "SPS49_Tilt_Mesh", mats, parent=tilt_node)
    bpy.context.view_layer.update()
    tris = sum(sum(max(1, len(p.vertices) - 2) for p in o.data.polygons) for o in bpy.data.objects if o.type == 'MESH')
    print(f"[SPS-49 Pass 2] tris={tris}")

    gltf_path = os.path.join(out_dir, "sps49.gltf")
    bpy.ops.export_scene.gltf(filepath=gltf_path, export_format='GLTF_SEPARATE', export_yup=True,
                              export_texcoords=True, export_normals=True, export_materials='EXPORT',
                              export_cameras=False, export_lights=False)

    scene, cam, cam_d = setup_studio(0.0)
    shoot(scene, cam, cam_d, (12.8, 13.2, 5.8), (0.0, 0.3, 3.0), "sps49_1_front34.png")
    shoot(scene, cam, cam_d, (-11.8, -12.6, 5.2), (0.0, 0.0, 2.9), "sps49_3_rear_pedestal.png")
    # Demonstrate UPSPOT MODE (+12 deg upward elevation tilt on SPS49_Tilt!) in Ortho Side!
    tilt_node.rotation_euler = (math.radians(12.0), 0.0, 0.0)
    bpy.context.view_layer.update()
    shoot(scene, cam, cam_d, (16.5, 0.4, 3.2), (0.0, 0.4, 3.2), "sps49_2_side_upspot.png", ortho_scale=13.0)


# =============================================================================
# 3. AN/SPQ-9B X-BAND HORIZON-SEARCH RADAR (PASS 2 AAA)
# =============================================================================
def build_spq9b():
    reset_scene()
    out_dir = os.path.join(BASE_OUT, "spq9b")
    tex_dir = os.path.join(out_dir, "textures")
    p_alb, p_nrm, p_orm = generate_navy_pbr_textures(tex_dir, "spq9b_haze", (0.62, 0.65, 0.68), 0.44, 0.24, seed=901, add_grid=False)
    p_rad_alb, p_rad_nrm, p_rad_orm = generate_navy_pbr_textures(tex_dir, "spq9b_radome", (0.76, 0.78, 0.80), 0.26, 0.06, seed=902, add_grid=False)

    m_haze   = make_tex_mat("Mat_SPQ9B_Housing", p_alb, p_nrm, p_orm, nrm_strength=0.68)
    m_radome = make_tex_mat("Mat_SPQ9B_Radome", p_rad_alb, p_rad_nrm, p_rad_orm, nrm_strength=0.28)
    m_steel  = make_solid_mat("Mat_SPQ9B_MachinedSteel", (0.62, 0.65, 0.68), rough=0.26, metal=0.86)
    m_cable  = make_solid_mat("Mat_SPQ9B_RubberCable", (0.10, 0.11, 0.12), rough=0.72, metal=0.08)
    m_vent   = make_solid_mat("Mat_SPQ9B_LouverVent", (0.08, 0.09, 0.10), rough=0.88, metal=0.22)
    m_plac   = make_solid_mat("Mat_SPQ9B_RFPlacard", (0.76, 0.72, 0.54), rough=0.45, metal=0.10)
    mats = [m_haze, m_radome, m_steel, m_cable, m_vent, m_plac]

    root = make_empty("SPQ9B", size=0.35)

    # --- Fixed Navy Haze Grey Base Mounting Flange + Metallic Hex Bolts (SPQ9B_Base) ---
    bm_b = bmesh.new()
    add_cylinder(bm_b, (0, 0, 0.00), (0, 0, 0.07), 0.48, 0.48, segs=32, mat_idx=0)
    add_cylinder(bm_b, (0, 0, 0.07), (0, 0, 0.26), 0.39, 0.39, segs=28, mat_idx=0)
    for k in range(16):
        a = 2.0 * math.pi * k / 16.0
        add_cylinder(bm_b, (0.43 * math.cos(a), 0.43 * math.sin(a), 0.07),
                     (0.43 * math.cos(a), 0.43 * math.sin(a), 0.105), 0.015, 0.015, segs=6, mat_idx=2)
    finalize_obj(bm_b, "SPQ9B_Base", mats, parent=root)

    # --- Navy Haze Grey Rotary Pedestal + Machined Bearing Rings + 7 Open-Ended Louver Hoods + Smooth Molded Radome ---
    rot_node = make_empty("SPQ9B_Rot", loc=(0, 0, 0.26), parent=root, size=0.30)
    bm_r = bmesh.new()
    # Navy Haze Grey pedestal with exposed machined steel bearing rings & rotary drive machinery (SPQ-9/images.jpg!)
    add_cylinder(bm_r, (0, 0, 0.00), (0, 0, 0.46), 0.39, 0.42, segs=28, mat_idx=0)
    add_cylinder(bm_r, (0, 0, 0.44), (0, 0, 0.50), 0.44, 0.44, segs=28, mat_idx=2)  # machined metallic bearing ring!
    add_cylinder(bm_r, (0, 0, 0.50), (0, 0, 0.60), 0.47, 0.47, segs=28, mat_idx=0)
    # Exposed rotary drive motor/gearbox detail on port flank (-X) under radome overhang
    add_cylinder(bm_r, (-0.36, -0.05, 0.24), (-0.54, -0.05, 0.24), 0.11, 0.10, segs=16, mat_idx=2)

    # Side-mounted rectangular electronics/receiver box + saddle bracket + hinged clasps + flat RF placard (images.jpg!)
    add_box(bm_r, (0.0, 0.42, 0.22), (0.86, 0.36, 0.50), bevel=0.032, mat_idx=0, segs=3)
    add_box(bm_r, (0.0, 0.603, 0.22), (0.12, 0.004, 0.12), bevel=0.001, mat_idx=5)  # flat printed RF placard!
    # Contoured top saddle mounting bracket & dual metallic cable glands (NOT raw black blocks!)
    add_box(bm_r, (0.0, 0.34, 0.50), (0.68, 0.14, 0.06), bevel=0.012, mat_idx=0)
    for sgn in (-1, 1):
        add_cylinder(bm_r, (sgn * 0.22, 0.42, 0.47), (sgn * 0.22, 0.42, 0.53), 0.032, 0.028, segs=12, mat_idx=2)
        add_box(bm_r, (sgn * 0.35, 0.60, 0.22), (0.036, 0.024, 0.085), bevel=0.006, mat_idx=2)
    # Smooth sweeping multi-cable umbilical loops routing cleanly from under radome into side box!
    for sgn in (-1, 1):
        for off_y, off_z in ((0.0, 0.0), (0.04, -0.05)):
            pts = [
                (sgn * 0.34, 0.08 + off_y, 0.48),
                (sgn * 0.50, 0.14 + off_y, 0.42 + off_z),
                (sgn * 0.56, 0.26 + off_y, 0.32 + off_z),
                (sgn * 0.54, 0.38 + off_y, 0.22 + off_z),
                (sgn * 0.43, 0.42 + off_y, 0.20 + off_z),
            ]
            add_tube_path(bm_r, pts, r=0.018, segs=10, mat_idx=3)

    # SYMMETRICAL BACK-TO-BACK DUAL-FACE CONVEX RADOMES (+Y AND -Y) + SYMMETRICAL 7-TIER CONNECTING LOUVERS!
    W_rad, H_rad = 2.02, 1.78
    z_bot = 0.60
    n_u, n_v = 24, 18
    for sgn_y in (1, -1):
        rad_grid = []
        for iv in range(n_v + 1):
            vf = iv / n_v
            z = z_bot + H_rad * vf
            hw = (W_rad * 0.5) * (1.0 - 0.12 * vf) + 0.03
            # Symmetrical inward taper toward top on BOTH front (+Y) and rear (-Y) faces!
            y_face = sgn_y * (0.44 - 0.22 * (vf ** 1.25))
            row = []
            for iu in range(n_u + 1):
                uf = -1.0 + 2.0 * iu / n_u
                x = hw * uf
                bulge = sgn_y * (0.025 + 0.185 * (math.cos(uf * math.pi * 0.5) ** 0.55) * (math.sin(vf * math.pi) ** 0.55))
                row.append(bm_r.verts.new(Vector((x, y_face + bulge, z))))
            rad_grid.append(row)
        for iv in range(n_v):
            for iu in range(n_u):
                verts_f = ((rad_grid[iv][iu], rad_grid[iv][iu + 1], rad_grid[iv + 1][iu + 1], rad_grid[iv + 1][iu])
                           if sgn_y > 0 else
                           (rad_grid[iv][iu + 1], rad_grid[iv][iu], rad_grid[iv + 1][iu], rad_grid[iv + 1][iu + 1]))
                f = bm_r.faces.new(verts_f)
                f.material_index = 1
                f.smooth = True
        # Chamfered perimeter bezel flange blending inward into the symmetrical connecting louver center!
        rim_pts = (rad_grid[0] + [rad_grid[iv][-1] for iv in range(1, n_v + 1)] +
                   list(reversed(rad_grid[-1]))[1:] + [rad_grid[iv][0] for iv in range(n_v - 1, -1, -1)])
        rim_back = [bm_r.verts.new(v.co + Vector((0.0, -sgn_y * 0.075, 0.0))) for v in rim_pts]
        for k in range(len(rim_pts) - 1):
            verts_r = ((rim_pts[k], rim_back[k], rim_back[k + 1], rim_pts[k + 1])
                       if sgn_y > 0 else
                       (rim_back[k], rim_pts[k], rim_pts[k + 1], rim_back[k + 1]))
            f = bm_r.faces.new(verts_r)
            f.material_index = 0
            f.smooth = True

    # Symmetrical recessed dark inner plenum core centered cleanly at Y=0 between both radomes
    add_box(bm_r, (0.0, 0.0, z_bot + H_rad * 0.48), (W_rad * 0.86, 0.42, H_rad * 0.88), bevel=0.02, mat_idx=4)

    # 7 SYMMETRICAL OPEN-ENDED HORIZONTAL LOUVER HOODS CONNECTING FRONT & REAR RADOMES!
    n_tiers = 7
    for ti in range(n_tiers):
        vf0 = ti / n_tiers
        vf1 = (ti + 1) / n_tiers
        z0 = z_bot + H_rad * vf0
        z1 = z_bot + H_rad * vf1
        hw0 = (W_rad * 0.5) * (1.0 - 0.12 * vf0) + 0.045  # stepped overhang on BOTH left & right sides!
        hw1 = (W_rad * 0.5) * (1.0 - 0.12 * vf1) + 0.015
        hy0 = 0.40 - 0.21 * (vf0 ** 1.25)
        hy1 = 0.40 - 0.21 * (vf1 ** 1.25)
        r_bot = [
            bm_r.verts.new(Vector((-hw0, -hy0, z0 + 0.024))),
            bm_r.verts.new(Vector(( hw0, -hy0, z0 + 0.024))),
            bm_r.verts.new(Vector(( hw0,  hy0, z0 + 0.024))),
            bm_r.verts.new(Vector((-hw0,  hy0, z0 + 0.024))),
        ]
        r_top = [
            bm_r.verts.new(Vector((-hw1, -hy1, z1))),
            bm_r.verts.new(Vector(( hw1, -hy1, z1))),
            bm_r.verts.new(Vector(( hw1,  hy1, z1))),
            bm_r.verts.new(Vector((-hw1,  hy1, z1))),
        ]
        for k in range(4):
            kn = (k + 1) % 4
            bm_r.faces.new((r_bot[k], r_bot[kn], r_top[kn], r_top[k])).material_index = 0
        bm_r.faces.new(list(reversed(r_bot))).material_index = 4  # dark open vent undercut!
        bm_r.faces.new(r_top).material_index = 0

    finalize_obj(bm_r, "SPQ9B_Rot_Mesh", mats, parent=rot_node, split_sharp=45.0)
    bpy.context.view_layer.update()
    tris = sum(sum(max(1, len(p.vertices) - 2) for p in o.data.polygons) for o in bpy.data.objects if o.type == 'MESH')
    print(f"[SPQ-9B Pass 2] tris={tris}")

    gltf_path = os.path.join(out_dir, "spq9b.gltf")
    bpy.ops.export_scene.gltf(filepath=gltf_path, export_format='GLTF_SEPARATE', export_yup=True,
                              export_texcoords=True, export_normals=True, export_materials='EXPORT',
                              export_cameras=False, export_lights=False)

    scene, cam, cam_d = setup_studio(0.0)
    shoot(scene, cam, cam_d, (4.8, 5.2, 2.5), (0.0, 0.0, 1.35), "spq9b_1_front34.png")
    shoot(scene, cam, cam_d, (-4.8, -5.0, 2.5), (0.0, 0.0, 1.35), "spq9b_2_rear34.png")
    shoot(scene, cam, cam_d, (7.5, 0.0, 1.35), (0.0, 0.0, 1.35), "spq9b_3_ortho_side.png", ortho_scale=5.4)


if __name__ == "__main__":
    build_sps48()
    build_sps49()
    build_spq9b()
