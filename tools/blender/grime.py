# Weathering atlas on UV2 (the AO atlas layout): rust streaks, grime, soot, chips, waterline slime and scuffs, painted
# per texel from the texel's world position and normal, so the wear sits where it would on the real ship (under deck
# edges, freeing ports, portholes, round the exhausts) instead of repeating with the tiled paint textures.
# Output: an sRGBA PNG "<ship>_grime.png" (colour + coverage). ModelRig.SetupMaterials lays it over the ship's
# materials as a UV2 detail layer (mix by alpha) when the file sits next to the AO atlas.
#
#   from grime import Grime
#   g = Grime(meshes, size=2048, ao=ao_pixels_rgba, ao_size=4096, skip=("Glass",))
#   g.edge_streaks(...); g.point_streaks(...); g.waterline(...); g.soot(...); ...
#   g.save(path)
import math
import numpy as np


def _hash(a, b=0, c=0):
    """Deterministic 0..1 hash of integer arrays."""
    h = (np.asarray(a, np.int64) * 73856093) ^ (np.asarray(b, np.int64) * 19349663) ^ (np.asarray(c, np.int64) * 83492791)
    h = (h ^ (h >> 13)) * 1274126177
    h = h ^ (h >> 16)
    return (h & 0xFFFFFF).astype(np.float32) / float(0xFFFFFF)


def vnoise(p, scale, seed=0):
    """3D value noise at world points p (N,3), feature size `scale` metres."""
    q = p / scale
    i = np.floor(q).astype(np.int64); f = q - i
    f = f * f * (3 - 2 * f)
    out = np.zeros(len(p), np.float32)
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                w = (f[:, 0] if dx else 1 - f[:, 0]) * (f[:, 1] if dy else 1 - f[:, 1]) * (f[:, 2] if dz else 1 - f[:, 2])
                out += w * _hash(i[:, 0] + dx + seed * 7919, i[:, 1] + dy, i[:, 2] + dz)
    return out


def fbm(p, scale, octaves=3, seed=0):
    s, a, tot = scale, 1.0, 0.0
    out = np.zeros(len(p), np.float32)
    for k in range(octaves):
        out += a * vnoise(p, s, seed + k); tot += a
        s *= 0.5; a *= 0.5
    return out / tot


def sstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


class Grime:
    def __init__(self, meshes, size=2048, ao=None, ao_size=None, skip=("Glass",), uv="UV2"):
        S = self.S = size
        P = np.zeros((S, S, 3), np.float32); N = np.zeros((S, S, 3), np.float32)
        O = np.full((S, S), -1, np.int16)
        self.names = []
        for oi, ob in enumerate(meshes):
            self.names.append(ob.name)
            if any(k in ob.name for k in skip) or uv not in ob.data.uv_layers:
                continue
            me = ob.data
            me.calc_loop_triangles()
            nt = len(me.loop_triangles)
            if nt == 0:
                continue
            loops = np.zeros(nt * 3, np.int32); me.loop_triangles.foreach_get("loops", loops)
            verts = np.zeros(nt * 3, np.int32); me.loop_triangles.foreach_get("vertices", verts)
            tn = np.zeros(nt * 3, np.float32); me.loop_triangles.foreach_get("normal", tn)
            co = np.zeros(len(me.vertices) * 3, np.float32); me.vertices.foreach_get("co", co)
            uvd = me.uv_layers[uv].data
            uvs = np.zeros(len(uvd) * 2, np.float32); uvd.foreach_get("uv", uvs)
            M = np.array(ob.matrix_world, np.float32)
            co = co.reshape(-1, 3) @ M[:3, :3].T + M[:3, 3]
            Rn = np.linalg.inv(M[:3, :3]).T
            tn = tn.reshape(-1, 3) @ Rn.T
            tn /= np.maximum(np.linalg.norm(tn, axis=1, keepdims=True), 1e-9)
            tuv = uvs.reshape(-1, 2)[loops].reshape(nt, 3, 2) * S
            tp = co[verts].reshape(nt, 3, 3)
            for t in range(nt):
                a, b, c = tuv[t]
                x0 = max(int(math.floor(min(a[0], b[0], c[0]))), 0); x1 = min(int(math.ceil(max(a[0], b[0], c[0]))), S - 1)
                y0 = max(int(math.floor(min(a[1], b[1], c[1]))), 0); y1 = min(int(math.ceil(max(a[1], b[1], c[1]))), S - 1)
                if x1 < x0 or y1 < y0:
                    continue
                den = (b[1] - c[1]) * (a[0] - c[0]) + (c[0] - b[0]) * (a[1] - c[1])
                if abs(den) < 1e-12:
                    continue
                xs = np.arange(x0, x1 + 1) + 0.5; ys = np.arange(y0, y1 + 1) + 0.5
                X, Y = np.meshgrid(xs, ys)
                w0 = ((b[1] - c[1]) * (X - c[0]) + (c[0] - b[0]) * (Y - c[1])) / den
                w1 = ((c[1] - a[1]) * (X - c[0]) + (a[0] - c[0]) * (Y - c[1])) / den
                w2 = 1 - w0 - w1
                m = (w0 > -0.15) & (w1 > -0.15) & (w2 > -0.15)
                if not m.any():
                    continue
                yy, xx = np.nonzero(m)
                W = np.stack([w0[m], w1[m], w2[m]], 1).clip(0, 1)
                W /= W.sum(1, keepdims=True)
                P[yy + y0, xx + x0] = W @ tp[t]
                N[yy + y0, xx + x0] = tn[t]
                O[yy + y0, xx + x0] = oi
        self.valid = O >= 0
        self.P, self.N, self.O = P, N, O
        idx = np.nonzero(self.valid)
        self.idx = idx
        self.p = P[idx]; self.n = N[idx]; self.o = O[idx]
        if ao is not None:
            k = (ao_size or S) // S
            a = np.asarray(ao, np.float32).reshape(ao_size or S, ao_size or S, 4)[::max(k, 1), ::max(k, 1), 0]
            self.ao = a[idx]
        else:
            self.ao = np.ones(len(self.p), np.float32)
        self.rgb = np.zeros((len(self.p), 3), np.float32)
        self.a = np.zeros(len(self.p), np.float32)
        # wall top per texel: highest z of the same part in the same 0.3 m column, facing the same way
        q = np.floor(self.p[:, :2] / 0.3).astype(np.int64)
        face = np.round(np.arctan2(self.n[:, 1], self.n[:, 0]) / (math.pi / 4)).astype(np.int64) % 8
        key = ((self.o.astype(np.int64) * 4099 + q[:, 0]) * 8191 + q[:, 1]) * 8 + face
        uk, inv = np.unique(key, return_inverse=True)
        top = np.full(len(uk), -1e9, np.float32)
        np.maximum.at(top, inv, self.p[:, 2])
        self.ztop = top[inv]
        tan = np.stack([-self.n[:, 1], self.n[:, 0], np.zeros(len(self.n))], 1)
        tan /= np.maximum(np.linalg.norm(tan, axis=1, keepdims=True), 1e-6)
        self.along = (self.p * tan).sum(1)
        self.vert = np.abs(self.n[:, 2]) < 0.4
        self.up = self.n[:, 2] > 0.7
        print("grime: %d texels from %d parts" % (len(self.p), len(meshes)))

    def part(self, *names):
        ids = [i for i, n in enumerate(self.names) if any(n == k or n == "Fine_" + k for k in names)]
        return np.isin(self.o, ids)

    def over(self, alpha, rgb, mask=None):
        """Composite a layer (alpha per texel, colour per texel or constant) over what is there."""
        a = np.clip(alpha, 0, 1).astype(np.float32)
        if mask is not None:
            a = a * mask
        rgb = np.broadcast_to(np.asarray(rgb, np.float32), self.rgb.shape)
        na = a + self.a * (1 - a)
        self.rgb = np.where(na[:, None] > 1e-6, (rgb * a[:, None] + self.rgb * (self.a * (1 - a))[:, None]) / np.maximum(na, 1e-6)[:, None], self.rgb)
        self.a = na

    # ------------------------------------------------------------------ layers
    def edge_streaks(self, mask, density=0.35, length=(0.3, 1.4), strength=0.5, width=0.09, seed=1,
                     c0=(0.29, 0.16, 0.08), c1=(0.62, 0.38, 0.2)):
        """Rust/dirt runs hanging from the top edge of vertical walls (deck edges, bulwark tops, coamings)."""
        m = mask & self.vert
        col = np.floor(self.along / width).astype(np.int64)
        oid = self.o.astype(np.int64)
        r1 = _hash(col, oid, seed); r2 = _hash(col, oid, seed + 1); r3 = _hash(col, oid, seed + 2)
        L = length[0] + (length[1] - length[0]) * r2
        dz = self.ztop - self.p[:, 2]
        t = np.clip(dz / L, 0, 1)
        f = (r1 < density) * (1 - t) ** 1.4 * (dz > 0.0) * (0.45 + 0.55 * r3)
        f *= 0.6 + 0.4 * vnoise(self.p * np.array([1, 1, 0.2]), 0.25, seed)
        rgb = np.asarray(c0) + (np.asarray(c1) - np.asarray(c0)) * t[:, None]
        self.over(f * strength, rgb, m)

    def point_streaks(self, pts, mask=None, length=1.0, width=0.12, strength=0.6, seed=3,
                      c0=(0.29, 0.16, 0.08), c1=(0.62, 0.38, 0.2)):
        """Runs below point sources (portholes, freeing ports, hawse pipes): pts = [(x, y, z)]."""
        base = self.vert if mask is None else (self.vert & mask)
        for k, s in enumerate(pts):
            s = np.asarray(s, np.float32)
            d = self.p - s
            dz = -d[:, 2]
            sel = base & (dz > -0.05) & (dz < length * 1.6) & (np.abs(d[:, 0]) < 1.5) & (np.abs(d[:, 1]) < 1.5)
            if not sel.any():
                continue
            dh = np.hypot(d[sel, 0], d[sel, 1])
            Lk = length * (0.6 + 0.8 * _hash(k, seed))
            t = np.clip(dz[sel] / Lk, 0, 1)
            w = width * (1 + 0.6 * t)
            nz = vnoise(self.p[sel] * np.array([3, 3, 0.4]), 0.2, seed + k)
            f = np.clip(1 - dh / w, 0, 1) ** 0.8 * (1 - t) ** 1.2 * (0.5 + 0.5 * nz)
            a = np.zeros(len(self.p), np.float32); a[sel] = f * strength
            rgb = np.zeros((len(self.p), 3), np.float32)
            rgb[sel] = np.asarray(c0) + (np.asarray(c1) - np.asarray(c0)) * t[:, None]
            self.over(a, rgb)

    def crevice_dirt(self, mask, strength=0.6, rgb=(0.2, 0.13, 0.1), ao_lo=0.55, ao_hi=0.95, seed=5):
        """Dirt where the AO is dark (corners, round fittings, under ledges), broken up by noise."""
        f = sstep(ao_hi, ao_lo, self.ao) * (0.4 + 0.6 * fbm(self.p, 0.8, 3, seed))
        self.over(f * strength, rgb, mask)

    def patches(self, mask, strength, rgb, scale=1.5, cover=0.5, seed=7):
        """Blotchy staining (deck wear, chalking, salt)."""
        f = sstep(1 - cover, 1 - cover + 0.25, fbm(self.p, scale, 4, seed))
        self.over(f * strength, rgb, mask)

    def band(self, mask, z0, z1, strength, rgb, seed=9, noise=0.5):
        """Horizontal band fading out from z0 towards z1 (waterline slime, salt bloom)."""
        t = np.clip((self.p[:, 2] - z0) / (z1 - z0), 0, 1)
        f = (1 - t) ** 1.5 * (1 - noise + noise * fbm(self.p * np.array([1, 1, 4]), 0.6, 3, seed))
        f *= (self.p[:, 2] >= z0 - 0.05)
        self.over(f * strength, rgb, mask)

    def chips(self, mask, top_band=0.08, strength=0.8, rgb=(0.45, 0.2, 0.14), cover=0.18, seed=11):
        """Chipped paint along top edges (bulwark caps, coamings, deck edges)."""
        near = sstep(top_band, 0.0, self.ztop - self.p[:, 2])
        n = fbm(self.p, 0.12, 3, seed)
        f = near * sstep(1 - cover, 1 - cover + 0.06, n)
        self.over(f * strength, rgb, mask)

    def radial(self, centres, r0, r1, mask, strength, rgb, seed=13, ring=False):
        """Soft spots round centres (soot round exhausts, tyre scuffs)."""
        f = np.zeros(len(self.p), np.float32)
        for c in centres:
            d = np.linalg.norm(self.p - np.asarray(c, np.float32), axis=1)
            g = sstep(r1, r0, d) if not ring else sstep(r1, r0, d) * sstep(r0 * 0.4, r0, d)
            f = np.maximum(f, g)
        f *= 0.5 + 0.5 * fbm(self.p, 0.3, 3, seed)
        self.over(f * strength, rgb, mask)

    def plume(self, origin, direction, length, width, mask, strength, rgb, seed=15):
        """Soot trail spreading downwind from an exhaust across the decks behind it."""
        o = np.asarray(origin, np.float32); dv = np.asarray(direction, np.float32); dv /= np.linalg.norm(dv)
        d = self.p - o
        along = d @ dv
        lat = np.linalg.norm(d - along[:, None] * dv, axis=1)
        w = width * (0.5 + along / length)
        f = (along > 0) * np.clip(1 - along / length, 0, 1) * np.clip(1 - lat / np.maximum(w, 1e-3), 0, 1)
        f *= 0.5 + 0.5 * fbm(self.p, 0.5, 3, seed)
        self.over(f * strength, rgb, mask)

    # ------------------------------------------------------------------ output
    def save(self, path, dilate=8):
        import bpy
        S = self.S
        img = np.zeros((S, S, 4), np.float32)
        img[self.idx[0], self.idx[1], :3] = self.rgb
        img[self.idx[0], self.idx[1], 3] = self.a
        filled = self.valid.copy()
        for _ in range(dilate):                     # pad islands so bilinear lookups at seams stay in the part
            acc = np.zeros_like(img); cnt = np.zeros((S, S), np.float32)
            for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                sh = np.roll(np.roll(img, dy, 0), dx, 1); sf = np.roll(np.roll(filled, dy, 0), dx, 1)
                acc += sh * sf[..., None]; cnt += sf
            new = (~filled) & (cnt > 0)
            img[new] = acc[new] / cnt[new][:, None]
            filled |= new
        # store colour in sRGB
        img[..., :3] = np.where(img[..., :3] <= 0.0031308, img[..., :3] * 12.92, 1.055 * np.power(np.clip(img[..., :3], 0, 1), 1 / 2.4) - 0.055)
        im = bpy.data.images.new("grime", S, S, alpha=True)
        im.colorspace_settings.name = 'Non-Color'       # values already encoded; write them as they are
        im.pixels.foreach_set(img.ravel())
        im.filepath_raw = path; im.file_format = 'PNG'; im.save()
        bpy.data.images.remove(im)
        print("grime saved", path, "coverage %.1f%%" % (100 * float((self.a > 0.05).mean())))
