using System;
using System.Collections.Generic;
using Godot;
using NavalWargame.Ships;

namespace NavalWargame.Weapons.Decoys;

/// <summary>
/// Launches staggered waves of One-Way Attack (OWA) saturation drones or MALD RF decoys
/// with configurable count (4–20), launch interval, azimuth fan spread, and altitude band.
/// </summary>
public partial class SwarmLauncher : Node
{
    public Node World;
    public int Side = 1;
    public Ship LauncherShip;
    public string SettingsPath = DecoyDroneSettings.OwaDronePath;

    /// <summary>Default number of drones per wave (4–20).</summary>
    public int WaveSize = 8;
    /// <summary>Stagger interval (s) between consecutive drone launches in an ordered wave.</summary>
    public float LaunchIntervalSec = 1.5f;
    /// <summary>Total horizontal azimuth spread (deg) across the wave fan.</summary>
    public float AzimuthSpreadDeg = 24f;
    /// <summary>Lower bound of the wave altitude band (m).</summary>
    public float AltitudeMinM = 35f;
    /// <summary>Upper bound of the wave altitude band (m).</summary>
    public float AltitudeMaxM = 95f;
    /// <summary>Lateral offset spacing (m) between adjacent drones in formation.</summary>
    public float LateralSpacingM = 160f;

    public int LaunchedCount { get; private set; }
    public int PendingCount => _pending.Count;
    public event Action<DecoyDrone> DroneLaunched;

    private sealed class QueuedDrone
    {
        public Vector3 SpawnPos;
        public Vector3 Dir;
        public float Altitude;
        public Ship Target;
        public List<Vector3> Waypoints;
        public string SettingsPath;
        public int Index;
    }

    private readonly Queue<QueuedDrone> _pending = new();
    private float _cooldown;

    /// <summary>
    /// Queues a staggered wave of <paramref name="count"/> drones (default <see cref="WaveSize"/>, clamped 1..20)
    /// launching every <see cref="LaunchIntervalSec"/> seconds from <paramref name="origin"/> toward <paramref name="target"/>.
    /// </summary>
    public void OrderWave(
        Vector3 origin,
        Ship target,
        int count = 0,
        IReadOnlyList<Vector3> waypoints = null,
        string settingsPathOverride = null)
    {
        int n = Mathf.Clamp(count > 0 ? count : WaveSize, 1, 20);
        string path = !string.IsNullOrEmpty(settingsPathOverride) ? settingsPathOverride : SettingsPath;
        Vector3 baseDir = ResolveBaseDirection(origin, target, waypoints);
        Vector3 right = new(-baseDir.Z, 0f, baseDir.X);

        for (int i = 0; i < n; i++)
        {
            float frac = n > 1 ? (float)i / (n - 1) - 0.5f : 0f;
            float azRad = Mathf.DegToRad(frac * AzimuthSpreadDeg);
            Vector3 dir = baseDir.Rotated(Vector3.Up, azRad).Normalized();
            float alt = Mathf.Lerp(AltitudeMinM, AltitudeMaxM, n > 1 ? ((i * 3) % n) / (float)(n - 1) : 0.5f);
            Vector3 spawnPos = new(origin.X + right.X * (frac * LateralSpacingM * Mathf.Min(n, 6) * 0.35f),
                alt,
                origin.Z + right.Z * (frac * LateralSpacingM * Mathf.Min(n, 6) * 0.35f));

            var wps = BuildFanWaypoints(spawnPos, target, azRad, waypoints);
            _pending.Enqueue(new QueuedDrone
            {
                SpawnPos = spawnPos,
                Dir = dir,
                Altitude = alt,
                Target = target,
                Waypoints = wps,
                SettingsPath = path,
                Index = LaunchedCount + _pending.Count + 1,
            });
        }
    }

    /// <summary>
    /// Spawns a full staggered wave immediately airborne in formation (staggered along-track and laterally).
    /// </summary>
    public List<DecoyDrone> SpawnWaveInFlight(
        Vector3 origin,
        Ship target,
        int count = 0,
        float alongTrackSpacingM = 220f,
        IReadOnlyList<Vector3> waypoints = null,
        string settingsPathOverride = null)
    {
        int n = Mathf.Clamp(count > 0 ? count : WaveSize, 1, 20);
        string path = !string.IsNullOrEmpty(settingsPathOverride) ? settingsPathOverride : SettingsPath;
        Vector3 baseDir = ResolveBaseDirection(origin, target, waypoints);
        Vector3 right = new(-baseDir.Z, 0f, baseDir.X);
        var list = new List<DecoyDrone>(n);

        for (int i = 0; i < n; i++)
        {
            float frac = n > 1 ? (float)i / (n - 1) - 0.5f : 0f;
            float azRad = Mathf.DegToRad(frac * AzimuthSpreadDeg);
            Vector3 dir = baseDir.Rotated(Vector3.Up, azRad).Normalized();
            float alt = Mathf.Lerp(AltitudeMinM, AltitudeMaxM, n > 1 ? ((i * 3) % n) / (float)(n - 1) : 0.5f);
            Vector3 offset = -baseDir * (i * alongTrackSpacingM) + right * (frac * LateralSpacingM * Mathf.Min(n, 6) * 0.5f);
            Vector3 spawnPos = new(origin.X + offset.X, alt, origin.Z + offset.Z);
            var wps = BuildFanWaypoints(spawnPos, target, azRad, waypoints);

            var drone = SpawnSingle(spawnPos, dir, alt, target, wps, path, LaunchedCount + 1);
            if (drone != null) list.Add(drone);
        }
        return list;
    }

    public override void _Process(double delta)
    {
        if (_pending.Count == 0) return;
        float dt = (float)delta;
        if (_cooldown > 0f) _cooldown -= dt;
        if (_cooldown > 0f) return;

        var q = _pending.Dequeue();
        SpawnSingle(q.SpawnPos, q.Dir, q.Altitude, q.Target, q.Waypoints, q.SettingsPath, q.Index);
        _cooldown = Mathf.Max(LaunchIntervalSec, 0.05f);
    }

    private DecoyDrone SpawnSingle(
        Vector3 spawnPos,
        Vector3 dir,
        float alt,
        Ship target,
        List<Vector3> waypoints,
        string path,
        int idx)
    {
        Node world = World ?? GetParent();
        if (world == null || !IsInstanceValid(world)) return null;

        var settings = DecoyDroneSettings.Load(path);
        var drone = new DecoyDrone
        {
            Name = $"{(settings.IsDecoy ? "MALD" : "OWA")}_{Side}_{idx:00}",
            SettingsPath = path,
            LaunchSide = Side,
            LauncherShip = LauncherShip,
            Target = target,
            CruiseDirection = dir,
            CruiseAltitudeOverride = settings.IsDecoy ? null : alt,
        };
        if (waypoints != null && waypoints.Count > 0)
            drone.Waypoints.AddRange(waypoints);

        world.AddChild(drone);
        drone.GlobalPosition = spawnPos;
        LaunchedCount++;
        DroneLaunched?.Invoke(drone);
        return drone;
    }

    private static Vector3 ResolveBaseDirection(Vector3 origin, Ship target, IReadOnlyList<Vector3> waypoints)
    {
        if (waypoints != null && waypoints.Count > 0)
        {
            Vector3 toWp = (waypoints[0] - origin) with { Y = 0f };
            if (toWp.LengthSquared() > 1f) return toWp.Normalized();
        }
        if (target != null && GodotObject.IsInstanceValid(target))
        {
            Vector3 toT = (target.GlobalPosition - origin) with { Y = 0f };
            if (toT.LengthSquared() > 1f) return toT.Normalized();
        }
        return Vector3.Forward;
    }

    private static List<Vector3> BuildFanWaypoints(Vector3 spawnPos, Ship target, float azRad, IReadOnlyList<Vector3> explicitWaypoints)
    {
        var list = new List<Vector3>();
        if (explicitWaypoints != null && explicitWaypoints.Count > 0)
        {
            for (int i = 0; i < explicitWaypoints.Count; i++)
                list.Add(explicitWaypoints[i]);
            return list;
        }
        if (target != null && GodotObject.IsInstanceValid(target) && Mathf.Abs(azRad) > 0.03f)
        {
            Vector3 toT = (target.GlobalPosition - spawnPos) with { Y = 0f };
            float d = toT.Length();
            if (d > 4000f)
            {
                Vector3 dogleg = spawnPos + toT.Normalized().Rotated(Vector3.Up, azRad * 0.6f) * (d * 0.45f);
                list.Add(dogleg with { Y = 0f });
            }
        }
        return list;
    }
}
