using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using F = NavalWargame.Weapons.Fx.Fx;

namespace NavalWargame.Weapons.Nulka;

/// <summary>Flight phase of a launched Mk 234 Nulka hovering rocket decoy.</summary>
public enum NulkaFlightPhase
{
    BoostClimb,
    HoverDrift,
    BurnoutFall,
}

/// <summary>
/// Live Mk 234 Nulka hovering active RF rocket decoy (`assets/weapons/nulka/nulka_round.gltf`).
/// Climbs out of the Mk 53 tube at 73° elevation, unfolds its 4 stabilizer arms (`Arm_1..4`),
/// transitions into a near-vertical 78° nose-up hover &amp; slow drift away from the ship while burning
/// its low-smoke blue-white rocket motor (`Exhaust_Rocket`) and radiating a strong RF repeater beacon,
/// then burns out and splashes into the sea.
/// </summary>
public partial class NulkaDecoy : Node3D, IDecoy
{
    public static readonly List<NulkaDecoy> All = new();

    public NulkaSettings Settings = NulkaSettings.Load();
    public Ship OwnerShip;
    public int Side;
    public Vector3 LaunchAxis = Vector3.Up;
    public Vector3 DriftDir = Vector3.Right;
    public Vector3 InitialShipVelocity;

    public RadarEcho Echo { get; private set; }
    public NulkaFlightPhase Phase { get; private set; } = NulkaFlightPhase.BoostClimb;
    public bool Radiating => Phase == NulkaFlightPhase.HoverDrift && !IsQueuedForDeletion();
    public float EffectiveRcsM2 => Radiating ? (Settings?.EffectiveRcsM2 ?? 4000f) : 0.05f;
    public float AgeSeconds { get; private set; }
    public float HoverElapsed { get; private set; }

    // IDecoy implementation
    public Vector3 DecoyPosition => GlobalPosition;
    public bool DecoyAlive => IsInstanceValid(this) && IsInsideTree() && Phase != NulkaFlightPhase.BurnoutFall;
    public float DecoyRadius => 35f;
    public void Passed(Vector3 from, Vector3 to, float radius) { }

    private Vector3 _vel;
    private float _armOpen01;
    private float _smokeTimer;
    private Node3D _exhaustNode;
    private MeshInstance3D _plumeMesh;
    private OmniLight3D _plumeLight;
    private AudioStreamPlayer3D _hoverSfx;
    private readonly Node3D[] _arms = new Node3D[4];

    public override void _EnterTree()
    {
        if (!All.Contains(this)) All.Add(this);
        EmitterRegistry.Invalidate();
    }

    public override void _ExitTree()
    {
        All.Remove(this);
        EmitterRegistry.Invalidate();
    }

    public override void _Ready()
    {
        var s = Settings ?? NulkaSettings.Load();
        Vector3 axis = LaunchAxis.LengthSquared() > 1e-4f ? LaunchAxis.Normalized() : Vector3.Up;
        _vel = InitialShipVelocity + axis * s.LaunchSpeed;
        DriftDir = (DriftDir with { Y = 0f }).LengthSquared() > 1e-4f ? (DriftDir with { Y = 0f }).Normalized() : Vector3.Right;

        if (DisplayServer.GetName() != "headless")
        {
            BuildVisual(s);
            _hoverSfx = Sfx.Play(this, Sfx.NulkaHover, Vector3.Zero, attach: true, fadeIn: 0.2f);
        }
        var echoSet = new RadarEchoSettings
        {
            DisplayName = "Mk 53 Nulka · Echo",
            ContactName = "Nulka Active Decoy",
            CrossSection = 0.05f,
            BowOnFactor = 1.0f,
            Height = Mathf.Max(s.HoverAltitude, 20f),
            TypicalSpeed = Mathf.Max(InitialShipVelocity.Length(), s.DriftSpeed),
            GrowTime = 0f,
        };
        Echo = RadarEcho.Attach(this, echoSet, null, Side);
        OrientAlongUp(axis);
    }

    private void BuildVisual(NulkaSettings s)
    {
        if (!string.IsNullOrEmpty(s.RoundModelPath) && ResourceLoader.Exists(s.RoundModelPath)
            && GD.Load<PackedScene>(s.RoundModelPath) is PackedScene ps)
        {
            var model = ps.Instantiate<Node3D>();
            AddChild(model);
            _exhaustNode = model.FindChild("Exhaust_Rocket", true, false) as Node3D;
            for (int i = 0; i < 4; i++)
                _arms[i] = model.FindChild($"Arm_{i + 1}", true, false) as Node3D;
        }

        // Low-smoke blue-white rocket motor flame plume at Exhaust_Rocket (Y = 0)
        _plumeMesh = F.Flame(12f, new Color(0.86f, 0.94f, 1.0f), new Color(0.55f, 0.78f, 1.0f), new Color(0.28f, 0.45f, 0.95f), 0f);
        _plumeMesh.Scale = new Vector3(0.24f, 0.24f, 1.6f);
        _plumeMesh.Rotation = new Vector3(-Mathf.Pi * 0.5f, 0f, 0f);
        if (_exhaustNode != null) _exhaustNode.AddChild(_plumeMesh);
        else AddChild(_plumeMesh);

        _plumeLight = new OmniLight3D
        {
            LightColor = new Color(0.70f, 0.86f, 1.0f),
            LightEnergy = 3.2f,
            OmniRange = 28f,
            Position = new Vector3(0f, -0.4f, 0f),
        };
        AddChild(_plumeLight);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (dt <= 0f) return;

        var s = Settings ?? NulkaSettings.Load();
        AgeSeconds += dt;

        // Unfold the 4 top stabilizer arms (Arm_1..4) from 0° stowed to 85° deployed over 0.6 s
        if (_armOpen01 < 1f)
        {
            _armOpen01 = Mathf.Min(_armOpen01 + dt / 0.6f, 1f);
            float rad = Mathf.DegToRad(85f * _armOpen01);
            for (int i = 0; i < 4; i++)
                if (_arms[i] != null) _arms[i].Rotation = new Vector3(rad, _arms[i].Rotation.Y, 0f);
        }

        if (Phase == NulkaFlightPhase.BoostClimb)
        {
            // Climb out along launch vector, curving gently toward HoverAltitude
            Vector3 desiredVel = DriftDir * (s.DriftSpeed * 1.4f) + Vector3.Up * Mathf.Clamp((s.HoverAltitude - GlobalPosition.Y) * 1.2f, 6f, s.LaunchSpeed);
            _vel = _vel.Lerp(desiredVel, Mathf.Clamp(dt * 1.8f, 0f, 1f));
            GlobalPosition += _vel * dt;
            OrientAlongUp((Vector3.Up * 3.5f + DriftDir).Normalized());

            if (GlobalPosition.Y >= s.HoverAltitude - 2f || AgeSeconds >= 3.2f)
            {
                Phase = NulkaFlightPhase.HoverDrift;
                HoverElapsed = 0f;
                if (Echo?.Settings != null) Echo.Settings.CrossSection = Mathf.Max(s.EffectiveRcsM2, 100f);
                EmitterRegistry.Invalidate();
            }
            EmitPlumeSmoke(dt, intense: true);
            return;
        }

        if (Phase == NulkaFlightPhase.HoverDrift)
        {
            HoverElapsed += dt;
            // Controlled near-vertical hover (~78° nose-up) translating laterally/slowly near ship Doppler velocity
            float altTarget = Mathf.Max(s.HoverAltitude - HoverElapsed * 0.45f, 18f);
            float vy = (altTarget - GlobalPosition.Y) * 1.6f + Mathf.Sin(HoverElapsed * 3.1f) * 0.45f;
            Vector3 shipDoppler = (InitialShipVelocity with { Y = 0f }) * 0.65f;
            Vector3 targetVel = shipDoppler + DriftDir * s.DriftSpeed + Vector3.Up * vy;
            _vel = _vel.Lerp(targetVel, Mathf.Clamp(dt * 3.0f, 0f, 1f));
            GlobalPosition += _vel * dt;

            // Near-vertical ~78° pitch tilted slightly into drift direction
            Vector3 hoverUp = (Vector3.Up * 4.7f + DriftDir).Normalized();
            OrientAlongUp(hoverUp);
            if (_plumeMesh != null)
                _plumeMesh.Scale = new Vector3(0.20f, 0.20f, 1.35f + Mathf.Sin(HoverElapsed * 28f) * 0.18f);
            EmitPlumeSmoke(dt, intense: false);

            if (HoverElapsed >= s.HoverDuration)
            {
                Phase = NulkaFlightPhase.BurnoutFall;
                if (Echo?.Settings != null) Echo.Settings.CrossSection = 0.05f;
                if (_plumeMesh != null) _plumeMesh.Visible = false;
                if (_plumeLight != null) _plumeLight.Visible = false;
                if (_hoverSfx != null && IsInstanceValid(_hoverSfx)) _hoverSfx.Stop();
                EmitterRegistry.Invalidate();
            }
            return;
        }

        // BurnoutFall: ballistic plunge into the sea with splashdown
        _vel.Y -= 9.81f * dt;
        GlobalPosition += _vel * dt;
        RotateObjectLocal(Vector3.Right, dt * 1.4f);

        if (GlobalPosition.Y <= 0f)
        {
            if (DisplayServer.GetName() != "headless" && GetParent() is Node w)
            {
                F.Burst(w, new F.Spec
                {
                    Amount = 16, LifeMin = 0.5f, LifeMax = 1.3f, EmitBox = new Vector3(0.5f, 0.1f, 0.5f),
                    Direction = Vector3.Up, Spread = 36f, SpeedMin = 4f, SpeedMax = 11f,
                    Tau = 0.4f, SizeStart = 0.7f, SizeEnd = 2.8f, Opacity = 0.85f,
                    ColorStart = new Color(0.92f, 0.96f, 1.0f), ColorEnd = new Color(0.75f, 0.85f, 0.92f),
                }, GlobalPosition with { Y = 0.3f });
            }
            QueueFree();
        }
    }

    private void OrientAlongUp(Vector3 upDir)
    {
        Vector3 u = upDir.Normalized();
        Vector3 fwdRef = Mathf.Abs(u.Dot(Vector3.Forward)) > 0.95f ? Vector3.Right : Vector3.Forward;
        Vector3 right = fwdRef.Cross(u).Normalized();
        Vector3 fwd = u.Cross(right).Normalized();
        GlobalBasis = new Basis(right, u, fwd);
    }

    private void EmitPlumeSmoke(float dt, bool intense)
    {
        if (DisplayServer.GetName() == "headless" || GetParent() is not Node w) return;
        _smokeTimer -= dt;
        if (_smokeTimer > 0f) return;
        _smokeTimer = intense ? 0.06f : 0.14f;
        F.Burst(w, new F.Spec
        {
            Amount = 2, LifeMin = 1.2f, LifeMax = 2.2f, EmitBox = new Vector3(0.12f, 0.1f, 0.12f),
            Direction = Vector3.Down, Spread = 18f, SpeedMin = 2f, SpeedMax = 5f,
            Tau = 0.4f, SizeStart = 0.45f, SizeEnd = 2.2f, Opacity = 0.28f,
            ColorStart = new Color(0.84f, 0.88f, 0.94f), ColorEnd = new Color(0.78f, 0.82f, 0.86f),
            VisibleRadius = 1500f,
        }, GlobalPosition - GlobalBasis.Y * 0.6f);
    }
}
