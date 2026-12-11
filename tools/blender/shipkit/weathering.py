# Shared ship kit: standard weathering preset over ../grime.py (docs/workflows/ship-weathering.md, ship-kit.md).
# The T-AOE-6 recipe (critic-tested twice) with the ship-specific parts passed in: which parts are hull, blocks,
# funnels and posts, where the scuppers / hawse pipes / stations / exhausts are, and the waterline height.
#   from shipkit import weathering as W
#   def paint(meshes, ao, ao_size, path, size=None):
#       W.standard(meshes, ao, ao_size, path, boot=0.8, blocks=(...), funnels=(...), runs=[...], size=size)
import os, sys
import numpy as np
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
import grime as G


def c(r, g, b):
    """sRGB 0-255 -> linear 0-1 (the atlas is painted in linear)."""
    v = np.array([r, g, b], np.float32) / 255.0
    return tuple(np.where(v <= 0.04045, v / 12.92, ((v + 0.055) / 1.055) ** 2.4))


RUST0, RUST1 = c(104, 74, 54), c(80, 62, 50)        # brown, not orange (T-AOE critic 1)
SOOT = c(28, 26, 24)


def standard(meshes, ao, ao_size, path, boot, blocks=(), funnels=(), posts=(), post_prefixes=(), runs=(), hawse=(),
             stations=(), hull=("Hull",), dry_patch_z=4.0, paint=c(160, 166, 170), streak=(c(100, 104, 104), c(120, 124, 124)),
             block_streak=(c(98, 100, 98), c(126, 128, 128)), slime=c(74, 76, 52), salt=c(205, 208, 206),
             plume_dir=(0, -1, -0.45), plume_len=22.0, plume_w=6.0, skip=("Glass", "Flag", "Light", "Net"), size=None,
             extra=None, report=("Hull",)):
    """Paint the weathering atlas. runs: rust weep points (scuppers, discharges, hawse pipes; order sets the random
    streaks); hawse: points that also get a round rust stain (anchor pockets); stations: oily deck patches (UNREP, winches); exhausts are the Exhaust_* empties. extra(g, m) is
    called before saving with a dict of the masks, for ship-only touches."""
    import bpy
    GS = size or min(4096, ao_size)
    g = G.Grime(meshes, size=GS, ao=ao, ao_size=ao_size, skip=skip)
    p_, n_ = g.p, g.n
    z = p_[:, 2]
    hm = g.part(*hull)
    outer = hm & ((p_[:, 0] * n_[:, 0]) > 0) & (np.abs(n_[:, 2]) < 0.7)
    dry = outer & (z > boot + 0.05)
    bl = g.part(*blocks) if blocks else np.zeros_like(hm)
    fu = g.part(*funnels) if funnels else np.zeros_like(hm)
    po = g.part(*posts) if posts else np.zeros_like(hm)
    for o in meshes:
        if post_prefixes and o.name.startswith(tuple(post_prefixes)):
            po |= g.part(o.name)
    decks = g.up & ~fu

    g.band(outer, boot, boot + 0.7, 0.5, slime, seed=23)                                   # slime just above the boot top
    g.band(outer & (z > boot + 0.5), boot + 0.5, boot + 1.6, 0.08, salt, seed=24, noise=0.8)   # salt
    g.patches(dry & (z > dry_patch_z), 0.1, paint, scale=6.0, cover=0.35, seed=21)        # touch-up paint patches
    g.edge_streaks(dry, density=0.06, length=(1.5, 5.0), strength=0.25, width=0.25, seed=35, c0=streak[0], c1=streak[1])
    g.edge_streaks(dry, density=0.008, length=(2.0, 5.0), strength=0.45, width=0.3, seed=31, c0=RUST0, c1=RUST1)
    g.edge_streaks(bl | fu | po, density=0.25, length=(0.5, 2.5), strength=0.35, width=0.14, seed=34,
                   c0=block_streak[0], c1=block_streak[1])
    g.edge_streaks(bl | po, density=0.04, length=(0.5, 2.0), strength=0.4, width=0.12, seed=32, c0=RUST0, c1=RUST1)
    if runs:
        g.point_streaks(list(runs), dry, length=3.2, width=0.45, strength=0.8, seed=41, c0=RUST0, c1=RUST1)
    if hawse:
        g.radial(list(hawse), 0.3, 2.0, dry, 0.6, RUST1, seed=43)
    g.chips(dry | bl | po, top_band=0.08, strength=0.4, rgb=c(100, 74, 56), cover=0.04, seed=51)
    g.crevice_dirt(bl | po, strength=0.3, rgb=c(80, 78, 72), ao_lo=0.4, ao_hi=0.75, seed=53)
    g.crevice_dirt(decks, strength=0.7, rgb=c(45, 40, 34), ao_lo=0.5, ao_hi=0.97, seed=61)
    g.patches(decks, 0.3, c(60, 56, 50), scale=2.0, cover=0.3, seed=62)
    if stations:
        g.radial(list(stations), 1.5, 4.5, decks, 0.5, c(40, 36, 30), seed=71)             # oily round the stations
    ex = [tuple(o.matrix_world.translation) for o in bpy.data.objects if o.name.startswith("Exhaust_")]
    print("weather: exhausts", len(ex))
    g.radial(ex, 1.2, 3.0, None, 0.95, SOOT, seed=81)
    if funnels:
        top = np.clip(1 - (g.ztop - z) / 1.5, 0, 1) ** 1.5
        g.over(top * 0.6 * (0.55 + 0.45 * G.fbm(p_, 0.5, 3, 82)), SOOT, fu)
    for e in ex:
        g.plume(e, plume_dir, plume_len, plume_w, g.up, 0.35, SOOT, seed=83)
    if extra:
        extra(g, {"hull": hm, "outer": outer, "dry": dry, "blocks": bl, "funnels": fu, "posts": po, "decks": decks})
    for nm in report:
        m = g.part(nm)
        if m.any():
            print("weather: %-12s cover %.0f%%  mean a %.2f" % (nm, 100 * (g.a[m] > 0.1).mean(), g.a[m].mean()))
    os.makedirs(os.path.dirname(path), exist_ok=True)
    g.save(path)
    return g
