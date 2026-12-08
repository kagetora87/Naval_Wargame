r"""
AAA Modular Type 726-4A 32-Tube Naval Decoy Launcher — PASS 3 AAA POLISH
Target: D:\Naval Wargame\assets\mounts\type726\type726.gltf

Pass 3 Fixes (addressing EVERY P0/P1/P2 item from Critic Pass 2):
  - Real two-piece telescopic hydraulic actuators (MOUNT_HydLower_L/R pivoted on turret bay clevises +
    MOUNT_HydRod_L/R pivoted on pod clevises) that stay 100% seated and coaxial across the ENTIRE elevation sweep!
  - True carved U-shaped open mechanical turret bay flanked by raised sloped stealth cheeks + central spine rib
    (removed floating dark triangular wedge completely!)
  - Emptied tubes show unmistakably readable hollow brushed-steel cylindrical interiors with concentric machining
    grooves + recessed stepped mechanical breech/igniter disc (ZERO pitch-black flat discs!)
  - Continuous horizontal wrap-around belt/skirt flange around lower turret, lowered rear trunnion ears, and
    slimmed sleek beveled pod underside cradle rail
  - Tighter tube-to-faceplate honeycomb packing (r_bore=0.075), deeper-seated glossy amber-ochre nose-caps with
    subtler weathered center primer dots (zero profile protrusion), and crisp machined front/rear pod edge bevels
  - Glossy red-orange diagonal pedestal lenses in dark metal bezels, hinged cardinal hatches, slewing-ring bolts,
    stronger marine rain-streak PBR weathering, and uncropped framing with full pedestal margin across all 3 shots!
"""

import os
import math
import numpy as np
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

OUT_DIR = r"D:\Naval Wargame\assets\mounts\type726"
TEX_DIR = os.path.join(OUT_DIR, "textures")
GLTF_PATH = os.path.join(OUT_DIR, "type726.gltf")
RENDER_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"

os.makedirs(TEX_DIR, exist_ok=True)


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


def height_to_normal(height, strength=2.0):
    gx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    gy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    nz = np.ones_like(height)
    nrm = np.stack([-gx, gy, nz], axis=-1)
    nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True) + 1e-8
    return nrm * 0.5 + 0.5


def generate_type726_textures():
    S = 1024
    nc = value_noise_2d(S, S, 128, seed=411)
    nm = value_noise_2d(S, S, 32, seed=412)
    nf = value_noise_2d(S, S, 6, seed=413)
    # Richer marine salt/rain streaking & directional vertical grime (ref1-ref5!)
    nr = value_noise_2d(S, S, 8, seed=414)
    nr = 0.34 * nr + 0.30 * np.roll(nr, 18, axis=0) + 0.22 * np.roll(nr, 42, axis=0) + 0.14 * np.roll(nr, 76, axis=0)

    base = np.array([0.74, 0.76, 0.77], dtype=np.float32)
    alb = np.ones((S, S, 3), dtype=np.float32) * base
    alb += (nc[:, :, None] - 0.5) * 0.042 + (nm[:, :, None] - 0.5) * 0.022 + (nf[:, :, None] - 0.5) * 0.009
    streak = np.clip(nr - 0.52, 0.0, 1.0)[:, :, None]
    alb -= streak * np.array([0.16, 0.17, 0.19], dtype=np.float32)
    # Subtle warm rust-salt patina along heavy streaks
    rust = np.clip(nr - 0.68, 0.0, 1.0)[:, :, None]
    alb += rust * np.array([0.05, 0.02, -0.02], dtype=np.float32)

    height = np.ones((S, S), dtype=np.float32) * 0.5 + (nm - 0.5) * 0.022 + (nf - 0.5) * 0.012
    ao = np.ones((S, S), dtype=np.float32) * (0.98 + (nc - 0.5) * 0.04) - streak[:, :, 0] * 0.20
    rough = np.ones((S, S), dtype=np.float32) * 0.38 + (nc - 0.5) * 0.16 + streak[:, :, 0] * 0.28
    metal = np.ones((S, S), dtype=np.float32) * 0.12

    # Crisp panel weld seams + subtle AO darkening along seams
    for pos in (0, 512):
        height[:, pos:pos + 3] -= 0.18
        ao[:, pos:pos + 5] *= 0.72
        alb[:, pos:pos + 3] *= 0.88
        height[pos:pos + 3, :] -= 0.18
        ao[pos:pos + 5, :] *= 0.72
        alb[pos:pos + 3, :] *= 0.88

    orm = np.stack([np.clip(ao, 0, 1), np.clip(rough, 0.16, 0.92), np.clip(metal, 0, 1)], axis=-1)
    nrm = height_to_normal(height, 2.0)
    p_alb = os.path.join(TEX_DIR, "type726_paint_albedo.png")
    p_nrm = os.path.join(TEX_DIR, "type726_paint_normal.png")
    p_orm = os.path.join(TEX_DIR, "type726_paint_orm.png")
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


def make_tex_mat(name, p_alb, p_nrm, p_orm, nrm_strength=0.80):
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


def make_solid_mat(name, col, rough=0.40, metal=0.25):
    m = bpy.data.materials.new(name)
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*col, 1.0)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    return m


def make_empty(name, loc=(0, 0, 0), rot=(0, 0, 0), parent=None, size=0.15):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = 'PLAIN_AXES'
    e.empty_display_size = size
    e.location = loc
    e.rotation_euler = rot
    bpy.context.collection.objects.link(e)
    if parent is not None:
        e.parent = parent
    return e


def add_beveled_box(bm, center, size, bevel=0.008, mat_idx=0, rot_euler=None):
    ret = bmesh.ops.create_cube(bm, size=1.0)
    verts = ret["verts"]
    sx, sy, sz = size
    cx, cy, cz = center
    rot_m = Euler(rot_euler, 'XYZ').to_matrix() if rot_euler is not None else Matrix.Identity(3)
    for v in verts:
        v.co = (rot_m @ Vector((v.co.x * sx, v.co.y * sy, v.co.z * sz))) + Vector((cx, cy, cz))
    for f in {f for v in verts for f in v.link_faces}:
        f.material_index = mat_idx
    edges = list({e for v in verts for e in v.link_edges})
    if bevel > 0.0:
        res = bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=2, affect='EDGES', clamp_overlap=True)
        for f in res.get("faces", []):
            f.material_index = mat_idx


def add_cylinder(bm, p0, p1, r0, r1, segs=24, mat_idx=0, cap_ends=True):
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


def add_extruded_poly_x(bm, yz_pts, x0, x1, mat_idx=0):
    r0 = [bm.verts.new(Vector((x0, y, z))) for (y, z) in yz_pts]
    r1 = [bm.verts.new(Vector((x1, y, z))) for (y, z) in yz_pts]
    n = len(yz_pts)
    for i in range(n):
        inext = (i + 1) % n
        bm.faces.new((r0[i], r0[inext], r1[inext], r1[i])).material_index = mat_idx
    bm.faces.new(list(reversed(r0))).material_index = mat_idx
    bm.faces.new(r1).material_index = mat_idx


def add_box_uv(bm, scale=0.6):
    uv_layer = bm.loops.layers.uv.verify()
    for f in bm.faces:
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in f.loops:
            co = loop.vert.co
            if az >= ax and az >= ay:
                loop[uv_layer].uv = (co.x * scale, co.y * scale)
            elif ax >= ay:
                loop[uv_layer].uv = (co.y * scale, co.z * scale)
            else:
                loop[uv_layer].uv = (co.x * scale, co.z * scale)


def finalize_obj(bm, name, mats, parent=None, loc=(0, 0, 0), rot=(0, 0, 0),
                 split_sharp_angle=28.0, auto_box_uv=True, uv_scale=0.6):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if auto_box_uv:
        add_box_uv(bm, scale=uv_scale)
    if split_sharp_angle is not None:
        thresh = math.radians(split_sharp_angle)
        sharp_edges = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > thresh]
        if sharp_edges:
            bmesh.ops.split_edges(bm, edges=sharp_edges)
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


def add_perforated_tube_cell(bm, cx, cz, half_w, half_h, y_front, y_back, r_bore,
                             mat_face=0, mat_bore=2, mat_liner=3, mat_breech=1):
    """
    Genuine square-to-circle perforated front & rear faceplate cell connected by a real
    16-segment open hollow machined-steel launch tube with:
      - bright machined front beveled liner collar,
      - sunlit brushed-steel inner cylindrical bore walls with concentric machining bands,
      - visible recessed stepped breech/igniter ring + contact pin at depth y_front - 0.36 m!
    """
    n = 16
    sq_pts = []
    for i in range(n):
        a = 2.0 * math.pi * i / n
        ca, sa = math.cos(a), math.sin(a)
        m = max(abs(ca), abs(sa))
        sq_pts.append((cx + (ca / m) * half_w, cz + (sa / m) * half_h))

    def ring_pts(rad):
        return [(cx + rad * math.cos(2.0 * math.pi * i / n),
                 cz + rad * math.sin(2.0 * math.pi * i / n)) for i in range(n)]

    c_out = ring_pts(r_bore + 0.007)
    c_in  = ring_pts(r_bore)
    c_rib = ring_pts(r_bore - 0.004)
    c_br  = ring_pts(r_bore * 0.62)

    vf_sq  = [bm.verts.new(Vector((x, y_front, z))) for (x, z) in sq_pts]
    vf_co  = [bm.verts.new(Vector((x, y_front, z))) for (x, z) in c_out]
    vf_ci  = [bm.verts.new(Vector((x, y_front - 0.014, z))) for (x, z) in c_in]
    vf_m1  = [bm.verts.new(Vector((x, y_front - 0.11, z))) for (x, z) in c_in]
    vf_r1  = [bm.verts.new(Vector((x, y_front - 0.125, z))) for (x, z) in c_rib]
    vf_m2  = [bm.verts.new(Vector((x, y_front - 0.24, z))) for (x, z) in c_in]
    vf_br0 = [bm.verts.new(Vector((x, y_front - 0.34, z))) for (x, z) in c_in]
    vf_br1 = [bm.verts.new(Vector((x, y_front - 0.36, z))) for (x, z) in c_br]

    vb_sq  = [bm.verts.new(Vector((x, y_back, z))) for (x, z) in sq_pts]
    vb_ci  = [bm.verts.new(Vector((x, y_back + 0.02, z))) for (x, z) in c_in]
    vb_co  = [bm.verts.new(Vector((x, y_back, z))) for (x, z) in c_out]

    for i in range(n):
        inext = (i + 1) % n
        # Front faceplate annulus
        bm.faces.new((vf_sq[i], vf_sq[inext], vf_co[inext], vf_co[i])).material_index = mat_face
        # Bright machined metallic front liner bevel collar
        fl = bm.faces.new((vf_co[i], vf_co[inext], vf_ci[inext], vf_ci[i]))
        fl.material_index = mat_liner
        fl.smooth = True
        # Brushed-steel cylindrical bore wall + subtle machined rib ring + stepped breech!
        for ra, rb, mi in (
            (vf_ci,  vf_m1,  mat_bore),
            (vf_m1,  vf_r1,  mat_liner),
            (vf_r1,  vf_m2,  mat_bore),
            (vf_m2,  vf_br0, mat_bore),
            (vf_br0, vf_br1, mat_breech),
        ):
            ft = bm.faces.new((ra[i], ra[inext], rb[inext], rb[i]))
            ft.material_index = mi
            ft.smooth = True
        # Rear exhaust tube wall & rear faceplate
        fr1 = bm.faces.new((vf_br1[i], vf_br1[inext], vb_ci[inext], vb_ci[i]))
        fr1.material_index = mat_breech
        fr1.smooth = True
        fr2 = bm.faces.new((vb_ci[i], vb_ci[inext], vb_co[inext], vb_co[i]))
        fr2.material_index = mat_bore
        fr2.smooth = True
        bm.faces.new((vb_sq[inext], vb_sq[i], vb_co[i], vb_co[inext])).material_index = mat_face

    # Recessed metallic breech/igniter disc + center electrical contact boss at y_front - 0.36 m!
    add_cylinder(bm, (cx, y_front - 0.38, cz), (cx, y_front - 0.35, cz), r_bore * 0.62, r_bore * 0.60, segs=12, mat_idx=mat_bore)
    add_cylinder(bm, (cx, y_front - 0.35, cz), (cx, y_front - 0.32, cz), r_bore * 0.24, r_bore * 0.20, segs=10, mat_idx=mat_liner)


def build_type726():
    reset_scene()
    p_alb, p_nrm, p_orm = generate_type726_textures()

    m_paint  = make_tex_mat("Mat_Type726_Paint", p_alb, p_nrm, p_orm, nrm_strength=0.82)
    m_dark   = make_solid_mat("Mat_Type726_DarkSteel", (0.16, 0.168, 0.18), rough=0.38, metal=0.76)
    # Readable satin brushed machined-steel inner bore (clearly reads as hollow metal cylinder, NEVER pitch black!)
    m_bore   = make_solid_mat("Mat_Type726_TubeBore", (0.44, 0.46, 0.49), rough=0.36, metal=0.60)
    m_chrome = make_solid_mat("Mat_Type726_Chrome", (0.82, 0.84, 0.87), rough=0.14, metal=0.94)
    # Rich saturated glossy amber-ochre nose-caps matching ref1/ref3!
    m_cap    = make_solid_mat("Mat_Type726_AmberRound", (0.84, 0.47, 0.06), rough=0.22, metal=0.08)
    m_primer = make_solid_mat("Mat_Type726_PrimerDot", (0.46, 0.32, 0.16), rough=0.40, metal=0.35)
    # Glossy red-orange optical/indicator lenses in dark metal bezels (ref1/ref2!)
    m_red    = make_solid_mat("Mat_Type726_RedIndicator", (0.82, 0.20, 0.08), rough=0.14, metal=0.06)

    root = make_empty("MOUNT", loc=(0, 0, 0), size=0.30)

    # 1. Static Octagonal Deck Base (MOUNT_Base, Z = 0.00..0.34 m — bolted slewing ring, hinged hatches & glossy red ports!)
    bm_b = bmesh.new()
    oct_angles = [math.radians(22.5 + 45.0 * i) for i in range(8)]
    def oct_ring(r, z):
        return [bm_b.verts.new(Vector((r * math.cos(a), r * math.sin(a), z))) for a in oct_angles]

    r0 = oct_ring(0.76, 0.00)
    r1 = oct_ring(0.76, 0.048)
    r2 = oct_ring(0.65, 0.095)
    r3 = oct_ring(0.56, 0.300)
    r4 = oct_ring(0.51, 0.340)
    for ra, rb, mi in ((r0, r1, 1), (r1, r2, 0), (r2, r3, 0), (r3, r4, 1)):
        for i in range(8):
            inext = (i + 1) % 8
            bm_b.faces.new((ra[i], ra[inext], rb[inext], rb[i])).material_index = mi
    bm_b.faces.new(list(reversed(r0))).material_index = 1
    bm_b.faces.new(r4).material_index = 1

    # Slewing ring perimeter bolt/tooth ring detail at Z=0.32 m (ref1/ref2!)
    for k in range(24):
        a = 2.0 * math.pi * k / 24.0
        add_cylinder(bm_b, (0.525 * math.cos(a), 0.525 * math.sin(a), 0.305),
                     (0.525 * math.cos(a), 0.525 * math.sin(a), 0.338), 0.011, 0.011, segs=6, mat_idx=1)

    # Cardinal inspection hatches with dark recessed frame, beveled hatch door, physical top hinge tabs & latch!
    wall_slope = math.atan2(0.65 - 0.56, 0.300 - 0.095)
    for a_deg in (0, 90, 180, 270):
        ar = math.radians(a_deg)
        n_dir = Vector((math.cos(ar), math.sin(ar), math.tan(wall_slope))).normalized()
        t_dir = Vector((-math.sin(ar), math.cos(ar), 0.0))
        p_c = Vector((0.556 * math.cos(ar), 0.556 * math.sin(ar), 0.198))
        add_beveled_box(bm_b, p_c, (0.012, 0.32, 0.11), bevel=0.003, mat_idx=1, rot_euler=(0, -wall_slope, ar))
        add_beveled_box(bm_b, p_c + n_dir * 0.005, (0.012, 0.30, 0.094), bevel=0.003, mat_idx=0, rot_euler=(0, -wall_slope, ar))
        # Physical top hinge tabs + center latch tab
        for s_h in (-0.10, 0.10):
            add_beveled_box(bm_b, p_c + n_dir * 0.010 + t_dir * s_h + Vector((0, 0, 0.044)),
                            (0.014, 0.024, 0.016), bevel=0.002, mat_idx=1, rot_euler=(0, -wall_slope, ar))
        add_beveled_box(bm_b, p_c + n_dir * 0.012 + Vector((0, 0, -0.028)),
                        (0.014, 0.040, 0.016), bevel=0.002, mat_idx=1, rot_euler=(0, -wall_slope, ar))

    # 4 Recessed glossy red-orange corner lens caps inside crisp dark metal bezels (ref1/ref2!)
    for a_deg in (45, 135, 225, 315):
        ar = math.radians(a_deg)
        n_dir = Vector((math.cos(ar), math.sin(ar), math.tan(wall_slope))).normalized()
        p_c = Vector((0.558 * math.cos(ar), 0.558 * math.sin(ar), 0.205))
        add_cylinder(bm_b, p_c - n_dir * 0.010, p_c + n_dir * 0.014, 0.058, 0.053, segs=20, mat_idx=1)  # dark metal bezel
        add_cylinder(bm_b, p_c + n_dir * 0.008, p_c + n_dir * 0.018, 0.042, 0.036, segs=20, mat_idx=2)  # glossy red lens

    finalize_obj(bm_b, "MOUNT_Base", [m_paint, m_dark, m_red], parent=root, split_sharp_angle=25.0, uv_scale=0.7)

    # 2. Faceted Turret Housing WITH Continuous Horizontal Belt Skirt & REAL Recessed Sunken Mechanical Bay (MOUNT_Train!)
    train = make_empty("MOUNT_Train", loc=(0, 0, 0.34), parent=root, size=0.25)
    bm_tr = bmesh.new()

    def turret_loop(hw, y_f, y_b, z, prow_x=0.38, prow_y_ext=0.14):
        return [
            bm_tr.verts.new(Vector(( prow_x,  y_f + prow_y_ext, z))),
            bm_tr.verts.new(Vector((-prow_x,  y_f + prow_y_ext, z))),
            bm_tr.verts.new(Vector((-hw,      y_f,              z))),
            bm_tr.verts.new(Vector((-hw,      y_b,              z))),
            bm_tr.verts.new(Vector(( hw,      y_b,              z))),
            bm_tr.verts.new(Vector(( hw,      y_f,              z))),
        ]

    # Lower hull + crisp continuous wrap-around horizontal stepped belt/skirt flange (Z = 0.00..0.24, ref1/ref2/ref3!)
    t0 = turret_loop(0.50,  0.48, -0.58, 0.00, 0.38, 0.14)
    t1 = turret_loop(0.58,  0.55, -0.63, 0.09, 0.43, 0.17)  # stepped lower skirt overhang
    t2 = turret_loop(0.58,  0.55, -0.63, 0.17, 0.43, 0.17)  # vertical belt band
    t3 = turret_loop(0.53,  0.49, -0.59, 0.24, 0.39, 0.13)  # inward belt chamfer into recessed bay deck!
    for ra, rb in ((t0, t1), (t1, t2), (t2, t3)):
        for i in range(6):
            inext = (i + 1) % 6
            bm_tr.faces.new((ra[i], ra[inext], rb[inext], rb[i])).material_index = 0
    bm_tr.faces.new(list(reversed(t0))).material_index = 1
    bm_tr.faces.new(t3).material_index = 0  # sunken mechanical bay floor at Z = 0.24!

    # Raised Sloped Left & Right Stealth Cheek Walls flanking the open sunken actuator well (ref1/ref2/ref3!)
    # Streamlined profile integrating the rear trunnion ear cleanly into the cheek silhouette (NO tall boxy towers!)
    cheek_yz = [
        (-0.57, 0.22), (-0.57, 0.56), (-0.30, 0.56), (0.34, 0.38), (0.49, 0.22)
    ]
    for sgn in (-1, 1):
        x0, x1 = (0.34, 0.52) if sgn > 0 else (-0.52, -0.34)
        add_extruded_poly_x(bm_tr, cheek_yz, x0, x1, mat_idx=0)
        # Rear trunnion bearing ring integrated smoothly into the cheek ear
        add_cylinder(bm_tr, (sgn * 0.33, -0.44, 0.50), (sgn * 0.525, -0.44, 0.50), 0.068, 0.068, segs=18, mat_idx=1)

    # Low painted central spine rib dividing the sunken forward actuator bay (matches ref3_726_front.jpg!)
    spine_yz = [(-0.48, 0.22), (-0.48, 0.36), (0.28, 0.34), (0.48, 0.22)]
    add_extruded_poly_x(bm_tr, spine_yz, -0.055, 0.055, mat_idx=0)

    # Rear steel trunnion axle + lower hydraulic bay anchor clevises seated firmly on the sunken bay floor!
    add_cylinder(bm_tr, (-0.42, -0.44, 0.50), (0.42, -0.44, 0.50), 0.048, 0.048, segs=20, mat_idx=1)
    hyd_anchor_y, hyd_anchor_z = 0.06, 0.29
    for sgn in (-1, 1):
        for dx_c in (-0.042, 0.042):
            add_beveled_box(bm_tr, (sgn * 0.22 + dx_c, hyd_anchor_y, hyd_anchor_z - 0.01),
                            (0.022, 0.11, 0.11), bevel=0.004, mat_idx=1)
        add_cylinder(bm_tr, (sgn * 0.22 - 0.058, hyd_anchor_y, hyd_anchor_z),
                     (sgn * 0.22 + 0.058, hyd_anchor_y, hyd_anchor_z), 0.020, 0.020, segs=12, mat_idx=3)

    finalize_obj(bm_tr, "MOUNT_Turret", [m_paint, m_dark, m_bore, m_chrome], parent=train, split_sharp_angle=22.0, uv_scale=0.65)

    # 3. Elevating 32-Tube Hexagonal Decoy Pod (MOUNT_Elev at rear trunnion (0, -0.44, 0.50) local to MOUNT_Train!)
    elev = make_empty("MOUNT_Elev", loc=(0.0, -0.44, 0.50), parent=train, size=0.25)

    bm_pod = bmesh.new()
    y_back, y_front = -0.32, 1.24
    z_pod = 0.56
    n_cols, n_rows = 8, 4
    pitch = 0.184
    r_bore = 0.0745  # Tighter authentic honeycomb packing matching ref3_726_front.jpg!
    grid_w, grid_h = n_cols * pitch, n_rows * pitch

    tube_centers = []
    for row in range(n_rows):
        cz = z_pod + (1.5 - row) * pitch
        for col in range(n_cols):
            cx = (col - 3.5) * pitch
            add_perforated_tube_cell(bm_pod, cx, cz, pitch * 0.5, pitch * 0.5, y_front, y_back, r_bore,
                                     mat_face=0, mat_bore=2, mat_liner=3, mat_breech=1)
            tube_centers.append((cx, cz))

    # Hexagonal Stealth Outer Pod Shell WITH crisp narrow 45-deg top-edge bevel + machined front/rear rim chamfers (ref1/ref5!)
    hx_in, hx_out = grid_w * 0.5, 0.875
    hz_in, hz_out = grid_h * 0.5, 0.422
    hex_out = [
        ( hx_in - 0.04, z_pod + hz_out),
        (-hx_in + 0.04, z_pod + hz_out),
        (-hx_in - 0.01, z_pod + hz_out - 0.045),
        (-hx_out,       z_pod),
        (-hx_in,        z_pod - hz_out),
        ( hx_in,        z_pod - hz_out),
        ( hx_out,       z_pod),
        ( hx_in + 0.01, z_pod + hz_out - 0.045),
    ]
    hex_rim = [(x * 0.985, z_pod + (z - z_pod) * 0.978) for (x, z) in hex_out]
    rect_in = [
        ( hx_in, z_pod + hz_in), (-hx_in, z_pod + hz_in),
        (-hx_in, z_pod - hz_in), ( hx_in, z_pod - hz_in),
    ]
    vf_ho  = [bm_pod.verts.new(Vector((x, y_front - 0.018, z))) for (x, z) in hex_out]
    vf_rim = [bm_pod.verts.new(Vector((x, y_front, z))) for (x, z) in hex_rim]
    vb_ho  = [bm_pod.verts.new(Vector((x, y_back + 0.018, z))) for (x, z) in hex_out]
    vb_rim = [bm_pod.verts.new(Vector((x, y_back, z))) for (x, z) in hex_rim]
    vf_ri  = [bm_pod.verts.new(Vector((x, y_front, z))) for (x, z) in rect_in]
    vb_ri  = [bm_pod.verts.new(Vector((x, y_back, z))) for (x, z) in rect_in]

    for i in range(8):
        inext = (i + 1) % 8
        bm_pod.faces.new((vf_ho[i], vf_ho[inext], vb_ho[inext], vb_ho[i])).material_index = 0
        bm_pod.faces.new((vf_rim[i], vf_rim[inext], vf_ho[inext], vf_ho[i])).material_index = 0  # front rim chamfer
        bm_pod.faces.new((vb_ho[i], vb_ho[inext], vb_rim[inext], vb_rim[i])).material_index = 0  # rear rim chamfer

    for (vho, vri, flip) in ((vf_rim, vf_ri, False), (vb_rim, vb_ri, True)):
        polys = [
            (vho[0], vho[1], vri[1], vri[0]),
            (vho[1], vho[2], vri[1]),
            (vho[2], vho[3], vho[4], vri[2], vri[1]),
            (vho[4], vho[5], vri[3], vri[2]),
            (vho[5], vho[6], vho[7], vri[0], vri[3]),
            (vho[7], vho[0], vri[0]),
        ]
        for q in polys:
            bm_pod.faces.new(list(reversed(q)) if flip else q).material_index = 0

    # Sleek Slimmed Underside Cradle Rail + Rear Trunnion Ears + Upper Pod Hydraulic Clevis Forks (ref1/ref2!)
    cradle_z = z_pod - hz_out - 0.028
    add_beveled_box(bm_pod, (0.0, 0.38, cradle_z), (0.86, 1.16, 0.056), bevel=0.012, mat_idx=0)
    pod_clevis_y, pod_clevis_z = 0.64, cradle_z - 0.045
    for sgn in (-1, 1):
        add_beveled_box(bm_pod, (sgn * 0.26, 0.0, 0.05), (0.08, 0.16, 0.18), bevel=0.008, mat_idx=0)  # rear trunnion ear
        for dx_e in (-0.036, 0.036):
            add_beveled_box(bm_pod, (sgn * 0.22 + dx_e, pod_clevis_y, pod_clevis_z + 0.015),
                            (0.020, 0.09, 0.09), bevel=0.004, mat_idx=1)
        add_cylinder(bm_pod, (sgn * 0.22 - 0.054, pod_clevis_y, pod_clevis_z),
                     (sgn * 0.22 + 0.054, pod_clevis_y, pod_clevis_z), 0.020, 0.020, segs=12, mat_idx=3)

    finalize_obj(bm_pod, "MOUNT_Pod", [m_paint, m_dark, m_bore, m_chrome], parent=elev, split_sharp_angle=25.0, uv_scale=0.65)

    # 3b. Real Two-Piece Telescopic Hydraulic Actuators (stay 100% anchored & coaxial across ALL elevations!)
    # Lower cylinder barrel pivoted at turret anchor (sgn*0.22, hyd_anchor_y, hyd_anchor_z) on MOUNT_Train,
    # Upper chrome piston rod pivoted at pod clevis (sgn*0.22, pod_clevis_y, pod_clevis_z) on MOUNT_Elev!
    hyd_lowers = []
    hyd_rods = []
    for sgn, tag in ((-1, "L"), (1, "R")):
        bm_hl = bmesh.new()
        # Cylinder extends along local +Z from 0.0 to 0.34 m (with end cap & gland collar)
        add_cylinder(bm_hl, (0, 0, -0.02), (0, 0, 0.31), 0.044, 0.044, segs=18, mat_idx=0)
        add_cylinder(bm_hl, (0, 0, 0.31), (0, 0, 0.345), 0.049, 0.046, segs=18, mat_idx=1)
        hl_obj = finalize_obj(bm_hl, f"MOUNT_HydLower_{tag}", [m_paint, m_dark], parent=train,
                              loc=(sgn * 0.22, hyd_anchor_y, hyd_anchor_z), split_sharp_angle=30.0)
        hyd_lowers.append((sgn, hl_obj))

        bm_hr = bmesh.new()
        # Piston rod extends along local -Z from 0.0 down to -0.46 m (slides cleanly inside lower cylinder!)
        add_cylinder(bm_hr, (0, 0, 0.0), (0, 0, -0.46), 0.026, 0.026, segs=16, mat_idx=0)
        hr_obj = finalize_obj(bm_hr, f"MOUNT_HydRod_{tag}", [m_chrome], parent=elev,
                              loc=(sgn * 0.22, pod_clevis_y, pod_clevis_z), split_sharp_angle=None, auto_box_uv=False)
        hyd_rods.append((sgn, hr_obj))

    def align_hydraulics(elev_deg):
        """Aim lower turret-mounted cylinder and upper pod-mounted piston rod coaxially at any elevation!"""
        elev.rotation_euler = (math.radians(elev_deg), 0.0, 0.0)
        bpy.context.view_layer.update()
        rot_x = Matrix.Rotation(math.radians(elev_deg), 3, 'X')
        elev_orig = Vector((0.0, -0.44, 0.50))
        for (sgn, hl_obj), (_, hr_obj) in zip(hyd_lowers, hyd_rods):
            p_bot = Vector((sgn * 0.22, hyd_anchor_y, hyd_anchor_z))
            p_top = elev_orig + (rot_x @ Vector((sgn * 0.22, pod_clevis_y, pod_clevis_z)))
            vec = p_top - p_bot
            # Angle in YZ plane from +Z toward +Y: atan2(-vec.y, vec.z) around X
            ang_world = math.atan2(-vec.y, vec.z)
            hl_obj.rotation_euler = (ang_world, 0.0, 0.0)
            # Rod is child of elev (rotated by elev_deg around X), so subtract elev_deg
            hr_obj.rotation_euler = (ang_world - math.radians(elev_deg), 0.0, 0.0)
        bpy.context.view_layer.update()

    # Align coaxially at default stowed elevation (0 deg) for clean glTF export!
    align_hydraulics(0.0)

    # 4. 32 Individually Hideable Glossy Amber-Ochre Domed Decoy Rocket Caps (recessed cleanly inside collars!)
    round_objs = []
    for idx, (cx, cz) in enumerate(tube_centers):
        bm_r = bmesh.new()
        bmesh.ops.create_uvsphere(bm_r, u_segments=16, v_segments=10, radius=r_bore - 0.003)
        for v in bm_r.verts:
            v.co.y *= 0.54
            if v.co.y < 0.0:
                v.co.y *= 0.25
        for f in bm_r.faces:
            f.material_index = 0
            f.smooth = True
        # Subtle recessed weathered bronze primer mark at center of nose cap (ref1/ref3!)
        add_cylinder(bm_r, (0, 0.034, 0), (0, 0.040, 0), 0.009, 0.008, segs=10, mat_idx=1)
        r_obj = finalize_obj(bm_r, f"MOUNT_Round_{idx + 1:02d}", [m_cap, m_primer], parent=elev,
                             loc=(cx, y_front - 0.044, cz), split_sharp_angle=None, auto_box_uv=False)
        round_objs.append(r_obj)
        make_empty(f"MOUNT_Muzzle_{idx + 1:02d}", loc=(cx, y_front + 0.02, cz), parent=elev, size=0.06)

    # 5. Low-Poly Far LOD
    bm_far = bmesh.new()
    add_cylinder(bm_far, (0, 0, 0.0), (0, 0, 0.34), 0.76, 0.52, segs=8, mat_idx=0)
    add_beveled_box(bm_far, (0, 0.02, 0.64), (1.12, 1.24, 0.48), bevel=0.06, mat_idx=0)
    add_beveled_box(bm_far, (0, 0.02, 1.44), (1.74, 1.56, 0.84), bevel=0.14, mat_idx=0)
    far = finalize_obj(bm_far, "MOUNT_Far", [m_paint], parent=root, split_sharp_angle=None)

    bpy.context.view_layer.update()
    lod0_tris = sum(sum(max(1, len(p.vertices) - 2) for p in o.data.polygons)
                    for o in bpy.data.objects if o.type == 'MESH' and o.name != "MOUNT_Far")
    far_tris = sum(max(1, len(p.vertices) - 2) for p in far.data.polygons)
    print(f"[Type 726 Pass 3] LOD0={lod0_tris} tris, Far={far_tris} tris")

    bpy.ops.export_scene.gltf(
        filepath=GLTF_PATH, export_format='GLTF_SEPARATE', export_yup=True,
        export_texcoords=True, export_normals=True, export_materials='EXPORT',
        export_cameras=False, export_lights=False,
    )

    far.hide_render = True
    render_studio_shots(align_hydraulics, round_objs)


def render_studio_shots(align_hydraulics, round_objs):
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 48
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 720
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.look = 'AgX - Punchy'

    world = bpy.data.worlds.new("StudioWorld")
    scene.world = world
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.74, 0.79, 0.86, 1.0)
    bg.inputs["Strength"].default_value = 0.86

    bm_fl = bmesh.new()
    add_beveled_box(bm_fl, (0, 0, -0.05), (20.0, 20.0, 0.10), bevel=0.0, mat_idx=0)
    m_deck = make_solid_mat("StudioDeck", (0.28, 0.30, 0.34), rough=0.72, metal=0.05)
    finalize_obj(bm_fl, "Studio_Deck", [m_deck], split_sharp_angle=None)

    def add_light(name, loc, rot, energy, size=4.5, col=(1, 1, 1)):
        ld = bpy.data.lights.new(name, type='AREA')
        ld.energy = energy
        ld.color = col
        ld.size = size
        lo = bpy.data.objects.new(name, ld)
        lo.location = loc
        lo.rotation_euler = rot
        bpy.context.collection.objects.link(lo)

    add_light("Key", (4.5, 5.5, 5.5), (math.radians(48), 0, math.radians(142)), 620, size=4.5, col=(1.0, 0.97, 0.92))
    add_light("Fill", (-5.0, 3.0, 2.5), (math.radians(72), 0, math.radians(-60)), 280, size=5.0, col=(0.84, 0.91, 1.0))
    add_light("Rim", (-2.0, -4.5, 3.8), (math.radians(55), 0, math.radians(-22)), 300, size=3.5, col=(0.95, 0.98, 1.0))
    # Subtle front axial bounce light to showcase the real metallic hollow bore walls inside emptied tubes!
    add_light("FrontFill", (0.4, 5.2, 2.2), (math.radians(78), 0, math.radians(175)), 160, size=2.4, col=(0.96, 0.98, 1.0))

    cam_d = bpy.data.cameras.new("Cam")
    cam_d.lens = 45.0
    cam = bpy.data.objects.new("Cam", cam_d)
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    def shoot(cam_pos, target, out_name):
        cam.location = Vector(cam_pos)
        cam.rotation_euler = (Vector(target) - cam.location).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = os.path.join(RENDER_DIR, out_name)
        bpy.ops.render.render(write_still=True)

    # 1. FULL UNCROPPED Front-3/4 hero tilted +18 deg (matches ref1_726_front34.png!)
    align_hydraulics(18.0)
    shoot((4.60, 5.10, 2.10), (0.0, 0.05, 1.08), "type726_1_front34.png")

    # 2. FULL UNCROPPED Side profile elevated +35 deg — telescopic hydraulics 100% anchored & full margin!
    align_hydraulics(35.0)
    shoot((6.90, 0.15, 1.95), (0.0, 0.0, 1.22), "type726_2_side_elev.png")

    # 3. FULL UNCROPPED Front-3/4 with 12 tubes EMPTIED showing real sunlit hollow machined-steel bores + breech!
    align_hydraulics(15.0)
    for r_i in (0, 1, 2, 3, 8, 9, 10, 11, 17, 18, 25, 26):
        round_objs[r_i].hide_render = True
    bpy.context.view_layer.update()
    shoot((3.25, 5.45, 2.18), (0.0, 0.12, 1.12), "type726_3_emptied.png")


if __name__ == "__main__":
    build_type726()
