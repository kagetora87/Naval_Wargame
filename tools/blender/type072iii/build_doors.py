# Type 072-III working bow and stern (spec 5, 7): two clamshell bow doors on raked hinge lines (cut from the hull's own
# bow shell, so they close flush), the two-section folding vehicle ramp behind them, and the bottom-hinged stern door.
# Rig: one deploy group per opening (ModelRig "X_Cover_N": turns about the empty's local X by open_deg, windowed by
# win0/win1 inside the group's 0-1):
#   Bow_Cover_1/2   doors P/S, 0 -> 65 deg outward, window 0.00-0.35
#   Bow_Cover_3     ramp main section, stowed 32 deg up (inner door) -> 8 deg down, window 0.60-1.00
#   Bow_Cover_4     ramp tip, folded 180 deg under the main section; unfolds 95 deg down/forward, window 0.35-0.60
#   Bow_Cover_5     (child of 4) the last 85 deg to straight, window 0.60-1.00
#   Stern_Cover_1   stern door, upright -> 105 deg aft and down (toe in the water), window 0-1
import math
import bpy, bmesh
from mathutils import Vector, Matrix
from shipkit.geo import Part, empty, root, under, lane, spot
from type072iiilib import H, frame_y, FRAME_D, Z_VISOR, Z_TANK, Y_STERN, Z_SILL0, SILL_P, SILL_N, sill_z

ROOT = root()
src = bpy.data.objects["Hull_DoorSource"]

# ------------------------------------------------------------------ door shells from the bow of the uncut hull
reg = Part("Cut_DoorRegion")
zt = Z_VISOR
prof = [(frame_y(Z_SILL0), Z_SILL0), (66.0, sill_z(66.0)), (66.0, zt), (frame_y(zt), zt)]
lo = [(-10.0, y, z) for y, z in prof]; hi = [(10.0, y, z) for y, z in prof]
for i in range(4):
    j = (i + 1) % 4
    reg.face([lo[i], hi[i], hi[j], lo[j]], "M_DoorIn")
reg.face(list(reversed(hi)), "M_DoorIn"); reg.face(lo, "M_DoorIn")
rc = reg.build(parent=ROOT)
mod = src.modifiers.new("isect", 'BOOLEAN'); mod.operation = 'INTERSECT'; mod.object = rc; mod.solver = 'EXACT'
bpy.context.view_layer.objects.active = src
bpy.ops.object.modifier_apply(modifier="isect")
bpy.data.objects.remove(rc, do_unlink=True)

FN = Vector((0.0, FRAME_D.z, -FRAME_D.y))                      # frame plane normal (forward/down)
P0 = Vector((0.0, frame_y(0.0), 0.0))
SEAM = 0.03                                                    # gap round each door (spec: 3 cm seam)


def door_shell(side):
    """Outer bow plating of one side (no cap faces on the frame plane or the visor line), 0.35 m thick inward."""
    me = src.data.copy()
    bm = bmesh.new(); bm.from_mesh(me)
    mw = src.matrix_world
    bm.transform(mw)
    kill = []
    for f in bm.faces:
        c = f.calc_center_median()
        # cap faces only: on the cut plane AND facing along its normal (r1 critic: thin hull slivers next to the cut
        # also had every vertex within 2 cm of the plane, and deleting them left a saw-tooth of holes along the seam)
        on_frame = all(abs((v.co - P0).dot(FN)) < 0.02 for v in f.verts) and abs(f.normal.dot(FN)) > 0.9
        on_top = all(abs(v.co.z - Z_VISOR) < 0.02 for v in f.verts) and abs(f.normal.z) > 0.9
        on_sill = all(abs((v.co - SILL_P).dot(SILL_N)) < 0.02 for v in f.verts) and abs(f.normal.dot(SILL_N)) > 0.9
        if on_frame or on_top or on_sill:
            kill.append(f)
    bmesh.ops.delete(bm, geom=kill, context='FACES')
    # r2 critic: moving vertices back by the seam folded the thin slivers next to the cut into a ragged zigzag.
    # Trim with planes instead: each seam edge becomes one straight cut 3 cm (1.5 cm at the centre line) inside the
    # opening, then solidify gives it a clean return lip.
    def trim(co, no, keep_positive):
        bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=co, plane_no=no,
                               clear_inner=keep_positive, clear_outer=not keep_positive)
    trim(Vector((side * SEAM / 2, 0, 0)), Vector((1, 0, 0)), side > 0)
    trim(P0 + FN * SEAM, FN, True)
    trim(Vector((0, 0, Z_VISOR - SEAM)), Vector((0, 0, 1)), False)
    trim(SILL_P + SILL_N * SEAM, SILL_N, True)
    bmesh.ops.dissolve_degenerate(bm, dist=0.004, edges=bm.edges[:])
    loose = [v for v in bm.verts if not v.link_faces]
    bmesh.ops.delete(bm, geom=loose, context='VERTS')
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    # keep the outer side outward (recalc can flip an open shell): normals should point away from the centre line
    if sum((f.normal.x * side) * f.calc_area() for f in bm.faces) < 0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    out = bpy.data.meshes.new("Bow_Door_" + ("S" if side > 0 else "P"))
    bm.to_mesh(out); bm.free()
    ob = bpy.data.objects.new(out.name, out)
    src.users_collection[0].objects.link(ob)
    for m in src.data.materials:
        out.materials.append(m)
    from shipkit.geo import mat
    out.materials.append(mat("M_DoorIn"))
    sol = ob.modifiers.new("sol", 'SOLIDIFY'); sol.thickness = 0.35; sol.offset = -1.0
    sol.material_offset = len(out.materials) - 1; sol.material_offset_rim = len(out.materials) - 1; sol.use_even_offset = True
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.modifier_apply(modifier="sol")
    bpy.data.meshes.remove(me)
    return ob


def axis_frame(a, b):
    """Rotation whose local X runs a -> b (Z as close to world up-forward as possible)."""
    x = (b - a).normalized()
    z = Vector((0, 0, 1)) - x * x.z
    z = (z - x * x.dot(z)).normalized()
    y = z.cross(x)
    return Matrix((x, y, z)).transposed()


DOOR_OPEN = 65.0
for k, (nm, s) in enumerate((("P", -1), ("S", 1))):
    a = Vector((0, frame_y(Z_SILL0 + 0.1), Z_SILL0 + 0.1)); a.x = s * H.hull_hb(a.y, a.z)
    b = Vector((0, frame_y(Z_VISOR - 0.1), Z_VISOR - 0.1)); b.x = s * H.hull_hb(b.y, b.z)
    R = axis_frame(a, b)
    e = empty("Bow_Cover_%d" % (k + 1), a, ROOT, rot=R)
    door = door_shell(s)
    # pick the turning sense that swings this door outboard
    cen = sum((v.co for v in door.data.vertices), Vector()) / len(door.data.vertices)
    ax = (b - a).normalized()
    turned = Matrix.Rotation(math.radians(DOOR_OPEN), 3, ax) @ (cen - a) + a
    sign = 1.0 if (turned.x - cen.x) * s > 0 else -1.0
    e["open_deg"] = sign * DOOR_OPEN
    e["win0"], e["win1"] = 0.0, 0.35
    if k == 0:
        e["rate"] = 1.0 / 45.0                                 # whole bow sequence ~45 s
    under(door, e)
    # three hinge knuckles on the outside of the shell along the axis (spec 5.2)
    kn = Part("Bow_Hinges_" + nm)
    L = (b - a).length
    for t in (0.14, 0.5, 0.86):
        p = a + (b - a) * t
        n_out = Vector((s, 0.0, 0.0))
        kn.cyl(p - ax * 0.35 + n_out * 0.06, p + ax * 0.35 + n_out * 0.06, 0.25, "M_Fit", seg=12)
    under(kn.build(parent=ROOT), e)

# ------------------------------------------------------------------ folding ramp (spec 5.3), built flat then stowed
HY, HZ = frame_y(Z_TANK) - 0.06, Z_TANK                          # main hinge on the sill, top flush with the tank deck
STOW = 32.0                                                       # main section stowed angle (knuckle stays under the visor)
ML, TL, RW = 9.5, 7.5, 4.4                                        # 4.4 wide: 5.0 does not fit the visor (spec 13.1)
main_e = empty("Bow_Cover_3", (0, HY, HZ), ROOT)
mp = Part("Bow_Ramp")
mp.box((0, HY + ML / 2, HZ - 0.225), (RW, ML, 0.45), "M_TankDeck")
for sx in (-1, 1):                                              # kerbs and underside stiffeners
    mp.box((sx * (RW / 2 - 0.12), HY + ML / 2, HZ + 0.12), (0.24, ML - 0.1, 0.24), "M_DoorIn")
for k in range(5):
    mp.box(((k - 2) * 1.1, HY + ML / 2, HZ - 0.55), (0.14, ML - 0.4, 0.2), "M_DoorIn")
for sx in (-1, 0, 1):                                           # sill hinge knuckles
    mp.cyl((sx * 1.9 - 0.4, HY + 0.05, HZ - 0.2), (sx * 1.9 + 0.4, HY + 0.05, HZ - 0.2), 0.22, "M_Fit", seg=12)
for k in range(int((ML - 0.6) / 0.3)):                         # low anti-slip bars on the plate (r1/r2 critic)
    mp.box((0, HY + 0.4 + k * 0.3, HZ + 0.012), (RW - 0.6, 0.04, 0.024), "M_TankDeck")
for sx in (-1.2, 1.2):                                          # knuckle hinge lugs at the joint to the tip section
    mp.box((sx, HY + ML - 0.2, HZ - 0.3), (0.9, 0.3, 0.5), "M_Fit", bevel=0.04)
under(mp.build(parent=ROOT), main_e)
KY, KZ = HY + ML, HZ - 0.45                                      # knuckle on the main section's lower face
tipA = empty("Bow_Cover_4", (0, KY, KZ), ROOT)
tipB = empty("Bow_Cover_5", (0, KY, KZ), ROOT)
tp = Part("Bow_Ramp_Tip")
rows = []
for u, th in ((0.0, 0.35), (TL * 0.7, 0.3), (TL, 0.08)):
    y = KY + u
    rows.append([(-RW / 2, y, HZ - th), (RW / 2, y, HZ - th), (RW / 2, y, HZ), (-RW / 2, y, HZ)])
tp.rings(rows, "M_TankDeck")
for sx in (-1, 1):
    tp.box((sx * (RW / 2 - 0.12), KY + TL * 0.4, HZ + 0.06), (0.24, TL * 0.8, 0.12), "M_DoorIn")
for sx in (-1.95, -0.45, 0.75, 1.95):                            # hinge barrel: knuckles alternate with the main section's lugs
    tp.cyl((sx - 0.3, KY, KZ + 0.05), (sx + 0.3, KY, KZ + 0.05), 0.2, "M_Fit", seg=14)
tp.cyl((-RW / 2 + 0.1, KY, KZ + 0.05), (RW / 2 - 0.1, KY, KZ + 0.05), 0.07, "M_Metal", seg=8)   # hinge pin
for k in range(int((TL - 0.8) / 0.3)):
    tp.box((0, KY + 0.5 + k * 0.3, HZ + 0.012), (RW - 0.6, 0.04, 0.024), "M_TankDeck")
tip = tp.build(parent=ROOT)
lane_toe = empty("Lane_Bow_3", (0, KY + TL, HZ), ROOT)
lane_knee = empty("Lane_Bow_2", (0, KY, HZ), ROOT)
under(tip, tipB); under(lane_toe, tipB)
under(tipB, tipA); under(tipA, main_e); under(lane_knee, main_e)
tipA["open_deg"], tipA["win0"], tipA["win1"] = 95.0, 0.35, 0.60
tipB["open_deg"], tipB["win0"], tipB["win1"] = 85.0, 0.60, 1.00
main_e["open_deg"], main_e["win0"], main_e["win1"] = -40.0, 0.60, 1.00
# stowed pose: tip folded 180 under the main section, main raised 40 deg into the bow frame
tipA.matrix_basis = tipA.matrix_basis @ Matrix.Rotation(math.radians(180.0), 4, 'X')
main_e.matrix_basis = main_e.matrix_basis @ Matrix.Rotation(math.radians(STOW), 4, 'X')
bpy.context.view_layer.update()
empty("Lane_Bow_0", (0, 38.0, Z_TANK), ROOT)
empty("Lane_Bow_1", (0, HY, Z_TANK), ROOT)
empty("Lane_Bow_4", (0, 70.0, -1.8), ROOT)

# ------------------------------------------------------------------ stern door (spec 7)
se = empty("Stern_Cover_1", (0, Y_STERN, 0.2), ROOT)
se["open_deg"], se["rate"] = 105.0, 1.0 / 40.0
sd = Part("Stern_Door")
W, Hd, T = 6.94, 4.17, 0.4
sd.box((0, Y_STERN + T / 2 + 0.005, 0.2 + Hd / 2 + 0.01), (W, T - 0.01, Hd), "M_Hull")
# inner face (the vehicle side): non-skid with traction bars; outer: stiffener grid 6 x 7 (spec 7)
sd.box((0, Y_STERN + T + 0.03, 0.2 + Hd / 2 + 0.01), (W - 0.3, 0.04, Hd - 0.2), "M_TankDeck")
for k in range(7):
    x = -W / 2 + 0.25 + k * (W - 0.5) / 6
    sd.box((x, Y_STERN - 0.07, 0.2 + Hd / 2), (0.14, 0.14, Hd - 0.1), "M_Hull")
for k in range(6):
    z = 0.35 + k * (Hd - 0.3) / 5
    sd.box((0, Y_STERN - 0.06, z), (W - 0.1, 0.12, 0.14), "M_Hull")
for sx in (-2.6, 0.0, 2.6):
    sd.cyl((sx - 0.5, Y_STERN - 0.05, 0.22), (sx + 0.5, Y_STERN - 0.05, 0.22), 0.22, "M_Fit", seg=12)
under(sd.build(parent=ROOT), se)
toe = empty("Lane_Stern_2", (0, Y_STERN, 0.2 + Hd), ROOT)
under(toe, se)
empty("Lane_Stern_0", (0, -34.0, Z_TANK), ROOT)
empty("Lane_Stern_1", (0, Y_STERN, 0.2), ROOT)
empty("Lane_Stern_3", (0, -72.0, 0.0), ROOT)

bpy.data.objects.remove(src, do_unlink=True)
