using System;
using Godot;

namespace NavalWargame.World.Audio;

/// <summary>
/// Manages looping ocean ambiance (medium + heavy crossfaded by <see cref="Conditions.SeaState"/> and camera altitude)
/// and island shoreline beach waves (faded in when the camera is near a coast).
/// Reads live tuning values from <see cref="AmbientAudioSettings"/> and safely no-ops in headless runs.
/// </summary>
public partial class AmbientAudioController : Node
{
    public Camera3D Camera;
    public TerrainWorld Islands;

    private AudioStreamPlayer _seaMed, _seaHeavy, _beach;
    private float _smoothBeach = 0f;
    private float _smoothMed = 0f;
    private float _smoothHeavy = 0f;

    public override void _Ready()
    {
        if (DisplayServer.GetName() == "headless") return;
        var s = AmbientAudioSettings.Load();
        _seaMed = MakeLoop("SeaMediumLoop", s.SeaMediumSound);
        _seaHeavy = MakeLoop("SeaHeavyLoop", s.SeaHeavySound);
        _beach = MakeLoop("BeachWavesLoop", s.BeachWavesSound);
    }

    private AudioStreamPlayer MakeLoop(string name, string path)
    {
        if (string.IsNullOrEmpty(path) || !ResourceLoader.Exists(path)) return null;
        var stream = ResourceLoader.Load<AudioStream>(path);
        if (stream == null) return null;
        if (stream is AudioStreamMP3 mp3) mp3.Loop = true;
        else if (stream is AudioStreamOggVorbis ogg) ogg.Loop = true;

        var p = new AudioStreamPlayer
        {
            Name = name,
            Stream = stream,
            VolumeDb = -80f,
            Bus = "Master",
        };
        AddChild(p);
        p.Play();
        return p;
    }

    public override void _Process(double delta)
    {
        if (DisplayServer.GetName() == "headless") return;
        var s = AmbientAudioSettings.Load();
        if (!s.Enabled || Camera == null || !IsInstanceValid(Camera))
        {
            SetGain(_seaMed, 0f, s.SeaMediumDb);
            SetGain(_seaHeavy, 0f, s.SeaHeavyDb);
            SetGain(_beach, 0f, s.BeachWavesDb);
            return;
        }

        float dt = (float)delta;
        Vector3 camPos = Camera.GlobalPosition;
        float alt = Mathf.Max(camPos.Y, 0f);

        // Ocean ambiance: strongest near surface, fades smoothly as camera pulls up to tactical altitude.
        float seaAltGain = 1f - Mathf.SmoothStep(15f, Mathf.Max(s.SeaFadeAltitude, 60f), alt);
        float seaState = Conditions.SeaState;
        float heavyMix = Mathf.SmoothStep(s.HeavySeaStart, Mathf.Max(s.HeavySeaFull, s.HeavySeaStart + 0.5f), seaState);

        float targetMed = seaAltGain * (1f - heavyMix * 0.85f);
        float targetHeavy = seaAltGain * heavyMix;

        // Beach waves: check proximity to shoreline (height crossing 0 m) around camera's sea projection.
        float beachGain = 0f;
        var islands = Islands ?? TerrainWorld.Current;
        if (islands != null && IsInstanceValid(islands) && alt < s.BeachFadeAltitude)
        {
            float shoreDist = EstimateShoreDistance(islands, new Vector2(camPos.X, camPos.Z), s.BeachAudibleRange);
            if (shoreDist < s.BeachAudibleRange)
            {
                float distFactor = 1f - Mathf.SmoothStep(20f, s.BeachAudibleRange, shoreDist);
                float altFactor = 1f - Mathf.SmoothStep(10f, Mathf.Max(s.BeachFadeAltitude, 30f), alt);
                beachGain = distFactor * altFactor;
            }
        }

        float k = 1f - Mathf.Exp(-dt * 4f);
        _smoothMed = Mathf.Lerp(_smoothMed, targetMed, k);
        _smoothHeavy = Mathf.Lerp(_smoothHeavy, targetHeavy, k);
        _smoothBeach = Mathf.Lerp(_smoothBeach, beachGain, k);

        SetGain(_seaMed, _smoothMed, s.SeaMediumDb);
        SetGain(_seaHeavy, _smoothHeavy, s.SeaHeavyDb);
        SetGain(_beach, _smoothBeach, s.BeachWavesDb);
    }

    private static float EstimateShoreDistance(TerrainWorld islands, Vector2 center, float maxRange)
    {
        float h0 = islands.HeightAt(center);
        // Right at the shoreline (-1.5 m .. +6 m)
        if (h0 >= -1.5f && h0 <= 6f) return 0f;
        bool onLand = h0 > 0f;

        // Ring probe at 4 distances × 8 directions to find nearest land/water boundary
        float best = maxRange + 1f;
        ReadOnlySpan<float> radii = stackalloc float[] { 0.15f, 0.35f, 0.65f, 1.0f };
        for (int rIdx = 0; rIdx < radii.Length; rIdx++)
        {
            float r = maxRange * radii[rIdx];
            for (int a = 0; a < 8; a++)
            {
                float ang = a * (Mathf.Tau / 8f);
                Vector2 p = center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r;
                float h = islands.HeightAt(p);
                if (onLand ? h <= 0.5f : h >= -0.5f)
                {
                    best = Mathf.Min(best, r);
                    break;
                }
            }
            if (best < maxRange) return best;
        }
        return best;
    }

    private static void SetGain(AudioStreamPlayer p, float linearGain, float peakDb)
    {
        if (p == null || !IsInstanceValid(p)) return;
        if (linearGain <= 0.002f)
        {
            p.VolumeDb = -80f;
            if (p.Playing) p.StreamPaused = true;
            return;
        }
        if (p.StreamPaused) p.StreamPaused = false;
        else if (!p.Playing) p.Play();
        p.VolumeDb = peakDb + Mathf.LinearToDb(linearGain);
    }
}
