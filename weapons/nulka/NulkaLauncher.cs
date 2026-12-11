using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Ships;
using NavalWargame.Weapons.Doctrine;
using NavalWargame.Weapons.Ew;
using F = NavalWargame.Weapons.Fx.Fx;

namespace NavalWargame.Weapons.Nulka;

/// <summary>
/// Modular Mk 53 Decoy Launching System (DLS) for DDG-51 Arleigh Burke and LCS-2 Independence.
/// Mounts twin-canister `mk53_launcher.gltf` pedestals on port &amp; starboard deck sponsons,
/// automatically deploys <see cref="NulkaDecoy"/> rounds against incoming radar-guided missiles via
/// <see cref="ThreatPicture"/>, flips/hides `Canister_Cap_1/2` on launch, spawns rounds out of
/// `Tube_1_Spawn`/`Tube_2_Spawn`, and seduces susceptible threats onto hovering decoys.
/// </summary>
public partial class NulkaLauncher : Node, IDefence
{
    public static readonly List<NulkaLauncher> All = new();
    public Ship Ship { get; set; }
    public Node World;
    public NulkaSettings Settings => _settings ??= NulkaSettings.Load();
    private NulkaSettings _settings;

    public string DefenceName => "Nulka";
    public bool Enabled = true;
    /// <summary>Test runs only: forces the seduction roll (1 = always lured, 0 = never).</summary>
    public float? RollOverride;

    public event Action<NulkaDecoy> Launched;
    public event Action<IThreat, NulkaDecoy> Seduced;

    public sealed class Tube
    {
        public string MountName;
        public int Index;
        public Node3D SpawnNode;
        public Node3D CapNode;
        public bool Fired;
        public bool Starboard;
    }

    public readonly List<Tube> Tubes = new();
    public ThreatPicture Picture { get; private set; }
    public new int Ready { get; private set; }
    public int Fired { get; private set; }
    public int Lured { get; private set; }
    public float Now { get; private set; }
    public float MinRange => 0f;
    public float MaxRange => _rangeQuery;
    private float _rangeQuery = 7500f;

    private readonly List<NulkaDecoy> _decoys = new();
    private readonly HashSet<(ulong, ulong)> _rolled = new();
    private readonly RandomNumberGenerator _rng = new();

    public override void _Ready()
    {
        if (!All.Contains(this)) All.Add(this);
        _rng.Randomize();
        Ship ??= GetParent() as Ship;
        World ??= Ship?.GetParent() ?? GetTree()?.CurrentScene;
        if (Ship == null) return;

        Picture = ThreatPicture.For(Ship);
        MountModularLaunchers();
        Ready = Tubes.Count;
    }

    private void MountModularLaunchers()
    {
        if (Ship == null) return;
        Node3D attachParent = (Node3D)Ship.Rig?.Model ?? Ship;

        // First check if the ship model already carries built-in Mk 53 Nulka muzzles (e.g. LHA-6 Nulka_P_Muzzle_1..4 / Nulka_S_Muzzle_1..4)
        bool foundBuiltIn = false;
        foreach (var (prefix, mountName, stbd) in new[] { ("Nulka_P_Muzzle_", "Mk53_Port", false), ("Nulka_S_Muzzle_", "Mk53_Stbd", true) })
        {
            for (int k = 1; k <= 4; k++)
            {
                if (attachParent.FindChild($"{prefix}{k}", true, false) is Node3D sp)
                {
                    Tubes.Add(new Tube { MountName = mountName, Index = k, SpawnNode = sp, Starboard = stbd });
                    foundBuiltIn = true;
                }
            }
        }
        if (foundBuiltIn) return;

        var s = Settings;
        PackedScene launcherScene = DisplayServer.GetName() != "headless"
            && !string.IsNullOrEmpty(s.LauncherModelPath)
            && ResourceLoader.Exists(s.LauncherModelPath)
            ? GD.Load<PackedScene>(s.LauncherModelPath)
            : null;

        // Deck sponson placements per ship class (port & starboard twin Mk 53 modules = 4 tubes total)
        (string name, Vector3 localPos, float yawDeg, bool stbd)[] mounts;
        string mp = Ship.ModelPath ?? "";
        if (mp.Contains("ddg51", StringComparison.OrdinalIgnoreCase))
        {
            // DDG-51: on the 01 level beside the forward deckhouse, just aft of the Mk 36 SRBOC launchers (Blender
            // (+-7.95, 4.6, 9.1)); the old spot (+-8.4, 6.4, 16) put the starboard launcher inside the forward RHIB
            // (Takeru 2026-12-07). Clearance checked against the model with the launcher's mesh: no contacts.
            mounts = new[]
            {
                ("Mk53_Port", new Vector3(-7.95f, 9.1f, -4.6f), 70f, false),
                ("Mk53_Stbd", new Vector3(7.95f, 9.1f, -4.6f), -70f, true),
            };
        }
        else if (mp.Contains("lcs2", StringComparison.OrdinalIgnoreCase))
        {
            // LCS-2 Independence: Port & Starboard bridge wing sponsons
            mounts = new[]
            {
                ("Mk53_Port", new Vector3(-6.8f, 10.6f, -6.5f), 75f, false),
                ("Mk53_Stbd", new Vector3(6.8f, 10.6f, -6.5f), -75f, true),
            };
        }
        else
        {
            mounts = new[]
            {
                ("Mk53_Port", new Vector3(-Mathf.Max(Ship.Beam * 0.4f, 4f), 6f, 0f), 75f, false),
                ("Mk53_Stbd", new Vector3(Mathf.Max(Ship.Beam * 0.4f, 4f), 6f, 0f), -75f, true),
            };
        }

        foreach (var (mName, localPos, yawDeg, stbd) in mounts)
        {
            var holder = new Node3D
            {
                Name = mName,
                Position = localPos,
                Rotation = new Vector3(0f, Mathf.DegToRad(yawDeg), 0f),
            };
            attachParent.AddChild(holder);
            Callable.From(() => RestOnStructure(holder)).CallDeferred();

            Node3D visual = null;
            if (launcherScene != null)
            {
                visual = launcherScene.Instantiate<Node3D>();
                holder.AddChild(visual);
            }

            for (int k = 1; k <= 2; k++)
            {
                Node3D sp = visual?.FindChild($"Tube_{k}_Spawn", true, false) as Node3D;
                Node3D cap = visual?.FindChild($"Canister_Cap_{k}", true, false) as Node3D;
                if (sp == null)
                {
                    // Headless fallback spawn node tilted 17° forward (73° launch elevation)
                    sp = new Node3D
                    {
                        Name = $"Tube_{k}_Spawn",
                        Position = new Vector3(k == 1 ? -0.14f : 0.14f, 1.8f, 0f),
                        Rotation = new Vector3(Mathf.DegToRad(-17f), 0f, 0f),
                    };
                    holder.AddChild(sp);
                }
                Tubes.Add(new Tube { MountName = mName, Index = k, SpawnNode = sp, CapNode = cap, Starboard = stbd });
            }
        }
    }

    /// <summary>A launcher placed in the air drops onto the structure below it (LCS-2: both stood 4 m above the forward
    /// deck beside the sloped deckhouse face, read as two white slabs floating off the side, part damage hx6).</summary>
    private void RestOnStructure(Node3D holder)
    {
        if (!IsInstanceValid(holder) || !holder.IsInsideTree() || Ship == null) return;
        Vector3 up = Ship.GlobalBasis.Y.Normalized();
        // from a metre above, with the launcher itself hidden: a launcher standing on a deck (DDG-51's 01 level) has
        // its origin at or just under the deck top, and a ray from there missed it and dropped it 2.5 m (hx7)
        bool vis = holder.Visible;
        holder.Visible = false;
        var hit = Damage.HullProbe.Ray(Ship, holder.GlobalPosition + up * 1f, -up, 16f);
        holder.Visible = vis;
        if (!hit.Ok) return;
        float gap = (holder.GlobalPosition - hit.Point).Dot(up);
        if (gap > 0.3f)
        {
            holder.GlobalPosition = hit.Point;
            GD.Print($"Nulka: {Ship.Name} {holder.Name} was {gap:0.0} m above the structure; lowered onto {hit.Mesh?.Name}");
        }
    }

    public bool Susceptible(IThreat t)
    {
        if (t == null) return false;
        // Unified Seeker-vs-Countermeasure matrix: PassiveIir (NSM) and AntiRadiation are immune to Nulka RF seduction
        return CountermeasureRules.Load().EvaluateNulkaSeduction(t.SeekerFamily, t.EccmGrade, 0f) > 0f;
    }

    public float Pk(Track t) => t?.Threat != null
        ? CountermeasureRules.Load().EvaluateNulkaSeduction(t.Threat.SeekerFamily, t.Threat.EccmGrade, 0f)
        : 0f;
    public bool CanEngage(Track t) => Ready > 0 && Susceptible(t.Threat);

    public override void _ExitTree()
    {
        All.Remove(this);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (dt <= 0f || Ship == null || !IsInstanceValid(Ship) || Ship.Sunk) return;
        if (!Ships.Hulls.ShipSystemEffects.IsWeaponSystemUp(Ship, Name)) return;
        Now += dt;

        // 1. Automatic threat response via ThreatPicture (respecting {X}Q IWC NFU designation & UnitDoctrine)
        var cwc = WarfareCommanderState.ForSide(Ship.Side);
        bool nfuCleared = (cwc.NfuPrimary == null && cwc.NfuSecondary == null) || cwc.ResolveActiveNfu() == Ship;
        if (Enabled && nfuCleared && Ready > 0 && Picture != null)
        {
            var s = Settings;
            var doc = Ship?.GetNodeOrNull<ShipDoctrineController>("UnitDoctrine");
            foreach (Track tr in Picture.Tracks)
            {
                if (!tr.Threat.ThreatAlive || tr.Threat.Seduced || !Susceptible(tr.Threat)) continue;
                if (doc != null && doc.DoctrineActive)
                {
                    if (!doc.EvaluateTriggerRange(WeaponSystemKind.Nulka, tr.Threat, tr.Range, out float docRangeM))
                        continue;
                    _rangeQuery = docRangeM;
                }
                else
                {
                    _rangeQuery = tr.Fast ? s.FireRangeSupersonic : s.FireRangeSubsonic;
                    if (tr.Range > _rangeQuery) continue;
                }
                if (tr.LastResponse.TryGetValue(DefenceName, out float last) && Now - last < s.RelaunchCooldown) continue;

                var tube = PickTube(tr);
                if (tube != null)
                {
                    tr.LastResponse[DefenceName] = Now;
                    FireTube(tube, tr.Position);
                    break;
                }
            }
        }

        // 2. Active seduction check for hovering Nulka decoys
        SeductionCheck();
    }

    private Tube PickTube(Track tr)
    {
        // Prefer launching away from the incoming threat bearing (opposite side or beam)
        Vector3 toThreat = (tr.Position - Ship.GlobalPosition) with { Y = 0f };
        bool threatOnStbd = toThreat.Dot(Ship.GlobalBasis.X) > 0f;
        Tube fallback = null;
        foreach (var t in Tubes)
        {
            if (t.Fired) continue;
            if (t.Starboard != threatOnStbd) return t;
            fallback ??= t;
        }
        return fallback;
    }

    public int ExpendedCount => Tubes.Count - Ready;

    public bool ReloadOneRound()
    {
        foreach (var t in Tubes)
        {
            if (!t.Fired) continue;
            t.Fired = false;
            if (t.CapNode != null && IsInstanceValid(t.CapNode)) t.CapNode.Visible = true;
            Ready = Mathf.Min(Ready + 1, Tubes.Count);
            return true;
        }
        return false;
    }

    public int ExpendRounds(int count)
    {
        int n = 0;
        foreach (var t in Tubes)
        {
            if (n >= count) break;
            if (t.Fired) continue;
            t.Fired = true;
            if (t.CapNode != null && IsInstanceValid(t.CapNode)) t.CapNode.Visible = false;
            Ready = Mathf.Max(0, Ready - 1);
            Fired++;
            n++;
        }
        return n;
    }

    /// <summary>Manually fires the next loaded Mk 53 Nulka round (for TAO manual launch or tests).</summary>
    public NulkaDecoy FireManual()
    {
        foreach (var t in Tubes)
            if (!t.Fired) return FireTube(t, null);
        return null;
    }

    public NulkaDecoy FireTube(Tube tube, Vector3? threatPos = null)
    {
        if (tube == null || tube.Fired || Ship == null || !IsInstanceValid(Ship)) return null;
        tube.Fired = true;
        Ready--;
        Fired++;

        // Blow off / hide the canister cap to reveal the empty dark launch bore
        if (tube.CapNode != null && IsInstanceValid(tube.CapNode))
            tube.CapNode.Visible = false;

        Vector3 mouth = tube.SpawnNode != null && IsInstanceValid(tube.SpawnNode)
            ? tube.SpawnNode.GlobalPosition
            : Ship.GlobalPosition + Vector3.Up * 8f;
        Vector3 axis = tube.SpawnNode != null && IsInstanceValid(tube.SpawnNode)
            ? tube.SpawnNode.GlobalBasis.Y.Normalized()
            : (Vector3.Up * 3.3f + (tube.Starboard ? Ship.GlobalBasis.X : -Ship.GlobalBasis.X)).Normalized();

        Vector3 driftDir = (axis with { Y = 0f }).LengthSquared() > 0.01f
            ? (axis with { Y = 0f }).Normalized()
            : (tube.Starboard ? Ship.GlobalBasis.X : -Ship.GlobalBasis.X);

        Node w = World ?? Ship.GetParent();
        var decoy = new NulkaDecoy
        {
            Name = $"Nulka_{Ship.Name}_{Fired}",
            Settings = Settings,
            OwnerShip = Ship,
            Side = Ship.Side,
            LaunchAxis = axis,
            DriftDir = driftDir,
            InitialShipVelocity = Ship.Forward * Ship.Speed,
            Position = mouth,
        };
        w?.AddChild(decoy);
        decoy.GlobalPosition = mouth;
        _decoys.Add(decoy);

        if (DisplayServer.GetName() != "headless" && w != null)
        {
            Sfx.Play(w, Sfx.NulkaLaunch, mouth);
            F.Burst(w, new F.Spec
            {
                Amount = 12, LifeMin = 0.8f, LifeMax = 1.8f, EmitBox = new Vector3(0.18f, 0.18f, 0.18f),
                Direction = axis, Spread = 22f, SpeedMin = 5f, SpeedMax = 14f,
                Tau = 0.3f, SizeStart = 0.5f, SizeEnd = 2.6f, Opacity = 0.65f,
                ColorStart = new Color(0.95f, 0.96f, 1.0f), ColorEnd = new Color(0.76f, 0.80f, 0.86f),
                VisibleRadius = 1500f,
            }, mouth);
            F.Light(w, mouth + axis * 0.6f, new Color(0.75f, 0.88f, 1.0f), 5f, 12f, 0.05f, 0.20f);
        }

        Launched?.Invoke(decoy);
        return decoy;
    }

    private void SeductionCheck()
    {
        for (int i = _decoys.Count - 1; i >= 0; i--)
            if (!IsInstanceValid(_decoys[i]) || !_decoys[i].DecoyAlive) _decoys.RemoveAt(i);

        float rad = Settings.SeductionRadius;
        var cm = CountermeasureRules.Load();
        foreach (var d in _decoys)
        {
            if (!d.Radiating) continue;
            foreach (IThreat th in ThreatPicture.InFlight)
            {
                if (!th.ThreatAlive || th.Seduced || !Susceptible(th)) continue;
                if (th.ThreatLauncher == Ship) continue;
                if (Ship != null && th.ThreatSide >= 0 && th.ThreatSide == Ship.Side && th.ThreatTarget != Ship) continue;
                if (!th.SeekerActive) continue;
                if (th.ThreatPosition.DistanceTo(d.DecoyPosition) > rad) continue;

                ulong tid = th is GodotObject go ? go.GetInstanceId() : (ulong)th.GetHashCode();
                var key = (tid, d.GetInstanceId());
                if (!_rolled.Add(key)) continue;

                float turnAwayDeg = Ship != null && IsInstanceValid(Ship)
                    ? CountermeasureRules.ComputeSeductionTurnAngleDeg(Ship.GlobalPosition, Ship.Forward, Ship.Speed, d.DecoyPosition, th.ThreatPosition)
                    : 0f;
                float chance = cm.EvaluateNulkaSeduction(th.SeekerFamily, th.EccmGrade, turnAwayDeg);
                float roll = RollOverride.HasValue ? (1f - RollOverride.Value) : _rng.Randf();
                if (roll <= chance)
                {
                    th.Seduce(d);
                    Lured++;
                    Seduced?.Invoke(th, d);
                }
            }
        }
    }
}
