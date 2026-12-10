using System.Text;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Ships.Readiness;

/// <summary>
/// Shared tuning rules for the PESTO Fleet Readiness &amp; CASREP system (Personnel, Equipment, Supply,
/// Training, Ordnance). Registered in the F1 Tuning screen (<c>res://ships/readiness/pesto_rules.tres</c>).
/// Backward compatibility: <see cref="Enabled"/> defaults to <c>false</c>.
/// </summary>
[GlobalClass]
public partial class PestoRules : Resource, IReadout
{
    public const string DefaultPath = "res://ships/readiness/pesto_rules.tres";

    /// <summary>Name shown on the Tuning screen (F1).</summary>
    [Export] public string DisplayName = "PESTO · Fleet Readiness & CASREPs";

    /// <summary>Opt-in gate: when false, readiness modifiers are neutral (1.0) and UI displays PESTO DISABLED.</summary>
    [Export] public bool Enabled = false;

    [ExportGroup("C-Rating Thresholds")]
    /// <summary>Minimum score (0-1) for C1 (Full Readiness).</summary>
    [Export(PropertyHint.Range, "0.75,0.98,0.01")] public float C1Threshold = 0.85f;
    /// <summary>Minimum score (0-1) for C2 (Substantial Readiness).</summary>
    [Export(PropertyHint.Range, "0.55,0.84,0.01")] public float C2Threshold = 0.70f;
    /// <summary>Minimum score (0-1) for C3 (Limited Readiness); below this is C4 (Severe).</summary>
    [Export(PropertyHint.Range, "0.30,0.69,0.01")] public float C3Threshold = 0.50f;

    [ExportGroup("Procedural Fleet Readiness")]
    /// <summary>When true, ships without explicit scenario profiles generate realistic readiness &amp; pre-existing CASREPs on spawn.</summary>
    [Export] public bool GeneratePreExistingCasreps = true;
    /// <summary>Probability (0-1) a ship spawns with at least one pre-existing Cat 2/3 CASREP.</summary>
    [Export(PropertyHint.Range, "0.0,1.0,0.05")] public float ShipCasrepChance = 0.65f;
    /// <summary>Baseline Blue fleet average readiness (0-1) for procedural profiles.</summary>
    [Export(PropertyHint.Range, "0.50,0.98,0.02")] public float BlueBaselineReadiness = 0.84f;
    /// <summary>Baseline OPFOR fleet average readiness (0-1) for procedural profiles.</summary>
    [Export(PropertyHint.Range, "0.45,0.98,0.02")] public float RedBaselineReadiness = 0.80f;

    [ExportGroup("Gameplay Performance Scaling")]
    /// <summary>Minimum DC efficiency multiplier (fire/flood/repair rate) at 0% effective MOB-D readiness.</summary>
    [Export(PropertyHint.Range, "0.25,0.90,0.05")] public float MinDcEfficiency = 0.45f;
    /// <summary>Maximum DC efficiency multiplier at 100% effective MOB-D readiness.</summary>
    [Export(PropertyHint.Range, "1.00,1.35,0.05")] public float MaxDcEfficiency = 1.15f;
    /// <summary>Minimum AW weapon/VLS cadence multiplier at 0% effective AW readiness.</summary>
    [Export(PropertyHint.Range, "0.35,0.95,0.05")] public float MinAwCadence = 0.55f;
    /// <summary>Maximum naval gun dispersion multiplier (&gt;=1.0) at 0% effective SUW readiness.</summary>
    [Export(PropertyHint.Range, "1.05,2.50,0.05")] public float MaxSuwGunSpread = 1.65f;
    /// <summary>Minimum sonar/USW performance multiplier at 0% effective USW readiness.</summary>
    [Export(PropertyHint.Range, "0.40,0.95,0.05")] public float MinUswPerformance = 0.60f;
    /// <summary>Minimum EW/ESM performance multiplier at 0% effective EW readiness.</summary>
    [Export(PropertyHint.Range, "0.40,0.95,0.05")] public float MinEwPerformance = 0.60f;
    /// <summary>Minimum handling/turn responsiveness multiplier at 0% effective MOB-N readiness.</summary>
    [Export(PropertyHint.Range, "0.50,0.95,0.05")] public float MinMobNHandling = 0.72f;

    [ExportGroup("CASREP Lifecycle & Logistics (Phase 2)")]
    /// <summary>Time compression factor for underway/port CASREP repairs (60 = 1 game-minute advances 1 repair-hour).</summary>
    [Export(PropertyHint.Range, "1.0,300.0,5.0")] public float RepairTimeScale = 60f;
    /// <summary>Repair speed multiplier when a commander prioritizes a specific CASREP.</summary>
    [Export(PropertyHint.Range, "1.1,2.5,0.1")] public float PriorityRepairBonus = 1.5f;
    /// <summary>Seconds alongside a CLF ship (T-AKE/T-AO) or moored at Pier to deliver one CASREP replacement part.</summary>
    [Export(PropertyHint.Range, "2.0,60.0,1.0")] public float UnrepPartsDeliverySec = 10f;
    /// <summary>COSAL / spares restoration rate (0-1 per game-minute) while receiving UNREP or moored at Pier.</summary>
    [Export(PropertyHint.Range, "0.02,1.0,0.02")] public float SparesRestorePerMin = 0.25f;
    /// <summary>Personnel Fit/Fill restoration rate (0-1 per game-minute) while moored at a friendly Pier/Base/Shipyard.</summary>
    [Export(PropertyHint.Range, "0.02,1.0,0.02")] public float PortPersonnelRestorePerMin = 0.20f;

    [ExportGroup("Underway Wear & Campaign Evolution (Phase 3)")]
    /// <summary>When true, high-tempo operations (flank speed / combat stress) can trigger underway material CASREPs.</summary>
    [Export] public bool EnableUnderwayFailures = true;
    /// <summary>Base probability per operational hour of an underway casualty at nominal tempo (scaled by E and MOB-E).</summary>
    [Export(PropertyHint.Range, "0.0,0.20,0.005")] public float UnderwayFailureBaseRatePerHour = 0.015f;
    /// <summary>Minimum cooldown (seconds) between random underway failures on the same ship.</summary>
    [Export(PropertyHint.Range, "30.0,1800.0,30.0")] public float UnderwayFailureCooldownSec = 600f;
    /// <summary>When true, Mission Area Training (T) evolves across campaign sorties based on ops and personnel fit.</summary>
    [Export] public bool EnableTrainingEvolution = true;
    /// <summary>Training proficiency gain (0-1) per completed combat sortie / drill cycle for applicable areas.</summary>
    [Export(PropertyHint.Range, "0.0,0.10,0.005")] public float TrainingGainPerSortie = 0.03f;

    private static PestoRules _cached;
    private static PestoRules _override;

    /// <summary>Returns the active PESTO rules (test override if set, else loaded from <see cref="DefaultPath"/>).</summary>
    public static PestoRules Load()
    {
        if (_override != null) return _override;
        if (_cached != null) return _cached;
        _cached = ResourceLoader.Exists(DefaultPath)
            ? ResourceLoader.Load<PestoRules>(DefaultPath)
            : new PestoRules();
        return _cached;
    }

    /// <summary>Test/scenario helper: temporarily swaps the active <see cref="PestoRules"/> instance (pass null to restore).</summary>
    public static void SetOverride(PestoRules rules) => _override = rules;

    public ReadinessRating ScoreToRating(float score01)
    {
        if (score01 >= C1Threshold) return ReadinessRating.C1;
        if (score01 >= C2Threshold) return ReadinessRating.C2;
        if (score01 >= C3Threshold) return ReadinessRating.C3;
        return ReadinessRating.C4;
    }

    public string Readout()
    {
        var sb = new StringBuilder();
        sb.Append($"PESTO Readiness: {(Enabled ? "ACTIVE" : "OFF (backward-compatible default)")}.\n");
        sb.Append($"C-Bands: C1 >= {C1Threshold * 100f:0}% · C2 >= {C2Threshold * 100f:0}% · C3 >= {C3Threshold * 100f:0}% · C4 < {C3Threshold * 100f:0}%.\n");
        sb.Append($"Pre-existing CASREPs: {(GeneratePreExistingCasreps ? $"ON ({ShipCasrepChance * 100f:0}% ship incidence)" : "OFF")} · ");
        sb.Append($"Baselines: Blue {BlueBaselineReadiness * 100f:0}% / Red {RedBaselineReadiness * 100f:0}%.\n");
        sb.Append($"Scaling: MOB-D DC {MinDcEfficiency:0.00}–{MaxDcEfficiency:0.00}x · AW cadence min {MinAwCadence:0.00}x · SUW gun spread max {MaxSuwGunSpread:0.00}x.");
        return sb.ToString();
    }
}
