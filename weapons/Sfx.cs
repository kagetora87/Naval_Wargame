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
        /// <summary>When true (launches &amp; explosions), heard at least at half volume (-6 dB) and slightly muffled
        /// whenever within 3 nm (5,556 m) of the camera OR visible in the camera view.</summary>
        public bool DistantMuffled;
        /// <summary>When true (underwater detonations, water-entry splashes), always route through the low-pass muffled bus.</summary>
        public bool ForceMuffled;
    }

    public const float ThreeNmMeters = 5556f;
    private const string MuffledBusName = "SfxMuffled";
    private static bool _muffledBusReady;

    private static void EnsureMuffledBus()
    {
        if (_muffledBusReady) return;
        _muffledBusReady = true;
        if (AudioServer.GetBusIndex(MuffledBusName) >= 0) return;
        int idx = AudioServer.BusCount;
        AudioServer.AddBus(idx);
        AudioServer.SetBusName(idx, MuffledBusName);
        AudioServer.SetBusSend(idx, "Master");
        var lpf = new AudioEffectLowPassFilter { CutoffHz = 950f, Resonance = 0.45f };
        AudioServer.AddBusEffect(idx, lpf);
    }

    public static readonly Def Alarm = new() { Takes = new[] { "launch_alarm.ogg" }, Db = 0f, UnitSize = 80f, MaxDistance = 3000f, PitchRand = 0f };
    public static readonly Def Launch = new() { Takes = new[] { "nsm_launch_1.ogg", "nsm_launch_2.ogg", "nsm_launch_3.ogg" }, Db = 0f, UnitSize = 140f, DistantMuffled = true };
    public static readonly Def Flight = new() { Takes = new[] { "nsm_flight_1.ogg", "nsm_flight_2.ogg", "nsm_flight_3.ogg" }, Db = -3f, UnitSize = 45f, MaxDistance = 3000f, Loop = true };
    public static readonly Def Detonation = new() { Takes = new[] { "nsm_detonation_1.ogg", "nsm_detonation_2.ogg", "nsm_detonation_3.ogg" }, Db = 2f, UnitSize = 260f, MaxDistance = 9000f, DistantMuffled = true };
    // Light missile: the heavy-missile takes played higher and quieter until it has recordings of its own.
    public static readonly Def LightLaunch = new() { Takes = Launch.Takes, Db = -5f, UnitSize = 90f, Pitch = 1.45f, DistantMuffled = true };
    public static readonly Def LightFlight = new() { Takes = Flight.Takes, Db = -7f, UnitSize = 35f, MaxDistance = 2500f, Loop = true, Pitch = 1.5f };
    public static readonly Def LightDetonation = new() { Takes = Detonation.Takes, Db = -3f, UnitSize = 150f, MaxDistance = 6000f, Pitch = 1.35f, DistantMuffled = true };
    public static readonly Def ShipFire = new() { Takes = new[] { "ship_fire_1.ogg", "ship_fire_2.ogg", "ship_fire_3.ogg" }, Db = -2f, UnitSize = 60f, MaxDistance = 3000f, Loop = true };
    public static readonly Def AirLaunch = new() { Takes = Launch.Takes, Db = -3f, UnitSize = 130f, MaxDistance = 4500f, Pitch = 1.08f, DistantMuffled = true };
    public static readonly Def HellfireLaunch = new() { Takes = new[] { "hellfire_launch_1.mp3", "hellfire_launch_2.mp3" }, Db = -1f, UnitSize = 120f, MaxDistance = 4500f, PitchRand = 0.05f, DistantMuffled = true };
    public static readonly Def M240D = new() { Takes = new[] { "machine_gun_m240.mp3" }, Db = -2f, UnitSize = 95f, MaxDistance = 3800f, PitchRand = 0.04f, DistantMuffled = true };
    public static readonly Def JetEngine = new() { Takes = new[] { "res://assets/audio/aircraft/jet_airplane_flying.mp3" }, Db = -2f, UnitSize = 110f, MaxDistance = 3800f, PitchRand = 0.03f, Loop = true };
    public static readonly Def HeloFlight = new() { Takes = new[] { "res://assets/audio/aircraft/helicopter_flying.mp3" }, Db = -1f, UnitSize = 115f, MaxDistance = 4200f, PitchRand = 0.02f, Loop = true };
    // Mk 53 Nulka hovering rocket decoy: sharp rocket ignition & steady hovering thruster roar
    public static readonly Def NulkaLaunch = new() { Takes = Launch.Takes, Db = -4f, UnitSize = 100f, MaxDistance = 3600f, Pitch = 1.55f, PitchRand = 0.06f, DistantMuffled = true };
    public static readonly Def NulkaHover = new() { Takes = Flight.Takes, Db = -6f, UnitSize = 48f, MaxDistance = 2200f, Loop = true, Pitch = 1.38f, PitchRand = 0.04f };
    // Torpedo underwater detonation (deep muffled boom) & water-entry splash (muffled plunge)
    public static readonly Def TorpedoDetonation = new() { Takes = Detonation.Takes, Db = 1f, UnitSize = 240f, MaxDistance = 8500f, Pitch = 0.58f, PitchRand = 0.05f, DistantMuffled = true, ForceMuffled = true };
    public static readonly Def TorpedoSplash = new() { Takes = Detonation.Takes, Db = -9f, UnitSize = 110f, MaxDistance = 3200f, Pitch = 0.82f, PitchRand = 0.08f, DistantMuffled = true, ForceMuffled = true };
    // ADM-160 MALD micro-turbojet decoy launch, flight, and water-impact splash
    public static readonly Def MaldLaunch = new() { Takes = Launch.Takes, Db = -4f, UnitSize = 110f, MaxDistance = 4000f, Pitch = 1.22f, PitchRand = 0.06f, DistantMuffled = true };
    public static readonly Def MaldFlight = new() { Takes = Flight.Takes, Db = -7f, UnitSize = 38f, MaxDistance = 2400f, Loop = true, Pitch = 1.32f, PitchRand = 0.04f };
    public static readonly Def WaterSplash = new() { Takes = new[] { "gun57_splash_1.ogg", "gun57_splash_2.ogg", "gun57_splash_3.ogg" }, Db = -2f, UnitSize = 90f, MaxDistance = 3200f, Pitch = 0.92f, PitchRand = 0.08f, DistantMuffled = true };

    private static readonly RandomNumberGenerator Rng = new();

    /// <summary>Plays a take of <paramref name="d"/>. With a Node3D parent the sound rides on it (local offset
    /// <paramref name="at"/>); otherwise it stays at world position <paramref name="at"/>. One-shots free themselves.</summary>
    public static AudioStreamPlayer3D Play(Node parent, Def d, Vector3 at, bool attach = false, float fadeIn = 0f)
    {
        if (DisplayServer.GetName() == "headless" || parent == null) return null;
        string take = d.Takes[Rng.RandiRange(0, d.Takes.Length - 1)];
        var stream = GD.Load<AudioStream>(take.StartsWith("res://") ? take : Dir + take);
        if (stream == null) return null;
        if (stream is AudioStreamOggVorbis ogg) ogg.Loop = d.Loop;
        else if (stream is AudioStreamMP3 mp3) mp3.Loop = d.Loop;

        Vector3 worldPos = attach && parent is Node3D n3 ? n3.GlobalTransform * at : at;
        bool useMuffledFloor = false;
        float muffledDb = d.Db - 6f; // half volume floor (-6 dB)
        if (d.DistantMuffled && !d.Loop && parent.GetViewport()?.GetCamera3D() is Camera3D cam)
        {
            float camDist = cam.GlobalPosition.DistanceTo(worldPos);
            float normalRange = d.UnitSize * 2.2f;
            bool inView = cam.IsPositionInFrustum(worldPos);
            if (camDist > normalRange && (camDist <= ThreeNmMeters || inView))
            {
                EnsureMuffledBus();
                useMuffledFloor = true;
                // Smoothly blend from normal volume just past normalRange down to half-volume (-6 dB) floor
                float t = Mathf.Clamp((camDist - normalRange) / Mathf.Max(ThreeNmMeters - normalRange, 500f), 0f, 1f);
                muffledDb = Mathf.Lerp(d.Db - 2.5f, d.Db - 6.0f, t);
            }
        }

        if (d.ForceMuffled) EnsureMuffledBus();
        var p = new AudioStreamPlayer3D
        {
            Stream = stream,
            UnitSize = d.UnitSize,
            MaxDistance = useMuffledFloor ? 0f : d.MaxDistance,
            AttenuationModel = useMuffledFloor
                ? AudioStreamPlayer3D.AttenuationModelEnum.Disabled
                : AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
            Bus = (useMuffledFloor || d.ForceMuffled) ? MuffledBusName : "Master",
            VolumeDb = fadeIn > 0f ? -60f : (useMuffledFloor ? muffledDb : d.Db),
            PitchScale = d.Pitch * (1f + Rng.RandfRange(-d.PitchRand, d.PitchRand)),
            AttenuationFilterCutoffHz = useMuffledFloor ? 20500f : 9000f,
            AttenuationFilterDb = useMuffledFloor ? 0f : -12f,
        };
        if (attach && parent is Node3D) { parent.AddChild(p); p.Position = at; }
        else { parent.AddChild(p); p.TopLevel = true; p.GlobalPosition = at; }
        p.Play(d.Loop ? Rng.RandfRange(0f, (float)stream.GetLength() * 0.8f) : 0f);
        if (fadeIn > 0f) p.CreateTween().TweenProperty(p, "volume_db", useMuffledFloor ? muffledDb : d.Db, fadeIn).SetTrans(Tween.TransitionType.Sine);
        if (!d.Loop) p.Finished += p.QueueFree;
        return p;
    }

    /// <summary>Updates a looping weapon audio player (e.g. CIWS) to use the 3 nm / camera-overlook half-volume muffled floor.</summary>
    public static void ApplyDistantMuffledLoop(AudioStreamPlayer3D p, Vector3 worldPos, float baseDb, float normalRange, float maxDist)
    {
        if (p == null || !GodotObject.IsInstanceValid(p)) return;
        if (p.GetViewport()?.GetCamera3D() is not Camera3D cam) return;

        float camDist = cam.GlobalPosition.DistanceTo(worldPos);
        bool inView = cam.IsPositionInFrustum(worldPos);
        if (camDist > normalRange && (camDist <= ThreeNmMeters || inView))
        {
            EnsureMuffledBus();
            float t = Mathf.Clamp((camDist - normalRange) / Mathf.Max(ThreeNmMeters - normalRange, 500f), 0f, 1f);
            p.Bus = MuffledBusName;
            p.AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.Disabled;
            p.MaxDistance = 0f;
            p.VolumeDb = Mathf.Lerp(baseDb - 2.5f, baseDb - 6.0f, t);
            p.AttenuationFilterCutoffHz = 20500f;
            p.AttenuationFilterDb = 0f;
        }
        else
        {
            p.Bus = "Master";
            p.AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance;
            p.MaxDistance = maxDist;
            p.VolumeDb = baseDb;
            p.AttenuationFilterCutoffHz = 12000f;
            p.AttenuationFilterDb = -12f;
        }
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
