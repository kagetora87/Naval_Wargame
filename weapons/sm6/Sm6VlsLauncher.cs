using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Emcon;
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
    public static readonly List<Sm6VlsLauncher> All = new();
    public Ship Ship { get; set; }
    public Node World;
    public int CellCount = 24;
    /// <summary>First 1-based cell index to bind (allows splitting one VLS bay across SM-6 / SM-2MR / ESSM).</summary>
    public int CellStartIndex = 1;
    /// <summary>VLS cell empty prefix on the ship model (e.g. "VLS_Fwd_Cell_" on DDG-51, "VLS_Cell_" on Type 054B, "ESSM_Fwd_Muzzle_" on LHA-6).</summary>
    public string CellPrefix = "VLS_Fwd_Cell_";
    /// <summary>Optional VLS lid prefix for rigged hinged lids (e.g. "VLS_Lid_" on Type 054B).</summary>
    public string LidPrefix = "";
    /// <summary>Optional trainable box-launcher mount name on ModelRig (e.g. "ESSM_Fwd" / "ESSM_Aft" on LHA-6).</summary>
    public string TrainableMount = "";
    public string SettingsPath = Sm6Settings.DefaultPath;
    public Sm6TargetMode TargetMode = Sm6TargetMode.AutoAllAir;
    /// <summary>When true (or when Settings.SeekerProfile is SemiActiveRf), uses terminal SARH illuminators instead of autonomous ARH.</summary>
    public bool SarhMode;
    public bool EffectiveSarhMode => SarhMode || Settings.SeekerProfile == Ew.SeekerType.SemiActiveRf;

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
        if (!All.Contains(this)) All.Add(this);
        _rng.Randomize();
        var model = Ship?.Rig?.Model;
        bool isBox = !string.IsNullOrEmpty(TrainableMount);
        if (model != null)
        {
            for (int k = CellStartIndex; k < CellStartIndex + CellCount; k++)
            {
                if (model.FindChild($"{CellPrefix}{k:00}", true, false) is Node3D mouth)
                {
                    string coverName = !string.IsNullOrEmpty(LidPrefix) ? $"{LidPrefix}{k:00}" : "";
                    var lid = !string.IsNullOrEmpty(coverName)
                        ? model.FindChild(coverName, true, false) as Node3D
                        : null;
                    if (lid == null && !isBox && DisplayServer.GetName() != "headless")
                        lid = AttachProceduralMk41Hatch(mouth);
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

    /// <summary>
    /// Real-world fire-control threat-geometry &amp; Doppler crossing-shot filter:
    ///   - Self-defense ships (non-AAD, e.g., Type 054B or LHA ESSM) only engage threats actually inbound to OWN ship (CPA &lt;= 2.5 km).
    ///   - Area Air Defense (AAD) ships (DDG-51 / designated AAD escorts) engage threats inbound to own ship OR any friendly ship (CPA &lt;= 3.0 km).
    ///   - Rejects high-aspect crossing shots inside the pulse-Doppler notch (|v_radial| &lt; 45 m/s or &gt; 75° beam crossing when not threatening own ship).
    /// </summary>
    public bool PassesFireControlGeometry(IThreat th)
    {
        if (Ship == null || !IsInstanceValid(Ship) || th == null || !th.ThreatAlive) return false;
        Vector3 v = th.ThreatVelocity with { Y = 0f };
        float spd = v.Length();
        if (spd < 15f) return true; // Hovering / very slow or steep vertical terminal target
        Vector3 vDir = v / spd;

        // 1. Own-ship CPA & closing check
        if (IsInboundToPoint(th.ThreatPosition, vDir, Ship.GlobalPosition, maxCpaM: 2500f, out float ownCpa))
            return true;

        // 2. Determine whether this ship performs Area Air Defense for consorts
        bool isAadCapable = (Ship.ModelPath?.Contains("ddg51", StringComparison.OrdinalIgnoreCase) ?? false)
            || (Ship.ModelPath?.Contains("renhai", StringComparison.OrdinalIgnoreCase) ?? false)
            || (Ship.ModelPath?.Contains("luyang3", StringComparison.OrdinalIgnoreCase) ?? false)
            || MaxRange >= 100000f;
        if (!isAadCapable)
            return false; // Point/local-defense ship: do NOT shoot at missiles passing by toward unrelated targets!

        // 3. Check if threat is genuinely inbound to any friendly ship in the defended task force
        bool threatensFriendly = false;
        foreach (var fr in Ship.All)
        {
            if (fr == null || !IsInstanceValid(fr) || fr.Sunk || fr.Side != Ship.Side || fr == Ship) continue;
            if (IsInboundToPoint(th.ThreatPosition, vDir, fr.GlobalPosition, maxCpaM: 3000f, out _))
            {
                threatensFriendly = true;
                break;
            }
        }
        if (!threatensFriendly) return false;

        // 4. Pulse-Doppler crossing-shot notch filter: avoid extreme beam-crossing shots with low radial velocity
        Vector3 toOwn = (Ship.GlobalPosition - th.ThreatPosition) with { Y = 0f };
        float dist = toOwn.Length();
        if (dist > 1f)
        {
            float radialSpd = Mathf.Abs(v.Dot(toOwn / dist));
            float cosAspect = Mathf.Abs(vDir.Dot(toOwn / dist)); // 1 = head-on/tail-on, 0 = 90° beam crossing
            if (ownCpa > 3500f && (radialSpd < 45f || cosAspect < 0.26f)) // > ~75° crossing aspect
                return false;
        }
        return true;
    }

    private static bool IsInboundToPoint(Vector3 threatPos, Vector3 threatDirFlat, Vector3 targetPos, float maxCpaM, out float cpaM)
    {
        Vector3 rel = (targetPos - threatPos) with { Y = 0f };
        float along = rel.Dot(threatDirFlat);
        if (along <= 0f)
        {
            cpaM = rel.Length();
            return false; // Moving away from target
        }
        Vector3 closest = threatPos + threatDirFlat * along;
        cpaM = ((targetPos - closest) with { Y = 0f }).Length();
        return cpaM <= maxCpaM;
    }

    public bool CanEngage(Track t)
    {
        if (Ship == null || Ship.Sunk || Ready <= 0 || t == null || !t.Alive) return false;
        if (TargetMode == Sm6TargetMode.HoldFire) return false;
        if (!Ships.Hulls.ShipSystemEffects.IsWeaponSystemUp(Ship, CellPrefix) || !Ships.Hulls.ShipSystemEffects.IsWeaponSystemUp(Ship, Name)) return false;
        bool asbm = IsAsbmTrack(t);
        if (asbm && Settings.PkAsbm <= 0.01f) return false; // Non-BMD SAMs (ESSM, SM-2MR, HHQ-16B) cannot intercept plunging ASBMs
        if (TargetMode == Sm6TargetMode.AscmOnly && asbm) return false;
        if (TargetMode == Sm6TargetMode.AsbmSbtOnly && !asbm) return false;
        if (!Ships.Orders.AawcSectorDoctrine.Covers(Ship, t.Threat)) return false;
        if (t.Threat != null && !PassesFireControlGeometry(t.Threat)) return false;
        return t.Range >= MinRange && t.Range <= MaxRange;
    }

    public static bool IsAsbmTrack(Track t) =>
        t != null && (t.Threat?.IsBallisticThreat == true || t.Position.Y > 1800f || t.Speed > 850f || t.Velocity.Y < -180f);

    public override void _ExitTree()
    {
        All.Remove(this);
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

    /// <summary>
    /// Enforces EMCON for SM-6 detection and firing:
    ///   - EMCON Delta/Charlie: own ship fire-control radar is active -> allowed
    ///   - EMCON Bravo (radars silent, Link 16 active): allowed ONLY if another emitting friendly ship/aircraft can provide a CEC/Link-16 cue
    ///   - EMCON Alpha (radars &amp; Link 16 silenced): strictly blocked — ship is dark and cannot detect or launch SM-6
    /// </summary>
    public bool HasRadarOrCecCueForEngagement()
    {
        if (Ship == null || !IsInstanceValid(Ship)) return false;
        var emcon = EmconController.Resolve(Ship);
        if (emcon == null) return true;
        if (emcon.EffectiveState is EmconState.Delta or EmconState.Charlie) return true;
        if (!emcon.AllowsLink16()) return false; // EMCON Alpha: completely dark

        foreach (var s in Ship.All)
        {
            if (s == null || !IsInstanceValid(s) || s.Sunk || s.Side != Ship.Side || s == Ship) continue;
            var otherEmcon = EmconController.Resolve(s);
            if (otherEmcon == null || otherEmcon.EffectiveState is EmconState.Delta or EmconState.Charlie)
                return true;
        }
        foreach (var ac in Aircraft.Aircraft.All)
        {
            if (ac == null || !IsInstanceValid(ac) || ac.IsDestroyed || ac.IsOnGround || ac.Side != Ship.Side || !ac.RadarEnabled) continue;
            var otherEmcon = EmconController.Resolve(ac);
            if (otherEmcon == null || otherEmcon.EffectiveState is EmconState.Delta or EmconState.Charlie)
                return true;
        }
        return false;
    }

    public override void _Process(double delta)
    {
        if (Ship == null || !IsInstanceValid(Ship) || Ship.Sunk) return;
        if (!HasRadarOrCecCueForEngagement()) return;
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
    /// Automatic AAW response governed by the side's _W (AMDC) Warfare Commander policy:
    ///   - Weapons Hold / Tight / Free + allowed track dispositions (Hostile / Suspect / Unknown / Neutral)
    ///   - Primary Area Air Defense ship fires exclusively until Winchester or lost -> automatic handoff to Secondary
    ///   - Vital Area (VA) immediate self-defense override; CIEA area defense gating
    /// </summary>
    private void StepAutoAawAircraft(float dt)
    {
        var cwc = Doctrine.WarfareCommanderState.ForSide(Ship.Side);
        cwc.ResolveActiveAadShooter(out _); // Keep Winchester/loss failover & alert state up to date

        if (TargetMode == Sm6TargetMode.HoldFire || Ready <= 0 || _cooldown > 0f || Ship.VlsCadenceFactor <= 0.01f)
            return;
        _autoAirCheckTimer -= dt;
        if (_autoAirCheckTimer > 0f) return;
        _autoAirCheckTimer = 0.85f;

        Vector3 anchor = cwc.GetDefenseAnchor() ?? Ship.GlobalPosition;

        foreach (var t in TrackFiles.Of(Ship.Side))
        {
            if (t == null || t.Category != TrackCategory.Air) continue;
            if (t.Echo?.Body is not Aircraft.Aircraft hostAc || !IsInstanceValid(hostAc)) continue;
            if (hostAc.IsDestroyed || hostAc.IsOnGround || hostAc.Side == Ship.Side) continue;

            if (!cwc.CanAutoEngageAirTrack(Ship, t, hostAc, out bool isVaSelfDefense)) continue;

            float rangeFromMe = Ship.GlobalPosition.DistanceTo(hostAc.GlobalPosition);
            if (rangeFromMe < MinRange || rangeFromMe > MaxRange) continue;

            // Cap automatic missiles in flight per air track to 2
            int inFlight = 0;
            foreach (var m in Sm6Missile.All)
                if (IsInstanceValid(m) && m.LaunchSide == Ship.Side && m.DirectTarget == hostAc) inFlight++;
            if (inFlight >= 2) continue;

            bool threatToProtected = isVaSelfDefense
                ? IsAircraftHeadingToward(hostAc, Ship.GlobalPosition) || IsAircraftHeadingToward(hostAc, anchor)
                : IsAircraftHeadingToward(hostAc, anchor) || IsAircraftHeadingToward(hostAc, Ship.GlobalPosition);

            if (!threatToProtected && Ship.Formation != null)
            {
                foreach (var member in Ship.Formation.Stations.Keys)
                {
                    if (member != null && IsInstanceValid(member) && !member.Sunk && IsAircraftHeadingToward(hostAc, member.GlobalPosition))
                    {
                        threatToProtected = true;
                        break;
                    }
                }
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
                ch.EnqueueOrUpdate(th, th, tr.TimeToGo, EffectiveSarhMode);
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
            if (!ch.CanAllocateChannel(EffectiveSarhMode, ps.Track.TimeToGo, ps.Track.Position, out _))
            {
                // Channels saturated: release uncommitted ripple reservation so connected escorts can help.
                AddCommitted(Ship, th, -ps.RoundsRemaining);
                ch.EnqueueOrUpdate(th, th, ps.Track.TimeToGo, EffectiveSarhMode);
                _pendingSalvos.RemoveAt(0);
                return;
            }

            LastCueViaCec = ps.ViaCec;
            LastCueSource = ps.CueSource;
            ps.RoundsRemaining--;
            if (ps.RoundsRemaining <= 0) _pendingSalvos.RemoveAt(0);

            var missile = FireCell(ps.Track, null);
            if (missile != null)
                ch.TryAllocateOrQueue(missile, th, ps.Track.TimeToGo, EffectiveSarhMode, out _, out _, ps.Track.Position);
            else
                AddCommitted(Ship, th, -1);
        }
        else
        {
            var cand = _candidates[0];
            var th = cand.Track.Threat;
            if (!ch.CanLaunchNow(EffectiveSarhMode, cand.Track.TimeToGo, cand.Track.Position, out _))
                return;

            ch.RemoveFromQueue(th);
            LastCueViaCec = cand.ViaCec;
            LastCueSource = cand.CueSource;
            AddCommitted(Ship, th, cand.Salvo);

            var missile = FireCell(cand.Track, null);
            if (missile != null)
            {
                ch.TryAllocateOrQueue(missile, th, cand.Track.TimeToGo, EffectiveSarhMode, out _, out _, cand.Track.Position);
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
            if (!Channels.CanLaunchNow(EffectiveSarhMode, tti, estPos, out string chReason))
            {
                GD.Print($"Sm6VlsLauncher: manual launch on {airTrack.Name} denied ({chReason})");
                return null;
            }
            LastCueViaCec = viaCec;
            LastCueSource = cueSrc;
            var launched = FireCell(null, airTrack);
            if (launched != null)
                Channels.TryAllocateOrQueue(launched, null, tti, EffectiveSarhMode, out _, out _, estPos);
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

        bool isBox = !string.IsNullOrEmpty(TrainableMount);
        Vector3? boxLaunchDir = null;
        if (isBox && Ship?.Rig != null)
        {
            Vector3? aimPos = threatTrack != null && threatTrack.Alive
                ? threatTrack.Position
                : (airTrack != null ? TrackFiles.EstimateNow(airTrack) with { Y = 120f } : null);
            if (aimPos is Vector3 ap)
            {
                Vector3 local = Ship.GlobalBasis.Inverse() * (ap - Ship.GlobalPosition);
                float train = Mathf.Atan2(local.X, -local.Z);
                float horiz = Mathf.Max(Mathf.Sqrt(local.X * local.X + local.Z * local.Z), 1f);
                float elev = Mathf.Clamp(Mathf.Atan2(local.Y - 18f, horiz), Mathf.DegToRad(8f), Mathf.DegToRad(62f));
                Ship.Rig.SetMount(TrainableMount, train, elev, false);
                Vector3 worldAim = (ap - (cell.Mouth?.GlobalPosition ?? Ship.GlobalPosition)).Normalized();
                boxLaunchDir = (worldAim with { Y = Mathf.Clamp(worldAim.Y, 0.16f, 0.85f) }).Normalized();
            }
            else
            {
                boxLaunchDir = (Ship.Forward + Vector3.Up * 0.45f).Normalized();
            }
        }

        if (!string.IsNullOrEmpty(cell.CoverName) && (Ship?.Rig == null || !Ship.Rig.SetCover(cell.CoverName, 1f)))
        {
            if (cell.Lid != null && IsInstanceValid(cell.Lid))
                cell.Lid.Rotation = new Vector3(Mathf.DegToRad(-88f), 0f, 0f);
        }
        else if (string.IsNullOrEmpty(cell.CoverName) && cell.Lid != null && IsInstanceValid(cell.Lid))
        {
            // Open procedural Mk 41 hinged armored hatch to reveal dark sooted empty VLS cell
            cell.Lid.Rotation = new Vector3(Mathf.DegToRad(-88f), 0f, 0f);
        }

        Vector3 mouthPos = cell.Mouth != null && IsInstanceValid(cell.Mouth)
            ? cell.Mouth.GlobalPosition
            : Ship.GlobalPosition + Ship.Forward * 38f + Vector3.Up * 7f;

        if (boxLaunchDir.HasValue)
            SpawnBoxSamLaunchFx(mouthPos, boxLaunchDir.Value);
        else
            SpawnMk41VlsLaunchFx(mouthPos);

        string tag = (Settings.ShortName ?? "SM6").Replace(" ", "_");
        var m = new Sm6Missile { Name = $"{tag}_{Ship.Name}_{cell.Index:00}" };
        float pk = threatTrack != null ? Pk(threatTrack) : Settings.PkAscm;
        // Initialize BEFORE AddChild so _Ready() has the real cell position, ThreatTrack, Settings & azimuth!
        m.Initialize(mouthPos, Ship, Settings, threatTrack, airTrack, pk, this, _rng.Randf(), EffectiveSarhMode, boxLaunchDir);
        Node world = World ?? Ship.GetParent();
        world?.AddChild(m);
        m.GlobalPosition = boxLaunchDir.HasValue ? mouthPos - boxLaunchDir.Value * 1.4f : mouthPos - Vector3.Up * 3.2f;
        Launched?.Invoke(m);
        return m;
    }

    private void SpawnBoxSamLaunchFx(Vector3 mouthPos, Vector3 launchDir)
    {
        if (DisplayServer.GetName() == "headless") return;
        Node world = World ?? Ship?.GetParent() ?? this;
        // Tube muzzle flash + forward smoke puff + rear Mk 29 backblast plume!
        F.Burst(world, new F.Spec
        {
            Amount = 14, LifeMin = 0.6f, LifeMax = 1.4f, EmitBox = new Vector3(0.25f, 0.25f, 0.25f),
            Direction = launchDir, Spread = 38f, SpeedMin = 6f, SpeedMax = 18f,
            Tau = 0.55f, Wind = F.WindVelocity(0.8f), SizeStart = 0.7f, SizeEnd = 3.2f, Opacity = 0.85f,
            ColorStart = new Color(0.96f, 0.94f, 0.88f), ColorEnd = new Color(0.82f, 0.83f, 0.85f),
            Emission = 4.2f, EmissionDecay = 0.22f, EmissionColor = new Color(1f, 0.62f, 0.22f), VisibleRadius = 600f,
        }, mouthPos);
        F.Burst(world, new F.Spec
        {
            Amount = 18, LifeMin = 1.6f, LifeMax = 3.4f, EmitBox = new Vector3(0.35f, 0.35f, 0.35f),
            Direction = -launchDir, Spread = 42f, SpeedMin = 8f, SpeedMax = 22f,
            Tau = 0.65f, Wind = F.WindVelocity(0.8f), SizeStart = 1.0f, SizeEnd = 4.8f, Opacity = 0.88f,
            ColorStart = new Color(0.90f, 0.88f, 0.84f), ColorEnd = new Color(0.76f, 0.78f, 0.80f),
            Emission = 3.0f, EmissionDecay = 0.18f, EmissionColor = new Color(1f, 0.52f, 0.18f), VisibleRadius = 650f,
        }, mouthPos - launchDir * 3.6f);
    }

    private static StandardMaterial3D _mk41HatchMat, _mk41ThroatMat;

    /// <summary>
    /// Attaches a flush procedural Mk 41 armored cell hatch + dark interior throat onto a VLS cell mouth empty,
    /// returning the hinge pivot node so opening it exposes the dark empty cell.
    /// </summary>
    public static Node3D AttachProceduralMk41Hatch(Node3D mouth)
    {
        if (mouth == null || !GodotObject.IsInstanceValid(mouth)) return null;
        if (mouth.FindChild("Mk41_HatchPivot", false, false) is Node3D existing) return existing;

        _mk41HatchMat ??= new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.39f, 0.42f), Metallic = 0.35f, Roughness = 0.65f };
        _mk41ThroatMat ??= new StandardMaterial3D { AlbedoColor = new Color(0.03f, 0.03f, 0.04f), Roughness = 0.95f };

        var throat = new MeshInstance3D
        {
            Name = "Mk41_EmptyThroat",
            Mesh = new BoxMesh { Size = new Vector3(0.62f, 0.04f, 0.62f) },
            MaterialOverride = _mk41ThroatMat,
            Position = new Vector3(0f, 0.01f, 0f),
        };
        mouth.AddChild(throat);

        var pivot = new Node3D
        {
            Name = "Mk41_HatchPivot",
            Position = new Vector3(0f, 0.04f, -0.34f), // Hinged along cell edge
        };
        mouth.AddChild(pivot);

        var cap = new MeshInstance3D
        {
            Name = "Mk41_HatchCap",
            Mesh = new BoxMesh { Size = new Vector3(0.68f, 0.05f, 0.68f) },
            MaterialOverride = _mk41HatchMat,
            Position = new Vector3(0f, 0.02f, 0.34f),
        };
        pivot.AddChild(cap);
        return pivot;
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
