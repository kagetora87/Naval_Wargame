using System.Text;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Ships.Ais;

/// <summary>
/// Shared Automatic Identification System (AIS) rules governing VHF broadcast range, horizon,
/// civilian speed anomaly threshold, and track association.
/// File: `res://ships/ais/ais_settings.tres` (Tuning screen, F1).
/// </summary>
[GlobalClass]
public partial class AisSettings : Resource, IReadout
{
    public const string DefaultPath = "res://ships/ais/ais_settings.tres";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "AIS · Maritime transponders";

    [ExportGroup("VHF Propagation")]
    /// <summary>Maximum VHF AIS broadcast reception range over open sea (km). Real Class-A AIS: 35-55 km. Estimate.</summary>
    [Export(PropertyHint.Range, "5,150,5")] public float VhfRangeKm = 45f;
    /// <summary>Whether AIS reception respects the maritime VHF radio horizon. Real physics: true.</summary>
    [Export] public bool RespectVhfHorizon = true;
    /// <summary>Default AIS mast antenna height above sea level when not specified (m). Estimate.</summary>
    [Export(PropertyHint.Range, "4,60,1")] public float DefaultAntennaHeightM = 18f;
    /// <summary>Interval between AIS Class-A position/identity broadcasts (s). Real Class-A underway: 2-10 s. Estimate.</summary>
    [Export(PropertyHint.Range, "1,30,0.5")] public float BroadcastPeriodSec = 4f;

    [ExportGroup("Spoofing & Anomaly Detection")]
    /// <summary>Maximum plausible speed for a civilian merchant/fishing/tanker vessel before flagging AisMismatch (kn). Estimate.</summary>
    [Export(PropertyHint.Range, "12,35,1")] public float MaxCivilianSpeedKn = 22f;
    /// <summary>Horizontal radius for correlating an AIS broadcast with an existing RadarTrack (m). Placeholder.</summary>
    [Export(PropertyHint.Range, "200,5000,100")] public float TrackMatchRadiusM = 1800f;

    private static AisSettings _cached;
    public static AisSettings Load()
    {
        if (_cached != null) return _cached;
        _cached = ResourceLoader.Exists(DefaultPath) ? ResourceLoader.Load<AisSettings>(DefaultPath) : new AisSettings();
        return _cached;
    }

    public string Readout()
    {
        var sb = new StringBuilder();
        sb.Append($"Class-A VHF AIS: max range {VhfRangeKm:0} km ({(RespectVhfHorizon ? "horizon-limited" : "flat")}), broadcast every {BroadcastPeriodSec:0.#} s.\n");
        sb.Append($"Spoofing guard: civilian AIS contacts exceeding {MaxCivilianSpeedKn:0} kn or radiating military radar flag AIS MISMATCH.");
        return sb.ToString();
    }
}
