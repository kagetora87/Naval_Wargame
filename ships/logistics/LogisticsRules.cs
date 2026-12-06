using System.Collections.Generic;
using System.Text;
using Godot;
using NavalWargame.Weapons.Damage.Rules;
using NavalWargame.World.Theater;

namespace NavalWargame.Ships.Logistics;

/// <summary>
/// Shared tuning rules for Theater Campaign Phase 1: Operational TheaterSite COGs, speed-cubed ship
/// fuel endurance, CLF UNREP replenishment, and Pier/Shipyard VLS reload &amp; hull repair.
/// File: <c>res://ships/logistics/logistics_rules.tres</c> (Tuning screen, F1).
/// Backward compatibility: <see cref="EnforceFuelAndAmmo"/> defaults to <c>false</c>.
/// </summary>
[GlobalClass]
public partial class LogisticsRules : Resource, IReadout
{
    public const string Path = "res://ships/logistics/logistics_rules.tres";

    /// <summary>Name shown on the Tuning screen (F1).</summary>
    [Export] public string DisplayName = "Logistics · Sites, Fuel & UNREP";

    [ExportGroup("Enforcement & Time Scale")]
    /// <summary>Opt-in Phase 1 gate: when true, ships burn fuel and cap speed to 0 kn when tanks run dry (off by default).</summary>
    [Export] public bool EnforceFuelAndAmmo = false;
    /// <summary>Multiplier (x) applied to UNREP, VLS reload, and shipyard repair durations (0.1 = 10x compressed pace, 1.0 = realistic pace). Estimate.</summary>
    [Export(PropertyHint.Range, "0.01,5,0.01")] public float LogisticsTimeScale = 1.0f;

    [ExportGroup("Operational Sites")]
    /// <summary>Blast damage radius (m) around a procedural TheaterSite center within which detonations damage the site and proportional stored stocks. Estimate.</summary>
    [Export(PropertyHint.Range, "50,2000,25")] public float SiteRadiusM = 300f;
    /// <summary>Site HP lost per unit of Explosion.Size at ground zero (HP). Estimate.</summary>
    [Export(PropertyHint.Range, "10,1000,10")] public float SiteBlastDamageScale = 250f;
    /// <summary>Share (0-1) of island Pier and Missile site reload throughput lost when the feeding road-connected Depot is destroyed. Estimate.</summary>
    [Export(PropertyHint.Range, "0,1,0.05")] public float DepotLossPenalty = 0.75f;
    /// <summary>Minimum Operational01 threshold (0-1) required for a Pier, Shipyard, or Depot to remain operational. Estimate.</summary>
    [Export(PropertyHint.Range, "0.05,0.6,0.05")] public float SiteMinOperational = 0.25f;
    /// <summary>Structural hit points of a Base site (HP). Placeholder.</summary>
    [Export(PropertyHint.Range, "100,10000,100")] public float DefaultBaseHp = 2000f;
    /// <summary>Structural hit points of a Harbour site (HP). Placeholder.</summary>
    [Export(PropertyHint.Range, "100,10000,100")] public float DefaultHarbourHp = 1800f;
    /// <summary>Structural hit points of a Depot site (HP). Placeholder.</summary>
    [Export(PropertyHint.Range, "100,10000,100")] public float DefaultDepotHp = 1200f;
    /// <summary>Structural hit points of a Shipyard site (HP). Placeholder.</summary>
    [Export(PropertyHint.Range, "100,10000,100")] public float DefaultShipyardHp = 2200f;
    /// <summary>Structural hit points of a Pier site (HP). Placeholder.</summary>
    [Export(PropertyHint.Range, "100,10000,100")] public float DefaultPierHp = 1000f;
    /// <summary>Structural hit points of a Radar site (HP). Placeholder.</summary>
    [Export(PropertyHint.Range, "100,10000,100")] public float DefaultRadarHp = 500f;
    /// <summary>Structural hit points of a Missile battery site (HP). Placeholder.</summary>
    [Export(PropertyHint.Range, "100,10000,100")] public float DefaultMissileSiteHp = 700f;
    /// <summary>Initial fuel stock held at a friendly Depot site (t). Estimate.</summary>
    [Export(PropertyHint.Range, "0,50000,250")] public float DefaultDepotFuelTons = 12000f;
    /// <summary>Initial fuel stock held at a friendly Pier, Harbour, or Shipyard site (t). Estimate.</summary>
    [Export(PropertyHint.Range, "0,20000,100")] public float DefaultPierFuelTons = 4000f;
    /// <summary>Initial SM-6 cells stocked at a friendly Depot site. Estimate.</summary>
    [Export(PropertyHint.Range, "0,500,4")] public int DefaultDepotSm6 = 96;
    /// <summary>Initial NSM missiles stocked at a friendly Depot site. Estimate.</summary>
    [Export(PropertyHint.Range, "0,500,4")] public int DefaultDepotNsm = 48;
    /// <summary>Initial Tomahawk missiles stocked at a friendly Depot site. Estimate.</summary>
    [Export(PropertyHint.Range, "0,500,4")] public int DefaultDepotTomahawk = 48;
    /// <summary>Initial heavyweight torpedoes stocked at a friendly Depot site. Estimate.</summary>
    [Export(PropertyHint.Range, "0,200,2")] public int DefaultDepotTorpedo = 32;
    /// <summary>Initial SM-6 cells stocked at a friendly Pier or Shipyard site. Estimate.</summary>
    [Export(PropertyHint.Range, "0,300,4")] public int DefaultPierSm6 = 48;
    /// <summary>Initial NSM missiles stocked at a friendly Pier or Shipyard site. Estimate.</summary>
    [Export(PropertyHint.Range, "0,200,2")] public int DefaultPierNsm = 16;
    /// <summary>Initial Tomahawk missiles stocked at a friendly Pier or Shipyard site. Estimate.</summary>
    [Export(PropertyHint.Range, "0,200,2")] public int DefaultPierTomahawk = 16;
    /// <summary>Initial heavyweight torpedoes stocked at a friendly Pier or Shipyard site. Estimate.</summary>
    [Export(PropertyHint.Range, "0,100,2")] public int DefaultPierTorpedo = 8;
    /// <summary>Simultaneous ship repair slots at a friendly Shipyard site. Estimate.</summary>
    [Export(PropertyHint.Range, "1,6,1")] public int DefaultShipyardRepairSlots = 2;

    [ExportGroup("Fuel Endurance")]
    /// <summary>DDG-51 usable fuel tank capacity (t). Published (~1,400 t F-76).</summary>
    [Export(PropertyHint.Range, "100,5000,50")] public float DdgMaxFuelTons = 1400f;
    /// <summary>DDG-51 economical cruise reference speed (kn). Estimate.</summary>
    [Export(PropertyHint.Range, "8,25,1")] public float DdgCruiseKnots = 15f;
    /// <summary>DDG-51 propulsion fuel burn at CruiseKnots (t/h). Estimate (gives ~4,400 nm @ 20 kn).</summary>
    [Export(PropertyHint.Range, "0.2,15,0.1")] public float DdgCruiseBurnTonsPerHour = 2.8f;
    /// <summary>DDG-51 hotel/auxiliary electrical fuel burn at all speeds (t/h). Estimate.</summary>
    [Export(PropertyHint.Range, "0.05,5,0.05")] public float DdgHotelLoadTonsPerHour = 0.50f;
    /// <summary>LCS-2 usable fuel tank capacity (t). Estimate (~500 t).</summary>
    [Export(PropertyHint.Range, "50,3000,25")] public float LcsMaxFuelTons = 500f;
    /// <summary>LCS-2 economical cruise reference speed (kn). Published (~14 kn).</summary>
    [Export(PropertyHint.Range, "8,25,1")] public float LcsCruiseKnots = 14f;
    /// <summary>LCS-2 propulsion fuel burn at CruiseKnots (t/h). Estimate (~4,200 nm @ 14 kn).</summary>
    [Export(PropertyHint.Range, "0.2,10,0.1")] public float LcsCruiseBurnTonsPerHour = 1.4f;
    /// <summary>LCS-2 hotel/auxiliary electrical fuel burn at all speeds (t/h). Estimate.</summary>
    [Export(PropertyHint.Range, "0.05,3,0.05")] public float LcsHotelLoadTonsPerHour = 0.25f;
    /// <summary>CLF oiler/ammo ship own bunker fuel capacity (t). Estimate.</summary>
    [Export(PropertyHint.Range, "500,8000,100")] public float ClfMaxFuelTons = 2200f;
    /// <summary>CLF ship economical cruise speed (kn). Estimate.</summary>
    [Export(PropertyHint.Range, "8,22,1")] public float ClfCruiseKnots = 16f;
    /// <summary>CLF ship propulsion fuel burn at CruiseKnots (t/h). Estimate.</summary>
    [Export(PropertyHint.Range, "0.5,12,0.1")] public float ClfCruiseBurnTonsPerHour = 2.4f;
    /// <summary>CLF ship hotel/auxiliary fuel burn (t/h). Estimate.</summary>
    [Export(PropertyHint.Range, "0.05,5,0.05")] public float ClfHotelLoadTonsPerHour = 0.45f;
    /// <summary>Default T-AO cargo fuel capacity carried for UNREP transfer (t). Published (~18,000 t F-76/JP-5).</summary>
    [Export(PropertyHint.Range, "1000,40000,500")] public float ClfCargoFuelTons = 18000f;
    /// <summary>Generic surface warship fuel tank capacity (t). Placeholder.</summary>
    [Export(PropertyHint.Range, "50,5000,50")] public float DefaultMaxFuelTons = 1000f;
    /// <summary>Generic surface warship economical cruise speed (kn). Placeholder.</summary>
    [Export(PropertyHint.Range, "8,25,1")] public float DefaultCruiseKnots = 15f;
    /// <summary>Generic surface warship propulsion fuel burn at CruiseKnots (t/h). Placeholder.</summary>
    [Export(PropertyHint.Range, "0.2,15,0.1")] public float DefaultCruiseBurnTonsPerHour = 2.2f;
    /// <summary>Generic surface warship hotel/auxiliary fuel burn (t/h). Placeholder.</summary>
    [Export(PropertyHint.Range, "0.05,5,0.05")] public float DefaultHotelLoadTonsPerHour = 0.40f;

    [ExportGroup("CLF UNREP")]
    /// <summary>Maximum ship-to-ship horizontal center distance for rig connection (m). Published (~120 m spanwire).</summary>
    [Export(PropertyHint.Range, "40,300,5")] public float UnrepMaxDistanceM = 120f;
    /// <summary>Maximum heading difference between receiver and CLF ship during UNREP (deg). Estimate.</summary>
    [Export(PropertyHint.Range, "2,30,1")] public float UnrepMaxHeadingDiffDeg = 10f;
    /// <summary>Minimum underway speed for UNREP station-keeping (kn). Published (8 kn).</summary>
    [Export(PropertyHint.Range, "4,14,0.5")] public float UnrepMinSpeedKn = 8f;
    /// <summary>Maximum underway speed for UNREP station-keeping (kn). Published (14 kn).</summary>
    [Export(PropertyHint.Range, "10,22,0.5")] public float UnrepMaxSpeedKn = 14f;
    /// <summary>Maximum Sea State (0-9) allowing UNREP rig hookup. Estimate (Sea State 5).</summary>
    [Export(PropertyHint.Range, "1,9,1")] public int UnrepMaxSeaState = 5;
    /// <summary>Turn rate above which an active UNREP rig parts immediately (deg/s). Estimate.</summary>
    [Export(PropertyHint.Range, "0.2,10,0.05")] public float UnrepBreakTurnRateDegPerSec = 0.70f;
    /// <summary>Base fuel pumping rate during UNREP before LogisticsTimeScale (t/min). Estimate.</summary>
    [Export(PropertyHint.Range, "0.5,60,0.5")] public float FuelTransferTonsPerMin = 10f;
    /// <summary>Base interval between non-VLS store/decoy/gun replenishment ticks before LogisticsTimeScale (s). Estimate.</summary>
    [Export(PropertyHint.Range, "0.5,60,0.5")] public float StoresReloadIntervalSec = 4f;
    /// <summary>Radar cross-section multiplier (x) applied to both ships while an UNREP rig is connected. Estimate.</summary>
    [Export(PropertyHint.Range, "1,4,0.1")] public float UnrepRadarRcsMultiplier = 1.6f;
    /// <summary>Extra broadband acoustic noise (dB) radiated by pumping/winches while UNREP is connected. Estimate.</summary>
    [Export(PropertyHint.Range, "0,20,0.5")] public float UnrepAcousticNoiseDbBonus = 6f;

    [ExportGroup("Pier VLS Reload & Shipyard Repair")]
    /// <summary>Maximum mooring distance from a Pier or Shipyard berth for VLS reload and repair (m). Estimate.</summary>
    [Export(PropertyHint.Range, "100,1200,25")] public float PierDockRadiusM = 400f;
    /// <summary>Maximum ship speed considered moored alongside a Pier or Shipyard (kn). Estimate.</summary>
    [Export(PropertyHint.Range, "1,12,0.5")] public float PierMaxDockSpeedKn = 5f;
    /// <summary>Base time to crane-load one VLS cell (SM-6 / NSM / Tomahawk / Torpedo) at a Pier before LogisticsTimeScale (s). Estimate.</summary>
    [Export(PropertyHint.Range, "5,1800,5")] public float VlsReloadSecondsPerCell = 60f;
    /// <summary>Base hull section HP restored per second by a Shipyard repair slot before LogisticsTimeScale (HP/s). Estimate.</summary>
    [Export(PropertyHint.Range, "0.5,100,0.5")] public float ShipyardRepairHpPerSec = 10f;

    private static LogisticsRules _cached;
    private static LogisticsRules _override;

    /// <summary>Returns the active logistics rules (test override if set, else loaded from <see cref="Path"/>).</summary>
    public static LogisticsRules Load()
    {
        if (_override != null) return _override;
        if (_cached != null) return _cached;
        _cached = ResourceLoader.Exists(Path)
            ? ResourceLoader.Load<LogisticsRules>(Path)
            : new LogisticsRules();
        return _cached;
    }

    public static bool HasOverride => _override != null;

    /// <summary>Test/scenario helper: temporarily swaps the active <see cref="LogisticsRules"/> instance (pass null to restore).</summary>
    public static void SetOverride(LogisticsRules rules) => _override = rules;

    public string Readout()
    {
        var sb = new StringBuilder();
        sb.Append($"Logistics gate: {(EnforceFuelAndAmmo ? "ACTIVE" : "OFF (backward-compatible default)")} · ");
        sb.Append($"TimeScale x{LogisticsTimeScale:0.##}.\n");

        var ddg = new FuelState
        {
            FuelTons = DdgMaxFuelTons, MaxFuelTons = DdgMaxFuelTons,
            CruiseKnots = DdgCruiseKnots, CruiseBurnTonsPerHour = DdgCruiseBurnTonsPerHour,
            HotelLoadTonsPerHour = DdgHotelLoadTonsPerHour,
        };
        var lcs = new FuelState
        {
            FuelTons = LcsMaxFuelTons, MaxFuelTons = LcsMaxFuelTons,
            CruiseKnots = LcsCruiseKnots, CruiseBurnTonsPerHour = LcsCruiseBurnTonsPerHour,
            HotelLoadTonsPerHour = LcsHotelLoadTonsPerHour,
        };
        sb.Append($"DDG-51 ({DdgMaxFuelTons:0} t): {ddg.CruiseKnots:0} kn burns {ddg.BurnRateTonsPerHour(ddg.CruiseKnots):0.0} t/h ({ddg.RangeRemainingNm(ddg.CruiseKnots):0} nm), ");
        sb.Append($"30 kn burns {ddg.BurnRateTonsPerHour(30f):0.0} t/h ({ddg.RangeRemainingNm(30f):0} nm).\n");
        sb.Append($"LCS-2 ({LcsMaxFuelTons:0} t): {lcs.CruiseKnots:0} kn burns {lcs.BurnRateTonsPerHour(lcs.CruiseKnots):0.0} t/h ({lcs.RangeRemainingNm(lcs.CruiseKnots):0} nm), ");
        sb.Append($"40 kn burns {lcs.BurnRateTonsPerHour(40f):0.0} t/h ({lcs.RangeRemainingNm(40f):0} nm).\n");

        float effFuelRate = FuelTransferTonsPerMin / Mathf.Max(LogisticsTimeScale, 0.001f);
        float effCellSec = VlsReloadSecondsPerCell * LogisticsTimeScale;
        sb.Append($"UNREP: ≤ {UnrepMaxDistanceM:0} m, ±{UnrepMaxHeadingDiffDeg:0}°, {UnrepMinSpeedKn:0}–{UnrepMaxSpeedKn:0} kn, SS ≤ {UnrepMaxSeaState}, ");
        sb.Append($"{effFuelRate:0.#} t/min (RCS x{UnrepRadarRcsMultiplier:0.#}, +{UnrepAcousticNoiseDbBonus:0.#} dB).\n");
        sb.Append($"Pier/Shipyard: dock ≤ {PierDockRadiusM:0} m, VLS reload {effCellSec:0.#} s/cell, depot-loss penalty −{DepotLossPenalty * 100f:0}%, ");
        sb.Append($"shipyard {ShipyardRepairHpPerSec / Mathf.Max(LogisticsTimeScale, 0.001f):0.#} HP/s.");

        var reg = TheaterSiteRegistry.Current;
        if (reg != null && reg.Sites.Count > 0)
        {
            sb.Append($"\nSites ({reg.Sites.Count}):");
            foreach (var s in reg.Sites)
                sb.Append($"\n  {s.Name} (Side {s.Side}): {s.Operational01 * 100f:0}% HP, fuel {s.FuelTons:0} t, SM-6 {s.VlsStocks.Sm6}, NSM {s.VlsStocks.Nsm}");
        }

        var ships = new List<Ship>();
        foreach (var sh in Ship.All)
            if (GodotObject.IsInstanceValid(sh) && sh.IsInsideTree() && !sh.Sunk && sh.Fuel != null)
                ships.Add(sh);
        if (ships.Count > 0)
        {
            sb.Append("\nLive units:");
            foreach (var sh in ships)
            {
                string fuelStr = sh.Fuel.IsNuclear
                    ? "NUCLEAR"
                    : $"{sh.Fuel.FuelFraction01 * 100f:0}% ({sh.Fuel.FuelTons:0}/{sh.Fuel.MaxFuelTons:0} t, {sh.Fuel.RangeRemainingNm(sh.Fuel.CruiseKnots):0} nm @ {sh.Fuel.CruiseKnots:0} kn)";
                string unrepStr = sh.Unrep != null ? sh.Unrep.StatusSummary : "";
                sb.Append($"\n  {sh.Name}: {fuelStr}{(unrepStr.Length > 0 ? " · " + unrepStr : "")}");
            }
        }
        return sb.ToString();
    }
}
