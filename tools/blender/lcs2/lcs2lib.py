# Shared helpers for the LCS 2 build scripts. All inputs are in spec (Godot) coords:
# metres, +Y up, bow toward -Z, starboard +X. Blender object space is (x, -z, y).
import bpy, bmesh, math
from mathutils import Vector, Matrix

def G(x, y=None, z=None):
    if y is None:
        x, y, z = x
    return Vector((x, -z, y))

def coll(name):
    c = bpy.data.collections.get(name)
    if c is None:
        c = bpy.data.collections.new(name)
        bpy.context.scene.collection.children.link(c)
    return c

def clear(name):
    o = bpy.data.objects.get(name)
    if o:
        for ch in list(o.children):
            clear(ch.name)
        me = o.data if o.type == 'MESH' else None
        bpy.data.objects.remove(o, do_unlink=True)
        if me and me.users == 0:
            bpy.data.meshes.remove(me)

def mat(name):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.use_nodes = True
    return m


class Part:
    """Accumulates geometry (spec coords) with per-face material names, then becomes one object."""

    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()
        self.mats = []
        self.smooth_faces = set()

    def _mi(self, m):
        if m not in self.mats:
            self.mats.append(m)
        return self.mats.index(m)

    def v(self, p):
        return self.bm.verts.new(G(p))

    def face(self, pts, m, smooth=False):
        vs = [self.v(p) for p in pts]
        f = self.bm.faces.new(vs)
        f.material_index = self._mi(m)
        f.smooth = smooth
        return f

    # --- building blocks (each is a properly closed, shaped part, not a stand-in) ---
    def box(self, c, s, m, yaw=0.0, pitch=0.0, roll=0.0, chamfer=0.0):
        """Oriented box centre c, size s=(sx,sy,sz); rotations in degrees (yaw about +Y clockwise from above,
        pitch nose-up about X, roll about Z). chamfer>0 cuts the 4 long vertical-ish edges."""
        sx, sy, sz = s[0] / 2, s[1] / 2, s[2] / 2
        R = rot(yaw, pitch, roll)
        if chamfer > 0:
            ch = min(chamfer, sx * 0.9, sz * 0.9)
            ring = [(-sx + ch, -sz), (sx - ch, -sz), (sx, -sz + ch), (sx, sz - ch), (sx - ch, sz), (-sx + ch, sz), (-sx, sz - ch), (-sx, -sz + ch)]
        else:
            ring = [(-sx, -sz), (sx, -sz), (sx, sz), (-sx, sz)]
        c = Vector(c)
        bot = [c + R @ Vector((x, -sy, z)) for x, z in ring]
        top = [c + R @ Vector((x, sy, z)) for x, z in ring]
        self.prism(bot, top, m)

    def prism(self, bot, top, m, smooth=False, cap=True):
        n = len(bot)
        vb = [self.v(p) for p in bot]
        vt = [self.v(p) for p in top]
        mi = self._mi(m)
        for i in range(n):
            j = (i + 1) % n
            f = self.bm.faces.new((vb[i], vb[j], vt[j], vt[i]))
            f.material_index = mi
            f.smooth = smooth
        if cap:
            for ring in (list(reversed(vb)), vt):
                f = self.bm.faces.new(ring)
                f.material_index = mi

    def cyl(self, p0, p1, r0, m, r1=None, seg=12, smooth=True, cap0=True, cap1=True):
        r1 = r0 if r1 is None else r1
        p0, p1 = Vector(p0), Vector(p1)
        axis = (p1 - p0).normalized()
        a = axis.orthogonal().normalized()
        b = axis.cross(a).normalized()
        vb, vt = [], []
        for i in range(seg):
            t = 2 * math.pi * i / seg
            d = a * math.cos(t) + b * math.sin(t)
            vb.append(self.v(p0 + d * r0))
            vt.append(self.v(p1 + d * r1))
        mi = self._mi(m)
        for i in range(seg):
            j = (i + 1) % seg
            f = self.bm.faces.new((vb[i], vb[j], vt[j], vt[i]))
            f.material_index = mi
            f.smooth = smooth
        if cap0 and r0 > 0:
            f = self.bm.faces.new(list(reversed(vb))); f.material_index = mi
        if cap1 and r1 > 0:
            f = self.bm.faces.new(vt); f.material_index = mi

    def tube(self, pts, r, m, seg=6):
        for a, b in zip(pts[:-1], pts[1:]):
            self.cyl(a, b, r, m, seg=seg, smooth=True, cap0=False, cap1=False)

    def dome(self, c, r, m, h=None, seg=24, rings=8, base_y=0.0):
        """Spherical cap: centre c of the sphere, cut at height base_y below the centre (negative)."""
        c = Vector(c)
        h = r if h is None else h
        lat0 = math.asin(max(-1.0, min(1.0, base_y / r)))
        rows = []
        for k in range(rings + 1):
            lat = lat0 + (math.pi / 2 - lat0) * k / rings
            if k == rings:
                rows.append([self.v(c + Vector((0, r, 0)))])
                break
            rr = r * math.cos(lat)
            y = r * math.sin(lat)
            rows.append([self.v(c + Vector((rr * math.cos(2 * math.pi * i / seg), y, rr * math.sin(2 * math.pi * i / seg)))) for i in range(seg)])
        mi = self._mi(m)
        for k in range(len(rows) - 1):
            a, b = rows[k], rows[k + 1]
            for i in range(seg):
                j = (i + 1) % seg
                if len(b) == 1:
                    f = self.bm.faces.new((a[j], a[i], b[0]))
                else:
                    f = self.bm.faces.new((a[j], a[i], b[i], b[j]))
                f.material_index = mi
                f.smooth = True
        f = self.bm.faces.new(rows[0]); f.material_index = mi

    def loft_rings(self, rings, m, cap0=True, cap1=True, smooth=False):
        """rings: list of lists of 3D points (equal counts), closed loops."""
        vr = [[self.v(p) for p in r] for r in rings]
        n = len(vr[0])
        mi = self._mi(m)
        for a, b in zip(vr[:-1], vr[1:]):
            for i in range(n):
                j = (i + 1) % n
                f = self.bm.faces.new((a[i], a[j], b[j], b[i]))
                f.material_index = mi
                f.smooth = smooth
        if cap0:
            f = self.bm.faces.new(list(reversed(vr[0]))); f.material_index = mi
        if cap1:
            f = self.bm.faces.new(vr[-1]); f.material_index = mi

    def build(self, parent=None, pivot=(0, 0, 0), collection="LCS2_build", recalc=True, weld=0.0):
        clear(self.name)
        bm = self.bm
        if weld > 0:
            bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=weld)
        if recalc:
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        piv = G(pivot)
        bmesh.ops.translate(bm, verts=bm.verts, vec=-piv)
        me = bpy.data.meshes.new(self.name)
        bm.to_mesh(me)
        bm.free()
        for mname in self.mats:
            me.materials.append(mat(mname))
        ob = bpy.data.objects.new(self.name, me)
        coll(collection).objects.link(ob)
        if parent is not None:
            ob.parent = parent
            ob.location = piv - parent.matrix_world.translation
        else:
            ob.location = piv
        bpy.context.view_layer.update()
        return ob


def build_hinged(part, parent, pivot, R, collection="LCS2_build"):
    """Build a Part whose own frame is rotated by spec rotation R (3x3) about pivot: the object becomes a hinge
    node (origin on the hinge, local axes along the part), so the rig can turn it about its local X."""
    C = Matrix(((1, 0, 0), (0, 0, -1), (0, 1, 0)))
    Mb = C @ R @ C.inverted()
    clear(part.name)
    bm = part.bm
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    piv = G(pivot)
    bmesh.ops.translate(bm, verts=bm.verts, vec=-piv)
    bmesh.ops.transform(bm, matrix=Mb.inverted().to_4x4(), verts=bm.verts)
    me = bpy.data.meshes.new(part.name)
    bm.to_mesh(me)
    bm.free()
    for mname in part.mats:
        me.materials.append(mat(mname))
    ob = bpy.data.objects.new(part.name, me)
    coll(collection).objects.link(ob)
    ob.rotation_mode = 'QUATERNION'
    ob.rotation_quaternion = Mb.to_quaternion()
    ob.parent = parent
    ob.location = piv - parent.matrix_world.translation
    bpy.context.view_layer.update()
    return ob


def empty(name, pivot, parent=None, collection="LCS2_build"):
    clear(name)
    e = bpy.data.objects.new(name, None)
    e.empty_display_size = 0.5
    coll(collection).objects.link(e)
    piv = G(pivot)
    if parent is not None:
        e.parent = parent
        e.location = piv - parent.matrix_world.translation
    else:
        e.location = piv
    bpy.context.view_layer.update()
    return e


def rot(yaw=0.0, pitch=0.0, roll=0.0):
    """Rotation in spec space: yaw clockwise from above (about -Y), pitch nose-up for a -Z pointing part
    (about +X), roll about Z. Applied roll, then pitch, then yaw."""
    Ry = Matrix.Rotation(math.radians(-yaw), 3, 'Y')
    Rx = Matrix.Rotation(math.radians(pitch), 3, 'X')
    Rz = Matrix.Rotation(math.radians(roll), 3, 'Z')
    return Ry @ Rx @ Rz


def xf(points, origin, yaw=0.0, pitch=0.0, roll=0.0):
    """Transform local spec-space points (around 0) by rotation then move to origin."""
    R = rot(yaw, pitch, roll)
    o = Vector(origin)
    return [o + R @ Vector(p) for p in points]
