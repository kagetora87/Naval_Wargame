using System.Collections.Generic;
using Godot;

namespace NavalWargame.Ui.Tactical;

/// <summary>
/// Lightweight non-positional UI sound player for tactical buttons, waypoint placement, and movement confirmations.
/// Reads live levels and clip paths from <see cref="UiSfxSettings"/> (`res://ui/tactical/ui_sfx_settings.tres`).
/// Safely no-ops in headless test runs.
/// </summary>
public static class UiSfx
{
    private static readonly Dictionary<string, AudioStream> Cache = new();
    private static readonly RandomNumberGenerator Rng = new();

    public static void PlayClick(Node context)
    {
        var s = UiSfxSettings.Load();
        if (!s.Enabled) return;
        Play(context, s.ClickSound, s.ClickDb, s.PitchJitter);
    }

    public static void PlayWaypoint(Node context)
    {
        var s = UiSfxSettings.Load();
        if (!s.Enabled) return;
        Play(context, s.WaypointSound, s.WaypointDb, s.PitchJitter);
    }

    public static void PlayMoveConfirm(Node context)
    {
        var s = UiSfxSettings.Load();
        if (!s.Enabled) return;
        Play(context, s.MoveSound, s.MoveDb, s.PitchJitter * 0.5f);
    }

    private static void Play(Node context, string path, float volumeDb, float jitter)
    {
        if (DisplayServer.GetName() == "headless") return;
        if (string.IsNullOrEmpty(path) || context == null || !GodotObject.IsInstanceValid(context) || !context.IsInsideTree()) return;
        var stream = LoadStream(path);
        if (stream == null) return;

        var host = context.GetTree()?.Root;
        if (host == null) return;

        var player = new AudioStreamPlayer
        {
            Stream = stream,
            VolumeDb = volumeDb,
            PitchScale = jitter > 0.0001f ? 1f + Rng.RandfRange(-jitter, jitter) : 1f,
            Bus = "Master",
        };
        player.Finished += player.QueueFree;
        host.AddChild(player);
        player.Play();
    }

    private static AudioStream LoadStream(string path)
    {
        if (Cache.TryGetValue(path, out var cached)) return cached;
        if (!ResourceLoader.Exists(path)) return null;
        var stream = ResourceLoader.Load<AudioStream>(path);
        if (stream is AudioStreamMP3 mp3) mp3.Loop = false;
        if (stream != null) Cache[path] = stream;
        return stream;
    }
}
