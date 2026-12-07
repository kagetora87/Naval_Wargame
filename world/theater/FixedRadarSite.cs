using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Link;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships.Vision;
using NavalWargame.Vehicles.Eabo;

namespace NavalWargame.World.Theater;

/// <summary>
/// Operational high-elevation coastal surveillance radar bound to a procedural
/// <see cref="TheaterSite"/> (<see cref="TerrainGenerator.SiteKind.Radar"/>).
/// Leverages massif-shoulder elevation for over-the-horizon (OTH) maritime surveillance and feeds
/// <see cref="TrackFiles"/> via <see cref="Link16"/> while <see cref="TheaterSite.Operational01"/>
/// remains at or above <see cref="EaboRules.FixedRadarMinOperational"/> (default 0.35); goes blind
/// immediately when damaged below threshold.
/// </summary>
public partial class FixedRadarSite : Node3D
{
    public static readonly List<FixedRadarSite> All = new();

    public TheaterSite Site { get; set; }
    public bool Enabled = true;
    public bool Link16Enabled = true;

    public int Side => Site != null ? Site.Side : -1;
    public float TowerHeightM => EaboRules.Load().FixedRadarTowerHeightM;
    public float AntennaElevationM => Mathf.Max(GlobalPosition.Y, Site?.HeightY ?? 0f) + TowerHeightM;
    public bool IsOperational => Enabled && Site != null && IsOperationalAt(Site.Operational01);
    public bool IsOperationalAndLinked => IsOperational && Link16Enabled;

    public int Scans { get; private set; }
    public int Detections { get; private set; }

    private RadarSettings _effectiveSet;
    private string _loadedPath;
    private float _loadedPowerMult;
    private float _timer;

    public override void _EnterTree()
    {
        if (!All.Contains(this)) All.Add(this);
        EmitterRegistry.Invalidate();
    }

    public override void _ExitTree()
    {
        All.Remove(this);
        EmitterRegistry.Invalidate();
    }

    public override void _Ready()
    {
        RadarEcho.Hook(GetTree());
        if (Site != null)
            GlobalPosition = Site.WorldPos;
        _timer = 0.25f;
    }

    /// <summary>Pure-C# operational threshold check against <see cref="EaboRules.FixedRadarMinOperational"/>.</summary>
    public static bool IsOperationalAt(float operational01, EaboRules rules = null)
    {
        rules ??= EaboRules.Load();
        return operational01 >= rules.FixedRadarMinOperational;
    }

    /// <summary>Radar horizon (km) from an antenna at <paramref name="antennaElevationM"/> to a target of <paramref name="targetHeightM"/>.</summary>
    public static float ComputeRadarHorizonKm(float antennaElevationM, float targetHeightM) =>
        VisionRules.Load().Horizon(Mathf.Max(antennaElevationM, 1f), Mathf.Max(targetHeightM, 0.5f), SightBy.Radar) / 1000f;

    public static FixedRadarSite SpawnForSite(Node parent, TheaterSite site)
    {
        if (parent == null || !IsInstanceValid(parent) || site == null) return null;
        var fr = new FixedRadarSite
        {
            Name = $"FixedRadar_{site.Name.Replace(' ', '_')}",
            Site = site,
            Position = site.WorldPos,
        };
        parent.AddChild(fr);
        fr.GlobalPosition = site.WorldPos;
        return fr;
    }

    public static List<FixedRadarSite> SpawnAllForRegistry(Node parent, TheaterSiteRegistry reg = null)
    {
        var spawned = new List<FixedRadarSite>();
        reg ??= TheaterSiteRegistry.Current;
        if (parent == null || reg == null) return spawned;
        foreach (var s in reg.Sites)
        {
            if (s.Kind != TerrainGenerator.SiteKind.Radar) continue;
            bool exists = false;
            foreach (var existing in All)
            {
                if (IsInstanceValid(existing) && existing.IsInsideTree() && existing.Site == s)
                {
                    exists = true;
                    break;
                }
            }
            if (exists) continue;
            var fr = SpawnForSite(parent, s);
            if (fr != null) spawned.Add(fr);
        }
        return spawned;
    }

    private RadarSettings ResolveRadarSet(EaboRules rules)
    {
        string path = rules.FixedRadarSettingsPath;
        float mult = Mathf.Max(rules.FixedRadarPowerMultiplier, 1f);
        if (_effectiveSet != null && path == _loadedPath && Mathf.IsEqualApprox(mult, _loadedPowerMult))
            return _effectiveSet;

        _loadedPath = path;
        _loadedPowerMult = mult;
        var baseSet = RadarSettings.Load(path) ?? new RadarSettings();
        _effectiveSet = (RadarSettings)baseSet.Duplicate();
        _effectiveSet.Power = baseSet.Power * mult;
        _effectiveSet.ShortName = Site != null ? $"{Site.Name} OTH" : "Coastal OTH";
        return _effectiveSet;
    }

    public override void _Process(double delta)
    {
        TrackFiles.Tick(delta);
        var radarRules = RadarRules.Load();
        if (!radarRules.Enabled || Site == null || Side < 0) return;

        // Immediately go blind when damaged below FixedRadarMinOperational (0.35) or off Link 16
        if (!IsOperational || !Link16.IsUp(this)) return;

        var eaboRules = EaboRules.Load();
        var set = ResolveRadarSet(eaboRules);
        _timer -= (float)delta;
        if (_timer > 0f) return;
        _timer += Mathf.Max(set.ScanPeriod, 0.2f);
        if (_timer < 0f) _timer = set.ScanPeriod;

        Scans++;
        Scan(radarRules, set);
    }

    private void Scan(RadarRules rules, RadarSettings set)
    {
        float antH = AntennaElevationM;
        Vector3 at = new(Site.Pos.X, antH, Site.Pos.Y);
        foreach (var e in RadarEcho.All.ToArray())
        {
            if (!e.Alive || e.RadarInvisible || (e.Side >= 0 && e.Side == Side)) continue;
            if (e.Body is Aircraft.Aircraft groundAc && groundAc.IsOnGround) continue;
            var ret = RadarModel.Compute(rules, set, at, antH, own: null, e);
            if (!ret.InCover) continue;
            if (RadarModel.Rng.Randf() >= rules.Chance(ret.Db)) continue;
            float err = RadarModel.MeasureError(set, ret.Range, ret.Db);
            TrackFiles.Report(Side, e, ret, RadarModel.Measure(e.Body.GlobalPosition, err), err, set.ShortName, from: null, reporter: this);
            Detections++;
        }
    }
}
