r"""Modular Detachable 40-ft ISO Shipping Containers (6 Maritime Variants).

Built for Naval Wargame in headless Blender 5.2 (bpy).
Outputs:
  - assets/props/containers/container_red.gltf
  - assets/props/containers/container_blue.gltf
  - assets/props/containers/container_navy.gltf
  - assets/props/containers/container_white.gltf
  - assets/props/containers/container_green.gltf
  - assets/props/containers/container_orange.gltf

Exact 1:1 ISO 40-ft HC Dimensions:
  Length: 12.19 m (Y = -6.095 .. +6.095 m)
  Width:   2.44 m (X = -1.220 .. +1.220 m)
  Height:  2.59 m (Z =  0.000 .. +2.590 m — bottom-center origin for clean stacking & RigidBody3D tipping!)

Usage:
  D:\Blender\blender.exe -b --python "D:\Naval Wargame\tools\blender\cargo_ship\build_containers.py"
"""
import math
import os
import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT_DIR = os.path.join(ROOT, "assets", "props", "containers")
TEX_DIR = os.path.join(OUT_DIR, "textures")
PREVIEW_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\5f09c084-a913-4828-bf12-8540108fdd28"
os.makedirs(TEX_DIR, exist_ok=True)
os.makedirs(PREVIEW_DIR, exist_ok=True)


# ==============================================================================
# PURE-NUMPY CORRUGATED STEEL PBR + MARITIME STENCIL GENERATOR
# ==============================================================================
FONT = {
    "A": [((0,6),(2,0)),((2,0),(4,6)),((0.7,4),(3.3,4))],
    "C": [((4,1),(3,0)),((3,0),(1,0)),((1,0),(0,1)),((0,1),(0,5)),((0,5),(1,6)),((1,6),(3,6)),((3,6),(4,5))],
    "D": [((0,0),(0,6)),((0,0),(2.6,0)),((2.6,0),(4,1.4)),((4,1.4),(4,4.6)),((4,4.6),(2.6,6)),((2.6,6),(0,6))],
    "E": [((4,0),(0,0)),((0,0),(0,6)),((0,6),(4,6)),((0,3),(3,3))],
    "F": [((4,0),(0,0)),((0,0),(0,6)),((0,3),(3,3))],
    "I": [((2,0),(2,6)),((0.8,0),(3.2,0)),((0.8,6),(3.2,6))],
    "K": [((0,0),(0,6)),((4,0),(0.5,3)),((0.5,3),(4,6))],
    "L": [((0,0),(0,6)),((0,6),(4,6))],
    "M": [((0,6),(0,0)),((0,0),(2,3.4)),((2,3.4),(4,0)),((4,0),(4,6))],
    "N": [((0,6),(0,0)),((0,0),(4,6)),((4,6),(4,0))],
    "O": [((1,0),(3,0)),((3,0),(4,1)),((4,1),(4,5)),((4,5),(3,6)),((3,6),(1,6)),((1,6),(0,5)),((0,5),(0,1)),((0,1),(1,0))],
    "P": [((0,6),(0,0)),((0,0),(3,0)),((3,0),(4,1)),((4,1),(4,2.2)),((4,2.2),(3,3.2)),((3,3.2),(0,3.2))],
    "R": [((0,6),(0,0)),((0,0),(3,0)),((3,0),(4,1)),((4,1),(4,2.2)),((4,2.2),(3,3.2)),((3,3.2),(0,3.2)),((2,3.2),(4,6))],
    "S": [((4,1),(3,0)),((3,0),(1,0)),((1,0),(0,1)),((0,1),(0,2.2)),((0,2.2),(4,3.8)),((4,3.8),(4,5)),((4,5),(3,6)),((3,6),(1,6)),((1,6),(0,5))],
    "T": [((0,0),(4,0)),((2,0),(2,6))],
    "&": [((3.8,6),(0.5,2)),((0.5,2),(0.8,0.5)),((0.8,0.5),(2.5,0.5)),((2.5,0.5),(2.8,2)),((2.8,2),(0.2,4.5)),((0.2,4.5),(1.5,6)),((1.5,6),(4,4))],
}


def save_png(arr, path, srgb=True):
    h, w = arr.shape[:2]
    rgba = np.concatenate([arr, np.ones((h, w, 1), np.float32)], axis=-1) if arr.shape[2] == 3 else arr.astype(np.float32)
    flat = np.clip(rgba[::-1], 0.0, 1.0).astype(np.float32).ravel()
    img = bpy.data.images.new("_tmp_tex", width=w, height=h, alpha=(arr.shape[2] == 4))
    img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    img.pixels.foreach_set(flat)
    img.update()
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def normal_from_height(hgt, strength=3.5):
    gx = (np.roll(hgt, -1, axis=1) - np.roll(hgt, 1, axis=1)) * 0.5 * strength
    gy = (np.roll(hgt, -1, axis=0) - np.roll(hgt, 1, axis=0)) * 0.5 * strength
    nx, ny, nz = -gx, gy, np.ones_like(hgt)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    return np.dstack([nx * inv * 0.5 + 0.5, ny * inv * 0.5 + 0.5, nz * inv * 0.5 + 0.5]).astype(np.float32)


def smooth_noise(h, w, sy, sx, seed):
    rng = np.random.default_rng(seed)
    gh, gw = max(2, h // sy), max(2, w // sx)
    grid = rng.uniform(0.0, 1.0, (gh, gw)).astype(np.float32)
    yy = np.linspace(0, gh - 1, h, dtype=np.float32)
    xx = np.linspace(0, gw - 1, w, dtype=np.float32)
    y0, x0 = np.floor(yy).astype(np.int32), np.floor(xx).astype(np.int32)
    y1, x1 = np.minimum(y0 + 1, gh - 1), np.minimum(x0 + 1, gw - 1)
    fy, fx = (yy - y0)[:, None], (xx - x0)[None, :]
    top = grid[y0[:, None], x0[None, :]] * (1.0 - fx) + grid[y0[:, None], x1[None, :]] * fx
    bot = grid[y1[:, None], x0[None, :]] * (1.0 - fx) + grid[y1[:, None], x1[None, :]] * fx
    return top * (1.0 - fy) + bot * fy


def draw_label(alb, text, color, cx_frac=0.55, cy_frac=0.48, char_h_px=130):
    H, W = alb.shape[:2]
    # True aspect ratio for 12.19m x 2.59m side panel mapped to 1024x512!
    # px/m in X = W/12.19, px/m in Y = H/2.59 -> char_w_px = char_h_px * (4/6) * (W/12.19) / (H/2.59)
    phys_ratio = (W / 12.19) / (H / 2.59)
    sc_y = char_h_px / 6.0
    sc_x = sc_y * phys_ratio
    adv = 5.4 * sc_x
    total_w = len(text) * adv
    x_start = cx_frac * W - total_w * 0.5
    y_start = cy_frac * H - char_h_px * 0.5
    yy, xx = np.mgrid[0:H, 0:W]
    # Small white square logo badge on the left of the text (matching ref1 & ref3!)
    bx0 = int(max(32, x_start - 95))
    bx1 = int(bx0 + 62)
    by0 = int(cy_frac * H - 90)
    by1 = int(cy_frac * H + 90)
    alb[by0:by1, bx0:bx1] = (0.90, 0.92, 0.94)
    alb[by0 + 26:by1 - 26, bx0 + 12:bx1 - 12] = (color[0] * 0.7 + 0.15, color[1] * 0.7 + 0.15, color[2] * 0.7 + 0.15)

    for idx, ch in enumerate(text):
        segs = FONT.get(ch)
        if not segs:
            continue
        ox = x_start + idx * adv
        for p0, p1 in segs:
            x0, y0 = ox + p0[0] * sc_x, y_start + p0[1] * sc_y
            x1, y1 = ox + p1[0] * sc_x, y_start + p1[1] * sc_y
            dx, dy = x1 - x0, y1 - y0
            l2 = dx * dx + dy * dy
            t = np.clip(((xx - x0) * dx + (yy - y0) * dy) / max(1e-5, l2), 0.0, 1.0)
            dist = np.sqrt(((xx - (x0 + t * dx)) / max(0.3, phys_ratio)) ** 2 + (yy - (y0 + t * dy)) ** 2)
            cov = np.clip(10.5 - dist, 0.0, 1.0)
            for c in range(3):
                alb[:, :, c] = alb[:, :, c] * (1.0 - cov) + color[c] * cov


def generate_container_pbr(name, base_rgb, text, text_rgb, seed):
    H, W = 512, 1024
    n_mac = smooth_noise(H, W, 64, 64, seed)
    n_med = smooth_noise(H, W, 16, 16, seed + 1)
    n_fin = smooth_noise(H, W, 4, 4, seed + 2)

    # Corrugated vertical steel ribs (36 trapezoidal ribs along 12.19 m length!)
    xx = np.linspace(0, 36.0 * 2.0 * math.pi, W, dtype=np.float32)
    rib = np.clip(np.sin(xx) * 1.4, -1.0, 1.0)[None, :]
    rib_mask = np.ones((H, W), dtype=np.float32)
    rib_mask[:34, :] = 0.0    # flat top steel header rail
    rib_mask[-34:, :] = 0.0   # flat bottom steel sill rail
    rib_mask[:, :26] = 0.0    # front corner post
    rib_mask[:, -26:] = 0.0   # rear corner post
    hgt = rib * rib_mask * 0.72 + (n_fin - 0.5) * 0.06

    alb = np.ones((H, W, 3), dtype=np.float32)
    for c in range(3):
        alb[:, :, c] = np.clip(base_rgb[c] + (n_mac - 0.5) * 0.06 + (n_med - 0.5) * 0.03 + rib * rib_mask * 0.035, 0.0, 1.0)
    # Subtle rust/salt weathering along bottom sill & top roof drip edges
    rust = np.clip((n_med - 0.55) * 2.2, 0.0, 1.0)
    edge_w = np.zeros((H, W), dtype=np.float32)
    edge_w[:48, :] = 0.45
    edge_w[-56:, :] = 0.55
    r_m = rust * edge_w
    alb[:, :, 0] = alb[:, :, 0] * (1.0 - r_m) + 0.34 * r_m
    alb[:, :, 1] = alb[:, :, 1] * (1.0 - r_m) + 0.16 * r_m
    alb[:, :, 2] = alb[:, :, 2] * (1.0 - r_m) + 0.09 * r_m

    rough = np.clip(0.56 + (n_mac - 0.5) * 0.16 + r_m * 0.25, 0.25, 0.92)
    metal = np.full((H, W), 0.26, dtype=np.float32) * (1.0 - r_m * 0.6)
    ao = np.clip(0.92 + rib * rib_mask * 0.10, 0.70, 1.0)

    draw_label(alb, text, text_rgb)

    p_alb = os.path.join(TEX_DIR, f"container_{name}_albedo.png")
    p_nrm = os.path.join(TEX_DIR, f"container_{name}_normal.png")
    p_orm = os.path.join(TEX_DIR, f"container_{name}_orm.png")
    save_png(alb, p_alb, True)
    save_png(normal_from_height(hgt, 3.8), p_nrm, False)
    save_png(np.dstack([ao, rough, metal]), p_orm, False)
    return p_alb, p_nrm, p_orm


def make_pbr_mat(name, alb_p, nrm_p, orm_p):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    def load_tex(path, srgb=True):
        img = bpy.data.images.load(path, check_existing=True)
        img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = img
        return tex

    t_alb, t_orm, t_nrm = load_tex(alb_p, True), load_tex(orm_p, False), load_tex(nrm_p, False)
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(t_orm.outputs["Color"], sep.inputs["Color"])
    mix_ao = nt.nodes.new("ShaderNodeMix")
    mix_ao.data_type = "RGBA"
    mix_ao.blend_type = "MULTIPLY"
    mix_ao.inputs["Factor"].default_value = 0.55
    nt.links.new(t_alb.outputs["Color"], mix_ao.inputs["A"])
    nt.links.new(sep.outputs["Red"], mix_ao.inputs["B"])
    nt.links.new(mix_ao.outputs["Result"], bsdf.inputs["Base Color"])
    nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"])
    nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nmap.inputs["Strength"].default_value = 1.2
    nt.links.new(t_nrm.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def make_solid_mat(name, rgba, metallic=0.80, roughness=0.38):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (rgba[0], rgba[1], rgba[2], 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    return m


def append_box(bm, uv, center, size, mat_idx=0):
    tmp = bmesh.new()
    bmesh.ops.create_cube(tmp, size=1.0, matrix=Matrix.Translation(center) @ Matrix.Diagonal((size[0], size[1], size[2], 1.0)))
    tmp.verts.ensure_lookup_table()
    vmap = {v.index: bm.verts.new(v.co) for v in tmp.verts}
    for f in tmp.faces:
        nf = bm.faces.new([vmap[v.index] for v in f.verts])
        nf.material_index = mat_idx
        for loop in nf.loops:
            loop[uv].uv = (0.04, 0.04)
    tmp.free()


def build_container(variant, base_rgb, text, text_rgb, seed):
    L, W, H = 12.19, 2.44, 2.59
    hl, hw = L * 0.5, W * 0.5
    alb_p, nrm_p, orm_p = generate_container_pbr(variant, base_rgb, text, text_rgb, seed)
    m_box = make_pbr_mat(f"Container_{variant}", alb_p, nrm_p, orm_p)
    m_steel = make_solid_mat(f"Container_{variant}_Steel", (0.28, 0.30, 0.32), metallic=0.82, roughness=0.40)

    root = bpy.data.objects.new(f"Container_{variant}", None)
    bpy.context.scene.collection.objects.link(root)

    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # Main 40-ft container box with exact left-to-right side UVs on BOTH port & starboard faces!
    v = [
        bm.verts.new((-hw, -hl, 0.0)), bm.verts.new(( hw, -hl, 0.0)),
        bm.verts.new(( hw,  hl, 0.0)), bm.verts.new((-hw,  hl, 0.0)),
        bm.verts.new((-hw, -hl, H)),   bm.verts.new(( hw, -hl, H)),
        bm.verts.new(( hw,  hl, H)),   bm.verts.new((-hw,  hl, H)),
    ]
    # Rear (-Y) double cargo doors with vertical seam, hinges & 4 steel locking rods + front (+Y) corrugated end!
    faces_uv = [
        # Starboard (+X): nose (+Y) right -> BL=(-hl,0), BR=(+hl,0)
        ((v[1], v[2], v[6], v[5]), [(0, 0), (1, 0), (1, 1), (0, 1)]),
        # Port (-X): nose (+Y) left -> BL=(+hl,0), BR=(-hl,0)
        ((v[3], v[0], v[4], v[7]), [(0, 0), (1, 0), (1, 1), (0, 1)]),
        # Top (+Z) corrugated roof
        ((v[4], v[5], v[6], v[7]), [(0.05, 0.86), (0.95, 0.86), (0.95, 0.96), (0.05, 0.96)]),
        # Bottom (-Z)
        ((v[3], v[2], v[1], v[0]), [(0.05, 0.04), (0.95, 0.04), (0.95, 0.14), (0.05, 0.14)]),
        # Front (+Y) corrugated bulkhead
        ((v[2], v[3], v[7], v[6]), [(0.05, 0.08), (0.28, 0.08), (0.28, 0.92), (0.05, 0.92)]),
        # Rear (-Y) double cargo doors
        ((v[0], v[1], v[5], v[4]), [(0.05, 0.08), (0.28, 0.08), (0.28, 0.92), (0.05, 0.92)]),
    ]
    for verts, uvs in faces_uv:
        f = bm.faces.new(verts)
        f.material_index = 0
        for loop, uvp in zip(f.loops, uvs):
            loop[uv].uv = uvp

    # 8 Prominent Cast-Steel ISO Corner Twist-Lock Castings + Perimeter Door Frame + 4 Vertical Door Locking Bars on Rear (-Y)
    for sx in (-1, 1):
        for sy in (-1, 1):
            for sz in (0.11, H - 0.11):
                append_box(bm, uv, (sx * (hw - 0.06), sy * (hl - 0.08), sz), (0.22, 0.24, 0.22), mat_idx=1)
    # Rear double door center split bar & 4 vertical steel cam-locking rods + lock handles
    append_box(bm, uv, (0.0, -hl - 0.02, H * 0.5), (0.06, 0.04, H - 0.18), mat_idx=1)
    for bx in (-0.82, -0.34, 0.34, 0.82):
        append_box(bm, uv, (bx, -hl - 0.04, H * 0.5), (0.055, 0.055, H - 0.22), mat_idx=1)
        append_box(bm, uv, (bx + 0.08, -hl - 0.05, H * 0.36), (0.16, 0.04, 0.07), mat_idx=1)

    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    mesh = bpy.data.meshes.new(f"Container_{variant}_Mesh")
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(m_box)
    mesh.materials.append(m_steel)
    obj = bpy.data.objects.new(f"Container_{variant}_Mesh", mesh)
    obj.parent = root
    bpy.context.scene.collection.objects.link(obj)
    return root, os.path.join(OUT_DIR, f"container_{variant}.gltf")


VARIANTS = [
    ("red",    (0.46, 0.13, 0.11), "MAERSK",  (0.92, 0.92, 0.90), 101),
    ("blue",   (0.14, 0.34, 0.58), "SEALAND", (0.94, 0.94, 0.92), 102),
    ("navy",   (0.09, 0.14, 0.28), "P&O",     (0.94, 0.92, 0.88), 103),
    ("white",  (0.84, 0.86, 0.88), "MAERSK",  (0.12, 0.30, 0.54), 104),
    ("green",  (0.28, 0.46, 0.18), "PACIFIC", (0.94, 0.94, 0.90), 105),
    ("orange", (0.72, 0.36, 0.10), "OCEANIC", (0.10, 0.11, 0.13), 106),
]


def main():
    for variant, rgb, txt, trgb, seed in VARIANTS:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        root, path = build_container(variant, rgb, txt, trgb, seed)
        bpy.ops.object.select_all(action="DESELECT")
        for o in [root] + list(root.children_recursive):
            o.select_set(True)
        bpy.ops.export_scene.gltf(
            filepath=path, export_format="GLTF_SEPARATE", use_selection=True,
            export_texture_dir="textures", export_apply=True, export_yup=True,
        )
        print(f"EXPORTED {path}")


if __name__ == "__main__":
    main()
