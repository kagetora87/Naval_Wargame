using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.World;

namespace NavalWargame.Vehicles;

/// <summary>
/// Shared ground vehicle controller for USMC wheeled platforms (NMESIS ROGUE-Fires &amp; JLTV Command Vehicle):
///   - Exact road-ribbon surface height sampling (eliminates tire clipping into Roads.cs asphalt ribbons!)
///   - Hybrid road + off-road driving: snaps clicks within 2 m of a road onto the road, routes onto/along
///     the island road network when advantageous, and drives 20% slower off-road with terrain/water avoidance
///   - Exact wheel rotation synced 1:1 with ground distance traveled (Δθ = d / WheelRadius, R = 0.59 m)
///   - Functioning SpotLight3D LED headlights
///   - Authentic truck engine start -> smooth crossfade into speed-pitched driving loop audio
/// </summary>
public abstract partial class GroundVehicleBase : Node3D
{
    public const float WheelRadius = 0.59f;
    public const float MaxRoadSpeedMs = 16.5f;         // ~59 km/h on island roads
    public const float OffRoadSpeedMultiplier = 0.80f; // 20% slower off-road
    public const float RoadSnapRadiusM = 2.0f;         // clicks within 2 m of road snap onto road

    public Node World;
    public int Side = 0;
    public bool Link16Enabled = true;
    public bool Destroyed { get; protected set; }

    public float HeadingDeg { get; protected set; }
    public float Speed { get; protected set; }
    public bool HeadlightsOn { get; protected set; } = true;
    public bool OnRoadNow { get; protected set; }
    public string LastAlert { get; protected set; } = "Standing by.";

    public readonly List<Vector3> DriveRoute = new();
    public int RouteIndex { get; protected set; }
    /// <summary>Optional final facing heading (deg) to align to on arrival (set by RMB-drag formation).</summary>
    public float? FinalHeadingDeg { get; protected set; }

    public Vector3 Forward => new(Mathf.Sin(Mathf.DegToRad(HeadingDeg)), 0f, -Mathf.Cos(Mathf.DegToRad(HeadingDeg)));

    protected Node3D ModelRoot;
    protected Node3D WheelFlSteer, WheelFrSteer, WheelFl, WheelFr, WheelRl, WheelRr;
    protected SpotLight3D SpotL, SpotR;
    protected float WheelSpinRad, SteerRad;

    // Engine start -> driving loop crossfade audio
    private AudioStreamPlayer3D _engineStartSfx;
    private AudioStreamPlayer3D _drivingLoopSfx;
    private bool _engineRunning;
    private float _driveFade01;
    private float _startOverlapTimer;

    protected virtual bool CanDriveNow => !Destroyed;

    protected void BindChassisNodes(Node3D model)
    {
        ModelRoot = model;
        if (model == null) return;
        WheelFlSteer = model.FindChild("Wheel_FL_Steer", true, false) as Node3D;
        WheelFrSteer = model.FindChild("Wheel_FR_Steer", true, false) as Node3D;
        WheelFl = model.FindChild("Wheel_FL", true, false) as Node3D;
        WheelFr = model.FindChild("Wheel_FR", true, false) as Node3D;
        WheelRl = model.FindChild("Wheel_RL", true, false) as Node3D;
        WheelRr = model.FindChild("Wheel_RR", true, false) as Node3D;

        SetupHeadlights();
        SetupVehicleAudio();
    }

    private void SetupHeadlights()
    {
        if (DisplayServer.GetName() == "headless" || ModelRoot == null) return;
        var hlL = ModelRoot.FindChild("Headlight_L", true, false) as Node3D;
        var hlR = ModelRoot.FindChild("Headlight_R", true, false) as Node3D;
        SpotL = CreateHeadlightSpot(hlL, new Vector3(-0.78f, 1.18f, -2.85f));
        SpotR = CreateHeadlightSpot(hlR, new Vector3(0.78f, 1.18f, -2.85f));
        ApplyHeadlights();
    }

    private SpotLight3D CreateHeadlightSpot(Node3D anchor, Vector3 fallbackLocal)
    {
        var spot = new SpotLight3D
        {
            LightColor = new Color(1.0f, 0.96f, 0.88f),
            LightEnergy = 5.5f,
            SpotRange = 95f,
            SpotAngle = 36f,
            SpotAttenuation = 1.4f,
            ShadowEnabled = false,
            RotationDegrees = new Vector3(-6f, 0f, 0f),
        };
        if (anchor != null) { anchor.AddChild(spot); spot.Position = Vector3.Zero; }
        else { ModelRoot.AddChild(spot); spot.Position = fallbackLocal; }
        return spot;
    }

    public void SetHeadlights(bool on)
    {
        HeadlightsOn = on;
        ApplyHeadlights();
    }

    protected void ApplyHeadlights()
    {
        if (SpotL != null && IsInstanceValid(SpotL)) SpotL.Visible = HeadlightsOn;
        if (SpotR != null && IsInstanceValid(SpotR)) SpotR.Visible = HeadlightsOn;
    }

    private void SetupVehicleAudio()
    {
        if (DisplayServer.GetName() == "headless") return;
        const string startPath = "res://assets/audio/vehicles/truck_engine_start.mp3";
        const string drivePath = "res://assets/audio/vehicles/military_vehicle_driving1.mp3";

        if (ResourceLoader.Exists(startPath) && ResourceLoader.Load<AudioStream>(startPath) is AudioStream st)
        {
            if (st is AudioStreamMP3 mp3) mp3.Loop = false;
            _engineStartSfx = new AudioStreamPlayer3D
            {
                Name = "TruckEngineStartAudio",
                Stream = st,
                UnitSize = 65f,
                MaxDistance = 1800f,
                VolumeDb = -2f,
            };
            AddChild(_engineStartSfx);
        }
        if (ResourceLoader.Exists(drivePath) && ResourceLoader.Load<AudioStream>(drivePath) is AudioStream dr)
        {
            if (dr is AudioStreamMP3 mp3) mp3.Loop = true;
            _drivingLoopSfx = new AudioStreamPlayer3D
            {
                Name = "TruckDrivingAudio",
                Stream = dr,
                UnitSize = 75f,
                MaxDistance = 2200f,
                VolumeDb = -40f,
                PitchScale = 0.82f,
            };
            AddChild(_drivingLoopSfx);
        }
    }

    protected void UpdateDrivingAudio(float dt, bool wantMoving)
    {
        if (_drivingLoopSfx == null && _engineStartSfx == null) return;

        bool active = (wantMoving || Speed > 0.25f) && !Destroyed;
        if (active && !_engineRunning)
        {
            _engineRunning = true;
            _startOverlapTimer = 0.9f;
            if (_engineStartSfx != null && IsInstanceValid(_engineStartSfx))
            {
                _engineStartSfx.VolumeDb = -2f;
                _engineStartSfx.Play();
            }
            if (_drivingLoopSfx != null && IsInstanceValid(_drivingLoopSfx) && !_drivingLoopSfx.Playing)
            {
                _drivingLoopSfx.VolumeDb = -36f;
                _drivingLoopSfx.Play();
            }
        }
        else if (!active && _engineRunning && Speed <= 0.15f)
        {
            _engineRunning = false;
        }

        if (_startOverlapTimer > 0f)
        {
            _startOverlapTimer = Mathf.Max(0f, _startOverlapTimer - dt);
            // Smoothly fade out engine-start tail as driving loop rises
            if (_engineStartSfx != null && _engineStartSfx.Playing && _startOverlapTimer < 0.45f)
                _engineStartSfx.VolumeDb = Mathf.Lerp(-24f, -2f, _startOverlapTimer / 0.45f);
        }

        float targetFade = _engineRunning ? 1f : 0f;
        _driveFade01 = Mathf.MoveToward(_driveFade01, targetFade, dt / 0.75f);

        if (_drivingLoopSfx != null && IsInstanceValid(_drivingLoopSfx))
        {
            if (_driveFade01 > 0.01f)
            {
                if (!_drivingLoopSfx.Playing) _drivingLoopSfx.Play();
                float speedFrac = Mathf.Clamp(Speed / MaxRoadSpeedMs, 0f, 1.15f);
                // Smoothly crossfade driving loop in as start sound overlaps, and pitch with speed!
                float startAtten = _startOverlapTimer > 0f ? Mathf.Lerp(1f, 0.35f, _startOverlapTimer / 0.9f) : 1f;
                float vol = Mathf.Lerp(-36f, -3f, _driveFade01 * startAtten);
                _drivingLoopSfx.VolumeDb = vol;
                _drivingLoopSfx.PitchScale = Mathf.Lerp(0.76f, 1.32f, speedFrac);
            }
            else if (_drivingLoopSfx.Playing)
            {
                _drivingLoopSfx.Stop();
            }
        }
    }

    // ========================================================================= PLACEMENT & EXACT ROAD HEIGHT
    public void PlaceOnRoad(Vector3 worldPos, float headingDeg)
    {
        HeadingDeg = Mathf.Wrap(headingDeg, 0f, 360f);
        float sy = SampleDriveSurfaceHeight(new Vector2(worldPos.X, worldPos.Z), out _);
        GlobalPosition = new Vector3(worldPos.X, sy > -100f ? sy : worldPos.Y, worldPos.Z);
        AlignToTerrain();
    }

    /// <summary>
    /// Samples the true visible driving surface height (m): returns the exact road ribbon top
    /// (<c>pts[i].Y + lift</c> from <see cref="Roads.BuildMesh"/>) when over a road so tires never clip
    /// into the carved asphalt, and falls back to terrain heightmap off-road.
    /// </summary>
    public static float SampleDriveSurfaceHeight(Vector2 xz, out bool onRoad)
    {
        float groundH = TerrainWorld.SampleGroundHeight(xz);
        onRoad = false;
        var roads = TerrainWorld.Current?.Roads?.List;
        if (roads == null || roads.Count == 0) return groundH;

        float bestRoadY = float.NegativeInfinity;
        foreach (var r in roads)
        {
            var pts = r.Points;
            if (pts == null || pts.Count < 2) continue;
            float maxDist = r.HalfWidth + 0.65f;
            float maxDistSq = maxDist * maxDist;
            float lift = 0.12f - 0.03f * Math.Min(r.Depth, 3);

            for (int i = 0; i < pts.Count - 1; i++)
            {
                Vector2 a = new(pts[i].X, pts[i].Z);
                Vector2 b = new(pts[i + 1].X, pts[i + 1].Z);
                // Quick bounding-box reject
                if (xz.X < MathF.Min(a.X, b.X) - maxDist || xz.X > MathF.Max(a.X, b.X) + maxDist
                    || xz.Y < MathF.Min(a.Y, b.Y) - maxDist || xz.Y > MathF.Max(a.Y, b.Y) + maxDist)
                    continue;
                Vector2 ab = b - a;
                float lenSq = ab.LengthSquared();
                float t = lenSq > 1e-4f ? Mathf.Clamp((xz - a).Dot(ab) / lenSq, 0f, 1f) : 0f;
                Vector2 proj = a + ab * t;
                if ((xz - proj).LengthSquared() <= maxDistSq)
                {
                    float ry = Mathf.Lerp(pts[i].Y, pts[i + 1].Y, t) + lift;
                    if (ry > bestRoadY) bestRoadY = ry;
                    onRoad = true;
                }
            }
        }
        return onRoad ? Mathf.Max(groundH, bestRoadY) : groundH;
    }

    // ========================================================================= HYBRID ROAD + OFF-ROAD PATHFINDING
    public virtual bool OrderDriveTo(Vector3 destWorld) => OrderDriveTo(destWorld, null, false);

    public bool OrderDriveTo(Vector3 destWorld, float? finalHeadingDeg, bool forceRoadOnly = false)
    {
        if (Destroyed) return false;
        float destH = TerrainWorld.SampleGroundHeight(new Vector2(destWorld.X, destWorld.Z));
        if (destH <= 0.25f)
        {
            LastAlert = "Cannot drive into water.";
            return false;
        }

        // Snap destination to road if clicked on or within 2 m of a road!
        bool snappedToRoad = TryFindNearestRoadPoint(destWorld, out Vector3 roadSnapPt, out float distToRoad);
        Vector3 finalDest = (forceRoadOnly || (snappedToRoad && distToRoad <= RoadSnapRadiusM)) && snappedToRoad ? roadSnapPt : destWorld;
        bool destOnRoad = forceRoadOnly || (snappedToRoad && distToRoad <= RoadSnapRadiusM + 2.5f);

        var path = BuildHybridPath(GlobalPosition, finalDest, destOnRoad);
        if (path == null || path.Count < 2)
        {
            LastAlert = "No land route to destination.";
            return false;
        }

        FinalHeadingDeg = finalHeadingDeg;
        DriveRoute.Clear();
        DriveRoute.AddRange(path);
        RouteIndex = 1;
        LastAlert = destOnRoad
            ? $"Driving along road ({RouteLengthMeters(path):0} m)."
            : $"Driving to off-road point ({RouteLengthMeters(path):0} m · 20% slower off-road).";
        return true;
    }

    /// <summary>Assigns an explicit pre-built road convoy path (keeps every vehicle strictly on the road in convoy order!).</summary>
    public bool OrderFollowRoadPath(List<Vector3> path, float? finalHeadingDeg = null)
    {
        if (Destroyed || path == null || path.Count < 2) return false;
        FinalHeadingDeg = finalHeadingDeg;
        DriveRoute.Clear();
        DriveRoute.AddRange(path);
        RouteIndex = 1;
        LastAlert = $"Road convoy march ({RouteLengthMeters(path):0} m).";
        return true;
    }

    /// <summary>Returns true if <paramref name="pos"/> is on or within <paramref name="maxDistM"/> of a road.</summary>
    public static bool IsNearRoad(Vector3 pos, float maxDistM, out Vector3 roadPt)
    {
        bool ok = TryFindNearestRoadPoint(pos, out roadPt, out float d);
        return ok && d <= maxDistM;
    }

    /// <summary>
    /// Computes an ordered road-convoy path for a lead vehicle to <paramref name="destWorld"/>,
    /// then trims back along the curved road polyline by <paramref name="distBackMeters"/> for trailing vehicles!
    /// </summary>
    public static List<Vector3> BuildConvoyRoadPath(Vector3 start, Vector3 destWorld, float distBackMeters)
    {
        bool snapped = TryFindNearestRoadPoint(destWorld, out Vector3 roadDest, out _);
        if (!snapped) return null;
        var full = BuildHybridPath(start, roadDest, preferRoad: true);
        if (full == null || full.Count < 2) return null;
        if (distBackMeters <= 0.5f) return full;

        // Walk backward from the end of the road path by distBackMeters so trailing vehicles stop ON the curved road!
        float remain = distBackMeters;
        int cutIdx = full.Count - 1;
        Vector3 stopPt = full[^1];
        for (int i = full.Count - 1; i >= 1; i--)
        {
            float seg = new Vector2(full[i].X - full[i - 1].X, full[i].Z - full[i - 1].Z).Length();
            if (seg >= remain && seg > 0.01f)
            {
                float t = remain / seg;
                stopPt = full[i].Lerp(full[i - 1], t);
                float sy = SampleDriveSurfaceHeight(new Vector2(stopPt.X, stopPt.Z), out _);
                if (sy > -100f) stopPt.Y = sy;
                cutIdx = i;
                remain = 0f;
                break;
            }
            remain -= seg;
            cutIdx = i - 1;
        }

        if (remain > 0f || cutIdx <= 0)
            return new List<Vector3> { start, full[Mathf.Min(1, full.Count - 1)] };

        var trimmed = full.GetRange(0, cutIdx);
        trimmed.Add(stopPt);
        return trimmed;
    }

    private static float RouteLengthMeters(List<Vector3> pts)
    {
        float sum = 0f;
        for (int i = 1; i < pts.Count; i++) sum += pts[i - 1].DistanceTo(pts[i]);
        return sum;
    }

    protected void StepGroundDriving(float dt)
    {
        bool hasRoute = DriveRoute.Count > RouteIndex && CanDriveNow;
        if (!hasRoute)
        {
            Speed = Mathf.MoveToward(Speed, 0f, 9f * dt);
            SteerRad = Mathf.MoveToward(SteerRad, 0f, 2.5f * dt);
            // Smoothly finish rotating to RMB-drag formation heading if specified
            if (FinalHeadingDeg.HasValue && CanDriveNow)
            {
                float err = Mathf.PosMod(FinalHeadingDeg.Value - HeadingDeg + 180f, 360f) - 180f;
                if (Mathf.Abs(err) > 1.5f)
                {
                    HeadingDeg = Mathf.PosMod(HeadingDeg + Mathf.Clamp(err, -55f * dt, 55f * dt), 360f);
                    AlignToTerrain();
                }
                else
                {
                    HeadingDeg = FinalHeadingDeg.Value;
                    FinalHeadingDeg = null;
                    AlignToTerrain();
                }
            }
            ApplyWheelTransforms(Speed * dt);
            UpdateDrivingAudio(dt, false);
            return;
        }

        // Advance past any reached or already-passed intermediate waypoints (prevents circling!)
        while (RouteIndex < DriveRoute.Count - 1)
        {
            Vector3 curWp = DriveRoute[RouteIndex];
            Vector3 nextWp = DriveRoute[RouteIndex + 1];
            Vector3 toCur = (curWp - GlobalPosition) with { Y = 0f };
            float dCur = toCur.Length();
            if (dCur < 6.5f) { RouteIndex++; continue; }

            Vector3 seg = (nextWp - curWp) with { Y = 0f };
            float segLen = seg.Length();
            if (segLen > 0.5f)
            {
                // If vehicle has already moved past curWp along the segment, or nextWp is closer, advance!
                Vector3 fromCur = (GlobalPosition - curWp) with { Y = 0f };
                float along = fromCur.Dot(seg / segLen);
                float dNext = ((nextWp - GlobalPosition) with { Y = 0f }).Length();
                if (along > 0f && dCur < 18f) { RouteIndex++; continue; }
                if (dNext < dCur * 0.92f && dCur < 28f) { RouteIndex++; continue; }
            }
            break;
        }

        Vector3 finalPt = DriveRoute[^1];
        float endDist = ((finalPt - GlobalPosition) with { Y = 0f }).Length();
        if (RouteIndex == DriveRoute.Count - 1 && endDist < 3.0f)
        {
            DriveRoute.Clear();
            RouteIndex = 0;
            Speed = 0f;
            LastAlert = "Arrived at position.";
            UpdateDrivingAudio(dt, false);
            return;
        }

        // Pure-Pursuit lookahead point (8-14 m ahead along the route polyline) for silky-smooth steering
        float lookAhead = Mathf.Clamp(6.5f + Speed * 0.55f, 7f, 15f);
        Vector3 steerTarget = SampleLookaheadPoint(lookAhead);
        Vector3 toT = (steerTarget - GlobalPosition) with { Y = 0f };
        if (toT.LengthSquared() < 0.25f) toT = (finalPt - GlobalPosition) with { Y = 0f };

        float wantHdg = Mathf.PosMod(Mathf.RadToDeg(Mathf.Atan2(toT.X, -toT.Z)), 360f);
        float errDeg = Mathf.PosMod(wantHdg - HeadingDeg + 180f, 360f) - 180f;

        float topSpd = OnRoadNow ? MaxRoadSpeedMs : MaxRoadSpeedMs * OffRoadSpeedMultiplier;
        float curveFactor = Mathf.Clamp(1f - Mathf.Abs(errDeg) / 85f, 0.22f, 1f);
        float approachSpd = Mathf.Clamp(endDist * 0.65f, 2.4f, topSpd);
        float wantSpeed = Mathf.Min(topSpd * curveFactor, approachSpd);

        Speed = Mathf.MoveToward(Speed, wantSpeed, (wantSpeed > Speed ? 5.2f : 9.5f) * dt);

        // Tight, responsive steering so sharp turns never cause wide orbits
        float maxTurnRate = Mathf.Clamp(22f + Speed * 5.2f, 22f, 68f);
        float turnStep = Mathf.Clamp(errDeg, -maxTurnRate * dt, maxTurnRate * dt);
        HeadingDeg = Mathf.PosMod(HeadingDeg + turnStep, 360f);
        float wantSteer = Mathf.Clamp(Mathf.DegToRad(-errDeg * 0.85f), -0.58f, 0.58f);
        SteerRad = Mathf.MoveToward(SteerRad, wantSteer, 4.2f * dt);

        float moveDist = Speed * dt;
        Vector3 nextPos = GlobalPosition + Forward * moveDist;
        float sy = SampleDriveSurfaceHeight(new Vector2(nextPos.X, nextPos.Z), out bool onRoad);
        OnRoadNow = onRoad;
        if (sy > 0.2f)
            GlobalPosition = new Vector3(nextPos.X, sy, nextPos.Z);
        else
        {
            DriveRoute.Clear();
            RouteIndex = 0;
            Speed = 0f;
            UpdateDrivingAudio(dt, false);
            return;
        }

        AlignToTerrain();
        ApplyWheelTransforms(moveDist);
        UpdateDrivingAudio(dt, true);
    }

    private Vector3 SampleLookaheadPoint(float lookAheadDist)
    {
        float remain = lookAheadDist;
        Vector3 prev = GlobalPosition with { Y = 0f };
        for (int i = RouteIndex; i < DriveRoute.Count; i++)
        {
            Vector3 pt = DriveRoute[i] with { Y = 0f };
            float seg = prev.DistanceTo(pt);
            if (seg >= remain && seg > 0.01f)
                return prev.Lerp(pt, remain / seg);
            remain -= seg;
            prev = pt;
        }
        return DriveRoute[^1];
    }

    protected void ApplyWheelTransforms(float distanceTraveled)
    {
        WheelSpinRad = Mathf.Wrap(WheelSpinRad - distanceTraveled / WheelRadius, -Mathf.Tau, Mathf.Tau);
        if (WheelFlSteer != null) WheelFlSteer.Rotation = new Vector3(0f, SteerRad, 0f);
        if (WheelFrSteer != null) WheelFrSteer.Rotation = new Vector3(0f, SteerRad, 0f);
        if (WheelFl != null) WheelFl.Rotation = new Vector3(WheelSpinRad, 0f, 0f);
        if (WheelFr != null) WheelFr.Rotation = new Vector3(WheelSpinRad, 0f, 0f);
        if (WheelRl != null) WheelRl.Rotation = new Vector3(WheelSpinRad, 0f, 0f);
        if (WheelRr != null) WheelRr.Rotation = new Vector3(WheelSpinRad, 0f, 0f);
    }

    protected void AlignToTerrain()
    {
        Vector3 p = GlobalPosition;
        Vector3 f = Forward;
        Vector3 r = new Vector3(-f.Z, 0f, f.X);
        float hF = SampleDriveSurfaceHeight(new Vector2(p.X + f.X * 1.88f, p.Z + f.Z * 1.88f), out _);
        float hB = SampleDriveSurfaceHeight(new Vector2(p.X - f.X * 1.88f, p.Z - f.Z * 1.88f), out _);
        float hR = SampleDriveSurfaceHeight(new Vector2(p.X + r.X * 1.03f, p.Z + r.Z * 1.03f), out _);
        float hL = SampleDriveSurfaceHeight(new Vector2(p.X - r.X * 1.03f, p.Z - r.Z * 1.03f), out _);
        float hC = SampleDriveSurfaceHeight(new Vector2(p.X, p.Z), out bool onRoad);
        OnRoadNow = onRoad;

        // Use max of center and 4-wheel average so tires never dip under road crown or crest!
        float wheelAvg = (hF + hB + hR + hL) * 0.25f;
        float finalY = hC > -100f ? Mathf.Max(hC, wheelAvg) : p.Y;
        GlobalPosition = new Vector3(p.X, finalY, p.Z);

        Vector3 up = Vector3.Up;
        if (hF > -100f && hB > -100f && hR > -100f && hL > -100f)
        {
            Vector3 slopeF = (f * 3.76f + Vector3.Up * (hF - hB)).Normalized();
            Vector3 slopeR = (r * 2.06f + Vector3.Up * (hR - hL)).Normalized();
            up = slopeR.Cross(slopeF).Normalized();
            if (up.Y < 0.5f) up = Vector3.Up;
        }
        Vector3 orthoF = (f - up * f.Dot(up)).Normalized();
        if (orthoF.LengthSquared() > 0.01f)
            GlobalBasis = Basis.LookingAt(orthoF, up);
    }

    // ---- Road & Off-Road Pathfinding Helpers ----
    private static bool TryFindNearestRoadPoint(Vector3 pos, out Vector3 nearest, out float dist)
    {
        nearest = pos;
        dist = float.PositiveInfinity;
        var roads = TerrainWorld.Current?.Roads?.List;
        if (roads == null || roads.Count == 0) return false;
        Vector2 p2 = new(pos.X, pos.Z);
        foreach (var r in roads)
        {
            if (r.Points == null) continue;
            foreach (var pt in r.Points)
            {
                float d = (new Vector2(pt.X, pt.Z) - p2).Length();
                if (d < dist) { dist = d; nearest = pt; }
            }
        }
        return dist < float.PositiveInfinity;
    }

    private static List<Vector3> BuildHybridPath(Vector3 start, Vector3 end, bool preferRoad)
    {
        float directDist = new Vector2(end.X - start.X, end.Z - start.Z).Length();
        bool directClear = IsLandSegmentClear(start, end);

        // Short direct move off-road (or already right next to destination)
        if (!preferRoad && directClear && directDist < 45f)
            return new List<Vector3> { start, end };

        var roadPath = PlanRoadAStar(start, end);
        if (roadPath != null && roadPath.Count >= 2)
        {
            // Shallow forward road merge: skip perpendicular/backward entry elbows by merging smoothly onto a forward road point!
            int mergeIdx = 0;
            for (int i = 1; i < Mathf.Min(roadPath.Count, 8); i++)
            {
                Vector3 cand = roadPath[i];
                float dCand = new Vector2(cand.X - start.X, cand.Z - start.Z).Length();
                if (dCand > 55f) break;
                if (!IsLandSegmentClear(start, cand)) break;
                // Check if going straight to cand saves distance or avoids a sharp >45° elbow onto the road
                Vector3 toPrev = (roadPath[i - 1] - start) with { Y = 0f };
                Vector3 roadDir = (cand - roadPath[i - 1]) with { Y = 0f };
                if (toPrev.LengthSquared() < 1f || roadDir.LengthSquared() < 1f) { mergeIdx = i; continue; }
                float elbowCos = toPrev.Normalized().Dot(roadDir.Normalized());
                if (elbowCos < 0.72f) // sharper than ~44° elbow -> skip forward for shallow merge!
                    mergeIdx = i;
                else
                    break;
            }
            if (mergeIdx > 0)
                roadPath.RemoveRange(0, mergeIdx);

            // Also smooth the road exit if the destination is off-road (avoid sharp 90° exit elbow)
            if (!preferRoad && roadPath.Count >= 3)
            {
                int exitTrim = 0;
                for (int k = 1; k <= Mathf.Min(roadPath.Count - 2, 5); k++)
                {
                    int idx = roadPath.Count - 1 - k;
                    Vector3 cand = roadPath[idx];
                    float dCand = new Vector2(end.X - cand.X, end.Z - cand.Z).Length();
                    if (dCand > 50f || !IsLandSegmentClear(cand, end)) break;
                    Vector3 roadDir = (roadPath[idx + 1] - cand) with { Y = 0f };
                    Vector3 toEnd = (end - roadPath[idx + 1]) with { Y = 0f };
                    if (roadDir.LengthSquared() > 1f && toEnd.LengthSquared() > 1f && roadDir.Normalized().Dot(toEnd.Normalized()) < 0.65f)
                        exitTrim = k;
                    else break;
                }
                if (exitTrim > 0)
                    roadPath.RemoveRange(roadPath.Count - exitTrim, exitTrim);
            }

            float entryOff = new Vector2(roadPath[0].X - start.X, roadPath[0].Z - start.Z).Length();
            float exitOff = new Vector2(end.X - roadPath[^1].X, end.Z - roadPath[^1].Z).Length();
            float roadCost = (entryOff + exitOff) * 1.25f + RouteLengthMeters(roadPath);
            float directCost = directClear ? directDist * 1.25f : float.PositiveInfinity;

            if (preferRoad || roadCost <= directCost * 1.15f)
            {
                var full = new List<Vector3> { start };
                if (entryOff > 3f) full.AddRange(SubdivideLandLeg(start, roadPath[0]));
                full.AddRange(roadPath);
                if (exitOff > 2.5f) full.AddRange(SubdivideLandLeg(roadPath[^1], end));
                else full[^1] = end;
                return full;
            }
        }

        if (directClear)
        {
            var pts = new List<Vector3> { start };
            pts.AddRange(SubdivideLandLeg(start, end));
            return pts;
        }
        return null;
    }

    private static bool IsLandSegmentClear(Vector3 a, Vector3 b)
    {
        float dist = new Vector2(b.X - a.X, b.Z - a.Z).Length();
        int steps = Mathf.Clamp(Mathf.CeilToInt(dist / 12f), 2, 48);
        for (int i = 1; i <= steps; i++)
        {
            Vector3 p = a.Lerp(b, i / (float)steps);
            if (TerrainWorld.SampleGroundHeight(new Vector2(p.X, p.Z)) <= 0.35f)
                return false;
        }
        return true;
    }

    private static List<Vector3> SubdivideLandLeg(Vector3 a, Vector3 b)
    {
        var list = new List<Vector3>();
        float dist = new Vector2(b.X - a.X, b.Z - a.Z).Length();
        int steps = Mathf.Clamp(Mathf.CeilToInt(dist / 14f), 1, 24);
        for (int i = 1; i <= steps; i++)
        {
            Vector3 p = a.Lerp(b, i / (float)steps);
            float y = SampleDriveSurfaceHeight(new Vector2(p.X, p.Z), out _);
            list.Add(new Vector3(p.X, y > -100f ? y : p.Y, p.Z));
        }
        return list;
    }

    private static List<Vector3> PlanRoadAStar(Vector3 startWorld, Vector3 endWorld)
    {
        var roads = TerrainWorld.Current?.Roads?.List;
        if (roads == null || roads.Count == 0) return null;

        var nodes = new List<Vector3>();
        var adj = new List<List<int>>();
        void AddEdge(int a, int b)
        {
            if (a == b) return;
            if (!adj[a].Contains(b)) adj[a].Add(b);
            if (!adj[b].Contains(a)) adj[b].Add(a);
        }

        foreach (var r in roads)
        {
            if (r.Points == null || r.Points.Count < 2) continue;
            int prev = -1;
            for (int i = 0; i < r.Points.Count; i++)
            {
                if (i != 0 && i != r.Points.Count - 1 && i % 3 != 0) continue;
                int idx = nodes.Count;
                nodes.Add(r.Points[i]);
                adj.Add(new List<int>(4));
                if (prev >= 0) AddEdge(prev, idx);
                prev = idx;
            }
        }
        if (nodes.Count < 2) return null;

        const float juncSq = 18f * 18f;
        for (int i = 0; i < nodes.Count; i++)
        {
            Vector3 pi = nodes[i];
            for (int j = i + 1; j < nodes.Count; j++)
            {
                Vector3 d = nodes[j] - pi;
                if (d.X * d.X + d.Z * d.Z <= juncSq) AddEdge(i, j);
            }
        }

        int startIdx = NearestNode(nodes, startWorld);
        int goalIdx = NearestNode(nodes, endWorld);
        if (startIdx < 0 || goalIdx < 0 || startIdx == goalIdx) return null;

        var gScore = new float[nodes.Count];
        var cameFrom = new int[nodes.Count];
        var closed = new bool[nodes.Count];
        Array.Fill(gScore, float.PositiveInfinity);
        Array.Fill(cameFrom, -1);
        gScore[startIdx] = 0f;

        var open = new PriorityQueue<int, float>();
        open.Enqueue(startIdx, nodes[startIdx].DistanceTo(nodes[goalIdx]));

        while (open.Count > 0)
        {
            int cur = open.Dequeue();
            if (cur == goalIdx) break;
            if (closed[cur]) continue;
            closed[cur] = true;
            foreach (int nb in adj[cur])
            {
                if (closed[nb]) continue;
                float ng = gScore[cur] + nodes[cur].DistanceTo(nodes[nb]);
                if (ng < gScore[nb])
                {
                    gScore[nb] = ng;
                    cameFrom[nb] = cur;
                    open.Enqueue(nb, ng + nodes[nb].DistanceTo(nodes[goalIdx]));
                }
            }
        }
        if (cameFrom[goalIdx] < 0) return null;
        var path = new List<Vector3>();
        for (int cur = goalIdx; cur >= 0; cur = cameFrom[cur]) path.Add(nodes[cur]);
        path.Reverse();
        return path;
    }

    private static int NearestNode(List<Vector3> nodes, Vector3 pt)
    {
        int best = -1;
        float bestSq = float.PositiveInfinity;
        for (int i = 0; i < nodes.Count; i++)
        {
            float dx = nodes[i].X - pt.X, dz = nodes[i].Z - pt.Z;
            float d2 = dx * dx + dz * dz;
            if (d2 < bestSq) { bestSq = d2; best = i; }
        }
        return best;
    }
}
