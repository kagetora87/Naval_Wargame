# Shared helpers for the swappable mount modules (docs/specs/mount_modules_spec.md, docs/workflows/mount-modules.md).
# Module frame: metres, origin = centre of the base ring on the deck, +Y = stowed heading, +X starboard, +Z up.
# Root empty "MOUNT" -> "MOUNT_Train" -> "MOUNT_Elev" -> "MOUNT_Muzzle_NN"; the game renames MOUNT to the socket's mount name.
# Part / empty / mat / rotm are the DDG-51 helpers (tools/blender/ddg51/ddglib.py) plus explicit-UV faces.
import bpy, bmesh, math, json
import numpy as np
from mathutils import Vector, Matrix

COLL = "Mount_build"


# ------------------------------------------------------------------ Blender helpers
def coll(name=COLL):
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


def rotm(yaw=0.0, pitch=0.0, roll=0.0):
    """yaw: clockwise from above (deg, 0 = bow); pitch: nose up about X; roll about Y. Applied roll, pitch, yaw."""
    return (Matrix.Rotation(math.radians(-yaw), 3, 'Z') @ Matrix.Rotation(math.radians(pitch), 3, 'X')
            @ Matrix.Rotation(math.radians(roll), 3, 'Y'))


class Part:
    """Accumulates closed, shaped geometry with per-face material names, then becomes one object."""

    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()
        self.mats = []

    def _mi(self, m):
        if m not in self.mats:
            self.mats.append(m)
        return self.mats.index(m)

    def v(self, p):
        return self.bm.verts.new(Vector(p))

    def face(self, pts, m, smooth=False):
        f = self.bm.faces.new([self.v(p) for p in pts])
        f.material_index = self._mi(m); f.smooth = smooth
        return f

    def rings(self, rings, m, closed=True, cap0=True, cap1=True, smooth=False):
        """Loft through rings (lists of 3D points, equal counts)."""
        vr = [[self.v(p) for p in r] for r in rings]
        n = len(vr[0]); mi = self._mi(m)
        rng = range(n) if closed else range(n - 1)
        for a, b in zip(vr[:-1], vr[1:]):
            for i in rng:
                j = (i + 1) % n
                f = self.bm.faces.new((a[i], a[j], b[j], b[i]))
                f.material_index = mi; f.smooth = smooth
        if closed and cap0:
            f = self.bm.faces.new(list(reversed(vr[0]))); f.material_index = mi
        if closed and cap1:
            f = self.bm.faces.new(vr[-1]); f.material_index = mi
        return vr

    def box(self, c, s, m, yaw=0.0, pitch=0.0, roll=0.0, bevel=0.0, taper=(1.0, 1.0)):
        """Oriented block, size s = (sx, sy, sz); bevel > 0 chamfers the 4 edges running along Y;
        taper scales the top (+Z) face in x, y."""
        sx, sy, sz = s[0] / 2, s[1] / 2, s[2] / 2
        R = rotm(yaw, pitch, roll); c = Vector(c)
        if bevel > 0:
            b = min(bevel, sx * 0.9, sz * 0.9)
            ring = [(-sx + b, -sz), (sx - b, -sz), (sx, -sz + b), (sx, sz - b), (sx - b, sz), (-sx + b, sz), (-sx, sz - b), (-sx, -sz + b)]
        else:
            ring = [(-sx, -sz), (sx, -sz), (sx, sz), (-sx, sz)]
        tx, ty = taper

        def pt(x, y, z):
            k = (z + sz) / (2 * sz) if sz > 0 else 0
            sxk = 1 + (tx - 1) * k; syk = 1 + (ty - 1) * k
            return c + R @ Vector((x * sxk, y * syk, z))
        self.rings([[pt(x, -sy, z) for x, z in ring], [pt(x, sy, z) for x, z in ring]], m)

    def prism(self, poly, z0, z1, m, lean=0.0, smooth=False):
        """Vertical prism from a convex plan polygon (CCW from above), top inset by tan(lean) * height."""
        top = offset_poly(poly, math.tan(math.radians(lean)) * (z1 - z0))
        self.rings([[(x, y, z0) for x, y in poly], [(x, y, z1) for x, y in top]], m, smooth=smooth)

    def cyl(self, p0, p1, r0, m, r1=None, seg=16, smooth=True, cap0=True, cap1=True):
        r1 = r0 if r1 is None else r1
        p0, p1 = Vector(p0), Vector(p1)
        axis = (p1 - p0).normalized()
        a = axis.orthogonal().normalized(); b = axis.cross(a).normalized()
        ring0 = [p0 + (a * math.cos(2 * math.pi * i / seg) + b * math.sin(2 * math.pi * i / seg)) * r0 for i in range(seg)]
        ring1 = [p1 + (a * math.cos(2 * math.pi * i / seg) + b * math.sin(2 * math.pi * i / seg)) * r1 for i in range(seg)]
        vr = self.rings([ring0, ring1], m, closed=True, cap0=False, cap1=False, smooth=smooth)
        mi = self._mi(m)
        if cap0 and r0 > 0:
            f = self.bm.faces.new(list(reversed(vr[0]))); f.material_index = mi
        if cap1 and r1 > 0:
            f = self.bm.faces.new(vr[1]); f.material_index = mi

    def lathe(self, prof, c, m, seg=24, axis='Z', smooth=True, yaw=0.0, pitch=0.0):
        """Surface of revolution: prof = [(r, h)] from bottom to top; open ends at r = 0 collapse to a pole."""
        R = rotm(yaw, pitch); c = Vector(c)
        rings = []
        for r, h in prof:
            ring = []
            for i in range(seg):
                t = 2 * math.pi * i / seg
                p = Vector((r * math.cos(t), r * math.sin(t), h)) if axis == 'Z' else Vector((r * math.cos(t), h, r * math.sin(t)))
                ring.append(c + R @ p)
            rings.append(ring)
        vr = self.rings(rings, m, closed=True, cap0=prof[0][0] > 0, cap1=prof[-1][0] > 0, smooth=smooth)
        return vr

    def tube(self, pts, r, m, seg=6):
        for a, b in zip(pts[:-1], pts[1:]):
            self.cyl(a, b, r, m, seg=seg, cap0=False, cap1=False)

    def dome(self, c, r, h, m, seg=24, rings=7, skirt=0.0):
        """Radome: short cylinder skirt (height skirt) under a half-ellipsoid of height h."""
        prof = [(r, -skirt)] if skirt > 0 else []
        for k in range(rings + 1):
            a = (math.pi / 2) * k / rings
            prof.append((r * math.cos(a) if k < rings else 0.0, h * math.sin(a)))
        self.lathe(prof, c, m, seg=seg)

    def build(self, parent=None, pivot=(0, 0, 0), weld=0.0, recalc=True):
        clear(self.name)
        bm = self.bm
        if weld > 0:
            bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=weld)
        if recalc:
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        piv = Vector(pivot)
        bmesh.ops.translate(bm, verts=bm.verts, vec=-piv)
        me = bpy.data.meshes.new(self.name)
        bm.to_mesh(me); bm.free()
        for mname in self.mats:
            me.materials.append(mat(mname))
        ob = bpy.data.objects.new(self.name, me)
        coll().objects.link(ob)
        if parent is not None:
            ob.parent = parent
            ob.location = piv - parent.matrix_world.translation
        else:
            ob.location = piv
        bpy.context.view_layer.update()
        return ob


def empty(name, pivot, parent=None, rot=None):
    clear(name)
    e = bpy.data.objects.new(name, None)
    e.empty_display_size = 0.5
    coll().objects.link(e)
    piv = Vector(pivot)
    if parent is not None:
        e.parent = parent
        e.location = piv - parent.matrix_world.translation
    else:
        e.location = piv
    if rot is not None:
        e.rotation_mode = 'QUATERNION'
        e.rotation_quaternion = rot.to_quaternion()
    bpy.context.view_layer.update()
    return e



# ------------------------------------------------------------------ mount extras
def _uv_layer(part):
    lay = part.bm.loops.layers.uv.get("UVMap")
    return lay if lay is not None else part.bm.loops.layers.uv.new("UVMap")


def face_uv(part, pts, uvs, m):
    """One face with explicit UVs (finish.py keeps them for materials in EXPLICIT mode: placards, cell faces, doors)."""
    lay = _uv_layer(part)
    f = part.bm.faces.new([part.v(p) for p in pts])
    f.material_index = part._mi(m)
    for l, uv in zip(f.loops, uvs):
        l[lay].uv = uv
    return f


def plate_uv(part, c, ax_u, ax_v, w, h, t, m, m_edge=None):
    """Thin rectangular plate centred at c, face normal = ax_u x ax_v, with the front face mapped 0..1 (u along ax_u)."""
    c = Vector(c); u = Vector(ax_u).normalized(); v = Vector(ax_v).normalized(); n = u.cross(v).normalized()
    hw, hh = w / 2, h / 2
    f = [c + n * t / 2 + u * x + v * y for x, y in ((-hw, -hh), (hw, -hh), (hw, hh), (-hw, hh))]
    b = [c - n * t / 2 + u * x + v * y for x, y in ((-hw, -hh), (hw, -hh), (hw, hh), (-hw, hh))]
    face_uv(part, f, [(0, 0), (1, 0), (1, 1), (0, 1)], m)
    me = m_edge or "M_Paint"
    part.face(list(reversed(b)), me)
    for i in range(4):
        j = (i + 1) % 4
        part.face([b[i], b[j], f[j], f[i]], me)


def sect_loft(part, sect, y0, y1, m, cx=0.0, cz=0.0, n=2, smooth=False, scale1=1.0):
    """Prism of a cross-section sect [(x, z)] (CCW seen from +Y) lofted along Y from y0 to y1, capped."""
    rings = []
    for k in range(n):
        t = k / (n - 1); y = y0 + (y1 - y0) * t; s = 1 + (scale1 - 1) * t
        rings.append([(cx + x * s, y, cz + z * s) for x, z in sect])
    return part.rings(rings, m, smooth=smooth)


def chamfer_rect(w, h, c_top, r_bot=0.0, seg=4):
    """Section w x h centred on 0: top corners cut by c_top at 45 deg, bottom corners rounded with r_bot. CCW from +Y."""
    hw, hh = w / 2, h / 2
    pts = []
    # bottom right rounded corner, going CCW (x right, z up seen from +Y looking along -Y means x mirrored; keep consistent)
    if r_bot > 0:
        for i in range(seg + 1):
            a = -math.pi / 2 + (math.pi / 2) * i / seg
            pts.append((hw - r_bot + r_bot * math.cos(a), -hh + r_bot + r_bot * math.sin(a)))
    else:
        pts.append((hw, -hh))
    pts += [(hw, hh - c_top), (hw - c_top, hh), (-hw + c_top, hh), (-hw, hh - c_top)]
    if r_bot > 0:
        for i in range(seg + 1):
            a = math.pi + (math.pi / 2) * i / seg
            pts.append((-hw + r_bot + r_bot * math.cos(a), -hh + r_bot + r_bot * math.sin(a)))
    else:
        pts.append((-hw, -hh))
    return pts


def fillet(pts, r, seg=3, skip=()):
    """Rounds every corner of a closed 2D polygon with radius r (clamped to 0.45 of the shorter side); corners in skip stay sharp."""
    out = []
    n = len(pts)
    for i in range(n):
        p = Vector((*pts[i], 0)); a = Vector((*pts[i - 1], 0)); b = Vector((*pts[(i + 1) % n], 0))
        da, db = (a - p), (b - p)
        la, lb = da.length, db.length
        if i in skip or la < 1e-6 or lb < 1e-6:
            out.append(tuple(pts[i])); continue
        da.normalize(); db.normalize()
        ang = math.acos(max(-1.0, min(1.0, da.dot(db))))
        if ang > math.radians(175):
            out.append(tuple(pts[i])); continue
        ri = r[i] if isinstance(r, (list, tuple)) else r
        d = min(ri / math.tan(ang / 2), 0.45 * la, 0.45 * lb)
        rr = d * math.tan(ang / 2)
        p0 = p + da * d; p1 = p + db * d
        bis = (da + db).normalized()
        cen = p + bis * (rr / math.sin(ang / 2))
        a0 = math.atan2(p0.y - cen.y, p0.x - cen.x); a1 = math.atan2(p1.y - cen.y, p1.x - cen.x)
        da_ = a1 - a0
        while da_ > math.pi: da_ -= 2 * math.pi
        while da_ < -math.pi: da_ += 2 * math.pi
        for k in range(seg + 1):
            t = a0 + da_ * k / seg
            out.append((cen.x + rr * math.cos(t), cen.y + rr * math.sin(t)))
    return out


def smooth_path(pts, sub=6):
    """Catmull-Rom path through pts with sub segments per span (cables, hoses): smooth bends, both ends kept."""
    P = [Vector(p) for p in pts]
    P = [P[0] * 2 - P[1]] + P + [P[-1] * 2 - P[-2]]
    out = []
    for i in range(1, len(P) - 2):
        p0, p1, p2, p3 = P[i - 1], P[i], P[i + 1], P[i + 2]
        for k in range(sub):
            t = k / sub
            out.append(tuple(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t ** 3)))
    out.append(tuple(P[-2]))
    return out


def bolt_ring(part, c, axis, rad, n, r_bolt, h, m="M_Paint", phase=0.5, seg=6):
    """n hex bolt heads of radius r_bolt and height h on a circle of radius rad around c, standing along axis."""
    c = Vector(c); ax = Vector(axis).normalized()
    a = ax.orthogonal().normalized(); b = ax.cross(a).normalized()
    for k in range(n):
        t = 2 * math.pi * (k + phase) / n
        p = c + (a * math.cos(t) + b * math.sin(t)) * rad
        part.cyl(p, p + ax * h, r_bolt, m, seg=seg, smooth=False)


FINE = []


def fine(ob):
    """Mark an object as fine detail: renamed Fine_<name> at the end (hidden beyond 450 m, no shadows in game)."""
    FINE.append(ob.name)
    return ob


def root():
    o = bpy.data.objects.get("MOUNT")
    if o is None:
        o = bpy.data.objects.new("MOUNT", None)
        coll().objects.link(o)
    return o


# ------------------------------------------------------------------ for ship builders: sockets and module previews
MOUNTS_DIR = __import__("os").path.dirname(__import__("os").path.abspath(__file__))


def socket(name, base, kind, yaw=0.0, parent=None, preview=True):
    """Socket empty `Socket_<name>` for a ship model: origin = module base centre on the deck, turned `yaw` degrees
    clockwise from the bow (the mount's stowed heading). Its custom property `mount` names the module kind; the game
    fits the module there (ships/mounts/MountModules.cs). With preview, the module's built objects are appended under
    the socket with the game's names (`<name>_Train`...) and tagged `module_preview`, so the ship's sweep check and
    renders see the real mount; the ship's finish step deletes them before export (see remove_previews)."""
    s = bpy.data.objects.new("Socket_" + name, None)
    s.empty_display_size = 0.6
    (parent.users_collection[0] if parent is not None else bpy.context.scene.collection).objects.link(s)
    s["mount"] = kind
    if parent is not None:
        s.parent = parent
    s.location = Vector(base) - (parent.matrix_world.translation if parent is not None else Vector())
    s.rotation_mode = 'XYZ'
    s.rotation_euler = (0, 0, -math.radians(yaw))
    bpy.context.view_layer.update()
    if preview:
        fit_preview(s, kind, name)
    return s


def fit_preview(sock, kind, name):
    import os
    path = os.path.join(MOUNTS_DIR, "out", kind, kind + ".blend")
    if not os.path.exists(path):
        # modules made elsewhere (Gemini) have no Blender build: preview the installed glTF instead
        gl = os.path.join(MOUNTS_DIR, "..", "..", "..", "assets", "mounts", kind, kind + ".gltf")
        if os.path.exists(gl):
            fit_preview_gltf(sock, kind, name, gl)
        else:
            print("socket preview: no module for kind", kind)
        return
    with bpy.data.libraries.load(path, link=False) as (src, dst):
        dst.objects = list(src.objects)
    objs = [o for o in dst.objects if o is not None]
    new = {}
    for o in objs:
        o.name = o.name.replace("MOUNT", name)
        if o.data is not None:
            o.data = o.data.copy(); o.data.name = o.name
        o["module_preview"] = True
        sock.users_collection[0].objects.link(o)
        new[o.name] = o
    top = [o for o in objs if o.parent is None]
    for o in top:                      # the module root becomes the socket itself
        for c in list(o.children):
            mw = c.matrix_local.copy()
            c.parent = sock
            c.matrix_parent_inverse.identity()
            c.matrix_local = mw
        bpy.data.objects.remove(o, do_unlink=True)
    bpy.context.view_layer.update()


def fit_preview_gltf(sock, kind, name, path):
    """Import an installed module glTF under the socket (Y-up glTF -> Blender Z-up handled by the importer); every
    object is tagged module_preview and renamed MOUNT -> name like fit_preview."""
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=path)
    objs = [o for o in bpy.data.objects if o not in before]
    for o in objs:
        o.name = o.name.replace("MOUNT", name)
        o["module_preview"] = True
        for c in list(o.users_collection):
            c.objects.unlink(o)
        sock.users_collection[0].objects.link(o)
    for o in [o for o in objs if o.parent is None]:
        mw = o.matrix_world.copy()
        o.parent = sock
        o.matrix_parent_inverse.identity()
        o.matrix_local = mw
    bpy.context.view_layer.update()
    print("socket preview:", kind, "from glTF,", len(objs), "objects")


def remove_previews():
    for o in [o for o in bpy.data.objects if o.get("module_preview")]:
        bpy.data.objects.remove(o, do_unlink=True)
