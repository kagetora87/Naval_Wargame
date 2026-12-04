"""Flight II Arleigh Burke-class Guided-Missile Destroyer (DDG-51 Flight II, e.g. DDG-72..78).

Exact 1:1 real-world dimensions (1 unit = 1 m; Blender +Y bow forward, +Z up, Z = 0 waterline):
  LOA: 153.9 m (y = -76.95 stern .. +76.95 bow tip)
  Beam: 20.1 m (half-beam 10.05 m amidships)
  Draft: 6.3 m (z = -6.30 keel, black boot-topping -0.6..+0.8, red-oxide antifouling below -0.6)
  Freeboard: ~9.8 m flared clipper bow sweeping to ~5.4 m amidships, 4.6 m aft flight deck

Flight II defining layout (NO helicopter hangar):
  - Forecastle: Mk 45 Mod 2 5"/54 gun (Mk45_Train/Elev), bullnose, twin anchor hawsepipes & chains, breakwater
  - Fwd raised deck: 32-cell Mk 41 VLS (4x8 armored hatches)
  - Fwd deckhouse: 7-deg tumbled stealth walls, 4x octagonal AN/SPY-1D phased-array faces, 9-pane bridge windows,
    bridge wings, fwd Phalanx CIWS (CIWS_Fwd_Train/Elev), fwd AN/SPG-62 illuminator (SPG62_Fwd_Train/Elev),
    2x AN/SLQ-32(V)3 EW arrays, 4x Mk 36 SRBOC chaff launchers, SATCOM radomes
  - Raked tripod mainmast (14 deg aft rake, 36.5 m height): AN/SPS-67(V)3 spinner (SPS67_Rot), nav radar
    (NavRadar_Rot), AN/URN-25 TACAN drum, UPX-29 IFF ring, yardarms, whip antennas
  - Twin raked LM2500 funnels with recessed exhaust ducts (Exhaust_GT_Fwd_P/S, Exhaust_GT_Aft_P/S), intake louvres,
    2x Mk 38 25 mm autocannons (Mk38_P/S_Train/Elev), 2x 7 m RHIBs on cradles/davits, 2x Mk 32 triple torpedo
    tubes (Torpedo_P/S_Train)
  - Aft deckhouse: 2x aft AN/SPG-62 illuminators (SPG62_Aft_P/S_Train/Elev), aft Phalanx CIWS (CIWS_Aft_Train/Elev),
    64-cell Mk 41 VLS (8x8 armored hatches), 2x Mk 141 Quad Harpoon hardpoints (Mk141_P, Mk141_S — mounts real
    assets/weapons/harpoon/mk141_launcher.gltf at runtime)
  - Aft helicopter flight deck: painted landing circle, H, lineup stripe, safety nets, RAST track, transom stern
  - Low-poly far LOD: DDG51_Far

Usage:
  blender -b --python tools/blender/ddg51/build_ddg51.py
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT = os.path.join(ROOT, "assets/ships/ddg51")
TEX = os.path.join(OUT, "textures")
os.makedirs(TEX, exist_ok=True)


# ================================================================ PBR texture generation (numpy -> PNG via bpy)
def save_png(arr, path, srgb=True):
    h, w = arr.shape[:2]
    if arr.shape[2] == 3:
        rgba = np.concatenate([arr, np.ones((h, w, 1), np.float32)], axis=-1)
    else:
        rgba = arr.astype(np.float32)
    flat = np.clip(rgba[::-1], 0.0, 1.0).astype(np.float32).ravel()
    img = bpy.data.images.new("_tmp_ddg_tex", width=w, height=h, alpha=(arr.shape[2] == 4))
    img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    img.pixels.foreach_set(flat)
    img.update()
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def fbm(h, w, seed, grids=(8, 24, 64)):
    acc = np.zeros((h, w), np.float32)
    amp, tot = 1.0, 0.0
    for idx, g in enumerate(grids):
        rng = np.random.default_rng(seed + idx * 19)
        pts = rng.random((g + 1, g + 1), dtype=np.float32)
        ys = np.linspace(0, g - 1e-4, h)
        xs = np.linspace(0, g - 1e-4, w)
        y0, x0 = np.floor(ys).astype(int), np.floor(xs).astype(int)
        fy, fx = (ys - y0)[:, None], (xs - x0)[None, :]
        fy = fy * fy * (3 - 2 * fy)
        fx = fx * fx * (3 - 2 * fx)
        v = ((pts[y0[:, None], x0[None, :]] * (1 - fx) + pts[y0[:, None], x0[None, :] + 1] * fx) * (1 - fy)
             + (pts[y0[:, None] + 1, x0[None, :]] * (1 - fx) + pts[y0[:, None] + 1, x0[None, :] + 1] * fx) * fy)
        acc += v * amp
        tot += amp
        amp *= 0.48
    return acc / tot


def normal_from_height(hgt, strength=2.2):
    gy, gx = np.gradient(hgt)
    n = np.dstack([-gx * strength, gy * strength, np.ones_like(hgt, np.float32)])
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return n * 0.5 + 0.5


def generate_textures():
    # ---- 1. US Navy Haze Gray 5H (warm sRGB ~128/130/126 -> ~0.50, avoids sunlit clipping)
    W, H = 1024, 1024
    n = fbm(H, W, 51, (8, 28, 84))
    alb = np.empty((H, W, 3), np.float32)
    alb[..., 0] = 0.49 + 0.045 * (n - 0.5)
    alb[..., 1] = 0.505 + 0.045 * (n - 0.5)
    alb[..., 2] = 0.515 + 0.045 * (n - 0.5)
    hgt = (n - 0.5) * 0.12
    rough = 0.52 + 0.14 * n
    metal = np.full((H, W), 0.12, np.float32)
    # Subtle welded plate seams + faint vertical salt-streak weathering
    u = np.linspace(0, 1, W)[None, :]
    v = np.linspace(0, 1, H)[:, None]
    streak = fbm(H, W, 77, (6, 48))
    alb *= (1.0 - 0.04 * streak * (1.0 - v))[..., None]
    for p in np.linspace(0.125, 0.875, 7):
        m = np.broadcast_to(np.abs(v - p) < 0.0014, (H, W))
        hgt[m] -= 0.14
        alb[m] *= 0.96
    save_png(alb, os.path.join(TEX, "haze_albedo.png"), srgb=True)
    save_png(normal_from_height(hgt, 1.8), os.path.join(TEX, "haze_normal.png"), srgb=False)
    save_png(np.dstack([np.ones((H, W), np.float32), rough, metal]), os.path.join(TEX, "haze_orm.png"), srgb=False)

    # ---- 2. Non-skid Deck Gray #20 (dark slate grey, gritty roughness)
    n2 = fbm(H, W, 88, (12, 48, 128))
    dalb = np.empty((H, W, 3), np.float32)
    dalb[..., 0] = 0.21 + 0.04 * (n2 - 0.5)
    dalb[..., 1] = 0.22 + 0.04 * (n2 - 0.5)
    dalb[..., 2] = 0.235 + 0.04 * (n2 - 0.5)
    drough = 0.78 + 0.12 * n2
    dmetal = np.full((H, W), 0.05, np.float32)
    save_png(dalb, os.path.join(TEX, "deck_albedo.png"), srgb=True)
    save_png(normal_from_height(n2 * 0.25, 2.0), os.path.join(TEX, "deck_normal.png"), srgb=False)
    save_png(np.dstack([np.ones((H, W), np.float32), drough, dmetal]), os.path.join(TEX, "deck_orm.png"), srgb=False)

    # ---- 3. Helicopter Flight Deck (1024 x 1024: non-skid + crisp white US Navy landing circle, H, lineup & foul lines)
    # U = across (0 port .. 1 stbd), V = along (0 stern .. 1 forward edge of helo deck)
    falb = dalb.copy()
    frough = drough.copy()
    cx, cy = 0.50, 0.48
    dist_c = np.sqrt(((u - cx) * 1.0) ** 2 + ((v - cy) * 1.15) ** 2)
    # Outer white landing circle
    circle = (dist_c >= 0.255) & (dist_c <= 0.280)
    # Center 'H'
    h_left = (np.abs(u - 0.445) <= 0.014) & (np.abs(v - cy) <= 0.085)
    h_right = (np.abs(u - 0.555) <= 0.014) & (np.abs(v - cy) <= 0.085)
    h_bar = (u >= 0.445) & (u <= 0.555) & (np.abs(v - cy) <= 0.014)
    # Centerline approach stripe (stern -> circle) + yellow/white perimeter foul lines
    lineup = (np.abs(u - 0.50) <= 0.010) & (v >= 0.05) & (v <= 0.22)
    border = ((np.abs(u - 0.07) <= 0.011) | (np.abs(u - 0.93) <= 0.011)) & (v >= 0.06) & (v <= 0.92)
    aft_line = (np.abs(v - 0.06) <= 0.011) & (u >= 0.07) & (u <= 0.93)
    white_mark = circle | h_left | h_right | h_bar | lineup | border | aft_line
    falb[white_mark] = np.array([0.84, 0.84, 0.82], np.float32) * (0.92 + 0.08 * n2[white_mark, None])
    frough[white_mark] = 0.55
    # Yellow forward foul line + RAST haul-down slot
    yellow_line = (np.abs(v - 0.90) <= 0.014) & (u >= 0.08) & (u <= 0.92)
    falb[yellow_line] = np.array([0.86, 0.72, 0.18], np.float32)
    rast = (np.abs(u - 0.50) <= 0.018) & (v >= 0.48) & (v <= 0.95)
    falb[rast] *= 0.55
    save_png(falb, os.path.join(TEX, "flightdeck_albedo.png"), srgb=True)
    save_png(np.dstack([np.ones((H, W), np.float32), frough, dmetal]), os.path.join(TEX, "flightdeck_orm.png"), srgb=False)

    # ---- 4. AN/SPY-1D Phased-Array Radar Face (512 x 512: warm tan-grey dielectric octagon with micro-element grid)
    S = 512
    ns = fbm(S, S, 123, (8, 32))
    salb = np.empty((S, S, 3), np.float32)
    salb[..., 0] = 0.54 + 0.03 * (ns - 0.5)
    salb[..., 1] = 0.52 + 0.03 * (ns - 0.5)
    salb[..., 2] = 0.47 + 0.03 * (ns - 0.5)
    shgt = np.zeros((S, S), np.float32)
    us = np.linspace(0, 1, S)[None, :]
    vs = np.linspace(0, 1, S)[:, None]
    # Fine dielectric subarray grid
    grid = (np.abs((us * 12) % 1.0 - 0.5) > 0.46) | (np.abs((vs * 12) % 1.0 - 0.5) > 0.46)
    salb[grid] *= 0.90
    shgt[grid] -= 0.25
    save_png(salb, os.path.join(TEX, "spy1d_albedo.png"), srgb=True)
    save_png(normal_from_height(shgt, 2.0), os.path.join(TEX, "spy1d_normal.png"), srgb=False)
    save_png(np.dstack([np.ones((S, S), np.float32), np.full((S, S), 0.36, np.float32), np.full((S, S), 0.05, np.float32)]),
             os.path.join(TEX, "spy1d_orm.png"), srgb=False)

    # ---- 5. Mk 41 VLS Armored Cell Hatch Grid (512 x 512: 8x8 recessed hatches with center exhaust plenum)
    valb = np.full((S, S, 3), np.array([0.38, 0.39, 0.40], np.float32), np.float32)
    vhgt = np.zeros((S, S), np.float32)
    # 8x8 hatches
    gx = (us * 8.0) % 1.0
    gy = (vs * 8.0) % 1.0
    seam = (gx < 0.06) | (gx > 0.94) | (gy < 0.06) | (gy > 0.94)
    valb[seam] *= 0.45
    vhgt[seam] -= 0.70
    # Center uptake exhaust trough
    trough = np.broadcast_to(np.abs(us - 0.5) < 0.035, (S, S))
    valb[trough] = np.array([0.16, 0.17, 0.18], np.float32)
    vhgt[trough] -= 0.90
    save_png(valb, os.path.join(TEX, "vls_albedo.png"), srgb=True)
    save_png(normal_from_height(vhgt, 2.6), os.path.join(TEX, "vls_normal.png"), srgb=False)
    save_png(np.dstack([np.ones((S, S), np.float32), np.full((S, S), 0.55, np.float32), np.full((S, S), 0.35, np.float32)]),
             os.path.join(TEX, "vls_orm.png"), srgb=False)


# ================================================================ materials & bmesh helpers
def pbr_mat(name, alb_path=None, norm_path=None, orm_path=None, rough=0.45, metal=0.1, base_color=None):
    m = bpy.data.materials.new(name)
    nt = m.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    if alb_path:
        t = nt.nodes.new("ShaderNodeTexImage")
        t.image = bpy.data.images.load(alb_path)
        t.image.colorspace_settings.name = "sRGB"
        nt.links.new(t.outputs["Color"], bsdf.inputs["Base Color"])
    elif base_color is not None:
        bsdf.inputs["Base Color"].default_value = (*base_color, 1.0)
    if norm_path:
        nt_img = nt.nodes.new("ShaderNodeTexImage")
        nt_img.image = bpy.data.images.load(norm_path)
        nt_img.image.colorspace_settings.name = "Non-Color"
        nmap = nt.nodes.new("ShaderNodeNormalMap")
        nmap.inputs["Strength"].default_value = 0.75
        nt.links.new(nt_img.outputs["Color"], nmap.inputs["Color"])
        nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    if orm_path:
        ot = nt.nodes.new("ShaderNodeTexImage")
        ot.image = bpy.data.images.load(orm_path)
        ot.image.colorspace_settings.name = "Non-Color"
        sep = nt.nodes.new("ShaderNodeSeparateColor")
        nt.links.new(ot.outputs["Color"], sep.inputs["Color"])
        nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
        nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])
    else:
        bsdf.inputs["Roughness"].default_value = rough
        bsdf.inputs["Metallic"].default_value = metal
    return m


def make_obj(name, bm, mats, parent=None, loc=(0, 0, 0), rot=(0, 0, 0), box_uv=True, uv_scale=0.08):
    bm.normal_update()
    uvl = bm.loops.layers.uv.verify()
    if box_uv:
        for f in bm.faces:
            # Preserve faces that already have explicit UVs (e.g. flight deck, VLS hatches, SPY-1D octagons)
            if any(lp[uvl].uv.length_squared > 1e-8 for lp in f.loops):
                continue
            n = f.normal
            ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
            for lp in f.loops:
                co = lp.vert.co
                if az >= ax and az >= ay:
                    lp[uvl].uv = (co.x * uv_scale, co.y * uv_scale)
                elif ax >= ay:
                    lp[uvl].uv = (co.y * uv_scale, co.z * uv_scale)
                else:
                    lp[uvl].uv = (co.x * uv_scale, co.z * uv_scale)
    me = bpy.data.meshes.new(name)
    for mat in mats:
        me.materials.append(mat)
    bm.to_mesh(me)
    bm.free()
    obj = bpy.data.objects.new(name, me)
    obj.location = loc
    obj.rotation_euler = rot
    bpy.context.scene.collection.objects.link(obj)
    if parent:
        obj.parent = parent
    return obj


def make_empty(name, parent, loc=(0, 0, 0), rot=(0, 0, 0)):
    e = bpy.data.objects.new(name, None)
    e.location = loc
    e.rotation_euler = rot
    bpy.context.scene.collection.objects.link(e)
    e.parent = parent
    return e


def add_box(bm, center, size, mat_idx=0, rot_euler=None, tumble_top=1.0):
    """Adds a box or tapered stealth prism (tumble_top < 1 narrows top X/Y)."""
    hx, hy, hz = size[0] * 0.5, size[1] * 0.5, size[2] * 0.5
    tt = tumble_top
    pts = [
        (-hx, -hy, -hz), (hx, -hy, -hz), (hx, hy, -hz), (-hx, hy, -hz),
        (-hx * tt, -hy * tt, hz), (hx * tt, -hy * tt, hz), (hx * tt, hy * tt, hz), (-hx * tt, hy * tt, hz),
    ]
    mat = Matrix.Translation(center) @ (Euler(rot_euler).to_matrix().to_4x4() if rot_euler else Matrix.Identity(4))
    vs = [bm.verts.new(mat @ Vector(p)) for p in pts]
    for q in ((0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)):
        f = bm.faces.new([vs[i] for i in q])
        f.material_index = mat_idx
        f.smooth = False


def add_prism(bm, poly_xy, z0, z1, mat_side=0, mat_top=1, inset_top=0.0):
    """Extrudes a 2D CCW polygon from z0 to z1, optionally sloping walls inward by inset_top (stealth tumblehome!)."""
    cx = sum(p[0] for p in poly_xy) / len(poly_xy)
    cy = sum(p[1] for p in poly_xy) / len(poly_xy)
    v0 = [bm.verts.new((p[0], p[1], z0)) for p in poly_xy]
    v1 = []
    for (x, y) in poly_xy:
        dx, dy = x - cx, y - cy
        d = math.hypot(dx, dy) or 1.0
        k = max(0.05, 1.0 - inset_top / d)
        v1.append(bm.verts.new((cx + dx * k, cy + dy * k, z1)))
    n = len(poly_xy)
    for i in range(n):
        inext = (i + 1) % n
        f = bm.faces.new((v0[i], v0[inext], v1[inext], v1[i]))
        f.material_index = mat_side
        f.smooth = False
    f_top = bm.faces.new(v1)
    f_top.material_index = mat_top
    f_bot = bm.faces.new(list(reversed(v0)))
    f_bot.material_index = mat_side


def add_cyl(bm, p0, p1, r0, r1=None, seg=16, mat_idx=0, cap=True, smooth=True):
    if r1 is None:
        r1 = r0
    v0, v1 = Vector(p0), Vector(p1)
    d = v1 - v0
    if d.length < 1e-5:
        return
    z_ax = d.normalized()
    ref = Vector((1, 0, 0)) if abs(z_ax.x) < 0.9 else Vector((0, 1, 0))
    x_ax = z_ax.cross(ref).normalized()
    y_ax = z_ax.cross(x_ax).normalized()
    rot = Matrix((x_ax, y_ax, z_ax)).transposed()
    ring0 = [bm.verts.new(v0 + rot @ Vector((math.cos(2 * math.pi * k / seg) * r0, math.sin(2 * math.pi * k / seg) * r0, 0))) for k in range(seg)]
    ring1 = [bm.verts.new(v1 + rot @ Vector((math.cos(2 * math.pi * k / seg) * r1, math.sin(2 * math.pi * k / seg) * r1, 0))) for k in range(seg)]
    for k in range(seg):
        kn = (k + 1) % seg
        f = bm.faces.new((ring0[k], ring0[kn], ring1[kn], ring1[k]))
        f.material_index = mat_idx
        f.smooth = smooth
    if cap:
        f0 = bm.faces.new(list(reversed(ring0)))
        f1 = bm.faces.new(ring1)
        f0.material_index = f1.material_index = mat_idx


def add_dome(bm, center, rx, ry, rz, mat_idx=0, seg=18, rings=8, full=False):
    cx, cy, cz = center
    z_start = -math.pi * 0.5 if full else 0.0
    v_rings = []
    for r in range(rings + 1):
        phi = z_start + (math.pi * 0.5 - z_start) * (r / rings)
        cp, sp = math.cos(phi), math.sin(phi)
        if cp < 1e-4:
            v_rings.append([bm.verts.new((cx, cy, cz + sp * rz))])
        else:
            v_rings.append([bm.verts.new((cx + math.cos(2 * math.pi * k / seg) * rx * cp,
                                          cy + math.sin(2 * math.pi * k / seg) * ry * cp,
                                          cz + sp * rz)) for k in range(seg)])
    for i in range(len(v_rings) - 1):
        r0, r1 = v_rings[i], v_rings[i + 1]
        if len(r0) == 1 and len(r1) > 1:
            for k in range(seg):
                f = bm.faces.new((r0[0], r1[(k + 1) % seg], r1[k]))
                f.material_index = mat_idx
                f.smooth = True
        elif len(r1) == 1 and len(r0) > 1:
            for k in range(seg):
                f = bm.faces.new((r0[k], r0[(k + 1) % seg], r1[0]))
                f.material_index = mat_idx
                f.smooth = True
        else:
            for k in range(seg):
                kn = (k + 1) % seg
                f = bm.faces.new((r0[k], r0[kn], r1[kn], r1[k]))
                f.material_index = mat_idx
                f.smooth = True


def add_uv_quad(bm, uvl, pts4, mat_idx=0):
    vs = [bm.verts.new(p) for p in pts4]
    f = bm.faces.new(vs)
    f.material_index = mat_idx
    f.smooth = False
    for lp, uv in zip(f.loops, ((0, 0), (1, 0), (1, 1), (0, 1))):
        lp[uvl].uv = uv


# ================================================================ DDG-51 Flight II Builder
def build_ddg51():
    m_haze = pbr_mat("DDG_HazeGray", os.path.join(TEX, "haze_albedo.png"), os.path.join(TEX, "haze_normal.png"), os.path.join(TEX, "haze_orm.png"))
    m_deck = pbr_mat("DDG_NonSkid", os.path.join(TEX, "deck_albedo.png"), os.path.join(TEX, "deck_normal.png"), os.path.join(TEX, "deck_orm.png"))
    m_fdeck = pbr_mat("DDG_FlightDeck", os.path.join(TEX, "flightdeck_albedo.png"), os.path.join(TEX, "deck_normal.png"), os.path.join(TEX, "flightdeck_orm.png"))
    m_spy = pbr_mat("DDG_SPY1D", os.path.join(TEX, "spy1d_albedo.png"), os.path.join(TEX, "spy1d_normal.png"), os.path.join(TEX, "spy1d_orm.png"))
    m_vls = pbr_mat("DDG_Mk41VLS", os.path.join(TEX, "vls_albedo.png"), os.path.join(TEX, "vls_normal.png"), os.path.join(TEX, "vls_orm.png"))
    m_boot = pbr_mat("DDG_BootTop", None, rough=0.48, metal=0.10, base_color=(0.06, 0.065, 0.07))
    m_anti = pbr_mat("DDG_Antifoul", None, rough=0.55, metal=0.05, base_color=(0.36, 0.10, 0.09))
    m_dark = pbr_mat("DDG_DarkSteel", None, rough=0.38, metal=0.72, base_color=(0.11, 0.12, 0.14))
    m_glass = pbr_mat("DDG_BridgeGlass", None, rough=0.06, metal=0.22, base_color=(0.025, 0.045, 0.07))
    m_white = pbr_mat("DDG_RadomeWhite", None, rough=0.28, metal=0.04, base_color=(0.82, 0.83, 0.81))
    m_orange = pbr_mat("DDG_RHIB", None, rough=0.45, metal=0.05, base_color=(0.45, 0.46, 0.47))

    mats = [m_haze, m_deck, m_fdeck, m_spy, m_vls, m_boot, m_anti, m_dark, m_glass, m_white, m_orange]
    # Mat indices: 0 haze, 1 deck, 2 fdeck, 3 spy, 4 vls, 5 boot, 6 anti, 7 dark, 8 glass, 9 white, 10 rhib

    root = bpy.data.objects.new("DDG51_FlightII", None)
    bpy.context.scene.collection.objects.link(root)

    # ================================================================ 1. Sculpted Hull (153.9 m LOA, flared clipper bow)
    bm_h = bmesh.new()
    uvh = bm_h.loops.layers.uv.new("UVMap")
    # Stations: (y, half_beam_deck, half_beam_wl, half_beam_bilge, deck_z, keel_z)
    hull_st = [
        (-76.95,  6.20,  5.60,  2.80,  4.60, -1.60),  # transom stern (helo flight deck level)
        (-66.00,  7.40,  6.85,  4.40,  4.65, -3.20),
        (-51.00,  8.70,  8.10,  6.00,  4.75, -4.90),  # aft flight deck step
        (-49.00,  8.90,  8.30,  6.30,  5.45, -5.10),  # main weather deck
        (-32.00,  9.85,  9.30,  7.60,  5.55, -6.10),
        (-10.00, 10.05,  9.60,  8.10,  5.65, -6.30),  # max beam amidships
        ( 15.00,  9.80,  9.20,  7.60,  6.00, -6.30),
        ( 35.00,  8.60,  7.40,  5.50,  6.70, -6.20),  # rising sheer toward bow
        ( 52.00,  6.40,  4.70,  3.10,  7.75, -6.00),  # flared forecastle
        ( 64.00,  3.80,  2.20,  1.20,  8.80, -5.80),  # sharp bow flare
        ( 72.50,  1.50,  0.55,  0.30,  9.55, -5.20),  # sonar dome / raked stem
        ( 76.95,  0.08,  0.02,  0.02,  9.90, -1.50),  # knife-edge bow stem tip
    ]

    # Build half-section rings (port deck -> port wl -> port boot -> port bilge -> keel -> stbd bilge -> stbd boot -> stbd wl -> stbd deck)
    def station_ring(y, b_dk, b_wl, b_bg, z_dk, z_kl):
        return [
            (-b_dk, y, z_dk),
            (-b_wl * 1.02, y, 0.85),
            (-b_wl, y, -0.55),
            (-b_bg, y, z_kl * 0.72),
            (0.0, y, z_kl),
            (b_bg, y, z_kl * 0.72),
            (b_wl, y, -0.55),
            (b_wl * 1.02, y, 0.85),
            (b_dk, y, z_dk),
        ]

    v_rings = [[bm_h.verts.new(p) for p in station_ring(*st)] for st in hull_st]
    # Segment material mapping across the 8 hull strips:
    # 0: port topside (haze), 1: port boot (black), 2: port bilge (red), 3: port bottom (red),
    # 4: stbd bottom (red), 5: stbd bilge (red), 6: stbd boot (black), 7: stbd topside (haze)
    seg_mats = [0, 5, 6, 6, 6, 6, 5, 0]
    for i in range(len(v_rings) - 1):
        r0, r1 = v_rings[i], v_rings[i + 1]
        for k in range(8):
            f = bm_h.faces.new((r0[k], r0[k + 1], r1[k + 1], r1[k]))
            f.material_index = seg_mats[k]
            f.smooth = (k in (2, 3, 4, 5))
        # Main weather deck top cap between stations
        f_dk = bm_h.faces.new((r0[8], r0[0], r1[0], r1[8]))
        f_dk.material_index = 1  # non-skid deck
        f_dk.smooth = False
    # Transom stern cap
    f_tr = bm_h.faces.new(list(reversed(v_rings[0])))
    f_tr.material_index = 0
    # Bow bulbous sonar dome (AN/SQS-53C under bow)
    add_dome(bm_h, (0.0, 68.5, -5.8), 2.1, 5.2, 1.8, mat_idx=6, seg=14, rings=6, full=True)

    # Painted helicopter flight deck overlay (y = -76.4 .. -55.0, z = 4.65 .. 4.78 — clear of Mk 141 Harpoons!)
    add_uv_quad(bm_h, uvh, [
        (-5.9, -76.4, 4.65), (5.9, -76.4, 4.65),
        (7.7, -55.0, 4.78), (-7.7, -55.0, 4.78),
    ], mat_idx=2)

    # Flight deck perimeter safety nets (angled slightly outward along helo deck edges)
    for s in (-1, 1):
        add_box(bm_h, (s * 7.2, -65.7, 4.55), (1.1, 21.0, 0.08), mat_idx=7, rot_euler=(0, math.radians(-s * 12), math.radians(s * 4.5)))
    add_box(bm_h, (0.0, -76.9, 4.52), (11.6, 1.0, 0.08), mat_idx=7, rot_euler=(math.radians(-12), 0, 0))

    # Anchor hawsepipes & bow bullnose + forecastle breakwater
    add_box(bm_h, (0.0, 75.5, 10.15), (1.4, 1.6, 0.55), mat_idx=0)
    # V-shaped steel breakwater ahead of Mk 45 gun
    add_box(bm_h, (-2.3, 62.5, 8.65), (4.6, 0.35, 1.05), mat_idx=0, rot_euler=(0, 0, math.radians(24)))
    add_box(bm_h, ( 2.3, 62.5, 8.65), (4.6, 0.35, 1.05), mat_idx=0, rot_euler=(0, 0, math.radians(-24)))
    for s in (-1, 1):
        add_cyl(bm_h, (s * 4.5, 63.0, 7.6), (s * 4.9, 63.0, 7.4), 0.42, 0.42, seg=12, mat_idx=7)

    make_obj("DDG51_Hull", bm_h, mats, root)

    # ================================================================ 2. Superstructure (Faceted 7-deg stealth deckhouse)
    bm_s = bmesh.new()
    uvs = bm_s.loops.layers.uv.new("UVMap")

    # 2a. Forward raised VLS deckhouse (y = +40.5 .. +52.5, z = 6.4 .. 8.8)
    add_prism(bm_s, [(-6.8, 40.5), (6.8, 40.5), (5.4, 52.5), (-5.4, 52.5)], 6.3, 8.8, mat_side=0, mat_top=1, inset_top=0.45)
    # 32-cell Forward Mk 41 VLS (4x8 hatches, raised armored collar + crisp hatch grid)
    add_box(bm_s, (0.0, 46.5, 8.84), (7.6, 9.4, 0.16), mat_idx=7)
    add_uv_quad(bm_s, uvs, [(-3.6, 42.0, 8.95), (3.6, 42.0, 8.95), (3.6, 51.0, 8.95), (-3.6, 51.0, 8.95)], mat_idx=4)

    # 2b. Forward Aegis Deckhouse — 01 & 02 levels (y = +9.5 .. +40.5, z = 5.6 .. 12.2)
    add_prism(bm_s, [(-8.1, 9.5), (8.1, 9.5), (7.6, 33.5), (4.8, 40.5), (-4.8, 40.5), (-7.6, 33.5)],
              5.6, 12.2, mat_side=0, mat_top=1, inset_top=0.85)
    # Forward CIWS stepped platform ahead of bridge (y = +34.5 .. +40.0, z = 12.2 .. 13.8)
    add_prism(bm_s, [(-3.4, 34.5), (3.4, 34.5), (2.8, 40.0), (-2.8, 40.0)], 12.1, 13.8, mat_side=0, mat_top=1, inset_top=0.25)

    # 2c. Iconic Octagonal Aegis Bridge & SPY-1D Tower (y = +14.0 .. +34.5, z = 12.2 .. 19.6)
    oct_tower = [
        (-6.8, 17.5), (-4.2, 14.0), (4.2, 14.0), (6.8, 17.5),
        (6.8, 30.2), (3.8, 34.5), (-3.8, 34.5), (-6.8, 30.2),
    ]
    add_prism(bm_s, oct_tower, 12.0, 19.6, mat_side=0, mat_top=1, inset_top=1.05)

    # Compute exact outward wall plane for any edge of oct_tower at height z (guaranteed zero clipping!)
    oct_cx = sum(p[0] for p in oct_tower) / len(oct_tower)
    oct_cy = sum(p[1] for p in oct_tower) / len(oct_tower)

    def oct_wall_frame(edge_idx, z_mid, proud=0.16):
        """Returns (center_vec, right_vec, up_vec, out_normal) on oct_tower's sloped wall at height z_mid."""
        p0 = oct_tower[edge_idx]
        p1 = oct_tower[(edge_idx + 1) % len(oct_tower)]
        t = (z_mid - 12.0) / (19.6 - 12.0)
        def at_z(pt, zz):
            tt = (zz - 12.0) / (19.6 - 12.0)
            dx, dy = pt[0] - oct_cx, pt[1] - oct_cy
            d = math.hypot(dx, dy) or 1.0
            k = 1.0 - (1.05 * tt) / d
            return Vector((oct_cx + dx * k, oct_cy + dy * k, zz))
        a = at_z(p0, z_mid)
        b = at_z(p1, z_mid)
        a_up = at_z(p0, z_mid + 1.0)
        right = (b - a).normalized()
        up_raw = (a_up - a).normalized()
        out_n = right.cross(up_raw).normalized()
        # Ensure out_n points away from tower center
        mid = 0.5 * (a + b)
        if out_n.dot(Vector((mid.x - oct_cx, mid.y - oct_cy, 0.0))) < 0:
            out_n = -out_n
        up = out_n.cross(right).normalized()
        return mid + out_n * proud, right, up, out_n

    # Bridge wings projecting port/stbd at z = 16.0..17.5, y = 26.5..30.8
    for s in (-1, 1):
        add_box(bm_s, (s * 7.4, 28.5, 16.5), (2.4, 3.6, 1.25), mat_idx=0, tumble_top=0.92)

    # 9-pane dark angled wrap-around pilot-house bridge windows mounted cleanly proud on front + side-quarter bridge walls!
    for e_idx, width_f in ((5, 0.84), (4, 0.42), (6, 0.42)):
        c_w, r_w, u_w, n_w = oct_wall_frame(e_idx, 17.55, proud=0.10)
        p0, p1 = oct_tower[e_idx], oct_tower[(e_idx + 1) % len(oct_tower)]
        edge_len = math.hypot(p1[0] - p0[0], p1[1] - p0[1]) * 0.85 * width_f
        hw = edge_len * 0.5
        hh = 0.62
        # Dark recessed window band + 3 mullions
        pts_w = [c_w - r_w * hw - u_w * hh, c_w + r_w * hw - u_w * hh, c_w + r_w * hw + u_w * hh, c_w - r_w * hw + u_w * hh]
        add_uv_quad(bm_s, uvs, pts_w, mat_idx=8)
        # Thin steel eyebrow visor above bridge windows
        pts_v = [c_w - r_w * (hw + 0.15) + u_w * hh, c_w + r_w * (hw + 0.15) + u_w * hh,
                 c_w + r_w * (hw + 0.15) + u_w * hh + n_w * 0.35, c_w - r_w * (hw + 0.15) + u_w * hh + n_w * 0.35]
        add_uv_quad(bm_s, uvs, pts_v, mat_idx=0)

    # 4x Iconic Octagonal AN/SPY-1D Phased-Array Radar Faces mounted cleanly on the 4 chamfered corners of oct_tower!
    # Edges of oct_tower: 0=AftPort, 1=Aft, 2=AftStbd, 3=Stbd, 4=FwdStbd, 5=Fwd, 6=FwdPort, 7=Port
    for e_idx in (0, 2, 4, 6):
        c_s, r_s, u_s, n_s = oct_wall_frame(e_idx, 14.85, proud=0.14)
        # Dark recessed bezel frame behind the octagonal dielectric face
        r_bez = 2.02
        r_face = 1.82
        bez_back = [bm_s.verts.new(c_s - n_s * 0.12 + (r_s * math.cos(math.radians(22.5 + k * 45)) + u_s * math.sin(math.radians(22.5 + k * 45))) * r_bez) for k in range(8)]
        bez_front = [bm_s.verts.new(c_s + n_s * 0.12 + (r_s * math.cos(math.radians(22.5 + k * 45)) + u_s * math.sin(math.radians(22.5 + k * 45))) * r_face) for k in range(8)]
        for k in range(8):
            kn = (k + 1) % 8
            fb = bm_s.faces.new((bez_back[k], bez_back[kn], bez_front[kn], bez_front[k]))
            fb.material_index = 7  # dark chamfered bezel
        # Warm tan-grey octagonal AN/SPY-1D dielectric face
        f_o = bm_s.faces.new(bez_front)
        f_o.material_index = 3
        for lp, k in zip(f_o.loops, range(8)):
            a = math.radians(22.5 + k * 45.0)
            lp[uvs].uv = (0.5 + 0.46 * math.cos(a), 0.5 + 0.46 * math.sin(a))

    # 2d. Midships Deckhouse (overlaps cleanly into Fwd Deckhouse at y = +12.5 -> zero vertical seam crack! Ends at y = -41.0)
    add_prism(bm_s, [(-7.7, -41.2), (7.7, -41.2), (7.9, 12.5), (-7.9, 12.5)], 5.3, 10.6, mat_side=0, mat_top=1, inset_top=0.72)

    # Twin sleek raked gas-turbine funnels (Fwd funnel y = -1.5..+7.5, Aft funnel y = -28.5..-19.5)
    for (fy0, fy1, fz_top, tag) in ((-1.5, 7.5, 18.8, "Fwd"), (-28.5, -19.5, 18.0, "Aft")):
        f_poly = [(-3.6, fy0), (3.6, fy0), (3.2, fy1), (-3.2, fy1)]
        add_prism(bm_s, f_poly, 10.4, fz_top, mat_side=0, mat_top=7, inset_top=0.95)
        f_mid = 0.5 * (fy0 + fy1)
        add_box(bm_s, (0.0, f_mid, fz_top + 0.22), (4.4, 5.8, 0.48), mat_idx=7, tumble_top=0.90)
        for s, st in ((-1, "P"), (1, "S")):
            add_cyl(bm_s, (s * 1.15, f_mid, fz_top - 0.1), (s * 1.15, f_mid - 0.25, fz_top + 0.95), 0.82, 0.74, seg=14, mat_idx=7)
            make_empty(f"Exhaust_GT_{tag}_{st}", root, loc=(s * 1.15, f_mid - 0.25, fz_top + 1.05))
        # Recessed dark intake louvres on port & starboard funnel flanks
        for s in (-1, 1):
            add_box(bm_s, (s * 3.15, f_mid, 13.8), (0.20, 4.4, 2.0), mat_idx=7)

    # Aft stepped SPG-62 & CIWS pedestal deckhouse (y = -41.2 .. -29.5, z = 10.6 .. 13.8)
    add_prism(bm_s, [(-5.4, -41.0), (5.4, -41.0), (5.6, -29.5), (-5.6, -29.5)], 10.5, 13.8, mat_side=0, mat_top=1, inset_top=0.45)

    # Aft 64-cell Mk 41 VLS raised deck (Flight II hallmark: stepped down behind aft CIWS, y = -50.6 .. -40.5, z = 8.2!)
    add_prism(bm_s, [(-7.4, -50.6), (7.4, -50.6), (7.4, -40.5), (-7.4, -40.5)], 5.2, 8.2, mat_side=0, mat_top=1, inset_top=0.35)
    add_box(bm_s, (0.0, -45.8, 8.24), (10.0, 8.2, 0.16), mat_idx=7)
    add_uv_quad(bm_s, uvs, [(-4.8, -49.7, 8.35), (4.8, -49.7, 8.35), (4.8, -41.9, 8.35), (-4.8, -41.9, 8.35)], mat_idx=4)

    # Subtle watertight doors along port & starboard deckhouse flanks
    for s in (-1, 1):
        for dy in (22.0, 14.0, -4.0, -18.0, -34.0):
            add_box(bm_s, (s * 7.65, dy, 7.1), (0.12, 1.0, 2.1), mat_idx=7)

    make_obj("DDG51_Superstructure", bm_s, mats, root)

    # ================================================================ 3. Iconic Raked Tripod Mainmast (14 deg aft rake, 36.5 m)
    bm_m = bmesh.new()
    # Main leg (y = +21.5 @ z = 19.5 -> y = +16.8 @ z = 36.2) + twin aft-splayed tripod legs
    add_cyl(bm_m, (0.0, 22.0, 19.2), (0.0, 17.5, 36.2), 0.72, 0.28, seg=14, mat_idx=0)
    for s in (-1, 1):
        add_cyl(bm_m, (s * 3.4, 15.2, 19.2), (s * 0.22, 18.4, 32.8), 0.42, 0.20, seg=10, mat_idx=0)
        # Diagonal cross-braces
        add_cyl(bm_m, (s * 2.1, 17.4, 24.5), (0.0, 20.4, 24.5), 0.14, 0.14, seg=8, mat_idx=0)
        add_cyl(bm_m, (s * 1.1, 18.0, 28.8), (0.0, 19.2, 28.8), 0.12, 0.12, seg=8, mat_idx=0)
    # Main yardarm at z = 28.8 (11 m wide) + upper radar platforms
    add_cyl(bm_m, (-5.5, 19.2, 28.8), (5.5, 19.2, 28.8), 0.14, 0.08, seg=10, mat_idx=0)
    add_box(bm_m, (0.0, 21.0, 24.5), (3.0, 2.4, 0.25), mat_idx=1)  # SPS-67 platform
    add_box(bm_m, (0.0, 19.6, 30.8), (2.2, 2.0, 0.22), mat_idx=1)  # SPQ-9B / Nav platform
    # Masthead AN/URN-25 TACAN cylinder + UPX-29 IFF ring + lightning rod
    add_cyl(bm_m, (0.0, 17.5, 36.0), (0.0, 17.5, 37.6), 0.45, 0.45, seg=14, mat_idx=9)
    add_cyl(bm_m, (0.0, 17.5, 37.6), (0.0, 17.5, 39.2), 0.06, 0.02, seg=8, mat_idx=7)
    add_cyl(bm_m, (0.0, 17.8, 34.4), (0.0, 17.8, 35.1), 0.72, 0.72, seg=16, mat_idx=7)
    # Comms whip antennas around bridge & mast
    for (wx, wy, wz) in ((-6.8, 25.0, 17.2), (6.8, 25.0, 17.2), (-6.5, -10.0, 10.6), (6.5, -10.0, 10.6), (-5.2, 19.2, 28.9), (5.2, 19.2, 28.9)):
        add_cyl(bm_m, (wx, wy, wz), (wx, wy - 0.4, wz + 6.5), 0.04, 0.012, seg=6, mat_idx=7)

    make_obj("Mast_Lattice", bm_m, mats, root)

    # ================================================================ 4. Spinning Radars (*_Rot for ModelRig.cs)
    # 4a. AN/SPS-67(V)3 surface search radar on mainmast (15 rpm)
    sps_p = make_empty("SPS67", root, loc=(0.0, 21.2, 25.2))
    bm_r1 = bmesh.new()
    add_cyl(bm_r1, (0, 0, -0.5), (0, 0, 0.2), 0.26, 0.24, seg=12, mat_idx=0)
    add_box(bm_r1, (0, 0, 0.35), (3.8, 0.32, 0.30), mat_idx=9)  # white slotted waveguide bar
    make_obj("SPS67_Rot", bm_r1, mats, sps_p)

    # 4b. Navigation / X-band radar on upper mast platform (24 rpm)
    nav_p = make_empty("NavRadar_Mast", root, loc=(0.0, 19.8, 31.4))
    bm_r2 = bmesh.new()
    add_cyl(bm_r2, (0, 0, -0.4), (0, 0, 0.15), 0.20, 0.18, seg=12, mat_idx=0)
    add_box(bm_r2, (0, 0, 0.28), (2.4, 0.24, 0.22), mat_idx=9)
    make_obj("NavRadar_Mast_Rot", bm_r2, mats, nav_p)

    # ================================================================ 5. Rigged Weapons & Fire-Control Illuminators (ModelRig.cs!)
    # 5a. Mk 45 Mod 2 5-inch / 54 Naval Gun (forecastle y = +57.5, z = 8.15)
    mk45_root = make_empty("Mk45", root, loc=(0.0, 57.5, 8.20))
    bm_45b = bmesh.new()
    add_cyl(bm_45b, (0, 0, -0.5), (0, 0, 0.25), 1.85, 1.75, seg=20, mat_idx=0)
    make_obj("Mk45_Base", bm_45b, mats, mk45_root)

    bm_45t = bmesh.new()
    # Stealth faceted turret house (2.6 m wide x 3.8 m long x 2.3 m tall, slightly sloped front)
    add_prism(bm_45t, [(-1.35, -1.85), (1.35, -1.85), (1.25, 1.45), (0.85, 1.95), (-0.85, 1.95), (-1.25, 1.45)],
              0.20, 2.45, mat_side=0, mat_top=0, inset_top=0.22)
    mk45_train = make_obj("Mk45_Train", bm_45t, mats, mk45_root)

    bm_45e = bmesh.new()
    # Mantlet + 6.86 m 5-inch/54 barrel + recoil collar
    add_box(bm_45e, (0, 0.35, 0), (0.72, 0.90, 0.65), mat_idx=7)
    add_cyl(bm_45e, (0, 0.5, 0), (0, 6.86, 0), 0.145, 0.095, seg=16, mat_idx=0)
    add_cyl(bm_45e, (0, 6.70, 0), (0, 6.95, 0), 0.115, 0.115, seg=14, mat_idx=7)
    mk45_elev = make_obj("Mk45_Elev", bm_45e, mats, mk45_train, loc=(0.0, 1.35, 1.42))
    make_empty("Mk45_Muzzle", mk45_elev, loc=(0.0, 6.95, 0.0))

    # 5b. Twin Mk 15 Phalanx Block 1B CIWS (Fwd at y = +37.5, z = 13.85; Aft at y = -39.2, z = 13.85)
    def build_ciws(name, loc, stow_aft=False):
        c_root = make_empty(name, root, loc=loc)
        bm_cb = bmesh.new()
        add_cyl(bm_cb, (0, 0, -0.3), (0, 0, 0.35), 1.05, 0.95, seg=16, mat_idx=0)
        make_obj(f"{name}_Base", bm_cb, mats, c_root)

        bm_ct = bmesh.new()
        # Iconic Phalanx barbette, side electronics boxes, tall white R2-D2 Ku-band radome!
        add_box(bm_ct, (0, 0, 0.85), (1.35, 1.45, 1.05), mat_idx=0)
        add_cyl(bm_ct, (0, -0.05, 1.35), (0, -0.05, 3.05), 0.62, 0.58, seg=18, mat_idx=9)
        add_dome(bm_ct, (0, -0.05, 3.05), 0.58, 0.58, 0.58, mat_idx=9, seg=18, rings=6)
        # Block 1B FLIR pod on left cheek
        add_cyl(bm_ct, (-0.75, 0.25, 1.55), (-0.75, 0.25, 2.35), 0.18, 0.18, seg=12, mat_idx=7)
        c_train = make_obj(f"{name}_Train", bm_ct, mats, c_root)

        bm_ce = bmesh.new()
        # 20 mm Vulcan 6-barrel cluster + under-slung ammo drum
        add_cyl(bm_ce, (0, -0.2, -0.25), (0, 0.95, -0.25), 0.34, 0.34, seg=14, mat_idx=0)  # ammo drum
        add_cyl(bm_ce, (0, 0.1, 0.08), (0, 2.35, 0.08), 0.11, 0.09, seg=12, mat_idx=7)     # gatling barrel shroud
        c_elev = make_obj(f"{name}_Elev", bm_ce, mats, c_train, loc=(0.0, 0.55, 1.15))
        make_empty(f"{name}_Muzzle", c_elev, loc=(0.0, 2.38, 0.08))

    build_ciws("CIWS_Fwd", (0.0, 37.4, 13.82))
    build_ciws("CIWS_Aft", (0.0, -39.2, 13.82), stow_aft=True)

    # 5c. 3x AN/SPG-62 X-Band AEGIS Illuminator Dishes (1 Fwd on bridge roof, 2 Aft behind aft funnel)
    def build_spg62(name, loc):
        sp_root = make_empty(name, root, loc=loc)
        bm_st = bmesh.new()
        add_cyl(bm_st, (0, 0, 0.0), (0, 0, 1.55), 0.55, 0.45, seg=14, mat_idx=0)
        add_box(bm_st, (0, 0, 1.85), (1.15, 0.75, 0.75), mat_idx=0)
        sp_train = make_obj(f"{name}_Train", bm_st, mats, sp_root)

        bm_se = bmesh.new()
        # 2.3 m parabolic illuminator dish + tripod feed horn
        add_cyl(bm_se, (0, -0.15, 0), (0, 0.12, 0), 1.15, 1.18, seg=22, mat_idx=9)
        add_cyl(bm_se, (0, 0.12, 0), (0, 1.05, 0), 0.12, 0.06, seg=10, mat_idx=7)
        make_obj(f"{name}_Elev", bm_se, mats, sp_train, loc=(0.0, 0.25, 2.15))

    build_spg62("SPG62_Fwd", (0.0, 28.8, 19.65))
    build_spg62("SPG62_Aft_P", (-2.6, -34.2, 13.85))
    build_spg62("SPG62_Aft_S", ( 2.6, -34.2, 13.85))

    # 5d. 2x Mk 38 Mod 2 25 mm Bushmaster Autocannons (Port & Starboard 02 level amidships)
    for s, tag in ((-1, "P"), (1, "S")):
        m38 = make_empty(f"Mk38_{tag}", root, loc=(s * 6.8, 4.5, 10.65))
        bm_38t = bmesh.new()
        add_cyl(bm_38t, (0, 0, 0), (0, 0, 0.75), 0.42, 0.36, seg=12, mat_idx=0)
        add_box(bm_38t, (0, 0, 0.95), (0.85, 0.95, 0.55), mat_idx=0)
        t38 = make_obj(f"Mk38_{tag}_Train", bm_38t, mats, m38)
        bm_38e = bmesh.new()
        add_cyl(bm_38e, (0, 0.1, 0), (0, 2.25, 0), 0.055, 0.038, seg=10, mat_idx=7)
        e38 = make_obj(f"Mk38_{tag}_Elev", bm_38e, mats, t38, loc=(0, 0.35, 1.05))
        make_empty(f"Mk38_{tag}_Muzzle", e38, loc=(0, 2.28, 0))

    # 5e. 2x Mk 32 SVTT Triple 324 mm Torpedo Tube Mounts (Port & Starboard aft main deck)
    for s, tag in ((-1, "P"), (1, "S")):
        torp = make_empty(f"Torpedo_{tag}", root, loc=(s * 7.6, -36.5, 5.75))
        bm_tt = bmesh.new()
        add_cyl(bm_tt, (0, 0, 0), (0, 0, 0.75), 0.55, 0.48, seg=12, mat_idx=0)
        # 3 stacked 324 mm tubes
        for (tx, tz) in ((-0.26, 0.95), (0.26, 0.95), (0.0, 1.38)):
            add_cyl(bm_tt, (tx, -1.35, tz), (tx, 1.35, tz), 0.20, 0.20, seg=12, mat_idx=0)
        make_obj(f"Torpedo_{tag}_Train", bm_tt, mats, torp)

    # 5f. 2x Mk 141 Quad Harpoon Launcher Hardpoints on Flight II Fantail Step (mounts real mk141_launcher.gltf!)
    # Positioned right behind the aft 64-cell VLS (y = -52.4) and clear of the helo flight deck (-55.0 .. -76.4)!
    make_empty("Mk141_P", root, loc=(-2.8, -52.4, 5.20), rot=(0.0, 0.0, math.radians(82.0)))
    make_empty("Mk141_S", root, loc=( 2.8, -52.4, 5.20), rot=(0.0, 0.0, math.radians(-82.0)))

    # ================================================================ 6. EW, Decoys, SATCOM, RHIBs & Deck Fittings
    bm_f = bmesh.new()
    # 2x AN/SLQ-32(V)3 Electronic Warfare & Jamming Arrays on bridge-wing sponsons
    for s in (-1, 1):
        add_box(bm_f, (s * 7.4, 21.5, 14.5), (1.35, 3.2, 1.65), mat_idx=0, tumble_top=0.88)
        add_box(bm_f, (s * 8.1, 21.5, 14.5), (0.22, 2.6, 1.15), mat_idx=7)

    # 4x Mk 36 SRBOC 6-barrel chaff launchers (2 port, 2 starboard)
    for (cx, cy, cz) in ((-7.2, 12.5, 12.4), (7.2, 12.5, 12.4), (-6.8, -14.0, 10.8), (6.8, -14.0, 10.8)):
        add_box(bm_f, (cx, cy, cz), (0.95, 1.15, 0.55), mat_idx=0)
        for k in range(3):
            add_cyl(bm_f, (cx, cy - 0.3 + k * 0.3, cz + 0.2), (cx + (0.6 if cx > 0 else -0.6), cy - 0.3 + k * 0.3, cz + 1.1), 0.08, 0.08, seg=8, mat_idx=7)

    # 4x White SATCOM Radomes (OE-82 / AN/WSC-3 + AN/USC-38 EHF)
    for (rx, ry, rz, rad) in ((-4.2, 12.2, 12.8, 1.15), (4.2, 12.2, 12.8, 1.15), (-4.2, -16.5, 11.2, 1.05), (4.2, -16.5, 11.2, 1.05)):
        add_cyl(bm_f, (rx, ry, rz - 0.6), (rx, ry, rz), rad * 0.55, rad * 0.55, seg=12, mat_idx=0)
        add_dome(bm_f, (rx, ry, rz + 0.2), rad, rad, rad, mat_idx=9, seg=16, rings=7, full=True)

    # 2x 7 m RHIB boats in amidships cradles + davit cranes
    for s in (-1, 1):
        add_box(bm_f, (s * 7.8, -12.5, 6.5), (2.2, 7.2, 1.1), mat_idx=10, tumble_top=0.85)
        add_cyl(bm_f, (s * 7.4, -8.5, 5.6), (s * 8.1, -8.5, 9.6), 0.14, 0.10, seg=8, mat_idx=0)
        add_cyl(bm_f, (s * 7.4, -16.5, 5.6), (s * 8.1, -16.5, 9.6), 0.14, 0.10, seg=8, mat_idx=0)

    # White life-raft canister racks (port & starboard)
    for s in (-1, 1):
        for ly in (-24.0, -21.5, 6.0, 8.2):
            add_cyl(bm_f, (s * 7.9, ly - 0.45, 10.9), (s * 7.9, ly + 0.45, 10.9), 0.34, 0.34, seg=10, mat_idx=9)

    make_obj("Deck_Fittings", bm_f, mats, root)

    # ================================================================ 7. Low-Poly Far LOD (DDG51_Far)
    bm_far = bmesh.new()
    add_prism(bm_far, [(-6.2, -76.5), (6.2, -76.5), (9.8, -10.0), (8.2, 40.0), (0.5, 76.5), (-8.2, 40.0), (-9.8, -10.0)],
              -4.0, 5.6, mat_side=0, mat_top=1)
    add_prism(bm_far, [(-7.2, -46.0), (7.2, -46.0), (7.2, 36.0), (-7.2, 36.0)], 5.6, 11.5, mat_side=0, mat_top=1, inset_top=0.8)
    add_prism(bm_far, [(-6.2, 15.0), (6.2, 15.0), (6.2, 33.0), (-6.2, 33.0)], 11.5, 19.5, mat_side=0, mat_top=1, inset_top=0.9)
    add_cyl(bm_far, (0, 21.5, 19.2), (0, 17.5, 36.0), 0.8, 0.3, seg=6, mat_idx=0)
    make_obj("DDG51_Far", bm_far, mats, root)

    return root


def export_gltf(root, path):
    bpy.ops.object.select_all(action="DESELECT")
    for o in [root] + list(root.children_recursive):
        o.select_set(True)
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format="GLTF_SEPARATE",
        use_selection=True,
        export_texture_dir="textures",
        export_apply=True,
        export_yup=True,
    )
    tris = sum(len(o.data.polygons) for o in [root] + list(root.children_recursive) if o.type == "MESH")
    print(f"EXPORTED {path} ({tris} faces)")


if __name__ == "__main__":
    bpy.ops.wm.read_factory_settings(use_empty=True)
    generate_textures()
    ddg = build_ddg51()
    export_gltf(ddg, os.path.join(OUT, "ddg51.gltf"))
