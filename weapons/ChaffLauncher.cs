using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Weapons.Doctrine;
using NavalWargame.Weapons.Ew;
using F = NavalWargame.Weapons.Fx.Fx;

namespace NavalWargame.Weapons;

/// <summary>Stock doctrine hooks for chaff. Assign one to <see cref="ChaffLauncher.Doctrine"/> or write your own.</summary>
public static class ChaffDoctrine
{
    /// <summary>Fire when an incoming missile comes inside the trigger range for its speed class (3 nm subsonic,
    /// 5 nm supersonic by default), once per threat for as long as its cloud hangs; again if it is still coming
    /// after the cloud is gone.</summary>
    public static DefenceOrder Default(Track t, IDefence d)
    {
        var c = (ChaffLauncher)d;
        if (d.Ready <= 0) return new DefenceOrder(0, "empty");
        if (t.Threat.Seduced) return new DefenceOrder(0, "already decoyed");
        if (t.Range > d.MaxRange) return new DefenceOrder(0, "outside trigger range");
        if (!d.CanEngage(t)) return new DefenceOrder(0, "seeker not affected");
        if (t.LastResponse.TryGetValue(d.DefenceName, out float last) && c.Now - last < c.Settings.FadeOutTime)
            return new DefenceOrder(0, "cloud already up");
        return new DefenceOrder(Mathf.Min(c.Settings.RoundsPerResponse, d.Ready), t.Fast ? "supersonic, 5 nm" : "subsonic, 3 nm");
    }

    public static DefenceOrder HoldFire(Track t, IDefence d) => DefenceOrder.Hold;
}

/// <summary>
/// Seduction chaff from the ship's fixed decoy launchers (spec: docs/specs/chaff_design_spec.md). Works on any
/// model that follows the naming convention: launcher X (e.g. "Chaff_S", "Chaff_P") with muzzle empties
/// X_Muzzle_N and loaded cartridges X_Round_N (hidden once fired); the firing axis is round -> muzzle.
/// Each frame it reads the ship's <see cref="ThreatPicture"/> and asks the <see cref="Doctrine"/> hook about each
/// track. On an order it picks the loaded tube whose cloud will pull the threat's line furthest from the ship,
/// fires a cartridge (mortar shot, ballistic arc), and the cartridge bursts at <see cref="ChaffSettings.BurstHeight"/>
/// into a <see cref="ChaffCloud"/>. Once the cloud has bloomed, every incoming missile whose seeker type is on
/// <see cref="ChaffSettings.AffectedSeekerTypes"/> rolls <see cref="ChaffSettings.SeductionChance"/> and, if
/// lured, turns to the cloud, flies through and runs on until its fuel is gone.
/// </summary>
public partial class ChaffLauncher : Node, IDefence
{
    public Ship Ship { get; set; }
    public Node World;
    public ChaffSettings Settings = ChaffSettings.Default;
    public string[] Launchers = { "Chaff_S", "Chaff_P" };
    /// <summary>Tubes per mount when a decoy launcher uses a single muzzle empty (e.g. Type 054B 24-tube Type 726-4).</summary>
    public int TubesPerSingleMuzzle = 24;
    public string DefenceName => "Chaff";
    public bool Enabled = true;
    public DoctrineHook Doctrine = ChaffDoctrine.Default;
    /// <summary>Seeker-type hook: can this threat be lured by chaff? Default: its seeker type is on the settings list.</summary>
    public Func<IThreat, bool> Susceptible;
    /// <summary>Test runs only: forces the seduction roll (1 = always lured, 0 = never).</summary>
    public float? RollOverride;

    public event Action<ChaffRound> Launched;
    public event Action<ChaffCloud> CloudFormed;
    /// <summary>A missile was lured onto a cloud (threat, cloud).</summary>
    public event Action<IThreat, ChaffCloud> Seduced;

    public sealed class Tube
    {
        public string Launcher;
        public int Index;
        public Node3D Muzzle, Round;
        public bool Fired;
    }

    public readonly List<Tube> Tubes = new();
    public ThreatPicture Picture { get; private set; }
    public int Ready { get; private set; }
    public int Fired { get; private set; }
    public int Lured;
    public float Now { get; private set; }
    public float MinRange => 0f;
    /// <summary>Trigger range of the track the doctrine is being asked about (3 nm or 5 nm by speed class).</summary>
    public float MaxRange => _rangeQuery;
    private float _rangeQuery;

    private readonly List<ChaffCloud> _clouds = new();
    private readonly HashSet<(ulong, ulong)> _rolled = new();
    private readonly RandomNumberGenerator _rng = new();
    private bool _busy;

    public override void _Ready()
    {
        _rng.Randomize();
        Susceptible ??= DefaultSusceptible;
        Picture = ThreatPicture.For(Ship);
        Node model = Ship.Rig.Model;
        foreach (string l in Launchers)
        {
            int found = 0;
            for (int k = 1; k <= 24; k++)
            {
                if (model.FindChild($"{l}_Muzzle_{k}", true, false) is not Node3D mz) break;
                Tubes.Add(new Tube { Launcher = l, Index = k, Muzzle = mz, Round = model.FindChild($"{l}_Round_{k}", true, false) as Node3D });
                found++;
            }
            if (found == 0 && model.FindChild($"{l}_Muzzle", true, false) is Node3D singleMz)
            {
                for (int k = 1; k <= TubesPerSingleMuzzle; k++)
                    Tubes.Add(new Tube { Launcher = l, Index = k, Muzzle = singleMz, Round = null });
            }
        }
        Ready = Tubes.Count;
        GD.Print($"ChaffLauncher: {Tubes.Count} tubes on {Ship.Name}");
    }

    public bool DefaultSusceptible(IThreat t)
    {
        string s = t.SeekerType?.Trim() ?? "";
        if (s == "") return false;
        foreach (string a in Settings.AffectedSeekerTypes)
            if (string.Equals(a?.Trim(), s, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    // ---------------------------------------------------------------- IDefence
    public float RangeFor(Track t) => t.Fast ? Settings.FireRangeSupersonic : Settings.FireRangeSubsonic;
    public float Pk(Track t) => Susceptible(t.Threat) ? Settings.SeductionChance : 0f;
    public bool CanEngage(Track t) => Ready > 0 && Tubes.Exists(x => !x.Fired && Ships.Hulls.DamageSystem.IsUp(Ship, x.Launcher)) && (Settings.FireAtAllThreats || Susceptible(t.Threat));

    public Vector3 Axis(Tube t) =>
        t.Round != null ? (t.Muzzle.GlobalPosition - t.Round.GlobalPosition).Normalized() : t.Muzzle.GlobalBasis.Y;

    // ---------------------------------------------------------------- loop
    public override void _Process(double delta)
    {
        Now += (float)delta;
        bool chaffAllowed = Ship == null || Weapons.Doctrine.WarfareCommanderState.ForSide(Ship.Side).FleetChaffPolicy == Weapons.Doctrine.ChaffPolicy.SelfDefense;
        if (Enabled && chaffAllowed && !_busy && Doctrine != null)
        {
            var doc = Ship?.GetNodeOrNull<ShipDoctrineController>("UnitDoctrine");
            foreach (Track t in Picture.Tracks)
            {
                if (doc != null && doc.DoctrineActive)
                {
                    if (doc.SoftKillInhibitedByHardKill(t))
                        continue;
                    if (!doc.EvaluateTriggerRange(WeaponSystemKind.Chaff, t.Threat, t.Range, out float docRangeM))
                        continue;
                    _rangeQuery = docRangeM;
                }
                else
                {
                    _rangeQuery = RangeFor(t);
                }
                DefenceOrder o = Doctrine(t, this);
                if (o.Rounds <= 0) continue;
                t.LastResponse[DefenceName] = Now;
                GD.Print($"Chaff: respond to track at {t.Range:0} m, {t.Speed:0} m/s ({o.Reason}), {o.Rounds} round(s), seeker '{t.SeekerType}' {(Susceptible(t.Threat) ? "affected" : "not affected")}");
                _ = FireSalvo(t, o.Rounds);
                break;
            }
        }
        SeductionCheck();
    }

    private async Task FireSalvo(Track t, int n)
    {
        _busy = true;
        for (int i = 0; i < n; i++)
        {
            Tube tube = PickTube(t);
            if (tube == null) break;
            Fire(tube);
            if (i < n - 1) await ToSignal(GetTree().CreateTimer(Settings.RoundInterval, false), SceneTreeTimer.SignalName.Timeout);
        }
        _busy = false;
    }

    /// <summary>Where a cartridge fired now from this tube would burst, and after how long.</summary>
    public (Vector3 at, float fuze) PredictBurst(Tube tube)
    {
        Vector3 v = Axis(tube) * Settings.MuzzleSpeed + Ship.Forward * Ship.Speed;
        Vector3 p0 = tube.Muzzle.GlobalPosition;
        float fuze = FuzeTime(p0.Y, v.Y);
        return (p0 + v * fuze + Vector3.Down * 0.5f * Missile.G * fuze * fuze, fuze);
    }

    /// <summary>Seconds until the round falls through the burst height (or reaches the top of its arc if lower).</summary>
    public float FuzeTime(float y0, float vy)
    {
        float g = Missile.G, dh = Settings.BurstHeight - y0;
        float disc = vy * vy - 2f * g * dh;
        if (vy <= 0f || disc < 0f) return Mathf.Max(vy / g, 0.3f);
        return (vy + Mathf.Sqrt(disc)) / g;
    }

    /// <summary>"The appropriate angle": for each loaded tube, predict the cloud and the threat's straight line
    /// through it, and choose the tube that leaves the ship furthest from that line (ties: the downwind side).</summary>
    public Tube PickTube(Track t)
    {
        Tube best = null;
        float bestScore = float.MinValue;
        Vector3 wind = F.WindVelocity();
        Vector3 shipV = Ship.Forward * Ship.Speed;
        float spd = Mathf.Max(t.Speed, 50f);
        foreach (Tube tube in Tubes)
        {
            if (tube.Fired || !Ships.Hulls.DamageSystem.IsUp(Ship, tube.Launcher)) continue;
            var (burst, fuze) = PredictBurst(tube);
            // the threat reaches the cloud about when it would have reached the ship
            float tArr = Mathf.Max(t.Position.DistanceTo(burst) / spd, fuze + Settings.BloomTime);
            Vector3 cloud = burst + (wind + Vector3.Down * Settings.SinkRate) * (tArr - fuze);
            Vector3 u = ((cloud - t.Position) with { Y = 0 }).Normalized();
            Vector3 ship = Ship.GlobalPosition + shipV * tArr;
            // closest approach between the missile running on along u from the cloud, and the ship sailing on
            Vector3 rel = (ship - cloud) with { Y = 0 };
            Vector3 rv = shipV - u * spd;
            float tc = rv.LengthSquared() > 1e-3f ? Mathf.Max(0f, -rel.Dot(rv) / rv.LengthSquared()) : 0f;
            float miss = (rel + rv * tc).Length();
            float score = Mathf.Min(miss, 600f) + (wind.LengthSquared() > 0.01f ? Axis(tube).Dot(wind.Normalized()) * 5f : 0f)
                          + (tube.Index <= 3 ? 1f : 0f);   // lower (45 deg) bank first: same burst point, more rounds left on top
            if (score > bestScore) { bestScore = score; best = tube; }
        }
        return best;
    }

    /// <summary>Test runs: removes every cloud this launcher made.</summary>
    public void ClearClouds()
    {
        foreach (ChaffCloud c in _clouds)
            if (IsInstanceValid(c)) c.Remove();
        _clouds.Clear();
    }

    public int ExpendedCount => Tubes.Count - Ready;

    public bool ReloadOneRound()
    {
        foreach (Tube t in Tubes)
        {
            if (!t.Fired) continue;
            t.Fired = false;
            if (t.Round != null && IsInstanceValid(t.Round)) t.Round.Visible = true;
            Ready = Mathf.Min(Ready + 1, Tubes.Count);
            return true;
        }
        return false;
    }

    public int ExpendRounds(int count)
    {
        int n = 0;
        foreach (Tube t in Tubes)
        {
            if (n >= count) break;
            if (t.Fired) continue;
            t.Fired = true;
            if (t.Round != null && IsInstanceValid(t.Round)) t.Round.Visible = false;
            Ready = Mathf.Max(0, Ready - 1);
            Fired++;
            n++;
        }
        return n;
    }

    public void Reload()
    {
        foreach (Tube t in Tubes)
        {
            t.Fired = false;
            if (t.Round != null) t.Round.Visible = true;
        }
        Ready = Tubes.Count;
    }

    // ---------------------------------------------------------------- firing
    public ChaffRound Fire(Tube tube)
    {
        tube.Fired = true;
        Ready--;
        Fired++;
        Vector3 dir = Axis(tube);
        Vector3 mouth = tube.Muzzle.GlobalPosition;
        Vector3 shipVel = Ship.Forward * Ship.Speed;
        var (burst, fuze) = PredictBurst(tube);
        var round = new ChaffRound
        {
            Name = "ChaffRound", Velocity = dir * Settings.MuzzleSpeed + shipVel, Fuze = fuze, Launcher = this,
            TopLevel = true, Transform = new Transform3D(Basis.LookingAt(dir, Mathf.Abs(dir.Y) > 0.99f ? Vector3.Forward : Vector3.Up), mouth - dir * 0.3f),
        };
        World.AddChild(round);
        if (tube.Round != null) tube.Round.Visible = false;
        GD.Print($"Chaff: fired {tube.Launcher}_{tube.Index} fuze {fuze:0.00} s, burst expected at {burst} ({(burst - mouth).Length():0} m from the tube)");
        Launched?.Invoke(round);
        LaunchFx(mouth, dir, shipVel);
        return round;
    }

    private void LaunchFx(Vector3 mouth, Vector3 dir, Vector3 shipVel)
    {
        Basis along = Explosion.BasisFromY(dir);
        Vector3 wind = F.WindVelocity();
        Sfx.Play(World, ChaffSfx.Launch, mouth);
        // muzzle flash: a ragged 1.2 m tongue along the axis for 0.08 s, near-white core, orange edge
        F.Burst(World, new F.Spec
        {
            Amount = 2, LifeMin = 0.07f, LifeMax = 0.09f, EmitBox = Vector3.Zero, SpeedMin = 0f, SpeedMax = 0f, Tau = 100f, Velocity = shipVel, Inherit = 1f,
            SizeStart = 0.8f, SizeEnd = 1f, Draw = F.Draw.Glow, Intensity = 5f, CoolTime = 0.1f, HotColor = new Color(1f, 0.95f, 0.75f),
            ColdColor = new Color(1f, 0.6f, 0.19f), VisibleRadius = 400f, EmitTime = 0f, FixedFps = 60, MinAngle = 0.0015f,
        }, mouth + dir * 0.45f, along, "ChaffMuzzleFlash");
        F.Burst(World, new F.Spec
        {
            Amount = 5, LifeMin = 0.07f, LifeMax = 0.1f, EmitBox = new Vector3(0.05f, 0, 0), Direction = Vector3.Up, Spread = 10f,
            SpeedMin = 6f, SpeedMax = 14f, Tau = 0.15f, Velocity = shipVel, Inherit = 1f, SizeStart = 0.3f, SizeEnd = 0.55f, FadeIn = 0.01f, FadeOut = 0.5f,
            Draw = F.Draw.Fireball, Heat = 10f, HeatBias = 0.3f, VisibleRadius = 60f, EmitTime = 0.03f, FixedFps = 60, SoftDistance = 0.3f, MinAngle = 0.001f,
        }, mouth + dir * 0.15f, along, "ChaffMuzzleFire");
        F.Light(World, mouth + dir * 0.6f, new Color(1f, 0.82f, 0.55f), 4f, 6f, 0.05f, 0.12f);
        // a ragged 1.2 m flame tongue as a mesh, drawn on the firing frame itself
        var tongue = F.Flame(9f, new Color(1f, 0.95f, 0.75f), new Color(1f, 0.75f, 0.35f), new Color(1f, 0.6f, 0.19f), 0f);
        tongue.Scale = new Vector3(0.22f, 0.22f, 1.2f);
        var holder = new Node3D { Name = "ChaffFlash", TopLevel = true, Transform = new Transform3D(Basis.LookingAt(-dir, Mathf.Abs(dir.Y) > 0.99f ? Vector3.Forward : Vector3.Up), mouth) };
        holder.AddChild(tongue);
        World.AddChild(holder);
        F.FreeAfter(holder, 0.09f);
        // propellant smoke: a grey-white jet along the axis, slowing hard, rolling into a 3-4 m ball that the
        // relative wind carries aft; gone in about 3 s
        F.Burst(World, new F.Spec
        {
            Amount = 9, LifeMin = 2f, LifeMax = 3f, EmitBox = new Vector3(0.08f, 0, 0), Direction = Vector3.Up, Spread = 8f,
            SpeedMin = 5f, SpeedMax = 15f, Tau = 0.25f, Wind = wind, RiseStart = 0.2f, RiseEnd = 0.3f, Swirl = 0.3f,
            SizeStart = 0.35f, SizeEnd = 2f, SizeRand = 0.3f, GrowthPow = 3f, FadeIn = 0.02f, FadeOut = 0.8f, Opacity = 0.45f,
            ColorStart = new Color(0.68f, 0.68f, 0.66f), ColorEnd = new Color(0.74f, 0.74f, 0.72f), Translucency = 0.45f, Roundness = 0.3f,
            Velocity = shipVel, Inherit = 0.15f, VisibleRadius = 600f, EmitTime = 0.08f, SoftDistance = 0.5f, MinAngle = 0.003f,
        }, mouth + dir * 0.3f, along, "ChaffLaunchSmoke");
    }

    internal void Burst(ChaffRound r, Vector3 at, Vector3 dir)
    {
        // position before AddChild: _Ready (which places the effects) runs inside it; the world sits at the origin
        var cloud = new ChaffCloud { Name = "ChaffCloud", OwnerShip = Ship, Settings = Settings, BurstDir = dir with { Y = 0 }, Position = at };
        World.AddChild(cloud);
        Sfx.Play(World, ChaffSfx.Burst, at);
        _clouds.Add(cloud);
        GD.Print($"Chaff: burst at {at} ({at.Y:0.0} m up), {Ship.GlobalPosition.DistanceTo(at):0} m from the ship");
        CloudFormed?.Invoke(cloud);
    }

    // ---------------------------------------------------------------- seduction
    private void SeductionCheck()
    {
        for (int i = _clouds.Count - 1; i >= 0; i--)
            if (!IsInstanceValid(_clouds[i]) || !_clouds[i].DecoyAlive) _clouds.RemoveAt(i);
        foreach (ChaffCloud c in _clouds)
        {
            if (c.Bloom < 0.6f) continue;
            foreach (IThreat th in ThreatPicture.InFlight)
            {
                if (!th.ThreatAlive || th.Seduced || !Susceptible(th)) continue;
                // Unified Seeker-vs-Countermeasure matrix: PassiveIir and AntiRadiation are immune to RF chaff
                float cmChance = CountermeasureRules.Load().EvaluateChaffSeduction(th.SeekerFamily, th.EccmGrade, 1f);
                if (cmChance <= 0f) continue;
                // the missile's seeker must be on and see the cloud (cone width and range from its own settings)
                if (!th.SeekerSees(c.DecoyPosition)) continue;
                float chance = Settings.ChanceAt(c.Age);
                if (chance <= 0f) continue;
                // only threats this ship is defending against (aimed at it, or passing close)
                bool ours = false;
                foreach (Track t in Picture.Tracks)
                    if (t.Threat == th) { ours = true; break; }
                if (!ours) continue;
                ulong id = th is GodotObject go ? go.GetInstanceId() : (ulong)th.GetHashCode();
                if (!_rolled.Add((id, c.GetInstanceId()))) continue;
                float roll = RollOverride ?? chance;
                bool lured = _rng.Randf() < roll;
                GD.Print($"Chaff: seduction roll {(lured ? "LURED" : "not lured")} (chance {roll:0.00}) threat at {th.ThreatPosition.DistanceTo(c.DecoyPosition):0} m from the cloud");
                if (lured && th.Seduce(c))
                {
                    Lured++;
                    Seduced?.Invoke(th, c);
                }
            }
        }
    }
}

/// <summary>Sounds for chaff, from Takeru's takes in Generated Assets/Sounds: chaff_launch1/2.mp3 -> chaff_launch_1/2.ogg,
/// chaff1.mp3 -> chaff_burst_1.ogg.</summary>
public static class ChaffSfx
{
    public static readonly Sfx.Def Launch = new() { Takes = new[] { "chaff_launch_1.ogg", "chaff_launch_2.ogg" }, Db = -2f, UnitSize = 60f, MaxDistance = 2500f, PitchRand = 0.04f, DistantMuffled = true };
    public static readonly Sfx.Def Burst = new() { Takes = new[] { "chaff_burst_1.ogg" }, Db = -2f, UnitSize = 70f, MaxDistance = 3000f, PitchRand = 0.04f, DistantMuffled = true };
}

/// <summary>A chaff cartridge in flight: the tube's own cartridge model on a ballistic arc (inherits the ship's
/// speed), a short broken propellant wisp, burst on the fuze.</summary>
public partial class ChaffRound : Node3D
{
    public Vector3 Velocity;
    public float Fuze;
    public ChaffLauncher Launcher;
    public float T { get; private set; }
    private Vector3 _p0, _v0;
    private F.Emitter _wisp;
    private Node3D _body;
    private const float FarMinAngle = 0.0018f, Width = 0.13f;

    public override void _Ready()
    {
        // the cartridge model (tools/blender/chaff/build_chaff_round.py): origin on the base, nose along -Z
        _body = GD.Load<PackedScene>("res://assets/weapons/chaff/chaff_round.gltf").Instantiate<Node3D>();
        AddChild(_body);
        _body.Position = new Vector3(0, 0, 0.6f);      // centred on the flight point
        foreach (Node n in _body.FindChildren("*", "MeshInstance3D", true, false))
            ((MeshInstance3D)n).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        _wisp = F.Make(new F.Spec
        {
            Amount = 60, LifeMin = 0.7f, LifeMax = 1.1f, EmitBox = new Vector3(0.05f, 0, 0), Direction = Vector3.Back, Spread = 20f,
            SpeedMin = 0.5f, SpeedMax = 1.5f, Tau = 0.5f, Wind = F.WindVelocity(), SizeStart = 0.15f, SizeEnd = 0.5f, FadeIn = 0.02f, FadeOut = 0.7f,
            Opacity = 0.35f, ColorStart = new Color(0.8f, 0.8f, 0.78f), ColorEnd = new Color(0.82f, 0.82f, 0.8f), VisibleRadius = 400f,
            MinAngle = 0.0015f, FixedFps = 60,
        }, "ChaffWisp");
        AddChild(_wisp);
        _wisp.Emitting = true;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (T == 0f) { _p0 = GlobalPosition; _v0 = Velocity; }
        T += dt;
        // exact ballistic arc (no drag), so the burst lands where the fuze was set for
        Velocity = _v0 + Vector3.Down * Missile.G * T;
        GlobalPosition = _p0 + _v0 * T + Vector3.Down * 0.5f * Missile.G * T * T;
        if (Velocity.LengthSquared() > 1f)
            GlobalBasis = Basis.LookingAt(Velocity.Normalized(), Mathf.Abs(Velocity.Normalized().Y) > 0.99f ? Vector3.Forward : Vector3.Up);
        if (_wisp != null && IsInstanceValid(_wisp))
        {
            _wisp.Trail(dt);
            if (T > 0.45f) _wisp.Emitting = false;       // only the first ~15 m
        }
        if (_body != null && GetViewport().GetCamera3D() is Camera3D cam)
        {
            float k = Mathf.Max(1f, GlobalPosition.DistanceTo(cam.GlobalPosition) * FarMinAngle / Width);
            _body.Scale = new Vector3(k, k, Mathf.Max(1f, k * 0.5f));
            _body.Position = new Vector3(0, 0, 0.6f * _body.Scale.Z);
        }
        if (T >= Fuze)
        {
            Launcher?.Burst(this, GlobalPosition, Velocity.Normalized());
            if (_wisp != null && IsInstanceValid(_wisp))
            {
                // leave the wisp to fade in the world
                Transform3D tt = _wisp.GlobalTransform;
                RemoveChild(_wisp);
                GetParent().AddChild(_wisp);
                _wisp.GlobalTransform = tt;
                F.FreeAfter(_wisp, 1.5f);
            }
            QueueFree();
        }
    }
}
