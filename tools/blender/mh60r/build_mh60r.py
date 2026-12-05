"""
Procedural Blender generator for:
  1. AGM-114R Hellfire missile       -> assets/weapons/hellfire/hellfire.gltf
  2. Mk 54 Lightweight Torpedo       -> assets/weapons/mk54/mk54.gltf
  3. Sikorsky MH-60R Seahawk         -> assets/aircraft/mh60r/mh60r.gltf
     - Articulated MainRotor + Blade_1..4 (folding), TailFold + TailRotor, FlirTurret
     - Hardpoint empties: Pylon_L1, Pylon_L2, Pylon_R1, Pylon_R2, DoorGun_Mount
     - Wheels resting flush at Z=0 (Godot Y=0) for LCS-2 and DDG-51 flight decks.

Run:
  D:/Blender/blender.exe --background --python D:/Naval Wargame/tools/blender/mh60r/build_mh60r.py
"""
import math
import os
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

ROOT_DIR = r"D:\Naval Wargame"
MH60_DIR = os.path.join(ROOT_DIR, "assets", "aircraft", "mh60r")
HELLFIRE_DIR = os.path.join(ROOT_DIR, "assets", "weapons", "hellfire")
MK54_DIR = os.path.join(ROOT_DIR, "assets", "weapons", "mk54")
ARTIFACT_DIR = r"C:\Users\kaget\.gemini\antigravity\brain\b948ef4d-380a-4f3b-aa6d-251d56f230ac"

for d in (MH60_DIR, os.path.join(MH60_DIR, "textures"), HELLFIRE_DIR, MK54_DIR):
    os.makedirs(d, exist_ok=True)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_mat(name, color, roughness=0.55, metallic=0.1, emission=None):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    if emission:
        bsdf.inputs["Emission Color"].default_value = (*emission, 1.0)
        bsdf.inputs["Emission Strength"].default_value = 0.6
    return mat


def add_obj(name, bm, mat, parent=None, loc=(0, 0, 0), rot=(0, 0, 0)):
    mesh = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    for p in mesh.polygons:
        p.use_smooth = True
    obj = bpy.data.objects.new(name, mesh)
    obj.data.materials.append(mat)
    bpy.context.collection.objects.link(obj)
    obj.location = loc
    obj.rotation_euler = rot
    if parent:
        obj.parent = parent
    return obj


def add_empty(name, parent, loc=(0, 0, 0), rot=(0, 0, 0)):
    e = bpy.data.objects.new(name, None)
    e.empty_display_size = 0.35
    bpy.context.collection.objects.link(e)
    e.location = loc
    e.rotation_euler = rot
    e.parent = parent
    return e


def make_cylinder_along_y(bm, y0, y1, r0, r1, seg=16, center_x=0.0, center_z=0.0, cap=True):
    """Creates a tapered cylinder/frustum along Blender +Y (Godot -Z forward)."""
    ring0 = []
    ring1 = []
    for i in range(seg):
        a = 2.0 * math.pi * i / seg
        ca, sa = math.cos(a), math.sin(a)
        ring0.append(bm.verts.new((center_x + ca * r0, y0, center_z + sa * r0)))
        ring1.append(bm.verts.new((center_x + ca * r1, y1, center_z + sa * r1)))
    for i in range(seg):
        j = (i + 1) % seg
        bm.faces.new((ring0[i], ring0[j], ring1[j], ring1[i]))
    if cap:
        if r0 > 1e-4:
            bm.faces.new(list(reversed(ring0)))
        if r1 > 1e-4:
            bm.faces.new(ring1)


def make_box(bm, center, size, rot_euler=(0, 0, 0)):
    mat = Matrix.Translation(center) @ Euler(rot_euler).to_matrix().to_4x4() @ Matrix.Diagonal((*size, 1.0))
    bmesh.ops.create_cube(bm, size=1.0, matrix=mat)


def export_gltf(filepath):
    bpy.ops.export_scene.gltf(
        filepath=filepath,
        export_format="GLTF_SEPARATE",
        export_yup=True,
        export_apply=False,
        export_materials="EXPORT",
    )


# ===================================================================== 1. AGM-114R HELLFIRE
def build_hellfire():
    clear_scene()
    root = bpy.data.objects.new("Hellfire", None)
    bpy.context.collection.objects.link(root)

    m_body = make_mat("M_HF_Body", (0.12, 0.13, 0.14), roughness=0.45, metallic=0.25)
    m_dome = make_mat("M_HF_Seeker", (0.04, 0.05, 0.07), roughness=0.12, metallic=0.15)
    m_yellow = make_mat("M_HF_Yellow", (0.85, 0.68, 0.12), roughness=0.4, metallic=0.1)
    m_brown = make_mat("M_HF_Brown", (0.38, 0.22, 0.10), roughness=0.5, metallic=0.1)
    m_fin = make_mat("M_HF_Fin", (0.16, 0.17, 0.18), roughness=0.4, metallic=0.35)

    # Length 1.63 m along +Y (nose at +0.815, tail at -0.815), radius 0.089 m
    bm = bmesh.new()
    make_cylinder_along_y(bm, -0.815, 0.66, 0.089, 0.089, seg=18)
    make_cylinder_along_y(bm, 0.66, 0.74, 0.089, 0.068, seg=18)
    add_obj("HF_Body", bm, m_body, root)

    # Laser seeker glass dome
    bm = bmesh.new()
    make_cylinder_along_y(bm, 0.74, 0.79, 0.068, 0.036, seg=18)
    make_cylinder_along_y(bm, 0.79, 0.815, 0.036, 0.004, seg=18)
    add_obj("HF_Seeker", bm, m_dome, root)

    # HE yellow band & rocket motor brown band
    bm = bmesh.new()
    make_cylinder_along_y(bm, 0.38, 0.44, 0.091, 0.091, seg=18, cap=False)
    add_obj("HF_BandY", bm, m_yellow, root)

    bm = bmesh.new()
    make_cylinder_along_y(bm, -0.18, -0.12, 0.091, 0.091, seg=18, cap=False)
    add_obj("HF_BandB", bm, m_brown, root)

    # 4 long cruciform rear wings + 4 small forward strakes
    bm = bmesh.new()
    for k in range(4):
        ang = math.radians(45 + k * 90)
        ca, sa = math.cos(ang), math.sin(ang)
        # Rear main fin
        make_box(bm, (ca * 0.14, -0.44, sa * 0.14), (0.16, 0.68, 0.012), (0, -ang, 0))
        # Forward strake
        make_box(bm, (ca * 0.105, 0.50, sa * 0.105), (0.06, 0.22, 0.010), (0, -ang, 0))
    add_obj("HF_Fins", bm, m_fin, root)

    export_gltf(os.path.join(HELLFIRE_DIR, "hellfire.gltf"))
    print("Exported hellfire.gltf")


# ===================================================================== 2. MK 54 LIGHTWEIGHT TORPEDO
def build_mk54():
    clear_scene()
    root = bpy.data.objects.new("Mk54", None)
    bpy.context.collection.objects.link(root)

    m_body = make_mat("M_Torp_Body", (0.18, 0.22, 0.20), roughness=0.45, metallic=0.25)
    m_nose = make_mat("M_Torp_Nose", (0.82, 0.36, 0.08), roughness=0.35, metallic=0.1)
    m_shroud = make_mat("M_Torp_Shroud", (0.25, 0.26, 0.27), roughness=0.4, metallic=0.45)

    # Length 2.72 m along +Y (+1.36 nose to -1.36 tail), radius 0.162 m
    bm = bmesh.new()
    make_cylinder_along_y(bm, -0.95, 1.10, 0.162, 0.162, seg=20)
    make_cylinder_along_y(bm, -1.28, -0.95, 0.085, 0.162, seg=20)
    add_obj("Mk54_Body", bm, m_body, root)

    bm = bmesh.new()
    make_cylinder_along_y(bm, 1.10, 1.28, 0.162, 0.125, seg=20)
    make_cylinder_along_y(bm, 1.28, 1.36, 0.125, 0.04, seg=20)
    add_obj("Mk54_Nose", bm, m_nose, root)

    bm = bmesh.new()
    make_cylinder_along_y(bm, -1.36, -1.16, 0.155, 0.155, seg=20, cap=False)
    for k in range(4):
        ang = math.radians(k * 90)
        ca, sa = math.cos(ang), math.sin(ang)
        make_box(bm, (ca * 0.12, -1.24, sa * 0.12), (0.14, 0.22, 0.016), (0, -ang, 0))
    add_obj("Mk54_Tail", bm, m_shroud, root)

    export_gltf(os.path.join(MK54_DIR, "mk54.gltf"))
    print("Exported mk54.gltf")


# ===================================================================== 3. SIKORSKY MH-60R SEAHAWK
def build_mh60r():
    clear_scene()
    root = bpy.data.objects.new("MH60R", None)
    bpy.context.collection.objects.link(root)

    # US Navy low-visibility tactical grey palette (FS 36320 / FS 36375)
    m_grey_top = make_mat("M_MH60_Top", (0.38, 0.42, 0.45), roughness=0.52, metallic=0.14)
    m_grey_low = make_mat("M_MH60_Low", (0.48, 0.51, 0.54), roughness=0.55, metallic=0.10)
    m_dark = make_mat("M_MH60_Dark", (0.14, 0.15, 0.16), roughness=0.45, metallic=0.35)
    m_blade = make_mat("M_MH60_Blade", (0.16, 0.17, 0.18), roughness=0.42, metallic=0.22)
    m_tip = make_mat("M_MH60_Tip", (0.85, 0.72, 0.14), roughness=0.38, metallic=0.05)
    m_glass = make_mat("M_MH60_Glass", (0.04, 0.08, 0.11), roughness=0.08, metallic=0.15)
    m_rubber = make_mat("M_MH60_Tire", (0.07, 0.07, 0.08), roughness=0.85, metallic=0.02)
    m_metal = make_mat("M_MH60_Metal", (0.58, 0.60, 0.62), roughness=0.28, metallic=0.78)
    m_radome = make_mat("M_MH60_Radome", (0.28, 0.31, 0.34), roughness=0.48, metallic=0.08)
    m_nav_r = make_mat("M_Nav_Red", (0.9, 0.1, 0.1), roughness=0.2, emission=(1.0, 0.15, 0.1))
    m_nav_g = make_mat("M_Nav_Green", (0.1, 0.9, 0.2), roughness=0.2, emission=(0.15, 1.0, 0.25))

    # Coordinate system in Blender: +Y = nose (forward -> Godot -Z), +X = starboard, +Z = up (wheels touch Z=0)
    # Main rotor hub at (0, 0.35, 3.88), fuselage nose at Y=+5.85, tail fold hinge at Y=-6.65, tail rotor at Y=-9.15

    # ---- Lofted main fuselage (nose to tail-boom transition)
    def loft_sections(name, sections, mat, parent):
        bm = bmesh.new()
        rings = []
        seg = 16
        for y, w, h_top, h_bot, z_mid in sections:
            ring = []
            for i in range(seg):
                a = 2.0 * math.pi * i / seg
                ca, sa = math.cos(a), math.sin(a)
                # Slightly boxy-rounded Blackhawk/Seahawk fuselage cross-section
                x = math.copysign(abs(ca) ** 0.78, ca) * w
                h = h_top if sa >= 0 else h_bot
                z = z_mid + math.copysign(abs(sa) ** 0.78, sa) * h
                ring.append(bm.verts.new((x, y, z)))
            rings.append(ring)
        for r in range(len(rings) - 1):
            for i in range(seg):
                j = (i + 1) % seg
                bm.faces.new((rings[r][i], rings[r][j], rings[r + 1][j], rings[r + 1][i]))
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])
        return add_obj(name, bm, mat, parent)

    fuselage_sections = [
        (-6.65, 0.34, 0.42, 0.36, 1.88),   # tail fold joint
        (-4.50, 0.48, 0.56, 0.46, 1.82),   # mid tail boom
        (-2.60, 0.76, 0.78, 0.62, 1.72),   # aft cabin taper
        (-1.45, 1.12, 0.98, 0.86, 1.66),   # rear cabin
        ( 0.80, 1.18, 1.02, 0.88, 1.66),   # main cabin (max width 2.36 m)
        ( 2.40, 1.14, 0.96, 0.86, 1.64),   # cockpit rear
        ( 3.65, 1.02, 0.72, 0.78, 1.54),   # cockpit mid
        ( 4.85, 0.78, 0.46, 0.56, 1.40),   # nose avionics bay
        ( 5.65, 0.42, 0.28, 0.32, 1.32),   # nose cone
        ( 5.88, 0.14, 0.12, 0.14, 1.30),   # nose tip
    ]
    loft_sections("Fuselage", fuselage_sections, m_grey_top, root)

    # ---- Upper transmission deck & twin T700-GE-401C engine nacelles + HIRSS exhausts
    bm = bmesh.new()
    make_box(bm, (0.0, 0.35, 2.86), (1.35, 3.10, 0.62))
    # Forward doghouse fairing
    make_box(bm, (0.0, 2.15, 2.74), (1.05, 0.90, 0.46), (math.radians(-22), 0, 0))
    # Aft oil-cooler fairing
    make_box(bm, (0.0, -1.65, 2.72), (0.85, 1.25, 0.42), (math.radians(16), 0, 0))
    # Twin engine pods
    for s in (-1, 1):
        make_cylinder_along_y(bm, -1.45, 1.75, 0.34, 0.36, seg=14, center_x=s * 0.72, center_z=2.76)
        make_cylinder_along_y(bm, 1.75, 2.15, 0.36, 0.24, seg=14, center_x=s * 0.72, center_z=2.76)
    add_obj("Engine_Nacelles", bm, m_grey_top, root)

    # HIRSS IR-suppressor exhaust ducts & engine intake rings
    bm = bmesh.new()
    for s in (-1, 1):
        make_box(bm, (s * 0.96, -1.30, 2.78), (0.34, 0.92, 0.36), (0, 0, s * math.radians(-14)))
        make_cylinder_along_y(bm, 2.08, 2.22, 0.25, 0.23, seg=14, center_x=s * 0.72, center_z=2.76)
    add_obj("Engine_Exhausts", bm, m_dark, root)

    # ---- Cockpit wrap-around glass canopy + side cabin windows + open starboard door frame
    bm = bmesh.new()
    # Main windshield panes (tucked flush into upper cockpit brow)
    for s in (-1, 1):
        make_box(bm, (s * 0.42, 3.68, 2.02), (0.72, 1.15, 0.08), (math.radians(-34), s * math.radians(10), s * math.radians(-10)))
        # Side cockpit windows (tucked flush along cockpit sides)
        make_box(bm, (s * 0.98, 2.95, 1.84), (0.08, 1.05, 0.56), (0, 0, s * math.radians(-12)))
    # Port cabin window
    make_box(bm, (-1.14, 0.45, 1.76), (0.06, 1.55, 0.68))
    # Starboard open cabin doorway recess (dark interior behind door gunner!)
    make_box(bm, (1.11, 0.15, 1.62), (0.14, 1.50, 1.10))
    add_obj("Canopy_Glass", bm, m_glass, root)

    # ---- Signature MH-60R Sensors:
    # 1. AN/APS-153(V) circular maritime radar radome under forward chin
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=20, v_segments=12, radius=0.72,
                              matrix=Matrix.Translation((0.0, 3.35, 0.78)) @ Matrix.Diagonal((1.0, 1.05, 0.38, 1.0)))
    add_obj("APS153_Radome", bm, m_radome, root)

    # 2. AN/AAS-44C FLIR multi-spectral turret on nose
    flir = add_empty("FlirTurret", root, loc=(0.0, 5.55, 0.92))
    bm = bmesh.new()
    make_box(bm, (0, -0.05, 0.18), (0.22, 0.24, 0.22))
    bmesh.ops.create_uvsphere(bm, u_segments=16, v_segments=10, radius=0.22, matrix=Matrix.Translation((0, 0.04, 0)))
    add_obj("AAS44_Ball", bm, m_dark, flir)
    bm = bmesh.new()
    make_cylinder_along_y(bm, 0.18, 0.25, 0.08, 0.08, seg=12, center_x=0.05, center_z=0.0)
    make_cylinder_along_y(bm, 0.18, 0.24, 0.05, 0.05, seg=12, center_x=-0.07, center_z=0.02)
    add_obj("AAS44_Optics", bm, m_glass, flir)

    # 3. Port-side 25-tube sonobuoy launcher + belly AN/AQS-22 dipping sonar well + ESM pods
    bm = bmesh.new()
    make_box(bm, (-1.18, -1.15, 1.48), (0.18, 0.85, 0.56))  # sonobuoy launcher fairing
    make_cylinder_along_y(bm, -0.45, 0.35, 0.24, 0.24, seg=14, center_x=0.0, center_z=0.76)  # AQS-22 belly well
    # AN/ALQ-210 ESM cheek pods on nose sides
    for s in (-1, 1):
        make_box(bm, (s * 0.92, 4.35, 1.38), (0.18, 0.72, 0.20))
    add_obj("Sensors_Housing", bm, m_grey_low, root)

    # ---- Weapon stub wings & pylons (4 detachable ordnance stations + M299 Hellfire rail rack on port)
    bm = bmesh.new()
    # Port weapons stub wing (carries Hellfire M299 rack + inboard station)
    make_box(bm, (-1.58, 0.65, 1.24), (0.98, 0.72, 0.14), (0, math.radians(-8), 0))
    # Starboard weapons stub wing (carries Mk 54 torpedo / Hellfire)
    make_box(bm, ( 1.58, 0.65, 1.24), (0.98, 0.72, 0.14), (0, math.radians(8), 0))
    add_obj("Stub_Wings", bm, m_grey_top, root)

    # Pylon brackets + hardpoint empties (Godot -Z = Blender +Y)
    bm = bmesh.new()
    pylon_coords = [
        ("Pylon_L1", (-1.52, 0.72, 0.96)),
        ("Pylon_L2", (-1.94, 0.72, 0.96)),
        ("Pylon_R1", ( 1.52, 0.72, 0.96)),
        ("Pylon_R2", ( 1.94, 0.72, 0.96)),
    ]
    for name, (px, py, pz) in pylon_coords:
        make_box(bm, (px, py, pz + 0.14), (0.12, 0.62, 0.22))
        add_empty(name, root, loc=(px, py, pz))
    add_obj("Pylon_Brackets", bm, m_dark, root)

    # Door gun mount empty in open starboard cabin doorway
    add_empty("DoorGun_Mount", root, loc=(1.12, 0.30, 1.28))

    # Navigation lights on stub wing tips
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=8, v_segments=6, radius=0.045, matrix=Matrix.Translation((-2.08, 0.72, 1.20)))
    add_obj("Nav_Port", bm, m_nav_r, root)
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=8, v_segments=6, radius=0.045, matrix=Matrix.Translation((2.08, 0.72, 1.20)))
    add_obj("Nav_Stbd", bm, m_nav_g, root)

    # ---- Main landing gear (kneeling/resting with tire bottoms at exact Z = 0.0)
    bm_strut = bmesh.new()
    bm_tire = bmesh.new()
    for s in (-1, 1):
        # Diagonal shock strut from fuselage side to wheel axle at (s*1.38, 1.55, 0.34)
        make_box(bm_strut, (s * 1.18, 1.55, 0.88), (0.10, 0.14, 1.10), (0, s * math.radians(-22), 0))
        make_box(bm_strut, (s * 1.10, 1.22, 0.62), (0.07, 0.65, 0.07), (math.radians(-30), 0, s * math.radians(14)))
        # Tire (radius 0.34 m centered at Z = 0.34 -> bottom sits flush on deck Z = 0.0!)
        mat_t = Matrix.Translation((s * 1.38, 1.55, 0.34)) @ Matrix.Rotation(math.pi * 0.5, 4, 'Y')
        bmesh.ops.create_cone(bm_tire, cap_ends=True, cap_tris=False, segments=18,
                              radius1=0.34, radius2=0.34, depth=0.22, matrix=mat_t)
    # Forward-shifted Seahawk tailwheel (characteristic MH-60R deck-landing gear at Y = -4.65, Z = 0.22 -> bottom at Z = 0.0!)
    make_box(bm_strut, (0.0, -4.65, 0.85), (0.10, 0.12, 1.22), (math.radians(10), 0, 0))
    mat_tw = Matrix.Translation((0.0, -4.65, 0.22)) @ Matrix.Rotation(math.pi * 0.5, 4, 'Y')
    bmesh.ops.create_cone(bm_tire, cap_ends=True, cap_tris=False, segments=16,
                          radius1=0.22, radius2=0.22, depth=0.14, matrix=mat_tw)
    add_obj("Gear_Struts", bm_strut, m_metal, root)
    add_obj("Gear_Tires", bm_tire, m_rubber, root)

    # ---- Folding Tail Pylon + Stabilator + 20° Canted Tail Rotor (hinged at Y = -6.65)
    tail_fold = add_empty("TailFold", root, loc=(0.0, -6.65, 1.88))
    bm = bmesh.new()
    # Aft tail boom stub + swept vertical tail pylon
    make_cylinder_along_y(bm, -2.35, 0.0, 0.24, 0.34, seg=14, center_x=0.0, center_z=0.0)
    make_box(bm, (0.0, -2.25, 1.25), (0.34, 1.25, 2.55), (math.radians(-22), 0, 0))
    # Starboard stabilator (MH-60R has single folding stabilator on starboard side of tail pylon)
    make_box(bm, (1.18, -1.95, 0.05), (2.15, 0.72, 0.10), (0, 0, math.radians(-6)))
    # Port stub fairing
    make_box(bm, (-0.38, -1.95, 0.05), (0.42, 0.55, 0.10))
    add_obj("Tail_Pylon", bm, m_grey_top, tail_fold)

    # Canted 4-blade Tail Rotor on starboard side of tail pylon (diameter 3.35 m -> radius 1.67 m)
    tail_rotor = add_empty("TailRotor", tail_fold, loc=(0.44, -2.55, 2.15), rot=(0.0, math.radians(-20), 0.0))
    bm_tr = bmesh.new()
    bmesh.ops.create_cone(bm_tr, cap_ends=True, segments=12, radius1=0.14, radius2=0.14, depth=0.22,
                          matrix=Matrix.Rotation(math.pi * 0.5, 4, 'Y'))
    for k in range(4):
        ang = k * math.pi * 0.5
        mat_b = Matrix.Rotation(ang, 4, 'X') @ Matrix.Translation((0.06, 0.0, 0.84)) @ Matrix.Diagonal((0.03, 0.18, 1.56, 1.0))
        bmesh.ops.create_cube(bm_tr, size=1.0, matrix=mat_b)
    add_obj("TailRotor_Blades", bm_tr, m_blade, tail_rotor)

    # ---- Articulated 4-Blade Main Rotor (diameter 16.36 m -> radius 8.18 m, hub at Z = 3.88)
    main_rotor = add_empty("MainRotor", root, loc=(0.0, 0.35, 3.88))
    bm_hub = bmesh.new()
    bmesh.ops.create_cone(bm_hub, cap_ends=True, segments=16, radius1=0.18, radius2=0.14, depth=0.78,
                          matrix=Matrix.Translation((0, 0, -0.36)))
    bmesh.ops.create_cone(bm_hub, cap_ends=True, segments=16, radius1=0.42, radius2=0.38, depth=0.20)
    add_obj("Rotor_Hub", bm_hub, m_dark, main_rotor)

    # 4 individual folding blades (Blade_1..4), each pivoted at root radius 0.42 m
    for k in range(4):
        base_ang = k * math.pi * 0.5 + math.pi * 0.25
        blade_pivot = add_empty(f"Blade_{k + 1}", main_rotor, loc=(0.0, 0.0, 0.02), rot=(0.0, 0.0, base_ang))
        bm_b = bmesh.new()
        # Blade extends along local +X from 0.40 m to 8.18 m, chord 0.52 m, thickness 0.06 m + swept tip
        make_box(bm_b, (4.05, 0.0, 0.0), (7.30, 0.52, 0.055))
        make_box(bm_b, (7.92, -0.10, 0.0), (0.62, 0.46, 0.045), (0, 0, math.radians(-18)))
        add_obj(f"BladeMesh_{k + 1}", bm_b, m_blade, blade_pivot)
        # Yellow tip warning stripe
        bm_t = bmesh.new()
        make_box(bm_t, (7.52, -0.02, 0.002), (0.28, 0.53, 0.060))
        add_obj(f"BladeTip_{k + 1}", bm_t, m_tip, blade_pivot)

    export_gltf(os.path.join(MH60_DIR, "mh60r.gltf"))
    print("Exported mh60r.gltf")

    # ---- Render 3 preview shots into artifact directory (standing rule!)
    render_previews(root, main_rotor, tail_fold)


def render_previews(root, main_rotor, tail_fold):
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 720
    scene.render.image_settings.file_format = "PNG"

    # Studio sky + sun + soft fill
    world = bpy.data.worlds.new("PreviewWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.16, 0.22, 0.30, 1.0)
    bg.inputs["Strength"].default_value = 0.9

    sun_data = bpy.data.lights.new("Sun", type="SUN")
    sun_data.energy = 3.2
    sun = bpy.data.objects.new("Sun", sun_data)
    sun.rotation_euler = (math.radians(48), math.radians(15), math.radians(-35))
    bpy.context.collection.objects.link(sun)

    # Deck pad under helo for ground contact check
    bm_pad = bmesh.new()
    make_box(bm_pad, (0, -1.5, -0.05), (24, 24, 0.10))
    m_pad = make_mat("M_DeckPad", (0.18, 0.20, 0.22), roughness=0.82, metallic=0.05)
    add_obj("DeckPad", bm_pad, m_pad)

    # Temporarily mount Hellfires & Mk 54 on pylons for preview render
    def import_preview_ordnance(gltf_path, parent_name):
        p = bpy.data.objects.get(parent_name)
        if not p or not os.path.exists(gltf_path):
            return
        before = set(bpy.data.objects)
        bpy.ops.import_scene.gltf(filepath=gltf_path)
        for o in set(bpy.data.objects) - before:
            if o.parent is None:
                o.parent = p
                o.location = (0, 0, -0.14)
                o.rotation_euler = (0, 0, 0)

    import_preview_ordnance(os.path.join(HELLFIRE_DIR, "hellfire.gltf"), "Pylon_L1")
    import_preview_ordnance(os.path.join(HELLFIRE_DIR, "hellfire.gltf"), "Pylon_L2")
    import_preview_ordnance(os.path.join(MK54_DIR, "mk54.gltf"), "Pylon_R1")
    import_preview_ordnance(os.path.join(HELLFIRE_DIR, "hellfire.gltf"), "Pylon_R2")

    cam_data = bpy.data.cameras.new("Cam")
    cam_data.lens = 42
    cam = bpy.data.objects.new("Cam", cam_data)
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    def aim_and_render(cam_pos, target, filename):
        cam.location = Vector(cam_pos)
        direction = Vector(target) - cam.location
        cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(ARTIFACT_DIR, filename)
        bpy.ops.render.render(write_still=True)

    # 1. Three-quarter flight-ready view
    aim_and_render((11.5, 11.5, 6.2), (0.0, -0.8, 2.0), "mh60r_quarter.png")
    # 2. Close-up starboard / nose / sensors & ordnance view
    aim_and_render((6.2, 6.8, 2.4), (0.0, 1.5, 1.5), "mh60r_nose_weapons.png")

    # 3. Folded hangar-stowage view (tail folded + blades folded aft)
    tail_fold.rotation_euler = (0.0, 0.0, math.radians(-155))
    folded_angles = [math.radians(-84), math.radians(-96), math.radians(-84), math.radians(-96)]
    for k in range(4):
        b = bpy.data.objects.get(f"Blade_{k + 1}")
        if b:
            b.rotation_euler = (0.0, 0.0, folded_angles[k])
    aim_and_render((-10.5, 8.5, 5.2), (0.0, -1.0, 2.0), "mh60r_folded.png")
    print("Rendered MH-60R previews.")


if __name__ == "__main__":
    build_hellfire()
    build_mk54()
    build_mh60r()
