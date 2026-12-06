using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Ais;
using NavalWargame.Ships.Vision;

namespace NavalWargame.Weapons.Doctrine;

/// <summary>Independent Positive Identification (PID) evidence flags accumulated on a contact.</summary>
[Flags]
public enum PidSource
{
    None = 0,

    // Hostile indicators
    EsmMilitaryEmitter = 1 << 0,
    VisualOrFlirHostile = 1 << 1,
    AcousticWarshipSignature = 1 << 2,
    AisMismatch = 1 << 3,
    HostileAct = 1 << 4,

    // Neutral indicators
    AisCivilian = 1 << 8,
    VisualOrFlirNeutral = 1 << 9,
    NavRadarOnly = 1 << 10,
}

/// <summary>Detailed PID classification tier (distinguishes Suspect from Unknown before 2-source Hostile confirmation).</summary>
public enum PidTier
{
    Unknown,
    Suspect,
    Hostile,
    Neutral,
}

/// <summary>Per-(side, target) Positive Identification evidence record.</summary>
public sealed class PidRecord
{
    public int Side;
    public Node3D Target;
    public PidSource Sources = PidSource.None;
    public string AisMmsi = "";
    public string AisVesselName = "";
    public AisVesselType? AisType;
    public bool ManualDispositionOverride;
    public TrackDisposition ManualDisposition = TrackDisposition.Unknown;
    public bool ForceAuthorized;
    public PidTier Tier = PidTier.Unknown;
    public TrackDisposition RecommendedDisposition = TrackDisposition.Unknown;

    public bool HasHostileAct => (Sources & PidSource.HostileAct) != 0;
    public bool HasAisCivilian => (Sources & PidSource.AisCivilian) != 0;
    public bool HasAisMismatch => (Sources & PidSource.AisMismatch) != 0;

    /// <summary>Count of independent hostile evidence sources currently held on this contact.</summary>
    public int HostileSourceCount
    {
        get
        {
            int c = 0;
            if ((Sources & PidSource.EsmMilitaryEmitter) != 0) c++;
            if ((Sources & PidSource.VisualOrFlirHostile) != 0) c++;
            if ((Sources & PidSource.AcousticWarshipSignature) != 0) c++;
            if ((Sources & PidSource.AisMismatch) != 0) c++;
            if ((Sources & PidSource.HostileAct) != 0) c++;
            return c;
        }
    }

    public bool HasNeutralEvidence =>
        (Sources & (PidSource.AisCivilian | PidSource.VisualOrFlirNeutral)) != 0;
}

/// <summary>
/// Tracks independent Positive Identification (PID) evidence per `(side, target)` and computes
/// recommended NTDS disposition while respecting explicit TAO manual overrides.
/// </summary>
public static class PidLedger
{
    private static readonly Dictionary<(int side, ulong id), PidRecord> _records = new();

    public static void Clear() => _records.Clear();

    public static PidRecord GetOrCreate(int side, Node3D target)
    {
        if (target == null || !GodotObject.IsInstanceValid(target)) return null;
        var key = (side, target.GetInstanceId());
        if (!_records.TryGetValue(key, out var rec))
        {
            rec = new PidRecord { Side = side, Target = target };
            _records[key] = rec;
        }
        return rec;
    }

    public static PidRecord Find(int side, Node3D target)
    {
        if (target == null || !GodotObject.IsInstanceValid(target)) return null;
        return _records.TryGetValue((side, target.GetInstanceId()), out var rec) ? rec : null;
    }

    public static PidRecord Find(RadarTrack track) =>
        track?.Echo?.Body != null ? Find(track.Side, track.Echo.Body) : null;

    public static void SetAisMetadata(int side, Node3D target, string mmsi, string vesselName, AisVesselType type)
    {
        var rec = GetOrCreate(side, target);
        if (rec == null) return;
        rec.AisMmsi = mmsi ?? "";
        rec.AisVesselName = vesselName ?? "";
        rec.AisType = type;
    }

    public static PidRecord AddEvidence(int side, Node3D target, PidSource src, RadarTrack track = null)
    {
        var rec = GetOrCreate(side, target);
        if (rec == null) return null;
        rec.Sources |= src;
        Recompute(rec, track);
        return rec;
    }

    public static void SetManualDisposition(int side, Node3D target, TrackDisposition disp, RadarTrack track = null)
    {
        var rec = GetOrCreate(side, target);
        if (rec == null) return;
        rec.ManualDispositionOverride = true;
        rec.ManualDisposition = disp;
        rec.RecommendedDisposition = disp;
        if (track != null) track.Disposition = disp;
    }

    public static void SetForceAuthorize(int side, Node3D target, bool authorized)
    {
        var rec = GetOrCreate(side, target);
        if (rec != null) rec.ForceAuthorized = authorized;
    }

    /// <summary>
    /// Synchronizes live ESM, visual/FLIR, and AIS speed-anomaly evidence onto the PID record for <paramref name="track"/>.
    /// </summary>
    public static PidRecord SyncFromSensors(int side, RadarTrack track)
    {
        if (track?.Echo?.Body == null || !GodotObject.IsInstanceValid(track.Echo.Body)) return null;
        var target = track.Echo.Body;
        var rec = GetOrCreate(side, target);
        var ais = AisSettings.Load();

        // 1. ESM emitter classification
        var bt = BearingTrackFiles.Find(side, target);
        if (bt != null)
        {
            if (bt.EmitterClass is EmitterClass.MilitarySearch or EmitterClass.FireControl or EmitterClass.Jammer)
            {
                rec.Sources |= PidSource.EsmMilitaryEmitter;
                if (bt.EmitterClass == EmitterClass.FireControl)
                    rec.Sources |= PidSource.HostileAct;
            }
            else if (bt.EmitterClass == EmitterClass.Navigation)
            {
                rec.Sources |= PidSource.NavRadarOnly;
            }
        }

        // 2. Visual / FLIR sighting
        if (track.VisuallySighted && target is Ship sh)
        {
            if (sh.Side == VisionRules.NeutralSide)
                rec.Sources |= PidSource.VisualOrFlirNeutral;
            else if (sh.Side != side)
                rec.Sources |= PidSource.VisualOrFlirHostile;
        }

        // 3. AIS spoofing mismatch checks (civilian AIS + speed > MaxCivilianSpeedKn OR military ESM)
        if (rec.HasAisCivilian)
        {
            float trueKn = target is Ship s ? s.Speed / 0.514444f : 0f;
            bool stableTrackVel = track.State == TrackState.Firm && track.Hits >= 8 && track.Velocity.LengthSquared() > 0.25f;
            float obsKn = stableTrackVel ? new Vector2(track.Velocity.X, track.Velocity.Z).Length() / 0.514444f : trueKn;
            if ((obsKn > ais.MaxCivilianSpeedKn && trueKn > ais.MaxCivilianSpeedKn * 0.85f)
                || trueKn > ais.MaxCivilianSpeedKn
                || (rec.Sources & PidSource.EsmMilitaryEmitter) != 0)
                rec.Sources |= PidSource.AisMismatch;
        }

        Recompute(rec, track);
        return rec;
    }

    private static void Recompute(PidRecord rec, RadarTrack track)
    {
        var rules = RoeRules.Load();
        int hostileCount = rec.HostileSourceCount;

        if (rec.HasHostileAct || hostileCount >= Math.Max(rules.TightMinHostileSources, 1))
        {
            rec.Tier = PidTier.Hostile;
            rec.RecommendedDisposition = TrackDisposition.Hostile;
        }
        else if (hostileCount > 0)
        {
            rec.Tier = PidTier.Suspect;
            rec.RecommendedDisposition = TrackDisposition.Unknown;
        }
        else if (rec.HasNeutralEvidence)
        {
            rec.Tier = PidTier.Neutral;
            rec.RecommendedDisposition = TrackDisposition.Neutral;
        }
        else
        {
            rec.Tier = PidTier.Unknown;
            rec.RecommendedDisposition = TrackDisposition.Unknown;
        }

        if (rec.ManualDispositionOverride)
        {
            rec.RecommendedDisposition = rec.ManualDisposition;
        }

        if (track != null && rules.AutoUpdateDisposition && !rec.ManualDispositionOverride)
        {
            track.Disposition = rec.RecommendedDisposition;
        }
    }
}

/// <summary>
/// Evaluates Rules of Engagement (ROE) fire-clearance for offensive weapons and returns human-readable CIC denial reasons.
/// </summary>
public static class RoeEvaluator
{
    private static readonly Dictionary<int, RoeState> _sideRoe = new();
    private static readonly Dictionary<ulong, RoeState> _unitRoe = new();

    public static void ClearOverrides()
    {
        _sideRoe.Clear();
        _unitRoe.Clear();
    }

    public static void SetSideRoe(int side, RoeState state) => _sideRoe[side] = state;

    public static void SetUnitRoe(Ship ship, RoeState? state)
    {
        if (ship == null || !GodotObject.IsInstanceValid(ship)) return;
        ulong id = ship.GetInstanceId();
        if (state.HasValue) _unitRoe[id] = state.Value;
        else _unitRoe.Remove(id);
    }

    public static RoeState GetRoe(Ship shooter)
    {
        if (shooter != null && GodotObject.IsInstanceValid(shooter) && _unitRoe.TryGetValue(shooter.GetInstanceId(), out var u))
            return u;
        int side = shooter != null && GodotObject.IsInstanceValid(shooter) ? shooter.Side : 0;
        return GetSideRoe(side);
    }

    public static RoeState GetSideRoe(int side) =>
        _sideRoe.TryGetValue(side, out var s) ? s : RoeRules.Load().DefaultForSide(side);

    /// <summary>
    /// Evaluates whether <paramref name="shooter"/> is cleared to fire on <paramref name="track"/> under current ROE &amp; PID.
    /// When <see cref="RoeRules.Enforced"/> is false, always returns true for backward compatibility.
    /// </summary>
    public static bool CanEngage(Ship shooter, RadarTrack track, out string reason, bool isSelfDefense = false)
    {
        var rules = RoeRules.Load();
        if (!rules.Enforced)
        {
            reason = "ROE NOT ENFORCED";
            return true;
        }
        if (shooter == null || !GodotObject.IsInstanceValid(shooter) || shooter.Sunk)
        {
            reason = "ROE BLOCKED: SHOOTER UNAVAILABLE";
            return false;
        }
        if (track == null)
        {
            reason = "ROE BLOCKED: NO TRACK";
            return false;
        }

        // Sync fresh ESM/Visual/AIS evidence before evaluating
        var rec = PidLedger.SyncFromSensors(shooter.Side, track);

        // Friendly protection (never fire on own side)
        if (track.Echo?.Ship != null && track.Echo.Ship.Side == shooter.Side)
        {
            reason = "ROE BLOCKED: FRIENDLY UNIT";
            return false;
        }
        if (track.Disposition == TrackDisposition.Friendly)
        {
            reason = "ROE BLOCKED: FRIENDLY TRACK";
            return false;
        }

        // Explicit TAO Force Authorize override clears engagement
        if (rec != null && rec.ForceAuthorized)
        {
            reason = "CLEARED: TAO FORCE AUTHORIZED";
            return true;
        }

        var roe = GetRoe(shooter);
        bool hostileAct = rec != null && rec.HasHostileAct;
        int hostileSources = rec?.HostileSourceCount ?? 0;
        TrackDisposition disp = rec != null && !rec.ManualDispositionOverride ? rec.RecommendedDisposition : track.Disposition;

        switch (roe)
        {
            case RoeState.WeaponsHold:
                if (isSelfDefense || hostileAct)
                {
                    reason = "CLEARED: SELF-DEFENSE (HOSTILE ACT)";
                    return true;
                }
                reason = "ROE HOLD: SELF-DEFENSE ONLY";
                return false;

            case RoeState.WeaponsTight:
                if (disp == TrackDisposition.Neutral)
                {
                    reason = "ROE BLOCKED: NEUTRAL VESSEL";
                    return false;
                }
                if (hostileAct)
                {
                    reason = "CLEARED: HOSTILE ACT";
                    return true;
                }
                if (disp == TrackDisposition.Hostile && hostileSources >= rules.TightMinHostileSources)
                {
                    reason = $"CLEARED: PID HOSTILE ({hostileSources}/{rules.TightMinHostileSources})";
                    return true;
                }
                reason = $"ROE TIGHT: NEED {rules.TightMinHostileSources} PID SOURCES ({hostileSources}/{rules.TightMinHostileSources})";
                return false;

            case RoeState.WeaponsFree:
                if (disp == TrackDisposition.Neutral)
                {
                    reason = "ROE BLOCKED: NEUTRAL VESSEL";
                    return false;
                }
                reason = "CLEARED: WEAPONS FREE";
                return true;

            default:
                reason = "ROE BLOCKED: UNKNOWN POSTURE";
                return false;
        }
    }
}
