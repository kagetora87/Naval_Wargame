using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.Ui.Tactical;

/// <summary>
/// Volume, pitch jitter, and asset paths for tactical UI sound effects (button clicks, waypoint placement,
/// movement / patrol confirmations). File: `res://ui/tactical/ui_sfx_settings.tres` (Tuning screen, F1).
/// </summary>
[GlobalClass]
public partial class UiSfxSettings : Resource, IReadout
{
    public const string Path = "res://ui/tactical/ui_sfx_settings.tres";

    /// <summary>Name shown on the Tuning screen.</summary>
    [Export] public string DisplayName = "UI sound effects";

    /// <summary>Master toggle for tactical UI sound effects.</summary>
    [Export] public bool Enabled = true;

    [ExportGroup("Levels")]
    /// <summary>Volume (dB) for UI button clicks. Placeholder.</summary>
    [Export(PropertyHint.Range, "-40,6,0.5")] public float ClickDb = -8f;
    /// <summary>Volume (dB) when placing a movement or missile waypoint. Placeholder.</summary>
    [Export(PropertyHint.Range, "-40,6,0.5")] public float WaypointDb = -6f;
    /// <summary>Volume (dB) when confirming a movement order or patrol box. Placeholder.</summary>
    [Export(PropertyHint.Range, "-40,6,0.5")] public float MoveDb = -6f;
    /// <summary>Random pitch variation (±) applied to UI clicks so rapid clicks stay crisp. Placeholder.</summary>
    [Export(PropertyHint.Range, "0,0.15,0.005")] public float PitchJitter = 0.025f;

    [ExportGroup("Audio clips")]
    /// <summary>Audio clip played on UI button presses.</summary>
    [Export(PropertyHint.File, "*.mp3,*.ogg,*.wav")] public string ClickSound = "res://assets/audio/ui/ui_click.mp3";
    /// <summary>Audio clip played when placing a movement or missile waypoint.</summary>
    [Export(PropertyHint.File, "*.mp3,*.ogg,*.wav")] public string WaypointSound = "res://assets/audio/ui/waypoint_place.mp3";
    /// <summary>Audio clip played when confirming a movement order or combat patrol box.</summary>
    [Export(PropertyHint.File, "*.mp3,*.ogg,*.wav")] public string MoveSound = "res://assets/audio/ui/move_confirm.mp3";

    private static UiSfxSettings _loaded;

    public static UiSfxSettings Load()
    {
        if (_loaded != null) return _loaded;
        _loaded = ResourceLoader.Exists(Path) ? ResourceLoader.Load(Path) as UiSfxSettings : null;
        return _loaded ??= new UiSfxSettings();
    }

    public string Readout() =>
        Enabled
            ? $"UI SFX ON · Click {ClickDb:0.#} dB · Waypoint {WaypointDb:0.#} dB · Move {MoveDb:0.#} dB (±{PitchJitter * 100f:0.#}% pitch)."
            : "UI SFX MUTED.";
}
