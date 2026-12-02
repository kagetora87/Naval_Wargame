#!/usr/bin/env python3
"""Builds the foliage atlases and packed bark maps the tree generator uses. Run from godot/:

    python tools/leafatlas.py [alder birch willow poplar shrub]

Sources are the CC0 ambientCG leaf scans and Poly Haven barks in art/source_cc0 (see
art/provenance.json). Leaves are cut out of each scan, then composited along drawn twigs into
sprays (cells 0-4 of a 3 x 3 atlas) and into dense clumps of sprays (cells 5-8) for the low LODs.

art/tree_tex/<species>_leaf_a.png  sRGB albedo, A = opacity
art/tree_tex/<species>_leaf_n.png  R,G = OpenGL normal, B = roughness, A = translucency
art/tree_tex/<species>_bark_a.png  sRGB albedo
art/tree_tex/<species>_bark_n.png  R,G = OpenGL normal, B = roughness, A = ambient occlusion

art/tree_tex holds a .gdignore: scripts/River/Forest.cs loads these straight from disk.
"""
import os
import sys

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as ndi

SRC = 'art/source_cc0'
OUT = 'art/tree_tex'
CELL = 682                       # atlas cell in pixels: 3 x CELL plus the gutter makes 2048
SS = 2                           # supersampling while compositing

SPECIES = {
    # leaf set, bark, leaf length as a fraction of a cell, leaves per spray, droop,
    # target sRGB means of the leaves and the bark
    'alder':  dict(leaf='LeafSet024', bark='bark_brown_02', frac=0.17, count=30, droop=0.05, fan=(-44, -15, 15, 44), reach=0.62, tint=(0.25, 0.34, 0.15), barktint=(0.33, 0.30, 0.27)),
    'birch':  dict(leaf='LeafSet014', bark='japanese_sycamore', frac=0.12, count=44, droop=0.25, fan=(-34, -8, 22), reach=0.8, tint=(0.32, 0.40, 0.17), barktint=(0.74, 0.72, 0.68)),
    'willow': dict(leaf='LeafSet013', bark='bark_willow', frac=0.20, count=46, droop=0.45, fan=(-10, 12), reach=0.9, tint=(0.33, 0.39, 0.22), barktint=(0.30, 0.26, 0.22)),
    'poplar': dict(leaf='LeafSet023', bark='tree_bark_03', frac=0.16, count=32, droop=0.10, fan=(-40, -10, 22, 48), reach=0.6, tint=(0.26, 0.37, 0.16), barktint=(0.46, 0.44, 0.38)),
    # Spruce: needles are drawn here (no CC0 needle scan in the library); tree_bark_03 graded to a grey-brown scaly bark.
    'spruce': dict(needles=True, bark='tree_bark_03', frac=0.05, count=700, droop=0.08, fan=(-50, -26, 0, 26, 50), reach=0.66, tint=(0.085, 0.13, 0.075), barktint=(0.29, 0.26, 0.23)),
    'shrub':  dict(leaf='LeafSet022', bark='bark_brown_02', frac=0.16, count=30, droop=0.10, fan=(-46, 0, 46), reach=0.6, tint=(0.27, 0.35, 0.16), barktint=(0.30, 0.27, 0.23)),
}


def load(path, mode='RGB'):
    return np.asarray(Image.open(path).convert(mode), dtype=np.float32) / 255.0


def rotate(a, deg):
    chans = [Image.fromarray(a[..., c], 'F').rotate(deg, Image.BILINEAR, expand=True) for c in range(a.shape[2])]
    return np.dstack([np.asarray(c) for c in chans])


def rotate_normal(nr, deg):
    """Rotates the image and the tangent-space vectors in it."""
    out = rotate(nr, deg)
    x, y = out[..., 0] * 2 - 1, out[..., 1] * 2 - 1
    r = np.radians(deg)
    c, s = np.cos(r), np.sin(r)
    out[..., 0], out[..., 1] = (x * c - y * s) * 0.5 + 0.5, (x * s + y * c) * 0.5 + 0.5
    return out


def cut_leaves(stem):
    """Every leaf in a scan as rgba plus normal, tip up."""
    base = f'{SRC}/{stem}/{stem}_2K-JPG'
    color, opacity = load(f'{base}_Color.jpg'), load(f'{base}_Opacity.jpg', 'L')
    normal, rough = load(f'{base}_NormalGL.jpg'), load(f'{base}_Roughness.jpg', 'L')
    labels, _ = ndi.label(opacity > 0.5)
    leaves = []
    for i, box in enumerate(ndi.find_objects(labels)):
        if (labels[box] == i + 1).sum() < 6000:
            continue
        pad = 6
        y0, y1 = max(box[0].start - pad, 0), box[0].stop + pad
        x0, x1 = max(box[1].start - pad, 0), box[1].stop + pad
        a = opacity[y0:y1, x0:x1] * ndi.binary_dilation(labels[y0:y1, x0:x1] == i + 1, iterations=4)
        ys, xs = np.nonzero(a > 0.5)
        pts = np.stack([xs - xs.mean(), ys - ys.mean()], 1)
        _, v = np.linalg.eigh(pts.T @ pts)
        ax = v[:, 1]
        t = pts @ ax
        # The stem end is the thin end: compare widths near both tips.
        perp = np.abs(pts @ v[:, 0])
        lo, hi = np.quantile(t, 0.12), np.quantile(t, 0.88)
        if perp[t < lo].mean() < perp[t > hi].mean():
            ax = -ax                                    # ax now runs stem to tip
        angle = np.degrees(np.arctan2(ax[0], -ax[1]))    # image rotation that brings the tip up
        rgba = np.dstack([color[y0:y1, x0:x1], a])
        nr = np.dstack([normal[y0:y1, x0:x1, :2], rough[y0:y1, x0:x1], a])
        leaves.append(dict(rgba=rotate(rgba, angle), nr=rotate_normal(nr, angle)))
    print(stem, 'leaves', len(leaves), flush=True)
    return leaves


def needle_sprites(rng, n=8):
    """Single needles, tip up: a narrow, slightly curved blade, darker at the edges, rounded like a four-sided needle."""
    out = []
    for k in range(n):
        h, w = 200, 34
        y, x = np.mgrid[0:h, 0:w].astype(np.float32)
        t = y / h
        bow = (rng.uniform(-0.15, 0.15)) * (t - 0.5) ** 2 * w * 2
        half = (w * 0.46) * np.sqrt(np.clip(np.sin(np.pi * (0.04 + 0.92 * t)), 0, 1))
        u = (x - w / 2 - bow) / np.maximum(half, 0.5)
        a = np.clip(1.0 - np.abs(u), 0, 1) ** 0.6 * (half > 0.6)
        shade = 0.75 + 0.35 * (1 - np.abs(u)) * rng.uniform(0.9, 1.1)
        col = np.dstack([0.10 * shade, 0.17 * shade, 0.08 * shade])
        nx = np.clip(0.5 + 0.45 * u, 0, 1)
        nr = np.dstack([nx, np.full_like(nx, 0.5), np.full_like(nx, 0.82), a])
        out.append(dict(rgba=np.dstack([col, a]).astype(np.float32), nr=nr.astype(np.float32)))
    return out


def scaled(a, h):
    f = h / a.shape[0]
    w = max(int(a.shape[1] * f), 4)
    return np.dstack([np.asarray(Image.fromarray(a[..., c], 'F').resize((w, int(h)), Image.BILINEAR)) for c in range(a.shape[2])])


def over(dst_c, dst_n, dst_a, sprite_c, sprite_n, x, y):
    """Pastes a sprite centred on x, y; opacity comes from sprite_c's alpha."""
    h, w = sprite_c.shape[:2]
    x0, y0 = int(x - w / 2), int(y - h / 2)
    sx, sy = max(-x0, 0), max(-y0, 0)
    ex, ey = min(dst_a.shape[1] - x0, w), min(dst_a.shape[0] - y0, h)
    if ex <= sx or ey <= sy:
        return
    a = sprite_c[sy:ey, sx:ex, 3:4]
    ys, xs = slice(y0 + sy, y0 + ey), slice(x0 + sx, x0 + ex)
    dst_c[ys, xs] += (sprite_c[sy:ey, sx:ex, :3] - dst_c[ys, xs]) * a
    dst_n[ys, xs] += (sprite_n[sy:ey, sx:ex, :3] - dst_n[ys, xs]) * a
    dst_a[ys, xs] = np.maximum(dst_a[ys, xs], a[..., 0])


def twig_path(rng, size, angle, length):
    """Quadratic curve from the stem at the bottom centre, fanning out by angle."""
    a = np.radians(angle + rng.uniform(-9, 9))
    p0 = np.array([0.5, 1.0])
    p2 = p0 + np.array([np.sin(a), -np.cos(a)]) * length
    p1 = p0 + np.array([np.sin(a * 0.35), -np.cos(a * 0.35)]) * length * 0.55
    t = np.linspace(0, 1, 40)[:, None]
    return ((1 - t) ** 2 * p0 + 2 * (1 - t) * t * p1 + t ** 2 * p2) * size


def spray(rng, leaves, sp):
    size = CELL * SS
    c = np.zeros((size, size, 3), np.float32)
    n = np.zeros((size, size, 3), np.float32) + (0.5, 0.5, 0.8)
    paths = [twig_path(rng, size, f, sp['reach'] * rng.uniform(0.82, 1.0)) for f in sp['fan']]
    # Drawn first, so leaves cover it.
    twig = Image.new('L', (size, size), 0)
    d = ImageDraw.Draw(twig)
    for path in paths:
        for i in range(len(path) - 1):
            d.line([tuple(path[i]), tuple(path[i + 1])], fill=255, width=max(int(8 - i * 0.14), 3))
    a = np.array(twig, dtype=np.float32) / 255.0
    c[a > 0.5] = (0.17, 0.13, 0.09)
    n[a > 0.5] = (0.5, 0.5, 0.75)
    last = len(paths[0]) - 1
    for k in rng.permutation(sp['count']):
        path = paths[k % len(paths)]
        t = 0.28 + 0.72 * rng.uniform() ** 0.8           # leaves start where the twigs part
        at = path[int(np.clip(t * 0.97 + 0.03, 0, 1) * last)]
        ahead = path[min(int(t * last) + 2, last)] - path[max(int(t * last) - 2, 0)]
        along = np.degrees(np.arctan2(ahead[0], -ahead[1]))
        side = 1 if k % 2 else -1
        lean = along + side * (rng.uniform(30, 80) * (1 - 0.4 * t) + sp['droop'] * 60)
        leaf = leaves[rng.integers(len(leaves))]
        h = size * sp['frac'] * rng.uniform(0.7, 1.15) * (1.08 - 0.35 * t)
        rgba, nr = rotate(scaled(leaf['rgba'], h), -lean), rotate_normal(scaled(leaf['nr'], h), -lean)
        # A tilt per leaf: shading and gloss differ leaf to leaf, the way a real spray glints.
        tx, ty = rng.normal(0, 0.28, 2)
        nr[..., 0] = np.clip(nr[..., 0] + tx * 0.5, 0, 1)
        nr[..., 1] = np.clip(nr[..., 1] + ty * 0.5, 0, 1)
        warm = rng.uniform(-0.05, 0.07)
        rgba[..., :3] = np.clip(rgba[..., :3] * rng.uniform(0.74, 1.12) * np.array([1 + warm, 1, 1 - warm]), 0, 1)
        # Offset along the leaf so its stem, not its middle, sits on the twig.
        r = np.radians(lean)
        over(c, n, a, rgba, nr, at[0] + np.sin(r) * h * 0.48, at[1] - np.cos(r) * h * 0.48)
    return c, n, a


def clump(rng, sprays):
    """Dozens of sprays on one card: what a low LOD card shows instead of a few giant leaves."""
    size = CELL * SS
    c = np.zeros((size, size, 3), np.float32)
    n = np.zeros((size, size, 3), np.float32) + (0.5, 0.5, 0.8)
    a = np.zeros((size, size), np.float32)
    jobs = [(np.sqrt(rng.uniform()) * size * 0.40, rng.uniform(0, 2 * np.pi), rng.integers(len(sprays)), rng.uniform(0, 360)) for _ in range(30)]
    for r, th, s, deg in sorted(jobs, key=lambda j: -j[0]):        # rim first, so the centre stays lit and full
        sc, sn, sa = sprays[s]
        h = size * rng.uniform(0.30, 0.42)
        rgba, nr = rotate(scaled(np.dstack([sc, sa]), h), deg), rotate_normal(scaled(np.dstack([sn, sa]), h), deg)
        rgba[..., :3] *= 0.72 + 0.34 * (r / (size * 0.4)) * rng.uniform(0.7, 1.15)
        over(c, n, a, rgba, nr, size / 2 + r * np.cos(th), size / 2 + r * np.sin(th))
    return c, n, a


def down(a):
    return np.asarray(Image.fromarray(a, 'F').resize((CELL, CELL), Image.LANCZOS))


def build_leaf(name, sp):
    rng = np.random.default_rng(sum(map(ord, name)) * 13)
    leaves = needle_sprites(rng) if sp.get('needles') else cut_leaves(sp['leaf'])
    sprays = [spray(rng, leaves, sp) for _ in range(5)]
    clumps = [clump(rng, sprays) for _ in range(4)]
    atlas_c = np.zeros((2048, 2048, 3), np.float32)
    atlas_n = np.zeros((2048, 2048, 3), np.float32) + (0.5, 0.5, 0.8)
    atlas_a = np.zeros((2048, 2048), np.float32)
    for i, (c, n, a) in enumerate(sprays + clumps):
        x, y = (i % 3) * 683, (i // 3) * 683
        atlas_a[y:y + CELL, x:x + CELL] = down(a)
        for k in range(3):
            atlas_c[y:y + CELL, x:x + CELL, k] = down(c[..., k])
            atlas_n[y:y + CELL, x:x + CELL, k] = down(n[..., k])
    # Grade the foliage to the valley's palette, then run the colour out past the cut so mips and
    # the alpha edge never pick up the black background.
    solid = atlas_a > 0.5
    atlas_c = np.clip(atlas_c * (np.array(sp['tint']) / atlas_c[solid].mean(0)), 0, 1)
    idx = ndi.distance_transform_edt(~solid, return_distances=False, return_indices=True)
    atlas_c = atlas_c[idx[0], idx[1]]
    atlas_n = atlas_n[idx[0], idx[1]]
    lum = atlas_c @ np.array([0.3, 0.6, 0.1])
    translucency = np.clip(0.55 + (lum - lum[solid].mean()) * 1.5, 0, 1)
    rough = np.clip(atlas_n[..., 2], 0.25, 0.9)
    save(np.dstack([atlas_c, atlas_a]), f'{OUT}/{name}_leaf_a.png')
    save(np.dstack([atlas_n[..., 0], atlas_n[..., 1], rough, translucency]), f'{OUT}/{name}_leaf_n.png')


def build_bark(name, sp):
    stem = sp['bark']
    size = 1024

    def scan(s, mode='RGB'):
        im = Image.open(f'{SRC}/{stem}/{stem}_{s}_2k.jpg').convert(mode).resize((size, size), Image.LANCZOS)
        return np.asarray(im, dtype=np.float32) / 255.0
    a, nm, r, ao = scan('diff'), scan('nor_gl'), scan('rough', 'L'), scan('ao', 'L')
    a = np.clip(a * (np.array(sp['barktint']) / a.reshape(-1, 3).mean(0)), 0, 1)
    save(a, f'{OUT}/{name}_bark_a.png')
    save(np.dstack([nm[..., 0], nm[..., 1], r, ao]), f'{OUT}/{name}_bark_n.png')


def save(a, path):
    a = np.nan_to_num(a, nan=0.5)
    mode = 'RGBA' if a.shape[2] == 4 else 'RGB'
    Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8), mode).save(path, compress_level=4)
    print(path, flush=True)


if __name__ == '__main__':
    os.makedirs(OUT, exist_ok=True)
    open(f'{OUT}/.gdignore', 'w').close()
    for species in sys.argv[1:] or SPECIES:
        build_leaf(species, SPECIES[species])
        build_bark(species, SPECIES[species])
