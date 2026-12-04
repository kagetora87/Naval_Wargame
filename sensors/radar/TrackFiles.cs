using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Ships;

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
    /// <summary>Player-assigned tactical disposition (NTDS symbology color/shape); defaults to Unknown.</summary>
    public TrackDisposition Disposition = TrackDisposition.Unknown;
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

    /// <summary>A detection of a contact by one of this side's radars.</summary>
    public static RadarTrack Report(int side, RadarEcho echo, in RadarReturn ret, Vector3 measured, float error, string radar, Ship from)
    {
        var rules = RadarRules.Load();
        if (!_bySide.TryGetValue(side, out var list)) _bySide[side] = list = new();
        var t = list.FirstOrDefault(x => x.Echo == echo);
        float q = rules.QualityOf(ret.Db);
        float a = Mathf.Clamp(rules.PositionSmoothing, 0.05f, 1f);
        if (t == null)
        {
            _next[side] = _next.GetValueOrDefault(side) + 1;
            t = new RadarTrack
            {
                Number = _next[side], Side = side, Echo = echo, State = TrackState.Tentative, Position = measured with { Y = 0f },
                Error = error, Quality = q * Mathf.Clamp(rules.QualitySmoothing, 0.05f, 1f), Opened = Now, LastUpdate = Now,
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
                Vector3 predicted = t.Position + t.Velocity * dt;
                Vector3 residual = (measured - predicted) with { Y = 0f };
                t.Position = predicted + residual * a;
                if (dt > 0.05f) t.Velocity += residual * (a * a / (2f - a)) / Mathf.Max(dt, rules.VelocityMinStep);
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
        t.RecentHits.Add(Now);
        t.RecentHits.RemoveAll(h => Now - h > rules.ConfirmWindow);
        if (t.State == TrackState.Tentative && t.RecentHits.Count >= rules.ConfirmHits) { t.State = TrackState.Firm; Firmed?.Invoke(t); }
        else if (t.State == TrackState.Coasting) t.State = TrackState.Firm;
        if (t.Quality >= rules.ClassifyQuality) Classify(rules, t, ret.CrossSection);
        return t;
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
            }
    }

    /// <summary>Where the side believes the contact is now: last estimate moved on by the estimated velocity.</summary>
    public static Vector3 EstimateNow(RadarTrack t) => t.Position + t.Velocity * (float)(Now - t.LastUpdate);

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
