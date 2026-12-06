using System.Text;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Weapons.Doctrine;

/// <summary>Standing Rules of Engagement (ROE) weapon-release posture.</summary>
public enum RoeState
{
    /// <summary>No offensive fire; self-defense only against HostileAct incoming weapons.</summary>
    WeaponsHold,
    /// <summary>Offensive fire only on tracks positively identified as Hostile (2+ PID sources, HostileAct, or TAO override).</summary>
    WeaponsTight,
    /// <summary>Offensive fire permitted on any non-friendly, non-Neutral track.</summary>
    WeaponsFree,
}

/// <summary>
/// Shared Rules of Engagement (ROE) and Positive Identification (PID) fire-clearance rules.
/// File: `res://weapons/doctrine/roe_rules.tres` (Tuning screen, F1).
/// `Enforced` defaults to `false` for backward compatibility with existing weapon selftests.
/// </summary>
[GlobalClass]
public partial class RoeRules : Resource, IReadout
{
    public const string DefaultPath = "res://weapons/doctrine/roe_rules.tres";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "ROE · Engagement & Positive ID";

    [ExportGroup("Enforcement & Defaults")]
    /// <summary>Opt-in Dark Ocean gate: when true, offensive launchers check RoeEvaluator.CanEngage before firing (off by default).</summary>
    [Export] public bool Enforced = false;
    /// <summary>Default ROE posture for Player / Blue side (Side 0).</summary>
    [Export] public RoeState DefaultBlueRoe = RoeState.WeaponsTight;
    /// <summary>Default ROE posture for OpFor / Red side (Side 1).</summary>
    [Export] public RoeState DefaultRedRoe = RoeState.WeaponsFree;

    [ExportGroup("Positive Identification (PID)")]
    /// <summary>Minimum independent hostile PID evidence sources required under WeaponsTight (count). Real CWC doctrine: 2.</summary>
    [Export(PropertyHint.Range, "1,4,1")] public int TightMinHostileSources = 2;
    /// <summary>Automatically update RadarTrack.Disposition from PID evidence when no manual TAO override is set.</summary>
    [Export] public bool AutoUpdateDisposition = true;

    private static RoeRules _cached;
    private static RoeRules _override;
    public static bool HasOverride => _override != null;
    public static void SetOverride(RoeRules rules) => _override = rules;

    public static RoeRules Load()
    {
        if (_override != null) return _override;
        if (_cached != null) return _cached;
        _cached = ResourceLoader.Exists(DefaultPath) ? ResourceLoader.Load<RoeRules>(DefaultPath) : new RoeRules();
        return _cached;
    }

    public RoeState DefaultForSide(int side) => side == 0 ? DefaultBlueRoe : DefaultRedRoe;

    public string Readout()
    {
        var sb = new StringBuilder();
        sb.Append($"ROE enforcement: {(Enforced ? "ACTIVE (offensive gates enforced)" : "OFF (legacy free-fire)")}.\n");
        sb.Append($"Defaults: Blue = {DefaultBlueRoe} · Red = {DefaultRedRoe}.\n");
        sb.Append($"WeaponsTight clearance: requires ≥{TightMinHostileSources} independent hostile PID sources, HostileAct, or TAO Force Authorize.\n");
        sb.Append($"Auto-disposition from PID: {(AutoUpdateDisposition ? "ON" : "OFF")}.");
        return sb.ToString();
    }
}
