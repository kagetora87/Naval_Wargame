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

    private Node3D _sailMasts, _pumpJetRotor;
    private MeshInstance3D _surfaceGhost;
    private float _mastExtend01 = 1f;
    private float _mastBaseY;

    public string DepthBandName
    {
        get
        {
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
        base._PhysicsProcess(delta);
        if (Sunk) return;

        float dt = (float)delta;
        var s = SubSettings;
        float err = OrderedDepthMeters - CurrentDepthMeters;
        float maxStep = s.DiveRateMetersPerSec * dt;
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
