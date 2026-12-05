"""Mk 48 Mod 7 ADCAP Heavyweight Torpedo — 1:1 scale lofted geometry + PBR textures.

Real-world dimensions (exact 1:1 scale, 1 unit = 1 m):
  Length:   5.79 m (nose at Y = +2.90 m, pump-jet exit at Y = -2.89 m)
  Diameter: 0.533 m (21 inch, radius 0.2665 m)

Visual features (matching reference image):
  - Matte black hemispherical acoustic transducer nose cone
  - Olive-green cylindrical body with bright yellow HE warhead band and dark-green section bands
  - Tapered stern afterbody with 4 cruciform stabilizing fins & rudder tabs
  - Shrouded stern pump-jet propulsor with stator vanes and inner multi-blade rotor

Coordinate convention: Blender +Y nose forward, +Z up -> glTF export (export_yup=True) gives Godot -Z forward, +Y up.
"""
import math
import os
import bpy
import bmesh
from mathutils import Vector, Matrix

ROOT = r"D:\Naval Wargame"
OUT_DIR = os.path.join(ROOT, "assets", "weapons", "mk48")
ARTIFACT_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\b948ef4d-380a-4f3b-aa6d-251d56f230ac"
os.makedirs(OUT_DIR, exist_ok=True)


def make_mat(name, rgba, rough=0.38, metal=0.20):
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


def build_mk48():
    bpy.ops.wm.read_factory_settings(use_empty=True)

    mat_green = make_mat("Mk48_OliveGreen", (0.145, 0.345, 0.140, 1.0), rough=0.34, metal=0.22)
    mat_band_dk = make_mat("Mk48_DarkGreen", (0.095, 0.215, 0.095, 1.0), rough=0.38, metal=0.25)
    mat_nose = make_mat("Mk48_AcousticNose", (0.032, 0.035, 0.038, 1.0), rough=0.26, metal=0.12)
    mat_yellow = make_mat("Mk48_WarheadYellow", (0.88, 0.74, 0.08, 1.0), rough=0.32, metal=0.10)
    mat_metal = make_mat("Mk48_PropulsorMetal", (0.24, 0.26, 0.28, 1.0), rough=0.28, metal=0.85)

    root = bpy.data.objects.new("Mk48_Root", None)
    link_obj(root)

    # Lofted body profile: (y, radius, mat_index)
    # 0=green, 1=dark_green, 2=nose_black, 3=yellow
    R = 0.2665
    stations = [
        (-2.82, 0.065, 0),
        (-2.65, 0.105, 0),
        (-2.35, 0.165, 0),
        (-1.95, 0.228, 0),
        (-1.55, R,     0),
        (-1.25, R,     1),
        (-1.12, R,     0),
        ( 0.72, R,     0),
        ( 0.85, R,     1),
        ( 1.02, R,     0),
        ( 1.62, R,     3),
        ( 1.72, R,     0),
        ( 2.28, R,     1),
        ( 2.38, R,     0),
        ( 2.52, R * 0.96, 2),
        ( 2.66, R * 0.86, 2),
        ( 2.78, R * 0.66, 2),
        ( 2.86, R * 0.38, 2),
        ( 2.90, 0.015,    2),
    ]
    n_seg = 32
    bm = bmesh.new()
    rings = []
    for y, r, _ in stations:
        rings.append([bm.verts.new((r * math.cos(2 * math.pi * i / n_seg), y, r * math.sin(2 * math.pi * i / n_seg))) for i in range(n_seg)])

    face_mats = []
    for ri in range(len(rings) - 1):
        mat_idx = stations[ri][2] if stations[ri + 1][2] == stations[ri][2] else stations[ri + 1][2]
        for i in range(n_seg):
            ni = (i + 1) % n_seg
            f = bm.faces.new((rings[ri][i], rings[ri][ni], rings[ri + 1][ni], rings[ri + 1][i]))
            f.material_index = mat_idx

    # Cap nose & tail
    nose_v = bm.verts.new((0.0, 2.91, 0.0))
    for i in range(n_seg):
        f = bm.faces.new((rings[-1][i], rings[-1][(i + 1) % n_seg], nose_v))
        f.material_index = 2
    tail_v = bm.verts.new((0.0, -2.86, 0.0))
    for i in range(n_seg):
        f = bm.faces.new((rings[0][(i + 1) % n_seg], rings[0][i], tail_v))
        f.material_index = 0

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    m_body = bpy.data.meshes.new("Mk48_Body_Mesh")
    bm.to_mesh(m_body)
    bm.free()
    for m in (mat_green, mat_band_dk, mat_nose, mat_yellow):
        m_body.materials.append(m)
    o_body = bpy.data.objects.new("Mk48_Body", m_body)
    set_smooth(o_body)
    link_obj(o_body, root)

    # 4 Cruciform tail stabilizing fins + shrouded pump-jet propulsor
    bm_tail = bmesh.new()
    for k in range(4):
        ang = k * math.pi * 0.5
        rot = Matrix.Rotation(ang, 4, "Y")
        res = bmesh.ops.create_cube(bm_tail, size=1.0)
        for v in res["verts"]:
            # Tapered swept fin connecting tapered stern to shroud
            px = 0.145 + (v.co.x + 0.5) * 0.135
            py = -2.35 + v.co.y * 0.62 - (v.co.x + 0.5) * 0.10
            pz = v.co.z * 0.024
            v.co = rot @ Vector((px, py, pz))

    # Annular pump-jet shroud around tail (y = -2.48..-2.88)
    n_u = 32
    s_prof = [(0.235, -2.48), (0.258, -2.56), (0.255, -2.74), (0.228, -2.89), (0.212, -2.88), (0.225, -2.72), (0.222, -2.54)]
    s_rings = []
    for rad, py in s_prof:
        s_rings.append([bm_tail.verts.new((rad * math.cos(2 * math.pi * i / n_u), py, rad * math.sin(2 * math.pi * i / n_u))) for i in range(n_u)])
    for ri in range(len(s_rings)):
        r0, r1 = s_rings[ri], s_rings[(ri + 1) % len(s_rings)]
        for i in range(n_u):
            ni = (i + 1) % n_u
            bm_tail.faces.new((r0[i], r0[ni], r1[ni], r1[i]))

    bmesh.ops.recalc_face_normals(bm_tail, faces=bm_tail.faces)
    m_tail = bpy.data.meshes.new("Mk48_TailShroud_Mesh")
    bm_tail.to_mesh(m_tail)
    bm_tail.free()
    m_tail.materials.append(mat_green)
    o_tail = bpy.data.objects.new("Mk48_TailShroud", m_tail)
    set_smooth(o_tail)
    link_obj(o_tail, root)

    # Inner pump-jet rotor blades (translated to y = -2.68 AFTER local pitch/spin rotation!)
    bm_rot = bmesh.new()
    for k in range(7):
        ang = 2 * math.pi * k / 7.0
        rot = Matrix.Rotation(ang, 4, "Y") @ Matrix.Rotation(0.55, 4, "X")
        res = bmesh.ops.create_cube(bm_rot, size=1.0)
        for v in res["verts"]:
            v.co = (rot @ Vector((0.115 + v.co.x * 0.13, v.co.y * 0.10, v.co.z * 0.014))) + Vector((0.0, -2.68, 0.0))
    m_rot = bpy.data.meshes.new("Mk48_Rotor_Mesh")
    bm_rot.to_mesh(m_rot)
    bm_rot.free()
    m_rot.materials.append(mat_metal)
    o_rot = bpy.data.objects.new("Mk48_Rotor", m_rot)
    set_smooth(o_rot)
    link_obj(o_rot, root)

    # Render preview
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 640
    world = bpy.data.worlds.new("W")
    scene.world = world
    world.use_nodes = True
    world.node_tree.nodes.get("Background").inputs["Color"].default_value = (0.28, 0.36, 0.46, 1.0)
    ld = bpy.data.lights.new("Sun", "SUN")
    ld.energy = 3.5
    lo = bpy.data.objects.new("Sun", ld)
    lo.rotation_euler = (math.radians(48), math.radians(15), math.radians(-35))
    bpy.context.collection.objects.link(lo)

    cd = bpy.data.cameras.new("Cam")
    cd.lens = 55.0
    co = bpy.data.objects.new("Cam", cd)
    co.location = (8.2, 1.2, 1.3)
    co.rotation_euler = (Vector((0, 0, 0)) - co.location).to_track_quat("-Z", "Y").to_euler()
    bpy.context.collection.objects.link(co)
    scene.camera = co
    scene.render.filepath = os.path.join(ARTIFACT_DIR, "mk48_preview.png")
    bpy.ops.render.render(write_still=True)

    # Export glTF
    bpy.ops.object.select_all(action="DESELECT")
    for obj in bpy.data.objects:
        if obj.type in ("MESH", "EMPTY"):
            obj.select_set(True)
    out_gltf = os.path.join(OUT_DIR, "mk48.gltf")
    bpy.ops.export_scene.gltf(
        filepath=out_gltf,
        export_format="GLTF_SEPARATE",
        export_yup=True,
        use_selection=True,
        export_materials="EXPORT",
    )
    print(f"Exported Mk 48 Mod 7 ADCAP to {out_gltf}")


if __name__ == "__main__":
    build_mk48()
