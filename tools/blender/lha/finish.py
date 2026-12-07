# Materials, UVs (projection UV1 + packed UV2), AO bake, far LOD, glTF export for the LHA.
#   blender -b lha.blend --python finish.py -- <out.gltf> [ao_size] [ao_samples]
# Adapted from tools/blender/type054b/finish.py; built in spec = Blender coordinates.
import bpy, bmesh, sys, os, math
import numpy as np
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = args[0] if args else os.path.join(HERE, "out", "lha.gltf")
AO_SIZE = int(args[1]) if len(args) > 1 else 4096
AO_SAMPLES = int(args[2]) if len(args) > 2 else 48
TEX = os.path.join(HERE, "tex")
os.makedirs(os.path.dirname(OUT), exist_ok=True)
sys.path.insert(0, HERE)
from lhalib import ELEV_S_Y, ELEV_P_Y, ELEV_HL, ELEV_X0, ELEV_X1, HANGAR_Z, EMB_Y0, EMB_Y1, EMB_Z0, EMB_Z1
YS, YB, L, ZT, ZB = -128.5, 128.5, 257.0, 20.0, -8.0

for o in [o for o in bpy.data.objects if o.type in ('CAMERA', 'LIGHT')]:
    bpy.data.objects.remove(o)
for o in [o for o in bpy.data.objects if o.get("module_preview")]:   # mount modules are fitted in game at the Socket_* empties
    bpy.data.objects.remove(o, do_unlink=True)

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

for nm, rgb, r, m in (("black", (26, 26, 26), 0.8, 0.0), ("metal", (95, 95, 95), 0.4, 0.9), ("white", (200, 200, 195), 0.5, 0.0),
                      ("red", (175, 40, 35), 0.6, 0.0), ("fitdark", (60, 63, 66), 0.6, 0.0), ("interior", (90, 95, 98), 0.8, 0.0),
                      ("bronze", (150, 115, 60), 0.35, 1.0), ("vls", (92, 99, 110), 0.5, 0.1), ("exhaust", (28, 27, 26), 0.75, 0.3),
                      ("rubber", (30, 30, 32), 0.8, 0.0), ("antifoul", (92, 44, 40), 0.7, 0.0), ("gunblack", (30, 30, 32), 0.4, 0.8), ("yellow", (176, 150, 60), 0.7, 0.0),
                      ("raft", (196, 198, 194), 0.6, 0.0), ("light", (255, 240, 210), 0.5, 0.0)):
    tinted(nm, rgb, r, m)

# material -> (texture set, normal set, uv mode, tile metres, alpha)
MATS = {
    "M_Hull": ("hull", "hull", "side", None, False),
    "M_Transom": ("transom", "transom", "transom", None, False),
    "M_Super": ("paint", "paint", "box", 7.2, False),
    "M_Fit": ("paintfit", "paintfit", "box", 2.4, False),
    "M_Deck": ("deck", "deck", "box", 4.8, False),
    "M_DeckTop": ("deck", "deck", "box", 4.8, False),
    "M_FlightDeck": ("flightdeck", "flightdeck", "flight", None, False),
    "M_LiftDeck": ("liftdeck", "liftdeck", "lift", None, False),
    "M_HangarDeck": ("hangardeck", "hangardeck", "box", 8.0, False),
    "M_HangarWall": ("hangarwall", "hangarwall", "wall", 8.0, False),
    "M_HangarOverhead": ("hangarover", "hangarover", "box", 4.0, False),
    "M_HangarWhite": ("hangarwhite", "hangarwhite", "box", 4.0, False),
    "M_Glass": ("glass", "glass", "glass", 1.5, False),
    "M_Radome": ("radome", "radome", "box", 4.0, False),
    "M_Array": ("array", "array", "plane", 1.6, False),
    "M_Louvre": ("louvre", "louvre", "box", 0.6, False),
    "M_Net": ("net", None, "box", 1.5, True),
    "M_Mesh": ("mesh", None, "plane", 0.8, True),
    "M_Emblem": ("emblem", None, "emblem", 1.0, True),
    "M_Exhaust": ("exhaust", "paintfit", "box", 2.4, False),
    "M_Rubber": ("rubber", "paintfit", "box", 2.4, False),
    "M_Antifoul": ("antifoul", "paintfit", "box", 2.4, False),
    "M_Black": ("gunblack", "paintfit", "box", 2.4, False),
    "M_Metal": ("metal", "paintfit", "box", 2.4, False),
    "M_Red": ("red", "paintfit", "box", 2.4, False),
    "M_White": ("white", "paintfit", "box", 2.4, False),
    "M_FitDark": ("fitdark", "paintfit", "box", 2.4, False),
    "M_Interior": ("interior", "paintfit", "box", 2.4, False),
    "M_Bronze": ("bronze", "paintfit", "box", 2.4, False),
    "M_Yellow": ("yellow", "paintfit", "box", 2.4, False),
    "M_Raft": ("raft", "paintfit", "box", 2.4, False),
    "M_Light": ("light", None, "box", 2.4, False),
}

def gltf_output_group():
    g = bpy.data.node_groups.get("glTF Material Output")
    if g:
        return g
    g = bpy.data.node_groups.new("glTF Material Output", 'ShaderNodeTree')
    g.interface.new_socket("Occlusion", in_out='INPUT', socket_type='NodeSocketFloat')
    g.interface.new_socket("Thickness", in_out='INPUT', socket_type='NodeSocketFloat')
    return g

AO = bpy.data.images.new("lha_ao", AO_SIZE, AO_SIZE)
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
    if mname == "M_Light":
        bs.inputs['Emission Color'].default_value = (1.0, 0.92, 0.78, 1.0)
        bs.inputs['Emission Strength'].default_value = 3.0
    uv2 = nt.nodes.new('ShaderNodeUVMap'); uv2.uv_map = "UV2"
    ao = nt.nodes.new('ShaderNodeTexImage'); ao.image = AO; ao.name = "AO_BAKE"
    nt.links.new(uv2.outputs[0], ao.inputs[0])
    sep2 = nt.nodes.new('ShaderNodeSeparateColor')
    nt.links.new(ao.outputs['Color'], sep2.inputs[0])
    go = nt.nodes.new('ShaderNodeGroup'); go.node_tree = gltf_output_group()
    if mname != "M_Emblem":               # paint on a flat wall: no occlusion of its own (r8: the AO kept the old art)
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
                u, v = (p.x + 18.0) / 36.0, (p.y - YS) / L
            elif mode == "lift":
                yc = ELEV_S_Y if cen.x > 0 else ELEV_P_Y
                u, v = (abs(p.x) - ELEV_X0) / (ELEV_X1 - ELEV_X0), (p.y - yc + ELEV_HL) / (2 * ELEV_HL)
            elif mode == "wall":
                u, v = (p.y if abs(n.x) > abs(n.y) else p.x) / tile, (p.z - HANGAR_Z) / 8.2
            elif mode == "transom":
                u, v = (16.0 - p.x) / 32.0, (p.z + 2.0) / 14.0
            elif mode == "emblem":
                u, v = (EMB_Y1 - p.y) / (EMB_Y1 - EMB_Y0), (p.z - EMB_Z0) / (EMB_Z1 - EMB_Z0)
            elif mode == "glass":
                u, v = 0.5, 0.5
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

# ------------------------------------------------------------------ UV2: one packed atlas for all meshes
bpy.ops.object.select_all(action='DESELECT')
for ob in meshes:
    ob.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=math.radians(50), island_margin=0.001, area_weight=0.0, scale_to_bounds=False)
bpy.ops.uv.pack_islands(margin=0.001, rotate=True)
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
sc.render.bake.margin = 4
bpy.ops.object.select_all(action='DESELECT')
# the emblem decal neither receives nor casts AO: with its alpha in the bake, the art's shape was recorded on the
# wall behind it and on the panel, and stayed after the art changed (Takeru r8: old emblem showing underneath)
DECALS = [o for o in meshes if o.name.startswith("Island_Emblem")]
for ob in DECALS:
    ob.hide_render = True
for ob in meshes:
    if ob not in DECALS:
        ob.select_set(True)
bpy.context.view_layer.objects.active = next(o for o in meshes if o not in DECALS)
sc.world.light_settings.distance = 3.0
bpy.ops.object.bake(type='AO', uv_layer="UV2", use_clear=True, margin=4)
a = np.array(AO.pixels[:], dtype=np.float32).reshape(-1, 4)
a[:, :3] = 0.35 + 0.65 * a[:, :3]
AO.pixels.foreach_set(a.ravel()); AO.update()
AO.filepath_raw = os.path.join(TEX, "lha_ao.png"); AO.file_format = 'PNG'; AO.save()
for ob in DECALS:
    ob.hide_render = False
print("AO baked")

# ------------------------------------------------------------------ far LOD: joined, decimated silhouette mesh
FAR_SRC = ["Hull", "Hull_Bulb", "Soffit", "Stern_Galleries", "FlightDeck", "Island", "Stack_Fwd", "Stack_Aft", "Cones", "Mast_Fwd", "Mast_Aft",
           "Island_Domes", "Hull_Domes", "Sponsons", "SPS48_Rot", "SPS49_Rot", "Bridge_Glass", "LifeRafts"]
copies = []
# the flight deck slab joins after decimation: collapsing it lost the whole deck top, so from RTS height past
# FarDistance the ship looked half gone (Takeru 2026-12-06; measured 307 m2 of up-facing deck left of ~9000)
for n in FAR_SRC:
    if n == "FlightDeck":
        continue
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
far.name = "LHA_Far"; far.data.name = "LHA_Far"
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
tris = sum(len(p.vertices) - 2 for p in far.data.polygons)
dec = far.modifiers.new("dec", 'DECIMATE'); dec.ratio = min(1.0, 6000.0 / max(1, tris))
bpy.ops.object.modifier_apply(modifier="dec")
fdk = bpy.data.objects["FlightDeck"].copy(); fdk.data = bpy.data.objects["FlightDeck"].data.copy(); fdk.parent = None
fdk.matrix_world = bpy.data.objects["FlightDeck"].matrix_world.copy()
bpy.context.scene.collection.objects.link(fdk)
bpy.ops.object.select_all(action='DESELECT')
fdk.select_set(True); bpy.context.view_layer.objects.active = fdk
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
far.select_set(True); bpy.context.view_layer.objects.active = far
bpy.ops.object.join()
far = bpy.context.view_layer.objects.active
up = sum(p.area for p in far.data.polygons if p.normal.z > 0.9 and p.center.z > 19.5)
print("far deck-top area", round(up), "m2")
far.parent = bpy.data.objects["LHA"]
far.matrix_parent_inverse = bpy.data.objects["LHA"].matrix_world.inverted()
print("far tris", sum(len(p.vertices) - 2 for p in far.data.polygons), "from", tris)

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(os.path.dirname(OUT), "lha_final.blend"))
bpy.ops.object.select_all(action='DESELECT')
bpy.ops.export_scene.gltf(filepath=OUT, export_format='GLTF_SEPARATE', export_texture_dir='textures', export_yup=True, export_apply=True,
                          export_texcoords=True, export_normals=True, export_tangents=True,
                          export_materials='EXPORT', export_image_format='AUTO', use_selection=False,
                          export_extras=True, export_cameras=False, export_lights=False)
print("EXPORTED", OUT)
