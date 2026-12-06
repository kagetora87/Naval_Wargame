using System.Text;
using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Weapons.Nulka;

/// <summary>
/// Tuning parameters for the Mk 53 Nulka active offboard hovering rocket decoy system.
/// File: `res://weapons/nulka/nulka_settings.tres` (Tuning screen, F1).
/// </summary>
[GlobalClass]
public partial class NulkaSettings : Resource, IReadout
{
    public const string DefaultPath = "res://weapons/nulka/nulka_settings.tres";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "Mk 53 Nulka · Hovering RF Decoy";
    /// <summary>Short label for HUD and logs.</summary>
    [Export] public string ShortName = "NULKA";

    [ExportGroup("Assets")]
    /// <summary>Modular twin-canister Mk 53 DLS launcher glTF.</summary>
    [Export(PropertyHint.File, "*.gltf,*.glb")] public string LauncherModelPath = "res://assets/weapons/nulka/mk53_launcher.gltf";
    /// <summary>Mk 234 hovering rocket decoy round glTF.</summary>
    [Export(PropertyHint.File, "*.gltf,*.glb")] public string RoundModelPath = "res://assets/weapons/nulka/nulka_round.gltf";

    [ExportGroup("Engagement & Seduction")]
    /// <summary>Trigger range against subsonic radar-homing anti-ship missiles (m). Real doctrine: ~3-4 nm. Estimate.</summary>
    [Export(PropertyHint.Range, "1000,20000,250")] public float FireRangeSubsonic = 7500f;
    /// <summary>Trigger range against supersonic radar-homing anti-ship missiles (m). Estimate.</summary>
    [Export(PropertyHint.Range, "2000,30000,250")] public float FireRangeSupersonic = 11500f;
    /// <summary>Probability (0-1) that an active hovering Nulka seduces a susceptible radar-guided missile. Estimate.</summary>
    [Export(PropertyHint.Range, "0,1,0.02")] public float SeductionChance = 0.82f;
    /// <summary>Maximum distance from the hovering decoy at which an incoming radar seeker can be seduced (m). Estimate.</summary>
    [Export(PropertyHint.Range, "500,15000,250")] public float SeductionRadius = 6000f;
    /// <summary>Minimum cooldown between automatic Nulka launches against the same threat (s). Placeholder.</summary>
    [Export(PropertyHint.Range, "5,60,1")] public float RelaunchCooldown = 28f;
    /// <summary>Seeker types susceptible to Nulka active RF seduction.</summary>
    [Export] public string[] AffectedSeekerTypes = { "ActiveRadar", "ActiveRf", "ARH", "SARH", "Radar", "DualRfIir" };

    [ExportGroup("Flight Profile")]
    /// <summary>Initial boost speed exiting the 73-deg canister tube (m/s). Estimate.</summary>
    [Export(PropertyHint.Range, "10,80,1")] public float LaunchSpeed = 34f;
    /// <summary>Target lateral standoff offset from the launching ship before settling into hover (m). Estimate.</summary>
    [Export(PropertyHint.Range, "10,250,5")] public float HoverOffsetM = 95f;
    /// <summary>Target hover altitude above the sea surface (m). Real Nulka: 50-100 m. Estimate.</summary>
    [Export(PropertyHint.Range, "20,160,5")] public float HoverAltitude = 68f;
    /// <summary>Horizontal standoff drift speed away from the ship while hovering (m/s). Estimate.</summary>
    [Export(PropertyHint.Range, "2,25,0.5")] public float DriftSpeed = 8.5f;
    /// <summary>Active hover-and-radiate endurance before solid rocket burnout (s). Real Nulka: ~35-50 s. Estimate.</summary>
    [Export(PropertyHint.Range, "10,90,1")] public float HoverDuration = 45f;
    /// <summary>Active RF repeater effective radiated power for ESM / EmitterRegistry (kW). Estimate.</summary>
    [Export(PropertyHint.Range, "1,500,5")] public float RepeaterPowerKw = 40f;
    /// <summary>Amplified effective radar cross-section broadcast while hovering and radiating (m^2). Estimate.</summary>
    [Export(PropertyHint.Range, "200,20000,100")] public float EffectiveRcsM2 = 4000f;

    private static NulkaSettings _cached;
    public static NulkaSettings Load()
    {
        if (_cached != null) return _cached;
        _cached = ResourceLoader.Exists(DefaultPath) ? ResourceLoader.Load<NulkaSettings>(DefaultPath) : new NulkaSettings();
        return _cached;
    }

    public string Readout()
    {
        var sb = new StringBuilder();
        sb.Append($"Trigger: {FireRangeSubsonic / 1000f:0.0} km subsonic / {FireRangeSupersonic / 1000f:0.0} km supersonic · Seduction {SeductionChance * 100f:0}% within {SeductionRadius / 1000f:0.0} km.\n");
        sb.Append($"Flight: climbs to {HoverAltitude:0} m (offset {HoverOffsetM:0} m), hovers & drifts at {DriftSpeed:0.#} m/s for {HoverDuration:0} s (RF repeater {RepeaterPowerKw:0} kW, {EffectiveRcsM2:0} m² RCS).");
        return sb.ToString();
    }
}
