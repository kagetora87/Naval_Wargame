using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Weapons.Sm6;

namespace NavalWargame.Weapons.Doctrine;

/// <summary>
/// Composite Warfare Commander (CWC) doctrine state for one side:
///   - _B (CWC): Composite Warfare Commander flagship &amp; High Value Unit (HVU)
///   - _W (AMDC / Whiskey): Air &amp; Missile Defense Commander, AAW ROE/weapons posture,
///     Primary/Secondary Area Air Defense (AAD) ships with Winchester failover,
///     and VA / CIEA / SA defense zones
///   - _Z (SCC / Zulu): Sea Combat Commander primary/alternate (expanded in next phase)
/// </summary>
public sealed class WarfareCommanderState
{
    public const float NmToMeters = 1852f;

    private static readonly Dictionary<int, WarfareCommanderState> _bySide = new();

    public static WarfareCommanderState ForSide(int side)
    {
        if (!_bySide.TryGetValue(side, out var st))
        {
            st = new WarfareCommanderState(side);
            _bySide[side] = st;
        }
        return st;
    }

    public static void ClearAll() => _bySide.Clear();

    public int Side { get; }

    // ── _B (CWC — Composite Warfare Commander) ──
    public Ship Flagship { get; set; }
    public Ship Hvu { get; set; }

    // ── _W (Whiskey — Air & Missile Defense Commander / AMDC) ──
    public Ship AmdcPrimary { get; set; }
    public Ship AmdcAlternate { get; set; }

    /// <summary>Primary Area Air Defense ship: fires exclusively on qualifying AAW tracks until Winchester or lost.</summary>
    public Ship AadPrimary { get; set; }
    /// <summary>Secondary Area Air Defense ship: automatically takes over when AadPrimary is Winchester or lost.</summary>
    public Ship AadSecondary { get; set; }

    /// <summary>AAW weapons release posture (Hold / Tight / Free).</summary>
    public RoeState AawWeaponsPolicy { get; set; } = RoeState.WeaponsTight;

    /// <summary>Which air track classifications the task group may auto-engage under Weapons Tight.</summary>
    public bool AutoEngageHostile { get; set; } = true;
    public bool AutoEngageSuspect { get; set; } = false;
    public bool AutoEngageUnknown { get; set; } = false;
    public bool AutoEngageNeutral { get; set; } = false;

    // ── Defense Zones (nautical miles around HVU / defense anchor) ──
    /// <summary>Vital Area (VA): innermost self-defense ring (NM).</summary>
    public float VitalAreaNm { get; set; } = 12f;
    /// <summary>Critical Intelligence / Engagement Area (CIEA): area AAW engagement ring (NM).</summary>
    public float CieaNm { get; set; } = 45f;
    /// <summary>Surveillance Area (SA): outer early-warning ring (NM).</summary>
    public float SurveillanceAreaNm { get; set; } = 100f;
    /// <summary>Draw VA / CIEA / SA rings on the NTDS tactical overlay.</summary>
    public bool ShowDefenseZonesOnMap { get; set; } = true;

    // ── _Z (Zulu — Sea Combat Commander / SCC) ──
    public Ship SccPrimary { get; set; }
    public Ship SccAlternate { get; set; }

    // ── Winchester / Loss Alert State ──
    /// <summary>True when both designated Primary and Secondary AAD ships are Winchester or sunk and player action is needed.</summary>
    public bool AadExhaustedAlertActive { get; private set; }
    private bool _aadAlertAcknowledged;
    private bool _defaultsSeeded;

    public WarfareCommanderState(int side) => Side = side;

    public static bool IsAliveShip(Ship s) => s != null && GodotObject.IsInstanceValid(s) && !s.Sunk;

    public static Sm6VlsLauncher FindSm6Launcher(Ship s)
    {
        if (!IsAliveShip(s)) return null;
        foreach (var l in Sm6VlsLauncher.All)
            if (l != null && GodotObject.IsInstanceValid(l) && l.Ship == s)
                return l;
        return null;
    }

    public static int GetSm6ReadyCount(Ship s) => FindSm6Launcher(s)?.Ready ?? 0;

    /// <summary>Returns all living ships on this side.</summary>
    public List<Ship> GetFriendlyShips()
    {
        var list = new List<Ship>();
        foreach (var s in Ship.All)
            if (IsAliveShip(s) && s.Side == Side)
                list.Add(s);
        return list;
    }

    /// <summary>Returns all living AAW-capable ships (with an SM-6 VLS launcher) on this side, sorted by SM-6 ready count desc.</summary>
    public List<Ship> GetAawCapableShips()
    {
        return GetFriendlyShips()
            .Where(s => FindSm6Launcher(s) != null)
            .OrderByDescending(GetSm6ReadyCount)
            .ToList();
    }

    /// <summary>Seeds sensible default commanders and AAD ships once friendly ships exist in the scene.</summary>
    public void EnsureDefaults()
    {
        if (_defaultsSeeded) return;
        var ships = GetFriendlyShips();
        if (ships.Count == 0) return;

        var aawShips = GetAawCapableShips();
        if (!IsAliveShip(Flagship))
            Flagship = aawShips.Count > 0 ? aawShips[0] : ships[0];
        if (!IsAliveShip(Hvu))
            Hvu = Flagship;

        if (!IsAliveShip(AmdcPrimary) && aawShips.Count > 0)
            AmdcPrimary = aawShips[0];
        if (!IsAliveShip(AmdcAlternate) && aawShips.Count > 1)
            AmdcAlternate = aawShips[1];

        if (!IsAliveShip(AadPrimary) && aawShips.Count > 0)
            AadPrimary = aawShips[0];
        if (!IsAliveShip(AadSecondary) && aawShips.Count > 1)
            AadSecondary = aawShips[1];

        if (!IsAliveShip(SccPrimary))
            SccPrimary = ships.FirstOrDefault(s => s != AmdcPrimary) ?? ships[0];
        if (!IsAliveShip(SccAlternate) && ships.Count > 1)
            SccAlternate = ships.FirstOrDefault(s => s != SccPrimary) ?? ships[0];

        _defaultsSeeded = true;
    }

    /// <summary>Active AMDC commander ship (Primary, failing over to Alternate if Primary is lost).</summary>
    public Ship ResolveActiveAmdc()
    {
        EnsureDefaults();
        if (IsAliveShip(AmdcPrimary)) return AmdcPrimary;
        if (IsAliveShip(AmdcAlternate)) return AmdcAlternate;
        return null;
    }

    /// <summary>
    /// Resolves which ship currently holds Area Air Defense firing authority:
    ///   1) AadPrimary while alive and has SM-6 ready (> 0)
    ///   2) AadSecondary when AadPrimary is Winchester or sunk
    ///   3) null if both are Winchester or lost (raises AadExhaustedAlertActive)
    /// </summary>
    public Ship ResolveActiveAadShooter(out bool bothExhausted)
    {
        EnsureDefaults();
        bothExhausted = false;

        if (IsAliveShip(AadPrimary) && GetSm6ReadyCount(AadPrimary) > 0)
        {
            AadExhaustedAlertActive = false;
            _aadAlertAcknowledged = false;
            return AadPrimary;
        }

        if (IsAliveShip(AadSecondary) && GetSm6ReadyCount(AadSecondary) > 0)
        {
            AadExhaustedAlertActive = false;
            _aadAlertAcknowledged = false;
            return AadSecondary;
        }

        // Both Primary and Secondary are either Winchester, sunk, or unassigned
        bool hadAssignment = AadPrimary != null || AadSecondary != null || GetAawCapableShips().Count > 0;
        if (hadAssignment)
        {
            bothExhausted = true;
            if (!_aadAlertAcknowledged)
                AadExhaustedAlertActive = true;
        }
        return null;
    }

    public void SetAadPrimary(Ship s)
    {
        AadPrimary = s;
        if (AadSecondary == s) AadSecondary = null;
        AadExhaustedAlertActive = false;
        _aadAlertAcknowledged = false;
    }

    public void SetAadSecondary(Ship s)
    {
        AadSecondary = s;
        if (AadPrimary == s) AadPrimary = null;
        AadExhaustedAlertActive = false;
        _aadAlertAcknowledged = false;
    }

    public void AcknowledgeAadAlert()
    {
        AadExhaustedAlertActive = false;
        _aadAlertAcknowledged = true;
    }

    /// <summary>
    /// Automatically assigns the healthiest friendly AAW ship with the most SM-6 missiles ready
    /// as AadPrimary (and next best as AadSecondary).
    /// </summary>
    public string AutoAssignBestAadShips()
    {
        var ready = GetAawCapableShips().Where(s => GetSm6ReadyCount(s) > 0).ToList();
        AadExhaustedAlertActive = false;
        _aadAlertAcknowledged = false;

        if (ready.Count == 0)
        {
            AadPrimary = null;
            AadSecondary = null;
            _aadAlertAcknowledged = true;
            return "No friendly ships with SM-6 missiles remaining.";
        }

        AadPrimary = ready[0];
        AadSecondary = ready.Count > 1 ? ready[1] : null;
        string sec = AadSecondary != null ? $", Secondary: {AadSecondary.Name} ({GetSm6ReadyCount(AadSecondary)} SM-6)" : "";
        return $"AAD reassigned — Primary: {AadPrimary.Name} ({GetSm6ReadyCount(AadPrimary)} SM-6){sec}";
    }

    /// <summary>World XZ center point of the VA / CIEA / SA defense zones (HVU, falling back to Flagship/AMDC/centroid).</summary>
    public Vector3? GetDefenseAnchor()
    {
        EnsureDefaults();
        if (IsAliveShip(Hvu)) return Hvu.GlobalPosition with { Y = 0f };
        if (IsAliveShip(Flagship)) return Flagship.GlobalPosition with { Y = 0f };
        if (IsAliveShip(AmdcPrimary)) return AmdcPrimary.GlobalPosition with { Y = 0f };
        var ships = GetFriendlyShips();
        if (ships.Count == 0) return null;
        Vector3 sum = Vector3.Zero;
        foreach (var s in ships) sum += s.GlobalPosition with { Y = 0f };
        return sum / ships.Count;
    }

    /// <summary>Effective PID tier for an air track (Hostile / Suspect / Unknown / Neutral / Friendly).</summary>
    public (PidTier Tier, bool IsFriendly, bool HasHostileAct, bool ForceAuthorized) ClassifyAirTrack(RadarTrack t)
    {
        if (t == null) return (PidTier.Unknown, false, false, false);
        if (t.Disposition == TrackDisposition.Friendly)
            return (PidTier.Neutral, true, false, false);

        var pid = PidLedger.SyncFromSensors(Side, t);
        bool hostileAct = pid != null && pid.HasHostileAct;
        bool forceAuth = pid != null && pid.ForceAuthorized;

        if (t.Disposition == TrackDisposition.Hostile || hostileAct || forceAuth || (pid != null && pid.Tier == PidTier.Hostile))
            return (PidTier.Hostile, false, hostileAct, forceAuth);
        if (t.Disposition == TrackDisposition.Neutral || (pid != null && pid.Tier == PidTier.Neutral))
            return (PidTier.Neutral, false, false, false);
        if (pid != null && pid.Tier == PidTier.Suspect)
            return (PidTier.Suspect, false, false, false);
        return (PidTier.Unknown, false, false, false);
    }

    public static string TierLabel(PidTier tier, bool isFriendly) => isFriendly ? "FRIENDLY" : tier switch
    {
        PidTier.Hostile => "HOSTILE",
        PidTier.Suspect => "SUSPECT",
        PidTier.Neutral => "NEUTRAL",
        _ => "UNKNOWN",
    };

    public static int ThreatPriorityRank(PidTier tier, bool isFriendly) => isFriendly ? 4 : tier switch
    {
        PidTier.Hostile => 0,
        PidTier.Suspect => 1,
        PidTier.Unknown => 2,
        PidTier.Neutral => 3,
        _ => 2,
    };

    public bool IsTierAutoEngageEnabled(PidTier tier) => tier switch
    {
        PidTier.Hostile => AutoEngageHostile,
        PidTier.Suspect => AutoEngageSuspect,
        PidTier.Unknown => AutoEngageUnknown,
        PidTier.Neutral => AutoEngageNeutral,
        _ => false,
    };

    /// <summary>
    /// Evaluates whether <paramref name="shooter"/> is cleared to automatically fire SM-6 at air track <paramref name="t"/>
    /// under _W (AMDC) weapons policy, disposition toggles, VA/CIEA defense zones, and Primary/Secondary AAD exclusivity.
    /// </summary>
    public bool CanAutoEngageAirTrack(Ship shooter, RadarTrack t, Aircraft.Aircraft ac, out bool isVaSelfDefense)
    {
        isVaSelfDefense = false;
        if (!IsAliveShip(shooter) || t == null || ac == null || ac.IsDestroyed || ac.IsOnGround || ac.Side == Side)
            return false;

        var (tier, isFriendly, hostileAct, forceAuth) = ClassifyAirTrack(t);
        if (isFriendly) return false;

        Vector3 acFlat = ac.GlobalPosition with { Y = 0f };
        Vector3 anchor = GetDefenseAnchor() ?? (shooter.GlobalPosition with { Y = 0f });
        float distAnchorNm = acFlat.DistanceTo(anchor) / NmToMeters;
        float distShooterNm = acFlat.DistanceTo(shooter.GlobalPosition with { Y = 0f }) / NmToMeters;

        bool insideVa = distAnchorNm <= VitalAreaNm || distShooterNm <= VitalAreaNm;

        // 1. WEAPONS HOLD: self-defense ONLY against active HostileAct
        if (AawWeaponsPolicy == RoeState.WeaponsHold)
        {
            if (hostileAct && insideVa)
            {
                isVaSelfDefense = true;
                return true;
            }
            return false;
        }

        // 2. Vital Area (VA) immediate self-defense override
        if (insideVa)
        {
            bool vaQualified = AawWeaponsPolicy == RoeState.WeaponsFree
                ? (tier != PidTier.Neutral || AutoEngageNeutral)
                : (tier == PidTier.Hostile || hostileAct || forceAuth || IsTierAutoEngageEnabled(tier));
            if (vaQualified)
            {
                isVaSelfDefense = true;
                return true;
            }
        }

        // 3. Area Air Defense inside CIEA: ONLY the designated active AAD ship (Primary -> Secondary) fires!
        if (distAnchorNm > CieaNm) return false;

        Ship activeAad = ResolveActiveAadShooter(out _);
        if (activeAad != shooter) return false;

        if (AawWeaponsPolicy == RoeState.WeaponsFree)
            return tier != PidTier.Neutral || AutoEngageNeutral;

        // Weapons Tight: obey the _W disposition checkboxes (plus active HostileAct / TAO ForceAuthorized)
        return hostileAct || forceAuth || IsTierAutoEngageEnabled(tier);
    }

    /// <summary>Returns all live air tracks sorted by threat priority (Hostile first) then distance from HVU/anchor.</summary>
    public List<(RadarTrack Track, PidTier Tier, bool IsFriendly, float RangeNm, string Zone)> GetSortedAirTracks()
    {
        Vector3 anchor = GetDefenseAnchor() ?? Vector3.Zero;
        var list = new List<(RadarTrack Track, PidTier Tier, bool IsFriendly, float RangeNm, string Zone)>();

        foreach (var t in TrackFiles.Of(Side))
        {
            if (t == null || !t.Live || t.Category != TrackCategory.Air) continue;
            if (t.Echo?.Body is Aircraft.Aircraft ac && (!GodotObject.IsInstanceValid(ac) || ac.IsDestroyed || ac.IsOnGround))
                continue;

            var (tier, isFriendly, _, _) = ClassifyAirTrack(t);
            Vector3 est = TrackFiles.EstimateNow(t) with { Y = 0f };
            float rangeNm = est.DistanceTo(anchor) / NmToMeters;
            string zone = rangeNm <= VitalAreaNm ? "VA"
                : (rangeNm <= CieaNm ? "CIEA"
                : (rangeNm <= SurveillanceAreaNm ? "SA" : "OUT"));
            list.Add((t, tier, isFriendly, rangeNm, zone));
        }

        list.Sort((a, b) =>
        {
            int pa = ThreatPriorityRank(a.Tier, a.IsFriendly);
            int pb = ThreatPriorityRank(b.Tier, b.IsFriendly);
            if (pa != pb) return pa.CompareTo(pb);
            return a.RangeNm.CompareTo(b.RangeNm);
        });
        return list;
    }
}
