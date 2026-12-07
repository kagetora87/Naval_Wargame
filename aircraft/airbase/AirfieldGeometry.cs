using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.World.Theater;

namespace NavalWargame.Aircraft.Airbase;

/// <summary>One physical aircraft parking/stowage slot on a land airfield (inside a hangar bay or on outdoor bomber tarmac).</summary>
public sealed class AirfieldParkingSlot
{
    public int Index;
    public bool IsOutdoorTarmac;
    public string Label = "";
    /// <summary>Exact stowed/parked world position (Y = concrete deck surface).</summary>
    public Vector3 ParkedPos;
    /// <summary>Centerline point inside the hangar aligned with the doorway (side bays taxi here first before rolling out).</summary>
    public Vector3 HangarCenterPos;
    /// <summary>Point straight out in front of the hangar door or tarmac row onto the apron lane.</summary>
    public Vector3 ApronExitPos;
    /// <summary>Heading (deg, 0 = North/-Z clockwise) the nose points while parked/exiting.</summary>
    public float FacingHeadingDeg;
    /// <summary>Assigned squadron entry ID currently occupying or owning this slot (empty if free).</summary>
    public string AssignedEntryId = "";
    /// <summary>Optional placed/procedural hangar building ID owning this slot (used for dynamic runway rebinding).</summary>
    public string HangarBuildingId = "";

    /// <summary>Optional host hangar node &amp; sliding doors (Door_Slide_L / Door_Slide_R) for animated rollout/stow.</summary>
    public Node3D HangarNode;
    public Node3D DoorSlideL;
    public Node3D DoorSlideR;
    public Vector3 DoorClosedL;
    public Vector3 DoorClosedR;
    public float DoorOpen01;

    public bool HasSlidingDoors => DoorSlideL != null && GodotObject.IsInstanceValid(DoorSlideL)
        && DoorSlideR != null && GodotObject.IsInstanceValid(DoorSlideR);

    /// <summary>Binds Door_Slide_L and Door_Slide_R from a spawned hangar glTF instance.</summary>
    public void BindHangarDoors(Node3D hangarNode)
    {
        HangarNode = hangarNode;
        if (hangarNode == null || !GodotObject.IsInstanceValid(hangarNode)) return;
        DoorSlideL = hangarNode.FindChild("Door_Slide_L", true, false) as Node3D;
        DoorSlideR = hangarNode.FindChild("Door_Slide_R", true, false) as Node3D;
        if (DoorSlideL != null) DoorClosedL = DoorSlideL.Position;
        if (DoorSlideR != null) DoorClosedR = DoorSlideR.Position;
        DoorOpen01 = 0f;
    }

    /// <summary>Smoothly slides hangar doors toward <paramref name="targetOpen01"/> (0 = closed, 1 = wide open).</summary>
    public void StepHangarDoor(float targetOpen01, float dt)
    {
        if (!HasSlidingDoors) return;
        DoorOpen01 = Mathf.MoveToward(DoorOpen01, Mathf.Clamp(targetOpen01, 0f, 1f), dt * 0.85f);
        float slideL = Mathf.Max(MathF.Abs(DoorClosedL.X) * 2.4f, 5.5f);
        float slideR = Mathf.Max(MathF.Abs(DoorClosedR.X) * 2.4f, 5.5f);
        DoorSlideL.Position = DoorClosedL + new Vector3(-slideL * DoorOpen01, 0f, 0f);
        DoorSlideR.Position = DoorClosedR + new Vector3(slideR * DoorOpen01, 0f, 0f);
    }
}

/// <summary>
/// Reusable physical geometry of a placed land airfield: full runway strip (start/end thresholds,
/// exact length, width, heading, deck elevation), taxiway spurs, hold-short lineup point, hangar
/// bays (fighters/strike), outdoor bomber tarmac rows (H-6/heavy), and safe ground-crew zones.
/// Shared by both procedural airfields (<c>SitePlaceholders</c>) and Map Editor runways
/// (<c>IslandLayoutLoader</c>), and used for unified single-card runway selection.
/// </summary>
public sealed class AirfieldGeometry
{
    public static readonly List<AirfieldGeometry> All = new();

    public string Id = "";
    public string Name = "Airfield";
    public int Side;
    public TheaterSite HostSite;
    public AirbaseController Airbase;

    public Vector3 RunwayStart;
    public Vector3 RunwayEnd;
    public Vector3 RunwayCenter;
    public float RunwayLengthM;
    public float RunwayWidthM = 58.8f;
    /// <summary>Takeoff/landing primary heading (deg, 0 = North/-Z, clockwise) from RunwayStart toward RunwayEnd.</summary>
    public float RunwayHeadingDeg;
    public float DeckElevationY;

    /// <summary>Unit vector along primary takeoff direction (Start -> End).</summary>
    public Vector3 RunwayForward;
    /// <summary>Unit vector to the right of RunwayForward.</summary>
    public Vector3 RunwayRight;
    /// <summary>Unit vector pointing from runway centerline toward the apron/hangar flank.</summary>
    public Vector3 ApronSideDir;

    /// <summary>Point on the taxiway spur just clear of the runway threshold where ready aircraft hold short.</summary>
    public Vector3 HoldShortPos;
    /// <summary>Apron-side junction of the departure taxiway spur.</summary>
    public Vector3 DepartureSpurApronPos;
    /// <summary>Runway-side junction of the departure taxiway spur.</summary>
    public Vector3 DepartureSpurRunwayPos;
    /// <summary>Runway-side junction of the landing exit taxiway spur.</summary>
    public Vector3 ExitSpurRunwayPos;
    /// <summary>Apron-side junction of the landing exit taxiway spur.</summary>
    public Vector3 ExitSpurApronPos;

    /// <summary>Apron-parallel taxi lane center Y = DeckElevationY.</summary>
    public Vector3 ApronCenter;

    public readonly List<AirfieldParkingSlot> HangarSlots = new();
    public readonly List<AirfieldParkingSlot> TarmacSlots = new();
    public readonly List<Vector3> CrewWanderPoints = new();
    private readonly Dictionary<Node3D, Aircraft> _hangarDoorOccupants = new();

    /// <summary>Serializes multi-bay hangar exits so only one aircraft rolls through a hangar doorway at a time.</summary>
    public bool TryReserveHangarDoor(Node3D hangarNode, Aircraft ac)
    {
        if (hangarNode == null || ac == null) return true;
        if (_hangarDoorOccupants.TryGetValue(hangarNode, out var holder))
        {
            if (holder == null || !GodotObject.IsInstanceValid(holder) || holder == ac)
            {
                _hangarDoorOccupants[hangarNode] = ac;
                return true;
            }
            return false;
        }
        _hangarDoorOccupants[hangarNode] = ac;
        return true;
    }

    public void ReleaseHangarDoor(Node3D hangarNode, Aircraft ac)
    {
        if (hangarNode == null) return;
        if (_hangarDoorOccupants.TryGetValue(hangarNode, out var holder) && holder == ac)
            _hangarDoorOccupants.Remove(hangarNode);
    }

    /// <summary>
    /// Updates every hangar's sliding doors once per frame: opens if ANY aircraft belonging to that hangar
    /// is opening the door, rolling out (within 48 m), or taxiing back in (within 56 m), preventing
    /// multiple aircraft in the same multi-bay hangar from fighting over the shared doors.
    /// </summary>
    public void StepAllHangarDoors(float dt)
    {
        var hangarWantOpen = new Dictionary<Node3D, bool>();
        var representativeSlot = new Dictionary<Node3D, AirfieldParkingSlot>();

        foreach (var slot in HangarSlots)
        {
            if (slot == null || !slot.HasSlidingDoors || slot.HangarNode == null || !GodotObject.IsInstanceValid(slot.HangarNode))
                continue;
            if (!representativeSlot.ContainsKey(slot.HangarNode))
            {
                representativeSlot[slot.HangarNode] = slot;
                hangarWantOpen[slot.HangarNode] = false;
            }
        }

        if (representativeSlot.Count == 0) return;

        foreach (var ac in Aircraft.All)
        {
            if (ac == null || !GodotObject.IsInstanceValid(ac) || ac.AirfieldOps == null) continue;
            var ops = ac.AirfieldOps;
            if (ops.Geometry != this || ops.ParkingSlot == null || ops.ParkingSlot.HangarNode == null) continue;
            var hNode = ops.ParkingSlot.HangarNode;
            if (!hangarWantOpen.ContainsKey(hNode)) continue;

            float distFromBay = ((ac.GlobalPosition - ops.ParkingSlot.ParkedPos) with { Y = 0f }).Length();
            if (ops.Phase == AirfieldFlightPhase.TaxiToReady && distFromBay > 44f)
                ReleaseHangarDoor(hNode, ac);

            bool needOpen = ops.Phase == AirfieldFlightPhase.OpeningHangarDoor
                || (ops.Phase == AirfieldFlightPhase.TaxiToReady && distFromBay < 48f)
                || (ops.Phase == AirfieldFlightPhase.TaxiToParking && distFromBay < 56f);
            if (needOpen)
                hangarWantOpen[hNode] = true;
        }

        foreach (var kv in representativeSlot)
        {
            var hNode = kv.Key;
            var rep = kv.Value;
            bool wantOpen = hangarWantOpen[hNode];
            rep.StepHangarDoor(wantOpen ? 1f : 0f, dt);
            // Keep DoorOpen01 synced across all bays sharing this hangar
            foreach (var slot in HangarSlots)
                if (slot.HangarNode == hNode) slot.DoorOpen01 = rep.DoorOpen01;
        }
    }

    public string RunwayDesignator
    {
        get
        {
            int a = Mathf.RoundToInt(Mathf.PosMod(RunwayHeadingDeg, 360f) / 10f);
            if (a == 0) a = 36;
            int b = ((a + 17) % 36) + 1;
            return $"{a:00}/{b:00}";
        }
    }

    public static void Register(AirfieldGeometry geom)
    {
        if (geom == null) return;
        All.RemoveAll(g => g == null || (!string.IsNullOrEmpty(geom.Id) && g.Id == geom.Id) || (geom.HostSite != null && g.HostSite == geom.HostSite));
        All.Add(geom);
    }

    public static void Unregister(AirfieldGeometry geom)
    {
        if (geom != null) All.Remove(geom);
    }

    public static void ClearAll() => All.Clear();

    /// <summary>Builds a complete, reusable <see cref="AirfieldGeometry"/> from runway threshold endpoints and optional apron flank direction.</summary>
    public static AirfieldGeometry CreateFromRunway(
        string id,
        string name,
        int side,
        Vector3 runwayStart,
        Vector3 runwayEnd,
        float deckY,
        Vector3? apronSideHint = null,
        float runwayWidthM = 58.8f)
    {
        Vector3 flatDelta = (runwayEnd - runwayStart) with { Y = 0f };
        float len = flatDelta.Length();
        if (len < 60f)
        {
            flatDelta = new Vector3(0f, 0f, -480f);
            len = 480f;
        }
        Vector3 fwd = flatDelta / len;
        Vector3 right = new(-fwd.Z, 0f, fwd.X);
        Vector3 apronDir = apronSideHint.HasValue && apronSideHint.Value.LengthSquared() > 0.01f
            ? (apronSideHint.Value with { Y = 0f }).Normalized()
            : right;
        // Ensure apronDir is strictly perpendicular to runway
        float sideSign = apronDir.Dot(right) >= 0f ? 1f : -1f;
        apronDir = right * sideSign;

        Vector3 start = new(runwayStart.X, deckY, runwayStart.Z);
        Vector3 end = new(runwayEnd.X, deckY, runwayEnd.Z);
        Vector3 center = (start + end) * 0.5f;
        float hdg = Aircraft.HeadingOf(fwd);

        float halfLen = len * 0.5f;
        float depSpurOffset = Mathf.Min(halfLen - 45f, Mathf.Max(halfLen * 0.72f, 90f));
        float exitSpurOffset = Mathf.Min(halfLen - 45f, Mathf.Max(halfLen * 0.72f, 90f));
        float apronDist = 80f;
        float holdDist = runwayWidthM * 0.5f + 16f;

        var geom = new AirfieldGeometry
        {
            Id = string.IsNullOrEmpty(id) ? $"rwy_{name}" : id,
            Name = string.IsNullOrEmpty(name) ? "Airfield" : name,
            Side = side,
            RunwayStart = start,
            RunwayEnd = end,
            RunwayCenter = center,
            RunwayLengthM = len,
            RunwayWidthM = runwayWidthM,
            RunwayHeadingDeg = hdg,
            DeckElevationY = deckY,
            RunwayForward = fwd,
            RunwayRight = right,
            ApronSideDir = apronDir,
            ApronCenter = center + apronDir * apronDist,
            DepartureSpurRunwayPos = center - fwd * depSpurOffset,
            DepartureSpurApronPos = center - fwd * depSpurOffset + apronDir * apronDist,
            HoldShortPos = center - fwd * depSpurOffset + apronDir * holdDist,
            ExitSpurRunwayPos = center + fwd * exitSpurOffset,
            ExitSpurApronPos = center + fwd * exitSpurOffset + apronDir * apronDist,
        };

        // Default crew wander points along apron/hangar edge (safely off runway)
        for (int i = -2; i <= 2; i++)
        {
            geom.CrewWanderPoints.Add(geom.ApronCenter + fwd * (i * 38f) + apronDir * 14f);
            geom.CrewWanderPoints.Add(geom.ApronCenter + fwd * (i * 38f) - apronDir * 12f);
        }

        return geom;
    }

    /// <summary>Populates default hangar and outdoor bomber tarmac slots when custom building coordinates aren't supplied.</summary>
    public void EnsureDefaultParkingSlots()
    {
        float apronFacingHdg = Aircraft.HeadingOf(-ApronSideDir);

        if (HangarSlots.Count == 0)
        {
            float[] offsets = { -68f, -14f, 14f, 68f };
            for (int i = 0; i < offsets.Length; i++)
            {
                Vector3 bay = ApronCenter + RunwayForward * offsets[i] + ApronSideDir * 36f;
                Vector3 exit = ApronCenter + RunwayForward * offsets[i] + ApronSideDir * 4f;
                HangarSlots.Add(new AirfieldParkingSlot
                {
                    Index = i,
                    IsOutdoorTarmac = false,
                    Label = $"Hangar Bay {i + 1}",
                    ParkedPos = bay,
                    ApronExitPos = exit,
                    FacingHeadingDeg = apronFacingHdg,
                });
            }
        }

        if (TarmacSlots.Count == 0)
        {
            // Orderly outdoor bomber tarmac row alongside the apron flank (spaced 46 m apart for H-6 33 m wingspan)
            float startAlong = Mathf.Min(RunwayLengthM * 0.32f, 210f);
            for (int i = 0; i < 4; i++)
            {
                float along = startAlong - i * 46f;
                Vector3 parked = ApronCenter + RunwayForward * along + ApronSideDir * 24f;
                Vector3 exit = ApronCenter + RunwayForward * along - ApronSideDir * 4f;
                TarmacSlots.Add(new AirfieldParkingSlot
                {
                    Index = i,
                    IsOutdoorTarmac = true,
                    Label = $"Bomber Tarmac {i + 1}",
                    ParkedPos = parked,
                    ApronExitPos = exit,
                    FacingHeadingDeg = apronFacingHdg,
                });
            }
        }
    }

    public AirfieldParkingSlot AllocateSlotFor(SquadronEntry entry)
    {
        if (entry == null) return null;
        EnsureDefaultParkingSlots();

        var pool = entry.ParksOnOutdoorTarmac ? TarmacSlots : HangarSlots;
        // Return already-assigned slot if present
        foreach (var s in pool)
            if (s.AssignedEntryId == entry.Id) return s;

        foreach (var s in pool)
        {
            if (string.IsNullOrEmpty(s.AssignedEntryId))
            {
                s.AssignedEntryId = entry.Id;
                return s;
            }
        }

        // Fallback to the other pool if primary is full
        var alt = entry.ParksOnOutdoorTarmac ? HangarSlots : TarmacSlots;
        foreach (var s in alt)
        {
            if (string.IsNullOrEmpty(s.AssignedEntryId))
            {
                s.AssignedEntryId = entry.Id;
                return s;
            }
        }
        return pool.Count > 0 ? pool[0] : null;
    }

    public AirfieldParkingSlot FindSlotFor(string entryId)
    {
        if (string.IsNullOrEmpty(entryId)) return null;
        foreach (var s in HangarSlots)
            if (s.AssignedEntryId == entryId) return s;
        foreach (var s in TarmacSlots)
            if (s.AssignedEntryId == entryId) return s;
        return null;
    }

    /// <summary>Returns true if world XZ point lies inside the runway strip (expanded by <paramref name="marginM"/>).</summary>
    public bool IsOnRunwayXZ(Vector2 worldXZ, float marginM = 0f)
    {
        Vector3 rel = new(worldXZ.X - RunwayCenter.X, 0f, worldXZ.Y - RunwayCenter.Z);
        float along = rel.Dot(RunwayForward);
        float across = rel.Dot(RunwayRight);
        return MathF.Abs(along) <= RunwayLengthM * 0.5f + marginM
            && MathF.Abs(across) <= RunwayWidthM * 0.5f + marginM;
    }

    /// <summary>Returns signed distance along runway from center (-halfLen = start threshold, +halfLen = departure end).</summary>
    public float AlongRunwayM(Vector3 worldPos)
    {
        Vector3 rel = (worldPos - RunwayCenter) with { Y = 0f };
        return rel.Dot(RunwayForward);
    }

    /// <summary>Returns lateral distance from runway centerline (positive along ApronSideDir).</summary>
    public float AcrossTowardApronM(Vector3 worldPos)
    {
        Vector3 rel = (worldPos - RunwayCenter) with { Y = 0f };
        return rel.Dot(ApronSideDir);
    }

    /// <summary>
    /// Picks a complete runway strip when the user clicks anywhere along it on screen
    /// (intersects camera ray with each runway's deck plane and tests its oriented bounding box).
    /// </summary>
    public static AirfieldGeometry PickAtScreenPos(Camera3D cam, Vector2 screenPos, float clickMarginM = 12f)
    {
        if (cam == null || !GodotObject.IsInstanceValid(cam) || All.Count == 0) return null;
        Vector3 rayOrigin = cam.ProjectRayOrigin(screenPos);
        Vector3 rayDir = cam.ProjectRayNormal(screenPos);

        AirfieldGeometry best = null;
        float bestDist = float.MaxValue;

        for (int i = All.Count - 1; i >= 0; i--)
        {
            var g = All[i];
            if (g == null) { All.RemoveAt(i); continue; }
            if (g.Airbase != null && !GodotObject.IsInstanceValid(g.Airbase))
            {
                All.RemoveAt(i);
                continue;
            }

            if (MathF.Abs(rayDir.Y) > 1e-4f)
            {
                float t = (g.DeckElevationY - rayOrigin.Y) / rayDir.Y;
                if (t > 0f && t < bestDist)
                {
                    Vector3 hit = rayOrigin + rayDir * t;
                    if (g.IsOnRunwayXZ(new Vector2(hit.X, hit.Z), clickMarginM))
                    {
                        bestDist = t;
                        best = g;
                    }
                }
            }
        }
        return best;
    }

    /// <summary>Returns shortest horizontal distance (m) from <paramref name="worldPos"/> to the runway centerline segment.</summary>
    public float DistanceToRunwayM(Vector3 worldPos)
    {
        Vector3 rel = (worldPos - RunwayCenter) with { Y = 0f };
        float along = Mathf.Clamp(rel.Dot(RunwayForward), -RunwayLengthM * 0.5f, RunwayLengthM * 0.5f);
        Vector3 closest = RunwayCenter + RunwayForward * along;
        return new Vector2(worldPos.X - closest.X, worldPos.Z - closest.Z).Length();
    }

    /// <summary>
    /// Dynamically registers a spawned hangar node's real <c>Park_Slot_0..2</c>, <c>Apron_Connect_Front</c>,
    /// and <c>Door_Slide_L/R</c> nodes onto this runway (works for both procedural and Map Editor hangars).
    /// </summary>
    public int RegisterHangarFromNode(Node3D hangarNode, string buildingId, float deckY, string labelPrefix = "Hangar")
    {
        if (hangarNode == null || !GodotObject.IsInstanceValid(hangarNode)) return 0;

        // Avoid duplicate registration for the same hangar building
        if (!string.IsNullOrEmpty(buildingId))
            HangarSlots.RemoveAll(s => s.HangarBuildingId == buildingId);

        var parkNodes = new List<Node3D>();
        for (int i = 0; i < 6; i++)
        {
            if (hangarNode.FindChild($"Park_Slot_{i}", true, false) is Node3D ps)
                parkNodes.Add(ps);
        }

        Vector3 apronFront = hangarNode.FindChild("Apron_Connect_Front", true, false) is Node3D ac
            ? ac.GlobalPosition with { Y = deckY }
            : (hangarNode.GlobalPosition + hangarNode.GlobalBasis.Z * 26f) with { Y = deckY };

        Vector3 hangarOutDir = (apronFront - (hangarNode.GlobalPosition with { Y = deckY }));
        if (hangarOutDir.LengthSquared() < 0.25f) hangarOutDir = -ApronSideDir;
        else hangarOutDir = hangarOutDir.Normalized();
        float facingHdg = Aircraft.HeadingOf(hangarOutDir);

        int added = 0;
        if (parkNodes.Count == 0)
        {
            var slot = new AirfieldParkingSlot
            {
                Index = HangarSlots.Count,
                IsOutdoorTarmac = false,
                Label = $"{labelPrefix} Bay 1",
                ParkedPos = hangarNode.GlobalPosition with { Y = deckY },
                ApronExitPos = apronFront,
                FacingHeadingDeg = facingHdg,
                HangarBuildingId = buildingId ?? "",
            };
            slot.BindHangarDoors(hangarNode);
            HangarSlots.Add(slot);
            return 1;
        }

        Vector3 hangarCenter = hangarNode.GlobalPosition with { Y = deckY };
        float frontDist = (apronFront - hangarCenter).Length();
        for (int i = 0; i < parkNodes.Count; i++)
        {
            Vector3 bayPos = parkNodes[i].GlobalPosition with { Y = deckY };
            // Route every bay through the hangar centerline straight out through Apron_Connect_Front so wings never clip doors
            var slot = new AirfieldParkingSlot
            {
                Index = HangarSlots.Count,
                IsOutdoorTarmac = false,
                Label = $"{labelPrefix} Bay {i + 1}",
                ParkedPos = bayPos,
                HangarCenterPos = hangarCenter,
                ApronExitPos = apronFront + hangarOutDir * 6f,
                FacingHeadingDeg = facingHdg,
                HangarBuildingId = buildingId ?? "",
            };
            slot.BindHangarDoors(hangarNode);
            HangarSlots.Add(slot);
            added++;
        }
        return added;
    }

    /// <summary>Finds which runway currently owns the given hangar building ID (or nearest matching hangar slot).</summary>
    public static AirfieldGeometry FindBoundRunwayForHangar(string buildingId, Vector3 hangarPos)
    {
        foreach (var g in All)
        {
            if (g == null) continue;
            foreach (var s in g.HangarSlots)
            {
                if (!string.IsNullOrEmpty(buildingId) && s.HangarBuildingId == buildingId)
                    return g;
                if (string.IsNullOrEmpty(buildingId) && new Vector2(s.ParkedPos.X - hangarPos.X, s.ParkedPos.Z - hangarPos.Z).Length() < 26f)
                    return g;
            }
        }
        return null;
    }

    /// <summary>Returns all active runways within <paramref name="maxDistanceM"/> of <paramref name="hangarPos"/>, sorted nearest first.</summary>
    public static List<(AirfieldGeometry Runway, float DistanceM)> FindEligibleRunways(Vector3 hangarPos, float maxDistanceM)
    {
        var list = new List<(AirfieldGeometry Runway, float DistanceM)>();
        foreach (var g in All)
        {
            if (g == null) continue;
            float d = g.DistanceToRunwayM(hangarPos);
            if (d <= maxDistanceM)
                list.Add((g, d));
        }
        list.Sort((a, b) => a.DistanceM.CompareTo(b.DistanceM));
        return list;
    }

    /// <summary>
    /// Rebinds a hangar (its parking slots and any stowed aircraft inside it) to <paramref name="targetRunway"/>,
    /// enforcing <paramref name="maxDistanceM"/> so hangars too far away cannot taxi across the island.
    /// </summary>
    public static bool RebindHangarToRunway(
        string buildingId,
        Vector3 hangarPos,
        AirfieldGeometry targetRunway,
        float maxDistanceM,
        out string reason)
    {
        if (targetRunway == null)
        {
            reason = "No target runway selected";
            return false;
        }
        float dist = targetRunway.DistanceToRunwayM(hangarPos);
        if (dist > maxDistanceM)
        {
            reason = $"Hangar too far from {targetRunway.Name} ({dist:0} m > {maxDistanceM:0} m max taxi range)";
            return false;
        }

        AirfieldGeometry oldRunway = FindBoundRunwayForHangar(buildingId, hangarPos);
        if (oldRunway == targetRunway)
        {
            reason = $"Already bound to {targetRunway.Name}";
            return true;
        }

        var movedSlots = new List<AirfieldParkingSlot>();
        if (oldRunway != null)
        {
            for (int i = oldRunway.HangarSlots.Count - 1; i >= 0; i--)
            {
                var s = oldRunway.HangarSlots[i];
                bool match = (!string.IsNullOrEmpty(buildingId) && s.HangarBuildingId == buildingId)
                    || (string.IsNullOrEmpty(buildingId) && new Vector2(s.ParkedPos.X - hangarPos.X, s.ParkedPos.Z - hangarPos.Z).Length() < 26f);
                if (match)
                {
                    movedSlots.Add(s);
                    oldRunway.HangarSlots.RemoveAt(i);
                }
            }
        }

        if (movedSlots.Count == 0)
        {
            // Hangar wasn't bound to any runway yet — create a live parking slot at its position
            movedSlots.Add(new AirfieldParkingSlot
            {
                Index = targetRunway.HangarSlots.Count,
                IsOutdoorTarmac = false,
                Label = "Rebound Hangar Bay",
                ParkedPos = hangarPos with { Y = targetRunway.DeckElevationY },
                ApronExitPos = (hangarPos + (targetRunway.RunwayCenter - hangarPos).Normalized() * 26f) with { Y = targetRunway.DeckElevationY },
                FacingHeadingDeg = Aircraft.HeadingOf(targetRunway.RunwayCenter - hangarPos),
                HangarBuildingId = buildingId ?? "",
            });
        }

        foreach (var s in movedSlots)
        {
            s.Index = targetRunway.HangarSlots.Count;
            targetRunway.HangarSlots.Add(s);

            // Transfer any stowed aircraft currently parked in this hangar slot to the new runway's AirbaseController
            if (!string.IsNullOrEmpty(s.AssignedEntryId) && oldRunway?.Airbase != null && targetRunway.Airbase != null
                && oldRunway.Airbase != targetRunway.Airbase)
            {
                var entry = oldRunway.Airbase.Roster.Find(e => e.Id == s.AssignedEntryId && e.State == AirframeState.InHangar);
                if (entry != null)
                {
                    oldRunway.Airbase.Roster.Remove(entry);
                    targetRunway.Airbase.Roster.Add(entry);
                    if (entry.LiveAircraft != null && GodotObject.IsInstanceValid(entry.LiveAircraft))
                    {
                        entry.LiveAircraft.HomeAirbase = targetRunway.Airbase;
                        entry.LiveAircraft.AirfieldOps = new AirfieldFlightOps(entry.LiveAircraft, targetRunway.Airbase, entry);
                        entry.LiveAircraft.AirfieldOps.PlaceInInitialParking(readyAtHoldShort: false);
                    }
                }
            }
        }

        reason = $"Rebound to RWY {targetRunway.RunwayDesignator} · {targetRunway.Name} ({dist:0} m)";
        return true;
    }

    /// <summary>Finds an airfield geometry whose runway contains the given world XZ point.</summary>
    public static AirfieldGeometry FindContainingRunway(Vector2 worldXZ, float marginM = 20f)
    {
        foreach (var g in All)
        {
            if (g != null && g.IsOnRunwayXZ(worldXZ, marginM))
                return g;
        }
        return null;
    }
}
