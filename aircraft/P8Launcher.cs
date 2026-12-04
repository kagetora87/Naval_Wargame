using System.Collections.Generic;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Weapons;

namespace NavalWargame.Aircraft;

/// <summary>
/// Manages the 4 underwing AGM-84D Harpoon stations (<c>Pylon_1..4</c>, <c>Round_1..4</c>) on a P-8A Poseidon.
/// Queues fire missions onto <see cref="Aircraft"/> so the aircraft first manoeuvres onto a clean firing heading,
/// then releases air-launched Harpoons (<see cref="Missile.CreateInFlight"/>) that glide down to sea-skim cruise.
/// </summary>
public partial class P8Launcher : Node
{
    public Aircraft Aircraft;
    public Node World;
    public NsmSettings WeaponSettings = NsmSettings.Harpoon;

    public sealed class Pylon
    {
        public int Index;
        public Node3D DropPoint;
        public Node3D RoundMesh;
        public Vector3 FallbackLocalOffset;
        public bool Fired;
    }

    public readonly List<Pylon> Pylons = new();
    public int MaxCells => Pylons.Count;

    public int ReadyCount
    {
        get
        {
            int n = 0;
            foreach (var p in Pylons) if (!p.Fired) n++;
            return n;
        }
    }

    private static readonly Vector3[] FallbackOffsets =
    {
        new(-7.60f, -1.30f, -0.70f),
        new(+7.60f, -1.30f, -0.70f),
        new(-9.60f, -1.12f, +0.25f),
        new(+9.60f, -1.12f, +0.25f),
    };

    public override void _Ready()
    {
        Node model = Aircraft?.Model;
        for (int i = 1; i <= 4; i++)
        {
            var drop = model?.FindChild($"Pylon_{i}", true, false) as Node3D;
            var round = model?.FindChild($"Round_{i}", true, false) as Node3D;
            Pylons.Add(new Pylon
            {
                Index = i,
                DropPoint = drop,
                RoundMesh = round,
                FallbackLocalOffset = FallbackOffsets[i - 1],
            });
        }
    }

    public Pylon NextPylon()
    {
        foreach (var p in Pylons)
            if (!p.Fired) return p;
        return null;
    }

    public LaunchCheck CanFire(RadarTrack track)
    {
        if (Aircraft == null || !IsInstanceValid(Aircraft)) return LaunchCheck.Deny("no aircraft");
        if (ReadyCount <= 0) return LaunchCheck.Deny("no Harpoons remaining");
        return NsmGuidance.CanFireOn(WeaponSettings ?? NsmSettings.Harpoon, track, Aircraft.GlobalPosition);
    }

    /// <summary>Queues an RBL Harpoon fire mission; P-8 manoeuvres onto firing heading first.</summary>
    public PendingAirFireMission QueueRbl(
        RadarTrack track,
        int salvoCount,
        IEnumerable<Vector3> waypoints,
        MissileTerminalProfile? profile = null,
        bool? homeOnJam = null,
        float? seekerOnDistance = null)
    {
        int count = Mathf.Clamp(salvoCount, 1, ReadyCount);
        if (count <= 0 || Aircraft == null) return null;
        var fm = new PendingAirFireMission
        {
            LaunchMode = MissileLaunchMode.Rbl,
            Track = track,
            TerminalProfile = profile,
            HomeOnJam = homeOnJam,
            SeekerOnDistance = seekerOnDistance,
            RemainingRounds = count,
        };
        if (waypoints != null) fm.Waypoints.AddRange(waypoints);
        Aircraft.QueueFireMission(fm);
        return fm;
    }

    /// <summary>Queues a BOL Harpoon fire mission; P-8 manoeuvres onto firing heading first.</summary>
    public PendingAirFireMission QueueBol(
        Vector3 bearingDir,
        float enableDistance,
        float destructRange,
        int salvoCount,
        IEnumerable<Vector3> waypoints,
        MissileTerminalProfile? profile = null,
        bool? homeOnJam = null)
    {
        int count = Mathf.Clamp(salvoCount, 1, ReadyCount);
        if (count <= 0 || Aircraft == null) return null;
        var fm = new PendingAirFireMission
        {
            LaunchMode = MissileLaunchMode.Bol,
            BolDirection = bearingDir,
            BolEnableDistance = enableDistance,
            BolDestructRange = destructRange,
            TerminalProfile = profile,
            HomeOnJam = homeOnJam,
            RemainingRounds = count,
        };
        if (waypoints != null) fm.Waypoints.AddRange(waypoints);
        Aircraft.QueueFireMission(fm);
        return fm;
    }

    /// <summary>Releases one air-launched AGM-84D Harpoon from the next ready wing pylon.</summary>
    internal Missile ReleaseRound(PendingAirFireMission fm)
    {
        var p = NextPylon();
        if (p == null || Aircraft == null) return null;
        p.Fired = true;
        if (p.RoundMesh != null && IsInstanceValid(p.RoundMesh))
            p.RoundMesh.Visible = false;

        var ws = WeaponSettings ?? NsmSettings.Harpoon;
        Vector3 dropPos = p.DropPoint != null && IsInstanceValid(p.DropPoint)
            ? p.DropPoint.GlobalPosition
            : Aircraft.GlobalTransform * p.FallbackLocalOffset;
        Vector3 dropDir = (Aircraft.Forward + Vector3.Down * 0.14f).Normalized();

        var m = Missile.CreateInFlight(dropPos, dropDir, Mathf.Max(Aircraft.Speed, 190f));
        m.Name = "AGM-84D";
        m.ApplySettings(ws);
        m.LaunchSide = Aircraft.Side;

        if (fm.LaunchMode == MissileLaunchMode.Bol)
            m.CueBol(fm.BolDirection, fm.BolEnableDistance, fm.BolDestructRange, null, ws);
        else
            m.CueFromTrack(fm.Track, null, MissileGuidanceMode.FireAndForget, ws);
        m.LaunchSide = Aircraft.Side;

        if (fm.TerminalProfile is MissileTerminalProfile tp && ws.AllowPopUp) m.TerminalProfile = tp;
        if (fm.HomeOnJam is bool hoj && ws.AllowHomeOnJam) m.HomeOnJam = hoj;
        if (fm.SeekerOnDistance is float sod) m.SeekerOnDistance = sod;
        if (fm.Waypoints.Count > 0) m.Waypoints.AddRange(fm.Waypoints);
        m.Seed = p.Index * 0.27f;

        Node world = World ?? Aircraft.GetParent();
        world.AddChild(m);
        var warhead = ws.Warhead;
        m.Impact = (ms, at, d, hit) => Explosion.At(world, at, d, hit ? (ms.StruckShip ?? ms.LockedShip) : null, warhead: warhead, onLand: ms.HitLand);
        GD.Print($"P8Launcher: {Aircraft.Name} dropped AGM-84D from Pylon_{p.Index} ({ReadyCount}/{MaxCells} left)");
        return m;
    }
}
