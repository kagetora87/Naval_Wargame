"""Crew figure (docs/specs/crew_mg_design_spec.md section 1): stylised 'toy sailor' in blue coveralls, orange
foam-panel lifejacket with a horseshoe collar, dark green helmet, 8 face/skin variants in one atlas.
One skinned mesh (rigid weights per part), one material, bones Root/Pelvis/Spine/Head/UpperArm_L/R/Forearm_L/R/Leg_L/R.
Run: python3 tools/blender/crew/build_crew.py  (needs `pip install bpy`; textures from texgen.py first)
Output: assets/crew/crew.gltf (+ .bin), textures referenced from assets/crew/textures/.
Coordinates in the spec frame: metres, +Y up, the figure faces -Z, its right hand is +X, origin between the feet."""
import math, os, sys
import bpy, bmesh
from mathutils import Vector, Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "../../.."))
OUT = os.path.join(ROOT, "assets/crew")
A = 512.0

def G(p):           # spec (x, y, z) -> Blender (x, -z, y)
    return Vector((p[0], -p[2], p[1]))

def px(u, v):       # atlas pixel (x right, y down) -> UV
    return (u / A, 1.0 - v / A)

bpy.ops.wm.read_factory_settings(use_empty=True)

bm = bmesh.new()
uvl = bm.loops.layers.uv.new("UVMap")
dl = bm.verts.layers.deform.new()
BONES = ["Root", "Pelvis", "Spine", "Head", "UpperArm_L", "UpperArm_R", "Forearm_L", "Forearm_R", "Leg_L", "Leg_R"]
BI = {b: i for i, b in enumerate(BONES)}
tri_count = [0]

def add_loft(rings, uv_of, bone, cap0=True, cap1=True, closed=True):
    """rings: list of lists of spec points (same count each); uv_of(i_ring, j_point) -> (u_px, v_px).
    Rings run along the form; points run around it. A pole vertex closes each end (smooth cap)."""
    n = len(rings[0])
    vs = []
    for i, ring in enumerate(rings):
        row = []
        for j, p in enumerate(ring):
            v = bm.verts.new(G(p)); v[dl][BI[bone]] = 1.0
            row.append(v)
        vs.append(row)
    def quad(a, b, c, d, ua, ub, uc, ud):
        f = bm.faces.new((a, b, c, d)); f.smooth = True
        for lp, uv in zip(f.loops, (ua, ub, uc, ud)):
            lp[uvl].uv = px(*uv)
        tri_count[0] += 2
    m = n if closed else n - 1
    for i in range(len(rings) - 1):
        for j in range(m):
            j1 = (j + 1) % n
            uj1 = uv_of(i, j + 1) if closed else uv_of(i, j1)
            uj1b = uv_of(i + 1, j + 1) if closed else uv_of(i + 1, j1)
            quad(vs[i][j], vs[i][j1], vs[i + 1][j1], vs[i + 1][j],
                 uv_of(i, j), uj1, uj1b, uv_of(i + 1, j))
    for end, cap in ((0, cap0), (len(rings) - 1, cap1)):
        if not cap:
            continue
        ring = rings[end]
        c = sum((Vector(p) for p in ring), Vector()) / n
        # push the pole out along the form's axis a little so the cap is a dome, not a flat disc
        other = sum((Vector(p) for p in rings[1 if end == 0 else -2]), Vector()) / n
        c = c + (c - other).normalized() * 0.25 * max((Vector(ring[0]) - c).length, 1e-4)
        pv = bm.verts.new(G(c)); pv[dl][BI[bone]] = 1.0
        for j in range(m):
            j1 = (j + 1) % n
            tri = (vs[end][j], vs[end][j1], pv) if end == len(rings) - 1 else (vs[end][j1], vs[end][j], pv)
            f = bm.faces.new(tri); f.smooth = True
            uvs = (uv_of(end, j), uv_of(end, j + 1), uv_of(end, j)) if end == len(rings) - 1 else (uv_of(end, j + 1), uv_of(end, j), uv_of(end, j))
            for lp, uv in zip(f.loops, uvs):
                lp[uvl].uv = px(*uv)
            tri_count[0] += 1

def ring_y(cy, y, rx, rz, n, cx=0.0, cz=0.0, squash=None):
    """Horizontal ring (about +Y), angle 0 = front (-Z), running clockwise seen from above (toward +X first)."""
    pts = []
    for j in range(n):
        a = 2 * math.pi * j / n
        x, z = math.sin(a) * rx, -math.cos(a) * rz
        if squash:
            x, z = squash(a, x, z)
        pts.append((cx + x, y, cz + z))
    return pts

def ring_axis(c, axis, r0, r1, n, ref=Vector((0, 0, -1))):
    """Ring about an arbitrary axis (spec coords), radii r0 (along ref) and r1."""
    axis = Vector(axis).normalized()
    u = (ref - axis * ref.dot(axis))
    if u.length < 1e-4:
        u = Vector((1, 0, 0)) - axis * axis.x
    u.normalize()
    w = axis.cross(u)
    return [tuple(Vector(c) + u * math.cos(2 * math.pi * j / n) * r0 + w * math.sin(2 * math.pi * j / n) * r1) for j in range(n)]

def wrap_uv(x0, wpx, v0, v1, nring, npt):
    """UV for a wrapped form: u across x0..x0+wpx around the form (front at the middle), v from v0 (first ring) to v1."""
    def f(i, j):
        return (x0 + wpx * (j / npt), v0 + (v1 - v0) * i / max(nring - 1, 1))
    return f

# ---------------------------------------------------------------- torso (coveralls): soft barrel, collar roll
NT = 12
prof = [(0.60, 0.17, 0.13), (0.66, 0.21, 0.145), (0.80, 0.22, 0.15), (0.95, 0.205, 0.145), (1.10, 0.215, 0.15),
        (1.22, 0.20, 0.14), (1.27, 0.12, 0.10), (1.31, 0.075, 0.07)]
rings = [ring_y(0, y, rx, rz, NT) for y, rx, rz in prof]
add_loft(rings, wrap_uv(0, 128, 200, 96, len(rings), NT), "Spine", cap0=True, cap1=False)

# ---------------------------------------------------------------- lifejacket: foam panels proud of the torso
prof = [(0.80, 0.25, 0.185), (0.86, 0.265, 0.20), (1.05, 0.27, 0.205), (1.22, 0.255, 0.195), (1.30, 0.21, 0.17)]
def vest_squash(a, x, z):
    # front opening: a shallow groove down the centre front between the two panels
    g = math.exp(-((a if a < math.pi else a - 2 * math.pi) ** 2) / 0.02)
    return x, z * (1 - 0.12 * g)
rings = [ring_y(0, y, rx, rz, NT, squash=vest_squash) for y, rx, rz in prof]
add_loft(rings, wrap_uv(256, 128, 150, 10, len(rings), NT), "Spine", cap0=True, cap1=False)
# horseshoe collar: a thick tube lying over the shoulders, open at the front
NC, NCR = 14, 8
pts = []
for k in range(NC + 1):
    a = math.radians(-140 + 280 * k / NC) + math.pi      # around the back, ends at the front
    pts.append(Vector((math.sin(a) * 0.2, 1.33 + 0.03 * math.cos(a) ** 2, -math.cos(a) * 0.16)))
rings = []
for k, p in enumerate(pts):
    t = (pts[min(k + 1, NC)] - pts[max(k - 1, 0)]).normalized()
    rad = 0.075 * (0.75 + 0.25 * math.sin(math.pi * k / NC))
    rings.append(ring_axis(p, t, rad, rad * 0.8, NCR, ref=Vector((0, 1, 0))))
add_loft(rings, lambda i, j: (256 + 128 * i / NC, 152 + 38 * j / NCR), "Spine", cap0=True, cap1=True)

# ---------------------------------------------------------------- head: egg with a nose bump (features are texture)
NH = 14
hprof = [(1.27, 0.06), (1.30, 0.115), (1.36, 0.145), (1.44, 0.152), (1.52, 0.15), (1.58, 0.135), (1.62, 0.095)]
rings = []
for y, r in hprof:
    # NH + 1 points from the back round to the back again (seam at the back, under the helmet rim)
    ring = []
    for j in range(NH + 1):
        a = math.pi + 2 * math.pi * j / NH
        an = math.atan2(math.sin(a), math.cos(a))
        bump = 0.018 * math.exp(-(an ** 2) / 0.04) * math.exp(-((y - 1.43) ** 2) / 0.0015)   # nose
        ring.append((math.sin(a) * r, y, -math.cos(a) * r * 1.05 - bump - 0.005))
    rings.append(ring)
def head_uv(i, j):
    # cylindrical projection into face tile 0: front at u 32, the back seam at the tile edges
    # the front half of the head gets the whole tile (features at a readable size); the back half takes the
    # tile's edge columns (hair at the top, skin at the neck)
    an = (j / NH - 0.5) * 2 * math.pi
    u = 32 + 32 * max(-1.0, min(1.0, an / (math.pi / 2)))
    v = 384 + (1.62 - hprof[i][0]) / (1.62 - 1.27) * 47
    return (min(max(u, 0.5), 63.5), v)
add_loft(rings, head_uv, "Head", cap0=True, cap1=True, closed=False)

# ---------------------------------------------------------------- helmet: rounded dome, rim flaring and dipping over the ears/nape
NHel = 14
hel = [(1.80, 0.02, 0.02), (1.795, 0.08, 0.09), (1.77, 0.14, 0.155), (1.72, 0.185, 0.205), (1.66, 0.20, 0.22), (1.60, 0.205, 0.225), (1.575, 0.22, 0.24)]
def hel_sq(a, x, z):
    return x, z
rings = []
for k, (y, rx, rz) in enumerate(hel):
    ring = ring_y(0, y, rx, rz, NHel, cz=0.01)
    if k >= len(hel) - 2:      # rim dips over the ears and nape, rises at the brow
        ring = [(p[0], p[1] - 0.035 * (1 - abs(math.cos(2 * math.pi * j / NHel))) - 0.02 * max(0, math.cos(2 * math.pi * j / NHel + math.pi)), p[2])
                for j, p in enumerate(ring)]
    rings.append(ring)
# rolled rim: turn the last ring back up and in (underside)
last = rings[-1]
rings.append([(p[0] * 0.93, p[1] + 0.025, (p[2] - 0.01) * 0.93 + 0.01 * 0.93) for p in last])
add_loft(rings, wrap_uv(256, 128, 192, 320, len(rings), NHel), "Head", cap0=True, cap1=False)

# ---------------------------------------------------------------- arms: tapered sleeves with a cuff roll, mitten hands
NA = 8
def limb(p0, p1, r0, r1, bone, uvx, uvv0, uvv1, nseg=3, cap0=True, cap1=False):
    d = Vector(p1) - Vector(p0)
    rings = []
    for k in range(nseg + 1):
        t = k / nseg
        c = Vector(p0) + d * t
        r = r0 + (r1 - r0) * t
        rings.append(ring_axis(c, d, r, r, NA))
    add_loft(rings, wrap_uv(uvx, 128, uvv0, uvv1, len(rings), NA), bone, cap0=cap0, cap1=cap1)

SH_Y, EL_DROP = 1.22, 0.25
for s, side in ((-1, "L"), (1, "R")):
    sh = Vector((s * 0.25, SH_Y, 0.0))
    dn = Vector((s * math.sin(math.radians(10)), -math.cos(math.radians(10)), 0))   # hangs 10 deg out
    el = sh + dn * EL_DROP
    wr = el + dn * 0.23
    limb(sh + Vector((0, 0.03, 0)) - dn * 0.04, el, 0.075, 0.064, "UpperArm_" + side, 128, 0, 48)
    limb(el - dn * 0.02, wr, 0.064, 0.056, "Forearm_" + side, 128, 48, 92, cap0=False)
    # cuff roll
    limb(wr - dn * 0.02, wr + dn * 0.025, 0.062, 0.06, "Forearm_" + side, 128, 86, 96, nseg=1, cap0=False, cap1=False)
    # mitten hand with a thumb bump (skin strip of face tile 0)
    hc = wr + dn * 0.07
    rings = []
    for k, (t, rr) in enumerate(((-0.06, 0.03), (-0.03, 0.05), (0.01, 0.055), (0.05, 0.045), (0.075, 0.02))):
        c = hc + dn * t
        rg = ring_axis(c, dn, rr * 0.75, rr, NA, ref=Vector((1, 0, 0)))
        rings.append(rg)
    add_loft(rings, lambda i, j: (4 + 56 * j / NA, 434 + 12 * i / 4), "Forearm_" + side)
    th = hc + dn * 0.0 + Vector((0, 0, -0.045))
    rings = [ring_axis(th + dn * t, Vector((0, 0, -1)) + dn * 0.5, 0.02, 0.02, 6) for t in (0.0,)]
    rings = [ring_axis(th, Vector((0, 0, -1)), 0.022, 0.022, 6), ring_axis(th + Vector((0, -0.01, -0.03)), Vector((0, -0.3, -1)), 0.017, 0.017, 6)]
    add_loft(rings, lambda i, j: (4 + 56 * j / 6, 436 + 8 * i), "Forearm_" + side, cap0=False)

# ---------------------------------------------------------------- legs: short tapered trousers bagged over the boots
for s, side in ((-1, "L"), (1, "R")):
    top = Vector((s * 0.11, 0.66, 0.0)); bot = Vector((s * 0.115, 0.16, 0.0))
    rings = []
    for k, (t, r) in enumerate(((0.0, 0.10), (0.35, 0.095), (0.75, 0.085), (0.92, 0.088), (1.0, 0.083))):
        rings.append(ring_axis(top + (bot - top) * t, bot - top, r, r, NA))
    add_loft(rings, wrap_uv(0, 128, 200, 256, len(rings), NA), "Leg_" + side, cap0=True, cap1=True)
    # boot: rounded toe cap forward (-Z), heel block, sole lip
    bc = Vector((s * 0.115, 0.0, -0.04))
    rings = []
    for k, (zz, w, h) in enumerate(((0.12, 0.05, 0.10), (0.08, 0.068, 0.15), (0.0, 0.07, 0.17), (-0.09, 0.068, 0.12), (-0.15, 0.055, 0.08), (-0.18, 0.03, 0.05))):
        c = bc + Vector((0, 0, zz))
        pts = []
        for j in range(NA):
            a = 2 * math.pi * j / NA
            pts.append((c.x + math.sin(a) * w, max(0.0, h * 0.5 + math.cos(a) * h * 0.5), c.z))
        rings.append(pts)
    add_loft(rings, wrap_uv(384, 128, 196, 252, len(rings), NA), "Leg_" + side)

print("crew LOD0 triangles:", tri_count[0])

me = bpy.data.meshes.new("CrewMesh")
bm.to_mesh(me)
bm.free()
ob = bpy.data.objects.new("CrewBody", me)
bpy.context.scene.collection.objects.link(ob)
for b in BONES:
    ob.vertex_groups.new(name=b)
# the deform layer indices follow BONES order, matching the vertex groups created in that order

# ---------------------------------------------------------------- material (atlas)
tex = os.path.join(OUT, "textures")
mat = bpy.data.materials.new("M_Crew"); mat.use_nodes = True
nt = mat.node_tree; bsdf = nt.nodes["Principled BSDF"]
def img(name, colour):
    im = bpy.data.images.load(os.path.join(tex, name))
    im.colorspace_settings.name = "sRGB" if colour else "Non-Color"
    n = nt.nodes.new("ShaderNodeTexImage"); n.image = im; n.interpolation = "Linear"
    return n
a = img("crew_albedo.png", True); nt.links.new(a.outputs["Color"], bsdf.inputs["Base Color"])
o = img("crew_orm.png", False)
sep = nt.nodes.new("ShaderNodeSeparateColor"); nt.links.new(o.outputs["Color"], sep.inputs["Color"])
nt.links.new(sep.outputs["Green"], bsdf.inputs["Roughness"]); nt.links.new(sep.outputs["Blue"], bsdf.inputs["Metallic"])
nm = img("crew_normal.png", False)
nmn = nt.nodes.new("ShaderNodeNormalMap"); nt.links.new(nm.outputs["Color"], nmn.inputs["Color"]); nt.links.new(nmn.outputs["Normal"], bsdf.inputs["Normal"])
me.materials.append(mat)

# ---------------------------------------------------------------- armature
arm = bpy.data.armatures.new("CrewRig")
rig = bpy.data.objects.new("Crew", arm)
bpy.context.scene.collection.objects.link(rig)
bpy.context.view_layer.objects.active = rig
bpy.ops.object.mode_set(mode="EDIT")
def bone(name, head, tail, parent=None):
    b = arm.edit_bones.new(name); b.head = G(head); b.tail = G(tail)
    if parent: b.parent = arm.edit_bones[parent]
    return b
bone("Root", (0, 0, 0), (0, 0.2, 0))
bone("Pelvis", (0, 0.62, 0), (0, 0.80, 0), "Root")
bone("Spine", (0, 0.82, 0), (0, 1.28, 0), "Pelvis")
bone("Head", (0, 1.30, 0), (0, 1.62, 0), "Spine")
for s, side in ((-1, "L"), (1, "R")):
    dn = (s * math.sin(math.radians(10)), -math.cos(math.radians(10)), 0)
    sh = (s * 0.25, SH_Y, 0)
    el = tuple(sh[i] + dn[i] * EL_DROP for i in range(3))
    wr = tuple(el[i] + dn[i] * 0.3 for i in range(3))
    bone("UpperArm_" + side, sh, el, "Spine")
    bone("Forearm_" + side, el, wr, "UpperArm_" + side)
    bone("Leg_" + side, (s * 0.11, 0.62, 0), (s * 0.115, 0.05, 0), "Pelvis")
bpy.ops.object.mode_set(mode="OBJECT")
ob.parent = rig
mod = ob.modifiers.new("Armature", "ARMATURE"); mod.object = rig

# ---------------------------------------------------------------- export
os.makedirs(OUT, exist_ok=True)
bpy.ops.object.select_all(action="SELECT")
bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, "crew.gltf"), export_format="GLTF_SEPARATE", export_texture_dir="textures",
                          export_skins=True, export_animations=False, export_yup=True, export_image_format="NONE"
                          if False else "AUTO", use_selection=False, export_apply=False)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "crew.blend"))
print("crew ->", os.path.join(OUT, "crew.gltf"))
