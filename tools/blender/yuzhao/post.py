# After the builders: openings cut into the hull and blocks (well deck dock + stern gate opening + vehicle portal,
# hangar + its two door openings, side boat recesses, stadium openings aft, anchor pockets), materials by face
# orientation and position, smooth shading with hard edges by angle, Fine_ prefix.
import bpy, bmesh, math, json
from mathutils import Vector
from yzlib import (mat, deck_z, transom_y, wall_x, hull_hb, HANGAR_FACE, HANGAR, HDOOR, WELL, BOAT, MAIN_DECK, TOP_DECK)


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


W = WELL
hull = bpy.data.objects["Hull"]
box_cut(hull, "well_dock", -W["hx"], W["hx"], W["y0"] + 0.3, W["y1"], W["z0"], W["z1"])
box_cut(hull, "well_gate", -W["hx"], W["hx"], -110.0, W["y0"] + 0.5, W["z0"], 8.65)
box_cut(hull, "well_portal", -3.9, 3.9, W["y1"] - 0.2, 50.3, W["z0"], 5.6)
for s in (-1, 1):
    # stadium openings Y -57.5 .. -46, Z 6.7 .. 8.7, 1.5 deep (spec 3), rounded ends
    xo = wall_x(-52.0, 7.7) + 1.0
    poly = [(-46.0 - 1.0 + math.cos(a) * 1.0, 7.7 + math.sin(a) * 1.0) for a in [math.radians(-90 + 180 * k / 8) for k in range(9)]]
    poly += [(-57.5 + 1.0 + math.cos(a) * 1.0, 7.7 + math.sin(a) * 1.0) for a in [math.radians(90 + 180 * k / 8) for k in range(9)]]
    x0, x1 = sorted((s * (hull_hb(-52.0, 7.7) - 1.5), s * xo))
    prism_x_cut(hull, "stadium", poly, x0, x1)
    # anchor pockets in the flared bow, Y 94.5, Z 5.0
    hb = hull_hb(94.5, 5.0)
    x0, x1 = sorted((s * (hb - 0.4), s * (hb + 1.2)))
    box_cut(hull, "anchor_pocket", x0, x1, 93.7, 95.3, 4.2, 5.9)

mb = bpy.data.objects["Main_Block"]
H = HANGAR
box_cut(mb, "hangar_room", -H["hx"], H["hx"], H["y0"], H["y1"], H["z0"] - 0.1, H["z1"])
for s in (-1, 1):
    x0, x1 = sorted((s * HDOOR["x0"], s * HDOOR["x1"]))
    box_cut(mb, "hangar_door", x0, x1, HANGAR_FACE - 0.3, H["y0"] + 0.05, HDOOR["z0"] - 0.1, HDOOR["z1"])
    # boat recess: long octagon in side view (chamfered corners), 4 m deep
    c = 1.3
    poly = [(BOAT["y0"], BOAT["z0"] - 0.1), (BOAT["y1"], BOAT["z0"] - 0.1), (BOAT["y1"], BOAT["z1"] - c), (BOAT["y1"] - c, BOAT["z1"]),
            (BOAT["y0"] + c, BOAT["z1"]), (BOAT["y0"], BOAT["z1"] - c)]
    xi = wall_x(26.5, 12.0) - BOAT["depth"]
    x0, x1 = sorted((s * xi, s * (wall_x(26.5, 12.0) + 1.0)))
    prism_x_cut(mb, "boat_recess", poly, x0, x1)


def convexify(ob):
    """Split concave n-gons (the transom face notched by the well gate) so face centres lie on their faces."""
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


def in_well(c, pad=0.06):
    return abs(c.x) < W["hx"] + pad and W["y0"] - 9.0 < c.y < W["y1"] + 12.5 and W["z0"] - pad < c.z < 8.7


def hull_rule(f, cur):
    c = f.calc_center_median(); n = f.normal
    if n.y < -0.85 and abs(c.y - transom_y(c.z)) < 0.08:
        return "M_Transom"                                                 # raked transom around the gate opening
    if in_well(c):
        if c.y > W["y1"] - 0.25 and abs(c.x) < 3.95:
            return "M_Portal"                                              # dark vehicle portal forward
        if n.z > 0.7:
            return "M_WellFloor"
        if n.z < -0.7:
            return "M_Interior"                                            # overhead
        return "M_WellWall"
    if n.z > 0.7 and c.z > 9.5:
        if c.y < HANGAR_FACE - 0.2:
            return "M_FlightDeck"
        if c.y > 54.0:
            return "M_Foredeck"
        return "M_Deck"
    if c.y < -99.0 and n.y < -0.6 and c.z > -1.5:
        return "M_Transom"
    if c.z > 0.5 and abs(n.z) < 0.95 and abs(c.x) < hull_hb(c.y, min(c.z, 10.0)) - 0.08 and -60 < c.y < -43 and c.z > 6.0:
        return "M_Interior"                                               # inside the stadium openings
    if c.y > 93.0 and c.z > 3.9 and c.z < 6.2 and abs(c.x) < hull_hb(c.y, c.z) - 0.05:
        return "M_Interior"                                               # anchor pockets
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


def main_rule(f, cur):
    c = f.calc_center_median(); n = f.normal
    outer_face = n.y < -0.9 and c.y < H["y0"] - 0.2       # the aft hangar face itself (Takeru yz3: its cut triangles took the wall paint)
    if abs(c.x) < H["hx"] + 0.05 and H["y0"] - 0.6 < c.y < H["y1"] + 0.05 and c.z < H["z1"] + 0.05 and not outer_face:
        return "M_HangarWall" if abs(n.z) < 0.7 else ("M_Interior" if n.z < 0 else "M_Deck")
    if BOAT["y0"] - 0.05 < c.y < BOAT["y1"] + 0.05 and c.z < BOAT["z1"] + 0.05 and abs(c.x) < wall_x(c.y, c.z) - 0.04:
        return "M_HangarWall" if abs(n.z) < 0.7 else ("M_Interior" if n.z < 0 else "M_Deck")
    return block_rule(f, cur)


for ob in bpy.data.objects:
    if ob.type != 'MESH' or ob.get("module_preview"):
        continue
    if ob.name in ("Terrace", "Fairing_Fwd", "Fairing_Fwd_Straight", "Fairing_Aft", "Gun_House", "Bridge_House", "Bridge_Parapet",
                   "Upper_House", "Mast_Tower", "Mid_House", "Aft_House", "Flight_Control"):
        assign(ob, block_rule)
assign(mb, main_rule)


def funnel_rule(f, cur):
    c = f.calc_center_median()
    if c.z > 21.85:
        return "M_Exhaust"                                                # black casing top, rim and well
    return block_rule(f, cur)


for nm in ("Funnel_P", "Funnel_S"):
    assign(bpy.data.objects[nm], funnel_rule)


def harden(ob, deg):
    me = ob.data
    bm = bmesh.new(); bm.from_mesh(me); bm.normal_update()
    lim = math.radians(deg)
    # area of each flat region (faces joined across edges under 0.5 deg): a boolean-cut wall is many thin triangles,
    # each under 6 m2, and smoothing their edges shaded whole triangles on the hangar face (Takeru, yz3)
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
        # big flat panels (decks, walls) stay flat: smoothing them into a small chamfer shades whole triangles (critic 1)
        e.smooth = ang < lim and not (big and ang > math.radians(3))
    for f in bm.faces:
        f.smooth = True
    bm.to_mesh(me); bm.free()


for ob in bpy.data.objects:
    if ob.type == 'MESH' and not ob.get("module_preview"):
        harden(ob, 25 if ob.name == "Hull" else 35)

for nm in json.loads(bpy.data.objects["Yuzhao"].get("fine_parts", "[]")):
    o = bpy.data.objects.get(nm)
    if o:
        o.name = "Fine_" + nm
        o.data.name = o.name
