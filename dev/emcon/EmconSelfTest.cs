using System;
using System.Threading.Tasks;
using Godot;
using NavalWargame.Aircraft;
using NavalWargame.Sensors.Emcon;
using NavalWargame.Sensors.Link;
using NavalWargame.Sensors.Radar;
using NavalWargame.Sensors.Sonar;
using NavalWargame.Ships;
using NavalWargame.Weapons;
using NavalWargame.Weapons.Doctrine;
using NavalWargame.Weapons.Ew;
using NavalWargame.World;

namespace NavalWargame.Dev.Emcon;

/// <summary>
/// Headless check of standing EMCON states, Charlie radar blinking, sector blanking,
/// priority merging with reactive ARH EMCON, and the unified <see cref="EmitterRegistry"/>:
/// `godot --headless --path . res://dev/tuning/tuning_preview.tscn -- --emcon-selftest`.
/// `-- --emcon-fill` writes all exported EMCON rule fields into `res://sensors/emcon/emcon_rules.tres`.
/// </summary>
public static class EmconSelfTest
{
    private static int _fails;

    private static void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "  ok  " : "  FAIL")} {what}");
        if (!ok) _fails++;
    }

    private const string WarshipHull = "res://ships/hulls/placeholder_warship/placeholder_warship_hull.tres";
    private const string WarshipRadar = "res://sensors/radar/classes/placeholder_warship_radar.tres";
    private const string DdgModel = "res://assets/ships/ddg51/ddg51.gltf";

    public static void Fill(SceneTree tree)
    {
        foreach (var f in Tuning.TuningCatalog.Discover())
            if (f.Path.StartsWith("res://sensors/emcon/"))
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

        var rules = EmconRules.Load();
        var savedRules = (EmconRules)rules.Duplicate();
        RadarModel.Rng.Seed = 20261205;

        if (tree.CurrentScene != null)
            tree.CurrentScene.ProcessMode = Node.ProcessModeEnum.Disabled;
        foreach (var r in ShipRadar.All.ToArray())
            r.ProcessMode = Node.ProcessModeEnum.Disabled;

        try
        {
            PartA(rules);
            await PartB(tree);
            await PartC(tree);
            GD.Print("\n--- Readouts ---");
            GD.Print($"\n[{rules.DisplayName}]\n{rules.Readout()}");
        }
        catch (Exception e)
        {
            GD.Print("  FAIL exception: " + e);
            _fails++;
        }
        finally
        {
            foreach (var p in rules.GetPropertyList())
            {
                var name = p["name"].AsStringName();
                if (((PropertyUsageFlags)p["usage"].AsInt32() & PropertyUsageFlags.Storage) != 0
                    && name != "script" && name != "resource_path")
                    rules.Set(name, savedRules.Get(name));
            }
            Conditions.Use(null);
            Engine.TimeScale = 1.0;
            TrackFiles.Clear();
            EmitterRegistry.Clear();
        }

        GD.Print(_fails == 0 ? "EMCON SELFTEST PASS" : $"EMCON SELFTEST FAILED ({_fails})");
        GameQuit.Request(tree, _fails == 0 ? 0 : 1);
    }

    // ---------------------------------------------------------------- A: pure rules math
    private static void PartA(EmconRules rules)
    {
        GD.Print("--- A: EMCON rules matrix, blink timing, sector blanking, priority merge ---");
        Check(rules.ResourcePath == EmconRules.Path, $"emcon_rules.tres loaded ({rules.ResourcePath})");
        Check(rules.Enabled && rules.DefaultState == EmconState.Delta, "EMCON enabled and defaults to Delta for backward compatibility");

        // 1. State permissions matrix
        Check(
            rules.AllowsRadar(EmconState.Delta, ArhEmconPolicy.None, false, true)
            && rules.AllowsRadar(EmconState.Delta, ArhEmconPolicy.None, true, false)
            && rules.AllowsActiveSonar(EmconState.Delta)
            && rules.AllowsJammer(EmconState.Delta, false)
            && rules.AllowsLink16(EmconState.Delta),
            "Delta allows search radar, FC radar, active sonar, jammer, and Link 16");

        Check(
            rules.AllowsRadar(EmconState.Charlie, ArhEmconPolicy.None, false, true)
            && !rules.AllowsRadar(EmconState.Charlie, ArhEmconPolicy.None, false, false)
            && rules.AllowsRadar(EmconState.Charlie, ArhEmconPolicy.None, true, false) == rules.AllowFireControlInCharlie
            && !rules.AllowsActiveSonar(EmconState.Charlie)
            && !rules.AllowsJammer(EmconState.Charlie, false)
            && rules.AllowsJammer(EmconState.Charlie, true) == rules.AllowReactiveJammerInCharlie
            && rules.AllowsLink16(EmconState.Charlie),
            "Charlie blinks search radar, silences active sonar, keeps jammer reactive-only, allows Link 16");

        Check(
            !rules.AllowsRadar(EmconState.Bravo, ArhEmconPolicy.None, false, true)
            && !rules.AllowsRadar(EmconState.Bravo, ArhEmconPolicy.None, true, true)
            && !rules.AllowsActiveSonar(EmconState.Bravo)
            && !rules.AllowsJammer(EmconState.Bravo, true)
            && rules.AllowsLink16(EmconState.Bravo),
            "Bravo silences all radars, active sonar, and jammers while keeping Link 16");

        Check(
            !rules.AllowsRadar(EmconState.Alpha, ArhEmconPolicy.None, false, true)
            && !rules.AllowsRadar(EmconState.Alpha, ArhEmconPolicy.None, true, true)
            && !rules.AllowsActiveSonar(EmconState.Alpha)
            && !rules.AllowsJammer(EmconState.Alpha, true)
            && !rules.AllowsLink16(EmconState.Alpha),
            "Alpha enforces full electronic silence including Link 16");

        // 2. Blink duty-cycle ON/OFF timing
        Check(
            EmconRules.IsBlinkWindowOn(0.0, 4f, 12f)
            && EmconRules.IsBlinkWindowOn(3.99, 4f, 12f)
            && !EmconRules.IsBlinkWindowOn(4.0, 4f, 12f)
            && !EmconRules.IsBlinkWindowOn(15.99, 4f, 12f)
            && EmconRules.IsBlinkWindowOn(16.0, 4f, 12f)
            && EmconRules.IsBlinkWindowOn(19.5, 4f, 12f)
            && !EmconRules.IsBlinkWindowOn(20.0, 4f, 12f),
            "Charlie blink cycle (4s ON / 12s OFF) switches cleanly across multiple periods");
        Check(EmconRules.IsBlinkWindowOn(5.0, 4f, 0f) && !EmconRules.IsBlinkWindowOn(1.0, 0f, 10f),
            "Blink cycle handles continuous (off=0) and dark (on=0) boundaries");

        // 3. Sector-blanking wraparound (355° ± 15° -> [340°, 10°])
        Check(
            EmconRules.IsBearingInSector(355f, 355f, 15f)
            && EmconRules.IsBearingInSector(340f, 355f, 15f)
            && EmconRules.IsBearingInSector(0f, 355f, 15f)
            && EmconRules.IsBearingInSector(5f, 355f, 15f)
            && EmconRules.IsBearingInSector(10f, 355f, 15f)
            && !EmconRules.IsBearingInSector(339f, 355f, 15f)
            && !EmconRules.IsBearingInSector(11f, 355f, 15f)
            && !EmconRules.IsBearingInSector(175f, 355f, 15f),
            "Sector blanking wraparound 355° ± 15° blanks [340°, 10°] and leaves 339°/11°/175° clear");
        Check(
            EmconRules.IsBearingInSector(351f, 5f, 15f)
            && EmconRules.IsBearingInSector(19f, 5f, 15f)
            && !EmconRules.IsBearingInSector(349f, 5f, 15f)
            && !EmconRules.IsBearingInSector(21f, 5f, 15f)
            && !EmconRules.IsBearingInSector(355f, 355f, 0f),
            "Sector blanking wraparound 5° ± 15° and halfWidth=0 disable check");
        Check(
            Mathf.IsEqualApprox(EmconRules.BearingDeg(Vector3.Zero, new Vector3(0f, 0f, -1000f)), 0f)
            && Mathf.IsEqualApprox(EmconRules.BearingDeg(Vector3.Zero, new Vector3(1000f, 0f, 0f)), 90f)
            && Mathf.IsEqualApprox(EmconRules.BearingDeg(Vector3.Zero, new Vector3(0f, 0f, 1000f)), 180f)
            && Mathf.IsEqualApprox(EmconRules.BearingDeg(Vector3.Zero, new Vector3(-1000f, 0f, 0f)), 270f),
            "Compass bearing convention matches 0°=-Z, 90°=+X, 180°=+Z, 270°=-X");

        // 4. Priority merge with ArhEmconPolicy
        Check(
            EmconRules.MergeState(EmconState.Delta, ArhEmconPolicy.None) == EmconState.Delta
            && EmconRules.MergeState(EmconState.Delta, ArhEmconPolicy.SilenceSearchRadars) == EmconState.Charlie
            && EmconRules.MergeState(EmconState.Delta, ArhEmconPolicy.FullRadarSilence) == EmconState.Bravo
            && EmconRules.MergeState(EmconState.Charlie, ArhEmconPolicy.FullRadarSilence) == EmconState.Bravo
            && EmconRules.MergeState(EmconState.Bravo, ArhEmconPolicy.SilenceSearchRadars) == EmconState.Bravo
            && EmconRules.MergeState(EmconState.Alpha, ArhEmconPolicy.None) == EmconState.Alpha
            && EmconRules.MergeState(EmconState.Alpha, ArhEmconPolicy.FullRadarSilence) == EmconState.Alpha,
            "Priority merge picks stricter of standing EMCON and reactive ArhEmconPolicy");
        Check(
            !rules.AllowsRadar(EmconState.Delta, ArhEmconPolicy.SilenceSearchRadars, false, true)
            && rules.AllowsRadar(EmconState.Delta, ArhEmconPolicy.SilenceSearchRadars, true, true),
            "Reactive SilenceSearchRadars silences search radars even during blink-on while leaving FC radars up");
    }

    // ---------------------------------------------------------------- helpers
    private static readonly Vector3 Off = new(1_000_000f, 0f, 0f);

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

    private static int CountEmitters(Node3D owner, EmitterBand band)
    {
        var list = EmitterRegistry.Active();
        int count = 0;
        for (int i = 0; i < list.Count; i++)
            if (list[i].Owner == owner && list[i].Band == band)
                count++;
        return count;
    }

    private static bool TryGetEmitter(Node3D owner, EmitterBand band, out ActiveEmitter found)
    {
        var list = EmitterRegistry.Active();
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Owner == owner && list[i].Band == band)
            {
                found = list[i];
                return true;
            }
        }
        found = default;
        return false;
    }

    // ---------------------------------------------------------------- B: live DDG-51 state transitions, blinking, sector blanking
    private static async Task PartB(SceneTree tree)
    {
        GD.Print("--- B: live DDG-51 Delta -> Bravo -> Alpha -> Charlie + sector blanking ---");
        TrackFiles.Clear();
        EmitterRegistry.Clear();
        var world = new Node3D { Name = "EmconWorld", Position = Off };
        tree.Root.AddChild(world);

        var ddg = new Ship
        {
            Name = "DDG_Blue",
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
        var jammer = new Jammer
        {
            Name = "Jammer",
            SettingsPath = "res://weapons/ew/jammers/reference_jammer.tres",
            Active = true,
        };
        ddg.AddChild(jammer);

        // RedNorth on bearing 355° at 10 km; RedEast on bearing 90° at 10 km
        float angNorth = Mathf.DegToRad(355f);
        Vector3 northPos = new Vector3(Mathf.Sin(angNorth), 0f, -Mathf.Cos(angNorth)) * 10000f;
        var redNorth = new Ship
        {
            Name = "RedNorth",
            Side = 1,
            RadarPath = WarshipRadar,
            Length = 135f,
            Beam = 17f,
            Speed = 0f,
            Position = northPos,
        };
        var redEast = new Ship
        {
            Name = "RedEast",
            Side = 1,
            RadarPath = WarshipRadar,
            Length = 135f,
            Beam = 17f,
            Speed = 0f,
            Position = new Vector3(10000f, 0f, 0f),
        };
        world.AddChild(ddg);
        world.AddChild(redNorth);
        world.AddChild(redEast);
        await Frames(tree, 3);

        var emcon = EmconController.For(ddg);
        var radar = ddg.GetNodeOrNull<ShipRadar>("Radar");
        var sonar = ddg.GetNodeOrNull<SonarSensor>("SonarSensor");
        if (sonar != null) sonar.ActiveEnabled = true;

        Check(emcon != null && radar != null && sonar != null, "DDG-51 spawned with EmconController, ShipRadar, and SonarSensor");
        Engine.TimeScale = 8.0;

        // 1. Delta: all emitters up, radar scanning
        emcon.SetState(EmconState.Delta);
        await WaitGame(tree, 4.5);
        int scansDelta = radar.ScansOf(1);
        Check(
            CountEmitters(ddg, EmitterBand.SearchRadar) == 1
            && CountEmitters(ddg, EmitterBand.Jammer) == 1
            && CountEmitters(ddg, EmitterBand.Datalink) == 1
            && sonar.ActiveWorking
            && Link16.IsUp(ddg)
            && scansDelta >= 1,
            $"Delta: registry holds radar+jammer+Link16, active sonar on, scans={scansDelta}");

        // 2. Bravo: radar/jammer/active sonar silenced; Link-16 stays up; scans pause
        emcon.SetState(EmconState.Bravo);
        await Frames(tree, 2);
        int scansBravoStart = radar.ScansOf(1);
        Check(
            CountEmitters(ddg, EmitterBand.SearchRadar) == 0
            && CountEmitters(ddg, EmitterBand.Jammer) == 0
            && CountEmitters(ddg, EmitterBand.Datalink) == 1
            && !sonar.ActiveWorking
            && Link16.IsUp(ddg),
            "Bravo: EmitterRegistry drops radar & jammer while keeping Link 16; active sonar off");
        await WaitGame(tree, 5.0);
        Check(radar.ScansOf(1) == scansBravoStart, $"Bravo: ShipRadar.ScansOf paused ({scansBravoStart} -> {radar.ScansOf(1)})");

        // 3. Alpha: all emitters including Link-16 dropped; scans pause
        emcon.SetState(EmconState.Alpha);
        await Frames(tree, 2);
        int scansAlphaStart = radar.ScansOf(1);
        var (l16UpAlpha, l16ReasonAlpha) = Link16.StatusOf(ddg);
        Check(
            CountEmitters(ddg, EmitterBand.SearchRadar) == 0
            && CountEmitters(ddg, EmitterBand.Jammer) == 0
            && CountEmitters(ddg, EmitterBand.Datalink) == 0
            && !l16UpAlpha && l16ReasonAlpha == "EMCON",
            $"Alpha: EmitterRegistry drops radar, jammer, AND Link 16 (reason={l16ReasonAlpha})");
        await WaitGame(tree, 5.0);
        Check(radar.ScansOf(1) == scansAlphaStart, $"Alpha: ShipRadar.ScansOf paused ({scansAlphaStart} -> {radar.ScansOf(1)})");

        // 4. Charlie: blink cycle (4s ON / 6s OFF)
        emcon.BlinkOnSeconds = 4.0f;
        emcon.BlinkOffSeconds = 6.0f;
        emcon.SetState(EmconState.Charlie);
        await Frames(tree, 2);
        Check(
            emcon.IsBlinkWindowOn
            && CountEmitters(ddg, EmitterBand.SearchRadar) == 1
            && CountEmitters(ddg, EmitterBand.Jammer) == 0
            && CountEmitters(ddg, EmitterBand.Datalink) == 1
            && !sonar.ActiveWorking
            && Link16.IsUp(ddg),
            "Charlie (blink ON): search radar & Link 16 in EmitterRegistry, jammer & active sonar silent");

        await WaitGame(tree, 3.2);
        int scansAfterBlink1 = radar.ScansOf(1);
        Check(scansAfterBlink1 > scansAlphaStart, $"Charlie (blink ON): radar scanned ({scansAlphaStart} -> {scansAfterBlink1})");

        // Wait into OFF window (total elapsed ~5.0s, OFF is [4s, 10s))
        await WaitGame(tree, 1.8);
        int scansOffStart = radar.ScansOf(1);
        Check(
            !emcon.IsBlinkWindowOn
            && CountEmitters(ddg, EmitterBand.SearchRadar) == 0
            && CountEmitters(ddg, EmitterBand.Datalink) == 1,
            "Charlie (blink OFF): search radar dropped from EmitterRegistry while Link 16 stays up");

        await WaitGame(tree, 3.5);
        Check(radar.ScansOf(1) == scansOffStart, $"Charlie (blink OFF): radar paused ({scansOffStart} -> {radar.ScansOf(1)})");

        // Wait into second ON window (total elapsed > 10s)
        await WaitGame(tree, 5.2);
        int scansAfterBlink2 = radar.ScansOf(1);
        Check(
            emcon.IsBlinkWindowOn
            && CountEmitters(ddg, EmitterBand.SearchRadar) == 1
            && scansAfterBlink2 > scansOffStart,
            $"Charlie (2nd blink ON): search radar resumed scanning ({scansOffStart} -> {scansAfterBlink2})");

        // 5. Sector blanking: blank 355° ± 15° -> RedNorth (355°) hidden, RedEast (90°) tracked
        // Disable acoustic sonar during the radar sector-blanking test so passive sonar at 10 km does not populate TrackFiles.
        sonar.PassiveEnabled = false;
        sonar.ActiveEnabled = false;
        emcon.ClearBlinkOverrides();
        emcon.SetState(EmconState.Delta);
        emcon.SetSectorBlanking(355f, 15f);
        TrackFiles.Clear();
        await Frames(tree, 2);

        bool hasSectorEmitter = TryGetEmitter(ddg, EmitterBand.SearchRadar, out var secEm);
        Check(
            hasSectorEmitter
            && !secEm.RadiatesToward(redNorth.GlobalPosition)
            && secEm.RadiatesToward(redEast.GlobalPosition),
            $"Sector blanking reflected in EmitterRegistry arc (center={secEm.SectorCenterDeg:0}°, half={secEm.SectorHalfWidthDeg:0}°)");

        await WaitGame(tree, 9.0);
        var trNorthBlanked = TrackFiles.Find(0, redNorth);
        var trEastOpen = TrackFiles.Find(0, redEast);
        Check(trNorthBlanked == null, "Sector-blanked contact (355° inside 355°±15°) is NOT detected");
        Check(trEastOpen != null && trEastOpen.Live, $"Unblanked contact (090°) IS detected ({trEastOpen?.Name} {trEastOpen?.State})");

        // Remove sector blanking -> RedNorth becomes detected
        emcon.SetSectorBlanking(0f, 0f);
        await WaitGame(tree, 9.0);
        var trNorthClear = TrackFiles.Find(0, redNorth);
        Check(trNorthClear != null && trNorthClear.Live, $"After clearing sector blanking, 355° contact IS detected ({trNorthClear?.Name} {trNorthClear?.State})");

        Engine.TimeScale = 1.0;
        world.QueueFree();
        await Frames(tree, 2);
        TrackFiles.Clear();
        EmitterRegistry.Clear();
    }

    // ---------------------------------------------------------------- C: damage exclusion, reactive ARH merge, helo & missile seeker
    private static async Task PartC(SceneTree tree)
    {
        GD.Print("--- C: damaged emitters, reactive ARH EMCON merge, helo & active missile seeker ---");
        TrackFiles.Clear();
        EmitterRegistry.Clear();
        var world = new Node3D { Name = "EmconPartCWorld", Position = Off };
        tree.Root.AddChild(world);

        var ddg = new Ship
        {
            Name = "DDG_PartC",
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
        var jammer = new Jammer
        {
            Name = "Jammer",
            SettingsPath = "res://weapons/ew/jammers/reference_jammer.tres",
            Active = true,
        };
        ddg.AddChild(jammer);
        world.AddChild(ddg);
        await Frames(tree, 2);

        var emcon = EmconController.For(ddg);

        // 1. Damaged emitters MUST NOT appear in EmitterRegistry.Active()
        var sys = ddg.Damage?.State?.Systems;
        bool hasSys = sys != null && sys.ContainsKey("Radar") && sys.ContainsKey("Link16");
        Check(hasSys, "DDG damage state exposes Radar and Link16 systems");
        if (hasSys)
        {
            sys["Radar"].Down = true;
            sys["Link16"].Down = true;
            EmitterRegistry.Invalidate();
            Check(
                CountEmitters(ddg, EmitterBand.SearchRadar) == 0
                && CountEmitters(ddg, EmitterBand.Datalink) == 0,
                "Damaged radar and Link 16 are excluded from EmitterRegistry.Active()");
            sys["Radar"].Down = false;
            sys["Link16"].Down = false;
            EmitterRegistry.Invalidate();
            Check(
                CountEmitters(ddg, EmitterBand.SearchRadar) == 1
                && CountEmitters(ddg, EmitterBand.Datalink) == 1,
                "Repaired radar and Link 16 reappear in EmitterRegistry.Active()");
        }

        // 2. Reactive ARH EMCON merge & never weakening standing Bravo/Alpha when threat clears
        var doc = ShipDoctrineController.For(ddg);
        doc.Presets.Clear();
        var preset = new DoctrinePreset { Name = "EMCON Merge Test" };
        var harpoonProfile = ThreatLibrary.ById("rgm84d_harpoon");
        Check(harpoonProfile != null && harpoonProfile.IsArh, "Harpoon threat profile loaded as ARH");
        var customRule = preset.GetOrCreateCustomRule("rgm84d_harpoon", clearIfNew: true);
        customRule.EmconPolicy = ArhEmconPolicy.FullRadarSilence;
        customRule.EmconRangeNm = 25f;
        customRule.Triggers.Add(new TimelineTrigger(WeaponSystemKind.Aecm, 20f));
        doc.Presets.Add(preset);
        doc.DoctrineActive = true;

        // Spawn an incoming active-radar Harpoon targeting ddg at 8 km
        var enemyHarpoon = Missile.CreateInFlight(Off + new Vector3(0f, 8f, -8000f), Vector3.Back, 290f);
        enemyHarpoon.Name = "Harpoon_Test1";
        enemyHarpoon.ApplySettings(NsmSettings.Harpoon);
        enemyHarpoon.LaunchSide = 1;
        enemyHarpoon.Target = ddg;
        enemyHarpoon.SeekerOnDistance = 0f;
        world.AddChild(enemyHarpoon);

        emcon.SetState(EmconState.Bravo);
        Engine.TimeScale = 8.0;
        await Frames(tree, 4);

        Check(
            doc.EmconSilencedNow
            && doc.ActiveEmconState == ArhEmconPolicy.FullRadarSilence
            && doc.AecmTriggeredNow
            && emcon.EffectiveState == EmconState.Bravo
            && !jammer.Working,
            "Incoming ARH missile triggers reactive doctrine while standing Bravo keeps jammer silenced");

        // Active missile seeker must appear in EmitterRegistry
        await WaitGame(tree, 0.4);
        Check(
            enemyHarpoon.EmittingRadar && CountEmitters(enemyHarpoon, EmitterBand.ActiveSeeker) == 1,
            "Active Harpoon seeker appears in EmitterRegistry with ActiveSeeker band");

        // Threat clears -> standing Bravo MUST NOT weaken back to Delta
        enemyHarpoon.QueueFree();
        await Frames(tree, 4);
        Check(
            !doc.EmconSilencedNow
            && doc.ActiveEmconState == ArhEmconPolicy.None
            && emcon.State == EmconState.Bravo
            && emcon.EffectiveState == EmconState.Bravo
            && CountEmitters(ddg, EmitterBand.SearchRadar) == 0,
            "When ARH threat clears, standing Bravo is NEVER weakened");

        // Charlie allows reactive doctrine to turn jammer ON during threat
        emcon.SetState(EmconState.Charlie);
        var secondHarpoon = Missile.CreateInFlight(Off + new Vector3(0f, 8f, -8000f), Vector3.Back, 290f);
        secondHarpoon.Name = "Harpoon_Test2";
        secondHarpoon.ApplySettings(NsmSettings.Harpoon);
        secondHarpoon.LaunchSide = 1;
        secondHarpoon.Target = ddg;
        secondHarpoon.SeekerOnDistance = 0f;
        world.AddChild(secondHarpoon);
        await Frames(tree, 4);
        Check(
            doc.AecmTriggeredNow && jammer.Working && CountEmitters(ddg, EmitterBand.Jammer) == 1,
            "In Charlie, reactive doctrine AECM overrides jammer silence and registers in EmitterRegistry");
        secondHarpoon.QueueFree();
        await Frames(tree, 3);
        Check(
            !doc.AecmTriggeredNow && !jammer.Working && CountEmitters(ddg, EmitterBand.Jammer) == 0,
            "After threat clears in Charlie, jammer returns to silent");

        // 3. Embarked helicopter inherits HostShip EMCON and registers APS-153 when airborne
        var helo = new Helicopter
        {
            Name = "MH60R_Test",
            HostShip = ddg,
            World = world,
            Side = 0,
            RadarEnabled = true,
        };
        world.AddChild(helo);
        await Frames(tree, 2);
        emcon.SetState(EmconState.Delta);
        helo.OrderRollOutAndPrep();
        Engine.TimeScale = 16.0;
        ulong guard = Time.GetTicksMsec() + 20000;
        while (helo.State != HeloState.OnDeckReady && Time.GetTicksMsec() < guard)
            await Frames(tree, 1);
        Check(helo.State == HeloState.OnDeckReady, $"MH-60R prepped on deck ({helo.State})");
        helo.OrderLaunch();
        await WaitGame(tree, 4.5);
        Check(helo.IsAirborne, $"MH-60R airborne (alt={helo.GlobalPosition.Y:0.0} m)");
        Check(
            helo.RadarWorking && CountEmitters(helo, EmitterBand.SearchRadar) == 1 && CountEmitters(helo, EmitterBand.Datalink) == 1,
            "Airborne MH-60R registers AN/APS-153 radar and Link 16 in Delta");

        emcon.SetState(EmconState.Bravo);
        await Frames(tree, 2);
        Check(
            !helo.RadarWorking && CountEmitters(helo, EmitterBand.SearchRadar) == 0 && CountEmitters(helo, EmitterBand.Datalink) == 1,
            "HostShip Bravo silences embarked MH-60R radar while keeping Link 16");

        emcon.SetState(EmconState.Alpha);
        await Frames(tree, 2);
        Check(
            !helo.RadarWorking && !Link16.IsUp(helo) && CountEmitters(helo, EmitterBand.Datalink) == 0,
            "HostShip Alpha silences embarked MH-60R radar and Link 16");

        Engine.TimeScale = 1.0;
        world.QueueFree();
        await Frames(tree, 2);
        TrackFiles.Clear();
        EmitterRegistry.Clear();
    }
}
