using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.World;
using NavalWargame.World.Campaign;
using NavalWargame.World.Theater;

namespace NavalWargame.Sensors.Satvul;

/// <summary>Orbital ISR satellite sensor modality.</summary>
public enum SatelliteSensorKind
{
    /// <summary>Synthetic Aperture Radar: all-weather, sees through cloud and night, degraded by heavy sea clutter.</summary>
    Sar,
    /// <summary>Electro-Optical imaging: high-resolution daylight optical, blocked by night or fog/rain/storm.</summary>
    Eo,
    /// <summary>Electronic Intelligence: detects radiating ships/radars in EmitterRegistry; defeated by EMCON Alpha.</summary>
    Elint,
}

/// <summary>Definition of one satellite in a Blue or Red orbital ISR constellation.</summary>
public sealed class SatelliteDef
{
    public string Name = "SAT-1";
    public int Side = 1;
    public SatelliteSensorKind Kind = SatelliteSensorKind.Sar;
    public float OrbitPeriodSec = 5400f;
    public float PhaseOffsetSec = 0f;
    public float SwathWidthKm = 180f;
    public float GroundTrackHeadingDeg = 195f;
    public Vector2 PassCenterXz = Vector2.Zero;
    internal int LastSweptOrbitIndex = -1;
}

/// <summary>One predicted or active Satellite Vulnerability (SATVUL) overhead pass window.</summary>
public readonly record struct SatvulPass(
    string SatelliteName,
    int Side,
    SatelliteSensorKind Kind,
    double StartsAtSec,
    double EndsAtSec,
    double SecondsUntilStart,
    bool IsActive,
    float SwathWidthKm,
    float GroundTrackHeadingDeg);

/// <summary>
/// Orbital ISR &amp; Satellite Vulnerability (SATVUL) pass scheduler.
/// Predicts upcoming Blue/Red SAR, EO, and ELINT overhead sweeps via <see cref="UpcomingPasses"/>
/// and, when <see cref="SatvulRules.Enabled"/> is true, executes live sweeps that inject low-TQ
/// snapshot tracks into <see cref="TrackFiles"/>.
/// </summary>
public partial class OrbitalScheduler : Node
{
    public static OrbitalScheduler Current { get; private set; }

    public readonly List<SatelliteDef> Satellites = new();
    public double SimClockSec { get; private set; }
    public int SweepsExecuted { get; private set; }
    public int DetectionsReported { get; private set; }

    public event Action<SatelliteDef, int> PassSwept;

    private readonly RandomNumberGenerator _rng = new();

    public override void _EnterTree()
    {
        Current = this;
        _rng.Randomize();
    }

    public override void _ExitTree()
    {
        if (Current == this) Current = null;
    }

    public void SeedRng(ulong seed) => _rng.Seed = seed;

    public void AddSatellite(SatelliteDef sat)
    {
        if (sat != null) Satellites.Add(sat);
    }

    /// <summary>Populates a balanced Blue + Red SAR/EO/ELINT constellation with staggered orbital phases.</summary>
    public void SpawnDefaultConstellation()
    {
        var rules = SatvulRules.Load();
        float p = Mathf.Max(rules.DefaultOrbitPeriodSec, 300f);
        float w = rules.DefaultSwathWidthKm;
        Satellites.Clear();

        Satellites.Add(new SatelliteDef { Name = "RED-SAR-1", Side = 1, Kind = SatelliteSensorKind.Sar, OrbitPeriodSec = p, PhaseOffsetSec = p * 0.10f, SwathWidthKm = w, GroundTrackHeadingDeg = 195f });
        Satellites.Add(new SatelliteDef { Name = "RED-ELINT-1", Side = 1, Kind = SatelliteSensorKind.Elint, OrbitPeriodSec = p, PhaseOffsetSec = p * 0.35f, SwathWidthKm = w * 1.4f, GroundTrackHeadingDeg = 190f });
        Satellites.Add(new SatelliteDef { Name = "RED-EO-1", Side = 1, Kind = SatelliteSensorKind.Eo, OrbitPeriodSec = p, PhaseOffsetSec = p * 0.65f, SwathWidthKm = w * 0.7f, GroundTrackHeadingDeg = 200f });

        Satellites.Add(new SatelliteDef { Name = "BLUE-SAR-1", Side = 0, Kind = SatelliteSensorKind.Sar, OrbitPeriodSec = p, PhaseOffsetSec = p * 0.22f, SwathWidthKm = w, GroundTrackHeadingDeg = 15f });
        Satellites.Add(new SatelliteDef { Name = "BLUE-ELINT-1", Side = 0, Kind = SatelliteSensorKind.Elint, OrbitPeriodSec = p, PhaseOffsetSec = p * 0.50f, SwathWidthKm = w * 1.4f, GroundTrackHeadingDeg = 20f });
        Satellites.Add(new SatelliteDef { Name = "BLUE-EO-1", Side = 0, Kind = SatelliteSensorKind.Eo, OrbitPeriodSec = p, PhaseOffsetSec = p * 0.80f, SwathWidthKm = w * 0.7f, GroundTrackHeadingDeg = 12f });
    }

    // -------------------------------------------------------------------------
    // Pure-C# Sensor Physics Helpers (SAR / EO / ELINT)
    // -------------------------------------------------------------------------

    /// <summary>EO optical satellite gate: blocked by night (light &lt; EoMinLight01) or heavy cloud/fog/storm.</summary>
    public static bool CanEoDetect(float light01, float weatherVisibilityKm, SatvulRules rules, out string blockReason)
    {
        rules ??= SatvulRules.Load();
        if (light01 < rules.EoMinLight01)
        {
            blockReason = $"night (light {light01:0.00} < {rules.EoMinLight01:0.00})";
            return false;
        }
        if (weatherVisibilityKm < rules.EoMinVisibilityKm)
        {
            blockReason = $"cloud/weather (vis {weatherVisibilityKm:0.0} km < {rules.EoMinVisibilityKm:0.0} km)";
            return false;
        }
        blockReason = "";
        return true;
    }

    /// <summary>SAR radar satellite gate: all-weather (sees through cloud &amp; night), gently degraded by rough sea clutter above Sea State 4.</summary>
    public static bool CanSarDetect(int seaState, float rcsSqm, SatvulRules rules, out float prob01)
    {
        rules ??= SatvulRules.Load();
        if (rcsSqm <= 1f) { prob01 = 0f; return false; }
        float baseProb = rcsSqm >= 250f ? 0.96f : Mathf.Clamp(0.55f + (rcsSqm / 250f) * 0.40f, 0.25f, 0.96f);
        int rough = Math.Max(0, seaState - 4);
        prob01 = Mathf.Clamp(baseProb - rough * rules.SarSeaClutterDegradePerState, 0.15f, 0.98f);
        return prob01 > 0f;
    }

    /// <summary>ELINT satellite gate: detects ONLY targets with an active RF emitter in <paramref name="emitters"/> (defeated by EMCON Alpha).</summary>
    public static bool CanElintDetect(Node3D target, IReadOnlyList<ActiveEmitter> emitters, out ActiveEmitter matched)
    {
        matched = default;
        if (target == null || emitters == null) return false;
        for (int i = 0; i < emitters.Count; i++)
        {
            if (emitters[i].Owner == target)
            {
                matched = emitters[i];
                return true;
            }
        }
        return false;
    }

    /// <summary>True if <paramref name="worldXz"/> lies within the satellite's ground-track swath band.</summary>
    public static bool PointInSwath(Vector2 worldXz, SatelliteDef sat)
    {
        if (sat == null) return false;
        float halfSwathM = Mathf.Max(sat.SwathWidthKm * 500f, 1000f);
        float rad = Mathf.DegToRad(sat.GroundTrackHeadingDeg);
        Vector2 along = new(Mathf.Sin(rad), -Mathf.Cos(rad));
        Vector2 across = new(-along.Y, along.X);
        float crossDist = Mathf.Abs((worldXz - sat.PassCenterXz).Dot(across));
        return crossDist <= halfSwathM;
    }

    // -------------------------------------------------------------------------
    // SATVUL Window Prediction
    // -------------------------------------------------------------------------

    /// <summary>
    /// Returns the sorted SATVUL Window List of upcoming or currently active overhead passes within
    /// <paramref name="lookaheadSec"/>. Pass <paramref name="side"/> = -1 for both sides.
    /// </summary>
    public List<SatvulPass> UpcomingPasses(int side, double lookaheadSec)
    {
        var list = new List<SatvulPass>();
        var rules = SatvulRules.Load();
        float scale = CampaignRules.Load().EffectiveTimeScale;
        double passDur = Math.Max(rules.PassDurationSec * scale, 2.0);
        double horizon = SimClockSec + Math.Max(lookaheadSec, 0.0);

        foreach (var sat in Satellites)
        {
            if (side >= 0 && sat.Side != side) continue;
            double period = Math.Max(sat.OrbitPeriodSec * scale, passDur + 5.0);
            double phase = sat.PhaseOffsetSec * scale;

            int kStart = Math.Max(0, (int)Math.Floor((SimClockSec - phase - passDur) / period));
            for (int k = kStart; k < kStart + 32; k++)
            {
                double start = phase + k * period;
                double end = start + passDur;
                if (end < SimClockSec) continue;
                if (start > horizon) break;
                bool active = SimClockSec >= start && SimClockSec <= end;
                list.Add(new SatvulPass(
                    sat.Name,
                    sat.Side,
                    sat.Kind,
                    start,
                    end,
                    Math.Max(0.0, start - SimClockSec),
                    active,
                    sat.SwathWidthKm,
                    sat.GroundTrackHeadingDeg));
            }
        }

        list.Sort((a, b) => a.StartsAtSec.CompareTo(b.StartsAtSec));
        return list;
    }

    // -------------------------------------------------------------------------
    // Live Orbital Sweep Execution
    // -------------------------------------------------------------------------

    public override void _Process(double delta)
    {
        if (delta <= 0.0) return;
        SimClockSec += delta;

        var rules = SatvulRules.Load();
        if (!rules.Enabled || Satellites.Count == 0) return;

        float scale = CampaignRules.Load().EffectiveTimeScale;
        double passDur = Math.Max(rules.PassDurationSec * scale, 2.0);

        foreach (var sat in Satellites)
        {
            double period = Math.Max(sat.OrbitPeriodSec * scale, passDur + 5.0);
            double phase = sat.PhaseOffsetSec * scale;
            if (SimClockSec < phase) continue;

            int orbitIdx = (int)Math.Floor((SimClockSec - phase) / period);
            double start = phase + orbitIdx * period;
            double end = start + passDur;
            if (SimClockSec >= start && SimClockSec <= end && sat.LastSweptOrbitIndex != orbitIdx)
            {
                sat.LastSweptOrbitIndex = orbitIdx;
                ExecuteSweep(sat, rules);
            }
        }
    }

    private void ExecuteSweep(SatelliteDef sat, SatvulRules rules)
    {
        SweepsExecuted++;
        int found = 0;

        if (sat.Kind == SatelliteSensorKind.Eo)
        {
            float visKm = Conditions.Settings.Weather?.Visibility ?? 30f;
            if (!CanEoDetect(Conditions.Light, visKm, rules, out _))
            {
                PassSwept?.Invoke(sat, 0);
                return;
            }
        }

        IReadOnlyList<ActiveEmitter> emitters = sat.Kind == SatelliteSensorKind.Elint ? EmitterRegistry.Refresh() : null;

        // 1. Evaluate enemy surface ships (submerged subs below periscope depth are invisible to orbital SAR/EO/ELINT)
        foreach (var ship in Ship.All)
        {
            if (ship == null || !IsInstanceValid(ship) || ship.Sunk || ship.Side == sat.Side || ship.Side < 0) continue;
            if (ship is Submarine sub && sub.CurrentDepthMeters > 19f) continue;
            if (!PointInSwath(new Vector2(ship.GlobalPosition.X, ship.GlobalPosition.Z), sat)) continue;

            var rEcho = ship.GetNodeOrNull<RadarEcho>("RadarEcho");
            if (rEcho == null || !rEcho.Alive) continue;

            bool detected = false;
            float errM = rules.SnapshotPositionErrorM;
            string tag = $"{sat.Name} ({sat.Kind.ToString().ToUpperInvariant()})";

            if (sat.Kind == SatelliteSensorKind.Sar)
            {
                float rcs = rEcho.Settings?.CrossSection ?? 500f;
                if (CanSarDetect(Conditions.SeaState, rcs, rules, out float prob) && _rng.Randf() <= prob)
                    detected = true;
            }
            else if (sat.Kind == SatelliteSensorKind.Eo)
            {
                detected = true;
            }
            else if (sat.Kind == SatelliteSensorKind.Elint)
            {
                if (CanElintDetect(ship, emitters, out var em))
                {
                    detected = true;
                    errM = rules.ElintPositionErrorM;
                    tag = $"{sat.Name} ELINT ({em.EmitterId})";
                }
            }

            if (!detected) continue;

            float ang = _rng.Randf() * Mathf.Tau;
            Vector3 measured = ship.GlobalPosition + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * (errM * 0.45f);
            var ret = new RadarReturn
            {
                Db = 3.5f, // modest snapshot return -> low-TQ cue in TrackFiles
                Range = 500000f,
                CrossSection = rEcho.Settings?.CrossSection ?? 500f,
                Blocked = "",
            };
            TrackFiles.Report(sat.Side, rEcho, ret, measured, errM, tag, from: null, reporter: null);
            found++;
            DetectionsReported++;
        }

        // 2. ELINT satellites also detect radiating enemy FixedRadarSite installations
        if (sat.Kind == SatelliteSensorKind.Elint && emitters != null)
        {
            foreach (var fr in FixedRadarSite.All)
            {
                if (fr == null || !IsInstanceValid(fr) || !fr.IsOperational || fr.Side == sat.Side || fr.Side < 0) continue;
                if (!PointInSwath(fr.Site.Pos, sat)) continue;
                if (!CanElintDetect(fr, emitters, out var em)) continue;

                // Ensure the fixed radar has a RadarEcho so TrackFiles can hold a low-TQ snapshot on it
                var rEcho = fr.GetNodeOrNull<RadarEcho>("RadarEcho");
                if (rEcho == null)
                {
                    rEcho = RadarEcho.Attach(fr, new RadarEchoSettings
                    {
                        ContactName = fr.Site.Name,
                        CrossSection = 300f,
                        BowOnFactor = 1.0f,
                        Height = fr.TowerHeightM,
                    }, ship: null, side: fr.Side);
                }
                float errM = rules.ElintPositionErrorM;
                float ang = _rng.Randf() * Mathf.Tau;
                Vector3 measured = fr.GlobalPosition + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * (errM * 0.45f);
                var ret = new RadarReturn { Db = 4.0f, Range = 500000f, CrossSection = 300f, Blocked = "" };
                TrackFiles.Report(sat.Side, rEcho, ret, measured, errM, $"{sat.Name} ELINT ({em.EmitterId})", from: null, reporter: null);
                found++;
                DetectionsReported++;
            }
        }

        PassSwept?.Invoke(sat, found);
    }
}
