using Godot;
using NavalWargame.Weapons.Damage.Rules;

namespace NavalWargame.World.Audio;

/// <summary>
/// Track playlists, crossfade timings, intensity thresholds, and volume tuning for <see cref="DynamicMusicController"/>.
/// File: `res://world/audio/music_settings.tres`.
/// </summary>
[GlobalClass]
public partial class MusicSettings : Resource, IReadout
{
    public const string Path = "res://world/audio/music_settings.tres";

    [Export] public string DisplayName = "Dynamic music";

    /// <summary>Master toggle for soundtrack music.</summary>
    [Export] public bool Enabled = true;

    [ExportGroup("Mix & crossfades")]
    /// <summary>Nominal peak volume (dB) of soundtrack music at 100% user Music Volume.</summary>
    [Export(PropertyHint.Range, "-30,6,0.5")] public float MusicPeakDb = -9.5f;
    /// <summary>Default crossfade duration (s) for calm/patrol/menu transitions.</summary>
    [Export(PropertyHint.Range, "0.5,10,0.25")] public float CrossfadeSec = 3.5f;
    /// <summary>Faster crossfade duration (s) when escalating into Contact/Skirmish or Full Battle.</summary>
    [Export(PropertyHint.Range, "0.25,5,0.25")] public float EscalationCrossfadeSec = 1.6f;
    /// <summary>Minimum quiet breath (s) between consecutive tracks during Calm or Tense Patrol.</summary>
    [Export(PropertyHint.Range, "0,30,1")] public float AmbientGapMinSec = 5f;
    /// <summary>Maximum quiet breath (s) between consecutive tracks during Calm or Tense Patrol.</summary>
    [Export(PropertyHint.Range, "0,45,1")] public float AmbientGapMaxSec = 12f;

    [ExportGroup("Intensity & hysteresis")]
    /// <summary>Simultaneous active threats/missiles/torpedoes needed to escalate from Skirmish to Full Battle.</summary>
    [Export(PropertyHint.Range, "2,12,1")] public int BattleActiveWeaponsThreshold = 3;
    /// <summary>Weapon launches within the 12s rolling window needed to escalate to Full Battle.</summary>
    [Export(PropertyHint.Range, "2,12,1")] public int BattleRecentLaunchesThreshold = 4;
    /// <summary>Blasts/detonations within the 12s rolling window needed to escalate to Full Battle.</summary>
    [Export(PropertyHint.Range, "1,8,1")] public int BattleRecentBlastsThreshold = 2;
    /// <summary>Seconds to hold Full Battle intensity after heavy activity subsides before stepping down.</summary>
    [Export(PropertyHint.Range, "5,90,1")] public float BattleHoldSec = 28f;
    /// <summary>Seconds to hold Contact/Skirmish intensity after contacts/shots clear before stepping down.</summary>
    [Export(PropertyHint.Range, "5,90,1")] public float ContactHoldSec = 24f;
    /// <summary>Range (m) within which an existing enemy unit elevates Calm into Tense Patrol.</summary>
    [Export(PropertyHint.Range, "10000,150000,5000")] public float TenseProximityRangeM = 65000f;

    [ExportGroup("Track playlists")]
    [Export] public string[] MainMenuTracks =
    {
        "res://assets/audio/music/main_menu_epic_choir_arc.mp3",
        "res://assets/audio/music/main_menu_instrumental_loop.mp3",
    };

    [Export] public string[] CalmTracks =
    {
        "res://assets/audio/music/calm_fleet_watch.mp3",
        "res://assets/audio/music/calm_bridge_routine.mp3",
        "res://assets/audio/music/calm_blue_water_transit.mp3",
        "res://assets/audio/music/calm_flight_deck_ops.mp3",
        "res://assets/audio/music/calm_convoy_escort.mp3",
        "res://assets/audio/music/calm_horizon_patrol.mp3",
    };

    [Export] public string[] PatrolTenseTracks =
    {
        "res://assets/audio/music/patrol_deep_ocean_tension.mp3",
        "res://assets/audio/music/patrol_cic_radar_watch.mp3",
        "res://assets/audio/music/patrol_night_watch.mp3",
        "res://assets/audio/music/patrol_silent_running.mp3",
        "res://assets/audio/music/patrol_contested_strait.mp3",
        "res://assets/audio/music/patrol_ghost_echo.mp3",
    };

    [Export] public string[] ContactSkirmishTracks =
    {
        "res://assets/audio/music/contact_surface_stalk.mp3",
        "res://assets/audio/music/contact_subsurface_hunt.mp3",
        "res://assets/audio/music/contact_over_the_horizon.mp3",
        "res://assets/audio/music/contact_dogfight_skirmish.mp3",
    };

    [Export] public string[] BattleTracks =
    {
        "res://assets/audio/music/battle_fleet_engagement.mp3",
        "res://assets/audio/music/battle_missile_salvo.mp3",
        "res://assets/audio/music/battle_iron_storm.mp3",
        "res://assets/audio/music/battle_all_hands.mp3",
        "res://assets/audio/music/battle_vanguard_clash.mp3",
        "res://assets/audio/music/battle_breaking_the_line.mp3",
    };

    [ExportGroup("Outcome cues (one-shot)")]
    [Export(PropertyHint.File, "*.mp3,*.ogg,*.wav")] public string MajorVictoryTrack = "res://assets/audio/music/outcome_major_victory.mp3";
    [Export(PropertyHint.File, "*.mp3,*.ogg,*.wav")] public string MinorVictoryTrack = "res://assets/audio/music/outcome_minor_victory.mp3";
    [Export(PropertyHint.File, "*.mp3,*.ogg,*.wav")] public string MinorDefeatTrack = "res://assets/audio/music/outcome_minor_defeat.mp3";
    [Export(PropertyHint.File, "*.mp3,*.ogg,*.wav")] public string MajorDefeatTrack = "res://assets/audio/music/outcome_major_defeat.mp3";

    private static MusicSettings _loaded;

    public static MusicSettings Load()
    {
        if (_loaded != null) return _loaded;
        _loaded = ResourceLoader.Exists(Path) ? ResourceLoader.Load(Path) as MusicSettings : null;
        return _loaded ??= new MusicSettings();
    }

    public string Readout() =>
        Enabled
            ? $"Peak {MusicPeakDb:0.#} dB · Xfade {CrossfadeSec:0.#}s (esc {EscalationCrossfadeSec:0.#}s) · Battle ≥ {BattleActiveWeaponsThreshold} threats / {BattleRecentBlastsThreshold} blasts (hold {BattleHoldSec:0}s)."
            : "Dynamic music MUTED.";
}
