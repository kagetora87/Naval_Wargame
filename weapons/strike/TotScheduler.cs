using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Hulls;
using NavalWargame.Vehicles;
using NavalWargame.Weapons.Decoys;
using NavalWargame.Weapons.Doctrine;

namespace NavalWargame.Weapons.Strike;

/// <summary>Live missile/decoy launched as part of a numbered Fire Mission (used by NTDS overlay to draw target lines).</summary>
public sealed class ActiveMissionProjectile
{
    public Node3D Projectile;
    public int MissionNumber;
    public RadarTrack TargetTrack;
    public Vector3 IntendedTargetPoint;
    public bool Alive => Projectile != null && GodotObject.IsInstanceValid(Projectile) && Projectile.IsInsideTree();
    public Vector3 CurrentTargetPoint => TargetTrack != null ? TrackFiles.EstimateNow(TargetTrack) : IntendedTargetPoint;
}

/// <summary>
/// Manages staged ("Fire Mission 01", "Fire Mission 02", ...) and executing multi-platform
/// <see cref="TotStrikePackage"/> instances. Automatically fires each platform's launcher on its
/// scheduled second (or all simultaneously in <see cref="StrikeCoordinationMode.SimultaneousLaunch"/>),
/// honoring <see cref="RoeEvaluator.CanEngage"/> and aborting failed/sunk shooters without affecting siblings.
/// </summary>
public sealed class TotScheduler
{
    /// <summary>Global default scheduler instance shared by live tactical scenes and UI (Phase 6).</summary>
    public static TotScheduler Shared { get; } = new();

    public double Now { get; private set; }
    public readonly List<TotStrikePackage> Packages = new();
    public readonly List<ActiveMissionProjectile> ActiveProjectiles = new();

    private int _nextMissionNumber = 1;

    public IEnumerable<TotStrikePackage> StagedPackages => Packages.Where(p => p.State == StrikePackageState.Staged);
    public IEnumerable<TotStrikePackage> ExecutingPackages => Packages.Where(p => p.State == StrikePackageState.Executing);

    public event Action<TotStrikePackage> PackageChanged;
    public event Action<TotStrikePackage, ShooterOrder> OrderLaunched;
    public event Action<TotStrikePackage, ShooterOrder, string> OrderAborted;

    /// <summary>Creates and registers a new staged numbered Fire Mission.</summary>
    public TotStrikePackage CreateStagedPackage(
        RadarTrack sharedTarget = null,
        StrikeCoordinationMode mode = StrikeCoordinationMode.TimeOnTarget,
        float bufferSec = 2.0f)
    {
        var pkg = new TotStrikePackage
        {
            MissionNumber = _nextMissionNumber++,
            TargetTrack = sharedTarget,
            CoordinationMode = mode,
            BufferSec = bufferSec,
            State = StrikePackageState.Staged,
        };
        Packages.Add(pkg);
        PackageChanged?.Invoke(pkg);
        return pkg;
    }

    /// <summary>Transitions a staged Fire Mission to Executing, computes its schedule at <see cref="Now"/>, and arms all orders.</summary>
    public bool ExecutePackage(TotStrikePackage pkg)
    {
        if (pkg == null || pkg.State != StrikePackageState.Staged) return false;
        if (!pkg.Orders.Any(o => o.State == ShooterOrderState.Pending)) return false;

        pkg.ComputeSchedule(Now);
        pkg.State = StrikePackageState.Executing;
        foreach (var o in pkg.Orders)
            if (o.State == ShooterOrderState.Pending)
                o.State = ShooterOrderState.Scheduled;

        PackageChanged?.Invoke(pkg);
        return true;
    }

    public bool CancelOrder(TotStrikePackage pkg, ShooterOrder order)
    {
        if (pkg == null || !pkg.CancelOrder(order)) return false;
        if (pkg.State == StrikePackageState.Staged)
            pkg.ComputeSchedule(Now);
        PackageChanged?.Invoke(pkg);
        return true;
    }

    public void ScrapPackage(TotStrikePackage pkg)
    {
        if (pkg == null) return;
        pkg.Scrap();
        PackageChanged?.Invoke(pkg);
    }

    public void Reset()
    {
        Now = 0.0;
        Packages.Clear();
        ActiveProjectiles.Clear();
        _nextMissionNumber = 1;
    }

    /// <summary>Advances the scheduler clock by <paramref name="dt"/> seconds and fires due orders.</summary>
    public void Tick(float dt, Node world = null)
    {
        if (dt > 0f) Now += dt;

        // Prune dead projectiles
        for (int i = ActiveProjectiles.Count - 1; i >= 0; i--)
            if (!ActiveProjectiles[i].Alive)
                ActiveProjectiles.RemoveAt(i);

        for (int pIdx = 0; pIdx < Packages.Count; pIdx++)
        {
            var pkg = Packages[pIdx];
            if (pkg.State != StrikePackageState.Executing) continue;

            bool anyPending = false;
            foreach (var o in pkg.Orders)
            {
                if (o.State != ShooterOrderState.Scheduled) continue;
                if (Now + 1e-4 >= o.LaunchAtTime)
                {
                    FireOrder(pkg, o, world);
                }
                else
                {
                    anyPending = true;
                }
            }

            if (!anyPending)
            {
                pkg.State = StrikePackageState.Completed;
                PackageChanged?.Invoke(pkg);
            }
        }
    }

    private void FireOrder(TotStrikePackage pkg, ShooterOrder o, Node world)
    {
        RadarTrack track = pkg.EffectiveTrack(o);

        // 1. Validate platform availability & ROE
        if (o.Ship != null)
        {
            if (!GodotObject.IsInstanceValid(o.Ship) || o.Ship.Sunk || !o.Ship.IsInsideTree())
            {
                Abort(pkg, o, "ship sunk");
                return;
            }
            if (!o.IsDecoyPrecursor && track != null && !RoeEvaluator.CanEngage(o.Ship, track, out string roeReason))
            {
                Abort(pkg, o, roeReason);
                return;
            }
        }
        else if (o.Aircraft != null)
        {
            if (!GodotObject.IsInstanceValid(o.Aircraft) || !o.Aircraft.IsInsideTree())
            {
                Abort(pkg, o, "aircraft unavailable");
                return;
            }
        }
        else if (o.Nmesis != null)
        {
            if (!GodotObject.IsInstanceValid(o.Nmesis) || o.Nmesis.Destroyed || !o.Nmesis.IsInsideTree())
            {
                Abort(pkg, o, "NMESIS unavailable");
                return;
            }
        }
        else
        {
            Abort(pkg, o, "no platform");
            return;
        }

        // 2. MALD / OWA Decoy Precursor wave
        if (o.IsDecoyPrecursor)
        {
            Node w = world ?? o.PlatformNode?.GetParent();
            if (w == null) { Abort(pkg, o, "no world"); return; }

            int count = Mathf.Clamp(o.SalvoCount, 1, 12);
            Vector3 startPos = o.ShooterPosition;
            Vector3 aim = o.PredictedAimpoint;
            Vector3 dir = ((aim - startPos) with { Y = 0f }).LengthSquared() > 1f
                ? ((aim - startPos) with { Y = 0f }).Normalized()
                : Vector3.Forward;
            Vector3 right = dir.Cross(Vector3.Up).Normalized();
            float alt = o.DecoySettings.CruiseAltitudeM;

            for (int i = 0; i < count; i++)
            {
                float latOff = (i - (count - 1) * 0.5f) * 80f;
                Vector3 spawnAt = (startPos + right * latOff) with { Y = Mathf.Max(startPos.Y, alt) };
                var dd = new DecoyDrone
                {
                    Name = $"{o.DecoySettings.ShortName}_FM{pkg.MissionNumber}_{o.Id}_{i + 1}",
                    SettingsOverride = o.DecoySettings,
                    LaunchSide = o.Side,
                    CruiseDirection = dir,
                    Position = spawnAt,
                    GroundTargetPoint = (!o.DecoySettings.IsDecoy && track == null) ? aim : null,
                };
                if (o.Waypoints.Count > 0) dd.Waypoints.AddRange(o.Waypoints);
                else if (!dd.GroundTargetPoint.HasValue) dd.Waypoints.Add(aim with { Y = alt });
                w.AddChild(dd);
                o.LaunchedProjectiles.Add(dd);
                ActiveProjectiles.Add(new ActiveMissionProjectile
                {
                    Projectile = dd,
                    MissionNumber = pkg.MissionNumber,
                    TargetTrack = track,
                    IntendedTargetPoint = aim,
                });
            }
            o.State = ShooterOrderState.Launched;
            o.StatusReason = $"launched {count}× {o.DecoySettings.ShortName}";
            OrderLaunched?.Invoke(pkg, o);
            return;
        }

        // 3. Ship / Submarine NsmLauncher
        if (o.Ship != null)
        {
            var launcher = o.ExplicitNsmLauncher ?? FindNsmLauncher(o.Ship);
            if (launcher == null) { Abort(pkg, o, "no NSM/Harpoon launcher"); return; }
            if (!DamageSystem.IsUp(o.Ship, "Missiles")) { Abort(pkg, o, "launcher knocked out"); return; }

            int count = Mathf.Max(o.SalvoCount, 1);
            if (launcher.NextCell() == null) { Abort(pkg, o, "out of ammo"); return; }
            var wpsCopy = new List<Vector3>(o.Waypoints);
            _ = FireShipSalvoAsync(pkg, o, launcher, track, count, wpsCopy);
            o.State = ShooterOrderState.Launched;
            o.StatusReason = $"launched {count}× ({wpsCopy.Count} WPs)";
            OrderLaunched?.Invoke(pkg, o);
            return;
        }

        // 4. Aircraft P8Launcher
        if (o.Aircraft != null)
        {
            var p8 = o.ExplicitP8Launcher ?? o.Aircraft.GetNodeOrNull<P8Launcher>("P8Launcher");
            if (p8 == null || p8.ReadyCount <= 0) { Abort(pkg, o, "no air ordnance ready"); return; }
            if (track == null) { Abort(pkg, o, "no target track"); return; }
            var fm = p8.QueueRbl(track, o.SalvoCount, o.Waypoints, o.TerminalProfile, o.HomeOnJam, o.SeekerOnDistance);
            if (fm == null) { Abort(pkg, o, "P-8 launch rejected"); return; }
            o.State = ShooterOrderState.Launched;
            o.StatusReason = $"queued {fm.RemainingRounds}× AGM-84D";
            OrderLaunched?.Invoke(pkg, o);
            return;
        }

        // 5. NMESIS Ground Launcher
        if (o.Nmesis != null)
        {
            if (o.Nmesis.ReadyCount <= 0) { Abort(pkg, o, "out of ammo"); return; }
            bool ok = o.Nmesis.QueueFireMission(track, o.SalvoCount, o.Waypoints, o.SeekerOnDistance,
                profile: o.TerminalProfile ?? MissileTerminalProfile.SeaSkim);
            if (!ok) { Abort(pkg, o, o.Nmesis.LastAlert ?? "NMESIS launch denied"); return; }
            o.State = ShooterOrderState.Launched;
            o.StatusReason = $"queued {o.SalvoCount}× NSM";
            OrderLaunched?.Invoke(pkg, o);
        }
    }

    private async Task FireShipSalvoAsync(TotStrikePackage pkg, ShooterOrder o, NsmLauncher launcher, RadarTrack track, int count, List<Vector3> wps)
    {
        for (int i = 0; i < count; i++)
        {
            if (launcher == null || !GodotObject.IsInstanceValid(launcher) || launcher.Ship == null || launcher.Ship.Sunk) break;
            var cell = launcher.NextCell();
            if (cell == null) break;
            Task<Missile> task = track != null
                ? launcher.Fire(cell, track, wps, seed: (i + 1) * 0.23f, mode: o.GuidanceMode, profile: o.TerminalProfile, homeOnJam: o.HomeOnJam, seekerOnDistance: o.SeekerOnDistance)
                : null;
            if (task != null)
                _ = TrackShipMissileAsync(pkg, o, track, task);
            if (i + 1 < count && launcher.GetTree() is SceneTree st)
                await launcher.ToSignal(st.CreateTimer(0.6f, false), SceneTreeTimer.SignalName.Timeout);
        }
    }

    private async Task TrackShipMissileAsync(TotStrikePackage pkg, ShooterOrder o, RadarTrack track, Task<Missile> fireTask)
    {
        var m = await fireTask;
        if (m == null || !GodotObject.IsInstanceValid(m)) return;
        o.LaunchedProjectiles.Add(m);
        ActiveProjectiles.Add(new ActiveMissionProjectile
        {
            Projectile = m,
            MissionNumber = pkg.MissionNumber,
            TargetTrack = track,
            IntendedTargetPoint = o.PredictedAimpoint,
        });
    }

    private void Abort(TotStrikePackage pkg, ShooterOrder o, string reason)
    {
        o.State = ShooterOrderState.Aborted;
        o.StatusReason = reason;
        OrderAborted?.Invoke(pkg, o, reason);
    }

    private static NsmLauncher FindNsmLauncher(Ship ship)
    {
        foreach (Node ch in ship.GetChildren())
            if (ch is NsmLauncher nl) return nl;
        Node parent = ship.GetParent();
        if (parent != null)
            foreach (Node ch in parent.GetChildren())
                if (ch is NsmLauncher nl && nl.Ship == ship) return nl;
        return null;
    }
}
