using System;
using System.Collections.Generic;
using Godot;

namespace NavalWargame.Aircraft.Airbase;

/// <summary>Physical ground, takeoff, climb, and realistic returning/landing pattern phases for land-airfield aircraft.</summary>
public enum AirfieldFlightPhase
{
    Airborne,
    StowedInHangar,
    ParkedOnTarmac,
    OpeningHangarDoor,
    TaxiToReady,
    ReadyHoldShort,
    LineUp,
    SpoolUp,
    TakeoffRoll,
    RotationAndLiftoff,
    InitialClimb,
    ApproachInitial,
    OverheadBreak,
    PatternDownwind,
    PatternBaseToFinal,
    FinalApproach,
    FlareAndTouchdown,
    LandingRollout,
    TaxiToParking,
}

/// <summary>
/// Per-aircraft physical airfield operations controller driving realistic ground stowage (hangar vs. outdoor tarmac),
/// taxi to hold-short, runway lineup, engine spool-up, takeoff roll, rotation/liftoff, gradual climb to normal
/// operating altitude, and realistic returning patterns (military overhead break for fighters/strike; wide standard
/// pattern &amp; stabilized final for heavy bombers like H-6/P-8), followed by touchdown, rollout, and taxi-in.
/// </summary>
public sealed class AirfieldFlightOps
{
    public readonly Aircraft Aircraft;
    public readonly AirbaseController Airbase;
    public readonly SquadronEntry Entry;
    public AirfieldGeometry Geometry => Airbase?.Geometry;
    public AirfieldParkingSlot ParkingSlot { get; private set; }

    public AirfieldFlightPhase Phase { get; private set; } = AirfieldFlightPhase.Airborne;
    public float Spool01 { get; private set; }
    public float GearClearanceM { get; private set; } = 2.3f;
    public float HalfWingspanM { get; private set; } = 8f;
    public float HalfLengthM { get; private set; } = 11f;
    /// <summary>When true, automatically proceeds into LineUp -> SpoolUp -> Takeoff once TaxiToReady reaches HoldShort.</summary>
    public bool AutoLaunchWhenReady { get; set; }

    private readonly List<Vector3> _taxiPath = new();
    private float _phaseTimer;
    private float _verticalVel;
    private float _patternSign = -1f; // Side opposite apron for clear visual pattern
    private float _rolloutSpeedMps;
    private bool _runwayReserved;
    private bool _climbCompletedCallbackFired;
    private bool _passedInitialEntry;
    private bool _gearDeployed = true;

    public bool IsOnGround => Phase is AirfieldFlightPhase.StowedInHangar
        or AirfieldFlightPhase.ParkedOnTarmac
        or AirfieldFlightPhase.OpeningHangarDoor
        or AirfieldFlightPhase.TaxiToReady
        or AirfieldFlightPhase.ReadyHoldShort
        or AirfieldFlightPhase.LineUp
        or AirfieldFlightPhase.SpoolUp
        or AirfieldFlightPhase.TakeoffRoll
        or AirfieldFlightPhase.LandingRollout
        or AirfieldFlightPhase.TaxiToParking;

    public bool IsMovingOnGround => Phase is AirfieldFlightPhase.TaxiToReady
        or AirfieldFlightPhase.LineUp
        or AirfieldFlightPhase.TakeoffRoll
        or AirfieldFlightPhase.LandingRollout
        or AirfieldFlightPhase.TaxiToParking;

    public bool NeedsSignalman => Phase is AirfieldFlightPhase.TaxiToReady
        or AirfieldFlightPhase.TaxiToParking;

    public bool NeedsRunwayClear => Phase is AirfieldFlightPhase.LineUp
        or AirfieldFlightPhase.SpoolUp
        or AirfieldFlightPhase.TakeoffRoll
        or AirfieldFlightPhase.RotationAndLiftoff
        or AirfieldFlightPhase.FinalApproach
        or AirfieldFlightPhase.FlareAndTouchdown
        or AirfieldFlightPhase.LandingRollout;

    public bool IsStowedOrParked => Phase is AirfieldFlightPhase.StowedInHangar or AirfieldFlightPhase.ParkedOnTarmac;
    public bool IsInLandingPattern => Phase is AirfieldFlightPhase.ApproachInitial
        or AirfieldFlightPhase.OverheadBreak
        or AirfieldFlightPhase.PatternDownwind
        or AirfieldFlightPhase.PatternBaseToFinal
        or AirfieldFlightPhase.FinalApproach
        or AirfieldFlightPhase.FlareAndTouchdown;

    public bool IsHeavy => Entry?.IsHeavyAirframe
        ?? (Aircraft?.Loadout?.ParksOnOutdoorTarmac ?? false);

    public string PhaseStatusLabel => Phase switch
    {
        AirfieldFlightPhase.StowedInHangar => "STOWED IN HANGAR",
        AirfieldFlightPhase.ParkedOnTarmac => "PARKED ON TARMAC",
        AirfieldFlightPhase.OpeningHangarDoor => "OPENING HANGAR DOORS",
        AirfieldFlightPhase.TaxiToReady => "TAXIING TO READY DECK",
        AirfieldFlightPhase.ReadyHoldShort => "READY (HOLD SHORT)",
        AirfieldFlightPhase.LineUp => "LINING UP ON RUNWAY",
        AirfieldFlightPhase.SpoolUp => $"SPOOLING UP ({Spool01 * 100f:0}%)",
        AirfieldFlightPhase.TakeoffRoll => "TAKEOFF ROLL",
        AirfieldFlightPhase.RotationAndLiftoff => "ROTATING / LIFTOFF",
        AirfieldFlightPhase.InitialClimb => "CLIMBING TO ALTITUDE",
        AirfieldFlightPhase.ApproachInitial => "INITIAL APPROACH",
        AirfieldFlightPhase.OverheadBreak => "OVERHEAD BREAK",
        AirfieldFlightPhase.PatternDownwind => "DOWNWIND LEG",
        AirfieldFlightPhase.PatternBaseToFinal => "BASE TO FINAL",
        AirfieldFlightPhase.FinalApproach => "FINAL APPROACH",
        AirfieldFlightPhase.FlareAndTouchdown => "FLARE / TOUCHDOWN",
        AirfieldFlightPhase.LandingRollout => "LANDING ROLLOUT",
        AirfieldFlightPhase.TaxiToParking => "TAXIING TO PARKING",
        _ => "",
    };

    public AirfieldFlightOps(Aircraft aircraft, AirbaseController airbase, SquadronEntry entry)
    {
        Aircraft = aircraft;
        Airbase = airbase;
        Entry = entry;
        ResolveAirframeDimensions();
        ParkingSlot = Geometry?.AllocateSlotFor(entry);
    }

    private void ResolveAirframeDimensions()
    {
        string t = Entry?.AircraftType ?? Aircraft?.Loadout?.AircraftType ?? "";
        if (t.Contains("H-6", StringComparison.OrdinalIgnoreCase))
        {
            GearClearanceM = 0.0f; // h6.gltf wheels rest at model Y = 0.0
            HalfWingspanM = 16.7f;
            HalfLengthM = 17.6f;
        }
        else if (t.Contains("P-8", StringComparison.OrdinalIgnoreCase))
        {
            GearClearanceM = 2.76f; // p8.gltf min Y = -2.76
            HalfWingspanM = 18.8f;
            HalfLengthM = 20.0f;
        }
        else if (t.Contains("JH-7", StringComparison.OrdinalIgnoreCase))
        {
            GearClearanceM = 0.0f; // jh7.gltf wheels rest at model Y = 0.0
            HalfWingspanM = 6.4f;
            HalfLengthM = 11.7f;
        }
        else
        {
            // J-11B / J-16 / fighter default (j11.gltf wheel bottom at Y = -2.686)
            GearClearanceM = 2.686f;
            HalfWingspanM = 7.4f;
            HalfLengthM = 11.0f;
        }
    }

    private void SetLandingGearDeployed(bool deployed)
    {
        if (_gearDeployed == deployed && Aircraft?.Model == null) return;
        _gearDeployed = deployed;
        if (Aircraft?.Model == null || !GodotObject.IsInstanceValid(Aircraft.Model)) return;
        foreach (string gearName in new[] { "Gear_Main_L", "Gear_Main_R", "Gear_Nose", "Gear_Main_L_Doors", "Gear_Main_R_Doors", "Gear_Nose_Doors" })
        {
            if (Aircraft.Model.FindChild(gearName, true, false) is Node3D gn)
                gn.Visible = deployed;
        }
    }

    public float GroundY => (Geometry?.DeckElevationY ?? 0f) + GearClearanceM;

    /// <summary>Places the aircraft in its initial parked state (inside hangar for fighters/strike, on tarmac row for H-6/P-8).</summary>
    public void PlaceInInitialParking(bool readyAtHoldShort = false)
    {
        var g = Geometry;
        if (g == null || Aircraft == null) return;
        ParkingSlot ??= g.AllocateSlotFor(Entry);

        if (readyAtHoldShort)
        {
            Phase = AirfieldFlightPhase.ReadyHoldShort;
            Vector3 p = g.HoldShortPos with { Y = GroundY };
            float hdg = Aircraft.HeadingOf(g.DepartureSpurRunwayPos - g.HoldShortPos);
            Aircraft.SetAirfieldKinematics(p, hdg, 0f, 0f, 0f);
            Spool01 = 0.25f;
        }
        else
        {
            bool tarmac = Entry?.ParksOnOutdoorTarmac ?? false;
            Phase = tarmac ? AirfieldFlightPhase.ParkedOnTarmac : AirfieldFlightPhase.StowedInHangar;
            Vector3 p = (ParkingSlot?.ParkedPos ?? g.ApronCenter) with { Y = GroundY };
            float hdg = ParkingSlot?.FacingHeadingDeg ?? Aircraft.HeadingOf(-g.ApronSideDir);
            Aircraft.SetAirfieldKinematics(p, hdg, 0f, 0f, 0f);
            Spool01 = 0f;
        }
        ReleaseRunwayLock();
    }

    /// <summary>Orders the aircraft to roll out of its hangar (or tarmac row) and taxi to the runway hold-short ready deck.</summary>
    public void BeginTaxiToReady()
    {
        var g = Geometry;
        if (g == null) return;
        if (Phase is not (AirfieldFlightPhase.StowedInHangar or AirfieldFlightPhase.ParkedOnTarmac)) return;

        ParkingSlot ??= g.AllocateSlotFor(Entry);
        _taxiPath.Clear();
        if (ParkingSlot != null)
        {
            // For side bays inside a multi-bay hangar, move to the hangar centerline first so wings clear the doorway cleanly
            if (!ParkingSlot.IsOutdoorTarmac && ParkingSlot.HangarCenterPos != Vector3.Zero
                && ParkingSlot.ParkedPos.DistanceTo(ParkingSlot.HangarCenterPos) > 2.5f)
            {
                _taxiPath.Add(ParkingSlot.HangarCenterPos with { Y = GroundY });
            }
            _taxiPath.Add(ParkingSlot.ApronExitPos with { Y = GroundY });
        }
        _taxiPath.Add(g.DepartureSpurApronPos with { Y = GroundY });
        _taxiPath.Add(g.HoldShortPos with { Y = GroundY });
        SetLandingGearDeployed(true);

        if (Phase == AirfieldFlightPhase.StowedInHangar && ParkingSlot != null && ParkingSlot.HasSlidingDoors)
        {
            Phase = AirfieldFlightPhase.OpeningHangarDoor;
            _phaseTimer = 1.4f;
        }
        else
        {
            Phase = AirfieldFlightPhase.TaxiToReady;
        }
        Spool01 = 0.2f;
    }

    /// <summary>Orders a ready aircraft to line up on the runway, spool up, take off, and climb to normal operating altitude.</summary>
    public void BeginTakeoffSequence()
    {
        var g = Geometry;
        if (g == null) return;
        _climbCompletedCallbackFired = false;

        if (Phase is AirfieldFlightPhase.StowedInHangar or AirfieldFlightPhase.ParkedOnTarmac)
        {
            // Taxi to hold-short first, then AirbaseController will trigger LineUp once ready
            BeginTaxiToReady();
            return;
        }

        _taxiPath.Clear();
        Vector3 lineupPt = (g.RunwayStart + g.RunwayForward * 24f) with { Y = GroundY };
        if (Phase == AirfieldFlightPhase.ReadyHoldShort || Phase == AirfieldFlightPhase.TaxiToReady)
        {
            _taxiPath.Add(g.DepartureSpurRunwayPos with { Y = GroundY });
            _taxiPath.Add(lineupPt);
        }
        else
        {
            _taxiPath.Add(lineupPt);
        }
        Phase = AirfieldFlightPhase.LineUp;
        Spool01 = 0.35f;
    }

    /// <summary>Orders an airborne aircraft to enter a realistic returning landing pattern for this airfield's runway.</summary>
    public void BeginRecoveryPattern()
    {
        var g = Geometry;
        if (g == null || Phase != AirfieldFlightPhase.Airborne) return;

        // Pattern side: opposite the apron/hangar flank so aircraft break over clear ground/water
        Vector3 patternDir = -g.ApronSideDir;
        _patternSign = patternDir.Dot(g.RunwayRight) >= 0f ? 1f : -1f;

        if (IsHeavy)
        {
            Phase = AirfieldFlightPhase.PatternDownwind;
        }
        else
        {
            Phase = AirfieldFlightPhase.ApproachInitial;
            _passedInitialEntry = false;
        }
        _phaseTimer = 0f;
    }

    /// <summary>Orders a ready aircraft at hold-short back to its hangar or bomber tarmac row.</summary>
    public void BeginTaxiToParking()
    {
        var g = Geometry;
        if (g == null) return;
        ParkingSlot ??= g.AllocateSlotFor(Entry);
        _taxiPath.Clear();

        float along = g.AlongRunwayM(Aircraft.GlobalPosition);
        bool closerToExit = along > 0f;
        if (g.IsOnRunwayXZ(new Vector2(Aircraft.GlobalPosition.X, Aircraft.GlobalPosition.Z), 10f))
        {
            _taxiPath.Add((closerToExit ? g.ExitSpurRunwayPos : g.DepartureSpurRunwayPos) with { Y = GroundY });
            _taxiPath.Add((closerToExit ? g.ExitSpurApronPos : g.DepartureSpurApronPos) with { Y = GroundY });
        }
        else
        {
            _taxiPath.Add((closerToExit ? g.ExitSpurApronPos : g.DepartureSpurApronPos) with { Y = GroundY });
        }

        if (ParkingSlot != null)
        {
            _taxiPath.Add(ParkingSlot.ApronExitPos with { Y = GroundY });
            _taxiPath.Add(ParkingSlot.ParkedPos with { Y = GroundY });
        }

        ReleaseRunwayLock();
        Phase = AirfieldFlightPhase.TaxiToParking;
        Spool01 = 0.15f;
    }

    public bool Step(float dt)
    {
        if (Phase == AirfieldFlightPhase.Airborne || Geometry == null || Aircraft == null)
            return false;

        // Animate sliding hangar doors when rolling out of or taxiing back into a hangar bay
        if (ParkingSlot != null && ParkingSlot.HasSlidingDoors)
        {
            float distFromBay = (Aircraft.GlobalPosition - ParkingSlot.ParkedPos) with { Y = 0f } is Vector3 dv ? dv.Length() : 999f;
            if (Phase == AirfieldFlightPhase.TaxiToReady && distFromBay > 44f)
                Geometry.ReleaseHangarDoor(ParkingSlot.HangarNode, Aircraft);
            bool wantOpen = Phase == AirfieldFlightPhase.OpeningHangarDoor
                || (Phase == AirfieldFlightPhase.TaxiToReady && distFromBay < 44f)
                || (Phase == AirfieldFlightPhase.TaxiToParking && distFromBay < 52f);
            ParkingSlot.StepHangarDoor(wantOpen ? 1f : 0f, dt);
        }

        switch (Phase)
        {
            case AirfieldFlightPhase.StowedInHangar:
            case AirfieldFlightPhase.ParkedOnTarmac:
                StepParked(dt);
                return true;

            case AirfieldFlightPhase.OpeningHangarDoor:
                StepParked(dt);
                // Wait if another jet in the same hangar is currently rolling out through the center doorway
                if (ParkingSlot != null && !Geometry.TryReserveHangarDoor(ParkingSlot.HangarNode, Aircraft))
                    return true;
                _phaseTimer -= dt;
                if (_phaseTimer <= 0f || (ParkingSlot != null && ParkingSlot.DoorOpen01 >= 0.92f))
                    Phase = AirfieldFlightPhase.TaxiToReady;
                return true;

            case AirfieldFlightPhase.TaxiToReady:
                StepTaxi(dt, taxiSpeedMps: IsHeavy ? 8.5f : 11f, onComplete: () =>
                {
                    Phase = AirfieldFlightPhase.ReadyHoldShort;
                    Airbase?.NotifyPhysicalReadyAtHoldShort(Entry);
                });
                return true;

            case AirfieldFlightPhase.ReadyHoldShort:
                StepReadyHoldShort(dt);
                return true;

            case AirfieldFlightPhase.LineUp:
                StepLineUp(dt);
                return true;

            case AirfieldFlightPhase.SpoolUp:
                StepSpoolUp(dt);
                return true;

            case AirfieldFlightPhase.TakeoffRoll:
                StepTakeoffRoll(dt);
                return true;

            case AirfieldFlightPhase.RotationAndLiftoff:
                StepRotationAndLiftoff(dt);
                return true;

            case AirfieldFlightPhase.InitialClimb:
                StepInitialClimb(dt);
                return true;

            case AirfieldFlightPhase.ApproachInitial:
                StepApproachInitial(dt);
                return true;

            case AirfieldFlightPhase.OverheadBreak:
                StepOverheadBreak(dt);
                return true;

            case AirfieldFlightPhase.PatternDownwind:
                StepPatternDownwind(dt);
                return true;

            case AirfieldFlightPhase.PatternBaseToFinal:
                StepPatternBaseToFinal(dt);
                return true;

            case AirfieldFlightPhase.FinalApproach:
                StepFinalApproach(dt);
                return true;

            case AirfieldFlightPhase.FlareAndTouchdown:
                StepFlareAndTouchdown(dt);
                return true;

            case AirfieldFlightPhase.LandingRollout:
                StepLandingRollout(dt);
                return true;

            case AirfieldFlightPhase.TaxiToParking:
                StepTaxi(dt, taxiSpeedMps: IsHeavy ? 8f : 10f, onComplete: CompleteParking);
                return true;
        }
        return false;
    }

    private void StepParked(float dt)
    {
        Spool01 = Mathf.MoveToward(Spool01, 0f, dt * 0.5f);
        Vector3 pos = (ParkingSlot?.ParkedPos ?? Geometry.ApronCenter) with { Y = GroundY };
        float hdg = ParkingSlot?.FacingHeadingDeg ?? Aircraft.HeadingDeg;
        Aircraft.SetAirfieldKinematics(pos, hdg, 0f, 0f, 0f);
    }

    private void StepReadyHoldShort(float dt)
    {
        Spool01 = Mathf.MoveToward(Spool01, 0.25f, dt * 0.4f);
        float wantHdg = Aircraft.HeadingOf(Geometry.DepartureSpurRunwayPos - Geometry.HoldShortPos);
        float hdg = MoveHeadingToward(Aircraft.HeadingDeg, wantHdg, 45f * dt);
        Aircraft.SetAirfieldKinematics(Geometry.HoldShortPos with { Y = GroundY }, hdg, 0f, 0f, 0f);
    }

    private void StepTaxi(float dt, float taxiSpeedMps, Action onComplete)
    {
        if (_taxiPath.Count == 0)
        {
            onComplete?.Invoke();
            return;
        }

        Vector3 target = _taxiPath[0];
        Vector3 cur = Aircraft.GlobalPosition;
        Vector3 to = (target - cur) with { Y = 0f };
        float dist = to.Length();
        if (dist <= 2.5f)
        {
            _taxiPath.RemoveAt(0);
            if (_taxiPath.Count == 0)
            {
                onComplete?.Invoke();
                return;
            }
            target = _taxiPath[0];
            to = (target - cur) with { Y = 0f };
            dist = to.Length();
        }

        float wantHdg = dist > 0.1f ? Aircraft.HeadingOf(to) : Aircraft.HeadingDeg;
        float turnRate = IsHeavy ? 32f : 48f;
        float hdgErr = Mathf.Abs(WrapDeg(wantHdg - Aircraft.HeadingDeg));
        float newHdg = MoveHeadingToward(Aircraft.HeadingDeg, wantHdg, turnRate * dt);

        // Slow down into sharp taxiway corners for smooth nosewheel tracking
        float cornerFactor = Mathf.Clamp(1f - hdgErr / 95f, 0.28f, 1f);
        float targetSpd = taxiSpeedMps * cornerFactor;
        if (_taxiPath.Count == 1 && dist < 18f)
            targetSpd = Mathf.Min(targetSpd, Mathf.Max(2.5f, dist * 0.45f));

        float spd = Mathf.MoveToward(Aircraft.Speed, targetSpd, 8f * dt);
        Vector3 nextPos = cur + Aircraft.DirFromHeading(newHdg) * (spd * dt);
        nextPos.Y = GroundY;
        float pitch = Mathf.MoveToward(Aircraft.PitchDeg, 0f, 20f * dt);
        float bank = Mathf.MoveToward(Aircraft.BankDeg, 0f, 30f * dt);
        Aircraft.SetAirfieldKinematics(nextPos, newHdg, spd, pitch, bank);
    }

    private void StepLineUp(float dt)
    {
        // Wait at hold-short until the runway is free
        if (!_runwayReserved)
        {
            if (Airbase != null && !Airbase.TryReserveRunway(Aircraft))
            {
                StepReadyHoldShort(dt);
                return;
            }
            _runwayReserved = true;
        }

        if (_taxiPath.Count > 0)
        {
            StepTaxi(dt, taxiSpeedMps: IsHeavy ? 9f : 12f, onComplete: null);
            return;
        }

        // Align smoothly with runway centerline heading
        float rwyHdg = Geometry.RunwayHeadingDeg;
        float hdg = MoveHeadingToward(Aircraft.HeadingDeg, rwyHdg, (IsHeavy ? 32f : 48f) * dt);
        float spd = Mathf.MoveToward(Aircraft.Speed, 0f, 12f * dt);
        Vector3 pos = Aircraft.GlobalPosition + Aircraft.DirFromHeading(hdg) * (spd * dt);
        pos.Y = GroundY;
        Aircraft.SetAirfieldKinematics(pos, hdg, spd, 0f, 0f);

        if (Mathf.Abs(WrapDeg(rwyHdg - hdg)) < 2.0f && spd < 0.8f)
        {
            Phase = AirfieldFlightPhase.SpoolUp;
            _phaseTimer = IsHeavy ? 3.2f : 2.2f;
        }
    }

    private void StepSpoolUp(float dt)
    {
        float dur = IsHeavy ? 3.2f : 2.2f;
        _phaseTimer -= dt;
        Spool01 = Mathf.Clamp(1f - _phaseTimer / dur, 0.35f, 1f);

        // Subtle nose-down brake squat while engines spool against brakes
        float squatPitch = Mathf.Lerp(0f, -0.9f, Spool01);
        Vector3 pos = Aircraft.GlobalPosition with { Y = GroundY };
        Aircraft.SetAirfieldKinematics(pos, Geometry.RunwayHeadingDeg, 0f, squatPitch, 0f);

        if (_phaseTimer <= 0f)
        {
            Phase = AirfieldFlightPhase.TakeoffRoll;
            _verticalVel = 0f;
        }
    }

    private float RotationSpeedMps => IsHeavy ? 64f : 76f;

    private void StepTakeoffRoll(float dt)
    {
        var g = Geometry;
        Spool01 = 1f;

        // Compute acceleration so aircraft always rotates cleanly by ~65% down the runway
        float usableRollM = Mathf.Max(g.RunwayLengthM * 0.62f, 220f);
        float vr = RotationSpeedMps;
        float requiredAccel = (vr * vr) / (2f * usableRollM);
        float baseAccel = IsHeavy ? 6.8f : 11.5f;
        float accel = Mathf.Max(baseAccel, requiredAccel);

        float spd = Aircraft.Speed + accel * dt;
        float hdg = MoveHeadingToward(Aircraft.HeadingDeg, g.RunwayHeadingDeg, 25f * dt);
        Vector3 pos = Aircraft.GlobalPosition + g.RunwayForward * (spd * dt);
        pos.Y = GroundY;
        float pitch = Mathf.MoveToward(Aircraft.PitchDeg, 0f, 8f * dt);
        Aircraft.SetAirfieldKinematics(pos, hdg, spd, pitch, 0f);

        if (spd >= vr * 0.88f)
            Phase = AirfieldFlightPhase.RotationAndLiftoff;
    }

    private void StepRotationAndLiftoff(float dt)
    {
        var g = Geometry;
        float vr = RotationSpeedMps;
        float accel = IsHeavy ? 5.5f : 10.5f;
        float targetPitch = IsHeavy ? 8.5f : 12.5f;

        float spd = Aircraft.Speed + accel * dt;
        float pitch = Mathf.MoveToward(Aircraft.PitchDeg, targetPitch, (IsHeavy ? 6f : 10f) * dt);

        Vector3 pos = Aircraft.GlobalPosition;
        if (spd >= vr)
        {
            float climbSin = Mathf.Sin(Mathf.DegToRad(Mathf.Max(pitch - 2f, 2f)));
            float targetVy = spd * climbSin;
            _verticalVel = Mathf.MoveToward(_verticalVel, targetVy, 14f * dt);
            pos += g.RunwayForward * (spd * dt) + Vector3.Up * (_verticalVel * dt);
            if (pos.Y < GroundY) pos.Y = GroundY;
        }
        else
        {
            pos += g.RunwayForward * (spd * dt);
            pos.Y = GroundY;
        }

        Aircraft.SetAirfieldKinematics(pos, g.RunwayHeadingDeg, spd, pitch, 0f);

        // Once cleanly airborne (25 m AGL), transition to InitialClimb and free the runway!
        if (pos.Y >= GroundY + 25f)
        {
            ReleaseRunwayLock();
            Phase = AirfieldFlightPhase.InitialClimb;
            if (!_climbCompletedCallbackFired)
            {
                _climbCompletedCallbackFired = true;
                Airbase?.NotifyPhysicalAirborne(Entry);
            }
        }
    }

    private void StepInitialClimb(float dt)
    {
        var g = Geometry;
        float targetCruiseSpd = Aircraft.Fuel != null && AirWingRules.Load().EnforceFuelAndDeckOps
            ? Aircraft.Fuel.TransitSpeedMps
            : Aircraft.CruiseSpeed;
        float targetAlt = Aircraft.AltitudeOverrideM ?? Aircraft.CruiseAltitude;
        float agl = Aircraft.GlobalPosition.Y - g.DeckElevationY;

        // Gradually accelerate to normal cruise speed while climbing
        float accelRate = IsHeavy ? 9f : 18f;
        float spd = Mathf.MoveToward(Aircraft.Speed, targetCruiseSpd, accelRate * dt);

        // Hold runway heading until 200 m AGL, then smoothly turn toward mission/patrol heading
        if (agl > 35f && _gearDeployed)
            SetLandingGearDeployed(false);
        float desiredHdg = agl < 200f ? g.RunwayHeadingDeg : Aircraft.ComputeMissionDesiredHeading(dt);
        float err = WrapDeg(desiredHdg - Aircraft.HeadingDeg);
        float maxTurn = Mathf.Min(Aircraft.Settings.TurnRate, IsHeavy ? 12f : 20f) * dt;
        float hdg = Mathf.PosMod(Aircraft.HeadingDeg + Mathf.Clamp(err, -maxTurn, maxTurn), 360f);
        float maxBank = agl < 200f ? 0f : (IsHeavy ? 20f : 32f);
        float targetBank = Mathf.Clamp(err * 0.9f, -maxBank, maxBank);
        float bank = Mathf.MoveToward(Aircraft.BankDeg, targetBank, 35f * dt);

        // Smooth climb angle tapering smoothly into level cruise as we approach target altitude
        float altRem = Mathf.Max(0f, targetAlt - Aircraft.GlobalPosition.Y);
        float maxClimbPitch = IsHeavy ? 8.5f : 14.5f;
        float desiredPitch = Mathf.Clamp(altRem / 25f, 0f, maxClimbPitch);
        float pitch = Mathf.MoveToward(Aircraft.PitchDeg, desiredPitch, 8f * dt);

        float climbRate = Mathf.Max(spd * Mathf.Sin(Mathf.DegToRad(pitch)), Mathf.Min(altRem, 12f));
        Vector3 pos = Aircraft.GlobalPosition + Aircraft.DirFromHeading(hdg) * (spd * dt);
        pos.Y = Mathf.Min(targetAlt, pos.Y + climbRate * dt);

        Aircraft.SetAirfieldKinematics(pos, hdg, spd, pitch, bank);

        if (pos.Y >= targetAlt - 18f && spd >= targetCruiseSpd * 0.92f)
        {
            Phase = AirfieldFlightPhase.Airborne;
            Aircraft.SetAirfieldKinematics(pos, hdg, spd, 0f, bank);
        }
    }

    // -------------------------------------------------------------------------
    // Realistic Returning & Landing Pattern
    // -------------------------------------------------------------------------

    private float ApproachSpeedMps => IsHeavy ? 62f : 72f;
    private Vector3 PatternLateralDir => Geometry.RunwayRight * _patternSign;

    private void StepApproachInitial(float dt)
    {
        var g = Geometry;
        float patternAlt = g.DeckElevationY + 320f;
        Vector3 initialEntry = g.RunwayStart - g.RunwayForward * 1350f;
        Vector3 breakPt = g.RunwayCenter + g.RunwayForward * (g.RunwayLengthM * 0.25f);

        Vector3 flatPos = Aircraft.GlobalPosition with { Y = 0f };
        float distToInitial = flatPos.DistanceTo(initialEntry with { Y = 0f });
        float distToBreak = flatPos.DistanceTo(breakPt with { Y = 0f });
        float hdgErr = MathF.Abs(WrapDeg(g.RunwayHeadingDeg - Aircraft.HeadingDeg));

        if (!_passedInitialEntry)
        {
            // Fly to Initial Entry point behind the arrival threshold first so we enter Initial aligned with runway heading
            float transitSpd = distToInitial > 1200f ? Mathf.Max(ApproachSpeedMps * 1.8f, Aircraft.CruiseSpeed * 0.85f) : ApproachSpeedMps * 1.35f;
            FlyPatternSteer(dt, initialEntry, patternAlt, transitSpd, maxBankDeg: 35f, turnRateDeg: 24f);
            if (distToInitial < 340f || (g.AlongRunwayM(Aircraft.GlobalPosition) < -g.RunwayLengthM * 0.5f - 200f && hdgErr < 35f))
                _passedInitialEntry = true;
            return;
        }

        // Fly down the runway centerline overhead to the Break Point
        FlyPatternSteer(dt, breakPt, patternAlt, ApproachSpeedMps * 1.35f, maxBankDeg: 30f, turnRateDeg: 22f);

        if (distToBreak < 280f && hdgErr < 50f)
        {
            Phase = AirfieldFlightPhase.OverheadBreak;
            _phaseTimer = 0f;
        }
    }

    private void StepOverheadBreak(float dt)
    {
        var g = Geometry;
        float downwindAlt = g.DeckElevationY + 260f;
        float downwindHdg = Mathf.PosMod(g.RunwayHeadingDeg + 180f, 360f);

        // Steeply banked 180° military overhead break turn bleeding off speed onto downwind!
        float err = WrapDeg(downwindHdg - Aircraft.HeadingDeg);
        // Force turn direction toward PatternLateralDir
        float turnSign = _patternSign;
        float step = turnSign * 30f * dt;
        float hdg = Mathf.PosMod(Aircraft.HeadingDeg + step, 360f);
        float targetBank = turnSign * 52f;
        float bank = Mathf.MoveToward(Aircraft.BankDeg, targetBank, 55f * dt);
        float spd = Mathf.MoveToward(Aircraft.Speed, ApproachSpeedMps * 1.05f, 22f * dt);

        Vector3 pos = Aircraft.GlobalPosition + Aircraft.DirFromHeading(hdg) * (spd * dt);
        pos.Y = Mathf.MoveToward(pos.Y, downwindAlt, 24f * dt);
        float pitch = Mathf.MoveToward(Aircraft.PitchDeg, -2f, 10f * dt);
        Aircraft.SetAirfieldKinematics(pos, hdg, spd, pitch, bank);

        _phaseTimer += dt;
        if (_phaseTimer > 2.5f && Mathf.Abs(WrapDeg(downwindHdg - hdg)) < 16f)
            Phase = AirfieldFlightPhase.PatternDownwind;
    }

    private void StepPatternDownwind(float dt)
    {
        if (!_gearDeployed) SetLandingGearDeployed(true);
        var g = Geometry;
        float lateralOffset = IsHeavy ? 1050f : 720f;
        float downwindAlt = g.DeckElevationY + (IsHeavy ? 340f : 250f);
        float baseTurnAlong = -(g.RunwayLengthM * 0.5f + (IsHeavy ? 1850f : 1250f));

        Vector3 downwindTarget = g.RunwayCenter + g.RunwayForward * baseTurnAlong + PatternLateralDir * lateralOffset;
        FlyPatternSteer(dt, downwindTarget, downwindAlt, ApproachSpeedMps * 1.05f, maxBankDeg: IsHeavy ? 22f : 32f, turnRateDeg: IsHeavy ? 14f : 22f);

        Vector3 flatPos = Aircraft.GlobalPosition with { Y = 0f };
        if (flatPos.DistanceTo(downwindTarget with { Y = 0f }) < 320f)
        {
            // Only turn onto base/final if runway is free (or we can reserve it now)
            if (_runwayReserved || Airbase == null || Airbase.TryReserveRunway(Aircraft))
            {
                _runwayReserved = true;
                Phase = AirfieldFlightPhase.PatternBaseToFinal;
            }
            else
            {
                // Extend downwind slightly while waiting for runway traffic to clear
                Vector3 holdPt = downwindTarget - g.RunwayForward * 500f;
                FlyPatternSteer(dt, holdPt, downwindAlt, ApproachSpeedMps, maxBankDeg: 22f, turnRateDeg: 15f);
            }
        }
    }

    private void StepPatternBaseToFinal(float dt)
    {
        var g = Geometry;
        float finalEntryDist = IsHeavy ? 2050f : 1380f;
        float finalEntryAlt = g.DeckElevationY + (IsHeavy ? 145f : 110f);
        Vector3 finalFix = g.RunwayStart - g.RunwayForward * finalEntryDist;

        FlyPatternSteer(dt, finalFix, finalEntryAlt, ApproachSpeedMps, maxBankDeg: IsHeavy ? 22f : 34f, turnRateDeg: IsHeavy ? 15f : 24f);

        Vector3 flatPos = Aircraft.GlobalPosition with { Y = 0f };
        float dist = flatPos.DistanceTo(finalFix with { Y = 0f });
        float hdgErr = Mathf.Abs(WrapDeg(g.RunwayHeadingDeg - Aircraft.HeadingDeg));
        if (dist < 280f || (dist < 600f && hdgErr < 18f))
            Phase = AirfieldFlightPhase.FinalApproach;
    }

    private void StepFinalApproach(float dt)
    {
        var g = Geometry;
        Vector3 touchdownPt = g.RunwayStart + g.RunwayForward * 65f;
        Vector3 toTd = (touchdownPt - Aircraft.GlobalPosition) with { Y = 0f };
        float distToTd = toTd.Length();

        // Track extended runway centerline tightly
        float crossErr = (Aircraft.GlobalPosition - g.RunwayCenter).Dot(g.RunwayRight);
        Vector3 interceptPt = touchdownPt - g.RunwayForward * Mathf.Min(distToTd * 0.45f, 300f);
        Vector3 steerDir = (interceptPt - Aircraft.GlobalPosition) with { Y = 0f };
        float desiredHdg = steerDir.LengthSquared() > 25f ? Aircraft.HeadingOf(steerDir) : g.RunwayHeadingDeg;
        if (MathF.Abs(crossErr) < 12f) desiredHdg = g.RunwayHeadingDeg;

        float err = WrapDeg(desiredHdg - Aircraft.HeadingDeg);
        float hdg = Mathf.PosMod(Aircraft.HeadingDeg + Mathf.Clamp(err, -20f * dt, 20f * dt), 360f);
        float bank = Mathf.MoveToward(Aircraft.BankDeg, Mathf.Clamp(err * 0.8f, -15f, 15f), 30f * dt);

        float spd = Mathf.MoveToward(Aircraft.Speed, ApproachSpeedMps * 0.92f, 14f * dt);
        // Realistic ~3.5° glideslope down to GroundY
        float glideSlopeTan = Mathf.Tan(Mathf.DegToRad(3.6f));
        float targetY = GroundY + Mathf.Max(0f, distToTd * glideSlopeTan);
        float agl = Aircraft.GlobalPosition.Y - GroundY;

        Vector3 pos = Aircraft.GlobalPosition + Aircraft.DirFromHeading(hdg) * (spd * dt);
        pos.Y = Mathf.MoveToward(pos.Y, targetY, 18f * dt);
        float pitch = Mathf.MoveToward(Aircraft.PitchDeg, 2.2f, 6f * dt);
        Aircraft.SetAirfieldKinematics(pos, hdg, spd, pitch, bank);

        if (agl <= 16f && distToTd < 280f)
        {
            Phase = AirfieldFlightPhase.FlareAndTouchdown;
            _verticalVel = -3.8f;
        }
    }

    private void StepFlareAndTouchdown(float dt)
    {
        var g = Geometry;
        float flarePitch = IsHeavy ? 5.2f : 6.8f;
        float hdg = MoveHeadingToward(Aircraft.HeadingDeg, g.RunwayHeadingDeg, 20f * dt);
        float bank = Mathf.MoveToward(Aircraft.BankDeg, 0f, 35f * dt);
        float pitch = Mathf.MoveToward(Aircraft.PitchDeg, flarePitch, 10f * dt);
        float spd = Mathf.MoveToward(Aircraft.Speed, ApproachSpeedMps * 0.78f, 10f * dt);

        // Arrest sink rate smoothly during flare
        _verticalVel = Mathf.MoveToward(_verticalVel, -1.6f, 4.5f * dt);
        Vector3 pos = Aircraft.GlobalPosition + g.RunwayForward * (spd * dt) + Vector3.Up * (_verticalVel * dt);

        if (pos.Y <= GroundY)
        {
            pos.Y = GroundY;
            _rolloutSpeedMps = spd;
            Phase = AirfieldFlightPhase.LandingRollout;
        }
        Aircraft.SetAirfieldKinematics(pos, hdg, spd, pitch, bank);
    }

    private void StepLandingRollout(float dt)
    {
        var g = Geometry;
        float along = g.AlongRunwayM(Aircraft.GlobalPosition);
        float exitAlong = g.AlongRunwayM(g.ExitSpurRunwayPos);
        float distToExit = Mathf.Max(exitAlong - along, 30f);

        // Brake smoothly so we reach taxi speed (~10 m/s) right by the exit taxiway spur
        float taxiSpd = IsHeavy ? 8.5f : 10.5f;
        float curSpd = Aircraft.Speed;
        float neededDecel = Mathf.Max(0f, (curSpd * curSpd - taxiSpd * taxiSpd) / (2f * distToExit));
        float decel = Mathf.Max(IsHeavy ? 6.5f : 9.5f, neededDecel);

        float spd = Mathf.MoveToward(curSpd, taxiSpd, decel * dt);
        float pitch = Mathf.MoveToward(Aircraft.PitchDeg, 0f, 12f * dt);
        float hdg = MoveHeadingToward(Aircraft.HeadingDeg, g.RunwayHeadingDeg, 25f * dt);
        Vector3 pos = Aircraft.GlobalPosition + g.RunwayForward * (spd * dt);
        pos.Y = GroundY;
        Aircraft.SetAirfieldKinematics(pos, hdg, spd, pitch, 0f);

        if (spd <= taxiSpd + 1.5f && (along >= exitAlong - 20f || along >= g.RunwayLengthM * 0.42f))
        {
            BeginTaxiToParking();
        }
    }

    private void CompleteParking()
    {
        bool tarmac = Entry?.ParksOnOutdoorTarmac ?? false;
        Phase = tarmac ? AirfieldFlightPhase.ParkedOnTarmac : AirfieldFlightPhase.StowedInHangar;
        Spool01 = 0f;
        Vector3 pos = (ParkingSlot?.ParkedPos ?? Geometry.ApronCenter) with { Y = GroundY };
        float hdg = ParkingSlot?.FacingHeadingDeg ?? Aircraft.HeadingOf(-Geometry.ApronSideDir);
        Aircraft.SetAirfieldKinematics(pos, hdg, 0f, 0f, 0f);
        Airbase?.NotifyPhysicalParked(Entry);
    }

    private void FlyPatternSteer(float dt, Vector3 targetXZ, float targetAlt, float targetSpd, float maxBankDeg, float turnRateDeg)
    {
        Vector3 to = (targetXZ - Aircraft.GlobalPosition) with { Y = 0f };
        float desiredHdg = to.LengthSquared() > 16f ? Aircraft.HeadingOf(to) : Aircraft.HeadingDeg;
        float err = WrapDeg(desiredHdg - Aircraft.HeadingDeg);
        float hdg = Mathf.PosMod(Aircraft.HeadingDeg + Mathf.Clamp(err, -turnRateDeg * dt, turnRateDeg * dt), 360f);
        float bank = Mathf.MoveToward(Aircraft.BankDeg, Mathf.Clamp(err * 1.1f, -maxBankDeg, maxBankDeg), 45f * dt);
        float spd = Mathf.MoveToward(Aircraft.Speed, targetSpd, 20f * dt);

        Vector3 pos = Aircraft.GlobalPosition + Aircraft.DirFromHeading(hdg) * (spd * dt);
        float altDiff = targetAlt - pos.Y;
        pos.Y = Mathf.MoveToward(pos.Y, targetAlt, 24f * dt);
        float wantPitch = Mathf.Clamp(altDiff * 0.04f, -6f, 6f);
        float pitch = Mathf.MoveToward(Aircraft.PitchDeg, wantPitch, 10f * dt);
        Aircraft.SetAirfieldKinematics(pos, hdg, spd, pitch, bank);
    }

    public void ReleaseRunwayLock()
    {
        if (ParkingSlot != null && Geometry != null)
            Geometry.ReleaseHangarDoor(ParkingSlot.HangarNode, Aircraft);
        if (_runwayReserved)
        {
            _runwayReserved = false;
            Airbase?.ReleaseRunway(Aircraft);
        }
    }

    private static float WrapDeg(float deg) => Mathf.PosMod(deg + 180f, 360f) - 180f;

    private static float MoveHeadingToward(float current, float target, float maxStep)
    {
        float err = WrapDeg(target - current);
        return Mathf.PosMod(current + Mathf.Clamp(err, -maxStep, maxStep), 360f);
    }
}
