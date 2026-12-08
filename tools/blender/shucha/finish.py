# Materials, UVs (projection UV1 + packed UV2), AO bake, far LOD, glTF export for the China Coast Guard Shucha II cutter.
#   blender -b shucha.blend --python finish.py -- <out.gltf> [ao_size] [ao_samples]
# Adapted from tools/blender/ddg51/finish.py; built in spec = Blender coordinates.
import bpy, bmesh, sys, os, math
import numpy as np
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = args[0] if args else os.path.join(HERE, "out", "shucha.gltf")
AO_SIZE = int(args[1]) if len(args) > 1 else 4096
AO_SAMPLES = int(args[2]) if len(args) > 2 else 48
TEX = os.path.join(HERE, "tex")
os.makedirs(os.path.dirname(OUT), exist_ok=True)
YS, YB, ZT, ZB = -49.2, 49.2, 7.6, -5.2
L = YB - YS
sys.path.insert(0, HERE)
from shlib import kx, WELL_Y1, Y_STERN

for o in [o for o in bpy.data.objects if o.type in ('CAMERA', 'LIGHT') or o.get("module_preview")]:
    bpy.data.objects.remove(o)   # mount modules are fitted in game at the Socket_* empties

def tinted(name, rgb, rough, metal=0.0):
    src = bpy.data.images.load(os.path.join(TEX, "paintfit_albedo.png"))
    a = np.array(src.pixels[:], dtype=np.float32).reshape(-1, 4)
    lum = a[:, :3].mean(1, keepdims=True) / 0.5
    a[:, :3] = np.clip(lum * (np.array(rgb, dtype=np.float32) / 255.0), 0, 1)
    img = bpy.data.images.new(name + "_albedo", src.size[0], src.size[1])
    img.pixels.foreach_set(a.ravel()); img.update()
    img.filepath_raw = os.path.join(TEX, name + "_albedo.png"); img.file_format = 'PNG'; img.save()
    bpy.data.images.remove(img); bpy.data.images.remove(src)
    o = bpy.data.images.new(name + "_orm", 64, 64)
    o.colorspace_settings.name = 'Non-Color'
    px = np.zeros((64, 64, 4), np.float32); px[..., 0] = 1; px[..., 1] = rough; px[..., 2] = metal; px[..., 3] = 1
    o.pixels.foreach_set(px.ravel()); o.update()
    o.filepath_raw = os.path.join(TEX, name + "_orm.png"); o.file_format = 'PNG'; o.save()
    bpy.data.images.remove(o)

for nm, rgb, r, m in (("black", (26, 26, 26), 0.8, 0.0), ("metal", (95, 95, 95), 0.4, 0.9), ("white", (210, 214, 214), 0.45, 0.0),
                      ("red", (180, 34, 32), 0.6, 0.0), ("fitdark", (52, 55, 58), 0.6, 0.0), ("interior", (90, 95, 98), 0.8, 0.0),
                      ("bronze", (160, 112, 52), 0.35, 1.0), ("exhaust", (28, 27, 26), 0.75, 0.3),
                      ("rubber", (30, 32, 34), 0.75, 0.0), ("rubbergrey", (150, 155, 158), 0.7, 0.0), ("antifoul", (122, 32, 30), 0.75, 0.0),
                      ("gunblack", (30, 30, 32), 0.6, 0.2), ("yellow", (224, 190, 40), 0.6, 0.0), ("orange", (232, 88, 20), 0.4, 0.0),
                      ("orangedark", (190, 70, 18), 0.45, 0.0), ("light", (250, 244, 225), 0.3, 0.0),
                      ("portal", (14, 15, 16), 0.9, 0.0), ("lampred", (230, 40, 30), 0.3, 0.0), ("lampgreen", (40, 220, 80), 0.3, 0.0),
                      ("wire", (150, 152, 150), 0.5, 0.6), ("chain", (78, 56, 44), 0.7, 0.6), ("boathull", (200, 204, 206), 0.4, 0.0)):
    tinted(nm, rgb, r, m)

# material -> (texture set, normal set, uv mode, tile metres, alpha)
MATS = {
    "M_Hull": ("hull", "hull", "side", None, False),
    "M_Transom": ("transom", "transom", "transom", None, False),
    "M_Super": ("paint", "paint", "box", 7.2, False),
    "M_Soffit": ("soffit", "paint", "box", 7.2, False),
    "M_Shell": ("shell", "paintfit", "box", 2.4, False),
    "M_Fit": ("paintfit", "paintfit", "box", 2.4, False),
    "M_Deck": ("deck", "deck", "box", 4.8, False),
    "M_Foredeck": ("deck", "deck", "box", 4.8, False),
    "M_DeckTop": ("deck", "deck", "box", 4.8, False),
    "M_FlightDeck": ("flightdeck", "flightdeck", "flight", None, False),
    "M_DeckLight": ("decklight", "decklight", "box", 4.8, False),
    "M_Glass": ("glass", "glass", "glass", 1.5, False),
    "M_Radome": ("radome", "radome", "box", 4.0, False),
    "M_LouvreDark": ("louvredark", "louvre", "box", 0.6, False),
    "M_Grating": ("grating", "grating", "box", 0.6, False),
    "M_Exhaust": ("exhaust", "paintfit", "box", 2.4, False),
    "M_Rubber": ("rubber", "paintfit", "box", 2.4, False),
    "M_RubberGrey": ("rubbergrey", "paintfit", "box", 2.4, False),
    "M_BoatHull": ("boathull", "paintfit", "box", 2.4, False),
    "M_Antifoul": ("antifoul", "paintfit", "box", 2.4, False),
    "M_Black": ("gunblack", "paintfit", "box", 2.4, False),
    "M_Metal": ("metal", "paintfit", "box", 2.4, False),
    "M_Red": ("red", "paintfit", "box", 2.4, False),
    "M_FitDark": ("fitdark", "paintfit", "box", 2.4, False),
    "M_Interior": ("interior", "paintfit", "box", 2.4, False),
    "M_Bronze": ("bronze", "paintfit", "box", 2.4, False),
    "M_White": ("white", "paintfit", "box", 2.4, False),
    "M_Yellow": ("yellow", "paintfit", "box", 2.4, False),
    "M_Orange": ("orange", "paintfit", "box", 2.4, False),
    "M_OrangeDark": ("orangedark", "paintfit", "box", 2.4, False),
    "M_Portal": ("portal", "paintfit", "box", 2.4, False),
    "M_LampRed": ("lampred", "paintfit", "box", 2.4, False),
    "M_LampGreen": ("lampgreen", "paintfit", "box", 2.4, False),
    "M_HangarWall": ("hangarwall", "hangarwall", "box", 2.4, False),
    "M_HangarLight": ("light", "paintfit", "box", 2.4, False),
    "M_Light": ("light", "paintfit", "box", 2.4, False),
    "M_FunnelBlack": ("funnelblack", "funnelblack", "box", 3.0, False),
    "M_Shutter": ("shutter", "shutter", "box", 2.4, False),
    "M_Wire": ("wire", "paintfit", "box", 2.4, False),
    "M_Chain": ("chain", "paintfit", "box", 2.4, False),
    "M_Flag": ("flag", None, "flag", None, False),
    "M_Crest": ("crest", None, "decal", None, False),
    "M_LedBoard": ("ledboard", None, "decal", None, False),
    "M_Fascia": ("fascia", None, "decal", None, False),
}

def gltf_output_group():
    g = bpy.data.node_groups.get("glTF Material Output")
    if g:
        return g
    g = bpy.data.node_groups.new("glTF Material Output", 'ShaderNodeTree')
    g.interface.new_socket("Occlusion", in_out='INPUT', socket_type='NodeSocketFloat')
    g.interface.new_socket("Thickness", in_out='INPUT', socket_type='NodeSocketFloat')
    return g

AO = bpy.data.images.new("shucha_ao", AO_SIZE, AO_SIZE)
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
    if mname in ("M_HangarLight", "M_Light", "M_LampRed", "M_LampGreen", "M_LedBoard"):                      # emissive strip lights (glTF emissive)
        nt.links.new(a.outputs['Color'], bs.inputs['Emission Color'])
        bs.inputs['Emission Strength'].default_value = 3.0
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

# ------------------------------------------------------------------ UV1: projections in world space
meshes = [o for o in bpy.data.objects if o.type == 'MESH']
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
        mname = me.materials[f.material_index].name if me.materials and me.materials[f.material_index] else "M_Fit"
        tex, ntex, mode, tile, alpha = MATS.get(mname, MATS["M_Fit"])
        n = (nmat @ f.normal).normalized()
        cen = mw @ f.calc_center_median()
        for l in f.loops:
            p = mw @ l.vert.co
            if mode == "side":
                vz = (p.z - ZB) / (ZT - ZB)
                if cen.x < 0:
                    u, v = (YB - p.y) / L, 0.5 + 0.5 * min(1.0, max(0.0, vz))
                else:
                    u, v = (p.y - YS) / L, 0.5 * min(1.0, max(0.0, vz))
            elif mode == "flight":
                FXW = kx(6.7)
                u, v = (p.x + FXW) / (2 * FXW), (p.y - Y_STERN) / (WELL_Y1 - Y_STERN)
            elif mode == "transom":
                TW = kx(6.6)
                u, v = (TW - p.x) / (2 * TW), (p.z + 1.2) / 5.0
            elif mode == "glass":
                u, v = 0.5, (p.z - cen.z) / 1.2 + 0.5
            elif mode == "decal":
                # per-face 0..1 over the face's own extent; u runs left -> right for a viewer facing the face
                t = Vector((0, 0, 1)).cross(n); t = t.normalized() if t.length > 1e-6 else Vector((1, 0, 0))
                b = n.cross(t)
                ws = [mw @ lv.vert.co for lv in f.loops]
                us = [q.dot(t) for q in ws]; vs = [q.dot(b) for q in ws]
                u = (p.dot(t) - min(us)) / max(1e-6, max(us) - min(us))
                v = (p.dot(b) - min(vs)) / max(1e-6, max(vs) - min(vs))
            elif mode == "flag":
                bb = [mw @ vv.co for vv in me.vertices]
                ymax = max(q.y for q in bb); ymin = min(q.y for q in bb); zmax = max(q.z for q in bb); zmin = min(q.z for q in bb)
                u, v = (ymax - p.y) / max(1e-6, ymax - ymin), (p.z - zmin) / max(1e-6, zmax - zmin)
            elif mode == "plane":
                t = Vector((0, 0, 1)).cross(n); t = t.normalized() if t.length > 1e-6 else Vector((1, 0, 0))
                b = n.cross(t)
                u, v = p.dot(t) / tile, p.dot(b) / tile
            else:
                ax = max(range(3), key=lambda i: abs(n[i]))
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

# ------------------------------------------------------------------ UV2: stable per-part tiles (tools/blender/bakecache.py)
sys.path.insert(0, os.path.join(HERE, ".."))
import bakecache
CACHE = os.path.join(HERE, "out", "ao_cache")
bakecache.layout_uv2(meshes, AO_SIZE, CACHE, full=os.environ.get("AO_FULL") == "1")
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
sc.render.bake.margin = 4
a = bakecache.bake_ao(meshes, AO, CACHE, distance=3.0, margin=4)      # only changed parts and their neighbours
a[:, :3] = 0.35 + 0.65 * a[:, :3]
AO.pixels.foreach_set(a.ravel()); AO.update()
AO.filepath_raw = os.path.join(TEX, "shucha_ao.png"); AO.file_format = 'PNG'; AO.save()
print("AO baked")

# ------------------------------------------------------------------ far LOD: joined, decimated silhouette mesh
FAR_SRC = ["Hull", "Hull_Skeg", "Fwd_House", "Link_Block", "Main_Block", "Deck03", "Fashion_Plates", "Wheelhouse",
           "Wheelhouse_Roof", "Aft_Block", "Deck02_Aft", "Funnel_Casing", "Funnel", "Funnel_Top", "Strip_Casing", "Flight_Deck",
           "Aft_Tower", "Control_Cabin", "Bulwark", "Stern_Portals", "Bridge_Glass", "Lifeboats", "Mast_Platforms",
           "Hull_Appendages", "Hangar_Housing"]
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
far.name = "Shucha_Far"; far.data.name = "Shucha_Far"
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
tris = sum(len(p.vertices) - 2 for p in far.data.polygons)
dec = far.modifiers.new("dec", 'DECIMATE'); dec.ratio = min(1.0, 3500.0 / max(1, tris))
bpy.ops.object.modifier_apply(modifier="dec")
far.parent = bpy.data.objects["Shucha"]
far.matrix_parent_inverse = bpy.data.objects["Shucha"].matrix_world.inverted()
print("far tris", sum(len(p.vertices) - 2 for p in far.data.polygons), "from", tris)

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(os.path.dirname(OUT), "shucha_final.blend"))
bpy.ops.object.select_all(action='DESELECT')
bpy.ops.export_scene.gltf(filepath=OUT, export_format='GLTF_SEPARATE', export_texture_dir='textures', export_yup=True, export_apply=True,
                          export_texcoords=True, export_normals=True, export_tangents=True,
                          export_materials='EXPORT', export_image_format='AUTO', use_selection=False,
                          export_extras=True, export_cameras=False, export_lights=False)
print("EXPORTED", OUT)
