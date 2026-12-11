# Shared ship kit: materials, UVs (projection UV1 + stable per-part UV2), AO bake with the per-part cache, weathering
# atlas, far LOD and glTF export (docs/workflows/ship-kit.md). Same steps as every ship's finish.py since the DDG-51,
# driven by the ship's shipcfg.py instead of a copied script.
#   blender -b <ship>.blend --python ../shipkit/finish_main.py -- <ship_dir> <out.gltf> [ao_size] [ao_samples]
#
# shipcfg.py names (only NAME, ROOT, BOUNDS and MATS are required):
#   NAME            file stem: <NAME>.gltf, <NAME>_ao.png, <NAME>_grime.png, <NAME>_final.blend
#   ROOT            root empty name; FAR_NAME (default ROOT + "_Far") is the far LOD mesh
#   BOUNDS          (y_stern, y_bow, z_top, z_bottom) for the "side" uv mode
#   MATS            material -> (texture set, normal set, uv mode, tile metres, alpha); see materials.STANDARD_MATS
#   TINTS           plain colours tinted from paintfit_albedo (default materials.STANDARD_TINTS)
#   TINT_BASE       texture set the tints are made from (default "paintfit")
#   EMISSIVE        {material: strength} glTF emissive (default {"M_Light": 3.0})
#   uv(mode, p, cen, n, tile, f, me, mw)  ship-only uv modes; return (u, v) or None for the standard ones
#   far_sources()   list of object names joined into the far LOD; FAR_TRIS (default 10000) decimation target
#   SLOTS           {texture set: library slot} for sets whose name is not in assets/textures/ship/library.json
#   AO_SAMPLES      default AO samples when the caller gives none (default 48); AO_DISTANCE (3.0), AO_FLOOR (0.35)
#   weather         module with paint(meshes, ao_pixels, ao_size, out_png) (default: the ship's weather.py if present)
import bpy, bmesh, sys, os, importlib
import numpy as np
from mathutils import Vector

KIT = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(KIT, ".."))
from shipkit import materials as MT


def run(ship_dir, out, ao_size=4096, ao_samples=None):
    sys.path.insert(0, ship_dir)
    cfg = importlib.import_module("shipcfg")
    g = lambda k, d=None: getattr(cfg, k, d)
    NAME, ROOT = cfg.NAME, cfg.ROOT
    FAR_NAME = g("FAR_NAME", ROOT + "_Far")
    AO_SAMPLES = ao_samples if ao_samples is not None else g("AO_SAMPLES", 48)
    TEX = os.path.join(ship_dir, "tex")
    OUTDIR = os.path.dirname(out)
    os.makedirs(OUTDIR, exist_ok=True)
    YS, YB, ZT, ZB = cfg.BOUNDS
    L = YB - YS
    MATS = dict(cfg.MATS)
    for m in bpy.data.materials:                   # decal plates from geo.decal(): RGBA image from the decal library
        if m.name.startswith("M_Decal_") and m.name not in MATS:
            MATS[m.name] = ("decal_" + m.name[len("M_Decal_"):], None, "decal", None, True)
    R = MT.Resolver(NAME, TEX, OUTDIR, ship_slots=g("SLOTS"))

    for o in [o for o in bpy.data.objects if o.type in ('CAMERA', 'LIGHT') or o.get("module_preview")]:
        bpy.data.objects.remove(o)   # mount modules are fitted in game at the Socket_* empties

    base = g("TINT_BASE", "paintfit")

    def tinted(name, rgb, rough, metal=0.0):
        src = bpy.data.images.load(R.path(base + "_albedo"))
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

    for nm, rgb, r, m in g("TINTS", MT.STANDARD_TINTS):
        tinted(nm, rgb, r, m)

    def gltf_output_group():
        gg = bpy.data.node_groups.get("glTF Material Output")
        if gg:
            return gg
        gg = bpy.data.node_groups.new("glTF Material Output", 'ShaderNodeTree')
        gg.interface.new_socket("Occlusion", in_out='INPUT', socket_type='NodeSocketFloat')
        gg.interface.new_socket("Thickness", in_out='INPUT', socket_type='NodeSocketFloat')
        return gg

    AO = bpy.data.images.new(NAME + "_ao", ao_size, ao_size)
    AO.colorspace_settings.name = 'Non-Color'
    AO.generated_color = (1, 1, 1, 1)

    def img(name, color):
        p = R.path(name)
        if not os.path.exists(p):
            return None
        i = bpy.data.images.load(p, check_existing=True)
        i.colorspace_settings.name = 'sRGB' if color else 'Non-Color'
        return i

    emissive = g("EMISSIVE", {"M_Light": 3.0})

    def build_material(mname, spec):
        tex, ntex, mode, tile, alpha = spec
        m = bpy.data.materials.get(mname) or bpy.data.materials.new(mname)
        m.use_nodes = True
        nt = m.node_tree
        nt.nodes.clear()
        outn = nt.nodes.new('ShaderNodeOutputMaterial')
        bs = nt.nodes.new('ShaderNodeBsdfPrincipled')
        nt.links.new(bs.outputs[0], outn.inputs['Surface'])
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
        o = img(tex + "_orm", False) or img(base + "_orm", False)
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
        if mname in emissive:
            nt.links.new(a.outputs['Color'], bs.inputs['Emission Color'])
            bs.inputs['Emission Strength'].default_value = emissive[mname]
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
    ship_uv = g("uv")
    tile_of = {}
    for mname, spec in MATS.items():
        lt = MT.slot_tile(spec[0], g("SLOTS"))      # a library texture brings its own tile size
        tile_of[mname] = lt if (lt and spec[2] == "box") else spec[3]
    fallback = "M_Fit" if "M_Fit" in MATS else next(iter(MATS))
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
            mname = me.materials[f.material_index].name if me.materials and me.materials[f.material_index] else fallback
            if mname not in MATS:
                mname = fallback
            tex, ntex, mode, _, alpha = MATS[mname]
            tile = tile_of[mname]
            n = (nmat @ f.normal).normalized()
            cen = mw @ f.calc_center_median()
            for l in f.loops:
                p = mw @ l.vert.co
                uv = ship_uv(mode, p, cen, n, tile, f, me, mw) if ship_uv else None
                if uv is not None:
                    u, v = uv
                elif mode == "side":
                    vz = (p.z - ZB) / (ZT - ZB)
                    if cen.x < 0:
                        u, v = (YB - p.y) / L, 0.5 + 0.5 * min(1.0, max(0.0, vz))
                    else:
                        u, v = (p.y - YS) / L, 0.5 * min(1.0, max(0.0, vz))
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
    import bakecache
    CACHE = os.path.join(OUTDIR, "ao_cache")
    bakecache.layout_uv2(meshes, ao_size, CACHE, full=os.environ.get("AO_FULL") == "1")
    for ob in meshes:
        ob.data.uv_layers.active = ob.data.uv_layers["UVMap"]
        ob.data.uv_layers["UVMap"].active_render = True

    # ------------------------------------------------------------------ AO bake (GPU when there is one)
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
    a = bakecache.bake_ao(meshes, AO, CACHE, distance=g("AO_DISTANCE", 3.0), margin=4)
    fl = g("AO_FLOOR", 0.35)
    a[:, :3] = fl + (1 - fl) * a[:, :3]
    AO.pixels.foreach_set(a.ravel()); AO.update()
    AO.filepath_raw = os.path.join(TEX, NAME + "_ao.png"); AO.file_format = 'PNG'; AO.save()
    print("AO baked")

    # ------------------------------------------------------------------ weathering atlas on UV2 (weather.py + ../grime.py)
    weather = g("weather")
    if weather is None and os.path.exists(os.path.join(ship_dir, "weather.py")):
        weather = importlib.import_module("weather")
    if weather is not None:
        os.makedirs(os.path.join(OUTDIR, "textures"), exist_ok=True)
        weather.paint(meshes, a, ao_size, os.path.join(OUTDIR, "textures", NAME + "_grime.png"))

    # ------------------------------------------------------------------ far LOD: joined, decimated silhouette mesh
    copies = []
    for n in cfg.far_sources():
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
    far.name = FAR_NAME; far.data.name = FAR_NAME
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    tris = sum(len(p.vertices) - 2 for p in far.data.polygons)
    dec = far.modifiers.new("dec", 'DECIMATE'); dec.ratio = min(1.0, float(g("FAR_TRIS", 10000)) / max(1, tris))
    bpy.ops.object.modifier_apply(modifier="dec")
    far.parent = bpy.data.objects[ROOT]
    far.matrix_parent_inverse = bpy.data.objects[ROOT].matrix_world.inverted()
    print("far tris", sum(len(p.vertices) - 2 for p in far.data.polygons), "from", tris)

    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUTDIR, NAME + "_final.blend"))
    bpy.ops.object.select_all(action='DESELECT')
    bpy.ops.export_scene.gltf(filepath=out, export_format='GLTF_SEPARATE', export_texture_dir='textures', export_yup=True, export_apply=True,
                              export_texcoords=True, export_normals=True, export_tangents=True,
                              export_materials='EXPORT', export_image_format='AUTO', use_selection=False,
                              export_extras=True, export_cameras=False, export_lights=False)
    if R.used:
        with open(os.path.join(OUTDIR, "slots_used.json"), "w") as f:
            import json
            json.dump(R.used, f, indent=1, sort_keys=True)
    print("EXPORTED", out)


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
    ship_dir = os.path.abspath(args[0])
    out = args[1] if len(args) > 1 else os.path.join(ship_dir, "out", os.path.basename(ship_dir) + ".gltf")
    run(ship_dir, out, int(args[2]) if len(args) > 2 else 4096, int(args[3]) if len(args) > 3 else None)
