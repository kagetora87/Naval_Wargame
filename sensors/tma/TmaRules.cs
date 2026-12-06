using System.Text;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Sensors.Tma;

/// <summary>
/// Shared Bearing-Only Target Motion Analysis (TMA) rules governing own-ship leg maneuver observability,
/// damped Gauss-Newton least-squares convergence, maneuver-spike degradation, and optional TrackFiles promotion.
/// File: `res://sensors/tma/tma_rules.tres` (Tuning screen, F1).
/// </summary>
[GlobalClass]
public partial class TmaRules : Resource, IReadout
{
    public const string DefaultPath = "res://sensors/tma/tma_rules.tres";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "TMA · Bearing-only solver";

    [ExportGroup("Observability Gate")]
    /// <summary>Minimum own-ship course change required to make target range observable (deg). Real submarine TMA: 25-45 deg. Estimate.</summary>
    [Export(PropertyHint.Range, "10,90,1")] public float MinLegCourseChangeDeg = 25f;
    /// <summary>Minimum time own-ship must hold the second leg after maneuvering before solving range (s). Estimate.</summary>
    [Export(PropertyHint.Range, "5,180,5")] public float MinSecondLegSeconds = 30f;
    /// <summary>Minimum total LOB history points required across both legs before attempting TMA (count). Placeholder.</summary>
    [Export(PropertyHint.Range, "4,30,1")] public int MinHistoryPoints = 6;
    /// <summary>Maximum rolling LOB history points buffered per observer-target pair (count). Placeholder.</summary>
    [Export(PropertyHint.Range, "15,120,5")] public int MaxHistoryPoints = 80;
    /// <summary>Minimum time spacing between buffered TMA samples from the same observer (s). Placeholder.</summary>
    [Export(PropertyHint.Range, "0.5,15,0.5")] public float MinSampleIntervalSec = 3.0f;

    [ExportGroup("Solution Quality & Maneuver Detection")]
    /// <summary>Maximum 1-sigma semi-major error for a RoughSolution classification (m). Placeholder.</summary>
    [Export(PropertyHint.Range, "500,15000,100")] public float RoughSolutionMaxErrorM = 2500f;
    /// <summary>Maximum 1-sigma semi-major error for a FireControlSolution classification (m). Placeholder.</summary>
    [Export(PropertyHint.Range, "50,3000,25")] public float FireControlMaxErrorM = 1000f;
    /// <summary>RMS bearing residual above which a target maneuver is flagged and solution quality degrades (deg). Placeholder.</summary>
    [Export(PropertyHint.Range, "0.5,15,0.25")] public float MaxResidualDeg = 3.5f;
    /// <summary>Residual-to-sigma ratio multiplier indicating a target course/speed zig (x). Placeholder.</summary>
    [Export(PropertyHint.Range, "1.2,8,0.1")] public float ManeuverSpikeFactor = 2.5f;
    /// <summary>Maximum physically plausible TMA solution range from observer (km). Placeholder.</summary>
    [Export(PropertyHint.Range, "15,250,5")] public float MaxSolutionRangeKm = 80f;
    /// <summary>Maximum physically plausible target speed accepted by the constant-velocity solver (kn). Placeholder.</summary>
    [Export(PropertyHint.Range, "15,65,1")] public float MaxTargetSpeedKn = 40f;

    [ExportGroup("TrackFiles Bridge")]
    /// <summary>Opt-in Dark Ocean bridge: promote converged TMA solutions into TrackFiles (off by default).</summary>
    [Export] public bool TmaFeedsTrackFiles = false;
    /// <summary>Minimum SolutionQuality01 required before promoting a TMA track into TrackFiles (0-1). Placeholder.</summary>
    [Export(PropertyHint.Range, "0.2,0.95,0.05")] public float PromoteQuality = 0.65f;

    private static TmaRules _cached;
    public static TmaRules Load()
    {
        if (_cached != null) return _cached;
        _cached = ResourceLoader.Exists(DefaultPath) ? ResourceLoader.Load<TmaRules>(DefaultPath) : new TmaRules();
        return _cached;
    }

    public string Readout()
    {
        var sb = new StringBuilder();
        sb.Append($"Observability gate: ≥{MinLegCourseChangeDeg:0}° own-ship leg change + {MinSecondLegSeconds:0} s on leg 2 ({MinHistoryPoints}–{MaxHistoryPoints} cuts).\n");
        sb.Append($"Solution bands: Rough ≤ {RoughSolutionMaxErrorM:0} m · Fire Control ≤ {FireControlMaxErrorM:0} m (cap {MaxSolutionRangeKm:0} km, {MaxTargetSpeedKn:0} kn).\n");
        sb.Append($"Maneuver guard: degrades if RMS residual > {MaxResidualDeg:0.#}° or > {ManeuverSpikeFactor:0.#}× bearing sigma.\n");
        sb.Append($"TrackFiles bridge: {(TmaFeedsTrackFiles ? $"ON (promote at Q ≥ {PromoteQuality:0.00})" : "OFF (bearing-only in BearingTrackFiles)")}.");
        return sb.ToString();
    }
}
