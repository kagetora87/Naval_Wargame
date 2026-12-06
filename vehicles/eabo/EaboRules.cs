using System.Text;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons.Damage.Rules;
using NavalWargame.World.Theater;

namespace NavalWargame.Vehicles.Eabo;

/// <summary>
/// Shared tuning rules for Theater Campaign Phase 2: Expeditionary Advanced Base Operations (EABO) —
/// road/off-road vehicle speeds, NMESIS shoot-and-scoot exposure &amp; reload timers, LCU/LCAC
/// inter-island shuttle limits, and fixed mountain-shoulder coastal radar COG thresholds.
/// File: <c>res://vehicles/eabo/eabo_rules.tres</c> (Tuning screen, F1).
/// Backward compatibility: <see cref="AutoScootAfterSalvo"/> defaults to <c>false</c>.
/// </summary>
[GlobalClass]
public partial class EaboRules : Resource, IReadout
{
    public const string Path = "res://vehicles/eabo/eabo_rules.tres";

    /// <summary>Name shown on the Tuning screen (F1).</summary>
    [Export] public string DisplayName = "EABO · Shoot-and-Scoot, Roads & Shuttle";

    [ExportGroup("Road & Off-Road Mobility")]
    /// <summary>Wheeled EABO vehicle top speed on procedural island roads (km/h). Estimate (~60 km/h).</summary>
    [Export(PropertyHint.Range, "20,100,2")] public float RoadSpeedKph = 60f;
    /// <summary>Wheeled EABO vehicle top speed off-road on flat terrain (km/h). Estimate (~45 km/h).</summary>
    [Export(PropertyHint.Range, "10,80,2")] public float OffRoadSpeedKph = 45f;
    /// <summary>Distance from a site center within which a ground vehicle counts as arrived (m). Estimate.</summary>
    [Export(PropertyHint.Range, "20,400,10")] public float SiteArrivalRadiusM = 120f;

    [ExportGroup("Shoot-and-Scoot")]
    /// <summary>Opt-in Phase 2 gate: when true, NMESIS launchers automatically pack up and relocate after firing a salvo (off by default).</summary>
    [Export] public bool AutoScootAfterSalvo = false;
    /// <summary>Base seconds required for an NMESIS launcher to stow and pack up before moving (s). Estimate (90 s).</summary>
    [Export(PropertyHint.Range, "5,600,5")] public float PackTimeSec = 90f;
    /// <summary>Distance from the last firing point required to clear counter-battery exposure to 0 (m). Estimate (800 m).</summary>
    [Export(PropertyHint.Range, "200,3000,50")] public float ScootSafeDistanceM = 800f;
    /// <summary>Base seconds to reload one NSM canister at a Depot or Pier before LogisticsTimeScale (s). Estimate (180 s).</summary>
    [Export(PropertyHint.Range, "10,1800,10")] public float CanisterReloadSec = 180f;
    /// <summary>Passive exposure decay rate while stationary (1/s); relocation beyond ScootSafeDistanceM clears immediately. Estimate.</summary>
    [Export(PropertyHint.Range, "0,0.02,0.0005")] public float ExposureDecayPerSec = 0.001f;

    [ExportGroup("Inter-Island Shuttle (LCU / LCAC)")]
    /// <summary>LCU displacement landing craft water transit speed (kn). Published (~12 kn).</summary>
    [Export(PropertyHint.Range, "6,20,0.5")] public float LcuTransitSpeedKn = 12f;
    /// <summary>LCAC air-cushion landing craft water transit speed (kn). Published (~35 kn).</summary>
    [Export(PropertyHint.Range, "15,50,1")] public float LcacTransitSpeedKn = 35f;
    /// <summary>Maximum Sea State (0-9) permitting LCU/LCAC embarkation, transit, and beach landing. Estimate (Sea State 4).</summary>
    [Export(PropertyHint.Range, "1,9,1")] public int MaxLandingSeaState = 4;
    /// <summary>Maximum distance between landing craft berth and vehicle to embark at a pier/landing (m). Estimate.</summary>
    [Export(PropertyHint.Range, "100,1200,25")] public float EmbarkRadiusM = 650f;
    /// <summary>Maximum ground vehicles embarked per landing craft shuttle. Estimate (2).</summary>
    [Export(PropertyHint.Range, "1,4,1")] public int MaxVehiclesPerCraft = 2;

    [ExportGroup("Fixed Radar Site")]
    /// <summary>Minimum TheaterSite.Operational01 threshold (0-1) required for a coastal FixedRadarSite to radiate and feed Link 16. Estimate (0.35).</summary>
    [Export(PropertyHint.Range, "0.05,0.8,0.05")] public float FixedRadarMinOperational = 0.35f;
    /// <summary>Mast/radome height above local terrain at a procedural radar site (m). Estimate (25 m).</summary>
    [Export(PropertyHint.Range, "5,60,1")] public float FixedRadarTowerHeightM = 25f;
    /// <summary>Transmitter power multiplier (x) applied to the base search radar set for long-range coastal OTH surveillance. Estimate.</summary>
    [Export(PropertyHint.Range, "1,100,1")] public float FixedRadarPowerMultiplier = 25f;
    /// <summary>Base radar settings file used by coastal FixedRadarSite installations.</summary>
    [Export(PropertyHint.File, "*.tres")] public string FixedRadarSettingsPath = "res://sensors/radar/sets/search_radar.tres";

    private static EaboRules _cached;
    private static EaboRules _override;

    public static EaboRules Load()
    {
        if (_override != null) return _override;
        if (_cached != null) return _cached;
        _cached = ResourceLoader.Exists(Path)
            ? ResourceLoader.Load<EaboRules>(Path)
            : new EaboRules();
        return _cached;
    }

    public static void SetOverride(EaboRules rules) => _override = rules;

    public string Readout()
    {
        var sb = new StringBuilder();
        sb.Append($"Auto shoot-and-scoot: {(AutoScootAfterSalvo ? "ON" : "OFF (opt-in default)")} · ");
        sb.Append($"Roads {RoadSpeedKph:0} km/h / Off-road {OffRoadSpeedKph:0} km/h.\n");
        sb.Append($"NMESIS cycle: pack {PackTimeSec:0} s, safe scoot > {ScootSafeDistanceM:0} m, depot canister reload {CanisterReloadSec:0} s.\n");
        sb.Append($"Shuttle: LCU {LcuTransitSpeedKn:0} kn / LCAC {LcacTransitSpeedKn:0} kn (max {MaxVehiclesPerCraft} vehicles, Sea State ≤ {MaxLandingSeaState}).\n");

        var vr = VisionRules.Load();
        float shipHz = vr.Horizon(25f, 25f, SightBy.Radar) / 1000f;
        float siteHz = vr.Horizon(600f + FixedRadarTowerHeightM, 25f, SightBy.Radar) / 1000f;
        sb.Append($"Fixed radar COG: online ≥ {FixedRadarMinOperational * 100f:0}% HP; 600 m shoulder horizon {siteHz:0.#} km vs {shipHz:0.#} km sea-level ship radar (x{siteHz / Mathf.Max(shipHz, 1f):0.0}).");

        if (FixedRadarSite.All.Count > 0)
        {
            sb.Append($"\nLive fixed radars ({FixedRadarSite.All.Count}):");
            foreach (var fr in FixedRadarSite.All)
            {
                if (!GodotObject.IsInstanceValid(fr)) continue;
                sb.Append($"\n  {fr.Site?.Name ?? fr.Name}: elev {fr.AntennaElevationM:0} m, {(fr.IsOperational ? "ONLINE" : "BLIND")}, scans {fr.Scans}");
            }
        }
        return sb.ToString();
    }
}
