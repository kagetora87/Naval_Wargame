#!/usr/bin/env python3
"""Measures the exported tree meshes for wood passing through wood. Run from godot/:

    python tools/treecheck.py [--dir art/trees] [--json out.json] [model ...]

Reads each GLB rather than trusting the generator. Every connected tube in a LOD's bark primitive is
rebuilt as capsules from its own vertex rings, then every pair of tubes is tested.

Allowed, and counted separately: the joint where a tube leaves its parent, meaning the stretch of the
child within 2.5 parent radii of its own start; forks, where two tubes share a parent and both are still
that close to their starts; stems fused in the root flare below 0.9 m; a root running into a neighbouring stem's flare below 0.35 m; anything below the origin plane, which is always under soil.
"""
import json
import glob
import os
import struct
import sys

import numpy as np

COMPONENT = {5126: ('<f', 4), 5125: ('<I', 4)}
WIDTH = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}
NORMALS = {}


def load(path):
    with open(path, 'rb') as f:
        data = f.read()
    n = struct.unpack('<I', data[12:16])[0]
    doc = json.loads(data[20:20 + n])
    blob = data[20 + n + 8:]

    def accessor(i):
        a = doc['accessors'][i]
        v = doc['bufferViews'][a['bufferView']]
        fmt, size = COMPONENT[a['componentType']]
        w = WIDTH[a['type']]
        arr = np.frombuffer(blob, fmt, a['count'] * w, v['byteOffset'])
        return arr.reshape(-1, w) if w > 1 else arr

    lods = {}
    for mesh in doc['meshes']:
        prim = mesh['primitives'][0]
        lods[mesh['name']] = (accessor(prim['attributes']['POSITION']), accessor(prim['indices']))
        NORMALS[path, mesh['name']] = accessor(prim['attributes']['NORMAL'])
    return lods


def tubes(p, idx):
    """Each connected tube as ring centres and radii, in generator order."""
    parent = np.arange(len(p))

    def find(a):
        while parent[a] != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a

    for t in idx.reshape(-1, 3):
        ra = find(t[0])
        parent[find(t[1])] = ra
        parent[find(t[2])] = ra
    roots = np.array([find(i) for i in range(len(p))])
    out = []
    # In the order the generator wrote them, so a caller can map a tube back to its stem.
    for r in roots[np.sort(np.unique(roots, return_index=True)[1])]:
        v = p[roots == r]
        # A ring closes on a seam vertex at the same place as its first.
        size = 3
        while size < len(v) and np.linalg.norm(v[size] - v[0]) > 1e-4:
            size += 1
        size += 1
        rings = v[:len(v) // size * size].reshape(-1, size, 3)[:, :-1]
        centres = rings.mean(1)
        radii = np.linalg.norm(rings - centres[:, None], axis=2).mean(1)
        out.append((centres, radii))
    return out


def seg_seg(a, b, c, d):
    """Closest distance and parameters between every segment a-b and every segment c-d."""
    d1, d2 = b - a, d - c
    r = a[:, None] - c[None]
    aa = np.sum(d1 * d1, 1)[:, None]
    ee = np.sum(d2 * d2, 1)[None]
    ff = np.sum(d2[None] * r, 2)
    cc = np.sum(d1[:, None] * r, 2)
    bb = d1 @ d2.T
    den = np.maximum(aa * ee - bb * bb, 1e-12)
    s = np.clip((bb * ff - cc * ee) / den, 0, 1)
    t = np.clip((bb * s + ff) / np.maximum(ee, 1e-12), 0, 1)
    s = np.clip((bb * t - cc) / np.maximum(aa, 1e-12), 0, 1)
    gap = (a[:, None] + d1[:, None] * s[..., None]) - (c[None] + d2[None] * t[..., None])
    return np.sqrt(np.sum(gap * gap, 2)), s, t


def along(tube):
    return np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(tube[0], axis=0), axis=1))])


def inside_out(p, idx, n):
    """Share of triangles wound against their own normals. Back-face culling removes those, so a tube
    wound the wrong way shows its far wall and whatever is inside it."""
    t = np.asarray(idx).reshape(-1, 3)
    face = np.cross(p[t[:, 1]] - p[t[:, 0]], p[t[:, 2]] - p[t[:, 0]])
    return float(np.mean(np.sum(face * n[t[:, 0]], 1) < 0))


def check(path):
    out = {}
    for lod, (p, idx) in load(path).items():
        out[lod] = pairs(p, idx)
        out[lod]['inside_out'] = round(inside_out(p, idx, NORMALS[path, lod]), 3)
    return out


def pairs(p, idx):
    """Tests one LOD's wood; p is y up, as exported."""
    if True:
        tb = tubes(p, idx)
        ends = []
        for t in tb:
            s = along(t)
            ends.append(s)
        boxes = [(t[0].min(0) - t[1].max(), t[0].max(0) + t[1].max()) for t in tb]
        # Who each tube leaves: the tube whose axis is nearest its first ring.
        parents = {}
        for i, (c, r) in enumerate(tb):
            best, gap = None, 1e9
            for j, (c2, r2) in enumerate(tb):
                if i == j or not np.all(boxes[j][0] - 0.1 <= c[0]) or not np.all(c[0] <= boxes[j][1] + 0.1):
                    continue
                dist, _, t = seg_seg(c[:1], c[:1] + 1e-6, c2[:-1], c2[1:])
                k = int(dist[0].argmin())
                rj = r2[k] + (r2[k + 1] - r2[k]) * t[0, k]
                if dist[0, k] - rj < gap:
                    best, gap = j, dist[0, k] - rj
            if best is not None and gap < r[0] * 2.5 + 0.02 and c[0][1] > -0.6:
                parents[i] = best                # a stem rising from below ground leaves nothing
        ends_out = 0
        for i, j in parents.items():
            c, r = tb[i]
            c2, r2 = tb[j]
            dist, _, t = seg_seg(c[:1], c[:1] + 1e-6, c2[:-1], c2[1:])
            k = int(dist[0].argmin())
            over = dist[0, k] + r[0] - (r2[k] + (r2[k + 1] - r2[k]) * t[0, k])
            if over > 0.005:         # under 5 mm is a twig tip's own width
                ends_out += 1
        bad, joints = [], 0
        for i in range(len(tb)):
            for j in range(i + 1, len(tb)):
                if np.any(boxes[i][1] < boxes[j][0]) or np.any(boxes[j][1] < boxes[i][0]):
                    continue
                ci, ri = tb[i]
                cj, rj = tb[j]
                dist, s, t = seg_seg(ci[:-1], ci[1:], cj[:-1], cj[1:])
                ra = ri[:-1, None] + (ri[1:] - ri[:-1])[:, None] * s
                rb = rj[:-1][None] + (rj[1:] - rj[:-1])[None] * t
                hit = dist < ra + rb
                if not hit.any():
                    continue
                allowed = True
                for a, b in zip(*np.nonzero(hit)):
                    li = ends[i][a] + (ends[i][a + 1] - ends[i][a]) * s[a, b]
                    lj = ends[j][b] + (ends[j][b + 1] - ends[j][b]) * t[a, b]
                    pa, pb = ci[a], cj[b]
                    fused = max(pa[1], pb[1]) < 0.9 and parents.get(i) is None and parents.get(j) is None
                    fused = fused or (max(pa[1], pb[1]) < 0.35 and (parents.get(i) is None or parents.get(j) is None))
                    if max(pa[1], pb[1]) < 0.0:
                        ok = True                # below the origin plane: always under the soil
                    elif parents.get(i) == j:
                        ok = li <= 2.5 * rj[b] + 2 * ri[0]
                    elif parents.get(j) == i:
                        ok = lj <= 2.5 * ri[a] + 2 * rj[0]
                    elif parents.get(i) is not None and parents.get(i) == parents.get(j):
                        rp = tb[parents[i]][1].max()
                        ok = li <= 2.5 * max(rp, ri[0]) and lj <= 2.5 * max(rp, rj[0])
                    else:
                        ok = fused
                    if not ok:
                        allowed = False
                        break
                if allowed:
                    joints += 1
                else:
                    depth = float((ra + rb - dist)[hit].max())
                    bad.append((i, j, round(depth, 3), [round(float(x), 2) for x in ci[a]]))
        return dict(tubes=len(tb), bad_pairs=len(bad), ends_out=ends_out, allowed_joints=joints, worst=sorted(bad, key=lambda b: -b[2])[:3], all=[b[:2] for b in bad])


def main():
    args = sys.argv[1:]
    folder, dump, names = 'art/trees', None, []
    while args:
        a = args.pop(0)
        if a == '--dir':
            folder = args.pop(0)
        elif a == '--json':
            dump = args.pop(0)
        else:
            names.append(a)
    paths = [f'{folder}/{n}.glb' for n in names] or sorted(glob.glob(f'{folder}/*.glb'))
    total, out = 0, {}
    for path in paths:
        name = os.path.basename(path)[:-4]
        r = check(path)
        out[name] = r
        for v in r.values():
            del v['all']
        line = '  '.join(f"{k}: {v['bad_pairs']}/{v['tubes']}" for k, v in r.items())
        total += sum(v['bad_pairs'] for v in r.values())
        ends = sum(v['ends_out'] for v in r.values())
        print(f'{name:10} intersecting pairs / tubes  {line}   joints allowed {r["LOD0"]["allowed_joints"]}   ends outside parent {ends}   inside-out {r['LOD0']['inside_out']:.0%}', flush=True)
    print('total intersecting pairs', total)
    if dump:
        with open(dump, 'w') as f:
            json.dump(dict(total=total, models=out), f, indent=1)


if __name__ == '__main__':
    main()
