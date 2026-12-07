using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Aircraft.Airbase;

namespace NavalWargame.Crew;

/// <summary>
/// Ground crew and aircraft marshaling signalmen for a physical land airfield (<see cref="AirfieldGeometry"/>).
/// Uses the same <see cref="CrewFigure"/> figures as <see cref="ShipCrew"/>:
///   - Idle crew mill naturally around hangars, aprons, GSE, and ATC areas (never wandering onto the runway).
///   - Clears the runway and taxiway safety corridor whenever an aircraft is lining up, taking off, or landing.
///   - Assigns nearby crew as marshaling signalmen beside moving/taxiing aircraft (waving arms, facing the jet).
///   - Enforces a strict collision-avoidance buffer around every aircraft so no person is ever run over.
/// </summary>
public partial class AirfieldCrew : Node3D
{
    public AirbaseController Airbase;
    public AirfieldGeometry Geometry;
    public CrewSettings Settings;
    public int CrewCount = 10;

    public readonly List<CrewFigure> Figures = new();
    private readonly Dictionary<CrewFigure, float> _idleWait = new();
    private readonly Dictionary<CrewFigure, Aircraft.Aircraft> _signalAssignments = new();
    private readonly RandomNumberGenerator _rng = new();
    private int _faceSeed;

    public override void _Ready()
    {
        Settings ??= CrewSettings.Load();
        _rng.Randomize();
        _faceSeed = _rng.RandiRange(0, 7);
        if (Geometry != null)
            SpawnInitialCrew();
    }

    public void SpawnInitialCrew()
    {
        if (Geometry == null || Figures.Count > 0) return;
        if (DisplayServer.GetName() == "headless" && !AllowHeadlessSpawn)
            return;

        int n = Mathf.Clamp(CrewCount, 4, 18);
        var pts = Geometry.CrewWanderPoints;
        for (int i = 0; i < n; i++)
        {
            Vector3 p = pts.Count > 0
                ? pts[i % pts.Count] + new Vector3(_rng.RandfRange(-6f, 6f), 0f, _rng.RandfRange(-6f, 6f))
                : Geometry.ApronCenter + Geometry.RunwayForward * ((i - n * 0.5f) * 14f) + Geometry.ApronSideDir * 12f;
            p = ClampSafeOffRunway(p);
            p.Y = Geometry.DeckElevationY;

            var f = new CrewFigure
            {
                Settings = Settings,
                FaceIndex = (_faceSeed + i * 3) % 8,
                Name = $"AirfieldCrew_{i + 1}",
            };
            AddChild(f);
            f.GlobalPosition = p;
            f.Rotation = new Vector3(0f, _rng.RandfRange(0f, Mathf.Tau), 0f);
            Figures.Add(f);
            _idleWait[f] = _rng.RandfRange(1.5f, 6.0f);
        }
    }

    /// <summary>Allows headless unit tests to spawn and verify crew movement/collision avoidance.</summary>
    public bool AllowHeadlessSpawn { get; set; }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (dt <= 0f || Geometry == null || Figures.Count == 0) return;

        // Collect all aircraft currently operating on or near this airfield
        var activeAircraft = new List<Aircraft.Aircraft>();
        var signalTargets = new List<Aircraft.Aircraft>();
        bool runwayActive = false;

        foreach (var ac in Aircraft.Aircraft.All)
        {
            if (ac == null || !IsInstanceValid(ac) || ac.AirfieldOps == null) continue;
            if (ac.AirfieldOps.Geometry != Geometry) continue;
            if (ac.AirfieldOps.IsOnGround || ac.AirfieldOps.NeedsRunwayClear)
                activeAircraft.Add(ac);
            if (ac.AirfieldOps.NeedsRunwayClear)
                runwayActive = true;
            if (ac.AirfieldOps.NeedsSignalman)
                signalTargets.Add(ac);
        }

        UpdateSignalmanAssignments(signalTargets);

        foreach (var f in Figures)
        {
            if (f == null || !IsInstanceValid(f) || !f.OnDeck) continue;

            // 1. Strict no-run-over safety check against every ground/low aircraft
            if (EnforceAircraftAvoidance(f, activeAircraft, dt))
                continue;

            // 2. Clear the runway safety zone whenever takeoff/landing is active
            if (runwayActive && Geometry.IsOnRunwayXZ(new Vector2(f.GlobalPosition.X, f.GlobalPosition.Z), 22f))
            {
                f.IsSignaling = false;
                f.WalkSpeedScale = 1.75f;
                Vector3 safe = ClampSafeOffRunway(f.GlobalPosition);
                if (f.Mode != CrewFigure.State.Walk)
                    f.WalkTo(ToLocal(safe));
                continue;
            }

            // 3. Signalman / marshaler behavior beside moving/taxiing aircraft
            if (_signalAssignments.TryGetValue(f, out var targetAc) && targetAc != null && IsInstanceValid(targetAc) && targetAc.AirfieldOps != null)
            {
                StepSignalman(f, targetAc, dt);
                continue;
            }

            // 4. Normal idle milling around hangars, aprons, GSE, and ATC
            f.IsSignaling = false;
            f.WalkSpeedScale = 1.0f;
            if (f.Mode == CrewFigure.State.Idle)
            {
                float wait = _idleWait.TryGetValue(f, out float w) ? w - dt : 2f;
                if (wait <= 0f)
                {
                    Vector3 dest = PickSafeWanderPoint();
                    f.WalkTo(ToLocal(dest));
                    _idleWait[f] = _rng.RandfRange(3.0f, 8.5f);
                }
                else
                {
                    _idleWait[f] = wait;
                }
            }
        }
    }

    private void UpdateSignalmanAssignments(List<Aircraft.Aircraft> signalTargets)
    {
        // Clear finished assignments
        var toRemove = new List<CrewFigure>();
        foreach (var kv in _signalAssignments)
        {
            if (!IsInstanceValid(kv.Key) || kv.Value == null || !IsInstanceValid(kv.Value) || !signalTargets.Contains(kv.Value))
                toRemove.Add(kv.Key);
        }
        foreach (var f in toRemove)
        {
            if (IsInstanceValid(f)) f.IsSignaling = false;
            _signalAssignments.Remove(f);
        }

        // Assign up to 2 nearby free crew as signalmen for each taxiing aircraft
        foreach (var ac in signalTargets)
        {
            int assigned = 0;
            foreach (var kv in _signalAssignments)
                if (kv.Value == ac) assigned++;

            while (assigned < 2)
            {
                CrewFigure best = null;
                float bestDist = float.MaxValue;
                foreach (var f in Figures)
                {
                    if (f == null || !IsInstanceValid(f) || !f.OnDeck) continue;
                    if (_signalAssignments.ContainsKey(f)) continue;
                    float d = f.GlobalPosition.DistanceTo(ac.GlobalPosition);
                    if (d < bestDist && d < 220f)
                    {
                        bestDist = d;
                        best = f;
                    }
                }
                if (best == null) break;
                _signalAssignments[best] = ac;
                assigned++;
            }
        }
    }

    private void StepSignalman(CrewFigure f, Aircraft.Aircraft ac, float dt)
    {
        var ops = ac.AirfieldOps;
        Vector3 fwd = ac.Forward;
        Vector3 right = new(-fwd.Z, 0f, fwd.X);

        // Determine left or right wingtip side deterministically per figure
        float sideSign = (f.FaceIndex % 2 == 0) ? 1f : -1f;
        float lateralSafe = ops.HalfWingspanM + 6.5f;
        float forwardLead = ops.HalfLengthM + 11.5f;

        Vector3 desired = ac.GlobalPosition + fwd * forwardLead + right * (sideSign * lateralSafe);
        desired = ClampSafeOffRunway(desired);
        desired.Y = Geometry.DeckElevationY;

        float dist = (desired - f.GlobalPosition with { Y = Geometry.DeckElevationY }).Length();
        float distToAc = (ac.GlobalPosition with { Y = Geometry.DeckElevationY } - f.GlobalPosition with { Y = Geometry.DeckElevationY }).Length();
        if (dist > 14.0f && distToAc > ops.HalfWingspanM + 26f)
        {
            f.IsSignaling = false;
            f.WalkSpeedScale = 1.65f;
            f.WalkTo(ToLocal(desired));
        }
        else
        {
            // Hold safe marshaling station beside the aircraft corridor, face the aircraft, and signal!
            f.IsSignaling = true;
            f.WalkSpeedScale = 1.0f;
            Vector3 toAc = (ac.GlobalPosition - f.GlobalPosition) with { Y = 0f };
            if (toAc.LengthSquared() > 0.25f)
            {
                Vector3 n = toAc.Normalized();
                float yaw = Mathf.Atan2(-n.X, -n.Z);
                f.Rotation = new Vector3(0f, Mathf.LerpAngle(f.Rotation.Y, yaw, Mathf.Min(1f, dt * 8f)), 0f);
            }
        }
    }

    /// <summary>
    /// Enforces a hard safety corridor around every ground/low aircraft. If a crew figure is within the
    /// aircraft's wingspan + safety margin, sidesteps/pushes them laterally clear so they are never run over.
    /// </summary>
    private bool EnforceAircraftAvoidance(CrewFigure f, List<Aircraft.Aircraft> activeAircraft, float dt)
    {
        Vector3 fPos = f.GlobalPosition;
        foreach (var ac in activeAircraft)
        {
            var ops = ac.AirfieldOps;
            if (ops == null) continue;
            // Only collide-check aircraft near the ground
            if (ac.GlobalPosition.Y > Geometry.DeckElevationY + 14f) continue;

            Vector3 rel = (fPos - ac.GlobalPosition) with { Y = 0f };
            Vector3 fwd = ac.Forward;
            Vector3 right = new(-fwd.Z, 0f, fwd.X);

            float along = rel.Dot(fwd);
            float across = rel.Dot(right);

            float safeHalfWidth = ops.HalfWingspanM + 5.5f;
            float safeBack = -(ops.HalfLengthM + 4.5f);
            float safeFront = ops.HalfLengthM + (ac.Speed > 2f ? 22f : 7f);

            if (along >= safeBack && along <= safeFront && MathF.Abs(across) < safeHalfWidth)
            {
                float pushSign = across >= 0f ? 1f : -1f;
                // Prefer pushing toward apron side if near runway
                Vector3 escapeDir = right * pushSign;
                float neededLateral = safeHalfWidth - MathF.Abs(across) + 2.5f;
                Vector3 safePos = fPos + escapeDir * MathF.Min(neededLateral, 6.5f * dt + 2.0f);
                safePos = ClampSafeOffRunway(safePos);
                safePos.Y = Geometry.DeckElevationY;

                f.IsSignaling = false;
                f.WalkSpeedScale = 1.9f;
                f.GlobalPosition = safePos;
                f.WalkTo(ToLocal(safePos + escapeDir * 3.5f));
                return true;
            }
        }
        return false;
    }

    private Vector3 PickSafeWanderPoint()
    {
        var pts = Geometry.CrewWanderPoints;
        Vector3 basePt = pts.Count > 0
            ? pts[_rng.RandiRange(0, pts.Count - 1)]
            : Geometry.ApronCenter;
        Vector3 candidate = basePt + new Vector3(_rng.RandfRange(-12f, 12f), 0f, _rng.RandfRange(-12f, 12f));
        candidate = ClampSafeOffRunway(candidate);
        candidate.Y = Geometry.DeckElevationY;
        return candidate;
    }

    private Vector3 ClampSafeOffRunway(Vector3 worldPos)
    {
        if (Geometry == null) return worldPos;
        float minApronOffset = Geometry.RunwayWidthM * 0.5f + 22f;
        float acrossApron = Geometry.AcrossTowardApronM(worldPos);
        if (acrossApron < minApronOffset)
        {
            worldPos += Geometry.ApronSideDir * (minApronOffset - acrossApron);
        }
        worldPos.Y = Geometry.DeckElevationY;
        return worldPos;
    }
}
