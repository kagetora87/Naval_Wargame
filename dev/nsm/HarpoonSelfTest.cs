using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;
using NavalWargame.Ui.Tactical;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Ew;
using NavalWargame.World;

namespace NavalWargame.Dev.Nsm;

/// <summary>
/// Headless check of Harpoon active-radar seeker, EW jamming &amp; Home-On-Jam, chaff susceptibility, EmittingRadar hook,
/// BOL launch, Pop-Up terminal dive, max 8 waypoints, and all-ship physical hull collision (including friendlies):
/// `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --harpoon-selftest`.
/// </summary>
public static class HarpoonSelfTest
{
    private static int _fails;
    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    private const string Lcs2Radar = "res://sensors/radar/classes/lcs2_radar.tres";
    private const string WarshipRadar = "res://sensors/radar/classes/placeholder_warship_radar.tres";
    private const string BoatRadar = "res://sensors/radar/classes/small_boat_radar.tres";
    private const string Lcs2Vision = "res://ships/vision/classes/lcs2_vision.tres";
    private const string WarshipVision = "res://ships/vision/classes/placeholder_warship_vision.tres";
    private const string BoatVision = "res://ships/vision/classes/small_boat_vision.tres";

    private static readonly Vector3 Off = new(1_000_000f, 0f, 0f);

    private static async Task WaitGame(SceneTree tree, float gameSeconds)
    {
        double t = 0;
        ulong guard = Time.GetTicksMsec() + 30000;
        while (t < gameSeconds && Time.GetTicksMsec() < guard)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            t += tree.Root.GetProcessDeltaTime();
        }
    }

    private static Ship MakeShip(Node root, string name, int side, Vector3 pos, float length, string radarPath, string visionPath)
    {
        var sh = new Ship
        {
            Name = name, Side = side, Position = pos, HeadingDeg = 0f, Speed = 0f,
            Length = length, Beam = length * 0.16f, Draft = 4.5f,
            RadarPath = radarPath, VisionPath = visionPath,
        };
        root.AddChild(sh);
        return sh;
    }

    public static async void Run(SceneTree tree)
    {
        var cond = (ConditionsSettings)ConditionsSettings.Load().Duplicate();
        cond.SeaStateFromWind = false; cond.SeaState = 2; cond.TimeOfDay = 12f; cond.HoursPerMinute = 0f;
        cond.WeatherFile = "res://world/conditions/weather/clear.tres";
        Conditions.Use(cond);
        RadarModel.Rng.Seed = 20261204;

        if (tree.CurrentScene != null) tree.CurrentScene.ProcessMode = Node.ProcessModeEnum.Disabled;
        foreach (var r in ShipRadar.All.ToArray()) r.ProcessMode = Node.ProcessModeEnum.Disabled;
        var root = new Node3D { Name = "HarpoonTestRoot", Position = Off };
        tree.Root.AddChild(root);
        Engine.TimeScale = 8.0;

        try
        {
            var hp = NsmSettings.Harpoon;
            var nsm = NsmSettings.Default;
            Check(hp.ResourcePath == "res://weapons/harpoon_settings.tres", "harpoon_settings.tres loads");
            Check(hp.SeekerKind == MissileSeekerKind.ActiveRadar && hp.SeekerType == "ActiveRadar" && hp.GuidanceMode == MissileGuidanceMode.FireAndForget,
                "Harpoon is ActiveRadar + FireAndForget");
            Check(hp.Warhead != null && hp.Warhead.ExplosionUnits > nsm.Warhead.ExplosionUnits,
                $"Harpoon warhead ({hp.Warhead?.ExplosionUnits:0.#}) heavier than NSM ({nsm.Warhead?.ExplosionUnits:0.#})");

            // Chaff affects Harpoon (ActiveRadar) and NOT NSM (IIR)
            var chaff = ChaffSettings.Default;
            bool chaffHitsHarpoon = chaff.AffectedSeekerTypes.Any(a => string.Equals(a, hp.SeekerType, StringComparison.OrdinalIgnoreCase));
            bool chaffHitsNsm = chaff.AffectedSeekerTypes.Any(a => string.Equals(a, nsm.SeekerType, StringComparison.OrdinalIgnoreCase));
            Check(chaffHitsHarpoon && !chaffHitsNsm, "chaff affects Harpoon (ActiveRadar) and not NSM (IIR)");

            // Active radar RCS scaling & strongest-return pairing
            var blue = MakeShip(root, "BlueHarpoon", 0, Vector3.Zero, 127f, Lcs2Radar, Lcs2Vision);
            var boat = MakeShip(root, "RedBoat", 1, new Vector3(0, 0, -9000f), 25f, BoatRadar, BoatVision);
            var cruiser = MakeShip(root, "RedCruiser", 1, new Vector3(600f, 0, -11000f), 160f, WarshipRadar, WarshipVision);
            await WaitGame(tree, 0.2f);

            float rBoat = NsmGuidance.SeekerEffectiveRange(hp, hp.SeekerRange, 8f, boat, Off + new Vector3(0, 8f, -1000f), blue);
            float rCruiser = NsmGuidance.SeekerEffectiveRange(hp, hp.SeekerRange, 8f, cruiser, Off + new Vector3(0, 8f, -1000f), blue);
            Check(rCruiser > rBoat * 1.5f, $"active radar sees 1000 m² cruiser further than 8 m² boat ({rCruiser / 1000f:0.0} km vs {rBoat / 1000f:0.0} km)");

            var picked = NsmGuidance.SelectTarget(hp, Off + new Vector3(0, 8f, -1000f), Vector3.Forward, hp.SeekerRange, hp.SeekerConeWidth,
                boat.GlobalPosition, TrackSize.Unknown, 0, blue, false, out _, out _);
            Check(picked == cruiser, $"Harpoon active radar locks strongest return ({picked?.Name ?? "none"}) over closer small boat");

            // RadarSeeker jamming + Home-On-Jam (on vs off)
            var jammer = new Jammer { SettingsPath = "res://weapons/ew/jammers/reference_jammer.tres", Active = true };
            cruiser.AddChild(jammer);
            float rJammed = NsmGuidance.SeekerEffectiveRange(hp, hp.SeekerRange, 8f, cruiser, Off + new Vector3(0, 8f, -1000f), blue);
            Check(rJammed < rCruiser * 0.85f, $"RadarSeeker jammer shrinks Harpoon seeker range ({rCruiser / 1000f:0.0} km -> {rJammed / 1000f:0.0} km)");

            // Put missile beyond jammed active range (18 km from cruiser) so active lock is denied: HOJ off = null, HOJ on = locks cruiser via HOJ!
            Vector3 farPos = cruiser.GlobalPosition + new Vector3(0, 8f, 18000f);
            var noHoj = NsmGuidance.SelectTarget(hp, farPos, Vector3.Forward, hp.SeekerRange, hp.SeekerConeWidth,
                cruiser.GlobalPosition, TrackSize.Unknown, 0, blue, homeOnJam: false, out _, out bool hojFlagOff);
            var withHoj = NsmGuidance.SelectTarget(hp, farPos, Vector3.Forward, hp.SeekerRange, hp.SeekerConeWidth,
                cruiser.GlobalPosition, TrackSize.Unknown, 0, blue, homeOnJam: true, out _, out bool hojFlagOn);
            Check(noHoj == null && !hojFlagOff, "outside jammed burn-through with HOJ off: no lock");
            Check(withHoj == cruiser && hojFlagOn, "outside jammed burn-through with HOJ on: locks jammer ship via Home-On-Jam");
            jammer.QueueFree();
            boat.QueueFree();

            // BOL flight + Pop-Up dive + EmittingRadar hook
            await WaitGame(tree, 0.2f);
            var mBol = Missile.CreateInFlight(Off + new Vector3(0, 8f, -500f), Vector3.Forward, 290f);
            mBol.CueBol(Vector3.Forward, 2000f, 30000f, blue, hp);
            mBol.TerminalProfile = MissileTerminalProfile.PopUp;
            bool sawEmit = false, bolHit = false;
            float maxAlt = 0f;
            Ship bolStruck = null;
            mBol.Impact = (ms, at, dir, hit) => { bolHit = hit; bolStruck = ms.StruckShip ?? ms.LockedShip; };
            root.AddChild(mBol);

            float elapsed = 0f;
            while (GodotObject.IsInstanceValid(mBol) && elapsed < 70f)
            {
                if (mBol.EmittingRadar) sawEmit = true;
                maxAlt = Mathf.Max(maxAlt, mBol.GlobalPosition.Y);
                await WaitGame(tree, 0.2f);
                elapsed += 0.2f;
            }
            Check(sawEmit, "Harpoon sets EmittingRadar=true once active radar seeker turns on");
            Check(maxAlt > 45f, $"Pop-Up terminal profile climbed to {maxAlt:0} m before diving");
            Check(bolHit && bolStruck == cruiser, $"BOL Harpoon acquired and hit {bolStruck?.Name ?? "none"}");

            // All-ship physical hull collision: friendly ship blocking the flight line gets struck!
            var blocker = MakeShip(root, "BlueBlocker", 0, new Vector3(0, 0, -2500f), 140f, Lcs2Radar, Lcs2Vision);
            await WaitGame(tree, 0.2f);
            var mBlock = Missile.CreateInFlight(Off + new Vector3(0, 5f, -500f), Vector3.Forward, 290f);
            mBlock.CueBol(Vector3.Forward, 15000f, 30000f, blue, hp); // seeker stays OFF; flies straight through blocker's hull!
            bool blockHit = false;
            Ship blockStruck = null;
            mBlock.Impact = (ms, at, dir, hit) => { blockHit = hit; blockStruck = ms.StruckShip; };
            root.AddChild(mBlock);

            elapsed = 0f;
            while (GodotObject.IsInstanceValid(mBlock) && elapsed < 25f)
            {
                await WaitGame(tree, 0.2f);
                elapsed += 0.2f;
            }
            Check(blockHit && blockStruck == blocker, $"missile physically struck blocking friendly ship ({blockStruck?.Name ?? "none"}) instead of ghosting through");
            blocker.QueueFree();

            // Solid terrain impact: island ridge at z = -2000..-3500 stops missile at its exterior leading edge
            TerrainWorld.GroundHeightOverride = p => p.Y <= -2000f && p.Y >= -3500f ? 80f : -10f;
            var mLand = Missile.CreateInFlight(Off + new Vector3(0, 8f, -500f), Vector3.Forward, 290f);
            mLand.CueBol(Vector3.Forward, 15000f, 30000f, blue, hp);
            bool hitLand = false;
            Vector3 landAt = Vector3.Zero;
            mLand.Impact = (ms, at, dir, hit) => { hitLand = ms.HitLand; landAt = at; };
            root.AddChild(mLand);

            elapsed = 0f;
            while (GodotObject.IsInstanceValid(mLand) && elapsed < 25f)
            {
                await WaitGame(tree, 0.2f);
                elapsed += 0.2f;
            }
            TerrainWorld.GroundHeightOverride = null;
            Check(hitLand && Mathf.Abs(landAt.Z - (-2000f)) < 15f,
                $"missile impacted solid island exterior at z={landAt.Z:0} m (expected -2000 m, HitLand={hitLand})");

            // Max 8 waypoints enforcement
            var planner = new FireMissionPlanner();
            root.AddChild(planner);
            for (int i = 0; i < 12; i++) planner.AddWaypoint(new Vector3(i * 100f, 0, -1000f));
            Check(planner.Waypoints.Count == FireMissionPlanner.MaxWaypoints, $"FireMissionPlanner enforces max {FireMissionPlanner.MaxWaypoints} waypoints (got {planner.Waypoints.Count})");

            // Short-range (4.4 km) ship-launched Mk 141 Harpoon RBL shot (exact OceanTest LCS_Harpoon -> NsmTarget geometry!)
            var lcsH = new Ship
            {
                Name = "LCS_Harp4km", Side = 0, ModelPath = "res://assets/ships/lcs2/lcs2.gltf",
                HullClassPath = "res://ships/hulls/lcs2/lcs2_hull.tres", Length = 127.4f, Beam = 22f, Speed = 11f,
                Position = Off + new Vector3(0, 0, 0),
            };
            var tgt4k = new Ship
            {
                Name = "Target_4km", Side = 1, ModelPath = "res://assets/ships/lcs2/lcs2.gltf",
                HullClassPath = "res://ships/hulls/lcs2/lcs2_hull.tres", Length = 127.4f, Beam = 22f, Speed = 5f,
                HeadingDeg = 150f, Position = Off + new Vector3(-4400f, 0, -900f),
            };
            root.AddChild(lcsH);
            root.AddChild(tgt4k);
            await WaitGame(tree, 0.2f);
            if (tgt4k.GetNodeOrNull<Weapons.Nulka.NulkaLauncher>("NulkaLauncher") is { } nl4) nl4.Enabled = false;
            var ln4 = new NsmLauncher { Name = "HarpoonLauncher", Ship = lcsH, World = root, WeaponSettings = hp };
            root.AddChild(ln4);
            await WaitGame(tree, 0.2f);

            var tr4 = new RadarTrack
            {
                Number = 44, Side = 0, State = TrackState.Firm, Category = TrackCategory.Surface,
                Quality = 0.95f, Position = tgt4k.GlobalPosition, Velocity = tgt4k.Forward * tgt4k.Speed,
                Error = 50f, LastUpdate = TrackFiles.Now,
            };
            var m4Task = ln4.Fire(ln4.NextCell(), tr4, Array.Empty<Vector3>(), seed: 0.23f,
                mode: MissileGuidanceMode.FireAndForget, profile: MissileTerminalProfile.SeaSkim, homeOnJam: true, seekerOnDistance: 3000f);
            Missile m4 = null;
            float t4 = 0f;
            float minAlt4 = 999f;
            bool hit4 = false;
            while (t4 < 35f)
            {
                if (m4 == null && m4Task.IsCompletedSuccessfully) m4 = m4Task.Result;
                if (m4 != null)
                {
                    if (m4.StruckShip == tgt4k) { hit4 = true; break; }
                    if (!GodotObject.IsInstanceValid(m4) || !m4.IsInsideTree()) break;
                    minAlt4 = Mathf.Min(minAlt4, m4.GlobalPosition.Y);
                    if (Mathf.FloorToInt(t4) != Mathf.FloorToInt(t4 - 0.2f))
                        GD.Print($"  [4.4km Harp] t={m4.T:0.0} phase={m4.Phase} alt={m4.GlobalPosition.Y:0.0}m dist={m4.GlobalPosition.DistanceTo(tgt4k.GlobalPosition):0}m seeker={m4.SeekerActive} lock={m4.LockedShip?.Name ?? "none"} passed={m4.PassedExpected}");
                }
                await WaitGame(tree, 0.2f);
                t4 += 0.2f;
            }
            Check(hit4 && minAlt4 < 12f, $"4.4 km Mk 141 Harpoon descended to sea-skim (minAlt={minAlt4:0.0} m) and HIT moving target (hit={hit4})");
            tgt4k.QueueFree();
            await WaitGame(tree, 0.2f);

            // Also verify 4.4 km Mk 141 Harpoon in Pop-Up terminal profile hits moving target without overflying
            var tgt4kPop = new Ship
            {
                Name = "Target_4kmPop", Side = 1, ModelPath = "res://assets/ships/lcs2/lcs2.gltf",
                HullClassPath = "res://ships/hulls/lcs2/lcs2_hull.tres", Length = 127.4f, Beam = 22f, Speed = 5f,
                HeadingDeg = 150f, Position = Off + new Vector3(-4400f, 0, -900f),
            };
            root.AddChild(tgt4kPop);
            await WaitGame(tree, 0.2f);
            if (tgt4kPop.GetNodeOrNull<Weapons.Nulka.NulkaLauncher>("NulkaLauncher") is { } nl4p) nl4p.Enabled = false;
            var tr4p = new RadarTrack
            {
                Number = 45, Side = 0, State = TrackState.Firm, Category = TrackCategory.Surface,
                Quality = 0.95f, Position = tgt4kPop.GlobalPosition, Velocity = tgt4kPop.Forward * tgt4kPop.Speed,
                Error = 50f, LastUpdate = TrackFiles.Now,
            };
            var m4pTask = ln4.Fire(ln4.NextCell(), tr4p, Array.Empty<Vector3>(), seed: 0.46f,
                mode: MissileGuidanceMode.FireAndForget, profile: MissileTerminalProfile.PopUp, homeOnJam: true, seekerOnDistance: 3000f);
            Missile m4p = null;
            float t4p = 0f;
            bool hit4p = false;
            while (t4p < 35f)
            {
                if (m4p == null && m4pTask.IsCompletedSuccessfully) m4p = m4pTask.Result;
                if (m4p != null)
                {
                    if (m4p.StruckShip == tgt4kPop) { hit4p = true; break; }
                    if (!GodotObject.IsInstanceValid(m4p) || !m4p.IsInsideTree()) break;
                }
                await WaitGame(tree, 0.2f);
                t4p += 0.2f;
            }
            Check(hit4p, $"4.4 km Mk 141 Pop-Up Harpoon struck moving target without overflying (hit={hit4p})");
        }
        catch (Exception e) { GD.Print("  FAIL exception: " + e); _fails++; }
        finally
        {
            TerrainWorld.GroundHeightOverride = null;
            root.QueueFree();
            TrackFiles.Clear();
            Conditions.Use(null);
            Engine.TimeScale = 1.0;
        }
        GD.Print(_fails == 0 ? "HARPOON SELFTEST PASS" : $"HARPOON SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }
}
