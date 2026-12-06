using System;
using System.Collections.Generic;
using System.Text;
using Godot;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Tma;

namespace NavalWargame.Ai.Opfor;

/// <summary>Honest intelligence fidelity tier held by Red on a single Blue/unknown contact.</summary>
public enum IntelQuality
{
    Unknown = 0,
    LobCueOnly = 1,
    StaleFix = 2,
    LaunchDatum = 3,
    FirmTrack = 4,
}

/// <summary>Target class inferred solely from Red radar size/speed and passive ESM/sonar signatures.</summary>
public enum EstimatedClass
{
    Unknown = 0,
    Escort = 1,
    HighValueUnit = 2,
    Submarine = 3,
    AirRelay = 4,
    EaboSite = 5,
}

/// <summary>
/// Red-observed hostile missile launch datum (origin/bearing observed by Red sensors or boost-phase cues).
/// Never copied from ground-truth Blue launchers directly.
/// </summary>
public readonly record struct OpforLaunchDatum(
    int Id,
    Vector3 ObservedOrigin,
    float ObservedBearingDeg,
    float ErrorM,
    double TimestampSec,
    EstimatedClass EstimatedClass = EstimatedClass.EaboSite,
    ulong ContactKey = 0);

/// <summary>
/// One contact in Red's honest operational intelligence picture (<see cref="OpforPicture"/>).
/// Built strictly from Red `TrackFiles`, Red `BearingTrackFiles`, and Red observed launch datums.
/// </summary>
public sealed class OpforContact
{
    public ulong ContactKey;
    public string TrackLabel = "";
    public IntelQuality Quality = IntelQuality.Unknown;
    public EstimatedClass EstimatedClass = EstimatedClass.Unknown;
    public float EstimatedDefenseWeight;
    public bool IsFireable;
    public bool RequiresTightening => Quality is IntelQuality.LobCueOnly or IntelQuality.StaleFix or IntelQuality.LaunchDatum;

    // Honest kinematic & covariance estimates (never ground-truth Ship fields)
    public bool HasPosition;
    public Vector3 EstimatedPosition;
    public Vector3 EstimatedVelocity;
    public float EstimatedSpeedMps;
    public float PositionErrorM;
    public float RadarQuality01;
    public int Link16Tq;
    public TrackCategory Category;
    public TrackSize Size;
    public TrackDisposition Disposition = TrackDisposition.Unknown;

    // Passive LOB / emitter data
    public bool HasLob;
    public Vector3 LobOrigin;
    public float LobBearingDeg;
    public float LobErrorDeg;
    public LobSource LobSource;
    public EmitterClass EmitterClass;
    public string EmitterId = "";
    public string ProbablePlatform = "Unknown";
    public bool IsEmittingNow;

    // Post-strike exploitation cues (honest track speed drop or emitter silence after strike)
    public double FirstSeenSec;
    public double LastUpdatedSec;
    public float PeakObservedSpeedMps;
    public bool HadMilitaryEmitter;
    public bool StrikeCommitted;
    public double? StrikeTimeSec;
    public float PreStrikeSpeedMps;
    public bool PreStrikeHadEmitter;
    public bool ObservedSpeedDrop;
    public bool ObservedEmitterSilentAfterStrike;
    public bool IsDegraded => ObservedSpeedDrop || ObservedEmitterSilentAfterStrike;

    // References to Red's own sensor tracks
    public RadarTrack RadarTrack;
    public BearingTrack BearingTrack;
    public OpforLaunchDatum? LaunchDatum;
}

/// <summary>
/// Red's Fog-of-War isolated intelligence picture (`OpforPicture`).
/// Strictly reads ONLY Red-side (`RedSide`) tracks in <see cref="TrackFiles"/>,
/// <see cref="BearingTrackFiles"/>, and Red-observed <see cref="OpforLaunchDatum"/> entries.
/// Never accesses opposing-side <see cref="Ships.Ship"/> positions, speeds, hull states, or ammo.
/// </summary>
public sealed class OpforPicture
{
    private const ulong SyntheticRadarTag = 0x1000_0000_0000_0000UL;
    private const ulong SyntheticBearingTag = 0x2000_0000_0000_0000UL;
    private const ulong SyntheticLaunchTag = 0x3000_0000_0000_0000UL;

    private readonly List<OpforContact> _contacts = new();
    private readonly Dictionary<ulong, OpforContact> _byKey = new();
    private readonly List<OpforLaunchDatum> _reportedDatums = new();
    private int _nextDatumId = 1;

    public IReadOnlyList<OpforContact> Contacts => _contacts;
    public double LastUpdateSec { get; private set; }
    public int ObservedEscortCount { get; private set; }
    public int ObservedMilitaryEmitterCount { get; private set; }
    public float MaxEstimatedDefenseWeight { get; private set; }

    public void Clear()
    {
        _contacts.Clear();
        _byKey.Clear();
        _reportedDatums.Clear();
        _nextDatumId = 1;
        LastUpdateSec = 0.0;
        ObservedEscortCount = 0;
        ObservedMilitaryEmitterCount = 0;
        MaxEstimatedDefenseWeight = 0f;
    }

    public OpforContact Find(ulong contactKey) =>
        _byKey.TryGetValue(contactKey, out var c) ? c : null;

    /// <summary>Records an observed opposing missile launch datum into Red's picture.</summary>
    public OpforLaunchDatum ReportLaunchDatum(
        Vector3 observedOrigin,
        float observedBearingDeg,
        double timestampSec,
        float errorM = 450f,
        EstimatedClass estimatedClass = EstimatedClass.EaboSite,
        ulong contactKey = 0)
    {
        int id = _nextDatumId++;
        var datum = new OpforLaunchDatum(
            id,
            observedOrigin with { Y = 0f },
            Mathf.PosMod(observedBearingDeg, 360f),
            Mathf.Max(errorM, 25f),
            timestampSec,
            estimatedClass,
            contactKey);
        _reportedDatums.Add(datum);
        return datum;
    }

    /// <summary>
    /// Marks a Red strike as having been committed/arrived against <paramref name="contactKey"/>
    /// so subsequent updates can detect honest post-strike speed drops or emitter silence.
    /// </summary>
    public bool MarkStrikeCommitted(ulong contactKey, double strikeTimeSec)
    {
        if (!_byKey.TryGetValue(contactKey, out var c)) return false;
        c.StrikeCommitted = true;
        c.StrikeTimeSec ??= strikeTimeSec;
        c.PreStrikeSpeedMps = Mathf.Max(c.PreStrikeSpeedMps, Mathf.Max(c.EstimatedSpeedMps, c.PeakObservedSpeedMps));
        c.PreStrikeHadEmitter = c.PreStrikeHadEmitter || c.HadMilitaryEmitter || c.IsEmittingNow;
        return true;
    }

    /// <summary>Live scene update reading strictly from Red's TrackFiles, BearingTrackFiles, and reported launch datums.</summary>
    public void Update(double nowSec, OpforRules rules = null)
    {
        rules ??= OpforRules.Load();
        UpdateInternal(
            nowSec,
            TrackFiles.Now,
            TrackFiles.Of(rules.RedSide),
            BearingTrackFiles.Of(rules.RedSide),
            _reportedDatums,
            rules);
    }

    /// <summary>
    /// Pure C# update accepting explicit Red-side track/bearing collections and launch datums
    /// without touching any live Godot scene state.
    /// </summary>
    public void Update(
        double nowSec,
        IReadOnlyList<RadarTrack> radarTracks,
        IReadOnlyList<BearingTrack> bearingTracks,
        IReadOnlyList<OpforLaunchDatum> launchDatums = null,
        OpforRules rules = null)
    {
        rules ??= OpforRules.Load();
        UpdateInternal(
            nowSec,
            nowSec,
            radarTracks ?? Array.Empty<RadarTrack>(),
            bearingTracks ?? Array.Empty<BearingTrack>(),
            launchDatums ?? _reportedDatums,
            rules);
    }

    private void UpdateInternal(
        double nowSec,
        double radarClockSec,
        IReadOnlyList<RadarTrack> radarTracks,
        IReadOnlyList<BearingTrack> bearingTracks,
        IReadOnlyList<OpforLaunchDatum> launchDatums,
        OpforRules rules)
    {
        LastUpdateSec = nowSec;
        PruneExpiredDatums(nowSec, rules.LaunchDatumMaxAgeSec);

        // Index Red's current sensor records by opaque correlation key
        var radarByKey = new Dictionary<ulong, RadarTrack>();
        var ignoredKeys = new HashSet<ulong>();
        if (radarTracks != null)
        {
            for (int i = 0; i < radarTracks.Count; i++)
            {
                var rt = radarTracks[i];
                if (rt == null) continue;
                if (rt.Disposition is TrackDisposition.Neutral or TrackDisposition.Friendly)
                {
                    ignoredKeys.Add(KeyForRadar(rt));
                    continue;
                }
                if (IsIgnoredRadarTrack(rt, rules)) continue;
                ulong key = KeyForRadar(rt);
                if (!radarByKey.TryGetValue(key, out var prev) || rt.Quality > prev.Quality)
                    radarByKey[key] = rt;
            }
        }

        var bearingByKey = new Dictionary<ulong, BearingTrack>();
        if (bearingTracks != null)
        {
            for (int i = 0; i < bearingTracks.Count; i++)
            {
                var bt = bearingTracks[i];
                if (bt == null) continue;
                ulong key = KeyForBearing(bt);
                if (ignoredKeys.Contains(key) || IsIgnoredBearingTrack(bt)) continue;
                if (!bearingByKey.TryGetValue(key, out var prev) || bt.LastCut > prev.LastCut)
                    bearingByKey[key] = bt;
            }
        }

        var datumByKey = new Dictionary<ulong, OpforLaunchDatum>();
        if (launchDatums != null)
        {
            for (int i = 0; i < launchDatums.Count; i++)
            {
                var ld = launchDatums[i];
                if ((nowSec - ld.TimestampSec) > rules.LaunchDatumMaxAgeSec) continue;
                ulong key = KeyForLaunchDatum(ld);
                if (!datumByKey.TryGetValue(key, out var prev) || ld.TimestampSec > prev.TimestampSec)
                    datumByKey[key] = ld;
            }
        }

        // Gather all active keys
        var activeKeys = new HashSet<ulong>(radarByKey.Keys);
        foreach (ulong k in bearingByKey.Keys) activeKeys.Add(k);
        foreach (ulong k in datumByKey.Keys) activeKeys.Add(k);

        // Drop contacts that no longer have any active Red track/bearing/datum
        var toRemove = new List<ulong>();
        foreach (ulong k in _byKey.Keys)
            if (!activeKeys.Contains(k)) toRemove.Add(k);
        for (int i = 0; i < toRemove.Count; i++)
            _byKey.Remove(toRemove[i]);

        _contacts.Clear();
        ObservedEscortCount = 0;
        ObservedMilitaryEmitterCount = 0;

        foreach (ulong key in activeKeys)
        {
            radarByKey.TryGetValue(key, out var rt);
            bearingByKey.TryGetValue(key, out var bt);
            bool hasLd = datumByKey.TryGetValue(key, out var ld);

            if (!_byKey.TryGetValue(key, out var c))
            {
                c = new OpforContact
                {
                    ContactKey = key,
                    FirstSeenSec = nowSec,
                };
                _byKey[key] = c;
            }

            UpdateContact(c, nowSec, radarClockSec, rt, bt, hasLd ? ld : null, rules);
            _contacts.Add(c);

            if (c.EstimatedClass == EstimatedClass.Escort)
                ObservedEscortCount++;
            if (c.EmitterClass is EmitterClass.MilitarySearch or EmitterClass.FireControl or EmitterClass.Jammer)
                ObservedMilitaryEmitterCount++;
        }

        // Second pass: compute EstimatedDefenseWeight using observed escort umbrella & military search emitters
        ComputeDefenseWeights(rules);

        // Sort deterministically: FirmTrack first, then higher defense/class priority, then track label
        _contacts.Sort((a, b) =>
        {
            int qCmp = b.Quality.CompareTo(a.Quality);
            if (qCmp != 0) return qCmp;
            int fireCmp = b.IsFireable.CompareTo(a.IsFireable);
            if (fireCmp != 0) return fireCmp;
            return string.CompareOrdinal(a.TrackLabel, b.TrackLabel);
        });
    }

    private void PruneExpiredDatums(double nowSec, float maxAgeSec)
    {
        for (int i = _reportedDatums.Count - 1; i >= 0; i--)
        {
            if ((nowSec - _reportedDatums[i].TimestampSec) > maxAgeSec)
                _reportedDatums.RemoveAt(i);
        }
    }

    private static void UpdateContact(
        OpforContact c,
        double nowSec,
        double radarClockSec,
        RadarTrack rt,
        BearingTrack bt,
        OpforLaunchDatum? ld,
        OpforRules rules)
    {
        c.RadarTrack = rt;
        c.BearingTrack = bt;
        c.LaunchDatum = ld;
        c.LastUpdatedSec = nowSec;
        c.TrackLabel = BuildLabel(rt, bt, ld);

        bool sat = IsSatelliteTrack(rt);
        bool radarFirm = rt != null && !sat
            && rt.State == TrackState.Firm
            && rt.Quality >= rules.FirmMinTrackQuality
            && rt.Error <= rules.StrikeMaxErrorM
            && rt.TrackQuality >= rules.FirmMinTq;

        bool esmCrossFirm = bt != null
            && bt.State == BearingTrackState.CrossFixed
            && bt.HasFix
            && bt.SemiMajorM <= rules.StrikeMaxErrorM;
        bool tmaFirm = bt != null
            && bt.HasTmaSolution
            && bt.Tma.State == TmaState.FireControlSolution
            && bt.Tma.SemiMajorM <= rules.StrikeMaxErrorM;
        bool btFirm = esmCrossFirm || tmaFirm;
        bool btStaleFix = bt != null && !btFirm && (bt.HasFix || bt.HasTmaSolution);

        if (radarFirm || btFirm)
            c.Quality = IntelQuality.FirmTrack;
        else if (rt != null || btStaleFix)
            c.Quality = IntelQuality.StaleFix;
        else if (ld.HasValue)
            c.Quality = IntelQuality.LaunchDatum;
        else if (bt != null)
            c.Quality = IntelQuality.LobCueOnly;
        else
            c.Quality = IntelQuality.Unknown;

        // Track metadata & kinematics (strictly from track estimates)
        if (rt != null)
        {
            float extrapSec = Mathf.Clamp((float)(radarClockSec - rt.LastUpdate), 0f, 120f);
            c.HasPosition = true;
            c.EstimatedPosition = (rt.Position + rt.Velocity * extrapSec + rt.TqOffset) with { Y = 0f };
            c.EstimatedVelocity = rt.Velocity with { Y = 0f };
            c.EstimatedSpeedMps = new Vector2(rt.Velocity.X, rt.Velocity.Z).Length();
            c.PositionErrorM = rt.Error;
            c.RadarQuality01 = rt.Quality;
            c.Link16Tq = rt.TrackQuality;
            c.Category = rt.Category;
            c.Size = rt.Size;
            c.Disposition = rt.Disposition;
        }
        else if (bt != null && bt.HasFix)
        {
            c.HasPosition = true;
            c.EstimatedPosition = bt.FixPosition with { Y = 0f };
            c.EstimatedVelocity = Vector3.Zero;
            c.EstimatedSpeedMps = 0f;
            c.PositionErrorM = bt.SemiMajorM;
            c.RadarQuality01 = 0f;
            c.Link16Tq = 0;
            c.Category = TrackCategory.Unknown;
            c.Size = TrackSize.Unknown;
            c.Disposition = TrackDisposition.Unknown;
        }
        else if (bt != null && bt.HasTmaSolution)
        {
            c.HasPosition = true;
            c.EstimatedPosition = bt.Tma.Position with { Y = 0f };
            c.EstimatedVelocity = bt.Tma.Velocity with { Y = 0f };
            c.EstimatedSpeedMps = new Vector2(bt.Tma.Velocity.X, bt.Tma.Velocity.Z).Length();
            c.PositionErrorM = bt.Tma.SemiMajorM;
            c.RadarQuality01 = bt.Tma.SolutionQuality01;
            c.Link16Tq = 0;
            c.Category = TrackCategory.Unknown;
            c.Size = TrackSize.Unknown;
            c.Disposition = TrackDisposition.Unknown;
        }
        else if (ld.HasValue)
        {
            c.HasPosition = true;
            c.EstimatedPosition = ld.Value.ObservedOrigin with { Y = 0f };
            c.EstimatedVelocity = Vector3.Zero;
            c.EstimatedSpeedMps = 0f;
            c.PositionErrorM = ld.Value.ErrorM;
            c.RadarQuality01 = 0f;
            c.Link16Tq = 0;
            c.Category = TrackCategory.Unknown;
            c.Size = TrackSize.Unknown;
            c.Disposition = TrackDisposition.Unknown;
        }
        else
        {
            c.HasPosition = false;
            c.EstimatedPosition = Vector3.Zero;
            c.EstimatedVelocity = Vector3.Zero;
            c.EstimatedSpeedMps = 0f;
            c.PositionErrorM = float.PositiveInfinity;
            c.RadarQuality01 = 0f;
            c.Link16Tq = 0;
            c.Category = TrackCategory.Unknown;
            c.Size = TrackSize.Unknown;
            c.Disposition = TrackDisposition.Unknown;
        }

        // Passive LOB & emitter summary
        if (bt != null)
        {
            c.HasLob = true;
            c.LobOrigin = bt.LatestOrigin;
            c.LobBearingDeg = bt.LatestBearingDeg;
            c.LobErrorDeg = bt.LatestBearingErrorDeg;
            c.LobSource = bt.LatestSource;
            c.EmitterClass = bt.EmitterClass;
            c.EmitterId = bt.EmitterId ?? "";
            c.ProbablePlatform = string.IsNullOrEmpty(bt.ProbablePlatform) ? "Unknown" : bt.ProbablePlatform;
            c.IsEmittingNow = bt.LatestSource == LobSource.Esm && bt.State != BearingTrackState.Coasting;
            if (bt.EmitterClass is EmitterClass.MilitarySearch or EmitterClass.FireControl or EmitterClass.Jammer)
                c.HadMilitaryEmitter = true;
        }
        else if (ld.HasValue)
        {
            c.HasLob = true;
            c.LobOrigin = ld.Value.ObservedOrigin;
            c.LobBearingDeg = ld.Value.ObservedBearingDeg;
            c.LobErrorDeg = 5f;
            c.LobSource = LobSource.Esm;
            c.EmitterClass = EmitterClass.Unknown;
            c.EmitterId = "";
            c.ProbablePlatform = "Launch Datum";
            c.IsEmittingNow = false;
        }
        else
        {
            c.HasLob = false;
            c.IsEmittingNow = false;
            c.EmitterClass = EmitterClass.Unknown;
            c.EmitterId = "";
            c.ProbablePlatform = "Unknown";
        }

        c.EstimatedClass = InferEstimatedClass(rt, bt, ld);
        c.IsFireable = c.Quality == IntelQuality.FirmTrack
            && c.HasPosition
            && c.EstimatedClass != EstimatedClass.AirRelay
            && c.EstimatedClass != EstimatedClass.Submarine
            && c.Category != TrackCategory.Air
            && c.Disposition != TrackDisposition.Neutral
            && c.Disposition != TrackDisposition.Friendly;

        // Track historical peak speed and post-strike degradation cues
        if (c.HasPosition && c.EstimatedSpeedMps > c.PeakObservedSpeedMps)
            c.PeakObservedSpeedMps = c.EstimatedSpeedMps;

        if (c.StrikeCommitted)
        {
            if (c.PreStrikeSpeedMps >= rules.MinBaselineSpeedMps && c.HasPosition && rt != null && rt.State != TrackState.Coasting)
            {
                float dropThresh = c.PreStrikeSpeedMps * (1f - Mathf.Clamp(rules.ExploitationSpeedDropFraction, 0.05f, 0.95f));
                c.ObservedSpeedDrop = c.EstimatedSpeedMps <= dropThresh;
            }

            c.ObservedEmitterSilentAfterStrike = c.PreStrikeHadEmitter && !c.IsEmittingNow && (rt != null || bt != null);
        }
        else
        {
            c.ObservedSpeedDrop = false;
            c.ObservedEmitterSilentAfterStrike = false;
        }
    }

    private void ComputeDefenseWeights(OpforRules rules)
    {
        float supportRadiusM = Mathf.Max(rules.EscortSupportRadiusKm, 1f) * 1000f;
        float maxW = 0f;

        for (int i = 0; i < _contacts.Count; i++)
        {
            var c = _contacts[i];
            float selfWeight = c.EstimatedClass switch
            {
                EstimatedClass.Escort => rules.EscortDefenseWeight,
                EstimatedClass.HighValueUnit => rules.HvuSelfDefenseWeight,
                _ => rules.BaseOtherDefenseWeight,
            };

            bool hasMilEmitter = c.EmitterClass is EmitterClass.MilitarySearch or EmitterClass.FireControl or EmitterClass.Jammer;
            if (hasMilEmitter && c.EstimatedClass != EstimatedClass.AirRelay)
                selfWeight += rules.MilitaryEmitterDefenseBonus;

            float escortSupport = 0f;
            if (c.HasPosition && c.EstimatedClass is EstimatedClass.HighValueUnit or EstimatedClass.Escort or EstimatedClass.EaboSite or EstimatedClass.Unknown)
            {
                for (int j = 0; j < _contacts.Count; j++)
                {
                    if (i == j) continue;
                    var other = _contacts[j];
                    if (!other.HasPosition) continue;
                    if (other.EstimatedClass is EstimatedClass.AirRelay or EstimatedClass.Submarine or EstimatedClass.EaboSite) continue;
                    bool isAawProvider = other.EstimatedClass == EstimatedClass.Escort
                        || other.EmitterClass is EmitterClass.MilitarySearch or EmitterClass.FireControl;
                    if (!isAawProvider) continue;

                    float distM = new Vector2(
                        other.EstimatedPosition.X - c.EstimatedPosition.X,
                        other.EstimatedPosition.Z - c.EstimatedPosition.Z).Length();
                    if (distM <= supportRadiusM)
                        escortSupport += rules.EscortDefenseWeight * Mathf.Clamp(rules.NearbyEscortSupportShare, 0f, 1f);
                }
            }

            c.EstimatedDefenseWeight = Mathf.Max(0.5f, selfWeight + escortSupport);
            if (c.EstimatedDefenseWeight > maxW)
                maxW = c.EstimatedDefenseWeight;
        }

        MaxEstimatedDefenseWeight = maxW;
    }

    /// <summary>Infers target class solely from track size/speed/tag and passive ESM/sonar signatures.</summary>
    public static EstimatedClass InferEstimatedClass(RadarTrack rt, BearingTrack bt, OpforLaunchDatum? ld)
    {
        string eid = bt?.EmitterId ?? "";
        string plat = bt?.ProbablePlatform ?? "";

        bool esmAir = eid.Contains("APS-153", StringComparison.OrdinalIgnoreCase)
            || eid.Contains("APY-10", StringComparison.OrdinalIgnoreCase)
            || eid.Contains("E-2", StringComparison.OrdinalIgnoreCase)
            || eid.Contains("P-8", StringComparison.OrdinalIgnoreCase)
            || eid.Contains("MH-60", StringComparison.OrdinalIgnoreCase)
            || plat.Contains("Helicopter", StringComparison.OrdinalIgnoreCase)
            || plat.Contains("Maritime Patrol", StringComparison.OrdinalIgnoreCase)
            || plat.Contains("AWACS", StringComparison.OrdinalIgnoreCase)
            || (plat.Contains("Aircraft", StringComparison.OrdinalIgnoreCase) && !plat.Contains("Warship", StringComparison.OrdinalIgnoreCase));

        bool esmSite = eid.Contains("OTH", StringComparison.OrdinalIgnoreCase)
            || eid.Contains("G/ATOR", StringComparison.OrdinalIgnoreCase)
            || eid.Contains("Coastal", StringComparison.OrdinalIgnoreCase)
            || plat.Contains("EABO", StringComparison.OrdinalIgnoreCase)
            || plat.Contains("Site", StringComparison.OrdinalIgnoreCase);

        bool esmHvu = plat.Contains("Carrier", StringComparison.OrdinalIgnoreCase)
            || plat.Contains("HVU", StringComparison.OrdinalIgnoreCase)
            || plat.Contains("CLF", StringComparison.OrdinalIgnoreCase)
            || plat.Contains("Oiler", StringComparison.OrdinalIgnoreCase)
            || plat.Contains("Amphib", StringComparison.OrdinalIgnoreCase);

        bool esmMilSurface = bt != null && bt.EmitterClass is EmitterClass.MilitarySearch or EmitterClass.FireControl or EmitterClass.Jammer;
        bool isSonarTag = rt != null && IsSonarOnlyTag(rt.LastRadar);

        if (rt != null)
        {
            if (rt.Category == TrackCategory.Air || esmAir) return EstimatedClass.AirRelay;
            if (esmSite) return EstimatedClass.EaboSite;
            if (rt.Category == TrackCategory.Surface)
            {
                if (rt.Size == TrackSize.Large || esmHvu) return EstimatedClass.HighValueUnit;
                if (isSonarTag && !esmMilSurface) return EstimatedClass.Submarine;
                if (rt.Size == TrackSize.Medium || esmMilSurface) return EstimatedClass.Escort;
                return EstimatedClass.Unknown;
            }
            if (isSonarTag && !esmMilSurface) return EstimatedClass.Submarine;
            if (esmHvu) return EstimatedClass.HighValueUnit;
            if (esmMilSurface) return EstimatedClass.Escort;
            if (ld.HasValue) return ld.Value.EstimatedClass;
            return EstimatedClass.Unknown;
        }

        if (bt != null)
        {
            if (esmAir) return EstimatedClass.AirRelay;
            if (esmSite) return EstimatedClass.EaboSite;
            if (esmHvu) return EstimatedClass.HighValueUnit;
            if (bt.LatestSource is LobSource.PassiveSonar or LobSource.Sonobuoy && bt.EmitterClass == EmitterClass.Unknown)
                return EstimatedClass.Submarine;
            if (esmMilSurface) return EstimatedClass.Escort;
            return EstimatedClass.Unknown;
        }

        if (ld.HasValue)
            return ld.Value.EstimatedClass != EstimatedClass.Unknown ? ld.Value.EstimatedClass : EstimatedClass.EaboSite;

        return EstimatedClass.Unknown;
    }

    public static bool IsSatelliteTrack(RadarTrack rt) =>
        rt != null && IsSatelliteTag(rt.LastRadar);

    private static bool IsSatelliteTag(string lastRadar)
    {
        if (string.IsNullOrEmpty(lastRadar)) return false;
        return lastRadar.Contains("(SAR)", StringComparison.OrdinalIgnoreCase)
            || lastRadar.Contains("(EO)", StringComparison.OrdinalIgnoreCase)
            || lastRadar.Contains("ELINT", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSonarOnlyTag(string lastRadar)
    {
        if (string.IsNullOrEmpty(lastRadar)) return false;
        if (lastRadar.Contains("XFIX", StringComparison.OrdinalIgnoreCase)
            || lastRadar.Contains("Radar", StringComparison.OrdinalIgnoreCase)
            || lastRadar.Contains("Giraffe", StringComparison.OrdinalIgnoreCase)
            || IsSatelliteTag(lastRadar))
            return false;
        return lastRadar.EndsWith(" ACT", StringComparison.Ordinal)
            || lastRadar.EndsWith(" PAS", StringComparison.Ordinal)
            || lastRadar.EndsWith(" INT", StringComparison.Ordinal)
            || string.Equals(lastRadar, "TMA", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsIgnoredRadarTrack(RadarTrack rt, OpforRules rules)
    {
        if (rt.Disposition is TrackDisposition.Neutral or TrackDisposition.Friendly) return true;
        if (rt.Category == TrackCategory.Air)
        {
            float speed = new Vector2(rt.Velocity.X, rt.Velocity.Z).Length();
            if (speed >= rules.MissileMinSpeedMps) return true;
        }
        return false;
    }

    private static bool IsIgnoredBearingTrack(BearingTrack bt)
    {
        string eid = bt.EmitterId ?? "";
        string plat = bt.ProbablePlatform ?? "";
        if (eid.Contains("mald", StringComparison.OrdinalIgnoreCase)
            || eid.Contains("nulka", StringComparison.OrdinalIgnoreCase)
            || eid.Contains("harpoon", StringComparison.OrdinalIgnoreCase)
            || eid.Contains("sm-6", StringComparison.OrdinalIgnoreCase)
            || plat.Contains("Missile", StringComparison.OrdinalIgnoreCase))
            return true;
        return false;
    }

    private static ulong KeyForRadar(RadarTrack rt) =>
        rt.Echo?.Body != null && GodotObject.IsInstanceValid(rt.Echo.Body)
            ? rt.Echo.Body.GetInstanceId()
            : SyntheticRadarTag | (uint)Math.Max(rt.Number, 0);

    private static ulong KeyForBearing(BearingTrack bt) =>
        bt.TargetOwner != null && GodotObject.IsInstanceValid(bt.TargetOwner)
            ? bt.TargetOwner.GetInstanceId()
            : SyntheticBearingTag | (uint)Math.Max(bt.Number, 0);

    private static ulong KeyForLaunchDatum(in OpforLaunchDatum ld) =>
        ld.ContactKey != 0
            ? ld.ContactKey
            : SyntheticLaunchTag | (uint)Math.Max(ld.Id, 0);

    private static string BuildLabel(RadarTrack rt, BearingTrack bt, OpforLaunchDatum? ld)
    {
        if (rt != null && bt != null) return $"{rt.Name}/{bt.Name}";
        if (rt != null) return rt.Name;
        if (bt != null) return bt.Name;
        if (ld.HasValue) return $"LD-{ld.Value.Id:000}";
        return "OPF-000";
    }

    public string Readout()
    {
        if (_contacts.Count == 0)
            return "OpforPicture: 0 contacts (no Blue emitters, radar tracks, or datums held).";

        var sb = new StringBuilder();
        sb.Append($"OpforPicture ({_contacts.Count} contacts · escorts {ObservedEscortCount}, mil emitters {ObservedMilitaryEmitterCount}, max defW {MaxEstimatedDefenseWeight:0.#}):\n");
        for (int i = 0; i < _contacts.Count; i++)
        {
            var c = _contacts[i];
            string kin = c.HasPosition
                ? $"pos=({c.EstimatedPosition.X / 1000f:0.#},{c.EstimatedPosition.Z / 1000f:0.#}) km ±{c.PositionErrorM:0} m {c.EstimatedSpeedMps * 1.94384f:0} kn"
                : $"LOB {c.LobBearingDeg:000}° ±{c.LobErrorDeg:0.0}° ({c.EmitterClass})";
            string flags = c.IsDegraded ? " [DEGRADED]" : c.IsFireable ? " [FIREABLE]" : "";
            sb.Append($"  {c.TrackLabel,-11} {c.Quality,-11} {c.EstimatedClass,-14} defW={c.EstimatedDefenseWeight:0.#}  {kin}{flags}\n");
        }
        return sb.ToString().TrimEnd();
    }
}
