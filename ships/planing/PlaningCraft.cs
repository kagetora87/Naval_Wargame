using Godot;

namespace NavalWargame.Ships.Planing;

/// <summary>
/// A small planing craft (first: the IRGCN jet ski, assets/ships/jetski). Same orders, handling, sensors and damage as
/// any <see cref="Ship"/>; what differs is how it sits on the water and what it leaves behind:
///   attitude  bow-up trim by speed (displacement, hump, planing), trimming about the wetted aft part, lift on the
///             plane, leaning into turns like a motorcycle (bank = atan(v r / g), capped)
///   seaway    the hull is pulled to the water surface by a stiff spring while wet and falls freely when the surface
///             drops away faster than it can follow, so it skips off crests at speed; a hard re-entry is an event the
///             spray answers with a bow burst
///   wake      drawn by <see cref="WakeSystem"/> into its fine layer (needle V wake, white slick, jet hump), not the
///             ship-sized wake
///   spray     <see cref="PlaningSpray"/> (chine sheets, jet tail, turn fan, bow burst), not ShipSpray
/// Every Steer_* node in the model (jet nozzle, outboard swivels) turns with the turn rate. A rider (crew figure) stands
/// at Rider_Stand.
/// </summary>
public partial class PlaningCraft : Ship
{
    /// <summary>Settings file for attitude, wake and spray.</summary>
    [Export] public string PlaningPath = "res://ships/planing/jetski_planing.tres";
    /// <summary>Put a crew figure on as the rider.</summary>
    [Export] public bool Rider = true;

    public PlaningSettings P => PlaningSettings.Load(PlaningPath);
    /// <summary>Bow-up trim now (deg).</summary>
    public float TrimDeg { get; private set; }
    /// <summary>Roll now (deg, the hull's Z rotation; negative = leaning to starboard, into a starboard turn).</summary>
    public float BankDeg { get; private set; }
    /// <summary>Hull clear of the water (skipping).</summary>
    public bool Airborne { get; private set; }
    /// <summary>Seconds airborne in the current or last skip.</summary>
    public float AirTime { get; private set; }
    /// <summary>Number of hard re-entries so far (each fires a bow burst).</summary>
    public int Reentries { get; private set; }
    /// <summary>Rate of turn (deg/s, positive = to starboard).</summary>
    public float TurnRate { get; private set; }
    /// <summary>Hull height above its rest waterline (m), for effects.</summary>
    public float HullY => _y;
    public PlaningSpray PSpray { get; private set; }
    /// <summary>The hull model's transform relative to the craft (heave, trim, roll), for effects that ride on it.</summary>
    public Transform3D VisualTransform => _visual.Transform;
    public Crew.CrewFigure RiderFigure { get; private set; }

    // keep clear of ships by a few of their lengths, and of other small craft by a few boat lengths, not a fleet radius
    protected override float AvoidanceRadiusFor(Orders.FormationRules fr, Ship other) =>
        other is PlaningCraft ? Length * 3f : Mathf.Min(fr.AvoidanceRadius, Mathf.Max(other.Length * 1.5f, 40f));
    protected override float TrailSpacing => Mathf.Clamp(Length * 0.9f, 1.5f, 4f);   // 3 m: half the strip vertices of 1.5 m, curves still smooth
    protected override float TrailLifetime => P.SlickLifetime + 2f;
    protected override bool UsesShipSpray => false;

    private bool _started;
    private Vector3 _lastPos = new(float.NaN, 0f, float.NaN);
    private float _y, _vy, _pitchWave, _prevHeading = float.NaN;
    private readonly System.Collections.Generic.Queue<(float t, float v)> _waterHist = new();
    private readonly System.Collections.Generic.List<Node3D> _steer = new();

    public override void _Ready()
    {
        base._Ready();
        PSpray = new PlaningSpray { Craft = this, Name = "PlaningSpray" };
        AddChild(PSpray);
        if (Rig?.Model != null)
            foreach (Node n in Rig.Model.FindChildren("Steer_*", "Node3D", true, false))
                _steer.Add((Node3D)n);
        if (Rider && Rig?.Model?.FindChild("Rider_Stand", true, false) is Node3D stand)
        {
            RiderFigure = new Crew.CrewFigure { Ship = this, Ocean = Ocean, FaceIndex = (int)(GetInstanceId() % 8), Name = "Rider", Riding = true };
            stand.AddChild(RiderFigure);
            RiderFigure.Position = new Vector3(0f, 0f, -0.35f);   // feet forward in the footwells, hands reach the bars
        }
    }

    public override void _Process(double delta)
    {
        long perf0 = PlaningPerf.Now;
        base._Process(delta);
        PlaningPerf.Craft += PlaningPerf.Ms(perf0);
        float dt = (float)delta;
        float hdg = CurrentHeadingDeg;
        if (!float.IsNaN(_prevHeading) && dt > 1e-5f)
        {
            float r = Handling != null ? Handling.TurnRateDeg : Mathf.Wrap(hdg - _prevHeading, -180f, 180f) / dt;
            TurnRate = Mathf.Lerp(TurnRate, r, 1f - Mathf.Exp(-dt / 0.08f));
        }
        _prevHeading = hdg;
        if (_steer.Count > 0)
        {
            // nozzle / outboards swing with the turn; they push aft, so a starboard turn swings them to push the stern
            // to port (positive turn about up for both)
            PlaningSettings ps = P;
            float share = Mathf.Clamp(TurnRate / Mathf.Max(ps.SteerFullTurnRate, 1f), -1f, 1f);
            foreach (Node3D n in _steer) n.Rotation = new Vector3(0f, Mathf.DegToRad(ps.SteerMaxDeg) * share, 0f);
        }
        if (RiderFigure != null) RiderFigure.RideLean = BankDeg;
    }

    private static float SlopeOf(System.Collections.Generic.Queue<(float t, float v)> q)
    {
        int n = q.Count;
        if (n < 3) return 0f;
        float mt = 0f, mv = 0f;
        foreach (var e in q) { mt += e.t; mv += e.v; }
        mt /= n; mv /= n;
        float num = 0f, den = 0f;
        foreach (var e in q) { num += (e.t - mt) * (e.v - mv); den += (e.t - mt) * (e.t - mt); }
        return den > 1e-6f ? num / den : 0f;
    }

    protected override void UpdateBuoyancy(float dt)
    {
        PlaningSettings s = P;
        dt = Mathf.Min(dt, 0.05f);
        // lean into turns: tan(bank) = v * yaw rate / g
        float bankTarget = -Mathf.RadToDeg(Mathf.Atan(Speed * Mathf.DegToRad(TurnRate) / 9.81f));
        bankTarget = Mathf.Clamp(bankTarget, -s.MaxBankDeg, s.MaxBankDeg);
        BankDeg = Mathf.Lerp(BankDeg, bankTarget, 1f - Mathf.Exp(-dt / Mathf.Max(s.BankTime, 0.02f)));
        float trim = s.TrimDeg(Speed);
        float lift = s.PlaningRise * s.PlaningShare(Speed) - s.HumpSquat * s.HumpShare(Speed);

        float water = 0f, slope = 0f;
        if (Ocean != null)
        {
            Vector3 f = Forward;
            var p = new Vector2(GlobalPosition.X, GlobalPosition.Z);
            var f2 = new Vector2(f.X, f.Z);
            // planing: the hull rides on its aft third, so the water under the aft body sets its height
            float aft = Ocean.SurfaceHeightAt(p - f2 * Length * 0.3f);
            float mid = Ocean.SurfaceHeightAt(p);
            float bow = Ocean.SurfaceHeightAt(p + f2 * Length * 0.4f);
            float share = s.PlaningShare(Speed);
            water = Mathf.Lerp((aft + mid + bow) / 3f, aft * 0.7f + mid * 0.3f, share);
            slope = Mathf.Atan2(bow - aft, Length * 0.7f);
        }
        float target = water + lift;
        if (Ocean == null)
        {
            _y = target; _vy = 0f; Airborne = false;
        }
        else
        {
            // The water only pushes up: support = g - K gap - D vy, never below zero. When the surface drops away
            // faster than the hull can follow (crest passing at speed) the support goes to zero and the hull flies.
            // Moved in one jump (ShipReview.Isolate, editor placement): the water history belongs to the old spot, and
            // the step in it read as a surface rising at the 6 m/s cap, which launched a stopped boat ~2.6 m (tb2).
            Vector3 at = GlobalPosition;
            if (!float.IsNaN(_lastPos.X) && new Vector2(at.X - _lastPos.X, at.Z - _lastPos.Z).Length() > 5f + Mathf.Abs(Speed) * dt * 3f)
            {
                _started = false;
                _waterHist.Clear();
            }
            _lastPos = at;
            if (!_started) { _y = target; _vy = 0f; _started = true; }
            bool wasAir = Airborne;
            float gap = _y - target;
            // Damping acts on the speed relative to the water surface, not to the world: a craft riding up a swell is
            // not braked by it. The surface rate is a least-squares slope over 0.25 s (the ocean readback updates in
            // steps, so a frame-to-frame difference spikes).
            _waterHist.Enqueue((Time, target));
            while (_waterHist.Count > 2 && Time - _waterHist.Peek().t > 0.25f) _waterHist.Dequeue();
            float wVel = SlopeOf(_waterHist);
            float support = Mathf.Clamp(9.81f - s.WaterStiffness * gap - s.WaterDamping * (_vy - wVel), gap < 0.3f ? -s.CrestHold : 0f, 9.81f * 4f);
            _vy += (support - 9.81f) * dt;
            // The water can only throw the hull up about as fast as its own surface rises (a ramp at speed), never
            // faster: the surface rate is sampled at moving points and spikes in hard turns, which launched it ~15 m.
            // The margin is a speed effect (a planing hull thrown off a wave face); a slow or stopped craft only rises
            // with the water, or every swell crest tossed a stopped boat ~0.8 m clear in a big sea (test boat tb3/tb4).
            float wUp = Mathf.Clamp(wVel, -6f, 6f) + s.LaunchMargin * Mathf.Clamp(Speed / (s.PlaningKn * PlaningSettings.Knot), 0f, 1f);
            if (support > 9.81f && _vy > wUp) _vy = Mathf.Max(wUp, 0f);
            _y += _vy * dt;
            Airborne = gap > 0.3f || (gap > s.AirborneGap && support <= -s.CrestHold + 0.01f);
            if (Airborne) AirTime = wasAir ? AirTime + dt : dt;
            if (wasAir && !Airborne && _vy < -s.ReentrySpeed && Speed > 7f)
            {
                Reentries++;
                PSpray?.Reentry(Mathf.Clamp(-_vy / 3f, 0.3f, 1f));
            }
        }
        // pitch follows the wave slope in the water; in the air the nose drops slowly (stern-first landing)
        if (!Airborne)
            _pitchWave = Mathf.Lerp(_pitchWave, slope * s.WaveSlopeFollow, 1f - Mathf.Exp(-dt / 0.12f));
        else
            _pitchWave = Mathf.MoveToward(_pitchWave, Mathf.DegToRad(4f), dt * Mathf.DegToRad(6f));
        float pitch = Mathf.DegToRad(trim) + _pitchWave + Mathf.DegToRad(DamageTrimDeg);
        TrimDeg = Mathf.RadToDeg(pitch);
        float roll = Mathf.DegToRad(BankDeg);
        // Speed trim pivots about the wetted aft part (TrimPivot forward of the transom). The wave-slope and air pitch
        // turn about the middle, where the water height is taken: pivoting them aft too lifted a stopped boat ~1 m
        // clear on a wave's back and buried it ~1.3 m on the face (test boat tb5, 8 m hull in a +-3.5 m sea).
        float zPivot = Length * 0.5f - s.TrimPivot;
        float speedTrim = Mathf.DegToRad(trim + DamageTrimDeg);
        _visual.Position = new Vector3(0f, _y - DamageSettle + zPivot * Mathf.Sin(speedTrim), 0f);
        _visual.Rotation = new Vector3(pitch, 0f, roll);
    }
}
