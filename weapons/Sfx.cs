using Godot;

namespace NavalWargame.Weapons;

/// <summary>
/// Positional weapon sounds. Ranges are set for the RTS camera (hundreds of metres up): unit sizes are large so a
/// launch or a hit is still clearly heard from 600-1500 m, and each sound picks one of several takes with a small
/// pitch spread so a salvo does not sound like one clip repeated.
/// </summary>
public static class Sfx
{
    public const string Dir = "res://assets/audio/weapons/";

    public sealed class Def
    {
        public string[] Takes;
        public float Db, UnitSize = 60f, MaxDistance = 5000f, PitchRand = 0.06f, Pitch = 1f;
        public bool Loop;
    }

    public static readonly Def Alarm = new() { Takes = new[] { "launch_alarm.ogg" }, Db = 0f, UnitSize = 80f, MaxDistance = 3000f, PitchRand = 0f };
    public static readonly Def Launch = new() { Takes = new[] { "nsm_launch_1.ogg", "nsm_launch_2.ogg", "nsm_launch_3.ogg" }, Db = 0f, UnitSize = 140f };
    public static readonly Def Flight = new() { Takes = new[] { "nsm_flight_1.ogg", "nsm_flight_2.ogg", "nsm_flight_3.ogg" }, Db = -3f, UnitSize = 45f, MaxDistance = 3000f, Loop = true };
    public static readonly Def Detonation = new() { Takes = new[] { "nsm_detonation_1.ogg", "nsm_detonation_2.ogg", "nsm_detonation_3.ogg" }, Db = 2f, UnitSize = 260f, MaxDistance = 9000f };
    // Light missile: the heavy-missile takes played higher and quieter until it has recordings of its own.
    public static readonly Def LightLaunch = new() { Takes = Launch.Takes, Db = -5f, UnitSize = 90f, Pitch = 1.45f };
    public static readonly Def LightFlight = new() { Takes = Flight.Takes, Db = -7f, UnitSize = 35f, MaxDistance = 2500f, Loop = true, Pitch = 1.5f };
    public static readonly Def LightDetonation = new() { Takes = Detonation.Takes, Db = -3f, UnitSize = 150f, MaxDistance = 6000f, Pitch = 1.35f };
    public static readonly Def ShipFire = new() { Takes = new[] { "ship_fire_1.ogg", "ship_fire_2.ogg", "ship_fire_3.ogg" }, Db = -2f, UnitSize = 60f, MaxDistance = 3000f, Loop = true };
    public static readonly Def AirLaunch = new() { Takes = Launch.Takes, Db = -3f, UnitSize = 130f, MaxDistance = 4500f, Pitch = 1.08f };
    public static readonly Def JetEngine = new() { Takes = new[] { "res://assets/audio/aircraft/jet_airplane_flying.mp3" }, Db = -2f, UnitSize = 110f, MaxDistance = 3800f, PitchRand = 0.03f, Loop = true };

    private static readonly RandomNumberGenerator Rng = new();

    /// <summary>Plays a take of <paramref name="d"/>. With a Node3D parent the sound rides on it (local offset
    /// <paramref name="at"/>); otherwise it stays at world position <paramref name="at"/>. One-shots free themselves.</summary>
    public static AudioStreamPlayer3D Play(Node parent, Def d, Vector3 at, bool attach = false, float fadeIn = 0f)
    {
        string take = d.Takes[Rng.RandiRange(0, d.Takes.Length - 1)];
        var stream = GD.Load<AudioStream>(take.StartsWith("res://") ? take : Dir + take);
        if (stream == null) return null;
        if (stream is AudioStreamOggVorbis ogg) ogg.Loop = d.Loop;
        else if (stream is AudioStreamMP3 mp3) mp3.Loop = d.Loop;
        var p = new AudioStreamPlayer3D
        {
            Stream = stream, UnitSize = d.UnitSize, MaxDistance = d.MaxDistance, VolumeDb = fadeIn > 0f ? -60f : d.Db,
            PitchScale = d.Pitch * (1f + Rng.RandfRange(-d.PitchRand, d.PitchRand)), AttenuationFilterCutoffHz = 9000f, AttenuationFilterDb = -12f,
        };
        if (attach && parent is Node3D) { parent.AddChild(p); p.Position = at; }
        else { parent.AddChild(p); p.TopLevel = true; p.GlobalPosition = at; }
        p.Play(d.Loop ? Rng.RandfRange(0f, (float)stream.GetLength() * 0.8f) : 0f);
        if (fadeIn > 0f) p.CreateTween().TweenProperty(p, "volume_db", d.Db, fadeIn).SetTrans(Tween.TransitionType.Sine);
        if (!d.Loop) p.Finished += p.QueueFree;
        return p;
    }

    /// <summary>Fades a (looping) player out and frees it.</summary>
    public static void FadeOut(AudioStreamPlayer3D p, float seconds)
    {
        if (p == null || !GodotObject.IsInstanceValid(p)) return;
        var tw = p.CreateTween();
        tw.TweenProperty(p, "volume_db", -60f, seconds).SetTrans(Tween.TransitionType.Sine);
        tw.TweenCallback(Callable.From(p.QueueFree));
    }

    /// <summary>Reparents a player to <paramref name="world"/> keeping its place, so it outlives its old parent.</summary>
    public static void Detach(AudioStreamPlayer3D p, Node world)
    {
        if (p == null || !GodotObject.IsInstanceValid(p)) return;
        Vector3 g = p.GlobalPosition;
        p.GetParent().RemoveChild(p);
        world.AddChild(p);
        p.TopLevel = true;
        p.GlobalPosition = g;
    }
}
