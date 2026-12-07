using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Sonar;
using NavalWargame.Weapons.Torpedo;

namespace NavalWargame.Ships;

/// <summary>
/// Virginia-class Block V (and general SSN) submarine extending <see cref="Ship"/> with:
///   - Continuous depth control (Surfaced, Periscope, Shallow, Above/Below Thermocline Layer, Deep)
///   - Smooth diving/surfacing pitch, retractable sail masts at Periscope Depth, spinning pump-jet rotor
///   - Real acoustic signature (<see cref="SonarEcho"/>) &amp; <see cref="SonarSensor"/> (AN/BQQ-10 LAB+LWWAA+TB-29A)
///   - 40x BGM-109 Tomahawk Block V VLS cells (2x6 forward VPT + 4x7 midships VPM)
///   - 4x 533 mm forward torpedo tubes with 26x Mk 48 Mod 7 ADCAP heavyweight torpedoes
///   - Translucent surface-projection silhouette so submerged subs stay readable from RTS altitude
/// </summary>
public partial class Submarine : Ship
{
    public static readonly List<Submarine> AllSubs = new();

    public string SubmarineSettingsPath = SubmarineSettings.DefaultPath;
    public SubmarineSettings SubSettings => _subSettings ??= SubmarineSettings.Load(SubmarineSettingsPath);
    private SubmarineSettings _subSettings;

    /// <summary>Current keel/hull depth below the ocean surface (m, >= 0; 0 = surfaced).</summary>
    [Export] public float CurrentDepthMeters = 0f;
    /// <summary>Ordered target depth (m).</summary>
    public float OrderedDepthMeters { get; private set; }
    public float DivePitchDeg { get; private set; }
    public bool IsSubmerged => CurrentDepthMeters > 8f;
    public bool AtPeriscopeOrSurface => CurrentDepthMeters <= SubSettings.PeriscopeDepthMeters + 2.5f;

    public SonarSensor Sonar { get; private set; }
    public SonarEcho AcousticEcho { get; private set; }
    public TorpedoLauncher Torpedoes { get; private set; }
    public Wsm.SubmarineComms Comms { get; private set; }

    private Node3D _sailMasts, _pumpJetRotor;
    private MeshInstance3D _surfaceGhost;
    private float _mastExtend01 = 1f;
    private float _mastBaseY;
    public int TorpedoHitsTaken { get; private set; }
    public bool EmergencyBlowActive { get; private set; }
    public float EmergencyRepairTimer { get; private set; }
    private float _sinkRollDeg;
    private readonly RandomNumberGenerator _subRng = new();

    public string DepthBandName
    {
        get
        {
            if (Sunk) return "SUNK";
            if (EmergencyBlowActive) return CurrentDepthMeters <= 2f ? "REPAIRING ON SURFACE" : "EMERGENCY BLOW!";
            float layer = SonarRules.Load().ThermoclineDepthMeters;
            if (CurrentDepthMeters < 3f) return "SURFACED";
            if (CurrentDepthMeters <= SubSettings.PeriscopeDepthMeters + 3f) return "PERISCOPE";
            if (CurrentDepthMeters < layer - 5f) return "ABOVE LAYER";
            if (CurrentDepthMeters <= layer + 10f) return "IN LAYER";
            if (CurrentDepthMeters < 220f) return "BELOW LAYER";
            return "DEEP";
        }
    }

    public bool IsCavitating => AcousticEcho != null && AcousticEcho.IsCavitating(SonarRules.Load());
    public float CavitationSpeedKnots => SonarModel.CavitationSpeedKnots(CurrentDepthMeters, true, SonarRules.Load());

    public void OrderDepth(float meters)
    {
        OrderedDepthMeters = Mathf.Clamp(meters, 0f, SubSettings.TestDepthMeters);
    }

    public override void _EnterTree()
    {
        base._EnterTree();
        if (!AllSubs.Contains(this)) AllSubs.Add(this);
    }

    public override void _ExitTree()
    {
        base._ExitTree();
        AllSubs.Remove(this);
    }

    public override void _Ready()
    {
        var s = SubSettings;
        if (string.IsNullOrEmpty(ModelPath)) ModelPath = s.ModelPath;
        if (string.IsNullOrEmpty(MobilityPath)) MobilityPath = "res://ships/mobility/ssn_mobility.tres";
        Length = 140.2f;
        Beam = 10.4f;
        Draft = 9.8f;
        GasTurbineOverride = false; // Nuclear reactor + shrouded pump-jet — silent!
        OrderedDepthMeters = Mathf.Clamp(CurrentDepthMeters, 0f, s.TestDepthMeters);

        base._Ready();

        // Find articulated submarine parts
        if (Rig?.Model != null)
        {
            _sailMasts = Rig.Model.FindChild("Sail_Masts", true, false) as Node3D;
            if (_sailMasts != null) _mastBaseY = _sailMasts.Position.Y;
            _pumpJetRotor = Rig.Model.FindChild("PumpJet_Rotor", true, false) as Node3D;
        }

        // Configure submarine acoustic echo (overrides default surface ship echo added by Ship._Ready)
        AcousticEcho = GetNodeOrNull<SonarEcho>("SonarEcho");
        if (AcousticEcho == null)
        {
            AcousticEcho = new SonarEcho { Name = "SonarEcho", Body = this };
            AddChild(AcousticEcho);
        }
        AcousticEcho.IsSubmarine = true;
        AcousticEcho.BaseNoiseDb = s.BaseNoiseDb;
        AcousticEcho.NoisePerKnotDb = s.NoisePerKnotDb;
        AcousticEcho.QuietSpeedKnots = s.QuietSpeedKnots;
        AcousticEcho.BaseTargetStrengthDb = s.BaseTargetStrengthDb;

        // Attach AN/BQQ-10(V)4 Sonar Sensor (LAB + LWWAA + TB-29A Towed Array)
        Sonar = new SonarSensor
        {
            Name = "SonarSensor",
            OwnerShip = this,
            SettingsPath = s.SonarFile,
            PassiveEnabled = true,
            ActiveEnabled = false,
        };
        AddChild(Sonar);

        // Attach 4x 533 mm Forward Torpedo Tube Launcher (26x Mk 48 Mod 7 ADCAP)
        Torpedoes = new TorpedoLauncher
        {
            Name = "TorpedoLauncher",
            OwnerShip = this,
            TotalRounds = s.TorpedoCapacity,
            TubeCount = s.TorpedoTubes,
        };
        AddChild(Torpedoes);

        // Attach WSM submarine comms controller (enforced only when WsmRules.EnforceSubComms is true)
        Comms = Wsm.SubmarineComms.For(this);

        // Translucent surface silhouette outline (visible from high RTS camera when submerged)
        BuildSurfaceSilhouette();
    }

    private void BuildSurfaceSilhouette()
    {
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = Side == 0 ? new Color(0.18f, 0.78f, 0.92f, 0.24f) : new Color(0.95f, 0.30f, 0.28f, 0.22f),
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            NoDepthTest = false,
        };
        var mesh = new CapsuleMesh { Radius = Beam * 0.54f, Height = Length * 0.92f, RadialSegments = 16, Rings = 4 };
        _surfaceGhost = new MeshInstance3D
        {
            Name = "SubSurfaceSilhouette",
            Mesh = mesh,
            MaterialOverride = mat,
            Rotation = new Vector3(Mathf.Pi * 0.5f, 0f, 0f),
            Scale = new Vector3(1f, 1f, 0.08f),
            Position = new Vector3(0f, 0.25f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        AddChild(_surfaceGhost);
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (Sunk)
        {
            // Catastrophic break-up & plunge to seabed
            CurrentDepthMeters = Mathf.Min(CurrentDepthMeters + 9.5f * dt, 480f);
            DivePitchDeg = Mathf.Lerp(DivePitchDeg, -36f, 1f - Mathf.Exp(-dt * 1.5f));
            _sinkRollDeg = Mathf.Lerp(_sinkRollDeg, 34f, 1f - Mathf.Exp(-dt * 1.2f));
            _visual.Position = new Vector3(0f, -CurrentDepthMeters, 0f);
            _visual.Rotation = new Vector3(Mathf.DegToRad(DivePitchDeg), 0f, Mathf.DegToRad(_sinkRollDeg));
            if (_surfaceGhost != null) _surfaceGhost.Visible = false;
            return;
        }

        base._PhysicsProcess(delta);

        var s = SubSettings;
        if (EmergencyBlowActive)
        {
            OrderedDepthMeters = 0f;
            TargetSpeed = 0f;
            if (CurrentDepthMeters <= 1.5f)
            {
                EmergencyRepairTimer -= dt;
                if (EmergencyRepairTimer <= 0f) EmergencyBlowActive = false;
            }
        }
        float err = OrderedDepthMeters - CurrentDepthMeters;
        float diveRate = EmergencyBlowActive ? s.DiveRateMetersPerSec * 2.4f : s.DiveRateMetersPerSec;
        float maxStep = diveRate * dt;
        float step = Mathf.Clamp(err, -maxStep, maxStep);
        CurrentDepthMeters = Mathf.Clamp(CurrentDepthMeters + step, 0f, s.TestDepthMeters);

        // Realistic diving/surfacing pitch angle (nose down when diving, nose up when rising)
        float targetPitch = Mathf.Abs(err) > 0.6f
            ? Mathf.Clamp(-err * 0.45f, -s.MaxDivePitchDeg, s.MaxDivePitchDeg)
            : 0f;
        DivePitchDeg = Mathf.Lerp(DivePitchDeg, targetPitch, 1f - Mathf.Exp(-dt * 2.2f));

        // Retractable sail masts: raise at Surface/Periscope Depth, retract smoothly when deeper
        float wantMast = AtPeriscopeOrSurface ? 1f : 0f;
        _mastExtend01 = Mathf.MoveToward(_mastExtend01, wantMast, dt * 0.35f);
        if (_sailMasts != null && IsInstanceValid(_sailMasts))
            _sailMasts.Position = new Vector3(_sailMasts.Position.X, _mastBaseY - (1f - _mastExtend01) * 5.2f, _sailMasts.Position.Z);

        // Spin shrouded pump-jet rotor proportional to speed
        if (_pumpJetRotor != null && IsInstanceValid(_pumpJetRotor))
            _pumpJetRotor.RotateZ(dt * (1.2f + Speed * 0.85f));

        // Surface silhouette marker visible only when submerged & visible to player
        if (_surfaceGhost != null)
        {
            _surfaceGhost.Visible = CurrentDepthMeters > 8f && Shown > 0.1f;
            _surfaceGhost.Position = new Vector3(0f, 0.3f, 0f);
        }
    }

    /// <summary>
    /// Realistic underwater torpedo hit resolution (no underwater fire/smoke):
    /// severe ADCAP hit either causes catastrophic hull breach (sinking + surfacing oil slick &amp; debris)
    /// or forces an emergency ballast blow to the surface to attempt damage control/repairs.
    /// </summary>
    public void OnTorpedoHit(Torpedo torp)
    {
        if (Sunk) return;
        _subRng.Randomize();
        TorpedoHitsTaken++;
        // First ADCAP hit: ~70% catastrophic sink, ~30% emergency surface & repair; second hit always sinks
        bool catastrophic = TorpedoHitsTaken >= 2 || _subRng.Randf() < 0.70f;
        if (catastrophic)
        {
            Sunk = true;
            EmergencyBlowActive = false;
            Speed = 0f;
            TargetSpeed = 0f;
            if (Sonar != null) { Sonar.PassiveEnabled = false; Sonar.ActiveEnabled = false; }
            SpawnOilSlickAndDebris();
            GD.Print($"{Name}: CATASTROPHIC HULL BREACH from {torp?.Settings?.DisplayName ?? "torpedo"} — breaking apart and sinking (oil slick & debris surfacing).");
        }
        else
        {
            EmergencyBlowActive = true;
            EmergencyRepairTimer = 45f;
            OrderedDepthMeters = 0f;
            TargetSpeed = 0f;
            GD.Print($"{Name}: SEVERE FLOODING from {torp?.Settings?.DisplayName ?? "torpedo"} — EMERGENCY BLOW to surface for damage control!");
        }
    }

    private void SpawnOilSlickAndDebris()
    {
        Node world = GetParent();
        if (world == null) return;
        var site = new Node3D
        {
            Name = $"{Name}_OilSlickDebris",
            GlobalPosition = new Vector3(GlobalPosition.X, 0.14f, GlobalPosition.Z),
        };
        world.AddChild(site);

        // Dark iridescent floating oil slick disc
        var oilMat = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.03f, 0.05f, 0.06f, 0.68f),
            Roughness = 0.08f,
            Metallic = 0.45f,
        };
        var slick = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 26f, BottomRadius = 26f, Height = 0.06f, RadialSegments = 24 },
            MaterialOverride = oilMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        site.AddChild(slick);

        // Floating debris fragments (anechoic tiles, timber, buoys) bobbing in the oil slick
        var debMat = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.15f, 0.16f), Roughness = 0.75f };
        for (int i = 0; i < 14; i++)
        {
            float a = _subRng.Randf() * Mathf.Tau;
            float r = _subRng.RandfRange(2f, 22f);
            var piece = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(_subRng.RandfRange(0.8f, 3.2f), 0.18f, _subRng.RandfRange(0.5f, 1.8f)) },
                MaterialOverride = debMat,
                Position = new Vector3(Mathf.Cos(a) * r, 0.08f, Mathf.Sin(a) * r),
                Rotation = new Vector3(0f, _subRng.Randf() * Mathf.Tau, 0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            site.AddChild(piece);
        }
    }

    protected override void UpdateBuoyancy(float dt)
    {
        if (CurrentDepthMeters <= 2.5f)
        {
            // Surfaced: ride ocean waves normally
            base.UpdateBuoyancy(dt);
            _visual.Position += new Vector3(0f, -CurrentDepthMeters, 0f);
            _visual.Rotation += new Vector3(Mathf.DegToRad(DivePitchDeg), 0f, 0f);
        }
        else
        {
            // Submerged: calm deep water (wave motion decays exponentially with depth)
            float waveAtten = Mathf.Exp(-CurrentDepthMeters * 0.08f);
            _visual.Position = new Vector3(0f, -CurrentDepthMeters - DamageSettle, 0f);
            _visual.Rotation = new Vector3(
                Mathf.DegToRad(DivePitchDeg + DamageTrimDeg),
                0f,
                Mathf.Sin(Time * 0.45f) * 0.012f * waveAtten);
        }
    }
}
