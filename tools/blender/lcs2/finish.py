# Materials, UVs (projection UV1 + packed UV2), AO bake, far LOD, glTF export.
#   blender -b lcs2.blend --python finish.py -- <out.glb> [ao_size] [ao_samples]
import bpy, bmesh, sys, os, math
import numpy as np
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = args[0] if args else os.path.join(HERE, "out", "lcs2.gltf")
AO_SIZE = int(args[1]) if len(args) > 1 else 4096
AO_SAMPLES = int(args[2]) if len(args) > 2 else 48
TEX = os.path.join(HERE, "tex")
os.makedirs(os.path.dirname(OUT), exist_ok=True)

for o in [o for o in bpy.data.objects if o.type == 'CAMERA']:
    bpy.data.objects.remove(o)

# ------------------------------------------------------------------ tinted detail sets for small parts
def tinted(name, rgb, rough, metal=0.0):
    p = os.path.join(TEX, name + "_albedo.png")
    src = bpy.data.images.load(os.path.join(TEX, "paintfit_albedo.png"))
    a = np.array(src.pixels[:], dtype=np.float32).reshape(-1, 4)
    lum = a[:, :3].mean(1, keepdims=True) / 0.57
    a[:, :3] = np.clip(lum * (np.array(rgb, dtype=np.float32) / 255.0), 0, 1)
    img = bpy.data.images.new(name + "_albedo", src.size[0], src.size[1])
    img.pixels.foreach_set(a.ravel()); img.update()
    img.filepath_raw = p; img.file_format = 'PNG'; img.save()
    bpy.data.images.remove(img); bpy.data.images.remove(src)
    o = bpy.data.images.new(name + "_orm", 64, 64)
    o.colorspace_settings.name = 'Non-Color'
    px = np.zeros((64, 64, 4), np.float32); px[..., 0] = 1; px[..., 1] = rough; px[..., 2] = metal; px[..., 3] = 1
    o.pixels.foreach_set(px.ravel()); o.update()
    o.filepath_raw = os.path.join(TEX, name + "_orm.png"); o.file_format = 'PNG'; o.save()
    bpy.data.images.remove(o)

tinted("black", (24, 24, 24), 0.8)
tinted("metal", (70, 72, 74), 0.4, 1.0)
tinted("white", (215, 215, 210), 0.5)
tinted("orange", (230, 95, 20), 0.5)
tinted("red", (190, 40, 30), 0.5)
tinted("fitdark", (98, 98, 95), 0.6)
tinted("interior", (84, 83, 80), 0.7)
tinted("bronze", (184, 148, 92), 0.3, 0.5)

# material -> (texture set, normal set, uv mode, tile metres, alpha)
MATS = {
    "M_Hull": ("hull", "hull", "side", None, False),
    "M_Super": ("paint", "paint", "box", 7.2, False),
    "M_Fit": ("paintfit", "paintfit", "box", 2.4, False),
    "M_Deck": ("deck", "deck", "box", 4.8, False),
    "M_FlightDeck": ("flightdeck", "flightdeck", "flight", None, False),
    "M_Glass": ("glass", "glass", "glass", 1.5, False),
    "M_Radome": ("radome", "radome", "box", 4.0, False),
    "M_Louvre": ("louvre", "louvre", "box", 0.6, False),
    "M_Hazard": ("hazard", "paintfit", "box", 1.0, False),
    "M_Net": ("net", None, "box", 1.5, True),
    "M_Black": ("black", "paintfit", "box", 2.4, False),
    "M_Metal": ("metal", "paintfit", "box", 2.4, False),
    "M_White": ("white", "paintfit", "box", 2.4, False),
    "M_Orange": ("orange", "paintfit", "box", 2.4, False),
    "M_Red": ("red", "paintfit", "box", 2.4, False),
    "M_FitDark": ("fitdark", "paintfit", "box", 2.4, False),
    "M_Interior": ("interior", "paintfit", "box", 2.4, False),
    "M_Bronze": ("bronze", "paintfit", "box", 2.4, False),
}

def gltf_output_group():
    g = bpy.data.node_groups.get("glTF Material Output")
    if g:
        return g
    g = bpy.data.node_groups.new("glTF Material Output", 'ShaderNodeTree')
    g.interface.new_socket("Occlusion", in_out='INPUT', socket_type='NodeSocketFloat')
    g.interface.new_socket("Thickness", in_out='INPUT', socket_type='NodeSocketFloat')
    return g

AO = bpy.data.images.new("lcs2_ao", AO_SIZE, AO_SIZE)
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
        m.blend_method = 'CLIP' if hasattr(m, "blend_method") else None
        try:
            m.surface_render_method = 'DITHERED'
        except Exception:
            pass
    o = img(tex + "_orm", False) or img("paintfit_orm", False)
    oi = nt.nodes.new('ShaderNodeTexImage'); oi.image = o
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
    # AO on UV2 -> glTF occlusion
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

# ------------------------------------------------------------------ UV1: projections in spec (world) space
meshes = [o for o in bpy.data.objects if o.type == 'MESH']

def spec_of(v):   # Blender world -> spec
    return Vector((v.x, v.z, -v.y))

for ob in meshes:
    me = ob.data
    while me.uv_layers:
        me.uv_layers.remove(me.uv_layers[0])
    me.uv_layers.new(name="UVMap")
    bm = bmesh.new(); bm.from_mesh(me); bm.normal_update()
    uvl = bm.loops.layers.uv.active
    mw = ob.matrix_world
    nmat = mw.to_3x3()
    for f in bm.faces:
        mname = me.materials[f.material_index].name if me.materials else "M_Fit"
        tex, ntex, mode, tile, alpha = MATS.get(mname, MATS["M_Fit"])
        n = spec_of(nmat @ f.normal)
        n.normalize()
        cen = spec_of(mw @ f.calc_center_median())
        for l in f.loops:
            p = spec_of(mw @ l.vert.co)
            if mode == "side":
                v = (p.y + 4.5) / 14.0
                if cen.x < 0:
                    u, v = (p.z + 63.7) / 127.4, 0.5 + 0.5 * v
                else:
                    u, v = (63.7 - p.z) / 127.4, 0.5 * v
            elif mode == "flight":
                u, v = (p.x + 15.8) / 31.6, 1.0 - (p.z - 32.0) / 31.7
            elif mode == "glass":
                h = p.x if abs(n.z) >= abs(n.x) else p.z
                u, v = h / 1.5, (p.y - 13.6) / 1.3
            else:
                ax = max(range(3), key=lambda i: abs(n[i]))
                if ax == 0:
                    u, v = p.z / tile, p.y / tile
                elif ax == 1:
                    u, v = p.x / tile, p.z / tile
                else:
                    u, v = p.x / tile, p.y / tile
            l[uvl].uv = (u, v)
    bm.to_mesh(me); bm.free()
    me.uv_layers.new(name="UV2")
    me.uv_layers.active = me.uv_layers["UV2"]

# ------------------------------------------------------------------ UV2: one packed atlas for all meshes
bpy.ops.object.select_all(action='DESELECT')
for ob in meshes:
    ob.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=math.radians(50), island_margin=0.0015, area_weight=0.0, scale_to_bounds=False)
bpy.ops.uv.pack_islands(margin=0.0015, rotate=True)
bpy.ops.object.mode_set(mode='OBJECT')
for ob in meshes:
    ob.data.uv_layers.active = ob.data.uv_layers["UVMap"]
    ob.data.uv_layers["UVMap"].active_render = True

# ------------------------------------------------------------------ AO bake
sc = bpy.context.scene
sc.render.engine = 'CYCLES'
sc.cycles.samples = AO_SAMPLES
try:
    prefs = bpy.context.preferences.addons['cycles'].preferences
    for dt in ('OPTIX', 'CUDA', 'HIP'):
        try:
            prefs.compute_device_type = dt
            prefs.get_devices()
            if any(d.type == dt for d in prefs.devices):
                for d in prefs.devices:
                    d.use = d.type == dt
                sc.cycles.device = 'GPU'
                print("bake device", dt)
                break
        except TypeError:
            pass
except Exception as e:
    print("gpu setup", e)
sc.world = sc.world or bpy.data.worlds.new("World")
sc.render.bake.margin = 6
sc.render.bake.use_selected_to_active = False
bpy.ops.object.select_all(action='DESELECT')
for ob in meshes:
    ob.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
# AO distance: local creases matter, the whole ship should not go black underneath
sc.world.light_settings.distance = 3.0
bpy.ops.object.bake(type='AO', uv_layer="UV2", use_clear=True, margin=6)
# keep AO gentle (lift the floor)
a = np.array(AO.pixels[:], dtype=np.float32).reshape(-1, 4)
a[:, :3] = 0.35 + 0.65 * a[:, :3]
AO.pixels.foreach_set(a.ravel()); AO.update()
AO.filepath_raw = os.path.join(TEX, "lcs2_ao.png"); AO.file_format = 'PNG'; AO.save()
print("AO baked")

# ------------------------------------------------------------------ far LOD: one joined, decimated silhouette mesh
FAR_SRC = ["Hull_Centre", "Super_Bridge", "Super_Hangar", "Mast_Lower", "Plinth", "Radomes", "Mk110_Train", "Mk110_Cupola",
           "Mk110_Base", "NSM_P_Rack", "NSM_S_Rack", "SeaRAM_Train", "SeaRAM_Elev", "SeaRAM_Pedestal", "Mast_Lattice",
           "SeaGiraffe_Rot", "SSMM_Box"]
copies = []
for n in FAR_SRC:
    o = bpy.data.objects.get(n)
    if not o:
        continue
    c = o.copy(); c.data = o.data.copy(); c.parent = None
    c.matrix_world = o.matrix_world.copy()
    bpy.context.scene.collection.objects.link(c)
    copies.append(c)
bpy.ops.object.select_all(action='DESELECT')
for c in copies:
    c.select_set(True)
bpy.context.view_layer.objects.active = copies[0]
bpy.ops.object.join()
far = bpy.context.view_layer.objects.active
far.name = "LCS2_Far"; far.data.name = "LCS2_Far"
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
tris = sum(len(p.vertices) - 2 for p in far.data.polygons)
dec = far.modifiers.new("dec", 'DECIMATE'); dec.ratio = min(1.0, 2600.0 / max(1, tris))
bpy.ops.object.modifier_apply(modifier="dec")
far.parent = bpy.data.objects["LCS2"]
far.matrix_parent_inverse = bpy.data.objects["LCS2"].matrix_world.inverted()
print("far tris", sum(len(p.vertices) - 2 for p in far.data.polygons), "from", tris)

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(os.path.dirname(OUT), "lcs2_final.blend"))
# ------------------------------------------------------------------ export
bpy.ops.object.select_all(action='DESELECT')
bpy.ops.export_scene.gltf(filepath=OUT, export_format='GLTF_SEPARATE', export_texture_dir='textures', export_yup=True, export_apply=True,
                          export_texcoords=True, export_normals=True, export_tangents=True,
                          export_materials='EXPORT', export_image_format='AUTO', use_selection=False,
                          export_extras=True, export_cameras=False, export_lights=False)
print("EXPORTED", OUT)
