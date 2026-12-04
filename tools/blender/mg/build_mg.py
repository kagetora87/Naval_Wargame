"""Generic pintle-mounted heavy machine gun (docs/specs/crew_mg_design_spec.md section 2).
Nodes: MG (deck) -> MG_Train (vertical axis, pivot (0, 1.10, 0)) -> MG_Elev (athwart axis, (0, 1.25, 0)) -> MG_Muzzle;
MG_Gunner (empty on MG_Train at deck level, 0.60 behind the axis, where the crew figure's feet go); MG_Eject.
One 512 atlas: gunmetal | ship-grey paint / olive ammo box | black rubber + brass belt.
Run: python3 tools/blender/mg/build_mg.py   -> assets/weapons/mg/mg.gltf
Spec frame: metres, +Y up, the gun points -Z. Blender object space is (x, -z, y)."""
import math, os
import bpy, bmesh
import numpy as np
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT = os.path.join(ROOT, "assets/weapons/mg")
TEX = os.path.join(OUT, "textures")
os.makedirs(TEX, exist_ok=True)

# ---------------------------------------------------------------- textures (numpy)
N = 512
rng = np.random.default_rng(3)
def noise(h, w, scale, oct=4, seed=0):
    r = np.random.default_rng(seed); out = np.zeros((h, w), np.float32); amp = 1.0; tot = 0
    for o in range(oct):
        s = max(1, int(scale * 2 ** o)); g = r.random((s + 2, s + 2)).astype(np.float32)
        ys = np.linspace(0, s, h); xs = np.linspace(0, s, w); y0 = ys.astype(int); x0 = xs.astype(int)
        fy = ys - y0; fx = xs - x0; fy = fy * fy * (3 - 2 * fy); fx = fx * fx * (3 - 2 * fx)
        a = g[y0][:, x0]; b = g[y0][:, x0 + 1]; c = g[y0 + 1][:, x0]; d = g[y0 + 1][:, x0 + 1]
        out += ((a * (1 - fx) + b * fx) * (1 - fy[:, None]) + (c * (1 - fx) + d * fx) * fy[:, None]) * amp; tot += amp; amp *= 0.5
    return out / tot
def srgb(c): return np.array(c, np.float32) / 255
alb = np.zeros((N, N, 3), np.float32); hgt = np.zeros((N, N), np.float32)
rough = np.zeros((N, N), np.float32); metal = np.zeros((N, N), np.float32)
H = 256
# gunmetal (0..256, 0..256): parkerised grain, worn brighter patches
n = noise(H, H, 10, 4, 1); wear = np.clip((noise(H, H, 6, 3, 2) - 0.62) * 5, 0, 1)
alb[0:H, 0:H] = srgb((46, 48, 50)) * (0.85 + 0.3 * n[..., None]) * (1 - wear[..., None]) + srgb((130, 132, 135)) * wear[..., None]
rough[0:H, 0:H] = 0.55 - 0.2 * wear; metal[0:H, 0:H] = 1.0
hgt[0:H, 0:H] = (rng.random((H, H)) * 0.15 + n * 0.3).astype(np.float32)
# ship-grey paint (256..512, 0..256): matches the LCS fittings, chips to darker primer, rust weeps
n = noise(H, H, 8, 4, 3); chips = (noise(H, H, 60, 1, 4) > 0.9).astype(np.float32) * (noise(H, H, 4, 2, 9) > 0.55)
c = srgb((128, 126, 120)) * (0.92 + 0.12 * n[..., None])
c = c * (1 - chips[..., None]) + srgb((80, 80, 78)) * chips[..., None]
yy = np.mgrid[0:H, 0:H][0].astype(np.float32)
weep = np.clip(noise(H, H, 25, 1, 5) - 0.6, 0, 1) * 3 * np.clip((yy - 200) / 56, 0, 1)
c = c * (1 - 0.5 * weep[..., None]) + srgb((110, 70, 40)) * 0.5 * weep[..., None]
alb[0:H, H:N] = c; rough[0:H, H:N] = 0.6; hgt[0:H, H:N] = n * 0.4 - chips * 0.3
# olive ammo box (0..256, 256..512): scuffed corners, stencil block
n = noise(H, H, 8, 4, 6)
c = srgb((78, 84, 56)) * (0.9 + 0.15 * n[..., None])
yy, xx = np.mgrid[0:H, 0:H].astype(np.float32)
stencil = ((np.abs(yy - 128) < 10) & (np.abs(xx - 128) < 60) & ((xx.astype(int) // 8) % 2 == 0)).astype(np.float32)
c = c * (1 - 0.8 * stencil[..., None]) + srgb((200, 195, 150)) * 0.8 * stencil[..., None]
edge = np.clip(1 - np.minimum(np.minimum(xx, H - xx), np.minimum(yy, H - yy)) / 10, 0, 1) * (n > 0.5)
c = c * (1 - edge[..., None]) + srgb((90, 90, 85)) * edge[..., None]
alb[H:N, 0:H] = c; rough[H:N, 0:H] = 0.65; hgt[H:N, 0:H] = n * 0.3
# black rubber grips (256..512, 256..384): knurl; brass belt (256..512, 384..512): links and rounds
yy, xx = np.mgrid[0:128, 0:H].astype(np.float32)
knurl = (np.sin(xx * 1.6) * np.sin(yy * 1.6)) * 0.5 + 0.5
alb[H:H + 128, H:N] = srgb((25, 25, 26)) * (0.9 + 0.2 * knurl[..., None]); rough[H:H + 128, H:N] = 0.8; hgt[H:H + 128, H:N] = knurl * 0.5
rnd = ((xx % 16) < 11).astype(np.float32)
c = srgb((176, 140, 60)) * rnd[..., None] + srgb((40, 40, 42)) * (1 - rnd[..., None])
alb[H + 128:N, H:N] = c * (0.9 + 0.1 * noise(128, H, 8, 2, 7)[..., None]); rough[H + 128:N, H:N] = 0.35 + 0.3 * (1 - rnd)
metal[H + 128:N, H:N] = 1.0; hgt[H + 128:N, H:N] = rnd * np.sin(np.clip((xx % 16) / 11, 0, 1) * np.pi)
from PIL import Image
def save(a, name): Image.fromarray(np.clip(a * 255 + 0.5, 0, 255).astype(np.uint8)).save(os.path.join(TEX, name))
save(np.clip(alb, 0, 1), "mg_albedo.png")
gy, gx = np.gradient(hgt); nm = np.dstack([-gx * 1.5, gy * 1.5, np.ones_like(hgt)]); nm /= np.linalg.norm(nm, axis=2, keepdims=True)
save(nm * 0.5 + 0.5, "mg_normal.png")
save(np.dstack([np.ones_like(rough), np.clip(rough, 0, 1), metal]), "mg_orm.png")
REG = {"metal": (0, 0), "paint": (0.5, 0), "olive": (0, 0.5), "rubber": (0.5, 0.5), "brass": (0.5, 0.75)}   # UV region origin (u, v from top)
RS = {"metal": (0.5, 0.5), "paint": (0.5, 0.5), "olive": (0.5, 0.5), "rubber": (0.5, 0.25), "brass": (0.5, 0.25)}

# ---------------------------------------------------------------- geometry
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
def G(p): return Vector((p[0], -p[2], p[1]))

def empty(name, p, parent=None):
    e = bpy.data.objects.new(name, None); sc.collection.objects.link(e)
    if parent: e.parent = parent; e.matrix_parent_inverse = parent.matrix_world.inverted()
    e.location = G(p)
    bpy.context.view_layer.update()
    return e

parts = {}       # name -> (bmesh, region)
def part(name, region):
    if name not in parts: parts[name] = (bmesh.new(), region)
    return parts[name][0]

def lathe(bm, prof, n, c=(0, 0, 0), axis="y", yaw=0.0):
    """Revolve a profile [(r, h)] about an axis through c: 'y' vertical, 'z' along the barrel (-Z forward)."""
    rings = []
    for r, h in prof:
        ring = []
        for j in range(n):
            a = 2 * math.pi * j / n
            if axis == "y": p = (c[0] + math.cos(a) * r, c[1] + h, c[2] + math.sin(a) * r)
            elif axis == "z": p = (c[0] + math.cos(a) * r, c[1] + math.sin(a) * r, c[2] - h)
            else: p = (c[0] + h, c[1] + math.sin(a) * r, c[2] + math.cos(a) * r)
            ring.append(bm.verts.new(G(p)))
        rings.append(ring)
    for i in range(len(rings) - 1):
        for j in range(n):
            f = bm.faces.new((rings[i][j], rings[i][(j + 1) % n], rings[i + 1][(j + 1) % n], rings[i + 1][j])); f.smooth = True
    for ring, flip in ((rings[0], True), (rings[-1], False)):
        if len(set(v.co.to_tuple(4) for v in ring)) > 2:
            f = bm.faces.new(list(reversed(ring)) if flip else ring); f.smooth = False
    return rings

def rbox(bm, c, s, r=0.01, seg=1, yaw=0.0, pitch=0.0):
    """Box with rounded edges (bevelled), centre c, size s."""
    tmp = bmesh.new()
    bmesh.ops.create_cube(tmp, size=1.0)
    for v in tmp.verts: v.co = Vector((v.co.x * s[0], v.co.y * s[2], v.co.z * s[1]))   # blender (x, -z, y) sizes
    bmesh.ops.bevel(tmp, geom=list(tmp.edges), offset=min(r, min(s) * 0.45), segments=seg, profile=0.5, affect="EDGES")
    R = Matrix.Rotation(math.radians(-yaw), 4, "Z") @ Matrix.Rotation(math.radians(pitch), 4, "X")
    bmesh.ops.transform(tmp, matrix=Matrix.Translation(G(c)) @ R, verts=tmp.verts)
    for f in tmp.faces: f.smooth = True
    me = bpy.data.meshes.new("t"); tmp.to_mesh(me); tmp.free(); bm.from_mesh(me); bpy.data.meshes.remove(me)

def tube(bm, pts, r, n=8):
    """Swept tube along spec points (bent grips frame, belt, handle)."""
    rings = []
    for k, p in enumerate(pts):
        t = (Vector(pts[min(k + 1, len(pts) - 1)]) - Vector(pts[max(k - 1, 0)])).normalized()
        u = t.cross(Vector((0, 1, 0)) if abs(t.y) < 0.9 else Vector((1, 0, 0))).normalized(); w = t.cross(u)
        rings.append([bm.verts.new(G(Vector(p) + (u * math.cos(2 * math.pi * j / n) + w * math.sin(2 * math.pi * j / n)) * r)) for j in range(n)])
    for i in range(len(rings) - 1):
        for j in range(n):
            f = bm.faces.new((rings[i][j], rings[i][(j + 1) % n], rings[i + 1][(j + 1) % n], rings[i + 1][j])); f.smooth = True
    bm.faces.new(list(reversed(rings[0]))); bm.faces.new(rings[-1])

# --- fixed: base plate with bolt heads, tapered pedestal with gussets and collar (ship-grey paint)
b = part("MG_Pedestal", "paint")
lathe(b, [(0.0, 0.0), (0.25, 0.0), (0.25, 0.02), (0.235, 0.03), (0.0, 0.03)], 24)
for k in range(6):
    a = 2 * math.pi * k / 6
    lathe(b, [(0.0, 0.03), (0.018, 0.03), (0.018, 0.045), (0.012, 0.05), (0.0, 0.05)], 6, c=(math.cos(a) * 0.2, 0, math.sin(a) * 0.2))
lathe(b, [(0.08, 0.03), (0.075, 0.12), (0.06, 0.5), (0.055, 0.98), (0.07, 1.0), (0.07, 1.06), (0.05, 1.08)], 16)
for k in range(4):
    a = math.pi / 4 + k * math.pi / 2
    gx, gz = math.cos(a), math.sin(a)
    v = [b.verts.new(G(p)) for p in ((gx * 0.07, 0.03, gz * 0.07), (gx * 0.2, 0.03, gz * 0.2), (gx * 0.07, 0.3, gz * 0.07))]
    off = Vector((-gz, 0, gx)) * 0.006
    v2 = [b.verts.new(G(Vector(p) + off)) for p in ((gx * 0.07, 0.03, gz * 0.07), (gx * 0.2, 0.03, gz * 0.2), (gx * 0.07, 0.3, gz * 0.07))]
    v = [b.verts.new(G(Vector(p) - off)) for p in ((gx * 0.07, 0.03, gz * 0.07), (gx * 0.2, 0.03, gz * 0.2), (gx * 0.07, 0.3, gz * 0.07))]
    b.faces.new(v); b.faces.new(list(reversed(v2)))
    for i in range(3): b.faces.new((v[i], v[(i + 1) % 3], v2[(i + 1) % 3], v2[i]))

# --- MG_Train: U yoke with rounded cheeks, friction lock lever, shield (paint)
y = part("MG_Yoke", "paint")
lathe(y, [(0.0, 1.08), (0.065, 1.08), (0.065, 1.13), (0.0, 1.14)], 16)
for s in (-1, 1):
    rbox(y, (s * 0.085, 1.2, 0.0), (0.025, 0.2, 0.12), r=0.01)
rbox(y, (0, 1.12, 0.0), (0.2, 0.03, 0.1), r=0.01)
tube(y, [(0.1, 1.13, 0.0), (0.16, 1.11, 0.03), (0.19, 1.06, 0.05)], 0.008, 6)     # lock lever
sh = part("MG_Shield", "paint")
# flat shield, clipped top corners, barrel notch, rolled edge: a thin slab outline
outline = [(-0.30, 1.02), (0.30, 1.02), (0.30, 1.36), (0.22, 1.47), (0.06, 1.47), (0.06, 1.32), (-0.06, 1.32), (-0.06, 1.47), (-0.22, 1.47), (-0.30, 1.36)]
zf, zb = -0.36, -0.348
fv = [sh.verts.new(G((x, yy, zf))) for x, yy in outline]
bv = [sh.verts.new(G((x, yy, zb))) for x, yy in outline]
bmesh.ops.triangle_fill(sh, use_beauty=True, edges=[sh.edges.new((fv[i], fv[(i + 1) % len(fv)])) for i in range(len(fv))])
bmesh.ops.triangle_fill(sh, use_beauty=True, edges=[sh.edges.new((bv[i], bv[(i + 1) % len(bv)])) for i in range(len(bv))])
for i in range(len(fv)): sh.faces.new((fv[i], bv[i], bv[(i + 1) % len(bv)], fv[(i + 1) % len(fv)]))
tube(sh, [(x, yy, zf + 0.006) for x, yy in outline] + [(outline[0][0], outline[0][1], zf + 0.006)], 0.009, 6)    # rolled edge
for s in (-1, 1):
    rbox(sh, (s * 0.1, 1.1, -0.22), (0.03, 0.03, 0.26), r=0.008)      # struts from the yoke

# --- MG_Elev: cradle, receiver, barrel, flash hider, grips, ammunition box, belt
ER = 1.25
cr = part("MG_Cradle", "metal")
rbox(cr, (0, ER - 0.06, -0.05), (0.12, 0.04, 0.45), r=0.01)
for s in (-1, 1): lathe(cr, [(0.0, 0.0), (0.02, 0.0), (0.02, 0.2), (0.0, 0.2)], 8, c=(-0.1, ER, 0.0), axis="x") if s < 0 else None
rc = part("MG_Receiver", "metal")
rbox(rc, (0, ER + 0.02, -0.12), (0.10, 0.14, 0.56), r=0.015, seg=2)
rbox(rc, (0, ER + 0.095, -0.13), (0.09, 0.02, 0.42), r=0.008)            # top cover
rbox(rc, (0, ER + 0.12, 0.08), (0.03, 0.04, 0.05), r=0.006)              # rear sight block
tube(rc, [(0.05, ER + 0.03, -0.05), (0.09, ER + 0.03, -0.05), (0.09, ER + 0.03, 0.02)], 0.008, 6)   # charging handle
bl = part("MG_Barrel", "metal")
lathe(bl, [(0.0, 0.0), (0.045, 0.0), (0.045, 0.16), (0.04, 0.17), (0.032, 0.2), (0.03, 0.6), (0.026, 0.92), (0.026, 0.94), (0.035, 0.95), (0.035, 1.04), (0.0, 1.05)], 12, c=(0, ER + 0.02, -0.40), axis="z")
for k in range(5):                                                       # perforated jacket: rings of vents (as ribs)
    lathe(bl, [(0.046, 0.02 + k * 0.03), (0.049, 0.025 + k * 0.03), (0.046, 0.03 + k * 0.03)], 12, c=(0, ER + 0.02, -0.40), axis="z")
tube(bl, [(0, ER + 0.05, -0.55), (0, ER + 0.13, -0.58), (0, ER + 0.13, -0.70), (0, ER + 0.05, -0.73)], 0.01, 6)   # carrying handle
gr = part("MG_Grips", "rubber")
for s in (-1, 1):
    lathe(gr, [(0.0, -0.08), (0.016, -0.08), (0.018, -0.06), (0.018, 0.06), (0.016, 0.08), (0.0, 0.08)], 8, c=(s * 0.09, ER - 0.03, 0.18))
gf = part("MG_GripFrame", "metal")
tube(gf, [(-0.09, ER - 0.11, 0.18), (-0.09, ER - 0.12, 0.12), (-0.05, ER - 0.04, 0.12), (0.05, ER - 0.04, 0.12), (0.09, ER - 0.12, 0.12), (0.09, ER - 0.11, 0.18)], 0.012, 6)
tube(gf, [(-0.09, ER + 0.05, 0.18), (-0.06, ER + 0.05, 0.13), (0.06, ER + 0.05, 0.13), (0.09, ER + 0.05, 0.18)], 0.012, 6)
rbox(gf, (0, ER - 0.03, 0.17), (0.05, 0.03, 0.02), r=0.005)              # butterfly trigger
ab = part("MG_AmmoBox", "olive")
rbox(ab, (-0.16, ER - 0.02, -0.12), (0.16, 0.19, 0.30), r=0.012, seg=1)
rbox(ab, (-0.16, ER + 0.08, -0.12), (0.17, 0.02, 0.31), r=0.006)        # lid
rbox(ab, (-0.245, ER + 0.03, -0.12), (0.012, 0.04, 0.06), r=0.004)       # latch
rbox(ab, (-0.13, ER - 0.125, -0.12), (0.2, 0.015, 0.34), r=0.004)       # tray
belt = part("MG_Belt", "brass")
pts = [(-0.12, ER + 0.07, -0.12 + 0.0), (-0.09, ER + 0.11, -0.12), (-0.05, ER + 0.10, -0.12)]
bmv = []
for k in range(len(pts) - 1):
    p0, p1 = Vector(pts[k]), Vector(pts[k + 1])
    rbox(belt, tuple((p0 + p1) / 2), (max((p1 - p0).length, 0.02), 0.012, 0.03 * 3), r=0.004, yaw=0, pitch=0)

# ---------------------------------------------------------------- objects and UVs
def make_obj(name, bm, region, parent):
    me = bpy.data.meshes.new(name); bm.normal_update(); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); sc.collection.objects.link(ob)
    ob.parent = parent; ob.matrix_parent_inverse = parent.matrix_world.inverted()
    bpy.context.view_layer.objects.active = ob
    for o in sc.objects: o.select_set(o == ob)
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.cube_project(cube_size=0.6)
    bpy.ops.object.mode_set(mode="OBJECT")
    u0, v0 = REG[region]; su, sv = RS[region]
    for d in me.uv_layers[0].data:
        d.uv = (u0 + (d.uv[0] % 1.0) * su, 1 - v0 - (1 - (d.uv[1] % 1.0)) * sv)
    me.materials.append(MAT)
    for poly in me.polygons:
        if poly.use_smooth is False and len(poly.vertices) > 4: pass
    return ob

MAT = bpy.data.materials.new("M_MG"); MAT.use_nodes = True
nt = MAT.node_tree; bsdf = nt.nodes["Principled BSDF"]
def img(name, colour):
    im = bpy.data.images.load(os.path.join(TEX, name)); im.colorspace_settings.name = "sRGB" if colour else "Non-Color"
    n = nt.nodes.new("ShaderNodeTexImage"); n.image = im; return n
a = img("mg_albedo.png", True); nt.links.new(a.outputs["Color"], bsdf.inputs["Base Color"])
o = img("mg_orm.png", False); sep = nt.nodes.new("ShaderNodeSeparateColor"); nt.links.new(o.outputs["Color"], sep.inputs["Color"])
nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"]); nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])
nm_ = img("mg_normal.png", False); nn = nt.nodes.new("ShaderNodeNormalMap"); nt.links.new(nm_.outputs["Color"], nn.inputs["Color"]); nt.links.new(nn.outputs["Normal"], bsdf.inputs["Normal"])

root = empty("MG", (0, 0, 0))
train = empty("MG_Train", (0, 1.10, 0), root)
elev = empty("MG_Elev", (0, ER, 0), train)
empty("MG_Muzzle", (0, ER + 0.02, -1.45), elev)
empty("MG_Eject", (0.06, ER - 0.06, -0.1), elev)
empty("MG_Gunner", (0, 0, 0.60), train)
for name, (bm, region) in list(parts.items()):
    parent = root if name == "MG_Pedestal" else train if name in ("MG_Yoke", "MG_Shield") else elev
    make_obj(name, bm, region, parent)

tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in sc.objects if o.type == "MESH")
print("mg triangles:", tris)
bpy.ops.object.select_all(action="SELECT")
bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, "mg.gltf"), export_format="GLTF_SEPARATE", export_texture_dir="textures", export_yup=True)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "mg.blend"))
print("mg ->", os.path.join(OUT, "mg.gltf"))
