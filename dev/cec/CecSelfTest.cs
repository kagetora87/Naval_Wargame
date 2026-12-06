using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Link;
using NavalWargame.Sensors.Radar;
using NavalWargame.Ships;
using NavalWargame.Ships.Vision;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Ew;
using NavalWargame.Weapons.Sm6;
using NavalWargame.World;

namespace NavalWargame.Dev.Cec;

/// <summary>
/// Headless verification for Kill-Web Phase 1 (CEC / NIFC-CA engage-on-remote, fire-control channel
/// saturation, superstructure blind arcs, and jammed fleet deconfliction):
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --cec-selftest`
///   `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --cec-fill`
/// </summary>
public static class CecSelfTest
{
    private static int _fails;

    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    private const string DdgModel = "res://assets/ships/ddg51/ddg51.gltf";
    private const string Lcs2Model = "res://assets/ships/lcs2/lcs2.gltf";
    private const string WarshipHull = "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres";
    private const string WarshipRadar = "res://sensors/radar/classes/placeholder_warship_radar.tres";
    private const string Lcs2Hull = "res://ships/hulls/lcs2/lcs2_hull.tres";
    private const string Lcs2Mob = "res://ships/mobility/lcs2_mobility.tres";
    private const string Lcs2Radar = "res://sensors/radar/classes/lcs2_radar.tres";
    private static readonly Vector3 Off = new(1_000_000f, 0f, 0f);

    private sealed class MockThreat : IThreat
    {
        public Vector3 ThreatPosition { get; set; }
        public Vector3 ThreatVelocity { get; set; }
        public Ship ThreatTarget { get; set; }
        public Ship ThreatLauncher { get; set; }
        public int ThreatSide { get; set; } = 1;
        public string SeekerType => "ActiveRadar";
        public bool SeekerActive => true;
        public bool SeekerSees(Vector3 point) => false;
        public bool ThreatAlive { get; set; } = true;
        public bool Destroy(Vector3 at) { ThreatAlive = false; return true; }
        public bool Seduced => false;
        public bool Seduce(IDecoy decoy) => false;
    }

    public static void Fill(SceneTree tree)
    {
        DirAccess.MakeDirRecursiveAbsolute("res://sensors/link");
        if (!ResourceLoader.Exists(CecRules.Path))
            ResourceSaver.Save(new CecRules(), CecRules.Path);
        foreach (var f in Tuning.TuningCatalog.Discover())
            if (f.Path == CecRules.Path)
                GD.Print($"fill {f.Path}: {f.Save()}");
        GameQuit.Request(tree);
    }

    public static async void Run(SceneTree tree)
    {
        var cond = (ConditionsSettings)ConditionsSettings.Load().Duplicate();
        cond.SeaStateFromWind = false;
        cond.SeaState = 2;
        cond.TimeOfDay = 12f;
        cond.HoursPerMinute = 0f;
        cond.WeatherFile = "res://world/conditions/weather/clear.tres";
        Conditions.Use(cond);

        var cecRules = CecRules.Load();
        var savedCec = (CecRules)cecRules.Duplicate();
        var link16 = Link16Rules.Load();
        bool savedRadioHz = link16.RespectRadioHorizon;
        var vision = VisionRules.Load();
        bool savedHorizon = vision.UseHorizon, savedLand = vision.LandBlocks;
        RadarModel.Rng.Seed = 20261205;

        if (tree.CurrentScene != null)
            tree.CurrentScene.ProcessMode = Node.ProcessModeEnum.Disabled;
        foreach (var r in ShipRadar.All.ToArray())
            r.ProcessMode = Node.ProcessModeEnum.Disabled;

        try
        {
            await PartA(tree, cecRules, link16);
            await PartB(tree, cecRules);
            await PartC(tree, cecRules);

            GD.Print("\n--- Readout ---");
            GD.Print($"\n[{cecRules.DisplayName}]\n{cecRules.Readout()}");
        }
        catch (Exception e)
        {
            GD.Print("  FAIL exception: " + e);
            _fails++;
        }
        finally
        {
            Restore(cecRules, savedCec);
            link16.RespectRadioHorizon = savedRadioHz;
            vision.UseHorizon = savedHorizon;
            vision.LandBlocks = savedLand;
            Sight.LandHeight = null;
            BlindArcs.ClearOverrides();
            Sm6VlsLauncher.ClearFleetState();
            FireControlChannels.ClearAll();
            Conditions.Use(null);
            TrackFiles.Clear();
            EmitterRegistry.Clear();
            Engine.TimeScale = 1.0;
        }

        GD.Print(_fails == 0 ? "CEC SELFTEST PASS" : $"CEC SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    private static void Restore(Resource target, Resource from)
    {
        foreach (var p in target.GetPropertyList())
        {
            var name = p["name"].AsStringName();
            if (((PropertyUsageFlags)p["usage"].AsInt32() & PropertyUsageFlags.Storage) != 0
                && name != "script" && name != "resource_path")
                target.Set(name, from.Get(name));
        }
    }

    private static async Task Frames(SceneTree tree, int n = 2)
    {
        for (int i = 0; i < n; i++)
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
    }

    private static async Task WaitGame(SceneTree tree, double gameSeconds)
    {
        double elapsed = 0;
        ulong guard = Time.GetTicksMsec() + 45000;
        while (elapsed < gameSeconds && Time.GetTicksMsec() < guard)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            elapsed += tree.Root.GetProcessDeltaTime();
        }
    }

    private static async Task<bool> WaitGameUntil(SceneTree tree, double maxGameSeconds, Func<bool> cond)
    {
        double elapsed = 0;
        ulong guard = Time.GetTicksMsec() + 45000;
        while (elapsed < maxGameSeconds && Time.GetTicksMsec() < guard)
        {
            if (cond()) return true;
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            elapsed += tree.Root.GetProcessDeltaTime();
        }
        return cond();
    }

    // ---------------------------------------------------------------- A: pure rules
    private static async Task PartA(SceneTree tree, CecRules cec, Link16Rules link16)
    {
        GD.Print("--- A: horizon vs CEC engage-on-remote, datalink jamming, channels & TTI queue, blind arcs ---");
        Check(cec.ResourcePath == CecRules.Path, $"cec_rules.tres loaded ({cec.ResourcePath})");
        Check(!cec.EnforceHorizonAndChannels, "CecRules.EnforceHorizonAndChannels defaults to false for backward compatibility");

        Sight.LandHeight = _ => -50f;
        var world = new Node3D { Name = "CecPartAWorld", Position = Off };
        tree.Root.AddChild(world);

        var ddgA = new Ship
        {
            Name = "DDG_A",
            Side = 0,
            HullClassPath = WarshipHull,
            RadarPath = WarshipRadar,
            Position = Vector3.Zero,
            Speed = 0f,
            HeadingDeg = 0f,
        };
        var ddgC = new Ship
        {
            Name = "DDG_C",
            Side = 0,
            HullClassPath = WarshipHull,
            RadarPath = WarshipRadar,
            Position = new Vector3(70000f, 0f, 0f),
            Speed = 0f,
            HeadingDeg = 0f,
        };
        var helo = new Helicopter
        {
            Name = "MH60R_A",
            HostShip = ddgA,
            World = world,
            Side = 0,
        };
        var p8 = new Aircraft.Aircraft
        {
            Name = "P8_A",
            Side = 0,
            World = world,
            Position = new Vector3(35000f, 850f, 0f),
        };
        world.AddChild(ddgA);
        world.AddChild(ddgC);
        world.AddChild(helo);
        world.AddChild(p8);
        await Frames(tree, 2);

        helo.LaunchImmediateAt(Off + new Vector3(0f, 150f, -5000f));
        helo.RadarEnabled = false;
        p8.RadarEnabled = false;
        p8.Link16Enabled = false;

        // 1. Sea-skimmer at 50 km: blocked without CEC, allowed via MH-60R or P-8A, blocked when jammed
        var threat50 = new MockThreat
        {
            ThreatPosition = Off + new Vector3(0f, 5f, -50000f),
            ThreatVelocity = new Vector3(0f, 0f, 290f),
            ThreatTarget = ddgA,
            ThreatSide = 1,
        };

        var rNoCec = CecNetwork.CanFireControl(ddgA, threat50);
        Check(!rNoCec.allowed && !rNoCec.viaCec && rNoCec.cueSource == null,
            $"50 km sea-skimmer blocked without CEC ({rNoCec.reason})");

        helo.RadarEnabled = true;
        var rHelo = CecNetwork.CanFireControl(ddgA, threat50);
        Check(rHelo.allowed && rHelo.viaCec && rHelo.cueSource == helo,
            $"50 km sea-skimmer allowed via airborne MH-60R CEC ({rHelo.reason})");

        helo.RadarEnabled = false;
        p8.RadarEnabled = true;
        p8.Link16Enabled = true;
        var rP8 = CecNetwork.CanFireControl(ddgA, threat50);
        Check(rP8.allowed && rP8.viaCec && rP8.cueSource == p8,
            $"50 km sea-skimmer allowed via airborne P-8A CEC ({rP8.reason})");

        // 2. 1-hop airborne relay when direct UHF radio horizon blocks ship-to-ship
        helo.Link16Enabled = false;
        link16.RespectRadioHorizon = true;
        bool connectedViaRelay = CecNetwork.AreConnected(ddgA, ddgC, out Node3D relayNode, out string relayReason);
        Check(connectedViaRelay && relayNode == p8,
            $"1-hop P-8A airborne relay bridges DDGs beyond UHF horizon ({relayReason})");
        link16.RespectRadioHorizon = false;
        helo.Link16Enabled = true;

        // 3. Datalink jamming below CecMinLinkShare blocks CEC
        var dlJamSettings = new JammerSettings
        {
            DisplayName = "Test Datalink Jammer",
            Strength = 2.5f,
            Range = 150000f,
            Datalinks = true,
            SearchRadars = false,
            FireControlRadars = false,
            RadarSeekers = false,
        };
        var dlJam = new Jammer
        {
            Name = "TestDlJam",
            SettingsOverride = dlJamSettings,
            Active = true,
            Position = new Vector3(500f, 10f, -500f),
        };
        world.AddChild(dlJam);
        await Frames(tree, 1);

        float jammedShare = CecNetwork.DatalinkShareAt(ddgA, cec);
        var rJammed = CecNetwork.CanFireControl(ddgA, threat50);
        Check(jammedShare < cec.CecMinLinkShare && !rJammed.allowed,
            $"Datalink jamming drops share to {jammedShare:0.00} < {cec.CecMinLinkShare:0.00} -> CEC blocked ({rJammed.reason})");

        dlJam.QueueFree();
        await Frames(tree, 1);
        Check(CecNetwork.CanFireControl(ddgA, threat50).allowed, "Clearing datalink jammer restores 50 km CEC fire control");

        // 4. EMCON & Land masking
        var threat15 = new MockThreat
        {
            ThreatPosition = Off + new Vector3(0f, 5f, -15000f),
            ThreatVelocity = new Vector3(0f, 0f, 290f),
            ThreatTarget = ddgA,
            ThreatSide = 1,
        };
        p8.RadarEnabled = false;
        var rLocal = CecNetwork.CanFireControl(ddgA, threat15);
        Check(rLocal.allowed && !rLocal.viaCec && rLocal.cueSource == ddgA,
            $"15 km sea-skimmer held by own-ship local radar ({rLocal.reason})");

        var emcon = EmconController.For(ddgA);
        emcon.SetState(EmconState.Bravo);
        Check(!CecNetwork.CanFireControl(ddgA, threat15).allowed,
            "EMCON Bravo silences own-ship radar -> local fire control blocked");
        p8.RadarEnabled = true;
        var rBravoCec = CecNetwork.CanFireControl(ddgA, threat15);
        Check(rBravoCec.allowed && rBravoCec.viaCec && rBravoCec.cueSource == p8,
            $"EMCON Bravo still allows silent-shooter CEC via P-8A ({rBravoCec.reason})");
        emcon.SetState(EmconState.Alpha);
        Check(!CecNetwork.CanFireControl(ddgA, threat15).allowed,
            "EMCON Alpha silences Link 16 -> both local and CEC blocked");
        emcon.SetState(EmconState.Delta);

        p8.RadarEnabled = false;
        Sight.LandHeight = p => (p.Y < Off.Z - 7000f && p.Y > Off.Z - 9000f) ? 200f : -50f;
        var rLand = CecNetwork.CanFireControl(ddgA, threat15);
        Check(!rLand.allowed, $"Terrain ridge blocks local fire control ({rLand.reason})");
        p8.RadarEnabled = true;
        var rOverLand = CecNetwork.CanFireControl(ddgA, threat15);
        Check(rOverLand.allowed && rOverLand.viaCec, $"Elevated P-8A clears terrain mask via CEC ({rOverLand.reason})");
        Sight.LandHeight = _ => -50f;

        // 6. FireControlChannels: saturation, ARH active-seeker freeing uplinks & illuminators, SARH illuminators, TTI queue, ripple
        var ch = new FireControlChannels(maxTerminalIlluminators: 3, maxActiveUplinks: 12, vlsRippleIntervalSec: 1.5f, terminalIllumSeconds: 10f);
        var keys = new List<object>();
        for (int i = 0; i < 12; i++)
        {
            var k = new object();
            keys.Add(k);
            bool ok = ch.TryAllocateOrQueue(k, null, 30f + i, sarhMode: false, out _, out _, ignoreRipple: true);
            if (!ok) Check(false, $"ARH uplink #{i + 1} failed unexpectedly");
        }
        Check(ch.ActiveUplinks == 12 && ch.ActiveIlluminators == 0,
            $"12 ARH midcourse launches consume 12/12 uplinks and 0/3 illuminators");

        var q45 = new object();
        var q12 = new object();
        var q28 = new object();
        bool k45 = ch.TryAllocateOrQueue(q45, null, 45f, sarhMode: false, out _, out _, ignoreRipple: true);
        bool k12 = ch.TryAllocateOrQueue(q12, null, 12f, sarhMode: false, out _, out _, ignoreRipple: true);
        bool k28 = ch.TryAllocateOrQueue(q28, null, 28f, sarhMode: false, out _, out _, ignoreRipple: true);
        var ordered = ch.GetQueuedOrderedByTti();
        Check(!k45 && !k12 && !k28 && ch.QueuedCount == 3
              && Equals(ordered[0].Key, q12) && Equals(ordered[1].Key, q28) && Equals(ordered[2].Key, q45),
            $"Channel cap saturation queues excess threats sorted by earliest TTI ({ordered[0].TimeToImpact:0}s, {ordered[1].TimeToImpact:0}s, {ordered[2].TimeToImpact:0}s)");

        ch.MarkActiveSeekerOn(keys[0]);
        Check(ch.ActiveUplinks == 11 && ch.ActiveIlluminators == 0,
            "Active-seeker terminal transition frees midcourse uplink and keeps illuminators free");
        bool poppedOk = ch.TryPopAndAllocate(out var popped, out _, out _, ignoreRipple: true);
        Check(poppedOk && Equals(popped.Key, q12),
            $"Popping saturated queue selects earliest-TTI threat first (TTI={popped.TimeToImpact:0}s)");

        var sarhCh = new FireControlChannels(maxTerminalIlluminators: 3, maxActiveUplinks: 12, vlsRippleIntervalSec: 1.5f, terminalIllumSeconds: 10f);
        var sk1 = new object(); var sk2 = new object(); var sk3 = new object(); var sk4 = new object();
        sarhCh.TryAllocateOrQueue(sk1, null, 8f, sarhMode: true, out _, out _, ignoreRipple: true);
        sarhCh.TryAllocateOrQueue(sk2, null, 9f, sarhMode: true, out _, out _, ignoreRipple: true);
        sarhCh.TryAllocateOrQueue(sk3, null, 7f, sarhMode: true, out _, out _, ignoreRipple: true);
        bool sarh4Blocked = !sarhCh.TryAllocateOrQueue(sk4, null, 5f, sarhMode: true, out _, out string sarhReason, ignoreRipple: true);
        Check(sarhCh.ActiveIlluminators == 3 && sarh4Blocked && sarhCh.QueuedCount == 1,
            $"SARH mode caps at 3 terminal illuminators and queues 4th ({sarhReason})");
        sarhCh.Release(sk1);
        Check(sarhCh.TryPopAndAllocate(out var poppedSarh, out _, out _, ignoreRipple: true) && Equals(poppedSarh.Key, sk4),
            "Releasing SARH illuminator pops queued terminal threat");

        var ripCh = new FireControlChannels(3, 12, 1.5f, 10f);
        Check(ripCh.TryAllocateOrQueue(new object(), null, 30f, false, out _, out _, ignoreRipple: false),
            "First VLS launch succeeds and starts 1.5 s ripple timer");
        Check(!ripCh.TryAllocateOrQueue(new object(), null, 30f, false, out _, out string ripReason, ignoreRipple: false),
            $"Immediate 2nd launch blocked by VLS ripple cadence ({ripReason})");
        ripCh.Step(1.55f);
        Check(ripCh.TryAllocateOrQueue(new object(), null, 30f, false, out _, out _, ignoreRipple: false),
            "Launch permitted after 1.5 s VLS ripple interval elapses");

        // 7. BlindArcs: bow-on blocks aft mount; 45 deg turn clears it; stern-on blocks forward illuminator
        Vector3 bowTarget = new(0f, 5f, -3000f);
        Vector3 sternTarget = new(0f, 5f, 3000f);
        bool aftRamBlockedBow = BlindArcs.IsMasked(0f, Vector3.Zero, "SeaRAM", bowTarget, out float relBow);
        bool aftCiwsBlockedBow = BlindArcs.IsMasked(0f, Vector3.Zero, "CIWS_Aft", bowTarget, out _);
        bool fwdCiwsClearBow = !BlindArcs.IsMasked(0f, Vector3.Zero, "CIWS_Fwd", bowTarget, out _);
        bool fwdIllumBlockedStern = BlindArcs.IsMasked(0f, Vector3.Zero, "SPG62_Fwd", sternTarget, out float relStern);
        bool aftRamClearedTurn = !BlindArcs.IsMasked(45f, Vector3.Zero, "SeaRAM", bowTarget, out float relTurn);
        bool aftCiwsClearedTurn = !BlindArcs.IsMasked(45f, Vector3.Zero, "CIWS_Aft", bowTarget, out _);
        Check(aftRamBlockedBow && aftCiwsBlockedBow && fwdCiwsClearBow && fwdIllumBlockedStern,
            $"Blind arcs mask aft mounts bow-on (rel={relBow:0}°) and forward SPG-62 stern-on (rel={relStern:0}°)");
        Check(aftRamClearedTurn && aftCiwsClearedTurn,
            $"45° ship turn clears aft superstructure blind arcs (rel={relTurn:0}°)");

        world.QueueFree();
        await Frames(tree, 2);
    }

    // ---------------------------------------------------------------- B: live DDGs + MH-60R at x8 time
    private static async Task PartB(SceneTree tree, CecRules cec)
    {
        GD.Print("--- B: live DDGs + MH-60R (x8 time): CEC OTH, Link-16 drop to horizon, jammed double-engagement ---");
        Sight.LandHeight = _ => -50f;
        Sm6VlsLauncher.ClearFleetState();
        cec.EnforceHorizonAndChannels = true;

        var world = new Node3D { Name = "CecPartBWorld", Position = Off };
        tree.Root.AddChild(world);

        var ddg1 = new Ship
        {
            Name = "DDG_Blue_1",
            Side = 0,
            ModelPath = DdgModel,
            HullClassPath = WarshipHull,
            RadarPath = WarshipRadar,
            Length = 155.3f,
            Beam = 20.1f,
            Speed = 0f,
            HeadingDeg = 0f,
            Position = Vector3.Zero,
        };
        var ddg2 = new Ship
        {
            Name = "DDG_Blue_2",
            Side = 0,
            ModelPath = DdgModel,
            HullClassPath = WarshipHull,
            RadarPath = WarshipRadar,
            Length = 155.3f,
            Beam = 20.1f,
            Speed = 0f,
            HeadingDeg = 0f,
            Position = new Vector3(10000f, 0f, 0f),
        };
        var vls1 = new Sm6VlsLauncher { Name = "Sm6Vls", Ship = ddg1, World = world, CellCount = 24 };
        var vls2 = new Sm6VlsLauncher { Name = "Sm6Vls", Ship = ddg2, World = world, CellCount = 24 };
        ddg1.AddChild(vls1);
        ddg2.AddChild(vls2);

        var helo = new Helicopter
        {
            Name = "MH60R_Picket",
            HostShip = ddg1,
            World = world,
            Side = 0,
        };

        world.AddChild(ddg1);
        world.AddChild(ddg2);
        world.AddChild(helo);
        await Frames(tree, 3);

        helo.LaunchImmediateAt(Off + new Vector3(0f, 150f, -15000f));
        helo.RadarEnabled = true;
        helo.Link16Enabled = true;
        Engine.TimeScale = 8.0;

        // 1. OTH sea-skimmer at 50 km -> engaged via CEC while helo is up
        var oth1 = Missile.CreateInFlight(Off + new Vector3(0f, 8f, -50000f), Vector3.Back, 290f);
        oth1.Name = "Red_ASCM_OTH_1";
        oth1.CruiseSpeed = 290f;
        oth1.LaunchSide = 1;
        oth1.Target = ddg1;
        oth1.SeekerOnDistance = 12000f;
        world.AddChild(oth1);

        bool engagedViaCec = await WaitGameUntil(tree, 5.0, () => vls1.Fired + vls2.Fired >= 2);
        float distAtEngage = GodotObject.IsInstanceValid(oth1) ? oth1.GlobalPosition.DistanceTo(ddg1.GlobalPosition) : 0f;
        bool cueWasCec = (vls1.Fired > 0 && vls1.LastCueViaCec) || (vls2.Fired > 0 && vls2.LastCueViaCec);
        Check(engagedViaCec && cueWasCec && distAtEngage > 35000f,
            $"OTH sea-skimmer engaged at {distAtEngage / 1000f:0.#} km via CEC (DDG1={vls1.Fired}, DDG2={vls2.Fired})");

        await ClearMissilesAsync(tree, world);
        Sm6VlsLauncher.ClearFleetState();
        int firedBeforeNoLink = vls1.Fired + vls2.Fired;

        // 2. Turn helo Link-16 OFF -> OTH 50 km sea-skimmer NOT engaged; drops to horizon-only (~22 km)
        helo.Link16Enabled = false;
        var oth2 = Missile.CreateInFlight(Off + new Vector3(0f, 8f, -50000f), Vector3.Back, 290f);
        oth2.Name = "Red_ASCM_OTH_2";
        oth2.CruiseSpeed = 290f;
        oth2.LaunchSide = 1;
        oth2.Target = ddg1;
        oth2.SeekerOnDistance = 12000f;
        world.AddChild(oth2);

        await WaitGame(tree, 4.5);
        int firedOthDark = (vls1.Fired + vls2.Fired) - firedBeforeNoLink;
        Check(firedOthDark == 0,
            $"With helo Link-16 OFF, 50 km OTH sea-skimmer is NOT engaged (fired={firedOthDark})");

        // Same dark helo posture, threat inside local radar horizon (22 km < ~32 km) -> DDG engages locally
        var horizonThreat = Missile.CreateInFlight(Off + new Vector3(0f, 8f, -22000f), Vector3.Back, 290f);
        horizonThreat.Name = "Red_ASCM_Local";
        horizonThreat.CruiseSpeed = 290f;
        horizonThreat.LaunchSide = 1;
        horizonThreat.Target = ddg1;
        horizonThreat.SeekerOnDistance = 12000f;
        world.AddChild(horizonThreat);

        bool engagedLocal = await WaitGameUntil(tree, 4.5, () => (vls1.Fired + vls2.Fired) - firedBeforeNoLink >= 2);
        bool localCueNotCec = (vls1.Fired > 0 && !vls1.LastCueViaCec) || (vls2.Fired > 0 && !vls2.LastCueViaCec);
        Check(engagedLocal && localCueNotCec,
            $"Drops to horizon-only: 22 km threat engaged by own-ship radar (total new={vls1.Fired + vls2.Fired - firedBeforeNoLink})");

        await ClearMissilesAsync(tree, world);
        Sm6VlsLauncher.ClearFleetState();

        // 3. Connected deconfliction vs Jammed double-engagement
        helo.Link16Enabled = true;
        int f1Base = vls1.Fired, f2Base = vls2.Fired;
        var singleConnected = Missile.CreateInFlight(Off + new Vector3(5000f, 8f, -20000f), Vector3.Back, 290f);
        singleConnected.Name = "Red_ASCM_Connected";
        singleConnected.CruiseSpeed = 290f;
        singleConnected.LaunchSide = 1;
        singleConnected.Target = ddg1;
        world.AddChild(singleConnected);

        await WaitGame(tree, 4.5);
        int d1Conn = vls1.Fired - f1Base;
        int d2Conn = vls2.Fired - f2Base;
        Check(d1Conn + d2Conn == 2,
            $"Connected CEC deconfliction engages single threat once (DDG1={d1Conn}, DDG2={d2Conn}, total={d1Conn + d2Conn})");

        await ClearMissilesAsync(tree, world);
        Sm6VlsLauncher.ClearFleetState();

        // Place datalink jammer between the two DDGs
        var dlJamSet = new JammerSettings { DisplayName = "PartB DL Jammer", Strength = 2.5f, Range = 60000f, Datalinks = true, SearchRadars = false, FireControlRadars = false, RadarSeekers = false };
        var jammer = new Jammer
        {
            Name = "RedStandoffDatalinkJammer",
            SettingsOverride = dlJamSet,
            Active = true,
            Position = new Vector3(5000f, 15f, 0f),
        };
        world.AddChild(jammer);
        await Frames(tree, 2);

        Check(!CecNetwork.AreConnected(ddg1, ddg2), "Datalink jammer disconnects DDG1 and DDG2 CEC link");

        int f1JamBase = vls1.Fired, f2JamBase = vls2.Fired;
        var singleJammed = Missile.CreateInFlight(Off + new Vector3(5000f, 8f, -20000f), Vector3.Back, 290f);
        singleJammed.Name = "Red_ASCM_Jammed";
        singleJammed.CruiseSpeed = 290f;
        singleJammed.LaunchSide = 1;
        singleJammed.Target = ddg1;
        world.AddChild(singleJammed);

        bool doubleEngaged = await WaitGameUntil(tree, 5.0, () => (vls1.Fired - f1JamBase) >= 2 && (vls2.Fired - f2JamBase) >= 2);
        int d1Jam = vls1.Fired - f1JamBase;
        int d2Jam = vls2.Fired - f2JamBase;
        Check(doubleEngaged && d1Jam >= 2 && d2Jam >= 2,
            $"Jammed CEC partitions _fleetCommitted: both DDGs double-engage single threat (DDG1={d1Jam}, DDG2={d2Jam})");

        await ClearMissilesAsync(tree, world);
        jammer.QueueFree();
        await Frames(tree, 1);
        world.QueueFree();
        await Frames(tree, 2);
    }

    // ---------------------------------------------------------------- C: opt-in integration (compat, blind-arc turn, live channels)
    private static async Task PartC(SceneTree tree, CecRules cec)
    {
        GD.Print("--- C: opt-in integration (EnforceHorizonAndChannels=false compat + live SeaRAM blind-arc turn) ---");
        Sight.LandHeight = _ => -50f;
        Sm6VlsLauncher.ClearFleetState();
        Engine.TimeScale = 8.0;

        var world = new Node3D { Name = "CecPartCWorld", Position = Off };
        tree.Root.AddChild(world);

        // 1. Backward compatibility when EnforceHorizonAndChannels == false
        cec.EnforceHorizonAndChannels = false;
        var ddgLegacy = new Ship
        {
            Name = "DDG_Legacy",
            Side = 0,
            ModelPath = DdgModel,
            HullClassPath = WarshipHull,
            RadarPath = WarshipRadar,
            Speed = 0f,
            HeadingDeg = 0f,
            Position = Vector3.Zero,
        };
        var vlsLegacy = new Sm6VlsLauncher { Name = "Sm6Vls", Ship = ddgLegacy, World = world, CellCount = 24 };
        ddgLegacy.AddChild(vlsLegacy);
        world.AddChild(ddgLegacy);
        await Frames(tree, 2);

        var othLegacy = Missile.CreateInFlight(Off + new Vector3(0f, 8f, -50000f), Vector3.Back, 290f);
        othLegacy.LaunchSide = 1;
        othLegacy.Target = ddgLegacy;
        world.AddChild(othLegacy);
        bool legacyEngaged = await WaitGameUntil(tree, 3.0, () => vlsLegacy.Fired >= 1);
        Check(legacyEngaged, $"EnforceHorizonAndChannels=false preserves legacy omniscient SM-6 engagement (fired={vlsLegacy.Fired})");

        await ClearMissilesAsync(tree, world);
        Sm6VlsLauncher.ClearFleetState();

        // 2. Live SeaRAM blind-arc masking bow-on & unmasking on 45 deg ship turn
        cec.EnforceHorizonAndChannels = true;
        var lcs = new Ship
        {
            Name = "LCS_BlindArc",
            Side = 0,
            ModelPath = Lcs2Model,
            HullClassPath = Lcs2Hull,
            MobilityPath = Lcs2Mob,
            RadarPath = Lcs2Radar,
            Length = 127.4f,
            Beam = 22f,
            Speed = 22f,
            TargetSpeed = 22f,
            HeadingDeg = 0f,
            Position = new Vector3(25000f, 0f, 0f),
        };
        world.AddChild(lcs);
        var ram = new PointDefenceLauncher { Name = "SeaRAM_PD", Ship = lcs, World = world, Mount = "SeaRAM", MaxRange = 5000f };
        world.AddChild(ram);
        await Frames(tree, 3);

        var bowThreat = Missile.CreateInFlight(Off + new Vector3(25000f, 8f, -4800f), Vector3.Back, 110f);
        bowThreat.Name = "Red_BowThreat";
        bowThreat.CruiseSpeed = 110f;
        bowThreat.LaunchSide = 1;
        bowThreat.Target = lcs;
        world.AddChild(bowThreat);

        await WaitGame(tree, 2.0);
        int ramFiredBow = ram.Fired;
        Check(ramFiredBow == 0, $"Bow-on threat masked from aft SeaRAM by forward superstructure blind arc (fired={ramFiredBow})");

        // Order 45 deg turn to unmask aft SeaRAM
        lcs.OrderHeading(45f);
        bool turned = await WaitGameUntil(tree, 25.0, () => lcs.CurrentHeadingDeg >= 40f);
        bool ramUnmaskedAndFired = await WaitGameUntil(tree, 6.0, () => ram.Fired > 0);
        Check(turned && ramUnmaskedAndFired,
            $"After 45° turn (hdg={lcs.CurrentHeadingDeg:0.#}°), SeaRAM unmasked and fired (fired={ram.Fired})");

        // 3. Live CiwsMount (CIWS_Aft) blind-arc bow mask & unmask on 45 deg heading change
        var ddgCiws = new Ship
        {
            Name = "DDG_CiwsBlind",
            Side = 0,
            ModelPath = DdgModel,
            HullClassPath = WarshipHull,
            RadarPath = WarshipRadar,
            Speed = 0f,
            HeadingDeg = 0f,
            Position = new Vector3(45000f, 0f, 0f),
        };
        world.AddChild(ddgCiws);
        var ciwsAft = new Weapons.Ciws.CiwsMount
        {
            Name = "CiwsAft",
            Ship = ddgCiws,
            World = world,
            MountNodeName = "CIWS_Aft",
            RestBearingDeg = 180f,
            MaxTrainHalfArcDeg = 150f,
        };
        ddgCiws.AddChild(ciwsAft);
        await Frames(tree, 3);

        var ciwsThreat = Missile.CreateInFlight(Off + new Vector3(45000f, 8f, -1500f), Vector3.Back, 60f);
        ciwsThreat.Name = "Red_CiwsBow";
        ciwsThreat.CruiseSpeed = 60f;
        ciwsThreat.LaunchSide = 1;
        ciwsThreat.Target = ddgCiws;
        world.AddChild(ciwsThreat);

        await WaitGame(tree, 0.8);
        Check(!ciwsAft.TrackingLocalTarget && !ciwsAft.IsFiring,
            $"Bow-on threat masked from CIWS_Aft (tracking={ciwsAft.TrackingLocalTarget}, firing={ciwsAft.IsFiring})");

        ddgCiws.HeadingDeg = 45f;
        ddgCiws.Rotation = new Vector3(0f, -Mathf.DegToRad(45f), 0f);
        bool ciwsUnmasked = await WaitGameUntil(tree, 3.0, () => ciwsAft.TrackingLocalTarget && ciwsAft.IsFiring);
        Check(ciwsUnmasked, $"After 45° ship yaw, CIWS_Aft unmasks and fires (tracking={ciwsAft.TrackingLocalTarget}, firing={ciwsAft.IsFiring})");

        // 4. Live Sm6VlsLauncher channel saturation & VLS ripple cadence
        await ClearMissilesAsync(tree, world);
        Sm6VlsLauncher.ClearFleetState();
        vlsLegacy.Channels.MaxActiveUplinksOverride = 2;
        var thSlow = Missile.CreateInFlight(Off + new Vector3(0f, 8f, -40000f), Vector3.Back, 200f);
        thSlow.LaunchSide = 1; thSlow.Target = ddgLegacy;
        var thFast = Missile.CreateInFlight(Off + new Vector3(1500f, 8f, -38000f), Vector3.Back, 350f);
        thFast.LaunchSide = 1; thFast.Target = ddgLegacy;
        // Cue locally via elevated helo since 38-40 km is beyond ship radar horizon
        var heloC = new Helicopter { Name = "MH60R_C", HostShip = ddgLegacy, World = world, Side = 0 };
        world.AddChild(heloC);
        await Frames(tree, 2);
        heloC.LaunchImmediateAt(Off + new Vector3(0f, 150f, -12000f));
        world.AddChild(thSlow);
        world.AddChild(thFast);

        int firedBeforeCh = vlsLegacy.Fired;
        await WaitGame(tree, 3.5);
        int firedWithCap2 = vlsLegacy.Fired - firedBeforeCh;
        Check(firedWithCap2 == 2 && vlsLegacy.Channels.ActiveUplinks == 2 && vlsLegacy.Channels.ActiveIlluminators == 0 && vlsLegacy.Channels.QueuedCount >= 1,
            $"Live VLS channel cap=2 holds at 2/2 uplinks, 0 illuminators, and queues excess (fired={firedWithCap2}, queued={vlsLegacy.Channels.QueuedCount})");
        vlsLegacy.Channels.MaxActiveUplinksOverride = null;

        await ClearMissilesAsync(tree, world);
        world.QueueFree();
        await Frames(tree, 2);
    }

    private static async Task ClearMissilesAsync(SceneTree tree, Node3D world)
    {
        foreach (Node ch in world.GetChildren())
        {
            if (ch is IThreat th) ThreatPicture.Unregister(th);
            if (ch is Missile or Sm6Missile or Interceptor)
                ch.QueueFree();
        }
        await Frames(tree, 2);
    }
}
