using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Sensors.Link;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons.Doctrine;
using F = NavalWargame.Weapons.Fx.Fx;

namespace NavalWargame.Weapons;

/// <summary>Stock doctrine hooks for hard-kill point defence. Assign one to <see cref="PointDefenceLauncher.Doctrine"/>
/// or write your own with the same signature.</summary>
public static class PointDefenceDoctrine
{
    /// <summary>Single-round hit chance at or above this counts as high: salvo of 2. Below it: salvo of 3.</summary>
    public const float HighPk = 0.9f;

    public static int SalvoFor(float pk) => pk >= HighPk ? 2 : 3;

    /// <summary>
    /// Shoot, look, shoot: engage every incoming projectile the mount can bear on as soon as it is inside the
    /// weapon's range, with a salvo sized by the hit chance, then wait for that salvo's result before firing again.
    /// </summary>
    public static DefenceOrder Default(Track t, IDefence d)
    {
        if (d.Ready <= 0) return new DefenceOrder(0, "empty");
        if (t.Committed > 0) return new DefenceOrder(0, "salvo in flight");
        if (t.Range > d.MaxRange) return new DefenceOrder(0, "outside range");
        if (t.Range < d.MinRange) return new DefenceOrder(0, "inside minimum range");
        if (!d.CanEngage(t)) return new DefenceOrder(0, "cannot bear");
        float pk = d.Pk(t);
        return new DefenceOrder(Mathf.Min(SalvoFor(pk), d.Ready), $"pk {pk:0.00}");
    }

    /// <summary>Weapons tight: never fires.</summary>
    public static DefenceOrder HoldFire(Track t, IDefence d) => DefenceOrder.Hold;
}

/// <summary>
/// A slewable point-defence missile mount (the LCS 2's "SeaRAM") on any ship model that follows the naming
/// convention: mount X with X_Train / X_Elev (ModelRig), cells X_N (mouth empties), X_Round_N (the visible
/// seeker tip, hidden once fired) and X_Cover_N (hinged covers); N may be zero-padded.
/// Each frame it reads the ship's <see cref="ThreatPicture"/>, asks the <see cref="Doctrine"/> hook what to do
/// about each track, slews the mount onto the predicted intercept point and fires the ordered salvo one round
/// every <see cref="SalvoInterval"/> seconds. A fired cell stays open, empty and sooted.
/// Look and timings: docs/specs/searam_design_spec.md.
/// </summary>
public partial class PointDefenceLauncher : Node, IDefence
{
    public Ship Ship { get; set; }
    public Node World;
    public string Mount = "SeaRAM";
    /// <summary>Optional tuning resource (e.g. HHQ-10 `res://weapons/hhq10_settings.tres`). Null uses SeaRAM defaults.</summary>
    public PointDefenceSettings Settings;
    public string DefenceName => Settings?.ShortName ?? Mount;

    // ---- game tuning
    /// <summary>Single-round hit chance against slow (subsonic) and fast (supersonic) projectiles.</summary>
    public float PkSlow = 0.95f, PkFast = 0.80f;
    public float MinRange { get; set; } = 400f;
    public float MaxRange { get; set; } = 5000f;
    public float SalvoInterval = 0.4f;
    /// <summary>The mount fires when its tubes are within this angle (deg) of the aim line.</summary>
    public float AimTolerance = 3f;
    /// <summary>Seconds without any track before the mount returns to its stowed pose.</summary>
    public float StowAfter = 6f;
    public bool Enabled = true;
    /// <summary>Test runs only: the hit chance each round rolls against, without changing the doctrine's salvo size.</summary>
    public float? RollOverride;

    /// <summary>The doctrine hook: decides when to fire and how many rounds. See <see cref="PointDefenceDoctrine"/>.</summary>
    public DoctrineHook Doctrine = PointDefenceDoctrine.Default;

    public sealed class Cell
    {
        public int Index;
        public Node3D Mouth, Round, Cover;
        public Basis CoverRest;
        public bool Fired;
    }

    public readonly List<Cell> Cells = new();
    public ThreatPicture Picture { get; private set; }
    public int Ready { get; private set; }
    public int Fired { get; private set; }
    public int Kills, Misses, Wasted;
    /// <summary>Raised for every round that leaves a tube.</summary>
    public event System.Action<Interceptor> Launched;

    private ModelRig.Mount _mount;
    private Node3D _muzzle;
    private readonly Queue<Track> _orders = new();
    private float _sinceShot = 100f, _idle;
    private float _faceSoot;
    private readonly RandomNumberGenerator _rng = new();

    public override void _Ready()
    {
        _rng.Randomize();
        if (Settings != null)
        {
            MinRange = Settings.MinRange;
            MaxRange = Settings.MaxRange;
            PkSlow = Settings.PkSlow;
            PkFast = Settings.PkFast;
            SalvoInterval = Settings.SalvoInterval;
        }
        Picture = ThreatPicture.For(Ship);
        Node model = Ship.Rig.Model;
        Ship.Rig.Mounts.TryGetValue(Mount, out _mount);
        _muzzle = model.FindChild($"{Mount}_Muzzle", true, false) as Node3D;
        for (int k = 1; k <= 64; k++)
        {
            var mouth = Find(model, $"{Mount}_", k) ?? Find(model, $"{Mount}_Muzzle_", k);
            if (mouth == null) break;
            var round = Find(model, $"{Mount}_Round_", k);
            var cover = Find(model, $"{Mount}_Cover_", k);
            Cells.Add(new Cell { Index = k, Mouth = mouth, Round = round, Cover = cover, CoverRest = cover?.Basis ?? Basis.Identity });
        }
        // Single-muzzle multi-cell fallback (e.g. Type 054B 24-cell HHQ-10 box with HHQ10_Muzzle)
        if (Cells.Count == 0 && _muzzle != null && Settings != null && Settings.CellCount > 0)
        {
            for (int k = 1; k <= Settings.CellCount; k++)
                Cells.Add(new Cell { Index = k, Mouth = _muzzle, CoverRest = Basis.Identity });
        }
        Ready = Cells.Count;
        GD.Print($"PointDefenceLauncher {DefenceName}: {Cells.Count} cells on {Ship.Name}, mount {(_mount != null ? "found" : "MISSING")}");
    }

    private static Node3D Find(Node model, string prefix, int k) =>
        (model.FindChild($"{prefix}{k}", true, false) ?? model.FindChild($"{prefix}{k:00}", true, false)) as Node3D;

    // ---------------------------------------------------------------- IDefence
    public float Pk(Track t) => t.Fast ? PkFast : PkSlow;

    public bool CanEngage(Track t)
    {
        if (_mount?.Train == null || Ready <= 0 || !Ships.Hulls.DamageSystem.IsUp(Ship, Mount)) return false;
        if (t?.Threat?.IsBallisticThreat == true) return false; // RAM / SeaRAM / HHQ-10 cannot intercept plunging ASBMs
        // Point-defense (RAM / SeaRAM / HHQ-10) only engages threats actually closing on own ship (CPA <= 1.5 km)
        Vector3 vFlat = t.Velocity with { Y = 0f };
        float spd = vFlat.Length();
        if (spd > 15f)
        {
            Vector3 vDir = vFlat / spd;
            Vector3 rel = (Ship.GlobalPosition - t.Position) with { Y = 0f };
            float along = rel.Dot(vDir);
            if (along <= 0f) return false;
            float cpa = ((Ship.GlobalPosition - (t.Position + vDir * along)) with { Y = 0f }).Length();
            if (cpa > 1500f) return false;
        }
        if (CecRules.Load().EnforceHorizonAndChannels)
        {
            if (BlindArcs.IsMasked(Ship, Mount, t.Position, out _)) return false;
            var vision = VisionRules.Load();
            float mountHeight = Mathf.Max(MuzzlePos.Y, 6f);
            float threatAlt = Mathf.Max(t.Position.Y, 0f);
            float hDist = new Vector2(t.Position.X - Ship.GlobalPosition.X, t.Position.Z - Ship.GlobalPosition.Z).Length();
            if (hDist > vision.Horizon(mountHeight, threatAlt, SightBy.Radar)) return false;
            if (vision.LandBlocks && Sight.LandBetween(vision, Ship, Ship.GlobalPosition with { Y = 0f }, mountHeight, t.Position with { Y = 0f }, threatAlt))
                return false;
        }
        AimAngles(InterceptPoint(t), out float trainDeg, out float elevDeg);
        var l = _mount.L;
        return trainDeg >= l.TrainMin && trainDeg <= l.TrainMax && elevDeg >= l.ElevMin && elevDeg <= l.ElevMax;
    }

    // ---------------------------------------------------------------- aiming
    private Vector3 MuzzlePos => _muzzle != null ? _muzzle.GlobalPosition : Ship.GlobalPosition + Vector3.Up * 20f;

    /// <summary>Where a round fired now would meet the track (straight-line prediction, the round's speed profile).</summary>
    public Vector3 InterceptPoint(Track t)
    {
        Vector3 from = MuzzlePos;
        float tt = 2f;
        Vector3 p = t.Position;
        for (int i = 0; i < 5; i++)
        {
            p = t.Position + t.Velocity * tt;
            tt = Interceptor.TimeToFly((p - from).Length(), Settings);
        }
        if (p.Y < 4f) p.Y = 4f;
        return p;
    }

    /// <summary>Train (deg clockwise from the stowed heading) and elevation (deg) that point the tubes at a world point.</summary>
    private void AimAngles(Vector3 at, out float trainDeg, out float elevDeg)
    {
        Node3D frame = _mount.Train.GetParent<Node3D>();
        Vector3 d = (frame.GlobalBasis.Orthonormalized().Inverse() * (at - _mount.Train.GlobalPosition)).Normalized();
        float yaw = Mathf.RadToDeg(Mathf.Atan2(d.X, -d.Z));                // clockwise from the model's bow
        trainDeg = Mathf.Wrap(yaw - _mount.L.StowYaw, -180f, 180f);
        elevDeg = Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(d.Y, -1f, 1f)));
    }

    private void Aim(Vector3 at)
    {
        AimAngles(at, out float trainDeg, out float elevDeg);
        Ship.Rig.SetMount(Mount, Mathf.PosMod(trainDeg / 360f, 1f), elevDeg / _mount.L.ElevMax);
    }

    /// <summary>Angle (deg) between where the tubes point now and the line to a world point.</summary>
    private float AimError(Vector3 at)
    {
        Node3D tubes = _mount.Elev ?? _mount.Train;
        return Mathf.RadToDeg((-tubes.GlobalBasis.Z).Normalized().AngleTo((at - tubes.GlobalPosition).Normalized()));
    }

    // ---------------------------------------------------------------- engagement loop
    public override void _Process(double delta)
    {
        if (_mount?.Train == null) return;
        float dt = (float)delta;
        _sinceShot += dt;

        // drop orders whose track is gone (hit the ship, shot down by an earlier round)
        while (_orders.Count > 0 && !_orders.Peek().Alive)
        {
            Track dead = _orders.Dequeue();
            dead.Committed--;
        }

        // ask the doctrine about every track, nearest arrival first
        if (Enabled && _orders.Count == 0 && Doctrine != null)
        {
            var doc = Ship?.GetNodeOrNull<ShipDoctrineController>("UnitDoctrine");
            foreach (Track t in Picture.Tracks)
            {
                DefenceOrder o;
                if (doc != null && doc.DoctrineActive)
                {
                    if (t.Range >= MinRange && t.Range <= MaxRange && CanEngage(t)
                        && doc.EvaluateHardKill(WeaponSystemKind.SeaRam, t.Threat, t.Range, t.Committed, t.Resolved, out int docRounds))
                        o = new DefenceOrder(docRounds, "unit doctrine");
                    else
                        o = DefenceOrder.Hold;
                }
                else
                {
                    o = Doctrine(t, this);
                }
                int n = Mathf.Min(o.Rounds, Ready - _orders.Count);
                if (n <= 0) continue;
                for (int i = 0; i < n; i++) _orders.Enqueue(t);
                t.Committed += n;
                GD.Print($"{Mount}: engage track at {t.Range:0} m, {t.Speed:0} m/s ({(t.Fast ? "fast" : "slow")}), salvo {n} ({o.Reason})");
                break;
            }
        }

        // point the mount: at the ordered track, else at the most urgent track it could engage, else stow
        Track aimAt = _orders.Count > 0 ? _orders.Peek() : null;
        if (aimAt == null && Enabled)
            foreach (Track t in Picture.Tracks)
                if (CanEngage(t)) { aimAt = t; break; }
        if (aimAt != null)
        {
            _idle = 0f;
            Vector3 ip = InterceptPoint(aimAt);
            Aim(ip);
            if (_orders.Count > 0 && _sinceShot >= SalvoInterval && AimError(ip) < AimTolerance)
            {
                Cell c = NextCell();
                Track t = _orders.Dequeue();
                if (c == null) t.Committed--;
                else
                {
                    _sinceShot = 0f;
                    _ = FireCell(c, t);
                }
            }
        }
        else
        {
            _idle += dt;
            if (_idle > StowAfter) Ship.Rig.SetMount(Mount, 0f, 0f);
        }
    }

    public Cell NextCell()
    {
        foreach (Cell c in Cells)
            if (!c.Fired) return c;
        return null;
    }

    /// <summary>Reloads every tube: rounds back, covers closed, soot cleaned off.</summary>
    public void Reload()
    {
        foreach (Cell c in Cells)
        {
            c.Fired = false;
            if (c.Round != null) c.Round.Visible = true;
            SetCover(c, 0f);
            foreach (Node n in c.Mouth.GetChildren())
                if (n is Decal) n.QueueFree();
        }
        Ready = Cells.Count;
        _faceSoot = 0f;
        if (_face != null) _face.Modulate = new Color(1, 1, 1, 0f);
    }

    /// <summary>Firing axis (world) of a cell: out of the tube.</summary>
    public Vector3 Axis(Cell c)
    {
        Node3D tubes = _mount?.Elev ?? c.Mouth;
        return (-tubes.GlobalBasis.Z).Normalized();
    }

    private async Task Wait(float s) => await ToSignal(GetTree().CreateTimer(s, false), SceneTreeTimer.SignalName.Timeout);

    private static void SetCover(Cell c, float open01)
    {
        // 95 deg, not more: a wider swing would put the disc in the path of the round in the row above
        if (c.Cover != null && IsInstanceValid(c.Cover)) c.Cover.Basis = c.CoverRest * new Basis(Vector3.Right, Mathf.DegToRad(95f * open01));
    }

    /// <summary>Flips the cover (0.15 s), shows the seeker tip for a moment, then launches the round.</summary>
    private async Task FireCell(Cell c, Track t)
    {
        c.Fired = true;
        Ready--;
        for (float k = 0f; k < 0.15f; k += (float)GetProcessDeltaTime())
        {
            SetCover(c, Mathf.SmoothStep(0f, 1f, k / 0.15f));
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        SetCover(c, 1f);
        await Wait(0.15f);
        if (!IsInstanceValid(c.Mouth)) return;
        Launch(c, t);
    }

    private void Launch(Cell c, Track t)
    {
        Vector3 dir = Axis(c);
        Vector3 mouth = c.Mouth.GlobalPosition;
        Vector3 shipVel = Ship.Forward * Ship.Speed;
        if (c.Round != null) c.Round.Visible = false;
        Fired++;

        var m = new Interceptor
        {
            Name = DefenceName, Settings = Settings, Track = t, Pk = RollOverride ?? Pk(t), Owner = this, TubeFrame = c.Mouth, TubeDir = dir, CarrierVelocity = shipVel,
            Seed = _rng.Randf(),
        };
        World.AddChild(m);
        Launched?.Invoke(m);

        Basis along = Explosion.BasisFromY(dir);
        Vector3 wind = F.WindVelocity();
        Sfx.Play(World, InterceptFx.LaunchSfx, mouth);

        // flash at the mouth around the leaving round (0.5 m, yellow-white, a blink) and a lick of flame
        F.Burst(World, new F.Spec
        {
            Amount = 2, LifeMin = 0.08f, LifeMax = 0.11f, EmitBox = Vector3.Zero, SpeedMin = 0f, SpeedMax = 0f, Tau = 100f, Velocity = shipVel, Inherit = 1f,
            SizeStart = 0.7f, SizeEnd = 1.1f, Draw = F.Draw.Glow, Intensity = 5f, CoolTime = 0.1f, HotColor = new Color(1f, 0.94f, 0.78f),
            ColdColor = new Color(1f, 0.7f, 0.35f), VisibleRadius = 10f, EmitTime = 0f, FixedFps = 60, MinAngle = 0.001f,
        }, mouth + dir * 0.2f, along, "RamMuzzleFlash");
        F.Burst(World, new F.Spec
        {
            Amount = 3, LifeMin = 0.08f, LifeMax = 0.12f, EmitBox = new Vector3(0.04f, 0, 0), Direction = Vector3.Up, Spread = 12f,
            SpeedMin = 3f, SpeedMax = 7f, Tau = 0.3f, Velocity = shipVel, Inherit = 1f, SizeStart = 0.25f, SizeEnd = 0.45f, FadeIn = 0.01f, FadeOut = 0.5f,
            Draw = F.Draw.Fireball, Heat = 10f, HeatBias = 0.35f, VisibleRadius = 12f, EmitTime = 0.05f, FixedFps = 60, SoftDistance = 0.3f, MinAngle = 0.0008f,
        }, mouth + dir * 0.2f, along, "RamMuzzleFire");

        // launch puff: 12-16 cool white-grey puffs thrown 3-4 m along the axis, a cloud ~4 m wide, haze gone by ~7 s
        F.Burst(World, new F.Spec
        {
            Amount = 16, LifeMin = 3f, LifeMax = 6f, EmitBox = new Vector3(0.25f, 0, 0), Direction = Vector3.Up, Spread = 30f,
            SpeedMin = 3f, SpeedMax = 9f, Tau = 0.4f, Wind = wind, RiseStart = 0.4f, RiseEnd = 0.3f, Swirl = 0.4f,
            SizeStart = 0.7f, SizeEnd = 2.8f, SizeRand = 0.3f, GrowthPow = 3f, FadeIn = 0.03f, FadeOut = 0.7f, Opacity = 0.85f, Density = 1.5f, MinAngle = 0.006f,
            ColorStart = new Color(0.62f, 0.6f, 0.57f), ColorEnd = new Color(0.8f, 0.79f, 0.77f),
            Emission = 0.25f, EmissionDecay = 0.05f, EmissionCore = 0.8f, EmissionColor = new Color(1f, 0.85f, 0.65f), Translucency = 0.5f,
            Velocity = shipVel, Inherit = 0.75f, VisibleRadius = 25f, EmitTime = 0.2f, SoftDistance = 0.6f,
        }, mouth + dir * 0.5f, along, "RamLaunchPuff");

        // rear vent: a short grey-white jet out of the back of the box, no fireball
        Vector3 rear = mouth - dir * 2.5f;
        F.Burst(World, new F.Spec
        {
            Amount = 7, LifeMin = 1.2f, LifeMax = 2.2f, EmitBox = new Vector3(0.15f, 0, 0), Direction = Vector3.Up, Spread = 14f,
            SpeedMin = 4f, SpeedMax = 9f, Tau = 0.3f, Wind = wind, RiseStart = 0.3f, SizeStart = 0.4f, SizeEnd = 1.5f, GrowthPow = 2.5f,
            FadeIn = 0.02f, FadeOut = 0.65f, Opacity = 0.4f, ColorStart = new Color(0.72f, 0.71f, 0.69f), ColorEnd = new Color(0.82f, 0.81f, 0.8f),
            Emission = 0.12f, EmissionDecay = 0.04f, EmissionColor = new Color(1f, 0.85f, 0.65f), Translucency = 0.5f,
            Velocity = shipVel, Inherit = 0.75f, VisibleRadius = 15f, EmitTime = 0.2f, SoftDistance = 0.5f,
        }, rear, Explosion.BasisFromY(-dir), "RamRearVent");

        F.Light(World, mouth + dir * 0.6f, new Color(1f, 0.8f, 0.5f), 12f, 5f, 0.1f, 0.5f);

        // soot: a feathered ring on this cell's lip reaching onto the neighbouring covers, and the whole face greys
        var ring = new Decal
        {
            TextureAlbedo = GD.Load<Texture2D>("res://assets/effects/soot_ring.png"), Size = new Vector3(0.62f, 0.35f, 0.62f),
            Modulate = new Color(1, 1, 1, 1f), AlbedoMix = 1f, UpperFade = 0.3f, LowerFade = 0.3f,
        };
        c.Mouth.AddChild(ring);
        ring.GlobalTransform = new Transform3D(along, mouth - dir * 0.04f);
        _faceSoot = Mathf.Min(_faceSoot + 0.15f, 0.7f);
        if (_face == null && _muzzle != null)
        {
            _face = new Decal
            {
                TextureAlbedo = GD.Load<Texture2D>("res://assets/effects/soot_fan.png"), Size = new Vector3(1.9f, 0.4f, 1.6f),
                UpperFade = 0.3f, LowerFade = 0.3f,
            };
            _muzzle.AddChild(_face);
            _face.GlobalTransform = new Transform3D(along, _muzzle.GlobalPosition - dir * 0.04f);
        }
        if (_face != null) _face.Modulate = new Color(1, 1, 1, _faceSoot);
    }

    private Decal _face;
}
