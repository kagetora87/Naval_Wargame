using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using F = NavalWargame.Weapons.Fx.Fx;

namespace NavalWargame.Weapons;

/// <summary>
/// Fires Naval Strike Missiles from a ship's NSM racks (spec section 2). Works on any model that follows the
/// naming convention: launcher X has cells X_1..N (empties at the cell mouths), rounds X_Round_N (the visible
/// missile nose, hidden once fired) and hinged covers X_Cover_N. The firing axis is round -> mouth.
///   T-5    order: salvo warning alarm on the ship (once per salvo)
///   T-1.5  cover opens (0.8 s)            T-0.1  igniter wisp
///   T+0    ignition: flame out of the front around the missile AND a backblast of fire out of the rear,
///          membrane fragments, rolling orange-brown smoke, a big warm-grey launch cloud, flash lights
///   T+0.35 missile clears the muzzle (Missile takes over)
///   T+4..  a grey cloud hangs at the muzzle and rear vent and drifts off with the wind (~30 s)
///   after: the cell stays open, empty and dark, soot ring at the lip and a soot fan on the deck behind.
/// </summary>
public partial class NsmLauncher : Node
{
    public static readonly List<NsmLauncher> All = new();
    public Ship Ship;
    public Node World;
    /// <summary>Weapon settings for missiles fired from this launcher (NSM by default, or Harpoon / Tomahawk).</summary>
    public NsmSettings WeaponSettings = NsmSettings.Default;
    /// <summary>Optional Mk 41 VLS cell prefix (e.g. "VLS_Aft_Cell_") for DDG-51 Tomahawk VLS banks.</summary>
    public string VlsCellPrefix = "";
    /// <summary>Number of Mk 41 VLS cells to bind when <see cref="VlsCellPrefix"/> is set.</summary>
    public int VlsCellCount = 0;
    public const float CanisterLength = 4.27f;
    /// <summary>Order to ignition (s): the alarm sounds on the order, the cover opens 1.5 s before ignition.</summary>
    public const float OrderToIgnition = 5f;
    private double _lastAlarm = -100.0;

    public sealed class Cell
    {
        public string Launcher;
        public int Index;
        public Node3D Mouth, Round, Cover;
        public Basis CoverRest;
        public bool Fired;
        public float Soot;
    }

    public readonly List<Cell> Cells = new();
    private readonly Dictionary<string, Decal> _deckSoot = new();

    public override void _Ready()
    {
        if (!All.Contains(this)) All.Add(this);
        Node model = Ship?.Rig?.Model;
        if (model == null) return;
        string extLauncher = WeaponSettings?.LauncherModelPath ?? "";
        if (!string.IsNullOrEmpty(extLauncher) && ResourceLoader.Exists(extLauncher) && GD.Load<PackedScene>(extLauncher) is PackedScene lps)
        {
            foreach (var (side, yawDeg) in new[] { ("NSM_S", 80f), ("NSM_P", -80f) })
            {
                if (model.FindChild(side, true, false) is not Node3D mount) continue;
                // Hide the stock NSM rack meshes under this mount and fit the Mk 141 quad canister launcher in its place
                foreach (Node ch in mount.GetChildren())
                    if (ch is Node3D n3) n3.Visible = false;
                var rack = lps.Instantiate<Node3D>();
                rack.Name = $"{side}_Mk141";
                rack.Rotation = new Vector3(0f, Mathf.DegToRad(yawDeg), 0f);
                mount.AddChild(rack);
                for (int k = 1; k <= 8; k++)
                {
                    if (rack.FindChild($"Cell_{k}", true, false) is not Node3D mouth) break;
                    var round = rack.FindChild($"Round_{k}", true, false) as Node3D;
                    var cover = rack.FindChild($"Cover_{k}", true, false) as Node3D;
                    Cells.Add(new Cell { Launcher = side, Index = k, Mouth = mouth, Round = round, Cover = cover, CoverRest = cover?.Basis ?? Basis.Identity });
                }
            }
            GD.Print($"NsmLauncher ({WeaponSettings?.ShortName ?? "Harpoon"} Mk141): {Cells.Count} cells on {Ship.Name}");
            return;
        }
        // DDG-51 / surface combatant Mk 41 VLS Tomahawk bank (e.g. VLS_Aft_Cell_01..24) with hinged armored hatches
        if (!string.IsNullOrEmpty(VlsCellPrefix) && VlsCellCount > 0)
        {
            for (int k = 1; k <= VlsCellCount; k++)
            {
                if (model.FindChild($"{VlsCellPrefix}{k:00}", true, false) is not Node3D mouth) continue;
                Node3D cover = DisplayServer.GetName() != "headless"
                    ? Sm6.Sm6VlsLauncher.AttachProceduralMk41Hatch(mouth)
                    : null;
                Cells.Add(new Cell
                {
                    Launcher = $"{VlsCellPrefix}{k:00}",
                    Index = k,
                    Mouth = mouth,
                    Round = null,
                    Cover = cover,
                    CoverRest = cover?.Basis ?? Basis.Identity,
                });
            }
            GD.Print($"NsmLauncher ({WeaponSettings?.ShortName ?? "Tomahawk"} Mk 41 VLS): {Cells.Count} cells on {Ship.Name}");
            return;
        }

        // Virginia-class Block V submarine VLS: 2x6 forward VPT + 4x7 midships VPM = 40 Tomahawks
        if (model.FindChild("VLS_Tube_1", true, false) != null)
        {
            int[] perTube = { 6, 6, 7, 7, 7, 7 };
            string[] coverNames = { "VPT_Cover_1", "VPT_Cover_2", "VPM_Cover_1", "VPM_Cover_2", "VPM_Cover_3", "VPM_Cover_4" };
            int idx = 1;
            for (int t = 0; t < 6; t++)
            {
                if (model.FindChild($"VLS_Tube_{t + 1}", true, false) is not Node3D mouth) continue;
                var cover = model.FindChild(coverNames[t], true, false) as Node3D;
                for (int k = 0; k < perTube[t]; k++)
                {
                    Cells.Add(new Cell
                    {
                        Launcher = $"VLS_Tube_{t + 1}",
                        Index = idx++,
                        Mouth = mouth,
                        Round = null,
                        Cover = cover,
                        CoverRest = cover?.Basis ?? Basis.Identity,
                    });
                }
            }
            GD.Print($"NsmLauncher ({WeaponSettings?.ShortName ?? "Tomahawk"} VLS): {Cells.Count} cells on {Ship.Name}");
            return;
        }

        // Type 054B / PLAN fixed quad box anti-ship missile launchers (YJ83_P_Muzzle_1..4, YJ83_S_Muzzle_1..4)
        if (model.FindChild("YJ83_P_Muzzle_1", true, false) != null || model.FindChild("YJ83_S_Muzzle_1", true, false) != null)
        {
            foreach (string side in new[] { "YJ83_S", "YJ83_P" })
                for (int k = 1; k <= 8; k++)
                {
                    if (model.FindChild($"{side}_Muzzle_{k}", true, false) is not Node3D mouth) break;
                    var round = model.FindChild($"{side}_Round_{k}", true, false) as Node3D;
                    var cover = model.FindChild($"{side}_Cover_{k}", true, false) as Node3D;
                    Cells.Add(new Cell { Launcher = side, Index = k, Mouth = mouth, Round = round, Cover = cover, CoverRest = cover?.Basis ?? Basis.Identity });
                }
            GD.Print($"NsmLauncher ({WeaponSettings?.ShortName ?? "YJ-83J"} quad-box): {Cells.Count} cells on {Ship.Name}");
            return;
        }

        foreach (string side in new[] { "NSM_S", "NSM_P" })
            for (int k = 1; k <= 8; k++)
            {
                if (model.FindChild($"{side}_{k}", true, false) is not Node3D mouth) break;
                var round = model.FindChild($"{side}_Round_{k}", true, false) as Node3D;
                var cover = model.FindChild($"{side}_Cover_{k}", true, false) as Node3D;
                Cells.Add(new Cell { Launcher = side, Index = k, Mouth = mouth, Round = round, Cover = cover, CoverRest = cover?.Basis ?? Basis.Identity });
            }
        GD.Print($"NsmLauncher: {Cells.Count} cells on {Ship.Name}");
    }

    public override void _ExitTree()
    {
        All.Remove(this);
    }

    private float _autoAsuwTimer = 1.2f;
    private readonly Dictionary<RadarTrack, double> _autoSalvoTimestamps = new();

    public override void _Process(double delta)
    {
        if (Ship == null || !IsInstanceValid(Ship) || Ship.Sunk || Ship is Submarine || IsTomahawk || ReadyCount <= 0)
            return;

        _autoAsuwTimer -= (float)delta;
        if (_autoAsuwTimer > 0f) return;
        _autoAsuwTimer = 1.5f;

        var cwc = Doctrine.WarfareCommanderState.ForSide(Ship.Side);
        if (cwc.AsuwWeaponsPolicy == Doctrine.RoeState.WeaponsHold) return;

        // Primary/Secondary ASuW firing unit exclusivity: only the active ASuW shooter fires automatically!
        Ship activeAsuw = cwc.ResolveActiveAsuwShooter();
        if (activeAsuw != null && activeAsuw != Ship) return;

        float maxR = (WeaponSettings ?? NsmSettings.Default).MaxRange;
        float minR = 4500f;

        foreach (var t in TrackFiles.Of(Ship.Side))
        {
            if (!cwc.CanAutoEngageSurfaceTrack(t)) continue;
            if (_autoSalvoTimestamps.TryGetValue(t, out double lastFire) && TrackFiles.Now - lastFire < 45.0)
                continue;

            Vector3 est = TrackFiles.EstimateNow(t) with { Y = 0f };
            float dist = (Ship.GlobalPosition with { Y = 0f }).DistanceTo(est);
            if (dist < minR || dist > maxR) continue;
            if (!CanFire(t).Allowed) continue;

            int wantSalvo = Mathf.Min(Doctrine.WarfareCommanderState.RecommendedAsuwSalvoSize(t), ReadyCount);
            if (wantSalvo <= 0) continue;

            var safeWps = cwc.PlanSafeAntiShipWaypoints(Ship, est);
            _autoSalvoTimestamps[t] = TrackFiles.Now;
            _ = FireAutoSalvoAsync(t, safeWps, wantSalvo);
            return;
        }
    }

    private async Task FireAutoSalvoAsync(RadarTrack track, List<Vector3> waypoints, int count)
    {
        for (int i = 0; i < count; i++)
        {
            if (!IsInstanceValid(this) || Ship == null || !IsInstanceValid(Ship) || Ship.Sunk) break;
            var cell = NextCell();
            if (cell == null) break;
            _ = Fire(cell, track, waypoints, seed: i * 17.3f);
            if (i + 1 < count)
                await ToSignal(GetTree().CreateTimer(1.4), SceneTreeTimer.SignalName.Timeout);
        }
    }

    /// <summary>Launches a staggered TLAM / land-attack salvo along safe waypoints onto a fixed shore coordinate.</summary>
    public void FireFixedSalvo(Vector3 targetPos, List<Vector3> doglegWaypoints, int count)
    {
        _ = FireFixedSalvoAsync(targetPos, doglegWaypoints, count);
    }

    private async Task FireFixedSalvoAsync(Vector3 targetPos, List<Vector3> doglegWaypoints, int count)
    {
        var route = new List<Vector3>();
        if (doglegWaypoints != null) route.AddRange(doglegWaypoints);
        route.Add(targetPos with { Y = 0f });

        Vector3 start = Ship != null ? (Ship.GlobalPosition with { Y = 0f }) : Vector3.Zero;
        Vector3 dir = ((targetPos with { Y = 0f }) - start).Normalized();
        if (dir.LengthSquared() < 1e-4f) dir = Vector3.Forward;
        float totalDist = start.DistanceTo(targetPos with { Y = 0f }) + 12000f;

        for (int i = 0; i < count; i++)
        {
            if (!IsInstanceValid(this) || Ship == null || !IsInstanceValid(Ship) || Ship.Sunk) break;
            var cell = NextCell();
            if (cell == null) break;
            _ = FireBol(cell, dir, Mathf.Max(totalDist - 15000f, 3000f), totalDist, route, seed: i * 19.7f);
            if (i + 1 < count)
                await ToSignal(GetTree().CreateTimer(1.6), SceneTreeTimer.SignalName.Timeout);
        }
    }

    public bool IsVls => Cells.Count > 0 && Cells[0].Launcher.StartsWith("VLS");
    public bool IsTomahawk => (WeaponSettings?.ShortName ?? "").Contains("Tomahawk", System.StringComparison.OrdinalIgnoreCase) || IsVls;
    public int ReadyCount
    {
        get
        {
            int n = 0;
            foreach (var c in Cells) if (!c.Fired) n++;
            return n;
        }
    }
    public int ExpendedCount => Cells.Count - ReadyCount;

    public Cell NextCell(string launcher = null)
    {
        foreach (var c in Cells)
            if (!c.Fired && (launcher == null || c.Launcher == launcher) && Ships.Hulls.DamageSystem.IsUp(Ship, c.Launcher)) return c;
        return null;
    }

    /// <summary>Reloads one expended canister or VLS tube cell (moored at Pier/Shipyard). Returns true if reloaded.</summary>
    public bool ReloadOneCell()
    {
        foreach (var c in Cells)
        {
            if (!c.Fired) continue;
            c.Fired = false;
            if (c.Round != null && IsInstanceValid(c.Round)) c.Round.Visible = true;
            if (c.Cover != null && IsInstanceValid(c.Cover))
            {
                c.Cover.Visible = true;
                c.Cover.Basis = c.CoverRest;
            }
            return true;
        }
        return false;
    }

    /// <summary>Reloads up to <paramref name="count"/> expended cells.</summary>
    public int ReloadCells(int count)
    {
        int n = 0;
        for (int i = 0; i < count; i++)
        {
            if (!ReloadOneCell()) break;
            n++;
        }
        return n;
    }

    /// <summary>Marks up to <paramref name="count"/> ready cells as expended (for logistics tests/scenarios).</summary>
    public int ExpendCells(int count)
    {
        int n = 0;
        foreach (var c in Cells)
        {
            if (n >= count) break;
            if (c.Fired) continue;
            c.Fired = true;
            if (c.Round != null && IsInstanceValid(c.Round)) c.Round.Visible = false;
            n++;
        }
        return n;
    }

    /// <summary>Firing axis (world) of a cell: vertical up for VLS tubes, +15 deg outboard for YJ-83 fixed quad boxes, else round -> mouth.</summary>
    public static Vector3 Axis(Cell c)
    {
        if (c.Launcher.StartsWith("VLS")) return Vector3.Up;
        if (c.Launcher.StartsWith("YJ83"))
        {
            // Type 054B crossed athwartships quad boxes: YJ83_P fires port (-X) at +15 deg, YJ83_S fires starboard (+X) at +15 deg
            Basis b = c.Mouth.GlobalBasis.Orthonormalized();
            float sign = c.Launcher.EndsWith("_P") ? -1f : 1f;
            float elev = Mathf.DegToRad(15f);
            Vector3 localDir = new Vector3(sign * Mathf.Cos(elev), Mathf.Sin(elev), 0f);
            return (b * localDir).Normalized();
        }
        Vector3 a = c.Round != null ? c.Mouth.GlobalPosition - c.Round.GlobalPosition : -c.Mouth.GlobalBasis.Z;
        return a.Normalized();
    }

    /// <summary>Can this launcher fire an RBL missile at <paramref name="track"/> under the current track-cueing and ROE rules?</summary>
    public LaunchCheck CanFire(RadarTrack track)
    {
        if (Ship == null || Ship.Sunk) return LaunchCheck.Deny("launcher ship sunk");
        if (NextCell() == null) return LaunchCheck.Deny("no ready cells");
        if (!Doctrine.RoeEvaluator.CanEngage(Ship, track, out string roeReason))
            return LaunchCheck.Deny(roeReason);
        return NsmGuidance.CanFireOn(WeaponSettings ?? NsmSettings.Default, track, Ship.GlobalPosition);
    }

    /// <summary>Opens the cover, then launches in RBL mode on a radar track. Returns null if denied.</summary>
    public async Task<Missile> Fire(
        Cell c,
        RadarTrack track,
        IEnumerable<Vector3> waypoints,
        float seed = 0f,
        MissileGuidanceMode? mode = null,
        MissileTerminalProfile? profile = null,
        bool? homeOnJam = null,
        float? seekerOnDistance = null)
    {
        if (c == null || c.Fired) return null;
        if (!Doctrine.RoeEvaluator.CanEngage(Ship, track, out string roeReason))
        {
            GD.Print($"NsmLauncher: launch on {track?.Name ?? "null"} denied ({roeReason})");
            return null;
        }
        var ws = WeaponSettings ?? NsmSettings.Default;
        var check = NsmGuidance.CanFireOn(ws, track, Ship.GlobalPosition);
        if (!check.Allowed)
        {
            GD.Print($"NsmLauncher: launch on {track?.Name ?? "null"} denied ({check.Reason})");
            return null;
        }
        return await FireCore(c, null, track, waypoints, seed, mode, profile, homeOnJam, seekerOnDistance, null, 0f, 0f);
    }

    /// <summary>Opens the cover, then launches in Bearing-Only Launch (BOL) mode down <paramref name="bearingDir"/>.</summary>
    public async Task<Missile> FireBol(
        Cell c,
        Vector3 bearingDir,
        float enableDistance,
        float destructRange,
        IEnumerable<Vector3> waypoints,
        float seed = 0f,
        MissileTerminalProfile? profile = null,
        bool? homeOnJam = null)
    {
        if (c == null || c.Fired) return null;
        var ws = WeaponSettings ?? NsmSettings.Default;
        if (!ws.AllowBol)
        {
            GD.Print($"NsmLauncher: BOL launch denied ({ws.ShortName} does not support BOL)");
            return null;
        }
        return await FireCore(c, null, null, waypoints, seed, MissileGuidanceMode.FireAndForget, profile, homeOnJam, null, bearingDir, enableDistance, destructRange);
    }

    /// <summary>Opens the cover, then launches (legacy direct-target overload for visual/capture tests).</summary>
    public Task<Missile> Fire(Cell c, Ship target, IEnumerable<Vector3> waypoints, float seed = 0f) =>
        FireCore(c, target, null, waypoints, seed, null, null, null, null, null, 0f, 0f);

    private async Task<Missile> FireCore(
        Cell c, Ship target, RadarTrack track, IEnumerable<Vector3> waypoints, float seed,
        MissileGuidanceMode? mode, MissileTerminalProfile? profile, bool? homeOnJam, float? seekerOnDistance,
        Vector3? bolDir, float bolEnable, float bolDestruct)
    {
        if (c == null || c.Fired) return null;
        c.Fired = true;
        // salvo warning on the order (one alarm covers every cell ordered within a few seconds), launch 5 s later
        double now = Time.GetTicksMsec() / 1000.0;
        if (now - _lastAlarm > 4.0)
        {
            _lastAlarm = now;
            Sfx.Play(Ship, Sfx.Alarm, Ship.ToLocal(c.Mouth.GlobalPosition) with { Y = 6f }, attach: true);
        }
        await Wait(OrderToIgnition - 1.5f);
        bool frangible = WeaponSettings?.FrangibleCover ?? false;
        if (frangible)
        {
            // Frangible fiberglass cap stays sealed until the missile punches through at ignition
            await Wait(1.4f);
        }
        else
        {
            // Hinged cover opens over 0.8 s, eased
            for (float t = 0f; t < 0.8f; t += (float)GetProcessDeltaTime())
            {
                SetCover(c, Mathf.SmoothStep(0f, 1f, t / 0.8f));
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            SetCover(c, 1f);
            await Wait(0.6f);
        }
        // igniter wisp from the muzzle
        Vector3 dir = Axis(c);
        Vector3 mouth = c.Mouth.GlobalPosition;
        Basis along = Explosion.BasisFromY(dir);
        F.Burst(World, new F.Spec
        {
            Amount = 6, LifeMin = 1.5f, LifeMax = 2.5f, EmitBox = new Vector3(0.2f, 0, 0), Direction = Vector3.Up, Spread = 30f, SpeedMin = 1f, SpeedMax = 2f,
            Tau = 0.8f, Wind = F.WindVelocity(), SizeStart = 0.3f, SizeEnd = 1.2f, Opacity = 0.5f, ColorStart = new Color(0.75f, 0.74f, 0.72f),
            ColorEnd = new Color(0.8f, 0.8f, 0.78f), VisibleRadius = 20f,
        }, mouth, along, "Igniter");
        await Wait(0.1f);
        return Launch(c, target, track, waypoints, seed, mode, profile, homeOnJam, seekerOnDistance, bolDir, bolEnable, bolDestruct);
    }

    private async Task Wait(float s) => await ToSignal(GetTree().CreateTimer(s, false), SceneTreeTimer.SignalName.Timeout);

    private void SetCover(Cell c, float open01)
    {
        if (c.Cover != null) c.Cover.Basis = c.CoverRest * new Basis(Vector3.Right, Mathf.DegToRad(110f * open01));
    }

    private Missile Launch(
        Cell c, Ship target, RadarTrack track, IEnumerable<Vector3> waypoints, float seed,
        MissileGuidanceMode? mode, MissileTerminalProfile? profile, bool? homeOnJam, float? seekerOnDistance,
        Vector3? bolDir, float bolEnable, float bolDestruct)
    {
        var ws = WeaponSettings ?? NsmSettings.Default;
        Vector3 dir = Axis(c);
        Vector3 mouth = c.Mouth.GlobalPosition;
        Vector3 rear = mouth - dir * CanisterLength;
        Vector3 shipVel = Ship.Forward * Ship.Speed;
        if (c.Round != null) c.Round.Visible = false;
        if ((ws.FrangibleCover) && c.Cover != null)
        {
            c.Cover.Visible = false;
            // Bursting tan fiberglass front cap fragments
            F.Burst(World, new F.Spec
            {
                Amount = 14, LifeMin = 0.6f, LifeMax = 1.2f, EmitBox = new Vector3(0.28f, 0, 0), Direction = Vector3.Up, Spread = 38f,
                SpeedMin = 14f, SpeedMax = 28f, Tau = 2f, Gravity = new Vector3(0, -9.8f, 0), SizeStart = 0.14f, SizeEnd = 0.12f, FadeIn = 0.01f, FadeOut = 0.15f,
                ColorStart = new Color(0.68f, 0.60f, 0.46f), ColorEnd = new Color(0.45f, 0.40f, 0.32f), Roundness = 0.2f, Density = 3f, Translucency = 0f,
                MinAngle = 0.0006f, VisibleRadius = 40f, EmitTime = 0f, FloorY = -0.5f,
            }, mouth, Explosion.BasisFromY(dir), "FrangibleCap");
        }

        // the missile: nose 0.2 m inside the mouth, tail (body) 3.06 m behind it
        Vector3 nose = mouth - dir * 0.2f;
        Vector3 safeUp = Mathf.Abs(dir.Dot(Vector3.Up)) > 0.98f ? Vector3.Forward : Vector3.Up;
        var m = Missile.Create(new Transform3D(Basis.LookingAt(dir, safeUp), nose - dir * 3.06f));
        m.Name = ws.ShortName;
        m.ApplySettings(ws);
        m.TubeLength = 4.08f + 0.2f;
        m.TubeFrame = c.Mouth;
        if (waypoints != null) m.Waypoints.AddRange(waypoints);
        if (bolDir is Vector3 bd)
            m.CueBol(bd, bolEnable, bolDestruct, Ship, ws);
        else if (track != null)
            m.CueFromTrack(track, Ship, mode, ws);
        else
        {
            m.Target = target;
            m.LauncherShip = Ship;
            m.LaunchSide = Ship.Side;
        }
        if (profile is MissileTerminalProfile tp && ws.AllowPopUp) m.TerminalProfile = tp;
        if (homeOnJam is bool hoj && ws.AllowHomeOnJam) m.HomeOnJam = hoj;
        if (seekerOnDistance is float sod) m.SeekerOnDistance = sod;
        m.CarrierVelocity = shipVel;
        m.Seed = seed;
        World.AddChild(m);
        var warhead = ws.Warhead;
        m.Impact = (ms, at, d, hit) => Explosion.At(World, at, d, hit ? (ms.StruckShip ?? ms.LockedShip ?? target) : null, warhead: warhead, onLand: ms.HitLand);

        Basis along = Explosion.BasisFromY(dir);
        Basis backward = Explosion.BasisFromY(-dir);
        Vector3 wind = F.WindVelocity();
        Sfx.Play(World, Sfx.Launch, mouth);

        // ---- backblast out of the rear: a rolling sheet of fire puffs, membrane fragments, brown smoke
        F.Burst(World, new F.Spec
        {
            Amount = 34, LifeMin = 0.45f, LifeMax = 1.0f, EmitBox = new Vector3(0.45f, 0, 0), Direction = Vector3.Up, Spread = 30f,
            SpeedMin = 10f, SpeedMax = 30f, Tau = 0.3f, Wind = wind, RiseStart = 2f, SizeStart = 1.8f, SizeEnd = 5.5f, GrowthPow = 2f,
            FadeIn = 0.01f, FadeOut = 0.3f, Draw = F.Draw.Fireball, Heat = 10f, HeatBias = 0.1f, VisibleRadius = 40f, EmitTime = 0.2f, FixedFps = 60,
        }, rear, backward, "BackblastFire");
        F.Burst(World, new F.Spec
        {
            Amount = 12, LifeMin = 0.6f, LifeMax = 1.2f, EmitBox = new Vector3(0.3f, 0, 0), Direction = Vector3.Up, Spread = 35f,
            SpeedMin = 20f, SpeedMax = 40f, Tau = 2f, Gravity = new Vector3(0, -9.8f, 0), SizeStart = 0.12f, SizeEnd = 0.12f, FadeIn = 0.01f, FadeOut = 0.1f,
            ColorStart = new Color(0.75f, 0.74f, 0.72f), ColorEnd = new Color(0.4f, 0.39f, 0.38f), Roundness = 0.2f, Density = 3f, Translucency = 0f,
            MinAngle = 0.0006f, VisibleRadius = 40f, EmitTime = 0f, FloorY = -0.5f,
        }, rear, backward, "Membrane");
        F.Burst(World, new F.Spec
        {
            Amount = 50, LifeMin = 8f, LifeMax = 14f, EmitBox = new Vector3(0.6f, 0, 0), Direction = Vector3.Up, Spread = 40f,
            SpeedMin = 10f, SpeedMax = 22f, Tau = 0.7f, Wind = wind, RiseStart = 1.5f, RiseEnd = 0.6f, Swirl = 0.6f,
            SizeStart = 2f, SizeEnd = 13f, SizeRand = 0.35f, GrowthPow = 3f, FadeIn = 0.03f, FadeOut = 0.5f, Opacity = 0.95f,
            ColorStart = new Color(0.5f, 0.44f, 0.36f), ColorEnd = new Color(0.66f, 0.63f, 0.58f),
            Emission = 2.5f, EmissionDecay = 0.25f, EmissionCore = 0.8f, EmissionColor = new Color(1f, 0.42f, 0.08f), Translucency = 0.25f,
            Velocity = shipVel, Inherit = 0.75f, VisibleRadius = 70f, EmitTime = 0.5f, SoftDistance = 1.5f,
        }, rear, backward, "BackblastSmoke");

        // ---- front: fire licking out around the missile and smoke exhaled from the muzzle
        F.Burst(World, new F.Spec
        {
            Amount = 8, LifeMin = 0.35f, LifeMax = 0.6f, EmitBox = new Vector3(0.3f, 0, 0), Direction = Vector3.Up, Spread = 50f,
            SpeedMin = 4f, SpeedMax = 9f, Tau = 0.3f, Wind = wind, SizeStart = 0.8f, SizeEnd = 2.2f, FadeIn = 0.01f, FadeOut = 0.4f,
            Draw = F.Draw.Fireball, Heat = 9f, HeatBias = 0.1f, VisibleRadius = 20f, EmitTime = 0.3f, FixedFps = 60,
        }, mouth, along, "MuzzleFire");

        // ---- launch cloud: warm light grey, dense, ~13 m across, lit orange underneath while the flame burns
        F.Burst(World, new F.Spec
        {
            Amount = 90, LifeMin = 9f, LifeMax = 16f, EmitBox = new Vector3(1.5f, 0, 0), Direction = Vector3.Up, Spread = 80f,
            SpeedMin = 6f, SpeedMax = 16f, Tau = 0.9f, Wind = wind, RiseStart = 1.2f, RiseEnd = 0.4f, Swirl = 0.7f,
            SizeStart = 2.5f, SizeEnd = 14f, SizeRand = 0.4f, GrowthPow = 3.5f, FadeIn = 0.04f, FadeOut = 0.5f, Opacity = 0.95f,
            ColorStart = new Color(0.68f, 0.62f, 0.52f), ColorEnd = new Color(0.72f, 0.7f, 0.66f),
            Emission = 1.6f, EmissionDecay = 0.25f, EmissionCore = 0.85f, EmissionColor = new Color(1f, 0.45f, 0.1f), Translucency = 0.4f,
            Velocity = shipVel, Inherit = 0.75f, VisibleRadius = 70f, EmitTime = 0.35f, SoftDistance = 1.5f,
        }, mouth + dir * 1.5f, along, "LaunchCloud");

        // ---- lights: front flame and rear vent
        F.Light(World, rear - dir * 1.5f, new Color(1f, 0.65f, 0.3f), 30f, 12f, 0.3f, 0.8f);

        // ---- lingering grey cloud at muzzle and rear vent: leaks for ~4 s, hangs ~20 s where it was left
        var linger = new LingeringSmoke
        {
            Follow = c.Mouth,
            Local = new[] { c.Mouth.GlobalTransform.AffineInverse() * (mouth + dir * 0.6f), c.Mouth.GlobalTransform.AffineInverse() * (rear - dir * 0.6f) },
            Delay = 1.2f,
        };
        World.AddChild(linger);

        // ---- soot: ring around the cell lip, fan on the deck behind the rack (accumulates per shot)
        c.Soot = Mathf.Min(c.Soot + 0.8f, 1f);
        var ring = new Decal
        {
            TextureAlbedo = GD.Load<Texture2D>("res://assets/effects/soot_ring.png"), Size = new Vector3(2.6f, 0.9f, 2.6f),   // peak ~0.55 m out: the lip and the neighbouring lids
            Modulate = new Color(1, 1, 1, c.Soot), UpperFade = 0.3f, LowerFade = 0.3f,
        };
        c.Mouth.AddChild(ring);
        ring.GlobalTransform = new Transform3D(Explosion.BasisFromY(dir), mouth - dir * 0.1f);
        string key = c.Launcher;
        if (!_deckSoot.TryGetValue(key, out Decal fan))
        {
            fan = new Decal
            {
                TextureAlbedo = GD.Load<Texture2D>("res://assets/effects/soot_fan.png"), Size = new Vector3(2.6f, 3f, 4.2f),
                Modulate = new Color(1, 1, 1, 0f), UpperFade = 0.2f, LowerFade = 0.4f,
            };
            c.Mouth.GetParent().AddChild(fan);
            Vector3 back = new Vector3(-dir.X, 0, -dir.Z).Normalized();
            // decal texture's +V (far end) maps to the decal's +Z: point +Z away from the rack, project down
            fan.GlobalTransform = new Transform3D(new Basis(back.Cross(Vector3.Up) * -1f, Vector3.Up, back), rear + back * 1.6f + Vector3.Down * 1.6f);
            _deckSoot[key] = fan;
        }
        fan.Modulate = new Color(1, 1, 1, Mathf.Min(fan.Modulate.A + 0.3f, 0.75f));
        return m;
    }
}

/// <summary>Grey smoke leaking from the fired canister's muzzle and rear vent, left hanging in the air.</summary>
public partial class LingeringSmoke : Node3D
{
    /// <summary>The fired cell (moves with the ship); the smoke leaks from points fixed to it.</summary>
    public Node3D Follow;
    public Vector3[] Local;
    public float Delay = 1f, Leak = 4f;
    /// <summary>Puff look (null = the heavy missile's grey launcher cloud) and seconds to keep the node after the leak.</summary>
    public F.Spec Spec;
    public float Free = 26f;
    private float _t;
    private readonly List<F.Emitter> _e = new();

    public override void _Process(double delta)
    {
        _t += (float)delta;
        if (_e.Count == 0 && _t > Delay)
        {
            foreach (Vector3 lp in Local)
            {
                var e = F.Make(Spec ?? new F.Spec
                {
                    Amount = 70, LifeMin = 16f, LifeMax = 24f, EmitBox = new Vector3(0.6f, 0, 0), Direction = Vector3.Up, Spread = 60f,
                    SpeedMin = 0.3f, SpeedMax = 0.9f, Inherit = 0.6f, Tau = 1.2f, Wind = F.WindVelocity(0.35f), RiseStart = 0.5f, RiseEnd = 0.3f, Swirl = 0.5f,
                    SizeStart = 2.5f, SizeEnd = 13f, SizeRand = 0.35f, GrowthPow = 2f, FadeIn = 0.8f, FadeOut = 0.5f, Opacity = 0.7f,
                    ColorStart = new Color(0.55f, 0.55f, 0.54f), ColorEnd = new Color(0.64f, 0.64f, 0.63f), Translucency = 0.45f,
                    VisibleRadius = 60f, SoftDistance = 1.5f, FixedFps = 20,
                }, "Linger");
                AddChild(e);
                e.GlobalPosition = Follow.GlobalTransform * lp;
                e.Emitting = true;
                _e.Add(e);
            }
        }
        if (_e.Count > 0 && IsInstanceValid(Follow))
        {
            // leak points ride with the ship; the puffs are left in the air within about a second (they used to
            // keep the ship's speed for ~15 s, so a long streak sailed along with the ship)
            for (int i = 0; i < _e.Count; i++)
            {
                _e[i].GlobalPosition = Follow.GlobalTransform * Local[i];
                _e[i].Trail((float)delta);
            }
        }
        if (_e.Count > 0)
        {
            float k = Mathf.Clamp(1f - (_t - Delay) / Leak, 0f, 1f);
            foreach (var e in _e) e.AmountRatio = Mathf.Max(k, 0.02f);
            if (_t > Delay + Leak)
            {
                foreach (var e in _e) e.Emitting = false;
                F.FreeAfter(this, Free);
                SetProcess(false);
            }
        }
    }
}
