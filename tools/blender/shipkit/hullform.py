# Shared ship kit: hull from a station table, and the running gear every hull carries (docs/workflows/ship-kit.md).
# Coordinates: +Y bow, +X starboard, +Z up, Z = 0 design waterline, origin amidships.
#
#   H = StationHull(ST, boot=0.8, deck=lambda y: ..., bulwark=1.0, transom_rake=8.0)
#       ST = [(y, half-breadth at the waterline, half-breadth at the deck edge, keel z), ...] stern -> bow,
#       read off the reference profile / plan (spec). Values between stations are PCHIP-smooth (no overshoot).
#   hull = H.build(root)                     # "Hull" object: one constant-topology loft, raked transom, thin stem bar
#   propeller("Prop_S", hub, 2.6, side=1)    # rigged "<name>_Rot" (ModelRig spins it)
#   rudder("Rudder_S", stock, chord=4.0, span=4.0, side=1)
#   bilge_keels(H, -30, 20); skeg(H, -40, -70, depth=3.0); shaft(H, x, y0, hub)
# The section and running gear code is the T-AOE-6 hull (tools/blender/taoe/build_hull.py) with its numbers made
# arguments; the T-AOE keeps its own stepped-bulwark section.
import math
import numpy as np
from mathutils import Vector
from .geo import Part, empty, pchip, root


class StationHull:
    NB = 9                # bottom points: keel .. waterline
    NS = 9                # side points: boot top .. deck edge (or bulwark top)

    def __init__(self, stations, deck, boot=0.8, bulwark=0.0, bulwark_t=0.2, transom_rake=8.0, flare_from=None,
                 bilge=(4.0, 2.0, 2.4), deck_camber=0.0):
        """stations: [(y, hb_wl, hb_deck, keel_z)]; deck(y) -> deck-edge height; bulwark: height above the deck edge
        (0 = none); flare_from: Y forward of which the side flares concave (None = straight sides); bilge: section
        exponent amidships / at the bow / at the stern (higher = boxier)."""
        c = list(zip(*stations))
        self.y_stern, self.y_bow = c[0][0], c[0][-1]
        self._lo, self._de, self._keel = (pchip(c[0], col) for col in c[1:4])
        self.deck, self.boot, self.bulwark, self.bw = deck, boot, bulwark, bulwark_t
        self.rake = math.tan(math.radians(transom_rake))
        self.flare_from, self.bilge, self.camber = flare_from, bilge, deck_camber
        self.stem_wl = next((y for y, lo, de, kz in stations if lo <= 0.1 and y > 0), self.y_bow)

    def hb_lo(self, y):
        return float(self._lo(y))

    def hb_de(self, y):
        return float(self._de(y))

    def keel_z(self, y):
        return float(self._keel(y))

    def top_z(self, y):
        return self.deck(y) + self.bulwark

    def transom_y(self, z):
        return self.y_stern + (self.deck(self.y_stern) - z) * self.rake

    def side_x(self, y, z):
        w, d = self.hb_lo(y), self.hb_de(y)
        z1 = max(self.deck(y), 1.0)
        t = min(1.0, max(0.0, z / z1))
        k = 0.0 if self.flare_from is None else min(1.0, max(0.0, (y - self.flare_from) / 20.0))
        return w + (d - w) * ((1 - k) * t + k * t ** 1.5)

    def section(self, y):
        """Half section (x >= 0): keel round the bilge to the waterline, boot-top line, up the side to the deck edge
        (and bulwark top, cap, inner face), deck to the centre. Constant point count."""
        NB, NS = self.NB, self.NS
        zb, dz = self.keel_z(y), self.deck(y)
        zt = self.top_z(y)
        pts = []
        if zb < -0.05:
            hw = max(0.05, self.hb_lo(y))
            mid, bow, stern = self.bilge
            span = max(1.0, self.y_bow * 0.6)
            if y > 0.25 * self.y_bow:
                p = mid + (bow - mid) * min(1.0, (y - 0.25 * self.y_bow) / span)
            elif y < 0.45 * self.y_stern:
                p = mid + (stern - mid) * min(1.0, (0.45 * self.y_stern - y) / max(1.0, -0.45 * self.y_stern))
            else:
                p = mid
            e = 2.0 / p
            for k in range(NB):
                t = (math.pi / 2) * k / (NB - 1)
                pts.append((hw * max(0.0, math.sin(t)) ** e, zb * max(0.0, math.cos(t)) ** e))
            z0 = 0.0
        else:
            for k in range(NB):
                pts.append((0.06 * k / (NB - 1), zb + 0.02 * k / (NB - 1)))
            z0 = zb + 0.02
        zs = [self.boot] if z0 < self.boot - 0.1 else []
        za = zs[0] if zs else z0
        n_rest = NS - len(zs)
        zs += [za + (zt - za) * k / n_rest for k in range(1, n_rest + 1)]
        for z in zs:
            if zb >= -0.05:
                t = (z - z0) / max(0.05, zt - z0)
                x = pts[NB - 1][0] + (self.hb_de(y) - pts[NB - 1][0]) * t ** 1.5
            else:
                x = self.side_x(y, min(z, dz)) if z <= dz else self.hb_de(y)
            pts.append((max(0.03, x), z))
        hd = pts[-1][0]
        if self.bulwark > 0:
            xi = max(0.02, hd - self.bw)
            pts.append((xi, zt))
            pts.append((xi, dz + 0.02))
        else:
            xi = hd * 0.995
            pts.append((xi, dz))
            pts.append((xi * 0.99, dz))
        pts.append((xi * 0.985, dz))
        pts.append((xi * 0.5, dz + self.camber * 0.75))
        pts.append((0.0, dz + self.camber))
        return pts

    def hull_hb(self, y, z):
        s = self.section(y)
        n = self.NB + self.NS
        for (x0, z0), (x1, z1) in zip(s[:n - 1], s[1:n]):
            if z0 <= z <= z1 and z1 > z0:
                return x0 + (x1 - x0) * (z - z0) / (z1 - z0)
        return s[n - 1][0]

    def bot_z(self, x, y):
        """Hull bottom z at |x|, 0.1 m into the plating (for appendages)."""
        s = self.section(y)
        ax = abs(x)
        for (x0, z0), (x1, z1) in zip(s[:self.NB], s[1:self.NB]):
            if x0 <= ax <= x1 and x1 > x0:
                return z0 + (z1 - z0) * (ax - x0) / (x1 - x0) + 0.1
        return s[self.NB - 1][1]

    def stations(self, extra=()):
        L = self.y_bow - self.y_stern
        ys = list(np.linspace(self.y_stern + 0.4, self.y_bow - 0.05, int(L / 2.0) + 1))
        ys += list(np.linspace(self.y_bow - 0.12 * L, self.y_bow - 0.05, 14))          # finer at the bow
        ys += [self.stem_wl - 0.05, self.stem_wl + 0.05] + list(extra)
        return sorted(set(round(y, 3) for y in ys if self.y_stern + 0.05 < y < self.y_bow))

    def full_ring(self, y, transom=False):
        half = self.section(y)
        full = half + [(-x, z) for x, z in reversed(half[1:-1])]
        if transom:
            return [(x, self.transom_y(z), z) for x, z in full]
        return [(x, y, z) for x, z in full]

    def build(self, parent=None, name="Hull", extra_stations=(), m="M_Hull"):
        p = Part(name)
        st = [y for y in self.stations(extra_stations) if y > self.y_stern + 0.5]
        p.rings([self.full_ring(self.y_stern + 0.4, True)] + [self.full_ring(y) for y in st], m, smooth=True)
        return p.build(parent=parent or root(), weld=0.002)


# ------------------------------------------------------------------ running gear
def propeller(name, hub, R, side=1, blades=5, parent=None, m="M_Bronze"):
    """Fixed-pitch propeller on a hub at `hub` (shaft along Y), radius R; rigged as <name>_Rot."""
    hub = Vector(hub)
    piv = empty(name + "_Rot", hub, parent or root())
    p = Part(name + "_Blades")
    k_ = R / 3.2
    p.lathe([(0.0, 1.1 * k_), (0.55 * k_, 1.0 * k_), (0.62 * k_, 0.0), (0.55 * k_, -0.8 * k_), (0.32 * k_, -1.3 * k_), (0.0, -1.5 * k_)],
            hub, m, seg=20, axis='Y')
    for b in range(blades):
        a0 = 2 * math.pi * b / blades
        rows = []
        for k in range(9):
            r = 0.6 * k_ + (R - 0.6 * k_) * k / 8
            w = (1.15 * math.sin(math.pi * (0.12 + 0.82 * k / 8)) + 0.1) * k_ * 5 / blades
            pitch = math.radians(38 - 14 * k / 8)
            skew = 0.3 * (k / 8) ** 2
            row = []
            for sd in (-1, -0.33, 0.33, 1):
                ang = a0 + side * (sd * w / r * math.cos(pitch) + skew)
                row.append((hub.x + r * math.cos(ang), hub.y + sd * w * math.sin(pitch) + 0.08 * k_ * (1 - sd * sd),
                            hub.z + r * math.sin(ang)))
            rows.append(row)
        for r0, r1 in zip(rows[:-1], rows[1:]):
            for i in range(3):
                p.face([r0[i], r0[i + 1], r1[i + 1], r1[i]], m, smooth=True)
                p.face([r1[i], r1[i + 1], r0[i + 1], r0[i]], m, smooth=True)
    p.build(parent=piv, pivot=hub, recalc=False)
    return piv


def rudder(name, stock, chord, span, side=1, thick=0.11, parent=None, m="M_Antifoul"):
    """Spade rudder hung from `stock` (top of the stock on the hull bottom); empty <name> is the turning pivot."""
    stock = Vector(stock)
    piv = empty(name, stock, parent or root())
    p = Part(name + "_Blade")
    rp = []
    ztop = stock.z - 0.2
    for z, ch in ((ztop, chord), (ztop - span * 0.55, chord * 0.96), (ztop - span, chord * 0.86)):
        y0 = stock.y + 0.24 * chord
        th = thick * chord
        rp.append([(stock.x + xx * th, y0 - ch * u, z) for xx, u in
                   ((0, 0), (0.7, 0.08), (1, 0.3), (0.55, 0.7), (0.05, 1.0), (-0.05, 1.0), (-0.55, 0.7), (-1, 0.3), (-0.7, 0.08))])
    p.rings(rp, m, smooth=True)
    p.cyl(stock + Vector((0, 0, 0.6)), stock - Vector((0, 0, 0.4)), 0.07 * chord, m, seg=12)
    p.build(parent=piv, pivot=stock)
    return piv


def bilge_keels(H, y0, y1, depth=0.6, parent=None, name="Hull_BilgeKeels", m="M_Antifoul"):
    bk = Part(name)
    NB = H.NB
    for s in (-1, 1):
        rings = []
        for y in np.linspace(y0, y1, 12):
            sec = H.section(y)
            p = Vector((sec[NB // 2][0], sec[NB // 2][1]))
            q = Vector((sec[NB // 2 + 1][0], sec[NB // 2 + 1][1]))
            t = (q - p).normalized(); n = Vector((t.y, -t.x))
            if n.x < 0:
                n = -n
            taper = min(1.0, (y - y0) / 6.0, (y1 - y) / 6.0) * depth + 0.03
            a = p + n * -0.1; b = p + n * taper
            rings.append([(s * a.x, y, a.y + 0.04), (s * b.x, y, b.y + 0.04), (s * b.x, y, b.y - 0.04), (s * a.x, y, a.y - 0.04)])
        bk.rings(rings, m)
    return bk.build(parent=parent or root())


def skeg(H, y_fwd, y_aft, depth, thick=0.45, parent=None, name="Hull_Skeg", m="M_Antifoul"):
    """Centre skeg from y_fwd to y_aft, deepest mid-length, below the keel line."""
    sk = Part(name)
    rings = []
    zk = min(H.keel_z(y) for y in np.linspace(y_aft, y_fwd, 8))
    for y in np.linspace(y_fwd, y_aft, 16):
        top = H.bot_z(0.0, y) + 0.2
        f = min(1.0, (y_fwd - y) / max(0.1, y_fwd - y_aft))
        d = 0.3 + depth * math.sin(math.pi * f) ** 0.6
        bot = max(zk - depth, top - d)
        th = thick if f < 0.9 else thick * max(0.25, (1 - f) / 0.1)
        rings.append([(-th, y, top), (th, y, top), (th, y, bot), (-th, y, bot)])
    sk.rings(rings, m)
    return sk.build(parent=parent or root())


def shaft(part, H, x, y0, hub, boss_r=0.9, shaft_r=0.32, m="M_Antifoul"):
    """Propeller shaft from the stern tube at (x, y0) on the hull bottom to the hub, with an A-bracket near the hub."""
    s = 1 if x >= 0 else -1
    hub = Vector(hub)
    p0 = Vector((x, y0, H.bot_z(x, y0) - 0.15)); p1 = hub + Vector((0, 0.9, 0))
    d = (p1 - p0).normalized()
    part.cyl(p0 - d * 0.8, p0 + d * 4.0, boss_r, m, r1=boss_r / 2, seg=16)
    part.cyl(p0, p1, shaft_r, m, seg=14)
    sp = p0.lerp(p1, 0.9)
    part.cyl(sp - d * 1.0, sp + d * 1.0, shaft_r * 1.9, m, seg=16)
    for ax in (s * 2.6, -s * 2.4):
        top = Vector((sp.x + ax, sp.y + 0.3, H.bot_z(sp.x + ax, sp.y + 0.3) + 0.4))
        part.box(sp.lerp(top, 0.5), (0.25, 1.4, (top - sp).length), m,
                 roll=math.degrees(math.atan2(top.x - sp.x, top.z - sp.z)), bevel=0.1)
