"""BGM-109 Tomahawk Block V Cruise Missile (Operational Fleet Gray FS 36375) — 1:1 scale lofted geometry.

Real-world dimensions (exact 1:1 scale, 1 unit = 1 m):
  Length:   5.56 m (cruise configuration, nose at Y = +2.78 m, nozzle at Y = -2.78 m)
  Diameter: 0.518 m (radius 0.259 m)
  Wingspan: 2.67 m (mid-body deployable Wing_L / Wing_R compatible with Missile.cs!)

Visual features (operational US Navy fleet livery):
  - Matte FS 36375 Ghost/Haze Gray cylindrical airframe with smooth ogive nose
  - Yellow HE warhead band + brown rocket/turbofan section band + dark charcoal stencil bands
  - Deployable mid-body swept wings (Wing_L, Wing_R)
  - Ventral F107-WR-402 turbofan flush air intake scoop + dark jet exhaust nozzle
  - Cruciform rear tail fins

Coordinate convention: Blender +Y nose forward, +Z up -> glTF export (export_yup=True) gives Godot -Z forward, +Y up.
"""
import math
import os
import bpy
import bmesh
from mathutils import Vector, Matrix

ROOT = r"D:\Naval Wargame"
OUT_DIR = os.path.join(ROOT, "assets", "weapons", "tomahawk")
ARTIFACT_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\b948ef4d-380a-4f3b-aa6d-251d56f230ac"
os.makedirs(OUT_DIR, exist_ok=True)


def make_mat(name, rgba, rough=0.42, metal=0.18):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = rgba
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    return mat


def set_smooth(obj):
    for p in obj.data.polygons:
        p.use_smooth = True


def link_obj(obj, parent=None):
    bpy.context.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


def build_tomahawk():
    bpy.ops.wm.read_factory_settings(use_empty=True)

    # Operational Fleet Gray FS 36375 + HE yellow band + rocket brown band + dark intake/nozzle
    mat_gray = make_mat("TLAM_FleetGray", (0.48, 0.51, 0.54, 1.0), rough=0.44, metal=0.14)
    mat_dkgray = make_mat("TLAM_DarkGray", (0.20, 0.22, 0.25, 1.0), rough=0.40, metal=0.35)
    mat_yellow = make_mat("TLAM_HE_Yellow", (0.86, 0.72, 0.08, 1.0), rough=0.34, metal=0.08)
    mat_brown = make_mat("TLAM_MotorBrown", (0.42, 0.24, 0.10, 1.0), rough=0.38, metal=0.10)
    mat_nozzle = make_mat("TLAM_Nozzle", (0.09, 0.095, 0.105, 1.0), rough=0.30, metal=0.82)

    root = bpy.data.objects.new("Tomahawk_Root", None)
    link_obj(root)

    # 0=gray, 1=dkgray, 2=yellow, 3=brown, 4=nozzle
    R = 0.259
    stations = [
        (-2.78, 0.145, 4),
        (-2.62, 0.195, 4),
        (-2.45, 0.228, 0),
        (-2.05, R,     0),
        (-1.62, R,     3),
        (-1.54, R,     0),
        ( 0.88, R,     0),
        ( 0.96, R,     1),
        ( 1.05, R,     0),
        ( 1.52, R,     2),
        ( 1.60, R,     0),
        ( 1.98, R,     0),
        ( 2.22, R * 0.94, 0),
        ( 2.45, R * 0.78, 0),
        ( 2.64, R * 0.52, 0),
        ( 2.75, R * 0.24, 0),
        ( 2.79, 0.012,    1),
    ]
    n_seg = 32
    bm = bmesh.new()
    rings = []
    for y, r, _ in stations:
        rings.append([bm.verts.new((r * math.cos(2 * math.pi * i / n_seg), y, r * math.sin(2 * math.pi * i / n_seg))) for i in range(n_seg)])

    for ri in range(len(rings) - 1):
        m_idx = stations[ri][2] if stations[ri + 1][2] == stations[ri][2] else stations[ri + 1][2]
        for i in range(n_seg):
            ni = (i + 1) % n_seg
            f = bm.faces.new((rings[ri][i], rings[ri][ni], rings[ri + 1][ni], rings[ri + 1][i]))
            f.material_index = m_idx

    nv = bm.verts.new((0.0, 2.80, 0.0))
    for i in range(n_seg):
        f = bm.faces.new((rings[-1][i], rings[-1][(i + 1) % n_seg], nv))
        f.material_index = 1
    tv = bm.verts.new((0.0, -2.74, 0.0))
    for i in range(n_seg):
        f = bm.faces.new((rings[0][(i + 1) % n_seg], rings[0][i], tv))
        f.material_index = 4

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    m_body = bpy.data.meshes.new("TLAM_Body_Mesh")
    bm.to_mesh(m_body)
    bm.free()
    for m in (mat_gray, mat_dkgray, mat_yellow, mat_brown, mat_nozzle):
        m_body.materials.append(m)
    o_body = bpy.data.objects.new("TLAM_Body", m_body)
    set_smooth(o_body)
    link_obj(o_body, root)

    # Ventral turbofan air intake scoop (y = -1.15..-2.15, z = -0.31)
    bm_in = bmesh.new()
    res = bmesh.ops.create_cube(bm_in, size=1.0)
    for v in res["verts"]:
        px = v.co.x * 0.24 * (0.72 if v.co.y < 0 else 1.0)
        py = -1.65 + v.co.y * 0.92
        pz = -0.27 + v.co.z * 0.16 * (0.55 if v.co.y < 0 else 1.0)
        v.co = Vector((px, py, pz))
    bmesh.ops.bevel(bm_in, geom=list(bm_in.edges), offset=0.025, segments=2, affect="EDGES")
    m_in = bpy.data.meshes.new("TLAM_Intake_Mesh")
    bm_in.to_mesh(m_in)
    bm_in.free()
    m_in.materials.append(mat_gray)
    m_in.materials.append(mat_nozzle)
    for p in m_in.polygons:
        if p.normal.y > 0.7:
            p.material_index = 1
    o_in = bpy.data.objects.new("TLAM_Intake", m_in)
    set_smooth(o_in)
    link_obj(o_in, root)

    # Deployable mid-body wings (Wing_L, Wing_R — span 2.67 m total, root at y = -0.15)
    def make_wing(name, side):
        bm_w = bmesh.new()
        res_w = bmesh.ops.create_cube(bm_w, size=1.0)
        for v in res_w["verts"]:
            u = v.co.x + 0.5  # 0 at root, 1 at tip
            px = side * (u * 1.12)
            chord = 0.34 * (1.0 - 0.30 * u)
            py = -0.16 * u + v.co.y * chord
            pz = v.co.z * (0.036 * (1.0 - 0.45 * u))
            v.co = Vector((px, py, pz))
        bmesh.ops.bevel(bm_w, geom=list(bm_w.edges), offset=0.008, segments=2, affect="EDGES")
        mw = bpy.data.meshes.new(name + "_Mesh")
        bm_w.to_mesh(mw)
        bm_w.free()
        mw.materials.append(mat_dkgray)
        ow = bpy.data.objects.new(name, mw)
        ow.location = (side * 0.22, -0.10, -0.02)
        set_smooth(ow)
        return link_obj(ow, root)

    make_wing("Wing_L", -1.0)
    make_wing("Wing_R",  1.0)

    # Cruciform rear tail fins (4 swept stabilizer fins)
    bm_f = bmesh.new()
    for k in range(4):
        ang = k * math.pi * 0.5
        rot = Matrix.Rotation(ang, 4, "Y")
        res_f = bmesh.ops.create_cube(bm_f, size=1.0)
        for v in res_f["verts"]:
            u = v.co.x + 0.5
            px = 0.18 + u * 0.42
            chord = 0.38 * (1.0 - 0.45 * u)
            py = -2.42 - 0.14 * u + v.co.y * chord
            pz = v.co.z * 0.024
            v.co = rot @ Vector((px, py, pz))
    m_f = bpy.data.meshes.new("TLAM_TailFins_Mesh")
    bm_f.to_mesh(m_f)
    bm_f.free()
    m_f.materials.append(mat_dkgray)
    o_f = bpy.data.objects.new("TLAM_TailFins", m_f)
    set_smooth(o_f)
    link_obj(o_f, root)

    # Render preview
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 640
    world = bpy.data.worlds.new("W")
    scene.world = world
    world.use_nodes = True
    world.node_tree.nodes.get("Background").inputs["Color"].default_value = (0.34, 0.48, 0.66, 1.0)
    ld = bpy.data.lights.new("Sun", "SUN")
    ld.energy = 3.5
    lo = bpy.data.objects.new("Sun", ld)
    lo.rotation_euler = (math.radians(48), math.radians(15), math.radians(-35))
    bpy.context.collection.objects.link(lo)

    cd = bpy.data.cameras.new("Cam")
    cd.lens = 50.0
    co = bpy.data.objects.new("Cam", cd)
    co.location = (4.6, 3.2, 1.4)
    co.rotation_euler = (Vector((0, -0.2, 0)) - co.location).to_track_quat("-Z", "Y").to_euler()
    bpy.context.collection.objects.link(co)
    scene.camera = co
    scene.render.filepath = os.path.join(ARTIFACT_DIR, "tomahawk_preview.png")
    bpy.ops.render.render(write_still=True)

    # Export glTF
    bpy.ops.object.select_all(action="DESELECT")
    for obj in bpy.data.objects:
        if obj.type in ("MESH", "EMPTY"):
            obj.select_set(True)
    out_gltf = os.path.join(OUT_DIR, "tomahawk.gltf")
    bpy.ops.export_scene.gltf(
        filepath=out_gltf,
        export_format="GLTF_SEPARATE",
        export_yup=True,
        use_selection=True,
        export_materials="EXPORT",
    )
    print(f"Exported BGM-109 Tomahawk Block V to {out_gltf}")


if __name__ == "__main__":
    build_tomahawk()
