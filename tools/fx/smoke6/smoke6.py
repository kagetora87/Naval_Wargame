"""Six-way-lit simulated smoke flipbook for the explosion billows (Takeru 2026-12-08: "more 3D" like the AAA ref).

Simulates one burst of fire + smoke with Mantaflow, renders 64 frames with Cycles from one orthographic camera in
three passes, and packs two 8x8 atlases:
  smoke6_a.png  R = lit from the right, G = from the top, B = from the front (camera side), A = opacity
  smoke6_b.png  R = lit from the left,  G = from the bottom, B = from behind (light through the puff), A = flame glow
The game shader (weapons/fx/fx_smoke6.gdshader) mixes the six maps by where each light is, so a billboard shades
like a real volume: the far side of a lobe goes dark, thin edges glow when the sun is behind, flame lights from inside.

Run (PC Blender, GPU):   blender -b -P tools/fx/smoke6/smoke6.py -- --res 128 --cell 256 --samples 64 --gpu
Cloud smoke test:        python3 tools/blender/bpy_cli.py -P tools/fx/smoke6/smoke6.py -- --res 40 --cell 64 --samples 8
Outputs to assets/effects/ (or --out DIR). Work files go to --work (default /tmp/smoke6 or %TEMP%\\smoke6).
"""
import argparse, math, os, sys, tempfile, time

import bpy
import numpy as np

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
ap = argparse.ArgumentParser()
ap.add_argument("--res", type=int, default=128)          # Mantaflow domain resolution (longest side)
ap.add_argument("--cell", type=int, default=256)         # pixels per flipbook frame
ap.add_argument("--samples", type=int, default=64)
ap.add_argument("--gpu", action="store_true")
ap.add_argument("--seed", type=int, default=3)
ap.add_argument("--out", default=None)
ap.add_argument("--work", default=os.path.join(tempfile.gettempdir(), "smoke6"))
ap.add_argument("--skip-bake", action="store_true")      # reuse the Mantaflow cache in --work
ap.add_argument("--fake", action="store_true")           # no Mantaflow (broken in the pip bpy module): procedural
                                                         # noise puff, to test the lighting passes and packing only
args = ap.parse_args(argv)

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
OUT = args.out or os.path.join(REPO, "assets", "effects")
os.makedirs(args.work, exist_ok=True)
GRID = 8
FRAMES = GRID * GRID
SIM_END = 100
t0 = time.time()


def log(msg):
    print(f"[smoke6 {time.time() - t0:6.1f}s] {msg}", flush=True)


# ---------------------------------------------------------------- scene
bpy.ops.wm.read_factory_settings(use_empty=True)
scn = bpy.context.scene
scn.frame_start, scn.frame_end = 1, SIM_END
scn.render.fps = 30

# domain: 4 wide x 4 deep x 5 tall (Blender units), burst source low in the middle
bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 0, 2.5))
dom = bpy.context.object
dom.name = "Domain"
dom.scale = (4, 4, 5)
bpy.ops.object.transform_apply(scale=True)
dmod = None
if not args.fake:
    dmod = dom.modifiers.new("Fluid", "FLUID")
    dmod.fluid_type = "DOMAIN"
    d = dmod.domain_settings
    d.domain_type = "GAS"
    d.resolution_max = args.res
    d.cache_directory = os.path.join(args.work, "cache")
    d.cache_type = "ALL"
    d.cache_frame_start, d.cache_frame_end = 1, SIM_END
    d.cache_data_format = "OPENVDB"
    d.use_adaptive_domain = False
    d.alpha = 0.6              # density buoyancy (sinks a little)
    d.beta = 1.6               # heat buoyancy (hot gas rises, rolls into a mushroom)
    d.vorticity = 0.6          # curls -> cauliflower lobes (b17 at 0.35: round soft balls, less detail than the old atlas)
    d.use_dissolve_smoke = False   # the game fades each puff; dissolving here emptied the last frames (b22: 1-3% cover)
    d.dissolve_speed = 110     # smoke lingers to the last frames (b15 faded out by frame ~45 of 64)
    d.use_dissolve_smoke_log = True
    d.burning_rate = 0.9
    d.flame_smoke = 1.4
    d.flame_vorticity = 0.6
    d.flame_ignition = 1.25
    d.flame_max_temp = 1.9
    d.use_noise = True         # wavelet up-res: small rolling lobes on the surface at 2x the base grid
    d.noise_scale = 2
    d.noise_strength = 1.2
    for side in ("front", "back", "left", "right", "top", "bottom"):
        setattr(d, f"use_collision_border_{side}", False)


# burst source: several displaced blobs at uneven offsets, pushed at uneven speeds, so the burst is a lobed mass
# instead of one ball (b18 critic: every puff the same round ball). Each variant is its own seed and sim.
VARIANTS = 1 if args.fake else 2
FPV = FRAMES // VARIANTS            # flipbook frames per variant
tex = bpy.data.textures.new("BurstNoise", "CLOUDS")
tex.noise_scale = 0.25
blobs = []


def make_source(v):
    for ob in blobs:
        bpy.data.objects.remove(ob, do_unlink=True)
    blobs.clear()
    rng = np.random.default_rng(args.seed * 101 + v)
    n = int(rng.integers(4, 7))
    for k in range(n):
        ang = rng.uniform(0, 2 * math.pi)
        off = (math.cos(ang) * rng.uniform(0.1, 0.45), math.sin(ang) * rng.uniform(0.05, 0.3), rng.uniform(-0.1, 0.35))
        rad = rng.uniform(0.16, 0.3) if k else 0.3
        bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=3, radius=rad, location=(off[0], off[1], 1.0 + off[2]))
        ob = bpy.context.object
        ob.name = f"Burst{k}"
        disp = ob.modifiers.new("Lumps", "DISPLACE")
        disp.texture = tex
        disp.strength = 0.15
        blobs.append(ob)
        ob.hide_render = True
        if args.fake:
            continue
        fm = ob.modifiers.new("Fluid", "FLUID")
        fm.fluid_type = "FLOW"
        f = fm.flow_settings
        f.flow_type = "BOTH"
        f.flow_behavior = "INFLOW"
        f.flow_source = "MESH"
        f.surface_distance = 0.4
        f.fuel_amount = rng.uniform(1.2, 1.9)
        f.temperature = rng.uniform(1.8, 2.5)
        f.density = 1.0
        f.smoke_color = (1, 1, 1)
        f.use_initial_velocity = True
        f.velocity_normal = rng.uniform(1.5, 3.2)
        f.velocity_random = 1.4
        f.velocity_coord = (off[0] * 3.0, off[1] * 1.5, rng.uniform(0.6, 2.0))   # each lobe thrown its own way
        f.use_texture = True
        f.noise_texture = tex
        f.texture_map_type = "AUTO"
        f.texture_size = 1.4
        # a short burst, staggered a little per lobe
        on_end = int(rng.integers(5, 10))
        f.use_inflow = True
        f.keyframe_insert("use_inflow", frame=on_end)
        f.use_inflow = False
        f.keyframe_insert("use_inflow", frame=on_end + 1)


def bake(v):
    if args.fake:
        return
    d.cache_directory = os.path.join(args.work, f"cache{v}")   # --skip-bake reads the variant's existing cache
    if args.skip_bake:
        return
    log(f"variant {v}: baking Mantaflow res {args.res}, {SIM_END} frames")
    with bpy.context.temp_override(object=dom, active_object=dom, selected_objects=[dom]):
        bpy.ops.fluid.free_all()
        bpy.ops.fluid.bake_all()
    log(f"variant {v}: bake done")


make_source(0)
bake(0)

# ---------------------------------------------------------------- volume material
mat = bpy.data.materials.new("SmokeVol")
mat.use_nodes = True
nt = mat.node_tree
for n in list(nt.nodes):
    nt.nodes.remove(n)
outn = nt.nodes.new("ShaderNodeOutputMaterial")
vol = nt.nodes.new("ShaderNodeVolumePrincipled")
dens = nt.nodes.new("ShaderNodeAttribute"); dens.attribute_name = "density"
flame = nt.nodes.new("ShaderNodeAttribute"); flame.attribute_name = "flame"
dmul = nt.nodes.new("ShaderNodeMath"); dmul.operation = "MULTIPLY"; dmul.inputs[1].default_value = 9.0
emul = nt.nodes.new("ShaderNodeMath"); emul.operation = "MULTIPLY"; emul.inputs[1].default_value = 0.0
dsum = nt.nodes.new("ShaderNodeMath"); dsum.operation = "ADD"   # flame also counts as a little density
fdm = nt.nodes.new("ShaderNodeMath"); fdm.operation = "MULTIPLY"; fdm.inputs[1].default_value = 1.5
nt.links.new(dens.outputs["Fac"], dsum.inputs[0])
nt.links.new(flame.outputs["Fac"], fdm.inputs[0])
nt.links.new(fdm.outputs[0], dsum.inputs[1])
nt.links.new(dsum.outputs[0], dmul.inputs[0])
nt.links.new(dmul.outputs[0], vol.inputs["Density"])
nt.links.new(flame.outputs["Fac"], emul.inputs[0])
nt.links.new(emul.outputs[0], vol.inputs["Emission Strength"])
# dark soot absorbs most light: white scattering (cloud-like) spread the sun all through the puff, so in b20 every
# side was lit about the same (right 0.28, top 0.36, front 0.36, back 0.53 mean) and the smoke read flat and unlit
vol.inputs["Color"].default_value = (0.35, 0.35, 0.35, 1)
vol.inputs["Absorption Color"].default_value = (0, 0, 0, 1)
vol.inputs["Anisotropy"].default_value = 0.0           # b21 at 0.25: lit from behind came out 2x brighter than lit from the front, so smoke with the sun behind the camera read dark
vol.inputs["Emission Color"].default_value = (1, 1, 1, 1)
vol.inputs["Blackbody Intensity"].default_value = 0.0
nt.links.new(vol.outputs["Volume"], outn.inputs["Volume"])
if args.fake:
    # expanding, rising noise ball standing in for the sim: density/flame from object-space noise
    geo = nt.nodes.new("ShaderNodeNewGeometry")
    noise = nt.nodes.new("ShaderNodeTexNoise"); noise.noise_dimensions = "4D"
    noise.inputs["Scale"].default_value = 1.6; noise.inputs["Detail"].default_value = 6
    fcur = noise.inputs["W"].driver_add("default_value"); fcur.driver.expression = "frame * 0.03"
    cen = nt.nodes.new("ShaderNodeVectorMath"); cen.operation = "DISTANCE"
    cdrv = cen.inputs[1].driver_add("default_value", 2); cdrv.driver.expression = "1.0 + frame * 0.02"
    rad = nt.nodes.new("ShaderNodeMath"); rad.operation = "DIVIDE"
    rdrv = rad.inputs[1].driver_add("default_value"); rdrv.driver.expression = "0.4 + frame * 0.016"
    nt.links.new(geo.outputs["Position"], cen.inputs[0])
    nt.links.new(cen.outputs["Value"], rad.inputs[0])
    nt.links.new(geo.outputs["Position"], noise.inputs["Vector"])
    shape = nt.nodes.new("ShaderNodeMath"); shape.operation = "SUBTRACT"
    nt.links.new(noise.outputs["Fac"], shape.inputs[0]); nt.links.new(rad.outputs[0], shape.inputs[1])
    sc = nt.nodes.new("ShaderNodeMath"); sc.operation = "MULTIPLY"; sc.use_clamp = True; sc.inputs[1].default_value = 3.0
    nt.links.new(shape.outputs[0], sc.inputs[0])
    shp2 = nt.nodes.new("ShaderNodeMath"); shp2.operation = "ADD"; shp2.inputs[1].default_value = 0.45
    nt.links.new(shape.outputs[0], shp2.inputs[0])
    nt.links.new(sc.outputs[0], dsum.inputs[0])
    fl = nt.nodes.new("ShaderNodeMath"); fl.operation = "MULTIPLY"; fl.use_clamp = True
    fdrv = fl.inputs[1].driver_add("default_value"); fdrv.driver.expression = "max(0, 4 - frame * 0.08)"
    flc = nt.nodes.new("ShaderNodeMath"); flc.operation = "SUBTRACT"; flc.inputs[1].default_value = 0.2
    nt.links.new(shape.outputs[0], flc.inputs[0]); nt.links.new(flc.outputs[0], fl.inputs[0])
    nt.links.new(fl.outputs[0], fdm.inputs[0]); nt.links.new(fl.outputs[0], emul.inputs[0])
dom.data.materials.clear()
dom.data.materials.append(mat)
EMIT_GAIN = emul.inputs[1]

# ---------------------------------------------------------------- camera + render
cam_data = bpy.data.cameras.new("Cam")
cam_data.type = "ORTHO"
cam_data.ortho_scale = 4.4
cam = bpy.data.objects.new("Cam", cam_data)
scn.collection.objects.link(cam)
cam.location = (0, -20, 2.45)
cam.rotation_euler = (math.radians(90), 0, 0)
scn.camera = cam

r = scn.render
r.engine = "CYCLES"
r.resolution_x = r.resolution_y = args.cell
r.resolution_percentage = 100
r.film_transparent = True
r.image_settings.file_format = "OPEN_EXR"
r.image_settings.color_depth = "32"
r.image_settings.color_mode = "RGBA"
cy = scn.cycles
cy.samples = args.samples
cy.use_denoising = args.samples >= 32
cy.volume_bounces = 4
cy.max_bounces = 4
cy.transparent_max_bounces = 8
cy.volume_step_rate = 1.0
if args.gpu:
    prefs = bpy.context.preferences.addons["cycles"].preferences
    for kind in ("OPTIX", "CUDA", "HIP", "METAL", "ONEAPI"):
        try:
            prefs.compute_device_type = kind
            prefs.get_devices()
            if any(dv.type == kind for dv in prefs.devices):
                for dv in prefs.devices:
                    dv.use = dv.type == kind
                cy.device = "GPU"
                log(f"GPU {kind}")
                break
        except TypeError:
            continue
scn.view_settings.view_transform = "Standard"
scn.view_settings.look = "None"
scn.view_settings.exposure = 0.0
scn.view_settings.gamma = 1.0

world = bpy.data.worlds.new("Black")
world.use_nodes = True
world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.0
scn.world = world


def sun(name, color, rot):
    ld = bpy.data.lights.new(name, "SUN")
    ld.color = color
    ld.energy = 3.0
    ld.angle = math.radians(4)
    ob = bpy.data.objects.new(name, ld)
    scn.collection.objects.link(ob)
    ob.rotation_euler = rot
    return ob


# A sun's light travels along its local -Z. Camera looks along +Y (world), image right = +X, image up = +Z.
R90 = math.radians(90)
LIGHTS = {
    "right":  ((1, 0, 0), (0, R90, 0)),        # light comes from +X (travels -X)
    "top":    ((0, 1, 0), (0, 0, 0)),          # from +Z
    "front":  ((0, 0, 1), (R90, 0, 0)),        # from -Y (camera side)
    "left":   ((1, 0, 0), (0, -R90, 0)),       # from -X
    "bottom": ((0, 1, 0), (math.pi, 0, 0)),    # from -Z
    "back":   ((0, 0, 1), (-R90, 0, 0)),       # from +Y (behind the puff)
}
suns = {k: sun(k, c, rot) for k, (c, rot) in LIGHTS.items()}


def pass_setup(which):
    for k, ob in suns.items():
        ob.hide_render = which == "emit" or k not in PASSES[which]
    EMIT_GAIN.default_value = 6.0 if which == "emit" else 0.0


PASSES = {"a": ("right", "top", "front"), "b": ("left", "bottom", "back"), "emit": ()}

# ease: more frames early where the burst changes fastest
u = np.linspace(0, 1, FPV)
# frames 4..64 of 100: past ~65 the burst has spread into a thin haze that overflows any framing tight enough for
# the early puff (b24: late frames cut off at the card edge); the game's own particle growth covers later spread
SIM_LAST = 64
sim_frames = np.round(4 + (SIM_LAST - 4) * u ** 1.35).astype(int)


def render_pass(which, frames=None, res=None):
    pass_setup(which)
    frames = sim_frames if frames is None else frames
    res = res or args.cell
    r.resolution_x = r.resolution_y = res
    imgs = []
    for i, fr in enumerate(frames):
        scn.frame_set(int(fr))
        path = os.path.join(args.work, f"{which}_{i:02d}.exr")
        r.filepath = path
        bpy.ops.render.render(write_still=True)
        img = bpy.data.images.load(path, check_existing=False)
        px = np.array(img.pixels[:], dtype=np.float32).reshape(res, res, 4)[::-1]   # top row first
        bpy.data.images.remove(img)
        imgs.append(px)
        if i % 8 == 0:
            log(f"pass {which} frame {i}/{len(frames)} (sim {fr})")
    return imgs


# ---- calibration pre-pass (low res, few samples): b15 came out thin (light passed straight through, so all six
# maps were the same flat white) and small in its frame. Measure the puff's extent and optical depth, then set the
# camera framing and the density gain so the body of the puff is ~85% opaque and self-shadows.
DENS_GAIN = dmul.inputs[1]
cal_frames = sim_frames[::max(1, FPV // 8)]
keep = (cy.samples, cy.use_denoising)
cy.samples, cy.use_denoising = 16, False
g0 = DENS_GAIN.default_value
cal = render_pass("a", cal_frames, 64)
alpha = np.stack([c[..., 3] for c in cal])
# frame the body, not the faintest wisps: b22 framed alpha > 0.02 at the pre-pass gain, the thin haze filled the
# whole domain and the visible puff covered only 5-8% of each card (scattered dots at RTS height)
amax = alpha.max(0)
# 3x3 box blur so lone noisy pixels of the 4-sample pre-pass don't widen the frame (b23: framing unchanged, puff
# still only ~40% of the card wide), then bounds from the 1st-99th percentile of the body
pad = np.pad(amax, 1, mode="edge")
amax = sum(pad[dy:dy + 64, dx:dx + 64] for dy in range(3) for dx in range(3)) / 9.0
mask = amax > 0.2
ys, xs = np.nonzero(mask)
if len(xs):
    xs = np.clip(xs, *np.percentile(xs, [1, 99]).astype(int))
    ys = np.clip(ys, *np.percentile(ys, [1, 99]).astype(int))
if len(xs):
    s0 = cam_data.ortho_scale
    x0, x1 = xs.min() / 64, (xs.max() + 1) / 64
    y0, y1 = ys.min() / 64, (ys.max() + 1) / 64
    cx_w = cam.location.x + ((x0 + x1) / 2 - 0.5) * s0
    cz_w = cam.location.z + (0.5 - (y0 + y1) / 2) * s0
    span = max(x1 - x0, y1 - y0) * s0 * 1.15   # margin: the other variant may spread a little wider
    cam.location.x, cam.location.z = cx_w, cz_w
    cam_data.ortho_scale = max(span, 0.5)
    log(f"framing: centre x {cx_w:.2f} z {cz_w:.2f}, ortho {cam_data.ortho_scale:.2f} (was {s0:.2f}), body box x {x0:.2f}-{x1:.2f} y {y0:.2f}-{y1:.2f}")
body = alpha[min(2, len(alpha) - 1)]
body = body[body > 0.05]
a_med = float(np.median(body)) if body.size else 0.5
a_med = min(max(a_med, 0.02), 0.995)
k = -math.log(1 - a_med) / g0
gain = min(max(-math.log(0.15) / k, g0), g0 * 300)
DENS_GAIN.default_value = gain
log(f"density: body median alpha {a_med:.3f} at gain {g0:.1f} -> gain {gain:.1f}")
cy.samples, cy.use_denoising = keep

A, B, E = [], [], []
for v in range(VARIANTS):
    if v:
        make_source(v)
        bake(v)
    A += render_pass("a")
    B += render_pass("b")
    E += render_pass("emit")


def atlas(chans):
    """chans: list over frames of (cell, cell, 4) float arrays in 0..1 -> 8x8 uint8 atlas."""
    n = args.cell
    out = np.zeros((GRID * n, GRID * n, 4), np.float32)
    for i, px in enumerate(chans):
        y, x = divmod(i, GRID)
        out[y * n:(y + 1) * n, x * n:(x + 1) * n] = px
    return (np.clip(out, 0, 1) * 255 + 0.5).astype(np.uint8)


# normalise the lighting maps together so the brightest lit side reaches ~1 (keeps the six maps comparable)
# measured on the straight colour inside the puff (alpha > 0.3), not on premultiplied edges and empty background
def straight(p, a):
    m = a[..., 3] > 0.3
    return (p[..., :3][m] / a[..., 3][m, None]).ravel()
lit_max = max(float(np.percentile(np.concatenate([straight(p, a) for p, a in zip(A + B, A + A)]), 99.5)), 1e-4)
emit_max = max(float(np.percentile(np.concatenate([straight(e, a).reshape(-1, 3).max(-1) for e, a in zip(E, A)]), 99.5)), 1e-4)
log(f"lit max {lit_max:.3f} emit max {emit_max:.3f}")
fa, fb = [], []
for a, b, e in zip(A, B, E):
    alpha = a[..., 3]
    un = lambda c: c / np.maximum(alpha, 0.15)          # straight (un-premultiplied) light; floor so faint wisps don't blow up
    fa.append(np.dstack([un(a[..., 0]) / lit_max, un(a[..., 1]) / lit_max, un(a[..., 2]) / lit_max, alpha]))
    glow = np.clip(e[..., :3].max(-1) / np.maximum(alpha, 0.6) / emit_max, 0, 1) ** 2   # floor 0.6: dividing thin rims by their alpha lit them as cream halos (b21); squared: only the hottest flame glows
    fb.append(np.dstack([un(b[..., 0]) / lit_max, un(b[..., 1]) / lit_max, un(b[..., 2]) / lit_max, glow]))

os.makedirs(OUT, exist_ok=True)
for name, frames in (("smoke6_a.png", fa), ("smoke6_b.png", fb)):
    px = atlas(frames)
    h, w = px.shape[:2]
    im = bpy.data.images.new(name, w, h, alpha=True)
    im.alpha_mode = "STRAIGHT"
    im.colorspace_settings.name = "Non-Color"            # data maps, not colours
    im.pixels.foreach_set((px[::-1].astype(np.float32) / 255.0).ravel())
    im.filepath_raw = os.path.join(OUT, name)
    im.file_format = "PNG"
    im.save()
    log(f"wrote {os.path.join(OUT, name)}")
log("done")
