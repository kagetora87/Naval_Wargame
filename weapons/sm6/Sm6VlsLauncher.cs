using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Link;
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
    /// <summary>VLS cell empty prefix on the ship model (e.g. "VLS_Fwd_Cell_" on DDG-51, "VLS_Cell_" on Type 054B).</summary>
    public string CellPrefix = "VLS_Fwd_Cell_";
    /// <summary>Optional VLS lid prefix for rigged hinged lids (e.g. "VLS_Lid_" on Type 054B).</summary>
    public string LidPrefix = "";
    public string SettingsPath = Sm6Settings.DefaultPath;
    public Sm6TargetMode TargetMode = Sm6TargetMode.AutoAllAir;
    /// <summary>When true, uses semi-active radar homing (SPG-62 terminal illuminators) instead of autonomous ARH.</summary>
    public bool SarhMode;

    public string DefenceName => Settings.ShortName;
    public float MinRange => Settings.MinRange;
    public float MaxRange => Settings.MaxRange;
    public int Ready { get; private set; }
    public int MaxCells => _cells.Count;
    public int ExpendedCount
    {
        get
        {
            int n = 0;
            foreach (var c in _cells) if (c.Fired) n++;
            return n;
        }
    }
    public int Fired { get; private set; }
    public int Kills { get; private set; }
    public bool LastCueViaCec { get; private set; }
    public Node3D LastCueSource { get; private set; }
    public FireControlChannels Channels => FireControlChannels.For(Ship);

    public event Action<Sm6Missile> Launched;

    private sealed class VlsCell
    {
        public int Index;
        public Node3D Mouth;
        public Node3D Lid;
        public string CoverName;
        public bool Fired;
    }

    private sealed class PendingSalvo
    {
        public Track Track;
        public int RoundsRemaining;
        public bool ViaCec;
        public Node3D CueSource;
    }

    private static readonly Dictionary<(Ship Ship, IThreat Threat), int> _committedByShip = new();
    private static readonly Dictionary<(Ship Ship, IThreat Threat), int> _resolvedByShip = new();
    private readonly List<VlsCell> _cells = new();
    private readonly Queue<Track> _queue = new();
    private readonly List<PendingSalvo> _pendingSalvos = new();
    private readonly List<(Track Track, int Salvo, bool ViaCec, Node3D CueSource)> _candidates = new();
    private readonly HashSet<IThreat> _waitingThreats = new();
    private Sm6Settings _settings;
    private string _loadedPath;
    private float _cooldown;
    private float _autoAirCheckTimer;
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
                if (model.FindChild($"{CellPrefix}{k:00}", true, false) is Node3D mouth)
                {
                    string coverName = !string.IsNullOrEmpty(LidPrefix) ? $"{LidPrefix}{k:00}" : "";
                    var lid = !string.IsNullOrEmpty(coverName)
                        ? model.FindChild(coverName, true, false) as Node3D
                        : null;
                    _cells.Add(new VlsCell { Index = k, Mouth = mouth, Lid = lid, CoverName = coverName });
                }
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
        if (!Ships.Orders.AawcSectorDoctrine.Covers(Ship, t.Threat)) return false;
        return t.Range >= MinRange && t.Range <= MaxRange;
    }

    public static bool IsAsbmTrack(Track t) =>
        t != null && (t.Position.Y > 1800f || t.Speed > 850f || t.Velocity.Y < -180f);

    public override void _ExitTree()
    {
        if (Ship != null)
        {
            RemoveShipRecords(_committedByShip, Ship);
            RemoveShipRecords(_resolvedByShip, Ship);
            FireControlChannels.Remove(Ship);
            Ships.Orders.AawcSectorDoctrine.Remove(Ship);
        }
        _pendingSalvos.Clear();
    }

    public static void ClearFleetState()
    {
        _committedByShip.Clear();
        _resolvedByShip.Clear();
        FireControlChannels.ClearAll();
    }

    public override void _Process(double delta)
    {
        if (Ship == null || !IsInstanceValid(Ship) || Ship.Sunk) return;
        float dt = (float)delta;
        if (CecRules.Load().EnforceHorizonAndChannels)
        {
            StepEnforced(dt);
        }
        else
        {
            StepLegacy(dt);
        }
        StepAutoAawAircraft(dt);
    }

    /// <summary>
    /// Automatic AAW response against hostile aircraft heading toward this ship (when alone)
    /// or toward any member of this ship's Task Force (when designated as the Task Force AAW Defender).
    /// </summary>
    private void StepAutoAawAircraft(float dt)
    {
        if (TargetMode == Sm6TargetMode.HoldFire || Ready <= 0 || _cooldown > 0f || Ship.VlsCadenceFactor <= 0.01f)
            return;
        _autoAirCheckTimer -= dt;
        if (_autoAirCheckTimer > 0f) return;
        _autoAirCheckTimer = 0.85f;

        var formation = Ship.Formation;
        Ship designatedAaw = formation?.ResolveAawDefender();
        bool isGroupAaw = formation != null && designatedAaw == Ship;

        foreach (var t in TrackFiles.Of(Ship.Side))
        {
            if (t == null || t.Category != TrackCategory.Air) continue;
            if (t.Echo?.Body is not Aircraft.Aircraft hostAc || !IsInstanceValid(hostAc)) continue;
            if (hostAc.IsDestroyed || hostAc.IsOnGround || hostAc.Side == Ship.Side) continue;

            // Never auto-engage Unknown/Suspect/Neutral/Friendly aircraft — require confirmed Hostile disposition or active Hostile Act
            var pid = Doctrine.PidLedger.SyncFromSensors(Ship.Side, t);
            bool confirmedHostile = t.Disposition == TrackDisposition.Hostile || (pid != null && (pid.HasHostileAct || pid.ForceAuthorized));
            if (!confirmedHostile) continue;

            float rangeFromMe = Ship.GlobalPosition.DistanceTo(hostAc.GlobalPosition);
            if (rangeFromMe < MinRange || rangeFromMe > MaxRange) continue;

            // Cap automatic missiles in flight per hostile aircraft to 2
            int inFlight = 0;
            foreach (var m in Sm6Missile.All)
                if (IsInstanceValid(m) && m.LaunchSide == Ship.Side && m.DirectTarget == hostAc) inFlight++;
            if (inFlight >= 2) continue;

            bool threatToProtected = false;
            if (formation == null)
            {
                // Solo ship: auto-engage hostile aircraft heading toward us
                threatToProtected = IsAircraftHeadingToward(hostAc, Ship.GlobalPosition);
            }
            else if (isGroupAaw)
            {
                // Designated Task Force AAW Defender: protect every ship in the Task Force
                foreach (var member in formation.Stations.Keys)
                {
                    if (member != null && IsInstanceValid(member) && !member.Sunk && IsAircraftHeadingToward(hostAc, member.GlobalPosition))
                    {
                        threatToProtected = true;
                        break;
                    }
                }
            }
            else
            {
                // Non-AAW member in a Task Force: self-defense fallback only if AAW Defender cannot cover us
                bool aawCanCover = designatedAaw != null && IsInstanceValid(designatedAaw) && !designatedAaw.Sunk
                    && designatedAaw.GlobalPosition.DistanceTo(hostAc.GlobalPosition) <= MaxRange;
                if (!aawCanCover)
                    threatToProtected = IsAircraftHeadingToward(hostAc, Ship.GlobalPosition);
            }

            if (!threatToProtected) continue;

            var fired = FireAtAirTrack(t);
            if (fired != null)
            {
                _cooldown = Settings.SalvoInterval / Mathf.Clamp(Ship.VlsCadenceFactor, 0.25f, 1f);
                return;
            }
        }
    }

    private static bool IsAircraftHeadingToward(Aircraft.Aircraft ac, Vector3 shipPos)
    {
        Vector3 toShip = (shipPos - ac.GlobalPosition) with { Y = 0f };
        float dist = toShip.Length();
        if (dist <= 18000f) return true; // Inside close threat bubble
        if (dist > 140000f) return false;
        Vector3 dirToShip = toShip / dist;
        Vector3 acVel = ac.Forward * ac.Speed;
        float closing = acVel.Dot(dirToShip);
        float cosAngle = ac.Forward.Dot(dirToShip);
        return closing >= 25f && cosAngle >= 0.55f; // Heading within ~56 deg & closing
    }

    private void StepLegacy(float dt)
    {
        if (_cooldown > 0f) _cooldown -= dt;

        // Aegis Fleet Area Air Defense: scan ALL ThreatPicture.InFlight hostile ASCM/ASBM threats within 240 km!
        if (TargetMode != Sm6TargetMode.HoldFire && Ready > 0)
        {
            Vector3 ownPos = Ship.GlobalPosition;
            foreach (var th in ThreatPicture.InFlight)
            {
                if (!IsValidHostileThreat(th)) continue;

                float range = ownPos.DistanceTo(th.ThreatPosition);
                if (range < MinRange || range > MaxRange) continue;

                int already = CommittedFor(Ship, th, enforceCec: false);
                int resolved = ResolvedFor(Ship, th, enforceCec: false);

                var tr = BuildTrack(th, range);
                if (!CanEngage(tr)) continue;

                int salvo = EvaluateSalvoSize(th, range, already, resolved);
                if (salvo <= 0) continue;
                AddCommitted(Ship, th, salvo);
                for (int i = 0; i < salvo; i++) _queue.Enqueue(tr);
            }
        }

        if (_queue.Count > 0 && _cooldown <= 0f && Ready > 0 && Ship.VlsCadenceFactor > 0.01f)
        {
            var tr = _queue.Dequeue();
            if (tr.Alive)
            {
                FireCell(tr, null);
                _cooldown = Settings.SalvoInterval / Mathf.Clamp(Ship.VlsCadenceFactor, 0.25f, 1f);
            }
            else if (tr.Threat != null)
            {
                AddCommitted(Ship, tr.Threat, -1);
            }
        }
    }

    /// <summary>Destroys all remaining VLS cells (called on catastrophic magazine cook-off).</summary>
    public void DestroyAllCells()
    {
        foreach (var c in _cells) c.Fired = true;
        Ready = 0;
        TargetMode = Sm6TargetMode.HoldFire;
        _queue.Clear();
    }

    /// <summary>Reloads one expended Mk 41 VLS cell (e.g. moored at a Pier or Shipyard). Returns true if a cell was reloaded.</summary>
    public bool ReloadOneCell()
    {
        foreach (var c in _cells)
        {
            if (!c.Fired) continue;
            c.Fired = false;
            Ready = Mathf.Min(Ready + 1, _cells.Count);
            return true;
        }
        return false;
    }

    /// <summary>Reloads up to <paramref name="count"/> expended VLS cells. Returns cells reloaded.</summary>
    public int ReloadCells(int count)
    {
        int reloaded = 0;
        for (int i = 0; i < count; i++)
        {
            if (!ReloadOneCell()) break;
            reloaded++;
        }
        return reloaded;
    }

    /// <summary>Marks up to <paramref name="count"/> ready VLS cells as expended (for logistics tests/scenarios).</summary>
    public int ExpendCells(int count)
    {
        int spent = 0;
        foreach (var c in _cells)
        {
            if (spent >= count) break;
            if (c.Fired) continue;
            c.Fired = true;
            Ready = Mathf.Max(0, Ready - 1);
            Fired++;
            spent++;
        }
        return spent;
    }

    private void StepEnforced(float dt)
    {
        var ch = Channels;
        ch.Step(dt);

        // Drain any legacy queue entries safely if mode was toggled mid-battle.
        while (_queue.Count > 0)
        {
            var old = _queue.Dequeue();
            if (old.Threat != null) AddCommitted(Ship, old.Threat, -1);
        }

        // Refresh active rippling salvo reservations and drop dead, out-of-envelope, or un-cued items.
        for (int i = _pendingSalvos.Count - 1; i >= 0; i--)
        {
            var ps = _pendingSalvos[i];
            var th = ps.Track?.Threat;
            bool ok = th != null && th.ThreatAlive && Ready > 0 && TargetMode != Sm6TargetMode.HoldFire;
            if (ok)
            {
                float range = Ship.GlobalPosition.DistanceTo(th.ThreatPosition);
                ps.Track.Position = th.ThreatPosition;
                ps.Track.Velocity = th.ThreatVelocity;
                ps.Track.Speed = th.ThreatVelocity.Length();
                ps.Track.Range = range;
                ps.Track.TimeToGo = FireControlChannels.EstimateThreatTti(Ship, th);
                var (fcOk, viaCec, cueSrc, _) = CecNetwork.CanFireControl(Ship, th);
                ps.ViaCec = viaCec;
                ps.CueSource = cueSrc;
                ok = CanEngage(ps.Track) && fcOk;
            }
            if (!ok || ps.RoundsRemaining <= 0)
            {
                if (th != null && ps.RoundsRemaining > 0)
                    AddCommitted(Ship, th, -ps.RoundsRemaining);
                _pendingSalvos.RemoveAt(i);
            }
        }

        _candidates.Clear();
        _waitingThreats.Clear();

        if (TargetMode != Sm6TargetMode.HoldFire && Ready > 0)
        {
            Vector3 ownPos = Ship.GlobalPosition;
            foreach (var th in ThreatPicture.InFlight)
            {
                if (!IsValidHostileThreat(th)) continue;
                if (HasPendingSalvoFor(th)) continue;

                float range = ownPos.DistanceTo(th.ThreatPosition);
                if (range < MinRange || range > MaxRange)
                {
                    ch.RemoveFromQueue(th);
                    continue;
                }

                var tr = BuildTrack(th, range);
                if (!CanEngage(tr))
                {
                    ch.RemoveFromQueue(th);
                    continue;
                }

                var (fcOk, viaCec, cueSrc, _) = CecNetwork.CanFireControl(Ship, th);
                if (!fcOk)
                {
                    ch.RemoveFromQueue(th);
                    continue;
                }

                int already = CommittedFor(Ship, th, enforceCec: true);
                int resolved = ResolvedFor(Ship, th, enforceCec: true);
                int salvo = EvaluateSalvoSize(th, range, already, resolved);
                if (salvo <= 0)
                {
                    ch.RemoveFromQueue(th);
                    continue;
                }

                _candidates.Add((tr, salvo, viaCec, cueSrc));
                _waitingThreats.Add(th);
                ch.EnqueueOrUpdate(th, th, tr.TimeToGo, SarhMode);
            }
        }

        // Prune threats from the channel wait queue that are no longer pending.
        var queued = ch.GetQueuedOrderedByTti();
        for (int i = queued.Count - 1; i >= 0; i--)
        {
            var qth = queued[i].Threat;
            if (qth == null || !_waitingThreats.Contains(qth))
                ch.RemoveFromQueue(queued[i].Key);
        }

        if (Ready <= 0 || TargetMode == Sm6TargetMode.HoldFire) return;

        // Sort both pending rippling salvos and new candidates by Threat-Cost WTA priority descending
        // (higher (1 / TTI) * ThreatSeverityWeight first; preserves earliest-TTI within the same threat class).
        _pendingSalvos.Sort((a, b) => ThreatLibrary.ThreatPriorityScore(b.Track?.Threat, Ship)
            .CompareTo(ThreatLibrary.ThreatPriorityScore(a.Track?.Threat, Ship)));
        _candidates.Sort((a, b) => ThreatLibrary.ThreatPriorityScore(b.Track?.Threat, Ship)
            .CompareTo(ThreatLibrary.ThreatPriorityScore(a.Track?.Threat, Ship)));

        if (ch.RippleCooldownRemaining > 1e-4f) return;

        bool hasPend = _pendingSalvos.Count > 0;
        bool hasCand = _candidates.Count > 0;
        if (!hasPend && !hasCand) return;

        bool pickPending = hasPend && (!hasCand
            || ThreatLibrary.ThreatPriorityScore(_pendingSalvos[0].Track?.Threat, Ship)
               >= ThreatLibrary.ThreatPriorityScore(_candidates[0].Track?.Threat, Ship));
        if (pickPending)
        {
            var ps = _pendingSalvos[0];
            var th = ps.Track.Threat;
            if (!ch.CanAllocateChannel(SarhMode, ps.Track.TimeToGo, ps.Track.Position, out _))
            {
                // Channels saturated: release uncommitted ripple reservation so connected escorts can help.
                AddCommitted(Ship, th, -ps.RoundsRemaining);
                ch.EnqueueOrUpdate(th, th, ps.Track.TimeToGo, SarhMode);
                _pendingSalvos.RemoveAt(0);
                return;
            }

            LastCueViaCec = ps.ViaCec;
            LastCueSource = ps.CueSource;
            ps.RoundsRemaining--;
            if (ps.RoundsRemaining <= 0) _pendingSalvos.RemoveAt(0);

            var missile = FireCell(ps.Track, null);
            if (missile != null)
                ch.TryAllocateOrQueue(missile, th, ps.Track.TimeToGo, SarhMode, out _, out _, ps.Track.Position);
            else
                AddCommitted(Ship, th, -1);
        }
        else
        {
            var cand = _candidates[0];
            var th = cand.Track.Threat;
            if (!ch.CanLaunchNow(SarhMode, cand.Track.TimeToGo, cand.Track.Position, out _))
                return;

            ch.RemoveFromQueue(th);
            LastCueViaCec = cand.ViaCec;
            LastCueSource = cand.CueSource;
            AddCommitted(Ship, th, cand.Salvo);

            var missile = FireCell(cand.Track, null);
            if (missile != null)
            {
                ch.TryAllocateOrQueue(missile, th, cand.Track.TimeToGo, SarhMode, out _, out _, cand.Track.Position);
                if (cand.Salvo > 1)
                {
                    _pendingSalvos.Add(new PendingSalvo
                    {
                        Track = cand.Track,
                        RoundsRemaining = cand.Salvo - 1,
                        ViaCec = cand.ViaCec,
                        CueSource = cand.CueSource,
                    });
                }
            }
            else
            {
                AddCommitted(Ship, th, -cand.Salvo);
            }
        }
    }

    private bool IsValidHostileThreat(IThreat th)
    {
        if (th == null || !th.ThreatAlive) return false;
        if (th.ThreatLauncher == Ship) return false;
        bool launchedByFriendly = (th.ThreatSide >= 0 && th.ThreatSide == Ship.Side)
            || (th.ThreatLauncher != null && th.ThreatLauncher.Side == Ship.Side);
        if (launchedByFriendly) return false;
        if (th.ThreatTarget != null && th.ThreatTarget.Side != Ship.Side) return false;
        return true;
    }

    private Track BuildTrack(IThreat th, float range) => new()
    {
        Threat = th,
        Position = th.ThreatPosition,
        Velocity = th.ThreatVelocity,
        Speed = th.ThreatVelocity.Length(),
        Range = range,
        TimeToGo = FireControlChannels.EstimateThreatTti(Ship, th),
    };

    private int EvaluateSalvoSize(IThreat th, float range, int already, int resolved)
    {
        var doc = Ship.GetNodeOrNull<ShipDoctrineController>("UnitDoctrine");
        if (doc != null && doc.DoctrineActive)
        {
            if (!doc.EvaluateHardKill(WeaponSystemKind.Sm6, th, range, already, resolved, out int docSalvo))
                return 0;
            return Mathf.Min(docSalvo, Ready);
        }
        if (already >= 2) return 0;
        return Mathf.Min(2 - already, Ready);
    }

    private bool HasPendingSalvoFor(IThreat th)
    {
        for (int i = 0; i < _pendingSalvos.Count; i++)
            if (_pendingSalvos[i].Track?.Threat == th) return true;
        return false;
    }

    private static int CommittedFor(Ship observer, IThreat th, bool enforceCec) =>
        SumFor(_committedByShip, observer, th, enforceCec);

    private static int ResolvedFor(Ship observer, IThreat th, bool enforceCec) =>
        SumFor(_resolvedByShip, observer, th, enforceCec);

    private static int SumFor(Dictionary<(Ship Ship, IThreat Threat), int> map, Ship observer, IThreat th, bool enforceCec)
    {
        if (observer == null || th == null) return 0;
        int sum = 0;
        foreach (var kv in map)
        {
            if (kv.Key.Threat != th || kv.Value <= 0) continue;
            Ship other = kv.Key.Ship;
            if (other == null || !GodotObject.IsInstanceValid(other)) continue;
            if (other == observer)
            {
                sum += kv.Value;
                continue;
            }
            if (enforceCec)
            {
                if (CecNetwork.AreConnected(observer, other)) sum += kv.Value;
            }
            else if (other.Side == observer.Side)
            {
                sum += kv.Value;
            }
        }
        return sum;
    }

    private static void AddCommitted(Ship ship, IThreat th, int delta)
    {
        if (ship == null || th == null || delta == 0) return;
        var key = (ship, th);
        _committedByShip.TryGetValue(key, out int cur);
        int next = Mathf.Max(0, cur + delta);
        if (next == 0) _committedByShip.Remove(key);
        else _committedByShip[key] = next;
    }

    private static void RemoveShipRecords(Dictionary<(Ship Ship, IThreat Threat), int> map, Ship ship)
    {
        var remove = new List<(Ship, IThreat)>();
        foreach (var k in map.Keys)
            if (k.Ship == ship) remove.Add(k);
        for (int i = 0; i < remove.Count; i++) map.Remove(remove[i]);
    }

    /// <summary>Manually launches an SM-6 from the next ready Mk 41 VLS cell at a hostile air/missile track.</summary>
    public Sm6Missile FireAtAirTrack(RadarTrack airTrack)
    {
        if (Ship == null || !IsInstanceValid(Ship) || Ship.Sunk || Ready <= 0 || airTrack == null) return null;
        if (!Doctrine.RoeEvaluator.CanEngage(Ship, airTrack, out string roeReason))
        {
            GD.Print($"Sm6VlsLauncher: launch on {airTrack.Name} denied ({roeReason})");
            return null;
        }
        if (CecRules.Load().EnforceHorizonAndChannels)
        {
            float alt = airTrack.Echo != null && airTrack.Echo.Alive ? airTrack.Echo.TopHeight : 100f;
            Vector3 estPos = TrackFiles.EstimateNow(airTrack) with { Y = alt };
            var (fcOk, viaCec, cueSrc, fcReason) = CecNetwork.CanFireControlAt(Ship, estPos);
            if (!fcOk)
            {
                GD.Print($"Sm6VlsLauncher: manual launch on {airTrack.Name} denied ({fcReason})");
                return null;
            }
            float tti = estPos.DistanceTo(Ship.GlobalPosition) / Mathf.Max(Settings.MaxSpeed, 500f);
            if (!Channels.CanLaunchNow(SarhMode, tti, estPos, out string chReason))
            {
                GD.Print($"Sm6VlsLauncher: manual launch on {airTrack.Name} denied ({chReason})");
                return null;
            }
            LastCueViaCec = viaCec;
            LastCueSource = cueSrc;
            var launched = FireCell(null, airTrack);
            if (launched != null)
                Channels.TryAllocateOrQueue(launched, null, tti, SarhMode, out _, out _, estPos);
            return launched;
        }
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
        if (!string.IsNullOrEmpty(cell.CoverName) && (Ship?.Rig == null || !Ship.Rig.SetCover(cell.CoverName, 1f)))
        {
            if (cell.Lid != null && IsInstanceValid(cell.Lid))
                cell.Lid.RotateX(Mathf.DegToRad(90f));
        }

        Vector3 mouthPos = cell.Mouth != null && IsInstanceValid(cell.Mouth)
            ? cell.Mouth.GlobalPosition
            : Ship.GlobalPosition + Ship.Forward * 38f + Vector3.Up * 7f;

        SpawnMk41VlsLaunchFx(mouthPos);

        string tag = (Settings.ShortName ?? "SM6").Replace(" ", "_");
        var m = new Sm6Missile { Name = $"{tag}_{Ship.Name}_{cell.Index:00}" };
        float pk = threatTrack != null ? Pk(threatTrack) : Settings.PkAscm;
        // Initialize BEFORE AddChild so _Ready() has the real cell position, ThreatTrack, Settings & azimuth!
        m.Initialize(mouthPos, Ship, Settings, threatTrack, airTrack, pk, this, _rng.Randf(), SarhMode);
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

    internal void OnActiveSeekerAcquired(Sm6Missile m)
    {
        if (CecRules.Load().EnforceHorizonAndChannels && Ship != null)
            Channels.MarkActiveSeekerOn(m);
    }

    internal void OnResolved(Sm6Missile m, string outcome)
    {
        if (Ship != null)
            Channels.Release(m);
        if (m.ThreatTrack?.Threat != null && Ship != null)
        {
            var th = m.ThreatTrack.Threat;
            AddCommitted(Ship, th, -1);
            var key = (Ship, th);
            _resolvedByShip.TryGetValue(key, out int r);
            _resolvedByShip[key] = r + 1;
        }
        if (outcome == "hit") Kills++;
    }
}
