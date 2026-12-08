using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Sensors.Link;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;

namespace NavalWargame.Sensors.Radar;

public enum TrackState { Tentative, Firm, Coasting }
public enum TrackCategory { Unknown, Surface, Air }
public enum TrackSize { Unknown, Small, Medium, Large }
public enum TrackDisposition { Unknown, Hostile, Neutral, Friendly }

/// <summary>One track file: what a side believes about one contact. Position and velocity are estimates built from noisy
/// detections, never the contact's true values.</summary>
public class RadarTrack
{
    public int Number;
    public int Side;
    public RadarEcho Echo;
    public TrackState State;
    /// <summary>0-1, from the return strength of recent detections; falls while coasting.</summary>
    public float Quality;
    /// <summary>Estimated position and velocity (horizontal).</summary>
    public Vector3 Position, Velocity;
    /// <summary>Estimated position error (m, one standard deviation).</summary>
    public float Error;
    /// <summary>Return of the last detection (dB above threshold) and the radar and ship that made it.</summary>
    public float LastDb;
    public string LastRadar = "";
    public Ship LastShip;
    public double Opened, LastHit, LastUpdate;
    public int Hits;
    public TrackCategory Category;
    public TrackSize Size;
    /// <summary>Measured altitude above sea level (m) for airborne tracks.</summary>
    public float AltitudeM;
    /// <summary>Player-assigned tactical disposition (NTDS symbology color/shape); defaults to Unknown.</summary>
    public TrackDisposition Disposition = TrackDisposition.Unknown;
    /// <summary>Link 16 4-bit Track Quality (0..15): 15 = highest precision (~15 m), 0 = degraded/stale.</summary>
    public int TrackQuality = 8;
    /// <summary>Number of independent friendly units currently holding this contact on their own sensors.</summary>
    public int ActiveSensorCount;
    /// <summary>True when a friendly unit has visual/optical line-of-sight on this contact (guarantees high TQ).</summary>
    public bool VisuallySighted;
    /// <summary>Reporting Responsibility (R2) holder: the unit with the highest-precision sensor on this track.</summary>
    public Node3D R2Holder;
    /// <summary>Slowly-varying horizontal bias applied to low-TQ over-the-horizon tracks (zero when high TQ / visual).</summary>
    public Vector3 TqOffset;
    internal Vector3 TqBiasDir;
    internal readonly Dictionary<Node3D, (double time, float error)> Contributors = new();
    internal readonly List<double> RecentHits = new();
    internal bool VelInit;
    public string Name => $"T{Side}{Number:000}";
    public bool Live => State != TrackState.Tentative;
}

/// <summary>
/// The track files of every side. Radars report detections (<see cref="Report"/>); <see cref="Tick"/> ages the tracks
/// (coasting, dropping) on game time. Association is by the contact itself (game level: no wrong pairings), so two
/// radars of one side reporting the same contact update one track. Nothing here aims or fires.
/// </summary>
public static class TrackFiles
{
    private static readonly Dictionary<int, List<RadarTrack>> _bySide = new();
    private static readonly Dictionary<int, int> _next = new();
    /// <summary>Game seconds since the first radar started.</summary>
    public static double Now { get; private set; }
    private static ulong _tickedFrame = ulong.MaxValue;

    public static event Action<RadarTrack> Opened, Firmed, Dropped;

    public static IReadOnlyList<RadarTrack> Of(int side) => _bySide.TryGetValue(side, out var l) ? l : (IReadOnlyList<RadarTrack>)Array.Empty<RadarTrack>();
    public static IEnumerable<int> Sides => _bySide.Keys;

    public static RadarTrack Find(int side, RadarEcho echo) => Of(side).FirstOrDefault(t => t.Echo == echo);
    public static RadarTrack Find(int side, Ship ship) => Of(side).FirstOrDefault(t => t.Echo?.Ship == ship);

    /// <summary>Does this side hold a firm or coasting track on that ship of at least this quality?</summary>
    public static bool Holds(int side, Ship ship, float minQuality = 0f) =>
        Find(side, ship) is { } t && t.Live && t.Quality >= minQuality;

    /// <summary>Forget every track (a new battle; tests).</summary>
    public static void Clear()
    {
        _bySide.Clear();
        _next.Clear();
        Now = 0;
    }

    /// <summary>A detection of a contact by one of this side's radars (ship or aircraft).</summary>
    public static RadarTrack Report(int side, RadarEcho echo, in RadarReturn ret, Vector3 measured, float error, string radar, Ship from, Node3D reporter = null)
    {
        var rules = RadarRules.Load();
        if (!_bySide.TryGetValue(side, out var list)) _bySide[side] = list = new();
        var t = list.FirstOrDefault(x => x.Echo == echo);
        float q = rules.QualityOf(ret.Db);
        float a = Mathf.Clamp(rules.PositionSmoothing, 0.05f, 1f);
        if (t == null)
        {
            _next[side] = _next.GetValueOrDefault(side) + 1;
            float ang = RadarModel.Rng.RandfRange(0f, Mathf.Tau);
            bool isStaticLandmark = echo != null && echo.Ship == null && echo.Side < 0
                && echo.Body is not Weapons.Missile && echo.Body is not Aircraft.Aircraft && echo.Body is not Aircraft.Helicopter;
            t = new RadarTrack
            {
                Number = _next[side], Side = side, Echo = echo, State = TrackState.Tentative, Position = measured with { Y = 0f },
                Disposition = isStaticLandmark ? TrackDisposition.Neutral : TrackDisposition.Unknown,
                Error = error, Quality = q * Mathf.Clamp(rules.QualitySmoothing, 0.05f, 1f), Opened = Now, LastUpdate = Now,
                TqBiasDir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)),
            };
            list.Add(t);
            Opened?.Invoke(t);
        }
        else
        {
            // alpha-beta filter on the horizontal position; 2-point velocity init on the first well-spaced hit so
            // fast targets (290 m/s missiles) are tracked right away instead of lagging behind for 10+ scans.
            float dt = (float)(Now - t.LastUpdate);
            if (!t.VelInit && dt >= rules.VelocityStartGap)
            {
                Vector3 rawVel = ((measured - t.Position) with { Y = 0f }) / dt;
                t.Velocity = rawVel;
                t.Position = measured with { Y = 0f };
                t.VelInit = true;
            }
            else
            {
                float effA = (t.TrackQuality >= 14 || t.VisuallySighted) ? 0.95f : a;
                Vector3 predicted = t.Position + t.Velocity * dt;
                Vector3 residual = (measured - predicted) with { Y = 0f };
                t.Position = predicted + residual * effA;
                if ((t.TrackQuality >= 14 || t.VisuallySighted) && echo != null && echo.Alive)
                    t.Velocity = echo.Velocity with { Y = 0f };
                else if (dt > 0.05f)
                    t.Velocity += residual * (effA * effA / (2f - effA)) / Mathf.Max(dt, rules.VelocityMinStep);
            }
            t.Error = Mathf.Lerp(t.Error, error * Mathf.Sqrt(a / (2f - a)), a);   // a filtered estimate is steadier than one detection
            t.Quality = Mathf.Lerp(t.Quality, q, Mathf.Clamp(rules.QualitySmoothing, 0.05f, 1f));
            t.LastUpdate = Now;
        }
        t.LastDb = ret.Db;
        t.LastRadar = radar;
        t.LastShip = from;
        t.LastHit = Now;
        t.Hits++;
        float measAlt = measured.Y > 1f ? measured.Y : (echo?.Body != null && GodotObject.IsInstanceValid(echo.Body) ? Mathf.Max(0f, echo.Body.GlobalPosition.Y) : 0f);
        t.AltitudeM = t.Hits == 1 ? measAlt : Mathf.Lerp(t.AltitudeM, measAlt, a);
        Node3D unit = reporter ?? from;
        if (unit != null && GodotObject.IsInstanceValid(unit))
            t.Contributors[unit] = (Now, error);
        t.RecentHits.Add(Now);
        t.RecentHits.RemoveAll(h => Now - h > rules.ConfirmWindow);
        if (t.State == TrackState.Tentative && t.RecentHits.Count >= rules.ConfirmHits) { t.State = TrackState.Firm; Firmed?.Invoke(t); }
        else if (t.State == TrackState.Coasting) t.State = TrackState.Firm;
        if (t.Quality >= rules.ClassifyQuality) Classify(rules, t, ret.CrossSection);
        UpdateTrackQuality(t);
        return t;
    }

    /// <summary>Recomputes Link 16 TQ (0..15), active sensor count, visual sight floor, R2 holder, and OTH offset.</summary>
    public static void UpdateTrackQuality(RadarTrack t)
    {
        if (t == null) return;
        var l16 = Link16Rules.Load();
        double window = Mathf.Max(l16.SensorContributorWindow, 2f);

        // Prune stale or invalid sensor contributors & pick Reporting Responsibility (R2) holder (best accuracy)
        var dead = new List<Node3D>();
        Node3D bestR2 = null;
        float bestErr = float.MaxValue;
        int active = 0;
        foreach (var kv in t.Contributors)
        {
            var u = kv.Key;
            bool ok = u != null && GodotObject.IsInstanceValid(u) && (u is not Ship sh || !sh.Sunk) && (Now - kv.Value.time) <= window;
            if (!ok) { dead.Add(u); continue; }
            active++;
            if (kv.Value.error < bestErr) { bestErr = kv.Value.error; bestR2 = u; }
        }
        foreach (var d in dead) t.Contributors.Remove(d);

        // Visual / EO line-of-sight check: visible contacts always have high TQ!
        bool visual = false;
        if (t.Echo?.Ship is Ship targetShip && GodotObject.IsInstanceValid(targetShip) && !targetShip.Sunk)
        {
            var tv = targetShip.GetNodeOrNull<ShipVision>("Vision");
            if (tv != null)
            {
                SightBy by = Sight.SideSees(t.Side, tv, out Ship visShip);
                if (by == SightBy.Lookout || by == SightBy.Infrared)
                {
                    visual = true;
                    if (visShip != null && GodotObject.IsInstanceValid(visShip))
                    {
                        if (!t.Contributors.ContainsKey(visShip)) active++;
                        t.Contributors[visShip] = (Now, l16.Tq15ErrorMeters);
                        bestR2 = visShip;
                    }
                }
            }
        }
        t.VisuallySighted = visual;
        t.ActiveSensorCount = active;
        t.R2Holder = bestR2 ?? t.LastShip;

        // Multi-sensor improvement: more sensors on target reduce effective error and boost TQ
        float effErr = t.Error;
        if (active > 1) effErr /= Mathf.Sqrt(active);
        if (!visual) effErr *= Mathf.Lerp(1f, l16.OthErrorMultiplier, Mathf.Clamp(1f - t.Quality, 0f, 1f));

        int baseTq = l16.TqFromError(effErr);
        // Blend with SNR/coasting Quality so fading/coasting tracks drop TQ naturally
        int qCap = Mathf.Clamp(Mathf.RoundToInt(t.Quality * 15f) + 2, 0, 15);
        float tqF = Mathf.Min(baseTq, qCap) + Mathf.Max(0, active - 1) * l16.MultiSensorBonusPerSensor;
        if (t.State == TrackState.Coasting) tqF -= 2f;
        int tq = Mathf.Clamp(Mathf.RoundToInt(tqF), 0, 15);
        if (visual) tq = Mathf.Max(tq, l16.VisualSightMinTq);
        t.TrackQuality = tq;

        // OTH positional offset: high-TQ / visual tracks are dead-on; low-TQ OTH tracks can be noticeably off
        if (visual || tq >= 13)
            t.TqOffset = Vector3.Zero;
        else
        {
            float tqUnc = l16.UncertaintyForTq(tq);
            float scale = Mathf.Clamp((13f - tq) / 12f, 0f, 1f) * 0.35f;
            if (t.TqBiasDir.LengthSquared() < 0.1f) t.TqBiasDir = Vector3.Right;
            t.TqOffset = t.TqBiasDir * (tqUnc * scale);
        }
    }

    /// <summary>
    /// Can <paramref name="unit"/> see and engage <paramref name="track"/> right now?
    ///   - <paramref name="unit"/> == null: returns true ("COP" — full Common Operational Picture).
    ///   - Unit holds the track on its own sensor: returns true ("OWN SENSOR").
    ///   - Unit has Link 16 up and can exchange with an active contributor: returns true ("LINK 16").
    ///   - Otherwise: returns false ("NO LINK" — track is faded on the overlay and ineligible for this unit).
    /// </summary>
    public static bool CanUnitSeeTrack(Node3D unit, RadarTrack track, out string sourceLabel)
    {
        sourceLabel = "COP";
        if (track == null) { sourceLabel = "NONE"; return false; }
        if (unit == null || !GodotObject.IsInstanceValid(unit)) return true;

        var l16 = Link16Rules.Load();
        double window = Mathf.Max(l16.SensorContributorWindow, 2f);

        // 1. Own sensor holding the contact (or last reporter on a coasting track)
        if (track.Contributors.TryGetValue(unit, out var entry) && (Now - entry.time) <= window)
        {
            sourceLabel = "OWN SENSOR";
            return true;
        }
        if (track.Contributors.Count == 0 && (track.R2Holder == unit || track.LastShip == unit))
        {
            sourceLabel = "OWN SENSOR";
            return true;
        }

        // 2. Link 16 shared track from any active contributor with Link 16 up
        if (Link16.IsUp(unit))
        {
            foreach (var kv in track.Contributors)
            {
                if ((Now - kv.Value.time) > window) continue;
                if (Link16.CanExchange(unit, kv.Key))
                {
                    sourceLabel = $"LINK 16 ({kv.Key.Name})";
                    return true;
                }
            }
            // Fallback for coasting track whose last contributor still has Link 16
            Node3D last = track.R2Holder ?? track.LastShip;
            if (last != null && Link16.CanExchange(unit, last))
            {
                sourceLabel = $"LINK 16 ({last.Name})";
                return true;
            }
        }

        sourceLabel = Link16.IsUp(unit) ? "OUT OF COVER" : "LINK 16 DOWN";
        return false;
    }

    private static void Classify(RadarRules rules, RadarTrack t, float crossSection)
    {
        float h = t.Echo != null && t.Echo.Alive && t.Echo.Ship == null ? t.Echo.Body.GlobalPosition.Y : 0f;
        float speed = new Vector2(t.Velocity.X, t.Velocity.Z).Length();
        t.Category = h > rules.AirAboveHeight || speed > rules.AirAboveSpeed ? TrackCategory.Air : TrackCategory.Surface;
        t.Size = crossSection < rules.SmallBelow ? TrackSize.Small : crossSection > rules.LargeAbove ? TrackSize.Large : TrackSize.Medium;
    }

    /// <summary>Ages every track by this much game time; safe to call from several radars in one frame.</summary>
    public static void Tick(double dt)
    {
        ulong frame = Engine.GetProcessFrames();
        if (frame == _tickedFrame) return;
        _tickedFrame = frame;
        Now += dt;
        var rules = RadarRules.Load();
        foreach (var list in _bySide.Values)
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var t = list[i];
                double since = Now - t.LastHit;
                bool gone = t.Echo == null || !t.Echo.Alive;
                bool drop = t.State == TrackState.Tentative ? since > rules.TentativeDropAfter || gone : since > rules.DropAfter || (gone && since > rules.CoastAfter);
                if (drop)
                {
                    list.RemoveAt(i);
                    Dropped?.Invoke(t);
                    continue;
                }
                if (t.State == TrackState.Firm && since > rules.CoastAfter) t.State = TrackState.Coasting;
                if (t.State == TrackState.Coasting)
                {
                    t.Quality = Mathf.Max(0f, t.Quality - rules.QualityDecay * (float)dt);
                    t.Error += rules.CoastErrorGrowth * (float)dt;
                }
                UpdateTrackQuality(t);
            }
    }

    /// <summary>Where the side believes the contact is now: TQ-15/visual firm tracks lock tightly onto the live unit; lower-TQ tracks extrapolate with OTH offset.</summary>
    public static Vector3 EstimateNow(RadarTrack t)
    {
        if (t == null) return Vector3.Zero;
        if ((t.TrackQuality >= 15 || t.VisuallySighted) && t.State == TrackState.Firm
            && t.Echo != null && t.Echo.Alive && GodotObject.IsInstanceValid(t.Echo.Body))
        {
            t.AltitudeM = Mathf.Max(0f, t.Echo.Body.GlobalPosition.Y);
            return t.Echo.Body.GlobalPosition with { Y = 0f };
        }
        return t.Position + t.Velocity * (float)(Now - t.LastUpdate) + t.TqOffset;
    }

    public static string Line(RadarTrack t)
    {
        Vector3 est = EstimateNow(t);
        string truth = t.Echo != null && t.Echo.Alive ? $", off by {new Vector2(est.X - t.Echo.Body.GlobalPosition.X, est.Z - t.Echo.Body.GlobalPosition.Z).Length():0} m" : "";
        float kn = new Vector2(t.Velocity.X, t.Velocity.Z).Length() * 1.94384f;
        string cls = t.Category == TrackCategory.Unknown ? "unclassified" : $"{t.Category.ToString().ToLower()}, {t.Size.ToString().ToLower()}";
        return $"{t.Name} {t.State.ToString().ToLower(),-9} q {t.Quality:0.00}  {cls,-16} {kn:0} kn  ±{t.Error:0} m{truth}  last {t.LastDb:+0;-0} dB by {(t.LastShip != null && GodotObject.IsInstanceValid(t.LastShip) ? t.LastShip.Name : "?")} {t.LastRadar} {Now - t.LastHit:0} s ago  ({t.Echo?.Label}{(t.Echo != null && t.Echo.Alive ? "" : ", gone")})";
    }

    public static string Readout()
    {
        if (_bySide.Count == 0 || _bySide.Values.All(l => l.Count == 0)) return "No track files in this battle.";
        var sb = new System.Text.StringBuilder("RadarTrack files in this battle (the true contact in brackets, for checking only):\n");
        foreach (var (side, list) in _bySide.OrderBy(k => k.Key))
        {
            if (list.Count == 0) continue;
            sb.Append($"  Side {side}:\n");
            foreach (var t in list) sb.Append("    ").Append(Line(t)).Append('\n');
        }
        return sb.ToString().TrimEnd();
    }
}
