using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Esm;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Sonar;
using NavalWargame.Ships;
using NavalWargame.Ships.Ais;
using NavalWargame.Ships.Orders;
using NavalWargame.Weapons.Sm6;

namespace NavalWargame.Weapons.Doctrine;

/// <summary>Electronic Attack (EA / Jamming) policy managed by {X}Q (IWC).</summary>
public enum ElectronicAttackPolicy
{
    /// <summary>No active jamming emissions.</summary>
    Hold,
    /// <summary>Defensive self-protection jamming only (SLQ-32 / AECM against incoming threats).</summary>
    SelfDefenseOnly,
    /// <summary>Full offensive barrage &amp; standoff jamming authorized.</summary>
    OffensiveJamming,
}

/// <summary>Underwater active sonar emission policy managed by _Z (SCC).</summary>
public enum ActiveSonarPolicy
{
    /// <summary>All units stay passive (hull/towed arrays &amp; passive buoys only).</summary>
    PassiveOnly,
    /// <summary>Ships stay passive; only MH-60R dipping sonar &amp; active sonobuoys may ping.</summary>
    DippingAndBuoysOnly,
    /// <summary>Friendly warships authorized to transmit active hull sonar.</summary>
    ActiveAuthorized,
}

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

    /// <summary>Player's chosen single-letter Task Force callsign prefix (e.g. "P" -> PB, PW, PZ, PQ). Persists across scenario resets.</summary>
    public static string PlayerCallsignPrefix
    {
        get => _playerPrefix;
        set => _playerPrefix = SanitizePrefix(value);
    }
    private static string _playerPrefix = "P";
    private static readonly Random _prefixRng = new();

    public static string SanitizePrefix(string raw)
    {
        if (!string.IsNullOrWhiteSpace(raw))
        {
            foreach (char ch in raw.Trim())
                if (char.IsLetter(ch))
                    return char.ToUpperInvariant(ch).ToString();
        }
        return "P";
    }

    public static string RandomPrefix()
    {
        char c = (char)('A' + _prefixRng.Next(0, 26));
        PlayerCallsignPrefix = c.ToString();
        return PlayerCallsignPrefix;
    }

    /// <summary>Formats a warfare commander callsign for this side (e.g. 'B' -> "PB", 'W' -> "PW", 'Z' -> "PZ", 'Q' -> "PQ").</summary>
    public string Callsign(char suffix) => $"{(Side == 0 ? PlayerCallsignPrefix : "R")}{char.ToUpperInvariant(suffix)}";

    public int Side { get; }

    // ── _B (CWC — Composite Warfare Commander) ──
    public Ship Flagship { get; set; }
    public Ship Hvu { get; set; }
    /// <summary>
    /// Acceptable Level of Risk (ALR) override:
    ///   false = Standard ALR (friendly aircraft automatically stay clear of enemy warship SAM radar-horizon envelopes)
    ///   true  = Elevated ALR Override (CWC authorizes aircraft to press inside enemy SAM envelopes as ordered)
    /// </summary>
    public bool AcceptableRiskOverride { get; set; } = false;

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

    /// <summary>Primary ASuW firing unit: fires exclusively on qualifying surface tracks until Winchester or lost.</summary>
    public Ship AsuwPrimary { get; set; }
    /// <summary>Secondary ASuW firing unit: automatically takes over when AsuwPrimary is Winchester or lost.</summary>
    public Ship AsuwSecondary { get; set; }

    /// <summary>ASuW weapons release posture (Hold / Tight / Free).</summary>
    public RoeState AsuwWeaponsPolicy { get; set; } = RoeState.WeaponsTight;
    public bool AutoEngageSurfaceHostile { get; set; } = true;
    public bool AutoEngageSurfaceSuspect { get; set; } = false;
    public bool AutoEngageSurfaceUnknown { get; set; } = false;
    public bool AutoEngageSurfaceNeutral { get; set; } = false;

    /// <summary>ASW weapons release posture (Hold / Tight / Free).</summary>
    public RoeState AswWeaponsPolicy { get; set; } = RoeState.WeaponsTight;

    /// <summary>Active sonar policy governing ship vs. helo/buoy active pings.</summary>
    public ActiveSonarPolicy SonarPolicy { get; set; } = ActiveSonarPolicy.DippingAndBuoysOnly;

    /// <summary>Sea defense zones around HVU (NM).</summary>
    public float AswScreenNm { get; set; } = 15f;
    public float SurfaceExclusionNm { get; set; } = 40f;
    public bool ShowSeaZonesOnMap { get; set; } = false;

    /// <summary>Designated Surface Action Group (SAG) formation managed by _Z.</summary>
    public FormationGroup SagGroup { get; set; }

    /// <summary>Active SCAR (Strike Coordination &amp; Reconnaissance) mission box in world XZ coordinates.</summary>
    public Rect2? ScarZone { get; set; }
    /// <summary>Friendly aircraft currently assigned to patrol &amp; engage hostile surface tracks inside ScarZone.</summary>
    public readonly List<Aircraft.Aircraft> ScarAssignedAircraft = new();

    // ── {X}Q (Quebec — Information Warfare Commander / IWC) ──
    public Ship IwcPrimary { get; set; }
    public Ship IwcAlternate { get; set; }
    public EmconState FleetEmconState { get; set; } = EmconState.Delta;
    public ElectronicAttackPolicy EaPolicy { get; set; } = ElectronicAttackPolicy.SelfDefenseOnly;
    public AisMode FriendlyAisPolicy { get; set; } = AisMode.Dark;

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

        var asuwShips = GetAsuwCapableShips();
        if (!IsAliveShip(AsuwPrimary) && asuwShips.Count > 0)
            AsuwPrimary = asuwShips[0];
        if (!IsAliveShip(AsuwSecondary) && asuwShips.Count > 1)
            AsuwSecondary = asuwShips[1];

        if (!IsAliveShip(IwcPrimary))
            IwcPrimary = Flagship ?? ships[0];
        if (!IsAliveShip(IwcAlternate) && ships.Count > 1)
            IwcAlternate = ships.FirstOrDefault(s => s != IwcPrimary) ?? ships[0];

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

    // ── _Z (SCC) Helpers: Active Sonar, SAG, SCAR, Surface & Subsurface Pictures ──

    public Ship ResolveActiveScc()
    {
        EnsureDefaults();
        if (IsAliveShip(SccPrimary)) return SccPrimary;
        if (IsAliveShip(SccAlternate)) return SccAlternate;
        return null;
    }

    public static NsmLauncher FindAsuwLauncher(Ship s)
    {
        if (!IsAliveShip(s) || s is Submarine) return null;
        foreach (var l in NsmLauncher.All)
            if (l != null && GodotObject.IsInstanceValid(l) && l.Ship == s && !l.IsTomahawk)
                return l;
        return null;
    }

    public static int GetAsuwReadyCount(Ship s) => FindAsuwLauncher(s)?.ReadyCount ?? 0;

    /// <summary>Returns all living friendly surface warships with an anti-ship missile launcher, sorted by ready count desc.</summary>
    public List<Ship> GetAsuwCapableShips()
    {
        return GetFriendlyShips()
            .Where(s => FindAsuwLauncher(s) != null)
            .OrderByDescending(GetAsuwReadyCount)
            .ToList();
    }

    /// <summary>Resolves which ship holds exclusive ASuW auto-fire authority (Primary until Winchester/lost -> Secondary).</summary>
    public Ship ResolveActiveAsuwShooter()
    {
        EnsureDefaults();
        if (IsAliveShip(AsuwPrimary) && GetAsuwReadyCount(AsuwPrimary) > 0) return AsuwPrimary;
        if (IsAliveShip(AsuwSecondary) && GetAsuwReadyCount(AsuwSecondary) > 0) return AsuwSecondary;
        return null;
    }

    public void SetAsuwPrimary(Ship s)
    {
        AsuwPrimary = s;
        if (AsuwSecondary == s) AsuwSecondary = null;
    }

    public void SetAsuwSecondary(Ship s)
    {
        AsuwSecondary = s;
        if (AsuwPrimary == s) AsuwPrimary = null;
    }

    /// <summary>ASuW salvo table based on target size/class (Small=1, Medium=2, Large=4, Unknown=2).</summary>
    public static int RecommendedAsuwSalvoSize(RadarTrack t) => t?.Size switch
    {
        TrackSize.Small => 1,
        TrackSize.Medium => 2,
        TrackSize.Large => 4,
        _ => 2,
    };

    /// <summary>
    /// Computes safe anti-ship missile waypoints from <paramref name="shooter"/> to <paramref name="targetPos"/>
    /// that avoid flying through own friendly forces and avoid impossible sharp turn angles.
    /// </summary>
    public List<Vector3> PlanSafeAntiShipWaypoints(Ship shooter, Vector3 targetPos)
    {
        var wps = new List<Vector3>();
        if (!IsAliveShip(shooter)) return wps;

        Vector3 start = shooter.GlobalPosition with { Y = 0f };
        Vector3 end = targetPos with { Y = 0f };
        Vector3 delta = end - start;
        float dist = delta.Length();
        if (dist < 4000f) return wps;

        Vector3 dir = delta / dist;
        Vector3 right = new(-dir.Z, 0f, dir.X);

        const float FriendlyClearanceM = 2800f;
        var friends = GetFriendlyShips().Where(s => s != shooter).Select(s => s.GlobalPosition with { Y = 0f }).ToList();

        bool directThreatensFriendly = SegmentNearAnyPoint(start, end, friends, FriendlyClearanceM);
        float targetBrg = Mathf.Wrap(Mathf.RadToDeg(Mathf.Atan2(dir.X, -dir.Z)), 0f, 360f);
        float offBowDeg = Mathf.Abs(Mathf.Wrap(targetBrg - shooter.HeadingDeg, -180f, 180f));
        bool needsDoglegForAngle = offBowDeg > 135f && dist > 9000f;

        if (!directThreatensFriendly && !needsDoglegForAngle)
            return wps;

        // Evaluate port & starboard dogleg waypoints at 42% range with gentle <= 40 deg leg angles
        float offset = Mathf.Clamp(dist * 0.24f, 3600f, 7500f);
        Vector3 mid = start + dir * (dist * 0.42f);
        Vector3 candR = mid + right * offset;
        Vector3 candL = mid - right * offset;

        float clearR = MinClearanceForDogleg(start, candR, end, friends);
        float clearL = MinClearanceForDogleg(start, candL, end, friends);
        wps.Add(clearR >= clearL ? candR : candL);
        return wps;
    }

    private static bool SegmentNearAnyPoint(Vector3 a, Vector3 b, List<Vector3> pts, float minDist)
    {
        float minSq = minDist * minDist;
        foreach (var p in pts)
            if (PointToSegmentDistSq(p, a, b) < minSq) return true;
        return false;
    }

    private static float MinClearanceForDogleg(Vector3 a, Vector3 wp, Vector3 b, List<Vector3> pts)
    {
        if (pts.Count == 0) return float.MaxValue;
        float best = float.MaxValue;
        foreach (var p in pts)
        {
            float d1 = Mathf.Sqrt(PointToSegmentDistSq(p, a, wp));
            float d2 = Mathf.Sqrt(PointToSegmentDistSq(p, wp, b));
            best = Mathf.Min(best, Mathf.Min(d1, d2));
        }
        return best;
    }

    private static float PointToSegmentDistSq(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float lenSq = ab.LengthSquared();
        if (lenSq < 1e-4f) return p.DistanceSquaredTo(a);
        float t = Mathf.Clamp((p - a).Dot(ab) / lenSq, 0f, 1f);
        Vector3 proj = a + ab * t;
        return p.DistanceSquaredTo(proj);
    }

    /// <summary>Applies the _Z Active Sonar Policy to all friendly warships' SonarSensors.</summary>
    public void ApplyActiveSonarPolicy()
    {
        bool allowShipActive = SonarPolicy == ActiveSonarPolicy.ActiveAuthorized;
        foreach (var s in GetFriendlyShips())
        {
            if (s is Submarine) continue; // Submarines manage their own stealth active sonar manually
            var sonar = s.GetNodeOrNull<SonarSensor>("SonarSensor");
            if (sonar != null && GodotObject.IsInstanceValid(sonar))
                sonar.ActiveEnabled = allowShipActive;
        }
    }

    /// <summary>Designates a Surface Action Group (SAG) from the provided friendly surface ships.</summary>
    public FormationGroup DesignateSag(IEnumerable<Ship> ships, string name = "SAG Alpha")
    {
        var list = ships?.Where(s => IsAliveShip(s) && s.Side == Side && s is not Submarine).Distinct().ToList() ?? new();
        if (list.Count == 0) return null;
        SagGroup = FormationGroup.CreateFromShips(list, name);
        return SagGroup;
    }

    public bool IsSurfaceTierAutoEngageEnabled(PidTier tier) => tier switch
    {
        PidTier.Hostile => AutoEngageSurfaceHostile,
        PidTier.Suspect => AutoEngageSurfaceSuspect,
        PidTier.Unknown => AutoEngageSurfaceUnknown,
        PidTier.Neutral => AutoEngageSurfaceNeutral,
        _ => false,
    };

    /// <summary>
    /// Estimates a hostile warship's effective SAM danger radius (m) for an aircraft at <paramref name="aircraftAltM"/>,
    /// bounded by the ship's equipped SAM max range AND the effective radar horizon at that altitude (+1 NM safety buffer).
    /// Returns 0 if BDA has confirmed the warship is disabled or sinking.
    /// </summary>
    public float EstimateWarshipSamDangerRadiusM(RadarTrack surfaceTrack, float aircraftAltM)
    {
        if (surfaceTrack == null || !surfaceTrack.Live || surfaceTrack.Category != TrackCategory.Surface)
            return 0f;
        if (!BdaTracker.IsTargetStillThreat(Side, surfaceTrack))
            return 0f;

        float samMaxM = surfaceTrack.Size switch
        {
            TrackSize.Large => 150000f,
            TrackSize.Medium => 10000f, // SeaRAM / HHQ-10 point-defense SAM class (e.g. LCS / frigate)
            TrackSize.Small => 4500f,   // Gun / CIWS class
            _ => 10000f,
        };

        if (surfaceTrack.Echo?.Body is Ship sh && GodotObject.IsInstanceValid(sh))
        {
            if (sh.Sunk || sh is Submarine) return 0f;
            var sm6 = FindSm6Launcher(sh);
            if (sm6 != null && sm6.Ready > 0)
            {
                samMaxM = sm6.MaxRange;
            }
            else
            {
                float bestPd = 0f;
                foreach (Node ch in sh.GetChildren())
                {
                    if (ch is PointDefenceLauncher pd && pd.Ready > 0)
                        bestPd = Mathf.Max(bestPd, pd.MaxRange);
                }
                if (bestPd > 0f) samMaxM = bestPd;
            }
        }

        float radarHorizonM = Ships.Vision.VisionRules.Load().Horizon(22f, Mathf.Max(aircraftAltM, 15f), Ships.Vision.SightBy.Radar);
        return Mathf.Min(samMaxM, radarHorizonM) + NmToMeters; // +1 NM standoff safety buffer
    }

    /// <summary>Evaluates whether a surface track qualifies for automatic ASuW / SCAR engagement under _Z policy.</summary>
    public bool CanAutoEngageSurfaceTrack(RadarTrack t)
    {
        if (t == null || !t.Live || t.Category != TrackCategory.Surface) return false;
        if (t.Echo?.Body is Ship sh && (!GodotObject.IsInstanceValid(sh) || sh.Sunk || sh.Side == Side)) return false;
        if (!BdaTracker.IsTargetStillThreat(Side, t)) return false;

        var (tier, isFriendly, hostileAct, forceAuth) = ClassifyAirTrack(t);
        if (isFriendly) return false;

        if (AsuwWeaponsPolicy == RoeState.WeaponsHold)
            return hostileAct;
        if (AsuwWeaponsPolicy == RoeState.WeaponsFree)
            return tier != PidTier.Neutral || AutoEngageSurfaceNeutral;
        return hostileAct || forceAuth || IsSurfaceTierAutoEngageEnabled(tier);
    }

    /// <summary>Sets the SCAR mission box (world XZ) and updates any currently assigned SCAR aircraft to patrol it.</summary>
    public void SetScarZone(Vector3 cornerA, Vector3 cornerB)
    {
        float minX = Mathf.Min(cornerA.X, cornerB.X);
        float maxX = Mathf.Max(cornerA.X, cornerB.X);
        float minZ = Mathf.Min(cornerA.Z, cornerB.Z);
        float maxZ = Mathf.Max(cornerA.Z, cornerB.Z);
        if (maxX - minX < 3000f) { float cx = (minX + maxX) * 0.5f; minX = cx - 1500f; maxX = cx + 1500f; }
        if (maxZ - minZ < 3000f) { float cz = (minZ + maxZ) * 0.5f; minZ = cz - 1500f; maxZ = cz + 1500f; }
        ScarZone = new Rect2(minX, minZ, maxX - minX, maxZ - minZ);
        PruneScarAircraft();
        foreach (var ac in ScarAssignedAircraft)
            ac.OrderPatrolBox(new Vector3(minX, 0f, minZ), new Vector3(maxX, 0f, maxZ));
    }

    public void ClearScarZone()
    {
        ScarZone = null;
        ScarAssignedAircraft.Clear();
    }

    public void AssignAircraftToScar(Aircraft.Aircraft ac)
    {
        if (ac == null || !GodotObject.IsInstanceValid(ac) || ac.IsDestroyed || ac.Side != Side) return;
        PruneScarAircraft();
        if (!ScarAssignedAircraft.Contains(ac))
            ScarAssignedAircraft.Add(ac);
        if (ScarZone is Rect2 r)
            ac.OrderPatrolBox(new Vector3(r.Position.X, 0f, r.Position.Y), new Vector3(r.End.X, 0f, r.End.Y));
    }

    public void UnassignAircraftFromScar(Aircraft.Aircraft ac) => ScarAssignedAircraft.Remove(ac);

    public void PruneScarAircraft()
    {
        ScarAssignedAircraft.RemoveAll(a => a == null || !GodotObject.IsInstanceValid(a) || a.IsDestroyed);
    }

    public bool IsPointInScarZone(Vector3 worldPos) =>
        ScarZone is Rect2 r && r.HasPoint(new Vector2(worldPos.X, worldPos.Z));

    /// <summary>Returns all live surface tracks sorted by threat priority (Hostile first) then distance from HVU.</summary>
    public List<(RadarTrack Track, PidTier Tier, bool IsFriendly, float RangeNm, string Zone)> GetSortedSurfaceTracks()
    {
        Vector3 anchor = GetDefenseAnchor() ?? Vector3.Zero;
        var list = new List<(RadarTrack Track, PidTier Tier, bool IsFriendly, float RangeNm, string Zone)>();

        foreach (var t in TrackFiles.Of(Side))
        {
            if (t == null || !t.Live || t.Category != TrackCategory.Surface) continue;
            if (t.Echo?.Body is Submarine) continue;
            if (t.Echo?.Body is Ship sh && (!GodotObject.IsInstanceValid(sh) || sh.Sunk)) continue;

            var (tier, isFriendly, _, _) = ClassifyAirTrack(t);
            Vector3 est = TrackFiles.EstimateNow(t) with { Y = 0f };
            float rangeNm = est.DistanceTo(anchor) / NmToMeters;
            string zone = IsPointInScarZone(est) ? "SCAR"
                : (rangeNm <= SurfaceExclusionNm ? "SEZ" : "OUT");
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

    /// <summary>Returns detected subsurface/submarine contacts from both TrackFiles and BearingTrackFiles.</summary>
    public List<(string Label, RadarTrack RadarTrack, BearingTrack BearingTrack, Vector3 WorldPos, float RangeNm, string DepthBand, bool InsideScreen)> GetSubsurfaceContacts()
    {
        Vector3 anchor = GetDefenseAnchor() ?? Vector3.Zero;
        var result = new List<(string, RadarTrack, BearingTrack, Vector3, float, string, bool)>();
        var seen = new HashSet<Node3D>();

        foreach (var t in TrackFiles.Of(Side))
        {
            if (t == null || !t.Live || t.Echo?.Body is not Submarine sub || !GodotObject.IsInstanceValid(sub) || sub.Sunk || sub.Side == Side)
                continue;
            seen.Add(sub);
            Vector3 est = TrackFiles.EstimateNow(t) with { Y = 0f };
            float rngNm = est.DistanceTo(anchor) / NmToMeters;
            result.Add(($"{t.Name} · SUB", t, null, est, rngNm, sub.DepthBandName, rngNm <= AswScreenNm));
        }

        foreach (var bt in BearingTrackFiles.Of(Side))
        {
            if (bt == null || bt.TargetOwner is not Submarine sub || !GodotObject.IsInstanceValid(sub) || sub.Sunk || sub.Side == Side)
                continue;
            if (seen.Contains(sub)) continue;
            seen.Add(sub);
            Vector3 pos = bt.HasFix ? (bt.FixPosition with { Y = 0f }) : (bt.LatestOrigin with { Y = 0f });
            float rngNm = pos.DistanceTo(anchor) / NmToMeters;
            string tag = bt.HasFix ? $"{bt.Name} · SONAR FIX" : $"{bt.Name} · LOB {bt.LatestBearingDeg:000}°";
            result.Add((tag, null, bt, pos, rngNm, sub.DepthBandName, rngNm <= AswScreenNm));
        }

        result.Sort((a, b) => a.Item5.CompareTo(b.Item5));
        return result;
    }

    // ── {X}Q (IWC) Helpers: Fleet EMCON, AIS, EA Policy & ELINT Picture ──

    public Ship ResolveActiveIwc()
    {
        EnsureDefaults();
        if (IsAliveShip(IwcPrimary)) return IwcPrimary;
        if (IsAliveShip(IwcAlternate)) return IwcAlternate;
        return null;
    }

    /// <summary>Applies the {X}Q fleet-wide EMCON posture to all living friendly ships and aircraft.</summary>
    public int ApplyFleetEmcon(EmconState state)
    {
        FleetEmconState = state;
        int count = 0;
        foreach (var s in GetFriendlyShips())
        {
            EmconController.For(s)?.SetState(state);
            count++;
        }
        foreach (var ac in Aircraft.Aircraft.All)
        {
            if (ac == null || !GodotObject.IsInstanceValid(ac) || ac.IsDestroyed || ac.Side != Side) continue;
            EmconController.For(ac)?.SetState(state);
            count++;
        }
        return count;
    }

    /// <summary>Applies the {X}Q friendly AIS transponder mode to all friendly ship transponders.</summary>
    public void ApplyFriendlyAisPolicy(AisMode mode)
    {
        FriendlyAisPolicy = mode;
        foreach (var t in AisTransponder.All)
        {
            if (t == null || !GodotObject.IsInstanceValid(t) || t.OwnerShip == null || t.OwnerShip.Side != Side) continue;
            t.Mode = mode;
        }
    }

    /// <summary>Returns all passive ESM/ELINT bearing tracks (excluding sonobuoy acoustic LOBs) sorted by threat class then recency.</summary>
    public List<(BearingTrack Track, int Priority, float RangeNm, double AgeSec)> GetSortedElintTracks()
    {
        Vector3 anchor = GetDefenseAnchor() ?? Vector3.Zero;
        var list = new List<(BearingTrack, int, float, double)>();
        foreach (var bt in BearingTrackFiles.Of(Side))
        {
            if (bt == null || bt.LatestSource == LobSource.Sonobuoy) continue;
            int pri = bt.EmitterClass switch
            {
                EmitterClass.FireControl => 0,
                EmitterClass.Jammer => 1,
                EmitterClass.MilitarySearch => 2,
                EmitterClass.Unknown => 3,
                _ => 4,
            };
            Vector3 pos = bt.HasFix ? (bt.FixPosition with { Y = 0f }) : (bt.LatestOrigin with { Y = 0f });
            float rngNm = pos.DistanceTo(anchor) / NmToMeters;
            double age = Math.Max(0.0, BearingTrackFiles.Now - bt.LastCut);
            list.Add((bt, pri, rngNm, age));
        }
        list.Sort((a, b) =>
        {
            if (a.Item2 != b.Item2) return a.Item2.CompareTo(b.Item2);
            return a.Item4.CompareTo(b.Item4);
        });
        return list;
    }
}
