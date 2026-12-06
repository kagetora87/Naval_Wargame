using System.Text;
using Godot;

namespace NavalWargame.Weapons.Damage.Rules;

/// <summary>
/// Shared tuning rules for Kill-Web Phase 4 (Fight-Hurt Ship Systems): shared Electrical Power &amp;
/// Chilled Water load-shedding, Priority-Policy Repair Lockers, Magazine Boundary Cooling / Cook-Off,
/// and List/Trim combat penalties.
/// File: <c>res://weapons/damage/rules/fight_hurt_rules.tres</c> (Tuning screen, F1).
/// Backward compatibility: <see cref="Enabled"/> defaults to <c>false</c>.
/// </summary>
[GlobalClass]
public partial class FightHurtRules : Resource, IReadout
{
    public const string DefaultPath = "res://weapons/damage/rules/fight_hurt_rules.tres";

    /// <summary>Name shown on the Tuning screen (F1).</summary>
    [Export] public string DisplayName = "Fight-Hurt · Power, CW & Priority DC";

    /// <summary>Opt-in gate: when false, ships use legacy damage control and full ship services (backward-compatible default).</summary>
    [Export] public bool Enabled = false;

    [ExportGroup("Power & Chilled Water")]
    /// <summary>Share (0-1) of intact ship electrical power required by SPY / primary search radar at full power. Estimate.</summary>
    [Export(PropertyHint.Range, "0.05,0.8,0.05")] public float SpyRadarPowerShare = 0.35f;
    /// <summary>Share (0-1) of intact ship electrical power required by VLS launch/control at full cadence. Estimate.</summary>
    [Export(PropertyHint.Range, "0.05,0.6,0.05")] public float VlsPowerShare = 0.20f;
    /// <summary>Share (0-1) of intact ship electrical power required by AECM jammer. Estimate.</summary>
    [Export(PropertyHint.Range, "0.05,0.5,0.05")] public float AecmPowerShare = 0.15f;
    /// <summary>Share (0-1) of intact ship electrical power required by propulsion auxiliaries. Estimate.</summary>
    [Export(PropertyHint.Range, "0.05,0.8,0.05")] public float PropulsionAuxPowerShare = 0.30f;
    /// <summary>Share (0-1) of intact chilled-water capacity required by SPY / primary radar at full power. Estimate.</summary>
    [Export(PropertyHint.Range, "0.1,0.9,0.05")] public float SpyRadarCwShare = 0.45f;
    /// <summary>Share (0-1) of intact chilled-water capacity required by AECM jammer. Estimate.</summary>
    [Export(PropertyHint.Range, "0.05,0.6,0.05")] public float AecmCwShare = 0.30f;
    /// <summary>Share (0-1) of intact chilled-water capacity required by VLS/combat electronics. Estimate.</summary>
    [Export(PropertyHint.Range, "0.05,0.6,0.05")] public float VlsCwShare = 0.25f;
    /// <summary>Reduced radar power factor (0-1) cap under MobilityFirst load-shedding when power/CW is constrained. Estimate.</summary>
    [Export(PropertyHint.Range, "0.2,0.9,0.05")] public float MobilityFirstRadarCap = 0.55f;
    /// <summary>Minimum service allocation (0-1) required to keep AECM jammer online; below this it is shed. Estimate.</summary>
    [Export(PropertyHint.Range, "0.1,0.95,0.05")] public float AecmMinServiceShare = 0.45f;
    /// <summary>Minimum VLS cadence factor (0-1) while any power remains online. Estimate.</summary>
    [Export(PropertyHint.Range, "0.1,0.9,0.05")] public float MinVlsCadenceFactor = 0.35f;

    [ExportGroup("Repair Lockers")]
    /// <summary>Default Repair Locker count for destroyer/cruiser classes (DDG-51). Estimate.</summary>
    [Export(PropertyHint.Range, "1,8,1")] public int DefaultDdgLockers = 3;
    /// <summary>Default Repair Locker count for littoral combat ship / frigate classes (LCS-2). Estimate.</summary>
    [Export(PropertyHint.Range, "1,6,1")] public int DefaultLcsLockers = 2;
    /// <summary>Default Repair Locker count for submarine classes (SSN). Estimate.</summary>
    [Export(PropertyHint.Range, "1,6,1")] public int DefaultSubLockers = 2;

    [ExportGroup("Magazine Boundary Cooling & Cook-Off")]
    /// <summary>Fire intensity (0-1) in a magazine section or adjacent section above which magazine heat accumulates. Estimate.</summary>
    [Export(PropertyHint.Range, "0.05,0.9,0.05")] public float CookOffFireThreshold = 0.30f;
    /// <summary>Rate (1/s) at which MagazineHeat01 rises when exposed to fire without boundary cooling. Estimate.</summary>
    [Export(PropertyHint.Range, "0.002,0.1,0.002")] public float HeatRisePerSec = 0.015f;
    /// <summary>Rate (1/s) at which an assigned Repair Locker cools MagazineHeat01 via boundary cooling. Estimate.</summary>
    [Export(PropertyHint.Range, "0.005,0.2,0.005")] public float BoundaryCoolRatePerSec = 0.040f;
    /// <summary>Passive cooling rate (1/s) when no local or adjacent fire exceeds CookOffFireThreshold. Estimate.</summary>
    [Export(PropertyHint.Range, "0.001,0.05,0.001")] public float PassiveCoolRatePerSec = 0.006f;
    /// <summary>Catastrophic secondary detonation damage (HP) dealt to the cooking-off magazine section. Estimate.</summary>
    [Export(PropertyHint.Range, "100,2000,25")] public float CookOffSectionDamageHp = 450f;
    /// <summary>Secondary detonation blast damage (HP) dealt to sections immediately adjacent to a magazine cook-off. Estimate.</summary>
    [Export(PropertyHint.Range, "50,1000,25")] public float CookOffAdjacentDamageHp = 220f;

    [ExportGroup("List & Trim Penalties")]
    /// <summary>Maximum damage/flooding heel angle (deg) at full reserve-buoyancy flooding asymmetry. Estimate.</summary>
    [Export(PropertyHint.Range, "5,35,1")] public float MaxDamageListDeg = 18f;
    /// <summary>List angle (deg) above which the flight deck is locked (blocks helo launch/recovery). Real-world ~8 deg. Estimate.</summary>
    [Export(PropertyHint.Range, "3,20,0.5")] public float FlightDeckMaxListDeg = 8f;
    /// <summary>List angle (deg) above which naval gun accuracy and radar horizon degrade. Estimate.</summary>
    [Export(PropertyHint.Range, "5,25,0.5")] public float GunMaxListDeg = 12f;
    /// <summary>Gun spread multiplier (x) when list exceeds GunMaxListDeg. Estimate.</summary>
    [Export(PropertyHint.Range, "1.1,4.0,0.1")] public float GunListSpreadMultiplier = 1.8f;
    /// <summary>Maximum radar power/horizon penalty (0-1) when list exceeds GunMaxListDeg. Estimate.</summary>
    [Export(PropertyHint.Range, "0,0.7,0.05")] public float RadarListPenalty = 0.25f;

    private static FightHurtRules _cached;
    private static FightHurtRules _override;

    /// <summary>Returns the active Fight-Hurt rules (test override if set, else loaded from <see cref="DefaultPath"/>).</summary>
    public static FightHurtRules Load()
    {
        if (_override != null) return _override;
        if (_cached != null) return _cached;
        _cached = ResourceLoader.Exists(DefaultPath)
            ? ResourceLoader.Load<FightHurtRules>(DefaultPath)
            : new FightHurtRules();
        return _cached;
    }

    /// <summary>Test/scenario helper: temporarily swaps the active <see cref="FightHurtRules"/> instance (pass null to restore).</summary>
    public static void SetOverride(FightHurtRules rules) => _override = rules;

    public string Readout()
    {
        var sb = new StringBuilder();
        sb.Append($"Fight-Hurt system: {(Enabled ? "ACTIVE" : "OFF (backward-compatible default)")}.\n");
        sb.Append($"Lockers: DDG={DefaultDdgLockers}, LCS={DefaultLcsLockers}, SSN={DefaultSubLockers} · ");
        sb.Append($"Power demand: SPY {SpyRadarPowerShare * 100f:0}% / Prop {PropulsionAuxPowerShare * 100f:0}% / VLS {VlsPowerShare * 100f:0}% / AECM {AecmPowerShare * 100f:0}%.\n");
        float cookTime = HeatRisePerSec > 1e-4f ? 1f / HeatRisePerSec : 999f;
        sb.Append($"Magazine cook-off: fire >= {CookOffFireThreshold * 100f:0}% -> {cookTime:0} s unattended ({CookOffSectionDamageHp:0} HP), ");
        sb.Append($"boundary cool {BoundaryCoolRatePerSec * 100f:0.#}%/s.\n");
        sb.Append($"List limits: Flight Deck locked > {FlightDeckMaxListDeg:0.#}°, Gun/Radar degraded > {GunMaxListDeg:0.#}° (x{GunListSpreadMultiplier:0.#} spread).");
        return sb.ToString();
    }
}
