# After the builders: openings cut into the hull and blocks (hangar room + its door opening, side boat bays, anchor
# pockets, torpedo door recesses), materials by face orientation and position, smooth shading with hard edges by
# angle (big flat regions stay flat), Fine_ prefix. Adapted from tools/blender/yuzhao/post.py.
import bpy, bmesh, math, json
from mathutils import Vector
from lylib import (mat, deck_z, transom_y, wall_x, hull_hb, HANGAR_FACE, HANGAR, HDOOR, BOAT, TORP, FLIGHT_DECK)


def cutter(name, verts_fn):
    me = bpy.data.meshes.new(name); b = bmesh.new()
    verts_fn(b)
    b.to_mesh(me); b.free()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    return o


def apply_cut(target, o):
    m = target.modifiers.new(o.name, 'BOOLEAN'); m.operation = 'DIFFERENCE'; m.solver = 'EXACT'; m.object = o
    bpy.context.view_layer.objects.active = target
    bpy.ops.object.modifier_apply(modifier=m.name)
    bpy.data.objects.remove(o, do_unlink=True)


def box_cut(target, name, x0, x1, y0, y1, z0, z1):
    def f(b):
        bmesh.ops.create_cube(b, size=1.0)
        for v in b.verts:
            v.co = Vector(((x0 + x1) / 2 + v.co.x * (x1 - x0), (y0 + y1) / 2 + v.co.y * (y1 - y0), (z0 + z1) / 2 + v.co.z * (z1 - z0)))
    apply_cut(target, cutter(name, f))


def prism_x_cut(target, name, poly_yz, x0, x1):
    """Cut a prism along X from a (y, z) polygon."""
    def f(b):
        v0 = [b.verts.new((x0, y, z)) for y, z in poly_yz]
        v1 = [b.verts.new((x1, y, z)) for y, z in poly_yz]
        b.faces.new(list(reversed(v0))); b.faces.new(v1)
        n = len(poly_yz)
        for i in range(n):
            j = (i + 1) % n
            b.faces.new((v0[i], v0[j], v1[j], v1[i]))
        bmesh.ops.recalc_face_normals(b, faces=b.faces)
    apply_cut(target, cutter(name, f))


def round_yz(y0, y1, z0, z1, r, k=4):
    pts = []
    for cy, cz, a0 in ((y1 - r, z1 - r, 0), (y0 + r, z1 - r, 90), (y0 + r, z0 + r, 180), (y1 - r, z0 + r, 270)):
        for i in range(k + 1):
            a = math.radians(a0 + 90 * i / k)
            pts.append((cy + r * math.cos(a), cz + r * math.sin(a)))
    return pts


H = HANGAR
hull = bpy.data.objects["Hull"]
for s in (-1, 1):
    # anchor pockets in the flared bow: five-sided recess, Y 67.9 .. 70.8, Z 3.2 .. 5.7 (spec 1.3)
    hb = hull_hb(69.3, 4.5)
    poly = [(67.9, 3.6), (70.2, 3.2), (70.8, 4.4), (70.3, 5.7), (68.1, 5.4)]
    x0, x1 = sorted((s * (hb - 0.45), s * (hb + 1.5)))
    prism_x_cut(hull, "anchor_pocket", poly, x0, x1)
    # torpedo door recesses aft (spec 1.4): the doors are covers fitted in build_fittings
    x0, x1 = sorted((s * (hull_hb(-68.0, 3.8) - TORP["depth"]), s * 9.5))
    box_cut(hull, "torp_recess", x0, x1, TORP["y0"], TORP["y1"], TORP["z0"], TORP["z1"])

hl = bpy.data.objects["Hangar_Lower"]
hu = bpy.data.objects["Hangar_Upper"]
for ob in (hl, hu):
    box_cut(ob, "hangar_room", -H["hx"], H["hx"], H["y0"], H["y1"], H["z0"] - 0.1, H["z1"])
    box_cut(ob, "hangar_door", -HDOOR["hx"], HDOOR["hx"], HANGAR_FACE - 0.5, H["y0"] + 0.05, HDOOR["z0"] - 0.1, HDOOR["z1"])
# drum cavity above the door, behind the face plating: the roll-up curtain stacks into the drum housing here
box_cut(hu, "hangar_drum", -HDOOR["hx"] - 0.45, HDOOR["hx"] + 0.45, HANGAR_FACE + 0.2, HANGAR_FACE + 1.35, 11.8, 12.85)
for s in (-1, 1):
    # boat bays under the hangar, rounded corners, 4.3 m deep (spec 1.6)
    poly = round_yz(BOAT["y0"], BOAT["y1"], BOAT["z0"], BOAT["z1"], 0.45)
    xi = wall_x(-47.6, 7.0) - BOAT["depth"]
    x0, x1 = sorted((s * xi, s * (wall_x(-47.6, 7.0) + 1.0)))
    prism_x_cut(hl, "boat_bay", poly, x0, x1)


def convexify(ob):
    bm = bmesh.new(); bm.from_mesh(ob.data)
    bmesh.ops.connect_verts_concave(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    bm.to_mesh(ob.data); bm.free()


def assign(ob, rule):
    convexify(ob)
    me = ob.data
    bm = bmesh.new(); bm.from_mesh(me); bm.normal_update()
    old = [m.name if m else "M_Super" for m in me.materials]
    picks = [rule(f, old[min(f.material_index, len(old) - 1)] if old else "M_Super") for f in bm.faces]
    bm.free()
    names = list(dict.fromkeys(picks))
    me.materials.clear()
    for n in names:
        me.materials.append(mat(n))
    for p, n in zip(me.polygons, picks):
        p.material_index = names.index(n)


def hull_rule(f, cur):
    c = f.calc_center_median(); n = f.normal
    if n.y < -0.85 and abs(c.y - transom_y(c.z)) < 0.08:
        return "M_Transom"
    if n.z > 0.7 and c.z > 4.0:
        if c.y < HANGAR_FACE - 0.2:
            return "M_FlightDeck"
        if c.y > 33.3:
            return "M_Foredeck"
        return "M_Deck"
    if c.y < -76.5 and n.y < -0.6 and c.z > -1.0:
        return "M_Transom"
    if 66.5 < c.y < 71.5 and 3.0 < c.z < 6.0 and abs(c.x) < hull_hb(c.y, c.z) - 0.05:
        return "M_Interior"                                               # anchor pockets
    if TORP["y0"] - 0.05 < c.y < TORP["y1"] + 0.05 and TORP["z0"] - 0.05 < c.z < TORP["z1"] + 0.05 and abs(c.x) < hull_hb(c.y, c.z) - 0.05:
        return "M_Interior"                                               # torpedo recesses
    return "M_Hull"


assign(hull, hull_rule)


def block_rule(f, cur):
    c = f.calc_center_median(); n = f.normal
    if cur not in ("M_Super",):
        return cur
    if n.z > 0.7:
        return "M_DeckTop"
    if n.z < -0.7:
        return "M_Interior"
    return "M_Super"


def hangar_rule(f, cur):
    c = f.calc_center_median(); n = f.normal
    outer_face = n.y < -0.9 and c.y < H["y0"] - 0.05       # the aft hangar face itself (Yuzhao lesson: keep its cut triangles in wall paint)
    if abs(c.x) < H["hx"] + 0.05 and H["y0"] - 0.6 < c.y < H["y1"] + 0.05 and c.z < H["z1"] + 0.05 and not outer_face:
        return "M_HangarWall" if abs(n.z) < 0.7 else ("M_Interior" if n.z < 0 else "M_FlightDeck")
    if BOAT["y0"] - 0.05 < c.y < BOAT["y1"] + 0.05 and c.z < BOAT["z1"] + 0.05 and abs(c.x) < wall_x(c.y, c.z) - 0.04:
        return "M_HangarWall" if n.z < 0.7 else "M_Deck"                     # critic 1: lit ceiling, not a black slot
    return block_rule(f, cur)


for ob in bpy.data.objects:
    if ob.type != 'MESH' or ob.get("module_preview"):
        continue
    if ob.name in ("Fwd_Base", "Bridge_Block", "Bridge_Bulwark", "FC_House", "Mast", "Uptake_House", "Funnel", "Radar_House",
                   "Radar_Tower", "Hangar_Wings", "Bridge_Fairing", "Aft_Fairing"):
        assign(ob, block_rule)
for ob in (hl, hu):
    assign(ob, hangar_rule)


def harden(ob, deg):
    me = ob.data
    bm = bmesh.new(); bm.from_mesh(me); bm.normal_update()
    lim = math.radians(deg)
    # area of each flat region (faces joined across edges under 0.5 deg): boolean-cut walls are many thin triangles
    bm.faces.ensure_lookup_table()
    reg = {}; rarea = []
    for f0 in bm.faces:
        if f0.index in reg:
            continue
        rid = len(rarea); reg[f0.index] = rid; st = [f0]; a = 0.0
        while st:
            f = st.pop(); a += f.calc_area()
            for e in f.edges:
                for g in e.link_faces:
                    if g.index not in reg and len(e.link_faces) == 2 and e.calc_face_angle(0) < math.radians(0.5):
                        reg[g.index] = rid; st.append(g)
        rarea.append(a)
    for e in bm.edges:
        ang = e.calc_face_angle(0) if len(e.link_faces) == 2 else math.pi
        big = any(rarea[reg[f.index]] > 6.0 for f in e.link_faces)
        e.smooth = ang < lim and not (big and ang > math.radians(3))
    for f in bm.faces:
        f.smooth = True
    bm.to_mesh(me); bm.free()


for ob in bpy.data.objects:
    if ob.type == 'MESH' and not ob.get("module_preview"):
        harden(ob, 25 if ob.name == "Hull" else 35)

for nm in json.loads(bpy.data.objects["Luyang3"].get("fine_parts", "[]")):
    o = bpy.data.objects.get(nm)
    if o:
        o.name = "Fine_" + nm
        o.data.name = o.name
