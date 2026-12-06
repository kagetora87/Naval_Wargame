using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using NavalWargame.Crew;
using NavalWargame.Ships;
using NavalWargame.Weapons;

namespace NavalWargame.Vehicles;

public enum JltvRoofMountConfig
{
    M2HeavyMgRing,
    CrowsRws,
    C2Unarmed,
}

/// <summary>
/// USMC Oshkosh JLTV Command &amp; Control (Leader) Vehicle for NMESIS batteries:
///   - Required within 1,000 m (1 km) and alive for NMESIS launchers to execute NSM Fire Missions
///   - Inherits <see cref="GroundVehicleBase"/> (road/off-road driving, 0.59 m wheel spin, headlights, engine audio)
///   - Reconfigurable roof turret ring (<c>Roof_Mount</c> -> <c>Turret_Train</c> -> <c>Turret_Elev</c>) manned by a <see cref="CrewFigure"/>
///   - Hollow armored cab with sitting <see cref="CrewFigure"/> Marines who can exit &amp; embark via animated opening doors (<c>Door_FL/FR/RL/RR</c>)
/// </summary>
public partial class JltvVehicle : GroundVehicleBase
{
    public static new readonly List<JltvVehicle> All = new();

    public const string DefaultModelPath = "res://assets/vehicles/jltv/jltv.gltf";
    public const float CommandRangeMeters = 1000f; // 1 km NMESIS C2 control radius

    public JltvRoofMountConfig MountConfig { get; private set; } = JltvRoofMountConfig.M2HeavyMgRing;
    public bool CrewDismounted { get; private set; }
    public float DoorsOpen01 { get; private set; }

    private Node3D _roofMount, _turretTrain, _turretElev, _turretGunnerSpot;
    private readonly Node3D[] _doors = new Node3D[4]; // FL, FR, RL, RR
    private readonly Basis[] _doorRest = new Basis[4];
    private readonly float[] _doorOpenSign = { -1f, 1f, -1f, 1f }; // outward swing around local +Y
    private readonly Node3D[] _seatAnchors = new Node3D[4];
    private readonly List<CrewFigure> _cabCrew = new();
    private CrewFigure _turretGunner;
    private float _turretYaw, _scanPhase;
    private bool _wantDoorsOpen;
    private readonly RandomNumberGenerator _rng = new();

    public string MissionStatus => Destroyed ? "DESTROYED"
        : CrewDismounted ? "CREW DISMOUNTED · C2 ACTIVE"
        : DriveRoute.Count > RouteIndex ? $"{(OnRoadNow ? "ROAD" : "OFF-ROAD")} ({Speed * 3.6f:0} km/h)"
        : $"C2 READY ({ControlledNmesisCount()} NMESIS IN 1 KM)";

    public int ControlledNmesisCount()
    {
        if (Destroyed) return 0;
        int n = 0;
        foreach (var nm in NmesisVehicle.All)
        {
            if (nm == null || !IsInstanceValid(nm) || nm.Side != Side) continue;
            if (GlobalPosition.DistanceTo(nm.GlobalPosition) <= CommandRangeMeters) n++;
        }
        return n;
    }

    public override void _EnterTree() { base._EnterTree(); if (!All.Contains(this)) All.Add(this); }
    public override void _ExitTree() { All.Remove(this); base._ExitTree(); }

    public override void _Ready()
    {
        _rng.Randomize();
        if (ResourceLoader.Exists(DefaultModelPath) && GD.Load<PackedScene>(DefaultModelPath) is PackedScene ps)
        {
            var model = ps.Instantiate<Node3D>();
            AddChild(model);
            BindChassisNodes(model);

            _roofMount = model.FindChild("Roof_Mount", true, false) as Node3D;
            _turretTrain = model.FindChild("Turret_Train", true, false) as Node3D;
            _turretElev = model.FindChild("Turret_Elev", true, false) as Node3D;
            _turretGunnerSpot = model.FindChild("Turret_Gunner", true, false) as Node3D;

            string[] doorNames = { "Door_FL", "Door_FR", "Door_RL", "Door_RR" };
            string[] seatNames = { "Seat_FL", "Seat_FR", "Seat_RL", "Seat_RR" };
            for (int i = 0; i < 4; i++)
            {
                _doors[i] = model.FindChild(doorNames[i], true, false) as Node3D;
                _doorRest[i] = _doors[i]?.Basis ?? Basis.Identity;
                _seatAnchors[i] = model.FindChild(seatNames[i], true, false) as Node3D;
            }

            SpawnCrew();
        }
        AlignToTerrain();
    }

    private void SpawnCrew()
    {
        // Turret gunner standing inside the rotating Roof_Mount ring
        if (_turretGunnerSpot != null)
        {
            _turretGunner = new CrewFigure
            {
                Name = "JLTV_TurretGunner",
                FaceIndex = _rng.RandiRange(0, 7),
                Position = Vector3.Zero,
                Scale = Vector3.One * 0.85f,
            };
            _turretGunnerSpot.AddChild(_turretGunner);
            _turretGunner.SetGunner(true);
        }

        // 3 Marines seated inside the armored cab (Driver FL, Commander FR, Radio Op RL)
        for (int i = 0; i < 3; i++)
        {
            if (_seatAnchors[i] == null) continue;
            var fig = new CrewFigure
            {
                Name = $"JLTV_Crew_{i + 1}",
                FaceIndex = _rng.RandiRange(0, 7),
                Position = new Vector3(0f, -0.32f, 0f), // seated height inside cab
                Scale = Vector3.One * 0.78f,
            };
            _seatAnchors[i].AddChild(fig);
            _cabCrew.Add(fig);
        }
    }

    public void CycleMountConfig()
    {
        MountConfig = (JltvRoofMountConfig)(((int)MountConfig + 1) % 3);
        bool showWeapon = MountConfig != JltvRoofMountConfig.C2Unarmed;
        if (_turretTrain != null && IsInstanceValid(_turretTrain))
            _turretTrain.Visible = showWeapon;
        if (_turretGunner != null && IsInstanceValid(_turretGunner))
            _turretGunner.Visible = MountConfig == JltvRoofMountConfig.M2HeavyMgRing;
        LastAlert = $"Roof mount configured: {MountConfigLabel(MountConfig)}.";
    }

    public static string MountConfigLabel(JltvRoofMountConfig cfg) => cfg switch
    {
        JltvRoofMountConfig.M2HeavyMgRing => "M2HB RING (MANNED)",
        JltvRoofMountConfig.CrowsRws => "CROWS RWS (REMOTE)",
        _ => "C2 MAST (UNARMED)",
    };

    public void ToggleDismountCrew()
    {
        if (Destroyed) return;
        if (!CrewDismounted)
        {
            // Halt vehicle, swing doors open, play door sound, and dismount Marines beside vehicle!
            DriveRoute.Clear();
            RouteIndex = 0;
            CrewDismounted = true;
            _wantDoorsOpen = true;
            PlayDoorSlam();
            Vector3[] offsets = { new(-2.2f, 0f, -0.8f), new(2.2f, 0f, -0.8f), new(-2.4f, 0f, 1.0f) };
            for (int i = 0; i < _cabCrew.Count; i++)
            {
                var fig = _cabCrew[i];
                if (fig == null || !IsInstanceValid(fig)) continue;
                fig.GetParent()?.RemoveChild(fig);
                AddChild(fig);
                fig.Scale = Vector3.One * 0.92f;
                fig.Position = offsets[i % offsets.Length];
            }
            LastAlert = "Cab doors open — Marine C2 crew dismounted around JLTV.";
        }
        else
        {
            CrewDismounted = false;
            _wantDoorsOpen = false;
            PlayDoorSlam();
            for (int i = 0; i < _cabCrew.Count; i++)
            {
                var fig = _cabCrew[i];
                if (fig == null || !IsInstanceValid(fig) || _seatAnchors[i] == null) continue;
                fig.GetParent()?.RemoveChild(fig);
                _seatAnchors[i].AddChild(fig);
                fig.Scale = Vector3.One * 0.78f;
                fig.Position = new Vector3(0f, -0.32f, 0f);
            }
            LastAlert = "Crew embarked — doors secured for road march.";
        }
    }

    public override bool OrderDriveTo(Vector3 destWorld)
    {
        if (CrewDismounted) ToggleDismountCrew();
        return base.OrderDriveTo(destWorld);
    }

    private void PlayDoorSlam()
    {
        Sfx.Play(World ?? this, VehicleSfx.DoorSlam, GlobalPosition + Vector3.Up * 1.4f);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        StepGroundDriving(dt);
        StepDoors(dt);
        StepTurret(dt);
    }

    private void StepDoors(float dt)
    {
        float tgt = _wantDoorsOpen ? 1f : 0f;
        if (Mathf.Abs(DoorsOpen01 - tgt) < 0.001f) return;
        DoorsOpen01 = Mathf.MoveToward(DoorsOpen01, tgt, dt / 0.65f);
        float ang = Mathf.DegToRad(66f * DoorsOpen01);
        for (int i = 0; i < 4; i++)
        {
            if (_doors[i] != null && IsInstanceValid(_doors[i]))
                _doors[i].Basis = _doorRest[i] * new Basis(Vector3.Up, ang * _doorOpenSign[i]);
        }
    }

    private void StepTurret(float dt)
    {
        if (_turretTrain == null || !IsInstanceValid(_turretTrain) || !_turretTrain.Visible) return;
        _scanPhase += dt;

        // Track nearest hostile surface vessel within 2.5 km, else gentle tactical sector scan
        float wantYaw = Mathf.Sin(_scanPhase * 0.35f) * 0.85f;
        Ship best = null;
        float bestD2 = 2500f * 2500f;
        foreach (var sh in Ship.All)
        {
            if (sh == null || !IsInstanceValid(sh) || sh.Sunk || sh.Side == Side) continue;
            float d2 = GlobalPosition.DistanceSquaredTo(sh.GlobalPosition);
            if (d2 < bestD2) { bestD2 = d2; best = sh; }
        }
        if (best != null)
        {
            Vector3 local = GlobalTransform.AffineInverse() * best.GlobalPosition;
            wantYaw = Mathf.Atan2(-local.X, -local.Z);
        }

        float err = Mathf.PosMod(wantYaw - _turretYaw + Mathf.Pi, Mathf.Tau) - Mathf.Pi;
        _turretYaw += Mathf.Clamp(err, -1.6f * dt, 1.6f * dt);
        _turretTrain.Rotation = new Vector3(0f, _turretYaw, 0f);
    }
}

/// <summary>Shared vehicle sound definitions (launcher raise/lower, canister lid slam, door slam).</summary>
public static class VehicleSfx
{
    public static readonly Sfx.Def LidSlam = new()
    {
        Takes = new[] { "res://assets/audio/vehicles/lid_slam.mp3", "res://assets/audio/vehicles/lid_slam2.mp3" },
        Db = 0f, UnitSize = 95f, MaxDistance = 3500f, PitchRand = 0.05f, DistantMuffled = true,
    };

    public static readonly Sfx.Def DoorSlam = new()
    {
        Takes = new[] { "res://assets/audio/vehicles/door_slam1.mp3", "res://assets/audio/vehicles/door_slam2.mp3" },
        Db = -2f, UnitSize = 55f, MaxDistance = 1200f, PitchRand = 0.06f,
    };
}
