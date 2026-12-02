"""Procedural riparian trees: skeletons, LOD chain, GLB export and impostor frames.

    D:/Blender/blender.exe -b --factory-startup -P tools/treegen.py -- [--frames DIR] [--no-render] [model ...]

Run from godot/ after tools/leafatlas.py. Everything is authored here from seeds: no paid add-ons,
no third-party models. Textures come from the CC0 sets in art/source_cc0 via art/tree_tex.

Branches are grown with collision: thick wood first, each new branch steered around what is already
there and tested as capsules against everything but its own joint, then re-aimed, shortened or dropped.
tools/treecheck.py measures the exported meshes independently.

art/trees/<model>.glb   nodes LOD0, LOD1, LOD2, each with a bark and a leaf primitive.
art/trees/index.json    species, nominal height and root reach of every model, read by Forest.cs.
    COLOR_0: R ambient occlusion, G bend weight, B branch phase, A leaf flutter weight
<frames>/<model>/a_ij.png, n_ij.png   hemi-octahedral impostor frames, packed by tools/impostorpack.py

Generator space is z up; GLB files are y up as glTF requires.
"""
import json
import math
import os
import struct
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import treecheck

CELLS = 3                # leaf atlas is a 3 x 3 grid: cells 0-4 sprays, 5-8 clumps
GRID = 8                 # impostor frames per side
FRAME = 192              # impostor frame size in pixels
GOLDEN = math.radians(137.508)
FOOT = -1.3              # trunks start this far below the origin, so a slope can never expose an end

S = dict  # short for the table below

# Per species: the habit every variant shares. limbs, twigs = branches per metre-scaled parent;
# rise = limb angle from the stem at the crown's foot and top; bend = pull up (+) or down (-) per level.
HABITS = {
    'alder':  S(profile='ovate', limbs=26, limb=0.34, rise=(72, 42), twigs=(5, 4), ratio=(0.46, 0.42), bend=(0.16, 0.10, 0.02), curl=(0.09, 0.12, 0.16), out=(0.06, 0.05, 0.03), base=0.16, card=0.95, droop=0.10, cards=2500),
    'birch':  S(profile='ovate', far_cards=1.7, limbs=24, limb=0.31, rise=(58, 30), twigs=(5, 5), ratio=(0.50, 0.46), bend=(0.14, -0.06, -0.32), curl=(0.08, 0.12, 0.14), out=(0.05, 0.04, 0.0), base=0.28, card=0.9, droop=0.45, cards=2500),
    'willow': S(profile='round', limbs=15, limb=0.40, rise=(66, 40), twigs=(5, 5), ratio=(0.6, 1.0), bend=(0.10, -0.22, -1.4), curl=(0.12, 0.12, 0.08), out=(0.08, 0.06, 0.0), base=0.05, card=1.05, droop=0.9, cards=3700),
    'poplar': S(profile='column', fill=1.5, limbs=38, limb=0.26, limb_r=0.72, rise=(62, 30), twigs=(8, 5), ratio=(0.46, 0.42), bend=(0.20, 0.14, 0.05), curl=(0.08, 0.10, 0.14), out=(0.03, 0.03, 0.02), base=0.10, card=0.85, droop=0.05, cards=2300),
    # Spruce for the archipelago's slopes: whorls of near-level limbs that droop at the foot of the crown and turn up toward
    # the leader, short flat sprays, dense dark needles. Forest-grown: live crown from about 20 to 30% of the height.
    'spruce': S(profile='cone', limbs=96, limb=0.25, rise=(100, 62), twigs=(7, 0), ratio=(0.46, 0.36), bend=(-0.06, -0.10, -0.06), curl=(0.05, 0.07, 0.10), out=(0.02, 0.02, 0.0), base=0.10, card=1.45, droop=0.22, cards=4200, far_cards=1.0),     # density from needle cards, not wood: about the broadleaf budget
    'shrub':  S(profile='round', limbs=5, limb=0.34, rise=(56, 34), twigs=(4, 0), ratio=(0.5, 0.5), bend=(0.10, 0.04, 0.0), curl=(0.10, 0.14, 0.16), out=(0.08, 0.05, 0.0), base=0.18, card=0.55, droop=0.15, cards=1000, shrub=True),
}

# height, stems from the ground, trunk radius, then what sets this variant apart. fork = (height
# fraction, leaders, angle from the trunk). lean tips the whole tree over. clear = share of the
# height with no limb on it. Poplars shade out their lower limbs and carry a long bole (0.40 to 0.50),
# silver birch self-prunes high but stays open-crowned and light-demanding (0.36 to 0.46, less on
# multi-stem clumps), alder keeps limbs lower and forks often (0.26 to 0.38). Willow and shrubs branch
# from low down and have no value here.
VARIANTS = {
    'alder_a':  S(clear=0.3, seed=11, height=13.5, stems=1, r0=0.20),
    'alder_b':  S(clear=0.26, seed=23, height=10.5, stems=2, r0=0.13, spread=0.30, cards=2300, card=0.9, base=0.14),
    'alder_c':  S(clear=0.36, seed=29, height=12.0, stems=1, r0=0.17, lean=0.07, limb=0.28, limbs=22, rise=(80, 50), base=0.22, cards=2300),
    'alder_d':  S(clear=0.38, seed=31, height=15.0, stems=1, r0=0.24, fork=(0.38, 2, 24), limb=0.30, limbs=24),
    'birch_a':  S(clear=0.42, seed=37, height=15.0, stems=1, r0=0.16),
    'birch_b':  S(clear=0.36, seed=41, height=10.5, stems=3, r0=0.09, spread=0.32, limbs=18, cards=2300, card=0.85, base=0.22),
    'birch_c':  S(clear=0.38, seed=43, height=13.0, stems=2, r0=0.12, spread=0.22, limbs=20, cards=2300),
    'birch_d':  S(clear=0.46, seed=47, height=16.5, stems=1, r0=0.17, lean=0.06, base=0.36, limb=0.24, rise=(52, 26)),
    'willow_a': S(seed=53, height=12.5, stems=1, r0=0.34, fork=(0.28, 4, 34)),
    'willow_b': S(seed=59, height=10.0, stems=2, r0=0.22, spread=0.30, fork=(0.34, 3, 30), cards=3200),
    'willow_c': S(seed=61, height=13.5, stems=1, r0=0.40, fork=(0.20, 5, 38), limb=0.36),
    'willow_d': S(seed=63, height=9.0, stems=1, r0=0.26, lean=0.20, fork=(0.32, 3, 30), cards=3000),
    'poplar_a': S(clear=0.46, seed=67, height=20.0, stems=1, r0=0.26),
    'poplar_b': S(clear=0.50, seed=69, height=23.0, stems=1, r0=0.29, limb=0.23, rise=(50, 22), limbs=38),
    'poplar_c': S(clear=0.4, seed=73, height=17.0, stems=1, r0=0.28, lean=0.06, limbs=32, limb=0.25),
    'poplar_d': S(clear=0.44, seed=79, height=21.0, stems=1, r0=0.30, limb=0.30, rise=(64, 32), base=0.16, profile='ovate', limbs=30),
    'spruce_a': S(clear=0.17, seed=101, height=22.0, stems=1, r0=0.30, limbs=110),
    'spruce_b': S(clear=0.20, seed=103, height=17.0, stems=1, r0=0.24, limbs=70),
    'spruce_c': S(clear=0.22, seed=107, height=27.0, stems=1, r0=0.36, lean=0.03, limbs=110),
    'spruce_d': S(clear=0.10, seed=109, height=13.0, stems=1, r0=0.19, limbs=62, limb=0.27),     # open-grown, clothed nearly to the ground
    'shrub_a':  S(seed=71, height=3.2, stems=6, r0=0.030, cards=1000),
    'shrub_b':  S(seed=83, height=2.2, stems=5, r0=0.022, cards=700, card=0.5),
    'shrub_c':  S(seed=89, height=2.7, stems=7, r0=0.024, spread=0.5, cards=850),
    'shrub_d':  S(seed=97, height=1.8, stems=4, r0=0.020, spread=0.46, cards=560, card=0.45),
}
MODELS = {k: {**HABITS[k.split('_')[0]], 'species': k.split('_')[0], **v} for k, v in VARIANTS.items()}

# Per LOD: sides by level (0 drops the level), length fraction by level, leaf cards as a share of
# the model's target, card scale, atlas cells to use, folded cards.
LODS = (
    S(sides=(10, 6, 4, 3), segs=(0.6, 0.45, 0.4, 0.5), cards=1.0, scale=0.8, cells=(0, 1, 2, 3, 4), fold=True),
    S(sides=(7, 4, 3, 0), segs=(0.5, 0.4, 0.5, 0.0), cards=0.28, scale=1.6, cells=(5, 6, 7, 8), fold=False),
    S(sides=(6, 3, 0, 0), segs=(0.4, 0.3, 0.0, 0.0), cards=0.10, scale=2.7, cells=(5, 6, 7, 8), fold=False),
)
# Per LOD: rows of the fillet where a branch meets its parent, its width in branch radii, and the
# smallest branch radius that gets one. Thinner wood just starts inside the parent.
SKIRTS = ((3, 1.25, 0.022), (2, 1.1, 0.03), (0, 0.0, 0.0))


def norm(v):
    return v / max(np.linalg.norm(v), 1e-9)


class Stem:
    def __init__(self, level, phase, along0, along_scale):
        self.level, self.phase, self.along0, self.along_scale = level, phase, along0, along_scale
        self.root = False            # a root knuckle
        self.grounded = False        # rises from below ground and carries the flare
        self.parent = None           # the Stem this one leaves
        self.joint = None            # where it leaves it
        self.p, self.r = [], []

    def sample(self, t):
        """Point, tangent and radius a fraction t along the stem."""
        pts = self.p
        f = min(max(t, 0.0), 1.0) * (len(pts) - 1)
        i = min(int(f), len(pts) - 2)
        f -= i
        return pts[i] * (1 - f) + pts[i + 1] * f, norm(pts[i + 1] - pts[i]), self.r[i] * (1 - f) + self.r[i + 1] * f


def crown(profile, t):
    if profile == 'cone':
        # A spruce: the longest limbs at the foot of the live crown, shortening steadily to the leader.
        return max(0.08, (1 - t) ** 0.85) * (0.92 + 0.08 * math.sin(t * 9.0))
    if profile == 'column':
        return 0.75 * (1 - t) ** 0.5 * (0.6 + 0.4 * math.sin(math.pi * min(t * 1.6, 1)))
    if profile == 'round':
        return math.sin(math.pi * (0.18 + 0.72 * t)) ** 0.6
    return math.sin(math.pi * (0.06 + 0.9 * t)) ** 0.8 * (1.08 - 0.5 * t)


# ------------------------------------------------------------------------- collision field
class Field:
    """Every placed stem as capsules, hashed so a new branch only tests what is near it."""
    CELL = 0.7

    def __init__(self):
        self.grid = {}
        self.a, self.b, self.ra, self.rb, self.owner = [], [], [], [], []

    def _cells(self, a, b, pad):
        lo = np.floor((np.minimum(a, b) - pad) / self.CELL).astype(int)
        hi = np.floor((np.maximum(a, b) + pad) / self.CELL).astype(int)
        for x in range(lo[0], hi[0] + 1):
            for y in range(lo[1], hi[1] + 1):
                for z in range(lo[2], hi[2] + 1):
                    yield x, y, z

    def add(self, st):
        for i in range(len(st.p) - 1):
            k = len(self.a)
            a, b = st.p[i], st.p[i + 1]
            swell = 1.5 if i == 0 and st.level > 0 else 1.0       # the collar
            self.a.append(a); self.b.append(b); self.ra.append(st.r[i] * swell); self.rb.append(st.r[i + 1]); self.owner.append(st)
            for c in self._cells(a, b, max(st.r[i] * swell, st.r[i + 1])):
                self.grid.setdefault(c, []).append(k)

    def near(self, a, b, reach):
        out = set()
        for c in self._cells(a, b, reach):
            out.update(self.grid.get(c, ()))
        return np.fromiter(out, int, len(out))

    def probe(self, a, b, r, reach, skip):
        """Smallest surface gap to any stem near segment a-b, and the push away from what is close."""
        idx = self.near(a, b, reach)
        idx = np.array([k for k in idx if self.owner[k] not in skip], int)
        if len(idx) == 0:
            return 1e9, np.zeros(3)
        p2 = np.array([self.a[k] for k in idx])
        q2 = np.array([self.b[k] for k in idx])
        rj = np.maximum(np.array([self.ra[k] for k in idx]), np.array([self.rb[k] for k in idx]))
        d1 = b - a
        d2 = q2 - p2
        w = a - p2
        aa = d1 @ d1
        ee = np.sum(d2 * d2, 1)
        ff = np.sum(d2 * w, 1)
        cc = w @ d1
        bb = d2 @ d1
        den = np.maximum(aa * ee - bb * bb, 1e-12)
        s = np.clip((bb * ff - cc * ee) / den, 0, 1)
        t = np.clip((bb * s + ff) / np.maximum(ee, 1e-12), 0, 1)
        s = np.clip((bb * t - cc) / max(aa, 1e-12), 0, 1)
        gapv = (a + d1 * s[:, None]) - (p2 + d2 * t[:, None])
        dist = np.sqrt(np.sum(gapv * gapv, 1))
        gap = dist - rj - r
        push = np.sum(gapv / np.maximum(dist, 1e-6)[:, None] * np.maximum(1 - gap / reach, 0)[:, None] ** 2, 0)
        return float(gap.min()), push


def clearance(level):
    """Air a branch must keep from anything that isn't its own joint."""
    return (0.06, 0.05, 0.045, 0.03)[level]


def profile_r(r0, t, end=0.14):
    return r0 * max(1 - t, 0.0) ** 0.85 + r0 * end


def walk(rng, m, field, parent, start, d, length, r0, level, axis_xy, axis, skip_near=None):
    """Steers one branch through the crown. Returns its path, or None if it can't get far enough."""
    steps = (18, 9, 6, 4)[level]
    step = length / steps
    pts, p = [start.copy()], start.copy()
    reach = max(0.35, r0 * 6)
    joint_zone = (parent.sample(0)[2] if parent else 0) * 1.4 + r0 * 2
    lvl = max(level - 1, 0)
    for i in range(1, steps + 1):
        t = i / steps
        radial = p - axis_xy
        radial[2] = 0
        radial = norm(radial)
        skip = set(skip_near or ())
        if parent is not None and np.linalg.norm(p - start) < joint_zone:
            skip.add(parent)
        gap, push = field.probe(p, p + d * step, profile_r(r0, t), reach, skip)
        ease = min(t / 0.3, 1.0)              # hold the angle it left at, then let it turn
        d = norm(d + rng.normal(0, m['curl'][lvl], 3) * 1.1 * ease + np.array([0, 0, m['bend'][lvl] / steps * 6 * ease]) + radial * m['out'][lvl] + push * 0.55)
        # However it steers, it never turns back along what it left.
        least = math.radians((34 if t < 0.5 else 24) if level == 1 else 30 if t < 0.5 else 18)
        along = d @ axis
        if abs(along) > math.cos(least):
            d = norm(axis * math.copysign(math.cos(least), along) + norm(d - axis * along) * math.sin(least))
        q = p + d * step
        if q[2] < m['floor'] and level >= 1:      # hanging wood stops short of the clear trunk and the ground
            if i / steps < 0.55:
                return None
            break
        gap, _ = field.probe(p, q, profile_r(r0, t - 1 / steps) * 1.5 if i == 1 else profile_r(r0, t - 1 / steps), reach, skip)
        if gap < clearance(level) * (0.5 if m.get('shrub') else 1.0):
            if i / steps < 0.55:
                return None
            break
        p = q
        pts.append(p.copy())
    return pts


def seat_end(at, start, d, rad):
    """Where a tube's hidden end sits: back along the branch and on the parent's axis, however the
    first step of the branch was steered. Also how far along the tube the bark's surface comes."""
    w = start - at
    out = norm(w)
    back = norm(out * 0.6 + norm(d) * 0.4)
    across = max(np.dot(back, out), 0.3)
    return start - back * (np.linalg.norm(w) / across), rad / across


def departs(path, at, axis, rad, r0):
    """True if the whole branch keeps climbing away from its parent's surface once past the joint."""
    w = path - at
    w = w - axis * (w @ axis)[:, None]
    run = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(path, axis=0), axis=1))])
    past = run > rad * 1.6 + r0 * 3
    if not past.any():
        return True
    return bool(np.all(np.linalg.norm(w[past], axis=1) - rad - r0 >= 0.04 + 0.16 * (run[past] - run[past].min())))


def add_branch(rng, m, field, stems, parent, t, az, length, r0, level, rise, phase, along0, axis_xy):
    """Places a branch, re-aiming and shortening until it finds free air. False if it never does."""
    at, axis, rad = parent.sample(t)
    up = np.array([0.0, 0.0, 1.0])
    for attempt in range(9):
        spin = az + attempt * GOLDEN * 0.5 + rng.normal(0, 0.12)
        if level == 1:
            out = np.array([math.cos(spin), math.sin(spin), 0.0])
        else:
            side = norm(np.cross(axis, up))
            lift = np.cross(side, axis)
            out = side * math.cos(spin) + lift * math.sin(spin)
        out = norm(out - axis * np.dot(out, axis))
        a = math.radians(max(rise * rng.uniform(0.9, 1.12), 66 if level == 1 else 42))     # any steeper and it lies along the stem
        d = norm(axis * math.cos(a) + out * math.sin(a))
        # Starts just inside the bark, not on the axis, so nothing runs through the parent.
        start = at + out * rad * 0.72
        path = walk(rng, m, field, parent, start, d, length * (1 - attempt * 0.04), r0, level, axis_xy, axis)
        if path is None or len(path) < 3:
            continue
        if level == 1 and not departs(np.array(path), at, axis, rad, r0):
            continue
        st = Stem(level, phase, along0 + t * parent.along_scale, np.sum(np.linalg.norm(np.diff(np.array(path), axis=0), axis=1)))
        st.parent, st.joint, st.joint_axis = parent, at, axis
        # The tube runs straight back along the branch to the parent's axis, so it meets the bark as
        # one clean ellipse and its end can't surface anywhere.
        st.inner, st.exit = seat_end(at, start, path[1] - path[0], rad)
        st.seat = rad
        st.p = path
        n = len(path) - 1
        st.r = [profile_r(r0, i / n) for i in range(n + 1)]
        stems.append(st)
        field.add(st)
        return st
    return None


def trunk(rng, m, foot, d, length, r0, phase, along0, end=0.05, parent=None, fork=None):
    """fork = (where along it, sideways nudge, radius kept): past there the stem carries on as one
    leader of several, thinner and off its old line."""
    steps = 18
    step = length / steps
    st = Stem(0, phase, along0, length)
    st.parent = parent
    p = foot.copy()
    wob = rng.uniform(0, 6.28, 2)
    if parent is None:
        st.p.append(foot + np.array([0, 0, FOOT]))     # straight down, so stems of a clump never cross below the soil
        st.r.append(r0)
    for i in range(steps + 1):
        t = i / steps
        st.p.append(p.copy())
        rr = r0 * max(1 - t, 0.0) ** 0.85 + r0 * end
        if fork is not None and t > fork[0]:
            rr *= 1 - (1 - fork[2]) * min((t - fork[0]) / 0.12, 1.0)
            d = norm(d + fork[1] * (1 / (steps * 0.12) if t - fork[0] < 0.12 else 0.0))
        st.r.append(rr)
        c = m['curl'][0] * 0.55
        d = norm(d + np.array([math.sin(t * 5 + wob[0]), math.sin(t * 4 + wob[1]), 0.0]) * c * 0.4 + rng.normal(0, c * 0.3, 3))
        d = norm(d + np.array([0, 0, m['bend'][0] * 0.05]))
        p = p + d * step
    return st


def skeleton(name, m):
    rng = np.random.default_rng(m['seed'])
    m['floor'] = 0.15 if m.get('shrub') else max(0.7, m.get('clear', 0.0) * m['height'] * 0.82)
    stems, field = [], Field()
    n = m['stems']
    h = m['height']
    lean_az = rng.uniform(0, 6.28)
    lean = np.array([math.cos(lean_az), math.sin(lean_az), 0.0]) * m.get('lean', 0.0)
    ring = 0.0 if n == 1 else 1.5 * m['r0'] * n / math.pi + 1.4 * m['r0']       # feet just touching, so stems fuse only in the flare
    az = rng.uniform(0, 6.28)
    leaders = []
    for i in range(n):
        a = az + i * 6.283 / n + rng.normal(0, 0.12)
        spread = 0.0 if n == 1 else m.get('spread', 0.40 if m.get('shrub') else 0.32) * rng.uniform(0.85, 1.15)
        o = np.array([math.cos(a), math.sin(a), 0.0])
        d = norm(o * spread + lean + np.array([0, 0, 1.0]))
        scale = 1.0 if i == 0 else rng.uniform(0.76, 0.95)
        foot = o * ring                   # where it leaves the soil; trunk() runs it straight down from there
        length = h * scale / d[2]
        r0 = m['r0'] * scale
        phase = rng.uniform()
        if 'fork' in m:
            # The trunk runs on as one leader; the others leave it as big branches with proper joints.
            f, count, ang = m['fork']
            spin = rng.uniform(0, 6.28)
            nudge = np.array([math.cos(spin), math.sin(spin), 0.0]) * math.tan(math.radians(ang) * 0.4)
            st = trunk(rng, m, foot, d, length, r0, phase, 0.0, fork=(f, nudge, 0.8))
            st.outward = o if n > 1 else None
            st.grounded = True
            st.fork_t = f
            stems.append(st)
            field.add(st)
            kids = []
            for k in range(count - 1):
                spin += math.pi * 0.7 + rng.normal(0, 0.3)
                t = f * (0.82 + 0.4 * (k + rng.uniform(0.2, 0.8)) / max(count - 1, 1))
                at, ax, rt = st.sample(t)
                o2 = norm(np.array([math.cos(spin), math.sin(spin), 0.0]))
                o2 = norm(o2 - ax * np.dot(o2, ax))
                lean = math.radians(ang * rng.uniform(1.15, 1.5))
                d2 = norm(ax * math.cos(lean) + o2 * math.sin(lean))
                start = at + o2 * rt * 0.68
                rk = rt * 0.6
                kid = trunk(rng, m, start, d2, length * (1 - f) * rng.uniform(0.78, 1.0) / math.cos(math.radians(ang) * 0.6), rk, rng.uniform(), length * f, parent=st)
                kid.joint, kid.joint_axis, kid.seat = at, ax, rt
                kid.inner, kid.exit = seat_end(at, start, d2, rt)
                kids.append(kid)
                field.add(kid)
            stems += kids
            leaders += [st]
            leaders += kids
        else:
            st = trunk(rng, m, foot, d, length, r0, phase, 0.0)
            st.outward = o if n > 1 else None
            st.grounded = True
            stems.append(st)
            field.add(st)
            leaders.append(st)
    centre = np.array(stems[0].p[0])
    centre[2] = 0
    spin = np.random.default_rng(m['seed'] + 9)
    for st in stems:
        if st.grounded:
            spurs(spin, st, m)

    # Limbs first, thickest first, so they claim the crown and the small wood fits around them.
    queue = []
    clear = m.get('clear', 0.0)
    # Limbs for the crown there is, so a long bole doesn't crowd them all into its top half.
    total = max(int(m['limbs'] * (h / 13.5) ** 0.3 * (m.get('fill', 1.15) * (1 - clear) / (1 - m['base']) if clear else 1.0)), 3)
    share = max(int(total / len(leaders) * (1.0 if len(leaders) == 1 else 1.5)), 2)
    for st in leaders:
        start = m['base'] if st.grounded else 0.08
        if st.grounded and clear:
            top = st.p[-1][2]
            start = next((i / (len(st.p) - 1) for i, p in enumerate(st.p) if p[2] > clear * top), start)
        if getattr(st, 'fork_t', None) is not None:
            start = max(start, st.fork_t + 0.06)
        az = rng.uniform(0, 6.28)
        for k in range(share):
            t = start + (1 - start) * ((k + rng.uniform(0.15, 0.85)) / share)
            az += GOLDEN + rng.normal(0, 0.28)
            at = st.sample(t)[0]
            height = min(max((at[2] / h - clear) / (1 - clear), 0), 1)      # up the crown, not the tree
            size = crown(m['profile'], height)
            length = max(h * m['limb'] * size * rng.uniform(0.78, 1.18), 0.25)
            rise = m['rise'][0] + (m['rise'][1] - m['rise'][0]) * height
            rad = st.sample(t)[2]
            r = max(min(rad * 0.55, m['r0'] * (0.13 + 0.46 * length / h)) * m.get('limb_r', 1.0), 0.006)
            queue.append((length, st, t, az, r, rise, height))
    queue.sort(key=lambda q: -q[0])
    limbs = []
    for length, st, t, az, r, rise, height in queue:
        limb = add_branch(rng, m, field, stems, st, t, az, length, r, 1, rise, rng.uniform(), 0.0, centre)
        if limb is not None:
            limbs.append(limb)

    # Then their branches, alternating left and right so each limb makes a flat, open spray.
    for level, parents, count, ratio, ang in ((2, limbs, m['twigs'][0], m['ratio'][0], 44), (3, None, m['twigs'][1], m['ratio'][1], 46)):
        made = []
        for par in parents if parents is not None else second:
            n2 = int(max(count * (par.along_scale / (h * 0.3)) ** 0.7, 2 if count else 0))
            sign = rng.choice((-1.0, 1.0))
            for k in range(n2):
                t = 0.18 + 0.82 * ((k + rng.uniform(0.2, 0.8)) / n2)
                sign = -sign
                az = (0.0 if sign > 0 else math.pi) + sign * rng.uniform(-0.35, 1.0)
                rad = par.sample(t)[2]
                length = max(par.along_scale * ratio * (1 - 0.5 * t) * rng.uniform(0.75, 1.2), 0.18)
                r = max(min(rad * 0.62, par.r[0] * 0.5), 0.007)
                length = min(length, r / (0.0075 if level == 2 else 0.0035))     # nothing long on a hair
                kid = add_branch(rng, m, field, stems, par, t, az, length, r, level, ang * rng.uniform(0.85, 1.15), par.phase, par.along0, centre)
                if kid is not None:
                    made.append(kid)
        second = made
        if count == 0:
            break
    return stems


def spurs(rng, st, m):
    """The buttresses at a stem's foot: lobes of the trunk's own surface, so bark runs unbroken from
    trunk to root and every LOD draws the same ones. A clump's stems only spread on their outer side."""
    shrub = m.get('shrub')
    clump = getattr(st, 'outward', None)
    n = int(rng.integers(3, 5)) if clump is not None or shrub else int(rng.integers(4, 7))
    az = rng.uniform(0, 6.28) if clump is None else math.atan2(clump[1], clump[0]) - 1.2
    out = []
    for k in range(n):
        a = az + (k + rng.normal(0, 0.2)) * (6.283 if clump is None else 2.4) / n
        out.append((a, rng.uniform(0.7, 1.7) * (0.6 if shrub else 1.0), rng.uniform(6.0, 16.0)))
    st.spurs = out
    st.flare_top = st.r[1] * 3.2 + 0.18


def skin(st, a, z, m):
    """Trunk radius multiplier at angle a and height z. Near the ground the surface still falls
    steeply, so it passes into the soil at an angle and leaves no thin hem or points."""
    t = max(1 - z / st.flare_top, 0.0)
    if z <= 0:
        t = 1 + min(-z, 0.5) * 2 / st.flare_top
    shape = t * t if z > 0 else t
    spur = sum(amp * max(math.cos(a - az), 0.0) ** p for az, amp, p in st.spurs)
    return 1 + shape * (0.2 + min(spur, 1.8))


class Buf:
    def __init__(self):
        self.p, self.n, self.t, self.uv, self.uv2, self.c, self.i = [], [], [], [], [], [], []

    def vert(self, p, n, tan, uv, col):
        self.p.append(p); self.n.append(n); self.t.append(tan); self.uv.append(uv); self.uv2.append((0.0, 0.0)); self.c.append(col)
        return len(self.p) - 1


def tube(buf, st, sides, seg_frac, reach, m, li=0):
    """A tapered tube along a stem. Trunks spread into their buttresses, branches swell into a
    collar that starts inside the parent."""
    pts = np.array(st.p)
    rad = np.array(st.r)
    keep = max(int((len(pts) - 1) * seg_frac), 1)
    idx = np.unique(np.round(np.linspace(0, len(pts) - 1, keep + 1)).astype(int))
    pts, rad = pts[idx], rad[idx]
    if st.grounded:
        # One ring deep underground, then close rings through the buttresses.
        top = next((i for i, p in enumerate(pts) if p[2] > 1.1), 1)
        gap = 0.12 if sides >= 16 else 0.28 if sides >= 10 else 0.5
        zs = np.concatenate([[pts[0][2]], np.arange(-0.45, pts[top][2] - gap * 0.5, gap)])
        low, lowr = [], []
        for z in zs:
            i = min(int(np.searchsorted(pts[:, 2], z, side='right')) - 1, len(pts) - 2)
            f = (z - pts[i][2]) / max(pts[i + 1][2] - pts[i][2], 1e-6)
            low.append(pts[i] + (pts[i + 1] - pts[i]) * f)
            lowr.append(rad[i] + (rad[i + 1] - rad[i]) * f)
        pts, rad = np.vstack([np.array(low), pts[top:]]), np.concatenate([lowr, rad[top:]])
    exit_s = 0.0
    rows = 0
    if st.joint is not None:
        r0 = rad[0]
        arc = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(pts, axis=0), axis=1))])
        count, hem, smallest = SKIRTS[li]
        begin = st.exit + r0 * 1.6
        if count and r0 >= smallest and sides >= 4 and getattr(st.parent, 'frames', None) is not None and begin < arc[-1] * 0.6:
            # The tube proper starts clear of the parent; the rows before it are filled in by skirt().
            j = int(np.searchsorted(arc, begin))
            f = (begin - arc[j - 1]) / max(arc[j] - arc[j - 1], 1e-6)
            p0, r_ = pts[j - 1] + (pts[j] - pts[j - 1]) * f, rad[j - 1] + (rad[j] - rad[j - 1]) * f
            d = norm(pts[j] - pts[j - 1])
            rows = count
            pts = np.vstack([p0 - d * (rows - i) * 0.02 for i in range(rows)] + [p0[None], pts[j:]])
            rad = np.concatenate([[r_] * (rows + 1), rad[j:]])
        else:
            # Rings close to the joint carry the collar; the tube itself begins inside the parent.
            d = norm(pts[1] - pts[0])
            room = np.linalg.norm(pts[1] - pts[0])
            extra = [x for x in (r0 * 1.0, r0 * 2.4)[:2 if sides >= 5 else 1 if sides == 4 else 0] if x < room * 0.8]
            pts = np.vstack([pts[:1]] + [pts[0] + d * x for x in extra] + [pts[1:]])
            rad = np.concatenate([rad[:1], [rad[0] + (rad[1] - rad[0]) * x / room for x in extra], rad[1:]])
            exit_s = st.exit
            pts = np.vstack([st.inner[None], pts])
            rad = np.concatenate([[rad[0] * 0.7], rad])
    if st.joint is not None and getattr(st.parent, 'drawn', None) is not None:
        # A LOD draws its parent with fewer rings, so the true axis isn't quite where the parent
        # is drawn: the joint follows what is drawn, or a thin twig would stand off its branch.
        q = st.parent.drawn
        ab = q[1:] - q[:-1]
        f = np.clip(np.sum((st.joint - q[:-1]) * ab, 1) / np.maximum(np.sum(ab * ab, 1), 1e-12), 0, 1)
        near = q[:-1] + ab * f[:, None]
        shift = near[np.argmin(np.sum((near - st.joint) ** 2, 1))] - st.joint
        run = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(pts, axis=0), axis=1))])
        pts = pts + shift[None] * np.clip(1 - run / (st.exit * 1.5 + rad[1] * 6), 0, 1)[:, None]
    rad = rad.copy()
    rad[-1] *= 0.25                  # tips come to a point, not a cut end
    st.drawn, st.drawn_r = pts, rad * math.cos(math.pi / sides)
    # Bark is about a metre across: scale it to the real girth, seam on the underside.
    around = max(rad[0] * 2 * math.pi / 0.6, 0.3)
    if around > 1:
        around = round(around)
    s = 0.0
    first = len(buf.p)
    n_rings = len(pts)
    r0 = rad[0]
    fillet = max(min(1.3, 0.85 * st.seat / r0), 1.0) if st.joint is not None and not st.grounded and not rows else 1.0
    u_axis = None
    frames_u, frames_v, ring_s = [], [], []
    for j in range(n_rings):
        d = norm(pts[min(j + 1, n_rings - 1)] - pts[max(j - 1, 0)])
        if u_axis is None:
            ref = np.array([0.0, 0.0, -1.0]) if abs(d[2]) < 0.9 else np.array([1.0, 0.0, 0.0])
            u_axis = norm(ref - d * np.dot(ref, d))
        u_axis = norm(u_axis - d * np.dot(u_axis, d))         # parallel transport, so tubes don't twist
        v_axis = np.cross(d, u_axis)
        if j:
            s += np.linalg.norm(pts[j] - pts[j - 1])
        frames_u.append(u_axis.copy()); frames_v.append(v_axis.copy()); ring_s.append(s)
        out = max(s - exit_s, 0.0)
        along = (st.along0 + s) / reach
        for k in range(sides + 1):
            a = k / sides * 2 * math.pi
            rr = rad[j]
            nrm = u_axis * math.cos(a) + v_axis * math.sin(a)
            if st.grounded:
                rr *= skin(st, math.atan2(nrm[1], nrm[0]), pts[j][2], m)
            elif st.joint is not None and not rows:
                rr *= 1 + (fillet - 1) * math.exp(-max(s - exit_s, 0.0) / (1.1 * r0))     # widest inside the bark, easing out: a fillet, never a shoulder
            pos = pts[j] + nrm * rr
            shade = nrm
            if st.joint is not None and not st.grounded and not rows:
                # Near the joint the surface takes the parent's shading, so no ring shows.
                w = 0.85 * math.exp(-out / (1.4 * r0))
                bark = pos - st.joint
                bark = bark - st.joint_axis * np.dot(bark, st.joint_axis)
                shade = norm(nrm * (1 - w) + norm(bark) * w)
            tan = -u_axis * math.sin(a) + v_axis * math.cos(a)
            ao = (0.55 + 0.45 * min((pos[2] + 0.3) / 1.2, 1.0)) * (1.0 if st.level < 2 else 1.12)     # limbs read paler than trunks, twigs go to black wires
            bend = min(along, 1.0) ** 1.5 if st.level else 0.0     # trunks only sway; a bending trunk would slide off its limbs
            buf.vert(pos, shade, tan, (k / sides * around, s), (ao, bend, st.phase, 0.0))
    ring = sides + 1
    st.frames, st.around = (np.array(ring_s), np.array(frames_u), np.array(frames_v)), around
    if rows:
        skirt(buf, st, first, rows, ring, pts, r0, SKIRTS[li][1])
    if st.grounded:
        # The surface isn't a cylinder here: normals and bark run from the surface as built.
        grid = np.asarray(buf.p[first:]).reshape(n_rings, ring, 3)
        lengths = np.linalg.norm(np.diff(grid, axis=0), axis=2)
        # Measured down from the top of the flare, so the columns meet straight on the plain trunk above.
        top = min(next((j for j in range(n_rings) if pts[j][2] > st.flare_top), n_rings - 1), n_rings - 1)
        v = np.zeros((n_rings, ring))
        v[top:] = np.asarray([[buf.uv[first + j * ring][1]] * ring for j in range(top, n_rings)])
        for j in range(top - 1, -1, -1):
            v[j] = v[j + 1] - lengths[j]
        du = np.roll(grid[:, :-1], -1, axis=1) - np.roll(grid[:, :-1], 1, axis=1)
        dv = np.gradient(grid[:, :-1], axis=0)
        nr = np.cross(dv, du)
        out = grid[:, :-1] - grid[:, :-1].mean(1, keepdims=True)
        nr *= np.sign(np.sum(nr * out, axis=2, keepdims=True) + 1e-12)
        nr /= np.maximum(np.linalg.norm(nr, axis=2, keepdims=True), 1e-9)
        nr = np.concatenate([nr, nr[:, :1]], axis=1)
        for j in range(n_rings):
            for k in range(ring):
                i = first + j * ring + k
                buf.n[i] = nr[j, k]
                buf.uv[i] = (buf.uv[i][0], float(v[j, k]))
    for j in range(n_rings - 1):
        for k in range(sides):
            a = first + j * ring + k
            b, c, d = a + 1, a + ring, a + ring + 1
            buf.i += [a, b, c, b, d, c]             # counter-clockwise from outside, or culling opens the tube


def skirt(buf, st, first, rows, ring, pts, r0, hem):
    """The fillet where a branch meets its parent: each column of the first tube ring runs back down
    a curve that lands tangent on the parent's bark, so there is no lip. The hem sits just under the
    bark and takes the parent's normal, tangent and (as a second UV) its bark, so wood and shading both
    run through the join. The rows are built in place of the first rows of the tube."""
    par = st.parent
    q, qr = par.drawn, par.drawn_r
    ab = q[1:] - q[:-1]
    f = np.clip(np.sum((st.joint - q[:-1]) * ab, 1) / np.maximum(np.sum(ab * ab, 1), 1e-12), 0, 1)
    near = q[:-1] + ab * f[:, None]
    i = int(np.argmin(np.sum((near - st.joint) ** 2, 1)))
    at, ax, rp = near[i], norm(ab[i]), qr[i] + (qr[i + 1] - qr[i]) * f[i]
    ring_s, fu, fv = par.frames
    s_at = ring_s[i] + (ring_s[i + 1] - ring_s[i]) * f[i]
    grid = np.asarray(buf.p[first:first + ring * (rows + 2)]).reshape(-1, ring, 3)
    P = grid[rows]
    T = norm(pts[rows + 1] - pts[rows])
    c = P[:-1].mean(0)
    w = P - at
    a = w @ ax
    w = w - a[:, None] * ax
    wl = np.linalg.norm(w, axis=1)
    wn = w / wl[:, None]
    cc = c - at
    ac = cc @ ax
    e1 = norm(cc - ax * ac)
    e2 = np.cross(ax, e1)
    th = np.arctan2(wn @ e2, wn @ e1)
    da, dt = a - ac, th * rp
    dl = np.maximum(np.hypot(da, dt), 1e-5)
    h = np.maximum(wl - rp, 0.002)
    fl = hem * r0 * np.clip(h / (1.2 * r0), 0.45, 1.25)
    ha = a + da / dl * fl
    ht = np.clip((dt + dt / dl * fl) / rp, -2.5, 2.5)
    out = e1[None] * np.cos(ht)[:, None] + e2[None] * np.sin(ht)[:, None]
    H = at + ax[None] * ha[:, None] + out * rp * 0.985
    side = -e1[None] * np.sin(ht)[:, None] + e2[None] * np.cos(ht)[:, None]
    into = -(ax[None] * (da / dl)[:, None] + side * (dt / dl)[:, None])
    b1 = H + into * fl[:, None] * 0.8
    back = np.minimum((h + r0) * 0.5, h / (np.abs(wn @ T) + 0.2) * 0.8)
    b2 = P - T * back[:, None]
    for j in range(rows):
        u = j / rows
        grid[j] = H * (1 - u) ** 3 + b1 * 3 * (1 - u) ** 2 * u + b2 * 3 * (1 - u) * u * u + P * u ** 3
    grid[:rows, -1] = grid[:rows, 0]
    # Shading and bark from the surface as built.
    du = np.roll(grid[:, :-1], -1, axis=1) - np.roll(grid[:, :-1], 1, axis=1)
    dv = np.gradient(grid[:, :-1], axis=0)
    nr = np.cross(dv, du)
    nr /= np.maximum(np.linalg.norm(nr, axis=2, keepdims=True), 1e-9)
    tube_n = np.asarray(buf.n[first + ring * rows:first + ring * (rows + 1)], np.float64)
    lengths = np.linalg.norm(np.diff(grid[:rows + 1], axis=0), axis=2)
    v_top = np.array([buf.uv[first + rows * ring + k][1] for k in range(ring)])
    angle_c = math.atan2((c - at) @ fv[i], (c - at) @ fu[i])
    for j in range(rows - 1, -1, -1):
        u = j / rows
        v_top = v_top - lengths[j]
        weight = 1 - min(u / 0.8, 1.0)
        weight = weight * weight * (3 - 2 * weight)
        for k in range(ring):
            n = first + j * ring + k
            p = grid[j, k]
            rel = p - at
            along = rel @ ax
            radial = rel - ax * along
            ru = radial / max(np.linalg.norm(radial), 1e-9)
            kk = k % (ring - 1)
            n_ = nr[j, kk]
            ref = ru * (1 - u) + tube_n[kk] * u
            n_ = n_ * math.copysign(1.0, n_ @ ref)
            blend = (1 - u) ** 1.5
            buf.p[n] = p
            buf.n[n] = norm(n_ * (1 - blend) + ru * blend)
            ang = math.atan2(radial @ fv[i], radial @ fu[i])
            turn = (ang - angle_c + math.pi) % (2 * math.pi) - math.pi
            buf.uv2[n] = ((angle_c % (2 * math.pi) + turn) / (2 * math.pi) * par.around, s_at + along)
            ptan = norm(-fu[i] * math.sin(ang) + fv[i] * math.cos(ang))
            buf.t[n] = norm(np.asarray(buf.t[n]) * (1 - weight) + ptan * weight)
            ao, bend, phase, _ = buf.c[n]
            buf.c[n] = (ao * (1 - 0.2 * math.sin(math.pi * min(u * 1.5, 1.0))), bend, phase, weight)
            buf.uv[n] = (buf.uv[n][0], float(v_top[k]))


def leaf_sites(rng, stems, m):
    """Every spot a spray could hang: the outer two levels of branch."""
    sites = []
    top = max(s.level for s in stems)
    for st in stems:
        # Twigs along their length; limbs and leaders near their ends.
        start = 0.25 if st.level >= top - 1 else 0.35 if st.level >= 1 else 0.72
        pts = np.array(st.p)
        n = max(int(np.linalg.norm(pts[-1] - pts[0]) * (1 - start) / 0.006), 6)
        for k in range(n):
            t = start + (1 - start) * rng.uniform(0, 1) ** 0.7
            f = t * (len(pts) - 1)
            i = min(int(f), len(pts) - 2)
            p = pts[i] + (pts[i + 1] - pts[i]) * (f - i) + rng.normal(0, 0.09, 3)
            sites.append((p, norm(pts[i + 1] - pts[i]), st.phase, st.along0 + t * st.along_scale))
    idx = rng.permutation(len(sites))
    return [sites[i] for i in idx]


def poisson(rng, sites, target):
    """Evenly spread subset of about `target` sites."""
    if len(sites) <= target:
        return sites
    pts = np.array([s[0] for s in sites])
    lo = pts.min(0)
    extent = pts.max(0) - lo
    r = (np.prod(np.maximum(extent, 0.5)) / target) ** (1 / 3) * 0.7
    for _ in range(14):
        grid = {}
        keep = []
        for i, p in enumerate(pts):
            c = tuple(((p - lo) / r).astype(int))
            if any(grid.get((c[0] + a, c[1] + b, c[2] + e)) is not None and np.linalg.norm(grid[(c[0] + a, c[1] + b, c[2] + e)] - p) < r
                   for a in (-1, 0, 1) for b in (-1, 0, 1) for e in (-1, 0, 1)):
                continue
            grid[c] = p
            keep.append(i)
        if len(keep) >= target:
            break
        r *= 0.85
    return [sites[i] for i in keep[:target]]


def cards(rng, buf, sites, lod, m, centre, half, reach):
    size = m['card'] * lod['scale']
    grid = 1.0 / CELLS
    for p, tang, phase, along in sites:
        axis = norm(tang * (1 - m['droop']) + np.array([0, 0, -m['droop'] * 1.4]) + rng.normal(0, 0.45, 3))
        if lod['scale'] > 1.0:                  # low LOD cards face out of the crown so the mass reads from every side
            out = norm((p - centre) / half + rng.normal(0, 0.5, 3))
            axis = norm(np.cross(out, rng.normal(0, 1, 3)))
        width = norm(np.cross(axis, rng.normal(0, 1, 3)))
        face = np.cross(width, axis)
        s = size * rng.uniform(0.8, 1.2)
        cell = lod['cells'][rng.integers(len(lod['cells']))]
        cu, cv = (cell % CELLS) * grid, (cell // CELLS) * grid
        if lod['scale'] > 1.0:
            base = p - axis * s * 0.5
            bend0 = 0.0
        else:
            base = p
            bend0 = 0.0
        q = (p - centre) / half
        rad = min(np.linalg.norm(q), 1.3) / 1.3
        ao = 0.42 + 0.58 * rad ** 1.6
        ao *= 0.72 + 0.28 * min(max(q[2] * 0.5 + 0.7, 0), 1)
        bend = min(along / reach, 1.0) ** 1.5
        shell = norm(q + np.array([0, 0, 0.35]))
        n = norm(shell * 0.75 + face * 0.25 * (1 if np.dot(face, shell) > 0 else -1))
        fold = 0.22 * s if lod['fold'] else 0.0

        def v(x, y, lift):
            pos = base + width * (x * s) + axis * (y * s) + face * lift
            uv = (cu + (x + 0.5) * grid, cv + (1 - y) * grid)
            flutter = 0.25 + 0.75 * y
            return buf.vert(pos, n, width, uv, (ao, bend, phase, flutter))

        if lod['fold']:
            # A shallow V along the twig, so a card has volume edge-on.
            a, b, c, d, e, f = v(-0.5, 0, fold), v(0, 0, 0), v(0.5, 0, fold), v(-0.5, 1, fold), v(0, 1, 0), v(0.5, 1, fold)
            buf.i += [a, d, b, b, d, e, b, e, c, c, e, f]
        else:
            a, c, d, f = v(-0.5, 0, 0), v(0.5, 0, 0), v(-0.5, 1, 0), v(0.5, 1, 0)
            buf.i += [a, d, c, c, d, f]


def sides_for(st, li, m):
    if st.grounded:
        return ((10, 7, 5) if m.get('shrub') else (14, 10, 7))[li]     # enough sides to carry the buttresses
    sides = LODS[li]['sides'][st.level]
    return max(sides // 2, 3) if m.get('shrub') else sides


def keep_stems(stems, li, m):
    """Which stems a LOD draws. A branch never outlives its parent."""
    kept = set()
    for st in stems:
        if LODS[li]['sides'][st.level] == 0:
            continue
        if st.parent is not None and id(st.parent) not in kept:
            continue
        if li == 2 and st.level == 1 and st.along_scale < m['height'] * 0.07:
            continue
        kept.add(id(st))
    return kept


def prune(stems, m):
    """Exports each LOD's wood, runs the real check on it, and drops whichever small branch of a bad
    pair loses. Generation avoids nearly all of these; this catches what collars and decimation add."""
    reach = max(s.along0 + s.along_scale for s in stems if s.level)
    for _ in range(12):
        victims = set()
        for li, lod in enumerate(LODS):
            kept = keep_stems(stems, li, m)
            wood = Buf()
            drawn = [st for st in stems if id(st) in kept]
            for st in drawn:
                tube(wood, st, sides_for(st, li, m), lod['segs'][st.level], reach, m, li)
            found = treecheck.pairs(to_gltf(wood.p), np.asarray(wood.i, np.uint32))
            for i, j, *_ in found['all']:
                a, b = drawn[i], drawn[j]
                pick = max((a, b), key=lambda st: (st.level, -st.along_scale)) if a.level != b.level or a.root == b.root else (a if a.root else b)
                if pick.grounded:
                    print(m['species'], 'stems meet at', found['worst'][:1], flush=True)
                    continue
                victims.add(id(pick))
        if not victims:
            return stems
        gone = set(victims)
        grew = True
        while grew:
            grew = False
            for st in stems:
                if st.parent is not None and id(st.parent) in gone and id(st) not in gone:
                    gone.add(id(st))
                    grew = True
        print('pruned', len(gone), 'stems', flush=True)
        stems = [st for st in stems if id(st) not in gone]
    return stems


def build(name, m):
    stems = prune(skeleton(name, m), m)
    rng = np.random.default_rng(m['seed'] + 1)
    sites = leaf_sites(rng, stems, m)
    pts = np.array([s[0] for s in sites])
    lo, hi = pts.min(0), pts.max(0)
    centre, half = (lo + hi) * 0.5, np.maximum((hi - lo) * 0.5, 0.5)
    reach = max(s.along0 + s.along_scale for s in stems if s.level)
    lods = []
    for li, lod in enumerate(LODS):
        wood, leaf = Buf(), Buf()
        kept = keep_stems(stems, li, m)
        for st in stems:
            if id(st) not in kept:
                continue
            tube(wood, st, sides_for(st, li, m), lod['segs'][st.level], reach, m, li)
        chosen = poisson(rng, sites, int(m['cards'] * lod['cards'] * (m.get('far_cards', 1.0) if li else 1.0)))
        cards(np.random.default_rng(m['seed'] + 2 + li), leaf, chosen, lod, m, centre, half, reach)
        lods.append((wood, leaf))
        print(name, f'LOD{li}: wood {len(wood.i) // 3} tris, leaves {len(leaf.i) // 3} tris ({len(chosen)} cards)', flush=True)
    counts = [sum(1 for s in stems if s.level == l) for l in range(4)]
    print(name, 'stems by level', counts, flush=True)
    tips = [np.linalg.norm(s.p[1][:2]) + s.r[1] * (1.6 + max(amp for _, amp, _ in s.spurs)) for s in stems if s.grounded]
    wood = np.array([p for s in stems if s.level for p in s.p])
    spread = float(np.linalg.norm(wood[:, :2], axis=1).max()) if len(wood) else 0.0
    low = min((float(s.joint[2]) for s in stems if s.level), default=0.0)
    return lods, dict(species=m['species'], height=m['height'], roots=round(float(max(tips)), 3), spread=round(spread, 2), clear=m.get('clear', 0.0), lowest_limb=round(low, 2))


# ---------------------------------------------------------------------------------- GLB
def to_gltf(a):
    a = np.asarray(a, np.float32)
    return np.stack([a[:, 0], a[:, 2], -a[:, 1]], 1)


def write_glb(path, lods):
    blob = bytearray()
    views, accessors = [], []

    def add(data, ctype, count, type_, target, mn=None, mx=None):
        while len(blob) % 4:
            blob.append(0)
        views.append(dict(buffer=0, byteOffset=len(blob), byteLength=len(data), target=target))
        blob.extend(data)
        acc = dict(bufferView=len(views) - 1, componentType=ctype, count=count, type=type_)
        if mn is not None:
            acc['min'], acc['max'] = mn, mx
        accessors.append(acc)
        return len(accessors) - 1

    def prim(b, material):
        p = to_gltf(b.p)
        n = to_gltf(b.n)
        t = to_gltf(b.t)
        tan = np.hstack([t, np.ones((len(t), 1), np.float32)])
        attrs = dict(
            POSITION=add(p.tobytes(), 5126, len(p), 'VEC3', 34962, p.min(0).tolist(), p.max(0).tolist()),
            NORMAL=add(n.tobytes(), 5126, len(n), 'VEC3', 34962),
            TANGENT=add(tan.tobytes(), 5126, len(tan), 'VEC4', 34962),
            TEXCOORD_0=add(np.asarray(b.uv, np.float32).tobytes(), 5126, len(p), 'VEC2', 34962),
            TEXCOORD_1=add(np.asarray(b.uv2, np.float32).tobytes(), 5126, len(p), 'VEC2', 34962),
            COLOR_0=add(np.asarray(b.c, np.float32).tobytes(), 5126, len(p), 'VEC4', 34962),
        )
        idx = np.asarray(b.i, np.uint32)
        return dict(attributes=attrs, indices=add(idx.tobytes(), 5125, len(idx), 'SCALAR', 34963), material=material)

    meshes, nodes = [], []
    for li, (wood, leaf) in enumerate(lods):
        meshes.append(dict(name=f'LOD{li}', primitives=[prim(wood, 0), prim(leaf, 1)]))
        nodes.append(dict(name=f'LOD{li}', mesh=li))
    doc = dict(asset=dict(version='2.0', generator='Up the River tools/treegen.py'), scene=0,
               scenes=[dict(nodes=list(range(len(nodes))))], nodes=nodes, meshes=meshes,
               materials=[dict(name='bark'), dict(name='leaf', doubleSided=True, alphaMode='MASK')],
               accessors=accessors, bufferViews=views, buffers=[dict(byteLength=len(blob))])
    js = json.dumps(doc, separators=(',', ':')).encode()
    js += b' ' * (-len(js) % 4)
    while len(blob) % 4:
        blob.append(0)
    with open(path, 'wb') as f:
        f.write(struct.pack('<III', 0x46546C67, 2, 12 + 8 + len(js) + 8 + len(blob)))
        f.write(struct.pack('<II', len(js), 0x4E4F534A) + js)
        f.write(struct.pack('<II', len(blob), 0x004E4942) + bytes(blob))


# ------------------------------------------------------------------------------ impostors
def frame_dir(i, j):
    """Hemi-octahedral direction for frame i, j; Forest impostor shader does the inverse."""
    u, v = (i + 0.5) / GRID * 2 - 1, (j + 0.5) / GRID * 2 - 1
    ox, oy = (u + v) * 0.5, (u - v) * 0.5
    z = 1 - abs(ox) - abs(oy)
    return norm(np.array([ox, oy, max(z, 0.0)]))


def above_ground(buf):
    """The part of a wood mesh an impostor can show: buried wood would only stretch the frame."""
    out = Buf()
    out.p, out.n, out.t, out.uv, out.uv2, out.c = buf.p, buf.n, buf.t, buf.uv, buf.uv2, buf.c
    z = np.asarray(buf.p)[:, 2]
    tris = np.asarray(buf.i, np.int64).reshape(-1, 3)
    out.i = tris[z[tris].max(1) > -0.2].ravel().tolist()
    return out


def render_frames(name, m, lods, outdir):
    import bpy
    from mathutils import Vector
    scene = bpy.context.scene
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o)
    wood, leaf = lods[0]
    wood = above_ground(wood)
    species = m['species']
    root = os.getcwd().replace('\\', '/')

    def obj(buf, label):
        mesh = bpy.data.meshes.new(label)
        verts = np.asarray(buf.p, np.float32)
        tris = np.asarray(buf.i, np.int32).reshape(-1, 3)
        mesh.from_pydata(verts.tolist(), [], tris.tolist())
        col = mesh.color_attributes.new('Col', 'FLOAT_COLOR', 'POINT')
        col.data.foreach_set('color', np.asarray(buf.c, np.float32).ravel())
        shell = mesh.color_attributes.new('Nrm', 'FLOAT_COLOR', 'POINT')
        n = np.asarray(buf.n, np.float32)
        shell.data.foreach_set('color', np.hstack([n * 0.5 + 0.5, np.ones((len(n), 1), np.float32)]).ravel())
        uv = mesh.uv_layers.new(name='UV')
        loop_v = np.zeros(len(mesh.loops), np.int32)
        mesh.loops.foreach_get('vertex_index', loop_v)
        uv.data.foreach_set('uv', (np.asarray(buf.uv, np.float32) * (1, -1) + (0, 1))[loop_v].ravel())
        mesh.update()
        o = bpy.data.objects.new(label, mesh)
        scene.collection.objects.link(o)
        return o

    def material(label, tex, alpha, tone=1.0):
        mat = bpy.data.materials.new(label)
        mat.use_nodes = True
        nt = mat.node_tree
        nt.nodes.clear()
        out = nt.nodes.new('ShaderNodeOutputMaterial')
        em = nt.nodes.new('ShaderNodeEmission')
        img = nt.nodes.new('ShaderNodeTexImage')
        img.image = bpy.data.images.load(f'{root}/art/tree_tex/{tex}')
        col = nt.nodes.new('ShaderNodeVertexColor')
        col.layer_name = 'Col'
        nrm = nt.nodes.new('ShaderNodeVertexColor')
        nrm.layer_name = 'Nrm'
        sep = nt.nodes.new('ShaderNodeSeparateColor')
        nt.links.new(col.outputs['Color'], sep.inputs[0])
        mul = nt.nodes.new('ShaderNodeVectorMath')
        mul.operation = 'SCALE'
        nt.links.new(img.outputs['Color'], mul.inputs[0])
        toned = nt.nodes.new('ShaderNodeMath')
        toned.operation = 'MULTIPLY'
        toned.inputs[1].default_value = tone
        nt.links.new(sep.outputs[0], toned.inputs[0])
        nt.links.new(toned.outputs[0], mul.inputs['Scale'])
        last = em.outputs[0]
        if alpha:
            mix = nt.nodes.new('ShaderNodeMixShader')
            tr = nt.nodes.new('ShaderNodeBsdfTransparent')
            gt = nt.nodes.new('ShaderNodeMath')
            gt.operation = 'GREATER_THAN'
            gt.inputs[1].default_value = 0.4
            nt.links.new(img.outputs['Alpha'], gt.inputs[0])
            nt.links.new(gt.outputs[0], mix.inputs[0])
            nt.links.new(tr.outputs[0], mix.inputs[1])
            nt.links.new(em.outputs[0], mix.inputs[2])
            last = mix.outputs[0]
        nt.links.new(last, out.inputs['Surface'])
        return mat, nt, em, mul.outputs[0], nrm.outputs['Color']

    ow, ol = obj(wood, 'wood'), obj(leaf, 'leaf')
    # The same bark the near models draw: tree_bark.gdshader's tone over its AO mix, and for birch the
    # bark_far it has gone to by this range.
    mw, ntw, emw, aw, nw = material('w', f'{species}_bark_a.png', False, 0.68 if species == 'poplar' else 0.59 if species == 'birch' else 0.95)
    ml, ntl, eml, al, nl = material('l', f'{species}_leaf_a.png', True)
    ow.data.materials.append(mw)
    ol.data.materials.append(ml)

    pts = np.vstack([np.asarray(wood.p)[np.unique(np.asarray(wood.i))], np.asarray(leaf.p)])
    lo, hi = pts.min(0), pts.max(0)
    centre = (lo + hi) * 0.5
    radius = float(np.linalg.norm(pts - centre, axis=1).max()) * 1.02
    cam_data = bpy.data.cameras.new('cam')
    cam_data.type = 'ORTHO'
    cam_data.ortho_scale = radius * 2
    cam_data.clip_end = radius * 6
    cam = bpy.data.objects.new('cam', cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 12
    scene.cycles.use_denoising = False
    scene.cycles.use_adaptive_sampling = False
    scene.cycles.max_bounces = 0
    scene.cycles.transparent_max_bounces = 32
    scene.render.use_persistent_data = True
    scene.render.film_transparent = True
    scene.render.resolution_x = scene.render.resolution_y = FRAME
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGBA'
    d = os.path.join(outdir, name).replace('\\', '/')
    os.makedirs(d, exist_ok=True)
    with open(f'{d}/meta.json', 'w') as f:
        json.dump(dict(centre=to_gltf([centre])[0].tolist(), radius=radius), f)
    for mode in ('a', 'n'):
        scene.view_settings.view_transform = 'Standard' if mode == 'a' else 'Raw'
        ntw.links.new(aw if mode == 'a' else nw, emw.inputs['Color'])
        ntl.links.new(al if mode == 'a' else nl, eml.inputs['Color'])
        for j in range(GRID):
            for i in range(GRID):
                path = f'{d}/{mode}_{i}_{j}.png'
                dirv = frame_dir(i, j)
                cam.location = Vector(centre + dirv * radius * 3)
                cam.rotation_mode = 'QUATERNION'
                cam.rotation_quaternion = Vector(dirv).to_track_quat('Z', 'Y')
                scene.render.filepath = path
                bpy.ops.render.render(write_still=True)
        print(name, mode, 'frames done', flush=True)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    frames, render, names = None, True, []
    i = 0
    while i < len(argv):
        if argv[i] == '--frames':
            frames = argv[i + 1]
            i += 1
        elif argv[i] == '--no-render':
            render = False
        else:
            names.append(argv[i])
        i += 1
    os.makedirs('art/trees', exist_ok=True)
    open('art/trees/.gdignore', 'w').close()
    if render:
        try:
            import bpy
            prefs = bpy.context.preferences.addons['cycles'].preferences
            prefs.compute_device_type = 'OPTIX'
            prefs.get_devices()
            for dev in prefs.devices:
                dev.use = dev.type == 'OPTIX'
            bpy.context.scene.cycles.device = 'GPU'
            print('cycles on OptiX', flush=True)
        except Exception as e:
            print('cycles on CPU:', e, flush=True)
    index = {}
    if os.path.exists('art/trees/index.json'):
        with open('art/trees/index.json') as f:
            index = json.load(f)
    for name in names or MODELS:
        m = MODELS[name]
        lods, info = build(name, m)
        write_glb(f'art/trees/{name}.glb', lods)
        index[name] = info
        with open('art/trees/index.json', 'w') as f:
            json.dump(index, f, indent=1, sort_keys=True)
        if render and frames:
            render_frames(name, m, lods, frames)


main()
