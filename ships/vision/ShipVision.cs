using System;
using System.Collections.Generic;
using Godot;

namespace NavalWargame.Ships.Vision;

/// <summary>
/// One ship's place in the fog of war (added by <see cref="Ship"/> when it has a vision file). It gives its side vision,
/// and for ships that are not the player's it works out every <see cref="VisionRules.CheckInterval"/> whether the
/// player's side sees it, then fades the whole ship in or out: every drawn part under the ship follows
/// <see cref="Shown"/>, the ship is not drawn at all at 0, and its wake goes with it (<see cref="Ship.Shown"/>).
/// Terrain is never touched.
/// </summary>
public partial class ShipVision : Node
{
    public Ship Ship;
    public VisionSettings Settings;

    internal static readonly List<ShipVision> All = new();

    /// <summary>The player's side sees this ship right now, by which way and from which ship.</summary>
    public bool SeenNow { get; private set; }
    public SightBy SeenBy { get; private set; }
    public Ship SeenFrom { get; private set; }
    /// <summary>How much of the ship is drawn (0 hidden to 1 fully drawn).</summary>
    public float Shown { get; private set; } = 1f;

    /// <summary>A ship of another side came into the player's vision (ship, way) or dropped out of it.</summary>
    public static event Action<Ship, SightBy> Sighted;
    public static event Action<Ship> Lost;

    private float _sinceCheck = float.MaxValue, _sinceSeen = float.MaxValue, _applied = 1f;
    private bool _first = true;

    public static ShipVision For(Ship s)
    {
        if (s == null) return null;
        foreach (var v in All)
            if (v.Ship == s) return v;
        return null;
    }

    public override void _EnterTree() => All.Add(this);

    public override void _ExitTree()
    {
        All.Remove(this);
        if (Ship != null && IsInstanceValid(Ship)) Apply(1f);
    }

    /// <summary>Look checks only: draw the ship this much (0-1) whatever is seen; NaN = normal behaviour.</summary>
    public float ForceShown = float.NaN;

    public override void _Process(double delta)
    {
        if (Ship == null || Settings == null) return;
        if (!float.IsNaN(ForceShown)) { Shown = Mathf.Clamp(ForceShown, 0f, 1f); Apply(Shown); return; }
        float dt = (float)delta;
        var rules = VisionRules.Load();
        bool own = Ship.Side == rules.PlayerSide;
        if (!rules.Enabled || own)
        {
            if (SeenNow) { SeenNow = false; SeenBy = SightBy.None; SeenFrom = null; }
            _first = true;
            Shown = 1f;
            Apply(1f);
            return;
        }

        _sinceCheck += dt;
        if (_sinceCheck >= rules.CheckInterval)
        {
            _sinceCheck = 0f;
            SightBy by = Sight.SideSees(rules.PlayerSide, this, out Ship from, out Node3D reporter);
            if (by is SightBy.Lookout or SightBy.Infrared)
            {
                var tr = Sensors.Radar.TrackFiles.Find(rules.PlayerSide, Ship);
                if (tr == null && Ship.GetNodeOrNull<Sensors.Radar.RadarEcho>("RadarEcho") is { } echo)
                {
                    float rangeM = reporter != null && IsInstanceValid(reporter)
                        ? new Vector2(Ship.GlobalPosition.X - reporter.GlobalPosition.X, Ship.GlobalPosition.Z - reporter.GlobalPosition.Z).Length()
                        : 1000f;
                    var ret = new Sensors.Radar.RadarReturn { Db = 28f, Range = rangeM, CrossSection = 200f, Blocked = "" };
                    Sensors.Radar.TrackFiles.Report(
                        rules.PlayerSide,
                        echo,
                        ret,
                        Ship.GlobalPosition,
                        45f,
                        by == SightBy.Infrared ? "FLIR/EO" : "VISUAL",
                        from,
                        reporter);
                    tr = Sensors.Radar.TrackFiles.Find(rules.PlayerSide, Ship);
                }
                if (tr != null)
                {
                    tr.VisuallySighted = true;
                    tr.TrackQuality = Mathf.Max(tr.TrackQuality, 13);
                    Weapons.Doctrine.PidLedger.SyncFromSensors(rules.PlayerSide, tr);
                }
            }
            var radar = Sensors.Radar.RadarRules.Load();
            if (by == SightBy.None && radar.FogUsesTracks && Sensors.Radar.TrackFiles.Find(rules.PlayerSide, Ship) is { Live: true } track && track.Quality >= radar.FogMinQuality)
            {
                by = SightBy.Radar;
                from = track.LastShip;
            }
            bool seen = by != SightBy.None;
            bool was = SeenNow;
            SeenNow = seen;
            SeenBy = by;
            SeenFrom = from;
            if (seen && !was) Sighted?.Invoke(Ship, by);
            if (!seen && was) Lost?.Invoke(Ship);
        }
        if (SeenNow) _sinceSeen = 0f;
        else if (_sinceSeen < float.MaxValue * 0.5f) _sinceSeen += dt;

        if (_first)
        {
            // a ship that starts out of sight starts hidden: no fade-out at the first frame
            _first = false;
            Shown = SeenNow ? 1f : 0f;
        }
        else if (SeenNow)
            Shown = rules.FadeInTime > 0.001f ? Mathf.MoveToward(Shown, 1f, dt / rules.FadeInTime) : 1f;
        else if (_sinceSeen >= rules.HoldTime)
            Shown = rules.FadeOutTime > 0.001f ? Mathf.MoveToward(Shown, 0f, dt / rules.FadeOutTime) : 0f;
        Apply(rules.RevealAll ? 1f : Shown);
    }

    /// <summary>Draws the ship this much (0-1): hidden at 0, see-through as one solid shape in between, untouched at 1.</summary>
    private void Apply(float shown)
    {
        Ship.Shown = shown;
        bool visible = shown > 0.004f;
        if (Ship.Visible != visible) Ship.Visible = visible;
        // while fading, parts added since the last frame (effects, holes) must follow too: walk the ship every frame then
        if (Mathf.IsEqualApprox(shown, _applied) && (shown >= 1f || !visible)) return;
        _applied = shown;
        if (!visible) return;
        if (shown >= 1f) { Restore(); return; }
        Fade(Ship, shown);
        foreach (var (dup, alpha) in _dups.Values)
            dup.AlbedoColor = dup.AlbedoColor with { A = alpha * shown };
    }

    // ---- how parts fade
    // Plain see-through blending shows the inside of the hull and the far side through the plating. So a fading ship is
    // drawn in two steps, after the sea: first a depth mask of every solid part (it draws nothing, it only claims the
    // nearest surface), then the parts themselves, see-through, which now pass only where they are that nearest
    // surface. The ship fades as one solid shape with the sea showing through it evenly. Each ordinary material gets a
    // copy for this ship (blended, drawn after the mask). Parts with their own shaders just turn see-through; particle
    // effects take an `instance uniform float shown` if their shader has one, otherwise they switch off below half.
    private const int MaskPriority = 2, PartPriority = 3;
    private const string MaskName = "FogMask";
    private readonly Dictionary<Material, (BaseMaterial3D dup, float alpha)> _dups = new();
    private readonly HashSet<ulong> _ownAlpha = new();
    private readonly List<(MeshInstance3D mi, int surface, Material original, Material mine)> _swapped = new();
    private readonly List<MeshInstance3D> _masks = new();
    private readonly HashSet<ulong> _handled = new();
    private readonly List<GeometryInstance3D> _switchedOff = new();
    private static readonly StringName ShownParam = "shown";
    private static ShaderMaterial _mask;

    private static ShaderMaterial Mask => _mask ??= new ShaderMaterial
    {
        RenderPriority = MaskPriority,
        Shader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode unshaded, depth_draw_always, cull_disabled, shadows_disabled;
                void fragment() {
                	ALBEDO = vec3(0.0);
                	ALPHA = 0.0;
                	// a hair behind the real surface (depth runs from 1 near to 0 far), in case two shader programs do
                	// not round a surface's depth alike. Keep it tiny: anything within this of the nearest surface
                	// (a panel on the plating) is drawn twice and reads more solid. 3 mm per 100 m of distance.
                	DEPTH = FRAGCOORD.z * 0.99997;
                }
                """,
        },
    };

    private void Fade(Node n, float shown)
    {
        if (n.Name == MaskName) return;
        if (n is MeshInstance3D mi && mi.Mesh != null)
        {
            // parts with their own material copies fade through the copies' alpha: a part with a visibility-range fade
            // (the far LOD) ignores the instance transparency
            ulong id = mi.GetInstanceId();
            if (_handled.Add(id) && Swap(mi)) _ownAlpha.Add(id);
            if (!_ownAlpha.Contains(id)) mi.Transparency = 1f - shown;
        }
        else if (n is GpuParticles3D or CpuParticles3D)
        {
            var g = (GeometryInstance3D)n;
            if (TakesShown(g)) g.SetInstanceShaderParameter(ShownParam, shown);
            else if (shown < 0.5f && g.Visible) { g.Visible = false; _switchedOff.Add(g); }
            else if (shown >= 0.5f && _switchedOff.Remove(g)) g.Visible = true;
        }
        else if (n is GeometryInstance3D g)
            g.Transparency = 1f - shown;
        foreach (Node c in n.GetChildren()) Fade(c, shown);
    }

    private static bool TakesShown(GeometryInstance3D g)
    {
        Material m = g.MaterialOverride;
        if (m == null && g is GpuParticles3D p && p.DrawPasses > 0 && p.GetDrawPassMesh(0) is { } mesh && mesh.GetSurfaceCount() > 0) m = mesh.SurfaceGetMaterial(0);
        return m is ShaderMaterial sm && sm.Shader != null && sm.Shader.Code.Contains("instance uniform float shown");
    }

    private static bool Solid(Material m) => m is BaseMaterial3D { Transparency: BaseMaterial3D.TransparencyEnum.Disabled };

    /// <summary>Gives a part its own blended copies of its ordinary materials and, when it is all solid, a depth mask.</summary>
    private bool Swap(MeshInstance3D mi)
    {
        bool solid;
        if (mi.MaterialOverride != null)
        {
            if (mi.MaterialOverride is not BaseMaterial3D b) return false;
            solid = Solid(b);
            var d = Dup(b);
            _swapped.Add((mi, -1, b, d));
            mi.MaterialOverride = d;
        }
        else
        {
            int n = mi.Mesh.GetSurfaceCount();
            if (n == 0) return false;
            solid = true;
            for (int s = 0; s < n; s++)
            {
                Material m = mi.GetSurfaceOverrideMaterial(s) ?? mi.Mesh.SurfaceGetMaterial(s);
                if (m is not BaseMaterial3D) return false;
                solid &= Solid(m);
            }
            for (int s = 0; s < n; s++)
            {
                Material over = mi.GetSurfaceOverrideMaterial(s);
                var d = Dup((BaseMaterial3D)(over ?? mi.Mesh.SurfaceGetMaterial(s)));
                _swapped.Add((mi, s, over, d));
                mi.SetSurfaceOverrideMaterial(s, d);
            }
        }
        if (!solid || mi.Skin != null) return true;
        var mask = new MeshInstance3D
        {
            Name = MaskName, Mesh = mi.Mesh, MaterialOverride = Mask, Layers = mi.Layers,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            // drawn exactly when its part is: a far-LOD hull's mask must not hide the near model, and the other way round
            VisibilityRangeBegin = mi.VisibilityRangeBegin, VisibilityRangeEnd = mi.VisibilityRangeEnd,
            VisibilityRangeBeginMargin = mi.VisibilityRangeBeginMargin, VisibilityRangeEndMargin = mi.VisibilityRangeEndMargin,
            LodBias = mi.LodBias, ExtraCullMargin = mi.ExtraCullMargin,
        };
        mi.AddChild(mask);
        _masks.Add(mask);
        return true;
    }

    private BaseMaterial3D Dup(BaseMaterial3D b)
    {
        if (_dups.TryGetValue(b, out var have)) return have.dup;
        var d = (BaseMaterial3D)b.Duplicate();
        if (d.Transparency == BaseMaterial3D.TransparencyEnum.Disabled) d.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        d.RenderPriority = PartPriority;
        _dups[b] = (d, b.AlbedoColor.A);
        return d;
    }

    /// <summary>Fully drawn again: every part gets its own material back.</summary>
    private void Restore()
    {
        foreach (var (mi, surface, original, mine) in _swapped)
        {
            if (!IsInstanceValid(mi)) continue;
            if (surface < 0) { if (mi.MaterialOverride == mine) mi.MaterialOverride = original; }
            else if (mi.Mesh != null && surface < mi.Mesh.GetSurfaceCount() && mi.GetSurfaceOverrideMaterial(surface) == mine) mi.SetSurfaceOverrideMaterial(surface, original);
        }
        _swapped.Clear();
        foreach (var m in _masks)
            if (IsInstanceValid(m)) m.QueueFree();
        _masks.Clear();
        foreach (var g in _switchedOff)
            if (IsInstanceValid(g)) g.Visible = true;
        _switchedOff.Clear();
        _handled.Clear();
        _ownAlpha.Clear();
        Reset(Ship);
    }

    private static void Reset(Node n)
    {
        if (n is GpuParticles3D or CpuParticles3D) { if (TakesShown((GeometryInstance3D)n)) ((GeometryInstance3D)n).SetInstanceShaderParameter(ShownParam, 1f); }
        else if (n is GeometryInstance3D g && g.Transparency != 0f) g.Transparency = 0f;
        foreach (Node c in n.GetChildren()) Reset(c);
    }
}
