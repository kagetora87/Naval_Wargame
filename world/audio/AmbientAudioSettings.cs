using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.World.Audio;

/// <summary>
/// Volumes, hearing distances, sea-state crossfade, and ship gas-turbine pitch scaling for world ambient audio.
/// File: `res://world/audio/ambient_audio_settings.tres` (Tuning screen, F1).
/// </summary>
[GlobalClass]
public partial class AmbientAudioSettings : Resource, IReadout
{
    public const string Path = "res://world/audio/ambient_audio_settings.tres";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "Ambient & ship audio";

    /// <summary>Master toggle for ocean, beach, and ship propulsion loops.</summary>
    [Export] public bool Enabled = true;

    [ExportGroup("Ocean ambiance")]
    /// <summary>Peak volume (dB) of medium sea ambiance when camera is close to the water. Placeholder.</summary>
    [Export(PropertyHint.Range, "-40,6,0.5")] public float SeaMediumDb = -14f;
    /// <summary>Peak volume (dB) of heavy sea ambiance in rough sea states. Placeholder.</summary>
    [Export(PropertyHint.Range, "-40,6,0.5")] public float SeaHeavyDb = -11f;
    /// <summary>Sea state (0-9) where heavy sea ambiance begins fading in over medium sea. Placeholder.</summary>
    [Export(PropertyHint.Range, "1,8,0.5")] public float HeavySeaStart = 3.5f;
    /// <summary>Sea state (0-9) where sea ambiance is fully heavy. Placeholder.</summary>
    [Export(PropertyHint.Range, "2,9,0.5")] public float HeavySeaFull = 6.5f;
    /// <summary>Camera altitude (m) at which ocean ambiance fades down to silence (tactical map view). Placeholder.</summary>
    [Export(PropertyHint.Range, "100,8000,50")] public float SeaFadeAltitude = 1400f;

    [ExportGroup("Beach waves")]
    /// <summary>Peak volume (dB) of breaking beach waves when the camera is right at an island shoreline. Placeholder.</summary>
    [Export(PropertyHint.Range, "-40,6,0.5")] public float BeachWavesDb = -10f;
    /// <summary>Horizontal distance (m) from a shoreline within which beach waves are audible. Placeholder.</summary>
    [Export(PropertyHint.Range, "100,3000,50")] public float BeachAudibleRange = 750f;
    /// <summary>Camera altitude (m) above which beach waves fade out. Placeholder.</summary>
    [Export(PropertyHint.Range, "50,2000,25")] public float BeachFadeAltitude = 450f;

    [ExportGroup("Ship gas turbine")]
    /// <summary>Base volume (dB) of the gas turbine loop at close range to a DDG or LCS. Placeholder.</summary>
    [Export(PropertyHint.Range, "-40,12,0.5")] public float GasTurbineDb = -6f;
    /// <summary>Distance (m) at which a ship's gas turbine loop falls off to silence. Placeholder.</summary>
    [Export(PropertyHint.Range, "100,4000,50")] public float GasTurbineMaxDistance = 900f;
    /// <summary>Unit size (m) for 3D distance rolloff of the gas turbine loop. Placeholder.</summary>
    [Export(PropertyHint.Range, "10,400,5")] public float GasTurbineUnitSize = 95f;
    /// <summary>Gas turbine pitch scale at dead stop (0 kn). Placeholder.</summary>
    [Export(PropertyHint.Range, "0.4,1.2,0.02")] public float GasTurbineMinPitch = 0.72f;
    /// <summary>Gas turbine pitch scale at full speed. Placeholder.</summary>
    [Export(PropertyHint.Range, "0.8,2.0,0.02")] public float GasTurbineMaxPitch = 1.42f;
    /// <summary>Reference speed (m/s) mapped to max pitch when a ship has no mobility file (~35 kn = 18 m/s). Estimate.</summary>
    [Export(PropertyHint.Range, "5,30,0.5")] public float GasTurbineRefSpeed = 18f;
    /// <summary>Extra volume boost (dB) from idle to full throttle. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,12,0.5")] public float GasTurbineThrottleDbBoost = 5.5f;

    [ExportGroup("Audio clips")]
    [Export(PropertyHint.File, "*.mp3,*.ogg,*.wav")] public string SeaMediumSound = "res://assets/audio/ambient/sea_medium.mp3";
    [Export(PropertyHint.File, "*.mp3,*.ogg,*.wav")] public string SeaHeavySound = "res://assets/audio/ambient/sea_heavy.mp3";
    [Export(PropertyHint.File, "*.mp3,*.ogg,*.wav")] public string BeachWavesSound = "res://assets/audio/ambient/beach_waves.mp3";
    [Export(PropertyHint.File, "*.mp3,*.ogg,*.wav")] public string GasTurbineSound = "res://assets/audio/ships/gas_turbine.mp3";

    private static AmbientAudioSettings _loaded;

    public static AmbientAudioSettings Load()
    {
        if (_loaded != null) return _loaded;
        _loaded = ResourceLoader.Exists(Path) ? ResourceLoader.Load(Path) as AmbientAudioSettings : null;
        return _loaded ??= new AmbientAudioSettings();
    }

    public string Readout() =>
        Enabled
            ? $"Sea fade {SeaFadeAltitude:0} m (heavy SS {HeavySeaStart:0.#}–{HeavySeaFull:0.#}) · Beach ≤ {BeachAudibleRange:0} m · Turbine ≤ {GasTurbineMaxDistance:0} m (pitch {GasTurbineMinPitch:0.00}–{GasTurbineMaxPitch:0.00})."
            : "Ambient & ship audio MUTED.";
}
