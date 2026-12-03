"""TEST ASSET ONLY: placeholder small boat used as a target while weapons are built. Not for the final game
(project rule: no placeholder parts in the final product). Bright orange so it can never be mistaken for a real
unit. 9 m fast boat: V hull, deck, centre console, twin outboards. Origin at the waterline amidships, bow -Z in Godot.

Usage: python3 tools/blender/test_boat/build_test_boat.py
"""
import math, os
import bpy
import bmesh

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.abspath(os.path.join(HERE, "../../../assets/test/test_boat"))
os.makedirs(OUT, exist_ok=True)
L, B, FREE, DRAFT = 9.0, 2.8, 0.85, 0.45


def mat(name, c, rough=0.6, metal=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*c, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    return m


def obj(name, bm, mats, parent):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for m in mats:
        me.materials.append(m)
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    o.parent = parent
    return o


def hull_rings(n_st, n_ring):
    """Stations from the transom (y=-L/2) to the stem; each ring: gunwale -> chine -> keel on the starboard side."""
    rings = []
    for i in range(n_st + 1):
        t = i / n_st
        y = -L / 2 + L * t
        hb = B / 2 * (1 - max(0.0, (t - 0.45) / 0.55) ** 2.2) * (0.92 + 0.08 * min(t / 0.2, 1))
        hb = max(hb, 0.02)
        sheer = FREE + 0.35 * max(0.0, (t - 0.5) / 0.5) ** 1.5
        keel = -DRAFT * (1 - max(0.0, (t - 0.8) / 0.2) ** 2 * 1.6)
        chine_z = -0.05 + 0.5 * max(0.0, (t - 0.6) / 0.4) ** 2
        ring = []
        for j in range(n_ring + 1):
            a = j / n_ring
            if a < 0.5:   # topsides: gunwale to chine, slight flare
                k = a / 0.5
                ring.append((hb * (1 - 0.08 * k), y, sheer + (chine_z - sheer) * k))
            else:         # bottom: chine to keel (V)
                k = (a - 0.5) / 0.5
                ring.append((hb * 0.92 * (1 - k), y, chine_z + (keel - chine_z) * k))
        rings.append(ring)
    return rings


def build(name, n_st, n_ring, detail, root, M):
    bm = bmesh.new()
    rings = hull_rings(n_st, n_ring)
    vs = [[(bm.verts.new(p), bm.verts.new((-p[0], p[1], p[2]))) for p in r] for r in rings]
    for i in range(n_st):
        for j in range(n_ring):
            for s in (0, 1):
                q = [vs[i][j][s], vs[i + 1][j][s], vs[i + 1][j + 1][s], vs[i][j + 1][s]]
                f = bm.faces.new(q if s == 0 else list(reversed(q)))
                f.smooth = True
                f.material_index = 0
        # deck, 0.12 m below the gunwale would need an inner skin; keep a flush deck
        f = bm.faces.new([vs[i][0][0], vs[i][0][1], vs[i + 1][0][1], vs[i + 1][0][0]])
        f.material_index = 1
    for j in range(n_ring):     # transom
        f = bm.faces.new([vs[0][j][0], vs[0][j + 1][0], vs[0][j + 1][1], vs[0][j][1]])
        f.material_index = 0
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-4)

    def box(c, s, mi, taper=0.0):
        x, y, z = c
        sx, sy, sz = s[0] / 2, s[1] / 2, s[2] / 2
        v = [bm.verts.new((x + dx * sx * (1 - taper if dz > 0 else 1), y + dy * sy * (1 - taper if dz > 0 else 1), z + dz * sz))
             for dz in (-1, 1) for dy in (-1, 1) for dx in (-1, 1)]
        for q in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)):
            f = bm.faces.new([v[k] for k in q])
            f.material_index = mi

    box((0, -0.3, FREE + 0.55), (1.1, 1.3, 1.1), 2, taper=0.12)                  # centre console
    if detail:
        box((0, -0.05, FREE + 1.35), (1.0, 0.06, 0.5), 3)                         # windscreen
        box((0, -0.3, FREE + 1.95), (1.5, 1.7, 0.06), 2)                          # T-top
        for sx in (-0.6, 0.6):
            for sy in (-1.0, 0.4):
                box((sx, -0.3 + sy * 0.75 + 0.2, FREE + 1.5), (0.05, 0.05, 0.9), 4)   # T-top posts
        box((0, -1.6, FREE + 0.3), (1.2, 0.5, 0.5), 2)                            # helm seat
        for sx in (-0.45, 0.45):
            box((sx, -L / 2 - 0.25, 0.55), (0.35, 0.5, 0.75), 2, taper=0.2)        # outboard cowls
            box((sx, -L / 2 - 0.22, -0.05), (0.12, 0.2, 0.9), 4)                   # legs
        box((0, 2.2, FREE + 0.42), (1.2, 0.9, 0.1), 5)                            # white TEST panel on the foredeck
    else:
        for sx in (-0.45, 0.45):
            box((sx, -L / 2 - 0.25, 0.55), (0.35, 0.5, 0.75), 2)
    return obj(name, bm, M, root)


if __name__ == "__main__":
    bpy.ops.wm.read_factory_settings(use_empty=True)
    M = [mat("TEST_Orange", (1.0, 0.27, 0.02), 0.5), mat("TEST_Deck", (0.42, 0.43, 0.44), 0.8), mat("TEST_Black", (0.03, 0.03, 0.035), 0.5),
         mat("TEST_Glass", (0.05, 0.08, 0.1), 0.1), mat("TEST_Metal", (0.5, 0.5, 0.52), 0.35, 1.0), mat("TEST_White", (0.9, 0.9, 0.88), 0.6)]
    root = bpy.data.objects.new("TestBoat", None)
    bpy.context.scene.collection.objects.link(root)
    build("TestBoat_Hull", 28, 10, True, root, M)
    build("TestBoat_Far", 8, 2, False, root, M)
    bpy.ops.object.select_all(action="DESELECT")
    for o in [root] + list(root.children_recursive):
        o.select_set(True)
    bpy.ops.export_scene.gltf(filepath=OUT + "/test_boat.gltf", export_format="GLTF_SEPARATE", use_selection=True, export_apply=True, export_yup=True)
    print("EXPORTED")
