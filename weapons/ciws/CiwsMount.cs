using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Link;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons.Doctrine;
using F = NavalWargame.Weapons.Fx.Fx;

namespace NavalWargame.Weapons.Ciws;

/// <summary>
/// Standalone, reusable Mk 15 Phalanx CIWS Block 1B mount controller.
/// Can be mounted onto any ship with a named hardpoint (e.g. `CIWS_Fwd`, `CIWS_Aft` on DDG-51):
///   - Loads reusable `phalanx_block1b.gltf` (replaces built-in placeholder meshes under the mount node)
///   - Autonomous local Ku-band closed-loop radar + Block 1B FLIR/EO-IR tracker (never feeds TrackFiles TQ or Link 16)
///   - Free azimuth train (`CIWS_Train`) &amp; elevation tilt (`CIWS_Elev`), spinning 6-barrel `CIWS_Barrels`
///   - Fires at 4,500 rpm (75 rds/s) within 1 nm (1,852 m) with real CIWS BRRRT audio, 20 mm tracer stream, and muzzle smoke
///   - Differentiates Pk vs subsonic ASCMs, supersonic ASCMs, and low/slow fliers (helicopters/aircraft)
/// </summary>
public partial class CiwsMount : Node
{
    public Ship Ship;
    public Node World;
    public string MountNodeName = "CIWS_Fwd";
    public string SettingsPath = CiwsSettings.DefaultPath;
    /// <summary>Half-arc azimuth limit relative to rest bearing (180 = full 360° free rotation).</summary>
    public float MaxTrainHalfArcDeg = 155f;
    public float RestBearingDeg = 0f;
    public bool Enabled = true;

    public int AmmoRemaining { get; private set; }
    public int MissingRounds => Mathf.Max(0, Settings.MagazineCapacity - AmmoRemaining);
    public int ReloadRounds(int count)
    {
        if (count <= 0) return 0;
        int add = Mathf.Min(count, MissingRounds);
        AmmoRemaining += add;
        return add;
    }
    public bool IsFiring { get; private set; }
    public bool TrackingLocalTarget { get; private set; }
    public int Kills { get; private set; }
    public string ActiveSensorTag { get; private set; } = "STBY";

    private CiwsSettings _settings;
    public CiwsSettings Settings => _settings ??= CiwsSettings.Load(SettingsPath);

    private Node3D _mountAnchor, _model, _trainNode, _elevNode, _barrelsNode, _muzzleNode;
    private Node3D _radarElevNode, _eoElevNode;
    private AudioStreamPlayer3D _fireAudio;
    private MeshInstance3D _muzzleFlash;
    private ImmediateMesh _tracerMesh;
    private MeshInstance3D _tracerObj;

    private float _trainDeg, _elevDeg;
    private float _roundAccum, _burstTimer, _smokeTimer;
    private IThreat _currentThreat;
    private Aircraft.Helicopter _currentHelo;
    private Aircraft.Aircraft _currentAc;
    private readonly List<(Vector3 pos, Vector3 vel, float life)> _tracers = new();
    private readonly RandomNumberGenerator _rng = new();

    public override void _Ready()
    {
        _rng.Randomize();
        var s = Settings;
        AmmoRemaining = s.MagazineCapacity;
        _trainDeg = RestBearingDeg;

        var shipModel = Ship?.Rig?.Model;
        _mountAnchor = shipModel?.FindChild(MountNodeName, true, false) as Node3D;
        if (_mountAnchor != null && !string.IsNullOrEmpty(s.ModelPath) && ResourceLoader.Exists(s.ModelPath) && GD.Load<PackedScene>(s.ModelPath) is PackedScene ps)
        {
            // Hide ALL legacy built-in CIWS nodes on the ship model (both children AND siblings like CIWS_Aft_Train/Elev!)
            foreach (Node ch in _mountAnchor.GetChildren())
                if (ch is Node3D n3) n3.Visible = false;
            foreach (string suffix in new[] { "_Train", "_Elev", "_Muzzle" })
                if (shipModel.FindChild($"{MountNodeName}{suffix}", true, false) is Node3D legacy)
                    legacy.Visible = false;

            _model = ps.Instantiate<Node3D>();
            _model.Name = $"{MountNodeName}_Phalanx1B";
            _mountAnchor.AddChild(_model);
            // node names: mount-module convention (assets/mounts/ciws, MOUNT_*) or the older standalone asset (CIWS_*)
            _trainNode = (_model.FindChild("MOUNT_Train", true, false) ?? _model.FindChild("CIWS_Train", true, false)) as Node3D;
            _elevNode = (_model.FindChild("MOUNT_Elev", true, false) ?? _model.FindChild("CIWS_Elev", true, false)) as Node3D;
            _barrelsNode = (_model.FindChild("MOUNT_Barrels", true, false) ?? _model.FindChild("CIWS_Barrels", true, false)) as Node3D;
            _muzzleNode = (_model.FindChild("MOUNT_Muzzle_01", true, false) ?? _model.FindChild("CIWS_Muzzle", true, false)) as Node3D;
            SetupModuleLods(_model);
        }
        else if (_mountAnchor != null)
        {
            _trainNode = _mountAnchor.FindChild($"{MountNodeName}_Train", true, false) as Node3D;
            _elevNode = _mountAnchor.FindChild($"{MountNodeName}_Elev", true, false) as Node3D;
            _barrelsNode = (_mountAnchor.FindChild($"{MountNodeName}_Barrel_Roll", true, false)
                ?? _mountAnchor.FindChild($"{MountNodeName}_Barrels", true, false)) as Node3D;
            _muzzleNode = (_mountAnchor.FindChild($"{MountNodeName}_Muzzle", true, false) as Node3D) ?? _elevNode ?? _trainNode ?? _mountAnchor;
            _radarElevNode = _mountAnchor.FindChild($"{MountNodeName}_Radar_Elev", true, false) as Node3D;
            _eoElevNode = _mountAnchor.FindChild($"{MountNodeName}_EO_Elev", true, false) as Node3D;
        }

        // Muzzle flash mesh on muzzle tip
        if (_muzzleNode != null && DisplayServer.GetName() != "headless")
        {
            _muzzleFlash = F.Flame(12f, new Color(1f, 0.96f, 0.78f), new Color(1f, 0.72f, 0.25f), new Color(1f, 0.4f, 0.1f), 0.3f);
            _muzzleFlash.Scale = new Vector3(0.28f, 0.28f, 1.35f);
            _muzzleFlash.Visible = false;
            _muzzleNode.AddChild(_muzzleFlash);
        }

        // 20 mm glowing tracer stream mesh
        if (DisplayServer.GetName() != "headless")
        {
            _tracerMesh = new ImmediateMesh();
            var tMat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(1f, 0.55f, 0.16f),
                EmissionEnabled = true,
                Emission = new Color(1f, 0.62f, 0.22f),
                EmissionEnergyMultiplier = 6.5f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            };
            _tracerObj = new MeshInstance3D { Mesh = _tracerMesh, MaterialOverride = tMat, TopLevel = true, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            AddChild(_tracerObj);
        }

        // Real CIWS BRRRT audio loop
        if (DisplayServer.GetName() != "headless" && !string.IsNullOrEmpty(s.FireSoundPath) && ResourceLoader.Exists(s.FireSoundPath))
        {
            var stream = ResourceLoader.Load<AudioStream>(s.FireSoundPath);
            if (stream is AudioStreamMP3 mp3) mp3.Loop = true;
            else if (stream is AudioStreamOggVorbis ogg) ogg.Loop = true;
            if (stream != null)
            {
                _fireAudio = new AudioStreamPlayer3D
                {
                    Name = $"{MountNodeName}_Audio",
                    Stream = stream,
                    UnitSize = 180f,
                    MaxDistance = 5500f,
                    VolumeDb = 1.5f,
                    AttenuationFilterCutoffHz = 12000f,
                };
                (_mountAnchor ?? (Node)this).AddChild(_fireAudio);
            }
        }
        ApplyPose();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        UpdateTracers(dt);

        if (Ship == null || !IsInstanceValid(Ship) || Ship.Sunk || !Enabled || _mountAnchor == null
            || !Ships.Hulls.ShipSystemEffects.IsWeaponSystemUp(Ship, Name))
        {
            StopFiring();
            return;
        }

        var s = Settings;
        Vector3 mountPos = _mountAnchor.GlobalPosition + Vector3.Up * 2f;

        // 1. Autonomous local Ku-band Radar + Block 1B FLIR search (strictly local — zero TrackFiles TQ / Link 16!)
        AcquireLocalTarget(mountPos, s, out Vector3 tgtPos, out Vector3 tgtVel, out bool hasTarget, out float pkBurst);
        TrackingLocalTarget = hasTarget;

        if (!hasTarget)
        {
            StopFiring();
            ActiveSensorTag = "SEARCH";
            // Gently return toward rest bearing
            _trainDeg = MoveAngleToward(_trainDeg, RestBearingDeg, s.TrainRateDeg * 0.45f * dt);
            _elevDeg = Mathf.MoveToward(_elevDeg, 0f, s.ElevRateDeg * 0.45f * dt);
            ApplyPose();
            return;
        }

        // 2. Closed-loop ballistic lead computation for 1,113 m/s 20 mm tungsten APDS
        float range = mountPos.DistanceTo(tgtPos);
        float tof = range / Mathf.Max(s.MuzzleVelocity, 400f);
        Vector3 leadPos = tgtPos + tgtVel * tof + Vector3.Up * (0.5f * 9.81f * tof * tof);
        Vector3 toLead = leadPos - mountPos;

        // Convert world aim vector into Ship local frame (Godot -Z bow, +X starboard, +Y up)
        Vector3 localAim = (Ship.GlobalBasis.Inverse() * toLead).Normalized();
        float desiredTrain = Mathf.RadToDeg(Mathf.Atan2(localAim.X, -localAim.Z));
        float desiredElev = Mathf.Clamp(Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(localAim.Y, -1f, 1f))), s.MinElevDeg, s.MaxElevDeg);

        // Clamp train to mount's safe firing arc around RestBearingDeg
        float relRest = WrapDeg(desiredTrain - RestBearingDeg);
        bool inArc = Mathf.Abs(relRest) <= MaxTrainHalfArcDeg;
        float clampedTrain = RestBearingDeg + Mathf.Clamp(relRest, -MaxTrainHalfArcDeg, MaxTrainHalfArcDeg);

        _trainDeg = MoveAngleToward(_trainDeg, clampedTrain, s.TrainRateDeg * dt);
        _elevDeg = Mathf.MoveToward(_elevDeg, desiredElev, s.ElevRateDeg * dt);
        ApplyPose();

        float trainErr = Mathf.Abs(WrapDeg(desiredTrain - _trainDeg));
        float elevErr = Mathf.Abs(desiredElev - _elevDeg);
        bool onTarget = inArc && trainErr < 4.5f && elevErr < 4.5f;
        bool inRange = range >= s.MinFireRange && range <= s.MaxFireRange;
        if (inRange && _currentThreat != null)
        {
            var doc = Ship?.GetNodeOrNull<ShipDoctrineController>("UnitDoctrine");
            if (doc != null && doc.DoctrineActive)
                inRange = doc.EvaluateTriggerRange(WeaponSystemKind.Ciws, _currentThreat, range, out _);
        }

        // Real Phalanx electromechanical firing cut-out cam: never fire if the barrel line-of-fire intersects own hull/superstructure!
        bool hullBlocked = false;
        if (onTarget && inRange && _muzzleNode != null)
        {
            Vector3 mPos = _muzzleNode.GlobalPosition;
            Vector3 mDir = (-_muzzleNode.GlobalBasis.Z).Normalized();
            var selfHit = Damage.HullProbe.Ray(Ship, mPos + mDir * 1.4f, mDir, 55f);
            hullBlocked = selfHit.Ok;
        }

        if (onTarget && inRange && !hullBlocked && AmmoRemaining > 0)
        {
            StartFiring();
            if (_fireAudio != null && _muzzleNode != null)
                Sfx.ApplyDistantMuffledLoop(_fireAudio, _muzzleNode.GlobalPosition, 1.5f, 380f, 5500f);
            if (_barrelsNode != null && IsInstanceValid(_barrelsNode))
                _barrelsNode.RotateZ(dt * 78f); // 750+ RPM barrel cluster spin (4,500 rds/min across 6 barrels!)

            float rps = s.RoundsPerMinute / 60f;
            _roundAccum += rps * dt;
            int shots = Mathf.Min((int)_roundAccum, AmmoRemaining);
            _roundAccum -= shots;
            AmmoRemaining -= shots;

            // Spawn visible 20 mm tracer streaks (1 in 5 rounds is a tracer)
            if (shots > 0 && _muzzleNode != null && DisplayServer.GetName() != "headless")
            {
                Vector3 mPos = _muzzleNode.GlobalPosition;
                Vector3 mDir = (-_muzzleNode.GlobalBasis.Z).Normalized();
                Vector3 spread = new(_rng.RandfRange(-0.012f, 0.012f), _rng.RandfRange(-0.012f, 0.012f), _rng.RandfRange(-0.012f, 0.012f));
                _tracers.Add((mPos, (mDir + spread).Normalized() * s.MuzzleVelocity, Mathf.Min(tof + 0.15f, 2.2f)));
            }

            // Muzzle smoke puffs (matching Ref Photo 2!)
            _smokeTimer -= dt;
            if (_smokeTimer <= 0f && _muzzleNode != null && DisplayServer.GetName() != "headless")
            {
                _smokeTimer = 0.08f;
                F.Burst(World ?? Ship.GetParent(), new F.Spec
                {
                    Amount = 4, LifeMin = 0.35f, LifeMax = 0.85f, EmitBox = new Vector3(0.2f, 0.2f, 0.2f),
                    Direction = (-_muzzleNode.GlobalBasis.Z).Normalized(), Spread = 35f, SpeedMin = 3f, SpeedMax = 10f,
                    Tau = 0.5f, Wind = F.WindVelocity(0.8f), SizeStart = 0.45f, SizeEnd = 2.4f, Opacity = 0.52f,
                    ColorStart = new Color(0.55f, 0.56f, 0.58f), ColorEnd = new Color(0.75f, 0.76f, 0.78f), VisibleRadius = 1800f,
                }, _muzzleNode.GlobalPosition);
            }

            // Autonomous closed-loop kill assessment at end of each burst
            _burstTimer += dt;
            if (_burstTimer >= s.BurstDuration)
            {
                _burstTimer = 0f;
                if (_rng.Randf() < pkBurst)
                    KillCurrentTarget(tgtPos);
            }
        }
        else
        {
            StopFiring();
        }
    }

    private void AcquireLocalTarget(Vector3 mountPos, CiwsSettings s, out Vector3 pos, out Vector3 vel, out bool found, out float pk)
    {
        pos = Vector3.Zero;
        vel = Vector3.Zero;
        found = false;
        pk = s.PkSubsonicAscm;
        _currentThreat = null;
        _currentHelo = null;
        _currentAc = null;

        float bestDist = Mathf.Max(s.LocalRadarRange, s.LocalFlirRange);

        bool enforce = CecRules.Load().EnforceHorizonAndChannels;

        // Priority 1: Incoming hostile ASCM / air-to-surface missiles (Ku-band closed-loop radar)
        foreach (var th in ThreatPicture.InFlight)
        {
            if (th == null || !th.ThreatAlive) continue;
            if (th.IsBallisticThreat) continue; // Terminal guns have 0% chance against plunging ASBMs
            if (th.ThreatLauncher == Ship) continue;
            bool friendly = (th.ThreatSide >= 0 && th.ThreatSide == Ship.Side) || (th.ThreatLauncher != null && th.ThreatLauncher.Side == Ship.Side);
            if (friendly) continue;
            if (enforce && !CanEngageLocally(mountPos, th.ThreatPosition)) continue;
            float d = mountPos.DistanceTo(th.ThreatPosition);
            if (d > s.LocalRadarRange || d >= bestDist) continue;
            bestDist = d;
            _currentThreat = th;
            pos = th.ThreatPosition;
            vel = th.ThreatVelocity;
            float spd = vel.Length();
            pk = spd >= 340f ? s.PkSupersonicAscm : s.PkSubsonicAscm;
            pk *= TargetManeuverModel.EvaluatePkMultiplier(mountPos, th.ThreatPosition, th.ThreatVelocity, th.CurrentLateralG, InterceptorKinematicsClass.GunfireCiws, radarGuided: true);
            ActiveSensorTag = "KU-RADAR";
            found = true;
        }
        if (found) return;

        // Priority 2: Low, slow hostile fliers (helicopters & low-altitude aircraft — Block 1B FLIR/EO-IR)
        const float MaxAircraftAltM = 450f; // ~1,500 ft AGL ceiling for Phalanx CIWS vs aircraft
        foreach (var h in Aircraft.Helicopter.All)
        {
            if (h == null || !IsInstanceValid(h) || h.Crashed || !h.IsAirborne || h.Side == Ship.Side) continue;
            if (h.GlobalPosition.Y > MaxAircraftAltM) continue;
            if (enforce && !CanEngageLocally(mountPos, h.GlobalPosition)) continue;
            float d = mountPos.DistanceTo(h.GlobalPosition);
            if (d > s.LocalFlirRange || d >= bestDist) continue;
            bestDist = d;
            _currentHelo = h;
            pos = h.GlobalPosition;
            vel = h.Forward * h.Speed;
            pk = s.PkLowSlowFlier;
            ActiveSensorTag = "FLIR-EO";
            found = true;
        }
        foreach (var ac in Aircraft.Aircraft.All)
        {
            if (ac == null || !IsInstanceValid(ac) || ac.IsDestroyed || ac.IsFalling || ac.IsOnGround || ac.Side == Ship.Side) continue;
            if (ac.GlobalPosition.Y > MaxAircraftAltM) continue;
            if (enforce && !CanEngageLocally(mountPos, ac.GlobalPosition)) continue;
            float d = mountPos.DistanceTo(ac.GlobalPosition);
            if (d > s.LocalFlirRange || d >= bestDist) continue;
            bestDist = d;
            _currentAc = ac;
            _currentHelo = null;
            pos = ac.GlobalPosition;
            vel = ac.Forward * ac.Speed;
            pk = ac.Speed < 160f ? s.PkLowSlowFlier : s.PkSubsonicAscm;
            pk *= TargetManeuverModel.EvaluatePkMultiplier(mountPos, ac.GlobalPosition, ac.Forward * ac.Speed, ac.CurrentLateralG, InterceptorKinematicsClass.GunfireCiws, radarGuided: false);
            ActiveSensorTag = "FLIR-EO";
            found = true;
        }
    }

    private bool CanEngageLocally(Vector3 mountPos, Vector3 targetPos)
    {
        if (BlindArcs.IsMasked(Ship, MountNodeName, targetPos, out _)) return false;
        var vision = VisionRules.Load();
        float mountHeight = Mathf.Max(mountPos.Y, 6f);
        float targetAlt = Mathf.Max(targetPos.Y, 0f);
        float hDist = new Vector2(targetPos.X - mountPos.X, targetPos.Z - mountPos.Z).Length();
        if (hDist > vision.Horizon(mountHeight, targetAlt, SightBy.Radar)) return false;
        if (vision.LandBlocks && Sight.LandBetween(vision, Ship, mountPos with { Y = 0f }, mountHeight, targetPos with { Y = 0f }, targetAlt))
            return false;
        return true;
    }

    private void KillCurrentTarget(Vector3 at)
    {
        Kills++;
        Node world = World ?? Ship?.GetParent();
        if (world != null && DisplayServer.GetName() != "headless")
        {
            Sfx.Play(world, Sfx.LightDetonation, at);
            F.Burst(world, new F.Spec
            {
                Amount = 20, LifeMin = 0.4f, LifeMax = 1.0f, EmitBox = new Vector3(1.5f, 1.5f, 1.5f), Spread = 180f,
                SpeedMin = 8f, SpeedMax = 35f, Tau = 0.5f, SizeStart = 5f, SizeEnd = 18f, Draw = F.Draw.Fireball,
                Heat = 12f, HeatBias = 0.2f, VisibleRadius = 6000f,
            }, at);
            F.Burst(world, new F.Spec
            {
                Amount = 20, LifeMin = 8f, LifeMax = 15f, EmitBox = new Vector3(2f, 2f, 2f), Spread = 180f,
                SpeedMin = 4f, SpeedMax = 14f, Tau = 1.2f, Wind = F.WindVelocity(0.8f), SizeStart = 6f, SizeEnd = 22f,
                Opacity = 0.85f, ColorStart = new Color(0.16f, 0.15f, 0.14f), ColorEnd = new Color(0.38f, 0.37f, 0.36f), VisibleRadius = 6000f,
            }, at);
        }
        _currentThreat?.Destroy(at);
        _currentThreat = null;
        if (_currentAc != null && IsInstanceValid(_currentAc) && !_currentAc.IsDestroyed)
            _currentAc.ShootDown(at);
        _currentAc = null;
        _currentHelo = null;
        StopFiring();
    }

    private void StartFiring()
    {
        IsFiring = true;
        if (_muzzleFlash != null) _muzzleFlash.Visible = true;
        if (_fireAudio != null && IsInstanceValid(_fireAudio) && !_fireAudio.Playing)
            _fireAudio.Play();
    }

    private void StopFiring()
    {
        IsFiring = false;
        _burstTimer = 0f;
        if (_muzzleFlash != null) _muzzleFlash.Visible = false;
        if (_fireAudio != null && IsInstanceValid(_fireAudio) && _fireAudio.Playing)
            _fireAudio.Stop();
    }

    private void ApplyPose()
    {
        if (_trainNode != null && IsInstanceValid(_trainNode))
            _trainNode.Rotation = new Vector3(0f, -Mathf.DegToRad(_trainDeg), 0f);
        float elevRad = Mathf.DegToRad(_elevDeg);
        if (_elevNode != null && IsInstanceValid(_elevNode))
            _elevNode.Rotation = new Vector3(elevRad, 0f, 0f);
        if (_radarElevNode != null && IsInstanceValid(_radarElevNode))
            _radarElevNode.Rotation = new Vector3(elevRad, 0f, 0f);
        if (_eoElevNode != null && IsInstanceValid(_eoElevNode))
            _eoElevNode.Rotation = new Vector3(elevRad, 0f, 0f);
    }

    private void UpdateTracers(float dt)
    {
        if (_tracerMesh == null) return;
        for (int i = _tracers.Count - 1; i >= 0; i--)
        {
            var t = _tracers[i];
            t.pos += t.vel * dt;
            t.vel += Vector3.Down * 9.81f * dt;
            t.life -= dt;
            if (t.life <= 0f || t.pos.Y <= 0f) _tracers.RemoveAt(i);
            else _tracers[i] = t;
        }
        _tracerMesh.ClearSurfaces();
        if (_tracers.Count == 0) return;
        _tracerMesh.SurfaceBegin(Mesh.PrimitiveType.Lines);
        foreach (var t in _tracers)
        {
            Vector3 tail = t.pos - t.vel.Normalized() * 14f;
            _tracerMesh.SurfaceAddVertex(tail);
            _tracerMesh.SurfaceAddVertex(t.pos);
        }
        _tracerMesh.SurfaceEnd();
    }

    private static float WrapDeg(float a) => Mathf.PosMod(a + 180f, 360f) - 180f;
    private static float MoveAngleToward(float cur, float target, float maxStep)
    {
        float err = WrapDeg(target - cur);
        return cur + Mathf.Clamp(err, -maxStep, maxStep);
    }

    /// <summary>Mount-module far LODs (`*_Far`) take over beyond 1,400 m, `Fine_*` parts drop out at 450 m and AO reads UV2, as ModelRig does.</summary>
    private static void SetupModuleLods(Node root)
    {
        foreach (Node n in root.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mi = (MeshInstance3D)n;
            string nm = mi.Name;
            if (nm.EndsWith("_Far")) { mi.VisibilityRangeBegin = 1400f; mi.VisibilityRangeBeginMargin = 60f; }
            else
            {
                bool fine = nm.StartsWith("Fine_");
                mi.VisibilityRangeEnd = fine ? 450f : 1400f;
                mi.VisibilityRangeEndMargin = fine ? 40f : 60f;
                if (fine) mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            }
            mi.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
            if (mi.Mesh == null) continue;
            for (int i = 0; i < mi.Mesh.GetSurfaceCount(); i++)
                if (mi.Mesh.SurfaceGetMaterial(i) is StandardMaterial3D m && m.AOEnabled)
                {
                    m.AOOnUV2 = true;          // the module AO atlas is baked on UV2
                    m.AOLightAffect = 0.45f;
                }
        }
    }
}
