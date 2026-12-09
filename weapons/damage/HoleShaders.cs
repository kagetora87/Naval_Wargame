using System.Collections.Generic;
using Godot;

namespace NavalWargame.Weapons.Damage;

/// <summary>
/// Shaders for real hull openings. The hull itself is untouched; the opening is made in the transparent pass with
/// the stencil buffer, in this order (render priority):
///   scorch (-40)  blended burn marks on the hull around the hole, paint zones, streak; nothing inside the outline
///   cut A  (-30)  the hole outline, depth-tested against the hull: marks visible hole pixels with the hole's ref
///   cut B  (-29)  same outline, only where marked: resets depth to the far plane (inverted depth test so it writes)
///   cavity (-28)  the burnt compartment behind the hole, depth-tested, only where marked: it shows through
///   lip    (-27)  torn plate petals, runs and beads, depth-tested against the cavity and the hull
/// Stencil refs are literals in the shader code, so each ref has its own shader (cached). Refs cycle 1..RefCount; two
/// holes only clash if they share a ref and overlap on screen. Every new ref compiled three shaders at the moment of the
/// hit (b17: the Massive hole step took 145-213 ms on the main thread), so the pool is small and FxPrewarm compiles it
/// all at scene start (<see cref="Warm"/>).
/// </summary>
public static class HoleShaders
{
    private static readonly Dictionary<string, Shader> Cache = new();

    private static Shader Get(string key, string code)
    {
        if (!Cache.TryGetValue(key, out var s)) { s = new Shader { Code = code }; Cache[key] = s; }
        return s;
    }

    private static int _ref;
    public const int RefCount = 8;
    public static int NextRef() { _ref = _ref % RefCount + 1; return _ref; }

    /// <summary>Compiles every per-ref shader (and the shared ones) by drawing each once on a tiny quad at `at`.</summary>
    public static void Warm(Node world, Vector3 at)
    {
        var q = new QuadMesh { Size = Vector2.One * 0.01f };
        var mats = new List<Material> { Scorch(), Lip() };
        for (int r = 1; r <= RefCount; r++) { mats.Add(CutA(r)); mats.Add(CutB(r)); mats.Add(Cavity(r)); }
        foreach (var m in mats)
        {
            var mi = new MeshInstance3D { Mesh = q, MaterialOverride = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Name = "PrewarmHole" };
            world.AddChild(mi);
            mi.GlobalPosition = at;
            Fx.Fx.FreeAfter(mi, 0.3f);
        }
    }

    public static ShaderMaterial CutA(int r) => new()
    {
        Shader = Get($"a{r}", $@"shader_type spatial;
render_mode unshaded, depth_draw_never, cull_back, shadows_disabled, fog_disabled;
stencil_mode write, compare_always, {r};
void fragment() {{ ALBEDO = vec3(0.0); ALPHA = 0.0; }}"),
        RenderPriority = -30,
    };

    public static ShaderMaterial CutB(int r) => new()
    {
        Shader = Get($"b{r}", $@"shader_type spatial;
render_mode unshaded, depth_draw_always, depth_test_inverted, cull_back, shadows_disabled, fog_disabled;
stencil_mode read, compare_equal, {r};
void fragment() {{ ALBEDO = vec3(0.0); ALPHA = 0.0; DEPTH = 0.0; }}"),
        RenderPriority = -29,
    };

    /// <summary>Burnt compartment: charred textures, buckled-plate normals, fire glow from below and behind, embers.</summary>
    public static ShaderMaterial Cavity(int r) => new()
    {
        Shader = Get($"c{r}", $@"shader_type spatial;
render_mode depth_draw_always, cull_disabled;
stencil_mode read, compare_equal, {r};
uniform sampler2D albedo_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap, repeat_enable;
uniform sampler2D orm_tex : filter_linear_mipmap, repeat_enable;      // r = ao, g = roughness, b = metal, a = glow mask
uniform float fire = 1.0;       // 0..1 fire inside
uniform float embers = 0.0;     // 0..1 after the fire
uniform float seed = 0.0;
uniform float scale_r = 1.5;    // hole radius (model is built for R = 1)
varying vec3 lp;
void vertex() {{ lp = VERTEX; }}
void fragment() {{
	vec4 orm = texture(orm_tex, UV);
	vec3 a = texture(albedo_tex, UV).rgb;
	ALBEDO = a;
	NORMAL_MAP = texture(normal_tex, UV).rgb;
	ROUGHNESS = orm.g;
	METALLIC = orm.b;
	AO = orm.r;
	AO_LIGHT_AFFECT = 0.6;
	// the glow sits low and at the back (fire on the deck inside), flickering 4-9 Hz, with hot spots from the mask
	float t = TIME + seed * 17.0;
	float fl = 0.72 + 0.16 * sin(t * 27.0) + 0.12 * sin(t * 47.0 + 1.3) + 0.08 * sin(t * 61.0 + seed);
	float low = smoothstep(0.9, -0.9, lp.y);
	float back = smoothstep(-0.2, -1.2, lp.z);
	float g = (0.35 + 0.65 * low) * (0.4 + 0.6 * back);
	vec3 fireCol = vec3(1.0, 0.55, 0.16);
	vec3 emberCol = vec3(0.7, 0.16, 0.06);
	EMISSION = fireCol * fire * fl * g * g * (0.08 + 0.9 * orm.a) * 0.55 + emberCol * embers * orm.a * orm.a * 2.0 * (0.8 + 0.2 * sin(t * 3.0 + lp.x * 5.0));
	ALPHA = 1.0;
}}"),
        RenderPriority = -28,
    };

    /// <summary>
    /// Torn lip: COLOR.r = v (0 root, 1 tip), COLOR.g = side (0 outer face, 1 inner face), COLOR.b = torn edge band,
    /// COLOR.a = 1 for melted runs and beads (aluminium). Steel tips glow and cool (glow uniform from the game).
    /// </summary>
    public static ShaderMaterial Lip() => new()
    {
        Shader = Get("lip", @"shader_type spatial;
render_mode depth_draw_always, cull_disabled;
uniform sampler2D noise_tex : filter_linear_mipmap, repeat_enable;
uniform sampler2D detail_n : hint_normal, filter_linear_mipmap, repeat_enable;
uniform float aluminium = 0.0;
uniform float glow = 0.0;              // 0..1 steel edge heat
uniform vec3 glow_color : source_color = vec3(1.0, 0.75, 0.35);
uniform float fire = 0.0;              // fire licking out: keeps the upper lip warm
uniform float scale_r = 1.5;
varying vec3 lp;
void vertex() { lp = VERTEX; }
void fragment() {
	float v = COLOR.r, inner = COLOR.g, edge = COLOR.b, bead = COLOR.a;
	vec2 q = lp.xy / scale_r;
	float n1 = texture(noise_tex, lp.xy * 0.9 + 0.3).r;
	float n2 = texture(noise_tex, lp.xy * 3.7).r;
	vec3 soot = vec3(0.022, 0.019, 0.017) * (0.8 + 0.5 * n2);
	vec3 charP = vec3(0.07, 0.05, 0.038) * (0.8 + 0.6 * n1);       // burnt primer on the inside face
	vec3 bareSteel = vec3(0.16, 0.155, 0.15) * (0.85 + 0.3 * n2);
	vec3 bareAlu = vec3(0.34, 0.35, 0.36) * (0.9 + 0.15 * n2);
	vec3 oxide = vec3(0.4, 0.395, 0.37);
	vec3 bare = mix(bareSteel, bareAlu, aluminium);
	// outer face: soot with patches of bare metal toward the tip; inner face: charred primer
	float bareAmt = smoothstep(0.85, 1.05, v + (n1 - 0.5) * 0.25) * 0.25;    // mostly sooted: bare metal under fire light reads pink
	vec3 outer = mix(soot, bare, bareAmt);
	vec3 col = mix(outer, charP, inner);
	float rough = mix(0.92, 0.7, bareAmt);
	float metal = bareAmt * (1.0 - inner);
	// torn edge: a bright thin band of raw metal (exaggerated so it survives distance)
	col = mix(col, bare * 1.1, edge);
	rough = mix(rough, mix(0.45, 0.3, aluminium), edge);
	metal = mix(metal, 1.0, edge);
	// aluminium: white-grey oxide crust in a broken band near the edge; silver runs and beads
	float ox = aluminium * smoothstep(0.62, 0.8, n2 * 0.6 + v * 0.5) * (1.0 - edge) * (1.0 - inner * 0.5);
	col = mix(col, oxide, ox * 0.35);
	rough = mix(rough, 0.9, ox);
	metal = mix(metal, 0.0, ox);
	// re-solidified runs: dull grey, soot-dusted on top (bright silver reads as icicles)
	col = mix(col, vec3(0.3, 0.3, 0.31) * (0.75 + 0.3 * n2), bead);
	rough = mix(rough, 0.55, bead);
	metal = mix(metal, 1.0, bead);
	ALBEDO = col;
	ROUGHNESS = rough;
	METALLIC = metal;
	NORMAL_MAP = mix(vec3(0.5, 0.5, 1.0), texture(detail_n, lp.xy * 1.3 + lp.z * 0.7).rgb, 0.8 * (1.0 - bead));
	// steel: glowing band along the torn tips (0.05-0.12 R), brightest on the edge, flickers with the fire
	float band = smoothstep(0.78, 1.0, v) * (0.5 + 0.5 * n1) + edge * smoothstep(0.5, 1.0, v);
	float upper = smoothstep(-0.2, 0.6, q.y);
	float heat = max(glow, fire * upper * 0.22 * (0.8 + 0.2 * sin(TIME * 3.1 + q.x * 6.0)));
	EMISSION = glow_color * band * heat * 6.0 * (1.0 - aluminium * 0.85);
	ALPHA = 1.0;
}"),
        RenderPriority = -27,
    };

    /// <summary>
    /// Scorch on the hull around a hole (or a fire patch), as a blended sheet lying on the surface. UV = position in
    /// the hole's tangent plane in units of R. Zones follow the ragged outline (outline_tex: r/R per angle).
    /// </summary>
    public static ShaderMaterial Scorch() => new()
    {
        Shader = Get("scorch", @"shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, shadows_disabled;
uniform sampler2D outline_tex : filter_linear, repeat_enable;
uniform sampler2D noise_tex : filter_linear_mipmap, repeat_enable;
uniform sampler2D blister_n : hint_normal, filter_linear_mipmap, repeat_enable;
uniform sampler2D grain_tex : filter_linear_mipmap, repeat_enable;
uniform float growth = 0.0;         // 0..1
uniform float radial_c = 4.5;       // outer edge of the discoloured zone, in R
uniform vec2 streak_dir = vec2(0.0, 1.0);
uniform float streak_len = 8.0;     // in R
uniform float aluminium = 0.0;
uniform float scale_r = 1.5;
uniform float has_hole = 1.0;       // fire patches without an opening: no bare rim
uniform float glow = 0.0;           // steel patch glowing before burn-through
uniform float seed = 0.0;
uniform vec4 cracks[4];       // angle, length (R), bend, on
void fragment() {
	vec2 p = UV;
	float ang = atan(p.y, p.x) / 6.2831853;
	float rr = texture(outline_tex, vec2(ang, 0.5)).r;
	float s = length(p) / max(rr, 0.05);
	if (has_hole > 0.5 && s < 0.985) discard;
	vec2 wp = p * scale_r;                       // metres
	float n1 = texture(noise_tex, wp * 0.08 + seed).r;
	float n2 = texture(noise_tex, wp * 0.31 + seed * 2.0).r;
	float n3 = texture(noise_tex, wp * 1.1).r;
	vec2 sd = normalize(streak_dir);
	vec2 sp = vec2(-sd.y, sd.x);
	float below = clamp(-dot(normalize(p + 1e-4), sd), 0.0, 1.0);
	float g = growth;
	float gA = mix(0.6, 1.0, g), gC = mix(0.3, 1.0, g);
	float sw = s * (1.0 + 0.25 * (n1 - 0.5) + 0.15 * (n2 - 0.5)) * (1.0 + 0.9 * below);
	// upward streak: tapering plume, widening, fraying into fingers, leaning with the apparent wind
	float along = dot(p, sd);
	float across = dot(p, sp);
	float L = max(streak_len * g, 0.01);
	float w = mix(1.3, 2.1, clamp(along / L, 0.0, 1.0)) * rr;
	float fingers = 0.55 + 0.45 * sin(across * 2.6 + n1 * 5.0 + seed * 9.0);
	float fade = clamp(1.0 - along / L, 0.0, 1.0);
	float hp = step(0.0, along) * fade * clamp(1.0 - abs(across) / w, 0.0, 1.0);
	hp = pow(hp, 0.65) * mix(1.0, fingers, smoothstep(0.25, 0.8, along / L)) * (0.85 + 0.3 * (n2 - 0.5));
	// zone edges in units of the outline radius (spec 6): A soot to 2.2, B blistered to 3.5, C yellowed to radial_c
	float eA = 1.0 + 1.2 * gA, eB = 1.0 + 2.5 * gC, eC = 1.0 + (radial_c - 1.0) * gC;
	// the plume counts as nearness: its core is soot, its fringe blistered and yellowed
	float swp = mix(eC + 0.5, 1.0, clamp(hp, 0.0, 1.0));
	float d = min(sw, swp) + (n3 - 0.5) * 0.12;
	vec3 cA = vec3(0.006, 0.005, 0.0048) * (0.7 + 0.6 * texture(grain_tex, wp * 0.9).r);
	vec3 cB = vec3(0.107, 0.048, 0.021);
	vec3 cBl = vec3(0.49, 0.46, 0.41);
	vec3 cC = vec3(0.3, 0.27, 0.19);
	float zA = 1.0 - smoothstep(eA - 0.12, eA + 0.12, d);
	float zB = 1.0 - smoothstep(eB - 0.15, eB + 0.15, d);
	float zC = 1.0 - smoothstep(eC - 0.4, eC + 0.1, d);
	float blister = smoothstep(0.55, 0.8, texture(grain_tex, wp * 0.35 + 0.5).g) * zB * (1.0 - zA);
	vec3 col = mix(cC, mix(cB, cBl, blister * 0.6), zB);
	col = mix(col, cA, zA);
	float tB = clamp((d - eA) / max(eB - eA, 0.01), 0.0, 1.0);
	float tC = clamp((d - eB) / max(eC - eB, 0.01), 0.0, 1.0);
	float alpha = zC * mix(0.25, 0.0, tC);
	alpha = mix(alpha, mix(0.7, 0.4, tB), zB);
	alpha = mix(alpha, mix(0.95, 0.8, clamp((d - 1.0) / max(eA - 1.0, 0.01), 0.0, 1.0)), zA);
	float heat = 1.0 - clamp((d - 1.0) / max(eC - 1.0, 0.01), 0.0, 1.0);
	// stripped rim: bare metal 0.1-0.25 R outside the lip (steel temper bands / aluminium silver with oxide)
	float rw = 0.03 + 0.2 * n2 * n2 + 0.06 * n3;
	float rim = has_hole * (1.0 - smoothstep(1.0 + rw, 1.05 + rw, s));
	float rs = (s - 1.0) / 0.2;
	vec3 temper = mix(vec3(0.045, 0.09, 0.22), vec3(0.11, 0.06, 0.16), smoothstep(0.1, 0.35, rs));
	temper = mix(temper, vec3(0.19, 0.09, 0.037), smoothstep(0.35, 0.6, rs));
	temper = mix(temper, vec3(0.51, 0.38, 0.11), smoothstep(0.6, 0.85, rs));
	vec3 bareS = mix(temper, vec3(0.11, 0.105, 0.1), 0.75) * (0.8 + 0.4 * n3);
	// oxide crust: matte, coarse broken patches (fine bright dots read as sparkle / frost at distance)
	float crust = smoothstep(0.5, 0.7, texture(noise_tex, wp * 1.1 + 0.37).r) * aluminium;
	vec3 bareA = mix(vec3(0.28, 0.29, 0.3), vec3(0.4, 0.39, 0.37), crust);
	vec3 bare = mix(bareS, bareA, aluminium);
	// aluminium: the stripped band breaks into patches (an even band of light flecks reads as a lace collar)
	float rimVis = rim * (0.55 + 0.45 * n2) * mix(1.0, smoothstep(0.42, 0.6, n2), aluminium);
	col = mix(col, mix(bare, cA * 4.0, (0.35 + 0.3 * n3) * (1.0 - crust)), rimVis);
	alpha = mix(alpha, 1.0, rim);
	float crack = 0.0, crackEdge = 0.0;
	for (int k = 0; k < 4; k++) {
		if (cracks[k].w < 0.5) continue;
		float ca = cracks[k].x;
		vec2 cd = vec2(cos(ca), sin(ca));
		vec2 cn = vec2(-cd.y, cd.x);
		float r0 = texture(outline_tex, vec2(ca / 6.2831853, 0.5)).r;
		float t = (dot(p, cd) - r0 * 0.97) / cracks[k].y;          // 0 at the lip, 1 at the crack tip
		float off = dot(p, cn) - cracks[k].z * t * t * cracks[k].y;
		float wdt = 0.035 * (1.0 - t) * (1.0 - t) + 0.004;
		float on = step(0.0, t) * step(t, 1.0);
		crack = max(crack, on * (1.0 - smoothstep(wdt * 0.5, wdt, abs(off))));
		crackEdge = max(crackEdge, on * (1.0 - smoothstep(wdt, wdt * 1.8, abs(off))) * (1.0 - crack));
	}
	col = mix(col, bare * 1.2, crackEdge * 0.7);
	col = mix(col, vec3(0.004), crack);
	alpha = max(alpha, max(crack, crackEdge * 0.8));
	alpha *= COLOR.a;
	ALBEDO = col;
	ROUGHNESS = mix(mix(0.6, 0.95, zA), mix(mix(0.55, 0.6, aluminium), 0.92, crust), rim);
	METALLIC = rim * 0.5 * (1.0 - crust);
	vec3 bn = texture(blister_n, wp * 0.5).rgb;
	NORMAL_MAP = mix(vec3(0.5, 0.5, 1.0), bn, clamp(zB * 0.9 + rim * 0.25, 0.0, 1.0));
	// steel fire patch: dull red glow at the centre before burn-through
	EMISSION = vec3(0.6, 0.09, 0.03) * glow * smoothstep(0.8, 1.0, heat) * (0.7 + 0.3 * sin(TIME * 2.0 + n1 * 6.0)) * 2.0;
	ALPHA = clamp(alpha, 0.0, 1.0);
}"),
        RenderPriority = -40,
    };
}
