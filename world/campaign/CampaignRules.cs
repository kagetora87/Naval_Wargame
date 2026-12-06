using Godot;
using NavalWargame.Ships.Logistics;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.World.Campaign;

/// <summary>
/// Dual-mode theater campaign pacing:
///   - <see cref="CompressedOperational"/>: accelerated reload, repair, and orbital windows for 1–6 hour sessions.
///   - <see cref="RealisticTraining"/>: 1:1 real-world hours/days persisted across multi-day chained sorties.
/// </summary>
public enum CampaignMode
{
    CompressedOperational,
    RealisticTraining,
}

/// <summary>
/// Dual-mode campaign pacing and inter-sortie persistence rules.
/// File: `res://world/campaign/campaign_rules.tres` (live-editable on the F1 Tuning screen).
/// </summary>
[GlobalClass]
public partial class CampaignRules : Resource, IReadout
{
    public const string Path = "res://world/campaign/campaign_rules.tres";

    /// <summary>Name shown on the Tuning screen (F1).</summary>
    [Export] public string DisplayName = "Campaign · Dual-Mode Persistence";

    [ExportGroup("Dual-Mode Pacing")]
    /// <summary>Active campaign timeline mode (CompressedOperational vs RealisticTraining).</summary>
    [Export] public CampaignMode Mode = CampaignMode.CompressedOperational;

    /// <summary>Logistics, reload, repair, and orbital timer multiplier in CompressedOperational mode (x). Estimate (0.15 = ~6.7x faster).</summary>
    [Export(PropertyHint.Range, "0.02,1.0,0.01")] public float CompressedTimeScale = 0.15f;

    /// <summary>Logistics, reload, repair, and orbital timer multiplier in RealisticTraining mode (x). Published (1.0 = 1:1 real-world).</summary>
    [Export(PropertyHint.Range, "0.25,2.0,0.05")] public float RealisticTimeScale = 1.0f;

    [ExportGroup("Between-Sortie Simulation")]
    /// <summary>Default inter-sortie gap advanced when transitioning between chained sorties (h). Estimate (12 h).</summary>
    [Export(PropertyHint.Range, "1,72,1")] public float DefaultSortieGapHours = 12f;

    /// <summary>Base hull section HP restored per realistic hour at an intact Shipyard between sorties (1/h). Estimate (80 HP/h).</summary>
    [Export(PropertyHint.Range, "10,1000,10")] public float BetweenSortieShipyardHpPerHour = 80f;

    /// <summary>Base hours required per VLS cell reloaded onto a docked ship between sorties in RealisticTraining mode (h). Estimate (1.5 h).</summary>
    [Export(PropertyHint.Range, "0.1,12,0.1")] public float BetweenSortieVlsHoursPerCell = 1.5f;

    /// <summary>Base fuel tonnage replenished per hour at intact Depot and Pier sites between sorties (t/h). Estimate (120 t/h).</summary>
    [Export(PropertyHint.Range, "10,1000,10")] public float BetweenSortieDepotFuelTonsPerHour = 120f;

    private static CampaignRules _loaded;
    private static CampaignRules _override;

    public static bool HasOverride => _override != null;
    public static void SetOverride(CampaignRules rules) => _override = rules;

    public static CampaignRules Load()
    {
        if (_override != null) return _override;
        if (_loaded != null) return _loaded;
        _loaded = ResourceLoader.Exists(Path) ? ResourceLoader.Load<CampaignRules>(Path) : null;
        return _loaded ??= new CampaignRules();
    }

    /// <summary>Effective timer scale for the currently selected <see cref="Mode"/>.</summary>
    public float EffectiveTimeScale => Mathf.Max(
        Mode == CampaignMode.CompressedOperational ? CompressedTimeScale : RealisticTimeScale,
        0.005f);

    /// <summary>Spec-compatible alias for <see cref="EffectiveTimeScale"/>.</summary>
    public float LogisticsTimeScale => EffectiveTimeScale;

    /// <summary>Synchronizes <see cref="LogisticsRules.LogisticsTimeScale"/> with <see cref="EffectiveTimeScale"/>.</summary>
    public void ApplyToLogistics()
    {
        LogisticsRules.Load().LogisticsTimeScale = EffectiveTimeScale;
    }

    public string Readout()
    {
        float effRepair = BetweenSortieShipyardHpPerHour / EffectiveTimeScale;
        float effVlsHrs = BetweenSortieVlsHoursPerCell * EffectiveTimeScale;
        return
            $"Campaign mode: {Mode} (time scale x{EffectiveTimeScale:0.##}; Compressed x{CompressedTimeScale:0.##} / Realistic x{RealisticTimeScale:0.##}).\n" +
            $"Between-sortie gap ({DefaultSortieGapHours:0} h default): Shipyard {effRepair:0} HP/h · Docked VLS reload {effVlsHrs:0.##} h/cell · Depot fuel +{BetweenSortieDepotFuelTonsPerHour / EffectiveTimeScale:0} t/h.";
    }
}
