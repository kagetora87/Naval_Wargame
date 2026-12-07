using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Link;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Sonar;
using NavalWargame.Sensors.Tma;
using NavalWargame.Ships;
using NavalWargame.Weapons.Doctrine;

namespace NavalWargame.Sensors.Esm;

/// <summary>Passive sensor source that produced a Line-of-Bearing cut.</summary>
public enum LobSource
{
    Esm,
    PassiveSonar,
    Sonobuoy,
}

/// <summary>Lifecycle and geometric solution state of a <see cref="BearingTrack"/>.</summary>
public enum BearingTrackState
{
    BearingOnly,
    CrossFixed,
    Coasting,
}

/// <summary>One timestamped bearing-only measurement from a single observer.</summary>
public readonly record struct LobCut(
    Node3D Observer,
    Vector3 Origin,
    float BearingDeg,
    float BearingErrorDeg,
    double Timestamp,
    LobSource Source);

/// <summary>Result of a 2D weighted least-squares LOB triangulation and 1-sigma covariance ellipse.</summary>
public readonly record struct CrossFixResult(
    bool Valid,
    Vector3 FixPosition,
    float SemiMajorM,
    float SemiMinorM,
    float EllipseAngleDeg,
    float MaxIntersectionAngleDeg,
    int CutsUsed);

/// <summary>Per-emitter ESM intercept record associated with a <see cref="BearingTrack"/>.</summary>
public sealed class EsmEmitterHit
{
    public string EmitterId = "";
    public EmitterClass EmitterClass = EmitterClass.Unknown;
    public EmitterBand Band = EmitterBand.SearchRadar;
    public string ProbablePlatform = "Unknown";
    public double LastReceivedTime;
    public int Hits;
    public float BestDb = float.NegativeInfinity;
    public string LastObserverName = "";
}

/// <summary>
/// One side's passive bearing-only track on a single emitting/acoustic target.
/// Holds per-observer LOB cuts, emitter classification, and (when >= 2 Link-16-connected observers
/// have non-degenerate cuts) a triangulated 2D position and 1-sigma error ellipse.
/// </summary>
public sealed class BearingTrack
{
    public int Number;
    public int Side;
    public Node3D TargetOwner;
    public BearingTrackState State = BearingTrackState.BearingOnly;
    public double Opened;
    public double LastCut;
    public int Hits;

    // Classification (populated at ClassifyMinDb or ClassifyHits)
    public EmitterClass EmitterClass = EmitterClass.Unknown;
    public string EmitterId = "";
    public string ProbablePlatform = "Unknown";
    public float BestSignalExcessDb = float.NegativeInfinity;

    // Latest single-cut summary
    public float LatestBearingDeg;
    public float LatestBearingErrorDeg;
    public Vector3 LatestOrigin;
    public Node3D LatestObserver;
    public LobSource LatestSource;

    // Cross-fix solution (valid when State == CrossFixed, or coasted from last fix)
    public bool HasFix;
    public Vector3 FixPosition;
    public float SemiMajorM;
    public float SemiMinorM;
    public float EllipseAngleDeg;
    public float MaxIntersectionAngleDeg;

    /// <summary>Latest cut per observer node (updated in place on each intercept from that observer).</summary>
    public readonly Dictionary<Node3D, LobCut> Cuts = new();

    /// <summary>Per-emitter ESM intercept history for Contact Card display (emitter ID/band -> last received time &amp; hits).</summary>
    public readonly Dictionary<string, EsmEmitterHit> EmitterHits = new();

    /// <summary>Per-observer chronological bearing history used by the single-observer TMA solver.</summary>
    public readonly Dictionary<Node3D, List<TmaSample>> TmaHistory = new();

    /// <summary>Latest single-observer Bearing-Only TMA solution (valid when <see cref="HasTmaSolution"/> is true).</summary>
    public TmaSolution Tma;

    public bool HasTmaSolution => Tma.State is TmaState.RoughSolution or TmaState.FireControlSolution;
    public bool HasAnyFix => HasFix || HasTmaSolution;

    public string Name => $"B{Side}{Number:000}";
}

/// <summary>
/// Separate passive bearing-track registry (`BearingTrackFiles`) keeping bearing-only LOB tracks
/// apart from active 3D `TrackFiles`, with multi-platform Link-16 cross-fixing (including 1-hop
/// airborne relay) and an opt-in bridge (`EsmRules.EsmFeedsTrackFiles`) into `TrackFiles`.
/// </summary>
public static class BearingTrackFiles
{
    private static readonly Dictionary<int, List<BearingTrack>> _bySide = new();
    private static readonly Dictionary<int, int> _next = new();
    private static ulong _tickedFrame = ulong.MaxValue;

    /// <summary>Game seconds elapsed for bearing track aging.</summary>
    public static double Now { get; private set; }

    public static event Action<BearingTrack> Opened, CrossFixed, Dropped;

    public static IReadOnlyList<BearingTrack> Of(int side) =>
        _bySide.TryGetValue(side, out var l) ? l : (IReadOnlyList<BearingTrack>)Array.Empty<BearingTrack>();

    public static BearingTrack Find(int side, Node3D targetOwner)
    {
        var list = Of(side);
        for (int i = 0; i < list.Count; i++)
            if (list[i].TargetOwner == targetOwner) return list[i];
        return null;
    }

    public static void Clear()
    {
        _bySide.Clear();
        _next.Clear();
        Now = 0.0;
        _tickedFrame = ulong.MaxValue;
    }

    /// <summary>
    /// Reports a new passive LOB cut for <paramref name="targetOwner"/> on <paramref name="side"/>,
    /// updates emitter classification, runs Link-16 multi-platform cross-fixing, and optionally bridges
    /// tight cross-fixes into <see cref="TrackFiles"/> when <see cref="EsmRules.EsmFeedsTrackFiles"/> is enabled.
    /// </summary>
    public static BearingTrack ReportCut(
        int side,
        Node3D targetOwner,
        in LobCut cut,
        float signalExcessDb = 0f,
        string emitterId = "",
        EmitterBand band = EmitterBand.SearchRadar,
        string sensorShortName = "ESM")
    {
        if (targetOwner == null || !GodotObject.IsInstanceValid(targetOwner)) return null;
        var rules = EsmRules.Load();
        if (!_bySide.TryGetValue(side, out var list))
            _bySide[side] = list = new List<BearingTrack>();

        BearingTrack track = null;
        for (int i = 0; i < list.Count; i++)
            if (list[i].TargetOwner == targetOwner) { track = list[i]; break; }

        bool isNew = track == null;
        if (isNew)
        {
            _next[side] = _next.GetValueOrDefault(side) + 1;
            track = new BearingTrack
            {
                Number = _next[side],
                Side = side,
                TargetOwner = targetOwner,
                State = BearingTrackState.BearingOnly,
                Opened = Now,
            };
            list.Add(track);
        }

        var stamped = cut with { Timestamp = Now };
        if (stamped.Observer != null && GodotObject.IsInstanceValid(stamped.Observer))
            track.Cuts[stamped.Observer] = stamped;

        track.LastCut = Now;
        track.Hits++;
        track.LatestBearingDeg = stamped.BearingDeg;
        track.LatestBearingErrorDeg = stamped.BearingErrorDeg;
        track.LatestOrigin = stamped.Origin;
        track.LatestObserver = stamped.Observer;
        track.LatestSource = stamped.Source;
        if (signalExcessDb > track.BestSignalExcessDb) track.BestSignalExcessDb = signalExcessDb;

        // Record per-emitter ESM intercept with timestamp (skip acoustic sonobuoy LOBs)
        if (stamped.Source != LobSource.Sonobuoy)
        {
            string hitKey = !string.IsNullOrEmpty(emitterId) ? emitterId : band.ToString();
            var (clsNow, platNow) = !string.IsNullOrEmpty(emitterId)
                ? EmitterLibrary.Classify(emitterId, band)
                : (EmitterClass.Unknown, "Unknown");
            if (!track.EmitterHits.TryGetValue(hitKey, out var eh))
            {
                eh = new EsmEmitterHit { EmitterId = hitKey, Band = band };
                track.EmitterHits[hitKey] = eh;
            }
            eh.Band = band;
            if (clsNow != EmitterClass.Unknown) eh.EmitterClass = clsNow;
            if (!string.IsNullOrEmpty(platNow) && platNow != "Unknown") eh.ProbablePlatform = platNow;
            eh.LastReceivedTime = Now;
            eh.Hits++;
            if (signalExcessDb > eh.BestDb) eh.BestDb = signalExcessDb;
            if (stamped.Observer != null && GodotObject.IsInstanceValid(stamped.Observer))
                eh.LastObserverName = stamped.Observer.Name;
        }

        // Emitter classification once SNR or hit-count threshold is met
        if (!string.IsNullOrEmpty(emitterId) && (signalExcessDb >= rules.ClassifyMinDb || track.Hits >= rules.ClassifyHits))
        {
            track.EmitterId = emitterId;
            var (cls, plat) = EmitterLibrary.Classify(emitterId, band);
            track.EmitterClass = cls;
            track.ProbablePlatform = plat;

            // Feed PID evidence ledger when ESM classifies an emitter
            var rt = track.TargetOwner is Ship tShip ? TrackFiles.Find(side, tShip) : null;
            if (cls is EmitterClass.MilitarySearch or EmitterClass.FireControl or EmitterClass.Jammer)
            {
                PidSource src = PidSource.EsmMilitaryEmitter;
                if (cls == EmitterClass.FireControl) src |= PidSource.HostileAct;
                var rec = PidLedger.AddEvidence(side, track.TargetOwner, src, rt);
                if (rec != null && rec.HasAisCivilian)
                    PidLedger.AddEvidence(side, track.TargetOwner, PidSource.AisMismatch, rt);
            }
            else if (cls == EmitterClass.Navigation)
            {
                PidLedger.AddEvidence(side, track.TargetOwner, PidSource.NavRadarOnly, rt);
            }
        }

        if (isNew) Opened?.Invoke(track);

        bool wasFixed = track.State == BearingTrackState.CrossFixed;
        EvaluateCrossFix(rules, track);
        if (!wasFixed && track.State == BearingTrackState.CrossFixed)
            CrossFixed?.Invoke(track);

        // Single-observer Bearing-Only TMA (mobile surface/sub observers)
        if (stamped.Source != LobSource.Sonobuoy && stamped.Observer is Ship obsShip && GodotObject.IsInstanceValid(obsShip))
        {
            var tmaRules = TmaRules.Load();
            if (!track.TmaHistory.TryGetValue(obsShip, out var hist))
                track.TmaHistory[obsShip] = hist = new List<TmaSample>();

            if (hist.Count == 0 || (Now - hist[^1].Timestamp) >= tmaRules.MinSampleIntervalSec)
            {
                hist.Add(new TmaSample(stamped.Origin, obsShip.CurrentHeadingDeg, stamped.BearingDeg, stamped.BearingErrorDeg, Now));
                int maxPts = Math.Max(tmaRules.MaxHistoryPoints, 10);
                if (hist.Count > maxPts) hist.RemoveRange(0, hist.Count - maxPts);
                track.Tma = TmaSolver.Solve(hist, Now, tmaRules);
            }

            if (tmaRules.TmaFeedsTrackFiles
                && track.HasTmaSolution
                && track.Tma.SolutionQuality01 >= tmaRules.PromoteQuality)
            {
                PromoteTmaToTrackFiles(side, track, signalExcessDb);
            }
        }

        // Opt-in bridge into TrackFiles (ESM cross-fix)
        if (rules.EsmFeedsTrackFiles
            && stamped.Source == LobSource.Esm
            && track.State == BearingTrackState.CrossFixed
            && track.HasFix
            && track.SemiMajorM <= rules.PromotionMaxErrorM)
        {
            PromoteToTrackFiles(side, track, signalExcessDb, sensorShortName);
        }

        return track;
    }

    private static void PromoteTmaToTrackFiles(int side, BearingTrack track, float signalExcessDb)
    {
        var echo = RadarEcho.For(track.TargetOwner);
        if (echo == null || !echo.Alive) return;
        float rangeM = track.LatestOrigin.DistanceTo(track.Tma.Position);
        var ret = new RadarReturn
        {
            Db = Mathf.Clamp(signalExcessDb, 2f, 35f),
            Range = rangeM,
            CrossSection = echo.Settings?.CrossSection ?? 500f,
            Blocked = "",
        };
        TrackFiles.Report(side, echo, ret, track.Tma.Position, track.Tma.SemiMajorM, "TMA", track.LatestObserver as Ship, track.LatestObserver);
    }

    private static void PromoteToTrackFiles(int side, BearingTrack track, float signalExcessDb, string esmShortName)
    {
        var echo = RadarEcho.For(track.TargetOwner);
        if (echo == null || !echo.Alive) return;
        float rangeM = track.LatestOrigin.DistanceTo(track.FixPosition);
        var ret = new RadarReturn
        {
            Db = Mathf.Clamp(signalExcessDb, 2f, 35f),
            Range = rangeM,
            CrossSection = echo.Settings?.CrossSection ?? 500f,
            Blocked = "",
        };
        string tag = $"{(string.IsNullOrEmpty(esmShortName) ? "ESM" : esmShortName)} XFIX";
        TrackFiles.Report(side, echo, ret, track.FixPosition, track.SemiMajorM, tag, track.LatestObserver as Ship, track.LatestObserver);
    }

    /// <summary>Ages all bearing tracks, coasts/drops stale tracks, and degrades cross-fixes when Link 16 or cuts expire.</summary>
    public static void Tick(double dt)
    {
        ulong frame = Engine.GetProcessFrames();
        if (frame == _tickedFrame) return;
        _tickedFrame = frame;
        Now += dt;

        var rules = EsmRules.Load();
        foreach (var list in _bySide.Values)
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var t = list[i];
                double since = Now - t.LastCut;
                bool gone = t.TargetOwner == null || !GodotObject.IsInstanceValid(t.TargetOwner)
                    || !t.TargetOwner.IsInsideTree() || (t.TargetOwner is Ship sh && sh.Sunk);

                if (since > rules.DropAfter || (gone && since > rules.CoastAfter))
                {
                    list.RemoveAt(i);
                    Dropped?.Invoke(t);
                    continue;
                }

                if (since > rules.CoastAfter)
                {
                    t.State = BearingTrackState.Coasting;
                }
                else
                {
                    EvaluateCrossFix(rules, t);
                }
            }
        }
    }

    /// <summary>
    /// True when <paramref name="a"/> and <paramref name="b"/> on <paramref name="side"/> can exchange Link 16
    /// directly or via a 1-hop airborne relay (<see cref="Helicopter"/> or <see cref="Aircraft.Aircraft"/>).
    /// </summary>
    public static bool CanExchangeWithRelay(Node3D a, Node3D b, int side)
    {
        if (a == null || b == null || !GodotObject.IsInstanceValid(a) || !GodotObject.IsInstanceValid(b)) return false;
        // Sonobuoys relay over VHF to a friendly airborne Helicopter or Aircraft with Link 16 up
        if (a is Sonobuoy sa)
        {
            a = sa.FindVhfRelay();
            if (a == null) return false;
        }
        if (b is Sonobuoy sb)
        {
            b = sb.FindVhfRelay();
            if (b == null) return false;
        }
        if (a == b) return true;
        if (Link16.CanExchange(a, b)) return true;
        if (!Link16.IsUp(a) || !Link16.IsUp(b)) return false;

        var helos = Helicopter.All;
        for (int i = 0; i < helos.Count; i++)
        {
            var h = helos[i];
            if (!GodotObject.IsInstanceValid(h) || h.Side != side || !h.IsAirborne || !Link16.IsUp(h)) continue;
            if (Link16.CanExchange(a, h) && Link16.CanExchange(h, b)) return true;
        }

        var aircraft = Aircraft.Aircraft.All;
        for (int i = 0; i < aircraft.Count; i++)
        {
            var ac = aircraft[i];
            if (!GodotObject.IsInstanceValid(ac) || ac.Side != side || !Link16.IsUp(ac)) continue;
            if (Link16.CanExchange(a, ac) && Link16.CanExchange(ac, b)) return true;
        }
        return false;
    }

    private static void EvaluateCrossFix(EsmRules rules, BearingTrack track)
    {
        // Collect fresh cuts from valid live observers
        var fresh = new List<LobCut>();
        List<Node3D> staleKeys = null;
        foreach (var kv in track.Cuts)
        {
            var obs = kv.Key;
            var cut = kv.Value;
            bool validObs = obs != null && GodotObject.IsInstanceValid(obs) && obs.IsInsideTree()
                && (obs is not Ship sh || !sh.Sunk)
                && (obs is not Helicopter h || !h.Crashed)
                && (obs is not Sonobuoy sb || (sb.IsActive && sb.HasVhfRelay));
            if (!validObs || (Now - cut.Timestamp) > rules.CrossFixWindowSec)
            {
                if (!validObs || (Now - cut.Timestamp) > rules.DropAfter)
                    (staleKeys ??= new List<Node3D>()).Add(obs);
                continue;
            }
            fresh.Add(cut);
        }
        if (staleKeys != null)
            for (int i = 0; i < staleKeys.Count; i++) track.Cuts.Remove(staleKeys[i]);

        if (fresh.Count < 2)
        {
            track.HasFix = false;
            track.State = (Now - track.LastCut) > rules.CoastAfter ? BearingTrackState.Coasting : BearingTrackState.BearingOnly;
            return;
        }

        // Build the largest mutually Link-16-connected clique containing the freshest cut
        fresh.Sort((a, b) => b.Timestamp.CompareTo(a.Timestamp));
        var linked = new List<LobCut> { fresh[0] };
        for (int i = 1; i < fresh.Count; i++)
        {
            bool connectsAll = true;
            for (int j = 0; j < linked.Count; j++)
            {
                if (!CanExchangeWithRelay(fresh[i].Observer, linked[j].Observer, track.Side))
                {
                    connectsAll = false;
                    break;
                }
            }
            if (connectsAll) linked.Add(fresh[i]);
        }

        if (linked.Count < 2)
        {
            track.HasFix = false;
            track.State = BearingTrackState.BearingOnly;
            return;
        }

        var fix = SolveCrossFix(linked, rules.MinIntersectionAngleDeg);
        if (fix.Valid)
        {
            track.HasFix = true;
            track.FixPosition = fix.FixPosition;
            track.SemiMajorM = fix.SemiMajorM;
            track.SemiMinorM = fix.SemiMinorM;
            track.EllipseAngleDeg = fix.EllipseAngleDeg;
            track.MaxIntersectionAngleDeg = fix.MaxIntersectionAngleDeg;
            track.State = BearingTrackState.CrossFixed;
        }
        else
        {
            track.HasFix = false;
            track.MaxIntersectionAngleDeg = fix.MaxIntersectionAngleDeg;
            track.State = BearingTrackState.BearingOnly;
        }
    }

    /// <summary>
    /// Pure 2D weighted least-squares LOB triangulation and 1-sigma covariance error ellipse solver.
    /// Rejects near-parallel geometry with max intersection angle &lt; <paramref name="minIntersectionAngleDeg"/>.
    /// </summary>
    public static CrossFixResult SolveCrossFix(IReadOnlyList<LobCut> cuts, float minIntersectionAngleDeg = 12f)
    {
        if (cuts == null || cuts.Count < 2)
            return new CrossFixResult(false, Vector3.Zero, 0f, 0f, 0f, 0f, 0);

        int n = cuts.Count;
        Span<float> ux = stackalloc float[n];
        Span<float> uz = stackalloc float[n];
        Span<float> nx = stackalloc float[n];
        Span<float> nz = stackalloc float[n];
        Span<float> ox = stackalloc float[n];
        Span<float> oz = stackalloc float[n];
        Span<float> sigRad = stackalloc float[n];

        for (int i = 0; i < n; i++)
        {
            float rad = Mathf.DegToRad(cuts[i].BearingDeg);
            ux[i] = Mathf.Sin(rad);
            uz[i] = -Mathf.Cos(rad);
            nx[i] = Mathf.Cos(rad);
            nz[i] = Mathf.Sin(rad);
            ox[i] = cuts[i].Origin.X;
            oz[i] = cuts[i].Origin.Z;
            sigRad[i] = Mathf.DegToRad(Mathf.Max(cuts[i].BearingErrorDeg, 0.05f));
        }

        // Check maximum pairwise intersection angle
        float maxAngleDeg = 0f;
        for (int i = 0; i < n; i++)
        {
            for (int j = i + 1; j < n; j++)
            {
                float cross = Mathf.Abs(ux[i] * uz[j] - uz[i] * ux[j]);
                float angDeg = Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(cross, 0f, 1f)));
                if (angDeg > maxAngleDeg) maxAngleDeg = angDeg;
            }
        }
        if (maxAngleDeg < minIntersectionAngleDeg)
            return new CrossFixResult(false, Vector3.Zero, 0f, 0f, 0f, maxAngleDeg, n);

        // Pass 1: angular-variance-weighted initial fix
        if (!SolveNormalEquations(n, ox, oz, nx, nz, sigRad, useRange: false, 0f, 0f, out double px, out double pz, out _, out _, out _))
            return new CrossFixResult(false, Vector3.Zero, 0f, 0f, 0f, maxAngleDeg, n);

        // Pass 2: range-weighted refinement (exact transverse meters^-2 weights) + 1-sigma covariance
        if (!SolveNormalEquations(n, ox, oz, nx, nz, sigRad, useRange: true, px, pz, out px, out pz, out double cxx, out double cxz, out double czz))
            return new CrossFixResult(false, Vector3.Zero, 0f, 0f, 0f, maxAngleDeg, n);

        // Require fix to lie in front of at least 2 observer rays
        int forwardCount = 0;
        for (int i = 0; i < n; i++)
        {
            double dot = (px - ox[i]) * ux[i] + (pz - oz[i]) * uz[i];
            if (dot > 0.0) forwardCount++;
        }
        if (forwardCount < 2)
            return new CrossFixResult(false, Vector3.Zero, 0f, 0f, 0f, maxAngleDeg, n);

        // Eigen-decomposition of 2x2 symmetric covariance matrix [[cxx, cxz], [cxz, czz]]
        double tr = cxx + czz;
        double diff = cxx - czz;
        double disc = Math.Sqrt(Math.Max(diff * diff + 4.0 * cxz * cxz, 0.0));
        double lam1 = Math.Max(0.5 * (tr + disc), 1.0);
        double lam2 = Math.Max(0.5 * (tr - disc), 1.0);

        float semiMajor = (float)Math.Sqrt(lam1);
        float semiMinor = (float)Math.Sqrt(lam2);
        double eigRad = 0.5 * Math.Atan2(2.0 * cxz, cxx - czz);
        // Convert eigenvector (cos(eigRad), sin(eigRad)) in (X, Z) to compass degrees [0, 180)
        float angleDeg = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2((float)Math.Cos(eigRad), -(float)Math.Sin(eigRad))), 180f);

        return new CrossFixResult(
            true,
            new Vector3((float)px, 0f, (float)pz),
            semiMajor,
            semiMinor,
            angleDeg,
            maxAngleDeg,
            n);
    }

    private static bool SolveNormalEquations(
        int n,
        ReadOnlySpan<float> ox, ReadOnlySpan<float> oz,
        ReadOnlySpan<float> nx, ReadOnlySpan<float> nz,
        ReadOnlySpan<float> sigRad,
        bool useRange, double refX, double refZ,
        out double px, out double pz,
        out double cxx, out double cxz, out double czz)
    {
        double axx = 0, axz = 0, azz = 0, bx = 0, bz = 0;
        for (int i = 0; i < n; i++)
        {
            double sigma = sigRad[i];
            if (useRange)
            {
                double dx = refX - ox[i];
                double dz = refZ - oz[i];
                double r = Math.Max(Math.Sqrt(dx * dx + dz * dz), 100.0);
                sigma *= r;
            }
            double w = 1.0 / Math.Max(sigma * sigma, 1e-12);
            double d = nx[i] * ox[i] + nz[i] * oz[i];
            axx += w * nx[i] * nx[i];
            axz += w * nx[i] * nz[i];
            azz += w * nz[i] * nz[i];
            bx += w * d * nx[i];
            bz += w * d * nz[i];
        }

        double det = axx * azz - axz * axz;
        if (det <= 1e-18 || double.IsNaN(det) || double.IsInfinity(det))
        {
            px = pz = cxx = cxz = czz = 0;
            return false;
        }
        double invDet = 1.0 / det;
        cxx = azz * invDet;
        cxz = -axz * invDet;
        czz = axx * invDet;
        px = cxx * bx + cxz * bz;
        pz = cxz * bx + czz * bz;
        return !double.IsNaN(px) && !double.IsNaN(pz);
    }

    public static string Readout()
    {
        int total = _bySide.Values.Sum(l => l.Count);
        if (total == 0) return "Bearing tracks: none.";
        var sb = new StringBuilder();
        sb.Append($"Bearing tracks ({total}):\n");
        foreach (int side in _bySide.Keys.OrderBy(k => k))
        {
            var list = _bySide[side];
            if (list.Count == 0) continue;
            sb.Append($"  Side {side}:\n");
            foreach (var t in list)
            {
                string fixStr = t.HasFix ? $"XFIX ±{t.SemiMajorM:0}×{t.SemiMinorM:0} m ({t.MaxIntersectionAngleDeg:0}°)" : $"LOB {t.LatestBearingDeg:000}° ±{t.LatestBearingErrorDeg:0.0}°";
                sb.Append($"    {t.Name} {t.State,-11} {fixStr}  {t.EmitterClass} ({t.ProbablePlatform})  cuts={t.Cuts.Count}\n");
            }
        }
        return sb.ToString().TrimEnd();
    }
}
