# Materials, UV1 (world box projection, or the builder's explicit UVs), UV2 atlas, Cycles AO bake, far LODs per rig node,
# glTF export of one mount module.
#   blender -b out/<kind>/<kind>.blend --python finish.py -- <out.gltf> [ao_size] [ao_samples]
# Adapted from tools/blender/ddg51/finish.py. Textures are shared by all kinds (assets/mounts/textures/); the AO map is
# per kind (<kind>_ao.png).
import bpy, bmesh, sys, os, math
import numpy as np
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
KIND = bpy.data.objects["MOUNT"]["kind"]
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = args[0] if args else os.path.join(HERE, "out", KIND, "gltf", KIND + ".gltf")
AO_SIZE = int(args[1]) if len(args) > 1 else 1024
AO_SAMPLES = int(args[2]) if len(args) > 2 else 48
TEX = os.path.join(HERE, "tex")
os.makedirs(os.path.dirname(OUT), exist_ok=True)
FAR_TRIS = {"ram": 600, "essm": 500, "mk38": 400, "ciws": 500}

# material -> (texture set, normal set, uv mode, tile metres, alpha)
MATS = {
    "M_Paint": ("mpaint", "mpaint", "box", 2.4, False),
    "M_PaintDark": ("mpaintdark", "mpaintdark", "box", 2.4, False),
    "M_PaintEO": ("mpainteo", "mpainteo", "box", 2.4, False),
    "M_Cover": ("mcover", "mcover", "box", 2.4, False),
    "M_Frangible": ("mfrangible", "mfrangible", "box", 0.6, False),
    "M_Rim": ("mrim", "mrim", "box", 0.6, False),
    "M_Barrel": ("mbarrel", "mbarrel", "box", 0.8, False),
    "M_Brake": ("mbrake", "mbrake", "box", 0.8, False),
    "M_Rod": ("mrod", None, "box", 0.5, False),
    "M_Rubber": ("mrubber", None, "box", 0.5, False),
    "M_Glass": ("mglass", None, "box", 0.5, False),
    "M_Strap": ("mstrap", None, "box", 0.5, False),
    "M_Door": ("mdoor", "mdoor", "explicit", None, False),
    "M_Riveted": ("mriveted", "mriveted", "explicit", None, False),
    "M_Caution": ("mcaution", "mcaution", "explicit", None, False),
    "M_Warning": ("mwarning", "mwarning", "explicit", None, False),
    "M_Instr": ("minstr", "minstr", "explicit", None, False),
    "M_Net": ("mnet", None, "explicit", None, True),
    "M_RivetCyl": ("mrivetcyl", "mrivetcyl", "explicit", None, False),
    "M_Radome": ("mradome", "mradome", "box", 2.4, False),
    "M_Flir": ("mflir", "mflir", "box", 1.0, False),
    "M_Brass": ("mbrass", None, "box", 0.5, False),
    "M_SafetyRed": ("msafety", "msafety", "box", 0.5, False),
}


def gltf_output_group():
    g = bpy.data.node_groups.get("glTF Material Output")
    if g:
        return g
    g = bpy.data.node_groups.new("glTF Material Output", 'ShaderNodeTree')
    g.interface.new_socket("Occlusion", in_out='INPUT', socket_type='NodeSocketFloat')
    g.interface.new_socket("Thickness", in_out='INPUT', socket_type='NodeSocketFloat')
    return g


AO = bpy.data.images.new(KIND + "_ao", AO_SIZE, AO_SIZE)
AO.colorspace_settings.name = 'Non-Color'
AO.generated_color = (1, 1, 1, 1)


def img(name, color):
    p = os.path.join(TEX, name + ".png")
    if not os.path.exists(p):
        return None
    i = bpy.data.images.load(p, check_existing=True)
    i.colorspace_settings.name = 'sRGB' if color else 'Non-Color'
    return i


def build_material(mname, spec):
    tex, ntex, mode, tile, alpha = spec
    m = bpy.data.materials.get(mname) or bpy.data.materials.new(mname)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputMaterial')
    bs = nt.nodes.new('ShaderNodeBsdfPrincipled')
    nt.links.new(bs.outputs[0], out.inputs['Surface'])
    uv1 = nt.nodes.new('ShaderNodeUVMap'); uv1.uv_map = "UVMap"
    a = nt.nodes.new('ShaderNodeTexImage'); a.image = img(tex + "_albedo", True)
    nt.links.new(uv1.outputs[0], a.inputs[0])
    nt.links.new(a.outputs['Color'], bs.inputs['Base Color'])
    if alpha:
        nt.links.new(a.outputs['Alpha'], bs.inputs['Alpha'])
        try:
            m.surface_render_method = 'DITHERED'
        except Exception:
            pass
    oi = nt.nodes.new('ShaderNodeTexImage'); oi.image = img(tex + "_orm", False)
    nt.links.new(uv1.outputs[0], oi.inputs[0])
    sep = nt.nodes.new('ShaderNodeSeparateColor')
    nt.links.new(oi.outputs['Color'], sep.inputs[0])
    nt.links.new(sep.outputs[1], bs.inputs['Roughness'])
    nt.links.new(sep.outputs[2], bs.inputs['Metallic'])
    if ntex:
        ni = nt.nodes.new('ShaderNodeTexImage'); ni.image = img(ntex + "_normal", False)
        nt.links.new(uv1.outputs[0], ni.inputs[0])
        nm = nt.nodes.new('ShaderNodeNormalMap'); nm.uv_map = "UVMap"
        nt.links.new(ni.outputs['Color'], nm.inputs['Color'])
        nt.links.new(nm.outputs['Normal'], bs.inputs['Normal'])
    uv2 = nt.nodes.new('ShaderNodeUVMap'); uv2.uv_map = "UV2"
    ao = nt.nodes.new('ShaderNodeTexImage'); ao.image = AO; ao.name = "AO_BAKE"
    nt.links.new(uv2.outputs[0], ao.inputs[0])
    sep2 = nt.nodes.new('ShaderNodeSeparateColor')
    nt.links.new(ao.outputs['Color'], sep2.inputs[0])
    go = nt.nodes.new('ShaderNodeGroup'); go.node_tree = gltf_output_group()
    nt.links.new(sep2.outputs[0], go.inputs['Occlusion'])
    nt.nodes.active = ao
    return m


for mname, spec in MATS.items():
    build_material(mname, spec)

# ------------------------------------------------------------------ UV1: world box projection, explicit UVs kept
meshes = [o for o in bpy.data.objects if o.type == 'MESH' and not o.name.endswith("_Far")]
custom_fars = [o for o in bpy.data.objects if o.type == 'MESH' and o.name.endswith("_Far")]
for ob in meshes:
    me = ob.data
    if "UVMap" not in me.uv_layers:
        me.uv_layers.new(name="UVMap")
    for l in list(me.uv_layers):
        if l.name != "UVMap":
            me.uv_layers.remove(l)
    bm = bmesh.new(); bm.from_mesh(me); bm.normal_update()
    uvl = bm.loops.layers.uv["UVMap"]
    mw = ob.matrix_world; nmat = mw.to_3x3()
    for f in bm.faces:
        mname = me.materials[f.material_index].name if me.materials else "M_Paint"
        tex, ntex, mode, tile, alpha = MATS.get(mname, MATS["M_Paint"])
        if mode == "explicit":
            continue
        n = (nmat @ f.normal).normalized()
        ax = max(range(3), key=lambda i: abs(n[i]))
        for l in f.loops:
            p = mw @ l.vert.co
            if ax == 0:
                u, v = p.y / tile, p.z / tile
            elif ax == 1:
                u, v = p.x / tile, p.z / tile
            else:
                u, v = p.x / tile, p.y / tile
            l[uvl].uv = (u, v)
    bm.to_mesh(me); bm.free()
    me.uv_layers.new(name="UV2")
    me.uv_layers.active = me.uv_layers["UV2"]

bpy.ops.object.select_all(action='DESELECT')
for ob in meshes:
    ob.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=math.radians(50), island_margin=0.002, area_weight=0.0, scale_to_bounds=False)
bpy.ops.uv.pack_islands(margin=0.003, rotate=True)
bpy.ops.object.mode_set(mode='OBJECT')
for ob in meshes:
    ob.data.uv_layers.active = ob.data.uv_layers["UVMap"]
    ob.data.uv_layers["UVMap"].active_render = True

# ------------------------------------------------------------------ AO bake (ground plane under the module so the base darkens)
sc = bpy.context.scene
sc.render.engine = 'CYCLES'
sc.cycles.samples = AO_SAMPLES
try:
    prefs = bpy.context.preferences.addons['cycles'].preferences
    for dt in ('OPTIX', 'CUDA', 'HIP'):
        try:
            prefs.compute_device_type = dt; prefs.get_devices()
            if any(d.type == dt for d in prefs.devices):
                for d in prefs.devices:
                    d.use = d.type == dt
                sc.cycles.device = 'GPU'; break
        except TypeError:
            pass
except Exception as e:
    print("gpu setup", e)
gme = bpy.data.meshes.new("ground"); gbm = bmesh.new()
bmesh.ops.create_grid(gbm, x_segments=1, y_segments=1, size=6.0); gbm.to_mesh(gme); gbm.free()
ground = bpy.data.objects.new("ground", gme); sc.collection.objects.link(ground)
sc.world = sc.world or bpy.data.worlds.new("World")
sc.world.light_settings.distance = 0.8
bpy.ops.object.select_all(action='DESELECT')
for ob in meshes:
    ob.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
bpy.ops.object.bake(type='AO', uv_layer="UV2", use_clear=True, margin=4)
a = np.array(AO.pixels[:], dtype=np.float32).reshape(-1, 4)
a[:, :3] = 0.30 + 0.70 * a[:, :3]
AO.pixels.foreach_set(a.ravel()); AO.update()
AO.filepath_raw = os.path.join(TEX, KIND + "_ao.png"); AO.file_format = 'PNG'; AO.save()
bpy.data.objects.remove(ground, do_unlink=True)
print("AO baked")

for ob in custom_fars:
    for name in ("UVMap", "UV2"):
        if name not in ob.data.uv_layers:
            ob.data.uv_layers.new(name=name)
    for layer in ob.data.uv_layers:
        for index, loop in enumerate(layer.data):
            co = ob.data.vertices[ob.data.loops[index].vertex_index].co
            loop.uv = (co.x * 0.25 + 0.5, co.y * 0.25 + 0.5)
    ob.data.uv_layers.active = ob.data.uv_layers["UVMap"]

# ------------------------------------------------------------------ far LODs: one decimated mesh per rig node (keeps train/elev)
R = bpy.data.objects["MOUNT"]
TR = bpy.data.objects.get("MOUNT_Train"); EL = bpy.data.objects.get("MOUNT_Elev")


def owner(o):
    p = o
    while p is not None:
        if p == EL:
            return EL
        if p == TR:
            return TR
        p = p.parent
    return R


groups = {}
for o in meshes:
    if o.name.startswith("Fine_"):
        continue
    groups.setdefault(owner(o), []).append(o)
total = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for g in groups.values() for o in g)
for node, objs in groups.items():
    tag = {R: "Base", TR: "Train", EL: "Elev"}[node]
    custom = bpy.data.objects.get("MOUNT_%sLod_Far" % tag)
    if custom is not None:
        print("far custom", custom.name, sum(len(p.vertices) - 2 for p in custom.data.polygons))
        continue
    copies = []
    for o in objs:
        c = o.copy(); c.data = o.data.copy(); c.parent = None
        c.matrix_world = o.matrix_world.copy()
        sc.collection.objects.link(c); copies.append(c)
    bpy.ops.object.select_all(action='DESELECT')
    for c in copies:
        c.select_set(True)
    bpy.context.view_layer.objects.active = copies[0]
    if len(copies) > 1:
        bpy.ops.object.join()
    far = bpy.context.view_layer.objects.active
    far.name = far.data.name = "MOUNT_%sLod_Far" % tag
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    tris = sum(len(p.vertices) - 2 for p in far.data.polygons)
    budget = FAR_TRIS.get(KIND, 500) * tris / max(1, total)
    dec = far.modifiers.new("dec", 'DECIMATE'); dec.ratio = min(1.0, max(budget, 40) / max(1, tris))
    bpy.ops.object.modifier_apply(modifier="dec")
    mw = node.matrix_world.copy()
    far.parent = node
    far.matrix_parent_inverse = mw.inverted()
    print("far", far.name, sum(len(p.vertices) - 2 for p in far.data.polygons), "from", tris)

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(os.path.dirname(OUT), KIND + "_final.blend"))
bpy.ops.object.select_all(action='DESELECT')
bpy.ops.export_scene.gltf(filepath=OUT, export_format='GLTF_SEPARATE', export_texture_dir='../textures', export_yup=True,
                          export_apply=True, export_texcoords=True, export_normals=True, export_tangents=True,
                          export_materials='EXPORT', export_image_format='AUTO', use_selection=False,
                          export_extras=True, export_cameras=False, export_lights=False)
print("EXPORTED", OUT)
