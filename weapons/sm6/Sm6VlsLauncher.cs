using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Weapons.Doctrine;
using F = NavalWargame.Weapons.Fx.Fx;

namespace NavalWargame.Weapons.Sm6;

/// <summary>
/// DDG-51 Mk 41 Vertical Launch System (VLS) SM-6 battery (24 SM-6 cells in Fwd VLS_Fwd_Cell_01..24).
/// Uses the same vertical Mk 41 launch FX mechanics as LightMissileLauncher (cell flash, deck-wash smoke,
/// rising exhaust cloud, empty sooted cell) and integrates with Aegis <see cref="ThreatPicture"/> for
/// automated shoot-look-shoot ASCM / ASBM (SBT) defense plus manual air-target launch.
/// </summary>
public partial class Sm6VlsLauncher : Node, IDefence
{
    public Ship Ship { get; set; }
    public Node World;
    public int CellCount = 24;
    public string SettingsPath = Sm6Settings.DefaultPath;
    public Sm6TargetMode TargetMode = Sm6TargetMode.AutoAllAir;

    public string DefenceName => Settings.ShortName;
    public float MinRange => Settings.MinRange;
    public float MaxRange => Settings.MaxRange;
    public int Ready { get; private set; }
    public int MaxCells => _cells.Count;
    public int Fired { get; private set; }
    public int Kills { get; private set; }

    public event Action<Sm6Missile> Launched;

    private sealed class VlsCell
    {
        public int Index;
        public Node3D Mouth;
        public bool Fired;
    }

    private static readonly Dictionary<IThreat, int> _fleetCommitted = new();
    private static readonly Dictionary<IThreat, int> _fleetResolved = new();
    private readonly List<VlsCell> _cells = new();
    private readonly Queue<Track> _queue = new();
    private Sm6Settings _settings;
    private string _loadedPath;
    private float _cooldown;
    private readonly RandomNumberGenerator _rng = new();

    public Sm6Settings Settings
    {
        get
        {
            if (SettingsPath != _loadedPath)
            {
                _loadedPath = SettingsPath;
                _settings = Sm6Settings.Load(SettingsPath);
            }
            return _settings;
        }
    }

    public void SetBlockVariant(Sm6BlockVariant variant)
    {
        SettingsPath = variant == Sm6BlockVariant.DualISbt ? Sm6Settings.DualISbtPath : Sm6Settings.DefaultPath;
    }

    public override void _Ready()
    {
        _rng.Randomize();
        var model = Ship?.Rig?.Model;
        if (model != null)
        {
            for (int k = 1; k <= CellCount; k++)
            {
                if (model.FindChild($"VLS_Fwd_Cell_{k:00}", true, false) is Node3D mouth)
                    _cells.Add(new VlsCell { Index = k, Mouth = mouth });
            }
        }
        // Fallback if model has no named VLS empties
        if (_cells.Count == 0 && Ship != null)
        {
            for (int k = 1; k <= CellCount; k++)
                _cells.Add(new VlsCell { Index = k, Mouth = Ship });
        }
        Ready = _cells.Count;
        GD.Print($"Sm6VlsLauncher ({Settings.ShortName}): {_cells.Count} Mk 41 cells on {Ship?.Name}");
    }

    public float Pk(Track t)
    {
        bool isBallistic = IsAsbmTrack(t);
        return isBallistic ? Settings.PkAsbm : Settings.PkAscm;
    }

    public bool CanEngage(Track t)
    {
        if (Ship == null || Ship.Sunk || Ready <= 0 || t == null || !t.Alive) return false;
        if (TargetMode == Sm6TargetMode.HoldFire) return false;
        bool asbm = IsAsbmTrack(t);
        if (TargetMode == Sm6TargetMode.AscmOnly && asbm) return false;
        if (TargetMode == Sm6TargetMode.AsbmSbtOnly && !asbm) return false;
        return t.Range >= MinRange && t.Range <= MaxRange;
    }

    public static bool IsAsbmTrack(Track t) =>
        t != null && (t.Position.Y > 1800f || t.Speed > 850f || t.Velocity.Y < -180f);

    public override void _Process(double delta)
    {
        if (Ship == null || !IsInstanceValid(Ship) || Ship.Sunk) return;
        float dt = (float)delta;
        if (_cooldown > 0f) _cooldown -= dt;

        // Aegis Fleet Area Air Defense: scan ALL ThreatPicture.InFlight hostile ASCM/ASBM threats within 240 km!
        if (TargetMode != Sm6TargetMode.HoldFire && Ready > 0)
        {
            Vector3 ownPos = Ship.GlobalPosition;
            foreach (var th in ThreatPicture.InFlight)
            {
                if (th == null || !th.ThreatAlive) continue;
                if (th.ThreatLauncher == Ship) continue;
                // Ignore friendly outgoing missiles unless actually locked onto a friendly ship
                bool launchedByFriendly = (th.ThreatSide >= 0 && th.ThreatSide == Ship.Side)
                    || (th.ThreatLauncher != null && th.ThreatLauncher.Side == Ship.Side);
                if (launchedByFriendly) continue;

                // Only engage missiles threatening our side (or any hostile missile inside Aegis envelope)
                if (th.ThreatTarget != null && th.ThreatTarget.Side != Ship.Side) continue;

                float range = ownPos.DistanceTo(th.ThreatPosition);
                if (range < MinRange || range > MaxRange) continue;

                _fleetCommitted.TryGetValue(th, out int already);
                _fleetResolved.TryGetValue(th, out int resolved);

                var tr = new Track
                {
                    Threat = th,
                    Position = th.ThreatPosition,
                    Velocity = th.ThreatVelocity,
                    Speed = th.ThreatVelocity.Length(),
                    Range = range,
                };
                if (!CanEngage(tr)) continue;

                int salvo;
                var doc = Ship.GetNodeOrNull<ShipDoctrineController>("UnitDoctrine");
                if (doc != null && doc.DoctrineActive)
                {
                    if (!doc.EvaluateHardKill(WeaponSystemKind.Sm6, th, range, already, resolved, out int docSalvo))
                        continue;
                    salvo = Mathf.Min(docSalvo, Ready);
                }
                else
                {
                    if (already >= 2) continue;
                    salvo = Mathf.Min(2 - already, Ready);
                }

                if (salvo <= 0) continue;
                _fleetCommitted[th] = already + salvo;
                for (int i = 0; i < salvo; i++) _queue.Enqueue(tr);
            }
        }

        if (_queue.Count > 0 && _cooldown <= 0f && Ready > 0)
        {
            var tr = _queue.Dequeue();
            if (tr.Alive)
            {
                FireCell(tr, null);
                _cooldown = Settings.SalvoInterval;
            }
            else if (tr.Threat != null && _fleetCommitted.TryGetValue(tr.Threat, out int c))
            {
                _fleetCommitted[tr.Threat] = Mathf.Max(0, c - 1);
            }
        }
    }

    /// <summary>Manually launches an SM-6 from the next ready Mk 41 VLS cell at a hostile air/missile track.</summary>
    public Sm6Missile FireAtAirTrack(RadarTrack airTrack)
    {
        if (Ship == null || !IsInstanceValid(Ship) || Ship.Sunk || Ready <= 0 || airTrack == null) return null;
        return FireCell(null, airTrack);
    }

    private Sm6Missile FireCell(Track threatTrack, RadarTrack airTrack)
    {
        VlsCell cell = null;
        foreach (var c in _cells)
            if (!c.Fired) { cell = c; break; }
        if (cell == null) return null;

        cell.Fired = true;
        Ready--;
        Fired++;

        Vector3 mouthPos = cell.Mouth != null && IsInstanceValid(cell.Mouth)
            ? cell.Mouth.GlobalPosition
            : Ship.GlobalPosition + Ship.Forward * 38f + Vector3.Up * 7f;

        SpawnMk41VlsLaunchFx(mouthPos);

        var m = new Sm6Missile { Name = $"SM6_{Ship.Name}_{cell.Index:00}" };
        float pk = threatTrack != null ? Pk(threatTrack) : Settings.PkAscm;
        // Initialize BEFORE AddChild so _Ready() has the real cell position, ThreatTrack, Settings & azimuth!
        m.Initialize(mouthPos, Ship, Settings, threatTrack, airTrack, pk, this, _rng.Randf());
        Node world = World ?? Ship.GetParent();
        world?.AddChild(m);
        m.GlobalPosition = mouthPos - Vector3.Up * 3.2f;
        Launched?.Invoke(m);
        return m;
    }

    private void SpawnMk41VlsLaunchFx(Vector3 mouthPos)
    {
        Node world = World ?? Ship?.GetParent();
        if (world == null || DisplayServer.GetName() == "headless") return;

        // Intense vertical Mk 41 cell ignition flash + radial deck-wash smoke sheet (matching LightMissileLauncher)
        F.Burst(world, new F.Spec
        {
            Amount = 16, LifeMin = 0.25f, LifeMax = 0.55f, EmitBox = new Vector3(0.4f, 0.1f, 0.4f),
            Direction = Vector3.Up, Spread = 28f, SpeedMin = 12f, SpeedMax = 28f,
            Tau = 0.5f, SizeStart = 0.9f, SizeEnd = 3.2f, Opacity = 0.95f,
            ColorStart = new Color(1f, 0.85f, 0.45f), ColorEnd = new Color(0.95f, 0.55f, 0.2f),
            Emission = 7f, EmissionDecay = 0.35f, EmissionColor = new Color(1f, 0.65f, 0.22f), VisibleRadius = 400f,
        }, mouthPos + Vector3.Up * 0.4f);

        // Rolling pale-grey VLS plenum exhaust cloud drifting off the foredeck
        F.Burst(world, new F.Spec
        {
            Amount = 22, LifeMin = 3.5f, LifeMax = 7.0f, EmitBox = new Vector3(1.6f, 0.2f, 1.6f),
            Direction = Vector3.Up, Spread = 75f, SpeedMin = 2.5f, SpeedMax = 8.5f,
            Tau = 0.6f, Wind = F.WindVelocity(0.8f), SizeStart = 1.6f, SizeEnd = 7.5f, Opacity = 0.78f,
            ColorStart = new Color(0.88f, 0.87f, 0.85f), ColorEnd = new Color(0.76f, 0.77f, 0.78f), VisibleRadius = 600f,
        }, mouthPos + Vector3.Up * 0.3f);
    }

    internal void OnResolved(Sm6Missile m, string outcome)
    {
        if (m.ThreatTrack?.Threat != null)
        {
            var th = m.ThreatTrack.Threat;
            if (_fleetCommitted.TryGetValue(th, out int c))
            {
                int next = Mathf.Max(0, c - 1);
                if (next == 0) _fleetCommitted.Remove(th);
                else _fleetCommitted[th] = next;
            }
            _fleetResolved.TryGetValue(th, out int r);
            _fleetResolved[th] = r + 1;
        }
        if (outcome == "hit") Kills++;
    }
}
