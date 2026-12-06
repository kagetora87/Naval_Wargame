using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft.Airbase;
using NavalWargame.Aircraft.Loadouts;
using NavalWargame.Weapons.Doctrine;

namespace NavalWargame.Aircraft.Ato;

/// <summary>Standing Air Tasking Order (ATO) orbit mission category.</summary>
public enum AtoMissionKind
{
    AewCecOrbit,
    BarcapStation,
    TankerTrack,
    AswBarrier,
}

/// <summary>
/// Standing ATO orbit mission with automatic Relief-on-Station.
/// Assigned to one or more <see cref="AirbaseController"/>s with <see cref="FlightsOnStation"/> and
/// <see cref="KeepContinuous"/> so <see cref="AtoScheduler"/> automatically launches relief aircraft
/// whenever the on-station flight reaches Joker fuel or is lost.
/// </summary>
public sealed class AtoMission
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "ATO Orbit";
    public int Side { get; set; }
    public AtoMissionKind Kind { get; set; } = AtoMissionKind.AewCecOrbit;

    public readonly List<AirbaseController> AssignedAirbases = new();

    /// <summary>Optional exact loadout path filter; empty matches by <see cref="RequiredRole"/>.</summary>
    public string RequiredLoadoutPath { get; set; } = "";
    public AirMissionRole? RequiredRoleOverride { get; set; }

    public Vector3 OrbitAnchorA { get; set; }
    public Vector3 OrbitAnchorB { get; set; }
    public float OrbitAltitudeM { get; set; } = 3500f;

    public int FlightsOnStation { get; set; } = 1;
    public int AircraftPerFlight { get; set; } = 1;
    public bool KeepContinuous { get; set; } = true;
    public bool Active { get; set; } = true;
    public RoeState Roe { get; set; } = RoeState.WeaponsFree;

    public readonly List<SquadronEntry> ActiveEntries = new();
    public readonly List<SquadronEntry> ReliefEntries = new();
    public readonly List<SquadronEntry> OutgoingEntries = new();

    public bool CoverageActive { get; internal set; }
    public int ReliefLaunchesTriggered { get; internal set; }
    public int CoverageGapsObserved { get; internal set; }
    public double ReliefEtaSec { get; internal set; }
    public string LastBlockReason { get; internal set; } = "";

    public AirMissionRole RequiredRole => RequiredRoleOverride ?? Kind switch
    {
        AtoMissionKind.AewCecOrbit => AirMissionRole.AewCec,
        AtoMissionKind.BarcapStation => AirMissionRole.Barcap,
        AtoMissionKind.TankerTrack => AirMissionRole.Tanker,
        AtoMissionKind.AswBarrier => AirMissionRole.AswMaritime,
        _ => AirMissionRole.Barcap,
    };

    public int DesiredAirframesOnStation => Mathf.Max(FlightsOnStation, 1) * Mathf.Max(AircraftPerFlight, 1);

    /// <summary>True when <paramref name="entry"/> carries a compatible loadout or role tag for this mission.</summary>
    public bool MatchesEntry(SquadronEntry entry)
    {
        if (entry == null || !entry.IsAlive) return false;
        if (!string.IsNullOrEmpty(RequiredLoadoutPath))
        {
            if (string.Equals(entry.LoadoutPath, RequiredLoadoutPath, StringComparison.OrdinalIgnoreCase))
                return true;
            if (entry.Loadout != null && string.Equals(entry.Loadout.ResourcePath, RequiredLoadoutPath, StringComparison.OrdinalIgnoreCase))
                return true;
            return false;
        }
        if (entry.Loadout != null)
            return entry.Loadout.Role == RequiredRole;

        string tag = (entry.RoleTag ?? "").ToUpperInvariant();
        return RequiredRole switch
        {
            AirMissionRole.AewCec => tag.Contains("AEW") || tag.Contains("CEC"),
            AirMissionRole.Barcap => tag.Contains("CAP") || tag.Contains("SWEEP"),
            AirMissionRole.Tanker => tag.Contains("TANKER") || tag.Contains("AAR"),
            AirMissionRole.AswMaritime => tag.Contains("ASW") || tag.Contains("MPA"),
            _ => true,
        };
    }

    /// <summary>Counts airborne active entries that have NOT yet hit Joker/Bingo.</summary>
    public int HealthyActiveCount()
    {
        int n = 0;
        foreach (var e in ActiveEntries)
        {
            if (e == null || e.State != AirframeState.Airborne) continue;
            var ac = e.LiveAircraft;
            if (ac == null || !GodotObject.IsInstanceValid(ac)) continue;
            if (ac.Fuel != null && (ac.Fuel.JokerReachedFlag || ac.Fuel.BingoReachedFlag)) continue;
            n++;
        }
        return n;
    }

    /// <summary>Counts relief entries currently elevating, launching, or transiting airborne to the station.</summary>
    public int PendingReliefCount()
    {
        int n = 0;
        foreach (var e in ReliefEntries)
        {
            if (e != null && e.State is AirframeState.Elevating or AirframeState.SpottedReady or AirframeState.Launching or AirframeState.Airborne)
                n++;
        }
        return n;
    }

    /// <summary>True when a new relief airframe should be spotted/launched to keep continuous coverage.</summary>
    public bool NeedsRelief(out string reason)
    {
        if (!Active || !KeepContinuous)
        {
            reason = "mission inactive";
            return false;
        }
        int healthy = HealthyActiveCount();
        int pending = PendingReliefCount();
        if (healthy + pending < DesiredAirframesOnStation)
        {
            reason = healthy == 0 ? "station vacant or on Joker/Bingo" : $"below target ({healthy + pending}/{DesiredAirframesOnStation})";
            return true;
        }
        reason = "coverage satisfied";
        return false;
    }
}
